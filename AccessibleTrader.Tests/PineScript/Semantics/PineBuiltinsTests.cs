using AccessibleTrader.Core.PineScript.Semantics;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineBuiltinsTests
{
    [Fact]
    public void CatalogueLoadsWithEnoughEntries()
    {
        var builtins = PineBuiltins.Instance;
        Assert.True(builtins.Functions.Count > 400, $"functions: {builtins.Functions.Count}");
        Assert.True(builtins.FunctionEntryCount > 500, $"function entries: {builtins.FunctionEntryCount}");
        Assert.True(builtins.Variables.Count > 150, $"variables: {builtins.Variables.Count}");
        Assert.True(builtins.Constants.Count > 200, $"constants: {builtins.Constants.Count}");
        Assert.True(builtins.ParsedTypeCount > 3000, $"type strings: {builtins.ParsedTypeCount}");
    }

    [Fact]
    public void TaEmaAndTaRciMatchTheCatalogue()
    {
        var builtins = PineBuiltins.Instance;
        var ema = builtins.FindFunction("ta.ema");
        Assert.NotNull(ema);
        Assert.Equal(new[] { 5, 6 }, ema!.Versions);
        Assert.Single(ema.Overloads);
        var overload = ema.Overloads[0];
        Assert.Equal(2, overload.Parameters.Count);
        Assert.Equal("series", overload.Parameters[0].Type.Qualifier?.ToString().ToLowerInvariant());
        Assert.Equal(PineTypeKind.Int, overload.Parameters[1].Type.Kind);
        Assert.Equal(PineQualifier.Simple, overload.Parameters[1].Type.Qualifier);
        Assert.Equal(PineTypeKind.Float, overload.Returns.Kind);
        Assert.Equal(PineQualifier.Series, overload.Returns.Qualifier);

        var rci = builtins.FindFunction("ta.rci");
        Assert.NotNull(rci);
        Assert.Equal(new[] { 6 }, rci!.Versions);
    }
}
