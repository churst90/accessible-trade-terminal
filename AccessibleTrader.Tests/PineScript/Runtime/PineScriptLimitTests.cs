using System.Text;
using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

/// <summary>
/// TradingView's per-script limits that the website's shared server leans on (2026-12-27): 40 different
/// request.* calls and 64 plot counts. A script TradingView accepts runs here; one it refuses stops with
/// words that say which call went over and what the limit is.
/// </summary>
public class PineScriptLimitTests
{
    private static string Script(Action<StringBuilder> body)
    {
        var sb = new StringBuilder("//@version=6\nindicator(\"Limits\")\n");
        body(sb);
        return sb.ToString();
    }

    private static PineRuntimeError? ErrorOf(string source)
    {
        var runner = PineRuntimeTestSupport.Run(source, 3);
        return runner.Error;
    }

    private static string Requests(int count, string extra = "") => Script(sb =>
    {
        for (int i = 0; i < count; i++)
            sb.Append($"r{i} = request.security(syminfo.tickerid, timeframe.period, close + {i})\n");
        sb.Append(extra);
        sb.Append("plot(close, \"c\")\n");
    });

    [Fact]
    public void Forty_different_requests_run_and_the_41st_stops_the_script()
    {
        Assert.Null(ErrorOf(Requests(40)));

        var error = Assert.IsType<PineRuntimeError>(ErrorOf(Requests(41)));
        Assert.Equal(PineErrorCodes.TooManyRequests, error.Code);
        Assert.Equal("request.security would be request number 41, over TradingView's limit of 40 different requests, on bar 0.",
            error.Message);
        Assert.Equal(43, error.Line);
    }

    [Fact]
    public void A_call_made_again_with_the_same_arguments_is_the_same_request()
    {
        // One call site in a loop and in a function called from two places: one request, however often.
        string source = Requests(38, "f() => request.security(syminfo.tickerid, timeframe.period, open)\n" +
                                     "a = f()\nb = f()\n" +
                                     "for i = 0 to 9\n    x = request.security(syminfo.tickerid, timeframe.period, high)\n");
        Assert.Null(ErrorOf(source));
    }

    [Fact]
    public void A_call_whose_arguments_change_is_a_new_request_each_time()
    {
        // TradingView's example: a loop asking for a different symbol each time stops at the 41st. The
        // Check's trial run (requests worked out on the chart's bars) counts them the same way.
        string source = Script(sb => sb.Append(
            "for i = 0 to 40\n    x = request.security(\"BITSTAMP:X\" + str.tostring(i), timeframe.period, close)\nplot(close)\n"));
        var runner = PineRuntimeTestSupport.Run(source, 3, PineRuntimeTestSupport.Untimed with { RequestsInline = true });
        var error = Assert.IsType<PineRuntimeError>(runner.Error);
        Assert.Equal(PineErrorCodes.TooManyRequests, error.Code);
        Assert.StartsWith("request.security would be request number 41,", error.Message);
    }

    [Fact]
    public void Currency_rates_count_toward_the_same_limit()
    {
        var error = Assert.IsType<PineRuntimeError>(ErrorOf(Requests(40, "rate = request.currency_rate(\"USD\", \"USD\")\n")));
        Assert.Equal(PineErrorCodes.TooManyRequests, error.Code);
        Assert.StartsWith("request.currency_rate would be request number 41,", error.Message);
    }

    [Fact]
    public void The_limits_are_TradingViews_40_requests_and_64_plot_counts()
    {
        Assert.Equal(40, new PineRuntimeOptions().MaxUniqueRequests);
        Assert.Equal(64, new PineRuntimeOptions().MaxPlotCount);
    }

    private static string Plots(int count, string colour = "color.red", string extra = "") => Script(sb =>
    {
        for (int i = 0; i < count; i++)
            sb.Append($"p{i} = plot(close + {i}, \"p{i}\", color = {colour})\n");
        sb.Append(extra);
    });

