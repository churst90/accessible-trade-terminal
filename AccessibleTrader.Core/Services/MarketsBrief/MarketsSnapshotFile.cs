using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>
    /// The day's fetch on disk, so a restart shows the last figures instead of nothing until the next
    /// refresh: the snapshot's day, every series as [date, value] pairs, and how each request went.
    /// Written to a temporary file and moved into place, so a crash mid-write never leaves half a file.
    /// </summary>
    public static class MarketsSnapshotFile
    {
        /// <summary>A snapshot this many days older than today is stale: the pages say when it was last updated.</summary>
        public const int StaleAfterDays = 2;

        public static bool IsStale(MarketsSnapshot snapshot, DateOnly today) => today.DayNumber - snapshot.Day.DayNumber > StaleAfterDays;

        public static string ToJson(MarketsFetchResult result)
        {
            var series = new JObject();
            foreach (var s in result.Snapshot.AllSeries.OrderBy(s => s.Id, StringComparer.Ordinal))
                series[s.Id] = new JArray(s.Points.Select(p => new JArray(Iso(p.Date), p.Value)));
            var sources = new JArray(result.Sources.Select(s => new JObject
            {
                ["id"] = s.Id,
                ["publisher"] = s.Publisher,
                ["credit"] = s.Credit,
                ["ok"] = s.Ok,
                ["error"] = s.Error,
                ["newest"] = s.Newest is { } d ? Iso(d) : null,
            }));
            return new JObject
            {
                ["day"] = Iso(result.Snapshot.Day),
                ["series"] = series,
                ["sources"] = sources,
            }.ToString(Formatting.None);
        }

        /// <summary>The saved fetch, or null when the text is not one (a damaged file is treated as no file).</summary>
        public static MarketsFetchResult? FromJson(string json)
        {
            try
            {
                var root = JObject.Parse(json);
                var day = Day((string?)root["day"]);
                var series = new List<MacroSeries>();
                foreach (var prop in (root["series"] as JObject)?.Properties() ?? Enumerable.Empty<JProperty>())
                    series.Add(new MacroSeries(prop.Name, (prop.Value as JArray ?? new JArray())
                        .Select(p => new MacroPoint(Day((string?)p[0]), (double)p[1]!))));
                var sources = (root["sources"] as JArray ?? new JArray())
                    .Select(s => new MarketsSourceStatus(
                        (string?)s["id"] ?? "", (string?)s["publisher"] ?? "", (string?)s["credit"] ?? "",
                        (bool?)s["ok"] ?? false, (string?)s["error"],
                        (string?)s["newest"] is { } n ? Day(n) : null))
                    .ToList();
                return new MarketsFetchResult(new MarketsSnapshot(day, series), sources);
            }
            catch (Exception ex) when (ex is JsonException or FormatException or InvalidCastException or ArgumentException or NullReferenceException)
            {
                return null;
            }
        }

        public static void Save(string path, MarketsFetchResult result)
        {
            string temp = path + ".tmp";
            File.WriteAllText(temp, ToJson(result));
            File.Move(temp, path, overwrite: true);
        }

        public static MarketsFetchResult? Load(string path) => File.Exists(path) ? FromJson(File.ReadAllText(path)) : null;

        private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private static DateOnly Day(string? s) => DateOnly.ParseExact(s ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
