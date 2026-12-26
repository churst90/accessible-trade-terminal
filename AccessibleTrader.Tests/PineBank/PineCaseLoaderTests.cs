using AccessibleTrader.StrategyLab.PineBank;

namespace AccessibleTrader.Tests;

public class PineCaseLoaderTests
{
    private const string DefaultScript = "//@version=6\nindicator(\"test\")\nplot(close, \"p\")\n";
    private const string DefaultCsv =
        "time,open,high,low,close,volume,p\n" +
        "1704067200,10,11,9,10.5,100,1\n" +
        "1704153600,10.5,11.5,10,11,200,2\n";

    private sealed class TempTree : IDisposable
    {
        public string Root { get; } = TestTemp.NewDir("pine-loader-");
        public void Dispose()
        {
            try { Directory.Delete(Root, recursive: true); } catch { }
        }
    }

    private static string FixtureDir()
    {
        string inOutput = Path.Combine(AppContext.BaseDirectory, "Fixtures", "PineBank", "harness-selftest");
        if (Directory.Exists(inOutput)) return inOutput;
        return Path.Combine(RepoPaths.RepoRoot(), "AccessibleTrader.Tests", "Fixtures", "PineBank", "harness-selftest");
    }

    private static string DefaultJson(string id, string? plots = null, string? tolerance = null) =>
        "{\n" +
        $"  \"id\": \"{id}\",\n" +
        "  \"title\": \"Test title\",\n" +
        "  \"script\": \"script.pine\",\n" +
        "  \"capture\": \"capture.csv\",\n" +
        "  \"symbol\": \"SYNTH\",\n" +
        "  \"interval_seconds\": 60,\n" +
        "  \"captured\": \"2026-12-21\",\n" +
        "  \"source\": \"Test source\",\n" +
        "  \"licence\": \"GPL-3.0-or-later\",\n" +
        (tolerance == null ? "" : $"  \"tolerance\": {tolerance},\n") +
        $"  \"plots\": {plots ?? "[\"p\"]"}\n" +
        "}";

    private static string WriteCase(
        string parent,
        string folderName,
        string? json = null,
        string? capture = null,
        string? script = null,
        bool writeCaseJson = true,
        bool writeScript = true,
        bool writeCapture = true)
    {
        string dir = Path.Combine(parent, folderName);
        Directory.CreateDirectory(dir);
        if (writeCaseJson)
            File.WriteAllText(Path.Combine(dir, "case.json"), json ?? DefaultJson(folderName));
        if (writeScript)
            File.WriteAllText(Path.Combine(dir, "script.pine"), script ?? DefaultScript);
        if (writeCapture)
            File.WriteAllText(Path.Combine(dir, "capture.csv"), capture ?? DefaultCsv);
        return dir;
    }

    private static PineCaseException AssertRefused(string caseDir, params string[] expected)
    {
        PineCaseException ex = Assert.Throws<PineCaseException>(() => PineCaseLoader.Load(caseDir));
        foreach (string part in expected)
            Assert.Contains(part, ex.Message);
        return ex;
    }

    [Fact]
    public void Self_test_case_loads_with_all_fields_and_values()
    {
        PineCase c = PineCaseLoader.Load(FixtureDir());

        Assert.Equal("harness-selftest", c.Id);
        Assert.Equal("Harness selftest", c.Title);
        Assert.Equal("script.pine", c.ScriptFile);
        Assert.Equal("capture.csv", c.CaptureFile);
        Assert.Equal("SYNTHETIC", c.Symbol);
        Assert.Equal(86400, c.IntervalSeconds);
        Assert.Equal("2026-12-21", c.Captured);
        Assert.Equal("Synthetic, written for the harness tests", c.Source);
        Assert.Equal("GPL-3.0-or-later", c.Licence);
        Assert.Equal(1e-9, c.Tolerance);
        Assert.Equal(new[] { "close", "sma 3", "up, as 1" }, c.Plots);
        Assert.Equal(new[] { "close", "sma 3", "up, as 1" }, c.PlotValues.Keys.ToArray());
        Assert.Contains("indicator(\"harness selftest\")", c.Script);

        Assert.Equal(60, c.Bars.Count);
        Assert.Equal(1704067200L, c.Bars[0].Time);
        Assert.Equal(1000.0, c.Bars[0].Volume);
        Assert.Equal(1029.0, c.Bars[29].Volume);
        Assert.True(double.IsNaN(c.Bars[30].Volume));
        Assert.Equal(1031.0, c.Bars[31].Volume);

        double[] sma = c.PlotValues["sma 3"];
        Assert.True(double.IsNaN(sma[0]));
        Assert.True(double.IsNaN(sma[1]));
        Assert.False(double.IsNaN(sma[2]));

        double[] up = c.PlotValues["up, as 1"];
        Assert.True(double.IsNaN(up[0]));
        Assert.Equal(1.0, up[1]);
        for (int i = 0; i < c.Bars.Count; i++)
        {
            bool expected = c.Bars[i].Close > c.Bars[i].Open;
            if (expected) Assert.Equal(1.0, up[i]);
            else Assert.True(double.IsNaN(up[i]));
        }
    }

