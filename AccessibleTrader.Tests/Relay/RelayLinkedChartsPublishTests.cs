// The desktop's sharing panel against the real relay, in process: the last line against publishing a chart
// that is blocked, and the publish pump's pacing (a small update at most once a second, a snapshot when the
// chart's structure changed, and never more than the service allows in 10 seconds).
// Time is one fake clock shared by the panel, the client and the relay, so every pass is exact.

using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Audio;
using AccessibleTrader.Core.Services.GoBar;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Core.Services.Sharing;
using AccessibleTrader.Core.Services.Sharing.Relay;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Tests.Mocks;
using Microsoft.Extensions.Logging.Abstractions;

namespace AccessibleTrader.Tests.Relay;

public sealed class RelayLinkedChartsPublishTests : IDisposable
{
    private sealed class Account(RelayTestHost host) : IRelayAccount
    {
        public bool SignedIn { get; set; } = true;
        public string? DisplayName => "Cody";
        public Uri Site { get; } = new("https://accounts.example.test/");
        public Task<string?> GetAccessTokenAsync(CancellationToken ct) => Task.FromResult<string?>(host.Token());
        public List<string> Lines { get; } = new();
        public void Announce(string text) { lock (Lines) Lines.Add(text); }
        public IRelaySpeaker AttachSpeaker(Action<string> say) => new Speaker();
        public event Action? Changed { add { } remove { } }
        private sealed class Speaker : IRelaySpeaker { public void Claim() { } public void Dispose() { } }
    }

    /// <summary>The relay test host's clock, with timers that never fire: a test runs every pass itself.</summary>
    private sealed class StillClock(RelayTestHost.Clock inner) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => inner.Now;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => new Still();
        private sealed class Still : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;
            public void Dispose() { }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private readonly RelayTestHost _h = new();
    private readonly Account _account;
    private readonly WorkspaceStore _store;
    private readonly SeriesManagementService _series;
    private readonly IIndicatorService _indicators;
    private readonly RelayShareClient _client;
    private readonly RelayLinkedCharts _charts;
    private readonly List<WsPeer> _peers = new();
    private readonly List<DateTime> _dates = new();
    private readonly ConcurrentQueue<string> _frames = new();
    private int _ema = 5;

    public RelayLinkedChartsPublishTests()
    {
        _account = new Account(_h);
        var bus = new EventBus();
        _store = new WorkspaceStore(bus, new ViewportRangeCalculator(), new ViewportNavigationService(), new VolumeStateService());
        var styling = new StylingService(new ComponentRoleMapper(), new SonificationProfileProvider(), new PaneAssignmentService());
        var prefs = new MockIndicatorPreferencesService();
        var factory = new IndicatorModelFactory(styling, prefs);
        var library = new WorkspaceLibraryService(NullLogger<WorkspaceLibraryService>.Instance, new TempWorkspacePaths());
        var registry = new CustomIndicatorRegistry();
        var providers = new List<IIndicatorProvider> { new CoreIndicatorProvider(), new SkenderTrendProvider(), new SkenderBoundedOscillatorProvider() };
        _indicators = new IndicatorService(providers, NullLogger<IndicatorService>.Instance);
        var engine = new IndicatorEngine(_indicators, registry, providers);
        _series = new SeriesManagementService(_store, bus, factory, styling, library, registry, engine, prefs);
        var init = new WorkspaceInitializer(_series, _store, _indicators, undo: new ChartUndoStack());
        var applier = new LinkedTabApplier(_store, init, NSubstitute.Substitute.For<IMarketOrchestrator>(), engine, bus);
        var tabs = new WorkspaceLinkedTabSurface(_store, applier);

        var web = _h.Factory.Server.CreateWebSocketClient();
        _client = new RelayShareClient(_account, new Uri("ws://localhost/relay/v1/owner"),
            connect: (u, ct) => web.ConnectAsync(u, ct),
            delay: async (_, ct) => await Task.Delay(10, ct),
            time: _h.Time);
        _charts = new RelayLinkedCharts(_store, tabs, applier, engine, new DemoPolicy(HostMode.Full), _account, _client, bus, new StillClock(_h.Time));
    }

    public void Dispose()
    {
        foreach (var p in _peers) p.Dispose();
        _charts.Dispose();
        _client.Dispose();
        _h.Dispose();
    }

    private IndicatorMetadata Meta(string code) =>
        _indicators.GetAvailableIndicators().First(m => string.Equals(m.Code, code, StringComparison.OrdinalIgnoreCase));

    private void Chart(string provider)
    {
        _store.Dispatch(new SetIdentityAction(new ChartIdentity("Crypto", provider, "BTCUSDT", "1h")));
        _series.RegisterSeriesFromMetadata(Meta("CANDLES"));
        SetBars(0);
    }

