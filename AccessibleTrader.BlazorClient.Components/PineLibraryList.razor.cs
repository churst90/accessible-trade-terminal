using System.Text;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services.Accessibility;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace AccessibleTrader.BlazorClient.Components;

public partial class PineLibraryList : IDisposable
{
    /// <summary>The backend of the Pine Script tab; the list reads and changes its libraries.</summary>
    [Parameter, EditorRequired] public PineIndicatorBackend Backend { get; set; } = default!;

    /// <summary>The script in the editor above, for the imports it names that are not in the list.</summary>
    [Parameter] public string? ScriptSource { get; set; }

    private string _path = "";
    private string _librarySource = "";
    private string _status = "";
    private bool _pathInvalid;
    private bool _sourceInvalid;
    private string _error = "";
    private PineLibraryRecord? _deleteArm;
    // The first Open or Escape over a source that was never added only warns; these remember that.
    private string? _openWarned;
    private bool _closeWarned;
    private string _deleteSentence = "";
    private PineIndicatorBackend? _subscribed;

    private IReadOnlyList<PineLibraryRecord> Libraries => Backend.Libraries;
    private IReadOnlyList<string> Missing => Backend.MissingImports(ScriptSource);

    private string MissingSentence => Missing.Count == 1
        ? $"The script above imports {Missing[0]}, which is not in the list."
        : $"The script above imports {Missing.Count} libraries that are not in the list: {Join(Missing)}.";

    protected override void OnParametersSet()
    {
        if (ReferenceEquals(_subscribed, Backend)) return;
        if (_subscribed != null) _subscribed.Changed -= OnBackendChanged;
        _subscribed = Backend;
        Backend.Changed += OnBackendChanged;
    }

    private void OnBackendChanged() => _ = InvokeAsync(async () =>
    {
        bool armGone = _deleteArm != null && !Libraries.Any(l => l.Path == _deleteArm.Path);
        if (armGone)
        {
            Say(FeedbackType.StateChange, $"{_deleteArm!.Path} is no longer in the list.");
            _deleteArm = null;
        }
        StateHasChanged();
        if (!armGone) return;
        // Focus was in the confirm box, which is gone with the library.
        await Task.Yield();
        await FocusAsync("pine-lib-path");
    });

    // "cody/MathLib/1" -> "cody-mathlib-1": letters and digits only, so the id is a valid selector.
    internal static string Slug(string path)
    {
        var sb = new StringBuilder(path.Length);
        foreach (char c in path.ToLowerInvariant())
            sb.Append(char.IsAsciiLetterOrDigit(c) ? c : '-');
        return sb.ToString();
    }

    private string ItemText(PineLibraryRecord library)
    {
        var exports = PineScriptLibrary.ExportNames(library);
        var users = Backend.ScriptsImporting(library);
        string what = exports.Count == 0 ? "exports nothing" : "exports " + Join(exports);
        string used = users.Count == 0 ? "not imported by a saved script"
            : users.Count == 1 ? $"imported by {users[0]}"
            : $"imported by {users.Count} saved scripts";
        return $"{library.Path}: {what}; {used}.";
    }

    private static string Join(IReadOnlyList<string> items) =>
        items.Count == 1 ? items[0] : $"{string.Join(", ", items.Take(items.Count - 1))} and {items[^1]}";

    private void OnPathInput(ChangeEventArgs e)
    {
        _path = e.Value?.ToString() ?? "";
        _pathInvalid = false;
    }

    private void OnSourceInput(ChangeEventArgs e)
    {
        _librarySource = e.Value?.ToString() ?? "";
        _sourceInvalid = false;
        _openWarned = null;
        _closeWarned = false;
    }

    private async Task UsePathAsync(string path)
    {
        _path = path;
        _pathInvalid = false;
        Say(FeedbackType.StateChange, $"Import path set to {path}. Paste the library's source.");
        await FocusAsync("pine-lib-source");
    }

    // A source in the fields that is not any saved library's, so Open or closing would lose it.
    private bool HoldsUnaddedSource =>
        _librarySource.Trim().Length > 0 && !Libraries.Any(l => l.Source == _librarySource);

    private async Task OpenAsync(PineLibraryRecord library)
    {
        if (HoldsUnaddedSource && _librarySource != library.Source && _openWarned != library.Path)
        {
            _openWarned = library.Path;
            Say(FeedbackType.StateChange,
                $"The fields hold a library source you have not added. Choose Open {library.Path} again to replace it.");
            return;
        }
        _openWarned = null;
        _closeWarned = false;
        _deleteArm = null;
        _path = library.Path;
        _librarySource = library.Source;
        _pathInvalid = _sourceInvalid = false;
        Say(FeedbackType.StateChange,
            $"{library.Path} is in the fields below. Change the source and choose Add library to replace it.");
        await FocusAsync("pine-lib-source");
    }

