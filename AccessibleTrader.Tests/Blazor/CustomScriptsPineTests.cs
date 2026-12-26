using System.Collections.Immutable;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Sdk.Models;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

public class CustomScriptsPineTests
{
    private const string Good = "//@version=6\nindicator(\"Tiny Test\", overlay=true)\nplot(close, \"Close\")\nhline(70, \"Overbought\", color=color.red)\n";

    private static void SeedChart(BlazorTestHarness h)
    {
        var config = new SeriesConfig { Id = "candles", Name = "Candles", FriendlyName = "Candles" };
        var series = new ChartSeries(config, new SeriesDataBuffer { SeriesId = "candles" });
        var state = WorkspaceState.Initial with
        {
            Identity = new ChartIdentity("Crypto", "kraken", "BTC/USD", "1h"),
            ActiveSeries = ImmutableList.Create(series),
            FocusedSeriesId = "candles",
        };
        h.WorkspaceStore.State.Returns(_ => state);
    }

    private static IRenderedComponent<AccessibleTrader.BlazorClient.Components.CustomScriptsModal>
        Open(BlazorTestHarness h) =>
        h.OpenModal<AccessibleTrader.BlazorClient.Components.CustomScriptsModal>(
            bus => bus.Publish(new OpenCustomScriptsEvent()));

    private static string Status(IRenderedFragment cut) => cut.Find("#pine-status").TextContent.Trim();

    private static void InputSource(IRenderedFragment cut, string source) =>
        cut.Find("#pine-source").Input(source);

    private static void PressF8(IRenderedFragment cut, bool shift = false) =>
        cut.Find("#pine-source").KeyDown(new KeyboardEventArgs { Key = "F8", ShiftKey = shift });

