# Parent strategy: a vote of everything, on 1- and 5-minute bars — pre-registration

Written 2026-10-30, before any outcome was computed. Nothing below may change after the first result
on the validation or held-out data; anything changed afterwards is reported as a change, with the
reason, and its result is exploratory.

## The request

Cody, 2026-10-30: "incorporate not just what they teach in the videos but all things, using a vote
system like you suggested using ema's, volume profiles, cipher b, structure, support and resistance,
rsi, money flow. anything at all you can identify to devise a calculated robust entry and exit system
where a minimum profit level is taken and a way or signs for a reversal is happening and to exit
without a loss....1 minute or 5 minute timeframes as a constant, all market/asset entry and exit
tool, a parent strategy if you will, that, if good enough, might replace the strategy manager".

## What is already known (so the bar is honest)

- Every Cipher test so far found no edge: the battery, setup grader rounds 1-3 (2026-10-18) and the
  re-run on the exact Cipher A, B and SR (2026-10-25, `EXACT_CIPHERS_RERUN_FINDINGS.md`). The Cipher B
  buy dot is close to random on its own (2026-10-21 hindsight study).
- Those tests were on 4-hour and daily bars, one trigger at a time with filters. This one asks a
  different question: does a vote of many causal readings, with a fixed minimum-profit and
  breakeven exit, beat the same exits on random entries, on 1- and 5-minute bars, after fees.
- On 1- and 5-minute bars fees are large against the move. Measured before this was written (5m
  bars built from Binance 1m, June of each year): Bitcoin's median 5-minute true range was 0.273% of
  price in 2022, 0.109% in 2023 and 0.100% in 2024 (Ether 0.108% in 2023). A 0.10% fee each side is
  0.20% a round trip: 0.7 to 2.0 median 5-minute bars, so a stop of 1.5 ATR pays roughly 0.5 to 1.3R
  in fees on every trade. The cost model below is part of the test, not an afterthought; results
  before costs are reported too, as a diagnosis only (they cannot pass).

## Data

| Market | Source | Bars | Span |
|---|---|---|---|
| Crypto | Binance spot public klines (data.binance.vision), BTC ETH SOL XRP DOGE LTC ADA BNB against USDT | 1m; 5m built from 1m | 2021-01 to 2026-09 |
| US stocks and funds | Alpaca 5m (already in strategy-lab-data): SPY QQQ IWM DIA AAPL | 5m | 2016-01 to 2026-07 |

Stocks: signals only in the regular session (09:30-16:00 New York); every position is closed at the
15:55 bar's close; indicators run on all bars given. No 1-minute stock data is held; stocks are
tested on 5m only. Forex and metals have no 1- or 5-minute data here; "all assets" is crypto plus US
stocks and funds until such data exists.

Splits, by time and by asset:

- **Development**: everything up to 2023-12-31, on the development assets BTC, ETH, SOL, SPY, QQQ.
  Weights and the entry threshold are fitted here only.
- **Validation**: 2024, development assets. Read once, to check the sign.
- **Held-out**: 2025-01-01 to the end of the data, on the held-out assets XRP, DOGE, LTC, ADA, BNB,
  IWM, DIA, AAPL. Read once, after the rules are frozen. The verdict is read here.
- The development assets' 2025-2026 bars are also reported (time held out, asset not).

## The votes

Each vote reads only closed bars and is -1, 0 or +1 (two take half values). All are computed on the
bar's close; a decision acts at the NEXT bar's open.

