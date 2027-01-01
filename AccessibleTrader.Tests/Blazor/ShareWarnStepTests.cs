// The desktop app's Share dialog: "What to include", the warning step "Check before you share" and
// the blocked state (the accessibility lead's S10 rules). The website's panel says HasShareOptions is
// false and keeps its flow, which the last test pins.

using AccessibleTrader.BlazorClient.Components;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Sharing;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

public sealed class ShareWarnStepTests
{
    private static ShareReason Confirm(string text, string? spoken = null) => new(ShareReasonKind.Pine, text, true, spoken);
    private static ShareReason Note(string text) => new(ShareReasonKind.LeftOutCustom, text, false);

    private static ShareCheckResult Result(params ShareReason[] reasons) => new() { Reasons = reasons };

    private static ShareCheckResult Blocked(string text) =>
        new() { Blocked = true, Reasons = [new ShareReason(ShareReasonKind.MyDataChart, text, false)] };

    private sealed class Page : IDisposable
    {
        public TestContext Ctx { get; } = new();
        public IEventBus Bus { get; } = new EventBus();
        public ILinkedChartsPanel Panel { get; } = Substitute.For<ILinkedChartsPanel>();
        public List<AnnouncementEvent> Said { get; } = new();
        public LinkedSharePanel? Front;
        public List<ShareOptions> Started { get; } = new();
        public int Prepared;

        public Page(Func<ShareOptions, ShareCheckResult> check, string? problem = null)
        {
            Panel.HasShareOptions.Returns(true);
            Panel.FrontLabel.Returns("BTCUSDT 1h on kraken");
            Panel.FrontLeftOut.Returns(Array.Empty<string>());
            Panel.FrontShare.Returns(_ => Front);
            Panel.CheckShare(Arg.Any<ShareOptions>()).Returns(c => check(c.Arg<ShareOptions>()));
            Panel.PrepareShareAsync(Arg.Any<ShareOptions>()).Returns(c =>
            {
                Prepared++;
                return Task.FromResult(new SharePrepared(problem, problem == null ? check(c.Arg<ShareOptions>()) : null));
            });
            Panel.StartSharingAsync(Arg.Any<ShareOptions>()).Returns(c =>
            {
                Started.Add(c.Arg<ShareOptions>());
                Front = new LinkedSharePanel("https://example.test/terminal/s/abc", DateTimeOffset.UtcNow, -1, []);
                return Task.FromResult<string?>(null);
            });
            Ctx.Services.AddSingleton(Bus);
            Ctx.Services.AddSingleton(Panel);
            Ctx.JSInterop.SetupVoid("accessibleTrader.focusElement", _ => true).SetVoidResult();
            Ctx.JSInterop.SetupVoid("accessibleTrader.setSelectionRange", _ => true).SetVoidResult();
            Bus.Subscribe<AnnouncementEvent>(a => { lock (Said) Said.Add(a); });
        }

        public void Publish<T>(IRenderedFragment cut, T e) => cut.InvokeAsync(() => Bus.Publish(e)).GetAwaiter().GetResult();

        public string? LastFocus => Calls("accessibleTrader.focusElement").Select(a => a[0] as string).LastOrDefault();

