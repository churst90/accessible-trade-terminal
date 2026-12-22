using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.PineScript.Semantics;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineLibraryCoverageTests
{
    private static readonly (string Name, string Reason)[] Exclusions =
    {
        // Intentionally empty: every ta, math and color catalogue function, variable and constant is implemented.
    };

    private static bool InScope(string name) =>
        name.StartsWith("ta.", StringComparison.Ordinal) ||
        name.StartsWith("math.", StringComparison.Ordinal) ||
        name.StartsWith("color.", StringComparison.Ordinal);

    private static bool Excluded(string name) =>
        Exclusions.Any(e => e.Name == name);

    [Fact]
    public void EveryCatalogueFunctionVariableAndConstantInTaMathColorNamespacesIsSupported()
    {
        var builtins = PineBuiltins.Instance;
        var functions = builtins.Functions.Keys.Where(InScope).Where(n => !Excluded(n)).OrderBy(n => n).ToList();
        var variables = builtins.Variables.Keys.Where(InScope).Where(n => !Excluded(n)).OrderBy(n => n).ToList();
        var constants = builtins.Constants.Keys.Where(InScope).Where(n => !Excluded(n)).OrderBy(n => n).ToList();
        Assert.NotEmpty(functions);
        Assert.NotEmpty(variables);
        Assert.NotEmpty(constants);

        // Lowering marks a builtin unsupported when these guards are false, so this is the
        // script-level refusal check for the whole library surface.
        foreach (string name in functions)
            Assert.True(PineBuiltinRegistry.Has(name), "catalogue function is not implemented: " + name);
        foreach (string name in variables)
        {
            if (name.StartsWith("ta.", StringComparison.Ordinal))
            {
                Assert.True(PineBuiltinRegistry.IsSupportedTaVariable(name),
                    "catalogue ta variable is not implemented: " + name);
            }
            else
            {
                Assert.True(PineBuiltinRegistry.IsSupportedConstant(name) ||
                            PineBuiltinRegistry.Has(name),
                    "catalogue variable is not implemented: " + name);
            }
        }
        foreach (string name in constants)
            Assert.True(PineBuiltinRegistry.IsSupportedConstant(name),
                "catalogue constant is not implemented: " + name);

        Assert.All(Exclusions, e => Assert.False(string.IsNullOrWhiteSpace(e.Reason)));
    }
}
