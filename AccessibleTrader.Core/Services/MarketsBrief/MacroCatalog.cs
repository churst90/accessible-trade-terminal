namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>How a figure is written: a rate in percent, an index level, or a price in dollars.</summary>
    public enum MacroUnit
    {
        Percent,
        Index,
        UsDollars,
    }

    /// <summary>
    /// One figure the markets pages can show, and who publishes it. <see cref="ShortName"/> is the
    /// abbreviation ("SOFR"); <see cref="FirstMention"/> spells it out, as a page says it the first time.
    /// </summary>
    public sealed record MacroSeriesInfo(string Id, string ShortName, string FullName, string Economy, MacroUnit Unit, string SourceId)
    {
        /// <summary>"the Secured Overnight Financing Rate (SOFR)".</summary>
        public string FirstMention => $"the {FullName} ({ShortName})";
    }

    /// <summary>
    /// A central bank's policy rate. The Fed sets a range: <see cref="LowerSeriesId"/> holds its lower
    /// end and <see cref="SeriesId"/> the upper; every other bank sets one rate.
    /// </summary>
    public sealed record CentralBankInfo(
        string Id,
        string Name,
        string ShortName,
        string Economy,
        string RateName,
        string SeriesId,
        string? LowerSeriesId = null);

    /// <summary>The fixed ids of every figure, so the readers, the wording and the pages agree on spelling.</summary>
    public static class MacroIds
    {
        public const string FedUpper = "cb.fed";
        public const string FedLower = "cb.fed.lower";
        public const string Ecb = "cb.ecb";
        public const string Boe = "cb.boe";
        public const string Boj = "cb.boj";
        public const string Boc = "cb.boc";
        public const string Rba = "cb.rba";
        public const string Snb = "cb.snb";
        public const string Pboc = "cb.pboc";

        public const string Sofr = "on.sofr";
        public const string Effr = "on.effr";
        public const string Estr = "on.estr";
        public const string Sonia = "on.sonia";
        public const string Tona = "on.tona";
        public const string Corra = "on.corra";
        public const string Saron = "on.saron";

        public const string Us3M = "yc.us.3m";
        public const string Us2Y = "yc.us.2y";
        public const string Us10Y = "yc.us.10y";
        public const string Ea2Y = "yc.ea.2y";
        public const string Ea10Y = "yc.ea.10y";

        public const string Nfci = "li.nfci";

        // Monthly and quarterly figures are dated the first day of their month or quarter.
        /// <summary>US consumer price index, all items, not seasonally adjusted (the index, not a rate).</summary>
        public const string UsCpi = "us.cpi";
        /// <summary>US consumer price index less food and energy, not seasonally adjusted (the index).</summary>
        public const string UsCoreCpi = "us.cpi.core";
        public const string UsUnemployment = "us.unemployment";
        /// <summary>US nonfarm payrolls, seasonally adjusted, in thousands of jobs (the level, not the change).</summary>
        public const string UsPayrolls = "us.payrolls";
        /// <summary>Euro area inflation, the HICP's annual rate of change in percent.</summary>
        public const string EaHicp = "ea.hicp";
        public const string EaUnemployment = "ea.unemployment";
        /// <summary>Euro area GDP, percent change on the previous quarter (not annualised).</summary>
        public const string EaGdp = "ea.gdp";

        public const string DollarBroad = "fx.dollar.broad";
        /// <summary>The ECB's euro reference rates: how many of each currency one euro buys.</summary>
        public const string EurUsd = "fx.eur.usd";
        public const string EurGbp = "fx.eur.gbp";
        public const string EurJpy = "fx.eur.jpy";
        public const string EurChf = "fx.eur.chf";
        public const string EurCny = "fx.eur.cny";
        public const string EurCad = "fx.eur.cad";
        public const string EurAud = "fx.eur.aud";
        public const string EurInr = "fx.eur.inr";
        public const string EurBrl = "fx.eur.brl";
        public const string EurMxn = "fx.eur.mxn";
        public const string EurZar = "fx.eur.zar";
        public const string Wti = "oil.wti";
        public const string Brent = "oil.brent";
    }

    /// <summary>The eight central banks and the overnight rates the big picture page lists, in page order.</summary>
    public static class MacroCatalog
    {
        public static readonly IReadOnlyList<CentralBankInfo> CentralBanks = new[]
        {
            new CentralBankInfo("fed", "the Federal Reserve", "the Fed", "United States",
                "federal funds target range", MacroIds.FedUpper, MacroIds.FedLower),
            new CentralBankInfo("ecb", "the European Central Bank", "the ECB", "Euro area",
                "deposit facility rate", MacroIds.Ecb),
            new CentralBankInfo("boe", "the Bank of England", "the Bank of England", "United Kingdom",
                "Bank Rate", MacroIds.Boe),
            new CentralBankInfo("boj", "the Bank of Japan", "the Bank of Japan", "Japan",
                "short-term policy rate", MacroIds.Boj),
            new CentralBankInfo("boc", "the Bank of Canada", "the Bank of Canada", "Canada",
                "overnight rate target", MacroIds.Boc),
            new CentralBankInfo("rba", "the Reserve Bank of Australia", "the Reserve Bank of Australia", "Australia",
                "cash rate target", MacroIds.Rba),
            new CentralBankInfo("snb", "the Swiss National Bank", "the Swiss National Bank", "Switzerland",
                "SNB policy rate", MacroIds.Snb),
            new CentralBankInfo("pboc", "the People's Bank of China", "the People's Bank of China", "China",
                "one-year loan prime rate", MacroIds.Pboc),
        };

        public static readonly IReadOnlyList<MacroSeriesInfo> OvernightRates = new[]
        {
            new MacroSeriesInfo(MacroIds.Sofr, "SOFR", "Secured Overnight Financing Rate", "United States", MacroUnit.Percent, "nyfed"),
            new MacroSeriesInfo(MacroIds.Effr, "EFFR", "effective federal funds rate", "United States", MacroUnit.Percent, "nyfed"),
            new MacroSeriesInfo(MacroIds.Estr, "€STR", "euro short-term rate", "Euro area", MacroUnit.Percent, "ecb"),
            new MacroSeriesInfo(MacroIds.Sonia, "SONIA", "Sterling Overnight Index Average", "United Kingdom", MacroUnit.Percent, "boe"),
            new MacroSeriesInfo(MacroIds.Tona, "TONA", "Tokyo Overnight Average Rate", "Japan", MacroUnit.Percent, "boj"),
            new MacroSeriesInfo(MacroIds.Corra, "CORRA", "Canadian Overnight Repo Rate Average", "Canada", MacroUnit.Percent, "boc"),
            new MacroSeriesInfo(MacroIds.Saron, "SARON", "Swiss Average Rate Overnight", "Switzerland", MacroUnit.Percent, "snb"),
        };

        /// <summary>The bank whose rate is the given series (either end of the Fed's range), or null.</summary>
        public static CentralBankInfo? BankFor(string seriesId)
            => CentralBanks.FirstOrDefault(b => b.SeriesId == seriesId || b.LowerSeriesId == seriesId);
    }
}
