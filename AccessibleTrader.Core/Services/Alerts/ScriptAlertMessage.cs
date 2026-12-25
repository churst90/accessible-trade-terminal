using System.Globalization;
using System.Text.RegularExpressions;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.Services.Alerts
{
    /// <summary>
    /// Fills TradingView's alert placeholders in a Pine <c>alertcondition</c>'s message from the
    /// bar the alert fired on: <c>{{close}}</c>, <c>{{open}}</c>, <c>{{high}}</c>, <c>{{low}}</c>,
    /// <c>{{volume}}</c>, <c>{{time}}</c> (the bar's open, UTC), <c>{{timenow}}</c>,
    /// <c>{{ticker}}</c>, <c>{{exchange}}</c>, <c>{{interval}}</c>, <c>{{plot_0}}</c> and on, and
    /// <c>{{plot("title")}}</c>.
    ///
    /// <para>Numbers are raw, invariant decimals ("64250.5", "0.00001234"), because the
    /// same text goes to a webhook a program reads. A placeholder this does not know is left as it
    /// is, so a message never loses words. <c>{{ticker}}</c> is the symbol as this app names it
    /// ("BTC/USDT", where TradingView says "BTCUSDT") and <c>{{exchange}}</c> is the data
    /// provider. <c>{{plot_N}}</c> counts the script's <c>plot()</c> lines from 0 in the order
    /// the script draws them; whether TradingView also counts shapes and other outputs is
    /// UNVERIFIED.</para>
    /// </summary>
    public static class ScriptAlertMessage
    {
        private static readonly Regex Placeholder = new(
            @"\{\{\s*(?:plot\(\s*""(?<title>[^""]*)""\s*\)|(?<name>[A-Za-z_][A-Za-z0-9_]*))\s*\}\}",
            RegexOptions.CultureInvariant | RegexOptions.Compiled);

        /// <summary>
        /// <paramref name="template"/> with its placeholders filled from bar <paramref name="index"/>
        /// of <paramref name="state"/>'s chart and of <paramref name="series"/> (the script that
        /// raised the alert).
        /// </summary>
        public static string Fill(string template, WorkspaceState state, ChartSeries? series, int index, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(template) || !template.Contains("{{", StringComparison.Ordinal)) return template;
            var data = state.Data;
            bool haveBar = data != null && index >= 0 && index < data.Count;
            var bar = haveBar ? data![index] : default;
            var plots = series == null ? null : Plots(series);

            return Placeholder.Replace(template, m =>
            {
                if (m.Groups["title"].Success)
                {
                    string wanted = PineSpeech.TidyText(m.Groups["title"].Value);
                    var comp = plots?.FirstOrDefault(c =>
                        string.Equals(c.PineTitle, wanted, StringComparison.OrdinalIgnoreCase));
                    return comp == null ? m.Value : Value(series!, comp, index);
                }

                string name = m.Groups["name"].Value;
                if (name.StartsWith("plot_", StringComparison.Ordinal))
                {
                    if (plots == null
                        || !int.TryParse(name.AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out int n)
                        || n >= plots.Count) return m.Value;
                    return Value(series!, plots[n], index);
                }

                switch (name)
                {
                    case "ticker": return string.IsNullOrWhiteSpace(state.Identity.Symbol) ? m.Value : state.Identity.Symbol;
                    case "exchange": return string.IsNullOrWhiteSpace(state.Identity.Provider) ? m.Value : state.Identity.Provider;
                    case "interval":
                        return PineIndicatorProvider.TimeframePeriod(state.Identity.Timeframe) is { } tf
                            ? tf.Period : m.Value;
                    case "timenow": return Time(nowUtc);
                }
                if (!haveBar) return m.Value;
                return name switch
                {
                    "close" => Number(bar.Close),
                    "open" => Number(bar.Open),
                    "high" => Number(bar.High),
                    "low" => Number(bar.Low),
                    "volume" => Number(bar.Volume),
                    "time" => Time(bar.Date),
                    _ => m.Value,
                };
            });
        }

        // The script's plot() lines, included or left out, in the order the script made them
        // (component names are "p" + the output's index).
        private static List<ComponentConfig> Plots(ChartSeries series) =>
            Core.Services.ComponentInclusion.Computed(series.Config)
                .Where(c => c.PineKind == "plot")
                .OrderBy(c => c.Name.Length > 1 && c.Name[0] == 'p'
                    && int.TryParse(c.Name.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int i) ? i : int.MaxValue)
                .ToList();

        private static string Value(ChartSeries series, ComponentConfig comp, int index)
        {
            var values = series.GetComponentData(comp.Name);
            return index >= 0 && index < values.Length ? Number(values[index]) : Number(double.NaN);
        }

        // Plain decimals, never "1.234E-05": a sub-cent coin's price is said and read as digits.
        private static string Number(double v) =>
            double.IsNaN(v) ? "NaN" : v.ToString("0.###############", CultureInfo.InvariantCulture);

        private static string Time(DateTime t) =>
            (t.Kind == DateTimeKind.Local ? t.ToUniversalTime() : t).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    }
}
