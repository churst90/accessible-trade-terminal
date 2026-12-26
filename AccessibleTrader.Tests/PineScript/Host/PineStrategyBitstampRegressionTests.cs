using System.Globalization;
using AccessibleTrader.StrategyLab;
using AccessibleTrader.StrategyLab.PineBank;
using AccessibleTrader.Sdk.Models;
using Newtonsoft.Json;
using Xunit;

namespace AccessibleTrader.Tests;

/// <summary>
/// A regression guard for the Pine strategy runtime under TradingView fill rules: each conformance
/// script is run on a committed snapshot and its closed trades must equal the committed list (our own
/// run's output, expected-closed-trades-bitstamp.csv in each script folder). Where a folder has
/// expected-plots-bitstamp.csv (06 on, the strategy statistics and sizes), its plotted values at every
/// 50th bar and the last must equal it too.
///
/// The bars are BITSTAMP'S OWN public 4h BTC/USD candles (bitstamp-btcusd-4h.csv, fetched 2026-12-25,
/// 2024-01-01 to 2026-12-25 04:00, the still-forming last bar dropped). They are not TradingView's bars:
/// five bars differ from the ones TradingView showed (2024-01-14 00:00 low, 2024-03-09 00:00 low,
/// 2025-02-21 00:00 close, 2025-02-21 04:00 open, and the forming 2026-12-25 08:00 bar, which is not in
/// the snapshot). On these bars, every closed trade of scripts 01 to 05 equals TradingView's own trade
/// list as checked on 2026-12-25 (script 03 trade 263, a same-bar trail exit once a tick apart, agrees
/// since the float-tick trail rule). TradingView's numbers are not in the repository. Open end-of-data trades are left out because they move with the last bar.
/// Scripts 06 to 16 were added 2026-12-26 and checked on TradingView's own bars; each folder's
/// comparison.txt says what agreed, and where Bitstamp's bars make them differ.
///
/// If a trade changes, the fill model, the sizing or the script runtime changed behaviour. Check it
/// against TradingView before regenerating the lists.
/// </summary>
public class PineStrategyBitstampRegressionTests
{
    private static string Folder()
    {
        string inOutput = Path.Combine(AppContext.BaseDirectory, "Fixtures", "PineStrategyConformance");
        return Directory.Exists(inOutput)
            ? inOutput
            : Path.Combine(RepoPaths.RepoRoot(), "AccessibleTrader.Tests", "Fixtures", "PineStrategyConformance");
    }

    public static TheoryData<string> Scripts()
    {
        var data = new TheoryData<string>();
        foreach (string dir in Directory.GetDirectories(Folder()).OrderBy(d => d, StringComparer.Ordinal))
            data.Add(Path.GetFileName(dir));
        return data;
    }

    private static string WriteSnapshot()
    {
        var bars = new List<Ohlcv>();
        foreach (string line in File.ReadLines(Path.Combine(Folder(), "bitstamp-btcusd-4h.csv")).Skip(1))
        {
            if (line.Length == 0) continue;
            string[] p = line.Split(',');
            bars.Add(new Ohlcv
            {
                Date = DateTime.Parse(p[0], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal),
                Open = double.Parse(p[1], CultureInfo.InvariantCulture),
                High = double.Parse(p[2], CultureInfo.InvariantCulture),
                Low = double.Parse(p[3], CultureInfo.InvariantCulture),
                Close = double.Parse(p[4], CultureInfo.InvariantCulture),
                Volume = double.Parse(p[5], CultureInfo.InvariantCulture),
            });
        }
        var snapshot = new SnapshotFile
        {
            Provider = "Bitstamp", Symbol = "BTCUSD", Timeframe = "4h",
            BarCount = bars.Count, FirstDate = bars[0].Date, LastDate = bars[^1].Date, Bars = bars,
        };
        string path = Path.Combine(TestTemp.NewDir("att-bitstamp-conf-"), "snapshot.json");
        File.WriteAllText(path, JsonConvert.SerializeObject(snapshot));
        return path;
    }

    [Fact]
    public void The_snapshot_is_the_expected_size()
    {
        Assert.Equal(6536, File.ReadLines(Path.Combine(Folder(), "bitstamp-btcusd-4h.csv")).Count() - 1);
    }

