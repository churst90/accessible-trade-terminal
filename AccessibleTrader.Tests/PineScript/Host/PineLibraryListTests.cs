using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Tests.Mocks;
using NSubstitute;

namespace AccessibleTrader.Tests.PineScript.Host;

// Phase 8 part 2: the libraries a user pastes are saved beside the scripts, checked when added,
// found by the scripts that import them, and the importing scripts are loaded again when one changes.
public class PineLibraryListTests
{
    private const string MathLib = """
        //@version=6
        library("MathLib")
        export triple(float x) => x * 3
        """;

    private const string MathLibV2 = """
        //@version=6
        library("MathLib")
        export triple(float x) => x * 30
        """;

    private const string User = """
        //@version=6
        indicator("Uses MathLib")
        import cody/MathLib/1 as M
        plot(M.triple(close), "t")
        """;

    private const string Plain = """
        //@version=6
        indicator("Plain")
        plot(close, "c")
        """;

    private sealed class Paths : IPlatformPathService
    {
        public Paths(string root) { AppDataDirectory = root; CacheDirectory = root; }
        public string AppDataDirectory { get; }
        public string CacheDirectory { get; }
    }

    private sealed class Head
    {
        public readonly string Dir;
        public readonly RuntimeIndicatorRegistry Registry = new();
        public readonly PineScriptLibrary Library;

        public Head(string? dir = null)
        {
            Dir = dir ?? TestTemp.NewDir("att-pine-libs-");
            Library = new PineScriptLibrary(new PineScriptStore(new Paths(Dir)), Registry, new SpyEventBus(),
                Substitute.For<IJournalService>());
        }

        public string FilePath => Path.Combine(Dir, PineScriptStore.FileName);
        public Head Restart() => new(Dir);
    }

    [Fact]
    public void A_library_is_saved_and_a_script_importing_it_runs_and_both_are_there_after_a_restart()
    {
        var h = new Head();
        var added = h.Library.AddLibrary("cody/MathLib/1", MathLib);
        Assert.True(added.Ok, added.Error);
        Assert.False(added.Replaced);
        Assert.Equal("cody/MathLib/1", added.Library!.Path);
        var script = h.Library.Add(User);
        Assert.True(script.Ok, script.Error);

        var after = h.Restart();
        Assert.Empty(after.Library.LoadAtStartup());
        Assert.Equal("cody/MathLib/1", Assert.Single(after.Library.Libraries).Path);
        Assert.True(after.Registry.TryGet(script.Entry!.Code, out _));
    }

    [Fact]
    public void A_script_whose_library_is_missing_is_refused_with_the_path_and_the_list_names_it()
    {
        var h = new Head();
        var refused = h.Library.Add(User);
        Assert.False(refused.Ok);
        Assert.Contains("cody/MathLib version 1 is not in your library list", refused.Error);
        Assert.Equal(new[] { "cody/MathLib/1" }, h.Library.MissingImports(User));
        h.Library.AddLibrary("Cody/mathlib/1", MathLib);
        Assert.Empty(h.Library.MissingImports(User));
        Assert.Empty(h.Library.MissingImports(Plain));
    }

    [Fact]
    public void Replacing_or_deleting_a_library_loads_again_only_the_scripts_that_import()
    {
        var h = new Head();
        h.Library.AddLibrary("cody/MathLib/1", MathLib);
        var user = h.Library.Add(User).Entry!;
        var plain = h.Library.Add(Plain).Entry!;
        h.Registry.TryGet(user.Code, out var before);
        h.Registry.TryGet(plain.Code, out var plainBefore);

        var replaced = h.Library.AddLibrary("CODY/MathLib/1", MathLibV2);
        Assert.True(replaced.Ok, replaced.Error);
        Assert.True(replaced.Replaced);
        Assert.Single(h.Library.Libraries);
        Assert.Equal(new[] { user.Code }, replaced.Rebuilt);
        Assert.True(h.Registry.TryGet(user.Code, out var now));
        Assert.NotSame(before, now);
        Assert.True(h.Registry.TryGet(plain.Code, out var plainNow));
        Assert.Same(plainBefore, plainNow);
        Assert.Equal(new[] { "Uses MathLib" }, h.Library.ScriptsImporting(replaced.Library!));

        var deleted = h.Library.DeleteLibrary("cody/MathLib/1");
        Assert.True(deleted.Ok, deleted.Error);
        Assert.Equal(new[] { user.Code }, deleted.Rebuilt);
        Assert.False(h.Registry.TryGet(user.Code, out _));
        var stopped = h.Library.Find(user.Id)!;
        Assert.False(stopped.IsRunning);
        Assert.Contains("not in your library list", stopped.LoadError);
        Assert.Empty(h.Library.Libraries);

        // Putting it back starts the script again.
        h.Library.AddLibrary("cody/MathLib/1", MathLib);
        Assert.True(h.Library.Find(user.Id)!.IsRunning);
        Assert.True(h.Registry.TryGet(user.Code, out _));
    }

