# Cody's top-down Cipher method: pre-registration

Written 2026-12-15, before any outcome of the rules below was computed. **This file is committed
before the script that tests it is run. The commit time is the proof.** Nothing below may be edited
after the results exist; corrections go in the findings file.

## Why this test, and how it differs from what came before

The hindsight look earlier today (`docs/CIPHER_TURNS_FINDINGS.md`) tested every Cipher dot, and a
few single filters. Cody's answer: that is not how he trades. In his words:

> I'd identify my environment by looking at the weekly, seeing where money flow is, look at the
> daily, see what direction the money flow is and on what side. When I look at the momentum waves
> to see where in the cycle in the larger timeframe the smaller one is to help identify which red
> dot might be the one I want to take or green dot whichever the case. I know that by looking at
> momentum waves that if small red dots print below 0, there's continued downward pressure and that
> kind of thing doesn't change over night. I use the 10 20 and 200 as zones to target, not specific
> levels to hit, if price is below the 10, gets a pop but money flow can't seem to stay green and a
> large red dot prints, I'd probably take it, or perhaps just a blood diamond prints and there's no
> upward momentum to be seen. [...] Even as I look at the chart in real time I know many green dots
> aren't for buying.

So this test stacks his filters, top down, and asks whether the dots that pass them are better than
a random moment in the same environment. Setup grader round 2 (`docs/archive/SETUP_GRADER_ROUND2_MC_PREREG.md`)
tested the Market Cipher school's longs on daily bars with a weekly environment. This one differs:
1-hour entries, a weekly AND daily environment, the 4-hour wave as the "larger timeframe" cycle,
shorts as well as longs, and his failed-pop condition.

## What I had already seen

- Everything in `docs/CIPHER_TURNS_FINDINGS.md`, which used **BTC 1h from 2024-09-03 on**, BTC 4h
  from 2016-11, and BTC daily from 2014-06. In it, the 1h big red dot with the last-closed 4h and
  daily money flow red fell over 72 hours in 66% of 58 cases (36 episodes), about 1 in 25 by chance
  with about 80 cells read. That is the candidate tested here as P5/P6.
- In the same look, small red dots ("B small red (cross down)") were tabled on BTC 4h and 1h, but
  never split by whether the wave was below 0.
- No ETH Cipher data at any timeframe, and no BTC 1h before 2024-09, had been looked at.
- Every threshold below that is not Cody's comes from no data and is frozen as written.

## Data

Bitstamp, fetched 2026-12-15 into `strategy-lab-data/fresh-2026-12-15/topdown/` (gitignored).
Cipher A and B come from the shipped engine through `cipher-dump`. Weekly bars are built from daily
bars with the app's own `ResamplerService` (`cipher-dump --resample 1w`), weeks starting Monday UTC.

| Series | Range |
|---|---|
| BTC 1h | 2016-09-08 to 2026-12-15 |
| BTC 4h, 1d, 1w | 2016-11-30 / 2011-08-18 / 2011-08-15 on |
| ETH 1h, 4h, 1d, 1w | 2017-08-16 / 2017-10-30 / 2017-08-16 / 2017-08-14 on |

**Samples:**

- **BTC out of sample:** 1h trigger bars from 2016-09-08 to 2024-08-31 23:00 whose 72-hour window
  also ends by then.
- **ETH:** all of it.
- **BTC from 2024-09-03:** the in-sample period, reported and labelled, never counted toward a verdict.

**Warm-up:** a bar is used only when every value it needs is defined (not NaN), and the weekly series
has at least 60 closed weeks behind it. Undefined is excluded, never counted as "off".

**No lookahead:** a higher-timeframe value is the one from the last bar of that timeframe that had
CLOSED by the close of the 1h trigger bar (its start plus its length is at or before the 1h bar's
start plus one hour).

## Names

- MF = `B.Money Flow Wave`. Wave = `B.Wave Trend`; its signal line = `B.Wave Trend 2`.
- Big red dot = onset of `B.Overbought Cross Down`. Big green dot = onset of `B.Oversold Crossover`.
- Small red dot = onset of `B.WaveTrend Cross Bear`. Small green dot = onset of `B.WaveTrend Cross Bull`.
- Blood diamond = onset of `A.Blood Diamond`.
- Onset = the value is defined on this bar and was NaN on the bar before.
- EMA10 = exponential average of closes, span 10, on that timeframe.

## The rules

### Short setup S, on the 1h trigger bar i

