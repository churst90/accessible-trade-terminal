using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace AccessibleTrader.Core.Services.Account;

/// <summary>Which of the app's own pages the browser is shown after the website sends it back.</summary>
public enum CallbackPage { SignedIn, Cancelled, DidNotFinish, AlreadyUsed }

/// <summary>What the website put in the callback's address. Never logged, never spoken.</summary>
public sealed record LoopbackCallback(string? Code, string? Error, string? State);

/// <summary>Decides what a callback means (checks the state, trades the code) and names the page to show.</summary>
public delegate Task<CallbackPage> LoopbackHandler(LoopbackCallback callback);

/// <summary>A place on this computer that waits for the one callback. Dispose closes it.</summary>
public interface ILoopbackListener : IDisposable
{
    /// <summary>The port the website is told to send the browser back to, on 127.0.0.1.</summary>
    int Port { get; }
}

/// <summary>
/// Receives the browser's return to <c>http://127.0.0.1:PORT/account/callback</c> (RFC 8252). One
/// listener takes ONE callback, hands it to the handler, shows the page the handler names, and
/// closes. The MAUI head uses <see cref="TcpLoopbackReceiver"/>; the desktop WebHost answers on its
/// own loopback server instead. Tests give a fake.
/// </summary>
public interface ILoopbackReceiver
{
    ILoopbackListener Listen(LoopbackHandler handler);
}

/// <summary>Opens the user's browser at an address. False when it could not be done.</summary>
public interface IBrowserOpener
{
    Task<bool> OpenAsync(Uri address);
}

/// <summary>
/// The pages the app itself shows at the end of a browser sign-in (docs/PAGE_DESIGN_BRIEF.md): plain
/// standalone HTML, no external files, nothing cached, no referrer, and the callback's address
/// (which carries the one-time code) is replaced in the history as soon as the page loads.
/// </summary>
public static class LoopbackPages
{
    public const string CallbackPath = "/account/callback";

    private const string ReplaceScript = "history.replaceState(null,'','" + CallbackPath + "');";

    /// <summary>The headers every callback page carries.</summary>
    public static IReadOnlyList<KeyValuePair<string, string>> Headers { get; } = new KeyValuePair<string, string>[]
    {
        new("Cache-Control", "no-store"),
        new("Pragma", "no-cache"),
        new("Referrer-Policy", "no-referrer"),
        new("X-Content-Type-Options", "nosniff"),
        new("X-Frame-Options", "DENY"),
        new("Content-Security-Policy",
            "default-src 'none'; style-src 'unsafe-inline'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'; "
            + "script-src 'sha256-" + Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(ReplaceScript))) + "'"),
    };

    public static (string Heading, string Body) Words(CallbackPage page) => page switch
    {
        CallbackPage.SignedIn => ("Signed in", "You can close this tab and go back to Accessible Trade Terminal."),
        CallbackPage.Cancelled => ("Sign-in cancelled",
            "You chose not to allow Accessible Trade Terminal. Nothing was changed. Start signing in from the app to try again."),
        CallbackPage.AlreadyUsed => ("This sign-in link was already used", "Go back to the app."),
        _ => ("Sign-in did not finish", "Go back to the app and try again. If it keeps happening, use the code option."),
    };

    public static string Html(CallbackPage page)
    {
        var (heading, body) = Words(page);
        return "<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\">"
            + "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">"
            + "<meta name=\"referrer\" content=\"no-referrer\">"
            + "<title>" + heading + " - Accessible Trade Terminal</title>"
            + "<script>" + ReplaceScript + "</script></head>"
            + "<body><main><h1 tabindex=\"-1\" autofocus>" + heading + "</h1><p>" + body + "</p></main></body></html>";
    }

    /// <summary>Reads the three values a callback carries from a query string (with or without the leading ?).</summary>
    public static LoopbackCallback ParseQuery(string? query)
    {
        string? code = null, error = null, state = null;
        foreach (string pair in (query ?? "").TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = pair.IndexOf('=');
            string key = Decode(eq < 0 ? pair : pair[..eq]);
            string value = eq < 0 ? "" : Decode(pair[(eq + 1)..]);
            switch (key)
            {
                case "code": code ??= value; break;
                case "error": error ??= value; break;
                case "state": state ??= value; break;
            }
        }
        return new LoopbackCallback(code, error, state);
    }

    private static string Decode(string s)
    {
        try { return Uri.UnescapeDataString(s.Replace('+', ' ')); }
        catch (UriFormatException) { return ""; }
    }
}