    [Fact]
    public void Self_test_capture_columns_match_the_bars_recomputed_in_csharp()
    {
        PineCase c = PineCaseLoader.Load(FixtureDir());
        double[] csvClose = c.PlotValues["close"];
        double[] csvSma = c.PlotValues["sma 3"];
        double[] csvUp = c.PlotValues["up, as 1"];

        for (int i = 0; i < c.Bars.Count; i++)
        {
            PineBar bar = c.Bars[i];
            Assert.Equal(bar.Close, csvClose[i]);

            if (i < 2)
            {
                Assert.True(double.IsNaN(csvSma[i]));
            }
            else
            {
                double expectedSma =
                    (c.Bars[i].Close + c.Bars[i - 1].Close + c.Bars[i - 2].Close) / 3.0;
                Assert.Equal(expectedSma, csvSma[i], 12);
            }

            if (bar.Close > bar.Open)
                Assert.Equal(1.0, csvUp[i]);
            else
                Assert.True(double.IsNaN(csvUp[i]));
        }
    }

    [Fact]
    public void Missing_case_json_is_refused_naming_folder_and_file()
    {
        using var tmp = new TempTree();
        string dir = WriteCase(tmp.Root, "missing-json", writeCaseJson: false);

        AssertRefused(dir, "missing-json", "case.json", "missing");
    }

    [Fact]
    public void Missing_required_field_is_refused_naming_field()
    {
        using var tmp = new TempTree();
        string json = DefaultJson("missing-field").Replace("  \"title\": \"Test title\",\n", "");
        string dir = WriteCase(tmp.Root, "missing-field", json: json);

        AssertRefused(dir, "missing-field", "case.json", "title");
    }

    [Fact]
    public void Missing_script_file_is_refused_naming_file()
    {
        using var tmp = new TempTree();
        string dir = WriteCase(tmp.Root, "missing-script", writeScript: false);

        AssertRefused(dir, "missing-script", "script.pine", "missing");
    }

    [Fact]
    public void Missing_capture_file_is_refused_naming_file()
    {
        using var tmp = new TempTree();
        string dir = WriteCase(tmp.Root, "missing-capture", writeCapture: false);

        AssertRefused(dir, "missing-capture", "capture.csv", "missing");
    }

    [Fact]
    public void Libraries_load_by_import_path_and_the_att_engine_runs_a_script_importing_one()
    {
        using var tmp = new TempTree();
        const string lib = "//@version=6\nlibrary(\"MathLib\")\nexport triple(float x) => x * 3\n";
        const string user = "//@version=6\nindicator(\"test\")\nimport cody/MathLib/1 as M\nplot(M.triple(close), \"p\")\n";
        string withLib = WriteCase(tmp.Root, "with-lib", script: user,
            json: DefaultJson("with-lib").Replace("\"interval_seconds\": 60,", "\"interval_seconds\": 60, \"libraries\": { \"cody/MathLib/1\": \"lib.pine\" },"));
        File.WriteAllText(Path.Combine(withLib, "lib.pine"), lib);
        string without = WriteCase(tmp.Root, "without-lib", script: user);

        PineCase loaded = PineCaseLoader.Load(withLib);
        Assert.Equal(lib, loaded.Libraries["cody/MathLib/1"]);
        Assert.Empty(PineCaseLoader.Load(without).Libraries);

        PineEngineResult run = new AttPineEngine().Run(loaded, CancellationToken.None);
        Assert.Equal(PineEngineStatus.Ok, run.Status);
        Assert.Equal(new[] { 31.5, 33.0 }, run.Plots!["p"]);
        PineEngineResult missing = new AttPineEngine().Run(PineCaseLoader.Load(without), CancellationToken.None);
        Assert.Equal(PineEngineStatus.Error, missing.Status);
        Assert.Contains("The library cody/MathLib version 1 is not in your library list.", missing.Message);
    }

