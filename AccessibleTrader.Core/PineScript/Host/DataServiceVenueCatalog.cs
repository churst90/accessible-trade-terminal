using AccessibleTrader.Core.Services;

namespace AccessibleTrader.Core.PineScript.Host;

/// <summary>
/// The terminal's venues for <see cref="PineSymbolResolver"/>: those that give bars in a market and are
/// set up (a venue with public data and no key, such as Binance or MEXC, counts). Symbol lists come
/// from <see cref="IDataService.LoadSymbolsAsync"/>, which keeps them for a day.
/// </summary>
public sealed class DataServiceVenueCatalog : IPineVenueCatalog
{
    private readonly IDataService _data;

    public DataServiceVenueCatalog(IDataService data) => _data = data;

    public async Task<IReadOnlyList<string>> ConnectedVenuesAsync(string category, CancellationToken ct = default)
    {
        var venues = await _data.LoadProvidersByMarketTypeAsync(category).ConfigureAwait(false);
        return venues.Where(_data.IsProviderConfigured).ToList();
    }

    public async Task<IReadOnlyList<string>> SubTypesAsync(string venue, string category, CancellationToken ct = default) =>
        await _data.GetSupportedSubTypesAsync(venue, category).ConfigureAwait(false);

    public async Task<IReadOnlyList<string>> SymbolsAsync(string venue, string market, CancellationToken ct = default) =>
        await _data.LoadSymbolsAsync(market, venue).ConfigureAwait(false);
}
