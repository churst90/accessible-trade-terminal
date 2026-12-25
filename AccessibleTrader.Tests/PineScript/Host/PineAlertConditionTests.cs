using System.Collections.Immutable;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Alerts;
using AccessibleTrader.Sdk.Alerts;
using AccessibleTrader.Sdk.Analysis;
using AccessibleTrader.Sdk.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace AccessibleTrader.Tests.PineScript.Host;

/// <summary>
/// Pine phase 11, part 1: a script's <c>alertcondition</c> becomes an alert. The provider hands
/// the dialog the script's message, an "Is true" alert fires on the bar its condition holds (once
/// for that bar), and what it says is the message with TradingView's placeholders filled in from
/// that bar.
/// </summary>
public class PineAlertConditionTests : IDisposable
{
    private readonly string _dir = TestTemp.NewDir("att-pinealert-");
    public void Dispose() { try { Directory.Delete(_dir, recursive: true); } catch { } }

    private const string Script = """
        plot(close, "Mid")
        plot(open, "Open line")
        alertcondition(close > open, "Up bar", 'Up at {{close}} on {{ticker}}, {{plot_0}} / {{plot("Open line")}} / {{plot_1}} / {{plot_2}}, {{interval}}, {{time}}, {{nope}}')
        alertcondition(close < open, "Down bar")
        """;

    private static ComponentConfig AlertComponent(ChartSeries series, string title) =>
        ComponentInclusion.Computed(series.Config).Single(c => c.PineKind == "alert" && c.PineTitle == title);

    private static (ChartSeries Series, WorkspaceState State) Chart(int bars)
    {
        var (provider, meta) = PineSpeechTestKit.Load(Script);
        var data = PineSpeechTestKit.Bars(bars);
        var series = PineSpeechTestKit.Series(provider, meta, data);
        var state = PineSpeechTestKit.State(data, series) with
        {
            Identity = new ChartIdentity("crypto", "mexc", "BTC/USDT", "1h"),
        };
        return (series, state);
    }

    private static AlertDefinition IsTrue(ChartSeries series, string title, string? message) => new()
    {
        Id = "pine-" + title,
        Name = title,
        IsActive = true,
        Delivery = AlertDelivery.Speech,
        Target = AlertTarget.Indicator,
        Condition = AlertCondition.IsTrue,
        IndicatorCode = series.IndicatorCode,
        SeriesId = series.Id,
        ComponentName = AlertComponent(series, title).Name,
        Message = message,
    };

    private static List<AlertFired> Evaluate(AlertEvaluator eval, AlertDefinition alert, WorkspaceState state) =>
        eval.EvaluateAlerts(new[] { alert }, state, state.Data[^1], state.Data[^2], new Dictionary<string, double>()).ToList();

    [Fact]
    public void The_scripts_message_reaches_the_component_and_a_missing_one_does_not()
    {
        var (series, _) = Chart(11);
        Assert.StartsWith("Up at {{close}}", AlertComponent(series, "Up bar").PineAlertMessage);
        // TradingView's stand-in, "Alert Fired!", is not a message the script gave.
        Assert.Null(AlertComponent(series, "Down bar").PineAlertMessage);
    }

    [Fact]
    public void An_is_true_alert_fires_on_the_bar_its_condition_holds_and_says_the_filled_message()
    {
        // The kit's bars alternate: an even index closes up. Bar 10 opens 110, closes 110.5.
        var (series, state) = Chart(11);
        var comp = AlertComponent(series, "Up bar");
        var eval = new AlertEvaluator(new SdkCandlePatternAnalyzer(), new IndicatorContextAnalyzer());

        var fired = Assert.Single(Evaluate(eval, IsTrue(series, "Up bar", comp.PineAlertMessage), state));

        Assert.Equal(
            "Up bar: Up at 110.5 on BTC/USDT, 110.5 / 110 / 110 / {{plot_2}}, 60, 2026-01-01T10:00:00Z, {{nope}}",
            fired.SpeechText);
    }