    [Theory]
    [InlineData("{ \"cody/MathLib\": \"lib.pine\" }", "is not an import path")]
    [InlineData("{ \"cody/MathLib/0\": \"lib.pine\" }", "is not an import path")]
    [InlineData("{ \"cody/MathLib/1\": 3 }", "must name a file")]
    [InlineData("{ \"cody/MathLib/1\": \"gone.pine\" }", "gone.pine: file is missing")]
    [InlineData("[\"lib.pine\"]", "must be an object")]
    public void A_library_entry_that_cannot_be_read_is_refused_naming_it(string libraries, string expected)
    {
        using var tmp = new TempTree();
        string dir = WriteCase(tmp.Root, "bad-lib",
            json: DefaultJson("bad-lib").Replace("\"interval_seconds\": 60,", $"\"interval_seconds\": 60, \"libraries\": {libraries},"));
        File.WriteAllText(Path.Combine(dir, "lib.pine"), "//@version=6\nlibrary(\"MathLib\")\nexport f(float x) => x\n");
        AssertRefused(dir, "bad-lib", expected);
    }

    // An hourly case reads the 15-minute bars another case captured, for request.security_lower_tf.
    [Fact]
    public void Lower_bars_come_from_another_case_and_the_att_engine_reads_them()
    {
        using var tmp = new TempTree();
        var quarters = new System.Text.StringBuilder("time,open,high,low,close,volume,p\n");
        for (int i = 0; i < 8; i++) quarters.Append($"{1704067200 + i * 900},{i},{i + 1},{i - 1},{i},1,0\n");
        WriteCase(tmp.Root, "quarters", capture: quarters.ToString());
        string hourly = WriteCase(tmp.Root, "hourly",
            json: DefaultJson("hourly").Replace("\"interval_seconds\": 60,", "\"interval_seconds\": 3600, \"lower_bars\": { \"15\": \"../quarters\" },"),
            capture: "time,open,high,low,close,volume,p\n1704067200,0,4,-1,3,4,4\n1704070800,4,8,3,7,4,4\n",
            script: "//@version=6\nindicator(\"test\")\nplot(array.sum(request.security_lower_tf(syminfo.tickerid, \"15\", close)), \"p\")\n");

        PineCase loaded = PineCaseLoader.Load(hourly);
        Assert.Equal(8, loaded.LowerBars["15"].Count);
        Assert.Empty(PineCaseLoader.Load(Path.Combine(tmp.Root, "quarters")).LowerBars);
        PineEngineResult run = new AttPineEngine().Run(loaded, CancellationToken.None);
        Assert.Equal(PineEngineStatus.Ok, run.Status);
        Assert.Equal(new[] { 6.0, 22.0 }, run.Plots!["p"]);
    }

    // An hourly case reads the days another case captured, for its daily request's days before the chart.
    [Fact]
    public void Higher_bars_come_from_another_case_and_the_att_engine_reads_them()
    {
        using var tmp = new TempTree();
        var days = new System.Text.StringBuilder("time,open,high,low,close,volume,p\n");
        for (int i = 0; i < 3; i++) days.Append($"{1704067200 - (3 - i) * 86400},{i},{i + 1},{i - 1},{100 + i},1,0\n");
        WriteCase(tmp.Root, "days", capture: days.ToString());
        string hourly = WriteCase(tmp.Root, "hourly",
            json: DefaultJson("hourly").Replace("\"interval_seconds\": 60,", "\"interval_seconds\": 3600, \"higher_bars\": { \"D\": \"../days\" },"),
            capture: "time,open,high,low,close,volume,p\n1704067200,0,4,-1,3,4,102\n1704070800,4,8,3,7,4,102\n",
            script: "//@version=6\nindicator(\"test\")\nplot(request.security(syminfo.tickerid, \"D\", close), \"p\")\n");

        PineCase loaded = PineCaseLoader.Load(hourly);
        Assert.Equal(3, loaded.HigherBars["D"].Count);
        Assert.Empty(loaded.LowerBars);
        Assert.Empty(PineCaseLoader.Load(Path.Combine(tmp.Root, "days")).HigherBars);
        PineEngineResult run = new AttPineEngine().Run(loaded, CancellationToken.None);
        Assert.Equal(PineEngineStatus.Ok, run.Status);
        Assert.Equal(new[] { 102.0, 102.0 }, run.Plots!["p"]);
    }

