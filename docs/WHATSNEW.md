# What's New

<!-- This file holds the CURRENT RELEASE ONLY. The section below belongs to the tag named in
     its heading; anything written after that tag goes under a NEW `## Unreleased` heading above
     it, and the previous release's section moves out (its history is already in CHANGES.md).
     Check with `git diff <lasttag> HEAD -- docs/WHATSNEW.md` before every cut — this file has
     accumulated post-tag entries under an old heading before. -->

## Unreleased

Nothing here has been heard by Cody yet; each item passed its tests.

- **Bonds on the web chart.** Pick **Bonds** to chart US Treasury yields, daily: the 3-month,
  2-year, 5-year, 10-year and 30-year. Data from the Federal Reserve Board via FRED. Not yet checked
  against the live FRED.

- **The Fed's last 2027 meeting is on 17 November, not 8 December.** The Fed moved it; the release
  calendar (Alt+E), the chart markers and the alerts now use the Fed's current list.
- **Markets pages on the website, free and without an account.** The **Macro data** page
  (`/macro`; old links to the big picture page still arrive there) says where
  interest rates and lending stand around the world, in three plain sentences and then in tables:
  eight central banks' rates and their next decision, overnight lending rates, two-year and ten-year
  government bond yields, inflation, jobs and growth in the US and the euro area with when the next
  figure comes out, two US leading indicators (the yield curve and the Sahm rule), and the dollar and oil prices. The calendar page lists, week by week, when the US
  inflation, producer price, jobs and growth figures come out and when the central banks decide, with the previous
  and the new figure in words; your own calendar app can follow it from one address. Every figure
  comes straight from its publisher, and the sources page credits each one. A page for each of
  stocks, crypto, forex, bonds and indices says what that market is, whether it is open now and when
  it next opens or closes for a holiday, the latest bond yields or euro exchange rates in words, what
  moves it, and which venues the app can trade it with. The home page now opens with the chart and
  the download, then **Global macro metrics**: six figures (the US policy rate, the 10-year yield,
  inflation, unemployment, oil and the dollar), each with its change over the year and a small line
  for those who can see it, with what changed and what is coming up. **Latest company filings**
  lists the five newest reports and news filings from 25 large companies (Apple, Microsoft, Nvidia
  and others), each linking the filing on the SEC's site, checked every hour. The website is now
  called Accessible Trader, after its address; the app keeps its name. A new accessibility
  statement says how the site and the app are tested, what is known to be missing, and how to tell
  us about a problem. The Macro data page has three
  charts (oil prices, the gap between 10-year and 2-year yields, and central bank rates), each said
  in a sentence, with its weekly figures in a table you can open, and a Listen button that plays it
  as rising and falling pitch when you press it. The figures update themselves once a day. For
  those who can see them, each market has a small icon and colour of its own.
- **The markets pages lead with the news, as headings.** Press H, or 2, on the **Markets** page to
  hear each market's key fact: "Crypto: Bitcoin is down 3.0% over 24 hours", the dollar against the
  other currencies, the 10-year Treasury yield, whether US stocks are open. Each market page starts
  with its own. The crypto page says how Bitcoin and the altcoins moved, Bitcoin's dominance and the
  whole market's value, with the ten biggest coins in a table and the Crypto Fear and Greed Index,
  checked every ten minutes. The forex page has what one US dollar bought in eleven currencies. A
  new **News** page, and **Latest headlines** on the home page, give the Federal Reserve's and the
  European Central Bank's latest press releases, each one a heading you can jump to, in their own
  words, with the latest company filings. No moving ticker: the news is there when you arrive.
- **Follow a market, and Today for you.** With a free account, the Follow button at the end of each
  market page adds that market to **Today for you**, a page with what changed, the markets you follow,
  and the releases coming up today and tomorrow (the whole week on Mondays). **Your morning email**
  settings choose which of those show, when, and in which time zone. The email itself has not
  started yet; it is off until you turn it on, and Today for you shows the same content now.
- **Easier to read links on the account pages.** In the light theme, the links and the focus outline
  on the sign-in, register and account pages were a pale gold that was hard to read on white. They
  are now dark navy, as on the rest of the website.
