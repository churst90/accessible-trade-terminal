using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

// Converting currencies (item 1 parts 4 and 5, 2026-12-26): request.security's currency= and
// request.currency_rate take the rate from a pair's daily bars, read like any other symbol: the pair
// written from-then-to, then to-then-from turned over, each also as a forex pair. A bar's rate is the
// previous day's close (the reference: "the previous daily value"). Prices are converted, volume not.
public class PineCurrencyTests
{
    // Monday 2024-01-01 00:00 UTC.
    private const long Start = 1_704_067_200_000;
    private const long Hour = 3_600_000;
    private const long Day = 24 * Hour;
    private const double N = double.NaN;
    private const string Other = "BINANCE:ETHUSDT";

    // Twelve six-hour bars over three days, closing 0 to 11, volume 10 to 21.
    private static readonly List<PineBar> Sixes = Enumerable.Range(0, 12)
        .Select(i => new PineBar(Start + i * 6 * Hour, i, i + 2, i - 1, i, 10 + i)).ToList();

    // A pair's daily bars closing 2, 4 and 5 on the three days.
    private static List<PineBar> Daily(params double[] closes) =>
        closes.Select((c, i) => new PineBar(Start + i * Day, c, c, c, c, 1)).ToList();

    private static readonly PineSymbolInfo OtherInfo =
        new() { TickerId = Other, Prefix = "BINANCE", Ticker = "ETHUSDT", Currency = "USDT", Type = "crypto" };
    private static readonly PineSymbolInfo ChartInfo =
        new() { TickerId = "MEXC:BTCUSDT", Ticker = "BTCUSDT", Currency = "USDT", Type = "crypto" };

    private sealed class Host
    {
        public readonly Dictionary<(string, string), (IReadOnlyList<PineBar> Bars, PineSymbolInfo? Info, string Venue)> Listed = new();
        public readonly HashSet<string> Pending = new();
        public readonly List<string> Asked = new();

        public Host List(string symbol, string tf, IReadOnlyList<PineBar> bars, PineSymbolInfo? info = null, string venue = "Kraken")
        {
            Listed[(symbol, tf)] = (bars, info, venue);
            return this;
        }

        public PineSymbolAnswer Answer(string symbol, string tf)
        {
            if (tf == "D") Asked.Add(symbol);
            if (Pending.Contains(symbol)) return PineSymbolAnswer.Pending;
            return Listed.TryGetValue((symbol, tf), out var found)
                ? new PineSymbolAnswer(PineSymbolStatus.Found, found.Bars, found.Info, found.Venue, VenueSymbol: symbol)
                : new PineSymbolAnswer(PineSymbolStatus.NotListed, Message: "not here");
        }
    }

    // The other symbol at six hours, and EUR per USDT as the pair EURUSDT (USDT per EUR) turned over.
    private static Host Usual() => new Host()
        .List(Other, "360", Sixes, OtherInfo, "Binance")
        .List("MEXC:BTCUSDT", "360", Sixes, ChartInfo, "MEXC")
        .List("MEXC:BTCUSDT", "D", Daily(3, 7, 11), ChartInfo, "MEXC")
        .List("EURUSDT", "D", Daily(2, 4, 5));

    private static PineRuntimeOptions Options(Host? host) => new()
    {
        TimeframePeriod = "360",
        TimeframeMultiplier = 360,
        SymbolInfo = ChartInfo,
        SymbolBars = host is null ? null : host.Answer,
    };

    private static PineRunner Run(string body, Host? host, bool ok = true)
    {
        var runner = PineRuntimeTestSupport.CreateRunner("//@version=6\nindicator(\"t\")\n" + body, Options(host));
        runner.RunHistory(Sixes);
        if (ok) Assert.True(runner.Error is null, runner.Error?.Message);
        return runner;
    }

    private static string[] Values(PineRunner runner, string title = "x") =>
        PineRuntimeTestSupport.Plot(runner, title).Select(v => double.IsNaN(v) ? "na" : v.ToString("R")).ToArray();

    private static string[] Text(params double[] values) =>
        values.Select(v => double.IsNaN(v) ? "na" : v.ToString("R")).ToArray();

    private static void Stopped(string sentence, PineRunner runner) =>
        Assert.Equal(sentence.TrimEnd('.') + ", on bar 0.", runner.Error?.Message);

    // The first day has no previous day, so no rate; then 1/2 on day two and 1/4 on day three.
    private static readonly string[] CloseInEur = Text(N, N, N, N, 2, 2.5, 3, 3.5, 2, 2.25, 2.5, 2.75);

