using AccessibleTrader.Core.Services;
using AccessibleTrader.Sdk.Alerts;
using AccessibleTrader.WebHost.Account;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccessibleTrader.WebHost.Pages.Account
{
    /// <summary>
    /// Where an away-alert email's "To stop this alert" link lands (<see cref="AlertStopLinks"/>).
    ///
    /// <para>
    /// <b>GET changes nothing</b>, the rule of every link the site emails: mail scanners fetch
    /// links before a person reads them. GET names the alert and offers a button; POST turns it
    /// off. No sign-in: the signed link is the proof, and it can only switch this one alert off.
    /// </para>
    ///
    /// <para>
    /// A browser left open on the terminal holds its own copy of the alert list and could save
    /// it back over this change; the success message says where to check.
    /// </para>
    /// </summary>
    public class StopAlertModel : PageModel
    {
        private readonly AlertStopLinks _links;
        private readonly IServiceScopeFactory _scopes;

        public StopAlertModel(AlertStopLinks links, IServiceScopeFactory scopes)
        {
            _links = links;
            _scopes = scopes;
        }

        [BindProperty(SupportsGet = true)] public string? T { get; set; }

        /// <summary>True when the link is good and the alert is on: the button renders.</summary>
        public bool CanStop { get; private set; }

        /// <summary>True once this request turned the alert off; the heading says so.</summary>
        public bool Stopped { get; private set; }

        public string AlertName { get; private set; } = "";
        public string? Status { get; private set; }
        public string? Error { get; private set; }

        /// <summary>The heading and title: what state the page is in, not only what it is for.</summary>
        public string Heading =>
            Stopped ? "Alert stopped"
            : !string.IsNullOrEmpty(Error) ? "Link not valid"
            : !CanStop && !string.IsNullOrEmpty(Status) ? "Alert already off"
            : "Stop an alert";

        internal const string InvalidLinkMessage =
            "That link is invalid, has expired, or names an alert that no longer exists. Nothing was changed. "
            + "You can turn alerts off in the terminal's alerts dialog (Alt+J).";

        public IActionResult OnGet()
        {
            if (Find() is not { } found) { Error = InvalidLinkMessage; return Page(); }
            AlertName = found.Alert.Name;
            if (!found.Alert.IsActive) { Status = AlreadyOff; return Page(); }
            CanStop = true;
            return Page();
        }

        public IActionResult OnPost()
        {
            if (Find() is not { } found) { Error = InvalidLinkMessage; return Page(); }
            AlertName = found.Alert.Name;
            if (!found.Alert.IsActive) { Status = AlreadyOff; return Page(); }

            using var scope = Seeded(found.UserKey);
            var library = scope.ServiceProvider.GetRequiredService<IWorkspaceLibraryService>();
            var alerts = library.LoadAlerts();
            library.SaveAlerts(alerts.Select(a => a.Id == found.Alert.Id ? a with { IsActive = false } : a).ToList());

            Stopped = true;
            Status = $"The alert \"{AlertName}\" is off. It will not fire or email you again unless you turn it back on "
                   + "in the terminal's alerts dialog (Alt+J). If the terminal is open in a browser, check the alert there: "
                   + "an open terminal can save its own copy of your alerts.";
            return Page();
        }

        private string AlreadyOff => $"The alert \"{AlertName}\" is already off.";

        private (string UserKey, AlertDefinition Alert)? Find()
        {
            if (_links.Read(T) is not { } target) return null;
            using var scope = Seeded(target.UserKey);
            var alert = scope.ServiceProvider.GetRequiredService<IWorkspaceLibraryService>()
                .LoadAlerts().FirstOrDefault(a => a.Id == target.AlertId);
            return alert == null ? null : (target.UserKey, alert);
        }

        /// <summary>A scope whose paths resolve to that account's folder, as the alert monitor does.</summary>
        private IServiceScope Seeded(string userKey)
        {
            var scope = _scopes.CreateScope();
            if (scope.ServiceProvider.GetService<ICurrentUser>() is CurrentUser current) current.Set(userKey);
            return scope;
        }
    }
}
