using System.Text;
using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.Core.PineScript.Semantics;

public static class PineTypeWords
{
    public static string Describe(PineValueType type) => type.Kind switch
    {
        PineTypeKind.Int => "a whole number, int",
        PineTypeKind.Float => "a number, float",
        PineTypeKind.Bool => "true or false, bool",
        PineTypeKind.String => "text, string",
        PineTypeKind.Color => "a colour, color",
        PineTypeKind.Na => "na, meaning no value",
        PineTypeKind.Void => "no value",
        PineTypeKind.Error => "a value with an error",
        PineTypeKind.Any => "any value",
        PineTypeKind.Array => "an array of " + Name(type.ElementType),
        PineTypeKind.Matrix => "a matrix of " + Name(type.ElementType),
        PineTypeKind.Map => "a map of " + Name(type.KeyType) + " to " + Name(type.ValueType),
        PineTypeKind.User => "a " + type.Name,
        PineTypeKind.Enum => "a " + type.Name + " value",
        PineTypeKind.AnyEnum => "an enum value",
        PineTypeKind.Unique => "a " + SpokenName(type.Name) + " value",
        PineTypeKind.Reference => "a " + SpokenName(type.Name),
        PineTypeKind.Tuple => "a tuple of " + JoinAnd(type.Arguments.Select(Name)),
        PineTypeKind.Union => JoinOr(type.Arguments.Select(Describe)),
        PineTypeKind.Options => "a tuple of fixed " + Name(type.ElementType) + " values",
        PineTypeKind.TypeVariable => "a " + type.Name + " value",
        _ => type.Name,
    };

    public static string Name(PineValueType type) => type.Kind switch
    {
        PineTypeKind.Int => "int",
        PineTypeKind.Float => "float",
        PineTypeKind.Bool => "bool",
        PineTypeKind.String => "string",
        PineTypeKind.Color => "color",
        PineTypeKind.Na => "na",
        PineTypeKind.Void => "no value",
        PineTypeKind.Any => "any",
        PineTypeKind.Array => "array of " + Name(type.ElementType),
        PineTypeKind.Matrix => "matrix of " + Name(type.ElementType),
        PineTypeKind.Map => "map of " + Name(type.KeyType) + " to " + Name(type.ValueType),
        PineTypeKind.Union => JoinOr(type.Arguments.Select(Name)),
        PineTypeKind.Tuple => "[" + JoinAnd(type.Arguments.Select(Name)) + "]",
        PineTypeKind.Options => "options of " + Name(type.ElementType),
        PineTypeKind.AnyEnum => "enum",
        PineTypeKind.TypeVariable => type.Name,
        _ => SpokenName(type.Name),
    };

    public static string SpokenName(string name) => name switch
    {
        "chart.point" => "chart point",
        "tile.chart" => "tile chart",
        "tile.chart.plot" => "tile chart plot",
        "tile.table" => "tile table",
        "tile.table.header_cell" => "tile table header cell",
        "volume_row" => "volume row",
        _ => name,
    };

    public static string JoinAnd(IEnumerable<string> parts)
    {
        var list = parts.ToList();
        if (list.Count == 0) return "nothing";
        if (list.Count == 1) return list[0];
        if (list.Count == 2) return list[0] + " and " + list[1];
        return string.Join(", ", list.Take(list.Count - 1)) + " and " + list[^1];
    }

    public static string JoinOr(IEnumerable<string> parts)
    {
        var list = parts.ToList();
        if (list.Count == 0) return "nothing";
        if (list.Count == 1) return list[0];
        if (list.Count == 2) return list[0] + " or " + list[1];
        return string.Join(", ", list.Take(list.Count - 1)) + " or " + list[^1];
    }

    public static string QualifierExpected(PineQualifier qualifier) => qualifier switch
    {
        PineQualifier.Const => "fixed when the script is written, const",
        PineQualifier.Input => "fixed when the inputs are set, input",
        PineQualifier.Simple => "fixed when the script starts, simple",
        _ => "can change on every bar, series",
    };

    public static string QualifierActual(PineQualifier qualifier) => qualifier switch
    {
        PineQualifier.Const => "is fixed when the script is written, const",
        PineQualifier.Input => "is fixed when the inputs are set, input",
        PineQualifier.Simple => "is fixed when the script starts, simple",
        _ => "can change on every bar, series",
    };

    public static string OperatorWords(string op)
    {
        PineTokenKind? kind = op switch
        {
            "+" => PineTokenKind.Plus,
            "-" => PineTokenKind.Minus,
            "*" => PineTokenKind.Star,
            "/" => PineTokenKind.Slash,
            "%" => PineTokenKind.Percent,
            "==" => PineTokenKind.Equal,
            "!=" => PineTokenKind.NotEqual,
            "<" => PineTokenKind.Less,
            ">" => PineTokenKind.Greater,
            "<=" => PineTokenKind.LessEqual,
            ">=" => PineTokenKind.GreaterEqual,
            "+=" => PineTokenKind.PlusEqual,
            "-=" => PineTokenKind.MinusEqual,
            "*=" => PineTokenKind.StarEqual,
            "/=" => PineTokenKind.SlashEqual,
            "%=" => PineTokenKind.PercentEqual,
            ":=" => PineTokenKind.Reassign,
            "=" => PineTokenKind.Assign,
            _ => null,
        };
        if (kind is not null)
        {
            string? name = PineSpokenText.SymbolName(kind.Value);
            if (name is not null) return "the " + name;
        }
        if (op is "and" or "or" or "not") return "the word " + op;
        return "the operator " + op;
    }
}

public static class PineHints
{
    public static string For(string name, IEnumerable<string> candidates)
    {
        string? best = null;
        int bestDistance = int.MaxValue;
        int matches = 0;
        string lower = name.ToLowerInvariant();
        foreach (string candidate in candidates)
        {
            int d = Distance(lower, candidate.ToLowerInvariant(), 2);
            if (d > 2) continue;
            if (d < bestDistance)
            {
                bestDistance = d;
                best = candidate;
                matches = 1;
            }
            else if (d == bestDistance && !string.Equals(best, candidate, StringComparison.Ordinal))
            {
                matches++;
            }
        }
        return matches == 1 && best is not null
            ? " Did you mean " + best + "?"
            : " Check the spelling.";
    }

    private static int Distance(string a, string b, int cap)
    {
        if (Math.Abs(a.Length - b.Length) > cap) return cap + 1;
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) previous[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            int rowMin = current[0];
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(previous[j] + 1, current[j - 1] + 1), previous[j - 1] + cost);
                if (current[j] < rowMin) rowMin = current[j];
            }
            if (rowMin > cap) return cap + 1;
            (previous, current) = (current, previous);
        }
        return previous[b.Length];
    }
}
