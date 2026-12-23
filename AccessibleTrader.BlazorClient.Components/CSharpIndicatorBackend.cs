using System.IO;
using System.IO.Compression;
using System.Text;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Sdk.Models;
using Microsoft.JSInterop;

namespace AccessibleTrader.BlazorClient.Components;

public sealed class CSharpIndicatorBackend : IIndicatorBackend
{
    private readonly CSharpIndicatorLibrary _library;
    private readonly ISeriesManagementService _seriesManager;
    private readonly IWorkspaceStore _store;
    private readonly IJSRuntime _js;

    public CSharpIndicatorBackend(CSharpIndicatorLibrary library,
        ISeriesManagementService seriesManager, IWorkspaceStore store, IJSRuntime js)
    {
        _library = library;
        _seriesManager = seriesManager;
        _store = store;
        _js = js;
    }

    public string Language => "cs";
    public string TabName => "C#";
    public string NewSourceLabel => "Source of a new C# indicator";
    public string ListHeading => "Saved C# indicators";
    public bool SupportsLog => false;
    public event Action? Changed { add => _library.Changed += value; remove => _library.Changed -= value; }

    public IReadOnlyList<IndicatorScriptItem> Items =>
        _library.Scripts.Select(e => new IndicatorScriptItem(
            e.Id, e.Name, e.Code, e.Record.Code, e.IsRunning, e.LoadError)).ToList();

    public IndicatorScriptItem? Find(string id)
    {
        var e = _library.Find(id);
        return e is null ? null : new IndicatorScriptItem(
            e.Id, e.Name, e.Code, e.Record.Code, e.IsRunning, e.LoadError);
    }

    public IReadOnlyList<string> ChartNames(string code) =>
        IndicatorBackendText.ChartNames(_store, code);

    public AccessibleTrader.Core.PineScript.Host.PineScriptLog? LogFor(string id) => null;

    public string? ViewLogGate() => "C# indicators have no log.";

    public async Task<IndicatorCheckOutcome> CheckAsync(string source)
    {
        var compiled = await _library.CheckAsync(source).ConfigureAwait(false);
        if (!compiled.Success || compiled.Indicator is null)
        {
            var problems = CSharpIndicatorLibrary.ProblemsOf(compiled);
            string[] lines = IndicatorBackendText.SourceLines(source);
            bool wrapped = !IsFullCode(source);
            var mapped = problems.Select(p =>
            {
                int line = wrapped ? Math.Max(1, p.Line - 7) : p.Line;
                return IndicatorBackendText.MakeProblem(lines, line, p.Column, p.Message);
            }).ToList();
            string? failure = mapped.Count == 0 && compiled.Errors.Length > 0
                ? string.Join(" ", compiled.Errors)
                : null;
            return new IndicatorCheckOutcome(false, null, mapped, Array.Empty<string>(),
                Array.Empty<string>(), null, failure);
        }

        var ind = compiled.Indicator;
        int n = ind.ComponentNames.Length;
        var items = new List<string>();
        if (n > 0)
        {
            string label = IndicatorBackendText.Plural(n, "component", "components");
            items.Add($"{label}: {string.Join(", ", ind.ComponentNames)}");
        }
        string pass = $"{ind.DisplayName}: {IndicatorBackendText.Plural(n, "component", "components")}. Ready to add.";
        return new IndicatorCheckOutcome(true, ind.DisplayName, Array.Empty<IndicatorProblem>(),
            items, Array.Empty<string>(), pass, null);
    }

    public async Task<IndicatorSaveOutcome> SaveAsync(string? id, string source)
    {
        string? oldCode = id != null ? Find(id)?.Code : null;
        var result = await _library.SaveAsync(id, source).ConfigureAwait(false);
        if (!result.Ok)
        {
            var checkProblems = result.Problems.Select(p =>
            {
                string[] lines = IndicatorBackendText.SourceLines(source);
                int line = IsFullCode(source) ? p.Line : Math.Max(1, p.Line - 7);
                return IndicatorBackendText.MakeProblem(lines, line, p.Column, p.Message);
            }).ToList();
            return new IndicatorSaveOutcome(false, null, null, id == null, _library.Scripts.Count, 0,
                checkProblems, result.Error);
        }
        var entry = result.Entry!;
        int charts = 0;
        if (id != null)
        {
            charts += _seriesManager.RebuildSeriesOf(entry.Code);
            if (oldCode != null && !string.Equals(oldCode, entry.Code, StringComparison.OrdinalIgnoreCase))
                charts += _seriesManager.RebuildSeriesOf(oldCode);
        }
        return new IndicatorSaveOutcome(true, entry.Id, entry.Name, id == null,
            _library.Scripts.Count, charts, Array.Empty<IndicatorProblem>(), null);
    }

