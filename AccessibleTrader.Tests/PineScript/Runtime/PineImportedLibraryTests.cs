using AccessibleTrader.Core.PineScript.Syntax;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.PineScript.Semantics;
using Xunit;

namespace AccessibleTrader.Tests;

/// <summary>Phase 8: a script imports a library from the user's library list, keyed by author,
/// name and version as the import spells them, and runs what the library exports.</summary>
public class PineImportedLibraryTests
{
    private const string MathLib = """
        //@version=6
        // @description Small helpers.
        library("MathLib")
        k = 3
        export triple(float x) => x * k
        export smooth(float x) => ta.sma(x, 2)
        export counter() =>
            var int n = 0
            n += 1
            n
        export type Pair
            float a = 1
            float b
        export enum Side
            buy = "Buy side"
            sell = "Sell side"
        export method twice(float x) => x * 2
        half(float x) => x / 2
        type Hidden
            float v
        plot(close, "library's own plot")
        """;

    private static PineLibrarySourceMap Libraries(params (string User, string Name, int Version, string Source)[] items)
    {
        var map = new PineLibrarySourceMap();
        foreach (var item in items) map.Add(item.User, item.Name, item.Version, item.Source);
        return map;
    }

    private static PineLibrarySourceMap Standard() => Libraries(("cody", "MathLib", 1, MathLib));

    private static PineRunner Run(string source, IPineLibrarySource libraries, int bars = 4)
    {
        var bound = PineCompiler.Check(source, libraries);
        Assert.True(bound.Diagnostics.Count == 0,
            "bind: " + string.Join(" | ", bound.Diagnostics.Select(d => $"line {d.Span.Line} {d.Code} {d.Message}")));
        var runner = PineRunner.Create(bound, new PineRuntimeOptions());
        Assert.True(runner.Unsupported.Count == 0, "unsupported: " + string.Join(", ", runner.Unsupported.Select(u => u.Message)));
        runner.RunHistory(PineRuntimeTestSupport.MakeBars(bars));
        return runner;
    }

    private static PineDiagnostic OneDiagnostic(string source, IPineLibrarySource? libraries)
    {
        var bound = PineCompiler.Check(source, libraries);
        return Assert.Single(bound.Diagnostics);
    }

    [Fact]
    public void An_exported_function_runs_with_the_librarys_own_globals()
    {
        // The script's own k must not reach the library's function, and the library's plot never runs.
        string source = "//@version=6\nindicator(\"t\")\nimport cody/MathLib/1 as M\nk = 100\nplot(M.triple(close) + k, \"x\")";
        var runner = Run(source, Standard());
        Assert.Equal(new[] { "x" }, runner.Plots.Select(p => p.Title).ToArray());
        Assert.Equal(new[] { 400.0, 403, 406, 409 }, PineRuntimeTestSupport.Plot(runner, "x"));
    }

    [Fact]
    public void The_alias_defaults_to_the_library_name_and_authors_match_without_case()
    {
        string source = "//@version=6\nindicator(\"t\")\nimport CODY/MathLib/1\nplot(MathLib.triple(close), \"x\")";
        var runner = Run(source, Standard(), bars: 2);
        Assert.Equal(new[] { 300.0, 303 }, PineRuntimeTestSupport.Plot(runner, "x"));
    }

    [Fact]
    public void Each_call_of_a_library_function_keeps_its_own_history_and_var_state()
    {
        string source = "//@version=6\nindicator(\"t\")\nimport cody/MathLib/1 as M\n" +
            "plot(M.smooth(close), \"a\")\nplot(M.smooth(close * 10), \"b\")\nplot(M.counter() + M.counter(), \"c\")";
        var runner = Run(source, Standard());
        var a = PineRuntimeTestSupport.Plot(runner, "a");
        Assert.True(double.IsNaN(a[0]));
        Assert.Equal(new[] { 100.5, 101.5, 102.5 }, a.Skip(1).ToArray());
        Assert.Equal(new[] { 1005.0, 1015, 1025 }, PineRuntimeTestSupport.Plot(runner, "b").Skip(1).ToArray());
        Assert.Equal(new[] { 2.0, 4, 6, 8 }, PineRuntimeTestSupport.Plot(runner, "c"));
    }

