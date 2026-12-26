using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace AccessibleTrader.BlazorClient.Components;

/// <summary>
/// The Builder outline: five lists of sentences (properties, conditions, entries, exits, limits)
/// that can be read, edited through short forms, moved, deleted, undone, checked and saved.
/// See docs/STRATEGY_DESIGN.md section 14 and the Strategies window checklist.
/// </summary>
public partial class StrategyOutlineEditor : IDisposable
{
    [Parameter] public StrategyOutline? Source { get; set; }
    [Parameter] public EventCallback<StrategyOutline> OnSaved { get; set; }
    /// <summary>Milliseconds each character of a sentence waits during Read outline. Tests set 0.</summary>
    [Parameter] public int ReadMsPerChar { get; set; } = 55;

    [Inject] private IOutlineLibrary Library { get; set; } = default!;
    [Inject] private ISignalCatalog Catalog { get; set; } = default!;
    [Inject] private IEventBus EventBus { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    public const int UndoDepth = 20;

    private static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static readonly OutlineSection[] Sections =
    {
        OutlineSection.Properties, OutlineSection.Conditions, OutlineSection.Entries,
        OutlineSection.Exits, OutlineSection.Limits
    };

    private StrategyOutline? _work;
    private string _loadedId = "";
    private string _baselineJson = "";
    private readonly List<StrategyOutline> _undo = new();
    private OutlineCheckResult? _check;
    private int _problemAt = -1;
    private readonly Dictionary<OutlineSection, int> _cur = Sections.ToDictionary(s => s, _ => 0);
    private OutlineSection _lastSection = OutlineSection.Conditions;
    private string? _pendingFocus;

    // question and form state
    private bool _askDelete;
    private OutlineSection _askSection;
    private string _askText = "";
    private string? _form;            // property, condition, member, entry, exit, limit
    private bool _formIsNew;
    // What the outline was before a new line was added, and how deep the undo list was, so cancelling or applying
    // the new line (after any trips into member forms) leaves exactly one undo step or none.
    private StrategyOutline? _newBase;
    private int _newDepth;
    private int _fa, _fb, _fm;        // indices: condition/entry/limit, exit, member
    private bool _memberFromCondition;
    private readonly Dictionary<string, string> _vals = new();
    private string? _formError;
    // The field the form error is about: it is marked invalid, described by the error and focused.
    private string? _errorField;
    private string? _formOpener;
    private bool _reading;
    private string? _status;

    private sealed record Field(string Key, string Label, string Type, IReadOnlyList<(string Value, string Text)>? Options = null);

    // ----- state -------------------------------------------------------------------------

    public bool IsDirty => _work != null && Serialize(_work) != _baselineJson;

    /// <summary>The strategy as it stands in the editor, saved or not.</summary>
    public StrategyOutline? Working => _work;

    private static string Serialize(StrategyOutline o) => JsonSerializer.Serialize(o with { UpdatedUtc = default }, Json);

    protected override void OnParametersSet()
    {
        if (Source == null) { _work = null; _loadedId = ""; return; }
        if (Source.Id != _loadedId)
        {
            _loadedId = Source.Id;
            Load(Source);
        }
    }

    private void Load(StrategyOutline o)
    {
        _work = o;
        _baselineJson = Serialize(o);
        _undo.Clear(); _check = null; _problemAt = -1; _form = null; _askDelete = false; _reading = false;
        foreach (var s in Sections) _cur[s] = 0;
    }

    /// <summary>Throws away unsaved edits.</summary>
    public void Discard() { if (Source != null) Load(Source); StateHasChanged(); }

    private void Speak(FeedbackType type, string sentence) =>
        EventBus.Publish(new FeedbackRequestEvent(type, sentence, false, false, Channel: SpeechChannel.Interface));

    private void Say(string sentence) { _status = sentence; Speak(FeedbackType.StateChange, sentence); }

    private IReadOnlyList<OutlineLine> AllLines => _work == null ? Array.Empty<OutlineLine>() : OutlineSentences.Lines(_work, _check, Catalog);

    private List<OutlineLine> LinesOf(OutlineSection s) => AllLines.Where(l => l.Section == s).ToList();

    private static string SectionName(OutlineSection s) => s.ToString();
    private static string OptId(OutlineSection s, int i) => $"outline-opt-{s.ToString().ToLowerInvariant()}-{i}";
    private static string AddId(OutlineSection s) => $"outline-{s.ToString().ToLowerInvariant()}-add";
    private static string BtnId(OutlineSection s, string a) => $"outline-{s.ToString().ToLowerInvariant()}-{a}";

    private int Count(OutlineSection s) => LinesOf(s).Count;

    private int CurIndex(OutlineSection s) { int n = Count(s); return n == 0 ? 0 : Math.Clamp(_cur[s], 0, n - 1); }

    private (int Entry, int Exit) ExitAt(int row)
    {
        int n = 0;
        for (int e = 0; e < _work!.Entries.Count; e++)
            for (int x = 0; x < _work.Entries[e].Exits.Count; x++)
                if (n++ == row) return (e, x);
        return (-1, -1);
    }

    private void Commit(StrategyOutline next)
    {
        _undo.Add(_work!);
        if (_undo.Count > UndoDepth) _undo.RemoveAt(0);
        _work = next; _check = null; _problemAt = -1;
    }

    private async Task FocusAsync(string id)
    {
        try { await JS.InvokeVoidAsync("accessibleTrader.focusElement", id); } catch { }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_pendingFocus == null) return;
        string id = _pendingFocus; _pendingFocus = null;
        await FocusAsync(id);
    }

    private void FocusRow(OutlineSection s, int i) => _pendingFocus = Count(s) == 0 ? AddId(s) : OptId(s, Math.Clamp(i, 0, Count(s) - 1));

    // ----- list keys ---------------------------------------------------------------------

    private async Task OnRootKeyDown(KeyboardEventArgs e)
    {
        // Inside a form (or over the delete question) Ctrl+Z belongs to the field: the browser undoes the typing.
        if (e.CtrlKey && !e.AltKey && !e.ShiftKey && string.Equals(e.Key, "z", StringComparison.OrdinalIgnoreCase))
        {
            if (_form == null && !_askDelete) UndoNow();
            return;
        }
        if (e.Key == "F8" && !e.CtrlKey && !e.AltKey) { await NextProblemAsync(e.ShiftKey ? -1 : 1); }
    }

