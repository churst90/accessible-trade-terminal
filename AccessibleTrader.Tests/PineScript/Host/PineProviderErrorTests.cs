using System.Collections.Immutable;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using NSubstitute;
using AccessibleTrader.Tests.Mocks;

namespace AccessibleTrader.Tests.PineScript.Host;

public class PineProviderErrorTests
{
    private static List<Ohlcv> Bars(int n = 6, int month = 3, int day = 12)
    {
        var start = new DateTime(2026, month, day, 0, 0, 0, DateTimeKind.Utc);
        return Enumerable.Range(0, n)
            .Select(i => new Ohlcv(start.AddDays(i), 100 + i, 102 + i, 99 + i, 101 + i, 1000 + i))
            .ToList();
    }

    private static (SpyEventBus Bus, IJournalService Journal, IndicatorResultBuffer Buffer) Rig()
    {
        var bus = new SpyEventBus();
        var journal = Substitute.For<IJournalService>();
        return (bus, journal, new IndicatorResultBuffer(new Dictionary<string, double[]>(), 0));
    }

    private static IndicatorResultBuffer Calc(PineIndicatorProvider p, string code, List<Ohlcv> bars,
        Dictionary<string, object>? prm = null)
    {
        var buffer = new IndicatorResultBuffer(new Dictionary<string, double[]>(), bars.Count);
        p.Calculate(code, bars.ToArray().AsSpan(), prm ?? new(), buffer);
        return buffer;
    }

    [Fact]
    public void RuntimeErrorWordingOnceInterfaceChannelJournalAndKeptValues()
    {
        var bus = new SpyEventBus();
        var journal = Substitute.For<IJournalService>();
        var source = """
            //@version=6
            indicator("Squeeze Momentum")
            plot(close, "c")
            if bar_index == 1
                runtime.error("boom")
            """;
        var p = new PineIndicatorProvider(source, bus, journal);
        var meta = p.GetIndicators().Single();
        var bars = Bars(6);
        var buffer = Calc(p, meta.Code, bars);
        var r = buffer.GetResults();

        string expected = "Squeeze Momentum stopped on March 13 2026 at line 5: boom. It keeps its values up to the bar before.";
        var said = bus.Log.OfType<FeedbackRequestEvent>().ToList();
        Assert.Single(said);
        Assert.Equal(expected, said[0].Message);
        Assert.Equal(FeedbackType.Error, said[0].Type);
        Assert.Equal(SpeechChannel.Interface, said[0].Channel);
        Assert.False(said[0].Interrupt);
        Assert.False(said[0].IsUserInitiated);
        journal.Received(1).Add(Arg.Is<JournalEntry>(j => j.Text == expected && j.Kind == JournalEntryKind.Error));
        Assert.Equal(bars[0].Close, r["p0"][0]);
        Assert.True(double.IsNaN(r["p0"][1]));
        Assert.True(double.IsNaN(r["p0"][5]));
        Assert.True(p.TryGetStopped(meta.Code, new Dictionary<string, object>(), out var reason, out int stopBar));
        Assert.Equal(1, stopBar);
        Assert.Equal("runtime error", reason);

        // Another tick and another full history run do not speak the same cause again.
        var buf2 = new IndicatorResultBuffer(
            r.ToDictionary(k => k.Key, v => v.Value.ToArray()), bars.Count + 1);
        p.UpdateLast(meta.Code, Bars(7).ToArray().AsSpan(), new(), buf2);
        Assert.Single(bus.Log.OfType<FeedbackRequestEvent>());
        Assert.True(double.IsNaN(buf2.GetResults()["p0"][^1]));

        // A tab refresh / explicit full calculation that hits the same cause does not repeat it.
        var buf3 = new IndicatorResultBuffer(new Dictionary<string, double[]>(), bars.Count);
        p.Calculate(meta.Code, bars.ToArray().AsSpan(), new(), buf3);
        Assert.Single(bus.Log.OfType<FeedbackRequestEvent>());
    }

