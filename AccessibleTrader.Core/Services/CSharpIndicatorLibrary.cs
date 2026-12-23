using System.Globalization;
using System.Text.RegularExpressions;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Interfaces;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json.Linq;

namespace AccessibleTrader.Core.Services;

/// <summary>A saved C# indicator: the stored record and either the compiled indicator that runs
/// it or the sentence saying why it does not.</summary>
public sealed record CSharpIndicatorEntry(CustomScript Record, ICustomIndicator? Indicator, string? LoadError)
{
    public string Id => Record.Id;
    public string Code => Indicator?.Id ?? CandidateIds().FirstOrDefault() ?? Record.Id;
    public string Name => Indicator?.DisplayName
        ?? (string.IsNullOrWhiteSpace(Record.Name) ? "C# indicator" : Record.Name);
    public bool IsRunning => Indicator is not null;

    internal IEnumerable<string> CandidateIds()
    {
        if (Indicator is not null)
        {
            yield return Indicator.Id;
            yield break;
        }
        yield return Record.Id;
        var m = Regex.Match(Record.Code ?? "", "\\bId\\s*=>\\s*\"([^\"]+)\"");
        if (m.Success) yield return m.Groups[1].Value;
    }
}

/// <summary>The outcome of saving a C# indicator. On failure nothing changed.</summary>
public sealed record CSharpSaveResult(CSharpIndicatorEntry? Entry, IReadOnlyList<ScriptProblem> Problems, string? Error)
{
    public bool Ok => Entry is not null && Error is null;
}

/// <summary>
/// The user's saved C# indicators: stored in the <c>scripts.custom</c> setting in the same
/// <see cref="CustomScript"/> shape older settings files already use, compiled and registered in
/// the <see cref="ICustomIndicatorRegistry"/> at startup, and re-registered whenever they change.
/// </summary>
public sealed class CSharpIndicatorLibrary
{
    private const string ScriptsKey = "scripts.custom";

    public const string NotRunYetReason =
        "it has not run since it was imported. Open it and press Save to run it";

    public const string IosRefusalMessage =
        "Custom script imports are disabled on iOS. " +
        "iOS does not provide a process sandbox we can run untrusted code in. " +
        "Use the desktop build on Windows or macOS to import .atpkg files.";

    private readonly ISettingsManager _settings;
    private readonly IRoslynScriptingService _scripting;
    private readonly ICustomIndicatorRegistry _customRegistry;
    private readonly IRuntimeIndicatorRegistry _runtimeRegistry;
    private readonly IEventBus? _eventBus;
    private readonly IJournalService? _journal;
    private readonly ILogger<CSharpIndicatorLibrary>? _logger;
    private readonly TimeProvider _time;
    private readonly Func<bool> _isIos;
    private readonly object _sync = new();
    private readonly List<CSharpIndicatorEntry> _entries = new();
    private bool _loaded;

    public CSharpIndicatorLibrary(
        ISettingsManager settings,
        IRoslynScriptingService scripting,
        ICustomIndicatorRegistry customRegistry,
        IRuntimeIndicatorRegistry runtimeRegistry,
        IEventBus? eventBus = null,
        IJournalService? journal = null,
        ILogger<CSharpIndicatorLibrary>? logger = null,
        TimeProvider? time = null,
        Func<bool>? isIos = null)
    {
        _settings = settings;
        _scripting = scripting;
        _customRegistry = customRegistry;
        _runtimeRegistry = runtimeRegistry;
        _eventBus = eventBus;
        _journal = journal;
        _logger = logger;
        _time = time ?? TimeProvider.System;
        _isIos = isIos ?? OperatingSystem.IsIOS;

        foreach (var record in LoadRecords())
            _entries.Add(new CSharpIndicatorEntry(record, null, null));
    }

    public event Action? Changed;

    public IReadOnlyList<CSharpIndicatorEntry> Scripts
    {
        get { lock (_sync) return _entries.ToList(); }
    }

    public CSharpIndicatorEntry? Find(string idOrCode)
    {
        lock (_sync)
        {
            return _entries.FirstOrDefault(e =>
                string.Equals(e.Record.Id, idOrCode, StringComparison.OrdinalIgnoreCase)
                || e.CandidateIds().Any(c => string.Equals(c, idOrCode, StringComparison.OrdinalIgnoreCase)));
        }
    }

