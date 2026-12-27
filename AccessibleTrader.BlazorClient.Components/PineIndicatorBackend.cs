using System.Text;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Sdk.Models;
using Microsoft.JSInterop;

namespace AccessibleTrader.BlazorClient.Components;

public sealed class PineIndicatorBackend : IIndicatorBackend
{
    private readonly PineScriptLibrary _library;
    private readonly IEventBus _eventBus;
    private readonly IJournalService _journal;
    private readonly ISeriesManagementService _seriesManager;
    private readonly IWorkspaceStore _store;
    private readonly IJSRuntime _js;

    private PineScriptEntry? _pendingEntry;
    private IndicatorMetadata? _pendingMeta;
    private bool _pendingAddedNew;

    public PineIndicatorBackend(PineScriptLibrary library, IEventBus eventBus, IJournalService journal,
        ISeriesManagementService seriesManager, IWorkspaceStore store, IJSRuntime js)
    {
        _library = library;
        _eventBus = eventBus;
        _journal = journal;
        _seriesManager = seriesManager;
        _store = store;
        _js = js;
    }

    public string Language => "pine";
    public string TabName => "Pine Script";
    public string NewSourceLabel => "Source of a new Pine indicator";
    public string ListHeading => "Saved Pine indicators";
    public bool SupportsLog => true;
    public event Action? Changed { add => _library.Changed += value; remove => _library.Changed -= value; }

    public IReadOnlyList<IndicatorScriptItem> Items =>
        _library.Scripts.Select(e => new IndicatorScriptItem(
            e.Id, e.Name, e.Code, e.Record.Source, e.IsRunning, e.LoadError)).ToList();

    public IndicatorScriptItem? Find(string id)
    {
        var e = _library.Find(id);
        return e is null ? null : new IndicatorScriptItem(
            e.Id, e.Name, e.Code, e.Record.Source, e.IsRunning, e.LoadError);
    }

    public IReadOnlyList<string> ChartNames(string code) =>
        IndicatorBackendText.ChartNames(_store, code);

    public PineScriptLog? LogFor(string id) => _library.LogFor(id);

    public string? ViewLogGate() => null;

    // "labels", "lines and labels", "lines, labels and boxes".
    private static string KindList(IReadOnlyList<string> kinds) =>
        kinds.Count == 1 ? kinds[0] : $"{string.Join(", ", kinds.Take(kinds.Count - 1))} and {kinds[^1]}";

    public Task<IndicatorCheckOutcome> CheckAsync(string source)
    {
        // The kind comes from the declaration call alone, so the libraries are not bound here.
        var kind = PineCompiler.Check(source).Kind;
        if (kind == PineScriptKind.Strategy)
            return Task.FromResult(new IndicatorCheckOutcome(false, null,
                Array.Empty<IndicatorProblem>(), Array.Empty<string>(), Array.Empty<string>(),
                null, "Strategies are not supported yet."));
        if (kind == PineScriptKind.Library)
            return Task.FromResult(new IndicatorCheckOutcome(false, null,
                Array.Empty<IndicatorProblem>(), Array.Empty<string>(), Array.Empty<string>(),
                null, "This is a library, which is not added to a chart. Add it under Pine libraries, with its import path, " +
                      "and a script that imports it can use it."));

        var provider = new PineIndicatorProvider(source, _eventBus, _journal, libraries: _library);
        if (provider.Diagnostics.Count > 0 || provider.Unsupported.Count > 0)
        {
            string[] lines = IndicatorBackendText.SourceLines(source);
            var problems = new List<IndicatorProblem>();
            foreach (var d in provider.Diagnostics.OrderBy(d => d.Span.Line).ThenBy(d => d.Span.Column))
                problems.Add(IndicatorBackendText.MakeProblem(lines, d.Span.Line, d.Span.Column, d.Message));
            foreach (var u in provider.Unsupported.OrderBy(u => u.Span.Line).ThenBy(u => u.Span.Column))
                problems.Add(IndicatorBackendText.MakeProblem(lines, u.Span.Line, u.Span.Column, u.Message));
            return Task.FromResult(new IndicatorCheckOutcome(false, provider.Title, problems,
                Array.Empty<string>(), Array.Empty<string>(), null, null));
        }

        var meta = provider.GetIndicators().FirstOrDefault();
        if (!provider.CanRun || meta is null || meta.Components.Count == 0)
        {
            string title = provider.Title ?? "Pine Script";
            return Task.FromResult(new IndicatorCheckOutcome(false, title,
                Array.Empty<IndicatorProblem>(), Array.Empty<string>(), Array.Empty<string>(),
                null, $"{title} draws nothing. Nothing to add."));
        }

        string kindWord = kind switch
        {
            PineScriptKind.Strategy => "strategy",
            PineScriptKind.Library => "library",
            _ => "indicator",
        };
        var passCounts = BuildPassCounts(provider, meta);
        var reads = ReadsClauses(provider);
        var drawItems = BuildDrawItems(provider, meta);
        drawItems.AddRange(reads);
        // The accessibility lead (2026-12-26): a count says where its list is.
        if (reads.Count > 0) reads[^1] += ", listed under Other symbols and rates";
        passCounts.AddRange(reads);
        string counts = string.Join(", ", passCounts);
        string pass = $"{provider.Title ?? provider.Name}, version {provider.Version} {kindWord}: {counts}. Ready to add.";
        return Task.FromResult(new IndicatorCheckOutcome(true, provider.Title,
            Array.Empty<IndicatorProblem>(), drawItems, Array.Empty<string>(), pass, null, OtherSymbolItems(provider)));
    }