    public async Task<IndicatorAddOutcome> AddToChartAsync(string? id, string source)
    {
        IndicatorSaveOutcome saved;
        string norm = IndicatorBackendText.NormalizeSource(source);
        var duplicate = id == null
            ? _library.Scripts.FirstOrDefault(e =>
                IndicatorBackendText.NormalizeSource(e.Record.Code) == norm)
            : null;
        if (duplicate != null)
        {
            saved = new IndicatorSaveOutcome(true, duplicate.Id, duplicate.Name, false,
                _library.Scripts.Count, 0, Array.Empty<IndicatorProblem>(), null);
        }
        else
        {
            saved = await SaveAsync(id, source).ConfigureAwait(false);
        }
        if (!saved.Ok)
        {
            var check = saved.Problems.Count > 0
                ? new IndicatorCheckOutcome(false, null, saved.Problems, Array.Empty<string>(),
                    Array.Empty<string>(), null, saved.Error)
                : null;
            return new IndicatorAddOutcome(false, false, null,
                saved.Error ?? "The indicator could not be saved.", null, check,
                Array.Empty<IndicatorParameterMetadata>(), 0, false);
        }
        var entry = saved.EntryId != null ? _library.Find(saved.EntryId) : null;
        if (entry?.Indicator is null)
        {
            string fail = $"Could not add {entry?.Name ?? "the indicator"}: {entry?.LoadError}";
            return new IndicatorAddOutcome(false, false, entry?.Name, fail, null, null,
                Array.Empty<IndicatorParameterMetadata>(), 0, false);
        }
        try
        {
            _seriesManager.AddCustomIndicator(entry.Indicator, _store.State);
        }
        catch (Exception ex)
        {
            string fail = $"Could not add {entry.Name}: {ex.Message}";
            return new IndicatorAddOutcome(false, false, entry.Name, fail, null, null,
                Array.Empty<IndicatorParameterMetadata>(), 0, false);
        }
        int n = entry.Indicator.ComponentNames.Length;
        string sentence = $"Added {entry.Name}: {IndicatorBackendText.Plural(n, "component", "components")}. Press N on it to narrate it.";
        return new IndicatorAddOutcome(true, false, entry.Name, null, sentence, null,
            Array.Empty<IndicatorParameterMetadata>(), 0, saved.IsNew) { EntryId = saved.EntryId };
    }

    public Task<IndicatorAddOutcome> ConfirmPendingAddAsync(Dictionary<string, object> parameters) =>
        Task.FromResult(new IndicatorAddOutcome(false, false, null, "There is nothing waiting to be added.",
            null, null, Array.Empty<IndicatorParameterMetadata>(), 0, false));

    public Task<string?> CancelPendingAddAsync() => Task.FromResult<string?>(null);

