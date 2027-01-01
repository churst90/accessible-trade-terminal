// The desktop panel's two refusals that come before any chart check: signed out, and the relay
// down. Each says its exact line once (through the account's speaker path) and opens no warning.

using AccessibleTrader.Core.Services.Sharing;
using AccessibleTrader.Core.Services.Sharing.Relay;
using NSubstitute;

namespace AccessibleTrader.Tests.Relay;

public sealed class RelayLinkedChartsStatusTests : IDisposable
{
    private sealed class Account : IRelayAccount
    {
        public bool SignedIn { get; set; } = true;
        public string? DisplayName => "Cody";
        public Uri Site { get; } = new("https://accounts.example.test/");
        public Task<string?> GetAccessTokenAsync(CancellationToken ct) => Task.FromResult<string?>("x");
        public List<string> Lines { get; } = new();
        public void Announce(string text) { lock (Lines) Lines.Add(text); }
        public IRelaySpeaker AttachSpeaker(Action<string> say) => new Speaker();
        public event Action? Changed { add { } remove { } }
        private sealed class Speaker : IRelaySpeaker { public void Claim() { } public void Dispose() { } }
    }

    private readonly Account _account = new();
    private RelayShareClient? _client;
    private RelayLinkedCharts? _panel;
    private int _connectTries;

    private RelayLinkedCharts Panel()
    {
        var tabs = Substitute.For<ILinkedTabSurface>();
        var bus = Substitute.For<AccessibleTrader.Core.Services.IEventBus>();
        _client = new RelayShareClient(_account, new Uri("ws://localhost/relay/v1/owner"),
            connect: (_, _) => { _connectTries++; throw new HttpRequestException("down"); });
        _panel = new RelayLinkedCharts(null!, tabs, null!, null!, null!, _account, _client, bus);
        return _panel;
    }

    [Fact]
    public async Task Signed_out_gives_the_exact_sentence_once_and_never_connects()
    {
        _account.SignedIn = false;
        var r = await Panel().PrepareShareAsync(new ShareOptions());
        Assert.Equal("Sharing needs an account. Sign in under Settings, then Account.", r.Problem);
        Assert.Null(r.Check);
        Assert.Equal(["Sharing needs an account. Sign in under Settings, then Account."], _account.Lines.ToArray());
        Assert.Equal(0, _connectTries);
    }

    [Fact]
    public async Task A_relay_that_is_down_says_unavailable_once_and_gives_no_check()
    {
        var r = await Panel().PrepareShareAsync(new ShareOptions());
        Assert.Equal("Sharing is unavailable right now.", r.Problem);
        Assert.Null(r.Check);
        Assert.Equal(["Sharing is unavailable right now."], _account.Lines.ToArray());
        Assert.Equal(1, _connectTries);
    }

    [Fact]
    public void The_desktop_panel_does_not_offer_remote_assistance_and_has_share_options()
    {
        var p = Panel();
        Assert.False(p.CanRemoteAssist);
        Assert.True(p.HasShareOptions);
    }

    public void Dispose() { _panel?.Dispose(); _client?.Dispose(); }
}
