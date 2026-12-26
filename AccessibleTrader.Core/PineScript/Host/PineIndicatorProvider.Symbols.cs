using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;

namespace AccessibleTrader.Core.PineScript.Host;

// Which venue answered a script's request for another symbol (Cody, 2026-12-26, item 1 part 3; the
// accessibility lead's reviews that day): said once per chart, symbol and venue for the session. The
// focused chart says it; another chart's sentence goes to the Journal only, unless a venue other than the
// one the script names answered, which any chart says, starting with the chart's name. The Journal has
// every sentence in full, naming the chart; speech names two venues at most and counts the rest, and
// the first time it does, says the Journal's key.
public sealed partial class PineIndicatorProvider
{
    /// <summary>Hidden parameter the orchestrator sets on the focused chart's runs.</summary>
    public const string FocusedChartKey = "__focused_chart";
    private const int SpokenClauses = 2;
    private readonly HashSet<string> _saidReads = new(StringComparer.Ordinal);
    private bool _toldJournalKey;

    private void SayReads(IReadOnlyDictionary<string, object> parameters, PineRunner runner)
    {
        if (runner.SymbolReads.Count == 0) return;
        string chartKey = ChartKey(parameters);
        string chart = chartKey[..chartKey.IndexOf('#')];
        var fresh = runner.SymbolReads.Where(r => _saidReads.Add(chart + "|" + r.Requested + "|" + r.Venue)).ToList();
        if (fresh.Count == 0) return;

        // "RSI compare asked for BTCUSDT on Bybit, but reads it from MEXC."
        var substituted = fresh.Where(Elsewhere)
            .Select(r => $"{Name} asked for {PineSymbolResolver.Parse(r.Requested).Ticker} on {Capitalised(Prefix(r)!)}, " +
                         $"but reads it from {r.Venue}.")
            .ToList();
        string chartVenue = Text(parameters, "__provider");
        var clauses = new List<(string Text, int Symbols)>();
        foreach (var group in fresh.Where(r => !Elsewhere(r)).GroupBy(r => r.Venue, StringComparer.OrdinalIgnoreCase))
        {
            string venue = string.Equals(group.Key, chartVenue, StringComparison.OrdinalIgnoreCase)
                ? group.Key + ", this chart's venue"
                : group.Key;
            var symbols = group.Select(r => r.VenueSymbol).Distinct(StringComparer.Ordinal).ToList();
            clauses.Add(($"{Words(symbols)} from {venue}", symbols.Count));
        }

        string symbol = Text(parameters, "__symbol");
        string onChart = $"On {(symbol + " " + Text(parameters, "__timeframe")).Trim()}, ";
        var all = new List<string>(substituted);
        if (clauses.Count > 0) all.Add(ReadsSentence(Name, clauses.Select(c => c.Text).ToList()));
        // The Journal's line names the chart on every chart, so it reads on its own later.
        _journal?.Add(new JournalEntry(DateTime.UtcNow, JournalEntryKind.Info, "Pine Script",
            symbol.Length > 0 ? symbol : null, onChart + string.Join(" ", all)));

        bool focused = parameters.ContainsKey(FocusedChartKey);
        var spoken = new List<string>(substituted);
        if (focused && clauses.Count > 0)
        {
            spoken.Add(ReadsSentence(Name, clauses.Take(SpokenClauses).Select(c => c.Text).ToList()));
            int more = clauses.Skip(SpokenClauses).Sum(c => c.Symbols);
            if (more > 0)
            {
                spoken.Add(more == 1
                    ? "It reads 1 more symbol. The Journal names it."
                    : $"It reads {more} more symbols. The Journal names them.");
                if (!_toldJournalKey) spoken.Add("Control Alt Shift J opens the Journal.");
                _toldJournalKey = true;
            }
        }
        if (spoken.Count == 0) return;
        _eventBus?.Publish(new FeedbackRequestEvent(FeedbackType.Info, (focused ? "" : onChart) + string.Join(" ", spoken),
            Interrupt: false, IsUserInitiated: false, Channel: SpeechChannel.Interface));
    }

    // "RSI compare reads ETHUSDT and SOLUSDT from Binance, and BTC-USD from Coinbase."
    internal static string ReadsSentence(string name, IReadOnlyList<string> clauses) =>
        name + " reads " + (clauses.Count switch
        {
            1 => clauses[0],
            2 => clauses[0] + ", and " + clauses[1],
            _ => string.Join(", ", clauses.Take(clauses.Count - 1)) + ", and " + clauses[^1],
        }) + ".";

    private static string Words(IReadOnlyList<string> items) => items.Count switch
    {
        1 => items[0],
        2 => items[0] + " and " + items[1],
        _ => string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1],
    };

    private static string? Prefix(PineSymbolRead read) => PineSymbolResolver.Parse(read.Requested).Prefix;

    // The script named an exchange (BITSTAMP:BTCUSD) and another venue answered. A stock or forex
    // prefix names a market, not a venue the terminal could connect to.
    private static bool Elsewhere(PineSymbolRead read) =>
        Prefix(read) is { } prefix && PineSymbolResolver.NamesOtherVenue(prefix, read.Venue);

    // "BITSTAMP" said as a word: "Bitstamp".
    private static string Capitalised(string word) =>
        word.Length == 0 ? word : char.ToUpperInvariant(word[0]) + word[1..].ToLowerInvariant();
}
