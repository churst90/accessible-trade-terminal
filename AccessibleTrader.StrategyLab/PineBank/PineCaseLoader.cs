using System.Globalization;
using System.Text;
using System.Text.Json;
using AccessibleTrader.Core.PineScript.Runtime;

namespace AccessibleTrader.StrategyLab.PineBank;

public static class PineCaseLoader
{
    private static readonly string[] BaseColumns =
        ["time", "open", "high", "low", "close", "volume"];

    public static PineCase Load(string caseFolder)
    {
        string fullFolder = Path.GetFullPath(caseFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string folderName = Path.GetFileName(fullFolder);

        string caseJsonPath = Path.Combine(fullFolder, "case.json");
        if (!File.Exists(caseJsonPath))
            throw Error(folderName, fullFolder, "case.json", "file is missing");

        string jsonText;
        try { jsonText = File.ReadAllText(caseJsonPath, Encoding.UTF8); }
        catch (Exception ex) { throw Error(folderName, fullFolder, "case.json", "cannot be read: " + ex.Message, ex); }

        JsonDocument doc;
        try { doc = JsonDocument.Parse(jsonText); }
        catch (JsonException ex) { throw Error(folderName, fullFolder, "case.json", "is not valid JSON: " + ex.Message, ex); }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                throw Error(folderName, fullFolder, "case.json", "top-level value must be an object");

            var root = doc.RootElement;
            string id = RequireString(root, "id", folderName, fullFolder, "case.json");
            string title = RequireString(root, "title", folderName, fullFolder, "case.json");
            string scriptFile = RequireString(root, "script", folderName, fullFolder, "case.json");
            string captureFile = RequireString(root, "capture", folderName, fullFolder, "case.json");
            string symbol = RequireString(root, "symbol", folderName, fullFolder, "case.json");
            long intervalSeconds = RequireInterval(root, folderName, fullFolder);
            string captured = RequireString(root, "captured", folderName, fullFolder, "case.json");
            string source = RequireString(root, "source", folderName, fullFolder, "case.json");
            string licence = RequireString(root, "licence", folderName, fullFolder, "case.json");
            double tolerance = RequireTolerance(root, folderName, fullFolder);
            var plots = RequirePlots(root, folderName, fullFolder);
            string notes = OptionalString(root, "notes", folderName, fullFolder, "case.json");
            var symbolInfo = OptionalSymbolInfo(root, folderName, fullFolder);
            bool lastBarForming = OptionalBool(root, "last_bar_forming", folderName, fullFolder, "case.json");

            if (!string.Equals(id, folderName, StringComparison.Ordinal))
                throw Error(folderName, fullFolder, "case.json",
                    $"field 'id' is '{id}', which differs from the folder name '{folderName}'");

            string scriptPath = Path.Combine(fullFolder, scriptFile);
            if (!File.Exists(scriptPath))
                throw Error(folderName, fullFolder, scriptFile, "file is missing");
            string script;
            try { script = File.ReadAllText(scriptPath, Encoding.UTF8); }
            catch (Exception ex) { throw Error(folderName, fullFolder, scriptFile, "cannot be read: " + ex.Message, ex); }

            var libraries = OptionalLibraries(root, folderName, fullFolder);
            var lowerBars = OptionalOtherBars(root, "lower_bars", folderName, fullFolder);
            var higherBars = OptionalOtherBars(root, "higher_bars", folderName, fullFolder);

            string capturePath = Path.Combine(fullFolder, captureFile);
            if (!File.Exists(capturePath))
                throw Error(folderName, fullFolder, captureFile, "file is missing");
            string csvText;
            try { csvText = File.ReadAllText(capturePath, Encoding.UTF8); }
            catch (Exception ex) { throw Error(folderName, fullFolder, captureFile, "cannot be read: " + ex.Message, ex); }

            List<(int Row, string[] Cells)> records;
            try { records = ParseCsv(csvText); }
            catch (FormatException ex) { throw Error(folderName, fullFolder, captureFile, ex.Message, ex); }

            if (records.Count == 0)
                throw Error(folderName, fullFolder, captureFile, "header (row 1): file is empty");

            var expectedHeader = new List<string>(BaseColumns);
            expectedHeader.AddRange(plots);
            CheckHeader(records[0], expectedHeader, folderName, fullFolder, captureFile);

            int barCount = records.Count - 1;
            if (barCount == 0)
                throw Error(folderName, fullFolder, captureFile, "zero bars: the file has a header but no data rows");

            var bars = new List<PineBar>(barCount);
            var plotArrays = new double[plots.Count][];
            for (int p = 0; p < plots.Count; p++)
                plotArrays[p] = new double[barCount];

            long? previousTime = null;
            int expectedCells = expectedHeader.Count;
            for (int i = 0; i < barCount; i++)
            {
                var (row, cells) = records[i + 1];
                if (cells.Length != expectedCells)
                    throw Error(folderName, fullFolder, captureFile,
                        $"row {row}: expected {expectedCells} cells, found {cells.Length}");

                string timeCell = cells[0];
                if (!long.TryParse(timeCell, NumberStyles.Integer, CultureInfo.InvariantCulture, out long time))
                    throw Error(folderName, fullFolder, captureFile,
                        $"row {row}, field 'time': '{timeCell}' is not an integer");

                if (previousTime.HasValue && time <= previousTime.Value)
                    throw Error(folderName, fullFolder, captureFile,
                        $"row {row}, field 'time': {time} is not strictly greater than the previous time {previousTime.Value}");

                double open = ParseRequiredNumber(cells[1], "open", row, folderName, fullFolder, captureFile);
                double high = ParseRequiredNumber(cells[2], "high", row, folderName, fullFolder, captureFile);
                double low = ParseRequiredNumber(cells[3], "low", row, folderName, fullFolder, captureFile);
                double close = ParseRequiredNumber(cells[4], "close", row, folderName, fullFolder, captureFile);

                string volumeCell = cells[5];
                double volume;
                if (volumeCell.Length == 0)
                    volume = double.NaN;
                else if (!double.TryParse(volumeCell, NumberStyles.Float, CultureInfo.InvariantCulture, out volume))
                    throw Error(folderName, fullFolder, captureFile,
                        $"row {row}, field 'volume': '{volumeCell}' is not a number");

                bars.Add(new PineBar(time, open, high, low, close, volume));

                for (int p = 0; p < plots.Count; p++)
                {
                    string cell = cells[6 + p];
                    if (cell.Length == 0)
                        plotArrays[p][i] = double.NaN;
                    else if (!double.TryParse(cell, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                        throw Error(folderName, fullFolder, captureFile,
                            $"row {row}, field '{plots[p]}': '{cell}' is not a number");
                    else
                        plotArrays[p][i] = value;
                }

                previousTime = time;
            }

            var plotValues = new Dictionary<string, double[]>(StringComparer.Ordinal);
            for (int p = 0; p < plots.Count; p++)
                plotValues[plots[p]] = plotArrays[p];

            return new PineCase
            {
                Id = id,
                Title = title,
                ScriptFile = scriptFile,
                CaptureFile = captureFile,
                Symbol = symbol,
                IntervalSeconds = intervalSeconds,
                Captured = captured,
                Source = source,
                Licence = licence,
                Tolerance = tolerance,
                Plots = plots,
                Notes = notes,
                SymbolInfo = symbolInfo,
                LastBarForming = lastBarForming,
                Script = script,
                Libraries = libraries,
                LowerBars = lowerBars,
                HigherBars = higherBars,
                Bars = bars,
                PlotValues = plotValues,
            };
        }
    }

    public static IReadOnlyList<PineCase> Discover(IEnumerable<string> roots)
    {
        var cases = new List<PineCase>();
        var byId = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (string root in roots)
        {
            if (!Directory.Exists(root)) continue;
            foreach (string folder in Directory.EnumerateDirectories(root))
            {
                if (!File.Exists(Path.Combine(folder, "case.json"))) continue;
                PineCase loaded = Load(folder);
                if (byId.TryGetValue(loaded.Id, out string? previous))
                    throw new PineCaseException(
                        $"Duplicate case id '{loaded.Id}' in '{folder}' and '{previous}'.");
                byId[loaded.Id] = folder;
                cases.Add(loaded);
            }
        }

        cases.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        return cases;
    }

    private static string RequireString(JsonElement root, string name, string folderName, string fullFolder, string file)
    {
        if (!root.TryGetProperty(name, out JsonElement el) || el.ValueKind == JsonValueKind.Null)
            throw Error(folderName, fullFolder, file, $"field '{name}' is missing");
        if (el.ValueKind != JsonValueKind.String)
            throw Error(folderName, fullFolder, file, $"field '{name}' must be a string");
        string value = el.GetString() ?? "";
        if (value.Length == 0)
            throw Error(folderName, fullFolder, file, $"field '{name}' is empty");
        return value;
    }

    private static string OptionalString(JsonElement root, string name, string folderName, string fullFolder, string file)
    {
        if (!root.TryGetProperty(name, out JsonElement el) || el.ValueKind == JsonValueKind.Null)
            return "";
        if (el.ValueKind != JsonValueKind.String)
            throw Error(folderName, fullFolder, file, $"field '{name}' must be a string");
        return el.GetString() ?? "";
    }

    // "libraries": { "TradingView/ta/7": "lib-ta-7.pine" }: each file sits in the case folder.
    private static IReadOnlyDictionary<string, string> OptionalLibraries(JsonElement root, string folderName, string fullFolder)
    {
        var libraries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!root.TryGetProperty("libraries", out JsonElement el) || el.ValueKind == JsonValueKind.Null)
            return libraries;
        if (el.ValueKind != JsonValueKind.Object)
            throw Error(folderName, fullFolder, "case.json", "field 'libraries' must be an object of import path to file");
        foreach (var entry in el.EnumerateObject())
        {
            var parts = entry.Name.Split('/');
            if (parts.Length != 3 || parts[0].Length == 0 || parts[1].Length == 0 ||
                !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int version) || version < 1)
                throw Error(folderName, fullFolder, "case.json",
                    $"field 'libraries': '{entry.Name}' is not an import path such as TradingView/ta/7");
            if (entry.Value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(entry.Value.GetString()))
                throw Error(folderName, fullFolder, "case.json", $"field 'libraries': '{entry.Name}' must name a file");
            string file = entry.Value.GetString()!;
            string path = Path.Combine(fullFolder, file);
            if (!File.Exists(path))
                throw Error(folderName, fullFolder, file, "file is missing");
            try { libraries[entry.Name] = File.ReadAllText(path, Encoding.UTF8); }
            catch (Exception ex) { throw Error(folderName, fullFolder, file, "cannot be read: " + ex.Message, ex); }
        }
        return libraries;
    }

