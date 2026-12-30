using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;

namespace AccessibleTrader.Core.Services
{
    public interface IPluginLoaderService
    {
        /// <summary>
        /// Scans <paramref name="directory"/> for DLLs matching <paramref name="searchPattern"/>
        /// and instantiates every concrete type assignable to <typeparamref name="T"/>.
        /// The default pattern matches the trading-provider plugin convention
        /// (<c>AccessibleTrader.Plugins.*.dll</c>); strategy-plugin scanning passes
        /// the strategy-specific pattern so the two sets don't cross-contaminate.
        /// </summary>
        IEnumerable<T> LoadPlugins<T>(string directory, string searchPattern = "AccessibleTrader.Plugins.*.dll") where T : class;
        void UnloadAll();
    }

    /// <summary>One plugin file the policy saw: a display name, where it is and its SHA-256.</summary>
    public sealed record PluginFileRecord(string Name, string FilePath, string Sha256);

    /// <summary>
    /// Policy that decides which plugin DLLs are allowed to load.
    /// Populate <see cref="TrustedSha256"/> with the hex SHA-256 digest of every
    /// first-party DLL that should load without a prompt. When
    /// <see cref="RequireTrusted"/> is <c>true</c>, any DLL whose hash is not
    /// in the allow-list is skipped. When <c>false</c>, unknown DLLs still load
    /// but are logged as a warning so a build pipeline can flag them.
    ///
    /// <para><b>The user's own trust list (2026-12-19).</b> The shipped manifest sits next to
    /// the binary, which an installed copy cannot write to, so until now the only way to load a
    /// third-party plugin was <c>ACCESSIBLETRADER_ALLOW_UNVERIFIED_PLUGINS=1</c>, which turns the
    /// check off for EVERY file, and a refused plugin was reported only to a log the desktop app
    /// does not keep. Now the policy also reads a second manifest in the user's data folder
    /// (<see cref="UserManifestFileName"/>), written by Settings, Plugins, one plugin at a time;
    /// and it records what it refused and what it loaded unchecked (<see cref="Refused"/>,
    /// <see cref="LoadedUnverified"/>) so startup can say so out loud. A trusted plugin is still
    /// full trust: it runs in-process with the user's access. This decides WHICH code runs, not
    /// what that code may do.</para>
    /// </summary>
    public sealed class PluginTrustPolicy
    {
        /// <summary>The user's trust list, in their data folder, beside the drop-in Plugins folder.</summary>
        public const string UserManifestFileName = "plugins_trusted.user.manifest";

        public HashSet<string> TrustedSha256 { get; } = new(StringComparer.OrdinalIgnoreCase);
        public bool RequireTrusted { get; set; }

        /// <summary>True when <c>ACCESSIBLETRADER_ALLOW_UNVERIFIED_PLUGINS</c> turned the check off.
        /// Kept apart from <see cref="RequireTrusted"/> (which tests set freely) so only the real
        /// switch is announced.</summary>
        public bool UnverifiedAllowedBySwitch { get; private set; }

        /// <summary>Where the user's trust list lives, or null where users cannot trust plugins
        /// (the hosted site).</summary>
        public string? UserManifestPath { get; private set; }

        private readonly object _gate = new();
        private readonly HashSet<string> _shipped = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _userTrusted = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<PluginFileRecord> _refused = new();
        private readonly List<PluginFileRecord> _loadedUnverified = new();

        /// <summary>
        /// The policy every head builds: the shipped manifest from <paramref name="baseDir"/>, the
        /// user's own list from <paramref name="userDataDir"/> (null = no user trust, as on the hosted
        /// site), and the environment switch. A missing shipped manifest leaves an empty allow-list,
        /// which refuses every plugin: the enforcing default.
        /// </summary>
        public static PluginTrustPolicy ForInstall(string baseDir, string? userDataDir, bool unverifiedAllowed)
        {
            var policy = new PluginTrustPolicy { RequireTrusted = true };
            try { policy.LoadManifest(Path.Combine(baseDir, "plugins_trusted.manifest")); }
            catch { /* unreadable manifest: refuse everything, as above */ }
            if (userDataDir != null)
            {
                try { policy.LoadUserManifest(Path.Combine(userDataDir, UserManifestFileName)); }
                catch { /* an unreadable user list trusts nothing extra */ }
            }
            if (unverifiedAllowed)
            {
                policy.RequireTrusted = false;
                policy.UnverifiedAllowedBySwitch = true;
            }
            return policy;
        }

