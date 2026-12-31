using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AccessibleTrader.Core.Services.Account;

/// <summary>
/// Opens the person's default browser. The address goes to the system as ONE argument (never through
/// a shell), so the <c>&amp;</c> between query values cannot be taken as a command separator. A test run
/// sets ACCESSIBLETRADER_NO_DESKTOP_OUTPUT=1 and nothing opens.
/// </summary>
public sealed class SystemBrowserOpener : IBrowserOpener
{
    public Task<bool> OpenAsync(Uri address)
    {
        if (Environment.GetEnvironmentVariable("ACCESSIBLETRADER_NO_DESKTOP_OUTPUT") == "1")
            return Task.FromResult(false);
        if (address.Scheme != Uri.UriSchemeHttps && address.Scheme != Uri.UriSchemeHttp)
            return Task.FromResult(false);
        try
        {
            ProcessStartInfo info;
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                info = new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true };
            else
            {
                info = new ProcessStartInfo(RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? "open" : "xdg-open")
                { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
                info.ArgumentList.Add(address.AbsoluteUri);
            }
            using var p = Process.Start(info);
            return Task.FromResult(p != null);
        }
        catch
        {
            return Task.FromResult(false);
        }
    }
}