    public async Task<CompileResult> CheckAsync(string code)
    {
        if (_isIos())
            return new CompileResult(false, null, new[] { IosRefusalMessage })
            {
                Problems = new[] { new ScriptProblem(1, 1, IosRefusalMessage) }
            };
        return await _scripting.CompileIndicatorAsync(code).ConfigureAwait(false);
    }

    public async Task<CSharpSaveResult> SaveAsync(string? id, string code)
    {
        var compiled = await CheckAsync(code).ConfigureAwait(false);
        if (!compiled.Success || compiled.Indicator is null)
        {
            var problems = ProblemsOf(compiled);
            string error = problems.Count > 0 ? MessageOf(problems[0]) : "The script could not be compiled.";
            return new CSharpSaveResult(null, problems, error);
        }

        var indicator = compiled.Indicator;
        lock (_sync)
        {
            int existingIndex = id is null ? -1 : _entries.FindIndex(e =>
                string.Equals(e.Record.Id, id, StringComparison.OrdinalIgnoreCase));
            if (existingIndex < 0)
                existingIndex = _entries.FindIndex(e =>
                    string.Equals(e.CandidateIds().FirstOrDefault(), indicator.Id, StringComparison.OrdinalIgnoreCase));

            var old = existingIndex >= 0 ? _entries[existingIndex] : null;
            string recordId = old?.Record.Id ?? indicator.Id;
            // IsEnabled records that the user saved it through a passing check, so it may run at
            // startup. Records left false by the old window (imported or never added) do not.
            var record = new CustomScript(recordId, indicator.DisplayName, code, true);
            var entry = new CSharpIndicatorEntry(record, indicator, null);

            var next = _entries.ToList();
            if (existingIndex >= 0) next[existingIndex] = entry;
            else next.Add(entry);
            if (!Persist(next.Select(e => e.Record).ToList(), out var error))
                return new CSharpSaveResult(null, Array.Empty<ScriptProblem>(), error);

            if (old is not null)
            {
                foreach (var oldCode in old.CandidateIds())
                {
                    _customRegistry.Unregister(oldCode);
                    _runtimeRegistry.Unregister(oldCode);
                }
            }
            _customRegistry.Unregister(indicator.Id);
            _customRegistry.Register(indicator);
            _runtimeRegistry.Register(new CSharpIndicatorProvider(indicator));

            if (existingIndex >= 0) _entries[existingIndex] = entry;
            else _entries.Add(entry);
        }
        Changed?.Invoke();
        return new CSharpSaveResult(Find(indicator.Id), Array.Empty<ScriptProblem>(), null);
    }

    public bool Delete(string id)
    {
        CSharpIndicatorEntry? gone;
        lock (_sync)
        {
            int i = _entries.FindIndex(e =>
                string.Equals(e.Record.Id, id, StringComparison.OrdinalIgnoreCase)
                || e.CandidateIds().Any(c => string.Equals(c, id, StringComparison.OrdinalIgnoreCase)));
            if (i < 0) return false;
            var next = _entries.ToList();
            gone = next[i];
            next.RemoveAt(i);
            if (!Persist(next.Select(e => e.Record).ToList(), out _)) return false;
            _entries.RemoveAt(i);
            foreach (var code in gone.CandidateIds())
            {
                _customRegistry.Unregister(code);
                _runtimeRegistry.Unregister(code);
            }
        }
        Changed?.Invoke();
        return true;
    }