    [Fact]
    public void First_open_selects_Pine_tab_and_tab_keys_move_home_and_end()
    {
        using var h = new BlazorTestHarness();
        var cut = Open(h);
        Assert.Equal("true", cut.Find("#pine-tab").GetAttribute("aria-selected"));
        Assert.Equal("false", cut.Find("#cs-tab").GetAttribute("aria-selected"));

        cut.Find("#pine-tab").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("#cs-tab").GetAttribute("aria-selected")));
        h.WaitForFocus("cs-tab");

        cut.Find("#cs-tab").KeyDown(new KeyboardEventArgs { Key = "Home" });
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("#pine-tab").GetAttribute("aria-selected")));
        h.WaitForFocus("pine-tab");

        cut.Find("#pine-tab").KeyDown(new KeyboardEventArgs { Key = "End" });
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("#cs-tab").GetAttribute("aria-selected")));
        h.WaitForFocus("cs-tab");
    }

    [Fact]
    public async Task Second_open_keeps_the_last_used_tab()
    {
        using var h = new BlazorTestHarness();
        var cut = Open(h);
        await cut.InvokeAsync(() => cut.Find("#cs-tab").Click());
        await cut.InvokeAsync(() => cut.Find("#cs-close").Click());

        await cut.InvokeAsync(() => h.EventBus.Publish(new OpenCustomScriptsEvent()));
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("#cs-tab").GetAttribute("aria-selected")));
    }

    [Fact]
    public void Check_pass_speaks_counts_and_shows_what_it_draws()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);

        InputSource(cut, Good);
        cut.Find("#pine-check").Click();

        var said = Assert.Single(feedback);
        Assert.Equal(FeedbackType.StateChange, said.Type);
        Assert.Equal("Tiny Test, version 6 indicator: 1 plot, 1 level. Ready to add.", said.Message);
        Assert.Equal(said.Message, Status(cut));
        Assert.Contains("Check result", cut.Find("#pine-report").TextContent);
        Assert.Contains("1 plot: Close", cut.Find("#pine-report").TextContent);
        Assert.Empty(cut.FindAll("[aria-live], [role=status], [role=alert]"));
        Assert.Null(cut.Find("#pine-add").GetAttribute("aria-disabled"));
    }

    [Fact]
    public void Check_says_what_a_script_draws_and_adds_a_drawing_only_script()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);

        InputSource(cut, Good + "label.new(bar_index, high, \"Hi\")\n");
        cut.Find("#pine-check").Click();
        Assert.Equal("Tiny Test, version 6 indicator: 1 plot, 1 level, draws labels. Ready to add.",
            feedback.Last().Message);

        InputSource(cut, Good + "t = table.new(position.top_right, 1, 1)\nb = box.new(0, 1, 1, 0)\nl = line.new(0, 1, 1, 2)\n");
        cut.Find("#pine-check").Click();
        Assert.Equal("Tiny Test, version 6 indicator: 1 plot, 1 level, draws lines, boxes and tables. Ready to add.",
            feedback.Last().Message);

        InputSource(cut, "//@version=6\nindicator(\"Only Labels\", overlay=true)\nlabel.new(bar_index, high, \"Hi\")\n");
        cut.Find("#pine-check").Click();
        Assert.Equal("Only Labels, version 6 indicator: draws labels. Ready to add.", feedback.Last().Message);
    }

    // Item 1 part 6 (2026-12-26, the accessibility lead's wording): the count says where its list is, the
    // list names each symbol as written and each conversion in words, and the trial-run caveat is always shown.
    [Fact]
    public void Check_names_the_other_symbols_and_conversions_a_script_reads()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);

        InputSource(cut, "//@version=6\nindicator(\"Compare\")\n" +
            "eth = request.security(\"BINANCE:ETHUSDT\", \"D\", close, currency = currency.EUR)\n" +
            "sol = request.security(\"SOLUSDT\", \"D\", close)\n" +
            "own = request.security(syminfo.tickerid, \"D\", close, currency = currency.EUR)\n" +
            "gbp = request.security(syminfo.tickerid, \"W\", close, currency = currency.GBP)\n" +
            "plot(eth + sol + own + gbp, \"Sum\")\n");
        cut.Find("#pine-check").Click();

        Assert.Equal("Compare, version 6 indicator: 1 plot, reads 2 other symbols, converts to EUR and GBP, " +
                     "listed under Other symbols and rates. Ready to add.", feedback.Last().Message);
        var report = cut.Find("#pine-report");
        var heading = report.QuerySelectorAll("h4").Single(e => e.TextContent == "Other symbols and rates");
        var list = heading.NextElementSibling!;
        Assert.Equal("UL", list.TagName);
        Assert.Equal(new[]
        {
            "BINANCE:ETHUSDT",
            "SOLUSDT",
            "Rates from USDT to EUR, read from a currency pair such as USDTEUR",
            "Rates from the chart's currency to EUR, read from a currency pair",
            "Rates from the chart's currency to GBP, read from a currency pair",
        }, list.QuerySelectorAll("li").Select(li => li.TextContent.Trim()));
        var caveat = list.NextElementSibling!;
        Assert.Equal("P", caveat.TagName);
        Assert.Equal("When the script runs on a chart, each symbol comes from the first connected venue that lists it, " +
                     "and you hear which one. This list comes from a trial run, so a symbol chosen by an input you " +
                     "change is found later, when the script runs.", caveat.TextContent.Trim());
        var drawn = report.QuerySelectorAll("h4").Single(e => e.TextContent == "What it draws").NextElementSibling!;
        Assert.Contains("reads 2 other symbols", drawn.TextContent);
        Assert.Contains("converts to EUR and GBP", drawn.TextContent);
        Assert.Empty(cut.FindAll("[aria-live], [role=status], [role=alert]"));

        // Checking again without an edit lists each item once, not twice.
        cut.Find("#pine-check").Click();
        Assert.Equal(5, cut.Find("#pine-report").QuerySelectorAll("h4").Single(e => e.TextContent == "Other symbols and rates")
            .NextElementSibling!.QuerySelectorAll("li").Length);

        // A script reading only its own symbol has no Other symbols section, and editing clears it.
        InputSource(cut, Good);
        Assert.Empty(cut.FindAll("#pine-report"));
        cut.Find("#pine-check").Click();
        Assert.DoesNotContain(cut.Find("#pine-report").QuerySelectorAll("h4"), e => e.TextContent == "Other symbols and rates");
        Assert.DoesNotContain("other symbol", feedback.Last().Message);
    }

    [Fact]
    public void Check_problems_show_buttons_without_aria_label_and_a_one_sentence_status()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);

        InputSource(cut, "//@version=6\nindicator(\"Broken\")\nplot(\n");
        cut.Find("#pine-check").Click();

        var said = Assert.Single(feedback);
        Assert.Equal(FeedbackType.Error, said.Type);
        Assert.StartsWith("1 problem. It is on line ", said.Message);
        Assert.EndsWith(". Press F8 in the source field to go to it.", said.Message);
        Assert.Equal(said.Message, Status(cut));
        var button = cut.Find("#pine-report li button");
        Assert.Contains("Line 3, column", button.TextContent);
        Assert.Null(button.GetAttribute("aria-label"));
        Assert.Contains("Problems (1)", cut.Find("#pine-report").TextContent);
        Assert.Equal("H3", cut.Find("#pine-report-h").TagName);
        Assert.Equal("Problems (1)", cut.Find("#pine-report h4").TextContent.Trim());
        Assert.Null(cut.Find("#pine-add").GetAttribute("aria-disabled"));
    }

    [Fact]
    public void Empty_check_speaks_boundary_and_focuses_source()
    {
        using var h = new BlazorTestHarness();
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);

        cut.Find("#pine-check").Click();

        var said = Assert.Single(feedback);
        Assert.Equal(FeedbackType.Boundary, said.Type);
        Assert.Equal("Nothing to check.", said.Message);
        h.WaitForFocus("pine-source");
    }

    [Fact]
    public void Strategy_check_is_refused()
    {
        using var h = new BlazorTestHarness();
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);

        InputSource(cut, "//@version=6\nstrategy(\"S\")\nplot(close)\n");
        cut.Find("#pine-check").Click();

        var said = Assert.Single(feedback);
        Assert.Equal(FeedbackType.Error, said.Type);
        Assert.Equal("Strategies are not supported yet.", said.Message);
    }

    [Fact]
    public void Editing_after_check_removes_report_and_status_and_blocks_add()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var cut = Open(h);
        InputSource(cut, Good);
        cut.Find("#pine-check").Click();
        Assert.NotEmpty(cut.FindAll("#pine-report"));

        cut.Find("#pine-source").Input(Good + " ");

        Assert.Empty(cut.FindAll("#pine-report"));
        Assert.Equal("", Status(cut));
        Assert.Null(cut.Find("#pine-add").GetAttribute("aria-disabled"));
    }

    [Fact]
    public void Problem_button_moves_caret_and_speaks_line_column_reason()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        InputSource(cut, "//@version=6\nindicator(\"Broken\")\nplot(\n");
        cut.Find("#pine-check").Click();
        feedback.Clear();

        cut.Find("#pine-report li button").Click();

        cut.WaitForAssertion(() => Assert.Contains(feedback, f => (f.Message ?? "").StartsWith("Line 3, column ")));
        Assert.Contains(h.Ctx.JSInterop.Invocations,
            i => i.Identifier == "accessibleTrader.setSelectionRange");
        h.WaitForFocus("pine-source");
    }

    [Fact]
    public void F8_moves_problems_without_wrapping_and_shift_goes_back()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        InputSource(cut, "//@version=6\nindicator(\"Two\")\nplot(nope)\nplot(alpha)\n");
        cut.Find("#pine-check").Click();
        feedback.Clear();

        PressF8(cut);
        cut.WaitForAssertion(() => Assert.Contains(feedback, f => (f.Message ?? "").StartsWith("Problem 1 of 2.")));

        PressF8(cut);
        cut.WaitForAssertion(() => Assert.Contains(feedback, f => (f.Message ?? "").StartsWith("Problem 2 of 2.")));

        feedback.Clear();
        PressF8(cut);
        cut.WaitForAssertion(() =>
        {
            var last = feedback.Last();
            Assert.Equal(FeedbackType.Boundary, last.Type);
            Assert.Equal("Last problem.", last.Message);
        });

        feedback.Clear();
        PressF8(cut, shift: true);
        cut.WaitForAssertion(() => Assert.Contains(feedback, f => (f.Message ?? "").StartsWith("Problem 1 of 2.")));

        feedback.Clear();
        PressF8(cut, shift: true);
        cut.WaitForAssertion(() =>
        {
            var last = feedback.Last();
            Assert.Equal(FeedbackType.Boundary, last.Type);
            Assert.Equal("First problem.", last.Message);
        });
    }

    [Fact]
    public void F8_starts_from_where_the_caret_is_now()
    {
        // The caret is the user's: after F8 reached problem 2, Ctrl+Home puts it at the top, and
        // F8 goes to problem 1 again rather than on from where F8 last left it.
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        InputSource(cut, "//@version=6\nindicator(\"Two\")\nplot(nope)\nplot(alpha)\n");
        cut.Find("#pine-check").Click();
        PressF8(cut);
        cut.WaitForAssertion(() => Assert.StartsWith("Problem 1 of 2.", feedback.Last().Message));
        PressF8(cut);
        cut.WaitForAssertion(() => Assert.StartsWith("Problem 2 of 2.", feedback.Last().Message));

        h.SetCaret(0);
        PressF8(cut);
        cut.WaitForAssertion(() => Assert.StartsWith("Problem 1 of 2.", feedback.Last().Message));
    }

    [Fact]
    public void F8_before_a_check_or_after_an_edit_says_check_first()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        InputSource(cut, Good);

        PressF8(cut);
        cut.WaitForAssertion(() => Assert.Contains(feedback, f => f.Message == "Check the script first."));

        feedback.Clear();
        cut.Find("#pine-check").Click();
        feedback.Clear();
        cut.Find("#pine-source").Input(Good + "x");
        PressF8(cut);
        cut.WaitForAssertion(() => Assert.Contains(feedback, f => f.Message == "Check the script first."));
    }
}
