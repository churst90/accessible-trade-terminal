using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Charts;
using AccessibleTrader.Sdk.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AccessibleTrader.Core.Services.Sharing
{
    /// <summary>
    /// <b>What crosses between two people's charts: a tab's saved form, as text, checked.</b>
    ///
    /// <para>A shared chart and a remote assistance session both carry one thing from one browser
    /// session to another: the <see cref="TabConfiguration"/> the workspace file already saves (the
    /// chart, chart type, scale, upside down or not, indicators, drawings, pane heights). Never an
    /// action, an order, a key or a setting. It travels as the workspace file's own JSON, so the two
    /// sessions never share an object, and every copy that arrives is read through
    /// <see cref="TryRead"/>, which is also what the server's hub checks before passing it on.</para>
    ///
    /// <para><b>What the reader refuses or cleans.</b> Text over <see cref="MaxBytes"/>; nesting
    /// deeper than <see cref="MaxDepth"/>; more than <see cref="MaxSeries"/> series or
    /// <see cref="MaxList"/> items in any list; control and direction-override characters in any
    /// text (a name cannot hide or reverse what is read aloud); text over <see cref="MaxText"/>
    /// characters; a colour that is not <c>#hex</c> or a plain colour name; numbers that are not
    /// finite; unknown chart types, scales and drawing types; series without a usable id, or with a
    /// repeated one.</para>
    ///
    /// <para><b>Which series cross</b> is an allow-list, <see cref="Crosses"/>: the chart's own
    /// series (candles, price, volume, heatmap, the profiles), drawings, and indicators built into
    /// the app. A Pine script, a C# script, a plugin's indicator and the person's own data never
    /// cross: the other side could not run them, and the script itself is the person's own.</para>
    ///
    /// <para><b>Zoom and scroll stay with each person</b> (they are View keys,
    /// <see cref="LinkedTabCommands"/>), so <see cref="Differences"/> and the apply ignore them.</para>
    /// </summary>
    public static class LinkedTabForm
    {
        /// <summary>The largest form accepted, in UTF-8 bytes.</summary>
        public const int MaxBytes = 256 * 1024;

        /// <summary>The deepest nesting accepted.</summary>
        public const int MaxDepth = 16;

        /// <summary>The most series a form may carry.</summary>
        public const int MaxSeries = 64;

        /// <summary>The most items in any other list or map in the form.</summary>
        public const int MaxList = 64;

        /// <summary>The longest text field, in characters.</summary>
        public const int MaxText = 500;

        /// <summary>The longest symbol, provider, timeframe, market, pane or series id.</summary>
        public const int MaxKey = 64;
        /// <summary>A symbol is longer than other keys: a chart opened from a desktop share holds a key after its name.</summary>
        public const int MaxSymbol = 128;

        private static readonly Regex Colour = new(
            "^(#([0-9a-fA-F]{3}|[0-9a-fA-F]{4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})|[A-Za-z]{1,30})?$",
            RegexOptions.CultureInvariant);

        private static readonly Regex SeriesId = new("^[A-Za-z0-9._:-]{1,64}$", RegexOptions.CultureInvariant);

        // ── Writing ─────────────────────────────────────────────────────────────────────

        /// <summary>The front tab's form, with only the series that cross, as JSON.</summary>
        public static string Capture(WorkspaceState state, Func<string, bool> isBuiltIn) =>
            Write(KeepCrossing(WorkspaceLibraryService.CreateTabConfig(state), isBuiltIn, out _));

        /// <summary>
        /// The front tab's form as a copy of its own: the saved form holds the chart's live series
        /// settings, which go on changing, so a form kept to compare against must not share them.
        /// </summary>
        public static TabConfiguration Snapshot(WorkspaceState state, Func<string, bool> isBuiltIn) =>
            JsonConvert.DeserializeObject<TabConfiguration>(Capture(state, isBuiltIn)) ?? new TabConfiguration();

        /// <summary>A form as the text that crosses.</summary>
        public static string Write(TabConfiguration form) => JsonConvert.SerializeObject(form, Formatting.None);

        // ── Reading ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Reads and cleans a form that came from someone else. False, with the reason, when it
        /// cannot be a chart at all; a form that is only partly bad is cleaned and accepted.
        /// </summary>
        public static bool TryRead(string? json, out TabConfiguration form, out string? why)
        {
            form = new TabConfiguration();
            why = null;
            if (string.IsNullOrWhiteSpace(json)) { why = "The chart was empty."; return false; }
            if (Encoding.UTF8.GetByteCount(json) > MaxBytes) { why = "The chart was too large."; return false; }

            JToken root;
            try
            {
                using var text = new StringReader(json);
                using var reader = new JsonTextReader(text)
                {
                    MaxDepth = MaxDepth,
                    // Strings stay strings until they are cleaned; dates are read after.
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Double,
                };
                root = JToken.ReadFrom(reader);
                if (reader.Read()) { why = "The chart was not readable."; return false; }
            }
            catch (JsonException)
            {
                why = "The chart was not readable.";
                return false;
            }
            if (root is not JObject obj) { why = "The chart was not readable."; return false; }

            Clean(obj, propertyName: null);

            try
            {
                var serializer = JsonSerializer.Create(new JsonSerializerSettings
                {
                    TypeNameHandling = TypeNameHandling.None,
                    MaxDepth = MaxDepth,
                    MissingMemberHandling = MissingMemberHandling.Ignore,
                    // A field of the wrong kind is dropped, not the whole chart.
                    Error = (_, e) => e.ErrorContext.Handled = true,
                });
                form = obj.ToObject<TabConfiguration>(serializer) ?? new TabConfiguration();
            }
            catch (JsonException)
            {
                why = "The chart was not readable.";
                return false;
            }

            // A share id that came from someone else would tie a tab to their share; drop it.
            form.SharedChartId = null;
            if (!Check(form, out why)) return false;
            return true;
        }

        /// <summary>Plain text: no control or direction-override characters, at most
        /// <paramref name="max"/> characters, trimmed.</summary>
        public static string Plain(string? text, int max = MaxText)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder(Math.Min(text.Length, max));
            foreach (char c in text)
            {
                if (sb.Length >= max) break;
                if (IsDirectionControl(c)) continue;
                sb.Append(char.IsControl(c) ? ' ' : c);
            }
            return sb.ToString().Trim();
        }

        private static bool IsDirectionControl(char c) =>
            c is '؜' or '‎' or '‏'
            || c is >= '‪' and <= '‮'
            || c is >= '⁦' and <= '⁩';

        private static bool IsColourField(string? name) =>
            name != null
            && (name.EndsWith("Hex", StringComparison.OrdinalIgnoreCase)
                || name.Contains("ColorHex", StringComparison.OrdinalIgnoreCase));

        private static void Clean(JToken token, string? propertyName)
        {
            switch (token)
            {
                case JObject o:
                    {
                        var props = o.Properties().ToList();
                        for (int i = 0; i < props.Count; i++)
                        {
                            var p = props[i];
                            // A map (Parameters, PaneHeightRatios) is an object with many keys.
                            if (i >= MaxList * 4 || p.Name.Length > MaxKey || Plain(p.Name, MaxKey) != p.Name)
                            {
                                p.Remove();
                                continue;
                            }
                            if (p.Value is JValue v && !Keep(v, p.Name))
                            {
                                p.Remove();
                                continue;
                            }
                            Clean(p.Value, p.Name);
                        }
                        break;
                    }
                case JArray a:
                    {
                        int cap = string.Equals(propertyName, nameof(TabConfiguration.Series), StringComparison.Ordinal)
                            ? MaxSeries : MaxList;
                        while (a.Count > cap) a.RemoveAt(a.Count - 1);
                        for (int i = a.Count - 1; i >= 0; i--)
                        {
                            if (a[i] is JValue v && !Keep(v, propertyName)) { a.RemoveAt(i); continue; }
                            Clean(a[i], propertyName);
                        }
                        break;
                    }
                case JValue { Type: JTokenType.String } s:
                    s.Value = Plain((string?)s.Value);
                    break;
            }
        }

        /// <summary>False drops the value: a colour that is not a colour, a number that is not finite.</summary>
        private static bool Keep(JValue v, string? propertyName)
        {
            if (v.Type == JTokenType.Float && v.Value is double d && !double.IsFinite(d)) return false;
            // The writer spells a number that is not finite as text, and the reader turns it back.
            if (v.Type == JTokenType.String && (string?)v.Value is "NaN" or "Infinity" or "-Infinity" or "+Infinity")
                return false;
            if (v.Type == JTokenType.String && IsColourField(propertyName)
                && !Colour.IsMatch(Plain((string?)v.Value))) return false;
            return true;
        }

        /// <summary>What a clean read still has to be: a chart, known kinds, usable unique ids.</summary>
        private static bool Check(TabConfiguration form, out string? why)
        {
            why = null;
            form.Market = Plain(form.Market, MaxKey);
            form.Provider = Plain(form.Provider, MaxKey);
            form.Symbol = Plain(form.Symbol, MaxSymbol);
            form.Timeframe = Plain(form.Timeframe, MaxKey);
            if (form.Symbol.Length == 0 || form.Provider.Length == 0 || form.Timeframe.Length == 0)
            {
                why = "The chart had no symbol.";
                return false;
            }

            if (!Enum.IsDefined(form.ChartStyle)) form.ChartStyle = PriceChartStyle.Candles;
            if (!Enum.IsDefined(form.ScaleMode)) form.ScaleMode = PriceScaleMode.Regular;
            form.Renko ??= new();
            if (!double.IsFinite(form.BrickBoxSize) || form.BrickBoxSize < 0) form.BrickBoxSize = 0;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            form.Series = (form.Series ?? new())
                .Where(s => s != null
                            && SeriesId.IsMatch(s.Id ?? "")
                            && seen.Add(s.Id!)
                            && (s.Drawing == null || Enum.IsDefined(s.Drawing.Type))
                            // A drawing has no indicator; anything else must name one.
                            && (s.Drawing is { Type: not DrawingType.None } || !string.IsNullOrEmpty(s.IndicatorCode)))
                .ToList();
            foreach (var s in form.Series)
            {
                s.IndicatorCode ??= "";
                s.Pane = Plain(s.Pane, MaxKey);
                if (s.Pane.Length == 0) s.Pane = "Main";
                s.Parameters ??= new();
                s.StringParameters ??= new();
            }

            form.PaneHeightRatios = (form.PaneHeightRatios ?? new())
                .Where(kv => float.IsFinite(kv.Value) && kv.Value > 0f && kv.Value <= 1f)
                .ToDictionary(kv => kv.Key, kv => kv.Value);
            return true;
        }

        // ── Which series cross ──────────────────────────────────────────────────────────

        /// <summary>
        /// Whether a series may cross: the chart's own series, a drawing, or an indicator built into
        /// the app (<paramref name="isBuiltIn"/>, the receiver's own indicator list). Everything
        /// else (Pine, C# scripts, plugins, the person's own data) stays home.
        /// </summary>
        public static bool Crosses(SeriesConfig s, Func<string, bool> isBuiltIn)
        {
            if (s.Drawing is { Type: not DrawingType.None }) return true;
            if (SeriesManagementService.IsCoreCode(s.IndicatorCode)) return true;
            if (s.Id is CoreSeriesIds.VolumeProfile or CoreSeriesIds.MarketProfile) return true;
            if (s.IndicatorCode.StartsWith(PineScript.Host.PineIndicatorProvider.CodePrefix, StringComparison.OrdinalIgnoreCase)) return false;
            if (s.IndicatorCode.StartsWith("MYDATA_", StringComparison.OrdinalIgnoreCase)) return false;
            return isBuiltIn(s.IndicatorCode);
        }

        /// <summary>The form with only the series that cross; <paramref name="leftOut"/> names the rest.</summary>
        public static TabConfiguration KeepCrossing(TabConfiguration form, Func<string, bool> isBuiltIn, out IReadOnlyList<string> leftOut)
        {
            var kept = new List<SeriesConfig>();
            var dropped = new List<string>();
            foreach (var s in form.Series ?? new())
            {
                if (Crosses(s, isBuiltIn)) kept.Add(s);
                else dropped.Add(SeriesName(s));
            }
            form.Series = kept;
            leftOut = dropped;
            // Which share the tab sends to is the owner's own business; it never crosses.
            form.SharedChartId = null;
            return form;
        }

        // ── What changed, in words ──────────────────────────────────────────────────────

        /// <summary>
        /// What changed from <paramref name="before"/> to <paramref name="after"/>, one phrase each,
        /// in the order a listener needs them: the chart, its type and scale, then the series.
        /// Zoom and scroll are not changes (each person keeps their own).
        /// </summary>
        public static IReadOnlyList<string> Differences(TabConfiguration before, TabConfiguration after)
        {
            var d = new List<string>();
            bool chartChanged = !string.Equals(before.Symbol, after.Symbol, StringComparison.OrdinalIgnoreCase)
                                || !string.Equals(before.Provider, after.Provider, StringComparison.OrdinalIgnoreCase);
            if (chartChanged)
                d.Add($"opened {Workspace.TabLabel.SymbolOnProvider(new ChartIdentity { Provider = after.Provider, Symbol = after.Symbol })}, {ChartLayoutDescriber.SpokenTimeframe(after.Timeframe)}");
            else if (!string.Equals(before.Timeframe, after.Timeframe, StringComparison.Ordinal))
                d.Add($"changed the timeframe to {ChartLayoutDescriber.SpokenTimeframe(after.Timeframe)}");

            if (before.ChartStyle != after.ChartStyle || before.IsHeikinAshi != after.IsHeikinAshi)
                d.Add($"changed the chart type to {PriceSeriesShape.NameFor(after.ChartStyle, after.IsHeikinAshi)}");
            else if (!Equals(before.Renko, after.Renko) || before.BrickBoxSize != after.BrickBoxSize)
                d.Add("changed the brick settings");

            if (before.ScaleMode != after.ScaleMode || before.IsLogScale != after.IsLogScale)
                d.Add($"changed the scale to {ScaleWords(after)}");
            if (before.IsPriceInverted != after.IsPriceInverted)
                d.Add(after.IsPriceInverted ? "turned the price upside down" : "turned the price the right way up");

            var was = (before.Series ?? new()).GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.First());
            var now = (after.Series ?? new()).GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.First());
            foreach (var s in after.Series ?? new())
            {
                if (!was.TryGetValue(s.Id, out var old)) d.Add($"added {SeriesName(s)}");
                else if (!SameSeries(old, s)) d.Add(Changed(old, s));
            }
            foreach (var s in before.Series ?? new())
                if (!now.ContainsKey(s.Id)) d.Add($"removed {SeriesName(s)}");

            if (!SamePanes(before.PaneHeightRatios, after.PaneHeightRatios) && d.Count == 0)
                d.Add("resized the panes");
            return d;
        }

        /// <summary>The owner as a listener hears them: their name, or "Someone" when the share has none or
        /// the name is only the guest placeholder ("Guest's app is offline" would read as a person's name).</summary>
        public static string Who(string? named)
        {
            string plain = named ?? "";
            int at = plain.LastIndexOf(" (…", StringComparison.Ordinal);
            if (at > 0 && plain.EndsWith(')')) plain = plain[..at];
            plain = Plain(plain, 30);
            return plain.Length == 0 || string.Equals(plain, "Guest", StringComparison.OrdinalIgnoreCase) ? "Someone" : plain;
        }

        /// <summary>
        /// One sentence for a listener: "Cody added RSI 14 and changed the timeframe to 4 hours."
        /// More than three changes are counted, not listed; the update log has them all.
        /// </summary>
        public static string? Sentence(string? who, IReadOnlyList<string> differences)
        {
            if (differences.Count == 0) return null;
            string name = string.IsNullOrWhiteSpace(who) ? "Someone" : Plain(who, 30);
            if (differences.Count > 3)
                return $"{name} made {differences.Count} changes. The update log has them all.";
            string joined = differences.Count switch
            {
                1 => differences[0],
                2 => $"{differences[0]} and {differences[1]}",
                _ => $"{differences[0]}, {differences[1]} and {differences[2]}",
            };
            return $"{name} {joined}.";
        }

        /// <summary>Whether two saved series are the same, field for field.</summary>
        public static bool SameSeries(SeriesConfig a, SeriesConfig b) =>
            string.Equals(JsonConvert.SerializeObject(a), JsonConvert.SerializeObject(b), StringComparison.Ordinal);

        private static string Changed(SeriesConfig old, SeriesConfig now)
        {
            if (now.Drawing is { Type: not DrawingType.None } && old.Drawing is { } od
                && !string.Equals(JsonConvert.SerializeObject(od), JsonConvert.SerializeObject(now.Drawing), StringComparison.Ordinal))
                return $"moved {SeriesName(now)}";
            string was = SeriesName(old), name = SeriesName(now);
            return string.Equals(was, name, StringComparison.Ordinal) ? $"changed {name}" : $"changed {was} to {name}";
        }

        private static string SeriesName(SeriesConfig s)
        {
            // A drawing by the name the app says everywhere else ("Trend line 2"), not its kind.
            if (s.Drawing is { Type: not DrawingType.None })
                return Plain(DrawingSpeech.SpokenSeriesName(
                    new ChartSeries(s, new SeriesDataBuffer { SeriesId = s.Id }) { Drawing = s.Drawing }), 60);
            string n = Plain(!string.IsNullOrWhiteSpace(s.FriendlyName) ? s.FriendlyName : s.Name, 60);
            return n.Length > 0 ? n : Plain(s.IndicatorCode, 60);
        }

        private static string ScaleWords(TabConfiguration t) =>
            t.IsLogScale ? "logarithmic"
            : t.ScaleMode switch
            {
                PriceScaleMode.Percent => "percent",
                PriceScaleMode.IndexedTo100 => "indexed to 100",
                _ => "regular",
            };

        private static bool SamePanes(Dictionary<string, float>? a, Dictionary<string, float>? b)
        {
            a ??= new();
            b ??= new();
            return a.Count == b.Count
                   && a.All(kv => b.TryGetValue(kv.Key, out var v) && Math.Abs(v - kv.Value) < 0.001f);
        }
    }
}
