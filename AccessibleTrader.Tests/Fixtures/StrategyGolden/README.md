# Strategy golden files

These JSON files freeze today's `StrategyBacktester` results for the cases in
`AccessibleTrader.Tests/StrategyGolden/StrategyGoldenCases.cs`: every trade row with all its
fields, the result metrics, the final equity, the equity curve and the speech summary.

They are the guard for the planned rebuild into one runner and one simulated broker: every
strategy that runs today must produce exactly the same trades after the rebuild.

The files are read from this source directory by `StrategyGoldenTests`, not created on demand.
A missing file fails with:

    No golden file for {case}. Regenerate with ATT_REGENERATE_STRATEGY_GOLDEN=1.

## Regenerating

Set `ATT_REGENERATE_STRATEGY_GOLDEN=1` and run
`StrategyGoldenTests.Every_case_matches_its_golden_file`. The test writes every file and then
fails on purpose with:

    Regenerated N golden files; unset the variable and run again.

Unset the variable and run again; the match test must pass.

## Rule for regeneration

A regeneration is only allowed when a change MEANS to alter trades. The `docs/CHANGES.md`
entry for that change must say which cases changed and why. A change meant not to alter
trades must leave every golden file unchanged.