- **Pine Script indicators on the website.** The website's chart now runs Pine Script v5 and v6
  indicators and libraries, the same as the desktop app. Press Alt+Comma, or the Indicators button
  on the toolbar, for the **Pine Script indicators** window: paste a script, check it, save it and
  add it to the chart, with its inputs, drawings and log. Scripts run while the chart is open. C#
  indicators and strategies stay in the desktop app; on the website, Alt+S and the Go bar's STRAT say
  "The Strategies window is not on the website. Use the desktop app for it." instead of doing nothing,
  and so do API Keys and the AI analyst. As a guest, your scripts are kept only for this visit, with
  the rest of your guest setup, so a reload brings them back: the window says so above the list, and
  you hear it once, the first time you add one. Sign in to keep them.
- **Fair limits for Pine scripts, the same for everyone.** Every script, on the desktop and the
  website, can use up to 128 MB of memory, 40 different requests for other symbols and 64 plot counts,
  and one bar may take up to 500 milliseconds of processor time, the way TradingView limits them.
  Long text, maps, polylines and large matrix sums are limited too. Time limits now count only the
  script's own work, so a busy computer no longer stops a script early. A script past a limit stops
  with a spoken error that says which limit and on which line. On the website, each account keeps up
  to 50 scripts and libraries, each up to 200 kilobytes, and runs up to 5 Pine scripts on its charts
  at once. When many people load scripts at the same moment, each visitor's scripts take turns, and
  you may hear "Waiting for the server: 2 scripts ahead of yours." Live updates are never held up. A
  script that reloads its history more than 20 times a minute is slowed, and you hear for how long.
- **A long pasted script no longer drops the connection.** Pasting a script of 16 kilobytes or more
  into a source field lost the connection to the terminal, in the desktop app and on the website.
  Scripts up to a megabyte now paste normally.
- **Backtest drawdown the way TradingView measures it.** A Pine strategy backtested under
  TradingView's rules now shows and says TradingView's own maximum drawdown, as a percent and an
  amount, so it matches the Strategy Tester. Under the terminal's rules, and for Builder and C#
  strategies, the drawdown is the terminal's, measured at each bar's close, as before.
- **Backtests say when they sized from notional equity.** When a Builder strategy risks a percent
  per trade, the backtest sizes those trades from the strategy's notional equity, not the starting
  capital. The Results now say so, for example "Trades were sized from the strategy's own account size, 10,000, not from Starting Capital."
- **The status line wraps.** A long message at the bottom of the screen now wraps onto a second line
  instead of being cut off.
- **A first visit opens Bitcoin.** With no saved session, the chart opens on Bitcoin against the
  US dollar (BTC/USD) at Bitstamp, daily, loaded, on the desktop app and on the website, and you hear which chart it
  opened and that Alt+G opens another, in one sentence, with the chart focused. If you have a saved
  session it comes back as before, and the chart now has focus, so the arrows work at once. The website's old demo mode is gone.
- **Charts on the website open faster and share the load.** When someone has opened a chart
  recently, the next visitor gets the same bars at once instead of waiting for the venue, and
  the most-viewed charts are refreshed in the background before anyone waits for them. Live
  prices still come straight from the venue. Stock and forex charts share the website's data
  allowance fairly, so a busy minute no longer stops them loading for everyone.
- **One chart on the website, no sign-up needed.** The website's chart is now at one address,
  `accessibletrader.com/chart/`, for everyone; the old `/terminal/` and `/app/` addresses lead
  there. Without an account you are a guest with the same markets, timeframes, indicators, drawing
  tools, paper trading and spoken alerts as an account, instead of the old demo's few symbols and
  two timeframes. You hear that you are a guest once, when you arrive, in the same sentence as the chart that
  opened. In the Go bar, a venue that only the desktop app offers is named: "Coinbase is not on the
  website. Use the desktop app for it." A guest's setup lasts the
  visit: it survives a reload, closing your browser ends it, and the server deletes it about two
  hours after you close the chart. Settings (F12), General has an Account group: Sign in and Create a free
  account for a guest, Your account and Sign out when signed in, with the same links at the foot of
  the page. An account adds a saved setup, alerts by email, Telegram or webhook, your own data files
  and the leaderboard. When the website is busy, a new guest is taken to the sign-in page and told
  so. Pine Script and custom indicators stay in the desktop app for now.
