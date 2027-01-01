# TODO: Accessible Trading Terminal

This file lists only what is LEFT to do. What was done, with its caveats, is in `docs/CHANGES.md`.
Finished items and the full wording of older ones are in `docs/archive/TODO_HISTORY.md`: the whole file
as it stood on 2026-11-04 at its top, and this file's top half as it stood on 2026-11-21 at its end.
"archive 9300" below means line 9300 of that file.

## START HERE (after 2.23.1, released 2026-12-31)

The rule that has held since 2026-08-25: **demonstrate the defect, or mark it explicitly unverified.**
Reading code for bugs filed 283 findings in 2026-08 and about half were wrong; compiling the escape or
running the sabotage is what found real ones. Test one thing, write down what the test could not show.

The order:

1. **What Cody says comes first.** Everything built up to 2.19.0 is heard (Cody, 2026-12-26). Everything
   since is built and tested but not heard: see "Not heard yet" below.
2. **The SDK ideas for the next release** (next section). The seven demonstrated SDK defects are fixed in 2.22.0.
3. **The open items below, in the order the file gives them**: shared charts and remote assistance leftovers,
   away alerts, the updater's first real update, the Pine Script phases, then "Asked for, not built yet".
4. **Trading through the venues** is built but has not been tried on a demo, practice or real account.
   Treat it as unverified until an account answers.
5. Cody's open questions (**Q**), then the older audit findings at the end. Those were filed in 2026-08 and
   earlier and have not been re-checked (the indicator, accessibility and workspace ones were, 2026-11-21):
   check CHANGES and the code before taking one.

Standing facts: the full test suite runs on GitHub Actions at the push, not locally; build in a worktree,
never in the main checkout under a running server; the DBSI study is closed (Cody, 2026-11-17).

### Found while building the web chart library (2027-01-01)

- **Zoom throws on a chart of fewer than ten bars** (demonstrated on `ViewportReducer` with the real
  `ViewportNavigationService`: `Math.Clamp` is given a minimum, margin + 10, above its maximum, bars + margin). What the
  app does with it is unverified: the zoom keys run through `InvokeOnMainThread`, so it may end the connection or be
  swallowed. Try "-" or "=" on a new listing with a few bars before fixing. The web library keeps the view unchanged instead.
- **Zoom in on a chart shorter than the view may leave one bar in view** (suspected, not checked by ear): with 60 bars,
  four zoom-ins put the first visible bar at the newest one, and the next Left snaps back to the start.
- **Change log entries published in the same moment can be stored in either order** (seen in CI: an error followed by
  a reconnect came out reconnect first). Each entry is appended fire-and-forget. Whether the Changes list then reads them
  in the wrong order is unverified.

### Desktop sharing (released in 2.23.0 and 2.23.1, not heard)

What was built, with its caveats: CHANGES, 2.23.0. How it works: [DESKTOP_SHARING_DESIGN.md](DESKTOP_SHARING_DESIGN.md).
What is left:

- **Levels** (for example the 30 and 70 lines of the RSI) are sent in the share document but not drawn on a desktop share.
- **Indicator values for updated bars.** A bar that arrives as a small update has no indicator values until the owner's
  next full copy, up to 15 seconds later. The kept copy's indicators come from the first copy's recipe, not later changes.
- **The desktop dialog has no viewer count**, and **Show log**, **Copy to my charts** and **Report** say "is on the
  website for now". Opening someone else's link in the app says the same.
- **Options are not remembered across a restart** (**What to include** goes back to its defaults).
- **A real screen reader pass**, the matrix in [SHARED_CHARTS_DESIGN.md](SHARED_CHARTS_DESIGN.md) ("Before release": NVDA with
  Firefox and Chrome, JAWS with Chrome, Orca with Firefox, VoiceOver with Safari), extended to the desktop: the Account tab
  and its code, the Share dialog and **What to include**, the **Check before you share** step, the once-only lines
  ("Sharing paused, reconnecting.", "Sharing resumed.", the owner offline and back online, the lost connection, the
  refused update and "up to date again" lines), and the three defaults told to Cody (focus on the heading, "Sharing
  resumed.", Share returning focus to where it was opened). None of it has been heard or seen in a browser.
- **The MAUI head** has never been built with these changes. Its loopback sign-in receiver and its sharing registration
  are untried.
- **Windows and Mac** have never run the sign-in, the OS secret store (opt-in on Linux and Mac; DPAPI on Windows) or the
  share. The Windows-only store test first runs on the next push.
- **A workspace export** imported while its exporter's private key is live still resolves (the exporter's own hand-over).

### Not heard yet (all built and tested; Cody has not tried them with a screen reader)

- **2.23.0 and 2.23.1**: sharing a chart from the desktop app (Settings, Account; Share chart; Check before you share; the
  website viewer), the **Signed-in devices** section, the toolbar's **Share chart** and **Remote assistance** buttons
  (website), and the indicator template buttons on the bar under the chart.
- **2.22.0**: shared charts, remote assistance (two people in two browsers), guest limits, delete-everywhere and
  the verified email following a sign-in, the helper's tab bar, read-only tabs.
- **2.21.0**: alerts while away and paper fills and liquidations by email; the "Confirm your email address" section.
- **2.19.0 and later, local only**: the first real update (needs a release newer than the one installed);
  Pine phases 8 to 12 (libraries, requests, drawings and tables, alerts, statistics), `strategy(currency=)`,
  the `freq_all` spacing, the background tab's "Earlier, ... read" sentence, headline markers (drawn, for a
  sighted helper), day separators (drawn only).
- **Checked, not heard**: the Pine probes 9 to 13 against TradingView; the manual read as a newcomer.

## SDK: next release (the 2026-12-29 SDK review's ideas; Cody, 2026-12-30: "leave the items deep seek suggested for the next release")

The seven demonstrated defects and the doc errors are fixed (CHANGES, "SDK audit fixes"). These are ideas, not
shown defects; each says who it helps.

- **Compile the doc samples in CI**, so a sample that stops building (like the missing `using` found this time) fails a test. Helps every new plugin author. Medium.
- **Widen `SdkReleasedSurfaceTests`** to every public type, constructor and member an outside plugin can call, not only the ones AssetFeed used. Positional records and optional parameters are the risky shapes. Medium.
- **A NuGet package for the SDK**, so an author need not clone the repo to reference it. Medium; needs a version scheme.
- **A plugin testing kit**: fake `PluginHostServices` bridges (key checkout, HTTP factory with a canned answer), so a plugin can be tested without the app. Medium.
- **Logging and speech bridges**: a plugin has no host logger and no way to say something to the user through the app's speech. Medium.
- **SDK version negotiation**: a plugin cannot say which SDK it needs; a too-new plugin fails at load with a type error, not a sentence. Medium.
- **CancellationToken overloads** on the provider calls that lack one. Large (every plugin interface); needs default interface members to stay compatible.
- **`TradeSignal` factory methods** so the two-meaning `StopLoss`/`TakeProfit` fields (price or distance) cannot be mixed up. Small.
- **Say a plugin that failed to load**, with the reason, instead of only logging it. Small.
- **A strategy-plugin trust manifest script** to match `tools/generate-plugin-trust-manifest.sh` for providers. Small.
- Unverified concerns from the same review, not yet shown: a plugin's own dependency DLLs are not hash-checked (only `AccessibleTrader.Plugins.*.dll` is); every plugin can check out any provider's key by name; SkiaSharp and CommunityToolkit are not in the shared list, so a plugin shipping its own copy gets a second copy of those types.



## Shared charts and remote assistance (released in 2.22.0, website only, not heard)

Design: [SHARED_CHARTS_DESIGN.md](SHARED_CHARTS_DESIGN.md) (and [DESKTOP_SHARING_DESIGN.md](DESKTOP_SHARING_DESIGN.md) for the desktop). What was built and its caveats: CHANGES, 2.22.0.
Nothing in it has been tried by two people in two real browsers.

Later (Cody, 2026-12-31): remote assistance in the desktop app is not built (sharing a chart is; see Desktop sharing above).
- The indicator template buttons borrow the Save and Load workspace icons, so the two pairs look the same
  (accessibility lead, 2026-12-31): give the templates their own icons.

To hear and check:
- Shared charts and remote assistance, two people in two browsers.
- The account page for someone who signs in through the website's own account (a link, no form), and that a
  changed or newly verified email follows at the next sign-in.
- A helper with two people at once (Ctrl+Alt+R on each tab, Ctrl+Alt+Shift+R, the cap of 5); an earlier
  same-name tab keeps the plain name. Not tried with real browsers.
- Helper follow-ups: a remote tab turning up while focus was on a removed button puts focus on the chart; the
  idle warning and the ending name the person; the tab bar hint; the 5-person sentence in the dialog.
- A viewer tab (no toolbar, "Read only. This is Cody's chart." once) and a remote tab (no Settings or Deposit
  buttons).
- The helper's tab bar with a screen reader: it is a new element when it changes over and focus is put back
  on it; check NVDA and VoiceOver say the new tab list and do not go quiet. Whether entering their tabs reads
  too long in NVDA and JAWS ("Sam's tabs. Tab 2 of 4 selected."); if so, drop the hint and keep the announcement.
- The guest limits: the stopped-tab dialog when the guest chart is opened in a second tab (read when switching
  back, focus on Reload this page); the refusal "Guests can have two chart tabs. Sign in for more..." on Ctrl+T
  and the + button; the stopped tab is silent; the + button's description ends with Alt+Shift+N.
- A reload keeps the shared tab: the saved tab keeps its share; closing the tab or replacing the tabs stops it.

Open decisions:
- Should each person's sound settings for a series (muted, volume, narrated) cross to the other, or stay with
  each person, like zoom? Today they cross with the form.
- The same session open on two pages, both with the shared tab: both send to the share. Should the second
  page's tab be read only?
- Someone in by a shared link has the whole terminal (a full page, not a viewer), so they can open other
  charts without a guest place. Cody's call was "they're simply viewing"; watch whether links get used to get
  round the limit.
- A link whose tab is already open says "Tab n: ..." (the switch) before the greeting's "Already open." if a
  page's store outlives a reload. Quiet the switch?

Not built or not proven:
- The key echo and the shared cursor: the hub carries the cursor; nothing sends it yet.
- The 1-minute idle warning is said; it is not shown in the dialog.
- "Choose a display name first" is a sentence; the accessibility lead asked for a link to the account page in
  the dialog (rule 9).
