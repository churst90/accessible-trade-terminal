using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies;

/// <summary>
/// The account-wide risk limits (docs/STRATEGY_DESIGN.md section 7.2 items 21 to 23): a loss limit for
/// the day and a drawdown limit for the run, as TradingView's <c>strategy.risk.max_intraday_loss</c> and
/// <c>strategy.risk.max_drawdown</c> work. Equity here is the starting capital plus the closed result
/// plus the open profit at the price being looked at.
/// </summary>
internal sealed partial class SimulatedBroker
{
    private const string TradingViewDayLabel = "Close Position (Max intraday Loss)";
    private const string TradingViewDrawdownLabel = "Close Position (Max Drawdown)";
    private const string TradingViewZeroLabel = "Close Position (Equity at or below zero)";
    private const string TerminalDayLabel = "Closed: daily loss limit reached";
    private const string TerminalDrawdownLabel = "Closed: drawdown limit reached";
    private const string TerminalZeroLabel = "Closed: equity is at or below zero";

    private RiskLimit? _lossLimit;
    private RiskLimit? _drawdownLimit;

    private bool _haveDay;
    private DateTime _dayKey;               // the calendar day, in the day zone, of the bar being processed
    private bool _dayFirstBar;              // this bar is the first of its day
    private double _dayBaseEquity;          // the equity at that first bar's open, open position marked there
    private DateTime? _haltedDay;           // the day on which the loss limit fired
    private bool _stoppedForGood;           // the drawdown limit (or zero equity) fired: no more orders
    private double _peakClosed = double.NaN;  // the highest closed equity so far
    private double? _staleEquity;           // the closed equity before the first exit fill since the last check
    private int _riskBar = -1;             // the index of the bar being processed (orders given after it count as given on it)
    private int _zeroEquityBar = -1;        // the bar on which a percent-limit run's equity first reached zero
    private bool _inOpenPass;               // fills at the open of the bar are being made
    private DateTime _riskBarDate;          // the UTC time of the bar being processed
    private readonly HashSet<string> _riskNotes = new();   // a dropped entry is noted once per entry and reason

    /// <summary>
    /// The time zone that decides what "the day" is for the loss limit. TradingView uses the symbol's
    /// zone; crypto is UTC. The outline builder passes the market's own clock.
    /// </summary>
    public TimeZoneInfo DayZone { get; set; } = TimeZoneInfo.Utc;

    private bool RiskInUse => _lossLimit != null || _drawdownLimit != null;
    private bool DayHalted => _stoppedForGood || (_haveDay && _haltedDay == _dayKey);
    private bool Halted => DayHalted || (_zeroEquityBar >= 0 && _zeroEquityBar != _riskBar);

    public void SetRiskLimit(RiskLimit limit)
    {
        // Pine calls this on every bar, so setting the same limit again must change nothing; a value
        // that is not a positive number takes the limit away.
        var kept = limit.Value > 0 && double.IsFinite(limit.Value) ? limit : null;
        if (limit.Kind == RiskLimitKind.MaxIntradayLoss)
        {
            _lossLimit = kept;
            // The limit may bring its own clock. The bar being processed keeps its base; only which day it
            // belongs to is read again, so the next bar is not taken for a new day by a change of zone alone.
            if (limit.DayZone is { } zone && zone.Id != DayZone.Id)
            {
                DayZone = zone;
                if (_haveDay) _dayKey = DayOf(_riskBarDate);
            }
        }
        else _drawdownLimit = kept;
    }

