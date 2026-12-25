using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Sdk.Enums;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using NSubstitute;

namespace AccessibleTrader.Tests;

/// <summary>
/// EarconService patch routing: an earcon with an assigned Sound Designer patch plays through
/// PlayPatch (so multi-oscillator earcons render fully); with no assignment it falls back to
/// the built-in default via PlayNote.
/// </summary>
public class EarconServiceTests
{
    private static (ISonificationManager Sonify, ISoundPatchLibrary Lib) Deps(EarconSettings overrides)
    {
        var sonify = Substitute.For<ISonificationManager>();
        sonify.IsEnabled.Returns(true);
        var lib = Substitute.For<ISoundPatchLibrary>();
        lib.EarconOverrides.Returns(overrides);
        return (sonify, lib);
    }

    [Fact]
    public void PlayBoundary_WithAssignedPatch_RoutesThroughPlayPatch()
    {
        var patch = new SoundPatch { Name = "custom" };
        var overrides = new EarconSettings();
        overrides.EarconPatchIds["Boundary"] = patch.Id;
        var (sonify, lib) = Deps(overrides);
        lib.GetPatch(patch.Id).Returns(patch);

        new EarconService(sonify, lib).PlayBoundary();

        sonify.Received(1).PlayPatch(patch, Arg.Any<float>(), Arg.Any<float>(), Arg.Any<bool>());
        sonify.DidNotReceive().PlayNote(Arg.Any<double>(), Arg.Any<double>(), Arg.Any<string>(),
            Arg.Any<float>(), Arg.Any<float>(), Arg.Any<double>(), Arg.Any<bool>());
    }

    [Fact]
    public void PlayBoundary_NoAssignment_FallsBackToPlayNote()
    {
        var (sonify, lib) = Deps(new EarconSettings()); // no overrides

        new EarconService(sonify, lib).PlayBoundary();

        sonify.Received().PlayNote(Arg.Any<double>(), Arg.Any<double>(), Arg.Any<string>(),
            Arg.Any<float>(), Arg.Any<float>(), Arg.Any<double>(), Arg.Any<bool>());
        sonify.DidNotReceive().PlayPatch(Arg.Any<SoundPatch>(), Arg.Any<float>(), Arg.Any<float>(), Arg.Any<bool>());
    }

    [Fact]
    public void PlayNewBar_WithAssignedPatch_RoutesThroughPlayPatch()
    {
        var patch = new SoundPatch { Name = "bar" };
        var overrides = new EarconSettings();
        overrides.EarconPatchIds["NewBar"] = patch.Id;
        var (sonify, lib) = Deps(overrides);
        lib.GetPatch(patch.Id).Returns(patch);

        new EarconService(sonify, lib).PlayNewBar();

        sonify.Received(1).PlayPatch(patch, Arg.Any<float>(), Arg.Any<float>(), Arg.Any<bool>());
    }

    // ── Regression: keys the Sound Designer saved but the engine ignored ──────
    // Error / Success / Retry / Connected / Disconnected previously played hardcoded
    // notes, silently discarding an assigned patch. Each must now honor its patch.

    [Fact]
    public void PlayError_WithAssignedPatch_RoutesThroughPlayPatch()
    {
        var patch = new SoundPatch { Name = "err" };
        var overrides = new EarconSettings();
        overrides.EarconPatchIds["Error"] = patch.Id;
        var (sonify, lib) = Deps(overrides);
        lib.GetPatch(patch.Id).Returns(patch);

        new EarconService(sonify, lib).PlayError(ErrorSeverity.High);

        sonify.Received(1).PlayPatch(patch, Arg.Any<float>(), Arg.Any<float>(), Arg.Any<bool>());
        sonify.DidNotReceive().PlayNote(Arg.Any<double>(), Arg.Any<double>(), Arg.Any<string>(),
            Arg.Any<float>(), Arg.Any<float>(), Arg.Any<double>(), Arg.Any<bool>());
    }

    [Fact]
    public void PlaySuccess_WithAssignedPatch_RoutesThroughPlayPatch()
    {
        var patch = new SoundPatch { Name = "ok" };
        var overrides = new EarconSettings();
        overrides.EarconPatchIds["Success"] = patch.Id;
        var (sonify, lib) = Deps(overrides);
        lib.GetPatch(patch.Id).Returns(patch);

        new EarconService(sonify, lib).PlaySuccess();

        sonify.Received(1).PlayPatch(patch, Arg.Any<float>(), Arg.Any<float>(), Arg.Any<bool>());
        sonify.DidNotReceive().PlayNote(Arg.Any<double>(), Arg.Any<double>(), Arg.Any<string>(),
            Arg.Any<float>(), Arg.Any<float>(), Arg.Any<double>(), Arg.Any<bool>());
    }

    [Fact]
    public void PlayConnectionState_Connected_WithAssignedPatch_RoutesThroughPlayPatch()
    {
        var patch = new SoundPatch { Name = "conn" };
        var overrides = new EarconSettings();
        overrides.EarconPatchIds["Connected"] = patch.Id;
        var (sonify, lib) = Deps(overrides);
        lib.GetPatch(patch.Id).Returns(patch);

        new EarconService(sonify, lib).PlayConnectionState(ConnectionState.Connected);

        sonify.Received(1).PlayPatch(patch, Arg.Any<float>(), Arg.Any<float>(), Arg.Any<bool>());
        sonify.DidNotReceive().PlayNote(Arg.Any<double>(), Arg.Any<double>(), Arg.Any<string>(),
            Arg.Any<float>(), Arg.Any<float>(), Arg.Any<double>(), Arg.Any<bool>());
    }

