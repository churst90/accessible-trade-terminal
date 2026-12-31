using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using AccessibleTrader.Sharing.Contracts;

namespace AccessibleTrader.Tests.Sharing
{
    /// <summary>
    /// The token the signed-in desktop app shows the relay. The relay trusts nothing else, so each
    /// way a token can be wrong is its own test. Every refusal test starts from a payload that
    /// <see cref="A_good_token_verifies"/> proves good, and changes one thing.
    /// </summary>
    public sealed class DeviceAccessTokenTests : IDisposable
    {
        private static readonly DateTimeOffset Now = new(2027, 1, 5, 12, 0, 0, TimeSpan.Zero);
        private const string Kid = "k1";

        private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        private readonly ECDsa _other = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        public void Dispose() { _key.Dispose(); _other.Dispose(); }

        private IReadOnlyDictionary<string, ECDsa> Keys(params (string kid, ECDsa key)[] set) =>
            set.Length == 0 ? new Dictionary<string, ECDsa> { [Kid] = _key } : set.ToDictionary(s => s.kid, s => s.key);

        /// <summary>A payload that is good at <see cref="Now"/>.</summary>
        private static JsonObject Payload() => new()
        {
            ["v"] = 1, ["kid"] = Kid, ["iss"] = "att-terminal", ["aud"] = "att-relay",
            ["sub"] = "0f8fad5b-d9cb-469f-a165-70867728950e", ["dev"] = "dev22charsABCDEFGHIJKL",
            ["name"] = "Cody", ["ev"] = true, ["scope"] = new JsonArray("share"),
            ["iat"] = Now.ToUnixTimeSeconds(), ["exp"] = Now.ToUnixTimeSeconds() + 600,
            ["jti"] = "0123456789abcdef0123456789abcdef",
        };

        private string Make(JsonObject payload, ECDsa? key = null) =>
            DeviceAccessToken.Sign(key ?? _key, Encoding.UTF8.GetBytes(payload.ToJsonString()));

        private DeviceAccessClaims? Check(string? token, out string failure, DateTimeOffset? at = null, ECDsa? trusted = null) =>
            DeviceAccessToken.Verify(token, trusted == null ? Keys() : Keys((Kid, trusted)), at ?? Now, out failure);

        private void Refused(string? token, string reason, DateTimeOffset? at = null)
        {
            Assert.Null(Check(token, out string failure, at));
            Assert.Equal(reason, failure);
        }

        private void Refused(Action<JsonObject> change, string reason)
        {
            var p = Payload();
            change(p);
            Refused(Make(p), reason);
        }

        [Fact]
        public void A_good_token_verifies()
        {
            var claims = Check(Make(Payload()), out string failure);

            Assert.Equal("", failure);
            Assert.NotNull(claims);
            Assert.Equal(Kid, claims.KeyId);
            Assert.Equal("0f8fad5b-d9cb-469f-a165-70867728950e", claims.Subject);
            Assert.Equal("dev22charsABCDEFGHIJKL", claims.DeviceId);
            Assert.Equal("Cody", claims.Name);
            Assert.True(claims.EmailConfirmed);
            Assert.Equal(["share"], claims.Scope);
            Assert.Equal(Now.ToUnixTimeSeconds() + 600, claims.ExpiresAt);
        }

        [Fact]
        public void A_token_made_by_Issue_verifies_and_lives_ten_minutes()
        {
            string token = DeviceAccessToken.Issue(_key, Kid, "user-1", "dev-1", null, false, ["share"], Now);

            var claims = Check(token, out string failure);

            Assert.NotNull(claims);
            Assert.Equal("", failure);
            Assert.Null(claims.Name);
            Assert.False(claims.EmailConfirmed);
            Assert.Equal(600, claims.ExpiresAt - claims.IssuedAt);
            // Two tokens never share an id.
            Assert.NotEqual(claims.TokenId,
                Check(DeviceAccessToken.Issue(_key, Kid, "user-1", "dev-1", null, false, ["share"], Now), out _)!.TokenId);
        }