    // "lower_bars": {"60": "../requests-hourly-btcusd-1h"}, and "higher_bars" the same way: a Pine
    // timeframe and the case folder whose captured bars answer it.
    private static IReadOnlyDictionary<string, IReadOnlyList<PineBar>> OptionalOtherBars(JsonElement root,
        string field, string folderName, string fullFolder)
    {
        var lower = new Dictionary<string, IReadOnlyList<PineBar>>(StringComparer.Ordinal);
        if (!root.TryGetProperty(field, out JsonElement el) || el.ValueKind == JsonValueKind.Null)
            return lower;
        if (el.ValueKind != JsonValueKind.Object)
            throw Error(folderName, fullFolder, "case.json", $"field '{field}' must be an object of timeframe to case folder");
        foreach (var entry in el.EnumerateObject())
        {
            if (entry.Value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(entry.Value.GetString()))
                throw Error(folderName, fullFolder, "case.json", $"field '{field}': '{entry.Name}' must name a case folder");
            string other = Path.GetFullPath(Path.Combine(fullFolder, entry.Value.GetString()!));
            if (string.Equals(other.TrimEnd(Path.DirectorySeparatorChar), fullFolder, StringComparison.Ordinal))
                throw Error(folderName, fullFolder, "case.json", $"field '{field}': '{entry.Name}' names this case");
            try { lower[entry.Name] = Load(other).Bars; }
            catch (PineCaseException ex)
            {
                throw Error(folderName, fullFolder, "case.json", $"field '{field}': '{entry.Name}': {ex.Message}", ex);
            }
        }
        return lower;
    }

