using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Core.Services;

namespace AccessibleTrader.Core.Services.Indicators
{
    /// <summary>
    /// Finds the metadata of an indicator by its code: the listed indicators, and for a code that is
    /// never listed (a desktop share's series, whose code holds a viewer's private key) the
    /// service's own by-code answer. Lets a restore or a Properties dialog look up a shared series
    /// without the list ever holding one.
    /// </summary>
    public sealed class IndicatorMetadataLookup
    {
        private readonly List<IndicatorMetadata> _listed;
        private readonly Func<string, IndicatorMetadata?>? _byCode;

        /// <summary>The listed indicators of a service, and its by-code answer for an unlisted one.</summary>
        public static IndicatorMetadataLookup Of(IIndicatorService service)
            => new(service.GetAvailableIndicators(), service.GetMetadata);

        public IndicatorMetadataLookup(List<IndicatorMetadata> listed, Func<string, IndicatorMetadata?>? byCode = null)
        {
            _listed = listed;
            _byCode = byCode;
        }

        public static implicit operator IndicatorMetadataLookup(List<IndicatorMetadata> listed) => new(listed);

        public IndicatorMetadata? Find(string? code)
        {
            if (string.IsNullOrEmpty(code)) return null;
            return _listed.FirstOrDefault(m => m.Code.Equals(code, StringComparison.OrdinalIgnoreCase))
                ?? _byCode?.Invoke(code);
        }
    }
}
