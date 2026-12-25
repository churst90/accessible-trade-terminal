using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Updates;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AccessibleTrader.WebHost.Services
{
    /// <summary>
    /// The server's half of an update (Cody, 2026-12-24): with no browser open it plays the update
    /// chime itself and sends one desktop notification, spoken instead when the notification does
    /// not land; and it ends the server so the launcher or starter can put the new version in.
    /// </summary>
    public sealed class WebHostUpdateHead : IUpdateHead
    {
        private readonly IDesktopAlertPresenter _presenter;
        private readonly HeadlessSession _session;
        private readonly IHostApplicationLifetime _lifetime;
        private readonly ILogger<WebHostUpdateHead> _logger;
        private readonly string _chimePath;

        public WebHostUpdateHead(IDesktopAlertPresenter presenter, HeadlessSession session,
            IHostApplicationLifetime lifetime, IPlatformPathService paths, ILogger<WebHostUpdateHead> logger)
        {
            _presenter = presenter;
            _session = session;
            _lifetime = lifetime;
            _logger = logger;
            _chimePath = Path.Combine(paths.AppDataDirectory, "sounds", UpdateChime.FileName);
            HandOver = new UpdateHandOver(_lifetime.StopApplication);
        }

        /// <summary>Starts the launcher and stops the server.</summary>
        public UpdateHandOver HandOver { get; }

        public void PlayChime()
        {
            if (!InterfaceSoundsOn()) return;
            try
            {
                // Rewritten each time, so a new release's chime replaces the old file.
                Directory.CreateDirectory(Path.GetDirectoryName(_chimePath)!);
                File.WriteAllBytes(_chimePath, UpdateChime.Wav());
                _presenter.PlaySoundFile(_chimePath);
            }
            catch (Exception ex) { _logger.LogWarning(ex, "The update chime could not be played."); }
        }

        public bool Notify(string title, string body)
        {
            try { return _presenter.Notify(title, body, urgent: false); }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "The update notification could not be sent.");
                return false;
            }
        }

        public void Speak(string sentence)
        {
            try { _presenter.Speak(sentence); }
            catch (Exception ex) { _logger.LogWarning(ex, "Could not say: {Sentence}", sentence); }
        }

        public Task<string> HandOverAsync(UpdateRestartPlan plan)
        {
            _logger.LogInformation("Handing over for the update: {File} {Code}.", plan.FileName, plan.ExitCode);
            return HandOver.RunAsync(plan);
        }

        /// <summary>The chime is an interface sound: off when interface sounds are off.</summary>
        private bool InterfaceSoundsOn()
        {
            try
            {
                _session.RefreshSettings();
                return _session.Get<ISettingsManager>()
                    .GetSetting(SettingsKeys.InterfaceEarconsEnabled)?.ToObject<bool>() ?? true;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not read the interface sounds setting.");
                return true;
            }
        }
    }
}