    [Fact]
    public void Exported_types_enums_and_methods_work_beside_the_scripts_own_of_the_same_name()
    {
        string source = """
            //@version=6
            indicator("t")
            import cody/MathLib/1 as M
            type Pair
                float a = 50
            enum Side
                buy
            M.Pair p = M.Pair.new(b = close)
            Pair q = Pair.new()
            M.Side s = M.Side.sell
            plot(p.a + p.b + q.a, "pair")
            plot(s == M.Side.sell ? 1 : 0, "enum")
            plot(close.twice(), "method")
            """;
        var runner = Run(source, Standard(), bars: 2);
        Assert.Equal(new[] { 151.0, 152 }, PineRuntimeTestSupport.Plot(runner, "pair"));
        Assert.Equal(new[] { 1.0, 1 }, PineRuntimeTestSupport.Plot(runner, "enum"));
        Assert.Equal(new[] { 200.0, 202 }, PineRuntimeTestSupport.Plot(runner, "method"));
    }

    [Fact]
    public void A_library_can_import_a_library()
    {
        string outer = "//@version=6\nlibrary(\"Outer\")\nimport cody/MathLib/1 as M\nexport sixfold(float x) => M.triple(x) * 2";
        var libraries = Libraries(("cody", "MathLib", 1, MathLib), ("cody", "Outer", 2, outer));
        string source = "//@version=6\nindicator(\"t\")\nimport cody/Outer/2 as O\nplot(O.sixfold(close), \"x\")";
        Assert.Equal(new[] { 600.0, 606 }, PineRuntimeTestSupport.Plot(Run(source, libraries, bars: 2), "x"));
    }

    [Fact]
    public void A_missing_library_is_named_at_the_import_and_does_not_run()
    {
        string source = "//@version=6\nindicator(\"t\")\nimport cody/Nowhere/4 as N\nplot(N.f(close), \"x\")";
        var d = OneDiagnostic(source, Standard());
        Assert.Equal(PineDiagnosticCodes.LibraryNotFound, d.Code);
        Assert.Equal("The library cody/Nowhere version 4 is not in your library list.", d.Message);
        Assert.Equal(3, d.Span.Line);
        // A wrong version is a different library.
        Assert.Equal(PineDiagnosticCodes.LibraryNotFound,
            OneDiagnostic("//@version=6\nindicator(\"t\")\nimport cody/MathLib/2 as M\nplot(M.triple(close))", Standard()).Code);
        // With no library list at all, the same words.
        Assert.Equal(d.Message, OneDiagnostic(source, null).Message);
    }

    [Theory]
    [InlineData("plot(M.nothing(close))", "The library M has no exported function called nothing.")]
    [InlineData("plot(M.k)", "The library M has no export called k.")]
    [InlineData("plot(M.triple)", "M.triple is a function. Call it with round brackets after the name.")]
    [InlineData("plot(M(close))", "M is the name of an imported library, not a function. Call one of its functions with a dot, for example M.name().")]
    [InlineData("x = M\nplot(close)", "M is the name of an imported library, not a value. Use one of its exports with a dot, for example M.name().")]
    [InlineData("M.Nope v = na\nplot(close)", "The library M has no exported type called Nope.")]
    [InlineData("plot(M.half(close))", "The library M has no exported function called half.")]
    [InlineData("M.Hidden v = na\nplot(close)", "The library M has no exported type called Hidden.")]
    public void Only_what_a_library_exports_can_be_reached(string line, string message)
    {
        string source = "//@version=6\nindicator(\"t\")\nimport cody/MathLib/1 as M\n" + line;
        var d = PineCompiler.Check(source, Standard()).Diagnostics.First();
        Assert.StartsWith(message, d.Message);
        Assert.Equal(4, d.Span.Line);
    }

    [Fact]
    public void A_library_that_does_not_check_is_reported_at_the_import_with_its_line()
    {
        string broken = "//@version=6\nlibrary(\"Broken\")\nexport f(float x) => x + nope";
        var d = OneDiagnostic("//@version=6\nindicator(\"t\")\nimport cody/Broken/1 as B\nplot(B.f(close))",
            Libraries(("cody", "Broken", 1, broken)));
        Assert.Equal(PineDiagnosticCodes.LibraryProblem, d.Code);
        Assert.StartsWith("The library cody/Broken version 1 has a problem on its line 3: ", d.Message);
        Assert.Contains("nope", d.Message);
        Assert.Equal(3, d.Span.Line);
    }

    [Theory]
    [InlineData("//@version=6\nindicator(\"NotLib\")\nplot(close)", "is not a library: its script does not declare library(...).")]
    [InlineData("//@version=5\nlibrary(\"Old\")\nexport f(float x) => x", "is written in Pine Script version 5 and this script in version 6.")]
    public void Only_a_library_of_the_same_version_can_be_imported(string library, string ending)
    {
        var d = OneDiagnostic("//@version=6\nindicator(\"t\")\nimport cody/L/1 as L\nplot(close)",
            Libraries(("cody", "L", 1, library)));
        Assert.Equal(PineDiagnosticCodes.LibraryProblem, d.Code);
        Assert.Contains(ending, d.Message);
    }

