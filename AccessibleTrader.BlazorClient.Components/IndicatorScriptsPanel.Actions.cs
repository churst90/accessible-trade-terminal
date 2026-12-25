using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.Accessibility;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace AccessibleTrader.BlazorClient.Components;

public partial class IndicatorScriptsPanel
{
    private async Task OnListKeyDown(KeyboardEventArgs e)
    {
        var items = Items;
        if (items.Count == 0) return;
        int idx = items.ToList().FindIndex(s => s.Id == _selectedId);
        if (idx < 0) idx = 0;
        int next = idx;
        if (e.Key is "ArrowDown" or "ArrowUp" or "Home" or "End") _typed = "";
        if (e.Key == "ArrowDown") next = Math.Min(idx + 1, items.Count - 1);
        else if (e.Key == "ArrowUp") next = Math.Max(idx - 1, 0);
        else if (e.Key == "Home") next = 0;
        else if (e.Key == "End") next = items.Count - 1;
        else if (e.Key == "Enter")
        {
            await OpenSelectedAsync();
            return;
        }
        else if (TypeAheadTarget(e, items, idx) is { } found) next = found;
        else return;
        _selectedId = items[next].Id;
        _deleteArmId = null;
        _trustRead = null;
        StateHasChanged();
        await Task.Yield();
        await FocusAsync(OptId(_selectedId));
    }

    /// <summary>What has been typed into the list so far, for type-ahead; cleared after a pause
    /// and by the arrow keys, Home and End.</summary>
    private string _typed = "";
    private long _typedAt;
    /// <summary>The type-ahead clock, in milliseconds; tests replace it to control the pause.</summary>
    internal Func<long> TypeAheadNow { get; set; } = () => Environment.TickCount64;
    private const long TypeAheadPauseMs = 500;

    /// <summary>
    /// Type-ahead, as in a native list. Letters typed close together build a prefix and move to the
    /// first name that starts with it, from the current one on ("tr" reaches "Trend" past "Tiny").
    /// One letter, or the same letter again and again, moves to the next name starting with it,
    /// after the current one and wrapping, so pressing T walks through every T. A prefix that
    /// matches nothing starts over from the key just pressed. Null when the key is not a single
    /// letter or digit, is held with Ctrl, Alt, Meta or Shift (keyboard.js sends a Shift+letter to
    /// the chart's commands too, so it must not also move the list), or nothing matches.
    /// </summary>
    private int? TypeAheadTarget(KeyboardEventArgs e, IReadOnlyList<IndicatorScriptItem> items, int current)
    {
        if (e.CtrlKey || e.AltKey || e.MetaKey || e.ShiftKey
            || e.Key is not { Length: 1 } key || !char.IsLetterOrDigit(key[0])) return null;
        long now = TypeAheadNow();
        if (now - _typedAt > TypeAheadPauseMs) _typed = "";
        _typedAt = now;
        _typed += key;

        bool oneLetterRepeated = _typed.All(c => char.ToLowerInvariant(c) == char.ToLowerInvariant(_typed[0]));
        if (!oneLetterRepeated && Find(_typed, from: 0) is { } byPrefix) return byPrefix;
        _typed = oneLetterRepeated ? _typed : key;
        return Find(key, from: 1);

        int? Find(string prefix, int from)
        {
            for (int step = from; step < from + items.Count; step++)
            {
                int i = (current + step) % items.Count;
                if (items[i].Name.TrimStart().StartsWith(prefix, StringComparison.CurrentCultureIgnoreCase)) return i;
            }
            return null;
        }
    }

    private async Task OpenSelectedAsync()
    {
        var item = _selectedId != null ? _backend.Find(_selectedId) : null;
        if (item == null)
        {
            Speak(FeedbackType.Boundary, Items.Count == 0 ? "Nothing is saved yet." : "Choose an indicator from the list first.");
            return;
        }
        if (IsDirty)
        {
            ArmQuestion(new UnsavedQuestion(
                $"{CurrentName()} has unsaved changes. Save them before opening {item.Name}?",
                $"{Language}-open", "open", item.Id, null, null, null, null));
            StateHasChanged();
            await Task.Yield();
            await FocusAsync($"{Language}-unsaved-save");
            return;
        }
        await PerformOpenAsync(item);
    }

