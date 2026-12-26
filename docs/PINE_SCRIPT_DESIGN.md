# Pine Script import: design and plan for the next stage

Written 2026-12-20 at Cody's request ("fully and properly implement pinescript such that users can
import pinescript indicators right from trading view by copy pasting their code"). It replaces the
six-step outline in `docs/TODO.md` ("Full Pine Script in the script editor", Cody 2026-11-19).
**Status: plan only, nothing built.** The open questions at the end need Cody's answers before
phase 0 starts; the recommendations beside them are what this plan assumes until he says otherwise.

"Pine Script" is TradingView's trademark. The terminal describes this feature as "runs Pine Script
v5 and v6 indicators" and never suggests it is made or endorsed by TradingView.

## The goal, stated as a test

A user opens an open-source indicator on TradingView, copies its source, opens the terminal's script
panel (Alt+Comma), pastes it and presses one button. Then:

1. The indicator is on the chart, with every plot, level, fill, background colour, marker, label and
   table the script draws, in the pane TradingView would put it in.
2. On the same bars, every value it computes equals TradingView's, within a stated tolerance, on
   every bar, including the bars where it is `na`.
3. It updates live as the forming bar changes, and settles when the bar closes, the way TradingView's
   runtime does.
4. It is **heard** like a built-in indicator: arrowing, bar-close speech, near-level speech, its
   markers as signals, colour changes named, alerts on its lines and on its own `alertcondition`s,
   and its tables readable as tables.
5. Its inputs are in the Properties dialog as proper controls, named as the script names them.
6. It survives a restart, and works on every platform the terminal runs on, including the native
   Mac app and the website if Cody allows it there.
7. When a script uses something that cannot work (below), the terminal says so by name and line at
   import, before anything is drawn. It never runs a quietly different calculation.

"Fully" in this plan means: every part of the language, and every built-in function and variable in
TradingView's reference manual for v5 and v6, except the short list under **What can never work**.
The conformance bank (verification, below) is what proves it, not reading the manual.

## What exists today, and why it cannot be extended

Checked 2026-12-20 by reading the code (two independent searches, then the points below re-read by
hand). Nothing here was run unless it says so.

- **`AccessibleTrader.Core/PineScript/PineTranspiler.cs`** (645 lines) rewrites Pine into C# with
  regular expressions. It has no parser, so it cannot follow `if`/`for` blocks, user functions,
  tuples, `switch`, types, methods, arrays or maps. The C# it emits implements `ICustomIndicator`
  and goes through the normal Roslyn compile in the sandbox worker. It is reachable from the scripts
  panel's "Transpile from Pine Script v5" box (`CustomScriptsModal.razor:155-164`, `:510-536`).
- Its formulas are not TradingView's, read from the code it emits (not run): RSI averages gains and
  losses with a plain mean where `ta.rsi` uses Wilder's smoothing (`ta.rma`); ATR uses a simple
  average where `ta.atr` uses `ta.rma`; every input is cast to `int`, so a `1.5` multiplier becomes
  `1`; `ta.macd`, `ta.bb` and `ta.stoch` keep only their first output; `var` is deleted, not kept;
  `request.security` becomes `NaN`; `overlay=` is read and then ignored. Its 8 tests
  (`PineTranspilerWarningsTests.cs`) check warnings only; none compiles the output or checks a value.
- **`ICustomIndicator`** (`AccessibleTrader.Sdk/Interfaces/ICustomIndicator.cs`) returns only
  `double[][]`, one array per named component, from numeric parameters. It cannot say a colour, a
  colour per bar, a pane, a level, a fill, a marker, a style, a bool, string, colour or source
  input, or an alert. The host also ignores its `DisplayTypes` and guesses each component's type,
  colour and speech from its name (`IndicatorModelFactory.cs:33-75`) and its pane from its id
  (`PaneAssignmentService.cs:85-113`). Arrays past `ComponentNames.Length` are dropped
  (`IndicatorEngine.cs:87-99`).
- **Custom indicators are not heard like built-ins.** `IndicatorEngine.GetProvider` searches only
  `IIndicatorProvider`s, so a custom series gets the generic speech template, no detail fact, no
  default levels, and is not offered to the strategy builder (`SignalCatalog` walks providers only).
- **Every live tick recomputes the whole history** for a custom indicator and keeps the last value
  (`IndicatorEngine.cs:101-122`). There is no per-bar state, so `var` and `varip` cannot mean what
  they mean in Pine.
- **Nothing compiles a saved script at startup.** The only caller of `CompileIndicatorAsync` is the
  scripts panel's Compile button (`CustomScriptsModal.razor:372`, checked by grep). A custom series
  saved in a workspace therefore probably computes nothing after a restart until the user opens the
  panel and compiles again. Inferred from the code, **not seen at runtime**; filed in TODO separately.
- **The native Mac app and iOS refuse all scripts** (`RoslynScriptingService.CreateDefaultLauncher`,
  `RefusingScriptWorkerLauncher`), because they cannot start the sandbox worker.

Building on the transpiler would mean writing a real parser anyway and then fighting C#'s semantics
for every Pine rule (series, `na`, history on any expression, per-call-site state, rollback). The
plan below replaces it. The C# scripting path stays, for C#.

What the plan reuses: the chart's series model and renderers (`ChartSeries.cs`: line, step line,
histogram, area, cloud, dots, arrows, triangles, value labels, `MarkerAnchor`, `BackgroundTint`,
`LevelDescriptor`, `CloudFillConfig`, companion arrays for labels, paths and boxes), the speech
system (`IIndicatorProvider` speech hooks, `IndicatorMetadata` templates, `DrawingSpeech`), alerts
(`AlertEvaluator`, `AlertScope`), other-timeframe data (`IMultiTimeframeDataService`,
`ResamplerService`, the Cipher B higher-timeframe mapping as a model), `AtomicFile` and the corrupt-file
quarantine, and the strategy contract (`ITradingStrategy`) for the strategy phase.

## The decisions

### D1. An interpreter inside Core, not a translation to C#

Pine source is parsed, type-checked and run by a Pine runtime written in C# in
`AccessibleTrader.Core`. The script is data to that runtime, not code the computer runs.

- **Why it is safe without the sandbox worker.** The runtime gives a script no way to reach files,
  the network, reflection or the rest of the terminal: Pine itself has none, and every built-in is
  our own code. What a hostile or careless script can still do is use time, memory or stack, so the
  runtime enforces budgets (D6). The worker sandbox exists because C# can do anything; Pine cannot.
- **Why it is better for users.** No compile step; errors point at the Pine line and column, not at
  generated C#; it runs on the native Mac app and iOS, where Roslyn scripts are refused; the source
  re-loads in milliseconds at startup, which removes the restart gap above for Pine scripts.
- **Speed.** The parsed script is lowered once into a tree of pre-bound C# delegates over fixed slots
  (no dictionary lookups, no boxing on the hot path), then run once per bar. Targets in phase 3.
  If a script turns out too slow, compiling the same lowered form with `System.Linq.Expressions` is
  a later option on platforms that allow it; the design does not depend on it.

### D2. TradingView's execution model, exactly

A Pine script is run once per bar, from the first bar to the last, with every variable a series
that remembers its past values. On the forming bar the script is run again on every update, and
everything it did on that bar is rolled back before each re-run, except `varip` variables. When
the bar closes, its last run is committed. The terminal's live path already separates "forming bar
updated" from "bar closed" (`IndicatorOrchestrator.RecalculateLastAsync` settles the closed bar,
then updates the forming one), so a Pine indicator gets true incremental updates: one bar's run per
tick, not the whole history.

Where TradingView's documentation and its behaviour differ, its behaviour wins, as recorded by the
conformance bank.

### D3. A Pine indicator is a first-class indicator

The runtime's host implements the same contract built-in indicators use (`IIndicatorProvider` with
full `IndicatorMetadata`), created per imported script, not `ICustomIndicator`. The script itself
declares what the metadata needs: plot titles become component names, plot styles become display
types, `hline`s become levels, `fill`s become clouds, `overlay=true` chooses the price pane. So a Pine
indicator gets the same arrowing, bar-close speech, levels, near-level speech, detail facts, alerts
and strategy-builder entries as a built-in, through the same code, with no second path to keep in
step.

### D4. The ground truth is TradingView's own numbers on TradingView's own bars

TradingView keeps the chart's bars and every plotted value of every indicator in the page's memory,
and a script driving the browser can read them all (the "Export chart data" menu writes the same
values to a CSV, but only on paid plans). Running our runtime on exactly those bars and comparing plot by plot
removes every difference in data (venue, session, adjustments) and leaves only differences in the
runtime. That bank, not the manual, decides every question of meaning.

### D5. Refuse by name, never approximate silently

At import the runtime knows every function and variable the script uses. If one is not supported
yet, or can never be (below), import stops and says which, where, and why, for example:
*"Cannot run this script: line 42 uses request.financial, which is TradingView's own data and is not
available here."* There are no `NaN` stubs.

One exception, and only for display: if a script uses an output the terminal cannot show yet (for
example a `polyline` before phase 10), it runs, and the import report says what was left out. That
is allowed only where leaving it out changes no value the script computes or plots.

### D6. Budgets instead of a process sandbox

The runtime counts work and refuses to exceed limits. Each limit, when hit, stops that script with
a spoken error naming the limit; the terminal and other indicators carry on.

| What | Limit (starting point, tuned in phase 3) | Why |
| --- | --- | --- |
| Source size | 1 MB, 20,000 lines | Paste size; parse time |
| Nesting depth while parsing and binding | 200 | A stack overflow ends a .NET process and cannot be caught |
| Work per bar | a step budget, about 2 million steps | TradingView stops loops that run too long |
| Whole calculation | 5 s for the history, 100 ms per live update | Matches the C# worker's 5 s |
| History kept per series | `max_bars_back`, inferred, at most 5,000 | TradingView's own limit |
| Collections | 100,000 elements per array, matrix or map | TradingView's own limit (its error RE10043, checked in phase 3) |
| Drawings | TradingView's per-type limits (`max_lines_count` and the rest) | Same behaviour as TradingView |
| Strings | none | TradingView has no string length limit (checked in phase 3) |

Phase 3 checked the figures on TradingView: collections stop at 100,000 elements (RE10043), the whole
calculation has a time limit (RE10110), and strings have no limit, so the 4,096 first planned here is
dropped. On TradingView a runtime error blanks the whole study, not only the bars after it; ours
stops at the bar and keeps what came before, and phase 5 decides what is shown and said.

Pine has no recursion (a function may not call itself), and the binder enforces that, so the
runtime never recurses on the script's behalf. The runtime runs on a thread pool thread with a
cancellation token, never on the UI thread.

### D7. The source is what is stored

The imported script's source, its name and its inputs' values are saved; nothing generated is. On
load the source is parsed and bound again (milliseconds). If an update to the terminal ever fails to
load a script that loaded before, the series stays on the chart marked "not running", the error is
spoken once, and nothing is deleted.

### D8. The regex transpiler goes when phase 7 ships

The "Transpile from Pine Script v5" box and `PineTranspiler.cs` are removed when the new import
covers what it claimed. Its 8 tests go with it. The C# script editor and `.atpkg` stay.

Done 2026-12-22 in phase 7: `PineTranspiler.cs`, `PineTranspilerWarningsTests.cs` and the
Transpile button are gone. The paragraphs above that describe the transpiler record what was
there on 2026-12-20; the file no longer exists.

## Sources and existing engines (evaluated 2026-12-21)

Cody asked (2026-12-21) whether a public language reference or library could do some of this without
working through TradingView's page. Four exist. Each was installed and run, not only read; the runs used
the captured cases under `strategy-lab-data/pine-bank/`, outside the repository.

| Source | What it is | Licence | What it is used for |
| --- | --- | --- | --- |
| TradingView's Pine Script v6 Reference Manual (tradingview.com/pine-script-reference/v6/) and User Manual (tradingview.com/pine-script-docs/) | The language definition: every built-in's signature and description; the User Manual gives Pine versions of many `ta.*` functions | TradingView's terms; read, not copied | The source for `pine-builtins.json` and for the built-in self-checks. It does not settle edge cases; the bank does (D4). |
| pynescript 0.3.0 (github.com/elbakramer/pynescript) | An ANTLR4 grammar of Pine v5 and v6, and a Python parser built from it | LGPL-3.0-or-later | The written spec of the syntax, and a second parser to compare ours with (phase 1). It parsed every v6 feature tried (enums, user types, methods, `import`, tuples, `switch`, `for ... in`, `while`, generic types, maps) and wrapped lines, and rejected broken code, with poor messages. |
| hoox-pyne 0.7.9 | A fork of pynescript | AGPL-3.0-or-later; installing it **overwrites** pynescript's own files | Not used; the original LGPL package is. |
| PyneCore 6.18 (github.com/PyneSys/pynecore) | A Python runtime with Pine's meaning | Apache-2.0 | It runs its own Python form of a script; turning Pine into that form needs PyneSys's paid online compiler, so it cannot run pasted Pine offline. Read for behaviour only. |
| Apache Commons Math 3 (commons.apache.org/proper/commons-math/) | The JVM maths library whose symmetric eigen-decomposition TradingView's eigenvector signs follow (found 2026-12-22) | Apache-2.0 | Its tridiagonal reduction and QL algorithm are ported into `PineLibraryMatricesSpectral.cs`, attributed in the source. |
| PineTS 0.13.1 (github.com/LuxAlgo/PineTS) | A Pine to JavaScript transpiler and runtime, the most complete open one | AGPL-3.0-only (LuxAlgo also sells a commercial licence) | A second reference engine in the harness, never shipped (below). |

### PineTS against TradingView's captured values

On BATS:AEP 1D (16,345 bars), with the comparison rule from Verification (relative 1e-9, `na` must
match `na`):

- **probe** (4 plots): all 4 match.
- **stress1** (46 plots: `var` state, history references, `nz`, `fixnan`, pivots, 8 moving averages,
  MACD, Bollinger, stoch, CCI, MFI, DMI and ADX, SAR, Supertrend, TSI and other oscillators,
  `crossover`, `barssince`, `valuewhen`, `percentrank`, `correlation`, an array window in a `for` loop,
  time functions): **42 match**. PineTS rounds its output to 10 decimal places, which the tolerance
  absorbs. The four that do not:
  - `ta.mfi`: first wrong on 2005-05-26, the first bar where `hlc3` does not change at all
    (TradingView 53.642, PineTS 49.651); 56 bars over tolerance.
  - `ta.dmi`, ADX: drifts from 2004-12-08; 268 bars over tolerance, worst 0.02.
  - `ta.supertrend`, both outputs: on the first bar TradingView gives the line as 0 and the direction
    as 1 (direction 1 on bars 0 to 8); PineTS gives `na`.
- **What it reports besides values:** each plot's title, colour, width and style; `hline` levels with
  their line style; which two plots a `fill` joins; `plotshape` markers; background colours; and the
  labels, lines, boxes and tables a script draws. That is what the outputs table (below) needs.
