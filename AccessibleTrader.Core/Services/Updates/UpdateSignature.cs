using System.Security.Cryptography;

namespace AccessibleTrader.Core.Services.Updates;

/// <summary>
/// Checks the release job's signature on <c>update-manifest.json</c>: ECDSA P-256 over SHA-256, in
/// the DER form <c>openssl dgst -sha256 -sign</c> writes. The private key is the GitHub secret
/// <c>UPDATE_SIGNING_KEY</c>; only the public half is here. A new key is added beside the old one
/// for a release before the old one is dropped, so copies on either side can still update.
/// </summary>
public static class UpdateSignature
{
    /// <summary>SubjectPublicKeyInfo, base64. Made 2026-12-24.</summary>
    public const string ReleaseKey2026 =
        "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEl4cXjDJK8L9PeHQhlFR9Er3JuDmWHJ5nxHpfnAzHhpvmkyu1l5GwPswtrWm3ak7tyrmJralmfy4HRXwXaO5UKA==";

    public static readonly IReadOnlyList<string> ReleaseKeys = new[] { ReleaseKey2026 };

    public static bool Verify(ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature, IEnumerable<string>? keys = null)
    {
        if (signature.IsEmpty) return false;
        foreach (string key in keys ?? ReleaseKeys)
        {
            try
            {
                using var ecdsa = ECDsa.Create();
                ecdsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(key), out _);
                if (ecdsa.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence))
                    return true;
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException)
            {
                // A key that does not load verifies nothing; the next one may.
            }
        }
        return false;
    }
}
