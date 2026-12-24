namespace AccessibleTrader.Launcher;

/// <summary>
/// Puts a downloaded update in place (docs/UPDATER_DESIGN.md section 5), the same rule as the
/// Linux and macOS starter scripts: the app unpacks the new version into <c>app.new</c> beside
/// <c>app</c> and writes <c>app.new\.complete</c> last; this renames <c>app</c> to <c>app.old</c>
/// and <c>app.new</c> to <c>app</c>, then deletes <c>app.old</c>. Any failure puts the old
/// <c>app</c> back. An <c>app.new</c> without <c>.complete</c> is a download that did not
/// finish, and is deleted.
///
/// <para>Linked into the tests, so it uses nothing of the launcher but the file system.</para>
/// </summary>
internal static class AppFolderSwap
{
    internal const string AppFolder = "app";
    internal const string NewFolder = "app.new";
    internal const string OldFolder = "app.old";
    internal const string CompleteMark = ".complete";

    /// <summary>The copy of the launcher each version carries inside <c>app</c>.</summary>
    internal const string LauncherCopy = "launcher.exe";

    internal enum Result { NothingWaiting, Unfinished, Installed, Failed }

    internal const string ApplyUpdate = "--apply-update";

    /// <summary>
    /// What the launcher does before it starts the app. With <c>--apply-update &lt;pid&gt;</c>
    /// first, the app that asked is waited for and the swap is tried for ten seconds; otherwise a
    /// finished update left waiting is tried once. After a swap the launcher replaces itself.
    /// Returns the arguments to pass on to the app.
    /// </summary>
    internal static string[] BeforeStart(string root, string self, string[] args, Action<int> waitForExit,
        Action<int>? sleep = null)
    {
        RemoveOldLauncher(self);
        int attempts = 1;
        if (args.Length >= 2 && args[0] == ApplyUpdate)
        {
            if (int.TryParse(args[1], out int pid)) waitForExit(pid);
            args = args[2..];
            attempts = 20;
        }
        if (Apply(root, attempts, sleep) == Result.Installed) ReplaceLauncher(root, self);
        return args;
    }

    /// <param name="root">The folder holding <c>app</c>, the launcher's own.</param>
    /// <param name="attempts">
    /// Renames are tried this many times, half a second apart: the app that just exited, or a
    /// virus scanner reading the new files, can hold the folders open for a moment.
    /// </param>
    /// <param name="move">Directory.Move; the tests make it fail.</param>
    internal static Result Apply(string root, int attempts = 1, Action<int>? sleep = null,
        Action<string, string>? move = null)
    {
        move ??= Directory.Move;
        string app = Path.Combine(root, AppFolder);
        string next = Path.Combine(root, NewFolder);
        string old = Path.Combine(root, OldFolder);
        if (!Directory.Exists(next)) return Result.NothingWaiting;
        if (!File.Exists(Path.Combine(next, CompleteMark)))
        {
            TryDelete(next);
            return Result.Unfinished;
        }

        TryDelete(old);
        for (int i = 0; ; i++)
        {
            try
            {
                move(app, old);
                break;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (i + 1 >= attempts) return Result.Failed;
                (sleep ?? Thread.Sleep)(500);
            }
        }
        try
        {
            move(next, app);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try { move(old, app); } catch (Exception) { }
            return Result.Failed;
        }
        try { File.Delete(Path.Combine(app, CompleteMark)); } catch (Exception) { }
        TryDelete(old);
        return Result.Installed;
    }

    /// <summary>
    /// Replaces the running launcher with the copy the update carried, when they differ. Windows
    /// will not overwrite a running exe but will rename it, so this one becomes
    /// <c>&lt;name&gt;.old</c> (deleted at the next start, by <see cref="RemoveOldLauncher"/>) and
    /// the copy takes its name. Any failure puts this one back.
    /// </summary>
    internal static bool ReplaceLauncher(string root, string launcherPath)
    {
        string copy = Path.Combine(root, AppFolder, LauncherCopy);
        if (!File.Exists(copy) || SameBytes(copy, launcherPath)) return false;
        string old = launcherPath + ".old";
        try
        {
            if (File.Exists(old)) File.Delete(old);
            File.Move(launcherPath, old);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        try
        {
            File.Copy(copy, launcherPath);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(launcherPath); } catch (Exception) { }
            try { File.Move(old, launcherPath); } catch (Exception) { }
            return false;
        }
    }

    internal static void RemoveOldLauncher(string launcherPath)
    {
        try { File.Delete(launcherPath + ".old"); } catch (Exception) { }
    }

    private static bool SameBytes(string a, string b) =>
        File.Exists(b) && File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));

    private static void TryDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (Exception) { }
    }
}