    private async Task OnListKeyDown(OutlineSection s, KeyboardEventArgs e)
    {
        int n = Count(s);
        _lastSection = s;
        if (e.AltKey && !e.CtrlKey && (e.Key == "ArrowUp" || e.Key == "ArrowDown")) { MoveCurrent(s, e.Key == "ArrowUp" ? -1 : 1); return; }
        if (e.CtrlKey || e.AltKey) return;
        int cur = CurIndex(s);
        switch (e.Key)
        {
            case "ArrowDown" when n > 0: _cur[s] = Math.Min(cur + 1, n - 1); await SpeakRowAsync(s); break;
            case "ArrowUp" when n > 0: _cur[s] = Math.Max(cur - 1, 0); await SpeakRowAsync(s); break;
            case "Home" when n > 0: _cur[s] = 0; await SpeakRowAsync(s); break;
            case "End" when n > 0: _cur[s] = n - 1; await SpeakRowAsync(s); break;
            case "Enter" when n > 0: OpenEdit(s, cur); break;
            case " " when n > 0: Speak(FeedbackType.Info, LinesOf(s)[cur].Detail); break;
            case "Delete" when s != OutlineSection.Properties && n > 0: AskDelete(s, cur); break;
            case "PageDown": await JumpSectionAsync(s, 1); break;
            case "PageUp": await JumpSectionAsync(s, -1); break;
        }
    }

    private async Task SpeakRowAsync(OutlineSection s)
    {
        FocusRow(s, _cur[s]);
        // The 700 ms "Now:" speech of the design is the screen reader's own reading of the focused
        // option; nothing extra is published while arrowing.
        await Task.CompletedTask;
    }

    private async Task JumpSectionAsync(OutlineSection s, int dir)
    {
        int i = Array.IndexOf(Sections, s) + dir;
        if (i < 0 || i >= Sections.Length) return;
        _cur[Sections[i]] = CurIndex(Sections[i]);
        FocusRow(Sections[i], _cur[Sections[i]]);
        await Task.CompletedTask;
    }

    private Task SelectRow(OutlineSection s, int i) { _cur[s] = i; _lastSection = s; return Task.CompletedTask; }

    private async Task OnToolbarKeyDown(OutlineSection s, KeyboardEventArgs e)
    {
        if (e.CtrlKey || e.AltKey) return;
        var ids = ToolbarActions(s).Select(a => BtnId(s, a.Key)).ToList();
        int at = ids.IndexOf(_toolbarStop.GetValueOrDefault(s, ids[0]));
        int to = e.Key switch { "ArrowRight" => (at + 1) % ids.Count, "ArrowLeft" => (at - 1 + ids.Count) % ids.Count, "Home" => 0, "End" => ids.Count - 1, _ => -1 };
        if (to < 0) return;
        _toolbarStop[s] = ids[to];
        _pendingFocus = ids[to];
        await Task.CompletedTask;
    }

    private readonly Dictionary<OutlineSection, string> _toolbarStop = new();

    private IReadOnlyList<(string Key, string Label)> ToolbarActions(OutlineSection s) => s switch
    {
        OutlineSection.Properties => new[] { ("edit", "Edit properties") },
        OutlineSection.Conditions => new[] { ("add", "Add condition"), ("edit", "Edit"), ("delete", "Delete"), ("up", "Move up"), ("down", "Move down") },
        OutlineSection.Entries => new[] { ("add", "Add entry"), ("edit", "Edit"), ("delete", "Delete"), ("up", "Move up"), ("down", "Move down") },
        OutlineSection.Exits => new[] { ("add", "Add exit"), ("edit", "Edit"), ("delete", "Delete"), ("up", "Move up"), ("down", "Move down") },
        _ => new[] { ("add", "Add limit"), ("edit", "Edit"), ("delete", "Delete"), ("up", "Move up"), ("down", "Move down") },
    };

    private string ToolbarStop(OutlineSection s)
    {
        var ids = ToolbarActions(s).Select(a => BtnId(s, a.Key)).ToList();
        string stop = _toolbarStop.GetValueOrDefault(s, ids[0]);
        return ids.Contains(stop) ? stop : ids[0];
    }

    private string? Gate(OutlineSection s, string action)
    {
        int n = Count(s);
        string name = SectionName(s).ToLowerInvariant();
        switch (action)
        {
            case "add":
                return s == OutlineSection.Exits && _work!.Entries.Count == 0 ? "Add an entry first. An exit belongs to an entry." : null;
            case "edit":
                return n == 0 ? $"There is nothing in {name} yet." : null;
            case "delete":
                return n == 0 ? $"There is nothing in {name} to delete." : null;
            case "up":
                return n == 0 ? $"There is nothing in {name} to move." : MoveGate(s, -1);
            case "down":
                return n == 0 ? $"There is nothing in {name} to move." : MoveGate(s, 1);
        }
        return null;
    }

    private string? MoveGate(OutlineSection s, int dir)
    {
        int cur = CurIndex(s);
        if (s == OutlineSection.Exits)
        {
            var (e, x) = ExitAt(cur);
            int count = _work!.Entries[e].Exits.Count;
            return (dir < 0 && x == 0) ? "This exit is already the first of its entry." : (dir > 0 && x == count - 1) ? "This exit is already the last of its entry." : null;
        }
        return (dir < 0 && cur == 0) ? "It is already first." : (dir > 0 && cur == Count(s) - 1) ? "It is already last." : null;
    }

    private async Task ToolbarClick(OutlineSection s, string action)
    {
        _lastSection = s;
        _toolbarStop[s] = BtnId(s, action);
        int cur = CurIndex(s);
        switch (action)
        {
            case "add": AddNew(s); break;
            case "edit": OpenEdit(s, cur); break;
            case "delete": AskDelete(s, cur); break;
            case "up": MoveCurrent(s, -1); break;
            case "down": MoveCurrent(s, 1); break;
        }
        await Task.CompletedTask;
    }

    // ----- add, move, delete, undo ---------------------------------------------------------

