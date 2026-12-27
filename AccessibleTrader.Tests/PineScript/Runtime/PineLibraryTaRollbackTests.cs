using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

// Every stateful ta built-in, fed live forming updates on several new bars, must end with the same
// plots as a plain history run over the confirmed bars: state advances once per bar, never per update.
public class PineLibraryTaRollbackTests
{
    private const string Script = @"//@version=6
indicator(""ta rollback"")
src = bar_index % 29 == 5 ? na : close
plot(ta.alma(src, 9, 0.85, 6), ""alma"")
plot(ta.atr(5), ""atr"")
plot(ta.barssince(close > open), ""barssince"")
[bm, bu, bl] = ta.bb(src, 10, 2)
plot(bu, ""bb up"")
plot(ta.bbw(src, 10, 2), ""bbw"")
plot(ta.cci(src, 10), ""cci"")
plot(ta.change(src, 2), ""change"")
plot(ta.cmo(src, 9), ""cmo"")
plot(ta.cog(src, 10), ""cog"")
plot(ta.correlation(src, volume, 10), ""correlation"")
plot(ta.cross(close, open) ? 1 : 0, ""cross"")
plot(ta.crossover(close, ta.sma(close, 5)) ? 1 : 0, ""crossover"")
plot(ta.crossunder(close, ta.sma(close, 5)) ? 1 : 0, ""crossunder"")
plot(ta.cum(src), ""cum"")
plot(ta.dev(src, 10), ""dev"")
[dp, dm, adx] = ta.dmi(7, 7)
plot(adx, ""adx"")
plot(ta.ema(src, 7), ""ema"")
plot(ta.falling(close, 3) ? 1 : 0, ""falling"")
plot(ta.highest(src, 9), ""highest"")
plot(ta.highestbars(high, 9), ""highestbars"")
plot(ta.hma(src, 9), ""hma"")
[km, ku, kl] = ta.kc(close, 10, 1.5)
plot(ku, ""kc up"")
plot(ta.kcw(close, 10, 1.5), ""kcw"")
plot(ta.linreg(src, 10, 0), ""linreg"")
plot(ta.lowest(src, 9), ""lowest"")
plot(ta.lowestbars(low, 9), ""lowestbars"")
[ml, ms, mh] = ta.macd(src, 6, 13, 5)
plot(mh, ""macd hist"")
plot(ta.max(close), ""max"")
plot(ta.median(src, 9), ""median"")
plot(ta.mfi(hlc3, 9), ""mfi"")
plot(ta.min(close), ""min"")
plot(ta.mode(math.round(close), 9), ""mode"")
plot(ta.mom(src, 4), ""mom"")
plot(ta.percentile_linear_interpolation(src, 10, 30), ""pli"")
plot(ta.percentile_nearest_rank(src, 10, 30), ""pnr"")
plot(ta.percentrank(src, 10), ""percentrank"")
plot(ta.pivothigh(high, 3, 2), ""pivothigh"")
plot(ta.pivotlow(low, 3, 2), ""pivotlow"")
plot(ta.range(src, 9), ""range"")
plot(ta.rci(src, 9), ""rci"")
plot(ta.rising(close, 3) ? 1 : 0, ""rising"")
plot(ta.rma(src, 7), ""rma"")
plot(ta.roc(src, 4), ""roc"")
plot(ta.rsi(src, 7), ""rsi"")
plot(ta.sar(0.02, 0.02, 0.2), ""sar"")
plot(ta.sma(src, 7), ""sma"")
plot(ta.stdev(src, 9), ""stdev"")
plot(ta.stoch(close, high, low, 9), ""stoch"")
[st, sd] = ta.supertrend(2, 7)
plot(st, ""supertrend"")
plot(ta.swma(src), ""swma"")
plot(ta.tr(true), ""tr fn"")
plot(ta.tsi(src, 5, 9), ""tsi"")
plot(ta.valuewhen(close > open, close, 1), ""valuewhen"")
plot(ta.variance(src, 9), ""variance"")
plot(ta.vwma(src, 9), ""vwma"")
plot(ta.wma(src, 9), ""wma"")
plot(ta.wpr(9), ""wpr"")
plot(ta.accdist, ""accdist"")
plot(ta.iii, ""iii"")
plot(ta.nvi, ""nvi"")
plot(ta.obv, ""obv"")
plot(ta.pvi, ""pvi"")
plot(ta.pvt, ""pvt"")
plot(ta.tr, ""tr"")
plot(ta.wad, ""wad"")
plot(ta.wvad, ""wvad"")";

    private static List<PineBar> WavyBars(int count)
    {
        var bars = new List<PineBar>();
        long start = 1_700_000_000_000;
        for (int i = 0; i < count; i++)
        {
            double mid = 150 + 20 * Math.Sin(i / 6.0) + 7 * Math.Sin(i / 1.7);
            double open = mid + 3 * Math.Sin(i * 1.3);
            double close = mid - 3 * Math.Sin(i * 0.9);
            double high = Math.Max(open, close) + 1 + Math.Abs(Math.Sin(i));
            double low = Math.Min(open, close) - 1 - Math.Abs(Math.Cos(i));
            bars.Add(new PineBar(start + i * 240_000L, open, high, low, close, 1000 + 400 * Math.Abs(Math.Sin(i * 0.7))));
        }
        return bars;
    }

    [Fact]
    public void EveryTaBuiltinRollsBackFormingUpdates()
    {
        var all = WavyBars(140);
        var history = all.Take(120).ToList();
        var random = new Random(9191);
        // 66 plots, two over TradingView's limit: this checks the rollback, not the limit.
        var options = PineRuntimeTestSupport.Untimed with { MaxPlotCount = 100 };
        var live = PineRuntimeTestSupport.CreateRunner(Script, options);
        live.RunHistory(history);
        Assert.Null(live.Error);
        foreach (var confirmed in all.Skip(120))
        {
            for (int i = 0; i < 4; i++)
            {
                double c = 130 + random.NextDouble() * 40;
                double o = 130 + random.NextDouble() * 40;
                live.UpdateForming(new PineBar(confirmed.Time, o, Math.Max(o, c) + 3, Math.Min(o, c) - 3, c,
                    500 + random.NextDouble() * 2000));
            }
            live.CloseBar(confirmed);
        }
        Assert.Null(live.Error);

        var reference = PineRuntimeTestSupport.Run(Script, options: options, barList: all);
        Assert.Null(reference.Error);
        Assert.Equal(66, reference.Plots.Count);
        var failures = new List<string>();
        foreach (var expected in reference.Plots)
        {
            var actual = live.Plots.First(p => p.Title == expected.Title);
            Assert.Equal(expected.Values.Count, actual.Values.Count);
            int nonNa = expected.Values.Count(v => !double.IsNaN(v));
            int floor = expected.Title.StartsWith("pivot", StringComparison.Ordinal) ? 5 : 40;
            if (nonNa < floor) failures.Add($"{expected.Title}: only {nonNa} values, under {floor} (vacuous)");
            for (int b = 0; b < expected.Values.Count; b++)
            {
                double e = expected.Values[b], a = actual.Values[b];
                bool same = double.IsNaN(e) ? double.IsNaN(a)
                    : !double.IsNaN(a) && Math.Abs(e - a) <= 1e-9 * Math.Max(1, Math.Abs(e));
                if (!same) { failures.Add($"{expected.Title} bar {b}: {e} vs {a}"); break; }
            }
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }
}
