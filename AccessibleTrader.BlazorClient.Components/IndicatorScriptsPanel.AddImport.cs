using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.BlazorClient.Components;

public partial class IndicatorScriptsPanel
{
    private async Task AddClickAsync()
    {
        if (string.IsNullOrWhiteSpace(_source))
        {
            Speak(FeedbackType.Boundary, "Nothing to save.");
            await FocusAsync($"{Language}-add");
            return;
        }

        var outcome = await _backend.AddToChartAsync(_openId, _source);
        if (!outcome.Ok)
        {
            _hasChecked = true;
            _stale = false;
            _checkedPass = false;
            if (outcome.Check?.Problems.Count > 0)
            {
                ApplyProblems(outcome.Check.Problems);
                Speak(FeedbackType.Error, SaveProblemSentence(outcome.Check.Problems));
            }
            else
            {
                ClearReport();
                Speak(FeedbackType.Error, outcome.Error ?? "Could not add to chart.");
            }
            await FocusAsync($"{Language}-add");
            return;
        }

        if (outcome.EntryId != null)
        {
            _openId = outcome.EntryId;
            _openName = outcome.Name;
            _baselineSource = _source;
            _selectedId = outcome.EntryId;
            _hasChecked = true;
            _stale = false;
            _checkedPass = true;
        }

        if (outcome.NeedsConfirm)
        {
            _pendingConfirmName = outcome.Name;
            _confirmInputs = outcome.ConfirmInputs;
            _confirmOtherCount = outcome.OtherInputCount;
            _pendingConfirmAddedNew = outcome.AddedNew;
            StateHasChanged();
            await Task.Yield();
            return;
        }

        Speak(FeedbackType.StateChange, outcome.Sentence ?? $"Added {outcome.Name}.");
        await OnClose.InvokeAsync();
    }

    private async Task ConfirmAddAsync(Dictionary<string, object> parameters)
    {
        if (_pendingConfirmName == null) return;
        _pendingConfirmName = null;
        _confirmInputs = Array.Empty<IndicatorParameterMetadata>();
        _confirmOtherCount = 0;
        var outcome = await _backend.ConfirmPendingAddAsync(parameters);
        if (!outcome.Ok)
        {
            Speak(FeedbackType.Error, outcome.Error ?? "Could not add to chart.");
            return;
        }
        Speak(FeedbackType.StateChange, outcome.Sentence ?? $"Added {outcome.Name}.");
        await OnClose.InvokeAsync();
    }

    private async Task ConfirmCancelAsync()
    {
        bool addedNew = _pendingConfirmAddedNew;
        string name = _pendingConfirmName ?? "";
        _pendingConfirmName = null;
        _confirmInputs = Array.Empty<IndicatorParameterMetadata>();
        _confirmOtherCount = 0;
        _pendingConfirmAddedNew = false;
        string? sentence = await _backend.CancelPendingAddAsync();
        if (addedNew)
        {
            _openId = null;
            _openName = null;
            _baselineSource = "";
        }
        StateHasChanged();
        await Task.Yield();
        Speak(FeedbackType.StateChange, sentence ?? $"Cancelled. {name} was not added.");
        await FocusAsync($"{Language}-add");
    }

    private async Task ImportAsync()
    {
        var read = await _backend.ReadImportAsync();
        if (read.Cancelled) return;
        if (read.Error != null || read.Source == null)
        {
            Speak(FeedbackType.Error, read.Error ?? "Import failed.");
            return;
        }

        // Checking C# runs it, so the user says yes before anything from the file runs.
        string? trust = _backend.ImportTrustQuestion(read);
        if (trust != null)
        {
            _question = null;
            _deleteArmId = null;
            _trustRead = read;
            _trustSentence = trust;
            StateHasChanged();
            await Task.Yield();
            Speak(FeedbackType.StateChange, trust);
            await FocusAsync($"{Language}-import-trust-cancel");
            return;
        }

        await CheckAndImportAsync(read);
    }

    private string TrustName => string.IsNullOrWhiteSpace(_trustRead?.Name)
        ? _trustRead?.FileName ?? "the file"
        : _trustRead!.Name!.Trim();

    private async Task ConfirmImportTrustAsync()
    {
        var read = _trustRead;
        string name = TrustName;
        _trustRead = null;
        if (read?.Source == null) return;
        StateHasChanged();
        await Task.Yield();
        await FocusAsync($"{Language}-import");
        Speak(FeedbackType.StateChange, $"Importing {name}.");
        await CheckAndImportAsync(read);
    }

    private async Task CancelImportTrustAsync()
    {
        string name = TrustName;
        _trustRead = null;
        StateHasChanged();
        await Task.Yield();
        Speak(FeedbackType.StateChange, $"Cancelled. {name} was not imported.");
        await FocusAsync($"{Language}-import");
    }

    private async Task CheckAndImportAsync(IndicatorImportRead read)
    {
        var check = await _backend.CheckAsync(read.Source!);
        if (check.Ok && check.Problems.Count == 0)
        {
            await SaveValidImportAsync(read);
            return;
        }
        if (check.Problems.Count == 0)
        {
            Speak(FeedbackType.Error, check.FailureSentence ?? "Not imported.");
            return;
        }

        if (IsDirty)
        {
            ArmQuestion(new UnsavedQuestion(
                $"{CurrentName()} has unsaved changes. Save them before importing {read.FileName ?? "the file"}?",
                $"{Language}-import", "import", null, read.Source, read.Name,
                read.FileName ?? "the file", check));
            StateHasChanged();
            await Task.Yield();
            await FocusAsync($"{Language}-unsaved-save");
            return;
        }

        await ApplyImportProblemsAsync(read.Source, read.FileName ?? "the file", check);
    }

    private async Task SaveValidImportAsync(IndicatorImportRead read)
    {
        var saved = await _backend.SaveImportedAsync(read.Source!, read.Name);
        if (!saved.Ok)
        {
            Speak(FeedbackType.Error, saved.Error ?? "The file could not be imported.");
            return;
        }
        _selectedId = saved.Id;
        StateHasChanged();
        await Task.Yield();
        if (saved.Id != null) await FocusAsync(OptId(saved.Id));
        if (saved.Duplicate)
        {
            Speak(FeedbackType.StateChange,
                $"{saved.Name} is already saved, so it was not imported again. It is selected in the list.");
            return;
        }
        Speak(FeedbackType.StateChange,
            $"Imported {saved.Name}. Now {saved.TotalSaved} saved. It is selected in the list.");
    }

    private async Task ApplyImportProblemsAsync(string source, string file, IndicatorCheckOutcome check)
    {
        _question = null;
        _openId = null;
        _openName = null;
        _source = source;
        _baselineSource = "";
        _deleteArmId = null;
        _trustRead = null;
        _logId = null;
        _logItem = null;
        _hasChecked = true;
        _stale = false;
        _checkedPass = false;
        _problems.Clear();
        _problems.AddRange(check.Problems);
        _drawItems.Clear();
        _leftOut.Clear();
        _otherSymbols.Clear();
        _reportShown = true;
        StateHasChanged();
        await Task.Yield();

        var first = check.Problems[0];
        string word = check.Problems.Count == 1 ? "problem" : "problems";
        string sentence = $"Not imported. {check.Problems.Count} {word}. The first is on line {first.Line}, " +
                          $"column {first.Column}. Its source is in the field as a new indicator. " +
                          "Press F8 to go to the first problem.";
        Speak(FeedbackType.Error, sentence);
        await FocusAsync($"{Language}-source");
    }
}
