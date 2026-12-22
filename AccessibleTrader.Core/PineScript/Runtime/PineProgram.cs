using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.Core.PineScript.Runtime;

internal enum PineCompletion
{
    None,
    Break,
    Continue,
}

internal delegate PineValue PineEval(PineFrame frame);

internal delegate PineValue PineExec(PineFrame frame);

internal sealed class PineObject
{
    public PineObject(PineValue[] fields)
    {
        Fields = fields;
    }

    public PineValue[] Fields { get; }
}

internal sealed class PineTypePlan
{
    public required string Name { get; init; }
    public required IReadOnlyList<string> FieldNames { get; init; }
    public required IReadOnlyList<PineValueType> FieldTypes { get; init; }
    public required IReadOnlyList<PineEval?> FieldDefaults { get; init; }

    public int FieldIndex(string name)
    {
        for (int i = 0; i < FieldNames.Count; i++)
            if (FieldNames[i] == name) return i;
        return -1;
    }
}

internal sealed class PineFunctionPlan
{
    public required PineFunctionInfo Info { get; init; }
    public required PineFrameLayout Layout { get; init; }
    public required int[] ParameterSlots { get; init; }
    public required PineEval?[] ParameterDefaults { get; init; }
    public PineExec? Body { get; set; }
}

internal sealed class PineProgram
{
    public required PineFrameLayout GlobalLayout { get; init; }
    public required PineExec GlobalBody { get; init; }
    public required IReadOnlyDictionary<string, PineTypePlan> Types { get; init; }
    public int PlotCount { get; init; }
}
