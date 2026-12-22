using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.PineScript.Semantics;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineRuntimeOpsTests
{
    private static readonly PineValueType ConstInt = PineValueType.Int(PineQualifier.Const);
    private static readonly PineValueType SeriesInt = PineValueType.Int(PineQualifier.Series);
    private static readonly PineValueType ConstFloat = PineValueType.Float(PineQualifier.Const);
    private static readonly PineValueType ConstString = PineValueType.String(PineQualifier.Const);
    private static readonly PineValueType ConstBool = PineValueType.Bool(PineQualifier.Const);
    private static readonly PineValueType ConstColor = PineValueType.Color(PineQualifier.Const);
    private static readonly PineValueType ArrayType = PineValueType.Array(PineValueType.FloatType);

    [Fact]
    public void DivisionV5ConstIntsTruncateTowardZero()
    {
        Assert.Equal(2, PineOps.Divide(PineValue.NumberValue(5), PineValue.NumberValue(2), ConstInt, ConstInt, 5).Number);
        Assert.Equal(-3, PineOps.Divide(PineValue.NumberValue(-7), PineValue.NumberValue(2), ConstInt, ConstInt, 5).Number);
    }

    [Fact]
    public void DivisionV5NonConstOrFloatIsTrueQuotient()
    {
        Assert.Equal(2.5, PineOps.Divide(PineValue.NumberValue(5), PineValue.NumberValue(2), SeriesInt, ConstInt, 5).Number);
        Assert.Equal(2.5, PineOps.Divide(PineValue.NumberValue(5), PineValue.NumberValue(2), ConstFloat, ConstInt, 5).Number);
        Assert.Equal(2.5, PineOps.Divide(PineValue.NumberValue(5), PineValue.NumberValue(2), ConstInt, SeriesInt, 5).Number);
    }

    [Fact]
    public void DivisionV6AlwaysTrueQuotient()
    {
        Assert.Equal(2.5, PineOps.Divide(PineValue.NumberValue(5), PineValue.NumberValue(2), ConstInt, ConstInt, 6).Number);
        Assert.Equal(-3.5, PineOps.Divide(PineValue.NumberValue(-7), PineValue.NumberValue(2), ConstInt, ConstInt, 6).Number);
    }

    [Fact]
    public void DivisionByZeroIsNa()
    {
        Assert.True(double.IsNaN(PineOps.Divide(PineValue.NumberValue(5), PineValue.NumberValue(0), ConstInt, ConstInt, 6).Number));
        Assert.True(double.IsNaN(PineOps.Divide(PineValue.NumberValue(-1), PineValue.NumberValue(0), ConstFloat, ConstFloat, 6).Number));
    }

    [Fact]
    public void DivisionWithNaIsNa()
    {
        Assert.True(double.IsNaN(PineOps.Divide(PineValue.Na, PineValue.NumberValue(2), ConstFloat, ConstFloat, 6).Number));
        Assert.True(double.IsNaN(PineOps.Divide(PineValue.NumberValue(2), PineValue.Na, ConstFloat, ConstFloat, 6).Number));
    }

    [Fact]
    public void ModuloIsTruncatedRemainder()
    {
        Assert.Equal(-1, PineOps.Modulo(PineValue.NumberValue(-7), PineValue.NumberValue(3), ConstInt, ConstInt).Number);
        Assert.Equal(1, PineOps.Modulo(PineValue.NumberValue(7), PineValue.NumberValue(-3), ConstInt, ConstInt).Number);
        Assert.Equal(-1.5, PineOps.Modulo(PineValue.NumberValue(-7.5), PineValue.NumberValue(2), ConstFloat, ConstInt).Number);
        Assert.Equal(1.5, PineOps.Modulo(PineValue.NumberValue(7.5), PineValue.NumberValue(2), ConstFloat, ConstInt).Number);
    }

    [Fact]
    public void ModuloByZeroIsNa()
    {
        Assert.True(double.IsNaN(PineOps.Modulo(PineValue.NumberValue(7), PineValue.NumberValue(0), ConstInt, ConstInt).Number));
    }

    [Fact]
    public void ArithmeticWithNaIsNa()
    {
        Assert.True(double.IsNaN(PineOps.Add(PineValue.Na, PineValue.NumberValue(1), ConstFloat, ConstInt).Number));
        Assert.True(double.IsNaN(PineOps.Subtract(PineValue.Na, PineValue.NumberValue(1), ConstFloat, ConstInt).Number));
        Assert.True(double.IsNaN(PineOps.Multiply(PineValue.Na, PineValue.NumberValue(2), ConstFloat, ConstInt).Number));
        Assert.True(double.IsNaN(PineOps.Modulo(PineValue.Na, PineValue.NumberValue(2), ConstFloat, ConstInt).Number));
    }

    [Fact]
    public void NegatingNaIsNa()
    {
        Assert.True(double.IsNaN(PineOps.Negate(PineValue.Na, ConstFloat).Number));
        Assert.Equal(-2.5, PineOps.Negate(PineValue.NumberValue(2.5), ConstFloat).Number);
    }

    [Fact]
    public void IntCastTruncatesTowardZeroAndKeepsNa()
    {
        Assert.Equal(2, PineOps.TruncateToInt(PineValue.NumberValue(2.7), ConstFloat).Number);
        Assert.Equal(-2, PineOps.TruncateToInt(PineValue.NumberValue(-2.7), ConstFloat).Number);
        Assert.True(double.IsNaN(PineOps.TruncateToInt(PineValue.Na, ConstFloat).Number));
    }

    [Fact]
    public void ComparisonToleranceIsAbsoluteOneEpsilonTen()
    {
        Assert.True(PineOps.Equal(PineValue.NumberValue(0.1 + 0.2), PineValue.NumberValue(0.3), ConstFloat, ConstFloat));
        Assert.False(PineOps.Equal(PineValue.NumberValue(1 + 1e-9), PineValue.NumberValue(1), ConstFloat, ConstFloat));
        Assert.True(PineOps.Equal(PineValue.NumberValue(0), PineValue.NumberValue(1e-10), ConstFloat, ConstFloat));
        Assert.False(PineOps.Equal(PineValue.NumberValue(0), PineValue.NumberValue(1.01e-10), ConstFloat, ConstFloat));
    }

    [Fact]
    public void OrderingComparisonsUseTolerance()
    {
        Assert.False(PineOps.GreaterThan(PineValue.NumberValue(5e-11), PineValue.NumberValue(0), ConstFloat, ConstFloat));
        Assert.True(PineOps.GreaterThan(PineValue.NumberValue(2e-10), PineValue.NumberValue(0), ConstFloat, ConstFloat));
        Assert.False(PineOps.LessThan(PineValue.NumberValue(5e-11), PineValue.NumberValue(1e-10), ConstFloat, ConstFloat));
        Assert.False(PineOps.LessThan(PineValue.NumberValue(-5e-11), PineValue.NumberValue(0), ConstFloat, ConstFloat));
        Assert.True(PineOps.LessOrEqual(PineValue.NumberValue(-5e-11), PineValue.NumberValue(0), ConstFloat, ConstFloat));
        Assert.True(PineOps.GreaterOrEqual(PineValue.NumberValue(5e-11), PineValue.NumberValue(0), ConstFloat, ConstFloat));
    }

    [Fact]
    public void EveryComparisonWithNaIsFalseIncludingNotEqual()
    {
        foreach (string op in new[] { "==", "!=", "<", ">", "<=", ">=" })
        {
            Assert.False(Compare(op, PineValue.Na, PineValue.NumberValue(1), ConstFloat, ConstInt));
            Assert.False(Compare(op, PineValue.NumberValue(1), PineValue.Na, ConstInt, ConstFloat));
            Assert.False(Compare(op, PineValue.Na, PineValue.Na, ConstFloat, ConstFloat));
        }
    }

    [Fact]
    public void NaBoolsCompareFalse()
    {
        Assert.False(PineOps.Equal(PineValue.NaBool, PineValue.NaBool, ConstBool, ConstBool));
        Assert.False(PineOps.NotEqual(PineValue.NaBool, PineValue.NumberValue(1), ConstBool, ConstBool));
    }

    [Fact]
    public void BoolAndColorCompareExactly()
    {
        Assert.True(PineOps.Equal(PineValue.BoolValue(true), PineValue.BoolValue(true), ConstBool, ConstBool));
        Assert.False(PineOps.Equal(PineValue.BoolValue(true), PineValue.BoolValue(false), ConstBool, ConstBool));
        Assert.True(PineOps.Equal(PineValue.ColourValue(0xFF112233), PineValue.ColourValue(0xFF112233), ConstColor, ConstColor));
        Assert.False(PineOps.Equal(PineValue.ColourValue(0xFF112233), PineValue.ColourValue(0xFF112234), ConstColor, ConstColor));
    }

    [Fact]
    public void StringsCompareOrdinallyWithNaAsEmpty()
    {
        Assert.True(PineOps.Equal(PineValue.StringValue(null), PineValue.StringValue(null), ConstString, ConstString));
        Assert.True(PineOps.Equal(PineValue.StringValue(null), PineValue.StringValue(""), ConstString, ConstString));
        Assert.True(PineOps.NotEqual(PineValue.StringValue("a"), PineValue.StringValue(null), ConstString, ConstString));
        Assert.False(PineOps.Equal(PineValue.StringValue("a"), PineValue.StringValue("A"), ConstString, ConstString));
        Assert.True(PineOps.LessThan(PineValue.StringValue("a"), PineValue.StringValue("b"), ConstString, ConstString));
        Assert.True(PineOps.GreaterThan(PineValue.StringValue("b"), PineValue.StringValue("a"), ConstString, ConstString));
    }

    [Fact]
    public void StringPlusJoinsWithNaAsEmpty()
    {
        var joined = PineOps.Add(PineValue.StringValue("a"), PineValue.StringValue("b"), ConstString, ConstString);
        Assert.Equal("ab", joined.AsString);
        var naLeft = PineOps.Add(PineValue.StringValue(null), PineValue.StringValue("b"), ConstString, ConstString);
        Assert.Equal("b", naLeft.AsString);
    }

    [Fact]
    public void ReferencesCompareByIdentityAndNaReferencesAreNeverEqual()
    {
        object a = new();
        object b = new();
        Assert.True(PineOps.Equal(PineValue.ReferenceValue(a), PineValue.ReferenceValue(a), ArrayType, ArrayType));
        Assert.False(PineOps.Equal(PineValue.ReferenceValue(a), PineValue.ReferenceValue(b), ArrayType, ArrayType));
        Assert.False(PineOps.Equal(PineValue.ReferenceValue(null), PineValue.ReferenceValue(null), ArrayType, ArrayType));
        Assert.False(PineOps.NotEqual(PineValue.ReferenceValue(null), PineValue.ReferenceValue(null), ArrayType, ArrayType));
        Assert.True(PineOps.NotEqual(PineValue.ReferenceValue(a), PineValue.ReferenceValue(b), ArrayType, ArrayType));
    }

    [Fact]
    public void NaDetectionDependsOnKind()
    {
        Assert.True(PineOps.IsNa(PineValue.Na, PineValueType.FloatType));
        Assert.True(PineOps.IsNa(PineValue.NaBool, PineValueType.BoolType));
        Assert.True(PineOps.IsNa(PineValue.StringValue(null), PineValueType.StringType));
        Assert.False(PineOps.IsNa(PineValue.StringValue(""), PineValueType.StringType));
        Assert.False(PineOps.IsNa(PineValue.ReferenceValue(new object()), ArrayType));
        Assert.True(PineOps.IsNa(PineValue.ReferenceValue(null), ArrayType));
    }

    private static bool Compare(string op, PineValue a, PineValue b, PineValueType ta, PineValueType tb) => op switch
    {
        "==" => PineOps.Equal(a, b, ta, tb),
        "!=" => PineOps.NotEqual(a, b, ta, tb),
        "<" => PineOps.LessThan(a, b, ta, tb),
        ">" => PineOps.GreaterThan(a, b, ta, tb),
        "<=" => PineOps.LessOrEqual(a, b, ta, tb),
        ">=" => PineOps.GreaterOrEqual(a, b, ta, tb),
        _ => false,
    };
}