    private static bool OptionalBool(JsonElement root, string name, string folderName, string fullFolder, string file)
    {
        if (!root.TryGetProperty(name, out JsonElement el) || el.ValueKind == JsonValueKind.Null)
            return false;
        if (el.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw Error(folderName, fullFolder, file, $"field '{name}' must be true or false");
        return el.GetBoolean();
    }

    private static long RequireInterval(JsonElement root, string folderName, string fullFolder)
    {
        const string file = "case.json";
        if (!root.TryGetProperty("interval_seconds", out JsonElement el) || el.ValueKind == JsonValueKind.Null)
            throw Error(folderName, fullFolder, file, "field 'interval_seconds' is missing");
        if (el.ValueKind != JsonValueKind.Number || !el.TryGetInt64(out long value))
            throw Error(folderName, fullFolder, file, "field 'interval_seconds' must be an integer");
        if (value <= 0)
            throw Error(folderName, fullFolder, file, "field 'interval_seconds' must be greater than 0");
        return value;
    }

    private static double RequireTolerance(JsonElement root, string folderName, string fullFolder)
    {
        const string file = "case.json";
        if (!root.TryGetProperty("tolerance", out JsonElement el) || el.ValueKind == JsonValueKind.Null)
            return 1e-9;
        if (el.ValueKind != JsonValueKind.Number || !el.TryGetDouble(out double value))
            throw Error(folderName, fullFolder, file, "field 'tolerance' must be a number");
        if (double.IsNaN(value) || value < 0)
            throw Error(folderName, fullFolder, file, "field 'tolerance' must be >= 0");
        return value;
    }

    private static IReadOnlyList<string> RequirePlots(JsonElement root, string folderName, string fullFolder)
    {
        const string file = "case.json";
        if (!root.TryGetProperty("plots", out JsonElement el) || el.ValueKind == JsonValueKind.Null)
            throw Error(folderName, fullFolder, file, "field 'plots' is missing");
        if (el.ValueKind != JsonValueKind.Array)
            throw Error(folderName, fullFolder, file, "field 'plots' must be an array");
        var plots = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonElement item in el.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
                throw Error(folderName, fullFolder, file, "field 'plots' must contain only strings");
            string title = item.GetString() ?? "";
            if (title.Length == 0)
                throw Error(folderName, fullFolder, file, "field 'plots' contains an empty title");
            if (!seen.Add(title))
                throw Error(folderName, fullFolder, file, $"field 'plots' has a duplicate title '{title}'");
            plots.Add(title);
        }
        if (plots.Count == 0)
            throw Error(folderName, fullFolder, file, "field 'plots' must not be empty");
        return plots;
    }

