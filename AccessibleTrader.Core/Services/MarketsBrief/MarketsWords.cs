using System.Globalization;

namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>
    /// How every number and date on the markets pages is written, in one place (the accessibility
    /// lead's review, 2026-12-27). Changes are words ("up 0.05 percentage points"), never a bare sign;
    /// a level below zero says "minus"; a gap between two rates is in percentage points, never bare
    /// "points", which index levels also use.
    /// </summary>
    public static class MarketsWords
    {
        /// <summary>"27 December 2026": unambiguous in every locale. Pages wrap it in a time element.</summary>
        public static string Date(DateOnly day)
            => day.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

        /// <summary>"26 December", inside a sentence about the last few days.</summary>
        public static string ShortDate(DateOnly day)
            => day.ToString("d MMMM", CultureInfo.InvariantCulture);

        /// <summary>"Wednesday 27 January", a day in the calendar or "Coming up".</summary>
        public static string Day(DateOnly day)
            => day.ToString("dddd d MMMM", CultureInfo.InvariantCulture);

        /// <summary>"Figures last updated 25 December 2026.", the lead when the snapshot is stale.</summary>
        public static string LastUpdated(DateOnly day) => $"Figures last updated {Date(day)}.";

        /// <summary>
        /// "8:30 a.m. US Eastern (13:30 UTC)": every time on the pages, in the market's own clock and
        /// UTC. When US Eastern falls on the day before <paramref name="localDay"/> (a decision in
        /// Asia), it says so: "9:00 p.m. US Eastern the day before (02:00 UTC)".
        /// </summary>
        public static string Time(DateTime utc, DateOnly localDay)
        {
            utc = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
            var eastern = TimeZoneInfo.ConvertTimeFromUtc(utc, AccessibleTrader.Sdk.Models.ExchangeTime.UsEastern);
            string clock = eastern.ToString("h:mm", CultureInfo.InvariantCulture) + (eastern.Hour < 12 ? " a.m." : " p.m.");
            string before = DateOnly.FromDateTime(eastern) < localDay ? " the day before" : "";
            return $"{clock} US Eastern{before} ({utc.ToString("HH:mm", CultureInfo.InvariantCulture)} UTC)";
        }

        /// <summary>"4.21%" or "minus 0.10%", two decimals by default, the way central banks and the
        /// Treasury publish rates (a policy rate can be below zero); inflation and unemployment are
        /// published to one decimal.</summary>
        public static string Percent(double value, int decimals = 2)
            => Level(value, decimals) + "%";

        /// <summary>"November 2026", a monthly figure's month.</summary>
        public static string Month(DateOnly firstOfMonth)
            => firstOfMonth.ToString("MMMM yyyy", CultureInfo.InvariantCulture);

        /// <summary>"the third quarter of 2026", from the quarter's first day.</summary>
        public static string Quarter(DateOnly firstDay)
            => $"the {QuarterNames[(firstDay.Month - 1) / 3]} quarter of {firstDay.Year.ToString(CultureInfo.InvariantCulture)}";

        private static readonly string[] QuarterNames = { "first", "second", "third", "fourth" };

        /// <summary>"64 thousand", "1.2 million": a count of jobs given in thousands.</summary>
        public static string Thousands(double k)
            => k >= 1000 ? (k / 1000).ToString("0.#", CultureInfo.InvariantCulture) + " million"
                         : Math.Round(k).ToString("F0", CultureInfo.InvariantCulture) + " thousand";

        /// <summary>"0.25 percentage points", the size of a change or gap between two rates.</summary>
        public static string Points(double size)
        {
            double a = Math.Abs(size);
            return Number(a, 2) + (Math.Abs(a - 1) < 1e-9 ? " percentage point" : " percentage points");
        }

        /// <summary>"minus 0.52" or "0.52": a level that can be below zero, said in words.</summary>
        public static string Level(double value, int decimals = 2)
        {
            // Rounded first, so a value that rounds to zero is "0.00", never "minus 0.00" or "-0.00".
            double rounded = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
            return rounded < 0 ? "minus " + Number(-rounded, decimals) : Number(rounded == 0 ? 0 : rounded, decimals);
        }

        /// <summary>"71.40 dollars".</summary>
        public static string Dollars(double value) => Number(value, 2) + " dollars";

        /// <summary>"up 0.05 percentage points", "down 0.25 percentage points" or "unchanged".</summary>
        public static string RateChange(double size)
            => Math.Round(size, 2) == 0 ? "unchanged" : (size > 0 ? "up " : "down ") + Points(size);

        /// <summary>"up 5.2%" or "down 1.0%", a relative move of a price or index.</summary>
        public static string PercentMove(double from, double to)
        {
            double pct = (to - from) / from * 100;
            return Math.Round(pct, 1) == 0 ? "unchanged" : (pct > 0 ? "up " : "down ") + Number(Math.Abs(pct), 1) + "%";
        }

        private static string Number(double value, int decimals)
            => value.ToString("F" + decimals, CultureInfo.InvariantCulture);
    }
}
