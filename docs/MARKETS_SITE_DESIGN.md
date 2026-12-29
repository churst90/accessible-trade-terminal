# Markets on the website: the big picture, market pages, calendar and a morning email

Agreed with Cody on 2026-12-27 ("write all of this down ... then begin building this as we just
described"). This file is the record of that discussion and the plan built from it. Progress is
logged at the end. The website changes go live only at a release, with the VPS deploy and Cody's go.

## Why

Trading sites that sell their own terminals usually wrap it in a member area: dashboards, tiles,
heatmaps, widgets. For blind traders those are often the least usable part. What Accessible Trader
can offer instead is a site that is fast to read with a screen reader: plain pages, good headings,
tables that read properly, and figures already put into words. That gives people a reason to visit
the site every day, not only to download the app, and it brings visitors from search engines (about
100 to 125 views a week in December 2026).

## The rule for what is public

**Anything you can read is public. Anything that does something for you needs a (free) account.**
A sign-in wall in front of plain information turns away curious people and hides the pages from
search engines.

Public (no account):
- the big picture of global economic conditions, front and centre;
- the market pages (stocks, crypto, forex, bonds, indices; commodities added 2026-12-28);
- the economic calendar, with a subscribable calendar file (.ics);
- Fed and other central bank meeting dates, market hours and holidays;
- SEC filings (public domain);
- research and learning: Strategy Lab write-ups, a glossary, how to read a chart by ear;
- the leaderboard (Cody's earlier decision: it stays visible).

Account (free):
- anything tied to you: "Follow this market", reminders before a release, alerts when a central
  bank you follow changes its rate;
- the morning email, built from your own choices;
- the "Today for you" page (the same content as your email);
- anything that costs us per visitor (live prices, screeners, more chart data).

Nowhere, account or not:
- consensus forecasts (licensed from Bloomberg, Reuters, Investing.com): we show previous and actual
  and say in words what a surprise would mean;
- prices or charts copied from TradingView or other sites;
- headlines from paid feeds (Finnhub works in the terminal because each user brings a key);
- buy or sell signals (advice, which is regulated). The pages describe conditions; they never predict.

## The pages

Every page in this section uses the same headings in the same order, so a screen reader user learns
the layout once and jumps straight to what they want. Each section starts with one sentence in words,
then a table where there are numbers (caption, column headers, row headers). Every figure says its
date. No charts that carry meaning without a table and words.

### Home page (decided: "Today in the markets", right after the hero)

**Changed 2026-12-27 (Cody):** the home page moves from selling the product to showing it working.
See "Look and feel" below for the new order; this section's "Today in the markets" stays as written.
Originally: the hero (what Accessible Trader is, Open the chart, Download) came first. Straight after
it, a short section **Today in the markets** with only what changes and catches attention, never tables:

1. **The big picture in three sentences** (the same three as the big picture page).
2. **What changed:** up to three one-sentence items, only things that changed in the last day, each
   linking to its page. Chosen by fixed rules in this priority order:
   - a central bank changed its policy rate;
   - a US release came out (its actual figure, from the calendar);
   - the US or euro area yield curve turned inverted or turned back to normal;
   - an overnight lending rate moved 0.10 points or more in a day;
   - the Chicago Fed's financial conditions index crossed zero (looser or tighter than average);
   - oil moved 5% or more in a day;
   - the Fed's broad dollar index moved 1% or more in a day.
   With nothing to report it says "No big changes since yesterday."
3. **Coming up:** the next two major releases or central bank meetings, with day and time
   (US Eastern and UTC).
4. Links: The big picture, All markets, Calendar. A line "Figures as of <date>. Sources" links the
   credits page.

### Markets (`/markets`)

A short hub: the big picture's three sentences with a link to the full page; the five markets as a
list of links, each with one line saying what that market is; the next three calendar items with a
link to the calendar. Added to the site's navigation as **Markets**, after Home.

Decided 2026-12-27 (accessibility lead): the hub waited for the market pages, and is built with
them (`includes/markets.php`): h1 **Markets** with no kicker and a lead; h2 **The five markets**, a
list where each item is the market's name as the link and one line after it in the same item (a
colon, never a dash); then the home band's include itself (no drift); then h2 **More on the
markets** with "See the big picture", "Full economic calendar" and "Data sources and credits". No
"On this page" list: the page is short. The nav item **Markets** goes to `/markets` once deployed.

### Macro data (`/macro`, was the big picture at `/big-picture`)

**Renamed 2026-12-28 (Cody: he did not like "big picture").** The page is "Macro data", title "Bonds, yields, inflation and leading indicators: US and global macro data - Accessible Trader". `/big-picture` answers 301 to `/macro` and the browser keeps the fragment; every section id stays, the `bp-` ones included. The three sentences keep their wording rules below.

Global economic conditions, the biggest leading indicators in Cody's view. Fixed headings:

1. **The big picture in three sentences.** Built from rules, not opinion, in a fixed order: where
   central banks are heading (how many of the eight cut, raised or held at their last move); what
   overnight lending in the US did this month; how loose or tight financial conditions are. Example:
   "Most large central banks are cutting rates. Overnight lending in the US got cheaper this month.
   US financial conditions are looser than usual."
2. **Central bank rates:** the Fed, ECB, Bank of England, Bank of Japan, Bank of Canada, Reserve
   Bank of Australia, Swiss National Bank, People's Bank of China. Each row: the rate, the last
   change (date and size), the next meeting.
3. **Interbank and overnight lending:** SOFR and the effective Fed funds rate (New York Fed), €STR
   (ECB), SONIA (Bank of England), TONA (Bank of Japan), CORRA (Bank of Canada) and SARON (SNB) where
   their terms allow. LIBOR, the old interbank rate, ended in 2023; these overnight rates replaced it.
4. **Yield curves:** US Treasury and euro area. The 2-year and 10-year, the gap between them, and
   whether the curve is inverted and since when.
5. **Inflation, jobs and growth** in the major economies: the latest figure, the previous one, and
   when the next comes out (links to the calendar).
6. **Leading indicators:** the OECD's composite leading indicators per country, the Chicago Fed's
   National Financial Conditions Index, the St. Louis Fed's Financial Stress Index (if its terms
   allow outside FRED).
7. **The dollar and oil:** the Federal Reserve's broad dollar index and the US Energy Information
   Administration's WTI and Brent prices.

Not shown, because they are licensed: ISM and S&P Global PMIs, the Conference Board's Leading
Economic Index, ICE's US Dollar Index (DXY), the ICE BofA credit spreads on FRED, S&P and Dow Jones
index levels. Each figure comes straight from the agency that publishes it, not through FRED, since
FRED passes on each source's own terms.

Sections 5 and 6 as built (decided 2026-12-27, my call within Cody's "you decide"; no source here
needs permission or a key):

- **Section 5, Inflation, jobs and growth:** three tables (h3 Inflation, Jobs, Growth), one row per
  figure with the economy in its row header ("US unemployment rate", "Euro area unemployment rate"),
  columns Latest, Previous, Next release. Every cell names its month or quarter ("2.7% in the year to
  November 2026"), so no As of column is needed and an old figure can never pass for a new one.
  US: the Bureau of Labor Statistics' public API without a key (version 1: 25 requests a day, one
  request per series, about three years back): consumer prices all items and core, not seasonally
  adjusted (the usual year-on-year headline, worked out from the index 12 months apart), the
  unemployment rate and nonfarm payrolls (the month's change, seasonally adjusted). A month BLS
  marks "-" (October 2025, not collected in the shutdown) has no figure, so a change that needs it
  says "Not available", never a figure from a different month. US growth (GDP) comes from the
  shipped US events seed until a BEA key exists, with the same rule as the calendar: the latest
  release past, its figure only if the seed has one, else "See the Bureau of Economic Analysis".
  Euro area: Eurostat (no key): inflation (HICP, annual rate), unemployment, and growth (GDP, change on
  the previous quarter, which is NOT annualised; the US figure is, and a paragraph above the table
  says so). The Eurostat reader takes only a response holding exactly one series (every dimension
  but time fixed); anything else reads as no figures, so a query that turns out wrong shows "Not
  available", never someone else's figure. Next release: from the US events seed for the US (a link
  to that day in the calendar when it is within the calendar's four weeks); "Not listed yet" for the
  euro area (no Eurostat release calendar is read).
- **Section 6, Leading indicators:** what is public domain and can be worked out here: the US yield
  curve's 10-year minus 3-month gap (from the Treasury file already read; the gap most often watched
  for recessions), and the Sahm rule (the 3-month average of US unemployment minus its lowest
  3-month average in the previous 12 months; 0.50 percentage points or more has marked the start of
  past US recessions). One table: Indicator, Latest, Reading, As of. Then a paragraph that the
  Chicago Fed's National Financial Conditions Index will be added if the Chicago Fed allows it (the
  OECD and St. Louis Fed indicators stay out while their terms are unclear), and the h3 "How well
  do these lead" note.