    [Theory]
    [InlineData("[\"../days\"]", "must be an object")]
    [InlineData("{ \"D\": 3 }", "'D' must name a case folder")]
    [InlineData("{ \"D\": \".\" }", "'D' names this case")]
    [InlineData("{ \"D\": \"../gone\" }", "'D':")]
    public void A_higher_bars_entry_that_cannot_be_read_is_refused_naming_it(string higherBars, string expected)
    {
        using var tmp = new TempTree();
        WriteCase(tmp.Root, "days");
        string dir = WriteCase(tmp.Root, "bad-higher",
            json: DefaultJson("bad-higher").Replace("\"interval_seconds\": 60,", $"\"interval_seconds\": 60, \"higher_bars\": {higherBars},"));
        AssertRefused(dir, "bad-higher", "higher_bars", expected);
    }

    [Theory]
    [InlineData("[\"../quarters\"]", "must be an object")]
    [InlineData("{ \"15\": 3 }", "'15' must name a case folder")]
    [InlineData("{ \"15\": \".\" }", "'15' names this case")]
    [InlineData("{ \"15\": \"../gone\" }", "'15':")]
    public void A_lower_bars_entry_that_cannot_be_read_is_refused_naming_it(string lowerBars, string expected)
    {
        using var tmp = new TempTree();
        WriteCase(tmp.Root, "quarters");
        string dir = WriteCase(tmp.Root, "bad-lower",
            json: DefaultJson("bad-lower").Replace("\"interval_seconds\": 60,", $"\"interval_seconds\": 60, \"lower_bars\": {lowerBars},"));
        AssertRefused(dir, "bad-lower", "lower_bars", expected);
    }

    [Fact]
    public void Last_bar_forming_loads_and_defaults_to_false()
    {
        using var tmp = new TempTree();
        string plain = WriteCase(tmp.Root, "plain");
        string forming = WriteCase(tmp.Root, "forming",
            json: DefaultJson("forming").Replace("\"interval_seconds\": 60,", "\"interval_seconds\": 60, \"last_bar_forming\": true,"));
        string bad = WriteCase(tmp.Root, "bad-forming",
            json: DefaultJson("bad-forming").Replace("\"interval_seconds\": 60,", "\"interval_seconds\": 60, \"last_bar_forming\": \"yes\","));

        Assert.False(PineCaseLoader.Load(plain).LastBarForming);
        Assert.True(PineCaseLoader.Load(forming).LastBarForming);
        AssertRefused(bad, "bad-forming", "case.json", "last_bar_forming");
    }

    [Fact]
    public void Negative_tolerance_is_refused_naming_field()
    {
        using var tmp = new TempTree();
        string dir = WriteCase(tmp.Root, "bad-tol", json: DefaultJson("bad-tol", tolerance: "-1"));

        AssertRefused(dir, "bad-tol", "case.json", "tolerance");
    }

    [Fact]
    public void Empty_plots_list_is_refused_naming_field()
    {
        using var tmp = new TempTree();
        string dir = WriteCase(tmp.Root, "empty-plots", json: DefaultJson("empty-plots", plots: "[]"));

        AssertRefused(dir, "empty-plots", "case.json", "plots");
    }

    [Fact]
    public void Duplicate_plot_title_is_refused_naming_field()
    {
        using var tmp = new TempTree();
        string dir = WriteCase(tmp.Root, "dup-plots", json: DefaultJson("dup-plots", plots: "[\"p\", \"p\"]"));

        AssertRefused(dir, "dup-plots", "case.json", "plots", "p");
    }

    [Fact]
    public void Header_that_does_not_match_is_refused_naming_file_and_header()
    {
        using var tmp = new TempTree();
        string csv = DefaultCsv.Replace("volume,p", "volume,q");
        string dir = WriteCase(tmp.Root, "bad-header", capture: csv);

        AssertRefused(dir, "bad-header", "capture.csv", "header", "row 1");
    }

    [Fact]
    public void Header_with_plot_titles_in_a_different_order_is_refused()
    {
        using var tmp = new TempTree();
        string csv =
            "time,open,high,low,close,volume,b,a\n" +
            "1704067200,10,11,9,10.5,100,2,1\n";
        string dir = WriteCase(tmp.Root, "order-header",
            json: DefaultJson("order-header", plots: "[\"a\", \"b\"]"),
            capture: csv);

        AssertRefused(dir, "order-header", "capture.csv", "header", "row 1", "a");
    }