    public async Task<IndicatorExportOutcome> ExportAsync(string id)
    {
        var item = Find(id);
        if (item is null)
            return new IndicatorExportOutcome(false, null, "Choose an indicator from the list first.");
        try
        {
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                var manifest = new { Version = "1.0", Name = item.Name, Author = "", Type = "indicator" };
                string manifestJson = Newtonsoft.Json.JsonConvert.SerializeObject(manifest,
                    Newtonsoft.Json.Formatting.Indented);
                var manifestEntry = zip.CreateEntry("manifest.json");
                using (var w = new StreamWriter(manifestEntry.Open())) w.Write(manifestJson);
                var sourceEntry = zip.CreateEntry("source.cs");
                using (var w = new StreamWriter(sourceEntry.Open())) w.Write(item.Source);
            }
            string base64 = Convert.ToBase64String(ms.ToArray());
            string filename = IndicatorBackendText.SanitiseFileName(item.Name) + ".atpkg";
            await _js.InvokeVoidAsync("accessibleTrader.downloadBlob", filename, base64, "application/zip");
            return new IndicatorExportOutcome(true, item.Name, null);
        }
        catch
        {
            return new IndicatorExportOutcome(false, item.Name, $"Could not export {item.Name}.");
        }
    }

    public async Task<IndicatorImportRead> ReadImportAsync()
    {
        try
        {
            string base64 = await _js.InvokeAsync<string>("accessibleTrader.readFileAsBase64", ".atpkg");
            byte[] zipBytes = Convert.FromBase64String(base64);
            using var ms = new MemoryStream(zipBytes);
            using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
            string? name = null, code = null;
            var manifestEntry = zip.GetEntry("manifest.json");
            if (manifestEntry != null)
            {
                using var r = new StreamReader(manifestEntry.Open());
                var payload = Newtonsoft.Json.JsonConvert.DeserializeObject<AtpkgPayload>(r.ReadToEnd());
                name = payload?.Name;
            }
            var sourceEntry = zip.GetEntry("source.cs");
            if (sourceEntry != null)
            {
                using var r = new StreamReader(sourceEntry.Open());
                code = r.ReadToEnd();
            }
            if (string.IsNullOrWhiteSpace(code))
                return new IndicatorImportRead(null, name, null, "Invalid .atpkg — no source.cs found.");
            string file = IndicatorBackendText.SanitiseFileName(name ?? "indicator") + ".atpkg";
            return new IndicatorImportRead(code, name, file, null);
        }
        catch (Exception ex)
        {
            return new IndicatorImportRead(null, null, null, $"Import failed: {ex.Message}");
        }
    }

    public string? ImportTrustQuestion(IndicatorImportRead read)
    {
        string who = string.IsNullOrWhiteSpace(read.Name) ? "This file" : read.Name.Trim();
        string sentence = $"{who} is C# code from outside the terminal. Importing it runs it now and " +
                          "each time the terminal starts, inside the script sandbox.";
        if (AccessibleTrader.Core.Services.Scripting.SandboxPolicy.AllowUnsandboxedFallback)
            sentence += $" {AccessibleTrader.Core.Services.Scripting.SandboxPolicy.OverrideEnvVar} is set, " +
                        "so if the sandbox is missing it runs without one and can read your files and API keys.";
        return sentence + " Only import code you trust. Import and run it?";
    }

    public async Task<IndicatorImportSaveOutcome> SaveImportedAsync(string source, string? name)
    {
        string norm = IndicatorBackendText.NormalizeSource(source);
        var existing = _library.Scripts.FirstOrDefault(e =>
            IndicatorBackendText.NormalizeSource(e.Record.Code) == norm);
        if (existing != null)
            return new IndicatorImportSaveOutcome(true, true, existing.Id, existing.Name,
                _library.Scripts.Count, null);
        var saved = await _library.SaveAsync(null, source).ConfigureAwait(false);
        if (!saved.Ok)
        {
            string error = saved.Problems.Count > 0
                ? $"Line {saved.Problems[0].Line}, column {saved.Problems[0].Column}: {saved.Problems[0].Message}"
                : saved.Error ?? "The indicator could not be imported.";
            return new IndicatorImportSaveOutcome(false, false, null, null, _library.Scripts.Count, error);
        }
        return new IndicatorImportSaveOutcome(true, false, saved.Entry!.Id, saved.Entry.Name,
            _library.Scripts.Count, null);
    }

    public Task<IndicatorDeleteOutcome> DeleteAsync(string id)
    {
        var item = Find(id);
        if (item is null)
            return Task.FromResult(new IndicatorDeleteOutcome(false, null, _library.Scripts.Count,
                "That indicator is no longer saved."));
        if (!_library.Delete(item.Id))
            return Task.FromResult(new IndicatorDeleteOutcome(false, item.Name, _library.Scripts.Count,
                $"Could not delete {item.Name}."));
        _seriesManager.RebuildSeriesOf(item.Code);
        return Task.FromResult(new IndicatorDeleteOutcome(true, item.Name, _library.Scripts.Count, null));
    }

    private static bool IsFullCode(string source) =>
        source.TrimStart().StartsWith("using ", StringComparison.Ordinal) || source.Contains("namespace ");

    private sealed class AtpkgPayload
    {
        public string? Version { get; set; }
        public string? Name { get; set; }
        public string? Author { get; set; }
        public string? Code { get; set; }
    }
}