        public List<IReadOnlyList<object?>> Calls(string identifier)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    return Ctx.JSInterop.Invocations.Where(i => i.Identifier == identifier)
                        .Select(i => (IReadOnlyList<object?>)i.Arguments.ToList()).ToList();
                }
                catch (InvalidOperationException) when (attempt < 100) { Thread.Yield(); }
            }
        }

        public void WaitFocus(string id) =>
            Assert.True(SpinWait.SpinUntil(() => LastFocus == id, TimeSpan.FromSeconds(10)),
                $"Focus was sent last to '{LastFocus}', not '{id}'.");

        public void Wait(Func<bool> done, string what) =>
            Assert.True(SpinWait.SpinUntil(() => { try { return done(); } catch (InvalidOperationException) { return false; } },
                TimeSpan.FromSeconds(10)), what);

        public void WaitSaid(string message) =>
            Wait(() => Heard().Any(a => a.Message == message), $"Never said: {message}");

        public List<AnnouncementEvent> Heard() { lock (Said) return Said.ToList(); }

        public void Dispose() => Ctx.Dispose();
    }

    private static IRenderedComponent<ShareChartModal> Open(Page page)
    {
        var cut = page.Ctx.RenderComponent<ShareChartModal>();
        page.Publish(cut, new OpenShareDialogEvent());
        return cut;
    }

    private static readonly Func<ShareOptions, ShareCheckResult> TwoThings = _ => Result(
        Confirm("Your Pine scripts will be shared: A. Only their values go, not the code.", "Pine scripts A."),
        Confirm("Prices come from Gemini, your own feed. Everyone with the link sees them. Check that Gemini allows this."),
        Note("Left out, My Data is off: Z."));

    // ── The first step ──────────────────────────────────────────────────────────

    [Fact]
    public void The_first_step_offers_what_to_include_before_the_Share_button_with_a_summary()
    {
        using var page = new Page(TwoThings);
        var cut = Open(page);

        page.WaitFocus("share-start");
        Assert.Equal("What to include", cut.Find("fieldset legend").TextContent);
        var boxes = cut.FindAll("fieldset input[type=checkbox]");
        Assert.Equal(2, boxes.Count);
        Assert.True(boxes[0].HasAttribute("checked"));
        Assert.False(boxes[1].HasAttribute("checked"));
        Assert.Contains("Include custom indicators", cut.Find("fieldset").TextContent);
        Assert.Contains("Include My Data", cut.Find("fieldset").TextContent);
        Assert.Equal("2 things to check.", cut.Find("#share-summary").TextContent);
        // Plain notes are a list on this step, in place of the website's "Left out: ... (scripts are not shared)." paragraph.
        Assert.Equal("Left out", cut.Find("ul#share-notes").GetAttribute("aria-label"));
        Assert.Single(cut.FindAll("ul#share-notes li"));
        var html = cut.Markup;
        Assert.True(html.IndexOf("What to include", StringComparison.Ordinal) < html.IndexOf("id=\"share-start\"", StringComparison.Ordinal));
        Assert.Empty(page.Started);
    }

    [Fact]
    public void Nothing_to_check_and_one_thing_read_right_and_a_clean_chart_shares_straight_away()
    {
        using var page = new Page(_ => Result(Note("Left out, custom indicators are off: X.")));
        var cut = Open(page);
        Assert.Equal("Nothing to check.", cut.Find("#share-summary").TextContent);

        cut.Find("#share-start").Click();
        page.WaitFocus("share-link");
        Assert.Empty(cut.FindAll("#share-anyway"));
        Assert.Single(page.Started);
        page.WaitSaid("Shared. The link is selected.");
    }

    // ── The warning step ────────────────────────────────────────────────────────

    [Fact]
    public void Pressing_Share_with_things_to_check_opens_the_warning_with_the_heading_focused_and_one_line_said()
    {
        using var page = new Page(TwoThings);
        var cut = Open(page);
        page.WaitFocus("share-start");

        cut.Find("#share-start").Click();
        page.WaitFocus("share-title");

        var box = cut.Find(".modal-content");
        Assert.Equal("alertdialog", box.GetAttribute("role"));
        Assert.Equal("share-about", box.GetAttribute("aria-describedby"));
        Assert.Equal("Check before you share", cut.Find("h2#share-title").TextContent);
        Assert.Equal("-1", cut.Find("h2#share-title").GetAttribute("tabindex"));
        Assert.Equal("Anyone with the link will see this chart. Please check these first.", cut.Find("#share-about").TextContent);
        Assert.Equal("Things to check", cut.Find("ul#share-reasons").GetAttribute("aria-label"));
        Assert.Equal(2, cut.FindAll("ul#share-reasons li").Count);
        Assert.Equal("Left out", cut.Find("ul#share-notes").GetAttribute("aria-label"));

        // Cancel is the first button in Tab order, Share anyway the second; nothing has been shared.
        var buttons = cut.FindAll(".modal-content button");
        Assert.Equal("share-confirm-cancel,share-anyway", string.Join(",", buttons.Select(b => b.Id)));
        Assert.Equal("Cancel", buttons[0].TextContent);
        Assert.Equal("Share anyway", buttons[1].TextContent);
        Assert.Empty(page.Started);

        // One line, not interrupting, not the title again.
        page.Wait(() => page.Heard().Any(a => a.Message.Contains("things to check")), "the line is said");
        var lines = page.Heard().Where(a => a.Message.Contains("things to check")).ToList();
        var line = Assert.Single(lines);
        Assert.False(line.Interrupt);
        Assert.Equal(SpeechChannel.Interface, line.Channel);
        Assert.StartsWith("2 things to check. Pine scripts A. Prices come from Gemini", line.Message);
        Assert.DoesNotContain("Check before you share", line.Message);
    }

    [Fact]
    public void The_spoken_line_is_capped_at_three_reasons_and_counts_the_rest()
    {
        using var page = new Page(_ => Result(
            Confirm("One."), Confirm("Two."), Confirm("Three."), Confirm("Four."), Confirm("Five.")));
        var cut = Open(page);
        cut.Find("#share-start").Click();
        page.WaitFocus("share-title");

        page.WaitSaid("5 things to check. One. Two. Three. And 2 more in the dialog.");
        Assert.Equal(5, cut.FindAll("ul#share-reasons li").Count);   // the screen keeps them all
    }

    [Fact]
    public void One_thing_reads_as_one_thing()
    {
        using var page = new Page(_ => Result(Confirm("Only this.")));
        var cut = Open(page);
        cut.Find("#share-start").Click();
        page.WaitFocus("share-title");
        page.WaitSaid("1 thing to check. Only this.");
    }

    [Fact]
    public void Share_anyway_shares_with_the_chosen_options_and_selects_the_link()
    {
        using var page = new Page(TwoThings);
        var cut = Open(page);
        cut.Find("#share-opt-mydata").Change(true);
        cut.Find("#share-start").Click();
        page.WaitFocus("share-title");

        cut.Find("#share-anyway").Click();
        page.WaitFocus("share-link");
        var started = Assert.Single(page.Started);
        Assert.True(started.IncludeMyData);
        Assert.True(started.IncludeCustomIndicators);
        page.WaitSaid("Shared. The link is selected.");
    }

    [Fact]
    public void Cancel_goes_back_to_the_first_step_and_Escape_does_the_same_then_closes()
    {
        using var page = new Page(TwoThings);
        var cut = Open(page);
        cut.Find("#share-start").Click();
        page.WaitFocus("share-title");

        cut.Find("#share-confirm-cancel").Click();
        Assert.Equal("dialog", cut.Find(".modal-content").GetAttribute("role"));
        Assert.Equal("Share this chart", cut.Find("h2").TextContent);
        page.WaitFocus("share-start");
        Assert.Empty(page.Started);

        cut.Find("#share-start").Click();
        page.WaitFocus("share-title");
        page.Publish(cut, new CloseTopModalEvent("Share"));
        Assert.Equal("Share this chart", cut.Find("h2").TextContent);   // first Escape: back
        page.Publish(cut, new CloseTopModalEvent("Share"));
        Assert.Empty(cut.FindAll(".modal-content"));                    // second: closed
    }

    // ── Blocked ─────────────────────────────────────────────────────────────────

    [Fact]
    public void A_blocked_chart_stays_on_the_first_step_with_the_reason_in_the_dialog_and_no_way_to_share()
    {
        const string reason = "This chart is your own imported data. Turn on Include My Data to share it.";
        using var page = new Page(o => o.IncludeMyData ? Result() : Blocked(reason));
        var cut = Open(page);

        page.WaitFocus("share-title");
        var p = cut.Find("p#share-blocked");
        Assert.Null(p.GetAttribute("role"));
        Assert.Equal(reason, p.TextContent);
        Assert.Empty(cut.FindAll("#share-start"));
        Assert.Empty(cut.FindAll("#share-anyway"));
        Assert.Equal("share-close", string.Join(",", cut.FindAll(".modal-content button").Select(b => b.Id)));
        page.WaitSaid(reason);
        Assert.Single(page.Heard(), a => a.Message == reason);

        // Turning My Data on lifts it, and the Share button is back.
        cut.Find("#share-opt-mydata").Change(true);
        Assert.Single(cut.FindAll("#share-start"));
        Assert.Empty(cut.FindAll("#share-blocked"));
    }

    // ── A problem before the check ───────────────────────────────────────────────

    [Fact]
    public void A_problem_is_shown_and_focus_returns_to_Share_but_the_dialog_does_not_say_it_again()
    {
        const string signedOut = "Sharing needs an account. Sign in under Settings, then Account.";
        using var page = new Page(TwoThings, problem: signedOut);
        var cut = Open(page);
        page.WaitFocus("share-start");

        cut.Find("#share-start").Click();
        page.Wait(() => cut.FindAll("#share-problem").Count == 1, "the problem shows");
        Assert.Equal(signedOut, cut.Find("#share-problem").TextContent);
        Assert.Empty(cut.FindAll("#share-anyway"));         // no warning step
        Assert.Equal("Share this chart", cut.Find("h2").TextContent);
        page.WaitFocus("share-start");
        Assert.Empty(page.Started);
        // The panel said it (on the service's own path); a second copy here would be said twice.
        Assert.DoesNotContain(page.Heard(), a => a.Message == signedOut);
    }

    // ── What to include ─────────────────────────────────────────────────────────

    [Fact]
    public void Changing_the_boxes_reruns_the_check_and_speaks_once_per_burst_without_moving_focus()
    {
        using var page = new Page(o => Result(Enumerable.Range(0, o.IncludeMyData ? 1 : 2).Select(i => Confirm("R" + i)).ToArray()));
        var cut = Open(page);
        page.WaitFocus("share-start");
        int focusCalls = page.Calls("accessibleTrader.focusElement").Count;

        var my = cut.Find("#share-opt-mydata");
        my.Change(true);
        cut.Find("#share-opt-mydata").Change(false);
        cut.Find("#share-opt-mydata").Change(true);
        Assert.Equal("1 thing to check.", cut.Find("#share-summary").TextContent);

        page.Wait(() => page.Heard().Any(a => a.Message == "1 thing to check."), "the result is spoken");
        Thread.Sleep(600);
        var said = page.Heard().Where(a => a.Message.EndsWith("to check.") || a.Message == "Nothing to check.").ToList();
        var one = Assert.Single(said);
        Assert.True(one.Interrupt);
        Assert.Equal(SpeechChannel.Interface, one.Channel);
        Assert.Equal(focusCalls, page.Calls("accessibleTrader.focusElement").Count);
    }

    // ── Follow-up rules (accessibility lead, blocked reasons and problems) ───────

    private const string Reason = "This chart is your own imported data. Turn on Include My Data to share it.";

    private static int TimesSaid(Page page, string text) => page.Heard().Count(a => a.Message == text);

    private static void NoAlertOrLive(IRenderedFragment cut)
    {
        Assert.Empty(cut.FindAll("[role=alert]"));
        Assert.Empty(cut.FindAll("[role=status]"));
        Assert.DoesNotContain("aria-live", cut.Markup);
    }

    [Fact]
    public void The_blocked_reason_is_said_once_when_the_dialog_opens()
    {
        using var page = new Page(_ => Blocked(Reason));
        var cut = Open(page);
        page.WaitFocus("share-title");
        page.WaitSaid(Reason);
        Thread.Sleep(500);
        Assert.Equal(1, TimesSaid(page, Reason));
        NoAlertOrLive(cut);
    }

    [Fact]
    public void The_blocked_reason_is_said_once_when_Share_is_pressed_on_a_chart_that_changed()
    {
        bool blocked = false;
        using var page = new Page(_ => blocked ? Blocked(Reason) : Result());
        var cut = Open(page);
        page.WaitFocus("share-start");
        blocked = true;   // the chart changed between opening and pressing Share
        cut.Find("#share-start").Click();
        page.WaitFocus("share-title");
        page.WaitSaid(Reason);
        Thread.Sleep(500);
        Assert.Equal(1, TimesSaid(page, Reason));
        NoAlertOrLive(cut);
        // Guard for the service's last line: nothing was shared, and the reason is on screen.
        Assert.Empty(page.Started);
        Assert.Equal(Reason, cut.Find("#share-blocked").TextContent);
        Assert.Empty(cut.FindAll("#share-start"));
        Assert.Equal("share-title", page.LastFocus);
    }

    [Fact]
    public void The_blocked_reason_is_said_once_when_a_box_change_blocks_the_chart()
    {
        bool blocked = false;
        using var page = new Page(_ => blocked ? Blocked(Reason) : Result());
        var cut = Open(page);
        page.WaitFocus("share-start");
        blocked = true;
        cut.Find("#share-opt-custom").Change(false);
        page.WaitSaid(Reason);
        Thread.Sleep(600);
        Assert.Equal(1, TimesSaid(page, Reason));
        NoAlertOrLive(cut);
    }

    [Fact]
    public void A_problem_left_from_an_earlier_press_does_not_come_back_after_Cancel_from_the_warning()
    {
        using var page = new Page(TwoThings);
        page.Panel.PrepareShareAsync(Arg.Any<ShareOptions>()).Returns(
            _ => Task.FromResult(new SharePrepared("Sign in to share.", null)),
            _ => Task.FromResult(new SharePrepared(null, TwoThings(new ShareOptions()))));
        var cut = Open(page);
        cut.Find("#share-start").Click();
        page.Wait(() => cut.FindAll("#share-problem").Count == 1, "the problem is shown");
        cut.Find("#share-start").Click();
        page.WaitFocus("share-title");
        cut.Find("#share-confirm-cancel").Click();
        page.WaitFocus("share-start");
        Assert.Empty(cut.FindAll("#share-problem"));
    }

    [Fact]
    public void A_failed_new_link_is_shown_on_the_shared_step_and_said_only_by_the_panel()
    {
        using var page = new Page(TwoThings);
        page.Front = new LinkedSharePanel("https://example.test/terminal/s/abc", DateTimeOffset.UtcNow, -1, []);
        page.Panel.NewLinkAsync().Returns(_ => Task.FromResult<string?>("The sharing service is not reachable."));
        var cut = Open(page);
        page.WaitFocus("share-link");
        cut.Find("#share-new").Click();
        page.WaitFocus("share-confirm-cancel");
        cut.FindAll(".modal-content button").Single(b => b.TextContent == "Make a new link").Click();
        page.Wait(() => cut.FindAll("#share-problem").Count == 1, "the problem is shown");
        Assert.Equal("The sharing service is not reachable.", cut.Find("#share-problem").TextContent);
        Thread.Sleep(300);
        Assert.DoesNotContain(page.Heard(), a => a.Message.Contains("not reachable"));   // the panel says it, not the dialog
    }

    [Fact]
    public void A_failed_Share_anyway_moves_focus_to_Share_before_the_panel_speaks()
    {
        using var page = new Page(TwoThings);
        string? focusAtStart = null;
        page.Panel.StartSharingAsync(Arg.Any<ShareOptions>()).Returns(_ =>
        {
            focusAtStart = page.LastFocus;
            return Task.FromResult<string?>("The sharing service is not reachable.");
        });
        var cut = Open(page);
        cut.Find("#share-start").Click();
        page.WaitFocus("share-title");
        cut.Find("#share-anyway").Click();
        page.Wait(() => focusAtStart != null, "the panel was asked to share");
        Assert.Equal("share-start", focusAtStart);
        page.Wait(() => cut.FindAll("#share-problem").Count == 1, "the problem is shown");
        Assert.Equal("The sharing service is not reachable.", cut.Find("#share-problem").TextContent);
        Assert.Equal("share-start", page.LastFocus);
    }

    // ── Markup rules ────────────────────────────────────────────────────────────

    [Fact]
    public void No_step_of_the_dialog_has_an_aria_live_region()
    {
        using var page = new Page(TwoThings);
        var cut = Open(page);
        Assert.DoesNotContain("aria-live", cut.Markup);
        cut.Find("#share-start").Click();
        page.WaitFocus("share-title");
        Assert.DoesNotContain("aria-live", cut.Markup);
        cut.Find("#share-anyway").Click();
        page.WaitFocus("share-link");
        Assert.DoesNotContain("aria-live", cut.Markup);
        Assert.DoesNotContain("people are watching", cut.Markup);   // who is watching is not known here
    }

    [Fact]
    public void The_website_panel_keeps_its_flow_with_no_options_and_no_warning_step()
    {
        using var page = new Page(TwoThings);
        page.Panel.HasShareOptions.Returns(false);
        page.Panel.StartSharingAsync().Returns(_ =>
        {
            page.Front = new LinkedSharePanel("https://example.test/terminal/s/abc", DateTimeOffset.UtcNow, 0, []);
            return Task.FromResult<string?>(null);
        });
        var cut = Open(page);
        page.WaitFocus("share-start");
        Assert.Empty(cut.FindAll("fieldset"));
        Assert.Empty(cut.FindAll("#share-summary"));

        cut.Find("#share-start").Click();
        page.WaitFocus("share-link");
        Assert.Equal(0, page.Prepared);
        Assert.Empty(cut.FindAll("#share-anyway"));
    }
}
