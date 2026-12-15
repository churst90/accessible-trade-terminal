# Cipher B and Cipher A at BTC's turning points (2026-12-15)

Exploration from hindsight, not a test. Nothing here was pre-registered, so nothing here is evidence of an edge.
It generates hypotheses; any one worth trading needs its own pre-registered run on data not used here.

## The question (Cody, 2026-12-15)

Looking back at BTC on the daily (and the 4h and 1h he trades), were the big Cipher B dots, or the places just
before them, objectively good places to buy or sell, once market context is taken into account? Did Cipher A's
markers line up with them? What did the key turning points have in common? He also watches the 10/20/50/200 EMAs,
fib retracements and extensions, previous swings, and money flow across timeframes. His example: a big red 1h dot
near 50k marked the local top, then big red 30m dots and blood diamonds followed and he sold at 45,276.

## Method

- Data: Bitstamp BTC/USD 1d (2014-06 to 2026-12-15), 4h (2017-06 on), 1h (2024-10 on); MEXC BTC/USDT 30m for
  the last 11 days. Fetched 2026-12-15 into `strategy-lab-data/fresh-2026-12-15/` (a new folder, so the hashed
  inputs of earlier pre-registered studies are untouched).
- Signals: the shipped indicator engine, every component, via `dotnet run -- cipher-dump --snapshot <file> --out
  <csv>` (`CipherDumpCommand`). A marker counts on its first bar only.
- Turning points: ZigZag on closes, 25% on the daily, 10% on the 4h, 5% on the 1h. These are hindsight labels;
  each is known only after the reversal. "At a turn" means within 7 daily or 6 intraday bars of one.
- Both directions, every time: what the signals looked like at the turns, and, for every bar a signal fired, how
  often it was at a turn (against the share of ALL bars that are) and what price did next (entry at the next open).
- Scripts: `AccessibleTrader.StrategyLab/analysis/cipher_turns/` (`study.py`, `commonalities.py`,
  `htf_and_alignment.py`, `recent_episode.py`); set `CIPHER_DUMP_DIR` to the folder holding the dumped CSVs.

## What the turns had in common

| | Daily lows (26) | Daily highs (26) | 4h lows (118) | 4h highs (118) |
|---|---|---|---|---|
| Wave past -60 / +60 within the window | 73% | 77% | 69% | 70% |
| Big dot within the window | 65% | 62% | 59% | 56% |
| Money flow red at the turn | 54% | 8% | 81% | 26% |
| Price below EMA50 | 96% | 0% | 97% | 7% |
| Price below EMA200 | 69% | 8% | 83% | 24% |

A low comes after a fall, so the oscillator is deep, money flow is red and price is under its averages. That is
what a low is, measured three ways. Retracement depth of the leg before was spread wide (daily lows: quartiles
0.57 / 1.04 / 1.45) and landed within 0.05 of 0.382, 0.5, 0.618 or 0.786 in 19 to 31% of turns; a number drawn
evenly across the same range does so 31% of the time. Fib levels did not mark the turns.

## The other direction: every time the signal fired

Daily, 2014-06 to 2026-12. Base rate: 8.8% of all days are near a swing low.

| Buying | n | At a low | 30 days later, median | Up after 30 days |
|---|---|---|---|---|
| Any day | 4581 | 8.8% | +2.4% | 56% |
| Any day below EMA200 | 1829 | 14.5% | +0.9% | 53% |
| Wave below -60, no dot yet | 402 | 32.3% | -0.3% | 49% |
| Big green dot | 58 | 36.2% | +1.7% | 55% |
| Big green dot below EMA200 | 45 | 40.0% | +1.5% | 56% |
| Cipher A green dot | 51 | 5.9% | +0.0% | 51% |

| Selling | n | At a high | 30 days later, median | Fell after 30 days |
|---|---|---|---|---|
| Any day | 4581 | 8.8% | +2.4% | 44% |
| Big red dot | 110 | 23.6% | +5.9% | 35% |
| Cipher A blood diamond | 23 | 4.3% | -3.0% | 65% |
| Cipher A yellow X | 27 | 0.0% | -0.5% | 52% |

