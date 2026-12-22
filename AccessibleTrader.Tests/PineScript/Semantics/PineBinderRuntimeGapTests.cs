using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.PineScript.Syntax;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineBinderRuntimeGapTests
{
    [Fact]
    public void MapMethodsTakeKeyTypeFromReceiverKeyAndValueFromReceiverValue()
    {
        PineBinderTestSupport.Clean(
            "m = map.new<string, float>()\n" +
            "a = m.put(\"a\", 1.0)\n" +
            "b = m.get(\"a\")\n" +
            "c = m.contains(\"a\")\n" +
            "d = m.remove(\"a\")");
        var getType = PineBinderTestSupport.TypeOfInitializer("m = map.new<string, float>()\nb = m.get(\"a\")", "b");
        Assert.Equal(PineTypeKind.Float, getType.Kind);
    }

    [Fact]
    public void MapPutRejectsTextValueForFloatValueMap()
    {
        var d = PineBinderTestSupport.Single("m = map.new<string, float>()\nm.put(\"a\", \"x\")");
        Assert.Equal(PineDiagnosticCodes.ArgumentType, d.Code);
        Assert.Contains("value argument of map.put", d.Message);
    }

    [Fact]
    public void UserMethodIsFoundOnBuiltInReceiverTypes()
    {
        PineBinderTestSupport.Clean(
            "type Counter\n    int v = 0\n" +
            "method bump(Counter this, int n) =>\n    this.v += n\n    this.v\n" +
            "method sm(float x, int n) =>\n    ta.sma(x, n)\n" +
            "method total(array<float> a) =>\n    float s = 0\n    for x in a\n        s += x\n    s\n" +
            "c = Counter.new()\n" +
            "a = c.bump(2)\n" +
            "b = bump(c, 1)\n" +
            "x = close.sm(2)\n" +
            "y = (close * 2).sm(3)\n" +
            "z = array.from(1.0, 2.0).total()");
    }

    [Fact]
    public void MapValuesReturnTypeIsSubstitutedBeforeComparingBranches()
    {
        PineBinderTestSupport.Clean(
            "m = map.new<string, float>()\n" +
            "v = m.values()\n" +
            "x = v.size() > 0 ? v.get(v.size() - 1) : -1");
        var type = PineBinderTestSupport.TypeOfInitializer(
            "m = map.new<string, float>()\nv = m.values()\nx = v.size() > 0 ? v.get(v.size() - 1) : -1", "x");
        Assert.Equal(PineTypeKind.Float, type.Kind);
    }

    [Fact]
    public void MapHistoryIsRefused()
    {
        var d = PineBinderTestSupport.Single("m = map.new<string, float>()\nv = m[1]");
        Assert.Equal(PineDiagnosticCodes.HistoryOnCollection, d.Code);
        Assert.Equal("The history operator (square brackets) cannot be used on a map.", d.Message);
    }

    [Fact]
    public void MatrixHistoryIsRefused()
    {
        var d = PineBinderTestSupport.Single("mx = matrix.new<float>(1, 1, 0)\nv = mx[1].rows()");
        Assert.Equal(PineDiagnosticCodes.HistoryOnCollection, d.Code);
        Assert.Equal("The history operator (square brackets) cannot be used on a matrix.", d.Message);
    }

    [Fact]
    public void ArrayAndUserTypeHistoryStillBind()
    {
        PineBinderTestSupport.Clean("a = array.from(1.0)\nv = a[1]");
        PineBinderTestSupport.Clean("type P\n    float a\np = P.new()\nv = p[1]");
    }
}
