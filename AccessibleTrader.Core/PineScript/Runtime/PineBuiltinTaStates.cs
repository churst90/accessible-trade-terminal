namespace AccessibleTrader.Core.PineScript.Runtime;

/// <summary>Committed non-na source values, one per bar that contributed, oldest first.</summary>
internal sealed class NonNaState : IPineRollbackState, IPineBarState
{
    public List<double> Values = new();
    private bool _pendingValid;
    private double _pendingValue;

    public void SetCurrent(double value)
    {
        _pendingValid = !double.IsNaN(value);
        _pendingValue = value;
    }

    public void CommitBar()
    {
        if (_pendingValid)
        {
            Values.Add(_pendingValue);
            if (Values.Count > 2 * PineLimits.MaxHistory)
                Values.RemoveRange(0, Values.Count - PineLimits.MaxHistory);
        }
        _pendingValid = false;
    }

    public object Snapshot() => new NonNaState
    {
        Values = new List<double>(Values),
        _pendingValid = _pendingValid,
        _pendingValue = _pendingValue,
    };

    public void Restore(object snapshot)
    {
        var other = (NonNaState)snapshot;
        Values.Clear();
        Values.AddRange(other.Values);
        _pendingValid = other._pendingValid;
        _pendingValue = other._pendingValue;
    }
}

internal sealed class PairNonNaState : IPineRollbackState, IPineBarState
{
    public List<double> First = new();
    public List<double> Second = new();
    private bool _pendingValid;
    private double _first;
    private double _second;

    public void SetCurrent(double first, double second)
    {
        _pendingValid = !double.IsNaN(first) && !double.IsNaN(second);
        _first = first;
        _second = second;
    }

    public void CommitBar()
    {
        if (_pendingValid)
        {
            First.Add(_first);
            Second.Add(_second);
            if (First.Count > 2 * PineLimits.MaxHistory)
            {
                int remove = First.Count - PineLimits.MaxHistory;
                First.RemoveRange(0, remove);
                Second.RemoveRange(0, remove);
            }
        }
        _pendingValid = false;
    }

    public object Snapshot() => new PairSnapshot(
        new List<double>(First), new List<double>(Second), _pendingValid, _first, _second);

    public void Restore(object snapshot)
    {
        var other = (PairSnapshot)snapshot;
        First.Clear();
        First.AddRange(other.First);
        Second.Clear();
        Second.AddRange(other.Second);
        _pendingValid = other.PendingValid;
        _first = other.FirstValue;
        _second = other.SecondValue;
    }

    private sealed record PairSnapshot(
        List<double> First, List<double> Second, bool PendingValid, double FirstValue, double SecondValue);
}

internal sealed class RsiState : IPineRollbackState, IPineBarState
{
    public SeriesState Up = new() { SkipNa = true };
    public SeriesState Down = new() { SkipNa = true };
    public double PrevSource = double.NaN;
    private bool _pending;
    private double _pendingSource;

    public void SetCurrent(double source)
    {
        _pending = true;
        _pendingSource = source;
    }

    public void CommitBar()
    {
        Up.CommitBar();
        Down.CommitBar();
        if (_pending)
        {
            PrevSource = _pendingSource;
            _pending = false;
        }
    }

    public object Snapshot() => new RsiSnapshot(
        Up.Snapshot(), Down.Snapshot(), PrevSource, _pending, _pendingSource);

    public void Restore(object snapshot)
    {
        var other = (RsiSnapshot)snapshot;
        Up.Restore(other.Up);
        Down.Restore(other.Down);
        PrevSource = other.PrevSource;
        _pending = other.Pending;
        _pendingSource = other.PendingSource;
    }

    private sealed record RsiSnapshot(object Up, object Down, double PrevSource, bool Pending, double PendingSource);
}

internal sealed class MacdState : IPineRollbackState, IPineBarState
{
    public SeriesState Fast = new() { SkipNa = true };
    public SeriesState Slow = new() { SkipNa = true };
    public SeriesState Signal = new() { SkipNa = true };

    public void CommitBar()
    {
        Fast.CommitBar();
        Slow.CommitBar();
        Signal.CommitBar();
    }

    public object Snapshot() => new MacdSnapshot(Fast.Snapshot(), Slow.Snapshot(), Signal.Snapshot());

    public void Restore(object snapshot)
    {
        var other = (MacdSnapshot)snapshot;
        Fast.Restore(other.Fast);
        Slow.Restore(other.Slow);
        Signal.Restore(other.Signal);
    }

