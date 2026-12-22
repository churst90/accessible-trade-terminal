using System.Globalization;
using System.Security.Cryptography;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Indicators;
using Microsoft.Extensions.Logging;

namespace AccessibleTrader.Core.PineScript.Host;

/// <summary>A saved script as the terminal holds it now: the record, and either the provider
/// that runs it or the sentence saying why it does not.</summary>
public sealed record PineScriptEntry(PineScriptRecord Record, PineIndicatorProvider? Provider, string? LoadError)
{
    public string Id => Record.Id;
    public string Code => PineIndicatorProvider.CodePrefix + Record.Id;
    public string Name => Provider?.Name ?? (string.IsNullOrWhiteSpace(Record.Name) ? "Pine Script" : Record.Name);
    public bool IsRunning => Provider is not null;
}

/// <summary>The outcome of adding or saving a script. On failure nothing was saved or
/// registered, and <see cref="Error"/> is the sentence to say.</summary>
public sealed record PineSaveResult(PineScriptEntry? Entry, string? Error)
{
    public bool Ok => Entry is not null && Error is null;
}

/// <summary>
/// The user's imported Pine scripts: saved in <see cref="PineScriptStore"/>, registered in the
/// <see cref="IRuntimeIndicatorRegistry"/> so every chart, the menu and the strategy builder find
/// them, and loaded again at every start before the workspace is restored (design D7).
///
/// <para>A script that fails to load after an update is kept, never deleted: its entry carries
/// the reason, and a chart series using it stays on the chart, not running.</para>
///
/// <para>Same lifetime as the registry: singleton on the desktop heads, one per browser circuit
/// (one user) on the hosted terminal, where the store's path is that user's own directory.</para>
/// </summary>
public sealed class PineScriptLibrary
{
    /// <summary>The first line an exported .pine file carries, so the same script pasted back
    /// after a Delete takes its old id and reconnects to saved layouts that still use it.</summary>
    public const string ExportIdPrefix = "// Accessible Trade Terminal script id: ";

    // Above this many failed scripts at a start, one summary sentence replaces the list.
    internal const int MaxNamedLoadFailures = 3;

    private readonly PineScriptStore _store;
    private readonly IRuntimeIndicatorRegistry _registry;
    private readonly IEventBus? _eventBus;
    private readonly IJournalService? _journal;
    private readonly ILogger<PineScriptLibrary>? _logger;
    private readonly TimeProvider _time;
    private readonly object _sync = new();
    private readonly List<PineScriptEntry> _entries = new();
    private readonly Dictionary<string, PineScriptLog> _logs = new(StringComparer.Ordinal);
    private bool _loaded;

    public PineScriptLibrary(PineScriptStore store, IRuntimeIndicatorRegistry registry,
        IEventBus? eventBus = null, IJournalService? journal = null,
        ILogger<PineScriptLibrary>? logger = null, TimeProvider? time = null)
    {
        _store = store;
        _registry = registry;
        _eventBus = eventBus;
        _journal = journal;
        _logger = logger;
        _time = time ?? TimeProvider.System;
    }

    public event Action? Changed;

    public IReadOnlyList<PineScriptEntry> Scripts
    {
        get { lock (_sync) return _entries.ToList(); }
    }

    /// <summary>The script's log.* messages. One log per id for the session: an edit keeps it.</summary>
    public PineScriptLog LogFor(string idOrCode)
    {
        string id = StripPrefix(idOrCode);
        lock (_sync) return LogLocked(id);
    }