    [Fact]
    public void Another_symbols_prices_are_converted_at_the_previous_days_rate_and_volume_is_not()
    {
        var host = Usual();
        var runner = Run(
            $"plot(request.security(\"{Other}\", \"360\", close, currency = currency.EUR), \"x\")\n" +
            $"plot(request.security(\"{Other}\", \"360\", high - low, currency = currency.EUR), \"y\")\n" +
            $"plot(request.security(\"{Other}\", \"360\", volume, currency = currency.EUR), \"v\")\n" +
            $"plot(request.security(\"{Other}\", \"360\", close), \"u\")", host);
        Assert.Equal(CloseInEur, Values(runner));
        Assert.Equal(Text(N, N, N, N, 1.5, 1.5, 1.5, 1.5, 0.75, 0.75, 0.75, 0.75), Values(runner, "y"));
        Assert.Equal(Text(10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21), Values(runner, "v"));
        // The same symbol without a currency, in the same script, is not converted.
        Assert.Equal(Text(0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11), Values(runner, "u"));
        // Asked from-then-to first; the pair turned over answered.
        Assert.Equal(new[] { "USDTEUR", "EURUSDT" }, host.Asked.Distinct().ToArray());
    }

    [Fact]
    public void A_forming_bar_is_converted_as_it_changes()
    {
        var bars = new List<PineBar>(Sixes.Take(11));
        var host = new Host().List(Other, "360", bars, OtherInfo, "Binance").List("EURUSDT", "D", Daily(2, 4, 5));
        var runner = PineRuntimeTestSupport.CreateRunner(
            $"//@version=6\nindicator(\"t\")\nplot(request.security(\"{Other}\", \"360\", close, currency = currency.EUR), \"x\")",
            Options(host));
        runner.RunHistory(Sixes.Take(11).ToList());
        Assert.Equal("2.5", Values(runner)[10]);

        // The other symbol's bar 11 forms on the venue and changes in place; each change is converted.
        bars.Add(Sixes[11]);
        runner.UpdateForming(Sixes[11]);
        Assert.Equal("2.75", Values(runner)[11]);
        bars[11] = Sixes[11] with { Close = 20 };
        runner.UpdateForming(Sixes[11] with { Close = 30 });
        Assert.True(runner.Error is null, runner.Error?.Message);
        Assert.Equal("5", Values(runner)[11]);
    }

    [Fact]
    public void A_pair_closing_at_zero_gives_no_rate_that_day()
    {
        var host = Usual().List("EURUSDT", "D", Daily(2, 0, 5));
        var runner = Run("plot(request.currency_rate(\"USDT\", \"EUR\"), \"x\")", host);
        Assert.Equal(Text(N, N, N, N, 0.5, 0.5, 0.5, 0.5, N, N, N, N), Values(runner));
    }

    [Fact]
    public void A_pair_written_from_then_to_is_used_as_it_is()
    {
        var host = Usual().List("USDTEUR", "D", Daily(0.5, 0.25, 0.2));
        var runner = Run($"plot(request.security(\"{Other}\", \"360\", close, currency = \"eur\"), \"x\")", host);
        Assert.Equal(CloseInEur, Values(runner));
        Assert.Equal(new[] { "USDTEUR" }, host.Asked.Distinct().ToArray());
    }

    [Fact]
    public void A_forex_pair_answers_when_the_charts_market_has_none()
    {
        var host = new Host().List(Other, "360", Sixes, OtherInfo with { Currency = "USD" }, "Binance")
            .List("FX:EURUSD", "D", Daily(2, 4, 5), venue: "OANDA");
        var runner = Run($"plot(request.security(\"{Other}\", \"360\", close, currency = currency.EUR), \"x\")", host);
        Assert.Equal(CloseInEur, Values(runner));
        Assert.Equal(new[] { "USDEUR", "EURUSD", "FX:USDEUR", "FX:EURUSD" }, host.Asked.Distinct().ToArray());
    }

    [Fact]
    public void The_charts_own_symbol_in_another_currency_is_converted_and_says_its_new_currency()
    {
        var runner = Run(
            "plot(request.security(syminfo.tickerid, \"360\", close, currency = currency.EUR), \"x\")\n" +
            "plot(request.security(syminfo.tickerid, \"D\", close, currency = currency.EUR, lookahead = barmerge.lookahead_on), \"d\")\n" +
            "c = request.security(syminfo.tickerid, \"360\", syminfo.currency, currency = currency.EUR)\n" +
            "plot(c == \"EUR\" ? 1 : 0, \"c\")", Usual());
        Assert.Equal(CloseInEur, Values(runner));
        Assert.Equal(Text(N, N, N, N, 3.5, 3.5, 3.5, 3.5, 2.75, 2.75, 2.75, 2.75), Values(runner, "d"));
        Assert.Equal(Text(1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1), Values(runner, "c"));
        // The pair is a read the host says; the chart's own symbol is not.
        var read = Assert.Single(runner.SymbolReads);
        Assert.Equal(new PineSymbolRead("EURUSDT", "Kraken", "EURUSDT"), read);
    }