- **Speed for stress1:** 1.8 s in Node; 2.1 s inside .NET through ClearScript (V8), of which 0.15 s is
  loading PineTS; 49 s through Jint (a JavaScript engine written in C#), with the same values.

The four misses are exactly the kind of rule only a capture finds. Each becomes a bank case of its own.

### Does this change the direction? Partly

**Embedding PineTS in place of our own runtime (D1) was weighed and is not recommended:**

- **It cannot meet goal 6.** ClearScript's V8 (7.5) ships for Windows, Linux and macOS only, with no
  Android, iOS or Mac Catalyst build, and the native Mac app is a Mac Catalyst build. Jint runs
  everywhere but took 49 s on stress1, ten times the 5 s budget (D6).
- **Size:** V8's library adds 57 MB (unpacked, Linux x64) to every desktop download.
- **Correctness we could not own:** it already differs from TradingView on 4 of 46 plots, and fixing
  that means carrying a fork of someone else's fast-moving code.
- **Safety we could not state:** a pasted script would become JavaScript running inside the terminal.
  Whether its transpiler can be made to emit arbitrary JavaScript was not checked, and D1's promise
  ("a script has no way to reach anything") would rest on code we do not write.
- **Not checked:** its live-update path on a forming bar.
- **Licence is not the blocker.** AGPL-3.0 and the terminal's GPL-3.0 may be combined (section 13 of
  each), and the terminal's source is already public, which is what the network clause asks of a hosted copy.

A quicker preview (PineTS on the desktop now, our runtime later) was also weighed and is not
recommended: phases 5 to 7 (chart, speech, inputs) could be shared, but it would ship values already
known to differ from TradingView, against D5, and would not run on the Mac app or mobile.

**What changes:**

1. **A second reference engine.** PineTS joins the harness as a development tool only, run with Node
   from `strategy-lab-data/`, never in the terminal or its tests. TradingView's captures stay the truth
   (D4). PineTS adds: a check of scripts the free plan cannot capture (two indicators per chart, the
   calculation time limit), reported as "agrees with PineTS", never as "matches TradingView"; and,
   when our runtime and TradingView disagree, a third opinion on which rule is involved.
2. **The parser has a written spec.** Phase 1 follows pynescript's grammar, and runs its Python parser
   over the bank and the public scripts beside ours: any script one accepts and the other rejects is
   looked at. Ours is still written by hand in C#, because users hear its error messages and ANTLR's
   generated ones ("mismatched input ... expecting ...") are poor for that, and because generating
   would need Java in the build. If the hand-written parser stalls, the fallback is generating C# from
   the grammar (ANTLR's C# runtime is BSD-licensed; the grammar's indentation lexer, about 300 lines
   of Python, would be ported).
3. **Read, never copy.** PineTS and PyneCore are read to understand behaviour; none of their code goes
   into the terminal, so its licence stays GPL-3.0 alone.
4. **Phase 0 scores engines.** The harness prints a scorecard per engine (ours, PineTS) per case. Phase 4
   is done only when ours matches TradingView everywhere PineTS does, and on PineTS's four misses too.

## How it is built

All in `AccessibleTrader.Core/PineScript/`, in these parts (folder names are a proposal):

1. **Syntax** (`Syntax/`): lexer and parser producing a syntax tree with exact line and column for
   every node. Pine's rules to get right: indentation blocks (4 spaces or a tab), line continuation
   (a wrapped line must be indented by something other than a multiple of 4), comments and the
   `//@version=`, `//@description`, `//@function`, `//@param` annotations, tuples on both sides of `=`,
   `=>` single-line and block functions, generic type arguments (`array<float>`, `map<string, int>`).
   It recovers after an error so a user hears every error at once, not one per attempt.
2. **Semantics** (`Semantics/`): name binding, types (int, float, bool, color, string, and the
   reference types line, label, box, table, linefill, polyline, chart.point, array, matrix, map, user
   types and enums), the four qualifiers (const, input, simple, series) and their promotion rules,
   implicit casts, overload resolution, and every compile-time rule TradingView enforces (for example
   a `simple` argument where a `series` value is passed). The built-in signatures come from one
   machine-readable catalogue, `pine-builtins.json`, which also drives the coverage report.
3. **Runtime** (`Runtime/`): the lowered program, the bar loop, series storage as ring buffers sized
   by the inferred history each series needs, `var` and `varip`, rollback and commit on the forming
   bar, `barstate.*`, and **per-call-site state**: every call to a stateful function (`ta.ema`, a user
   function containing one, `ta.valuewhen` and so on) keeps its own history at its own place in the
   source, including inside user functions called from two places. This rule is the most common
   source of wrong values in Pine clones and gets its own tests.
4. **Library** (`Library/`): every built-in namespace (below), each function written once in its own
   file with its TradingView definition cited, sharing a new `PineTa` math core (RMA, stdev, highest
   and lowest with their `bars` forms, pivots and the rest), since today's RMA exists only as private
   copies inside two providers.
5. **Outputs** (`Outputs/`): records what the script plots, draws and raises on each bar and turns it
   into the chart's series model (D3).
6. **Host** (`Host/`): `PineIndicatorProvider` (one per imported script), data requests for
   `request.*`, budgets, the store of imported scripts, and the bridge to the alert and strategy
   systems.

**Performance targets** (desktop, measured in phase 3 on the conformance bank and kept as tests with
generous ceilings so CI on a slow runner does not flake): a typical 100-line indicator over 20,000
bars in under 300 ms; one live update in under 5 ms; parse and bind of a 2,000-line script in under
100 ms.

## Language scope

Versions 5 and 6. A script with `//@version=4` or older, or none, is refused. Spoken: *"This script is
version 4; only versions 5 and 6 run here."* The report adds: TradingView's editor can convert it;
open it there, choose Convert to v5, then copy it again. (Converting v4 here could come later; it is not
in this stage.)

Everything below is in scope.

- Declarations: `indicator()` with all its arguments (`overlay`, `format`, `precision`, `scale`,
  `max_bars_back`, `timeframe` and `timeframe_gaps`, `max_lines_count` and the other drawing
  limits, `explicit_plot_zorder`, `dynamic_requests`), `strategy()` (phase 12),
  `library()` (phase 8).
- Statements and expressions: `var`, `varip`, `=`, `:=`, compound assignment, `if`/`else if`/`else` and
  `switch` both as statements and as expressions, `for`, `for ... in` (with index tuple), `while`,
  `break`, `continue`, the ternary operator, history `[n]` on any expression, tuples and tuple
  returns, user functions with default arguments and named arguments, `method`, `type` with defaults
  and `.new()`/`.copy()`, `enum`, `export`, `import`.
