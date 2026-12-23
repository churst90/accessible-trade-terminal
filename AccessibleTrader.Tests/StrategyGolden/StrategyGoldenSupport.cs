using System.Collections.Immutable;
using System.Globalization;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using AccessibleTrader.Sdk.Trading;
using Microsoft.Extensions.Logging.Abstractions;

namespace AccessibleTrader.Tests.StrategyGolden;

internal static class GoldenFixtures
{
    private static readonly Dictionary<string, IReadOnlyList<Ohlcv>> Cache = new();

    public static string RepoRoot
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "AccessibleTrader.Tests.csproj")))
                dir = dir.Parent;
            if (dir == null) throw new InvalidOperationException("Cannot find AccessibleTrader.Tests.csproj above the test binary.");
            return dir.FullName;
        }
    }

    public static string FixturesDir => Path.Combine(RepoRoot, "Fixtures");
    public static string GoldenDir => Path.Combine(FixturesDir, "StrategyGolden");

    public static IReadOnlyList<Ohlcv> Data(string name)
    {
        if (Cache.TryGetValue(name, out var cached)) return cached;
        var bars = new List<Ohlcv>();
        foreach (var line in File.ReadLines(Path.Combine(FixturesDir, name)))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var f = line.Split(',');
            var t = DateTime.Parse(f[0], CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
            double P(int k) => double.Parse(f[k], CultureInfo.InvariantCulture);
            bars.Add(new Ohlcv(DateTime.SpecifyKind(t, DateTimeKind.Utc), P(1), P(2), P(3), P(4), P(5)));
        }
        Cache[name] = bars;
        return bars;
    }
}

internal sealed class GoldenCatalog : ISignalCatalog
{
    private readonly List<SignalDescriptor> _all = new()
    {
        new("CANDLES.body", "CANDLES", "body", SignalKind.Line, "Close"),
        new("GOLDEN_OSC.value", "GOLDEN_OSC", "value", SignalKind.Oscillator, "Golden oscillator"),
        new("GOLDEN_FAST.value", "GOLDEN_FAST", "value", SignalKind.Line, "Golden fast"),
        new("GOLDEN_SLOW.value", "GOLDEN_SLOW", "value", SignalKind.Line, "Golden slow"),
        new("GOLDEN_MARKER.fire", "GOLDEN_MARKER", "fire", SignalKind.MarkerFire, "Golden marker"),
        new("GOLDEN_CLOUD.top", "GOLDEN_CLOUD", "top", SignalKind.Cloud, "Golden cloud top"),
        new("GOLDEN_CLOUD.bottom", "GOLDEN_CLOUD", "bottom", SignalKind.Cloud, "Golden cloud bottom"),
        new("GOLDEN_SPY.close", "GOLDEN_SPY", "close", SignalKind.Line, "Golden spy close"),
    };

    public IReadOnlyList<SignalDescriptor> All => _all;
    public SignalDescriptor? GetById(string id) => _all.FirstOrDefault(d => d.Id == id);
    public IReadOnlyList<SignalDescriptor> GetForIndicator(string code) => _all.Where(d => d.IndicatorCode == code).ToList();
    public void Refresh() { }
}

internal sealed class GoldenSpyProvider : IIndicatorProvider
{
    public const string Code = "GOLDEN_SPY";
    public string Name => "GoldenSpy";
    public List<IndicatorMetadata> GetIndicators() => new() { new IndicatorMetadata { Name = "Golden spy", Code = Code } };

    public void Calculate(string code, ReadOnlySpan<Ohlcv> data, Dictionary<string, object> parameters, IIndicatorResultBuffer buffer)
    {
        var close = buffer.GetComponentSpan("close");
        for (int i = 0; i < data.Length; i++) close[i] = data[i].Close;
    }

    public void UpdateLast(string code, ReadOnlySpan<Ohlcv> data, Dictionary<string, object> parameters, IIndicatorResultBuffer buffer)
        => Calculate(code, data, parameters, buffer);

    public int GetStabilityWindow(string code, Dictionary<string, object> parameters) => 0;

