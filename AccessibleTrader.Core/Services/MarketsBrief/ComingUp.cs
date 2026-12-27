using System.Globalization;
using AccessibleTrader.Core.Services.MarketEvents;
using Newtonsoft.Json.Linq;

namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>
    /// One scheduled event, as "Coming up" and the calendar list it. <see cref="MomentUtc"/> is null
    /// when the publisher gives the day but not the time, and then no time is printed.
    /// </summary>
    public sealed record ComingUpItem(DateOnly Date, DateTime? MomentUtc, string What, string? BankId = null)
    {
        /// <summary>"Wednesday 27 January, 2:00 p.m. US Eastern (19:00 UTC)", or the day alone: a table's "Next decision" cell.</summary>
        public string When => MomentUtc is { } at ? $"{MarketsWords.Day(Date)}, {MarketsWords.Time(at, Date)}" : MarketsWords.Day(Date);

        /// <summary>"Wednesday 27 January: the Federal Reserve's rate decision, 2:00 p.m. US Eastern (19:00 UTC)."</summary>
        public string Sentence => MomentUtc is { } at
            ? $"{MarketsWords.Day(Date)}: {What}, {MarketsWords.Time(at, Date)}."
            : $"{MarketsWords.Day(Date)}: {What}.";
    }

    /// <summary>A central bank's rate decision days, from the shipped file.</summary>
    public sealed record CentralBankMeetingList(CentralBankInfo Bank, string Source, DateOnly Read, IReadOnlyList<ComingUpItem> Decisions);

    /// <summary>
    /// The decision days of every central bank on the big picture page but the Fed (whose dates are in
    /// the US events seed) and the People's Bank of China (which publishes no list). Read from each
    /// bank's own page; a time is kept only where that page states it.
    /// </summary>
    public static class CentralBankMeetings
    {
        internal const string ResourceName = "AccessibleTrader.Core.Resources.MarketsBrief.central_bank_meetings.json";

        private static readonly Lazy<IReadOnlyList<CentralBankMeetingList>> Cached = new(() =>
        {
            using var stream = typeof(CentralBankMeetings).Assembly.GetManifestResourceStream(ResourceName)
                ?? throw new InvalidOperationException($"Embedded resource '{ResourceName}' is missing.");
            using var reader = new StreamReader(stream);
            return Parse(reader.ReadToEnd());
        });

        public static IReadOnlyList<CentralBankMeetingList> Load() => Cached.Value;

        public static IReadOnlyList<CentralBankMeetingList> Parse(string json)
        {
            var lists = new List<CentralBankMeetingList>();
            foreach (var b in JObject.Parse(json)["banks"] as JArray ?? throw new FormatException("No 'banks' in the meetings file."))
            {
                string id = (string?)b["id"] ?? throw new FormatException("A bank has no id.");
                var bank = MacroCatalog.CentralBanks.FirstOrDefault(c => c.Id == id)
                    ?? throw new FormatException($"Unknown central bank '{id}'.");
                TimeOnly? time = (string?)b["time"] is { } t ? TimeOnly.ParseExact(t, "HH:mm", CultureInfo.InvariantCulture) : null;
                var zone = TimeZoneInfo.FindSystemTimeZoneById((string?)b["tz"] ?? throw new FormatException($"'{id}' has no time zone."));
                string what = $"{bank.Name}'s rate decision";
                var decisions = (b["dates"] as JArray ?? new JArray())
                    .Select(d => DateOnly.ParseExact((string)d!, "yyyy-MM-dd", CultureInfo.InvariantCulture))
                    .Select(day => new ComingUpItem(day,
                        time is { } at
                            ? TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(day.ToDateTime(at), DateTimeKind.Unspecified), zone)
                            : null,
                        what, bank.Id))
                    .ToList();
                lists.Add(new CentralBankMeetingList(bank, (string?)b["source"] ?? "",
                    DateOnly.ParseExact((string?)b["read"] ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture), decisions));
            }
            return lists;
        }
    }

    /// <summary>
    /// "Coming up": the next major scheduled events, the US releases and Fed decisions from the US
    /// events seed (high importance only: inflation, jobs, the Fed) and the other central banks'
    /// decisions, soonest first.
    /// </summary>
    public static class ComingUp
    {
        public const int HomeCount = 2;

        public static IReadOnlyList<ComingUpItem> Next(
            DateTime nowUtc, int count,
            IEnumerable<MarketEvent>? usEvents = null,
            IEnumerable<CentralBankMeetingList>? meetings = null)
            => Upcoming(nowUtc, usEvents, meetings).Take(count).ToList();

        /// <summary>A bank's next rate decision ("fed" from the US seed, the others from the meetings file), or null.</summary>
        public static ComingUpItem? NextDecision(
            string bankId, DateTime nowUtc,
            IEnumerable<MarketEvent>? usEvents = null,
            IEnumerable<CentralBankMeetingList>? meetings = null)
            => Upcoming(nowUtc, usEvents, meetings).FirstOrDefault(i => i.BankId == bankId);

        private static IEnumerable<ComingUpItem> Upcoming(
            DateTime nowUtc, IEnumerable<MarketEvent>? usEvents, IEnumerable<CentralBankMeetingList>? meetings)
        {
            nowUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
            var today = DateOnly.FromDateTime(nowUtc);
            var items = new List<ComingUpItem>();
            foreach (var e in usEvents ?? MarketEventSeed.Load().Events)
            {
                if (e.Importance != MarketEventImportance.High || UsName(e) is not { } what) continue;
                items.Add(new ComingUpItem(e.Date, e.Precision == MarketEventPrecision.Exact ? e.MomentUtc : null, what,
                    e.Id.StartsWith("fomc", StringComparison.Ordinal) ? "fed" : null));
            }
            foreach (var list in meetings ?? CentralBankMeetings.Load())
                items.AddRange(list.Decisions);

            return items
                // A timed event has not happened until its moment; a day-only one stays listed all its day.
                .Where(i => i.MomentUtc is { } at ? at > nowUtc : i.Date >= today)
                .OrderBy(i => i.Date)
                .ThenBy(i => i.MomentUtc ?? DateTime.MaxValue);
        }

        /// <summary>The words for a seed event, by the source in its id ("cpi-2027-01-13").</summary>
        internal static string? UsName(MarketEvent e)
        {
            int dash = e.Id.IndexOf('-');
            return (dash < 0 ? e.Id : e.Id[..dash]) switch
            {
                "fomc" when e.SpokenName == "Fed decision" => "the Federal Reserve's rate decision",
                "cpi" => "US inflation, the Consumer Price Index (CPI)",
                "nfp" => "the US jobs report (nonfarm payrolls and unemployment)",
                "ppi" => "US producer prices, the Producer Price Index (PPI)",
                "gdp" => "US economic growth, gross domestic product (GDP)",
                _ => null,
            };
        }
    }
}