    private sealed record MacdSnapshot(object Fast, object Slow, object Signal);
}

internal sealed class BarsSinceState : IPineRollbackState, IPineBarState
{
    public bool HasTrue;
    public int BarsSince;
    private bool _pending;
    private bool _pendingTrue;

    public void SetCurrent(bool condition)
    {
        _pending = true;
        _pendingTrue = condition;
    }

    public void CommitBar()
    {
        if (!_pending) return;
        _pending = false;
        if (_pendingTrue)
        {
            HasTrue = true;
            BarsSince = 0;
        }
        else if (HasTrue)
        {
            BarsSince++;
        }
    }

    public object Snapshot() => new BarsSinceSnapshot(HasTrue, BarsSince, _pending, _pendingTrue);

    public void Restore(object snapshot)
    {
        var other = (BarsSinceSnapshot)snapshot;
        HasTrue = other.HasTrue;
        BarsSince = other.BarsSince;
        _pending = other.Pending;
        _pendingTrue = other.PendingTrue;
    }

    private sealed record BarsSinceSnapshot(bool HasTrue, int BarsSince, bool Pending, bool PendingTrue);
}

internal sealed class HmaState : IPineRollbackState, IPineBarState
{
    public SeriesState Source = new();
    public SeriesState Outer = new();

    public void CommitBar()
    {
        Source.CommitBar();
        Outer.CommitBar();
    }

    public object Snapshot() => new HmaSnapshot(Source.Snapshot(), Outer.Snapshot());

    public void Restore(object snapshot)
    {
        var other = (HmaSnapshot)snapshot;
        Source.Restore(other.Source);
        Outer.Restore(other.Outer);
    }

    private sealed record HmaSnapshot(object Source, object Outer);
}

internal sealed class KcState : IPineRollbackState, IPineBarState
{
    public SeriesState Basis = new() { SkipNa = true };
    public SeriesState Range = new() { SkipNa = true };

    public void CommitBar()
    {
        Basis.CommitBar();
        Range.CommitBar();
    }

    public object Snapshot() => new KcSnapshot(Basis.Snapshot(), Range.Snapshot());

    public void Restore(object snapshot)
    {
        var other = (KcSnapshot)snapshot;
        Basis.Restore(other.Basis);
        Range.Restore(other.Range);
    }

    private sealed record KcSnapshot(object Basis, object Range);
}

internal sealed class CciState : IPineRollbackState, IPineBarState
{
    public SeriesState Values = new();
    public double Prev = double.NaN;
    private bool _pending;
    private double _pendingPrev;

    public void SetResult(bool updated, double value)
    {
        _pending = true;
        _pendingPrev = updated ? value : Prev;
    }

    public void CommitBar()
    {
        Values.CommitBar();
        if (_pending)
        {
            Prev = _pendingPrev;
            _pending = false;
        }
    }

    public object Snapshot() => new CciSnapshot(Values.Snapshot(), Prev, _pending, _pendingPrev);

    public void Restore(object snapshot)
    {
        var other = (CciSnapshot)snapshot;
        Values.Restore(other.Values);
        Prev = other.Prev;
        _pending = other.Pending;
        _pendingPrev = other.PendingPrev;
    }

    private sealed record CciSnapshot(object Values, double Prev, bool Pending, double PendingPrev);
}

internal sealed class CmoState : IPineRollbackState, IPineBarState
{
    public NonNaState Up = new();
    public NonNaState Down = new();
    public double PrevSource = double.NaN;
    private bool _pending;
    private double _pendingSource;

    public void SetSource(double source) { _pending = true; _pendingSource = source; }

    public void CommitBar()
    {
        Up.CommitBar();
        Down.CommitBar();
        if (_pending) { PrevSource = _pendingSource; _pending = false; }
    }

    public object Snapshot() => new CmoSnapshot(Up.Snapshot(), Down.Snapshot(), PrevSource, _pending, _pendingSource);

    public void Restore(object snapshot)
    {
        var o = (CmoSnapshot)snapshot;
        Up.Restore(o.Up);
        Down.Restore(o.Down);
        PrevSource = o.PrevSource;
        _pending = o.Pending;
        _pendingSource = o.PendingSource;
    }

    private sealed record CmoSnapshot(object Up, object Down, double PrevSource, bool Pending, double PendingSource);
}

