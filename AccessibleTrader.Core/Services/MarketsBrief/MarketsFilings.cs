using System.Globalization;
using AccessibleTrader.Core.Services.Headlines;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>One large company the home page's "Latest company filings" follows. <see cref="EdgarName"/> is
    /// how EDGAR's feed names it: a feed under any other name is not used, so a wrong or reused CIK shows
    /// nothing rather than another company's filing under this name.</summary>
    public sealed record FilingCompany(string Ticker, string Name, int Cik, string EdgarName);

    /// <summary>
    /// One line of "Latest company filings": <see cref="Link"/> is the link's text ("Apple's quarterly
    /// report"), <see cref="Url"/> the filing on sec.gov, and the date follows as plain text
    /// (<see cref="FiledWords"/>, "23 December", with <see cref="Filed"/> for the time element). The date
    /// is New York's, as EDGAR stamps it.
    /// </summary>
    public sealed record MarketsFiling(string Ticker, string Company, string Link, string Url, DateTime AcceptedUtc, string Filed, string FiledWords);

    /// <summary>
    /// The home page's newest important filings by large, well-known companies (docs/MARKETS_SITE_DESIGN.md,
    /// "Latest company filings"): annual and quarterly reports, and the 8-Ks that carry news (earnings,
    /// leadership changes, deals, restatements). One per company, so the five lines name five companies.
    /// A static list rebuilt every hour on the server: nothing on the page moves.
    /// </summary>
    public static class MarketsFilings
    {
        public const int Shown = 5;

        /// <summary>The forms asked for, one request each per company: a bank files hundreds of prospectuses a
        /// month, so an unfiltered feed would bury its quarterly report.</summary>
        public static readonly IReadOnlyList<string> Forms = new[] { "10-K", "10-Q", "8-K" };

        /// <summary>CIKs checked against EDGAR's ticker map on 2026-12-28 (ExxonMobil's is its new holding
        /// company's).</summary>
        public static readonly IReadOnlyList<FilingCompany> Companies = new FilingCompany[]
        {
            new("AAPL", "Apple", 320193, "Apple"),
            new("MSFT", "Microsoft", 789019, "Microsoft"),
            new("NVDA", "Nvidia", 1045810, "Nvidia"),
            new("GOOGL", "Alphabet", 1652044, "Alphabet"),
            new("AMZN", "Amazon", 1018724, "Amazon"),
            new("META", "Meta", 1326801, "Meta Platforms"),
            new("TSLA", "Tesla", 1318605, "Tesla"),
            new("BRK-B", "Berkshire Hathaway", 1067983, "Berkshire Hathaway"),
            new("JPM", "JPMorgan Chase", 19617, "JPMorgan Chase"),
            new("V", "Visa", 1403161, "Visa"),
            new("WMT", "Walmart", 104169, "Walmart"),
            new("XOM", "ExxonMobil", 2115436, "ExxonMobil"),
            new("JNJ", "Johnson & Johnson", 200406, "Johnson & Johnson"),
            new("PG", "Procter & Gamble", 80424, "Procter & Gamble"),
            new("KO", "Coca-Cola", 21344, "Coca Cola"),
            new("NFLX", "Netflix", 1065280, "Netflix"),
            new("COST", "Costco", 909832, "Costco"),
            new("DIS", "Disney", 1744489, "Walt Disney"),
            new("BAC", "Bank of America", 70858, "Bank of America"),
            new("LLY", "Eli Lilly", 59478, "Eli Lilly"),
            new("MA", "Mastercard", 1141391, "Mastercard"),
            new("HD", "Home Depot", 354950, "Home Depot"),
            new("UNH", "UnitedHealth", 731766, "UnitedHealth"),
            new("AVGO", "Broadcom", 1730168, "Broadcom"),
            new("ORCL", "Oracle", 1341439, "Oracle"),
        };

        // 8-K items worth a line, most newsworthy first: an 8-K with several is named by the first.
        private static readonly (string Item, string Words)[] NewsItems =
        {
            ("2.02", "earnings results"),
            ("1.03", "bankruptcy filing"),
            ("4.02", "restatement notice"),
            ("1.05", "cybersecurity incident report"),
            ("5.01", "change in control"),
            ("2.01", "completed acquisition or sale"),
            ("2.06", "asset write-down"),
            ("4.01", "change of auditor"),
            ("3.01", "stock listing notice"),
            ("5.02", "leadership change"),
        };

        /// <summary>The feed for one company and form, newest first, without insider-trade forms.</summary>
        public static string AtomUrl(FilingCompany company, string form)
            => "https://www.sec.gov/cgi-bin/browse-edgar?action=getcompany"
               + $"&CIK={company.Cik.ToString("D10", CultureInfo.InvariantCulture)}&type={Uri.EscapeDataString(form)}"
               + "&dateb=&owner=exclude&count=10&output=atom";

        /// <summary>What the filing is, in words ("quarterly report"), or null when it does not get a line:
        /// amendments, other forms, and 8-Ks with no news item.</summary>
        public static string? What(string form, IReadOnlyList<string> items)
        {
            switch (form.Trim().ToUpperInvariant())
            {
                case "10-K": return "annual report";
                case "10-Q": return "quarterly report";
                case "8-K":
                    foreach (var (item, words) in NewsItems)
                        if (items.Contains(item)) return words;
                    return null;
                default: return null;
            }
        }

        /// <summary>"Apple's", "Johnson & Johnson's"; a name ending in s takes the apostrophe alone.</summary>
        public static string Possessive(string name) => name.EndsWith('s') ? name + "'" : name + "'s";

        /// <summary>True when EDGAR's name for the feed is the company's: letters and digits only, ignoring
        /// case, so "COCA COLA CO" and "Coca-Cola Co" both match "Coca Cola".</summary>
        public static bool IsCompany(FilingCompany company, string edgarName)
        {
            string want = Squash(company.EdgarName);
            return want.Length > 0 && Squash(edgarName).StartsWith(want, StringComparison.Ordinal);
        }

        /// <summary>The company's newest filing that gets a line, or null.</summary>
        public static MarketsFiling? Newest(FilingCompany company, IEnumerable<EdgarFiling> filings)
        {
            foreach (var f in filings.OrderByDescending(f => f.AcceptedUtc))
            {
                if (What(f.Form, f.Items) is not { } what) continue;
                if (!f.Url.StartsWith("https://www.sec.gov/", StringComparison.Ordinal)) continue;
                var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(f.AcceptedUtc, DateTimeKind.Utc), ExchangeTime.UsEastern));
                return new MarketsFiling(company.Ticker, company.Name, $"{Possessive(company.Name)} {what}", f.Url,
                    DateTime.SpecifyKind(f.AcceptedUtc, DateTimeKind.Utc),
                    day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), MarketsWords.ShortDate(day));
            }
            return null;
        }

        /// <summary>The lines shown: the newest <paramref name="count"/>, one per company.</summary>
        public static IReadOnlyList<MarketsFiling> Latest(IEnumerable<MarketsFiling> perCompany, int count = Shown)
            => perCompany.GroupBy(f => f.Ticker, StringComparer.Ordinal)
                .Select(g => g.OrderByDescending(f => f.AcceptedUtc).First())
                .OrderByDescending(f => f.AcceptedUtc).ThenBy(f => f.Ticker, StringComparer.Ordinal)
                .Take(count).ToList();

        private static string Squash(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
    }

    /// <summary>A check of every company: the newest line for each (old lines kept for a company whose
    /// requests all failed) and how many requests answered.</summary>
    public sealed record MarketsFilingsResult(IReadOnlyList<MarketsFiling> PerCompany, int Answered, int Asked);

    /// <summary>
    /// Asks EDGAR for each company's recent filings, one request at a time with a pause between, well
    /// inside the SEC's fair-access limit of ten a second. www.sec.gov answers 403 to an agent without a
    /// contact address, so the agent carries one.
    /// </summary>
    public static class MarketsFilingsFetcher
    {
        public const string UserAgent = "AccessibleTrader-markets/1.0 (support@accessibletrader.com)";
        public static readonly TimeSpan Pause = TimeSpan.FromSeconds(1);
        public const long MaxResponseBytes = 1024 * 1024;

        public static async Task<MarketsFilingsResult> FetchAsync(HttpClient http, IReadOnlyList<MarketsFiling> previous, CancellationToken ct,
            IReadOnlyList<FilingCompany>? companies = null, Func<TimeSpan, CancellationToken, Task>? pause = null)
        {
            pause ??= Task.Delay;
            var lines = new List<MarketsFiling>();
            int asked = 0, answered = 0;
            foreach (var company in companies ?? MarketsFilings.Companies)
            {
                var found = new List<EdgarFiling>();
                foreach (var form in MarketsFilings.Forms)
                {
                    if (asked > 0) await pause(Pause, ct).ConfigureAwait(false);
                    asked++;
                    if (await AskAsync(http, company, form, ct).ConfigureAwait(false) is not { } filings) continue;
                    answered++;
                    found.AddRange(filings);
                }
                // A failed request keeps what was there before: the old line competes with the new ones.
                var candidates = new List<MarketsFiling>();
                if (MarketsFilings.Newest(company, found) is { } fresh) candidates.Add(fresh);
                candidates.AddRange(previous.Where(p => p.Ticker == company.Ticker));
                if (candidates.Count > 0) lines.Add(candidates.OrderByDescending(c => c.AcceptedUtc).First());
            }
            return new MarketsFilingsResult(lines, answered, asked);
        }

        private static async Task<IReadOnlyList<EdgarFiling>?> AskAsync(HttpClient http, FilingCompany company, string form, CancellationToken ct)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, MarketsFilings.AtomUrl(company, form));
                request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) return null;
                if (response.Content.Headers.ContentLength > MaxResponseBytes) return null;
                string xml = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                if (xml.Length > MaxResponseBytes) return null;
                if (!MarketsFilings.IsCompany(company, EdgarFilingParser.CompanyName(xml))) return null;
                return EdgarFilingParser.ParseAtom(xml, company.Ticker);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException) { return null; }
        }
    }
}
