using AccessibleTrader.Core.Models;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.Services.Sharing
{
    /// <summary>Where an indicator on a chart came from.</summary>
    public enum IndicatorOrigin { BuiltIn, Pine, CSharp, Plugin, MyData }

    /// <summary>
    /// What a person chooses to add to a share. Their own scripts draw values only, so custom
    /// indicators are on by default; their own imported data is private, so My Data is off.
    /// </summary>
    public sealed record ShareOptions
    {
        public bool IncludeCustomIndicators { get; init; } = true;
        public bool IncludeMyData { get; init; } = false;
    }

    public enum ShareReasonKind
    {
        NonHostedProvider, Pine, CSharp, Plugin, MyData, MyDataChart,
        LeftOutCustom, LeftOutMyData, LeftOutUnsupported,
    }

    /// <summary>
    /// One line for the share dialog. <see cref="NeedsConfirmation"/> is true for a warning the
    /// sharer must accept ("Share anyway"); false for a plain note about what was left out.
    /// </summary>
    public sealed record ShareReason(ShareReasonKind Kind, string Text, bool NeedsConfirmation, string? Spoken = null)
    {
        /// <summary>The line read aloud: the same sentence with at most three names.</summary>
        public string SpokenText => Spoken ?? Text;
    }

    /// <summary>What <see cref="ShareCheck.Evaluate"/> decided for one tab.</summary>
    public sealed class ShareCheckResult
    {
        public IReadOnlyList<ShareReason> Reasons { get; init; } = [];
        /// <summary>The series ids that go in the share, in chart order (drawings included).</summary>
        public IReadOnlyList<string> IncludedSeriesIds { get; init; } = [];
        /// <summary>Where each included indicator came from; drawings are not listed.</summary>
        public IReadOnlyDictionary<string, IndicatorOrigin> Origins { get; init; } = new Dictionary<string, IndicatorOrigin>();
        public bool WebsiteLoadable { get; init; }
        /// <summary>True when the chart cannot be shared with these options at all.</summary>
        public bool Blocked { get; init; }
        /// <summary>Any warning the sharer has to accept before sharing.</summary>
        public bool NeedsConfirmation => !Blocked && Reasons.Any(r => r.NeedsConfirmation);
    }

    /// <summary>
    /// <b>What a share of this tab would send, and what the sharer should be told first.</b>
    /// Pure: no reading of settings, no network. The caller supplies how to tell where an indicator
    /// came from (<see cref="Indicators.IIndicatorEngine.OriginOf"/>) and whether the website loads a
    /// provider itself. Warn first, then allow (Cody, 2026-12-31): none of the warnings stops a
    /// share; the dialog asks for "Share anyway".
    ///
    /// <para>The branches: prices from a provider the website cannot load (the sharer's own key or a
    /// paid feed); Pine, C# and plugin indicators (their values go, never the code); the sharer's
    /// own My Data, and a chart that is My Data itself. Custom indicators are on by default, My Data
    /// is off.</para>
    /// </summary>
    public static class ShareCheck
    {
        /// <summary>The provider name of the person's own imported datasets.</summary>
        public const string MyDataProvider = "My Data";

        private const int NamesShown = 5;
        private const int SpokenNames = 3;

        public static ShareCheckResult Evaluate(
            TabConfiguration tab,
            ShareOptions options,
            Func<string, IndicatorOrigin> originOf,
            Func<string, bool> isWebsiteLoadable,
            Func<string, string>? providerName = null)
        {
            string provider = providerName?.Invoke(tab.Provider) ?? tab.Provider;
            var reasons = new List<ShareReason>();
            bool myDataChart = string.Equals(tab.Provider, MyDataProvider, StringComparison.OrdinalIgnoreCase);
            bool loadable = !myDataChart && isWebsiteLoadable(tab.Provider);

            if (myDataChart)
            {
                if (!options.IncludeMyData)
                {
                    return new ShareCheckResult
                    {
                        Blocked = true,
                        Reasons = [new(ShareReasonKind.MyDataChart,
                            "This chart is your own imported data. Turn on Include My Data to share it.", false)],
                    };
                }
                reasons.Add(new(ShareReasonKind.MyDataChart,
                    "This chart is your own imported data. Everyone with the link sees it.", true));
            }
            else if (!loadable)
            {
                reasons.Add(new(ShareReasonKind.NonHostedProvider,
                    $"Prices come from {provider}, your own feed. Everyone with the link sees them. "
                    + $"Check that {provider} allows this.", true));
            }

            var included = new List<string>();
            var origins = new Dictionary<string, IndicatorOrigin>(StringComparer.OrdinalIgnoreCase);
            var pine = new List<string>();
            var csharp = new List<string>();
            var plugin = new List<string>();
            var myData = new List<string>();
            var leftCustom = new List<string>();
            var leftMyData = new List<string>();
            var leftOther = new List<string>();

            foreach (var s in tab.Series ?? [])
            {
                if (s.Drawing is { Type: not DrawingType.None }) { included.Add(s.Id); continue; }
                // The price, candles and volume are the bars themselves.
                if (s.Id is CoreSeriesIds.Candles or CoreSeriesIds.Price or CoreSeriesIds.Volume
                    || (s.IndicatorCode is "CANDLES" or "PRICE" or "VOLUME")) continue;
                if (s.Id is CoreSeriesIds.Heatmap or CoreSeriesIds.VolumeProfile or CoreSeriesIds.MarketProfile
                    || SeriesManagementService.IsCoreCode(s.IndicatorCode))
                {
                    leftOther.Add(NameOf(s));
                    continue;
                }

                var origin = originOf(s.IndicatorCode);
                switch (origin)
                {
                    case IndicatorOrigin.BuiltIn:
                        Include(s, origin);
                        break;
                    case IndicatorOrigin.MyData:
                        if (options.IncludeMyData) { Include(s, origin); myData.Add(NameOf(s)); }
                        else leftMyData.Add(NameOf(s));
                        break;
                    default:
                        if (!options.IncludeCustomIndicators) { leftCustom.Add(NameOf(s)); break; }
                        Include(s, origin);
                        (origin == IndicatorOrigin.Pine ? pine : origin == IndicatorOrigin.CSharp ? csharp : plugin).Add(NameOf(s));
                        break;
                }
            }

            void Include(SeriesConfig s, IndicatorOrigin origin)
            {
                included.Add(s.Id);
                origins[s.Id] = origin;
            }

            if (pine.Count > 0)
                reasons.Add(new(ShareReasonKind.Pine,
                    $"Your Pine scripts will be shared: {Names(pine)}. Only their values go, not the code.", true,
                    $"Your Pine scripts will be shared: {Names(pine, SpokenNames)}. Only their values go, not the code."));
            if (csharp.Count > 0)
                reasons.Add(new(ShareReasonKind.CSharp,
                    $"Your C# scripts will be shared: {Names(csharp)}. Only their values go, not the code.", true,
                    $"Your C# scripts will be shared: {Names(csharp, SpokenNames)}. Only their values go, not the code."));
            if (plugin.Count > 0)
                reasons.Add(new(ShareReasonKind.Plugin,
                    $"Plugins will be shared: {Names(plugin)}. Only their values go, not the plugins.", true,
                    $"Plugins will be shared: {Names(plugin, SpokenNames)}. Only their values go, not the plugins."));
            if (myData.Count > 0)
                reasons.Add(new(ShareReasonKind.MyData,
                    $"Your My Data will be shared: {Names(myData)}. Everyone with the link sees these numbers.", true,
                    $"Your My Data will be shared: {Names(myData, SpokenNames)}. Everyone with the link sees these numbers."));
            if (leftCustom.Count > 0)
                reasons.Add(new(ShareReasonKind.LeftOutCustom,
                    $"Left out, custom indicators are off: {Names(leftCustom)}.", false));
            if (leftMyData.Count > 0)
                reasons.Add(new(ShareReasonKind.LeftOutMyData,
                    $"Left out, My Data is off: {Names(leftMyData)}.", false));
            if (leftOther.Count > 0)
                reasons.Add(new(ShareReasonKind.LeftOutUnsupported,
                    $"Left out, not shareable yet: {Names(leftOther)}.", false));

            return new ShareCheckResult
            {
                Reasons = reasons,
                IncludedSeriesIds = included,
                Origins = origins,
                WebsiteLoadable = loadable,
            };
        }

        private static string NameOf(SeriesConfig s) =>
            !string.IsNullOrWhiteSpace(s.FriendlyName) ? s.FriendlyName
            : !string.IsNullOrWhiteSpace(s.Name) ? s.Name
            : s.IndicatorCode;

        private static string Names(List<string> names, int shown = NamesShown) =>
            names.Count <= shown
                ? string.Join(", ", names)
                : names.Count - shown == 1 && shown == NamesShown
                    ? string.Join(", ", names.Take(shown)) + " and 1 more"
                    : string.Join(", ", names.Take(shown)) + $" and {names.Count - shown} more";
    }
}