    private void AddNew(OutlineSection s)
    {
        _formOpener = BtnId(s, "add");
        _newBase = _work; _newDepth = _undo.Count;
        switch (s)
        {
            case OutlineSection.Conditions:
                Commit(OutlineEdits.AddCondition(_work!, out _));
                _cur[s] = _work!.Conditions.Count - 1;
                OpenForm("condition", _cur[s], 0, true);
                break;
            case OutlineSection.Entries:
                Commit(OutlineEdits.AddEntry(_work!, out _));
                _cur[s] = _work!.Entries.Count - 1;
                OpenForm("entry", _cur[s], 0, true);
                break;
            case OutlineSection.Exits:
                int entry = _lastSectionForExit();
                Commit(OutlineEdits.AddExit(_work!, entry, new OutlineExit(OutlineExitKind.Stop, new StopSource(StopSourceKind.PercentOfPrice, 0.5))));
                int row = _work!.Entries.Take(entry).Sum(e => e.Exits.Count) + _work.Entries[entry].Exits.Count - 1;
                _cur[s] = row;
                OpenForm("exit", entry, _work.Entries[entry].Exits.Count - 1, true);
                break;
            case OutlineSection.Limits:
                Commit(OutlineEdits.AddLimit(_work!, new OutlineLimit(OutlineLimitKind.MinRewardRisk, 2)));
                _cur[s] = _work!.Limits.Count - 1;
                OpenForm("limit", _cur[s], 0, true);
                break;
        }
    }

    // An exit goes to the entry whose line, or whose exit line, was last focused.
    private int _lastSectionForExit()
    {
        if (_lastSection == OutlineSection.Exits && Count(OutlineSection.Exits) > 0) return ExitAt(CurIndex(OutlineSection.Exits)).Entry;
        return Math.Clamp(_cur[OutlineSection.Entries], 0, _work!.Entries.Count - 1);
    }

    private void MoveCurrent(OutlineSection s, int dir)
    {
        if (Count(s) == 0 || MoveGate(s, dir) != null)
        {
            Speak(FeedbackType.Error, Count(s) == 0 ? "Nothing to move." : MoveGate(s, dir)!);
            return;
        }
        int cur = CurIndex(s);
        switch (s)
        {
            case OutlineSection.Conditions: Commit(OutlineEdits.MoveCondition(_work!, cur, dir)); break;
            case OutlineSection.Entries: Commit(OutlineEdits.MoveEntry(_work!, cur, dir)); break;
            case OutlineSection.Limits: Commit(OutlineEdits.MoveLimit(_work!, cur, dir)); break;
            case OutlineSection.Exits:
                var (e, x) = ExitAt(cur);
                Commit(OutlineEdits.MoveExit(_work!, e, x, dir));
                break;
        }
        _cur[s] = cur + dir;
        FocusRow(s, _cur[s]);
        Speak(FeedbackType.StateChange, $"Moved {(dir < 0 ? "up" : "down")}. Now {_cur[s] + 1} of {Count(s)}.");
    }

    private void AskDelete(OutlineSection s, int i)
    {
        if (s == OutlineSection.Properties || Count(s) == 0) return;
        _askDelete = true; _askSection = s;
        var line = LinesOf(s)[i];
        string extra = "";
        if (s == OutlineSection.Conditions)
        {
            var users = OutlineEdits.UsersOf(_work!, _work!.Conditions[i].Name);
            if (users.Count > 0) extra = $" It is used by {string.Join(", ", users)}, which will then have a problem.";
        }
        _askText = $"Delete {line.Place}?{extra} You can undo it with Control Z.";
        _pendingFocus = "outline-delete-cancel";
        Speak(FeedbackType.Info, _askText);
    }

    private void CancelDelete()
    {
        _askDelete = false;
        Speak(FeedbackType.StateChange, "Delete cancelled.");
        FocusRow(_askSection, _cur[_askSection]);
    }

    private void ConfirmDelete()
    {
        var s = _askSection; int i = CurIndex(s);
        string place = LinesOf(s)[i].Place;
        _askDelete = false;
        switch (s)
        {
            case OutlineSection.Conditions: Commit(OutlineEdits.DeleteCondition(_work!, i)); break;
            case OutlineSection.Entries: Commit(OutlineEdits.DeleteEntry(_work!, i)); break;
            case OutlineSection.Limits: Commit(OutlineEdits.DeleteLimit(_work!, i)); break;
            case OutlineSection.Exits: var (e, x) = ExitAt(i); Commit(OutlineEdits.DeleteExit(_work!, e, x)); break;
        }
        int after = Count(s);
        int focus = OutlineEdits.FocusAfterDelete(i, after);
        _cur[s] = Math.Max(focus, 0);
        _pendingFocus = focus < 0 ? AddId(s) : OptId(s, focus);
        Speak(FeedbackType.StateChange, $"Deleted {place}. " + (focus < 0 ? $"No {SectionName(s).ToLowerInvariant()} left." : $"Now on {LinesOf(s)[focus].Place}."));
    }

    private string? UndoGate() => _undo.Count == 0 ? "Nothing to undo." : null;

    private void UndoNow()
    {
        if (_undo.Count == 0) { Speak(FeedbackType.Error, "Nothing to undo."); return; }
        var before = AllLines.Select(l => (l.Place, l.Sentence)).ToList();
        _work = _undo[^1]; _undo.RemoveAt(_undo.Count - 1); _check = null; _problemAt = -1;
        _form = null; _memberFromCondition = false; _memberIsNew = false; _conditionStash = null; _formIsNew = false; _newBase = null;
        foreach (var s in Sections) _cur[s] = Math.Clamp(_cur[s], 0, Math.Max(Count(s) - 1, 0));
        FocusRow(_lastSection, _cur[_lastSection]);
        var after = AllLines.Select(l => (l.Place, l.Sentence)).ToList();
        Speak(FeedbackType.StateChange, "Undone." + UndoDetail(before, after));
    }

