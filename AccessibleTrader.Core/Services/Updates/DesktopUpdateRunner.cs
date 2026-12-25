namespace AccessibleTrader.Core.Services.Updates;

/// <summary>
/// Starts the updater in the desktop app: reads <c>update-state.json</c>, then checks at startup
/// and every hour while "Check for updates automatically" is on. Registered by the desktop app
/// only; the WebHost runs its own background service, so a browser tab never starts a second one.
/// </summary>
public sealed class DesktopUpdateRunner
{
    private readonly UpdateService _updates;
    private readonly IAppSettings _settings;
    private int _started;

    public DesktopUpdateRunner(UpdateService updates, IAppSettings settings)
    {
        _updates = updates;
        _settings = settings;
    }

    public Task? Running { get; private set; }

    public void Start()
    {
        if (Interlocked.Exchange(ref _started, 1) == 1 || !_updates.Enabled) return;
        Running = Task.Run(async () =>
        {
            await _updates.LoadAsync().ConfigureAwait(false);
            await _updates.RunAsync(() => _settings.CheckForUpdatesAutomatically, CancellationToken.None).ConfigureAwait(false);
        });
    }
}
