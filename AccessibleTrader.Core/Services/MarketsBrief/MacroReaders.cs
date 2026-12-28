using System.Globalization;
using System.IO.Compression;
using Newtonsoft.Json.Linq;

namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>
    /// Turns each source's own published format into <see cref="MacroSeries"/>: pure parsing, no
    /// network, so every reader is tested on a recorded copy of the real file. Which source supplies
    /// which figure, and why, is in docs/MARKETS_SITE_DESIGN.md ("Sources"). A blank, "ND" or "NaN"
    /// value is a day with no figure, never zero.
    /// </summary>
    public static class MacroReaders
    {
        /// <summary>
        /// New York Fed reference rates (JSON). SOFR, and the effective federal funds rate with the
        /// Fed's target range carried on each EFFR row (the range's two ends become the Fed's series).
        /// </summary>
        public static IReadOnlyList<MacroSeries> NewYorkFed(string json)
        {
            var points = new Dictionary<string, List<MacroPoint>>();
            foreach (var row in JObject.Parse(json)["refRates"] as JArray ?? new JArray())
            {
                if (!DateOnly.TryParseExact((string?)row["effectiveDate"], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) continue;
                string? id = (string?)row["type"] switch
                {
                    "SOFR" => MacroIds.Sofr,
                    "EFFR" => MacroIds.Effr,
                    _ => null,
                };
                if (id is null) continue;
                Add(points, id, day, (double?)row["percentRate"]);
                if (id == MacroIds.Effr)
                {
                    Add(points, MacroIds.FedLower, day, (double?)row["targetRateFrom"]);
                    Add(points, MacroIds.FedUpper, day, (double?)row["targetRateTo"]);
                }
            }
            return Build(points);
        }

        /// <summary>One ECB data portal series (format=csvdata): TIME_PERIOD and OBS_VALUE columns.</summary>
        public static IReadOnlyList<MacroSeries> Ecb(string csv, string id)
        {
            var points = new Dictionary<string, List<MacroPoint>>();
            using var records = MacroCsv.Records(new StringReader(csv)).GetEnumerator();
            if (!records.MoveNext()) return Array.Empty<MacroSeries>();
            var header = records.Current;
            int dateCol = IndexOf(header, "TIME_PERIOD"), valueCol = IndexOf(header, "OBS_VALUE");
            if (dateCol < 0 || valueCol < 0) return Array.Empty<MacroSeries>();
            while (records.MoveNext())
            {
                var r = records.Current;
                if (r.Count > Math.Max(dateCol, valueCol) && TryDay(r[dateCol], "yyyy-MM-dd", out var day))
                    Add(points, id, day, Number(r[valueCol]));
            }
            return Build(points);
        }

        /// <summary>
        /// The ECB's euro reference rates (the EXR flow, one file for several currencies): each row's
        /// CURRENCY column says which series it is. Currencies not asked for are left out.
        /// </summary>
        public static IReadOnlyList<MacroSeries> EcbExchangeRates(string csv)
        {
            var ids = new Dictionary<string, string>
            {
                ["USD"] = MacroIds.EurUsd,
                ["GBP"] = MacroIds.EurGbp,
                ["JPY"] = MacroIds.EurJpy,
                ["CHF"] = MacroIds.EurChf,
                ["CNY"] = MacroIds.EurCny,
                ["CAD"] = MacroIds.EurCad,
                ["AUD"] = MacroIds.EurAud,
                ["INR"] = MacroIds.EurInr,
                ["BRL"] = MacroIds.EurBrl,
                ["MXN"] = MacroIds.EurMxn,
                ["ZAR"] = MacroIds.EurZar,
            };
            var points = new Dictionary<string, List<MacroPoint>>();
            using var records = MacroCsv.Records(new StringReader(csv)).GetEnumerator();
            if (!records.MoveNext()) return Array.Empty<MacroSeries>();
            var header = records.Current;
            int currencyCol = IndexOf(header, "CURRENCY"), dateCol = IndexOf(header, "TIME_PERIOD"), valueCol = IndexOf(header, "OBS_VALUE");
            if (currencyCol < 0 || dateCol < 0 || valueCol < 0) return Array.Empty<MacroSeries>();
            while (records.MoveNext())
            {
                var r = records.Current;
                if (r.Count > Math.Max(currencyCol, Math.Max(dateCol, valueCol))
                    && ids.TryGetValue(r[currencyCol], out var id)
                    && TryDay(r[dateCol], "yyyy-MM-dd", out var day))
                    Add(points, id, day, Number(r[valueCol]));
            }
            return Build(points);
        }

        /// <summary>
        /// Bank of England database CSV ("DATE,IUDSOIA,IUDBEDR", dates like "01 Dec 2026"). SONIA and
        /// Bank Rate. SONIA is published the next working day, so its newest row is often blank.
        /// </summary>
        public static IReadOnlyList<MacroSeries> BankOfEngland(string csv)
            => DatedColumns(csv, "DATE", "dd MMM yyyy", new Dictionary<string, string>
            {
                ["IUDSOIA"] = MacroIds.Sonia,
                ["IUDBEDR"] = MacroIds.Boe,
            });

        /// <summary>Bank of Canada Valet JSON: the policy rate (V39079) and CORRA (AVG.INTWO).</summary>
        public static IReadOnlyList<MacroSeries> BankOfCanada(string json)
        {
            var codes = new Dictionary<string, string> { ["V39079"] = MacroIds.Boc, ["AVG.INTWO"] = MacroIds.Corra };
            var points = new Dictionary<string, List<MacroPoint>>();
            foreach (var row in JObject.Parse(json)["observations"] as JArray ?? new JArray())
            {
                if (!TryDay((string?)row["d"], "yyyy-MM-dd", out var day)) continue;
                foreach (var (code, id) in codes)
                    Add(points, id, day, Number((string?)row[code]?["v"]));
            }
            return Build(points);
        }

        /// <summary>
        /// Reserve Bank of Australia table F1 (CSV): the cash rate target, the column whose "Series ID"
        /// row says FIRMMCRTD. Dates like "23-Dec-2026" follow that row.
        /// </summary>
        public static IReadOnlyList<MacroSeries> ReserveBankOfAustralia(string csv)
        {
            var points = new Dictionary<string, List<MacroPoint>>();
            int col = -1;
            foreach (var r in MacroCsv.Records(new StringReader(csv)))
            {
                if (col < 0)
                {
                    if (r.Count > 0 && r[0].Trim() == "Series ID") col = IndexOf(r, "FIRMMCRTD");
                    continue;
                }
                if (r.Count > col && TryDay(r[0], "dd-MMM-yyyy", out var day))
                    Add(points, MacroIds.Rba, day, Number(r[col]));
            }
            return Build(points);
        }

        /// <summary>US Treasury daily par yield curve CSV ("Date" as 12/24/2026, "3 Mo", "2 Yr", "10 Yr").</summary>
        public static IReadOnlyList<MacroSeries> Treasury(string csv)
            => DatedColumns(csv, "Date", "MM/dd/yyyy", new Dictionary<string, string>
            {
                ["3 Mo"] = MacroIds.Us3M,
                ["2 Yr"] = MacroIds.Us2Y,
                ["10 Yr"] = MacroIds.Us10Y,
            });

        /// <summary>
        /// Federal Reserve Board data download CSV (H.10): a block of description rows, then "Time
        /// Period" and the series codes. The nominal broad dollar index is JRXWTFB_N.B.
        /// </summary>
        public static IReadOnlyList<MacroSeries> FederalReserveBoard(string csv)
            => DatedColumns(csv, "Time Period", "yyyy-MM-dd", new Dictionary<string, string>
            {
                ["JRXWTFB_N.B"] = MacroIds.DollarBroad,
            });

        /// <summary>
        /// BIS central bank policy rates (the WS_CBPOL bulk zip, one flat CSV of every country since the
        /// 1940s): the daily rows for Japan, Switzerland and China from <paramref name="from"/> on, read as
        /// a stream (the CSV is about 480 MB unzipped). Columns are named "FREQ:Frequency" and values
        /// "JP: Japan", so both are matched on the code before the colon.
        /// </summary>
        public static IReadOnlyList<MacroSeries> BisPolicyRates(Stream zip, DateOnly from)
        {
            var areas = new Dictionary<string, string> { ["JP"] = MacroIds.Boj, ["CH"] = MacroIds.Snb, ["CN"] = MacroIds.Pboc };
            var points = new Dictionary<string, List<MacroPoint>>();
            using var archive = new ZipArchive(zip, ZipArchiveMode.Read, leaveOpen: true);
            var entry = archive.Entries.FirstOrDefault(e => e.Name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase));
            if (entry is null) return Array.Empty<MacroSeries>();
            using var reader = new StreamReader(entry.Open());
            using var records = MacroCsv.Records(reader).GetEnumerator();
            if (!records.MoveNext()) return Array.Empty<MacroSeries>();
            var header = records.Current.Select(Code).ToList();
            int freq = header.IndexOf("FREQ"), area = header.IndexOf("REF_AREA"),
                time = header.IndexOf("TIME_PERIOD"), value = header.IndexOf("OBS_VALUE");
            if (new[] { freq, area, time, value }.Any(i => i < 0)) return Array.Empty<MacroSeries>();
            int need = new[] { freq, area, time, value }.Max();
            while (records.MoveNext())
            {
                var r = records.Current;
                if (r.Count <= need || Code(r[freq]) != "D" || !areas.TryGetValue(Code(r[area]), out var id)) continue;
                if (TryDay(r[time], "yyyy-MM-dd", out var day) && day >= from)
                    Add(points, id, day, Number(r[value]));
            }
            return Build(points);
        }

        /// <summary>
        /// One series from the Bureau of Labor Statistics' public API, version 1 (JSON, newest first, about
        /// three calendar years): monthly rows "M01" to "M12" become the first day of their month; the
        /// annual average ("M13") is skipped. A month BLS did not publish has the value "-" ("Data
        /// unavailable due to the 2025 lapse in appropriations"), which is no figure, never zero. A
        /// response whose status is not REQUEST_SUCCEEDED has no figures.
        /// </summary>
        public static IReadOnlyList<MacroSeries> Bls(string json, string seriesId, string id)
        {
            var points = new Dictionary<string, List<MacroPoint>>();
            var root = JObject.Parse(json);
            if ((string?)root["status"] != "REQUEST_SUCCEEDED") return Array.Empty<MacroSeries>();
            foreach (var series in root["Results"]?["series"] as JArray ?? new JArray())
            {
                if ((string?)series["seriesID"] != seriesId) continue;
                foreach (var row in series["data"] as JArray ?? new JArray())
                {
                    string period = (string?)row["period"] ?? "";
                    if (period.Length != 3 || period[0] != 'M'
                        || !int.TryParse(period[1..], NumberStyles.None, CultureInfo.InvariantCulture, out int month) || month is < 1 or > 12
                        || !int.TryParse((string?)row["year"], NumberStyles.None, CultureInfo.InvariantCulture, out int year) || year is < 1900 or > 9999)
                        continue;
                    Add(points, id, new DateOnly(year, month, 1), Number((string?)row["value"]));
                }
            }
            return Build(points);
        }

        /// <summary>
        /// The US Energy Information Administration's daily crude oil spot prices (API version 2,
        /// petroleum/pri/spt): rows of <c>period</c>, <c>series</c> and <c>value</c> in dollars a barrel.
        /// RWTC is WTI at Cushing, Oklahoma; RBRTE is Brent (Europe). The value comes as text or as a
        /// number; an empty or missing one is no figure. Any other series is ignored.
        /// </summary>
        public static IReadOnlyList<MacroSeries> Eia(string json)
        {
            var points = new Dictionary<string, List<MacroPoint>>();
            foreach (var row in JObject.Parse(json)["response"]?["data"] as JArray ?? new JArray())
            {
                if (!DateOnly.TryParseExact((string?)row["period"], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) continue;
                string? id = (string?)row["series"] switch
                {
                    "RWTC" => MacroIds.Wti,
                    "RBRTE" => MacroIds.Brent,
                    _ => null,
                };
                if (id is null) continue;
                double? value = row["value"] is JValue { Value: { } raw }
                    ? Number(Convert.ToString(raw, CultureInfo.InvariantCulture))
                    : null;
                Add(points, id, day, value);
            }
            return Build(points);
        }

        /// <summary>
        /// One series from Eurostat's dissemination API (JSON-stat 2.0). The response must hold exactly one
        /// series: every dimension but time either has one category or is fixed by <paramref name="pick"/>.
        /// Anything else (a dimension with several categories and no pick, a picked dimension or code that
        /// is not there, an empty dimension) reads as no figures, so a query that turns out wrong shows
        /// "Not available", never a figure for something else. Times "2026-11" and "2026-Q3" become the
        /// first day of their month or quarter.
        /// </summary>
        public static IReadOnlyList<MacroSeries> Eurostat(string json, string id, IReadOnlyList<EurostatPick> pick)
        {
            var none = Array.Empty<MacroSeries>();
            var root = JObject.Parse(json);
            if (root["id"] is not JArray idArray || root["size"] is not JArray sizeArray || idArray.Count != sizeArray.Count) return none;
            var names = idArray.Select(t => (string?)t ?? "").ToList();
            var sizes = sizeArray.Select(t => (int?)t ?? 0).ToList();
            int timeAt = names.IndexOf("time");
            if (timeAt < 0) return none;

            var chosen = new int[names.Count];
            foreach (var p in pick)
            {
                var present = p.Dimensions.Where(names.Contains).ToList();
                if (present.Count != 1) return none;
                var codes = Categories(root, present[0]);
                var code = p.Codes.FirstOrDefault(c => codes.ContainsKey(c));
                if (code is null) return none;
                chosen[names.IndexOf(present[0])] = codes[code];
            }
            var picked = pick.SelectMany(p => p.Dimensions).ToHashSet();
            for (int i = 0; i < names.Count; i++)
            {
                if (i == timeAt || picked.Contains(names[i])) continue;
                if (sizes[i] != 1) return none;
                chosen[i] = 0;
            }

            // Row-major: the last dimension changes fastest.
            var stride = new long[names.Count];
            long step = 1;
            for (int i = names.Count - 1; i >= 0; i--)
            {
                stride[i] = step;
                step *= Math.Max(sizes[i], 1);
            }
            long fixedPart = 0;
            for (int i = 0; i < names.Count; i++)
                if (i != timeAt) fixedPart += chosen[i] * stride[i];

            var points = new Dictionary<string, List<MacroPoint>>();
            var values = root["value"];
            foreach (var (time, index) in Categories(root, "time"))
            {
                if (!TryPeriod(time, out var day)) continue;
                long flat = fixedPart + index * stride[timeAt];
                JToken? v = values switch
                {
                    JObject o => o[flat.ToString(CultureInfo.InvariantCulture)],
                    JArray a when flat < a.Count => a[(int)flat],
                    _ => null,
                };
                if (v is { Type: JTokenType.Float or JTokenType.Integer })
                    Add(points, id, day, (double)v);
            }
            return Build(points);
        }

        /// <summary>A dimension's category codes and their positions (JSON-stat allows an object or an array).</summary>
        private static Dictionary<string, int> Categories(JObject root, string dimension)
        {
            var result = new Dictionary<string, int>(StringComparer.Ordinal);
            switch (root["dimension"]?[dimension]?["category"]?["index"])
            {
                case JObject o:
                    foreach (var prop in o.Properties())
                        if (prop.Value.Type == JTokenType.Integer) result[prop.Name] = (int)prop.Value;
                    break;
                case JArray a:
                    for (int i = 0; i < a.Count; i++)
                        if ((string?)a[i] is { } code) result[code] = i;
                    break;
            }
            return result;
        }

        /// <summary>"2026-11" as 1 November 2026, "2026-Q3" as 1 July 2026.</summary>
        private static bool TryPeriod(string s, out DateOnly day)
        {
            day = default;
            if (s.Length == 7 && s[4] == '-' && s[5] == 'Q'
                && int.TryParse(s[..4], NumberStyles.None, CultureInfo.InvariantCulture, out int qy) && s[6] is >= '1' and <= '4')
            {
                day = new DateOnly(qy, (s[6] - '1') * 3 + 1, 1);
                return true;
            }
            return DateOnly.TryParseExact(s, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out day);
        }

        /// <summary>A CSV whose header row starts with <paramref name="dateHeader"/> and has one column per series.</summary>
        private static IReadOnlyList<MacroSeries> DatedColumns(string csv, string dateHeader, string dateFormat, IReadOnlyDictionary<string, string> columns)
        {
            var points = new Dictionary<string, List<MacroPoint>>();
            List<(int Col, string Id)>? map = null;
            foreach (var r in MacroCsv.Records(new StringReader(csv)))
            {
                if (map is null)
                {
                    if (r.Count > 0 && r[0].Trim() == dateHeader)
                        map = columns.Select(c => (IndexOf(r, c.Key), c.Value)).Where(c => c.Item1 > 0).ToList();
                    continue;
                }
                if (r.Count == 0 || !TryDay(r[0], dateFormat, out var day)) continue;
                foreach (var (col, id) in map)
                    if (r.Count > col) Add(points, id, day, Number(r[col]));
            }
            return Build(points);
        }

        private static string Code(string labelled)
        {
            int colon = labelled.IndexOf(':');
            return (colon < 0 ? labelled : labelled[..colon]).Trim();
        }

        private static int IndexOf(IReadOnlyList<string> header, string name)
        {
            for (int i = 0; i < header.Count; i++)
                if (header[i].Trim() == name) return i;
            return -1;
        }

        private static bool TryDay(string? s, string format, out DateOnly day)
            => DateOnly.TryParseExact(s?.Trim(), format, CultureInfo.InvariantCulture, DateTimeStyles.None, out day);

        private static double? Number(string? s)
        {
            s = s?.Trim();
            if (string.IsNullOrEmpty(s) || s == "ND" || s == "NaN") return null;
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;
        }

        private static void Add(Dictionary<string, List<MacroPoint>> points, string id, DateOnly day, double? value)
        {
            if (value is not { } v || !double.IsFinite(v)) return;
            if (!points.TryGetValue(id, out var list)) points[id] = list = new List<MacroPoint>();
            list.Add(new MacroPoint(day, v));
        }

        private static IReadOnlyList<MacroSeries> Build(Dictionary<string, List<MacroPoint>> points)
            => points.Select(p => new MacroSeries(p.Key, p.Value)).ToList();
    }

    /// <summary>
    /// One dimension an Eurostat response must be narrowed on: the first of <see cref="Dimensions"/> the
    /// response has (exactly one must be there; a dataset's classification can be named either way) and
    /// the first of <see cref="Codes"/> it lists.
    /// </summary>
    public sealed record EurostatPick(IReadOnlyList<string> Dimensions, IReadOnlyList<string> Codes)
    {
        public static EurostatPick Of(string dimension, string code) => new(new[] { dimension }, new[] { code });
    }

    /// <summary>
    /// CSV records as RFC 4180 has them: commas inside quotes, doubled quotes, and line breaks inside
    /// quotes (the BIS file's notes have them). Read one record at a time, so a large file is never
    /// held whole. A byte order mark at the start is dropped.
    /// </summary>
    public static class MacroCsv
    {
        public static IEnumerable<IReadOnlyList<string>> Records(TextReader reader)
        {
            var fields = new List<string>();
            var field = new System.Text.StringBuilder();
            bool quoted = false, any = false, first = true;
            int c;
            while ((c = reader.Read()) >= 0)
            {
                if (first) { first = false; if (c == '﻿') continue; }
                if (quoted)
                {
                    if (c == '"')
                    {
                        if (reader.Peek() == '"') { reader.Read(); field.Append('"'); }
                        else quoted = false;
                    }
                    else field.Append((char)c);
                    continue;
                }
                switch (c)
                {
                    case '"':
                        quoted = true; any = true;
                        break;
                    case ',':
                        fields.Add(field.ToString()); field.Clear(); any = true;
                        break;
                    case '\r':
                        break;
                    case '\n':
                        if (any || field.Length > 0) { fields.Add(field.ToString()); yield return fields; }
                        fields = new List<string>(); field.Clear(); any = false;
                        break;
                    default:
                        field.Append((char)c); any = true;
                        break;
                }
            }
            if (any || field.Length > 0) { fields.Add(field.ToString()); yield return fields; }
        }
    }
}
