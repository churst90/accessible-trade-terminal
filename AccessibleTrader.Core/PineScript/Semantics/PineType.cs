namespace AccessibleTrader.Core.PineScript.Semantics;

public enum PineQualifier
{
    Const = 0,
    Input = 1,
    Simple = 2,
    Series = 3,
}

public enum PineTypeKind
{
    Int,
    Float,
    Bool,
    Color,
    String,
    Na,
    Void,
    Error,
    Any,
    Reference,
    Unique,
    Array,
    Matrix,
    Map,
    Tuple,
    User,
    Enum,
    AnyEnum,
    TypeVariable,
    Options,
    Union,
}

public sealed class PineValueType
{
    private PineValueType(
        PineTypeKind kind,
        string name,
        PineQualifier? qualifier,
        IReadOnlyList<PineValueType>? arguments = null)
    {
        Kind = kind;
        Name = name;
        Qualifier = qualifier;
        Arguments = arguments ?? System.Array.Empty<PineValueType>();
    }

    public PineTypeKind Kind { get; }
    public string Name { get; }
    public PineQualifier? Qualifier { get; }
    public IReadOnlyList<PineValueType> Arguments { get; }

    public static readonly PineValueType IntType = new(PineTypeKind.Int, "int", null);
    public static readonly PineValueType FloatType = new(PineTypeKind.Float, "float", null);
    public static readonly PineValueType BoolType = new(PineTypeKind.Bool, "bool", null);
    public static readonly PineValueType ColorType = new(PineTypeKind.Color, "color", null);
    public static readonly PineValueType StringType = new(PineTypeKind.String, "string", null);
    public static readonly PineValueType NaType = new(PineTypeKind.Na, "na", null);
    public static readonly PineValueType VoidType = new(PineTypeKind.Void, "void", null);
    public static readonly PineValueType ErrorType = new(PineTypeKind.Error, "error", null);
    public static readonly PineValueType AnyType = new(PineTypeKind.Any, "any", null);
    public static readonly PineValueType AnyEnumType = new(PineTypeKind.AnyEnum, "enum", null);

    public static PineValueType With(PineValueType type, PineQualifier? qualifier) =>
        new(type.Kind, type.Name, qualifier, type.Arguments);

