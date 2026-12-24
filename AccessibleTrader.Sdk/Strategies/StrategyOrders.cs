using AccessibleTrader.Sdk.Plugins;

namespace AccessibleTrader.Sdk.Strategies;

/// <summary>How an entry is priced. Neither price set is a market order.</summary>
public enum OrderKind { Market, Limit, Stop, StopLimit }

/// <summary>What a fill does to the other orders of its one-cancels-all group.</summary>
public enum OcaType
{
    /// <summary>The others are cancelled.</summary>
    Cancel,
    /// <summary>The others shrink by the quantity that filled, and are cancelled when nothing is left. TradingView's "reduce".</summary>
    Reduce,
}

/// <summary>
/// An order that opens, adds to or reverses a position. A null <see cref="Quantity"/> means "use
/// the strategy's default size property". Giving the same <see cref="Id"/> again while the first
/// order is still waiting replaces it.
///
/// <para>Same side as the open position: the entry adds to it while the count of open entries is
/// under <see cref="StrategyProperties.PyramidingLimit"/>, otherwise it is skipped and the result
/// says so. The id need not be new: with a limit of 2, "Long" given twice is two open entries both
/// named "Long", as TradingView does. Opposite side: the whole position is closed and the new entry
/// opened, both at the one fill (a reversal), whatever the pyramiding limit.</para>
/// </summary>
/// <param name="Limit">The most a buy will pay, the least a sell will take. Waits until the market reaches it.</param>
/// <param name="Stop">Triggers when the market trades through it, then fills as a market order. With <paramref name="Limit"/> as well, it is a stop-limit: the stop triggers, then the limit waits.</param>
/// <param name="OcaGroup">One-cancels-all group. <paramref name="OcaType"/> says what a fill does to the rest of it.</param>
public sealed record EntryOrder(
    string Id, OrderSide Side, double? Quantity,
    double? Limit, double? Stop,
    string? OcaGroup = null, string? Comment = null,
    OcaType OcaType = OcaType.Cancel)
{
    public OrderKind Kind =>
        Limit.HasValue && Stop.HasValue ? OrderKind.StopLimit
        : Limit.HasValue ? OrderKind.Limit
        : Stop.HasValue ? OrderKind.Stop
        : OrderKind.Market;
}

/// <summary>
/// Protective and profit-taking orders for an entry. The same <see cref="Id"/> again replaces the
/// exit that is still waiting.
///
/// <para><b>Which entry.</b> <see cref="FromEntry"/> names one entry. Null or empty means every
/// entry that is open or waiting when the exit is given, each covered separately.</para>
///
/// <para><b>Prices.</b> A level is given either as a price (<see cref="ProfitPrice"/>,
/// <see cref="LossPrice"/>) or as a distance from the entry's own fill price
/// (<see cref="ProfitDistance"/>, <see cref="LossDistance"/>), in price units and always positive;
/// the distance form is worked out when the entry fills, so it can be given before it does. When
/// both forms are given for one level the price wins.</para>
///
/// <para><b>Size.</b> <see cref="Quantity"/> when given, otherwise <see cref="Portion"/> of the
/// entry's INITIAL quantity, rounded as the replay always has. Never more than is left.</para>
///
/// <para><b>Three shapes.</b> An order with a profit level AND a loss level or trail is a bracket:
/// both legs cover the same size, and when one fills the other is gone. An order with only a profit
/// level is one rung of a take-profit ladder. An order with only a loss level or trail is the
/// protective order: with <see cref="Portion"/> 1 and no <see cref="Quantity"/> it covers whatever
/// is left of the entry after rungs fill; <see cref="AfterFirstTarget"/> says what happens to it
/// when the first rung fills (today's managed exits; nothing moves unless asked).</para>
/// </summary>
public sealed record ExitOrder(
    string Id, string FromEntry,
    double? ProfitPrice, double? LossPrice,
    TrailSpec? Trail, double Portion = 1.0,
    string? OcaGroup = null,
    StopAdjustOnTp1 AfterFirstTarget = StopAdjustOnTp1.None,
    double? Quantity = null,
    double? ProfitDistance = null,
    double? LossDistance = null,
    string? Comment = null);

/// <summary>
/// A trailing stop. <see cref="OffsetPrice"/> is how far the stop sits behind the best price since
/// it started trailing, in price units. It starts trailing once the market reaches
/// <see cref="ActivationPrice"/>, or moves <see cref="ActivationDistance"/> in the trade's favour
/// from the entry's fill; with neither it trails from the fill. <see cref="AtrMultiple"/> instead
/// trails by ATR, today's managed form.
/// </summary>
public sealed record TrailSpec(
    double? ActivationPrice, double? OffsetPrice, double? AtrMultiple, int AtrPeriod = 14,
    double? ActivationDistance = null);

/// <summary>
/// Close at the next open (or at this bar's close with <see cref="StrategyProperties.FillOnBarClose"/>).
/// <see cref="FromEntry"/> names the entry to close; null closes the whole position. The size is
/// <see cref="Quantity"/> when given, otherwise <see cref="Portion"/> of what is open.
/// <see cref="Reason"/> names the exit row.
/// </summary>
public sealed record CloseOrder(string Id, double Portion = 1.0, string? Reason = null,
    string? FromEntry = null, double? Quantity = null);

/// <summary>Removes a waiting entry or exit with this id. A filled order is not affected.</summary>
public sealed record CancelOrder(string Id);
