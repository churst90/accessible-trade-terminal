using System.Collections.Concurrent;
using System.Text.Json;
using AccessibleTrader.Core.Services;
using Microsoft.Extensions.Logging;

namespace AccessibleTrader.Core.PineScript.Host;

/// <summary>One imported Pine script as saved: the source the user pasted, its stable id and
/// the name it had when it last loaded. Input values are not here; each chart keeps its own in
/// the series' parameters, as for a built-in indicator.</summary>
public sealed record PineScriptRecord(string Id, string Name, string Source, DateTime AddedUtc, DateTime UpdatedUtc);

internal sealed record PineScriptDocument(int Version, List<PineScriptRecord> Scripts);

/// <summary>
/// The imported-scripts file, <c>pine-scripts.json</c> under the app-data directory: per user on
/// the hosted terminal, per machine user on the desktop heads. Source text is stored as pasted;
/// a script is parsed again on every load, so a terminal update that changes what runs is felt
/// at the next start rather than frozen into the file.
/// </summary>
public sealed class PineScriptStore
{
    public const string FileName = "pine-scripts.json";
    private const int CurrentVersion = 1;

    private static readonly ConcurrentDictionary<string, object> PathLocks =
        new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private readonly string _filepath;
    private readonly object _gate;
    private readonly ILogger<PineScriptStore>? _logger;

    public PineScriptStore(IPlatformPathService paths, ILogger<PineScriptStore>? logger = null)
    {
        _filepath = Path.GetFullPath(Path.Combine(paths.AppDataDirectory, FileName));
        _gate = PathLocks.GetOrAdd(_filepath, _ => new object());
        _logger = logger;
    }

    internal string FilePath => _filepath;

    public IReadOnlyList<PineScriptRecord> Load()
    {
        lock (_gate) return ReadUnlocked(out _);
    }

    /// <summary>Writes the whole list. Returns false, writing nothing, when the existing file could
    /// not be read: a read error must never turn into an empty list that overwrites the scripts.</summary>
    public bool Save(IReadOnlyList<PineScriptRecord> scripts)
    {
        lock (_gate)
        {
            ReadUnlocked(out bool readable);
            if (!readable) return false;
            try
            {
                string json = JsonSerializer.Serialize(new PineScriptDocument(CurrentVersion, scripts.ToList()), Options);
                AtomicFile.WriteAllText(_filepath, json);
                return true;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning("Imported Pine scripts write failed ({Type}).", ex.GetType().Name);
                return false;
            }
        }
    }

    private List<PineScriptRecord> ReadUnlocked(out bool ok)
    {
        ok = true;
        try
        {
            if (!File.Exists(_filepath)) return new();
            string json = File.ReadAllText(_filepath);
            if (string.IsNullOrWhiteSpace(json)) return new();
            var doc = JsonSerializer.Deserialize<PineScriptDocument>(json, Options);
            return (doc?.Scripts ?? new())
                .Where(s => s is not null && !string.IsNullOrEmpty(s.Id) && PineIndicatorProvider.IsValidScriptId(s.Id))
                .GroupBy(s => s.Id, StringComparer.Ordinal).Select(g => g.First())
                .Select(s => s with { Name = s.Name ?? "", Source = s.Source ?? "" })
                .ToList();
        }
        catch (JsonException ex)
        {
            // Moved aside, not deleted: the user's pasted source is in it.
            _logger?.LogWarning("Imported Pine scripts file did not parse ({Type}); quarantined.", ex.GetType().Name);
            CorruptFileQuarantine.MoveAside(_filepath, ex);
            return new();
        }
        catch (Exception ex)
        {
            _logger?.LogWarning("Imported Pine scripts read failed ({Type}).", ex.GetType().Name);
            ok = false;
            return new();
        }
    }
}
