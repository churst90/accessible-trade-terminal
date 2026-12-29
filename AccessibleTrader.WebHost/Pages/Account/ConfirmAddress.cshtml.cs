using AccessibleTrader.Sdk.Services;
using AccessibleTrader.WebHost.Account;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccessibleTrader.WebHost.Pages.Account
{
    /// <summary>
    /// Where the "confirm your email address" link lands (<see cref="AccountEmailConfirmation"/>).
    ///
    /// <para>
    /// <b>GET changes nothing on purpose</b>, the same rule as <see cref="ConfirmEmailModel"/>:
    /// mail clients and link scanners fetch URLs before a person sees them, and a GET that used
    /// the token would let a scanner confirm an address nobody read. GET checks the link and
    /// offers a button; POST confirms. Works signed in or out: the link itself is the proof.
    /// </para>
    /// </summary>
    public class ConfirmAddressModel : PageModel
    {
        private readonly UserManager<AppUser> _users;
        private readonly ISecurityEventLog _audit;
        private readonly TimeProvider _time;

        public ConfirmAddressModel(UserManager<AppUser> users, ISecurityEventLog audit, TimeProvider time)
        {
            _users = users;
            _audit = audit;
            _time = time;
        }

        [BindProperty(SupportsGet = true)] public string? UserId { get; set; }
        [BindProperty(SupportsGet = true)] public string? Code { get; set; }

        /// <summary>True when the link is valid and the confirm button may render.</summary>
        public bool LinkValid { get; private set; }

        /// <summary>True once this request confirmed the address; the heading says so.</summary>
        public bool Confirmed { get; private set; }

        public string Email { get; private set; } = "";
        public string? Status { get; private set; }
        public string? Error { get; private set; }

        public async Task<IActionResult> OnGetAsync()
        {
            var user = await FindUserAsync();
            if (user == null || !await TokenValidAsync(user))
            {
                Error = InvalidLinkMessage;
                return Page();
            }

            Email = user.Email ?? "";
            if (user.EmailConfirmed)
            {
                Status = AlreadyConfirmedMessage;
                return Page();
            }

            LinkValid = true;
            return Page();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            var user = await FindUserAsync();
            if (user == null)
            {
                Error = InvalidLinkMessage;
                return Page();
            }

            Email = user.Email ?? "";
            if (user.EmailConfirmed)
            {
                Status = AlreadyConfirmedMessage;
                return Page();
            }

            var result = await _users.ConfirmEmailAsync(user, Code ?? "");
            if (!result.Succeeded)
            {
                Error = InvalidLinkMessage;
                return Page();
            }

            _audit.Record(new SecurityEvent(
                _time.GetUtcNow().UtcDateTime, SecurityEventKind.Other, "auth",
                "Email address confirmed from a confirmation link.",
                new Dictionary<string, string>
                {
                    ["ip"] = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    ["email"] = Email,
                }));

            Confirmed = true;
            Status = $"Thank you. {Email} is confirmed. Your alerts now keep working after you "
                   + "close the browser, and the site emails you when they fire.";
            return Page();
        }

        private const string InvalidLinkMessage =
            "That confirmation link is invalid or has expired. Nothing was changed. "
            + "You can send a new one from your account page.";

        private const string AlreadyConfirmedMessage = "This email address is already confirmed.";

        private async Task<AppUser?> FindUserAsync() =>
            string.IsNullOrWhiteSpace(UserId) ? null : await _users.FindByIdAsync(UserId);

        private async Task<bool> TokenValidAsync(AppUser user) =>
            !string.IsNullOrWhiteSpace(Code)
            && await _users.VerifyUserTokenAsync(
                user,
                _users.Options.Tokens.EmailConfirmationTokenProvider,
                UserManager<AppUser>.ConfirmEmailTokenPurpose,
                Code);
    }
}