    public string GetDetailFact(string code, ReadOnlySpan<Ohlcv> data, IReadOnlyDictionary<string, double[]> calculatedResults,
        int index, Dictionary<string, object> parameters) => "";
}

internal static class GoldenIndicators
{
    public static IIndicatorService CreateSpy() =>
        new IndicatorService(new List<IIndicatorProvider> { new GoldenSpyProvider() }, NullLogger<IndicatorService>.Instance);
}

internal static class GoldenState
{
    public static WorkspaceState Build(IReadOnlyList<Ohlcv> bars, bool includeComp = false, bool includeCloud = false, bool includeSpy = false, bool includeBase = true)
    {
        int n = bars.Count;
        var osc = new double[n];
        var fast = new double[n];
        var slow = new double[n];
        var marker = new double[n];
        for (int i = 0; i < n; i++)
        {
            int m = i % 20;
            double v = m <= 10 ? m * 10.0 : (20 - m) * 10.0;
            osc[i] = v;
            fast[i] = v;
            slow[i] = 50.0;
            marker[i] = i % 6 < 3 ? 1.0 : double.NaN;
        }

        var series = ImmutableList.CreateBuilder<ChartSeries>();
        if (includeBase)
        {
            series.Add(Line("osc", "GOLDEN_OSC", "value", osc));
            series.Add(Line("fast", "GOLDEN_FAST", "value", fast));
            series.Add(Line("slow", "GOLDEN_SLOW", "value", slow));
            series.Add(Line("marker", "GOLDEN_MARKER", "fire", marker));
        }

        if (includeCloud)
        {
            var top = new double[n];
            var bottom = new double[n];
            for (int i = 0; i < n; i++)
            {
                double c = bars[i].Close;
                int phase = (i / 3) % 3;
                if (phase == 0) { top[i] = c * 1.05; bottom[i] = c * 0.95; }
                else if (phase == 1) { top[i] = c * 0.90; bottom[i] = c * 0.80; }
                else { top[i] = c * 1.10; bottom[i] = c * 1.20; }
            }
            var cloud = new SeriesConfig { Id = "cloud", IndicatorCode = "GOLDEN_CLOUD", Name = "golden cloud" };
            cloud.Components.Add(new ComponentConfig { Name = "top" });
            cloud.Components.Add(new ComponentConfig { Name = "bottom" });
            cloud.CloudFills.Add(new CloudFillConfig { UpperComponentName = "top", LowerComponentName = "bottom", DisplayName = "Golden fill" });
            var buf = new SeriesDataBuffer { SeriesId = "cloud" };
            buf.ComponentData["top"] = top;
            buf.ComponentData["bottom"] = bottom;
            series.Add(new ChartSeries(cloud, buf));
        }

        if (includeComp)
        {
            var stopLine = new double[n];
            var targetLine = new double[n];
            for (int i = 0; i < n; i++)
            {
                stopLine[i] = bars[i].Close * 0.98;
                targetLine[i] = bars[i].Close * 1.03;
            }
            var cfg = new SeriesConfig { Id = "comp", IndicatorCode = "GOLDEN_COMP", Name = "golden comp" };
            cfg.Components.Add(new ComponentConfig { Name = "stopLine" });
            cfg.Components.Add(new ComponentConfig { Name = "targetLine" });
            var buf = new SeriesDataBuffer { SeriesId = "comp" };
            buf.ComponentData["stopLine"] = stopLine;
            buf.ComponentData["targetLine"] = targetLine;
            series.Add(new ChartSeries(cfg, buf));
        }

        if (includeSpy)
        {
            var closes = new double[n];
            for (int i = 0; i < n; i++) closes[i] = bars[i].Close;
            series.Add(Line("spy", GoldenSpyProvider.Code, "close", closes));
        }

        return WorkspaceState.Initial with
        {
            Identity = new ChartIdentity("Spot", "Bitstamp", "BTC/USDT", "15m"),
            ActiveSeries = series.ToImmutable(),
            Data = new TimeSeriesBuffer<Ohlcv>(bars.ToList()),
            InitStatus = InitializationStatus.Ready,
        };
    }