    private DateTime DayOf(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), DayZone).Date;

    /// <summary>True while the day is halted or the run is stopped: an entry given now is dropped.</summary>
    private bool RiskRefusesEntry(string id)
    {
        if (!Halted) return false;
        string note = _stoppedForGood ? $"Entry {id} was dropped: a risk limit stopped the run."
            : DayHalted ? $"Entry {id} was dropped on a day the daily loss limit had been reached."
            : $"Entry {id} was dropped: the equity reached zero with a percent-of-equity risk limit.";
        // An entry given on every bar would otherwise add a note per bar for the rest of the run.
        if (_riskNotes.Add(note)) _notes.Add(note);
        return true;
    }

    // ── The day ──────────────────────────────────────────────────────────────

    private void RiskBeginBar(int index, Ohlcv bar)
    {
        if (double.IsNaN(_peakClosed)) _peakClosed = _props.Capital;
        _riskBar = index;
        _riskBarDate = bar.Date;
        var local = DayOf(bar.Date);
        _dayFirstBar = !_haveDay || local != _dayKey;
        _dayKey = local;
        _haveDay = true;
        // The day starts with the equity at this bar's open, the open position marked there.
        if (_dayFirstBar) _dayBaseEquity = _equity + UnrealisedAt(bar.Open);
    }

    private double UnrealisedAt(double price)
    {
        double sum = 0.0;
        foreach (var lot in _lots)
            sum += (Buy(lot) ? price - lot.EntryPrice : lot.EntryPrice - price) * lot.Remaining - lot.Carry;
        return sum;
    }

    // ── The loss limit ───────────────────────────────────────────────────────

    /// <summary>The loss limit as money, or null when it is off, the day is halted or the day began with no equity.</summary>
    private double? LossLimitNow()
    {
        if (_lossLimit is not { } limit || DayHalted || !(_dayBaseEquity > 0)) return null;
        return limit.Unit == RiskLimitUnit.Cash ? limit.Value : limit.Value / 100.0 * _dayBaseEquity;
    }

    /// <summary>Check A: with a position open, has the price reached the day's loss limit?</summary>
    private void RiskCheckAt(int index, Ohlcv bar, double price, List<FillInfo> fills)
    {
        if (_lots.Count == 0 || LossLimitNow() is not double limit) return;
        if (_dayBaseEquity - (_equity + UnrealisedAt(price)) < limit) return;
        HaltDay(index, bar, price, fills);
        RiskAfterClosing(index, bar, price, fills);
    }

    /// <summary>
    /// Called after an exit fill has been booked (and, for a reversal, after the new position opened).
    /// Check B: the loss limit is also tested against the closed equity as it stood BEFORE the fill's own
    /// result was booked; then the drawdown limit and zero equity against the equity after it.
    /// </summary>
    private void RiskAfterExit(int index, Ohlcv bar, double price, List<FillInfo> fills, bool atOpen)
    {
        if (_staleEquity is not double stale) return;
        _staleEquity = null;
        // The first bar's open is where the day's base was taken, so a fill there is not tested against it.
        bool openOfDay = _dayFirstBar && (atOpen || (_fill.Rules == FillRules.Terminal && price == bar.Open));
        if (!openOfDay && LossLimitNow() is double limit && _dayBaseEquity - stale >= limit)
            HaltDay(index, bar, price, fills);
        RiskAfterClosing(index, bar, price, fills);
    }

    private void HaltDay(int index, Ohlcv bar, double price, List<FillInfo> fills)
    {
        bool tv = _fill.Rules == FillRules.TradingView;
        _haltedDay = _dayKey;
        CloseAllAtRisk(index, bar, price, tv ? TradingViewDayLabel : TerminalDayLabel, tv, fills);
        CancelEverythingWaiting();
        _notes.Add($"The daily loss limit was reached on {_dayKey:yyyy-MM-dd}: everything was closed and nothing trades until the next day.");
    }

    // ── The drawdown limit and zero equity ───────────────────────────────────

    /// <summary>
    /// After closing fills: the closed equity against its highest value so far (the drawdown limit),
    /// and against zero for a run with a percent-of-equity limit. Either one stops the run for good.
    /// </summary>
    private void RiskAfterClosing(int index, Ohlcv bar, double price, List<FillInfo> fills)
    {
        if (_stoppedForGood) return;
        bool tv = _fill.Rules == FillRules.TradingView;
        if (_drawdownLimit is { } dd)
        {
            double limit = dd.Unit == RiskLimitUnit.Cash ? dd.Value : dd.Value / 100.0 * _peakClosed;
            if (_peakClosed - _equity >= limit)
            {
                StopForGood(index, bar, price, tv ? TradingViewDrawdownLabel : TerminalDrawdownLabel, tv, fills,
                    "The drawdown limit was reached: everything was closed and nothing trades for the rest of the run.");
                return;
            }
        }
        _peakClosed = Math.Max(_peakClosed, _equity);

        bool percent = _lossLimit?.Unit == RiskLimitUnit.PercentOfEquity
            || _drawdownLimit?.Unit == RiskLimitUnit.PercentOfEquity;
        // An order that was already waiting still fills at the next open, as the reference run does; what
        // is open then is closed at the end of that bar (RiskEndOfBar), and nothing new is accepted.
        if (percent && _equity <= 0 && _zeroEquityBar < 0) _zeroEquityBar = index;
    }

    /// <summary>
    /// Zero equity with a percent-of-equity limit: from the bar after the one that reached it, what is open
    /// is closed at the close and the run stops for good.
    /// </summary>
    private void RiskEndOfBar(int index, Ohlcv bar, List<FillInfo> fills)
    {
        if (_zeroEquityBar < 0 || _zeroEquityBar == index || _stoppedForGood) return;
        bool tv = _fill.Rules == FillRules.TradingView;
        StopForGood(index, bar, bar.Close, tv ? TradingViewZeroLabel : TerminalZeroLabel, tv, fills,
            "The equity reached zero with a percent-of-equity risk limit: everything was closed and nothing trades for the rest of the run.");
    }

    private void StopForGood(int index, Ohlcv bar, double price, string label, bool tv, List<FillInfo> fills, string note)
    {
        _stoppedForGood = true;
        CloseAllAtRisk(index, bar, price, label, tv, fills);
        CancelEverythingWaiting();
        _peakClosed = Math.Max(_peakClosed, _equity);
        _notes.Add(note);
    }

    // ── Shared ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Closes every open lot at one price, against the trader, as a market order would. A position that
    /// opened a moment ago at this very price (a reversal) closes with no result, apart from costs.
    /// </summary>
    private void CloseAllAtRisk(int index, Ohlcv bar, double price, string label, bool nameAsExit, List<FillInfo> fills)
    {
        double total = _lots.Sum(l => l.Remaining);
        foreach (var lot in _lots.ToList())
        {
            double px = _fill.Exit(price, lot.Side, _props);
            BookExit(lot, index, bar, lot.Remaining, px, label, nameAsExit ? label : "risk-limit", label, fills,
                stop: false, target: false, orderShare: total > 0 ? lot.Remaining / total : 1.0);
        }
        _staleEquity = null;
    }

    private void CancelEverythingWaiting()
    {
        foreach (var p in _pending.ToList()) RemovePending(p);
        _pendingCloses.Clear();
    }
}
