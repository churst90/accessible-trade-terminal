using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;

namespace AccessibleTrader.Tests.PineScript.Host;

// What a chart tells a Pine script about its symbol. Until 2026-12-26 syminfo.currency was na on every
// chart, so request.security(..., currency = syminfo.currency) stopped the script as a conversion.
public class PineChartSymbolInfoTests
{
    private sealed class Paths : IPlatformPathService
    {
        public Paths(string root) { AppDataDirectory = root; CacheDirectory = root; }
        public string AppDataDirectory { get; }
        public string CacheDirectory { get; }
    }

    private static double[] Run(string body, string symbol)
    {
        var bus = new SpyEventBus();
        var library = new PineScriptLibrary(
            new PineScriptStore(new Paths(TestTemp.NewDir("att-pine-syminfo-"))), new RuntimeIndicatorRegistry(), bus);
        var entry = library.Add("//@version=6\nindicator(\"t\")\n" + body).Entry!;
        var start = new DateTime(2026, 3, 12, 0, 0, 0, DateTimeKind.Utc);
        var bars = Enumerable.Range(0, 4).Select(i => new Ohlcv(start.AddHours(i), 100 + i, 102 + i, 99 + i, 101 + i, 10)).ToArray();
        var buffer = new IndicatorResultBuffer(new Dictionary<string, double[]>(), bars.Length);
        entry.Provider!.Calculate(entry.Code, bars.AsSpan(), new Dictionary<string, object>
        {
            ["__symbol"] = symbol, ["__timeframe"] = "1h", ["__provider"] = "MEXC", ["__market"] = "crypto",
        }, buffer);
        Assert.DoesNotContain(bus.Log.OfType<FeedbackRequestEvent>(), e => e.Type == FeedbackType.Error);
        string part = entry.Provider.GetIndicators().Single().Components.Single(c => c.DisplayName == "x").Name;
        return buffer.GetResults()[part];
    }

    [Theory]
    [InlineData("BTC_USDT")]
    [InlineData("BTCUSDT")]
    [InlineData("BTC/USDT")]
    public void ACryptoPairsQuoteIsItsCurrencyAndItsBaseItsBaseCurrency(string symbol)
    {
        Assert.Equal(1, Run("plot(syminfo.currency == \"USDT\" and syminfo.basecurrency == \"BTC\" ? 1 : 0, \"x\")", symbol)[^1]);
    }

    [Fact]
    public void ARequestInTheChartsOwnCurrencyRuns()
    {
        Assert.Equal(104, Run("plot(request.security(syminfo.tickerid, \"60\", close, currency = syminfo.currency), \"x\")", "BTC_USDT")[^1]);
    }

    [Fact]
    public void ASymbolWithNoRecognisedQuoteHasNoCurrency()
    {
        Assert.Equal(1, Run("plot(na(syminfo.currency) or syminfo.currency == \"\" ? 1 : 0, \"x\")", "AAPL")[^1]);
    }
}
