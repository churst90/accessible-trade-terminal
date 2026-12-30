using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AccessibleTrader.WebHost.Account;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// The single-sign-on token check (<see cref="SsoTokenValidator"/>) and where sign-in and sign-out
/// may send the browser (<see cref="SsoReturnPolicy"/>). The token is the only protection on the
/// callback, so each rule has its own test.
/// </summary>
[Collection("ProviderCredentialBridge")]
public sealed class SsoTokenTests
{
    // base64 of bytes 0..31; the PHP side mints with the same key for the fixed-vector test.
    private const string Secret = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=";
    private const long Now = 1767000010;

    private static SsoOptions Options(string secret = Secret)
        => SsoOptions.From(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Sso:TerminalSecret"] = secret })
            .Build());

    private static SsoTokenValidator Validator(long now = Now)
        => new(Options(), new TestTimeProvider(DateTimeOffset.FromUnixTimeSeconds(now)));

    private static Dictionary<string, object?> Claims(Action<Dictionary<string, object?>>? tweak = null)
    {
        var c = new Dictionary<string, object?>
        {
            ["v"] = 1, ["iss"] = "https://codyhurst.com", ["aud"] = "terminal", ["sub"] = "11",
            ["usr"] = "cody", ["nick"] = "Cody Hurst", ["email"] = "cody@x64mail.com", ["ev"] = true,
            ["iat"] = 1767000000L, ["exp"] = 1767000060L, ["jti"] = "0123456789abcdef0123456789abcdef",
        };
        tweak?.Invoke(c);
        return c;
    }

