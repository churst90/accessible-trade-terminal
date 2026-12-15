# Cody's top-down Cipher method: findings

Pre-registration: `docs/CIPHER_TOPDOWN_PREREG.md`, committed as 76197849 before anything below was
computed. Script: `AccessibleTrader.StrategyLab/analysis/cipher_turns/topdown.py`
(`--counts` stops before outcomes). Run 2026-12-15.

## The verdict, in the pre-registration's words

**No edge.** None of the eight counted tests passed. Two rules could not be judged because they
almost never fired:

| Test | Rule | Sample | Trades | Mean signed 72-bar return | Win share | Same-environment control | p | Holm |
|---|---|---|---|---|---|---|---|---|
| P1 | S, Cody's short stack | BTC 1h, 2016-09 to 2024-08 | 7 | +2.07% | 71% | +0.28% | 0.16 | underpowered |
| P2 | S | ETH 1h | 4 | +0.26% | 50% | +0.42% | 0.51 | underpowered |
| P3 | L, the long mirror | BTC 1h | 0 | | | | | underpowered |
| P4 | L | ETH 1h | 0 | | | | | underpowered |
| P5 | K, the earlier candidate | BTC 1h | 96 | −0.26% | 54% | −0.18% | 0.56 | 1.00 |
| P6 | K | ETH 1h | 114 | +0.20% | 53% | −0.06% | 0.30 | 1.00 |
| P7 | P, small red dot below 0 | BTC 1h | 653 | −0.58% | 47% | −0.68% (all bars) | 0.24 | 1.00 |
| P8 | P | ETH 4h (12-day hold) | 189 | −1.46% | 49% | −1.87% (all bars) | 0.26 | 1.00 |

"Signed" means a win is positive: a short wins when price falls. Every trade enters at the next bar's
open, one trade at a time. The control is 5,000 draws of the same number of random bars from the
same environment, under the same spacing.

## What each result means

**The full stack starves (P1 to P4).** Written as rules, all six of Cody's filters line up about once
a year on BTC 1h and not at all for longs. The counts-only funnel, done before any outcome, shows
where:

| BTC 1h, 67,758 usable bars | Short | Long |
|---|---|---|
| Weekly money flow on the trade's side | 18,816 | 48,942 |
| + daily money flow on that side and moving that way | 6,624 | 17,596 |
| + 4h wave pointing the trade's way, not stretched | 2,212 | 4,748 |
| + daily close on that side of the daily EMA10 | 1,584 | 3,308 |
| + the failed pop in 1h money flow | 611 | 1,204 |
| + the trigger (big dot, or a blood diamond with 1h money flow red) | **7** | **0** |

The cause is my translation of "where in the cycle the larger timeframe is" as "the 4h wave points
the trade's way". A 1h big green dot needs the 1h wave below −60, and at that moment the 4h wave is
almost always still falling. That happened together 10 times in eight years. Setup grader round 1
starved its grade A the same way. This is arithmetic about the rule, not evidence about Cody's
reading. Dropping that one filter (secondary, not counted) gives 40 BTC longs at +2.09% against
+0.98% for the environment (p 0.12), and 32 ETH longs at +0.78% against +1.01%. Nothing there either.

**The earlier candidate did not survive fresh data (P5, P6).** The 1h big red dot with the 4h and
daily money flow red looked like the best cell of the hindsight look: 66% fell over 72 hours. On
eight years of BTC it hadn't seen, it fell 54% of the time and lost 0.26% on average. ETH did no
better than its environment. Even on the original 2024 to 2026 data, counted one trade at a time,
it is 59% over 39 trades, against a 66% headline that counted overlapping dots. The headline was the
one cell in about 80 that looked good, and it didn't hold.

**"Small red dots below 0 mean continued downward pressure" (P7, P8).** After a small red dot with the
wave below 0, price did not fall more than after a random bar. On BTC it rose 0.58% over 72 hours on
average, against 0.68% for any bar. On ETH 4h it rose 1.46% over 12 days, against 1.87%.

One secondary result goes against the idea, and it is **not counted**. Random bars where the wave was
below 0 and still falling were followed by larger RISES than after the dots: +1.6% on BTC 1h and
+4.1% on ETH 4h. Both are well above a random bar. So a wave below zero leaned toward a bounce, not
toward more falling. This is one descriptive cut and would need its own pre-registration. But it
means "pressure stays on" is not what these two assets did.

## Reported beside the verdict, not counted

- S on the 24-hour horizon, BTC: 7 trades, +1.96%, p 0.012 against all bars. With seven trades
  this is an anecdote. ETH at 24 hours lost (4 trades, 25% won).
- S's trigger split: every one of the 11 short trades came from the blood diamond with 1h money flow
  red. The big red dot never fired inside the full stack, because a 1h wave above +60 doesn't happen
  while the 4h wave is pointing down and daily money flow is red and falling.
- In sample (BTC from 2024-09): S fired once, L never, and K is the 39 trades above.
- The P mirror (small green dot above 0, long): BTC +0.82% against +0.68% (p 0.14); ETH 4h +3.47%
  against +1.87% (p 0.003). But ETH's median was −0.11% and its win share 49%, so a few big moves
  made the mean.

## How many tests

8 counted (Holm), and about 45 secondary cells, each read once. At that many cells, about two p
values under 0.05 are expected by chance. Four showed up: the two "wave below 0 and still falling"
comparisons (p 0.001 each, the dots beating that state only because the state bounced more), S BTC
24h, and the ETH P mirror. None is a finding.

## What this cannot tell

- Cody's method is discretionary. He reads EMA zones as targets, judges "no upward momentum" by eye,
  and chooses which larger timeframe to read. These rules are one fixed reading of his words. The
  starved stack shows how hard his words are to turn into rules, not that his judgment fails.
- The exit was fixed at 72 bars. He exits at zones. Mechanical exits had no skill in
  `docs/archive/EXIT_FINDINGS.md`, so a zone exit is untested here, not ruled out.
- BTC and ETH move together. Their agreeing is weaker evidence than two unrelated assets would be.
- It agrees with the standing finding that Cipher confluence doesn't stack. Every filter here comes
  from the same price series.
