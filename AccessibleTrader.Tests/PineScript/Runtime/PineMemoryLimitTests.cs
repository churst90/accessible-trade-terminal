using System.Diagnostics;
using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

/// <summary>
/// What one script may keep and build (2026-12-27), so one visitor's script cannot take the website's shared
/// server: what it keeps from bar to bar (MaxMemoryBytes, measured by PineMemory), one piece of text, maps,
/// matrices and polylines at TradingView's sizes, a pattern that backtracks without end, and matrix work that
/// would run for minutes inside one call.
/// </summary>
public class PineMemoryLimitTests
{
    private const long OneMb = 1L << 20;

    private static PineRuntimeOptions Memory(long bytes) => PineRuntimeTestSupport.Untimed with { MaxMemoryBytes = bytes };

    private static PineRunner Run(string body, int bars = 3, PineRuntimeOptions? options = null) =>
        PineRuntimeTestSupport.Run("//@version=6\nindicator(\"m\", max_labels_count = 500, max_polylines_count = 100)\n" +
                                   body + "\nplot(close, \"c\")", bars, options);

    private static PineRuntimeError Fails(string body, string code, int bars = 3, PineRuntimeOptions? options = null)
    {
        var error = Assert.IsType<PineRuntimeError>(Run(body, bars, options).Error);
        Assert.Equal(code, error.Code);
        return error;
    }

    private static void Runs(string body, int bars = 3, PineRuntimeOptions? options = null) =>
        Assert.Null(Run(body, bars, options).Error);

    // --- what a script keeps ---

    [Fact]
    public void The_memory_limit_is_128_MB()
    {
        Assert.Equal(128L << 20, new PineRuntimeOptions().MaxMemoryBytes);
    }

    private const string Growing = "var a = array.new_float()\nfor i = 0 to 999\n    a.push(i)";

    [Fact]
    public void A_script_that_keeps_more_and_more_stops_at_the_memory_limit()
    {
        // 1,000 numbers a bar at 16 bytes: 60 bars keep under 1 MB, 90 bars over it.
        Runs(Growing, 60, Memory(OneMb));
        var error = Fails(Growing, PineErrorCodes.MemoryLimit, 90, Memory(OneMb));
        Assert.StartsWith("The script keeps more than 1 MB of data from bar to bar, on bar ", error.Message);
    }

    [Fact]
    public void What_a_bar_makes_and_drops_does_not_count()
    {
        // 800 KB made on every bar, 80 MB in all, none of it kept.
        Runs("a = array.new_float(50000, close)\ns = a.sum()", 100, Memory(OneMb));
    }

    [Fact]
    public void Earlier_bars_copies_kept_for_the_history_operator_count()
    {
        // 160 KB an array; a[40] keeps 41 of them.
        Runs("a = array.new_float(10000, close)\nb = a.sum()", 60, Memory(OneMb));
        Fails("a = array.new_float(10000, close)\nb = a[40]", PineErrorCodes.MemoryLimit, 60, Memory(OneMb));
    }

    [Fact]
    public void A_runner_answering_a_request_counts_with_the_chart()
    {
        // A 4-minute chart asks for hourly bars: the hourly runner keeps 200 pieces of text a bar and the chart
        // keeps only their count, so only counting the hourly runner reaches the limit.
        string body = "f() =>\n    var a = array.new_string()\n    for i = 0 to 199\n        a.push(str.repeat(\"a\", 1000))\n    a.size()\n" +
                      "n = request.security(syminfo.tickerid, \"60\", f())";
        var fourMinutes = PineRuntimeTestSupport.Untimed with { TimeframePeriod = "4", TimeframeMultiplier = 4 };
        Runs(body, 90, fourMinutes with { MaxMemoryBytes = 64 * OneMb });
        Fails(body, PineErrorCodes.MemoryLimit, 90, fourMinutes with { MaxMemoryBytes = OneMb });
    }

    [Fact]
    public void Label_text_counts()
    {
        // 50 labels kept, 100,000 characters each: 10 MB.
        string body = "label.new(bar_index, close, str.repeat(\"a\", 100000))";
        Runs(body, 60, Memory(16 * OneMb));
        Fails(body, PineErrorCodes.MemoryLimit, 60, Memory(4 * OneMb));
    }

    [Fact]
    public void Table_cell_text_counts()
    {
        string body = "var t = table.new(position.top_right, 10, 10)\n" +
                      "if barstate.isfirst\n    for i = 0 to 9\n        for j = 0 to 9\n" +
                      "            table.cell(t, i, j, str.repeat(\"a\", 100000))";
        Runs(body, 3, Memory(64 * OneMb));
        Fails(body, PineErrorCodes.MemoryLimit, 3, Memory(4 * OneMb));
    }

