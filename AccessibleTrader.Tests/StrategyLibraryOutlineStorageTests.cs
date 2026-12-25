using System.Text.Json;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using AccessibleTrader.Tests.StrategyOutlineTests;
using Xunit;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// Saving strategies in the outline form (step 5, piece 3): the new file shape, the one-time
    /// strategies.pre-outline.json copy, and what is kept when something cannot be converted.
    /// </summary>
    public class StrategyLibraryOutlineStorageTests : IDisposable
    {
        private readonly string _dir = TestTemp.NewDir("outline-storage-");

        public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

        private sealed class FakePaths : IPlatformPathService
        {
            public FakePaths(string dir) { AppDataDirectory = dir; CacheDirectory = dir; }
            public string AppDataDirectory { get; }
            public string CacheDirectory { get; }
        }

        private string StrategiesPath => Path.Combine(_dir, "strategies.json");
        private string CopyPath => Path.Combine(_dir, JsonStrategyLibrary.PreOutlineFileName);

        private JsonStrategyLibrary Open() => new(new FakePaths(_dir));

        private static StrategySpec SpecNamed(string id, ConditionNode? tree = null) =>
            OutlineTestSupport.Spec(tree ?? OutlineTestSupport.And(
                OutlineTestSupport.Marker("a"), OutlineTestSupport.Osc("b", LeafOperator.GreaterThan, 40)))
            with { Id = id, Name = "Name of " + id };

        private static string OldShape(params StrategySpec[] specs) =>
            JsonSerializer.Serialize(specs.ToList(), JsonStrategyLibrary._options);

        private static string SpecJson(StrategySpec s) => JsonSerializer.Serialize(s, JsonStrategyLibrary._options);

        private static string[] CorruptFiles(string dir) =>
            Directory.GetFiles(dir, "strategies.json.corrupt-*");

        [Fact]
        public void Old_shape_becomes_the_new_shape_and_the_copy_is_byte_identical()
        {
            var specs = new[] { SpecNamed("one"), SpecNamed("two", OutlineTestSupport.Marker("solo")) };
            byte[] oldBytes = System.Text.Encoding.UTF8.GetBytes(OldShape(specs));
            File.WriteAllBytes(StrategiesPath, oldBytes);

            var lib = Open();

            Assert.Equal(oldBytes, File.ReadAllBytes(CopyPath));
            using var doc = JsonDocument.Parse(File.ReadAllText(StrategiesPath));
            Assert.Equal(JsonValueKind.Object, doc.RootElement.ValueKind);
            Assert.Equal(2, doc.RootElement.GetProperty("format").GetInt32());
            Assert.Equal(2, doc.RootElement.GetProperty("strategies").GetArrayLength());
            Assert.Equal(2, lib.Outlines.Count);
            Assert.Equal(SpecJson(specs[0]), SpecJson(lib.All[0]));
            Assert.Equal(SpecJson(specs[1]), SpecJson(lib.All[1]));
        }

        [Fact]
        public void A_second_start_does_not_touch_the_copy_or_the_new_file()
        {
            File.WriteAllText(StrategiesPath, OldShape(SpecNamed("one")));
            _ = Open();
            File.SetLastWriteTimeUtc(CopyPath, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            byte[] copyBytes = File.ReadAllBytes(CopyPath);
            byte[] newBytes = File.ReadAllBytes(StrategiesPath);

            var lib = Open();

            Assert.Equal(copyBytes, File.ReadAllBytes(CopyPath));
            Assert.Equal(new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc), File.GetLastWriteTimeUtc(CopyPath));
            Assert.Equal(newBytes, File.ReadAllBytes(StrategiesPath));
            Assert.Single(lib.All);
        }

        [Fact]
        public void An_existing_copy_is_never_overwritten()
        {
            File.WriteAllText(CopyPath, "an earlier copy");
            File.WriteAllText(StrategiesPath, OldShape(SpecNamed("one")));

            var lib = Open();

            Assert.Equal("an earlier copy", File.ReadAllText(CopyPath));
            // The library is converted all the same: the earlier copy is the one that is kept.
            using var doc = JsonDocument.Parse(File.ReadAllText(StrategiesPath));
            Assert.Equal(2, doc.RootElement.GetProperty("format").GetInt32());
            Assert.Single(lib.All);
        }

        [Fact]
        public void When_the_copy_cannot_be_made_strategies_json_is_untouched_and_save_writes_nothing()
        {
            Directory.CreateDirectory(CopyPath); // a folder where the copy file would go
            byte[] oldBytes = System.Text.Encoding.UTF8.GetBytes(OldShape(SpecNamed("one")));
            File.WriteAllBytes(StrategiesPath, oldBytes);

            var lib = Open();

            Assert.Equal(oldBytes, File.ReadAllBytes(StrategiesPath));
            Assert.Single(lib.All); // still usable in memory

            lib.Upsert(SpecNamed("two"));
            lib.Remove("one");
            lib.Save();

            Assert.Equal(oldBytes, File.ReadAllBytes(StrategiesPath));
            Assert.Single(lib.All);
            Assert.Equal("two", lib.All[0].Id);

            // Once the copy can be made, a reload makes it and saving works again.
            Directory.Delete(CopyPath);
            lib.Reload();
            Assert.Equal(oldBytes, File.ReadAllBytes(CopyPath));
            lib.Upsert(SpecNamed("three"));
            using var doc = JsonDocument.Parse(File.ReadAllText(StrategiesPath));
            Assert.Equal(2, doc.RootElement.GetProperty("format").GetInt32());
        }

        [Fact]
        public void A_save_after_a_failed_copy_is_blocked_until_a_reload_makes_the_copy()
        {
            Directory.CreateDirectory(CopyPath);
            File.WriteAllText(StrategiesPath, OldShape(SpecNamed("one")));
            var lib = Open();
            lib.Upsert(SpecNamed("two"));
            Assert.DoesNotContain("format", File.ReadAllText(StrategiesPath));
        }

        [Fact]
        public void A_blocked_save_makes_the_copy_and_saves_once_the_copy_can_be_made()
        {
            Directory.CreateDirectory(CopyPath);
            byte[] oldBytes = System.Text.Encoding.UTF8.GetBytes(OldShape(SpecNamed("one")));
            File.WriteAllBytes(StrategiesPath, oldBytes);
            var lib = Open();
            lib.Upsert(SpecNamed("two"));
            Assert.Equal(oldBytes, File.ReadAllBytes(StrategiesPath));

            // No reload: the next edit tries the copy again, and the edit made while blocked is kept.
            Directory.Delete(CopyPath);
            lib.Upsert(SpecNamed("three"));

            Assert.Equal(oldBytes, File.ReadAllBytes(CopyPath));
            using var doc = JsonDocument.Parse(File.ReadAllText(StrategiesPath));
            Assert.Equal(2, doc.RootElement.GetProperty("format").GetInt32());
            Assert.Equal(new[] { "one", "three", "two" }, Open().All.Select(s => s.Id).OrderBy(x => x));
        }

        [Fact]
        public void Two_libraries_opening_the_same_old_file_both_save()
        {
            // WebHost keeps one library per tab: two tabs can read the old file before either
            // has made the copy. The second finds the copy already made, and is not blocked.
            byte[] oldBytes = System.Text.Encoding.UTF8.GetBytes(OldShape(SpecNamed("one")));
            File.WriteAllBytes(StrategiesPath, oldBytes);
            File.WriteAllBytes(CopyPath, oldBytes); // made by the other tab a moment ago

            var lib = Open();
            lib.Upsert(SpecNamed("two"));

            Assert.Equal(oldBytes, File.ReadAllBytes(CopyPath));
            Assert.Equal(new[] { "one", "two" }, Open().All.Select(s => s.Id).OrderBy(x => x));
        }

        [Fact]
        public void A_spec_migration_cannot_take_is_kept_verbatim_and_the_checker_reports_it()
        {
            // An unknown logic word: Migrate throws on it. The spec reads fine.
            var good = SpecNamed("good");
            string bad = SpecJson(SpecNamed("bad")).Replace("\"Logic\": 0", "\"Logic\": 99");
            Assert.Contains("\"Logic\": 99", bad);
            File.WriteAllText(StrategiesPath, "[" + SpecJson(good) + "," + bad + "]");

            var lib = Open();

            var outline = lib.GetOutlineById("bad")!;
            Assert.NotNull(outline);
            Assert.Empty(outline.Entries);
            Assert.StartsWith("Not migrated: ", Assert.Single(outline.Notes));
            Assert.Equal(bad, outline.PreOutlineSpec);
            var result = new OutlineChecker().Check(outline);
            Assert.Contains(result.Problems, p => p.Message == outline.Notes[0]);
            // It is kept through a restart, and the good one is untouched.
            var again = Open();
            Assert.Equal(bad, again.GetOutlineById("bad")!.PreOutlineSpec);
            // The not-migrated one is in the spec view too: it keeps running from its old spec.
            Assert.Equal(new[] { "bad", "good" }, again.All.Select(x => x.Id).OrderBy(x => x));
        }

        [Fact]
        public void A_spec_that_cannot_even_be_read_is_kept_verbatim_too()
        {
            string broken = "{ \"Id\": \"odd\", \"Name\": \"Odd one\", \"Side\": \"not a side\" }";
            File.WriteAllText(StrategiesPath, "[" + SpecJson(SpecNamed("good")) + "," + broken + "]");

            var lib = Open();

            var outline = lib.GetOutlineById("odd")!;
            Assert.Equal("Odd one", outline.Name);
            Assert.Equal(broken, outline.PreOutlineSpec);
            Assert.Empty(CorruptFiles(_dir));
            Assert.NotNull(lib.GetOutlineById("good"));
            Assert.Contains(new OutlineChecker().Check(outline).Problems, p => p.Message.StartsWith("Not migrated: "));
        }

        [Fact]
        public void A_newer_format_is_moved_aside_never_overwritten()
        {
            string future = "{ \"format\": 3, \"strategies\": [ { \"anything\": true } ] }";
            File.WriteAllText(StrategiesPath, future);
            CorruptFileQuarantine.ClearSessionReports();

            var lib = Open();

            Assert.Empty(lib.All);
            Assert.False(File.Exists(StrategiesPath));
            Assert.Equal(future, File.ReadAllText(Assert.Single(CorruptFiles(_dir))));
            Assert.NotEmpty(CorruptFileQuarantine.SessionReports);
            // Saving afterwards writes a new file beside it; the quarantined one is not touched.
            lib.Upsert(SpecNamed("fresh"));
            Assert.Equal(future, File.ReadAllText(Assert.Single(CorruptFiles(_dir))));
        }

        [Fact]
        public void An_object_with_no_format_is_moved_aside()
        {
            File.WriteAllText(StrategiesPath, "{ \"strategies\": [] }");
            var lib = Open();
            Assert.Empty(lib.All);
            Assert.Single(CorruptFiles(_dir));
        }

        [Fact]
        public void A_corrupt_new_form_file_is_moved_aside()
        {
            File.WriteAllText(StrategiesPath, "{ \"format\": 2, \"strategies\": [ { \"Id\": ");
            var lib = Open();
            Assert.Empty(lib.All);
            Assert.False(File.Exists(StrategiesPath));
            Assert.Single(CorruptFiles(_dir));
        }

        [Fact]
        public void A_new_form_file_with_a_broken_outline_is_moved_aside()
        {
            File.WriteAllText(StrategiesPath, "{ \"format\": 2, \"strategies\": [ { \"Id\": 5 } ] }");
            _ = Open();
            Assert.Single(CorruptFiles(_dir));
        }

        [Fact]
        public void Retired_built_ins_move_out_of_the_old_shape()
        {
            var retired = SpecNamed("builtin.long.v16-trilogy");
            File.WriteAllText(StrategiesPath, OldShape(SpecNamed("mine"), retired));

            var lib = Open();

            Assert.Equal("mine", Assert.Single(lib.All).Id);
            var backup = JsonSerializer.Deserialize<List<StrategySpec>>(
                File.ReadAllText(Path.Combine(_dir, RetiredBuiltInStrategies.BackupFileName)), JsonStrategyLibrary._options)!;
            Assert.Equal("builtin.long.v16-trilogy", Assert.Single(backup).Id);
            Assert.DoesNotContain("builtin.long.v16-trilogy", File.ReadAllText(StrategiesPath));
        }

        [Fact]
        public void Retired_built_ins_move_out_of_the_new_shape_too()
        {
            var lib = Open();
            lib.Upsert(SpecNamed("mine"));
            lib.Upsert(SpecNamed("builtin.short.v16-trilogy"));
            Assert.Equal(2, lib.All.Count);

            var again = Open();

            Assert.Equal("mine", Assert.Single(again.All).Id);
            Assert.DoesNotContain("builtin.short.v16-trilogy", File.ReadAllText(StrategiesPath));
            Assert.Contains("builtin.short.v16-trilogy", File.ReadAllText(Path.Combine(_dir, RetiredBuiltInStrategies.BackupFileName)));
        }

        [Fact]
        public void The_spec_view_hides_an_outline_the_old_spec_cannot_hold()
        {
            var lib = Open();
            lib.Upsert(SpecNamed("plain"));
            var rich = new OutlineMigrator().Migrate(SpecNamed("rich")) with
            {
                Limits = new[] { new OutlineLimit(OutlineLimitKind.MaxTradesPerDay, 3) }
            };
            lib.Upsert(rich);

            Assert.Equal(2, lib.Outlines.Count);
            Assert.Equal("plain", Assert.Single(lib.All).Id);
            Assert.Null(lib.GetById("rich"));
            Assert.NotNull(lib.GetOutlineById("rich"));

            var again = Open();
            Assert.Equal(2, again.Outlines.Count);
            Assert.Equal("plain", Assert.Single(again.All).Id);
            Assert.Equal(OutlineLimitKind.MaxTradesPerDay, again.GetOutlineById("rich")!.Limits.Single().Kind);
        }

        [Fact]
        public void Upsert_of_a_spec_then_a_reload_returns_an_equal_spec()
        {
            var spec = SpecNamed("keep", OutlineTestSupport.Sequence(
                OutlineTestSupport.Marker("s1", within: 4), OutlineTestSupport.Osc("s2", LeafOperator.LessThan, 30, within: 2)));
            var lib = Open();
            lib.Upsert(spec);

            var again = Open();

            Assert.Equal(SpecJson(spec), SpecJson(Assert.Single(again.All)));
            Assert.Equal(SpecJson(spec), SpecJson(again.GetById("keep")!));
        }

        [Fact]
        public void Upsert_replaces_by_id_and_remove_deletes_in_both_views()
        {
            var lib = Open();
            lib.Upsert(SpecNamed("a"));
            lib.Upsert(SpecNamed("a") with { Name = "Renamed" });
            Assert.Equal("Renamed", Assert.Single(lib.All).Name);
            Assert.Single(lib.Outlines);
            lib.Remove("a");
            Assert.Empty(lib.All);
            Assert.Empty(lib.Outlines);
            Assert.Empty(Open().Outlines);
        }

        [Fact]
        public void Upsert_of_a_spec_migration_cannot_take_keeps_it_as_not_migrated()
        {
            var lib = Open();
            var bad = SpecNamed("bad") with
            {
                Conditions = new ConditionGroup("g", (LogicOperator)99, new ConditionNode[] { OutlineTestSupport.Marker("m") })
            };
            lib.Upsert(bad);

            var outline = lib.GetOutlineById("bad")!;
            Assert.StartsWith("Not migrated: ", outline.Notes.Single());
            Assert.Equal(SpecJson(bad), outline.PreOutlineSpec);
            // A not-migrated outline still runs from its old spec (STRATEGY_DESIGN 14.10 item 17), so
            // the spec view holds it.
            Assert.Equal("bad", Assert.Single(lib.All).Id);
            Assert.NotNull(Open().GetOutlineById("bad")!.PreOutlineSpec);
        }

        [Fact]
        public void An_empty_or_missing_file_starts_empty_and_writes_nothing_by_itself()
        {
            Assert.Empty(Open().Outlines);
            Assert.False(File.Exists(StrategiesPath));
            Assert.False(File.Exists(CopyPath));
            File.WriteAllText(StrategiesPath, "  ");
            Assert.Empty(Open().Outlines);
            Assert.False(File.Exists(CopyPath));
        }

        [Fact]
        public void A_new_form_file_makes_no_copy()
        {
            var lib = Open();
            lib.Upsert(SpecNamed("a"));
            _ = Open();
            Assert.False(File.Exists(CopyPath));
        }
    }
}
