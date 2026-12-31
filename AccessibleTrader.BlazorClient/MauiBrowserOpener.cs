using AccessibleTrader.Core.Services.Account;

namespace AccessibleTrader.BlazorClient;

/// <summary>Opens the person's default browser through MAUI. False if the system could not.</summary>
public sealed class MauiBrowserOpener : IBrowserOpener
{
    public async Task<bool> OpenAsync(Uri address)
    {
        if (address.Scheme != Uri.UriSchemeHttps && address.Scheme != Uri.UriSchemeHttp) return false;
        try
        {
            return await Microsoft.Maui.ApplicationModel.Browser.Default
                .OpenAsync(address, Microsoft.Maui.ApplicationModel.BrowserLaunchMode.External);
        }
        catch { return false; }
    }
}