- **Links in dialogs are easier to see.** On dark themes, links in Settings, Alert delivery, My
  Data and the About tab were dark blue on a dark panel. They now use the theme's text colour,
  underlined, and show the same focus outline as buttons when you Tab to them.
- **Pine scripts can read another symbol.** A Pine indicator on a chart that asks for another
  symbol, such as the daily close of ETHUSDT on a BTCUSDT chart, now gets it: from the venue the
  script names if you have it connected, otherwise from the chart's venue, otherwise from any other
  connected venue that lists it. Its bars load in the background and line up with the chart's by
  time. The first time it reads one, you hear which venue answered, for example "RSI compare reads
  ETHUSDT from Binance."; charts in other tabs write it to the Journal instead, and you hear it
  when you switch to that tab: "Earlier, RSI compare read ETHUSDT from Binance." If no connected
  venue has it, you hear where the terminal looked. Strategies and backtests still read the chart's
  own symbol only.
- **Pine scripts can convert currencies.** A request with `currency=` now converts prices
  (not volume) instead of stopping, and `request.currency_rate` gives the rate. The rate is the
  previous day's close of a currency pair from your connected venues, and you hear which venue
  gave it. If no venue lists a pair, you hear what to connect.
- **Check names the other symbols a Pine script reads.** Checking a script that reads another
  symbol or converts a currency now says so, for example "reads 2 other symbols, converts to EUR,
  listed under Other symbols and rates. Ready to add.", and the Check result lists each symbol and
  each currency rate under that heading.
- **Pine strategies can read their own statistics.** A Pine strategy can now use the rest of
  TradingView's strategy values: its largest drawdown and run-up and their percents, average
  trades, each trade's run-up, drawdown and profit percent, the liquidation price and the default
  order size. Checked against TradingView on every bar of two test strategies. Backtests under
  TradingView's rules also match it in six more places, such as which trades a close takes first
  (`close_entries_rule`, now including "ANY") and how a percent of equity order counts commission.
- **Pine strategy backtests no longer stop part way on a busy computer, and say so when they do
  stop.** Each bar of a backtest used to have a tenth of a second, the limit for a live chart
  update, so a moment's pause could end the run early with fewer trades; each bar now has up to 5
  seconds. A script that does stop on an error or a limit says "Backtest stopped early on bar 8."
  instead of "Backtest complete.", and its open trade is closed there instead of running on to the
  end of the data.
- **Pine strategy backtests match TradingView in more cases.** Seven more test strategies were
  checked against TradingView's own trade lists and plotted statistics: entries that fill partway
  through a bar, orders processed on the close, limit orders against a position, commission per
  order, per contract and as a percent, slippage, and `strategy.default_entry_qty`. Every closed
  trade now agrees, and so does every plotted value except one: the largest run-up percent after
  the account has fallen below zero.
- **Backtest a Pine Script strategy in the Strategies window.** The Pine Script tab (Alt+S) now
  keeps a list of your Pine strategies: paste one, Save it, choose it again later, or Delete it. Run
  backtest runs the strategy in the box over the bars on the chart, with TradingView's fill rules or
  this terminal's, and says one sentence: trades, percent profitable, net profit and the largest
  drawdown. The results list the same numbers, any notes (such as an entry skipped for not enough
  funds) and the trade log. Capital, size and costs come from the script's own `strategy()` line.
  The tick size is estimated from the chart's prices. It is a backtest only; a Pine strategy does
  not trade yet. Moving away from, or closing the window with, unsaved Pine text asks first: Save
  and continue, Discard changes, or Cancel. Notes are not spoken, so the sentence ends with how
  many there are ("1 note."). The backtest knows the chart's symbol, so `syminfo` reads it. A
  strategy that asks for its results in another currency (`currency = currency.USD` on a USDT
  chart) is not converted, and a note says so.
- **Builder forms point at the field to fix.** Apply with a bad number in a Strategies form now
  moves to that field, which is marked invalid with the error as its description, and fields the
  form needs are marked required. The Builder's Starting Capital says what it is for, and its
  drawdown is labelled "including open trades". In both saved lists, Down arrow or Enter on a
  freshly opened window now chooses the first strategy; Down used to skip it.
