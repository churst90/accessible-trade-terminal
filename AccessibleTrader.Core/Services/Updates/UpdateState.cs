using System.Text.Json;
using System.Text.Json.Serialization;

namespace AccessibleTrader.Core.Services.Updates;

/// <summary><c>update-state.json</c>: what the updater remembers between runs.</summary>
public sealed record UpdateState
{
    public DateTime? LastCheckUtc { get; init; }
    public string? LastResult { get; init; }
    /// <summary>The newest verified version seen, kept so the window can open at the next start.</summary>
    public string? AvailableVersion { get; init; }
    public string? AvailableNotes { get; init; }
    /// <summary>The chime, window or toast has been given for this version; it is not given again.</summary>
    public string? AnnouncedVersion { get; init; }
    public string? SkippedVersion { get; init; }
    /// <summary>The version handed over to be installed, so the next start can say whether it went in.</summary>
    public string? InstallingVersion { get; init; }
    /// <summary>Said once, when a window next opens after an update: it went in, or it was put back.</summary>
    public string? AfterUpdateNotice { get; init; }

    public static readonly UpdateState Empty = new();
}

/// <summary>
/// The rules on <see cref="UpdateState"/>, kept free of files and clocks so they can be tested
/// alone (docs/UPDATER_DESIGN.md section 4).
/// </summary>
public static class UpdateRules
{
    /// <summary>Records a check. A newer version than the one known replaces it.</summary>
    public static UpdateState Checked(UpdateState s, UpdateCheckResult r, DateTime nowUtc)
    {
        var next = s with { LastCheckUtc = nowUtc, LastResult = r.Message };
        if (r.Outcome == UpdateCheckOutcome.Available && r.Available is { } v)
            next = next with { AvailableVersion = v.ToString(), AvailableNotes = r.Notes?.ToString() };
        else if (r.Outcome == UpdateCheckOutcome.UpToDate)
            next = next with { AvailableVersion = null, AvailableNotes = null };
        return next;
    }

    /// <summary>The version to announce now (chime and window or toast), or null.</summary>
    public static UpdateVersion? ToAnnounce(UpdateState s, UpdateVersion running)
    {
        if (!UpdateVersion.TryParse(s.AvailableVersion, out var v) || !(v > running)) return null;
        if (s.AnnouncedVersion == s.AvailableVersion || s.SkippedVersion == s.AvailableVersion) return null;
        return v;
    }

    /// <summary>The version the window should offer at startup, or null. Not after Skip.</summary>
    public static UpdateVersion? ToOfferAtStartup(UpdateState s, UpdateVersion running)
    {
        if (!UpdateVersion.TryParse(s.AvailableVersion, out var v) || !(v > running)) return null;
        return s.SkippedVersion == s.AvailableVersion ? null : v;
    }

    public static UpdateState Announced(UpdateState s, UpdateVersion v) => s with { AnnouncedVersion = v.ToString() };
    public static UpdateState Skipped(UpdateState s, UpdateVersion v) => s with { SkippedVersion = v.ToString() };
    public static UpdateState StopSkipping(UpdateState s) => s with { SkippedVersion = null };

    public static UpdateState HandingOver(UpdateState s, UpdateVersion v) => s with { InstallingVersion = v.ToString() };
    public static UpdateState HandOverFailed(UpdateState s) => s with { InstallingVersion = null };

    public static string InstalledSentence(UpdateVersion v) => $"Accessible Trader {v} is installed.";

    public static string NotInstalledSentence(UpdateVersion v, UpdateVersion running) =>
        $"The update to version {v} did not finish. Version {running} is still installed. "
        + "Choose Download update to try again.";

    /// <summary>
    /// At startup after a hand-over: the version running says whether the update went in, or the
    /// launcher or starter put the old one back. A newer version than the one handed over means
    /// something else installed it, and nothing is said.
    /// </summary>
    public static UpdateState Started(UpdateState s, UpdateVersion running)
    {
        if (s.InstallingVersion == null) return s;
        var next = s with { InstallingVersion = null };
        if (!UpdateVersion.TryParse(s.InstallingVersion, out var v)) return next;
        if (running == v) return next with { AfterUpdateNotice = InstalledSentence(v) };
        if (running < v) return next with { AfterUpdateNotice = NotInstalledSentence(v, running) };
        return next;
    }
}

/// <summary>Reads and writes <c>update-state.json</c> in the app data folder. Failures are logged by the caller and never thrown.</summary>
public sealed class UpdateStateStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string _path;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public UpdateStateStore(IPlatformPathService paths)
    {
        _path = Path.Combine(paths.AppDataDirectory, "update-state.json");
    }

    public async Task<UpdateState> ReadAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try { return ReadUnlocked(); }
        finally { _gate.Release(); }
    }

    public async Task<UpdateState> MutateAsync(Func<UpdateState, UpdateState> change)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var next = change(ReadUnlocked());
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            AtomicFile.WriteAllText(_path, JsonSerializer.Serialize(next, Options));
            return next;
        }
        finally { _gate.Release(); }
    }

    private UpdateState ReadUnlocked()
    {
        try
        {
            if (!File.Exists(_path)) return UpdateState.Empty;
            return JsonSerializer.Deserialize<UpdateState>(File.ReadAllText(_path), Options) ?? UpdateState.Empty;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return UpdateState.Empty;
        }
    }
}
