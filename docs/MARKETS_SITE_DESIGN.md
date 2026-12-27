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
- the five market pages (stocks, crypto, forex, bonds, indices);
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

The home page stays about the product: the hero (what Accessible Trader is, Open the chart, Download)
comes first. Straight after it, a short section **Today in the markets** with only what changes and
catches attention, never tables:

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

### The big picture (`/big-picture`)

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

### The five market pages (`/stocks`, `/crypto`, `/forex`, `/bonds`, `/indices`)

Fixed headings on each (names and ids final, see "How the five pages are built" below): **What it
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

#### How the five pages are built (decided 2026-12-27, before markup; built the same day)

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
  `market.php`; everything dated comes from the chart server in `/chart/api/markets` as `markets`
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

### Calendar (`/calendar`, `/chart/api/markets/calendar.ics`)

Built from the terminal's own release calendar (`MarketEventCalendar`, `us_events_seed.json`: CPI,
jobs, GDP, PPI and Fed decisions through December 2027, with past figures), plus the other central
banks' meeting dates. By week, as a table: day and time (US Eastern and UTC), what is released, plain
words on what it measures and why markets care, the previous figure, and the actual once it is out.
No consensus forecasts. Fed expectations from Kalshi only where its terms allow display. The .ics
file needs no account.

### Credits (`/sources`)

Every source, what we take from it, its terms page, and the credit wording it asks for. Each page's
"Figures as of" line links here.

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

## Accessibility decisions (accessibility lead, before any markup, 2026-12-27)

- Home: "Today in the markets" right after the "On this page" list, which gets "Markets today" as its
  first entry; a section with an h2, the three sentences as a lead paragraph, h3 "What changed" and h3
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
  JSON at `/chart/api/markets`. It never runs on the desktop or for a visitor; one fetch serves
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
3. WebHost: daily refresh, saved snapshot, `/chart/api/markets`. Tests.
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
   `/calendar` built 2026-12-27 (`MarketsCalendar`, in `/chart/api/markets` as `calendar`): a
   central bank decision still ahead shows the rate now as Previous; once past, Actual is the rate
   only when the big picture's figure is dated on or after the decision day, else "See <the bank>".
   GDP of 0.0% says "Flat". Each day's table sits in the big picture's scroll box, named by its day
   heading (lead's after review: at 320 px the four columns broke words mid-word; with the box they
   stay whole and only the box scrolls sideways). The file is saved as `economic-calendar.ics`. The calendar file is served by the chart
   server at `/chart/api/markets/calendar.ics`, which the site already passes through, so the
   site needs no new route; each event has a fixed UID so an app following it updates the event
   instead of adding a copy. The nav item Markets is set in the live `config.php`, so adding it is
   a deploy step for Cody (or with his go).
5. The five market pages and the `/markets` hub. Core and the site pages built 2026-12-27 (see "How
   the five pages are built"); to do: render at 320 px, the lead's after review, a screen reader
   pass on one page.
6. Account pieces: Follow this market, Today for you, email settings (WebHost account pages). Built
   2026-12-27. What was built: the sections What changed, one list per followed market, coming up
   (today and tomorrow, the week on Mondays), the week ahead and the big picture; when, which days,
   how long and quiet days. **The email defaults to off** (Cody's choice was "defaults so nobody starts
   with an empty form": the sections are on, the sending is not, since nothing is sent yet). A time
   zone not on the list falls back to New York. Not built: "major releases or everything", the big
   picture's countries, watchlist, paper account, filings, research and the sign-up question.
   The site asks the chart server on the same machine (`/chart/account/markets` and `/today`) with
   the visitor's own sign-in cookie only; the Follow button posts to the chart server, which checks
   the Origin and sends the browser back to `/{market}?followed=1#follow-done`. The page shows the
   notice only when the saved state agrees, focuses it, and drops the query.
7. The email, once Cody adds the Brevo key and the postal address.
8. Strategy Lab: how much each leading indicator actually led markets; a research page.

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
