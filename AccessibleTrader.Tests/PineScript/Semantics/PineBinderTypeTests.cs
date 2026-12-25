using AccessibleTrader.Core.PineScript.Semantics;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineBinderTypeTests
{
    private static PineValueType TypeOf(string body, string name = "v", int version = 6) =>
        PineBinderTestSupport.TypeOfInitializer(body, name, version);

    [Fact]
    public void IntegerLiteralIsConstInt()
    {
        var t = TypeOf("v = 1");
        Assert.Equal(PineTypeKind.Int, t.Kind);
        Assert.Equal(PineQualifier.Const, t.Qualifier);
    }

    [Fact]
    public void FloatLiteralIsConstFloat()
    {
        var t = TypeOf("v = 1.5");
        Assert.Equal(PineTypeKind.Float, t.Kind);
        Assert.Equal(PineQualifier.Const, t.Qualifier);
    }

    [Fact]
    public void StringAndBoolLiterals()
    {
        Assert.Equal(PineTypeKind.String, TypeOf("v = \"a\"").Kind);
        Assert.Equal(PineTypeKind.Bool, TypeOf("v = true").Kind);
        Assert.Equal(PineTypeKind.Color, TypeOf("v = color.red").Kind);
    }

    [Fact]
    public void NaLiteralIsNa()
    {
        Assert.Equal(PineTypeKind.Na, TypeOf("float v = na").Kind);
    }

    [Fact]
    public void IntPlusIntIsConstInt()
    {
        var t = TypeOf("v = 1 + 2");
        Assert.Equal(PineTypeKind.Int, t.Kind);
        Assert.Equal(PineQualifier.Const, t.Qualifier);
    }

    [Fact]
    public void IntPlusFloatIsConstFloat()
    {
        var t = TypeOf("v = 1 + 2.0");
        Assert.Equal(PineTypeKind.Float, t.Kind);
        Assert.Equal(PineQualifier.Const, t.Qualifier);
    }

    // int / int stays int in both versions (TradingView accepts int x = 5 / 2 and int u = bar_index / 2,
    // checked 2026-12-21); v6 changed only the value, which is the runtime's business.
    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    public void ConstIntDivisionIsConstInt(int version)
    {
        var t = TypeOf("v = 1 / 2", version: version);
        Assert.Equal(PineTypeKind.Int, t.Kind);
        Assert.Equal(PineQualifier.Const, t.Qualifier);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    public void SeriesIntDivisionIsSeriesInt(int version)
    {
        var t = TypeOf("v = bar_index / 2", version: version);
        Assert.Equal(PineTypeKind.Int, t.Kind);
        Assert.Equal(PineQualifier.Series, t.Qualifier);
    }

    [Fact]
    public void IntDividedByFloatIsFloat()
    {
        var t = TypeOf("v = bar_index / 2.0");
        Assert.Equal(PineTypeKind.Float, t.Kind);
    }

    [Fact]
    public void CloseIsSeriesFloat()
    {
        var t = TypeOf("v = close");
        Assert.Equal(PineTypeKind.Float, t.Kind);
        Assert.Equal(PineQualifier.Series, t.Qualifier);
    }

    [Fact]
    public void InputIntIsInputInt()
    {
        var t = TypeOf("v = input.int(9)");
        Assert.Equal(PineTypeKind.Int, t.Kind);
        Assert.Equal(PineQualifier.Input, t.Qualifier);
    }

    [Fact]
    public void TaEmaIsSeriesFloat()
    {
        var t = TypeOf("v = ta.ema(close, 9)");
        Assert.Equal(PineTypeKind.Float, t.Kind);
        Assert.Equal(PineQualifier.Series, t.Qualifier);
    }

    [Fact]
    public void MathAbsOfSeriesIsSeriesFloat()
    {
        var t = TypeOf("v = math.abs(close)");
        Assert.Equal(PineTypeKind.Float, t.Kind);
        Assert.Equal(PineQualifier.Series, t.Qualifier);
    }

    [Fact]
    public void MathAbsOfConstIntIsConstInt()
    {
        var t = TypeOf("v = math.abs(1)");
        Assert.Equal(PineTypeKind.Int, t.Kind);
        Assert.Equal(PineQualifier.Const, t.Qualifier);
    }

    // math.round's const form takes a simple precision but returns const; a simple argument must still make the result simple.
    [Fact]
    public void ReturnIsNoWeakerThanTheStrongestArgument()
    {
        var t = TypeOf("v = math.round(1.5, timeframe.multiplier)");
        Assert.Equal(PineTypeKind.Float, t.Kind);
        Assert.Equal(PineQualifier.Simple, t.Qualifier);
    }

    [Fact]
    public void ArrayGetReturnsElementType()
    {
        var t = TypeOf("a = array.new_float(0)\nv = array.get(a, 0)");
        Assert.Equal(PineTypeKind.Float, t.Kind);
        Assert.Equal(PineQualifier.Series, t.Qualifier);
    }

    [Fact]
    public void ArrayNewIntReturnsArrayOfInt()
    {
        var t = TypeOf("v = array.new_int(0)");
        Assert.Equal(PineTypeKind.Array, t.Kind);
        Assert.Equal(PineTypeKind.Int, t.ElementType.Kind);
    }

    [Fact]
    public void InputEnumIsInputEnum()
    {
        var t = TypeOf("enum E\n    A = \"a\"\nv = input.enum(E.A)");
        Assert.Equal(PineTypeKind.AnyEnum, t.Kind);
        Assert.Equal(PineQualifier.Input, t.Qualifier);
    }

    [Fact]
    public void UserTypeConstructorReturnsUserType()
    {
        var t = TypeOf("type P\n    int a\nv = P.new()");
        Assert.Equal(PineTypeKind.User, t.Kind);
        Assert.Equal("P", t.Name);
    }

    [Fact]
    public void UserFunctionReturnsArgumentType()
    {
        var t = TypeOf("f(x) => x\nv = f(1)");
        Assert.Equal(PineTypeKind.Int, t.Kind);
        Assert.Equal(PineQualifier.Const, t.Qualifier);
    }

    [Fact]
    public void UserFunctionKeepsSeriesQualifier()
    {
        var t = TypeOf("f(float x) => x\nv = f(close)");
        Assert.Equal(PineTypeKind.Float, t.Kind);
        Assert.Equal(PineQualifier.Series, t.Qualifier);
    }

    [Fact]
    public void TernaryJoinsIntAndFloat()
    {
        var t = TypeOf("v = close > open ? 1 : 2.0");
        Assert.Equal(PineTypeKind.Float, t.Kind);
        Assert.Equal(PineQualifier.Series, t.Qualifier);
    }

    [Fact]
    public void RequestSecurityReturnsSeriesType()
    {
        var t = TypeOf("v = request.security(syminfo.tickerid, \"D\", close)");
        Assert.Equal(PineTypeKind.Float, t.Kind);
        Assert.Equal(PineQualifier.Series, t.Qualifier);
    }

    [Fact]
    public void RequestSecurityKeepsTuple()
    {
        var tree = AccessibleTrader.Core.PineScript.Syntax.PineParser.Parse(
            "//@version=6\nindicator(\"t\")\n[a, b] = request.security(syminfo.tickerid, \"D\", [close, open])");
        var bound = PineBinder.Bind(tree);
        Assert.Empty(tree.Diagnostics);
        Assert.Empty(bound.Diagnostics);
        var decl = Assert.IsType<AccessibleTrader.Core.PineScript.Syntax.PineTupleDeclaration>(tree.Statements[1]);
        var t = bound.TypeOf(decl.Value);
        Assert.NotNull(t);
        Assert.Equal(PineTypeKind.Tuple, t!.Kind);
        Assert.Equal(2, t.Arguments.Count);
        Assert.All(t.Arguments, a => Assert.Equal(PineTypeKind.Float, a.Kind));
    }

    [Fact]
    public void RequestSecurityLowerTfReturnsArrayOfType()
    {
        var t = TypeOf("v = request.security_lower_tf(syminfo.tickerid, \"5\", close)");
        Assert.Equal(PineTypeKind.Array, t.Kind);
        Assert.Equal(PineTypeKind.Float, t.ElementType.Kind);
    }

    [Fact]
    public void StrFormatReturnsString()
    {
        var t = TypeOf("v = str.format(\"{0}\", close)");
        Assert.Equal(PineTypeKind.String, t.Kind);
        Assert.Equal(PineQualifier.Series, t.Qualifier);
    }

    [Fact]
    public void InputReturnsDefvalTypeWithInputQualifier()
    {
        var t = TypeOf("v = input(1)");
        Assert.Equal(PineTypeKind.Int, t.Kind);
        Assert.Equal(PineQualifier.Input, t.Qualifier);
    }

    [Fact]
    public void InputOfSeriesSourceStaysSeriesFloat()
    {
        var t = TypeOf("v = input.source(close)");
        Assert.Equal(PineTypeKind.Float, t.Kind);
        Assert.Equal(PineQualifier.Series, t.Qualifier);
    }

    [Fact]
    public void FixnanAndNzKeepType()
    {
        Assert.Equal(PineTypeKind.Float, TypeOf("v = fixnan(close)").Kind);
        Assert.Equal(PineTypeKind.Float, TypeOf("v = nz(close)").Kind);
    }

    [Fact]
    public void ArrayFromJoinsElementTypes()
    {
        var t = TypeOf("v = array.from(1, 2.0)");
        Assert.Equal(PineTypeKind.Array, t.Kind);
        Assert.Equal(PineTypeKind.Float, t.ElementType.Kind);
    }

    [Fact]
    public void MatrixNewReturnsMatrixOfType()
    {
        var t = TypeOf("v = matrix.new<float>(0, 0, na)");
        Assert.Equal(PineTypeKind.Matrix, t.Kind);
        Assert.Equal(PineTypeKind.Float, t.ElementType.Kind);
    }

    [Fact]
    public void MapNewReturnsMapOfTypes()
    {
        var t = TypeOf("v = map.new<string, float>()");
        Assert.Equal(PineTypeKind.Map, t.Kind);
        Assert.Equal(PineTypeKind.String, t.KeyType.Kind);
        Assert.Equal(PineTypeKind.Float, t.ValueType.Kind);
    }

    [Fact]
    public void MathMaxJoinsSeriesAndConst()
    {
        var t = TypeOf("v = math.max(1, close)");
        Assert.Equal(PineTypeKind.Float, t.Kind);
        Assert.Equal(PineQualifier.Series, t.Qualifier);
    }

    [Fact]
    public void StrTostringReturnsString()
    {
        var t = TypeOf("v = str.tostring(close)");
        Assert.Equal(PineTypeKind.String, t.Kind);
        Assert.Equal(PineQualifier.Series, t.Qualifier);
    }

    [Fact]
    public void BuiltInVariableAndConstantQualifiers()
    {
        var barIndex = TypeOf("v = bar_index");
        Assert.Equal(PineTypeKind.Int, barIndex.Kind);
        Assert.Equal(PineQualifier.Series, barIndex.Qualifier);
        var ticker = TypeOf("v = syminfo.tickerid");
        Assert.Equal(PineTypeKind.String, ticker.Kind);
        Assert.Equal(PineQualifier.Simple, ticker.Qualifier);
    }

    [Fact]
    public void ColorNewReturnsColor()
    {
        var t = TypeOf("v = color.new(color.red, 50)");
        Assert.Equal(PineTypeKind.Color, t.Kind);
        Assert.Equal(PineQualifier.Const, t.Qualifier);
    }

    [Fact]
    public void DisplaySubtractionReturnsPlotDisplay()
    {
        var t = TypeOf("v = display.all - display.price_scale");
        Assert.Equal(PineTypeKind.Unique, t.Kind);
        Assert.Equal("plot_display", t.Name);
    }

    [Fact]
    public void ALowerTimeframeRequestForATupleGivesATupleOfArrays()
    {
        // TradingView's ta library: [posVolArray, negVolArray, _] = request.security_lower_tf(..., [a, b, c]).
        var a = TypeOf("[a, b] = request.security_lower_tf(syminfo.tickerid, \"1\", [close, volume])\nv = a");
        Assert.Equal(PineTypeKind.Array, a.Kind);
        Assert.Equal(PineTypeKind.Float, a.ElementType.Kind);
        var single = TypeOf("v = request.security_lower_tf(syminfo.tickerid, \"1\", close)");
        Assert.Equal(PineTypeKind.Array, single.Kind);
    }

    [Fact]
    public void ABranchOfEachDisplayKindGivesPlotDisplay()
    {
        // TradingView's RelativeValue library: show ? display.all : display.data_window.
        var t = TypeOf("v = close > open ? display.all : display.data_window");
        Assert.Equal(PineTypeKind.Unique, t.Kind);
        Assert.Equal("plot_display", t.Name);
        var flipped = TypeOf("v = close > open ? display.data_window : display.all");
        Assert.Equal("plot_display", flipped.Name);
    }


    [Fact]
    public void TypeOfRequiresTheSameSyntaxNodeInstance()
    {
        var tree = AccessibleTrader.Core.PineScript.Syntax.PineParser.Parse("//@version=6\nindicator(\"t\")\nx = close");
        var bound = PineBinder.Bind(tree);
        Assert.Empty(bound.Diagnostics);
        var decl = Assert.IsType<AccessibleTrader.Core.PineScript.Syntax.PineVariableDeclaration>(tree.Statements[1]);
        var name = Assert.IsType<AccessibleTrader.Core.PineScript.Syntax.PineNameExpression>(decl.Value);
        Assert.NotNull(bound.TypeOf(name));
        var equalButDifferent = new AccessibleTrader.Core.PineScript.Syntax.PineNameExpression(name.Span, name.Name);
        Assert.Null(bound.TypeOf(equalButDifferent));
    }

    [Fact]
    public void MatrixGetReturnsElementType()
    {
        var t = TypeOf("m = matrix.new<string>(0, 1, na)\nv = matrix.get(m, 0, 0)");
        Assert.Equal(PineTypeKind.String, t.Kind);
        Assert.Equal(PineQualifier.Series, t.Qualifier);
    }
}
