using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Strategies;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace AccessibleTrader.BlazorClient.Components;

/// <summary>
/// The Strategies window: tabs for the Builder (saved strategies), Pine Script, C#, Running and
/// the Strategy Lab. Replaces the old Strategy manager. See docs/STRATEGY_DESIGN.md, section 14.10.
/// </summary>
public partial class StrategiesModal
{
    private bool _isVisible;
    private IDisposable? _eventSub;
    private IDisposable? _closeSub;
    private string _activeTab = "builder";
    private string _selectedId = string.Empty;
    private bool _askDelete;
    private bool _askAuto;
    private string? _libraryMessage;
    private bool _libraryError;
    private string _pineSource = string.Empty;
    private string? _pineStatus;
    private IReadOnlyList<string> _pineProblems = Array.Empty<string>();

    private string[] TabKeys => Demo.AllowCustomScripts
        ? new[] { "builder", "pine", "cs", "running", "lab" }
        : new[] { "builder", "pine", "running", "lab" };

    private static string TabId(string key) => "strategies-tab-" + key;
    private static string PanelId(string key) => "strategies-panel-" + key;
    private static string OptionId(string id) => "strategies-option-" + id;

    private static string TabLabel(string key) => key switch
    {
        "builder" => "Builder",
        "pine" => "Pine Script",
        "cs" => "C#",
        "running" => "Running",
        _ => "Strategy Lab",
    };

    private bool IsTabStop(string key) =>
        (Array.IndexOf(TabKeys, _activeTab) >= 0 ? _activeTab : TabKeys[0]) == key;

    private IReadOnlyList<StrategyOutline> Outlines => OutlineLibrary.Outlines;

    private StrategyOutline? SelectedOutline => string.IsNullOrEmpty(_selectedId) ? null : OutlineLibrary.GetOutlineById(_selectedId);

    private bool IsOptionStop(string id) =>
        (SelectedOutline != null ? _selectedId : Outlines.FirstOrDefault()?.Id) == id;

    private static bool IsNotMigrated(StrategyOutline o) => o.PreOutlineSpec != null;

    private static string NotMigratedReason(StrategyOutline o)
    {
        string? note = o.Notes.FirstOrDefault(n => n.StartsWith(OutlineMigrator.NotMigratedPrefix, StringComparison.Ordinal));
        string reason = note == null ? "the outline could not hold it" : note[OutlineMigrator.NotMigratedPrefix.Length..];
        return $"This strategy has not been moved into the outline yet. Reason: {reason.TrimEnd('.')}. It is kept as it was saved, and it can still be started and backtested.";
    }

    private static string OptionText(StrategyOutline o) =>
        IsNotMigrated(o) ? $"{o.Name}, not migrated" : o.Name;

    private static string DescribeEvidence(StrategyOutline o)
    {
        if (o.Provenance is { } p) return p.Evidence.ToString();
        return o.Id.StartsWith("builtin.", StringComparison.OrdinalIgnoreCase)
            ? "Not recorded (older built-in)"
            : "Not recorded";
    }

    private bool SelectedIsRunning => !string.IsNullOrEmpty(_selectedId) &&
        Coordinator.ActiveStrategies.Any(a => string.Equals(a.Strategy.Id, _selectedId, StringComparison.OrdinalIgnoreCase));

    private const string NotRunnableReason = "This strategy cannot be run. It has no entries or it is a script.";

    /// <summary>A strategy runs through its spec view, or as its outline when the old spec cannot hold it and the factory accepts it.</summary>
    private bool CanRun(StrategyOutline? o) =>
        o != null && (StrategyLibrary.GetById(o.Id) != null || ConfigurableStrategyFactory.CanBuildFromOutline(o));

    // Gates: null means go ahead, otherwise the reason, spoken when the button is pressed.
    private string? StartGate() =>
          string.IsNullOrEmpty(_selectedId) || SelectedOutline == null ? "Choose a strategy first."
        : !CanRun(SelectedOutline) ? NotRunnableReason
        : null;

    private string? DeleteGate() =>
        string.IsNullOrEmpty(_selectedId) || SelectedOutline == null ? "Choose a strategy first." : null;

    private string? BacktestGate() =>
          _btRunning ? "A backtest is already running. Wait for it to finish."
        : string.IsNullOrEmpty(_selectedId) ? "Choose a strategy first."
        : !CanRun(SelectedOutline) ? NotRunnableReason
        : (Store.State.MarketBars == null || !Store.State.MarketBars.Any()) ? "Open a chart first."
        : null;

    private string? ImportGate() =>
        _importing ? "An import is already running. Wait for it to finish." : null;

    private string? LabWindowsGate() =>
          _labRunning ? "A lab run is already going. Wait for it to finish."
        : string.IsNullOrEmpty(_labSpecId) ? "Choose a strategy first."
        : null;

    private string? LabComparisonGate() =>
          _labRunning ? "A lab run is already going. Wait for it to finish."
        : !StrategyLibrary.All.Any() ? "There are no saved strategies to compare."
        : null;

    private string? CompileGate() =>
        _customCompiling ? "Still compiling. Wait for this pass to finish." : null;

    private string? PineCheckGate() =>
        string.IsNullOrWhiteSpace(_pineSource) ? "Nothing to check yet. Paste a Pine Script strategy." : null;

