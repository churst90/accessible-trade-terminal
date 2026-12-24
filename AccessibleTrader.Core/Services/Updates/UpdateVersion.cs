using System.Reflection;

namespace AccessibleTrader.Core.Services.Updates;

/// <summary>
/// A release version, major.minor.patch. A pre-release (anything with a '-') is not a version the
/// updater will offer, so it does not parse: "0-rc1" is not a number.
/// </summary>
public readonly record struct UpdateVersion(int Major, int Minor, int Patch) : IComparable<UpdateVersion>
{
    public static bool TryParse(string? text, out UpdateVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string s = text.Trim();
        if (s.StartsWith('v') || s.StartsWith('V')) s = s[1..];
        int plus = s.IndexOf('+');
        if (plus >= 0) s = s[..plus];
        string[] parts = s.Split('.');
        if (parts.Length != 3) return false;
        if (!int.TryParse(parts[0], System.Globalization.NumberStyles.None, null, out int major)
            || !int.TryParse(parts[1], System.Globalization.NumberStyles.None, null, out int minor)
            || !int.TryParse(parts[2], System.Globalization.NumberStyles.None, null, out int patch))
            return false;
        version = new UpdateVersion(major, minor, patch);
        return true;
    }

    /// <summary>The running app's version, from the informational version the build stamps.</summary>
    public static UpdateVersion? Running(Assembly? assembly = null)
    {
        string? info = (assembly ?? Assembly.GetEntryAssembly() ?? typeof(UpdateVersion).Assembly)
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        return TryParse(info, out var v) ? v : null;
    }

    public int CompareTo(UpdateVersion other) =>
        Major != other.Major ? Major.CompareTo(other.Major)
        : Minor != other.Minor ? Minor.CompareTo(other.Minor)
        : Patch.CompareTo(other.Patch);

    public static bool operator >(UpdateVersion a, UpdateVersion b) => a.CompareTo(b) > 0;
    public static bool operator <(UpdateVersion a, UpdateVersion b) => a.CompareTo(b) < 0;

    public override string ToString() => $"{Major}.{Minor}.{Patch}";
}