    public async Task<IndicatorSaveOutcome> SaveAsync(string? id, string source)
    {
        var check = await CheckAsync(source).ConfigureAwait(false);
        if (!check.Ok)
        {
            string? error = check.Problems.Count == 0 ? check.FailureSentence : null;
            return new IndicatorSaveOutcome(false, null, null, false, _library.Scripts.Count, 0,
                check.Problems, error);
        }

        if (id == null)
        {
            var added = _library.Add(source);
            if (!added.Ok)
                return new IndicatorSaveOutcome(false, null, null, false, _library.Scripts.Count, 0,
                    Array.Empty<IndicatorProblem>(), added.Error ?? "The script could not be saved.");
            return new IndicatorSaveOutcome(true, added.Entry!.Id, added.Entry.Name, true,
                _library.Scripts.Count, 0, Array.Empty<IndicatorProblem>(), null);
        }

        var old = _library.Find(id);
        var result = _library.UpdateSource(id, source);
        if (!result.Ok)
            return new IndicatorSaveOutcome(false, null, null, false, _library.Scripts.Count, 0,
                Array.Empty<IndicatorProblem>(), result.Error ?? "The script could not be saved.");
        int charts = _seriesManager.RebuildSeriesOf(result.Entry!.Code);
        if (old != null && !string.Equals(old.Code, result.Entry.Code, StringComparison.OrdinalIgnoreCase))
            charts += _seriesManager.RebuildSeriesOf(old.Code);
        return new IndicatorSaveOutcome(true, result.Entry.Id, result.Entry.Name, false,
            _library.Scripts.Count, charts, Array.Empty<IndicatorProblem>(), null);
    }

    public async Task<IndicatorAddOutcome> AddToChartAsync(string? id, string source)
    {
        IndicatorSaveOutcome saved;
        string key = Key(source);
        var duplicate = id == null
            ? _library.Scripts.FirstOrDefault(e => Key(e.Record.Source) == key)
            : null;
        if (duplicate != null)
        {
            saved = new IndicatorSaveOutcome(true, duplicate.Id, duplicate.Name, false,
                _library.Scripts.Count, 0, Array.Empty<IndicatorProblem>(), null);
        }
        else
        {
            saved = await SaveAsync(id, source).ConfigureAwait(false);
        }
        if (!saved.Ok)
        {
            var check = saved.Problems.Count > 0
                ? new IndicatorCheckOutcome(false, null, saved.Problems, Array.Empty<string>(),
                    Array.Empty<string>(), null, saved.Error)
                : null;
            return new IndicatorAddOutcome(false, false, null,
                saved.Error ?? "The indicator could not be saved.", null, check,
                Array.Empty<IndicatorParameterMetadata>(), 0, false);
        }

        var entry = _library.Find(saved.EntryId!);
        if (entry?.Provider is null)
        {
            string fail = $"Could not add {entry?.Name ?? "the script"}: {entry?.LoadError}";
            return new IndicatorAddOutcome(false, false, entry?.Name, fail, null, null,
                Array.Empty<IndicatorParameterMetadata>(), 0, false);
        }
        var provider = entry.Provider;
        var meta = provider.GetIndicators().SingleOrDefault();
        if (meta is null)
        {
            string fail = $"Could not add {entry.Name}: {entry.LoadError}";
            return new IndicatorAddOutcome(false, false, entry.Name, fail, null, null,
                Array.Empty<IndicatorParameterMetadata>(), 0, false);
        }

        var confirm = meta.Parameters.Where(p => p.Confirm).ToList();
        if (confirm.Count > 0)
        {
            _pendingEntry = entry;
            _pendingMeta = meta;
            _pendingAddedNew = saved.IsNew;
            int others = meta.Parameters.Count(p => p.InputKind != null) - confirm.Count;
            return new IndicatorAddOutcome(true, true, entry.Name, null, null, null,
                confirm, others, saved.IsNew) { EntryId = saved.EntryId };
        }
        return FinishAdd(entry, meta, null, saved.IsNew);
    }