    private async Task AddAsync()
    {
        var (result, charts) = Backend.AddLibrary(_path, _librarySource);
        if (!result.Ok)
        {
            bool pathFault = string.IsNullOrWhiteSpace(_path) || result.Error!.StartsWith("An import path", StringComparison.Ordinal)
                || result.Error.StartsWith("This library is called", StringComparison.Ordinal);
            _error = result.Error!;
            _pathInvalid = pathFault;
            _sourceInvalid = !pathFault;
            Say(FeedbackType.Error, result.Error!);
            await FocusAsync(pathFault ? "pine-lib-path" : "pine-lib-source");
            return;
        }
        var library = result.Library!;
        _path = "";
        _librarySource = "";
        _pathInvalid = _sourceInvalid = false;
        Say(FeedbackType.Info,
            $"{(result.Replaced ? "Replaced" : "Added")} {library.Path}.{Reloaded(result.Rebuilt.Count, charts)}");
    }

    private async Task ArmDeleteAsync(PineLibraryRecord library)
    {
        _deleteArm = library;
        var users = Backend.ScriptsImporting(library);
        _deleteSentence = users.Count == 0
            ? $"Delete {library.Path}? No saved script imports it."
            : $"Delete {library.Path}? {(users.Count == 1 ? "1 saved script imports it and stops" : $"{users.Count} saved scripts import it and stop")} running until it is added again: {Join(users)}.";
        Say(FeedbackType.StateChange, _deleteSentence);
        StateHasChanged();
        await Task.Yield();
        await FocusAsync("pine-lib-delete-cancel");
    }

    private async Task CancelDeleteAsync()
    {
        string? slug = _deleteArm is null ? null : Slug(_deleteArm.Path);
        _deleteArm = null;
        Say(FeedbackType.StateChange, "Not deleted.");
        StateHasChanged();
        await Task.Yield();
        if (slug != null) await FocusAsync($"pine-lib-{slug}-delete");
    }

    private async Task ConfirmDeleteAsync()
    {
        var library = _deleteArm;
        if (library == null) return;
        _deleteArm = null;
        var (result, charts) = Backend.DeleteLibrary(library.Path);
        if (!result.Ok)
        {
            Say(FeedbackType.Error, result.Error!);
            StateHasChanged();
            await Task.Yield();
            // The confirm box is gone: back to the library's Delete, else the import path field.
            await FocusAsync(Libraries.Any(l => l.Path == library.Path) ? $"pine-lib-{Slug(library.Path)}-delete" : "pine-lib-path");
            return;
        }
        Say(FeedbackType.Info, $"Deleted {library.Path}.{Reloaded(result.Rebuilt.Count, charts)}");
        StateHasChanged();
        await Task.Yield();
        // The next library's Open, else the import path field: never the body when the item goes.
        var next = Libraries.FirstOrDefault();
        await FocusAsync(next is null ? "pine-lib-path" : $"pine-lib-{Slug(next.Path)}-open");
    }

    private static string Reloaded(int scripts, int charts)
    {
        if (scripts == 0) return "";
        string s = scripts == 1 ? " 1 script that imports was loaded again" : $" {scripts} scripts that import were loaded again";
        string c = charts == 0 ? "" : charts == 1 ? "; 1 chart recalculates" : $"; {charts} charts recalculate";
        return s + c + ".";
    }

    /// <summary>Escape inside the window: cancels an armed delete, and the first Escape over a library
    /// source that was never added warns instead of closing. True when it handled the key.</summary>
    public async Task<bool> BackOutAsync()
    {
        if (_deleteArm != null)
        {
            await CancelDeleteAsync();
            return true;
        }
        if (HoldsUnaddedSource && !_closeWarned)
        {
            _closeWarned = true;
            Say(FeedbackType.StateChange,
                "The library fields hold a source you have not added. Press Escape again to close without it, or choose Add library.");
            return true;
        }
        return false;
    }

    private void Say(FeedbackType type, string sentence)
    {
        _status = sentence;
        EventBus.Publish(new FeedbackRequestEvent(type, sentence, false, false, Channel: SpeechChannel.Interface));
        _ = InvokeAsync(StateHasChanged);
    }

    private async Task FocusAsync(string id)
    {
        try { await JSRuntime.InvokeVoidAsync("accessibleTrader.focusElement", id); } catch { }
    }

    public void Dispose()
    {
        if (_subscribed != null) _subscribed.Changed -= OnBackendChanged;
    }
}