- Types, qualifiers and `na` rules as above, including v5 `na` booleans.
- **Version 6 differences** each become their own conformance cases. Checked against TradingView's
  migration guide ("To Pine Script version 6") on 2026-12-21, which lists 22. Found when the script
  is checked (phase 2): no implicit number-to-bool cast; a bool can never be `na` (an `na` default,
  `na()`, `nz()` and `fixnan()` on a bool are errors); unique-type parameters reject `na`; a variable
  changed with `:=` is `series` (v5 could leave it `const`); `[]` on a literal, a built-in constant or
  a user-type field is an error; a duplicate argument is an error (a warning in v5); `offset` must be
  `simple`; a `linewidth` below 1 is an error; `when` is gone from `strategy.entry`, `order`, `exit`,
  `close`, `close_all`, `cancel` and `cancel_all`; `transp` is gone from `bgcolor`, `fill`, `plot`,
  `plotarrow`, `plotchar` and `plotshape`; `request.*` calls are dynamic by default (with
  `dynamic_requests = false` a call inside a loop or conditional is an error, also inside a
  function). Found when it runs (phase 3 on): `int / int` gives a fraction (`5 / 2` is 2.5), but
  its type stays `int` (TradingView compiles `int x = 5 / 2` and `int u = bar_index / 2` in both
  versions, checked 2026-12-21; what such a variable then holds is for phase 3 to check); `and`
  and `or` are lazy; an unspecified bool `if`/`switch` result and a bool `[]` before bar 0 are
  `false`; negative array indexes count from the end; the `to` bound of a `for` loop is re-evaluated
  on every iteration; `timeframe.period` always has its multiplier; `strategy()`'s `margin_long` and
  `margin_short` default to 100; more than 9,000 orders are trimmed; `strategy.exit` with both a
  relative and an absolute level uses the one reached first; `label.new`'s text defaults to white;
  `color.red`, `color.teal` and `color.yellow` changed value (#F23645, #089981, #FDD835). The guide
  does not cover `study()` and `security()`, which went in v5.

## Built-in library scope

Every function and variable in these namespaces, as TradingView's reference manual lists them for v5
and v6. The exact list lives in `pine-builtins.json`; a generated coverage report (`docs/PINE_COVERAGE.md`) says,
for each entry, "matches a TradingView capture", "named in unit tests only", "built, not checked" or
"not yet (phase N)".

- `ta.*`: every moving average, oscillator, band, pivot, cross, rank, regression, volume and
  cumulative function, and the `ta.*` variables (`ta.tr`, `ta.vwap`, `ta.obv` and the rest).
- `math.*`, `str.*` (including `str.format`'s number and date patterns and `str.tostring` with
  `format.*`), `color.*` (with named constants and `color.from_gradient`), `array.*`, `matrix.*`,
  `map.*`.
- Time: `time`, `time_close`, `timenow`, `timestamp`, the calendar functions and variables with
  time zones (IANA names and `GMT+n`), `time()` and `time_close()` with session strings, `session.*`,
  `timeframe.*` (`timeframe.change`, `timeframe.in_seconds`, `timeframe.from_seconds`).
- Bar state and symbol: `bar_index`, `last_bar_index`, `last_bar_time`, `barstate.*`, `syminfo.*`
  (filled from the provider's symbol metadata; where a venue has no answer, for example
  `syminfo.employees`, the value is `na`, as on TradingView for a symbol without it, and the import
  report lists it).
- Inputs: `input()`, `input.int`, `input.float`, `input.bool`, `input.string`, `input.color`,
  `input.source`, `input.timeframe`, `input.symbol`, `input.session`, `input.price`, `input.time`,
  `input.text_area`, `input.enum`, with `options`, `minval`, `maxval`, `step`, `group`, `inline`,
  `tooltip`, `confirm` and `display`.
- Plotting: `plot`, `plotshape`, `plotchar`, `plotarrow`, `plotcandle`, `plotbar`, `hline`, `fill`,
  `bgcolor`, `barcolor`, with `display.*`, `force_overlay` and `editable`.
- Drawings and tables (phase 10): `line.*`, `label.*`, `box.*`, `table.*`, `linefill.*`,
  `polyline.*`, `chart.point.*`, `chart.*`.
- Requests (phase 9): `request.security`, `request.security_lower_tf`, `request.currency_rate`;
  `ticker.*` (`ticker.new`, `ticker.heikinashi`, `ticker.renko` and the rest, as far as the terminal
  can build the same bars; any it cannot are refused by name).
- Alerts (phase 11): `alertcondition`, `alert`, `alert.freq_*`.
- Diagnostics: `runtime.error` (spoken), `log.info`, `log.warning`, `log.error` (a script log the
  user can read, phase 7).
- Strategies (phase 12): `strategy.*`.

## What can never work, and what the terminal says

Said at import in one sentence each: the reason first, the line last, the function named exactly as
the script writes it so the user can search for it; what to do about it goes in the report list, not
the spoken line. Draft wording (reviewed by the accessibility lead, 2026-12-20):

| Case | What the user hears |
| --- | --- |
| Protected or invite-only script (no source to copy; Market Cipher is one) | Nothing can be pasted, so it is said before: the manual and the Pine section's description say "A protected script's source cannot be copied. For Market Cipher, use the terminal's Cipher A, Cipher B and SR indicators." |
| `import` of a library whose source the user has not pasted (phase 8 adds pasting libraries) | "The library LuxAlgo/MathHelpers version 2 is not in your library list (line 3)." The report adds: copy that library's source from TradingView, add it with Add library, then Check again. |
| TradingView-only data: `request.financial`, `request.economic`, `request.quandl`, `request.seed`; `request.earnings`, `request.dividends` and `request.splits` unless a provider here has them (an open question) | "request.financial is TradingView's own data and is not available here (line 42)." |
| A symbol on an exchange the terminal has no feed for | "This terminal has no data from NYSE, which NYSE:GE needs (line 18)." The report offers choosing a symbol to use instead. (See symbol mapping, phase 9.) |
| Tick-exact live parity | Not said per script; the manual says live values on the forming bar follow the terminal's own feed, so they can differ from TradingView's in the moment and match once the bar closes. |

## Outputs: how each is seen and heard

Every row is reviewed by the accessibility lead before it is built (phase 5).

| Pine | On the chart | Heard |
| --- | --- | --- |
| `plot` (line, step, histogram, columns, area, circles, cross) | the matching display type, in the script's pane, with its colour | a component named by its `title`; untitled plots are "Plot 1", "Plot 2" counting plot calls in script order; duplicates get " 2", " 3"; arrowing says "{Name}: {value}, {colour}." on arrival and the colour again only when its name changes; untitled components read their script line on first arrival and in the detail key; a sparse Dot or Cross plot (more than 25% of bars) is a continuous line, never a signal |
| colour per bar on a plot (`color=cond ? color.green : color.red`) | as drawn | the colour named at bar close as "{Component} turned {colour}." and on arrowing as above. Names come from Pine's 17 colour constants by exact RGB, otherwise the opaque ColorField name; alpha is ignored and Pine never says "faint"; a gradient (`color.from_gradient`) or more than 12 names is "Colour varies smoothly." on arrival and never named per bar. Defaults on only when the colour takes at most 3 names and changes on at most 20% of drawn bars; the Properties checkbox "Say colour changes" overrides it. Gaps are skipped, seed scans are silent, and three changes in a row trip a brake until three stable closes |
| fully transparent colour, `na` colour, `display.none` | not drawn | `display.none` is hidden and muted; a transparent or `na` colour says "{Name}: not drawn." on arrowing and "not drawn; value ..." in the detail key; an `na` value says "{Name}: no value." |
| `plotshape`, `plotchar`, `plotarrow` | markers above or below the bar, at the top or bottom of the pane, or at a price | a signal at bar close: "{Name} at {close}.", or "{Title}: {text} at {price}." when the text adds words; plotarrow adds "up arrow" or "down arrow"; a marker is named by its title, else its text (any letter or digit), else "{shape} {location}" (duplicates " 2", " 3"); emoji and symbols are said by a bundled CLDR short name, behind Settings > Speech > "Say emoji names in scripts" (default on; off drops them and falls back to the shape); markers firing on more than 25% of the chart's loaded bars are drawn and readable but not narrated at bar close until picked with N, with that note in Properties; hindsight says "N bars ago on {date}" and is silent while forming |
| `hline` | a level | a level named by its `title` or "Level {price}"; on an overlay script it joins near-level, and in a sub-pane it speaks the script's own level cross, never near-level; an untitled 0 level, and 50 on a 0 to 100 script, is Neutral; hidden or muted levels are silent |
| `fill` between plots or hlines | a cloud | on arrival "{Fill name}: between {Upper} {price} and {Lower} {price}, {colour}."; later moves give the two values only, with the colour when it changes; an untitled fill is "Fill between {Upper} and {Lower}"; never "inside", bullish or bearish; colour clauses are suppressed when the same script has a cross clause on that bar |
| `bgcolor` | background tint | at bar close: "turned", "changed from X to Y", and "cleared" only after 3 or more tinted bars; gate and Properties checkbox "Say tint changes" as for plots; arrowing reads "{Name}: {colour}" or "{Name}: none" |
| `barcolor`, `plotcandle`, `plotbar` | coloured candles; the script's own candles in its pane | at bar close "{Name} turned {colour}."; arrowing reads "{Name}: {colour}", and on the candle series adds "Painted {colour} by {Script}." on arrival and change only when it differs from the app's own candle; script candles read "Open ..., high ..., low ..., close ..., rising or falling" with body colour on change, no pattern names and "no value" for na |
| `label.*` | labels | built (phase 10 part 2): named "Label 3" by creation order; arrowing with the script focused reads a bar's labels after the value ("Label 1, Buy.", at most 2 then "and N more labels"); a label made on the bar that closed is said at bar close; a script labelling more than 8 labels and more than a quarter of the closed bars is not read at bar close and says so once; listed in Script drawings (Alt+Y), newest first |
| `line.*`, `box.*`, `linefill.*`, `polyline.*` | as drawn, read-only, never saved as user drawings | built (phase 10 part 2) differently from this plan: not mixed into the user's drawings, but listed in Script drawings (Alt+Y), left to right, with the line's price on the last closed bar and where price is; the detail key reads the 5 nearest lines and boxes at the bar ("Box 1, 50 to 200, price inside") |
| `table.*` | the table in its screen corner (a page overlay, hidden from screen readers) | the Tables tab of Script drawings (Ctrl+Alt+T), below |
| `alertcondition` | nothing | listed in the alert dialog under the script's name as named conditions (phase 11) |
| `alert()` | nothing | delivered through the alert channels, muted by Shift+F2 like other alerts (phase 11, done in tests) |
| `runtime.error`, budget stops | the series stops | the message spoken once, as an error, with the script's name |
| `log.*` | nothing | the script log, readable in the script panel; never spoken by itself |

The speech ladder (`ladder per indicator`, 2026-12-02) applies: a script with 12 plots speaks only
the components the user keeps on at bar close, with the same "And N more items" rule. Components
from `display.none` plots start off, and Properties lists them as "off by default" so they can be
found. Script speech, markers and alerts obey F2 and Shift+F2 exactly as built-ins do. A script
stopped by `runtime.error` or by a budget is spoken once as an error on the Interface channel (never
muted, not Critical, so it does not lock speech for 4 seconds; the accessibility review of 2026-12-22
overrode the earlier plan to put budget stops on Critical, following the 2.18.0 startup finding).

For a Pine script's own outputs, discrete markers are signal clauses (TierSignal), hline crosses,
overlay hlines and fills are cross clauses, and per-bar colour changes are oscillator-tier clauses
(TierOscillator), at most one per component per close. Fill colour is skipped when the same script
has a cross clause that bar, and the three-close brake suppresses a colour that changes every bar
until three stable closes. Playback says markers only, never colour.

### The Script tables view

Pine tables have no header cells: scripts place text by row and column, and use the first row or
column as headings only by habit. So the view does not guess silently:

- Every table is a plain data table with a caption: the script's name and the table's position
  ("Squeeze Dashboard, top right").
- If every cell of the first row is text and none is a number, the first row is marked as column
  headers; otherwise there are none and the table reads row by row. The view says which it chose
  ("First row treated as headers"), and the user can switch it per table.
- Merged cells (`table.merge_cells`) become column and row spans. An empty cell reads "blank", never
  skipped.
- At bar close the view updates in place and never moves focus; focus stays on the same row and
  column. One polite "Table updated" per bar close, off by default, never per cell.
- Reached with a key (chosen against `docs/SHORTCUTS.md` in phase 10) and the Go bar (`TABLES`).

**As built (phase 10 part 2, 2026-12-25).** The view is the Tables tab of Script drawings, opened
directly with Ctrl+Alt+T or Go bar `PTAB` (`TABLES` was not free). Each table is a plain table
captioned "Table 1, top right, 2 columns, 2 rows"; merged cells are spans; an empty cell is an empty
cell (screen readers say "blank"); a table with no cell written says "no cell written yet". Two parts
of the plan above were not built: no row is guessed as headers (every table reads row by row, with no
switch), and there is no "Table updated" announcement (the accessibility lead's part 2 design: tables
never announce, and focus stays where it was). Cell colours are not read.

## Inputs in the Properties dialog

Each `input.*` becomes a control in the indicator's Properties, in the script's order, under its
`group` as a labelled group, with its `tooltip` as the control's description, and with the type the
script asked for: a number field with its minimum, maximum and step; a checkbox; a choice list for
`options` and enums; ColorField for colours; a source list (open, high, low, close, hl2, hlc3, ohlc4,
hlcc4, and the outputs of other indicators on the chart, as TradingView allows); a timeframe list;
a symbol field using the Go bar's symbol search; a session field; a multi-line text field. Inputs
that share an `inline` id sit on one row visually, inside a group named by the first input's label;
each field keeps its own full label, and the visual row never changes the reading or Tab order from
the script's order. A `group` is a fieldset with its legend; with more than about 10 inputs the groups
can be collapsed, say "collapsed" or "expanded", and work from the keyboard. A `tooltip` is a
persistent description of its field, never hover-only. A number outside `minval` or `maxval` gets a
text error tied to its field. A changed input recomputes the script and says "Squeeze Momentum
recalculated" once (polite, after typing pauses); if the recompute fails, the failure is spoken as an
error instead.

`confirm=true` inputs are asked for when the script is first added, in a dialog titled "Set inputs for
Squeeze Momentum": focus goes to its first field; it shows the same controls and groups as Properties,
built from the same component; its buttons are "Add to chart" (Enter) and Cancel; Escape cancels the
add and says so; focus then returns to Add to chart.

Today the Properties dialog shows numeric parameters only, so this is new dialog code and goes to the
accessibility lead before it is written.

## The import flow

In the script panel (Alt+Comma), a **Pine Script** section replaces the transpile box:

1. A labelled multi-line field, "Paste Pine Script source", and a **Check** button.
2. Check parses and binds (no data needed). Focus stays on Check. One polite status line is updated
   once per Check, never per problem, with one sentence: *"Squeeze Momentum, version 5 indicator: 4
   inputs, 2 plots, 1 background colour. Ready to add."* or *"3 problems. Press Tab to reach the
   list."* Below it, not a live region, is the full report under a heading: problems first, then what
   the script draws, then anything left out (D5). When a Check passes, the problem list is removed,
   not left empty.
   - Each problem is a button whose name is the whole problem, reason first, then the place, then the
     source line's own text (trimmed to about 80 characters): *"ema is not defined. Did you mean
     ta.ema? Line 12, column 9: `basis = ema(close, 20)`"*. The source text matters because "line 12"
     is hard to find in a large field by ear.
   - Activating a problem focuses the field with the caret at that line and column and says once,
     politely, "Line 12, column 9". Inside the field, two keys (F8 and Shift+F8, checked against
     `docs/SHORTCUTS.md` first) go to the next and previous problem the same way, so the user need not
     leave the field.
3. **Add to chart** is reachable at all times but marked unavailable (`aria-disabled`, with a
   description saying "Check the script first") until a Check passes. On success it adds the script
   to the focused chart (overlay or own pane as the script says) and saves it in the list of imported
   scripts; the panel closes, focus returns to the chart, and the chart speaks the usual
   indicator-added line once. If adding fails (a budget stop on the first calculation, for example),
   the panel stays open, focus stays on Add to chart, and the error is put in the status line and
   spoken once.
4. The list of imported scripts: name, version, where used, with Edit source, Add to chart, Export,
   and Delete (Delete asks first and says which charts use it).
5. **Add library** (phase 8) takes a pasted library the same way, keyed by its author, name and
   version as `import` statements spell them.

The Go bar gets `PINE` to open the section. The same parser serves a later "Pine editor" with
autocomplete; that editor is not in this stage.

## Requests, other timeframes and symbols (phase 9)

- **The expression runs in the requested context.** `request.security(sym, tf, ta.rsi(close, 14))`
  computes the RSI on the requested bars, not on the chart's, so the runtime runs a sub-program per
  distinct request over that symbol's and timeframe's bars, with its own series state, and maps the
  results onto chart bars. TradingView's rules for `lookahead`, `gaps`, the forming higher-timeframe bar
  on live bars, and lower timeframes (`request.security_lower_tf` returning arrays) are each pinned by
  conformance cases.
- **Fetching.** Requests whose symbol and timeframe are known before the run are fetched first, through
  `IMultiTimeframeDataService`. Dynamic requests (v6's default) are found by a first run, fetched, and
  the script is run again, at most a few rounds, with a budget on the number of distinct requests (as
  TradingView caps them).
- **Symbol mapping.** TradingView spells symbols `EXCHANGE:TICKER` (`BINANCE:BTCUSDT`,
  `NASDAQ:AAPL`). A mapping table turns its exchange prefixes into the terminal's providers. Where the
  user cannot use that exchange (Cody, US: no Binance), the import asks once which venue to use instead
  and remembers the answer per prefix, and the import report says the values will be that venue's, not
  that exchange's.
- **Chart symbol requests** (`syminfo.tickerid`) need no mapping.

**Phase 9 part 1 (`request.security` on the chart's own symbol) is done in tests (2026-12-25, not
heard).** A request for the chart's symbol at the chart's timeframe, or with an empty or `na`
timeframe, is worked out on the chart. A request at a higher timeframe is answered by a second
runner of the same script at that timeframe, fed higher-timeframe bars built from the chart's own
bars (high is the highest, low the lowest, close the last, volume the sum), one runner per
timeframe, with its own series history. Intraday buckets are counted from each day's session
start; `D` uses the trading day, `W` weeks from Monday, `M` calendar months. Its strategy commands
do nothing (only the chart places orders), and a request inside it gives `na`. History follows
TradingView's rules: with `lookahead_off` a bar shows the finished higher-timeframe value on the last
chart bar inside it and the one before elsewhere; with `lookahead_on` the finished value on every
bar inside it, or the forming one at the end of history; `gaps_on` keeps only the bar where a new
value appears. Live, the forming higher-timeframe bar is merged with the forming chart bar on every
run. Anything else (a lower timeframe until part 3, ticks, another symbol, another currency, an
unknown timeframe) stops the script with a sentence naming it and the line; the add-indicator probe works
those out on the chart so the indicator can still be added and its outputs listed.

Checked against TradingView (local captures `requests-htf-btcusd-4h` with `D` and `W`,
`requests-hourly-btcusd-1h` with `240` and `D`, `requests-monthly-aep-1d` with `W` and `M`; values
not committed): TradingView's higher-timeframe open, high, low, close and volume equal the
aggregation of the chart's own bars on every one of 6,527 4h and 8,603 1h BTCUSD bars, apart from
the live day. On AEP daily since 2000 the week and month boundaries agree on every bar but one
week (the 9/11 closure, 2001-09-10): TradingView knows exchange holidays from about 2000, so a week
cut short by a holiday ends on its last trading day as ours does. Before 2000 it has no holiday
calendar and ends such a week by the clock, showing it on the next Monday (69 week and 13 month
boundaries in 1962-1999 differ by that one bar).

Our engine on the same three captures (`pine-bank`, 2026-12-25): on BTCUSD every higher-timeframe
value agrees exactly wherever both have one, apart from smoothed values still warming up and the
last day, which was live while captured. The run found one defect, fixed with a test that failed
first: on a daily chart a week's or month's `time` was local midnight, where TradingView stamps the
session open of its first trading day (09:30 New York for a stock), which is that first chart bar's
own time. On AEP from 2002 on, open, high, low, close, volume and time agree on every bar but the
last week: the market was closed on Christmas Day, so TradingView ran 24 December as a finished bar
that ends the week and the month, while the case treats it as live.

Known differences, each by design or not yet checked:
- TradingView's higher-timeframe series reaches back before the chart's first bar; ours started at
  it. Fixed for daily and longer timeframes, see "History before the chart" below.
- Values the request reads from another context are not copied out (a request returns values, not
  references to arrays or objects made inside it).
- On markets with sessions, a live higher-timeframe bar closes one chart bar late when its last
  chart bar never arrives before the next one starts (the time check closes it on time otherwise).
  The same goes for a week or month whose last trading day comes before a holiday: live, it is
  only known to be finished when the next one starts, so `gaps_on` shows nothing on that day.
- `gaps_on` on live bars is unverified against TradingView.
- `barstate.*` inside a request is approximate: the second runner never has `barstate.islast`.
- `calc_bars_count` is ignored, and an exchange prefix is not compared with the chart's (`BINANCE:BTCUSDT`
  on a MEXC chart of BTC/USDT is the chart).
- A request called inside a loop gives one value per call place, the last iteration's; with
  `lookahead_on`, a chart bar worked out while its higher-timeframe bar was still forming keeps the
  forming value. (A request inside an `if` was first built to have values only where it ran; part 3
  found that TradingView works it out on every requested bar, and corrected it.)

**Phase 9 part 2 (`ticker.*` and Heikin Ashi requests) is done in tests (2026-12-25, not heard).**
`ticker.new`, `ticker.modify`, `ticker.standard`, `ticker.inherit` and `ticker.heikinashi` build
ticker ids spelled exactly as TradingView spells them, and `adjustment.*`, `backadjustment.*` and
`settlement_as_close.*` have their values. The spellings were probed on TradingView (BITSTAMP:BTCUSD,
2026-12-25): a plain id stays `PREFIX:TICKER` (an empty prefix gives `:BTCUSD`); modifiers make a JSON
object with sorted keys, `={"adjustment":"splits","backadjustment":"default","session":"extended",
"settlement-as-close":true,"symbol":"BITSTAMP:BTCUSD"}`, leaving out the regular or empty session and
`backadjustment.off`; Heikin Ashi wraps the id, `={"inputs":{},"symbol":...,"type":
"BarSetHeikenAshi@tv-basicstudies-60!"}`, the symbol being the plain string or the modifier object.
`ticker.standard` gives the plain id back, and `syminfo.session` is `"regular"`. The ids for Renko,
Kagi, Line Break and Point and Figure are built in the same shape with our own type names, not
TradingView's (its Renko id is 140 characters we did not match), and a request for them stops the
script saying only Heikin Ashi is supported. A request for the chart's own symbol as Heikin Ashi, at
the chart's timeframe or a higher one, runs on Heikin Ashi bars built from that timeframe's bars:
close is the bar's average (`ohlc4`), open the midpoint of the last Heikin Ashi open and close
(`(open + close) / 2` on the first bar), high and low take in the Heikin Ashi open and close, volume
is unchanged. A live bar is turned into Heikin Ashi from the last finished bar without moving it.
On a market that trades around the clock (crypto) a session or adjustment changes nothing and is
the chart; elsewhere the extended session, dividend or no adjustment, back-adjustment and
settlement-as-close stop the script naming what was asked (split-adjusted prices are the chart's
own). A refusal names the symbol, not the JSON.

Checked against TradingView (local capture `ha-requests-btcusd-4h`, BITSTAMP:BTCUSD 4 hours, 6,540
bars, 26 plots, values not committed): Heikin Ashi open, high, low, close and volume at the chart's
timeframe, an EMA of the Heikin Ashi close and its previous close agree on every bar, and so do all
the ticker id spellings. The daily Heikin Ashi requests agree once warmed up: TradingView builds the
first days from daily bars before the chart's first bar, so the daily Heikin Ashi open starts 881
away and the difference halves every day (0.86 after 10 days, 0 from day 60). With `lookahead_on`,
the last day differs by 0.4: it was live while captured. The rest of the bank did not move.

**History before the chart (2026-12-25, not heard).** TradingView's daily, weekly and monthly series
come from their own feed with their whole history: on its 1-hour BTCUSD chart starting 2026-01-01 a
daily `bar_index` is already 5,216, and a weekly one on its 4-hour chart starting 2024-01-01 is 645.
Its intraday higher timeframes do not: a 4-hour request on that 1-hour chart is `na` until the first
4 hours close. So on a chart the host now hands the runtime the venue's bars for a daily or longer
timeframe (`PineRuntimeOptions.HigherBars`, fetched by `PineLowerBarSource` as lower timeframes are),
and the request feed runs the periods before the one the chart starts in through the answering runner
before the chart's first bar (several venue bars in one period make one bar; Heikin Ashi starts from
the venue's first bar). Their chart indexes are -1, so `lookahead` and `gaps` rules read them as
closed bars no chart bar closed; with `gaps_on` the last of them shows on the chart's first bar, as
TradingView shows it. When the chart starts part way through a period, that period's bar takes its
open, high, low, volume and time from the venue's bar for it, provided a later venue bar shows it
has closed; the close stays the chart's. A lookup that gives nothing (no host, still fetching, an
intraday timeframe) leaves the old behaviour, starting at the chart. Checked on the bank (see
CHANGES); the mid-period start is checked only on a capture with its first hours dropped.