    /// <summary>The algorithm the PHP side uses: HMAC-SHA256 over the ASCII payload part, base64url, no padding.</summary>
    internal static string Mint(Dictionary<string, object?> claims, string secret = Secret)
    {
        string payload = Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(claims));
        byte[] sig = HMACSHA256.HashData(Convert.FromBase64String(secret), Encoding.ASCII.GetBytes(payload));
        return payload + "." + Base64Url.EncodeToString(sig);
    }

    [Fact]
    public void A_good_token_gives_its_claims()
    {
        var claims = Validator().Validate(Mint(Claims()), out _);

        Assert.NotNull(claims);
        Assert.Equal("11", claims!.Subject);
        Assert.Equal("cody", claims.Username);
        Assert.Equal("Cody Hurst", claims.Nick);
        Assert.Equal("cody@x64mail.com", claims.Email);
        Assert.True(claims.EmailVerified);
    }

    [Fact]
    public void A_token_the_php_side_minted_with_a_fixed_key_and_time_is_accepted()
    {
        // Produced by the reference PHP snippet (hash_hmac('sha256', $payloadB64u, base64_decode($secret), true)).
        const string php =
            "eyJ2IjoxLCJpc3MiOiJodHRwczovL2NvZHlodXJzdC5jb20iLCJhdWQiOiJ0ZXJtaW5hbCIsInN1YiI6IjExIiwidXNyIjoiY29keSIsIm5pY2siOiJDb2R5IEh1cnN0IiwiZW1haWwiOiJjb2R5QHg2NG1haWwuY29tIiwiZXYiOnRydWUsImlhdCI6MTc2NzAwMDAwMCwiZXhwIjoxNzY3MDAwMDYwLCJqdGkiOiIwMTIzNDU2Nzg5YWJjZGVmMDEyMzQ1Njc4OWFiY2RlZiJ9"
            + ".Lqp0p5C-qEL_COEdl0mRtB9FnGnSAKP5PHlQRejTFKQ";

        Assert.NotNull(Validator().Validate(php, out string why));
        Assert.Equal("", why);
        // ...and it is exactly what this test's own minter makes.
        Assert.Equal(php, Mint(Claims()));
    }

    // ---- the "central account deleted" token ----

    private static Dictionary<string, object?> DeletedClaims(Action<Dictionary<string, object?>>? tweak = null)
    {
        var c = new Dictionary<string, object?>
        {
            ["v"] = 1, ["iss"] = "https://codyhurst.com", ["aud"] = "terminal-account-deleted", ["sub"] = "42",
            ["iat"] = 1767000000L, ["exp"] = 1767000060L, ["jti"] = "0123456789abcdef0123456789abcdee",
        };
        tweak?.Invoke(c);
        return c;
    }

    [Fact]
    public void A_deletion_token_gives_its_subject_and_needs_no_username_or_email()
    {
        var claims = Validator().ValidateAccountDeleted(Mint(DeletedClaims()), out string why);

        Assert.True(claims != null, why);
        Assert.Equal("42", claims!.Subject);
    }

    [Fact]
    public void A_deletion_token_is_not_a_sign_in_token_and_a_sign_in_token_is_not_a_deletion_token()
    {
        Assert.Null(Validator().Validate(Mint(DeletedClaims()), out string a));
        Assert.Equal("audience", a);
        Assert.Null(Validator().ValidateAccountDeleted(Mint(Claims()), out string b));
        Assert.Equal("audience", b);
    }

    [Fact]
    public void A_sign_in_token_that_carries_a_purpose_is_refused()
    {
        Assert.Null(Validator().Validate(Mint(Claims(c => c["purpose"] = "anything")), out string why));
        Assert.Equal("purpose", why);
    }

    [Fact]
    public void A_deletion_token_has_the_same_lifetime_expiry_and_replay_rules()
    {
        Assert.Null(Validator().ValidateAccountDeleted(Mint(DeletedClaims(c => c["exp"] = 1767000300L)), out string life));
        Assert.Equal("lifetime", life);
        Assert.Null(Validator(now: 1767000100).ValidateAccountDeleted(Mint(DeletedClaims()), out string old));
        Assert.Equal("expired", old);
        var v = Validator();
        Assert.NotNull(v.ValidateAccountDeleted(Mint(DeletedClaims()), out _));
        Assert.Null(v.ValidateAccountDeleted(Mint(DeletedClaims()), out string again));
        Assert.Equal("replayed", again);
    }

    [Fact]
    public void A_deletion_token_the_php_helper_minted_is_accepted_at_its_own_time()
    {
        // Made by the central side's bin/make-terminal-delete-token.php 42 (Account::signForTerminal)
        // with the throwaway secret below, never a real one. Validated with the clock at its iat.
        const string secret = "mwAjcKJmuYmEvpicknkU4k31A4smBarujpQO/WDm+Q4=";
        const string php =
            "eyJ2IjoxLCJpc3MiOiJodHRwczovL2NvZHlodXJzdC5jb20iLCJhdWQiOiJ0ZXJtaW5hbC1hY2NvdW50LWRlbGV0ZWQiLCJzdWIiOiI0MiIsImlhdCI6MTc5ODU5MzA1OSwiZXhwIjoxNzk4NTkzMTE5LCJqdGkiOiJmNTkxYjJhMzI0ZDA0ZjA1Mzk5OGYxMTM2NWI4YTFmOCJ9"
            + ".0nzfPq6F9U6a-CjIo4aPvoAZLcO2eWkubIYAqZDxnWc";
        var validator = new SsoTokenValidator(Options(secret), new TestTimeProvider(DateTimeOffset.FromUnixTimeSeconds(1798593059)));

        var claims = validator.ValidateAccountDeleted(php, out string why);

        Assert.True(claims != null, why);
        Assert.Equal("42", claims!.Subject);
        // The same bytes this test's own minter makes from the documented claims.
        Assert.Equal(php, Mint(new Dictionary<string, object?>
        {
            ["v"] = 1, ["iss"] = "https://codyhurst.com", ["aud"] = "terminal-account-deleted", ["sub"] = "42",
            ["iat"] = 1798593059L, ["exp"] = 1798593119L, ["jti"] = "f591b2a324d04f053998f11365b8a1f8",
        }, secret));
    }

    [Fact]
    public void A_null_nick_and_a_missing_ev_are_fine_and_mean_unverified()
    {
        var token = Mint(Claims(c => { c["nick"] = null; c.Remove("ev"); }));
        var claims = Validator().Validate(token, out _);

        Assert.NotNull(claims);
        Assert.Null(claims!.Nick);
        Assert.False(claims.EmailVerified);
    }

    [Fact]
    public void A_wrong_signature_is_refused()
    {
        string other = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());
        Assert.Null(Validator().Validate(Mint(Claims(), other), out string why));
        Assert.Equal("bad signature", why);
    }

    [Fact]
    public void A_tampered_payload_is_refused()
    {
        string good = Mint(Claims());
        string forged = Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(Claims(c => c["sub"] = "1")));
        Assert.Null(Validator().Validate(forged + good[good.IndexOf('.')..], out string why));
        Assert.Equal("bad signature", why);
    }

    [Fact]
    public void A_wrong_audience_issuer_or_version_is_refused()
    {
        Assert.Equal("audience", Fail(Claims(c => c["aud"] = "forum")));
        Assert.Equal("issuer", Fail(Claims(c => c["iss"] = "https://evil.example")));
        Assert.Equal("version", Fail(Claims(c => c["v"] = 2)));
    }

    [Fact]
    public void An_expired_token_is_refused_but_a_few_seconds_of_slack_is_allowed()
    {
        // exp is 1767000060.
        Assert.NotNull(Validator(1767000064).Validate(Mint(Claims()), out _));
        Assert.Null(Validator(1767000066).Validate(Mint(Claims()), out string why));
        Assert.Equal("expired", why);
    }

    [Fact]
    public void A_token_from_the_future_or_with_too_long_a_life_is_refused()
    {
        Assert.Equal("issued in the future", Fail(Claims(c => { c["iat"] = Now + 31; c["exp"] = Now + 61; })));
        Assert.Equal("lifetime", Fail(Claims(c => c["exp"] = 1767000000L + 121)));
        Assert.Equal("lifetime", Fail(Claims(c => { c["iat"] = 1767000020L; c["exp"] = 1767000010L; })));
    }

    [Fact]
    public void A_non_numeric_subject_is_refused()
    {
        Assert.Equal("subject", Fail(Claims(c => c["sub"] = "11; drop")));
        Assert.Equal("subject", Fail(Claims(c => c["sub"] = "")));
        Assert.Equal("subject", Fail(Claims(c => c["sub"] = 11)));
    }

    [Fact]
    public void A_bad_jti_is_refused()
    {
        Assert.Equal("malformed", Fail(Claims(c => c["jti"] = "ABCDEF0123456789ABCDEF0123456789")));
        Assert.Equal("malformed", Fail(Claims(c => c.Remove("jti"))));
    }

    [Fact]
    public void A_token_cannot_be_used_twice()
    {
        var v = Validator();
        string token = Mint(Claims());

        Assert.NotNull(v.Validate(token, out _));
        Assert.Null(v.Validate(token, out string why));
        Assert.Equal("replayed", why);
    }

    [Fact]
    public void A_refused_token_does_not_spend_its_id()
    {
        var v = Validator();
        Assert.Null(v.Validate(Mint(Claims(c => c["aud"] = "forum")), out _));
        Assert.NotNull(v.Validate(Mint(Claims()), out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nodot")]
    [InlineData(".")]
    [InlineData("a.")]
    [InlineData(".b")]
    [InlineData("a.b.c")]
    [InlineData("!!!.???")]
    public void A_malformed_token_is_refused(string? token)
    {
        Assert.Null(Validator().Validate(token, out string why));
        Assert.False(string.IsNullOrEmpty(why));
    }

    [Fact]
    public void A_signed_payload_that_is_not_json_is_refused()
    {
        string payload = Base64Url.EncodeToString("not json"u8);
        string sig = Base64Url.EncodeToString(
            HMACSHA256.HashData(Convert.FromBase64String(Secret), Encoding.ASCII.GetBytes(payload)));
        Assert.Null(Validator().Validate(payload + "." + sig, out string why));
        Assert.Equal("malformed", why);
    }

    [Fact]
    public void An_oversized_token_is_refused()
    {
        Assert.Null(Validator().Validate(new string('a', SsoTokenValidator.MaxTokenLength + 1), out _));
    }

    [Fact]
    public void No_secret_means_single_sign_on_is_off_and_a_bad_secret_fails_loudly()
    {
        Assert.False(SsoOptions.From(new ConfigurationBuilder().Build()).Enabled);
        Assert.False(Options("   ").Enabled);
        Assert.Throws<InvalidOperationException>(() => Options("not base64!!"));
        Assert.Throws<InvalidOperationException>(() => Options("AAAA"));
    }

    private static string Fail(Dictionary<string, object?> claims)
    {
        Assert.Null(Validator().Validate(Mint(claims), out string why));
        return why;
    }

    // ── return_to / next ─────────────────────────────────────────────────────

    [Theory]
    [InlineData("/terminal/", "/terminal/")]
    [InlineData("/terminal/account/status", "/terminal/account/status")]
    [InlineData("/terminal/markets?x=1#follow", "/terminal/markets?x=1#follow")]
    [InlineData(null, "/terminal/")]
    [InlineData("", "/terminal/")]
    [InlineData("/", "/terminal/")]
    [InlineData("/elsewhere", "/terminal/")]
    [InlineData("/terminalx/", "/terminal/")]
    [InlineData("//evil.example/terminal/", "/terminal/")]
    [InlineData("/terminal//evil.example", "/terminal/")]
    [InlineData("/terminal/\\evil.example", "/terminal/")]
    [InlineData("https://evil.example/terminal/", "/terminal/")]
    [InlineData("/terminal/\r\nSet-Cookie: x=1", "/terminal/")]
    public void Return_to_stays_inside_the_terminal(string? returnTo, string expected)
        => Assert.Equal(expected, SsoReturnPolicy.LocalReturn(returnTo, new PathString("/terminal")));

    [Theory]
    [InlineData("https://codyhurst.com/account/", "https://codyhurst.com/account/")]
    [InlineData("https://CodyHurst.com/x?y=1", "https://codyhurst.com/x?y=1")]
    [InlineData("http://codyhurst.com/account/", "FALLBACK")]
    [InlineData("https://evil.example/", "FALLBACK")]
    [InlineData("https://codyhurst.com.evil.example/", "FALLBACK")]
    [InlineData("https://codyhurst.com@evil.example/", "FALLBACK")]
    [InlineData("https://evil.example/https://codyhurst.com", "FALLBACK")]
    [InlineData("https://codyhurst.com:8443/", "FALLBACK")]
    [InlineData("//codyhurst.com/", "FALLBACK")]
    [InlineData("/terminal/", "FALLBACK")]
    [InlineData("javascript:alert(1)", "FALLBACK")]
    [InlineData(null, "FALLBACK")]
    public void Logout_next_goes_only_to_codyhurst_com(string? next, string expected)
        => Assert.Equal(expected, SsoReturnPolicy.LogoutNext(next, "FALLBACK"));
}
