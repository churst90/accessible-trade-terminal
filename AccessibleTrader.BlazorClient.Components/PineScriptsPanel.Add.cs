using System.Collections.Immutable;
using System.Text;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Sdk.Models;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace AccessibleTrader.BlazorClient.Components;

public partial class PineScriptsPanel
{
    private string? _editingId;
    private string? _editingName;
    private string? _selectedId;
    private string? _deleteArmId;
    private string _deleteArmSentence = "";
    private string? _logEntryId;
    private PineLogView? _logView;
    private PineScriptEntry? _pendingEntry;
    private IndicatorMetadata? _pendingMeta;
    private List<IndicatorParameterMetadata> _confirmInputs = new();
    private bool _pendingAddedNew;
    private bool _pendingSavedInEdit;

    private IReadOnlyList<PineScriptEntry> Scripts => Library.Scripts;

    private PineScriptEntry? SelectedEntry =>
        _selectedId != null ? Library.Find(_selectedId) : Scripts.FirstOrDefault();

    private PineScriptEntry? LogEntry => _logEntryId != null ? Library.Find(_logEntryId) : null;

    private void SelectEntry(string id)
    {
        _selectedId = id;
        _deleteArmId = null;
        StateHasChanged();
    }

    private async Task OnListKeyDown(KeyboardEventArgs e)
    {
        var scripts = Scripts;
        if (scripts.Count == 0) return;
        int idx = scripts.ToList().FindIndex(s => s.Id == SelectedEntry?.Id);
        if (idx < 0) idx = 0;
        int next = idx;
        if (e.Key == "ArrowDown") next = Math.Min(idx + 1, scripts.Count - 1);
        else if (e.Key == "ArrowUp") next = Math.Max(idx - 1, 0);
        else if (e.Key == "Home") next = 0;
        else if (e.Key == "End") next = scripts.Count - 1;
        else return;
        _selectedId = scripts[next].Id;
        _deleteArmId = null;
        StateHasChanged();
        await Task.Yield();
        await FocusAsync($"pine-opt-{_selectedId}");
    }

    private string OptionText(PineScriptEntry entry)
    {
        int n = ChartNames(entry.Code).Count;
        string on = n == 0 ? "not on a chart" : n == 1 ? "on 1 chart" : $"on {n} charts";
        string version = entry.Provider != null
            ? entry.Provider.Version.ToString()
            : SafeVersion(entry.Record.Source);
        return $"{entry.Name}, version {version}, {on}{(entry.IsRunning ? "" : ", not running")}";
    }

    private static string SafeVersion(string source)
    {
        try { return PineCompiler.Check(source).Version.ToString(); }
        catch { return "6"; }
    }

    private List<string> ChartNames(string code)
    {
        var names = new List<string>();
        void Add(ChartIdentity id, IEnumerable<ChartSeries>? series)
        {
            if (series == null) return;
            foreach (var s in series)
            {
                if (s.IsDrawing) continue;
                if (!string.Equals(s.Config?.IndicatorCode, code, StringComparison.OrdinalIgnoreCase)) continue;
                names.Add(AccessibleTrader.Core.Services.Workspace.TabLabel.For(id));
                break;
            }
        }
        var state = Store.State;
        Add(state.Identity, state.ActiveSeries);
        foreach (var snap in state.TabSnapshots ?? ImmutableList<TabSnapshot>.Empty)
            Add(snap.Identity, snap.ActiveSeries);
        return names;
    }

    private string? RowAddGate()
    {
        var entry = SelectedEntry;
        if (entry == null) return "Choose a script from the list first.";
        if (!entry.IsRunning) return $"{entry.Name} is not running: {entry.LoadError}";
        if (string.IsNullOrEmpty(Store.State.Identity.Symbol)) return "Choose a chart first.";
        return null;
    }

    // The button the add started from, so a cancel or a failure puts focus back where the user was.
    private string _addOrigin = "pine-add";

    private async Task AddClickAsync()
    {
        _addOrigin = "pine-add";
        bool savedInEdit = false;
        PineScriptEntry? entry = null;
        if (_editingId != null)
        {
            var (saved, _) = SaveEditCore();
            if (saved == null) return;
            entry = saved;
            savedInEdit = true;
        }

        if (entry != null)
        {
            if (entry.Provider == null)
            {
                string fail = $"Could not add {entry.Name}: {entry.LoadError}";
                JournalError(fail);
                Speak(FeedbackType.Error, fail);
                await FocusAsync(_addOrigin);
                return;
            }
            await StartAddAsync(entry, entry.Record.Source, savedInEdit);
            return;
        }

        if (_checkedProvider == null)
        {
            Speak(FeedbackType.Error, "Check the script first.");
            return;
        }
        await StartAddAsync(null, _source, false);
    }