- **Home page:** what changes and catches attention, nothing else. A new US inflation or jobs figure
  joins "What changed" on its release day (priority 2, after a central bank's rate): "US inflation was
  2.7% in the year to November, down from 3.0%", linking to `big-picture#inflation-jobs-growth`.
  Tables, the euro area figures and the leading indicators stay on the big picture page; market
  detail stays on the market pages.

Details settled while building sections 5 and 6 (2026-12-27):

- **Requests.** BLS version 1, one GET per series (CPI all items `CUUR0000SA0`, core `CUUR0000SA0L1E`,
  unemployment `LNS14000000`, payrolls `CES0000000001`): 4 of its 25 a day. Eurostat: `prc_hicp_minr`
  (only the area fixed in the query; the annual rate `RCH_A` and all items, `CP00` or `TOTAL` under
  `coicop` or `coicop18`, are picked from the answer, since which name the dataset uses is not
  confirmed), `une_rt_m` (seasonally adjusted, all ages, both sexes, percent of the labour force) and
  `namq_10_gdp` (chain-linked volumes, change on the previous quarter, seasonally and calendar
  adjusted). The area is `EA21`, the euro area since Bulgaria joined on 1 January 2026; a query for
  `EA20` answered with an empty area on 2026-12-27. **The three Eurostat queries have never been
  answered with figures here**: the tests read hand-made answers in the shape of the real one, and the
  first live fetch is the check (once per publisher, 2026-12-28).
- **Dates.** A monthly figure is filed under the first of its month and a quarterly one under the first
  day of its quarter; the credits page says "November 2026" or "Third quarter of 2026" for them
  (`MarketsSources.PeriodOf`), not the first of the month.
- **Year on year** (US prices) is the index against the same month a year before, so October 2026 has
  no figure (October 2025 was not collected) and its cell says "Not available for October 2026".
  Payrolls are the month's change in the level, so November 2025 (needing October 2025) has none.
- **The Sahm rule** uses only the three-month averages whose three months all exist, and needs at least
  9 of the 12 earlier ones (a missing month takes out at most three). Without the newest three months,
  or with fewer than 9 averages, the row says "Not available". It is rounded to two decimals and read
  against 0.50.
- **US growth** is credited to the Bureau of Economic Analysis only while the row shows a seed figure
  (the row's latest or previous); otherwise BEA is not on the credits page.
- **Home page.** A CPI or jobs release is "What changed" news on its day only once BLS's newest month is
  the month it reports (November for a December release): fetched before the release, nothing is said
  rather than last month's figure passed off as new.
- **Credits for kept figures** (fixed the same day): a publisher whose request failed keeps its earlier
  figures, and now keeps their date and credit too, so the table still credits what it shows.

An honest note on the page: how well these indicators lead is mixed (the US curve inverted in 2022
and the expected recession did not come on that schedule). Later, the Strategy Lab tests how much
each one actually led markets, and that becomes a research page nobody else has.

### The market pages (`/stocks`, `/crypto`, `/forex`, `/bonds`, `/indices`; `/commodities` from 2026-12-28)

Fixed headings on each (names and ids final, see "How the market pages are built" below): **What it
is**, **Today in words**, **Hours and holidays**, **What moves it**, **Trading it in Accessible Trade
Terminal**, **Words to know**, and a seventh, **Follow this market** (it feeds Today for you and the
morning email). Signed out, it has links to sign in or create an account, which come back to it.

What "Today" can say differs by market, and the pages do not pretend otherwise:
- **Bonds:** the best one. US Treasury yields are public domain: "The 10-year yield is 4.21%, up
  0.05 since yesterday. The 2-year is 3.95%. Long rates are above short ones, the normal shape."
- **Forex:** daily, not live: the Fed's and the ECB's daily reference rates ("the euro ended
  yesterday at 1.08 dollars").
- **Crypto:** a daily closing price only if Bitstamp's and Kraken's terms allow it (being checked).
- **Stocks:** no prices on public pages. Hours, holidays, the releases that move it, SEC filings.
- **Indices:** what each index is, what is in it and what moves it; no levels (S&P Dow Jones Indices
  licenses them). The chart link lets people look for themselves.

Pages for single things (Bitcoin, the euro, one company) wait until these five show whether people
use them.

#### How the market pages are built (decided 2026-12-27, before markup; built the same day)

One include (`includes/market.php`) draws all five from one fixed outline, so a screen reader user
who learns one page knows them all. Each page file (`includes/stocks.php` and so on) only sets
`$market`. The outline, from the accessibility lead's before-markup review:

- Kicker "Markets", h1 the market's name, a lead sentence; then the site's "On this page" list
  (`nav.page-toc`), drawn from the same array as the h2s so the two cannot drift.
- h2s with fixed ids, same order on every page: **What it is** (`what-it-is`), **Today in words**
  (`today`), **Hours and holidays** (`hours`), **What moves it** (`what-moves-it`), **Trading it in
  Accessible Trade Terminal** (`trading-it`), **Words to know** (`words-to-know`). "Terms" was the
  first name; it clashes with the site's Terms of use page, so **Words to know**. When the figures
  are more than two days old, the Today heading on forex and bonds says **Latest figures** (the id
  stays `today`). An empty section keeps its heading and says why in a sentence.
- h3s: **Coming up** inside Today (the home band's markup, from one shared partial
  `includes/markets-coming-up.php`, left out when empty, at most two items); **In the desktop app**
  and **On the website** inside Trading it.
- The words that never change (what it is, what moves it, the venues, the words to know) live in
  `market.php`; everything dated comes from the chart server in `/terminal/api/markets` as `markets`
  (`MarketsMarketPages` in Core), already in words. The clock sentences (open now, next open) are
  worked out per request from the real clock, not from the 22:30 UTC snapshot.

What each section holds:

- **Today in words**, every figure dated (the snapshot is built at 22:30 UTC, after the US close, so
  a sentence names its day rather than "today"):
  - Bonds: the US 10-year Treasury yield on its newest day and its move from the day before in
    percentage points; the 2-year and 3-month yields when dated the same day; the curve's shape
    (`BigPictureWording.YieldCurve`); the euro area's AAA 10-year (ECB). With no figures, the page
    says the figures are not available.
  - Forex: whether the currency market is open now or when it opens again; the ECB's euro reference
    rates for the US dollar, pound, yen and Swiss franc on their newest day (a rate missing that day
    is left out, never shown from an older day), the euro's move against the dollar, and the Fed's
    broad dollar index. `ecb-exr` is a new request to the ECB we already credit; **the reader is
    tested on a hand-made file only; its first live answer (2026-12-28) is the check.**
  - Stocks and indices: whether US stock markets are open now, or when they next open (skipping
    weekends and holidays), in US Eastern with UTC. No prices or index levels (licensed), and the
    page says so.
  - Crypto: crypto markets trade every day, around the clock; no prices on this page until
    Bitstamp's or Kraken's terms allow it.
  - Coming up: stocks, crypto and indices the next two high-importance US releases; forex and bonds
    the central banks' decisions too.
  - Credits: only the publishers whose sentences are on the page, then one "Data sources and
    credits" link, at the end of Today.
- **Hours and holidays**: stocks and indices give regular hours in US Eastern and UTC, and when the
  US clocks change within three weeks, the UTC times from the first trading day after the change.
  Then a table, as the calendar's (scroll box named by its caption, Day as the row header with a
  `time` element, then Holiday): the next six weekdays US stock markets are closed, with the
  exchange's names and "(observed)" when a fixed-date holiday is kept on another day. A Saturday New
  Year's Day closes no day (NYSE trades on 31 December). **Early closes are not listed**: no rule
  has been checked against the exchange's published list, so the page says early closes exist (1:00
  p.m. US Eastern) and links "New York Stock Exchange holidays and trading hours". Bonds: in words,
  with the link "SIFMA holiday recommendations", no list of our own. Forex: 5 p.m. US Eastern Sunday
  to 5 p.m. Friday with UTC, thin around Christmas and New Year. Crypto: never closes; a venue can
  pause for maintenance.
- **What moves it**: a short list; each link names its target ("Central bank rates", "Yield curves",
  "Inflation, jobs and growth", "The dollar" to the big picture's sections; "full economic
  calendar" to `/calendar`, lower case inside a sentence; "Full economic calendar" in link lists).
- **Trading it in Accessible Trade Terminal**: In the desktop app, the venues from the plugins'
  declared market types, data-only providers marked "charts and data only", and a restriction note
  inline in brackets where a venue does not serve everyone (Hyperliquid: the United States and
  Ontario, from its plugin; MEXC: not officially available in the United States, from its plugin;
  Binance.com: not available in the United States). Kalshi is left out (prediction markets). On the
  website, what the chart shows without an account: crypto live from Binance, Bitstamp, Kraken and
  MEXC, history from Gemini and Kraken Futures; stocks and currencies from Twelve Data, history
  only; then "Use the Go bar to pick a market." and the link "Open the chart, which starts on
  Bitcoin" (the chart has no symbol in its address). Indices and bonds: "The chart on this website
  does not show indices (bonds). The desktop app does." and the link "Download Accessible Trade
  Terminal for the desktop" (`DemoPolicy` has no Index or Bonds market).
- **Words to know**: an intro sentence, then a definition list (`dl.mk-source`), the full term with
  any abbreviation after it ("Basis point (bp)"). The intro says "Words you may meet on this page
  and on the chart.": some terms (bid and ask, stablecoin) are for the chart, not this page.
- Wording: currencies in words ("Japanese yen"), never a pair code in running text ("written
  EUR/USD" only inside a definition); "percentage points" for changes in rates. **"%" is kept**
  (the lead suggested "percent"): every other markets page uses it and screen readers say
  "percent", so one spelling across the site.
- Titles say what the page holds, for tab and history lists: "Stocks: hours, holidays and what
  moves them", "Crypto: what it is and what moves it", "Forex: euro rates, hours and what moves
  currencies", "Bonds: yields, the yield curve and what moves them", "Indices: hours, holidays and
  what moves them", "Markets: stocks, crypto, forex, bonds and indices" (the layout adds the site
  name); each has its own meta description and a sitemap entry.
- After review (accessibility lead, 2026-12-27): no must items. Fixed: the Words to know intro
  (above); "CFDs" written as "contracts that follow an index"; the indices hours sentence names
  the US indices only ("Indices from other countries follow their own markets"); venue notes all
  start lower case without repeating the name ("Binance (not available in the United States)");
  "Financial Modeling Prep" without a second bracket; the hub says "The sentences about today are
  updated once a day"; a missing `hours` key cannot warn. Kept: the hub's second "See the big
  picture" and "Data sources and credits" (same text, same target; the band's sources link is
  only there when the figures are current); the closed-days table named by both its wrapper and
  its caption (the calendar does the same; change both together if ever); "Today in words" for
  stocks at night. Site-wide fix found here: the gold kickers ("MARKETS") were 2.9:1, under the
  4.5:1 small text needs; `--brand-accent-strong` is now `#80611d` in the light theme (5.0:1 on
  the palest background), `#b48a30` kept for the dark theme (4.95:1). This changes every page's
  kicker, so DEPLOY.md lists it. The toc pills get the site's 3 px focus outline.

### Calendar (`/calendar`, `/terminal/api/markets/calendar.ics`)

Built from the terminal's own release calendar (`MarketEventCalendar`, `us_events_seed.json`: CPI,
jobs, GDP, PPI and Fed decisions through December 2027, with past figures), plus the other central
banks' meeting dates. By week, as a table: day and time (US Eastern and UTC), what is released, plain
words on what it measures and why markets care, the previous figure, and the actual once it is out.
No consensus forecasts. Fed expectations from Kalshi only where its terms allow display. The .ics
file needs no account.

