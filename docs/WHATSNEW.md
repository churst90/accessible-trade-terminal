# What's New

<!-- This file holds the CURRENT RELEASE ONLY. The section below belongs to the tag named in
     its heading; anything written after that tag goes under a NEW `## Unreleased` heading above
     it, and the previous release's section moves out (its history is already in CHANGES.md).
     Check with `git diff <lasttag> HEAD -- docs/WHATSNEW.md` before every cut — this file has
     accumulated post-tag entries under an old heading before. -->

## Unreleased

Not released yet, and not heard by Cody.

- **A new Strategies window.** Alt+S opens it with tabs for Builder, Pine Script, C#, Running and Strategy Lab. Saved strategies are one list; a strategy that could not be moved to the new outline form is still listed and says why. Starting a strategy that places orders by itself now asks first, and Delete asks first. You can now edit the outline in the window: every line reads as a sentence, Enter opens its form, Add buttons add conditions, entries, exits and limits, Alt+Up and Alt+Down move a line, Ctrl+Z undoes, F8 jumps to the next problem, and Read outline speaks the whole strategy. Closing or switching away with unsaved edits asks first. A strategy with more than one entry can now be started and tested from the window, and it starts again with the app if it was running. Strategy files can now carry the new kinds of strategy, and files from before still import. Export strategies: choose Export selected strategy or Export all strategies on the Builder tab, then copy the file text or save it as a file to move strategies to another copy of the app.

- **Tab rows are one Tab stop.** In the Strategy Manager, Properties, Trading Dashboard, Watchlist,
  Level Report and Asset Dossier windows, Tab now stops once on the row of tabs, and the arrow keys
  move between them. Focus now lands on the tab that is already selected.
- **Saved strategies are kept in a new form.** Your strategies are stored as outlines. The first time the new version starts, your old strategies file is copied untouched to `strategies.pre-outline.json` and then converted. A strategy that cannot be converted is kept as it was and marked "Not migrated".
- **Pine strategies can set a daily loss limit and a drawdown limit.** `strategy.risk.max_intraday_loss` and `strategy.risk.max_drawdown` now work in backtests: when the limit is reached, the position is closed and the strategy stops for the day (loss limit) or for the rest of the run (drawdown). The day is the symbol's own day (New York for a US stock), not UTC. The loss limit counts the open trade's loss; the drawdown counts closed trades only, as TradingView does.
- **The manual and the quick start guide are up to date.** They now cover updating, the Donate
  and Updates tabs, every setting by name, custom indicators in Pine Script and C#, and custom
  strategies, and many smaller corrections.
- **The terminal updates itself.** Once an hour it asks the Accessible Trader website whether there
  is a newer version. When there is, you hear a short chime. If the terminal is open, an update
  window offers Download update, Not now and Skip version; it waits until you stop typing. If the
  browser is closed, you get a desktop notification instead. Download update asks first, then
  downloads, checks the file's signature, installs and opens the terminal again. A browser tab you
  had open says the connection was lost, then "Updated to version 2.19.1. Reloading.", and reloads
  by itself a few seconds later; it does not tell you your session ended. When it is back,
  you hear "Accessible Trader 2.19.1 is installed.", or, if the update did not finish, which version
  you still have. A full disk is named as the reason when it is one. Settings (F12) has
  a new Updates tab with Check now, Download and install, Skip version and a checkbox to turn the
  hourly check off. On the Mac app the button opens the download page instead. The check sends your
  version number and, like any web request, your IP address, and nothing else.
- **Exit no longer takes 30 seconds when a browser tab is open.** Closing the terminal from the
  tray, with Ctrl+C or for an update used to wait 30 seconds whenever a tab was connected. It now
  stops at once.
- **The missing API key sentence no longer cuts off speech.** When the terminal opens it tells you a
  provider needs a key; that sentence used to interrupt whatever was being said. It now waits its
  turn.
- **`syminfo.mintick` has a value in Pine scripts.** It was always na in the terminal, so a script that wrote a distance as `price / syminfo.mintick` lost that argument without saying so.
- **For script authors: a limit signal now rests at its price.** A strategy that returned a limit signal used to be filled as a market order at the next open, with the limit price ignored. It now waits: a buy limit fills when a bar's low touches the limit (at the open if the bar opens below it), a sell limit when the high touches it. A limit fill pays commission only, no slippage and no spread. If the market never reaches the price, there is no trade. A stop entry waits for its price and then fills like a market order. Backtests of such scripts will show different trades and results than before.
- **A strategy is told about its fills, in backtests and live.** `OnOrderFilled` is now called, so the Kelly and other position sizers that learn from real fills start from the first trade, and sizes change after about ten trades.
- **Live Auto mode refuses a strategy that adds to a position.** A strategy allowed more than one entry at a time starts in Suggestion mode, and the terminal says so in a sentence. Backtests still run it.
- **Ctrl+V, Ctrl+C, Ctrl+A, Ctrl+Z and the other editing keys work in text fields.** On Windows
  and Linux the terminal used to swallow them, so you could not paste a Pine script with Ctrl+V, select
  all, undo, or move by word. They now belong to the field. Shortcuts with Alt, Escape and the function
  keys still work from a field. Mac was not affected.
- **Enter in "Set inputs" adds the value you typed.** It used to add the script with the value the
  field had before you typed.
