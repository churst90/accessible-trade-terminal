using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Alerts;
using Microsoft.AspNetCore.Identity;

namespace AccessibleTrader.WebHost.Account
{
    /// <summary>
    /// The website's answer to <see cref="IAlertsWhileAway"/>, per circuit: the same rule the
    /// monitor applies (<see cref="AwayAlertsEligibility"/>), read for the person at the screen.
    /// </summary>
    public sealed class HostedAlertsWhileAway : IAlertsWhileAway
    {
        private readonly ICurrentUser _current;
        private readonly UserManager<AppUser> _users;
        private readonly ISettingsManager _settings;
        private readonly AwayAlertMailer _mailer;
        private bool _noted;

        public HostedAlertsWhileAway(ICurrentUser current, UserManager<AppUser> users, ISettingsManager settings, AwayAlertMailer mailer)
        {
            _current = current;
            _users = users;
            _settings = settings;
            _mailer = mailer;
        }

        public async Task<AlertsWhileAwayStatus> StatusAsync()
        {
            var user = _current.UserId is { Length: > 0 } id ? await _users.FindByIdAsync(id) : null;
            bool serverSide = _settings.GetSetting(SettingsKeys.ServerSideAlerts)?.ToObject<bool>() ?? true;
            bool emails = _settings.GetSetting(SettingsKeys.AwayAlertEmail)?.ToObject<bool>() ?? true;
            return new AlertsWhileAwayStatus(
                AwayAlertsEligibility.WhyNot(user, serverSide), user?.Email, emails, _mailer.CanSend, _mailer.PerDay,
                AccountReady: user is { EmailConfirmed: true }, WatchOn: serverSide);
        }

        public async Task<string?> NoteOnceAsync()
        {
            if (_noted) return null;
            var why = (await StatusAsync()).WhyNot;
            if (why != null) _noted = true;
            return why;
        }
    }
}
