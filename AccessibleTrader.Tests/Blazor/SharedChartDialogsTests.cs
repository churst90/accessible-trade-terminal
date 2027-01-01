// The website's Share, update log and Remote assistance dialogs and the running-session region
// (docs/SHARED_CHARTS_DESIGN.md, piece 5, the accessibility lead's rules 1 to 7 and 9): where
// focus lands, what is said once, the questions asked in place, Deny first, and nothing at all on
// the download, which has no ILinkedChartsPanel.

using AccessibleTrader.BlazorClient.Components;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Sharing;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace AccessibleTrader.Tests.Blazor;

/// <summary>The hosted page's dialogs' side, scripted (also seeds ModalCatalog).</summary>
internal sealed class FakeLinkedChartsPanel : ILinkedChartsPanel
{
    public LinkedFollowPanel? FrontFollowed { get; set; }
    public Task<SharedOpen> OpenShareAsync(string shareId) => Task.FromResult(new SharedOpen(false, "Not in these tests."));

    public event Action? Changed;
    public LinkedSharePanel? FrontShare { get; set; }
    public string FrontLabel { get; set; } = "BTCUSDT 1h on kraken";
    public IReadOnlyList<string> FrontLeftOut { get; set; } = Array.Empty<string>();
    public RemotePanel Remote { get; set; } = RemotePanel.Off;
    public List<LinkedLogEntry> Log { get; } = new();
    public string? StartRefusal { get; set; }
    public string HelpSaid { get; set; } = "That ID is not right.";
    public string? AskRefusal { get; set; }
    public List<bool> Answers { get; } = new();
    public int Stopped { get; private set; }
    public int Ended { get; private set; }

    public Task<string?> StartSharingAsync()
    {
        if (StartRefusal == null)
            FrontShare = new LinkedSharePanel("https://example.test/terminal/s/abc123", DateTimeOffset.UtcNow.AddMinutes(-12), 2, Array.Empty<string>());
        return Task.FromResult(StartRefusal);
    }
    public void StopSharing() { Stopped++; FrontShare = null; }
    public Task<string?> NewLinkAsync() => Task.FromResult<string?>(null);
    public IReadOnlyList<LinkedLogEntry> FrontLog() => Log;
    public Task<string?> AskForHelpAsync()
    {
        if (AskRefusal != null) return Task.FromResult<string?>(AskRefusal);
        Remote = new RemotePanel(RemoteStage.WaitingForHelper, false, "K7M4-QP2X", "K 7 M 4, Q P 2 X", null);
        return Task.FromResult<string?>(null);
    }
    public Task<string> HelpAsync(string typedId) => Task.FromResult(HelpSaid);
    // Like the real attachment: the answer or the end notifies Changed, the dialog hears it.
    public void Answer(bool allow) { Answers.Add(allow); Remote = allow ? Remote with { Stage = RemoteStage.Connected } : RemotePanel.Off; Changed?.Invoke(); }
    public void EndRemote() { Ended++; Remote = RemotePanel.Off; Changed?.Invoke(); }
    public List<string> EndedPeople { get; } = new();
    public void EndRemote(string sessionId)
    {
        EndedPeople.Add(sessionId);
        var left = Remote.Helped.Where(h => h.SessionId != sessionId).ToList();
        Remote = left.Count == 0 ? RemotePanel.Off : Remote with { People = left };
        Changed?.Invoke();
    }
    public void Move(RemotePanel to) { Remote = to; Changed?.Invoke(); }
    public void Follow(LinkedFollowPanel? front) { FrontFollowed = front; Changed?.Invoke(); }
    public List<(string Reason, string? Details)> Reports { get; } = new();
    public SharedReportOutcome ReportOutcome { get; set; } = new(true, "Report sent. Thank you.");
    public Task<SharedReportOutcome> ReportAsync(string reason, string? details)
    {
        Reports.Add((reason, details));
        return Task.FromResult(ReportOutcome);
    }
}

/// <summary>The commands the strip's buttons run, counted.</summary>
internal sealed class FakeLinkedCharts : ILinkedCharts
{
    public int Copies { get; private set; }
    public int Reports { get; private set; }
    public bool CanRemoteAssist => true;
    public void RemoteAssist() { }
    public void RemoteSwitch() { }
    public void Share() { }
    public void ShowLog() { }
    public void CopyToMyCharts() => Copies++;
    public void Report() => Reports++;
    public void RemoteTabStep(int delta) { }
}

public class SharedChartDialogsTests
{
    private sealed class Page : IDisposable
    {
        public TestContext Ctx { get; } = new();
        public IEventBus Bus { get; } = new EventBus();
        public FakeLinkedChartsPanel? Linked { get; }
        public List<AnnouncementEvent> Said { get; } = new();

        public Page(bool hosted = true, bool clipboardFails = false)
        {
            Ctx.Services.AddSingleton(Bus);
            if (hosted)
            {
                Linked = new FakeLinkedChartsPanel();
                Ctx.Services.AddSingleton<ILinkedChartsPanel>(Linked);
            }
            Ctx.JSInterop.SetupVoid("accessibleTrader.focusElement", _ => true).SetVoidResult();
            Ctx.JSInterop.SetupVoid("accessibleTrader.setSelectionRange", _ => true).SetVoidResult();
            Ctx.JSInterop.Setup<bool>("accessibleTrader.focusElementIfIdle", _ => true).SetResult(true);
            var clip = Ctx.JSInterop.SetupVoid("navigator.clipboard.writeText", _ => true);
            if (clipboardFails) clip.SetException(new JSException("NotAllowedError: Write permission denied."));
            else clip.SetVoidResult();
            Bus.Subscribe<AnnouncementEvent>(Said.Add);
        }