    public PineScriptEntry? Find(string idOrCode)
    {
        string id = StripPrefix(idOrCode);
        lock (_sync) return _entries.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.Ordinal));
    }

    /// <summary>
    /// Reads the saved scripts and registers every one that loads. Runs once; later calls return
    /// the same failures without reading again. Each failure is said once (named up to
    /// <see cref="MaxNamedLoadFailures"/>, then one summary) and written to the journal.
    /// </summary>
    public IReadOnlyList<PineScriptEntry> LoadAtStartup()
    {
        List<PineScriptEntry> failed;
        lock (_sync)
        {
            if (_loaded) return _entries.Where(e => !e.IsRunning).ToList();
            _loaded = true;
            foreach (var record in _store.Load())
            {
                var entry = Build(record);
                _entries.Add(entry);
                if (entry.Provider is { } provider) _registry.Register(provider);
            }
            failed = _entries.Where(e => !e.IsRunning).ToList();
        }
        foreach (var f in failed)
        {
            _logger?.LogWarning("Imported Pine script {Id} did not load.", f.Id);
            _journal?.Add(new JournalEntry(_time.GetUtcNow().UtcDateTime, JournalEntryKind.Error, "Pine Script",
                null, $"{f.Name} is not running: {TrimStop(f.LoadError)}."));
        }
        if (failed.Count > 0) Say(LoadFailureSentence(failed), FeedbackType.Error);
        Changed?.Invoke();
        return failed;
    }

    internal static string LoadFailureSentence(IReadOnlyList<PineScriptEntry> failed)
    {
        if (failed.Count > MaxNamedLoadFailures)
            return $"{failed.Count.ToString(CultureInfo.InvariantCulture)} scripts are not running. " +
                   "Their names are marked in the series list.";
        return string.Join(" ", failed.Select(f => $"{f.Name} is not running: {TrimStop(f.LoadError)}."));
    }

    /// <summary>Saves a new script and registers it. A script that cannot run is refused, so
    /// the list only ever gains scripts that worked when they were added.</summary>
    public PineSaveResult Add(string source)
    {
        var result = AddLocked(source);
        if (result.Ok) Changed?.Invoke();
        return result;
    }

    private PineSaveResult AddLocked(string source)
    {
        lock (_sync)
        {
            string id = ExportedId(source) is { } kept && !_entries.Any(e => e.Id == kept) ? kept : NewId();
            var provider = new PineIndicatorProvider(source, _eventBus, _journal, scriptId: id, log: LogLocked(id));
            if (!provider.CanRun)
            {
                _logs.Remove(id);
                return new(null, Why(provider));
            }
            var now = _time.GetUtcNow().UtcDateTime;
            var record = new PineScriptRecord(id, provider.Name, source, now, now);
            var entry = new PineScriptEntry(record, provider, null);
            var next = _entries.Append(entry).ToList();
            if (!_store.Save(next.Select(e => e.Record).ToList()))
            {
                _logs.Remove(id);
                return new(null, "The script could not be saved, so it was not added.");
            }
            _entries.Add(entry);
            _registry.Register(provider);
            return new(entry, null);
        }
    }

    /// <summary>Replaces a script's source under the same id: the charts using it keep it and
    /// recalculate with the new source on their next run. A source that cannot run is refused
    /// and the old one keeps running.</summary>
    public PineSaveResult UpdateSource(string id, string source)
    {
        var result = UpdateLocked(id, source);
        if (result.Ok) Changed?.Invoke();
        return result;
    }

    private PineSaveResult UpdateLocked(string id, string source)
    {
        lock (_sync)
        {
            int i = _entries.FindIndex(e => e.Id == StripPrefix(id));
            if (i < 0) return new(null, "That script is no longer in your imported scripts.");
            var old = _entries[i];
            var provider = new PineIndicatorProvider(source, _eventBus, _journal, scriptId: old.Id, log: LogLocked(old.Id));
            if (!provider.CanRun) return new(null, Why(provider));
            var record = old.Record with
            {
                Name = provider.Name,
                Source = source,
                UpdatedUtc = _time.GetUtcNow().UtcDateTime,
            };
            var entry = new PineScriptEntry(record, provider, null);
            var next = _entries.ToList();
            next[i] = entry;
            if (!_store.Save(next.Select(e => e.Record).ToList()))
                return new(null, "The changes could not be saved. The old source is still running.");
            _entries[i] = entry;
            // Unregister first: Register alone would leave the old provider in the registry's
            // list of providers, where the menu and the strategy builder would still offer it.
            _registry.Unregister(entry.Code);
            _registry.Register(provider);
            return new(entry, null);
        }
    }

    /// <summary>Removes the script from the list and the registry. Charts that still use it keep
    /// the series, not running. Returns false when it was not there or the file could not be
    /// written, in which case nothing changed.</summary>
    public bool Delete(string id)
    {
        lock (_sync)
        {
            int i = _entries.FindIndex(e => e.Id == StripPrefix(id));
            if (i < 0) return false;
            var next = _entries.ToList();
            next.RemoveAt(i);
            if (!_store.Save(next.Select(e => e.Record).ToList())) return false;
            var gone = _entries[i];
            _entries.RemoveAt(i);
            _registry.Unregister(gone.Code);
            _logs.Remove(gone.Id);
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// For a series whose code is a Pine script's: true and the reason when that script cannot
    /// run here, either because it failed to load or because it is not in the list at all
    /// (deleted, or saved in a layout from another machine). False for every other code.
    /// </summary>
    public bool TryGetNotRunning(string? code, out string reason)
    {
        reason = "";
        if (!PineSpeech.IsPineCode(code)) return false;
        var entry = Find(code!);
        if (entry is null)
        {
            if (_registry.TryGet(code!, out var live) && live is not null) return false;
            reason = "the script is not in your imported scripts";
            return true;
        }
        if (entry.IsRunning) return false;
        reason = TrimStop(entry.LoadError);
        return true;
    }

    /// <summary>The text an Export writes: the id line, then the source without an older id line.</summary>
    public static string ExportText(PineScriptEntry entry)
    {
        var lines = entry.Record.Source.Replace("\r\n", "\n").Split('\n').ToList();
        if (lines.Count > 0 && lines[0].StartsWith(ExportIdPrefix, StringComparison.Ordinal)) lines.RemoveAt(0);
        return ExportIdPrefix + entry.Id + "\n" + string.Join("\n", lines);
    }

    /// <summary>The id an exported file names on its first line, when it is a valid one.</summary>
    public static string? ExportedId(string? source)
    {
        if (string.IsNullOrEmpty(source)) return null;
        int end = source.IndexOf('\n');
        string first = (end < 0 ? source : source[..end]).TrimEnd('\r');
        if (!first.StartsWith(ExportIdPrefix, StringComparison.Ordinal)) return null;
        string id = first[ExportIdPrefix.Length..].Trim();
        return PineIndicatorProvider.IsValidScriptId(id) ? id : null;
    }

    /// <summary>Why a checked script cannot run, as one sentence: the first problem by place.</summary>
    public static string Why(PineIndicatorProvider provider)
    {
        if (provider.Diagnostics.Count > 0)
            return PineIndicatorProvider.CompileErrorSentence(provider.Title, provider.Diagnostics);
        if (provider.Unsupported.Count > 0)
        {
            var u = provider.Unsupported.OrderBy(x => x.Span.Line).ThenBy(x => x.Span.Column).First();
            return $"Line {u.Span.Line}, column {u.Span.Column}: {u.Message}";
        }
        return string.IsNullOrWhiteSpace(provider.Source) ? "There is no script." : "The script draws nothing.";
    }

    private PineScriptEntry Build(PineScriptRecord record)
    {
        try
        {
            var provider = new PineIndicatorProvider(record.Source, _eventBus, _journal, scriptId: record.Id, log: LogLocked(record.Id));
            return provider.CanRun
                ? new PineScriptEntry(record with { Name = provider.Name }, provider, null)
                : new PineScriptEntry(record, null, Why(provider));
        }
        catch (Exception ex)
        {
            // A script that once ran must not take the start of the terminal down with it.
            _logger?.LogWarning(ex, "Imported Pine script {Id} threw while loading.", record.Id);
            return new PineScriptEntry(record, null, "The terminal could not load it.");
        }
    }

    // Callers hold _sync.
    private PineScriptLog LogLocked(string id)
    {
        if (!_logs.TryGetValue(id, out var log)) _logs[id] = log = new PineScriptLog();
        return log;
    }

    private string NewId()
    {
        while (true)
        {
            string id = Convert.ToHexString(RandomNumberGenerator.GetBytes(4));
            if (!_entries.Any(e => e.Id == id) && !_registry.TryGet(PineIndicatorProvider.CodePrefix + id, out _))
                return id;
        }
    }

    private static string StripPrefix(string idOrCode) =>
        idOrCode.StartsWith(PineIndicatorProvider.CodePrefix, StringComparison.OrdinalIgnoreCase)
            ? idOrCode[PineIndicatorProvider.CodePrefix.Length..].ToUpperInvariant()
            : idOrCode.ToUpperInvariant();

    private static string TrimStop(string? s) => (s ?? "").Trim().TrimEnd('.');

    private void Say(string sentence, FeedbackType type) =>
        _eventBus?.Publish(new FeedbackRequestEvent(type, sentence, false, false, Channel: SpeechChannel.Interface));
}
