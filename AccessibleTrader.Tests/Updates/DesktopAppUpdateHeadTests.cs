using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Notifications;
using AccessibleTrader.Core.Services.Updates;
using NSubstitute;

namespace AccessibleTrader.Tests.Updates;

/// <summary>The desktop app's half of an update: hidden to the tray, a chime and a Windows notification.</summary>
public class DesktopAppUpdateHeadTests
{
    private static (DesktopAppUpdateHead Head, IEarconService Earcons, IDesktopNotifier Notifier, List<FeedbackRequestEvent> Said, List<string> Log)
        Rig(bool notifierAvailable = true)
    {
        var earcons = Substitute.For<IEarconService>();
        var notifier = Substitute.For<IDesktopNotifier>();
        notifier.IsAvailable.Returns(notifierAvailable);
        var said = new List<FeedbackRequestEvent>();
        var bus = Substitute.For<IEventBus>();
        bus.When(b => b.Publish(Arg.Any<FeedbackRequestEvent>())).Do(c => said.Add(c.Arg<FeedbackRequestEvent>()));
        var log = new List<string>();
        var handOver = new UpdateHandOver(() => log.Add("quit"))
        {
            Start = _ => System.Diagnostics.Process.GetCurrentProcess(),
            SetExitCode = c => log.Add($"exit {c}"),
            StopWait = TimeSpan.Zero,
        };
        return (new DesktopAppUpdateHead(earcons, notifier, bus, handOver), earcons, notifier, said, log);
    }

    [Fact]
    public void The_chime_is_the_update_earcon_so_the_sound_settings_apply()
    {
        var r = Rig();
        r.Head.PlayChime();
        r.Earcons.Received(1).PlayUpdate();
    }

    [Fact]
    public void A_notification_goes_to_the_desktop_notifier()
    {
        var r = Rig();
        Assert.True(r.Head.Notify("Accessible Trader 2.19.0 is available", UpdateHub.NotificationBody));
        r.Notifier.Received(1).Notify("Accessible Trader 2.19.0 is available", UpdateHub.NotificationBody);
    }

    [Fact]
    public void With_no_notifier_the_notification_did_not_land()
    {
        var r = Rig(notifierAvailable: false);
        Assert.False(r.Head.Notify("t", "b"));
        r.Notifier.DidNotReceive().Notify(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public void Speech_is_on_the_interface_channel_and_does_not_interrupt()
    {
        var r = Rig();
        r.Head.Speak("Downloading Accessible Trader 2.19.0.");
        var e = Assert.Single(r.Said);
        Assert.Equal("Downloading Accessible Trader 2.19.0.", e.Message);
        Assert.Equal(SpeechChannel.Interface, e.Channel);
        Assert.False(e.Interrupt);
    }

    [Fact]
    public async Task The_hand_over_quits_the_app()
    {
        var r = Rig();
        await r.Head.HandOverAsync(new UpdateRestartPlan("C:/x/Setup.exe", new[] { "/VERYSILENT" }, 0));
        Assert.Equal(new[] { "exit 0", "quit" }, r.Log);
    }
}
