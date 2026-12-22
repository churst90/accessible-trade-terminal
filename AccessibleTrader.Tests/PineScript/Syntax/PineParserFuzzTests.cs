using System.Diagnostics;
using System.Text;
using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.PineScript.Syntax;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineParserFuzzTests
{
    private const int Seed = 20261221;
    private const string InsertChars = "()[]{}=:?,.+-*/\"'#\t\n @";

    private sealed class SourceChecker
    {
        private readonly string _source;
        private readonly int[] _lineStarts;

        public SourceChecker(string source)
        {
            _source = source;
            var starts = new List<int> { 0 };
            for (int i = 0; i < source.Length; i++)
            {
                char c = source[i];
                if (c == '\r')
                {
                    if (i + 1 < source.Length && source[i + 1] == '\n') i++;
                    starts.Add(i + 1);
                }
                else if (c == '\n')
                {
                    starts.Add(i + 1);
                }
            }
            _lineStarts = starts.ToArray();
        }

        public void Check(SourceSpan span, string context)
        {
            Assert.True(span.Start >= 0, context + ": negative start");
            Assert.True(span.Length >= 0, context + ": negative length");
            Assert.True(span.Start + span.Length <= _source.Length,
                context + $": span {span.Start}+{span.Length} past {_source.Length}");
            int lo = 0, hi = _lineStarts.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (_lineStarts[mid] <= span.Start) lo = mid;
                else hi = mid - 1;
            }
            int line = lo + 1;
            int col = span.Start - _lineStarts[lo] + 1;
            Assert.True(line == span.Line && col == span.Column,
                context + $": start line/col {span.Line}:{span.Column} != {line}:{col}");
        }
    }

    private static string DescribeDiagnostics(PineSyntaxTree tree) =>
        string.Join("\n", tree.Diagnostics.Select(d => $"{d.Code}|{d.Span.Start}|{d.Span.Length}|{d.Message}"));

    private static string Mutate(System.Random random, string source)
    {
        int kind = random.Next(8);
        if (source.Length == 0)
        {
            char c = InsertChars[random.Next(InsertChars.Length)];
            return c.ToString();
        }
        switch (kind)
        {
            case 0:
            {
                int pos = random.Next(source.Length);
                return source.Remove(pos, 1);
            }
            case 1:
            {
                int pos = random.Next(source.Length + 1);
                char c = InsertChars[random.Next(InsertChars.Length)];
                return source.Insert(pos, c.ToString());
            }
            case 2:
            {
                var lines = source.Split('\n').ToList();
                if (lines.Count <= 1) return source.Remove(0, 1);
                lines.RemoveAt(random.Next(lines.Count));
                return string.Join("\n", lines);
            }
            case 3:
            {
                var lines = source.Split('\n').ToList();
                int idx = random.Next(lines.Count);
                lines.Insert(idx, lines[idx]);
                return string.Join("\n", lines);
            }
            case 4:
            {
                var lines = source.Split('\n').ToList();
                if (lines.Count < 2) return source;
                int a = random.Next(lines.Count);
                int b = random.Next(lines.Count - 1);
                if (b >= a) b++;
                (lines[a], lines[b]) = (lines[b], lines[a]);
                return string.Join("\n", lines);
            }
            case 5:
            {
                int pos = random.Next(source.Length + 1);
                return source[..pos];
            }
            case 6:
            case 7:
            {
                var lines = source.Split('\n').ToList();
                int idx = random.Next(lines.Count);
                int delta = random.Next(1, 4);
                string line = lines[idx];
                int leading = 0;
                while (leading < line.Length && line[leading] == ' ') leading++;
                if (leading >= delta && random.Next(2) == 0)
                    lines[idx] = line[delta..];
                else
                    lines[idx] = new string(' ', delta) + line;
                return string.Join("\n", lines);
            }
            default:
                return source;
        }
    }

    [Fact]
    public void TwoThousandSeededMutationsKeepParseSafeDeterministicAndInBounds()
    {
        var random = new System.Random(Seed);
        var fixtures = PineParserFixtureTests.AllFixtureScripts();
        for (int i = 0; i < 2000; i++)
        {
            var (name, original) = fixtures[random.Next(fixtures.Count)];
            string mutant = Mutate(random, original);
            string context = $"seed {Seed} mutation {i} of {name}";
            var stopwatch = Stopwatch.StartNew();
            PineSyntaxTree tree = null!;
            var ex = Record.Exception(() => tree = PineParser.Parse(mutant));
            stopwatch.Stop();
            Assert.Null(ex);
            Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(2),
                context + $": took {stopwatch.Elapsed}");

            var checker = new SourceChecker(mutant);
            foreach (var d in tree.Diagnostics)
                checker.Check(d.Span, context + " diagnostic " + d.Code);
            foreach (var node in PineSyntaxWalker.AllNodes(tree))
                checker.Check(node.Span, context + " node " + node.GetType().Name);

            var second = PineParser.Parse(mutant);
            Assert.Equal(PineSyntaxDump.Statements(tree), PineSyntaxDump.Statements(second));
            Assert.Equal(DescribeDiagnostics(tree), DescribeDiagnostics(second));

            if (tree.Diagnostics.Count == 0)
            {
                var bindWatch = Stopwatch.StartNew();
                PineBoundScript? bound = null;
                var bindEx = Record.Exception(() => bound = PineBinder.Bind(tree));
                bindWatch.Stop();
                Assert.Null(bindEx);
                Assert.NotNull(bound);
                Assert.True(bindWatch.Elapsed < TimeSpan.FromSeconds(2),
                    context + $": bind took {bindWatch.Elapsed}");
                foreach (var d in bound!.Diagnostics)
                    checker.Check(d.Span, context + " binder diagnostic " + d.Code);
            }
        }
    }

    [Fact]
    public void EdgeInputsDoNotThrowAndStayRepeatable()
    {
        var cases = new List<(string Name, string Source)>
        {
            ("empty", ""),
            ("only comments", "// a comment\n// another\n"),
            ("deep parens", "x = " + new string('(', 10000) + "1" + new string(')', 10000)),
            ("many lines", string.Concat(Enumerable.Repeat("x = 1\n", 50000))),
            ("one long line", "x = \"" + new string('a', 100000) + "\""),
            ("null and non-ascii", "//@version=6\n\u00e9x = \"caf\u00e9 \\0\"\n\u00b5 = \0\n"),
        };
        foreach (var (name, source) in cases)
        {
            var tree = PineParserTestSupport.ParseWithLargeStack(source);
            var again = PineParserTestSupport.ParseWithLargeStack(source);
            Assert.Equal(PineSyntaxDump.Statements(tree), PineSyntaxDump.Statements(again));
            Assert.Equal(DescribeDiagnostics(tree), DescribeDiagnostics(again));
            var checker = new SourceChecker(source);
            foreach (var d in tree.Diagnostics) checker.Check(d.Span, name + " diagnostic");
            foreach (var node in PineSyntaxWalker.AllNodes(tree)) checker.Check(node.Span, name + " node");
        }
        Assert.Contains(PineParserTestSupport.ParseWithLargeStack(cases[2].Source).Diagnostics,
            d => d.Code == PineDiagnosticCodes.TooDeep);
        Assert.Equal(50000, PineParserTestSupport.ParseWithLargeStack(cases[3].Source).Statements.Count);
    }

    [Fact]
    public void TwoThousandLineScriptParsesWithinGenerousCeiling()
    {
        var fixtures = PineParserFixtureTests.AllFixtureScripts();
        var sb = new StringBuilder();
        int lineCount = 0;
        int index = 0;
        while (lineCount < 2000)
        {
            string script = fixtures[index % fixtures.Count].Source;
            sb.Append(script);
            if (!script.EndsWith('\n')) sb.Append('\n');
            lineCount += script.Count(c => c == '\n') + (script.EndsWith('\n') ? 0 : 1);
            index++;
        }
        string source = sb.ToString();
        PineParser.Parse(source);
        var stopwatch = Stopwatch.StartNew();
        var tree = PineParser.Parse(source);
        stopwatch.Stop();
        Assert.True(tree.Statements.Count > 0);
        Assert.True(stopwatch.ElapsedMilliseconds < 500,
            $"parse took {stopwatch.ElapsedMilliseconds} ms");
    }
}