    private static string UndoDetail(List<(string Place, string Sentence)> before, List<(string Place, string Sentence)> after)
    {
        if (after.Count > before.Count)
        {
            var back = after.FirstOrDefault(a => before.All(b => b.Sentence != a.Sentence));
            return back.Place != null ? $" {back.Place} is back." : "";
        }
        if (after.Count < before.Count)
        {
            var gone = before.FirstOrDefault(b => after.All(a => a.Sentence != b.Sentence));
            return gone.Place != null ? $" {gone.Place} is gone." : "";
        }
        if (before.Select(b => b.Sentence).OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(after.Select(a => a.Sentence).OrderBy(x => x, StringComparer.Ordinal))
            && !before.Select(b => b.Sentence).SequenceEqual(after.Select(a => a.Sentence)))
            return " Move reverted.";
        for (int i = 0; i < after.Count; i++)
            if (before[i].Sentence != after[i].Sentence) return $" {after[i].Place} reverted.";
        return "";
    }

    // ----- check ---------------------------------------------------------------------------

    private void CheckNow()
    {
        _check = new OutlineChecker().Check(_work!);
        _problemAt = -1;
        int n = _check.Problems.Count;
        Speak(n == 0 ? FeedbackType.StateChange : FeedbackType.Info,
            n == 0 ? "Checked. No problems."
                : n == 1 ? $"1 problem. It is {_check.Problems[0]}. Press F8 to go to it."
                : $"{n} problems. The first is {_check.Problems[0]}. Press F8 to go to it.");
    }

    private async Task NextProblemAsync(int dir)
    {
        if (_check == null) CheckNow();
        var problems = _check!.Problems;
        if (problems.Count == 0) { return; }
        _problemAt = dir > 0 ? (_problemAt + 1) % problems.Count : (_problemAt <= 0 ? problems.Count - 1 : _problemAt - 1);
        var p = problems[_problemAt];
        string lead = _problemAt == problems.Count - 1 && dir > 0 && problems.Count > 1
            ? $"Last problem. {_problemAt + 1} of {problems.Count}. "
            : $"Problem {_problemAt + 1} of {problems.Count}. ";
        Speak(FeedbackType.Info, lead + p.ToString());
        var line = AllLines.Select((l, i) => (l, i)).FirstOrDefault(x => x.l.Place == p.Place);
        if (line.l != null)
        {
            var s = line.l.Section;
            _cur[s] = LinesOf(s).FindIndex(l => l.Place == p.Place);
            _lastSection = s;
            FocusRow(s, _cur[s]);
        }
        await Task.CompletedTask;
    }

    // ----- read outline --------------------------------------------------------------------

    private async Task ReadOutlineAsync()
    {
        if (_reading) return;
        _reading = true;
        StateHasChanged();
        var texts = new List<string> { OutlineSentences.Summary(_work!, _check) };
        texts.AddRange(AllLines.Select(l => l.Sentence));
        foreach (var t in texts)
        {
            if (!_reading) return;
            Speak(FeedbackType.Info, t);
            if (ReadMsPerChar > 0) await Task.Delay(Math.Clamp(t.Length * ReadMsPerChar, 700, 7000));
            else await Task.Yield();
        }
        if (_reading) { _reading = false; Speak(FeedbackType.StateChange, "End of outline."); }
        StateHasChanged();
    }

    // ----- save ----------------------------------------------------------------------------

    private string? SaveGate() => IsDirty ? null : "There are no changes to save.";

    public async Task<bool> SaveAsync()
    {
        if (_work == null) return false;
        var saved = _work with { UpdatedUtc = DateTime.UtcNow };
        Library.Upsert(saved);
        Library.Save();
        _work = saved;
        _baselineJson = Serialize(saved);
        _undo.Clear();
        Say($"Saved {saved.Name}.");
        await OnSaved.InvokeAsync(saved);
        return true;
    }

    // ----- Escape --------------------------------------------------------------------------

    /// <summary>One Escape closes one layer. Returns true when it closed one.</summary>
    public async Task<bool> BackOutAsync()
    {
        if (_reading) { _reading = false; Speak(FeedbackType.StateChange, "Stopped reading."); StateHasChanged(); return true; }
        if (_askDelete) { CancelDelete(); StateHasChanged(); return true; }
        if (_form != null) { await CancelFormAsync(); StateHasChanged(); return true; }
        return false;
    }

    // ----- forms ---------------------------------------------------------------------------

    private void OpenEdit(OutlineSection s, int i)
    {
        _formOpener = OptId(s, i);
        switch (s)
        {
            case OutlineSection.Properties: OpenForm("property", 0, 0, false); break;
            case OutlineSection.Conditions: OpenForm("condition", i, 0, false); break;
            case OutlineSection.Entries: OpenForm("entry", i, 0, false); break;
            case OutlineSection.Exits: var (e, x) = ExitAt(i); OpenForm("exit", e, x, false); break;
            case OutlineSection.Limits: OpenForm("limit", i, 0, false); break;
        }
    }

    private void OpenForm(string kind, int a, int b, bool isNew)
    {
        _form = kind; _fa = a; _fb = b; _formIsNew = isNew; _formError = null; _errorField = null; _vals.Clear();
        FillValues();
        _pendingFocus = "outline-f-" + Fields().First().Key;
        Speak(FeedbackType.Info, FormTitle());
    }

    private string FormTitle() => _form switch
    {
        "property" => "Properties form.",
        "condition" => $"{(_formIsNew ? "New condition" : OutlinePlaces.Condition(_work!.Conditions[_fa]))} form.",
        "member" => "Member form.",
        "entry" => $"{(_formIsNew ? "New entry" : OutlinePlaces.Entry(_work!.Entries[_fa]))} form.",
        "exit" => $"{(_formIsNew ? "New exit" : OutlinePlaces.Exit(_work!.Entries[_fa], _fb + 1))} form.",
        _ => $"{(_formIsNew ? "New limit" : OutlinePlaces.Limit(_fa + 1))} form."
    };

    private static string Num(double d) => d.ToString("0.########", CultureInfo.InvariantCulture);

    private static string Words(Enum e) => Regex.Replace(e.ToString(), "(?<=[a-z])(?=[A-Z])", " ").ToLowerInvariant();

    private static IReadOnlyList<(string, string)> EnumOptions<T>() where T : struct, Enum =>
        Enum.GetValues<T>().Select(v => (v.ToString(), Words(v))).ToList();

    private IReadOnlyList<(string, string)> ConditionOptions(string? exceptName = null) =>
        _work!.Conditions.Where(c => c.Name != exceptName).Select(c => (c.Name, c.Name)).ToList();