    private async Task PerformOpenAsync(IndicatorScriptItem item)
    {
        _openId = item.Id;
        _openName = item.Name;
        _source = item.Source;
        _baselineSource = _source;
        _selectedId = item.Id;
        _hasChecked = false;
        _stale = true;
        _checkedPass = false;
        ClearReport();
        _status = "";
        _deleteArmId = null;
        _trustRead = null;
        _logId = null;
        _logItem = null;
        _question = null;
        StateHasChanged();
        await Task.Yield();
        string id = $"{Language}-source";
        try
        {
            await JSRuntime.InvokeVoidAsync("accessibleTrader.focusElement", id);
            await Task.Delay(50);
            await JSRuntime.InvokeVoidAsync("accessibleTrader.setSelectionRange", id, 0, 0);
        }
        catch { }
        int n = LineCount(_source);
        Speak(FeedbackType.StateChange, $"Opened {item.Name}. {n} {(n == 1 ? "line" : "lines")}.");
    }

    private async Task NewAsync()
    {
        if (IsDirty)
        {
            ArmQuestion(new UnsavedQuestion(
                $"{CurrentName()} has unsaved changes. Save them before starting a new indicator?",
                $"{Language}-new", "new", null, null, null, null, null));
            StateHasChanged();
            await Task.Yield();
            await FocusAsync($"{Language}-unsaved-save");
            return;
        }
        await PerformNewAsync();
    }

    private async Task PerformNewAsync()
    {
        _openId = null;
        _openName = null;
        _source = "";
        _baselineSource = "";
        _hasChecked = false;
        _stale = true;
        _checkedPass = false;
        ClearReport();
        _status = "";
        _deleteArmId = null;
        _trustRead = null;
        _logId = null;
        _logItem = null;
        _question = null;
        StateHasChanged();
        await Task.Yield();
        await FocusAsync($"{Language}-source");
    }

    private async Task SaveClickAsync()
    {
        await SaveCurrentAsync(focusFieldOnFailure: false, speakSuccess: true);
    }

    private async Task<bool> SaveCurrentAsync(bool focusFieldOnFailure, bool speakSuccess)
    {
        if (string.IsNullOrWhiteSpace(_source))
        {
            Speak(FeedbackType.Boundary, "Nothing to save.");
            if (focusFieldOnFailure) await FocusAsync($"{Language}-source");
            return false;
        }

        var outcome = await _backend.SaveAsync(_openId, _source);
        if (!outcome.Ok)
        {
            _hasChecked = true;
            _stale = false;
            _checkedPass = false;
            if (outcome.Problems.Count > 0)
            {
                ApplyProblems(outcome.Problems);
                string sentence = SaveProblemSentence(outcome.Problems);
                Speak(FeedbackType.Error, sentence);
            }
            else
            {
                ClearReport();
                Speak(FeedbackType.Error, outcome.Error ?? "The script could not be saved.");
            }
            if (focusFieldOnFailure) await FocusAsync($"{Language}-source");
            return false;
        }

        _openId = outcome.EntryId;
        _openName = outcome.Name;
        _baselineSource = _source;
        _selectedId = outcome.EntryId;
        _hasChecked = true;
        _stale = false;
        _checkedPass = true;
        _deleteArmId = null;
        _trustRead = null;
        if (speakSuccess) Speak(FeedbackType.StateChange, SaveSuccessSentence(outcome));
        StateHasChanged();
        return true;
    }

    private static string SaveProblemSentence(IReadOnlyList<IndicatorProblem> problems)
    {
        var first = problems[0];
        string word = problems.Count == 1 ? "problem" : "problems";
        return $"Not saved. {problems.Count} {word}. The first is on line {first.Line}, column {first.Column}. " +
               "Press F8 in the source field to go to it.";
    }

    private static string SaveSuccessSentence(IndicatorSaveOutcome outcome)
    {
        string sentence = $"Saved {outcome.Name}. Now {outcome.TotalSaved} saved.";
        if (outcome.Charts > 0)
            sentence += outcome.Charts == 1 ? " Updated on 1 chart." : $" Updated on {outcome.Charts} charts.";
        return sentence;
    }

    private void ArmQuestion(UnsavedQuestion q)
    {
        _question = q;
        _crossTabClose = false;
        _deleteArmId = null;
        _trustRead = null;
    }