- Ctrl+Alt+R with another dialog open should close that one and open Remote assistance (lead's rule 7).
- On a Mac with VoiceOver: is the Allow prompt's description (who is asking, what they can do) read when it
  opens? NVDA and JAWS read it; if VoiceOver does not, put the name in the spoken dialog name ("Allow Cody
  (…7f3a) remote control dialog opened"). The Allow button names them either way.
- AltGr (German layout) and Firefox Reader View on Linux with the new keys: no test yet (rule 10).
- The helper's tab bar at 320 px wide, the Report dialog at 320 px (reflow), the strip's buttons' focus ring in
  each theme, and the helper bar's dashed border contrast in the light and high-contrast themes (3:1 not computed).
- Only the first 50 of the other person's tabs are listed, names cut at 60 characters; the number row reaches
  1 to 9 (the arrows reach the rest).
- A burst over 30 changes in 10 seconds is refused ("Changes are coming too fast"); the last state then
  reaches viewers only with the next change. Send the latest form once the window frees.
- A change that came while a followed tab was behind is dropped if the owner stops before the viewer switches
  to it; the tab then keeps the older form.
- Two open pages of one person after a server restart: the hub's count of which pages hold a share is in
  memory, so if the page without the shared tab reconnects first, it stops the share the other page's tab still
  carries. Keep the holds per circuit through a restart, or wait a moment before stopping.
- A deleted account's open tab stays on its page until its next re-check (up to 5 minutes; nothing can close it
  sooner). Cody to decide if that is fast enough.
- Tests missing: the `IsApplying` guard in the attachment (the fake tabs never apply on another thread, so
  removing it stays green); the page title's wiring in `MainLayout` (`TabLabel.SharedTitle` is tested; the
  layout's use of it is not); the `AddDrawingEvent` and `NavigationEngine` remove-series guards on a read-only
  tab. The Go bar words DEPOSIT and WITHDRAW exist only to satisfy the one-entry-per-command rule.
- Flaky under load: `BinanceVenueRulesTests.Account_reads_are_shared_until_an_order_cancel_or_account_frame`
  failed once in a 2263-test run on 2026-12-29 and passed 5 of 5 alone. Find the timing it leans on.

## Updater (shipped in 2.19.0; heard as far as 2.19.0 can show it)

Design and decisions: `docs/UPDATER_DESIGN.md`. Built and tested (CHANGES, 2.19.0): signed manifest, download
with hash check, the hand-over for each kind of download, the hourly check, the chime and notification, the
update window, and Settings > Updates. Run `tools/update-e2e/run.sh` before every tag (`docs/RELEASING.md`).

- [ ] **The first real update**: 2.19.0 or later should chime and offer the next release once it is published.
  Not yet seen on any download Cody uses; the Windows app, the Windows browser version and the Mac app's "open
  the download page" have never run an update anywhere. Ask Cody which one he will try first. To hear: the
  update window (chime, name, version sentence, Download update, confirm question, progress at 25/50/75
  percent, Not now, Skip version); it waiting while you type, then opening when you stop; with the browser
  closed, the chime and desktop notification; a real update with Orca ("Connection to the terminal was lost",
  then "Updated to version X. Reloading.", nothing about a session ending, then "Accessible Trader X is
  installed." once). None of this has run across a real update (the reload and the installed sentence are
  tested end to end only on Linux).
- [ ] An update check where the signed list lacks this download's file says the signature failed
  (`UpdateChecker`, `SignatureFailure`). It is silent on the hourly check, but the Updates tab shows it. Say
  instead that this release has no file for this download yet.
- [ ] The same end-to-end run on Windows (installer and folder): only on the CI runner, not run.
- [ ] The Mac app only opens the download page (sandboxed, unsigned, never run on a Mac).
- [ ] **Cody to try the Windows setup with a screen reader.** The runner installs, upgrades and uninstalls it
  silently and checks every file; nobody has gone through its screens with NVDA or JAWS. Inno Setup's wizard is
  standard Windows controls, so it should read, but that is not shown.
- [ ] Two load flakes from a full Debug run (2026-12-26): `TradingDashboardMoneyTests.AStaleStopLossIsNamed`
  (bUnit `UnknownEventHandlerIdException`: an element found before a re-render was changed after it) and
  `SerialDotPadTests.Driver_TranslatesThePanKeys` (its 17 s wait ran out; failed on GitHub too, push 7062ede6,
  and in a local Release run; 5 of 5 alone). Not looked into; watch CI.
- [ ] Load flake, full local Release run 2026-12-31: `PineMemoryLimitTests.A_matrix_raised_to_a_large_power_stops_at_the_bar_limit`
  failed once in 17,665; its class passed 3 of 3 alone. Not looked into; watch CI.
- [ ] `StrategiesWindowRound3Tests.The_export_box_goes_away_when_another_strategy_is_chosen` failed twice in wide
  runs (2026-12-25, 12-26; 5 of 5 alone). It clicks outside the dispatcher, the race fixed in
  `StrategiesPineTabTests` (`On`); likely the same, unproven. The round-3 and outline-editor tests now find and
  click in one turn; watch CI.
- [ ] `StaleIndicatorOnAssetChangeTests.A_new_brick...` flake: a race in the test, fixed 2026-12-25; watch the
  next CI runs to confirm it is gone.

Not verified:
- Whether `document.visibilityState` reports hidden when the MAUI window is hidden to the tray; the window-or-notification choice depends on it.
- "Your session and open orders are kept" in the confirm sentence: open orders are at the venue; the session survives only as far as the workspace autosave does. Not tried across an update.
- "Startup speech still going" is not one of the conditions the update window waits for (the design lists it); only typing, another dialog and a key in the last 2 seconds are.
- The chime ignores F2 (the chart's mute). Only the master sound switch and interface sounds turn it off. Cody to say if F2 should silence it too.
- Escape while a download is running was not tested in the Updates tab.
- A full disk while unpacking is tested with a stand-in step that throws the Linux disk-full error; the Windows disk-full codes are taken from the .NET source, not seen on Windows.
- Settings that change without an `input` event (buttons such as a theme apply or a key rebind) do not mark Settings unsaved, so Install now is not held for them.

## Website alerts while away (released in 2.21.0 and 2.22.0, not heard)

Alerts keep working after the browser closes for signed-in accounts with a confirmed address, and email what
fired (10 a day by default, one email per check). Paper orders fill while no tab is open for every signed-in
account; the email needs a confirmed address. What was built and its caveats: CHANGES, 2.21.0 and 2.22.0.
- [ ] To hear and see: the "Confirm your email address" section and email, an alert email arriving with the
  browser closed, its stop link, the "While you are away" group in Delivery settings, the note after the first
  alert is added, the day's last email saying so, and a resting paper order filling with the browser closed,
  and its email.
- [ ] Paper trades with the browser closed are fed only on charts the account has a position or resting order
  on, at the alert monitor's pace (a minute; stocks 5 minutes or an hour), so a stop can fill up to a look later
  than a tab would have filled it, at the price the bar reached. A server down longer than the three bars its
  first look asks for can miss a dip in the bars before them.
- [ ] After a restart the first look at a chart reads the last two bars, so an alert can fire again for a
  crossing already reported. Fix: keep `AwayPriceWindow`'s last look on disk.
- [ ] A browser with the terminal open can save its own copy of the alerts over a stop link's change.
- [ ] "Only once" alerts (fire, then turn off) are not built.

## Manual and quickstart accuracy pass (Cody, 2026-12-24)

Done (CHANGES, 2026-12-24 and 12-25). Left:
- [ ] The tab rows: if the selected tab is ever not rendered, focus sits on tab 0 with no tab selected, and
  Home there does nothing, because `TablistNavigator.Target` reads -1 as 0. Not shown to be reachable. None of
  the tab-row fixes has been heard by Cody on a real screen reader.
- [ ] The chart-pattern rate (8.1 to 9.2 percent) was measured before range detection; measure again if the
  manual should keep a number.
- [ ] The manual: read a chapter or two as a newcomer would; say what still assumes too much.

## Strategy design (2026-12-22): one system for builder, Pine and C#

Design: `docs/STRATEGY_DESIGN.md`. Steps 1 to 5 are built and shipped (CHANGES): the runner and
simulated broker, Pine `strategy.*` on the same broker, TradingView's fill rules, the outline model and its
engine, risk limits, the Strategies window and the Pine strategy tab. What is left:

- [ ] **Step 6, the live broker**: live does not go through the runner (no gates there, same-side stays
  re-arm); running a Pine strategy live (paper or broker) is not built; live pyramiding is refused; live
  suggestions cannot apply the fill-based limits.
- [ ] To hear (Pine strategies, not heard): paste a Pine strategy on the Pine Script tab (Alt+S), Save it, Run
  backtest on a chart and hear the one sentence; arrow the saved list; edit and choose another to hear the
  unsaved question; Delete; in a Builder form, type a letter into a number field and Apply (S7).
- [ ] Accessibility review wording, not heard: a signal on another timeframe crossing a line on a third reads
  "Price close crosses above SMA (period 50), weekly on the daily chart", which is hard to follow; the limit,
  clock and percent-of-equity sentences (STRATEGY_DESIGN section 9 and 14.11).
- [ ] **Tell Cody**: the drawdown limit counts closed equity only (TradingView's rule, not the open-loss count
  he accepted); the daily loss counts the open trade.
- [ ] Risk limits: run a drawdown probe that stops on a stop or target fill (only reversals at the open are
  proven); a probe for the zero-equity exit name and for percent sizing without a risk limit; `alert_message`
  sends nothing; `strategy.risk.allow_entry_in`, `max_cons_loss_days`, `max_intraday_filled_orders` and
  `max_position_size` are still refused.
- [ ] Broker gaps: `ExitOrder` has no `OcaType` (exit groups cancel only); the sandboxed worker pipe does not
  carry orders, so script strategies run on the in-process development path only; the causality probe does not
  check order streams; a protective stop or target that fires at the venue (`StopHitEvent`,
  `TakeProfitHitEvent`) does not reach `OnOrderFilled`; the order-owner map is in memory only, so a fill after
  a restart is not routed; managed-exit fill timing per venue is untested; `Lot.NoExitBar` is read only where
  the order of events already makes it dead, and `leg.TrailBest = leg.Activation` cannot differ (both are
  equivalent sabotage survivors). Percent-of-equity sizing uses realized equity, not open profit: unverified
  against TradingView.
- [ ] The Strategy Lab has no timeframe service, so a spec with a higher-timeframe leaf is false in every Lab run;
  a service that builds the higher timeframe from the Lab's own snapshot would let the Lab test them. Open, not
  scheduled.
- [ ] Small doc fix: the comments on `LogicOperator.Score` and `ConditionGroup.ScoreThreshold` say a missing
  threshold works as OR, but the evaluator uses "more than 0 points", which differs when a true signal is
  worth 0 points.

### AssetFeed plugin in the terminal (2026-12-24)
- [ ] Hear it: an AssetFeed chart with no key should say "No data for AEP from AssetFeed: <its reason>. The
  chart is empty." Only if AssetFeed reports the reason on its error stream; if it throws instead, the terminal
  still says "Failed to load data ... Please check connection." (not changed). Shown by a test, not with
  AssetFeed itself.

### Strategy step 4: TradingView trade lists
Done (CHANGES, 2026-12-25); every closed trade of the five scripts and the probes agrees but one label.
- [ ] Not settled: whether the float closeness is relative or a fixed part of a tick (only tick 1 at BTC prices
  was probed); a `close_all` beside a same-side entry. A probe on a symbol with tick 0.01 would settle the first.
- The Bitstamp regression test (`PineStrategyBitstampRegressionTests`) catches change, not error: the lists are ours.

### Pine phase 12: strategy statistics (built 2026-12-26, not heard)
- [ ] To hear: a Pine strategy that plots `strategy.max_drawdown` and `strategy.closedtrades.max_runup(strategy.closedtrades - 1)`,
  backtested on the Pine Script tab (nothing new is spoken; the plots are read like any other); any Pine
  strategy backtested under each fill rule (under TradingView's rules the Results' "Max drawdown" is
  TradingView's, said "as TradingView measures it", "5.00 percent, or 50.00 in money"; the terminal rules keep
  "Max drawdown, including open trades"); a Builder backtest sized from notional equity says "Trades were sized
  from the strategy's own account size, 10,000, not from Starting Capital." under its Results; any published
  strategy with `currency = currency.USD` backtested on a MEXC USDT chart (a note counts as "1 note.").
- [ ] Open: TradingView's `max_runup_percent` once the equity is below zero (p7 from 2025-02-10 08:00: 75.83
  where ours keeps 52.31). Brute-force search found no formula. A probe that falls below zero sooner and
  climbs back might show it.
- [ ] Not probed: a trade opening and closing at one open with slippage; whether exit limits round to their
  price or better as entry limits do; resting entries in a reversal sized when given; a flat position with an
  opposite entry waiting; s2's trade 395 names its reversal's two entries the other way round from TradingView
  (same numbers).
- [ ] Not built: converting a strategy's results to its `strategy(currency=)` (with `strategy.account_currency`
  giving that currency, as TradingView does; ours gives the chart's); `strategy.convert_to_account` and
  `convert_to_symbol`; `strategy.order`. `closedtrades.first_index` is always 0 (the terminal keeps every trade,
  TradingView drops the oldest past 9,000).

### Custom indicators and C# startup (in 2.19.0)
- [ ] Restart the app with a saved C# indicator on a chart and confirm it runs. The fix is tested through
  `IndicatorEngine.CalculateWithBandsAsync`, not with the app restarted.
- [ ] Check the native Mac app for C# compile and import; it was not tried.
- [ ] Decide: should Delete also act on the indicator selected in the list, not only the open one? Now it says
  "Open an indicator from the list first.".
- [ ] Focus stays on Confirm after a delete is confirmed (agreed earlier, revisit if it sounds wrong).

## Cody to do

- **Look at the chart's two 2.15.0 fixes** (Cody's 2026-11-22 screenshot): the date under the mouse pointer no
  longer sits beside half a date ("Oc"), and Cipher A's symbols over the highest candles are drawn whole below
  the legend. Neither has been seen by Cody.
- **Look at the rest of the dialogs** (2026-11-21 layout pass): Settings > Keyboard, the Levels report, and
  anything at a narrow window.

## To hear, from 2.15.0 to 2.19.0: what is left

Cody, 2026-12-26: "everything by ear has been heard in 2.19". Every listening item from 2.13.1 to 2.19.0 is
heard and verified. What is left is not by ear, plus caveats he was not asked about:

- [ ] **Headline markers, for a sighted helper** (2026-12-19; nothing spoken changed). On a stock chart with
  headlines (or a coin with a Finnhub key), each bar with a headline should have a small triangle under it near
  the bottom of the price pane: filled when a headline on it is important, hollow otherwise. Check it can be
  seen on your usual theme and on a light one, and that Settings, Appearance, "Draw headline markers" turns
  them off and says so.
- [ ] **Day separators** (2026-11-23; drawn only): Settings, Appearance, Draw day separators. On a 1-hour chart
  a dotted line should stand at each midnight on your clock, where the time axis changes date, in every pane;
  on a daily chart, none. Off again, gone.
- [ ] **The 9-13 against TradingView** (it reads right, Cody 2026-11-22): put a community "Sequential" script on
  the same chart and compare where the 9s and 13s land; the 9s should match any of them, the 13s only one using
  the same published recycle. **Q:** should narration as a bar closes say "perfected" too (needs a template word)?
- [ ] **The manual:** read a chapter or two as a newcomer would; say what still assumes too much.
- [ ] **The Plugins tab**: Escape does not cancel a pending trust (only the Cancel button does), and there is no
  log of trust changes beyond the list file itself. Say if you want either.
- [ ] **Forming signals** (off by default; Settings, Narration): the 30m tab, silent in the background after a
  restart until visited, was fixed 2026-12-07 and not heard: after a restart, without visiting the 30m, listen
  for its forming lines, then find them in the Journal (Ctrl+Alt+Shift+J, Speech filter).
- [ ] **Ctrl editing keys in text fields** (2026-12-22): measured in headless Chromium only; try paste,
  select all, undo, word moves in the Custom Scripts panel's Pine source field with Orca or NVDA.
- [ ] **The NEWS list after a restart**: up to 30 seconds of the newest headlines can be lost if the terminal
  crashes rather than closes.

Cody's decision (2026-11-22): **no Website button in the signed-in terminal.**

Open question (Cody's seven notes, 2026-11-22):

- **Phones:** to try Android, a CI job building an APK (not built yet); for iOS, a Mac with Xcode and an Apple
  ID (a free one installs for 7 days; TestFlight needs the paid developer program). Until then, phones use the
  web version.

Open questions kept from the heard items:

- **Headlines Q:** is the importance table right for EDGAR filings (should a Form 4 insider trade be medium for
  a held stock?) and for the wire (plain "declares quarterly dividend" moved from medium to low; is a minute per
  symbol the right cap)? Too many Finnhub stories per event (twelve on one AMD short-seller report on
  2026-11-20)? If so, a per-symbol cap per quarter hour, or Medium and up only. Should a first look at a stock
  also say a filing from the last 15 minutes rather than 5?
- **Unusual moves Q:** the 46-bar median and the 5x line are my choice, not tuned on data.
- **Morning brief:** with market events off it falls back to the important ones (my choice).
- **Chart types Q:** is a brick's direction right in the type slot? Line break reads as "Block".
- **Unchecked by anyone:** the Dot Pad's pulse line (no Dot Pad here; Grade 2 may make an item longer or
  shorter than the 20 cells); slash for the Go bar on a German keyboard (Shift+7); the new keys (`,` `.` `'`)
  with a screen reader on a real browser other than Chromium.

## News desk: what is left

- [ ] **SHELVED (Cody, 2026-11-21: "shelve the headline notification for later"): market events and
  headlines while the browser is closed.** Countdowns, read-outs, watched events and headlines are said
  only while a session is open, and Alt+U does not record a market event released with the browser
  closed. It needs ONE process-wide owner, as `LocalBackgroundMonitor` and `CircuitAlertCoverage` are for
  alerts: with a plain second subscriber, a closed tab's circuit (alive about three minutes) and the
  headless session would both speak it, and the bell would ring twice. Not to be started until Cody
  brings it back.
