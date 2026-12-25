namespace AccessibleTrader.Core.Services.Updates;

/// <summary>
/// What a head does with an update when no window can show it: the browser is closed, or the
/// desktop app is hidden to the tray.
/// </summary>
public interface IUpdateHead
{
    /// <summary>The update chime, played by the process itself.</summary>
    void PlayChime();

    /// <summary>One desktop notification. False when it did not reach anyone.</summary>
    bool Notify(string title, string body);

    /// <summary>Speech with no window: the fallback when the notification did not land.</summary>
    void Speak(string sentence);

    /// <inheritdoc cref="IUpdatePresenter.HandOverAsync"/>
    Task<string> HandOverAsync(UpdateRestartPlan plan);
}

/// <summary>The update window in one open terminal: a browser tab, or the desktop app's window.</summary>
public interface IUpdateWindow
{
    /// <summary>Whether the user can see and hear this window now.</summary>
    bool CanReachUser { get; }

    void PlayChime();

    /// <summary>Opens the update window, now or once the user is not busy (docs/UPDATER_DESIGN.md section 4).</summary>
    void Offer(UpdateOffer offer);

    /// <summary>One sentence on this window's Interface channel.</summary>
    void Speak(string sentence);
}

/// <summary>
/// Sends what <see cref="UpdateService"/> says to the right place. The newest open window that
/// can reach the user gets the chime, the window and the speech, so two browser tabs do not
/// chime twice. With none, the process chimes and sends a desktop notification instead
/// (Cody, 2026-12-24).
/// </summary>
public sealed class UpdateHub : IUpdatePresenter
{
    public const string NotificationBody = "Open the terminal to install it.";
    public const string MacNotificationBody = "Open the terminal for the download page.";

    private readonly IUpdateHead _head;
    private readonly List<IUpdateWindow> _windows = new();
    private readonly object _gate = new();

    public UpdateHub(IUpdateHead head) => _head = head;

    public static string NotificationTitle(UpdateOffer offer) => $"Accessible Trader {offer.Version} is available";

    /// <summary>Adds an open window; disposing the result removes it.</summary>
    public IDisposable Attach(IUpdateWindow window)
    {
        lock (_gate) _windows.Add(window);
        return new Detach(this, window);
    }

    /// <summary>How many windows are attached (for tests).</summary>
    internal int AttachedCount { get { lock (_gate) return _windows.Count; } }

    private IUpdateWindow[] Windows()
    {
        lock (_gate) return _windows.ToArray();
    }

    /// <summary>The newest window the user can reach, or null.</summary>
    private IUpdateWindow? Active() => Windows().LastOrDefault(w => w.CanReachUser);

    public Task AnnounceAsync(UpdateOffer offer)
    {
        var windows = Windows();
        var active = windows.LastOrDefault(w => w.CanReachUser);
        if (active != null)
        {
            active.PlayChime();
            active.Offer(offer);
            return Task.CompletedTask;
        }

        _head.PlayChime();
        string title = NotificationTitle(offer);
        string body = offer.InstallsItself ? NotificationBody : MacNotificationBody;
        if (!_head.Notify(title, body)) _head.Speak($"{title}. {body}");
        // A window hidden to the tray shows it when it comes back.
        foreach (var w in windows) w.Offer(offer);
        return Task.CompletedTask;
    }

    public void Speak(string sentence)
    {
        if (Active() is { } w) w.Speak(sentence);
        else _head.Speak(sentence);
    }

    public Task<string> HandOverAsync(UpdateRestartPlan plan) => _head.HandOverAsync(plan);

    private sealed class Detach(UpdateHub hub, IUpdateWindow window) : IDisposable
    {
        public void Dispose()
        {
            lock (hub._gate) hub._windows.Remove(window);
        }
    }
}
