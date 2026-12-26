using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Sdk.Models;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace AccessibleTrader.BlazorClient.Components;

public partial class IndicatorScriptsPanel : IDisposable
{
    private sealed record UnsavedQuestion(
        string Text, string OriginId, string Action, string? TargetId,
        string? ImportSource, string? ImportName, string? ImportFile,
        IndicatorCheckOutcome? ImportCheck);

    [Parameter] public string Language { get; set; } = "pine";
    [Parameter] public EventCallback OnClose { get; set; }

    private IIndicatorBackend _backend = default!;
    private string _source = "";
    private string _baselineSource = "";
    private string _status = "";
    private bool _reportShown;
    private bool _hasChecked;
    private bool _stale = true;
    private bool _checkedPass;
    private readonly List<IndicatorProblem> _problems = new();
    private readonly List<string> _drawItems = new();
    private readonly List<string> _leftOut = new();
    private readonly List<string> _otherSymbols = new();

    private string? _selectedId;
    private string? _openId;
    private string? _openName;
    private string? _deleteArmId;
    private string _deleteArmName = "";
    private string _deleteArmSentence = "";
    private UnsavedQuestion? _question;
    private IndicatorImportRead? _trustRead;
    private bool _crossTabClose;
    private string _trustSentence = "";
    private string? _logId;
    // The Pine tab's libraries section, asked first when Escape backs out.
    private PineLibraryList? _libraryList;
    private IndicatorScriptItem? _logItem;
    private PineLogView? _logView;

    private string? _pendingConfirmName;
    private IndicatorCheckOutcome? _pendingConfirmCheck;
    private IReadOnlyList<IndicatorParameterMetadata> _confirmInputs = Array.Empty<IndicatorParameterMetadata>();
    private int _confirmOtherCount;
    private bool _pendingConfirmAddedNew;

    private IReadOnlyList<IndicatorScriptItem> Items => _backend.Items;
    private bool IsDirty => _source != _baselineSource;
    public bool HasUnsavedChanges => IsDirty;

    private string SourceLabel => _openId != null && _openName != null
        ? $"Source of {_openName}"
        : _backend.NewSourceLabel;

    protected override void OnInitialized()
    {
        _backend = Language == "cs"
            ? new CSharpIndicatorBackend(CSharpLibrary, SeriesManager, Store, JSRuntime)
            : new PineIndicatorBackend(Library, EventBus, JournalService, SeriesManager, Store, JSRuntime);
        _backend.Changed += OnBackendChanged;
        _selectedId = Items.FirstOrDefault()?.Id;
    }

    private void OnBackendChanged()
    {
        _ = InvokeAsync(() =>
        {
            if (_selectedId != null && _backend.Find(_selectedId) == null)
                _selectedId = null;
            _selectedId ??= Items.FirstOrDefault()?.Id;
            if (_openId != null && _backend.Find(_openId) == null)
            {
                _openId = null;
                _openName = null;
            }
            if (_logId != null)
            {
                _logItem = _backend.Find(_logId);
                if (_logItem == null) _logId = null;
            }
            StateHasChanged();
        });
    }

    private void NormalizeSelection()
    {
        if (_selectedId != null && _backend.Find(_selectedId) != null) return;
        _selectedId = Items.FirstOrDefault()?.Id;
    }

    private string OptId(string id) => $"{Language}-opt-{id}";

    private string OptionText(IndicatorScriptItem item)
    {
        int n = _backend.ChartNames(item.Code).Count;
        string on = n == 0 ? "not on a chart" : n == 1 ? "on 1 chart" : $"on {n} charts";
        string notRunning = item.IsRunning ? "" : ", not running";
        return $"{item.Name}{notRunning}, {on}";
    }

    private void SelectEntry(string id)
    {
        _selectedId = id;
        _deleteArmId = null;
        _trustRead = null;
        StateHasChanged();
    }

    private void OnSourceInput(ChangeEventArgs e)
    {
        _source = e.Value?.ToString() ?? "";
        if (_hasChecked)
        {
            _reportShown = false;
            _problems.Clear();
            _drawItems.Clear();
            _leftOut.Clear();
            _otherSymbols.Clear();
            _status = "";
            _checkedPass = false;
            _stale = true;
        }
    }

    private async Task CheckAsync()
    {
        ClearReport();
        if (string.IsNullOrWhiteSpace(_source))
        {
            _hasChecked = false;
            Speak(FeedbackType.Boundary, "Nothing to check.");
            await FocusAsync($"{Language}-source");
            return;
        }

        var outcome = await _backend.CheckAsync(_source);
        _hasChecked = true;
        _stale = false;
        _checkedPass = outcome.Ok;
        _problems.Clear();
        _problems.AddRange(outcome.Problems);
        _drawItems.Clear();
        _drawItems.AddRange(outcome.DrawItems);
        _leftOut.Clear();
        _leftOut.AddRange(outcome.LeftOut);
        _otherSymbols.Clear();
        _otherSymbols.AddRange(outcome.OtherSymbols ?? Array.Empty<string>());

        if (_problems.Count > 0)
        {
            _reportShown = true;
            var first = _problems[0];
            string sentence = _problems.Count == 1
                ? $"1 problem. It is on line {first.Line}, column {first.Column}. Press F8 in the source field to go to it."
                : $"{_problems.Count} problems. The first is on line {first.Line}, column {first.Column}. " +
                  "Press F8 in the source field to go to it.";
            Speak(FeedbackType.Error, sentence);
            return;
        }
        if (!outcome.Ok)
        {
            _reportShown = false;
            Speak(FeedbackType.Error, outcome.FailureSentence ?? "The script could not be checked.");
            return;
        }

        _reportShown = true;
        Speak(FeedbackType.StateChange, outcome.PassSentence ?? "Ready to add.");
    }

