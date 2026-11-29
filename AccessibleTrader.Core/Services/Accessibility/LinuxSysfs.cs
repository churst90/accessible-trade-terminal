namespace AccessibleTrader.Core.Services.Accessibility
{
    /// <summary>
    /// Reading Linux's /sys and /proc for the serial braille drivers (the Dot Pad's
    /// and the Canute's port finders). Every root is a parameter so the tests can
    /// build a fake tree.
    /// </summary>
    internal static class LinuxSysfs
    {
        /// <summary>The real directory a path (or the link it is) leads to, or null when there is none.</summary>
        public static string? ResolveDirectory(string path)
        {
            try
            {
                var info = new DirectoryInfo(path);
                if (!info.Exists) return null;
                return info.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? info.FullName;
            }
            catch { return null; }
        }

        /// <summary>A sysfs attribute file's text, trimmed, or null when it is not there.</summary>
        public static string? ReadAttribute(string dir, string name)
        {
            try
            {
                string path = Path.Combine(dir, name);
                return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
            }
            catch { return null; }
        }

        /// <summary>Whether a process with this command name (/proc/N/comm) is running.</summary>
        public static bool IsProcessRunning(string procRoot, string command)
        {
            if (!Directory.Exists(procRoot)) return false;
            foreach (string dir in Directory.GetDirectories(procRoot))
            {
                if (!int.TryParse(Path.GetFileName(dir), out _)) continue;
                if (ReadAttribute(dir, "comm") == command) return true;
            }
            return false;
        }
    }
}
