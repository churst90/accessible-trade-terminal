using System.Net;
using AccessibleTrader.WebHost.Services.Sharing;
using AccessibleTrader.WebHost;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// The admin's takedown (shared charts piece 6, P6f) answers a request made on the server itself and
/// nothing else. nginx sits in front on the same machine, so a request from the internet also arrives
/// from 127.0.0.1; it is told apart by the forwarded headers nginx adds, which the forwarded-headers
/// step turns into X-Original-For. These go through the real pipeline for that reason.
/// </summary>
[Collection("ProviderCredentialBridge")]
public sealed class SharedChartTakedownTests : IClassFixture<SharedChartTakedownTests.HostFixture>
{
    /// <summary>The hosted terminal with accounts, its shares kept in memory so any owner may share.</summary>
    public sealed class HostFixture : IDisposable
    {
        private readonly PluginBridgeScope _bridges = new();
        private readonly string _dataRoot = TestTemp.NewDir("att-webhost-takedown-");
        public WebApplicationFactory<WebHostEntryPoint> Factory { get; }

        public HostFixture() =>
            Factory = WebHostIntegration.HostedFactory(_dataRoot).WithWebHostBuilder(b =>
                b.ConfigureTestServices(s => s.AddSingleton<ISharedChartStore>(new MemorySharedChartStore())));

        public void Dispose()
        {
            Factory.Dispose();
            _bridges.Dispose();
            try { Directory.Delete(_dataRoot, recursive: true); } catch { }
        }
    }

    private readonly HostFixture _host;

    public SharedChartTakedownTests(HostFixture host) => _host = host;

    private string Share()
    {
        var hub = _host.Factory.Services.GetRequiredService<SharedChartHub>();
        var form = new AccessibleTrader.Core.Models.TabConfiguration { Provider = "Kraken", Symbol = "BTCUSDT", Timeframe = "1h" };
        var json = AccessibleTrader.Core.Services.Sharing.LinkedTabForm.Write(form);
        var id = hub.Start("user-takedown-" + Guid.NewGuid().ToString("N"), "Cody", json, out var why);
        Assert.True(id != null, why);
        return id!;
    }

    private async Task<HttpContext> Post(string path, IPAddress? from, params (string Name, string Value)[] headers)
    {
        return await _host.Factory.Server.SendAsync(ctx =>
        {
            ctx.Request.Method = "POST";
            ctx.Request.Path = path;
            ctx.Connection.RemoteIpAddress = from;
            foreach (var (name, value) in headers) ctx.Request.Headers[name] = value;
        });
    }

    [Fact]
    public async Task On_the_server_itself_it_takes_the_chart_down_once()
    {
        var hub = _host.Factory.Services.GetRequiredService<SharedChartHub>();
        string id = Share();

        var done = await Post($"/admin/shares/{id}/takedown", IPAddress.Loopback);
        Assert.Equal(StatusCodes.Status200OK, done.Response.StatusCode);
        Assert.Null(hub.OwnerOf(id));

        var again = await Post($"/admin/shares/{id}/takedown", IPAddress.IPv6Loopback);
        Assert.Equal(StatusCodes.Status404NotFound, again.Response.StatusCode);
    }

    [Theory]
    [InlineData("X-Forwarded-For", "127.0.0.1")]   // through nginx, claiming to be local
    [InlineData("X-Forwarded-For", "203.0.113.9")]
    [InlineData("Forwarded", "for=127.0.0.1")]
    public async Task Through_the_proxy_it_does_not_exist_whatever_address_is_claimed(string header, string value)
    {
        var hub = _host.Factory.Services.GetRequiredService<SharedChartHub>();
        string id = Share();

        var refused = await Post($"/admin/shares/{id}/takedown", IPAddress.Loopback, (header, value));

        Assert.Equal(StatusCodes.Status404NotFound, refused.Response.StatusCode);
        Assert.NotNull(hub.OwnerOf(id));
    }

    [Fact]
    public async Task From_another_machine_it_does_not_exist()
    {
        var hub = _host.Factory.Services.GetRequiredService<SharedChartHub>();
        string id = Share();

        var refused = await Post($"/admin/shares/{id}/takedown", IPAddress.Parse("203.0.113.9"));
        var unknown = await Post($"/admin/shares/{id}/takedown", null);

        Assert.Equal(StatusCodes.Status404NotFound, refused.Response.StatusCode);
        Assert.Equal(StatusCodes.Status404NotFound, unknown.Response.StatusCode);
        Assert.NotNull(hub.OwnerOf(id));
    }

    private static string RelayId() => Convert.ToHexString(Guid.NewGuid().ToByteArray()).ToLowerInvariant()[..24];

    private List<AccessibleTrader.WebHost.Account.RelayOutboxRow> Outbox()
    {
        using var scope = _host.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AccessibleTrader.WebHost.Account.AuthDbContext>();
        return db.RelayOutbox.ToList();
    }

    [Fact]
    public async Task A_desktop_shared_chart_is_taken_down_by_a_signed_notice_through_the_outbox()
    {
        string id = RelayId();
        Assert.Equal(24, id.Length);

        var done = await Post($"/admin/shares/{id}/takedown", IPAddress.Loopback);

        Assert.Equal(StatusCodes.Status200OK, done.Response.StatusCode);
        var row = Assert.Single(Outbox(), r => r.Payload.Contains(id));
        Assert.Equal("takedown", row.Kind);
        Assert.Equal("{\"shareId\":\"" + id + "\"}", row.Payload);
        Assert.Null(row.SentUtc);   // the outbox sends it, and keeps it until the relay has it
    }

    [Fact]
    public async Task A_desktop_shared_chart_is_not_forwarded_for_a_request_through_the_proxy()
    {
        string id = RelayId();

        var refused = await Post($"/admin/shares/{id}/takedown", IPAddress.Loopback, ("X-Forwarded-For", "203.0.113.9"));

        Assert.Equal(StatusCodes.Status404NotFound, refused.Response.StatusCode);
        Assert.DoesNotContain(Outbox(), r => r.Payload.Contains(id));
    }
}
