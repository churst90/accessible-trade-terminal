using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineSymbolInfoTests
{
    [Fact]
    public void SymbolInfoReadsGivenFieldsAndMissingFieldsAreNaOrEmptyAndListedOnce()
    {
        const string source = """
//@version=6
indicator("sym")
plot(syminfo.mintick, "mintick")
plot(syminfo.pointvalue, "point")
plot(syminfo.prefix == "BATS" ? 1 : 0, "prefixEq")
plot(syminfo.ticker == "AEP" ? 1 : 0, "tickerEq")
plot(syminfo.type == "stock" ? 1 : 0, "typeEq")
plot(syminfo.currency == "USD" ? 1 : 0, "curEq")
plot(syminfo.timezone == "America/New_York" ? 1 : 0, "tzEq")
plot(syminfo.tickerid == "BATS:AEP" ? 1 : 0, "idEq")
plot(syminfo.description == "American Electric" ? 1 : 0, "descEq")
plot(syminfo.session == "regular" ? 1 : 0, "sessEq")
plot(syminfo.basecurrency == "USD" ? 1 : 0, "baseEq")
plot(syminfo.pricescale, "scale")
plot(syminfo.minmove, "minmove")
plot(syminfo.mincontract, "mincontract")
plot(syminfo.country == "US" ? 1 : 0, "country")
plot(syminfo.current_contract == "ES" ? 1 : 0, "contract")
plot(syminfo.employees, "employees")
plot(syminfo.expiration_date, "expiry")
plot(syminfo.industry == "Utilities" ? 1 : 0, "industry")
plot(syminfo.isin == "US000" ? 1 : 0, "isin")
plot(syminfo.root == "AEP" ? 1 : 0, "root")
plot(syminfo.sector == "Energy" ? 1 : 0, "sector")
plot(syminfo.shareholders, "shareholders")
plot(syminfo.shares_outstanding_float, "float")
plot(syminfo.shares_outstanding_total, "total")
plot(syminfo.recommendations_buy, "recBuy")
plot(syminfo.recommendations_buy_strong, "recStrong")
plot(syminfo.recommendations_date, "recDate")
plot(syminfo.recommendations_hold, "recHold")
plot(syminfo.recommendations_sell, "recSell")
plot(syminfo.recommendations_sell_strong, "recSellStrong")
plot(syminfo.recommendations_total, "recTotal")
plot(syminfo.target_price_average, "tpAvg")
plot(syminfo.target_price_date, "tpDate")
plot(syminfo.target_price_estimates, "tpEst")
plot(syminfo.target_price_high, "tpHigh")
plot(syminfo.target_price_low, "tpLow")
plot(syminfo.target_price_median, "tpMed")
plot(syminfo.volumetype == "shares" ? 1 : 0, "voltype")
plot(str.length(syminfo.main_tickerid), "mainLen")
plot(syminfo.tickerid + "" != "" ? 1 : 0, "present")
""";
        var info = new PineSymbolInfo
        {
            TickerId = "BATS:AEP", MainTickerId = "BATS:AEP", Prefix = "BATS", Ticker = "AEP",
            Description = "American Electric", Type = "stock", Currency = "USD", BaseCurrency = "USD",
            Timezone = "America/New_York", Session = "regular", Mintick = 0.01, PointValue = 1,
            Mincontract = 1, Minmove = 0.01, Pricescale = 100, Country = "US", CurrentContract = "ES",
            Employees = 8000, ExpirationDate = 20260101, Industry = "Utilities", Isin = "US000",
            Root = "AEP", Sector = "Energy", Shareholders = 1000, SharesOutstandingFloat = 10,
            SharesOutstandingTotal = 20, RecommendationsBuy = 1, RecommendationsBuyStrong = 2,
            RecommendationsDate = 3, RecommendationsHold = 4, RecommendationsSell = 5,
            RecommendationsSellStrong = 6, RecommendationsTotal = 21, TargetPriceAverage = 100,
            TargetPriceDate = 4, TargetPriceEstimates = 5, TargetPriceHigh = 120,
            TargetPriceLow = 80, TargetPriceMedian = 100, VolumeType = "shares",
        };
        var runner = PineRuntimeTestSupport.Run(source, 1, options: new PineRuntimeOptions { SymbolInfo = info });
        Assert.Null(runner.Error);
        Assert.Equal(0.01, PineRuntimeTestSupport.Plot(runner, "mintick")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "point")[0]);
        Assert.Equal(100.0, PineRuntimeTestSupport.Plot(runner, "scale")[0]);
        Assert.Equal(0.01, PineRuntimeTestSupport.Plot(runner, "minmove")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "mincontract")[0]);
        Assert.Equal(8000.0, PineRuntimeTestSupport.Plot(runner, "employees")[0]);
        Assert.Equal(20260101.0, PineRuntimeTestSupport.Plot(runner, "expiry")[0]);
        Assert.Equal(1000.0, PineRuntimeTestSupport.Plot(runner, "shareholders")[0]);
        Assert.Equal(10.0, PineRuntimeTestSupport.Plot(runner, "float")[0]);
        Assert.Equal(20.0, PineRuntimeTestSupport.Plot(runner, "total")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "recBuy")[0]);
        Assert.Equal(21.0, PineRuntimeTestSupport.Plot(runner, "recTotal")[0]);
        Assert.Equal(100.0, PineRuntimeTestSupport.Plot(runner, "tpAvg")[0]);
        Assert.Equal(120.0, PineRuntimeTestSupport.Plot(runner, "tpHigh")[0]);
        foreach (string title in new[]
                 {
                     "prefixEq", "tickerEq", "typeEq", "curEq", "tzEq", "idEq", "descEq", "sessEq",
                     "baseEq", "country", "contract", "industry", "isin", "root", "sector", "voltype",
                     "mainLen", "present"
                 })
        {
            if (title == "mainLen") continue;
            Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, title)[0]);
        }
        Assert.Equal(8.0, PineRuntimeTestSupport.Plot(runner, "mainLen")[0]);

        const string missing = """
//@version=6
indicator("missing")
plot(syminfo.mintick, "mintick")
plot(na(syminfo.mintick) ? 1 : 0, "isna")
""";
        var missingRunner = PineRuntimeTestSupport.Run(missing, 3);
        Assert.Null(missingRunner.Error);
        Assert.True(double.IsNaN(PineRuntimeTestSupport.Plot(missingRunner, "mintick")[0]));
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(missingRunner, "isna")[0]);
        Assert.Single(missingRunner.MissingSymbolInfo);
        Assert.Equal("syminfo.mintick", missingRunner.MissingSymbolInfo[0]);
    }

    [Fact]
    public void Mintick_reads_the_given_tick_size_when_the_symbol_has_none()
    {
        // The app and StrategyLab give the tick size as MinTick and leave the symbol's empty.
        // syminfo.mintick read only the symbol's, so it was na and "x / syminfo.mintick" was na.
        const string source = """
//@version=6
indicator("tick")
plot(syminfo.mintick, "mintick")
""";
        var runner = PineRuntimeTestSupport.Run(source, 1, options: new PineRuntimeOptions { MinTick = 0.25 });
        Assert.Null(runner.Error);
        Assert.Equal(0.25, PineRuntimeTestSupport.Plot(runner, "mintick")[0]);
        Assert.Empty(runner.MissingSymbolInfo);

        var both = PineRuntimeTestSupport.Run(source, 1, options: new PineRuntimeOptions
        {
            MinTick = 0.25, SymbolInfo = new PineSymbolInfo { Mintick = 0.5 },
        });
        Assert.Equal(0.25, PineRuntimeTestSupport.Plot(both, "mintick")[0]);
    }

    [Fact]
    public void InputsAndChartValuesUseDefaultsAndGivenOptions()
    {
        const string source = """
//@version=6
indicator("inputs and chart")
plot(input.int(7), "i")
plot(input.int(defval = 8, title = "x"), "i2")
plot(input.float(1.5), "f")
plot(input.bool(false) ? 1 : 0, "b")
plot(input.string("s") == "s" ? 1 : 0, "s")
plot(input.source(close), "src")
enum Choice
    first
    second
plot(input.enum(Choice.first) == Choice.first ? 1 : 0, "e")
plot(input.color(color.red) == color.red ? 1 : 0, "col")
plot(input.price(100.0), "price")
plot(input.session("regular") == "regular" ? 1 : 0, "sess")
plot(input.symbol("BATS:AEP") == "BATS:AEP" ? 1 : 0, "sym")
plot(input.text_area("ta") == "ta" ? 1 : 0, "text")
plot(input.time(0, "t"), "time")
plot(input.timeframe("60", "tf") == "60" ? 1 : 0, "tf")
plot(chart.bg_color == color.red ? 1 : 0, "bg")
plot(chart.fg_color == color.blue ? 1 : 0, "fg")
plot(chart.is_standard ? 1 : 0, "std")
plot(chart.is_heikinashi ? 1 : 0, "ha")
plot(chart.is_renko ? 1 : 0, "renko")
plot(chart.is_kagi ? 1 : 0, "kagi")
plot(chart.is_linebreak ? 1 : 0, "lb")
plot(chart.is_pnf ? 1 : 0, "pnf")
plot(chart.is_range ? 1 : 0, "range")
plot(na(chart.left_visible_bar_time) ? 0 : chart.left_visible_bar_time, "left")
plot(na(chart.right_visible_bar_time) ? 0 : chart.right_visible_bar_time, "right")
""";
        var options = new PineRuntimeOptions
        {
            Chart = new PineChartOptions
            {
                BackgroundColor = 0xFFF23645, ForegroundColor = 0xFF2962FF,
                IsStandard = true, IsHeikinAshi = false, IsRenko = false, IsKagi = false,
                IsLineBreak = false, IsPointAndFigure = false, IsRange = false,
                LeftVisibleBarTime = 11, RightVisibleBarTime = 22,
            }
        };
        var runner = PineRuntimeTestSupport.Run(source, 1, options: options);
        Assert.Null(runner.Error);
        Assert.Equal(7.0, PineRuntimeTestSupport.Plot(runner, "i")[0]);
        Assert.Equal(8.0, PineRuntimeTestSupport.Plot(runner, "i2")[0]);
        Assert.Equal(1.5, PineRuntimeTestSupport.Plot(runner, "f")[0]);
        Assert.Equal(0.0, PineRuntimeTestSupport.Plot(runner, "b")[0]);
        Assert.Equal(100.0, PineRuntimeTestSupport.Plot(runner, "src")[0]);
        Assert.Equal(100.0, PineRuntimeTestSupport.Plot(runner, "price")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "bg")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "fg")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "std")[0]);
        Assert.Equal(11.0, PineRuntimeTestSupport.Plot(runner, "left")[0]);
        Assert.Equal(22.0, PineRuntimeTestSupport.Plot(runner, "right")[0]);
    }

    [Fact]
    public void CurrencyConstantsHoldTheirCodeStrings()
    {
        const string source = """
//@version=6
indicator("currencies")
plot(currency.AED == "AED" and currency.ARS == "ARS" and currency.AUD == "AUD" and currency.BDT == "BDT" and currency.BHD == "BHD" and currency.BRL == "BRL" and currency.BTC == "BTC" and currency.CAD == "CAD" and currency.CHF == "CHF" and currency.CLP == "CLP" and currency.CNY == "CNY" and currency.COP == "COP" and currency.CZK == "CZK" and currency.DKK == "DKK" and currency.EGP == "EGP" and currency.ETH == "ETH" and currency.EUR == "EUR" and currency.GBP == "GBP" and currency.HKD == "HKD" and currency.HUF == "HUF" and currency.IDR == "IDR" and currency.ILS == "ILS" and currency.INR == "INR" and currency.ISK == "ISK" and currency.JPY == "JPY" and currency.KES == "KES" and currency.KRW == "KRW" and currency.KWD == "KWD" and currency.LKR == "LKR" and currency.MAD == "MAD" and currency.MXN == "MXN" and currency.MYR == "MYR" and currency.NGN == "NGN" and currency.NOK == "NOK" and currency.NONE == "NONE" and currency.NZD == "NZD" and currency.PEN == "PEN" and currency.PHP == "PHP" and currency.PKR == "PKR" and currency.PLN == "PLN" and currency.QAR == "QAR" and currency.RON == "RON" and currency.RSD == "RSD" and currency.RUB == "RUB" and currency.SAR == "SAR" and currency.SEK == "SEK" and currency.SGD == "SGD" and currency.THB == "THB" and currency.TND == "TND" and currency.TRY == "TRY" and currency.TWD == "TWD" and currency.USD == "USD" and currency.USDT == "USDT" and currency.VES == "VES" and currency.VND == "VND" and currency.ZAR == "ZAR" ? 1 : 0, "ok")
""";
        var runner = PineRuntimeTestSupport.Run(source, 1);
        Assert.Null(runner.Error);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "ok")[0]);
    }
}