- **Custom indicators is one window for Pine Script and C#.** Alt+Comma opens it on the tab you used last, Pine Script the first time. Each tab has a saved list with Open, New, Import and Export, one source field, Check, Save, Add to chart, Delete and View log, and a warning before you lose unsaved changes. Import checks a file and saves it at once. A C# file asks first, because importing C# runs it: focus starts on Cancel. Unsaved edits on one tab are kept when you switch to the other, and closing the window asks about them. A script with problems is not saved, and the question after Save and continue does not move on. Alt+A lists every saved or imported custom indicator from then on.
- **Pine scripts can be pasted in and run on a chart.** Paste, press Check, fix problems with F8 and Shift+F8, then Save to keep it without a chart or Add to chart to use it. A script that asks for inputs when you add it opens "Set Pine inputs". Saved scripts stay in the list and in the Add indicator dialog, and after a restart they are still there. The Go bar command PINE opens the Pine Script tab ready to paste.
- **Saved C# indicators come back after a restart.** A C# indicator that was on a chart no longer goes missing after you reopen the terminal. One that cannot load stays in the list marked not running with the reason. The old JSON paste box is gone; use Import for a .atpkg file.
- **A deleted or broken Pine script stays on its charts, marked not running.** Delete keeps the series so nothing you set is lost, and the series list, object tree and Properties say "(not running)" instead of silently dropping it.
- **A Pine Script's inputs have their own Inputs tab in Properties.** Numbers, checkboxes, choices, colours with opacity when used, source lists, timeframes with Custom, symbols, sessions, prices, times in UTC and text fields, grouped and described, with validation on change, per-input Reset, and "Reset all inputs". Save says "Not applied. ..." when a field is invalid, or says "{Name} recalculated." once the new values are in.
- **The chart you are on now says its name when a bar closes.** Other tabs already started their
  bar close with the chart, as in "ETHUSDT 4h: close ...", but the tab you were on did not. Now it
  does too: "BTCUSDT 1h: close 95,000.00 at 14:00. New bar: Open 95,010.00 at 15:00." Each tab is
  still its own sentence. Renko, range bars, line break, point and figure and a new Kagi line lead the
  same way: "BTCUSDT 1h: new up brick, 95,000.00 to 95,500.00."
- **Headlines are now drawn on the chart.** Each bar with a news headline gets a small triangle under
  it, filled when a headline is important and hollow otherwise, so someone looking at the chart with
  you can see where the news landed. Nothing you hear changed. To turn them off: Settings, Appearance,
  "Draw headline markers". They are not drawn on Renko and the other brick charts.
- **The NEWS list survives a restart.** The headlines you had (up to 3,000, from the last 35 days)
  are still in the Go bar's NEWS list after you close and reopen the terminal. Bringing the saved
  list back reads nothing out.
- **Context menus say their names.** The chart's right-click menu is announced as "Chart actions
  menu opened" instead of "ChartContextMenu dialog opened", and a drawing's as "Drawing actions menu".
- **The theme editor's colours work by ear.** Each colour is a list of named colours plus a hex
  field, as in the Properties dialog, instead of the browser's own colour chooser.
- **No more "dash" in Settings.** Settings options and search results use commas and colons, so a
  voice no longer reads "dash" in the middle of them.
- **Release dates through 2027.** The CPI, jobs, PPI and GDP countdowns now have their dates for
  all of 2027, so they keep working after Christmas without a FRED key.

## 2.18.0: choose which plugins to trust, signals as they form on every tab, and a calmer error sound

Released 2026-12-19. Cody has not heard these changes yet. The downloads now carry .NET 10.0.16,
the December security patch. **On Windows, the app now asks for the .NET 10 Desktop Runtime
10.0.16 or later**; the setup checks for it and offers the download if you have an older one.

- **Choose which plugins to trust: Settings, Plugins.** A plugin someone else wrote (a file named
  `AccessibleTrader.Plugins.Something.dll` in your plugins folder) does not run until you trust
  it. At startup the terminal now says which ones it skipped: "1 plugin was not loaded because
  you have not trusted it: AssetFeed. To trust it, open Settings, Plugins tab." Pressing any key
  cuts that sentence off; the same list stays in the tab. The tab shows each
  plugin's file and fingerprint, asks before it trusts anything, and lists what you have trusted
  with a Stop trusting button. Restart the terminal for a change to take effect. A trusted plugin
  runs with your access (your files, saved keys and the network), so trust only plugins from
  people you trust. This tab is only in the download you run on your own computer.
- **A warning if plugin checks are turned off.** If the `ACCESSIBLETRADER_ALLOW_UNVERIFIED_PLUGINS`
  environment variable is set, every plugin file loads without a check. The terminal now warns
  you at every start and names each plugin it loaded that way. Turn it off and trust plugins one
  at a time instead.
- **Fixed: a plugin's zone words were never spoken.** A data plugin's own levels (its version of
  "overbought" and "oversold") lost their names on the way to the chart. They are kept now.
- **Signals as they form, on every tab.** "Narrate indicator signals as they form" now speaks for
  every open chart tab, not only the one you are on, so you hear a dot or cross forming on another
  chart and can decide whether to go and look ("ETHUSDT 4h, Cipher B forming: ..."). Each line
  names its chart. Background tabs are checked about every 2 seconds. Renko and point-and-figure
  tabs in the background are left out.
- **Fixed: a forming signal heard on one tab was said "gone" on the next.** After switching tabs,
  a signal you had been told about on the old chart could be announced as "gone" or "did not
  confirm" under the new chart's name.
- **Fixed: tabs you had not opened since starting the terminal said nothing in the background.**
  After a restart, only the tab you landed on had its price history; the others ran on live
  prices alone, so their forming signals and bar-close readings stayed silent until you visited
  them. Each tab now loads its history when it starts watching in the background.
- Forming-signal lines are written to the Journal (Ctrl+Alt+Shift+J) with everything else spoken.
- **The error sound is one steady tone.** A serious error used to play two slightly different low
  tones, one in each ear, which beat against each other. It is now a single tone in the centre.