- [ ] **Measure Finnhub's listing delay** (a story's `datetime` to the moment it is listed) during US
  weekday hours; the 2026-11-20 recorder ran after the close.
- [ ] **Unchecked**: class shares (BRK.B) in EDGAR and Finnhub; foreign listings' (20-F) company names.
  Finnhub is polled per window (each at most 15 a minute of the key's 60).
- [ ] **The stored US release dates end in December 2027** (refreshed 2026-12-19; last CPI 10 Dec,
  jobs 3 Dec, PPI 15 Dec, GDP 22 Dec). The 2027 dates are the BLS and BEA published schedules, because
  FRED listed nothing after 23 December 2026 that day; the agencies sometimes move a date (a shutdown
  did in 2025), and only a FRED key corrects that in the app. Refresh with
  `scripts/build_market_events_seed.py` (inputs in `strategy-lab-data/events-seed-input/`, the 2027
  dates in its `schedule_2027.json`) for the next release after the figures move on, and before 2028
  with the 2028 schedules.
- [ ] **Never run end to end against the live services from the app**: EDGAR's poller (parsers pinned
  by real captures), Finnhub earnings (shapes checked live), FRED (no network where it was built),
  Kalshi (fixtures are real responses).
- [ ] **Earnings**: no countdown for a coming report (Finnhub gives a day and a session, not a minute);
  dividends and splits not built; how soon Finnhub fills in the actuals after a report is not measured.
- [ ] **Token unlocks: blocked.** DefiLlama's unlocks API now wants its paid plan (2026-11-18); needs a
  paid source or Cody's decision.
- [ ] **CryptoPanic**: only if crypto news proves thin (Finnhub's crypto list is Cointelegraph and
  CoinDesk, about 90 stories over two days). If added: the credit goes in the user manual, never in
  speech, and check its terms first.
- [ ] **Companies' own press releases (RSS)**: assessed, not needed now; the releases that move a stock
  are 8-Ks, which EDGAR gives within a minute. Revisit only if Finnhub's listing delay proves long.

## Dialogs in other browsers (2026-11-21)

The dialogs were laid out again on 2026-11-21 (CHANGES). The symbols drawn as text (⚙ ⚠ ✔ ✕) stay: Cody,
"text symbols are ok / already known".

- [ ] **Dialogs in other browsers**: the 2026-11-21 layout pass measured Chromium only. Check Firefox,
  the Windows desktop app's WebView2 and a real phone.

## Asked for, not built yet

- [ ] **Try the Linux Dot Pad driver on a device** (built 2026-11-28, see CHANGES; never tried). When
  the Dot Pad X arrives: stop BRLTTY (`sudo systemctl stop brltty`) or tell it to leave the Dot Pad
  alone, plug the Dot Pad in, start the app in Full mode, open a chart and press F4. If nothing comes,
  `dotpad.log` says which ports were found and why each was refused. Without a device,
  `tools/DotPadSimulator` (no flag) serves a virtual one: start the app with the port it prints in
  `ATT_DOTPAD_PORT`. To find out on the device: does it answer the board-information request, which
  layout it reports, whether keys come on press or release, and whether the strip's text reads right.
  Also: ask Dot Inc for the protocol document and whether the X speaks the same one; move the Windows
  SDK from 3.0.0 to their 3.0.3; grade 2 on the strip (liblouis); Bluetooth; macOS.
- [ ] **Try the Linux Canute 360 driver on a device** (built 2026-11-28, see CHANGES; never tried;
  no one here has a Canute). Same steps as the Dot Pad: stop BRLTTY, plug it in (it should appear as
  `/dev/ttyACM*`), Full mode, F4; `dotpad.log` lines start "Canute:". Without one,
  `tools/DotPadSimulator --device canute` serves a virtual Canute for `ATT_CANUTE_PORT`. To find out on
  a device: does it answer the probe, does a row that is new since a reset really need no wait (BRLTTY
  assumes so and so do we), and are the keys reported as BRLTTY's bit numbers say.
  **For Cody to decide (my provisional choices, built that way):** (1) the keys: Back and Forward pan,
  line keys 1 to 4 are F1 to F4, Refresh redraws everything, Help, Menu and line keys 5 to 9 do nothing;
  (2) line 9 as the text strip (the chart gets lines 1 to 8), or the whole nine lines for the chart and
  no strip; (3) rows go out top first, as BRLTTY sends them, so a strip change waits behind a chart
  redraw (up to about ten seconds); sending line 9 first would keep the value current while the chart
  catches up. APH Monarch: not possible from public sources (BRLTTY has no driver for it).
- [ ] **Show the Settings Braille tab on the local Linux web host.** It is hidden in every browser
  (`SettingsModal.SettingsTabs`, `SettingsRegistry.IsAvailable("s-braille-enabled")`) because a Dot Pad
  could never be on the server's machine; with the Linux driver it can be, in Full mode, so F4 is
  today the only switch there. A UI change: needs the accessibility lead's review. Not started.
- [ ] **Indicator library leftovers** (the six groups shipped in 2.16.0 and are heard). The **Binance futures
  user-data socket** (fills) still opens on `/ws/`: unchecked whether Binance moved it like the klines (needs a
  real key; see CHANGES "Binance futures charts update live again"). Binance futures buy and sell volume runs a
  little short (why unknown). Stocks and forex feeds carry no side. Not built, by Cody's word: Net Volume and
  Woodies CCI (declined 2026-11-23). LuxAlgo's free scripts are CC BY-NC-SA, so we may learn from them but not
  copy them into this repo; ours are written from the published definitions. McGinley is capped where
  TradingView's formula diverges. The smart money overlays are withheld from the strategy builder (the study
  found no information in them).
- [ ] **Other languages** (Cody, 2026-11-26: "what would it take for this to be done correctly?").
  Under discussion. Today everything is English by design (`CultureInvariantScanTests`).
- [ ] **Kill switch** (Cody, 2026-11-20). The dead-man's switch half was built 2026-11-26 for
  Hyperliquid only (Settings > General > Trading; see CHANGES); still to hear and to try once on
  testnet, and no other venue offers one through its API yet. Design to agree with Cody before building:
  1. **Close everything** on one key: cancel every working order and close every position on the
     focused venue (then optionally all venues), after one spoken confirmation that says what it will do
     ("Close 3 positions and cancel 5 orders on MEXC?"), then read back what each venue answered.
  2. **A daily loss limit** you set (an amount or a percent): once the day's realised loss reaches it,
     new entries are refused out loud until the next day; stops, targets and closes still work. Open:
     the day's boundary (local or UTC), whether unrealised loss counts, whether it can be lifted early.
- [ ] **"Add symbol (own pane)"**: a third Compare mode putting any of the 17 analytics sources (FRED,
  Glassnode, DefiLlama, …) in its own pane under a price chart, with a picker from the toolbar's choices.
  To solve: FRED dates a figure by the period it measures, not its release (needs a release delay or
  ALFRED vintages). Untested: whether Compare already accepts an analytics market.
- [ ] **Formula charts** (BTC/ETH, spreads, baskets): a "Formula" source with a builder and a typed form
  (`Bitstamp:"BTC/USD" / Bitstamp:"ETH/USD"`); legs matched by time, last value held when one market is
  closed; high and low approximate; no volume; never tradeable.

- [ ] **Pine phase 11, alerts** (order 11, 9, 10, 8: `docs/PINE_SCRIPT_DESIGN.md`, "The phases"). Part 1,
  `alertcondition`, and part 2, `alert()` calls, are done in tests (2026-12-25, see CHANGES), not heard: hear
  an "Is true" alert fire with its message filled, and an "Any alert() call" alert say a script's message on
  the chart and on a background tab. Unverified: whether TradingView's `{{plot_N}}` counts only `plot()` lines
  (ours does) or every output, and the string values of `alert.freq_*`; compare against TradingView. Left
  from part 2: the app-closed monitor (HeadlessChart / LocalBackgroundMonitor) does not pass `alert()` calls
  on (the dialog says so); two instances of one script on a chart both fire an alert set on it (no instance
  match). `freq_all` is spaced (2026-12-26, local main, not heard): the same message at most once every 10
  seconds per chart, with a count; hear it on a 1-minute chart with a `freq_all` call on a true condition.
  Not done: calls held at the end of a run are never said (no timer).
- [ ] **Pine phase 8, libraries.** Parts 1 (binder and runtime) and 2 (the Pine libraries section, store,
  reload, Strategies check) are done in tests (2026-12-25, see CHANGES), not heard. To hear: add a library on the
  Pine Script tab, Fill in from a script that imports it, replace it and hear the reload count, delete it and hear
  the question; whether an add error's speech and the focus move to the field talk over each other, and the same
  for a library deleted elsewhere while its question is open ("cody/MathLib/1 is no longer in the list.", then
  focus moves to Import path; the lead review asks whether the move cuts the sentence off). Part 3 is done
  (2026-12-25): TradingView's `ta` library version 14 matches TradingView on 27 of 27 plots on BTC 4 hours and AEP
  daily (cases in the gitignored `pine-bank`). Left: the Strategies
  window has no place to add a library (uses the Custom indicators list); every script with any import reloads on
  any library change, not only its importers' (cheap now, revisit if lists grow).
- [ ] **Pine phase 10, drawings and tables.** Parts 1 and 2 are done in tests (2026-12-25, see CHANGES), not heard
  or seen by Cody. To hear: a script that labels its signals (arrowing with it focused, bar close, the detail key),
  Script drawings (Alt+Y) and a script's table (Ctrl+Alt+T); to see: the drawings and the table on the chart. Left:
  no "Table updated" sound or speech when a cell changes, and no guessing of a header row (the dialog's Pine tables
  have none); NICE items from the lead's review (the dialog's style block, the muted header text's contrast, a
  region name heard just before a caption that says nearly the same).
  Not built: `text.format_*` and the `*_set_text_formatting` setters, `tile.*`. Unverified: `label.new`'s default
  text colour (white, not probed); whether filling the same two lines again takes the new colour (ours does); focus
  returning to the chart after Enter in Script drawings; the dialog's last closed bar on a chart with no forming bar.
- [ ] **Pine phase 9, requests.** Built in tests, in parts 0 to 6 (CHANGES), not heard: `request.security` and
  `request.security_lower_tf` on the chart's own symbol (own or higher timeframe, checked against local
  TradingView captures), `ticker.*` ids and Heikin Ashi requests, other symbols (the chart's venue first, then
  any connected venue that lists the symbol; the venue that answered is said), `currency=` and
  `request.currency_rate`, and Check's "reads 2 other symbols, converts to EUR, listed under Other symbols and
  rates". To hear: a script plotting the daily close on a 4h chart, live, crossing midnight UTC; a Heikin Ashi
  strategy asking for `ticker.heikinashi(syminfo.tickerid)`; a script reading the 5-minute closes inside each
  hour on a 1-hour chart (empty while the bars load, then recalculated); on a MEXC BTCUSDT 1-hour chart a
  script plotting `request.security("ETHUSDT", "D", close)` (`na` at first, then values, and the focused chart
  says once "Compare reads ETHUSDT from Binance."; other tabs write it to the Journal); the same script on a
  second tab, switched away before it loads, then back ("Earlier, ... read"); `request.currency_rate("USDT",
  "EUR")` on a MEXC chart says which venue gave the pair; Check on a script that reads ETHUSDT.
  - Unverified: `gaps_on` on live bars; `barstate.*` inside a request (the second runner never has `islast`);
    `currency=` conversion against TradingView's numbers (different sources).
  - Defaults chosen, to confirm with Cody: "connected" is a venue set up to give bars (so keyless public crypto
    venues count); a prefix that names a connected venue (`COINBASE:`, `BINANCE:`) goes to that venue, as
    premium scripts compare two venues; USD and USDT are different currencies; `.P` looks in futures.
  - Known: live, a week or month ending before a market holiday is only closed when the next starts (no
    holiday calendar); the app passes no session or exchange time zone (`PineIndicatorProvider.BuildOptions`),
    so on an intraday stock chart `240` bars count from midnight UTC, not the 09:30 open, and a `D`, `W` or `M`
    bar's `time` is midnight UTC (daily charts are right); a request in a function that has never run starts
    when it first runs (TradingView's start is not checked); one 5,000-bar fetch, so a long chart's early bars
    get `na`; lower bars on a Heikin Ashi chart are plain candles; a found venue is kept for the session; a
    stock's bars are matched in UTC; a symbol chosen by an input is listed as the input's default only; a
    chart starting part way through a day is checked only on a capture with its first hours dropped.
  - Strategies and backtests are not given the venue's bars: their daily requests start at the chart, they have
    no lower bars (they stop with a sentence), and they stop on another symbol.
  - A background tab's reads are forgotten once the sentence is sent, not once it is heard (speech gives no
    word back), so switching away before it plays loses it; the accessibility lead asked for "once heard". No
    readout or key to hear them again.
  - Not built: Renko, Kagi, Line Break and Point and Figure requests, `calc_bars_count`.