    private void FillValues()
    {
        var p = _work!.Properties;
        switch (_form)
        {
            case "property":
                _vals["mode"] = p.ExecutionMode.ToString();
                _vals["auto"] = p.IsAutoActivate ? "true" : "false";
                _vals["ha"] = p.SignalsOnHeikinAshi ? "true" : "false";
                _vals["equity"] = Num(p.NotionalEquity);
                _vals["pyramid"] = p.PyramidingLimit.ToString(CultureInfo.InvariantCulture);
                _vals["fill"] = p.FillRules.ToString();
                break;
            case "condition":
                var c = _work.Conditions[_fa];
                _vals["name"] = c.Name; _vals["kind"] = c.Kind.ToString(); _vals["points"] = c.PointsNeeded == null ? "" : Num(c.PointsNeeded.Value);
                _vals["note"] = c.Note ?? "";
                break;
            case "member":
                var m = _work.Conditions[_fa].Members[_fm];
                _vals["type"] = m.Signal != null ? "signal" : "condition";
                _vals["cond"] = m.ConditionName ?? "";
                _vals["points"] = Num(m.Points); _vals["bars"] = m.Bars.ToString(CultureInfo.InvariantCulture);
                var leaf = m.Signal;
                _vals["signal"] = leaf?.SignalDescriptorId ?? "";
                _vals["op"] = (leaf?.Operator ?? LeafOperator.GreaterThan).ToString();
                _vals["value"] = Num(leaf?.Value ?? 0); _vals["value2"] = leaf?.Value2 == null ? "" : Num(leaf.Value2.Value);
                _vals["within"] = (leaf?.WithinNBars ?? 1).ToString(CultureInfo.InvariantCulture);
                _vals["second"] = leaf?.SecondSignalDescriptorId ?? "";
                _vals["tf"] = leaf?.Timeframe ?? "";
                break;
            case "entry":
                var en = _work.Entries[_fa];
                _vals["name"] = en.Name ?? ""; _vals["side"] = en.Side.ToString(); _vals["when"] = en.WhenCondition; _vals["order"] = en.Order.ToString();
                _vals["note"] = en.Note ?? "";
                break;
            case "exit":
                var x = _work.Entries[_fa].Exits[_fb];
                _vals["kind"] = x.Kind.ToString();
                _vals["stopkind"] = (x.Stop?.Kind ?? StopSourceKind.PercentOfPrice).ToString();
                _vals["percent"] = Num(x.Stop?.PercentValue ?? 0.5);
                _vals["atrmult"] = Num(x.Kind == OutlineExitKind.TrailByAtr ? x.AtrMultiple ?? 2 : x.Stop?.AtrMultiple ?? 1.5);
                _vals["atrperiod"] = (x.Kind == OutlineExitKind.TrailByAtr ? x.AtrPeriod : x.Stop?.AtrPeriod ?? 14).ToString(CultureInfo.InvariantCulture);
                _vals["lookback"] = (x.Stop?.LookbackBars ?? 20).ToString(CultureInfo.InvariantCulture);
                _vals["fixed"] = Num(x.Stop?.FixedPrice ?? 0);
                _vals["cond"] = x.ConditionName ?? "";
                _vals["bars"] = x.Bars.ToString(CultureInfo.InvariantCulture);
                _vals["multiple"] = Num(x.Rungs?.FirstOrDefault()?.Multiple ?? 2);
                break;
            case "limit":
                var l = _work.Limits[_fa];
                _vals["kind"] = l.Kind.ToString(); _vals["value"] = Num(l.Value); _vals["end"] = l.EndValue == null ? "" : Num(l.EndValue.Value);
                break;
        }
    }

    private string V(string key) => _vals.GetValueOrDefault(key, "");

    private IReadOnlyList<(string, string)> SignalOptions() =>
        Catalog.All.Select(d => (d.Id, d.DisplayLabel)).ToList();

    private IReadOnlyList<Field> Fields()
    {
        var yn = new[] { ("true", "yes"), ("false", "no") };
        switch (_form)
        {
            case "property":
                return new Field[]
                {
                    new("mode", "Execution mode", "select", new[] { ("Suggestion", "suggestion, it only alerts you"), ("Auto", "auto, it places orders") }),
                    new("auto", "Start with the app", "select", yn),
                    new("ha", "Signals on Heikin Ashi", "select", yn),
                    new("equity", "Notional equity", "number"),
                    new("pyramid", "Entries open at once, per side", "number"),
                    new("fill", "When orders fill", "select", EnumOptions<FillRules>()),
                };
            case "condition":
                var f = new List<Field> { new("name", "Name", "text"), new("kind", "Kind", "select", EnumOptions<ConditionKind>()) };
                if (V("kind") is "AtLeastPoints" or "MoreThanZeroPoints") f.Add(new("points", "Points needed", "number"));
                f.Add(new("note", "Note", "text"));
                return f;
            case "member":
                var m = new List<Field> { new("type", "Member is", "select", new[] { ("signal", "a signal"), ("condition", "another condition") }) };
                if (V("type") == "condition")
                    m.Add(new("cond", "Condition", "select", ConditionOptions(_work!.Conditions[_fa].Name)));
                else
                {
                    m.Add(new("signal", "Signal", "select", SignalOptions()));
                    m.Add(new("op", "Operator", "select", EnumOptions<LeafOperator>()));
                    if (V("op") is "GreaterThan" or "LessThan" or "Between" or "CrossesAbove" or "CrossesBelow" or "PriceRejectsLevel" or "PriceBreaksLevel")
                        m.Add(new("value", "Value", "number"));
                    if (V("op") == "Between") m.Add(new("value2", "Upper bound", "number"));
                    if (V("op") is "CrossesAboveLine" or "CrossesBelowLine") m.Add(new("second", "Crosses against", "select", SignalOptions()));
                    if (V("op") is "FiredWithin" or "PriceRejectsLevel") m.Add(new("within", "Within the last bars", "number"));
                    m.Add(new("tf", "Timeframe, blank for the chart's own", "text"));
                }
                m.Add(new("points", "Points", "number"));
                m.Add(new("bars", "Bars to wait after the previous member", "number"));
                return m;
            case "entry":
                return new Field[]
                {
                    new("name", "Name", "text"),
                    new("side", "Side", "select", new[] { ("Buy", "buy"), ("Sell", "sell") }),
                    new("when", "Enter when", "select", ConditionOptions()),
                    new("order", "Order type", "select", EnumOptions<OutlineOrderType>()),
                    new("note", "Note", "text"),
                };
            case "exit":
                var x = new List<Field> { new("kind", "Exit kind", "select", EnumOptions<OutlineExitKind>()) };
                switch (V("kind"))
                {
                    case "Stop":
                        x.Add(new("stopkind", "Stop at", "select", new[] { ("PercentOfPrice", "a percent of price"), ("AtrMultiple", "a multiple of ATR"), ("BelowSwingLow", "below the recent swing low"), ("Fixed", "a fixed price") }));
                        if (V("stopkind") == "PercentOfPrice") x.Add(new("percent", "Percent", "number"));
                        if (V("stopkind") == "AtrMultiple") { x.Add(new("atrmult", "ATR multiple", "number")); x.Add(new("atrperiod", "ATR period", "number")); }
                        if (V("stopkind") == "BelowSwingLow") x.Add(new("lookback", "Bars to look back", "number"));
                        if (V("stopkind") == "Fixed") x.Add(new("fixed", "Price", "number"));
                        break;
                    case "Targets": x.Add(new("multiple", "Target, in times the risk", "number")); break;
                    case "TrailByAtr": x.Add(new("atrmult", "ATR multiple", "number")); x.Add(new("atrperiod", "ATR period", "number")); break;
                    case "ExitOnCondition": x.Add(new("cond", "Exit when", "select", ConditionOptions())); break;
                    case "ExitAfterBars": x.Add(new("bars", "Bars", "number")); break;
                }
                return x;
            default:
                var l = new List<Field> { new("kind", "Limit", "select", EnumOptions<OutlineLimitKind>()), new("value", "Value", "number") };
                if (V("kind") == "TradingHours") l.Add(new("end", "Ends at, in minutes after midnight", "number"));
                return l;
        }
    }