    private void ClearReport()
    {
        _problems.Clear();
        _drawItems.Clear();
        _leftOut.Clear();
        _otherSymbols.Clear();
        _reportShown = false;
        _checkedPass = false;
        _stale = true;
    }

    private void ApplyProblems(IReadOnlyList<IndicatorProblem> problems, bool showReport = true)
    {
        _problems.Clear();
        _problems.AddRange(problems);
        _drawItems.Clear();
        _leftOut.Clear();
        _otherSymbols.Clear();
        _reportShown = showReport && problems.Count > 0;
    }

    private async Task GoToProblemAsync(int index)
    {
        if (index < 0 || index >= _problems.Count) return;
        var p = _problems[index];
        await MoveCaretAsync(p.Line, p.Column);
        Speak(FeedbackType.StateChange, $"Line {p.Line}, column {p.Column}. {p.Message}");
    }

    private async Task MoveCaretAsync(int line, int column)
    {
        string id = $"{Language}-source";
        int offset = IndicatorBackendText.OffsetFor(IndicatorBackendText.SourceLines(_source), line, column);
        try
        {
            await JSRuntime.InvokeVoidAsync("accessibleTrader.focusElement", id);
            await Task.Delay(50);
            await JSRuntime.InvokeVoidAsync("accessibleTrader.setSelectionRange", id, offset, offset);
        }
        catch { }
    }

    private async Task OnSourceKeyDown(KeyboardEventArgs e)
    {
        if (e.Key != "F8") return;
        if (!_hasChecked || _stale)
        {
            Speak(FeedbackType.Boundary, "Check the script first.");
            return;
        }
        if (_problems.Count == 0)
        {
            Speak(FeedbackType.Boundary, "No problems to go to.");
            return;
        }

        string sourceId = $"{Language}-source";
        int caret = 0;
        try { caret = await JSRuntime.InvokeAsync<int>("accessibleTrader.getSelectionStart", new object?[] { sourceId }); }
        catch { }

        if (e.ShiftKey)
        {
            int found = -1;
            for (int i = 0; i < _problems.Count; i++)
                if (_problems[i].Offset < caret) found = i;
            if (found < 0)
            {
                Speak(FeedbackType.Boundary, "First problem.");
                return;
            }
            await MoveToProblemWithCountAsync(found);
        }
        else
        {
            int found = -1;
            for (int i = 0; i < _problems.Count; i++)
            {
                if (_problems[i].Offset > caret) { found = i; break; }
            }
            if (found < 0)
            {
                Speak(FeedbackType.Boundary, "Last problem.");
                return;
            }
            await MoveToProblemWithCountAsync(found);
        }
    }

    private async Task MoveToProblemWithCountAsync(int index)
    {
        var p = _problems[index];
        await MoveCaretAsync(p.Line, p.Column);
        Speak(FeedbackType.StateChange,
            $"Problem {index + 1} of {_problems.Count}. Line {p.Line}, column {p.Column}. {p.Message}");
    }

    private string? ExportGate()
    {
        if (_selectedId == null || _backend.Find(_selectedId) == null)
            return Items.Count == 0 ? "Nothing is saved yet." : "Choose an indicator from the list first.";
        return null;
    }

    private string? AddGate()
    {
        if (string.IsNullOrEmpty(Store.State.Identity.Symbol)) return "Choose a chart first.";
        return null;
    }

    private string? DeleteGate()
    {
        if (_openId == null)
            return string.IsNullOrWhiteSpace(_source) ? "Open an indicator from the list first." : "Save this indicator first.";
        return null;
    }

    private string? ViewLogGate()
    {
        string? reason = _backend.ViewLogGate();
        if (reason != null) return reason;
        if (CurrentLogTarget() == null) return "Choose an indicator from the list first.";
        return null;
    }

    private IndicatorScriptItem? CurrentLogTarget()
    {
        if (_openId != null && _backend.Find(_openId) is { } open) return open;
        if (_selectedId != null) return _backend.Find(_selectedId);
        return null;
    }

    private void Speak(FeedbackType type, string sentence)
    {
        _status = sentence;
        EventBus.Publish(new FeedbackRequestEvent(type, sentence, false, false, Channel: SpeechChannel.Interface));
        _ = InvokeAsync(StateHasChanged);
    }

    private Task ChildSayAsync((FeedbackType Type, string Text) say)
    {
        Speak(say.Type, say.Text);
        return Task.CompletedTask;
    }

    private async Task FocusAsync(string id)
    {
        try { await JSRuntime.InvokeVoidAsync("accessibleTrader.focusElement", id); } catch { }
    }

    private string CurrentName() => _openId != null && _openName != null ? _openName : $"This new {_backend.TabName} indicator";

    private static int LineCount(string source)
    {
        string norm = source.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n');
        return norm.Length == 0 ? 0 : norm.Split('\n').Length;
    }

    public void Dispose()
    {
        if (_backend != null) _backend.Changed -= OnBackendChanged;
    }
}
