namespace AccessibleTrader.Core.Services.Sharing;

/// <summary>
/// The website's shared charts and remote assistance, as the keys reach them
/// (docs/SHARED_CHARTS_DESIGN.md). Registered by the hosted terminal only; the download has
/// none, and <see cref="Input.CommandDispatcher"/> then says the commands are website only.
/// </summary>
public interface ILinkedCharts
{
    /// <summary>Ctrl+Alt+R: open remote assistance, or end the session that is running.</summary>
    /// <summary>
    /// True where remote assistance exists (the website). The desktop app shares charts but has no remote
    /// assistance, so its toolbar and commands leave it out.
    /// </summary>
    bool CanRemoteAssist { get; }

    void RemoteAssist();
    /// <summary>Ctrl+Alt+Shift+R: between your own chart and the remote one.</summary>
    void RemoteSwitch();
    /// <summary>Share the front tab, or show its link and Stop sharing when it is shared.</summary>
    void Share();
    /// <summary>Who changed the front shared tab, what, and when.</summary>
    void ShowLog();
    /// <summary>Copy the shared tab being followed into a tab of your own.</summary>
    void CopyToMyCharts();
    /// <summary>Report the shared chart being followed to the site's owner.</summary>
    void Report() { }
    /// <summary>On a helper's remote tab: bring the other person's next (+1) or previous (-1)
    /// chart tab to the front of their screen and of this one.</summary>
    void RemoteTabStep(int delta);
}
