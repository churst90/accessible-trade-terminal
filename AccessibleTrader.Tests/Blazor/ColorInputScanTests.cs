// No native browser colour input in the Blazor client components. Chrome opens its chooser
// outside the page, where Orca's browse mode cannot follow it (Cody, 2026-12-03), so colours
// are picked through ColorField instead.

using System.Text.RegularExpressions;

namespace AccessibleTrader.Tests.Blazor;

public class ColorInputScanTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "AccessibleTrader.slnx")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    [Fact]
    public void No_razor_file_uses_a_native_browser_colour_input()
    {
        var root = RepoRoot();
        var dirs = Directory.EnumerateDirectories(root, "AccessibleTrader.BlazorClient*").ToList();
        Assert.Contains(dirs, d => Path.GetFileName(d) == "AccessibleTrader.BlazorClient.Components");

        var files = dirs
            .SelectMany(d => Directory.EnumerateFiles(d, "*.razor", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .ToList();
        Assert.True(files.Count >= 40,
            $"Only {files.Count} .razor files were found under AccessibleTrader.BlazorClient*; the scan is not walking the client source.");

        var hits = new List<string>();
        var input = new Regex(@"type\s*=\s*[""']color[""']", RegexOptions.IgnoreCase);
        foreach (var file in files)
        {
            var lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
                if (input.IsMatch(lines[i]))
                    hits.Add($"{Path.GetRelativePath(root, file)}:{i + 1}  {lines[i].Trim()}");
        }

        Assert.True(hits.Count == 0,
            "Native browser colour inputs found; use ColorField instead:\n  " + string.Join("\n  ", hits));
    }
}
