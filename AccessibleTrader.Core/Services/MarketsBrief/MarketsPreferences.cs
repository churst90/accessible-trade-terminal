using System.Text.Json;
using System.Text.Json.Serialization;

namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>
    /// What the morning email holds and when it comes (docs/MARKETS_SITE_DESIGN.md, "For signed-in
    /// people"). <see cref="Send"/> starts as false: nobody gets email without choosing it (lead's
    /// review 2026-12-27). The content choices start on, so nobody starts with an empty email, except
    /// the big picture, which is long.
    /// </summary>
    public sealed record MarketsEmailChoices
    {
        public bool Send { get; init; }
        public bool Changes { get; init; } = true;
        public bool MarketLines { get; init; } = true;
        public bool ComingUp { get; init; } = true;
        public bool WeekAhead { get; init; } = true;
        public bool BigPicture { get; init; }
        /// <summary>The hour it comes, 0 to 23, in <see cref="TimeZone"/>.</summary>
        public int Hour { get; init; } = 7;
        /// <summary>An IANA time zone from <see cref="MarketsTimeZones.All"/>.</summary>
        public string TimeZone { get; init; } = MarketsTimeZones.Default;
        public bool EveryDay { get; init; }
        public bool Short { get; init; } = true;
        /// <summary>On a quiet day, one line saying there is nothing new (true) or nothing at all (false).</summary>
        public bool QuietOneLine { get; init; }
    }

    /// <summary>
    /// One account's markets choices, saved as JSON on the account: the markets it follows (the market
    /// pages' Follow buttons and the email settings' checkboxes write this same list) and its email
    /// choices. Whatever is read back is put in order first, so a hand-edited or older value can never
    /// name a market that does not exist or an hour that is not on the clock.
    /// </summary>
    public sealed record MarketsPreferences
    {
        public IReadOnlyList<string> Follows { get; init; } = Array.Empty<string>();
        public MarketsEmailChoices Email { get; init; } = new();

        public static MarketsPreferences Default { get; } = new();

        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        };

        /// <summary>The saved value read back, in order; the defaults for null, empty or unreadable text.</summary>
        public static MarketsPreferences Parse(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return Default;
            try
            {
                return (JsonSerializer.Deserialize<MarketsPreferences>(json, Json) ?? Default).Normalised();
            }
            catch (JsonException)
            {
                return Default;
            }
        }

        public string ToJson() => JsonSerializer.Serialize(Normalised(), Json);

        /// <summary>
        /// Known markets only, each once, in the pages' order; an hour on the clock; a time zone the
        /// server knows (else the default).
        /// </summary>
        public MarketsPreferences Normalised()
        {
            var email = Email ?? new MarketsEmailChoices();
            return this with
            {
                Follows = MarketsMarketPages.Ids.Where(id => (Follows ?? Array.Empty<string>()).Contains(id)).ToList(),
                Email = email with
                {
                    Hour = email.Hour is >= 0 and <= 23 ? email.Hour : new MarketsEmailChoices().Hour,
                    TimeZone = MarketsTimeZones.Find(email.TimeZone) is not null ? email.TimeZone! : MarketsTimeZones.Default,
                },
            };
        }

        /// <summary>The same choices with <paramref name="market"/> followed or not. Following twice changes nothing.</summary>
        public MarketsPreferences WithFollow(string market, bool follow)
        {
            var set = new HashSet<string>(Follows);
            if (follow) set.Add(market); else set.Remove(market);
            return (this with { Follows = set.ToList() }).Normalised();
        }
    }

    /// <summary>The time zones the email settings offer, by region, each named by a city people know.</summary>
    public static class MarketsTimeZones
    {
        public const string Default = "America/New_York";

        public sealed record Zone(string Id, string Name);

        public static readonly IReadOnlyList<Zone> All = new Zone[]
        {
            new("Pacific/Honolulu", "Honolulu (US Hawaii)"),
            new("America/Anchorage", "Anchorage (US Alaska)"),
            new("America/Los_Angeles", "Los Angeles (US Pacific)"),
            new("America/Vancouver", "Vancouver (Canada Pacific)"),
            new("America/Denver", "Denver (US Mountain)"),
            new("America/Phoenix", "Phoenix (US Arizona)"),
            new("America/Chicago", "Chicago (US Central)"),
            new("America/Mexico_City", "Mexico City"),
            new("America/New_York", "New York (US Eastern)"),
            new("America/Toronto", "Toronto (Canada Eastern)"),
            new("America/Bogota", "Bogota"),
            new("America/Halifax", "Halifax (Canada Atlantic)"),
            new("America/Sao_Paulo", "Sao Paulo"),
            new("America/Argentina/Buenos_Aires", "Buenos Aires"),
            new("UTC", "UTC"),
            new("Europe/London", "London"),
            new("Europe/Dublin", "Dublin"),
            new("Africa/Lagos", "Lagos"),
            new("Europe/Paris", "Paris"),
            new("Europe/Berlin", "Berlin"),
            new("Europe/Zurich", "Zurich"),
            new("Africa/Johannesburg", "Johannesburg"),
            new("Europe/Athens", "Athens"),
            new("Europe/Istanbul", "Istanbul"),
            new("Africa/Nairobi", "Nairobi"),
            new("Asia/Dubai", "Dubai"),
            new("Asia/Kolkata", "India (Kolkata)"),
            new("Asia/Singapore", "Singapore"),
            new("Asia/Hong_Kong", "Hong Kong"),
            new("Asia/Shanghai", "China (Shanghai)"),
            new("Asia/Tokyo", "Tokyo"),
            new("Asia/Seoul", "Seoul"),
            new("Australia/Perth", "Perth"),
            new("Australia/Sydney", "Sydney"),
            new("Pacific/Auckland", "Auckland"),
        };

        /// <summary>The zone with this id from the list, or null.</summary>
        public static Zone? Find(string? id) => All.FirstOrDefault(z => z.Id == id);

        /// <summary>The server's clock for a listed zone; UTC if the machine does not know it.</summary>
        public static TimeZoneInfo Clock(string id)
            => TimeZoneInfo.TryFindSystemTimeZoneById(id, out var tz) ? tz : TimeZoneInfo.Utc;

        /// <summary>"12 midnight", "7 a.m.", "12 noon", "6 p.m.": the site's 12-hour style.</summary>
        public static string Hour(int hour) => hour switch
        {
            0 => "12 midnight",
            12 => "12 noon",
            < 12 => hour + " a.m.",
            _ => (hour - 12) + " p.m.",
        };
    }
}