    public async Task<IReadOnlyList<CSharpIndicatorEntry>> LoadAtStartupAsync()
    {
        List<CSharpIndicatorEntry> failed;
        List<CustomScript> records;
        lock (_sync)
        {
            if (_loaded) return _entries.Where(e => !e.IsRunning).ToList();
            _loaded = true;
            records = _entries.Select(e => e.Record).ToList();
        }

        if (_isIos() || records.Count == 0)
        {
            lock (_sync)
            {
                for (int i = 0; i < _entries.Count; i++)
                    _entries[i] = _entries[i] with { LoadError = _isIos() ? IosRefusalMessage.TrimEnd('.') : null };
                failed = _entries.Where(e => !e.IsRunning).ToList();
            }
            if (records.Count > 0 && _isIos()) SayLoadFailures(failed);
            Changed?.Invoke();
            return failed;
        }

        var results = new List<CSharpIndicatorEntry>();
        var notRunYet = new List<CSharpIndicatorEntry>();
        foreach (var record in records)
        {
            CSharpIndicatorEntry entry;
            if (!record.IsEnabled)
            {
                // Compiling runs the code, so code the user never ran (an old import, or one never
                // added to a chart) waits for them to open it and press Save.
                entry = new CSharpIndicatorEntry(record, null, NotRunYetReason);
                notRunYet.Add(entry);
                results.Add(entry);
                continue;
            }
            try
            {
                var compiled = await _scripting.CompileIndicatorAsync(record.Code).ConfigureAwait(false);
                if (compiled.Success && compiled.Indicator is not null)
                {
                    entry = new CSharpIndicatorEntry(record with { Name = compiled.Indicator.DisplayName },
                        compiled.Indicator, null);
                    _customRegistry.Register(compiled.Indicator);
                    _runtimeRegistry.Register(new CSharpIndicatorProvider(compiled.Indicator));
                }
                else
                {
                    var problems = ProblemsOf(compiled);
                    string reason = problems.Count > 0
                        ? $"Line {problems[0].Line}, column {problems[0].Column}: {problems[0].Message}"
                        : "The script could not be compiled.";
                    entry = new CSharpIndicatorEntry(record, null, reason);
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Saved C# indicator {Id} threw while loading.", record.Id);
                entry = new CSharpIndicatorEntry(record, null, "The terminal could not load it.");
            }
            results.Add(entry);
        }

        lock (_sync)
        {
            _entries.Clear();
            _entries.AddRange(results);
            failed = _entries.Where(e => !e.IsRunning).ToList();
        }
        SayLoadFailures(failed.Except(notRunYet).ToList());
        Changed?.Invoke();
        return failed;
    }

    /// <summary>For a chart series whose code belongs to a saved or formerly saved C# indicator:
    /// true and the reason when it cannot run, false otherwise.</summary>
    public bool TryGetNotRunning(string? code, out string reason)
    {
        reason = "";
        if (string.IsNullOrEmpty(code)) return false;
        if (PineScript.Host.PineSpeech.IsPineCode(code)) return false;
        var entry = Find(code);
        if (entry is null)
        {
            lock (_sync)
            {
                if (_entries.Count == 0 && !_loaded) return false;
                if (_customRegistry.TryGet(code, out var live) && live is not null) return false;
                if (_runtimeRegistry.TryGet(code, out var provider) && provider is not null) return false;
            }
            reason = "the indicator is not in your saved indicators";
            return true;
        }
        if (entry.IsRunning) return false;
        reason = TrimStop(entry.LoadError);
        return true;
    }

    public static IReadOnlyList<ScriptProblem> ProblemsOf(CompileResult result)
    {
        if (result.Problems is { Count: > 0 }) return result.Problems;
        return (result.Errors ?? Array.Empty<string>())
            .Select(e => new ScriptProblem(1, 1, e))
            .ToList();
    }

    private static string MessageOf(ScriptProblem p) => $"Line {p.Line}, column {p.Column}: {p.Message}";

    private List<CustomScript> LoadRecords()
    {
        try
        {
            var token = _settings.GetSetting(ScriptsKey);
            return token?.ToObject<List<CustomScript>>() ?? new List<CustomScript>();
        }
        catch
        {
            return new List<CustomScript>();
        }
    }

    private bool Persist(List<CustomScript> scripts, out string error)
    {
        error = "";
        try
        {
            _settings.SetSetting(ScriptsKey, JToken.FromObject(scripts));
            _settings.SaveSettings();
            return true;
        }
        catch (Exception ex)
        {
            error = $"Could not save scripts: {ex.Message}";
            return false;
        }
    }

    private void SayLoadFailures(IReadOnlyList<CSharpIndicatorEntry> failed)
    {
        if (failed.Count == 0) return;
        foreach (var f in failed)
        {
            _logger?.LogWarning("Saved C# indicator {Id} did not load.", f.Id);
            _journal?.Add(new JournalEntry(_time.GetUtcNow().UtcDateTime, JournalEntryKind.Error, "C# indicator",
                null, $"{f.Name} is not running: {TrimStop(f.LoadError)}."));
        }
        string sentence;
        if (failed.Count > 3)
            sentence = $"{failed.Count.ToString(CultureInfo.InvariantCulture)} scripts are not running. " +
                       "Their names are marked in the series list.";
        else
            sentence = string.Join(" ", failed.Select(f =>
                $"{f.Name} is not running: {TrimStop(f.LoadError)}."));
        Say(sentence, FeedbackType.Error);
    }

    private static string TrimStop(string? s) => (s ?? "").Trim().TrimEnd('.');

    private void Say(string sentence, FeedbackType type) =>
        _eventBus?.Publish(new FeedbackRequestEvent(type, sentence, false, false, Channel: SpeechChannel.Interface));
}
