using System.Net;
using AccessibleTrader.Core.Services.Updates;
using AccessibleTrader.WebHost.Services;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// The two halves reconnect.js compares after an update: the page's <c>terminal-version</c> meta and
/// <c>/healthz</c>'s header. They must name the same version, or every reconnect would reload, or none.
/// </summary>
[Collection("ProviderCredentialBridge")]
public sealed class TerminalVersionIntegrationTests : IDisposable
{
    private readonly PluginBridgeScope _bridges = new();
    public void Dispose() => _bridges.Dispose();

    [Fact]
    public async Task The_page_and_healthz_name_the_version_this_server_runs()
    {
        using var factory = WebHostIntegration.DemoFactory();
        using var client = WebHostIntegration.NewClient(factory);

        var health = await client.GetAsync("/app/healthz");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Equal("ok", await health.Content.ReadAsStringAsync());
        Assert.True(health.Headers.TryGetValues(TerminalVersion.Header, out var values), "healthz carries no version");
        string served = Assert.Single(values);

        string html = await (await client.GetAsync("/app/")).Content.ReadAsStringAsync();
        var m = System.Text.RegularExpressions.Regex.Match(html, "<meta name=\"terminal-version\" content=\"([^\"]*)\"");
        Assert.True(m.Success, "the page carries no terminal-version meta");

        string expected = UpdateVersion.Running(typeof(TerminalVersion).Assembly)!.Value.ToString();
        Assert.Equal(expected, served);
        Assert.Equal(expected, m.Groups[1].Value);
    }
}
