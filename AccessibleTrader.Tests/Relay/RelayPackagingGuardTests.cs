using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace AccessibleTrader.Tests.Relay;

/// <summary>
/// The relay is a server-only process and must never reach a user. What makes that true, each pinned
/// as a property rather than a spelling of today's files:
/// <list type="number">
/// <item>No project that ships references the relay, directly or through any chain of project references.
/// Only the test project may (it starts the relay in-process).</item>
/// <item>The relay itself depends on the shared contracts and nothing else in the repository.</item>
/// <item>Every <c>dotnet publish</c> in a workflow, packaging script or tool names a project from a short
/// allow-list that does not hold the relay, and names a project at all (no solution, no folder, no
/// wildcard, which would publish everything).</item>
/// <item>Nothing under <c>packaging/</c>, the workflows or the release scripts mentions the relay, and no
/// file with its name is staged under <c>packaging/</c> or <c>dist/</c>.</item>
/// <item>The shipping heads' build output holds no relay assembly.</item>
/// </list>
/// </summary>
public sealed class RelayPackagingGuardTests
{
    private const string Relay = "AccessibleTrader.Relay";

    /// <summary>The projects a release publishes, and the only ones any script may publish.</summary>
    private static readonly string[] Published =
    {
        "AccessibleTrader.WebHost", "AccessibleTrader.BlazorClient", "AccessibleTrader.Launcher",
    };

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "AccessibleTrader.slnx"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static IEnumerable<string> Projects() =>
        Directory.EnumerateFiles(Root(), "*.csproj", SearchOption.AllDirectories)
            .Where(p => !p.Split(Path.DirectorySeparatorChar).Any(s => s is "bin" or "obj" or "node_modules" or ".git"))
            .Select(Path.GetFullPath);

    private static IReadOnlyList<string> References(string csproj)
    {
        var doc = XDocument.Load(csproj);
        string dir = Path.GetDirectoryName(csproj)!;
        return doc.Descendants().Where(e => e.Name.LocalName == "ProjectReference")
            .Select(e => (string?)e.Attribute("Include")).Where(s => s != null)
            .Select(s => Path.GetFullPath(Path.Combine(dir, s!.Replace('\\', Path.DirectorySeparatorChar))))
            .ToList();
    }

    private static string NameOf(string csproj) => Path.GetFileNameWithoutExtension(csproj);

    private static HashSet<string> Closure(string start)
    {
        var seen = new HashSet<string>();
        var todo = new Stack<string>();
        todo.Push(start);
        while (todo.Count > 0)
        {
            string p = todo.Pop();
            if (!seen.Add(p) || !File.Exists(p)) continue;
            foreach (var r in References(p)) todo.Push(r);
        }
        return seen;
    }

    [Fact]
    public void The_relay_project_exists_is_in_the_solution_and_is_found_by_this_guard()
    {
        // Vacuity check: if the project moved or was renamed the other tests would pass on nothing.
        Assert.Contains(Projects(), p => NameOf(p) == Relay);
        Assert.Contains(Relay + "/" + Relay + ".csproj", File.ReadAllText(Path.Combine(Root(), "AccessibleTrader.slnx")));
        foreach (var head in Published) Assert.Contains(Projects(), p => NameOf(p) == head);
    }

    [Fact]
    public void Only_the_test_project_references_the_relay()
    {
        var referrers = Projects().Where(p => References(p).Any(r => NameOf(r) == Relay)).Select(NameOf).ToList();

        Assert.Equal(new[] { "AccessibleTrader.Tests" }, referrers);
    }

    [Fact]
    public void Nothing_that_ships_reaches_the_relay_through_any_chain_of_references()
    {
        foreach (var head in Projects().Where(p => Published.Contains(NameOf(p)) || NameOf(p) == "AccessibleTrader.ScriptWorker"))
        {
            var names = Closure(head).Select(NameOf).ToList();
            Assert.DoesNotContain(Relay, names);
            Assert.True(names.Count > 1 || NameOf(head) == "AccessibleTrader.Launcher", NameOf(head) + ": the walk found no references, so it proves nothing");
        }
    }

