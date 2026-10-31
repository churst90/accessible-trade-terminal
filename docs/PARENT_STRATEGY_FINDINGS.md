# Parent strategy: findings (2026-10-30)

The test pre-registered in `PARENT_STRATEGY_PREREG.md` (with amendment 1), using the weights and thresholds frozen in
`PARENT_STRATEGY_FROZEN.json`, run once, as written. The code and the data stay in `strategy-lab-data/parent-study/`
(private, not committed).

## Verdict: no edge. None of the 12 cells passes.

Every cell loses money after costs on the held-out period (2025-01-01 on) and on every held-out asset. The gross
result (before costs) is about zero in every cell, from -0.01 R to +0.10 R a trade. Fees decide everything.

| Cell (held out) | Trades | Net R a trade | 95% CI | Gross R | Assets positive | Validation 2024 |
|---|---|---|---|---|---|---|
| 5m equal E1 | 15,643 | -0.359 | -0.387 .. -0.330 | +0.011 | 0 of 8 | -0.343 |
| 5m equal E2 | 17,226 | -0.361 | -0.388 .. -0.336 | -0.004 | 0 of 8 | -0.358 |
| **5m equal E3** (closest) | 15,643 | **-0.345** | -0.378 .. -0.313 | +0.024 | 0 of 8 | -0.329 |
| 5m fitted E1 | 13,918 | -0.836 | -0.871 .. -0.801 | +0.039 | 0 of 8 | -0.891 |
| 5m fitted E2 | 14,099 | -0.846 | -0.881 .. -0.811 | +0.029 | 0 of 8 | -0.914 |
| 5m fitted E3 | 13,918 | -0.825 | -0.863 .. -0.787 | +0.050 | 0 of 8 | -0.869 |
| 1m equal E1 | 77,546 | -1.079 | -1.121 .. -1.039 | +0.005 | 0 of 5 | -1.188 |
| 1m equal E2 | 84,025 | -1.066 | -1.108 .. -1.026 | -0.014 | 0 of 5 | -1.183 |
| 1m equal E3 | 77,546 | -1.060 | -1.101 .. -1.021 | +0.024 | 0 of 5 | -1.163 |
| 1m fitted E1 | 66,564 | -2.517 | -2.604 .. -2.433 | +0.049 | 0 of 5 | -2.850 |
| 1m fitted E2 | 66,939 | -2.554 | -2.638 .. -2.470 | +0.009 | 0 of 5 | -2.897 |
| 1m fitted E3 | 66,564 | -2.478 | -2.561 .. -2.394 | +0.088 | 0 of 5 | -2.799 |

E1 = half out at +1R, then break-even and reversal signs; E2 = all out at +1R; E3 = break-even then reversal signs,
no partial. "Equal" = every vote weight 1, threshold 6; "fitted" = the logistic weights fitted on development bars.

## What the numbers say

- **The minimum-profit rule does what it says, but it can't save a trade with no edge.** On 5-minute bars about 45%
  of trades reach +1R (the minimum profit), and almost exactly those end at break-even or better. The other 55% end at a
  loss (the first stop or the 48-bar limit). "Exit
  without a loss" holds only after +1R, and the costs are paid either way.
- **Costs.** 0.10% a side is 0.20% a round trip. That is about a third of R on 5-minute crypto and about one R on
  1-minute crypto, because a 1-minute stop is so close. At the secondary cost (0.04% a side) the closest cell
  is still -0.13 R (5m) and -0.40 R (1m).
- **Stocks and funds** (0.02% a side, entries 09:30-14:55 New York, closed at the session end) are closest to even,
  but still negative on every held-out one: IWM -0.12, DIA -0.10, AAPL -0.12 R (E3). Even near-free trading shows
  no edge.
- **Long and short are the same** (5m equal E1 held out: long -0.37, short -0.35 R). The vote doesn't pick a
  direction any better than chance.
- **The fitted weights are worse than equal weights.** The fit on development bars made the EMA-stack weight negative
  (fade the trend) and left most weights near zero, and it loses about twice as much. A first-hit label on 5-minute bars
  doesn't carry over to trades.
- **Beating random entries is not an edge here.** The equal-weight cells beat 5,000 random-entry draws with the same
  exits (5m: -0.36 vs -0.54 R, p = 0.0002, passes Holm). Both are losses, and the vote's gross is about zero, so the
  margin is most likely about where the costs fall measured in R (the vote may enter on wider-stop bars). It is not
  shown to be direction. UNVERIFIED: the random draws' gross R was not recorded.

## Each vote alone (E1, equal weight, 1,000 random draws)

All 13 lose after costs. Seven beat random on both timeframes, with the same caveat as above: EMA stack, EMA 200,
the hour's trend, Money Flow, structure, VWAP and volume thrust (5m, for example, EMA stack -0.34 vs random -0.55).
Five are worse than random on both: the WaveTrend cross (the big dots), WaveTrend divergence, RSI 30/70,
Cipher SR touches and Stoch RSI (5m WT cross -0.71, RSI -0.78, SR -0.74). The volume profile is slightly worse than random
(5m -0.60 vs -0.54). The readings the videos teach as entries (dots, divergences, RSI and Stoch RSI extremes, S/R touches)
are the worst entries at this cost. The trend readings are the least bad.

## Caveats

- Parity is to plain Python loops transcribed from the C# (`check_parity.py`: all within 1e-14 on Bitcoin and SPY
  5-minute bars, eight hand-worked trades), not to the app itself. The money flow is the app's average-range form,
  not the vendor's.
- Every vote and level was checked causal by cutting the history (`check_causal.py`: no difference with the real
  code; all 13 vote sabotages and 6 code sabotages red).
- The stock data is regular hours only; a half-day session closes at its own last bar.
- The secondary-cost numbers re-run the same entries the primary cost chose (one position at a time); with cheaper
  costs a different set of trades might be taken.
- One cost model, flat fees, no slippage or funding: real results would be worse, not better.
- Forex and metals were not tested (no 1- or 5-minute data here).

## What this means for the strategy manager

A parent strategy built this way would not replace the strategy manager. It fails, and even a good one would be one
more strategy inside it, run and checked by the same backtests. What the test does support:

1. On 1- and 5-minute bars, costs are the whole problem. A rule needs to make well over 0.2% a trade before costs to
   be worth testing at all. A higher timeframe (1h, 4h, daily) puts the fee at a much smaller share of each move.
2. The trend readings (EMA stack, EMA 200, the hour's trend, VWAP side, structure) are the only ones that do better
   than random, so they are the place to start a filter. The Cipher signals as entries are not.

A new test (a higher timeframe, or trend-only votes) would be a new pre-registration, not a change to this one.