    [Fact]
    public void PlayError_NoAssignment_FallsBackToPlayNote()
    {
        var (sonify, lib) = Deps(new EarconSettings());

        new EarconService(sonify, lib).PlayError(ErrorSeverity.High);

        sonify.Received().PlayNote(Arg.Any<double>(), Arg.Any<double>(), Arg.Any<string>(),
            Arg.Any<float>(), Arg.Any<float>(), Arg.Any<double>(), Arg.Any<bool>());
        sonify.DidNotReceive().PlayPatch(Arg.Any<SoundPatch>(), Arg.Any<float>(), Arg.Any<float>(), Arg.Any<bool>());
    }

    /// <summary>
    /// The High and Critical error is one centred 80 Hz square. It used to be two squares,
    /// 80 Hz left and 85 Hz right, whose 5 Hz beat swung between the ears (Cody: too jarring).
    /// </summary>
    [Theory]
    [InlineData(ErrorSeverity.High)]
    [InlineData(ErrorSeverity.Critical)]
    public void PlayError_HighAndCritical_IsOneMonoOscillator(ErrorSeverity severity)
    {
        var (sonify, lib) = Deps(new EarconSettings());

        new EarconService(sonify, lib).PlayError(severity);

        sonify.Received(1).PlayNote(Arg.Any<double>(), Arg.Any<double>(), Arg.Any<string>(),
            Arg.Any<float>(), Arg.Any<float>(), Arg.Any<double>(), Arg.Any<bool>());
        sonify.Received(1).PlayNote(80, 0.4, "square", 0.2f, 0f, Arg.Any<double>(), true);
    }

    /// <summary>
    /// Regression: PlayNote's delay parameter was silently discarded downstream, so the
    /// earcons documented as SEQUENCES — the fill's "two staccato pickups then a sustained
    /// resolve", the stop's "minor-third descent", the take-profit's "arpeggio up", the
    /// armed setup's "rising fifth" — all collapsed into simultaneous chords. Fill and stop
    /// are meant to be distinguishable by shape, not just pitch content, so each note in
    /// these phrases must start strictly after the one before it.
    /// </summary>
    [Fact]
    public void Sequence_earcons_stagger_their_notes_instead_of_playing_a_chord()
    {
        var (sonify, lib) = Deps(new EarconSettings());
        var svc = new EarconService(sonify, lib);

        AssertStaggered(sonify, () => svc.PlayOrderFill(OrderSide.Buy), notes: 3);
        AssertStaggered(sonify, () => svc.PlayOrderFill(OrderSide.Sell), notes: 3);
        AssertStaggered(sonify, () => svc.PlayStopHit(), notes: 3);
        AssertStaggered(sonify, () => svc.PlayTakeProfitHit(), notes: 4);
        AssertStaggered(sonify, () => svc.PlaySetupArmed(OrderSide.Buy), notes: 2);
        AssertStaggered(sonify, () => svc.PlayUpdate(), notes: 3);
    }

    [Fact]
    public void PlayUpdate_WithAssignedPatch_RoutesThroughPlayPatch()
    {
        var patch = new SoundPatch { Name = "bell" };
        var overrides = new EarconSettings();
        overrides.EarconPatchIds[EarconService.UpdateKey] = patch.Id;
        var (sonify, lib) = Deps(overrides);
        lib.GetPatch(patch.Id).Returns(patch);

        new EarconService(sonify, lib).PlayUpdate();

        sonify.Received(1).PlayPatch(patch, Arg.Any<float>(), Arg.Any<float>(), Arg.Any<bool>());
        sonify.DidNotReceive().PlayNote(Arg.Any<double>(), Arg.Any<double>(), Arg.Any<string>(),
            Arg.Any<float>(), Arg.Any<float>(), Arg.Any<double>(), Arg.Any<bool>());
    }

    [Fact]
    public void The_update_chime_is_not_the_take_profit_or_success_sound()
    {
        var (sonify, lib) = Deps(new EarconSettings());
        var svc = new EarconService(sonify, lib);
        List<(double, string)> Notes(Action play)
        {
            sonify.ClearReceivedCalls();
            play();
            return sonify.ReceivedCalls().Where(c => c.GetMethodInfo().Name == nameof(ISonificationManager.PlayNote))
                .Select(c => ((double)c.GetArguments()[0]!, (string)c.GetArguments()[2]!)).ToList();
        }
        var update = Notes(svc.PlayUpdate);
        Assert.NotEqual(Notes(svc.PlayTakeProfitHit), update);
        Assert.NotEqual(Notes(svc.PlaySuccess), update);
        Assert.NotEqual(Notes(svc.PlayInfo), update);
    }

    private static void AssertStaggered(ISonificationManager sonify, Action play, int notes)
    {
        sonify.ClearReceivedCalls();
        play();

        var delays = sonify.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(ISonificationManager.PlayNote))
            .Select(c => (double)c.GetArguments()[5]!)
            .ToList();

        Assert.Equal(notes, delays.Count);
        for (int i = 1; i < delays.Count; i++)
            Assert.True(delays[i] > delays[i - 1],
                $"note {i + 1} must start after note {i} (delays: {string.Join(", ", delays)})");
    }
}