    [Theory]
    [InlineData("", MathLib, "Type the library's import path")]
    [InlineData("cody MathLib 1", MathLib, "An import path is the author")]
    [InlineData("cody/MathLib/1", "", "Paste the library's source first.")]
    [InlineData("cody/MathLib/1", Plain, "This source is not a library")]
    [InlineData("cody/MathLib/1", "//@version=6\nlibrary(\"MathLib\")\nexport triple(float x) => x *", "Line 3, column")]
    [InlineData("cody/MathLib/1", "//@version=6\nlibrary(\"MathLib\")\nexport triple(x) => x * 3", "must give its parameter x a type")]
    [InlineData("cody/Other/1", MathLib, "This library is called MathLib, so scripts import it as cody/MathLib/1, not with the name Other.")]
    public void A_library_that_cannot_be_used_is_refused_and_nothing_is_saved(string path, string source, string expected)
    {
        var h = new Head();
        var refused = h.Library.AddLibrary(path, source);
        Assert.False(refused.Ok);
        Assert.Contains(expected, refused.Error);
        Assert.Empty(h.Library.Libraries);
        Assert.Empty(h.Restart().Library.Libraries);
    }

    [Theory]
    [InlineData("cody/MathLib/1")]
    [InlineData("import cody/MathLib/1")]
    [InlineData("  import cody/MathLib/1 as M  ")]
    public void The_path_may_be_pasted_as_the_import_line_itself(string path)
    {
        var h = new Head();
        Assert.True(h.Library.AddLibrary(path, MathLib).Ok);
        Assert.Equal("cody/MathLib/1", Assert.Single(h.Library.Libraries).Path);
    }

    [Fact]
    public void Saving_scripts_keeps_the_libraries_and_saving_libraries_keeps_the_scripts()
    {
        var h = new Head();
        h.Library.AddLibrary("cody/MathLib/1", MathLib);
        var plain = h.Library.Add(Plain).Entry!;
        h.Library.UpdateSource(plain.Id, Plain.Replace("Plain", "Plain 2"));
        h.Library.Delete(plain.Id);
        h.Library.Add(Plain);

        // The last write saved scripts: the library must still be in the file.
        var mid = h.Restart();
        mid.Library.LoadAtStartup();
        Assert.Equal(MathLib, Assert.Single(mid.Library.Libraries).Source);
        Assert.Single(mid.Library.Scripts);

        // The last write saved libraries: the script must still be in the file.
        h.Library.AddLibrary("cody/MathLib/1", MathLibV2);
        var after = h.Restart();
        after.Library.LoadAtStartup();
        Assert.Equal(MathLibV2, Assert.Single(after.Library.Libraries).Source);
        Assert.Equal("Plain", Assert.Single(after.Library.Scripts).Name);
    }

    [Fact]
    public void A_file_listing_one_library_twice_loads_it_once()
    {
        var h = new Head();
        string first = System.Text.Json.JsonSerializer.Serialize(new PineLibraryRecord("cody", "MathLib", 1, MathLib, DateTime.UtcNow, DateTime.UtcNow));
        string second = System.Text.Json.JsonSerializer.Serialize(new PineLibraryRecord("Cody", "mathlib", 1, MathLibV2, DateTime.UtcNow, DateTime.UtcNow));
        File.WriteAllText(h.FilePath, $$"""{ "Version": 1, "Scripts": [], "Libraries": [ {{first}}, {{second}} ] }""");

        var after = h.Restart();
        after.Library.LoadAtStartup();
        Assert.Equal(MathLib, Assert.Single(after.Library.Libraries).Source);
    }

    [Fact]
    public void A_file_that_cannot_be_read_refuses_the_library_rather_than_overwriting_the_scripts()
    {
        var h = new Head();
        h.Library.Add(Plain);
        string before = File.ReadAllText(h.FilePath);
        PineLibraryResult refused;
        using (new FileStream(h.FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            refused = h.Library.AddLibrary("cody/MathLib/1", MathLib);
        Assert.False(refused.Ok);
        Assert.Equal("The library could not be saved, so it was not added.", refused.Error);
        Assert.Empty(h.Library.Libraries);
        Assert.Equal(before, File.ReadAllText(h.FilePath));
    }

    [Fact]
    public void Changed_is_raised_when_the_library_list_changes_but_not_for_a_refusal()
    {
        var h = new Head();
        int changes = 0;
        h.Library.Changed += () => changes++;
        h.Library.AddLibrary("cody/MathLib/1", MathLib);
        h.Library.AddLibrary("cody/MathLib/1", Plain);
        h.Library.DeleteLibrary("cody/MathLib/1");
        h.Library.DeleteLibrary("cody/MathLib/1");
        Assert.Equal(2, changes);
    }
}
