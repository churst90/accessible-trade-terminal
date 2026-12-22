using System.Reflection;
using System.Text.Json;

namespace AccessibleTrader.Core.PineScript.Semantics;

public sealed class PineBuiltinParameter
{
    public required string Name { get; init; }
    public required string TypeText { get; init; }
    public required PineValueType Type { get; init; }
    public bool Optional { get; init; }
    public bool Variadic { get; init; }
    public string? Default { get; init; }
}

public sealed class PineBuiltinOverload
{
    public required IReadOnlyList<int> Versions { get; init; }
    public required IReadOnlyList<PineBuiltinParameter> Parameters { get; init; }
    public required string ReturnsText { get; init; }
    public required PineValueType Returns { get; init; }
}

public sealed class PineBuiltinFunction
{
    public required string Name { get; init; }
    public required IReadOnlyList<int> Versions { get; init; }
    public bool Method { get; init; }
    public IReadOnlyList<string> TypeParameters { get; init; } = Array.Empty<string>();
    public required IReadOnlyList<PineBuiltinOverload> Overloads { get; init; }

    public IEnumerable<PineBuiltinOverload> OverloadsFor(int version) =>
        Overloads.Where(o => o.Versions.Contains(version));
}

public sealed class PineBuiltinValue
{
    public required string Name { get; init; }
    public required IReadOnlyList<int> Versions { get; init; }
    public required string TypeText { get; init; }
    public required PineValueType Type { get; init; }
}

public sealed class PineBuiltinType
{
    public required string Name { get; init; }
    public required IReadOnlyList<int> Versions { get; init; }
}

public sealed class PineBuiltins
{
    private static readonly Lazy<PineBuiltins> Shared = new(Load, LazyThreadSafetyMode.ExecutionAndPublication);

    public static PineBuiltins Instance => Shared.Value;

    public IReadOnlyDictionary<string, PineBuiltinFunction> Functions { get; }
    public IReadOnlyDictionary<string, PineBuiltinValue> Variables { get; }
    public IReadOnlyDictionary<string, PineBuiltinValue> Constants { get; }
    public IReadOnlyDictionary<string, PineBuiltinType> Types { get; }
    public int ParsedTypeCount { get; }
    public IReadOnlySet<string> TypeNames { get; }
    public int FunctionEntryCount { get; }

    private PineBuiltins(
        Dictionary<string, PineBuiltinFunction> functions,
        Dictionary<string, PineBuiltinValue> variables,
        Dictionary<string, PineBuiltinValue> constants,
        Dictionary<string, PineBuiltinType> types,
        int parsedTypeCount,
        HashSet<string> typeNames,
        int functionEntryCount)
    {
        Functions = functions;
        Variables = variables;
        Constants = constants;
        Types = types;
        ParsedTypeCount = parsedTypeCount;
        TypeNames = typeNames;
        FunctionEntryCount = functionEntryCount;
    }

    public PineBuiltinFunction? FindFunction(string name) =>
        Functions.TryGetValue(name, out var f) ? f : null;

    public PineBuiltinValue? FindValue(string name) =>
        Variables.TryGetValue(name, out var v) ? v :
        Constants.TryGetValue(name, out var c) ? c : null;

    public PineBuiltinValue? FindVariable(string name) =>
        Variables.TryGetValue(name, out var v) ? v : null;

    public PineBuiltinValue? FindConstant(string name) =>
        Constants.TryGetValue(name, out var c) ? c : null;

    public PineBuiltinType? FindType(string name) =>
        Types.TryGetValue(name, out var t) ? t : null;

    public bool NameExistsAnyVersion(string name) =>
        Functions.ContainsKey(name) || Variables.ContainsKey(name) ||
        Constants.ContainsKey(name) || Types.ContainsKey(name);

    private sealed class RawCatalogue
    {
        public List<RawFunction>? Functions { get; set; }
        public List<RawValue>? Variables { get; set; }
        public List<RawValue>? Constants { get; set; }
        public List<RawType>? Types { get; set; }
    }

    private sealed class RawFunction
    {
        public List<int>? Versions { get; set; }
        public string? Name { get; set; }
        public bool Method { get; set; }
        public List<string>? TypeParams { get; set; }
        public List<RawOverload>? Overloads { get; set; }
    }

    private sealed class RawOverload
    {
        public List<RawParameter>? Params { get; set; }
        public string? Returns { get; set; }
    }

    private sealed class RawParameter
    {
        public string? Name { get; set; }
        public string? Type { get; set; }
        public bool Optional { get; set; }
        public bool Variadic { get; set; }
        public string? Default { get; set; }
    }

    private sealed class RawValue
    {
        public List<int>? Versions { get; set; }
        public string? Name { get; set; }
        public string? Type { get; set; }
    }

    private sealed class RawType
    {
        public List<int>? Versions { get; set; }
        public string? Name { get; set; }
    }

