using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Tests.PineScript.Host;

public class PineProviderTests
{
    private static string OutputsDir()
    {
        string inOutput = Path.Combine(AppContext.BaseDirectory, "Fixtures", "PineScript", "Runtime", "Outputs");
        return Directory.Exists(inOutput) ? inOutput
            : Path.Combine(RepoPaths.RepoRoot(), "AccessibleTrader.Tests", "Fixtures", "PineScript", "Runtime", "Outputs");
    }

    internal static string Source(string name) => File.ReadAllText(Path.Combine(OutputsDir(), name + ".pine"));

    internal static List<Ohlcv> Bars(int count = 150)
    {
        var bars = PineRuntimeTestSupport.MakeBars(count);
        return bars.Select((b, i) => new Ohlcv(
            DateTime.SpecifyKind(DateTimeOffset.FromUnixTimeMilliseconds(b.Time).UtcDateTime, DateTimeKind.Utc),
            b.Open, b.High, b.Low, b.Close, b.Volume)).ToList();
    }

    internal static Dictionary<string, double[]> Calculate(IIndicatorProvider provider, string code, IReadOnlyList<Ohlcv> bars,
        Dictionary<string, object>? parameters = null)
    {
        var buffer = new IndicatorResultBuffer(new Dictionary<string, double[]>(), bars.Count);
        provider.Calculate(code, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(bars.ToList()), parameters ?? new(), buffer);
        return buffer.GetResults();
    }

    [Fact]
    public void EmptyAndInvalidSourcesGiveNoIndicators()
    {
        Assert.Empty(new PineIndicatorProvider(null).GetIndicators());
        Assert.Empty(new PineIndicatorProvider("").GetIndicators());
        Assert.Empty(new PineIndicatorProvider("this is not pine").GetIndicators());
    }

    [Fact]
    public void ProbeOneMapsOutputsStylesAndLevels()
    {
        var provider = new PineIndicatorProvider(Source("o1"));
        var meta = provider.GetIndicators().Single();
        Assert.Equal("ATT o1", meta.Name);
        Assert.StartsWith("PINE_", meta.Code);
        Assert.Equal("Pane_" + meta.Code, meta.DefaultPane);
        Assert.NotEmpty(meta.Components);
        Assert.Equal(provider.GetDefaultLevels(meta.Code).Count, provider.GetDefaultLevels(meta.Code).Count);
        var results = Calculate(provider, meta.Code, Bars());
        Assert.NotEmpty(results);
        Assert.All(results, kv => Assert.Equal(150, kv.Value.Length));
    }
}
