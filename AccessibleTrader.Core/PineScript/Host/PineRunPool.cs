namespace AccessibleTrader.Core.PineScript.Host;

/// <summary>
/// The website's shared turns for Pine history runs (a full run of a script over a chart's bars), so every
/// visitor gets a similar wait however many scripts others start (Cody, 2026-12-27). At most
/// <see cref="Slots"/> runs at once on the whole server; each visitor has at most one at a time; a free
/// slot goes to the next visitor in turn (round-robin), not to whoever asked first; and a visitor starts
/// at most <see cref="RunsPerMinute"/> runs a minute. Live updates (a tick on the forming bar, a bar
/// closing) do not take a turn: they are short and already capped per update.
/// One instance for the whole website; the desktop has none and runs straight away.
/// </summary>
public sealed class PineRunPool
{
    public static readonly TimeSpan RateWindow = TimeSpan.FromMinutes(1);

    private readonly object _gate = new();
    private readonly TimeProvider _time;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    // Visitors with runs waiting, in turn order; _next is where the next free slot starts looking.
    private readonly List<string> _ring = new();
    private int _next;
    private readonly Dictionary<string, LinkedList<Waiter>> _waiting = new(StringComparer.Ordinal);
    private readonly HashSet<string> _runningUsers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Queue<DateTimeOffset>> _starts = new(StringComparer.Ordinal);
    private int _running;

    public PineRunPool(int slots, int runsPerMinute, TimeProvider? time = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        if (slots < 1) throw new ArgumentOutOfRangeException(nameof(slots));
        if (runsPerMinute < 1) throw new ArgumentOutOfRangeException(nameof(runsPerMinute));
        Slots = slots;
        RunsPerMinute = runsPerMinute;
        _time = time ?? TimeProvider.System;
        _delay = delay ?? ((wait, ct) => Task.Delay(wait, _time, ct));
    }

    public int Slots { get; private set; }
    public int RunsPerMinute { get; private set; }

    public int Running { get { lock (_gate) return _running; } }
    public int Waiting { get { lock (_gate) return _waiting.Values.Sum(q => q.Count); } }

    /// <summary>
    /// Waits for this visitor's turn and returns it; dispose it when the run ends. <paramref name="waiting"/>
    /// is told how many of other visitors' scripts run first when this one cannot start at once (not
    /// called when only the visitor's own scripts are ahead), and <paramref name="overRate"/> how long until
    /// it may start when <paramref name="script"/> has started <see cref="RunsPerMinute"/> runs for this
    /// visitor in the last minute. Neither is called when the turn is free.
    /// </summary>
    public async Task<IDisposable> WaitTurnAsync(string user, string script = "", Action<int>? waiting = null,
        Action<TimeSpan>? overRate = null, CancellationToken ct = default)
    {
        string rate = RateKey(user, script);
        Waiter waiter;
        int ahead;
        while (true)
        {
            TimeSpan wait;
            lock (_gate)
            {
                ct.ThrowIfCancellationRequested();
                wait = RateWaitLocked(rate);
                if (wait <= TimeSpan.Zero)
                {
                    // Counted when admitted, not when started, so a burst cannot all pass the check at once.
                    RecordStartLocked(rate);
                    // Anyone who could use a free slot already has it, so a free slot is this visitor's.
                    if (_running < Slots && !_runningUsers.Contains(user) && !_waiting.ContainsKey(user))
                        return StartLocked(user);
                    waiter = Enqueue(user);
                    ahead = AheadLocked(waiter);
                    DispatchLocked();
                    break;
                }
            }
            overRate?.Invoke(wait);
            await _delay(wait, ct).ConfigureAwait(false);
        }

        if (!waiter.Task.IsCompleted && ahead > 0) waiting?.Invoke(ahead);
        using (ct.Register(() => Cancel(waiter)))
            return await waiter.Task.ConfigureAwait(false);
    }

    /// <summary>
    /// Counts a run that takes no turn (a Check of the script on a few made-up bars) against the script's
    /// runs a minute; false, with how long to wait, when it is over.
    /// </summary>
    public bool TryCountRun(string user, string script, out TimeSpan wait)
    {
        string rate = RateKey(user, script);
        lock (_gate)
        {
            wait = RateWaitLocked(rate);
            if (wait > TimeSpan.Zero) return false;
            RecordStartLocked(rate);
            return true;
        }
    }

    /// <summary>Changes the slots and runs a minute (the website reads them from its settings live).</summary>
    public void Resize(int slots, int runsPerMinute)
    {
        if (slots < 1) throw new ArgumentOutOfRangeException(nameof(slots));
        if (runsPerMinute < 1) throw new ArgumentOutOfRangeException(nameof(runsPerMinute));
        lock (_gate)
        {
            if (slots == Slots && runsPerMinute == RunsPerMinute) return;
            Slots = slots;
            RunsPerMinute = runsPerMinute;
            DispatchLocked();
        }
    }

