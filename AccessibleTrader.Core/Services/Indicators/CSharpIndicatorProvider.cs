using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.Services.Indicators;

/// <summary>Describes one saved C# indicator to the catalog, the Add Indicator dialog and the
/// series rebuild path, while the indicator itself computes through <see cref="ICustomIndicator"/>.</summary>
public sealed class CSharpIndicatorProvider : IIndicatorProvider
{
    private readonly ICustomIndicator? _indicator;
    private readonly List<IndicatorMetadata> _metadata = new();

    public CSharpIndicatorProvider() { }

    public CSharpIndicatorProvider(ICustomIndicator indicator)
    {
        _indicator = indicator;
        string[] names = indicator.ComponentNames ?? Array.Empty<string>();
        ComponentDisplayType[] types = indicator.DisplayTypes ?? Array.Empty<ComponentDisplayType>();
        var components = new List<IndicatorComponentMetadata>();
        for (int i = 0; i < names.Length; i++)
        {
            string name = names[i];
            components.Add(new IndicatorComponentMetadata
            {
                Name = name,
                DisplayName = name,
                DisplayType = i < types.Length
                    ? types[i]
                    : ComponentDisplayType.Line,
            });
        }
        var parameters = (indicator.DefaultParameters ?? new Dictionary<string, double>())
            .Select(kv => new IndicatorParameterMetadata
            {
                Name = kv.Key,
                DisplayName = kv.Key,
                DefaultValue = kv.Value,
                DataType = typeof(double),
            }).ToList();
        _metadata.Add(new IndicatorMetadata
        {
            Name = indicator.DisplayName ?? "",
            Code = indicator.Id ?? "",
            Category = "Custom",
            Description = "",
            Components = components,
            Parameters = parameters,
        });
    }

    public string Name => _indicator?.DisplayName ?? "";

    public List<IndicatorMetadata> GetIndicators() => _metadata.ToList();

    public void Calculate(string code, ReadOnlySpan<Ohlcv> data,
        Dictionary<string, object> parameters, IIndicatorResultBuffer buffer)
    {
        if (_indicator is null) return;
        var p = parameters.ToDictionary(
            kv => kv.Key,
            kv => kv.Value is double d ? d : double.TryParse(kv.Value?.ToString(), out double pv) ? pv : 0.0);
        var arrays = _indicator.Calculate(data, p);
        string[] names = _indicator.ComponentNames ?? Array.Empty<string>();
        for (int i = 0; i < names.Length && i < arrays.Length; i++)
        {
            var target = buffer.GetComponentSpan(names[i]);
            arrays[i].AsSpan(0, Math.Min(arrays[i].Length, target.Length)).CopyTo(target);
        }
    }

    public void UpdateLast(string code, ReadOnlySpan<Ohlcv> data,
        Dictionary<string, object> parameters, IIndicatorResultBuffer buffer) =>
        Calculate(code, data, parameters, buffer);

    public int GetStabilityWindow(string code, Dictionary<string, object> parameters) => 0;

    public string GetDetailFact(string code, ReadOnlySpan<Ohlcv> data,
        IReadOnlyDictionary<string, double[]> calculatedResults, int index,
        Dictionary<string, object> parameters) => "";
}
