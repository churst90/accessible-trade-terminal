using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Tests.PineScript.Host;

// strategy(currency=) is read but not converted: a Pine tab backtest says so when the chart's currency
// is known and differs. The backtest knows the chart's symbol, so syminfo and account_currency read it.
public class PineStrategyCurrencyTests
{
    private static string Script(string currencyArgument) => $$"""
        //@version=6
        strategy("Every ten"{{currencyArgument}}, initial_capital = 10000, default_qty_type = strategy.fixed, default_qty_value = 1)
        if bar_index % 10 == 0
            strategy.entry("L", strategy.long)
        if bar_index % 10 == 5
            strategy.close("L")
        """;

    private static List<Ohlcv> Rising(int count) => Enumerable.Range(0, count)
        .Select(i => new Ohlcv(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddHours(i), 100 + i, 101.25 + i, 99.5 + i, 100.5 + i, 10))
        .ToList();

    private const string UsdNote =
        "The script asks for results in USD. The chart is priced in USDT, so results are in USDT. They are not converted.";

    [Theory]
    [InlineData(", currency = currency.USD", "USD")]
    [InlineData(", currency = currency.EUR", "EUR")]
    [InlineData(", currency = \"usd\"", "USD")]
    [InlineData(", currency = currency.NONE", null)]
    [InlineData("", null)]
    public void The_declaration_reads_the_currency_asked_for(string argument, string? expected)
    {
        var read = PineStrategyDeclaration.Read(Script(argument), 0.01);
        Assert.Empty(read.Refusals);
        Assert.Equal(expected, read.Currency);
    }

    [Fact]
    public void A_backtest_on_a_chart_in_another_currency_says_its_results_are_not_converted()
    {
        var outcome = PineStrategyBacktest.Run(Script(", currency = currency.USD"), Rising(60), "1h",
            FillRules.TradingView, symbol: "BTCUSDT");
        Assert.True(outcome.Ok, outcome.Message + string.Join("; ", outcome.Problems));
        Assert.Contains(UsdNote, outcome.Report!.Notes);
        // Notes are not spoken, so the spoken sentence counts them.
        Assert.EndsWith(" 1 note.", outcome.Message);
        // The run itself is unchanged: the note is not a refusal.
        Assert.Equal(6, outcome.Report.Metrics.TotalSignals);
        Assert.Equal(30, outcome.Report.Metrics.TotalPnL, 6);
    }

    // Two notes about the run (a skipped entry and the currency) are counted as two.
    [Fact]
    public void Two_notes_are_counted_in_the_spoken_sentence()
    {
        string source = Script(", currency = currency.USD").Replace("default_qty_value = 1", "default_qty_value = 0");
        var outcome = PineStrategyBacktest.Run(source, Rising(60), "1h", FillRules.TradingView, symbol: "BTCUSDT");
        Assert.True(outcome.Ok, outcome.Message + string.Join("; ", outcome.Problems));
        Assert.Contains(UsdNote, outcome.Report!.Notes);
        Assert.Equal(3, outcome.Report.Notes.Count);    // with the live-orders note, which is not counted
        Assert.EndsWith(" 2 notes.", outcome.Message);
    }

    [Theory]
    [InlineData(", currency = currency.USD", "BTCUSD")]     // the chart's own currency
    [InlineData(", currency = \"usdt\"", "BTCUSDT")]       // a string, in lower case
    [InlineData(", currency = currency.NONE", "BTCUSDT")]   // TradingView's default: the chart's currency
    [InlineData("", "BTCUSDT")]
    [InlineData(", currency = currency.USD", "AAPL")]       // a stock: the terminal knows no currency for it
    [InlineData(", currency = currency.USD", null)]         // no chart symbol given
    public void No_note_when_the_currencies_match_or_the_charts_is_not_known(string argument, string? symbol)
    {
        var outcome = PineStrategyBacktest.Run(Script(argument), Rising(60), "1h", FillRules.TradingView, symbol: symbol);
        Assert.True(outcome.Ok, outcome.Message + string.Join("; ", outcome.Problems));
        Assert.DoesNotContain(outcome.Report!.Notes, n => n.Contains("converted", StringComparison.Ordinal));
        Assert.DoesNotContain("note", outcome.Message);
    }

    // The chart's symbol reaches the script: syminfo.currency and strategy.account_currency read the
    // chart's quote, as on the chart itself (they were na in a Pine tab backtest before).
    [Theory]
    [InlineData("BTCUSDT", 6)]
    [InlineData(null, 0)]
    public void A_backtest_knows_the_charts_symbol(string? symbol, int trades)
    {
        const string source = """
            //@version=6
            strategy("Currency", initial_capital = 10000, default_qty_type = strategy.fixed, default_qty_value = 1)
            known = syminfo.currency == "USDT" and strategy.account_currency == "USDT" and syminfo.tickerid == "BTCUSDT"
            if known and bar_index % 10 == 0
                strategy.entry("L", strategy.long)
            if bar_index % 10 == 5
                strategy.close("L")
            """;
        var outcome = PineStrategyBacktest.Run(source, Rising(60), "1h", FillRules.TradingView, symbol: symbol);
        Assert.True(outcome.Ok, outcome.Message + string.Join("; ", outcome.Problems));
        Assert.Equal(trades, outcome.Report!.Metrics.TotalSignals);
    }

    // A request for the chart's own symbol by name runs in a backtest now that the symbol is known.
    [Fact]
    public void A_request_naming_the_charts_symbol_runs_in_a_backtest()
    {
        const string source = """
            //@version=6
            strategy("Daily", initial_capital = 10000, default_qty_type = strategy.fixed, default_qty_value = 1)
            d = request.security("BTCUSDT", "D", close)
            if not na(d) and bar_index % 10 == 0
                strategy.entry("L", strategy.long)
            if bar_index % 10 == 5
                strategy.close("L")
            """;
        var outcome = PineStrategyBacktest.Run(source, Rising(60), "1h", FillRules.TradingView, symbol: "BTCUSDT");
        Assert.True(outcome.Ok, outcome.Message + string.Join("; ", outcome.Problems));
        Assert.True(outcome.Report!.Metrics.TotalSignals > 0);
    }
}