- **Pine Script libraries.** A Pine script that imports a library now runs once you add that
  library: the Pine Script tab of Custom indicators (Alt+Comma) has a Pine libraries section where
  you paste a library's source under the path scripts import it by, such as `LuxAlgo/MathHelpers/2`.
  Each library is listed with what it offers and which of your scripts use it. A script whose
  library is missing says so when you Check it, and offers a Fill in button for the path. Replacing
  or deleting a library reloads the scripts that import it and recalculates their charts.
  TradingView's own `ta` library runs and gives TradingView's values, and scripts written in
  TradingView's own style (such as `// @version=6` with a space) now check.
- **A Pine Script indicator's alerts can be set.** In the alerts manager (Alt+J), each
  `alertcondition` is offered as "Is true" with its message, and a script's `alert()` calls as
  "Any alert() call", said in the script's own words as often as the script asks. A call made on
  every price update says the same message at most once every 10 seconds on each chart, then
  says how many times it repeated, for example "Price 102. Repeated 9 more times."
- **Pine Script indicators can ask for a higher timeframe.** `request.security` now works for the
  chart's own symbol at the chart's timeframe or a higher one, such as the daily close or a weekly
  average on a 4-hour chart, following TradingView's rules for `lookahead` and `gaps`. Daily,
  weekly and monthly requests reach back before the chart's first bar, as on TradingView: the
  terminal fetches those bars from the chart's venue, so a 200-day average on an hourly chart has
  its values from the start. Intraday higher timeframes, such as 4 hours on a 1-hour chart, start
  where the chart starts, as they do on TradingView.
  Heikin Ashi
  requests (`ticker.heikinashi`, common in Heikin Ashi strategies) work too, and the other
  `ticker` functions build ids as TradingView does. Lower timeframes work as well:
  `request.security_lower_tf` gives each bar the values of the smaller bars inside it, such as the
  twelve 5-minute closes in an hour, fetched from the chart's venue in the background. They reach
  back 5,000 smaller bars, so the oldest bars of a long chart have none. Strategies cannot use lower
  timeframes yet and say so. As on TradingView, a request inside an `if` or a function is worked out
  on every bar, not only on the bars where the script reaches it, so its averages match TradingView's.
- **Pine Script drawings are shown and heard.** Scripts that draw lines, labels, boxes, fills between
  lines, polylines and tables now run, with TradingView's limits on how many each script keeps, and
  their drawings are on the chart in the script's colours. With the script focused, arrowing onto a
  bar reads its labels, the detail key also reads the nearest lines and boxes, and a new label is
  said when its bar closes. Script drawings (Alt+Y) lists everything a script drew in tables, one
  tab per kind; Enter on a name takes you to its bar. Ctrl+Alt+T opens a script's own tables as
  real tables you can read cell by cell. Only what stood when the last bar closed is read, so
  nothing is said and then taken back.

## 2.19.0: the terminal updates itself, a Strategies window, and Pine Script indicators

Released 2026-12-25. Cody tried the new Strategies window before the release ("works good"). The
updater passed a full test on Linux, where 2.19.0 updated itself to a test 2.19.1, but nobody has
heard it yet, and the Windows and Mac update paths have not been tried at all. Everything else here
is checked by automated tests only. The downloads still carry .NET 10.0.16; on Windows the app still
asks for the .NET 10 Desktop Runtime 10.0.16 or later.

- **From the next version on, the downloaded terminal updates itself.** This update had to be
  installed by hand; the next one will not. Once an hour the terminal asks the Accessible Trader
  website whether there is a newer version. When there is, you hear a short chime, the new
  **Update** sound in the Sound designer (it is an interface earcon, so turning interface earcons
  off or Shift+F3 silences it). If the terminal is open, an update window offers Download update,
  Not now and Skip version; it waits until you stop typing. If the browser is closed, you get a
  desktop notification instead. Download update asks first, then downloads, checks the file's
  signature, installs and opens the terminal again. A browser tab you had open says the
  connection was lost, then, for example, "Updated to version 2.19.1. Reloading.", and reloads by
  itself a few seconds later. When it is back you hear "Accessible Trader 2.19.1 is installed.",
  or, if the update did not finish, which version you still have. A full disk is named as the
  reason when it is one. Settings (F12) has a new **Updates** tab with Check now and a checkbox to
  turn the hourly check off; once a newer version is known it also has Download and install and
  Skip version, and a skipped version gets a Stop skipping button. On the Mac app the button opens
  the download page instead. The check sends your version number, which kind of download you
  have and, like any web request, your IP address; when a newer version exists, the terminal also
  fetches that version's signed file list from GitHub, where the downloads are kept. The website
  and the demo do not update themselves and have no Updates tab.