    [Fact]
    public void StoppedScriptIsNotRetriedOnTicksButNewCalculateRunsAgain()
    {
        var source = """
            //@version=6
            indicator("Retry")
            a = array.from(1.0, 2.0)
            plot(close, "c")
            if bar_index >= 2
                x = array.get(a, 5)
            """;
        var p = new PineIndicatorProvider(source);
        var code = p.GetIndicators().Single().Code;
        var bars = Bars(6);
        var first = Calc(p, code, bars);
        Assert.True(p.TryGetStopped(code, new Dictionary<string, object>(), out _, out int at));
        Assert.Equal(2, at);
        int runs = p.CalculateRuns;
        for (int n = 0; n < 3; n++)
        {
            var next = new IndicatorResultBuffer(
                first.GetResults().ToDictionary(k => k.Key, v => v.Value.ToArray()), bars.Count);
            p.UpdateLast(code, bars.ToArray().AsSpan(), new(), next);
            Assert.Equal(runs, p.CalculateRuns);
            Assert.True(double.IsNaN(next.GetResults()["p0"][^1]));
            Assert.Equal(bars[0].Close, next.GetResults()["p0"][0]);
        }
        var shortBars = Bars(2);
        var rerun = Calc(p, code, shortBars);
        Assert.False(p.TryGetStopped(code, new Dictionary<string, object>(), out _, out _));
        Assert.Equal(shortBars[1].Close, rerun.GetResults()["p0"][1]);
        Assert.Equal(runs + 1, p.CalculateRuns);
    }

    [Fact]
    public void StepBudgetWordingUsesPlainWords()
    {
        var bus = new SpyEventBus();
        var source = """
            //@version=6
            indicator("Looper")
            n = 0
            for i = 0 to 100000
                n += 1
            plot(n, "n")
            """;
        var p = new PineIndicatorProvider(source, bus, journal: null,
            options: new PineRuntimeOptions { MaxStepsPerBar = 1000 });
        var meta = p.GetIndicators().Single();
        Calc(p, meta.Code, Bars(4));
        string text = Assert.Single(bus.Log.OfType<FeedbackRequestEvent>()).Message!;
        Assert.Contains("Looper stopped on March 12 2026: one bar used more than 1 thousand steps, probably a loop (line ", text);
        Assert.Equal(SpeechChannel.Interface, bus.Log.OfType<FeedbackRequestEvent>().Single().Channel);
    }

    [Fact]
    public void HistoryTimeBudgetWording()
    {
        var bus = new SpyEventBus();
        var source = """
            //@version=6
            indicator("Slow History")
            n = 0
            for i = 0 to 2000000
                n += 1
            plot(n, "n")
            """;
        var p = new PineIndicatorProvider(source, bus, options: new PineRuntimeOptions
        {
            HistoryTimeBudget = TimeSpan.FromMilliseconds(5),
            MaxStepsPerBar = 1_000_000_000,
        });
        var meta = p.GetIndicators().Single();
        Calc(p, meta.Code, Bars(5));
        string text = Assert.Single(bus.Log.OfType<FeedbackRequestEvent>()).Message!;
        Assert.StartsWith("Slow History stopped: calculating its history took more than 5 milliseconds. ", text);
        Assert.True(text.EndsWith("It shows nothing.") || text.Contains("It shows values up to "), text);
    }

    [Fact]
    public void LiveUpdateBudgetWording()
    {
        var bus = new SpyEventBus();
        var source = """
            //@version=6
            indicator("Slow Live")
            n = 0
            if not barstate.isconfirmed
                for i = 0 to 2000000
                    n += 1
            plot(n, "n")
            """;
        var p = new PineIndicatorProvider(source, bus, options: new PineRuntimeOptions
        {
            UpdateTimeBudget = TimeSpan.FromMilliseconds(5),
            MaxStepsPerBar = 1_000_000_000,
        });
        var meta = p.GetIndicators().Single();
        Calc(p, meta.Code, Bars(5));
        string text = Assert.Single(bus.Log.OfType<FeedbackRequestEvent>()).Message!;
        Assert.StartsWith("Slow Live stopped updating on the live bar: one update took more than 5 milliseconds. ", text);
        Assert.Contains("Closed bars are kept. Press Recalculate or change an input to try again.", text);
        Assert.Equal(SpeechChannel.Interface, bus.Log.OfType<FeedbackRequestEvent>().Single().Channel);
    }