    private async Task PerformQuestionActionAsync(UnsavedQuestion q)
    {
        switch (q.Action)
        {
            case "open":
                if (q.TargetId != null && _backend.Find(q.TargetId) is { } target)
                    await PerformOpenAsync(target);
                break;
            case "new":
                await PerformNewAsync();
                break;
            case "import":
                if (q.ImportSource != null && q.ImportCheck != null)
                    await ApplyImportProblemsAsync(q.ImportSource, q.ImportFile ?? "the file", q.ImportCheck);
                break;
            case "close":
                await OnClose.InvokeAsync();
                break;
        }
    }

    private async Task QuestionSaveAndContinueAsync()
    {
        var q = _question;
        if (q == null) return;
        _question = null;
        _crossTabClose = false;
        StateHasChanged();
        await Task.Yield();
        bool ok = await SaveCurrentAsync(focusFieldOnFailure: true, speakSuccess: true);
        if (!ok)
        {
            await FocusAsync($"{Language}-source");
            return;
        }
        await PerformQuestionActionAsync(q);
    }

    private async Task QuestionDiscardAsync()
    {
        var q = _question;
        if (q == null) return;
        _question = null;
        _crossTabClose = false;
        // Discard on a close question means gone: if another tab's question follows and is
        // cancelled, this tab must not come back with the edits just discarded.
        if (q.Action == "close") _source = _baselineSource;
        StateHasChanged();
        await Task.Yield();
        await PerformQuestionActionAsync(q);
    }

    private async Task QuestionCancelAsync()
    {
        var q = _question;
        if (q == null) return;
        _question = null;
        bool crossTab = _crossTabClose;
        _crossTabClose = false;
        StateHasChanged();
        await Task.Yield();
        await FocusAsync(q.OriginId);
        if (crossTab) Speak(FeedbackType.StateChange, $"Staying on the {_backend.TabName} tab.");
    }

    /// <param name="fromOtherTab">True when the window switched to this tab to ask, because
    /// the tab the user closed from had nothing unsaved. The question then names the tab.</param>
    public async Task RequestCloseAsync(bool fromOtherTab = false)
    {
        if (_question != null) return;
        if (IsDirty)
        {
            string text = !fromOtherTab
                ? $"{CurrentName()} has unsaved changes. Save them before closing?"
                : _openId != null && _openName != null
                    ? $"{_openName} on the {_backend.TabName} tab has unsaved changes. Save them before closing?"
                    : $"The {_backend.TabName} tab has a new indicator with unsaved changes. Save them before closing?";
            ArmQuestion(new UnsavedQuestion(text, $"{Language}-close", "close", null, null, null, null, null));
            _crossTabClose = fromOtherTab;
            StateHasChanged();
            await Task.Yield();
            if (fromOtherTab) Speak(FeedbackType.StateChange, $"Closing: the {_backend.TabName} tab has unsaved changes.");
            await FocusAsync($"{Language}-unsaved-save");
            return;
        }
        await OnClose.InvokeAsync();
    }

    public async Task<bool> BackOutAsync()
    {
        if (_trustRead != null)
        {
            await CancelImportTrustAsync();
            return true;
        }
        if (_question != null)
        {
            await QuestionCancelAsync();
            return true;
        }
        if (_deleteArmId != null)
        {
            await CancelDeleteAsync();
            return true;
        }
        if (_logId != null)
        {
            await CloseLogAsync();
            return true;
        }
        if (_libraryList != null && await _libraryList.BackOutAsync()) return true;
        if (IsDirty)
        {
            ArmQuestion(new UnsavedQuestion(
                $"{CurrentName()} has unsaved changes. Save them before closing?",
                $"{Language}-source", "close", null, null, null, null, null));
            StateHasChanged();
            await Task.Yield();
            await FocusAsync($"{Language}-unsaved-save");
            return true;
        }
        return false;
    }

    public async Task FocusInitialAsync(bool forceSource)
    {
        if (forceSource || Items.Count == 0)
        {
            await FocusAsync($"{Language}-source");
            return;
        }
        NormalizeSelection();
        StateHasChanged();
        await Task.Yield();
        if (_selectedId != null) await FocusAsync(OptId(_selectedId));
        else await FocusAsync($"{Language}-source");
    }

