using AccessibleTrader.Core.Services.MyData;
using AccessibleTrader.Sdk.Enums;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;

namespace AccessibleTrader.Core.Services.Sharing.Feed
{
    /// <summary>
    /// "Shared chart": the data behind a chart opened from a desktop share. The symbol is a key this page was
    /// given for the share and the bars are the owner's own, read from the feed store. It has no symbol list (a share
    /// is reached by its link and by nothing else), no live stream and no history to fetch; the
    /// website's relay follower keeps the bars current.
    /// </summary>
    public sealed class SharedFeedProvider : BaseMarketDataProvider, IBuiltInDataProvider
    {
        public const string ProviderName = "Shared chart";
        private static readonly string[] Common =
            { "1m", "3m", "5m", "15m", "30m", "1h", "2h", "4h", "6h", "8h", "12h", "1d", "3d", "1w", "1M", "1y" };

        private readonly ISharedFeedStore _store;

        public SharedFeedProvider(ISharedFeedStore store) => _store = store;

        public override string Name => ProviderName;
        public override string Description => "A chart shared from the desktop app.";
        public override List<MarketType> SupportedMarkets => new() { MarketType.MyData };
        public override bool SupportsSymbolSearch => false;
        public override bool RequiresApiKey => false;
        public override bool IsConfigured => true;
        public override bool SupportsLiveUpdates => false;
        public override ProviderEnvironment Environment => ProviderEnvironment.HistoricalOnly;
        public override int MaxBarsPerRequest => AccessibleTrader.Sharing.Contracts.ShareWords.MaxBars;
        public override ProviderDataShape DataShape => ProviderDataShape.Ohlcv;
        public override bool SymbolsAreUrlBound => false;

        /// <summary>The ordinary spacings and whatever spacing a followed share uses, so the chart's
        /// own timeframe is never resampled into another.</summary>
        public override List<string> NativelySupportedTimeframes =>
            Common.Concat(_store.All().Select(e => e.Document.Instrument?.Timeframe ?? ""))
                .Where(t => t.Length > 0).Distinct(StringComparer.Ordinal).ToList();

        public override string GetSymbolDisplayName(string symbol) =>
            string.IsNullOrWhiteSpace(symbol) ? SharedFeedStore.DefaultAlias : SharedFeedStore.Shown(symbol);

        public override void Configure(Dictionary<string, string> config) { }
        public override Task EnsureConnectedAsync()
        {
            _connectionStateStream.OnNext(ConnectionState.Connected);
            return Task.CompletedTask;
        }
        public override Task SetSubscriptionAsync(string market, string symbol, string timeframe) => EnsureConnectedAsync();
        public override Task DisconnectAsync()
        {
            _connectionStateStream.OnNext(ConnectionState.Disconnected);
            return Task.CompletedTask;
        }

        /// <summary>Always empty: a share's id is a secret that its link carries, so it is never listed.</summary>
        public override Task<List<string>> GetAvailableSymbolsAsync(MarketType market, string subType = "Spot")
            => Task.FromResult(new List<string>());

        public override Task<List<string>> GetSupportedSubTypesAsync(MarketType market)
            => Task.FromResult(new List<string> { "Spot" });

        public override Task<List<string>> GetSupportedTimeframesAsync()
            => Task.FromResult(NativelySupportedTimeframes);

        public override Task<(List<Ohlcv> Ohlcv, List<(long Timestamp, double Volume)> Volume)>
            FetchOhlcvAsync(MarketDataRequest request)
        {
            var bars = _store.TryGet(request.Symbol, out var entry) ? BarsOf(entry.Document) : new List<Ohlcv>();
            if (request.Since is long since)
            {
                var d = DateTimeOffset.FromUnixTimeMilliseconds(since).UtcDateTime;
                bars = bars.Where(x => x.Date >= d).ToList();
            }
            if (request.Until is long until)
            {
                var d = DateTimeOffset.FromUnixTimeMilliseconds(until).UtcDateTime;
                bars = bars.Where(x => x.Date <= d).ToList();
            }
            if (request.Limit > 0 && bars.Count > request.Limit) bars = bars.TakeLast(request.Limit).ToList();
            var volume = bars.Select(x => (new DateTimeOffset(x.Date).ToUnixTimeMilliseconds(), x.Volume)).ToList();
            return Task.FromResult((bars, volume));
        }

        /// <summary>The owner's bars of a document, oldest first.</summary>
        public static List<Ohlcv> BarsOf(AccessibleTrader.Sharing.Contracts.ShareDocument doc)
        {
            var bars = new List<Ohlcv>();
            if (doc.Bars is { Time: { } t } b)
                for (int i = 0; i < t.Length; i++)
                    bars.Add(new Ohlcv(DateTimeOffset.FromUnixTimeMilliseconds(t[i]).UtcDateTime,
                        b.Open![i], b.High![i], b.Low![i], b.Close![i], b.Volume![i]));
            return bars;
        }

        public override Task<(List<OrderBookEntry> Bids, List<OrderBookEntry> Asks)>
            GetOrderBookAsync(string symbol, int limit = 10)
            => Task.FromResult((new List<OrderBookEntry>(), new List<OrderBookEntry>()));
    }
}
