using Microsoft.Extensions.Logging;

namespace AccessibleTrader.Core.PineScript.Host;

/// <summary>
/// The website's memory watchdog for Pine scripts (Cody, 2026-12-27): while the server process uses more
/// than <see cref="PauseAboveBytes"/>, Pine scripts pause for every visitor as if Pine:Enabled were off, and
/// they start again once it is back under <see cref="ResumeBelowBytes"/> (85% of it, so it does not flap).
/// Each script is held to its own memory limit by the interpreter; this is the floor under all of them.
/// </summary>
public sealed class PineMemoryWatch
{
    public const double ResumeShare = 0.85;
    private static readonly TimeSpan ReadEvery = TimeSpan.FromSeconds(1);

    private readonly Func<long> _pauseAbove;
    private readonly Func<long> _used;
    private readonly TimeProvider _time;
    private readonly ILogger? _logger;
    private readonly object _gate = new();
    private DateTimeOffset _readAt = DateTimeOffset.MinValue;
    private bool _over;

    /// <param name="pauseAboveBytes">Read on every check, so a change in the settings takes effect at once;
    /// 0 or less turns the watchdog off.</param>
    /// <param name="usedBytes">The process's memory now; the working set by default.</param>
    public PineMemoryWatch(Func<long> pauseAboveBytes, Func<long>? usedBytes = null, TimeProvider? time = null, ILogger? logger = null)
    {
        _pauseAbove = pauseAboveBytes;
        _used = usedBytes ?? (() => Environment.WorkingSet);
        _time = time ?? TimeProvider.System;
        _logger = logger;
    }

    public long PauseAboveBytes => _pauseAbove();
    public long ResumeBelowBytes => (long)(PauseAboveBytes * ResumeShare);

    /// <summary>True while scripts are paused for memory. The process is read at most once a second.</summary>
    public bool Over
    {
        get
        {
            lock (_gate)
            {
                long limit = PauseAboveBytes;
                if (limit <= 0) return _over = false;
                var now = _time.GetUtcNow();
                if (now - _readAt < ReadEvery) return _over;
                _readAt = now;
                long used = _used();
                bool was = _over;
                _over = was ? used >= (long)(limit * ResumeShare) : used > limit;
                if (_over != was)
                {
                    if (_over)
                        _logger?.LogWarning("Pine scripts paused: the server uses {UsedMb} MB, over Pine:PauseAboveMb {LimitMb} MB.",
                            used >> 20, limit >> 20);
                    else
                        _logger?.LogInformation("Pine scripts running again: the server uses {UsedMb} MB.", used >> 20);
                }
                return _over;
            }
        }
    }
}