    private static PineBuiltins Load()
    {
        var assembly = typeof(PineBuiltins).Assembly;
        const string resource = "AccessibleTrader.Core.Resources.PineScript.pine-builtins.json";
        using var stream = assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("The embedded Pine built-in catalogue is missing.");
        var raw = JsonSerializer.Deserialize<RawCatalogue>(stream,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException("The Pine built-in catalogue could not be read.");

        int parsedTypeCount = 0;
        var typeNames = new HashSet<string>(StringComparer.Ordinal);
        void CollectNames(PineValueType type)
        {
            switch (type.Kind)
            {
                case PineTypeKind.Reference:
                case PineTypeKind.Unique:
                    typeNames.Add(type.Name);
                    break;
                case PineTypeKind.Array:
                case PineTypeKind.Matrix:
                case PineTypeKind.Map:
                case PineTypeKind.Tuple:
                case PineTypeKind.Union:
                case PineTypeKind.Options:
                    foreach (var arg in type.Arguments) CollectNames(arg);
                    break;
            }
        }
        PineValueType ParseType(string text, string context)
        {
            parsedTypeCount++;
            if (!PineValueType.TryParseCatalogueType(text, out var type))
                throw new InvalidOperationException($"Unreadable type '{text}' in {context}.");
            CollectNames(type);
            return type;
        }

        var rawFunctions = raw.Functions ?? new List<RawFunction>();
        var rawVariables = raw.Variables ?? new List<RawValue>();
        var rawConstants = raw.Constants ?? new List<RawValue>();

        var corrections = PineBuiltinCorrections.All;

        var functions = new Dictionary<string, PineBuiltinFunction>(StringComparer.Ordinal);
        foreach (var group in rawFunctions.GroupBy(f => f.Name ?? string.Empty, StringComparer.Ordinal))
        {
            var entries = group.ToList();
            var versions = entries.SelectMany(e => e.Versions ?? new List<int>())
                .Distinct().OrderBy(v => v).ToList();
            bool method = entries.Any(e => e.Method);
            var typeParams = entries.SelectMany(e => e.TypeParams ?? new List<string>())
                .Distinct(StringComparer.Ordinal).ToList();
            var overloads = new List<PineBuiltinOverload>();
            foreach (var entry in entries)
            {
                foreach (var ov in entry.Overloads ?? new List<RawOverload>())
                {
                    var parameters = new List<PineBuiltinParameter>();
                    foreach (var p in ov.Params ?? new List<RawParameter>())
                    {
                        string pname = p.Name ?? string.Empty;
                        string ptype = p.Type ?? "any";
                        bool optional = p.Optional;
                        bool variadic = p.Variadic;
                        string? typeText = ptype;
                        foreach (var correction in corrections)
                        {
                            if (!string.Equals(correction.Function, group.Key, StringComparison.Ordinal)) continue;
                            if (!string.Equals(correction.Parameter, pname, StringComparison.Ordinal)) continue;
                            if (correction.MakeOptional) optional = true;
                            if (correction.NewType is not null) typeText = correction.NewType;
                        }
                        parameters.Add(new PineBuiltinParameter
                        {
                            Name = pname,
                            TypeText = typeText!,
                            Type = ParseType(typeText!, $"{group.Key}.{pname}"),
                            Optional = optional,
                            Variadic = variadic,
                            Default = p.Default,
                        });
                    }
                    string returnsText = ov.Returns ?? "any";
                    var relevant = corrections.Where(c =>
                        string.Equals(c.Function, group.Key, StringComparison.Ordinal) &&
                        c.Parameter is null && c.NewReturns is not null);
                    foreach (var correction in relevant) returnsText = correction.NewReturns!;
                    overloads.Add(new PineBuiltinOverload
                    {
                        Versions = entry.Versions ?? new List<int>(),
                        Parameters = parameters,
                        ReturnsText = returnsText,
                        Returns = ParseType(returnsText, $"{group.Key} return"),
                    });
                }
            }
            foreach (var correction in corrections)
            {
                if (!string.Equals(correction.Function, group.Key, StringComparison.Ordinal)) continue;
                if (correction.AddParameter is null) continue;
                var paramParts = correction.AddParameter.Split(':', 2);
                string addName = paramParts[0];
                string addTypeText = paramParts.Length > 1 ? paramParts[1] : "any";
                var addType = ParseType(addTypeText, $"{group.Key}.{addName}");
                var allowedVersions = correction.AddParameterVersions is null
                    ? null
                    : correction.AddParameterVersions.Split(',').Select(int.Parse).ToHashSet();
                foreach (var overload in overloads.ToList())
                {
                    if (allowedVersions is not null &&
                        !overload.Versions.Any(v => allowedVersions.Contains(v))) continue;
                    if (overload.Parameters.Any(p => p.Name == addName)) continue;
                    var list = overload.Parameters.ToList();
                    list.Add(new PineBuiltinParameter
                    {
                        Name = addName,
                        TypeText = addTypeText,
                        Type = addType,
                        Optional = true,
                        Variadic = false,
                    });
                    var replacement = new PineBuiltinOverload
                    {
                        Versions = overload.Versions,
                        Parameters = list,
                        ReturnsText = overload.ReturnsText,
                        Returns = overload.Returns,
                    };
                    int idx = overloads.IndexOf(overload);
                    overloads[idx] = replacement;
                }
            }

            foreach (var correction in corrections)
            {
                if (!string.Equals(correction.Function, group.Key, StringComparison.Ordinal)) continue;
                if (correction.AddOverloadParameter is null) continue;
                var parts = correction.AddOverloadParameter.Split(':', 2);
                string pname = parts[0];
                string ptype = parts.Length > 1 ? parts[1] : "any";
                var paramType = ParseType(ptype, $"{group.Key}.{pname}");
                foreach (int version in versions)
                {
                    bool already = overloads.Any(o => o.Versions.Contains(version) &&
                        o.Parameters.Count == 1 && o.Parameters[0].Name == pname);
                    if (already) continue;
                    string returnsText = correction.AddOverloadReturns ?? "any";
                    var returnsType = ParseType(returnsText, $"{group.Key} return");
                    overloads.Add(new PineBuiltinOverload
                    {
                        Versions = new List<int> { version },
                        Parameters = new List<PineBuiltinParameter>
                        {
                            new()
                            {
                                Name = pname,
                                TypeText = ptype,
                                Type = paramType,
                                Optional = false,
                                Variadic = false,
                            },
                        },
                        ReturnsText = returnsText,
                        Returns = returnsType,
                    });
                }
            }
            functions[group.Key] = new PineBuiltinFunction
            {
                Name = group.Key,
                Versions = versions,
                Method = method,
                TypeParameters = typeParams,
                Overloads = overloads,
            };
        }

        foreach (var correction in corrections)
        {
            if (correction.AddFunctionParameter is null) continue;
            string fnName = correction.Function;
            if (functions.ContainsKey(fnName)) continue;
            var versionsList = (correction.AddFunctionVersions ?? "5,6").Split(',')
                .Select(s => int.Parse(s.Trim())).ToList();
            var fnParts = correction.AddFunctionParameter.Split(':', 2);
            string pname = fnParts[0];
            string ptype = fnParts.Length > 1 ? fnParts[1] : "any";
            string rtype = correction.AddFunctionReturns ?? "any";
            var fnOverload = new PineBuiltinOverload
            {
                Versions = versionsList,
                Parameters = new List<PineBuiltinParameter>
                {
                    new()
                    {
                        Name = pname,
                        TypeText = ptype,
                        Type = ParseType(ptype, $"{fnName}.{pname}"),
                        Optional = false,
                        Variadic = false,
                    },
                },
                ReturnsText = rtype,
                Returns = ParseType(rtype, $"{fnName} return"),
            };
            functions[fnName] = new PineBuiltinFunction
            {
                Name = fnName,
                Versions = versionsList,
                Overloads = new List<PineBuiltinOverload> { fnOverload },
            };
        }

        PineBuiltinValue ParseValue(RawValue v)
        {
            string typeText = v.Type ?? "any";
            var name = v.Name ?? string.Empty;
            foreach (var correction in corrections)
            {
                if (correction.Parameter is null && correction.NewType is not null &&
                    string.Equals(correction.Function, name, StringComparison.Ordinal))
                    typeText = correction.NewType;
            }
            return new PineBuiltinValue
            {
                Name = name,
                Versions = v.Versions ?? new List<int>(),
                TypeText = typeText,
                Type = ParseType(typeText, name),
            };
        }

        var variables = new Dictionary<string, PineBuiltinValue>(StringComparer.Ordinal);
        foreach (var v in rawVariables)
        {
            if (v.Name is null) continue;
            variables[v.Name] = ParseValue(v);
        }
        var constants = new Dictionary<string, PineBuiltinValue>(StringComparer.Ordinal);
        foreach (var v in rawConstants)
        {
            if (v.Name is null) continue;
            constants[v.Name] = ParseValue(v);
        }
        var types = new Dictionary<string, PineBuiltinType>(StringComparer.Ordinal);
        foreach (var t in raw.Types ?? new List<RawType>())
        {
            if (t.Name is null) continue;
            types[t.Name] = new PineBuiltinType
            {
                Name = t.Name,
                Versions = t.Versions ?? new List<int>(),
            };
        }

        foreach (var name in types.Keys) typeNames.Add(name);
        return new PineBuiltins(functions, variables, constants, types, parsedTypeCount, typeNames,
            rawFunctions.Count);
    }
}
