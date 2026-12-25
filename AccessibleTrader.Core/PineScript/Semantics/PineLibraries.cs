using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.Core.PineScript.Semantics;

/// <summary>Where an import finds a library's source: the user's saved libraries, keyed by author,
/// name and version as the import statement spells them.</summary>
public interface IPineLibrarySource
{
    string? FindSource(string user, string name, int version);
}

/// <summary>Library sources held in memory. Authors and names match without regard to case.</summary>
public sealed class PineLibrarySourceMap : IPineLibrarySource
{
    private readonly Dictionary<string, string> _sources = new(StringComparer.OrdinalIgnoreCase);

    public void Add(string user, string name, int version, string source) =>
        _sources[Key(user, name, version)] = source;

    public string? FindSource(string user, string name, int version) =>
        _sources.TryGetValue(Key(user, name, version), out var source) ? source : null;

    public static string Key(string user, string name, int version) =>
        user + "/" + name + "/" + version.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>A library a script imports, as lowering needs it: its tree and the global declarations its
/// functions and types read (only those run; a library's own plots and inputs never do).</summary>
public sealed class PineBoundLibrary
{
    public required PineImportStatement Import { get; init; }
    public required string Key { get; init; }
    public required PineSyntaxTree Tree { get; init; }
    public required IReadOnlyList<PineStatement> NeededGlobals { get; init; }

    /// <summary>"The library user/name version N", for messages.</summary>
    public string Named => $"The library {Import.User}/{Import.Library} version {Import.Version}";
}

internal sealed class PineLibraryModule
{
    public required PineImportStatement Import { get; init; }
    public required string Alias { get; init; }
    public required string Key { get; init; }
    public required PineSyntaxTree Tree { get; init; }
    public required PineBinder Binder { get; init; }
    public required int DiagnosticsAtLoad { get; init; }
}