- **On the website, open tabs reload themselves after an update.** When the website's terminal is
  updated, a tab you have open says "Updated to version 2.19.0. Reloading." and comes back on its
  own.
- **A new Strategies window (Alt+S), in the downloaded app.** It has tabs for Builder, Pine Script,
  C#, Running and Strategy Lab. Saved strategies are one list, kept as outlines: the first time
  2.19.0 starts, your old strategies file is copied untouched to `strategies.pre-outline.json` and
  then converted. A strategy that cannot be converted is still listed, marked "Not migrated", and
  says why. If you go back to an older version, it sets the new file aside; your old strategies
  are in `strategies.pre-outline.json`. You can edit the outline in the window: every line reads
  as a sentence, Enter opens its form, Add buttons add conditions, entries, exits and limits,
  Alt+Up and Alt+Down move a line, Ctrl+Z undoes, F8 jumps to the next problem, and Read outline
  speaks the whole strategy. Closing or switching away with unsaved edits asks first. Starting a
  strategy that places orders by itself asks first, and so does Delete. A strategy with more than
  one entry can now be started and tested from the window, and it starts again with the app if it
  was running. Export selected strategy or Export all strategies on the Builder tab gives you the
  file text to copy or save, to move strategies to another copy of the app; files from before
  still import. The Pine Script tab checks a pasted Pine strategy, but running one from the window
  is not built yet. A stop or stop-limit entry cannot run live yet. The website and the demo do
  not have the Strategies window.
- **Daily loss and drawdown limits, in backtests.** An outline's Limits section can now hold a max
  daily loss and a max drawdown halt, and a Pine strategy's `strategy.risk.max_intraday_loss` and
  `strategy.risk.max_drawdown` work the same way. When the daily loss limit is reached, the
  position is closed and the strategy takes no more entries until the next day; the day is the
  market's own day (New York for a US stock), and an open trade's loss counts. When the drawdown
  limit is reached, it stops for the rest of the run; only closed trades count, as on TradingView.
  A live strategy does not apply these limits, or the wait after a loss and the trades a day
  limit, and says so when it starts.
- **Backtests size trades from the strategy, not your account.** A backtest no longer takes its
  size from a connected exchange account's equity. Backtest results also note that live stops and
  targets are sent as market orders at bar close, not left resting at the exchange.
- **Custom indicators is one window for Pine Script and C#, in the downloaded app.** Alt+Comma
  opens it on the tab you used last, Pine Script the first time. Each tab has a saved list with
  Open, New, Import and Export, one source field, Check, Save, Add to chart, Delete and View log,
  and a warning before you lose unsaved changes. Import checks a file and saves it at once. A C#
  file asks first, because importing C# runs it: focus starts on Cancel. Unsaved edits on one tab
  are kept when you switch to the other, and closing the window asks about them. A script with
  problems is not saved. Alt+A lists every saved or imported custom indicator. The old "Transpile
  from Pine Script v5" box and the JSON paste box are gone; use Import for a .atpkg file. The Mac
  app cannot compile C#: its C# tab is an editor only. The website and the demo do not have this
  window.
- **Pine Script indicators can be pasted in and run on a chart.** Paste, press Check, fix problems
  with F8 and Shift+F8, then Save to keep it without a chart or Add to chart to use it. A script
  that asks for inputs when you add it opens "Set Pine inputs". Saved scripts stay in the list and
  in the Add indicator dialog after a restart. The Go bar command PINE opens the Pine Script tab
  ready to paste. A Pine Script indicator's inputs have their own **Inputs** tab in Properties:
  numbers, checkboxes, choices, colours, sources, timeframes, symbols, sessions, prices, times in
  UTC and text, grouped and described, checked as you change them, with Reset for each input and
  "Reset all inputs". Save says "Not applied." and why when a field is wrong, or "{Name}
  recalculated." once the new values are in. A deleted or broken Pine Script indicator stays on
  its charts marked "(not running)", so nothing you set is lost.