    public Task<IndicatorAddOutcome> ConfirmPendingAddAsync(Dictionary<string, object> parameters)
    {
        var entry = _pendingEntry;
        var meta = _pendingMeta;
        bool addedNew = _pendingAddedNew;
        _pendingEntry = null;
        _pendingMeta = null;
        _pendingAddedNew = false;
        if (entry is null || meta is null)
            return Task.FromResult(new IndicatorAddOutcome(false, false, null,
                "The add was cancelled by another action.", null, null,
                Array.Empty<IndicatorParameterMetadata>(), 0, false));
        return Task.FromResult(FinishAdd(entry, meta, parameters, addedNew));
    }

    public Task<string?> CancelPendingAddAsync()
    {
        var entry = _pendingEntry;
        bool addedNew = _pendingAddedNew;
        _pendingEntry = null;
        _pendingMeta = null;
        _pendingAddedNew = false;
        if (entry != null && addedNew) _library.Delete(entry.Id);
        string name = entry?.Name ?? "The script";
        return Task.FromResult<string?>($"Cancelled. {name} was not added.");
    }

    private IndicatorAddOutcome FinishAdd(PineScriptEntry entry, IndicatorMetadata meta,
        Dictionary<string, object>? parameters, bool addedNew)
    {
        var provider = entry.Provider;
        if (provider is null)
            return new IndicatorAddOutcome(false, false, entry.Name,
                $"Could not add {entry.Name}: {entry.LoadError}", null, null,
                Array.Empty<IndicatorParameterMetadata>(), 0, false);
        try
        {
            _seriesManager.RegisterSeriesFromMetadata(meta, parameters);
        }
        catch (PineLimitException full)
        {
            // The website's limit: said as it is, not an error for the journal.
            return new IndicatorAddOutcome(false, false, entry.Name, full.Message, null, null,
                Array.Empty<IndicatorParameterMetadata>(), 0, addedNew);
        }
        catch (Exception ex)
        {
            string fail = $"Could not add {entry.Name}: {ex.Message}";
            _journal.Add(new JournalEntry(DateTime.UtcNow, JournalEntryKind.Error, "Pine Script",
                _store.State.Identity.Symbol, fail));
            return new IndicatorAddOutcome(false, false, entry.Name, fail, null, null,
                Array.Empty<IndicatorParameterMetadata>(), 0, false);
        }
        string sentence = PineIndicatorProvider.AddedSentence(entry.Name, provider.PlotCount, provider.LevelCount);
        return new IndicatorAddOutcome(true, false, entry.Name, null, sentence, null,
            Array.Empty<IndicatorParameterMetadata>(), 0, addedNew);
    }

    public async Task<IndicatorExportOutcome> ExportAsync(string id)
    {
        var entry = _library.Find(id);
        if (entry is null)
            return new IndicatorExportOutcome(false, null, "Choose an indicator from the list first.");
        string file = IndicatorBackendText.SanitiseFileName(entry.Name) + ".pine";
        try
        {
            string text = PineScriptLibrary.ExportText(entry);
            string base64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
            await _js.InvokeVoidAsync("accessibleTrader.downloadBlob", file, base64, "text/plain");
            return new IndicatorExportOutcome(true, entry.Name, null);
        }
        catch
        {
            return new IndicatorExportOutcome(false, entry.Name, $"Could not export {entry.Name}.");
        }
    }

    public string? ImportTrustQuestion(IndicatorImportRead read) => null;