| # | Vote | +1 (bullish) | -1 (bearish) |
|---|---|---|---|
| V1 | EMA stack | EMA 9 > EMA 21 > EMA 55 and close > EMA 9 | the mirror |
| V2 | Long trend | close > EMA 200 | close < EMA 200 |
| V3 | Higher timeframe | last CLOSED hour (on 1m: last closed 15 minutes): EMA 21 > EMA 55 of its closes | the mirror |
| V4 | WaveTrend cross (Cipher B waves: hlc3, 9, 12, SMA 3) | fast wave crossed above slow in the last 3 bars: +1 if the cross was below -60 (the big dot), +0.5 if below 0 | the mirror (above +60: -1; above 0: -0.5) |
| V5 | WaveTrend divergence | at a cross up below 0: the fast wave's lowest point since the previous cross up is higher than that previous one's, while price's lowest low is lower (both within 60 bars); holds 3 bars | the mirror at a cross down above 0 |
| V6 | Money Flow (Cipher B's: 200/3 x SMA 60 of (hlc3 - SMA 5 hlc3) / SMA 5 of its size, clamped ±100) | MF > 0 and MF > MF 3 bars ago | MF < 0 and below 3 bars ago |
| V7 | RSI 14 | crossed above 30 in the last 3 bars, or RSI regular bullish divergence (as V5, on RSI, at a cross above 30) | crossed below 70 / bearish divergence |
| V8 | Structure | swing pivots 5 bars each side (known 5 bars late): last two swing highs rising AND last two swing lows rising (+1); or a close above the last swing high in the last 10 bars (+0.5 if not already +1) | the mirror |
| V9 | Support / resistance (Cipher SR's levels: a high the two bars before climbed to and the two after fell from, on volume above its 6-bar average, known 3 bars later; the same for lows) | the bar's low came within 0.25 ATR 14 of the active support and it closed above it | the mirror at resistance |
| V10 | Volume profile (VPVR) | profile of the last 288 bars (5m: a day; 1m: 1440 bars), 50 price bins, value area 70%: low below the value-area low and close back above it, or low within 0.25 ATR above the point of control and close above it | the mirror at the value-area high / POC from below |
| V11 | VWAP | close above the day's VWAP (UTC day for crypto, the session for stocks) and VWAP higher than 3 bars ago | the mirror |
| V12 | Volume thrust | volume > 1.5 x its 20-bar average and close in the upper half of the bar | ... lower half |
| V13 | Stoch RSI (14, 14, 3, 3) | K crosses above D with both below 20 | above 80, crossing down |

ATR is Wilder's 14. No vote reads a future bar; each has a sabotage test that moves its reading one
bar earlier and must change it.

## The score and the entry

Score S = sum of w_i x V_i. Two weightings, both frozen before validation:

- **W-equal**: every weight 1.
- **W-fit**: L2 logistic regression (C = 1) on development bars only, label = "a long entered at
  the next open reaches +1R before -1R within 48 bars" (R = the initial stop distance below);
  weights are the coefficients; shorts use the mirrored votes and the same weights.

Entry, long: S crosses up through the threshold T (S >= T this bar, S < T last bar), no position
open. Short: S crosses down through -T. T is the 97.5th percentile of |S| on development bars
(per weighting, per timeframe, pooled over development assets), so about one bar in 40 is
eligible and far fewer cross. One position per asset at a time; no pyramiding.

Shorts are tested on both markets and reported apart from longs.

## The exit (the "minimum profit, then exit without a loss" rule)

- **Initial stop**: below the last confirmed swing low minus 0.1 ATR, but no closer than 1.0 ATR
  and no further than 3.0 ATR from the entry price. 1R = that distance.
- **Minimum profit**: when price reaches entry + 1R, half the position is closed there (the
  minimum profit taken), and the stop on the rest moves to entry + the round-trip fee (break-even
  after costs).
- **Reversal signs** close the rest at the next open, the first of: the fast wave crosses down
  above +60 (the opposite big dot) or with a bearish divergence (V5 = -1); a close below the last
  confirmed swing low (structure break); Money Flow crosses below 0; S <= -T; 48 bars held.
- Stocks: everything closed at the 15:55 bar's close.
- Fills: entries and signal exits at the next bar's open; stops and the target at their price, or
  at the open when the bar opens through them. When one bar reaches both the stop and the target,
  the stop is taken first.

Exit variants (on the same entries, counted in the tests):

- **E1**: the rule above.
- **E2**: all out at +1R, stop at -1R, 48-bar limit (no break-even, no reversal signs).
- **E3**: no partial; at +1R the stop moves to break-even after costs, then reversal signs only.

"Exit without a loss" cannot be promised: a trade that falls to its stop before reaching +1R loses
1R, and a gap can fill beyond the stop. What is measured is how often a trade closes at or above
break-even after costs.

## Costs

- Crypto: 0.10% per side (Binance spot taker), the primary; 0.04% per side (perpetual-futures taker)
  reported too.
- Stocks: 0.01% per side commission-equivalent plus 0.01% slippage per side.

## Controls

- **Random entries**: for each asset and period, the same number of longs and shorts at bars
  drawn at random from the eligible bars (stocks: in-session, before 15:00), with the identical
  exit rule. 5,000 draws; p = (k + 1) / 5,001, k = the draws whose mean net R is at least the
  strategy's (smallest possible p 0.0002, below Holm's first step of 0.05 / 12 = 0.0042).
- **Each vote alone**: V_i crossing to its signal value as the only trigger, same exits. Does the
  vote beat its best single part?
- **Buy and hold** over each period, for context only.

## Measures

Net mean R per trade (after costs), net % per trade, profit factor, win rate, share of trades
closing at or above break-even after costs, share reaching the minimum profit, trades per day,
maximum drawdown in R, all per asset and pooled. Confidence intervals by bootstrap over whole days
(10,000 resamples).

## The verdict (fixed now)

The tests: 2 weightings x 3 exits x 2 timeframes (stocks: 1) = 12 cells, longs and shorts pooled.
Holm across the 12 at 0.05 on the random-entry p.

The parent strategy is **good enough to put in front of Cody as a replacement candidate** only if
one cell, on the held-out period and held-out assets, at the primary costs:

1. has net mean R > 0 with its 95% day-bootstrap interval above 0;
2. beats its random-entry control after Holm;
3. is positive on at least 6 of the 8 held-out assets (5m) or 4 of 5 crypto (1m);
4. had the same sign on validation (2024).

Anything less is reported as no edge, with what came closest and why. If it passes, the next step is
not replacing anything: it is a forward test on bars after 2026-10-30, under its own pre-registration,
and only then a strategy in the app.

## Not in this test

- Cipher DBSI (its Python model is a research copy, not the app's; adding it later is its own test).
- Cipher C and Cycle Position (daily and weekly cycles; not readable on 1- and 5-minute bars).
- News, funding and macro (each null before on daily bars).
- Order-book and tape data (none held).

## Amendment 1 (2026-10-30, before any outcome): details the text above left open

Decided while writing the code, before any trade result, label rate or threshold was computed.

- **Swings** (V8, the stop, the structure-break exit): a bar is a swing high when its high is above
  the 5 highs before it and at least the 5 after (the first of equal highs), known 5 bars later;
  swing lows the mirror.
- **V4** reads the fast wave's value on the cross bar. **V7** is the cross of 30 / 70 in the last 3
  bars only: its divergence part fires only on such a cross, so it could never change the vote.
  **V12**'s average is of the 20 bars before the bar. **V13** is that bar only (not held).
- **V10**: the profile is recomputed once an hour (every 12 bars on 5m, 60 on 1m) from the last 288
  (1,440) bars ending at that bar and held until the next; each bar's volume is spread evenly over the
  bins its high-low range covers.
- **V3** on 5m reads the last closed clock hour (UTC buckets); an hour with no bars gives no reading.
- **Stocks**: entries (strategy and random) only on decision bars from 09:30 to 14:55 New York; the
  forced close is at the close of the last regular-session bar of the New York date (15:55, or earlier
  when bars are missing). Early-close days (13:00) are not in a calendar here: their after-hours bars
  count as session bars. Indicators run on every bar, extended hours included.
- **Warm-up**: the first 1,500 bars of each series are not eligible.
- **Exits**: the break-even stop applies from the bar after the one that reached +1R. Reversal signs
  act only after +1R (before it, only the stop and the 48-bar limit). A bar that opens beyond the
  target fills there at the open. Trades still open at the end of the data close at the last close.
  "At or above break-even" counts a net loss under 0.001% of price as break-even (the break-even stop
  itself leaves -2 x fee squared).
- **W-fit** has an intercept; it is not part of S. Labels on development bars of development assets
  that are eligible; the 1m fit pools the three development coins.
- **Periods** are assigned by the decision bar's date (UTC for crypto, New York for stocks); a trade
  belongs to the period it was entered in.
- **Random entries** are drawn per asset, with replacement, from that asset's eligible bars in the
  period, as many longs and shorts as the strategy took there; random trades may overlap. The
  strategy takes a signal only when its previous trade on that asset has closed (the new fill's bar
  is after the old exit's bar).
- **Parity**: the vectorised indicators match loops transcribed line for line from the C#
  (EMA, SMA, RSI, ATR, WaveTrend, Money Flow, Cipher SR levels) to 1e-14 on 6,000 bars each of
  Bitcoin and SPY 5m; not run against the C# binary itself. A causality check (history cut where
  each vote is nonzero and where each level changes) found no difference, and 19 look-ahead
  sabotages (each vote one bar early; EMA, swings, SR, profile, the hour's trend and VWAP reading a
  later bar) all made it fail. Eight hand-worked trades match the simulator; three simulator
  sabotages (target before stop, no break-even stop, reversal signs before +1R) each fail one or more.