    public static ChartSeries Line(string id, string code, string component, double[] data)
    {
        var cfg = new SeriesConfig { Id = id, IndicatorCode = code, Name = code };
        cfg.Components.Add(new ComponentConfig { Name = component });
        var buf = new SeriesDataBuffer { SeriesId = id };
        buf.ComponentData[component] = data;
        return new ChartSeries(cfg, buf);
    }
}

internal sealed class GoldenLevelProvider : ILevelProvider
{
    private readonly string _mode;

    public GoldenLevelProvider(string mode) { _mode = mode; }

    public string SourceId => "golden";

    public IReadOnlyList<PriceLevel> GetLevels(IReadOnlyList<Ohlcv> history, WorkspaceState state)
    {
        if (history.Count == 0) return Array.Empty<PriceLevel>();
        double c = history[^1].Close;
        if (_mode == "risk")
        {
            return new[]
            {
                new PriceLevel(c * 0.98, LevelKind.Support, 0.9, "golden"),
                new PriceLevel(c * 0.975, LevelKind.Kijun, 0.8, "golden"),
                new PriceLevel(c * 0.97, LevelKind.KumoBottom, 0.8, "golden"),
                new PriceLevel(c * 0.965, LevelKind.Lvn, 0.8, "golden"),
                new PriceLevel(c * 0.96, LevelKind.Hvn, 0.8, "golden"),
                new PriceLevel(c * 0.955, LevelKind.Vah, 0.8, "golden"),
                new PriceLevel(c * 0.95, LevelKind.Poc, 0.8, "golden"),
                new PriceLevel(c * 0.94, LevelKind.Val, 0.8, "golden"),
                new PriceLevel(c * 1.03, LevelKind.Poc, 0.8, "golden"),
                new PriceLevel(c * 1.04, LevelKind.Hvn, 0.8, "golden"),
                new PriceLevel(c * 1.05, LevelKind.Vah, 0.8, "golden"),
                new PriceLevel(c * 1.06, LevelKind.Resistance, 0.9, "golden"),
                new PriceLevel(c * 1.07, LevelKind.Support, 0.8, "golden"),
                new PriceLevel(c * 1.075, LevelKind.Kijun, 0.8, "golden"),
                new PriceLevel(c * 1.08, LevelKind.KumoTop, 0.8, "golden"),
                new PriceLevel(c * 1.085, LevelKind.KumoBottom, 0.8, "golden"),
                new PriceLevel(c * 1.09, LevelKind.Lvn, 0.8, "golden"),
                new PriceLevel(c * 1.10, LevelKind.Val, 0.8, "golden"),
            };
        }

        int phase = (history.Count / 3) % 4;
        if (phase == 3) return Array.Empty<PriceLevel>();

        var bar = history[^1];
        double mid = (bar.Open + bar.Close) / 2.0;
        double lowLvl = Math.Min(bar.Low, bar.Close) * 0.9995;
        var list = new List<PriceLevel>
        {
            new(lowLvl, LevelKind.Support, 0.8, "golden"),
            new(mid, LevelKind.Pivot, 0.8, "golden"),
            new(mid, LevelKind.Lvn, 0.8, "golden"),
        };

        if (phase == 0)
        {
            list.Add(new PriceLevel(c * 0.99, LevelKind.Poc, 0.8, "golden"));
            list.Add(new PriceLevel(c * 1.02, LevelKind.Vah, 0.8, "golden"));
            list.Add(new PriceLevel(c * 0.98, LevelKind.Val, 0.8, "golden"));
        }
        else
        {
            list.Add(new PriceLevel(c * 1.01, LevelKind.Poc, 0.8, "golden"));
            list.Add(new PriceLevel(c * 1.20, LevelKind.Vah, 0.8, "golden"));
            list.Add(new PriceLevel(c * 1.10, LevelKind.Val, 0.8, "golden"));
        }

        if (phase == 2)
        {
            list.Add(new PriceLevel(c * 0.985, LevelKind.Poc, 0.8, "golden"));
            list.Add(new PriceLevel(c * 0.97, LevelKind.Vah, 0.8, "golden"));
            list.Add(new PriceLevel(c * 0.96, LevelKind.Val, 0.8, "golden"));
        }

        return list;
    }
}