internal sealed class TsiState : IPineRollbackState, IPineBarState
{
    public SeriesState LongMomentum = new() { SkipNa = true };
    public SeriesState LongAbs = new() { SkipNa = true };
    public SeriesState ShortMomentum = new() { SkipNa = true };
    public SeriesState ShortAbs = new() { SkipNa = true };
    public double PrevSource = double.NaN;
    private bool _pending;
    private double _pendingSource;

    public void SetSource(double source) { _pending = true; _pendingSource = source; }

    public void CommitBar()
    {
        LongMomentum.CommitBar();
        LongAbs.CommitBar();
        ShortMomentum.CommitBar();
        ShortAbs.CommitBar();
        if (_pending) { PrevSource = _pendingSource; _pending = false; }
    }

    public object Snapshot() => new TsiSnapshot(LongMomentum.Snapshot(), LongAbs.Snapshot(),
        ShortMomentum.Snapshot(), ShortAbs.Snapshot(), PrevSource, _pending, _pendingSource);

    public void Restore(object snapshot)
    {
        var o = (TsiSnapshot)snapshot;
        LongMomentum.Restore(o.LongMomentum);
        LongAbs.Restore(o.LongAbs);
        ShortMomentum.Restore(o.ShortMomentum);
        ShortAbs.Restore(o.ShortAbs);
        PrevSource = o.PrevSource;
        _pending = o.Pending;
        _pendingSource = o.PendingSource;
    }

    private sealed record TsiSnapshot(object LongMomentum, object LongAbs, object ShortMomentum,
        object ShortAbs, double PrevSource, bool Pending, double PendingSource);
}

internal sealed class DmiState : IPineRollbackState, IPineBarState
{
    public SeriesState Tr = new() { SkipNa = true };
    public SeriesState Plus = new() { SkipNa = true };
    public SeriesState Minus = new() { SkipNa = true };
    public SeriesState Dx = new() { SkipNa = true };
    public double PrevHigh = double.NaN;
    public double PrevLow = double.NaN;
    private bool _pending;
    private double _pendingHigh;
    private double _pendingLow;

    public void SetCurrent(double high, double low)
    {
        _pending = true;
        _pendingHigh = high;
        _pendingLow = low;
    }

    public void CommitBar()
    {
        Tr.CommitBar();
        Plus.CommitBar();
        Minus.CommitBar();
        Dx.CommitBar();
        if (_pending)
        {
            PrevHigh = _pendingHigh;
            PrevLow = _pendingLow;
            _pending = false;
        }
    }

    public object Snapshot() => new DmiSnapshot(Tr.Snapshot(), Plus.Snapshot(), Minus.Snapshot(), Dx.Snapshot(),
        PrevHigh, PrevLow, _pending, _pendingHigh, _pendingLow);

    public void Restore(object snapshot)
    {
        var o = (DmiSnapshot)snapshot;
        Tr.Restore(o.Tr);
        Plus.Restore(o.Plus);
        Minus.Restore(o.Minus);
        Dx.Restore(o.Dx);
        PrevHigh = o.PrevHigh;
        PrevLow = o.PrevLow;
        _pending = o.Pending;
        _pendingHigh = o.PendingHigh;
        _pendingLow = o.PendingLow;
    }

    private sealed record DmiSnapshot(object Tr, object Plus, object Minus, object Dx,
        double PrevHigh, double PrevLow, bool Pending, double PendingHigh, double PendingLow);
}

internal sealed class RunningExtremeState : IPineRollbackState, IPineBarState
{
    public double Best = double.NaN;
    private bool _pending;
    private double _pendingBest;

    public void SetCurrent(double best) { _pending = true; _pendingBest = best; }

    public void CommitBar()
    {
        if (_pending) { Best = _pendingBest; _pending = false; }
    }

    public object Snapshot() => new ExtremeSnapshot(Best, _pending, _pendingBest);

    public void Restore(object snapshot)
    {
        var o = (ExtremeSnapshot)snapshot;
        Best = o.Best;
        _pending = o.Pending;
        _pendingBest = o.PendingBest;
    }

    private sealed record ExtremeSnapshot(double Best, bool Pending, double PendingBest);
}

internal sealed class CumulativeState : IPineRollbackState, IPineBarState
{
    public bool HasValue;
    public double Sum;
    private bool _pending;
    private bool _pendingValid;
    private double _pendingValue;

    public void SetCurrent(double value)
    {
        _pending = true;
        _pendingValid = !double.IsNaN(value);
        _pendingValue = value;
    }