    private static void CheckHeader((int Row, string[] Cells) header, List<string> expected,
        string folderName, string fullFolder, string file)
    {
        string[] cells = header.Cells;
        for (int i = 0; i < Math.Max(cells.Length, expected.Count); i++)
        {
            string? found = i < cells.Length ? cells[i] : null;
            string? want = i < expected.Count ? expected[i] : null;
            if (!string.Equals(found, want, StringComparison.Ordinal))
            {
                if (found == null)
                    throw Error(folderName, fullFolder, file,
                        $"header (row {header.Row}): missing column {i + 1}, expected '{want}'");
                if (want == null)
                    throw Error(folderName, fullFolder, file,
                        $"header (row {header.Row}): unexpected extra column {i + 1}, found '{found}'");
                throw Error(folderName, fullFolder, file,
                    $"header (row {header.Row}), column {i + 1} (field '{want}'): found '{found}'");
            }
        }
    }

    private static double ParseRequiredNumber(string cell, string field, int row,
        string folderName, string fullFolder, string file)
    {
        if (cell.Length == 0)
            throw Error(folderName, fullFolder, file, $"row {row}, field '{field}': OHLC cell is empty");
        if (!double.TryParse(cell, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
            throw Error(folderName, fullFolder, file, $"row {row}, field '{field}': '{cell}' is not a number");
        return value;
    }


    private static PineSymbolInfo? OptionalSymbolInfo(JsonElement root, string folderName, string fullFolder)
    {
        if (!root.TryGetProperty("syminfo", out JsonElement block) || block.ValueKind == JsonValueKind.Null)
            return null;
        if (block.ValueKind != JsonValueKind.Object)
            throw Error(folderName, fullFolder, "case.json", "field 'syminfo' must be an object");
        string? Str(string name)
        {
            if (!block.TryGetProperty(name, out JsonElement el) || el.ValueKind == JsonValueKind.Null) return null;
            if (el.ValueKind != JsonValueKind.String)
                throw Error(folderName, fullFolder, "case.json", $"field 'syminfo.{name}' must be a string");
            return el.GetString();
        }
        double? Num(string name)
        {
            if (!block.TryGetProperty(name, out JsonElement el) || el.ValueKind == JsonValueKind.Null) return null;
            if (el.ValueKind != JsonValueKind.Number || !el.TryGetDouble(out double value))
                throw Error(folderName, fullFolder, "case.json", $"field 'syminfo.{name}' must be a number");
            return value;
        }
        return new PineSymbolInfo
        {
            TickerId = Str("tickerid"),
            MainTickerId = Str("main_tickerid"),
            Prefix = Str("prefix"),
            Ticker = Str("ticker"),
            Description = Str("description"),
            Type = Str("type"),
            Currency = Str("currency"),
            BaseCurrency = Str("basecurrency"),
            Timezone = Str("timezone"),
            Session = Str("session"),
            Mintick = Num("mintick"),
            Mincontract = Num("mincontract"),
            Minmove = Num("minmove"),
            PointValue = Num("pointvalue"),
            Pricescale = Num("pricescale"),
            Country = Str("country"),
            CurrentContract = Str("current_contract"),
            Employees = Num("employees"),
            ExpirationDate = Num("expiration_date"),
            Industry = Str("industry"),
            Isin = Str("isin"),
            Root = Str("root"),
            Sector = Str("sector"),
            Shareholders = Num("shareholders"),
            SharesOutstandingFloat = Num("shares_outstanding_float"),
            SharesOutstandingTotal = Num("shares_outstanding_total"),
            RecommendationsBuy = Num("recommendations_buy"),
            RecommendationsBuyStrong = Num("recommendations_buy_strong"),
            RecommendationsDate = Num("recommendations_date"),
            RecommendationsHold = Num("recommendations_hold"),
            RecommendationsSell = Num("recommendations_sell"),
            RecommendationsSellStrong = Num("recommendations_sell_strong"),
            RecommendationsTotal = Num("recommendations_total"),
            TargetPriceAverage = Num("target_price_average"),
            TargetPriceDate = Num("target_price_date"),
            TargetPriceEstimates = Num("target_price_estimates"),
            TargetPriceHigh = Num("target_price_high"),
            TargetPriceLow = Num("target_price_low"),
            TargetPriceMedian = Num("target_price_median"),
            VolumeType = Str("volume_type"),
        };
    }

    private static PineCaseException Error(string folderName, string fullFolder, string file, string detail, Exception? inner = null)
    {
        string message = $"Case '{folderName}' ({fullFolder}), {file}: {detail}";
        return inner == null ? new PineCaseException(message) : new PineCaseException(message, inner);
    }

    private static List<(int Row, string[] Cells)> ParseCsv(string text)
    {
        var records = new List<(int Row, string[] Cells)>();
        int i = 0;
        int row = 1;
        while (i < text.Length)
        {
            var cells = new List<string>();
            while (true)
            {
                string field;
                if (i < text.Length && text[i] == '"')
                {
                    i++;
                    var sb = new StringBuilder();
                    bool closed = false;
                    while (i < text.Length)
                    {
                        if (text[i] == '"')
                        {
                            if (i + 1 < text.Length && text[i + 1] == '"')
                            {
                                sb.Append('"');
                                i += 2;
                            }
                            else
                            {
                                i++;
                                closed = true;
                                break;
                            }
                        }
                        else
                        {
                            sb.Append(text[i]);
                            i++;
                        }
                    }
                    if (!closed)
                        throw new FormatException($"row {row}: quoted field is not closed");
                    if (i < text.Length && text[i] != ',' && text[i] != '\r' && text[i] != '\n')
                        throw new FormatException($"row {row}: unexpected character after a closing quote");
                    field = sb.ToString();
                }
                else
                {
                    var sb = new StringBuilder();
                    while (i < text.Length && text[i] != ',' && text[i] != '\r' && text[i] != '\n')
                    {
                        sb.Append(text[i]);
                        i++;
                    }
                    field = sb.ToString();
                }

                cells.Add(field);
                if (i < text.Length && text[i] == ',')
                {
                    i++;
                    continue;
                }
                break;
            }

            if (i < text.Length && text[i] == '\r')
            {
                i++;
                if (i < text.Length && text[i] == '\n') i++;
            }
            else if (i < text.Length && text[i] == '\n')
            {
                i++;
            }

            records.Add((row, cells.ToArray()));
            row++;
        }
        return records;
    }
}
