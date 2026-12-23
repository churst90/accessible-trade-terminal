using System.Collections.Immutable;
using System.Text.RegularExpressions;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Sdk.Models;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

// The accessibility lead's review of the phase 7 panel: each test is one finding it raised.
public class PinePanelReviewFixesTests
{
    private const string Good = "//@version=6\nindicator(\"Tiny Test\")\nplot(close, \"Close\")\n";
    private const string WithInputs = "//@version=6\nindicator(\"Inputs Test\")\nlen = input.int(14, \"Length\", confirm=true)\nplot(ta.sma(close, len), \"Avg\")\n";

    private static void SeedChart(BlazorTestHarness h)
    {
        var config = new SeriesConfig { Id = "candles", Name = "Candles", FriendlyName = "Candles", IndicatorCode = "" };
        var series = new ChartSeries(config, new SeriesDataBuffer { SeriesId = "candles" });
        var state = WorkspaceState.Initial with
        {
            Identity = new ChartIdentity("Crypto", "kraken", "BTC/USD", "1h"),
            ActiveSeries = ImmutableList.Create(series),
            FocusedSeriesId = "candles",
        };
        h.WorkspaceStore.State.Returns(_ => state);
    }

    private static IRenderedComponent<AccessibleTrader.BlazorClient.Components.CustomScriptsModal> Open(BlazorTestHarness h) =>
        h.OpenModal<AccessibleTrader.BlazorClient.Components.CustomScriptsModal>(bus => bus.Publish(new OpenCustomScriptsEvent()));

    private static int FocusCalls(BlazorTestHarness h, string id) =>
        h.Ctx.JSInterop.Invocations.Count(i => i.Identifier == "accessibleTrader.focusElement" && Equals(i.Arguments[0], id));

    [Fact]
    public void Cancelling_an_add_started_from_the_list_returns_to_the_list_add_button()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        h.PineLibrary.Add(WithInputs);
        var cut = Open(h);

        cut.Find("#pine-open").Click();
        cut.Find("#pine-add").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-modal-name='Set Pine inputs']")));
        cut.Find("#pine-confirm-cancel").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-modal-name='Set Pine inputs']")));
        h.WaitForFocus("pine-add");
    }

    [Fact]
    public void The_delete_question_is_named_and_tied_to_confirm()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        h.PineLibrary.Add(Good);
        var cut = Open(h);
        cut.Find("#pine-open").Click();

        cut.Find("#pine-delete").Click();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("#pine-delete-confirm")));
        var box = cut.Find("#pine-delete-confirm-box");
        Assert.Equal("group", box.GetAttribute("role"));
        Assert.Equal("Confirm deleting Tiny Test", box.GetAttribute("aria-label"));
        string describedBy = cut.Find("#pine-delete-confirm").GetAttribute("aria-describedby")!;
        Assert.StartsWith("Delete Tiny Test?", cut.Find($"#{describedBy}").TextContent);
    }

    [Fact]
    public void The_log_filter_says_how_many_rows_are_left_and_an_empty_level_says_so()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var entry = h.PineLibrary.Add(Good).Entry!;
        long t0 = DateTimeOffset.UtcNow.AddMinutes(-10).ToUnixTimeMilliseconds();
        h.PineLibrary.LogFor(entry.Id).Replace("c1", "BTC/USD", DateTimeOffset.FromUnixTimeMilliseconds(t0).UtcDateTime,
            new List<PineLogMessage> { new(1, t0 + 1000, PineLogLevel.Info, "only info") });
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        cut.Find("#pine-view-log").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#pine-log tbody tr")));

        cut.Find("#pine-log-level").Change("error");
        cut.WaitForAssertion(() => Assert.Equal("No entries at this level.", feedback.Last().Message));
        Assert.Empty(cut.FindAll("#pine-log table"));
        Assert.Equal("No entries at this level.", cut.Find("#pine-log-empty").TextContent);

        cut.Find("#pine-log-level").Change("all");
        cut.WaitForAssertion(() => Assert.Equal("1 entry shown.", feedback.Last().Message));
        Assert.Single(cut.FindAll("#pine-log tbody tr"));
    }

    [Fact]
    public void View_log_on_the_open_log_says_it_again()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        h.PineLibrary.Add(Good);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        cut.Find("#pine-view-log").Click();
        cut.WaitForAssertion(() => Assert.Equal(1, FocusCalls(h, "pine-log-h")));
        feedback.Clear();

        cut.Find("#pine-view-log").Click();
        cut.WaitForAssertion(() => Assert.Contains("Log for Tiny Test: no entries.", feedback.Select(f => f.Message)));
        Assert.Equal(2, FocusCalls(h, "pine-log-h"));
    }

    [Fact]
    public void F8_after_a_strategy_check_says_there_are_no_problems()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        cut.Find("#pine-source").Input("//@version=6\nstrategy(\"S\")\nplot(close)\n");
        cut.Find("#pine-check").Click();
        cut.WaitForAssertion(() => Assert.Equal("Strategies are not supported yet.", feedback.Last().Message));

        cut.Find("#pine-source").KeyDown(new KeyboardEventArgs { Key = "F8" });
        cut.WaitForAssertion(() => Assert.Equal("No problems to go to.", feedback.Last().Message));
    }

    [Fact]
    public void The_Pine_tab_draws_in_theme_colours_and_shows_the_selection_without_colour()
    {
        // A fixed colour cannot follow a light dialog theme, and forced colours strips backgrounds:
        // every colour here comes from the theme, and the selected script differs by more than its background.
        using var h = new BlazorTestHarness();
        SeedChart(h);
        h.PineLibrary.Add(Good);
        h.PineLibrary.Add("//@version=6\nindicator(\"Second\")\nplot(high)\n");
        var cut = Open(h);
        cut.Find("#pine-open").Click();
        cut.Find("#pine-delete").Click();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("#pine-delete-confirm-box")));

        var hex = new Regex("#[0-9a-fA-F]{3,8}\\b");
        var styled = cut.FindAll("[role='tablist'], [role='tablist'] *, #pine-tabpanel [style]");
        Assert.NotEmpty(styled);
        foreach (var el in styled)
            Assert.False(hex.IsMatch(el.GetAttribute("style") ?? ""), $"{el.Id}: {el.GetAttribute("style")}");

        static string WithoutBackground(string style) =>
            string.Join(";", style.Split(';').Select(s => s.Trim()).Where(s => s.Length > 0 && !s.StartsWith("background")));
        var options = cut.FindAll("[role='option']");
        var selected = options.Single(o => o.GetAttribute("aria-selected") == "true");
        var other = options.Single(o => o.GetAttribute("aria-selected") == "false");
        Assert.NotEqual(WithoutBackground(other.GetAttribute("style")!), WithoutBackground(selected.GetAttribute("style")!));
    }
}
