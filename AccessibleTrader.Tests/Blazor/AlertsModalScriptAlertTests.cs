// Pine phase 11, part 1: a script's alertcondition in the alerts dialog. Picking one offers the
// single question it answers ("Is true"), hides the level, and fills the name and message in from
// the script, without ever replacing what the user typed.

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

public class AlertsModalScriptAlertTests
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

    /// <summary>A script "Breakout" with a plot, an alertcondition with a message and one without.</summary>
    private static (TestContext ctx, StubAlertOrchestrator orch, IEventBus bus, List<string> spoken) BuildContext()
    {
        var ctx = new TestContext();
        var orch = new StubAlertOrchestrator();
        IEventBus bus = new EventBus();
        var spoken = new List<string>();
        bus.Subscribe<FeedbackRequestEvent>(e => { if (e.Message != null) spoken.Add(e.Message); });
        ctx.Services.AddSingleton<IAlertOrchestrator>(orch);
        ctx.Services.AddSingleton(bus);
        ctx.Services.AddSingleton(new DemoPolicy(isDemo: false));

        var bars = Enumerable.Range(0, 10)
            .Select(i => new Ohlcv(T0.AddHours(i), 100 + i, 101 + i, 99 + i, 100.5 + i, 10)).ToArray();
        var buffer = new SeriesDataBuffer { SeriesId = "pine-1" };
        buffer.ComponentData["p0"] = bars.Select(b => b.Close).ToArray();
        buffer.ComponentData["p1"] = Enumerable.Repeat(0.0, 9).Append(1).ToArray();
        buffer.ComponentData["p2"] = new double[10];
        var config = new SeriesConfig { Id = "pine-1", Name = "Breakout", FriendlyName = "Breakout", IndicatorCode = "PINE_ABC", Pane = "Main" };
        config.Components.Add(new ComponentConfig { Name = "p0", DisplayName = "Mid", PineKind = "plot", PineTitle = "Mid" });
        config.Components.Add(new ComponentConfig
        {
            Name = "p1", DisplayName = "Cross up", PineKind = "alert", PineTitle = "Cross up",
            PineAlertMessage = "Crossed at {{close}}", IsVisible = false,
        });
        config.Components.Add(new ComponentConfig { Name = "p2", DisplayName = "Cross down", PineKind = "alert", PineTitle = "Cross down", IsVisible = false });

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
    public void A_script_alert_offers_only_is_true_with_no_level_and_fills_its_name_and_message()
    {
        var (ctx, _, bus, spoken) = BuildContext();
        var cut = OpenOnScript(ctx, bus);
        Assert.Contains(cut.FindAll("select#alert-component option"), o => o.TextContent == "Cross up (alert condition)");

        cut.Find("select#alert-component").Change("p1");

        Assert.Equal(new[] { "IsTrue" }, Options(cut, "alert-condition"));
        Assert.Empty(cut.FindAll("input#alert-threshold"));
        Assert.Equal("Crossed at {{close}}", cut.Find("input#alert-message").GetAttribute("value"));
        Assert.Equal("Cross up", cut.Find("input#alert-name").GetAttribute("value"));
        string hint = cut.Find("#alert-message-hint").TextContent;
        Assert.StartsWith("Filled in with the script's message. ", hint);
        Assert.Contains("Words in double curly braces", hint);
        // The option read out says the title, so the fill does not say it again; the new field is named.
        var said = Assert.Single(spoken, s => s.StartsWith("Cross up (alert condition).", StringComparison.Ordinal));
        Assert.Contains("Condition changed to Is true", said);
        Assert.Contains("Name filled in. Message filled in from the script.", said);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(said, "Cross up"));
    }

    [Fact]
    public void Adding_it_saves_is_true_and_the_message_and_says_what_it_watches()
    {
        var (ctx, orch, bus, spoken) = BuildContext();
        var cut = OpenOnScript(ctx, bus);
        cut.Find("select#alert-component").Change("p1");

        cut.Find("button[aria-label='Add alert']").Click();

        var added = Assert.Single(orch.Added);
        Assert.Equal(AlertCondition.IsTrue, added.Condition);
        Assert.Equal("Crossed at {{close}}", added.Message);
        Assert.Equal("p1", added.ComponentName);
        Assert.Null(added.Threshold);
        Assert.Contains("Alert Cross up added: BTC/USD Breakout Cross up is true.", spoken);
        // Not filled in again unheard, so a second Add cannot make a twin; the message is back.
        Assert.Equal("", cut.Find("input#alert-name").GetAttribute("value") ?? "");
        Assert.Equal("Crossed at {{close}}", cut.Find("input#alert-message").GetAttribute("value"));
    }

    [Fact]
    public void What_the_user_typed_is_never_replaced_by_the_next_scripts_alert()
    {
        var (ctx, orch, bus, spoken) = BuildContext();
        var cut = OpenOnScript(ctx, bus);
        cut.Find("select#alert-component").Change("p1");
        cut.Find("input#alert-name").Change("My breakout");
        cut.Find("input#alert-message").Change("Broke out at {{close}}");
        cut.Find("select#alert-component").Change("p0");
        spoken.Clear();

        cut.Find("select#alert-component").Change("p2");

        Assert.Contains(spoken, s => s.Contains("Your message kept.", StringComparison.Ordinal));
        Assert.StartsWith("Your own message. ", cut.Find("#alert-message-hint").TextContent);

        Assert.Equal("My breakout", cut.Find("input#alert-name").GetAttribute("value"));
        Assert.Equal("Broke out at {{close}}", cut.Find("input#alert-message").GetAttribute("value"));
        cut.Find("button[aria-label='Add alert']").Click();
        Assert.Equal("Broke out at {{close}}", Assert.Single(orch.Added).Message);
    }

    [Fact]
    public void A_script_alert_with_no_message_saves_none_and_says_condition_met_is_what_it_will_say()
    {
        var (ctx, orch, bus, spoken) = BuildContext();
        var cut = OpenOnScript(ctx, bus);
        cut.Find("select#alert-component").Change("p1");
        spoken.Clear();

        cut.Find("select#alert-component").Change("p2");

        Assert.Equal("", cut.Find("input#alert-message").GetAttribute("value") ?? "");
        Assert.Contains(spoken, s => s.Contains("No message from the script.", StringComparison.Ordinal));
        Assert.Equal("The script gives no message, so this starts empty. If left empty, the alert says condition met. "
                     + "Words in double curly braces, such as {{close}} or {{ticker}}, are replaced with live values when it fires.",
            cut.Find("#alert-message-hint").TextContent);
        cut.Find("button[aria-label='Add alert']").Click();
        Assert.Null(Assert.Single(orch.Added).Message);
    }

    [Fact]
    public void Leaving_a_script_alert_puts_the_condition_back_and_clears_the_name_it_filled_in_aloud()
    {
        var (ctx, _, bus, spoken) = BuildContext();
        var cut = OpenOnScript(ctx, bus);
        cut.Find("select#alert-component").Change("p0");
        cut.Find("select#alert-condition").Change(AlertCondition.CrossesBelow.ToString());
        cut.Find("select#alert-component").Change("p1");
        spoken.Clear();

        cut.Find("select#alert-component").Change("p0");

        Assert.Contains("CrossesBelow", Options(cut, "alert-condition"));
        Assert.Equal("CrossesBelow", cut.Find("select#alert-condition").GetAttribute("value"));
        Assert.Empty(cut.FindAll("input#alert-message"));
        Assert.Equal("", cut.Find("input#alert-name").GetAttribute("value") ?? "");
        Assert.Contains(spoken, s => s.Contains("Condition back to Crosses below.", StringComparison.Ordinal)
                                     && s.Contains("Name cleared.", StringComparison.Ordinal));
    }
}
