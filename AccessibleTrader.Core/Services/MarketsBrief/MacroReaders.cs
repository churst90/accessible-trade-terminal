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

        /// <summary>US Treasury daily par yield curve CSV ("Date" as 12/24/2026, "2 Yr", "10 Yr").</summary>
        public static IReadOnlyList<MacroSeries> Treasury(string csv)
            => DatedColumns(csv, "Date", "MM/dd/yyyy", new Dictionary<string, string>
            {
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
