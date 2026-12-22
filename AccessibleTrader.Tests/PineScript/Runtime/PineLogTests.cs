using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

// log.info, log.warning and log.error (phase 7). The runner keeps each bar's messages, one run's
// worth per bar, capped to the newest PinePlotRecorder.MaxLogs.
public class PineLogTests
{
    [Fact]
    public void Each_level_is_recorded_with_its_bar_time_and_text()
    {
        string source = """
//@version=6
indicator("logs")
if bar_index == 1
    log.info("plain 'quoted' text")
if bar_index == 2
    log.warning("close is {0}", close)
    log.error("broke at {0,number,#}", bar_index)
plot(close)
""";
        var bars = PineLibraryTestSupport.Bars(10, 11, 12, 13);
        var runner = PineRuntimeTestSupport.CreateRunner(source);
        runner.RunHistory(bars);
        Assert.Null(runner.Error);
        Assert.Collection(runner.Logs,
            m =>
            {
                Assert.Equal((1, PineLogLevel.Info, "plain 'quoted' text"), (m.BarIndex, m.Level, m.Message));
                Assert.Equal(bars[1].Time, m.BarTime);
            },
            m => Assert.Equal((2, PineLogLevel.Warning, "close is 12"), (m.BarIndex, m.Level, m.Message)),
            m => Assert.Equal((2, PineLogLevel.Error, "broke at 2"), (m.BarIndex, m.Level, m.Message)));
    }

    [Fact]
    public void A_scripts_log_calls_no_longer_make_it_unsupported()
    {
        var bound = Core.PineScript.Semantics.PineCompiler.Check("""
//@version=5
indicator("logs")
log.info("hi")
plot(close)
""");
        Assert.Empty(bound.Diagnostics);
        var runner = PineRunner.Create(bound, new PineRuntimeOptions());
        Assert.Empty(runner.Unsupported);
    }

    [Fact]
    public void The_forming_bar_keeps_only_its_latest_update_and_its_close()
    {
        string source = """
//@version=6
indicator("ticks")
if barstate.isrealtime
    log.info("tick {0}", close)
plot(close)
""";
        var bars = PineLibraryTestSupport.Bars(10, 11, 12, 13, 14);
        var runner = PineRuntimeTestSupport.CreateRunner(source);
        runner.RunHistory(bars.Take(3).ToList());
        runner.UpdateForming(bars[3]);
        runner.UpdateForming(bars[3] with { Close = 99 });
        Assert.Equal(new[] { "tick 99" }, runner.Logs.Select(m => m.Message));
        runner.CloseBar(bars[3] with { Close = 98 });
        runner.UpdateForming(bars[4]);
        Assert.Equal(new[] { "tick 98", "tick 14" }, runner.Logs.Select(m => m.Message));
    }

    [Fact]
    public void Only_the_newest_messages_are_kept()
    {
        string source = """
//@version=6
indicator("flood")
log.info("bar {0,number,#}", bar_index)
plot(close)
""";
        int n = PinePlotRecorder.MaxLogs * 2 + 37;
        var runner = PineRuntimeTestSupport.CreateRunner(source);
        runner.RunHistory(PineRuntimeTestSupport.MakeBars(n));
        Assert.Equal(PinePlotRecorder.MaxLogs, runner.Logs.Count);
        Assert.Equal($"bar {n - 1}", runner.Logs[^1].Message);
        Assert.Equal($"bar {n - PinePlotRecorder.MaxLogs}", runner.Logs[0].Message);
    }
}
