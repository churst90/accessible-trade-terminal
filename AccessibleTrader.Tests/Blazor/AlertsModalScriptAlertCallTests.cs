// Pine phase 11, part 2: a script's alert() calls in the alerts dialog. Picking the script's hidden
// "Any alert() call" part offers the one condition it answers, with no level and no message (the
// script writes the message), and names the alert after the script.

using System.Collections.Immutable;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Sdk.Alerts;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

public class AlertsModalScriptAlertCallTests
{
    private sealed class StubAlertOrchestrator : IAlertOrchestrator
    {
        public List<AlertDefinition> Added { get; } = new();
        public void Start() { }
        public void Stop() { }
        public void AddAlert(AlertDefinition alert) => Added.Add(alert);
        public void RemoveAlert(string id) => Added.RemoveAll(a => a.Id == id);
        public IEnumerable<AlertDefinition> GetAlerts() => Added;
    }

    private static readonly DateTime T0 = new(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>A script "Breakout" with a plot and the hidden part its alert() calls make.</summary>
    private static (TestContext ctx, StubAlertOrchestrator orch, IEventBus bus, List<string> spoken) BuildContext()
    {
        var ctx = new TestContext();
        var orch = new StubAlertOrchestrator();
        IEventBus bus = new EventBus();
        var spoken = new List<string>();
        bus.Subscribe<FeedbackRequestEvent>(e => { if (e.Message != null) spoken.Add(e.Message); });
        ctx.Services.AddSingleton<IAlertOrchestrator>(orch);
        ctx.Services.AddSingleton(bus);
        ctx.Services.AddSingleton(new DemoPolicy(HostMode.Full));

        var bars = Enumerable.Range(0, 10)
            .Select(i => new Ohlcv(T0.AddHours(i), 100 + i, 101 + i, 99 + i, 100.5 + i, 10)).ToArray();
        var buffer = new SeriesDataBuffer { SeriesId = "pine-1" };
        buffer.ComponentData["p0"] = bars.Select(b => b.Close).ToArray();
        buffer.ComponentData["alert_calls"] = Enumerable.Repeat(0.0, 9).Append(1).ToArray();
        var config = new SeriesConfig { Id = "pine-1", Name = "Breakout", FriendlyName = "Breakout", IndicatorCode = "PINE_ABC", Pane = "Main" };
        config.Components.Add(new ComponentConfig { Name = "p0", DisplayName = "Mid", PineKind = "plot", PineTitle = "Mid" });
        config.Components.Add(new ComponentConfig
        {
            Name = "alert_calls", DisplayName = "Any alert() call", PineKind = "alertcall", IsVisible = false,
        });

        var store = Substitute.For<IWorkspaceStore>();
        store.State.Returns(WorkspaceState.Initial with
        {
            SymbolDisplayName = "BTC/USD",
            Data = new TimeSeriesBuffer<Ohlcv>(bars),
            CurrentDataIndex = 9,
            ActiveSeries = ImmutableList.Create(new ChartSeries(config, buffer)),
        });
        ctx.Services.AddSingleton(store);
        ctx.Services.AddSingleton(Substitute.For<ISettingsManager>());
        var catalog = Substitute.For<AccessibleTrader.Core.Services.Strategies.ISignalCatalog>();
        catalog.All.Returns(new List<AccessibleTrader.Sdk.Strategies.SignalDescriptor>());
        ctx.Services.AddSingleton(catalog);
        ctx.JSInterop.SetupVoid("accessibleTrader.focusElement", _ => true).SetVoidResult();
        return (ctx, orch, bus, spoken);
    }

    private static IRenderedComponent<AccessibleTrader.BlazorClient.Components.AlertsModal> OpenOnScript(TestContext ctx, IEventBus bus)
    {
        var cut = ctx.RenderComponent<AccessibleTrader.BlazorClient.Components.AlertsModal>();
        cut.InvokeAsync(() => bus.Publish(new OpenAlertsEvent())).GetAwaiter().GetResult();
        cut.Find("select#alert-target").Change(AlertTarget.Indicator.ToString());
        cut.WaitForElement("select#alert-indicator").Change("pine-1");
        return cut;
    }

    private static List<string> Options(IRenderedComponent<AccessibleTrader.BlazorClient.Components.AlertsModal> cut, string selectId) =>
        cut.FindAll($"select#{selectId} option").Select(o => o.GetAttribute("value") ?? "").ToList();

    [Fact]
    public void Any_alert_call_offers_only_calls_alert_with_no_level_or_message_and_names_it_after_the_script()
    {
        var (ctx, _, bus, spoken) = BuildContext();
        var cut = OpenOnScript(ctx, bus);

        cut.Find("select#alert-component").Change("alert_calls");

        Assert.Equal(new[] { "CallsAlert" }, Options(cut, "alert-condition"));
        Assert.Empty(cut.FindAll("input#alert-threshold"));
        Assert.Empty(cut.FindAll("input#alert-message"));
        Assert.Equal("Breakout", cut.Find("input#alert-name").GetAttribute("value"));
        // How often and what it says are the script's; the condition says so where it is read.
        Assert.Equal("alert-condition-hint", cut.Find("select#alert-condition").GetAttribute("aria-describedby"));
        Assert.Equal("The script writes the message and decides how often.", cut.Find("#alert-condition-hint").TextContent);
        var said = Assert.Single(spoken, s => s.StartsWith("Any alert() call", StringComparison.Ordinal));
        Assert.Contains("Condition changed to Calls alert() (says the script's own message).", said);
        Assert.Contains("Name filled in: Breakout. Nothing else to set.", said);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(said, "Nothing else"));

        // Once is enough: choosing the one condition again does not say it a second time.
        spoken.Clear();
        cut.Find("select#alert-condition").Change(AlertCondition.CallsAlert.ToString());
        Assert.DoesNotContain(spoken, s => s.Contains("Nothing else", StringComparison.Ordinal));
    }

