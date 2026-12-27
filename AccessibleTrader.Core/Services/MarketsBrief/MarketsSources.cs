using System.Globalization;

namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>
    /// One request to one publisher, the reader for what comes back, and the credit line printed under
    /// its figures. Only publishers whose terms allow showing their figures are here (the checks and the
    /// ones waiting for permission are in docs/MARKETS_SITE_DESIGN.md, "Sources").
    /// </summary>
    public sealed record MacroSource(string Id, string Publisher, string Credit, Uri Url, Func<Stream, IReadOnlyList<MacroSeries>> Read);

    /// <summary>
    /// What the credits page (<c>/sources</c>) says about one publisher: its full name, what we take from
    /// it, and its terms page (null where none was found: the US Treasury's figures are federal work).
    /// <see cref="Id"/> is the page's anchor for it: fixed, never made from the display name.
    /// </summary>
    public sealed record MarketsPublisher(string Id, string Publisher, string FullName, string What, string? TermsUrl);

    /// <summary>The requests made once a day, with history enough for a year's rate moves and a month's change.</summary>
    public static class MarketsSources
    {
        /// <summary>How far back each request reaches: a year of central bank moves, plus room.</summary>
        public const int HistoryDays = 400;

        public const string NewYorkFedCredit =
            "Content from the New York Fed subject to the Terms of Use at newyorkfed.org. Accessible Trader is not affiliated with the New York Fed.";
        public const string EcbCredit = "Source: ECB.";
        public const string BankOfEnglandCredit =
            "Source: Bank of England. SONIA and/or SONIA Compounded Index data licensed under the Open Government Licence v3.0 and copyright the Governor and Company of the Bank of England.";
        public const string BankOfCanadaCredit = "Source: Bank of Canada.";
        public const string RbaCredit = "Source: Reserve Bank of Australia, licensed under CC BY 4.0.";
        public const string TreasuryCredit = "Source: U.S. Department of the Treasury.";
        public const string FedBoardCredit = "Source: Board of Governors of the Federal Reserve System.";
        public const string BisCredit = "Source: BIS (Bank for International Settlements), central bank policy rates.";

        /// <summary>
        /// Every publisher <see cref="For"/> asks, in the order the credits page lists them. Terms pages as
        /// read on 2026-12-27 (docs/MARKETS_SITE_DESIGN.md, "Sources").
        /// </summary>
        public static readonly IReadOnlyList<MarketsPublisher> Publishers = new MarketsPublisher[]
        {
            new("source-new-york-fed", "New York Fed", "Federal Reserve Bank of New York",
                "The Secured Overnight Financing Rate (SOFR), and the effective federal funds rate with the Federal Reserve's target range.",
                "https://www.newyorkfed.org/privacy/termsofuse"),
            new("source-ecb", "ECB", "European Central Bank",
                "The deposit facility rate, the euro short-term rate (€STR), and the 2-year and 10-year yields of the euro area's AAA-rated government bond curve.",
                "https://www.ecb.europa.eu/services/disclaimer/html/index.en.html"),
            new("source-bank-of-england", "Bank of England", "Bank of England",
                "Bank Rate and the Sterling Overnight Index Average (SONIA).",
                "https://www.bankofengland.co.uk/legal"),
            new("source-bank-of-canada", "Bank of Canada", "Bank of Canada",
                "The overnight rate target and the Canadian Overnight Repo Rate Average (CORRA).",
                "https://www.bankofcanada.ca/terms/"),
            new("source-reserve-bank-of-australia", "Reserve Bank of Australia", "Reserve Bank of Australia",
                "The cash rate target.",
                "https://www.rba.gov.au/copyright/"),
            new("source-bis", "BIS", "Bank for International Settlements",
                "The policy rates of the Bank of Japan, the Swiss National Bank and the People's Bank of China, from its central bank policy rate statistics.",
                "https://data.bis.org/help/legal#terms-of-permitted-use-of-bis-statistics"),
            new("source-us-treasury", "U.S. Treasury", "U.S. Department of the Treasury",
                "The 2-year and 10-year Treasury par yields.",
                null),
            new("source-federal-reserve-board", "Federal Reserve Board", "Board of Governors of the Federal Reserve System",
                "The nominal broad dollar index (H.10).",
                "https://www.federalreserve.gov/disclaimer.htm"),
        };

        public static IReadOnlyList<MacroSource> For(DateOnly today)
        {
            var from = today.AddDays(-HistoryDays);
            string iso = from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            string ecb(string flowAndKey) => $"https://data-api.ecb.europa.eu/service/data/{flowAndKey}?startPeriod={iso}&format=csvdata";

            var list = new List<MacroSource>
            {
                new("nyfed-sofr", "New York Fed", NewYorkFedCredit,
                    new Uri("https://markets.newyorkfed.org/api/rates/secured/sofr/last/300.json"), s => MacroReaders.NewYorkFed(Text(s))),
                new("nyfed-effr", "New York Fed", NewYorkFedCredit,
                    new Uri("https://markets.newyorkfed.org/api/rates/unsecured/effr/last/300.json"), s => MacroReaders.NewYorkFed(Text(s))),
                // The deposit rate has a row only when it changes, so a date window could hold none: ask for the last changes.
                new("ecb-dfr", "ECB", EcbCredit,
                    new Uri("https://data-api.ecb.europa.eu/service/data/FM/B.U2.EUR.4F.KR.DFR.LEV?lastNObservations=20&format=csvdata"),
                    s => MacroReaders.Ecb(Text(s), MacroIds.Ecb)),
                new("ecb-estr", "ECB", EcbCredit, new Uri(ecb("EST/B.EU000A2X2A25.WT")), s => MacroReaders.Ecb(Text(s), MacroIds.Estr)),
                new("ecb-2y", "ECB", EcbCredit, new Uri(ecb("YC/B.U2.EUR.4F.G_N_A.SV_C_YM.SR_2Y")), s => MacroReaders.Ecb(Text(s), MacroIds.Ea2Y)),
                new("ecb-10y", "ECB", EcbCredit, new Uri(ecb("YC/B.U2.EUR.4F.G_N_A.SV_C_YM.SR_10Y")), s => MacroReaders.Ecb(Text(s), MacroIds.Ea10Y)),
                new("boe", "Bank of England", BankOfEnglandCredit,
                    new Uri("https://www.bankofengland.co.uk/boeapps/database/_iadb-FromShowColumns.asp?csv.x=yes&Datefrom="
                        + from.ToString("dd/MMM/yyyy", CultureInfo.InvariantCulture)
                        + "&Dateto=now&SeriesCodes=IUDSOIA,IUDBEDR&CSVF=TN&UsingCodes=Y&VPD=Y&VFD=N"),
                    s => MacroReaders.BankOfEngland(Text(s))),
                new("boc", "Bank of Canada", BankOfCanadaCredit,
                    new Uri($"https://www.bankofcanada.ca/valet/observations/V39079,AVG.INTWO/json?start_date={iso}"),
                    s => MacroReaders.BankOfCanada(Text(s))),
                new("rba", "Reserve Bank of Australia", RbaCredit,
                    new Uri("https://www.rba.gov.au/statistics/tables/csv/f1-data.csv"), s => MacroReaders.ReserveBankOfAustralia(Text(s))),
                new("fed-h10", "Federal Reserve Board", FedBoardCredit,
                    new Uri("https://www.federalreserve.gov/datadownload/Output.aspx?rel=H10&series=122e3bcb627e8e53f1bf72a1a09cfb81&lastobs=300&from=&to=&filetype=csv&label=include&layout=seriescolumn"),
                    s => MacroReaders.FederalReserveBoard(Text(s))),
                new("bis", "BIS", BisCredit,
                    new Uri("https://data.bis.org/static/bulk/WS_CBPOL_csv_flat.zip"), s => MacroReaders.BisPolicyRates(s, from)),
            };
            // The Treasury publishes a file per year: last year's too, early in January.
            foreach (int year in new[] { from.Year, today.Year }.Distinct())
                list.Add(new MacroSource($"treasury-{year}", "U.S. Treasury", TreasuryCredit,
                    new Uri($"https://home.treasury.gov/resource-center/data-chart-center/interest-rates/daily-treasury-rates.csv/{year}/all?type=daily_treasury_yield_curve&field_tdr_date_value={year}&page&_format=csv"),
                    s => MacroReaders.Treasury(Text(s))));
            return list;
        }

        private static string Text(Stream s)
        {
            using var reader = new StreamReader(s, leaveOpen: true);
            return reader.ReadToEnd();
        }
    }

    /// <summary>
    /// How one request went: for the credits page's "as of" dates and the server log. A request that
    /// failed but whose earlier figures are still shown keeps their <see cref="Newest"/> date and the
    /// credit they were fetched under, so they are never shown uncredited.
    /// </summary>
    public sealed record MarketsSourceStatus(string Id, string Publisher, string Credit, bool Ok, string? Error, DateOnly? Newest);

    /// <summary>A day's fetch: the merged snapshot and how each request went.</summary>
    public sealed record MarketsFetchResult(MarketsSnapshot Snapshot, IReadOnlyList<MarketsSourceStatus> Sources);

    /// <summary>
    /// Makes the day's requests one after another (each publisher is asked once a day, never in
    /// parallel bursts) and merges what came back over the previous fetch, so a publisher that is
    /// down keeps yesterday's figures with their own dates, and their credit, rather than leaving a hole.
    /// </summary>
    public static class MarketsFetcher
    {
        /// <summary>Largest response read; the BIS zip is about 4 MB.</summary>
        public const long MaxResponseBytes = 32L * 1024 * 1024;

        public const string UserAgent = "AccessibleTrader-markets/1.0 (+https://accessibletrader.com/sources)";

        public static async Task<MarketsFetchResult> FetchAsync(
            HttpClient http, DateOnly today, MarketsFetchResult? previous, CancellationToken ct,
            IReadOnlyList<MacroSource>? sources = null)
        {
            var fetched = new List<MacroSeries>();
            var statuses = new List<MarketsSourceStatus>();
            foreach (var source in sources ?? MarketsSources.For(today))
            {
                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, source.Url);
                    request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
                    using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        statuses.Add(Failed(source, $"HTTP {(int)response.StatusCode}", previous));
                        continue;
                    }
                    using var body = new MemoryStream();
                    await using (var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
                        await CopyCappedAsync(stream, body, ct).ConfigureAwait(false);
                    body.Position = 0;
                    var series = source.Read(body).Where(s => s.Points.Count > 0).ToList();
                    if (series.Count == 0)
                    {
                        statuses.Add(Failed(source, "no figures in the response", previous));
                        continue;
                    }
                    fetched.AddRange(series);
                    statuses.Add(new(source.Id, source.Publisher, source.Credit, true, null, series.Max(s => s.Latest!.Value.Date)));
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    statuses.Add(Failed(source, ex.GetType().Name + ": " + ex.Message, previous));
                }
            }

            // Two requests can carry the same figure (the Treasury's two years): their points join.
            var merged = fetched
                .GroupBy(s => s.Id)
                .Select(g => new MacroSeries(g.Key, g.SelectMany(s => s.Points)))
                .ToDictionary(s => s.Id);
            if (previous is not null)
                foreach (var old in previous.Snapshot.AllSeries)
                    merged.TryAdd(old.Id, old);
            return new MarketsFetchResult(new MarketsSnapshot(today, merged.Values), statuses);
        }

        /// <summary>
        /// A failed request. When the previous fetch had figures from it (kept in the snapshot), its
        /// newest date and credit come along, so the page still credits them and says how old they are.
        /// </summary>
        private static MarketsSourceStatus Failed(MacroSource source, string error, MarketsFetchResult? previous)
            => previous?.Sources.FirstOrDefault(s => s.Id == source.Id && s.Newest is not null) is { } before
                ? new(source.Id, source.Publisher, before.Credit, false, error, before.Newest)
                : new(source.Id, source.Publisher, source.Credit, false, error, null);

        private static async Task CopyCappedAsync(Stream from, Stream to, CancellationToken ct)
        {
            var buffer = new byte[81920];
            long total = 0;
            int n;
            while ((n = await from.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                total += n;
                if (total > MaxResponseBytes) throw new InvalidDataException($"response larger than {MaxResponseBytes / (1024 * 1024)} MB");
                await to.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
            }
        }
    }
}
