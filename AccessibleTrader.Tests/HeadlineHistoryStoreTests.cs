using System.Text.Json;
using System.Text.Json.Serialization;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Analysis;
using AccessibleTrader.Core.Services.Charts;
using AccessibleTrader.Core.Services.Headlines;
using AccessibleTrader.Core.Services.MarketEvents;
using AccessibleTrader.Sdk.Enums;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AccessibleTrader.Tests;

public class HeadlineHistoryStoreTests
{
    private static readonly DateTime Now = new(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);

    private sealed class TempPaths : IPlatformPathService
    {
        public TempPaths(string root) { AppDataDirectory = root; CacheDirectory = root; }
        public string AppDataDirectory { get; }
        public string CacheDirectory { get; }
    }

    private sealed class ManualClock : TimeProvider
    {
        private readonly object _gate = new();
        private readonly List<ManualTimer> _timers = new();
        private DateTimeOffset _now;

        public ManualClock(DateTime now)
            => _now = new DateTimeOffset(DateTime.SpecifyKind(now, DateTimeKind.Utc));

        public override DateTimeOffset GetUtcNow() { lock (_gate) return _now; }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(this, callback, state);
            lock (_gate) _timers.Add(timer);
            timer.Change(dueTime, period);
            return timer;
        }

        private void Arm(ManualTimer timer, TimeSpan dueTime, TimeSpan period)
        {
            lock (_gate)
            {
                timer.Period = period;
                if (dueTime == Timeout.InfiniteTimeSpan)
                {
                    timer.Pending = false;
                    timer.DueAt = DateTimeOffset.MaxValue;
                }
                else
                {
                    timer.Pending = true;
                    timer.DueAt = _now + dueTime;
                }
            }
        }

        public void Advance(TimeSpan by)
        {
            lock (_gate) _now += by;
            while (true)
            {
                ManualTimer? due;
                lock (_gate)
                {
                    due = _timers.FirstOrDefault(t => t.Pending && t.DueAt <= _now);
                    if (due != null)
                    {
                        if (due.Period == Timeout.InfiniteTimeSpan) due.Pending = false;
                        else due.DueAt = _now + due.Period;
                    }
                }
                if (due == null) return;
                due.Invoke();
            }
        }

        private sealed class ManualTimer : ITimer
        {
            private readonly ManualClock _clock;
            private readonly TimerCallback _callback;
            private readonly object? _state;
            public bool Pending;
            public DateTimeOffset DueAt;
            public TimeSpan Period;

            public ManualTimer(ManualClock clock, TimerCallback callback, object? state)
            {
                _clock = clock;
                _callback = callback;
                _state = state;
            }

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                _clock.Arm(this, dueTime, period);
                return true;
            }

            public void Dispose()
            {
                lock (_clock._gate) Pending = false;
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }

            public void Invoke() => _callback(_state);
        }
    }

    private sealed class CountingSpeech : ISpeechFeedbackRouter
    {
        public int Speaks;
        public void Speak(string message, bool interrupt = true, SpeechChannel channel = SpeechChannel.Chart) => Speaks++;
        public void SpeakPoint(WorkspaceState state, WorkspaceState? previousState, ChartSeries series, Ohlcv point, string prefix = "") { }
        public void SpeakProfile(WorkspaceState state, WorkspaceState? previousState, ChartSeries series, int binIndex, string prefix = "") { }
        public void SpeakHeatmap(WorkspaceState state, WorkspaceState? previousState, ChartSeries series, int dataIndex, int binIndex, string prefix = "") { }
    }

    private sealed class CountingAudio : IAudioFeedbackRouter
    {
        public bool IsSonificationEnabled { get; set; } = true;
        public int Earcons;
        public void PlayEarcon(FeedbackType type, ErrorSeverity severity = ErrorSeverity.Medium) => Earcons++;
        public void Silence() { }
    }

    private static HeadlineHistoryStore Store(string dir, TimeProvider clock)
        => new(new TempPaths(dir), NullLogger<HeadlineHistoryStore>.Instance, clock);

    private static HeadlineRecord Rec(
        string key,
        DateTime at,
        string text = "Apple Reports Q4 Results.",
        string symbol = "AAPL",
        MarketEventImportance importance = MarketEventImportance.High,
        bool said = false)
        => new(key, symbol, at, text, "Yahoo", importance, said);

    private static void WriteRaw(string dir, params HeadlineRecord[] records)
    {
        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            Converters = { new JsonStringEnumConverter() },
        };
        File.WriteAllText(Path.Combine(dir, "headlines.json"),
            JsonSerializer.Serialize(new { Records = records }, options));
    }

    private static WorkspaceState State()
    {
        var bars = new List<Ohlcv>
        {
            new(Now.AddHours(-3), 99, 101, 98, 100, 1000),
            new(Now.AddHours(-2), 100, 102, 99, 101, 1000),
        };
        return WorkspaceState.Initial with
        {
            Identity = new ChartIdentity("Stock|Spot", "Alpaca", "AAPL", "1h"),
            Data = new TimeSeriesBuffer<Ohlcv>(bars),
            CurrentDataIndex = 1,
        };
    }

    [Fact]
    public void NewsAndFilingRecordsRoundTripIncludingSaidAndImportance()
    {
        var dir = TestTemp.NewDir("att-headlines-roundtrip-");
        var clock = new ManualClock(Now);
        var history = new HeadlineHistory(headlineStore: Store(dir, clock));
        var targets = new[] { new NewsTarget("AAPL", false) };
        var story = new NewsStory(1, "Apple Reports Q4 Results", "", "Yahoo",
            Now.AddHours(-2), Now.AddHours(-2), new[] { "AAPL" }, "https://x", NewsStory.FinnhubWire);
        history.Add(story, targets, MarketEventImportance.High);
        history.Add("AAPL", new EdgarFiling("AAPL", "Apple Inc.", "8-K", new[] { "2.02" },
            Now.AddHours(-1), "0000320193-26-000071", "https://x"));
        history.Add(Rec("finnhub|2", Now.AddMinutes(-30), "Apple Opens A Store.", importance: MarketEventImportance.Medium));
        history.MarkSaid("finnhub|1");

        var expected = history.Newest().ToList();
        history.Dispose();

        var reloaded = new HeadlineHistory(headlineStore: Store(dir, clock));
        Assert.Equal(expected, reloaded.Newest());
        Assert.Contains(reloaded.Newest(), r => r.Key == "finnhub|1" && r.Said);
        Assert.Contains(reloaded.Newest(), r => r.Key.StartsWith("edgar|") && r.Importance == MarketEventImportance.High);
    }

    [Fact]
    public void ARecordOlderThan35DaysIsDroppedOnLoad()
    {
        var dir = TestTemp.NewDir("att-headlines-prune-age-");
        var clock = new ManualClock(Now);
        WriteRaw(dir,
            Rec("old", Now.AddDays(-36)),
            Rec("fresh", Now.AddDays(-1), "Apple Wins A Lawsuit."));

        var history = new HeadlineHistory(headlineStore: Store(dir, clock));

        Assert.Equal("fresh", Assert.Single(history.Newest()).Key);
    }

    [Fact]
    public void TheCapIsRespectedOnLoadKeepingTheNewest()
    {
        var dir = TestTemp.NewDir("att-headlines-prune-cap-");
        var clock = new ManualClock(Now);
        var records = Enumerable.Range(0, HeadlineHistory.Cap + 5)
            .Select(i => Rec("finnhub|" + i, Now.AddMinutes(-(HeadlineHistory.Cap + 4 - i)),
                $"Company{i} Reports Item{i}."))
            .ToArray();
        WriteRaw(dir, records);

        var history = new HeadlineHistory(headlineStore: Store(dir, clock));

        Assert.Equal(HeadlineHistory.Cap, history.Count);
        Assert.DoesNotContain(history.Newest(), r => r.Key == "finnhub|0");
        Assert.Equal("finnhub|" + (HeadlineHistory.Cap + 4), history.Newest()[0].Key);
    }

    [Fact]
    public void LoadAppliesTheSameStoryAndDuplicateKeyRules()
    {
        var dir = TestTemp.NewDir("att-headlines-rules-");
        var clock = new ManualClock(Now);
        WriteRaw(dir,
            Rec("finnhub|1", Now.AddMinutes(-30), "Apple Reports Q4 Results, Beats Estimates."),
            Rec("finnhub|9", Now.AddMinutes(-20), "Apple Reports Q4 Results; Beats Estimates."),
            Rec("finnhub|1", Now.AddMinutes(-30), "Apple Reports Q4 Results, Beats Estimates."));

        var history = new HeadlineHistory(headlineStore: Store(dir, clock));

        Assert.Equal("finnhub|1", Assert.Single(history.Newest()).Key);
    }

    [Fact]
    public void ACorruptFileIsQuarantinedAndTheListStartsEmpty()
    {
        var dir = TestTemp.NewDir("att-headlines-corrupt-");
        var clocks = new ManualClock(Now);
        File.WriteAllText(Path.Combine(dir, "headlines.json"), "{ this is not json");

        var history = new HeadlineHistory(headlineStore: Store(dir, clocks));

        Assert.Empty(history.Newest());
        Assert.True(Directory.EnumerateFiles(dir, "headlines.json.corrupt-*").Any());
    }

    [Fact]
    public void TwoInstancesOverTheSamePathKeepEachOthersRecords()
    {
        var dir = TestTemp.NewDir("att-headlines-two-");
        var clock = new ManualClock(Now);
        var first = new HeadlineHistory(headlineStore: Store(dir, clock));
        var second = new HeadlineHistory(headlineStore: Store(dir, clock));

        first.Add(Rec("a", Now.AddMinutes(-5), "Apple Reports Q4 Results."));
        second.Add(Rec("b", Now.AddMinutes(-4), "Microsoft Wins A Contract.",
            symbol: "MSFT", importance: MarketEventImportance.Medium));
        first.Dispose();
        second.Dispose();

        var reloaded = new HeadlineHistory(headlineStore: Store(dir, clock));
        Assert.Equal(2, reloaded.Count);
        Assert.Contains(reloaded.Newest(), r => r.Key == "a");
        Assert.Contains(reloaded.Newest(), r => r.Key == "b");
    }

    [Fact]
    public void ConcurrentInstancesOverTheSamePathDoNotLoseEachOthersRecords()
    {
        const int rounds = 10;
        const int writers = 8;
        for (int round = 0; round < rounds; round++)
        {
            var dir = TestTemp.NewDir("att-headlines-concurrent-");
            var clock = new ManualClock(Now);
            var histories = Enumerable.Range(0, writers)
                .Select(_ => new HeadlineHistory(headlineStore: Store(dir, clock)))
                .ToArray();
            for (int i = 0; i < writers; i++)
                histories[i].Add(Rec("k" + i, Now.AddMinutes(-10 + i),
                    $"Company{i} Reports Item{i}.", symbol: "SYM" + i));

            using var start = new System.Threading.Barrier(writers);
            var threads = histories.Select(h => new System.Threading.Thread(() =>
            {
                start.SignalAndWait();
                h.Dispose();
            })).ToList();
            threads.ForEach(t => t.Start());
            threads.ForEach(t => t.Join());

            var reloaded = new HeadlineHistory(headlineStore: Store(dir, clock));
            Assert.True(reloaded.Count == writers,
                $"Round {round}: {writers - reloaded.Count} of {writers} records were lost.");
        }
    }

    [Fact]
    public void ThreeAddsInside30SecondsCauseOneWriteAtTheTimer()
    {
        var dir = TestTemp.NewDir("att-headlines-debounce-");
        string path = Path.Combine(dir, "headlines.json");
        var clock = new ManualClock(Now);
        var history = new HeadlineHistory(headlineStore: Store(dir, clock));

        history.Add(Rec("a", Now.AddMinutes(-3), "Apple Reports Q4 Results."));
        clock.Advance(TimeSpan.FromSeconds(10));
        history.Add(Rec("b", Now.AddMinutes(-2), "Microsoft Wins A Contract.",
            symbol: "MSFT", importance: MarketEventImportance.Medium));
        clock.Advance(TimeSpan.FromSeconds(10));
        history.Add(Rec("c", Now.AddMinutes(-1), "Bitcoin Hits A Record.",
            symbol: "BTC", importance: MarketEventImportance.High));

        Assert.False(File.Exists(path));
        clock.Advance(TimeSpan.FromSeconds(10));

        Assert.True(File.Exists(path));
        var reloaded = new HeadlineHistory(headlineStore: Store(dir, clock));
        Assert.Equal(3, reloaded.Count);
    }

    [Fact]
    public void DisposeWritesADirtyList()
    {
        var dir = TestTemp.NewDir("att-headlines-dispose-");
        string path = Path.Combine(dir, "headlines.json");
        var clock = new ManualClock(Now);
        var history = new HeadlineHistory(headlineStore: Store(dir, clock));

        history.Add(Rec("a", Now.AddMinutes(-1), "Apple Reports Q4 Results."));
        Assert.False(File.Exists(path));

        history.Dispose();

        Assert.True(File.Exists(path));
        Assert.Equal("a", Assert.Single(new HeadlineHistory(headlineStore: Store(dir, clock)).Newest()).Key);
    }

    [Fact]
    public void MarkSaidCountsAsAChangeAndIsSaved()
    {
        var dir = TestTemp.NewDir("att-headlines-said-");
        var clock = new ManualClock(Now);
        var history = new HeadlineHistory(headlineStore: Store(dir, clock));
        history.Add(Rec("a", Now.AddMinutes(-1), "Apple Reports Q4 Results."));
        history.Dispose();

        var second = new HeadlineHistory(headlineStore: Store(dir, clock));
        second.MarkSaid("a");
        clock.Advance(TimeSpan.FromSeconds(30));

        var reloaded = new HeadlineHistory(headlineStore: Store(dir, clock));
        Assert.True(Assert.Single(reloaded.Newest()).Said);
    }

    [Fact]
    public void LoadingPublishesNoEventAndSpeaksAndPlaysNothing()
    {
        var dir = TestTemp.NewDir("att-headlines-silent-");
        var clock = new ManualClock(Now);
        WriteRaw(dir, Rec("a", Now.AddMinutes(-10), "Apple Reports Q4 Results."));
        var bus = new SpyEventBus();
        var workspace = new MockWorkspaceStore();
        workspace.EmitState(State());
        var speech = new CountingSpeech();
        var audio = new CountingAudio();
        using var coordinator = new AccessibilityFeedbackCoordinator(
            workspace,
            new NavigationFeedbackManager(speech, new SpeechFormatter()),
            speech,
            audio,
            new SpeechFormatter(),
            bus,
            new MockEarconService(),
            new SdkCandlePatternAnalyzer(),
            new ChartPatternCache(new ChartPatternDetector(new SwingStructureAnalyzer())),
            new ChartPatternFocus(),
            new MockAutoNarrationService());

        var history = new HeadlineHistory(bus, workspace, Store(dir, clock));
        var gate = new NewsHeadlineGate(history);

        Assert.Single(history.Newest());
        Assert.Empty(bus.Log);
        Assert.DoesNotContain(bus.Log, e => e is ChartRepaintEvent || e is RedrawEvent);
        Assert.Equal(0, speech.Speaks);
        Assert.Equal(0, audio.Earcons);
        Assert.Equal(0, gate.PendingCount);
        Assert.Empty(gate.Due(Now.AddMinutes(1), new[] { "AAPL" }));
    }
}
