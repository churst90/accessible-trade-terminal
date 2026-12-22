using System.Reactive.Linq;
using AccessibleTrader.Sdk.Models;
using Microsoft.Extensions.Logging;

namespace AccessibleTrader.Core.Services
{
    public interface IPreferencePersistenceService
    {
        /// <summary>Seeds the store from persisted settings. Call once at startup,
        /// before the first user interaction; arming the write-back subscription
        /// happens here too.</summary>
        void Initialize();
    }

    /// <summary>
    /// Debt item 3, stage (b): the global preferences that live on WorkspaceState —
    /// speech verbosity (timestamps, headers, order), new-bar announcements, WASAPI
    /// latency, panning granularity — were NEVER persisted: they reset to defaults on
    /// every launch, and only an explicit profile export carried some of them. This
    /// service makes settings.json their durable home while the store remains the
    /// hot-path, in-session view:
    ///
    ///   startup  → seed the store from IAppSettings (one UpdateSettingsAction)
    ///   any edit → whatever dispatched it (Settings dialog, Shift+[ granularity
    ///              keys, profile import), the change is observed on StateStream
    ///              and written back to IAppSettings, debounced 1 s per burst.
    ///
    /// Observing the store rather than instrumenting every writer means new setters
    /// added later persist automatically.
    ///
    /// DELIBERATELY EXCLUDED: IsSpeechEnabled / IsSonificationEnabled (F2/F3). A
    /// blind user who muted speech to take a call must never come back to a terminal
    /// that starts silent — those toggles are session-only by design.
    /// </summary>
    public sealed class PreferencePersistenceService : IPreferencePersistenceService, IDisposable
    {
        private readonly IWorkspaceStore _store;
        private readonly IAppSettings _settings;
        private readonly ILogger<PreferencePersistenceService> _logger;
        private readonly System.Reactive.Concurrency.IScheduler _scheduler;
        private IDisposable? _sub;

        /// <param name="scheduler">Drives the write-back throttle. Null (the DI default)
        /// means real time; tests pass a virtual-time scheduler so the 1 s debounce can
        /// be crossed — or provably NOT crossed — without waiting on the wall clock.</param>
        public PreferencePersistenceService(IWorkspaceStore store, IAppSettings settings,
            ILogger<PreferencePersistenceService> logger,
            System.Reactive.Concurrency.IScheduler? scheduler = null)
        {
            _store = store;
            _settings = settings;
            _logger = logger;
            _scheduler = scheduler ?? System.Reactive.Concurrency.Scheduler.Default;
        }

        /// <summary>
        /// The preferences that survive a restart.
        ///
        /// <para>
        /// <b>Adding a preference means touching four places</b> — this record, <see cref="FromState"/>,
        /// the seed dispatch, and the write-back — and nothing about the compiler makes you. That is
        /// how <c>DescribeChartPatterns</c> shipped-wired: the settings dialog put it in the store,
        /// so it worked perfectly all session, and it was silently dropped on exit because it never
        /// reached the file. The user's report was "I have to turn it on every time I open the app".
        /// </para>
        ///
        /// <para>
        /// <c>PreferenceRoundTripTests</c> now reflects over the properties that exist on BOTH
        /// <see cref="WorkspaceState"/> and <see cref="IAppSettings"/> and fails if any of them does
        /// not survive a save-and-reload, so the next omission is caught by the build rather than by
        /// a user noticing their setting reset.
        /// </para>
        /// </summary>
        private record struct Prefs(
            bool SpeakTimestamps, string TimestampReadLocation, bool ReadColumnHeaders,
            string SpeechOrder, bool AnnounceNewBars, int WasapiLatency, int PanningGranularity,
            bool DescribeChartPatterns, bool DescribeCandlePatterns,
            bool NarrateSignalsOnBarClose, bool NarrateDuringPlayback,
            bool SpeakPlaybackLandmarks = true, bool SpeakDateOnEveryBar = false,
            float PlaybackSpeed = 1.0f, bool DescribeSignalLooks = false,
            bool SayEmojiNamesInScripts = true,
            string MarketEventsLevel = "off", bool MarketEventsEconomy = true,
            bool MarketEventsFed = true, bool MarketEventsExpiries = true,
            bool MarketEventsHolidays = true, bool MarketEventsHalvings = true,
            bool MarketEventsSoundOnEventBars = true, string MarketEventsCountdowns = "15,1",
            IReadOnlyList<string>? MarketEventsWatched = null,
            string MarketPulseCryptoStart = "midnightUtc",
            bool ChangeLogOfferOnReturn = true,
            string HeadlinesLevel = "off",
            bool HeadlinesNewsWire = true,
            bool MarketEventsEarnings = true);

