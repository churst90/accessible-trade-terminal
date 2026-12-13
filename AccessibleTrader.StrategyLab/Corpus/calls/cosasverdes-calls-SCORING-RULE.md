# How Cosasverdes' dated calls are scored (fixed before any call was scored)

Written and committed on 2026-10-18 before the calls table existed and before any price was looked
up for any call. The rule is not changed after scoring starts. Anything the rule does not cover is
marked unresolved with the reason, not decided case by case.

## What counts as a call
A forward-looking statement in a public video with an asset and either a direction or a price
level, taken from the transcript with its video id, upload date and timestamp. Every such
statement the readers found is in `cosasverdes-calls.csv`, including the ones that cannot be
scored. His own claims of having been right are recorded separately and never used as evidence.

## Prices
- BTC, ETH, ADA, XRP, SOL, DOGE, LTC, BCH: the lab's Bitstamp daily files in
  `strategy-lab-data/` (read only).
- Everything else: public daily candles from Binance spot (`SYMBOLUSDT`), or KuCoin spot
  (`SYMBOL-USDT`) when Binance has no pair, fetched into a new download directory. USDT is taken as
  USD. Coin/BTC-pair calls are scored only if both legs' daily data exist.
- Daily bars, UTC dates. Intraday order inside a day is unknown.

## Window
- Start: the first daily bar AFTER the upload date (a call made during a stream cannot use that
  day's later prices).
- End:
  1. a stated date ("by July 1st" = that day; "mid summer" = August 15; "in <month>" = the month's
     last day; "in <year>" or "this bear market" with a year = 31 December of that year);
  2. else a stated duration ("next 10 days", "45 days") counted from the upload date;
  3. else by the timeframe he was reading: 4-hour or lower = 14 days; daily or unstated = 60 days;
     weekly, monthly, "bear market bottom", "bull run target" or "cycle" = 365 days.
- A window that ends after the last available bar is unresolved.

## Outcomes
- **Target call** (up or down to a level): HIT if some daily high (up) or low (down) reaches the
  target within 0.5% (high >= 0.995 x target; low <= 1.005 x target) inside the window, before any
  invalidation. MISS otherwise.
- **Invalidation**: only when he stated one. It fires on a daily CLOSE beyond the level (he trades
  on candle closes). If the target touch and the invalidating close fall on the same day, the call
  is a MISS.
- **Direction-only call** (no level: "Bitcoin goes down from here"): HIT if the close at the end
  of the window is on the called side of the close on the upload date. Low weight; reported
  separately from target calls.
- **Range call** ("stays between A and B until ..."): HIT if no daily close is outside [A, B]
  inside the window.
- **Two-leg call** ("up to A, then down to B"): HIT only if A is reached first and then B, both
  inside the window.
- **Conditional call** ("if the daily closes below X, then Y"): scored only if the condition is
  objective. If the condition never fires inside the window, the call is NOT TRIGGERED and is not
  counted. If it fires, the window restarts on the day after the trigger with the same length.
- **Multi-path calls** ("price path 1 / 2 / 3"): every path is scored. The headline counts only
  his favourite path (path rank 1, or the path he names as most likely). A set whose paths point
  both ways is also tagged `covers-both-sides`, and the count of such sets is reported, because a
  set that covers every outcome cannot fail.
- **Unresolved**: no price data, a level the transcript garbles beyond a confident reading, an
  asset that is not identifiable, or a condition that needs his on-screen drawing to evaluate
  (e.g. "if it closes below this line" with no price said).

## Base rate (is the hit cheap?)
For every scored target call, the same outcome rule is run from EVERY start day of the same
asset's history from 2019-01-01 to the last day that leaves a full window: same direction, same
percentage distance to target, same percentage distance to invalidation, same window length. The
share of start days that would have scored HIT is that call's base rate. The expected number of
hits is the sum of base rates; the observed number of hits is compared with it (a Poisson-binomial
tail probability). A record better than the base rate is evidence of skill at choosing levels; a
record equal to it is what touching nearby round numbers gives anyone.

## Reporting
Counts of HIT / MISS / NOT TRIGGERED / UNRESOLVED, favourite-path hit rate, expected hits from the
base rate, and the tail probability, overall and by year. Direction-only calls are a separate
line. Nothing is dropped from the table.

## Addendum A (2026-10-18, still before any call was scored)
Written once the readers had extracted the first 1,580 live-stream call statements and before any
of them was normalised or priced. It settles cases the rule above left open:

1. **Several targets in one direction** ("16.4K, 18K or 22K", "17.8 then 16.4"): the target
   nearest the price at the time is scored (the first stop on the way). The others are kept in the
   table, not scored separately.
2. **A range given as a target** ("78-85K"): the near edge of the range is the target.
3. **Repeats.** He restates the same call across streams. Each restatement on a later date is
   its own row (it was made public again on that day, with that day's window), but the headline
   also reports the count with repeats collapsed: same asset, same direction, same target within
   2%, made within 30 days, keeps only the first.
4. **"Before" calls** ("52K or lower before 74K is retouched"): a target call whose invalidation
   is the other level touched (a daily high/low, not a close, because he named a touch).
5. **Probability words.** A path he gives under 50% ("a 30% chance") is scored but never counts as
   his favourite path, whatever rank the reader gave it.
6. **The price "now"** for a direction-only call and for the base-rate distances is the daily
   close of the upload date.
7. **Who normalises.** Each statement is turned into numbers (asset, direction, target,
   invalidation, window end, condition) from the transcript text alone, by readers told not to use
   any knowledge of later prices. The normalised table is committed before the scorer runs.
