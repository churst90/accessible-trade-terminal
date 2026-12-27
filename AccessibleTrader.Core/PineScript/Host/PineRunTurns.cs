namespace AccessibleTrader.Core.PineScript.Host;

/// <summary>
/// One website visitor's way into the shared turns (<see cref="PineRunPool"/>): every Pine script on their
/// charts asks here before a full run. The visitor is named afresh on each ask (signing in changes who
/// they are). "Waiting for the server" is said at most once every <see cref="SayEvery"/>, however many of
/// the visitor's scripts wait together. The desktop has none of these, so its scripts never wait.
/// </summary>
public sealed class PineRunTurns
{
    public static readonly TimeSpan SayEvery = TimeSpan.FromSeconds(10);

    /// <summary>How often a paused website says so, however many scripts try to run.</summary>
    public static readonly TimeSpan SayPausedEvery = TimeSpan.FromMinutes(1);

    /// <summary>Said when the website has paused Pine scripts (Pine:Enabled off).</summary>
    public const string PausedSentence =
        "Pine scripts are paused on the website for now. They start again by themselves when the pause ends. You do not need to do anything.";

    /// <summary>The same, after "Resumed your last session" in one announcement: shorter, since it is the third
    /// thing said.</summary>
    public const string PausedOnResumeSentence =
        "Pine scripts are paused on the website for now. They start again by themselves.";

    /// <summary>Why a script cannot be added or changed while Pine scripts are paused.</summary>
    public const string PausedCheckSentence =
        "Pine scripts are paused on the website for now, so you cannot add or change scripts. Try again in a few minutes.";

    /// <summary>The runs a minute that Checks share: adding or changing any script checks it on made-up bars.</summary>
    public const string CheckKey = "\u0001check";

    private readonly PineRunPool _pool;
    private readonly Func<string> _visitor;
    private readonly Func<(int Slots, int RunsPerMinute)>? _settings;
    private readonly Func<bool>? _enabled;
    private DateTimeOffset _saidPaused = DateTimeOffset.MinValue;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private DateTimeOffset _saidWaiting = DateTimeOffset.MinValue;

    public PineRunTurns(PineRunPool pool, Func<string> visitor,
        Func<(int Slots, int RunsPerMinute)>? settings = null, TimeProvider? time = null, Func<bool>? enabled = null)
    {
        _pool = pool;
        _enabled = enabled;
        _visitor = visitor;
        _settings = settings;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>False while the website has paused Pine scripts; read on every ask, so the switch is live.</summary>
    public bool Enabled => _enabled?.Invoke() ?? true;

    /// <summary>The pause was said some other way (the resume sentence): runs in the next minute stay quiet.</summary>
    public void PausedWasSaid()
    {
        lock (_gate) _saidPaused = _time.GetUtcNow();
    }

    /// <summary>True when the pause should be said now: at most once every <see cref="SayPausedEvery"/>.</summary>
    public bool SayPausedNow()
    {
        lock (_gate)
        {
            var now = _time.GetUtcNow();
            if (now - _saidPaused < SayPausedEvery) return false;
            _saidPaused = now;
            return true;
        }
    }

    /// <summary>Waits for the script's turn; <paramref name="say"/> hears what the wait is, when there is one.</summary>
    public Task<IDisposable> TakeAsync(string script, Action<PineTurnWait> say, CancellationToken ct)
    {
        Resize();
        return _pool.WaitTurnAsync(_visitor(), script,
            ahead => { if (SayWaitingNow()) say(new PineTurnWait(ahead, TimeSpan.Zero)); },
            wait => say(new PineTurnWait(0, wait)),
            ct);
    }

    /// <summary>Counts a run that takes no turn (a Check) against the script's runs a minute.</summary>
    public bool TryCountRun(string script, out TimeSpan wait)
    {
        Resize();
        return _pool.TryCountRun(_visitor(), script, out wait);
    }

    /// <summary>Why a Check is refused when Checks are over their runs a minute.</summary>
    public static string CheckWaitSentence(TimeSpan wait)
    {
        int seconds = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds));
        return "You have checked scripts too often. Try again in " +
               seconds.ToString(System.Globalization.CultureInfo.InvariantCulture) + (seconds == 1 ? " second." : " seconds.");
    }

    private void Resize()
    {
        if (_settings?.Invoke() is { } s) _pool.Resize(s.Slots, s.RunsPerMinute);
    }

    private bool SayWaitingNow()
    {
        lock (_gate)
        {
            var now = _time.GetUtcNow();
            if (now - _saidWaiting < SayEvery) return false;
            _saidWaiting = now;
            return true;
        }
    }
}

/// <summary>Why a run is waiting: <see cref="Ahead"/> other visitors' scripts go first, or the script has
/// started its runs a minute and may start again after <see cref="OverRate"/>.</summary>
public readonly record struct PineTurnWait(int Ahead, TimeSpan OverRate);