    public async Task<IndicatorImportRead> ReadImportAsync()
    {
        try
        {
            string base64 = await _js.InvokeAsync<string>("accessibleTrader.readFileAsBase64", ".pine,.txt");
            byte[] bytes = Convert.FromBase64String(base64);
            string source = Encoding.UTF8.GetString(bytes);
            return new IndicatorImportRead(source, null, "the file", null);
        }
        catch (Exception ex)
        {
            return new IndicatorImportRead(null, null, null, $"Import failed: {ex.Message}");
        }
    }

    public Task<IndicatorImportSaveOutcome> SaveImportedAsync(string source, string? name)
    {
        string key = Key(source);
        var existing = _library.Scripts.FirstOrDefault(e => Key(e.Record.Source) == key);
        if (existing != null)
            return Task.FromResult(new IndicatorImportSaveOutcome(true, true, existing.Id, existing.Name,
                _library.Scripts.Count, null));

        var added = _library.Add(source);
        if (!added.Ok)
            return Task.FromResult(new IndicatorImportSaveOutcome(false, false, null, null,
                _library.Scripts.Count, added.Error ?? "The script could not be imported."));
        return Task.FromResult(new IndicatorImportSaveOutcome(true, false, added.Entry!.Id,
            added.Entry.Name, _library.Scripts.Count, null));
    }

    public IReadOnlyList<PineLibraryRecord> Libraries => _library.Libraries;

    public IReadOnlyList<string> MissingImports(string? source) => _library.MissingImports(source);

    public IReadOnlyList<string> ScriptsImporting(PineLibraryRecord library) => _library.ScriptsImporting(library);

    /// <summary>Adds or replaces a library; the charts showing a script that imports something recalculate.</summary>
    public (PineLibraryResult Result, int Charts) AddLibrary(string importPath, string source)
    {
        var result = _library.AddLibrary(importPath, source);
        return (result, Recalculate(result));
    }

    public (PineLibraryResult Result, int Charts) DeleteLibrary(string importPath)
    {
        var result = _library.DeleteLibrary(importPath);
        return (result, Recalculate(result));
    }

    private int Recalculate(PineLibraryResult result) =>
        result.Ok ? result.Rebuilt.Sum(code => _seriesManager.RebuildSeriesOf(code)) : 0;

    public Task<IndicatorDeleteOutcome> DeleteAsync(string id)
    {
        var entry = _library.Find(id);
        if (entry is null)
            return Task.FromResult(new IndicatorDeleteOutcome(false, null, _library.Scripts.Count,
                "That script is no longer saved."));
        if (!_library.Delete(entry.Id))
            return Task.FromResult(new IndicatorDeleteOutcome(false, entry.Name, _library.Scripts.Count,
                $"Could not delete {entry.Name}."));
        _seriesManager.RebuildSeriesOf(entry.Code);
        return Task.FromResult(new IndicatorDeleteOutcome(true, entry.Name, _library.Scripts.Count, null));
    }

    private static string Key(string source)
    {
        string norm = IndicatorBackendText.NormalizeSource(source);
        var lines = norm.Split('\n').ToList();
        if (lines.Count > 0 && lines[0].StartsWith(PineScriptLibrary.ExportIdPrefix, StringComparison.Ordinal))
            lines.RemoveAt(0);
        return string.Join("\n", lines);
    }

    private static int InputCount(IndicatorMetadata meta) =>
        meta.Parameters.Count(p => p.InputKind != null);

    private static int KindCount(IndicatorMetadata meta, params string[] kinds) =>
        meta.Components.Count(c => c.PineKind is not null && kinds.Contains(c.PineKind, StringComparer.Ordinal));

