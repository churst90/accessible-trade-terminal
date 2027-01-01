using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text.Json;

namespace AccessibleTrader.Relay
{
    /// <summary>
    /// The website's token public keys, read from the file the website publishes
    /// (<c>device-signing.pub.json</c>: one JWK, or an object with a <c>keys</c> array). The relay holds
    /// only these public halves, so it can check a token and never make one. The file is looked at again
    /// when it changes, so a key rotation needs no restart. A missing, unreadable or malformed file means
    /// no key, and with no key every token is refused. Only P-256 ES256 signing keys are taken.
    /// </summary>
    public sealed class TokenKeyStore
    {
        private readonly string _path;
        private readonly ILogger<TokenKeyStore> _log;
        private readonly object _gate = new();
        private (long Ticks, long Length)? _stamp;
        private bool _checked;
        private IReadOnlyDictionary<string, ECDsa> _keys = new Dictionary<string, ECDsa>();

        public TokenKeyStore(RelayOptions options, ILogger<TokenKeyStore> log)
        {
            _path = options.TokenPublicKeyPath;
            _log = log;
        }

        public IReadOnlyDictionary<string, ECDsa> Keys
        {
            get
            {
                lock (_gate)
                {
                    Refresh();
                    return _keys;
                }
            }
        }

        public bool HasKey => Keys.Count > 0;

        private void Refresh()
        {
            (long, long)? stamp = null;
            try
            {
                if (_path.Length > 0 && File.Exists(_path))
                {
                    var fi = new FileInfo(_path);
                    stamp = (fi.LastWriteTimeUtc.Ticks, fi.Length);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            if (_checked && stamp == _stamp) return;
            _checked = true;
            _stamp = stamp;
            if (stamp == null)
            {
                _keys = new Dictionary<string, ECDsa>();
                _log.LogWarning("No token public key file is available; every access token will be refused.");
                return;
            }
            try
            {
                var loaded = Parse(File.ReadAllText(_path));
                _keys = loaded;
                if (loaded.Count == 0) _log.LogWarning("The token public key file holds no usable key; every access token will be refused.");
                else _log.LogInformation("Token public keys loaded: {Count}.", loaded.Count);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or FormatException or CryptographicException)
            {
                _keys = new Dictionary<string, ECDsa>();
                _log.LogWarning("The token public key file could not be read ({Type}); every access token will be refused.", e.GetType().Name);
            }
        }

        /// <summary>The usable keys in a JWK document, by kid.</summary>
        internal static Dictionary<string, ECDsa> Parse(string json)
        {
            var keys = new Dictionary<string, ECDsa>();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("keys", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var k in arr.EnumerateArray()) Add(keys, k);
            }
            else Add(keys, root);
            return keys;
        }

        private static void Add(Dictionary<string, ECDsa> keys, JsonElement jwk)
        {
            if (jwk.ValueKind != JsonValueKind.Object) return;
            string? Str(string n) => jwk.TryGetProperty(n, out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
            string? kid = Str("kid"), x = Str("x"), y = Str("y");
            if (Str("kty") != "EC" || Str("crv") != "P-256") return;
            if (Str("alg") is { } alg && alg != "ES256") return;
            if (Str("use") is { } use && use != "sig") return;
            if (kid is not { Length: > 0 and <= 64 } || x == null || y == null) return;
            if (!kid.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')) return;
            var ecdsa = ECDsa.Create(new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                Q = new ECPoint { X = Base64Url.DecodeFromChars(x), Y = Base64Url.DecodeFromChars(y) },
            });
            keys[kid] = ecdsa;
        }
    }
}