        /// <summary>Plugins refused at load because no list trusts them, one per file.</summary>
        public IReadOnlyList<PluginFileRecord> Refused { get { lock (_gate) return _refused.ToList(); } }

        /// <summary>Plugins loaded with no check because the policy was not enforcing.</summary>
        public IReadOnlyList<PluginFileRecord> LoadedUnverified { get { lock (_gate) return _loadedUnverified.ToList(); } }

        /// <summary>The user's own trusted plugins: name and SHA-256 (no path; a hash is not a place).</summary>
        public IReadOnlyList<PluginFileRecord> TrustedByUser
        {
            get { lock (_gate) return _userTrusted.Select(kv => new PluginFileRecord(kv.Value, "", kv.Key)).OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList(); }
        }

        /// <summary>A plugin's display name from its file: <c>AccessibleTrader.Plugins.AssetFeed.dll</c> is "AssetFeed".</summary>
        public static string DisplayNameFor(string dllPath)
        {
            var name = Path.GetFileNameWithoutExtension(dllPath);
            const string prefix = "AccessibleTrader.Plugins.";
            return name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && name.Length > prefix.Length
                ? name[prefix.Length..] : name;
        }

        internal void RecordRefused(string dllPath, string sha256) => Record(_refused, dllPath, sha256);
        internal void RecordLoadedUnverified(string dllPath, string sha256) => Record(_loadedUnverified, dllPath, sha256);

        private void Record(List<PluginFileRecord> list, string dllPath, string sha256)
        {
            var full = Path.GetFullPath(dllPath);
            lock (_gate)
            {
                // The base folder is scanned with its subfolders and Plugins/ again on its own, and
                // each plugin kind scans with its own pattern: one file is seen more than once.
                if (list.Any(r => string.Equals(r.FilePath, full, StringComparison.Ordinal))) return;
                list.Add(new PluginFileRecord(DisplayNameFor(full), full, sha256));
            }
        }

        /// <summary>Reads the user's trust list. Same format as <see cref="LoadManifest"/>; the
        /// comment after '#' is the plugin's name. Remembers the path so Trust can write back.</summary>
        public int LoadUserManifest(string path)
        {
            UserManifestPath = path;
            if (!File.Exists(path)) return 0;
            int loaded = 0;
            foreach (var rawLine in File.ReadAllLines(path))
            {
                var hashIdx = rawLine.IndexOf('#');
                var hash = NormaliseHash(hashIdx >= 0 ? rawLine[..hashIdx] : rawLine);
                if (hash == null) continue;
                var name = hashIdx >= 0 ? rawLine[(hashIdx + 1)..].Trim() : "";
                lock (_gate)
                {
                    _userTrusted[hash] = name.Length > 0 ? name : hash[..12];
                    if (TrustedSha256.Add(hash)) loaded++;
                }
            }
            return loaded;
        }

        /// <summary>
        /// Adds one plugin to the user's trust list and saves it. It loads at the next start: the
        /// plugin folders are scanned once per run. Throws if this install has no user list.
        /// </summary>
        public void TrustByUser(PluginFileRecord plugin)
        {
            var hash = NormaliseHash(plugin.Sha256) ?? throw new ArgumentException("Not a SHA-256 digest.", nameof(plugin));
            if (UserManifestPath == null) throw new InvalidOperationException("This install has no user trust list.");
            lock (_gate)
            {
                _userTrusted[hash] = CleanName(plugin.Name);
                TrustedSha256.Add(hash);
                _refused.RemoveAll(r => string.Equals(r.Sha256, hash, StringComparison.OrdinalIgnoreCase));
                SaveUserManifest();
            }
        }

        /// <summary>Removes one plugin from the user's trust list. A hash the shipped manifest also
        /// lists stays trusted. Takes effect at the next start. Returns false if it was not there.</summary>
        public bool StopTrustingByUser(string sha256)
        {
            var hash = NormaliseHash(sha256);
            if (hash == null || UserManifestPath == null) return false;
            lock (_gate)
            {
                if (!_userTrusted.Remove(hash)) return false;
                if (!_shipped.Contains(hash)) TrustedSha256.Remove(hash);
                SaveUserManifest();
                return true;
            }
        }