    [Fact]
    public void A_lower_timeframe_is_converted_too()
    {
        var hours = Enumerable.Range(0, 72).Select(i => new PineBar(Start + i * Hour, i, i, i, i, 1)).ToList();
        var host = Usual().List(Other, "60", hours, OtherInfo, "Binance");
        var runner = Run($"plot(array.get(request.security_lower_tf(\"{Other}\", \"60\", close, currency = currency.EUR), 0), \"x\")", host);
        // Each six-hour bar's first hour, converted at that day's rate (none on the first day).
        var expected = Enumerable.Range(0, 12).Select(b => b * 6 * (b < 4 ? N : b < 8 ? 0.5 : 0.25)).ToArray();
        Assert.Equal(Text(expected), Values(runner));
    }

    [Fact]
    public void While_the_pair_is_being_looked_for_the_value_is_na_and_the_pair_is_named()
    {
        var host = Usual();
        host.Pending.Add("USDTEUR");
        var runner = Run($"plot(request.security(\"{Other}\", \"360\", close, currency = currency.EUR), \"x\")", host);
        Assert.All(Values(runner), v => Assert.Equal("na", v));
        Assert.Contains("USDTEUR", runner.MissingSymbols);

        host.Pending.Clear();
        Assert.Equal(CloseInEur, Values(Run($"plot(request.security(\"{Other}\", \"360\", close, currency = currency.EUR), \"x\")", host)));
    }

    [Fact]
    public void No_pair_anywhere_stops_the_script_and_says_what_to_do()
    {
        var host = new Host().List(Other, "360", Sixes, OtherInfo, "Binance");
        var runner = Run($"plot(request.security(\"{Other}\", \"360\", close, currency = currency.EUR), \"x\")", host, ok: false);
        Stopped("request.security asked for BINANCE:ETHUSDT in EUR. No connected venue lists a pair for USDT and EUR " +
                "to convert with. Connect a venue that has one, or leave the currency out.", runner);
    }

    [Fact]
    public void A_symbol_whose_currency_is_not_known_cannot_be_converted()
    {
        var host = Usual().List("ODDTHING", "360", Sixes, new PineSymbolInfo { TickerId = "ODDTHING", Type = "crypto" });
        var runner = Run("plot(request.security(\"ODDTHING\", \"360\", close, currency = currency.EUR), \"x\")", host, ok: false);
        Stopped("request.security asked for ODDTHING in EUR, but its own currency is not known, so it cannot be converted.", runner);
    }

    [Fact]
    public void Without_a_chart_converting_stops_the_script()
    {
        var runner = Run("plot(request.security(syminfo.tickerid, \"360\", close, currency = currency.EUR), \"x\")", null, ok: false);
        Stopped("request.security asked for values in EUR. Converting currencies reads rates from the venues, " +
                "so it works only on a chart.", runner);
    }

    [Fact]
    public void Currency_rate_gives_the_previous_days_rate_on_each_bar()
    {
        var runner = Run(
            "plot(request.currency_rate(\"USDT\", currency.EUR), \"x\")\n" +
            "plot(request.currency_rate(syminfo.currency, \"usdt\"), \"same\")", Usual());
        Assert.Equal(Text(N, N, N, N, 0.5, 0.5, 0.5, 0.5, 0.25, 0.25, 0.25, 0.25), Values(runner));
        Assert.Equal(Text(1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1), Values(runner, "same"));
    }

    [Fact]
    public void Currency_rate_with_no_pair_stops_unless_told_to_ignore_it()
    {
        var host = new Host();
        var stopped = Run("plot(request.currency_rate(\"USDT\", \"JPY\"), \"x\")", host, ok: false);
        Stopped("request.currency_rate asked for USDT to JPY. No connected venue lists a pair for USDT and JPY " +
                "to convert with. Connect a venue that has one, or leave the currency out.", stopped);

        var ignored = Run("plot(request.currency_rate(\"USDT\", \"JPY\", ignore_invalid_currency = true), \"x\")", host);
        Assert.All(Values(ignored), v => Assert.Equal("na", v));
    }

    [Fact]
    public void Currency_rate_is_na_while_the_pair_is_on_its_way()
    {
        var host = Usual();
        host.Pending.Add("USDTEUR");
        var runner = Run("plot(request.currency_rate(\"USDT\", \"EUR\"), \"x\")", host);
        Assert.All(Values(runner), v => Assert.Equal("na", v));
        Assert.Contains("USDTEUR", runner.MissingSymbols);
    }

    [Fact]
    public void Currency_rate_without_a_chart_stops_the_script()
    {
        var runner = Run("plot(request.currency_rate(\"USDT\", \"EUR\"), \"x\")", null, ok: false);
        Stopped("request.currency_rate reads rates from the venues, so it works only on a chart.", runner);
        // The same currency needs no venue.
        Assert.Equal("1", Values(Run("plot(request.currency_rate(\"EUR\", \"EUR\"), \"x\")", null))[0]);
    }
}
