# Pine conformance bank cases

A case is a folder named after the case id holding exactly three files: `case.json`, the Pine
script, and the capture CSV.

## The case format

`case.json` has these fields:

- `id`: the case id; it must equal the folder name.
- `title`: the indicator's name.
- `script`: the Pine script file name.
- `capture`: the capture CSV file name.
- `symbol`: the TradingView symbol, for example `BITSTAMP:BTCUSD`.
- `interval_seconds`: the bar interval in seconds; it must be greater than 0.
- `captured`: the capture date.
- `source`: where the case came from.
- `licence`: the script's licence.
- `tolerance`: optional; a number >= 0, defaulting to 1e-9 when absent.
- `plots`: a non-empty list of unique plot titles in column order.
- `notes`: optional free text.
- `syminfo`: optional object with the symbol's `syminfo.*` values as TradingView showed them, for
  example `tickerid`, `timezone`, `session`, `type`, `currency`, `mintick` and `pointvalue`. Its
  `timezone` is also the chart's time zone. Fields left out read as na or empty text.
- `last_bar_forming`: optional, default false. True when the capture's last bar was still forming,
  so TradingView had run it as live updates; the harness replays that bar as two updates after the
  history, which leaves `barstate.isnew` false on it, as the BTCUSD 4h capture showed.
- Unknown fields are ignored.

The capture CSV is RFC 4180, comma separated, with a header row. The header is
`time,open,high,low,close,volume,` followed by exactly the titles in `plots`, in that order.
Titles may contain commas or quotes, so quoting must be honoured. `time` is UNIX seconds (UTC) as
an integer, and times must be strictly increasing. Every other cell is a number in invariant
culture, or empty, which means `na`. OHLC cells must never be empty. Volume may be empty, which
loads as `NaN` in the bar. A case must have at least one bar.

The loader refuses a missing file or field, a wrong header, a row with the wrong number of cells,
a non-number, an empty OHLC cell, times that are not strictly increasing, zero bars, and an `id`
that differs from the folder name. Each error names the case folder, the file, and the row or
field at fault.

## How to run it

From the repository root:

```
dotnet run --project AccessibleTrader.StrategyLab -- pine-bank --verbose
```

Options:

```
pine-bank [--cases <folder>]... [--case <id>] [--engine att|pinets|all] [--pinets <folder>]
          [--node <path>] [--json <out file>] [--verbose]
```

The default case roots are `AccessibleTrader.Tests/Fixtures/PineBank` and the local
`strategy-lab-data/pine-bank/cases`. The command compares each engine's plots with the case's
captured TradingView values using the rule `|ours - tv| <= tolerance * max(1, |tv|)`, where `na`
must match `na`. It exits 0 always except for bad arguments or a case that fails to load (exit 2).

## Licence rule

A case is committed to this repository only when its script's licence allows it and its values
are not TradingView data. A script whose licence does not allow redistribution, and any case
whose bars or values were captured from TradingView, stay in the local
`strategy-lab-data/pine-bank/cases/` folder, which is not committed. The self-test case here is
synthetic and may be committed.

PineTS is AGPL-3.0. It is used for development only, installed separately in its own folder,
never copied into this repository, and never shipped with the terminal.
