using AccessibleTrader.Core.Services.Workspace;

namespace AccessibleTrader.Core.Services.Sharing;

/// <summary>The front tab's share, as the owner's Share dialog shows it.</summary>
/// <param name="Link">The address anyone can open.</param>
/// <param name="ChangedAt">When the chart last changed (what viewers see as "Last changed").</param>
/// <param name="Viewers">How many people are viewing it now; never who.</param>
/// <param name="LeftOut">Series of this tab that do not cross ("My script").</param>
public sealed record LinkedSharePanel(string Link, DateTimeOffset ChangedAt, int Viewers, IReadOnlyList<string> LeftOut);

/// <summary>The front tab's shared chart when this page follows it, as the viewer strip shows it.</summary>
/// <param name="OwnerName">Who shares it.</param>
/// <param name="ChangedAt">When it last changed.</param>
/// <summary>The outcome of <see cref="ILinkedChartsPanel.PrepareShareAsync"/>: a sentence that stopped it, or the check to act on.</summary>
public sealed record SharePrepared(string? Problem, ShareCheckResult? Check);

public sealed record LinkedFollowPanel(string OwnerName, DateTimeOffset ChangedAt, bool OwnerOffline = false,
    bool ConnectionLost = false, bool Refused = false);

/// <summary>The lines about a followed shared chart's state, the same in the strip and in speech.</summary>
public static class SharedChartLines
{
    public static string Offline(string owner) => $"{TabLabel.Possessive(owner)} app is offline. This chart updates when it is back.";
    public static string BackOnline(string owner) => $"{TabLabel.Possessive(owner)} app is back online.";
    public const string ConnectionLost = "Lost the connection to the shared chart. Reconnecting.";
    public const string Reconnected = "Shared chart reconnected.";
    public const string Refused = "The shared chart could not be updated. It shows the last good version.";
    public const string UpToDate = "The shared chart is up to date again.";
    public static string StoppedBehind(string owner) => $"{owner} stopped sharing a chart you have open in another tab.";
    public const string NoLongerAvailable = "This shared chart is no longer available.";
    public const string KeptNoUpdate = "The tab keeps what you have seen, but it cannot update.";
    public const string CannotUpdate = "It keeps what you have seen, but it cannot update.";
}

/// <summary>What opening a shared chart's link did, and the sentence to say about it.</summary>
/// <param name="Opened">True when a read-only tab follows it now (or one already did).</param>
/// <param name="Said">The opening line, or why no tab was opened.</param>
public sealed record SharedOpen(bool Opened, string Said);

/// <summary>What sending a report did: <paramref name="Sent"/> closes the dialog; otherwise the
/// dialog stays open with <paramref name="Said"/> shown.</summary>
public sealed record SharedReportOutcome(bool Sent, string Said);

/// <summary>One line of a shared chart's update log, in the server's words.</summary>
public sealed record LinkedLogEntry(DateTimeOffset At, string Sentence);

/// <summary>Where this page is in remote assistance.</summary>
public enum RemoteStage
{
    /// <summary>Nothing running.</summary>
    None,
    /// <summary>Asking for help: an ID to give, no helper yet.</summary>
    WaitingForHelper,
    /// <summary>Asking for help: a helper gave the ID, and this side must allow or deny.</summary>
    AllowOrDeny,
    /// <summary>Helping: the ID was accepted, waiting for the other person to allow it.</summary>
    WaitingForAllow,
    /// <summary>Running.</summary>
    Connected,
}

/// <summary>The tabs of the person helped, as the helper's tab bar shows them while that person's
/// chart is in front (Cody 2026-12-29: "ctrl alt shift t then press the number of the tab they want
/// or use the arrows").</summary>
/// <param name="Owner">Their name without the account id ("Sam").</param>
/// <param name="Names">Each tab's name, in order ("ETHUSDT 4h").</param>
/// <param name="Front">The tab in front on their screen, or the one just chosen while it gets there.</param>
public sealed record RemoteTabList(string Owner, IReadOnlyList<string> Names, int Front)
{
    private bool Named => !string.IsNullOrWhiteSpace(Owner);