    public static PineValueType Primitive(PineTypeKind kind, PineQualifier qualifier)
    {
        var baseType = kind switch
        {
            PineTypeKind.Int => IntType,
            PineTypeKind.Float => FloatType,
            PineTypeKind.Bool => BoolType,
            PineTypeKind.Color => ColorType,
            PineTypeKind.String => StringType,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        return With(baseType, qualifier);
    }

    public static PineValueType Int(PineQualifier q = PineQualifier.Const) => Primitive(PineTypeKind.Int, q);
    public static PineValueType Float(PineQualifier q = PineQualifier.Const) => Primitive(PineTypeKind.Float, q);
    public static PineValueType Bool(PineQualifier q = PineQualifier.Const) => Primitive(PineTypeKind.Bool, q);
    public static PineValueType Color(PineQualifier q = PineQualifier.Const) => Primitive(PineTypeKind.Color, q);
    public static PineValueType String(PineQualifier q = PineQualifier.Const) => Primitive(PineTypeKind.String, q);

    public static PineValueType Reference(string name, PineQualifier? qualifier = null) =>
        new(PineTypeKind.Reference, name, qualifier);

    public static PineValueType Unique(string name, PineQualifier? qualifier = null) =>
        new(PineTypeKind.Unique, name, qualifier);

    public static PineValueType User(string name, PineQualifier? qualifier = null) =>
        new(PineTypeKind.User, name, qualifier);

    public static PineValueType Enum(string name, PineQualifier? qualifier = null) =>
        new(PineTypeKind.Enum, name, qualifier);

    public static PineValueType Array(PineValueType element, PineQualifier? qualifier = null) =>
        new(PineTypeKind.Array, "array", qualifier, new[] { element });

    public static PineValueType Matrix(PineValueType element, PineQualifier? qualifier = null) =>
        new(PineTypeKind.Matrix, "matrix", qualifier, new[] { element });

    public static PineValueType Map(PineValueType key, PineValueType value, PineQualifier? qualifier = null) =>
        new(PineTypeKind.Map, "map", qualifier, new[] { key, value });

    public static PineValueType Tuple(IReadOnlyList<PineValueType> items, PineQualifier? qualifier = null) =>
        new(PineTypeKind.Tuple, "tuple", qualifier, items);

    public static PineValueType Union(IReadOnlyList<PineValueType> alternatives)
    {
        if (alternatives.Count == 1) return alternatives[0];
        PineQualifier? qualifier = alternatives[0].Qualifier;
        foreach (var alternative in alternatives)
        {
            if (alternative.Qualifier != qualifier)
            {
                qualifier = null;
                break;
            }
        }
        return new(PineTypeKind.Union, "union", qualifier, alternatives);
    }

    public static PineValueType TypeVariable(string name, PineQualifier? qualifier = null) =>
        new(PineTypeKind.TypeVariable, name, qualifier);

    public static PineValueType Options(PineValueType value) =>
        new(PineTypeKind.Options, "options", null, new[] { value });

    public PineValueType ElementType => Arguments.Count > 0 ? Arguments[0] : ErrorType;
    public PineValueType KeyType => Arguments.Count > 0 ? Arguments[0] : ErrorType;
    public PineValueType ValueType => Arguments.Count > 1 ? Arguments[1] : ErrorType;

    public PineValueType WithQualifier(PineQualifier qualifier) => With(this, qualifier);

    public bool IsNumeric => Kind is PineTypeKind.Int or PineTypeKind.Float;
    public bool IsNa => Kind == PineTypeKind.Na;
    public bool IsErrorLike => Kind is PineTypeKind.Error or PineTypeKind.Any;
    public bool IsReferenceLike => Kind is PineTypeKind.Reference or PineTypeKind.User or PineTypeKind.Enum
        or PineTypeKind.AnyEnum or PineTypeKind.Array or PineTypeKind.Matrix or PineTypeKind.Map;

    public static bool IsReferenceName(string name) => name is
        "line" or "label" or "box" or "table" or "linefill" or "polyline" or "chart.point" or
        "footprint" or "volume_row" or "tile.chart" or "tile.chart.plot" or "tile.table" or
        "tile.table.header_cell" or "hline";

    public static bool TryParseCatalogueType(string text, out PineValueType type)
    {
        type = ErrorType;
        if (string.IsNullOrWhiteSpace(text)) return false;
        int pos = 0;
        if (!ParseTypeAt(text, ref pos, out type)) return false;
        SkipSpace(text, ref pos);
        return pos == text.Length;
    }

    private static bool ParseTypeAt(string text, ref int pos, out PineValueType type)
    {
        type = ErrorType;
        SkipSpace(text, ref pos);
        PineQualifier? qualifier = null;
        int save = pos;
        string? word = ReadWord(text, ref pos);
        if (word is "const" or "input" or "simple" or "series")
        {
            qualifier = word switch
            {
                "const" => PineQualifier.Const,
                "input" => PineQualifier.Input,
                "simple" => PineQualifier.Simple,
                _ => PineQualifier.Series,
            };
            SkipSpace(text, ref pos);
        }
        else
        {
            pos = save;
        }

        if (pos >= text.Length) return false;
        if (text[pos] == '[')
        {
            pos++;
            var items = new List<PineValueType>();
            SkipSpace(text, ref pos);
            if (pos < text.Length && text[pos] != ']')
            {
                while (true)
                {
                    if (!ParseTypeAt(text, ref pos, out var item)) return false;
                    items.Add(item);
                    SkipSpace(text, ref pos);
                    if (pos + 2 < text.Length && text[pos] == '.' && text[pos + 1] == '.' && text[pos + 2] == '.')
                    {
                        pos += 3;
                        SkipSpace(text, ref pos);
                    }
                    if (pos < text.Length && text[pos] == ',')
                    {
                        pos++;
                        continue;
                    }
                    break;
                }
            }
            if (pos >= text.Length || text[pos] != ']') return false;
            pos++;
            type = new PineValueType(PineTypeKind.Tuple, "tuple", qualifier, items);
            return true;
        }

        string name = ReadDottedName(text, ref pos);
        if (name.Length == 0) return false;

        if (name == "options" && pos < text.Length && text[pos] == '<')
        {
            pos++;
            if (!ParseTypeAt(text, ref pos, out var inner)) return false;
            SkipSpace(text, ref pos);
            if (pos >= text.Length || text[pos] != '>') return false;
            pos++;
            type = With(Options(inner), qualifier);
            return true;
        }

        if (pos < text.Length && text[pos] == '<')
        {
            pos++;
            var args = new List<PineValueType>();
            SkipSpace(text, ref pos);
            if (pos < text.Length && text[pos] != '>')
            {
                while (true)
                {
                    if (!ParseTypeAt(text, ref pos, out var arg)) return false;
                    args.Add(arg);
                    SkipSpace(text, ref pos);
                    if (pos < text.Length && text[pos] == ',')
                    {
                        pos++;
                        continue;
                    }
                    break;
                }
            }
            if (pos >= text.Length || text[pos] != '>') return false;
            pos++;
            type = name switch
            {
                "array" when args.Count == 1 => Array(args[0], qualifier),
                "matrix" when args.Count == 1 => Matrix(args[0], qualifier),
                "map" when args.Count == 2 => Map(args[0], args[1], qualifier),
                _ => new PineValueType(PineTypeKind.Union, name, qualifier, args),
            };
            return true;
        }

        if (name == "...") return false;
        var parsed = ParseSimpleName(name, qualifier);
        SkipSpace(text, ref pos);
        if (pos < text.Length && text[pos] == '|')
        {
            var alternatives = new List<PineValueType> { parsed };
            while (pos < text.Length && text[pos] == '|')
            {
                pos++;
                if (!ParseTypeAt(text, ref pos, out var next)) return false;
                if (next.Kind == PineTypeKind.Union)
                {
                    foreach (var item in next.Arguments)
                        alternatives.Add(item.Qualifier is null && qualifier is not null
                            ? With(item, qualifier)
                            : item);
                }
                else
                {
                    alternatives.Add(next.Qualifier is null && qualifier is not null
                        ? With(next, qualifier)
                        : next);
                }
                SkipSpace(text, ref pos);
            }
            type = Union(alternatives);
            return true;
        }
        type = parsed;
        return true;
    }

    private static PineValueType ParseSimpleName(string name, PineQualifier? qualifier) => name switch
    {
        "int" => With(IntType, qualifier),
        "float" => With(FloatType, qualifier),
        "bool" => With(BoolType, qualifier),
        "color" => With(ColorType, qualifier),
        "string" => With(StringType, qualifier),
        "na" => With(NaType, qualifier),
        "void" => With(VoidType, qualifier),
        "any" => With(AnyType, qualifier),
        "enum" => With(AnyEnumType, qualifier),
        "T" or "K" or "V" => TypeVariable(name, qualifier),
        _ when IsReferenceName(name) => Reference(name, qualifier),
        _ => Unique(name, qualifier),
    };

    private static string ReadDottedName(string text, ref int pos)
    {
        int start = pos;
        while (pos < text.Length &&
               (char.IsLetterOrDigit(text[pos]) || text[pos] == '_' || text[pos] == '.'))
            pos++;
        return text[start..pos];
    }

    private static string? ReadWord(string text, ref int pos)
    {
        int start = pos;
        while (pos < text.Length && char.IsLetter(text[pos])) pos++;
        if (pos == start) return null;
        return text[start..pos];
    }

    private static void SkipSpace(string text, ref int pos)
    {
        while (pos < text.Length && char.IsWhiteSpace(text[pos])) pos++;
    }

    public string Display => PineTypeWords.Describe(this);

    public override string ToString() => Display;
}
