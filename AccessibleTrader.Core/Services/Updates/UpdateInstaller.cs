using System.IO.Compression;

namespace AccessibleTrader.Core.Services.Updates;

/// <summary>A downloaded, checked update, ready for <see cref="UpdateInstaller.PlanRestart"/>.</summary>
/// <param name="SetupPath">The downloaded Setup.exe, for <see cref="UpdatePackage.KindWindowsSetup"/>; otherwise null.</param>
public sealed record UpdateStaged(UpdateVersion Version, string Kind, string? SetupPath);

public sealed record UpdateStageResult(bool Ok, string Message, UpdateStaged? Staged = null);

/// <summary>
/// What the app does to finish an update: start <see cref="FileName"/> (when set) with
/// <see cref="Arguments"/>, then exit with <see cref="ExitCode"/>. When <see cref="Problem"/> is set
/// the update cannot finish from inside the app, and that sentence says what to do.
/// </summary>
public sealed record UpdateRestartPlan(string? FileName, IReadOnlyList<string> Arguments, int ExitCode, string? Problem = null);

/// <summary>
/// Downloads the file a check found, checks it against the signed manifest and gets it ready to go
/// in (docs/UPDATER_DESIGN.md section 5). Nothing the running copy uses is touched: a zip is
/// unpacked into <c>app.new</c> beside <c>app</c>, with <c>app.new/.complete</c> written last, and
/// the launcher or starter swaps it in once the app has exited.
/// </summary>
public sealed class UpdateInstaller
{
    /// <summary>The exit code that tells the Linux and macOS starters to swap and start again.</summary>
    public const int RestartExitCode = 75;
    /// <summary>Set by the Linux and macOS starters that understand <see cref="RestartExitCode"/>.</summary>
    public const string StarterVariable = "ATT_STARTER";
    public const string StarterRestartsOn75 = "restart-on-75";
    public const string NewFolder = "app.new";
    public const string CompleteMark = ".complete";

    public const string DamagedFailure =
        "The download was damaged and was discarded. Nothing was installed. Choose Download update to try again.";
    public const string DiskFullFailure =
        "There is not enough free disk space for the update. Nothing was installed. "
        + "Free some space, then choose Download update to try again.";
    public const string LayoutFailure =
        "This copy is not in the folder layout of the download, so it cannot update itself. "
        + "Download the new version from the website.";

    public static string RuntimeMissing(UpdateVersion v, string runtime) =>
        $"Version {v} needs the .NET {runtime} Desktop Runtime, which is not installed. Install it from dot.net, then try again.";

    private readonly IUpdateFetcher _fetch;
    private readonly Version _runtime;

    /// <summary>Unpacks into app.new. Tests replace it to fail the way a full disk does.</summary>
    internal Action<string, string, string> UnpackFiles { get; init; } = Unpack;

    /// <param name="runningRuntime">
    /// The .NET runtime this process runs on; null means <see cref="Environment.Version"/>. The
    /// desktop app rolls forward to the newest patch installed, so this is the newest there is.
    /// </param>
    public UpdateInstaller(IUpdateFetcher fetch, Version? runningRuntime = null)
    {
        _fetch = fetch;
        _runtime = runningRuntime ?? Environment.Version;
    }