    [Fact]
    public void Adding_it_saves_calls_alert_with_no_level_or_message_and_says_what_it_watches()
    {
        var (ctx, orch, bus, spoken) = BuildContext();
        var cut = OpenOnScript(ctx, bus);
        cut.Find("select#alert-component").Change("alert_calls");

        cut.Find("button[aria-label='Add alert']").Click();

        var added = Assert.Single(orch.Added);
        Assert.Equal(AlertCondition.CallsAlert, added.Condition);
        Assert.Equal(AlertTarget.Indicator, added.Target);
        Assert.Equal("PINE_ABC", added.IndicatorCode);
        Assert.Equal("alert_calls", added.ComponentName);
        Assert.Equal("pine-1", added.SeriesId);
        Assert.Null(added.Threshold);
        Assert.Null(added.Message);
        Assert.Contains(spoken, s => s.StartsWith("Alert Breakout added: BTC/USD Breakout calls alert().", StringComparison.Ordinal));
        Assert.Equal("", cut.Find("input#alert-name").GetAttribute("value") ?? "");
    }

    [Fact]
    public void Leaving_it_puts_the_condition_back_and_clears_the_name_it_filled_in_aloud()
    {
        var (ctx, _, bus, spoken) = BuildContext();
        var cut = OpenOnScript(ctx, bus);
        cut.Find("select#alert-component").Change("alert_calls");
        spoken.Clear();

        cut.Find("select#alert-component").Change("p0");

        Assert.DoesNotContain("CallsAlert", Options(cut, "alert-condition"));
        Assert.Equal("", cut.Find("input#alert-name").GetAttribute("value") ?? "");
        Assert.Empty(cut.FindAll("#alert-condition-hint"));
        var said = Assert.Single(spoken);
        Assert.Contains("Condition back to Crosses above.", said);
        Assert.Contains("Name cleared.", said);
    }

    [Fact]
    public void A_name_the_user_typed_is_kept()
    {
        var (ctx, orch, bus, _) = BuildContext();
        var cut = OpenOnScript(ctx, bus);
        cut.Find("input#alert-name").Change("My script talks");
        cut.Find("select#alert-component").Change("alert_calls");

        Assert.Equal("My script talks", cut.Find("input#alert-name").GetAttribute("value"));
        cut.Find("button[aria-label='Add alert']").Click();
        Assert.Equal("My script talks", Assert.Single(orch.Added).Name);
    }
}
