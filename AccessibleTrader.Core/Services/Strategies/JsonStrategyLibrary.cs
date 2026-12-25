using System.Text.Json;
using System.Text.Json.Serialization;
using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Services.Strategies
{
    /// <summary>
    /// JSON-on-disk library. Stores every strategy as a <see cref="StrategyOutline"/> in a single
    /// <c>strategies.json</c> under the app-data directory, shaped
    /// <c>{ "format": 2, "strategies": [ ... ] }</c>. <see cref="IStrategyLibrary"/> is a view over the
    /// same list: every outline the old <see cref="StrategySpec"/> can hold is shown as that spec.
    ///
    /// <para>
    /// The old shape (a JSON array of specs) is converted on the first read. Before anything is
    /// rewritten the file is copied byte for byte to <see cref="PreOutlineFileName"/>, and that copy is
    /// never overwritten. If the copy cannot be made or checked, strategies.json is left as it was,
    /// the converted list stays in memory, and <see cref="Save"/> writes nothing until a later
    /// <see cref="Reload"/> makes the copy. A spec that cannot be converted is kept with its original
    /// JSON, never dropped. A file of a newer format, or one that cannot be read, is moved aside and
    /// never overwritten (<see cref="CorruptFileQuarantine"/>).
    /// </para>
    /// </summary>
    public class JsonStrategyLibrary : IStrategyLibrary, IOutlineLibrary
    {
        public const string PreOutlineFileName = "strategies.pre-outline.json";
        public const int CurrentFormat = 2;

        private readonly string _filepath;
        private List<StrategyOutline> _outlines = new();
        private IReadOnlyList<StrategySpec>? _specView;
        private bool _saveBlocked;
        private static readonly OutlineMigrator _migrator = new();

        /// <summary>The options the old saved spec was written with; also how a spec is compared.</summary>
        internal static readonly JsonSerializerOptions _options = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        };

        internal static readonly JsonSerializerOptions _outlineOptions = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
            Converters = { new JsonStringEnumConverter() },
        };

        private sealed class OutlineFile
        {
            [JsonPropertyName("format")] public int Format { get; set; } = CurrentFormat;
            [JsonPropertyName("strategies")] public List<StrategyOutline> Strategies { get; set; } = new();
        }

        public IReadOnlyList<StrategySpec> All => _specView ??= BuildSpecView();

        public IReadOnlyList<StrategyOutline> Outlines => _outlines;

        public JsonStrategyLibrary(IPlatformPathService pathService)
        {
            _filepath = Path.Combine(pathService.AppDataDirectory, "strategies.json");
            Reload();
        }

        private IReadOnlyList<StrategySpec> BuildSpecView()
        {
            var view = new List<StrategySpec>(_outlines.Count);
            foreach (var outline in _outlines)
            {
                // An outline the old spec cannot hold is simply not in this view, except one that
                // was never migrated: it still holds its old spec, and keeps running from it.
                try { view.Add(_migrator.ToSpec(outline)); }
                catch (Exception)
                {
                    if (outline.PreOutlineSpec == null) continue;
                    try
                    {
                        var kept = JsonSerializer.Deserialize<StrategySpec>(outline.PreOutlineSpec, _options);
                        if (kept != null) view.Add(kept);
                    }
                    catch (Exception) { }
                }
            }
            return view;
        }

        private void Changed() => _specView = null;

        public StrategySpec? GetById(string id) =>
            All.FirstOrDefault(s => s.Id == id);

        public StrategyOutline? GetOutlineById(string id) =>
            _outlines.FirstOrDefault(o => o.Id == id);

        public void Upsert(StrategySpec spec)
        {
            StrategyOutline outline;
            try { outline = _migrator.Migrate(spec); }
            catch (Exception ex)
            {
                outline = OutlineMigrator.NotMigrated(
                    spec.Id, spec.Name, spec.Description, ex.Message,
                    JsonSerializer.Serialize(spec, _options), spec.CreatedUtc, spec.UpdatedUtc);
            }
            Upsert(outline);
        }

        public void Upsert(StrategyOutline outline)
        {
            int idx = _outlines.FindIndex(o => o.Id == outline.Id);
            if (idx >= 0) _outlines[idx] = outline;
            else _outlines.Add(outline);
            Changed();
            Save();
        }

        public void Remove(string id) => RemoveOutline(id);

        public void RemoveOutline(string id)
        {
            int removed = _outlines.RemoveAll(o => o.Id == id);
            if (removed > 0)
            {
                Changed();
                Save();
            }
        }

        public void Save()
        {
            // A blocked save tries the copy again, so an edit made after the copy becomes
            // possible (the folder freed, the disk unlocked) is not lost.
            if (_saveBlocked && KeepPreOutlineCopy()) _saveBlocked = false;
            if (_saveBlocked)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"Strategies not saved: the old strategies.json has no {PreOutlineFileName} copy yet, so it is left as it is until the copy can be made.");
                return;
            }
            try
            {
                var file = new OutlineFile { Strategies = _outlines };
                string json = JsonSerializer.Serialize(file, _outlineOptions);
                AtomicFile.WriteAllText(_filepath, json);
            }
            catch (Exception ex)
            {
                // Strategy persistence is best-effort. A disk failure must never crash the app —
                // the in-memory list remains the working source of truth and the next save retries.
                System.Diagnostics.Debug.WriteLine($"Failed to save strategies: {ex.Message}");
            }
        }

        public void Reload()
        {
            _saveBlocked = false;
            Changed();
            try
            {
                // A fresh install starts with an EMPTY library, deliberately. Until 2026-08-01
                // this method ended with BuiltInStrategySeeds.EnsureSeeded(this), which wrote
                // thirty research specs into every new library on first launch — research
                // artifacts wearing the product's authority. The specs now live in the research
                // lab's catalogue and reach a library only through an explicit import
                // (StrategyBundleService). See docs/STRATEGY_LIBRARY_POLICY.md.
                if (!File.Exists(_filepath))
                {
                    _outlines = new List<StrategyOutline>();
                    return;
                }
                string json = File.ReadAllText(_filepath);
                if (string.IsNullOrWhiteSpace(json))
                {
                    _outlines = new List<StrategyOutline>();
                    return;
                }
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                switch (root.ValueKind)
                {
                    case JsonValueKind.Array:
                        ReadOldShape(root);
                        break;
                    case JsonValueKind.Object:
                        ReadNewShape(root);
                        break;
                    case JsonValueKind.Null:
                        _outlines = new List<StrategyOutline>();
                        break;
                    default:
                        throw new JsonException("strategies.json is neither a list of strategies nor a strategies object.");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to load strategies: {ex.Message}");
                // CRITICAL data-loss guard: a corrupt file is moved aside intact rather than
                // being replaced. Reload() leaves an empty in-memory list, and the next Save()
                // would otherwise overwrite the user's whole library with that empty list —
                // the quarantine copy is the only remaining route back to their strategies.
                // A file of a NEWER format takes the same road: it is never overwritten in place.
                CorruptFileQuarantine.MoveAside(_filepath, ex);
                _outlines = new List<StrategyOutline>();
            }
            finally
            {
                Changed();
            }
        }

        private void ReadNewShape(JsonElement root)
        {
            if (!root.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.Number
                || !format.TryGetInt32(out int number))
                throw new JsonException("strategies.json has no format number.");
            if (number != CurrentFormat)
                throw new JsonException($"strategies.json is format {number}; this version reads format {CurrentFormat}.");
            var outlines = root.TryGetProperty("strategies", out var list)
                ? list.Deserialize<List<StrategyOutline>>(_outlineOptions) ?? new List<StrategyOutline>()
                : new List<StrategyOutline>();

            // Built-ins the catalogue has retired can arrive again through a bundle; they go to
            // strategies.retired.json as specs, exactly as from the old shape.
            var retired = new List<(StrategyOutline Outline, StrategySpec Spec)>();
            foreach (var outline in outlines.Where(o => RetiredBuiltInStrategies.Ids.Contains(o.Id)))
            {
                try { retired.Add((outline, _migrator.ToSpec(outline))); }
                catch (Exception) { /* not a spec the backup can hold: stays in the library */ }
            }
            if (retired.Count > 0)
            {
                var kept = RetiredBuiltInStrategies.MoveOut(
                    retired.Select(r => r.Spec).ToList(), Path.GetDirectoryName(_filepath)!, _options);
                var moved = retired.Where(r => !kept.Contains(r.Spec)).Select(r => r.Outline).ToHashSet();
                if (moved.Count > 0)
                {
                    outlines = outlines.Where(o => !moved.Contains(o)).ToList();
                    _outlines = outlines;
                    Save();
                    return;
                }
            }
            _outlines = outlines;
        }

        private void ReadOldShape(JsonElement root)
        {
            var specs = new List<StrategySpec>();
            var raw = new Dictionary<StrategySpec, string>(ReferenceEqualityComparer.Instance);
            var unreadable = new List<StrategyOutline>();
            int index = 0;
            foreach (var element in root.EnumerateArray())
            {
                string text = element.GetRawText();
                try
                {
                    var spec = element.Deserialize<StrategySpec>(_options)
                        ?? throw new JsonException("the entry is empty.");
                    specs.Add(spec);
                    raw[spec] = text;
                }
                catch (Exception ex)
                {
                    unreadable.Add(OutlineMigrator.NotMigrated(
                        StringProperty(element, "id") ?? $"unreadable-{index + 1}",
                        StringProperty(element, "name") ?? $"Unreadable strategy {index + 1}",
                        StringProperty(element, "description") ?? "",
                        ex.Message, text));
                }
                index++;
            }

            bool copied = KeepPreOutlineCopy();

            // Built-ins the catalogue has retired go to strategies.retired.json (Cody,
            // 2026-11-16); the library is saved without them only once they are there.
            var keptSpecs = RetiredBuiltInStrategies.MoveOut(specs, Path.GetDirectoryName(_filepath)!, _options);

            var outlines = new List<StrategyOutline>(keptSpecs.Count + unreadable.Count);
            foreach (var spec in keptSpecs)
            {
                try { outlines.Add(_migrator.Migrate(spec)); }
                catch (Exception ex)
                {
                    outlines.Add(OutlineMigrator.NotMigrated(
                        spec.Id, spec.Name, spec.Description, ex.Message, raw[spec],
                        spec.CreatedUtc, spec.UpdatedUtc));
                }
            }
            outlines.AddRange(unreadable);
            _outlines = outlines;

            if (copied) Save();
            else _saveBlocked = true;
        }

        /// <summary>
        /// Copies strategies.json byte for byte to <see cref="PreOutlineFileName"/> and checks the
        /// copy. A copy already there is left alone (never overwritten) and counts as made, whether
        /// an earlier start made it or another window (WebHost has one library per tab) made it a
        /// moment ago while this one was reading the same old file.
        /// </summary>
        private bool KeepPreOutlineCopy()
        {
            string copy = Path.Combine(Path.GetDirectoryName(_filepath)!, PreOutlineFileName);
            try
            {
                try { File.Copy(_filepath, copy, overwrite: false); }
                catch (IOException) when (File.Exists(copy)) { return true; }
                if (File.ReadAllBytes(_filepath).AsSpan().SequenceEqual(File.ReadAllBytes(copy))) return true;
                System.Diagnostics.Debug.WriteLine($"The copy {PreOutlineFileName} did not match strategies.json; strategies.json is left as it is.");
                return false;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Could not copy strategies.json to {PreOutlineFileName}; strategies.json is left as it is: {ex.Message}");
                return false;
            }
        }

        private static string? StringProperty(JsonElement element, string name)
        {
            if (element.ValueKind != JsonValueKind.Object) return null;
            foreach (var p in element.EnumerateObject())
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String)
                    return p.Value.GetString();
            return null;
        }
    }
}
