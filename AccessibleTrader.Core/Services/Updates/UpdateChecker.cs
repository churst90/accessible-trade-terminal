using System.Text.Json;

namespace AccessibleTrader.Core.Services.Updates;

/// <summary>Fetches bytes over HTTPS. The real one wraps an HttpClient; tests give canned answers.</summary>
public interface IUpdateFetcher
{
    /// <summary>The body, or null for a 404. Throws <see cref="HttpRequestException"/> or <see cref="TaskCanceledException"/> otherwise.</summary>
    Task<byte[]?> GetAsync(Uri uri, CancellationToken ct);
}

public enum UpdateCheckOutcome { UpToDate, Available, Failed }

/// <summary>What a check found. <see cref="Message"/> is the sentence the Updates tab shows.</summary>
public sealed record UpdateCheckResult(UpdateCheckOutcome Outcome, string Message, UpdateManifest? Manifest = null, Uri? Notes = null)
{
    public UpdateVersion? Available => Manifest?.Version;
}

/// <summary>
/// One check, as docs/UPDATER_DESIGN.md section 2 sets out: the website says a version exists; the
/// release's signed manifest says what it is. A version is reported only when its manifest
/// verifies, names that same version, is newer than the running one, and lists this copy's file.
/// </summary>
public sealed class UpdateChecker
{
    public static readonly Uri LatestUri = new("https://accessibletrader.com/latest.json");
    public const string ReleaseDownloadBase = "https://github.com/churst90/accessible-trade-terminal/releases/download/";

    public const string NetworkFailure =
        "Could not reach the update server. Nothing was changed. Check your connection and choose Check now.";
    public const string SignatureFailure =
        "The update was not installed. Its signature did not match, so the file was discarded. Your current version is unchanged. "
        + "Try again later; if it keeps happening, download Accessible Trader from the website.";

    private readonly IUpdateFetcher _fetch;
    private readonly IReadOnlyList<string>? _keys;
    private readonly Uri _latest;

    /// <param name="keys">Public keys; null means <see cref="UpdateSignature.ReleaseKeys"/>. Tests pass their own.</param>
    public UpdateChecker(IUpdateFetcher fetch, IReadOnlyList<string>? keys = null, Uri? latest = null)
    {
        _fetch = fetch;
        _keys = keys;
        _latest = latest ?? LatestUri;
    }

    public static Uri AssetUri(string tag, string file) =>
        new(ReleaseDownloadBase + Uri.EscapeDataString(tag) + "/" + Uri.EscapeDataString(file));

    public async Task<UpdateCheckResult> CheckAsync(UpdateVersion running, UpdatePackage package, CancellationToken ct)
    {
        try
        {
            byte[]? latestBytes = await _fetch.GetAsync(_latest, ct).ConfigureAwait(false);
            if (latestBytes == null || !TryReadLatest(latestBytes, out var version, out string tag, out Uri? notes))
                return new(UpdateCheckOutcome.Failed, NetworkFailure);
            if (!(version > running))
                return new(UpdateCheckOutcome.UpToDate, $"You are up to date. Version {running}.");

            byte[]? manifestBytes = await _fetch.GetAsync(AssetUri(tag, UpdateManifest.FileName), ct).ConfigureAwait(false);
            byte[]? signature = await _fetch.GetAsync(AssetUri(tag, UpdateManifest.SignatureFileName), ct).ConfigureAwait(false);
            if (manifestBytes == null || signature == null || !UpdateSignature.Verify(manifestBytes, signature, _keys))
                return new(UpdateCheckOutcome.Failed, SignatureFailure);

            var manifest = UpdateManifest.Parse(manifestBytes);
            // A signed manifest of another release (an older one, say) must not pass as this one.
            if (manifest == null || manifest.Version != version || !manifest.Assets.ContainsKey(package.AssetFor(version)))
                return new(UpdateCheckOutcome.Failed, SignatureFailure);

            return new(UpdateCheckOutcome.Available, $"Version {version} is available.", manifest, notes);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException && !ct.IsCancellationRequested)
        {
            return new(UpdateCheckOutcome.Failed, NetworkFailure);
        }
    }

    /// <summary>Reads <c>latest.json</c>. A pre-release or a tag that does not name the version is refused.</summary>
    internal static bool TryReadLatest(byte[] json, out UpdateVersion version, out string tag, out Uri? notes)
    {
        version = default;
        tag = "";
        notes = null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;
            if (!root.TryGetProperty("version", out var v) || v.ValueKind != JsonValueKind.String
                || !UpdateVersion.TryParse(v.GetString(), out version)) return false;
            if (!root.TryGetProperty("tag", out var t) || t.ValueKind != JsonValueKind.String) return false;
            tag = t.GetString()!;
            if (tag != "v" + version) return false;
            if (root.TryGetProperty("notes", out var n) && n.ValueKind == JsonValueKind.String
                && Uri.TryCreate(n.GetString(), UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps)
                notes = u;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