- [ ] **Pine Script import** (Cody, 2026-12-20: "fully and properly", by copy and paste from TradingView). Plan:
  `docs/PINE_SCRIPT_DESIGN.md` (a Pine interpreter in Core, TradingView's bar-by-bar and rollback model, each
  script a first-class indicator, TradingView's own values as the test, unsupported things refused by name).
  Phases 0 to 7 and the strategy, library, request, drawing, alert and statistics work above are built (CHANGES;
  coverage in `docs/PINE_COVERAGE.md`); Cody cannot use TradingView with a screen reader, so Claude captures
  TradingView's values from the chart's memory on a spare free account (captured cases stay local, gitignored).
  Left, by phase:
  - Parser (phase 1): `b = (` at a line end before a new statement loses that statement; pynescript's 2
    timeouts not compared; a column-0 named argument inside parentheses not confirmed on TradingView.
  - Binder (phase 2): `simple` on a user-type parameter is not rejected (TradingView says "use series"); v5
    duplicate-argument warnings not reported; the binder misses two compile errors TradingView gives (a
    literal `== na`, a literal division by zero).
  - Runtime and library (phases 3 and 4): `color.from_gradient` values a third of the way along are one lower on
    TradingView (rounding not found); `ta.lowest` not captured on its own; non-symmetric `matrix.eigenvalues`
    and `eigenvectors` not captured; US stock early closes only from the captured dates (2019, 2021 onward), not
    an exchange calendar; unscheduled closures in `time("W")` and `time("M")`; `array.slice` copies rather than
    views; `matrix.sort` ignores object fields; removing from a map rebuilds its index (slow for large maps);
    unconfirmed choices (error wording and codes, the step budget's unit, wall-clock time budgets, 1 and 1.0 as
    one map key, `map.keys` and `map.values` returning new arrays) are listed in the plan's results.
  - Drawing the output (phase 5): fill `na` bands leave gaps; `force_overlay` not mapped (marker top and bottom
    sit at the pane edges); a full recalculation re-runs a stopped script (budget stops may pass the second
    time; decision 7 says stopped scripts stay stopped); only the first price-pane `barcolor` is drawn
    (TradingView's rule for several or sub-pane `barcolor` calls not captured); live ticks copy whole arrays.
  - Phase 0: the three PineTS-miss cases (MFI, ADX, Supertrend's first bars) are not captured yet; real
    community scripts; a second US stock with early closes; confirm the `ta.cci` zero-deviation rule; PineTS's
    live-update path not tried.
- [ ] **Custom C# scripts may compute nothing after a restart** (inferred 2026-12-20, not seen at
  runtime): the only caller of `CompileIndicatorAsync` is the script panel's Compile button
  (`CustomScriptsModal.razor:372`), and nothing compiles enabled scripts at startup, so a saved custom
  series probably stays empty until the user compiles again. Demonstrate first, then fix (compile
  enabled scripts at load, or say on the chart that the script must be compiled).
- [ ] **Other drawings in other panes**: only text labels and horizontal lines can leave the price pane.
- [ ] **Indicator templates**: an "add to this chart" mode (today they only replace); volume is not
  included.
- [ ] **Profiles**: the buying/selling split is by bar direction; true delta needs lower-timeframe or
  tick data.
- Not picked for now (Cody, 2026-11-18): several charts on one screen with a linked crosshair;
  extended-hours sessions. Declined (2026-11-20): a "Restore from yesterday" button (the daily copies
  exist; going back is a hand copy). Deferred (2026-10-22, again 2026-11-16): Heatmap and Profile
  Ctrl+Left/Right stops.

## Trading not yet tried on a practice or real account

Cody, 2026-11-16: "I'll get to this as I can." **Cody 2026-11-28: "I've tested the paper account with
gemini and alpaca too"**, meaning orders through Gemini's sandbox and Alpaca's paper account (his
answer when asked). Which orders he placed (market, limit, bracket, stop) is not recorded; the items
below still stand until he names them. Every item below is proven only against fixtures copied
from each venue's public answers or docs. The README and WHATSNEW say so. The full lists of unverified
shapes are in the archive (the 2026-11-21 block at its end).

- [ ] **Kalshi perpetual futures** (2026-11-14): Cody to make a demo account first. Unverified: the
  margin orders, positions, risk, balance and fills shapes; exit-trigger brackets (fire on the mark as an
  immediate limit, so a fast market can leave part unfilled). Daily candles close at midnight New York.
  No websocket (polled). Trailing stops not built.
- [ ] **Coinbase US futures** (2026-11-14): Cody is applying. Unverified: `base_size` in contracts, the
  `cfm/*` shapes. Not built: Coinbase's attached bracket, the liquidation line, funding. MEXC futures
  positions carry no `ContractSize`, so their percent move is off.
- [ ] **Kraken** (2026-11-10, spot BTC, TAO and KAS planned): on the desktop with a live key, check the
  Balances tab (USD under Free, Locked after a resting limit), a 100 KAS order refused ("smallest KAS/USD
  order is 170 KAS"), the KAS leverage hint ("2 or 3"). Unverified: BalanceEx, `.HOLD`, the margin
  close, the account's margin permission and rate tier, Futures leverage preferences. Kraken Futures
  could attach real legs instead of refusing (needs a funded account); it gives no liquidation price.
  **Cody's paper take-profit edit error (2026-11-10)** did not reproduce on 2026-11-13; if it happens
  again, the exact words and the position are needed.
- [ ] **Gemini, Binance, Coinbase, Bitstamp, MEXC, Hyperliquid** (2026-11-10): Cody to try a tiny order
  under a minimum (refused in words before anything is sent), 1x after a higher leverage, leverage above
  a market's maximum (refused, named). ~~Gemini's limit_only/post_only markets refuse every order~~
  **DONE 2026-11-26** (Cody: let limits through): a limit order goes out on limit_only; a market or
  stop-limit is refused in words. post_only takes a limit with Post-only ticked (sent maker-or-cancel,
  as Kraken and Coinbase also require). Not tried on a live Gemini market in either mode. Binance: a different leverage from an open position is refused:
  keep, or change the position's after asking? MEXC futures placement has been "under maintenance" in
  its docs since 2022. Not checked: a market order's minimum value on Coinbase, MEXC spot and Binance
  futures (no price to hand).
- [ ] **Several tabs and venues, on PAPER** (2026-11-05): move a stop with a take profit set (silent,
  target kept); arm a quick trade, switch tabs, Ctrl+Enter (says where it was armed, places nothing);
  BTCUSDT on Kraken and Bitstamp, buy on one then the other: **since 2026-11-26 the second ADDS to
  the first** at the first venue's price and the fill says "Added to your paper BTCUSDT trade on
  Kraken..." (Cody 11-26: "make it consistent across the board"; one paper balance whatever the
  venue, `PaperAccountHub`). A venue's own practice account (Gemini sandbox, Hyperliquid testnet) is a
  Paper environment on that venue's profile and is separate.
- [ ] **Hyperliquid** (2026-11-04, no order ever sent): Cody to make a testnet agent wallet, add a Paper
  profile, place a small limit, cancel it, place a bracket; then I record real replies for the fixtures.
  **Cody 2026-11-26: build it fully for users outside the US**, though he cannot trade it himself. The
  remaining work is in `docs/HYPERLIQUID_PROVIDER.md` (Follow-ups, Unverified); a tester outside the US
  is needed for anything past the testnet. **Done 2026-11-26:** unified-account balances (margin was
  counted twice), the pushed order stream (`orderUpdates` + `userFills`, tested live read-only on a
  public account), recorded account fixtures, Hyperliquid's own funding in the Funding Rate
  indicator on its charts + the cross-series cache refreshing (it fetched once per session).
  Builders' markets (HIP-3, 178 listed: shares, metals, indices) chart, stream and show funding.
  Go bar `FUND`: funding, open interest, mark against oracle and volume now (not heard).
  Orders and modifies expire 60 s after signing (`expiresAfter`; the exchange's expired wording
  is not recorded).
  Builders' markets trade (number checked against `perpDexs`, per-builder positions, orders and
  margin rows, empty-margin refusal on classic accounts); no real order sent.
  TWAP orders (ticket Type, open-orders row with progress, cancel, start/end heard; paper refuses);
  no real TWAP sent, a live `userTwapHistory` frame not seen, slice fills not in the fills list.
  Vaults and subaccounts (the profile's third field): an agent signing for one not tried live;
  the order stream's account not reached by a test.
  **Not built:** open-interest HISTORY from Hyperliquid (none published, so
  the Open Interest and Crowding indicators on its charts still read Binance's).
  **Still to see:** a triggered stop or target filling
  through the stream ("stop hit" needs the order type from `orderStatus` on that id).
- [ ] **Position P&L since you left** has not been read against a live venue; no currency is named.

## Known limits and smaller open items

- **Dropped background new-bar announcements (Cody, 2026-12-02), UNVERIFIED, parked on his word**
  ("I wouldn't worry about this right now"). With the browser open he heard the 30m and 4h closes
  but thinks the 1h one was missing. Not demonstrated: no speech journal exists to check. Suspects
  from the code: an interrupting utterance (an alert on the Event channel, or an arrow key after the
  4 s MaxProtectedSpeech) runs `spd-say -S` and cuts the queued Orca sentence with no replay; an
  exception computing a tab's ladder drops its whole sentence (logged only); tabs past
  MaxLiveBackgroundFeeds = 8 are never announced; a feed-restart GapFill is ignored by the
  announcer. First step when taken up: a speech journal file, then catch one.

- [ ] **Left from accessibility review rounds 3 and 4** (the eleven fixes are done; see CHANGES
  2026-11-27). Not confirmed, check before fixing: Up and Down in the Go bar may move the text
  caret as well as the suggestion (test in a real browser); Help's section headings are inside
  `<summary>`, where NVDA's H and 3 may not reach them. (The Settings em dashes and the context
  menus' spoken names were fixed 2026-12-19.)
  A timeframe quick pick shows as pressed for the timeframe selected in the toolbar, which may
  not be loaded yet (second review; left, it matches the lists). None of the eleven fixes, nor
  the five from the second review, has been heard in a real browser.
- [ ] **Accessibility review, rounds 1 and 2: what is left.** Left from round 2 on purpose (Cody agreed fixes 1 to 5 only): speaking "Minutes and
  Randomize fields added" when TWAP is picked, and a fieldset around the two dead-man's switch
  fields. Not checked in a real browser: that the seconds field shows the corrected number after
  an out-of-range entry (bUnit cannot show it; the fix renders the raw entry once first).
  Also left: in the API keys dialog a Save that fails twice with the same message may not be
  re-read (the role=alert text did not change); true of every error there, not only the vault's.

- [ ] **Intermittent: `ReconnectingWebSocketBehaviourTests.A_ping_that_gets_through_resets_the_count`**
  timed out at 20 s in CI on 2026-11-26 (1 of the last 12 failed runs; 15/15 locally). The heartbeat
  loop counts only while the socket is Open, so a socket that drops and is slow to reconnect on a
  loaded runner would never reach the third failure. Not diagnosed; fix if it recurs.
- [ ] **Other tests may be date bombs.** Five change-log tests broke on 2026-11-25 because they stamped
  entries at a fixed date while the store pruned by the real clock (fixed 2026-11-26). A sweep would
  run the suite with the clock set a month or a year ahead (`faketime`, not installed here) and give
  every test that changes a fixed clock.
- Volume bars stay coloured by the market's own candle on Heikin-Ashi charts (Cody 2026-11-26: "if no
  other platform does it, don't implement it"). The order book is now fetched only with a heatmap on
  (2ccfc65a).
- [ ] **Raise `ShippedRuntimeVersion` before each release** to the newest 10.0.x patch
  (RELEASING.md says how). The release job warns when it is behind.
- [ ] **Unsigned Windows setup and exe** (SmartScreen warns; signing needs a certificate). An upgrade
  empties `app\` (a Strategies drop-in put there by hand would go; the documented place is under
  `%LocalAppData%`).
- [ ] **Packaging never run**: `packaging/webhost/package.ps1` (no pwsh here), the WebHost launcher's
  message box, the macOS `Accessible Trader.command`.
- [ ] **CI flakes**: c0b44e9e needed three attempts (a WebSocket heartbeat test, then three bUnit waits,
  different each time); `TabKeepsItsMarketTests.A_stock_tab_on_a_provider_that_also_serves_crypto_stays_on_stock`
  failed once locally (2026-11-04). Watch for a repeat; force the one that recurs.
  - **Fixed 2026-12-25, the typing-pause tests**: `A_search_count_is_not_said_after_the_dialog_closes` (red 2026-12-19
    and twice on 2026-12-25) and `The_Settings_search_says_its_count_once_typing_pauses_politely` (red once in the
    2026-12-25 full run) now run on a clock the test moves, as does `The_box_preview_is_said_once_typing_pauses`.
    The one race they still do not cover: a keystroke that lands after the pause ended but before the read reached
    the renderer (`PausedTypingReader`'s token check; deleting it leaves them green).
  - **Local, 2026-12-25, 12 runs of the Pine and Blazor filters (about 3,000 tests) back to back, 6 red**:
    `PineRuntimePerformanceTests.HistoryOfTwentyThousandBars...` 3 times (median 1,520 to 1,917 ms against a 1,500 ms
    budget; 160 to 280 ms alone; main measured up to 1,490 ms under the same load), the search-count test above once
    more (fixed since), and bUnit `UnknownEventHandlerIdException` once each in
    `StrategiesWindowRound3Tests.The_export_box_goes_away_when_another_strategy_is_chosen` and
    `TradingDashboardMoneyTests.AStaleStopLossIsNamed` (an element found before a re-render, then clicked);
    `PineInputListTests.Reset_after_refused_custom_timeframe_text_leaves_nothing_behind` once in a separate run
    (message not captured). Fix the two stale-handler tests by finding the element again after each render, and
    run the performance test alone (or raise its budget) if CI ever trips it.
  - **Local, 2026-12-25, once**: `PineStrategyBitstampRegressionTests...(name: "02-pyramiding")` failed in a Pine
    filter run while a sabotage run loaded the machine (message not captured); the test has no time limit and
    nothing on its path is shared between tests that we found, and four reruns of the same filter were green.
  - **Local, 2026-12-25, once**: `PineGoBarAndNotRunningTests.PINE_event_on_an_open_panel_switches_to_Pine_tab_and_focuses_source_not_title`
    failed in a Debug Pine filter run (message not captured; the change in that commit was runtime-only), then
    passed alone three times. Watch for a repeat.
    Unverified; capture the message if it recurs.
  - **Local, 2026-12-25, once**: `PineBinderPerformanceTests.TwoThousandLineScriptParsesAndBindsUnderHalfASecond`
    took 847 ms in a Release Pine filter run (whole Pine filter at once, machine busy), then passed alone. A
    timing budget under load; raise it or run it alone if it recurs.
  - **It recurred on CI** (4def4063, xunit run 46170939862 attempt 1, 2026-11-28: `Assert.Contains`
    looked for "DIA" in ["AAVE/USD", "BTC/USD"], so the stock tab got the crypto list), with two
    `SettledEventDispatchTests.A_trigger_fired_while_the_renderer_is_busy_has_run_its_handler_when_it_returns`
    cases (KeyDown, Input) timing out at 10 s ("never reached the dispatcher"). The commit changed one
    line of the Windows README.txt. Force the tab one next: it has now failed twice.
  - **`DataOrchestratorResilienceTests.A_tripped_provider_fails_fast_and_leaves_every_other_provider_alone`
    is timing-bound, and failed once** (a6f6d4bf, xunit attempt 1, 2026-11-21: line 117, expected 10
    calls, got 11; the test took 23 s, not its usual 7). The breaker stays open 5 s; a runner stalled
    past that between tripping it and the `"polygon"` check lets the half-open trial call through, which
    is the breaker working. Fix: give `DataOrchestrator` a `TimeProvider` (or the break length) so the
    test holds the clock still. Attempt 2 was 12,770 of 12,770.
- [ ] **Cipher C** (later, Cody: yes): read the check-box marks as events in the strategy catalog. Limits:
  4-hour daily and yearly readings off; 1-hour and shorter charts unmeasured; weekly charts match the
  original's weekly lows less well than daily (.516 vs .658 F1).
- [ ] **Cipher B**: the pane's floor is
  −103, so Trigger 2 below −53 clips the bar; a Different Timeframe shorter than the chart falls back to
  the chart; 4-hour and daily buckets on stocks are UTC-aligned.
- [ ] **Heikin-Ashi**: custom compiled indicators on HA candles not tried in the app; a background tab's
  candle type is read when its monitor starts; compiled and plugin strategies ignore "Signals from
  Heikin-Ashi candles".
- [ ] **Drawings**: an alert on a drawn level stays at its price if the drawing moves; sloped lines are
  not offered as alert lines; a drawing anchored before the reachable history is drawn wrong.
- [ ] **Smaller limits, mine**: 7h buckets count from 1970 (check TradingView); a 7h chart from Bitstamp's
  1h loads about 142 bars; no key speaks the trade status bar's trades; no percent on the market Close
  position button; "Size in" not remembered; profiles left out of playback; the heatmap's sound unheard;
  the hidden window's bar-close notification has no ladder; with two browser windows the browser-closed
  monitor watches the one that saved last; Bitstamp's new-bar open is provisional for its first seconds;
  Cipher A pivots on sessions crossing midnight UTC and on weekly charts unchecked; the browser-closed
  monitor's memory of a left-out part has no test of its own.
- [ ] **Cody's 2026-10-22 design point**: nothing out of reach (every drawn thing named at least in the
  series summary or Alt+Shift+D).

## From the 2026-09-25 to 2026-10-01 test and mutation passes (status unclear, check)

**Audit tail pass, 2026-11-21** (Cody: "hit that tail of audit items if you can"): the indicator,
accessibility and workspace items checked against the code. Nine fixed with sabotage-proven tests,
one guard added untested, three found already fixed and moved to the archive; three marked "still
present". The rest of this tail (strategy engine, market data, SDK, audio, StrategyLab, the research
questions) was not re-checked in that pass.

The 81st pass (archive 2090) ended with these. Later passes (A2q merged 2026-10-01 with 44 of 44
survivors closed) may have settled some. Decisions for Cody:

- [ ] Where should Page Up/Down land on the candles? The engine says component 0 (upper wick), the reducer's
  default is the body, and the tests pin component 0.
- [ ] A signal that printed while F2 was on is heard after unmuting. Is that wanted?
- [ ] A same-chart reload that returns more history is treated as history loaded in front. OK?
- [ ] The survey's section 4 item 8 design questions (`scratchpad/a2q_SURVEY.md`) are still open.
- [ ] Should any Interface/Event/OrderEvent classification in the 2026-10-01 F2 entry in CHANGES move?
- [ ] The Tab-trap flake now has a message ("AIAnalystModal reports 2 focusable controls but Tab only ever
  reached 1"). Root-cause it.
- [ ] Unverified: Dot Pad shows values below 0.001 as "0" (read only); `dotpad.log` growth; the Dot Pad fixes on
  hardware; all new wording by ear.
- [ ] Not yet mutated: StrategyLab (25,804 lines); `ModalBrowserContractTests` Tab/Shift+Tab (not reproduced in
  eight loaded runs); `SettingsModalTests.SettingsModal_OpenedOnATab...` (one co-failure, no message kept);
  `ValueDeviationTests.BarsBeforeTheWindowFills_HaveNoReading` looks vacuous (flat fixture); a bUnit upgrade
  may break `SettledEventDispatch`'s reflection route (its guard names it); the browser probes rewrite
  `scratchpad/` files on every run.

## Still open from earlier audits

Every line below was an unchecked `[ ]` item in the old TODO, quoted by its first line, in the order it
appears there, under the section it was filed in. The group names are the old section titles. Items from the
2026-10-18 to 2026-10-21 passes are recent; everything from "The work A2b creates" down was filed in
2026-08 or earlier and is **(status unclear, check)**: many have been fixed since, and the archive holds the
full finding with file and line references. Open the archive line before starting one.

Not lifted, because they are superseded or answered: the questions for Cody in the 2026-10-17 blocks about
Cipher B, Cipher A, Cipher SR, the old DBSI-style indicator, Spider Lines and formations (all of those
indicators were rebuilt as Market Cipher copies on 2026-10-23 and 2026-10-31, Spider Lines were removed, and
the 2026-10-17 answers are recorded as DONE in CHANGES); every NEXT list in the START HERE blocks from
2026-09-03 to 2026-09-24 (each repeated the one before it; the work was done, or is carried in the items
above or below); and all `[x]` items, finished audit write-ups and phase plans.

### 2026-10-21 — the hand-drawn trend line study, and text label placement fixed; ...
- [ ] Cody to look at text labels in the app: one on the newest bar, two on one bar, a long one. (archive 1459)
- [ ] A label's text in a script no installed font covers (Japanese on this machine) still shows (archive 1461)
- [ ] Not checked: whether a label's colour set in Properties changes anything visible (the plate (archive 1463)
- [ ] The trend line rule. One dated case separates the candidate rules: the Dow's 23 Jul 2026 (archive 1465)
- [ ] The trend line is NOT part of CF as far as can be told: CF is hidden on every frame with a (archive 1480)
- [ ] Cody to open `strategy-lab-data/trendlines/Camel cycles trend lines.json`: a copy of his (archive 1483)

### 2026-10-21 — Cipher C rebuilt as cycle lows after CF's Cycle Trading Indicator; ...
- [ ] Cody to hear it with Orca: a daily Bitcoin and an SPX chart, a weekly chart (no "daily cycle (archive 1496)
- [ ] Merge (both branches), push (the full suite runs there), restart the server: Cody's go-ahead. (archive 1498)
- [ ] CF's future cycle low range (FCLR) boxes to the right of the last bar: the chart has no future (archive 1499)
- [ ] Confluence that upgrades LOW → MID → HIGH over the bars after a low, as CF's demo shows. Ours is (archive 1501)
- [ ] A yearly cycle low has never been seen on CF's screens; ours is unchecked against it. Same for (archive 1504)
- [ ] Still estimated: NDQ, DJI, DXY, SILVER, USOIL, GDXJ, SILJ. Twelve more videos searched (archive 1517)
- [ ] "Days since Last DCL : N" is bars from the low to the last bar (Bitcoin: 46 on 7 Aug 2025 = (archive 1520)
- [ ] More of CF's look, not built: (archive 1527)
- [ ] The cancelled low's green box around the original stack (ours is a red cross on the cancelling bar). (archive 1532)
- [ ] CF puts the check under the low's own stack once confirmed; ours sits above the confirming bar. (archive 1533)
- [ ] CF's LOW / MID / HIGH text on the pending label; ours is spoken only (the tag itself is the original's since 2026-10-27). (archive 1534)
- [ ] Re-test the retired Pulse Reversal Long on `CIPHER_C.DCL Confirmed` before reviving it. (archive 1544)
- [ ] Drawing the window tint as CF's band is: only the past part is drawn. (archive 1545)

### 2026-10-21 — the Camel cycles workspace broke on load: five defects FIXED on branch ...
- [ ] Not pushed, not deployed, and Cody's running server is still on the old build. Merge, push (archive 1552)
- [ ] The GLD 1d tab's "400 (Bad Request)": the reason is unknown because the body was never read. (archive 1554)
- [ ] One Bitstamp "400 BadRequest" for BTCUSDT from the MarketFeedHub live subscription. Every (archive 1556)
- [ ] The session file already saved the DIA tab as Crypto Alpaca AAVE/USD, and dropped the Loukas (archive 1558)
- [ ] The Alpaca live stream: the log showed 409 "insufficient subscription" (the plan is IEX only) (archive 1561)
- [ ] The DIA 1d tab "freezes" and Orca crashed on it (Cody, 2026-10-21). Not explained: DIA's (archive 1568)
- [ ] `LocalBackgroundMonitor.FetchAsync` (WebHost alert poll) asks the provider for the watch's (archive 1593)
- [ ] Untested live on stocks: no stock request with the new `start`/`sort=desc` has been sent with (archive 1601)
- [ ] Re-score the dated calls in `Corpus/rules/*.md` against prices (Camel Finance's 358 first, (archive 1620)
- [ ] Fold the 35 later educator transcripts (Trader Geo's 93-minute tutorial among them) and the (archive 1625)

### 2026-10-18 — setup grader round 3, Market Cipher with Cipher SR location: DONE, No ...
- [ ] Questions for Cody (nothing applied): (archive 1633)
- [ ] Not pushed: the branch is committed locally. The full suite runs on GitHub Actions at the push. (archive 1644)

### 2026-10-18 — the cycle school: stage 2 DONE, results in ...
- [ ] Decide (Cody): fix the old `cftc-cot` downloader to choose contracts by code and stamp (archive 1654)
- [ ] Unverified: the CFTC release dates before 2026 are a holiday rule plus the CFTC's (archive 1658)
- [ ] If the design is ever revised (a new pre-registration): drop the "low due" rule (B5 found it (archive 1661)

### 2026-10-18 — the cycle school: stage 1 DONE (method, design, pre-registration); see ...
- [ ] Stage 2: build and run the 56 pre-registered tests exactly as written, results into a new (archive 1674)
- [ ] Before using COT in the score: confirm which CFTC report each `xs_cftc_*` file came from. The (archive 1676)
- [ ] Questions for Cody (nothing applied): the "90+ metrics" claim for the CF indicator is in (archive 1679)

### 2026-10-18 — macro, Fed, liquidity and sentiment data: FETCHED, point in time; see ...
- [ ] Decide on Cboe put/call after 2019-10-04. It exists only as one HTML page per day, about (archive 1700)
- [ ] Decide on NFCI as-known-then values. ALFRED returned HTTP 504 on the initial-release file. (archive 1702)
- [ ] Optional: a loader that registers the macro CSVs in the cross-series cache, so indicators can (archive 1704)

### 2026-10-18 — Cody's BTCUSDT 1D screenshot: axis tags and empty status-line plots DONE; ...
- [ ] General tag drift rule (recommendation, Cody's call). `StackScaleLabels` has no limit on (archive 1715)
- [ ] Ctrl+Up/Down still stops on a plot with no value on this chart (Cipher SR's Range/VWAP on a (archive 1723)

### 2026-10-18 — setup grader round 2, Market Cipher school: DONE, No edge; see CHANGES ...
- [ ] Question for Cody (nothing applied): in equities, the first bearish divergence exit beat (archive 1734)
- [ ] Not pushed: the branch is committed locally. The full suite runs on GitHub Actions at the push. (archive 1737)

### 2026-10-18 — setup grader for the Cipher B Buy dot: DONE, No edge; see CHANGES and ...
- [ ] The equities side results (non-vetoed dots +0.115R over a random bar in the same context; (archive 1742)
- [ ] If the grading idea is to be tried again, it needs a new dated pre-registration (the old one (archive 1746)

### 2026-10-18 — three lab defects verified and fixed: R after a stop move, HTF ...
- [ ] Re-record every engine R figure on a two-rung ladder with breakeven or trail. R is now one (archive 1752)
- [ ] Re-run the COT battery cells (`battery` v5a-v5h, BTC CFTC_COT) and `cipher-a-battery`'s COT gate (archive 1763)
- [ ] Optional: re-download the COT snapshots with the fixed `cftc-cot` so the files themselves carry (archive 1765)
- [ ] `docs/archive/SETUP_GRADER_PREREG.md` section 2.2 still lists the HTF and R caveats; it is a frozen (archive 1767)

### 2026-10-17 night — Cipher strategy re-run on the new Cipher A/B/SR: DONE; see CHANGES ...
- [ ] Delete `CIPHER_A.Buy Signal` and `CIPHER_SR.Support` from bare-bull-pulse, faber-pulse and (archive 1776)
- [ ] The 1h Cipher SR proximity result (old Cipher B +0.308R p 0.006, new +0.164R p 0.069, KAS and (archive 1782)
- [ ] CatalogueProvenance's rolling-window figures were all computed before the 2026-08-24 (archive 1784)
- [ ] The battery's cells that need retired leaves inside an AND (v23+A, v23+SR, v23+ASR, v23+ALL, (archive 1787)
- [ ] ML confidence model: retrain on the new Cipher B export when lightgbm/scikit-learn are (archive 1790)

### The work A2b creates (status unclear, check)
- [ ] Re-check what else parked behind `ShowModalAsync`. Until 2026-08-28 every line a concrete (archive 10537)

### The work A3 creates (status unclear, check)
- [ ] (F4) Read the timeout in (archive 11123)
- [ ] Teach the harness to seed a chart and credentials, which unlocks the seven unswept dialogs (archive 11126)
- [ ] Sweep controls behind `<details>` expanders and populated lists, not just the initial render (archive 11129)

### Trading dashboard decoupling (roadmap adopted 2026-08-23) (status unclear, check)
- [ ] Spec Appendix B follow-ups (separate from the decoupling): duplicate protective legs (archive 11717)

### Hosted deployment — notes back from the server (2026-08-24) (status unclear, check)
- [ ] `AudioEngine.RingBuffer<T>.Enqueue` is single-producer and now has FOUR producers (note §5b). (archive 11820)
- [ ] Run the integration suite a second time under a non-empty `PathBase` (note §3). Re-checked (archive 11955)

### Money path, batch two — follow-ups filed 2026-08-24 (status unclear, check)
- [ ] A withdrawal still shares its provider instance with the order path for the length of one (archive 12255)
- [ ] No guard stops the next `WaitForAssertion` over non-render state. bUnit re-evaluates (archive 12262)
- [ ] The shared paper account still holds its creating tab's scoped `IDataService`. (archive 12273)
- [ ] API-key secrets are stored under the nickname alone, so one nickname across two providers (archive 12279)
- [ ] A failed secure-storage read makes every credential silently absent (archive 12286)
- [ ] Follow-up from the money-path batch: the quick-trade sizing seam cannot see the instrument. (archive 12299)

### Health audit — strategy engine and backtest↔live parity (grade D+) (status unclear, check)
- [ ] Two deliberate live-vs-replay divergences left open by the 2026-08-25 parity work, both in (archive 12470)
- [ ] An account selector for Schwab. Carved out of the multi-account finding closed (archive 12591)
- [ ] `StrategyEngine.AddStrategy:255`, `PauseStrategy:280-282` and `SetExecutionMode:287-289` (archive 12690)
- [ ] `StrategyEngine._pendingSignals` is written and never read — Suggestion mode has no confirmation (archive 12697)
- [ ] The announced entry price and R:R are never the ones the backtest fills at. (archive 12704)
- [ ] (amends TODO:2084/2092) Add two more copies to the hand-rolled-ATR census: (archive 12759)

### Health audit — alerts and notification delivery (grade D) (status unclear, check)
- [ ] `AlertOrchestrator` is scoped per circuit in WebHost, so two browser tabs silently delete each (archive 12978)
- [ ] The VAPID private key is written in plaintext with default permissions and the VAPID subject is (archive 12992)
- [ ] Nothing checks bar freshness, so a stale feed reads as a live market — (archive 13005)
- [ ] Two load-bearing comments describe behaviour the code does not have. (archive 13011)
- [ ] (amends TODO:1281) That entry says "Adding or deleting an alert produces no feedback and (archive 13019)

### Health audit — market-data flow (grade C+) (status unclear, check)
- [ ] Opt the providers into the cancellable fetch, one at a time. Carved out of the (archive 13152)
- [ ] `DataOrchestrationService` issues a live order-book network request on every single data update, (archive 13168)
- [ ] The provider-timeframe verification only catches data that is too FINE, never too COARSE (archive 13178)
- [ ] The tab-switch handler assigns the composite market string to the SUB-TYPE field (archive 13188)
- [ ] `MarketFeedHub.TryStartFeedLiveAsync` reports `Started` when it lost the race and threw its (archive 13217)
- [ ] `ChartFeed`'s cap-trimming loops reallocate the entire backing array once per bar (archive 13226)
- [ ] Two `CancellationTokenSource`s are replaced without being disposed, once per tick and once per (archive 13234)
- [ ] `DataService`'s constructor takes an `IPluginLoaderService` it drops on the floor and stores an (archive 13240)

### Health audit — SDK and the 16 market-data / trading provider plugins (grade B-) (status unclear, check)
- [ ] The SDK is not dependency-free, contradicting `docs/CODEBASE_KNOWLEDGE_BASE.md:30`. (archive 13546)

### Health audit — analytics / alternative-data plugins (grade C) (status unclear, check)
- [ ] (amends TODO:5825-5834) `ProviderFetchOhlcvTests.cs` gives the analytics plugins one (archive 14187)

### Health audit — indicators (grade C+) (status unclear, check)
- [ ] A parameter can silently flip a component from causal to look-ahead, and the declaration cannot (archive 14400)
- [ ] `CipherSProvider.cs:193-213` sorts a freshly allocated copy of the whole rolling window on every (archive 14431)
- [ ] `IndicatorService.cs:151-201` and `IndicatorEngine.cs:46-51` call `provider.GetIndicators()` on (archive 14438)
- [ ] `AccessibleTrader.Sdk/Indicators/IndicatorMath.cs` has no unit test. It is the shared library — (archive 14469)
- [ ] The causality guard has two remaining structural blind spots its own doc does not name: (archive 14482)
- [ ] Comments that are actively wrong and load-bearing. `RegimeProvider.cs:106-107` — "seeded with (archive 14491) 2026-11-21: the Regime, Value Deviation and Hurst comments corrected (dba9c00a); `IndicatorCausalityTests`' blind-spot list is still stale.
- [ ] `IndicatorStateMapper.cs:28-30` maps provider output to components by substring in both (archive 14505)
- [ ] (amends TODO:2084) `CipherCProvider.cs:819-831` re-implements Hull MA next to (archive 14525)

### Health audit — accessibility layer (grade B-) (status unclear, check)
- [ ] A chart load failure still cannot say WHY. Filed out of the 2026-08-27 MEDIUM batch, which (archive 14858)
- [ ] Sub-pane navigation names no pane on the first feedback event of a session. Filed out of (archive 14865)
- [ ] Five price/size formatters coexist in the speech layer. `SpeechPriceFormatter.FormatPrice` (archive 14873)
- [ ] (amends TODO:960-968) Those citations have drifted ~17 lines since the 2026-08-23 edits: the (archive 14885)
- [ ] The speech-layer components that still have no tests. Carved out of the (archive 14918)
- [ ] The candle-summary tests assert only the *bullish* prefix (archive 14928)

### Health audit — workspace state, settings, persistence (grade C+) (status unclear, check)
- [ ] `ImportVisualProfile`/`ImportAudioProfile` mutate live state objects without dispatching — (archive 15105)
- [ ] `SettingsManager`'s `JObject` is mutated from multiple threads with no lock — (archive 15122)
- [ ] `WorkspaceConfiguration` has no schema version, and an indicator that no longer exists is restored (archive 15132)
- [ ] `CaptureConfig` mutates the live series during a save — `WorkspaceLibraryService.cs:205-209`. (archive 15144)
- [ ] `AtomicFile` never fsyncs the parent directory and never cleans stale temps — (archive 15170)
- [ ] `AppDbContext` declares an index identical to its primary key, and its fallback path ignores the (archive 15178)
- [ ] `MarketFeeds.GetBarsAsync` drops its `CancellationToken` at the fetch — (archive 15185)
- [ ] Indicator parameters round-trip through the ambient culture and are re-parsed as invariant — (archive 15190)
- [ ] (amends TODO:4495-4497) "`WorkspaceStore` immutable snapshots. Replace direct property mutation (archive 15201)

### Health audit — audio engine and sonification (grade C+) (status unclear, check)
- [ ] A self-terminating voice is deactivated with no release fade, and the note envelope's (archive 15271)
- [ ] The engine's `DataIndex` → `PointReached` plumbing is dead, and per-frame work in the render loop (archive 15310)
- [ ] `WebHostAudioDriver` is `AddScoped` — one `AudioEngine`, one OS thread and one `pw-cat` child (archive 15321)
- [ ] The audio callback runs on the general .NET ThreadPool on Windows, under a lock — (archive 15357)
- [ ] `WebHostBrowserAudioSink`'s class doc is actively wrong about its own lifetime — (archive 15367)
- [ ] Playback tempo is `Task.Delay` with no clock anchoring, so it drifts and quantises — (archive 15373)
- [ ] Two `CancellationTokenSource` leaks in the playback path. `AudioSequencer.Stop:554-559` does (archive 15381)
- [ ] `SonifyProfile` and `SonifyHeatmap` are the only sonifiers that never pan, and `SonifyHeatmap` (archive 15386)
- [ ] `AudioDiagnosticTests.Coordinator_ShouldCoalesce_RapidStateChanges:84-119` asserts nothing and says (archive 15395)
- [ ] (amends TODO:1024) The no-output-limiting item understates the measurement: 20 sine voices at (archive 15401)

### Health audit — chart rendering, drawing tools, coordinate math, theming (grade C+) (status unclear, check)
- [ ] `ExtendLeft`/`ExtendRight` are accepted and ignored — (archive 15529)
- [ ] Audio series volume is used as the heatmap's visual alpha — `HeatmapRenderer.cs:35-36`. (archive 15548)
- [ ] The pane-divider drag uses a hardcoded 600 px container height that is never updated — (archive 15555)
- [ ] Zone-band shading and zone audio are two independent declarations with nothing keeping them in (archive 15562)
- [ ] The TBD "distribution ≥ 0.5" tint has no non-visual counterpart — `ChartRenderer.cs:391-424`. (archive 15573)
- [ ] `RenderZoneBand`'s new-level test uses a signed threshold — `StandardRenderers.cs:1134`. (archive 15581)
- [ ] Crosshair value labels are drawn on a hardcoded dark plate with theme-coloured ink — (archive 15588)
- [ ] The colour-vision-safe override reaches only candles and directional bars — (archive 15598)
- [ ] Candle bodies vanish at wide zoom — `StandardRenderers.cs:195`. (archive 15607)
- [ ] A render failure is logged but never spoken — `ChartRenderer.cs:269-273`, (archive 15620)
- [ ] Dash `SKPathEffect`s are disposed at two of four creation sites — `StylingService.cs:69,76` and (archive 15628)
- [ ] Heikin-Ashi is recomputed over the entire history three times per keystroke — (archive 15636)
- [ ] Two crosshairs are drawn on the main pane every frame — `OverlayLayer.cs:24-40` and (archive 15643)
- [ ] A formation whose trigger is off-screen also loses its floor and its target — (archive 15679)
- [ ] Area fills stretch across the empty right margin — `StandardRenderers.cs:267-270`. (archive 15684)
- [ ] Stale constructor comment — `ThemeService.cs:58`. "fall back to HighContrastDark if not set" (archive 15700)
- [ ] (amends TODO:3665 / 5105 / 5521) TODO:3665 ("shared coordinate math consolidated into (archive 15714)

### Health audit — hosted WebHost, auth, multi-user security (grade B) (status unclear, check)
- [ ] `Register` has no email confirmation and anyone can register any address — (archive 16122)

### Health audit — StrategyLab research methodology (grade B-) (status unclear, check)
- [ ] `ExitCommand.cs:164-165` asserts trades do not overlap; for at least four of the eight exit rules (archive 16273)
- [ ] `ExitCommand`'s stop and target rules exit at the trigger bar's CLOSE, not at the stop or target (archive 16284)
- [ ] `TradingCrossCommand`'s fill-timing comment contradicts its own code by one bar (`:168-172` vs (archive 16292)
- [ ] `TradingCrossCommand.RunEras` leaks the next era into the first era's result (`:472-476`). (archive 16303)
- [ ] `TradingCrossCommand.RunDca:273` computes DCA's CAGR as `(finalValue / totalDeployed)^(1/years) - (archive 16312)
- [ ] Two commands derive a noise seed as `base + hash % 1000`, guaranteeing correlated noise across (archive 16320)
- [ ] `LabStats.PermutationP` silently computes a wrong statistic when `nA + nB > pool.Length`, and it (archive 16331)
- [ ] `XsMomentumRobustness.cs:66` and `:72` carry two undocumented magic constants inside the cost model (archive 16342)
- [ ] `ml/train.py:39-46` splits chronologically but applies no purge or embargo, and the split boundary (archive 16350)
- [ ] `OnChainCommand.cs:248-249` prints a dynamically-counted metric total next to two hardcoded (archive 16359)
- [ ] `GateCommand.cs:52` holds mutable static accumulator state (`_barsSeen`, `_crossBarsOpen`, (archive 16365)
- [ ] `ExitCommand.SignalExitAt:269-273` recomputes the full `ZScore` array on every bar of every trade (archive 16370)
- [ ] `WalkForwardCommand` blemishes (the strongest command in the file set, recorded so they are not (archive 16376)
- [ ] Cost model absent from most commands. No costs in `xsmom` (disclosed at (archive 16381)
- [ ] The forward universe recorder holds two days and there is a gap. `universe-archive/` contains (archive 16389)
- [ ] `RegimePersistenceCommand:187,312,338` hardcodes 252 bars/year for crypto too. Every use is a (archive 16393)
- [ ] The lab has no machine-readable output mode, which is its biggest accessibility gap. (archive 16396)
- [ ] (amends TODO:2028) The permutation-clamp count is wrong: it says "four commands" and there are (archive 16408)
- [ ] Have each command print its own test count and a Bonferroni threshold, the way (archive 16510)
- [ ] Commit content-addressed snapshots for the samples that back a recorded edge, and (archive 16517)
- [ ] The 59 lab files with zero test references, and the absent arithmetic guards. Carved (archive 16525)

### The scrollback smear (reported from use, 2026-08-25) (status unclear, check)
- [ ] The heatmap series has the same prepend bug and is not covered by that fix. (archive 16598)
- [ ] Known full-suite flake: `ModalDisposeLeakTests.Dialog_DisposeReleasesEveryEventBusSubscription` (archive 16785)

### Causality for scripted indicators — closed 2026-08-25 (status unclear, check)
- [ ] Nothing consults `ICustomIndicatorRegistry.IsPublishable` yet, because nothing publishes (archive 16849)
- [ ] The strategy probe hands over an empty `ActiveSeries`, so an indicator-reading strategy is (archive 16890)

### Open (status unclear, check)
- [ ] A script strategy cannot reach the host services a script strategy might want. Filed out (archive 17032)

### Still open from the patch's own list (status unclear, check)
- [ ] The impossible tab. Nothing validates a symbol/provider pair on workspace restore — (archive 17279)

### Ship-blockers — data pipeline — FIRST TWO FIXED 2026-08-22 (status unclear, check)
- [ ] `OhlcvStore` can write bars that were never real, and being insert-only can never repair (archive 17461)
- [ ] `EventBus` has no exception isolation between subscribers. `Publish` is (archive 17472)
- [ ] `DataState.LiveStreaming` is unreachable; the pipeline reports `Initializing` while (archive 17477)
- [ ] `AnalyticsDataResolver` ignores its `asset` parameter, so requesting ETH returns BTC (archive 17495)
- [ ] Live ticks never recalculate indicators. `DataManager.OnFocusedFeedUpdated` deliberately (archive 17500)
- [ ] Zero-price bars are silently deleted from every fetch. (archive 17506)
- [ ] `"1y"` datasets are unchartable with a misleading error. `MyDataProvider` advertises (archive 17511)
- [ ] Two `MyDataStore` instances over one user directory destroy each other's imports. (archive 17516)

### Ship-blockers — indicator lookahead (the backtest-validity cluster) — ALL SIX FIXED 2026-08-21 (status unclear, check)
- [ ] `ScreenerService.ReadColumns` still reads a component value by descriptor without consulting (archive 17559)
- [ ] Surface `ConditionEvaluator.LastDegradation` in the UI. Some strategies (archive 17569)
- [ ] `IchimokuProvider.cs:264-266` — the Chikou Span array is a raw 26-bar future price, exposed (archive 17623)
- [ ] `CipherAProvider.cs:400-427` — Cipher A's divergences are still stamped at the pivot bar; (archive 17632)
- [ ] `CipherSRProvider.cs:245,299,321` — the historic "Cipher SR backtest lookahead" is still (archive 17641)
- [ ] `SwingStructureProvider.cs:196-201` contradicts its own class doc. The doc at `:37-40` (archive 17647)
- [ ] `SwingStructureAnalyzer.cs:141-159` — pass 2 retroactively deletes swings, so the same bar (archive 17653)
- [ ] The only causality test in the codebase is vacuous. VERIFIED — (archive 17661)

### Ship-blockers — indicator computation (status unclear, check)
- [ ] `IndicatorEngine.cs:127-133` — on a same-bar tick the buffer is handed to the provider (archive 17681)
- [ ] `IndicatorResultBuffer.cs:65,75` zero-fills where the codebase's own stated convention is (archive 17694)
- [ ] `SkenderCalculationCore.cs:193-201` — ten registered Skender indicators resolve to no method (archive 17699)
- [ ] NOT IN THE AUDIT — seven more Skender indicators resolve fine and then write to component (archive 17706)
- [ ] `SkenderCalculationCore.cs:172-178` — every Skender indicator's live bar is recomputed from (archive 17732)
- [ ] `SkenderCalculationCore.cs:173-178` reads uninitialised `ArrayPool` memory. The temp buffer (archive 17738)
- [ ] `SkenderCalculationCore.cs:139-157` — the synthetic `__CROSSOVER`/`__SQUEEZE` flags are (archive 17742)
- [ ] `CoinMetricsProvider.cs:204` — daily metrics are stamped at the START of the day they (archive 17746)
- [ ] `Plugins/Analytics/…Cftc/CftcProvider.cs:197` — COT "release date" is a synthesised (archive 17751)
- [ ] `OpenInterestProvider.cs:203` and `CrowdingIndexProvider.cs:258` — zero-valued OI rows are (archive 17755)

### Indicator correctness — HIGH (status unclear, check)
- [ ] `BarDetailService.cs:227-282` — both indicator narrative facts are dead code. (archive 17763)
- [ ] `IndicatorContextAnalyzer.cs:85-91` — the Money Flow Wave thresholds are calibrated to a (archive 17769)
- [ ] `IndicatorContextAnalyzer.cs:197-213` — `DetermineZone` never compares price to a band. (archive 17773)
- [ ] `CipherSProvider.cs:96-109` speaks unhedged trading instructions — *"strong DCA (archive 17777)
- [ ] `CipherSRProvider.cs:448-455` — pivot speech scans FORWARD to report a touch count from the (archive 17786)
- [ ] `AnchoredVwapProvider.cs:142-163` anchors to the confirmation bar, not the pivot, silently (archive 17793)
- [ ] Skender component names that resolve to nothing or to duplicates. `Vip`/`Vim` on Vortex (archive 17796)
- [ ] `IndicatorMath.cs:141-151` — `ComputeStochRsi` fabricates 50.0 across the entire RSI (archive 17808)
- [ ] `FundingRateProvider.cs:60` (+ OpenInterest, Crowding — verbatim triplicate) mangles (archive 17812)
- [ ] `CrossSeriesCache.cs:97,153` — no TTL on success, no negative caching on failure. A (archive 17817)
- [ ] `CoinMetricsProvider.cs:279` attributes ETH's on-chain metrics to a BTC chart whenever the (archive 17822)
- [ ] `CotPositioningProvider.cs:281` starts emitting Crowded markers off a 5-sample population (archive 17825)
- [ ] Chart-pattern geometry defects. `ChartPatternDetector.cs:388-391` — the H&S neckline (archive 17833)
- [ ] `ChartPatternNarrator.cs:189-190` — the exact wording defect the class doc at `:199-207` (archive 17841)

### Ship-blockers — audio and speech (status unclear, check)
- [ ] Component metadata has no way to say "this value is a price." The fix above changed the (archive 17876)
- [ ] Saved workspaces persist `SpeechTemplate`, so existing users keep the old `{value:F2}` (archive 17883)
- [ ] Zone-proximity speech overwrites the bar reading on the web head. VERIFIED as a second (archive 17930)
- [ ] Component-context speech reads RAW OHLC under Heikin-Ashi. `NavigationFeedbackManager` (archive 17955)
- [ ] Muting is not absolute for Cloud components. `NavigationSonifier:352` and (archive 17963)
- [ ] `LevelCrossingMonitor` ignores series mute and every volume tier. `:113` filters on (archive 17971)
- [ ] The earcon round-robin overwrites the "dedicated" cross-chirp and level-cue slots. (archive 17988)
- [ ] No output limiting anywhere. `AudioEngine:621-624` writes `leftSum * _masterGain` (archive 17994)
- [ ] The volume bed and the candle body play the same two pitches. (archive 18001)
- [ ] `AutoNarrationService:179` re-introduces the F2 bypass the router redesign removed. A (archive 18010)
- [ ] Hitting the first or last series is a silent no-op. `NavigationEngine:178-190` clamps and (archive 18024)
- [ ] `SoundPatchLibrary` mutates a plain `List<SoundPatch>` that the navigation path enumerates. (archive 18028)

### Ship-blockers — UI and accessibility (status unclear, check)
- [ ] Every feedback message is spoken twice, and F2 silences only one of the speakers. (archive 18180)
- [ ] The assertive double buffer fails on even-numbered batches. `MainLayout.razor:186-194` (archive 18186)
- [ ] `role="menu"` popups are counted as open modals but are not covered by the Tab trap. (archive 18193)
- [ ] Keyboard rebinding cannot capture any modifier chord. `captureNextKey` registers on (archive 18199)
- [ ] The inline stop-loss / take-profit editor opens with `autofocus`, which browsers ignore for (archive 18205)
- [ ] `LoadWorkspaceModal` arrow keys change the highlight silently. `:96-120` implements a (archive 18211)
- [ ] `OrderBookModal` rows are `@key`ed on price, so a live depth update destroys and recreates (archive 18216)
- [ ] The chart's failure state is visual-only. `ChartArea.razor:128-149` puts "Connection (archive 18228)
- [ ] ~15 modals render status text into a `role="status"` region created in the same render as (archive 18233)
- [ ] Silent early returns. `TradingDashboardModal:788` returns before `_isVisible = true` when (archive 18258)
- [ ] MAUI: `MainPage.xaml.cs:61-129` subscribes on every `OnHandlerChanged` and unsubscribes only (archive 18288)
- [ ] MAUI: the Android hardware-keyboard bridge is dead for navigation keys and double-dispatches (archive 18294)
- [ ] MAUI: `TrayIconService.cs` is the highest compile risk in the tree. Behind `#if TRAY_ICON`, (archive 18307)
- [ ] MAUI: `BlazorAudioDriver.cs:205-213` (Android) exits its PCM push loop on (archive 18311)
- [ ] Two copies of `app.css` (763 and 782 lines) differing by exactly two hunks — and the (archive 18314)
- [ ] `.sr-only` is defined only inside `TradingDashboardModal`'s `<style>` block but used by (archive 18317)
- [ ] Three independent modal-open counters (`keyboard.js`, `CommandDispatcher`, (archive 18320)
- [ ] `role="dialog"` markup is copy-pasted 25 times. `ModalBase` captures the *event* contract (archive 18328)

### Ship-blockers — trading providers and the SDK order contract (status unclear, check)
- [ ] Tradier equity sides ignore position effect: `sell` vs `sell_short`, `buy` vs (archive 18578)
- [ ] `ReconnectingWebSocket` — three defects in the SDK's shared socket. `SendAsync` is (archive 18687)
- [ ] `KrakenFuturesProvider.cs:367` silently turns an IOC request into a GTC order — it sets (archive 18693)
- [ ] `InteractiveBrokersProvider.cs:649-668` auto-confirms every IBKR risk warning — up to 8 in (archive 18699)
- [ ] `PolygonProvider.cs:126-131` hardcodes the 15-minute-delayed WebSocket while (archive 18702)
- [ ] `FinnhubProvider.cs:155` processes only the last trade in each batched frame (archive 18706)
- [ ] Capability flags declared with nothing behind them. IB declares `L2` and does not implement (archive 18709)
- [ ] `BaseMarketDataProvider.GetCapability<T>` returns null for everything except market data, (archive 18717)
- [ ] No `CancellationToken` on `IMarketDataProvider` or `ITradingProvider`, while (archive 18738)
- [ ] `BarBucketConsolidator.cs:52` drops every negative-valued tick (`tick.Open > 0 && …`), so (archive 18742)
- [ ] `ProviderResult<T>` has zero callers repo-wide, and `ProviderErrors`/`SurfaceError` has (archive 18841)

### Duplication swept 2026-08-22, and what the sweep found (status unclear, check)
- [ ] 36 copies of the indicator parameter accessors, in 15 distinct implementations, and they (archive 19012)
- [ ] `ValueDeviationProvider.Ema` is a different algorithm from every other EMA in the tree. (archive 19030)
- [ ] Three near-identical JSON-backed list stores. `JsonScreenerLibrary`, (archive 19044)

### Correctness / duplication debt found by this audit (status unclear, check)
- [ ] `VolumeProfileLevelProvider:61` silently falls back to a known future-leaking profile. (archive 19067)
- [ ] Three candle classifiers — and the 2026-08-20 entry understates it on two counts. That (archive 19075)
- [ ] ATR is hand-rolled five times with different warmups. `ChartPatternDetector.cs:675-699` (archive 19104)
- [ ] Signal polarity is classified twice and they disagree. `NavigationSonifier.IsPositiveSignal` (archive 19130)
- [ ] Order-failure classification exists three times in three non-equivalent forms. (archive 19150)
- [ ] "Order placed" is spoken unconditionally, including for orders the broker refused. (archive 19159)
- [ ] A forced liquidation is announced as an ordinary fill. `PaperTradingProvider` builds (archive 19163)
- [ ] Paper order updates are published synchronously while the account lock is held. `Emit` → (archive 19168)
- [ ] Stops and take-profits fill at the trigger even when the bar gapped through it. (archive 19182)
- [ ] Realized P&L excludes fees, so the spoken result of a trade is wrong by the round-trip (archive 19187)
- [ ] `GetBalancesAsync` nets a short against a long in the same base asset, so a BTC/USDT long (archive 19189)

### Documentation drift (status unclear, check)
- [ ] README is two to three releases stale in its most prominent sections. Line 14 still says (archive 19283)
- [ ] `ServiceCollectionExtensions.cs:487-490` (WebHost) describes a silent unsandboxed (archive 19307)

### Untested code that decides money, security, or research truth (status unclear, check)
- [ ] The block bootstrap is non-circular, so the sample edges are under-drawn. Found while (archive 19668)
- [ ] Zero tests for (MOSTLY CLOSED 2026-08-22 — five clusters tested, two remain): (archive 19766)

### Flake risk (status unclear, check)
- [ ] OBSERVED 2026-08-25 — `LinuxBwrapSandboxTests.A_script_cannot_read_the_hosts_environment` (archive 19905)
- [ ] No time abstraction anywhere. Every timeout, throttle, debounce, poll interval and (archive 19958)

### Tests that should exist and do not (status unclear, check)
- [ ] Orphaned legs after a manual close: close the position, drive price to the stop, assert no (archive 20031)
- [ ] The focused pump must not deliver a tick for a different identity. Set focus to B, push an (archive 20033)
- [ ] Replace `DataOrchestratorResilienceTests`' hand-copied `Transition` switch with a test (archive 20062)

### Open after the 2026-08-20 hosted-tier and audio batch (status unclear, check)
- [ ] `trader_local.db` is not under `Accounts__DataRoot`. It resolves to (archive 20243)
- [ ] `OhlcvStore` has no schema migration path. `EnsureCreated` will not alter an existing (archive 20248)
- [ ] Server-side state migration for existing hosted installs. Workspaces, `alerts.json` and (archive 20251)
- [ ] The analytics cache key has no user or credential dimension. Correct today — hosted keys (archive 20263)
- [ ] Three candle classifiers. `BarDetailService.ClassifyBar`, (archive 20266)
- [ ] Upper and lower wicks share a waveform. They are now correctly distinguished by pitch (archive 20271)
- [ ] `AccessibleTrader.BlazorClient` cannot be built on this machine (`NETSDK1147: (archive 20282)

### Terminal / lab split (2026-08-01) (status unclear, check)
- [ ] Bundle export from the terminal. Import exists; the app can only write the old (archive 20306)
- [ ] Per-spec confirmation before starting an `ExecutionMode.Auto` import. The count (archive 20309)

### Platform tiers + signal service — designed, not built (2026-08-02) (status unclear, check)
- [ ] `CoinMarketCapProvider` — now optional. Only worth it for fields CoinGecko lacks (archive 20346)
- [ ] `SecEdgarProvider`, `GdeltProvider` — larger, gated on the revision-breadth result. (archive 20348)
- [ ] Signal service LAST, when there is more than one control-tested edge to serve. (archive 20349)

### Company / macro data layer — designed, not built (2026-08-02) (status unclear, check)
- [ ] Start the GDELT recorder. (archive 20374)
- [ ] First test if the layer is greenlit: analyst estimate revision breadth, through the (archive 20375)

### Post-2.0 polish batch (2026-07-26) (status unclear, check)
- [ ] CoinGlass + extra trading brokers (Tastytrade / Bybit / Kraken Futures / (archive 20421)

### Provider system — quality pass (2026-07-24 → 07-25) (status unclear, check)
- [ ] Coinbase live candle volume. Live candles are synthesized from the (archive 20443)
- [ ] MEXC live-price responsiveness on thin markets. The live title price is (archive 20448)
- [ ] Migrate the other crypto providers onto the shared REST base. MEXC uses (archive 20456)

### Follow-ups (status unclear, check)
- [ ] Keyed-feed DataManager refactor if tick-level background evaluation is ever (archive 20547)
- [ ] Auth: HaveIBeenPwned password validator — k-anonymity range API, (archive 20591)
- [ ] Ops: systemd `UMask=0077` drop-in on the hosted unit so future files (archive 20600)
- [ ] FINRA Query API short-interest metric (needs free dev registration — Cody). (archive 20612)
- [ ] Tiered RiskPercent by setup quality (2-tier, evidence-based) in RiskPlan. (archive 20613)
- [ ] Sector risk governor as an optional *enforcing* mode (default stays warn-only). (archive 20614)
- [ ] Pre-registered lab test: wider ladder (3R/6R or trail) for the gated v23 variants. (archive 20615)
- [ ] Schwab streamer ACCT_ACTIVITY (~2-3d, riskier) — requires the full Schwab (archive 20637)
- [ ] MAUI native window title: add the live price (WebHost browser-tab title has it, (archive 20642)

### [2026-07-22] — Local background monitoring core (SHIPPED) (status unclear, check)
- [ ] Factory sound bank — Cody's event WAVs as bundled defaults per earcon key (archive 20659)

### [2026-07-22] — My Data: CSV import (Wave 2 CSV item SHIPPED) (status unclear, check)
- [ ] Windows tray VERIFY — MAUI head close-to-tray (H.NotifyIcon.Maui 2.3.0, (archive 20700)
- [ ] xlsx import — future; needs a spreadsheet-parsing dependency. The (archive 20718)

### Mute-tier redesign (the F-key row) (~2-3d total, ship as one coherent change) (status unclear, check)
- [ ] Shift+F4 dedicated braille display picker modal — PARTLY CLOSED 2026-09-06. (archive 20743)

### Follow-ups raised by this pass (status unclear, check)
- [ ] Mexc full contract enrollment after per-plugin dependency folders land. (archive 20791)

### Still open (the honest remainder) (status unclear, check)
- [ ] Native touch layer — iOS adjustable `UIAccessibilityElement` + rotor (archive 20828)
- [ ] Play range — sequencer needs an end-index concept; shift+click summary (archive 20835)
- [ ] Price-axis drag to scale (needs a manual y-range override in state); (archive 20837)
- [ ] "Recent events" visual journal ticker (visual earcons cover the alerting half). (archive 20839)

### Phase D remaining (deferred, tracked) (status unclear, check)
- [ ] "Recent events" visual ticker surfacing the Journal ambiently (deaf/HoH). (archive 20878)

### Phase C second pass (native, deferred — needs macOS + physical devices) (status unclear, check)
- [ ] iOS: `UIAccessibilityElement` with adjustable trait over the canvas (archive 20908)
- [ ] Android: `ExploreByTouchHelper` virtual nodes (adjustable first; per-pane (archive 20911)
- [ ] On-device VoiceOver + TalkBack verification of the shipped web layer inside the (archive 20913)
- [ ] JS test infra (Vitest) so the gesture state machine gets direct tests (Tier-4). (archive 20915)

### Phase B second pass (deferred, tracked) (status unclear, check)
- [ ] Price-axis drag to scale; time-axis drag to zoom; double-click axis to reset. (archive 20956)

### Deliberately deferred (tracked, not forgotten) (status unclear, check)
- [ ] Plugin trust manifest cryptographic signing (hash-based TOFU fine until (archive 20999)
  2026-12-19: users now trust third-party plugins one at a time in Settings, Plugins (by SHA-256,
  saved in their own data folder); signing would let a known author's updates through without asking
  again. Still not a sandbox: a trusted DLL runs with full trust (SDK_GUIDE section 7).
- [ ] Per-user (post-auth) rate limiting. (archive 21001)
- [ ] CAPTCHA-alternative / accessible fallback flow on 429 for shared-IP users. (archive 21002)

### Open (status unclear, check)
- [ ] Multi-layer patch preview vs component parity — verify by ear that the (archive 21117)
- [ ] `AudioSequencer.BuildVoicePlan` slot packing / budget-overflow / (archive 21129)

### Medium-value tests still pending (status unclear, check)
- [ ] `WebHostProgramStartupSmokeTests` (1 case) — boots host via (archive 21270)
- [ ] `DiagJournalEndpointTests` (2 cases) — empty / newest-first. (archive 21274)

### WebHost phases — L5 / L6 / L7 / L8 / L9 (L6 docs is the only one still open) (status unclear, check)
- [ ] L8 — Desktop shell. SKIPPED per user choice (2026-05-16). (archive 21345)
- [ ] Shared connection pool keyed by symbol (per-visitor upstream connections are (archive 21362)
- [ ] Follow-ups: transactional email (confirmation + password reset); tier (archive 21372)

### Cosmetic + known issues (status unclear, check)
- [ ] Chart pixel density. Server renders at fixed 1280×720; CSS (archive 21378)
- [ ] Drawing-tool mouse interactions in browser. With the chart (archive 21396)

### Empirical verification (status unclear, check)
- [ ] PgDn/PgUp cycle skips price-line and produces sensible top/bottom (archive 21516)
- [ ] F4 pause resumes cleanly after workspace identity change (auto-reset). (archive 21518)
- [ ] Pan keys empirically belong to graphic vs strip on the actual device. (archive 21519)
- [ ] Strip X-value timeout (~1.5 s) feels right under live arrow nav. (archive 21522)
- [ ] Body+wick+gap structure is tactile-distinguishable at 4 dot rows (archive 21523)
- [ ] Dot Pad X on-device verification. The Dot Pad X is supported (same (archive 21526)

### Out of scope (deferred to future iterations) (status unclear, check)
- [ ] 3-pane mode. F-key chord toggle (e.g. F12) cycling 1 / 2 / 3 (archive 21536)

### Empirical verification (after each ship) (status unclear, check)
- [ ] Splash actually centers in 60×40 with the chosen font table. (archive 21552)
- [ ] PgDn/PgUp cycle skips price-line and produces sensible top/bottom (archive 21553)
- [ ] F4 pause resumes cleanly after workspace identity change (auto-reset). (archive 21555)
- [ ] Pan keys empirically belong to graphic vs strip on the actual device. (archive 21556)
- [ ] Strip X-value timeout (~1.5 s) feels right under live arrow nav. (archive 21557)

### Important security (status unclear, check)
- [ ] Sign ScriptWorker.exe + plugin DLLs. Use a code-signing cert; verify (archive 21728)
- [ ] Coinbase + remaining-providers credential-checkout migration. (archive 21731)
- [ ] CPU quota uses sliding window. `OutOfProcessScriptHost.cs:262-301` (archive 21735)
- [ ] Sync-over-async cleanup (3 sites). `StrategyAutoLoader.cs:73-74` (archive 21738)

### Build-system safeguards (status unclear, check)
- [ ] RCL platform-code Roslyn analyzer. Error on (archive 21745)
- [ ] DI lifetime validator. Add a startup pass that walks the registered (archive 21749)

### Documentation (status unclear, check)
- [ ] Customer-facing README rewrite. Current README is 90% architecture. (archive 21756)
- [ ] USER_GUIDE coverage gaps. Add sections for: strategy building, (archive 21759)
- [ ] Sample plugin DLL. Ship `Plugins/Samples/SimpleRsiProvider.cs` (or (archive 21762)
- [ ] `Tests/README.md` — fixture conventions, `BlazorTestHarness` recipe, (archive 21765)

### Architectural follow-ups (post-1.0; large) (status unclear, check)
- [ ] God-modal split. `PropertiesModal.razor` (826 lines), (archive 21770)
- [ ] `WorkspaceStore` immutable snapshots. Replace direct property (archive 21775)
- [ ] Plugin manifest v2. Version, signature chain, capability declaration (archive 21778)
- [ ] Modal close-on-Esc + open-on-app-key as single dispatcher cases. (archive 21781)
- [ ] Per-strategy timeout override. `OutOfProcessScriptHost` (archive 21783)

### Genuinely-future research (unblocked, not backlog) (status unclear, check)
- [ ] AssetClassifier on equity snapshots. Pull TSLA/AMZN/SPY via the Alpaca (archive 21819)
- [ ] `v23r-SRRES` fires ZERO times in nine years and is a broken cell, not a null. (archive 21853)
- [ ] v23or weekly cross-asset. OR-gate may broaden coverage on smaller-cap (archive 21869)

### Open follow-ups for v22 (revised after walk-windows analysis) (status unclear, check)
- [ ] Default `walk-windows` over `walk` for strategy validation. (archive 22151)
- [ ] ConfirmThreshold sweep — try 0.5, 0.6, 0.7, 0.8 on v22-LONG (archive 22158)

### Open follow-ups for the timeframe work (status unclear, check)
- [ ] Cross-asset 1d rolling-window for v22-LONG. Walk-windows says (archive 22210)
- [ ] Weekly confirmation across other markets. With adaptation, (archive 22215)
- [ ] Score-component adaptation review. The current weekly (archive 22219)

### Remaining follow-ups (optional, no security impact) (status unclear, check)
- [ ] On-device / on-AppContainer integration tests — a test (archive 23044)

### Next priorities (broader codebase audit — 2026-04-17) (status unclear, check)
- [ ] Toolbar button labels showing raw shortcut keys (surfaced (archive 23125)
- [ ] Phase 5 v2: order book large-order detection. Adaptive (archive 23133)

### Open gaps — next session (status unclear, check)
- [ ] Delete redundant BNVISION_FUNDING / BNVISION_OI lab providers — now duplicating what Core FUNDING_RATE / OPEN_INTEREST provide. Stil... (archive 23204)

### Strategy work — future (status unclear, check)
- [ ] Cross-asset matrix rerun with v18 asset-aware: once Core providers accept `__symbol`, re-run v18 on ETH/SOL/XRP/DOGE in LIVE mode to... (archive 23211)
- [ ] v13/v14/v15 cross-asset walk-forward — never tested on non-BTC. May reveal additional survivors or confirm BTC-specialist pattern. (archive 23212)

### Research / Next Session (status unclear, check)
- [ ] Adaptive WT thresholds for Cipher B — dynamic OB/OS levels based on oscillator's own distribution (percentile-based) (archive 23260)
- [ ] Pulse indicator simplification — consider decomposing v1/v2/v3 signal tiers into strategy conditions (archive 23261)
- [ ] Phase 12 Session 3 — v9 backtest + thesis validation (archive 23262)

### Phase 11 Audit Fixes (2026-04-07) — DONE (status unclear, check)
- [ ] Custom Script tab Roslyn strategy persistence — Roslyn-compiled strategies still aren't saved as `StrategySpec`s. (archive 23394)

### Session 3 — v9 backtest + thesis verdict (planned, next session) (status unclear, check)
- [ ] Test the refactor + CrowdingIndex end-to-end — confirm shared cache means no duplicate fetches when multiple cross-series indicators... (archive 23427)
- [ ] Run v9 backtest on BTC/USDT 1h Bitstamp, recent 30-90 day range (OKX history depth) (archive 23428)
- [ ] Verdict on the strategy thesis — does v9 produce materially different walk-forward metrics than v7/v8? (archive 23429)

### Session 4 — Glassnode + multi-asset (deferred) (status unclear, check)
- [ ] `GlassnodeProvider` plugin — when API key is purchased. Deep history (back to 2019) for funding/OI/sentiment. Same source-name swap... (archive 23433)
- [ ] Multi-asset support — once Glassnode is in or v9 thesis validated, expose `Source` and `Symbol` as string parameters on each cross-s... (archive 23434)

### Session 5 — Glassnode plugin (deferred — paid) (status unclear, check)
- [ ] `GlassnodeProvider` — when API key is purchased. Same pattern as OkxDerivatives. Unlocks deep history for funding/OI/on-chain that t... (archive 23438)

### CommandDispatcher — Chart-Focus Gate + Structural Clarity (status unclear, check)
- [ ] Full Command Pattern (extract `ICommandHandler<T>` per domain) — deferred to Phase 5+ if dispatcher grows beyond current size. (archive 23543)

### SkenderIndicatorProvider — GetDetailFact Extraction (status unclear, check)
- [ ] Split `SkenderIndicatorProvider` into `SkenderIndicatorDiscovery` + `SkenderResultMapper` — deferred to Phase 5+ when a second Skend... (archive 23556)

### Feature Completion (status unclear, check)
- [ ] Multi-Symbol Watchlist: Extend `WorkspaceState` to hold collection of `ChartState`. (archive 23812)

### Performance (from previous Phase 6) (status unclear, check)
- [ ] Span-Based Indicator Pipeline: `ReadOnlySpan<Ohlcv>` + `ArrayPool<double>` in `SkenderIndicatorFactory`. (archive 23824)
- [ ] Full Channels Migration: `Channel<Ohlcv>` from plugin → `DataManager` for live ticks. (archive 23825)

### Phase 10-D — Custom Indicator Platform (Roslyn) ✅ (status unclear, check)
- [ ] `ICustomScriptService.RunScriptAsync` full pipeline: Compiled `ICustomIndicator.Calculate` routed through `IndicatorOrchestrator` →... (archive 23985)

### v7 strategy build (AFTER infrastructure is in place) (status unclear, check)
- [ ] Build v7 — Score-based multi-source confluence (archive 24221)

### Bigger systemic improvements (future, lower priority) (status unclear, check)
- [ ] Walk-forward parameter optimization (expanding window) — re-tune Cipher periods every N months using only data prior to that point.... (archive 24232)
- [ ] Regime classifier with regime-conditional strategy routing — classify each bar as trending/ranging/volatile via ADX + ATR percentile... (archive 24233)
- [ ] Indicator-on-HTF computation (deferred from Session B) — sync `IIndicatorRunner` so HTF leaves can reference indicators not just pri... (archive 24234)
- [ ] Expand SignalCatalog companion-array support — generic mechanism for indicators to expose multiple value streams per component (not... (archive 24235)

## Where the rest went

Everything else is in `docs/archive/TODO_HISTORY.md`: the 2026-08 audits (A1, A2, A3, B1, B2), the 2026-09
START HERE passes, the health-assessment write-ups, the phase plans from March and April 2026, and the old
release sections. Open `docs/CHANGES.md` for what shipped.
