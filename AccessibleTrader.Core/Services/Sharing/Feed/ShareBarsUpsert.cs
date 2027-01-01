using System.Globalization;
using System.Text.Json;
using AccessibleTrader.Sharing.Contracts;

namespace AccessibleTrader.Core.Services.Sharing.Feed
{
    /// <summary>
    /// The small update the desktop app sends between full snapshots:
    /// <c>{"kind":"bars.upsert","bars":[{"t":"2026-12-31T10:00:00.0000000Z","o":..,"h":..,"l":..,"c":..,"v":..}]}</c>.
    /// A bar with the time of one already there replaces it; a later time is added at the end.
    /// Anything else (an older time, a non-number, a bar that breaks the rules a snapshot keeps) is
    /// refused and the chart stays as it was. The owner's next full snapshot brings every value back
    /// into line, so a bar added here carries no value for the indicators until then.
    /// </summary>
    public static class ShareBarsUpsert
    {
        public const string Kind = "bars.upsert";
        private const int MaxBarsInUpdate = 16;

        /// <summary>Applies the update to a copy of <paramref name="doc"/>. The document given is never changed.</summary>
        public static bool TryApply(ShareDocument doc, JsonElement payload, out ShareDocument next, out string why)
        {
            next = doc;
            why = "";
            if (payload.ValueKind != JsonValueKind.Object
                || !payload.TryGetProperty("kind", out var kind) || kind.ValueKind != JsonValueKind.String
                || kind.GetString() != Kind
                || !payload.TryGetProperty("bars", out var bars) || bars.ValueKind != JsonValueKind.Array)
            { why = "That update was not one this chart knows."; return false; }
            int count = bars.GetArrayLength();
            if (count == 0 || count > MaxBarsInUpdate) { why = "That update had no usable bars."; return false; }
            if (doc.Bars?.Time is not { Length: > 0 }) { why = "There is no chart to update yet."; return false; }

            var time = doc.Bars.Time!.ToList();
            var open = doc.Bars.Open!.ToList();
            var high = doc.Bars.High!.ToList();
            var low = doc.Bars.Low!.ToList();
            var close = doc.Bars.Close!.ToList();
            var volume = doc.Bars.Volume!.ToList();
            int added = 0;

            foreach (var b in bars.EnumerateArray())
            {
                if (b.ValueKind != JsonValueKind.Object
                    || !b.TryGetProperty("t", out var t) || t.ValueKind != JsonValueKind.String
                    || !DateTime.TryParse(t.GetString(), CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var when)
                    || !Num(b, "o", out var o) || !Num(b, "h", out var h) || !Num(b, "l", out var l)
                    || !Num(b, "c", out var c) || !Num(b, "v", out var v))
                { why = "That update had a bar that could not be read."; return false; }

                long ms = new DateTimeOffset(DateTime.SpecifyKind(when, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
                int at = time.LastIndexOf(ms);
                if (at >= 0)
                {
                    open[at] = o; high[at] = h; low[at] = l; close[at] = c; volume[at] = v;
                }
                else if (ms > time[^1])
                {
                    time.Add(ms); open.Add(o); high.Add(h); low.Add(l); close.Add(c); volume.Add(v);
                    added++;
                }
                else { why = "That update had a bar older than the chart's last."; return false; }
            }

            var copy = new ShareDocument
            {
                Format = doc.Format, Version = doc.Version, Id = doc.Id, Owner = doc.Owner,
                ChangedAt = doc.ChangedAt, Source = doc.Source, Instrument = doc.Instrument, View = doc.View,
                Drawings = doc.Drawings, App = doc.App,
                Bars = new ShareBars
                {
                    Time = time.ToArray(), Open = open.ToArray(), High = high.ToArray(),
                    Low = low.ToArray(), Close = close.ToArray(), Volume = volume.ToArray(),
                },
                Series = (doc.Series ?? new()).Select(s => new ShareSeries
                {
                    Id = s.Id, Name = s.Name, Kind = s.Kind, Pane = s.Pane, Levels = s.Levels,
                    Outputs = (s.Outputs ?? new()).Select(o => new ShareOutput
                    {
                        Name = o.Name, Style = o.Style, Color = o.Color,
                        Values = (o.Values ?? []).Concat(new double?[added]).ToArray(),
                    }).ToList(),
                }).ToList(),
            };

            // The rules a snapshot keeps, kept here too, and the same cap on how many bars.
            if (copy.Bars.Time!.Length > ShareWords.MaxBars)
            {
                int cut = copy.Bars.Time.Length - ShareWords.MaxBars;
                copy.Bars = new ShareBars
                {
                    Time = copy.Bars.Time[cut..], Open = copy.Bars.Open![cut..], High = copy.Bars.High![cut..],
                    Low = copy.Bars.Low![cut..], Close = copy.Bars.Close![cut..], Volume = copy.Bars.Volume![cut..],
                };
                foreach (var s in copy.Series!) foreach (var o in s.Outputs!) o.Values = o.Values![cut..];
            }
            if (!ShareDocumentValidator.Validate(copy, out why)) return false;
            next = copy;
            return true;
        }

        private static bool Num(JsonElement b, string name, out double value)
        {
            value = 0;
            return b.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.Number
                   && e.TryGetDouble(out value) && double.IsFinite(value);
        }
    }
}