    /// <summary>Escape: cancel an open question first, then close the window.</summary>
    private async Task BackOutAsync()
    {
        if (_askUnsaved) { await CancelUnsavedAsync(); return; }
        if (_askDelete) { await CancelDeleteAsync(); return; }
        if (_askAuto) { await CancelAutoAsync(); return; }
        if (_pineAskUnsaved) { await CancelPineUnsavedAsync(); return; }
        if (_pineAskDelete) { await CancelPineDeleteAsync(); return; }
        if (_editor != null && await _editor.BackOutAsync()) return;
        RequestClose();
        StateHasChanged();
    }

    // ----- the outline editor and its unsaved-changes question ---------------------------------

    private StrategyOutlineEditor? _editor;
    private bool _askUnsaved;
    private Func<Task>? _afterUnsaved;
    private string _unsavedWhat = "continuing";

    // A deleted strategy's editor can still be referenced after the delete; only the open strategy's edits count.
    private bool EditorDirty => _editor?.IsDirty == true && _editor.Working?.Id == _selectedId && SelectedOutline != null;

    /// <summary>Runs <paramref name="then"/> now, or after the unsaved-changes question when the outline has edits.</summary>
    private bool Guard(Func<Task> then, string what)
    {
        if (!EditorDirty) return false;
        _afterUnsaved = then; _unsavedWhat = what; _askUnsaved = true;
        Speak(FeedbackType.Error, UnsavedSentence());
        _ = FocusAsync("strategies-unsaved-save");
        return true;
    }

    private string UnsavedSentence() => $"{_editor?.Working?.Name} has unsaved changes. Save them before {_unsavedWhat}?";

    private void RequestClose()
    {
        // The outline is asked about first; once it is settled, closing asks about the Pine Script tab.
        if (Guard(() => { RequestClose(); return Task.CompletedTask; }, "closing")) return;
        if (PineDirty)
        {
            string? from = _activeTab == "pine" ? null : "Closing: the Pine Script tab has unsaved changes. ";
            _activeTab = "pine";
            PineGuard(() => { Close(); return Task.CompletedTask; }, "closing", from);
            return;
        }
        Close();
    }

    private async Task CancelUnsavedAsync()
    {
        _askUnsaved = false; _afterUnsaved = null;
        Speak(FeedbackType.StateChange, "Cancelled. Your changes are still there.");
        StateHasChanged();
        await Task.Yield();
        await FocusAsync("outline-save");
    }

    private async Task SaveAndContinueAsync()
    {
        if (_editor != null) await _editor.SaveAsync();
        await ContinueAfterUnsavedAsync();
    }

    private async Task DiscardAndContinueAsync()
    {
        _editor?.Discard();
        await ContinueAfterUnsavedAsync();
    }

    private async Task ContinueAfterUnsavedAsync()
    {
        var then = _afterUnsaved;
        _askUnsaved = false; _afterUnsaved = null;
        if (then != null) await then();
    }

    private Task OnOutlineSaved(StrategyOutline saved)
    {
        _exportText = string.Empty;
        _libraryMessage = $"Saved {saved.Name}.";
        _spokenLibrary = _libraryMessage;
        return Task.CompletedTask;
    }

