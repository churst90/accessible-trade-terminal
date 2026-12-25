using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Updates;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AccessibleTrader.WebHost.Services
{
    /// <summary>
    /// Checks the website for a new version at startup and every hour while "Check for updates
    /// automatically" is on (docs/UPDATER_DESIGN.md section 3). It runs whether or not a browser
    /// is open, so a version found with the browser closed still chimes and notifies.
    /// </summary>
    public sealed class UpdateBackgroundService : BackgroundService
    {
        /// <summary>How long the first check waits for the browser the server opens at startup,
        /// so a version found then opens the window rather than sending a notification.</summary>
        internal TimeSpan BrowserWait { get; set; } = TimeSpan.FromSeconds(60);

        private readonly UpdateService _updates;
        private readonly HeadlessSession _session;
        private readonly DemoPolicy _demo;
        private readonly ILogger<UpdateBackgroundService> _logger;

        public UpdateBackgroundService(UpdateService updates, HeadlessSession session, DemoPolicy demo,
            ILogger<UpdateBackgroundService> logger)
        {
            _updates = updates;
            _session = session;
            _demo = demo;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken ct)
        {
            if (_demo.IsDemo || _demo.IsHosted || !_updates.Enabled) return;
            try
            {
                await _updates.LoadAsync().ConfigureAwait(false);
                var until = DateTime.UtcNow + BrowserWait;
                while (!BrowserPresence.AnyConnected && DateTime.UtcNow < until)
                    await Task.Delay(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
                await _updates.RunAsync(AutoCheck, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception ex) { _logger.LogWarning(ex, "The update checker stopped."); }
        }

        /// <summary>Read off disk each hour: the user may have changed it in a closed session.</summary>
        internal bool AutoCheck()
        {
            try
            {
                _session.RefreshSettings();
                return _session.Get<ISettingsManager>()
                    .GetSetting(SettingsKeys.CheckForUpdatesAutomatically)?.ToObject<bool>() ?? true;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not read the automatic update setting.");
                return true;
            }
        }
    }
}
