using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Workspace;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Core.PineScript.Semantics;
using Microsoft.JSInterop;

namespace AccessibleTrader.BlazorClient.Components;

public sealed record IndicatorScriptItem(
    string Id, string Name, string Code, string Source, bool IsRunning, string? LoadError);

public sealed record IndicatorProblem(int Line, int Column, int Offset, string Message, string Snippet);

public sealed record IndicatorCheckOutcome(
    bool Ok,
    string? Title,
    IReadOnlyList<IndicatorProblem> Problems,
    IReadOnlyList<string> DrawItems,
    IReadOnlyList<string> LeftOut,
    string? PassSentence,
    string? FailureSentence,
    IReadOnlyList<string>? OtherSymbols = null);

public sealed record IndicatorSaveOutcome(
    bool Ok,
    string? EntryId,
    string? Name,
    bool IsNew,
    int TotalSaved,
    int Charts,
    IReadOnlyList<IndicatorProblem> Problems,
    string? Error);

public sealed record IndicatorAddOutcome(
    bool Ok,
    bool NeedsConfirm,
    string? Name,
    string? Error,
    string? Sentence,
    IndicatorCheckOutcome? Check,
    IReadOnlyList<AccessibleTrader.Sdk.Models.IndicatorParameterMetadata> ConfirmInputs,
    int OtherInputCount,
    bool AddedNew)
{
    public string? EntryId { get; init; }
}

public sealed record IndicatorExportOutcome(bool Ok, string? Name, string? Error);

public sealed record IndicatorImportRead(
    string? Source, string? Name, string? FileName, string? Error, bool Cancelled = false);

public sealed record IndicatorImportSaveOutcome(
    bool Ok, bool Duplicate, string? Id, string? Name, int TotalSaved, string? Error);

public sealed record IndicatorDeleteOutcome(bool Ok, string? Name, int TotalSaved, string? Error);

public interface IIndicatorBackend
{
    string Language { get; }
    string TabName { get; }
    string NewSourceLabel { get; }
    string ListHeading { get; }
    IReadOnlyList<IndicatorScriptItem> Items { get; }
    event Action? Changed;
    IndicatorScriptItem? Find(string id);
    IReadOnlyList<string> ChartNames(string code);
    bool SupportsLog { get; }
    PineScriptLog? LogFor(string id);
    string? ViewLogGate();
    Task<IndicatorCheckOutcome> CheckAsync(string source);
    Task<IndicatorSaveOutcome> SaveAsync(string? id, string source);
    Task<IndicatorAddOutcome> AddToChartAsync(string? id, string source);
    Task<IndicatorAddOutcome> ConfirmPendingAddAsync(Dictionary<string, object> parameters);
    Task<string?> CancelPendingAddAsync();
    Task<IndicatorExportOutcome> ExportAsync(string id);
    Task<IndicatorImportRead> ReadImportAsync();
    /// <summary>The question asked before an import is checked, or null when checking runs nothing.
    /// Checking C# compiles and starts the code, so C# asks first.</summary>
    string? ImportTrustQuestion(IndicatorImportRead read);
    Task<IndicatorImportSaveOutcome> SaveImportedAsync(string source, string? name);
    Task<IndicatorDeleteOutcome> DeleteAsync(string id);
}

public static class IndicatorBackendText
{
    public static string Plural(int n, string one, string many) =>
        n.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many);

    public static string[] SourceLines(string source) =>
        source.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

    public static int OffsetFor(string[] lines, int line, int column)
    {
        int target = Math.Max(1, line);
        int offset = 0;
        for (int i = 0; i < target - 1 && i < lines.Length; i++)
            offset += lines[i].Length + 1;
        if (target - 1 >= lines.Length) offset = Math.Max(0, offset - 1);
        return Math.Clamp(offset + Math.Max(0, column - 1), 0, int.MaxValue);
    }

    public static IndicatorProblem MakeProblem(string[] lines, int line, int column, string message)
    {
        int offset = OffsetFor(lines, line, column);
        string snippet = "";
        if (line >= 1 && line <= lines.Length)
        {
            snippet = lines[line - 1].Trim();
            if (snippet.Length > 80) snippet = snippet[..80] + "…";
        }
        return new IndicatorProblem(line, column, offset, message, snippet);
    }

    public static string SanitiseFileName(string name)
    {
        var sb = new System.Text.StringBuilder(name.Length);
        foreach (char c in name)
            sb.Append(char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' ? c : '_');
        string result = sb.ToString().Trim();
        if (result.Length > 60) result = result[..60];
        result = result.Trim();
        return result.Length == 0 ? "script" : result;
    }

    public static string NormalizeSource(string source) => source.Replace("\r\n", "\n");

    public static List<string> ChartNames(IWorkspaceStore store, string code)
    {
        var names = new List<string>();
        void Add(ChartIdentity id, IEnumerable<ChartSeries>? series)
        {
            if (series == null) return;
            foreach (var s in series)
            {
                if (s.IsDrawing) continue;
                if (!string.Equals(s.Config?.IndicatorCode, code, StringComparison.OrdinalIgnoreCase)) continue;
                names.Add(TabLabel.For(id));
                break;
            }
        }
        var state = store.State;
        Add(state.Identity, state.ActiveSeries);
        foreach (var snap in state.TabSnapshots ?? System.Collections.Immutable.ImmutableList<TabSnapshot>.Empty)
            Add(snap.Identity, snap.ActiveSeries);
        return names;
    }

    public static string ProblemSentence(string prefix, int count, IndicatorProblem first) =>
        count == 1
            ? $"{prefix} 1 problem. The first is on line {first.Line}, column {first.Column}."
            : $"{prefix} {count} problems. The first is on line {first.Line}, column {first.Column}.";
}
