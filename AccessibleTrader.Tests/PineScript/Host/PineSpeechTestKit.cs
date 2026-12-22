using System.Collections.Immutable;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Audio;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;
using NSubstitute;
using Newtonsoft.Json.Linq;

namespace AccessibleTrader.Tests.PineScript.Host;

internal static class PineSpeechTestKit
{
    public static (PineIndicatorProvider Provider, IndicatorMetadata Meta) Load(string body,
        string header = "indicator(\"Test\")")
    {
        string source = body.Contains("indicator(", StringComparison.Ordinal)
            ? $"//@version=6\n{body}\n"
            : $"//@version=6\n{header}\n{body}\n";
        var p = new PineIndicatorProvider(source);
        if (p.Diagnostics.Count > 0)
            throw new Xunit.Sdk.XunitException("Compile error: " + string.Join(" | ", p.Diagnostics.Select(d => d.Message)));
        if (p.Unsupported.Count > 0)
            throw new Xunit.Sdk.XunitException("Unsupported: " + string.Join(" | ", p.Unsupported.Select(u => u.Message)));
        return (p, p.GetIndicators().Single());
    }

    public static List<Ohlcv> Bars(int n, double start = 100, double step = 1)
    {
        var list = new List<Ohlcv>(n);
        var t = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        for (int i = 0; i < n; i++)
        {
            double o = start + i * step;
            double c = o + (i % 2 == 0 ? 0.5 : -0.5);
            list.Add(new Ohlcv(t.AddHours(i), o, Math.Max(o, c) + 0.2, Math.Min(o, c) - 0.2, c, 100 + i));
        }
        return list;
    }

    public static StylingService Styling() =>
        new(new ComponentRoleMapper(), new SonificationProfileProvider(), new PaneAssignmentService());

    public static ChartSeries Series(PineIndicatorProvider provider, IndicatorMetadata meta,
        IReadOnlyList<Ohlcv> bars, string id = "pine", bool autoNarrated = true)
    {
        var factory = new IndicatorModelFactory(Styling(), new MockIndicatorPreferencesService());
        var series = factory.CreateSeriesFromMetadata(meta, meta.Name, meta.DefaultPane,
            new List<(string Name, string Value)>(), null, id);
        var data = PineProviderTests.Calculate(provider, meta.Code, bars);
        foreach (var kv in data) series.Data.ComponentData[kv.Key] = kv.Value;
        foreach (var desc in provider.GetDefaultLevels(meta.Code))
            series.Levels.Add(SeriesManagementService.FromDescriptor(desc, desc.Value));
        series.Config.FriendlyName = meta.Name;
        series.Config.IsAutoNarrated = autoNarrated;
        series.Config.IsVisible = true;
        return series;
    }

    public static WorkspaceState State(IReadOnlyList<Ohlcv> bars, ChartSeries series,
        bool speechEnabled = true, bool eventSpeech = true, bool sayEmoji = true, bool describeLooks = false)
        => WorkspaceState.Initial with
        {
            Data = new TimeSeriesBuffer<Ohlcv>(bars),
            ActiveSeries = ImmutableList.Create(series),
            FocusedSeriesId = series.Id,
            CurrentDataIndex = bars.Count - 1,
            InitStatus = InitializationStatus.Ready,
            DataStatus = DataStatus.Ready,
            IsSpeechEnabled = speechEnabled,
            IsEventSpeechEnabled = eventSpeech,
            AnnounceNewBars = true,
            NarrateSignalsOnBarClose = true,
            SayEmojiNamesInScripts = sayEmoji,
            DescribeSignalLooks = describeLooks,
        };

    public static string? Scan(NarrationScanner scanner, ChartSeries series, IReadOnlyList<Ohlcv> bars,
        int closedBound, bool isBarClose = true)
        => scanner.ScanAll(new[] { series }, State(bars, series), closedBound, isBarClose);

    public static ChartSeries WithData(ChartSeries template, string component, double[] values,
        double[]? argb = null)
    {
        string key = template.Components.FirstOrDefault(c => c.Name == component)?.Name
            ?? template.Components.FirstOrDefault(c => c.DisplayName == component)?.Name
            ?? component;
        var buffer = new SeriesDataBuffer { SeriesId = template.Id };
        foreach (var kv in template.Data.ComponentData) buffer.ComponentData[kv.Key] = kv.Value;
        buffer.ComponentData[key] = values;
        if (argb != null) buffer.ComponentData[key + ComponentCompanions.Argb] = argb;
        return new ChartSeries(template.Config, buffer);
    }

    public static void SetComponentData(ChartSeries series, string key, double[] values)
        => series.Data.ComponentData[key] = values;
}