    [Fact]
    public void Polyline_points_count()
    {
        // Ten polylines of 10,000 points; the points arrays are dropped each bar, the polylines kept.
        string body = "pts = array.new<chart.point>()\nfor i = 0 to 9999\n    pts.push(chart.point.from_index(bar_index, i))\n" +
                      "polyline.new(pts)";
        Runs(body, 10, Memory(16 * OneMb));
        Fails(body, PineErrorCodes.MemoryLimit, 10, Memory(OneMb));
    }

    [Fact]
    public void A_live_update_that_changes_kept_values_many_times_counts_its_undo_list()
    {
        // Every change on a forming bar is written down to undo on the next tick: 20,000 changes on one tick.
        var runner = PineRuntimeTestSupport.CreateRunner(
            "//@version=6\nindicator(\"m\")\nvar a = array.new_float(1, 0)\n" +
            "if barstate.isrealtime\n    for i = 0 to 20000\n        a.set(0, i)\nplot(a.get(0), \"a\")",
            Memory(OneMb));
        var bars = PineRuntimeTestSupport.MakeBars(4);
        runner.RunHistory(bars.Take(3).ToList());
        Assert.Null(runner.Error);
        runner.UpdateForming(bars[3]);
        var error = Assert.IsType<PineRuntimeError>(runner.Error);
        Assert.Equal(PineErrorCodes.MemoryLimit, error.Code);
    }

    public static TheoryData<string, string> WaysOfRepeating => new()
    {
        { "for...in", "var ids = array.new_float(20001, 1)\nif barstate.isrealtime\n    for x in ids\n        a.set(0, x)" },
        { "while", "if barstate.isrealtime\n    i = 0\n    while i < 20001\n        a.set(0, i)\n        i += 1" },
        { "function calls", "big(x) =>\n    b.push(str.repeat(\"x\", 30000))\n    x\nif barstate.isrealtime\n" +
            string.Concat(Enumerable.Range(0, 40).Select(n => $"    big({n})\n")).TrimEnd('\n') },
    };

    [Theory]
    [MemberData(nameof(WaysOfRepeating))]
    public void Every_way_of_repeating_code_checks_memory_on_a_live_update(string way, string body)
    {
        // A live update has no measure at its end, so the check inside the work is what stops it.
        var runner = PineRuntimeTestSupport.CreateRunner(
            "//@version=6\nindicator(\"m\")\nvar a = array.new_float(1, 0)\nvar b = array.new_string()\n" + body +
            "\nplot(a.get(0), \"a\")", Memory(OneMb));
        var bars = PineRuntimeTestSupport.MakeBars(4);
        runner.RunHistory(bars.Take(3).ToList());
        Assert.Null(runner.Error);
        runner.UpdateForming(bars[3]);
        var error = Assert.IsType<PineRuntimeError>(runner.Error);
        Assert.True(error.Code == PineErrorCodes.MemoryLimit, way + ": " + error.Message);
    }

    // --- one piece of text ---

    private const string TooLong = "The text would be longer than 1,000,000 characters, on bar 0.";

    [Fact]
    public void Text_up_to_a_million_characters_is_fine_and_longer_stops_the_script()
    {
        Runs("s = str.repeat(\"ab\", 500000)");
        Assert.Equal(TooLong, Fails("s = str.repeat(\"ab\", 500001)", PineErrorCodes.TextTooLong).Message);
        Assert.Equal(TooLong, Fails("var s = \"x\"\nif barstate.isfirst\n    for i = 0 to 30\n        s := s + s",
            PineErrorCodes.TextTooLong).Message);
    }

    [Theory]
    [InlineData("s = str.repeat(\"ab\", 1000000000)")]
    [InlineData("s = str.repeat(\"a\", 600000, str.repeat(\"b\", 100000))")]
    [InlineData("t = str.repeat(\"a\", 1000000)\na = array.new_string(100000, t)\ns = a.join(\"\")")]
    [InlineData("t = str.repeat(\"a\", 1000000)\ns = str.format(str.repeat(\"{0}\", 2000), t)")]
    [InlineData("t = str.repeat(\"a\", 1000000)\ns = str.replace_all(t, \"a\", str.repeat(\"b\", 1000))")]
    public void Calls_that_build_text_stop_before_building_it(string body)
    {
        // Each would build hundreds of millions of characters before the result could be checked; stopping
        // first means the run allocates little more than its own million-character inputs.
        long before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(TooLong, Fails(body, PineErrorCodes.TextTooLong).Message);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(allocated < 50L << 20, $"allocated {allocated / (1 << 20)} MB");
    }

    [Fact]
    public void Replacing_empty_text_leaves_the_text_as_it_was()
    {
        // .NET refuses an empty target; TradingView's answer is not checked (no TradingView run).
        var runner = Run("n = str.length(str.replace_all(\"abc\", \"\", \"x\"))\nplot(n, \"n\")");
        Assert.Null(runner.Error);
        Assert.Equal(3, PineRuntimeTestSupport.Plot(runner, "n")[^1]);
    }

