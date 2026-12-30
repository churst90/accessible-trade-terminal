using AccessibleTrader.Core.Models;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.Services.Sharing;

/// <summary>What a command does to a linked tab (docs/SHARED_CHARTS_DESIGN.md).</summary>
public enum LinkedTabAccess
{
    /// <summary>The person's own view or their own app: cursor, zoom, panes, playback, speech,
    /// help, reading. Never changes the tab's saved form, so it works on every linked tab.</summary>
    View,
    /// <summary>Changes the tab's saved form: chart, chart type, scale, indicators, drawings.
    /// Refused on a read-only tab; on a helper's remote tab it reaches the other person's chart.</summary>
    ChartChange,
    /// <summary>The person's own account, money, keys, settings, scripts, data or sharing. Works on
    /// a read-only tab (it is the viewer's own); refused on a helper's remote tab, so nothing a
    /// helper does there can look like it acts for the person being helped (Cody, 2026-12-29: "no
    /// sending of trading commands in the dashboard or the go bar be it live or paper").</summary>
    NotOnRemote,
    /// <summary>Adds a script's output to whatever tab is in front: refused on a read-only tab
    /// (the next update from its owner would wipe it) and on a remote one (a helper's script
    /// never runs on someone else's chart).</summary>
    NotOnLinked,
    /// <summary>Next and previous tab: on a helper's remote tab they move among the other
    /// person's chart tabs (Cody, 2026-12-29: "move between all of sam's tabs").</summary>
    TabSwitch,
}

/// <summary>
/// Every <see cref="SystemCommand"/> filed under one <see cref="LinkedTabAccess"/>. An
/// allow-list in the sense that matters: a command reaches a remote tab only if it is filed as
/// View, ChartChange or TabSwitch here, and a new command filed nowhere fails
/// <c>LinkedTabCommandsTests</c> rather than defaulting to anything.
/// </summary>
public static class LinkedTabCommands
{
    private static readonly SystemCommand[] ChartChanges =
    {
        SystemCommand.OpenProperties, SystemCommand.OpenIndicators, SystemCommand.OpenDrawingTools,
        SystemCommand.ToggleHeikinAshi, SystemCommand.ToggleLogScale, SystemCommand.TogglePriceInvert,
        SystemCommand.ToggleIndicatorVisibility, SystemCommand.ShowAllComponents, SystemCommand.ToggleHeatmap,
        SystemCommand.AddReferenceLevel,
        SystemCommand.ShowCandleChart, SystemCommand.ShowHeikinAshiChart, SystemCommand.ShowLineChart,
        SystemCommand.ShowAreaChart, SystemCommand.ShowRenkoChart, SystemCommand.ShowBrickSettings,
        SystemCommand.ShowRangeBarsChart, SystemCommand.ShowLineBreakChart, SystemCommand.ShowKagiChart,
        SystemCommand.ShowPointFigureChart, SystemCommand.ShowBarsChart, SystemCommand.ShowHollowCandleChart,
        SystemCommand.ShowBaselineChart, SystemCommand.ShowHighLowChart, SystemCommand.ShowHlcAreaChart,
        SystemCommand.ShowVolumeCandleChart,
        SystemCommand.ShowRegularScale, SystemCommand.ShowPercentScale, SystemCommand.ShowIndexedScale,
        SystemCommand.DrawTrend, SystemCommand.DrawHorizontal, SystemCommand.DrawVertical, SystemCommand.DrawChannel,
        SystemCommand.DrawFibonacci, SystemCommand.DrawLabel, SystemCommand.DrawFibExtension,
        SystemCommand.DrawRectangle, SystemCommand.DrawGannFan, SystemCommand.DrawRiskReward,
        SystemCommand.DrawAnchoredVwap, SystemCommand.DrawMeasure, SystemCommand.DrawGannBox,
        SystemCommand.DrawPitchfork, SystemCommand.DrawAngleFib,
        SystemCommand.RemoveSelectedSeries, SystemCommand.ConfirmCoordinateEntry,
        SystemCommand.OpenDrawingContextMenu,
        SystemCommand.ChangeProvider, SystemCommand.ChangeSymbol, SystemCommand.ChangeTimeframe,
        SystemCommand.LoadChart, SystemCommand.ApplyIndicatorTemplate,
        SystemCommand.UndoChartEdit, SystemCommand.RedoChartEdit,
        // Alt+C and Alt+L only move focus to a toolbar list, but a read-only tab has no such list
        // and the lists exist on a remote tab only to change the other person's chart.
        SystemCommand.FocusChartTypeSelect, SystemCommand.FocusPriceScaleSelect,
        SystemCommand.NudgeAnchorEarlier, SystemCommand.NudgeAnchorLater, SystemCommand.NudgeAnchorUp,
        SystemCommand.NudgeAnchorDown, SystemCommand.SnapAnchorToBar,
    };

