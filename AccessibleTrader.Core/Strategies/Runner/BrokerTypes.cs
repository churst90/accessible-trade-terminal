using AccessibleTrader.Sdk.Strategies;
using AccessibleTrader.Sdk.Plugins;

namespace AccessibleTrader.Core.Strategies;

/// <summary>One open entry and what is left of it. The position is the sum of the lots.</summary>
internal sealed class Lot
{
    public required string Id;
    public OrderSide Side;
    public double EntryPrice;
    public double InitialQty;
    public double Remaining;
    public DateTime Time;
    public int BarIndex;
    public string? Comment;
    public double EntryCommission;
    public double Carry;
    public int CarryThrough = -1;
    public double? InitialStop;     // never moves: R is measured against the risk taken at entry
    public IReadOnlyDictionary<string, double>? Snapshot;
    public int PositionId;
    public int NoExitBar = -1;      // a resting entry that filled inside this bar is not stopped out on it (7.1 item 7)
    // How far the price has gone for and against the lot from its entry, per unit, at the points it has
    // passed (negative when it never went that way; minus infinity before the first point), and whether
    // a bar's close has been marked since it opened (SimulatedBroker.Extremes.cs).
    public double Favourable = double.NegativeInfinity;
    public double Adverse = double.NegativeInfinity;
    public bool Marked;
    // Under the TradingView rules, the first point of its fill bar's path (open, nearer extreme, other
    // extreme, close) the price reached after the lot filled: 1 at the open, 4 at the close.
    public int PathFrom = 1;
    // What the lot's own exits have filled, from whichever trades first in, first out took it from.
    public double ExitedOwn;
}

/// <summary>An entry that is waiting: a market order for the next open, or a resting limit, stop or stop-limit.</summary>
internal sealed class PendingEntry
{
    public required EntryOrder Order;
    public IReadOnlyDictionary<string, double>? Snapshot;
    public int Seq;
    public bool StopTriggered;     // a stop-limit whose stop has fired and whose limit now rests
    public double Reduced;         // what an OCA reduce took off its size
    public bool Modified;          // TradingView: a market entry given again under its id before it filled
    public double Reversing;       // TradingView: the other side's position when it was given, added to its size
}

/// <summary>
/// One exit order attached to one entry (a lot, or a waiting entry until it fills). It fills once:
/// the whole order is gone after a fill, which is what makes a bracket "one fills the other is gone".
/// </summary>
internal sealed class ExitLeg
{
    public required ExitOrder Spec;
    public int Seq;
    public Lot? Lot;
    public PendingEntry? Waiting;

    public double? Profit;          // a price, resolved when the entry fills
    public double? Loss;            // the stop now in force: moves with breakeven and trails
    public bool Moved;              // the stop has been adjusted after a target (once)

    // Trailing
    public bool Trailing;           // a price trail is running
    public double? Activation;
    public double TrailBest;

    public bool HasProfitSpec => Spec.ProfitPrice.HasValue || Spec.ProfitDistance.HasValue;
    public bool HasStopSpec => Spec.LossPrice.HasValue || Spec.LossDistance.HasValue || Spec.Trail != null;
    public bool IsBracket => HasProfitSpec && HasStopSpec;
    public bool IsRung => HasProfitSpec && !HasStopSpec;
    public bool IsProtective => !HasProfitSpec;
    /// <summary>Today's managed form: an ATR trail that starts once the first target has filled.</summary>
    public bool IsManagedAtr =>
        Spec.AfterFirstTarget == StopAdjustOnTp1.TrailByAtr && Spec.Trail?.AtrMultiple != null;
    public string? Group => Spec.OcaGroup;
}