    [Fact]
    public void Quoted_title_with_a_doubled_quote_and_a_comma_loads()
    {
        // RFC 4180: inside quotes, "" is one quote. TradingView titles can hold both quotes and commas.
        using var tmp = new TempTree();
        string csv =
            "time,open,high,low,close,volume,\"say \"\"hi\"\", twice\"\n" +
            "1704067200,10,11,9,10.5,100,1\n";
        string dir = WriteCase(tmp.Root, "quoted-title",
            json: DefaultJson("quoted-title", plots: "[\"say \\\"hi\\\", twice\"]"),
            capture: csv);

        PineCase c = PineCaseLoader.Load(dir);

        Assert.Equal(new[] { "say \"hi\", twice" }, c.Plots);
        Assert.Equal(1.0, c.PlotValues["say \"hi\", twice"][0]);
    }

    [Fact]
    public void Row_with_the_wrong_number_of_cells_is_refused_naming_row()
    {
        using var tmp = new TempTree();
        string csv =
            "time,open,high,low,close,volume,p\n" +
            "1704067200,10,11,9,10.5,100\n";
        string dir = WriteCase(tmp.Root, "bad-cells", capture: csv);

        AssertRefused(dir, "bad-cells", "capture.csv", "row 2");
    }

    [Fact]
    public void Cell_that_is_not_a_number_is_refused_naming_row_and_field()
    {
        using var tmp = new TempTree();
        string csv =
            "time,open,high,low,close,volume,p\n" +
            "1704067200,10,11,9,10.5,100,abc\n";
        string dir = WriteCase(tmp.Root, "bad-number", capture: csv);

        AssertRefused(dir, "bad-number", "capture.csv", "row 2", "field 'p'", "abc");
    }

    [Fact]
    public void Empty_ohlc_cell_is_refused_naming_row_and_field()
    {
        using var tmp = new TempTree();
        string csv =
            "time,open,high,low,close,volume,p\n" +
            "1704067200,,11,9,10.5,100,1\n";
        string dir = WriteCase(tmp.Root, "empty-open", capture: csv);

        AssertRefused(dir, "empty-open", "capture.csv", "row 2", "field 'open'");
    }

    [Fact]
    public void Equal_consecutive_times_are_refused_naming_row_and_field()
    {
        using var tmp = new TempTree();
        string csv =
            "time,open,high,low,close,volume,p\n" +
            "1704067200,10,11,9,10.5,100,1\n" +
            "1704067200,10.5,11.5,10,11,200,2\n";
        string dir = WriteCase(tmp.Root, "equal-times", capture: csv);

        AssertRefused(dir, "equal-times", "capture.csv", "row 3", "field 'time'");
    }

    [Fact]
    public void Zero_bars_is_refused_naming_file()
    {
        using var tmp = new TempTree();
        string csv = "time,open,high,low,close,volume,p\n";
        string dir = WriteCase(tmp.Root, "zero-bars", capture: csv);

        AssertRefused(dir, "zero-bars", "capture.csv", "zero bars");
    }

    [Fact]
    public void Id_that_differs_from_folder_name_is_refused_naming_field()
    {
        using var tmp = new TempTree();
        string dir = WriteCase(tmp.Root, "folder-name", json: DefaultJson("other-id"));

        AssertRefused(dir, "folder-name", "case.json", "id", "other-id");
    }

    [Fact]
    public void Discover_sorts_ids_and_skips_a_missing_root()
    {
        using var tmp = new TempTree();
        string root = Path.Combine(tmp.Root, "root");
        Directory.CreateDirectory(root);
        WriteCase(root, "b-case");
        WriteCase(root, "a-case");
        string missingRoot = Path.Combine(tmp.Root, "does-not-exist");

        var cases = PineCaseLoader.Discover([root, missingRoot]);

        Assert.Equal(new[] { "a-case", "b-case" }, cases.Select(c => c.Id).ToArray());
    }

    [Fact]
    public void Discover_refuses_duplicate_ids_across_roots()
    {
        using var tmp = new TempTree();
        string root1 = Path.Combine(tmp.Root, "root1");
        string root2 = Path.Combine(tmp.Root, "root2");
        WriteCase(root1, "same-id");
        WriteCase(root2, "same-id");

        PineCaseException ex = Assert.Throws<PineCaseException>(
            () => PineCaseLoader.Discover([root1, root2]));
        Assert.Contains("same-id", ex.Message);
    }
}