    [Fact]
    public void Splitting_text_into_more_than_100000_pieces_stops_the_script()
    {
        Runs("a = str.split(str.repeat(\",\", 99999), \",\")");
        Assert.Equal("The array would hold more than 100,000 items, on bar 0.",
            Fails("a = str.split(str.repeat(\",\", 100000), \",\")", PineErrorCodes.CollectionTooLarge).Message);
    }

    [Fact]
    public void An_array_split_from_text_keeps_the_limit_when_it_grows()
    {
        var options = PineRuntimeTestSupport.Untimed with { MaxCollectionElements = 10 };
        Assert.Equal("The array would hold more than 10 items, on bar 0.",
            Fails("a = str.split(\"a,b,c,d,e,f,g,h,i,j\", \",\")\na.push(\"x\")", PineErrorCodes.CollectionTooLarge, 3, options).Message);
    }

    [Fact]
    public void An_earlier_bars_copy_of_an_array_keeps_the_limit_when_it_grows()
    {
        var options = PineRuntimeTestSupport.Untimed with { MaxCollectionElements = 10 };
        Assert.Equal("The array would hold more than 10 items, on bar 1.",
            Fails("a = array.new_float(10, 0)\nif bar_index == 1\n    b = a[1]\n    b.push(1)",
                PineErrorCodes.CollectionTooLarge, 3, options).Message);
    }

    // --- TradingView's sizes ---

    [Fact]
    public void A_map_holds_TradingViews_50000_pairs()
    {
        Runs("var m = map.new<int, int>()\nif barstate.isfirst\n    for i = 0 to 49999\n        m.put(i, i)");
        Assert.Equal("The map would hold more than 50,000 pairs, on bar 0.",
            Fails("var m = map.new<int, int>()\nif barstate.isfirst\n    for i = 0 to 50000\n        m.put(i, i)",
                PineErrorCodes.CollectionTooLarge).Message);
    }

    [Fact]
    public void A_map_finds_every_key_after_pairs_are_removed_and_put_back()
    {
        var runner = Run(
            "var m = map.new<int, int>()\nif barstate.isfirst\n    for i = 0 to 9\n        m.put(i, i * 10)\n" +
            "    m.remove(3)\n    m.remove(0)\n    m.put(3, 33)\n" +
            "plot(m.get(1) + m.get(2) + m.get(3) + m.get(9), \"sum\")\nplot(m.size(), \"size\")\n" +
            "plot(m.keys().get(0) * 100 + m.keys().get(8), \"order\")");
        Assert.Null(runner.Error);
        Assert.Equal(10 + 20 + 33 + 90, PineRuntimeTestSupport.Plot(runner, "sum")[^1]);
        Assert.Equal(9, PineRuntimeTestSupport.Plot(runner, "size")[^1]);
        Assert.Equal(100 + 3, PineRuntimeTestSupport.Plot(runner, "order")[^1]);
    }

    [Fact]
    public void A_map_finds_a_pair_put_back_when_a_live_update_is_undone()
    {
        var runner = PineRuntimeTestSupport.CreateRunner(
            "//@version=6\nindicator(\"m\")\nvar m = map.new<int, int>()\nif barstate.isfirst\n    for i = 0 to 9\n" +
            "        m.put(i, i * 10)\nplot(m.get(3), \"three\")\nif barstate.isrealtime\n    m.remove(3)");
        var bars = PineRuntimeTestSupport.MakeBars(4);
        runner.RunHistory(bars.Take(3).ToList());
        runner.UpdateForming(bars[3]);
        runner.UpdateForming(bars[3] with { Close = bars[3].Close + 1 });
        Assert.Null(runner.Error);
        Assert.Equal(30, PineRuntimeTestSupport.Plot(runner, "three")[^1]);
    }

    private const string MatrixTooBig = "The matrix would hold more than 100,000 items, on bar 0.";

    [Fact]
    public void A_matrix_too_big_is_refused_before_it_is_built()
    {
        // Sizes just past the limit, so a missing check builds something small and the test fails, rather
        // than the test filling the machine's memory.
        Assert.Equal(MatrixTooBig, Fails("m = matrix.new<float>(100001, 0)", PineErrorCodes.CollectionTooLarge).Message);
        Assert.Equal(MatrixTooBig, Fails("m = matrix.new<float>(0, 100001)", PineErrorCodes.CollectionTooLarge).Message);
        Assert.Equal(MatrixTooBig, Fails("m = matrix.new<float>(0, 0)\nm.reshape(100001, 0)",
            PineErrorCodes.CollectionTooLarge).Message);
        Assert.Equal(MatrixTooBig, Fails("a = matrix.new<float>(400, 1, 1)\nb = matrix.new<float>(1, 400, 1)\nc = a.mult(b)",
            PineErrorCodes.CollectionTooLarge).Message);
        Assert.Equal(MatrixTooBig, Fails("a = matrix.new<float>(20, 20, 1)\nc = a.kron(a)",
            PineErrorCodes.CollectionTooLarge).Message);
    }

