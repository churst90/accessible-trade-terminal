# What's New

<!-- This file holds the CURRENT RELEASE ONLY. The section below belongs to the tag named in
     its heading; anything written after that tag goes under a NEW `## Unreleased` heading above
     it, and the previous release's section moves out (its history is already in CHANGES.md).
     Check with `git diff <lasttag> HEAD -- docs/WHATSNEW.md` before every cut — this file has
     accumulated post-tag entries under an old heading before. -->

## 2.20.0: one terminal on the website for everyone, Pine Script there too, and the markets pages

Released 2026-12-28. Cody tried the markets pages before the release, on a preview; nothing else
here has been heard yet, and each item passed its tests. The downloads still carry .NET 10.0.16; on
Windows the app still asks for the .NET 10 Desktop Runtime 10.0.16 or later. If you have 2.19.0,
this is the first version it can install for you: you hear the Update chime within the hour.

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
  stocks, crypto, forex, commodities, bonds and indices says what that market is, whether it is open now and when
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
- **The markets pages lead with the news, as headings.** Press H, or 3, under the home page's
  **Market snapshot** to hear each market's key fact, each heading a link to that market's page:
  "Crypto: Bitcoin is down 3.0% over 24 hours", the dollar against the other currencies, the 10-year
  Treasury yield, whether US stocks are open. Each market page starts with its own. The crypto page says how Bitcoin and the altcoins moved, Bitcoin's dominance and the
  whole market's value, with the ten biggest coins in a table and the Crypto Fear and Greed Index,
  checked every ten minutes. The forex page has what one US dollar bought in eleven currencies. Each
  market page ends with **Latest news**: each story a heading whose link is the headline, with the
  publisher, the date and the publisher's own short summary, from Yahoo Finance, CoinDesk, The Block,
  Decrypt, FXStreet, MarketWatch, CNBC, the Federal Reserve, the ECB and the BEA, checked every hour.
  No moving ticker: the news is there when you arrive.
- **Stock, fund and gold prices.** The **Stocks** page leads with how many of twelve large companies
  (Apple, Microsoft, Nvidia, Tesla, Amazon, MicroStrategy and others) are up today, the strongest and
  weakest, with a table of their prices. **Indices** does the same for the S&P 500, Nasdaq, Dow and
  Russell funds and the eleven sector funds. A new **Commodities** page has the gold price, six
  commodity funds (gold, silver, oil, natural gas, copper and farm goods), the day's oil prices from
  the US Energy Information Administration, and its own commodity news. Prices are checked hourly
  while the US market is open, and once after it closes.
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
  `accessibletrader.com/terminal/`, for everyone; the old `/chart/` and `/app/` addresses lead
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
  so. C# custom indicators and strategies stay in the desktop app.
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
