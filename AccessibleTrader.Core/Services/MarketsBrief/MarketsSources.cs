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
    /// it, and its terms page (null where none was found: the US Treasury's and BEA's figures are federal work).
    /// <see cref="Id"/> is the page's anchor for it: fixed, never made from the display name.
    /// </summary>
    public sealed record MarketsPublisher(string Id, string Publisher, string FullName, string What, string? TermsUrl);

    /// <summary>How often a source publishes, for how its newest date is written.</summary>
    public enum MacroPeriod
    {
        Day,
        Month,
        Quarter,
    }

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
        public const string BlsCredit = "Source: U.S. Bureau of Labor Statistics.";
        public const string BeaCredit = "Source: U.S. Bureau of Economic Analysis.";
        public const string EiaCredit = "Source: U.S. Energy Information Administration (EIA).";

        /// <summary>
        /// The EIA's spot prices need a free API key (<c>Markets:EiaKey</c> on the server). It goes in the
        /// request's address, so it is never logged or saved: <see cref="MarketsFetcher"/> blanks it out
        /// of any error text (<see cref="HideKeys"/>).
        /// </summary>
        public const string EiaKeyParameter = "api_key";

        /// <summary>Error text with any <c>api_key=</c> value replaced, so a key in an address never reaches a log or the saved file.</summary>
        public static string HideKeys(string text)
            => System.Text.RegularExpressions.Regex.Replace(text, EiaKeyParameter + "=[^&\\s\"']*", EiaKeyParameter + "=(hidden)");

        /// <summary>The Eurostat datasets read, named in its credit as its copyright notice asks.</summary>
        public const string EurostatDatasets = "prc_hicp_minr, une_rt_m, namq_10_gdp";

        /// <summary>Eurostat asks for the datasets and the day they were accessed.</summary>
        public static string EurostatCredit(DateOnly accessed) => $"Source: Eurostat ({EurostatDatasets}), accessed {MarketsWords.Date(accessed)}.";

        /// <summary>The euro area as Eurostat codes it since Bulgaria joined in 2026 (EA20 stopped growing then).</summary>
        public const string EuroArea = "EA21";

        /// <summary>
        /// The US growth figures come from the shipped US events seed, not a request, until a key for the
        /// Bureau of Economic Analysis exists: the credits page lists it only when such a figure is shown.
        /// </summary>
        public static readonly MarketsPublisher Bea = new("source-bureau-of-economic-analysis", "Bureau of Economic Analysis",
            "U.S. Bureau of Economic Analysis",
            "US growth (gross domestic product, at an annual rate), as published on each release day.",
            null);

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
                "The deposit facility rate, the euro short-term rate (€STR), and the 2-year and 10-year yields of the euro area's AAA-rated government bond curve, and the euro reference exchange rates for the US dollar, the pound, the yen and the Swiss franc.",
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
                "The 3-month, 2-year and 10-year Treasury par yields.",
                null),
            new("source-federal-reserve-board", "Federal Reserve Board", "Board of Governors of the Federal Reserve System",
                "The nominal broad dollar index (H.10).",
                "https://www.federalreserve.gov/disclaimer.htm"),
            new("source-eia", "EIA", "U.S. Energy Information Administration",
                "The daily spot prices of WTI crude oil (Cushing, Oklahoma) and Brent crude oil.",
                "https://www.eia.gov/about/copyrights_reuse.php"),
            new("source-bureau-of-labor-statistics", "Bureau of Labor Statistics", "U.S. Bureau of Labor Statistics",
                "Consumer prices (all items, and less food and energy), the unemployment rate and nonfarm payrolls.",
                "https://www.bls.gov/opub/copyright-information.htm"),
            new("source-eurostat", "Eurostat", "Eurostat",
                "The euro area's inflation (HICP annual rate), unemployment rate and growth (GDP on the previous quarter).",
                "https://ec.europa.eu/eurostat/web/main/help/copyright-notice"),
        };

        /// <summary>
        /// Whether a source's figures are daily, monthly or quarterly, so the credits page says "November
        /// 2026" for a monthly figure rather than the first of the month it is filed under.
        /// </summary>
        public static MacroPeriod PeriodOf(string sourceId)
            => sourceId == "eurostat-gdp" ? MacroPeriod.Quarter
             : sourceId.StartsWith("bls-", StringComparison.Ordinal) || sourceId.StartsWith("eurostat-", StringComparison.Ordinal) ? MacroPeriod.Month
             : MacroPeriod.Day;

        /// <summary>The day's requests. The EIA's oil prices are asked for only when <paramref name="eiaKey"/> is set.</summary>
        public static IReadOnlyList<MacroSource> For(DateOnly today, string? eiaKey = null)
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
                // One file for the four currencies the forex page names; the reader splits it by currency.
                new("ecb-exr", "ECB", EcbCredit, new Uri(ecb("EXR/D.USD+GBP+JPY+CHF+CNY+CAD+AUD+INR+BRL+MXN+ZAR.EUR.SP00.A")), s => MacroReaders.EcbExchangeRates(Text(s))),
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
            // BLS version 1 (no key): one series a request, 25 requests a day; each answer holds about three years.
            foreach (var (sourceId, series, id) in new[]
            {
                ("bls-cpi", "CUUR0000SA0", MacroIds.UsCpi),
                ("bls-cpi-core", "CUUR0000SA0L1E", MacroIds.UsCoreCpi),
                ("bls-unemployment", "LNS14000000", MacroIds.UsUnemployment),
                ("bls-payrolls", "CES0000000001", MacroIds.UsPayrolls),
            })
                list.Add(new MacroSource(sourceId, "Bureau of Labor Statistics", BlsCredit,
                    new Uri("https://api.bls.gov/publicAPI/v1/timeseries/data/" + series), s => MacroReaders.Bls(Text(s), series, id)));

            // Eurostat: 14 months, for a year-on-year figure and the month before; two years of quarters.
            // The HICP query fixes only the area: its unit and all-items category are picked from the answer,
            // since the dataset's classification is named coicop or coicop18 (unverified until the first fetch).
            string eurostat(string dataset, string filters, string since)
                => $"https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/{dataset}?format=JSON&lang=EN&geo={EuroArea}{filters}&sinceTimePeriod={since}";
            string sinceMonth = today.AddMonths(-14).ToString("yyyy-MM", CultureInfo.InvariantCulture);
            var quarterFrom = today.AddYears(-2);
            string sinceQuarter = $"{quarterFrom.Year}-Q{(quarterFrom.Month - 1) / 3 + 1}";
            string eurostatCredit = EurostatCredit(today);
            var area = EurostatPick.Of("geo", EuroArea);
            list.Add(new MacroSource("eurostat-hicp", "Eurostat", eurostatCredit,
                new Uri(eurostat("prc_hicp_minr", "", sinceMonth)),
                s => MacroReaders.Eurostat(Text(s), MacroIds.EaHicp, new[]
                {
                    area,
                    EurostatPick.Of("unit", "RCH_A"),
                    new EurostatPick(new[] { "coicop", "coicop18" }, new[] { "CP00", "TOTAL" }),
                })));
            list.Add(new MacroSource("eurostat-unemployment", "Eurostat", eurostatCredit,
                new Uri(eurostat("une_rt_m", "&s_adj=SA&age=TOTAL&unit=PC_ACT&sex=T", sinceMonth)),
                s => MacroReaders.Eurostat(Text(s), MacroIds.EaUnemployment, new[] { area })));
            list.Add(new MacroSource("eurostat-gdp", "Eurostat", eurostatCredit,
                new Uri(eurostat("namq_10_gdp", "&unit=CLV_PCH_PRE&s_adj=SCA&na_item=B1GQ", sinceQuarter)),
                s => MacroReaders.Eurostat(Text(s), MacroIds.EaGdp, new[] { area })));

            // The Treasury publishes a file per year: last year's too, early in January.
            foreach (int year in new[] { from.Year, today.Year }.Distinct())
                list.Add(new MacroSource($"treasury-{year}", "U.S. Treasury", TreasuryCredit,
                    new Uri($"https://home.treasury.gov/resource-center/data-chart-center/interest-rates/daily-treasury-rates.csv/{year}/all?type=daily_treasury_yield_curve&field_tdr_date_value={year}&page&_format=csv"),
                    s => MacroReaders.Treasury(Text(s))));

            // EIA (API version 2): WTI and Brent spot prices since the history start, newest first.
            if (!string.IsNullOrWhiteSpace(eiaKey))
                list.Add(new MacroSource("eia-oil", "EIA", EiaCredit,
                    new Uri("https://api.eia.gov/v2/petroleum/pri/spt/data/?" + EiaKeyParameter + "=" + Uri.EscapeDataString(eiaKey.Trim())
                        + "&frequency=daily&data%5B0%5D=value&facets%5Bseries%5D%5B%5D=RWTC&facets%5Bseries%5D%5B%5D=RBRTE"
                        + "&start=" + iso + "&sort%5B0%5D%5Bcolumn%5D=period&sort%5B0%5D%5Bdirection%5D=desc&offset=0&length=1000"),
                    s => MacroReaders.Eia(Text(s))));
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
            IReadOnlyList<MacroSource>? sources = null, string? eiaKey = null)
        {
            var fetched = new List<MacroSeries>();
            var statuses = new List<MarketsSourceStatus>();
            foreach (var source in sources ?? MarketsSources.For(today, eiaKey))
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
        {
            error = MarketsSources.HideKeys(error);
            return previous?.Sources.FirstOrDefault(s => s.Id == source.Id && s.Newest is not null) is { } before
                ? new(source.Id, source.Publisher, before.Credit, false, error, before.Newest)
                : new(source.Id, source.Publisher, source.Credit, false, error, null);
        }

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
