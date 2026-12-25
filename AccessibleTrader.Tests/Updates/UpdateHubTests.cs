using AccessibleTrader.Core.Services.Updates;

namespace AccessibleTrader.Tests.Updates;

/// <summary>
/// Where an update goes (Cody, 2026-12-24): a chime and the update window when the terminal is
/// open, a chime and a desktop notification when it is closed.
/// </summary>
public class UpdateHubTests
{
    private static readonly UpdateOffer Offer = new(new UpdateVersion(2, 19, 0), new UpdateVersion(2, 18, 0), null, true);

    private sealed class Head : IUpdateHead
    {
        public readonly List<string> Log = new();
        public bool Lands = true;
        public void PlayChime() => Log.Add("chime");
        public bool Notify(string title, string body)
        {
            Log.Add($"notify {title} | {body}");
            return Lands;
        }
        public void Speak(string sentence) => Log.Add($"say {sentence}");
        public Task<string> HandOverAsync(UpdateRestartPlan plan)
        {
            Log.Add("hand over");
            return Task.FromResult("stopped");
        }
    }

    private sealed class Window(bool reachable) : IUpdateWindow
    {
        public readonly List<string> Log = new();
        public bool CanReachUser { get; set; } = reachable;
        public void PlayChime() => Log.Add("chime");
        public void Offer(UpdateOffer offer) => Log.Add($"offer {offer.Version}");
        public void Speak(string sentence) => Log.Add($"say {sentence}");
    }

    [Fact]
    public async Task An_open_terminal_chimes_and_opens_the_window_and_sends_no_notification()
    {
        var head = new Head();
        var hub = new UpdateHub(head);
        var w = new Window(true);
        using var _ = hub.Attach(w);

        await hub.AnnounceAsync(Offer);

        Assert.Equal(new[] { "chime", "offer 2.19.0" }, w.Log);
        Assert.Empty(head.Log);
    }

    [Fact]
    public async Task Two_open_tabs_chime_once_in_the_newest()
    {
        var hub = new UpdateHub(new Head());
        var older = new Window(true);
        var newer = new Window(true);
        using var a = hub.Attach(older);
        using var b = hub.Attach(newer);

        await hub.AnnounceAsync(Offer);

        Assert.Empty(older.Log);
        Assert.Equal(new[] { "chime", "offer 2.19.0" }, newer.Log);
    }

    [Fact]
    public async Task A_window_the_user_cannot_see_is_passed_over_for_one_they_can()
    {
        var hub = new UpdateHub(new Head());
        var seen = new Window(true);
        var hidden = new Window(false);
        using var a = hub.Attach(seen);
        using var b = hub.Attach(hidden);

        await hub.AnnounceAsync(Offer);

        Assert.Equal(new[] { "chime", "offer 2.19.0" }, seen.Log);
        Assert.Empty(hidden.Log);
    }

    [Fact]
    public async Task With_the_browser_closed_the_process_chimes_and_notifies()
    {
        var head = new Head();
        var hub = new UpdateHub(head);

        await hub.AnnounceAsync(Offer);

        Assert.Equal(new[] { "chime", "notify Accessible Trader 2.19.0 is available | Open the terminal to install it." }, head.Log);
    }

    [Fact]
    public async Task A_notification_that_does_not_land_is_spoken_instead()
    {
        var head = new Head { Lands = false };
        await new UpdateHub(head).AnnounceAsync(Offer);
        Assert.Equal("say Accessible Trader 2.19.0 is available. Open the terminal to install it.", head.Log[^1]);
    }

    [Fact]
    public async Task The_mac_app_is_told_to_open_the_terminal_for_the_download_page()
    {
        var head = new Head();
        await new UpdateHub(head).AnnounceAsync(Offer with { InstallsItself = false });
        Assert.Equal("notify Accessible Trader 2.19.0 is available | Open the terminal for the download page.", head.Log[^1]);
    }

    [Fact]
    public async Task A_window_hidden_to_the_tray_gets_the_notification_and_keeps_the_offer_for_later()
    {
        var head = new Head();
        var hub = new UpdateHub(head);
        var hidden = new Window(false);
        using var _ = hub.Attach(hidden);

        await hub.AnnounceAsync(Offer);

        Assert.Equal(new[] { "offer 2.19.0" }, hidden.Log);
        Assert.Equal("chime", head.Log[0]);
        Assert.StartsWith("notify ", head.Log[1]);
    }

    [Fact]
    public async Task A_closed_tab_is_detached_and_the_head_takes_over()
    {
        var head = new Head();
        var hub = new UpdateHub(head);
        var w = new Window(true);
        hub.Attach(w).Dispose();

        await hub.AnnounceAsync(Offer);
        hub.Speak("Downloading Accessible Trader 2.19.0.");

        Assert.Empty(w.Log);
        Assert.Equal("chime", head.Log[0]);
        Assert.Equal("say Downloading Accessible Trader 2.19.0.", head.Log[^1]);
    }

    [Fact]
    public void Progress_is_spoken_in_the_window_the_user_is_in()
    {
        var head = new Head();
        var hub = new UpdateHub(head);
        var w = new Window(true);
        using var _ = hub.Attach(w);

        hub.Speak("Downloaded 25 percent of Accessible Trader 2.19.0.");

        Assert.Equal(new[] { "say Downloaded 25 percent of Accessible Trader 2.19.0." }, w.Log);
        Assert.Empty(head.Log);
    }

    [Fact]
    public void Progress_while_the_only_window_is_hidden_is_spoken_by_the_process()
    {
        var head = new Head();
        var hub = new UpdateHub(head);
        var hidden = new Window(false);
        using var _ = hub.Attach(hidden);

        hub.Speak("Downloaded 50 percent of Accessible Trader 2.19.0.");

        Assert.Empty(hidden.Log);
        Assert.Equal(new[] { "say Downloaded 50 percent of Accessible Trader 2.19.0." }, head.Log);
    }

    [Fact]
    public async Task The_hand_over_is_the_heads()
    {
        var head = new Head();
        var hub = new UpdateHub(head);
        using var _ = hub.Attach(new Window(true));
        Assert.Equal("stopped", await hub.HandOverAsync(new UpdateRestartPlan(null, Array.Empty<string>(), 75)));
        Assert.Equal(new[] { "hand over" }, head.Log);
    }
}
