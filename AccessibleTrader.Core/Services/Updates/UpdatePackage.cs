using System.Text.Json;

namespace AccessibleTrader.Core.Services.Updates;

/// <summary>
/// Which release download this copy came from, read from <c>update-package.json</c> beside the
/// app's own files. The packaging writes it; a source run, the hosted server and the demo have
/// none, and without it the updater does nothing (docs/UPDATER_DESIGN.md section 1).
/// </summary>
/// <param name="Kind">One of the <c>Kind*</c> constants.</param>
/// <param name="Asset">The release file for this kind, with <c>{version}</c> where the version goes.</param>
public sealed record UpdatePackage(string Kind, string Asset)
{
    public const string FileName = "update-package.json";

    public const string KindWindowsSetup = "windows-setup";
    public const string KindWindowsZip = "windows-zip";
    public const string KindWebHostWindows = "webhost-windows";
    public const string KindWebHostLinux = "webhost-linux";
    public const string KindWebHostMacOs = "webhost-macos";
    public const string KindMacOsApp = "macos-app";

    private static readonly string[] Kinds =
    {
        KindWindowsSetup, KindWindowsZip, KindWebHostWindows, KindWebHostLinux, KindWebHostMacOs, KindMacOsApp,
    };

    /// <summary>The download's name as the Updates tab says it.</summary>
    public string Description => Kind switch
    {
        KindWindowsSetup => "Windows installer",
        KindWindowsZip => "Windows folder",
        KindWebHostWindows => "Browser version for Windows",
        KindWebHostLinux => "Browser version for Linux",
        KindWebHostMacOs => "Browser version for macOS",
        KindMacOsApp => "Mac app",
        _ => Kind,
    };

    /// <summary>False for the Mac app, which runs sandboxed and cannot replace itself (section 6).</summary>
    public bool InstallsItself => Kind != KindMacOsApp;

    public string AssetFor(UpdateVersion version) => Asset.Replace("{version}", version.ToString(), StringComparison.Ordinal);

    /// <summary>
    /// The Mac app. It carries no marker: writing one into the bundle after the build would break
    /// its signature, and it is the only download built for Mac Catalyst, so the platform says it.
    /// </summary>
    public static readonly UpdatePackage MacOsApp = new(KindMacOsApp, "AccessibleTrader-macOS-{version}-universal.zip");

    /// <summary>This copy's package: its marker, or the Mac app on Mac Catalyst, or null (no updater).</summary>
    public static UpdatePackage? Detect(string appDirectory) =>
        TryLoad(appDirectory) ?? (OperatingSystem.IsMacCatalyst() ? MacOsApp : null);

    /// <summary>The marker in <paramref name="appDirectory"/>, or null when there is none or it is not usable.</summary>
    public static UpdatePackage? TryLoad(string appDirectory)
    {
        try
        {
            string path = Path.Combine(appDirectory, FileName);
            if (!File.Exists(path)) return null;
            return Parse(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static UpdatePackage? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            string? kind = root.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString() : null;
            string? asset = root.TryGetProperty("asset", out var a) && a.ValueKind == JsonValueKind.String ? a.GetString() : null;
            if (kind == null || !Kinds.Contains(kind)) return null;
            if (string.IsNullOrWhiteSpace(asset) || !asset.Contains("{version}", StringComparison.Ordinal)
                || asset.IndexOfAny(new[] { '/', '\\' }) >= 0) return null;
            return new UpdatePackage(kind, asset);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