        public void Publish<T>(IRenderedFragment cut, T e) => cut.InvokeAsync(() => Bus.Publish(e)).GetAwaiter().GetResult();

        public string? LastFocus => Calls("accessibleTrader.focusElement").Select(a => a[0] as string).LastOrDefault();

        /// <summary>
        /// The arguments of each call so far. The renderer thread appends to bUnit's log while the
        /// test reads it, so a read can meet "Collection was modified"; it is simply read again.
        /// </summary>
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

        /// <summary>
        /// Waits on the wall clock for focus to be sent last to <paramref name="id"/>. A dialog
        /// renders, awaits, then focuses, so no render follows the focus call for bUnit's
        /// WaitForAssertion to wake on (BlazorTestHarness.WaitForFocus explains it).
        /// </summary>
        public void WaitFocus(string id) =>
            Assert.True(SpinWait.SpinUntil(() => LastFocus == id, TimeSpan.FromSeconds(10)),
                $"Focus was sent last to '{LastFocus}', not '{id}'.");

        /// <summary>Waits on the wall clock for a call that follows a focus move.</summary>
        public void WaitFor(Func<bool> done, string what) =>
            Assert.True(SpinWait.SpinUntil(() => { try { return done(); } catch (InvalidOperationException) { return false; } },
                TimeSpan.FromSeconds(10)), what);

        public IEnumerable<string> Heard => Said.Select(s => s.Message);

        public void Dispose() => Ctx.Dispose();
    }

    private static readonly RemotePanel AsksToAllow =
        new(RemoteStage.AllowOrDeny, false, "K7M4-QP2X", "K 7 M 4, Q P 2 X", "Cody (…7f3a)");

    // ── The download ─────────────────────────────────────────────────────────

    [Fact]
    public void Without_the_panel_no_dialog_or_region_ever_shows()
    {
        using var page = new Page(hosted: false);
        var share = page.Ctx.RenderComponent<ShareChartModal>();
        var log = page.Ctx.RenderComponent<SharedChartLogModal>();
        var remote = page.Ctx.RenderComponent<RemoteAssistModal>();
        var banner = page.Ctx.RenderComponent<RemoteAssistBanner>();
        page.Publish(share, new OpenShareDialogEvent());
        page.Publish(log, new OpenSharedChartLogEvent());
        page.Publish(remote, new OpenRemoteAssistEvent());

        Assert.Empty(share.FindAll(".modal-content"));
        Assert.Empty(log.FindAll(".modal-content"));
        Assert.Empty(remote.FindAll(".modal-content"));
        Assert.Empty(banner.FindAll("section"));
    }

    // ── Share ────────────────────────────────────────────────────────────────

    [Fact]
    public void Share_opens_on_the_button_and_never_shares_by_itself()
    {
        using var page = new Page();
        var cut = page.Ctx.RenderComponent<ShareChartModal>();
        page.Publish(cut, new OpenShareDialogEvent());

        page.WaitFocus("share-start");
        Assert.Null(page.Linked!.FrontShare);
        Assert.Equal("Share this chart", cut.Find("#share-start").TextContent);
    }

    [Fact]
    public void Sharing_selects_the_link_and_says_so_once()
    {
        using var page = new Page();
        var cut = page.Ctx.RenderComponent<ShareChartModal>();
        page.Publish(cut, new OpenShareDialogEvent());
        cut.Find("#share-start").Click();

        page.WaitFocus("share-link");
        page.WaitFor(() => page.Calls("accessibleTrader.setSelectionRange").Count == 1, "The link was never selected.");
        var sel = Assert.Single(page.Calls("accessibleTrader.setSelectionRange"));
        Assert.Equal("share-link", sel[0]);
        Assert.Equal(page.Linked!.FrontShare!.Link.Length, sel[2]);
        Assert.Equal("https://example.test/terminal/s/abc123", cut.Find("#share-link").GetAttribute("value"));
        Assert.Contains("Share link", cut.Find("label[for=share-link]").TextContent);
        var said = Assert.Single(page.Said, s => s.Message.StartsWith("Shared"));
        Assert.Equal(SpeechChannel.Interface, said.Channel);
        Assert.Contains("12 minutes ago, at ", cut.Markup);
        Assert.Contains("2 people are watching now.", cut.Markup);
    }

    [Fact]
    public void A_refusal_is_said_once_and_not_also_tied_to_the_button()
    {
        using var page = new Page();
        page.Linked!.StartRefusal = "Sign in to share a chart.";
        var cut = page.Ctx.RenderComponent<ShareChartModal>();
        page.Publish(cut, new OpenShareDialogEvent());
        cut.Find("#share-start").Click();

        Assert.Single(page.Heard, m => m == "Sign in to share a chart.");
        Assert.Null(cut.Find("#share-start").GetAttribute("aria-describedby"));
        page.WaitFocus("share-start");
    }

    [Fact]
    public void Copy_says_copied_only_when_the_write_worked()
    {
        using var page = new Page();
        page.Linked!.FrontShare = new LinkedSharePanel("https://example.test/terminal/s/abc123", DateTimeOffset.UtcNow, 0, Array.Empty<string>());
        var cut = page.Ctx.RenderComponent<ShareChartModal>();
        page.Publish(cut, new OpenShareDialogEvent());
        cut.Find("#share-copy").Click();
        Assert.Contains("Link copied.", page.Heard);
    }

