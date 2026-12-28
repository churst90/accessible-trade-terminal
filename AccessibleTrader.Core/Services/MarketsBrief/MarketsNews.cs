using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>An official source the news page reads: its id, its name in words, its feed and the only host its links may point to.</summary>
    public sealed record MarketsNewsSource(string Id, string Name, string FeedUrl, string Host);

    /// <summary>One headline, word for word from its publisher: the title is the link text, Published the day in words.</summary>
    public sealed record MarketsNewsItem(string Source, string Title, string Url, DateTime PublishedUtc, string Published);

    /// <summary>
    /// The news page's official headlines (Cody, 2026-12-28: official sources only, no moving ticker).
    /// Only publishers whose terms allow it on a commercial site, read 2026-12-28: the Federal Reserve
    /// Board ("in the public domain ... may be copied and distributed without permission", cite the
    /// Board) and the European Central Bank (free use with the ECB cited and nothing changed). The Bank of
    /// England and the Bank of Japan allow non-commercial use only, and no crypto news site allows its
    /// headlines to be reused, so none of them is read. Titles are kept as published, trimmed of spaces.
    /// </summary>
    public static class MarketsNews
    {
        public const int PerSource = 5;

        public static readonly IReadOnlyList<MarketsNewsSource> Sources = new[]
        {
            new MarketsNewsSource("fed", "Federal Reserve Board", "https://www.federalreserve.gov/feeds/press_monetary.xml", "www.federalreserve.gov"),
            new MarketsNewsSource("ecb", "European Central Bank", "https://www.ecb.europa.eu/rss/press.html", "www.ecb.europa.eu"),
        };

        /// <summary>
        /// A feed's items, newest first, at most <see cref="PerSource"/>: those with a title, a date and an
        /// https link on the source's own host (any other link is dropped, never shown). Null when the feed
        /// is not RSS, so the old items are kept.
        /// </summary>
        public static IReadOnlyList<MarketsNewsItem>? Parse(MarketsNewsSource source, string xml)
        {
            XDocument doc;
            try
            {
                using var reader = XmlReader.Create(new StringReader(xml),
                    new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
                doc = XDocument.Load(reader);
            }
            catch (XmlException) { return null; }
            if (doc.Root?.Name.LocalName != "rss" || doc.Root.Element("channel") is not { } channel) return null;

            var items = new List<MarketsNewsItem>();
            foreach (var item in channel.Elements("item"))
            {
                string title = string.Join(" ", ((string?)item.Element("title") ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                if (title.Length == 0 || Link((string?)item.Element("link"), source.Host) is not { } url) continue;
                if (!DateTimeOffset.TryParse(((string?)item.Element("pubDate") ?? "").Trim(), CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal, out var published)) continue;
                var utc = published.UtcDateTime;
                items.Add(new MarketsNewsItem(source.Id, title, url, utc, MarketsWords.Date(DateOnly.FromDateTime(utc))));
            }
            return items.OrderByDescending(i => i.PublishedUtc).Take(PerSource).ToList();
        }

        /// <summary>An absolute https link on <paramref name="host"/>, with doubled slashes in its path made single (the ECB's feed has "//press"), or null.</summary>
        internal static string? Link(string? text, string host)
        {
            if (!Uri.TryCreate((text ?? "").Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
                || !string.Equals(uri.Host, host, StringComparison.OrdinalIgnoreCase) || !uri.IsDefaultPort || uri.UserInfo.Length > 0) return null;
            string path = uri.AbsolutePath;
            while (path.Contains("//", StringComparison.Ordinal)) path = path.Replace("//", "/", StringComparison.Ordinal);
            return $"https://{uri.Host}{path}{uri.Query}";
        }
    }

    /// <summary>Asks each news source's feed, a second apart. A source that fails keeps its old items.</summary>
    public static class MarketsNewsFetcher
    {
        public sealed record Result(IReadOnlyList<MarketsNewsItem> Items, int Answered, int Asked);

        public static async Task<Result> FetchAsync(HttpClient http, IReadOnlyList<MarketsNewsItem> previous, CancellationToken ct,
            IReadOnlyList<MarketsNewsSource>? sources = null, Func<TimeSpan, CancellationToken, Task>? pause = null)
        {
            pause ??= Task.Delay;
            var items = new List<MarketsNewsItem>();
            int asked = 0, answered = 0;
            foreach (var source in sources ?? MarketsNews.Sources)
            {
                if (asked > 0) await pause(MarketsCryptoFetcher.Pause, ct).ConfigureAwait(false);
                asked++;
                if (await MarketsFeeds.GetAsync(http, source.FeedUrl, ct).ConfigureAwait(false) is { } xml
                    && MarketsNews.Parse(source, xml) is { } fresh)
                {
                    answered++;
                    items.AddRange(fresh);
                }
                else items.AddRange(previous.Where(p => p.Source == source.Id));
            }
            return new Result(items, answered, asked);
        }
    }
}