    // The runs a minute are each script's, per visitor: a chart of five scripts can change timeframe as
    // often as a chart of one.
    private static string RateKey(string user, string script) => user + "\n" + script;

    private TimeSpan RateWaitLocked(string rate)
    {
        if (!_starts.TryGetValue(rate, out var starts)) return TimeSpan.Zero;
        var now = _time.GetUtcNow();
        while (starts.Count > 0 && now - starts.Peek() >= RateWindow) starts.Dequeue();
        if (starts.Count == 0) _starts.Remove(rate);
        return starts.Count < RunsPerMinute ? TimeSpan.Zero : starts.Peek() + RateWindow - now;
    }

    private void RecordStartLocked(string rate)
    {
        if (!_starts.TryGetValue(rate, out var starts)) _starts[rate] = starts = new Queue<DateTimeOffset>();
        starts.Enqueue(_time.GetUtcNow());
    }

    private Waiter Enqueue(string user)
    {
        var waiter = new Waiter(user);
        if (!_waiting.TryGetValue(user, out var queue))
        {
            _waiting[user] = queue = new LinkedList<Waiter>();
            // A newcomer joins the turn order just before the visitor the next slot goes to, so it waits
            // a full round, as it would have had it asked a moment earlier.
            _ring.Insert(_next, user);
            _next = (_next + 1) % _ring.Count;
        }
        waiter.Node = queue.AddLast(waiter);
        return waiter;
    }

    private Turn StartLocked(string user)
    {
        _running++;
        _runningUsers.Add(user);
        return new Turn(this, user);
    }

    // Free slots go round the visitors in turn, one run each, skipping a visitor whose own run is going.
    private void DispatchLocked()
    {
        while (_running < Slots && _ring.Count > 0)
        {
            int found = -1;
            for (int i = 0; i < _ring.Count; i++)
            {
                int at = (_next + i) % _ring.Count;
                if (!_runningUsers.Contains(_ring[at])) { found = at; break; }
            }
            if (found < 0) return;
            string user = _ring[found];
            var queue = _waiting[user];
            var waiter = queue.First!.Value;
            queue.RemoveFirst();
            waiter.Node = null;
            if (queue.Count == 0)
            {
                _waiting.Remove(user);
                _ring.RemoveAt(found);
                _next = _ring.Count == 0 ? 0 : found % _ring.Count;
            }
            else
                _next = (found + 1) % _ring.Count;
            waiter.Grant(StartLocked(user));
        }
    }

    // Other visitors' runs that go before this one if nobody else asks: those running now, and each other
    // visitor's queue taken one a round from where the next slot looks. This visitor's own earlier runs are
    // not counted: the wait for them is not the server's.
    private int AheadLocked(Waiter waiter)
    {
        var mine = _waiting[waiter.User];
        int position = 0;
        for (var node = mine.First; node is not null && node.Value != waiter; node = node.Next) position++;
        int ahead = _running - (_runningUsers.Contains(waiter.User) ? 1 : 0);
        int start = _next;
        for (int i = 0; i < _ring.Count; i++)
        {
            string other = _ring[(start + i) % _ring.Count];
            if (other == waiter.User) continue;
            int theirs = _waiting[other].Count;
            // Visitors before this one in the turn order get one more round than those after it.
            bool before = IndexAfter(start, other) < IndexAfter(start, waiter.User);
            ahead += Math.Min(theirs, before ? position + 1 : position);
        }
        return ahead;
    }

    private int IndexAfter(int start, string user)
    {
        int at = _ring.IndexOf(user);
        return (at - start + _ring.Count) % _ring.Count;
    }

    private void Cancel(Waiter waiter)
    {
        lock (_gate)
        {
            if (waiter.Node is null) return;
            var queue = _waiting[waiter.User];
            queue.Remove(waiter.Node);
            waiter.Node = null;
            if (queue.Count == 0)
            {
                _waiting.Remove(waiter.User);
                int at = _ring.IndexOf(waiter.User);
                _ring.RemoveAt(at);
                if (at < _next) _next--;
                if (_next >= _ring.Count) _next = 0;
            }
        }
        waiter.Cancel();
    }

    private void Release(string user)
    {
        lock (_gate)
        {
            _running--;
            _runningUsers.Remove(user);
            DispatchLocked();
        }
    }

    private sealed class Waiter(string user)
    {
        private readonly TaskCompletionSource<IDisposable> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string User { get; } = user;
        public LinkedListNode<Waiter>? Node { get; set; }
        public Task<IDisposable> Task => _done.Task;
        public void Grant(IDisposable turn) => _done.TrySetResult(turn);
        public void Cancel() => _done.TrySetCanceled();
    }

    private sealed class Turn(PineRunPool pool, string user) : IDisposable
    {
        private int _done;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 0) pool.Release(user);
        }
    }
}