    public void CommitBar()
    {
        if (!_pending) return;
        _pending = false;
        if (!_pendingValid) return;
        Sum = (HasValue ? Sum : 0) + _pendingValue;
        HasValue = true;
    }

    public object Snapshot() => new CumulativeSnapshot(HasValue, Sum, _pending, _pendingValid, _pendingValue);

    public void Restore(object snapshot)
    {
        var o = (CumulativeSnapshot)snapshot;
        HasValue = o.HasValue;
        Sum = o.Sum;
        _pending = o.Pending;
        _pendingValid = o.PendingValid;
        _pendingValue = o.PendingValue;
    }

    private sealed record CumulativeSnapshot(bool HasValue, double Sum, bool Pending, bool PendingValid, double PendingValue);
}

internal sealed class ValueWhenState : IPineRollbackState, IPineBarState
{
    public List<PineValue> Events = new();
    private bool _pending;
    private bool _pendingCondition;
    private PineValue _pendingSource;

    public void SetCurrent(bool condition, PineValue source)
    {
        _pending = true;
        _pendingCondition = condition;
        _pendingSource = source;
    }

    public void CommitBar()
    {
        if (!_pending) return;
        _pending = false;
        if (!_pendingCondition) return;
        Events.Add(_pendingSource);
        if (Events.Count > 2 * PineLimits.MaxHistory)
            Events.RemoveRange(0, Events.Count - PineLimits.MaxHistory);
    }

    public object Snapshot() => new ValueWhenSnapshot(new List<PineValue>(Events), _pending,
        _pendingCondition, _pendingSource);

    public void Restore(object snapshot)
    {
        var o = (ValueWhenSnapshot)snapshot;
        Events.Clear();
        Events.AddRange(o.Events);
        _pending = o.Pending;
        _pendingCondition = o.PendingCondition;
        _pendingSource = o.PendingSource;
    }

    private sealed record ValueWhenSnapshot(List<PineValue> Events, bool Pending,
        bool PendingCondition, PineValue PendingSource);
}

internal sealed class ScalarState : IPineRollbackState, IPineBarState
{
    public double Value = double.NaN;
    private bool _pending;
    private double _pendingValue;

    public void SetCurrent(double value) { _pending = true; _pendingValue = value; }

    public void CommitBar()
    {
        if (!_pending) return;
        Value = _pendingValue;
        _pending = false;
    }

    public object Snapshot() => new ScalarSnapshot(Value, _pending, _pendingValue);

    public void Restore(object snapshot)
    {
        var o = (ScalarSnapshot)snapshot;
        Value = o.Value;
        _pending = o.Pending;
        _pendingValue = o.PendingValue;
    }

    private sealed record ScalarSnapshot(double Value, bool Pending, double PendingValue);
}

internal sealed class VwapState : IPineRollbackState, IPineBarState
{
    public double SumPV;
    public double SumV;
    public double SumPV2;
    public bool Started;
    public int DayKey;
    private bool _pending;
    private double _pendingPV;
    private double _pendingV;
    private double _pendingPV2;
    private bool _pendingStarted;
    private int _pendingDay;

    public void SetCurrent(double sumPV, double sumV, double sumPV2, bool started, int dayKey)
    {
        _pending = true;
        _pendingPV = sumPV;
        _pendingV = sumV;
        _pendingPV2 = sumPV2;
        _pendingStarted = started;
        _pendingDay = dayKey;
    }

    public void CommitBar()
    {
        if (!_pending) return;
        SumPV = _pendingPV;
        SumV = _pendingV;
        SumPV2 = _pendingPV2;
        Started = _pendingStarted;
        DayKey = _pendingDay;
        _pending = false;
    }

    public object Snapshot() => new VwapSnapshot(SumPV, SumV, SumPV2, Started, DayKey,
        _pending, _pendingPV, _pendingV, _pendingPV2, _pendingStarted, _pendingDay);

    public void Restore(object snapshot)
    {
        var o = (VwapSnapshot)snapshot;
        SumPV = o.SumPV; SumV = o.SumV; SumPV2 = o.SumPV2; Started = o.Started; DayKey = o.DayKey;
        _pending = o.Pending; _pendingPV = o.PendingPV; _pendingV = o.PendingV;
        _pendingPV2 = o.PendingPV2; _pendingStarted = o.PendingStarted; _pendingDay = o.PendingDay;
    }

