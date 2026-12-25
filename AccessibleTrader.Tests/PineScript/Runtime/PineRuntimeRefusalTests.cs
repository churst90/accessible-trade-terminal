using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.PineScript.Semantics;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineRuntimeRefusalTests
{
    [Fact]
    public void UnseededBuiltinIsRefusedByNameLineAndColumnWithNothingRun()
    {
        string source = "//@version=6\nindicator(\"t\")\nx = request.security_lower_tf(\"a\", \"D\", close)\nplot(close, \"x\")";
        var bound = PineCompiler.Check(source);
        Assert.True(bound.Diagnostics.Count == 0);
        var runner = PineRunner.Create(bound, new PineRuntimeOptions());
        Assert.Single(runner.Unsupported);
        var unsupported = runner.Unsupported[0];
        Assert.Equal("request.security_lower_tf", unsupported.Name);
        Assert.Equal("request.security_lower_tf is not available in the terminal yet.", unsupported.Message);
        Assert.Equal(3, unsupported.Span.Line);
        Assert.Equal(5, unsupported.Span.Column);
        runner.RunHistory(PineRuntimeTestSupport.MakeBars(3));
        Assert.Empty(runner.Plots);
        runner.UpdateForming(PineRuntimeTestSupport.MakeBars(1)[0]);
        Assert.Empty(runner.Plots);
    }

    [Fact]
    public void LoweringListsEachDistinctUnsupportedNameOnceAtFirstUse()
    {
        string source = "//@version=6\nindicator(\"t\")\na = request.security_lower_tf(\"a\", \"D\", close)\nb = ta.ema(close, 2)\nc = request.financial(syminfo.tickerid, \"TOTAL_REVENUE\", \"FY\")\nplot(b, \"x\")";
        var bound = PineCompiler.Check(source);
        Assert.True(bound.Diagnostics.Count == 0);
        var result = PineLowering.Lower(bound, new PineRuntimeOptions());
        Assert.Equal(new[] { "request.security_lower_tf", "request.financial" }, result.Unsupported.Select(u => u.Name).ToArray());
        Assert.Equal(3, result.Unsupported[0].Span.Line);
        Assert.False(result.Succeeded);
    }

    [Fact]
    public void UnsupportedBuiltinVariableIsRefused()
    {
        string source = "//@version=6\nindicator(\"t\")\nplot(strategy.equity == 0 ? 1 : 0, \"x\")";
        var bound = PineCompiler.Check(source);
        Assert.True(bound.Diagnostics.Count == 0);
        var runner = PineRunner.Create(bound, new PineRuntimeOptions());
        Assert.Single(runner.Unsupported);
        Assert.Equal("strategy.equity", runner.Unsupported[0].Name);
    }

    /// <summary>An import used to bind as "any" and every call into it lowered to na, so the script
    /// passed Check and plotted nothing, silently (found 2026-12-25). Now Check names a library
    /// that is not in the list, and an import that did not load is still refused by name at its line.</summary>
    [Fact]
    public void An_import_is_refused_by_name_not_run_as_na()
    {
        string source = "//@version=6\nindicator(\"t\")\nimport TradingView/ta/7 as tvta\nplot(tvta.hma(close, 9), \"x\")";
        var bound = PineCompiler.Check(source);
        Assert.Equal("The library TradingView/ta version 7 is not in your library list.", Assert.Single(bound.Diagnostics).Message);
        // Check says why; the runner still refuses rather than running the calls as na.
        var runner = PineRunner.Create(bound, new PineRuntimeOptions());
        var refused = Assert.Single(runner.Unsupported);
        Assert.Equal("The library TradingView/ta version 7 cannot be imported: libraries are not available in the terminal yet.",
            refused.Message);
        Assert.Equal(3, refused.Span.Line);
        Assert.Equal(1, refused.Span.Column);
        runner.RunHistory(PineRuntimeTestSupport.MakeBars(3));
        Assert.Empty(runner.Plots);
    }
}
