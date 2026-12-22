using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Sdk.Models;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace AccessibleTrader.BlazorClient.Components;

public partial class PineScriptsPanel
{
    private sealed record Problem(int Line, int Column, int Offset, string Message, string Snippet);

    [Parameter] public EventCallback OnClose { get; set; }

    private string _source = "";
    private string _status = "";
    private bool _reportShown;
    private bool _hasChecked;
    private bool _stale = true;
    private bool _checkedPass;
    private PineIndicatorProvider? _checkedProvider;
    private readonly List<Problem> _problems = new();
    private readonly List<string> _drawItems = new();
    private readonly List<string> _leftOut = new();
    private int _lastMovedOffset;

    private string SourceLabel => _editingId != null && _editingName != null
        ? $"Source of {_editingName}"
        : "Paste Pine Script source";

    protected override void OnInitialized()
    {
        Library.Changed += OnLibraryChanged;
        _selectedId = Library.Scripts.FirstOrDefault()?.Id;
    }

    private void OnLibraryChanged()
    {
        _ = InvokeAsync(() =>
        {
            NormalizeSelection();
            if (_editingId != null && Library.Find(_editingId) == null)
            {
                _editingId = null;
                _editingName = null;
            }
            if (_logEntryId != null && Library.Find(_logEntryId) == null) _logEntryId = null;
            StateHasChanged();
        });
    }

    private void NormalizeSelection()
    {
        if (_selectedId != null && Library.Find(_selectedId) != null) return;
        _selectedId = Library.Scripts.FirstOrDefault()?.Id;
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
            _status = "";
            _checkedPass = false;
            _stale = true;
            _lastMovedOffset = 0;
        }
    }

    private async Task CheckAsync()
    {
        _problems.Clear();
        _drawItems.Clear();
        _leftOut.Clear();
        _reportShown = false;
        _checkedPass = false;
        _checkedProvider = null;
        _stale = true;
        _lastMovedOffset = 0;

        if (string.IsNullOrWhiteSpace(_source))
        {
            _hasChecked = false;
            Speak(FeedbackType.Boundary, "Paste a script first.");
            await FocusAsync("pine-source");
            return;
        }

        var kind = PineCompiler.Check(_source).Kind;
        if (kind == PineScriptKind.Strategy)
        {
            _hasChecked = true;
            Speak(FeedbackType.Error, "Strategies are not supported yet.");
            return;
        }

        var provider = new PineIndicatorProvider(_source, EventBus, JournalService);
        _hasChecked = true;
        _stale = false;
        _checkedProvider = provider;

        if (provider.Diagnostics.Count > 0 || provider.Unsupported.Count > 0)
        {
            BuildProblems(provider);
            _reportShown = true;
            string sentence = _problems.Count == 1
                ? "1 problem. Press Tab to reach it."
                : $"{_problems.Count} problems. Press Tab to reach the list.";
            Speak(FeedbackType.Error, sentence);
            return;
        }

        var meta = provider.GetIndicators().FirstOrDefault();
        if (!provider.CanRun || meta is null || meta.Components.Count == 0)
        {
            string title = provider.Title ?? "Pine Script";
            Speak(FeedbackType.Error, $"{title} draws nothing. Nothing to add.");
            return;
        }

        _checkedPass = true;
        _reportShown = true;
        _drawItems.AddRange(BuildDrawItems(provider, meta));
        string kindWord = kind switch
        {
            PineScriptKind.Strategy => "strategy",
            PineScriptKind.Library => "library",
            _ => "indicator",
        };
        string counts = string.Join(", ", BuildPassCounts(provider, meta));
        string pass = $"{provider.Title ?? provider.Name}, version {provider.Version} {kindWord}: {counts}. Ready to add.";
        Speak(FeedbackType.StateChange, pass);
    }

    private void BuildProblems(PineIndicatorProvider provider)
    {
        string[] lines = SourceLines(_source);
        foreach (var d in provider.Diagnostics.OrderBy(d => d.Span.Line).ThenBy(d => d.Span.Column))
            _problems.Add(MakeProblem(lines, d.Span.Line, d.Span.Column, d.Message));
        foreach (var u in provider.Unsupported.OrderBy(u => u.Span.Line).ThenBy(u => u.Span.Column))
            _problems.Add(MakeProblem(lines, u.Span.Line, u.Span.Column, u.Message));
    }

    private static Problem MakeProblem(string[] lines, int line, int column, string message)
    {
        int offset = OffsetFor(lines, line, column);
        string snippet = "";
        if (line >= 1 && line <= lines.Length)
        {
            snippet = lines[line - 1].Trim();
            if (snippet.Length > 80) snippet = snippet[..80] + "…";
        }
        return new Problem(line, column, offset, message, snippet);
    }

    private static string[] SourceLines(string source) =>
        source.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

    private static int OffsetFor(string[] lines, int line, int column)
    {
        int target = Math.Max(1, line);
        int offset = 0;
        for (int i = 0; i < target - 1 && i < lines.Length; i++)
            offset += lines[i].Length + 1;
        if (target - 1 >= lines.Length) offset = Math.Max(0, offset - 1);
        return Math.Clamp(offset + Math.Max(0, column - 1), 0, int.MaxValue);
    }

    private int OffsetFor(int line, int column) => OffsetFor(SourceLines(_source), line, column);

    private async Task GoToProblemAsync(int index)
    {
        if (index < 0 || index >= _problems.Count) return;
        var p = _problems[index];
        await MoveCaretAsync(p.Line, p.Column);
        Speak(FeedbackType.StateChange, $"Line {p.Line}, column {p.Column}. {p.Message}");
    }

    private async Task MoveCaretAsync(int line, int column)
    {
        int offset = OffsetFor(line, column);
        _lastMovedOffset = offset;
        try
        {
            await JSRuntime.InvokeVoidAsync("accessibleTrader.focusElement", "pine-source");
            await Task.Delay(50);
            await JSRuntime.InvokeVoidAsync("accessibleTrader.setSelectionRange", "pine-source", offset, offset);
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

        int caret = 0;
        try { caret = await JSRuntime.InvokeAsync<int>("accessibleTrader.getSelectionStart", new object?[] { "pine-source" }); }
        catch { }
        if (caret == 0 && _lastMovedOffset > 0) caret = _lastMovedOffset;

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

    private string? AddGate()
    {
        if (!_hasChecked || _stale || !_checkedPass) return "Check the script first.";
        if (string.IsNullOrEmpty(Store.State.Identity.Symbol)) return "Choose a chart first.";
        return null;
    }

    private string? SaveGate()
    {
        if (_editingId == null) return "Check the script first.";
        return AddGate();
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

    public void Dispose()
    {
        Library.Changed -= OnLibraryChanged;
    }
}
