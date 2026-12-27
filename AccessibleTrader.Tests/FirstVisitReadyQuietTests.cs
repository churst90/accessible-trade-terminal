using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Analysis;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;

namespace AccessibleTrader.Tests;

/// <summary>
/// The first-visit chart's "Ready." is not said: the startup greeting names the chart in one
/// utterance instead. Every other load still says Ready.
/// </summary>
public sealed class FirstVisitReadyQuietTests
{
    private static List<string> LoadAndListen(bool firstVisit)
    {
        var store = new MockWorkspaceStore();
        var spoken = new List<string>();
        var speech = new CounterSpeechManager { OnSpeak = t => spoken.Add(t) };
        var formatter = new SpeechFormatter();
        var router = new SpeechFeedbackRouter(speech, formatter, store);
        _ = new AccessibilityFeedbackCoordinator(
            store, new NavigationFeedbackManager(router, formatter), router,
            new AudioFeedbackRouter(new MockNavigationSonifier(), new MockEarconService()),
            formatter, new SpyEventBus(), new MockEarconService(), new SdkCandlePatternAnalyzer(),
            new ChartPatternCache(new ChartPatternDetector(new SwingStructureAnalyzer())),
            new ChartPatternFocus(), new MockAutoNarrationService());

        var ready = WorkspaceState.Initial with
        {
            Identity = new ChartIdentity("Crypto", "Bitstamp", "BTCUSDT", "1d"),
            InitStatus = InitializationStatus.Ready,
        };
        if (firstVisit)
            using (FirstVisitDefaults.QuietLoad()) store.EmitState(ready);
        else
            store.EmitState(ready);
        return spoken;
    }

    [Fact]
    public void An_ordinary_load_says_ready()
    {
        Assert.Contains("BTCUSDT on Bitstamp, 1d. Ready.", LoadAndListen(firstVisit: false));
    }

    [Fact]
    public void The_first_visit_load_does_not()
    {
        Assert.DoesNotContain(LoadAndListen(firstVisit: true), s => s.Contains("Ready"));
        Assert.False(FirstVisitDefaults.LoadingQuietly);
    }
}