        private void SaveUserManifest()
        {
            var lines = new List<string>
            {
                "# Plugins you trusted in Settings, Plugins. One SHA-256 per line; the name follows '#'.",
            };
            lines.AddRange(_userTrusted.OrderBy(kv => kv.Value, StringComparer.OrdinalIgnoreCase)
                                       .Select(kv => $"{kv.Key}  # {kv.Value}"));
            var dir = Path.GetDirectoryName(UserManifestPath!);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = UserManifestPath + ".tmp";
            File.WriteAllLines(tmp, lines);
            File.Move(tmp, UserManifestPath!, overwrite: true);
        }

        private static string CleanName(string name)
        {
            var clean = new string(name.Where(c => !char.IsControl(c) && c != '#').ToArray()).Trim();
            return clean.Length > 0 ? clean : "Unnamed plugin";
        }

        /// <summary>A 64-character hex digest in upper case, or null. Tolerates a "sha256:" prefix,
        /// colons and spaces.</summary>
        private static string? NormaliseHash(string raw)
        {
            var line = raw.Trim();
            if (line.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) line = line[7..];
            line = line.Replace(":", "").Replace(" ", "").Trim();
            if (line.Length != 64 || !line.All(Uri.IsHexDigit)) return null;
            return line.ToUpperInvariant();
        }