The 4h and 1h say the same (full output from `study.py`): big dots are near a turn 3 to 4 times as often as a
random bar, the bare state "wave past ±60" is nearly as good at that, and the trade that follows is within a
fraction of a percent of buying or selling any bar. About 30% of dots are at a turn; the other 70% fire inside a
move that keeps going, and those cancel the good ones. Big red daily dots are worse than random for selling: they
fire in strong uptrends (95 of 110 above EMA200) and price was higher 30 days later 65% of the time. Blood diamonds
and yellow X's are near a high LESS often than a random bar (lift 0.0 to 0.6 on every timeframe).

Buying just before the dot (wave below -60, curling) was worse than buying the dot and worse than a random day.

## Does Cipher A line up with Cipher B?

- Every big red dot on every timeframe has a Cipher A red diamond on the same bar (100%): both are the wave
  crossing down, so the "agreement" is one calculation shown twice.
- Blood diamonds print with the wave near zero (median -1), a median 73 to 142 bars after a big red dot. They come
  after the drop has begun, never with the dot (a big red dot then a blood diamond within 5 bars: 0 cases).
- Daily, a big green dot followed within 5 bars by an A green dot or blue triangle: 4 cases, all up 30 days later.
  On the 4h (35 cases, up 57%) and 1h (17 cases, up 41%) it is nothing. Four cases are an anecdote.

## Money flow across timeframes (1h, Oct 2024 to Dec 2026)

Higher-timeframe values are taken from the last CLOSED 4h and daily bar.

| Short setup | n | Fell within 72h |
|---|---|---|
| Any hour | 19257 | 49% |
| Money flow red on 1h, 4h and daily | 3462 | 44% |
| 1h blood diamond, all three money flows red | 34 | 29% |
| 1h big red dot | 310 | 53% |
| 1h big red dot, 4h and daily money flow red | 58 (36 separate episodes) | 66% (64% of episodes) |

"Red across the board" was followed by bounces more often than by further falls, and a blood diamond in that state
was followed by a fall only 29% of the time. The one cell that leaned the expected way is the 1h big red dot with
the 4h and daily money flow red: 23 of 36 episodes fell. On its own that is about a 1 in 25 chance result, and
around 80 cells were read for this note, so several that good are expected by luck. It is the only candidate.

## The 51k top (Dec 2026)

The 1h printed a big red dot at 16:00 UTC on 2026-12-09 (close 50,678), one hour before the 51,086 high. The same
chart printed big red dots at 46,374 (Dec 6) and 48,070 (Dec 7), each followed by higher prices, and the 30m printed
four in a row on Dec 9 at 48.2k, 48.7k, 49.6k and 50.7k. Blood diamonds printed at about 47k on Dec 8, 9, 11 and 14;
the Dec 9 one came before the run to 51k. Since then the 1h has printed big green dots at 46.6k, 46.8k, 45.7k and
44.1k. The dot at the top was right; the run of dots around it is what the history above describes.

## Verdict

No Cipher B dot, Cipher A marker, money flow state, EMA position or fib level, alone or in the combinations tried,
picked BTC turning points well enough to beat buying or selling a random bar. The dots are near turns more often
than chance because turns are where the waves are stretched; most stretched waves are not turns. Consistent with
every earlier Cipher round (`docs/archive/EXACT_CIPHERS_RERUN_FINDINGS.md`: no edge).

One hypothesis to test properly, if wanted: a 1h big red dot with the last closed 4h and daily money flow red, short
for 72h. Pre-register it and run it on Bitstamp 1h from 2017 to 2024-09 and on ETH, none of which this note used.

## Caveats

- Hindsight labels, many looks, no correction; 72h and 30-day windows overlap and dots cluster, so counts overstate
  the independent evidence.
- One asset; the 1h window (Oct 2024 to Dec 2026) is mostly a falling market.
- No costs, no stops. Medians and hit rates only; no permutation null was run, because nothing came close enough
  to need one.
- Bitstamp BTC/USD, not MEXC BTC/USDT; Cody's 30m and 1h charts may differ by a bar here and there.
