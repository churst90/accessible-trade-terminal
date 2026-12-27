using System.Security.Cryptography;
using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.Core.PineScript.Host;

/// <summary>What a save did: the record saved, whether it replaced an older one, or why nothing was saved.</summary>
public sealed record PineStrategySaveResult(PineStrategyRecord? Record, bool Updated, string? Error)
{
    public bool Ok => Record is not null;
}

/// <summary>
/// The Pine strategies saved from the Strategies window's Pine Script tab, kept in
/// <c>pine-scripts.json</c> beside the imported indicators and libraries. A strategy is saved as
/// pasted, problems and all, so work in progress is not lost; it only has to parse and declare
/// <c>strategy(...)</c>. Its name is the title its <c>strategy()</c> line gives.
/// </summary>
public sealed class PineStrategyLibrary
{
    private readonly PineScriptStore _store;
    private readonly TimeProvider _time;
    private readonly object _sync = new();
    private List<PineStrategyRecord>? _strategies;

    private readonly PineAccountLimits? _limits;

    public PineStrategyLibrary(PineScriptStore store, TimeProvider? time = null, PineAccountLimits? limits = null)
    {
        // What a website account keeps (null on the desktop); a guest's strategies are kept for the visit only.
        _limits = limits;
        _store = store;
        _time = time ?? TimeProvider.System;
    }

    public event Action? Changed;

    public IReadOnlyList<PineStrategyRecord> Strategies
    {
        get { lock (_sync) return Loaded().ToList(); }
    }

    /// <summary>Saves <paramref name="source"/> as a new strategy, or over the one with <paramref name="id"/>
    /// when it is still saved.</summary>
    public PineStrategySaveResult Save(string? id, string source)
    {
        PineStrategySaveResult result;
        lock (_sync) result = SaveLocked(id, source);
        if (result.Ok) Changed?.Invoke();
        return result;
    }

    private PineStrategySaveResult SaveLocked(string? id, string source)
    {
        static PineStrategySaveResult Fail(string error) => new(null, false, error);
        if (string.IsNullOrWhiteSpace(source)) return Fail("Paste a Pine strategy first.");
        if (_limits?.RefuseSource(source) is { } tooLong) return Fail(tooLong);
        var tree = PineParser.Parse(source);
        if (tree.Diagnostics.Count > 0)
        {
            var d = tree.Diagnostics.OrderBy(x => x.Span.Start).First();
            return Fail($"Line {d.Span.Line}, column {d.Span.Column}: {d.Message}");
        }
        if (!DeclaresStrategy(tree, out string? title))
            return Fail("This is not a strategy script: a strategy's script declares strategy(...) where an indicator declares indicator(...).");

        var list = Loaded();
        var now = _time.GetUtcNow().UtcDateTime;
        var old = id is null ? null : list.FirstOrDefault(s => s.Id == id);
        if (old is null && _limits?.RefuseAnother(list.Count, "strategies") is { } full) return Fail(full);
        string name = string.IsNullOrWhiteSpace(title) ? UntitledName(list, old) : title.Trim();
        var record = old is null
            ? new PineStrategyRecord(NewId(list), name, source, now, now)
            : old with { Name = name, Source = source, UpdatedUtc = now };
        var next = list.ToList();
        if (old is null) next.Add(record);
        else next[next.IndexOf(old)] = record;
        if (!SaveStrategies(next))
            return Fail(old is null
                ? "The strategy could not be saved."
                : "The strategy could not be saved. The saved copy is unchanged.");
        _strategies = next;
        return new(record, old is not null, null);
    }

    /// <summary>Removes a saved strategy; false when it could not be written (or was not there).</summary>
    public bool Delete(string id)
    {
        lock (_sync)
        {
            var list = Loaded();
            var old = list.FirstOrDefault(s => s.Id == id);
            if (old is null) return false;
            var next = list.Where(s => s.Id != id).ToList();
            if (!SaveStrategies(next)) return false;
            _strategies = next;
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// The names a list shows, one per saved strategy in order: two strategies whose scripts give the
    /// same title are told apart by a number, "Breakout" and "Breakout (2)".
    /// </summary>
    public static IReadOnlyList<string> DisplayNames(IReadOnlyList<PineStrategyRecord> strategies)
    {
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var names = new List<string>(strategies.Count);
        foreach (var s in strategies)
        {
            int n = seen.TryGetValue(s.Name, out int c) ? c + 1 : 1;
            seen[s.Name] = n;
            names.Add(n == 1 ? s.Name : $"{s.Name} ({n})");
        }
        return names;
    }

    /// <summary>True when the script's declaration is <c>strategy(...)</c>; its title, when it is a literal.</summary>
    internal static bool DeclaresStrategy(PineSyntaxTree tree, out string? title)
    {
        title = null;
        foreach (var statement in tree.Statements)
        {
            if (statement is not PineExpressionStatement { Expression: PineCallExpression { Callee: PineNameExpression { Name: var callee } } call })
                continue;
            if (callee is "indicator" or "library" or "study") return false;
            if (callee != "strategy") continue;
            foreach (var arg in call.Arguments)
            {
                if ((arg.Name is null || arg.Name == "title") &&
                    arg.Value is PineLiteralExpression { Kind: PineLiteralKind.String, Value: string t })
                {
                    title = t;
                    break;
                }
            }
            return true;
        }
        return false;
    }

    // Callers hold _sync.
    private bool SaveStrategies(List<PineStrategyRecord> next) => _limits is { Keeps: false } || _store.SaveStrategies(next);

    private List<PineStrategyRecord> Loaded() => _strategies ??= _store.LoadStrategies().ToList();

    private static string UntitledName(List<PineStrategyRecord> list, PineStrategyRecord? old)
    {
        if (old is not null && old.Name.StartsWith("Untitled strategy", StringComparison.Ordinal)) return old.Name;
        int n = 1;
        while (list.Any(s => s.Name == $"Untitled strategy {n}")) n++;
        return $"Untitled strategy {n}";
    }

    private static string NewId(List<PineStrategyRecord> list)
    {
        while (true)
        {
            string id = Convert.ToHexString(RandomNumberGenerator.GetBytes(4));
            if (!list.Any(s => s.Id == id)) return id;
        }
    }
}
