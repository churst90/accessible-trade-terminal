using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.PineScript.Runtime;

namespace AccessibleTrader.Tests.PineScript.Host;

// Checking a script that reads another symbol (item 1 part 6, 2026-12-26): the trial run has no venues,
// so every request reads the chart's own bars, but it notes what each asked for, for the Check to name.
public class PineCheckOtherSymbolTests
{
    private static PineIndicatorProvider Check(string body)
    {
        var p = new PineIndicatorProvider("//@version=6\nindicator(\"Compare\")\n" + body);
        Assert.True(p.Diagnostics.Count == 0, string.Join(" | ", p.Diagnostics.Select(d => d.Message)));
        Assert.True(p.Unsupported.Count == 0, string.Join(" | ", p.Unsupported.Select(u => u.Message)));
        Assert.True(p.CanRun);
        return p;
    }

    [Fact]
    public void A_script_reading_another_symbol_before_it_plots_still_checks()
    {
        var p = Check("eth = request.security(\"BINANCE:ETHUSDT\", \"D\", close)\nplot(eth, \"ETH\")\n");
        Assert.Single(Assert.Single(p.GetIndicators()).Components);
    }

    [Fact]
    public void The_symbols_are_named_as_written_once_each_in_the_order_asked()
    {
        var p = Check(
            "f() => request.security(\"SOLUSDT\", \"60\", close)\n" +
            "a = request.security(\"BINANCE:ETHUSDT\", \"D\", close)\n" +
            "b = request.security(\"BINANCE:ETHUSDT\", \"W\", close)\n" +
            "c = request.security_lower_tf(\"KRAKEN:XBTUSD\", \"1\", close)\n" +
            "plot(a + b + f() + array.size(c), \"x\")\n");
        Assert.Equal(new[] { "BINANCE:ETHUSDT", "KRAKEN:XBTUSD", "SOLUSDT" }, p.OtherSymbols);
        Assert.Empty(p.Conversions);
    }

    [Fact]
    public void The_charts_own_symbol_and_timeframe_requests_are_not_named()
    {
        var p = Check(
            "a = request.security(syminfo.tickerid, \"D\", close)\n" +
            "b = request.security(ticker.new(syminfo.prefix, syminfo.ticker), \"D\", close)\n" +
            "c = request.security(ticker.heikinashi(syminfo.tickerid), \"60\", close)\n" +
            "d = request.security(\"\", \"W\", close)\n" +
            "e = request.security(ticker.new(\"BINANCE\", syminfo.ticker), \"D\", close)\n" +
            "plot(a + b + c + d + e, \"x\")\n");
        Assert.True(p.OtherSymbols.Count == 0, "[" + string.Join("|", p.OtherSymbols) + "]");
        Assert.Empty(p.Conversions);
    }

    [Fact]
    public void Conversions_name_the_currency_converted_from_when_the_quote_is_known()
    {
        var p = Check(
            "a = request.security(\"BINANCE:ETHUSDT\", \"D\", close, currency = currency.EUR)\n" +
            "b = request.security(\"BINANCE:BTCUSDT\", \"D\", close, currency = currency.USDT)\n" +
            "c = request.security(syminfo.tickerid, \"D\", close, currency = currency.GBP)\n" +
            "d = request.security(\"BINANCE:SOLUSDT\", \"D\", close, currency = currency.NONE)\n" +
            "e = request.security(\"BINANCE:ETHUSDT\", \"W\", close, currency = currency.EUR)\n" +
            "plot(a + b + c + d + e, \"x\")\n");
        Assert.Equal(new[] { new PineCurrencyNeed("USDT", "EUR"), new PineCurrencyNeed(null, "GBP") }, p.Conversions);
        Assert.Equal(new[] { "BINANCE:ETHUSDT", "BINANCE:BTCUSDT", "BINANCE:SOLUSDT" }, p.OtherSymbols);
    }

    [Fact]
    public void A_currency_rate_is_noted_and_the_trial_run_goes_on_to_later_requests()
    {
        var p = Check(
            "r = request.currency_rate(\"usd\", \"EUR\")\n" +
            "same = request.currency_rate(\"EUR\", \"EUR\")\n" +
            "a = request.security(\"BINANCE:ETHUSDT\", \"D\", close)\n" +
            "plot(r * same + a, \"x\")\n");
        Assert.Equal(new[] { new PineCurrencyNeed("USD", "EUR") }, p.Conversions);
        Assert.Equal(new[] { "BINANCE:ETHUSDT" }, p.OtherSymbols);
    }
}