    [Fact]
    public void The_relay_takes_only_the_shared_contracts_from_this_repository()
    {
        string relay = Projects().Single(p => NameOf(p) == Relay);

        var names = Closure(relay).Select(NameOf).OrderBy(n => n).ToList();

        Assert.Equal(new[] { "AccessibleTrader.Relay", "AccessibleTrader.Sharing.Contracts" }, names);
    }

    private static readonly string[] ScanFolders = { ".github/workflows", "packaging", "scripts", "tools/update-e2e" };

    private static IEnumerable<(string Path, string Text)> ReleaseFiles()
    {
        foreach (var f in ScanFolders)
        {
            string dir = Path.Combine(Root(), f.Replace('/', Path.DirectorySeparatorChar));
            if (!Directory.Exists(dir)) continue;
            foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                var info = new FileInfo(file);
                if (info.Length > 2_000_000) continue;
                string ext = info.Extension.ToLowerInvariant();
                if (ext is ".png" or ".ico" or ".zip" or ".dll" or ".exe" or ".mp3" or ".wav") continue;
                yield return (file, File.ReadAllText(file));
            }
        }
        foreach (var file in new[] { "Directory.Build.props", "Directory.Build.targets" })
            yield return (file, File.ReadAllText(Path.Combine(Root(), file)));
    }

    [Fact]
    public void Every_publish_names_one_project_and_it_is_one_of_the_shipping_heads()
    {
        int seen = 0;
        foreach (var (path, text) in ReleaseFiles())
        {
            // Only files that run commands; a .targets, .json or .txt only talks about them.
            if (Path.GetExtension(path).ToLowerInvariant() is not (".yml" or ".yaml" or ".sh" or ".ps1" or ".py" or ".mjs" or ".command" or "")) continue;
            foreach (var line in text.Split('\n').Where(l => Regex.IsMatch(l, @"\bpublish\b", RegexOptions.IgnoreCase)))
            {
                // Lines that only talk about publishing (comments, prose, an error message that quotes the command) name no project.
                string trimmed = line.TrimStart();
                if (trimmed.StartsWith('#') || trimmed.StartsWith("//") || trimmed.StartsWith("<!--") || trimmed.StartsWith("<#")) continue;
                bool runs = Regex.IsMatch(line, @"(?<![""'`])dotnet\s+publish\b|['""]publish['""]\s*,");
                if (!runs) continue;
                seen++;
                var projects = Regex.Matches(line, @"[\w./\\${}()-]*?([\w.]+)\.csproj").Select(m => m.Groups[1].Value).ToList();
                Assert.True(projects.Count == 1, $"{path}: a publish that does not name exactly one project: {line.Trim()}");
                Assert.Contains(projects[0], Published);
            }
        }
        Assert.True(seen >= 5, "found only " + seen + " publish commands; the scan is looking in the wrong place");
    }

    [Fact]
    public void Nothing_in_the_release_machinery_mentions_the_relay()
    {
        foreach (var (path, text) in ReleaseFiles())
        {
            Assert.DoesNotContain("AccessibleTrader.Relay", text);
            Assert.DoesNotContain("Relay.csproj", text);
        }
    }

    [Fact]
    public void No_relay_file_is_staged_under_packaging_or_dist()
    {
        foreach (var folder in new[] { "packaging", "dist" })
        {
            string dir = Path.Combine(Root(), folder);
            if (!Directory.Exists(dir)) continue;
            Assert.DoesNotContain(Directory.EnumerateFileSystemEntries(dir, "*", SearchOption.AllDirectories),
                p => Path.GetFileName(p).Contains("Relay", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void The_shipping_heads_build_output_holds_no_relay_assembly()
    {
        foreach (var head in Projects().Where(p => Published.Contains(NameOf(p))))
        {
            string bin = Path.Combine(Path.GetDirectoryName(head)!, "bin");
            if (!Directory.Exists(bin)) continue;
            Assert.DoesNotContain(Directory.EnumerateFiles(bin, "*", SearchOption.AllDirectories),
                f => Path.GetFileName(f).StartsWith(Relay, StringComparison.OrdinalIgnoreCase));
        }
        // The WebHost is a reference of the test project, so it has been built by now; the scan above saw its output.
        Assert.True(Directory.Exists(Path.Combine(Root(), "AccessibleTrader.WebHost", "bin")));
    }
}