    [Fact]
    public void Sixty_four_plots_run_and_the_65th_stops_the_script()
    {
        Assert.Null(ErrorOf(Plots(64, extra: "hline(1)\nline.new(bar_index, close, bar_index + 1, close)\n")));

        var error = Assert.IsType<PineRuntimeError>(ErrorOf(Plots(65)));
        Assert.Equal(PineErrorCodes.TooManyPlots, error.Code);
        Assert.Equal("plot brings the script to 65 plot counts, over TradingView's limit of 64. " +
                     "A candle or bar counts 4, any other plot 1, and each colour that changes from bar to bar 1 more, on bar 0.",
            error.Message);
        Assert.Equal(67, error.Line);
    }

    [Fact]
    public void A_colour_that_changes_from_bar_to_bar_counts_one_more()
    {
        Assert.Null(ErrorOf(Plots(32, "close > open ? color.green : color.red")));
        var error = Assert.IsType<PineRuntimeError>(ErrorOf(Plots(33, "close > open ? color.green : color.red")));
        Assert.StartsWith("plot brings the script to 66 plot counts,", error.Message);
        // An input colour is the same on every bar.
        Assert.Null(ErrorOf(Plots(64, "input.color(color.red)")));
    }

    [Fact]
    public void Candles_count_four_and_each_changing_colour_one_more()
    {
        var error = Assert.IsType<PineRuntimeError>(ErrorOf(Plots(58,
            extra: "c = close > open ? color.green : color.red\nplotcandle(open, high, low, close, color = c, wickcolor = c, bordercolor = c)\n")));
        Assert.StartsWith("plotcandle brings the script to 65 plot counts,", error.Message);
        Assert.Null(ErrorOf(Plots(60, extra: "plotbar(open, high, low, close, color = color.red)\n")));
        error = Assert.IsType<PineRuntimeError>(ErrorOf(Plots(60, extra: "plotbar(open, high, low, close, color = close > open ? color.green : color.red)\n")));
        Assert.StartsWith("plotbar brings the script to 65 plot counts,", error.Message);
    }

    [Fact]
    public void Shapes_arrows_backgrounds_and_alert_conditions_count_too()
    {
        const string series = "close > open ? color.green : color.red";
        Assert.StartsWith("plotshape brings the script to 66 plot counts,", ErrorOf(Plots(63,
            extra: $"plotshape(close > open, color = {series}, textcolor = {series})\n"))?.Message);
        Assert.StartsWith("plotchar brings the script to 65 plot counts,", ErrorOf(Plots(63,
            extra: $"plotchar(close > open, color = {series})\n"))?.Message);
        Assert.StartsWith("plotarrow brings the script to 66 plot counts,", ErrorOf(Plots(63,
            extra: $"plotarrow(close - open, colorup = {series}, colordown = {series})\n"))?.Message);
        Assert.StartsWith("bgcolor brings the script to 65 plot counts,", ErrorOf(Plots(64,
            extra: $"bgcolor({series})\n"))?.Message);
        Assert.StartsWith("barcolor brings the script to 65 plot counts,", ErrorOf(Plots(64,
            extra: $"barcolor({series})\n"))?.Message);
        Assert.StartsWith("alertcondition brings the script to 65 plot counts,", ErrorOf(Plots(64,
            extra: "alertcondition(close > open)\n"))?.Message);
    }

    [Fact]
    public void A_fill_counts_only_when_its_colour_changes_from_bar_to_bar()
    {
        Assert.Null(ErrorOf(Plots(64, extra: "fill(p0, p1, color = color.red)\n")));
        Assert.StartsWith("fill brings the script to 65 plot counts,", ErrorOf(Plots(64,
            extra: "fill(p0, p1, color = close > open ? color.green : color.red)\n"))?.Message);
        Assert.StartsWith("fill brings the script to 65 plot counts,", ErrorOf(Plots(64,
            extra: "fill(p0, p1, high, low, close > open ? color.green : color.red, color.blue)\n"))?.Message);
    }
}