    private async Task AddSelectedAsync()
    {
        var entry = SelectedEntry;
        if (entry == null || entry.Provider == null) return;
        _addOrigin = "pine-row-add";
        await AddKnownEntryAsync(entry, savedInEdit: false);
    }

    private async Task StartAddAsync(PineScriptEntry? knownEntry, string source, bool savedInEdit)
    {
        PineScriptEntry? entry = knownEntry;
        bool addedNew = false;
        if (entry == null)
        {
            string norm = NormalizeSource(source);
            entry = Library.Scripts.FirstOrDefault(e => NormalizeSource(e.Record.Source) == norm);
            if (entry == null)
            {
                var result = Library.Add(source);
                if (!result.Ok)
                {
                    string name = _checkedProvider?.Name ?? "Pine Script";
                    string fail = $"Could not add {name}: {result.Error}";
                    JournalError(fail);
                    Speak(FeedbackType.Error, fail);
                    await FocusAsync(_addOrigin);
                    return;
                }
                entry = result.Entry!;
                addedNew = true;
            }
        }
        if (entry.Provider == null)
        {
            string fail = $"Could not add {entry.Name}: {entry.LoadError}";
            JournalError(fail);
            Speak(FeedbackType.Error, fail);
            await FocusAsync(_addOrigin);
            return;
        }
        await AddKnownEntryAsync(entry, savedInEdit, addedNew, source);
    }

    private async Task AddKnownEntryAsync(PineScriptEntry entry, bool savedInEdit,
        bool addedNew = false, string? source = null)
    {
        var provider = entry.Provider;
        if (provider == null) return;
        var meta = provider.GetIndicators().SingleOrDefault();
        if (meta == null)
        {
            string fail = $"Could not add {entry.Name}: {entry.LoadError}";
            JournalError(fail);
            Speak(FeedbackType.Error, fail);
            await FocusAsync(_addOrigin);
            return;
        }
        var confirm = meta.Parameters.Where(p => p.Confirm).ToList();
        if (confirm.Count > 0)
        {
            _pendingEntry = entry;
            _pendingMeta = meta;
            _confirmInputs = confirm;
            _pendingAddedNew = addedNew;
            _pendingSavedInEdit = savedInEdit;
            StateHasChanged();
            await Task.Yield();
            return;
        }
        await FinishAddAsync(entry, meta, null, savedInEdit);
    }

    private async Task ConfirmAddAsync(Dictionary<string, object> parameters)
    {
        var entry = _pendingEntry;
        var meta = _pendingMeta;
        bool savedInEdit = _pendingSavedInEdit;
        _pendingEntry = null;
        _pendingMeta = null;
        _confirmInputs = new();
        _pendingAddedNew = false;
        _pendingSavedInEdit = false;
        if (entry == null || meta == null) return;
        await FinishAddAsync(entry, meta, parameters, savedInEdit);
    }

    private async Task ConfirmCancelAsync()
    {
        var entry = _pendingEntry;
        bool addedNew = _pendingAddedNew;
        _pendingEntry = null;
        _pendingMeta = null;
        _confirmInputs = new();
        _pendingAddedNew = false;
        _pendingSavedInEdit = false;
        if (entry != null && addedNew) Library.Delete(entry.Id);
        string name = entry?.Name ?? "The script";
        Speak(FeedbackType.StateChange, $"Cancelled. {name} was not added.");
        await FocusAsync(_addOrigin);
    }

    private async Task FinishAddAsync(PineScriptEntry entry, IndicatorMetadata meta,
        Dictionary<string, object>? parameters, bool savedInEdit)
    {
        var provider = entry.Provider;
        if (provider == null) return;
        try
        {
            SeriesManager.RegisterSeriesFromMetadata(meta, parameters);
        }
        catch (Exception ex)
        {
            string fail = $"Could not add {entry.Name}: {ex.Message}";
            JournalError(fail);
            Speak(FeedbackType.Error, fail);
            await FocusAsync(_addOrigin);
            return;
        }
        string sentence = savedInEdit
            ? $"Saved and added {entry.Name}."
            : PineIndicatorProvider.AddedSentence(entry.Name, provider.PlotCount, provider.LevelCount);
        _status = sentence;
        await OnClose.InvokeAsync();
        EventBus.Publish(new FeedbackRequestEvent(FeedbackType.StateChange, sentence, false, false,
            Channel: SpeechChannel.Interface));
    }

    private static string NormalizeSource(string source) => source.Replace("\r\n", "\n");

    private void JournalError(string sentence)
    {
        JournalService.Add(new JournalEntry(DateTime.UtcNow, JournalEntryKind.Error, "Pine Script",
            Store.State.Identity.Symbol, sentence));
    }

}
