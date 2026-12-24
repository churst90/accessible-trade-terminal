using AccessibleTrader.Sdk.Plugins;

namespace AccessibleTrader.Sdk.Strategies;

/// <summary>How an entry is priced. Neither price set is a market order.</summary>
public enum OrderKind { Market, Limit, Stop, StopLimit }

/// <summary>
/// An order that opens (or adds to) a position. A null <see cref="Quantity"/> means "use the
/// strategy's default size property". Giving the same <see cref="Id"/> again while the first
/// order is still waiting replaces it.
/// </summary>
/// <param name="Limit">The most a buy will pay, the least a sell will take. Waits until the market reaches it.</param>
/// <param name="Stop">Triggers when the market trades through it, then fills as a market order.</param>
/// <param name="OcaGroup">One-cancels-all: when one order of a group fills, the others in it are cancelled.</param>
public sealed record EntryOrder(
    string Id, OrderSide Side, double? Quantity,
    double? Limit, double? Stop,
    string? OcaGroup = null, string? Comment = null)
{
    public OrderKind Kind =>
        Limit.HasValue && Stop.HasValue ? OrderKind.StopLimit
        : Limit.HasValue ? OrderKind.Limit
        : Stop.HasValue ? OrderKind.Stop
        : OrderKind.Market;
}

/// <summary>
/// Protective and profit-taking orders for an entry.
///
/// <para>An order with a <see cref="ProfitPrice"/> is one rung of a take-profit ladder; its
/// <see cref="Portion"/> is a fraction of the position's INITIAL quantity. An order with no
/// profit price is the protective order: <see cref="LossPrice"/> is the stop, <see cref="Trail"/>
/// the trailing rule, and <see cref="AfterFirstTarget"/> says what happens to the stop when the
/// first rung fills.</para>
/// </summary>
public sealed record ExitOrder(
    string Id, string FromEntry,
    double? ProfitPrice, double? LossPrice,
    TrailSpec? Trail, double Portion = 1.0,
    string? OcaGroup = null,
    StopAdjustOnTp1 AfterFirstTarget = StopAdjustOnTp1.MoveToBreakeven);

/// <summary>A trailing stop. Step 3 runs the ATR form only; the price forms arrive with Pine.</summary>
public sealed record TrailSpec(double? ActivationPrice, double? OffsetPrice, double? AtrMultiple, int AtrPeriod = 14);

/// <summary>Close <see cref="Portion"/> of the position at the next open. <see cref="Reason"/> names the exit row.</summary>
public sealed record CloseOrder(string Id, double Portion = 1.0, string? Reason = null);

public sealed record CancelOrder(string Id);
