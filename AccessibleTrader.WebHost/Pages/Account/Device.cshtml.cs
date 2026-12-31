using System.Security.Claims;
using AccessibleTrader.WebHost.Account;
using AccessibleTrader.WebHost.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Identity;

namespace AccessibleTrader.WebHost.Pages.Account
{
    /// <summary>
    /// The Allow page of desktop sign-in. Two ways in, one page: the browser flow arrives with
    /// <c>?request=</c> (made by <c>/device/authorize</c>), and the typed-code flow arrives here with no
    /// request, asks for the code on the app's screen, then shows the same Allow page. Signed-in only;
    /// every POST carries the antiforgery token the form tag helper adds. A request is only ever shown
    /// to, and answered by, the account it was made for, and an answer is given once.
    /// </summary>
    [Authorize]
    public class DeviceModel : PageModel
    {
        private readonly DeviceAuthorizations _auths;
        private readonly ILogger<DeviceModel> _log;
        private readonly UserManager<AppUser> _users;

        public DeviceModel(DeviceAuthorizations auths, ILogger<DeviceModel> log, UserManager<AppUser> users)
        { _auths = auths; _log = log; _users = users; }

        /// <summary>The code typed on the page (put back after a wrong try: it is the user's own typing).</summary>
        [BindProperty] public string? UserCode { get; set; }
        public bool IsLocked { get; private set; }
        public string SignedInAs { get; private set; } = "";
        /// <summary>Set when the request is gone: the page shows this heading and line instead of a form.</summary>
        public (string Heading, string Line)? Gone { get; private set; }
        /// <summary>Heading and line for an answered code-flow request.</summary>
        public (string Heading, string Line)? Result { get; private set; }

        public DeviceApproval? Approval { get; private set; }
        public string? Error { get; private set; }

        private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        private string Address => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        public async Task OnGetAsync(string? request, string? problem)
        {
            Response.Headers.CacheControl = "no-store";
            if (problem == "request")
                Error = "The app's sign-in request was not valid. Go back to the app and start signing in again.";
            else if (problem == "busy")
                Error = "Too many sign-ins are waiting. Try again in a few minutes.";

            if (request != null)
            {
                await LoadUserAsync();
                Approval = _auths.Find(request, UserId);
                if (Approval == null) Gone = GoneText(request);
                else AllowLoopbackForm(Approval);
            }
        }

        public async Task<IActionResult> OnPostCodeAsync()
        {
            Response.Headers.CacheControl = "no-store";
            var result = _auths.BindUserCode(UserCode, UserId, Address, out string? id, out int left, out int minutes);
            if (result == UserCodeResult.Ok) return RedirectToPage(new { request = id });

            switch (result)
            {
                case UserCodeResult.Locked:
                    Error = $"Too many wrong codes. Code entry is locked for {minutes} {(minutes == 1 ? "minute" : "minutes")}. "
                          + "Go back to the app and start signing in again to get a new code.";
                    IsLocked = true;
                    Response.StatusCode = StatusCodes.Status429TooManyRequests;
                    break;
                case UserCodeResult.BadShape:
                    ModelState.AddModelError(nameof(UserCode), "Codes have 8 letters and no vowels or numbers.");
                    break;
                default:
                    ModelState.AddModelError(nameof(UserCode),
                        "That code did not work. It may be wrong, expired or already used. Check the code in the app. "
                        + $"{left} {(left == 1 ? "try" : "tries")} left.");
                    break;
            }
            await Task.CompletedTask;
            return Page();
        }

        public async Task<IActionResult> OnPostAsync(string? request, string? decision)
        {
            Response.Headers.CacheControl = "no-store";
            await LoadUserAsync();
            return decision switch
            {
                "allow" => Answer(request, allow: true),
                "deny" => Answer(request, allow: false),
                _ => BadDecision(request),
            };
        }

        private IActionResult BadDecision(string? request)
        {
            Approval = _auths.Find(request, UserId);
            if (Approval == null) Gone = GoneText(request);
            else AllowLoopbackForm(Approval);
            return Page();
        }

        private IActionResult Answer(string? request, bool allow)
        {
            var a = _auths.Take(request, UserId);
            if (a == null)
            {
                Gone = GoneText(request);
                return Page();
            }

            if (a.IsBrowser)
            {
                // Only the loopback origin that was checked when the request was made (127.0.0.1 or [::1],
                // a port from 1024 to 65535) and the fixed callback path.
                string state = Uri.EscapeDataString(a.State!);
                string target = allow
                    ? $"{a.Origin}{DeviceEndpoints.CallbackPath}?code={Uri.EscapeDataString(_auths.IssueCode(a))}&state={state}"
                    : $"{a.Origin}{DeviceEndpoints.CallbackPath}?error=access_denied&state={state}";
                _log.LogInformation("Desktop sign-in {Answer}.", allow ? "allowed" : "denied");
                return Redirect(target);
            }

            _auths.Answer(a, allow);
            _log.LogInformation("Desktop sign-in by code {Answer}.", allow ? "allowed" : "denied");
            Result = allow
                ? ("Allowed", $"Go back to Accessible Trade Terminal on {a.DeviceName}. It signs in within a few seconds.")
                : ("Sign-in cancelled", "Nothing was changed. You can close this tab.");
            return Page();
        }

        private async Task LoadUserAsync()
        {
            var u = await _users.GetUserAsync(User);
            SignedInAs = u?.Email ?? "";
        }

        /// <summary>Why a request is not there: already answered, or gone (expired, unknown, or another account's).</summary>
        private (string, string) GoneText(string? request) => _auths.WasAnswered(request)
            ? ("This sign-in was already used", "If that was you, go back to the app. You should be signed in.")
            : ("This sign-in request has expired", "Go back to Accessible Trade Terminal and start signing in again.");

        /// <summary>
        /// The Allow form hands the browser on to the app's loopback page. The site's usual rule is that
        /// forms post only to the site itself, so this one page lets this one address, and no other.
        /// </summary>
        private void AllowLoopbackForm(DeviceApproval a)
        {
            if (!a.IsBrowser) return;
            Response.Headers.ContentSecurityPolicy = SecurityHeadersPolicy.ContentSecurityPolicy
                .Replace("form-action 'self'", "form-action 'self' " + a.Origin);
        }
    }
}
