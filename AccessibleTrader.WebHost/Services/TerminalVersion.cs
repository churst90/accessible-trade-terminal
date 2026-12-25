using AccessibleTrader.Core.Services.Updates;

namespace AccessibleTrader.WebHost.Services;

/// <summary>
/// The version this server runs, as the page and <c>/healthz</c> both state it. After an update the
/// starter brings the new server up with <c>--no-launch</c>, so the browser tab the user had open
/// is still the old page: reconnect.js asks <c>/healthz</c> for this header and reloads once it
/// differs from the page's <c>terminal-version</c> meta (docs/UPDATER_DESIGN.md section 4).
/// </summary>
public static class TerminalVersion
{
    public const string Header = "X-Terminal-Version";

    /// <summary>"2.19.0", or empty when the build carries no version.</summary>
    public static readonly string Text = UpdateVersion.Running(typeof(TerminalVersion).Assembly)?.ToString() ?? "";
}
