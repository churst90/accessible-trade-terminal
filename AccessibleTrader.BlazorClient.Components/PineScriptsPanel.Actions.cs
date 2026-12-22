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
    private async Task SaveClickAsync()
    {
        var (entry, charts) = SaveEditCore();
        if (entry == null) return;
        string sentence = charts == 0
            ? $"Saved {entry.Name}. It is not on a chart."
            : charts == 1
                ? $"Saved {entry.Name}. It runs with the new source on 1 chart."
                : $"Saved {entry.Name}. It runs with the new source on {charts} charts.";
        Speak(FeedbackType.StateChange, sentence);
    }

    private (PineScriptEntry? Entry, int Charts) SaveEditCore()
    {
        if (_editingId == null) return (null, 0);
        var result = Library.UpdateSource(_editingId, _source);
        if (!result.Ok)
        {
            Speak(FeedbackType.Error, $"Not saved: {result.Error}");
            return (null, 0);
        }
        var entry = result.Entry!;
        int charts = SeriesManager.RebuildSeriesOf(entry.Code);
        _editingName = entry.Name;
        _checkedProvider = entry.Provider;
        return (entry, charts);
    }

    private async Task EditSelectedAsync()
    {
        if (SelectedEntry is not { } entry) return;
        _editingId = entry.Id;
        _editingName = entry.Name;
        _source = entry.Record.Source;
        _hasChecked = false;
        _stale = true;
        _checkedPass = false;
        _checkedProvider = null;
        _reportShown = false;
        _problems.Clear();
        _drawItems.Clear();
        _leftOut.Clear();
        _status = "";
        _deleteArmId = null;
        StateHasChanged();
        await Task.Yield();
        try
        {
            await JSRuntime.InvokeVoidAsync("accessibleTrader.focusElement", "pine-source");
            await Task.Delay(50);
            await JSRuntime.InvokeVoidAsync("accessibleTrader.setSelectionRange", "pine-source", 0, 0);
        }
        catch { }
        Speak(FeedbackType.StateChange, $"Editing {entry.Name}.");
    }

    private async Task StopEditingAsync()
    {
        _editingId = null;
        _editingName = null;
        _source = "";
        _hasChecked = false;
        _stale = true;
        _checkedPass = false;
        _checkedProvider = null;
        _reportShown = false;
        _problems.Clear();
        _drawItems.Clear();
        _leftOut.Clear();
        _deleteArmId = null;
        StateHasChanged();
        await Task.Yield();
        await FocusAsync("pine-source");
        Speak(FeedbackType.StateChange, "Stopped editing. Unsaved changes were not kept.");
    }

    private async Task ExportSelectedAsync()
    {
        if (SelectedEntry is not { } entry) return;
        string file = SanitiseFileName(entry.Name) + ".pine";
        try
        {
            string text = PineScriptLibrary.ExportText(entry);
            string base64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
            await JSRuntime.InvokeVoidAsync("accessibleTrader.downloadBlob", file, base64, "text/plain");
            Speak(FeedbackType.StateChange, $"Exported {entry.Name} to {file}.");
        }
        catch
        {
            Speak(FeedbackType.Error, $"Could not export {entry.Name}.");
        }
    }

    private static string SanitiseFileName(string name)
    {
        var sb = new StringBuilder(name.Length);
        foreach (char c in name)
            sb.Append(char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' ? c : '_');
        string result = sb.ToString().Trim();
        if (result.Length > 60) result = result[..60];
        result = result.Trim();
        return result.Length == 0 ? "script" : result;
    }

    private async Task ArmDeleteAsync()
    {
        if (SelectedEntry is not { } entry) return;
        _deleteArmId = entry.Id;
        _deleteArmSentence = DeleteArmSentence(entry);
        StateHasChanged();
        await Task.Yield();
        Speak(FeedbackType.StateChange, _deleteArmSentence);
        await FocusAsync("pine-delete-confirm");
    }

    private string DeleteArmSentence(PineScriptEntry entry)
    {
        var names = ChartNames(entry.Code);
        if (names.Count == 0)
            return $"Delete the script {entry.Name}? It is not on a chart. This cannot be undone. Confirm delete, or cancel.";
        string list = names.Count <= 3
            ? string.Join(", ", names)
            : string.Join(", ", names.Take(3)) + $" and {names.Count - 3} more";
        string word = names.Count == 1 ? "chart" : "charts";
        return $"Delete the script {entry.Name}? It is on {names.Count} {word}: {list}. They keep it, marked not running. Export it first if you want a copy. Confirm delete, or cancel.";
    }

    private async Task CancelDeleteAsync()
    {
        var entry = _deleteArmId != null ? Library.Find(_deleteArmId) : SelectedEntry;
        string name = entry?.Name ?? "The script";
        _deleteArmId = null;
        StateHasChanged();
        await Task.Yield();
        Speak(FeedbackType.StateChange, $"Cancelled. {name} was not deleted.");
        await FocusAsync("pine-delete");
    }

    /// <summary>Escape (CloseTopModalEvent for the panel): cancels an armed delete, else closes
    /// the log. False when neither is open, and the panel itself closes.</summary>
    public async Task<bool> BackOutAsync()
    {
        if (_deleteArmId != null) { await CancelDeleteAsync(); return true; }
        if (_logEntryId != null) { await CloseLogAsync(); return true; }
        return false;
    }

    private async Task ConfirmDeleteAsync()
    {
        if (_deleteArmId == null) return;
        var entry = Library.Find(_deleteArmId);
        _deleteArmId = null;
        if (entry == null) return;
        var scripts = Library.Scripts.ToList();
        int index = scripts.FindIndex(s => s.Id == entry.Id);
        int charts = ChartNames(entry.Code).Count;
        if (!Library.Delete(entry.Id))
        {
            Speak(FeedbackType.Error, $"Could not delete {entry.Name}.");
            return;
        }
        SeriesManager.RebuildSeriesOf(entry.Code);
        string sentence = $"Deleted {entry.Name}."
            + (charts > 0
                ? charts == 1
                    ? " It stays on 1 chart, marked not running."
                    : $" It stays on {charts} charts, marked not running."
                : "");
        if (_logEntryId == entry.Id) _logEntryId = null;
        var remaining = Library.Scripts;
        if (remaining.Count > 0)
            _selectedId = index < remaining.Count ? remaining[index].Id : remaining[index - 1].Id;
        else
            _selectedId = null;
        StateHasChanged();
        await Task.Yield();
        Speak(FeedbackType.StateChange, sentence);
        if (_selectedId != null) await FocusAsync($"pine-opt-{_selectedId}");
        else await FocusAsync("pine-source");
    }

    private async Task OpenLogAsync()
    {
        if (SelectedEntry is not { } entry) return;
        if (_logEntryId == entry.Id && _logView != null)
        {
            await _logView.AnnounceAsync();
            return;
        }
        _logEntryId = entry.Id;
        StateHasChanged();
        await Task.Yield();
    }

    private async Task CloseLogAsync()
    {
        _logEntryId = null;
        StateHasChanged();
        await Task.Yield();
        await FocusAsync("pine-view-log");
    }
}