    private void SetVal(string key, ChangeEventArgs e)
    {
        var before = Fields().Select(f => (f.Key, f.Label)).ToList();
        _vals[key] = e.Value?.ToString() ?? ""; _formError = null; _errorField = null;
        var after = Fields().Select(f => (f.Key, f.Label)).ToList();
        // A choice that adds or removes fields says so, since nothing else tells a screen reader user the form changed.
        var added = after.Where(a => before.All(b => b.Key != a.Key)).Select(a => a.Label).ToList();
        int removed = before.Count(b => after.All(a => a.Key != b.Key));
        if (added.Count > 0) Speak(FeedbackType.Info, $"Now {added.Count} more {(added.Count == 1 ? "field" : "fields")}: {string.Join(", ", added)}.");
        else if (removed > 0) Speak(FeedbackType.Info, $"Now {removed} fewer {(removed == 1 ? "field" : "fields")}.");
    }

    /// <summary>Notes which field <paramref name="message"/> is about and returns the message.</summary>
    private string Bad(string fieldKey, string message)
    {
        _errorField = fieldKey;
        return message;
    }

    // A field the form cannot be applied without: every number, a condition's name, and a choice
    // that may be empty (an entry's condition, a member's signal or condition, a line to cross).
    private bool Required(Field f) =>
        f.Type == "number" || (_form == "condition" && f.Key == "name") || f.Key is "when" or "cond" or "signal" or "op" or "second";

    private bool TryNum(string key, out double d) =>
        double.TryParse(V(key), NumberStyles.Float, CultureInfo.InvariantCulture, out d);

