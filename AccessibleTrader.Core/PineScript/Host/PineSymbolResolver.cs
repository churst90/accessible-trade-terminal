using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.PineScript.Host;

/// <summary>
/// The venues a script's request for another symbol can be answered from, and what each lists. In the
/// app this is the terminal's data service (<see cref="DataServiceVenueCatalog"/>); tests give a fake.
/// </summary>
public interface IPineVenueCatalog
{
    /// <summary>
    /// The venues set up to give bars in a market category ("Crypto", "Stock", "Forex"), in the
    /// terminal's order. My Data and analytics feeds are not venues.
    /// </summary>
    Task<IReadOnlyList<string>> ConnectedVenuesAsync(string category, CancellationToken ct = default);

    /// <summary>The sub-types a venue has in a category ("Spot", "Futures").</summary>
    Task<IReadOnlyList<string>> SubTypesAsync(string venue, string category, CancellationToken ct = default);

    /// <summary>The symbols a venue lists in one market ("Crypto|Spot"); empty when none or the list failed.</summary>
    Task<IReadOnlyList<string>> SymbolsAsync(string venue, string market, CancellationToken ct = default);
}

/// <summary>Whether a venue was found for another symbol.</summary>
public enum PineSymbolMatchStatus
{
    Found,
    NotListed,
}

/// <summary>
/// Where another symbol's bars come from: the venue, its market key and the venue's own spelling of
/// the symbol. <see cref="LookedOn"/> names every venue asked, in order, for the sentence when none
/// lists it.
/// </summary>
public sealed record PineSymbolMatch(
    PineSymbolMatchStatus Status,
    string Requested,
    string? Venue,
    string? Market,
    string? VenueSymbol,
    IReadOnlyList<string> LookedOn)
{
    public bool Found => Status == PineSymbolMatchStatus.Found;
}

/// <summary>
/// Finds a connected venue that lists a symbol a script asks for (Cody, 2026-12-26): the venue a
/// TradingView prefix names when it is connected (<c>COINBASE:BTCUSD</c>, as scripts that compare two
/// venues need), then the chart's venue, then every other connected venue in the terminal's order. A
/// symbol matches when its letters and digits agree, ignoring case and separators, so <c>BTCUSDT</c>,
/// <c>BTC_USDT</c> and <c>BTC/USDT</c> are one symbol; <c>XBT</c> is read as <c>BTC</c> (Kraken).
/// Nothing else is guessed: USD and USDT are different quotes. A <c>.P</c> suffix (a TradingView
/// perpetual) looks in a futures market; a stock exchange prefix (<c>NASDAQ:</c>) looks in stocks and a
/// forex one (<c>FX:</c>, <c>OANDA:</c>) in forex; otherwise the chart's market category.
/// </summary>
public sealed class PineSymbolResolver
{
    private static readonly HashSet<string> StockPrefixes = new(StringComparer.OrdinalIgnoreCase)
    {
        "NASDAQ", "NYSE", "AMEX", "NYSEARCA", "ARCA", "BATS", "CBOE", "OTC", "TSX", "LSE",
    };

    private static readonly HashSet<string> ForexPrefixes = new(StringComparer.OrdinalIgnoreCase)
    {
        "FX", "FX_IDC", "OANDA", "FOREXCOM", "FXCM", "SAXO", "PEPPERSTONE", "ICMARKETS",
    };

    private readonly IPineVenueCatalog _catalog;

    public PineSymbolResolver(IPineVenueCatalog catalog) => _catalog = catalog;

    /// <summary>
    /// Finds a venue for <paramref name="requested"/> (as the script wrote it, prefix and all) from a
    /// chart on <paramref name="chartVenue"/> in <paramref name="chartMarket"/> ("Crypto|Spot").
    /// </summary>
    public async Task<PineSymbolMatch> ResolveAsync(
        string requested, string chartVenue, string chartMarket, CancellationToken ct = default)
    {
        var (prefix, ticker, futures) = Parse(requested);
        string category = Category(prefix) ?? MarketKey.Category(chartMarket);
        string wanted = Normalise(ticker);
        var connected = await _catalog.ConnectedVenuesAsync(category, ct).ConfigureAwait(false);
        var looked = new List<string>();
        foreach (string venue in Order(prefix, chartVenue, connected))
        {
            ct.ThrowIfCancellationRequested();
            looked.Add(venue);
            if (wanted.Length == 0) continue;
            var subTypes = await _catalog.SubTypesAsync(venue, category, ct).ConfigureAwait(false);
            if (SubType(subTypes, futures) is not { } subType) continue;
            string market = MarketKey.Compose(category, subType);
            var symbols = await _catalog.SymbolsAsync(venue, market, ct).ConfigureAwait(false);
            foreach (string symbol in symbols)
            {
                if (string.Equals(Normalise(symbol), wanted, StringComparison.Ordinal))
                    return new PineSymbolMatch(PineSymbolMatchStatus.Found, requested, venue, market, symbol, looked);
            }
        }
        return new PineSymbolMatch(PineSymbolMatchStatus.NotListed, requested, null, null, null, looked);
    }

