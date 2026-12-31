using AccessibleTrader.Core.Services.Account;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace AccessibleTrader.WebHost.Services;

/// <summary>
/// The desktop WebHost's side of the browser sign-in. The website sends the browser back to
/// <c>http://127.0.0.1:PORT/account/callback</c>; here PORT is this server's own loopback port and the
/// route (Full mode only, see Program.cs) hands the request to the one waiting sign-in. One callback,
/// then it closes: a second visit is shown "This sign-in link was already used". Nothing is bound
/// beyond what the server already binds (Full mode refuses anything but loopback).
/// </summary>
public sealed class WebHostLoopbackReceiver : ILoopbackReceiver
{
    private readonly IServiceProvider _services;
    private readonly object _gate = new();
    private Listener? _current;
    private bool _everUsed;

    public WebHostLoopbackReceiver(IServiceProvider services) => _services = services;

    public ILoopbackListener Listen(LoopbackHandler handler)
    {
        int port = OwnLoopbackPort() ?? throw new InvalidOperationException("The local server has no loopback port.");
        var listener = new Listener(this, handler, port);
        lock (_gate) { _current?.Dispose(); _current = listener; _everUsed = true; }
        return listener;
    }

    /// <summary>Answers a request to the callback route. Only a loopback caller is ever served.</summary>
    public async Task<(int Status, string Html)> HandleAsync(System.Net.IPAddress? remote, string? query)
    {
        if (remote == null || !System.Net.IPAddress.IsLoopback(remote)) return (404, "");
        Listener? l;
        lock (_gate) { l = _current; _current = null; }
        if (l == null) return (200, LoopbackPages.Html(_everUsed ? CallbackPage.AlreadyUsed : CallbackPage.DidNotFinish));
        l.Close();
        CallbackPage page;
        try { page = await l.Handler(LoopbackPages.ParseQuery(query)).ConfigureAwait(false); }
        catch { page = CallbackPage.DidNotFinish; }
        return (200, LoopbackPages.Html(page));
    }

    private int? OwnLoopbackPort()
    {
        var addresses = _services.GetService<IServer>()?.Features.Get<IServerAddressesFeature>()?.Addresses;
        foreach (string a in addresses ?? Array.Empty<string>())
            if (Uri.TryCreate(a.Replace("*", "127.0.0.1").Replace("+", "127.0.0.1"), UriKind.Absolute, out var u)
                && (u.IsLoopback || u.Host == "localhost") && u.Port > 1023)
                return u.Port;
        return null;
    }

    private void Release(Listener l) { lock (_gate) { if (ReferenceEquals(_current, l)) _current = null; } }

    private sealed class Listener : ILoopbackListener
    {
        private readonly WebHostLoopbackReceiver _owner;
        public LoopbackHandler Handler { get; }
        public int Port { get; }
        public Listener(WebHostLoopbackReceiver owner, LoopbackHandler handler, int port) { _owner = owner; Handler = handler; Port = port; }
        public void Close() { }
        public void Dispose() => _owner.Release(this);
    }
}