    private bool TryInt(string key, out int i) =>
        int.TryParse(V(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out i);

    private async Task ApplyFormAsync()
    {
        string? error = null;
        _errorField = null;
        var o = _work!;
        string spoken = "Applied.";
        switch (_form)
        {
            case "property":
                if (!TryNum("equity", out var eq) || eq <= 0) { error = Bad("equity", "Notional equity must be a number above zero."); break; }
                if (!TryInt("pyramid", out var py) || py < 1) { error = Bad("pyramid", "Entries open at once must be a whole number of at least one."); break; }
                Commit(o with { Properties = o.Properties with
                {
                    ExecutionMode = Enum.Parse<StrategyExecutionMode>(V("mode")), IsAutoActivate = V("auto") == "true",
                    SignalsOnHeikinAshi = V("ha") == "true", NotionalEquity = eq, PyramidingLimit = py, FillRules = Enum.Parse<FillRules>(V("fill"))
                } });
                spoken = "Properties updated.";
                break;
            case "condition":
                string name = V("name").Trim();
                if (name.Length == 0) { error = Bad("name", "A condition needs a name."); break; }
                if (o.Conditions.Where((_, i) => i != _fa).Any(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)))
                { error = Bad("name", $"Another condition is already called {name}."); break; }
                double? pts = null;
                if (V("kind") is "AtLeastPoints" or "MoreThanZeroPoints")
                {
                    if (!TryNum("points", out var pv)) { error = Bad("points", "Points needed must be a number."); break; }
                    pts = pv;
                }
                var old = o.Conditions[_fa];
                var next = old with { Kind = Enum.Parse<ConditionKind>(V("kind")), PointsNeeded = pts, Note = string.IsNullOrWhiteSpace(V("note")) ? null : V("note") };
                if (!string.Equals(name, old.Name, StringComparison.Ordinal))
                {
                    var r = OutlineEdits.RenameCondition(o, _fa, name);
                    Commit(OutlineEdits.ReplaceCondition(r.Outline, _fa, next with { Name = name }));
                    spoken = OutlineEdits.RenameSentence(old.Name, name, r);
                }
                else { Commit(OutlineEdits.ReplaceCondition(o, _fa, next)); spoken = $"{OutlinePlaces.Condition(next)} updated."; }
                break;
            case "member":
                var cond = o.Conditions[_fa]; var members = cond.Members.ToList();
                if (!TryNum("points", out var points)) { error = Bad("points", "Points must be a number."); break; }
                if (!TryInt("bars", out var bars) || bars < 0) { error = Bad("bars", "Bars must be a whole number, zero or more."); break; }
                OutlineMember mem;
                if (V("type") == "condition")
                {
                    if (string.IsNullOrEmpty(V("cond"))) { error = Bad("cond", "Choose a condition."); break; }
                    mem = new OutlineMember(null, V("cond"), points, bars);
                }
                else
                {
                    if (string.IsNullOrEmpty(V("signal"))) { error = Bad("signal", "Choose a signal."); break; }
                    if (!Enum.TryParse<LeafOperator>(V("op"), out var op)) { error = Bad("op", "Choose an operator."); break; }
                    double val = 0; double? val2 = null;
                    if (_vals.ContainsKey("value") && Fields().Any(f => f.Key == "value") && !TryNum("value", out val)) { error = Bad("value", "Value must be a number."); break; }
                    if (Fields().Any(f => f.Key == "value2")) { if (!TryNum("value2", out var v2)) { error = Bad("value2", "Upper bound must be a number."); break; } val2 = v2; }
                    string? second = null;
                    if (Fields().Any(f => f.Key == "second")) { second = V("second"); if (string.IsNullOrEmpty(second)) { error = Bad("second", "Choose the line it crosses against."); break; } }
                    int within = 1;
                    if (Fields().Any(f => f.Key == "within") && (!TryInt("within", out within) || within < 1)) { error = Bad("within", "Within the last bars must be a whole number of at least one."); break; }
                    var prev = cond.Members[_fm].Signal;
                    var leaf = new ConditionLeaf(prev?.Id ?? Guid.NewGuid().ToString("N")[..8], V("signal"), op, val, val2, within,
                        prev?.Score ?? 1.0, string.IsNullOrWhiteSpace(V("tf")) ? null : V("tf").Trim(), second, prev?.MinLevelStrength ?? 0.0,
                        prev?.Parameters, prev?.SecondParameters, prev?.SecondTimeframe);
                    mem = new OutlineMember(leaf, null, points, bars);
                }
                members[_fm] = mem;
                Commit(OutlineEdits.ReplaceCondition(o, _fa, cond with { Members = members }));
                spoken = "Member updated.";
                break;
            case "entry":
                if (string.IsNullOrEmpty(V("when"))) { error = Bad("when", "Choose the condition this entry waits for. Add a condition first if there is none."); break; }
                var en = o.Entries[_fa];
                Commit(OutlineEdits.ReplaceEntry(o, _fa, en with
                {
                    Name = string.IsNullOrWhiteSpace(V("name")) ? null : V("name").Trim(), Side = Enum.Parse<OrderSide>(V("side")),
                    WhenCondition = V("when"), Order = Enum.Parse<OutlineOrderType>(V("order")), Note = string.IsNullOrWhiteSpace(V("note")) ? null : V("note")
                }));
                spoken = $"{OutlinePlaces.Entry(en)} updated.";
                break;
            case "exit":
                var ex = BuildExit(out error);
                if (error != null) break;
                Commit(OutlineEdits.ReplaceExit(o, _fa, _fb, ex!));
                spoken = $"{OutlinePlaces.Exit(o.Entries[_fa], _fb + 1)} updated.";
                break;
            case "limit":
                if (!TryNum("value", out var lv)) { error = Bad("value", "Value must be a number."); break; }
                double? end = null;
                if (V("kind") == "TradingHours") { if (!TryNum("end", out var ev)) { error = Bad("end", "The end must be a number of minutes."); break; } end = ev; }
                Commit(OutlineEdits.ReplaceLimit(o, _fa, o.Limits[_fa] with { Kind = Enum.Parse<OutlineLimitKind>(V("kind")), Value = lv, EndValue = end }));
                spoken = $"{OutlinePlaces.Limit(_fa + 1)} updated.";
                break;
        }
        if (error != null)
        {
            _formError = error;
            // The app says the error itself (it may be the only voice); focus goes to the field it is about.
            Speak(FeedbackType.Error, error);
            if (_errorField != null && Fields().All(f => f.Key != _errorField)) _errorField = null;
            _pendingFocus = _errorField != null ? "outline-f-" + _errorField : "outline-form-error";
            return;
        }
        // The change was one undo step on top of "add" when the form was for a new line; fold them.
        if (_formIsNew && _newBase != null && _undo.Count > _newDepth + 1) _undo.RemoveRange(_newDepth + 1, _undo.Count - _newDepth - 1);
        CloseForm(spoken);
        await Task.CompletedTask;
    }

    private OutlineExit? BuildExit(out string? error)
    {
        error = null;
        var kind = Enum.Parse<OutlineExitKind>(V("kind"));
        switch (kind)
        {
            case OutlineExitKind.Stop:
                var sk = Enum.Parse<StopSourceKind>(V("stopkind"));
                var stop = new StopSource(sk);
                if (sk == StopSourceKind.PercentOfPrice) { if (!TryNum("percent", out var p) || p <= 0) { error = Bad("percent", "Percent must be a number above zero."); return null; } stop = stop with { PercentValue = p }; }
                if (sk == StopSourceKind.AtrMultiple)
                {
                    if (!TryNum("atrmult", out var m) || m <= 0) { error = Bad("atrmult", "ATR multiple must be a number above zero."); return null; }
                    if (!TryInt("atrperiod", out var ap) || ap < 1) { error = Bad("atrperiod", "ATR period must be a whole number of at least one."); return null; }
                    stop = stop with { AtrMultiple = m, AtrPeriod = ap };
                }
                if (sk == StopSourceKind.BelowSwingLow) { if (!TryInt("lookback", out var lb) || lb < 1) { error = Bad("lookback", "Look back must be a whole number of at least one."); return null; } stop = stop with { LookbackBars = lb }; }
                if (sk == StopSourceKind.Fixed) { if (!TryNum("fixed", out var fp)) { error = Bad("fixed", "Price must be a number."); return null; } stop = stop with { FixedPrice = fp }; }
                return new OutlineExit(kind, stop);
            case OutlineExitKind.Targets:
                if (!TryNum("multiple", out var mult) || mult <= 0) { error = Bad("multiple", "The target must be a number above zero."); return null; }
                return new OutlineExit(kind, Rungs: new[] { new TpLadderRung(TargetSourceKind.RiskRewardMultiple, mult, ClosePortion: 1.0) });
            case OutlineExitKind.TrailByAtr:
                if (!TryNum("atrmult", out var tm) || tm <= 0) { error = Bad("atrmult", "ATR multiple must be a number above zero."); return null; }
                if (!TryInt("atrperiod", out var tp) || tp < 1) { error = Bad("atrperiod", "ATR period must be a whole number of at least one."); return null; }
                return new OutlineExit(kind, AtrMultiple: tm, AtrPeriod: tp);
            case OutlineExitKind.ExitOnCondition:
                if (string.IsNullOrEmpty(V("cond"))) { error = Bad("cond", "Choose the condition that ends the trade."); return null; }
                return new OutlineExit(kind, ConditionName: V("cond"));
            case OutlineExitKind.ExitAfterBars:
                if (!TryInt("bars", out var b) || b < 1) { error = Bad("bars", "Bars must be a whole number of at least one."); return null; }
                return new OutlineExit(kind, Bars: b);
        }
        return new OutlineExit(kind);
    }