        private static Prefs FromState(WorkspaceState s) => new(
            s.SpeakTimestamps, s.TimestampReadLocation, s.ReadColumnHeaders,
            s.SpeechOrder, s.AnnounceNewBars, s.WasapiLatency, s.PanningGranularity,
            s.DescribeChartPatterns, s.DescribeCandlePatterns,
            s.NarrateSignalsOnBarClose, s.NarrateDuringPlayback,
            s.SpeakPlaybackLandmarks, s.SpeakDateOnEveryBar,
            s.PlaybackSpeed, s.DescribeSignalLooks, s.SayEmojiNamesInScripts,
            s.MarketEventsLevel, s.MarketEventsEconomy, s.MarketEventsFed,
            s.MarketEventsExpiries, s.MarketEventsHolidays, s.MarketEventsHalvings,
            s.MarketEventsSoundOnEventBars, s.MarketEventsCountdowns, s.MarketEventsWatched,
            s.MarketPulseCryptoStart, s.ChangeLogOfferOnReturn, s.HeadlinesLevel,
            s.HeadlinesNewsWire, s.MarketEventsEarnings);

        public void Initialize()
        {
            if (_sub != null) return; // idempotent

            // 0. The clock every time is read on. Not a store preference: SpeechTimeFormatter is
            //    static and is read from places with no state in hand (the chart's axis, Cycle
            //    Position's dates). Settings writes it again on Save.
            try
            {
                Accessibility.SpeechTimeFormatter.UseUtc = _settings.TimesInUtc;
                Accessibility.SpeechTimeFormatter.TwelveHour = _settings.TwelveHourClock;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to read the clock settings; local 24-hour time in use.");
            }

            // 1. Seed the store from persisted values (defaults match Initial, so a
            //    fresh install is a no-op dispatch).
            try
            {
                _store.Dispatch(new UpdateSettingsAction(s => s with
                {
                    SpeakTimestamps = _settings.SpeakTimestamps,
                    TimestampReadLocation = _settings.TimestampReadLocation,
                    ReadColumnHeaders = _settings.ReadColumnHeaders,
                    SpeechOrder = _settings.SpeechOrder,
                    AnnounceNewBars = _settings.AnnounceNewBars,
                    WasapiLatency = _settings.WasapiLatency,
                    PanningGranularity = _settings.PanningGranularity,
                    DescribeChartPatterns = _settings.DescribeChartPatterns,
                    DescribeCandlePatterns = _settings.DescribeCandlePatterns,
                    NarrateSignalsOnBarClose = _settings.NarrateSignalsOnBarClose,
                    NarrateDuringPlayback = _settings.NarrateDuringPlayback,
                    SpeakPlaybackLandmarks = _settings.SpeakPlaybackLandmarks,
                    SpeakDateOnEveryBar = _settings.SpeakDateOnEveryBar,
                    DescribeSignalLooks = _settings.DescribeSignalLooks,
                    SayEmojiNamesInScripts = _settings.SayEmojiNamesInScripts,
                    MarketEventsLevel = _settings.MarketEventsLevel,
                    MarketEventsEconomy = _settings.MarketEventsEconomy,
                    MarketEventsFed = _settings.MarketEventsFed,
                    MarketEventsExpiries = _settings.MarketEventsExpiries,
                    MarketEventsHolidays = _settings.MarketEventsHolidays,
                    MarketEventsHalvings = _settings.MarketEventsHalvings,
                    MarketEventsSoundOnEventBars = _settings.MarketEventsSoundOnEventBars,
                    MarketEventsCountdowns = _settings.MarketEventsCountdowns,
                    MarketEventsWatched = _settings.MarketEventsWatched,
                    MarketPulseCryptoStart = _settings.MarketPulseCryptoStart,
                    ChangeLogOfferOnReturn = _settings.ChangeLogOfferOnReturn,
                    HeadlinesLevel = _settings.HeadlinesLevel,
                    HeadlinesNewsWire = _settings.HeadlinesNewsWire,
                    MarketEventsEarnings = _settings.MarketEventsEarnings,
                    // The speed a person can follow is a fact about the person, so it survives a
                    // restart like every other preference here. It did not: it lived only on
                    // WorkspaceState, whose Initial hard-codes 1.0, and the tab snapshot never
                    // carried it either — so Shift+= was undone by every restart.
                    PlaybackSpeed = _settings.PlaybackSpeed,
                }));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to seed preferences from settings; defaults in use.");
            }

            // 2. Write changes back. Skip(1) ignores the current (just-seeded) value;
            //    Throttle coalesces bursts (Shift+[ held down) into one file write.
            _sub = _store.StateStream
                .Select(FromState)
                .DistinctUntilChanged()
                .Skip(1)
                .Throttle(TimeSpan.FromSeconds(1), _scheduler)
                .Subscribe(p =>
                {
                    try
                    {
                        _settings.SpeakTimestamps = p.SpeakTimestamps;
                        _settings.TimestampReadLocation = p.TimestampReadLocation;
                        _settings.ReadColumnHeaders = p.ReadColumnHeaders;
                        _settings.SpeechOrder = p.SpeechOrder;
                        _settings.AnnounceNewBars = p.AnnounceNewBars;
                        _settings.WasapiLatency = p.WasapiLatency;
                        _settings.PanningGranularity = p.PanningGranularity;
                        _settings.DescribeChartPatterns = p.DescribeChartPatterns;
                        _settings.DescribeCandlePatterns = p.DescribeCandlePatterns;
                        _settings.NarrateSignalsOnBarClose = p.NarrateSignalsOnBarClose;
                        _settings.NarrateDuringPlayback = p.NarrateDuringPlayback;
                        _settings.SpeakPlaybackLandmarks = p.SpeakPlaybackLandmarks;
                        _settings.SpeakDateOnEveryBar = p.SpeakDateOnEveryBar;
                        _settings.DescribeSignalLooks = p.DescribeSignalLooks;
                        _settings.SayEmojiNamesInScripts = p.SayEmojiNamesInScripts;
                        _settings.MarketEventsLevel = p.MarketEventsLevel;
                        _settings.MarketEventsEconomy = p.MarketEventsEconomy;
                        _settings.MarketEventsFed = p.MarketEventsFed;
                        _settings.MarketEventsExpiries = p.MarketEventsExpiries;
                        _settings.MarketEventsHolidays = p.MarketEventsHolidays;
                        _settings.MarketEventsHalvings = p.MarketEventsHalvings;
                        _settings.MarketEventsSoundOnEventBars = p.MarketEventsSoundOnEventBars;
                        _settings.MarketEventsCountdowns = p.MarketEventsCountdowns;
                        _settings.MarketEventsWatched = p.MarketEventsWatched ?? Array.Empty<string>();
                        _settings.MarketPulseCryptoStart = p.MarketPulseCryptoStart;
                        _settings.ChangeLogOfferOnReturn = p.ChangeLogOfferOnReturn;
                        _settings.HeadlinesLevel = p.HeadlinesLevel;
                        _settings.HeadlinesNewsWire = p.HeadlinesNewsWire;
                        _settings.MarketEventsEarnings = p.MarketEventsEarnings;
                        _settings.PlaybackSpeed = p.PlaybackSpeed;
                        _settings.Save();
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Failed to persist preference change.");
                    }
                });
        }

        public void Dispose() => _sub?.Dispose();
    }
}