    /// <summary>Thirty hourly bars; <paramref name="bump"/> moves the last bar only.</summary>
    private void SetBars(int bump)
    {
        var bars = new List<Ohlcv>();
        var t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        for (int i = 0; i < 30; i++)
            bars.Add(new Ohlcv(t0.AddHours(i), 100 + i, 110 + i, 95 + i, 105 + i + (i == 29 ? bump : 0), 1000));
        _store.Dispatch(new UpdateDataAction(new TimeSeriesBuffer<Ohlcv>(bars), IsInitialLoad: false));
    }

    private void AddIndicator() =>
        _series.RegisterSeriesFromMetadata(Meta("Ema"), new Dictionary<string, object> { ["lookbackPeriods"] = _ema++ });

    private void After(double seconds) => _h.Time.Now += TimeSpan.FromSeconds(seconds);

    private async Task Pass()
    {
        await _charts.PumpAsync();
        await Task.Delay(40);   // a pass started by the store's own change timer finishes first
        await _charts.PumpAsync();
    }

    /// <summary>Starts sharing, and attaches a viewer whose frames are counted from here on.</summary>
    private async Task<string> ShareAndWatch()
    {
        var why = await _charts.StartSharingAsync(new ShareOptions());
        Assert.True(why == null, why + " | " + string.Join(";", _account.Lines));
        Assert.True(_client.LiveIds.Count == 1, "live=" + _client.LiveIds.Count + " conn=" + _client.IsConnected + " lines=" + string.Join(";", _account.Lines));
        string id = _client.LiveIds.Single();
        var w = await _h.Follow(id);
        _peers.Add(w);
        var first = await w.Recv();
        Assert.Equal("snapshot", first!["type"]!.GetValue<string>());
        _ = Task.Run(async () =>
        {
            while (true)
            {
                var f = await w.Recv(60000);
                if (f == null) return;
                _frames.Enqueue(f["type"]!.GetValue<string>());
            }
        });
        return id;
    }

    private async Task<string[]> Frames()
    {
        await Task.Delay(250);
        return _frames.ToArray();
    }

    // ── The last line against a blocked chart ───────────────────────────────────

    [Fact]
    public async Task A_blocked_chart_is_refused_by_the_service_and_nothing_reaches_the_relay()
    {
        Chart("My Data");   // My Data with the option off
        string? why = await _charts.StartSharingAsync(new ShareOptions { IncludeMyData = false });

        Assert.Equal("This chart is your own imported data. Turn on Include My Data to share it.", why);
        Assert.Empty(_client.LiveIds);
        Assert.Contains(why, _account.Lines);   // said once, by the panel
        Assert.Single(_account.Lines, l => l == why);
        Assert.Empty(_h.Db.LiveOf("user-1"));   // no share exists at the relay
    }

    // ── The publish pump ────────────────────────────────────────────────────────

    [Fact]
    public async Task A_bars_only_change_sends_one_update_and_no_more_than_one_a_second()
    {
        Chart("Kraken");
        await ShareAndWatch();
        After(2);
        SetBars(1);
        await Pass();
        Assert.Equal(["update"], await Frames());

        After(0.3);
        SetBars(2);
        await Pass();
        Assert.Equal(["update"], await Frames());   // too soon: held back

        After(0.3);
        SetBars(3);
        await Pass();
        Assert.Equal(["update"], await Frames());   // still under a second since the update

        After(0.5);
        await Pass();
        Assert.Equal(["update", "update"], await Frames());   // the held change goes out, once

        await Pass();
        Assert.Equal(2, (await Frames()).Length);   // nothing changed: nothing sent
    }

    [Fact]
    public async Task A_structural_change_sends_a_snapshot_once_it_has_been_quiet()
    {
        Chart("Kraken");
        await ShareAndWatch();
        After(2);
        AddIndicator();
        await Pass();
        After(0.1);
        await Pass();
        Assert.Empty(await Frames());   // not yet quiet for 400 ms

        After(0.5);
        await Pass();
        Assert.Equal(["snapshot"], await Frames());
        await Pass();
        Assert.Single(await Frames());
    }

    [Fact]
    public async Task A_burst_of_changes_stays_under_the_service_limit_and_is_never_refused()
    {
        Chart("Kraken");
        await ShareAndWatch();
        int before = _client.ChangesInWindow;
        for (int i = 1; i <= 36; i++)   // nine seconds, so every send is still inside the client's ten second window
        {
            After(0.25);
            SetBars(i);
            if (i % 4 == 0) AddIndicator();
            await Pass();
        }
        var frames = await Frames();
        int sent = _client.ChangesInWindow - before;

        Assert.InRange(sent, 1, 29);
        Assert.Equal(sent, frames.Length);                    // every send was taken: the relay refused none
        Assert.InRange(frames.Count(f => f == "update"), 1, 10);   // nine seconds, one a second at most
        Assert.Contains("snapshot", frames);
        Assert.DoesNotContain("limit-rate", _h.Logs.Text);
    }
}