    /// <summary>"Sam's tabs", or "Their tabs" without a name: the caption and every message say the same.</summary>
    public string Caption => Named ? $"{Workspace.TabLabel.Possessive(Owner)} tabs" : "Their tabs";

    /// <summary>"Sam's", or "their", inside a sentence.</summary>
    public string Whose => Named ? Workspace.TabLabel.Possessive(Owner) : "their";

    /// <summary>"Sam has only 4 tabs." / "They have only 4 tabs."</summary>
    public string OnlyHas => (Named ? $"{Owner} has" : "They have") + (Names.Count == 1 ? " only 1 tab." : $" only {Names.Count} tabs.");

    /// <summary>"Sam is already on tab 2: X." / "They are already on tab 2: X."</summary>
    public string AlreadyOn(int index) => (Named ? $"{Owner} is" : "They are") + $" already on tab {index + 1}: {Names[index]}.";

    /// <summary>"Tab 3 is no longer open. Sam's tabs updated."</summary>
    public string NoLongerOpen(int index) => $"Tab {index + 1} is no longer open. {Caption} updated.";

    /// <summary>"Sam closed a tab. Now on tab 1: X." / "They closed a tab. ..."</summary>
    public string ClosedATab => $"{(Named ? Owner : "They")} closed a tab. Now on tab {Front + 1}: {Names[Front]}.";

    /// <summary>Insert or Delete on their tabs.</summary>
    public string OnlyTheyOpenOrClose => Named
        ? $"Only {Owner} can open or close their tabs."
        : "Only the person you are helping can open or close their tabs.";
}

/// <summary>Remote assistance as the dialogs show it.</summary>
/// <param name="Stage">Where it is.</param>
/// <param name="Helping">True on the helper's side.</param>
/// <param name="Id">The ID as shown ("K7M4-QP2X"), on the side that asked.</param>
/// <param name="SpokenId">The same, letter by letter ("K 7 M 4, Q P 2 X").</param>
/// <param name="Other">The other person with the end of their account id ("Cody (…7f3a)").</param>
/// <param name="People">On the helper's side, each person being helped, in the order they joined.</param>
public sealed record RemotePanel(RemoteStage Stage, bool Helping, string? Id, string? SpokenId, string? Other,
    IReadOnlyList<RemotePerson>? People = null)
{
    public static readonly RemotePanel Off = new(RemoteStage.None, false, null, null, null);

    /// <summary>The people being helped; empty on the side that asked.</summary>
    public IReadOnlyList<RemotePerson> Helped => People ?? Array.Empty<RemotePerson>();
}

/// <summary>One person a helper is helping (or waiting to help): <paramref name="Name"/> with the end of
/// their account id ("Sam (…4b2c)"), <paramref name="Short"/> without it ("Sam").</summary>
public sealed record RemotePerson(string SessionId, string Name, string Short, RemoteStage Stage);

/// <summary>
/// What the website's Share, update log and Remote assistance dialogs use
/// (docs/SHARED_CHARTS_DESIGN.md, piece 5). Registered by the hosted terminal only, next to
/// <see cref="ILinkedCharts"/>; a dialog that finds none is never opened.
/// Every method answers on the page's own circuit; a refusal comes back as the sentence to say.
/// </summary>
public interface ILinkedChartsPanel
{
    /// <summary>Something the dialogs show changed (a viewer came, the helper connected).</summary>
    event Action? Changed;

    /// <summary>The front tab's share when this person shares it, otherwise null.</summary>
    LinkedSharePanel? FrontShare { get; }

    /// <summary>A name for the front tab ("BTCUSDT 1h on kraken").</summary>
    string FrontLabel { get; }

    /// <summary>Series of the front tab that would not be shared.</summary>
    IReadOnlyList<string> FrontLeftOut { get; }

    /// <summary>Starts sharing the front tab. Null when it worked, otherwise why not.</summary>
    Task<string?> StartSharingAsync();

    /// <summary>
    /// True when the Share dialog offers "What to include" and a warning step before sharing (the desktop
    /// app). The website shares as it always did and leaves this false.
    /// </summary>
    bool HasShareOptions => false;

