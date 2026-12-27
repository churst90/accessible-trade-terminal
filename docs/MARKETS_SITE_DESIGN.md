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

An honest note on the page: how well these indicators lead is mixed (the US curve inverted in 2022
and the expected recession did not come on that schedule). Later, the Strategy Lab tests how much
each one actually led markets, and that becomes a research page nobody else has.

### The five market pages (`/stocks`, `/crypto`, `/forex`, `/bonds`, `/indices`)

Fixed headings on each:
1. **What it is:** a short plain-language paragraph.
2. **Today, in words:** one or two sentences, daily, from data we may show.
3. **Hours and holidays:** when it trades, early closes, the next holiday ("crypto never closes").
4. **What moves it:** the calendar releases and big picture sections that matter for this market,
   linked (bonds: the yield curves; forex: the central bank rates; all: the Fed).
5. **Trading it in Accessible Trader:** the venues the terminal supports for it, and "Open on the
   chart".
6. **Learn more:** the terms that matter for this market, and research write-ups about it.

With an account, each page has **Follow this market** (it feeds the morning email).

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

### Calendar (`/calendar`, `/calendar.ics`)

Built from the terminal's own release calendar (`MarketEventCalendar`, `us_events_seed.json`: CPI,
jobs, GDP, PPI and Fed decisions through December 2027, with past figures), plus the other central
banks' meeting dates. By week, as a table: day and time (US Eastern and UTC), what is released, plain
words on what it measures and why markets care, the previous figure, and the actual once it is out.
No consensus forecasts. Fed expectations from Kalshi only where its terms allow display. The .ics
file needs no account.

### Credits (`/sources`)

Every source, what we take from it, its terms page, and the credit wording it asks for. Each page's
"Figures as of" line links here.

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
  everyone.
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
5. The five market pages.
6. Account pieces: Follow this market, Today for you, email settings (WebHost account pages).
7. The email, once Cody adds the Brevo key and the postal address.
8. Strategy Lab: how much each leading indicator actually led markets; a research page.

## Open questions for Cody

- None blocking. Stage 7 needs the Brevo key and a postal address from him.

## Progress

- 2026-12-27: discussion recorded; site copied read-only to `att-website-prep/markets/` (without
  `config.php`); source terms being checked.