        [Fact]
        public void Issue_will_not_make_a_token_that_lives_over_fifteen_minutes()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                DeviceAccessToken.Issue(_key, Kid, "u", "d", null, true, ["share"], Now, TimeSpan.FromMinutes(16)));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                DeviceAccessToken.Issue(_key, Kid, "u", "d", null, true, ["share"], Now, TimeSpan.Zero));
        }

        [Fact]
        public void A_token_signed_by_another_key_is_refused()
        {
            Refused(Make(Payload(), _other), "bad signature");
        }

        [Fact]
        public void A_token_whose_payload_was_changed_after_signing_is_refused()
        {
            string good = Make(Payload());
            var p = Payload();
            p["sub"] = "someone-else";
            string forged =
                Base64Url.EncodeToString(Encoding.UTF8.GetBytes(p.ToJsonString())) + good[good.IndexOf('.')..];

            Refused(forged, "bad signature");
        }

        [Fact]
        public void A_signature_in_the_wrong_form_is_refused()
        {
            // The same signature wrapped as DER (what a JWT library would not make, but another
            // tool might) is not ES256's r||s.
            var p = Payload();
            string payloadPart = Base64Url.EncodeToString(Encoding.UTF8.GetBytes(p.ToJsonString()));
            byte[] der = _key.SignData(Encoding.ASCII.GetBytes(payloadPart), HashAlgorithmName.SHA256,
                DSASignatureFormat.Rfc3279DerSequence);

            Refused(payloadPart + "." + Base64Url.EncodeToString(der), "bad signature");
        }

        [Fact]
        public void A_token_signed_with_a_shared_secret_instead_is_refused()
        {
            // The single sign-on token's scheme, with a payload that is otherwise good.
            string payloadPart = Base64Url.EncodeToString(Encoding.UTF8.GetBytes(Payload().ToJsonString()));
            byte[] mac = HMACSHA256.HashData(Encoding.ASCII.GetBytes("a-shared-secret"), Encoding.ASCII.GetBytes(payloadPart));

            Refused(payloadPart + "." + Base64Url.EncodeToString(mac), "bad signature");
        }

        [Fact]
        public void An_unsigned_token_is_refused()
        {
            string payloadPart = Base64Url.EncodeToString(Encoding.UTF8.GetBytes(Payload().ToJsonString()));

            Refused(payloadPart + ".", "malformed");
            Refused(payloadPart + "." + Base64Url.EncodeToString(new byte[64]), "bad signature");
        }

        [Fact]
        public void A_token_past_its_expiry_is_refused_but_a_little_skew_is_allowed()
        {
            string token = Make(Payload());     // expires Now + 600 s
            var exp = Now.AddSeconds(600);

            Assert.NotNull(Check(token, out _, exp));                                      // at the moment
            Assert.NotNull(Check(token, out _, exp + DeviceAccessToken.ClockSkew));        // 30 s late: skew
            Refused(token, "expired", exp + DeviceAccessToken.ClockSkew + TimeSpan.FromSeconds(1));
            Refused(token, "expired", Now.AddHours(2));
        }

        [Fact]
        public void A_token_issued_in_the_future_is_refused_but_a_little_skew_is_allowed()
        {
            string token = Make(Payload());     // iat = Now

            Assert.NotNull(Check(token, out _, Now - DeviceAccessToken.ClockSkew));
            Refused(token, "issued in the future", Now - DeviceAccessToken.ClockSkew - TimeSpan.FromSeconds(1));
        }

        [Fact]
        public void A_lifetime_over_fifteen_minutes_is_refused()
        {
            long iat = Now.ToUnixTimeSeconds();
            // Exactly 15 minutes is the limit and is fine; one second more is not.
            var ok = Payload(); ok["exp"] = iat + 900;
            Assert.NotNull(Check(Make(ok), out _));
            Refused(p => p["exp"] = iat + 901, "lifetime");
            Refused(p => p["exp"] = iat + 3600, "lifetime");
        }

        [Fact]
        public void A_token_that_expires_before_or_when_it_is_issued_is_refused()
        {
            long iat = Now.ToUnixTimeSeconds();
            Refused(p => p["exp"] = iat, "lifetime");
            Refused(p => p["exp"] = iat - 5, "lifetime");
        }

        [Theory]
        [InlineData("att-other")]
        [InlineData("att-terminal-")]
        [InlineData("")]
        public void The_wrong_issuer_is_refused(string iss) => Refused(p => p["iss"] = iss, "issuer");

        [Theory]
        [InlineData("terminal-account-deleted")]    // another token of ours, aimed elsewhere
        [InlineData("att-relay2")]
        [InlineData("")]
        public void The_wrong_audience_is_refused(string aud) => Refused(p => p["aud"] = aud, "audience");

        [Fact]
        public void A_missing_audience_or_issuer_is_refused()
        {
            Refused(p => p.Remove("aud"), "audience");
            Refused(p => p.Remove("iss"), "issuer");
        }

        [Fact]
        public void An_unknown_key_id_is_refused()
        {
            // Signed by a key the verifier does hold, but under an id it does not know: the id picks
            // the key, so the signature is never even tried.
            Refused(p => p["kid"] = "k9", "unknown key");
            Refused(p => p.Remove("kid"), "unknown key");
            Refused(p => p["kid"] = 7, "unknown key");
        }

        [Fact]
        public void Each_key_id_checks_only_its_own_key()
        {
            var keys = Keys(("k1", _key), ("k2", _other));
            var p2 = Payload(); p2["kid"] = "k2";

            Assert.NotNull(DeviceAccessToken.Verify(Make(Payload()), keys, Now, out _));
            Assert.NotNull(DeviceAccessToken.Verify(Make(p2, _other), keys, Now, out _));
            // k2's key signing a token that says k1 is a forgery.
            Assert.Null(DeviceAccessToken.Verify(Make(Payload(), _other), keys, Now, out string failure));
            Assert.Equal("bad signature", failure);
            // With no keys at all nothing verifies.
            Assert.Null(DeviceAccessToken.Verify(Make(Payload()), new Dictionary<string, ECDsa>(), Now, out failure));
            Assert.Equal("unknown key", failure);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(2)]
        [InlineData(-1)]
        public void Another_version_is_refused(int v) => Refused(p => p["v"] = v, "version");

        [Fact]
        public void A_missing_or_non_numeric_version_is_refused()
        {
            Refused(p => p.Remove("v"), "version");
            Refused(p => p["v"] = "1", "version");
        }

        [Theory]
        [InlineData("")]
        [InlineData(" ")]
        [InlineData("a b")]
        [InlineData("user/../1")]
        [InlineData("user;drop")]
        public void An_empty_or_malformed_subject_is_refused(string sub) => Refused(p => p["sub"] = sub, "subject");

        [Fact]
        public void A_subject_that_is_missing_too_long_or_not_a_string_is_refused()
        {
            Refused(p => p.Remove("sub"), "subject");
            Refused(p => p["sub"] = 12, "subject");
            Refused(p => p["sub"] = new string('a', 65), "subject");
            Refused(p => p["sub"] = null, "subject");
        }

        [Fact]
        public void An_empty_or_missing_device_is_refused()
        {
            Refused(p => p["dev"] = "", "device");
            Refused(p => p.Remove("dev"), "device");
        }

        [Fact]
        public void A_bad_token_id_name_confirmation_or_scope_is_refused()
        {
            Refused(p => p.Remove("jti"), "malformed");
            Refused(p => p["name"] = new string('x', 31), "malformed");
            Refused(p => p["name"] = "  ", "malformed");
            Refused(p => p["name"] = 5, "malformed");
            Refused(p => p.Remove("name"), "malformed");
            Refused(p => p["ev"] = "true", "malformed");
            Refused(p => p.Remove("ev"), "malformed");
            Refused(p => p.Remove("scope"), "malformed");
            Refused(p => p["scope"] = new JsonArray(), "malformed");
            Refused(p => p["scope"] = "share", "malformed");
            Refused(p => p["scope"] = new JsonArray("Share"), "malformed");
        }

        [Fact]
        public void A_token_with_no_display_name_verifies_with_a_null_name()
        {
            var p = Payload(); p["name"] = null;
            Assert.Null(Check(Make(p), out _)!.Name);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(".")]
        [InlineData("abc")]
        [InlineData("a.b.c")]
        [InlineData(".abc")]
        [InlineData("abc.")]
        [InlineData("!!!.???")]
        public void Malformed_input_is_refused(string? token)
        {
            Assert.Null(Check(token, out string failure));
            Assert.Equal("malformed", failure);
        }

        [Fact]
        public void A_payload_that_is_not_a_json_object_is_refused()
        {
            foreach (var body in new[] { "[1]", "\"x\"", "42", "null", "not json" })
                Refused(DeviceAccessToken.Sign(_key, Encoding.UTF8.GetBytes(body)), "malformed");
        }

        [Fact]
        public void A_token_over_the_length_limit_is_refused()
        {
            Refused(new string('a', DeviceAccessToken.MaxTokenLength + 1), "malformed");
        }

        [Fact]
        public void A_refusal_never_contains_the_token()
        {
            string token = Make(Payload());
            var tampered = token[..^3] + "AAA";
            Check(tampered, out string failure);
            Assert.DoesNotContain(token[..20], failure);
        }
    }
}
