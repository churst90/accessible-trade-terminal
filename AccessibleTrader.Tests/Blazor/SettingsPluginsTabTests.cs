using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace AccessibleTrader.Tests.Blazor;

/// <summary>
/// Settings, Plugins (2026-12-19): trust one third-party plugin at a time, instead of the
/// environment switch that turns the check off for every file. Trusting runs someone else's code
/// with the user's access, so it takes two steps; the plugin moves to Trusted by you and focus
/// goes with it; and the tab does not exist on the hosted site.
/// </summary>
public sealed class SettingsPluginsTabTests
{
    private const string Hash = "AB12CD34EF56AB12CD34EF56AB12CD34EF56AB12CD34EF56AB12CD34EF56AB12";

    /// <summary>
    /// Finds and clicks ON THE RENDERER DISPATCHER. Each click re-renders the modal and hands
    /// its handlers new ids, so a Find on the test thread can return a button the next render
    /// has already replaced (UnknownEventHandlerIdException). CI's two-core runners hit it;
    /// `taskset -c 0,1` reproduces it. Same fix as ObjectTreeSelectionFollowsFocusTests.
    /// </summary>
    private static void Click(IRenderedComponent<AccessibleTrader.BlazorClient.Components.SettingsModal> cut, string selector) =>
        cut.InvokeAsync(() => cut.Find(selector).Click()).GetAwaiter().GetResult();

    private static IRenderedComponent<AccessibleTrader.BlazorClient.Components.SettingsModal> Open(BlazorTestHarness h)
    {
        var cut = h.OpenModal<AccessibleTrader.BlazorClient.Components.SettingsModal>(bus => bus.Publish(new OpenSettingsEvent()));
        Click(cut, "#tab-plugins");
        return cut;
    }

    [Fact]
    public void A_refused_plugin_is_trusted_in_two_steps_and_moves_to_trusted_by_you()
    {
        using var h = new BlazorTestHarness();
        h.PluginTrust.RecordRefused("/plugins/AccessibleTrader.Plugins.AssetFeed.dll", Hash);
        var cut = Open(h);

        var panel = cut.Find("#tabpanel-plugins");
        Assert.Null(panel.GetAttribute("hidden"));
        Assert.Contains("AssetFeed", panel.TextContent);
        var sha = cut.Find("input[aria-label='SHA-256 fingerprint of AssetFeed']");
        Assert.Equal(Hash.ToLowerInvariant(), sha.GetAttribute("value"));
        Assert.NotNull(sha.GetAttribute("readonly"));

        // Step one asks; nothing is trusted yet.
        Click(cut, "button[aria-label='Trust AssetFeed. Asks for confirmation first.']");
        Assert.Empty(h.PluginTrust.TrustedByUser);
        Assert.DoesNotContain(Hash, h.PluginTrust.TrustedSha256);

        // Cancel leaves it waiting.
        Click(cut, "button[aria-label='Cancel, do not trust AssetFeed']");
        Assert.Empty(h.PluginTrust.TrustedByUser);
        Click(cut, "button[aria-label='Trust AssetFeed. Asks for confirmation first.']");

        // Step two trusts it.
        Click(cut, "button[aria-label='Confirm trust AssetFeed']");
        Assert.Contains(Hash, h.PluginTrust.TrustedSha256);
        Assert.Single(h.PluginTrust.TrustedByUser);
        Assert.Empty(h.PluginTrust.Refused);

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("button[aria-label='Trust AssetFeed. Asks for confirmation first.']"));
            Assert.Single(cut.FindAll("button[aria-label='Stop trusting AssetFeed']"));
            Assert.Contains("Restart the terminal to apply your plugin changes.", cut.Find("#tabpanel-plugins").TextContent);
        });
        Assert.Contains(h.Ctx.JSInterop.Invocations, i => i.Identifier == "accessibleTrader.focusElement"
            && Equals(i.Arguments[0], "s-plugin-ab12cd34ef56-stop"));

        Click(cut, "button[aria-label='Stop trusting AssetFeed']");
        Assert.Empty(h.PluginTrust.TrustedByUser);
        Assert.DoesNotContain(Hash, h.PluginTrust.TrustedSha256);
    }

    [Fact]
    public void Nothing_waiting_and_nothing_trusted_each_say_none()
    {
        using var h = new BlazorTestHarness();
        var cut = Open(h);
        var text = cut.Find("#tabpanel-plugins").TextContent;
        Assert.True(System.Text.RegularExpressions.Regex.Matches(text, @"None\.").Count == 2, text);
        Assert.Contains("Your plugins folder", text);
        Assert.Single(cut.FindAll("input#s-plugins-folder[readonly]"));
    }

    [Fact]
    public void The_switch_is_shown_as_a_warning_with_what_it_let_through()
    {
        using var h = new BlazorTestHarness();
        var policy = PluginTrustPolicy.ForInstall(TestTemp.NewDir("att-unused-base-"), TestTemp.NewPath("att-unused-"), unverifiedAllowed: true);
        policy.RecordLoadedUnverified("/plugins/AccessibleTrader.Plugins.AssetFeed.dll", Hash);
        h.Ctx.Services.AddSingleton(policy);
        var cut = Open(h);

        var text = cut.Find("#tabpanel-plugins").TextContent;
        Assert.Contains("Warning: unverified plugins are allowed.", text);
        Assert.Contains("Loaded without a check", text);
        Assert.Contains("AssetFeed", text);
    }

    [Theory]
    [InlineData(HostMode.Hosted)]
    [InlineData(HostMode.Demo)]
    public void The_hosted_and_demo_sites_have_no_plugins_tab(HostMode mode)
    {
        using var h = new BlazorTestHarness();
        h.Ctx.Services.AddSingleton(new DemoPolicy(mode));
        var cut = h.OpenModal<AccessibleTrader.BlazorClient.Components.SettingsModal>(bus => bus.Publish(new OpenSettingsEvent()));

        Assert.Empty(cut.FindAll("#tab-plugins"));
        Assert.Empty(cut.FindAll("#tabpanel-plugins"));
    }
}