    private async Task NewStrategyAsync()
    {
        if (Guard(NewStrategyAsync, "starting a new strategy")) return;
        int n = Outlines.Count + 1;
        string name;
        do { name = n == 1 ? "New strategy" : $"New strategy {n}"; n++; }
        while (Outlines.Any(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase)));
        var now = DateTime.UtcNow;
        var outline = new StrategyOutline(Guid.NewGuid().ToString("N"), name, "",
            new OutlineProperties(StrategyExecutionMode.Suggestion, false, false),
            Array.Empty<OutlineCondition>(), Array.Empty<OutlineEntry>(), Array.Empty<OutlineLimit>(),
            Array.Empty<string>(), null, null, now, now);
        OutlineLibrary.Upsert(outline);
        OutlineLibrary.Save();
        _libraryMessage = $"Created {name}. It is empty. Add a condition to begin.";
        await SelectAsync(outline.Id);
        _askUnsaved = false;
        await FocusAsync("outline-conditions-add");
    }

    private async Task FocusAsync(string id)
    {
        try { await JSRuntime.InvokeVoidAsync("accessibleTrader.focusElement", id); }
        catch { /* focus is best effort */ }
    }

    private void Speak(FeedbackType type, string sentence) =>
        EventBus.Publish(new FeedbackRequestEvent(type, sentence, false, false, Channel: SpeechChannel.Interface));

    // Result sentences are shown in plain paragraphs and spoken once, after the render that shows them.
    private bool _labQuiet;
    private string? _spokenBt, _spokenLab, _spokenImport, _spokenLibrary, _spokenCs, _spokenPine;

    protected override void OnAfterRender(bool firstRender)
    {
        void Once(ref string? last, string? now, bool error)
        {
            if (string.IsNullOrEmpty(now) || now == last) return;
            last = now;
            Speak(error ? FeedbackType.Error : FeedbackType.StateChange, now);
        }
        Once(ref _spokenBt, _btMessage, _btError);
        // Progress lines are shown, not spoken: the first line and the final one are.
        if (!_labQuiet) Once(ref _spokenLab, _labMessage, _labError);
        Once(ref _spokenImport, _importMessage, _importError);
        Once(ref _spokenLibrary, _libraryMessage, _libraryError);
        Once(ref _spokenCs, _customScriptMessage, _customScriptError);
        Once(ref _spokenPine, _pineStatus, _pineStatusError);
        Once(ref _spokenPineBt, _pineBtMessage, _pineBtError);
    }

    private async Task OnTabListKeyDown(KeyboardEventArgs e)
    {
        var keys = TabKeys;
        int current = Array.IndexOf(keys, _activeTab);
        int? target = TablistNavigator.Target(e.Key, current, keys.Length);
        if (target == null) return;
        _activeTab = keys[target.Value];
        StateHasChanged();
        await Task.Yield();
        await FocusAsync(TabId(keys[target.Value]));
    }

    private async Task OnListKeyDown(KeyboardEventArgs e)
    {
        var all = Outlines;
        if (all.Count == 0) return;
        int next = ListKeyTarget(e.Key, IndexOf(all, o => o.Id == _selectedId), all.Count);
        if (next < 0) return;
        await SelectAsync(all[next].Id);
    }

    private async Task SelectAsync(string id)
    {
        if (id != _selectedId && Guard(() => SelectAsync(id), "opening another strategy")) return;
        if (id != _selectedId) _exportText = string.Empty;     // the file text belongs to the strategy it was made from
        _selectedId = id;
        _labSpecId = id;
        _askDelete = false;
        _askAuto = false;
        StateHasChanged();
        await Task.Yield();
        await FocusAsync(OptionId(id));
    }

    // ----- saved strategy actions ------------------------------------------------------------

    private async Task StartSelectedAsync()
    {
        if (Guard(StartSelectedAsync, "starting it")) return;
        var o = SelectedOutline;
        if (o == null) return;
        if (SelectedIsRunning)
        {
            var stop = Coordinator.StopSpec(_selectedId);
            _spokenLibrary = null; _libraryMessage = stop.Message; _libraryError = !stop.IsSuccess;
            return;
        }
        // Going live must not take one press: a strategy that places orders by itself asks first.
        var spec = StrategyLibrary.GetById(_selectedId);
        if ((spec?.ExecutionMode ?? o.Properties.ExecutionMode) == StrategyExecutionMode.Auto)
        {
            _askAuto = true;
            StateHasChanged();
            await Task.Yield();
            Speak(FeedbackType.Error, $"{o.Name} places real orders by itself. Start it?");
            await FocusAsync("strategies-auto-cancel");
            return;
        }
        var r = Coordinator.StartSpec(_selectedId);
        _spokenLibrary = null; _libraryMessage = r.Message; _libraryError = !r.IsSuccess;
    }

    private async Task CancelAutoAsync()
    {
        _askAuto = false;
        StateHasChanged();
        await Task.Yield();
        await FocusAsync("strategies-start");
    }

    private async Task ConfirmAutoAsync()
    {
        _askAuto = false;
        var r = Coordinator.StartSpec(_selectedId);
        _spokenLibrary = null; _libraryMessage = r.Message; _libraryError = !r.IsSuccess;
        StateHasChanged();
        await Task.Yield();
        await FocusAsync("strategies-start");
    }

    private const string SelectedStyle = "background:color-mix(in srgb, var(--accent-color) 26%, transparent); font-weight:bold; border-left:4px solid currentColor;";

    // ----- export -------------------------------------------------------------------------------

    private string _exportText = string.Empty;
    private string _exportFile = "strategies.json";

    private string? ExportSelectedGate() =>
          Outlines.Count == 0 ? "There are no saved strategies to export."
        : string.IsNullOrEmpty(_selectedId) ? "Choose a strategy first."
        : null;

    private string? ExportAllGate() => Outlines.Count == 0 ? "There are no saved strategies to export." : null;

    private static string Slug(string name)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char c in name.ToLowerInvariant())
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9') sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        string slug = sb.ToString().Trim('-');
        return slug.Length == 0 ? "strategy" : slug;
    }

    private async Task ExportSelectedAsync()
    {
        // A dirty editor asks first: the file holds the saved version, not the unsaved edits.
        if (Guard(ExportSelectedAsync, "exporting it")) return;
        var o = SelectedOutline;
        if (o == null) return;
        var spec = StrategyLibrary.GetById(o.Id);
        var outline = OutlineLibrary.GetOutlineById(o.Id);
        _exportText = StrategyBundleService.Write(
            spec == null ? Array.Empty<StrategySpec>() : new[] { spec },
            outline == null ? Array.Empty<StrategyOutline>() : new[] { outline },
            "Accessible Trade Terminal", null, DateTime.UtcNow);
        _exportFile = $"strategy-{Slug(o.Name)}.json";
        await ExportedAsync($"Exported {o.Name}.");
    }

    private async Task ExportAllAsync()
    {
        if (Guard(ExportAllAsync, "exporting")) return;
        var outlines = OutlineLibrary.Outlines.ToList();
        _exportText = StrategyBundleService.Write(StrategyLibrary.All.ToList(), outlines,
            "Accessible Trade Terminal", null, DateTime.UtcNow);
        _exportFile = $"strategies-{DateTime.UtcNow:yyyy-MM-dd}.json";
        await ExportedAsync($"Exported {outlines.Count} {(outlines.Count == 1 ? "strategy" : "strategies")}.");
    }

    private async Task ExportedAsync(string lead)
    {
        Speak(FeedbackType.StateChange, lead + " The file text is in the box below. Choose Copy or Save as file.");
        StateHasChanged();
        await Task.Yield();
        await FocusAsync("strategy-export-text");
    }

    private async Task CopyExportAsync()
    {
        try
        {
            await JSRuntime.InvokeVoidAsync("navigator.clipboard.writeText", _exportText);
            Speak(FeedbackType.StateChange, "Copied to the clipboard.");
        }
        catch { Speak(FeedbackType.Error, "Could not copy. Select the text in the box and copy it yourself."); }
    }

    private async Task SaveExportAsync()
    {
        try
        {
            string base64 = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(_exportText));
            await JSRuntime.InvokeVoidAsync("accessibleTrader.downloadBlob", _exportFile, base64, "application/json");
            Speak(FeedbackType.StateChange, $"Saved as {_exportFile}.");
        }
        catch { Speak(FeedbackType.Error, "Could not save the file. Copy the text from the box instead."); }
    }

    private string DeleteSentence() =>
        $"Delete {SelectedOutline?.Name} for good? This cannot be undone." + (SelectedIsRunning ? " It is running and will be stopped." : "");

    private async Task AskDelete()
    {
        _askDelete = true;
        StateHasChanged();
        await Task.Yield();
        Speak(FeedbackType.Error, DeleteSentence());
        await FocusAsync("strategies-delete-cancel");
    }

    private async Task CancelDeleteAsync()
    {
        _askDelete = false;
        StateHasChanged();
        await Task.Yield();
        await FocusAsync("strategies-delete");
    }

    private async Task ConfirmDelete()
    {
        string id = _selectedId;
        string name = SelectedOutline?.Name ?? "The strategy";
        _spokenLibrary = null;
        _exportText = string.Empty;
        Coordinator.StopSpec(id);
        StrategyLibrary.Remove(id);
        OutlineLibrary.RemoveOutline(id);
        _askDelete = false;
        _selectedId = string.Empty;
        _labSpecId = string.Empty;
        _editor = null;
        _libraryMessage = Outlines.Count > 0 ? $"Deleted {name}." : $"Deleted {name}. There are no saved strategies.";
        _libraryError = false;
        StateHasChanged();
        await Task.Yield();
        await FocusAsync(Outlines.Count > 0 ? OptionId(Outlines[0].Id) : "strategies-new");
    }

    private async Task RunBacktestAsync()
    {
        if (Guard(RunBacktestAsync, "running the backtest")) return;
        _btRunning = true;
        _btResult = null;
        _btNotional = null;
        _btMessage = null;
        _spokenBt = null;     // the same result twice in a row must be said twice
        Speak(FeedbackType.Info, "Running backtest.");
        StateHasChanged();
        try
        {
            var config = new BacktestConfig(
                _btCapital, _btCommission, _btSlippage, _btWarmup,
                ReplayProfiles: true,
                StartDate: _btStartDate,
                EndDate: _btEndDate,
                SpreadPercent: _btSpread,
                FundingRatePerInterval: _btFunding,
                FundingIntervalHours: _btFundingHours,
                BorrowRateAnnual: _btBorrow);
            var (result, status) = await Coordinator.RunBacktestAsync(
                _selectedId, Store.State.MarketBars, config, Store.State);
            _btResult = result;
            _btNotional = result != null ? status.SizedFromNotional : null;
            _btMessage = status.Message;
            _btError = !status.IsSuccess;
        }
        finally
        {
            _btRunning = false;
            StateHasChanged();
        }
    }

    private void CheckPine()
    {
        _spokenPine = null;       // the same result twice in a row must be said twice
        var created = PineStrategy.Create(_pineSource, libraries: PineLibrary);
        _pineProblems = created.Problems;
        _pineStatusError = created.Strategy == null;
        _pineStatus = created.Strategy != null
            ? "No problems. This Pine strategy can run."
            : $"{created.Problems.Count} {(created.Problems.Count == 1 ? "problem" : "problems")} found.";
    }

    // ----- the Pine Script tab's saved strategies and backtest ---------------------------------

    private string _pineSelectedId = string.Empty;
    private bool _pineStatusError;
    private bool _pineAskDelete;
    private bool _pineAskUnsaved;
    private Func<Task>? _pineAfterUnsaved;
    private string _pineUnsavedWhat = "continuing";
    private FillRules _pineRules = FillRules.TradingView;
    private bool _pineBtRunning;
    // "Closing: ..." when the question was asked from another tab; shown with the question so it survives a missed speech.
    private string? _pineUnsavedLead;
    private PineBacktestReport? _pineReport;
    private string? _pineBtMessage;
    private bool _pineBtError;
    private string? _spokenPineBt;

    // A name read aloud or put on a button: a script's title can be any length.
    private const int MaxSpokenName = 60;

    private IReadOnlyList<PineStrategyRecord> PineSaved => PineStrategies.Strategies;

    private PineStrategyRecord? PineSelected =>
        string.IsNullOrEmpty(_pineSelectedId) ? null : PineSaved.FirstOrDefault(s => s.Id == _pineSelectedId);

    private static string PineOptionId(string id) => "strategies-pine-option-" + id;

    private bool IsPineOptionStop(string id) =>
        (PineSelected != null ? _pineSelectedId : PineSaved.FirstOrDefault()?.Id) == id;

    /// <summary>The name the list shows for <paramref name="record"/> (numbered when another has the same title), cut short for speech.</summary>
    private string PineSpokenName(PineStrategyRecord record)
    {
        var all = PineSaved;
        int i = all.Select((s, n) => (s, n)).FirstOrDefault(x => x.s.Id == record.Id).n;
        string name = all.Count > i && all[i].Id == record.Id ? PineStrategyLibrary.DisplayNames(all)[i] : record.Name;
        return name.Length <= MaxSpokenName ? name : name[..MaxSpokenName].TrimEnd() + "...";
    }

    /// <summary>The box holds text the saved list does not: edits to the selected strategy, or a new one not yet saved.</summary>
    private bool PineDirty => PineSelected is { } sel ? _pineSource != sel.Source : !string.IsNullOrWhiteSpace(_pineSource);

    private string? PineSaveGate() =>
        string.IsNullOrWhiteSpace(_pineSource) ? "Nothing to save yet. Paste a Pine Script strategy." : null;

    private string? PineDeleteGate() => PineSelected == null ? "Select a saved strategy first." : null;

    private string? PineBacktestGate() =>
          _pineBtRunning ? "A backtest is already running. Wait for it to finish."
        : _pineAskUnsaved ? "Answer the unsaved changes question first."
        : string.IsNullOrWhiteSpace(_pineSource) ? "Nothing to run yet. Paste a Pine Script strategy."
        : (Store.State.MarketBars == null || !Store.State.MarketBars.Any()) ? "Open a chart first."
        : null;

    /// <summary>Runs <paramref name="then"/> now, or after the unsaved-changes question when the box has unsaved text.</summary>
    private bool PineGuard(Func<Task> then, string what, string? lead = null)
    {
        if (!PineDirty) return false;
        _pineAfterUnsaved = then; _pineUnsavedWhat = what; _pineUnsavedLead = lead; _pineAskUnsaved = true; _pineAskDelete = false;
        Speak(FeedbackType.Error, lead + PineUnsavedSentence());
        _ = FocusAsync("strategies-pine-unsaved-save");
        return true;
    }

    private string PineUnsavedSentence() =>
        (PineSelected is { } sel ? $"{PineSpokenName(sel)} has unsaved changes." : "The Pine Script source has not been saved.")
        + $" Save it before {_pineUnsavedWhat}?";

    private async Task CancelPineUnsavedAsync()
    {
        _pineAskUnsaved = false; _pineAfterUnsaved = null;
        Speak(FeedbackType.StateChange, "Cancelled. Your changes are still there.");
        StateHasChanged();
        await Task.Yield();
        await FocusAsync("strategies-pine-source");
    }

    private async Task PineSaveAndContinueAsync()
    {
        bool saved = SavePineCore();
        if (saved && _pineStatus != null)
        {
            // Said now: when the question was asked by closing, the window is gone before the status
            // line would have been read out.
            Speak(FeedbackType.StateChange, _pineStatus);
            _spokenPine = _pineStatus;
        }
        if (!saved)
        {
            // Not saved: nothing is lost, and the reason is in the status line.
            _pineAskUnsaved = false; _pineAfterUnsaved = null;
            StateHasChanged();
            await Task.Yield();
            await FocusAsync("strategies-pine-source");
            return;
        }
        await ContinueAfterPineUnsavedAsync();
    }

    private async Task PineDiscardAndContinueAsync()
    {
        _pineSource = PineSelected?.Source ?? string.Empty;
        await ContinueAfterPineUnsavedAsync();
    }

    private async Task ContinueAfterPineUnsavedAsync()
    {
        var then = _pineAfterUnsaved;
        _pineAskUnsaved = false; _pineAfterUnsaved = null;
        if (then != null) await then();
    }

    private async Task OnPineListKeyDown(KeyboardEventArgs e)
    {
        var all = PineSaved;
        if (all.Count == 0) return;
        int next = ListKeyTarget(e.Key, IndexOf(all, s => s.Id == _pineSelectedId), all.Count);
        if (next < 0) return;
        await SelectPineAsync(all[next].Id);
    }

    /// <summary>
    /// The row a key moves a saved list to, or -1 for a key the list leaves alone. With nothing chosen
    /// (<paramref name="current"/> -1) the first row holds the tab stop: Down, Enter and Space choose it.
    /// Until 2026-12-26 "not found" read as the first row, so Down went to the second and the first
    /// could not be reached from the keyboard.
    /// </summary>
    internal static int ListKeyTarget(string key, int current, int count) => key switch
    {
        "ArrowDown" => Math.Min(count - 1, current + 1),
        "ArrowUp" => Math.Max(0, current - 1),
        "Home" => 0,
        "End" => count - 1,
        "Enter" or " " when current < 0 => 0,
        _ => -1,
    };

    private static int IndexOf<T>(IReadOnlyList<T> list, Func<T, bool> match)
    {
        for (int i = 0; i < list.Count; i++)
            if (match(list[i])) return i;
        return -1;
    }

    private async Task SelectPineAsync(string id)
    {
        if (id != _pineSelectedId && PineGuard(() => SelectPineAsync(id), "opening another strategy")) return;
        if (id != _pineSelectedId && PineSaved.FirstOrDefault(s => s.Id == id) is { } record)
        {
            _pineSource = record.Source;
            _pineProblems = Array.Empty<string>();
            _pineStatus = null;
        }
        _pineSelectedId = id;
        _pineAskDelete = false;
        StateHasChanged();
        await Task.Yield();
        await FocusAsync(PineOptionId(id));
    }

    private async Task NewPineAsync()
    {
        if (PineGuard(NewPineAsync, "starting a new one")) return;
        _pineSelectedId = string.Empty;
        _pineSource = string.Empty;
        _pineProblems = Array.Empty<string>();
        _pineAskDelete = false;
        _spokenPine = null;
        _pineStatusError = false;
        _pineStatus = "New strategy. Paste a Pine strategy in the source box.";
        StateHasChanged();
        await Task.Yield();
        await FocusAsync("strategies-pine-source");
    }

    private void SavePine() => SavePineCore();

    private bool SavePineCore()
    {
        _spokenPine = null;
        var result = PineStrategies.Save(PineSelected?.Id, _pineSource);
        if (result.Record is not { } saved)
        {
            _pineStatusError = true;
            _pineStatus = result.Error;
            return false;
        }
        _pineSelectedId = saved.Id;
        _pineStatusError = false;
        _pineStatus = $"{(result.Updated ? "Updated" : "Saved")} {PineSpokenName(saved)}.";
        return true;
    }

    // The tick as the prices showed it, "0.01" and not a price format's "0.010000".
    private static string TickText(double tick) =>
        double.IsNaN(tick) ? "unknown"
        : $"{((decimal)tick).ToString(System.Globalization.CultureInfo.InvariantCulture)}, estimated from the chart's prices";

    private string PineDeleteSentence() =>
        PineSelected is { } sel ? $"Delete {PineSpokenName(sel)} for good? This cannot be undone." : "";

    private async Task AskPineDeleteAsync()
    {
        _pineAskDelete = true;
        _pineAskUnsaved = false;
        StateHasChanged();
        await Task.Yield();
        Speak(FeedbackType.Error, PineDeleteSentence());
        await FocusAsync("strategies-pine-delete-cancel");
    }

    private async Task CancelPineDeleteAsync()
    {
        _pineAskDelete = false;
        StateHasChanged();
        await Task.Yield();
        await FocusAsync("strategies-pine-delete");
    }

    private async Task ConfirmPineDeleteAsync()
    {
        if (PineSelected is not { } sel) return;
        string name = PineSpokenName(sel);
        _pineAskDelete = false;
        _spokenPine = null;
        if (PineStrategies.Delete(sel.Id))
        {
            _pineSelectedId = string.Empty;
            _pineSource = string.Empty;
            _pineProblems = Array.Empty<string>();
            _pineStatusError = false;
            _pineStatus = PineSaved.Count > 0 ? $"Deleted {name}." : $"Deleted {name}. There are no saved Pine strategies.";
        }
        else
        {
            _pineStatusError = true;
            _pineStatus = $"{name} could not be deleted.";
        }
        StateHasChanged();
        await Task.Yield();
        await FocusAsync(PineSaved.Count > 0 ? PineOptionId(PineSelected?.Id ?? PineSaved[0].Id) : "strategies-pine-new");
    }

    /// <summary>
    /// Runs the source in the box, saved or not, over the chart's bars. Focus stays on the button; the
    /// result is shown under Results and said once.
    /// </summary>
    private async Task RunPineBacktestAsync()
    {
        _pineBtRunning = true;
        _pineReport = null;
        _pineBtMessage = null;
        _spokenPineBt = null;     // the same result twice in a row must be said twice
        Speak(FeedbackType.Info, "Running backtest.");
        StateHasChanged();
        try
        {
            string source = _pineSource;
            var bars = Store.State.MarketBars.ToList();
            string timeframe = Store.State.Identity.Timeframe;
            string symbol = Store.State.Identity.Symbol;
            var rules = _pineRules;
            var outcome = await Task.Run(() => PineStrategyBacktest.Run(source, bars, timeframe, rules, PineLibrary,
                symbol: symbol));
            _pineReport = outcome.Report;
            _pineBtMessage = outcome.Message;
            _pineBtError = !outcome.Ok;
            if (!outcome.Ok && outcome.Problems.Count > 0)
            {
                _pineProblems = outcome.Problems;
                _pineStatus = null;
            }
        }
        catch (Exception ex)
        {
            _pineBtMessage = $"Backtest failed: {ex.Message}";
            _pineBtError = true;
        }
        finally
        {
            _pineBtRunning = false;
            StateHasChanged();
        }
    }

    // Another window (or another tab of the browser terminal) saved or deleted a Pine strategy.
    private void OnPineStrategiesChanged() => InvokeAsync(StateHasChanged);

    public void Dispose()
    {
        _eventSub?.Dispose();
        _closeSub?.Dispose();
        PineStrategies.Changed -= OnPineStrategiesChanged;
    }

    // ── Strategy import state ────────────────────────────────────────────────
    private string _importPasted = string.Empty;
    private string? _importPickedFile;
    private string _importMessage = string.Empty;
    private bool _importError;
    private bool _importing;
    private IReadOnlyList<string> _importRejections = Array.Empty<string>();

    /// <summary>
    /// A strategy bundle is a small text file. One megabyte is already far more than the whole
    /// research catalogue serializes to, and the cap keeps a mis-picked file from being read
    /// into memory before it is rejected as unparseable.
    /// </summary>
    private const long MaxStrategyFileBytes = 1024 * 1024;

    // Backtester state

    // ── Lab tab state ─────────────────────────────────────────────────────────
    private string _labSpecId = string.Empty;
    private int _labWindows = 4;
    private bool _labRunning;
    private string _labMessage = string.Empty;
    private bool _labError;
    private IReadOnlyList<AccessibleTrader.Core.Services.Strategies.LabWindowResult> _labWindowResults
        = Array.Empty<AccessibleTrader.Core.Services.Strategies.LabWindowResult>();
    private IReadOnlyList<AccessibleTrader.Core.Services.Strategies.LabComparisonRow> _labComparison
        = Array.Empty<AccessibleTrader.Core.Services.Strategies.LabComparisonRow>();

    private static string FormatCi(double ci) =>
        double.IsNegativeInfinity(ci) ? "no trades" : ci.ToString("+0.00;-0.00");

    private Sdk.Strategies.BacktestConfig LabBaseConfig() => new(
        StartingCapital: _btCapital,
        CommissionRate: _btCommission,
        SlippagePercent: _btSlippage,
        WarmupBars: _btWarmup,
        ReplayProfiles: true,
        PositionSizer: null,
        StartDate: null,
        EndDate: null,
        AllowReverseOnSignal: true,
        SpreadPercent: _btSpread,
        FundingRatePerInterval: _btFunding,
        FundingIntervalHours: _btFundingHours,
        BorrowRateAnnual: _btBorrow);

    private async Task RunLabWindowsAsync()
    {
        _spokenLab = null; _labQuiet = false;
        if (Store.State.MarketBars == null || !Store.State.MarketBars.Any())
        {
            _labError = true; _labMessage = "Load chart data first."; return;
        }
        _labRunning = true; _labError = false; _labMessage = "Starting...";
        try
        {
            var progress = new Progress<string>(msg => { _labQuiet = true; _labMessage = msg; InvokeAsync(StateHasChanged); });
            _labWindowResults = await LabRunner.RunWindowsAsync(
                _labSpecId, Store.State.MarketBars, Store.State, _labWindows, LabBaseConfig(), progress);

            _labQuiet = false;
            int profitable = _labWindowResults.Count(w => w.AverageR > 0);
            int traded = _labWindowResults.Count(w => w.Trades > 0);
            _labMessage = _labWindowResults.Count == 0
                ? "No windows could be evaluated - not enough data."
                : $"Done. Profitable in {profitable} of {_labWindowResults.Count} windows"
                  + (traded < _labWindowResults.Count ? $" ({_labWindowResults.Count - traded} windows had no trades)" : "")
                  + ". An edge that lives in only one window is a regime artifact.";
        }
        catch (Exception ex)
        {
            _labQuiet = false; _labError = true; _labMessage = $"Lab run failed: {ex.Message}";
        }
        finally { _labRunning = false; StateHasChanged(); }
    }

    private async Task RunLabComparisonAsync()
    {
        _spokenLab = null; _labQuiet = false;
        if (Store.State.MarketBars == null || !Store.State.MarketBars.Any())
        {
            _labError = true; _labMessage = "Load chart data first."; return;
        }
        _labRunning = true; _labError = false; _labMessage = "Starting...";
        try
        {
            var specs = StrategyLibrary.All.Select(sp => (sp.Id, sp.Name)).ToList();
            var progress = new Progress<string>(msg => { _labQuiet = true; _labMessage = msg; InvokeAsync(StateHasChanged); });
            _labComparison = await LabRunner.CompareAsync(
                specs, Store.State.MarketBars, Store.State, LabBaseConfig(), progress);

            _labQuiet = false;
            var survivors = _labComparison.Where(r => r.Survivor).ToList();
            _labMessage = _labComparison.Count == 0
                ? "Nothing could be evaluated."
                : survivors.Count == 0
                    ? $"Done. {_labComparison.Count} strategies tested - no survivors on this data. That is a result, not a failure."
                    : $"Done. {survivors.Count} of {_labComparison.Count} survive both halves: "
                      + string.Join(", ", survivors.Take(3).Select(r => r.Name))
                      + (survivors.Count > 3 ? $" and {survivors.Count - 3} more." : ".");
        }
        catch (Exception ex)
        {
            _labQuiet = false; _labError = true; _labMessage = $"Comparison failed: {ex.Message}";
        }
        finally { _labRunning = false; StateHasChanged(); }
    }
    private double _btCapital    = 10000.0;
    private double _btCommission = 0.001;
    private double _btSlippage   = 0.0005;
    private int    _btWarmup     = BacktestConfig.DefaultWarmupBars;
    // Spread, funding and borrow default to OFF. Every backtest number this app has ever shown
    // was computed without them, so switching them on has to be the user's explicit act rather
    // than a silent re-scoring of results they may have written down.
    private double _btSpread       = 0.0;
    private double _btFunding      = 0.0;
    private double _btFundingHours = 8.0;
    private double _btBorrow       = 0.0;
    private DateTime? _btStartDate;
    private DateTime? _btEndDate;
    private bool _btRunning;
    private BacktestResult? _btResult;
    // The notional equity the last backtest's risk-percent trades were sized from, or null.
    private double? _btNotional;
    private string? _btMessage;
    private bool _btError;

    // Custom script state
    private string _customScriptCode = string.Empty;
    private string _customScriptName = string.Empty;
    private bool _customCompiling;
    private string? _customScriptMessage;
    private bool _customScriptError;
    private StrategyExecutionMode _customExecMode = StrategyExecutionMode.Suggestion;


    /// <summary>
    /// Reads the picked file into the paste box rather than importing straight away. The user
    /// gets to see what they picked, the paste and file routes then converge on one Import
    /// button, and a mis-picked file costs nothing.
    /// </summary>
    private async Task OnStrategyFilePicked(InputFileChangeEventArgs e)
    {
        _spokenImport = null;
        try
        {
            var file = e.File;
            if (file.Size > MaxStrategyFileBytes)
            {
                _importMessage = $"That file is {file.Size / 1024}KB. Strategy files are small - this is probably not one.";
                _importError = true;
                return;
            }

            using var reader = new StreamReader(file.OpenReadStream(MaxStrategyFileBytes));
            _importPasted = await reader.ReadToEndAsync();
            _importPickedFile = file.Name;
            _importMessage = $"Loaded {file.Name}. Choose Import to add its strategies.";
            _importError = false;
            _importRejections = Array.Empty<string>();
        }
        catch (Exception ex)
        {
            _importMessage = $"Could not read that file: {ex.Message}";
            _importError = true;
        }
        finally
        {
            StateHasChanged();
        }
    }

    /// <summary>
    /// Runs on the UI thread deliberately. IStrategyLibrary is not thread-safe and every Upsert
    /// writes the whole file, so importing on a background thread could tear a render that is
    /// enumerating <c>All</c> at the same moment. A bundle is small; the pause is not worth a race.
    /// </summary>
    private void ImportStrategies()
    {
        _spokenImport = null;
        if (string.IsNullOrWhiteSpace(_importPasted))
        {
            _importMessage = "Choose a strategy file or paste one first.";
            _importError = true;
            return;
        }

        _importing = true;
        try
        {
            var result = StrategyBundleService.Import(_importPasted, StrategyLibrary, OutlineLibrary);

            _importMessage = result.Describe();
            _importError = !result.Success;
            _importRejections = result.Rejected;

            if (result.Success && result.Imported.Count > 0)
            {
                _importPasted = string.Empty;
                _importPickedFile = null;
            }
        }
        finally
        {
            _importing = false;
            StateHasChanged();
        }
    }


    private void TogglePause(string instanceId, bool isPaused)
    {
        string name = Coordinator.ActiveStrategies.FirstOrDefault(a => a.InstanceId == instanceId)?.Strategy.Name ?? "The strategy";
        Coordinator.TogglePause(instanceId, isPaused);
        Speak(FeedbackType.StateChange, isPaused ? $"Resumed {name}." : $"Paused {name}.");
        StateHasChanged();
    }

    private async Task RemoveStrategy(string instanceId)
    {
        var rows = Coordinator.ActiveStrategies.ToList();
        int at = rows.FindIndex(a => a.InstanceId == instanceId);
        string name = at >= 0 ? rows[at].Strategy.Name : "The strategy";
        // Focus goes to the row that takes its place, else the one above, else the heading.
        string? neighbour = at < 0 ? null : at + 1 < rows.Count ? rows[at + 1].InstanceId : at > 0 ? rows[at - 1].InstanceId : null;
        Coordinator.RemoveActive(instanceId);
        _libraryMessage = null;
        Speak(FeedbackType.StateChange, $"Removed {name}.");
        StateHasChanged();
        await Task.Yield();
        await FocusAsync(neighbour != null ? PauseId(neighbour) : "strategies-running-heading");
    }

    private static string PauseId(string instanceId) => "strategies-pause-" + instanceId;

    /// <summary>
    /// Auto-detect the recommended warmup for the currently-selected backtest spec by walking
    /// its condition tree and asking each referenced indicator for its stability window.
    /// Now resolves the actual selected spec (not a name-match fallback like the previous version).
    /// </summary>
    private void AutoWarmup()
    {
        _spokenBt = null;
        var (bars, r) = Coordinator.RecommendedWarmup(_selectedId);
        _btMessage = r.Message;
        _btError   = !r.IsSuccess;
        if (r.IsSuccess && bars >= 0) _btWarmup = bars;
    }

    /// <summary>Parse a date input value (yyyy-MM-dd) safely. Empty/invalid → null.</summary>
    private static DateTime? ParseDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        return DateTime.TryParse(raw, out var d) ? d : (DateTime?)null;
    }

    /// <summary>
    /// Compute the date that splits the loaded chart data exactly in half by bar count.
    /// Returns null when there's no data loaded. Used by the walk-forward helpers below to
    /// drop the user into a "first half" / "last half" window without making them pick dates
    /// manually - the most common walk-forward operation.
    /// </summary>
    private DateTime? GetMidpointDate()
    {
        var data = Store.State.MarketBars;
        if (data == null || data.Count < 4) return null;
        return data[data.Count / 2].Date;
    }

    private void WalkForwardFirstHalf()
    {
        _spokenBt = null;
        var data = Store.State.MarketBars;
        if (data == null || data.Count < 4)
        {
            _btMessage = "Load a chart first - need at least 4 bars to split.";
            _btError = true;
            return;
        }
        _btStartDate = data[0].Date;
        _btEndDate   = data[data.Count / 2].Date;
        _btMessage   = $"Walk-forward range: first half ({_btStartDate:yyyy-MM-dd} to {_btEndDate:yyyy-MM-dd}).";
        _btError     = false;
    }

    private void WalkForwardLastHalf()
    {
        _spokenBt = null;
        var data = Store.State.MarketBars;
        if (data == null || data.Count < 4)
        {
            _btMessage = "Load a chart first - need at least 4 bars to split.";
            _btError = true;
            return;
        }
        _btStartDate = data[data.Count / 2].Date;
        _btEndDate   = data[data.Count - 1].Date;
        _btMessage   = $"Walk-forward range: last half ({_btStartDate:yyyy-MM-dd} to {_btEndDate:yyyy-MM-dd}).";
        _btError     = false;
    }

    private void ClearDateRange()
    {
        _spokenBt = null;
        _btStartDate = null;
        _btEndDate   = null;
        _btMessage   = "Date range cleared. Backtest will use all loaded bars.";
        _btError     = false;
    }


    private async Task CompileAndAddCustomStrategyAsync()
    {
        _spokenCs = null;
        _customCompiling = true;
        _customScriptMessage = null;
        StateHasChanged();

        try
        {
            var r = await Coordinator.CompileAndAddStrategyAsync(_customScriptCode, _customExecMode);
            _customScriptMessage = r.Message;
            _customScriptError   = !r.IsSuccess;
            if (r.IsSuccess) _activeTab = "running";
        }
        finally
        {
            _customCompiling = false;
            StateHasChanged();
        }
    }
}
