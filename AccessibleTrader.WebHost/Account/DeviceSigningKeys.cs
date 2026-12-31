using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text.Json;
using AccessibleTrader.Sharing.Contracts;
using Microsoft.AspNetCore.DataProtection;

namespace AccessibleTrader.WebHost.Account
{
    /// <summary>
    /// The website's ES256 key for device access tokens. The private key is a file under the accounts
    /// data root, protected with the same DataProtection key ring as the cookies and made on first
    /// start; it is never logged and never leaves this process. The public half is written beside it
    /// as <c>device-signing.pub.json</c> (a JWK with its <c>kid</c>) for the relay, which can then check
    /// tokens but not make them. If the private file cannot be read (the key ring was lost) a new key is
    /// made: tokens already out stop working at once, devices simply refresh and get a new one.
    /// </summary>
    public sealed class DeviceSigningKeys : IDisposable
    {
        public const string KeyFileName = "device-signing.key";
        public const string PublicFileName = "device-signing.pub.json";
        private const string Purpose = "AccessibleTrader.WebHost.DeviceSigningKey.v1";

        private readonly ECDsa _key;
        public string KeyId { get; }

        public DeviceSigningKeys(string directory, IDataProtectionProvider dataProtection, ILogger<DeviceSigningKeys> log)
        {
            Directory.CreateDirectory(directory);
            var protector = dataProtection.CreateProtector(Purpose);
            string keyPath = Path.Combine(directory, KeyFileName);

            ECDsa? loaded = null;
            if (File.Exists(keyPath))
            {
                try
                {
                    loaded = ECDsa.Create();
                    loaded.ImportPkcs8PrivateKey(Convert.FromBase64String(protector.Unprotect(File.ReadAllText(keyPath).Trim())), out _);
                    if (loaded.KeySize != 256) { loaded.Dispose(); loaded = null; }
                }
                catch (Exception e) when (e is CryptographicException or FormatException or ArgumentException)
                {
                    loaded?.Dispose();
                    loaded = null;
                    log.LogWarning("The device signing key could not be read; a new one is made. Tokens already issued stop working.");
                }
            }

            if (loaded == null)
            {
                loaded = ECDsa.Create(ECCurve.NamedCurves.nistP256);
                string protectedKey = protector.Protect(Convert.ToBase64String(loaded.ExportPkcs8PrivateKey()));
                WritePrivate(keyPath, protectedKey);
            }

            _key = loaded;
            KeyId = "k" + Base64Url.EncodeToString(SHA256.HashData(_key.ExportSubjectPublicKeyInfo()))[..12];
            WritePublic(Path.Combine(directory, PublicFileName));
            log.LogInformation("Device signing key ready (kid {Kid}).", KeyId);
        }

        /// <summary>A 10 minute access token for one device of one account.</summary>
        public string IssueAccessToken(string userId, string deviceId, string? displayName, bool emailConfirmed, DateTimeOffset now)
        {
            string? name = string.IsNullOrWhiteSpace(displayName) || displayName.Length > 30 ? null : displayName;
            return DeviceAccessToken.Issue(_key, KeyId, userId, deviceId, name, emailConfirmed,
                [DeviceAccessToken.ShareScope], now);
        }

        /// <summary>The trusted public keys by kid, in the form <see cref="DeviceAccessToken.Verify"/> takes.</summary>
        public IReadOnlyDictionary<string, ECDsa> PublicKeys
        {
            get
            {
                var pub = ECDsa.Create();
                pub.ImportSubjectPublicKeyInfo(_key.ExportSubjectPublicKeyInfo(), out _);
                return new Dictionary<string, ECDsa> { [KeyId] = pub };
            }
        }

        private void WritePublic(string path)
        {
            var p = _key.ExportParameters(false);
            using var ms = new MemoryStream();
            using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
            {
                w.WriteStartObject();
                w.WriteString("kid", KeyId);
                w.WriteString("alg", "ES256");
                w.WriteString("kty", "EC");
                w.WriteString("crv", "P-256");
                w.WriteString("use", "sig");
                w.WriteString("x", Base64Url.EncodeToString(p.Q.X!));
                w.WriteString("y", Base64Url.EncodeToString(p.Q.Y!));
                w.WriteEndObject();
            }
            string tmp = path + ".tmp";
            File.WriteAllBytes(tmp, ms.ToArray());
            File.Move(tmp, path, overwrite: true);
        }

        /// <summary>Written readable by the service user only, and moved into place whole.</summary>
        private static void WritePrivate(string path, string content)
        {
            string tmp = path + ".tmp";
            var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var fs = new FileStream(tmp, options))
            using (var sw = new StreamWriter(fs)) sw.Write(content);
            File.Move(tmp, path, overwrite: true);
        }

        public void Dispose() => _key.Dispose();
    }
}