Known: other symbols (including `ticker.inherit` onto another symbol) still stop the script; Renko,
Kagi, Line Break and Point and Figure requests are refused. (A Heikin Ashi request at a lower
timeframe was refused here; part 3 made it work.)

**Phase 9 part 3 (lower timeframes) is done in tests (2026-12-25, not heard).**
`request.security_lower_tf`, and `request.security` at a timeframe below the chart's, read the
chart symbol's bars at that timeframe (plain, or Heikin Ashi when the id asks for it). The host
hands them over through `PineRuntimeOptions.LowerBars`; in the app `PineLowerBarSource` fetches 5,000
of them from the chart's venue in the background, gives `null` (requests give `na` and empty arrays,
and the timeframe is listed in `PineRunner.MissingTimeframes`) until they arrive, publishes one
`IndicatorUpdatedEvent` when they do so the chart is calculated again, and fetches them again about
once a lower bar (15 seconds to 5 minutes). With no lookup at all (strategies, backtests, Strategy
Lab) such a request stops the script naming it. A second runner of the script (`PineLowerFeed`)
runs over the lower bars, the ones before the chart's first bar warming it up; each chart bar reads
the values of the lower bars inside it, oldest first: an array for `request.security_lower_tf` (a
tuple of arrays for a tuple), the last value for `request.security`, or the first with
`lookahead_on` on history bars. The newest lower bar is a forming bar while the chart bar it is in
is. A request at the chart's timeframe gives a one-item array; a higher one in
`request.security_lower_tf` stops the script.

Requests in branches: TradingView works a request's expression out on every bar of the requested
data, whatever the branches around the call do on the chart (shown by `lower-tf-btcusd-4h`: an EMA
in a conditional request matched only once it was), and inside a function whether or not the
function ran on that bar (shown by `request-branches-btcusd-1h`, below). After each bar's run,
`PineRequestSite.CatchUpAll` walks the frames that have request calls in or under them
(`PineFrameLayout.RequestSites`, `HasRequests`) and works out every call the bar did not reach: all of
them on a runner answering a request (higher or lower), and on the chart's runner only those at the
chart's own timeframe (the others are worked out by their own runners, and one the runtime does not
support, such as another symbol, is not worked out where no branch reaches it, so it does not stop
the script). A call in a function that has never run has no frame yet, so it starts on the bar the
function first runs; TradingView would have worked it out from the first bar (not checked).

Checked against TradingView (local capture `request-branches-btcusd-1h`, BITSTAMP:BTCUSD 1 hour,
8,617 bars after dropping the live last one, values not committed): a 4-hour `ta.sma` request inside a
function an `if` calls on half the 4-hour bars, a same-timeframe `ta.sma` request in an `if` on even
hours, the same inside a function, and the top-level 4-hour request in an `if`: 4 of 4 agree on every
bar (before the change the first three were off on 3,228 and 4,306 bars). The live last bar showed
TradingView's forming 4-hour average, which our engine also gives on a live bar.

Checked against TradingView (local capture `lower-tf-btcusd-4h`, BITSTAMP:BTCUSD 4 hours, fed the
1-hour bars of `requests-hourly-btcusd-1h` through the case's `lower_bars`, 14 plots on the bars
both captures cover; values not committed): the array's size, first and last values, sum, highest
high, lowest low, an SMA and volume worked out inside the request, the first bar's time,
`request.security` with `lookahead` off and on, an EMA in a conditional request, and a request at
the chart's timeframe agree on every bar.

- Not done: `request.currency_rate`, other symbols (symbol mapping above). Each is refused by name.

## Strategies (phase 12)

