# Accessible Trader — User Manual

This is the full reference manual for Accessible Trader. It explains every part of
the terminal in depth: what each feature does, when you would reach for it, the
keys that drive it, and the speech you should expect to hear as you go. It does not
assume you already trade: a term is explained the first time it matters, the
indicator primer and the risk chapter are written for someone new to markets, and
the glossary at the end defines everything in a sentence.

If all you want is a one-line-per-shortcut crib sheet, press **F1** inside the app
or read `SHORTCUTS.md`. If you are brand new, the shorter `QUICKSTART.md`
(Quick Start Guide) is a gentler tour. This manual is the place to come when you want to actually operate a
feature and understand what it is doing.

## How to read this manual

- **Keys** appear inline, like Alt+K or Alt+Shift+T. A chord such as Alt+Shift+T
  means hold Alt and Shift together, then press T.
- **Spoken feedback** is written in quotation marks exactly as the application says
  it, for example "Loading history…". When a value changes with your symbol or
  price, it is shown in braces, like "{Symbol} on {Provider}, {Timeframe}. Ready."
- **Keys are the same everywhere:** the desktop apps and the browser use the same chords,
  including Alt+Shift+letter for the drawing tools and the detailed point summary. The
  Platform Support chapter lists the few a browser keeps for itself.

---

## Contents

1. [Getting Oriented](#getting-oriented) — what it is, the Hybrid Voice model, the soundscape
2. [Loading a Market](#loading-a-market) — API keys, the market/provider/symbol/timeframe cascade, live vs. historical
3. [How a Chart Is Laid Out](#how-a-chart-is-laid-out) — panes, axes, series, components, levels, zones, chart types, Heikin-Ashi
4. [Market Watch and Screening](#market-watch-and-screening) — watchlists, the screen builder, running a screen
5. [Reading the Chart](#reading-the-chart) — navigation, scanning for events, market events on the chart, headlines (SEC filings, Finnhub), the Alt+P market pulse, the Alt+U catch-up, the Ctrl+Alt+B morning brief, the Alt+G Go bar, playback, bar replay, point analysis
6. [Analysis Tools](#analysis-tools) — an indicator primer, indicators, market structure, chart formations, value zones, the respect report, the asset dossier, quick trade, drawing tools, volume profile, heatmap, the object tree
7. [AI, Narration, and the Journal](#ai-narration-and-the-journal) — what speaks when, the AI analyst, auto-narration, the session record
8. [Trading](#trading) — paper mode, order types, protective and trailing exits, the live review, fills, positions, the order book
9. [Risk Management](#risk-management) — preserving capital, stops, sizing, reward-to-risk, the environment check
10. [Automation](#automation) — alerts, strategies, custom scripts, the Strategy Lab
11. [Monitoring When You Are Not Looking](#monitoring-when-you-are-not-looking) — where announcements go, other tabs, the browser closed, the tray
12. [Customizing](#customizing) — settings, the sound designer, tabs and workspaces, sharing your setup, shared charts and remote assistance (website and desktop)
13. [The Tactile Display](#the-tactile-display) — the Dot Pad, enabling braille output, reading the chart by touch
14. [Platform Support](#platform-support) — per-OS notes, which version to use, the browser-reserved chords
15. [Glossary](#glossary)

---

## Getting Oriented

Accessible Trader is a full trading terminal — real-time and historical data across
stocks, crypto, forex and more — built so that none of it depends on sight. Every
function, from placing a drawing tool to tuning an indicator's timbre to submitting
an order, is reachable from the keyboard, and nothing requires a mouse. What makes
the application different from a conventional platform with a screen reader bolted
on is that it was designed around sound from the start, and it treats your screen
reader and its own audio engine as two halves of one instrument.

It is also a news desk. You cannot make a trade without all the information there is, and that
includes the headlines, so the terminal gathers it the way a Bloomberg Terminal does: market
events and company earnings on the bars they happened on, SEC filings and news wires on the bars
and in a list, a one-sentence market pulse, what changed while you were away, and a morning brief
of all three. *Reading the Chart* covers each of them.

In any text field the editing keys belong to the field: Ctrl+V pastes, Ctrl+C copies, Ctrl+X cuts,
Ctrl+A selects all, Ctrl+Z and Ctrl+Y undo and redo, Ctrl with Left and Right moves by word,
Ctrl+Backspace deletes a word, and Ctrl+Home and Ctrl+End go to the start and end. The function keys,
Escape, chords with Alt, and Ctrl+T, Ctrl+W, Ctrl+Tab and Ctrl+Space still reach the terminal from a
field. On a Mac these are the Command chords, as always.

### The Hybrid Voice model

The central idea, which everything else builds on, is what the application calls the
Hybrid Voice model. Your screen reader and the built-in sonification engine carry
different kinds of information at the same time, and neither replaces the other.

Your screen reader — NVDA, JAWS, Narrator, VoiceOver, TalkBack, or Orca on the web
host — handles everything exact and textual: the precise open, high, low and close
when you land on a candle; an indicator's exact reading when you move to it; dialog
labels, menu items and settings; and the confirmation messages after you act. If
you need a number, the screen reader is where it comes from.

**On the Windows desktop client, the terminal speaks to NVDA and JAWS directly**, rather than
through the page. That is not a preference, it is a necessity: the chart there is drawn on a
native canvas laid over the web view, so while the chart has focus your screen reader is not
reading the page at all and anything announced through the page reaches nobody. Whichever of the
two is running is used, and one started *after* the terminal is picked up within a couple of
seconds. Nothing needs configuring; if neither is running the terminal falls back to the page,
and if that cannot work either it says so in the Journal (Ctrl+Alt+Shift+J) rather than simply
going quiet. The Journal also records which of the three routes is carrying speech, which is the
first thing to look at if the terminal is ever silent.

On the web host there is no such split — the whole surface is the page — so any screen reader
that reads a web page works without special handling.

The sonification engine handles everything continuous and structural: the rising and
falling pitch of price as it moves through time, the tonal texture of an oscillator
as it swings overbought or oversold, distinct bell tones for events like crossovers
and divergences, the stereo position that tells you where in the visible window you
are, and volume that scales with how significant a move is. If you need a shape — a
trend, a rhythm, a sense of where pressure is building — the audio engine is where
it comes from.

The point of running both together is that you perceive precise values and broad
structure at once, which is something a conventional chart cannot offer in either
direction. During playback you hear them in concert: the screen reader speaks each
bar's numbers while the engine plays that bar's sonic shape. You can also lean on
one alone — silence the audio and work by speech, or mute speech and listen to pure
shape — and later chapters show you how to toggle each as the task demands.

### The soundscape

Because so much of the terminal speaks in sound, it is worth learning the vocabulary
once; after that it becomes second nature and you will stop having to think about it.

Pitch maps to value, everywhere and consistently. Higher pitch means a higher price
or a higher indicator reading; lower pitch means lower. A rising trend is a rising
pitch; a sell-off slides downward. For oscillators that have a centre line — an RSI,
a MACD — pitch rises above a mid-point for positive readings and falls below it for
negative ones, so zero has a recognisable pitch you come to know by feel.

The *kind* of sound — its timbre, the tonal colour rather than the pitch — tells you
where a value sits relative to the structure that matters. Every voice is built on a
warm sine base with a slight coloring blended in, and the coloring carries the
meaning: an oscillator takes on a brighter square tinge above its midline and a
softer triangle warmth below it, so you can hear which side you are on without
checking a number — and the midline is the indicator's own (RSI's 50, a zero-line oscillator's
zero, Cipher B's RSI and Stochastic lines' 50), wherever the pane happens to be scrolled or zoomed; a candle's body adds a deep sub-octave weight that grows with the
body's size — a big conviction candle sounds *heavier* than a doji at the same
loudness, so size reads as character rather than volume — and wicks ring as clean
pings whose grit grows with their length, the upper wick a bright tone and the lower
a deep one, each roughening in proportion to its own reach so a candle with a long
tail below and none above is unmistakable by ear. The volume bars sit a perfect
fourth below the body — E4 on an up bar, E3 on a down bar, against the body's A4 and
A3 — so the bed is audibly under the candle rather than on it, and neither lands on a
wick. Volume takes its up or down tone from the candle
because it is coloured by the candle; every other bar — MACD's histogram, Cipher B's Wave Gap
and Money Flow when read as histograms, PPO, CMF, Force Index — takes it from its own value, the higher tone above zero
and the lower below, the side it is drawn on and the sign you hear spoken. And when a reading pushes into an
overbought or oversold extreme — on a bounded oscillator such as RSI, Stochastics,
MFI, CCI, Williams %R, or the Ultimate Oscillator — a noise texture roughens the
tone so the extremity itself is audible. Inside the normal range there is no texture at all. It is a pronounced roughness, not a faint
wash, and you can set how strong it is per level with the **Zone Texture** slider in
an indicator's properties (P), under Reference Levels. You learn to hear "deep
oversold" the way a sighted trader sees a line pinned to the bottom of its range.
Noise always means a zone: a line with no overbought or oversold zone, such as MACD, its
Signal line or Aroon, the price line, and the volume bars are clean on every bar.

On top of the continuous tones, discrete events ring as short bells, and each event
type has its own bell so you can tell them apart by ear: a smooth sine bell for
crossovers, a bright metallic triangle bell for divergences, a high pure crystal
bell for support and resistance levels, a shimmering detuned pair for
high-confluence signals, and a rich multi-harmonic blend for momentum signals. When
a bell catches your attention during playback you can stop and read the exact event
through your screen reader.

Reference levels themselves (the 30/70 lines on an RSI, a zero line, your own levels)
speak up in three stages as a value interacts with them. Approaching a level —
within about five percent, not yet across — fires one very short, very high ping
(1,400 hertz), louder the closer the value sits to the line; it is a "heads up,
almost there" cue and fires once per approach. Crossing the level rings a two-note
chirp: rising pitch for an upward cross, falling for a downward one. And when a
value has *stayed* beyond the level for several bars, a single low, longer tone
(220 hertz) confirms "still out there". These are navigation cues, not trade
signals — they are not written to the Journal, and none of them changes with your
strategy setup. If you hear one lone high beep while arrowing across an RSI, that is
the approach ping.

While you arrow left and right, these sounds follow the **component you are on** and only the levels
it answers to. Arrowing Cipher B's money flow does not ring for its WaveTrend nearing 60, or for an RSI
in another pane nearing 70. Move to that line and you hear its cues. A line you drew on the price chart
is the exception: its crossing chirp sounds whatever has focus, because price crosses it.

By default you hear only the focused component. To also hear a quiet tick for each of the indicator's
other markers on the bar (its other dots, crosses and arrows), turn on **Tick other markers on the bar while
navigating** on the Sonification tab of Settings. The ticks then follow the focused component's own tone,
so a bar carrying three markers sounds different from a bar carrying one.

Speech follows the same rule. Arrowing Cipher A's Trend Turned Up (the green dot) names it, not the
Bullish Conditions diamond on the same candle, and arrowing Cipher B does not name Cipher A's markers. To hear the
other markers on the bar named after your reading (the same indicator's other markers and those of
other indicators on the price pane), turn on **Announce other markers on the bar while navigating** on the Speech
tab. Chart patterns, cycle marks, your own text labels and nearby support and resistance are about
the whole chart and are spoken either way, and narration as bars close keeps its own rules.

**Adding a level of your own.** Press `0` with an indicator focused that sits in its own pane, and
the terminal puts a reference line on that pane's **neutral** — the value the reading swings about.
For MACD, momentum and the other zero-centred readings that is zero. For RSI, Stochastic and MFI,
which run 0 to 100, it is **50**. For Williams %R, which runs −100 to 0, it is **−50**. Where the
indicator already declares its own midline — RSI ships one at 50 — `0` switches that line on or off
rather than adding a second one at the same value.

`0` does nothing on the price chart (candles, the price line, and lines drawn over price such as a
moving average) or on an indicator that declares no neutral; you hear *"No reference level applies
to"* and the series name. To mark a price, draw a horizontal line.

You will hear which one you got — *"Zero line added"* or *"Midpoint added at 50"*. From then on that
line speaks and pings like any other, so you can hear the reading approach and cross it. Ctrl+Left and
Ctrl+Right jump to those crossings too: the midline is one of the places that key stops, alongside
the overbought and oversold lines.

**Removing one.** Press `0` again on the same pane and the line comes off. Levels an indicator
declared for itself — an RSI's 30 and 70 lines — are never removed this way, because they are part of
what the indicator is; those live in Properties. Properties also gives every level a Remove button, a
colour, a line style, a thickness, and a choice of which crossings to report: either direction, only
rising through, or only falling through. All of it is saved with the workspace and survives a
restart, and "Reset to defaults" restores the indicator's own levels while leaving yours alone.

**Horizontal and vertical lines you draw** play the same crossing chirp. A horizontal line chirps
when you move to a bar whose close is on the other side of it from the bar before (rising for an
upward cross, falling for a downward one). A vertical line chirps when you move onto its bar or jump
past it. Hidden drawings are silent, and F3 silences them with the other chart sounds. On the candles
or the price line, Ctrl+Left and Ctrl+Right stop at those crossings and at vertical lines, together
with trend-line crossings, nearest first: *"Price crosses above horizontal line at 64,250"*,
*"Vertical line at"* and the time. With a horizontal line focused, the keys walk that line's crossings.

Two more cues round out the picture. Stereo position places you in time: the
leftmost visible bar plays hard in the left channel and the rightmost hard in the
right, so as playback advances or you move the cursor rightward the sound travels
across the stereo field and you feel your position in the window without a spoken
word. And the engine layers sound by depth — quieter background tones for long-term
context, mid-level tones for the main price and oscillator voices, and the loudest
layer reserved for signals and event bells — so an important event cuts through the
continuous wash instead of competing with it at the same volume.

None of this needs to be memorised before you start. Load a chart, press the right
arrow a few times, and let the pitch move with the price; the rest of the vocabulary
arrives naturally as you meet it in the chapters that follow.

---

## Loading a Market

When the terminal first opens it is deliberately quiet. There is no chart, no
symbol, and no spoken greeting — just an empty workspace waiting for you to tell it
what to look at. That silence is intentional: the application never assumes which
market you trade or whose data you pay for. This chapter takes you from that blank
start to a live, navigable chart, and explains what you will hear at each step so
you always know where you are in the process.

The whole sequence is short once it is familiar: connect a data source if the
provider needs credentials, pick a market, provider, symbol and timeframe from the
toolbar, and press Load. The terminal then fetches recent history, announces that
the chart is ready, and — where the provider supports it — begins streaming live
bars.

### Connecting a data source

Market data comes from providers, and many of them require an account and an API
key before they will return anything. You manage those credentials in the API key
manager, which you open with Alt+K. Your screen reader announces the dialog as
"API Keys", and it opens on a list of any profiles you have already configured,
followed by a form for adding a new one.

A profile is one set of credentials for one provider in one environment. The
"Add New Profile" form walks top to bottom: choose the **Provider** (Alpaca,
Binance, Coinbase, Gemini, Kraken, Kraken Futures, Oanda, Polygon, Schwab and the
rest, or "Custom" — note that **Kraken Futures is its own venue, not a setting on
Kraken**: it has a different host, different request signing, and API keys you mint
separately, so it needs its own profile), give
the profile a **Profile Name** you will recognise later — the placeholder suggests
something like "Alpaca Paper" — and set the **Environment** to either Paper or
Live. Paper points the provider at its simulated/sandbox endpoints; Live uses your
real, funded account. Below that you set the **Market Type** (Spot, Futures, Crypto
or Stocks) and then enter the **API Key**, the **API Secret**, and, only if your
provider issues one, a **Passphrase** (it is labelled Optional and you can leave it
blank for providers that do not use one; for Hyperliquid the same field is named "Vault or
subaccount", described below). All three secret fields are masked.

**Hyperliquid** (perpetuals and spot on Hyperliquid's own chain, margined in USDC; not
available to United States persons or in Ontario) trades through an *agent wallet*, a key
that can place orders but cannot withdraw. Create one on app.hyperliquid.xyz under API and
approve it with your main wallet. Then, in the profile, put your **main wallet address**
(0x and 40 characters) in API Key and the **agent's private key** in API Secret. If you
paste the main wallet's own private key, the profile is refused before anything is sent,
because that key could withdraw everything. A Paper profile uses Hyperliquid's testnet, a
separate account with its own test funds. Market data needs no key at all. Trailing stops
are not offered, because Hyperliquid has none.
Fills, partial fills, cancels and refusals on Hyperliquid are announced as the exchange sends
them, including orders you place on Hyperliquid's own website. A cancel or refusal you did not
ask for says why, for example "it is post-only and would have traded at once". If that stream
cannot connect, each order you place from the terminal is followed by asking Hyperliquid instead.
Each order and change of order is stamped to expire 60 seconds after it is sent, so one held up on
the way is refused rather than filled at a price that has since moved. If orders keep being
refused as expired, your computer's clock is probably wrong. Cancels are never stamped.
On a unified account, where your perpetuals trade from your spot USDC, the balance lists that
USDC once. The Funding Rate indicator (Alt+A, Derivatives) on a Hyperliquid chart reads
Hyperliquid's own funding. Hyperliquid pays every hour, and the indicator says that hourly rate
times eight, "per 8 hours", so its levels mean the same as on exchanges that pay every 8 hours.
For the numbers right now, type `FUND` in the Go bar (Alt+G): it says the chart's funding per
8 hours, who pays whom and what that comes to over a year, open interest in the coin and in
dollars, the mark price against the oracle (index), and the last 24 hours' volume. It asks
Hyperliquid each time; on another exchange it says that exchange does not give them.
Hyperliquid's Futures list also holds markets other firms run on it (shares such as
xyz:TSLA-PERP, gold, indices), named with the firm's prefix. They chart, stream and show funding
like the rest, and they trade like the rest. Each firm keeps its own margin: on an ordinary
Hyperliquid account you move USDC to that firm's margin on Hyperliquid's website first (the
terminal does not move money), and an order with none there is refused and says so. A unified
account trades them from its spot USDC. Each firm's margin is listed as its own balance, such
as USDC-PERPS-XYZ, and your positions and open orders on them are listed with the rest.
Hyperliquid also runs **TWAP** orders: choose TWAP in the ticket's Type list, give the size and
how many minutes to spread it over, and Hyperliquid buys or sells a small market slice about every
30 seconds until the time is up (tick "Randomize slice sizes" to vary them). A running TWAP is
listed with your open orders as "TWAP 48 of 1,707 done at 1,688 average, over 1440 minutes, ends
15:25 UTC", and Cancel stops it; what it already traded stays traded. It is heard when it starts
and when it ends (finished, stopped, or stopped by Hyperliquid with the reason), not at each
slice. A TWAP carries no stop or target, cannot be changed (cancel it and place another), and is
not simulated by paper trading. Its slices are not listed among your fills. Its Price cell says
"none filled yet" until the first slice, then "average" and the average so far. Minutes below 1
are marked in the ticket and stop Place, as a quantity of zero does.
To trade a **subaccount** or a **vault** you lead, put its address in the profile's third field,
which for Hyperliquid is named "Vault or subaccount" (Passphrase on other providers); leave it
empty to trade your main account. For Hyperliquid that field is plain text, not hidden like a
password, so you can read back the address you pasted; one that is not an address, or is your
main address, is refused when you Save. Changing the provider empties the field. The main account and agent key stay as they are: Hyperliquid
has the main account's agent sign for the subaccount or vault. Balances, positions, open orders
and announced fills are then that subaccount's or vault's. An entry that is not an address, or is
your main address, stops the profile before anything is sent. For two accounts at once, make two
profiles.
Hyperliquid also offers a **dead-man's switch**, off unless you turn it on: in Settings (F12),
General tab, Trading, tick "Dead-man's switch", set "Dead-man's switch seconds" (30 to 3600,
60 by default) and Save. A number outside 30 to 3600 is corrected and the terminal says so
("Dead-man's switch seconds must be 30 to 3600. Set to 30."). While the terminal runs it tells Hyperliquid every 20 seconds to cancel your open orders that many seconds from now, so the time
never comes. If the terminal crashes, the computer is forced off or the connection drops for
that long, Hyperliquid cancels every open order on the account, which may include your stops and
targets. Positions stay open. **Closing the terminal normally keeps your orders**, and so does
turning the switch off; both are heard ("Dead-man's switch off for Hyperliquid. Your open orders
there stay until you cancel them."). Turning it on is heard too, and if Hyperliquid cannot be
reached the terminal says so with the time the last setting still fires. Hyperliquid allows ten
firings a day. It is not on the website's terminal, which never trades real money. Not tried
against Hyperliquid itself yet.

**Kalshi** takes its **Key ID** in API Key and the whole **private key file** it gave you
in API Secret; Paper is Kalshi's demo venue. **Coinbase futures** use your ordinary
Coinbase key. Both are described in the Trading chapter.

Everything the profile stores — the secrets *and* the profile list itself (which
providers you use, the nicknames, the environments) — is held in your operating
system's encrypted credential storage, never in a plain-text file on disk.

Activate the **Save Profile** button. If it is the first profile for that provider,
or the provider has no active profile yet, the terminal makes it the active one and
says "Profile {name} saved and activated". Otherwise you hear "Profile {name} saved.
Press Activate on it to use it." A profile must be the active one for its provider
before its data or trading access is used in the current session; if you keep more
than one profile for a provider, say a Paper profile and a Live profile, select the
one you want and press **Activate**, and you will hear "{name} set as active". The active profile is
read back in bold in the profile list so you can confirm at a glance which
environment you are about to trade against. This Paper/Live distinction matters
later when you place real orders, so it is worth getting into the habit of checking
it here first.

Schwab is the one provider that does not take a typed key, because it uses a
browser sign-in instead. For a Schwab profile you will see a **Sign in** button;
activating it announces "Opening Schwab sign-in in browser", hands you off to
Schwab's own login in your default browser, and on return confirms "Schwab sign-in
complete for {name}".

**A wrong clock is said.** Venues stamp every signed request with the time and refuse one whose
time is too far from theirs, usually with words that do not mention the clock. The terminal
compares this computer's clock with the time on each venue's answers, and when three answers in
a row are more than 15 seconds off the same way it says, once: "This computer's clock is about 60
seconds fast next to Kraken's. Venues refuse signed orders when the clock is off, and the newest
bar's time will be wrong. Set the clock to sync automatically." In Windows that is Settings,
Time and language, Date and time, **Set time automatically** on.

Not every provider needs a key. Several crypto sources and the free historical
archives chart happily with no credentials at all, so if you only want to study
those you can skip this dialog entirely and go straight to the toolbar. The
terminal will tell you, in the next step, on the rare occasion a key is actually
missing — you do not have to memorise which providers need one.

### The toolbar, in two rows

The toolbar has two rows and they divide by purpose, which is worth learning once
because it tells you where to look for anything.

The **first row is the buttons.** Left to right it holds the object tree and the sound
designer; then the trading dashboard, order book, strategies, **Watch lists** (and
the screener), **Levels** (the respect report), **Market events**, **Trade journal** and
**AI analyst**; then alerts and API keys (with **Deposit** when the
connected exchange gives deposit addresses; Withdraw is switched off in this release); then save and load workspace;
**Share chart** (and, on the website, **Remote assistance**); then settings and help. After those come the controls that change how the
chart is shown: pan left and right, zoom in and out, the **Chart type** list (candles,
Heikin Ashi, line, Renko and the rest), the settings button for a brick chart (named after
it: **Brick settings** on Renko, **Kagi settings** on Kagi, and so on), the **Price
scale** list (regular, logarithmic, percent, indexed to 100), and **Replay**, a pressed-state toggle your
screen reader announces as on or off. The things you put *on* a chart — **Add indicator**,
**Drawing tools**, **Scripts** and the two indicator template buttons — sit on the bar under the
chart instead. Every
button that opens a dialog has a keyboard shortcut named in its tooltip, so the
toolbar is how you *find* a feature and the shortcut is how you reach it once you
know it is there.

While a dialog is open, the rest of the terminal is switched off — not merely covered
over. The toolbar, the tab bar, the chart, the indicator bar, the status bar and the
footer stop taking focus and disappear from your screen reader's view of the page
entirely, so Tab cannot walk out of the dialog and a stray review command cannot land
you on a toolbar button behind it. Escape brings all of it back, and focus with it: the
chart if that was the last dialog, or the dialog underneath if you had two open. The
one thing that keeps speaking is the terminal's own announcements — those live outside
the switched-off region on purpose.

The **second row builds the chart**: the market cascade described below, then
import (for your own data) and **Load chart**.

The buttons are icons. Each one's name is what your screen reader announces and
what its tooltip shows on hover, so nothing is lost by the icons carrying no text;
what was gained is the height — with a caption under every icon the toolbar took
three lines on an ordinary window and the chart was left less than half of it. If
you would rather see the names on screen, **Settings → Appearance → Toolbar
captions** puts a caption under every icon again. Some buttons only appear when
they apply — drawing tools and the chart toggles are hidden on analytics charts,
where they mean nothing.

### Focus mode

Press **Alt+Z**, or the **Focus mode** button on the bar under the chart, and the toolbar,
the tab bar, the indicator bar and the footer disappear; the chart takes their height. The
status line stays, because it is the visual mirror of what was just spoken, and it gains an
**Exit focus mode** button so there is always a visible way back. The terminal announces
both directions and names the chord when it turns on, since the controls it just hid were
also tab stops. Every shortcut still works in focus mode; only the bands are gone. It is
not saved — the next start opens with everything showing.

### Choosing what to chart

Everything you select to build a chart lives on the toolbar's second row, in the
order the terminal needs it: **Market**, **Provider**, an optional **Type**,
**Symbol**, and **Time**. There is no dedicated shortcut for these fields; you Tab
into the toolbar and Tab through them left to right, and your screen reader reads
each control's label and current value as you land on it.

These four selectors form a cascade — each choice decides what the next one can
offer. Choosing the **Market** (for example Crypto, Stock, or Forex) refills the
**Provider** list with the sources that cover that market and automatically selects
the first of them. Choosing a **Provider** refills the **Symbol** list and the
available timeframes and, again, selects the first symbol for you.

The Market list also holds one special entry, **Analytics**, which is where you chart
data feeds rather than tradeable instruments. When you pick it, an extra **Analytics type** selector appears right after
Market offering Economic, OnChain, Derivatives, and Sentiment; choose one and the
Provider and Symbol lists refill with that category's sources (FRED economic series,
on-chain metrics, funding/open-interest, Fear & Greed, weekly CFTC fund positioning,
daily short-sale volume for any US stock, and so on). For everything else
— actual markets you can trade — you simply never touch the Analytics entry. One consequence worth understanding: moving through this cascade does not
speak on its own — the terminal repopulates the dropdowns silently, and it is your
screen reader, reading each list as you open it with the arrow keys, that tells you
what is now available. So after picking a market, expect to arrow through the
Provider and Symbol lists to hear and confirm your choices rather than waiting for
an announcement.

Some providers split a market into a **Type** — most commonly Spot versus Futures
on crypto exchanges. When that distinction applies, a Type selector appears between
Provider and Symbol; when it does not, the field is simply absent and the Tab order
closes up around it.

The **Symbol** list is a standard dropdown rather than a search box. Open it and
type the first letters of a ticker to jump to it — typing "B" then "T" walks you
toward BTC pairs, for instance — exactly as you would in any list your screen
reader knows. A list too long to hold whole (more than 1,000 symbols; Alpaca's US stocks are over 14,000) has a
**Find symbol** box before it instead: type part of a ticker and, once you stop typing for
half a second, the terminal says how many match ("4 matches..."); the matches, at most 200 of them, are then in
the Symbol list, so type more of the ticker to narrow a long result. Past the Load button, the **timeframe quick picks** set the timeframe
in one press, and the one in use is announced as pressed. This is also where a missing credential surfaces: if the provider you
picked requires a key you have not configured, the Symbol list contains a single
entry reading "API key required", and the Load button stays disabled. An **Add key**
button appears beside the list; it opens API Keys (Alt+K). Add the key there, come
back, and the list fills in.

**Time** is two controls working together: a multiplier you type (1 to 999) and a
unit you choose — min, hr, day, wk, or mo. Together they read as a timeframe such
as 1 hr or 15 min; the default is 1 hr. When a provider advertises a set of common
timeframes, quick-pick buttons appear at the end of the row, after **Load chart**,
so you can jump straight to, for example, "Set timeframe to 1h" without touching the
multiplier — and so that Tab reaches Load right after the unit, not after a dozen
pills. A quick-pick sets the timeframe; Load still loads it.
The quick-picks are always the provider's *own* list — a button you can press is a
timeframe that provider genuinely serves. Two consequences follow. When a provider
offers exactly one timeframe (most analytics feeds — Fear and Greed, COT
positioning, short volume — are daily-only), the whole Time area disappears:
there is nothing to choose, and the timeframe still reads in the tab title and
the Shift+F1 context summary.

You are not limited to the quick-picks. Type any timeframe — 7 hr, 8 hr, 45 min, 2 wk —
and the terminal builds its candles from the largest timeframe the provider serves
that divides it evenly: 8 hours from 4-hour candles, 7 hours from 1-hour candles,
45 minutes from 15-minute candles. Nothing is said; the chart simply loads, and the
live candle and the alerts (with the browser closed too) follow the same timeframe.
A built timeframe that does not divide a day, like 7 hours, is counted from
1 January 1970 UTC, so its candles do not restart at midnight. Built from small
candles, a first load can hold fewer than the usual 200 bars: Bitstamp sends at
most 1,000 candles a request, so 7 hours from 1-hour candles gives about 140.

Only a timeframe that cannot be built is changed. Switch to a provider whose
candles are all longer than your timeframe (an hourly chart on a daily-only feed),
or one where no candle size divides it, and the terminal snaps to one it does
offer and tells you so — "provides 1d data only; timeframe set to 1d" — instead
of silently fetching nothing.

**An example.** You want Bitcoin against the dollar on Coinbase, one candle per hour. Tab
to Market and choose Crypto; the Provider list fills and selects its first exchange. Tab to
Provider and arrow to Coinbase. Tab past Type, leaving it on Spot, to Symbol, open the
list and type "BTC" to reach Bitcoin against the US dollar. Time is already 1 hr, so you are
done: Tab to Load chart. If the first provider and symbol the cascade picked are the ones
you want, you only need to choose the market.

### Loading the chart

With a symbol chosen, Tab to the **Load** button and activate it. The terminal
announces "Loading history…", interrupting whatever was being said, while it
fetches the most recent bars. When the data is in and the chart is built, it
announces the full identity of what you are now looking at — "{Symbol} on
{Provider}, {Timeframe}. Ready.", for example "BTC/USDT on Binance, 1h. Ready." —
again interrupting so you hear it immediately. That "Ready." is your cue that the
chart is populated and every navigation and playback command in the rest of this
manual is now live.

If the fetch fails — a bad or inactive key, a provider outage, an unsupported
symbol — you hear "Chart failed to load." instead, and the toolbar shows a matching
error such as "Chart load failed. Check provider settings." The usual fixes are to
confirm the right profile is active (Alt+K) and that the symbol is one the provider
actually serves.

At any later moment you can re-hear what is loaded without touching the toolbar:
press Shift+F1 and the terminal announces the current symbol, provider, and timeframe.
This is handy after you have been deep in navigation for a while and want to
reconfirm the instrument before acting on it.

Once you are used to the toolbar you rarely need to Tab back to it. `Ctrl+Alt+Shift+L`
loads the chart from wherever you are — it does exactly what activating the **Load**
button does. If you have not yet chosen enough to load anything it says so rather than
doing nothing quietly: *"Cannot load yet. Choose a market, provider, and symbol first."*
That makes it safe to reach for out of habit; the worst case is a sentence telling you
what is still missing.

### Knowing whether your data is live

A loaded chart is not automatically a live one. After the "Ready." announcement the
terminal keeps working in the background: it fills in any gap between the history it
fetched and the present moment, and then, if the provider streams, it switches to
receiving real-time ticks. There is no separate "you are live now" banner, so the
terminal tells you in the language it uses everywhere else — sound and speech.

The clearest signal is a closing bar. Once a live stream is running, each time the
current bar closes and a new one opens you hear a short bell and an announcement in
the shape "BTCUSDT 1m: close {price} at {time}, {pattern}. New bar: Open {price} at {time}."
For example "BTCUSDT 1m: close 42,500 at 14:32, Doji. New bar: Open 42,510 at 14:33." (On a daily or longer
chart each bar is named by its date: "on April 9 2026".) Every bar close names its chart, focused or
not, so closes from several tabs can be told apart. Those rolling new-bar announcements are the
sound of a live feed; their arrival is your confirmation that data is flowing. (If
you find them distracting you can switch them off in settings, so treat their
presence, not their absence, as the positive signal.)

To check the live edge deliberately, press Backslash (\\) to jump the cursor to the
most recent bar. If you navigate forward past the end of the fetched data into time
that has not happened yet, the terminal says "No live data yet", which tells you
you have run off the end of what exists rather than that anything is wrong. A
provider that offers only historical data — or a live connection that has not come
up — simply never produces those new-bar bells; the chart stays perfectly usable
for study, it just is not advancing on its own.

### Switching markets later

You are not locked into your first choice. Return to the toolbar at any time,
change any selector, and press Load again to replace the chart. One case is worth a
heads-up: if you load an analytics provider — chosen through the **Analytics** entry
in the Market dropdown, one that returns single scalar metrics like an economic
series rather than OHLCV candles — onto a tab that already
holds indicators or drawings, those tools cannot apply to a non-candle series, so
the terminal stops to confirm with a "Switching to analytics" dialog. It offers
three choices: "Continue (strip & load)" replaces the chart and removes the tools
that no longer fit, "Open in New Tab" loads the analytics series beside your
existing work and leaves it untouched, and "Cancel" backs out. When in doubt, open
it in a new tab so you keep both views.

With a chart loaded and confirmed live, you are ready to read the market itself —
which is where the next chapter, on moving through time bar by bar, begins.

---

### Your own data: the My Data market

The Market dropdown has one entry that isn't a market at all: **My Data** —
your own CSV files, charted with everything the terminal knows how to do.
Select it and the Symbol list shows what you've imported; an **Import**
button appears beside the cascade (or press Ctrl+Alt+Shift+I from
anywhere). The import dialog takes a file or — often easier with a screen
reader — pasted CSV text, and it tells you exactly what it understood before
anything loads: "Imported Household Budget: value series, 240 rows, January
2005 to June 2026."

Three file shapes are recognized from the header row. A file with
`date,open,high,low,close` (volume optional) charts as full candles — playback,
pattern announcements, even backtesting your own history. A file with a date
column plus any named number columns — `date,Income,Expenses,Net` — makes each
column its own loadable chart ("Budget — Income", "Budget — Expenses"). And a
file shaped `date,label,value` becomes **event markers**: add "My Events:
your-dataset" from the indicator dialog (Alt+A, category My Data) and each
event lands on the bar covering its date, spoken with its own label — put your
real fills on the chart where they happened and hear "Bought 0.5 BTC, 42,000"
as you arrow past. Dates read best as 2026-07-22; common spreadsheet formats
and unix timestamps also work, and the dialog has copyable templates for all
three shapes. Excel and LibreOffice users: File, Save As, CSV. If a file can't
be read safely the import is refused with the line number and reason — a
refused import beats a silently wrong chart.

Imported data doesn't have to live on its own chart. The indicator dialog's
**My Data** category puts any dataset ON the chart you're viewing, aligned to
its bars (sparser data holds its value between points, like the weekly COT
series does on a daily chart). "My Data: X" opens the dataset in its own pane
with every column navigable, and a Normalize-to-100 setting makes
different-sized columns comparable by shape. "My Data overlay: X" draws it on
the price pane itself, rebased so it starts where the chart was — from there
the two lines diverge by relative performance, in pitch as well as pixels.
For imported OHLCV data, "My Data ratio: X" adds the classic strength read:
the chart's close divided by yours, rising when the loaded symbol outperforms.

The same comparison works against any exchange symbol without importing
anything: the indicator dialog's **Overlays** category has "Compare symbol
(overlay)" and "Compare symbol (ratio)". Type the symbol (and optionally a
different provider — it defaults to the chart's own), and the second market
appears rebased on the price pane or as a strength ratio in its own pane,
always on the chart's timeframe so the bars line up one to one.

## How a Chart Is Laid Out

Every key in the next chapter moves through a structure. Sighted traders absorb that
structure in one glance and never name it; this chapter names it, because by ear you meet it
one piece at a time. If you already know what a price chart looks like, skim the headings and
read the part about components, levels and zones, which is specific to this terminal.

### A picture you can build at home

Take a sheet of paper and lay it on the desk in landscape, the long edge toward you. That
sheet is one **pane**. Run a ruler along its bottom edge, left to right: that is the **X
axis**, and it is time. The far left is the oldest bar you have loaded, the far right is
now, and every centimetre is one bar of the timeframe you chose: one minute, one hour, one
day. Stand a second ruler upright along the right-hand edge: that is the **Y axis**, and on
the top sheet it is price, low at the bottom, high at the top.

Now stand a row of matchsticks on the sheet, one per bar, each one placed where its price
sits on the upright ruler. Each matchstick is a **candle**. Its thick body runs from the
opening price to the closing price; the thin ends sticking out above and below are the
**wicks**, the highest and lowest prices touched during that bar. A long body is a decisive
bar; a body so short the candle is almost all wick is a bar where buyers and sellers ended
about where they started. Lay a length of thread across the tops of the matchsticks and you
have drawn the shape of price through time. That thread is what pitch plays for you: high on
the ruler is a high note, low is a low note, and the sound sweeps from your left speaker to
your right as the cursor moves along the bottom ruler.

Put a second sheet of paper directly below the first. It has the same bottom ruler, because
time is shared, but its own upright ruler with its own units. This sheet might be **volume**,
counted in shares or coins rather than dollars. A third sheet below that might be RSI, a
gauge that only ever reads between 0 and 100. Each sheet is a pane, and the whole stack,
sharing one timeline, is the chart.

### A pane is a Y axis

That is the whole definition. Things share a pane when they are measured in the same units,
and get their own pane when they are not.

- The **Main pane** is price. Candles live there, and so does every overlay measured in
  price: moving averages, Bollinger Bands, VWAP, Ichimoku, pivot levels. They sit on the same
  sheet because a moving average at 42,500 belongs beside a candle at 42,500.
- **Volume** has its own pane, because a volume of 1.2 million is not a price.
- **Every oscillator has its own pane.** RSI reads 0 to 100. MACD on Bitcoin swings by
  hundreds of dollars. Put them on one upright ruler and RSI's entire working range becomes a
  sliver at the bottom of MACD's, and by ear that sliver is one flat note. So each gets a
  pane of its own; two copies of the same indicator share one, because they are on the same
  scale.

Alt+PageUp and Alt+PageDown move between panes and name the one you land on. They stop at
the ends with the boundary tone rather than wrapping, because a silent jump from the bottom
of the chart back to the top is the one move you could not detect.

The price ruler itself can be **regular** (prices), **logarithmic** (equal distance is equal
percentage), **percent** (zero at the first visible close) or **indexed to 100** (that close is
100). Alt+L puts the focus on the toolbar's Price scale list, where the arrows reach all four;
`REG`, `PCT`, `IDX` and `LOG` in the Go bar choose one outright. Percent and Indexed move the
zero as you pan, which is why the layout describer names it rather than every arrow key.

**Bounded panes keep their scale.** An RSI pane always runs 0 to 100, at every zoom. An
unbounded pane, MACD or ATR, fits itself to the values in view. Most bounded indicators
(RSI, Stochastic, Williams %R, MFI, ADX, Aroon, Cipher B and others) declare their natural
range, and the volatility ones (ATR, Standard Deviation, Historical Volatility, Ulcer Index)
declare a floor, and the difference matters by ear: RSI 70 is
the same note on every chart, whereas a MACD reading is a note relative to whatever else is
in the window. Logarithmic switches the price pane's ruler, so equal distance means
equal percentage, which is the honest ruler for a history in which price multiplied. The ear
follows the same ruler: a level-pitched component in the price pane, the close line for one, takes
its pitch from where the value sits on the scale as drawn, so on a log chart the price halfway up
the pane is the note halfway up the sweep. Indicator panes are never on the log scale, on screen
or in sound.

**"Halfway up the sweep" means halfway in pitch, not halfway in hertz.** A pane's floor sounds
at 200 Hz and its ceiling at 1,000 Hz, and the steps between are musical: equal distances up the
pane are equal intervals, wherever you are in it. A whole pane spans about 28 semitones (a little
over two octaves), so a tenth of the pane is always a step of about 2.8 semitones, and the middle
of a pane sounds at about 447 Hz. A price riding high in the window moves as far by ear as one
riding low.

**What the price pane fits.** The price pane always sizes itself to hold everything drawn on
it: the candles *and* every visible overlay. A Bollinger band or a Keltner channel that swings
wider than the bars widens the pane rather than running off it. That is not only a picture
question, because the pane's range is also the pitch range. A band that ran off the pane would
sit at the very top or bottom pitch and sound as if it had stopped moving.

The cost is worth stating plainly. Adding a wide band compresses the price line into a smaller
share of the pane, and therefore into a smaller share of the pitch band. Under the interval-even
mapping above that compression is a constant transposition — a price line occupying a third of
the pane gets a third of the octaves, wherever in the pane it sits — so it is a cost you can
predict. When you want the price line to have the whole pitch range back, hide the band (H on the
band, or its checkbox in the Object Tree). A hidden overlay is not drawn, not sounded and not
counted when the pane is sized.

### Series, components, strips

Inside a pane the structure continues. A **series** is one thing you added: the candles, an
RSI, a trend line. A **component** is one line or marker that series draws, and it has a value
on every bar. MACD is one series with three components: the MACD line, the signal line and the
histogram. Cipher B is one series with nine components (PageDown onto it says "9 components"),
and Up and Down stop on all nine; two of them, RSI and Stochastic, start muted, so seven speak
until you unmute them. Its Sell dot is left out until you include it. PageUp and PageDown walk series; Up and Down
walk the components of the series you are on.

A few panes divide into **strips**, a band of the sheet with its own upright ruler: Cipher B
keeps its money-flow histogram in a strip along the bottom of its pane. Ctrl+Up and Ctrl+Down
walk the strip you are in across every series drawn in it, which on the Main pane is how you
step from the candles to an overlay drawn on top of them.

### Components, reference levels and zones

Three different kinds of thing live on a pane. They are heard differently and navigated
differently, and telling them apart is most of what this chapter is for.

**A component has a value per bar.** An EMA has a value on every bar; a buy dot has a value
only on the bars it fired. You navigate onto a component and hear its reading; in playback it
plays as a tone (a line) or a bell (a marker). Components are what Up, Down, Ctrl+Up and
Ctrl+Down move between.

**A reference level is a constant.** RSI's 70 and 30, a Stochastic's 80 and 20, MACD's zero,
ADX's 25: one number, the same on every bar, drawn as a dashed line across the pane. On the
paper picture it is a thread stretched taut across the sheet at one height. A level has three
properties the terminal keeps track of:

- its **value**, which you can move in Properties;
- its **meaning**: overbought, oversold, or neutral (the line the reading swings about), or a
  named band on either side: ADX at 25 separates "developing trend" from "strong trend", and
  Choppiness at 61.8 separates "trending" from "ranging", which is inverted, a low reading
  meaning a trend;
- its **owner**: the indicator declared it, or you added it with the **0** key. Yours can be
  removed with 0 again; the indicator's live in Properties and come back with "Reset to
  defaults".

You do not navigate onto a level. You hear it when a component interacts with it: a very
short high ping as the value comes within about five percent, a two-note chirp as it crosses
(rising for up, falling for down), and a single low tone once it has stayed beyond the line
for several bars. Ctrl+Left and Ctrl+Right stop at the crossings, and on a band-labelled line
the announcement names the band you entered. A level you hide in Properties stops being all
of those things: no ping, no chirp, no jump target.

**A zone is a region, not a line.** Three kinds appear:

- the shaded overbought and oversold **bands** behind an oscillator, which are visual only and
  never spoken or navigated, though the noise texture you hear inside them is the audible
  version of the same idea;
- **zone lines**, which Cipher SR carries forward from past turning points as support and
  resistance. These are levels with a side, and they get the full vocabulary: "new resistance at
  64000.00, replacing 62500.00", "price tested resistance at 64000.00, tested 3 times",
  "approaching support at 61200.00", "price crossed above Resistance Zone at 64000.00". A zone line
  that simply ends is announced as broken ("support at 61200.00 broken"); Cipher SR's never end,
  because it holds each level until a newer one replaces it;
- **value zones** from the Value Deviation indicator: bars where price turned back toward
  value, tiered by how far out it was, marked with a glyph and a pitch per tier.

Drawings are none of these: a trend line you placed is its own series, read value-first when
you arrow along it, and announced when price crosses it.

### Hearing the whole thing

Three keys describe the structure instead of a value.

- **Alt+Shift+/** describes the pane you are in: "Main pane, 1 of 3. Y axis, price: 41,200 to
  43,800, about 500 between gridlines. X axis, time: March 3 2026 to July 1 2026, 120 bars
  at 1d each." On a logarithmic, percent or indexed price pane it adds the scale, for example
  ", logarithmic scale". It then names the series in the pane: "2 series: Price, Bollinger
  Bands."
- **Ctrl+Alt+Shift+Y** describes the chart: the symbol and timeframe, how many bars are in
  view of how many loaded, the price range and scale, how many indicator panes sit below the
  price pane, each with its own Y axis, how many components are hidden or muted, whether
  Heikin-Ashi is on, and whether the feed is fresh.
- **Shift+F1** says where you are: symbol, provider, timeframe, the focused series, its pane
  and where that pane sits in the stack.

The numbers these three speak come from the same ranges the chart is drawn with, so what you
hear is what a sighted partner sees.

### Chart types: candles, Heikin Ashi, bars, hollow candles, volume candles, line, area, baseline, high-low, HLC area, Renko, range bars, line break, Kagi and point and figure

The **Chart type** select in the toolbar's display group chooses how the price pane is drawn.
It is one choice with fifteen options, like TradingView's chart-type menu. **Alt+C** puts the focus
on it from anywhere; the Go bar's `HA` switches Heikin Ashi on or off directly.

- **Candles** — the standard OHLC bars, the default.
- **Heikin Ashi** — the smoothed candles described in the next section.
- **Bars** — OHLC bars: a thin stroke from the low to the high, the open ticked to the left and
  the close to the right, green or red by the bar's own direction.
- **Hollow candles** — TradingView's: the colour is the close against the **previous** close
  (green up, red down), and the body is **hollow** when the close is at or above its own open,
  filled when below. So a candle can be filled green (it closed under its open but above the
  close before) or hollow red.
- **Volume candles** — candles as wide as their volume, against the heaviest bar in view (never
  narrower than a sixth of the full width).
- **Line** — one line through the close of every visible bar.
- **Area** — the same line with a fill from the line down to the bottom of the price pane.
- **Baseline** — the close line green above a **base** and red below it, each side shaded to the
  base, which is drawn dashed. The base is the close of the first bar in view (it moves as you
  scroll), or a price you choose with the Go bar's `BASELINE 95000`; `BASELINE` alone goes back to
  the first close in view. The base is not part of the price axis's range, so a base far from the
  price sits off the pane.
- **High-low** — only each bar's range, a solid block from its low to its high.
- **HLC area** — the high, the close and the low as three lines, the space from the high down to
  the close shaded green and from the close down to the low shaded red.
- **Renko** — bricks of price movement. Time is no longer the X axis: one brick is one box of
  price, so a quiet day draws no bricks and a crash draws many. The box is the ATR (14 by
  default) measured on closed bars when you choose the chart, or a fixed size you type; it is
  frozen until you change the setting or the symbol/timeframe first loads, so the bricks do not
  jump under you on every tick or when older history arrives. **Brick settings** appears beside
  the select on a Renko chart and opens a dialog with ATR / Fixed size and the length or box;
  the Go bar's `RENKO 500` sets a fixed box, `RENKO ATR 20` an ATR length, and `brick settings`
  opens the same dialog. Renko is close-based and traditional: the trend continues one box past
  the last brick, a reversal takes two boxes, and a bar that moves four boxes draws four bricks.
- **Range bars** — every bar spans the same price range, high to low, however long it takes. A
  bar ends when price moves past its range; it closes at the edge it broke and the next bar opens
  there. They are real candles (open, high, low and close are prices the market traded through),
  so they keep their wicks and read as candles. The range is the ATR (14 by default) or a fixed
  size, frozen like Renko's box. **Range bar settings** opens the same dialog with "Range" in place
  of "Box"; the Go bar's `RANGEBAR 500` sets a fixed range and `RANGEBAR ATR 20` an ATR length.
  The bars are built from the time bars, not ticks, so the path inside each bar is assumed: an
  up bar goes open, low, high, close; a down bar open, high, low, close. A gap is walked too, so
  a gap of three ranges makes three bars.
- **Line break** (three-line break by default) — closes only. A block is drawn when a close goes
  past the last block; the chart turns only when a close breaks past the low (or high) of the
  last three blocks. Blocks have no fixed size: each is as tall as the move that made it. **Line
  break settings** has one field, **Lines** (1 to 50); the Go bar's `LINEBREAK 2` sets it.
- **Kagi** — closes only, one vertical line per swing. A line keeps growing while closes go its
  way and turns only when a close comes back the **reversal amount** from the line's end; a short
  horizontal shoulder joins each line to the next. The line goes **thick** where it rises above
  the top of the line before (the last shoulder) and **thin** where it falls below the bottom of
  the line before (the last waist); a line keeps its thickness until then, so thickness is the
  trend and direction is the swing. The reversal amount is the ATR (14 by default), a fixed
  size, or a **percentage** of the line's end, frozen like Renko's box. A percentage turns a line
  on the same share of the price wherever the price is, so a line at 50 turns on a smaller move
  than one at 100. **Kagi settings** opens the same dialog with "Reversal amount" and a third
  option, **Percentage** (above 0, at most 100); the Go bar's `KAGI 500` sets a fixed amount,
  `KAGI 2%` (or `KAGI 2 percent`) a percentage and `KAGI ATR 20` an ATR length.
- **Point and figure** — on a grid of boxes, from the closes by default. A column of **X** grows a box at a time
  while closes rise, a column of **O** while they fall; it turns only when a close comes back the
  **reversal** count of boxes (three by default), and the new column starts one box in from the
  last one's end. A move of less than a box draws nothing. The box is the ATR (14 by default), a
  fixed size, or a **percentage of the last price** (TradingView's "Percentage (LTP)"), each
  frozen as a price when you choose it, like Renko's. **Point and figure settings** opens the same
  dialog with "Box" (ATR, Fixed or Percentage of the last price, with a "Resolved box" preview
  that is read with the field and said half a second after you stop typing, in every chart type's
  ATR setting too),
  a **Reversal** field (1 to 20 boxes) and a **Source**: **Close**, or **High and low**, where a
  bar's high carries an X column on and its low an O column, and only when it does not carry the
  column on can the other side turn it. The Go bar's `PNF 500` sets a fixed box, `PNF ATR 20`
  an ATR length, `PNF 1%` (or `PNF 1 percent`) a percentage, a number after any of them the
  reversal (`PNF 500 2`, `PNF ATR 20 2`, `PNF 1% 2`), and `HL` at the end the high and low
  source (`PNF 500 3 HL`). (`PNF ATR 3` is an ATR length of 3, not a reversal.) A percentage box
  is worked out once, at the price when you apply it; TradingView's moves with the price.

Renko, range bars and line break draw only completed bars; the one still forming is left out
until it completes. Kagi and point and figure are the exceptions: Kagi's newest line is the one
still growing, and it grows and turns thick or thin with the live close; point and figure's newest
column grows box by box with the live close. Each type keeps its own settings on the tab, so `RANGEBAR 500` leaves the
Renko box as it was.

Line and Area draw the **raw** close, never a Heikin-Ashi close: choosing either turns
Heikin-Ashi off, and turning Heikin-Ashi on returns the chart to candles. Renko never draws
Heikin-Ashi bricks: choosing Heikin Ashi from Renko restores the real bars as candles plus Heikin-Ashi. The line uses the
**Line and area close** colour in the theme (TradingView's blue by default), so the white Price
series is not painted over it while it is set to read the close.

**The chart type changes the price series itself.** What you arrow through is the shape on
screen. On Candles and Heikin Ashi the price series has three parts: upper wick, body and lower
wick. On Line and Area it has one part, **Close**, the line through the closes, with the steady
line sound pitched by where the price is. On Renko it has one part, **Brick**, with a sound of
its own: a short ping, high on an up brick and low on a down brick. The arrows stay on the price
series whatever the type. Going back to Candles brings the three candle parts back with their
colours and sounds as you left them; muting the line or the bricks mutes the body. A saved
workspace keeps the candle parts, so a tab saved on Line opens on Line with them intact.

The separate **Price** series, if you added one, repeats the close line on Line and Area and is
not drawn there, so the Page Up / Page Down and next/previous-series keys step over it there. A
focus on it moves to the price series, and choosing Line or Area from it says *"Line chart. On
the close line."* (or *"Area chart. …"*). If you were on an indicator, the focus stays there. A
Price series changed to draw something other than the close (the high, say) is a different line
and stays in the rotation. The Price series is optional: the chart types do not need it.

The price axis fits the closes on Line and Area, so the line uses the whole pane; overlays and
reference levels still widen the axis, and log scale works as usual. On Line and Area the price
pane's status line shows just `C <close>`, and the price series' arrow-key reading describes
the point on the line, read like any other line (its part's name, its type, its value), then the
move: *"Close. line. 95,000.50. Up 1,120.00 from the previous close, 1.19 percent."*, *"Down …"*,
*"Unchanged from the previous close."* or *"First bar."* With the value-only speech order you
hear just *"95,000.50. Up 1,120.00 …"*. The detail key
(Alt+Shift+D) still reads the full bar. On an analytics chart, which is already a single line,
the select is not shown and the phrases refuse aloud.

**From the keyboard**, use the Go bar (Alt+G): `CANDLE` or `candle chart`, `heikin ashi chart`,
`BARS`, `bar chart` or `ohlc bars`, `HOLLOW` or `hollow candles`, `VCANDLE` or `volume candles`,
`BASELINE` (or `BASELINE 95000` for a base of your own), `HILO` or `high-low`, `HLC` or `hlc area`,
`LINE` or `line chart`, `AREA`, `area chart` or `mountain`, and `RENKO`, `renko chart` or
`bricks`, `RANGEBAR` or `range bars`, `LINEBREAK`, `LBREAK` or `line break`, `KAGI` or
`kagi chart`, and `PNF`, `PF`, `p&f` or `point and figure`. Choosing the type already on screen says *"Already a line chart."* (and so on) rather
than doing nothing; a repeated Renko with the same settings says *"Already a Renko chart."*, and
`BASELINE 105` on a baseline chart moves only the base.

**The price series is named after the chart type.** Page Up / Page Down, the indicator bar, the
Object Tree and Properties call it *Candles*, *Heikin Ashi*, *Bars*, *Hollow candles*,
*Volume candles*, *Line*, *Area*, *Baseline*, *High-low*, *HLC area*, *Renko*,
*Range bars*, *Line break*, *Kagi* or *Point and figure*,
whichever is chosen. A name you gave the series yourself is kept. Saved workspaces store it as
Candles.

**Bars, hollow candles, volume candles, baseline, high-low and HLC area are each heard and read
as they are drawn.** Choosing one says what it is: *"Bar chart."*, *"Hollow candle chart. Colour
against the previous close, hollow when the close is above the open."*, *"Volume candle chart.
Wider candles for more volume."*, *"Baseline chart, base at the first close in view."* (or *"…,
base 104.00."*; a new base says it again), *"High-low chart."*, *"HLC area chart."*

- **Bars** have one part, **Bar**: *"Bar. Up. Open 101.00, high 106.00, low 100.00, close
  103.00."* then the move from the previous close. A bar sounds like a thinner candle body: the
  same pitch for up and down and the same weight for how far it moved, with less edge.
- **Hollow candles** keep the three candle parts and lead with how the candle is drawn:
  *"Hollow green."*, *"Filled green."*, *"Hollow red."* or *"Filled red."* The body's tone says
  the colour (bright for green, warm for red) and its pitch still says which way the body went,
  so a filled green candle sounds bright but low.
- **Volume candles** keep the three candle parts. The body's low weight is its volume against
  the heaviest bar in view, as its width is drawn, and a bar whose volume stands out says so:
  *"Heavy volume, 2.3 times the 20-bar average."* (1.5 times or more) or *"Light volume, 0.4
  times the 20-bar average."* (half or less), against up to 20 bars before it (it needs 5).
- **Baseline** has one part, **Close**: *"Close. baseline. 105.50, 1.44 percent above the base,
  104.00."*, *"… below the base, …"* or *"… at the base, …"*. Above the base it has a bright tone
  and below it a warm one, and it **clicks where it crosses the base**, up or down.
- **High-low** has one part, **High-low bar**: *"High-low bar. High 112.00, low 98.00, range
  14.00."* Its pitch is the bar's middle and its low weight its range against the tallest bar in
  view, so a wide bar sounds heavier.
- **HLC area** has three parts, **High**, **Close** and **Low**; the arrows start on Close, and
  each is read and heard as a line.

The status line shows what each draws: `O H L C` on bars and hollow candles (the hollow candle's
in its colour), `O H L C Vol` on volume candles, `C` and `Base` on baseline (the close in its
side's colour), `H L Range` on high-low, and `H L C` on HLC area.

**Candle patterns follow what is drawn.** A candle pattern (a doji, an engulfing candle) is a
shape of candles, so it is named only where candles are drawn: candles, Heikin Ashi, hollow
candles and volume candles. On line, area, bars, baseline, high-low and HLC area charts, and on
the brick charts, neither a closing bar nor the forming commentary names one (range bars name one
as you arrow, since they are drawn as candles, but a new range bar is announced without it);
chart patterns (a double top, a triangle) are still said. Ask with Alt+Shift+D and the bar's
candle pattern is named on any chart.

**On a Renko chart the arrow keys read the brick, not a candle,** by the same template as every
part, with the brick's direction where a line says its type: *"Brick. Up. 95,000.00 to
95,500.00. 18 Nov 14:00 to 18 Nov 17:00."* (value-only order: *"Up, 95,000.00 to 95,500.00."*).
The two prices are the brick's edges and the two
times are the REAL window it took to form (the first bar after the previous brick completed to
the close of the bar that completed it). There is no body, wick or candle-pattern name on a
brick. The status line says `Up brick 95,000 → 95,500`, the layout description says
*"Renko chart, box 512.30 from ATR 14."* or *"Renko chart, fixed box 500.00."*, and when a brick
completes the live chart says *"BTCUSDT 1h: new up brick, 95,000.00 to 95,500.00."*

**Line break reads the same way, as a block:** the price series has one part, **Block** (not
"line", so it is not mistaken for the Line chart): *"Block. Up. 95,000.00 to 95,500.00. 18 Nov
14:00 to 18 Nov 17:00."*, the layout says *"Line break chart, 3 lines."*, and a new one says
*"BTCUSDT 1h: new up block, …"*. **Range bars read as candles** (upper wick, body, lower wick, with the
pattern words), with the bar's real window where a candle says its time; the layout says
*"Range bars chart, range 512.30 from ATR 14."* or *"… fixed range 500.00."*, and a new one says
*"BTCUSDT 1h: new up range bar, …"*.

**Kagi reads its lines with their thickness,** as drawn: the price series has one part, **Kagi
line**: *"Kagi line. Up, turns thick at 120.00. 95.00 to 125.00. 18 Nov 14:00 to 18 Nov
17:00."*, or *"Down, thin."* and so on. The two prices are where the line starts and where it
ends now; the window is the real time since the line before ended. The status line says `Up Kagi
line, thick …`, the layout *"Kagi chart, reversal amount 512.30 from ATR 14."* or *"… fixed
reversal amount 500.00."* or *"… reversal 2 percent."*, and a new line says *"BTCUSDT 1h: new up Kagi line, turns thick at 120.00, 95.00
to 125.00."* A line that is still growing says once, the moment it passes the shoulder or
waist, *"Kagi turns thick at 120.00."* (or thin). A line growing is not a new bar: a Kagi tab in
the background says only its new lines, and the New up / New down / Reversal alerts fire on a new
line, not each time the newest one grows. Kagi pings like the bricks, high on an up line and low
on a down one, and the thickness is heard in the tone: a **thick** line sounds heavy, with an
edge and a low weight under it, a **thin** line nearly a pure tone. A line that turned sounds as
it ends.

**Point and figure reads each column's mark and boxes,** as drawn: the price series has one part,
**Column**: *"Column. Up, X, 4 boxes. 100.00 to 104.00. 18 Nov 14:00 to 18 Nov 17:00."* The first
price is the level the column moved from (the end of the column before), the second its newest
box, so the boxes are the whole boxes between them. The status line says `Up column, X, 4 boxes`,
the layout *"Point and figure chart, box 512.30 from ATR 14, reversal 3 boxes."*, *"… fixed box
500.00, reversal 3 boxes."* or *"… box 1,050.00, 1 percent of the last price, reversal 3
boxes."* (with *", from highs and lows"* when that is the source), and a new column says *"BTCUSDT 1h: new up column, X, 3 boxes, 100.00 to
103.00."* While the newest column grows, each new box is said once: *"BTCUSDT 1h: X column, 6 boxes,
106.00."*; a box the live bar takes back and gives again is not said twice. A column pings like a
brick, high going up and low going down, and a **taller column sounds heavier**: a one-box column
is a plain ping, ten boxes or more carry a deep weight under it. In the background a point and
figure tab says a column that turned or grew on the bar that closed, *"BTC/USD 1h: up column, X,
6 boxes, 100.00 to 106.00."*, titled *"BTC/USD 1h: column moved"*. The New up / New down /
Reversal alerts fire on a new column, not each time the newest one grows.

**Point and figure says its buy and sell signals.** An X column that rises above the top of the X
column before it is the classic point and figure buy: arrowing onto it says *"Column. Up, X, 5
boxes, buy signal, above the last X top at 103.00. 100.00 to 105.00."*, and an O column that falls
below the last O bottom says *"…, sell signal, below the last O bottom at 100.00. …"*. The status
line adds `buy signal` or `sell signal`. Live, the signal is said once, with the new column or the
box that broke the level (*"X column, 4 boxes, 104.00. Buy signal, above the last X top at
103.00."*), and a background tab says it at the close that gave it. These are separate from the
chart formations (`;` and `,`/`Shift+,`), whose "Double top" is a top that held, not one that broke.

**A Renko, range bar, line break, Kagi or point and figure tab in the background says its new
bars, not its bar closes** (*"… 2 new up blocks, …"*, *"… new range bar"* and so on, by the type). When a bar closes on a
Renko tab you are not looking at, or on a saved Renko tab with the browser closed, you hear the
bricks that close completed: *"BTC/USD 1h: 2 new up bricks, 95,000.00 to 96,000.00."* The
notification is titled *"BTC/USD 1h: new brick"*, and the tab's narration ladder (its indicators,
read on the bricks) follows the sentence. A close that completed no brick says nothing and plays
no earcon. Only closed bars count: a brick the forming bar made and then took back is never
announced. The same switches as any background bar close apply (the notification switch, the
shortest timeframe, "Also speak bar closes from other tabs").

**Orders and strategies always use the real market price.** A brick's close is a box edge, not a
price anything traded at. The trading dashboard's last price, quick trade, paper stops and
targets, strategy history and saved tabs all read the real time bars behind the chart; only the
drawing, cursor, indicators and alerts read the bricks. The one exception is by design: alerts
read the chart as drawn, so a price/indicator alert on a Renko tab evaluates on the bricks.

The same holds for range bars, line break, Kagi and point and figure.

### Price scales: regular, logarithmic, percent and indexed to 100

The **Price scale** select sits in the toolbar's display group, after the Chart type select.
**Alt+L** puts the focus on it from anywhere, and the Go bar's `LOG` switches logarithmic on or
off directly. It is one choice with four entries, like TradingView's price-scale menu:

- **Regular** — prices on a linear axis, the default.
- **Logarithmic** — equal vertical distance means equal percentage move: a rise from 10 to 20
  is as tall as one from 100 to 200.
- **Percent** — the close of the first bar on screen is zero, and every other price reads as
  its change from that close. A close of 95,000.50 on a chart whose first visible close was
  91,200 reads *"+4.17 percent"*.
- **Indexed to 100** — the same base, set to 100 instead of zero; that same close reads
  *"index 104.17"*.

The base is the first **visible** bar's close **as drawn**, so on a Heikin-Ashi chart it is the
Heikin-Ashi close and the first candle on screen sits exactly on zero. It moves as you pan, as
it does on TradingView. One helper computes it, so the axis, the spoken reading and the layout
describer always quote the same number.

Percent and Indexed change only what the ruler SAYS, never where anything is drawn: the price
labels and gridlines step in percent (or index) units, the crosshair badge and each plot's value
label on the price axis read the same units, and the candles, lines and overlays stay exactly
where they were. The status line, the bar-detail key (Alt+Shift+D), alerts, orders, drawings,
typed prices, sonification and playback narration stay in prices; indicator panes are never
relabelled, exactly as they are never logarithmic.

The **Compare symbol (overlay)** is rebased to its own first visible value in these modes, so
its line starts at the same point as this chart's line at the left edge and the two drift apart
— relative performance you can hear as each symbol's own percent change. Other overlays are
prices of the same symbol and are not rebased.

**What you hear.** Every price reading in the main pane leads with the scale, wherever you
arrow. The candles summary and the Price line start *"Plus 4.20 percent. Close 95,000.50 …"*,
*"Minus 1.30 percent. …"*, *"Zero percent. …"* or *"Index 104.20. …"*. Arrowing (Up/Down)
onto one part of a candle reads *"plus 4.20 percent, Open 95,000.50"*, and the Price series'
own parts and any main-pane series whose speech uses `{value:price}` read *"plus 4.20 percent,
95,000.50"* or *"index 104.20, 95,000.50"*, in either speech order. Each number is that price's
own change from the base. Indicator panes keep their own numbers and units.

**Choosing one.** Percent and Indexed are refused aloud, with the state staying Regular, when
the first visible close is zero or negative (an analytics series can be): *"Percent scale needs
a positive first close; showing the regular scale."* Choosing the entry already shown says
*"Already a percent scale."*, *"Already indexed to 100."*, *"Already a regular scale."* or
*"Already a log scale."*. From the keyboard the Go bar has `REG` (*regular scale*, *linear
scale*, *linear*), `PCT` (*percent scale*, *percentage*) and `IDX` (*indexed*, *index to 100*,
*rebase*).

The select shows on trading tabs only, like the Chart type select, but the Go bar applies a
scale on an analytics chart too.

### Upside down: inverting the price pane (I)

Press **I** on a chart to turn the price pane upside down, and **I** again to turn it back. The Go
bar has it as `INVERT` (*invert chart*, *upside down*, *flip chart*). Traders use this to check a
bias: a chart that looks like a top when inverted may be a bottom you were reluctant to see.

It turns over the price pane only, as TradingView's *Invert scale* does on its price scale:
indicator panes below it stay the right way up. What turns over is everything about where things
are: the candles, overlays and axis, the mouse's reading of the pane, and the **pitch**. A price
drawn high sounds high, so on an inverted pane a rising market falls in pitch as you arrow or play
it, and an upper wick takes the lower wick's tone. What does not turn over is what things are: the
prices, "up" and "down", candle colours and patterns are the market's, and a mark "above the bar"
still sits above the candle on screen.

Drawings and price alerts keep real prices. A line you place by mouse on the inverted pane lands
on the price you clicked and stays there when you turn the pane back.

Pressing I says *"Price pane inverted. Higher prices are drawn lower and sound lower; prices and
directions are read as they are."* or *"Price pane upright."* The chart layout (Ctrl+Alt+Shift+Y)
adds *"Inverted: 100,000 at the bottom, 90,000 at the top; the pitch is turned over with it."* Each
tab keeps its own setting, and it is saved with the workspace. Chart templates do not carry it,
and the picture sent to the AI analyst stays upright.

A braille graphics display (the Dot Pad) turns over with the screen: the price pane and anything
drawn in it, such as Supertrend, are upside down on the pins, so the highest bar's pins reach the
bottom row, while an indicator pane on the other half of the display stays upright. Pressing I sends
the new picture to the pins straight away.

### Heikin-Ashi, and what stays raw

A standard candle reports what happened in one bar: it opened here, traded up to there and
down to there, closed here. A **Heikin-Ashi** candle (Chart type list, Alt+C) is a smoothed version: its close
is the average of the bar's open, high, low and close, and its open is the midpoint of the
previous smoothed candle. The effect is that a trend becomes a run of same-coloured candles
with wicks on one side only, and choppy noise inside the trend is averaged away, which is why
the sequence of pitches is easier to follow with HA on.

**Indicators compute on the candles the chart shows, as on TradingView.** With HA on, RSI,
MACD, a moving average, Cipher A, B and C, Cipher DBSI and your own compiled indicators all read the
Heikin-Ashi open, high, low and close; the volume is unchanged. Switching HA on or off
recomputes every indicator on the whole history. So an indicator reading on an HA chart is a
reading of the smoothed candles, and a level it announces is a smoothed level, not a price
anything traded at. A few indicators know what they read on an HA chart: Cipher B is handed the
real candles and makes the Heikin-Ashi once itself, so no part of it smooths the candles twice, and Cipher
DBSI never applies Heikin-Ashi twice, whatever its own setting says.

The price of that smoothness is that a Heikin-Ashi close is not a price anything traded at.
So the terminal keeps these raw whatever the candles are doing:

- **Strategies read the real bars unless you ask otherwise, and always trade real prices.**
  On an HA chart a strategy's indicators are recomputed on the real bars before it reads them,
  in the live engine, on a background tab and in the backtester alike (your own compiled
  indicators too), so the chart's candle type never changes what a strategy does. A strategy can instead read its *signals* on
  Heikin-Ashi: tick "Signals from Heikin-Ashi candles" in Build Setup. Its conditions then read
  Heikin-Ashi candles and indicators computed on them, on any chart, while its entry, stop,
  targets, fills and profit and loss stay on real prices. This is TradingView's "Fill orders on
  standard OHLC" setting. TradingView's default, filling at Heikin-Ashi prices, is the known
  trap: a backtest that buys at an average nobody traded at looks better than any real trade.
  The "next N candles close in the setup direction" entry trigger reads the same Heikin-Ashi
  candles as the conditions; stops and targets placed on an indicator read that indicator on the
  real bars.
- **Volume, the volume profiles, the heatmap, drawings and the screener are raw.** A drawing
  sits at the price you put it at; it is the close that crosses it which follows the candles
  (below).
- **Chart formations, the close line and the title price are raw.** A neckline measured from a
  smoothed candle could not be put into an order, so formations are read from standard
  candles even while HA is displayed, and the terminal says so when you switch it on with
  formation description enabled.

What does change with HA on is every close you hear, as on TradingView, where an HA chart's
alerts and crossings use the HA close. The spoken open, high, low and close, the body and wick
percentages, and the candle pattern named on the bar are all the smoothed candle's. So is the
close in the new-bar announcement ("SPY 1d: close 102.62 on April 9 2026. New bar: Open 101.80 on April 10 2026"), on a
background tab, in a toast and with the browser closed. A price or candle-pattern alert fires on
the HA close, and so does a price crossing: price crossing a moving average or a drawn line in
narration, Ctrl+Left and Ctrl+Right, and the crossing chirp. The `{price}` in a marker's
narration is the HA close too. Turn HA off (Candles on the Chart type list, Alt+C) and all of these go back to the real close.
Two exceptions: with the close line focused, which is always drawn from the real close,
Ctrl+Left/Right and the chirp use the real close. And on the hosted web version, alerts the
server checks while your browser is closed (delivered through your alert channels) still read
the real close. Use HA to hear the trend;
trust the levels as real.

---

## Market Watch and Screening

Loading one symbol at a time answers "what is this market doing?". Market watch
answers the question before it: "which market should I be looking at?" It holds
your watchlists, and it runs a screen — the same conditions a strategy uses for
entry, asked across every symbol on a list at one instant instead of across
every bar of one symbol.

Open it with **Alt+M**, or with the **Watch lists** button on the toolbar's first row.
The dialog has three tabs — Watchlists, Build a screen, and Run screener — and
you move between them with Tab and Space like any other tab list.

### Watchlists

A watchlist is a named, ordered set of symbols, each remembering which provider
and sub-type it came from. Order is yours: nothing re-sorts behind your back,
and Up and Down on each row move a symbol explicitly.

Create one by typing a name into **New list name** and pressing **Create list**.
The **Add a symbol** area below is a cascade, exactly like the toolbar's:
Market, then Provider, then Sub-type, then Symbol. Choosing a market narrows
the providers; choosing a provider loads its real symbol list, so you pick from
what actually exists rather than typing a symbol name and hoping. When the
dialog opens, all four are pre-filled from the chart you were looking at, which
makes "add this to a list" a single press of **Add**.

Providers can list thousands of symbols, so there is a **Filter symbols** box
beside the picker. Type any fragment — `usdt`, `EUR`, `SOL` — and the list
narrows as you type; a live message under the picker reads out how many symbols
are showing and how many exist in total. That message also tells you when the
list is capped at 500 and you need to narrow further, so a truncated list never
poses as a complete one. **Add all shown** adds everything the filter is
currently showing, and announces both how many were added and how many were
already on the list.

Every row on the list has **Load**, which puts that symbol on the chart through
exactly the same path the toolbar's Load button uses, then closes the dialog, and
**Remove**, which takes that symbol off the list. To delete a whole list, pick it in
the **Watchlist** list and press **Delete list**.

### Building a screen

A screen is a set of filters plus a rule for combining them. On the **Build a
screen** tab, press **Add filter** and you get one row with four or five
controls:

- **Indicator** — which indicator the condition reads. Split from the component
  deliberately: one flat list of every signal in the app runs to several hundred
  entries and is miserable to move through by ear.
- **Component** — which of that indicator's outputs, for example Cipher B's Buy
  dot or RSI's Value line.
- **Condition** — what has to be true. The choices offered depend on what kind
  of component you picked, and that gating matters: a marker component has no
  value on bars where it did not fire, so "is above 30" would be false forever
  and would read to you as a quiet market rather than as a nonsense filter. A
  marker offers *fired on the last bar* and *fired within N bars*; an oscillator
  offers thresholds, ranges, crosses, and percentiles; a cloud offers
  inside/above/below; a level offers rejection and break.
- **Value**, **Upper**, **Within bars**, **Weight** — only the boxes the chosen
  condition actually uses appear, and a fresh filter is seeded with a threshold
  somewhere sensible inside the component's own range rather than at zero.

Under each row, a plain-language sentence restates the whole filter — "Cipher B
— Buy dot fired within 3 bars." — so you can check a row in one read instead of
tabbing back through five controls.

**Combine filters** decides the logic. *All must be true* is a strict AND. *Any
may be true* is an OR. *Weighted score reaches a threshold* gives every filter a
Weight box and a **Score threshold** box appears; the screen matches when the
weights of the filters that are true add up to that threshold — useful when you want confluence ("any three of these
five") rather than unanimity.

**Bars of history per symbol** is the one setting that quietly breaks screens if
you get it wrong. Every indicator needs a warm-up before it produces values, and
if you fetch fewer bars than the slowest indicator you referenced needs, every
symbol comes back as "not enough history". The default of 500 covers everything
that ships; raise it if you build a filter on a long moving average. It accepts 50
to 5,000.

Give the screen a **Screen name** first. Each filter row has its own **Remove**,
**New** clears the builder, and **Delete** removes the saved screen you are editing.

**Save screen** stores it under the name you gave it, and selects it in the Run
screener tab so you can run it immediately. Editing an existing screen is the
same dialog — pick it from **Edit saved screen**, change what you like, save
again. If a screen was built elsewhere and contains nested groups, the flat
builder says so rather than showing you a plausible-looking subset, because
saving a flattened copy over it would destroy structure you cannot get back.

### Running a screen

The **Run screener** tab takes three things: which saved screen (or none, which
matches everything and gives you a plain quote board), which watchlist to run it
against, and on what timeframe. The **Timeframe** box takes the same text as the
toolbar, for example 1h or 1d. Press **Run screen**.

Progress is spoken as it goes — how many symbols are done, and which one is in
flight — and **Cancel** stops it. Results arrive as a real table with proper
column and row headers, so your screen reader reads the column name with each
value as you move cell by cell. Each row carries the symbol, provider, whether
it matched, the score if the screen used weights, last close, percentage change,
a status, and a **Load** button that puts it on the chart.

Two things about the results are deliberate. First, symbols that could not be
evaluated are reported, never dropped: a row reading "not enough history" or a
fetch error stays visible even with **Show matches only** ticked, because "we
could not check twelve of these" must not be able to look like "nothing
qualified". Second, the spoken summary after every run names how many matched and how many
were evaluated, and adds how many could not be evaluated whenever there are any,
for the same reason.

## Reading the Chart

A loaded chart is a structure you move through, not a picture you glance at. This
chapter covers how you navigate that structure by keyboard, how you scan it for the
moments that matter, how you play it back as sound, and how you control what you hear
while you do. None of it requires sight; all of it is faster once the handful of
movement keys are in your fingers.

### The shape of a chart

The chart is a stack of panes sharing one timeline; a pane is a Y axis; a pane holds
series, a series holds components, and a level or a zone is a different kind of thing
from either. The previous chapter, *How a Chart Is Laid Out*, builds that picture from
scratch. Hold it in mind here: you change panes one way, series another, components a
third, and the terminal names where you have landed each time.

### Moving through time

Left and Right arrow move the cursor one bar at a time — Left into the past, Right
toward the present. As you land on each bar your screen reader reads it, and **what it reads
depends on how you arrived where you are standing**:

- **On a whole series**, after PageUp or PageDown: everything that series says about the bar.
  On the candles that is the open, high, low and close with the candle's shape; on an indicator,
  each of its components that is shown and not muted, one after another.
- **On one component**, after Up or Down (or after Home, End, Backslash, or a jump from the Go
  bar, a headline or an event): that component's reading alone. On the candles that is just the
  body, or just a wick; on Cipher B just the wave or dot you are on.

Left and Right keep whichever you were on, so after Up or Down you hear one component until you
press PageUp or PageDown again, which goes back to the whole series. At the same time the
sonification engine plays the bar's tone, so a run of Right-arrows is also a little rising or
falling melody of where price went.

**Near a level.** A *level* is a price where the market has turned before or where you are
waiting for something: a support line below price (where buyers stepped in) or a resistance
line above it (where sellers did). When you arrow one bar along the candles and that bar's
range comes within half a percent of a level, you hear it first, before the prices, named:
*"Near resistance at 64,500.00, pivot R1."* or *"Near support at 61,200.00, your line."* Every
kind of level counts: Cipher SR's zone lines, the pivot lines, Cipher A's pivot high and low, a
volume profile's point of control and value area edges, your own horizontal lines, and the price
an alert on this symbol is watching. Only the nearest above and the nearest below are said, and
a level you have hidden or muted says nothing. Home, End and Backslash skip it. To stop it for
every level at once, turn off **Announce nearby levels while navigating** on the Speech tab of
Settings (F12).

When you want to cover ground faster, Home jumps to the leftmost bar in view and End
to the rightmost, while Backslash (\\) leaps all the way to the latest, live bar.
You can also move the window itself without moving the cursor: the bracket keys pan
the viewport, with `[` bringing older bars into view and `]` newer ones. `Shift+[`
makes each of those presses move a smaller distance and `Shift+]` a larger one, which
matters more than it sounds: on a daily chart you usually want to step a week at a
time, and on a one-minute chart a week is thousands of bars away. Set the step to suit
the timeframe once and every later `[` or `]` lands where you expected. The minus key
zooms out to see more bars at once, and the equals key zooms in for finer detail on
fewer.

If you prefer the mouse, the chart toolbar carries **Pan left**, **Pan right**, **Zoom
in**, and **Zoom out** buttons that do exactly the same things and speak the new visible
range just as the keys do, so they are safe to use with a screen reader. You can also
**click and drag the chart itself** to pan — provided no drawing tool is selected —
dragging right to reveal older bars; letting go of the button anywhere stops the pan.

### Using the mouse on the chart

Every mouse action on the chart lands in the same place the keyboard navigates, so the
mouse and the keyboard always agree about where you are — and everything a mouse action
does is spoken through the same pipeline the arrow keys use. That makes the mouse fully
usable alongside a screen reader, and it makes the chart approachable for a sighted or
low-vision trader sharing the terminal with you.

**Click a bar to hear it.** A single click on the chart moves the reading cursor to the
bar under the pointer and announces it exactly as if you had arrowed there — values
spoken, tone played. Because the click really moves the cursor, you can click roughly
in the area you care about and then fine-tune with Left and Right arrows; pointing
precision is never required. Clicks in the empty space to the right of the newest bar
do nothing.

**Click near an indicator to focus it.** If your click lands close to an indicator
line — an EMA, a MACD line, a band — keyboard focus also moves to that series and
component before the bar is announced, so what you hear is the thing you pointed at.
A click that isn't near anything specific simply selects the bar on whatever was
already focused, so imprecise pointing still works.

**Shift+click to measure.** Hold Shift and click a bar, and the terminal speaks a
range summary from the reading cursor to the clicked bar — how many bars, the dates,
the high and low of the span, and the net change in price and percent. Measuring
never moves your cursor, so you never lose your place.

**Magnet snap for drawings.** Off by default; toggle it from the chart's right-click
menu. With magnet on, drawing anchors pull to the nearest open, high, low, or close
of the bar under the pointer when you get close — trend lines land exactly on the
wick or the close without pixel-perfect aim.

**Hover sound.** Also off by default, also in the right-click menu: a soft, short
tick as the pointer crosses each bar, pitched to that bar's closing price — sweep the
mouse across the chart and it hums the price contour, without touching your reading
cursor or interrupting speech.

**Scroll wheel.** Scrolling zooms in and out, keeping the bar under the pointer fixed
in place. **Shift+scroll pans through time instead** — down or right for newer bars, up
or left for older — using the same pan step as the bracket keys, with no button-holding
or dragging needed, which makes it the easiest way to move through history if clicking
and dragging is difficult for you. A sideways swipe on a trackpad pans the same way.

**Double-click to jump to now.** Double-clicking anywhere on the chart jumps straight
to the newest, live bar and announces it — the mouse twin of the Backslash key.

**The crosshair.** As the pointer moves over the chart, a crosshair follows it: a
vertical line snapped to the bar under the pointer and a horizontal line at the pointer's
height. The hovered bar's date appears as a label on the time axis, and the value at the
pointer as a label on the axis of the pane the pointer is in — a price in the price pane, an
RSI value in the RSI pane. The value at the pointer is not spoken: there is no keyboard
equivalent of pointing at a height. The crosshair never speaks (that would be constant
chatter as the mouse moves); the spoken equivalent is simply clicking the bar. You can turn
the crosshair off and on from the chart's right-click menu.

**The status lines.** Each pane has a small block of text in its top left corner, one line
per indicator, the way TradingView shows it. A line gives the indicator's name, as Page Up
and Page Down speak it, then each visible line or bar of it with its value at the bar you are
on, printed in the colour it is drawn in. A line or bar that has no value anywhere on this chart is
left out rather than shown as a dash on every bar — Cipher SR's Range High, Range Low, Range Mid
and VWAP on a daily chart, where they are empty; switch the same chart to an hourly or shorter
timeframe and they are back. (A line that has values elsewhere still shows "—" at a bar where it
has none, such as its first bars.) When a colour is too faint to read against the strip
behind the text, the value is printed in plain text with a small square of that colour in
front of it; the name is always there, so colour is never the only way to tell values apart.
The price pane's first line names the chart (symbol, timeframe, provider) and gives the bar's
open, high, low and close — on a Heikin Ashi chart, the Heikin Ashi candle's, the same ones
the candles reading speaks. On a Line or Area chart there is no open, high or low on screen,
so that line gives the close alone, in the line's colour. The values follow the keyboard cursor; when someone moves the
mouse, they follow the bar under the pointer until the keyboard cursor moves again, and a mouse
merely resting on the chart never takes over. When space runs out the block says so: "+2 more
(see the object tree)", "+N" at the end of a long line, and "9 mark types" for an indicator
made of many kinds of mark. A pane too short for one line shows none. Each pane's chart starts
below its status lines — the pane keeps a strip at its top exactly as tall as the lines shown, so
no candle, line or level is ever drawn under the text; the strip grows with Settings → Appearance →
Text size, and a pane that shows no line keeps its full height (a pane too short to keep a usable
chart under its lines shows fewer of them).

The status lines are for sighted readers and magnifier users; screen readers do not read them,
and nothing on them is new information. Shift+F1 speaks the symbol, provider and timeframe;
Page Up onto Candles and then the arrows speak the bar's prices; Page Up and Page Down speak
each indicator's name; Alt+Shift+D speaks every visible value at the bar; Alt+O lists
everything on the chart. (The one thing TradingView adds there — the change from the previous
close — is left out because nothing speaks it.)

**Labels on the axes.** Each visible line or bar has a label on its pane's axis at its newest
value, filled in its own colour; labels that would overlap are moved apart, and one with no
room is left out rather than drawn over another. An indicator can leave a line's label off by
default where many lines sit close together: Cipher A labels only EMA 5 of its eight-line ribbon,
because eight labels within a few percent of price pushed every label on the axis, Cipher SR's
levels included, away from its own line. Properties → Appearance → **Value label on the axis**
turns a line's label on or off; your choice is kept with the chart. The value at the cursor bar sits in a badge on
the axis, and the cursor bar's date in a label on the time axis. Settings → Appearance →
**Status line background** sets how solid the strip behind the status-line text is (96% by
default); lower, and the lines behind the text show through.

**Colours.** Every colour in Properties → Appearance is a list of named colours with a hex field
after it. Type a letter on the list to jump (**o** for Orange); each entry gives its hex too. The
names are the words the chart uses when it describes how a signal is drawn. A colour that is not
in the list shows as **Current:** with its nearest name. To set any other colour, type its hex
(#FF9800, FF9800 or #F90) in the hex field and press Enter. A value that is not a colour is said and
changes nothing. As with every field here, Save applies and Escape discards.

**Fill under a line.** Properties → Appearance → **Fill under the line** (on a histogram, **Draw
as a filled area**) shades between a line and its midline, or draws a histogram as one filled
shape, and turns off a fill an indicator draws by default. It is offered only where it works: a
plain line or oscillator, or a histogram coloured by its value. A level, a line coloured by rules
or by another line, and bars coloured like the candles are drawn piece by piece and have no single
edge to fill under. Your choice is kept with the chart and, with Save as Defaults, for new charts.

**Windows.** Some components are windows: stretches of bars that open and close, such as a
cycle's timing window. A window is never a line. It is shaded where it is open, its number (the
day count) is what you hear and what the status line shows, and Ctrl+Left/Right steps to where it
opens and closes. On the Dot Pad it is raised where it is open. A window may carry a drawing of its
own — Cycle Position's cycle arc, drawn under the candles from low to low — and landing on it says so:
"Window, with the cycle arc". The drawing is a picture, not something to step through: what it
shows (where each cycle bottomed, how long it ran) is already said by the cycle lows and the
window. Properties → Appearance → **Draw the cycle arc** turns it off.
Alt+Shift+D says a window's count once, in its words ("78 days since the last daily cycle
low, 13 days past its window"), not also as a bare number before them.

A window makes no sound when you move onto it or along it with the arrow keys; you hear its
count spoken. In playback it is a quiet, low rumble under the chart while it is open, and
silence while it is closed, so you hear the window come and go as the playhead moves. With
narration on (N), a new bar says when a window opens ("Daily timing window open, day 1.") and
when it closes.

**The right-click menu.** Right-click on open chart space (or press the Application
key — or Shift+F10 — with the chart focused) for the chart menu: **Play from here**
starts playback at the bar you clicked; **Jump to latest** returns to the live edge;
**Show/Hide crosshair**, **Magnet snap**, and **Hover sound** toggles; and beneath
those, every series on the chart is listed **by name**. Better still: right-click
*near an indicator line* and the menu opens directly on that series' actions — no
hunting the list — with Back one press away. Choose a series to get its actions — Focus, Mute or
Unmute, Hide or Show, Properties, and Remove. Listing series as menu items is
deliberate: acting on an indicator never requires clicking on a thin line, which
matters as much for shaky hands and low vision as it does for screen reader users.
Right-clicking directly on a drawing's anchor handle still opens the drawing's own
menu (Delete, Duplicate, Properties and the six anchor actions), as before.

### Touch and mobile

On a touchscreen — a phone or tablet browsing accessibletrader.com, or a touch-screen
laptop — the chart understands the gestures you would expect, and each one lands in the
same place the keyboard navigates, announced through the same speech pipeline:

- **Tap a bar** to move the reading cursor there and hear it, exactly like clicking.
- **Drag with one finger** to pan through time, like grabbing the chart.
- **Pinch** to zoom in and out, anchored between your fingers.
- **Double-tap** to jump to the newest, live bar.
- **Press and hold** for about half a second to open the chart menu (or a drawing's
  menu if your finger is on its anchor handle).

On touch devices a **navigation toolbar** also appears below the chart with large,
plainly-labelled buttons — Previous bar, Next bar, Previous component, Next component,
Previous series, Next series, Place drawing point, Play, and Chart menu. If a gesture
ever misbehaves, the buttons always work, and they are the most reliable way to drive
the chart with VoiceOver or TalkBack running (swipe to the button, double-tap to
press). Previous/Next series are the touch equivalents of Page Up/Down, so you can move
between loaded series without a keyboard. **Place drawing point** is what makes drawing
tools usable by touch alone: arm a tool from the chart menu's Drawing Tools, move the
cursor with the bar buttons or a tap, then press Place drawing point to drop each
anchor — no keyboard shortcut needed. It speaks a hint if no tool is armed.

**With a mobile screen reader**, the screen reader owns the touchscreen, so the chart
also offers a **bar navigator** — announced as "Bar navigator" just before the chart.
It behaves like a slider: focus it and flick up or down (VoiceOver) or swipe up/down or
use the volume keys (TalkBack) to step through bars, each one spoken with its position,
date, and closing price, with the full announcement and tone following from the app's
own speech. One honest caveat: **iOS VoiceOver moves web sliders in steps of about 10%
of the chart** rather than one bar at a time — flick to get close, then use the
toolbar's Previous/Next bar buttons for single steps. TalkBack on Android steps one bar
at a time.

None of this touch support has yet been tried on a real phone or tablet with VoiceOver or
TalkBack, so treat it as a first version; a Bluetooth keyboard works as it does on a desktop.
**The Android and iOS apps are not ready yet** (never built, nothing to download), so on a phone or
tablet the terminal is the web version in the browser. Pinch-zooming the page itself is never blocked, so browser-level
magnification works on the website.


**Explore mode** turns the touchscreen into a reading surface. The touch
toolbar's Explore button (announced with its state) switches a single
finger's drag from panning to exploring: slide across the chart and each bar
under your finger speaks — value first, then the date — with a pitch tick
that traces the price contour, and the crosshair follows for sighted
partners. Lift to stop; touch again anywhere to keep reading; pinch still
zooms mid-explore. Screen reader users: activate the Explore button through
the toolbar as usual, then use your screen reader's pass-through gesture on
the chart surface to hand it your finger. Turning Explore off restores
drag-to-pan, and the terminal says so.

### Moving between panes and components

Four keys, four levels of the structure. **Page Down** and **Page Up** move to the next or
previous **series** in the order the chart draws them, top to bottom; as you arrive speech
names it — "RSI", "Volume". **Up** and **Down** step through the focused series'
**components**: Down from the MACD line to the signal line to the histogram, each announced
with its name and current value. **Alt+PageDown** and **Alt+PageUp** move between **panes**,
the next Y axis down or up the chart, and the pane's name is spoken at the end of the move
so you hear what you landed on after you hear what it says. **Ctrl+Down** and **Ctrl+Up**
walk the **strip** you are in across every series drawn against the same axis — from the
candles to a price overlay drawn on top of them, which is the pair you most often want to
compare.

All four clamp at the ends with the boundary tone; none of them wraps, because a silent
jump from the bottom of the chart back to the top is the one move you could not detect.

Three keys re-orient you whenever you lose the thread. **Shift+F1** announces the symbol,
provider and timeframe, the focused series, and its pane and place in the stack.
**Ctrl+Alt+Shift+C** focuses the chart and reads a fuller context summary.
**Ctrl+Alt+Shift+Y** describes the chart's *layout* rather than its values, and
**Alt+Shift+/** describes the pane you are in: what each axis measures, its range, the
gridline step, and what is drawn there. Reach for all of them freely; there is no penalty
for asking the terminal where you are.

> Ctrl+PageUp and Ctrl+PageDown are left unbound on every head. Browsers use them to cycle
> their own tabs ahead of anything the page can do, so pane navigation lives on Alt+PageUp
> and Alt+PageDown everywhere and the desktop and the browser agree. F1 always shows the
> bindings actually in effect on the host you are using.

### Scanning for events

Stepping bar by bar is precise but slow when what you actually want is the next thing
that *happened*. Ctrl+Left and Ctrl+Right are context-aware jumps that depend on what
you have focused. On a price candle they jump to the previous or next bar where price
crosses a trendline you have drawn. On an oscillator that crosses zero, like MACD,
they jump to the next zero-crossing; on a banded oscillator like RSI, to the next
entry into or exit from overbought or oversold; on a moving-average overlay, to the
next price-versus-average cross; on a marker (a dot or arrow that appears only on some
bars), to the next bar where it appears. Press repeatedly to walk through every such event
in turn; when there are no more in that direction the terminal says, for example, "No more
Buy markers in this direction." It turns a long history into a short list of the moments worth
hearing.

When a pane carries more than one reference line, the jump uses the line the focused
component answers to, not the first line in the pane. Aroon is the case worth knowing:
Up and Down swing about a Midpoint at 50 while the Oscillator swings about zero, so
with the Oscillator focused the key lands on its zero cross and says so. Past a
component's last crossing you hear "No crossing in view" rather than another component's
crossing offered as its own.

### Playback: listening to the market

Playback is the core listening mode: the cursor animates through the visible window
while the engine plays each bar's sound and your screen reader speaks its values, so
you *hear* the shape of a stretch of market in seconds. Three keys set how much you
hear. Space plays or stops the whole chart — every visible, unmuted series at once,
each sounding all of its own visible, unmuted components together, so a busy chart
really does play as a full ensemble, down to the soft cloud- and ribbon-fill washes
(an EMA Fill between two averages, say). Shift with Space plays just the series you have focused, all of its
components, for studying one indicator without the rest. Ctrl+Shift+Space narrows
further to a single component — the RSI line alone, say. Muting a series or component
with M, or hiding it with H, drops it straight out of the mix, which is how you thin
a crowded soundscape down to what matters.

Those two single-key toggles are fast on purpose, and that makes them easy to
over-use: hide four components across three indicators and there is no practical way
to walk back and find them, because a hidden component is exactly the thing you can no
longer navigate to. So there are two undo-alls. **Ctrl+Alt+Shift+K brings back
everything you have hidden** and **Ctrl+Alt+Shift+U unmutes everything you have
muted**, each announcing how many it restored — *"3 items shown."*, or *"Nothing was
hidden."* if there was nothing to bring back. Narration has the same escape hatch:
**Ctrl+Alt+Shift+O switches narration off on every series and clears every component you
picked out with N**, so a selection built up across three indicators over an afternoon is
one chord from a known state — *"Narration off for 2 series."*, or *"Nothing was
narrating."* Treat all three as
the way out whenever the chart has gone quieter than you meant it to, and
Ctrl+Alt+Shift+Y (above) as the way to hear what is currently hidden or muted before
you decide. Ctrl+Space pauses and resumes whatever is
playing — and while paused it is silent, though the arrow keys still audition individual bars so you can inspect the
frozen moment. Shift+Escape is the panic key that stops all playback at once, and
Shift+= speeds playback up while Shift+- slows it down — slower to
dwell on each bar, faster to scan a long history.

**What playback says while it runs.** The tones carry the price, so the words carry
everything the tones cannot. Three things speak, all of them without interrupting each other
and all of them composed into a single sentence per bar so nothing gets cut off half way:

- **Where you are in time.** Each time the bars cross a calendar boundary one step coarser
  than the bar spacing — a new hour on minute bars, a new month on daily ones — the new
  period is spoken: *"February 2024."* The unit is chosen so the announcements land at least
  two seconds apart at whatever speed you are playing, so speeding up makes them coarser
  rather than more frequent.
- **Signals, on the series you asked for.** A marker signal printing on the bar the tones
  have just reached is spoken — *"Buy dot, waves crossed up from oversold."* This is the same
  flag as live auto-narration, and there are three questions behind what you hear: **N picks what
  MAY speak, the Narration tab picks WHEN, and the scope you played picks WHICH of them.** Press
  Space and the whole chart may speak; Shift+Space on one series and only that series does.
  Only **discrete** events, never a running commentary — at ten bars a second a per-bar readout
  would be a wall of speech.
- **A line crossing one of its own levels**, which is discrete in exactly the same way: an ADX
  crossing 25 happens a handful of times in five hundred bars, not on every bar. A line that
  declares what its two sides mean says the band you entered — *"strong trend"* — and anything
  else names the line it crossed. These go through the same rarity ranking and the same ceiling
  as markers, so a line that whipsaws across its level is treated as the routine thing it is.
- **When several fire at once, the rarest is the one you hear.** Two clauses is the ceiling for
  one bar, and what falls off the end is the marker that fires most often on the chart in front
  of you. That matters on an indicator like Cipher B, where a WaveTrend cross dot prints every
  dozen bars and a divergence a handful of times a year, often on a bar with a cross and a buy dot:
  the one you are waiting for is the one that must not fall off the end.
  The rare one leads the sentence too, because at ten bars a second the first
  clause is the one that lands before the next bar sounds.
- **A formation resolving.** If you have "Describe chart patterns" on, a chart formation
  whose story ends on the bar being played is spoken there, in the same words the arrow keys
  would use if you stopped on it.

Signals and formations are rate-limited to the same two-second cadence as the landmarks: a
second one arriving inside the window is **dropped, not queued**, because at ten bars a
second a queue means hearing about a bar the tones passed eight seconds ago. One thing gets
through that window anyway: a **rarer** signal than the one that opened it. A WaveTrend cross
every dozen bars would otherwise swallow the divergence four bars behind it, which is the
opposite of what the limit is for. It cannot cascade — whatever speaks claims the window at its
own rarity, so the next thing has to be rarer still. Landmarks are
never dropped by that limit — they are the only thing telling you where in time you are. The
master switch is **Settings (F12) → Narration → Narrate during playback**: turn it off and
playback is tones and nothing else, with the start, pause, speed and finish confirmations
still spoken so the end of a run never sounds like a crash. The landmarks have a switch of
their own beneath it — **Speak time landmarks during playback**, on by default — because the
date and the signals answer different questions, and wanting to hear what your indicators
printed is not the same as wanting the calendar read to you every few seconds.

**Volume profiles do not narrate during playback.** VPVR, VPFR and TPO announce their point of
control, value area and the point of control moving **at a bar close** with auto-narration on, and
they say nothing while playback runs. That is deliberate rather than missing: a profile's levels
are recomputed as the profile itself rebuilds, so unlike a fixed line at 25 there is no stable
answer to "how often does price cross this" — and that count is what the rarity ranking uses to
keep playback from becoming a per-bar readout. Play the chart for the tones and read the profile
with the arrow keys, or leave auto-narration on and let the bar closes tell you.

**A signal is introduced by the component that fired it, never by the series.** *"Bullish
divergence."* — and where the wording does not already say which marker it was, the component
leads: *"WaveTrend Cross Bull: Wave cross up 12."* You chose which series narrate, so the
indicator's name tells you nothing you did not know; which of its markers just printed is the
fact you are waiting for.

**What playback does NOT say, and where to find it instead.** A continuous line — a moving
average, a VWAP, an oscillator — never speaks during playback, whether or not you have flagged
it with N. It has a value on every bar, so narrating it would mean a number ten times a second
for the length of the run, and the tones already carry it. The events those overlays produce are
narrated on the **bar close** instead, where there is a whole bar interval for the words to land
in: price crossing your EMA is announced there, as is an oscillator changing zone. So the
division is not a special case for playback so much as one rule seen from two sides — *playback
speaks what happened at a point, bar-close narration speaks what changed.*

If you want playback as *pure* narration rather than as sound, F3 turns the chart tones off
and leaves everything above running: the cursor still walks the chart, the words still
arrive, and nothing plays underneath them.

### Choosing what you hear

You are always in command of the output layers. **F2 toggles chart speech:**
everything the chart says as you move through it (values, zoom and pan, summaries
of the chart, playback) and all narration, including new-bar announcements. It
says "Chart speech off". With it off you can still work: dialogs, the toolbar
and settings always say what they did, and no key silences them; your screen
reader's own speech mode does that if you need it. **Shift+F2 toggles event
speech:** alerts, monitoring reports and connection status. To quiet new bars
while still hearing the chart as you move, turn off Announce new bars or
narration in Settings → Narration rather than pressing a mute. F3 toggles chart sonification — the navigation tones and
playback; Shift+F3 toggles earcons. Two things refuse to be silenced: errors,
and your order outcomes — fills, stop hits, take profits speak and sound
through every mute, because missing a stop firing costs real money. (If you
truly want total silence, Settings → Speech has an "Event mute includes order
outcomes" switch: with it on, Shift+F2 and Shift+F3 also silence fills, stop hits and
take profits. Read its warning first.) Individual alerts can
also be marked **Break through mutes** when you create them, for the handful
that must never be missed. F4 toggles the braille display on platforms that
support one, and Shift+F4 opens Settings on its Braille tab, with focus already on it. None of these mutes persist —
the terminal always starts with everything audible.

One extra control exists on the website's chart, where the last speech hop is your browser: **Speech output
on this device**. A browser cannot tell whether a screen reader is running, so
on your first visit the terminal asks — let your screen reader do the talking,
have the browser's voice read everything aloud, or both. Answering "screen
reader" is what stops the doubled voice some Chrome users hear (Orca and the
browser voice saying everything twice). The choice is remembered per browser,
and can be changed any time in Settings under Speech. Volume is adjustable at three depths: F5 and Shift+F5 raise
and lower the focused component, F6 and Shift+F6 the whole focused series, and F7 and
Shift+F7 the master chart volume — so you can bring one quiet line forward without
touching the rest. The M key mutes or unmutes the focused series or component without
removing it, and H hides or shows it; both are toggles, and both leave the data in
place so you can bring it back with the same key.

### Text labels on the chart

**Alt+Shift+L** pins a text label at the cursor bar, and **Alt+Shift+H** draws a
horizontal line there. Both can live on any pane, not only the price pane. With an
indicator focused, the label or line is placed in that indicator's pane at that
indicator's value on the cursor bar; with the price series focused, or nothing focused,
it goes on the price pane at the bar's close. The chart's context menu can also place
either one at a mouse-clicked bar and value ("Add label here..." and "Draw a horizontal
line here"). A label or line on an oscillator pane uses that pane's own units, is read
back with that value, is nudged in those units, and survives a workspace reload.

For a label, the anchor goes down first, then a small dialog asks what it should say —
so the position and the wording are two separate decisions, which matters when you
cannot see where the anchor landed.

The text is drawn on the chart beside the anchor, and it is read wherever you meet
the label. Arrow or jump onto the bar it is pinned to — from the label's own series
or from any other — and you hear a short high two-note tick followed by the wording.
The tick is deliberately unlike any tone the chart makes from data: a label is an
annotation, not a measurement, and it plays no price tone at all. The wording is also
the label's name, so the object tree lists it and the legend shows it. A label reading
"Label (3)" would be a label you have to go and look at, which is the one thing that
does not work here.

Off its bar, the label's own series says the wording and "not on this bar" — a label
is a single point, so most bars of its series are empty and silence there would be
indistinguishable from a series that had stopped working.

Cancelling the dialog leaves the label in place with no text, and says so — deleting
something you had just deliberately positioned would be the worse surprise. Remove
it from the object tree if you did not want it.

### Bar replay

Playback reads you a chart you can already see all of. Bar replay does the
opposite: it hides everything after a point in history and gives it back one bar
at a time, so you meet the market the way you meet it live — without knowing what
happens next. It is the honest way to practise, and it is the only way to find out
whether a setup you like the look of was actually readable at the time or only
looks obvious with the rest of the chart in view.

Start it with **Ctrl+Alt+Shift+P** (or **F11** on the desktop), or with the
**Replay** button at the end of the toolbar's button row. Replay begins at the bar your
cursor is on, and everything after it disappears.

| Key | Action |
| --- | --- |
| Ctrl+Alt+Shift+P or F11 | Start replay at the cursor bar, or stop and restore full history |
| F9 | Reveal the next bar |
| Shift+F9 | Hide the last revealed bar |
| F10 | Play / pause auto-advance |

On the web host use `Ctrl+Alt+Shift+P` rather than `F11` — browsers own F11 for
fullscreen and will not pass it through.

While replay is running, the chart is a normal chart in every other respect.
Indicators recompute on the revealed bars only, so an oscillator reads exactly what
it would have read at that moment; you can navigate, inspect a bar, draw, and place
paper orders. Stopping replay restores the full history and the viewport you had
before you started.

The **Replay** toolbar button shows its own state, so you can tell at a glance — or
by the button's announced pressed state — whether history is currently hidden.

### Inspecting a single bar

When one bar deserves a thorough look before you act on it, press Alt+Shift+D
for a full point analysis. It reads in the same order whichever series you are focused on, so
you always know where you are in it. It starts with the bar's date and the candlestick pattern
at that bar ("Bullish engulfing"), then the candle as drawn — open, high, low, close and volume
(on a Heikin-Ashi chart, the Heikin-Ashi candle) — and its body and wick percentages. After
that, every visible indicator, in the order its status line sits on screen: the price pane
first, then each pane down the chart, each with its readings and any of its marks that fire on
that bar. If the series you are focused on is hidden, it is read after the others. An indicator with nothing at that bar — Market Structure between its marks — says nothing,
and, as on the status line, a part with no value anywhere on the chart (Cipher SR's Range and VWAP
lines on a daily chart) is not counted as one of its readings.
Some indicators add their state in words after their numbers: DSS Bressert says whether it is
overbought or oversold, rising or falling, and when it has just crossed its trigger ("DSS 85.00,
Trigger 82.00, overbought, rising, crossed above trigger"). Chart formations come last. Hidden
indicators, and an indicator's hidden parts, are left out; muted ones are still read, because
muting silences the sound, not the information. It is the one-key way to gather
everything the terminal knows about a single moment, which is exactly what you want
in front of a decision — and a natural lead-in to the analysis tools in the next
chapter.

### Market events on the chart

Some bars carry something the price alone does not say: the day's CPI or jobs report came out, the
Fed decided, the month's options expired, the market was closed for Thanksgiving, or Bitcoin
halved. Those are **market events**, and the terminal can put each one on the bar of the day it
happened — the same bar TradingView puts it on — and tell you about it.

**They are off by default**, so a new chart stays quiet. Turn them on under **Settings (F12) →
Narration → Market events on the chart**. The **Level** setting inside **Market events on the
chart** chooses how much you hear: **Off**, **Important only** (CPI, the jobs report, Fed
decisions and Bitcoin halvings), **Important and medium** (adds PPI, GDP and the quarterly
expiries), or **All**. Below **Level**, six tick boxes choose the kinds:
**Economy** (CPI, jobs, PPI, GDP), **Fed**, **Expiries**, **Holidays**, **Bitcoin halvings** and
**Company earnings, on that company's charts**. All six start ticked; a kind you untick is never
spoken or jumped to. Events are filtered to the chart's own market: a crypto chart never mentions a
stock expiry, and a stock chart never mentions a halving.

**Company earnings** are on a stock's own charts only: Apple's reports are on AAPL, never on MSFT.
They need your **Finnhub** key (free, from finnhub.io, added in **API Keys**); without one the
**Market events** screen (`Alt+E`) says *"Earnings unavailable, Finnhub key not set."* Finnhub
gives the report day, whether it is before the open or after the close, and the EPS and revenue
against the analysts' estimates. A report after the close sits on that day's last bar, one before
the open on its first bar, and a daily chart puts it on the report day, as TradingView does. When
SEC EDGAR has the company's results filing (an 8-K with item 2.02), the event takes that filing's
exact minute instead. On the bar you hear *"AAPL earnings after the close, EPS 1.85, beat 1.77
expected, revenue 102.5 billion, beat 102.2 billion expected"*, or *"as expected"*, or *"missed"*.
`Alt+Shift+D` adds who made the estimate ("by analysts on Finnhub") and the quarter before's EPS.
Finnhub's calendar holds only the most recent report and the coming ones; older quarters appear
only where EDGAR dates their results filing (EDGAR lists a company's twenty newest filings), so a
busy filer's older reports may be missing rather than guessed. Each company is read when its chart
or the **Market events** screen is first opened, then every six hours; a restart reads again. A
coming report has no countdown, because Finnhub gives a day and a session, not a minute; the
Headlines notice says the results filing the minute EDGAR has it.

**What you hear on a bar.** Arrowing onto a bar that has an event appends a short clause after the
price reading: *"CPI 8:30"*, *"Fed decision 2 pm"*, *"CPI 8:30, before the open"*, *"Bitcoin
halving, time not given"*, or *"market closed Thursday, Thanksgiving"*. Times are on your clock,
so they follow the F12 choices for UTC and the 12-hour clock. A day-only event says "time not
given" only when a time could be known — old releases from before 1997, old Fed decisions from
before 2013, and halvings. A stock expiry or a holiday is a whole-day fact and says nothing about
a time. When more than two events share a bar you hear the two most important and then *"plus N
more events"*; on weekly and monthly bars each name carries its weekday.

**Alt+Shift+D** adds an **"Events on this bar"** section: every event there with its long name,
time, importance, where it was placed and its source, then what price did from that bar's open to
close. This key reads the events whatever **Level** is set to, because you asked; the kind boxes
still apply, and a bar with no events gets no section.

**Apostrophe and Shift+apostrophe** (`'` and `Shift+'`) jump to the next and previous bar with an
event, the way comma moves between chart formations and period between headlines. Both keys need
**Level** on; with it off the terminal says *"Market events are off. Turn them on in Settings,
Narration."* At the end of the data it says *"No later market events."* or *"No earlier market
events."* — never nothing. **Ctrl+Alt+Shift+apostrophe** (`Ctrl+Alt+Shift+'`) turns market events off, and on again at
the level they had: *"Market events on, important and medium."* (from off, or the first press after a
restart, at important only).

**What the figure sounds like.** When the bar carries exactly one event that passes your Level and
kind boxes — and the chart is shorter than weekly — the clause also reads the release's figure, after
the time and before the placement word: *"CPI 8:30 am, up 1.3% on the month, previous up 1.0%"*,
*"CPI 8:30 am, unchanged on the month, previous up 0.2%"*, *"jobs report 8:30 am, payrolls up 227
thousand, previous up 36 thousand, unemployment 4.2%"*, or *"GDP 8:30 am, first estimate, up 3.0%
annualized, previous quarter down 0.5%"*. A later GDP estimate says *"second estimate"* (or *"third
estimate"*, and *"revised estimate"* after that) and *"was up 3.0%"* for the estimate it revised. A
large payroll change is said in millions: *"payrolls down 20.5 million"*. Percentages always carry
one decimal; payrolls never do. On a bar with several events the short list stays as before, and on
weekly or monthly bars no figure is read. The figure is information, not advice.

**The expected figure, and the surprise word.** For five releases — CPI, core CPI, payrolls,
unemployment and GDP — the terminal also knows what **Kalshi's prediction markets** priced before
the release. That is the *expected* figure, and it is always said with its source: *"expected 0.3,
by Kalshi"* in the detail, *"expected 0.3"* in a bar clause or calendar line. Kalshi is public
market data and needs no key. When both an actual and an expected figure exist, the clause adds
the surprise word after the figure it already reads: **hotter than expected** or **cooler than
expected** for CPI and core CPI, **stronger than expected** or **weaker than expected** for
payrolls and GDP, and for unemployment — where higher is weaker — higher reads **weaker than
expected** and lower reads **stronger than expected**. When both figures round to the same step
(0.1 for percents, one thousand for payrolls) it says **as expected**. CPI's headline figure
decides the short bar clause; core CPI gets its own word in the Alt+Shift+D detail.

There is no expected figure without a Kalshi market, so the terminal never invents a consensus
and never says "expected unavailable" on old bars. History goes back only as far as Kalshi's
markets, about mid-2021; older releases read the actual figure and no surprise word. Kalshi's
traders are not the economists whose consensus the news quotes, so the two can differ. An
upcoming release's expected figure moves as its market moves, and the countdown says it:
*"CPI, expected -0.1, in 15 minutes."*

**The Fed rate.** A Fed decision carries the rate as well — the upper bound of the target range,
read from Kalshi's Fed markets (no key). Before a meeting it is what Kalshi priced, read up to
fifty days ahead, so the calendar says *"expected 4.25%"* beside *"rate now 4.00%"*, and the
countdown *"Fed decision, expected 4.25%, in 15 minutes."* After it, the bar says the move and
the surprise: *"Fed decision 2 PM, held at 4.00%, as expected"*, *"raised to 4.25% from 4.00%,
higher than expected"* or *"cut to 3.75% from 4.00%, lower than expected"*. The rate is always
said to two decimals, because the Fed moves in quarter points. The decided rate is the one
Kalshi's settled markets name (they settle on the rate the Fed publishes), so it arrives a few
minutes after the 2 PM statement, not with it. "From" names the meeting before only when that
meeting was read and is within sixty days; otherwise the bar says just *"rate 4.25%"*. Kalshi's Fed
markets start in 2022, so earlier decisions carry no rate, and unscheduled meetings have none.
Alt+Shift+D adds *"Rate as Kalshi settled it from the Federal Reserve's published target."*

**First print.** A figure is the number as it was first published, never a later revision. The
terminal reads the vintage that existed on the release day itself, so a 2022 bar still says what
the 2022 release said. Revisions appear only when you navigate to the later release that published
them.

Which releases have figures, and from when: **CPI** from the 21 July 1972 release, **core CPI** from
12 December 1996, **payrolls** from 6 May 1955, **unemployment** from 15 March 1960, and **GDP** from
4 December 1991. Correction and seasonal-revision days are not events: FRED lists them beside the
releases, but only a day that published something new is kept, plus every GDP estimate. Not every
release date has one — a date is stored because FRED knows the release
happened, and the vintage files do not always start on that exact day — so some bars say the event
and nothing more. **PPI has no figure without a FRED key**; with one it is read from February 2014,
when the PPI final-demand headline series begins.

**Keeping dates current.** The dates ship with the terminal: US release dates from FRED and Fed
decisions from the Federal Reserve through December 2027 (the release dates after 19 December 2026
are the scheduled ones, with no figures until FRED has them; the 2027 ones come from the BLS and BEA
schedules, since FRED had not listed them yet), plus the rule-worked
expiries, holidays and halvings. One-off closures such as a national day of mourning are not listed.
If you add a **FRED key in API Keys**, the terminal also refreshes release dates and figures from
FRED — including PPI — in the background: at most once every 12 hours, never while you are reading,
and only while **Level** is not Off. The status line under the Level setting says which state it is
in: *"Release dates stored up to 22 December 2027. Add a FRED key in API Keys to keep them current and
get PPI figures."*, the date and time of the last successful update, or the time and a short reason
for the last failure (*"no answer"* for a network or timeout problem). A failure keeps the copy from
the last success and never interrupts navigation or makes a sound. **Update release dates now** does
the same immediately, skipping the 12-hour wait; with no key it simply refreshes the status line. The
last fetch is saved to disk, so a restart with no network still has it. Nothing is fetched when
Level is Off.

A second status line below it covers the expected figures: *"Expected figures: Kalshi, 12 releases
read, updated 18 November 2026 at 14:02"*, or *"Expected figures: Kalshi not reached yet."* Kalshi
needs no key. Its past releases are read in the background, newest first, at most forty per pass,
and its upcoming releases at most once an hour; a Kalshi failure simply leaves the last expected
figures in place.

**The landing bell.** Arriving on a bar whose events pass the filter plays a small bell after the
price reading, so events can be noticed with speech muted. It is deliberately unlike every other
chart sound: two falling notes for an important event (CPI, the jobs report, a Fed decision, a
halving), one note for medium and low, and the low one is quieter. It never repeats while you stay
on the same bar, and it sounds during playback as the cursor crosses event bars. **Sound on event
bars** under the Market events setting turns it off. It is also silent when Level is Off, when
Shift+F3 mutes earcons, and — while arrowing — when F3 turns chart sonification off. The bell has a
**MarketEvent** entry in the Sound Designer's Earcon Assignments, so you can replace it with one of
your own patches.

**Countdowns before an event.** With **Level** on, an event with an exact time is counted down
before it happens, but only when it touches a market on an open chart tab or a market you hold a
position in. The default is *"CPI in 15 minutes."* and then *"CPI in 1 minute."*; when Kalshi has a
provisional expected figure it is named first: *"CPI, expected -0.1, in 15 minutes."* The setting
**Countdowns before events**, under **Market events on the chart**, chooses **Off**, **1 minute**,
**5 and 1 minutes**, **15 and 1 minutes** or **30, 15 and 1 minutes**. The countdowns are spoken on
the alerts tier: **Shift+F2 mutes them and F2 does not**. A countdown whose moment passed while the
terminal was asleep or busy is skipped, never said late — starting at 15 minutes minus 10 with
15- and 1-minute leads says only the 1-minute one. Day-only events (expiries, holidays, halvings
and old dates without a time) are not counted down.

**Your positions.** If you hold a position in a market the event touches, the countdown names it:
*"CPI in 15 minutes. You're long 0.05 BTC on MEXC, stop at 89000.00."* Up to three positions are
named, then *"And 2 more."* The **"stop at"** part appears only when a working stop or stop-limit
order rests on that symbol; without one the position is named without it. Paper positions say
*"on Paper"*. A position whose market cannot be identified is not guessed at and is left out.

**The release read-out.** One minute after the event the terminal says what price did first, from
the chart in front of you: *"CPI out. BTC down 0.8% in the first minute."* The change runs from
that chart's last live price before the event (up to five minutes before it) to its newest price in
the first minute after it, rounded to one decimal. It says **up**, **down** or **unchanged** when
the rounded change is zero. If the chart got no live update after the event in that minute — a
stock chart before the open, for example — it says only *"CPI out."* and nothing about price. If
the app was asleep before the event, the first update within five seconds after it stands in for
the price going in; without one there is no reaction. If the chart in front of you does not touch
the event's market, likewise only *"CPI out."*

**The figure.** For an economic release with a FRED key, the read-out ends *"Waiting for the
figure."* The terminal then asks FRED for that one release's figure at 2, 5, 15, 30 and 60
minutes, at most five times, and reads it with the same wording as the bar clause — *"CPI up 3.1%
on the month, previous up 2.9%"* — as soon as it arrives. When Kalshi has an expected figure, the
arrival reads *"CPI 3.1, expected 3.0, hotter."* Asking stops once the event has figures;
if the last try finds none, nothing more is said. Without a key there is no "Waiting for the
figure" and no request. FRED can lag the official release by minutes, so the figure may not arrive
within the hour.

Every countdown, read-out and figure also plays the market-event bell, under the same
**Sound on event bars**, Shift+F3 and Sound Designer gates as the bar bell. When the app window is
hidden, the same text becomes a desktop notification; nothing arrives from this feature while the
browser itself is closed yet.

For CPI, jobs, PPI and GDP the future dates come from FRED, so **without a key the only future
countdowns are Fed decisions**, which the shipped seed carries into 2027.

### Headlines: company filings (SEC EDGAR)

A US company's filings with the SEC are said the minute EDGAR makes them public, for the stocks you
are looking at or holding: *"AAPL filed an 8-K: earnings results."* This is the first kind of
headline; news stories from Finnhub are the other (next section). It needs no key and no account.

**Turning it on.** Settings, Narration, **Headlines**, **Headlines level**: **Off** (the default),
**Important only**, **Important and medium**, or **All**. Off means nothing is fetched at all.

**Which stocks.** Every open chart tab whose market is a stock, and every stock you hold a position
in (paper or at a venue), each once. A crypto pair, a currency or most ETFs are not SEC filers and
are skipped; a symbol EDGAR does not know is asked about again only once an hour.

**How soon.** Each of those stocks is checked once a minute while EDGAR accepts filings (weekdays,
6 AM to 10 PM New York time) and every 15 minutes otherwise. A filing is therefore said within about
a minute of becoming public, between bar closes, not at them.

**What is said, and what is not.** One sentence per stock per check. The most important new filing
is said in full and the rest are counted: *"AAPL filed an 8-K: earnings results. 2 more filings."*
How important a filing is:

| Important | Medium | Low (said only at **All**) |
| --- | --- | --- |
| 8-K with earnings results, bankruptcy, a cybersecurity incident, a completed acquisition or sale, debt repayment brought forward, a write-down, a delisting notice, an auditor change, past statements no longer reliable, a change in control; tender offers and the company's answer; merger proxies | 8-K with a new or ended material agreement, new debt, job-cut costs, an unregistered share sale, a change to shareholder rights, a director or officer change, a public disclosure or "other events"; 10-Q, 10-K, 20-F, 40-F; late-filing notices; 13D (a stake over 5 percent that may seek influence); S-1, F-1; deregistration (Form 15) | Insider trades (Forms 3, 4, 5) and planned insider sales (144); 13G (a passive stake); 6-K; S-3; proxy statements; the other 8-K items |

An 8-K is as important as its most important item. Prospectus supplements (424B), free-writing
prospectuses, extra proxy material and exchange notices (25-NSE) are **never** announced: a large
company files them by the dozen for its bonds and notes. They still appear in the dossier's list.

**When it starts.** The first check of a stock only takes note of what is already there, so opening
a chart does not read out its last twenty filings — except a filing from the last five minutes,
which is still news. A filing found more than ten minutes after EDGAR accepted it ends with its age:
*"Accepted 25 minutes ago."* One found more than two hours late (the computer slept, the network was
down) is not said at all; it is in the dossier. Closing a stock's last chart forgets it, and turning
the level Off forgets everything, so neither reads out the gap afterwards.

**How it sounds.** Spoken on the alerts tier, like market events: **Shift+F2 mutes it and F2 does
not**. Each headline plays its own short sound, a quick rising two-note blip (three notes when it is
important), so it is not mistaken for the market-event bell; Shift+F3 silences it, and the Sound
Designer lists it as **Headline** for your own patch. When the app window is hidden it becomes a
desktop notification titled "Headline". Every headline said is kept by **What changed (Alt+U)**
under **Headlines**. As with market events, nothing arrives while the browser itself is closed.

**Where to read more.** The asset dossier (Alt+I) on a US stock has a **Recent filings** tab: the
twenty newest filings, newest first, each with the time EDGAR accepted it in New York time, its
words, and whether headlines would announce it.

### Headlines: news from Finnhub

With a Finnhub key, Finnhub's news is said too: stories from Yahoo Finance, CNBC, Benzinga and
Seeking Alpha for your stocks, and from Cointelegraph and CoinDesk for your coins. A free Finnhub
account is enough; it is the same key as the Finnhub price data and the earnings dates, in **API
Keys** under Finnhub. Without a key nothing is fetched and nothing is said.

**Turning it on.** It follows the **Headlines level** (Settings → Narration) and **Include news wire
stories** (ticked by default; untick it to keep the filings and drop the news). There is no switch of
its own: the key is the switch. Finnhub is the terminal's only news source.

**Which symbols.** The stocks the filings use (open stock charts and held stocks), plus every coin
on an open crypto chart and every coin you hold, by the coin itself: a chart of BTC/USDT, XBT/USD or
BTC-USD all hear Bitcoin stories.

**How fresh.** Finnhub's free key has no live news feed, so the terminal asks: each of your stocks
about once a minute, and one list for all your coins about once a minute. With more than fifteen
stocks it takes longer to get round them all (twenty-five stocks: each every 100 seconds), so that
the free key's limit is never reached and the Finnhub price data on the same key keeps working. How
long Finnhub itself takes to list a story after it is published has not been measured yet.

**Only stories that name the symbol.** Finnhub's list for a stock holds many stories that only
mention it in passing — on one day in testing more than half of Apple's were about Dell, Micron or
the market — so a story is said only when its headline names the stock (*AAPL*, *$AAPL*) or the company
(*Apple*, *Walt Disney*, *Bank of America*; also *Google* for Alphabet, *Facebook* for Meta,
*MicroStrategy* for Strategy, *Berkshire*). The company name comes from the SEC's list of tickers. For coins it must name the coin, as its symbol in capitals
(*XRP*, *BTC*) or its name with its capital letter (*Bitcoin*, *Ether*, *Solana*, *Monero*); a
coin outside the terminal's list of 25 names is matched by its symbol only.

**What is important.** Stories come with no importance, so the terminal judges by the headline's
words:

| Important | Medium | Low (said only at **All**) |
| --- | --- | --- |
| Results and earnings per share, beats and misses, trading updates, guidance given, raised, cut or withdrawn, takeovers and mergers (agreed, or with no talk of terms), going private, bankruptcy, delisting, exchange listing and non-compliance notices, FDA approvals and rejections, ETF approvals and rejections, trading halts and resumptions, restatements, share offerings, SEC, Justice Department or FTC charges and subpoenas, a chief executive leaving, recalls, a cut or skipped dividend, a stock split, a hack, data breach or stolen funds | Analyst upgrades, downgrades and new coverage, takeover talk (in talks, proposed, opposed, a percentage stake), a dividend rise, a new buyback, contracts and orders won, strategic partnerships, joint ventures, supply and licence deals, lawsuits, settlements and investigations, job cuts and closures, short sellers, a new or departing finance chief, operating chief, president or chair, FDA dates and trial data | Everything else. Always low, whatever the words: results dates and conference-call notices, conference appearances, law-firm investigation notices, share-holding and director-dealing notices, advisers to a deal, routine buyback reports, meetings and proxies, bonds, notes and loans, price targets and ratings notes, a plain dividend declaration, options-activity and "whale" notes, "why the shares are moving" notes, movers lists, earnings previews, and any story about more than four symbols |

Finnhub's own filler is kept low too: questions in the headline, "how to" and "what to know"
explainers, "Here's why" pieces, earnings-call transcripts and key-metrics notes, "Stock Market
Today" wraps, industry market reports, short-interest and "fully priced" notes, and **every Seeking
Alpha piece** (they are signed opinion). Subpoenas are important; investigations, outages and signed
deals are medium.

**What is said.** A symbol's first story waits three seconds for the others news desks send in a
burst, then one sentence is said: the most important story in full and the rest counted, *"AAPL:
Apple Reports Q4 Results, Beats Estimates. 2 more headlines."* After that, nothing more is said for
that symbol for a minute; stories in that minute are gathered into the next sentence. A story
edited after it was said is not said again. A story found more than ten minutes after it was
published ends with its age, *"Published 25 minutes ago."*, and one more than two hours old is not
said. A story about two of your symbols names both, *"AAPL, BTC: ..."*. The same story told by two publishers in nearly the same words is
said once.

**How it sounds.** Exactly as the filings: the alerts tier (Shift+F2 mutes it), the Headline sound,
a desktop notification when the window is hidden, and **What changed (Alt+U)** under Headlines.

**When it starts.** As with the filings, the first look at a stock (or at the coin list) only takes
note of what is there, except a story from the last five minutes. Closing a stock's last chart
forgets it.

**If the key is refused** the terminal waits half an hour before asking again; if Finnhub says
there have been too many requests it waits a minute. Without a key nothing is sent.

**In the dossier.** The **Recent news** tab lists Finnhub's stories for the last seven days (for a
coin, the newest crypto list), the twenty newest first, each story once, with its New York
publication time, the headline and the importance the live headlines give it. Its footnote says
which service answered, and says so when the key is refused. The source column names the publisher.

**Not covered.** Finnhub's general market news is not said, only stories about your own symbols.
A big event can bring many differently worded stories (twelve about one short-seller report, in one case); each is said separately, at most one sentence a minute per symbol.

### Headlines on the chart, and the NEWS list

Each headline for a stock or coin is also placed on the chart, on the bar it arrived in: the bar
whose time holds it, or the next bar when it arrived between bars (overnight, at a weekend). One
that arrived after the newest bar ended sits on the newest bar. Brick charts (Renko, Kagi, Point and
Figure, range bars and the other built types) carry none, because a brick has no time of its own; a
forex, index or futures chart has no headlines either.

- **The arrow keys** add the headline to the bar reading: *"Headline: Apple Reports Q4 Results.
  2 more headlines."* The most important one is read, and only the ones your **Headlines level** lets
  through; with the level off nothing is added.
- **Alt+Shift+D** reads every headline on the bar, whatever the level, with its time, source and
  importance: *"2 headlines on this bar: Nov 20 14:02 UTC, Yahoo, important: Apple Reports Q4
  Results."*
- **Period** (`.`) jumps to the next bar with a headline and **Shift+period** (`Shift+.`) to the previous one, at your
  level. With headlines off they say so; at either end, *"No later headlines."* or *"No earlier
  headlines."*
- **Ctrl+Alt+Shift+period** (`Ctrl+Alt+Shift+.`) turns headlines off, and on again at the level they had (from off, at
  important only): *"Headlines on, important only."*

**Which headlines.** Every headline matched to one of your symbols this session, said or not — one
held back by the minute per symbol, or below your level, is still there. And on your first look at a
stock or coin chart the terminal reads that chart's own past: Finnhub's stories that name it and its
SEC filings, back to the chart's first bar or 30 days, whichever is shorter, again every half hour.
A coin gets only Finnhub's newest hundred or so crypto stories, which on a free key is all there is.
A small triangle is drawn under each bar with a headline; see below.

**Headline markers.** **Settings > Appearance > Draw headline markers** (on by default) draws a
small upward triangle under each bar that has a news headline. It is solid when one of the
headlines on that bar is marked important, and hollow otherwise. It sits just above the bottom of
the price pane with a background halo, so a wick or a volume overlay does not hide it. It is not
drawn on brick charts, and market events are not drawn. When you zoom far out and markers would
overlap, some are left out (an important one is kept over a plain one), so one triangle can stand
for more than one headline. Headlines are spoken either way, and turning the markers off changes
nothing you hear.

**The NEWS list.** Type `NEWS` in the Go bar (`/` or Alt+G) for every headline kept in the history,
newest first: *"AAPL: Apple Reports Q4 Results. Important, Yahoo, Nov 20 14:02 UTC, not said."*
*Not said* marks one you never heard. `NEWS AAPL` lists one symbol's; `NEWS` with any other words
searches the headlines. Enter on a line goes to its bar when it is on this chart, otherwise tells
you which symbol it is for: *"It is for MSFT, not this chart. GP MSFT opens it."* The list is
kept when you close the terminal: up to 3,000 headlines from the last 35 days (the newest 200 are
listed).

**On the website.** The headlines are SEC filings only, which need no key. The website has no API
Keys dialog, so a Finnhub key cannot be added there, and a shared key on the server is not offered:
Finnhub's terms do not allow its news to be passed on to others without its written permission.

### The calendar screen (Alt+E)

**Alt+E**, or the **Market events** toolbar button, opens a calendar of the days ahead. It opens
whatever the **Level** setting is — you asked for it, so Off does not hide it. The FRED status
sentence from Settings sits at the top, in its own paragraph, so you know whether the dates are
the shipped ones or a recent update; the Kalshi expected-figures status sits in the paragraph
under it. There is no earnings line yet; that is the next stage.

**Filters.** A **Range** select offers **Next 7 days** (the default), **Next 30 days** and **Past
30 days**. **Importance** offers **Important only**, **Important and medium** and **All**; it
starts on the user's Level. Below those are one tick box per kind — **Economy**, **Fed**,
**Expiries**, **Holidays** and **Bitcoin halvings** — also starting from the user's setting. When
Level is **Off** there is no level to start from, so the screen starts on **Important only** with
every kind ticked. **Only events touching my charts and positions** is off by default; on, it
keeps an event only when its market is on an open chart tab or is held by a position, using the
same test as the live countdowns. The app reads your positions only around a countdown or a
release read-out, never on its own, so a market you hold counts here only once a notice has read
them in this session; an open chart's market always counts. Each filter has its own label, and the group is announced as
"Filters".

**The days and the lines.** Each day with passing events is an `<h3>` such as *"Wednesday 11 March
2026"*, with one line per event in time order. The line is a button whose text puts the most
important part first: *"8:30, CPI, important, previous up 2.9%."* The time follows your F12 clock, so
it is UTC or local and 24-hour or 12-hour as you chose; a day-only event says **"all day"**. The
importance word is **"important"**, **"medium"** or **"minor"**. A past event with a figure reads
it in the same words as the bar clause — *"up 3.1% on the month, previous up 2.9%"* — and a
future one reads only its known **"previous …"** figure. When Kalshi has an expected figure it
comes after the importance word — *"8:30, CPI, important, expected 0.3, up 3.1% on the month,
previous up 2.9%."* — and an upcoming one carries it too, moving until the release. If nothing
matches, the screen says *"No events in this range with these filters."* and shows no empty
heading.

**Enter on a line** closes the screen and takes the chart to the event's bar through the same
navigation as the apostrophe jump, so you hear the bar reading and the jump clause. If the event
is not on the bars your chart has loaded — it is in the future, or older than the loaded history
— the screen stays open and says, through the speech router, *"CPI on 11 March 2026 is not on this
chart's bars."* Focus stays on the line.

**"Alert me before".** Each exact-time event has a toggle button whose accessible name includes
the event (*"Alert me before CPI, 11 March"*), with **aria-pressed** saying whether it is watched.
Pressing it announces *"Alert set for CPI, 11 March, 15 and 1 minutes before."* or *"Alert removed
for CPI, 11 March."* A day-only event cannot be watched: its button is disabled and reads **"No set
time"**, because there is no moment to count down to.

A watched event is the one exception to the Level, kind, importance and touching rules. It is
counted down and read out even when the Level is **Off**, its kind or importance is filtered out,
and it touches no open chart or held position — you asked for this one by name. Its leads are your
**Countdowns before events** setting; when that is **Off**, a watched event uses **15 and 1**
minutes rather than staying silent. The watch list is stored by event id, so it survives a restart
and a chart change. Ids whose event is more than two days past are dropped whenever the list is
written; tomorrow's survives. Like the other live notices, a watched alert is not spoken while the
browser is closed.

**History.** Each line has a **History** disclosure (its accessible name includes the event) with
the last **six** releases of the same source before this one, newest first — same source meaning
the same id prefix, so a CPI line lists CPI releases and a Fed line lists Fed decisions. Each
entry gives the date, the figure in the existing words (or **"no figure"** when the source had
none), the expected figure and the surprise word when Kalshi has one — *"expected 0.3, by Kalshi,
hotter than expected"* — and, when the bar that release sits on is loaded on the focused chart and
the chart touches the event's market, what price did over that bar in Alt+Shift+D's words:
*"13 February 2026, up 0.3% on the month, previous up 0.2%, expected 0.3, by Kalshi, as expected;
Price fell 1.2% over this bar."* A release older than the loaded history, or on a market your
chart does not touch, has no price part. Fewer than six earlier releases lists what exists; none
says **"No earlier releases."** Expiries and holidays have History too, with no figure part.

### The market pulse (Alt+P)

**Alt+P** answers "how is the market right now?" in one spoken sentence, without you having to
visit six charts. It reads a watchlist named exactly **Pulse**, in that list's order, and ends with
anything you hold that is not already on the list:

> *"S&P up 0.4, Nasdaq up 0.6, Bitcoin down 1.2, Ethereum down 2.1, ten-year 4.31, up 3 basis
> points, dollar index flat, gold up 0.2, 4 minutes old, oil unavailable, VIX closed, up 2.1
> Friday."*

**The list.** The first time you press Alt+P with no Pulse list, the terminal creates one with
nine items in this order: **S&P**, **Nasdaq**, **Bitcoin**, **Ethereum**, **ten-year** (the US
10-year yield), **dollar index**, **gold**, **oil** and **VIX**. Each is resolved against the
providers you have configured — a symbol on a provider you can use now, stored in that provider's
own spelling. If a market has no usable source, the sentence ends by naming it: *"Left out, no
data source: VIX. Add them in the watchlist screen, Alt+M."* That happens only on the press that
creates the list; after that, add or remove it yourself.

**Edit it in the watchlist screen (Alt+M).** Pulse is an ordinary watchlist: add, remove and move
symbols there. The order is fixed and is never re-sorted, so your ear can learn where Bitcoin
comes. If the list is empty, Alt+P says *"Your Pulse list is empty. Add markets to it in the
watchlist screen, Alt+M."*

**Positions are added, not saved.** After the list, the pulse appends each position you hold that
is not already on it, in the order the broker or paper account returns them. These are for that
reading only; they are never written into the saved Pulse list.

**What each item says.** A change is one decimal, with no "percent" word: *"Bitcoin down 1.2"*.
**Flat** means it rounds to 0.0. A yield reads its level and changes in **basis points**: *"ten-year
4.31, up 3 basis points"*, singular *"1 basis point"*. A quote more than two minutes old adds its
age: *"gold up 0.2, 4 minutes old"*. **Unavailable** means the quote did not arrive within the
pulse's four-second limit or its fetch failed; the rest of the sentence still speaks. A **closed**
market reads its most recent session's change and names the day: *"VIX closed, up 2.1 Friday"*,
with *"today"* and *"yesterday"* used where they fit. A closed yield keeps both: *"ten-year
closed, 4.31, up 3 basis points Friday."*

**What "closed" means.** US stocks, indices and bonds are open Monday–Friday, 09:30–16:00 US
Eastern, and closed at any other time; during those hours a newest one-minute bar more than
fifteen minutes old also counts as closed, which is how a holiday reads. Forex and commodities
are closed from Friday 17:00 to Sunday 17:00 Eastern. Bitcoin and Ethereum never close.

**The stated start.** Stock, index, forex and commodity changes run from the **previous session's
close**. Bitcoin and Ethereum run from **midnight UTC** by default, so the number is today's move.
Under **Settings (F12) → Narration → Market pulse**, **Pulse: crypto change measured from** offers
**Midnight UTC** or **Last 24 hours**; the second makes crypto a rolling day. An unknown saved
value reads as Midnight UTC.

**One sentence under one deadline.** Every item is fetched at once under a four-second limit, so a
slow quote becomes "unavailable" rather than making you wait. If the sentence is not ready one
second after you press, the terminal says *"Gathering the pulse."*; pressing Alt+P again while it
gathers says *"Still gathering the pulse."* and starts nothing new. Nothing is spoken after the
sentence — a late answer is dropped, not added.

**F2 and Shift+F2 do not mute the pulse.** You asked for it by pressing Alt+P, so it is spoken on
the interface tier and both chart and alert mutes leave it alone, like the detail key.

**Ctrl+Alt+P reads the last pulse in detail** (Go bar: `PULSED`). It never fetches; it reads the
reading Alt+P last made, item by item, with what the short sentence leaves out:

> *"Pulse read 3 minutes ago. Bitcoin: BTC/USD on Coinbase, 94210.50, down 1.23% from midnight
> UTC 95387.60, last minute bar ended 1 minute ago. ten-year: TNX on Fmp, 4.31%, up 3 basis points
> from the previous close 4.28%, daily bars only. VIX: ^VIX on Fmp, closed; last session Friday
> ended at 15.32, up 2.10% from the session before, 15.01. oil: WTICOUSD on Fmp, unavailable, no
> usable quote within the four-second limit."*

Changes here have two decimals and a percent sign. Before any Alt+P it says *"No pulse read yet.
Press Alt+P first."*

**On a Dot Pad, the pulse appears on the braille strip as well**, short enough to feel: *"SPX
+0.4, BTC -1.2, 10Y 4.31 +3bp, DXY 0.0, Gold +0.2 4m, Oil n/a, VIX cl +2.1"*. "cl" is closed, "4m"
is four minutes old, "n/a" is unavailable. The strip shows one item at a time: the Dot Pad's pan
right and pan left keys step through them instead of panning the chart, and pan right past the
last item gives the strip back to the chart. Live ticks leave it alone; moving the cursor,
changing the focused series or line, or 60 seconds give the strip back to the chart. A screen
reader's own braille display already shows the spoken sentence, so this is for the Dot Pad.

### What changed (Alt+U)

**Alt+U** answers "what happened while I was not listening?". It reads a log the terminal keeps
all the time — including while the browser is closed on the local web host — of the things that
already made it speak. The item text is the sentence you would have heard when the thing happened;
Alt+U only replays it with a time.

> *"7 changes since 09:40, 47 minutes ago. Money: 09:52, BTC/USDT stop hit, sold 0.1 at 94,210.
> Alerts: 09:44, BTC/USDT crossed above 95,000. 10:01, ETH/USDT RSI above 70. Events: 10:00, CPI out,
> up 0.3, hotter than expected. Connection: 10:12, MEXC disconnected. Press Alt+U again for 2 more."*

**The order is fixed:** money first (fills, partial fills, stop hits, take-profit hits), then
alerts that fired, then market events released (the read-out and the figure), then headlines
(company filings, read as **Headlines**), then unusual moves, signals, and connection problems.

**Unusual moves** are a bar that closed far outside that chart's own usual move: *"Unusual moves:
14:00, BTC/USDT 1h up 4.2% in one bar, 9 times its usual move."* "Usual" is the middle size of the
46 bar-to-bar moves before it on the same chart and timeframe, so a 2% hour is news on EUR/USD and
not on a small coin. Five times the usual move or more counts; the "times" is rounded down. The
terminal checks the chart you are looking at, every open background tab, and, with the browser
closed, every saved tab the background monitor watches. Unusual moves are only kept for Alt+U;
nothing is said when one happens.

**Signals** are a watched chart's narration ladder (the series you marked with N) at a bar close:
*"Signals: 14:00, ETH/USDT 4h: RSI crossed above 70."* They come from your open background tabs and,
with the browser closed, from the saved tabs the monitor narrates. The same chart and bar from the
browser and the monitor is kept once.

**Your positions since you left.** When you leave, the terminal notes every open position (the
paper account in paper mode, otherwise every venue with an active trading key, never a key that can
withdraw). The next Alt+U says how each moved, straight after the first sentence: *"Positions since
09:40: BTC/USDT made 42.10, ETH/USDT lost 8.30, SOL/USDT opened, XRP/USDT closed."* The amount is
the change in the position's unrealized profit, in the venue's own currency. A position you added
to or reduced says *"size changed"* instead, a symbol held on two venues names the venue, and if a
venue cannot be reached you hear *"Positions since 09:40 could not be read."* rather than a wrong
"closed". It is said once; the next press does not repeat it. Alt+U waits up to five seconds for
the venues.

**The top five, then ask again.** A press reads at most five items and ends with **"Press Alt+U
again for N more."** when anything remains. The next press starts **"N more."** and continues. The
**caught-up mark moves past the items that were actually spoken**, so an interrupted catch-up keeps
the rest; an item you never heard stays unheard.

**Nothing new** says *"Nothing new since 09:40."*; a log that has never recorded anything says
*"Nothing recorded yet."*

**Coming back.** With **Settings (F12) → Narration → What changed → Offer a catch-up when I come
back** on (the default), returning after at least five minutes says *"You were away 47 minutes,
3 things changed, Alt+U to hear them."* It only offers — it never reads the items or marks them
heard. On the web host the away mark is set when the browser connection drops; on the desktop it is
set when the window is hidden to the tray, the app is stopped, or it closes.

**F2 and Shift+F2 do not mute the catch-up.** You asked for it by pressing Alt+U, so it is spoken
on the interface tier, like the pulse and the detail key.

**What is kept.** The log is `change-log.json` in your own data folder: at most 500 entries, no
entry older than seven days. The same fill seen by the browser and by the background session is
stored once. If the file is unreadable it is moved aside as a `.corrupt-*` copy and a fresh log
starts, rather than being overwritten.

Not yet recorded: the ladder of the chart you are looking at (you hear it as it happens), chart
formations (the `,` list), and market events released while the browser is closed.

**The morning brief (Ctrl+Alt+B).** Press **Ctrl+Alt+B**, or type **`BRIEF`** in the Go bar (Alt+G or `/`), to hear three things as one
sentence: what Alt+U would say, the market pulse (the same words as Alt+P), then today's market
events: *"3 changes since 22:10, 9 hours ago. ... gold up 0.4, S&P down 0.2. Today: 13:30, CPI,
important."* It first says *"Gathering the brief."*; pressing
again while it gathers says *"Still gathering the brief."* "Today" is the day on the clock the
terminal speaks (F12, local or UTC), whole, so an event earlier today is still listed. The events
follow your market-events level, kind boxes and open or held markets like the live notices; with
market events off it still says the important ones, since you asked. At most six are read, then
*"N more in the calendar."* What changed is marked heard only after the whole sentence is said,
and Ctrl+Alt+P afterwards reads the brief's pulse in detail. Alt+B stays the order book.

### The Go bar (Alt+G)

**Alt+G**, or **`/`** (slash, anywhere you are not typing in a box), opens one
text box that reaches every action in the terminal by typing, so you do not have to remember the key
chord for something you use once a week. Type a name (`market pulse`), a plain alias (`calendar`) or
a short code (`ECO`), and press Enter.

**What you type finds, in this fixed order:**

1. an exact code (`PULSE`);
2. an exact name or alias (`market pulse`, `calendar`);
3. the start of a code, alias or name (`pul`);
4. the start of a word inside a name or alias (`scale` finds **Log scale**);
5. a near-miss spelling (`plse`), for four characters or more.

A setting's label uses the same five tiers; a keyword is an exact whole word and comes after
every label match. Plain text lists settings after the commands. Case does not matter. A few named codes are worth learning:

| Code | What it opens |
| --- | --- |
| `ECO` | Market events calendar (the same screen as Alt+E) |
| `PULSE` | Market pulse (Alt+P) |
| `CHANGES` | What changed (Alt+U) |
| `BRIEF` | The morning brief: what changed, the pulse and today's market events (`brief`, `morning brief`) |
| `NEWS` | Every headline this session, newest first (`headlines`); `NEWS AAPL` for one symbol |
| `HDLN` | The Headlines level setting |
| `EVTS` | The market events level setting |
| `CPAT` | The Describe chart patterns setting |
| `DES` | Describe the chart layout — axes, scales, panes and what is hidden |
| `CANDLE` | Draw the price as candlesticks (`candles`, `candlestick`) |
| `LINE` | Draw the price as a line through the closes (`line chart`) |
| `AREA` | Draw the closes with a filled area under the line (`area chart`, `mountain`) |
| `RENKO` | Draw price movement as bricks (`renko`, `bricks`); `RENKO 500` sets a fixed box, `RENKO ATR 20` an ATR length |
| `REG` | Prices on a linear ruler (`regular scale`, `linear scale`, `linear`) |
| `PCT` | Percent from the first visible close (`percent scale`, `percentage`) |
| `IDX` | First visible close set to 100 (`indexed`, `index to 100`, `rebase`) |
| `HELP` | Help (F1) |
| `GO` | The Go bar itself |

**Every other command can be reached by its name**, for example `log scale`, `Heikin-Ashi`,
`heikin ashi chart`, `line chart`, `area chart`, `zoom in`, `add indicator`, `draw a trend line`,
`market watch`, `settings` or `what is armed`.
The list under the box shows each match as *name — one line of help — the key it is bound to
now*, so a rebind is reflected without a second table.

**The keys inside the box.** Down and Up move through the suggestions; focus stays in the text
box, so you keep typing. **Tab** completes the typed text to the highlighted suggestion's code.
**Enter** runs the highlighted suggestion, or the top one. **Escape** closes the box and returns
focus to the chart, saying nothing extra. With nothing matching, Enter says *"Nothing matches
…"* and leaves the box open.

**After a short pause** (half a second) the terminal politely reads the top suggestion, for
example *"Market pulse, Alt plus P. 2 more."* A new keystroke cancels the read. Moving through
the list does not repeat it — your screen reader is already reading the option you are on. This
read is on the interface tier: F2 and Shift+F2 never mute what you asked for.

**Money is never fuzzy.** The quick-trade commands (arming a risk budget, setting the stop,
placing the order) run only from their exact code (`R05`, `R10`, `R20`, `QSTOP`, `QLIMIT`,
`QMARKET`, `QDISARM`, `QARMED`) or their exact full name (*"Arm 1 percent risk"*). The typed
money commands `BUY`, `SELL` and `FLAT` are spelled exactly too. A prefix, an alias, the start
of a word or a typo never reaches any of them, and no money code is a word you would type for
anything else (typing *market* finds Market pulse and the market watch, never an order).
Placing from the Go bar with nothing armed says *"Nothing armed."*

**Commands that take a value.** Put the value after the verb — or before it; both are the same
command. `TF 4h` and `4h TF` both change the chart's timeframe; `GP BTC` and `BTC GP` both open
BTC.

| Verb (and aliases) | Value | What it does |
| --- | --- | --- |
| `TF`, `timeframe` | a timeframe | Changes **the chart on screen** to it. `TF 4h`, `4 hours TF`, `TF 15m`, `TF 1M` |
| `GP`, `SYM`, `chart`, `symbol` | a symbol | Opens it on the active tab, keeping its timeframe. `GP BTC`, `BTC GP`, `GP BTC/USDT` |
| `PROV`, `provider`, `venue` | a provider name | Chooses that provider in the toolbar and lists its symbols; it does not load. `PROV Kraken` |
| `IND`, `indicator`, `add` | an indicator name | Adds it with the dialog's defaults. `IND rsi`, `add macd` |
| `ALERT`, `alert` | a price | Opens the Alerts form with that price filled in. `ALERT 95000`, `ALERT 95k`, `ALERT 1.2m` |
| `GOTO`, `go to`, `date` | a date or an event name | Moves the cursor there. `GOTO 2024-03-01`, `GOTO 1 March 2024`, `GOTO CPI` |
| `FIND`, `find` | a candle pattern or chart formation | Moves to the next one right of the cursor. `FIND hammer`, `FIND double top` |
| `TPL`, `template` | an indicator template name | Replaces **this chart's** indicators with that template. `TPL Oscillators`, `TPL` alone opens the apply list |
| `REF` | — | Reloads **the chart on screen**. `REF` |

The chart type verbs `RANGEBAR`, `LINEBREAK`, `KAGI`, `PNF` and `BASELINE` take a value too;
see Chart types.

`TPLS` (or `save template`, `save indicators`) saves the chart's indicators as a template. A
timeframe or an ISO date on its own (`4h`, `15 min`, `2024-03-01`) is offered as the command it
obviously means. Nothing else is guessed without its verb. A command whose own name holds one
of these words — *Add a chart tab*, *Change the timeframe*, *Focus the chart*, *Alert manager* —
is still that command when typed in full, and it is listed first; while you are still typing it,
the value matches come first and the command follows them in the list.

**What each one says.** *"Loading BTCUSDT, 4 hours."* and then the load's own speech; already on
it says *"Already on 4 hours."* A
symbol that matches more than one place is never picked silently: *"BTC, 3 matches: MEXC BTCUSDT,
MEXC BTCUSDC, Kraken XBTUSD."* — press Down to move onto the one you want, then Enter. An exact
full symbol on the current venue runs on its own. A symbol from a watchlist brings its provider
and market with it. Adding an indicator says where it landed (*"RSI added, its own pane."*).
`ALERT` only opens the form; read it and press Add. A date before the first bar or after the last
does not move and says why. `FIND` scans only when you press Enter; with no match after the cursor
it tells you how many were before it. A bar answers to its own shape as well as to the multi-bar
pattern it ends, so `FIND doji` stops on the doji that closes a morning doji star.

**Settings by name.** Type a setting's own label — `text size`, `magnet snap`, `speak the time` —
or an exact word from its keywords (`tactile` finds **Braille display**). A label matches like a
command name: exact, prefix, start of a word, then a near miss; a keyword matches only as an
exact whole word and is listed after every label match. Plain text lists settings **after** the
commands, never ahead of them. `SET <text>` searches settings only; `SET` on its own is still the
command that opens Settings. Choosing a setting opens its tab and puts focus on its control; a
row this build does not render is not offered, and a named row that is missing says *"<Label> is
not in this version."* No match: *"No setting matches <text>."*

**HELP reads; it never runs.** `HELP GP` says everything the command is:
*"Change the symbol. Codes SYM, GP. Change the symbol in the toolbar."* — the key is included
when there is a live binding and left out when there is none, and codes are left out when the
command has none. `HELP text size` says *"Text size, a setting on the Appearance tab. Type SET
Text size to go there."* Enter on a HELP line says it again and **leaves the box open with your
text unchanged**: no command, no dialog and no order is run by HELP, so `HELP BUY` only explains
the typed buy command. No match: *"No command or setting matches <text>."* `HELP` on its own is
still F1.

**Typed money: `BUY`, `SELL`, `FLAT`.** The verb must be the first word, spelled exactly (any
letter case), and it only **fills in** the trading dashboard. Submit is still yours: on a live
account it reads the order back and waits for Confirm.

| You type | What the dashboard gets |
| --- | --- |
| `BUY` / `SELL` | the side only; the ticket's type and quantity are left as they were |
| `BUY 0.5` | side, quantity 0.5 in base units, type Market |
| `BUY 0.5 95000` or `BUY 0.5 at 95000` | side, quantity 0.5, type Limit at 95000 |
| `FLAT` | the focused chart's symbol; finds its open position |

A quantity or price is a positive number written with digits and at most one dot. `1,5`, `1e3`,
`-1`, `0`, `abc` and `half` are refused in words and nothing opens: *"BUY takes a quantity and an
optional limit price, like BUY 0.5 or BUY 0.5 95000. Nothing was opened."* A money word typed
last is not read backwards: *"0.5 BUY"* says *"Money commands start with the word, like BUY 0.5.
Nothing was opened."* `FLAT` takes nothing after it. A typo or a prefix (`BYU 1`, `BU`, `SEL 2`,
`FLA`) never offers a money command.

After a BUY or SELL the dashboard says one sentence on the order channel: *"Buy 0.5 BTCUSDT at
market, filled in. Nothing was sent. Paper account."* (or *"at limit 95000"*; a live account ends
*"Live account, Submit reads it back first."*). A stop loss, take profit or reduce-only left on
the ticket is named. A venue that cannot trade says so and never claims the ticket was filled in.

**FLAT finds the position; it does not close it.** With none it says *"No open position in
BTCUSDT. Nothing to close."* With one it focuses the first cell of that row and says *"Long 0.5
BTCUSDT on Kraken. Tab reaches Close position. Nothing was sent."* With several it starts *"2
positions in BTCUSDT; the first is focused."*

**Why focus goes where it does.** The box acts on Enter's keydown, and a held Enter repeats. A
typed BUY or SELL therefore leaves focus on the size field, and FLAT leaves it on the position
row's first cell — never on Submit, Confirm, Close position or Close at limit. Holding Enter
after typing a money command cannot send, arm or close anything.

**Keys that are only keys.** The arrow keys, Home, End, Page Up and Page Down, Escape (close a
dialog or cancel a drawing) and the drawing-anchor nudges are still listed and still match.
Choosing one says which key it is — *"Move one bar back is a key, Left Arrow; it does nothing
from the Go bar."* — rather than pretending to run it.

**What it does not do yet.** Other venues are searched only if their symbol lists are already in
memory, which in this build they are not; a symbol not on the current venue or a watchlist says
so. `ALERT` opens the form rather than creating the alert. `SET speech rate` finds nothing: there
is no speech-rate control to go to.

---

## Analysis Tools

The chart is only the canvas. This chapter covers what you put on it to make sense of
the market: indicators that compute and sonify their own readings, drawing tools you
place by keyboard and then hear the cursor cross, the volume profile that maps where
trading actually concentrated, and the heatmap of orders waiting in the order book.

### An indicator primer

An indicator is arithmetic over the bars, drawn as one or more lines or markers. None of
them knows anything the candles do not; each one compresses the candles into a shape that is
easier to read for one particular question. Four families cover most of what you will add.

**Trend: where is price relative to its recent average?** A **moving average** is the mean
close over the last N bars, redrawn each bar, so it lags price and smooths it. A **simple
moving average (SMA)** weights every bar equally; an **exponential moving average (EMA)**
weights recent bars more, so it turns sooner. Price above a rising average is the textbook
uptrend; a fast average crossing a slow one is the textbook signal. **VWAP** is the average
price weighted by volume, the level the day's trading actually centred on. **ADX** measures
trend strength without direction: below 20 no trend, above 25 a strong one, above 50 a very
strong one, which is why its pane names those bands.

**Momentum: how fast, and is it stretching?** These are the oscillators, and they get their
own panes. **RSI** (relative strength index) compares recent gains to recent losses on a 0 to
100 scale: above 70 is called overbought, below 30 oversold, and 50 is neutral. Overbought does
not mean "sell"; it means the last fourteen bars were mostly up, and strong trends stay
overbought for weeks. **Stochastic** asks where the close sits inside the recent range, 0 to
100, with 80 and 20 as its lines. **DSS Bressert** (Walter Bressert's double smoothed
stochastic) asks the Stochastic's question, smooths the answer, then asks it again of the
smoothed line and smooths once more: the same 0 to 100 scale and 80, 50 and 20 lines, but far
calmer — it turns less often and later, and its turns usually mean it. It draws the **DSS** and a
**Trigger** (a 5-bar average of it, following a bar or two behind; the DSS crossing it is the usual
turn signal). Defaults are 13-bar ranges and 8-bar smoothing, MetaTrader's; TradingView's scripts
use 10 and 9 and NinjaTrader 10 and 3 — match the platform you are comparing against and the
lines agree. It sounds like the Stochastic: a clean tone that turns rough inside the zones, a
click at each level, and with narration on, *"DSS Bressert: crossed above overbought, 80."* on the
bar close. A strong trend pins it near 0 or 100 for a while; that is a trend, not a signal. The
first 31 bars are silent while it warms up. **MACD** is the gap between a fast and a slow EMA, drawn as
a line that swings about zero, a smoothed signal line, and a histogram of the difference
between them; a cross of zero is the two averages crossing each other. **Rate of change** is
simply the percent move over N bars.

**Volatility: how much does it move?** **ATR** (average true range) is the average size of a
bar in price units, and it is the number stops and targets should be measured in, because a
1% stop is tight on one instrument and enormous on another. **Bollinger Bands** draw a moving
average with a band two standard deviations either side; the bands pinch when the market is
quiet and open when it is not. **Keltner** and **Donchian** channels are the same idea built
on ATR and on recent highs and lows.

**Volume: who is participating?** The volume bars themselves. **OBV** and the **accumulation
distribution line** add volume up on up bars and down on down bars, so a rising line with a
flat price says buying is building. **MFI** is RSI weighted by volume. A **volume profile**
turns the question sideways: instead of volume per bar, volume per price level, so you can
hear which prices the market accepted (the point of control, where the most traded) and which
it passed through quickly.

**Multi-signal and structure.** **Cipher B** combines a wave oscillator and money flow into one
pane. The fast wave is a light-blue area with the
dark-blue slow wave in front of it, a yellow area called the **Wave Gap** (the fast wave minus the
slow) over both, the money flow as a green area
above zero and red below over that, and along the bottom a money-flow bar, green while money flows
in and dark red while it flows out; hiding Money Flow hides that bar too. The Wave Gap and Money
Flow are read, arrowed and heard as waves, pitched by their value on the pane's scale like the
blue waves, in the oscillator voice RSI has (a square tinge above zero, triangle warmth below), with a
click as they cross zero; Ctrl+Left/Right on either jumps between its zero crosses (the ±53 and ±60
lines are the waves' overbought and oversold, not theirs); Properties, Appearance, **Read as** makes either a histogram instead, pitched by its
side with a grit that grows with its size. Read as changes only what you hear and how it is
named and arrowed; the picture stays the same. Each form keeps its own saved sound: "Save as
Defaults" in the histogram form does not change the wave's sound. Small green and red
dots on the slow wave mark every cross. The big green **Buy dot** sits in the money-flow bar, on
every upward cross of the waves with the fast wave below Over Sold Level 1 (−60 by default); narration says "Buy dot, waves
crossed up from oversold". A big red **Sell dot** is its mirror: every downward cross with the fast wave
above Over Bought Level 1 (60 by default), at the top of the pane; narration says "Sell dot, waves crossed
down from overbought". It is **left out** until you include it
(Properties → Appearance → Parts). The money flow reads no volume: for each candle it takes the typical price (high, low and close
averaged), how far that sits from its average over the last five candles, and that distance against
its own average size over the same five; it averages this over the last 60 candles. A run of
candles that keep rising pushes it above zero whatever the market's price or volume.

A magenta "RSI" line and a green-or-red "Stochastic" line run 0 to 100 on their own scale. Despite
the names they are stochastics of the close, over 40 and 81 candles, smoothed over 2, drawn in
the top half of the pane; they are the last two stops when you arrow
through Cipher B's parts and start **muted**. Unmuted, they turn rough above 80 and below 20, click
as they cross those, say "overbought" or "oversold" when you land on them there, and with narration
on (N) their crossings are spoken — "Cipher B RSI: crossed above stoch overbought, 80" — their own
extremes, heard but not drawn. The levels are white lines: solid at ±60 (thicker)
and zero, dotted at ±53, and a dotted "100%" line along the top, which is silent. On a light theme
(Paper, High Contrast Light) the white lines are drawn grey, because white is too faint there; on
Steel Gray the waves are drawn solid rather than see-through, for the same reason. A colour you
choose yourself is drawn as you chose it. The waves are
clean inside ±53; past ±53 a soft noise texture comes in, and past ±60 the same noise grows louder.
No part of Cipher B has a texture in its normal range. Money Flow and the Wave Gap are spoken by their
signed number, "18.0" or "-12.4".

**Cipher B has six settings**, on Properties' General tab:
**Use Current Chart Resolution** (on) and **Different Timeframe** ("60"): turn the first off and
Cipher B is computed on the other timeframe, minutes (60, 240) or D, W, M; each value then shows on
the chart candle that finishes its period, the candles before it show the period before, and the
newest candle shows the period still forming. A timeframe no longer than the chart's gives the
chart's own values. **Over Bought Level 1** (60), **Trigger 1** (53), **Over Sold Level 1** (−60)
and **Trigger 2** (−53) are the four lines: change one and its line moves, and type a value for a
line on the Levels tab and its setting changes with it. Over Sold Level 1 is also the buy dot's
threshold, Over Bought Level 1 the Sell dot's, and the money-flow bar sits 40 to 50 below Trigger 2. The wave
and money-flow periods (9, 12, 3 and 60) are fixed. The spoken "overbought" and "oversold" on the waves still mean past ±53, wherever the
Triggers are.

**Market Structure** labels swing highs and lows as higher or lower than the last and
reports the trend state those labels imply. **Value Deviation** marks where price turned away
from value. All three are descriptive: they tell you where you are, not what to do. Cipher A,
Cipher SR and Cipher DBSI, which work on the price chart, are described under "Adding and tuning indicators" below.

**Cycle lows: Cipher C and Cycle Position.** Two indicators mark where the chart is in its daily,
weekly and yearly cycles, with the same marks: D, W and Y under the cycle lows, a check where each
was confirmed, a clock under the low being held, lettered translated tops, shaded timing windows and
a wave from low to low. **Cycle Position** is our copy of the cycle indicator Camel Finance uses:
it follows that indicator's own rules and its tuned ranges for sixteen assets, and is described in
detail under "Auto-narration and live announcements" below. **Cipher C** is the more complete one,
built on the same marks: one rule for every asset, so it works on a symbol nobody tuned, and timing
windows learned from the chart's own past cycles, so it says "day 24 of the daily cycle; the low had
come by now in 70% of 12 past cycles". Under the held low it says EARLY, DUE or LATE against that
window. It adds **Low is in** (the chance the held low will be confirmed, said as likely to fail,
low, medium, high or very high, with the facts it was read from; a diamond marks the first "very
high" on each daily and weekly low, and a paler blue diamond the first "high" on a weekly low, the word
to act on for the weekly: right about 82% of the time against 96% for "very high", but it comes for
nearly every weekly low and about three weeks sooner), the half-cycle low and how much
of the rise it gave back, a warning that a weekly low is likely next when a daily cycle fails, and
the next window's dates past the last bar. Four switches, all off, give it Cycle Position's
per-asset rules, its faster confirmation, its start dates and its yearly-low dates. **Cipher C
counts in time on every chart.** On a weekly chart there is no daily cycle: the wave, the pending,
cancelled and failed lows, the tops and the speech follow the weekly cycle, in weeks. On a 4-hour or
hourly chart the daily cycle is counted in days, six 4-hour bars to the day. (Cycle Position, like
the indicator it copies, counts each bar as a day off a daily chart.) Cycle Low Pending, Cancelled
and Failed belong to the chart's own cycle; the longer cycles have their own: **Weekly Low
Pending**, **Weekly Low Cancelled**, **Weekly Cycle Failed**, and the same three for the yearly
cycle. They are heard and said, not drawn ("Weekly cycle low pending: the low of 59,930, it would
end a 32.7 week cycle"). The check box **Only this chart's own cycle** (in its settings, off by default) leaves
the longer cycles out entirely: their lows, windows, events and readings, said and in the table.
Low is in is read on a daily chart; on a weekly chart for its own weekly lows and the yearly low; on
a 4-hour crypto chart for the weekly low only (the daily and yearly readings were less reliable there,
and other intraday charts were not tested). Off a daily chart it says the days to the confirmation
in days and the average in time: "the 10-week average", "the 40-hour average". The tops and the
half-cycle lows are read on a daily chart only. Neither indicator is an edge: both are maps of
cycle timing.

Two cautions travel with every indicator. First, **warm-up**: an indicator with a
fourteen-bar period has nothing to say for its first fourteen bars, and a screen built on a
long moving average needs enough history to produce a value at all. Second, **on a Heikin-Ashi chart
every indicator reads the Heikin-Ashi candles**, as on TradingView, while a strategy reads the
real bars unless it is set to read its signals on Heikin-Ashi; the section on Heikin-Ashi in the
chart-layout chapter explains what that means.

The glossary at the end of this manual defines each of these terms in a sentence.

### Adding and tuning indicators

Press Alt+A to open the Add Indicator dialog. The **Search** box comes first: type part of a
name or what it measures, such as RSI or cloud, and the list narrows as you type. Or pick a
**Category**. The categories are in alphabetical order after All categories, and include
Cross-Asset, Cycles, Derivatives, Multi-Signal, Oscillators, Overlays, Positioning, Profile,
Reference Level, Regime, Reversal, Sentiment, Trend, Volatility and Volume; My Data, On-Chain,
Order Flow, Pine Script and Custom appear when they apply to you. Arrow through the
**Indicator** list to the one you want, then press the **Add** button. The dialog says whether
the indicator joins the price pane or gets a pane of its own. A new indicator arrives with
audio properties already chosen for its type, so it is immediately playable; you can
refine them later. Its settings are under **Parameters**; settings the original indicator does not
have are in a collapsed **Advanced** group that says how many there are, as in Properties. Their
defaults behave as the original does.

**Drawing tools are not in this dialog, and never should have been.** Trend lines, Fibonacci
levels, the measure tool, the risk/reward tool and the rest are placed with **Alt+D** (Drawing
Tools) or with their own shortcut chords, because a drawing is a thing you position on the chart
rather than a calculation you switch on.

**TRIX** has Signal Periods (9 by default) and **ROC** and **ADL** have SMA Periods (14 by
default), for their signal or average line.

The list also holds indicators this chapter does not walk through: Connors RSI, DPO, EOM (Ease
of Movement), the ZLEMA, SMMA, KAMA and TMA moving averages, Hurst Exponent (is the market trending or
mean reverting), Regime Filter, Volatility Regime, Cipher S (colours each candle by its
sentiment phase), BTC Ratio (log) for comparing an asset with Bitcoin, and CoinMetrics
On-Chain. The Search box finds them, the dialog describes each one when you select it, and they
are explored with the same keys as every other indicator.

Once it is on the chart you reach it the same way you reach any series — Page Down from
the price pane, or Alt+PageDown to its pane — and explore its components with Up and
Down, as the previous chapter described. Two small touches help here. Pressing **0** on a
focused oscillator toggles the pane's declared neutral line (50 on RSI, zero on MACD),
which sounds as the reading crosses it and gives Ctrl+Left and Ctrl+Right a place to
stop; the soundscape section in Getting Oriented has the full rule. And when an
indicator has outlived its use, Delete removes the focused series after a spoken
confirmation, and Ctrl+Z brings it back — the candles themselves cannot be removed.

To change how an indicator calculates or sounds, focus it and press P (or Shift+F12)
for its properties dialog. It has five tabs, and two more when they apply: a Pine Script
indicator with inputs has **Inputs** first, and an indicator with settings the original does not
have ends with **Advanced**. The five are **General** for the calculation parameters
— periods, smoothing, thresholds; **Appearance** for colours and line styles, and each
component's **Background tint** — Off, This pane or Price chart — which shades the background
behind each bar by whether that component's value is at or above its midline (the hint under it
says where and at which value; it is for sighted viewers only, nothing is spoken or sounded, and it
works even when the line itself is hidden: Top/Bottom Detector tints the price chart red where
Distribution Confidence is 0.5 or more);
Appearance also holds **Parts**, an "Include" box for each part of an indicator with more than one — leave a part
out and it is gone from the chart: not drawn, heard, spoken or reached with the arrow keys, until you
include it again (at least one part has to stay in, and the last box will not untick);
**Levels** for every reference level, its value, colour, which crossings to report, and
a Remove button on the ones you added; **Sonification** for the sound patch each
component plays, with a bullish/bearish or above/below-midline pair where the component
has two sides, and the zone texture; and **Speech** for how the series reads. On the Speech
tab each part has a sentence with words in braces that are filled in as you listen: a line's
`{name}`, `{value}` (or `{value:price}` to read it as a price), `{trend}` and `{zone}`; a
marker's `{name}`, `{price}` and `{label}`, the number printed beside it. The 9-13 Sequential's
count is `Buy setup {label}.`, which says *"Buy setup 7."* Leave a marker's sentence empty and
it makes no speech. A "Save as
Defaults" option stores your preferences so the next indicator of that type starts
already configured the way you like, and "Reset to Defaults" restores the indicator's
own settings while leaving your levels alone. Tab and the arrow keys move through the dialog and
your screen reader reads every label and value; components are named there as speech names them
("Buy dot", "Wave Trend Fast").

**Positioning indicators — who actually holds what.** Two indicators read
official positioning data instead of price. **COT Positioning** (Positioning
category) speaks the weekly CFTC report — hedge-fund net position as a 26-week
z-score, with "crowded long" and "crowded short" bells at the ±1.5-sigma extremes —
and picks the right futures contract from whatever chart you are on (gold, silver,
copper, oil, gas, Bitcoin, Ether, the S&P, the Nasdaq, the euro, the dollar index).
Its detail facts tell you honestly where the signal has tested well (contrarian on
gold, a dip-buy gate on equity indices) and where it has not (CME crypto, FX). For
individual stocks, load the **FINRA** analytics provider and chart
`{TICKER}_SHORTVOL` — the share of each day's volume that was sold short, a daily
crowding gauge for any US equity. Both sources are free and need no key.

**Cipher A** (Multi-Signal, on the price chart) is Market Cipher A, rebuilt by
measuring real Market Cipher A charts. Its **ribbon** is eight moving averages of the close: EMA 5,
11, 15, 18, 21, 25, 29 and 33. Each line is blue while it is above the next longer one and grey once
it falls below; the longest, EMA 33, is blue while it is below EMA 29. A fully blue ribbon is an
uptrend in order, and grey spreading from the short lines is a trend turning. Landing on a line tells
you its value, its colour and why — "Blue, bullish: above EMA 11". The eight lines start **muted**;
press M on one to hear it. Only EMA 5 puts its value on the price axis; turn the others' labels on
in Properties → Appearance → Value label on the axis. Two light-blue fills shade the ribbon for
sighted viewers, one from EMA 5 to EMA 33 and a stronger one from EMA 5 to EMA 11; they make no
sound. The colours, line widths, fills and symbol sizes are the original's own settings.

Three more parts are there but **left out** until you include them (Properties → Appearance →
Parts): **Ribbon 9**, a yellow 21-bar simple average of the close (General → Ribbon 9 Length), and
**Pivot High** and **Pivot Low**, light-blue lines at the highest high and lowest low of the last
1 bar — the bar's own high and low — or more (General → Pivot Bars Back). On an intraday chart the
count is in trading days, not bars: at 1, every bar carries its day's high and low, at 2 also the
trading day before (Monday reaches back to Friday). On daily charts, and on hourly charts at 1 and 2,
this matches the original bar for bar, with one deliberate difference: on past days the original
puts the whole day's high on every bar of that day, even bars before the high was made, and ours
uses the high so far, as Cipher SR's range does. The two agree on each day's last bar and on the bar
being formed. Days are UTC dates; markets whose session crosses midnight UTC, and weekly charts,
have not been checked.
Every line and symbol can be left out the same way, and "Save as Defaults" keeps your choice for new
charts. Its **seven symbols** come first when you move through its parts, each
with its own sound. Each is **named for what it signals**, not its shape (the
shape is in brackets below, and it is what "describe looks" says). Landing on one says its name and
then what is behind it — for example "Trend Turned Up. Medium-term trend crossed up, with momentum and
the short-term trend already up." In those sentences the **short-term trend** is EMA 5 against EMA 11 (or EMA 25
for Early Turn Up), the **medium-term trend** is EMA 11 against EMA 33, and **momentum** is
Wave Trend against its slow wave. What makes each symbol:

- **Trend Turned Up** (green dot) — EMA 11 crosses above EMA 33 on a Bullish Conditions candle.
- **Early Turn Up** (blue triangle) — EMA 5 crosses above EMA 25 with Wave Trend above its slow wave
  and EMA 11 still below EMA 33.
- **Bullish Conditions** (faint yellow diamond) — Wave Trend is above its slow wave and EMA 5 leads the ribbon: bullish
  continuation. When the two waves are 1.25 or less apart it also needs Cipher B's money flow above 5
  (the money flow is computed whether or not Cipher B is on the chart). It repeats on candle after candle in a strong trend, so it is the quietest sound.
- **Short-Term Turn Down** (red X) — EMA 5 crosses below EMA 11.
- **Momentum Turned Down** (small faint red diamond) — Wave Trend crosses down; the same cross as
  Cipher B's small red dot.
- **Strongest Sell Warning** (large red diamond, the "blood diamond") — Momentum Turned Down and
  Short-Term Turn Down on the same candle. The Momentum Turned Down diamond is there too.
- **Oversold Trap Warning** (yellow X) — Momentum Turned Down deep in the oversold zone (slow wave at −40 or lower) with Cipher B's
  Stochastic line below 20 (price near the bottom of its last 81 candles): a bearish warning, not a buy.

The two red diamonds are the **same red**. Momentum Turned Down is drawn see-through (55%) and
smaller, so it is dimmer on the chart; with looks described it is said as a "faint red diamond", and
Strongest Sell Warning as a "red diamond". Any marker drawn under 60% opaque is said as "faint".
Zoomed out, the marks shrink so they don't bury the candles, but an indicator's dots, diamonds,
squares and crosses shrink together: Strongest Sell Warning stays half as large again as Momentum
Turned Down at every zoom.

How traders read them (their claims; this app has not tested any of them): Early Turn Up is the
earliest and least reliable sign of a turn up, Trend Turned Up a confirmation that comes later, and
Bullish Conditions in a run mark an uptrend. Momentum Turned Down in a cluster marks a downtrend, a
Short-Term Turn Down is watched in case it becomes a Strongest Sell Warning, and that is the strongest
exit warning but not a trade on its own. An Oversold Trap Warning is called a trap — bearish more often
than not — yet four or five in a row are read as selling running out, and one on a Trend Turned Up
candle overrides it.

With narration on, each symbol is announced by its name ("Trend Turned Up", "Oversold Trap
Warning"). A chart saved with the shape names opens with these; alerts and strategies built on a
symbol keep working. The ribbon is announced as **one band** when a candle closes: "Cipher A: Price entered the ribbon,
between 64,200.00 and 66,900.00", "Price left the ribbon above, at 66,900.00" (or below), and "Price
crossed above the ribbon" when one candle jumps it. Moving about inside it says nothing. The band is
the lines you can see — hide one and the band is the rest — and it speaks even though its lines are
muted, because their mute is for sound. To hear only the ribbon, press N on one of its lines; to
hear only a symbol, press N on that symbol. Any indicator that declares lines as a ribbon is
announced the same way.

**Cipher SR** (Overlays, on the price chart) is Market Cipher SR's levels, built for the hourly chart
and below. **Purple dots** (Resistance Zone) mark a resistance level: a high that the two bars before it
climbed to step by step and the two bars after it fell from step by step, taken only when that bar's
volume was above its 6-bar average, and drawn from the third bar after it (the first bar after the
second fall closed). This is Market Cipher SR's own rule, read from its plotted values. **Yellow dots** (Support
Zone) are the same for lows. Each level is held until a newer one replaces it — price closing
through it does not end it, you hear "Price crossed above Resistance Zone at …" — and when a new one
takes over you hear "New resistance at …, replacing …". Arrow onto a zone line to hear its price,
which side of it price is on, how long it has held and how often price has tested it: "97939.00,
price below, held 152 days, tested 2 times". **Range High, Range Low and Range Mid** are today's
range so far and **VWAP** today's volume-weighted average price, both on UTC days; all four are
drawn but silent by default, and empty on daily and longer charts, where they are left out of the
status line (landing on one with Ctrl+Up or Ctrl+Down still stops there and says "no data"). Its settings are VolumeMA (6)
and H/L Pivot Days Back (1); the Pivot Left Bars setting is gone, because the original's pivot has no
setting. Market Cipher SR draws today's whole range from the day's first bar, which it can only do
by knowing the rest of the day; ours draws the range so far, which is the same on today's bars.
Market Cipher SR works from 15-minute bars whatever the chart; ours uses the chart's own bars, so on
a daily chart a new level arrives about once every three to four weeks per side.

**Cipher DBSI** (Trend, on the price chart) is a fast bull and bear strength
score inspired by Market Cipher DBSI. Each candle gets two whole numbers: the bulls' score, printed
under the candle in green, and the bears' score, printed over it in red. Both run from −5 up; on
real charts they reach the low 20s when a WaveTrend turn keeps going for many candles. The higher number is the side in control, and on the newest candle that number
is printed in yellow. The score is whole points, as DBSI's is. Each side starts at −5 and gains 2 for
each of six fast checks: a 9-bar ALMA rising, a 40-bar and an 81-bar stochastic rising, WaveTrend
rising, Stoch RSI rising and Cipher B's money flow rising; and 1 when WaveTrend is pulling away from
its average (the bears' checks are the mirror image). The rest depends on where the WaveTrend wave is
for that side. After it turns toward the side, the side gets 1 point (7 for bulls if it turned from
deep oversold, 2 for bears from deep overbought), and while the wave keeps pulling away from its
average, 6 more for bulls (7 for bears) plus 1 for each candle since the turn, up to 10. Once that gap
narrows, the side keeps the turn's point and instead gains 1 for each candle the gap has widened in a
row, plus a few points that Stoch RSI turns on and off. Once the wave has turned back, a side can gain
a 4-point bonus that starts on a close in its favour while a short stochastic is low, and lasts while
each close stays beyond the close two candles back. On top of these, about forty small corrections
of 1 to 6 points apply on narrow kinds of candle, each one found where DBSI's own numbers disagreed.
DBSI's highest number on the charts checked is 27, and so is this one's. A 200-bar
trend line runs with it, green while the
close is above it and red below. Arrow onto Bulls to hear "Bulls. 15", onto Bears to hear "Bears. minus
5" (each score says only its own number); Alt+Shift+D includes both scores, the trend, who is in control and which side of the trend
line the close is on. With narration on (N) a bar close announces "Bulls take control at …" or "Bears
take control at …", "Bulls reached the long entry score at …" or the bears' short version, and price
crossing the trend line. The two scores start muted; the trend line and those announcements do not.

It is a reconstruction, not DBSI. Its rules were found on DBSI's own numbers, read from its labels:
thousands of hourly and daily candles on Bitcoin, Ethereum, gold, silver, oil, the Dow, the S&P 500 and
stocks, plus 1,505 read by eye off thirty-five charts. Every rule had to lose nothing on ten more charts it
was not found on (gold, Apple, the Dow, the S&P 500 and Ethereum daily; Bitcoin and Ethereum four-hour;
Bitstamp Bitcoin four-hour and hourly). On those it prints DBSI's exact number on all but 4 of 37,136
candles, and on charts never used to choose a rule on all but 11 of 33,108. Old stocks and commodities
with long runs of flat candles (high equal to low) miss more, about 1 candle in 16, because their
arithmetic is mostly rounding noise. Where the prices stood still recently (the RSI did not move for 12
candles in a row, any time in the last 41), each score keeps its number and adds "flat prices, may be 2 off",
and so does Alt+Shift+D. On such candles DBSI still prints numbers, and this one's were within 2 of them on
every one checked. On the charts read by eye, which carry some reading mistakes, it is
exact nearly 9 times in 10. It prints 17 or more on 46 of the 48 livestream candles where DBSI did, and 2
times where DBSI stayed lower. It is a very close stand-in, but it is still not DBSI, so do not treat one high reading as DBSI's rare signal. Settings: **Long entry score** and **Short entry score** (7), **Trend length** (200),
**Compute on Heikin-Ashi candles** (on, because DBSI is used on Heikin-Ashi charts; turn it off on a
regular-candle chart, where DBSI reads the chart's own candles; on a Heikin-Ashi chart it reads the
Heikin-Ashi candles either way, once) and **Label the newest N bars** (25,
as DBSI; 0 labels every candle). The numbers disappear when the candles are too narrow to fit them;
zoom in to bring them back.

Two whole-chart choices live on the toolbar beside the indicators: the **Chart type** list
(Alt+C), which includes Heikin-Ashi, and the **Price scale** list (Alt+L), with logarithmic,
percent and indexed to 100. Both are explained in the chart-layout chapter, including the
one thing to hold on to about Heikin-Ashi — every indicator then reads the Heikin-Ashi candles,
and every strategy the real ones unless you set it to read its signals on Heikin-Ashi (its
orders are on real prices either way).

**9-13 Sequential** (Reversal, on the price chart) counts a trend toward exhaustion, the point
where a move has gone on long enough that it often pauses or turns. It counts in two stages.

- **The setup counts to 9.** A *buy* setup is nine closes in a row, each lower than the close
  four bars earlier: a steady decline. It starts only after a *price flip*, a bar that closed
  above the close four bars before it, so a setup always begins at a change of direction. A bar
  that breaks the run ends the count. A *sell* setup is the mirror: nine higher closes after a
  flip down. A 9 is **perfected** when bar 8 or 9 reaches below the lows of bars 6 and 7 (above
  their highs, for a sell), a sign the last push was a real one.
- **The countdown counts to 13.** It starts on the setup's 9. A buy countdown counts every bar
  that closes at or below the low two bars earlier; these bars need not be in a row. The 13 must
  also reach the close of countdown bar 8; a bar that does not is *deferred* and the count waits.
  A countdown is cancelled if a setup the other way completes, or if price closes above the buy
  setup's highest high (below a sell setup's lowest low).
- **A new setup the same way is compared by size.** A setup's size is the distance from its
  highest high to its lowest low, counting a gap from the close before (the *true* high and low),
  and the bars a run goes on past 9 count toward it. If the new setup is at least as large as the
  one the countdown counts from, but less than 1.618 times as large, the countdown starts again
  from the new 9. If it is smaller, or 1.618 times as large or more, the countdown carries on.

Every count is a small numbered marker, and arrowing onto one says it: *"Buy setup 7."* The 9
and the 13 are larger markers with a bell of their own, so they sound unlike the counts before
them: *"Buy setup 9, perfected."*, *"Buy countdown 13."* With the 9 or the 13 focused,
Ctrl+Left and Ctrl+Right jump from one to the next. Two dashed lines, **Setup Resistance** and
**Setup Support**, mark the price that would cancel the countdown. Alt+Shift+D says what the
count is waiting for, for example *"Buy countdown 13 deferred"*; on a new 9 it says whether the
countdown started again or carried on, and how the two setups compare: *"Buy countdown kept, this
setup is smaller than the one it counts from."* Every count is known when its bar closes; nothing
is redrawn later. Charting programs differ on the size rule (some allow up to twice the size, some
cancel a setup that runs to 18 or 22 bars), so a 13 can land on a different bar from another
program's; this version has not been checked bar by bar against one.

### Market structure

**Market Structure** is the answer to "where am I?" before any indicator answers
"what should I do?". A new chart starts without it — candles, volume and price only —
and you add it from Alt+A like any other indicator. It
finds the swing highs and lows, labels each one against the one before it —
higher high, higher low, lower high, lower low — and reports the trend state
those labels imply.

A swing high is a bar whose high is the highest of the bars either side of it,
within the **Pivot span** (five bars each side by default), and a swing low is
the mirror. The **Minimum swing size (ATR)** setting suppresses pivots that are
too small to be structure rather than noise — a swing has to differ from the
previous one by at least one ATR by default.

The indicator marks a **red square** on each swing high and a **green square** on
each swing low — just clear of the wick, so the price they mark stays readable —
and rings a ping for each as you navigate over it, a low tone for lows and a
higher one for highs. Two further events get their own marks, both drawn as an
**X**: an **amber X** for a **Break of Structure**, when price closes beyond the
last swing in the direction the trend was already going, which is continuation;
and a larger **purple X** for a **Change of Character**, when it closes beyond
the last swing *against* the trend, which is the first mechanical evidence that
the trend may be over.

The shapes are deliberate. Market Structure owns the angular family — squares and
crosses — and Value Deviation below owns triangles, dots and diamonds, so that on
a chart carrying both you can never mistake a swing high for a resistance zone.
They shipped a week apart, were each checked alone, and for a while both drew red
down-triangles at the same size. Three more components are computed but left out by default —
Structure State, Last Swing High and Last Swing Low — and you can include any of
them under the indicator's Properties, Appearance, Parts.

**One thing to be clear about, because it is easy to misread.** A swing marker
is drawn ON the pivot bar, but a pivot cannot be *identified* until the span has
passed — five more bars have to fail to exceed it. So the mark appears in a place
you could not have traded: by the time it shows up, price has already moved five
bars away from it. A chart full of triangles sitting exactly on the lows is the
most seductive illusion in technical analysis. Testing this directly, filling at
the pivot price versus filling at the close of the bar where the pivot could
first be known, was the difference between an impossible return and one that did
not beat buy-and-hold. Use structure to understand where you are, not as an
entry trigger.

The indicator is descriptive by design and it says so in its own description.

### Supertrend, ZigZag, Williams Fractals and Pivot Points High/Low

Four standard price-action overlays, each under Overlays in Alt+A. They are not Market
Structure under other names, and the difference is worth knowing:

- **Market Structure** keeps only the swings that matter: a swing has to be an ATR away from
  the last one, and highs and lows alternate.
- **Williams Fractals** and **Pivot Points High/Low** mark *every* bar that stands above (or
  below) its neighbours, small or large, two highs in a row if the bars say so.
- **ZigZag** keeps only the moves bigger than a percentage.
- **Pivot Levels** (floor-trader pivots from the previous session) is a different thing again.

**Supertrend** (10-bar ATR, multiplier 3, as on TradingView) is one line that sits under price
in an uptrend (green, support) and over it in a downtrend (red, resistance). In an uptrend it
only rises, so it works as a trailing stop. A close through it flips it: a **green up-triangle**
under the bar where it turned up, a **red down-triangle** over the bar where it turned down,
each with its own tone. Arrowing over the line says *"Supertrend up, support 94210.00."*; the detail
adds how many bars it has held and how far the line is from the close. Supertrend is causal:
everything it shows was known at the close of that bar, so the strategy builder can use it.

**Williams Fractals** marks a high above the two highs on each side of it (an **orange dot** over
the bar) and a low below the two lows on each side (a **blue dot** under it). An earlier bar
with exactly the same high is looked past, Bill Williams' rule for flat tops. Change *Bars Each
Side* to widen it.

**Pivot Points High/Low** does the same with separate windows, 10 bars before and 10 after by
default, and is strict both ways: two equal highs side by side make neither a pivot. It draws
an **orange diamond** over a pivot high and a **blue diamond** under a pivot low, and says the
price: *"Pivot high 97400.00."*

**ZigZag** draws straight yellow lines from turn to turn, ignoring any move smaller than the
*Reversal Percent* (5% by default). A high becomes a turn when price then falls 5% from it, and
a low when price then rises 5% from it. Arrowing along the line says the leg you are on:
*"ZigZag falling leg, 110.00 to 99.00, down 10.0%."* The last leg says *"still moving, not confirmed"*,
because it keeps stretching until a 5% reversal ends it. Asking about a bar (the detail) says
only what was known there: *"ZigZag: falling since the confirmed high 110.00, down 8.2% to the
close."*

Dots, diamonds and triangles are shared with other indicators (Value Deviation, Cipher, Pulse);
these four tell themselves apart by colour, by what they say and by their tone.

**The same caution as Market Structure applies to the marks of the last three.** A fractal is
drawn on its own bar but is only known two bars later, a pivot ten bars later, and a ZigZag
turn only once price has moved the percentage away from it. The marks and the ZigZag line are
hindsight, so they are on the chart but not offered in the strategy builder. Each of the three
also has a *Last high* and *Last low* level, left out by default (include them under Properties,
Appearance, Parts). Those take the price only from the bar that confirmed it, so they are safe
to trade against: a close above the last fractal high is Williams' own breakout signal.

### Smart money concepts: fair value gaps, order blocks, liquidity, premium and discount

Four overlays for the ideas smart money concepts (SMC) traders talk about, each under Overlays in
Alt+A. They use the same swings as each other: a high above the 5 bars on each side (change *Swing
Bars Each Side* to widen it), known only 5 bars later.

**Fair Value Gaps** marks a three-candle gap: the third bar's low above the first bar's high (a
**gap up**) or its high below the first bar's low (a **gap down**). A gap smaller than a tenth of
the ATR is left out (*Minimum Gap (ATR)*). A **green square** under the third bar marks a new gap
up and a **red square** over it a gap down, each with its own tone. The newest open gap of each kind
is drawn as a shaded band from the bar that made it until a close goes back through it. Arrowing
over the band says *"Open gap up, 101.00 to 104.00."* The detail says whether a gap opened on that
bar and where the open gaps are, with how far each is from the close.

**Order Blocks** waits for a close above the last swing high, then marks the last down candle in
the 10 bars before it as a **bullish order block**, drawn from its low to its high until a close
goes under it. A close below the last swing low marks the last up candle as a **bearish** block.
Each swing breaks once. An **up-triangle** marks the bar that made a bullish block, a
**down-triangle** a bearish one: *"New bullish order block, top 102.00."*

**Liquidity: Equal Highs and Lows, Sweeps** draws **equal highs**: two swing highs within a tenth
of an ATR of each other (*Equal Within (ATR)*) with no bar above them in between. The line is at the higher of the two,
from the bar the second one is known until a bar trades above it. Equal lows mirror them. When a bar
trades through a swing high and **closes back under it**, that is a **sweep**, marked with a cross
over the bar: *"Swept the high 110.10, closed back below."* A bar that closes above the high it
took is a breakout and is not marked. Each level is taken once. One bar that takes two highs is one
sweep, at the higher.

**Premium and Discount** draws the dealing range from the last swing low to the last swing high,
with the **equilibrium** halfway. The top half is shaded red (**premium**) and the bottom half green
(**discount**). A **diamond** marks the bar the close moves into either half. Arrowing over the
middle line says *"Equilibrium 105.00, price in premium."*, and the detail says how far up the range
the close is and which way the last break of structure went: *"Premium and discount: moved into
discount, 20% of the way up; range 100.00 to 110.00, equilibrium 105.00."*

**What the lab found: no information in any of them.** Each idea was tested against a plan written
before any result (`docs/archive/SMC_PREREG.md`): Bitcoin and nine other coins on 4-hour and daily
bars, and 38 US stocks and ETFs on daily bars, 20 bars ahead (`docs/archive/SMC_FINDINGS.md`).
- **Gaps and order blocks** did no better as support than the same pullback to a level that was
  not a gap or a block.
- **"Gaps get filled"** is true, 76 to 83% of the time, but a level at the same depth under any bar
  fills about as often.
- **Equal highs** were taken no more often than any other swing high the same distance away.
- **Sweeps did not reverse in crypto. Price carried on the way it poked.** Shorting a swept high
  lost against random entries on both timeframes, and again in 2023 to 2025.
- **Discount was not better than premium.** In bullish crypto structure, premium did better.

Crypto trends. So the four stay on the chart, drawn and spoken, because traders talk about them,
but none of their parts is offered in the strategy builder, and the builder says why if a saved
strategy names one.

### Volume flow: cumulative volume delta, Klinger, price volume trend and relative volume at time

Four volume indicators, each under Volume in Alt+A, each in its own pane. They add to OBV, the
accumulation distribution line, Chaikin Money Flow, Force Index, MFI and VWMA, which were already
there.

**Where "buying" and "selling" come from.** The chart's candles say how much traded, not who was the
buyer. (The next section counts the real split from the exchange's trades, from when the chart
opens.) So these count a bar's volume as buying when its candle closed up and selling when it closed
down. A doji takes the side of its close against the last close. That is the rule the Volume pane
uses to draw, sound and say "up" or "down". TradingView's volume delta makes the same split on
smaller bars inside each one. On a 1-minute chart the two are close. On a daily chart, a whole day's
volume goes one way here. There is no **Net Volume** indicator for this reason: bar by bar, it would
be the Volume pane again.

**Cumulative Volume Delta** adds up buying minus selling from the start of each day, and starts
again from zero the next day. It is drawn as columns, green above zero and red below. *Anchor Period*
is Auto (the day on an intraday chart, the month on a daily one, the year on a weekly one), Day,
Week (from Monday), Month, Year or None (from the chart's first bar). A day the chart starts partway
through is left blank, because its total would be missing the hours before. Crossing zero plays the
level tone. Arrowing says *"Volume delta plus 1.2 million, buyers ahead."* The detail says since when,
and what this bar added: *"Volume delta plus 1.2 million since the day opened: buyers ahead. This bar
minus 300,000."*

**Klinger Oscillator** is TradingView's built-in: each bar's volume counted up when the typical price
(high, low and close averaged) rose and down when it fell, then a 34-bar EMA of that minus a 55-bar
one, with a 13-bar EMA as its signal line. Above zero, volume has been coming in on up bars. A **green
dot** marks the bar it crosses above its signal and a **red dot** the bar it crosses below, each with
its own tone. Crossing zero plays the level tone. Klinger's original also weights the volume by the
bar's range; the built-in most people see does not, so neither does this one.

**Price Volume Trend** is a running total like OBV, but each bar adds its volume times its percentage
change. A 1% rise adds a tenth of what a 10% rise does, where OBV adds all of the volume for either.
Like OBV, its level depends on where the chart starts, so the detail also says how much it rose or
fell over the last 20 bars: *"PVT plus 48,210, up 3,105 over the last 20 bars."* Like OBV, it does not
speak on its own.

**Relative Volume at Time** compares volume with the usual for the same time of day over the last 10
days. 2 means twice the usual for this time, and 0.5 half. Volume has a daily shape: the open and the
close are busy and the middle is quiet. Comparing with the bars just before would call every open
unusual. Comparing with other days at the same time does not. *Calculation Mode* Cumulative (the
default) compares the day so far, up to and including this bar, with the usual by this time. Regular
compares this bar alone with the same bar on other days. A day with no bar at that time is passed
over, not counted as zero. A dashed line marks 1, the usual, and crossing 2 plays a tone. On a daily or
longer chart there is no time of day, so it compares each bar with the average of the 10 bars before
it. The detail says which: *"Relative volume 1.57 times the usual volume by 10:00 over the last 10
days, counting today so far."*

All four (Cumulative Volume Delta, Klinger, Price Volume Trend and Relative Volume at Time) are
causal: each value uses only that bar and the bars before it. The strategy builder offers them like
any other indicator. The lab has not tested them.

### True buy and sell volume, from the exchange's trades

The indicators above guess the side from the candle. Two more count it. A crypto exchange publishes
every trade as it happens, with the side that took it: a **buy** is a buyer who paid the asking price,
a **sell** a seller who took the bid. Both are under Volume in Alt+A, each in its own pane.

**Buy and Sell Volume (trades)** splits each bar's volume into buying, drawn up from zero in green, and
selling, drawn down in red. The two add up to the bar's volume. Arrowing onto either says both:
*"Buy 12.4, sell 8.1: buyers took 60 percent."*

**Volume Delta (trades)** is buying minus selling, added up from the first bar counted. It is drawn as
columns, green above zero and red below, and crossing zero plays the level tone: *"Trade delta plus
4.3, buyers ahead."*

**There is no history.** The exchanges send trades from the moment you ask, not before. Counting starts
when the chart opens, and a bar is counted only if the terminal saw it from its first second. The bars
before that are blank, and so is the bar that was forming when the chart opened. On a 1-minute chart
the first count arrives a minute or two after you open it; on a 1-hour chart, after the next hour
starts. If the connection drops, the bar it dropped in is blank and the delta starts again from zero
after it. The detail on a blank bar says why: still connecting, counting since when, dropped, or that
the exchange does not send the side. Switching away and back keeps the count for the session (up to
three days, and until nothing has looked at that symbol for ten minutes).

Because there is no history, neither can be used in a strategy: a backtest would see nothing.

**Which exchanges.** MEXC, spot and futures; Bitstamp; Kraken, spot and futures; Coinbase; Gemini;
Hyperliquid; Binance, spot and futures. On MEXC futures the volume is in contracts, as the candles
count it. On Binance futures, buying and selling can add up to a little less than the bar's volume
(at most about half a percent of a minute, when checked): Binance's trade stream leaves out a few fills
its candles count. Stocks and forex feeds do not send the side of a trade, so these stay blank there
and say so.

### Momentum oscillators: Elder-Ray, Fisher, Coppock, KST, vigor, SMI Ergodic, awesome and accelerator

Eight oscillators, each under Oscillators in Alt+A, each in its own pane, each computed the way
TradingView's built-in is. Each has a dashed zero line, and crossing it plays the level tone. Each one
with a signal line marks the bar it crosses above with a **green dot** and a high tone, and the bar it
crosses below with a **red dot** and a low one. The detail says *"crossed above it this bar"* on that
bar. They join RSI, MACD, stochastics, CCI, Williams %R, the ultimate oscillator, STC, CMO and the
others already there.

**Elder-Ray and Bull Bear Power.** Bull power is the high minus a 13-bar EMA of the close, bear power
the low minus it, drawn as green and red columns. Bull power above zero says buyers pushed above the
average this bar; bear power below zero says sellers pushed under it. **Bull Bear Power**, TradingView's
own built-in, is the two added together, so it is the blue line in the same pane, not a separate
indicator. The detail says both, in price units: *"Bull power plus 120.50: the high 120.50 above the
13-bar EMA. Bear power minus 40.20: the low 40.20 below it. Bull bear power plus 80.30."*

**Fisher Transform** places the bar's midpoint in its range over the last 9 bars, smooths it, and
stretches it so the turns stand out. Its trigger is its own value one bar back. Past 1.5 either way is a
stretched move, and both 1.5 lines play a tone. The detail says *"stretched high"* or *"stretched
low"* there.

**Coppock Curve** is a 10-bar weighted average of the 14-bar and 11-bar rates of change added together.
It was made for monthly charts. Its classic signal is the curve **turning up while still below zero**,
which is marked with a green dot and a tone. A turn above zero is not marked.

**Know Sure Thing** adds four smoothed rates of change (10, 15, 20 and 30 bars), weighting the longer
ones more, with a 9-bar average as its signal. Above zero, momentum is up over all four spans together.

**Relative Vigor Index** (not the relative volatility index) asks how far candles closed from their opens
against how far they ranged, over 10 bars. Above zero, candles have been closing above their opens,
and the detail says so.

**SMI Ergodic** is TradingView's SMI Ergodic Indicator and SMI Ergodic Oscillator in one pane. The line
is the true strength index (the close's change, smoothed twice, over the size of the change, smoothed
the same way). It is between minus 1 and 1, which is the usual true strength index divided by 100. A
5-bar signal line, and the gap between the two as columns.

**Awesome Oscillator** is a 5-bar average of each bar's midpoint minus a 34-bar one, as columns in price
units. **Accelerator Oscillator** is the awesome oscillator minus its own 5-bar average, so it turns
first. TradingView colours each column by whether it rose from the one before. Here they are green
above zero and red below, and the speech says it: *"Awesome plus 1,204.50, falling."*

**Not added:** Woodies CCI is a 14-bar CCI and a 6-bar one with patterns read between them. Add CCI
twice, at 14 and 6, for the same lines.

All eight are causal. The strategy builder offers them like any other indicator. The lab has not tested
them.

### Trend overlays: regression channel, Chande Kroll Stop, McGinley, Envelopes, MA ribbon

Five overlays on the price, each under Overlays in Alt+A, each computed the way TradingView's
built-in is. A band's breakouts are marked: the bar the close goes out of the top gets a **green
triangle** below it and a high tone, and out of the bottom a **red triangle** above it and a low
tone. The detail says *"broke out of the top this bar"* or similar on that bar. They join Bollinger,
Keltner, Donchian, Supertrend, the parabolic SAR and Chandelier Exit, which were already there.

**Linear regression channel.** A straight line fitted to the last 100 closes by least squares, with
lines two standard deviations of the misses above and below it. TradingView draws one channel over
the last 100 bars. Here each bar has the channel as it stood on that bar, so arrowing back shows
what you would have seen then. The centre line is the least squares moving average, so for the LSMA
set the length you want (25 is common) and read the centre. The slope (price per bar) and the
fit's R (0 to 1, how straight the closes were) are lines you can turn on. The detail says it all:
*"Regression channel over 100 bars: centre 91,250.00, rising 12.40 a bar, fit R 0.92. Close 820.50
above the centre, 0.8 deviations. Upper 93,100.00, lower 89,400.00."*

**Chande Kroll Stop.** Two stops from the last 10 bars' extreme and the average true range. The long
stop is the highest high less one ATR, the short stop the lowest low plus one ATR, and each is then
taken at its own extreme over 9 bars so it moves in steps. The close falling through the long stop is
marked red; rising through the short stop, green.

**McGinley Dynamic.** A moving average that speeds up when price runs away from it and slows down when
it comes back, 14 bars. The close crossing it is marked. One difference from TradingView: after a fall
of about half in one bar, its formula overshoots and runs off to minus infinity. Here the line goes to
the close instead. On ordinary bars the two are the same.

**Envelopes.** A 20-bar average of the close with lines 10% above and below it. The average can be
simple, exponential, weighted, Hull, DEMA or TEMA. The detail says where the close is inside the band:
*"Close inside, 74 percent of the way up."*

**Moving average ribbon.** Four averages of the close, 20, 50, 100 and 200 bars, read as one. The
detail names them from the top down and says where the close is among them: *"Ribbon stacked up: from
the top 20, 50, 100, 200. Close between the 20 and the 50."* **Stacked up** means the shortest is on
top and each longer one below the last, an orderly uptrend; the bar it first gets there is marked
green, and the bar it first stacks down, red. Stacked is by length, not by slot, so it does not matter
which slot you put which length in. All four share one average type.

### Session levels: previous day, week and month; session high, low and opening range

Two indicators under Reference Level in Alt+A, beside Pivot Levels, both on the price. Every line in
them is a level: arrowing a candle near one says so by name, *"Near resistance at 91,400.00, previous
day high"*, the same way the pivots do.

**Previous Day, Week and Month Levels.** Yesterday's high, low and close, held flat all through today:
the lines a day trader marks every morning. Last week's and last month's are there too, turned off;
switch them on in the indicator's properties (P). Days are UTC, weeks run Monday to Sunday, months are
calendar months, the same as Pivot Levels, whose pivot point is made from exactly these three numbers.
The first close above yesterday's high each day gets a **green triangle** and a high tone, and the
first below yesterday's low a **red triangle** and a low tone. The detail says *"Previous day high
91,400.00, low 89,950.00, close 90,820.00. Close inside it, 580.00 under the high, 870.00 over the low.
Previous week high 93,200.00, low 88,100.00."*

**Session High, Low and Opening Range.** The session's high and low so far, and the high and low of its
first 30 minutes, the **opening range**, which appears once those minutes are over. The first close
above the range in a session is marked green, the first below it red. Session can be **UTC day**
(midnight to midnight UTC, for crypto) or **New York** (9:30 to 16:00 New York time, for US stocks; bars
outside those hours have no session lines). The range can be 1 to 600 minutes. A bar that opens inside
the range is part of it, so on an hourly chart a 30-minute range is the session's first bar.

**What is left out.** The first day, week, month or session on the chart began before the chart's
first bar, as far as the terminal can tell, so it draws nothing: a "previous day high" made from half
a day would be a wrong price, spoken as a level. Scroll back to load more and it fills in. The detail
says so: *"Previous day: needs a whole day of bars on the chart; scroll back to load one."*

**Day separators.** **Settings → Appearance → Draw day separators** (off by default) draws a dotted
vertical line where each new day starts, like TradingView's session breaks. It is drawn on charts whose
bars are shorter than a day, in every pane, under the candles. The day is the one the time axis and the
speech name: your own clock, or UTC if you set times to UTC. It is a drawing only. The date is already
spoken when the cursor crosses into a new day.

### Auto Fib and auto trend lines

Two indicators that draw from the swings what a chartist draws by hand. Every line in them is a level:
arrowing a candle near one says so by name, *"Near support at 88,950.00, Fib 61.8"* or *"Near
resistance at 92,100.00, trend line resistance"*.

**Auto Fib Retracement** (Alt+A, Reference Level) takes the last finished swing from the ZigZag's
turns, at the same 5 percent by default, and draws the Fibonacci levels on it: 0 at the swing's end,
100 at its start, and 23.6, 38.2, 50, 61.8 and 78.6 between. After a swing up, 38.2 is 38.2 percent of
the way back down. When a new turn is confirmed the levels are redrawn on the new swing, and that bar
gets a triangle and a tone (up for a swing that ended at a high, down for one that ended at a low). The
detail says *"Last swing up from 84,200.00 to 92,600.00, 7 bars since it ended. Close has retraced 52.4
percent, between 50 and 61.8."*

**Auto Trend Lines** (Alt+A, Overlays) draws a falling resistance line through the last two pivot
highs, when the second is lower than the first, and a rising support line through the last two pivot
lows, when the second is higher. A pivot is a high (or low) with 10 bars either side below (or above)
it; that is the setting. The first close through a line is marked green (above resistance) or red
(below support) with a tone, and the line stops there until the next pivot draws a new one. The detail
gives each line's slope, its two pivots, where it is now and where the close is against it.

**Why they start late.** Both are drawn only from the bar their swing or pivot became known: a ZigZag
turn is known once price has moved the full percent away from it, and a pivot 10 bars after it. Drawing
the lines back to the pivot itself would show, on the bars before, a level nobody could have seen then.
So on the chart a trend line begins 10 bars to the right of its second pivot, and the Fibs change a few
bars after the turn, not on it.

### Chart formations

**Chart formations** are the multi-bar shapes a sighted trader names in one glance — double
tops, head and shoulders, triangles, wedges, flags, ranges. Delivering that by ear is the
reason this terminal exists, so the terminal describes them; it never tells you what
they mean. Turn it on in **Settings → General → Describe chart patterns**. It is off by
default, because it is extra narration on an action you perform constantly. The separate
**Describe candle patterns** switch beside it covers the one-to-three-bar shapes and is
**on** by default — it rides on announcements you already asked for rather than adding an
occasion to speak. It governs the arrow keys as well: turning it off leaves the candle
reading as "Bullish" or "Bearish" and the prices.

Every candle pattern is said with its lean: "Tweezer top, bearish reversal", "Hammer, bullish
reversal", "Rising three methods, bullish continuation". A doji or a spinning top has no lean and
says none. This is the same on the arrow keys, Alt+Shift+D, the bar-close announcement and the
forming bar.

On history (the arrow keys and Alt+Shift+D), every bar of a multi-bar candle pattern says where
it sits in it: "bar 1 of 3, Three white soldiers, bullish reversal". Patterns sometimes share a
bar: one bar can end a three outside up and start a bearish harami. That bar says both, earliest
first: "Three outside up, bullish reversal, bar 3 of 3, also bar 1 of 2, Bearish harami, bearish
reversal". A pattern wholly inside a longer one (the harami inside a rising three methods) is not
said as a second pattern.

The definitions follow the textbooks (Nison, Bulkowski) and TA-Lib's measurements:

- **A reversal needs a trend to reverse.** A bullish reversal is named only after the closes fell
  over the 3 bars before it, a bearish one only after they rose. The same shape anywhere else is
  not named. Near the start of the data, where there are not 3 bars before it, no reversal is named.
- **Long and short are judged against the bars before**: a long body is at least the average body of
  the last 10 bars that moved, a short one is under it. "Equal" highs or lows, for tweezers, are within
  a twentieth of the bars' average range.
- **A bar that never moved** (its high is its low: no trades) says "No movement" and is in no pattern.
  On a quiet market this is common; on Bitstamp BTCUSDT 1h it was about a quarter of the bars.
- Three inside up and down are confirmed only when the third bar closes beyond the FIRST bar's open.

Twelve shapes are recognised: **double top** and **double bottom**, **head and shoulders**
and **inverse head and shoulders**, **ascending / descending / symmetrical triangle**,
**rising** and **falling wedge**, **bull** and **bear flag**, and the **range** (a flat
top against a flat bottom — the most common state a market is in).

#### The three things that can happen, and how you hear each one

Every formation has a **trigger level** — one price that decides its fate. On a double top
or a head and shoulders that price is the **neckline**; on a triangle or wedge it is the
boundary a break would cross first; on a flag it is the flag edge. A range is the one
exception and has two.

| What you hear | What it means |
| --- | --- |
| "**Possible** double top **forming**, neckline 42,100, measured target 39,400 if it breaks." | The shape is there, the neckline has not been touched through yet, and the outcome is still open. This is the only state you can act on in advance. |
| "Double top **confirmed** here: **downward breakout**, closed below the neckline at 42,100." | A bar closed through the trigger. The pattern did what it is defined to do. "Downward breakout" and "upward breakout" are Thomas Bulkowski's terms (*Encyclopedia of Chart Patterns*), and they are only ever said about a close that happened — never as a forecast for a shape still forming. |
| "Double top ends here **without confirming** — the neckline at 42,100 **held**." | The shape aged out. Price came to the line and the line won. |

The wording is deliberately literal. You will never hear the word "completed", because it
could not tell you whether the pattern worked or failed — it only ever meant "price closed
through a line". So the terminal says which side of which level, and leaves the meaning to
you.

#### Where you are in the shape

A formation is a stretch of chart, not a single bar, and the announcement tells you which
edge you just crossed:

- On its **first bar**: "**Start of** possible double top forming… Spans 22 bars." The
  outcome has not happened yet, and the neckline is the number to remember.
- On the bar where it **resolved**: "**End of** double top, downward breakout: price closed below the
  neckline…", or when reached going forward, "Double top **confirmed here**…" / "…**ends
  here** without confirming."
- Between those points: **silence.** It has already been described and nothing has changed.

**The edge word describes the bar, not the direction you came from.** A formation's first
bar says "Start of" whether you arrowed onto it going left or right, and its last bar says
"End of" either way. That is the only arrangement in which the readout is a reliable map:
if the word changed with your direction of travel, the same bar would describe itself
differently depending on how you got there, and you could not build a picture of the chart
by moving around in it.

Press **`,`** to jump to the next formation edge and **`Shift+,`** to the previous one — the
start of each shape and the bar its story ended. The two walk you through every formation on the
chart in the order they happened. They only work while formation description is on; with it off
they say so rather than moving you somewhere without explaining why. **`Ctrl+Alt+Shift+,`** turns
formation description on or off from the chart: *"Describe chart patterns on."*

Press **Alt+Shift+D** on any bar for the full list, including every overlapping formation
with its own levels. If nothing is live where you are standing, it tells you what finished
most recently and how — "No formation here. Most recent, 20 bars ago: double top: price
closed below the neckline at 42,100." That broken level is often still the most relevant
price on the screen.

#### Reading a break versus a hold — the part that is easy to get backwards

Take the double top, because it is the clearest case and the confusion is common.

A double top is two highs at roughly the same level with a trough between them. **The
neckline is that trough, and it is support.** So:

- **Price closes below the neckline.** The double top has *confirmed*. In the conventional
  reading this is the *bearish* case and the pattern working as advertised: the level that
  was holding price up gave way. The textbook entry is short on the break, or on a retest
  of the broken neckline from underneath; the measured target is the neckline minus the
  height from the twin tops down to it. **A break is the pattern succeeding, not failing** —
  the shape is a top, and tops are supposed to break downward.
- **Price comes to the neckline and holds.** The double top *failed to confirm*. Support was
  tested and it survived. Conventionally that is the bullish case, and the level that held
  is the reference an upside trade is built around.

Both are useful and they point opposite ways, which is exactly why the terminal reports
what price did rather than whether the pattern "worked". Every shape follows the same logic
once you know which side its trigger sits on, and the announcement always names the side:

| Formation | Trigger is | Confirmation is a close |
| --- | --- | --- |
| Double top, head and shoulders | the trough between the peaks (support) | **below** it |
| Double bottom, inverse head and shoulders | the peak between the lows (resistance) | **above** it |
| Ascending triangle, falling wedge, symmetrical triangle | the upper boundary | **above** it |
| Descending triangle, rising wedge | the lower boundary | **below** it |
| Bull flag | the flag's high | **above** it |
| Bear flag | the flag's low | **below** it |
| Range | both boundaries | **either** — whichever gives way first |

**Playing the second top.** There is a second, earlier trade hiding in the forming
announcement, and it is worth naming because it is the reason forming patterns are reported
at all. Once you hear "possible double top forming" you are being told that price has
returned to a level it was rejected from once already. Acting there — at the second top,
before the neckline is anywhere near — is the anticipation trade: a much better price, a
much tighter stop just above the twin highs, and a much lower chance of being right,
because most possible double tops never become double tops. Waiting for the neckline break
is the confirmation trade: worse price, wider stop, higher hit rate. The terminal gives you
both moments and takes no view on which one to take.

#### Ranges

A range is announced with **both** boundaries — "Possible range forming, top 110, bottom
100. Height 10." — and no target, because a range that has not broken has not chosen a
direction and projecting one would be inventing an opinion the shape does not hold.

When it goes, you hear which way: "Range, upward breakout here: closed above the top at 110, measured
target 120." Until then the two numbers are the whole content: the conventional readings —
buy the bottom, sell the top, or wait for the break — all need the same two prices, and the
terminal gives them to you without choosing between them.

If it expires still intact you hear "Range ends here still intact — price held between 100
and 110", which is a different statement from a failed pattern and is worded differently on
purpose.

#### Overlap: when several shapes fit at once

A stretch of chart can genuinely be an inverse head and shoulders *and* a double bottom
*and* an ascending triangle at the same time. Two experienced traders looking at it would
disagree about which it is, and the terminal is not going to pretend otherwise by silently
picking one.

What it does instead is **rank** them and describe the leader, then count the rest: "…**Plus
2 more formations here.**" The ranking is live formations before resolved ones, then the
largest structure first — the eighty-bar shape is what the chart is making, the twelve-bar
flag inside it is a detail of that shape. Size is the tie-break because it is the only one
available that is not a directional opinion; ranking by "which pattern is more reliable"
would be exactly the untested claim this terminal refuses to make.

**Alt+Shift+D** reads them all when you want the disagreement in full.

**A formation inside a larger one says so.** *"…Inside a larger double bottom that began
12 March."* The container's start date is given rather than just its name, because that is
what lets you go and find it — and it is the difference between a setup that stands on its
own and one that is a detail of a shape still in play. Where shapes nest three deep the
*immediate* parent comes first, with its date, and then the rest of the chain outward by name:
*"…Inside a larger range that began 1 January, inside a larger inverse head and shoulders."*

**And you can choose which one leads.** Press **`;`** to cycle through the overlapping
formations at the current bar, and **`Shift+;`** to cycle backwards (with only two, both keys
swap them). The one you pick stays chosen until you pick another, wherever you go on the
chart, and it is still chosen after you close and reopen the terminal. On every bar the chosen formation is on, it is
what you hear: a `,` or `Shift+,` stop, `Home`, `End`, `\` and an arrow step onto any formation's start or
end all read it. Any other formation starting or ending at that bar is then named — *"Also starts
here: possible falling wedge."*, *"Also ends here: double bottom."* — so a `,` or `Shift+,` stop inside your
choice says which formation it stopped for; the one it sits in is named as such, and anything else
there is counted ("Plus 2 more formations here"). Where it is not on the bar it is never mentioned: a stop names the formation that
starts there, else the one that ends there. An arrow step onto a start or end always says exactly
what `,` or `Shift+,` would say there; between them it is silent. `;` always moves off the formation you
just heard.
With formation visuals on, the chart fully labels the formation you are hearing, and the chosen
formation's line label starts "chosen:", so what is on screen matches what you hear. Without a choice, the default
order is still forming first, then largest, not newest. The default ranking exists
because size is the only ordering that is not a directional opinion — but your setup may
well be built on the small one, and the terminal has no business insisting otherwise.
Nothing is hidden either way.

The cycle covers **every** formation over the bar you are standing on, container and
contained alike — a range, the double bottom inside it, and the flag inside that are three
presses apart, and a fourth press wraps back to the first. Each announcement says which of
how many you are on ("2 of 3"), so you always know the size of the set you are walking. The first
press moves to the *second* formation, because the first is the one already being read, and the
announcement names the larger formation the one you picked sits inside. Only formations you can
reach with `;` at that bar are named as the larger one. A choice survives new bars arriving and older history loading.

**`,` and `Shift+,` always go to the next start or end of any formation**, whatever `;` chose.
Choosing only changes what is said.

**Landing inside nested formations names the nesting.** When `\` takes you into the chart, or a
jump lands inside formations rather than on an edge, the leading formation is described and
then how they nest, smallest first: *"Possible falling wedge inside possible double top."*
Formations starting or ending at that bar are named after it ("Also starts here: …"), and
"Plus N more formations here" then counts only the ones not already named. Lengths are in bars
("spans 76 bars": from the formation's first bar to its last), never in time.

#### What the terminal will not tell you, and why

You will never hear a formation called bullish or bearish, and you will never hear a
probability. The measured target is spoken because it is arithmetic on two numbers already
on your screen, and it is always phrased as the *measured* target, conditional on *if it
breaks* — that is the difference between reporting a convention and endorsing one.

That reticence is not caution for its own sake. Every price-derived pattern claim this
project has tested has come back null: a randomly-drawn horizontal line was respected 59%
of the time, real swing levels held 46.2% of the time against 46.7% for random lines, and
fib ratios did nothing across 355,000 tests. The shapes are real and worth hearing — they
are how you build a picture of the chart. Whether acting on them makes money is a separate
question, and one this project has repeatedly failed to answer in their favour. Use them to
understand where you are, and get your edge somewhere you have tested.

#### Seeing them, if that helps

**Settings → Appearance → Draw chart patterns.** Off by default. It shades each formation's span,
draws the trigger level solid, and draws the conventional measured target lighter and dashed. A
triangle or wedge is also drawn as its two sloping edges across the formation. Each line is labelled
with what it is — "rising wedge trigger 74,912.00, downward breakout" (while it is still forming,
"…confirms on a downward breakout"; if it expired, "…held"), "measured target 60,367.00" — and
it stops where it stopped mattering: the trigger at the bar that closed through it (or the bar the
formation expired), the target at the first bar that reached it. Only a formation still forming runs
to the right edge.

Where the formation starts and ends is marked by dotted upright lines. Each label sits on a solid
backing and goes wherever along its line, above or below, it covers the least of the candles; with
nothing in the way it stays just above the start of its line. The labels and lines are coloured from
your theme's accent, lightened (or darkened on a light theme) only as far as needed for the text to
reach 4.5:1 and every line 3:1 against the chart, on every theme including ones you build.

The audience is anyone who is not listening: a low-vision user, a sighted trading partner, a
screenshot in a bug report. If you are working by ear you already have everything the drawing shows,
in more detail.

The two levels are drawn with deliberately different weight, and the reason is the same reason the
wording is careful. Speech can hedge — *"measured target 39,400 **if it breaks**"* — but a bold line
at 39,400 simply says *target*. So the trigger is solid, because it is a real price where the
formation really does confirm; the measured target is lighter, thinner, dashed and labelled, because
it is a convention nobody here has tested — though never so faint that it cannot be seen. **The visual
weight is the disclaimer.**

At most three formations are drawn at once, for the same reason the spoken readout describes one and
counts the rest: five overlapping shapes hide the price they are describing.

#### Timeframes

Every tolerance in the detector is expressed in **ATR** — the instrument's own volatility —
rather than in percent or in dollars, so nothing needs recalibrating when you change
timeframe or switch from a $3 small cap to a $600 index fund. Measured across 1-hour,
4-hour, daily, 2-day and weekly bars on the same set of markets, the share of bars carrying
an announcement stays between **8.1% and 9.2%**, and the number of announcements per
formation stays between **1.69 and 1.71**. Those are the numbers you would want to be flat,
and they are. These figures were measured before range detection was added, which adds roughly 5 percent more
formations without moving the rate (source: `docs/CHART_PATTERN_NARRATION.md`, Timeframe stability).

The one thing that *is* counted in bars rather than time is how long a formation may run: a
shape must span at least 12 bars and at most 160. That is intentional — a "double top"
whose two highs are two years apart is not a double top, it is two highs — but it does mean
a formation is always sized relative to the chart you are on, never to the calendar. A
12-bar flag is an hour on a 5-minute chart and three months on a weekly one, and both are
flags.

Detection runs once when a chart loads and is then cached, so it costs nothing as you
navigate. On a 5,400-bar daily chart it takes about 20 milliseconds; on 328,000 intraday
bars, about two seconds.

#### Heikin-Ashi

**Formations are always read from standard candles, even while Heikin-Ashi is displayed** —
and the terminal tells you so when you switch HA on with formation description enabled.

The reason is the levels. A Heikin-Ashi close is an average of four prices, not a price
anything ever traded at, so a neckline measured from one cannot be put into an order. The
trigger and the measured target are exactly the numbers you might act on, so they are taken
from real prices. Heikin-Ashi also smooths away the wicks that define a double top's two
peaks, which means shapes that exist on an HA chart may not exist in the market and vice
versa.

The practical consequence: with HA on, your spoken open/high/low/close **are** Heikin-Ashi
values, but the formation levels beside them are not. Use HA to hear trend more clearly;
trust the formation levels as real prices.

The same applies to the body and wick percentages, from both the arrow keys and the detail
key: with HA on they describe the Heikin-Ashi candle you are looking at, not the raw bar
underneath it. That matters more than it sounds, because a trending HA series routinely
produces candles with **no shadow at all** on one side — the shaved look is the whole point
of the smoothing — where the underlying bar has one. If those two ever disagree for you,
the readout is wrong and worth reporting: they are meant to describe the same candle.

#### How many formations to expect

Roughly **5 formations per 100 bars**, and about **8–9% of bars** carry an announcement —
one every twelve bars or so. That holds steady across 1-hour, 4-hour, daily, 2-day and
weekly charts, because the detector measures everything in ATR.

That rate is an *output*, not a dial: it is what the detector happens to find, and nothing
you can set changes how the shapes are identified. It is measured after every change to the
feature, because both real defects found in it so far were properties of a rate rather than
of any single sentence — one version announced each formation on exactly one bar and never
again, and every unit test still passed.

**Nested formations are normal, not a fault.** A large inverse head and shoulders can
genuinely contain two ascending triangles, in the same way a paragraph contains sentences.
The larger shape is what the chart is making; the smaller ones are detail inside it. That is
why the readout ranks by size and describes the biggest live one first.

### Value zones

**Value Deviation** answers a different question:
not where the swings are, but where *value* is, and where price has historically
refused to go far from it.

It builds a rolling volume profile over the last N bars (the **Profile window**,
240 by default) and takes its point of control — the price where most volume
traded — as value. Then it measures how far each bar strayed from that value in
units of the value area's own width, and when price *reverses* at a distance, it
marks that bar. A reversal below value marks a support zone; a reversal above it
marks a resistance zone.

The mark's shape and colour carry how far from value the zone formed, across
five tiers per side:

| Distance from value | Support | Resistance |
| --- | --- | --- |
| Tiers 1–2, nearest value | pale green up-triangle | pale red down-triangle |
| Tier 3 | mid green dot | mid red dot |
| Tiers 4–5, furthest | bright green diamond | bright red diamond |

Each tier has its own pitch too, so the tier is audible as well as visible — the
support tiers descend in pitch as they deepen, the resistance tiers rise.

**Show tiers from** is the density control, and it defaults to 2. Tier 1 is a
reversal barely outside value — closer to noise than to a zone — and on a long
view it is the bulk of the marks; left in, it turns the price pane into a
continuous band of glyphs. Raise it to 3 or 4 on a weekly chart or a wide zoom to
leave only the deep stretches, or drop it to 1 to see everything the analyzer
found. It hides the *glyph* only: the Deviation Tier component and the spoken
detail still report every tier, so navigating to a bar still tells you it was a
tier 1, and nothing you could act on is hidden from speech.

**Require a momentum turn as well** is on by default: a zone is only marked when
the indicator's own internal WaveTrend oscillator is turning the same way, which
gives fewer and better-confirmed zones. Turn it off for more zones and more
noise. The indicator carries its own oscillator maths internally, so you do not
have to add Cipher B to the chart to get the benefit.

This one, too, is descriptive rather than a buy/sell signal. What it tells you is
"price came this far from value and turned here" — which is what makes a level a
level. Its own testing is worth stating plainly: the mean reversion it rests on
is real but small in equities at a roughly five-day horizon, and it did not
replicate as a tradable edge in crypto beyond Bitcoin. Read it as a map of where
zones formed, not as a promise about where price goes next.

The **Profile window** adapts down if the chart has not loaded enough history —
a window can never exceed a third of the loaded bars, because otherwise a fresh
200-bar chart would leave every component empty and read as broken. More loaded
history genuinely helps this indicator, so zoom out and let it fetch before
judging it.

The indicator also draws the **Value POC** as a step line (on by default) and the **Value Area
High** and **Value Area Low** lines (off by default). **Tiers per side** (5 by default, 2 to 6)
and **Outermost tier at** (2 value areas by default) set how finely the distance from value is
graded.

### The respect report

Every chart has more lines on it than matter. The respect report tells you which
ones this market actually reacts to — measured, not assumed.

Open it with **Alt+R**, or with the **Levels** button on the toolbar's first row.
It measures over the loaded history and presents two tabs: **Levels near price**
(support and resistance levels from the indicators you have on the chart, prior
period highs and lows, round numbers) and **Moving-average ranking** (a standard
set of periods — 10, 20, 21, 50, 89, 100, 200 — including higher-timeframe
projections).

Each row is a table row with proper headers: the line, its current price, its
hold rate, how many touches it has had, the median reaction size in ATR, how
often it held as support versus as resistance, when it was last touched, and how
far away it is now in ATR.

The definitions matter, and the dialog states them under the table:

- A **touch** is counted when the bar's *range* — wick included — reaches within
  a tolerance of the line, and only if enough bars have passed since the last
  counted touch that this is a separate event rather than the same one over
  again.
- It **held** if price then moved a minimum distance away within a set window
  *without closing* through the line by more than the break tolerance.
- Wicks through and straight back count as holds. That is a sweep — the level
  working, not failing. Measuring the reaction from the wick instead of the close
  would make a sweep and a genuine breakdown look identical, which was the first
  version's bug.

**Only lines with at least N touches** is ticked by default. Leave it ticked: a
line with two touches and a 100% hold rate is not a reliable line, it is two
coincidences, and rows below the threshold are marked "(thin sample)" when you
untick it. **Re-measure** recomputes after you have loaded more history or
changed indicators, and **Speak summary** reads the top of the ranking aloud.

### The asset dossier (Alt+I)

**`Alt+I`** — I for Instrument — opens a report on whatever is loaded on the active chart. There is
no symbol picker inside it, deliberately: a second selection would drift out of sync with the chart
you are reading, and "the dossier is describing a different asset than the chart" is a bug nobody
would catch by ear. Choose market, provider and symbol on the toolbar, load the chart, press Alt+I.

Everything is looked up live at the moment you open it. **The asset class comes from the market you
loaded from, not from the ticker** — "ETH" is a coin on Bitstamp and could be an equity ticker
elsewhere, and guessing from the symbol would produce a confident report about the wrong kind of
thing.

The tabs are **questions, not sources**. Tabs labelled "CoinGecko", "GitHub" and "SEC" would push
the synthesis back onto you — four tabs and four half-answers to hold in your head to decide one
thing. So you get:

| Crypto | Equities |
| --- | --- |
| Chart read · Identity · Supply and dilution · Development · Disclosure · Recent news · Checks | Chart read · Company · Financials · Filing activity · Recent filings · Recent news · Checks |

Every individual field still names its own source. The **chart read never needs a network** and is
always the first tab, so the dossier is useful even with every remote source down. **Recent
news** lists the newest wire stories for the symbol, up to 20; it needs your own Finnhub key in
API Keys (Alt+K), and without one the tab says so. The **Checks** tab appears only when there is
at least one check, and its label says how many are flagged, for example "Checks (2 of 11
flagged)".

#### When there is nothing to show

This is the case the feature exists to handle well, so every row carries one of four states and a
blank row is treated as a defect:

| State | Means |
| --- | --- |
| **Ok** | a real value |
| **No data** | the source answered and the answer is "none" — often the interesting one |
| **Not applicable** | meaningless for this asset class (R&D expense for a coin) |
| **Unavailable** | the source could not be reached, or is not configured |

*No data* and *unavailable* are never merged: the first is a finding, the second is a reason to
retry. For an unlisted token the dossier says so outright — *"No listing found. For a very new token
this is expected, and it means nothing here can be verified — treat every claim about it as
unchecked."* That is the most informative thing the screen can say about a brand-new token, and it
would be lost in a blank panel.

#### What makes it more than a price page

Price, market cap and rank **are** the front page, and repeating them adds nothing. Two things are
not on any price page:

**Is anyone still building it?** The dossier queries GitHub directly on the repositories a project
lists, and when everything listed looks stale it sweeps the owning organisation for its most
recently pushed work. This matters more than it sounds. Measured while building the feature:
CoinGecko reported **Kaspa at zero commits in four weeks**, because it tracks a repository that was
superseded — while the actual project repository had been pushed **that same day**. Reading the
aggregator alone shows one of the most active projects in the market as abandoned. When the fallback
sweep is used it is labelled as what it is: activity in the same organisation, not necessarily the
flagship.

**Does it disclose anything?** Website, whitepaper, public source, block explorer — present or
**MISSING**. The absence is the measurement. No whitepaper or no public source is the loudest cheap
signal there is.

Plus supply and dilution (FDV against market cap, circulating share of maximum, uncapped issuance)
and turnover, flagged at **both** ends — too little and you cannot exit, too much is a wash-trading
tell.

#### The checks are not a score

Eleven checks for crypto, each one comparison over a value already on the screen, each shown with
its own reasoning, and **never summed**. A single number would read as a rating.

**None of these thresholds has been tested against forward returns.** They are conventional red
flags and the dossier says so. Testing them properly needs point-in-time snapshots of a universe
that still contains the tokens that died, and today's listings by construction do not — which is why
this project records the crypto universe daily. The standing prediction, written down before any of
it was built: **this works as a veto, not as a timing signal.** It should avoid losses; it should not
pick winners.

#### Reading it by ear

The headline is a live region, so it is spoken when the dossier opens. **Speak summary** repeats it —
useful when the summary is long, or when you have arrowed away and want it again. Tab moves between
the tab strip and the panel; arrow keys move along the tabs. **Rebuild** looks everything up
again, for when a source was unavailable the first time.

#### Limits worth knowing

- **CoinGecko rate-limits** the free tier. The dossier makes one coin call plus up to four GitHub
  calls per open.
- **GitHub allows 60 unauthenticated requests an hour.** The organisation sweep only fires when the
  listed repositories look stale, to conserve that budget.
- **SEC EDGAR covers US filers only.** ETFs, index vehicles and non-US listings are not filers, and
  the dossier says so rather than showing an error.

### Quick trade from the chart

You can size and place a trade without leaving the chart or opening the trading dashboard.

| Key | Action |
| --- | --- |
| `Ctrl+Alt+Shift+1` | Arm 0.5% risk |
| `Ctrl+Alt+Shift+2` | Arm 1% risk |
| `Ctrl+Alt+Shift+3` | Arm 2% risk |
| `Ctrl+Alt+Shift+X` | Make the bar under the cursor your stop |
| `Shift+Enter` | Place a limit at the bar under the cursor |
| `Ctrl+Enter` | Place at market |
| `Ctrl+Alt+Shift+Q` | Say what is armed right now |
| `Ctrl+Alt+Shift+0`, or `Escape` | Cancel |

#### What the percentage means, and why the stop comes first

The percentage can mean one of two things, and Settings → General → **"Quick trade: the
risk percentage means"** chooses which.

- **The position's value** (the default). 1% of a 100,000 account is a 1,000 position,
  whatever the stop. This is how an exchange ticket behaves; the stop is purely protective,
  and what you stand to lose depends on where you put it.
- **What I lose if the stop is hit.** The "1% rule": 1,000 is the cash you are willing to
  lose, and the quantity is that budget divided by the distance to the stop. Entry 43,700
  with a stop at 42,100 is 1,600 of risk per unit, so 1,000 buys 0.625 BTC. A tight stop
  makes this a large position, which is the half that surprises people.

Either way the terminal will not place until you have set a stop, because without one the
size is either a guess or a number you cannot check by ear. Arming speaks the budget and
asks for the stop:

> *"Armed 1 percent, $1,000.00 at risk. Move to the bar for your stop and press control alt
> shift X. Escape cancels."*

and setting the stop speaks the whole calculation, naming both the number you chose and the
one that follows from it:

> *"Long 0.625 BTC, entry 43,700, stop 42,100. Position value 27,312.50. If the stop is hit
> you lose 1,000.00. Shift enter for a limit at the cursor, control enter for market. Escape
> cancels."*

That sum is what a sighted trader does in a position-size calculator before every trade. Not
having to leave the chart to do it is the point of the feature. Quantities always carry the
instrument's own unit — "0.625 BTC", never "0.625 units". If the position would cost more
than the cash in the account you hear a caution, not a refusal, because margin accounts hold
positions larger than their cash.

#### The rest of the behaviour

**Direction is inferred, never asked.** A stop below the current price can only be protecting
a long; above it, a short. There is exactly one right answer, so the terminal does not ask.

**You are told you are armed on every bar you move to** — *"Armed 1 percent, stop needed."*
then *"Armed 1 percent, ready."* It is short because you hear it constantly, and
unconditional because forgetting you are armed and then pressing Enter for some other reason
is the one way this feature could cost you money. Placing says only *"Market buy sent."*; the
fill that follows is the sentence that matters, and it is never talked over.

**The stop goes on the bar's low for a long and its high for a short**, and `Shift+Enter`
prices the limit at the close of the bar under the cursor.

**`Escape` always cancels**, and it reaches an armed trade before it reaches a half-placed
drawing — the armed trade is the one with consequences.

**The stop is always sent with the entry.** Your size was derived from the stop distance, so
an entry placed without it would have a quantity justified by protection that does not exist.
On brokers with native bracket support (Alpaca) all three legs go as one order; on the others
the terminal verifies afterwards that something protective actually reached the exchange, and
says so loudly if not. On a venue that cannot attach a stop to an entry at all (Bitstamp,
Coinbase, Gemini, Kraken Futures, MEXC spot) a quick trade is refused before anything is sent,
and you hear why.

**An armed trade belongs to the chart you armed it on.** Its size, stop and entry all came
from that chart's bars, so it places only from that tab, and only to that venue. On any other
tab, `Ctrl+Enter`, `Shift+Enter` and `Ctrl+Alt+Shift+X` say *"This trade was armed on Kraken
BTCUSDT 1h, not this chart. Go back to that tab to place it, or press Escape to cancel."* The
same symbol on another timeframe counts as another chart. The trade stays armed for when you go
back, and `Escape` cancels it from any tab.

**Limits and markets price differently.** `Ctrl+Enter` uses the live price. `Shift+Enter`
uses the bar under your cursor — and re-derives the size from there, because if you have
moved a long way since setting the stop, the stop distance has changed and so has the correct
quantity.

### Drawing tools

Drawing tools place reference lines and shapes that then become audible as you
navigate — the cursor will announce when it crosses a trendline you have set. Every
tool uses **sequential anchoring**, which is what makes them fully keyboard-
accessible: you do not hold and drag. Move the cursor to the bar of the first point
and choose the tool — from **Drawing Tools** (`Alt+D`, every tool in five groups:
Lines, Fibonacci, Patterns, Pitchfork and Gann, Measure and mark) or by its own
shortcut — and that places the first point. Move to each next point and press
`Enter`; pressing the tool's shortcut again does the same. Escape cancels a drawing
in progress. `Enter` places a point only while the chart has focus; on a button or in
a form it does what it always did.

Take a trendline (Alt+Shift+T) as the model. Arrow to the first point and press
Alt+Shift+T — speech confirms the first point with its price and time and names the
next point to go to. Arrow to the second point, press `Enter`, and the line completes:
"Trend line placed, second point at {price}, from {price}." The line goes on to the
right past the second point, like TradingView's ray; in **Properties** (`P`), "Extend
left, before the first point" makes it TradingView's extended line, and clearing
"Extend right, past the second point" stops it at the second point. Three-point
tools — Fibonacci extension, Andrews' pitchfork, Risk/Reward — simply take a third
point, and the pattern tools take four to six.

**Every tool names its own points rather than numbering them**, because the number
is the one thing that cannot help you decide where to put it. The risk/reward tool
(Alt+Shift+P) asks for the **entry**, then the **stop loss**, then the **take
profit**; the measure tool (Alt+Shift+M) asks for the start and the end of the move.
Tools that work something out say it on completion: the measure tool adds its
distance, percentage and bar count, and the risk/reward tool its ratio — *"Risk to
reward, 1 to 3.00."*

Two chords are easy to confuse and are worth learning apart: **Alt+Shift+R is the
rectangle**, **Alt+Shift+P is risk/reward**, and **Alt+Shift+M is the measure tool**,
which takes two points and not three. Single-anchor tools — a horizontal price
line, a vertical time marker, a text label, an anchored VWAP — finish on the first
press, placing immediately at the cursor.

#### Fibonacci retracement and extension

Fibs are measured the way TradingView and the tutorials measure them. A
**fib retracement** (Alt+Shift+F) takes the swing's **start** and then its **end**: for a
pullback in an uptrend, the swing low and then the swing high. **0% is at the swing
end and 100% at the start**, so the 61.8% line is where a pullback that gives back
61.8% of the swing stops. The default levels are 0, 23.6, 38.2, 50, 61.8, 78.6, 100,
161.8, 261.8, 361.8 and 423.6 percent; Properties has a **Levels** box to set your own.
When the second point is placed you hear the 38.2, 50 and 61.8% prices and how far
price has pulled back since the swing end.

A **fib extension** (Alt+Shift+E), TradingView's trend-based extension, takes the swing start, the swing end, and
then the **pullback**: after a swing up, the lowest low before price goes above the
swing's high again — often near the 38.2 to 61.8% retracement, or a retest of earlier
support. You do not have to hunt for it. After the second point the pullback is found
and said — *"The pullback low is 61,240, Oct 14, 6 bars right of the swing end, a
52.3% retracement."* — so you can arrow that many bars right and press `Enter`. If
price has not yet gone back past the swing end, it says so, because the pullback may
still deepen. The extension's 100% line is one whole swing from that third point.

With **Snap swing points to the wick** on (Settings, F12, General — on by default), a
fib, pitchfork or pattern point placed on a bar goes on that bar's low or high,
whichever the swing needs, instead of its close: the first two points decide which is
the low, and they alternate from there. When a point moves you hear "moved to".

**Fib time zones** take a start and one unit of bars and draw lines 1, 2, 3, 5, 8,
13… units on; the **angle fib** draws fan lines at the fib fractions of a slope.

#### Pattern tools

Five tools in the Patterns group say what the swing points you place make. Place each
point in order, left to right; when the last is placed you hear the reading:

- **ABCD** — four points; whether C and D fit an ABCD and whether AB equals CD.
- **XABCD** — five points; the harmonic it fits (Gartley, Bat, Alternate Bat,
  Butterfly, Crab, Deep Crab or Cypher), or the nearest and by how much it misses.
- **Head and shoulders** — shoulder, neckline, head, neckline, shoulder; the neckline
  break and the target.
- **Triangle** — two highs and two lows, alternating; the triangle or wedge they make
  and where its sides meet.
- **Elliott impulse** — the start and the ends of waves 1 to 5; which of the three
  impulse rules hold.

These read the points you placed; they do not search the chart for patterns.

#### Crossing a drawn line, and alerts on it

Every drawn line is crossed like an indicator line: fib levels, channels, pitchfork
lines, risk/reward lines, anchored VWAP, a head and shoulders neckline, a triangle's
sides and trend lines chirp as the cursor crosses them, and with a drawing focused
`Ctrl+Left` and `Ctrl+Right` jump between the bars where price crossed one —
*"Price crosses below 61.8% level at 138.2."* A fib, a risk/reward and a pattern are
crossed only after their last point.

An alert can be set on a fib level, a horizontal line or a risk/reward line: in the
Alerts dialog choose **A line on the chart** and the drawn levels are listed with their
prices. The alert is a plain price alert at that price — which is what lets the
browser-closed monitor watch it — so if you move the drawing afterwards, the alert
stays where it was, and the confirmation says so. Sloped lines (a trend line, a
channel) are not offered.

#### With a mouse

A click lands on the bar drawn under the pointer, all the way to the chart's edges, and
a drawing's handle is picked up where it is drawn, including a point placed in the
empty space to the right of the last bar. A click that cannot do anything says why
instead of doing nothing: *"No bars loaded yet."*, a point before the first bar or
past the room to its right (*"a point can go up to 20 bars after the last bar"*), and
*"No bar there to measure to."* for a Shift+click measure on an empty slot.

On a **touchscreen with no keyboard**, arm the tool from the chart menu's Drawing
Tools, then use the touch toolbar's **Place drawing point** button in place of
`Enter`: move the cursor with the bar buttons (or tap a bar) and press Place drawing
point once per anchor, so a trend line, channel, or any multi-anchor tool completes
entirely by touch.

> The drawing chords are `Alt+Shift+<letter>` on every head — desktop app and
> browser, and the F1 help always shows the bindings live on your host.

The shortcuts cover Trendline (T), Horizontal and Vertical lines (H, V), Channel (C),
Fibonacci retracement and extension (F, E), Text label (L), Rectangle (R), Measure
(M), Andrews' pitchfork (A), Gann fan and box (G, B), Angle (J), Risk/Reward (P), and
anchored VWAP (W); the pattern tools and fib time zones are in Drawing Tools (Alt+D).
An anchored VWAP behaves like a moving-average overlay you can focus and whose
crossings you can jump between. To review or delete what you have placed, use the
Object Tree or `Page Up`/`Page Down` and `Delete`.

#### Arrowing along a drawing

Focus a drawing with `Page Up` or `Page Down` and the bars read differently from an
indicator's. The switch names it once — *"Trend line 2."* — and each bar then says the
drawing's value first, where you are on it second, and which side of it price is on third,
with the middle and last parts left out whenever there is nothing to say: *"150.50, price
below."* between the anchors, *"170.50, at end anchor, price above."* on an anchor, *"199.50,
past end, price above."* where the line is projected beyond the point you drew it to, and
*"price crossed above"* on the bar where the close changed sides. Where the drawing has no
value at all, the position leads with a bar count — *"Before start, 20 bars."* — because
arrow keys move bars and a count tells you how far to press. A drawing with several parts (a
Fibonacci retracement's levels, a rectangle's top and bottom) announces which one it is
reading — *"Fibonacci retracement 1."*, how many parts it has, and *"reading 61.8%."* — and `Ctrl+Up` and
`Ctrl+Down` name each level once as you move between them; the bars themselves stay
value-first. *"Not yet calculated."* means the drawing genuinely has no number at a bar it
should — that is a fault worth reporting, not a place you are standing.

#### Moving an anchor afterwards, from the keyboard

A placed anchor can be moved from the keyboard, the equivalent of dragging its handle ("a little
to the right"). Typing an exact price and date into Properties also works. Focus the drawing with `Page Up` or
`Page Down` — or pick it in the Object Tree — and:

- `Shift+Left` and `Shift+Right` move the selected anchor one **bar** earlier or
  later. A bar, not a day: on a daily chart Friday's next bar is Monday, and a halt is
  stepped over the same way. Past the last bar the anchor projects into the chart's right
  margin, and the readback says so: "June 30, 3 bars past the last bar."
- `Shift+Up` and `Shift+Down` move its price by one percent of the price range you
  can currently see, so the step follows your zoom the way a drag would, and never by less
  than the last decimal the price is spoken with.
- `Ctrl+Alt+Shift+G` selects the next anchor. On a drawing you have just focused, the first
  press only tells you which anchor is selected; the next moves on, and it wraps.
- `Ctrl+Alt+Shift+B` snaps the selected anchor's price onto its bar's high, low, open or
  close — the nearest first, then the others in that order on repeated presses. It is the
  quick way to put a trend line's end exactly on a wick.
- `Shift+F1`, the context summary, names the selected anchor without moving it.

Hold a key and you hear a short tick while the anchor moves; one sentence follows when you
stop — *"End: 105.20 at June 15, 2026, 09:30. Trend line 2, anchor 2 of 2."* — the value
first, then which drawing and which anchor of how many, every time, because there is no
status bar to glance at. A key that cannot act plays the boundary sound and says why once:
the anchor is already at the first bar, a Fibonacci level has no date to move, no drawing
is focused — or the chord was pressed where it cannot reach the chart: *"The chart does not
have focus. Control Alt Shift C returns to the chart."* with focus on a toolbar button, and
*"Not while Properties is open. Escape closes it."* under a dialog. The Object Tree is the
exception, on purpose: it is where you pick a drawing, so the nudge works while the tree is
open and you can move what you just selected without closing it first. A whole run of nudges
is one `Ctrl+Z`. The same six actions are in the
drawing's context menu (`Shift+F10`) for voice control, switch access and single-pointer
use, and the menu stays open so "move later" can be activated several times.

Two platform notes. On Windows with more than one keyboard layout, `Alt+Shift` pressed and
released on its own switches layout, so hold `Alt+Shift` and then press the arrow. On a Mac
with VoiceOver's modifier set to Control+Option, every `Ctrl+Alt+Shift` chord in this
application is a VoiceOver chord: set the modifier to Caps Lock in VoiceOver Utility, or
pass a single key through with VO+Tab.

#### Taking a drawing back

`Ctrl+Z` undoes the last chart edit and `Ctrl+Y` redoes it, and both tell you *what*
they just did rather than only that they did something — *"Undone: trendline moved."*,
*"Nothing to undo."* The stack holds the last fifty edits, which is deep enough that
"undo until it sounds right" works. It covers the two things that are genuinely painful
to reconstruct by hand: edits to a drawing, and deleting a series with `Delete`. It is
not a general application-wide undo — it will not take back an order, an alert, or a
settings change, and nothing that leaves the chart is on it.

#### The context menu, from the keyboard

The Applications / Context Menu key, or `Shift+F10` if your keyboard has no such key,
opens the same right-click menu a mouse user gets. What you get depends on what is
focused: a focused drawing gets the drawing's own menu (Delete, Duplicate,
Properties, then the six anchor actions: move one bar earlier, one bar later, price up, price
down, select the next anchor, and snap the anchor to the bar's high, low, open or close), and
anything else gets the chart-level menu, the one right-clicking empty chart space
opens. It is exact keyboard parity with right-click, so nothing in this application
is mouse-only. When a menu opens you hear its name, "Chart actions menu opened" or "Drawing
actions menu opened", and "Chart actions menu closed" or "Drawing actions menu closed" when it
closes.

**What "here" means.** With a mouse, "here" is the bar you clicked and the value under
the pointer in the pane you clicked — an oscillator pane uses its own 0–100 scale, not
the price scale. From the keyboard, "here" is the bar under the cursor, and the value is
the focused series' reading on that bar in its own pane; with no series focused, or with
the price series focused, it is the bar's close. Every item that says "here" or shows a
price uses that one answer.

The chart-level menu carries, in order:

- **Play from here** and **Jump to latest**.
- **Add label here...** — places a text label at here's bar, price and pane, then opens
  the same text dialog as `Alt+Shift+L` (`Alt plus Shift plus L`).
- **Draw a horizontal line here** (`Alt plus Shift plus H`) — at here's price in here's
  pane.
- **Add alert at {price}...** — opens the Alerts dialog with a price alert at that value.
  On an indicator pane it targets the clicked or focused series at that value. When no
  indicator there can carry the alert, the item says "Alerts at a value work on the price
  pane only."
- **Buy limit at {price}...** and **Sell limit at {price}...** — open the Trading
  Dashboard with a Limit ticket, the side and the price already filled in. They never
  place an order: review and Confirm stay in the dashboard. They are unavailable with a
  reason when trading is off in this build, the market is analytics-only, the chart is
  not on the price pane, or the provider cannot execute orders.
- **Copy price** — the here value, formatted as the chart speaks it. **Copy this bar** —
  one line with the chart's own date/time stamp, then Open, High, Low, Close and Volume.
  Both say "Copied." or "Could not copy: the browser refused."
- **Start bar replay here** (or **Stop bar replay**) — moves the cursor to here's bar,
  then runs the same replay toggle as `Ctrl+Alt+Shift+P`.
- **Add indicator...** (`Alt plus A`), **Object tree...** (`Alt plus O`), and
  **Remove all drawings...**. Remove all asks first, in place: "Remove all N drawings from
  this chart?" Choose Confirm or Cancel. A cancel removes nothing. Confirmed removals are
  one `Ctrl+Z` entry, not one per drawing.
- The crosshair, magnet snap and hover sound toggles, then the list of every series by
  name. Choosing a series opens its own actions: Focus, Mute/Unmute, Hide/Show,
  Properties, Add alert on this line, Copy value, Move to a new pane, Move to the price
  pane, and Remove. Back returns to the chart list.
- **Add alert on this line...** preselects that series, its focused component and the
  value at here's bar. **Copy value** copies that reading. **Move to a new pane** gives
  the series a fresh pane; **Move to the price pane** returns it to Main. Drawings cannot
  be moved between panes, and a provider-fixed series (candles, price, volume) says so.
  A moved series keeps that pane across a workspace reload.

Every unavailable item stays in the menu and explains why, rather than disappearing.
Arrow Up/Down move through the items, Home and End jump to the ends, and Tab closes the
menu.

Only text labels and horizontal lines can be placed outside the price pane. Every other
drawing tool remains price-pane only.

### Naming your drawings

A drawing's name is what you hear when you move to it and what the object tree lists. By default that is "Trendline 3", which tells you nothing. Open
**Properties** (`P`) on a drawing and set **Name** to why you drew it — "Weekly resistance
from the January high" — and that is what is announced from then on. Clearing the field
restores the automatic name.

For a keyboard user moving between a dozen drawings by ear, this is the difference between a
list and an inventory.

### The volume profile

A volume profile is a different kind of view: instead of volume across time, it shows
volume across **price** — a horizontal histogram revealing which price levels saw the
most trading. When your focus is on a volume-profile series the Up and Down arrows
change meaning: rather than stepping through components they move between price bins,
Up to the next higher level and Down to the next lower, each announced with its price
and the volume there. Left and Right still move the cursor through time as usual.

Each bin is a plain tone whose **pitch says which part of the profile it is in**, so
you can find the landmarks without waiting for the words:

- **Point of Control**, the single highest-volume price level: a high **chime** (880 Hz,
  with an octave and a bell-like overtone above it) that
  clicks as it starts and rings longer than the rest. It is also announced "Point of
  Control".
- **The value area**, the band of prices that accounts for roughly seventy percent of all
  volume, its high and low edges included: a middle note (440 Hz).
- **Outside the value area**: a lower note (330 Hz).
- **High volume node**, a bin inside the value area with more than 130 percent of the
  average bin's volume: a low tone (220 Hz).
- **Low volume node**, a thin bin price moved through quickly (under 40 percent of the
  average bin's volume, or a single print): a lower tone (165 Hz).
- **A bin with no volume at all**: the lowest tone (110 Hz), and always smooth.

A bin's **size is grit**, the roughness volume bars and histograms have: the biggest
bin is the roughest, a thin bin a clean tone. Every bin is **equally loud**, so a thin
bin is as easy to hear as a fat one. The price is spoken, not played. Each row names its
part of the profile when it has one: Point of Control, Value Area High, Value Area Low,
Value Area, High Volume Node or Low Volume Node. You hear the edge of the value area as
that label changing; there is no separate announcement.

**Each row says which side bought it.** A volume-profile row is split into buying
and selling, and the price line ends with the larger side: *"…, 62 percent buying."*,
*"…, 58 percent selling."*, or *"…, even."* when the two are within half a percentage
point. A bar's volume counts as **buying** when the bar closed above its open and
**selling** when it closed below; when open and close are equal, the close is compared
with the previous bar's close, and if those are equal too the volume is half each. This
is TradingView's rule, a split by **bar direction** rather than by trade: real
buy/sell volume needs lower-timeframe or tick data, which the terminal does not have.
The row is drawn in the theme's bullish and bearish colours in that order, and the
**waveform** says who leads: a **triangle** when buying leads, a **sine** when selling
leads, the split is even, or there is no split. The pitch by part and grit by size are
unchanged, so the landmarks still sound as they did. TPO/market profiles have no split
and sound and read exactly as before.

There are eight profiles in the Add Indicator dialog's Profile category, and they are
one idea crossed with another rather than eight different tools. The first choice is
**what is counted**: a *Volume Profile* counts the volume traded at each price, and a
*Market Profile (TPO)* counts how many time periods price spent at each level, so a
level price lingered at ranks highly even on thin volume. The second choice is
**which bars**, and there are four windows:

- **Visible Range** — whatever is on screen. It recomputes as you pan and zoom, so it
  always answers "what am I looking at".
- **Fixed Range** — the stretch you were viewing when you added it. It stays put while
  you navigate away, so you can compare current price against a reference you chose.
  Properties reads the range back to you as a sentence.
- **Session** — one trading day, the day of the last bar on screen. Pan into yesterday
  and you hear yesterday's session; this is how a market profile is conventionally
  read. Meant for intraday charts — on a daily chart a session is a single bar.
- **Anchored** — from the bar your cursor was on when you added it, running to the
  newest bar and growing as bars arrive. It is the anchored-VWAP idea applied to
  volume: where has trade concentrated *since* that event? Properties tells you the
  anchor date, and to start from a different bar you add a new one while on it.

Keeping a visible and a fixed or anchored profile on the chart at once is the normal
way to use them: one says what you are looking at, the other what you chose.

### The heatmap

The **Liquidity Heatmap** shows where buy and sell orders are waiting in the order book (the
exchange's list of orders not yet filled), shaded by how much is waiting at each price. A thick
band of waiting orders often slows price down, the way a level does. It is an indicator: add it
from **Add Indicator** under **Order Flow**, or type `HEAT` in the Go bar to switch it on or off.

It fills only from live data, from the moment you add it, because exchanges do not keep a
history of their order books. Each bar becomes a column of price cells. Arrive on it and you hear
the column's busiest price, for example *"peak at price 64,200, 12.5 contracts."*; Up and Down
then move between prices in the column and say each cell's range, size and share of the column.
On a bar from before the heatmap was added, it says *"no book here"* and reads the nearest
snapshot it has, naming that snapshot's time.

The heatmap is one colour at different strengths, so a colour name would mean
nothing. With **Describe how markers and lines are drawn** on, a cell says its strength
instead — **"Dark cell."**, **"Medium cell."** or **"Light cell."** from the top,
middle or bottom third of the opacity the renderer draws it with. You hear it when
you arrive on the heatmap, then only when the word changes, whether you are moving
between prices in one column or between bars; an empty cell says nothing.

### The object tree

Once a chart has a few indicators and drawings on it, navigating to a particular one
just to hide or remove it becomes a chore. The object tree, opened with Alt+O and
announced as "Object Tree", is the manager's-eye view that solves that:
a single tree of everything on the chart, laid out as the same panes → series →
components hierarchy you move through on the chart itself, but as one list you can walk
through without disturbing the chart.

It is a real tree, so it answers to the tree keys rather than to Tab: up and down arrows
move between entries, right and left expand and collapse the entry you are on, and Home
and End jump to the first and last. Tab is still how you reach an entry's Hide, Mute and
Delete buttons, and Escape closes the panel. Each entry says whether it is expanded or
collapsed as you land on it, so collapsing a pane and re-opening it sound different.

Each series in the tree reads itself the way you'd want — its name, how many components
it has, and its current state — so you hear, for example, "RSI, 1 components, visible,
audible", then your screen reader's own selected and expanded or collapsed state, as you move
onto it. From there you act on any object in place,
without first navigating to it on the chart: each series and each component has a toggle
to hide or show it (the same effect as H) and a toggle to mute or unmute it (the same as
M), and a series other than the price carries a Delete button to take it off the chart
entirely. The buttons name what they act on: "Hide RSI", "Mute RSI", "Delete RSI". Selecting a
series in the tree also focuses it back on the chart, so the panel doubles as a
jump-to-anything: find the indicator in the list, activate it, and your chart cursor is
now on it. When the soundscape is getting crowded, this is the quickest place to find
the one series cluttering it and silence or remove it. Strategies are not in this tree;
open them with Alt+S or the Strategies button on the toolbar.

---

## AI, Narration, and the Journal

Three features sit between reading the chart yourself and acting on it: an AI analyst
you can ask for a second opinion, an auto-narrator that watches a series and speaks
up when something happens, and the Journal that quietly records everything the
terminal has said so nothing scrolls past for good.

### What speaks when

Everything the terminal says without being asked fits one table. Three questions decide
each row: **N picks what may speak, the Narration tab picks when, and the scope you played
picks which of them.** Where the words go — spoken here, or a system notification — is the
subject of the Monitoring chapter, and it depends only on whether the event is about the
chart in front of you.

| Occasion | What is said | Switch |
|---|---|---|
| A bar closes on the focused chart | "BTCUSDT 1h: close … at …, {pattern}." then, in the same sentence, what your narrated series made of it — all of it, one indicator at a time in chart order; inside each, a broken level first, then signals, crossings, tests, approaches, oscillator commentary, and a plain reading (volume) last — and last of all "New bar: Open … at …" | Narration → Announce new bars; Narrate signals on bar close; N on each series |
| A Pine script changes a plot colour, background tint or bar colour at bar close | "{Component} turned {colour}."; a tint says "changed from X to Y" or "cleared" after at least 3 tinted bars; three changes in a row pause colour speech until 3 stable closes | Narration → Narrate signals on bar close; N on the series; Properties (Speech tab) → Say colour changes or Say tint changes. Defaults on only when, on this chart's loaded bars, the colour takes at most 3 names and changes on at most 20% of drawn bars |
| The forming bar changes shape | "hammer forming", "bullish engulfing forming"; a formation building, with its confirming level | Narrate candle patterns as they form (on); Narrate chart patterns as they form (off); both need N on the candles |
| A signal appears or goes on the forming bar | "BTCUSDT 1h, Cipher B forming: Bull Signal at …"; "BTCUSDT 1h, Cipher B Bull Signal gone."; at the close, "BTCUSDT 1h, … did not confirm." | Narrate indicator signals as they form (off); N on the indicator. Every open tab, not only the one you are on, including tabs you have not opened since starting. Written to the Journal |
| Playback steps onto a bar | The date or hour as it changes; discrete signals on the series you played (two at most, rarest first); a line crossing one of its own levels; a formation resolving | Narrate during playback; Speak time landmarks during playback |
| An alert fires | "{name}: crossed above {level}. Current value {value}." | The alert's own Delivery setting; ignores every narration switch |
| Money moves | "Order filled…", "Stop loss hit…", "Order rejected for … {reason}" | None by default: through every mute, every snooze, every playback. Settings (F12) → Speech → Event mute includes order outcomes, if you turn it on, lets Shift+F2 and Shift+F3 silence them |
| Something fails | "{Category}: {message}", after an error earcon | None |

What never speaks unprompted, whatever you flag: a continuous line's value (that is what the
tones are for), your drawings (they read when you arrow onto them), a comparison overlay, and
the unbounded accumulators — OBV, A/D, price volume trend, Force Index, ATR, standard deviation — which have no
threshold that means anything. The chords that open the AI Analyst (Ctrl+Alt+Shift+A) and the
Journal (Ctrl+Alt+Shift+J), and the one that switches narration off everywhere
(Ctrl+Alt+Shift+O), use three modifiers and are the same on every head.

**How a Pine script's outputs speak.** An imported script follows the same rules as a built-in where it can.

- **Plots.** A `plot` is named by its title, or "Plot 1", "Plot 2" if untitled. Its value follows the script's format and precision. Arrowing reads "{Name}: {value}, {colour}." on arrival, then the colour again only when its name changes.
- **Not drawn and no value.** A transparent or `na` colour says "not drawn", and an `na` value says "no value". The detail key says "not drawn; value ..." and, for an untitled component, which script line it comes from ("from line 4").
- **Colour words.** A colour is said by its Pine name when it is exactly one of Pine's 17 colour constants (aqua, black, blue, fuchsia, gray, green, lime, maroon, navy, olive, orange, purple, red, silver, teal, white, yellow), whatever its transparency. Any other colour is named from its hue, after its transparency is ignored (Pine colours are never said as "faint"). Nearly white (very light) is "white", very dark is "black", and a weak colour is a gray ("light gray", "gray" or "dark gray"). Otherwise the hue gives red, orange, yellow, green, teal, cyan, blue, purple, magenta or pink, with "light" or "dark" in front of very light or dark ones, and a dark orange is "brown".
- **Colour speech.** Whether colour changes are spoken is decided on the bars this chart has loaded: on when the colour takes at most 3 names and changes on at most 20% of drawn bars. Properties (Speech tab) shows the measurement, and the checkbox there is your choice from then on, saved with the workspace.
- **Markers.** A marker is named by its title, else its text ("TP"), else by shape and position ("Up triangle below bar"). A marker with both says them together ("Exit: TP"). At bar close it says "{Name} at {close}", with "up arrow" or "down arrow" for `plotarrow`. With **Settings (F12) → Speech → Describe how markers and lines are drawn** on, arrowing onto it also says what it looks like.
- **Busy markers.** A marker firing on more than a quarter of this chart's bars is still drawn but not narrated at bar close until you pick it with N; Properties says the percentage.
- **Emoji.** Emoji and common symbols are said by name ("rocket", "up triangle") when **Settings (F12) → Speech → Say emoji names in scripts** is on (the default). Turning it off drops them and falls back to the shape name.

**Levels, fills, tints and candles from a script.**

- **Levels.** An overlay script's `hline` levels join near-level ("Near resistance at 112.00, Upper band"). In a sub-pane they are read only when the script's own reading crosses them. An untitled level is "Level 70", and a zero level, or 50 on a 0 to 100 script, is treated as neutral.
- **Fills.** A `fill` reads "{Fill name}: between {Upper} 105.00 and {Lower} 100.00, red." on arrival, then the two values only, with the colour when it changes. An untitled fill is "Fill between Upper and Lower".
- **Background tints.** A tint reads "{Name}: green." while arrowing. At bar close it says "{Name} turned green." when it starts, "{Name} changed from green to red." when it changes, and "{Name} cleared." when it ends after at least 3 tinted bars. A tint or colour that changes on three closes in a row is said once as "{Name} is changing every bar, not announcing it." (a plot says "colour is changing every bar"), then stays quiet until it holds for 3 closes.
- **Bar colours.** A script `barcolor` names its colour at bar close. On the price candles it adds "Painted red by {Script}" on arrival and on change, but only when the paint is a different colour family from the app's own candle in your theme (teal counts as green).
- **Script candles.** `plotcandle` and `plotbar` read open, high, low and close, rising or falling, with the body colour on change and no candle pattern names.
- **When it is quiet.** A stopped, hidden or muted script says none of it. F2 silences it and Shift+F2 does not. Playback speaks its markers only, never colour.
- **Browser closed.** Saved Pine scripts are not watched while the browser is closed; the watch summary says "Imported scripts are not watched while the browser is closed: {names}."

### The AI technical analyst

Press Ctrl+Alt+Shift+A to open the AI Analyst. It gathers a snapshot of what you are
looking at — the current symbol and timeframe, the most recent candles, a summary of
every indicator you have on the chart, and, where the provider supports vision, an
actual image of the chart — sends it to a large language model, and reads back a
concise, plain-language technical analysis written for text-to-speech: trend
direction, the key support and resistance levels, what momentum is doing, and a
short-term outlook. Think of it as a second pair of eyes on demand — a narrative
framing of the same structure you have been navigating bar by bar, in one paragraph
you can take in at listening speed.

It is worth being clear about what it is and is not. It *describes* the chart; it does
not advise you and it cannot place a trade — there is no button in it that touches your
account. And because the answer is generated, it can be wrong: treat it as informed
commentary to weigh against what you heard yourself navigating, not as a signal to act
on. Used that way — as a sanity check on the read you already formed — it earns its
place.

The natural way to use it is to set the scene first. Load the symbol and timeframe you
care about, add the indicators you want it to consider, navigate enough to have your
own opinion, and *then* press Ctrl+Alt+Shift+A — because it analyses the chart as it
stands at that moment, the more you have set up, the more grounded its answer. A useful
habit is to ask twice: get its read on the daily, switch the timeframe to the hourly
(or add an indicator you suspect matters), and run it again to hear how the framing
changes. A typical reply sounds like this:

> "Bitcoin, four-hour. The trend is up but stretching — price is roughly eight percent
> above the fifty-period moving average and RSI is at seventy-three, in overbought. The
> nearest support is the prior breakout around sixty-one thousand five hundred;
> resistance is the recent high near sixty-four thousand two hundred. Momentum is still
> positive but the MACD histogram is shrinking, which often precedes a pause. Short-term
> outlook: constructive but extended — a pullback toward the moving average would be
> normal and would not break the uptrend."

The analysis starts by itself when the window opens and is read aloud; the text stays in the
window to read again. **Re-analyse** asks again after you change the chart. **Review setups
today** is a second kind of question: it gathers today's strategy setups and alerts from the
Journal, together with the rules of the strategies behind them, and asks what worked, what
failed and what to change. It speaks the answer and adds it to the Journal. If nothing fired
today it says "No setups today." and sends nothing.

It needs a key. Add one for at least one provider in the API key manager (Alt+K); the
terminal tries the providers in order, Claude, then OpenAI, then Ollama, and uses the
first one that answers. A provider with no key is skipped, and one that fails passes the
question on to the next. If none is set up, the Analyst tells you so rather than failing
silently; if every one fails, it says that instead. The choice of provider is partly a privacy choice. Claude and
OpenAI are cloud services and are vision-capable, so they get the richest input — but
your chart snapshot, image included, leaves your machine to reach them. **Ollama runs a
model locally on your own computer**, so nothing leaves the device at all; it is the
right pick when you would rather your data stay home, at the cost of running a smaller
model and installing it yourself. Either way, remember that a cloud request both shares
your chart data and usually costs a small amount per call, so it is a deliberate
action, not something to lean on every bar.

### Auto-narration and live announcements

Where the AI Analyst is something you ask, auto-narration is something you switch on and
forget. Press **N** — the third switch on a chart object, beside H for hide and M for mute —
and from then on the terminal watches that indicator and **speaks new events as they occur on
live bar closes** — a fresh signal firing, or the oscillator entering or leaving an
overbought or oversold zone. You will hear short, plain announcements as they happen:
"RSI overbought", "MACD bullish crossover", "Stochastic leaving oversold". It announces
only what happens *after* you switch it on; it does not replay the history you already
navigated. And because it is per-series, you can leave it running on the one indicator
you care about and not be interrupted by the rest of the chart — set it on your RSI, say,
and get on with reading price while the terminal keeps half an ear on momentum for you.
Toggling it announces the new state, "Narrating" or "Narration off", so you always
know whether it is listening. Hiding a series or a component (H), or muting it (M),
takes it out of narration for as long as it is hidden or muted — on bar closes and in
playback alike — without touching the N flag, so showing it again brings its narration
straight back. Flag a series with nothing to narrate and the terminal says so instead of
promising: "{Series} has no signals to narrate." — followed, on an indicator where `0` applies,
by "Press 0 to add a reference level and its crossings will speak." (The former Ctrl+Alt+Shift+N alias is gone; N is the switch, and it
needs the chart focused.)

**N follows your cursor, exactly like H and M.** With the cursor on a series it switches the
whole series; with the cursor on a *component* — Ctrl+Up and Ctrl+Down move between them — it
picks out that one component. That matters on an indicator like Cipher B, which has nine
components: switching the series on and leaving it there gives you every one that is shown, and
pressing N on the Buy dot narrows narration to just that. Press N on it again and you are back to
the whole series. So the rule is: **no component picked out means all of them**, and the series
switch is always the master — a component flagged on a series that is not narrating says
nothing yet, and the confirmation tells you so rather than leaving you waiting. The
confirmation on a component names the component and nothing else — *"Buy dot,
narrating"* — because the cursor is already on it and the series was named when you arrived.
When you want everything back to a known state, **Ctrl+Alt+Shift+O** switches narration off
on every series and clears every component selection, the way Ctrl+Alt+Shift+K and U undo
every hide and every mute.

**Where these words land in the sentence.** Moving onto a series or component that is switched
off says so **first** — *"Hidden and muted. Cipher B. 9 components…"* — and that it is
narrating **last**: *"…64,900. Narrating."* The two halves are not the same kind of fact.
Hidden and muted explain a *silence*, and anything that interrupts an utterance takes its end,
so the half you must not lose goes in front; narrating is an addition, everything else about the
reading is normal, and it is the least urgent thing in the phrase. Both flags are spoken when
both apply, because they are cleared by different keys and a readout naming one of them is a
readout that guarantees a second wrong guess.

**What an overlay narrates, and when.** Flag a moving average with N and what you get is its
**crosses, on the bar close**: *"Price crossed above EMA 9 at 64,900."* An overlay gets crosses
and nothing else — no "support broken", no "tested twice" — because those belong to a level,
which has a side and can cease to exist, and a moving average has neither. Cipher SR's zone
lines are declared levels and do get the fuller vocabulary. And none
of it is spoken during playback; see the playback section above for why.

**What an oscillator narrates, and when.** Its **levels** — the thresholds the indicator was
built around, which it declares for itself and which you can see as dashed lines in its pane.
Crossing one is spoken on the bar close: *"Stochastic 14: crossed above overbought, 80."*,
*"Rate of Change 9: crossed above zero."* Move a level with the Properties dialog, or drop your
own with `0`, and the new value is what gets narrated — the sentence follows the line, not a
number baked into the terminal. A handful of indicators have wording written specially for them
and use that instead, so RSI says *"RSI overbought"* rather than the generic form, and Cipher B
says *"Anchor wave oversold"*; you never hear both for one crossing.

**Every indicator, and what it will say.** Six routes, and an indicator uses whichever ones it
has:

| What the indicator has | What you hear, and when | In playback? |
|---|---|---|
| **A marker** — an entry dot, a divergence, a break of structure | The signal itself, on the bar it prints: *"Buy dot, waves crossed up from oversold."* | **Yes** — this is the only thing playback speaks |
| **A price-space line** — EMA, SMA, VWAP, Bollinger, Keltner, Donchian, Ichimoku's lines, pivots | *"Price crossed above EMA 9 at 64,900."* on the bar close | No |
| **A declared level** — most oscillators: Stochastic, CCI, MFI, ADX, ROC, %R, TRIX, CMO, Chop, PPO, StochRSI | *"crossed above overbought, 80."* on the bar close | No |
| **Its own zone wording** — RSI, MACD, Vortex, Cipher B's waves | The indicator's own phrase: *"RSI overbought."*, *"MACD bullish crossover."* | No |
| **A declared level line** — Cipher SR's Resistance Zone and Support Zone | A new level replacing the old one, tested, approached, crossed (and broken, for a zone line that ends) — the full support/resistance vocabulary | No |
| **A cloud** — Ichimoku's Kumo, MA Cloud, Cipher B's anchor fill | *"Price entered the Kumo."*, exited, crossed | No |

Four kinds of thing stay silent however you flag them, and it is deliberate: your **drawings**
(they answer to the drawing keys and read themselves when you arrow onto them), the **candles,
volume and the profile surfaces** (the new-bar announcement *is* the candle's narration), the
**comparison overlays** (another symbol's price, drawn here), and the **unbounded accumulators**
— OBV, A/D line, price volume trend, Force Index, standard deviation, ATR, Ulcer, historical volatility. Those last
ones have no threshold that means anything: an ATR of 400 is enormous on one asset and noise on
another, so there is nothing to cross and inventing a number to cross would be worse than the
silence.

**What a signal sounds like.** A narrated signal is introduced by the *component* that fired
it, never by the series: *"WaveTrend Cross Bull: Wave cross up 12."* You chose which series
narrate, so the series name tells you nothing you did not already know; which of Cipher B's
nine markers just printed is the fact you are waiting for. Where a signal's own wording
already says which component it is — *"Bullish divergence"*, *"Buy dot, waves crossed up from
oversold"* — nothing is put in front of it. The same rule holds during playback.

**The date, only when it changes.** Arrowing along an hour chart reads the time alone — *"14:00.
Close 64,900."*, *"15:00. …"* — and names the day when the bars you are reading cross into a new
one: *"September 6, 00:00. …"*. It follows the reading rather than the chart, so arrowing
backwards across midnight names the day you have just come back into, and so does a jump that
lands in a different one. On a daily chart or coarser the date **is** the timestamp, with no "00:00" after it. If you would rather have
the date in front of every reading, **Settings (F12) → Speech → Speak the date on every bar**
turns it on; boundaries only is the default. The two "Speak values as" orders that name a
timestamp explicitly — time only, date only — are unaffected: choosing one has already answered
the question. Time only on a daily chart names the date, since a daily bar's time of day is the
same on every bar and told you nothing.

**Which clock times are read in.** **Settings (F12) → Speech → Times of day are read in** picks
**This computer's time zone** (the default) or **UTC**, and **12-hour clock with AM and PM** reads
*"2:00 PM"* instead of *"14:00"*. Both change every time the app says or shows: the arrow keys,
new-bar announcements, playback, drawing readbacks, the hover readout, the Dot Pad strip and the
chart's time axis. A bar is named by when it opened, as TradingView labels it. Daily and weekly
bars keep their own date in either zone. On a hosted install "this computer" is the **server**,
not the computer you are listening on; the hint under the setting names the zone and its offset,
so choose UTC if that is not yours.

**What lines and signals look like.** Sighted traders talk about signals by their look: "the big
green dot", "the red triangle above the candle", "the orange line". Turn on **Settings (F12) →
Speech → Describe how markers and lines are drawn** and every signal marker you hear is followed by one
sentence describing it: *"Buy. Large green dot."* It says four things:

- **Shape.** Dot, up or down arrow, up or down triangle, up triangle with a ring (and the letter in
  it), diamond, square, X, square with a check mark, or square with circling arrows.
- **Size.** "Large" or "small" when the marker is drawn noticeably bigger or smaller than usual.
  Ordinary markers say no size.
- **Colour.** The colour drawn on that bar, so a marker that changes colour with its value is said
  as it looks there.
- **Position.** "Below the candle" or "above the candle" when it sits under or over the bar rather
  than at a value.

You hear it when you arrow onto a marker, for the other markers on the bar when **Announce other
markers on the bar while navigating** is on, during playback, and when markers are narrated as a bar closes,
on the chart in front of you and on background tabs (*"BTCUSDT 4h: close ... Bull Signal at
64,210. Large green dot. ..."*). Signals spoken as they form say it too, and a gone or unconfirmed one
says the look it had: *"BTCUSDT 1h, Cipher B Bull Signal gone. Large green dot."* Alerts are not
described.

**Lines, bars and heatmap cells say their colour** too. *"Orange line."* when you move up or
down onto a line or a filled area (a moving average, an RSI, Cipher B's waves), and again while
arrowing left and right only on the bar where its colour changes, so a line that turns from green
to red says *"Red line."* there. A volume bar or histogram says *"Green bar."* or *"Faint red
bar."* the same way: on arriving at it, then only where its colour changes, so a MACD histogram
that turns from solid green to faint green says so on the first bar in the new shade. Volume
follows the candle colours, and the colour is always the one drawn, so a bar you recoloured says
its new colour. The heatmap says its shade instead — *"Dark cell."*, *"Medium cell."* or *"Light
cell."* — because it is one colour at varying strength; an empty cell says nothing.

It is off by default because it lengthens what you hear.

**Everything about one bar arrives as one sentence.** When a bar closes you hear the candle,
then whatever your indicators made of it, then the new bar's open, in one breath: *"BTCUSDT 1h: close 64,905
at 14:32, Bullish engulfing. Buy dot, waves crossed up from oversold. RSI 14: RSI overbought. New
bar: Open 64,910."* Background tabs, the browser-closed monitor and notifications use the same
order: the close, the ladder, then the open. The closing bar is named by its own stamp — the time of day on an intraday chart,
the date on a daily or weekly one — so a run of them in the journal reads back as a record rather
than a column of prices. The ladder
is read one indicator at a time, in the order your chart lists them: everything one indicator has
to say, then the next, so you always know whose signal you are hearing. Inside one indicator it
goes by consequence: a level breaking first, then its own signals, then crossings, then tests,
then approaches, and last the oscillator commentary, the most frequent thing the terminal can say
and the least worth leading with. While the terminal is open, speech reads all of it, on the
chart in front of you and on background tabs. A desktop notification carries the first five items
and then "And 3 more items." (or however many), so a toast stays short. With the browser closed the
notification is the announcement your screen reader reads, so that is the short form; open the
chart, or What changed (Alt+U) under Signals, for the rest.

Two switches sit above all of it, both on the **Narration** tab of Settings (F12). "Narrate
signals on bar close" is the master: N chooses which series and components speak, that switch
decides whether any of them do, and turning it off is how you get an hour of quiet without
un-flagging every indicator and having to remember what you had flagged. "Narrate during
playback" decides whether those same flagged series speak while the chart is playing, covered
back in the playback section — and what you hear there is scoped to what you *played*, so
Shift+Space on one series narrates that series and nothing else on the chart. One edge worth
knowing: switching the master back on can replay a signal up to twenty bars old, because a
pivot takes that long to confirm; it is bounded, and a twenty-bar-old signal is usually still
worth hearing.

Some marks are painted in hindsight: a cycle low is drawn on the bar where the low was, but
it is only found bars later, once price has turned. Narration says such a mark once, when the bar
that found it closes, never in the middle of a bar, and says how far back it is and the date it is
drawn on: "Right translated top, bullish, 36 bars ago on March 17 2026." A swing high or low from
Market Structure is the same: it is found a few bars after the swing, and you hear "Swing high
64,200, 5 bars ago on March 3 2026", not a date you could mistake for now. Any signal heard on an
earlier bar than the one that just closed says so the same way. When the indicator confirms the low
with a mark of its own (Cycle Position's check box), you hear one sentence on the confirmation
instead of two: "Daily cycle low confirmed, 24 bars ago on March 29 2026 at 64,955." Cycle Position confirms a daily low
only after it has held for half the shortest cycle (24 days on Bitcoin, 18 trading days on the
Dow), as the indicator it follows does. Bitcoin's range is 54 to 66 days, but the indicator counts
it from 48, so Cycle Position does too; the preset's spoken description says "counted from 48". Silver
is the same: its range is 22 to 28 days, as Gold's is, but it is counted from 24 (a 12-day wait);
and the dollar index, 15 to 24 days, is counted from 18 (a 9-day wait); Ethereum, 15 to 25 days,
is counted from 16 (an 8-day wait); Coinbase and MicroStrategy, 40 to 90 trading days, are counted
from 51 (a 25-day wait: half the shortest cycle, rounded down); MARA, 36 to 44, is counted from 38
(a 19-day wait), and RIOT, with the same table, from 39 (also a 19-day wait). A symbol none of the sixteen presets
covers (Apple, Coca-Cola, Solana, the euro) is counted from 32 bars, a 16-bar wait, on daily charts
of stocks and coins alike, as the indicator's own default count is; its spoken description says "no
preset for this symbol, so the default count". That includes funds and futures that track a preset's
asset (SPY, QQQ, DIA, GLD, IBIT), which the indicator does not tune either; the asset itself under
another name (^GSPC, US30, XAU/USD, BTC/USDT) keeps its preset. A lower
low while a low holds cancels it ("Daily pending cycle low cancelled"), and Cycle Position looks for the
next low from the following day, except on the day the wait ends: then the held low is confirmed
even if that day goes lower. A confirmed low is never taken back; a close under it is a failed
cycle ("Daily cycle failed"). On a daily chart its weekly lows are picked from those
daily lows, again as that indicator picks them: a daily low becomes a weekly one once the next
daily low comes far enough after the last weekly low, and it is called confirmed only once the
weekly low after it is kept, months later on Bitcoin. On the dollar index, the Dow, the S&P and
the Nasdaq it picks them another way, again as the indicator does there: the first daily low after a
new weekly low takes its place if it is lower, and after that a new weekly low goes on the lowest
daily low that comes at least two shortest daily cycles (less two days each) after the last; the
weekly low called confirmed is the one before the newest. On any chart that is not daily (weekly, four-hour, hourly)
Cycle Position does what the indicator it follows does there: it counts each bar as one of the preset's
days, so the Dow's 36 days are 36 bars, whether a bar is a week or four hours. Every count, age and
cycle length is then said in bars ("daily cycle bar 12, in its window, 8 bars left"), and the
preset's description ends "Not tuned for this timeframe: its days are counted as this chart's bars;
switch to daily for the tuned count". On Gold, Silver and the gold and
silver miners, a third way: a daily low is drawn as the weekly candidate and the next daily low
judges it. If that one is not lower, the candidate is a weekly low when it is at least four and a
half shortest daily cycles (99 trading days) after the last weekly low; if it is lower, it is a
weekly low itself when four cycles (88) after the last. Too near, the lower of the two takes the
last weekly low's place. There is no twenty-bar limit on these, however late the
low is found. Turning narration on does not read out the ones already
on the chart.

Auto-narration is one of a small family of "let the terminal keep you posted" features
worth knowing together. The rolling **new-bar announcement** — the "BTCUSDT 1h: close … New bar …"
you met when you first loaded a market — is the always-on heartbeat of the live candle,
and you can turn it on or off under Settings (F12), Narration, with "Announce new bars". The
**detailed point analysis**, Alt+Shift+D, is the
on-demand deep read of whichever bar you are sitting on — candle values, patterns, every
indicator, every signal, in one keystroke, covered back in the chart chapter. And the
**context summary**, Shift+F1 for a quick "symbol, provider, timeframe" and Ctrl+Alt+Shift+C
for the fuller picture, tells you where you are at any moment. Between them you can run
as hands-off or as hands-on as you like: narration and new-bar announcements stream the
live market to you, while Alt+Shift+D and the AI Analyst are there the moment you want
to stop and look hard at something.

### The Journal

The Journal, opened with Ctrl+Alt+Shift+J, is the terminal's memory of the session.
Everything it has spoken or alerted — ordinary speech, alerts, strategy setups,
errors, and backtest results — is written here, newest at the bottom, up to a couple
of thousand entries. It is the primary way to recover something that went by in
speech while you were concentrating elsewhere: a fill you half-heard, an alert that
fired mid-thought, the exact wording of an error.

The view is a plain monospace text area you can Tab into to read or copy any line,
with filter buttons — All, Speech, Alerts, Setups, Errors, Backtests — to narrow it
to just the kind of entry you are after, and a "Copy visible" button to lift the
current selection out to paste elsewhere. **Clear** empties the whole Journal at once, so
copy what you want to keep first. The Journal is kept in memory for this session only, the
latest 2,000 entries; it starts empty each time you open the terminal. Automated-strategy setups land here in
full, with their rationale spelled out — side, score, stop price, first target,
reward-to-risk, and the notes on where the stop was placed — so the Journal doubles
as the record of what your strategies proposed and why. When in doubt about what the
terminal just told you, this is where you go to read it back at your own pace.

---

## Trading

Everything to do with money — placing orders, attaching protective exits, watching
positions and fills, and reading the live order book — runs through the trading
dashboard, which you open with Alt+T. Your screen reader announces it as "Trading
Dashboard". It gathers three things in one place: the market you are trading and its
environment, an order ticket, and a row of account tabs — Positions, Balances, Orders,
History, Order log, and Order Book. This chapter assumes you already
know what market, limit, stop, and trailing orders are, and concentrates on how you
express and hear those decisions here, and on what the terminal does and does not do
on your behalf.

### Practise first: paper trading

Before risking a cent, turn on **paper trading mode** and learn the whole workflow
against simulated money. Open Settings with F12, and on the General tab tick "Paper
trading" and press Save; the terminal confirms "Paper trading enabled" and a PAPER
badge appears in the status bar (announced as "Paper trading enabled"). From then on,
every order you place — on any chart, with any provider, even a data-only one — is
routed to a built-in simulator instead of a real exchange. Fills are driven by **real
live prices**: a market order fills at the current price, and a stop, target, or
trailing order fills the moment live price action actually crosses it, less a
simulated 0.04% taker fee. You start with 100,000 USDT, the account persists between
sessions, and a "Reset paper account"
button on the same settings tab wipes it back to the starting balance whenever you
want a clean slate. **It asks you first.** The first press arms a confirmation and
says what is at stake — the balance, every open position and working order, and the
whole trade history, with no undo — then offers "Confirm reset" and "Cancel", with
focus on Confirm. Escape at that point backs out of the question rather than closing
Settings; press it again to close. Whichever way you answer, focus returns to the
button you pressed. While paper mode is on the dashboard shows the environment as
"Paper (simulated)" with a paper banner, and the red live-funds banner is
suppressed. Everything described in the rest of this chapter behaves identically in
paper and live — so practise here until the spoken feedback is second nature, then
switch a real key in.

**Your trades keep running when you look elsewhere.** A chart you have an open
position or a resting order on is watched in the background, so a stop fires and a
limit fills while you are on a different tab entirely, and the position's profit and
loss keeps moving rather than sitting still until you go back. This works even after
you close that chart's tab, and after you close and reopen the app — the terminal
remembers which chart each position was opened on. You do **not** need to switch
background monitoring on for this; that setting governs watching charts you merely
have open, while a chart with money on it is watched either way.

**What the paper account will and will not do.** It settles like a spot exchange out
of a single cash balance, so it will refuse to sell an asset you do not hold and
refuse a buy you cannot afford — telling you by how much in both cases. Brackets,
one-cancels-other pairs, trailing stops and trailing take-profits are all fully
simulated.

**Short selling is available, at 1x, with collateral.** Selling something you do not own means somebody lent it to you and you owe it back at
whatever it ends up costing, so the account locks the sale proceeds *and* an equal
amount of margin beside them — both appear under Locked on the Balances tab, and
neither is spendable while the short is open. You are told what the short cost to
open, what it is worth now, and the **liquidation price**: the level at which the
collateral no longer covers the position and the simulator closes it for you. If you
try to open a short the collateral will not cover, it is refused with the shortfall
named rather than accepted and quietly unwound later.

**Leverage is still withheld.** The margin requirement is 1x — a dollar of collateral
per dollar of exposure — so there is no borrowing beyond your own balance, and the
leverage selector does not appear on the paper ticket at all. It returns when
multi-x margin is properly modelled, and not before. The **Cross / Isolated** margin
choice is live in paper, though: an isolated short is liquidated against its own
collateral, a cross short against the pooled collateral of every cross position plus
free cash, so you can rehearse the difference.

On the **hosted web terminal** (the logged-in, multi-user build) this choice is made
for you: paper trading is **always on and cannot be switched off**, so pressing Alt+T
always opens a paper dashboard and you can never place a real-money order from the
browser. Real trading with your own broker keys is a desktop-app feature.

**Your paper account is one account, however many tabs you have open.** Open the terminal
in three browser tabs and all three are looking at the same balance, the same positions and
the same resting orders; a trade placed in one appears in the others.

Resting orders are watched from **every** chart you have open, not only the tab that placed
them. A stop you set in one tab still fills while you are working in another. They are judged
only on their **own venue's** candles and on their own tab's bars: a BTCUSDT stop placed on a
Kraken tab is never filled by a Bitstamp BTCUSDT low, because the two venues print different
prices.

**One paper position per symbol, on one venue.** The paper account holds one position per
symbol, from one balance, and it lives on the venue where you opened it. An order for that symbol
from another venue's tab is added to it on that venue, at that venue's price, and the fill tells you:
"Added to your paper BTCUSDT trade on Kraken, at Kraken's price." A close from another venue's tab,
or from the Positions tab, closes it at its own venue's price.

### Paper or live — check this first

When you are not in paper mode, your environment follows the API key profile you chose.
The terminal names it in four places, because for a screen-reader user a red banner is
not a warning:

- **The status bar** carries a PAPER badge or a **LIVE** badge ("Live trading — real
  money"). The live one exists because an absence is not a signal you can navigate to.
- **The dashboard speaks the account when it opens**: "{Provider}: LIVE account
  '{nickname}'. Orders here are real money." or "…paper account '{nickname}' — a practice
  environment, no real money."
- **The "API key for this order" dropdown** at the top of the dashboard is the choice of
  record: the key you pick is the key that signs. Its options read "{nickname} — Live,
  real money" or "{nickname} — Paper, practice environment", and changing it reloads that
  account's balances and positions. Anything not explicitly marked Paper is treated as
  live.
- **The banner** across the ticket reads "⚠ LIVE TRADING — Real funds at risk (key:
  {nickname})", for anyone looking.

**A Paper key only means paper on a venue that has a practice environment.** Alpaca,
Binance, Gemini, Hyperliquid, Kalshi, Oanda and Tradier do: a Paper profile there points at the
sandbox, testnet or demo venue. Bitstamp, Coinbase, Interactive Brokers, Kraken, Kraken Futures (whose demo
Kraken withdrew), MEXC and Schwab have none, so a key marked Paper on those would
sign against real money while everything on screen said paper. The terminal **refuses**
such an order instead, at the one point every order passes through: "{provider} has no
practice venue and the key '{nickname}' is marked Paper, so this order would be real.
Mark that key Live to trade real money, or turn on Paper trading with F12." Build the
habit of confirming the environment out loud before a session — it is the single most
consequential setting on the screen.

If you trade on Hyperliquid, there is also a **dead-man's switch** (Settings (F12) → General →
Trading). While the terminal runs it keeps telling Hyperliquid to cancel your open orders if it
goes quiet for the number of seconds you set (30 to 3600). It is off by default and is
described in full under API keys.

### Placing an order

The order ticket lives in the dashboard's "Place Order" panel and reshapes itself to
the order you are building, so you only ever Tab past fields that apply. You choose a
side with the big round green "BUY" and red "SELL" buttons — they are a toggle, so
exactly one is active and your screen reader reports which is pressed — then enter a
"Quantity" and pick a "Type".

The quantity is in the instrument's **base** unit: on BTC/USD, 1 means one bitcoin, not one
dollar. To size an order by what it is worth instead, set **Size in** (just before the
quantity) to the quote currency, "USD (value)" on BTC/USD, and type the value. The field's
hint says roughly what that comes to ("About 0.02 BTC at 50,000"), and the quantity is
worked out again, rounded down, at the order's price when you press Submit: the limit price
for a limit-style order, the current price for a market order. The live review then reads
the quantity that will be sent. With no price yet (a market order before the chart has
loaded) a value is refused, and the message says to enter a limit price or size in the base
unit. Switching **Size in** carries the size across, so the order does not change. The
**Size** risk button always fills in a base quantity and sets Size in back to the base unit.
There is no contracts setting. Most venues take base units (a Kraken Futures linear
contract is one unit of the coin), but MEXC futures and Coinbase futures count in contracts,
so on those the quantity is a number of contracts (see "Coinbase futures" below). Paper
trading has no leverage, so a position's value is its quantity times its price.

The Type list holds the full set: **Market**, **Limit**, **Stop-Market**,
**Stop-Limit**, **Take-Profit-Market**, and **Take-Profit-Limit**, plus **TWAP** on an
exchange that runs one itself (Hyperliquid; see its paragraph under API keys), which adds a
"Minutes" field and a "Randomize slice sizes" checkbox. The fields that
appear depend on it. The stop and take-profit types reveal a "Trigger Price" — the
level at which the order activates. The limit-style types (Limit, Stop-Limit,
Take-Profit-Limit) reveal a "Limit Price" and, with it, a "Time in force" choice of
GTC, IOC, or FOK and a "Post-only (maker)" checkbox. A plain market order fills at
the prevailing price and needs neither.

On a market or limit *entry* you also get the protective and sizing controls
described in the next two sections — Stop Loss, Take Profit, trailing exits, and a
risk sizer. And if your provider supports margin or futures, the ticket adds a
"Margin" choice (Cross or Isolated), a "Leverage" multiplier, a "Position side"
(One-way, Long, or Short, for hedge accounts), and a "Reduce-only" checkbox. Controls
the active provider does not support are simply not shown — so the same ticket is
lean on a spot exchange and full on a futures one.

The Leverage multiplier is a number field, not a slider: type a whole number, or use the
Up and Down arrows. 1 means no leverage. Your screen reader reads the amounts this pair
takes right after the field's name, for example "times (this pair takes 2 or 3; 1 means no
leverage)". When leverage is above 1, the spoken review says it, with your share of the
cost: "3 times leverage, your margin about 33.40". On Kraken, Binance, MEXC and
Hyperliquid an amount the market does not offer is refused in words before anything is
sent; nothing is quietly cut to the nearest amount the market allows. On Binance, MEXC
and Hyperliquid perpetuals, 1 really means 1: an order that opens or adds sets the
leverage to 1, even if you traded at 20 times before. A reduce-only close leaves the
position's leverage alone.

Two helpers worth knowing before you submit. The **Size** button next to "Risk % of
balance" does position-sizing for you: enter a risk percentage and a stop, and it
sets the quantity so that being stopped out costs you that share of your balance,
announcing "Sized {quantity} from {n} percent risk on {balance} {currency}." And a double-tap guard ignores
an identical order resubmitted within thirty seconds, so a stray second press will
not double your size.

### Protecting a trade: stops, targets, and trailing exits

You protect a trade at the moment you enter it. On a market or limit entry the ticket
offers an optional "Stop Loss" and "Take Profit", both entered as **absolute price
levels** — buy at 42,500 and you might type 42,180 to stop out and 43,400 to bank
profit. Leave either blank to skip it.

When you would rather your exit follow the trade, use a **trailing stop** or a
**trailing take-profit** (shown when the provider supports trailing). The "Trailing
stop" selector lets you trail by Percent or by Amount; enter a distance and the
terminal keeps a stop that ratchet toward the trade as price moves your way and
never loosens, firing only on a reversal of that distance. The "Trailing
take-profit" works the same way but adds an optional "TP activation price": it stays
dormant until price reaches that level, then arms and trails from there, so it locks
in profit only after a target is reached. In paper mode you can watch both work tick
by tick.

How the protection actually reaches the exchange differs by broker, and the
terminal is honest about each:

- **Binance** attaches stop-loss and take-profit natively with the entry (and
  supports true OCO pairs on spot).
- **Tradier** places the entry and its exits as ONE exchange-native advanced
  order (OTO with one protective leg, OTOCO with both) — the linkage lives on
  Tradier's servers, so your protection exists even if the terminal dies the
  moment after submission.
- **Schwab** does the same with an order tree: the entry triggers the exit (or
  an either-or pair of exits), enforced server-side, good-till-cancelled.
- **Kraken** can attach only ONE protective order per entry. If you set both a
  stop and a target, the STOP is attached — safety over profit — and the
  terminal tells you out loud that the take-profit was not placed.
- **Bitstamp, Coinbase, Gemini, Kraken Futures and MEXC spot** cannot attach a
  stop or target to an entry. An entry carrying one is refused before it is sent:
  "{venue} cannot attach a stop loss or take profit to an entry, so this order
  would open with no protection." Send the entry without them, then place a
  separate Stop order once it fills.
- On the remaining brokers the terminal submits the entry, then the
  protection, then about two seconds later verifies the protection actually
  landed — and if it cannot find it, warns you, interrupting: "Warning: no
  stop loss or take profit found on the exchange for {symbol}. The position
  may be unprotected — verify your open orders." Treat that as a call to
  action.

Your resting protective legs are visible: on Tradier and Schwab the Orders tab
lists each leg of a bracket individually — entry, stop, and target, each with
its real trigger price — so you can hear that your protection is in place.
To move a stop or target on an open position afterwards, use the inline editors on
the Positions tab: each Stop loss and Take profit cell is a button that becomes a
field; type the new level, press Enter, and it is checked against the current price
before anything is sent. A resting order's own levels have no editor; cancel it on the
Orders tab and place a new one.

Moving one leg keeps the other. A stop and target placed together cancel each other (when one
fills, the other goes), and on some venues cancelling the old stop takes the target with it. So
after each move the terminal checks the other leg. If it went, it is placed again at the same
price, and if that fails you are told the target is gone. If the new stop is refused, the old
one is not cancelled, and you hear that it still stands. A moved stop does not set off the
"may be unprotected" warning.

### The live order review

Paper orders submit the instant you activate the submit button. **Live** orders do
not — they get a spoken safety review first. When you submit on a live profile, the
terminal speaks a one-line summary — "Confirm: {side} {qty} {symbol}, {type}. Stop
{price}. Target {price}. Estimated cost {amount}, fee {amount}. Confirm or cancel." —
and replaces the submit button with **Confirm** and **Cancel**. The review also
carries two warn-only risk checks. On a leveraged entry it estimates the liquidation
distance and compares it with your stop: if the exchange could close the trade
before your stop fires you hear a plain warning to reduce leverage, and if the
buffer is under two stop-distances you hear a caution. And if the order stacks onto
open positions in the same sector — Bitcoin and Ether are one bet, gold and silver
are one bet, SPY and QQQ are one bet — a sector note reminds you that correlated
exposure counts toward one 2-percent-per-sector risk budget. Neither ever blocks
the order; the terminal informs, you decide. (Paper fills speak the sector note
too, so the habit forms where the money is pretend.) Nothing reaches the
exchange until you activate Confirm; Cancel backs out with "Order canceled before
submit." It is the deliberate pause that a real-money order deserves, and it is on
automatically whenever you are live. (The live-versus-paper decision is re-checked at
the moment you submit, so flipping paper mode off in Settings with the dashboard open
never lets a real-money order skip its review.)

Beyond that one-time check at submit, the terminal keeps watching every open leveraged
position. If the market drifts close to a position's liquidation price while you hold
it, you hear an interrupting spoken warning with an alert earcon — once per approach,
naming the symbol and how far it is from liquidation — so a slow slide toward a forced
close announces itself instead of surprising you. Positions with no liquidation price
(spot holdings) are not monitored.

### Hearing your fills

Order outcomes are the one kind of feedback the terminal will never let you miss.
Whatever else is happening — sonification muted, a playback running, speech mid-
sentence — an order event plays a short earcon immediately and then speaks over
whatever was being said. The announcements are plain, quantity-and-price first, and
on a closing fill they add the realized result:

- Placed: "Order placed. {Buy|Sell} {qty} {symbol}, {type}."
- A complete fill: "Order filled. Bought {qty} {symbol} at {price}." — and on a
  close, "… Profit {amount}." or "… Loss {amount}."
- A partial fill: "Partial fill. … {remaining} remaining."
- A fixed stop or target: "Stop loss hit. Sold {qty} {symbol} at {price}. Loss
  {amount}." / "Take profit hit. … Profit {amount}."
- A trailing exit: "Trailing stop hit. …" / "Trailing take profit hit. …", with the
  same price and profit/loss.
- A cancel: "Order cancelled for {symbol}." If part of it filled first, you hear what
  filled: "Order cancelled for {symbol} after a partial fill: bought {qty} at {price}." An
  order that lapses (a day order at the close) says "expired" in the same way, and a modified
  order says "Order replaced for {symbol}. It is still working under a new order id."
  Cancelling from the Orders tab yourself says "Order canceled. {symbol} on {account}."
- A refusal: "Order rejected for {symbol}," **followed by the reason** — "Insufficient
  paper balance: that position needs 51,970.00 USDT and the account holds 174.91.", "No
  price available for BTC/USD: open its chart, or check the venue is reachable.", "The
  position was already closed." Closing a position from the Positions tab announces the
  same way.

Order IDs are never spoken — they are meaningless to the ear. Every one of these
events is also written to the Journal (Ctrl+Alt+Shift+J), so a fill that goes by
while you are concentrating elsewhere can be read back afterward. (Realized profit
and loss are spoken on every paper close; on a live exchange they appear when the
exchange reports them.)

A timing note for two brokers: most brokers (and the paper simulator) push order
events instantly, so announcements are immediate. **Tradier** has a live
account-event stream too; if it can't connect, and always on **Schwab** (whose
push channel isn't implemented yet), the terminal instead watches each order you
place by polling the broker — so fills, stops, and cancels there still announce,
typically within a few seconds (up to about half a minute for an order that has
been resting a long time). One thing polling cannot see: protective legs the
broker attaches server-side get their own order ids, so if one of those fires on
Schwab you'll find it in the Orders/History tabs rather than hearing it named.

### Your open trades at a glance

While you hold a position, a strip at the bottom of the window, below the indicator bar, lists
each one with its venue, direction and how far it is up or down: "ETHUSDT Paper long, up
10.0%". The percent is of the margin you put up, so on 10x a 1% move in price reads as 10%.
The strip covers every account the trading dashboard lists, paper or live as the dashboard's
mode says. It is read again every ten seconds and straight after a fill, stop or target, and
when you have no positions it is not there at all, so the chart keeps its height.

It is a named region, "Open trades": with a screen reader, jump to it by landmark (the region
list, or D in NVDA and JAWS) or read to the end of the page. It never speaks on its own and Tab
never stops in it. To change how it looks or turn it off, open Settings (F12), Appearance:
**Trade status bar** and **Each trade shows**. It is hidden in focus mode (Alt+Z).

### Positions, orders, balances, and history

The right-hand side of the dashboard carries six tabs — Positions, Balances, Orders,
History, Order log, and Order Book — and switching to one speaks its name and count, like "Positions, 2".

- **Positions** lists each open position as the instrument as held ("BTCUSDT isolated
  1x"), its direction spelled out, the exchange, quantity, average price, value,
  unrealized profit or loss, **stop loss** and **take profit** (each an inline editor),
  and liquidation price. Two buttons close it, each named for its order type: **Close
  position** flattens at market, **Close at limit** opens a price field first, then a
  **percent to close** field (Tab from the price) that starts at 100. Type 50 to rest a
  reduce-only order for half the position; the rest stays open after it fills, and the
  confirmation says how much ("The other 1 stays open after it fills"). A percent above
  100, at or below 0, or too small to be a sendable quantity is refused out loud and you stay
  in the field. Close position at market always closes all of it. A spot venue
  with no positions says why the list is empty rather than showing nothing.
- **Orders** lists your working, not-yet-filled orders — side, type, quantity, price,
  status — each with a Cancel button to pull a resting limit or protective stop.
- **History** is your fill log, newest first: time, symbol, side, quantity, price,
  realized profit or loss, and fee — the place to review how a session actually went.
- **Order log** is the terminal's own record of what it did, newest first, up to the last
  200 entries: every order it sent, refused or could not confirm, every cancel, and every
  fill or cancel the venue or paper broker reported back, stops and take-profits included.
  History is what the venue says filled; the order log also has what never reached it. Its
  columns are time (the time alone for today, the date first for any other day), **What
  happened** ("Sent", "Refused", "Filled by stop", "Part filled", "Cancelled"…), symbol,
  exchange, side, type, quantity, price, and **Details** — the refusal reason as you heard
  it first, then the trigger, stop loss, take profit, leverage, reduce only, what is left,
  the profit or loss and the order number. **Filter by symbol or exchange** narrows the
  table as you type; **Save as CSV** saves what is shown. The table scrolls sideways
  inside its own region.
- **Balances** shows, for every asset you hold: the **free** and **locked**
  quantities, what the holding is **worth** in the account's quote currency, its
  **share** of the account as a percentage, and the **day's change**. Above the table
  a summary line gives the portfolio total. An asset whose price cannot be fetched is
  shown as **unpriced** and the total says explicitly that it is partial — a price that
  could not be read is never silently counted as zero. Money locked as short collateral
  appears here under Locked (see paper trading, above).
- **Order Book** is a five-level snapshot of the bids and asks with the spread, refreshed every
  two seconds and read on demand by Tab; it never announces on its own. The full
  twenty-level order book is Alt+B.

### Trading on Kraken: balances, order sizes and leverage

What the terminal does for Kraken spot:

- **Balances use the usual names.** Kraken calls dollars `ZUSD` and bitcoin `XXBT`; the
  Balances tab says USD and BTC, and your dollars count as cash for the risk sizer.
  **Locked** is what your open orders are holding. Amounts Kraken keeps apart are their
  own rows, all under Locked, because they cannot be traded from here: `BTC.S` (staked),
  `BTC.M` (opt-in rewards), `DOT.P` (parachain), and `USD.HOLD` (money on hold, for
  example a deposit that is still clearing). They are valued at their base asset's price.
  Auto-earn (`.F`) amounts count as the plain asset, because Kraken trades them as that.
- **Each pair's smallest order and decimals.** Kraken sets a smallest order per pair:
  170 KAS on KAS/USD, 0.022 TAO on TAO/USD, 0.00006 BTC on BTC/USD, and at least 0.50
  dollars' worth on all three. An order under the minimum is refused before it is sent,
  and you hear the minimum. Sizes are cut down (never rounded up) to the pair's decimals,
  and prices are rounded to the pair's price step.
- **Leverage per pair.** Kraken lends at different amounts on each pair: 2 or 3 times on
  KAS/USD, 2 to 5 on TAO/USD, 2 to 10 on BTC/USD. Most pairs it lists have no leverage at
  all. The ticket's field allows only that pair's amounts. Whether your account may use
  margin is Kraken's decision (it depends on where you live and your verification
  level); if it may not, Kraken refuses the order and you hear its reason.
- **Closing a margin position** sends the position's own leverage and Kraken's
  reduce-only flag, so the close cannot open anything new. Without the leverage, Kraken
  would read the close as an ordinary spot trade and leave the borrowed position open.
  A reduce-only buy with no margin short to close is refused, because a spot buy can
  only add coins.
- **Reads are shared.** The dashboard refreshes every two seconds, but Kraken allows
  only about one account read every three seconds on its starting tier. Account reads
  are remembered for 15 seconds (history for 60), every order and fill clears them, and
  orders never wait behind reads.

Live trading uses your own Kraken API key in the desktop app. The hosted browser
terminal is paper only.

**Kraken Futures** takes leverage as a setting per contract, not per order. When an
order asks for leverage, the terminal sets that contract's leverage first and refuses
to send the order if Kraken Futures will not set it. This has not yet been tried
against the live venue.

Sizes are cut down to the contract's step (0.0001 BTC on PF_XBTUSD), and a size
below one step is refused in words before anything is sent, as is an order on a
suspended contract. The Positions tab shows the venue's own profit and loss and
leverage. Kraken Futures does not give a liquidation price per position, so that
column shows a dash and the near-liquidation warning cannot sound there.

### Coinbase futures

Coinbase's US futures use the same Coinbase API key as spot. Pick
**Futures** in the market list on Coinbase to see the contracts. **BIP-20DEC30-CDE** is
the BTC Perp and **ETP-20DEC30-CDE** the ETH Perp; **BIT-27NOV26-CDE** is the November BTC
contract. Charts, the order book and orders work on them like any other market. None of
this has yet been tried against a real Coinbase futures account.

- **Sizes are whole contracts.** One BTC Perp contract is 0.01 BTC, so 3 is 0.03 BTC. A
  size such as 0.03, typed as bitcoin, is refused before it is sent: "Coinbase's smallest
  BTC Perp order is 1 contract; this one is 0.03 contracts (one contract is 0.01 BTC)".
  More than one order may carry (5,000 on the BTC Perp) is refused too.
- **No leverage field.** Coinbase sets futures margin itself, about a tenth of the
  contract's value in the day and more overnight, so the leverage is how many contracts
  you hold against your futures balance. An order that asks for leverage is refused.
- **No stop on the entry.** Place the entry, then a separate stop order once it fills.
- **Closing.** Coinbase futures orders cannot be marked close-only, so the terminal does
  it: a close, or an order with Reduce-only ticked, is first checked against the position
  as Coinbase holds it now. It is refused, and nothing is sent, if it is larger than the
  position or the position is the other way, because it would open a new one. A stop that
  rests on the book is checked when it is placed, not when it fires.
- **Positions and balance.** The Positions tab lists futures positions in contracts, with
  Coinbase's own profit and loss; long is positive, short negative. The percent move counts
  the contract size. Coinbase gives no liquidation price or leverage per position, so
  neither is shown. The Balances tab shows the futures account's cash as **USD futures**.
  Coinbase moves spot dollars across as margin needs them, so what you can buy can be more
  than that line.
- **No futures account.** If Coinbase refuses the futures read (an account not set up for
  futures, or a key that cannot see it), you hear it once and spot carries on as before.

To get access, sign in at coinbase.com, open Futures and apply. Coinbase asks about
experience and finances and may take some days. Your existing API key then covers futures
as long as it has View and Trade (never Transfer).

### Kalshi

Kalshi is a US exchange regulated by the CFTC. The terminal trades its
perpetual futures: crypto such as **KXBTCPERP**, US stocks, metals, oil, currencies and
indices, all in US dollars. Its event contracts (yes/no markets) are not listed. None of
this has yet been tried with money, on the live venue or the demo.

- **Key.** In API Keys choose **Kalshi**. The API key box takes the **Key ID** and the
  secret box takes the **private key**: paste the whole file Kalshi gave you, from the
  BEGIN line to the END line. Kalshi shows that file once, when the key is made, so keep
  it. Mark the key **Paper** for Kalshi's demo venue (demo.kalshi.co, its own account and
  its own keys) or **Live** for the real one. Saving checks the key and says whether
  perpetual futures are open on the account yet: Kalshi is opening them to members a few
  at a time, and the demo venue has them now.
- **Charts** come from Kalshi's public data, in 1 minute, 1 hour and 1 day candles; other
  timeframes are built from those. A day ends at midnight New York time. With a Paper key
  the charts come from the demo venue, so they match the prices your orders get there.
- **Market and limit orders only.** Kalshi has no market order, so the terminal sends a
  limit 5% through the best price that fills at once or is cancelled. If nobody is on the
  other side you hear "Nobody is selling KXBTCPERP on Kalshi right now", and if nothing
  fills the order fails and says so. Good-till-cancelled, immediate-or-cancel and
  fill-or-kill work; day and good-till-date are refused. Prices are dollars per contract.
- **Sizes** are whole contracts, unless the market takes fractions.
- **No leverage setting.** The size you order is the exposure, held on margin from the
  account. An order asking for more than 1 times is refused; the Positions tab shows the
  leverage that results.
- **Stop loss and take profit.** Kalshi keeps them on the position, not as orders. An
  order can carry both; once it fills they are set on the position, and a limit order that
  rests carries them until it fills. On the Positions tab they move like any other stop,
  and moving one keeps the other. On the Orders tab each shows as a stop or take-profit
  order. When one fires, Kalshi sends an order that fills at once near the level, or not
  at all, so in a fast market part of the position can stay open. Kalshi watches its mark
  price, not the last trade. If the position already has a stop over all of it, a new
  order's stop moves that one, and you hear the new levels. If Kalshi refuses the stop
  after the order filled, you hear "POSITION UNPROTECTED" with the reason. Stop-limit
  orders are refused; trailing stops set on kalshi.com show and can be cancelled.
- **Reduce-only** is taken only on an order that fills at once (a market order, or a limit
  marked immediate-or-cancel or fill-or-kill). Post-only only on one that rests.
- **Positions and balance.** Positions show Kalshi's own liquidation price, margin mode
  and profit. The balance is in dollars: free is what Kalshi says you can use for new
  orders, locked the rest of your equity.
- **Stock perpetuals** need Kalshi's stocks application approved first. Until it is,
  Kalshi refuses the order and you hear that.

To get access: open an account at kalshi.com (Kalshi checks your identity). For
practice, make a separate account at demo.kalshi.co. On either, go to Account, then
Profile, then API Keys, and make a key; keep the Key ID and the private key file. If the
key check says perpetual futures are not enabled on the live account, ask Kalshi support
to be added.

### Order sizes and leverage on the other crypto venues

Gemini, Binance, Coinbase, Bitstamp, MEXC and Hyperliquid work the way Kraken does above. None of this has yet been tried with real money on these venues.

- **Each market's smallest order and decimals.** The terminal reads each venue's own
  rules for the market and keeps them for six hours. An order that is too small, or worth
  too little, is refused before it is sent, and you hear the minimum, for example
  "Gemini's smallest BTC/USD order is 0.00001 BTC; this one is 0.000005 BTC". On
  Bitstamp the minimum is a value in the quote currency. On MEXC futures, sizes are in
  contracts, and the refusal says what one contract is. Hyperliquid's smallest order is
  worth 10 dollars. Sizes are cut down to the market's step and never rounded up.
  Prices, stop prices and attached take-profits and stops go to the market's tick.
- **Markets that are not trading.** An order on a market the venue has switched off,
  paused or set to cancel-only is refused in words. So is a market order where the
  venue takes only limit orders, and on Coinbase any order on a post-only market. On
  Gemini, a limit-only market takes limit orders and refuses market and stop-limit orders, and
  a post-only market takes only a limit order with Post-only ticked.
- **Leverage.** On Binance, MEXC and Hyperliquid the ticket's field allows only that
  market's own range, for example 2 to 5 on Hyperliquid's TAO and 2 or 3 on KAS.
  Fractions and amounts above the market's highest are refused and the refusal names
  the highest. Binance keeps one leverage per market, so while a position is open there,
  an order at a different leverage is refused. To add to the position, use its leverage;
  to close it, tick Reduce-only.
- **Reads are shared.** On Binance and Gemini, account reads are remembered for 15
  seconds (fills for 60). Every order and cancel clears them, and so does every fill
  Binance reports or Gemini's order check notices. An order never waits behind the
  dashboard's refreshes.
- **Coinbase balances** include every wallet, not just the first page of them.

If a venue's rules cannot be read, the order goes out as before and the venue decides.

### Getting funds onto a venue: deposit addresses

Some venues can hand you a deposit address for an asset, and when the terminal can do
that for the provider you are on, a **Deposit** button appears in the toolbar. Choose
the asset and the network and the address comes back in a **read-only text field with
a Copy button** beside it. That is deliberate, and it is the whole point of the
dialog: a read-only field is walkable by your screen reader's review cursor and by a
braille display character by character, so you can verify an address the same way a
sighted user reads one off the screen — no special handling, no image of a QR code you
cannot use.

Two things happen before you ever see the address. It is **checked against the
network's own checksum**, and if it fails that check it is refused outright rather
than shown with a warning — an address that is wrong by one character sends your funds
nowhere recoverable, and that is not a risk to leave to the reader. And its
**capitalisation is preserved exactly**, because on several networks the pattern of
capitals *is* the checksum, so an address helpfully lower-cased in transit is a broken
address.

**Kraken** is the first venue behind this. Note that the terminal **reads** deposit
addresses; it does not create them. If you have never deposited that asset on Kraken
before, no address exists yet and you will be told so — generate the first one once on
kraken.com under Funding → Deposit, and the dialog will find it from then on.

Deposits need your own API key, so this is a desktop-app feature; the hosted browser
terminal has no wallet.

**Moving funds off a venue is not available.** A withdrawal path exists in the code
and is switched off. It is the one operation in this terminal where a mistake loses
money directly rather than through a trade, and it will not ship until it has been run
end to end against a live venue by a person. Until then no button renders, and the
code refuses before any request could leave your machine.

### Fills when you are not looking

A fill, a stop or a take-profit on the chart in front of you is spoken there. On any other
chart, or with the browser closed, the same sentence arrives as a system notification, and
the tray's 30-minute silence never covers it. The chapter *Monitoring When You Are Not
Looking* has the rule, the two monitoring switches, and the tray icon.

### OCO pairs: one cancels the other

The dashboard offers an **OCO pair** — two resting orders where whichever executes first
cancels the other, announced like any cancel — whenever the venue the chart is reading
can pair orders natively (Binance today) or you are in paper mode on such a venue. A
sell pair brackets an exit: a take-profit limit above and a protective stop below; a buy
pair brackets a breakout: a stop above and a pullback limit below. The form is one side,
one quantity, and the two prices, and it refuses an inverted layout, or two legs at the
same price, out loud rather than resting a pair that would fill instantly. On a live
venue the pairing is held by the exchange ("OCO pair resting, linked by the exchange");
in paper the simulator enforces it, and the pairing survives a restart. If the second
leg fails to place, the first is cancelled and the cancel is verified — you are never
told a pair is gone while one leg still rests. The panel does not appear on a venue that
cannot pair, in paper mode or otherwise, so paper is always a rehearsal for something the
venue can actually do.

### Reading the order book

Press Alt+B to open the order book for the current symbol; your screen reader
announces it as "Order Book — {symbol}". The toolbar's Order book button appears only
when the current provider has a book to show — the ten venues that stream depth
(Binance, Bitstamp, Coinbase, Gemini, Hyperliquid, Kraken, Kraken Futures, MEXC, Alpaca, Polygon)
plus Interactive Brokers and Kalshi, whose books are read on request — so on a data feed with no book the button is simply absent,
the way Deposit is absent on a broker with no wallet. Alt+B still opens the dialog
anywhere, and on a provider with nothing it says so. It presents the resting buy and sell
interest as two columns — "Bids (Buy Orders)" and "Asks (Sell Orders)" — each listing
up to twenty price levels with their size and a running cumulative total, under a
summary line giving the best bid, best ask, and the spread as both a number and a
percent (for example "1.50 (0.004%)").

You read the book by Tab: every price level is focusable, and landing on one is
announced as "Bid {price}, size {quantity}" or "Ask {price}, size {quantity}", so you
can walk down the bids to feel where demand thins out or up the asks to find a wall of
supply. If your provider streams the book it updates live as you read; otherwise a
"Refresh" button pulls a fresh snapshot. It updates quietly rather than narrating
every change, so it is a place you go to read depth deliberately.

The one exception is yours to switch on. On a venue that streams its book, tick **Announce
large orders** and set **Min size**. While the dialog is open you then hear when an order of
at least that size appears, "Large buy order: {size} at {price}.", or is pulled, "Sell order
removed at {price}.", at most once every two seconds and without interrupting you.

### A trade from start to finish

Putting it together, in paper mode: you are watching BTC/USDT on Binance and decide
to buy a pullback. You press Alt+T, hear "Paper (simulated)", and Tab through the
ticket — BUY, quantity 0.5, type Market, stop loss 42,180, and a Trailing
take-profit of 1.5 percent with an activation at 43,000. You activate "Submit Buy
Order"; because you are in paper it places at once, and you hear the earcon and
"Order filled. Bought 0.5 BTC/USDT at 42,500." Price climbs through 43,000, arming
the trailing take-profit, and then pulls back: "Trailing take profit hit. Sold 0.5
BTC/USDT at 43,260. Profit 380.00." You open the History tab and the trade is there
with its price, profit, and fee. Had price instead fallen to 42,180 first, you would
have heard "Stop loss hit. Sold 0.5 BTC/USDT at 42,180. Loss 160.00." — and either
way, when you want out early, the **Close** button on the Positions tab flattens you
with one press.

The History tab is real on every trading broker — Binance, Kraken, Tradier,
Alpaca, Coinbase, and Schwab all report your recent fills with price, quantity,
and fees. And the terminal watches your back across restarts: when it reconnects
to a broker it compares your positions against what you held last session, and
anything that closed while the app was off is announced — "While you were away
on Kraken: BTC/USD position closed. Sold at 92,300. Profit 1,150." A stop that
fires overnight is never a silent surprise. Cancelled orders speak too ("Order
cancelled for {symbol}") — no order leaves the book without you hearing it.

---

## Risk Management

The main objective is to preserve capital. A trader who keeps their account survives long
enough for skill and luck to matter; a trader who loses it has no next trade. Everything in
this chapter follows from that one sentence, and most of the terminal's trading features
exist to serve it: paper trading, the stop-first quick trade, the risk/reward tool, the live
review, the Journal. This chapter is not a course in trading. It is the handful of practices
that keep one bad decision from becoming the last one, and where each of them lives in the
terminal.

### Decide what you can lose before you decide what you can make

Every trade has a price at which you were wrong. Name it before you enter. That price is your
**stop loss**, and the distance from your entry to it, multiplied by your position size, is
the amount you are risking. Naming the stop first turns "I think this goes up" into "I think
this goes up, and if it trades below 42,100 I was wrong and I am out for 160 dollars".

The terminal enforces this in one place: the quick-trade keys refuse to place anything until
you have set a stop with **Ctrl+Alt+Shift+X**, and the stop always travels with the entry.
Nothing stops you typing a ticket in the dashboard with the stop field blank, but the
protective-level validator will refuse a stop on the wrong side of price, because a stop
above a long entry is not protection, it is an order to close the position on the next bar.

### Size from risk, not from conviction

The standard rule, and the one every position-sizing calculator implements, is to risk a
small fixed fraction of the account on each trade: half a percent to two percent. On a
100,000 account, one percent is 1,000. The position size follows from that budget and the
stop distance:

    quantity = risk budget ÷ (entry price − stop price)

Entry 43,700, stop 42,100, budget 1,000 gives 0.625 units. A wider stop means a smaller
position for the same risk; a tighter stop means a larger one, and that second half is the
trap, because a stop three ticks away sizes a position many times the account. The quick
trade's **Position value** mode (the default) avoids the trap by making the percentage the
size of the position instead; its **What I lose if the stop is hit** mode is the rule above.
Choose in Settings → General → "Quick trade: the risk percentage means", and listen to the
summary either way: it speaks the position value and the loss at the stop, and the one you
did not choose is the one that surprises people.

The dashboard's **Size** button does the same arithmetic from the "Risk % of balance" field
and the stop you typed, rounding down, from the cash in the destination account's quote
currency and nothing else. A strategy's risk plan sizes the same way, half a percent by
default.

### Reward has to be worth the risk

A trade that risks 1 to make 1 needs to be right more than half the time to pay for fees and
slippage. A trade that risks 1 to make 3 can be wrong twice for every time it is right and
still come out ahead. That ratio is what the **Risk/Reward tool** (Alt+Shift+P) measures:
place the entry, the stop, then the target, and it says "Risk to reward, 1 to 3.00". If the
number is poor, the answer is usually not a nearer stop, which just makes you wrong more
often, but a different trade.

Two of this project's own findings belong here, because they are easy to get backwards. Fixed
targets and scale-outs tested badly in the Strategy Lab: returns are concentrated in a small
number of large wins, and an exit rule that caps the right tail throws most of the return
away. And pyramiding, adding to a winner on the way up, lost to simply taking the full
position at entry on 47 instruments out of 47, because every add buys later at a worse
price. If a bigger position is what pays, take it at entry where the price is best, and spend
the risk budget on size rather than on a schedule.

### Practise where the money is pretend

Paper trading exists so that the whole workflow, the keys, the announcements, the feeling of
a stop firing, is familiar before it costs anything. The simulator fills at real live prices,
charges a fee, refuses what you cannot afford, models shorts with collateral and a
liquidation price, and runs brackets, one-cancels-other pairs and trailing exits. Everything
in the Trading chapter behaves identically in paper and live. The one thing it cannot teach
is how you behave when the loss is real, so treat the first live trades as paper trades with
a real balance: small, stopped, and reviewed afterwards.

### Know which account you are on

The most expensive mistake available in this terminal is placing a live order you thought was
paper. The terminal names the environment in four places: the status bar badge (PAPER or
LIVE), the spoken sentence when the dashboard opens ("LIVE account. Orders here are real
money."), the "API key for this order" dropdown, and the live review before every real order.
Any key not explicitly marked Paper is treated as live, and a key marked Paper on a venue that
has no practice environment is refused rather than quietly routed to real money. Make
confirming the environment the first thing you do in every trading session.

### Leverage, correlation, and the warnings you will hear

Leverage multiplies both directions and adds a **liquidation price**: the level at which the
exchange closes the position for you. The live review compares that level with your stop and
warns if the exchange would act first, and the terminal keeps warning, once per approach,
while an open leveraged position drifts toward liquidation. Correlated positions are one bet:
Bitcoin and Ether, gold and silver, SPY and QQQ. The review reminds you when an order stacks
onto an open position in the same sector, against a budget of two percent per sector. Neither
warning blocks the order. The terminal informs; you decide.

### Write it down, and read it back

The **Journal** (Ctrl+Alt+Shift+J) records every fill, every stop, every alert and every
strategy setup with its rationale, and the **History** tab holds every fill with its price,
profit or loss and fee. A losing streak reads differently on paper than it felt in the
moment. The strategy library's **Evidence** column is the same habit applied to rules: a
strategy that says Untested or Falsified is telling you what to expect.

### What the research says about edges

This project has tested a great deal of conventional technical analysis in its Strategy Lab,
and most of it has come back null: random horizontal lines were respected as often as real
swing levels, Fibonacci ratios did nothing across 355,000 tests, and swing structure used as
an entry trigger did not beat buy-and-hold once the entry was placed where it could actually
have been known. The indicators and formations in this terminal are still worth hearing,
because they are how you build a picture of the chart. Whether acting on them makes money is
a separate question, and one to answer with a control before it is answered with capital.
Use the tools to understand where you are; get your edge somewhere you have tested; and keep
the stop.

---

## Automation

Three features let the terminal watch and act so you do not have to stare at every
bar: alerts that speak up when a condition you set is met, strategies that evaluate a
rule set and propose (or place) trades, and custom scripts that let you bring your own
indicator logic. The strategy tools are research instruments — treat them as
exploratory, as the in-app banner says — but the alerts are an everyday convenience.

### Alerts

Press Alt+J for the alerts manager. The dialog lists the **Active Alerts** and then has an
**Add Alert** form, read top to bottom, each choice narrowing the next:

- **Name**: free text.
- **Advanced condition (custom rule tree)**: a checkbox, off by default. On, the form below is
  replaced by the condition-tree editor (see below).
- **Break through mutes**: a checkbox, off by default. When on, the alert fires even when alerts
  are muted with Shift+F2 / Shift+F3.
- **Target**: Price, Candle or Indicator.
- **Indicator** and **Component** (indicator alerts): every indicator on the chart is listed
  separately, so an SMA 20 and an SMA 50 are two choices. Parts you left out in Properties are
  listed after the others, marked "(left out)": they are still computed, so an alert can watch one
  without putting it on the chart.
- **Condition**: Crosses above, Crosses below and **Touches** for every target. Candle adds
  Changes direction (the candle colour flips); Indicator adds Changes direction (the line turns
  up or down). Enters zone and Exits zone appear only for an indicator that has its own
  overbought or oversold lines, such as RSI, and only those zones are offered. Candle also has
  **New up**, **New down** and **Reversal (a bar the other way)**, named after the chart's own
  bars: brick on Renko, range bar on range bars, block on line break, Kagi line on Kagi (a new
  line, not the newest one growing), column on point and figure (likewise), candle on a time chart. A
  candle counts once the next one opens; a brick as soon as it is drawn. Several new bars in one
  update fire once, for the newest that matches: *"Trend: reversal, new down brick, 120 to 110."*
- **Compare with**: a number, or a line on the chart — "price touches the SMA 50" is a Price
  alert compared with the SMA 50 line. An alert compares on the timeframe of the chart it was set
  on, so set a 50-week SMA alert from the weekly chart, or use the Advanced editor below.
- **Price level** or **Value**: filled in with the current price or reading when you choose the
  target, indicator or component. A number you type yourself is kept until you add the alert.

**A Pine Script indicator's alert conditions.** Each `alertcondition` in an imported script is listed
in Component after the script's lines, as "{title} (alert condition)". Choosing one offers one
condition, **Is true (the script's condition holds), once per bar**, with no level to set. The Name is
filled in with the condition's title and a **Message when it fires** field appears with the script's
message; a name or message you type yourself is kept. After you add one the Name starts empty, so
the next alert gets its own name. The alert says "{name}: {message}" on the bar the condition
holds, once for that bar, and "{name}: condition met." when the message is empty. TradingView's
placeholders in the message are filled in from that bar: `{{close}}`, `{{open}}`, `{{high}}`,
`{{low}}`, `{{volume}}`, `{{time}}` (the bar's open, in UTC), `{{timenow}}`, `{{ticker}}` (the symbol
as this terminal names it, such as BTC/USDT), `{{exchange}}` (the data provider), `{{interval}}`
("60" for 1 hour, "1D" for daily), `{{plot_0}}` and on (the script's `plot()` lines, counted from 0),
and `{{plot("title")}}`. Numbers are plain digits, never rounded. A placeholder the terminal does not
know is said as written.

**A Pine Script indicator's `alert()` calls.** A script that calls `alert()` gets one more entry in
Component, **Any alert() call**. Choosing it offers one condition, **Calls alert() (says the
script's own message)**, with no level and no message to set: the script writes the message and
decides how often. The Name is filled in with the script's name (a name you type is kept), and you
hear "Nothing else to set." The alert says "{name}: {the script's message}", or "{name}: alert()
called." when the message is empty. Placeholders such as `{{close}}` are not filled in, because
TradingView does not fill them in an `alert()` message; a script builds its message from its own
values instead. How often follows the call: `alert.freq_once_per_bar` (the default) says a call
line's first call in a bar, `alert.freq_once_per_bar_close` says it only when the bar closes, and
`alert.freq_all` says every call, which on a busy chart can be every price update, so on each chart the same message is said at most once every 10 seconds. A message whose numbers alone changed counts as the same: "Price 101" and "Price 102" are one message, "Long" and "Short" are two. The next time it is said, it ends with how many were skipped, for example "My alert: Price 102. Repeated 9 more times." If the condition stops, the skipped repeats are not announced. The other two frequencies are not spaced. Nothing is said
for the bars that were already on the chart when it loaded, and a backtest never speaks. The calls
are heard on the chart they were set on, on screen or on a background tab, while the app is open;
with the app closed they are not watched yet, and the dialog says so when you add one. Two copies of
the same script on one chart both fire the alert.

**On a Renko, range bar, line break, Kagi or point and figure chart** price, candle and drawn-level alerts read the real
price behind the bars, so a 64,000 alert fires when the market trades 64,000 rather than when a
brick ends there; Changes direction and candle patterns read the real candles too. Indicator
alerts read the indicator as drawn, on the bricks. New up, New down and Reversal need the chart,
so the server's no-chart monitor does not watch them; the background monitor on your computer
does.

**Touches** means the bar's range reached the level, wick included, from either side, once per
bar. On an indicator it means the reading reached or crossed the level in either direction. If a
choice stops making sense after you change one above it, the form says what it changed, and puts
your choice back when it fits again. The Add button says what is still missing, and an alert that
could never fire (a zone on an indicator that has none, a line no longer on the chart) is refused
with the reason rather than added. Adding one says what it will do — *"Alert Fifty added: BTC/USD
price touches SMA 50."* — and the "Active Alerts" list reads each alert the same way, with a
Delete button. There is no separate edit step — to change an alert, delete it and add a new one.

**Advanced condition** swaps the form for the condition-tree editor, which combines conditions with AND, OR
and NOT. It can compare one line with another ("Crosses above another line": price close against
an SMA, or an SMA 20 against an SMA 50), and either line can be read on a higher timeframe, so a
daily chart can watch price crossing the weekly SMA 50. A higher timeframe that has not loaded yet
holds the alert back rather than letting it fire on missing data. At the bottom of the dialog,
beside Close, is **Delivery settings** — the email, Telegram, webhook and browser-
notification channels that carry alerts to you when you are away from the terminal.
It opens as a second view of the same dialog, so Escape still closes one thing; "Back
to alerts" returns you to the list, and to the button you left from.

The same panel holds **Events you cannot see** — one switch, **on by default**, that governs
every system notification the terminal sends, with the timeframe floor beneath it. The
Monitoring chapter explains the rule those follow. The hosted site has no desktop to reach
and shows its browser-notification (Web Push) controls instead.

When an alert fires it reaches you immediately. Its **Delivery** choice (Speech, Earcon or Both) decides whether it speaks,
interrupting whatever is being said — "{name}: crossed above {level}. Current value
{value}." (or "touched", or "crossed above {line} at {level}") — and/or plays an alert earcon, and the event is written to the Journal so
you can read it back. Alerts are never gated by your speech or sonification toggles —
a condition you asked to be told about will always tell you. If you have set up email,
Telegram, or webhooks under **Delivery settings** in this same dialog, fired alerts are
sent there too, so you can be notified away from the keyboard. Webhooks are a **named
list**: add as many as you like — "BTC channel", "Gold channel" — each pointing at a
Discord webhook URL, a Slack incoming webhook, or any custom HTTPS endpoint, and
each alert chooses which one it posts to from the **Webhook** list when you create it ("none" by default). That is
how a Bitcoin alert lands in your #btc Discord channel while a gold alert lands in
#gold. Alerts are also **scoped to a symbol**: a new alert defaults to the chart
it was created on and only evaluates there, so a BTC alert does not fire against
whatever chart happens to be on screen (choose "any symbol" if you do want that).

On the **website**, your alerts keep working after you close the browser once you are signed in
and have confirmed your email address (your account page has a "Confirm your email address"
section). The site checks your charts about once a minute (stock charts every 5 minutes while the
US market is open, hourly while it is shut) and emails you what fired: everything one check
finds goes in one email, up to 10 emails a day, and each alert in it has a link that turns that
alert off. Guests' alerts, and alerts on an account whose address is not confirmed yet, work while
the chart is open. The alerts dialog (Alt+J), Delivery settings, "While you are away" says which
applies to you. There, "Keep watching my alerts after I close the browser" (checked to start with)
turns the whole thing off and on; while it is checked, "Email me what happens while I am away" turns
the emails off, and two buttons turn browser notifications on and off for that browser. When the server
cannot watch an alert without the chart open, the dialog says so as you add it.

Your **paper account** is looked after whatever these settings say. While you are signed in to an
account and none of your terminal tabs is open, the site keeps feeding your paper trades the same
bars, so a resting limit order, a stop loss, a take profit or a trailing stop still fills, even if
your address is not confirmed or watching alerts is switched off. With a confirmed address and the
email checkbox on, the email tells you what filled. A fill can
come up to one check later than with the chart open: up to a minute for crypto, and for stocks up
to 5 minutes while the market is open or an hour while it is shut. The email reads like this:
"Paper order filled. Bought 1 BTC/USDT at 95000.00." or "Paper stop loss hit. ...". A forced
close, "Paper position liquidated. ...", is always emailed, even after the day's email limit (10
by default). A fill also goes to your browser notifications, titled with its first sentence, and the change log (Alt+U). With a tab open, the tab
fills the orders and says them, as before.

On your own computer, the **local web host** keeps alerts working with the browser closed
without an account: see the chapter *Monitoring When You Are Not Looking*. While
a browser is connected, the in-session pipeline owns the alerts it can see and the
background monitor takes the rest, so an alert on a symbol with no tab open is watched
either way; the monitor reports and never acts.

For conditions a single rule can't express, switch on **Advanced condition** in
the add-alert form. The same rule-tree builder the strategy composer uses
appears: groups (AND, OR, NOT, or a Score threshold) over leaves that test
indicator components, with optional higher timeframes per leaf — "RSI below 30
AND price above the 200-day EMA" is three clicks. The alert fires the moment
the whole tree first becomes true, then re-arms when it goes false. The form has no
repeat or cooldown control. Score trees speak their score ("conditions met, score 7 of 9"). Delivery
channels and symbol scoping apply unchanged. One requirement: leaves reference
indicators by code, so add the indicator to the chart before building
conditions on it — which is also why an advanced alert evaluates only while its
chart is open (in a foreground or background tab), never server-side with the
browser closed. The terminal says so when you create one.

### Strategies

Press Alt+S for the Strategies window, labelled **EXPERIMENTAL**, with the standing
caveat that backtested results do not guarantee live performance. It opens on a row of
tabs: **Builder** (your saved strategies in one list, the outline of the one you choose,
Start or Stop, Delete, New, Run backtest, the backtest settings, the results and the
import form), **Pine Script** (your saved Pine strategies, and a backtest of one over the
chart; see "The Pine Script tab" below), **C#**, **Running** (running strategies, with Pause, Resume and Remove)
and **Strategy Lab**. Starting a strategy that places orders by itself asks you first,
and Delete asks first. A strategy that could not be moved into the outline form is
listed with "not migrated" after its name, and choosing it tells you why. The
Strategies window is in the desktop app only; the website does not have it.

**The outline.** Choose a strategy in the Saved strategies list and its outline appears
below it in five sections: Properties, Conditions, Entries, Exits and Limits. Each
section is a list of lines, and every line is one plain sentence, for example "Entry 1: when
Long setup, go long, risking 0.5 percent of equity, market, at the next bar's open." Inside a list: Up and Down
move between lines, Home and End jump to the first and last, Space reads the line in
more detail, Enter opens its form, Delete asks before removing it, and Page Up and Page
Down jump to the section before or after. Alt+Up and Alt+Down move the line (the order
of conditions and entries is the order they read in). After a move you hear where the
line is now, for example "Moved down. Now 2 of 3." Each list is followed by one row of
buttons (Add, Edit, Delete, Move up, Move down); Left and Right move along the row and
Tab leaves it. A button that cannot work now still answers, and says why.

**Forms.** Enter on a line, or an Add button, opens a form for that line: a few labelled
fields, then Apply and Cancel. Enter in a field applies. A condition's form also lists its
members (signals and other conditions) with buttons to add, edit, remove and move them. Apply
with a bad number, or an empty field the form needs, keeps the form open, says what is wrong
and moves to that field. The field is marked invalid, with the error as its description, until
you change it; only the first wrong field is marked. Fields the form cannot do without (every
number, a condition's name, a choice that may be empty) are marked required. Escape cancels the form;
if the line was just added, Cancel takes it back out. Renaming a condition renames it
everywhere it is used and tells you how many places changed.

**Undo, Check, Read, Save.** Ctrl+Z (or the Undo button) takes back the last change, up to
twenty steps. Check lists problems by place, for example "Entry 2: no way out. Add a stop, a target, a trail or an exit." F8 jumps to
the next problem and Shift+F8 to the one before. Read outline speaks the summary and then
every line, one after another; Escape stops it. Save keeps your edits. A strategy with edits
you have not saved says "Unsaved changes" in its summary. Choosing another strategy, New or
closing the window then asks "Save before continuing?" with Save and continue, Discard and
Cancel. New makes an empty strategy named "New strategy" and opens it.

**Escape closes one layer at a time:** a reading, then a delete or start question, then an
open form, then the unsaved-changes question, and only then the window. Nothing in the
outline uses a live region; everything is spoken once through the interface channel.

**Import and export.** **Export selected strategy** and **Export all strategies** make a strategy
file you can copy to the clipboard or save, and paste into another copy of the app. A strategy file
can hold outlines (several entries, groups, the other limits); a file with outlines is format 2, one
with only simple strategies is format 1, and the app reads both. Import never replaces a strategy
you already have, never starts anything, and refuses a file that carries program code.

**Your library starts empty, and that is deliberate.** This application ships the
tools — the chart, the indicators, the condition builder, the backtester — and leaves
the choice of what to trade to you. It does not pick a strategy for you and it does
not arrive pre-loaded with someone else's: a shelf of strategies the application put
there itself would read as advice.

Two ways to fill it. Build one in **Build Setup**, or import a strategy file.

**Importing.** At the bottom of the Library tab, **Import strategies** takes a `.json`
strategy file — either choose the file or paste its contents, whichever suits you —
and adds what it contains. The rules are fixed and worth knowing: importing **never
overwrites** a strategy you already have (a file that contains one you already hold is
skipped, and you are told), it **never starts anything** (everything arrives stopped,
however the file was saved), and it refuses strategies that carry program code, which
belong in the Custom Script tab where you paste the code yourself. Afterwards you hear
the whole outcome in one sentence — how many were imported, how many skipped, how many
rejected, and how many are set to place orders rather than only suggest them.

**The Evidence column.** Every row in the library says how far that strategy has
actually been tested: *Untested*, *In-sample only*, *Walk-forward*, *Control-tested*,
*Fragile*, or *Falsified* — with the detail alongside it, in the Description column:
what it was tested on, which controls were run, and the verdict in a sentence, negative
verdicts included. Strategies you built yourself read **Not recorded**, which is simply
the truth about them. The point of the column is that a tested strategy and an untested
one should never look alike in a list.

To build one, the Build Setup tab gives the strategy a Name and a Side (Long or
Short), a "Signals from Heikin-Ashi candles" checkbox (off by default: the conditions read
Heikin-Ashi candles, and entries, stops, targets and fills stay on real prices; see
"Heikin-Ashi, and what stays raw"), then a condition tree you assemble from "+ Group" (AND/OR/NOT) and "+ Leaf"
buttons — each leaf picks an indicator, an operator, and the component to test, with
an optional timeframe for multi-timeframe rules. Beneath it a risk plan sets the stop
source (a percent of price, an ATR multiple, below a swing low, or a fixed price), a
take-profit ladder of one or more rungs, and a stop buffer. Adding the finished setup
to the engine marks it to re-load on the next launch, so your strategies survive a
restart.

A running strategy talks to you as its state changes. When its conditions line up it
rings a setup bell — a bright ascending chord for longs, a heavy descending chord
for shorts, unlike any other sound in the terminal — and speaks the complete trade
plan: "Long setup, {strategy name}, score 0.85. Entry 50,000, stop 49,500, target 1
51,000, target 2 52,500 (R:R 2.50). {why}." Every ladder rung is spoken, so you can
hand the order to the strategy or place it yourself, manually, from what you just
heard. — and if the entry is conditional you will
hear it arm ("waiting for {trigger}") and then report when the trigger is reached.
While the setup holds it heartbeats a quieter reconfirmation, and if a condition drops
away it names what fell off. It also tells you when it is not yet ready: "indicators
warming up — {n} of {m} bars loaded. Signals begin once warm." Every one of these
lands in the Journal's Setups filter for review.

The **Lab** tab brings the research workflow in-app. **Walk-forward windows**
slices the loaded data into equal chronological windows and backtests one
strategy in each — hear whether an edge holds across regimes or lived in one
lucky stretch. **Compare all strategies** backtests every saved strategy on the
first and second half of the data and ranks them; SURVIVOR means the 95%
confidence lower bound on per-trade reward-to-risk is positive in both halves
with at least five trades each — the same statistical gate the offline research
harness applies, because a single positive average on a dozen trades is
indistinguishable from luck. Rankings favour the weaker half: a strategy is
only as good as its weaker regime. Results are tables your screen reader can
walk, plus a spoken verdict.

The Backtest tab runs one saved strategy over the price data loaded on the chart. Pick it
in the **Strategy** list ("Select a saved spec", then each strategy with its side). The
fields, with their defaults: **Starting Capital** (10000), **Commission (%)** (0.1),
**Slippage (%)** (0.05), **Bid-ask spread (%)** (0), **Perp funding per interval (%)** (0),
**Funding interval (hours)** (8), **Short borrow (% / year)** (0), and **Warmup bars** (200).
Spread, funding and borrow start at zero, so switching them on is your choice. The **Auto**
button beside Warmup bars sets the warm-up from the strategy's own indicators (the longest
one, times 1.2). **Start date (optional)** and **End date (optional)** drop bars outside the
range. **Walk-fwd: first half** and **Walk-fwd: last half** set the dates to the earlier or
later half of the loaded data, and **Clear range** removes them. Press **Run Backtest**.
It runs with take-profit, stop and volume-profile replay on. A status line says how it went.
The size of each trade comes from the strategy itself; Starting Capital is the account balance
that percent-of-equity sizing, return and drawdown are measured from, and the field says so.
A strategy that risks a percent of equity per trade is sized from its own notional equity, which
is the account size written in the strategy's own outline ("Notional equity: 10,000"), not from
Starting Capital, so a backtest sizes it the same way however much capital you enter; the Results
then add a line saying so, for example
"Trades were sized from the strategy's own account size, 10,000, not from Starting Capital."
The Results show Trades, Win Rate, Total P&L, "Max drawdown, including open trades" (a loss
still open at a bar's close counts), Sharpe Ratio and Bars used
(warm-up, evaluated, and one close-out bar). A drawdown limit in the outline ("close everything
and take no more entries for good") counts closed equity only, as TradingView's
`strategy.risk.max_drawdown` does: a loss on a trade still open does not trip it. If there are trades, a **Trade Log** you can
expand is a table with the columns Entry (date and time), Side, Entry $, Exit $, P&L and
Exit Reason. Because the whole feature is experimental, read those numbers as a study of
the rules, not a promise.

The **Custom Script** tab takes a strategy written in C#: a class built on `BaseStrategy`
whose `OnBar` returns a signal (there is an example to expand at the top of the tab). Give it
a **Strategy Name**, paste the code into **C# Code**, choose an **Execution mode**, either
**Suggestion** (signal only, no auto-trade) or **Auto** (place orders automatically), and press
**Compile & add custom strategy**. It is compiled and run in the same sandbox as custom
indicators. The Strategies window is only in the desktop app: the website does not have
it, because user code and automatic orders would run on the server. A script that places its own orders (limit and stop entries, through
`IRunnableStrategy`) is not accepted in the app yet; you are told that it "cannot run in the
sandboxed worker yet". Pine Script strategies run on the Pine Script tab instead (see "The Pine Script tab"
below). A signal can still ask for a limit entry (its order type set to Limit, with a
limit price). In a backtest that entry waits at its price: a buy limit fills when a bar's low
touches it, a sell limit when a bar's high does, at the limit or at the open if the bar opens
past it. A limit fill pays commission only, no slippage and no spread, and if the market never
reaches the price there is no trade. The strategy's `OnOrderFilled` is told about each backtest
fill, so a position sizer that learns from fills, such as Kelly, starts from the first trade.

**The Pine Script tab** keeps your Pine strategies (scripts that call `strategy()`) and backtests
them over the bars on the chart. At the top is the **Saved Pine strategies** list; Up and Down move
through it, Home and End jump to the first and last, and choosing a strategy puts its source in the
**Pine Script source** box. Each is listed by the title its `strategy()` line gives; two with the same
title read "Breakout" and "Breakout (2)", and one with no title is "Untitled strategy 1". With nothing
saved the list says "No saved Pine strategies yet. Paste one below and press Save." Below the list,
**New** empties the box for a new strategy and **Delete** asks "Delete {name} for good? This cannot be
undone." with **Cancel** (focused) and **Delete {name}**. Choosing another strategy, New, or closing the
window while the box holds unsaved text asks "{name} has unsaved changes. Save it before opening
another strategy?" (or "before starting a new one?", "before closing?"; an unsaved new strategy is "The
Pine Script source"), with **Save and continue**, **Discard changes** and **Cancel**; Escape cancels.

Under the box, **Fill rules** chooses **TradingView's fill rules** (the default, matching its Strategy
Tester) or **This terminal's fill rules** (fills more like a live market: a stop fills at its price or
worse). Then **Check** (lists any problems by line and column, or says "No problems. This Pine strategy
can run."), **Save** (saves the box as it is, problems and all, as long as it reads as a strategy; you
hear "Saved {name}." or "Updated {name}." and focus stays on Save) and **Run backtest**. A backtest runs
the source in the box, saved or not, over every bar loaded on the chart; focus stays on the button,
which reads "Running backtest..." until it finishes, and then you hear one sentence, for example
"Backtest complete. 6 trades, 100.0 percent profitable, net profit 30.00, maximum drawdown 0.0
percent, as TradingView measures it." The capital, order size and costs come from the script's own
`strategy()` line, as on TradingView; the Builder's backtest settings do not apply. The **Results**
show Trades, Percent profitable, Net profit, Max drawdown, Profit factor, Bars
used, Tick size and the fill rules used, then any **Notes** (for example an entry skipped for "not
enough funds") and the **Trade Log** table, or "No trades.". Notes are not spoken, so when a run has
any, the sentence ends with how many: "... as TradingView measures it. 1 note." The note every run
carries, that live stops and targets are sent as market orders, is not counted. The backtest knows
the chart's symbol, so `syminfo.ticker`, `syminfo.currency` and `strategy.account_currency` read it, and
a request that names the chart's own symbol (`request.security("BTCUSDT", "D", close)` on BTCUSDT)
runs. A script that asks for its results in another currency, as most published strategies do with
`currency = currency.USD`, is not converted: on a USDT chart the note says "The script asks for
results in USD. The chart is priced in USDT, so results are in USDT. They are not converted." USD and
USDT count as different currencies. `strategy.account_currency` gives the chart's currency, not the
one the script asked for (TradingView gives the one asked for). Each bar of a backtest may take up to
5 seconds. A script that takes longer, loops without end or stops on an error stops there: the
sentence begins "Backtest stopped early on bar 8." instead of "Backtest complete.", its waiting orders
are cancelled, an open position is closed at the next bar's open (at that bar's close with
`process_orders_on_close = true`, exit reason "Script stopped"), and a note says why, for example "The
script stopped on bar 8: boom. Its open position was closed at the next bar's open." The results cover
the bars up to the stop. TradingView shows no results at all for a script that stops.

Three things to know. The terminal has no tick size for a symbol, so the tick is estimated from the
chart's prices (the most decimals any recent price shows) and the results say so. A version 6
strategy with no size given buys 100 percent of equity at the signal bar's close, so an entry on a
bar that opens higher can be skipped for "not enough funds"; set `default_qty_type` and
`default_qty_value` in `strategy()` to size it yourself. And the saved list lives in your Pine scripts
file beside your indicators and libraries; an older version of the terminal keeps working but drops
the list if it saves that file.

A script can read its own results while it runs, as on TradingView: `strategy.max_drawdown`, the
`strategy.avg_*` values, each trade's `max_runup`, `max_drawdown` and `profit_percent`, and the rest
of `strategy.*`. Under TradingView's fill rules they are measured as TradingView measures them, and
the Results' **Max drawdown** is TradingView's own, `strategy.max_drawdown_percent` and then the amount:
"Max drawdown, as TradingView measures it: 5.00 percent, or 50.00 in money". TradingView counts a dip inside a bar
while a trade is open. Under the terminal's fill rules it is the terminal's measure, taken at each
bar's close: "Max drawdown, including open trades", and the sentence ends "including open trades".
`close_entries_rule` "FIFO" (the default) and "ANY" are both followed.

**A running strategy belongs to the chart it was started on**: its venue, symbol and
timeframe. A strategy started on a Kraken BTCUSDT 1h tab is never run on a Bitstamp BTCUSDT
tab, or on a 15-minute BTCUSDT tab, and in Auto mode its orders go to Kraken even while another
tab is in front. On a tab in the background it reads closed bars only, as it does in front, and
signals at most once per bar. A strategy started on a blank chart runs on whichever tab is in
front.

### Background monitoring

Alerts and strategies on tabs you are not looking at, and on charts with no browser open at
all, are covered in the next chapter, *Monitoring When You Are Not Looking*. The short
version: two switches in Settings → General, "Keep watching other tabs" and "Keep
monitoring when the browser is closed", both off by default; background strategies announce
and never place orders; Ctrl+Alt+Shift+M reports the status of both.

### Custom indicators

When the built-in indicator set does not have the one you want, you can write your own. Press Alt+Comma for the **Custom indicators** window. If you can write a little C#, or you have a Pine Script indicator from elsewhere, you can add an indicator that behaves, and *sounds*, like any of the built-ins. Every saved or imported custom indicator is also in the Add indicator dialog (Alt+A) from then on, and after a restart: Pine scripts under the category **Pine Script**, C# indicators under **Custom**. You can also open the window with the toolbar's **Indicators** button, or from the Go bar: `SCR` opens the window and `PINE` opens it on the Pine Script tab. On the website the window is called **Pine Script indicators** and has Pine Script only, with no tabs: C# would run your own code on a shared server, so it stays in the desktop app (see The chart on the website, with or without an account). Every Pine script, on the desktop and the website, is held to the limits in Pine Script: limits.

**The two tabs.** The window has two tabs, **Pine Script** and **C#**, and both tabs are the same panel. The only differences are which saved indicators the list shows, the language the source is checked as, and a few words. Both panels stay in the window, so switching tabs keeps your unsaved edits; the one you are not on is hidden, so a screen reader does not see it, and the two never share element ids. The tabs are a tablist named "Indicator languages"; only the selected tab is a Tab stop, and Left, Right, Home and End move between them.

**The saved list.** At the top is the heading "Saved Pine indicators (N)" or "Saved C# indicators (N)" and a listbox containing one entry per saved indicator. With nothing saved, the list says "None saved yet. Paste a script below, or choose Import." Each entry says its name, then "not running" first when it cannot load, then where it is: "RSI Bands, not running, on 2 charts" or "RSI Bands, not on a chart". The list is one Tab stop; Up, Down, Home and End move the selection. Moving through the list never changes the source field. Enter, or the **Open** button beside the list, puts the selected indicator in the source field and says "Opened {Name}. {N} lines.". **New** empties the field for a new indicator. These four buttons, Open, New, Import and Export, are the group "Saved indicators actions".

- **Import** picks a file (Pine: `.pine` or `.txt`; C#: `.atpkg`), checks it and saves it at once, without touching the source field. C# asks first, because checking C# compiles it and runs it: "{Name} is C# code from outside the terminal. Importing it runs it now and each time the terminal starts, inside the script sandbox. Only import code you trust. Import and run it?" with the buttons **Import and run** and **Cancel**. Focus starts on Cancel; Cancel or Escape says "Cancelled. {Name} was not imported." and returns to Import. Pine imports do not ask. It joins the list, is selected and focused, and is in the Add indicator dialog from then on. It says "Imported {Name}. Now {N} saved. It is selected in the list.". A file whose source is already saved is not saved twice: "{Name} is already saved, so it was not imported again. It is selected in the list.". A Pine export whose id is already taken by a different source is a new indicator and gets a new id. A file with problems is not saved: its source goes into the field as a new indicator with the problems shown, and it says "Not imported. {N} problems. The first is on line L, column C. Its source is in the field as a new indicator. Press F8 to go to the first problem.". Import asks the unsaved question first only when the field is unsaved and the import will put a source into it, meaning a file with problems.
- **Export** downloads the indicator selected in the list (Pine: `.pine` text with its id line; C#: `.atpkg`) and says "Exported {Name}.". With nothing selected in the list it says "Choose an indicator from the list first.", or "Nothing is saved yet." when the list is empty (Open says the same).

**The source field.** One multi-line field, labelled "Source of {Name}" when an indicator is open, and "Source of a new Pine indicator" or "Source of a new C# indicator" when not. It has no spell check, no autocapitalise and no wrapping, so line and column match what F8 says. Tab leaves the field.

**Check, Save and Add to chart.** Under the field, the group "Indicator actions" has **Check**, **Save**, **Add to chart**, **Delete** and **View log**, the same row on both tabs.

- **Check** checks without saving. Pine parses and binds; C# compiles. It says "Nothing to check." on an empty field. On success it lists what it draws and says the pass sentence. A Pine script with problems says "1 problem. It is on line L, column C. Press F8 in the source field to go to it." or "{N} problems. The first is on line L, column C. Press F8 in the source field to go to it."; the Check result lists each problem by message, line and column with the source line. Activating a problem moves the caret there and says "Line {L}, column {C}. {message}". In the source field, F8 goes to the next problem and Shift+F8 to the previous one, saying "Problem {N} of {M}. Line {L}, column {C}. {message}". At the ends it says "Last problem." or "First problem." without wrapping; with no problems it says "No problems to go to.". F8 starts from wherever the caret is; if the source was edited since the last Check or no Check has run, it says "Check the script first." Editing the source after a Check clears the report and status silently. A Pine strategy says "Strategies are not supported yet."; a Pine script that draws nothing says "{Title} draws nothing. Nothing to add.". A script that draws lines, labels, boxes, fills between lines, polylines or tables passes, with or without plots, and its counts end with them, for example "draws lines and labels"; the Check result's list adds "listed in Script drawings, Alt+Y". C# Check results are spoken, as Pine's are.
- **Save** checks first. It says "Nothing to save." on an empty field. A script with problems is not saved: "Not saved. {N} problems. The first is on line {L}, column {C}. Press F8 in the source field to go to it.". A new indicator is added to the list and selected; an open one is replaced, keeps its identity and recalculates every chart it is on. The name comes from the script itself (Pine: `indicator("title")`; C#: `DisplayName`). It says "Saved {Name}. Now {N} saved." and, when it is on charts, adds "Updated on {N} charts." Saving keeps the script without putting it on any chart. The focus stays on Save.
- **Add to chart** saves, then adds to the focused chart, closes the window and says "Added {Name}: ...". Pine scripts with `confirm=true` inputs open the "Set Pine inputs" dialog first. When the script has inputs with `confirm=true`, the dialog shows only those fields and the note "The other {N} inputs use their defaults. Change them later in Properties." Enter adds from any field except a textarea, a select and a button; in a textarea use Ctrl+Enter. An invalid value says "Not added. {reason}" and stays in the dialog. Cancel or Escape says "Cancelled. {Name} was not added." and removes a newly saved script. Without a chart it says "Choose a chart first.".

**Delete.** Delete acts on the open indicator; on a new indicator it says "Save this indicator first.", and with an empty field "Open an indicator from the list first.". It asks inline before removing anything, with the buttons **Confirm delete** and **Cancel**: "Delete {Name}? This cannot be undone.". When the indicator is on charts it adds "It is on {N} charts: {list}. They keep it, marked not running."; the list names up to three charts, then "and {N} more". When the field has unsaved edits it adds "Your unsaved changes will also be lost.". Cancel or Escape says "Cancelled. {Name} was not deleted." and Escape here does not close the window. Confirm says "Deleted {Name}. {N} saved.". Its charts are recalculated so they show it is not running, and it leaves the Add indicator dialog.

**View log.** On the Pine Script tab, View log shows the messages written by `log.info`, `log.warning` and `log.error` for the indicator, newest first, with Time, Chart, Level and Message columns. Time uses the app's display time zone and date-time format. The "Show" list filters All, Warnings and errors, or Errors, and says how many entries are left, or "No entries at this level.". Clear log clears immediately and says "Log cleared. {N} entries removed.". Escape closes the log, not the window; View log on a log that is already open reads its summary again. On the C# tab it says "C# indicators have no log.".

**Unsaved changes.** The field is unsaved only when its text differs from what was last opened or saved. An unchanged field is never dirty. Open, New, Import (when it fills the field), or closing the window (Escape or Close) while it is unsaved asks inline first in a group named by its question: "{Name} has unsaved changes. Save them before opening {Target}?", "This new indicator has unsaved changes. ...", "... before starting a new indicator?", "... before importing {file}?" or "... before closing?". Each tab keeps its own unsaved text when you switch tabs; closing the window with unsaved text only on the other tab switches to that tab, says "Closing: the C# tab has unsaved changes." (or the Pine Script tab), and asks there, naming the tab: "RSI Bands on the C# tab has unsaved changes. Save them before closing?" or "The C# tab has a new indicator with unsaved changes. Save them before closing?". Cancel there says "Staying on the C# tab.". Discard changes on a close question really discards, so a cancelled second question does not bring the first tab's edits back. A new indicator is named by its language: "This new Pine Script indicator" or "This new C# indicator". The buttons are **Save and continue**, **Discard changes** and **Cancel**, and focus goes to Save and continue. Save and continue with problems does not continue: the question closes, the status says "Not saved. {N} problems. ...", and focus returns to the field. Cancel, or Escape, closes the question without changing anything and returns focus to the control that asked (Open, New, Import or Close; the field when Escape in the field asked).

**Keys and focus.** Alt+Comma opens the window on the tab used last (Pine the first time), with focus on the list, or in the source field when the list is empty so pasting costs no Tab. The Go bar's PINE command opens the Pine Script tab with an empty new indicator and focus in the source field; if the window is already open with unsaved Pine text, it keeps that text. Escape backs out of the innermost layer first (an inline question, the log), then asks about unsaved changes, then closes the window. After Import focus goes to the imported indicator in the list (to the field when it had problems). After Save focus stays on Save; after Delete it goes to the list (or the field if the list is now empty); after Open it goes to the field with the caret at the start and says "Opened {Name}. {N} lines.". Spoken results go through the app's speech (the Interface channel) and are also shown in the status paragraph, which is not a live region, so nothing is said twice.

**Pine Script.** The Pine Script tab runs **Pine Script v5 and v6 indicators**, including those that import a library you have added (see Pine Script: libraries). A script that draws lines, labels, boxes, fills between lines, polylines or tables shows them on the chart, and you can hear and list them (see Pine Script: what a script draws). A script that only draws, with no plot, can be added too. `request.security` and `request.security_lower_tf` work for the chart's own symbol, plain or Heikin Ashi, at any timeframe: the daily close on a 4-hour chart, or the 1-hour bars inside each 4-hour bar. A daily, weekly or monthly request, and any lower timeframe, is fetched from the chart's venue in the background (up to 5,000 bars); until it arrives the request gives no value, and the chart is calculated again when it does. A daily or longer request reaches back before the chart's first bar, so its averages are warmed up as on TradingView. An intraday higher timeframe (1 hour on a 15-minute chart, say) is built from the chart's own bars, so it starts at the chart's first bar and a smoothed value such as an RSI needs its usual warm-up from there. A script on a chart can also ask for **another symbol**, such as `request.security("ETHUSDT", "D", close)` on a BTCUSDT chart. The terminal looks for it on the venue a TradingView prefix names, if that venue is connected (`COINBASE:BTCUSD`), then on the chart's venue, then on every other connected venue (any venue set up to give bars, including the public crypto venues that need no key). A symbol is matched on its letters and digits, so `BTCUSDT`, `BTC_USDT` and `BTC/USDT` are one, but USD and USDT are different; `.P` looks in futures, and a stock exchange prefix such as `NASDAQ:` looks in stocks. Its bars are fetched in the background and lined up with the chart's bars by time; until they arrive the request gives no value. The first time a script reads another symbol you hear which venue answered, once per chart and symbol, for example "RSI compare reads ETHUSDT and SOLUSDT from Binance, and PEPEUSDT from MEXC, this chart's venue." A chart in another tab writes that sentence to the Journal (Ctrl+Alt+Shift+J) instead of saying it, unless the script named a venue and another one answered ("RSI compare asked for BTCUSDT on Bybit, but reads it from MEXC."), which you always hear. When you switch to that tab, you hear it once, after the tab's own announcement, as something earlier: "Earlier, RSI compare read ETHUSDT from Binance." If the switch also finds a new symbol, both are said together, the earlier ones first. Speech names two venues at most and says how many more there are; the Journal has every symbol, with the chart's name. If no connected venue lists it, the script stops and you hear where it looked, for example "request.security asked for DOGEUSDT. No connected venue lists DOGEUSDT: looked on MEXC (this chart's venue), Binance. Connect a venue that has it, or change the symbol, on bar 0." Another symbol is read on a chart only; a strategy or backtest that asks for one stops and says so. A request with `currency=` (another currency than the symbol's own) converts its prices, but not its volume, and `request.currency_rate(from, to)` gives the rate itself. The rate is the previous day's close of a pair found the same way as any other symbol: the pair written from-then-to (`USDTEUR`), then the other way round (`EURUSDT`, turned over), then as a forex pair (`FX:EURUSDT`). You hear which venue gave it, as for any other symbol. The first day has no previous day, so no value. If no connected venue lists a pair the script stops, for example "request.security asked for BINANCE:ETHUSDT in EUR. No connected venue lists a pair for USDT and EUR to convert with. Connect a venue that has one, or leave the currency out." The rates come from your venues, so they can differ a little from TradingView's. When you Check a script that reads other symbols or converts currencies, the sentence says so before "Ready to add.", for example "Compare, version 6 indicator: 1 plot, reads 2 other symbols, converts to EUR, listed under Other symbols and rates. Ready to add." The Check result then has an **Other symbols and rates** heading listing each symbol as the script writes it and each conversion, such as "Rates from USDT to EUR, read from a currency pair such as USDTEUR", followed by a note that each symbol comes from the first connected venue that lists it when the script runs. The list comes from a trial run with the inputs' default values, so a symbol chosen by an input you change is found later, when the script runs. The other `request.*` functions are named when you Check. An `alertcondition` is kept as a hidden, muted part of the indicator, and the alerts manager (Alt+J) offers it as an alert; so are a script's `alert()` calls, as "Any alert() call" (see Alerts). Anything not supported is named when you Check: "{name} is not available in the terminal yet." A script that imports a library you have not added says so at its `import` line, for example "The library TradingView/ta version 7 is not in your library list." A Pine *strategy* is refused here with "Strategies are not supported yet."; strategies are backtested on the Strategies window's Pine Script tab (Alt+S), and in the Strategy Lab, the command-line research tool in the project's repository. Paste a script, check it, then save or add it to a chart. A Pine export is a `.pine` text file whose first line carries the script's id, so pasting it back after a Delete reconnects saved layouts. A Pine script whose stored source cannot load is kept and marked not running, and the reason is said once at startup. A not-running entry is shown with ", not running" after its name.

**C#.** A C# indicator is a class implementing `ICustomIndicator`: an `Id` (a short stable code), a `DisplayName` (what you hear in the indicator list), the `ComponentNames` (one name per output line), the `DisplayTypes` (how each line is drawn and heard), a set of `DefaultParameters`, and a `Calculate` method that returns one array per component, each the length of the input. It may also declare `Causality` for each component. Leave it out and every component is Undeclared: drawn and heard, but never offered to a strategy. A component declared Causal is tested when it is registered, and a claim that turns out to read ahead is refused. Saving a C# indicator compiles it and takes its name from `DisplayName`; there is no Name field and no Active or Saved word. A C# indicator imported in an older version and never run is not run at startup: it shows as not running with "it has not run since it was imported. Open it and press Save to run it". Saved C# indicators are compiled and registered again at startup before the workspace is restored, so a C# indicator on a chart comes back after a restart. One that fails is kept, marked not running with its reason, and said once, as a Pine script is. The `.atpkg` format is a zip with `manifest.json` and `source.cs`; `.atpkg` import goes through Import, and the old legacy JSON paste box is removed.

**The sandbox, and one platform limit.** Compiling and running a custom script never endangers the rest of the terminal: the code runs in an isolated worker process with no file, network, or reflection access, limited to the charting and indicator libraries, and on Windows, Linux and the macOS web host that worker is additionally locked down by the operating system itself. The one exception is the **native Mac app**, which cannot start the worker, so C# indicators cannot be compiled there: the C# tab still works as a text editor, it just cannot run; use the Windows app or a web host (the macOS web host download included) for C#. Pine Script indicators are not compiled into code and do not need the worker, so they work everywhere the Custom indicators window does. On iOS, custom script imports are disabled: "Custom script imports are disabled on iOS. iOS does not provide a process sandbox we can run untrusted code in. Use the desktop build on Windows or macOS to import .atpkg files.". The full design is in `docs/SANDBOX_DESIGN.md`.

**The sandbox is required, not optional.** If the operating-system sandbox is missing, on Linux that means the `bubblewrap` package (the `bwrap` command) is not installed, the terminal refuses to run scripts rather than quietly running them unprotected, and the compile attempt reports exactly what is missing and how to fix it. On Linux, install your distribution's `bubblewrap` package and restart. If you genuinely want to run scripts without the OS sandbox (for example on a locked-down machine you fully trust), set the environment variable `ACCESSIBLETRADER_ALLOW_UNSANDBOXED_SCRIPTS=1`; the terminal will honour it, and it records a security event every time a script runs that way so the decision is never invisible.

### Pine Script: the Inputs tab

A Pine Script's inputs are its settings: a number, a checkbox, a list of choices, a colour, a
source, a timeframe, a symbol, a session, a price, a time or a block of text, with the names,
groups and tooltips the script gave them. They live on their own **Inputs** tab in Properties
(P). For a script with inputs that tab is first, named "Inputs (4)" for a script with four
inputs, and Properties opens on it; built-in indicators keep their usual tabs.

- **What you hear.** Each control is named by its input's title. A tooltip and a range hint
  ("From 1 to 50, step 1") are read with the field, not only shown on hover. Groups are
  fieldsets with a heading ("Average, 2 inputs"); inputs that share an inline id share a visual
  row but keep the script's order for reading and Tab. Choices of five or fewer are a radio
  group; more than five are a list. A timeframe list starts with "Same as chart", names its
  entries in words ("1 hour", "4 hours", "1 day") and has a "Custom, typed in the next field"
  entry; choosing it shows a text field straight after the list. Focus stays on the list, so
  press Tab to reach the field.
- **When a value is refused.** Validation runs when you leave a field or press Enter, never on
  every keystroke. An invalid field is marked invalid, its error is read first with the field,
  and the app says one sentence: "Length: must be between 1 and 50". A field that becomes valid
  clears its error silently. The messages are "must be a number", "must be a whole number",
  "must be between {min} and {max}", "must be at least {min}", "must be at most {max}",
  "cannot be empty", "use hours and minutes like 0930-1600", "use a date like 2026-12-22 14:30"
  and "use a timeframe like 60 or 1D". A file's step is a hint only and is never enforced.
- **Apply.** Nothing recalculates while you type. Save validates every active field first. If
  any field is invalid, nothing is applied, the dialog stays open, focus moves to the first
  invalid field and you hear one sentence: "Not applied. Length: must be between 1 and 50",
  with "and 1 more" when more fields are invalid. If it is valid, the dialog closes and, once
  the new values are in, you hear "{Name} recalculated." or the sentence saying where the
  script stopped. A script does not say "{Name} properties applied".
- **Not used right now.** An input the script marks `active=false` stays on the tab with the
  first line of its description "Not used right now.". Text fields are read-only and boxes and
  lists are disabled; its value is still saved.
- **Colour and opacity.** A colour uses the same named list and hex field as the rest of the
  terminal. When the script's default colour is not fully opaque, an Opacity field (0 to 100,
  percent opaque, named "{Label} opacity") is shown. When the default is fully opaque, a chosen
  colour is stored opaque and the description says "Opacity is not used by this script.".
- **Reset.** A Reset button appears after an input only when its value differs from the
  default, or while the field holds text that was refused. It says "{Label} reset to {default}"
  and puts focus back on the field (or the next input you can use, when that one is not used
  right now). "Reset all
  inputs" appears at the top of the tab when anything differs and says "2 inputs reset" ("1
  input reset" for one). Neither applies anything until you press Save. The built-in "Reset to
  Defaults" button works as before.
- **Time is in UTC. This is a known simplification.** A time input is shown and typed as
  `yyyy-MM-dd HH:mm` in UTC, with the hint "Date and time, like 2026-12-22 14:30, in UTC."; a
  date on its own means midnight UTC.

### Pine Script: what a script draws

Many TradingView scripts mark the chart with `label.new`, `line.new`, `box.new`,
`linefill.new`, `polyline.new` and `table.new`. The terminal paints them in the script's own
colours, in the script's pane, and reads them to you. They belong to the script: they are not
your drawings, are not saved with your drawings and go when the script is removed.

- **Names, not colours.** Each drawing is named by its kind and the order the script made it:
  "Label 3", "Line 2", "Box 1". Colour is never the only way to tell two apart.
- **Only closed bars are read.** A script can redraw on every price update while a bar forms.
  The chart shows what the script shows now, but speech, the list and the Object Tree read the
  drawings that stood when the last bar closed, so nothing is said and then taken back.
- **Arrowing.** With the script focused, a bar that has labels reads them after the value:
  "Label 1, Buy.". A label's shape (arrow up, flag) is said in words, and a label that moved
  with price on a later bar says "follows price".
- **The detail key** reads the bar's labels and, for each line and box that reaches the bar,
  its price and where the close is: "Box 1, 50 to 200, price inside".
- **Bar close.** A label made on the bar that just closed is said once, as part of that bar's
  narration. When a script labels most bars (more than 8 labels and more than a quarter of the
  closed bars), labels are not read at bar close; you hear once "Too many labels to read at
  each bar close. They are listed in Script drawings, Alt+Y." and the Object Tree row says
  "labels not read at bar close".
- **Script drawings (Alt+Y).** A dialog with one tab for each kind the script drew, named
  with its count ("Labels, 12"). Each tab is a table: labels newest first with their text
  (and "follows price" when they moved), bar and price; lines left to right with their price on
  the last closed bar ("not reached" when the line does not get that far), whether price is
  above or below, their ends and how far they reach; boxes with bottom, top, where price is,
  their ends, reach and text; polylines with their points and shape. No cell is left blank.
  Fills between lines are listed under Lines, and the tab says so: "Lines, 2, and 1 fill", or
  "Fills, 1" when the script kept no lines. If the row you are on goes away at a bar close (the
  script deleted that drawing), focus moves to the tab, or to the heading when nothing is left. Enter on a name takes the chart to that drawing's bar with the script focused, closes
  the dialog and reads the bar. A drawing off the loaded bars says "Line 1 is not on the loaded
  bars." and the dialog stays open. With more than one drawing script, a Script list at the top
  chooses which. Go bar: `DRAWN`.
- **Tables (Ctrl+Alt+T).** Opens Script drawings on its Tables tab. Each of the script's tables
  is a real table you can read cell by cell with your screen reader's table keys, merged cells
  included, captioned with where it sits ("Table 1, top right, 2 columns, 2 rows"). Cell
  colours are not read. On the chart the tables are drawn over the pane as TradingView places
  them; that copy is for the eyes only, its text is at least 0.75rem, and where a script's text
  colour would not read on the cell (TradingView's default black on the dark chart) it is drawn
  black or white instead. Go bar: `PTAB`.
- **The Object Tree (Alt+O)** says what each script drew straight after its name: "(drew 2
  lines, 12 labels)".
- **Simplified next to TradingView.** A curved polyline is drawn straight, label shapes are
  plain marks, and text uses the chart's font at the script's size. `text.format_*`, the
  `*_set_text_formatting` setters and `tile.*` are not supported; Check names them.

### Pine Script: libraries

A TradingView library is a script of shared functions that other scripts import, for example
`import LuxAlgo/MathHelpers/2 as mh`. The terminal cannot fetch a library from TradingView, so you
add its source once and every script that imports it runs.

- **Where.** On the Pine Script tab of Custom indicators (Alt+Comma), below the source field, is the
  section **Pine libraries**, with its count in the heading. It lists each library you have added:
  its import path, what it offers ("triple, method twice and type Pair") and which saved scripts
  import it, with the buttons **Open** and **Delete**. With none added it says "No libraries yet.".
- **Adding one.** Type the **Import path**, the author, the library's name and its version with
  slashes between (`LuxAlgo/MathHelpers/2`), paste the whole library script into **Library source**,
  and choose **Add library**. It says "Added LuxAlgo/MathHelpers/2." and clears the fields. If
  something is wrong it is said and shown under the fields, and focus goes to the field to fix: no
  path, a path that is not author/name/version, a source with a problem (naming its line and
  column), a script that is an indicator rather than a library, or a library whose title does not
  match the path ("This library is called Other, so scripts import it as cody/Other/1, not with the
  name MathLib."). TradingView's library rules are checked too: at least one export, a type for
  each exported function's parameters, and no function using a global that is changed with `:=`,
  is a collection or comes from an input.
- **A script that needs one.** When the script in the source field imports a library that is not
  in the list, a group above the fields says so ("The script above imports cody/MathLib/1, which is
  not in the list.") with a **Fill in** button for each path; it puts the path in Import path, says
  "Import path set to cody/MathLib/1. Paste the library's source." and moves focus to Library source. Check names a missing library at the `import` line: "The library
  cody/MathLib version 1 is not in your library list.". A problem inside a library is reported at
  the import too, with the library's own line.
- **Changing or removing one.** Open puts a library's path and source into the fields; change the
  source and choose Add library to replace it. Every saved script that imports a library is loaded
  again, and each chart using one recalculates: "Replaced cody/MathLib/1. 1 script that imports was
  loaded again; 2 charts recalculate.". Delete asks first, inline, naming the scripts that stop
  running until it is added again, with **Confirm delete** and **Cancel**. Those scripts stay on
  their charts, marked not running. If the fields hold a library source you have not added, Open and
  Escape warn once and act only when pressed again, so a paste is not lost. Escape cancels a
  Delete question before anything else.
- **Strategies.** The Strategies window's Pine Script check uses the same list, so a Pine strategy
  that imports a library you added checks without problems.
- **Limits.** Libraries live in your Pine scripts file, beside your scripts; an older version of
  the terminal keeps working but drops the list if it saves that file. Two different import paths
  are two different libraries, even with the same source. A library's own demo plots never run in
  the importing script.

### Pine Script: limits

A script that does too much is stopped with a sentence that names the limit and the line, and it keeps
its values up to the bar before. These are TradingView's limits, so a script that runs there runs here.
They apply on the desktop and on the website.

- **Time.** One bar may take 500 milliseconds of the computer's time: "RSI Bands stopped on 3 March: one
  bar took more than 500 milliseconds, probably a loop (line 12)." The whole history may take 5 seconds
  and a live update 100 milliseconds, as before. Only the script's own time is counted, so a busy
  computer does not stop a script a quiet one finishes.
- **Requests.** At most 40 different `request.*` calls (the same call with the same arguments is one
  request; currency rates count).
- **Plots.** At most 64 plot counts: candles and bars count 4, any other plot 1, and a colour that changes
  from bar to bar 1 more. Horizontal lines and drawings count nothing.
- **Memory.** A script may keep up to 128 MB from bar to bar: its variables and their history, arrays,
  maps, matrices, text and drawings. Past that it stops: "... at line 8: The script keeps more than 128
  MB of data from bar to bar." TradingView has a limit like this but does not say its size.
- **Sizes.** Text up to 1,000,000 characters, a map up to 50,000 pairs, a polyline up to 10,000 points.
  A matrix product too big to keep is refused before it is worked out.

**On the website** the server is shared, so a few more limits keep it fair, the same for everyone:

- Up to 50 saved scripts and libraries, each up to 200 kilobytes, and 5 Pine scripts on your charts at once.
  Past each you hear what to do, for example "You have 5 Pine scripts on your charts, the most the
  website runs at once. Remove one from a chart to add another."
- Scripts take turns to work out their history: a few at once for the whole website, one of yours at a
  time, each visitor in turn. When yours has to wait, the chart in front of you says "Waiting for the
  server: 2 scripts ahead of yours." Live updates (a new price, a bar closing) never wait.
- A script that works out its history more than 20 times in a minute (changing timeframe or inputs
  quickly, say) is slowed: "RSI Bands is slowed for 30 seconds because it ran too often. No action
  needed." Adding or changing scripts too often (each is checked first) says "You have checked scripts
  too often. Try again in 10 seconds." The Check button is not counted.
- When the server is very busy, every visitor's Pine scripts pause together. They draw nothing, and you
  hear "Pine scripts are paused on the website for now. They start again by themselves when the pause
  ends. You do not need to do anything." when one would have run, at most once a minute. When the
  chart comes back with one on it, "Resumed your last session" ends with "Pine scripts are paused on
  the website for now. They start again by themselves." While paused, adding or changing
  a script says "Pine scripts are paused on the website for now, so you cannot add or change scripts.
  Try again in a few minutes."

### The Strategy Lab

The Strategy Lab, the command-line research tool this project tests strategy ideas in, is not
part of the terminal or the downloads; it lives only in the project's GitHub repository. It runs
Pine Script strategies (scripts that call `strategy()`) the same way the Strategies window's Pine
Script tab does, and compares them with TradingView's results; the Custom indicators window takes
indicators only and says "Strategies are not supported yet." for a strategy.

---

## Monitoring When You Are Not Looking

Normally the terminal watches the chart in front of you. Two settings extend that: one to the
other tabs you have open, one to the time the browser is closed altogether. They are
different switches for different situations, and this chapter covers both, plus the rule that
decides how each announcement reaches you and the tray icon that drives the browser-closed
half.

### Where each announcement goes

The terminal decides how to tell you something by asking one question: **is this about the
chart in front of you?**

- If it is, it is spoken where it always was: through your screen reader, with its earcons.
  It is never also a system notification, because you are already being told. Minimising the
  browser does not change this; the page is still loaded and your screen reader still reads
  it.
- If it is not, it arrives as a **system notification**: a bar closing on another tab, an
  alert or a fill on a market with no tab open, and, once the browser is closed, every event
  there is. A notification is the only channel that can reach you when the words have
  nowhere else to go. It goes through your desktop's notification daemon on Linux (MATE, GNOME
  and KDE all show it and Orca reads it), the Action Center on Windows, Notification Center on
  macOS. On a machine with no notification tool at all, or when a notification is sent and
  does not arrive, the same sentence is spoken aloud instead.

One switch governs the second bullet: Alt+J → **Delivery settings** → **Events you cannot
see** → "Send me a notification". **It is on by default.** Beneath it sit **Shortest timeframe
to announce**, a floor so a one-minute chart does not become a notification a minute (it
covers bar closes and the narration ladder, never alerts or fills), and **Also speak bar
closes from other tabs**, off by default, which adds speech to the earcon a background tab's
bar close already plays, waiting for the current sentence to finish. A Renko tab announces the
bricks a close completed instead of the close, and nothing at all when it completed none.

Three things ignore all of this. Errors and order outcomes come through every mute and every
snooze, unless you turn on Event mute includes order outcomes in Settings → Speech, which
lets Shift+F2 and Shift+F3 silence order outcomes; errors always come through. The soundscape never mixes across tabs: playback, navigation tones and the
sonification bed belong to the focused chart only.

### Keep watching other tabs

By default only the chart on screen is live; switch from a Bitcoin tab to a gold tab and the
Bitcoin alerts and strategies go quiet until you switch back. Settings (F12) → General →
**"Keep watching other tabs"** lifts that. Every other open tab is then re-fetched on a
polling cadence (every 30 seconds by default; **Check every (seconds)** takes 10 to 600, and a
number outside that is set to the nearest end and said, as is an entry that is not a number), its indicators
recomputed, and its symbol-scoped alerts and running strategies evaluated on the fresh bars.
**"Live-stream other tabs"** keeps up to eight background tabs on real streaming data instead
of the poll where the exchange allows it. It is off by default because it spends your
provider's request budget, and it is a desktop and local web host feature; the hosted site
stays single-chart.

What you hear follows the rule above: a background tab's alerts and setups reach you at full
priority, as notifications prefixed with the symbol ("BTC/USD: crossed above 50,000"), and
its email, Telegram and webhook deliveries fire as if the tab were on screen. Two rules keep
it honest. An alert or strategy is evaluated by exactly one side at a time, the live pipeline
while its tab is focused and the background monitor the moment you switch away, so nothing
fires twice. And background strategy signals are **announce-only**: a strategy in Auto mode
speaks its setup from a background tab but never places an order there. Its managed exits
still run, because a stop that only works while its tab is on screen is worse than no stop.

Order placement is not the same as order watching. A chart you have a position or a resting
order on is watched whether or not this switch is on, across tabs, after the tab is closed,
and after a restart: a stop fires and a fill announces wherever you are.

### Keep monitoring when the browser is closed

On your own machine, the local web host is a server that outlives the browser tab. Settings →
General → **"Keep monitoring when the browser is closed"** puts that to work. It is off by
default.

**When you close the last tab, the terminal says so.** A notification arrives a few seconds
later: "The browser is closed. The terminal keeps running: alerts, order fills, bar closes and
narration for your saved charts arrive here as notifications until a browser connects again."
If the switch is off, the same notification says that nothing is being watched and names the
switch. A reload does not trigger it, and three tabs closed together produce one.

With it on and no browser connected, the terminal checks about once a minute and tells you
about:

- **Alerts.** Every alert that names a symbol and provider keeps evaluating; the watch list is
  your alert list. Indicator, point-of-control, trend, zone and condition-tree alerts are
  evaluated too, on a real chart the monitor rebuilds from your last saved session. The two it
  cannot watch are an alert scoped to "the current chart" (no symbol to fetch) and a POC alert
  on a chart with no profile; the terminal says so when you create one.
- **Order fills, stops, take-profits, rejections, cancels and replacements** on every venue
  you hold a key for with open work. Reported, never acted on: the monitor places, moves and
  cancels nothing.
- **Bar closes** on your saved tabs (up to eight), above the timeframe floor.
- **The narration ladder**, the same reading a bar close gets in the browser, for every series
  you flagged with N, in the same sentence as the bar close and led by the symbol: "BTCUSDT 4h:
  close … at …. {ladder} New bar: open … at …."

A saved tab on a timeframe the provider does not serve itself (24 minutes on Bitstamp, say) is
watched too: the monitor builds it from smaller bars. A tab whose feed has gone quiet is
reported on its own.

Bar closes and the ladder follow your **saved tabs**; alerts follow your **alert list**. Close
a tab and its bar closes stop being watched even if an alert on that symbol keeps firing.
Strategies are not evaluated with the browser closed at all.

If the monitor's own polling fails (a provider down, a bad key) it says so once, and again
when it recovers. The alert sound is replaceable: drop your own WAV at `sounds/alert.wav` in
the app-data folder. Pair the terminal with a systemd user service and it listens from login
to shutdown.

**Ctrl+Alt+Shift+M** speaks where things stand (so does the **Speak status** button in the Background monitoring group of Settings → General): which of the two switches is on, which tabs
are watched and how fresh their data is, how many alerts and strategies are armed, and
whether anything will be watched once the browser is closed.

### The system tray icon

On a local machine the terminal puts an icon in the system tray (the notification area). Its
accessible name carries the unread alert count ("Accessible Trade Terminal — 3 new alerts")
and its menu, which your screen reader navigates like any menu, has seven items:

- **Restore workspaces to browser** reopens the terminal in your browser; the session resumes.
- **Show recent alerts** speaks how many are waiting and opens a plain page where each alert
  has Mark as read and Dismiss, plus Mark all read. Bar closes and narration that happened
  while you were away are not filed here; the alerts are.
- **Silence alerts and bar closes for 30 minutes** quietens alerts, bar closes, the ladder and
  the monitor's own reports. **Order fills, stops and take-profits always come through.**
  Alerts keep being evaluated and still reach your email, Telegram and webhooks. The item then
  reads "Resume alerts and bar closes" with the minutes remaining.
- **Connection status** speaks whether monitoring is on, how many alerts are armed and unread.
- **Copy terminal address** copies the local URL for another browser or device.
- **Turn background monitoring on / off** is the "Keep monitoring when the browser is closed"
  switch, reachable without a browser. It is not the "Keep watching other tabs" switch.
- **Exit terminal** shuts the server down.

On Linux the tray uses the freedesktop StatusNotifier protocol and its menu is exposed to your
screen reader; on Windows it is the standard notification-area icon; on macOS the web host
provides the actions but no icon. If your desktop cannot host a tray icon the monitoring above
still works.

### The native apps

The Windows app has no browser to close, so its equivalent is the window. Closing it with the
X or Alt+F4 **minimises to the notification area by default** and a notification confirms the
terminal is still running; from then on every event, including the focused chart's bar close,
arrives as a notification because nothing is being read aloud on screen. Restore or Quit from
the tray icon. Settings → General → **Minimize to tray on exit** turns this off, from when you
save Settings. This path is
built and tested in code but has not yet been run on a Windows machine.

The native apps have **no headless monitor**: with the window open they watch the focused
chart and, with "Keep watching other tabs" on, the other open tabs, and nothing else. An alert
on a symbol with no tab open is watched by nobody in the Mac app, and the Mac app
has no tray and no minimise-to-tray. For browser-closed monitoring, run the local web host.

The website runs none of this and never shows a tray. It is a paper-only terminal; with the
browser closed, it keeps filling the paper orders of every signed-in account and checking the
alerts of one with a confirmed address (see *Alerts*); a guest's work runs only while the chart is
open.

---

## Customizing

The terminal is meant to be shaped to how you work and what you can hear. This chapter
covers the three places you do that shaping: the settings dialog for global
preferences, the sound designer for the audio palette, and tabs and workspaces for
arranging and saving your charts.

### Settings

Press F12 for the settings dialog. It has up to twelve tabs: **General, Speech, Narration,
Sonification, Braille, Appearance, Keyboard, Plugins, License, Donate, Updates and About**.
In the desktop app you have all twelve. In a browser the Braille tab is absent, because a
Dot Pad connects to the machine running the terminal, never to the viewer's browser. On the
website, Plugins and Updates are absent too, so there are nine. Left and Right arrows move
between them, and a **Search settings** box at the top jumps to any setting by name.

**Save is what saves, and Escape is Cancel.** Every control in this dialog holds your change
until you press Save; Save writes them all at once and says "Settings saved", and Cancel — or
Escape, or a click on the backdrop — drops them all and says "Settings discarded". You can
change your mind about anything in here without consequence, and you never have to wonder
whether a box you ticked and then thought better of has already taken effect.

There is one deliberate exception, on the **Appearance** tab. The theme, the text size and the
visual accommodations (chart formations drawn, visual earcons, colour-vision-safe colours,
hollow up-candles) apply the *moment* you pick them, because a visual setting you cannot see
while you decide is a setting you cannot judge. Cancel restores them as well, and says
"Settings discarded. Appearance restored" so you know it did.

**Speech** and **Narration** are split by a rule worth learning, because it tells you which
tab to go to without hunting: **Speech is how the terminal says what you asked for, and
Narration is what it says when you pressed nothing.** So Speech holds whether it speaks
timestamps and when, whether it reads column headers, the order it reads a value and its
name in, and which voice talks on this device — every one of them a change to the answer you
get back from a key you pressed. Narration holds the three things that speak on their own:
the new-bar announcement, signal narration on a bar close, and narration during playback.

Two settings you might expect on Speech or Narration are on **General**, under *Analysis*:
**Describe candle patterns** and **Describe chart patterns**. Neither belongs to a single
trigger — each changes what the arrow keys say *and* what a bar close says *and* what
playback says — so filing either by trigger would put it on a tab whose rule it breaks. They
are filed by what they are, an analysis the terminal either performs or does not, and they
sit next to each other because that adjacency is what makes the difference between them
legible: a **candle** pattern is one to three bars (engulfing, harami, doji, hammer), a
**chart** formation is tens of them (double top, head and shoulders, triangle). Both answer
to "narration" and "speech" in the settings search box.

**Sonification** mirrors F3 and holds the sound theme, the sound-under-the-mouse option and
the two **earcon families** described below.
**General** is where you switch **paper trading** on and choose what the quick-trade
risk percentage means, plus the session resume, the two background-monitoring switches,
the tray behaviour on Windows, the touch toolbar, analysis (the two pattern switches),
magnet snap, the panning step, a CSV export — and the
**factory reset**, below. **Braille** enables the tactile display. **Appearance** is the
theme — most relevant to a sighted collaborator looking over your shoulder — and the
visual accommodations. What can be shared, and how, is under *Sharing your setup* below. **Keyboard** rebinds any command, and those rebinds save
the moment you make them, the one exception to the Save rule. Press **Rebind** on a row, then
the new key or chord. Escape or Tab cancels without changing anything.

**Every setting, by tab.** These are the names the **Search settings** box knows them by; type
any part of one to jump to it.

- **General:** Paper trading; Dead-man's switch and Dead-man's switch seconds (Hyperliquid);
  Quick trade sizing; Reset paper account; Reset all settings to defaults; Resume last session
  at startup; Keep watching other tabs, Check every (seconds) and Live-stream other tabs; Keep
  monitoring when browser closed; Minimize to tray on exit (Windows app); Touch toolbar;
  Describe candle patterns; Describe chart patterns; Magnet snap; Snap swing points to the
  wick; Panning step; and Export CSV.
- **Speech:** Chart speech and narration (F2); Speak timestamps; Speak the time; Speak the date
  on every bar (off); Times of day are read in; 12-hour clock with AM and PM; Announce other
  markers on the bar while navigating; Announce nearby levels while navigating (on); Describe
  how markers and lines are drawn (off); Say emoji names in scripts (on); Speak values as; Read
  column headers; Speech output on this device; Event mute includes order outcomes (off).
- **Narration:** Announce new bars; Narrate signals on bar close; Narrate candle patterns as
  they form; Narrate chart patterns as they form; Narrate indicator signals as they form;
  Narrate during playback; Speak time landmarks during playback; Market events on the chart and
  its six kinds, Sound on event bars and Countdowns before events; Headlines level and Include
  news wire stories; Pulse: crypto change measured from; Offer a catch-up when I come back.
- **Sonification:** Sonification enabled (F3); Sound under the mouse; Tick other markers on the
  bar while navigating; Sound theme; Market earcons; Interface earcons.
- **Appearance:** Theme; Draw chart patterns; Draw day separators (off); Draw headline markers
  (on); Visual earcons; Color-vision-safe chart colors; Hollow up-candles; Toolbar captions;
  Text size (85 to 175 percent); Status line background; Trade status bar; Each trade shows.
- **Braille:** Braille display. **Keyboard:** every shortcut. **Updates:** Check for updates
  now and Check for updates automatically.

**Plugins** (on your own computer only; the website has no plugins tab) is where you choose
which add-ons from other people may run. A plugin is a file named
`AccessibleTrader.Plugins.Something.dll` that you put in **your plugins folder** (the tab
shows its path, with a Copy button). The terminal does not run one until you have trusted
it. At startup it tells you which it skipped: "1 plugin was not loaded because you have not
trusted it: AssetFeed. To trust it, open Settings, Plugins tab." It comes after any warning
about unreadable settings files, and it is not held like an error: your first key press
interrupts it, and the same list is always in the Plugins tab.

**Read this before you trust anything.** A plugin is a program. Once trusted it runs inside
the terminal with your access: your files, your saved exchange keys and the network. The
terminal cannot hold a plugin back once it runs, so trust only plugins from people you
trust. Each plugin's row shows its **SHA-256 fingerprint**, a long string of letters and
digits that changes if even one byte of the file changes. If the author published the
fingerprint, compare the two (Copy puts it on the clipboard); if they differ, do not trust it.

Plugins waiting for you are under **Not loaded: waiting for your trust**. **Trust** asks
first; **Confirm trust** moves the plugin to **Trusted by you**, and focus goes with it to its
**Stop trusting** button. **Stop trusting** needs no confirmation; the plugin leaves the list and focus goes to the "Trusted by you" heading. Either change takes effect when you **restart the terminal**, and the
tab says so until you do. A changed file is a new fingerprint: when a plugin updates, it is
refused again until you trust the new version, and the tab notes that it is a new version of
one you trusted. Your choices are kept in `plugins_trusted.user.manifest`, beside the plugins
folder, and need no administrator rights. Trusting this way is not part of Save and Cancel:
it is written the moment you confirm.

The environment variable `ACCESSIBLETRADER_ALLOW_UNVERIFIED_PLUGINS` turns the check off for
every file. It is meant for plugin developers. If it is on, the terminal warns you at every
start and names each plugin it loaded without a check; turn it off and trust plugins one at
a time instead.

**Plugins made by other people.** One is listed so far. **AssetFeed**, made by the company
AssetFeed and not by the Accessible Trader developer, adds daily charts of how much people are
talking about a stock or coin online and in what mood: mood, mentions and buzz. It needs your
own AssetFeed key, saved in API Keys (Alt+K). A free key gives about the last 7 days, about a day
behind; a paid key gives real history. Each day's value appears on the day AssetFeed published
it, not the day the talk happened, so nothing looks ahead, and the date you hear when you arrow
is the publish date. Get it, with install steps, from
`github.com/assetfeed/accessible-trade-terminal-assetfeed`. The fingerprint of version 0.1.0 is
`ba9ba3a182c1b7a7d067ad1693f1e879d6756f8d6d42f3805d47a66524c126a5`. Its code was read before it
was listed: it sends your key, the symbol and the number of days to AssetFeed's own server and
nothing else. The terminal does not enforce that, so, as with any plugin, trust it only if you
trust its maker. Questions about the data or the key go to AssetFeed.

**Donate** lists the ways to give to the developer. Under **Cash and card** are Cash App and
PayPal; under **Crypto** are Bitcoin, one address for Ethereum, Arbitrum, Base and BNB Smart
Chain, Solana, XRP, Kaspa and Bittensor. Each address is a read-only field, so you can check it
character by character with your screen reader's review cursor or a braille display, and has
a **Copy** button beside it, so you never have to type one. Send only the coin named on a row,
on the network named there.

**Account** (on the desktop terminal only) signs this computer in to your accessibletrader.com
account. You need it to share a chart from the app; see "Sharing from the desktop app" under
*Shared charts and remote assistance*. It is on the desktop terminal, not on the website's terminal.
**Sign in** opens your browser to finish; **Sign in with a code** speaks a short code,
letter by letter, that you type at the address shown, on any device where you are already signed
in, and **Copy code** puts it on the clipboard. **Cancel sign-in**, Escape, or closing Settings
stops a sign-in that is waiting and says "Sign-in cancelled." Once signed in, the tab says "Signed in
as" and your display name, and **Sign out** takes this computer off your account. Every line is
said once. If you sign out while offline, the device stays listed on your account page until you
sign it out there. If you sign this computer out from your account page (or your password changes),
the app says "You were signed out on the website. Sign in again in Settings, Account." A dropped
connection never signs you out. The list of computers signed in to your account, and how to sign
one out, is under *Your account on the website*, "Signed-in devices".

#### Updates

A copy of Accessible Trader you downloaded from the website or GitHub keeps itself current.
The website and a copy run from source never update themselves and have no
Updates tab.

**When it checks.** At startup and then every hour, the terminal reads a small file on
accessibletrader.com that names the newest release. Only full releases are offered, never
test versions, and each new version is announced once. The check sends your version number,
which kind of download you have and, like any web request, your IP address. When a newer
version exists, the terminal also fetches that version's signed file list from GitHub, where
the downloads are kept.

**What you hear.** A short chime, the **Update** sound in the Sound designer. It is an
interface earcon, so the Interface earcons switch and Shift+F3 silence it.

**The update window.** (The version numbers here are examples.) If the terminal is open, the **Update available** window opens with
focus on its heading: "Accessible Trader 2.22.0 is available. You have version 2.21.0.", a
link "Release notes for 2.22.0 (opens in browser)", and three buttons:

- **Download update** downloads the new version, checks it, then asks in the same window:
  "Install Accessible Trader 2.22.0? The terminal will close and open again. Your session and
  open orders are kept." with **Install now** and **Cancel, do not install**.
- **Not now** closes the window. That version is not offered again until you restart the
  terminal.
- **Skip version 2.22.0** stops offering that version. A newer one is offered as usual.

While it downloads you hear "Downloading Accessible Trader 2.22.0." and then 25, 50 and 75
percent. **Close update window** closes the window while the download carries on; the Updates tab
shows it. Escape steps back from the install question, and from the first view it means Not
now. Keys are ignored for a moment after the window opens, so a key you were already pressing
cannot choose a button.

The window never opens on top of your work. While a text field has focus, another dialog is
open, or you pressed a key in the last 2 seconds, it waits and says once "It will open when you
close this dialog." or "It will open when you finish typing."

**If no browser is open** (the web host running in the background), you hear the chime and get
one desktop notification: "Accessible Trader 2.22.0 is available. Open the terminal to install
it." The window opens the next time you open the terminal.

**Safety.** The download is checked against a signed list of release files and its SHA-256
checksum before anything is installed. A file that does not match is thrown away and nothing
is installed.

**How each copy installs.** The Windows installer copy runs its setup silently. The Windows and
Linux folder copies and the web host copies replace their own files and start again. The Mac
app cannot replace itself, so on a Mac the button is a link, **Open download page (opens in
browser)**, and you install the new version by hand.

**After the update.** A browser tab you had open says the connection was lost, then "Updated
to version 2.22.0. Reloading.", and reloads by itself; it does not tell you your session ended.
When the terminal is back you hear "Accessible Trader 2.22.0 is installed." If the update did
not finish you hear "The update to version 2.22.0 did not finish. Version 2.21.0 is still
installed. Choose Download update to try again." Other failures are said in plain words, for
example "There is not enough free disk space for the update. Nothing was installed. Free some
space, then choose Download update to try again."

**The Updates tab** (Settings, between Donate and About) shows your version and which download
you have, when it last checked and what it found, and:

- **Check now**.
- Under **Available version**, when there is one: **Download and install** (on a Mac, **Open
  download page**), **Skip version** or, once you have skipped one, **Stop skipping**, and the
  same **Install now** and **Cancel, do not install** question.
- **Check for updates automatically**, on by default. Turn it off to stop the hourly checks;
  Check now still works.

Install now waits while you have unsaved changes on other Settings tabs, and says "Save or
cancel your settings changes first."

**Save and Cancel.** The dialog commits when you press **Save**, and only then. **Escape,
the Cancel button and a click outside the dialog all discard** — that is the rule everywhere
in the terminal. A few controls still take effect the
moment you change them, and each of them says so as you do: the theme picker, text size and
the visual accommodations (previewed, and put back on Cancel), the paper-account reset and
the factory reset (commands, not edits), keyboard rebinds, and trusting or no longer
trusting a plugin.

#### The two earcon families (Sonification tab)

Earcons — the short tones that stand in for a sentence — come in two families, and each has
its own checkbox under **Shift+F3**, which remains the single mute over both.

- **Market earcons** are the ones about the market: an alert firing, a new bar opening, a
  strategy setup arming or reaching its entry.
- **Interface earcons** are the ones about the terminal: the edge of the chart or of a series,
  a mode toggled with F2 or F3, an action that succeeded or is being retried, the connection
  changing state.

Both start on. They are worth separating because they fire at wildly different rates for wildly different reasons:
the boundary tone sounds on *every further arrow press* at the edge of a chart, and a setup
bell might fire twice in a session, so you may well want the first quiet and the second
kept. Every interface earcon is also **spoken**, so turning that family off
costs you the beep and nothing else.

**Neither switch reaches error tones or order outcomes** — a fill, a stop, a take-profit, and
every error. Those sound with both families off *and* with Shift+F3 muted, unless you turn on Event
mute includes order outcomes in Settings → Speech; then Shift+F2 and Shift+F3 silence
order outcomes too. Errors always sound; a serious error is one steady low tone in the centre. There is no
compensating channel for an error you cannot see, and money moving is neither a market
observation nor an interface confirmation.

#### Factory reset (General tab)

"Reset all settings to defaults" arms a confirmation the same way the paper-account reset
does, and for the same WCAG 3.3.4 reason. It puts back to shipped defaults: every setting in
this dialog, every keyboard rebinding, your own themes, your sound patches and earcon
assignments, and the colours and sounds you gave individual indicators.

**It keeps your API keys, your paper trading account and its history, and your saved
workspaces**, and the confirmation says so — because "all personalization will be lost" is a
sentence most people will read as "including my broker logins", and being wrong about that in
the frightening direction is what stops someone using a button they need. Your keys are
credentials rather than preferences and nothing on this machine could rebuild them; the paper
account is a trading record with its own reset a few rows above; your workspaces are documents
you named and can delete by name.

Every part of the reset is attempted even if one of them fails, and you are told how many
failed rather than simply "done" — a reset that stopped at the first problem would leave you
with a keyboard from one era and preferences from another and no way to tell which. Restart
the terminal afterwards so every part of it re-reads the defaults.

#### The Narration tab

"What the terminal says on its own, without you pressing anything." The switches below. Most are
**on** to begin with, and that is not the terminal being chatty at you: none of them lets
anything new through on its own. Signal narration only ever speaks about series and
components you flagged yourself with N, so on a chart where you have flagged nothing it has
nothing to say; and playback narration is on because it is what the terminal already did.

- **Announce new bars** — the rolling "BTCUSDT 1h: close … New bar …" heartbeat of the live candle. It
  also gates the two forming-bar switches below.
- **Narrate candle patterns as they form** (on) — "hammer forming", spoken as the live bar
  changes shape, debounced to one announcement per change. Needs "Describe candle patterns"
  on General, and N on the candles.
- **Narrate chart patterns as they form** (off) — a double top or triangle while it is
  still building, with the level that would confirm it, once per formation. Off because it
  is a new occasion to speak.
- **Narrate indicator signals as they form** (off) — a heads-up before the close. A dot, arrow
  or cross that appears on the bar still forming, on an indicator under N on any open chart tab
  (the one you are on and the ones behind it), is spoken once it has stayed 3 seconds: "BTCUSDT 1h, Cipher B forming: Bull Signal at 64,210."
  Each line starts with the chart it is about. If it goes away and stays away 3 seconds you hear
  "BTCUSDT 1h, Cipher B Bull Signal gone." One that comes and goes
  faster is never spoken. At the close, the ladder reads the ones that confirmed as usual, and
  "BTCUSDT 1h, Cipher B Bull Signal did not confirm." is added for one you were told about that is not on the
  closed bar. Marks painted in hindsight (a cycle low, a swing) are not included: they are never
  on the forming bar. Needs "Narrate signals on bar close". The 3 seconds are counted on price
  updates, so on a very quiet market the words can come a little later. A background tab's
  forming bar is checked about every 2 seconds rather than on every price update, so its lines
  can come up to 2 seconds after the focused chart's would. Background tabs do not need "Speak
  bar closes on background tabs": that switch is for the close itself. A Renko or point-and-figure
  tab in the background is left out; its news is the bricks a close completes. When you switch to
  a tab, the focused chart takes over and starts that tab fresh, so a signal still forming there
  can be said again after its 3 seconds.
- **Narrate signals on bar close** — the master switch over auto-narration. N chooses *which*
  series and components speak; this decides whether any of them do. Turn it off for an hour of
  quiet without having to un-flag six indicators and then remember which six they were.
- **Narrate during playback** — the master switch for everything playback says beyond its
  own start, pause, speed and finish confirmations: the date or hour as the tones cross each
  boundary, the signals your narrated series print, and any chart formation that resolves.
  Off leaves playback as pure tones.
- **Speak time landmarks during playback** — the date or hour alone, on by default and
  subordinate to the switch above. It is the only thing that says where in time the tones
  are, and it is also a calendar read to you every few seconds; turning it off keeps the
  signals and the formation outcomes and stops the dates.
- **Market events on the chart** (off) — CPI, the jobs report, PPI, GDP, Fed decisions, options
  expiries, US market holidays and Bitcoin halvings, said on the bars they happened on. Its
  **Level** setting (off, important only, important and medium, all) gates the six kind boxes:
  Economy, Fed, Expiries, Holidays, Bitcoin halvings, and Company earnings, on that company's
  charts. Below them are **Countdowns before events**, **Sound on event bars** and an **Update
  release dates now** button. Figures, a FRED key for live dates and PPI, and the landing bell
  are described under *Reading the Chart → Market events on the chart*. Off by default so a new
  chart stays quiet.
- **Headlines** — **Headlines level** (off by default) and **Include news wire stories**. They
  are described under the *Headlines* sections of *Reading the Chart*.
- **Pulse: crypto change measured from** — **Midnight UTC** (default) or **Last 24 hours**. Chooses
  where Alt+P measures a Bitcoin or Ethereum change; stocks, indices, forex and commodities always
  use the previous session's close. The list itself is the watchlist named Pulse (Alt+M); see
  *Reading the Chart → The market pulse (Alt+P)*.
- **What changed** — **Offer a catch-up when I come back** (on). See *Reading the Chart → What
  changed (Alt+U)*.

Email, Telegram and webhook delivery details are not here: they are in the alerts dialog
itself (Alt+J, then **Delivery settings**), next to the alerts they deliver, so you can define
a destination without leaving the alert you are writing.

#### Appearance and the theme editor

The appearance section is easy to skip if you never look at the screen, and worth a
minute if you sometimes do, or if anyone ever looks at your screen with you.

A theme covers the **whole window**, chart and chrome together, so switching one never
leaves a themed chart sitting inside a fixed grey frame. **Classic** is the default.
**Blackout** is pure black with white text, for OLED panels and for anyone who finds any
lit background tiring; **High Contrast Dark** and **High Contrast Light** are the two
built for maximum separation. **Paper** is a real light theme — warm off-white, near-black
ink — meant for daylight, projectors and printing. **Steel Gray**, **Amber CRT**, **Walnut**,
**Midnight Blue**, **Soft Dark**, **Solarized** and **Braille Optimized** fill in the rest. The high-contrast pair are
deliberately *not* the default: they are accessibility tools, and greeting every new user
with black-and-white made a finished application look like a debug harness. They are one
setting away and unchanged.

Beyond picking one, three buttons open the theme editor and mean what they say. **New
theme** starts a raw theme from a plain scheme — black chart, green rising candles, red
falling candles. **Clone theme** copies whichever theme the picker shows, built-in or your
own, into a new theme you can rename. **Edit theme** changes one of your own themes in place;
on a built-in it stays where it is and tells you why ("Built-in themes can't be edited. Use
Clone to make your own copy.") rather than vanishing. Whichever way in, you get all 33
colours the application can draw, grouped into sections you can jump between with your
screen reader — top bar, chart area, candles, overlays, bottom bar, dialogs, text. The chart
background and its gradient are the **Chart top** and **Chart bottom** colours there, and a
**Blend into one gradient** group at the top of the editor colours the toolbars, chart and
footer as one fade from a top colour to a bottom colour, six fields at once, each of which
you can still change or revert afterwards. Each colour is picked from a named list or typed
as hex in the field beside it, and carries a description of what the colour actually affects,
because "gridlines, minor" means nothing on its own. Every change is announced as you make it,
for example *"Rising candle set to #26A69A."*, so you know it took without needing to see it.
Where two colours you have chosen are too close to read against each
other, the editor **says so inline and leaves them alone**; it never quietly corrects your
choice. **Reset all** returns to the base theme, and **Save and use** keeps your version as a
named theme of your own, which saves and loads as text you can send to someone else.

**Delete theme**, beside the picker while one of your own themes is chosen, asks first: it
says *"Delete the theme Mine? It cannot be undone, and Cancel in Settings does not bring it
back. Confirm delete, or cancel."* and moves you to **Confirm delete**. **Cancel** beside it, or
Escape, keeps the theme and puts you back on Delete theme.

Every colour belongs to a theme: to change one, Clone the theme you use and set it in the
editor.

A new chart is candles, volume and price, and nothing you did not put there. Market Structure
(swing highs and lows) is an indicator like any other: add it from the indicator list on the
charts where you want it.

**Visual accessibility options.** Under the theme, the Appearance tab carries a group of
visual accommodations. All of them except Draw headline markers are **off by default**: the terminal presents itself
audio-first, and these exist for users who want a visual channel too. Each applies
and saves the moment you toggle it:

- **Draw day separators** draws a dotted line where each new day starts, on charts whose
  bars are shorter than a day, at midnight on your clock (see "Session levels").
- **Draw headline markers** draws a small triangle under each bar with a headline, solid
  when one is important and hollow otherwise. It is on by default. Headlines are spoken
  either way.
- **Visual earcons** mirrors every sound cue — order fills, stops, take-profits,
  setups, errors, new bars, connection changes — as a brief on-screen badge naming
  the event, for deaf and hard-of-hearing traders or anyone working with the sound
  down. Each event fades in and out once; nothing ever flashes repeatedly.
- **Color-vision-safe chart colors** replaces the red/green up-down convention with
  blue for up and orange for down on candles and direction-coloured bars — the two
  hues remain distinct with deuteranopia or protanopia. While on, it deliberately
  overrides any per-indicator direction colours so one switch covers the whole chart.
- **Hollow up-candles** draws rising candles as outlines and falling candles filled,
  making direction readable by shape alone, with any colours.
- **Toolbar captions** puts a text label under every toolbar icon. Off by default
  because the captions cost the chart a third of its height on an ordinary window;
  the spoken name and the hover tooltip are the same either way.
- **Trade status bar** shows your open positions in a strip at the bottom of the window,
  below the indicator bar: one item per position, like "BTCUSDT Kraken Futures isolated 5x
  long, up 14.3%", in green when it is up and red when it is down. **Coloured blocks** (the
  default) puts each in a filled block; **Outlined, theme text** keeps the text in your theme's colour
  with a green or red edge; **Off** hides the strip. Beside it, **Each trade shows**
  chooses the percent, the amount, or both. The words always say "up" or "down", so the
  colour is never the only signal. See *Your open trades at a glance* under Trading.

The same group holds a **Text size** selector (85% to 175%) that scales the
interface text throughout the terminal — browser zoom still works on top of it. And
at the top of the whole dialog there is a **Search settings** box: type a word
like "speech", "theme", or "alerts" and matching settings are listed with the tab
they live on; choose one and the dialog jumps there and focuses the control, so you
never need to remember which of the tabs holds a setting. Once you stop typing for half a
second, the number of matches is said ("3 matching settings.").

Two further accommodations need no switch at all: if your operating system or browser
is set to **reduce motion**, the terminal's animations and transitions are disabled
automatically; and on touchscreens, buttons and tabs enlarge automatically to
comfortable touch sizes. On high-resolution screens the chart image itself
renders at your display's native pixel density, so candles and axis text are sharp
rather than softly upscaled. During playback, the highlighted bar on screen follows
the audio bar for bar, so a sighted companion can watch what you are hearing.

### The sound designer

Two layers of audio control sit underneath settings. The first is each indicator's
properties dialog (P). Its **Sonification** tab has an **Acoustics** section for the
component you pick there, and at the top of it a **Sound Patch** dropdown chooses the
voice that component plays — any built-in patch (the bells and more) or any patch you
have made yourself — with a ▶ Preview button beside it to hear it. The second and third
dropdowns adapt to what the component actually is: price bars get **Green
(bullish)** and **Red (bearish)** patches so rising and falling bars can sound
different; zero-anchored histograms and areas get **Positive** and **Negative**
patches split at their baseline; and bounded oscillators like the RSI get
**Above midline** and **Below midline** patches split at the middle of their
range (RSI 50). Plain lines show only the single patch. Whatever patch you
choose, the overbought/oversold **zone texture** from the Reference Levels
section still plays on top — a patch changes the instrument, never the zone
cue. Leave a patch
unset and the older manual controls — waveform, noise, volume — take over as a
fallback, and "Save as Defaults" still makes your choices stick for the next
indicator of that type.

**Pitch follows** decides what moves a component's pitch. **The value** raises the pitch
as the component rises in its pane. **Up or down** plays one tone for up and another for
down. **The candle** follows each candle's open and close. **Nothing** holds the base
frequency. To hear the candle bodies climb and fall with price, set the body to The value.
On the price pane that pitch is relative to what is on screen, so it shifts when you pan
or zoom. Wicks keep their fixed high and low tones and do not offer the choice.

The second layer is the **sound designer**, opened with Alt+W, where the patches
themselves are built. It is a general-purpose patch workbench. A single patch can stack several **oscillators**, each with its
own waveform (sine, square, sawtooth, triangle, or noise), level in the mix,
frequency ratio (a harmonic multiple of the patch's base pitch — 2.0 is an octave
up), and noise blend and noise colour (pink, white, or brown); the "Add Oscillator"
button layers on another. A Mix section sets the base frequency, a frequency
multiplier, and overall volume; an Envelope section chooses a sustained tone or a
plucked Ping and its duration. The Preview button auditions the whole patch — noise
and envelope included, not just the bare waveform as before. A patch you build here
can be assigned to event earcons in this same panel, or to indicator components
through the properties dialog above, and the link is live: edit a patch in the sound
designer and every component and earcon using it updates at once. Think of the properties dialog as choosing which
instrument each part plays and the sound designer as building the instruments.

New in this panel: **Import WAV**. A short single-cycle WAV file — the free
public-domain AKWF collection is thousands of them, or one period of any
recorded instrument — imports as a **wavetable**: a custom oscillator waveform
that plays at any pitch and takes envelopes, noise, and layering exactly like
the built-in shapes. A longer WAV imports as a one-shot **sample** for earcons
and signal layers, played at its natural speed. Both appear in every
oscillator's waveform list ("Wavetable: …" and "Sample: …") and survive
restarts. If an import ever goes missing, patches that reference it fall back
to a plain sine — audible, never silent.

The earcon list in this panel includes the three reference-level cues — the
crossing chirps (up and down separately), the approach ping, and the
sustained-in-zone tone — so those can be re-skinned with any patch too. And a
factory bank of ready-made **instrument voices** ships alongside the built-in
bells: flute, clarinet, pipe-organ registrations, glass, and string-ensemble
patches (they appear as "Voice: …" in every patch dropdown). They exist for the
sound themes below but you can assign them anywhere by hand.

**Sound themes.** Settings (F12), Sonification, "Sound theme" assigns those factory
voices automatically, one instrument per indicator *family*: with the Orchestra
theme, price and moving-average lines are a flute, bounded oscillators like the
RSI a clarinet, zero-cross indicators like the MACD a pipe organ, and band edges
glass. The point is playback: press Space on a busy chart and you can tell which
line is talking by its instrument alone. The Pipe organ and Strings themes voice
the same families with different registrations of a single instrument, and
Classic is the original pure-tone palette. A theme applies to indicators you add
after choosing it, never touches candles, wicks, or volume (their sound carries
size information that a fixed instrument would erase), and any per-component
patch you pick in a Properties dialog always wins.

### Tabs and workspaces

You can keep several charts open at once in tabs. Ctrl+T opens a new chart tab, Ctrl+W
closes the current one, and Ctrl+Tab and Ctrl+Shift+Tab move to the next and previous
tab — so you might hold BTC on the hourly in one tab and a stock index on the daily in
another, and flip between them without reloading. A row of tabs sits just above the
chart and is always visible, even when only one tab is open, so the "+" new-tab button
is always there for the mouse. (On the Linux web host the browser claims Ctrl+T, Ctrl+W,
and Ctrl+Tab for its own tabs, so there they are replaced: press Alt+Shift+N to open a
new chart tab, and press Ctrl+Alt+Shift+T to move keyboard focus onto the tab switcher
bar. Once the bar has focus, switch with the left/right arrow keys, Home and End, or the
number row (1–9 jump straight to that tab); press Insert to open another tab and Delete
to close the focused one. The bar is an ARIA tablist, so your screen reader announces
each tab as you move. See the Platform Support chapter.)

Out of the box only the tab on screen is live — but if you want the others watched
too, turn on background monitoring in Settings and their alerts and strategies keep
evaluating while you work elsewhere, each announcement prefixed with its symbol. That
feature has its own section in the Automation chapter.

A whole arrangement — every tab, its symbol and timeframe, its indicators and drawings
— is a workspace you can save and restore. Ctrl+Alt+Shift+W saves the current
workspace and Ctrl+Alt+W loads one back; because those are three-modifier chords the
browser does not reserve them, so they work the same on every platform. Set up the
charts and indicators you return to every session once, save them, and you are one
shortcut from that whole layout the next time you sit down.

**What Save keeps.** With more than one tab open, the Save dialog asks *What to save*: **All
tabs** (the default) or **This tab only**. This tab only keeps the tab in front and the
strategies running on its chart, which suits a single chart you return to. With one tab open,
nothing is asked.

**How Load opens it.** The Load dialog lists each workspace with what it holds, for example
*"Camel, 4 tabs: Bitstamp BTCUSDT 1d, Bitstamp ETHUSDT 1d, Kraken SOLUSDT 1d, and 1 more,
3 strategies"*. Below the list, *How to open it* offers two choices:
- **Replace my tabs** (the default) closes your tabs and opens the workspace's tabs in their
  place. If that would close a chart with a symbol on it, the first Load does not load.
  Instead it names the charts it would close: *"Replacing closes your 2 tabs: Kraken BTCUSDT
  1h, Bitstamp ETHUSDT 1d. Anything on them you have not saved as a workspace is lost. Press
  Load again to replace them, or choose Open as new tabs."* Press Load a second time to go
  ahead. Moving to another workspace in the list, or changing the choice, asks again. A
  window with only an empty chart is replaced without asking.
- **Open as new tabs, keeping mine** adds the saved tabs after yours and takes you to the
  workspace's front tab. Your strategies keep running, and a saved strategy already running
  on the same chart is not started twice. On a fresh start, the single empty tab is filled
  in rather than left behind.

A workspace save captures every tab's identity (market, provider, symbol,
timeframe), the indicator stacks with their settings and audio patches, your
drawings, display toggles like Heikin-Ashi and log scale, pane heights, and the
strategies that were RUNNING — each remembered with its chart (venue, symbol and timeframe), its
Suggestion/Auto mode, and whether it was paused, so loading the workspace brings
them back exactly as they were. Alerts are not part of a workspace; they persist
on their own the moment you create them. Bar data is refetched fresh on load.

You also do not need to remember to save at all: the terminal **autosaves your
session** within thirty seconds of a change and again when it closes, and the next start
simply resumes it — you hear something like "Resumed your last session: 3 tabs.
BTCUSDT 1 day, with Cipher B, Market Structure and Volume Profile (Visible Range)."
That names the chart you were on and the indicators you added to it (more than
three are counted: "with 5 indicators"; Candles, Volume and Price are not
mentioned), so you can tell by ear that the right layout came back, and you are
back where you left off, tabs, drawings, strategies and all. This covers a browser
refresh on the web build too. If you prefer a blank start, turn off Settings > Workspace > "Resume
last session at startup"; explicit named workspaces are untouched either way.
With more than one terminal tab open, the one resumed is the tab you were last
working in: a tab that is only receiving live prices does not count as a change.

**Indicator templates.** When you want the indicators from one chart on another without
changing that chart's symbol or timeframe, save them as an indicator template rather than a
whole workspace. The bar under the chart has **Save indicator template** and **Apply
indicator template**, after Drawings; from the keyboard, type in the Go bar (Alt+G) `TPLS` to save and `TPL`
to open the apply list, or `TPL name` to apply a named template directly.

A template holds the chart's indicators and pane heights with all their settings — parameters,
colours, levels, parts left out, mute and hide and narration switches — but not candles,
price, volume, heatmap or drawings, and not the symbol, timeframe, chart type, scale or
viewport. Choosing **Apply** replaces the indicators on the chart in front and keeps its
symbol, timeframe and drawings; the new indicators are computed on the bars already loaded, so
there is no reload. One Ctrl+Z puts the previous indicators back with their settings and pane
heights. Applying always replaces: there is no "add these to my chart" mode. Alerts are not
part of a template; alerts on an indicator that is replaced behave as when you delete that
indicator by hand. Templates are per user on the hosted server, and their files live in
`IndicatorTemplates/<name>.json` beside `Workspaces/`.

### Sharing your setup

Your settings are modular in one specific sense: each kind of thing lives in its own file in
the app-data folder, so any of them can be copied to another machine or handed to another
trader without the rest. The folder is `~/.local/share/AccessibleTrader/` on Linux and macOS
and `%LOCALAPPDATA%\AccessibleTrader\` on Windows. The pieces:

| What | Where it lives | Share it by |
|---|---|---|
| Themes | `themes.json` | Appearance → Edit theme → **Copy theme text**, and **Paste a theme** on the other side |
| Sound patches and wavetables | `patches.json` | Sound designer (Alt+W) → **Export JSON** / **Import Patch JSON** |
| Earcon assignments | `earcon-settings.json` | copying the file |
| Strategies | `strategies.json` | Strategies window (Alt+S) → **Export selected strategy** or **Export all strategies** / **Import strategies** (a `.json` file or pasted text) |
| Custom indicators | script library | Custom indicators (Alt+Comma) → **Export** / **Import** |
| Workspaces | `Workspaces/<name>.json` | copying the file |
| Indicator templates | `IndicatorTemplates/<name>.json` | copying the file |
| Keyboard rebinds | `shortcuts.json` | copying the file |
| Watchlists and screens | `watchlists.json`, `screeners.json` | copying the files |
| Indicator defaults ("Save as Defaults") | `IndicatorPreferences/<CODE>.json` | copying the files |
| Everything on the Settings tabs | `settings.json` | copying the file |
| API keys | the operating system's encrypted store | never as a file; re-enter them |

The two things people actually hand each other are the first two rows: a tuned soundscape
and a theme.

A factory reset (General tab) clears everything in the table except your API keys, your paper
account and its history, and your saved workspaces, and says so before it does.

**Daily copies.** Your paper account, each saved workspace and your alerts keep a copy a day: on
the first save of each day (UTC), the file as it stood (yesterday's last state) is copied into a
`Backups` folder beside it, named with the date, and the newest seven are kept. So
`paper_account.json` has `Backups/paper_account.2026-11-20.json`, and `Workspaces/Main.json` has
`Workspaces/Backups/Main.2026-11-20.json`. To go back a day, close the app and copy the dated file
over the live one, dropping the date from the name. The session autosave is not copied; a factory
reset leaves the copies alone. On the hosted server they are in your account's folder and come
with **Download my data**.

**The order log.** Every order the terminal is asked to send is written down, whether it went or
was refused, in `OrderAudit/orders-2026-11.jsonl` in the same data folder (a new file each month).
Each line is one event with its time in UTC: the order (venue, symbol, side, type, quantity,
prices, stop, take profit), what became of it (sent, refused with the reason you heard, failed,
or uncertain), each cancel, and each fill or cancel the venue or the paper broker reported back,
with the leg that fired and the realised profit or loss. It holds no keys or passwords. The
trading dashboard's **Order log** tab (Alt+T) reads it back as a table; the file itself opens in
any text editor.

### Shared charts and remote assistance (website and desktop app)

Two ways to put your chart in front of someone else, both for signed-in accounts. **Remote assistance**
is on the website only. **Sharing a chart** works on the website and, with a signed-in account, from
the desktop app (see "Sharing from the desktop app" below); people always open a shared link on the
website. The toolbar has a **Share chart** button, and on the website a **Remote assistance** button
too, just before Settings; each does what its key does. On the desktop the Remote assistance keys
say "Remote assistance is on the website only." A **shared chart** is a link: anyone who opens it watches your chart change as you
work, read only. On a read-only shared tab there is no toolbar at all, the Add indicator, Indicators and
Drawings buttons are gone, and every key or menu that would change the chart says "Read only. This is
Cody's chart." once, then a short "Read only." for ten seconds; the Object tree still opens to read. **Remote assistance** is one person helping another on their own chart tabs while
both listen. Neither one can place an order, open the other person's dashboard, or see their account, keys or
settings; only the chart itself crosses between you.

What crosses is the chart as a workspace keeps it: the market, timeframe and chart type, the scale,
upside down or not, the indicators built into the app, the drawings and the pane heights. Zoom and
scroll stay your own. On the website, Pine Script and C# indicators, plugin indicators and My Data stay with you,
and the Share dialog says what it left out. From the desktop app you can choose to include their
numbers (never the code); see "Sharing from the desktop app".

**Before you start.** Both need a display name, which the other person hears: Settings (F12),
General, **Your account**. Sharing also needs a confirmed email address. Without them you hear
where to fix it, for example "Choose a display name first, on your account page."

#### Sharing from the desktop app

Sharing from the desktop app works like sharing on the website, described under "Sharing a chart"
below, with these differences. Read them in order the first time.

**1. Sign in.** The app must be signed in to your accessibletrader.com account. Press F12, open the
**Account** tab and choose **Sign in** or **Sign in with a code** (see Settings, Account). Your
display name and confirmed email address are needed here too; if one is missing you hear where to
fix it. If you press **Share this chart** without being signed in you hear "Sharing needs an account.
Sign in under Settings, then Account." and nothing else happens. If the sharing service cannot be
reached you hear "Sharing is unavailable right now."

**2. Open the dialog.** Press Ctrl+Alt+Shift+S (Go bar: `SHARE`) or use the **Share chart** button
on the toolbar. The dialog opens on the **Share this chart** button, so the key alone never makes a
chart public. Remote assistance is not in the desktop app: the toolbar has no button for it, and its
keys say "Remote assistance is on the website only."

**3. What to include.** Before the **Share this chart** button there is a group, **What to include**,
with two checkboxes: **Include custom indicators** (on) and **Include My Data** (off). Custom
indicators are your Pine Script, C# and plugin indicators: only their numbers are shared, never
the code. Changing a box says once, after a short pause, how many things need checking, for example
"2 things to check." or "Nothing to check." The dialog also lists what was left out. The choices are
not remembered when you close the app.

**4. Check before you share.** If anything needs your say-so, pressing **Share this chart** opens a
second step first. What can trigger it:

- your chart's prices come from your own feed or a provider that does not allow public display
  (the check names the provider, and asks you to check that it allows this);
- your own Pine, C# or plugin indicators, which are named;
- your My Data, when **Include My Data** is on, or a chart that is your own imported data.

Focus lands on the heading, **Check before you share**. One line says how many things there are
to check and the first three, then "And 2 more in the dialog." when there are more. **Cancel** is
first in the Tab order and goes back to the first step. **Share anyway** shares the chart.
Escape goes back first, and a second Escape closes the dialog. If the chart cannot be shared at all,
for example it is imported data and **Include My Data** is off, the dialog says why and offers only
**Close**. Nothing is stopped for you: the warning only asks you to decide.

**5. When it works** you hear "Shared. The link is selected." Focus is on the link; **Copy link**
copies it. Anyone who opens the link sees the chart on the website, read only.

**6. Afterwards.** Press Ctrl+Alt+Shift+S on the shared tab again. **New link** makes a fresh link and
ends the old one; **Stop sharing** ends the link. Each asks first, as on the website. Closing the
dialog returns focus to where you opened it. You can share up to 20 charts at once, and each can
have 200 people watching.

**7. If the connection drops** while a chart is shared you hear "Sharing paused, reconnecting." once
for each outage. The link keeps showing the last chart meanwhile. The app sends the chart again when
the connection is back and you hear "Sharing resumed." once.

**Closing the app, or signing out.** Nothing more is sent, the link stays, and viewers hear that your
app is offline. If you restart the app with your shared tab restored and you are signed in, it
carries on sharing (with **What to include** back at its defaults). If you are not signed in, the
tab is no longer shared. If the chart's link ends some other way, you hear "A chart you shared is
no longer shared." or, when the site's owner took it down, "A chart you shared was taken down."
Deleting your account ends every chart you share from the app.

**How often it updates.** Structure changes (a new indicator, another symbol) reach viewers within a
second or so. A new price moves the last bar about once a second. Because a bar that arrives that
way carries no indicator values yet, viewers see indicator numbers catch up within about 15
seconds, when the whole chart is sent again.

**Not in the desktop app yet.** The dialog does not show how many people are watching. **Show log**
(`SHARELOG`), **Copy to my charts** and **Report** are on the website for now, and each says so. So
is opening a link someone else shared. Open it in your browser. Levels (for example the 30 and 70
lines of the RSI) are not sent.

#### Following a chart shared from the desktop app

A link to a chart someone shared from the desktop app opens the same way as any other shared chart,
and what is said above about the strip, Report and the update log applies. It is
read only. Bars and the owner's own indicators show the numbers the owner has, as they send them.
The chart is named after the owner's instrument and the venue the owner charts it on, for example
"BTCUSDT on Kraken, 1h. Ready.", the same as an ordinary chart. When the owner's chart names no
instrument it is "Shared chart, 1d. Ready."; it is never "Shared chart on Shared chart".

As the owner works, the chart changes in place: your cursor stays on the same bar, and nothing is
said for an ordinary update. The chart reloads, and says its name again, only when the owner
switches to another symbol or timeframe.

Some things are said once each, in the ordinary announcements rather than the chart's speech, and
the strip shows them while they last:

- The owner's app goes offline: "Cody's app is offline. This chart updates when it is back." When
  it returns: "Cody's app is back online."
- The website loses its connection to the chart: "Lost the connection to the shared chart.
  Reconnecting." and then "Shared chart reconnected."
- An update cannot be used after the chart was shown: "The shared chart could not be updated. It
  shows the last good version."

When the owner's name is only "Guest" or missing, you hear "Someone" in its place, for example "Someone's
app is offline."

If any of this happens while the tab is behind, you hear the current state when you come back to it.
After an update could not be used, the next good one says "The shared chart is up to date again."
once, where you are looking at the chart.

If the owner stops sharing, or you press **Copy to my charts**, the tab stays as your own chart. When
the website can load the owner's instrument itself, it becomes that real chart, with the owner's
built-in indicators, and you hear "Cody stopped sharing this chart. The tab stays, as your own
chart." When it cannot, the tab keeps the bars you have seen and you hear "Cody stopped sharing this
chart. The tab keeps what you have seen, but it cannot update." If the tab is behind when the owner
stops, you hear "Cody stopped sharing a chart you have open in another tab." at once, and the
sentence above when you come back to it. A session brought back after a restart does not keep that
kind of copy: the tab is closed and you hear "This shared chart is no longer available." If the chart is taken down, you hear that and its tab closes. If it cannot be opened
right now: "Charts shared from the desktop app cannot be opened right now." If its data is unusable:
"This shared chart could not be shown."

Honest limits, for now: levels (for example the 30 and 70 lines of the RSI) are not drawn on a
chart shared from the desktop app. A bar that arrives as a small update has no indicator values
until the owner's next full update, within about 15 seconds. Indicators you add to your copy come
from the chart as the owner first shared it, so one the owner added later is not in it. The
whole of this, on both sides, has not yet been heard with a screen reader, and it is not released.
The owner's side is under "Sharing from the desktop app".

#### Sharing a chart (Ctrl+Alt+Shift+S)

This is how it works on the website. From the desktop app, read "Sharing from the desktop app"
above first: you sign in, and there are extra steps.

Press **Ctrl+Alt+Shift+S** on the chart you want to share (Go bar: `SHARE`). The dialog opens on a
**Share this chart** button, so the key alone never makes a chart public. Press it, and focus goes
to the link, already selected; **Copy link** puts it on the clipboard. If the browser will not
copy, you hear "Could not copy. The link is selected, press Ctrl+C." The dialog also says when the
chart last changed ("Last changed 12 minutes ago, at 14:05 UTC."), how many people are watching,
and what was left out.

From then on, every change you make to that tab is sent as you make it; the price ticking is not a
change. The tab's name says "shared". Press Ctrl+Alt+Shift+S on it again for the link, and for two
more buttons:

- **New link** makes a fresh link and ends the old one. It asks first, "Make a new link? The old
  link stops working.", with **Keep this link** focused.
- **Stop sharing** ends the link. It asks first, "Stop sharing? Viewers keep a copy as their own
  chart. The link stops working.", with **Keep sharing** focused.

Escape in either question keeps things as they are; a second Escape closes the dialog. Type
`SHARELOG` in the Go bar for **the update log**: every change to the chart, oldest first, each with
its time, for example "Cody changed EMA 5 to EMA 20, added SMA 50 and removed RSI."
You can share up to 20 charts at once, and each can have 200 people watching.

**The link belongs to the tab.** Reload the page, close the browser or sign out, and the link keeps
working, showing the chart as you left it; when the tab comes back with your last session, it is
still shared and sends your changes again. Close the tab, or load a workspace in place of your tabs,
and the share stops with it: "Stopped sharing a chart: its tab is gone. Its link no longer works."
When the page opens and a tab you shared did not come back (Resume last session turned off, for
example), its share stops too: "Stopped sharing a chart whose tab did not come back. Its link no
longer works." A share whose tab is open on another page of yours is left alone. A tab whose share
ended while you were away (stopped from another page, or taken down) comes back as your own chart:
"A tab you shared before is no longer shared: its link had ended."

#### Opening a shared link

A shared link looks like `accessibletrader.com/terminal/s/` followed by a long code. Open it signed
in or not; **a shared link skips the guest limit**, so it opens even when the guest chart is full,
and someone watching a shared chart takes no guest place. Opening the terminal itself afterwards,
from its own address, needs a free place like any guest.
The chart opens in place of the first-visit chart and is the first thing you hear: "Cody's shared
chart, BTCUSDT 1h on kraken. Read only. Last changed 12 minutes ago, at 14:05 UTC." The browser's
title says the same, ending in "(shared)". A link you already have open brings its tab to the
front. A link that does not open says why, and shows it above the tabs with a **Hide this message**
button: "This chart is no longer shared. No tab was opened.", "Too many people are viewing this
chart. Try again later. No tab was opened.", or, past 5 shared charts on one page, "You are
following too many shared charts (5). Close a shared chart first. No tab was opened."

While you watch, each change is said as it happens, on the Chart channel, so F2 silences it with
the rest of the chart. A change to a shared tab you are not on waits, and is said once when you
switch to it: "While you were away, Cody changed ...". Everything that reads the chart works:
moving through bars, zooming, playback, your own speech and sound settings. A key that would change
the chart says "Read only. This is Cody's chart. Press Ctrl+Alt+Shift+D to copy it to your
charts.", and then just "Read only." for the same key within 10 seconds.

Above the tabs, while a shared chart is in front, a strip reads "Read only. Shared by Cody. Not
investment advice." and when it last changed, with two buttons:

- **Copy to my charts** (also Ctrl+Alt+Shift+D, or `COPYTAB` in the Go bar) makes the tab yours to
  change and stops following: "Copied to your charts. This tab is now yours to edit." As a guest
  you hear "Copied for this visit. Sign in to keep it."
- **Report this chart** (also `REPORT` in the Go bar) tells the site's owner something is wrong. Pick
  a reason (Spam, Misleading, Abusive or Other), add details if you like (up to 1000 characters) and
  press **Send**. Send with no reason says "Choose a reason." and puts you on the first reason.
  "Report sent. Thank you." closes the dialog and puts you back on the Report button. The person who
  shared the chart is not told who reported it, or that anyone did. A page can send 3 reports an
  hour.

When the owner stops sharing, you keep the tab as your own chart: "Cody stopped sharing this chart.
The tab stays, as your own chart." For a chart shared from the desktop app, what the tab becomes
when it cannot load the chart itself is under "Following a chart shared from the desktop app". If
the site's owner takes a chart down, its tab closes: "This chart was taken down. Its tab is closed."
Following lasts while the page is open: after a reload, open the link again, or copy the chart to
your charts first. A copy of a desktop share that cannot update is closed after a reload with "This
shared chart is no longer available."

#### Remote assistance (Ctrl+Alt+R)

Press **Ctrl+Alt+R** (Go bar: `REMOTE`). The dialog asks "What do you want to do?": **Ask for help**
or **Help someone**.

**Asking for help.** Choose Ask for help, then **Get an ID**. You get an ID of 8 letters and digits,
selected, with **Copy ID**, and spelled out in two groups so it reads clearly: "K 7 M 4, Q P 2 X".
It has no look-alike characters (no 0, O, 1, I, L or U), works once, and lasts 10 minutes. Give it
to the person helping you any way you like.

**Helping.** Choose Help someone, Tab to **Their ID**, type it (spaces, dashes and capitals do not
matter) and press **Connect**. You hear "Waiting for Sam (…4b2c) to allow it." The four characters
after the name are the end of the person's account number, so two people with the same display
name are never mixed up. An ID that does not work says "That ID did not work. Check it with the
person you are helping; an ID lasts 10 minutes."; after 5 wrong IDs in a minute you wait a minute.

**Allowing.** The person asking gets an alert dialog, "Allow remote control?": "Cody (…7f3a) wants
to control your chart tabs. They can see and change your charts. They cannot place orders or see
your accounts or keys. If you do not answer within 2 minutes, nobody is given access." **Deny** is
first and focused, and Escape denies; the other button is **Allow Cody (…7f3a) to control my
chart**. A request nobody answers in 2 minutes tells both of you "Request expired, no access was
given."

**While it runs.** The person helped hears "Cody (…7f3a) is connected and can control your chart.
Press Ctrl+Alt+R to end it at any time." The helper hears "Connected to Sam (…4b2c). Their chart is
in a new tab. Press Ctrl+Alt+Shift+R to switch between your chart and theirs. Ctrl+Alt+Shift+T goes to
the tab bar to reach other people's tabs. Press Ctrl+Alt+R to end it." That new tab is named "Sam's chart, remote". Changes go both ways as you make them, each
said in one sentence. On the remote tab the helper can change the chart, and nothing else: orders,
the dashboard, API keys, settings, alerts, scripts, My Data and sharing all say no. Their buttons are
simply not on the toolbar of that tab (the Object tree, Market events, Levels, Help, pan and zoom, replay,
the symbol and time frame fields and the template list stay), so nothing opens only to refuse. Their keys
still speak the refusal. Deposit and Withdraw (Go bar `DEPOSIT`, `WITHDRAW`) are refused there too.

**Moving through their tabs.** On the remote tab, press **Ctrl+Alt+Shift+T** as you would for your
own tabs (Ctrl+Tab is the browser's). The tab bar now lists the other person's tabs, captioned
"Sam's tabs" and drawn with a dashed border, and you hear "Sam's tabs. Tab 2 of 4 selected." Press
a number from 1 to 9, or the arrow keys, Home or End: that tab comes to the front on their screen,
they hear its name, and the remote tab shows its chart. Each tab is named by its symbol and time
frame ("Tab 3: ETHUSDT 4h"), with ", shared" or ", read only" when it is. Insert and Delete say
"Only Sam can open or close their tabs." Escape takes you back to your own chart, and the bar is
yours again. If the tab you chose closed just before your key reached them, nothing else comes up:
you hear "Tab 3 is no longer open. Sam's tabs updated." If they close the tab you are on, you hear
"Sam closed a tab. Now on tab 1: BTCUSDT 1h." The Go bar's `TABN` (next) and `TABP` (previous) on
the remote tab still work too. **Ctrl+Alt+Shift+R** (Go bar `SWAP`) moves the helper between their
own chart and the remote one.

A "Remote assistance with Sam (…4b2c)." region sits above the tabs on both sides, with an **End
remote assistance** button (one row and button per person when you help several: "End remote
assistance with Sam").

**Helping several people.** You can help up to 5 people at once: connect again with another ID. Each
person has their own tab, "ETHUSDT 1h, Sam's chart, remote" (two people called Sam show "Sam (…4b2c)").
At 5 you hear "You are already helping 5 people. End one first." Ctrl+Alt+R on a person's remote tab
asks about ending that person; anywhere else it opens the list of people. Ctrl+Alt+Shift+R goes between
the last remote tab and your last own tab. Ctrl+Alt+Shift+T goes to the tab bar, where each person's tabs
are; next and previous tab stay within one person's tabs. A remote tab you are not on keeps only the latest change, and
coming to it says "Earlier, Sam changed ...". Ctrl+Alt+R ends it from anywhere, even inside a dialog: it opens on
"End remote assistance?" with **Keep it going** focused, so a stray press changes nothing. Either
side ending it, either page closing, or 30 minutes with nothing from the helper ends it ("Remote
assistance ended after 30 minutes with nothing from the helper."); a minute before that, the person
helped hears "Remote assistance ends in 1 minute." The site keeps a record that a session
happened (who, when and for how long), never what was done in it.

---

## The Tactile Display

Alongside speech and sound, Accessible Trader can drive a **refreshable tactile
graphics display** — a pad of pins that rise and fall so you can read the shape of the
chart with your fingers. **All Dot Pad models are supported** — including the **Dot Pad
X** (the newest model) and the **second generation** — because they share the same
graphics SDK, so the driver works across the family. Each is a grid of thirty by ten
graphic cells — sixty by forty individual pins — with a separate twenty-cell braille
text strip beneath it. (On-device testing so far has been on the second generation; the
Dot Pad X uses the same SDK and is supported.) Tactile output does not replace the speech
and the soundscape; it is a third layer you read at the same time, and it is the one
that gives you the chart's *form* directly under your hand rather than as pitch over
time.

Tactile support is tested in the Windows app, through the vendor's Windows driver. On
Linux, the web host running on your own computer has its own Dot Pad driver, written
from the protocol the BRLTTY project documents, because the vendor's Linux library has
no graphics support. **The Linux driver has not been tried on a real Dot Pad yet.** It
looks only at a Dot Pad's own USB serial port, and BRLTTY, if it is running, may have
taken the Dot Pad first: stop it (for example `sudo systemctl stop brltty`), then unplug
the Dot Pad and plug it back in. The website's chart never drives
a Dot Pad, because the computer running it is not yours.

### Turning it on

Tactile output is off until you ask for it. Press **F4** in a chart to turn it on or off
("Braille on", "Braille off"), or, in the desktop apps, open Settings with F12 and tick
**Braille display** on the Braille tab. With it on, the terminal looks
for a connected Dot Pad as it starts, and keeps watching while it runs — so you can plug
the display in at any time and hear it announce itself, "Dot Pad connected," and unplug
it to hear "Dot Pad disconnected." Turning the setting back off stops all of this and
skips device detection entirely. The toggle is deliberately opt-in: looking for the
display means probing serial ports, which is the sort of thing you only want happening
when you actually have one.

### Reading the chart by touch

When a chart is loaded the pad shows it as two stacked panes — the focused series and
the one above it in the cycle — with candles drawn as a body, a wick, and a gap so the
bars are distinct under your fingers, and indicators drawn as the line, oscillator, or
markers their type calls for. Beneath the graphic, the twenty-cell strip carries the
live value of wherever your cursor is, switching for about a second and a half to the
bar's timestamp each time you move with the left or right arrow before falling back to
the value.

The graphic redraws when you *navigate* — change focus, switch panes, zoom, pan — but
deliberately **not** on every live tick. Each tactile frame takes a second or two of
physical pin movement, faster than ticks arrive, so redrawing on every tick would leave
the pad permanently in motion and unreadable. The stable graphic stays put under your
hand while the fast-moving live value rides on the strip, which is the right surface for
it. Before any chart is loaded the pad reads "accessible trade terminal ready" and the
strip "no chart loaded…".

### The device keys

The Dot Pad's own four function keys and its panning keys are wired into the terminal so
you can keep both hands on the pad. **F1** speaks the focused series — "candles" for the
price pane, or the indicator's name. **F2** speaks the focused component within it.
**F3** speaks the chart's identity — symbol, timeframe, and provider. **F4** freezes the
graphic so you can study a frame without it redrawing under you, and frees it again on a
second press; the strip keeps updating either way. The display's **pan** keys scroll the
chart left and right exactly as the `[` and `]` keys do. Each of the function-key
answers is also written to the braille strip, so you can read what F1 to F3 reported as
well as hear it.

### A Canute 360 on Linux

The Linux web host on your own computer can also drive a **Canute 360**, Bristol
Braille's multi-line display: nine lines of forty six-dot cells. Like the Linux Dot Pad
driver it is written from the protocol the BRLTTY project documents, and **it has not
been tried on a real Canute yet.** Turn it on the same way, with F4. Whichever display
answers first gets the chart, a Dot Pad or a Canute, and you hear "Canute 360
connected." The top eight lines carry the chart, each cell two pins wide and three tall,
so the chart is eighty pins by twenty-four; the ninth line is the text strip, forty cells
wide.

The Canute is slow by design. Its pins are set by a moving head, and a line that
replaces another takes a little over a second, so **a new chart takes about ten seconds
to appear**, line by line from the top. A change to the ninth line waits its turn behind
any chart lines still being drawn, so the strip can trail your cursor.

The Canute's keys: **Back** and **Forward** pan the chart left and right, as `[` and `]`
do. The **line keys 1 to 4** beside the first four lines do what the Dot Pad's F1 to F4
do (the focused series, the focused component, the chart's identity, and freeze).
**Refresh** lowers every pin and draws everything again, which takes about fourteen
seconds. Help, Menu and the line keys 5 to 9 do nothing yet. If BRLTTY is running it
may have taken the Canute first: stop it, then unplug the Canute and plug it back in.

Setting up the hardware itself — installing the Dot Pad SDK, the supported connection,
and calibration — is covered in the project's platform documentation rather than here.

---

## Platform Support

Accessible Trader runs two ways: as a native desktop app on Windows and macOS, and as
a web host that you reach in a browser such as Firefox — on your own computer (the only
way on Linux) or on the website. **The Android and iOS apps are not ready yet**: the project has code
for them, but no one has built or run it yet, and nothing is offered for download. On a phone
or tablet, use the web version in the browser. The keyboard navigation, the
Hybrid Voice model, and everything in the preceding chapters are the same everywhere;
what differs is the plumbing underneath and a single block of keyboard shortcuts on
the web host.

- **Windows** — works with NVDA, JAWS, and Narrator; uses the WASAPI audio engine for
  the lowest latency; needs a full hardware keyboard for the shortcuts. The Windows
  build is also the one that drives a Dot Pad tactile display when one is connected.
- **macOS** — the native Mac app (the macOS download, a universal `.app` for Apple
  silicon and Intel Macs; it is a Mac app, not an iPhone or iPad one). It uses VoiceOver
  and the AVAudioEngine audio path, and cannot compile C# custom indicators (Pine Script
  indicators work). It is **not signed**,
  so macOS asks before opening it, and it has not yet been tried on a real Mac: if it gives
  you trouble, the macOS web host download is the same terminal in your browser.
- **Linux (web host, in a browser)** — works with Orca and other browser-compatible
  screen readers, with audio routed to your system through PipeWire or PulseAudio (or,
  on a remote deployment such as the website, streamed to the browser).

### Which version to use

The native app and the web host are not rivals so much as two doors into the same
terminal, and which one you want is mostly decided by your operating system. **On
Windows and macOS, use the native app** — it gives you the deepest integration: the
lowest-latency native audio, a chart that redraws at full speed, and your credentials
held in the operating system's own keychain. **On Linux, use the web host** — there is
no native Linux build, and the web host is an excellent first-class client, speaking
through Orca and playing through PipeWire or PulseAudio; it is also what powers the
chart on the website. **On a phone or tablet**, open the website's chart in
the browser: the mobile apps are not ready yet.

Two capabilities tip the balance toward the native Windows app in particular. The
**tactile display** described in the previous chapter is tested only in the Windows app
(the Linux web host's driver has not been tried on a device yet), so a Dot Pad user wants
that build for now. And the safety sandbox for custom scripts is fullest on the native
desktop platforms. Everything else — every chart, indicator, drawing tool, alert,
strategy, trade, and the whole Hybrid Voice model — works the same on both, so if you
move between a Windows desktop and a Linux laptop you are using the same terminal in both
places, with only the plumbing underneath changing.

**The downloads.** Windows has a setup program and a portable zip; the Windows app needs the
.NET 10 Desktop Runtime, and the setup program asks for it. The web host comes as a zip for
Windows, Linux and macOS, each with its own copy of .NET and a starter (`Accessible Trader.exe`,
`./accessible-trader` or `Accessible Trader.command`) that opens your browser at
http://localhost:5145. The Mac app is a separate download. Every downloaded copy except the Mac
app updates itself; see *Settings → Updates*.

### The web host and the modifiers

The keyboard is the same on every head. Browsers reserve several Ctrl+Shift+letter chords
for themselves — reopen a closed tab, open a private window, and so on — and a web page
cannot override them, so the drawing tools and the detailed point summary are on
`Alt+Shift+<letter>` everywhere. A few single-`Ctrl` chords are reserved by the browser at
an even deeper level — it acts on them before the page ever sees the keystroke, so they
cannot be cancelled in-page at all. On the web host these are dropped from the bindings
(so the Help dialog never lists a chord the browser eats) and the action moves elsewhere:
open a new tab with `Alt+Shift+N` or the tab bar's **+** button instead of `Ctrl+T`;
close a tab with the **Close tab** button beside it or by focusing the bar and pressing Delete
instead of `Ctrl+W`; switch tabs by pressing `Ctrl+Alt+Shift+T` (a three-modifier chord browsers
leave alone) to focus the tab switcher bar, then the arrow keys, Home/End, the number
row, Insert (new) or Delete (close) instead of `Ctrl+Tab`. Pane navigation needs no such
rule: it is `Alt+PageUp` / `Alt+PageDown` on every head, and `Ctrl+PageUp` / `Ctrl+PageDown`
— which the browser uses to cycle its own tabs — is left unbound rather than reassigned.
You never have to memorise which is which —
the Help dialog (F1) always lists the bindings actually in effect on the host you are
using, so it self-documents per platform.

| Tool / command | Desktop app | Linux web host |
|---|---|---|
| Trendline | Alt+Shift+T | Alt+Shift+T |
| Horizontal line | Alt+Shift+H | Alt+Shift+H |
| Vertical line | Alt+Shift+V | Alt+Shift+V |
| Channel | Alt+Shift+C | Alt+Shift+C |
| Fibonacci retracement | Alt+Shift+F | Alt+Shift+F |
| Fibonacci extension | Alt+Shift+E | Alt+Shift+E |
| Text label | Alt+Shift+L | Alt+Shift+L |
| Rectangle | Alt+Shift+R | Alt+Shift+R |
| Measure | Alt+Shift+M | Alt+Shift+M |
| Andrews' pitchfork | Alt+Shift+A | Alt+Shift+A |
| Gann fan | Alt+Shift+G | Alt+Shift+G |
| Gann box | Alt+Shift+B | Alt+Shift+B |
| Angle | Alt+Shift+J | Alt+Shift+J |
| Risk/Reward | Alt+Shift+P | Alt+Shift+P |
| Anchored VWAP | Alt+Shift+W | Alt+Shift+W |
| Detailed point summary | Alt+Shift+D | Alt+Shift+D |
| New chart tab | Ctrl+T (or Alt+Shift+N) | Alt+Shift+N (or the tab bar's + button) |
| Close chart tab | Ctrl+W | The Close tab button beside it, or focus the bar + Delete |
| Switch chart tabs | Ctrl+Tab / Ctrl+Shift+Tab | Ctrl+Alt+Shift+T, then arrows / Home / End / 1–9 |
| Move between panes | Alt+PageUp / Alt+PageDown | Alt+PageUp / Alt+PageDown |

---

### The chart on the website, with or without an account

The website's chart is at `accessibletrader.com/terminal/`, the same address whether you are
signed in or not. It is the same
terminal as the web host, paper trading only, without the parts that would run your own code
or hold your keys on a shared server: API Keys, C# indicators, strategies, the AI analyst, plugins and
updates. Opening one of them says so, for example "The Strategies window is not on the website. Use the
desktop app for it."

**Pine Script indicators** work on the website. Press Alt+Comma, or the toolbar's **Indicators**
button, for the Pine Script indicators window: paste a script, check it, save it and add it to the
chart, as in Custom indicators. The website's limits are in Pine Script: limits. A guest's scripts
work, and are kept only for the visit, with the rest of the guest's setup (a reload brings them back):
the window says so above the list, and the first one you add says "You are not signed in, so this
script is kept only for this visit, with the rest of your guest setup. To keep it, press F12 and sign
in from Settings." Your scripts run only while the chart is open.

**As a guest**, without signing in, you get the same markets, timeframes, indicators, drawing
tools, paper trading and spoken alerts as an account. A first visit opens a chart for you, Bitcoin
against the US dollar (BTC/USD) on Bitstamp, daily, and puts focus on it. You hear one sentence:
which chart opened, that Alt+G opens another, that you are a guest, how long your setup is kept
(until you close the browser, or 2 hours after the last tab closes), and that F12 opens Settings,
where you can sign in. The Go bar names a venue that only the desktop app offers: "Coinbase is not
on the website. Use the desktop app for it."

Your setup is kept for that visit: a reload keeps it and puts focus back on the chart. A guest cannot have alerts sent by email, Telegram or webhook, cannot import data
files in My Data, and is not on the leaderboard. Signing in starts with your account's own setup:
a guest's setup is not carried over.

A guest also has limits that an account does not:

- **One browser tab.** Open the terminal in a second browser tab and the first stops. It shows
  "This tab has stopped" with one button, **Reload this page**, which brings the chart back there
  and stops the other.
- **Two chart tabs.** A third is refused with "Guests can have two chart tabs. Sign in for more:
  open Settings with F12 and choose Sign in."
- **A few guests per network.** A guest who would be one too many from one network is taken to the
  sign-in page and told so. If the site is very busy, a new guest is told the guest chart is full.

A shared chart's link is the exception: it opens even when the guest chart is full (see *Shared
charts and remote assistance*).

When someone opened the same chart a moment ago, you get the same bars at once. Live prices
still come straight from the venue.

**Settings (F12), General, Account** has **Sign in** and **Create a free account** for a guest,
and **Your account** and **Sign out** when you are signed in. The same links are at the foot of
the page.

### Your account on the website

The website's chart has an account page for signed-in users. Open **Settings** (F12),
then the **General** tab, then **Your account**. There is also a **Your account** link on the
Account security page.
At the top it offers **Back to the terminal** and **Account security**.

Each section is a separate form, so an error in one never clears what you typed in
another.

- **Display name.** A public name for the leaderboard, 3 to 30 characters: letters,
  digits, spaces, dots, dashes and underscores. It is never your email and may not
  contain `@`. Names are unique regardless of letter case. Leaving it empty clears
  the name and switches the leaderboard off, and the page says so.
- **Leaderboard.** One checkbox, off by default: **Show my paper trading results on
  the public leaderboard**. The leaderboard shows your display name, return percent,
  number of trades, win rate and the positions you hold open, never your email.
  Turning it on without a display name is refused with "Set a display name first."
  The public page ranks players by
  return percent and shows their display name, return percent, number of trades, win
  rate, the date of their first trade, and each open position (long or short, the amount,
  the entry price, the latest price and its profit or loss so far, before fees). You
  appear once you have opened or closed a trade. The page is refreshed every five
  minutes, and nobody appears unless they opt in.
- **Change password.** Enter your current password, then the new one twice. The new
  password follows the same rule as registration: 10 to 128 characters. You stay
  signed in here; other browsers are signed out. The account's address is also sent a
  notice with the time in UTC and a link to the reset page, in case the change was not you.
- **Change email.** Enter the new address and your current password. An address
  already used by another account is refused plainly. Otherwise a confirmation link
  goes to the **new** address, and your email stays as it is until you open it — so a
  mistyped address cannot take the account with it. The confirmation page changes
  nothing on the first visit (mail scanners follow links); the **Confirm the new
  address** button does the change. The old address is then told the new one. Where
  email is not set up, this section says so and shows no form. If you sign in through the
  website's own account, your email is managed there, and an address you confirm there counts
  here at your next sign-in.
- **Download my data.** A zip named `accessible-trader-data-{date}.zip` containing
  every file in your own data folder at its usual relative path, plus
  `account.json`: your email, display name, leaderboard choice, created and last-seen
  times, tier, and whether two-factor is on. It never contains your password,
  authenticator key or recovery codes.
- **Signed-in devices.** The desktop apps signed in to your account, each with its name, its
  system, when it signed in and when it was last used. Each has a button named after it, for example
  **Sign out CODY-PC**. With two or more there is also **Sign out every device**, which asks first
  ("Sign out all 2 devices? Each one will need to be allowed again from the app.") and puts focus
  on the question. After a sign-out the page returns to this section and says what happened once.
  A device you sign out stops working within 10 minutes. With none, it says "No devices are signed
  in." Deleting your account signs out every device and ends any charts shared from the app. The
  desktop side is Settings, Account.
- **Delete your account.** This cannot be undone: it removes the account, the paper
  account and its history, saved charts, settings, strategies, alerts, and everything
  in your data folder. Download your data first if you might want it. Another account's
  files are never touched.
  - With the terminal's own sign-in you must enter your current password and tick **I understand
    this cannot be undone**; if two-factor is on, you must also enter a current
    authenticator code or a recovery code. On success you are signed out and the sign-in
    page says **Your account has been deleted.**
  - If you sign in through the website's own account, there is one account, not two. The
    **Delete your account** section on this page has no form. It has a link to delete the
    website account, and you confirm there. Deleting it removes both the website account and,
    here, the paper account, saved charts, settings, strategies, alerts and your data folder.
    Deleting it on the website directly does the same. If you are signed in here when it happens,
    your next action here asks you to sign in again.

**Forgotten password.** **Forgot your password?** on the sign-in page emails a one-day reset
link to the address on file. The page gives the same answer whether or not the address is
registered, and a repeat request for the same address inside five minutes is quietly not sent.
Where email is not set up, the page asks you to contact support.

---

## Glossary

Brief definitions of the terms used throughout this manual, in alphabetical order. They
are deliberately short — enough to keep you moving if a word in a chapter was unfamiliar,
not a substitute for a course in the markets themselves.

**ADX.** Average Directional Index — trend strength without direction, 0 to 100. Below 20
no trend, above 25 a strong one, above 50 very strong; the terminal names those bands.

**Anchored VWAP.** A VWAP (see *VWAP*) calculated forward from one bar you choose, rather
than from the start of the session.

**Ask.** The lowest price a seller is currently willing to accept. The counterpart to the
*bid*; the gap between them is the *spread*.

**ATR.** Average True Range — the average size of a bar in price units, the natural ruler for
stops and targets because it adapts to each instrument's volatility.

**Bar / Candle.** One unit of the chart, summarising price over one *timeframe* by its
open, high, low, and close (see *OHLC*). "Candle" refers to the common visual form of a
bar.

**Bid.** The highest price a buyer is currently willing to pay. The counterpart to the
*ask*.

**Bollinger Bands.** A moving average with a band two standard deviations above and below it;
the bands pinch when the market is quiet and widen when it is not.

**Bracket / OCO.** A pair of protective orders attached to a position — a *stop-loss* and
a *take-profit* — where filling one cancels the other ("one cancels the other").

**Brick (Renko, range bar, Kagi, point and figure).** A unit of a chart drawn by price
movement instead of time: a new brick appears only when price has moved a set amount, however
long that takes, so quiet stretches shrink and busy ones stretch out.

**Candle pattern.** A shape of one to three candles with a name, such as a *doji* (open and
close almost equal: indecision) or an *engulfing* candle (one body swallowing the one before
it). Compare *Chart pattern*.

**Chart pattern (formation).** A shape made by tens of bars, such as a double top, a head and
shoulders or a triangle, that traders read as a pause or a turn. Compare *Candle pattern*.

**Component.** One line or marker a series draws, with a value on every bar (an EMA) or on the
bars it fired (a buy dot). Up and Down move between the components of a series.

**Cross / Isolated margin.** Two ways an exchange backs a leveraged position. Cross
margin shares your whole balance as collateral across positions; isolated margin ring-
fences a set amount to one position, capping what a single trade can lose.

**Crossover.** The moment one line passes through another — for example a fast moving
average crossing a slow one, or an oscillator crossing its zero or signal line. Often
read as a momentum signal.

**Custom indicator.** An indicator you write or paste yourself, in Pine Script or C#, in the
Custom indicators window (Alt+Comma). Once saved it is in the Add indicator list like any
built-in one.

**Day separator.** A vertical line drawn where one day ends and the next begins. A visual aid
only, off by default (Settings, Appearance).

**Divergence.** When price and an indicator disagree — price making a higher high while
the indicator makes a lower high, or vice versa — often read as weakening momentum.

**Earcon.** A short, distinct sound used as an event signal — a modal opening, an alert
firing, a boundary reached — as opposed to the continuous sonification of values.

**Fibonacci retracement / extension.** Horizontal levels placed at standard ratios
(23.6%, 38.2%, 50%, 61.8%, 78.6%) of a price move, used to anticipate where a pullback
might pause (retracement) or where a continuation might reach (extension).

**Fill.** An execution of an order, in whole or in part. A "partial fill" completes only
some of the requested quantity.

**Forming signal.** A dot, arrow or cross that appears on the bar that is still open. It may
go away before the bar closes, so it is spoken only after it has stayed a few seconds, and only
if you turn on Narrate indicator signals as they form.

**Go bar.** One text box (Alt+G or /) where you type a short code such as PULSE, NEWS AAPL or
RENKO and press Enter.

**Headline.** A news story or SEC filing placed on the bar it arrived in. The period key walks
them.

**Heatmap.** Here, the Liquidity Heatmap: an indicator that shades each bar's prices by how many
orders were waiting in the order book there.

**Heikin-Ashi.** A smoothed candlestick formula that averages price to reduce noise and
make trends easier to follow.

**Hybrid Voice.** This terminal's core model: your screen reader speaks exact values
while the built-in engine sonifies the shape of the market, the two heard together.

**Indexed to 100.** The same base as a percent scale, written as 100 instead of zero, so a
price 4.2 percent above the first visible close reads 104.2.

**Invert.** Turning the price pane upside down for the ear (the I key), so a rising price falls
in pitch. Prices and words stay the same.

**Level (reference level).** A constant drawn across a pane — RSI's 70, MACD's zero, ADX's
25 — with a value, a meaning (overbought, oversold, neutral, or a named band) and an owner (the
indicator's, or yours from the 0 key). Heard as a ping, a chirp and a low tone as a value
approaches, crosses and stays beyond it.

**Leverage.** Trading a position larger than your cash by borrowing from the exchange,
expressed as a multiple (e.g. 10×). It magnifies both gains and losses and introduces a
*liquidation* price.

**Limit order.** An order to buy or sell at a specified price or better, rather than at
whatever the market currently offers (compare *market order*).

**Liquidation.** The exchange's forced closure of a leveraged position when losses
threaten the borrowed funds — the price at which this happens is the liquidation price.

**Log scale.** A price axis where equal vertical distance means equal *percentage* move,
useful over long histories where price has changed by large multiples.

**Long / Short.** A long position profits when price rises; a short position profits when
price falls. In hedge mode an account can hold both sides at once — the *position side*.

**MACD.** Moving Average Convergence Divergence — the gap between a fast and a slow EMA, drawn
as a line about zero, a smoothed signal line, and a histogram of the difference.

**Marker.** A dot, arrow, triangle or other shape an indicator draws on only some bars, where
something happened: a buy dot, a swing high, a 9-13 count. Arrowing onto one says it.

**Market event.** A scheduled release such as CPI, the jobs report or a Fed decision, placed on
the bar it happened on. The apostrophe key walks them.

**Market order.** An order to buy or sell immediately at the best available price
(compare *limit order*).

**Moving average.** The average price over a number of recent bars, redrawn each bar — a
smoothed line used to read trend direction and as a dynamic support/resistance level.

**OHLC.** The four prices that define a bar: Open (first trade), High, Low, and Close
(last trade) of the period.

**Order book.** The exchange's list of orders waiting to be filled: bids (buyers) below the
price and asks (sellers) above it, with how much is waiting at each price.

**Oscillator.** An indicator that moves around a centre line (such as RSI or MACD),
measuring momentum or the speed of price change rather than price itself.

**Overbought / Oversold.** Zones at the extremes of an oscillator suggesting price may
have risen (overbought) or fallen (oversold) faster than is sustainable. Not by
themselves a signal to act.

**Pane.** One Y axis, with its own scale and its own share of the chart's height; the chart is
a stack of them sharing one time axis. Price, volume, and each oscillator get their own.

**Paper trading.** A simulated mode that fills orders against the live price with
imaginary money, so you can rehearse the whole workflow without risk.

**Percent scale.** A price axis that reads every price as its change from the close of the
first bar on screen, which is zero. Useful for comparing moves without the price's magnitude
getting in the way; the zero moves as you pan.

**Pine Script.** TradingView's scripting language. The terminal runs Pine indicators you paste
into Custom indicators; Pine strategies are backtested on the Strategies window's Pine Script tab.

**Point of Control (POC).** In a volume profile, the price level that saw the most
trading volume.

**Position.** An open holding in a market — long or short — with a size, an entry price,
and a running *unrealized* profit or loss until it is closed.

**Post-only / Maker.** An order that will only rest in the book (adding liquidity, paying
the lower "maker" fee) and is cancelled rather than executed if it would fill
immediately.

**Realized / Unrealized P&L.** Profit or loss that has been locked in by closing
(realized) versus the running figure on a position still open (unrealized).

**Reduce-only.** An order flag that can only shrink or close an existing position, never
open or enlarge one — a guard against accidentally flipping direction.

**Reward-to-risk ratio.** The distance from entry to target divided by the distance from
entry to stop — "1 to 3" means the target pays three times what the stop costs. The
Risk/Reward tool measures it.

**Risk per trade.** The share of the account you are willing to lose if the stop is hit,
usually half a percent to two percent; position size follows from it and the stop distance.

**RSI.** Relative Strength Index — recent gains against recent losses on a 0 to 100 scale,
70 and 30 conventionally overbought and oversold, 50 neutral.

**Sonification.** Turning data into non-speech sound — here, mapping price and indicator
values to pitch, timbre, and stereo position so you can hear the chart's shape.

**Sound patch.** A reusable, named voice built in the sound designer (Alt+W) — one or
more layered oscillators plus noise and an envelope — that can be assigned to an event
earcon or to an indicator component. Editing a patch updates everything using it.

**Spread.** The gap between the best *bid* and the best *ask*.

**Stochastic.** Where the close sits inside the recent range, 0 to 100, with 80 and 20 as its
lines; a momentum oscillator like RSI.

**Stop / Stop-limit order.** An order that activates only once price reaches a *trigger
price* — then submitting as a market order (stop) or a limit order at a set price
(stop-limit).

**Stop-loss.** A protective order that closes a position once price reaches a level
working against you, capping the loss.

**Strip.** A band inside a pane with its own axis — Cipher B's money-flow histogram — walked
with Ctrl+Up and Ctrl+Down across every series drawn in it.

**Support / Resistance.** Price levels where falling tends to stall (support) or rising
tends to stall (resistance), often where prior turning points or heavy volume sit.

**Swing high / Swing low.** A bar whose high is above the bars on either side of it (a peak),
or whose low is below them (a trough). Trends are read from them: higher highs and higher
lows is an uptrend.

**Take-profit.** An order that closes a position once price reaches a favourable target,
locking in the gain. A "ladder" splits this across several targets.

**Time-in-force (TIF).** How long an order stays live: GTC (good-till-cancelled), IOC
(immediate-or-cancel — fill what you can now, cancel the rest), or FOK (fill-or-kill —
all at once or nothing).

**Timeframe.** The period each bar covers — one minute, one hour, one day, and so on.

**Trailing stop.** A *stop-loss* that follows price as it moves in your favour, locking in
gains, and holds its level when price reverses — set by an amount, a percentage, or a
callback rate.

**Trigger price.** The price at which a stop, stop-limit, or trailing order becomes
active.

**Value Area.** In a volume profile, the band of price levels that together account for
roughly 70% of traded volume.

**Volume.** How much was traded during a bar, in the instrument's own units (shares, coins,
contracts).

**Volume profile.** A view of how much volume traded at each price level (rather than over
time), highlighting the *Point of Control* and *Value Area*.

**VWAP.** Volume-Weighted Average Price — the average price over a span weighted by volume
at each level, used as a fair-value reference (see also *Anchored VWAP*).

**Warm-up.** The leading bars on which an indicator has no value yet, because its period has
not filled — fourteen bars for a fourteen-period RSI. They are silent, not zero.

**Watchlist.** A named list of symbols you keep an eye on (Alt+M).

**Zone.** A region rather than a line: the shaded overbought band behind an oscillator
(visual only), a support or resistance zone line carried forward from a turning point
(spoken as broken, tested, approached), or a Value Deviation zone where price turned back
toward value.
