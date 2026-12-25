using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies;

internal sealed partial class SimulatedBroker
{
    /// <summary>
    /// An entry in a one-cancels-all group has filled. <see cref="OcaType.Cancel"/>: the rest of
    /// the group is cancelled. <see cref="OcaType.Reduce"/>: each of the rest shrinks by what
    /// filled, and is cancelled when nothing is left of it. The type is the filled entry's own.
    /// </summary>
    private void OcaAfterEntry(PendingEntry filled, double qty)
    {
        var group = filled.Order.OcaGroup;
        if (string.IsNullOrEmpty(group)) return;

        foreach (var other in _pending.Where(p => p.Order.OcaGroup == group && p != filled).ToList())
        {
            // TradingView: market orders of one cancel group that fill on the same bar all fill
            // (the second reverses the first at the same price); only orders still resting are
            // cancelled. A market order still pending here was given on the same bar as this one.
            if (filled.Order.OcaType == OcaType.Cancel)
            {
                if (_fill.Rules == FillRules.TradingView && other.Order.Kind == OrderKind.Market) continue;
                RemovePending(other);
                continue;
            }

            other.Reduced += qty;
            double? size = other.Order.Quantity
                ?? (_props.SizeMode == SizeMode.FixedQuantity ? _props.SizeValue : null);
            if (size is double s && s - other.Reduced <= Services.Trading.ManagedExitRules.QuantityEpsilon)
                RemovePending(other);
        }
    }

    /// <summary>
    /// An exit has filled. The rest of its group is cancelled, except the same exit given to
    /// another entry (an exit with no entry named covers each entry separately). An exit order has
    /// no group type of its own, so a group of exits always cancels.
    /// </summary>
    private void OcaAfterExit(ExitLeg filled)
    {
        var group = filled.Spec.OcaGroup;
        if (string.IsNullOrEmpty(group)) return;
        _legs.RemoveAll(l => l.Spec.OcaGroup == group && l.Spec.Id != filled.Spec.Id);
    }
}