    [Fact]
    public void A_product_too_big_is_refused_before_any_of_it_is_built()
    {
        // A product of a million items takes tens of megabytes to build. Refused first, it costs no more than
        // a matrix refused at matrix.new. The script runs on this thread, so its allocations are counted.
        static long Allocated(string body)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            Assert.Equal(MatrixTooBig, Fails(body, PineErrorCodes.CollectionTooLarge).Message);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        const string Operands = "a = matrix.new<float>(1000, 1, 1)\nb = matrix.new<float>(1, 1000, 1)\n";
        Allocated("m = matrix.new<float>(100001, 0)"); // warm up
        long refusedAtNew = Allocated("m = matrix.new<float>(100001, 0)");
        Assert.InRange(Allocated(Operands + "c = a.mult(b)"), 0, refusedAtNew + 8 * OneMb);
        Assert.InRange(Allocated(Operands + "c = a.kron(b)"), 0, refusedAtNew + 8 * OneMb);
    }

    [Fact]
    public void A_matrix_of_no_columns_cannot_grow_past_the_limit_a_row_at_a_time()
    {
        Runs("m = matrix.new<float>(99999, 0)\nm.add_row()");
        Assert.Equal(MatrixTooBig, Fails("m = matrix.new<float>(100000, 0)\nm.add_row()",
            PineErrorCodes.CollectionTooLarge).Message);
    }

    private const string Points = "pts = array.new<chart.point>()\nif barstate.isfirst\n    for i = 0 to {0}\n" +
                                  "        pts.push(chart.point.from_index(0, i))\n    polyline.new(pts)";

    [Fact]
    public void A_polyline_holds_TradingViews_10000_points()
    {
        Runs(Points.Replace("{0}", "9999"));
        Assert.Equal("polyline.new got 10,001 points; a polyline holds at most 10,000, on bar 0.",
            Fails(Points.Replace("{0}", "10000"), PineErrorCodes.CollectionTooLarge).Message);
    }

    // --- work inside one call ---

    [Fact]
    public void A_pattern_that_tries_too_many_ways_to_match_gives_up()
    {
        var error = Fails("s = str.match(str.repeat(\"a\", 32) + \"!\", \"(a+)+$\")", PineErrorCodes.PatternTooSlow);
        Assert.Equal("str.match gave up after 100 milliseconds on this pattern, which tries too many ways to match, on bar 0.",
            error.Message);
        Runs("s = str.match(\"price 42\", \"[0-9]+\")");
    }

    // A matrix built on the first bar (each row the one before turned one place right) and worked on the
    // second, under a short bar limit: the call stops near the limit, not when it is done minutes later.
    private static void StopsNearTheLimit(string work, int size, string firstRow)
    {
        string body = "var m = matrix.new<float>()\n" +
                      $"if barstate.isfirst\n    row = array.new_float({size}, 0)\n    for j = 0 to {size - 1}\n" +
                      $"        row.set(j, {firstRow})\n    for i = 0 to {size - 1}\n" +
                      "        m.add_row(i, row.copy())\n        row.unshift(row.pop())\n" +
                      "if bar_index == 1\n    r = " + work;
        var watch = Stopwatch.StartNew();
        var error = Fails(body, PineErrorCodes.BarTimeBudget, 2,
            PineRuntimeTestSupport.Untimed with { BarTimeBudget = TimeSpan.FromMilliseconds(100) });
        watch.Stop();
        Assert.Equal(1, error.BarIndex);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1.5), $"{work} stopped after {watch.Elapsed.TotalMilliseconds:F0} ms");
    }

    [Fact]
    public void Eigenvalues_that_never_settle_stop_at_the_bar_limit()
    {
        // A matrix that turns every row into the next: its eigenvalues are complex, and the iteration runs
        // its 200 times the size, about 12,000 rounds, for many seconds.
        StopsNearTheLimit("m.eigenvalues()", 60, "j == 1 ? 1 : 0");
    }

    [Fact]
    public void A_pseudo_inverse_stops_at_the_bar_limit()
    {
        StopsNearTheLimit("m.pinv()", 316, "math.sin(j * 7)");
    }

    [Fact]
    public void A_matrix_raised_to_a_large_power_stops_at_the_bar_limit()
    {
        StopsNearTheLimit("m.pow(1073741823)", 316, "math.sin(j * 7)");
    }
}