- **Saved C# indicators come back after a restart.** A C# indicator that was on a chart no longer
  goes missing when you reopen the terminal. One that cannot load stays in the list, marked not
  running with the reason. A C# script imported before but never run says "not running: Open it
  and press Save to run it".
- **Ctrl+V, Ctrl+C, Ctrl+A, Ctrl+Z and the other editing keys work in text fields.** On Windows and
  Linux the terminal used to swallow them, so you could not paste a script with Ctrl+V, select
  all, undo or move by word. They now belong to the field. Shortcuts with Alt, Escape and the
  function keys still work from a field. Mac was not affected.
- **Headlines are now drawn on the chart.** Each bar with a news headline gets a small triangle
  under it, filled when a headline is important and hollow otherwise, so someone looking at the
  chart with you can see where the news landed. Nothing you hear changed. To turn them off:
  Settings, Appearance, "Draw headline markers". They are not drawn on Renko and the other brick
  charts.
- **The NEWS list survives a restart.** The headlines you had (up to 3,000, from the last 35 days)
  are still in the Go bar's NEWS list after you close and reopen the terminal. Bringing the saved
  list back reads nothing out.
- **The chart you are on now says its name when a bar closes.** Other tabs already started their
  bar close with the chart, as in "ETHUSDT 4h: close ...", but the tab you were on did not. Now it
  does too: "BTCUSDT 1h: close 95,000.00 at 14:00. New bar: Open 95,010.00 at 15:00." Renko, range
  bars, line break, point and figure and Kagi lead the same way, as in "BTCUSDT 1h: new up brick,
  95,000.00 to 95,500.00"; Kagi says "new up line" and point and figure "up column".
- **Tab rows are one Tab stop.** In the Strategies, Properties, Trading Dashboard, Watchlist, Level
  Report and Asset Dossier windows, Tab stops once on the row of tabs, and the arrow keys move
  between them. When you arrow to a tab, it is already announced as selected.
- **Exit no longer takes 30 seconds when a browser tab is open.** Closing the terminal from the
  tray, with Ctrl+C or for an update used to wait 30 seconds whenever a tab was connected. It now
  stops at once.
- **Plugins from other people: AssetFeed is listed.** AssetFeed's plugin adds daily mood, mentions
  and buzz charts for a stock or coin, from what people say online. It is made by AssetFeed, needs
  your own AssetFeed key, and is trusted in Settings, Plugins like any plugin. The manual's
  Plugins section says where to get it, its fingerprint and what it sends. Plugins built for
  2.18.0 keep working in 2.19.0.
- **Smaller fixes.**
  - The missing API key sentence at startup no longer cuts off speech; it waits its turn.
  - Context menus say their names: "Chart actions menu opened" instead of "ChartContextMenu
    dialog opened", and "Drawing actions menu" for a drawing's.
  - The theme editor's colours work by ear: each is a list of named colours plus a hex field, as
    in the Properties dialog, instead of the browser's own colour chooser.
  - No more "dash" read out in Settings options and search results.
  - Release dates through 2027: the CPI, jobs, PPI and GDP countdowns have their dates for all of
    2027. The stored dates used to end on 23 December 2026, so without a FRED key the countdowns
    went quiet.
  - The manual and the quick start guide were checked against the app and brought up to date.
- **For C# strategy authors, in backtests.**
  - A limit signal now waits at its price. It used to be filled as a market order at the next
    open. A buy limit fills when a bar's low touches it (at the open if the bar opens below it), a
    sell limit when the high touches it; a limit fill pays commission only. If the market never
    reaches the price, there is no trade. A stop entry waits for its price and then fills like a
    market order. Backtests of such scripts will show different trades than before.
  - `OnOrderFilled` is now called in backtests, and live for orders placed in this session, so
    position sizers that learn from fills (Kelly and others) start from the first trade. Stops and
    targets that fire at the exchange are not reported to it.
  - A strategy that sends the same exit again every bar no longer loses its moved stop: an ATR
    trail keeps its ratchet, and a stop moved to break-even by the first target stays there.
  - Live Auto mode refuses a strategy that adds to a position: one allowed more than one entry at
    a time starts in Suggestion mode and says so. Backtests still run it.
