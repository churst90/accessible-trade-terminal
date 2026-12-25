using System.Collections.Concurrent;
using System.Text.Json;
using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.Services;
using Microsoft.Extensions.Logging;

namespace AccessibleTrader.Core.PineScript.Host;

/// <summary>One imported Pine script as saved: the source the user pasted, its stable id and
/// the name it had when it last loaded. Input values are not here; each chart keeps its own in
/// the series' parameters, as for a built-in indicator.</summary>
public sealed record PineScriptRecord(string Id, string Name, string Source, DateTime AddedUtc, DateTime UpdatedUtc);

/// <summary>One library as saved: its import path (author, name and version as an <c>import</c>
/// statement spells them) and the source the user pasted.</summary>
public sealed record PineLibraryRecord(string User, string Name, int Version, string Source, DateTime AddedUtc, DateTime UpdatedUtc)
{
    public string Path => PineLibrarySourceMap.Key(User, Name, Version);
}

// Libraries were added after version 1 without changing it: an older terminal ignores the list, though
// it drops it if it saves a script (written in CHANGES).
internal sealed record PineScriptDocument(int Version, List<PineScriptRecord> Scripts, List<PineLibraryRecord>? Libraries = null);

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
        lock (_gate) return ReadUnlocked(out _, out _);
    }

    public IReadOnlyList<PineLibraryRecord> LoadLibraries()
    {
        lock (_gate)
        {
            ReadUnlocked(out _, out var libraries);
            return libraries;
        }
    }

    /// <summary>Writes the whole list of scripts, keeping the libraries. Returns false, writing nothing,
    /// when the existing file could not be read: a read error must never turn into an empty list that
    /// overwrites the scripts.</summary>
    public bool Save(IReadOnlyList<PineScriptRecord> scripts) => Write(scripts, null);

    /// <summary>Writes the whole list of libraries, keeping the scripts; false as for <see cref="Save"/>.</summary>
    public bool SaveLibraries(IReadOnlyList<PineLibraryRecord> libraries) => Write(null, libraries);

    private bool Write(IReadOnlyList<PineScriptRecord>? scripts, IReadOnlyList<PineLibraryRecord>? libraries)
    {
        lock (_gate)
        {
            var oldScripts = ReadUnlocked(out bool readable, out var oldLibraries);
            if (!readable) return false;
            try
            {
                var doc = new PineScriptDocument(CurrentVersion, (scripts ?? oldScripts).ToList(),
                    (libraries ?? oldLibraries).ToList());
                string json = JsonSerializer.Serialize(doc, Options);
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

    private List<PineScriptRecord> ReadUnlocked(out bool ok, out List<PineLibraryRecord> libraries)
    {
        ok = true;
        libraries = new();
        try
        {
            if (!File.Exists(_filepath)) return new();
            string json = File.ReadAllText(_filepath);
            if (string.IsNullOrWhiteSpace(json)) return new();
            var doc = JsonSerializer.Deserialize<PineScriptDocument>(json, Options);
            libraries = (doc?.Libraries ?? new())
                .Where(l => l is not null && !string.IsNullOrWhiteSpace(l.User) && !string.IsNullOrWhiteSpace(l.Name) && l.Version > 0)
                .GroupBy(l => l.Path, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                .Select(l => l with { Source = l.Source ?? "" })
                .ToList();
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