    [Fact]
    public void RestoredWorkspaceStoppedScriptsMakeOneCombinedLineAtMostOnce()
    {
        var bus = new SpyEventBus();
        var journal = Substitute.For<IJournalService>();
        string Script(string title) => $"//@version=6\nindicator(\"{title}\")\nplot(close, \"c\")\nruntime.error(\"boom\")";
        PineStopBatch.BeginRestore();
        var p1 = new PineIndicatorProvider(Script("Alpha"), bus, journal);
        var p2 = new PineIndicatorProvider(Script("Beta"), bus, journal);
        foreach (var p in new[] { p1, p2 })
        {
            var code = p.GetIndicators().Single().Code;
            Calc(p, code, Bars(3));
        }
        Assert.Empty(bus.Log.OfType<FeedbackRequestEvent>());
        PineStopBatch.Flush();
        var said = Assert.Single(bus.Log.OfType<FeedbackRequestEvent>());
        Assert.Equal("2 imported scripts stopped: Alpha, Beta. Details in the indicator list.", said.Message);
        Assert.Equal(FeedbackType.Error, said.Type);
        Assert.Equal(SpeechChannel.Interface, said.Channel);
        Assert.False(said.Interrupt);
        journal.Received(3).Add(Arg.Any<JournalEntry>());

        PineStopBatch.BeginRestore();
        Calc(p1, p1.GetIndicators().Single().Code, Bars(3));
        PineStopBatch.Flush();
        Assert.Single(bus.Log.OfType<FeedbackRequestEvent>());
    }

    [Fact]
    public void IntradayStopSaysTheTimeOfTheBar()
    {
        var bus = new SpyEventBus();
        var source = "//@version=6\nindicator(\"Hourly\")\nplot(close, \"c\")\nif bar_index == 2\n    runtime.error(\"boom\")\n";
        var p = new PineIndicatorProvider(source, bus, Substitute.For<IJournalService>());
        var start = new DateTime(2026, 3, 12, 9, 0, 0, DateTimeKind.Utc);
        var bars = Enumerable.Range(0, 5)
            .Select(i => new Ohlcv(start.AddHours(i), 100 + i, 102 + i, 99 + i, 101 + i, 1000 + i)).ToList();
        Calc(p, p.GetIndicators().Single().Code, bars);
        string text = (Assert.Single(bus.Log.OfType<FeedbackRequestEvent>()).Message ?? "");
        // The clock follows the user's zone setting, so only its shape is pinned.
        Assert.Matches(@"^Hourly stopped on March 1[123], 2026, \d\d:\d\d at line 5: boom\.", text);
    }

    [Fact]
    public void ARestoreWithOneStoppedScriptSaysItsFullSentenceAndJournalsItOnce()
    {
        var bus = new SpyEventBus();
        var journal = Substitute.For<IJournalService>();
        PineStopBatch.BeginRestore();
        var p = new PineIndicatorProvider("//@version=6\nindicator(\"Solo\")\nplot(close, \"c\")\nruntime.error(\"boom\")", bus, journal);
        Calc(p, p.GetIndicators().Single().Code, Bars(3));
        Assert.Empty(bus.Log.OfType<FeedbackRequestEvent>());
        PineStopBatch.Flush();
        var said = Assert.Single(bus.Log.OfType<FeedbackRequestEvent>());
        Assert.Equal("Solo stopped on March 12 2026 at line 4: boom. It keeps its values up to the bar before.", said.Message);
        journal.Received(1).Add(Arg.Any<JournalEntry>());
    }

    [Fact]
    public async Task RestoreBatchThatIsNeverFlushedStillSpeaksOneLine()
    {
        // The recalculation that follows a restore runs on pool threads and may never reach
        // the orchestrator's Flush (another flow, or a throw). The stops must still be heard.
        var bus = new SpyEventBus();
        var journal = Substitute.For<IJournalService>();
        string Script(string title) => $"//@version=6\nindicator(\"{title}\")\nplot(close, \"c\")\nruntime.error(\"boom\")";
        PineStopBatch.BeginRestore();
        var providers = new[] { new PineIndicatorProvider(Script("Gamma"), bus, journal),
                                new PineIndicatorProvider(Script("Delta"), bus, journal) };
        await Task.WhenAll(providers.Select(p => Task.Run(() =>
            Calc(p, p.GetIndicators().Single().Code, Bars(3)))));
        Assert.Empty(bus.Log.OfType<FeedbackRequestEvent>());

        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!bus.Log.OfType<FeedbackRequestEvent>().Any() && DateTime.UtcNow < deadline)
            await Task.Delay(50);
        var said = Assert.Single(bus.Log.OfType<FeedbackRequestEvent>());
        Assert.Equal(SpeechChannel.Interface, said.Channel);
        Assert.StartsWith("2 imported scripts stopped: ", said.Message);
        Assert.Contains("Gamma", said.Message);
        Assert.Contains("Delta", said.Message);