    /// <summary>
    /// The sentence when no venue lists a symbol: which script function asked, what for, and where it
    /// looked.
    /// </summary>
    public static string NotListedSentence(string function, PineSymbolMatch match, string chartVenue) =>
        $"{function} asked for {match.Requested}. " + NotListedReason(match, chartVenue);

    /// <summary>The sentence without its start: where it looked, and what to do.</summary>
    public static string NotListedReason(PineSymbolMatch match, string chartVenue)
    {
        string ticker = Parse(match.Requested).Ticker;
        if (match.LookedOn.Count == 0)
            return "No venue is connected for it to look on. Connect a venue that has it, or change the symbol.";
        var names = match.LookedOn.Select(v =>
            string.Equals(v, chartVenue, StringComparison.OrdinalIgnoreCase) ? v + " (this chart's venue)" : v);
        return $"No connected venue lists {ticker}: looked on {string.Join(", ", names)}. " +
               "Connect a venue that has it, or change the symbol.";
    }

    /// <summary>A requested symbol's TradingView prefix (or null), its ticker, and whether it ends in .P.</summary>
    internal static (string? Prefix, string Ticker, bool Futures) Parse(string requested)
    {
        string text = requested.Trim();
        int colon = text.IndexOf(':');
        string? prefix = colon > 0 ? text[..colon].Trim() : null;
        string ticker = colon >= 0 ? text[(colon + 1)..].Trim() : text;
        bool futures = ticker.EndsWith(".P", StringComparison.OrdinalIgnoreCase);
        if (futures) ticker = ticker[..^2];
        return (prefix, ticker, futures);
    }

    /// <summary>A symbol's letters and digits, upper case, with Kraken's XBT read as BTC.</summary>
    internal static string Normalise(string symbol)
    {
        var chars = symbol.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray();
        string text = new(chars);
        return text.StartsWith("XBT", StringComparison.Ordinal) ? "BTC" + text[3..] : text;
    }

    /// <summary>Whether a prefix names a stock or forex market (NASDAQ, FX) rather than a venue.</summary>
    internal static bool NamesMarket(string prefix) => Category(prefix) is not null;

    /// <summary>Whether a prefix names a venue (not a market) other than <paramref name="venue"/>.</summary>
    internal static bool NamesOtherVenue(string prefix, string venue) =>
        prefix.Length > 0 && !NamesMarket(prefix) && Normalise(prefix) != Normalise(venue);

    private static string? Category(string? prefix)
    {
        if (prefix is null) return null;
        if (StockPrefixes.Contains(prefix)) return nameof(Sdk.Enums.MarketType.Stock);
        if (ForexPrefixes.Contains(prefix)) return nameof(Sdk.Enums.MarketType.Forex);
        return null;
    }

    // The venue a prefix names (when connected), then the chart's, then the rest in order.
    private static IEnumerable<string> Order(string? prefix, string chartVenue, IReadOnlyList<string> connected)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (prefix is not null)
        {
            string named = Normalise(prefix);
            foreach (string venue in connected)
                if (Normalise(venue) == named && seen.Add(venue)) yield return venue;
        }
        foreach (string venue in connected)
            if (string.Equals(venue, chartVenue, StringComparison.OrdinalIgnoreCase) && seen.Add(venue))
                yield return venue;
        foreach (string venue in connected)
            if (seen.Add(venue)) yield return venue;
    }

    // Futures for a .P symbol (a venue with none is skipped); otherwise Spot, or the venue's only kind.
    private static string? SubType(IReadOnlyList<string> subTypes, bool futures)
    {
        if (futures)
            return subTypes.FirstOrDefault(s => s.Contains("Futures", StringComparison.OrdinalIgnoreCase) ||
                                                s.Contains("Perp", StringComparison.OrdinalIgnoreCase));
        return subTypes.FirstOrDefault(s => string.Equals(s, "Spot", StringComparison.OrdinalIgnoreCase))
               ?? subTypes.FirstOrDefault();
    }
}