    private static List<string> BuildPassCounts(PineIndicatorProvider provider, IndicatorMetadata meta)
    {
        int inputs = InputCount(meta);
        int plots = KindCount(meta, "plot");
        int levels = provider.LevelCount;
        int fills = KindCount(meta, "fill");
        int backgrounds = KindCount(meta, "bgcolor");
        int barColours = KindCount(meta, "barcolor");
        int markers = KindCount(meta, "shape", "char", "arrow");
        int candles = KindCount(meta, "candle");
        int ohlc = KindCount(meta, "ohlcbar");
        int alerts = KindCount(meta, "alert");

        var items = new List<string>();
        if (inputs > 0) items.Add(IndicatorBackendText.Plural(inputs, "input", "inputs"));
        if (plots > 0) items.Add(IndicatorBackendText.Plural(plots, "plot", "plots"));
        if (levels > 0) items.Add(IndicatorBackendText.Plural(levels, "level", "levels"));
        if (fills > 0) items.Add(IndicatorBackendText.Plural(fills, "fill", "fills"));
        if (backgrounds > 0) items.Add(IndicatorBackendText.Plural(backgrounds, "background colour", "background colours"));
        if (barColours > 0) items.Add(IndicatorBackendText.Plural(barColours, "bar colour", "bar colours"));
        if (markers > 0) items.Add(IndicatorBackendText.Plural(markers, "marker", "markers"));
        if (candles > 0) items.Add(IndicatorBackendText.Plural(candles, "script candle", "script candles"));
        if (ohlc > 0) items.Add(IndicatorBackendText.Plural(ohlc, "OHLC bar", "OHLC bars"));
        if (alerts > 0) items.Add(IndicatorBackendText.Plural(alerts, "alert condition", "alert conditions"));
        // Script drawings (Alt+Y) lists them.
        if (provider.DrawnKinds.Count > 0) items.Add("draws " + KindList(provider.DrawnKinds));
        return items;
    }

    // "reads 2 other symbols", "converts to EUR": what the trial run's requests asked for (item 1 part 6).
    private static List<string> ReadsClauses(PineIndicatorProvider provider)
    {
        var clauses = new List<string>();
        int symbols = provider.OtherSymbols.Count;
        if (symbols > 0) clauses.Add("reads " + IndicatorBackendText.Plural(symbols, "other symbol", "other symbols"));
        var targets = provider.Conversions.Select(c => c.To).Distinct(StringComparer.Ordinal).ToList();
        if (targets.Count > 0) clauses.Add("converts to " + KindList(targets));
        return clauses;
    }

    // The Other symbols and rates list: each symbol as written, then each conversion in plain words.
    private static List<string> OtherSymbolItems(PineIndicatorProvider provider)
    {
        var items = new List<string>(provider.OtherSymbols);
        foreach (var c in provider.Conversions)
            items.Add(c.From is { } from
                ? $"Rates from {from} to {c.To}, read from a currency pair such as {from}{c.To}"
                : $"Rates from the chart's currency to {c.To}, read from a currency pair");
        return items;
    }

    private static List<string> BuildDrawItems(PineIndicatorProvider provider, IndicatorMetadata meta)
    {
        var items = new List<string>();
        int inputs = InputCount(meta);
        if (inputs > 0) items.Add(IndicatorBackendText.Plural(inputs, "input", "inputs"));
        var plotNames = meta.Components
            .Where(c => c.PineKind == "plot")
            .Select(c => string.IsNullOrWhiteSpace(c.DisplayName) ? c.Name : c.DisplayName!)
            .ToList();
        if (plotNames.Count > 0)
        {
            string label = IndicatorBackendText.Plural(plotNames.Count, "plot", "plots");
            items.Add($"{label}: {string.Join(", ", plotNames)}");
        }
        int levels = provider.LevelCount;
        if (levels > 0) items.Add(IndicatorBackendText.Plural(levels, "level", "levels"));
        int fills = KindCount(meta, "fill");
        if (fills > 0) items.Add(IndicatorBackendText.Plural(fills, "fill", "fills"));
        int backgrounds = KindCount(meta, "bgcolor");
        if (backgrounds > 0) items.Add(IndicatorBackendText.Plural(backgrounds, "background colour", "background colours"));
        int barColours = KindCount(meta, "barcolor");
        if (barColours > 0) items.Add(IndicatorBackendText.Plural(barColours, "bar colour", "bar colours"));
        int markers = KindCount(meta, "shape", "char", "arrow");
        if (markers > 0) items.Add(IndicatorBackendText.Plural(markers, "marker", "markers"));
        int candles = KindCount(meta, "candle");
        if (candles > 0) items.Add(IndicatorBackendText.Plural(candles, "script candle", "script candles"));
        int ohlc = KindCount(meta, "ohlcbar");
        if (ohlc > 0) items.Add(IndicatorBackendText.Plural(ohlc, "OHLC bar", "OHLC bars"));
        int alerts = KindCount(meta, "alert");
        if (alerts > 0) items.Add(IndicatorBackendText.Plural(alerts, "alert condition", "alert conditions"));
        if (provider.DrawnKinds.Count > 0) items.Add("draws " + KindList(provider.DrawnKinds) + ", listed in Script drawings, Alt+Y");
        return items;
    }
}