    [Fact]
    public void It_fires_once_for_its_bar_and_again_on_the_next_bar_it_holds()
    {
        var (series, state) = Chart(11);
        var eval = new AlertEvaluator(new SdkCandlePatternAnalyzer(), new IndicatorContextAnalyzer());
        var alert = IsTrue(series, "Up bar", "up");

        Assert.Single(Evaluate(eval, alert, state));
        Assert.Empty(Evaluate(eval, alert, state));

        // Bar 11 closes down: false. Bar 12 closes up: it fires again.
        var (_, state12) = Chart(12);
        Assert.Empty(Evaluate(eval, alert, state12));
        var (_, state13) = Chart(13);
        Assert.Equal("Up bar: up", Assert.Single(Evaluate(eval, alert, state13)).SpeechText);
    }

    [Fact]
    public void An_alert_with_no_message_says_condition_met()
    {
        var (series, state) = Chart(12);
        var eval = new AlertEvaluator(new SdkCandlePatternAnalyzer(), new IndicatorContextAnalyzer());

        var fired = Assert.Single(Evaluate(eval, IsTrue(series, "Down bar", null), state));

        Assert.Equal("Down bar: condition met.", fired.SpeechText);
    }

    [Fact]
    public void Is_true_is_described_as_the_alert_list_reads_it()
    {
        var (series, state) = Chart(11);
        var alert = IsTrue(series, "Up bar", null) with { Symbol = "BTC/USDT" };
        Assert.Equal("BTC/USDT Test Up bar is true", AlertDescriptions.Describe(alert, state.ActiveSeries));
    }

    [Fact]
    public void An_is_true_alert_and_its_message_survive_saving_and_loading()
    {
        var (series, _) = Chart(11);
        var alert = IsTrue(series, "Up bar", "Up at {{close}}");
        var lib = new WorkspaceLibraryService(NullLogger<WorkspaceLibraryService>.Instance, new TempWorkspacePaths())
        {
            LibraryDirectoryOverride = _dir,
        };

        lib.SaveAlerts(new[] { alert });

        Assert.Contains("\"IsTrue\"", File.ReadAllText(Path.Combine(_dir, "alerts.json")));
        Assert.Equal(alert, Assert.Single(lib.LoadAlerts()));
    }

    [Theory]
    [InlineData("1h", "60")]
    [InlineData("1d", "1D")]
    [InlineData("1w", "1W")]
    [InlineData("5m", "5")]
    public void Interval_is_spelled_as_pine_spells_timeframe_period(string timeframe, string period)
    {
        var state = WorkspaceState.Initial with
        {
            Identity = new ChartIdentity("crypto", "mexc", "BTC/USDT", timeframe),
        };
        Assert.Equal(period, ScriptAlertMessage.Fill("{{interval}}", state, null, -1, DateTime.UtcNow));
    }

    [Fact]
    public void Numbers_are_plain_invariant_decimals_and_unknown_or_missing_values_stay_as_written()
    {
        var bar = new Ohlcv(new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc), 1234.5, 2000, 0.00001234, double.NaN, 1e6);
        var state = WorkspaceState.Initial with
        {
            Data = new TimeSeriesBuffer<Ohlcv>(new[] { bar }),
            Identity = new ChartIdentity("crypto", "", "ETH/USD", "1h"),
        };
        var now = new DateTime(2026, 12, 25, 8, 0, 0, DateTimeKind.Utc);

        string filled = ScriptAlertMessage.Fill(
            "{{open}} {{low}} {{close}} {{volume}} {{time}} {{timenow}} {{exchange}} {{ plot_0 }} {{ticker}}",
            state, null, 0, now);

        Assert.Equal("1234.5 0.00001234 NaN 1000000 2026-03-04T05:06:07Z 2026-12-25T08:00:00Z {{exchange}} {{ plot_0 }} ETH/USD", filled);
        // Past the bars, the bar's own values are not known.
        Assert.Equal("{{close}}", ScriptAlertMessage.Fill("{{close}}", state, null, 5, now));
    }
}