Polished 2026-12-27 (accessibility lead): the weeks first, "What these releases mean" after them
(every row names its release in full, so the meanings are a reference, not a prerequisite), how to
read the tables in the page head with a link to the meanings. Column widths fixed on the header row
(34/20/28/18%) so every day's columns line up; cells wrap long words.

### Credits (`/sources`)

Every source, what we take from it, its terms page, and the credit wording it asks for. Linked as
"Data sources" in every page's footer (2026-12-28; the per-page credit lines and links are gone).

Built 2026-12-27 (accessibility lead, before markup): the publisher list, its order and each
publisher's anchor id come from the server (`MarketsSources.Publishers`), fixed, so the "On this
page" list is the same every visit and no id is made from a display name. One h2 per publisher (its
full name), then one `dl`: What we take, Newest figure (a date in words, or "Not available today"),
Credit (the publisher's exact wording, never quoted, edited or re-cased), Terms (a link named
"<full name> terms of use", same tab; for the US Treasury "US government work in the public
domain"). A last h2 "What is not shown, and why": a short list (S&P 500 and Dow levels, the DXY,
PMIs, the Conference Board's leading index) and a link to the big picture's dollar section. With no
figures: the head, "The list of sources is not available right now", and the last section.

### For signed-in people (later stages)

- **Your morning email** settings: a plain form, checkboxes in labelled groups (fieldsets), no drag
  and drop.
  - Markets: stocks, crypto, forex, bonds, indices.
  - Sections, each on or off: today's calendar (major releases only, or everything); one line per
    market you follow; the big picture (with a choice of countries); your watchlist in words; your
    paper account (overnight change, open positions, alerts that fired); new SEC filings for
    companies you follow; the week ahead (Mondays); new research and blog posts.
  - When: the time it arrives in your time zone, and which days (weekdays, or every day for crypto).
  - How long: short (a few lines) or full.
  - Quiet days: skip the email, or send one line "nothing for you today".
  - Defaults so nobody starts with an empty form: at sign-up one question, "Which markets do you
    trade?"; the calendar's major releases and one line per chosen market are switched on.
- **Today for you** (`/today` once signed in): the same content as the email, built by the same code,
  so someone who dislikes email reads the page, and we can check what an email said.
- **My account** as a real home: paper balance, open positions, recent trades, alerts and when they
  fired, saved Pine scripts, leaderboard place. Website accounts only; the desktop app keeps its data
  on the user's computer (decide on purpose whether to sync, later).
- Cost: the shared pieces (calendar, big picture, each market's line) are worked out once a day for
  everyone; each email only picks and orders pieces.
- Email needs: Cody adds the Brevo API key and a postal address (required by law in commercial
  email); the free Brevo plan sends 300 a day. Every email has one-click unsubscribe and "change what I
  get". Watchlist prices in emails follow the same licensing rules as the pages.

Also from the first discussion, for later: a research and learning section (Strategy Lab write-ups,
"how to read a chart by ear"), and community features (shared charts, already designed in
`SHARED_CHARTS_DESIGN.md`; a shared Pine library; a richer leaderboard), last, because they need
moderation.

## Sources (checked 2026-12-27)

Each source's terms were read on its own site on 2026-12-27 (notes and endpoints kept outside the repo
in the session's scratchpad; the decisions are here). "Credit" is the line printed under the figures.

Shown, with a credit line:
- **New York Fed:** SOFR and the effective federal funds rate (`markets.newyorkfed.org/api/rates/...`).
  Credit: "Content from the New York Fed subject to the Terms of Use at newyorkfed.org", and a line
  that we are not affiliated with it.
- **ECB:** €STR, the deposit facility rate, the euro area AAA curve (2 and 10 years), the euro reference
  rates (`data-api.ecb.europa.eu`). Credit: "Source: ECB".
- **Bank of England:** SONIA and Bank Rate (its database, CSV). Open Government Licence v3.0; SONIA
  needs its own wording: "SONIA data licensed under the Open Government Licence v3.0 and copyright the
  Governor and Company of the Bank of England."
- **Bank of Canada:** the policy rate and CORRA (Valet API). Credit: "Source: Bank of Canada".
- **Reserve Bank of Australia:** the cash rate (table F1, CSV), CC BY 4.0. Its financial-data sections
  were not all read; read them before release.
- **BIS:** all eight policy rates in one file (`WS_CBPOL`), the fallback for the banks below. Credit:
  "Source: BIS".
- **US Treasury:** daily par yield curve (XML). Federal work, public domain; credit anyway.
- **Federal Reserve Board:** the broad dollar index (H.10) and the FOMC calendar. Public domain.
- **BLS** (unemployment, payrolls, CPI): public domain, "we do ask that you cite the Bureau of Labor
  Statistics as the source". Credit: "Source: U.S. Bureau of Labor Statistics." No key: 25 requests a
  day (we make four).
- **Eurostat** (euro area inflation, unemployment, growth): reuse allowed "provided the source is
  acknowledged". Credit as it asks: "Source: Eurostat (dataset codes), accessed <day>", the day being
  the fetch's. geo `EA21` (the euro area with Bulgaria, from January 2026). The HICP and GDP queries
  are unverified against a live response until the first fetch (only the unemployment dataset's
  structure was seen); a wrong one reads as no figures (see section 5 above).
- **BEA** (US growth): no key yet, so its figures come from the shipped US events seed; credited
  "Source: U.S. Bureau of Economic Analysis." under the growth table when a US growth figure shows.

Need permission first (Cody to ask; until then not shown):
- **Chicago Fed (NFCI):** non-commercial use only. Until it agrees, the big picture's third sentence
  is the US yield curve's shape.
- **Swiss National Bank (SARON):** non-commercial only. The SNB's policy rate comes from BIS.
- **Bank of Japan (TONA):** commercial use needs its permission. The BoJ's policy rate comes from BIS.
- **Bitstamp:** prices look allowed, but get its market data licence in writing before showing any.

Unclear, not shown: **Kraken** (terms bar third-party apps), **OECD** (its terms page refused us,
403; second-hand it is CC BY 4.0), **People's Bank of China** directly (BIS instead), **St. Louis
Fed stress index** outside FRED.

Needs a key: **EIA** (oil prices) needs a free API key registered by Cody; **BEA** too (GDP from
the calendar seed meanwhile). Cody registered the EIA key on 2026-12-27; it is kept on his computer
and reaches the server only as `Markets__EiaKey` at the release. Built the same day: the EIA's API
version 2, `petroleum/pri/spt/data` with series `RWTC` (WTI, Cushing) and `RBRTE` (Brent), daily,
from the same start as the other requests; the key is in the address (`api_key=`), so error text is
passed through `MarketsSources.HideKeys` before it is saved or logged. Reuse terms
(eia.gov/about/copyrights_reuse.php) to be re-read on the first live check.

Never: S&P Dow Jones index levels, ICE (DXY, BofA spreads), ISM and S&P Global PMIs, the Conference
Board's LEI. Their terms forbid it or require a licence.

## Sources and their terms (checked 2026-12-28)

Cody, 2026-12-28: "figure out the best path forward around the licensing issue", and no copy of
CoinGecko's table: the crypto page should say what happened (Bitcoin up or down, the altcoins up or
down, dominance, the price) with the top coins under it. Each publisher's terms were read on its own
site on 2026-12-28; the decisions:

Shown, each with a row on `/sources`, which is the credit for every figure (Cody, 2026-12-28: credits
through the pages "feel a bit like a research paper"; one "Data sources" link in the footer). The
exceptions the terms force: CoinLore's visible link is one footer line on every page; alternative.me's
credit stays next to the index as "From alternative.me". Before this change:
- **CoinLore** (`api.coinlore.net`, global and tickers, no key): free, commercial use allowed with
  a visible "Data provided by CoinLore" link to coinlore.com. Checked every ten minutes, one request
  a second, a contact User-Agent. The crypto summary and the ten biggest coins come from it.
- **alternative.me** Crypto Fear and Greed Index (`api.alternative.me/fng/`): free, commercial use
  allowed with the attribution right next to the figure. Read once with each crypto check.
- **Federal Reserve Board** press releases (`federalreserve.gov/feeds/press_monetary.xml`): public
  domain; cite the Board. Titles, dates and links only, newest five, every hour.
- **European Central Bank** press releases (`ecb.europa.eu/rss/press.html`): free use with the
  ECB cited and nothing changed. Titles, dates and links only, newest five, every hour.
- **FRED** (St. Louis Fed), for the Bonds market on the chart in the browser: its terms ask every
  app that uses the API to carry "This product uses the FRED® API but is not endorsed or certified
  by the Federal Reserve Bank of St. Louis." It is on the market pages that use it, in the chart's
  Help (Data sources and credits) and on `/sources` (no longer on the market pages).

Not used, and why:
- **CoinGecko** (free Demo plan) and **CoinPaprika** (free plan): non-commercial only.
- **Crypto news sites** (CoinDesk, The Block, Cointelegraph and the like): none allows its
  headlines to be reused. Since 2026-12-28 (latest) the market pages show headlines from CoinDesk, The
  Block, Decrypt and other publishers anyway, with Cody's acceptance of that risk ("use whichever ones
  fill the requirement for each market page"; below, "Latest news on every market page").
  **Bank of England** and **Bank of Japan** news: non-commercial only.
- **mempool.space** and **DefiLlama** for network figures (hash rate, the next difficulty
  adjustment): terms unclear, so no network figures until one is clear.
- **Stock prices from the exchanges:** licensed by them. Since 2026-12-28 (later) `/stocks` and
  `/indices` show **Twelve Data** quotes for 27 symbols (below), with Cody's acceptance of its terms.

**Twelve Data on the website** (Cody, 2026-12-28: "primarily I want the stocks page to have something
on it", from the key the terminal already caches, shared by the site and the terminal). Its pricing
page calls the free plan "Internal non-display usage" and its terms (2.3(l)) rule out commercial use
on it. Cody accepted the risk ("the site does not get enough traffic"); a paid plan is the way out if
Twelve Data objects. **The chart in the browser too** (Cody, 2026-12-28, now that guests open it:
"until it gains traction it will be for personal use, so can we just use that 12 data data? the
chart would be broken and useless otherwise"): the hosted terminal keeps the free key for its stock
and forex charts, the same accepted risk. CoinGecko's free plan (non-commercial) is the same case and
is taken as the same decision unless Cody says otherwise. What the server does (`MarketsStocks`,
`MarketsStocksFetcher`, `MarketsStocksService`; 34 symbols since the commodity funds and spot gold):
- 27 symbols, one `/quote` request each (the batch form is not documented): SPY, QQQ, DIA, IWM; the
  eleven SPDR sector funds; Apple, Microsoft, Nvidia, Amazon, Alphabet, Meta, Tesla, Broadcom, AMD,
  Netflix, Palantir and MicroStrategy (twelve companies since 2026-12-28, latest: Cody named Apple,
  Tesla, Amazon and MSTR). The companies are `/stocks`; the funds and sectors are `/indices`.
- One request every 15 seconds, each waiting on the same per-minute budget as the terminal's Twelve
  Data charts (`SharedBarCache.BudgetFor("Twelve Data")`, 8 a minute on the free plan), so the
  site takes at most half and never starves a chart. A 429 (out of credits) or no answer stops the
  check at once; a symbol with no answer keeps its old quote, and only quotes from SPY's day are
  shown. Without SPY nothing is saved.
- Only on demand: a check is due only if `/terminal/api/markets` was read in the last hour, then while
  the market is open once the prices are `Markets:StocksEveryMinutes` old (default 60, at least
  15), and once 20 minutes after the close. 27 credits a check; about 190 to 220 of the 800 a day
  when people read all day, none on a quiet day.
- The quotes stay on the server (`stocks.json`); the endpoint sends only the summary in words. The
  key never appears in a log (the feeds helper logs no URLs). The answer's shape is from Twelve
  Data's documentation; the tests' fixtures are hand-made and marked unverified until the first
  live answer.

**Traditional headlines: terms checked 2026-12-28; Cody chose 2026-12-28 (latest) to use whichever
feeds fill each market page, accepting the terms risk (the feeds are in "Latest news on every market
page" below).** What the check found: Free to show on a commercial
site: BLS (`bls.gov/feed/bls_latest.rss`, public domain, cite BLS), SEC press releases
(`sec.gov/news/pressreleases.rss`), BEA (`apps.bea.gov/rss/rss.xml`, its terms not yet read).
Treasury has no feed. BBC News encourages its feeds on websites with "BBC News" credited, but
commercial use is not stated: ask BBC. Yahoo Finance's feeds: no changes, credit, no ads beside
them, revocable; ask in writing. Non-commercial or paid only: the Guardian, NPR, MarketWatch, Google
News, GNews, NewsAPI, Finnhub, Marketaux, CNBC. No longer offered: AP, AFP, Reuters' feeds, Drudge
(no feed), the crypto news sites. Suggested: the government feeds first; ask BBC and Yahoo; market
headlines otherwise only with a paid licence.

To settle before the release (Cody): the chart in the browser itself still uses **Twelve Data**
for stocks and forex, whose free plan does not allow display on a public or commercial site, and
**CoinGecko**, **Mempool** and **DefiLlama** (`DemoPolicy.HostedProviders`). The markets pages use
none of them.

## Look and feel (Cody approved 2026-12-27)

### Cody's decisions

- **Direction.** The site moves from selling the terminal to showing it, and to what it was for in
  the first place: accessible economic and financial analysis. It must say plainly that it is built
  to be fully accessible, and why it exists. Less sales, more purpose. Every section on the home
  page now stays ("Everything on there right now is good"), condensed to make room for the live
  figures.
- **Yes** to a Listen button on the website's charts, played only when pressed.
- **Yes** to an icon and an accent colour for each market.
- **Yes** to a sighted friend looking at the first finished page.
- **It updates itself.** Once `Markets__Refresh=true` is set at the release, the server asks each
  publisher once a day at 22:30 UTC; pages read the latest on every visit. What needs a person:
  the calendar seed and other central banks' meeting dates once a year, US growth until a BEA key
  exists, oil until `Markets__EiaKey` is set.

### Home page, new order

**Replaced 2026-12-28 (Cody approved every suggestion; see "Product first, 2026-12-28" below).**
The order below is kept as the record of the 2026-12-27 version.

1. **Hero, shorter.** The heading stays. The paragraph under it says what the site is for: economic
   and financial figures, and a charting and trading terminal, built from the first line to be used
   without seeing the screen; every figure in words, every chart in sound, every control from the
   keyboard; free and open source. One sentence on why: charts are pictures, and until now that kept
   blind people out. The two buttons stay. The screenshot stays, smaller.
2. **Today in the markets** (as built): the big picture in three sentences, what changed, coming up.
3. **Markets at a glance** (new; after Today in the markets, so the three sentences give the figures their context). Six cards: US policy rate, US 10-year yield, US inflation, US
   unemployment, oil (Brent), the dollar (broad index). Each card is one list item, read as one line:
   "US inflation 2.7%, down from 2.9% a year ago. November figure." Big figure, then the change in
   words with an arrow (the arrow is decorative: the word carries it), then a one-year sparkline
   (aria-hidden). The label is a link to its section on the big picture page; the card itself is not
   one big link. A card with no figure says "Not available today".
4. **Why it exists**, condensed: the lead paragraph and the four figures stay; "How it started" and
   "For teachers" fold into `<details>` so they stay one keypress away.
5. **The terminal**: "What it does" in one section; the six feature blocks keep their headings with
   shorter text. (The audio tour that opened it was removed 2026-12-28, Cody: "I don't like it".)
6. Free account, leaderboard, questions, blog, email list: unchanged, in that order.

### Accessibility lead's review of this plan (2026-12-27, before any markup)

Musts, all taken:
- **Order and contents.** "At a glance" comes after "Today in the markets", with its own h2
  (`at-a-glance`) and "On this page" entry. The contents list follows the page order: Markets
  today, At a glance, Why it exists, The terminal, Free account, Leaderboard, Questions, Blog,
  Email list. One h1, in the hero; the contents list stays after the hero.
- **Cards.** `<ul class="glance">` of six `<li>`, no heading per card. Each reads: the label as a
  link (only the label), the figure in `<strong>`, the change sentence, then the date last in a
  `<time>` ("November figure." / "As of 24 December 2026."). Arrow and sparkline `aria-hidden`,
  sparkline `focusable="false"` with no title. A missing figure reads "US inflation: Not available
  today." with the link kept, never an empty item or a dash. Grid layout keeps DOM order (no
  `order:`). When the figures are old, the section carries the stale notice and its heading does
  not say "today". Label links at least 44 px tall.
- **`<details>`.** "How it started" and "For teachers" stay real h3 headings, inside `<summary>`
  if the toggle still works, tested.
- **Charts.** `<figure><svg aria-hidden="true" focusable="false">` then `<figcaption>` with the one
  finding; the table straight after the figure, outside it. Not `role="img"` (the caption would be
  read twice). Strokes at least 2 px; the second line dashed and labelled at its end; the table
  names every series too.
- **Listen.** Added by script, straight after the caption. One button whose text changes
  ("Listen to this chart" / "Stop"), no `aria-pressed`; focus stays on it. A polite
  `role="status"` says "Playing the US curve", "Finished", "Stopped". Sound starts about 400 ms
  after the press, so it does not talk over the screen reader saying the new button name. The
  AudioContext is made inside the press; playback stops on Escape, `pagehide`, the page being
  hidden, and a second press (which stops the whole sequence). Low volume, top pitch about 1 kHz,
  three seconds. Optional line: "Higher pitch means a higher value."
- **Colour.** A market accent used for text needs 4.5:1 (a separate text token); the 3:1 ones are
  for lines, icons and borders, checked against `--surface`, `--bg` and `--surface-alt` in both
  themes. Icons use `currentColor` in forced colours and differ by shape.
- **Forced colours**: fills `Canvas`, strokes `CanvasText`, bars outlined. **Reflow**: cards one
  column at 320 px; table scroll wrappers keep a visible, unclipped focus ring and stay usable at
  400%. **Targets** at least 24 px (44 px for Listen and card links). **Language**: `lang` on any
  name not in English. **Print**: sparklines hidden, tables kept.

### Data-visualization review (2026-12-27, before any markup)

All taken:
- **Captions**: one sentence: the finding, the end values or range with units, the period. "Brent
  ended at 72 dollars, down from 80; between 65 and 88 over the year. Weekly, 27 December 2025 to
  26 December 2026." The table's own caption says what and as of, not the finding again.
- **Lines**: 2.5 px, `vector-effect: non-scaling-stroke`; the second line dashed `6 4`. End labels
  nudged apart at least 4 px, ordered by value (Brent and WTI sit close). Yield curves: three
  evenly spaced maturities with markers of two shapes (circle, square). Grid 1 px in `--border`;
  the zero line 3:1 or more. `--chart-line` `#1D4ED8` light / `#56B4E9` dark (solid);
  `--chart-line-2` `#80611D` / `#E0BE6B` (dashed): blue against gold, apart under all three
  colour-blindness types.
- **Text in charts** at least 14 px as rendered: SVG text shrinks with the viewBox and ignores
  text-only zoom, so end labels and ticks are HTML beside the SVG, or the viewBox is narrow
  (about 360) so it only ever scales up.
- **Bars** (policy rates): horizontal, highest rate first, one colour, at least 16 px thick with
  8 px gaps, the value ("4.50%") just past each bar end, a zero line, negative rates to its left.
- **Sparklines**: about 120 by 32 px, 2 px, a dot of radius 3 on the latest point, a faint
  dashed line at the year-ago value (the card's "from"), no axes, no min/max dots, no red/green.
- **Listen**: a year plays as short notes, 3 to 4 seconds a series; the yield curves as three
  notes a line and the bars as one note a bank, in the order shown. Pitch 220 to 880 Hz on a
  musical (log) scale, one scale per chart so a higher series sounds higher. Series one after
  another with 0.7 s between, never stereo; the second in a different timbre (sine, then
  triangle), like solid and dashed. A soft click marks each start. Gain at most 0.25, 10 ms fades.
  The mapping in visible text tied to the button by `aria-describedby`: "Higher value, higher
  pitch. Brent then WTI, oldest first, about 3 seconds each." The status speaks only at each
  series start ("Playing Brent, 1 of 2: 65 to 88 dollars.") and at the end ("Finished."), with
  sound 500 ms after it. One chart plays at a time. **Each button is named for its chart**
  ("Listen to oil prices"), never the same name twice on a page.
- **Market accents** (icons, borders and rules only, never text: crypto is under 4.5:1):

  | Market | Light | Dark |
  |---|---|---|
  | Stocks | `#1D4ED8` | `#56B4E9` |
  | Crypto | `#D55E00` | `#E69F00` |
  | Forex | `#008C66` | `#009E73` |
  | Bonds | `#B8478A` | `#CC79A7` |
  | Indices | `#6B6500` | `#F0E442` |

  Dark is the Okabe-Ito set; light is the same hues darkened. Every value is at least 3:1 on the
  page and card grounds (worked by hand; `theme-sync check` and a test confirm). Closest pairs:
  stocks and bonds (light, red-green blindness), forex and bonds (dark), stocks and forex
  (blue-yellow blindness); acceptable only because the name and icon are always with the colour.
  Market colours never tell chart lines apart.

### After review of the home page and the cards (2026-12-27, built)

Accessibility lead, after markup (no blockers):

- A heading inside `<summary>` is flattened to plain text by Firefox, Safari and VoiceOver, so "How
  it started" and "For teachers and vocational rehabilitation counselors" are now headings *above*
  their `<details>`, whose summaries say "Read how it started" and "Read the note for teachers and
  vocational rehabilitation counselors".
- About 16 regions on one page was too many: the six feature blocks are plain `<div>`s now (their
  `<h3>`s stay). The regions left are Today in the markets, Markets at a glance, Why it exists, The
  terminal, the account, the leaderboard, questions, the blog and the email list.
- "At a glance" is "Markets at a glance", and every "On this page" link says its section's heading
  (it said "Free account", "Questions", "Email list" before).
- The glance section loses its focus outline when a link jumps to it, like the terminal's.
- Nothing fails AA. The focus colours were checked on every background: 13.1:1 or more in light,
  8.8:1 or more in dark.

Data-visualization review of the sparklines:

- The policy rate's change said "up from 3.50% to 3.75%", heard as a rise from one to the other. It
  now says "up from the 3.50% to 3.75% range".
- The height of a line was its own lowest to highest, so unemployment moving from 4.0% to 4.2%
  filled the box like a big move. Each card now says the smallest range its height stands for
  (`MinSpan`): half a point for the policy rate and the 10-year yield, one point for inflation and
  unemployment, 15% of the price for oil and 4% of the level for the dollar. A smaller move sits in
  the middle and looks small. A zero baseline was rejected: every line would be flat.
- Points were spaced by count, so a month that was never published (October 2025) vanished. They
  are spaced by date now, and the line breaks across a gap longer than one and a half usual steps.
- The policy rate is set, not traded, so it is drawn as steps (`Shape` "step"): its points are its
  first day, each day it changed and the latest, never a weekly sample that slants each change.
- The dashed line level with the start looked like an average or a target. The start now has a
  hollow dot and the latest a filled one, the dashes are heavier, and the lead says "In each small
  line, the hollow dot is where the year began and the filled dot is the latest."
- The line is sized in rem, so it grows with the text.
- Colours (6.7:1 light, about 8:1 dark), no red and green, forced colours and print: no change.

### Big picture charts: data-visualization review before markup (2026-12-27)

- **Yield curves become the gap over the year** (changed from the approved plan; the reviewer agreed):
  the euro area has no 3-month series, and the table already gives today's 2-year, 10-year and gap.
  The chart shows what the table's Shape column says ("Inverted, since ..."): the 10-year minus the
  2-year, a year of weekly points, US and euro area, both lines on dates both publishers have. The
  scale always includes zero and spans at least one percentage point; the zero line has its own
  label, "0: above, the 10-year pays more (normal); below, inverted", and is 1 px (in forced colours
  every stroke is CanvasText, so a thick zero line would look like data). End labels, ordered by
  value, since the lines can cross. The caption says it in steps, never "up from 0.10 below": "The
  US 10-year pays 0.35 percentage points more than the 2-year; a year earlier it paid 0.10 less.
  Over the year, between 0.20 less and 0.60 more." Listen plays a short note at zero before each
  line, and its sentence says so.
- **Oil**: Brent and WTI, weekly, one scale, at least 15% of the price high (as the sparkline), the
  full range plus 5% inside it, 3 or 4 round gridlines with HTML labels, quarterly month labels in
  HTML (start and end only when narrow). One order everywhere: the chart, caption and Listen name
  the order, since the table beside it also holds the dollar.
- **Central bank rates**: horizontal bars, each with its bank's name in HTML to its left, sorted by
  the top of the range. The Fed's range is a solid bar to the bottom and an outlined box to the top
  (3:1, never a pale fill); Listen plays the top and the words say both. A bank at 0% gets a tick on
  the zero line; a bank with no figure has no bar and the caption says "no figure".

### After review of the big picture charts (2026-12-27, built)

Accessibility lead, after markup (no blockers):

- A line chart's figures were only in its sound and its caption's first and last: each line chart now
  ends with a folded "Weekly figures for ..." table (a date row header, one column a line, "No
  figure" where a line has none), scrolling in its own box.
- Listen's status spoke over the sound: it now says only "Playing WTI, 1 of 2." (or "Playing central
  bank rates, highest first."), the sound waits until it has been said (about 60 ms a character,
  at most 2.5 s), the button says "Stop: oil prices" while playing, stopping fades in 30 ms, a
  browser with no sound says "Sound could not start in this browser.", and "Finished." or
  "Stopped." clears after 5 s. The series' spoken range is gone from the model (nothing reads it).
- The yield gap's year is "it ranged from 0.10 less to 0.35 more", "no gap" at an end that rounds to
  zero, and "All year it paid 0.20 less." when both ends read alike (oil: "All year at 80.00
  dollars."). Each line chart's Listen sentence says "one note a week".
- Not changed: the gridlines are about 1.3:1, but they carry nothing (the scale and end labels give
  every value), so they stay light. The summary follows the caption rather than coming before the
  chart, so the words come first. Forced colours were checked by emulation only; a real Windows High
  Contrast check is in the TODO for Cody.

### One design system

- The PHP site's tokens stay in `theme/tokens.json` (theme-sync, contrast-checked by
  `theme-sync check`). `auth.css` uses the same names and values for links, rings, surfaces and
  buttons (checked by AuthCssContrastTests).
- New tokens, both themes: `--chart-line`, `--chart-line-2`, `--chart-grid`, `--chart-fill`; and one
  per market, `--mk-stocks`, `--mk-crypto`, `--mk-forex`, `--mk-bonds`, `--mk-indices`. Each at least
  3:1 against `--surface` and `--bg` (1.4.11), and told apart under protanopia, deuteranopia and
  tritanopia. Colour is never the only carrier: the market's name and icon are always there, and a
  chart's second line is dashed and labelled at its end.
- **Market icons**: five small line drawings of our own, inline SVG, `aria-hidden`: stocks (rising
  bars), crypto (a coin), forex (two arrows swapping), bonds (a certificate), indices (a basket).
  Built 2026-12-27 (`includes/markets-icons.php`, style.css section 36): the icon sits beside the
  heading, never inside it, so the heading says the name alone; the accent is a left border on the
  market page's name, the `/markets` cards and nothing else, and falls back to `--border-strong` for
  a market without one. The `/markets` card's name link is padded to at least 44 px tall (padding
  on an inline link reaches into the line below, which is not a link: re-measure if a card ever gets
  a second link). In forced colours the strokes and borders are `CanvasText`.
- **Tables**: tabular figures (`font-variant-numeric: tabular-nums`), figures right-aligned, zebra
  rows on `--surface-alt`, visible captions.
- **Not used**: stock photos, carousels, scrolling tickers, colour-only signals, images of text,
  animation (and `prefers-reduced-motion` is honoured anyway).
- Dark theme, Windows high contrast (`forced-colors`: chart strokes become `CanvasText`), 200% text
  and 320 px width all hold.

### Charts

Drawn on the server as SVG by one PHP helper, from points the chart server already holds (one year,
thinned to weekly, about 52 points). Each chart is a `<figure>`: the SVG, a caption that says the
point in words ("The US curve is inverted: the 2-year pays 4.1%, the 10-year 3.9%"), and the table
beside it, which stays the full data. The SVG is decorative to a screen reader (the caption and table
carry everything).

- **Yield curves**: US and euro area, 3-month to 10-year, two lines.
- **Central bank rates**: bars, each labelled with its rate.
- **Oil**: one year of Brent and WTI.
- **Sparklines** on the home page cards.

### Listen

A button under each chart, "Listen to this chart", added by script (no script, no button). Pressed,
it plays the year as rising and falling pitch, about three seconds, low prices low; pressed again
(it now says "Stop") it stops. Two lines play one after the other, and a status line names which is
playing. Never plays on its own, never loops. Same idea as the terminal: higher means higher.

### What the chart server adds

`MarketsBriefModel` gains `AtAGlance` (the six cards: label, figure, change sentence, direction,
date, link, sparkline points) and `Charts` (id, caption, unit, named series of dated points). The
sentences are built in C# like every other sentence on the site, so the PHP only places them.

### Order of work

1. The model's `AtAGlance` and `Charts`, with tests and sabotages.
2. Tokens, cards, the SVG helper, the new home page order. Screenshots in light, dark, 200% and
   forced colours; accessibility lead and data-visualization review.
3. Big picture charts and Listen; then the market pages (icons, colours), calendar, Today for you,
   account pages.
4. Cody's sighted friend looks at the home page.
5. DeepSeek reviews the whole website work and builds on it.

## Accessibility decisions (accessibility lead, before any markup, 2026-12-27)

- Home: "Today in the markets" right after the "On this page" list, which gets "Today in the
  markets" as its first entry; a section with an h2, the three sentences as a lead paragraph, h3 "What changed" and h3
  "Coming up". No live region (rendered once). With no snapshot the section is left out; with one
  older than two days the lead becomes "Figures last updated <date>" and nothing says "today".
- Every changed item links its key phrase only ("The Bank of England cut its Bank Rate"), then the
  rest of the sentence; "No big changes since 26 December" with the real date, never "yesterday".
- Stable ids on every h2 (`central-bank-rates`, `overnight-lending`, `yield-curves`,
  `inflation-jobs-growth`, `leading-indicators`, `dollar-and-oil`, and on market pages `what-it-is`,
  `today`, `hours`, `what-moves-it`, `trading-it`, `learn-more`). Big picture section 5 has h3
  Inflation, Jobs, Growth (one table each); the "how well do these lead" note is an h3 in section 6.
- Tables: caption with what and as-of date; `th scope=col` and `th scope=row`; no spans; no empty
  cells ("No change since 2024", "Not out yet"); units in the header when shared, in words in the
  cell when not; an "As of" column where rows update on different days. The wrapper scrolls (not the
  page) and is focusable (`tabindex=0`, `role=group`, labelled by the caption); headers may wrap; the
  first column sticks with an opaque background. Never restyled into cards.
- Numbers: words for changes ("up 0.05 percentage points"), "minus" for levels below zero, never a
  bare U+2212 or "+"; "percentage points" for gaps between rates (basis points once, in brackets, at
  first use); "thousand", "million" spelled out; dates "27 December 2026" in a time element; times
  "8:30 a.m. US Eastern (13:30 UTC)". All in `MarketsWords`.
- Abbreviations spelled out at first use per page ("the Secured Overnight Financing Rate (SOFR)"),
  never relying on `abbr title`; row headers carry both. "euro short-term rate (€STR)" everywhere a
  heading or row header names it.
- Credits: a plain "Source: ... Figures as of ..." line ending each data section; one "Data sources
  and credits" link per page.
- Calendar: an h2 per week (this week from Monday and three ahead), an h3 per day with releases
  (days with none are left out, and the page says so once), one small table per day labelled by
  that h3 with `aria-labelledby` (no caption repeating the day). Columns When (US Eastern, then UTC,
  or "Time not announced"), What, Previous, Actual ("Not out yet"). What each release measures and
  why markets care is said ONCE, in a "What these releases mean" list above the weeks, not in a
  column read again on every row (lead, second review 2026-12-27). A week with nothing keeps its h2
  and says "No scheduled releases this week". Past days of this week stay, with their actuals. The
  "On this page" list names the weeks only. The .ics: an h2 "Add the calendar to your own app", the
  address in a labelled read-only text field ("Calendar address"), then a link "Download calendar
  file (.ics)"; no copy button, no webcal link.
- Follow this market: a real form and button ("Follow stocks" / "Stop following stocks"), a focused
  confirmation after reload; signed-out visitors see "Create a free account to follow this market".
- Email settings: fieldsets with legends, defaults always set, no fields that appear or disable on
  change, hour and time zone as selects, an explicit Save, a focused error summary.
- Before building more than one page: a throwaway page read with NVDA, JAWS, VoiceOver and Orca to
  check how "minus 0.35", "€STR" and the table headers are spoken.

## How it is built

- **Core** (`AccessibleTrader.Core/Services/MarketsBrief/`): one small reader per source, each
  tested on a recorded sample of that source's real response; a snapshot record holding every figure
  with its date and source; the wording (three sentences, what changed, each market's line) as plain
  functions with tests. Same style as the market events code, so the desktop app can show the same
  later (for example in the Ctrl+Alt+B brief).
- **WebHost, hosted mode only:** a background service fetches each source once a day (and again
  after a scheduled release), keeps the last good value of each figure with its date when a source
  fails, saves the snapshot to its data folder so a restart shows the last figures, and serves it as
  JSON at `/terminal/api/markets`. It never runs on the desktop or for a visitor; one fetch serves
  everyone. Built 2026-12-27: the fetch runs daily at 22:30 UTC (after the Treasury's afternoon
  yields), only where `Markets:Refresh=true` is set; a fetch in which every publisher failed is not
  kept (its day would hide the stale notice) and is retried in an hour. The JSON carries the words and
  the table rows (`MarketsBriefModel`), so the PHP only places them.
- **The site (PHP):** the pages ask the WebHost on the same machine for the snapshot (short timeout).
  If it does not answer, each page says the figures are not available right now and still shows
  everything else (explanations, hours, links).
- Why C# and not PHP for the data: the repo's tests and sabotage runs cover it, and the calendar code
  already exists there.

## Order of work

1. Write this down (done 2026-12-27) and check each source's reuse terms and endpoint.
2. Core: readers, snapshot, big picture wording, what changed, coming up. Tests, sabotage.
3. WebHost: daily refresh, saved snapshot, `/terminal/api/markets`. Tests.
4. Site: home section, `/markets`, `/big-picture`, `/calendar` and `.ics`, `/sources`, nav row.
   Accessibility lead review before and after; checked on a local PHP server against a local WebHost.
   From the lead's two reviews of `/big-picture` (2026-12-27): cells never repeat their column
   header; the central bank table has an Economy column so row headers are bank names alone; notes
   that explain a cell are normal paragraphs above the table, not in the credit line; credits are a
   list named "Sources for <table>"; the "On this page" list is the site's `nav.page-toc`; section 7
   is headed "The dollar" (id still `dollar-and-oil`) until oil prices are shown, then "The dollar
   and oil" with a paragraph on WTI and Brent (lead's before review 2026-12-27: the EIA named in
   full there, and "usually a few days after the day they are for"); the home band's
   "On this page" entry is "Markets", right for the stale heading too.
   `/sources` built 2026-12-27 (see Credits above). The `/markets` hub waits for the market pages
   (see Markets above); until then the nav item Markets goes to `/big-picture`.
   The calendar's Actual column has no source after the app ships: the US figures in
   `us_events_seed.json` stop at the day it was generated, and the site has no figure feed yet
   (FRED's terms for showing figures on a website are not checked). So a past release with no
   figure in the data says "See the publisher" with the publisher named, never "Not out yet"; a
   Previous figure is shown only when the release just before it has one in the data, never an older
   one passed off as the latest.
   `/calendar` built 2026-12-27 (`MarketsCalendar`, in `/terminal/api/markets` as `calendar`): a
   central bank decision still ahead shows the rate now as Previous; once past, Actual is the rate
   only when the big picture's figure is dated on or after the decision day, else "See <the bank>".
   GDP of 0.0% says "Flat". Each day's table sits in the big picture's scroll box, named by its day
   heading (lead's after review: at 320 px the four columns broke words mid-word; with the box they
   stay whole and only the box scrolls sideways). The file is saved as `economic-calendar.ics`. The calendar file is served by the chart
   server at `/terminal/api/markets/calendar.ics`, which the site already passes through, so the
   site needs no new route; each event has a fixed UID so an app following it updates the event
   instead of adding a copy. The nav item Markets is set in the live `config.php`, so adding it is
   a deploy step for Cody (or with his go).
5. The five market pages and the `/markets` hub. Core and the site pages built 2026-12-27 (see "How
   the market pages are built"); to do: render at 320 px, the lead's after review, a screen reader
   pass on one page.
6. Account pieces: Follow this market, Today for you, email settings (WebHost account pages). Built
   2026-12-27. What was built: the sections What changed, one list per followed market, coming up
   (today and tomorrow, the week on Mondays), the week ahead and the big picture; when, which days,
   how long and quiet days. **The email defaults to off** (Cody's choice was "defaults so nobody starts
   with an empty form": the sections are on, the sending is not, since nothing is sent yet). A time
   zone not on the list falls back to New York. Not built: "major releases or everything", the big
   picture's countries, watchlist, paper account, filings, research and the sign-up question.
   The site asks the chart server on the same machine (`/terminal/account/markets` and `/today`) with
   the visitor's own sign-in cookie only; the Follow button posts to the chart server, which checks
   the Origin and sends the browser back to `/{market}?followed=1#follow-done`. The page shows the
   notice only when the saved state agrees, focuses it, and drops the query.
7. The email, once Cody adds the Brevo key and the postal address.
8. Strategy Lab: how much each leading indicator actually led markets; a research page.

### Product first (Cody, 2026-12-28)

Cody's notes on the 2026-12-27 home page: the old h1 "sounds out of touch"; accessibility should be
done, not talked about (about 80% product, 20% accessibility); "WE follow PROPER WCAG and ADA
guidelines AND we can STILL make our shit look good too"; less text; no "big picture". Decided:

- **Names.** The website, domain and emails are "Accessible Trader"; the software is "Accessible
  Trade Terminal". Titles put the site name LAST: "<page> - Accessible Trader"; the home page's is
  "Live charts, trading and macro data - Accessible Trader".
- **Home page, in order.** (1) Hero: "Serious market tools, without compromise", one paragraph
  ending "Built to WCAG 2.2 AA, and it still looks like a terminal should." ("Fully accessible"
  dropped: a claim, not a description), Open the chart first, then Download, the screenshot.
  (2) **Global macro metrics**: the six cards, What changed and Coming up side by side, no legend
  for the dots, "See all macro data". (3) **Latest company filings** (below). (4) **Features**: five
  groups (Chart, Analyze, Script and test, Trade, Stay informed), each an h3 in a card, the audio
  tour kept as `#demo`. (5) **Why it exists**: Cody's paragraph, "How it started" folded.
  (6) **Accessibility**: two sentences and a link to `/accessibility`. (7) Account, leaderboard,
  FAQ, email list as before. The stat band is gone.
- **Latest company filings.** Five lines, one per company, newest first, from SEC EDGAR: the link
  is "Apple's quarterly report", then ", filed 23 December" (New York's date) as plain text; the
  credit "From SEC EDGAR (sec.gov), checked every hour." Cody asked whether it could rotate: no
  carousel and no live region (moving content fails 2.2.2 unless it can be paused, and a rotating
  list is read half-way through by a screen reader); a static list rebuilt every hour gives the
  same freshness. Forms: 10-K, 10-Q and the 8-Ks that carry news (earnings first, then
  bankruptcy, restatement, cyber incident, change in control, deals, write-down, auditor change,
  listing notice, leadership change). 25 large companies; a feed is used only under the company's
  own EDGAR name. One request a second with a contact User-Agent, every hour, only with
  `Markets:Refresh`.
- **Accessibility statement** at `/accessibility`: WCAG 2.2 AA linked to the W3C; the ADA named
  with no legal claim; how it is tested (by hand with a screen reader and a braille display,
  scripted checks, the app's tests, an independent review of each new page); known gaps; how to
  report a problem (the contact form with no CAPTCHA, or email, a reply aimed for within five
  working days); "For teachers and vocational rehabilitation counselors" as its own section. Never
  "100%".
- **Navigation.** Home, Markets, Macro data, Features, Chart, Download, Docs, FAQ, then the account
  links; the footer adds Markets, Macro data and Accessibility.
- **Tone.** Product words first; "in words", "Today in words" and "with screen readers" dropped
  from headings and leads. Listen keeps its name; its description starts "Sound plays only when you
  press Listen." The market pages stay as they are.
- **Reflow.** 320 px with 200% text must not scroll sideways, fixed without `overflow-x: hidden`,
  and kept by `check-reflow.mjs`.

### Markets board and news as headings (Cody, 2026-12-28)

- **The heading is the news.** A screen reader user pressing H, or 1 to 6, hears what happened,
  not a label: `/markets` is five h2s that are each market's key fact ("Crypto: Bitcoin is down 1.2%
  over 24 hours, at $87,512"), one sentence and a link under each; every market page's first h2 is
  its own key fact; every story on `/news` and the home page's Latest headlines is an h3 whose link
  is the publisher's title, with its date in the paragraph under it. No ticker, no live region: the
  pages are rebuilt on the server.
- **`/markets`** carries no macro data (that is `/macro`); it ends with links to News, Macro data,
  the calendar and the sources.
- **`/crypto`** leads with the summary (Bitcoin's move and price, the altcoins' move, dominance,
  the total market value, Bitcoin's supply), then the ten biggest coins in a table (not counting the
  dollar coins or wrapped bitcoin), then the Fear and Greed Index as its own heading. "What it is" is
  two sentences after the data. "Altcoins" means the ten biggest coins after Bitcoin, not counting
  the dollar coins or wrapped bitcoin, their move weighted by market value (the sentence says so).
- **`/forex`** has a table of what one US dollar bought in eleven currencies, worked out from the
  ECB's euro reference rates, with the dollar's move from the day before.
- **`/news`**: the Fed, the ECB, the latest company filings, and the crypto summary as the last h2.
- **Every market page**: "Coming up" for its market (the Fed, CPI and jobs for crypto; the central
  banks for forex); "Key <market> terms"; the venues under "Supported crypto exchanges", "Supported
  forex brokers" and so on, then "In your browser" for what the chart on this website has.

After the accessibility lead's review (2026-12-28): a heading is the fact alone and short; the time,
the date's detail and the size of a move go in the next sentence. Indices leads with the index funds,
not the stock sentence again. The Fear and Greed Index is an h2. Home filings are h3s as on `/news`.
Sections whose heading is a long fact are not named regions. `/news` has news only. Left as they
are: the home page's six macro figures stay cards under "Global macro metrics" (making each an h3 is
Cody's call); "Coming up" repeats as an h3 label on each page.

### Market snapshot and "terminal" (Cody, 2026-12-28, later)

- **"Terminal" everywhere** on the site in place of "chart" (the menu item, buttons, "In your
  browser"). The address is `/terminal/` too (Cody 2026-12-28: "I want /terminal everywhere"); `/chart/`
  forwards there (nginx, 301), to be dropped if the stats show no use.
- **Home page:** after the hero, h2 **Market snapshot for <date>** (US Eastern), then one h3 per
  market in a fixed order (Stocks, Crypto, Forex, Bonds, Indices, Macro). The whole heading is the
  link to that market's page and states its key fact ("Stocks: the S&P 500 fund (SPY) is up 0.8% so
  far on 28 December 2026"); one sentence under it (under Stocks the sector funds, under Indices
  the other index funds, so the two do not repeat) (Cody: "the heading itself should be the link to
  the page, not a separate link tacked on. each page will be the fuller more detail version of that
  market"). Macro's heading is US inflation and the policy rate, with no sentence under it (the six
  macro cards follow and would repeat it; accessibility review). Then a short **The terminal**
  (open it in the browser, or download). The home page's filings moved to `/stocks`; "What changed"
  and "Coming up" are on `/macro` and the market pages.
- **`/markets` is retired:** 301 to the home page, whose snapshot replaces it.
- **A Markets nav** under the main one, in `header.php`: Stocks, Crypto, Forex, Bonds, Indices,
  Macro, Calendar, the current page marked `aria-current="page"` (News until 2026-12-28, latest).
- **`/stocks`** leads with SPY's move, then QQQ, DIA and IWM, the sector funds' count and extremes,
  and the time; tables of the index funds, the sector funds and the eight biggest companies (price
  and the move on the day, the caption saying when); whether the market is open now after them; the
  latest company filings as its own h2. **`/indices`** leads with the four index funds (their
  count up or down, then each) and their table; index levels themselves stay licensed. With no
  prices, both say "Prices are not available right now" and keep the hours.
- **`/macro`** ends with **From the central banks**: the Fed's and the ECB's releases, each an h3
  whose link is the title.

### Latest news on every market page (Cody, 2026-12-28, latest)

Cody: "one headline should be included under each market heading like crypto ... for the headline
providers, use whichever ones fill the requirement for each market page. We aren't hosting the
articles, we're just posting the headline and the headline is the link to their site and maybe a 3
line excerpt"; "the stocks page should give stocks like apple, tsla, amzn, mstr"; "I also don't like
the news page since I think the headlines should be part of the separate market pages."
- **`/news` is retired** (301 to the home page), and so is the home page's Latest headlines. The
  Fed's and the ECB's releases stay on `/macro` ("From the central banks"); "What changed in the
  figures" moved under `/macro`'s "In three sentences".
- **Each market page has an h2 Latest news** after Today (after the Fear and Greed Index on
  `/crypto`, before the filings on `/stocks`), in "On this page". A sentence names the publishers and
  says each link opens the article on the publisher's site; then each story is an h3 whose link is
  the headline (same tab, "(PDF)" when it is one), a line "Publisher, date.", and the publisher's own
  summary as plain text, at most about 300 characters, ending at its last whole sentence or else at a
  word with an ellipsis. Credits in front ("Investing.com -- ", a newswire dateline, "Key Takeaways")
  and the BEA's "Full Text" link are dropped; Yahoo's summaries, which stop part way, end at a whole
  sentence or a whole word with an ellipsis (`CutsSummaries`). No second "Read the full article" link (the accessibility lead: the
  headline is the link). With none: "No headlines to show right now. Please try again later."
  `/macro` has its own Latest news after From the central banks.
- **Home snapshot:** under each market's h3 and sentence, "Latest news: <headline link> (Publisher,
  date)", a paragraph, so H still stops once per market. A story shown under one market is not
  repeated under the next (the accessibility lead): that market's next story is taken.
- **The feeds** (`MarketsNews.Sources`; samples read 2026-12-28, one fetch each):
  stocks: Yahoo Finance's headline feed for each of the twelve companies (`finance.yahoo.com` links
  only, about half of them; the rest point to other sites); crypto: CoinDesk, The Block, Decrypt;
  forex: FXStreet news and analysis; bonds: the Fed, the ECB and CNBC Finance (no bond-only feed was
  found); indices: MarketWatch top stories and CNBC Investing; macro: the BEA's releases and CNBC
  Economy. MarketWatch's and CNBC's feeds carry personal finance and features too, so for those a
  story is kept only if its title or summary has one of the market's words (`Topic`, whole words:
  "rate" is not "corporate"). Five newest per feed, then each page shows its six newest, no URL or
  title twice. 24 feeds a check, a second apart, every hour; a feed that fails keeps its old items.
- **Stocks and indices:** `/stocks` is the companies now (title "Stocks: company prices, filings,
  market hours and latest news"); the index and sector funds moved to `/indices` ("Indices: futures,
  funds, ETFs and news"), whose confusing "There are no index levels on this page" paragraph is
  gone. `/api/markets` gains `newsByMarket` (`stocks`, `crypto`, `forex`, `bonds`, `indices`, `macro`).
- **`/sources`** gains a News headlines section and a Twelve Data row; "What is not shown" no
  longer lists news-site headlines or stock prices.

### Commodities page (Cody, 2026-12-28, latest)

Cody: "we may want to add a 'commodities' link and page since I saw gold under the forex heading
which I wasn't expecting"; then "implement the commodities page". The sixth market page, between
Forex and Bonds everywhere markets are listed (the Markets nav, the footer, the home snapshot, Today
for you, `MarketsMarketPages.Ids`, `MarketsNews.Markets`).
- **Prices:** six funds from Twelve Data in the same hourly check as the stocks and indices
  (`MarketsStocks.Commodity`): GLD (gold), SLV (silver), USO (oil), UNG (natural gas), CPER (copper),
  DBA (farm goods), and spot gold, `XAU/USD` (`MarketsStocks.Spot`, Cody 2026-12-28: "Yes to one
  more 12 data check"); 34 credits a check. The heading counts the funds ("4 of 6 commodity funds are
  up so far on 28 December 2026"; one fund is named); then the strongest and weakest, the as-of
  time, gold at its own time last, so the sentence under the heading is about the funds it counts
  ("Gold was $3,587.17 a troy ounce at 1:38 p.m. US Eastern (18:38 UTC), down 1.3% on the day.",
  naming its day when it is ahead of the funds', left out when it is older), and a "Commodity funds"
  table (gold is in no table). No spot
  silver: the free plan refuses `XAG/USD` (live 2026-12-28; the Grow plan has it).
- **Oil:** the EIA's daily WTI and Brent spot prices from the daily snapshot, each with its own day
  ("WTI crude oil rose to $81.20 a barrel on 24 December 2026, up 1.5% from the day before.";
  Brent on the same day says "on the same day"), then
  whether the funds are open. With no funds and no oil, the heading is the funds' clock.
- **The funds paragraph** goes before the table (the accessibility lead): these funds trade like
  stocks and follow futures or the metal, and their prices are not the commodity's own number.
- **Hours:** the US stock market's hours and closed days (the funds trade there), then a sentence
  that futures trade nearly around the clock from Sunday evening to Friday afternoon US Eastern with
  a short daily break, and spot gold and silver nearly around the clock on weekdays. The lead says "funds that follow"
  and the EIA credit shows even with no fund prices (the accessibility lead's after review: no
  must-fix).
- **News:** FXStreet's news and analysis are split by the title (`MarketsNewsSource.Split`, whole
  words): gold, XAU, silver, XAG, oil, WTI, Brent, crude, natural gas, copper, platinum, palladium,
  OPEC, commodity, commodities go to `/commodities`, the rest stay on `/forex`. Five newest per
  market per feed. "Goldman" and "boil" stay on forex.
- **Look:** a purple accent (#6a3d9a light, 7.1:1 on --bg; #b39ddb dark, 7.8:1) and an icon of
  three stacked bars, decorative, beside the name.

## Open questions for Cody

None blocking; the pages are built with the sources that need no permission. For him to do:
- Ask the Chicago Fed (NFCI), the Swiss National Bank (SARON) and the Bank of Japan (TONA) for
  permission to show their figures on accessibletrader.com, and Bitstamp for its market data licence.
- Register a BEA key, later (the EIA key was registered 2026-12-27).
- Stage 7: the Brevo key and a postal address.

## Progress

- 2026-12-27: discussion recorded; site copied read-only to `att-website-prep/markets/` (without
  `config.php`); source terms checked (above); accessibility lead's
  decisions recorded (above). Core wording (`MarketsWords`, `BigPictureWording`, `WhatChanged`) with
  22 tests, five sabotages red. Collecting the banks' 2027 dates found the app's Fed December 2027
  meeting wrong (fixed, 8fe6f8e2).
- 2026-12-27: Markets at a glance and the new home order (fb897dca); the big picture charts, their
  weekly tables and Listen, after the accessibility lead's review (above); the market icons and
  accents (lead's before and after reviews: pass); the calendar page data first, with its columns
  lined up (lead's before and after reviews: pass).
- 2026-12-27 (independent review): the site's keyboard focus ring is navy in the light theme
  (`--brand-primary`, 13.08:1 or more on the light grounds; the gold was 2.12:1 to 2.44:1) and gold on navy
  in the header, footer and CTA bands (6.18:1), with dark theme unchanged (gold, 8.78:1 or more);
  form fields show a 2 px ring in those colours. "On this page" links now say their section's full
  heading (home's "A free account, in your browser"; the big picture's "The big picture in three
  sentences" and "Interbank and overnight lending"); when signed in, the home account entry
  becomes "Your account" with the section heading. The home stat band and the `/markets` cards
  keep the page from scrolling at 400% text (the columns may shrink and words break); the
  `/markets` cards now span the full container (the 46rem list cap had left a third of the row
  empty) and the list keeps its semantics (`role="list"`). The morning email page's home link now
  says "Back to Accessible Trade Terminal" (it said "Accessible Trader"), with a test that fails
  with the old text. Checks: `check-icons.php` "icons: ok"; the calendar check prints "spill:
  none" and "aligned: true" on all five lines; no horizontal page scroll at 320 px, at 200% text
  from 640 to 1440 px, or at 400% text on the home and `/markets` pages; the markets tests pass.
- 2026-12-27 (the review merged): every change above was kept. Claude's ring measure
  (`check-focus-rings.mjs`, the colour just outside each side of the ring, not the parent's
  background) found the skip link's ring navy on navy, 1:1, so `.skip-link:focus-visible` joined
  the gold list. Worst ring now 6.18:1 light, 8.43:1 dark; the accessibility lead's after review
  passed. Focus is not hidden: the header is not sticky, and no focusable in a table sits under a
  sticky cell at 320 px. Still open: the home page at 320 px with 200% text is 454 px wide in a
  305 px window (it was before the review too; WCAG 1.4.10).
- 2026-12-28 (product first, Cody approved): names, home order, Global macro metrics, Latest company
  filings (`MarketsFilings`, 18 sabotages red in Debug and Release), `/macro` with the 301,
  `/accessibility`, five feature groups, titles, the Listen hint, and reflow at 320 px with 200%
  text (`check-reflow.mjs`, 52 views clear). Accessibility lead's after review (read from code): no
  critical or serious findings. Applied: the Why paragraph no longer claims "every accessibility
  standard" ("fully usable without sight"); the statement says the Chrome checks run before each
  release of these pages (not "on every change": they are run by hand), names Orca on Linux, and
  says the courts and the DOJ "have pointed to" WCAG; "Every control works from the keyboard" (was
  "has a keyboard shortcut"); `role="list"` on the "On this page" lists; the middle dots between
  links hidden from screen readers; "Read the story" under the "How it started" heading (it said
  the heading twice); the global wrap rule is `break-word`, not `anywhere`, so it cannot shrink a
  flex or grid item's narrowest width (reflow still clears all 52 views; with the rule removed
  /sources, /accessibility and /features overflow). Kept on purpose: the hero's "Built to WCAG 2.2
  AA, and it still looks like a terminal should" (Cody's own point) and the teachers section in the
  statement (Cody asked for it there). Not done: `role="main"` and the `aria-label` on `<main>`
  in `layout.php` (every page, not this change), and fewer named regions on the home page.
