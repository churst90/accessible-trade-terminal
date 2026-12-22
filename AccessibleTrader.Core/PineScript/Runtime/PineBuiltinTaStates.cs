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
    public NonNaState Source = new();
    public NonNaState Outer = new();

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
    public NonNaState Values = new();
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