    private static List<string> NamesWithPlots() =>
        Directory.GetDirectories(Folder()).OrderBy(d => d, StringComparer.Ordinal)
            .Where(dir => File.Exists(Path.Combine(dir, "expected-plots-bitstamp.csv")))
            .Select(dir => Path.GetFileName(dir)).ToList();

    public static TheoryData<string> ScriptsWithPlots()
    {
        var data = new TheoryData<string>();
        foreach (string name in NamesWithPlots()) data.Add(name);
        return data;
    }

    private static int Run(string name, StringWriter output, string? plotsPath = null)
    {
        var args = new List<string>
        {
            "--script", Path.Combine(Folder(), name, "script.pine"),
            "--snapshot", WriteSnapshot(), "--rules", "tradingview", "--mintick", "1",
        };
        if (plotsPath is not null) args.AddRange(new[] { "--plots", plotsPath });
        return PineStrategyCommand.Run(args.ToArray(), output, new StringWriter());
    }

    [Fact]
    public void The_statistics_scripts_have_plots_to_check()
    {
        Assert.Equal(new[]
        {
            "06-statistics", "07-sizing", "10-fills-inside-the-bar", "11-orders-on-close",
            "12-percent-commission-slippage", "13-order-commission-slippage", "14-contract-commission",
            "15-slippage", "16-default-entry-qty",
        }, NamesWithPlots());
    }

    [Theory]
    [MemberData(nameof(ScriptsWithPlots))]
    public void Plotted_strategy_values_under_tradingview_rules_match_the_committed_samples(string name)
    {
        string plotsPath = Path.Combine(TestTemp.NewDir("att-bitstamp-plots-"), "plots.json");
        Assert.Equal(0, Run(name, new StringWriter(), plotsPath));
        var plots = JsonConvert.DeserializeObject<Dictionary<string, Dictionary<string, List<double?>>>>(
            File.ReadAllText(plotsPath))!["plots"];

        string[] lines = File.ReadAllLines(Path.Combine(Folder(), name, "expected-plots-bitstamp.csv"));
        string[] titles = lines[0].Split(',');
        Assert.True(lines.Length > 100, name + ": too few sampled bars");
        int checkedValues = 0;
        foreach (string line in lines.Skip(1).Where(l => l.Length > 0))
        {
            string[] cells = line.Split(',');
            int bar = int.Parse(cells[0], CultureInfo.InvariantCulture);
            for (int c = 1; c < titles.Length; c++)
            {
                Assert.True(plots.ContainsKey(titles[c]), $"{name}: no plot {titles[c]}");
                double? actual = plots[titles[c]][bar];
                string where = $"{name} {titles[c]} at bar {bar}: expected {cells[c]} but got {actual?.ToString("R", CultureInfo.InvariantCulture) ?? "na"}";
                if (cells[c] == "na")
                {
                    Assert.True(actual is null, where);
                    continue;
                }
                double expected = double.Parse(cells[c], CultureInfo.InvariantCulture);
                Assert.True(actual is { } a && Math.Abs(a - expected) <= 1e-9 * Math.Max(1.0, Math.Abs(expected)), where);
                checkedValues++;
            }
        }
        Assert.True(checkedValues > 200, $"{name}: only {checkedValues} values checked");
    }

    [Theory]
    [MemberData(nameof(Scripts))]
    public void Closed_trades_under_tradingview_rules_match_the_committed_list(string name)
    {
        var output = new StringWriter();
        int code = Run(name, output);

        Assert.Equal(0, code);
        string[] lines = output.ToString().Replace("\r", "").Split('\n');
        int header = Array.FindIndex(lines, l => l.StartsWith("entry id,", StringComparison.Ordinal));
        Assert.True(header >= 0, name + ": no trade table in the output");
        var actual = lines.Skip(header + 1).Where(l => l.Length > 0)
            .Where(l => l.Split(',')[4] != "end-of-data").ToList();
        var expected = File.ReadAllLines(Path.Combine(Folder(), name, "expected-closed-trades-bitstamp.csv"))
            .Skip(1).Where(l => l.Length > 0).ToList();

        Assert.Equal(expected.Count, actual.Count);
        for (int i = 0; i < expected.Count; i++)
            Assert.True(expected[i] == actual[i], $"{name} trade {i + 1}: expected {expected[i]} but got {actual[i]}");
    }
}