    public void ResetToNewForGoBar()
    {
        // The window was already open with edits in the field: keep them rather than discard.
        if (IsDirty) return;
        _openId = null;
        _openName = null;
        _source = "";
        _baselineSource = "";
        _question = null;
        _deleteArmId = null;
        _trustRead = null;
        _logId = null;
        _logItem = null;
        ClearReport();
        _status = "";
        _hasChecked = false;
        StateHasChanged();
    }

    private async Task ExportSelectedAsync()
    {
        if (_selectedId == null) return;
        var outcome = await _backend.ExportAsync(_selectedId);
        if (!outcome.Ok)
        {
            Speak(FeedbackType.Error, outcome.Error ?? "Could not export.");
            return;
        }
        Speak(FeedbackType.StateChange, $"Exported {outcome.Name}.");
    }

    private async Task ArmDeleteAsync()
    {
        if (_openId == null) return;
        var item = _backend.Find(_openId);
        if (item == null) return;
        _deleteArmId = item.Id;
        _trustRead = null;
        _deleteArmName = item.Name;
        _deleteArmSentence = DeleteArmSentence(item);
        StateHasChanged();
        await Task.Yield();
        Speak(FeedbackType.StateChange, _deleteArmSentence);
        await FocusAsync($"{Language}-delete-confirm");
    }

    private string DeleteArmSentence(IndicatorScriptItem item)
    {
        var names = _backend.ChartNames(item.Code);
        string sentence = $"Delete {item.Name}? This cannot be undone.";
        if (names.Count > 0)
        {
            string list = names.Count <= 3
                ? string.Join(", ", names)
                : string.Join(", ", names.Take(3)) + $" and {names.Count - 3} more";
            string word = names.Count == 1 ? "chart" : "charts";
            sentence += $" It is on {names.Count} {word}: {list}. They keep it, marked not running.";
        }
        if (IsDirty) sentence += " Your unsaved changes will also be lost.";
        return sentence;
    }

    private async Task CancelDeleteAsync()
    {
        string name = _deleteArmName;
        _deleteArmId = null;
        _trustRead = null;
        StateHasChanged();
        await Task.Yield();
        Speak(FeedbackType.StateChange, $"Cancelled. {name} was not deleted.");
        await FocusAsync($"{Language}-delete");
    }

    private async Task ConfirmDeleteAsync()
    {
        if (_deleteArmId == null) return;
        string id = _deleteArmId;
        _deleteArmId = null;
        _trustRead = null;
        var item = _backend.Find(id);
        var items = Items.ToList();
        int index = items.FindIndex(s => s.Id == id);
        var outcome = await _backend.DeleteAsync(id);
        if (!outcome.Ok)
        {
            Speak(FeedbackType.Error, outcome.Error ?? "Could not delete.");
            return;
        }
        if (_openId != null && string.Equals(_openId, id, StringComparison.OrdinalIgnoreCase))
        {
            _openId = null;
            _openName = null;
            _source = "";
            _baselineSource = "";
            ClearReport();
        }
        if (_logId != null && string.Equals(_logId, id, StringComparison.OrdinalIgnoreCase))
        {
            _logId = null;
            _logItem = null;
        }
        var remaining = Items;
        if (remaining.Count > 0)
            _selectedId = index < remaining.Count ? remaining[index].Id : remaining[index - 1].Id;
        else
            _selectedId = null;
        StateHasChanged();
        await Task.Yield();
        Speak(FeedbackType.StateChange, $"Deleted {outcome.Name}. {outcome.TotalSaved} saved.");
        if (_selectedId != null) await FocusAsync(OptId(_selectedId));
        else await FocusAsync($"{Language}-source");
    }

    private async Task OpenLogAsync()
    {
        var target = CurrentLogTarget();
        if (target == null) return;
        if (_logId == target.Id && _logView != null)
        {
            await _logView.AnnounceAsync();
            return;
        }
        _logId = target.Id;
        _logItem = target;
        StateHasChanged();
        await Task.Yield();
    }

    private async Task CloseLogAsync()
    {
        _logId = null;
        _logItem = null;
        StateHasChanged();
        await Task.Yield();
        await FocusAsync($"{Language}-view-log");
    }
}
