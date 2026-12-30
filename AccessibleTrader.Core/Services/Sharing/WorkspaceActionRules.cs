using AccessibleTrader.Core.Models;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.Services.Sharing
{
    /// <summary>What a workspace action does to the tab it runs on, for a read-only shared tab.</summary>
    public enum WorkspaceActionAccess
    {
        /// <summary>The person editing the chart: its type, scale, series, levels, drawings. The
        /// store refuses these on a read-only shared tab.</summary>
        ChartChange,
        /// <summary>Everything else: loading and updating data, moving around the chart, how the
        /// person listens, their own settings, tabs, and what the app itself computes.</summary>
        Allowed,
    }

    /// <summary>
    /// Every <see cref="WorkspaceAction"/> filed on purpose, in the spirit of
    /// <see cref="LinkedTabCommands"/>: a new action filed nowhere fails
    /// <c>WorkspaceActionRulesTests</c> rather than defaulting to allowed. The store asks
    /// <see cref="ChangesChart"/> before it reduces anything on a read-only shared tab
    /// (docs/SHARED_CHARTS_DESIGN.md, "The store refuses too").
    /// </summary>
    public static class WorkspaceActionRules
    {
        private static readonly Type[] ChartChanges =
        {
            typeof(ToggleHideAction), typeof(RestoreAllComponentsAction),
            typeof(ToggleHeikinAshiAction), typeof(SetChartStyleAction), typeof(SetRenkoSettingsAction),
            typeof(SetPriceScaleAction), typeof(ToggleLogScaleAction),
            typeof(TogglePriceInvertAction), typeof(SetPriceInvertedAction),
            typeof(AddSeriesAction), typeof(RemoveSeriesAction), typeof(AddLevelAction), typeof(RemoveLevelAction),
            typeof(UpdateSeriesAction),
            typeof(EnterCoordinateEntryAction), typeof(SetCoordinateEntryAnchorAction),
        };

        private static readonly Type[] Allowed =
        {
            // Loading and what the app works out from the data: nobody asked for these.
            typeof(SetIdentityAction), typeof(ChangeModeAction), typeof(UpdateDataAction), typeof(SetProviderContextAction),
            typeof(UpdateSeriesDataAction), typeof(UpdateSeriesZoneBandsAction), typeof(UpdateSeriesParametersAction),
            typeof(RequestInitializationStatusAction), typeof(SetDataStatusAction), typeof(LiveTickObservedAction),
            typeof(MarkFeedStaleAction), typeof(SetRestoredLoadAction), typeof(ReplaceTabSeriesAction),
            // The person's own view: cursor, zoom, pan, focus, panes, replay.
            typeof(NavigateAction), typeof(SetCursorAction), typeof(PanAction), typeof(ZoomAction), typeof(WheelZoomAction),
            typeof(JumpToLatestAction), typeof(AdjustGranularityAction), typeof(NavigateRelativeAction),
            typeof(WorkspacePanEvent), typeof(WorkspaceZoomEvent),
            typeof(SelectSeriesAction), typeof(SetPrimarySeriesIdAction), typeof(SelectComponentAction),
            typeof(SelectBinAction), typeof(SetInteractionContextAction),
            typeof(ResizePaneAction), typeof(SetPaneHeightRatiosAction), typeof(SetReplayModeAction),
            typeof(ExitCoordinateEntryAction),
            // How the person listens: theirs, as LinkedTabCommands files the keys.
            typeof(AdjustPlaybackSpeedAction), typeof(SetPlaybackSpeedAction), typeof(SetPlaybackAction), typeof(TogglePauseAction),
            typeof(ToggleSpeechAction), typeof(ToggleSonificationAction), typeof(ToggleEventSpeechAction),
            typeof(ToggleEarconsAction), typeof(ToggleMuteAction), typeof(ToggleNarrationAction),
            typeof(ClearAllNarrationAction), typeof(SetLevelAudibleAction),
            typeof(AdjustChartVolumeAction), typeof(AdjustVolumeAction),
            // Their own settings, and their tabs (a guest's tab limit is the store's own check).
            typeof(UpdateSettingsAction),
            typeof(AddTabAction), typeof(CloseTabAction), typeof(SwitchTabAction), typeof(OpenLinkedTabAction),
            typeof(SetTabLinkAction), typeof(ClearTabLinksAction),
        };

        private static readonly Dictionary<Type, WorkspaceActionAccess> Filed = Build();

        private static Dictionary<Type, WorkspaceActionAccess> Build()
        {
            var d = new Dictionary<Type, WorkspaceActionAccess>();
            foreach (var t in ChartChanges) d.Add(t, WorkspaceActionAccess.ChartChange);
            foreach (var t in Allowed) d.Add(t, WorkspaceActionAccess.Allowed);
            return d;
        }

        /// <summary>Every filed action type, for the guard test.</summary>
        public static IReadOnlyDictionary<Type, WorkspaceActionAccess> All => Filed;

        /// <summary>
        /// True when <paramref name="action"/>, run on <paramref name="state"/>, is a person editing
        /// the chart. An action filed nowhere counts as an edit (refused, never silently let by).
        /// Three are decided by what they carry: "show all" un-hides but "unmute all" does not; the
        /// chart's own series (candles, price, volume, heatmap) come and go with the data; and a
        /// series list handed back as it was is the app refreshing a label.
        /// </summary>
        public static bool ChangesChart(WorkspaceAction action, WorkspaceState state)
        {
            if (!Filed.TryGetValue(action.GetType(), out var access)) return true;
            if (access == WorkspaceActionAccess.Allowed) return false;
            return action switch
            {
                RestoreAllComponentsAction r => r.Unhide,
                AddSeriesAction a => !SeriesManagementService.IsCoreCode(a.Series.Config.IndicatorCode),
                RemoveSeriesAction r => state.ActiveSeries.FirstOrDefault(s => s.Id == r.SeriesId) is not { } s
                                        || !SeriesManagementService.IsCoreCode(s.Config.IndicatorCode),
                UpdateSeriesAction u => !ReferenceEquals(u.Series, state.ActiveSeries),
                _ => true,
            };
        }

        /// <summary>True while a read-only shared tab is in front.</summary>
        public static bool IsReadOnly(WorkspaceState state) => state.ActiveTabLink is { Role: TabLinkRole.SharedViewer };

        /// <summary>
        /// For a caller about to change the chart and then say so: when a read-only shared tab is in
        /// front, says why not (once, through <see cref="LinkedRefusalVoice"/>) and returns true. The
        /// store refuses the same changes itself, so this is only so nobody hears "removed" after
        /// the store has said "read only".
        /// </summary>
        public static bool RefuseIfReadOnly(IWorkspaceStore store, IEventBus bus)
        {
            if (store.State.ActiveTabLink is not { Role: TabLinkRole.SharedViewer } link) return false;
            LinkedRefusalVoice.Say(bus, LinkedTabCommands.ReadOnlySentence(link), DateTime.UtcNow);
            return true;
        }
    }
}
