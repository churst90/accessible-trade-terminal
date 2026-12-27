using System.Globalization;
using System.Security.Cryptography;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.PineScript.Syntax;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Core.Services.Strategies;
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

/// <summary>The outcome of adding, replacing or deleting a library. <see cref="Rebuilt"/> holds the
/// codes of the scripts that import something and were loaded again, so charts using them recalculate.</summary>
public sealed record PineLibraryResult(PineLibraryRecord? Library, string? Error, bool Replaced, IReadOnlyList<string> Rebuilt)
{
    public bool Ok => Error is null;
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
public sealed class PineScriptLibrary : IPineLibrarySource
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
    private readonly PineLowerBarSource? _lowerBars;
    private readonly PineRunTurns? _turns;
    private readonly PineAccountLimits? _limits;
    private readonly object _sync = new();
    private readonly List<PineScriptEntry> _entries = new();
    private readonly List<PineLibraryRecord> _libraries = new();
    private readonly Dictionary<string, PineScriptLog> _logs = new(StringComparer.Ordinal);
    private bool _loaded;

    public PineScriptLibrary(PineScriptStore store, IRuntimeIndicatorRegistry registry,
        IEventBus? eventBus = null, IJournalService? journal = null,
        ILogger<PineScriptLibrary>? logger = null, TimeProvider? time = null,
        IMultiTimeframeDataService? bars = null, IDataService? venues = null, PineRunTurns? turns = null,
        PineAccountLimits? limits = null)
    {
        // What a website account keeps (null on the desktop).
        _limits = limits;
        // The website's shared turns (null on the desktop, where scripts run straight away).
        _turns = turns;
        _store = store;
        _registry = registry;
        _eventBus = eventBus;
        _journal = journal;
        _logger = logger;
        _time = time ?? TimeProvider.System;
        // The chart symbol's bars at other timeframes, and other symbols' bars from the connected venues.
        _lowerBars = bars is null ? null
            : new PineLowerBarSource(bars, eventBus, venues: venues is null ? null : new DataServiceVenueCatalog(venues));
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

    // A website account's limits (none on the desktop), then the runs a minute that a Check counts against:
    // adding or changing a script runs it once on made-up bars to check it.
    private string? RefuseLocked(string source, bool adding)
    {
        if (_limits is { } limits)
        {
            if (adding && limits.RefuseAnother(_entries.Count + _libraries.Count) is { } full) return full;
            if (limits.RefuseSource(source) is { } tooLong) return tooLong;
        }
        if (_turns is { Enabled: false }) return PineRunTurns.PausedCheckSentence;
        if (_turns is { } turns && !turns.TryCountRun(PineRunTurns.CheckKey, out var wait))
            return PineRunTurns.CheckWaitSentence(wait);
        return null;
    }

    /// <summary>Said once a visit, the first time a guest adds a script or library.</summary>
    public const string GuestNotKeptSentence =
        "You are not signed in, so this script is kept only for this visit, with the rest of your guest setup. To keep it, press F12 and sign in from Settings.";

    private bool _toldGuest;

    // Before the panel says the script was added: both are queued, neither cuts the other off.
    private void TellGuestOnce()
    {
        if (_limits is not { Keeps: false }) return;
        lock (_sync)
        {
            if (_toldGuest) return;
            _toldGuest = true;
        }
        _eventBus?.Publish(new FeedbackRequestEvent(FeedbackType.Info, GuestNotKeptSentence,
            Interrupt: false, IsUserInitiated: false, Channel: SpeechChannel.Interface));
    }

    // A guest's are written too, into their guest folder: kept for the visit with the rest of their setup,
    // so a reload brings back the scripts its chart names, and deleted with it.
    private bool SaveLocked(List<PineScriptEntry> next) => _store.Save(next.Select(e => e.Record).ToList());

    private bool SaveLibrariesLocked(List<PineLibraryRecord> next) => _store.SaveLibraries(next);

    public PineScriptEntry? Find(string idOrCode)
    {
        string id = StripPrefix(idOrCode);
        lock (_sync) return _entries.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.Ordinal));
    }

    /// <summary>
    /// The pause sentence when the website has paused Pine scripts and one of <paramref name="codes"/> is a
    /// script of this visitor's, else null. For the resume sentence: a restored script's run comes before the
    /// page can speak, and the website keeps only the last sentence said before then, so its own was lost.
    /// </summary>
    public string? PausedNotice(IEnumerable<string?> codes)
    {
        if (_turns is not { Enabled: false } turns) return null;
        lock (_sync)
        {
            if (!codes.Any(c => _entries.Any(e => e.IsRunning && string.Equals(e.Code, c, StringComparison.OrdinalIgnoreCase))))
                return null;
        }
        turns.PausedWasSaid();
        return PineRunTurns.PausedOnResumeSentence;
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
            // Libraries first: a script that imports one is checked against them.
            _libraries.AddRange(_store.LoadLibraries());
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
        if (result.Ok) TellGuestOnce();
        if (result.Ok) Changed?.Invoke();
        return result;
    }

    private PineSaveResult AddLocked(string source)
    {
        lock (_sync)
        {
            if (RefuseLocked(source, adding: true) is { } refused) return new(null, refused);
            string id = ExportedId(source) is { } kept && !_entries.Any(e => e.Id == kept) ? kept : NewId();
            var provider = new PineIndicatorProvider(source, _eventBus, _journal, scriptId: id, log: LogLocked(id), libraries: this, lowerBars: _lowerBars) { Turns = _turns };
            if (!provider.CanRun)
            {
                _logs.Remove(id);
                return new(null, Why(provider));
            }
            var now = _time.GetUtcNow().UtcDateTime;
            var record = new PineScriptRecord(id, provider.Name, source, now, now);
            var entry = new PineScriptEntry(record, provider, null);
            var next = _entries.Append(entry).ToList();
            if (!SaveLocked(next))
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
            if (RefuseLocked(source, adding: false) is { } refused) return new(null, refused);
            var old = _entries[i];
            var provider = new PineIndicatorProvider(source, _eventBus, _journal, scriptId: old.Id, log: LogLocked(old.Id), libraries: this, lowerBars: _lowerBars) { Turns = _turns };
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
            if (!SaveLocked(next))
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
            if (!SaveLocked(next)) return false;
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
            var provider = new PineIndicatorProvider(record.Source, _eventBus, _journal, scriptId: record.Id, log: LogLocked(record.Id), libraries: this, lowerBars: _lowerBars) { Turns = _turns };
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

    public IReadOnlyList<PineLibraryRecord> Libraries
    {
        get { lock (_sync) return _libraries.ToList(); }
    }

    /// <summary>A saved library's source, by author, name and version without regard to case.</summary>
    public string? FindSource(string user, string name, int version)
    {
        string path = PineLibrarySourceMap.Key(user, name, version);
        lock (_sync) return FindLibraryLocked(path)?.Source;
    }

    private PineLibraryRecord? FindLibraryLocked(string path) =>
        _libraries.FirstOrDefault(l => string.Equals(l.Path, path, StringComparison.OrdinalIgnoreCase));

    /// <summary>"cody/MathLib version 1", as the binder names a library.</summary>
    public static string LibraryName(PineLibraryRecord library) =>
        $"{library.User}/{library.Name} version {library.Version.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>Reads an import path as a script spells it: "LuxAlgo/MathHelpers/2", with or without
    /// "import" before it and "as alias" after it.</summary>
    public static bool TryReadImportPath(string? text, out string user, out string name, out int version, out string? error)
    {
        user = name = "";
        version = 0;
        string t = (text ?? "").Trim();
        if (t.Length == 0)
        {
            error = "Type the library's import path, for example LuxAlgo/MathHelpers/2.";
            return false;
        }
        if (!t.StartsWith("import ", StringComparison.Ordinal)) t = "import " + t;
        var tree = PineParser.Parse("//@version=6\n" + t);
        if (tree.Diagnostics.Count > 0 || tree.Statements.Count != 1 || tree.Statements[0] is not PineImportStatement import)
        {
            error = "An import path is the author, the library's name and its version, with slashes between, " +
                    "for example LuxAlgo/MathHelpers/2.";
            return false;
        }
        user = import.User;
        name = import.Library;
        version = import.Version;
        error = null;
        return true;
    }

    /// <summary>What a library offers a script, in source order: "triple", "method twice", "type Pair",
    /// "enum Side". Overloads are named once.</summary>
    public static IReadOnlyList<string> ExportNames(PineLibraryRecord library)
    {
        var names = new List<string>();
        foreach (var statement in PineParser.Parse(library.Source).Statements)
        {
            string? name = statement switch
            {
                PineFunctionDeclaration { Export: true, Method: true } f => "method " + f.Name,
                PineFunctionDeclaration { Export: true } f => f.Name,
                PineTypeDeclaration { Export: true } t => "type " + t.Name,
                PineEnumDeclaration { Export: true } e => "enum " + e.Name,
                _ => null,
            };
            if (name is not null && !names.Contains(name)) names.Add(name);
        }
        return names;
    }

    /// <summary>The import paths a source names that are not in the library list, in source order.</summary>
    public IReadOnlyList<string> MissingImports(string? source)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(source) || !source.Contains("import", StringComparison.Ordinal)) return result;
        foreach (var import in PineParser.Parse(source).Statements.OfType<PineImportStatement>())
        {
            string path = PineLibrarySourceMap.Key(import.User, import.Library, import.Version);
            if (FindSource(import.User, import.Library, import.Version) is null && !result.Contains(path, StringComparer.OrdinalIgnoreCase))
                result.Add(path);
        }
        return result;
    }

    /// <summary>The names of the saved scripts that import the library directly.</summary>
    public IReadOnlyList<string> ScriptsImporting(PineLibraryRecord library)
    {
        lock (_sync)
            return _entries.Where(e => Imports(e.Record.Source).Contains(library.Path, StringComparer.OrdinalIgnoreCase))
                .Select(e => e.Name).ToList();
    }

    private static IEnumerable<string> Imports(string source) =>
        source.Contains("import", StringComparison.Ordinal)
            ? PineParser.Parse(source).Statements.OfType<PineImportStatement>()
                .Select(i => PineLibrarySourceMap.Key(i.User, i.Library, i.Version))
            : Enumerable.Empty<string>();

    /// <summary>
    /// Checks a pasted library and saves it under its import path, replacing one saved under the same
    /// path. Refused, with nothing saved, when the path cannot be read, the source is not a library
    /// that checks, or the library's own title is not the path's name (TradingView imports a library
    /// by its title). Every saved script that imports something is loaded again.
    /// </summary>
    public PineLibraryResult AddLibrary(string importPath, string source)
    {
        var result = AddLibraryLocked(importPath, source);
        if (result.Ok) TellGuestOnce();
        if (result.Ok) Changed?.Invoke();
        return result;
    }

    private PineLibraryResult AddLibraryLocked(string importPath, string source)
    {
        static PineLibraryResult Fail(string error) => new(null, error, false, Array.Empty<string>());
        if (!TryReadImportPath(importPath, out string user, out string name, out int version, out string? pathError))
            return Fail(pathError!);
        if (string.IsNullOrWhiteSpace(source)) return Fail("Paste the library's source first.");
        if (_limits?.RefuseSource(source) is { } tooLong) return Fail(tooLong);

        var tree = PineParser.Parse(source);
        if (tree.Diagnostics.Count > 0)
        {
            var d = tree.Diagnostics.OrderBy(x => x.Span.Start).First();
            return Fail($"Line {d.Span.Line}, column {d.Span.Column}: {d.Message}");
        }
        lock (_sync)
        {
            var bound = PineBinder.Bind(tree, this);
            if (bound.Kind != PineScriptKind.Library)
                return Fail("This source is not a library: a library's script declares library(...) where an indicator declares indicator(...).");
            if (bound.Diagnostics.Count > 0)
            {
                var d = bound.Diagnostics[0];
                return Fail($"Line {d.Span.Line}, column {d.Span.Column}: {d.Message}");
            }
            string? title = LibraryTitle(tree);
            if (title is not null && !string.Equals(title, name, StringComparison.OrdinalIgnoreCase))
                return Fail($"This library is called {title}, so scripts import it as {user}/{title}/{version.ToString(CultureInfo.InvariantCulture)}, not with the name {name}.");

            string path = PineLibrarySourceMap.Key(user, name, version);
            var now = _time.GetUtcNow().UtcDateTime;
            var old = FindLibraryLocked(path);
            if (RefuseLocked(source, adding: old is null) is { } refused) return Fail(refused);
            var record = old is null
                ? new PineLibraryRecord(user, title ?? name, version, source, now, now)
                : old with { Source = source, UpdatedUtc = now };
            var next = _libraries.ToList();
            if (old is null) next.Add(record);
            else next[next.IndexOf(old)] = record;
            if (!SaveLibrariesLocked(next))
                return Fail(old is null
                    ? "The library could not be saved, so it was not added."
                    : "The library could not be saved. The old source is still in use.");
            _libraries.Clear();
            _libraries.AddRange(next);
            return new(record, null, old is not null, RebuildImportingLocked());
        }
    }

    /// <summary>Removes a library. Scripts that import it stop running and say why.</summary>
    public PineLibraryResult DeleteLibrary(string importPath)
    {
        PineLibraryResult result;
        lock (_sync)
        {
            if (!TryReadImportPath(importPath, out string user, out string name, out int version, out _) ||
                FindLibraryLocked(PineLibrarySourceMap.Key(user, name, version)) is not { } old)
                return new(null, "That library is no longer in your library list.", false, Array.Empty<string>());
            var next = _libraries.Where(l => !ReferenceEquals(l, old)).ToList();
            if (!SaveLibrariesLocked(next))
                return new(old, "The library list could not be saved, so the library was not deleted.", false, Array.Empty<string>());
            _libraries.Remove(old);
            result = new(old, null, false, RebuildImportingLocked());
        }
        Changed?.Invoke();
        return result;
    }

    // Callers hold _sync. A library can be imported through another, so every script with an import
    // is loaded again; a script without one cannot be touched by a library.
    private List<string> RebuildImportingLocked()
    {
        var rebuilt = new List<string>();
        for (int i = 0; i < _entries.Count; i++)
        {
            var old = _entries[i];
            if (!Imports(old.Record.Source).Any()) continue;
            var entry = Build(old.Record);
            if (old.IsRunning) _registry.Unregister(old.Code);
            _entries[i] = entry;
            if (entry.Provider is { } provider) _registry.Register(provider);
            rebuilt.Add(entry.Code);
        }
        return rebuilt;
    }

    private static string? LibraryTitle(PineSyntaxTree tree)
    {
        foreach (var statement in tree.Statements)
        {
            if (statement is not PineExpressionStatement { Expression: PineCallExpression { Callee: PineNameExpression { Name: "library" } } call })
                continue;
            foreach (var arg in call.Arguments)
                if ((arg.Name is null || arg.Name == "title") &&
                    arg.Value is PineLiteralExpression { Kind: PineLiteralKind.String, Value: string title })
                    return title;
            return null;
        }
        return null;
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