**Replaced 2026-12-24 by `docs/STRATEGY_DESIGN.md` (Cody's decisions of 2026-12-22, section 10 there).**
There is no separate broker emulator. A `strategy()` script compiles to an `IRunnableStrategy`; its
`strategy.*` calls are calls on the shared `IStrategyContext` (entries, exits, closes, cancels, OCA) and
its `strategy.*` variables read the same context (position size, average price, equity, open and closed
trades). It runs through the one runner and the simulated broker like every other strategy: by default
under Terminal rules, and under TradingView rules (the open, then the nearer of high and low, then the
other, then the close; slippage in ticks; TradingView's commission kinds; no spread or carry) when it is
being checked against TradingView's own "List of trades". `strategy()` arguments become the strategy's
properties (capital, default size, commission, slippage, pyramiding, orders on bar close).

Not in the first version, each refused by name with a reason when the script is checked:
`calc_on_every_tick`, `calc_on_order_fills`, margin calls, the bar magnifier, `strategy.order` (it nets
instead of reversing and needs its own broker rule) and `strategy.risk.*` other than `max_intraday_loss` and
`max_drawdown` (those two are built; see STRATEGY_DESIGN 7.2 items 21 to 23).

Paper and, later, live use the same brokers as every strategy, so the pyramiding switch and every live
refusal apply. Live is step 6 of the strategy design and needs Cody's go. Results are read in the
existing results dialog, whose first line names the rules used.

**Built so far (2026-12-24).** The Pine lane is built and tested on the shared contract: declaration to
properties with refusals, `strategy.*` orders and reads on `IStrategyContext`, `PineStrategy` as an
`IRunnableStrategy`, and `StrategyLab pine-strategy` to print properties, refusals and trades as CSV.
The step 4 broker landed the same day with TradingView fill rules, pyramiding, brackets, tick
distances and OCA reduce; `pine-strategy --rules tradingview` runs on it. Every other `strategy.*` name
is refused by name at check time.

**Checked against TradingView (2026-12-25).** The five conformance scripts and two margin probes, on
the bars TradingView used, agree with TradingView's trade list on every field of every closed trade but
one (1,390 trades in all); each folder's `comparison.txt` says how. Six rules were wrong or missing and
are fixed (strategy design section 7.2, items 14 to 19). `margin_long` and `margin_short` (0 or 100)
are now read.

**The statistics (2026-12-26).** Every read-only `strategy.*` value is built except
`convert_to_account` and `convert_to_symbol`; probes s1 and s2 plot them and equal TradingView's on
every bar, and p5 checks `close_entries_rule` both ways. Six more backtest rules came out of it
(strategy design section 7.2, items 24 to 31).

## Verification

### The conformance bank (phase 0, grows every phase)

- **What is in it.** 40 to 60 scripts, chosen to cover the language and the library, not only to be
  popular:
  - TradingView's own built-in indicators whose source it publishes (RSI, MACD, Bollinger Bands,
    Supertrend, Ichimoku, anchored VWAP);
  - the most used open-source community indicators (Cody's picks first; then by TradingView's
    popularity);
  - scripts written for this bank to pin one rule each (per-call-site state, rollback, `na` rules,
    v5 against v6 booleans, `request.security` lookahead, drawing limits, `str.format` patterns,
    time zones and sessions);
  - one case for each of PineTS's misses (Sources, above): MFI on a bar where `hlc3` does not change,
    ADX over a long history, Supertrend's first bars;
  - each on at least two markets: a crypto pair (24/7, UTC) and a US stock (sessions, early closes,
    time zone), on two or three timeframes.
- **What each case holds.** The Pine source; the captured CSV (bars and every plot); the version; the
  date captured; the tolerance; and notes. Bars come from the CSV, so no fetching in tests.
- **Licences.** A script goes into the public repository only if its licence allows it (many
  open-source TradingView scripts are under the Mozilla Public License 2.0; each is checked and its
  notice kept). Any other case lives in `strategy-lab-data/pine-bank/` (not committed), and CI runs
  only the committed cases. The bank's README lists which is which.
- **Tolerance.** By default a relative difference of 1e-9 (or absolute 1e-9 near zero); `na` must
  match `na` exactly, bar for bar. A case may loosen it only with a written reason (for example
  long recursive smoothing over 20,000 bars). Booleans, strings and colours match exactly.
- **Capturing.** Cody cannot use TradingView with his screen reader (2026-12-20), so Claude captures.
  A Brave window with its own profile, logged in to a free TradingView account kept only for this, is
  driven over the Chrome DevTools Protocol: the script is pasted into the Pine editor, added to the
  chart with inputs at their defaults, the chart is scrolled back until no more history loads, and
  every bar (UNIX time, open, high, low, close, volume) and every plot value is read from the chart's
  memory into the case's CSV. Proven 2026-12-21 on BATS:AEP 1D: 16,345 bars; TradingView's
  `ta.rsi(close, 14)` and `ta.atr(14)` equal a plain Wilder computation on those bars exactly, and
  `ta.ema(close, 20)` within 7.6e-16. The capture tools stay outside the repository
  (`strategy-lab-data/`). The harness checks each CSV has the columns the script plots and refuses a
  case otherwise.
- **The harness.** `PineConformanceTests` runs every committed case; a StrategyLab command
  (`pine-bank`) runs every case including local ones and prints per case, per plot: bars compared,
  first mismatch (bar time, ours, TradingView's), largest difference.

### Phase 0 result (2026-12-21)

- **Built.** `AccessibleTrader.StrategyLab/PineBank/` (case loader, comparer, the ATT stub engine, the
  PineTS engine, the report) and `StrategyLab pine-bank`; the committed self-test case and its README
  in `AccessibleTrader.Tests/Fixtures/PineBank/`. The case format is in that README.
- **The data rule, decided.** TradingView's bars and plotted values are TradingView's data, so every
  captured case stays in `strategy-lab-data/pine-bank/cases/` (not committed) and CI runs only
  committed cases, which are synthetic today. A route to committed cases with TradingView's own
  answers, to try in phase 1 or 2: a script whose values depend only on `bar_index` (its own
  deterministic series, not the chart's prices) computes the same numbers on any chart, so those
  numbers are not market data.
- **The first 30 cases.** 15 scripts written for the bank, none an indicator the terminal already
  has: Williams Alligator (offset plots), Mass Index, Balance of Power with Qstick and Disparity,
  Squeeze Momentum, QQE, Volatility Stop, Relative Volatility Index, HalfTrend, an ATR trailing
  stop (`plotshape`, `alertcondition`), Vertical Horizontal Filter with Efficiency Ratio (a `for`
  loop), Volume Oscillator with Chaikin Volatility, Tillson T3, Ehlers Super Smoother,
  Instantaneous Trendline and Center of Gravity, Elder Impulse with Woodies CCI (`switch`, a `var`
  streak), DeMarker with Random Walk Index (a user type, a method, an array). Each captured on
  BATS:AEP 1D (16,345 bars from 1962) and BITSTAMP:BTCUSD 4h (6,516 bars from 2024-01-01).
  Captured in about 20 seconds a script; the free plan was not a limit for these.
- **Scorecard.** ATT: not run, 31 of 31 (no runtime yet, as phase 0 intends). PineTS: 21 of 31 cases,
  99 of 113 plots, 11 seconds for all of them.
- **What the misses teach the runtime** (each is now a case that pins it):
  - `ta.tr` is `na` on the first bar (its default does not fill the missing previous close), so an
    average of it is `na` one bar longer. PineTS uses `high - low` there: Squeeze state differs on
    bar 19 on both markets.
  - A `plotshape` or `alertcondition` series is 0 or 1 on every bar, warm-up included: in v6 a
    comparison with `na` is `false`, never `na`. PineTS gives `na` during warm-up. TradingView keeps
    an `alertcondition` as a series; PineTS has none.
  - `ta.cci` where the mean deviation is 0 (six equal closes on AEP in 1974) appears to repeat the
    previous bar's value (-40.0000000000027 twice); PineTS gives 0. To confirm on more bars.
  - TradingView offset plots are stored unshifted; `offset` moves them only when drawn.
  - Arithmetic order matters at 1e-9: DeMarker (8 bars, 1.2e-9), the Relative Volatility Index
    (153 bars, 4.9e-8) and Chaikin Volatility (3,742 bars, 9.9e-8) miss on AEP's 1960s prices,
    where small ranges and differences of nearly equal numbers magnify rounding. They match on
    BTCUSD. The tolerance stays at 1e-9: matching TradingView's order of summation inside
    `ta.sma`, `ta.stdev` and `ta.ema` is part of D2, and these cases will show whether ours does.
  - PineTS's own bug, not a rule: a `for` loop summing `math.abs(close[i] - close[i + 1])` inside a
    function returns 0 (Efficiency Ratio, nearly every bar).

### Phase 1 result (2026-12-21)

- **Built.** `AccessibleTrader.Core/PineScript/Syntax/`: a hand-written lexer (with Pine's line rules:
  4-space blocks, continuation inside brackets, after an operator, or at an indentation that is not a
  multiple of 4), an immutable syntax tree, a recursive-descent parser for v5 and v6 with recovery at
  the next statement, exact spans (a tab is one column), and stable `PINE1xxx` codes. A test dump
  (`PineSyntaxDump`) pins the tree's shape. `StrategyLab pine-parse` runs it over folders and compares
  with pynescript's verdicts. Built by DeepSeek from a written spec; reviewed, probed and fixed by
  Claude (CHANGES has both).
- **The corpus.** 228 public scripts (kept local; their licences are mixed) plus the 15 bank scripts:
  241 of 243 parse with no problem, in 0.3 seconds. pynescript (its LGPL grammar is the spec, read
  only) gives the same verdict on every script it finished: 239 both accept, 2 both reject, none
  disagree. The 2 both reject are right to: one is a Markdown guide saved as `.pine`, the other has an
  empty `entryLong =`. pynescript timed out on 2 more, which ours parses.
- **Messages are written to be heard.** Every symbol is named in words ("but found a comma", "after the
  plus sign", "an arrow (=>)"), short keywords are introduced as words ("the word by"), a non-ASCII
  character is given with its code. A screen reader at its default punctuation level says nothing for
  a bare comma or bracket, so "but found ," would be heard as "but found".
- **Known limits, kept.** `b = (` at the end of a line, then a new statement, is reported at the new
  statement and loses it (a bracket opened at the end of a line is usually a long call). Nothing was
  checked against TradingView's own compiler; a named argument at column 0 inside parentheses is
  accepted (as pynescript does) but not confirmed there.

### Phase 2 result (2026-12-21)

- **Built.** `AccessibleTrader.Core/PineScript/Semantics/`: the binder (`PineBinder.Bind`), types and
  qualifiers, scopes, overload choice, 37 stable `PINE2xxx` codes, and `pine-builtins.json` read from
  TradingView's v5 and v6 Reference Manuals (interface facts only). `StrategyLab pine-bind` runs it over
  folders. Built by DeepSeek from Claude's handoff; reviewed, checked on TradingView and fixed by Claude
  (CHANGES has both).
- **The catalogue is read per form.** The reference page shows one form of a function at a time; the
  first capture gave every form the first form's types. Each form is now opened and read on its own.
  The capture recipe is in the local bank's `tools/README.txt`.
- **TradingView's compiler is the judge, not the handoff.** Every one of the 64 error fixtures was
  compiled on TradingView: three fixtures were wrong and were corrected. TradingView also overruled two
  of the handoff's rules (`int / int` stays `int`; qualifiers are not checked on arrays, matrices, maps,
  labels or `chart.point`) and three of DeepSeek's corrections (`math.isfinite` does not exist;
  `ta.highest` and `ta.lowest` reject a bool source). Rule: never change the catalogue or a rule to quiet
  a script; ask the compiler. Only line, column and category from TradingView are kept in the repo.
- **The corpus.** 237 of the 243 local scripts bind clean, 2 do not parse, and the other 4 have real
  errors that TradingView reports too. In the wider source set, all 18 errors are of kinds TradingView
  rejects. Performance: 2,007 lines in 43 ms (target 100 ms).
- **Known limits, kept.** `simple` on a parameter of a user-defined type is an error on TradingView
  ("use series") and is not reported yet. A v5 duplicate argument (a warning on TradingView) is not
  reported. Where TradingView points at the start of the statement, the fixtures keep the exact place.

### Phase 3 result (2026-12-21)

- **Built.** `AccessibleTrader.Core/PineScript/Runtime/`: `PineRunner` (history, forming updates, close),
  values and the operator rules in one place, series with history, `var` and `varip`, per-call-site
  state for user functions and stateful built-ins, loops, tuples, `switch`, user types, methods on every
  receiver, enums, arrays, maps, matrices, an undo journal for rollback, budgets and spoken runtime
  errors (`PINE3001` to `PINE3012`). The bank's `ATT` engine runs it. Built by DeepSeek in two handoffs
  from Claude's handoffs; reviewed, re-tested and sabotaged by Claude (CHANGES has both).
- **TradingView's behaviour, from probes.** 12 probe scripts (161 plot lines) were run on TradingView and
  their values are fixtures; all 161 match. What they settled: v6 `/` keeps the fraction and dividing
  by zero gives na; every comparison with na is false; `var` belongs to each call site; a user type is a
  reference; history on an array gives the array as it was then (a snapshot), not the live one; `ta.*`
  and `fixnan` keep their state per bar, so a forming update replays from the last close; an enum's
  `str.tostring` gives its title; methods work on built-in types and can be called as functions; maps
  keep insertion order and a re-put keeps its place; `for ... in` walks a copy; history on a map or
  matrix is a compile error on TradingView (now `PINE2038` here too).
- **The catalogue, again.** TradingView's reference types the key of `map.put` and `map.get` as the map's
  element type; DeepSeek corrected it to the key type, and the probes agree. Corrections stay in
  `PineBuiltinCorrections`, each with its reason.
- **Performance** (this machine, under other load, three runs): a 100-line indicator over 20,000 bars
  142 to 208 ms (target 300); one live update 0.03 to 0.06 ms (target 5); parse and bind of 2,000 lines
  26 to 43 ms (target 100). The tests keep ceilings five times the targets.
- **The bank.** 6 of 30 cases match TradingView exactly (20 of 110 plots), none disagree, and the other
  24 are refused by name, every one for a built-in phase 4 writes (`color.*`, `ta.atr`, `math.sum`,
  `hline`, `ta.stdev` and the rest).
- **Fast paths are checked against the general built-ins.** The hot built-ins have a second, faster
  implementation. Every probe, the performance indicator and an edge-case script run both ways through
  history and live updates, and the plots must be identical to the bit. Review found the `math.max` and
  `math.min` fast path had never run (variadic arguments), and the engine gave a daily chart
  `timeframe.multiplier` 1,440 instead of TradingView's 1; both fixed and guarded.
- **Known limits, kept.** Error wording and codes are ours (TradingView's own are not copied). The step
  budget counts loop passes and user calls, not TradingView's unknown unit; time budgets are wall clock.
  Map keys of 1 and 1.0 are the same key. Removing a map entry rebuilds the map's index, so a script
  that removes from a large map every bar is slow. History on arrays and user objects is allowed (TradingView
  allows it). The binder does not yet report a literal `== na` or a literal division by zero, which
  TradingView rejects at compile time.

### Phase 4 result (2026-12-22)

Phase 4 was two DeepSeek handoffs (part A: `math`, `color`, the output calls and all of `ta`; part B:
`str`, the rest of `array` and `matrix`, time and sessions, `syminfo`, `timeframe` and inputs), each
reviewed, re-run and sabotaged by Claude. Every bank case matches TradingView and the self-check passes.

- **The bank.** 37 of 37 local cases match (361 of 361 plots): the 32 earlier cases and 5 new ones for
  strings, arrays, matrices, time and sessions on AEP daily and BTCUSD 4h.
- **Probes committed as fixtures.** 15 probe files, 439 plot lines (`ta1` to `ta4`, `tunsure`, `tcolor`,
  `tcolor2`, `tmap`, `a1` to `a3`, `m1`, `s1`, `s2`, `t1`), built from `bar_index` or literals only, so any bars
  reproduce TradingView's values. The part B files were captured on both symbols and agreed.
- **Self-check.** TradingView's own reference examples: 12 same, 0 different, 3 explained (the manual's
  `ta.ema`, `ta.mfi` and `ta.stdev` examples differ from the real built-ins for reasons in their own code).
- **Rules captured on TradingView** (each was a guess before the capture). `ta.rising` and `ta.falling`
  count consecutive moves; `ta.highest`, `ta.highestbars` and `ta.lowestbars` answer from bar length minus
  1 over the non-na values so far; pivots answer from bar left plus right; the linear percentile reads
  position `n * p / 100 - 0.5`; `color.from_gradient`
  weights channels by alpha and treats an na end as the other colour fully transparent. Number text
  rounds half up on the shortest round-trip decimal; `str.format` follows Java's DecimalFormat and
  MessageFormat. Arrays skip na in statistics (`array.percentile_linear_interpolation` gives na instead), sort na last and give minus one for a missed search.
  `array.percentile_nearest_rank` takes item `ceil(size * p / 100)` of the array sorted with na last,
  counting na in the size, so a high percentage can give na (`a2`, `a3`: 147,105 values, 1010 bars
  each). The rule part B shipped, rounding `(count - 1) * p / 100` half up over the non-na values, was
  a guess that `a1` happened to agree with; a surviving sabotage in review exposed it, and it was wrong
  on about a quarter of size and percentage pairs.
  Time strings without a zone are UTC; a time in a spring-forward gap moves forward; a time in the
  repeated autumn hour takes the **standard offset**, the later of the two instants (`t1`; part B's
  prose said the daylight offset, which was wrong, and the code had followed the capture).
- **Eigenvectors are Apache Commons Math 3's.** For a symmetric matrix TradingView's eigenvector signs
  are those of Commons Math 3's `EigenDecomposition` (Pine runs on the JVM): a Householder reduction to
  tridiagonal form from the top-left, implicit QL, then a descending sort. Plain JAMA matched the `m1`
  probe on 5 of 60 bars, a port of Commons Math 3 on 60 of 60, so that algorithm is ported (Apache-2.0,
  attributed in the source). Eigenvalues below `2^-53` times the largest are zero, as in Commons Math.
- **Three bugs found in review.** The `array.percentile_nearest_rank` rule above. Part B also made the bank engine feed bar times in milliseconds, as Pine
  does, but `ta.vwap`'s day key still guessed seconds for any time within about three years of 1970,
  so the AEP daily case (from 1966) broke; the guess is gone and `PineBar.Time` is documented as
  milliseconds. And the BTCUSD 4h capture's last bar was still forming, so TradingView had run it as
  live updates (`barstate.isnew` false); a case can now say `last_bar_forming` and the harness replays
  that bar as two updates after the history.
- **Coverage report.** `StrategyLab pine-coverage --out docs/PINE_COVERAGE.md` reads only committed
  files (the probe fixtures, and test sources by name), so anyone can regenerate it and the guard test
  compares it. Each catalogue name is "matches a TradingView capture", "named in unit tests only",
  "built, not checked" or "not yet (phase N)". Today: 203 capture, 267 unit tests only, 42 built but
  not checked, and the rest not yet, every one in a later phase (outputs 5, inputs 6, requests 9,
  drawings 10, alerts 11, strategies 12); nothing is left for phase 4. `--bank <folder>` adds the local
  bank as "matches a local bank case", for looking, never for committing.
- **Still unsure, not captured.** `color.from_gradient` exactly a third of the way along is one lower
  on some channels in TradingView (18 values, listed in the probe test as known differences that must
  still differ). `ta.lowest` follows `ta.highest` by symmetry. Eigen-decomposition of a non-symmetric
  matrix (a separate Commons Math path) was not captured. US stock early closes are the dates seen in
  the captures (2019 and 2021 onward), not an exchange calendar; `time("W")` and `time("M")` know the
  scheduled holidays, not unscheduled closures. `array.slice` returns a copy, not a view;
  `matrix.sort` on objects ignores their fields. How many live updates TradingView ran on the forming
  bar is unknown; two is the smallest number that gives its `barstate.isnew`.
- **Symbol information.** The app's data providers give a symbol, the provider and a display name, so
  a chart can fill `syminfo.tickerid`, `prefix`, `ticker`, `main_tickerid` and `description`; `type`,
  `currency`, `timezone`, `session`, `mintick`, `pointvalue` and fundamentals stay na or empty unless the
  caller supplies them. Phase 5 decides where the chart gets them.

### Phase 5 part A result (2026-12-22)

The runtime now records every output TradingView draws, bar by bar, so the chart side (part B) only has
to read it. Checked against five TradingView probes (o1 to o5 on BATS:AEP 1D, built only from
`bar_index` and literals, so the committed fixtures hold no TradingView price data) and by unit tests.

- **What is recorded.** Every `plot` (style, width, line style, display, offset, trackprice, histbase,
  join, show_last, format, precision, force_overlay), `plotshape`, `plotchar`, `plotarrow` (up and down
  colours, min and max height), `alertcondition` (its message, only when given), `hline` (title, price,
  colour, line style, width, display), `fill` (between two plots or two levels, plain or gradient, per-bar
  colour), `bgcolor`, `barcolor`, `plotcandle` and `plotbar` (open, high, low, close and body colour per
  bar, wick and border colours). The `indicator()` title, short title, overlay, format and precision.
- **Default names are TradingView's**, read from its own output: an untitled plot is "Plot" (two untitled
  plots are both "Plot"; the chart numbers them), an hline "Level" (not "Hline"), a fill between plots
  "Plots Background" and between levels "Hlines Background", bgcolor "Background Color", barcolor
  "Bar Color", plotshape "Shapes", plotchar "Chars", plotarrow "Arrows", alertcondition "Alert" with the
  message "Alert Fired!". Default looks: hline dashed, fill #2962FF, plotarrow up #00FF00 and down
  #FF0000, plotcandle wick #737375 and border #000000, plotshape "xcross" above the bar.
- **`display.*` are flags** that add and subtract: none 0, pane 1, data_window 2, price_scale 4,
  status_line 8, pine_screener 16, all is every bit set. `display.all - display.status_line` works as in
  TradingView.
- **`color.from_gradient`**: the alpha is `trunc(fromA * (1 - r) + toA * r)` on the 0 to 255 scale; the
  red, green and blue mix keeps its fraction until the colour is stored. Found by probe, not documented.
- **Known differences.** TradingView's `math.sin` differs from .NET's by one unit in the last place on
  some inputs, so one colour in probe o1 (Circles #1, bar 49) sits on the other side of a gradient step;
  the test lists it as explained. Colours TradingView reports as `rgba()` text have a rounded alpha, so
  those compare within 1. plotcandle and plotbar take their wick and border colours from the first bar
  only (TradingView shows one static colour for each; a script that changes them per bar is not modelled).
- **Coverage.** `barcolor`, `bgcolor`, `fill`, the colour constants, `display.*`, `format.price`,
  `hline.style_*` and `location.*` now show as matching a TradingView capture; `plotbar` and `plotcandle`
  as named in unit tests only.
- **Sabotages.** 17 (display arithmetic, gradient alpha, default titles, fill sides, arrow defaults, the
  colour flag, candle wick, plotbar's open, level line style, the display argument, the alert message,
  shape location, indicator precision, the status-line flag value); all red.

### Other tests

- **Language unit tests** with hand-worked expected values, one rule per test (what each statement,
  qualifier and `na` rule does).
- **Built-in self-checks.** TradingView's manual gives a Pine version of many `ta.*` functions
  (`pine_rma`, `pine_rsi` and so on). Running both through our runtime and requiring equal output on
  real bars checks the C# built-in against TradingView's own definition, independently of captures.
- **Rollback tests.** Synthetic tick sequences on the forming bar: the result after N updates and a
  close must equal a history run over the closed bar, for every bank script; `varip` must keep its
  updates.
- **Parser robustness.** A fuzz test in CI (random mutations of bank scripts, a time cap) that the
  parser and binder never throw anything but a reported error, never hang, and never exceed the
  nesting budget.
- **Accessibility.** bUnit tests of the import section, the report list, the Properties controls and
  the Script tables view (names, roles, descriptions, focus moves); speech tests for each row of the
  outputs table.
- **Sabotages.** Every guard is shown to fail first (the project rule). The standing list for the
  runtime: per-call-site state shared between call sites; `var` re-initialised each bar; rollback
  keeping a non-`varip` change; `na` comparisons returning true; `ta.rma` seeded wrongly; `lookahead`
  ignored; drawing limit not deleting the oldest; a budget not enforced; a colour change not spoken.
- **Silent.** All of it runs with `NO_AT_BRIDGE=1` and no audio, as every test here does.

### Phase 5, part B1 result (2026-12-22)

Part B1 put an imported Pine indicator on the chart through an `IIndicatorProvider` without starting
B2 (per-bar colour, marker, level, fill and background speech). Built by DeepSeek and reviewed, run
and sabotaged by Claude; the full filtered suite finished at 3860 passing and 0 failing.

- **Provider and registry.** `PineIndicatorProvider` implements `IIndicatorProvider` for a parsed
  script (title, plots, levels, fills, background, bar colours, script candles and OHLC bars) and is
  registered in the desktop and web hosts. `RuntimeIndicatorRegistry` is scoped in the web host and a
  singleton in the desktop app, and its `Changed` event feeds `IndicatorService`, `IndicatorEngine`,
  `SignalCatalog` and `BacktestWarmupAnalyzer`; unregistering drops a script from all four.
- **Metadata mapping.** Plot kinds and styles map to the existing display types (line, step line,
  area, histogram, bar, dot, cross, arrow, candle, OHLC bar, background colour and bar colour);
  `plotshape`, `plotchar`, `plotarrow`, `hline`, `fill`, `bgcolor`, `barcolor`, `plotcandle` and
  `plotbar` become components with display names, colours, levels, fills, companion keys and default
  visibility. `display.none` plots are hidden and off by default, alert conditions are unmuted and
  ready for phase 11, duplicate titles get TradingView's `" 2"` suffix, and lookahead scripts or
  negative plot offsets are marked `Lookahead`.
- **Calculation and stops.** `Calculate` and `UpdateLast` write plot values, `_argb`, candle open,
  high and low, and fill top, bottom and two colour companions; offsets shift arrays with na padded
  behind the shift and the stop bar clips the output. Same-bar ticks and next-bar appends do not
  recalculate; an error stops the script, writes na for the current tick, keeps earlier values and
  reports once per cause. The provider exposes `CompileErrorSentence` and `Unsupported` for the dev
  hook. Step and time budgets use the option figures; the global Lookahead/Time-budget behaviour is
  unchanged for built-ins.
- **Drawing.** The renderers draw per-bar line and marker colours, skip na or completely transparent
  bars, run marker text through emoji-safe glyph runs, paint every marker shape, draw fills with
  per-bar or gradient colours clipped to the band, draw fixed zone bands, tint backgrounds before
  fills, apply a script `barcolor` to candles without overriding phase colours, and draw a script's
  own candles and OHLC bars. `DataLayer` pre-scans bar colours and candle phases and dispatches the
  three new display types.
- **Stopped scripts.** Model and series state carry the stopped flag, reason, stop bar and stop date.
  `IndicatorOrchestrator` copies the state onto the series after Calculate and UpdateLast; rows and
  the live narration skip stopped scripts; PageUp/PageDown name the series with `, stopped`; the
  speech ladder says `"{Component}: stopped here, {reason}."` on the stop bar and
  `"{Component}: no value."` later. Restored workspaces collect stopped import lines into one
  `"N imported scripts stopped: ... Details in the indicator list."` line at most once per start.
- **Dev hook.** The script panel's Pine Script section can add a pasted script to the chart as a
  `PineIndicatorProvider`: successes register the provider and series, announce the plot and level
  counts on the Interface channel and refresh the chart; compile failures keep the panel open, list
  every problem with line and column, and speak one Interface error sentence.
- **VERIFY (row 9, queueing).** An Interface error arriving inside a Narration ladder is
  queued, not dropped: `PineProviderErrorTests.InterfaceErrorQueuesBehindNarrationLadder` passes,
  and changing the router priority gate so the Interface line can interrupt directly turns it red
  (1 failed). The provider publishes `FeedbackRequestEvent` on Interface with `Interrupt: false`.
- **Tests.** New `PineProviderMetadataTests` (37), `PineProviderCalculateTests` (8),
  `PineProviderVisualTests` (12), `PineProviderErrorTests` (10), `CustomScriptsPineTests` (2), plus
  the existing registry tests and a 20,000-bar provider performance case. Filter was 3780 passing
  before; 3860 passing afterward with 0 failing, then `PineCoverageReportTests` kept
  `docs/PINE_COVERAGE.md` in step.
- **Sabotages (filter red counts, each built and restored with `cmp`).** (a) registry never raises
  `Changed`, 3; (b) `IndicatorEngine` ignores the registry, 1; (c) web host registers the registry
  singleton, 1; (d) na `_argb` draws the default colour, 3; (e) `LineColorAt` ignores `_argb`, 1;
  (f) offsets are not applied, 1; (g) a negative offset is not marked lookahead, 1;
  (h) `last_bar_index` is not lookahead, 1; (i) `display.none` starts visible, 2;
  (j) every update recalculates in full, 1; (k) a forming update drops a companion, 1;
  (l) errors use the Critical channel, 3; (m) the same cause repeats, 1; (n) a stopped script retries
  on the next tick, 1; (o) fill colours are ignored, 2; (p) bar colour is ignored on candles, 1;
  (q) the dev hook skips `IndicatorUpdatedEvent`, 1; (r) step line maps to line, 2.
- **Caveats and not done.** B2 (per-bar colour naming, marker/level/fill/background/tint speech) is
  not started. Marker `top`/`bottom` locations currently use value placement, fill na bands leave
  gaps rather than connecting, and `force_overlay`, per-plot precision and format are not mapped.
  Restart persistence of pasted scripts remains phase 7, `alertcondition` UI phase 11, and script
  drawing/tables phase 10. `syminfo` chart fields beyond `__symbol`/`__timeframe` options are still
  supplied only where a caller provides them. The provider performance test runs in the same
  serialized class as the other Pine performance ceilings.

### Phase 5, part B2 result (2026-12-22)

Part B2 makes a Pine script's chart outputs heard like built-in indicators: spoken names, colour
names and the noise gate, bar-close colour clauses, arrowing, markers, hlines, fills, script
candles, the Properties checkbox, the emoji setting and the headless watch notice. Built and run on
branch `att-pine-outputs-b` with the full filtered suite and 18 sabotages.

- **Spoken names.** Untitled plots are "Plot 1", "Plot 2" counting plot calls in script order;
  untitled hlines are "Level {price}"; markers take their title, else text of 3 or more letters (any letter or digit since 2026-12-22),
  else "{shape} {location}" ("Up triangle below bar"), never "Shapes"/"Chars"/"Arrows", which stay
  as the Properties description; duplicate names get " 2", " 3"; text is trimmed and capped at 60
  characters. Untitled components read their script line on first arrival and in the detail key.
- **Colours and the gate.** Pine names use the runtime's 17 colour constants by exact RGB, else the
  opaque ColorField name, with alpha ignored and never "faint". Gradients (`color.from_gradient` or
  more than 12 names) are never named per bar and say "Colour varies smoothly." on arrival.
  Defaults: colour speech on only at most 3 names and at most 20% changes of drawn bars, kept as
  named constants in `PineSpeech`; the description gives the numbers. Markers use more than 25% of
  loaded bars and start muted with "Fires on N% of bars." (the review below changed this to
  narrate-off, measured on each chart).
- **Bar close.** Colour clauses say "{Component} turned {colour}.", "changed from X to Y" for
  `bgcolor` and "cleared" after at least 3 tinted bars, "turned" for `barcolor`, and fill colour
  changes; gaps and seed scans are silent, three consecutive changes trip the brake until three
  stable closes, and a fill clause is suppressed when its script crosses on that bar. Stopped,
  hidden or muted components and series say nothing; F2 silences it and Shift+F2 does not.
- **Arrowing and detail.** Plots read "{Name}: {value}, {colour}." on arrival, then the colour only
  when it changes; multi-name plots ignore DescribeSignalLooks and single-colour plots follow it;
  transparent or `na` colour says "not drawn." and `na` value says "no value."; the detail key
  includes "not drawn; value ..." and the script line. `format.percent` reads "12.5 percent" and
  `format.volume` uses the app's quantity wording. Fills have their own strategy; script candles
  read OHLC rising or falling with no pattern names; `barcolor` adds "Painted {colour} by {Script}."
  on the candle series on arrival and change only when it differs from the app's candle.
- **Markers, hlines and emoji.** `plotshape`/`plotchar`/`plotarrow` speak at bar close with title,
  text or fallback name and plotarrow direction; emoji and common symbols use a bundled CLDR table
  of about 200 names (unknown: "emoji" or "symbol") behind Settings > Speech > "Say emoji names in
  scripts" (default on); continuous Dot/Cross plots are never signal clauses; hindsight reads
  "N bars ago on {date}" and has no forming speech. Overlay hlines join near-level by title;
  sub-pane hlines feed only their own cross clause; level 0, and 50 on a 0 to 100 script, is
  Neutral; hidden or muted levels are silent.
- **Properties and settings.** Each Pine component on the Speech tab has one checkbox, "Say colour
  changes" (or "Say tint changes" for `bgcolor`), defaulted from the gate with a description and
  aria-describedby carrying its numbers, script line and output description. The global emoji
  setting is in WorkspaceState, IAppSettings, PreferencePersistenceService and SettingsModal.
- **VERIFY (B8).** `_contextAnalyzer.AnalyzeAll` is skipped for a Pine series; a sub-pane plot
  crossing a script hline speaks the hline cross and never "entered overbought". A dedicated test
  checks the cross; the scanner does not ask the context analyzer for Pine series.
- **VERIFY (B9).** A saved Pine series cannot be rebuilt reliably in the headless path, so
  `HeadlessChartFactory` now skips it, records its title in `PineScriptsNotWatched`, and
  `LocalBackgroundMonitor` speaks once per watch: "Imported scripts are not watched while the
  browser is closed: {names}."
- **Tests and sabotages.** New provider-script tests in `AccessibleTrader.Tests/PineScript/Host/`
  cover spoken names, all 17 constants, alpha, gate edges, gradient, not drawn versus no value,
  bar-close clauses, gaps, seed silence, the brake, bgcolor and barcolor, fill suppression, script
  candles and barcolor painting, markers, emoji on/off/unknown, density, continuous dots, hindsight,
  hline near-level versus sub-pane cross, fills, arrowing, the Properties checkbox, F2/Shift+F2,
  hidden, muted, stopped, playback and both VERIFY items; `PreferenceRoundTripTests` covers the new
  setting. The filtered suite ran 4637 tests: 4636 passed and the known flaky `StaleIndicatorOnAssetChangeTests.A_new_brick_is_a_full_recalculation_on_the_bricks_and_the_feed_does_not_start_one` failed under load and passed alone. All 18 sabotages (a to r in the handoff) went red, with failing-test counts: a 1, b 1,
  c 1, d 1, e 1, f 1, g 1, h 1, i 1, j 1, k 1, l 2, m 1, n 1, o 1, p 1, q 1, r 18 (the built-in
  MarkerLook colour tests).
- **Not done and Unsure.** No What's New entry (import is phase 7). The manual's new Pine row is
  draft wording for Cody to approve (the review below rewrote it as built). The manual's browser-closed sentence says imported scripts are
  skipped rather than watched, which is the implemented behaviour. Drawing and tables, persistence,
  `alertcondition` UI and chart `syminfo` fields beyond symbol and timeframe remain in their later
  phases.


### Phase 5, part B2 review result (2026-12-22)

Claude reviewed DeepSeek's part B2 against the code, and the accessibility lead reviewed it
separately. Everything confirmed was fixed in branch `att-pine-outputs` with a test for each fix and
48 sabotages in three batches; all red once the one missing test (hidden focused series) was added.

- **Gates measured on this chart's bars.** B2 decided "say colour changes" from a 64-bar probe and
  wrote the result into metadata that every chart shares. The gates (names, changes, density, smooth,
  continuous) are now measured on each chart's loaded bars when it speaks and cached per array. The
  probe is only a fallback before data arrives. The user's own click on the checkbox is a separate
  saved value (`UserSayColourChanges`) that always wins. It survives a restart and is cloned with the
  series. The Properties checkbox shows the measured state, and its hint gives that chart's numbers.
- **Busy markers are not narrated, never muted.** B2 started a marker above 25% density as muted,
  which also hid it from arrowing and the detail key. Now it is only left out of bar-close
  narration until picked with N, as the description says.
- **Painted clause by the theme.** "Painted {colour} by {Script}." compared against fixed colours.
  It now compares colour families against the user's theme candle colours, and teal counts as green.
- **Pine markers say their look** when Settings, Speech, "Describe how markers and lines are drawn"
  is on (B2 skipped every Pine marker).
- **Small wording fixes.** A fill between untitled plots had a doubled space. Tint and bar-colour
  readouts lacked a full stop. A plot first drawn after a blank seed bar said "turned" when it was
  starting. A close scanned twice counted twice toward the brake.
- **Background tints get the brake.** A tint changing on three closes in a row says "{Name} is
  changing every bar, not announcing it." once, then is quiet until it holds for three closes.
- **Pane-edge markers.** `location.top` and `location.bottom` markers sit at the pane edges, not
  at the bar.
- **Detail key.** A Pine plot now reads in the script's own format and precision ("Share 12.35
  percent"). When the plot uses more than one colour, the detail key adds it ("in aqua"). An
  untitled output says "from line N" instead of reading out its code.
- **Stop messages.** The date is said the app's way, with the clock on intraday charts and in the
  user's zone. A single stop during a workspace restore says its own full sentence instead of
  "1 imported script stopped". The restore batch no longer writes that one stop to the Journal twice.
- **The dev hook.** "Add to chart as Pine Script" speaks every outcome once through the app's speech,
  including empty code, unsupported features and a script that draws nothing. Before, those three
  were silent. Success is no longer said twice (event plus live region), and the counts are in plain
  English ("1 plot, no levels. Press N on it to narrate it."). The error list is a labelled list, not
  an alert region. A script with no outputs is refused instead of added as an empty series.
- **Emoji.** Added check mark, heavy ballot x, white and small triangles, arrowheads, and flags
  ("flag US" from the two regional letters). The flag is dropped whole when emoji names are off.
- **Manual.** The Pine paragraphs in `docs/USER_MANUAL.md` are rewritten as short lists that match
  what is built.
- **Kept as is.** Colour states seed at the last loaded bar, like every other bar-close seeder. The
  compile error sentence keeps the parser's own message text.
- **Tests and sabotages.** New `PineSpeechLoadedGateTests` (7) and `PineSpeechReviewFixTests`
  (9 methods, 14 cases). The Properties tests gained 2, the dev hook tests gained 5, the detail key gained a hidden-series test, and there are 2 more stop
  tests. Batch one was 21 sabotages, batch two 22 and batch three 5. In batch two one sabotage broke the build (an empty if body) and one survived: the detail key on a hidden focused series had no test. A test was added, and batch three re-ran both and added 3 for the unsupported-features outcome; all 5 went red. The final rebuilds were
  clean. The wide filter ran on the final code: 5680 tests, all passed.
- **Owner decisions (in "Open questions for Cody", 8 to 16).** These are listed below.


### Phase 6 result (2026-12-22)

Phase 6 part A was the runtime and provider side: every `input.*` call is recorded with its id
`in_0`, `in_1` and so on in script order, kind, title, fallback name, default, bounds, step,
options, group, inline, tooltip, active flag and confirm flag, and offered as parameter metadata.
A value that does not fit keeps the default, the chart key includes the values, and a valid Apply
asks the orchestrator to say "{Name} recalculated." once the new values are in.

Phase 6 part B is the Inputs tab in Properties:

- **Component.** `AccessibleTrader.BlazorClient.Components/PineInputList.razor` (with
  `PineInputList.razor.cs`, `PineInputList.razor.css`, `PineInputFormat.cs` and the small
  `PineFieldMessages.razor`) takes the input metadata, the numbers and text dictionaries, an
  `OnChanged` callback and an id prefix. It has no reference to PropertiesModal, a series or
  Apply, ready for phase 7's "Set inputs" dialog. Its public API is `Validate()` (returns the
  first invalid field id in script order), `InvalidCount`, `FirstErrorText` and
  `Task FocusField(string id)`.
- **Controls.** int, float and price are text inputs with `inputmode="decimal"`, a range hint
  built from the given bounds and step, and the exact number messages (empty, not a number,
  whole number, between, at least, at most). bool is a checkbox. string, symbol and session are
  text inputs; text_area is a four-row textarea. source lists the eight chart sources named by
  the spec plus Volume. time is typed and shown as `yyyy-MM-dd HH:mm` in UTC and stored as epoch
  milliseconds. Choices (any kind with options, and enums) are a radiogroup up to five options
  and a select above five, with an unknown stored value kept as a first "Custom: {value}"
  option. Timeframe offers "Same as chart", the script's options or the standard list spoken in
  words, then Custom with a text field validated by the timeframe parser. Colours reuse
  ColorField, converting between Pine's `#RRGGBBAA` and ColorField's ARGB text; Opacity (0 to
  100, percent opaque) appears only when the default colour is not opaque, and otherwise the
  description says "Opacity is not used by this script.".
- **Layout.** Groups are a fieldset with a legend holding an h3, at the first appearance of the
  group, and every later input of that group joins it in script order; a group of two or more
  says "{group}, {N} inputs". Ungrouped inputs are in a leading block. Consecutive inputs with
  one inline id share a visual row through CSS only, with DOM order kept in script order and no
  ARIA group. Tooltips are visible paragraphs tied by aria-describedby; errors are the `-err`
  suffix and are first there.
- **Validation and speech.** Validation runs on change only. An invalid change marks the field
  `aria-invalid="true"`, shows the message and publishes exactly one `FeedbackType.Error` on
  `SpeechChannel.Interface`; a field that becomes valid clears silently. `active=false` fields
  are read only (text) or disabled (checkbox, radio, select), stay in the document, put "Not used
  right now." as the first description line, keep their value and skip validation. No live
  region is added in the list; ColorField's existing status and error spans are the one stated
  exception.
- **Reset.** Reset is rendered only when a value differs from its default, with aria-label
  "Reset {Label} to {default text}" (numbers, options, on/off for bool, colour name from
  ColorChoices). It speaks "{Label} reset to {default text}" and focuses the field. "Reset all
  inputs" at the top speaks "{N} inputs reset" ("1 input reset" for one) and focuses the first
  field. Neither applies anything; Save does.
- **PropertiesModal.** A Pine series with at least one input gets "Inputs (N)", id
  `props-tab-inputs`, first in the tab row and in `TabKeys`/`TabIds`, with panel
  `props-panel-inputs`; it opens on that tab while focus still goes to `props-title`. Built-ins
  have no Inputs tab. Pine keys are skipped by `ParameterRows` and `HasParameters` on General
  and Advanced. Invalid Save calls `Validate()`, publishes one "Not applied. {Label}: {message}"
  sentence plus " and {N} more", switches to Inputs when needed, focuses the first invalid field,
  publishes no `IndicatorUpdatedEvent`, applies nothing and keeps the dialog open. A valid Save
  on a Pine series publishes `IndicatorUpdatedEvent(id, AnnounceAs: FriendlyName)` and not
  "{Name} properties applied"; built-ins keep their sentence and plain event.
- **Tests and sabotages.** New `PineInputListTests` and `PineInputsPropertiesTests` (45 cases,
  covering the 13 bUnit assertions and the extra component rules), plus one FormControlNameSweep
  test rendering PropertiesModal on a Pine series with every input kind. 17 sabotages, each built, restored and
  checked with `cmp`: Inputs tab not first, tab shown for a built-in, in_* back on General,
  radio/select threshold 5 to 6, Custom option dropped, timeframe 60 name, group legend count,
  inline breaking DOM order, describedby err not first, two Error sentences on one change,
  aria-live added, invalid Apply publishing IndicatorUpdatedEvent, invalid Apply closing the
  dialog, "properties applied" said for Pine, Reset shown at default, active=false not read
  only, time read as local time. All 17 went red.

- **Not done and caveats.** Time is shown and typed in UTC only (a known simplification). Other
  indicators' plots are not offered as sources. Symbol is plain text; the Go bar search comes
  later. Inputs inside functions that are never called are not listed (part A behaviour). There
  is no live recompute; Apply only. Colour, source, timeframe and opacity error messages were
  chosen for this screen because the spec fixes no wording for them. A custom timeframe outside
  the standard list displays as "Custom: {raw}". `confirm=true` stays in metadata for phase 7's
  dialog. Still open: hearing it. Next is phase 7.
- **Accessibility lead's final review (2026-12-22): signed off after four fixes, all made.**
  (1) The hidden Inputs panel was still on screen and in the accessibility tree on every other
  tab, because the dialog's `.tab-content { display: flex }` beats the `hidden` attribute; it
  now carries its own `display:none` as well. (2) Choosing Custom in a timeframe list showed a
  field nobody was told about; the option now reads "Custom, typed in the next field" (focus is
  not moved, because a closed select fires change on every arrow key and would throw the user
  out of the list). (3) Reset and Reset all could focus a disabled (inactive) field; focus now
  goes to the next usable input, else the Inputs tab. (4) A field holding refused text at the
  default value had no Reset and Reset all did not count it; refused text now counts as a
  change. Two nits also fixed: a tab's `aria-controls` no longer names the shared panel while
  it is not rendered, and a radio group's description and error sit after the fieldset instead
  of inside it. Left as is: an Error sentence on blur followed closely by "Not applied" on
  Save, and a bad hex in the colour field, which ColorField itself refuses, is not counted by
  `Validate()`. Six tests and 9 sabotages pin the fixes.

### Phase 7 result (2026-12-22)

Phase 7 part A is already committed on `att-pine-import`: the Pine Script library and store,
restart loading, the log (newest first, capped at 500), export text with the id line, journal
entries for load failures, the first log error sentence, and the D8 removal of the regex
transpiler. Part B is the Pine tab of the Custom Scripts panel.

- **Tabs.** `CustomScriptsModal.razor` has a tablist with "Pine Script" (`pine-tab`) and
  "C# scripts" (`cs-tab`), roving selection with ArrowLeft, ArrowRight, Home and End through
  `TablistNavigator`, and the C# list, editor and `.atpkg` import unchanged in `cs-tabpanel`.
  The first open in a session is the Pine tab; later opens keep the last-used tab; nothing is
  persisted. The old Pine `<details>` and `AddPineToChart` hook are removed.
- **Pine panel.** `PineScriptsPanel.razor` with `PineScriptsPanel.razor.cs` and
  `PineScriptsPanel.Actions.cs` has the source field, Check, `pine-status`, the report with
  Problems and What it draws, problem buttons that move the caret through
  `accessibleTrader.focusElement` then `accessibleTrader.setSelectionRange`, F8 and Shift+F8
  through `getSelectionStart`, the stale-report rule, Add through `GatedButton`, the imported
  listbox, action buttons, inline Delete confirmation, Edit/Save/Stop editing, Export through
  `downloadBlob`, and `PineLogView.razor` with level filtering, Clear log and Escape. The
  caret helpers were added to `keyboard.js` beside `focusElement`; none existed.
- **Provider reading.** `PineIndicatorProvider.CanRun` is false when `Unsupported` is non-empty,
  so unsupported features are Problems, not "Left out". The report keeps the "Left out" list
  branch empty for now rather than inventing a second meaning.
- **Confirm dialog.** `PineConfirmDialog.razor` takes only `confirm=true` inputs through
  `PineInputList`, with `IdPrefix="pine-confirm"`, the "other inputs use defaults" note,
  Enter/ Ctrl+Enter handling from an optional `OnFieldKeyDown` hook on `PineInputList`, and
  registers on the modal stack as "Set Pine inputs". Cancel deletes a newly added entry; an
  existing entry stays.
- **Not running and Go bar.** `IndicatorBar.razor`, `ObjectTreeModal.razor` and
  `PropertiesModal.razor` show "(not running)" or the TryGetNotRunning reason first in the
  dialog description. `SystemCommand.OpenPineScript`, the `PINE` Go bar entry, its aliases and
  `CommandDispatcher` publishing `OpenCustomScriptsEvent("pine")` are wired everywhere the
  command guards enumerate.
- **Tests.** New and rewritten `CustomScriptsPineTests`, `PinePanelActionsTests`,
  `PineGoBarAndNotRunningTests`; updated `BlazorTestHarness`, `ModalCatalog`,
  `ModalFocusTargetContractTests`, `DisclosureHeadingSweepTests` (floor 25 to 24 after the old
  Pine disclosure was removed), `Phase5KeyboardScopeTests`. 25 sabotages all went red, each
  built, restored and checked with `cmp`.
- **Review (Claude and the accessibility lead, 2026-12-22).** Escape in the log or with Delete
  armed closed the whole panel. keyboard.js's window listener turns Escape into
  `CloseTopModalEvent` before any component handler, so the panel's own Escape handlers (and
  the tests that pressed Escape on them) never ran in a browser. `CustomScriptsModal` now asks
  `PineScriptsPanel.BackOutAsync()` first; the tests dispatch `SystemCommand.CloseModal`. F8's
  "last moved offset" fallback, there only for the test harness, broke Ctrl+Home then F8; it is
  removed and `BlazorTestHarness` keeps a caret (`SetCaret`). The source textarea used child
  text, which a browser ignores once typed in (shown in headless Chromium); it now sets
  `value`. The lead's other fixes: theme colours for the selection, tabs and Delete box, a
  bold edge on the selected option, focus back to the Add button the add began from, the
  Delete question as the Confirm button's description in a named group, a spoken count when
  the log filter changes and a sentence for an empty level, View log on an open log speaks
  again, F8 after a strategy check, a named tablist, no `aria-activedescendant` beside the
  roving tabindex. 9 tests; 18 sabotages, all red.
