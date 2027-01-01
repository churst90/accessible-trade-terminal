using AccessibleTrader.Sdk.Enums;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sharing.Contracts;

namespace AccessibleTrader.Core.Services.Sharing.Feed
{
    /// <summary>
    /// The indicators of a desktop share, drawn from the values the owner's app worked out. Nothing
    /// is recomputed: a Pine, C# or plugin series is only numbers here, and so is a built-in one.
    /// There is one entry per shared series, under the code <c>SHARED_SR_{key}~{seriesId}, where the key is the page's own (never the share's id)</c>,
    /// and it is never listed in the indicator dialog (<see cref="IsFeedCode"/>).
    /// </summary>
    public sealed class SharedFeedSeriesProvider : IIndicatorProvider
    {
        public const string Prefix = "SHARED_SR_";
        private const char Split = '~';
        private readonly ISharedFeedStore _store;

        public SharedFeedSeriesProvider(ISharedFeedStore store) => _store = store;

        public string Name => "Shared.Series";

        public static string CodeFor(string shareId, string seriesId) => Prefix + shareId + Split + seriesId;
        public static bool IsFeedCode(string? code) =>
            code != null && code.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

        private static bool Decode(string code, out string shareId, out string seriesId)
        {
            shareId = seriesId = "";
            if (!IsFeedCode(code)) return false;
            // The share part is a key, "Name~Venue~random", so the series id follows the THIRD "~".
            int cut = Prefix.Length - 1;
            for (int n = 0; n < 3; n++)
            {
                cut = code.IndexOf(Split, cut + 1);
                if (cut < 0) return false;
            }
            shareId = code[Prefix.Length..cut];
            seriesId = code[(cut + 1)..];
            return true;
        }

        /// <summary>Never lists anything. A shared series' code holds a viewer's private key, so the
        /// codes are not enumerable by anyone; a code is answered only by <see cref="TryGetMetadata"/>.</summary>
        public List<IndicatorMetadata> GetIndicators() => new();

        /// <summary>The metadata of one shared series, from its code. Null unless the code's key is
        /// a live one (the caller must already know it).</summary>
        public IndicatorMetadata? TryGetMetadata(string code)
        {
            if (!Decode(code, out var key, out var seriesId) || !_store.TryGet(key, out var entry)) return null;
            var paneOf = new Dictionary<int, string> { [0] = "Main" };
            foreach (var s in entry.Document.Series ?? new())
            {
                if (!paneOf.ContainsKey(s.Pane)) paneOf[s.Pane] = SharedFeedForm.Display(s);
                if (s.Id != seriesId) continue;
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var components = new List<IndicatorComponentMetadata>();
                foreach (var o in s.Outputs ?? new())
                {
                    string name = string.IsNullOrWhiteSpace(o.Name) ? "Value" : o.Name;
                    while (!names.Add(name)) name += " ";
                    components.Add(Component(name, o));
                }
                return new IndicatorMetadata
                {
                    Code = code,
                    Causality = ComponentCausality.Causal,
                    Name = SharedFeedForm.Display(s),
                    Category = "Shared chart",
                    DefaultPane = s.Pane <= 0 ? "Main" : paneOf[s.Pane],
                    Components = components,
                };
            }
            return null;
        }

        private static IndicatorComponentMetadata Component(string name, ShareOutput o) => new()
        {
            Name = name,
            DisplayName = name,
            Role = ComponentRole.PriceAction,
            DisplayType = o.Style switch
            {
                "histogram" => ComponentDisplayType.Histogram,
                "area" => ComponentDisplayType.Area,
                "step" => ComponentDisplayType.StepLine,
                "markers" => ComponentDisplayType.Dot,
                _ => ComponentDisplayType.Line,
            },
            DefaultColorHex = string.IsNullOrWhiteSpace(o.Color) ? "#4FC3F7" : o.Color,
            DefaultThickness = 1.6f,
            DefaultPitchMapping = PitchMapping.Value,
            SpeechTemplate = "{name}. {type}. {value:price}.",
        };

        public void Calculate(string code, ReadOnlySpan<Ohlcv> data,
            Dictionary<string, object> parameters, IIndicatorResultBuffer buffer)
        {
            if (!Decode(code, out var shareId, out var seriesId) || data.Length == 0) return;
            if (!_store.TryGet(shareId, out var entry)) return;
            var series = (entry.Document.Series ?? new()).FirstOrDefault(s => s.Id == seriesId);
            var times = entry.Document.Bars?.Time;
            if (series == null || times == null) return;

            // Each bar of the chart takes the owner's value for the bar with the same time.
            var at = new Dictionary<long, int>(times.Length);
            for (int i = 0; i < times.Length; i++) at[times[i]] = i;

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var o in series.Outputs ?? new())
            {
                string name = string.IsNullOrWhiteSpace(o.Name) ? "Value" : o.Name;
                while (!names.Add(name)) name += " ";
                var span = buffer.GetComponentSpan(name);
                span.Fill(double.NaN);
                var values = o.Values ?? [];
                for (int i = 0; i < data.Length && i < span.Length; i++)
                {
                    long ms = new DateTimeOffset(DateTime.SpecifyKind(data[i].Date, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
                    if (at.TryGetValue(ms, out int j) && j < values.Length && values[j] is double v) span[i] = v;
                }
            }
        }

        public void UpdateLast(string code, ReadOnlySpan<Ohlcv> data,
            Dictionary<string, object> parameters, IIndicatorResultBuffer buffer)
            => Calculate(code, data, parameters, buffer);

        public int GetStabilityWindow(string code, Dictionary<string, object> parameters) => 0;

        public string GetDetailFact(string code, ReadOnlySpan<Ohlcv> data,
            IReadOnlyDictionary<string, double[]> calculatedResults, int index, Dictionary<string, object> parameters)
            => "Values worked out in the owner's own app, shown as they sent them.";
    }
}