    private sealed record VwapSnapshot(double SumPV, double SumV, double SumPV2, bool Started, int DayKey,
        bool Pending, double PendingPV, double PendingV, double PendingPV2, bool PendingStarted, int PendingDay);
}

internal sealed class SarState : IPineRollbackState, IPineBarState
{
    public double Result = double.NaN;
    public double MaxMin = double.NaN;
    public double Acceleration = double.NaN;
    public bool IsBelow;
    private bool _pending;
    private double _pendingResult = double.NaN;
    private double _pendingMaxMin = double.NaN;
    private double _pendingAcceleration = double.NaN;
    private bool _pendingIsBelow;

    public void SetCurrent(double result, double maxMin, double acceleration, bool isBelow)
    {
        _pending = true;
        _pendingResult = result;
        _pendingMaxMin = maxMin;
        _pendingAcceleration = acceleration;
        _pendingIsBelow = isBelow;
    }

    public void CommitBar()
    {
        if (!_pending) return;
        Result = _pendingResult;
        MaxMin = _pendingMaxMin;
        Acceleration = _pendingAcceleration;
        IsBelow = _pendingIsBelow;
        _pending = false;
    }

    public object Snapshot() => new SarSnapshot(Result, MaxMin, Acceleration, IsBelow,
        _pending, _pendingResult, _pendingMaxMin, _pendingAcceleration, _pendingIsBelow);

    public void Restore(object snapshot)
    {
        var o = (SarSnapshot)snapshot;
        Result = o.Result; MaxMin = o.MaxMin; Acceleration = o.Acceleration; IsBelow = o.IsBelow;
        _pending = o.Pending; _pendingResult = o.PendingResult; _pendingMaxMin = o.PendingMaxMin;
        _pendingAcceleration = o.PendingAcceleration; _pendingIsBelow = o.PendingIsBelow;
    }

    private sealed record SarSnapshot(double Result, double MaxMin, double Acceleration, bool IsBelow,
        bool Pending, double PendingResult, double PendingMaxMin, double PendingAcceleration, bool PendingIsBelow);
}

internal sealed class SupertrendState : IPineRollbackState, IPineBarState
{
    public SeriesState Atr = new() { SkipNa = true };
    public double Lower = double.NaN;
    public double Upper = double.NaN;
    public double SuperTrend = double.NaN;
    public double Direction = double.NaN;
    private bool _pending;
    private double _pendingLower = double.NaN;
    private double _pendingUpper = double.NaN;
    private double _pendingSuperTrend = double.NaN;
    private double _pendingDirection = double.NaN;

    public void SetCurrent(double lower, double upper, double superTrend, double direction)
    {
        _pending = true;
        _pendingLower = lower;
        _pendingUpper = upper;
        _pendingSuperTrend = superTrend;
        _pendingDirection = direction;
    }

    public void CommitBar()
    {
        Atr.CommitBar();
        if (!_pending) return;
        Lower = _pendingLower;
        Upper = _pendingUpper;
        SuperTrend = _pendingSuperTrend;
        Direction = _pendingDirection;
        _pending = false;
    }

    public object Snapshot() => new SupertrendSnapshot(Atr.Snapshot(), Lower, Upper, SuperTrend, Direction,
        _pending, _pendingLower, _pendingUpper, _pendingSuperTrend, _pendingDirection);

    public void Restore(object snapshot)
    {
        var o = (SupertrendSnapshot)snapshot;
        Atr.Restore(o.Atr);
        Lower = o.Lower; Upper = o.Upper; SuperTrend = o.SuperTrend; Direction = o.Direction;
        _pending = o.Pending; _pendingLower = o.PendingLower; _pendingUpper = o.PendingUpper;
        _pendingSuperTrend = o.PendingSuperTrend; _pendingDirection = o.PendingDirection;
    }

    private sealed record SupertrendSnapshot(object Atr, double Lower, double Upper, double SuperTrend,
        double Direction, bool Pending, double PendingLower, double PendingUpper,
        double PendingSuperTrend, double PendingDirection);
}

internal sealed class PivotState : IPineRollbackState, IPineBarState
{
    public bool HasPrev;
    public double PrevHigh;
    public double PrevLow;
    public double PrevClose;
    public double PrevOpen;
    public bool CurStarted;
    public double CurHigh;
    public double CurLow;
    public double CurClose;
    public double CurOpen;
    public double[] LastLevels = Enumerable.Repeat(double.NaN, 11).ToArray();
    private bool _pending;
    private PivotState? _pendingState;

