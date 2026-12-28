using System.Globalization;

namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>One followed market on "Today for you": its name and its page's "Today, in words" sentences.</summary>
    public sealed record MarketsTodayMarket(string Id, string Name, IReadOnlyList<string> Lines);

    /// <summary>
    /// "Today for you" (<c>/today</c> on the site), and later the morning email, which is built from the
    /// same choices: each section is null when its choice is off, so the page shows only what the email
    /// would hold. Every sentence is finished here; the page only places it.
    /// </summary>
    public sealed record MarketsTodayView(
        string Day,
        string DayIso,
        string TimeZoneName,
        string? StaleNotice,
        IReadOnlyList<MarketsChangedItem>? Changed,
        string? NothingChanged,
        IReadOnlyList<MarketsTodayMarket>? Markets,
        string? NoMarkets,
        string? ComingUpHeading,
        IReadOnlyList<string>? ComingUp,
        IReadOnlyList<string>? BigPicture,
        string? NothingChosen,
        string Email);

    /// <summary>Builds <see cref="MarketsTodayView"/> from the day's brief and one account's choices.</summary>
    public static class MarketsToday
    {
        public const string NothingNew = "Nothing new to report.";
        public const string NoMarkets = "You do not follow any markets yet. Each market page has a Follow this market section.";
        public const string NothingComingUp = "No scheduled releases or rate decisions.";
        public const string NothingChosen = "Nothing is chosen for your morning email, so there is nothing to show here.";

        public static readonly IReadOnlyDictionary<string, string> Names = new Dictionary<string, string>
        {
            ["stocks"] = "Stocks", ["crypto"] = "Crypto", ["forex"] = "Forex", ["commodities"] = "Commodities", ["bonds"] = "Bonds", ["indices"] = "Indices",
        };

        public static MarketsTodayView Build(MarketsBriefModel brief, MarketsPreferences preferences, DateTime nowUtc)
        {
            nowUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
            var choices = preferences.Normalised();
            var email = choices.Email;
            var zone = MarketsTimeZones.Find(email.TimeZone)!;
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(nowUtc, MarketsTimeZones.Clock(zone.Id)));

            IReadOnlyList<MarketsTodayMarket>? markets = null;
            if (email.MarketLines)
                markets = choices.Follows
                    .Select(id => new MarketsTodayMarket(id, Names[id],
                        brief.Markets.FirstOrDefault(p => p.Id == id) is { Today.Count: > 0 } page ? page.Today : new[] { NothingNew }))
                    .ToList();

            // On a Monday, with the week ahead chosen, the whole week; else today and tomorrow.
            bool week = email.WeekAhead && today.DayOfWeek == DayOfWeek.Monday;
            string? heading = null;
            IReadOnlyList<string>? comingUp = null;
            if (email.ComingUp || week)
            {
                var end = today.AddDays(week ? 7 : 2);
                heading = week ? "The week ahead" : "Coming up today and tomorrow";
                comingUp = brief.Calendar
                    .SelectMany(w => w.Days)
                    .Where(d => DateOnly.ParseExact(d.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture) is var day && day >= today && day < end)
                    .SelectMany(d => d.Rows.Select(r => Sentence(d.Heading, r)))
                    .ToList();
                if (comingUp.Count == 0) comingUp = new[] { NothingComingUp };
            }

            return new MarketsTodayView(
                MarketsWords.Day(today) + " " + today.Year.ToString(CultureInfo.InvariantCulture),
                today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                zone.Name,
                brief.Stale ? brief.StaleNotice : null,
                email.Changes ? brief.WhatChanged : null,
                email.Changes && brief.WhatChanged.Count == 0 ? (brief.NothingChanged ?? NothingNew) : null,
                markets,
                markets is { Count: 0 } ? NoMarkets : null,
                heading,
                comingUp,
                email.BigPicture ? brief.BigPicture : null,
                !email.Changes && markets is null && comingUp is null && !email.BigPicture ? NothingChosen : null,
                EmailSentence(email));
        }

        /// <summary>
        /// "Tuesday 29 December: US inflation (CPI) at 8:30 a.m. US Eastern (13:30 UTC). Previous 2.7%."
        /// What is not known is left out rather than read as "Not available".
        /// </summary>
        internal static string Sentence(string day, MarketsCalendarRow row)
        {
            string when = row.When == MarketsCalendar.NoTime ? ", time not announced." : " at " + row.When + ".";
            string text = day + ": " + row.What + when;
            if (row.Previous != MarketsTables.NotAvailable) text += " Previous " + row.Previous + ".";
            if (row.Actual.StartsWith("See ", StringComparison.Ordinal)) text += " " + row.Actual + " for the figure.";
            else if (row.Actual != MarketsCalendar.NotOutYet && row.Actual != MarketsTables.NotAvailable) text += " Actual " + row.Actual + ".";
            return text;
        }

        /// <summary>The email choices in one sentence, for the page and the settings' Saved notice.</summary>
        public static string EmailSentence(MarketsEmailChoices email)
        {
            if (!email.Send) return "Your morning email is off.";
            var zone = MarketsTimeZones.Find(email.TimeZone) ?? MarketsTimeZones.Find(MarketsTimeZones.Default)!;
            string days = email.EveryDay ? "every day" : "on weekdays";
            string place = zone.Id == "UTC" ? "UTC" : zone.Name + " time";
            return $"Your morning email is on: {MarketsTimeZones.Hour(email.Hour)} {place}, {days}.";
        }
    }
}
