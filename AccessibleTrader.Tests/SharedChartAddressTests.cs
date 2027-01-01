using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Core.Services.Sharing;
using AccessibleTrader.Core.Services.Workspace;

namespace AccessibleTrader.Tests;

/// <summary>
/// Shared charts piece 6: the page reads a shared chart's link from its own address, and only a
/// well-formed <c>s/&lt;link&gt;</c> counts; anything else opens the terminal as usual.
/// </summary>
public class SharedChartAddressTests
{
    [Theory]
    [InlineData("s/AbCdEfGhIjKlMnOpQrStUv", "AbCdEfGhIjKlMnOpQrStUv")]
    [InlineData("S/a-b_c", "a-b_c")]
    [InlineData("s/AbC/", "AbC")]
    [InlineData("s/AbC?x=1", "AbC")]
    [InlineData("s/AbC#top", "AbC")]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("s", null)]
    [InlineData("s/", null)]
    [InlineData("settings", null)]
    [InlineData("stocks/s/AbC", null)]
    [InlineData("s/AbC/more", null)]
    [InlineData("s/a%20b", null)]
    [InlineData("s/<script>", null)]
    [InlineData("s/ÄbC", null)]
    public void Only_a_well_formed_link_is_read(string? path, string? link) =>
        Assert.Equal(link, SharedChartAddress.Read(path));

    [Fact]
    public void A_24_character_id_is_the_relays_and_a_22_character_one_is_not()
    {
        Assert.True(SharedChartAddress.IsRelayId(new string('a', 24)));
        Assert.False(SharedChartAddress.IsRelayId(new string('a', 22)));
        Assert.False(SharedChartAddress.IsRelayId(new string('a', 25)));
        Assert.False(SharedChartAddress.IsRelayId(new string('a', 23) + "!"));
        Assert.False(SharedChartAddress.IsRelayId(null));
    }

    [Fact]
    public void A_link_longer_than_the_limit_is_not_one() =>
        Assert.Null(SharedChartAddress.Read("s/" + new string('a', SharedChartAddress.MaxLength + 1)));

    [Fact]
    public void A_followed_charts_title_says_whose_it_is_and_that_it_is_shared()
    {
        Assert.Equal(("Cody's ", " (shared)"), TabLabel.SharedTitle(new TabLink(TabLinkRole.SharedViewer, "k", "Cody")));
        Assert.Equal(("", ""), TabLabel.SharedTitle(null));
        Assert.Equal(("", ""), TabLabel.SharedTitle(new TabLink(TabLinkRole.SharedOwner, "k", "Cody")));
        Assert.Equal(("", ""), TabLabel.SharedTitle(new TabLink(TabLinkRole.RemoteHelper, "k", "Cody")));

        var (before, _) = TabLabel.SharedTitle(new TabLink(TabLinkRole.SharedViewer, "k", "A\u0007" + new string('b', 60)));
        Assert.Equal("A" + new string('b', 39) + "'s ", before);
    }
}
