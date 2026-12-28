using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>
    /// A feed one market page reads: its id, the publisher's name in words, the market page it belongs to,
    /// its feed and the only hosts its links may point to. A broad feed has Topic words: only an item
    /// whose title or summary has one of them is kept. CutsSummaries: the publisher cuts its summaries
    /// short, sometimes in the middle of a word, so one that does not end a sentence is cut again here.
    /// Split: an item whose title has one of its words goes to its market instead (FXStreet's gold, silver
    /// and oil stories are on the commodities page, not forex).
    /// </summary>
    public sealed record MarketsNewsSource(string Id, string Name, string Market, string FeedUrl, IReadOnlyList<string> Hosts,
        IReadOnlyList<string>? Topic = null, bool CutsSummaries = false, (string Market, IReadOnlyList<string> Words)? Split = null);

    /// <summary>
    /// One headline, word for word from its publisher: the title is the link text, Published the day in
    /// words, Summary the publisher's own summary as plain text, cut to <see cref="MarketsNews.SummaryLength"/>
    /// ("" when there is none). Market and SourceName come from the source, so the pages need no list of their own.
    /// </summary>
    public sealed record MarketsNewsItem(string Source, string Title, string Url, DateTime PublishedUtc, string Published,
        string Summary = "", string Market = "", string SourceName = "");

    /// <summary>
    /// Each market page's headlines (Cody, 2026-12-28: "one headline ... under each market"; "use whichever
    /// ones fill the requirement for each market page. We aren't hosting the articles, we're just posting
    /// the headline and the headline is the link to their site and maybe a 3 line excerpt"). Read
    /// 2026-12-28 from samples of each feed. Only the Federal Reserve Board and the European Central Bank
    /// say in writing that their releases may be reused; the other publishers' terms say nothing about
    /// their feeds, a risk Cody accepted: the page shows the headline as the publisher's link, the
    /// publisher's own short summary and its name, never the article. Titles are kept as published.
    /// </summary>
    public static class MarketsNews
    {
        /// <summary>Items kept from one feed, and items shown on one market page.</summary>
        public const int PerSource = 5, Shown = 6;

        /// <summary>A summary longer than this is cut at a word, about three lines on a page.</summary>
        public const int SummaryLength = 300;

        private static MarketsNewsSource Source(string id, string name, string market, string url, params string[] hosts) => new(id, name, market, url, hosts);

        // The feeds for bonds, indices and the economy carry personal finance, stock tips and features as well (MarketWatch's top
        // stories, 2026-12-28: a retirement question, tax moves, places to live): these words keep the
        // stories about that market.
        private static readonly string[] BondWords = { "bond", "bonds", "yield", "yields", "Treasury", "Treasuries", "Fed", "Federal Reserve",
            "central bank", "ECB", "rate", "rates", "inflation", "debt", "credit", "fixed income" };
        private static readonly string[] IndexWords = { "stocks", "stock market", "S&P", "S&P 500", "Dow", "Nasdaq", "Russell", "Wall Street",
            "index", "indexes", "indices", "futures", "ETF", "ETFs", "investors", "Fed" };
        // FXStreet's two feeds are currencies and commodities together ("Gold Price Forecast: XAU/USD ...",
        // "WTI rallies ...", 2026-12-28): a title with one of these words is a commodities story.
        private static readonly string[] CommodityWords = { "gold", "XAU", "silver", "XAG", "oil", "WTI", "Brent", "crude", "natural gas",
            "copper", "platinum", "palladium", "OPEC", "commodity", "commodities" };
        private static readonly string[] EconomyWords = { "economy", "economic", "economist", "economists", "GDP", "inflation", "prices",
            "jobs", "payrolls", "unemployment", "jobless", "wages", "recession", "growth", "Fed", "Federal Reserve", "central bank", "ECB",
            "rate", "rates", "tariff", "tariffs", "consumer", "spending", "manufacturing", "housing", "deficit", "debt", "bond", "bonds", "yield", "yields" };

        public static readonly IReadOnlyList<MarketsNewsSource> Sources = new[]
        {
            // Bonds: the central banks set the rates bonds follow; CNBC's finance feed carries the rest.
            Source("fed", "Federal Reserve Board", "bonds", "https://www.federalreserve.gov/feeds/press_monetary.xml", "www.federalreserve.gov"),
            Source("ecb", "European Central Bank", "bonds", "https://www.ecb.europa.eu/rss/press.html", "www.ecb.europa.eu"),
            Source("cnbc-finance", "CNBC", "bonds", "https://search.cnbc.com/rs/search/combinedcms/view.xml?partnerId=wrss01&id=10000664", "www.cnbc.com") with { Topic = BondWords },
            Source("coindesk", "CoinDesk", "crypto", "https://www.coindesk.com/arc/outboundfeeds/rss", "www.coindesk.com"),
            Source("theblock", "The Block", "crypto", "https://www.theblock.co/rss.xml", "www.theblock.co"),
            Source("decrypt", "Decrypt", "crypto", "https://decrypt.co/feed", "decrypt.co"),
            Source("fxstreet-news", "FXStreet", "forex", "https://www.fxstreet.com/rss/news", "www.fxstreet.com") with { Split = ("commodities", CommodityWords) },
            Source("fxstreet-analysis", "FXStreet", "forex", "https://www.fxstreet.com/rss/analysis", "www.fxstreet.com") with { Split = ("commodities", CommodityWords) },
            Source("marketwatch", "MarketWatch", "indices", "https://feeds.content.dowjones.io/public/rss/mw_topstories", "www.marketwatch.com") with { Topic = IndexWords },
            Source("cnbc-investing", "CNBC", "indices", "https://search.cnbc.com/rs/search/combinedcms/view.xml?partnerId=wrss01&id=15839069", "www.cnbc.com") with { Topic = IndexWords },
            Source("bea", "Bureau of Economic Analysis", "macro", "https://apps.bea.gov/rss/rss.xml", "www.bea.gov", "apps.bea.gov"),
            Source("cnbc-economy", "CNBC", "macro", "https://search.cnbc.com/rs/search/combinedcms/view.xml?partnerId=wrss01&id=20910258", "www.cnbc.com") with { Topic = EconomyWords },
        }.Concat(
            // Stocks: Yahoo Finance's feed for each company the stocks page prices. Half its links go to
            // other sites; only Yahoo's own are kept, so each headline's link and name agree. Its summaries
            // stop at about 100 or 500 characters wherever that falls ("spending on artificial intelli").
            MarketsStocks.Listings.Where(l => l.Group == MarketsStocks.Company).Select(l => Source("yahoo-" + l.Symbol.ToLowerInvariant(), "Yahoo Finance", "stocks",
                "https://feeds.finance.yahoo.com/rss/2.0/headline?s=" + l.Symbol + "&region=US&lang=en-US", "finance.yahoo.com") with { CutsSummaries = true }))
        .ToList();

        /// <summary>The markets with headlines, in the home page's order.</summary>
        public static readonly IReadOnlyList<string> Markets = new[] { "stocks", "crypto", "forex", "commodities", "bonds", "indices", "macro" };

        /// <summary>
        /// A feed's items, newest first, at most <see cref="PerSource"/> for each market it feeds: those with
        /// a title, a date and an https link on one of the source's own hosts (any other link is dropped,
        /// never shown). Null when the feed is not RSS, so the old items are kept.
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
                string title = Words(System.Net.WebUtility.HtmlDecode((string?)item.Element("title") ?? ""));
                if (title.Length == 0 || Link((string?)item.Element("link"), source.Hosts) is not { } url) continue;
                if (Date((string?)item.Element("pubDate")) is not { } utc) continue;
                string summary = Summary((string?)item.Element("description"), title, source.CutsSummaries);
                if (source.Topic is { } topic && !OnTopic(title + " " + summary, topic)) continue;
                items.Add(new MarketsNewsItem(source.Id, title, url, utc, MarketsWords.Date(DateOnly.FromDateTime(utc)),
                    summary, MarketOf(source, title), source.Name));
            }
            return items.OrderByDescending(i => i.PublishedUtc).GroupBy(i => i.Market)
                .SelectMany(g => g.Take(PerSource)).OrderByDescending(i => i.PublishedUtc).ToList();
        }

        /// <summary>The market a story from <paramref name="source"/> belongs to: its split's when the title has one of the split's words.</summary>
        public static string MarketOf(MarketsNewsSource source, string title)
            => source.Split is { } split && OnTopic(title, split.Words) ? split.Market : source.Market;

        /// <summary>
        /// One market page's headlines: newest first, at most <paramref name="count"/>, each story once
        /// (Yahoo lists one story under every company it names, so a link or a title seen already is skipped).
        /// </summary>
        public static IReadOnlyList<MarketsNewsItem> ForMarket(IEnumerable<MarketsNewsItem> items, string market, int count = Shown)
        {
            var urls = new HashSet<string>(StringComparer.Ordinal);
            var titles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return items.Where(i => i.Market == market).OrderByDescending(i => i.PublishedUtc)
                .Where(i => urls.Add(i.Url) & titles.Add(i.Title)).Take(count).ToList();
        }

        /// <summary>Every market's headlines, by its id.</summary>
        public static IReadOnlyDictionary<string, IReadOnlyList<MarketsNewsItem>> ByMarket(IReadOnlyList<MarketsNewsItem> items)
            => Markets.ToDictionary(m => m, m => ForMarket(items, m));

        /// <summary>An absolute https link on one of <paramref name="hosts"/>, with doubled slashes in its path made single (the ECB's feed has "//press"), or null.</summary>
        internal static string? Link(string? text, IReadOnlyList<string> hosts)
        {
            if (!Uri.TryCreate((text ?? "").Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
                || !hosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase) || !uri.IsDefaultPort || uri.UserInfo.Length > 0) return null;
            string path = uri.AbsolutePath;
            while (path.Contains("//", StringComparison.Ordinal)) path = path.Replace("//", "/", StringComparison.Ordinal);
            return $"https://{uri.Host.ToLowerInvariant()}{path}{uri.Query}";
        }

        // RSS dates end in an offset or a zone name; .NET reads GMT but not the US zones the BEA uses ("08:30:00 EST").
        private static readonly Dictionary<string, string> Zones = new(StringComparer.OrdinalIgnoreCase)
        {
            ["UT"] = "+0000", ["UTC"] = "+0000", ["GMT"] = "+0000", ["Z"] = "+0000",
            ["EST"] = "-0500", ["EDT"] = "-0400", ["CST"] = "-0600", ["CDT"] = "-0500",
            ["MST"] = "-0700", ["MDT"] = "-0600", ["PST"] = "-0800", ["PDT"] = "-0700",
        };

        /// <summary>An RSS date in UTC, or null when it cannot be read.</summary>
        internal static DateTime? Date(string? text)
        {
            string date = (text ?? "").Trim();
            int space = date.LastIndexOf(' ');
            if (space > 0 && Zones.TryGetValue(date[(space + 1)..], out var offset)) date = date[..space] + " " + offset;
            return DateTimeOffset.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var published)
                ? published.UtcDateTime : null;
        }

        /// <summary>
        /// The publisher's summary as plain text: tags removed, entities read, spaces made single, a
        /// "The post ... appeared first on ..." footer and the BEA's "Full Text" link dropped, as are a credit
        /// in front ("Investing.com -- ", a newswire dateline, "Key Takeaways"); the publisher's own "..." or
        /// "[...]" read as one ellipsis. When <paramref name="publisherCuts"/> and it does not end a sentence, the publisher
        /// stopped it part way: it ends at its last whole sentence if that keeps half, else at its last whole
        /// word with an ellipsis. Past <see cref="SummaryLength"/>, cut after its last whole sentence, else at
        /// a word with an ellipsis. "" when there is none or it only repeats the title.
        /// </summary>
        internal static string Summary(string? html, string title, bool publisherCuts = false)
        {
            string text = System.Text.RegularExpressions.Regex.Replace(html ?? "", @"<(script|style)\b[^>]*>.*?</\1\s*>", " ",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Singleline);
            text = System.Text.RegularExpressions.Regex.Replace(text, "<[^>]*>", " ");
            text = Words(System.Net.WebUtility.HtmlDecode(text));
            text = System.Text.RegularExpressions.Regex.Replace(text, @"\s*The post .{1,400}? appeared first on .{1,200}$", "");
            text = System.Text.RegularExpressions.Regex.Replace(text, @"\s*\bFull Text$", "");
            text = System.Text.RegularExpressions.Regex.Replace(text,
                @"^(?:[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)*\.(?:com|net|org)|[^/]{1,160}?/\s*[A-Za-z][A-Za-z .-]{0,30}/)\s*(?:--|\u2014|\u2013)\s+", "");
            text = System.Text.RegularExpressions.Regex.Replace(text, @"^Key Takeaways\s*", "");
            text = System.Text.RegularExpressions.Regex.Replace(text, @"\s*(?:\[(?:\u2026|\.\.\.)\]|\.\.\.)$", "\u2026");
            if (text.Length == 0 || string.Equals(text.TrimEnd('.'), title.TrimEnd('.'), StringComparison.OrdinalIgnoreCase)) return "";
            if (publisherCuts && !".!?\u2026\"\u201D\u2019')]".Contains(text[^1]))
            {
                int end = text.LastIndexOf(". ", StringComparison.Ordinal);
                int word = text.LastIndexOf(' ');
                text = end >= text.Length / 2 ? text[..(end + 1)]
                    : (word > 0 ? text[..word] : text).TrimEnd(' ', ',', ';', ':', '-', '.', '&') + "\u2026";
            }
            if (text.Length <= SummaryLength) return text;
            // A whole sentence reads better than a cut one: end at the last full stop past halfway, if any.
            int stop = text.LastIndexOf(". ", SummaryLength - 1, StringComparison.Ordinal);
            if (stop > SummaryLength / 2) return text[..(stop + 1)];
            int cut = text.LastIndexOf(' ', SummaryLength);
            return text[..(cut > SummaryLength / 2 ? cut : SummaryLength)].TrimEnd(' ', ',', ';', ':', '-', '.') + "\u2026";
        }

        /// <summary>Whether <paramref name="text"/> has one of the words, whole and in any case ("rate" is not "corporate").</summary>
        internal static bool OnTopic(string text, IReadOnlyList<string> words)
            => words.Any(w => System.Text.RegularExpressions.Regex.IsMatch(text, @"(?<![\p{L}\p{N}])" + System.Text.RegularExpressions.Regex.Escape(w) + @"(?![\p{L}\p{N}])",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase));

        private static string Words(string text) => string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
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
                // Kept items take the source's market and name as they are now, so an item saved before a
                // source moved still shows on the right page.
                else items.AddRange(previous.Where(p => p.Source == source.Id).Select(p => p with { Market = MarketsNews.MarketOf(source, p.Title), SourceName = source.Name }));
            }
            return new Result(items, answered, asked);
        }
    }
}