    [Fact]
    public void A_library_imported_twice_or_importing_itself_is_refused()
    {
        var twice = PineCompiler.Check(
            "//@version=6\nindicator(\"t\")\nimport cody/MathLib/1 as A\nimport cody/MathLib/1 as B\nplot(A.triple(close))", Standard());
        var d = Assert.Single(twice.Diagnostics);
        Assert.Equal("The library cody/MathLib version 1 is imported twice. Import it once and use one name for it.", d.Message);
        Assert.Equal(4, d.Span.Line);

        string loop = "//@version=6\nlibrary(\"Loop\")\nimport cody/Loop/1 as L\nexport f(float x) => x";
        var cycle = OneDiagnostic("//@version=6\nindicator(\"t\")\nimport cody/Loop/1 as L\nplot(L.f(close))",
            Libraries(("cody", "Loop", 1, loop)));
        Assert.Contains("imports itself through other libraries", cycle.Message);
    }

    [Theory]
    [InlineData("library(\"L\")\nf(float x) => x", "A library needs at least one exported function or type.")]
    [InlineData("library(\"L\")\nexport f(x) => x", "The exported function f must give its parameter x a type, for example float x.")]
    [InlineData("library(\"L\")\nvar g = 0.0\ng := 1\nexport f(float x) => x + g", "A library's functions and types cannot use the global variable g, because it is changed with :=.")]
    [InlineData("library(\"L\")\ng = input.int(2)\nexport f(float x) => x + g", "A library's functions and types cannot use the global variable g, because it comes from an input.")]
    [InlineData("library(\"L\")\ng = array.new<float>()\nexport f(float x) => x + g.size()", "A library's functions and types cannot use the global variable g, because it is a collection.")]
    public void A_library_breaking_TradingViews_rules_says_which(string body, string message)
    {
        var bound = PineCompiler.Check("//@version=6\n" + body);
        Assert.Contains(bound.Diagnostics, d => d.Code == PineDiagnosticCodes.LibraryRule && d.Message == message);
    }

    [Fact]
    public void A_library_global_that_never_changes_is_allowed()
    {
        var bound = PineCompiler.Check("//@version=6\nlibrary(\"L\")\nbase = 2.0\nfactor = base * 2\nexport f(float x) => x * factor");
        Assert.Empty(bound.Diagnostics);
    }

    [Fact]
    public void Something_a_library_uses_that_the_terminal_lacks_is_refused_at_the_import()
    {
        string lib = "//@version=6\nlibrary(\"Fin\")\nexport plain(float x) => x\nexport revenue() => request.financial(syminfo.tickerid, \"TOTAL_REVENUE\", \"FY\")";
        var libraries = Libraries(("cody", "Fin", 1, lib));
        var bound = PineCompiler.Check("//@version=6\nindicator(\"t\")\nimport cody/Fin/1 as F\nplot(F.revenue())", libraries);
        Assert.Empty(bound.Diagnostics);
        var refused = Assert.Single(PineRunner.Create(bound, new PineRuntimeOptions()).Unsupported);
        Assert.Equal("request.financial is not available in the terminal yet. The library cody/Fin version 1 uses it on its line 4.",
            refused.Message);
        Assert.Equal(3, refused.Span.Line);

        // A function the script never calls does not stop it.
        Run("//@version=6\nindicator(\"t\")\nimport cody/Fin/1 as F\nplot(F.plain(close), \"x\")", libraries);
    }
    [Fact]
    public void What_a_library_runs_counts_among_the_names_a_script_uses_but_not_its_own_plots()
    {
        // The host reads these to say a script calls alert() or looks ahead; a library function's use counts.
        // A global the function needs runs too, so what it reads counts as well.
        string lib = "//@version=6\nlibrary(\"Al\")\nflag = barstate.isconfirmed\nexport ping(float x) =>\n    alert(\"p\")\n    flag ? x : 0\nplot(barstate.islast ? 1 : 0)";
        var bound = PineCompiler.Check("//@version=6\nindicator(\"t\")\nimport cody/Al/1 as A\nplot(A.ping(close))",
            Libraries(("cody", "Al", 1, lib)));
        Assert.Empty(bound.Diagnostics);
        var used = AccessibleTrader.Core.PineScript.Host.PineIndicatorProvider.CollectUsedNames(bound);
        Assert.Contains("alert", used);
        Assert.Contains("barstate.isconfirmed", used);
        Assert.DoesNotContain("barstate.islast", used);
    }
}