    [Fact]
    public void A_refused_copy_says_so_and_selects_the_link_for_ctrl_c()
    {
        using var page = new Page(clipboardFails: true);
        page.Linked!.FrontShare = new LinkedSharePanel("https://example.test/terminal/s/abc123", DateTimeOffset.UtcNow, 0, Array.Empty<string>());
        var cut = page.Ctx.RenderComponent<ShareChartModal>();
        page.Publish(cut, new OpenShareDialogEvent());
        page.WaitFor(() => page.Calls("accessibleTrader.setSelectionRange").Count == 1, "The link was never selected on open.");
        cut.Find("#share-copy").Click();

        page.WaitFor(() => page.Calls("accessibleTrader.setSelectionRange").Count == 2, "The link was not selected again for Ctrl+C.");
        Assert.DoesNotContain("Link copied.", page.Heard);
        Assert.Contains(page.Heard, m => m.StartsWith("Could not copy"));
        page.WaitFocus("share-link");
    }

    [Fact]
    public void Stop_sharing_asks_in_place_as_an_alertdialog_and_keep_sharing_goes_back()
    {
        using var page = new Page();
        page.Linked!.FrontShare = new LinkedSharePanel("https://example.test/terminal/s/abc123", DateTimeOffset.UtcNow, 0, Array.Empty<string>());
        var cut = page.Ctx.RenderComponent<ShareChartModal>();
        page.Publish(cut, new OpenShareDialogEvent());
        Assert.Equal("dialog", cut.Find(".modal-content").GetAttribute("role"));

        cut.Find("#share-stop").Click();
        Assert.Equal("alertdialog", cut.Find(".modal-content").GetAttribute("role"));
        Assert.Equal("Stop sharing?", cut.Find("h2").TextContent);
        var first = cut.FindAll(".modal-content button")[0];
        Assert.Equal("share-confirm-cancel", first.Id);
        Assert.Equal("Keep sharing", first.TextContent);
        page.WaitFocus("share-confirm-cancel");
        Assert.Equal(0, page.Linked.Stopped);

        cut.Find("#share-confirm-cancel").Click();
        Assert.Equal("dialog", cut.Find(".modal-content").GetAttribute("role"));
        page.WaitFocus("share-stop");
    }

    [Fact]
    public void Escape_in_the_question_is_keep_and_a_second_escape_closes()
    {
        using var page = new Page();
        page.Linked!.FrontShare = new LinkedSharePanel("https://example.test/terminal/s/abc123", DateTimeOffset.UtcNow, 0, Array.Empty<string>());
        var cut = page.Ctx.RenderComponent<ShareChartModal>();
        page.Publish(cut, new OpenShareDialogEvent());
        cut.Find("#share-new").Click();
        Assert.Equal("Make a new link?", cut.Find("h2").TextContent);

        page.Publish(cut, new CloseTopModalEvent("Share"));
        Assert.Equal("Share this chart", cut.Find("h2").TextContent);
        page.WaitFocus("share-new");

        page.Publish(cut, new CloseTopModalEvent("Share"));
        Assert.Empty(cut.FindAll(".modal-content"));
    }

    [Fact]
    public void Stop_sharing_confirmed_stops_and_says_it()
    {
        using var page = new Page();
        page.Linked!.FrontShare = new LinkedSharePanel("https://example.test/terminal/s/abc123", DateTimeOffset.UtcNow, 0, Array.Empty<string>());
        var cut = page.Ctx.RenderComponent<ShareChartModal>();
        page.Publish(cut, new OpenShareDialogEvent());
        cut.Find("#share-stop").Click();
        cut.FindAll(".modal-content button")[1].Click();

        Assert.Equal(1, page.Linked.Stopped);
        Assert.Contains(page.Heard, m => m.StartsWith("Stopped sharing"));
        Assert.Empty(cut.FindAll(".modal-content"));
    }

    // ── The update log ───────────────────────────────────────────────────────

    [Fact]
    public void The_log_is_an_ordered_list_under_a_count_with_machine_times()
    {
        using var page = new Page();
        var at = DateTimeOffset.UtcNow.AddMinutes(-12);
        page.Linked!.Log.Add(new LinkedLogEntry(at, "Cody added RSI 14."));
        page.Linked.Log.Add(new LinkedLogEntry(at.AddMinutes(1), "Cody changed the interval to 4h."));
        var cut = page.Ctx.RenderComponent<SharedChartLogModal>();
        page.Publish(cut, new OpenSharedChartLogEvent());

        Assert.Equal("Changes to BTCUSDT 1h on kraken", cut.Find("h2").TextContent);
        Assert.Equal("2 changes, oldest first", cut.Find("h3").TextContent);
        Assert.Equal("share-log-count", cut.Find("ol").GetAttribute("aria-labelledby"));
        var items = cut.FindAll("ol li");
        Assert.Equal(2, items.Count);
        Assert.StartsWith("12 minutes ago, at ", items[0].TextContent.Trim());
        Assert.EndsWith("Cody added RSI 14.", items[0].TextContent.Trim());
        Assert.Equal(LinkedTime.Machine(at), items[0].QuerySelector("time")!.GetAttribute("datetime"));
        page.WaitFocus("share-log-title");
    }

    // ── Remote assistance ────────────────────────────────────────────────────