    public void SetCurrent(PivotState value)
    {
        _pending = true;
        _pendingState = value;
    }

    public void CommitBar()
    {
        if (!_pending || _pendingState is null) return;
        var s = _pendingState;
        HasPrev = s.HasPrev; PrevHigh = s.PrevHigh; PrevLow = s.PrevLow;
        PrevClose = s.PrevClose; PrevOpen = s.PrevOpen;
        CurStarted = s.CurStarted; CurHigh = s.CurHigh; CurLow = s.CurLow;
        CurClose = s.CurClose; CurOpen = s.CurOpen;
        LastLevels = (double[])s.LastLevels.Clone();
        _pending = false;
        _pendingState = null;
    }

    public PivotState Copy() => new()
    {
        HasPrev = HasPrev, PrevHigh = PrevHigh, PrevLow = PrevLow, PrevClose = PrevClose, PrevOpen = PrevOpen,
        CurStarted = CurStarted, CurHigh = CurHigh, CurLow = CurLow, CurClose = CurClose, CurOpen = CurOpen,
        LastLevels = (double[])LastLevels.Clone(),
    };

    public object Snapshot() => new PivotSnapshot(Copy(), _pending, _pendingState?.Copy());

    public void Restore(object snapshot)
    {
        var o = (PivotSnapshot)snapshot;
        var s = o.State;
        HasPrev = s.HasPrev; PrevHigh = s.PrevHigh; PrevLow = s.PrevLow;
        PrevClose = s.PrevClose; PrevOpen = s.PrevOpen;
        CurStarted = s.CurStarted; CurHigh = s.CurHigh; CurLow = s.CurLow;
        CurClose = s.CurClose; CurOpen = s.CurOpen;
        LastLevels = (double[])s.LastLevels.Clone();
        _pending = o.Pending;
        _pendingState = o.PendingState?.Copy();
    }

    private sealed record PivotSnapshot(PivotState State, bool Pending, PivotState? PendingState);
}


internal sealed class BarIndexedNonNaState : IPineRollbackState, IPineBarState
{
    public List<double> Values = new();
    public List<int> Bars = new();
    private bool _pendingValid;
    private double _pendingValue;
    private int _pendingBar;

    public void SetCurrent(double value, int barIndex)
    {
        _pendingValid = !double.IsNaN(value);
        _pendingValue = value;
        _pendingBar = barIndex;
    }

    public void CommitBar()
    {
        if (_pendingValid)
        {
            Values.Add(_pendingValue);
            Bars.Add(_pendingBar);
            if (Values.Count > 2 * PineLimits.MaxHistory)
            {
                int remove = Values.Count - PineLimits.MaxHistory;
                Values.RemoveRange(0, remove);
                Bars.RemoveRange(0, remove);
            }
        }
        _pendingValid = false;
    }

    public object Snapshot() => new BarIndexedSnapshot(Values.ToList(), Bars.ToList(),
        _pendingValid, _pendingValue, _pendingBar);

    public void Restore(object snapshot)
    {
        var other = (BarIndexedSnapshot)snapshot;
        Values.Clear(); Values.AddRange(other.Values);
        Bars.Clear(); Bars.AddRange(other.Bars);
        _pendingValid = other.PendingValid;
        _pendingValue = other.PendingValue;
        _pendingBar = other.PendingBar;
    }

    private sealed record BarIndexedSnapshot(List<double> Values, List<int> Bars,
        bool PendingValid, double PendingValue, int PendingBar);
}

internal sealed class CorrelationState : IPineRollbackState, IPineBarState
{
    public NonNaState X = new();
    public NonNaState Y = new();
    public NonNaState XX = new();
    public NonNaState YY = new();
    public NonNaState XY = new();

    public void CommitBar()
    {
        X.CommitBar(); Y.CommitBar(); XX.CommitBar(); YY.CommitBar(); XY.CommitBar();
    }

    public object Snapshot() => new CorrelationSnapshot(
        X.Snapshot(), Y.Snapshot(), XX.Snapshot(), YY.Snapshot(), XY.Snapshot());

    public void Restore(object snapshot)
    {
        var o = (CorrelationSnapshot)snapshot;
        X.Restore(o.X); Y.Restore(o.Y); XX.Restore(o.XX); YY.Restore(o.YY); XY.Restore(o.XY);
    }

    private sealed record CorrelationSnapshot(object X, object Y, object XX, object YY, object XY);
}