        PineStopBatch.Flush();   // the late orchestrator flush must not repeat it
        Assert.Single(bus.Log.OfType<FeedbackRequestEvent>());
    }

    [Fact]
    public void CompileErrorSentenceHasCountAndFirstLine()
    {
        var p = new PineIndicatorProvider("//@version=6\nindicator(\"Broken\")\nplot(\nplot(\n");
        Assert.NotEmpty(p.Diagnostics);
        string sentence = PineIndicatorProvider.CompileErrorSentence(p.Title, p.Diagnostics);
        Assert.Contains("Broken has ", sentence);
        Assert.Contains("Broken has 1 error. First, line ", sentence);
        Assert.Contains($"First, line {p.Diagnostics[0].Span.Line}: ", sentence);
    }

    [Fact]
    public void ArrowingAfterStopSaysStoppedHereThenNoValue()
    {
        var comp = new ComponentConfig
        {
            Name = "p0", DisplayName = "Wave", DisplayType = ComponentDisplayType.Line, IsVisible = true,
        };
        var cfg = new SeriesConfig { Id = "s", Name = "Wave Script", IndicatorCode = "PINE_X" };
        cfg.Components.Add(comp);
        var buffer = new SeriesDataBuffer
        {
            SeriesId = "s",
            ScriptStopped = true,
            ScriptStopReason = "step limit",
            ScriptStopBarIndex = 2,
        };
        buffer.ComponentData["p0"] = new[] { 1.0, 2.0, double.NaN, double.NaN };
        var series = new ChartSeries(cfg, buffer);
        var bars = Bars(4);
        var state = WorkspaceState.Initial with
        {
            Data = new TimeSeriesBuffer<Ohlcv>(bars),
            ActiveSeries = ImmutableList.Create(series),
            FocusedSeriesId = "s",
            CurrentDataIndex = 2,
            LastInteractionContext = InteractionContext.Component,
            FocusedComponentIndex = 0,
            SpeakTimestamps = false,
            TimestampReadLocation = "None",
            ReadColumnHeaders = false,
            SpeechOrder = "ValueOnly",
        };
        var formatter = new SpeechFormatter();
        string atStop = formatter.FormatPointFeedback(state, false, true, series, bars[2], "");
        Assert.Contains("Wave: stopped here, step limit.", atStop);
        state = state with { CurrentDataIndex = 3 };
        string later = formatter.FormatPointFeedback(state, false, true, series, bars[3], "");
        Assert.Contains("Wave: no value.", later);
        state = state with { CurrentDataIndex = 0 };
        string before = formatter.FormatPointFeedback(state, false, true, series, bars[0], "");
        Assert.DoesNotContain("stopped here", before);
    }

    [Fact]
    public void InterfaceErrorQueuesBehindNarrationLadder()
    {
        var speech = new RecordingSpeech();
        var store = Substitute.For<IWorkspaceStore>();
        store.State.Returns(WorkspaceState.Initial with { IsSpeechEnabled = true, IsEventSpeechEnabled = true });
        using var router = new SpeechFeedbackRouter(speech, Substitute.For<ISpeechFormatter>(), store);
        router.Speak("RSI crossed above overbought, 70.", interrupt: true, channel: SpeechChannel.Narration);
        router.Speak("Squeeze Momentum stopped on 12 March 2026.", interrupt: true, channel: SpeechChannel.Interface);
        Assert.Equal(2, speech.Calls.Count);
        Assert.True(speech.Calls[0].Interrupt);
        Assert.False(speech.Calls[1].Interrupt);
        Assert.Equal("Squeeze Momentum stopped on 12 March 2026.", speech.Calls[1].Text);
    }

    [Fact]
    public void PageUpNameSaysStopped()
    {
        var comp = new ComponentConfig { Name = "p0", DisplayName = "Plot", DisplayType = ComponentDisplayType.Line };
        var cfg = new SeriesConfig { Id = "s", Name = "Wave Script", FriendlyName = "Wave Script" };
        cfg.Components.Add(comp);
        var buffer = new SeriesDataBuffer { SeriesId = "s", ScriptStopped = true };
        buffer.ComponentData["p0"] = new[] { 1.0 };
        var series = new ChartSeries(cfg, buffer);
        Assert.True(series.IsScriptStopped);
        Assert.Contains("Wave Script, stopped", NavigationFeedbackManager.SeriesNameForSpeech(series));
    }

    private sealed class RecordingSpeech : ISpeechManager
    {
        public List<(string Text, bool Interrupt)> Calls { get; } = new();
        public bool IsSpeechEnabled { get; set; } = true;
        public Action<string>? OnSpeak { get; set; }
        public void Speak(string text, bool interrupt = false)
        {
            Calls.Add((text, interrupt));
            OnSpeak?.Invoke(text);
        }
        public void Silence() { }
    }
}