/// <summary>
/// A one-shot web server on <b>127.0.0.1</b> only, on a port the system picks. It answers GET
/// <c>/account/callback</c> once and then closes; anything else it is asked gets a bare 404 and does
/// not use up the one callback. Written on sockets rather than <c>HttpListener</c> because that
/// cannot bind port 0 (the port is the whole point of "ephemeral") and on Windows asks for a URL
/// reservation for some prefixes.
/// </summary>
public sealed class TcpLoopbackReceiver : ILoopbackReceiver
{
    public ILoopbackListener Listen(LoopbackHandler handler) => new Listener(handler);

    private sealed class Listener : ILoopbackListener
    {
        private readonly TcpListener _tcp;
        private readonly LoopbackHandler _handler;
        private readonly CancellationTokenSource _stop = new();

        public int Port { get; }

        public Listener(LoopbackHandler handler)
        {
            _handler = handler;
            _tcp = new TcpListener(IPAddress.Loopback, 0);
            _tcp.Start(4);
            Port = ((IPEndPoint)_tcp.LocalEndpoint).Port;
            _ = Task.Run(AcceptAsync);
        }

        private async Task AcceptAsync()
        {
            try
            {
                while (!_stop.IsCancellationRequested)
                {
                    using var client = await _tcp.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
                    if (await ServeAsync(client).ConfigureAwait(false)) break;
                }
            }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) { }
            catch (SocketException) { }
            finally { Dispose(); }
        }

        /// <summary>True once the one callback has been answered.</summary>
        private async Task<bool> ServeAsync(TcpClient client)
        {
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(5));
                var stream = client.GetStream();
                string head = await ReadHeadAsync(stream, timeout.Token).ConfigureAwait(false);
                string line = head.Split("\r\n", 2)[0];
                string[] parts = line.Split(' ');
                if (parts.Length < 2 || parts[0] != "GET")
                {
                    await WriteAsync(stream, "404 Not Found", "", timeout.Token).ConfigureAwait(false);
                    return false;
                }
                int q = parts[1].IndexOf('?');
                string path = q < 0 ? parts[1] : parts[1][..q];
                if (path != LoopbackPages.CallbackPath)
                {
                    await WriteAsync(stream, "404 Not Found", "", timeout.Token).ConfigureAwait(false);
                    return false;
                }
                CallbackPage page;
                try { page = await _handler(LoopbackPages.ParseQuery(q < 0 ? "" : parts[1][q..])).ConfigureAwait(false); }
                catch { page = CallbackPage.DidNotFinish; }
                await WriteAsync(stream, "200 OK", LoopbackPages.Html(page), timeout.Token).ConfigureAwait(false);
                return true;
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or SocketException or InvalidDataException)
            {
                return false;
            }
        }

        private static async Task<string> ReadHeadAsync(NetworkStream stream, CancellationToken ct)
        {
            var buf = new byte[8192];
            int n = 0;
            while (n < buf.Length)
            {
                int read = await stream.ReadAsync(buf.AsMemory(n), ct).ConfigureAwait(false);
                if (read == 0) break;
                n += read;
                if (Encoding.ASCII.GetString(buf, 0, n).Contains("\r\n\r\n", StringComparison.Ordinal)) break;
            }
            if (n == 0) throw new InvalidDataException("empty request");
            return Encoding.ASCII.GetString(buf, 0, n);
        }

        private static async Task WriteAsync(NetworkStream stream, string status, string body, CancellationToken ct)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(body);
            var head = new StringBuilder("HTTP/1.1 ").Append(status).Append("\r\n");
            if (body.Length > 0) head.Append("Content-Type: text/html; charset=utf-8\r\n");
            foreach (var h in LoopbackPages.Headers) head.Append(h.Key).Append(": ").Append(h.Value).Append("\r\n");
            head.Append("Content-Length: ").Append(bytes.Length).Append("\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(Encoding.ASCII.GetBytes(head.ToString()), ct).ConfigureAwait(false);
            await stream.WriteAsync(bytes, ct).ConfigureAwait(false);
            await stream.FlushAsync(ct).ConfigureAwait(false);
        }

        public void Dispose()
        {
            try { _stop.Cancel(); } catch (ObjectDisposedException) { }
            try { _tcp.Stop(); } catch (SocketException) { }
        }
    }
}