    private static readonly SystemCommand[] NotOnRemoteTab =
    {
        SystemCommand.OpenSettings, SystemCommand.OpenBrailleSettings, SystemCommand.OpenApiKeys,
        SystemCommand.OpenTradingDashboard, SystemCommand.OpenOrderBook,
        SystemCommand.QuickArmRisk1, SystemCommand.QuickArmRisk2, SystemCommand.QuickArmRisk3,
        SystemCommand.QuickSetStop, SystemCommand.QuickPlaceLimit, SystemCommand.QuickPlaceMarket,
        SystemCommand.QuickDisarm, SystemCommand.QuickArmStatus,
        SystemCommand.TypedBuy, SystemCommand.TypedSell, SystemCommand.TypedFlat,
        SystemCommand.OpenAlerts, SystemCommand.OpenStrategies, SystemCommand.OpenSoundDesigner, SystemCommand.OpenJournal,
        SystemCommand.OpenMyData, SystemCommand.OpenWatchlist, SystemCommand.OpenAIAnalyst,
        SystemCommand.SaveWorkspace, SystemCommand.LoadWorkspace, SystemCommand.SaveIndicatorTemplate,
        SystemCommand.ShareChart, SystemCommand.OpenWallet, SystemCommand.OpenWithdraw,
    };

    private static readonly SystemCommand[] NotOnLinkedTab =
    {
        SystemCommand.OpenCustomScripts, SystemCommand.OpenPineScript,
    };

    private static readonly SystemCommand[] TabSwitches =
    {
        SystemCommand.SwitchTabNext, SystemCommand.SwitchTabPrev,
    };

    private static Dictionary<SystemCommand, LinkedTabAccess> Build()
    {
        var d = new Dictionary<SystemCommand, LinkedTabAccess>();
        foreach (var c in ChartChanges) d.Add(c, LinkedTabAccess.ChartChange);
        foreach (var c in NotOnRemoteTab) d.Add(c, LinkedTabAccess.NotOnRemote);
        foreach (var c in NotOnLinkedTab) d.Add(c, LinkedTabAccess.NotOnLinked);
        foreach (var c in TabSwitches) d.Add(c, LinkedTabAccess.TabSwitch);
        foreach (var c in Views) d.Add(c, LinkedTabAccess.View);
        return d;
    }