    [Fact]
    public void Nothing_running_opens_on_the_choice_in_a_fieldset()
    {
        using var page = new Page();
        var cut = page.Ctx.RenderComponent<RemoteAssistModal>();
        page.Publish(cut, new OpenRemoteAssistEvent());

        Assert.Equal("What do you want to do?", cut.Find("fieldset legend").TextContent);
        page.WaitFocus("remote-ask");
        Assert.Empty(cut.FindAll("#remote-typed"));

        cut.Find("#remote-help").Change(true);
        Assert.Equal("true", cut.Find("#remote-typed").GetAttribute("aria-required"));
        // Choosing does not move focus (WCAG 3.2.2); the field is next in Tab order.
        Assert.True(SpinWait.SpinUntil(() => page.LastFocus == "remote-typed", TimeSpan.FromMilliseconds(300)) == false,
            "Choosing Help someone moved focus into the ID field.");
        Assert.Equal("remote-ask", page.LastFocus);
    }

    [Fact]
    public void A_wrong_id_marks_the_field_and_is_said_once()
    {
        using var page = new Page();
        var cut = page.Ctx.RenderComponent<RemoteAssistModal>();
        page.Publish(cut, new OpenRemoteAssistEvent());
        cut.Find("#remote-help").Change(true);
        cut.Find("#remote-typed").Input("NOPE");
        cut.FindAll("button").First(b => b.TextContent == "Connect").Click();

        Assert.Equal("true", cut.Find("#remote-typed").GetAttribute("aria-invalid"));
        Assert.Null(cut.Find("#remote-typed").GetAttribute("aria-describedby"));
        Assert.Single(page.Heard, m => m == "That ID is not right.");
        page.WaitFocus("remote-typed");

        // Editing takes the mark back until Connect checks again.
        cut.Find("#remote-typed").Input("NOPE2");
        cut.WaitForAssertion(() => Assert.Null(cut.Find("#remote-typed").GetAttribute("aria-invalid")));
        Assert.DoesNotContain("That ID is not right.", cut.Find(".modal-content").TextContent);
    }

    [Fact]
    public void A_refused_ask_is_said_and_focus_stays_on_get_an_id()
    {
        using var page = new Page();
        page.Linked!.AskRefusal = "Choose a display name first, on your account page.";
        var cut = page.Ctx.RenderComponent<RemoteAssistModal>();
        page.Publish(cut, new OpenRemoteAssistEvent());
        page.WaitFocus("remote-ask");
        int focusCalls = page.Calls("accessibleTrader.focusElement").Count;

        cut.FindAll("button").First(b => b.TextContent == "Get an ID").Click();

        Assert.Single(page.Heard, m => m == "Choose a display name first, on your account page.");
        Assert.False(SpinWait.SpinUntil(() => page.Calls("accessibleTrader.focusElement").Count > focusCalls, TimeSpan.FromMilliseconds(300)),
            $"Focus moved to '{page.LastFocus}' over the refusal.");
    }

    [Fact]
    public void Asking_shows_the_id_selected_and_spelled_out_once()
    {
        using var page = new Page();
        var cut = page.Ctx.RenderComponent<RemoteAssistModal>();
        page.Publish(cut, new OpenRemoteAssistEvent());
        cut.FindAll("button").First(b => b.TextContent == "Get an ID").Click();

        Assert.Equal("K7M4-QP2X", cut.Find("#remote-id").GetAttribute("value"));
        Assert.Null(cut.Find("#remote-id").GetAttribute("aria-describedby"));
        Assert.Contains("Spelled out: K 7 M 4, Q P 2 X", cut.Markup);
        page.WaitFocus("remote-id");
        page.WaitFor(() => page.Calls("accessibleTrader.setSelectionRange").Any(a => (string?)a[0] == "remote-id"), "The ID was never selected.");
    }

    [Fact]
    public void The_allow_prompt_is_an_alertdialog_with_deny_first_and_focused()
    {
        using var page = new Page();
        page.Linked!.Remote = AsksToAllow;
        var cut = page.Ctx.RenderComponent<RemoteAssistModal>();
        page.Publish(cut, new OpenRemoteAssistEvent());

        Assert.Equal("alertdialog", cut.Find(".modal-content").GetAttribute("role"));
        var buttons = cut.FindAll(".modal-content button");
        Assert.Equal("remote-deny", buttons[0].Id);
        Assert.Equal("Deny", buttons[0].TextContent);
        Assert.Equal("Allow Cody (…7f3a) to control my chart", buttons[1].TextContent);
        page.WaitFocus("remote-deny");
        Assert.Contains("cannot place orders", cut.Find("#remote-about").TextContent);
        Assert.Contains("2 minutes", cut.Find("#remote-about").TextContent);
    }

    [Fact]
    public void Escape_on_the_allow_prompt_is_deny()
    {
        using var page = new Page();
        page.Linked!.Remote = AsksToAllow;
        var cut = page.Ctx.RenderComponent<RemoteAssistModal>();
        page.Publish(cut, new OpenRemoteAssistEvent());
        page.Publish(cut, new CloseTopModalEvent("RemoteAssist"));

        Assert.Equal(new[] { false }, page.Linked.Answers);
        Assert.Empty(cut.FindAll(".modal-content"));
    }

    private static int Closes(Page page, List<ModalStateChangedEvent> events) =>
        events.Count(e => !e.IsOpen && e.ModalName == "RemoteAssist");

