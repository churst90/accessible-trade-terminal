namespace AccessibleTrader.Core.Services.Sharing;

/// <summary>
/// A shared chart's address, <c>s/&lt;link&gt;</c> under the terminal (shared charts piece 6). The
/// layout reads it from the page's address before startup runs, so the link opens in place of the
/// first-visit chart. Anything else is not a link: the page opens as usual.
/// </summary>
public static class SharedChartAddress
{
    /// <summary>The longest link accepted (the server's are 22 characters).</summary>
    public const int MaxLength = 64;

    /// <summary>
    /// The link in <paramref name="baseRelativePath"/> ("s/AbC...", what NavigationManager's
    /// ToBaseRelativePath gives), or null when the page is not a shared chart's.
    /// </summary>
    public static string? Read(string? baseRelativePath)
    {
        if (string.IsNullOrEmpty(baseRelativePath)) return null;
        string path = baseRelativePath;
        int cut = path.IndexOfAny(new[] { '?', '#' });
        if (cut >= 0) path = path[..cut];
        if (!path.StartsWith("s/", StringComparison.OrdinalIgnoreCase)) return null;
        string id = path[2..].TrimEnd('/');
        return IsId(id) ? id : null;
    }

    /// <summary>The length of a relay share's id (the desktop app's shares). The website's own are 22.</summary>
    public const int RelayIdLength = 24;

    /// <summary>True for an id the relay issued: a well-formed id of exactly <see cref="RelayIdLength"/> characters.</summary>
    public static bool IsRelayId(string? id) => id != null && id.Length == RelayIdLength && IsId(id);

    /// <summary>A share id as links carry them: 1 to <see cref="MaxLength"/> letters, digits, '-' or '_'.</summary>
    public static bool IsId(string? id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > MaxLength) return false;
        foreach (char c in id)
            if (!(char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_')) return false;
        return true;
    }
}
