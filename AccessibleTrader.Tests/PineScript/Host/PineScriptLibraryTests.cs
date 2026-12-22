using System.Text.Json;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Tests.Mocks;
using NSubstitute;

namespace AccessibleTrader.Tests.PineScript.Host;

// Phase 7 part A (design D7): imported scripts are saved with a stable id, registered at every
// start before the workspace restores, keep their id when edited, and are never deleted because
// they stopped loading.
public class PineScriptLibraryTests
{
    private const string Good = """
        //@version=6
        indicator("Lib check")
        plot(close, "c")
        """;

    private const string Edited = """
        //@version=5
        indicator("Lib check edited")
        plot(close * 2, "double")
        plot(open, "o")
        """;

    private const string Broken = """
        //@version=6
        indicator("Broken")
        plot(nosuch, "c")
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
        public readonly SpyEventBus Bus = new();
        public readonly IJournalService Journal = Substitute.For<IJournalService>();
        public readonly PineScriptLibrary Library;

        public Head(string? dir = null)
        {
            Dir = dir ?? TestTemp.NewDir("att-pine-lib-");
            Library = new PineScriptLibrary(new PineScriptStore(new Paths(Dir)), Registry, Bus, Journal);
        }

        public string FilePath => Path.Combine(Dir, PineScriptStore.FileName);
        public List<FeedbackRequestEvent> Spoken() => Bus.Log.OfType<FeedbackRequestEvent>().ToList();
        public Head Restart() => new(Dir);
    }

    private static void WriteRecords(string dir, params PineScriptRecord[] records)
    {
        File.WriteAllText(Path.Combine(dir, PineScriptStore.FileName),
            JsonSerializer.Serialize(new { Version = 1, Scripts = records }));
    }

    private static PineScriptRecord Record(string id, string name, string source)
    {
        var t = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        return new PineScriptRecord(id, name, source, t, t);
    }

    [Fact]
    public void An_added_script_is_registered_under_a_stable_id_and_is_there_after_a_restart()
    {
        var h = new Head();
        var added = h.Library.Add(Good);
        Assert.True(added.Ok, added.Error);
        var entry = added.Entry!;
        Assert.Matches("^PINE_[0-9A-F]{8}$", entry.Code);
        Assert.True(h.Registry.TryGet(entry.Code, out var p));
        Assert.Equal(entry.Code, p!.GetIndicators().Single().Code);

        var after = h.Restart();
        Assert.False(after.Registry.TryGet(entry.Code, out _));
        Assert.Empty(after.Library.LoadAtStartup());
        Assert.True(after.Registry.TryGet(entry.Code, out var reloaded));
        Assert.Equal("Lib check", reloaded!.GetIndicators().Single().Name);
        Assert.Empty(after.Spoken());
    }

    [Fact]
    public void The_id_does_not_come_from_the_source_so_the_same_text_twice_is_two_scripts()
    {
        var h = new Head();
        var a = h.Library.Add(Good).Entry!;
        var b = h.Library.Add(Good).Entry!;
        Assert.NotEqual(a.Code, b.Code);
        Assert.Equal(2, h.Registry.All.Count);
    }

    [Fact]
    public void Editing_keeps_the_id_and_the_registry_holds_only_the_new_source()
    {
        var h = new Head();
        var entry = h.Library.Add(Good).Entry!;
        var saved = h.Library.UpdateSource(entry.Id, Edited);
        Assert.True(saved.Ok, saved.Error);
        Assert.Equal(entry.Code, saved.Entry!.Code);
        Assert.Equal("Lib check edited", saved.Entry.Name);

        var only = Assert.Single(h.Registry.All);
        Assert.Equal(Edited, ((PineIndicatorProvider)only).Source);
        Assert.True(h.Registry.TryGet(entry.Code, out var live));
        Assert.Same(only, live);
        Assert.Equal(2, ((PineIndicatorProvider)live!).PlotCount);

        var after = h.Restart();
        after.Library.LoadAtStartup();
        Assert.Equal(Edited, ((PineIndicatorProvider)Assert.Single(after.Registry.All)).Source);
    }

    [Fact]
    public void A_script_that_cannot_run_is_not_added_and_says_where_the_first_problem_is()
    {
        var h = new Head();
        var result = h.Library.Add(Broken);
        Assert.False(result.Ok);
        Assert.Contains("line 3", result.Error!, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(h.Library.Scripts);
        Assert.Empty(h.Registry.All);
        Assert.False(File.Exists(h.FilePath));
    }

    [Fact]
    public void A_bad_edit_is_refused_and_the_old_source_keeps_running()
    {
        var h = new Head();
        var entry = h.Library.Add(Good).Entry!;
        string before = File.ReadAllText(h.FilePath);
        var result = h.Library.UpdateSource(entry.Id, Broken);
        Assert.False(result.Ok);
        Assert.Equal(before, File.ReadAllText(h.FilePath));
        Assert.True(h.Registry.TryGet(entry.Code, out var live));
        Assert.Equal(Good, ((PineIndicatorProvider)live!).Source);
    }

    [Fact]
    public void A_saved_script_that_no_longer_loads_is_kept_said_once_and_journalled()
    {
        var h = new Head();
        WriteRecords(h.Dir, Record("AAAA1111", "Old one", Broken), Record("BBBB2222", "Fine", Good));
        var failed = h.Library.LoadAtStartup();

        var f = Assert.Single(failed);
        Assert.Equal("AAAA1111", f.Id);
        Assert.False(h.Registry.TryGet("PINE_AAAA1111", out _));
        Assert.True(h.Registry.TryGet("PINE_BBBB2222", out _));
        Assert.Equal(2, h.Library.Scripts.Count);

        var said = Assert.Single(h.Spoken());
        Assert.StartsWith("Old one is not running: ", said.Message);
        Assert.Contains("line 3", said.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(SpeechChannel.Interface, said.Channel);
        Assert.Equal(FeedbackType.Error, said.Type);
        Assert.False(said.Interrupt);
        h.Journal.Received(1).Add(Arg.Is<JournalEntry>(e => e.Kind == JournalEntryKind.Error));

        Assert.True(h.Library.TryGetNotRunning("PINE_AAAA1111", out var reason));
        Assert.Contains("line 3", reason, StringComparison.OrdinalIgnoreCase);
        Assert.False(h.Library.TryGetNotRunning("PINE_BBBB2222", out _));
        Assert.False(h.Library.TryGetNotRunning("RSI", out _));

        // Saving something else later writes the failed script back, untouched.
        Assert.True(h.Library.Add(Good).Ok);
        var again = h.Restart();
        Assert.Single(again.Library.LoadAtStartup());
        Assert.Contains(again.Library.Scripts, e => e.Id == "AAAA1111" && e.Record.Source == Broken);
    }

    [Fact]
    public void Loading_runs_once_and_says_nothing_the_second_time()
    {
        var h = new Head();
        WriteRecords(h.Dir, Record("AAAA1111", "Old one", Broken), Record("BBBB2222", "Fine", Good));
        h.Library.LoadAtStartup();
        h.Library.LoadAtStartup();
        Assert.Single(h.Spoken());
        Assert.Single(h.Registry.All);
        Assert.Equal(2, h.Library.Scripts.Count);
    }

    [Fact]
    public void More_failures_than_can_be_named_are_one_summary_sentence()
    {
        var h = new Head();
        var records = Enumerable.Range(1, PineScriptLibrary.MaxNamedLoadFailures + 1)
            .Select(i => Record($"AAAA000{i}", $"Old {i}", Broken)).ToArray();
        WriteRecords(h.Dir, records);
        h.Library.LoadAtStartup();
        var said = Assert.Single(h.Spoken());
        Assert.Equal($"{records.Length} scripts are not running. Their names are marked in the series list.", said.Message);

        var three = new Head();
        WriteRecords(three.Dir, records.Take(PineScriptLibrary.MaxNamedLoadFailures).ToArray());
        three.Library.LoadAtStartup();
        string named = Assert.Single(three.Spoken()).Message!;
        Assert.Contains("Old 1 is not running", named);
        Assert.Contains("Old 3 is not running", named);
    }

    [Fact]
    public void Delete_unregisters_removes_it_from_the_file_and_leaves_series_not_running()
    {
        var h = new Head();
        var entry = h.Library.Add(Good).Entry!;
        Assert.True(h.Library.Delete(entry.Id));
        Assert.Empty(h.Registry.All);
        Assert.False(h.Registry.TryGet(entry.Code, out _));
        Assert.True(h.Library.TryGetNotRunning(entry.Code, out var reason));
        Assert.Equal("the script is not in your imported scripts", reason);
        Assert.False(h.Library.Delete(entry.Id));

        var after = h.Restart();
        after.Library.LoadAtStartup();
        Assert.Empty(after.Library.Scripts);
    }

    [Fact]
    public void An_exported_script_pasted_back_after_a_delete_takes_its_old_id()
    {
        var h = new Head();
        var entry = h.Library.Add(Good).Entry!;
        string exported = PineScriptLibrary.ExportText(entry);
        Assert.StartsWith(PineScriptLibrary.ExportIdPrefix + entry.Id + "\n", exported);
        Assert.Equal(entry.Id, PineScriptLibrary.ExportedId(exported));

        // While the original is still there, a pasted copy is a second script.
        var copy = h.Library.Add(exported).Entry!;
        Assert.NotEqual(entry.Id, copy.Id);

        h.Library.Delete(entry.Id);
        var back = h.Library.Add(exported).Entry!;
        Assert.Equal(entry.Id, back.Id);
        // Exporting again does not stack id lines.
        Assert.Equal(1, PineScriptLibrary.ExportText(back).Split('\n').Count(l => l.StartsWith(PineScriptLibrary.ExportIdPrefix)));
    }

    [Fact]
    public void A_malformed_id_line_is_ignored()
    {
        Assert.Null(PineScriptLibrary.ExportedId(PineScriptLibrary.ExportIdPrefix + "../x\n" + Good));
        Assert.Null(PineScriptLibrary.ExportedId(Good));
        Assert.Throws<ArgumentException>(() => new PineIndicatorProvider(Good, scriptId: "ab"));
    }

    [Fact]
    public void Records_with_bad_or_repeated_ids_are_dropped_on_load()
    {
        var h = new Head();
        WriteRecords(h.Dir, Record("bad id", "x", Good), Record("CCCC3333", "one", Good), Record("CCCC3333", "two", Edited));
        h.Library.LoadAtStartup();
        var only = Assert.Single(h.Library.Scripts);
        Assert.Equal("CCCC3333", only.Id);
        Assert.Equal(Good, only.Record.Source);
    }

    [Fact]
    public void A_file_that_does_not_parse_is_moved_aside_with_the_source_in_it_not_deleted()
    {
        var h = new Head();
        File.WriteAllText(h.FilePath, "{ not json " + Good);
        Assert.Empty(h.Library.LoadAtStartup());
        Assert.Empty(h.Library.Scripts);
        var aside = Directory.GetFiles(h.Dir).Where(f => f != h.FilePath).ToList();
        Assert.Contains(aside, f => File.ReadAllText(f).Contains("Lib check"));
    }

    [Fact]
    public void Changed_is_raised_for_add_edit_and_delete_but_not_for_a_refusal()
    {
        var h = new Head();
        int changes = 0;
        h.Library.Changed += () => changes++;
        var entry = h.Library.Add(Good).Entry!;
        h.Library.UpdateSource(entry.Id, Edited);
        h.Library.Add(Broken);
        h.Library.UpdateSource(entry.Id, Broken);
        h.Library.Delete(entry.Id);
        Assert.Equal(3, changes);
    }
}