- **Not done and Unsure.** Cody has not heard it, and the native Mac app has not been tried. The
  "Left out" branch is unreachable with the current provider; it is kept for a future provider
  that can run with skipped outputs. The log's cap note is not shown because `PineScriptLog`
  exposes only the capped entries and no original total. Not done from the review (TODO): a
  redraw of the whole log table on every change; a pasted script lost when the panel closes;
  Edit source dropping unsaved text silently; F8 on a Mac laptop may need Fn; a problem at
  offset 0 cannot be reached with F8. The confirm dialog wording was not checked against
  TradingView. Delete keeps series on charts marked not running by design.

## The phases

Each phase ends merged to local main with its tests, sabotages, CHANGES and TODO entries, and the
manual where users see it. Nothing ships in a release until Cody has heard what it adds. Sizes are
relative (S, M, L, XL), not promises.

| Phase | Delivers | Done when | Size |
| --- | --- | --- | --- |
| 0. Bank and harness | the case format, the harness, the first 15 cases captured (Claude captures them), PineTS as a second reference with a scorecard per engine, licence notes | the harness runs, fails each case honestly with "not implemented" for ours, and prints PineTS's score |M, **done 2026-12-21** (Phase 0 result, above) |
| 1. Parser | full v5 and v6 syntax, error recovery, exact positions | every bank script and 200 more public scripts parse; every disagreement with pynescript's parser explained; fuzz green | L, **done 2026-12-21** (Phase 1 result, above) |
| 2. Binder and types | names, types, qualifiers, overloads, compile-time errors, `pine-builtins.json` | every bank script binds; 50 deliberately wrong scripts each give the right error at the right place | L, **done 2026-12-21** (Phase 2 result, above) |
| 3. Runtime core | bar loop, series, `var`/`varip`, rollback, call-site state, functions, methods, types, enums, collections, budgets | the language unit tests and the rollback tests pass; performance targets met | XL, **done 2026-12-21** (Phase 3 result, above) |
| 4. Library | `ta`, `math`, `str`, `color`, `array`, `matrix`, `map`, time and sessions, `syminfo`, `timeframe`, `barstate`; coverage report | every bank case using only these matches TradingView; self-checks pass | XL, **done 2026-12-22** (Phase 4 result, above) |
| 5. Chart outputs and speech | `PineIndicatorProvider`, plots, levels, fills, background, bar colours, markers, colour naming, ladder | a bank indicator on a chart is heard like a built-in, row by row of the outputs table | L, **done in tests 2026-12-22, not yet heard by Cody** (Phase 5 results, above) |
| 6. Inputs | every `input.*` in Properties, grouped, described, recomputing | the accessibility lead signs off; bUnit tests | M, **done in tests 2026-12-22** (parts A and B; Phase 6 result, above) |
| 7. Import flow, persistence, script log | the Pine section, the imported-scripts list, the `confirm` dialog, the store, restart, export, `log.*`; the transpiler removed | **Cody pastes an indicator of his choice and hears it work**; it is there after a restart; it works on the native Mac app | M, **built and reviewed in tests 2026-12-22 (accessibility lead signed off after fixes); not yet heard; Mac untested** (Phase 7 result, above) |
| 8. Libraries | Add library, `import` resolved from pasted libraries, `export` | bank cases using libraries match | M, **parts 1 and 2 done in tests 2026-12-25** (binder and runtime; the Pine libraries section on the Pine Script tab, stored in `pine-scripts.json`, importers reloaded on change, used by the Strategies check); **part 3 done 2026-12-25**: TradingView's `ta` v14 library matches TradingView on 27 of 27 plots, BTC 4 hours and AEP daily |
| 9. Requests | `request.security`, `security_lower_tf`, `currency_rate`, `ticker.*`, symbol mapping | bank request cases match, including lookahead and gaps | L, **parts 1 to 3 done in tests 2026-12-25 (`request.security` on the chart's symbol at its own or a higher timeframe; `ticker.*` and Heikin Ashi requests; lower timeframes; Phase 9 parts 1 to 3, above), not heard** |
| 10. Drawings and tables | lines, labels, boxes, tables, linefills, polylines, the Script tables view | bank drawing cases match by position and count; lead signs off | L, **done in tests 2026-12-25: part 1 the runtime, part 2 drawn, heard, Script drawings (Alt+Y) and its Tables tab (Ctrl+Alt+T) (Phase 10 parts 1 and 2, below); not heard** |
| 11. Alerts | `alertcondition` in the alert dialog, `alert()` through the channels, message placeholders | alerts fire on the right bars in tests; heard by Cody | M, **done in tests 2026-12-25 (part 1 `alertcondition` and placeholders, part 2 `alert()`), not heard** |
| 12. Strategies | the `strategy.*` mapping onto the shared strategy contract and the TradingView fill rules (no emulator; see Strategies above) | bank strategy cases match TradingView's List of trades | L, re-estimated 2026-12-24 after strategy step 3 (was XL); built in strategy step 4 |

**The order after phase 7 (2026-12-25): 11, 9, 10, then 8.** Counted over the 732 distinct indicators
in the local corpus (`strategy-lab-data/pine-bank/corpus/`, not committed): `request.*` or `security`
in 54, a `line`/`label`/`box`/`table`/`linefill`/`polyline` `.new` in 51, `alertcondition` in 32,
`alert()` in 12, a library `import` in 1. Alerts go first though fewer scripts use them: the phase is
the smallest (M), it rides on the alert dialog and evaluator that already exist, and an alert is what
a trader away from the chart hears. Requests and drawings follow by use; libraries are last.

**Phase 10 part 1 (the drawing runtime) is done in tests (2026-12-25, nothing drawn or heard yet).**
`line`, `label`, `box`, `linefill`, `polyline`, `table` and `chart.point` run in Core
(`PineLibraryDrawings`, `PineDrawingStore`): every constructor, getter, setter, `copy`, `delete`,
`.all`, `array.new_*` and the drawing constants, with TradingView's own strings for styles and
places. Fourteen TradingView probes on BITSTAMP:BTCUSD 60 settled the rules, and nine of them are
committed as fixtures (`Fixtures/PineScript/Runtime/Drawings`, 54 plot lines over 600 bars, all
matching):

- Limits: 50 of each kind by default, set by `max_lines_count`, `max_labels_count`,
  `max_boxes_count` and `max_polylines_count` on `indicator()` or `strategy()` (1 to 500, polylines
  to 100). Linefills share the line limit. A kind may run five over its limit; the creation that makes
  it six over deletes the oldest until it is back at the limit.
- Protected from that trimming: the new drawing, and any drawing a variable holds directly (in any
  frame, `var` or not) now or at the end of the previous bar. One held only inside an array or an
  object's field is not protected.
- A deleted or trimmed drawing reads `na`; getters on it give `na` and setters do nothing.
- Deleting a line deletes the linefills that use it; a line trimmed over the limit does not.
  Filling the same two lines again, in either order, gives back the existing fill.
- One table per screen position: a new table, or `table.set_position`, onto a taken position deletes
  the table there.
- `xloc.bar_index` positions more than 500 bars ahead or 5,000 back stop the script with
  TradingView's message; `xloc.bar_time` has no limit. `line.get_price` on a by-time line is an error,
  on a vertical line `na`, and otherwise extends the line past its ends.
- A table cell outside the table stops the script, naming the column or row.
- Drawing changes on a forming bar are undone with the bar, like variables.

Unbuilt and refused by name: `text.format_*` and the `*_set_text_formatting` setters, and the
`tile.*` family. Unverified: the default text colour of `label.new` (white, from the reference, not
probed) and whether filling the same pair again takes the new colour (ours does).

**Phase 10 part 2 (drawn and heard) is done in tests (2026-12-25, not heard).** Design: the
accessibility lead's part 2 map (labels, the dialog, the detail key, bar close, the Object Tree).

- Two snapshots per script (`ScriptDrawingStamp`, stamped by `IndicatorOrchestrator`): the drawings
  that stood at the last bar close, which speech, Script drawings and the Object Tree read, and the
  current ones, the forming bar's included, which the chart paints (`ScriptDrawingPainter`) and the
  table overlay shows (`ScriptTableOverlay`). Nothing is said and then taken back.
- Painted in the script's colours (`na` not drawn), in the script's pane. Simplified: a curved
  polyline is straight, label shapes are plain marks, text in the chart's font at the script's size.
- Speech (`ScriptDrawingSpeech`): names by kind and creation order, never colour; label shapes in
  words; "follows price" for a label moved on a later bar. The bar-close rule for chatty scripts is
  `made > 8 && made > closedBars / 4`; the floor of 8 stops a few-bar chart from swallowing a single
  label.
- Script drawings (Alt+Y, Go bar `DRAWN`): one tab per kind present with its count, a captioned
  table each, Enter on a name goes to the bar and closes; a drawing off the loaded bars is said and
  the dialog stays open. The Object Tree row says "(drew 2 lines, 12 labels)".
- A script that only draws, with no plot, is added with one hidden, muted, empty part named
  "Drawings" (component `drawings`) so the chart keeps it; the alerts dialog leaves that part out.
- The lead's review of the dialog (2026-12-25), applied: focus that a bar close leaves on a
  removed row goes to the selected tab, or the heading (`accessibleTrader.focusIfLost`, only when
  focus fell to the page); the Lines tab names fills ("Lines, 2, and 1 fill", "Fills, 1"); no blank
  cells ("not reached", "unknown", "none"), a box's reach in its own column; regions "Labels
  table" and so on, "Script table N" for a Pine table; the Script list has a real label; the
  overlay's text is at least 0.75rem and drawn black or white where the script's ink would not
  reach 4.5:1 on what is behind it; bar close says "Too many labels to read at each bar close.
  They are listed in Script drawings, Alt+Y." and the Object Tree "labels not read at bar close",
  the note straight after the name. Not done (NICE): the dialog's style block sits inside it, as
  other dialogs' do; the muted header text's contrast is the theme's; a region's name ("Lines table")
  is heard just before its caption ("Lines, 2, left to right"), a near repeat (the lead's re-check).
- Unverified: focus returning to the chart after Enter closes the dialog (bUnit sees the
  dispatches, not the browser's focus); the dialog takes the last closed bar as the bar count less
  two, which is right for a live chart and one bar early on a chart with no forming bar.

**Phase 11 part 1 (`alertcondition`) is done in tests (2026-12-25, not heard).** Each `alertcondition`
is a component the alerts dialog offers with the one condition "Is true", once per bar; the dialog
fills the name and an editable message from the script, and the alert says the message with
TradingView's placeholders filled from the bar it fired on (`ScriptAlertMessage`). Unverified:
whether TradingView's `{{plot_N}}` counts only `plot()` lines (ours does) or every output.

**Phase 11 part 2 (`alert()`) is done in tests (2026-12-25, not heard).** A run records each call
(bar, time, call line, frequency, message; an `na` message records nothing). A script that calls
`alert()` gets a hidden, muted part "Any alert() call" (1 on a bar whose run called it), which the
alerts dialog offers with the one condition "Calls alert()". Only a live chart's run passes calls on:
the indicator orchestrator (full, tick and prepend paths) and a background tab's alert copy stamp the
hidden parameter `__live_alerts`; backtests, the strategy lab and a background tab's strategy copy
never do. On a live chart the provider's per-chart memory says nothing on the first run, drops calls
on older bars, says `freq_all` every time but spaced (below), `freq_once_per_bar` once per call line and bar, and
`freq_once_per_bar_close` only from the closing run (a full recalculation treats the bar before the
forming one as just closed, once). It publishes `PineAlertCallEvent`; the focused chart and each
background tab fire the matching alerts on their own chart (`ScriptAlertCalls`). The message is said
as built: TradingView does not fill placeholders in `alert()`. Unverified: the string values of
`alert.freq_*` (TradingView does not publish them; a script that compares them as strings could
differ). Not done: the app-closed monitor does not pass calls on; two instances of one script on a
chart both fire.

`freq_all` spacing (Cody, 2026-12-26). A forming bar reruns on every price update, so `freq_all`
on a true condition calls alert() several times a second. The provider says a `freq_all` message at
most once every 10 seconds per chart (`RepeatSpacing`), where messages that differ only in their
numbers count as the same ("up at 61,250.5" and "up at 61,251"). The calls in between are counted,
and the next one said ends "Repeated N more times." ("Repeated once more." for one; `PineAlertCallEvent.Repeats`; wording from the accessibility lead, 2026-12-26).
Different words are spaced apart separately; the other frequencies are not spaced. The script runs as
on TradingView: only speech is spaced, and the alert's "Calls alert()" part still marks every bar.
Calls held at the end of a run of them are not said later (no timer): if the condition stops, the
count is lost. TradingView instead stops an alert that triggers too often; we did not check its limit.

**The first release line is after phase 7.** From then on the manual says, truthfully, what runs: "Pine
Script v5 and v6 indicators that do not use other symbols or timeframes, libraries, drawings, tables or
alerts", and each later phase widens it. "Fully" is reached at phase 11 for indicators and phase 12 for
strategies.

**How the work is done.** Each phase splits into handoffs of a size DeepSeek has done well (one namespace
of the library, one output type, the parser's expressions then statements), each with its own tests and
sabotages; Claude writes the handoffs, reviews every result, runs its own sabotage and merges. The bank
and the decisions about meaning stay with Claude and Cody.

## Risks

- **Size.** Pine is a large language, and TradingView changes it most months. The catalogue and coverage
  report make what is missing visible, and an unknown name is refused by name (D5), so a new TradingView
  function fails clearly rather than wrongly. Keeping up is ongoing work after phase 12.
- **Undocumented behaviour.** Ties in `ta.highestbars`, `na` inside `ta.*` windows, rounding in
  `str.tostring`, session edges on early-close days. Only the bank finds these; it should keep growing
  as users report differences.
- **Captures depend on TradingView's page internals**, which it can change at any time; the cases
  already captured stay valid, only new captures would need the tools fixed.
- **The free plan's limits:** two indicators per chart (the probe takes one slot), and a calculation
  time limit that heavy scripts exceed (Cipher-sized scripts did). A case that hits the limit is
  captured on fewer bars or a shorter timeframe, or marked "not captured" with the reason.
- **Stock sessions and time zones** depend on each provider's symbol metadata, some of which may not
  exist yet (checked in phase 4: providers give the symbol, provider and display name only; Phase 4 result).
- **Floating point** in long recursive filters can drift in the last digits; the tolerance rule handles
  it, and a loosened case must say why.
- **Licences of pasted scripts.** Users paste scripts for their own use, stored on their own machine. A
  later sharing feature (shared charts) must not publish a pasted script's source without respecting its
  licence; noted for that design.

## Open questions for Cody, with recommendations

**Decided 2026-12-22.** Cody took every recommendation below ("I'll take your recommendations for the
questions"). What that means where a recommendation left something open: for 2, Claude fills the
bank and Cody may name indicators at any time; for 12, any marker text with a letter or digit is now
spoken ("TP", "B"), built the same day; for 15 and 16, the words stay until Cody has heard them and
asks for a change. The 10 questions from the phase 5 accessibility review were decided the same way,
listed after question 16.

1. **TradingView exports.** *Answered 2026-12-20:* Cody cannot use TradingView with a screen reader, so
   Claude captures the values itself from the chart's memory (see Capturing, under Verification).
   The account is a spare free one; anything on it may be removed.
2. **Which indicators first?** *Recommendation:* you name up to ten you use or want, and I fill the rest
   of the bank to cover the language.
3. **The website.** Allow Pine import there? (The demo is gone; Cody 2026-12-26: signed-in users only, later.) The runtime needs no sandbox (D1), but a visitor's script
   uses server time within the budgets. *Recommendation:* yes, with tighter budgets, after phase 7 has
   run on the desktop for a release.
4. **Strategies on accounts.** Backtest only in this stage, as above? *Recommendation:* yes; paper and live
   later, as their own plan.
5. **Exchange prefixes.** For `BINANCE:` symbols, use your saved venue (MEXC) without asking each time?
   *Recommendation:* ask once per prefix and remember.
6. **Earnings, dividends and splits.** Map `request.earnings` and friends to the terminal's own EDGAR and
   Finnhub data where it has them? *Recommendation:* not in this stage; refuse by name, revisit after
   phase 11.
7. **Version 4 scripts.** Refuse with the "convert it in TradingView" message (above)? *Recommendation:*
   yes for now.
8. **Colour speech defaults.** A plot's colour changes are spoken by default when it uses at most 3
   colours and changes on at most 20% of this chart's bars. *Recommendation:* keep, and change them
   after hearing a few real scripts.
9. **Busy markers.** A marker on more than 25% of bars is drawn and readable but not narrated at bar
   close until picked with N. *Recommendation:* keep.
10. **Colour words.** Pine's own names ("aqua", "fuchsia", "teal"), with teal counted as green when
    comparing with your candle colour for "Painted". *Recommendation:* keep Pine's names, since the
    script's author chose them.
11. **The tint brake.** "{Name} is changing every bar, not announcing it." after three changes in a
    row, then quiet until it holds for three closes (the same rule as plot colours).
    *Recommendation:* keep.
12. **Text markers.** A marker's text was its name only when it had 3 or more letters (or was an emoji);
    shorter text such as "TP" or "SL" fell back to the shape name. *Recommendation:* say any text, if
    you find "TP" more useful than "Up triangle below bar". *Built 2026-12-22:* any text with a letter or
    digit is said; punctuation alone still falls back to the shape.
13. **Dev hook sentences.** "Added X: 1 plot, no levels. Press N on it to narrate it."; "This script
    uses 2 features the terminal does not support yet. The list is below the Add button." The hook is
    replaced in phase 7. *Recommendation:* approve as a stop-gap.
14. **Detail key.** "Share 12.35 percent in aqua" and "1.00, from line 4". *Recommendation:* keep.
15. **Emoji names.** English only, from the Unicode names ("heavy ballot x", "flag US").
    *Recommendation:* rename the odd ones ("cross mark") once you have heard them.
16. **The manual's Pine rows** in `docs/USER_MANUAL.md`, "What speaks when" and the Pine lists.
    *Recommendation:* read them once and change any words.

The phase 5 accessibility review's 10 questions, decided 2026-12-22 as recommended:

1. A newly added script narrates only after N, like a built-in; the "added" sentence says "Press N on
   it to narrate it."
2. Colour words are the script's own Pine names; transparency is not said for Pine colours (built-ins
   keep "faint").
3. The gates start at 3 colours, 20% of bars for colour changes and tints, and 25% for markers.
4. Arrowing says a multi-colour plot's colour on arrival and on change even when "Say what signals look
   like" is off.
5. Emoji names are on by default, from the bundled table.
6. Budget stops are spoken as errors on the Interface channel, not Critical.
7. A stopped script stays stopped until the user acts. Not yet true everywhere: a full recalculation
   still re-runs it (phase 5 B1 result); phase 6 treats an input change as the user acting.
8. Browser-closed watching (`HeadlessChart`) skips Pine scripts and says so, as built in phase 5.
9. Playback says Pine markers only, no colour changes.
10. The manual has the Pine colour-changes row in "What speaks when".

## Docs to keep in step

As phases land: `docs/USER_MANUAL.md` (the "From PineScript" paragraph is replaced by a Pine Script
chapter: importing, what runs, what never can, inputs, tables, the script log), `docs/SHORTCUTS.md` (any new
keys), `docs/SDK_GUIDE.md` (the PineScript references), `docs/SANDBOX_DESIGN.md` (that Pine scripts run in
the interpreter under budgets, not the worker, and why), `docs/CODEBASE_KNOWLEDGE_BASE.md` (the iOS
paragraph), the website's feature list at the release, and CHANGES, TODO and WHATSNEW with every phase.