    [Fact]
    public void Deny_closes_the_dialog_once()
    {
        using var page = new Page();
        var events = new List<ModalStateChangedEvent>();
        page.Bus.Subscribe<ModalStateChangedEvent>(events.Add);
        page.Linked!.Remote = AsksToAllow;
        var cut = page.Ctx.RenderComponent<RemoteAssistModal>();
        page.Publish(cut, new OpenRemoteAssistEvent());
        cut.Find("#remote-deny").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".modal-content")));
        Assert.Equal(1, Closes(page, events));
    }

    [Fact]
    public void Escape_on_the_allow_prompt_closes_the_dialog_once()
    {
        using var page = new Page();
        var events = new List<ModalStateChangedEvent>();
        page.Bus.Subscribe<ModalStateChangedEvent>(events.Add);
        page.Linked!.Remote = AsksToAllow;
        var cut = page.Ctx.RenderComponent<RemoteAssistModal>();
        page.Publish(cut, new OpenRemoteAssistEvent());
        page.Publish(cut, new CloseTopModalEvent("RemoteAssist"));

        Assert.Empty(cut.FindAll(".modal-content"));
        Assert.Equal(1, Closes(page, events));
    }

    [Fact]
    public void Confirmed_end_closes_the_dialog_once()
    {
        using var page = new Page();
        var events = new List<ModalStateChangedEvent>();
        page.Bus.Subscribe<ModalStateChangedEvent>(events.Add);
        page.Linked!.Remote = new RemotePanel(RemoteStage.Connected, true, null, null, "Sam (…4b2c)");
        var cut = page.Ctx.RenderComponent<RemoteAssistModal>();
        page.Publish(cut, new OpenRemoteAssistEvent(ConfirmEnd: true));
        cut.FindAll(".modal-content button")[1].Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".modal-content")));
        Assert.Equal(1, page.Linked.Ended);
        Assert.Equal(1, Closes(page, events));
    }

    [Fact]
    public async Task The_other_side_ending_closes_the_dialog_once()
    {
        using var page = new Page();
        var events = new List<ModalStateChangedEvent>();
        page.Bus.Subscribe<ModalStateChangedEvent>(events.Add);
        page.Linked!.Remote = AsksToAllow;
        var cut = page.Ctx.RenderComponent<RemoteAssistModal>();
        page.Publish(cut, new OpenRemoteAssistEvent());
        await cut.InvokeAsync(() => page.Linked.Move(RemotePanel.Off));

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".modal-content")));
        Assert.Equal(1, Closes(page, events));
    }

    [Fact]
    public void Cancelling_a_question_closes_the_dialog_once()
    {
        using var page = new Page();
        var events = new List<ModalStateChangedEvent>();
        page.Bus.Subscribe<ModalStateChangedEvent>(events.Add);
        page.Linked!.Remote = new RemotePanel(RemoteStage.WaitingForHelper, false, "K7M4-QP2X", "K 7 M 4, Q P 2 X", null);
        var cut = page.Ctx.RenderComponent<RemoteAssistModal>();
        page.Publish(cut, new OpenRemoteAssistEvent());
        cut.Find("#remote-end").Click();
        cut.FindAll(".modal-content button")[1].Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".modal-content")));
        Assert.Equal(1, Closes(page, events));
    }

    [Fact]
    public async Task An_expired_or_cancelled_ask_closes_the_dialog()
    {
        using var page = new Page();
        page.Linked!.Remote = AsksToAllow;
        var cut = page.Ctx.RenderComponent<RemoteAssistModal>();
        page.Publish(cut, new OpenRemoteAssistEvent());
        await cut.InvokeAsync(() => page.Linked.Move(RemotePanel.Off));

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".modal-content")));
        Assert.Empty(page.Linked.Answers);
    }

    [Fact]
    public void The_key_while_running_opens_on_end_with_keep_it_going_focused()
    {
        using var page = new Page();
        page.Linked!.Remote = new RemotePanel(RemoteStage.Connected, true, null, null, "Sam (…4b2c)");
        var cut = page.Ctx.RenderComponent<RemoteAssistModal>();
        page.Publish(cut, new OpenRemoteAssistEvent(ConfirmEnd: true));

        Assert.Equal("End remote assistance?", cut.Find("h2").TextContent);
        Assert.Equal("alertdialog", cut.Find(".modal-content").GetAttribute("role"));
        Assert.Equal("Keep it going", cut.Find("#remote-confirm-cancel").TextContent);
        page.WaitFocus("remote-confirm-cancel");

        page.Publish(cut, new CloseTopModalEvent("RemoteAssist"));
        Assert.Equal("Remote assistance", cut.Find("h2").TextContent);
        Assert.Equal(0, page.Linked.Ended);

        cut.Find("#remote-end").Click();
        cut.FindAll(".modal-content button")[1].Click();
        Assert.Equal(1, page.Linked.Ended);
        Assert.Empty(cut.FindAll(".modal-content"));
    }

    // ── A helper with several people (review part E) ─────────────────────────

    private static RemotePanel Helping(params (string Id, string Name, string Short)[] people) =>
        new(RemoteStage.Connected, true, null, null, people[0].Name,
            people.Select(p => new RemotePerson(p.Id, p.Name, p.Short, RemoteStage.Connected)).ToList());

    [Fact]
    public void The_dialog_lists_each_person_helped_with_their_own_end_button()
    {
        using var page = new Page();
        page.Linked!.Remote = Helping(("a", "Sam (…4b2c)", "Sam"), ("b", "Ann", "Ann"));
        var cut = page.Ctx.RenderComponent<RemoteAssistModal>();
        page.Publish(cut, new OpenRemoteAssistEvent());

        Assert.Equal(2, cut.FindAll("#remote-people li").Count);
        Assert.Contains("You are helping 2 people.", cut.Find("#remote-about").TextContent);
        var ends = cut.FindAll("#remote-people button").Select(b => b.TextContent.Trim()).ToList();
        Assert.Equal(new[] { "End remote assistance with Sam", "End remote assistance with Ann" }, ends);
        page.WaitFocus("remote-title");
    }

    [Fact]
    public void The_list_says_once_how_to_reach_the_other_peoples_tabs_and_stays_a_list()
    {
        using var page = new Page();
        page.Linked!.Remote = Helping(("a", "Sam", "Sam"), ("b", "Ann", "Ann"));
        var cut = page.Ctx.RenderComponent<RemoteAssistModal>();
        page.Publish(cut, new OpenRemoteAssistEvent());

        Assert.Contains("Ctrl+Alt+Shift+T goes to the tab bar", cut.Find("#remote-about").TextContent);
        Assert.Equal("list", cut.Find("#remote-people").GetAttribute("role"));
    }

    [Fact]
    public void At_five_people_the_ID_field_gives_way_to_the_reason()
    {
        using var page = new Page();
        page.Linked!.Remote = Helping(("a", "A", "A"), ("b", "B", "B"), ("c", "C", "C"), ("d", "D", "D"), ("e", "E", "E"));
        var cut = page.Ctx.RenderComponent<RemoteAssistModal>();
        page.Publish(cut, new OpenRemoteAssistEvent());

        Assert.Empty(cut.FindAll("#remote-typed"));
        Assert.Equal("You are already helping 5 people. End one first.", cut.Find("#remote-full").TextContent.Trim());
    }

    [Fact]
    public async Task A_person_joining_does_not_pull_focus_out_of_the_ID_field_or_off_a_button_that_stays()
    {
        using var page = new Page();
        page.Linked!.Remote = Helping(("a", "Sam", "Sam"), ("b", "Ann", "Ann"));
        var cut = page.Ctx.RenderComponent<RemoteAssistModal>();
        page.Publish(cut, new OpenRemoteAssistEvent());
        page.WaitFocus("remote-title");
        int Titles() => page.Calls("accessibleTrader.focusElement").Count(a => (string?)a[0] == "remote-title");
        // Opening focuses the title more than once; wait until that has stopped before counting.
        int before = Titles();
        for (int stable = 0; stable < 5; stable++)
        {
            Thread.Sleep(50);
            int now = Titles();
            if (now != before) { before = now; stable = -1; }
        }

        cut.Find("#remote-typed").Focus();
        cut.Find("#remote-typed").Input("AB12");
        await cut.InvokeAsync(() => page.Linked!.Move(Helping(("a", "Sam", "Sam"), ("b", "Ann", "Ann"), ("c", "Bo", "Bo"))));
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("#remote-people li").Count));
        Assert.Equal(before, Titles());
        Assert.Equal("AB12", cut.Find("#remote-typed").GetAttribute("value"));

        cut.Find("#remote-typed").Blur();
        cut.Find("#remote-end-a").Focus();
        await cut.InvokeAsync(() => page.Linked!.Move(Helping(("a", "Sam", "Sam"), ("c", "Bo", "Bo"))));
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("#remote-people li").Count));
        Assert.Equal(before, Titles());

        // The button the user was on went: now focus has to move, to the title.
        await cut.InvokeAsync(() => page.Linked!.Move(Helping(("c", "Bo", "Bo"))));
        cut.WaitForAssertion(() => Assert.True(Titles() > before));
    }

    [Fact]
    public void Ending_one_person_asks_by_name_and_leaves_the_other_in_the_list()
    {
        using var page = new Page();
        page.Linked!.Remote = Helping(("a", "Sam", "Sam"), ("b", "Ann", "Ann"));
        var cut = page.Ctx.RenderComponent<RemoteAssistModal>();
        page.Publish(cut, new OpenRemoteAssistEvent());

        cut.WaitForAssertion(() => cut.Find("#remote-end-a").Click());
        cut.WaitForAssertion(() => Assert.Equal("End remote assistance with Sam?", cut.Find("#remote-title").TextContent));
        page.WaitFocus("remote-confirm-cancel");
        Assert.Empty(page.Linked.EndedPeople);

        cut.WaitForAssertion(() => cut.FindAll(".modal-content button").First(b => b.TextContent == "End remote assistance with Sam").Click());
        Assert.Equal(new[] { "a" }, page.Linked.EndedPeople);
        Assert.Equal(0, page.Linked.Ended);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("#remote-people li")));
    }

    [Fact]
    public void Ctrl_Alt_R_on_a_remote_tab_opens_straight_on_that_persons_question()
    {
        using var page = new Page();
        page.Linked!.Remote = Helping(("a", "Sam", "Sam"), ("b", "Ann", "Ann"));
        var cut = page.Ctx.RenderComponent<RemoteAssistModal>();
        page.Publish(cut, new OpenRemoteAssistEvent(ConfirmEnd: true, SessionId: "b"));

        Assert.Equal("End remote assistance with Ann?", cut.Find("#remote-title").TextContent);
        page.WaitFocus("remote-confirm-cancel");
        cut.Find("#remote-confirm-cancel").Click();
        Assert.Empty(page.Linked.EndedPeople);
    }

    [Fact]
    public async Task The_banner_has_a_row_and_an_end_button_for_each_person_helped()
    {
        using var page = new Page();
        var opens = new List<OpenRemoteAssistEvent>();
        page.Bus.Subscribe<OpenRemoteAssistEvent>(opens.Add);
        var cut = page.Ctx.RenderComponent<RemoteAssistBanner>();
        await cut.InvokeAsync(() => page.Linked!.Move(Helping(("a", "Sam", "Sam"), ("b", "Ann", "Ann"))));
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("section button").Count));

        Assert.Equal("End remote assistance with Ann", cut.FindAll("section button")[1].TextContent.Trim());
        cut.FindAll("section button")[1].Click();
        var open = Assert.Single(opens);
        Assert.True(open.ConfirmEnd);
        Assert.Equal("b", open.SessionId);
    }

    [Fact]
    public async Task The_region_shows_only_while_running_and_its_end_asks_first()
    {
        using var page = new Page();
        var opens = new List<OpenRemoteAssistEvent>();
        page.Bus.Subscribe<OpenRemoteAssistEvent>(opens.Add);
        var cut = page.Ctx.RenderComponent<RemoteAssistBanner>();
        Assert.Empty(cut.FindAll("section"));

        await cut.InvokeAsync(() => page.Linked!.Move(new RemotePanel(RemoteStage.Connected, false, null, null, "Cody (…7f3a)")));
        cut.WaitForAssertion(() => Assert.Equal("Remote assistance", cut.Find("section").GetAttribute("aria-label")));
        Assert.Null(cut.Find("section").GetAttribute("aria-live"));
        Assert.Contains("Cody (…7f3a)", cut.Find("section").TextContent);

        Assert.NotNull(cut.Find("section").GetAttribute("data-background-region"));
        Assert.Null(cut.Find("section").GetAttribute("role"));

        cut.Find("section button").Click();
        Assert.True(Assert.Single(opens).ConfirmEnd);
        Assert.Equal(0, page.Linked!.Ended);
    }

    [Fact]
    public async Task When_the_session_ends_under_the_region_focus_goes_to_the_chart_if_it_was_lost()
    {
        using var page = new Page();
        var cut = page.Ctx.RenderComponent<RemoteAssistBanner>();
        await cut.InvokeAsync(() => page.Linked!.Move(new RemotePanel(RemoteStage.Connected, false, null, null, "Cody (…7f3a)")));
        cut.WaitForAssertion(() => cut.Find("section"));
        Assert.Empty(page.Calls("accessibleTrader.focusElementIfIdle"));

        await cut.InvokeAsync(() => page.Linked!.Move(RemotePanel.Off));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("section")));
        page.WaitFor(() => page.Calls("accessibleTrader.focusElementIfIdle").Any(a => (string?)a[0] == "chart-interact-zone"),
            "Focus was left on the page when the region went.");
    }

    // ── Piece 6: the shared-chart strip and Report this chart (lead rules 7 to 13 and 15) ──

    [Fact]
    public async Task When_the_strip_goes_under_the_user_focus_goes_to_the_chart_if_it_was_lost()
    {
        using var page = new Page();
        var cut = page.Ctx.RenderComponent<SharedChartStrip>();
        await cut.InvokeAsync(() => page.Linked!.Follow(CodysChart));
        cut.WaitForAssertion(() => cut.Find("section"));
        Assert.Empty(page.Calls("accessibleTrader.focusElementIfIdle"));

        await cut.InvokeAsync(() => page.Linked!.Follow(null));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("section")));
        page.WaitFor(() => page.Calls("accessibleTrader.focusElementIfIdle").Any(a => (string?)a[0] == "chart-interact-zone"),
            "Focus was left on the page when the strip went.");
    }

    private static readonly LinkedFollowPanel CodysChart = new("Cody", DateTimeOffset.UtcNow.AddMinutes(-12));

    [Fact]
    public async Task The_strip_shows_only_while_a_followed_chart_is_in_front_and_redraws_when_told()
    {
        using var page = new Page();
        var cut = page.Ctx.RenderComponent<SharedChartStrip>();
        Assert.Empty(cut.FindAll("section"));

        await cut.InvokeAsync(() => page.Linked!.Follow(CodysChart));
        var strip = cut.Find("section");
        Assert.Equal("shared-strip-title", strip.GetAttribute("aria-labelledby"));
        Assert.True(strip.HasAttribute("data-background-region"));
        Assert.Null(strip.GetAttribute("role"));
        Assert.Null(strip.GetAttribute("aria-live"));
        Assert.Equal("Shared chart", cut.Find("#shared-strip-title").TextContent);
        Assert.Contains("Read only. Shared by Cody. Not investment advice.", strip.TextContent, StringComparison.Ordinal);
        Assert.Matches(@"Last changed 12 minutes ago, at \d\d:\d\d UTC\.", cut.Find("section").TextContent);
        Assert.NotNull(cut.Find("time").GetAttribute("datetime"));
        Assert.Empty(page.Heard);   // its coming is not said; opening the chart already was

        await cut.InvokeAsync(() => page.Linked!.Follow(null));
        Assert.Empty(cut.FindAll("section"));
    }

    [Fact]
    public void Copy_to_my_charts_runs_the_command_and_puts_focus_on_the_chart()
    {
        using var page = new Page();
        var commands = new FakeLinkedCharts();
        page.Ctx.Services.AddSingleton<ILinkedCharts>(commands);
        page.Linked!.FrontFollowed = CodysChart;
        var cut = page.Ctx.RenderComponent<SharedChartStrip>();

        cut.Find("#shared-strip-copy").Click();
        Assert.Equal(1, commands.Copies);
        page.WaitFocus("chart-interact-zone");

        cut.Find("#shared-strip-report").Click();
        Assert.Equal(1, commands.Reports);
    }

    [Fact]
    public void A_link_that_did_not_open_is_shown_where_the_strip_would_be_until_hidden()
    {
        using var page = new Page();
        var cut = page.Ctx.RenderComponent<SharedChartStrip>(p => p.Add(s => s.Refusal,
            "This chart is no longer shared. No tab was opened."));

        Assert.Contains("This chart is no longer shared. No tab was opened.", cut.Find("section").TextContent, StringComparison.Ordinal);
        Assert.Equal("Hide this message", cut.Find("#shared-strip-hide").TextContent);
        cut.Find("#shared-strip-hide").Click();
        Assert.Empty(cut.FindAll("section"));
        page.WaitFocus("chart-interact-zone");
    }

    [Fact]
    public void Without_the_panel_neither_the_strip_nor_the_report_dialog_shows()
    {
        using var page = new Page(hosted: false);
        var strip = page.Ctx.RenderComponent<SharedChartStrip>();
        var report = page.Ctx.RenderComponent<ReportSharedChartModal>();
        page.Publish(report, new OpenReportSharedChartEvent());

        Assert.Empty(strip.FindAll("section"));
        Assert.Empty(report.FindAll(".modal-content"));
    }

    private static IRenderedComponent<ReportSharedChartModal> OpenReport(Page page)
    {
        page.Linked!.FrontFollowed = CodysChart;
        var cut = page.Ctx.RenderComponent<ReportSharedChartModal>();
        page.Publish(cut, new OpenReportSharedChartEvent());
        page.WaitFocus("report-reason-0");
        return cut;
    }

    [Fact]
    public void Report_opens_on_the_first_reason_none_chosen_and_says_whose_chart_and_who_is_not_told()
    {
        using var page = new Page();
        var cut = OpenReport(page);

        Assert.Equal("Report this chart", cut.Find("#report-title").TextContent);
        Assert.Equal("Tell the site's owner what is wrong with BTCUSDT 1h on kraken. Cody is not told.",
            cut.Find("#report-about").TextContent);
        Assert.Equal("Reason", cut.Find("legend").TextContent);
        Assert.Equal(new[] { "Spam", "Misleading", "Abusive", "Other" }, cut.FindAll("fieldset label").Select(l => l.TextContent));
        Assert.All(cut.FindAll("input[type=radio]"), r => Assert.False(r.HasAttribute("checked")));
        Assert.Equal("1000", cut.Find("#report-details").GetAttribute("maxlength"));
        Assert.Equal("report-details-hint", cut.Find("#report-details").GetAttribute("aria-describedby"));
    }

    [Fact]
    public void Send_without_a_reason_shows_and_says_so_once_and_goes_back_to_the_reasons()
    {
        using var page = new Page();
        var cut = OpenReport(page);
        int before = page.Calls("accessibleTrader.focusElement").Count;

        cut.Find("#report-send").Click();

        Assert.Empty(page.Linked!.Reports);
        Assert.Equal(new[] { "Choose a reason." }, page.Heard);
        Assert.Equal("Choose a reason.", cut.Find("#report-reason-error").TextContent);
        Assert.Equal("report-reason-error", cut.Find("fieldset").GetAttribute("aria-describedby"));
        page.WaitFor(() => page.Calls("accessibleTrader.focusElement").Count > before, "focus went back");
        page.WaitFocus("report-reason-0");

        cut.Find("#report-reason-2").Change("Abusive");
        Assert.Empty(cut.FindAll("#report-reason-error"));
    }

    [Fact]
    public void A_sent_report_is_said_once_and_the_dialog_closes()
    {
        using var page = new Page();
        var cut = OpenReport(page);

        cut.Find("#report-reason-1").Change("Misleading");
        cut.Find("#report-details").Input("Promises returns.");
        cut.Find("#report-send").Click();

        Assert.Equal(("Misleading", (string?)"Promises returns."), Assert.Single(page.Linked!.Reports));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".modal-content")));
        Assert.Equal(new[] { "Report sent. Thank you." }, page.Heard);
    }

    [Fact]
    public void Too_many_reports_is_shown_and_said_once_and_the_dialog_stays_open_on_Send_with_the_text_kept()
    {
        using var page = new Page();
        page.Linked!.ReportOutcome = new SharedReportOutcome(false, "Too many reports. Try again later.");
        var cut = OpenReport(page);

        cut.Find("#report-reason-0").Change("Spam");
        cut.Find("#report-details").Input("Same link posted everywhere.");
        cut.Find("#report-send").Click();

        Assert.Single(page.Linked.Reports);
        Assert.Equal("Too many reports. Try again later.", cut.Find("#report-problem").TextContent);
        Assert.Equal(new[] { "Too many reports. Try again later." }, page.Heard);
        page.WaitFocus("report-send");
        Assert.Equal("Same link posted everywhere.", cut.Find("#report-details").GetAttribute("value"));
        Assert.NotEmpty(cut.FindAll(".modal-content"));
    }
}
