using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace AccessibleTrader.WebHost.Services.SecretStore
{
    /// <summary>
    /// Pure builders for the external-tool commands, so a test can prove the secret is in
    /// STDIN and never in the argument list (which any local user sees in <c>ps</c>).
    /// Values travel base64-encoded: no whitespace, quotes or newlines to mis-parse.
    /// </summary>
    public static class SecretToolCommands
    {
        public const string Service = "AccessibleTrader.WebHost";
        public const string Label = "Accessible Trade Terminal";

        /// <summary>Stable account name: the key is hashed like the file names, so it never needs quoting.</summary>
        public static string Account(string key) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

        public static string Encode(string value) => Convert.ToBase64String(Encoding.UTF8.GetBytes(value));

        public static string? Decode(string? text)
        {
            var trimmed = text?.Trim();
            if (string.IsNullOrEmpty(trimmed)) return null;
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(trimmed)); }
            catch (FormatException) { return null; }
        }

        // ---- Linux: secret-tool (libsecret). The password is read from stdin. ----
        public static string[] LinuxStoreArgs(string key) =>
            new[] { "store", "--label=" + Label, "application", Service, "key", Account(key) };
        public static string LinuxStoreStdin(string value) => Encode(value);
        public static string[] LinuxLookupArgs(string key) => new[] { "lookup", "application", Service, "key", Account(key) };
        public static string[] LinuxClearArgs(string key) => new[] { "clear", "application", Service, "key", Account(key) };

        // ---- macOS: `security -i` reads its commands from stdin, so -w SECRET is not in argv. ----
        public static string[] MacInteractiveArgs() => new[] { "-i" };
        public static string MacStoreStdin(string key, string value) =>
            $"add-generic-password -U -s \"{Service}\" -a \"{Account(key)}\" -l \"{Label}\" -w \"{Encode(value)}\"\n";
        public static string[] MacFindArgs(string key) =>
            new[] { "find-generic-password", "-s", Service, "-a", Account(key), "-w" };
        public static string[] MacDeleteArgs(string key) =>
            new[] { "delete-generic-password", "-s", Service, "-a", Account(key) };

        /// <summary>Runs a tool with stdin supplied, a hard timeout, and no secret in any log.</summary>
        internal static (int ExitCode, string StdOut) Run(string exe, IReadOnlyList<string> args, string? stdin, TimeSpan timeout)
        {
            var psi = new ProcessStartInfo(exe)
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("tool did not start");
            var outTask = p.StandardOutput.ReadToEndAsync();
            var errTask = p.StandardError.ReadToEndAsync();
            if (stdin != null) p.StandardInput.Write(stdin);
            p.StandardInput.Close();
            if (!p.WaitForExit((int)timeout.TotalMilliseconds))
            {
                try { p.Kill(entireProcessTree: true); } catch { /* best effort */ }
                return (-1, "");
            }
            p.WaitForExit();
            errTask.Wait(1000);
            return (p.ExitCode, outTask.Wait(1000) ? outTask.Result : "");
        }

        /// <summary>First executable named <paramref name="name"/> on PATH, or null. Does not run it.</summary>
        internal static string? FindOnPath(string name, string? pathVariable)
        {
            if (string.IsNullOrEmpty(pathVariable)) return null;
            foreach (var dir in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    var candidate = Path.Combine(dir, name);
                    if (File.Exists(candidate)) return candidate;
                }
                catch { /* bad PATH entry */ }
            }
            return null;
        }
    }
}
