using System.Security.Cryptography;
using System.Text.Json;

namespace AccessibleTrader.Core.Services.Updates;

/// <summary>
/// <c>update-manifest.json</c> from a GitHub release: the version and the SHA-256 of every file
/// that may be installed. The release job writes and signs it; nothing is installed unless its
/// signature verifies against a key the app holds (<see cref="UpdateSignature"/>).
/// </summary>
/// <param name="DotnetRuntime">The .NET runtime version the release's framework-dependent apps ask for, when it says.</param>
public sealed record UpdateManifest(UpdateVersion Version, IReadOnlyDictionary<string, string> Assets, string? DotnetRuntime)
{
    public const string FileName = "update-manifest.json";
    public const string SignatureFileName = "update-manifest.json.sig";

    public static UpdateManifest? Parse(ReadOnlySpan<byte> json)
    {
        try
        {
            var reader = new Utf8JsonReader(json);
            using var doc = JsonDocument.ParseValue(ref reader);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (!root.TryGetProperty("version", out var v) || v.ValueKind != JsonValueKind.String
                || !UpdateVersion.TryParse(v.GetString(), out var version)) return null;
            if (!root.TryGetProperty("assets", out var a) || a.ValueKind != JsonValueKind.Object) return null;
            var assets = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var p in a.EnumerateObject())
            {
                if (p.Value.ValueKind != JsonValueKind.String) return null;
                string hash = p.Value.GetString()!.ToLowerInvariant();
                if (hash.Length != 64 || !hash.All(Uri.IsHexDigit)) return null;
                assets[p.Name] = hash;
            }
            string? runtime = root.TryGetProperty("dotnetRuntime", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() : null;
            return new UpdateManifest(version, assets, runtime);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>True when the file's SHA-256 is the one this manifest gives for <paramref name="assetName"/>.</summary>
    public bool Matches(string assetName, Stream content)
    {
        if (!Assets.TryGetValue(assetName, out string? expected)) return false;
        string actual = Convert.ToHexStringLower(SHA256.HashData(content));
        return CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.ASCII.GetBytes(actual), System.Text.Encoding.ASCII.GetBytes(expected));
    }
}
