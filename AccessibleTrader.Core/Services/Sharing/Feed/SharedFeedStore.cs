using System.Collections.Concurrent;
using System.Text;
using AccessibleTrader.Sharing.Contracts;

namespace AccessibleTrader.Core.Services.Sharing.Feed
{
    /// <summary>One share the website is following: the document as last read, and a number that
    /// goes up only when something a chart draws has changed (not when the owner merely goes
    /// offline, and not when the same snapshot arrives again).</summary>
    public sealed record SharedFeedEntry(string ShareId, ShareDocument Document, long Version, string Alias = "");

    /// <summary>The shares' latest documents, by share id. The website's relay follower writes
    /// here; the shared-chart data provider and series provider read from here, so a chart opened
    /// from a desktop share draws the owner's own values and computes nothing.</summary>
    public interface ISharedFeedStore
    {
        /// <summary>Finds a share by the name a chart calls it (its alias).</summary>
        bool TryGet(string alias, out SharedFeedEntry entry);
        IReadOnlyList<SharedFeedEntry> All();
    }

    public sealed class SharedFeedStore : ISharedFeedStore
    {
        private readonly ConcurrentDictionary<string, (SharedFeedEntry Entry, string Print)> _items =
            new(StringComparer.Ordinal);
        // The name a chart calls a share. A share's id is the secret its link carries, so a chart
        // never holds it: its symbol is the owner's instrument (or "Shared chart"), kept unique here.
        private readonly Dictionary<string, string> _alias = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _aliasOf = new(StringComparer.Ordinal);
        private readonly object _aliasGate = new();
        private long _version;

        public const string DefaultAlias = "Shared chart";

        public bool TryGet(string alias, out SharedFeedEntry entry)
        {
            string? id = null;
            if (alias != null) lock (_aliasGate) _alias.TryGetValue(alias, out id);
            if (id != null && _items.TryGetValue(id, out var hit)) { entry = hit.Entry; return true; }
            entry = null!;
            return false;
        }

        /// <summary>Finds a share by its id (for the follower and for tests; a chart never has the id).</summary>
        public bool TryGetById(string shareId, out SharedFeedEntry entry)
        {
            if (shareId != null && _items.TryGetValue(shareId, out var hit)) { entry = hit.Entry; return true; }
            entry = null!;
            return false;
        }

        /// <summary>The name the chart of this share goes by, or null when the share is not held.</summary>
        public string? AliasOf(string shareId)
        {
            lock (_aliasGate) return _aliasOf.TryGetValue(shareId, out var a) ? a : null;
        }

        private string Claim(string shareId, ShareDocument doc)
        {
            string want = (doc.Instrument?.Symbol ?? "").Replace("~", "").Trim();
            if (want.Length > 40) want = want[..40];
            if (want.Length == 0) want = DefaultAlias;
            lock (_aliasGate)
            {
                if (_aliasOf.TryGetValue(shareId, out var had))
                {
                    if (string.Equals(had, want, StringComparison.OrdinalIgnoreCase)
                        || (had.StartsWith(want + " ", StringComparison.OrdinalIgnoreCase) && int.TryParse(had[(want.Length + 1)..], out _)))
                        return had;
                    _alias.Remove(had);
                }
                string name = want;
                for (int n = 2; _alias.TryGetValue(name, out var owner) && owner != shareId; n++) name = $"{want} {n}";
                _alias[name] = shareId;
                _aliasOf[shareId] = name;
                return name;
            }
        }

        public IReadOnlyList<SharedFeedEntry> All() => _items.Values.Select(v => v.Entry).ToList();

        /// <summary>Stores a document that already passed the codec. Returns the entry, with a new
        /// version only when what a chart draws differs from what was stored.</summary>
        public SharedFeedEntry Set(string shareId, ShareDocument doc)
        {
            string print = Fingerprint(doc);
            string alias = Claim(shareId, doc);
            while (true)
            {
                if (_items.TryGetValue(shareId, out var old))
                {
                    if (old.Print == print)
                    {
                        var same = (new SharedFeedEntry(shareId, doc, old.Entry.Version, alias), print);
                        if (_items.TryUpdate(shareId, same, old)) return same.Item1;
                        continue;
                    }
                    var next = (new SharedFeedEntry(shareId, doc, Interlocked.Increment(ref _version), alias), print);
                    if (_items.TryUpdate(shareId, next, old)) return next.Item1;
                    continue;
                }
                var first = (new SharedFeedEntry(shareId, doc, Interlocked.Increment(ref _version), alias), print);
                if (_items.TryAdd(shareId, first)) return first.Item1;
            }
        }

        public void Remove(string shareId)
        {
            _items.TryRemove(shareId, out _);
            lock (_aliasGate)
                if (_aliasOf.Remove(shareId, out var a)) _alias.Remove(a);
        }

        /// <summary>A short description of what a chart draws from the document: the view, every
        /// bar's time and prices, and every output's values. Two documents with the same print draw
        /// the same chart.</summary>
        internal static string Fingerprint(ShareDocument d)
        {
            var sb = new StringBuilder();
            var i = d.Instrument;
            sb.Append(i?.Market).Append('|').Append(i?.Provider).Append('|').Append(i?.Symbol).Append('|').Append(i?.Timeframe).Append('#');
            var v = d.View;
            sb.Append(v?.ChartType).Append(v?.HeikinAshi).Append(v?.Bricks?.Type).Append(v?.Bricks?.BoxSize)
              .Append(v?.Scale?.Mode).Append(v?.Scale?.Log).Append(v?.Scale?.Inverted);
            foreach (var h in v?.PaneHeights ?? new()) sb.Append(',').Append(h);
            sb.Append('#');
            var b = d.Bars;
            int n = b?.Time?.Length ?? 0;
            long h1 = 17;
            for (int k = 0; k < n; k++)
            {
                h1 = h1 * 31 + b!.Time![k];
                h1 = h1 * 31 + b.Open![k].GetHashCode();
                h1 = h1 * 31 + b.High![k].GetHashCode();
                h1 = h1 * 31 + b.Low![k].GetHashCode();
                h1 = h1 * 31 + b.Close![k].GetHashCode();
                h1 = h1 * 31 + b.Volume![k].GetHashCode();
            }
            sb.Append(n).Append(':').Append(h1).Append('#');
            foreach (var s in d.Series ?? new())
            {
                sb.Append(s.Id).Append('/').Append(s.Name).Append('/').Append(s.Kind).Append('/').Append(s.Pane);
                foreach (var l in s.Levels ?? new()) sb.Append('L').Append(l);
                foreach (var o in s.Outputs ?? new())
                {
                    long h2 = 19;
                    foreach (var x in o.Values ?? []) h2 = h2 * 31 + (x?.GetHashCode() ?? 7);
                    sb.Append('[').Append(o.Name).Append(o.Style).Append(o.Color).Append(':').Append(h2).Append(']');
                }
                sb.Append(';');
            }
            foreach (var dr in d.Drawings ?? new())
            {
                sb.Append('D').Append(dr.Id).Append(dr.Type).Append(dr.Color).Append(dr.Label);
                foreach (var p in dr.Points ?? new()) sb.Append(p.Time).Append(',').Append(p.Price);
            }
            return sb.ToString();
        }
    }
}
