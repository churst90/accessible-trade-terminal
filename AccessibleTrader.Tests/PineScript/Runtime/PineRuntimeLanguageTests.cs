using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineRuntimeLanguageTests
{
    private static double[] V(string source, string title, int bars = 5, PineRuntimeOptions? options = null) =>
        PineRuntimeTestSupport.PlotArray(source, title, bars, options);

    private static void AssertNa(double[] values)
    {
        foreach (double value in values) Assert.True(double.IsNaN(value), $"expected na, got {value}");
    }

    private static PineRuntimeOptions SmoothBars(int bars = 5) => new();

    [Fact]
    public void VarInitializesOnceAtGlobalLevel()
    {
        var v = V("//@version=6\nindicator(\"t\")\nvar c = 0\nc += 1\nplot(c, \"c\")", "c", 3);
        Assert.Equal(new[] { 1.0, 2.0, 3.0 }, v);
    }

    [Fact]
    public void WithoutVarDeclarationRunsEveryBar()
    {
        var v = V("//@version=6\nindicator(\"t\")\nc = 0\nc += 1\nplot(c, \"c\")", "c", 3);
        Assert.Equal(new[] { 1.0, 1.0, 1.0 }, v);
    }

    [Fact]
    public void VaripInitializesOnceAndKeepsCounting()
    {
        var v = V("//@version=6\nindicator(\"t\")\nvarip c = 0\nc += 1\nplot(c, \"c\")", "c", 3);
        Assert.Equal(new[] { 1.0, 2.0, 3.0 }, v);
    }

    [Fact]
    public void VarInBlockInitializesFirstTimeBlockRunsAndPersists()
    {
        var v = V("//@version=6\nindicator(\"t\")\nvar c = 0\nif bar_index % 2 == 0\n    c += 1\nplot(c, \"c\")", "c", 4);
        Assert.Equal(new[] { 1.0, 1.0, 2.0, 2.0 }, v);
    }

    [Fact]
    public void VarInLoopInitializesOnFirstIterationOnly()
    {
        var v = V("//@version=6\nindicator(\"t\")\nacc = 0\nfor i = 0 to 2\n    var v = 0\n    v += 1\n    acc := v\nplot(acc, \"acc\")", "acc", 3);
        Assert.Equal(new[] { 3.0, 6.0, 9.0 }, v);
    }

    [Fact]
    public void LocalHistoryCarriesLastCommittedValueAcrossSkippedBars()
    {
        var v = V("//@version=6\nindicator(\"t\")\nfloat lv = na\nif bar_index % 3 == 0\n    q = bar_index * 10\n    lv := q[2]\nplot(lv, \"lv\")", "lv", 7);
        Assert.Equal(new[] { double.NaN, double.NaN, double.NaN, 0.0, double.NaN, double.NaN, 30.0 }, v);
    }

    [Fact]
    public void HistoryOnExpressionUsesPreviousBarValue()
    {
        var v = V("//@version=6\nindicator(\"t\")\na = bar_index\nplot((a * 2)[1], \"h\")", "h", 4);
        Assert.Equal(double.NaN, v[0]);
        Assert.Equal(new[] { 0.0, 2.0, 4.0 }, v.Skip(1).ToArray());
    }

    [Fact]
    public void HistoryOnCallStillRunsStatefulCallEveryBar()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\nf() =>\n    var c = 0\n    c += 1\n    c\nplot(f(), \"f\")\nplot(f()[1], \"h\")", 4);
        Assert.Equal(new[] { 1.0, 2.0, 3.0, 4.0 }, PineRuntimeTestSupport.Plot(runner, "f"));
        var h = PineRuntimeTestSupport.Plot(runner, "h");
        Assert.True(double.IsNaN(h[0]));
        Assert.Equal(new[] { 1.0, 2.0, 3.0 }, h.Skip(1).ToArray());
    }

    [Fact]
    public void TwoCallSitesOfFunctionKeepSeparateState()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\ncnt() =>\n    var c = 0\n    c += 1\n    c\na = cnt()\nb = cnt()\nplot(a, \"a\")\nplot(b, \"b\")", 3);
        Assert.Equal(new[] { 1.0, 2.0, 3.0 }, PineRuntimeTestSupport.Plot(runner, "a"));
        Assert.Equal(new[] { 1.0, 2.0, 3.0 }, PineRuntimeTestSupport.Plot(runner, "b"));
    }

    [Fact]
    public void FunctionCalledInLoopIsOneInstancePerBar()
    {
        var v = V("//@version=6\nindicator(\"t\")\ncnt() =>\n    var c = 0\n    c += 1\n    c\nr = 0\nfor i = 0 to 2\n    r := cnt()\nplot(r, \"r\")", "r", 2);
        Assert.Equal(new[] { 3.0, 6.0 }, v);
    }

    [Fact]
    public void NestedFunctionGetsInstancePerCallerInstance()
    {
        var v = V("//@version=6\nindicator(\"t\")\ng() =>\n    var c = 0\n    c += 1\n    c\nf() => g()\nk1 = f()\nk2 = bar_index % 2 == 0 ? f() : 0\nplot(k2, \"k2\")", "k2", 4);
        Assert.Equal(new[] { 1.0, 0.0, 2.0, 0.0 }, v);
    }

    [Fact]
    public void TaEmaInsideUserFunctionHasStatePerWrittenCallSite()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\navg(x) => ta.ema(x, 2)\na = avg(close)\nb = avg(close * 2)\nplot(a, \"a\")\nplot(b, \"b\")",
            10, barList: PineRuntimeTestSupport.MakeBars(10, i => 10 + (i % 3)));
        var a = PineRuntimeTestSupport.Plot(runner, "a");
        var b = PineRuntimeTestSupport.Plot(runner, "b");
        Assert.True(double.IsNaN(a[0]) && double.IsNaN(b[0]));
        for (int i = 1; i < 10; i++)
            Assert.True(Math.Abs(b[i] - 2 * a[i]) < 1e-9, $"bar {i}: a={a[i]}, b={b[i]}");
    }

    [Fact]
    public void FunctionParameterHasItsOwnHistory()
    {
        var v = V("//@version=6\nindicator(\"t\")\nf(x) => x[1]\nplot(f(bar_index), \"h\")", "h", 4);
        Assert.True(double.IsNaN(v[0]));
        Assert.Equal(new[] { 0.0, 1.0, 2.0 }, v.Skip(1).ToArray());
    }

    [Fact]
    public void TupleDeclarationUnpacksFunctionReturn()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\nf() => [3, 7]\n[a, b] = f()\nplot(a, \"a\")\nplot(b, \"b\")", 2);
        Assert.Equal(new[] { 3.0, 3.0 }, PineRuntimeTestSupport.Plot(runner, "a"));
        Assert.Equal(new[] { 7.0, 7.0 }, PineRuntimeTestSupport.Plot(runner, "b"));
    }

    [Fact]
    public void APlaceholderMayRepeatInOneTuple()
    {
        // TradingView's ta library: [requestedPosVol, requestedNegVol, requestedDelta, _, _] = ...
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\nf() => [3, \"x\", 7, 9.5]\n[a, _, b, _] = f()\nplot(a, \"a\")\nplot(b, \"b\")", 2);
        Assert.Equal(new[] { 3.0, 3.0 }, PineRuntimeTestSupport.Plot(runner, "a"));
        Assert.Equal(new[] { 7.0, 7.0 }, PineRuntimeTestSupport.Plot(runner, "b"));

        var named = AccessibleTrader.Core.PineScript.Semantics.PineCompiler.Check(
            "//@version=6\nindicator(\"t\")\nf() => [3, 7]\n[a, a] = f()\nplot(a)");
        Assert.Contains(named.Diagnostics, d => d.Message.StartsWith("a is already declared on line 4"));
    }

    [Fact]
    public void IfExpressionValueAndFloatDefault()
    {
        var v = V("//@version=6\nindicator(\"t\")\nx = if bar_index % 2 == 0\n    5\nplot(x, \"x\")", "x", 3);
        Assert.Equal(new[] { 5.0, double.NaN, 5.0 }, v);
    }

    [Fact]
    public void IfExpressionBoolDefaultIsFalseInV6()
    {
        var v = V("//@version=6\nindicator(\"t\")\nb = if bar_index % 2 == 0\n    true\nplot(b ? 1 : 0, \"b\")", "b", 3);
        Assert.Equal(new[] { 1.0, 0.0, 1.0 }, v);
    }

    [Fact]
    public void IfExpressionBoolDefaultIsNaInV5()
    {
        var v = V("//@version=5\nindicator(\"t\")\nb = if bar_index % 2 == 0\n    true\nplot(na(b) ? 1 : 0, \"b\")", "b", 3);
        Assert.Equal(new[] { 0.0, 1.0, 0.0 }, v);
    }

    [Fact]
    public void IfElseIfChainGivesBranchValue()
    {
        var v = V("//@version=6\nindicator(\"t\")\nx = if bar_index == 0\n    10\nelse if bar_index == 1\n    20\nelse\n    30\nplot(x, \"x\")", "x", 3);
        Assert.Equal(new[] { 10.0, 20.0, 30.0 }, v);
    }

    [Fact]
    public void SwitchSubjectMatchUsesTolerance()
    {
        var v = V("//@version=6\nindicator(\"t\")\nz = bar_index * 0 + 0.1\nsw = switch z + 0.2\n    0.3 => 1\n    => 2\nplot(sw, \"sw\")", "sw", 2);
        Assert.Equal(new[] { 1.0, 1.0 }, v);
    }

    [Fact]
    public void SwitchWithoutDefaultGivesTypeDefault()
    {
        var v = V("//@version=6\nindicator(\"t\")\nx = switch\n    bar_index % 2 == 0 => 1.5\nplot(x, \"x\")", "x", 3);
        Assert.Equal(new[] { 1.5, double.NaN, 1.5 }, v);
    }

    [Fact]
    public void ForToCountsUpInclusively()
    {
        var v = V("//@version=6\nindicator(\"t\")\nn = 0\nfor i = 0 to 2\n    n += 1\nplot(n, \"n\")", "n", 2);
        Assert.Equal(new[] { 3.0, 3.0 }, v);
    }

    [Fact]
    public void ForToCountsDownWhenToIsBelowFrom()
    {
        var v = V("//@version=6\nindicator(\"t\")\nn = 0\nfor i = 3 to 0\n    n += 1\nplot(n, \"n\")", "n", 2);
        Assert.Equal(new[] { 4.0, 4.0 }, v);
    }

    [Fact]
    public void ForToByUsesAbsoluteStepAndFixedDirection()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\nu = 0\nfor i = 0 to 10 by 3\n    u += 1\nd = 0\nfor i = 10 to 0 by 3\n    d += 1\nplot(u, \"u\")\nplot(d, \"d\")", 1);
        Assert.Equal(new[] { 4.0 }, PineRuntimeTestSupport.Plot(runner, "u"));
        Assert.Equal(new[] { 4.0 }, PineRuntimeTestSupport.Plot(runner, "d"));
    }

    [Fact]
    public void ForToWithNaBoundDoesNotRun()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\nint nb = na\nint nf = na\nint ns = na\nc1 = 0\nfor i = 0 to nb\n    c1 += 1\nc2 = 0\nfor i = nf to 3\n    c2 += 1\nc3 = 0\nfor i = 0 to 3 by ns\n    c3 += 1\nplot(c1, \"c1\")\nplot(c2, \"c2\")\nplot(c3, \"c3\")", 1);
        Assert.Equal(new[] { 0.0 }, PineRuntimeTestSupport.Plot(runner, "c1"));
        Assert.Equal(new[] { 0.0 }, PineRuntimeTestSupport.Plot(runner, "c2"));
        Assert.Equal(new[] { 0.0 }, PineRuntimeTestSupport.Plot(runner, "c3"));
    }

    [Fact]
    public void ForToReevaluatesToBoundInV6()
    {
        var v = V("//@version=6\nindicator(\"t\")\nn = 0\nlim = 3\nfor i = 0 to lim\n    lim := 1\n    n += 1\nplot(n, \"n\")", "n", 2);
        Assert.Equal(new[] { 2.0, 2.0 }, v);
    }

    [Fact]
    public void ForToEvaluatesToBoundOnceInV5()
    {
        var v = V("//@version=5\nindicator(\"t\")\nn = 0\nlim = 3\nfor i = 0 to lim\n    lim := 1\n    n += 1\nplot(n, \"n\")", "n", 2);
        Assert.Equal(new[] { 4.0, 4.0 }, v);
    }

    [Fact]
    public void ForToValueIsLastCompletedIteration()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\nup = for i = 0 to 3\n    i * 2\ndown = for i = 3 to 0\n    i * 2 + 1\nplot(up, \"up\")\nplot(down, \"down\")", 1);
        Assert.Equal(new[] { 6.0 }, PineRuntimeTestSupport.Plot(runner, "up"));
        Assert.Equal(new[] { 1.0 }, PineRuntimeTestSupport.Plot(runner, "down"));
    }

    [Fact]
    public void ForBreakDoesNotChangeLoopValue()
    {
        var v = V("//@version=6\nindicator(\"t\")\nx = for i = 0 to 5\n    if i == 3\n        break\n    i * 10\nplot(x, \"x\")", "x", 1);
        Assert.Equal(new[] { 20.0 }, v);
    }

    [Fact]
    public void ForContinueDoesNotChangeLoopValue()
    {
        var v = V("//@version=6\nindicator(\"t\")\nx = for i = 0 to 5\n    if i == 5\n        continue\n    i * 10\nplot(x, \"x\")", "x", 1);
        Assert.Equal(new[] { 40.0 }, v);
    }

    [Fact]
    public void ForInIteratesOverCopyEvenWhenArrayChanges()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\na = array.from(1.0, 2.0, 3.0)\nn = 0\ns = 0.0\nfor x in a\n    array.push(a, 10.0)\n    array.clear(a)\n    n += 1\n    s += x\nplot(n, \"n\")\nplot(s, \"s\")", 1);
        Assert.Equal(new[] { 3.0 }, PineRuntimeTestSupport.Plot(runner, "n"));
        Assert.Equal(new[] { 6.0 }, PineRuntimeTestSupport.Plot(runner, "s"));
    }

    [Fact]
    public void ForInWithIndexTupleSeesIndexAndValue()
    {
        var v = V("//@version=6\nindicator(\"t\")\na = array.from(5, 6)\ns = 0\nfor [i, x] in a\n    s += i * 10 + x\nplot(s, \"s\")", "s", 1);
        Assert.Equal(new[] { 21.0 }, v);
    }

    [Fact]
    public void WhileValueIsLastCompletedIteration()
    {
        var v = V("//@version=6\nindicator(\"t\")\nk = 0\nr = while k < 3\n    k += 1\n    k * 100\nplot(r, \"r\")", "r", 1);
        Assert.Equal(new[] { 300.0 }, v);
    }

    [Fact]
    public void WhileBreakLeavesPriorValue()
    {
        var v = V("//@version=6\nindicator(\"t\")\nk = 0\nr = while k < 10\n    k += 1\n    if k == 2\n        break\n    k\nplot(r, \"r\")", "r", 1);
        Assert.Equal(new[] { 1.0 }, v);
    }

    [Fact]
    public void V5ConstIntDivisionTruncates()
    {
        var v = V("//@version=5\nindicator(\"t\")\nint a = 5 / 2\nint b = -7 / 2\nplot(a, \"a\")\nplot(b, \"b\")", "a", 1);
        Assert.Equal(new[] { 2.0 }, v);
        var runner = PineRuntimeTestSupport.Run("//@version=5\nindicator(\"t\")\nint b = -7 / 2\nplot(b, \"b\")", 1);
        Assert.Equal(new[] { -3.0 }, PineRuntimeTestSupport.Plot(runner, "b"));
    }

    [Fact]
    public void V5SeriesIntDivisionKeepsFraction()
    {
        var v = V("//@version=5\nindicator(\"t\")\nint b = bar_index / 2\nplot(b, \"b\")", "b", 4);
        Assert.Equal(new[] { 0.0, 0.5, 1.0, 1.5 }, v);
    }

    [Fact]
    public void V6DivisionAlwaysKeepsFraction()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\nint a = 5 / 2\nplot(a, \"a\")\nplot(-7 / 2, \"b\")", 1);
        Assert.Equal(new[] { 2.5 }, PineRuntimeTestSupport.Plot(runner, "a"));
        Assert.Equal(new[] { -3.5 }, PineRuntimeTestSupport.Plot(runner, "b"));
    }

    [Fact]
    public void DivisionByZeroAndNaPropagateToNa()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\nfloat n = na\nplot(bar_index / 0, \"z\")\nplot(n + 5, \"a\")\nplot(n * 2, \"m\")\nplot(-7 % 0, \"r\")", 2);
        AssertNa(PineRuntimeTestSupport.Plot(runner, "z").ToArray());
        AssertNa(PineRuntimeTestSupport.Plot(runner, "a").ToArray());
        AssertNa(PineRuntimeTestSupport.Plot(runner, "m").ToArray());
        AssertNa(PineRuntimeTestSupport.Plot(runner, "r").ToArray());
    }

    [Fact]
    public void V6AndIsLazy()
    {
        var v = V("//@version=6\nindicator(\"t\")\nvar log = array.new<float>()\nmark() =>\n    array.push(log, 1)\n    true\nlz = bar_index % 2 == 0 and mark()\nplot(array.size(log), \"n\")", "n", 4);
        Assert.Equal(new[] { 1.0, 1.0, 2.0, 2.0 }, v);
    }

    [Fact]
    public void V5AndEvaluatesBothSides()
    {
        var v = V("//@version=5\nindicator(\"t\")\nvar log = array.new<float>()\nmark() =>\n    array.push(log, 1)\n    true\nlz = bar_index % 2 == 0 and mark()\nplot(array.size(log), \"n\")", "n", 4);
        Assert.Equal(new[] { 1.0, 2.0, 3.0, 4.0 }, v);
    }

    [Fact]
    public void V6OrIsLazy()
    {
        var v = V("//@version=6\nindicator(\"t\")\nvar log = array.new<float>()\nmark() =>\n    array.push(log, 1)\n    true\nlz = bar_index % 2 == 0 or mark()\nplot(array.size(log), \"n\")", "n", 4);
        Assert.Equal(new[] { 0.0, 1.0, 1.0, 2.0 }, v);
    }

    [Fact]
    public void V5OrEvaluatesBothSides()
    {
        var v = V("//@version=5\nindicator(\"t\")\nvar log = array.new<float>()\nmark() =>\n    array.push(log, 1)\n    true\nlz = bar_index % 2 == 0 or mark()\nplot(array.size(log), \"n\")", "n", 4);
        Assert.Equal(new[] { 1.0, 2.0, 3.0, 4.0 }, v);
    }

    [Fact]
    public void V5BoolNaBehavesAsFalseButNotNaIsTrue()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=5\nindicator(\"t\")\nbool bn = na\nplot(bn ? 1 : 0, \"t\")\nplot((not bn) ? 1 : 0, \"n\")\nplot((bn or true) ? 1 : 0, \"o\")\nplot((bn and true) ? 1 : 0, \"a\")", 1);
        Assert.Equal(new[] { 0.0 }, PineRuntimeTestSupport.Plot(runner, "t"));
        Assert.Equal(new[] { 1.0 }, PineRuntimeTestSupport.Plot(runner, "n"));
        Assert.Equal(new[] { 1.0 }, PineRuntimeTestSupport.Plot(runner, "o"));
        Assert.Equal(new[] { 0.0 }, PineRuntimeTestSupport.Plot(runner, "a"));
    }

    [Fact]
    public void V5NumbersAsConditionsUseZeroAndNaAsFalse()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=5\nindicator(\"t\")\nplot(2 ? 1 : 0, \"t\")\nplot(0 ? 1 : 0, \"f\")\nplot(na ? 1 : 0, \"n\")", 1);
        Assert.Equal(new[] { 1.0 }, PineRuntimeTestSupport.Plot(runner, "t"));
        Assert.Equal(new[] { 0.0 }, PineRuntimeTestSupport.Plot(runner, "f"));
        Assert.Equal(new[] { 0.0 }, PineRuntimeTestSupport.Plot(runner, "n"));
    }

    [Fact]
    public void BoolHistoryBeforeFirstBarDefaultsPerVersion()
    {
        var runner6 = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\nbool t = bar_index > -1\nplot(t[1] ? 1 : 0, \"t6\")", 2);
        Assert.Equal(new[] { 0.0, 1.0 }, PineRuntimeTestSupport.Plot(runner6, "t6"));
        var runner5 = PineRuntimeTestSupport.Run(
            "//@version=5\nindicator(\"t\")\nbool t = bar_index > -1\nplot(na(t[1]) ? 1 : 0, \"t5\")", 2);
        Assert.Equal(new[] { 1.0, 0.0 }, PineRuntimeTestSupport.Plot(runner5, "t5"));
    }

    [Fact]
    public void NaComparisonsAreFalseIncludingNotEqual()
    {
        var v = V("//@version=6\nindicator(\"t\")\nfloat n = na\nplot(n != n ? 1 : 0, \"ne\")\nplot(n == n ? 1 : 0, \"eq\")\nplot(n < 5 ? 1 : 0, \"lt\")", "ne", 2);
        Assert.Equal(new[] { 0.0, 0.0 }, v);
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\nfloat n = na\nplot(n == n ? 1 : 0, \"eq\")\nplot(n < 5 ? 1 : 0, \"lt\")", 2);
        Assert.Equal(new[] { 0.0, 0.0 }, PineRuntimeTestSupport.Plot(runner, "eq"));
        Assert.Equal(new[] { 0.0, 0.0 }, PineRuntimeTestSupport.Plot(runner, "lt"));
    }

    [Fact]
    public void TypeNewUsesFieldDefaultsWhenArgumentsOmitted()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\ntype P\n    float v = 0\n    int n = 2\np = P.new()\nplot(p.v, \"v\")\nplot(p.n, \"n\")", 1);
        Assert.Equal(new[] { 0.0 }, PineRuntimeTestSupport.Plot(runner, "v"));
        Assert.Equal(new[] { 2.0 }, PineRuntimeTestSupport.Plot(runner, "n"));
    }

    [Fact]
    public void TypeNewAcceptsNamedFieldArguments()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\ntype P\n    float a = 1\n    float b = 2\np = P.new(b = 5)\nplot(p.a, \"a\")\nplot(p.b, \"b\")", 1);
        Assert.Equal(new[] { 1.0 }, PineRuntimeTestSupport.Plot(runner, "a"));
        Assert.Equal(new[] { 5.0 }, PineRuntimeTestSupport.Plot(runner, "b"));
    }

    [Fact]
    public void UserTypesHaveReferenceSemantics()
    {
        var v = V("//@version=6\nindicator(\"t\")\ntype P\n    float v = 0\np1 = P.new()\np2 = p1\np2.v := 5\nplot(p1.v, \"v\")", "v", 1);
        Assert.Equal(new[] { 5.0 }, v);
    }

    [Fact]
    public void TypeCopyIsShallowForFieldsAndSharesArrayContents()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\ntype P\n    float v = 0\n    array<float> a\np1 = P.new(7, array.from(1.0, 2.0))\np2 = P.copy(p1)\np2.v := 9\narray.push(p2.a, 3.0)\nplot(p1.v, \"v1\")\nplot(p2.v, \"v2\")\nplot(array.size(p1.a), \"n\")", 1);
        Assert.Equal(new[] { 7.0 }, PineRuntimeTestSupport.Plot(runner, "v1"));
        Assert.Equal(new[] { 9.0 }, PineRuntimeTestSupport.Plot(runner, "v2"));
        Assert.Equal(new[] { 3.0 }, PineRuntimeTestSupport.Plot(runner, "n"));
    }

    [Fact]
    public void ArrayNewGenericCreatesRequestedSizeFilledWithNa()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\na = array.new<float>(3)\nplot(array.size(a), \"s\")\nplot(na(array.get(a, 0)) ? 1 : 0, \"n\")", 1);
        Assert.Equal(new[] { 3.0 }, PineRuntimeTestSupport.Plot(runner, "s"));
        Assert.Equal(new[] { 1.0 }, PineRuntimeTestSupport.Plot(runner, "n"));
    }

    [Fact]
    public void ArrayNewBoolFillsWithFalse()
    {
        var v = V("//@version=6\nindicator(\"t\")\na = array.new<bool>(2)\nplot(array.get(a, 0) ? 1 : 0, \"v\")", "v", 1);
        Assert.Equal(new[] { 0.0 }, v);
    }

    [Fact]
    public void ArrayFunctionsWorkAsFunctionsAndMethods()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\na = array.new_int()\narray.push(a, 3)\na.push(1)\na.unshift(2)\nplot(array.size(a), \"s\")\nplot(array.first(a), \"f\")\nplot(a.last(), \"l\")\na.insert(1, 9)\nplot(array.get(a, 1), \"i\")\nplot(a.remove(0), \"r\")\nplot(array.size(a), \"s2\")", 1);
        Assert.Equal(new[] { 3.0 }, PineRuntimeTestSupport.Plot(runner, "s"));
        Assert.Equal(new[] { 2.0 }, PineRuntimeTestSupport.Plot(runner, "f"));
        Assert.Equal(new[] { 1.0 }, PineRuntimeTestSupport.Plot(runner, "l"));
        Assert.Equal(new[] { 9.0 }, PineRuntimeTestSupport.Plot(runner, "i"));
        Assert.Equal(new[] { 2.0 }, PineRuntimeTestSupport.Plot(runner, "r"));
        Assert.Equal(new[] { 3.0 }, PineRuntimeTestSupport.Plot(runner, "s2"));
    }

    [Fact]
    public void ArrayPopShiftClearReturnExpectedValues()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\na = array.from(10, 20, 30)\nx = array.pop(a)\ny = array.shift(a)\nz = array.size(a)\narray.clear(a)\nplot(x, \"x\")\nplot(y, \"y\")\nplot(z, \"z\")\nplot(array.size(a), \"c\")", 1);
        Assert.Equal(new[] { 30.0 }, PineRuntimeTestSupport.Plot(runner, "x"));
        Assert.Equal(new[] { 10.0 }, PineRuntimeTestSupport.Plot(runner, "y"));
        Assert.Equal(new[] { 1.0 }, PineRuntimeTestSupport.Plot(runner, "z"));
        Assert.Equal(new[] { 0.0 }, PineRuntimeTestSupport.Plot(runner, "c"));
    }

    [Fact]
    public void ArrayNegativeIndexCountsFromEndInV6()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\na = array.from(1.0, 2.0, 3.0)\nplot(array.get(a, -1), \"v\")\narray.set(a, -2, 9.0)\nplot(array.get(a, 1), \"w\")", 1);
        Assert.Equal(new[] { 3.0 }, PineRuntimeTestSupport.Plot(runner, "v"));
        Assert.Equal(new[] { 9.0 }, PineRuntimeTestSupport.Plot(runner, "w"));
    }

    [Fact]
    public void ArrayNegativeIndexIsRuntimeErrorInV5()
    {
        var script = "//@version=5\nindicator(\"t\")\na = array.from(1.0, 2.0)\nx = array.get(a, -1)\nplot(x, \"x\")";
        var runner = PineRuntimeTestSupport.Run(script, 1);
        Assert.NotNull(runner.Error);
        Assert.Equal(PineErrorCodes.ArrayIndexOutOfRange, runner.Error!.Code);
    }

    [Fact]
    public void ArrayIndexOutOfRangeIsRuntimeError()
    {
        var script = "//@version=6\nindicator(\"t\")\na = array.from(1.0)\nx = array.get(a, 5)\nplot(x, \"x\")";
        var runner = PineRuntimeTestSupport.Run(script, 1);
        Assert.NotNull(runner.Error);
        Assert.Equal(PineErrorCodes.ArrayIndexOutOfRange, runner.Error!.Code);
    }

    [Fact]
    public void StringNaJoinsAsEmptyAndComparesAsEmpty()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\nstring s = na\nplot(s + \"b\" == \"b\" ? 1 : 0, \"j\")\nplot(na(s) ? 1 : 0, \"n\")\nplot(str.length(s), \"l\")\nplot(s == \"\" ? 1 : 0, \"e\")", 1);
        Assert.Equal(new[] { 1.0 }, PineRuntimeTestSupport.Plot(runner, "j"));
        Assert.Equal(new[] { 1.0 }, PineRuntimeTestSupport.Plot(runner, "n"));
        Assert.Equal(new[] { 0.0 }, PineRuntimeTestSupport.Plot(runner, "l"));
        Assert.Equal(new[] { 1.0 }, PineRuntimeTestSupport.Plot(runner, "e"));
    }

    [Fact]
    public void MathFunctionsComputeExpectedValues()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\nplot(math.abs(-2.5), \"a\")\nplot(math.floor(2.7), \"f\")\nplot(math.ceil(2.1), \"c\")\nplot(math.sqrt(9), \"s\")\nplot(math.pow(2, 3), \"p\")\nplot(math.sign(-4), \"g\")\nplot(math.log(1), \"l\")\nplot(math.round(2.4), \"r\")\nplot(math.max(na, 1), \"m\")", 1);
        Assert.Equal(new[] { 2.5 }, PineRuntimeTestSupport.Plot(runner, "a"));
        Assert.Equal(new[] { 2.0 }, PineRuntimeTestSupport.Plot(runner, "f"));
        Assert.Equal(new[] { 3.0 }, PineRuntimeTestSupport.Plot(runner, "c"));
        Assert.Equal(new[] { 3.0 }, PineRuntimeTestSupport.Plot(runner, "s"));
        Assert.Equal(new[] { 8.0 }, PineRuntimeTestSupport.Plot(runner, "p"));
        Assert.Equal(new[] { -1.0 }, PineRuntimeTestSupport.Plot(runner, "g"));
        Assert.Equal(new[] { 0.0 }, PineRuntimeTestSupport.Plot(runner, "l"));
        Assert.Equal(new[] { 2.0 }, PineRuntimeTestSupport.Plot(runner, "r"));
        Assert.Equal(new[] { double.NaN }, PineRuntimeTestSupport.Plot(runner, "m"));
    }

    [Fact]
    public void StrTostringHandlesNumbersAndStrings()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\nplot(str.tostring(2.5) == \"2.5\" ? 1 : 0, \"a\")\nplot(str.tostring(\"hi\") == \"hi\" ? 1 : 0, \"b\")", 1);
        Assert.Equal(new[] { 1.0 }, PineRuntimeTestSupport.Plot(runner, "a"));
        Assert.Equal(new[] { 1.0 }, PineRuntimeTestSupport.Plot(runner, "b"));
    }

    [Fact]
    public void InputsUseDefaultAndRespectTitleOverride()
    {
        string script = "//@version=6\nindicator(\"t\")\nn = input.int(5, \"n\")\nplot(n, \"n\")";
        Assert.Equal(new[] { 5.0 }, V(script, "n", 1));
        var overridden = V(script, "n", 1, new PineRuntimeOptions
        {
            InputOverrides = new Dictionary<string, object?> { ["n"] = 9 },
        });
        Assert.Equal(new[] { 9.0 }, overridden);
    }

    [Fact]
    public void TimeframeValuesReadOptions()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\nplot(timeframe.multiplier, \"m\")\nplot(timeframe.period == \"240\" ? 1 : 0, \"p\")", 1, new PineRuntimeOptions
            {
                TimeframeMultiplier = 240,
                TimeframePeriod = "240",
            });
        Assert.Equal(new[] { 240.0 }, PineRuntimeTestSupport.Plot(runner, "m"));
        Assert.Equal(new[] { 1.0 }, PineRuntimeTestSupport.Plot(runner, "p"));
    }

    [Fact]
    public void BuiltInBarSeriesReadCurrentBar()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\nplot(open, \"o\")\nplot(high, \"h\")\nplot(low, \"l\")\nplot(close, \"c\")\nplot(volume, \"v\")\nplot(hl2, \"hl2\")\nplot(hlc3, \"hlc3\")\nplot(ohlc4, \"ohlc4\")\nplot(hlcc4, \"hlcc4\")\nplot(bar_index, \"i\")\nplot(time, \"t\")", 1,
            barList: new[]
            {
                new PineBar(1_700_000_000_000, 100, 102, 99, 101, 1000),
            });
        Assert.Equal(new[] { 100.0 }, PineRuntimeTestSupport.Plot(runner, "o"));
        Assert.Equal(new[] { 102.0 }, PineRuntimeTestSupport.Plot(runner, "h"));
        Assert.Equal(new[] { 99.0 }, PineRuntimeTestSupport.Plot(runner, "l"));
        Assert.Equal(new[] { 101.0 }, PineRuntimeTestSupport.Plot(runner, "c"));
        Assert.Equal(new[] { 1000.0 }, PineRuntimeTestSupport.Plot(runner, "v"));
        Assert.Equal(new[] { 100.5 }, PineRuntimeTestSupport.Plot(runner, "hl2"));
        Assert.True(Math.Abs(PineRuntimeTestSupport.Plot(runner, "hlc3")[0] - (102.0 + 99.0 + 101.0) / 3) < 1e-9);
        Assert.Equal(new[] { 100.5 }, PineRuntimeTestSupport.Plot(runner, "ohlc4"));
        Assert.Equal(new[] { 100.75 }, PineRuntimeTestSupport.Plot(runner, "hlcc4"));
        Assert.Equal(new[] { 0.0 }, PineRuntimeTestSupport.Plot(runner, "i"));
        Assert.Equal(new[] { 1_700_000_000_000.0 }, PineRuntimeTestSupport.Plot(runner, "t"));
    }

    [Fact]
    public void BarSeriesHistoryReadsEarlierBars()
    {
        var bars = PineRuntimeTestSupport.MakeBars(3, i => 10 + i);
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\nplot(close[1], \"c1\")\nplot(bar_index, \"i\")", 3, barList: bars);
        var c1 = PineRuntimeTestSupport.Plot(runner, "c1");
        Assert.True(double.IsNaN(c1[0]));
        Assert.Equal(new[] { 10.0, 11.0 }, c1.Skip(1).ToArray());
    }

    [Fact]
    public void BarstateFlagsOnHistoryBars()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\nplot(barstate.isfirst ? 1 : 0, \"first\")\nplot(barstate.islast ? 1 : 0, \"last\")\nplot(barstate.ishistory ? 1 : 0, \"hist\")\nplot(barstate.isnew ? 1 : 0, \"new\")\nplot(barstate.isconfirmed ? 1 : 0, \"conf\")\nplot(barstate.islastconfirmedhistory ? 1 : 0, \"lch\")", 3);
        Assert.Equal(new[] { 1.0, 0.0, 0.0 }, PineRuntimeTestSupport.Plot(runner, "first"));
        Assert.Equal(new[] { 0.0, 0.0, 1.0 }, PineRuntimeTestSupport.Plot(runner, "last"));
        Assert.Equal(new[] { 1.0, 1.0, 1.0 }, PineRuntimeTestSupport.Plot(runner, "hist"));
        Assert.Equal(new[] { 1.0, 1.0, 1.0 }, PineRuntimeTestSupport.Plot(runner, "new"));
        Assert.Equal(new[] { 1.0, 1.0, 1.0 }, PineRuntimeTestSupport.Plot(runner, "conf"));
        Assert.Equal(new[] { 0.0, 0.0, 1.0 }, PineRuntimeTestSupport.Plot(runner, "lch"));
    }

    [Fact]
    public void BarstateFlagsOnFormingUpdatesAndClose()
    {
        var runner = PineRuntimeTestSupport.CreateRunner(
            "//@version=6\nindicator(\"t\")\nplot(barstate.islast ? 1 : 0, \"last\")\nplot(barstate.ishistory ? 1 : 0, \"hist\")\nplot(barstate.isrealtime ? 1 : 0, \"rt\")\nplot(barstate.isnew ? 1 : 0, \"new\")\nplot(barstate.isconfirmed ? 1 : 0, \"conf\")\nplot(barstate.islastconfirmedhistory ? 1 : 0, \"lch\")");
        var bars = PineRuntimeTestSupport.MakeBars(3);
        runner.RunHistory(bars.Take(2).ToList());
        runner.UpdateForming(bars[2]);
        Assert.Equal(new[] { 0.0, 1.0, 1.0 }, PineRuntimeTestSupport.Plot(runner, "last"));
        Assert.Equal(new[] { 1.0, 1.0, 0.0 }, PineRuntimeTestSupport.Plot(runner, "hist"));
        Assert.Equal(new[] { 0.0, 0.0, 1.0 }, PineRuntimeTestSupport.Plot(runner, "rt"));
        Assert.Equal(new[] { 1.0, 1.0, 1.0 }, PineRuntimeTestSupport.Plot(runner, "new"));
        Assert.Equal(new[] { 1.0, 1.0, 0.0 }, PineRuntimeTestSupport.Plot(runner, "conf"));
        Assert.Equal(new[] { 0.0, 1.0, 0.0 }, PineRuntimeTestSupport.Plot(runner, "lch"));
        runner.UpdateForming(new PineBar(bars[2].Time, 200, 201, 199, 200, 5));
        Assert.Equal(new[] { 1.0, 1.0, 0.0 }, PineRuntimeTestSupport.Plot(runner, "new"));
        runner.CloseBar(new PineBar(bars[2].Time, 300, 301, 299, 300, 5));
        Assert.Equal(new[] { 1.0, 1.0, 0.0 }, PineRuntimeTestSupport.Plot(runner, "new"));
        Assert.Equal(new[] { 1.0, 1.0, 1.0 }, PineRuntimeTestSupport.Plot(runner, "conf"));
        Assert.Equal(new[] { 0.0, 1.0, 0.0 }, PineRuntimeTestSupport.Plot(runner, "lch"));
    }

    [Fact]
    public void FormingUpdateOverwritesLastPlotValue()
    {
        var runner = PineRuntimeTestSupport.CreateRunner("//@version=6\nindicator(\"t\")\nplot(close, \"c\")");
        var bars = PineRuntimeTestSupport.MakeBars(3);
        runner.RunHistory(bars.Take(2).ToList());
        runner.UpdateForming(new PineBar(bars[2].Time, 200, 201, 199, 200, 5));
        Assert.Equal(new[] { 100.0, 101.0, 200.0 }, PineRuntimeTestSupport.Plot(runner, "c"));
        runner.UpdateForming(new PineBar(bars[2].Time, 201, 202, 200, 201, 5));
        Assert.Equal(new[] { 100.0, 101.0, 201.0 }, PineRuntimeTestSupport.Plot(runner, "c"));
        runner.CloseBar(new PineBar(bars[2].Time, 202, 203, 201, 202, 5));
        Assert.Equal(new[] { 100.0, 101.0, 202.0 }, PineRuntimeTestSupport.Plot(runner, "c"));
    }

    [Fact]
    public void FixnanKeepsLastNonNaValue()
    {
        var v = V("//@version=6\nindicator(\"t\")\nx = fixnan(bar_index % 2 == 0 ? na : bar_index * 10)\nplot(x, \"x\")", "x", 4);
        Assert.True(double.IsNaN(v[0]));
        Assert.Equal(new[] { 10.0, 10.0, 30.0 }, v.Skip(1).ToArray());
    }

    [Fact]
    public void NzUsesReplacementOrDefault()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\nint n = na\nplot(nz(bar_index == 0 ? na : bar_index, 7), \"a\")\nplot(nz(n), \"b\")", 2);
        Assert.Equal(new[] { 7.0, 1.0 }, PineRuntimeTestSupport.Plot(runner, "a"));
        Assert.Equal(new[] { 0.0, 0.0 }, PineRuntimeTestSupport.Plot(runner, "b"));
    }

    [Fact]
    public void TaChangeUsesDefaultAndExplicitLength()
    {
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\nplot(ta.change(bar_index), \"a\")\nplot(ta.change(bar_index, 2), \"b\")", 4);
        var a = PineRuntimeTestSupport.Plot(runner, "a");
        Assert.True(double.IsNaN(a[0]));
        Assert.Equal(new[] { 1.0, 1.0, 1.0 }, a.Skip(1).ToArray());
        var b = PineRuntimeTestSupport.Plot(runner, "b");
        Assert.True(double.IsNaN(b[0]) && double.IsNaN(b[1]));
        Assert.Equal(new[] { 2.0, 2.0 }, b.Skip(2).ToArray());
    }

    [Fact]
    public void TaHighestAndLowestOverWindow()
    {
        var bars = PineRuntimeTestSupport.MakeBars(4, i => new[] { 100, 105, 102, 110 }[i]);
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\nplot(ta.highest(close, 2), \"h\")\nplot(ta.lowest(close, 2), \"l\")", 4, barList: bars);
        var h = PineRuntimeTestSupport.Plot(runner, "h");
        Assert.True(double.IsNaN(h[0]));
        Assert.Equal(new[] { 105.0, 105.0, 110.0 }, h.Skip(1).ToArray());
        var l = PineRuntimeTestSupport.Plot(runner, "l");
        Assert.True(double.IsNaN(l[0]));
        Assert.Equal(new[] { 100.0, 102.0, 102.0 }, l.Skip(1).ToArray());
    }

    [Fact]
    public void TaCrossoverAndCrossunderUsePreviousBar()
    {
        var bars = PineRuntimeTestSupport.MakeBars(4, i => new[] { 100, 104, 102, 106 }[i]);
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\nplot(ta.crossover(close, 103) ? 1 : 0, \"up\")\nplot(ta.crossunder(close, 103) ? 1 : 0, \"down\")", 4, barList: bars);
        Assert.Equal(new[] { 0.0, 1.0, 0.0, 1.0 }, PineRuntimeTestSupport.Plot(runner, "up"));
        Assert.Equal(new[] { 0.0, 0.0, 1.0, 0.0 }, PineRuntimeTestSupport.Plot(runner, "down"));
    }

    [Fact]
    public void MovingAveragesMatchHandWorkedValues()
    {
        var bars = PineRuntimeTestSupport.MakeBars(3, i => new[] { 1, 2, 3 }[i]);
        var runner = PineRuntimeTestSupport.Run(
            "//@version=6\nindicator(\"t\")\nplot(ta.sma(close, 2), \"sma\")\nplot(ta.rma(close, 2), \"rma\")\nplot(ta.ema(close, 2), \"ema\")", 3, barList: bars);
        var sma = PineRuntimeTestSupport.Plot(runner, "sma");
        Assert.True(double.IsNaN(sma[0]));
        Assert.Equal(new[] { 1.5, 2.5 }, sma.Skip(1).ToArray());
        var rma = PineRuntimeTestSupport.Plot(runner, "rma");
        Assert.True(double.IsNaN(rma[0]));
        Assert.Equal(new[] { 1.5, 2.25 }, rma.Skip(1).ToArray());
        var ema = PineRuntimeTestSupport.Plot(runner, "ema");
        Assert.True(double.IsNaN(ema[0]));
        Assert.Equal(new[] { 1.5, 2.5 }, ema.Skip(1).ToArray());
    }
}
