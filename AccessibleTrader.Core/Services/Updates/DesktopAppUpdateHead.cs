using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Notifications;

namespace AccessibleTrader.Core.Services.Updates;

/// <summary>
/// The desktop app's half of an update: hidden to the tray, it chimes and sends one Windows
/// notification; the restart quits the app the way the tray's Exit does.
/// </summary>
public sealed class DesktopAppUpdateHead : IUpdateHead
{
    private readonly IEarconService _earcons;
    private readonly IDesktopNotifier _notifier;
    private readonly IEventBus _bus;

    public DesktopAppUpdateHead(IEarconService earcons, IDesktopNotifier notifier, IEventBus bus, UpdateHandOver handOver)
    {
        _earcons = earcons;
        _notifier = notifier;
        _bus = bus;
        HandOver = handOver;
    }

    public UpdateHandOver HandOver { get; }

    public void PlayChime() => _earcons.PlayUpdate();

    public bool Notify(string title, string body)
    {
        if (!_notifier.IsAvailable) return false;
        _notifier.Notify(title, body);
        return true;
    }

    public void Speak(string sentence) =>
        _bus.Publish(new FeedbackRequestEvent(FeedbackType.StateChange, sentence, Interrupt: false,
            Channel: SpeechChannel.Interface));

    public Task<string> HandOverAsync(UpdateRestartPlan plan) => HandOver.RunAsync(plan);
}