        /// <summary>
        /// Hashes a plugin DLL and returns the hex SHA-256 digest. Returns
        /// <c>null</c> if the file can't be read.
        /// </summary>
        public static string? ComputeSha256(string path)
        {
            try
            {
                using var fs = File.OpenRead(path);
                var digest = SHA256.HashData(fs);
                return Convert.ToHexString(digest);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Loads a trusted-hash manifest from disk and populates the policy.
        /// The manifest is a newline-separated file of hex SHA-256 digests
        /// (64 chars each); blank lines and anything after '#' on a line are
        /// ignored so entries can be annotated with a filename.
        ///
        /// Typical shape:
        ///   # Generated 2026-04-16 by tools/hash-plugins.sh
        ///   A1B2C3…  # AccessibleTrader.Plugins.Binance.dll
        ///   D4E5F6…  # AccessibleTrader.Plugins.Coinbase.dll
        ///   …
        ///
        /// Returns the number of hashes loaded. Missing file returns 0 without
        /// throwing — a fresh install with no manifest should still start.
        /// </summary>
        public int LoadManifest(string manifestPath)
        {
            if (!File.Exists(manifestPath)) return 0;
            int loaded = 0;
            foreach (var rawLine in File.ReadAllLines(manifestPath))
            {
                if (string.IsNullOrWhiteSpace(rawLine)) continue;
                var line = rawLine;
                var hashIdx = line.IndexOf('#');
                if (hashIdx >= 0) line = line[..hashIdx];
                line = line.Trim();
                if (line.Length == 0) continue;
                // Tolerate a leading "sha256:" prefix and colon-separated hex.
                if (line.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                    line = line[7..].Trim();
                line = line.Replace(":", "").Replace(" ", "").Trim();
                if (line.Length != 64) continue;
                // Only accept hex.
                bool hex = true;
                foreach (var c in line)
                {
                    if (!(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'f') && !(c >= 'A' && c <= 'F'))
                    { hex = false; break; }
                }
                if (!hex) continue;
                _shipped.Add(line);
                if (TrustedSha256.Add(line)) loaded++;
            }
            return loaded;
        }
    }

    /// <summary>
    /// Custom AssemblyLoadContext to isolate plugin dependencies and prevent DLL hell (e.g., Newtonsoft.Json version conflicts).
    /// </summary>
    public class PluginLoadContext : AssemblyLoadContext
    {
        private readonly AssemblyDependencyResolver _resolver;

        public PluginLoadContext(string pluginPath) : base(isCollectible: true)
        {
            _resolver = new AssemblyDependencyResolver(pluginPath);
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            // AGGRESSIVE SHARING: If the assembly belongs to core .NET namespaces or our app's infrastructure,
            // we MUST use the version already loaded in the Default context. 
            // This prevents "TypeCastExceptions" when passing objects (like Rx Observables) across ALC boundaries.
            bool isCoreNamespace = assemblyName.Name != null && (
                assemblyName.Name.StartsWith("System.", StringComparison.OrdinalIgnoreCase) ||
                assemblyName.Name.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase) ||
                (assemblyName.Name.StartsWith("AccessibleTrader.", StringComparison.OrdinalIgnoreCase) && 
                 !assemblyName.Name.Contains(".Plugins.", StringComparison.OrdinalIgnoreCase)) || // Don't share the plugins themselves!
                assemblyName.Name.Equals("Newtonsoft.Json", StringComparison.OrdinalIgnoreCase) ||
                assemblyName.Name.Equals("netstandard", StringComparison.OrdinalIgnoreCase)
            );

            if (isCoreNamespace)
            {
                // Returning null here tells the ALC to look in the Default context.
                return null;
            }

            // For third-party libraries unique to the plugin (e.g. Binance.Net, Alpaca.Markets),
            // we try to resolve them from the plugin's own folder.
            string? assemblyPath = _resolver.ResolveAssemblyToPath(assemblyName);
            if (assemblyPath != null)
            {
                return LoadFromAssemblyPath(assemblyPath);
            }

            return null;
        }

        protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
        {
            string? libraryPath = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
            if (libraryPath != null)
            {
                return LoadUnmanagedDllFromPath(libraryPath);
            }

            return IntPtr.Zero;
        }
    }

    public class PluginLoaderService : IPluginLoaderService
    {
        private readonly List<PluginLoadContext> _contexts = new();
        private readonly ILogger<PluginLoaderService> _logger;
        private readonly PluginTrustPolicy _trust;

        public PluginLoaderService(ILogger<PluginLoaderService> logger, PluginTrustPolicy? trust = null)
        {
            _logger = logger;
            _trust  = trust ?? new PluginTrustPolicy();
        }

        // Discovered plugin TYPES, cached per (directory, pattern, T). Assemblies are
        // loaded (and trust-checked) exactly ONCE; LoadPlugins then instantiates FRESH
        // objects from the cached types on every call. This is what lets a per-circuit
        // (Scoped) DataService create its own isolated provider instances for each web
        // visitor without re-loading the plugin DLLs into a new AssemblyLoadContext per
        // connection (which would leak ALCs and re-hash every DLL each time).
        private readonly Dictionary<string, List<Type>> _typeCache = new();
        private readonly object _typeCacheLock = new();

        public IEnumerable<T> LoadPlugins<T>(string directory, string searchPattern = "AccessibleTrader.Plugins.*.dll") where T : class
        {
            var types = GetOrDiscoverTypes<T>(directory, searchPattern);
            var plugins = new List<T>(types.Count);
            foreach (var type in types)
            {
                try
                {
                    if (Activator.CreateInstance(type) is T instance)
                        plugins.Add(instance);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to instantiate {Type}.", type.Name);
                }
            }
            return plugins;
        }

        private List<Type> GetOrDiscoverTypes<T>(string directory, string searchPattern) where T : class
        {
            string key = directory + "|" + searchPattern + "|" + typeof(T).FullName;
            lock (_typeCacheLock)
            {
                if (_typeCache.TryGetValue(key, out var cached)) return cached;
                var discovered = DiscoverTypes<T>(directory, searchPattern);
                _typeCache[key] = discovered;
                return discovered;
            }
        }

        private List<Type> DiscoverTypes<T>(string directory, string searchPattern) where T : class
        {
            _logger.LogDebug("Searching for plugins in {Directory} (pattern {Pattern}).", directory, searchPattern);
            var found = new List<Type>();
            if (!Directory.Exists(directory))
            {
                _logger.LogDebug("Plugin directory does not exist: {Directory}.", directory);
                return found;
            }

            var dlls = Directory.GetFiles(directory, searchPattern, SearchOption.AllDirectories);
            _logger.LogDebug("Found {Count} matching plugin DLLs.", dlls.Length);

            // Counted so the "every single one was refused" case can be reported as ITSELF rather
            // than as a per-DLL warning nobody reads. See the summary below the loop.
            int refusedForTrust = 0;

            foreach (var dll in dlls)
            {
                try
                {
                    var hash = PluginTrustPolicy.ComputeSha256(dll);
                    bool trusted = hash != null && _trust.TrustedSha256.Contains(hash);

                    if (!trusted)
                    {
                        if (_trust.RequireTrusted)
                        {
                            refusedForTrust++;
                            if (hash != null) _trust.RecordRefused(dll, hash);
                            _logger.LogWarning(
                                "Plugin {Dll} (sha256 {Hash}) is not in the trusted allow-list. " +
                                "Skipping load (PluginTrustPolicy.RequireTrusted=true).",
                                Path.GetFileName(dll), hash ?? "unreadable");
                            continue;
                        }

                        if (hash != null) _trust.RecordLoadedUnverified(dll, hash);
                        _logger.LogWarning(
                            "Loading UNVERIFIED plugin {Dll} (sha256 {Hash}). Add this hash to the " +
                            "trusted allow-list if the publisher is known, or enable RequireTrusted " +
                            "to block unverified plugins entirely.",
                            Path.GetFileName(dll), hash ?? "unreadable");
                    }
                    else
                    {
                        _logger.LogDebug("Plugin {Dll} matches trusted hash.", Path.GetFileName(dll));
                    }

                    _logger.LogDebug("Loading assembly from {Dll}.", dll);
                    var context = new PluginLoadContext(dll);
                    _contexts.Add(context);

                    var assembly = context.LoadFromAssemblyPath(dll);
                    IEnumerable<Type> types;
                    try
                    {
                        types = assembly.GetTypes()
                            .Where(t => typeof(T).IsAssignableFrom(t) && !t.IsInterface && !t.IsAbstract);
                    }
                    catch (ReflectionTypeLoadException ex)
                    {
                        _logger.LogWarning("Partial type load for {Dll}. Some types skipped.", Path.GetFileName(dll));
                        types = ex.Types.Where(t => t != null && typeof(T).IsAssignableFrom(t) && !t.IsInterface && !t.IsAbstract).Cast<Type>();
                    }

                    found.AddRange(types);
                    _logger.LogDebug("Found {Count} types implementing {Interface} in {Dll}.", types.Count(), typeof(T).Name, Path.GetFileName(dll));
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error loading plugin DLL {Dll}.", dll);
                }
            }

            // ── EVERY plugin refused is a different fact from SOME plugin refused ────────
            //
            // Reported from the Windows VM on 2026-09-21: the market dropdown offered only the
            // built-in providers — My Data and the analytics tabs — and nothing said why. That
            // is what an empty allow-list looks like from the outside. The manifest ships next to
            // the binary and is generated against $(OutDir) at build time, so an install whose
            // manifest did not travel with it, or whose DLLs were rebuilt after it, refuses the
            // entire fleet; the policy's own comment calls this "exactly what we want when the
            // manifest is supposed to be there but isn't", and it is — the refusal is right. What
            // was wrong is that it was announced only as one LogWarning per DLL, into a logger
            // that the MAUI Release head registers no providers for. The user saw an empty list.
            //
            // A per-DLL warning cannot carry this: the interesting quantity is the RATIO, and no
            // single iteration of the loop knows it.
            if (refusedForTrust > 0 && found.Count == 0)
            {
                _logger.LogError(
                    "All {Refused} plugin DLL(s) in {Directory} were refused because their hashes are not in " +
                    "the trusted allow-list, so NO plugins loaded from there and the application will behave " +
                    "as though none are installed. Either plugins_trusted.manifest did not ship alongside the " +
                    "binary, or the DLLs were rebuilt after it was generated. Regenerate it with " +
                    "tools/generate-plugin-trust-manifest, or set ACCESSIBLETRADER_ALLOW_UNVERIFIED_PLUGINS=1 " +
                    "to load them unverified.",
                    refusedForTrust, directory);
            }

            return found;
        }

        public void UnloadAll()
        {
            foreach (var context in _contexts)
            {
                try { context.Unload(); } catch { }
            }
            _contexts.Clear();
            // The cached Types belong to the contexts just unloaded. Kept, they hold every plugin
            // assembly alive (a collectible context cannot go while one of its Types is reachable)
            // and the next LoadPlugins for the same folder would hand back the OLD types instead
            // of scanning again. StrategyPluginRegistry happens to drop the whole loader after
            // this call, which is why nothing had noticed.
            lock (_typeCacheLock) _typeCache.Clear();
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
    }
}