    private void CloseForm(string spoken)
    {
        string kind = _form!;
        _form = null; _formError = null; _errorField = null;
        Speak(FeedbackType.StateChange, spoken);
        if (kind == "member" && _memberFromCondition) { _memberFromCondition = false; ReopenCondition(); return; }
        var s = kind switch { "property" => OutlineSection.Properties, "condition" => OutlineSection.Conditions, "entry" => OutlineSection.Entries, "exit" => OutlineSection.Exits, _ => OutlineSection.Limits };
        FocusRow(s, _cur[s]);
    }

    private async Task CancelFormAsync()
    {
        string kind = _form!;
        if (kind == "member" && _memberFromCondition)
        {
            _memberFromCondition = false;
            bool memberWasNew = _memberIsNew;
            if (_memberIsNew && _undo.Count > 0) { _work = _undo[^1]; _undo.RemoveAt(_undo.Count - 1); _check = null; }
            _memberIsNew = false;
            Speak(FeedbackType.StateChange, memberWasNew ? "Cancelled. Member not added." : "Cancelled. No change.");
            ReopenCondition();
            return;
        }
        bool wasNew = _formIsNew;
        _form = null; _formError = null; _errorField = null;
        if (wasNew && _newBase != null) { _work = _newBase; if (_undo.Count > _newDepth) _undo.RemoveRange(_newDepth, _undo.Count - _newDepth); _check = null; Speak(FeedbackType.StateChange, "Cancelled. Nothing was added."); }
        else Speak(FeedbackType.StateChange, "Cancelled. No change.");
        var s = kind switch { "property" => OutlineSection.Properties, "condition" => OutlineSection.Conditions, "entry" => OutlineSection.Entries, "exit" => OutlineSection.Exits, _ => OutlineSection.Limits };
        _cur[s] = Math.Clamp(_cur[s], 0, Math.Max(Count(s) - 1, 0));
        FocusRow(s, _cur[s]);
        await Task.CompletedTask;
    }

    // ----- members of a condition ------------------------------------------------------------

    private bool _memberIsNew;
    // The condition form's unapplied fields, kept while a member form is open so coming back does not refill them from the saved line.
    private Dictionary<string, string>? _conditionStash;

    private bool _stashIsNew;
    private void StashCondition() { if (_form == "condition") { _conditionStash = new Dictionary<string, string>(_vals); _stashIsNew = _formIsNew; } }

    private void ReopenCondition()
    {
        var stash = _conditionStash; _conditionStash = null;
        OpenForm("condition", _fa, 0, _stashIsNew);
        if (stash != null) foreach (var kv in stash) _vals[kv.Key] = kv.Value;
        int n = _work!.Conditions[_fa].Members.Count;
        _memberCur = Math.Clamp(_memberCur, 0, Math.Max(n - 1, 0));
        _pendingFocus = n == 0 ? "outline-member-add-signal" : "outline-member-" + _memberCur;
    }

    private string MemberText(OutlineMember m)
    {
        string text = m.Signal != null ? OutlineSentences.LeafWords(m.Signal, Catalog) : $"condition {m.ConditionName}";
        if (m.Points != 0) text += $", {Num(m.Points)} points";
        if (m.Bars > 0) text += $", within {m.Bars} bars";
        return text;
    }

    private int _memberCur;

    private void AddMember(bool signal)
    {
        StashCondition();
        var c = _work!.Conditions[_fa];
        var first = Catalog.All.FirstOrDefault();
        var m = signal
            ? new OutlineMember(new ConditionLeaf(Guid.NewGuid().ToString("N")[..8], first?.Id ?? "", LeafOperator.GreaterThan, 0), null)
            : new OutlineMember(null, _work.Conditions.FirstOrDefault(x => x.Name != c.Name)?.Name ?? "");
        Commit(OutlineEdits.ReplaceCondition(_work, _fa, c with { Members = c.Members.Append(m).ToList() }));
        _fm = _work!.Conditions[_fa].Members.Count - 1; _memberCur = _fm;
        _memberFromCondition = true; _memberIsNew = true;
        OpenForm("member", _fa, 0, false);
    }

    private void EditMember(int i)
    {
        StashCondition();
        _fm = i; _memberFromCondition = true; _memberIsNew = false;
        OpenForm("member", _fa, 0, false);
    }

    private void RemoveMember(int i)
    {
        var c = _work!.Conditions[_fa];
        Commit(OutlineEdits.ReplaceCondition(_work, _fa, c with { Members = c.Members.Where((_, k) => k != i).ToList() }));
        _memberCur = Math.Max(Math.Min(i, c.Members.Count - 2), 0);
        Speak(FeedbackType.StateChange, "Member removed.");
    }

    private void MoveMember(int i, int dir)
    {
        var c = _work!.Conditions[_fa];
        var moved = OutlineEdits.Move(c.Members, i, dir);
        if (ReferenceEquals(moved, c.Members)) { Speak(FeedbackType.Error, dir < 0 ? "It is already first." : "It is already last."); return; }
        Commit(OutlineEdits.ReplaceCondition(_work, _fa, c with { Members = moved }));
        _memberCur = i + dir;
        Speak(FeedbackType.StateChange, $"Moved {(dir < 0 ? "up" : "down")}. Now {_memberCur + 1} of {moved.Count}.");
    }

    public void Dispose() { _reading = false; }
}
