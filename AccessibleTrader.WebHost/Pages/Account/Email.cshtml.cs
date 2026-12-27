using AccessibleTrader.Core.Services.MarketsBrief;
using AccessibleTrader.WebHost.Account;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccessibleTrader.WebHost.Pages.Account
{
    /// <summary>
    /// "Your morning email" (<c>/account/email</c>): what the email holds and when it comes, saved on
    /// the account with the markets it follows (the market pages' Follow buttons write the same list).
    /// The email itself has not started; the choices are kept for its first day, and "Today for you"
    /// shows the same content now.
    ///
    /// <para>
    /// Every value is read as text and checked here rather than by model binding, so a bad value
    /// (only possible from a hand-made request: every control is a list with a default) goes to the
    /// error summary at the top, which takes focus, with a link to its field.
    /// </para>
    /// </summary>
    [Authorize]
    public class EmailModel : PageModel
    {
        private readonly UserManager<AppUser> _users;
        private readonly ILogger<EmailModel> _logger;

        public EmailModel(UserManager<AppUser> users, ILogger<EmailModel> logger)
        {
            _users = users;
            _logger = logger;
        }

        public sealed record Problem(string FieldId, string Message);

        public List<Problem> Problems { get; } = new();
        public string? Status { get; private set; }

        [BindProperty] public string? Send { get; set; }
        [BindProperty] public List<string> Markets { get; set; } = new();
        [BindProperty] public bool Changes { get; set; }
        [BindProperty] public bool MarketLines { get; set; }
        [BindProperty] public bool ComingUp { get; set; }
        [BindProperty] public bool WeekAhead { get; set; }
        [BindProperty] public bool BigPicture { get; set; }
        [BindProperty] public string? Hour { get; set; }
        [BindProperty] public string? TimeZone { get; set; }
        [BindProperty] public string? Days { get; set; }
        [BindProperty] public string? Length { get; set; }
        [BindProperty] public string? Quiet { get; set; }

        public async Task<IActionResult> OnGetAsync()
        {
            var user = await _users.GetUserAsync(User);
            if (user == null) return RedirectToPage("Login");
            Load(MarketsPreferences.Parse(user.MarketsPreferences));
            return Page();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            var user = await _users.GetUserAsync(User);
            if (user == null) return RedirectToPage("Login");

            if (Send is not ("yes" or "no")) Problems.Add(new("send-yes", "Choose whether to send the morning email."));
            if (!int.TryParse(Hour, out int hour) || hour is < 0 or > 23) Problems.Add(new("hour", "Choose an hour from the list."));
            if (MarketsTimeZones.Find(TimeZone) is null) Problems.Add(new("time-zone", "Choose a time zone from the list."));
            if (Days is not ("weekdays" or "every")) Problems.Add(new("days-weekdays", "Choose which days the email comes."));
            if (Length is not ("short" or "full")) Problems.Add(new("length-short", "Choose how long the email is."));
            if (Quiet is not ("nothing" or "line")) Problems.Add(new("quiet-nothing", "Choose what happens on a quiet day."));
            // Each problem's field keeps what was sent, so nothing else on the form is lost.
            if (Problems.Count > 0) return Page();

            var choices = new MarketsPreferences
            {
                Follows = Markets,
                Email = new MarketsEmailChoices
                {
                    Send = Send == "yes",
                    Changes = Changes,
                    MarketLines = MarketLines,
                    ComingUp = ComingUp,
                    WeekAhead = WeekAhead,
                    BigPicture = BigPicture,
                    Hour = hour,
                    TimeZone = TimeZone!,
                    EveryDay = Days == "every",
                    Short = Length == "short",
                    QuietOneLine = Quiet == "line",
                },
            }.Normalised();

            user.MarketsPreferences = choices.ToJson();
            if (!(await _users.UpdateAsync(user)).Succeeded)
            {
                _logger.LogWarning("Markets: email choices were not saved for an account.");
                Problems.Add(new("send-yes", "We could not save your choices. Nothing was changed. Try again."));
                return Page();
            }

            Load(choices);
            Status = "Saved. " + MarketsToday.EmailSentence(choices.Email);
            return Page();
        }

        private void Load(MarketsPreferences choices)
        {
            var e = choices.Email;
            Send = e.Send ? "yes" : "no";
            Markets = choices.Follows.ToList();
            Changes = e.Changes;
            MarketLines = e.MarketLines;
            ComingUp = e.ComingUp;
            WeekAhead = e.WeekAhead;
            BigPicture = e.BigPicture;
            Hour = e.Hour.ToString(System.Globalization.CultureInfo.InvariantCulture);
            TimeZone = e.TimeZone;
            Days = e.EveryDay ? "every" : "weekdays";
            Length = e.Short ? "short" : "full";
            Quiet = e.QuietOneLine ? "line" : "nothing";
        }

        /// <summary>The problem for a field, for its message beside it.</summary>
        public string? ProblemFor(string fieldId) => Problems.FirstOrDefault(p => p.FieldId == fieldId)?.Message;
    }
}