    /// <param name="appDirectory">The running copy's <c>app</c> folder (where its marker is).</param>
    /// <param name="downloadDirectory">Where the download is kept until it is checked.</param>
    /// <param name="progress">The fraction downloaded, 0 to 1, when the size is known.</param>
    public async Task<UpdateStageResult> StageAsync(UpdateManifest manifest, UpdatePackage package, string appDirectory,
        string downloadDirectory, IProgress<double>? progress, CancellationToken ct)
    {
        var version = manifest.Version;
        string asset = package.AssetFor(version);
        if (!package.InstallsItself || !manifest.Assets.ContainsKey(asset))
            return new(false, UpdateChecker.SignatureFailure);

        // The desktop app is framework-dependent; the WebHost carries its own runtime.
        if (package.Kind is UpdatePackage.KindWindowsSetup or UpdatePackage.KindWindowsZip
            && Version.TryParse(manifest.DotnetRuntime, out var needed) && needed > _runtime)
            return new(false, RuntimeMissing(version, manifest.DotnetRuntime!));

        string? root = null;
        if (package.Kind != UpdatePackage.KindWindowsSetup)
        {
            var app = new DirectoryInfo(Path.TrimEndingDirectorySeparator(Path.GetFullPath(appDirectory)));
            if (!string.Equals(app.Name, "app", StringComparison.Ordinal) || app.Parent == null)
                return new(false, LayoutFailure);
            root = app.Parent.FullName;
        }

        Directory.CreateDirectory(downloadDirectory);
        string file = Path.Combine(downloadDirectory, asset);
        string part = file + ".part";
        try
        {
            bool found;
            await using (var to = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
                found = await _fetch.DownloadAsync(UpdateChecker.AssetUri("v" + version, asset), to, progress, ct)
                    .ConfigureAwait(false);
            if (!found)
            {
                TryDelete(part);
                return new(false, UpdateChecker.NetworkFailure);
            }

            bool matches;
            await using (var read = File.OpenRead(part)) matches = manifest.Matches(asset, read);
            if (!matches)
            {
                TryDelete(part);
                return new(false, DamagedFailure);
            }
            File.Move(part, file, overwrite: true);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            TryDelete(part);
            return new(false, IsDiskFull(ex) ? DiskFullFailure : UpdateChecker.NetworkFailure);
        }

        if (root == null)
            return new(true, $"Version {version} is downloaded and checked.", new(version, package.Kind, file));

        string staged = Path.Combine(root, NewFolder);
        try
        {
            UnpackFiles(file, staged, package.Kind);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            TryDeleteDirectory(staged);
            return new(false, IsDiskFull(ex) ? DiskFullFailure : DamagedFailure);
        }
        finally
        {
            TryDelete(file);
        }
        return new(true, $"Version {version} is downloaded and checked.", new(version, package.Kind, null));
    }

    /// <summary>
    /// Unpacks the zip's <c>&lt;top folder&gt;/app/</c> into <paramref name="staged"/> and marks it
    /// complete. Refuses a zip whose entries leave the folder, or whose own marker is of another
    /// kind (the right file name with the wrong contents cannot pass the hash, so this is a last
    /// check on the packaging, not on an attacker).
    /// </summary>
    internal static void Unpack(string zipPath, string staged, string kind)
    {
        TryDeleteDirectory(staged);
        if (Directory.Exists(staged)) throw new IOException($"{staged} could not be cleared.");
        string target = Path.GetFullPath(staged) + Path.DirectorySeparatorChar;

        using (var zip = ZipFile.OpenRead(zipPath))
        {
            string? top = null;
            foreach (var entry in zip.Entries)
            {
                string name = entry.FullName.Replace('\\', '/');
                int slash = name.IndexOf('/');
                if (slash <= 0) throw new InvalidDataException($"{name} is not inside the zip's one folder.");
                string first = name[..slash];
                if (top == null) top = first;
                else if (first != top) throw new InvalidDataException($"The zip has more than one top folder ({top}, {first}).");

                string rest = name[(slash + 1)..];
                if (!rest.StartsWith("app/", StringComparison.Ordinal)) continue;
                string inside = rest["app/".Length..];
                if (inside.Length == 0) continue;

                string dest = Path.GetFullPath(Path.Combine(staged, inside));
                if (!dest.StartsWith(target, StringComparison.Ordinal))
                    throw new InvalidDataException($"{name} would be written outside {staged}.");
                if (name.EndsWith('/'))
                {
                    Directory.CreateDirectory(dest);
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                entry.ExtractToFile(dest);   // keeps the Unix permissions the zip recorded
            }
        }
        // A zip with no app/ fails here too: the marker must come from inside it.

        var marker = UpdatePackage.TryLoad(staged);
        if (marker == null || marker.Kind != kind)
            throw new InvalidDataException($"The new version's {UpdatePackage.FileName} is not a {kind} marker.");
        File.WriteAllText(Path.Combine(staged, CompleteMark), "");
    }

    /// <summary>
    /// How the app hands over to the program that finishes the update, per kind (section 5).
    /// </summary>
    /// <param name="appDirectory">The running copy's <c>app</c> folder.</param>
    /// <param name="processId">This process, for the launcher to wait on.</param>
    /// <param name="starter">The <see cref="StarterVariable"/> environment variable.</param>
    public static UpdateRestartPlan PlanRestart(UpdateStaged staged, string appDirectory, int processId, string? starter)
    {
        string root = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(appDirectory)))!;
        string launcher = Path.Combine(root, "Accessible Trader.exe");
        string pid = processId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (staged.Kind is UpdatePackage.KindWindowsZip or UpdatePackage.KindWebHostWindows && !File.Exists(launcher))
            return new(null, Array.Empty<string>(), 0, LayoutFailure);
        return staged.Kind switch
        {
            UpdatePackage.KindWindowsSetup => new(staged.SetupPath,
                new[] { "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/RELAUNCH" }, 0),
            UpdatePackage.KindWindowsZip => new(launcher, new[] { "--apply-update", pid }, 0),
            // The server's browser tab is already open, and reloads itself; no second tab.
            UpdatePackage.KindWebHostWindows => new(launcher, new[] { "--apply-update", pid, "--no-launch" }, 0),
            UpdatePackage.KindWebHostLinux or UpdatePackage.KindWebHostMacOs => starter == StarterRestartsOn75
                ? new(null, Array.Empty<string>(), RestartExitCode)
                : new(null, Array.Empty<string>(), 0,
                    $"Version {staged.Version} is ready. It goes in the next time Accessible Trader is started with "
                    + (staged.Kind == UpdatePackage.KindWebHostLinux ? "accessible-trader" : "Accessible Trader.command")
                    + ", the starter in its folder."),
            _ => new(null, Array.Empty<string>(), 0, LayoutFailure),
        };
    }

    /// <summary>
    /// A write that failed for lack of space: ENOSPC (28 on Linux and macOS), or on Windows
    /// ERROR_DISK_FULL and ERROR_HANDLE_DISK_FULL as HRESULTs. .NET puts these in the HResult.
    /// </summary>
    internal static bool IsDiskFull(Exception ex) =>
        ex is IOException { HResult: 28 or unchecked((int)0x80070070) or unchecked((int)0x80070027) };

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
