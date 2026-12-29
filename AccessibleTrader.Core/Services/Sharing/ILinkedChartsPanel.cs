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
public sealed record LinkedFollowPanel(string OwnerName, DateTimeOffset ChangedAt);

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

/// <summary>Remote assistance as the dialogs show it.</summary>
/// <param name="Stage">Where it is.</param>
/// <param name="Helping">True on the helper's side.</param>
/// <param name="Id">The ID as shown ("K7M4-QP2X"), on the side that asked.</param>
/// <param name="SpokenId">The same, letter by letter ("K 7 M 4, Q P 2 X").</param>
/// <param name="Other">The other person with the end of their account id ("Cody (…7f3a)").</param>
public sealed record RemotePanel(RemoteStage Stage, bool Helping, string? Id, string? SpokenId, string? Other)
{
    public static readonly RemotePanel Off = new(RemoteStage.None, false, null, null, null);
}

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
}

/// <summary>Opens the Share dialog for the front tab.</summary>
public sealed record OpenShareDialogEvent;

/// <summary>Opens the front tab's update log.</summary>
public sealed record OpenSharedChartLogEvent;

/// <summary>Opens the Report dialog for the shared chart in front.</summary>
public sealed record OpenReportSharedChartEvent;

/// <summary>Opens the Remote assistance dialog (also when a helper asks to be allowed).</summary>
/// <param name="ConfirmEnd">Open on "End remote assistance?" (Ctrl+Alt+R or the End button while it runs).</param>
public sealed record OpenRemoteAssistEvent(bool ConfirmEnd = false);