    /// <summary>What sharing the front chart would include and warn about, for these options. Pure: says nothing, changes nothing.</summary>
    ShareCheckResult? CheckShare(ShareOptions options) => null;

    /// <summary>
    /// Everything that can stop a share before the warning step, in order: nobody signed in, the sharing
    /// service unreachable, then the chart check. A problem is shown and said by the panel itself.
    /// </summary>
    Task<SharePrepared> PrepareShareAsync(ShareOptions options) => Task.FromResult(new SharePrepared(null, null));

    /// <summary>Starts sharing with these options (after any warning was confirmed).</summary>
    Task<string?> StartSharingAsync(ShareOptions options) => StartSharingAsync();

    /// <summary>Stops sharing the front tab: the link stops working.</summary>
    void StopSharing();

    /// <summary>A new link for the front tab; the old one stops working. Null when it worked.</summary>
    Task<string?> NewLinkAsync();

    /// <summary>The front tab's shared chart when this page follows it read only, otherwise null.</summary>
    LinkedFollowPanel? FrontFollowed { get; }

    /// <summary>
    /// Opens a shared chart's link (piece 6): a read-only tab in front that follows the owner's
    /// changes. Nothing is said here; startup says <see cref="SharedOpen.Said"/> in its greeting.
    /// </summary>
    Task<SharedOpen> OpenShareAsync(string shareId);

    /// <summary>The reasons the Report dialog offers, in order.</summary>
    IReadOnlyList<string> ReportReasons => new[] { "Spam", "Misleading", "Abusive", "Other" };

    /// <summary>Reports the shared chart in front to the site's owner (never to the chart's owner).</summary>
    Task<SharedReportOutcome> ReportAsync(string reason, string? details) =>
        Task.FromResult(new SharedReportOutcome(false, "Reports are on the website only."));

    /// <summary>The front tab's update log, oldest first; empty when it is not shared or followed.</summary>
    IReadOnlyList<LinkedLogEntry> FrontLog();

    /// <summary>
    /// The page's saved tabs are back (startup, after the session resumes or not). A restored
    /// shared tab whose share ended stops being shared; a share of this person's that no tab
    /// carries any more, here or on another open page, stops: its tab is gone.
    /// </summary>
    void TabsRestored() { }

    /// <summary>Remote assistance as it stands.</summary>
    RemotePanel Remote { get; }

    /// <summary>Ask for help: a new ID. Null when it worked, otherwise why not.</summary>
    Task<string?> AskForHelpAsync();

    /// <summary>Give the other person's ID. The sentence to say, worked or not.</summary>
    Task<string> HelpAsync(string typedId);

    /// <summary>The asker's answer to a helper.</summary>
    void Answer(bool allow);

    /// <summary>Ends remote assistance, or cancels the request or the ID.</summary>
    void EndRemote();

    /// <summary>Ends remote assistance with one person the page is helping.</summary>
    void EndRemote(string sessionId) => EndRemote();

    /// <summary>The other person's tabs while the helper has their chart in front; null otherwise,
    /// and the tab bar shows the helper's own.</summary>
    RemoteTabList? RemoteTabs => null;

    /// <summary>The helper chose the other person's tab <paramref name="index"/> (0-based) on the tab
    /// bar: it comes to the front on their screen, and its chart comes here.</summary>
    void RemoteTabGo(int index) { }
}

/// <summary>Opens the Share dialog for the front tab.</summary>
public sealed record OpenShareDialogEvent;

/// <summary>Opens the front tab's update log.</summary>
public sealed record OpenSharedChartLogEvent;

/// <summary>Opens the Report dialog for the shared chart in front.</summary>
public sealed record OpenReportSharedChartEvent;

/// <summary>Opens the Remote assistance dialog (also when a helper asks to be allowed).</summary>
/// <param name="ConfirmEnd">Open on "End remote assistance?" (Ctrl+Alt+R or the End button while it runs).</param>
public sealed record OpenRemoteAssistEvent(bool ConfirmEnd = false, string? SessionId = null);