| Filter | Cody's words | Rule (my translation, frozen) |
|---|---|---|
| W | "the weekly, seeing where money flow is" | last closed weekly MF < 0 |
| D | "the daily, what direction the money flow is and on what side" | last closed daily MF < 0, and lower than the daily MF one day before it |
| C | "where in the cycle in the larger timeframe the smaller one is" | last closed 4h wave < its signal line (pointing down) and > −60 (not already oversold) |
| Z | "price is below the 10" | last closed daily close < daily EMA10 |
| F | "gets a pop but money flow can't seem to stay green" | 1h MF was above 0 on at least one of the 48 bars before i, and 1h MF on i is lower than on i−1 |
| T | "a large red dot prints, or perhaps just a blood diamond prints and there's no upward momentum" | big red dot on i, OR blood diamond on i with 1h MF ≤ 0 |

S = W and D and C and Z and F and T.

### Long setup L, the mirror (my mirror; Cody described the short side)

W: weekly MF > 0. D: daily MF > 0 and higher than the day before. C: 4h wave > its signal line and
< +60. Z: daily close > daily EMA10. F: 1h MF was below 0 on at least one of the previous 48 bars,
and 1h MF on i is higher than on i−1. T: big green dot on i. Cipher A has no exact mirror of the
blood diamond, so L has one trigger.

### The earlier candidate, K

Short on a 1h big red dot when the last closed 4h MF < 0 and the last closed daily MF < 0.

### Cody's pressure claim, P

"If small red dots print below 0, there's continued downward pressure." Short on a small red dot
printed with the wave below 0. The mirror (small green dot above 0, long) is reported, not counted.

## Trades and outcome

- Signal on bar i's close. Enter at bar i+1's open. **Primary outcome: the return to the close
  72 bars after entry (72 hours on 1h, 12 days on 4h), signed so a win is positive** (a short wins
  when price falls).
- One trade at a time: a signal inside the 72 bars of an open trade is skipped.
- Report: trade count, mean signed return, median, win share, and the mean net of 0.10% round trip.
  The test is on gross returns; costs cancel against a control that also pays them.

## Controls and the test statistic

- **Primary control, same environment, no trigger.** For S: random 1h bars where W, D, C and Z hold
  (F and T dropped). For L: the mirror. For K: random bars where the 4h and daily MF are below 0.
  For P: random bars of all kinds (the claim is that price keeps falling, against normal).
- Each draw picks the same number of bars as the setup produced, under the same one-at-a-time
  spacing rule. 5,000 draws, seed 20261215.
- **p = the share of draws whose mean signed return is at least the setup's** (one-sided).
- **Secondary controls, reported, not counted:**
  - S and L against all bars (does the environment matter at all);
  - P against random bars where the wave is below 0 and below its signal line (does the dot add
    anything to the state it prints in).

## The counted tests and the verdict rule

Eight primary tests, Holm-corrected as one family:

| Test | Rule | Sample |
|---|---|---|
| P1 | S | BTC 1h out of sample |
| P2 | S | ETH 1h |
| P3 | L | BTC 1h out of sample |
| P4 | L | ETH 1h |
| P5 | K | BTC 1h out of sample |
| P6 | K | ETH 1h |
| P7 | P | BTC 1h out of sample |
| P8 | P | ETH 4h |

**Verdict, per rule:**

- **Edge:** Holm p < 0.05 on both assets, same sign, and the net mean is positive on both.
- **One asset only:** Holm p < 0.05 on one asset, and the other agrees in sign.
- **No edge:** anything else.

**Counts first.** Before any outcome is computed, the script prints the trade counts. A primary test
with fewer than 20 trades is reported as underpowered and cannot support a verdict, either way.

## Reported beside the verdict, not counted

- Each trigger of S separately (big red dot, blood diamond).
- Drop-one ablations of S and L: each of W, D, C, Z and F removed in turn.
- The 24-hour horizon.
- BTC from 2024-09 (in sample).
- The P mirror (small green above 0, long).

None of these can change a verdict. If one looks striking, it is a candidate for a further
pre-registration, not a finding.

## What this cannot tell

- Cody's method is discretionary. He reads EMA zones as targets, judges "no upward momentum" by
  eye, and picks the timeframe pair to fit the moment. These rules are one fixed reading. A null
  says this reading has no edge, not that his judgment has none.
- Exits are fixed at 72 hours. He exits at zones. Exits are tested elsewhere
  (`docs/archive/EXIT_FINDINGS.md`) and mechanical exits had no skill.
- Two crypto assets that move together. Agreement between them is weaker evidence than it looks.