    /// <summary>The commands that only read or move the person's own view. Listed one by one,
    /// not "everything else", so a new command is filed on purpose.</summary>
    private static readonly SystemCommand[] Views =
    {
        SystemCommand.None, SystemCommand.OpenObjectTree, SystemCommand.OpenAssetDossier, SystemCommand.OpenHelp,
        SystemCommand.OpenLevelReport, SystemCommand.OpenScriptDrawings, SystemCommand.OpenScriptTables,
        SystemCommand.OpenMarketEventCalendar, SystemCommand.MarketPulse, SystemCommand.MarketPulseDetail,
        SystemCommand.WhatChanged, SystemCommand.OpenGoBar, SystemCommand.SpeakFundingNow,
        SystemCommand.ReplayToggle, SystemCommand.ReplayStepForward, SystemCommand.ReplayStepBack, SystemCommand.ReplayPlayPause,
        SystemCommand.ContextSummary, SystemCommand.MonitoringStatus, SystemCommand.ChartFocus, SystemCommand.ToggleFocusMode,
        SystemCommand.ToggleSpeech, SystemCommand.ToggleSonification, SystemCommand.ToggleEventSpeech,
        SystemCommand.ToggleEarcons, SystemCommand.ToggleBraille, SystemCommand.ToggleNarration,
        SystemCommand.NavLeft, SystemCommand.NavRight, SystemCommand.NavUp, SystemCommand.NavDown,
        SystemCommand.NavHome, SystemCommand.NavEnd, SystemCommand.NavPageUp, SystemCommand.NavPageDown,
        SystemCommand.NavLeftJump, SystemCommand.NavRightJump, SystemCommand.NavPatternPrev, SystemCommand.NavPatternNext,
        SystemCommand.NavEventNext, SystemCommand.NavEventPrev, SystemCommand.NavHeadlineNext, SystemCommand.NavHeadlinePrev,
        SystemCommand.OpenNewsList, SystemCommand.MorningBrief,
        SystemCommand.ToggleChartPatterns, SystemCommand.ToggleHeadlines, SystemCommand.ToggleMarketEvents,
        SystemCommand.CyclePatternFocus, SystemCommand.ClearPatternFocus,
        SystemCommand.ZoomIn, SystemCommand.ZoomOut, SystemCommand.PanLeft, SystemCommand.PanRight,
        SystemCommand.JumpToLatest, SystemCommand.GranularityUp, SystemCommand.GranularityDown,
        SystemCommand.PlayChart, SystemCommand.PlaySeries, SystemCommand.PlayComponent, SystemCommand.PlayPause,
        SystemCommand.PlayStop, SystemCommand.PlaySpeedUp, SystemCommand.PlaySpeedDown,
        SystemCommand.VolCompUp, SystemCommand.VolCompDown, SystemCommand.VolSeriesUp, SystemCommand.VolSeriesDown,
        SystemCommand.VolChartUp, SystemCommand.VolChartDown,
        // Muting and narrating are how the person LISTENS, not what the chart shows: their own.
        SystemCommand.ToggleIndicatorAudio, SystemCommand.UnmuteAllComponents, SystemCommand.ClearAllNarration,
        SystemCommand.SelectNextSeries, SystemCommand.SelectPrevSeries, SystemCommand.DetailedPointSummary,
        SystemCommand.CancelDrawing, SystemCommand.CloseModal, SystemCommand.RefreshData,
        // A new tab or the tab bar is the person's own; closing is decided in CommandDispatcher.
        SystemCommand.AddTab, SystemCommand.CloseTab, SystemCommand.FocusTabBar,
        SystemCommand.NavPaneNext, SystemCommand.NavPanePrev, SystemCommand.NavComponentInPaneNext,
        SystemCommand.NavComponentInPanePrev, SystemCommand.SpeakChartLayout, SystemCommand.SpeakPaneInfo,
        SystemCommand.CycleDrawingAnchor,
        SystemCommand.RemoteAssist, SystemCommand.RemoteSwitch, SystemCommand.SharedChartLog,
        SystemCommand.CopySharedChart, SystemCommand.ReportSharedChart,
    };

    // Last of the static fields on purpose: C# initialises them in the order written, and
    // Build reads every list above.
    private static readonly Dictionary<SystemCommand, LinkedTabAccess> Filed = Build();

    /// <summary>How <paramref name="command"/> is filed, or null when it is filed nowhere (which
    /// <c>LinkedTabCommandsTests</c> forbids; callers treat null as refused).</summary>
    public static LinkedTabAccess? Access(SystemCommand command) =>
        Filed.TryGetValue(command, out var a) ? a : null;

    /// <summary>Every filed command, for the guard test.</summary>
    public static IReadOnlyDictionary<SystemCommand, LinkedTabAccess> All => Filed;

    /// <summary>What a read-only shared tab says to anything that would change it.</summary>
    public static string ReadOnlySentence(TabLink link) =>
        $"Read only. This is {Workspace.TabLabel.Possessive(link.PersonName)} chart. Press Ctrl+Alt+Shift+D to copy it to your charts.";

    /// <summary>
    /// Null when <paramref name="command"/> may run on a tab with <paramref name="link"/>,
    /// otherwise what to say instead. A tab with no link, or the owner's own shared tab, refuses
    /// nothing. TabSwitch on a remote tab is allowed here: the caller sends it to the other chart.
    /// </summary>
    public static string? Refusal(SystemCommand command, TabLink? link)
    {
        if (link is null || link.Role == TabLinkRole.SharedOwner) return null;
        var access = Access(command);
        string who = Workspace.TabLabel.Possessive(link.PersonName);
        if (link.Role == TabLinkRole.SharedViewer)
        {
            if (command == SystemCommand.ShareChart)
                return $"This is {who} chart. Copy it to your charts first to share it.";
            return access is LinkedTabAccess.ChartChange or LinkedTabAccess.NotOnLinked or null
                ? ReadOnlySentence(link)
                : null;
        }
        // RemoteHelper
        if (command == SystemCommand.CloseTab)
            return "This tab closes when remote assistance ends. Press Ctrl+Alt+R to end it.";
        return access is LinkedTabAccess.NotOnRemote or LinkedTabAccess.NotOnLinked or null
            ? $"{who} chart only takes chart changes from a helper. Press Ctrl+Alt+Shift+R for your own chart."
            : null;
    }
}
