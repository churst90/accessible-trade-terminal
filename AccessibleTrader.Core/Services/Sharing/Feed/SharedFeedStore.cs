using System.Collections.Concurrent;
using System.Text;
using AccessibleTrader.Sharing.Contracts;

namespace AccessibleTrader.Core.Services.Sharing.Feed
{
    /// <summary>One share the website is following: the document as last read, and a number that
    /// goes up only when something a chart draws has changed (not when the owner merely goes
    /// offline, and not when the same snapshot arrives again).</summary>
    public sealed record SharedFeedEntry(string ShareId, ShareDocument Document, long Version, string Alias = "");

    /// <summary>The shares' latest documents. The website's relay follower writes here; the
    /// shared-chart data provider and series provider read from here, so a chart opened from a
    /// desktop share draws the owner's own values and computes nothing.
    /// A share is read only through a key that this person's page was given when it opened the
    /// share (see <see cref="SharedFeedStore.Grant"/>): the chart's symbol is "BTCUSDT~" and a long
    /// random part. No name a visitor can type, save, import or restore reaches another person's
    /// share, and two shares of the same instrument never share bars.</summary>
    public interface ISharedFeedStore
    {
        /// <summary>Finds a share by the key a page was given for it.</summary>
        bool TryGet(string key, out SharedFeedEntry entry);
        /// <summary>Every share held, for the spacings they use.</summary>
        IReadOnlyList<SharedFeedEntry> All();
        /// <summary>Every key in use with the share it opens, for the series lists.</summary>
        IReadOnlyList<(string Key, SharedFeedEntry Entry)> Granted();
    }

    public sealed class SharedFeedStore : ISharedFeedStore
    {
        private readonly ConcurrentDictionary<string, (SharedFeedEntry Entry, string Print)> _items =
            new(StringComparer.Ordinal);
        // key -> share id. A share's id is the secret its link carries, so a chart never holds it;
        // it holds a key made for this page alone, which is worth nothing once released.
        private readonly ConcurrentDictionary<string, string> _keys = new(StringComparer.Ordinal);
        private long _version;

        public const string DefaultAlias = "Shared chart";
        private const char Mark = '~';

        /// <summary>The name a chart shows and says for <paramref name="symbol"/>: what comes before the
        /// key's "~". A symbol with no key is itself.</summary>
        public static string Shown(string? symbol)
        {
            if (symbol == null) return "";
            int cut = symbol.IndexOf(Mark);
            return cut < 0 ? symbol : symbol[..cut];
        }

        /// <summary>The owner's venue a key carries ("Kraken"), or "" when the share names none.</summary>
        public static string VenueOf(string? symbol)
        {
            if (symbol == null) return "";
            int a = symbol.IndexOf(Mark);
            if (a < 0) return "";
            int b = symbol.IndexOf(Mark, a + 1);
            return b < 0 ? "" : symbol[(a + 1)..b];
        }

        /// <summary>The owner's venue as a key carries it: no "~", cut to 30 characters.</summary>
        public static string VenueName(ShareDocument doc)
        {
            string v = (doc.Instrument?.Provider ?? "").Replace("~", "").Trim();
            return v.Length > 30 ? v[..30].TrimEnd() : v;
        }

        /// <summary>The name a share's chart goes by: the owner's instrument, or "Shared chart".</summary>
        public static string DisplayOf(ShareDocument doc)
        {
            string want = (doc.Instrument?.Symbol ?? "").Replace("~", "").Trim();
            if (want.Length > 40) want = want[..40];
            return want.Length == 0 ? DefaultAlias : want;
        }

        /// <summary>Makes a key for one page's chart of a share: <paramref name="display"/>, "~", 128
        /// the venue, "~" and 128
        /// random bits. The key is never the share's id and is never shared between pages.</summary>
        public string Grant(string shareId, string display, string venue = "")
        {
            string name = (display ?? "").Replace("~", "").Trim();
            if (name.Length == 0) name = DefaultAlias;
            var bytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
            string key = name + Mark + (venue ?? "").Replace("~", "") + Mark + Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            _keys[key] = shareId;
            return key;
        }

        /// <summary>Takes a key back: it opens nothing from now on.</summary>
        public void Revoke(string? key)
        {
            if (key != null) _keys.TryRemove(key, out _);
        }

        public bool TryGet(string key, out SharedFeedEntry entry)
        {
            if (key != null && _keys.TryGetValue(key, out var id) && _items.TryGetValue(id, out var hit))
            { entry = hit.Entry; return true; }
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

        public IReadOnlyList<(string Key, SharedFeedEntry Entry)> Granted()
        {
            var list = new List<(string, SharedFeedEntry)>();
            foreach (var kv in _keys)
                if (_items.TryGetValue(kv.Value, out var hit)) list.Add((kv.Key, hit.Entry));
            return list;
        }

        public IReadOnlyList<SharedFeedEntry> All() => _items.Values.Select(v => v.Entry).ToList();

        /// <summary>Stores a document that already passed the codec. Returns the entry, with a new
        /// version only when what a chart draws differs from what was stored.</summary>
        public SharedFeedEntry Set(string shareId, ShareDocument doc)
        {
            string print = Fingerprint(doc);
            string alias = DisplayOf(doc);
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
            foreach (var kv in _keys.Where(k => k.Value == shareId).ToList()) _keys.TryRemove(kv.Key, out _);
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
