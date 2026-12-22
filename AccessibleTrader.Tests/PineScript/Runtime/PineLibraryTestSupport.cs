using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

internal static class PineLibraryTestSupport
{
    public static List<PineBar> Bars(params double[] closes)
    {
        var bars = new List<PineBar>();
        long start = 1_700_000_000_000;
        for (int i = 0; i < closes.Length; i++)
        {
            double close = closes[i];
            bars.Add(new PineBar(start + i * 240_000L, close, close + 1, close - 1, close, 100));
        }
        return bars;
    }

    public static List<PineBar> Ohlc(params (double Open, double High, double Low, double Close, double Volume)[] rows)
    {
        var bars = new List<PineBar>();
        long start = 1_700_000_000_000;
        for (int i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            bars.Add(new PineBar(start + i * 240_000L, row.Open, row.High, row.Low, row.Close, row.Volume));
        }
        return bars;
    }

    public static double[] Plot(string source, string title, IReadOnlyList<PineBar> bars,
        PineRuntimeOptions? options = null)
    {
        var runner = PineRuntimeTestSupport.Run(source, barList: bars, options: options);
        Assert.Null(runner.Error);
        return PineRuntimeTestSupport.Plot(runner, title).ToArray();
    }

    public static void AssertSeries(double[] expected, double[] actual, double tolerance = 1e-9)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (int i = 0; i < expected.Length; i++)
        {
            double e = expected[i], a = actual[i];
            if (double.IsNaN(e) || double.IsNaN(a))
            {
                Assert.True(double.IsNaN(e) && double.IsNaN(a),
                    $"bar {i}: expected {(double.IsNaN(e) ? "na" : e.ToString("R", System.Globalization.CultureInfo.InvariantCulture))}, got {(double.IsNaN(a) ? "na" : a.ToString("R", System.Globalization.CultureInfo.InvariantCulture))}");
                continue;
            }
            double allowed = tolerance * Math.Max(1.0, Math.Max(Math.Abs(e), Math.Abs(a)));
            Assert.True(Math.Abs(e - a) <= allowed, $"bar {i}: expected {e:R}, got {a:R}");
        }
    }

    public static double[] Values(params double[] values) => values;
}
