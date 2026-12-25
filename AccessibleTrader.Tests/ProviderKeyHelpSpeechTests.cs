using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using NSubstitute;

namespace AccessibleTrader.Tests;

/// <summary>
/// "This provider needs an API key" is said when the terminal opens, unasked. As an interrupt it
/// cut off what the page had just said: after an update, "Accessible Trader 2.19.1 is installed."
/// was never heard (tools/update-e2e). It now waits its turn.
/// </summary>
public sealed class ProviderKeyHelpSpeechTests
{
    [Fact]
    public async Task The_missing_key_sentence_does_not_cut_off_what_was_being_said()
    {
        var data = Substitute.For<IDataService>();
        data.LoadAvailableMarketsAsync().Returns(_ => Task.FromResult(new List<string> { "Stock" }));
        data.LoadProvidersByMarketTypeAsync(Arg.Any<string>())
            .Returns(_ => Task.FromResult(new List<string> { "Twelve Data" }));
        data.ProviderRequiresApiKeyAsync(Arg.Any<string>()).Returns(_ => Task.FromResult(true));
        data.IsProviderConfiguredAsync(Arg.Any<string>()).Returns(_ => Task.FromResult(false));
        var bus = new EventBus();
        var said = new List<FeedbackRequestEvent>();
        using var _ = bus.Subscribe<FeedbackRequestEvent>(said.Add);
        var orch = new MarketOrchestrator(data, Substitute.For<IDataManager>(),
            new WorkspaceStore(new EventBus(), new ViewportRangeCalculator(),
                new ViewportNavigationService(), new VolumeStateService()),
            Substitute.For<IWorkspaceInitializer>(), bus, new DemoPolicy(isDemo: false));

        await orch.RefreshPipelineAsync();

        var help = Assert.Single(said, e => e.Message?.Contains(MarketOrchestrator.ApiKeyRequiredHelp) == true);
        Assert.False(help.Interrupt);
    }
}
