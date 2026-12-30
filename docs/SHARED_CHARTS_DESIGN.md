# Shared charts: a design for later

Written 2026-11-22 from a discussion with Cody; the second round's additions (what a share holds,
chart notes, the app and an account, the order of work) were accepted by him the same day.
**Status: design only, nothing built.** Cody's
answers to the three open questions are the basis of everything below:

1. **Live, not frozen.** "I'll update it in realtime and want people to see so they can keep that
   open and when I update it, it updates it in realtime in their view", with a "read only" tag on
   the tab when a viewer switches to it.
2. **Anyone can share**, and every shared chart is read-only to everyone but its owner, "so people
   can't mess up your own charts".
3. **Link-only.** No public gallery.

The point, in Cody's words: "this way I can do analysis and share my analysis with people", the way
TradingView lets you share a chart only you can change.

Cody's second round of questions (2026-11-22, the same day) is answered under **What a share holds**,
**Chart notes** and **The app and an account** below, with recommendations for him to confirm.

## What exists already

- A workspace tab records the whole chart: market, provider, symbol, timeframe, chart type and scale,
  Heikin Ashi and Renko settings, every indicator with its settings (`SeriesConfig`), pane heights
  (`WorkspaceConfiguration.cs`). Drawings and their anchor points are saved with the tab too
  (`WorkspaceLibraryService` syncs `ChartSeries.Drawing` into `SeriesConfig.Drawing`, since 2026-07-22).
  A shared chart is a copy of one or more tabs, plus the owner's notes.
- Every change to a chart goes through `WorkspaceStore.Dispatch(WorkspaceAction)` and its reducers.
  That one door is where read-only is enforced (below), and where an owner's edits are picked up to
  send to viewers.
- Hosted accounts live in `auth.db` (SQLite, `AuthDbContext`). `AppUser.DisplayName` already exists
  for the leaderboard; a shared chart shows it as the author.
- `/terminal/account/status` (`AccountStatusEndpoint`) is the precedent for an anonymous route in the
  terminal service.
- Guests at `/terminal/` (2026-12-26) prove a chart can be used with no account. (The old demo at `/app/` is gone.)
- `DemoPolicy.HostedProviders` lists the data sources the server can fetch for anyone with no
  user key. A shared chart can only use these (see Data).

## What a share holds

Cody asked: a single workspace, a whole session, or a flag saying public or not?

**Recommendation: a share holds the tabs the owner picks, one by default, and never the whole
session.** Sharing is switched on and off per share, like a flag, but the flag lives on the share, not
on the session.

- **One tab by default.** "Share this chart" shares the tab you are on. That is the common case: one
  idea, one chart, one link.
- **Several tabs when asked.** The dialog has "Add other tabs", a checklist of your open tabs. Cody's
  own way of working (one symbol on 1d, 4h, 1h, 15m, 1w and 1M) is a multi-timeframe analysis, and the
  viewer should get it as one link: each picked tab opens as its own read-only tab, in the owner's
  order. This costs little if it is designed in from the start (a share has a list of tabs), and a lot
  to add later.
- **Never the whole session.** A session holds things that are not analysis and some that are private:
  paper positions and orders, alerts, watchlist, the scratch tabs you opened for a moment, charts on
  **My Data** that nobody else can load. It also changes all day. Sharing it would publish more than
  the owner means to, and viewers would get every tab Cody opens.
- **The flag.** Each share is **on** (the link works) or **stopped** (the link says "stopped"). Turning
  it back on keeps the **same link**, so a link already in a YouTube description or a post still
  works. "New link" gives the share a fresh id and kills the old one, for a link that went where it
  should not.
- **Visibility is one field with room to grow:** stage 1 has only **link** (Cody's answer). A later
  **listed** value can put a share on the owner's public profile page if he ever wants that, without
  changing the table.

## Chart notes

Cody asked: a notes section he can update in real time, and where it would appear.

**Recommendation: yes. Notes belong to the tab, not only to the share, so they are useful before
anything is shared.** A note is a short timestamped entry ("4h closed above 61,400; watching the
retest"), newest first, like a running commentary. They are saved with the tab, so they also work in
the downloaded app with no account. When the tab is shared, its notes are shared with it, live.

These are different from **notes on drawings** (above), which describe one line. Chart notes are the
owner's thinking about the whole chart over time.

Where they appear:

- **For the owner:** a Notes key on the chart (key to choose) opens a small panel with a text box at
  the top and the entries below. Type, press Enter, and the note is posted with its time. Up and Down
  read earlier notes; an entry can be edited or deleted (viewers hear "Cody edited a note").
- **For a viewer, by ear:** a new note is spoken once, politely, like the other live updates:
  "Cody's note: 4h closed above 61,400; watching the retest." The same Notes key reads them, newest
  first, with their times. A setting can turn the spoken notes off; the list still fills.
- **For a viewer, by eye:** a column to the right of the chart on a wide screen, below it on a narrow
  one, which can be collapsed. The website page for the link (`/s/<id>`) shows them as plain text, so
  someone who never opens the chart can still read the thinking.
- **In the update log:** each note also appears there, in time order with the chart changes, so one
  key gives the whole story ("10:02 Cody added a line at 61,450. 10:03 Cody's note: ...").
- Notes are plain text with a length cap (500 characters each, the last 200 kept per tab; older ones
  stay in the update log).

## How it works

### The owner

1. On any tab in their hosted account, the owner presses **Share this chart** (key to choose; also in
   the tab's menu and the Go bar as `SHARE`). A short dialog asks for a title and an optional summary,
   then says the link and copies it: `accessibletrader.com/s/<id>`.
2. From then on the tab is **live-shared**. Everything the owner commits on it reaches viewers within
   about a second: a drawing placed, moved or deleted; an indicator added, removed or retuned; a note
   written; the symbol, timeframe, chart type or scale changed.
3. The tab name gets a mark so the owner always knows: "BTCUSDT 1h, shared". Switching to it says so.
4. **Notes on drawings.** Any drawing can carry a sentence ("the support that held three times").
   The owner hears it when arrowing onto the drawing, and so does every viewer.
5. **Stop sharing** from the same menu kills the link at once; viewers hear "Cody stopped sharing this
   chart" and keep a frozen copy of what they last saw until they close the tab.
6. Owners see a list of their shared charts with how many people are viewing each now (a count only,
   never who).

### The viewer

1. Opening the link in a browser:
   - **signed in:** the chart opens as a new tab in their own terminal, named
     **"BTCUSDT 1h, Cody's chart, read only"**. The name is what the screen reader says on switching
     to the tab, which is the "read only tag" Cody asked for;
   - **signed out:** it opens in a read-only viewer, with the same name. No account
     needed.
2. The viewer moves freely: their own cursor, zoom, focused pane, mutes and speech settings. None of
   that is shared or overwritten by the owner's updates.
3. Any key that would change the chart says, instead: "Read only. This is Cody's chart. Press
   Ctrl+Alt+Shift+D to copy it to your own charts." (Signed-out viewers hear "Sign in to copy it.")
4. **Copy to my charts** makes an ordinary, editable tab in the viewer's account. It no longer
   follows the owner.
5. A sighted visitor arriving from YouTube or a post sees the chart drawn as usual, with the owner's
   title, summary and notes beside it.

### Last changed

Cody, 2026-12-29: every shared chart says when it last changed, "so people know how recently someone
changed the chart if they weren't viewing it during the change". The tab name stays short; the time
is said on switching to the tab ("Cody's chart, read only. Last changed 12 minutes ago, at 14:05"),
is the first line of the update log, is in Shift+F1's summary, and is printed beside the chart on the
signed-out viewer's page as a `<time>` element.

### Hearing live updates

Live is the core of Cody's answer, so the updates must be heard, not only drawn (Cody's rule since
2026-11-19: a change to the chart is heard wherever he arrows, not only seen):

- Each committed change is spoken once, politely, after the owner pauses for about two seconds, so a
  run of edits becomes one sentence: "Cody added a horizontal line at 95,200: support."
  "Cody moved the trend line." "Cody switched to the 4-hour."
- If the viewer's cursor is on a drawing that changes, they hear the new value at once.
- **An update log** on one key reads the changes newest first, each with its time ("3 minutes ago:
  Cody added a horizontal line at 95,200"). This keeps the honesty a frozen chart would have given:
  a viewer can always hear what was said before and when it changed.
- A setting turns the spoken updates off (the log still records them).
- Prices keep streaming as on any chart; that is the viewer's own data feed, not the owner's.

### Why live, and what it costs

Live is the better fit for what Cody described: a chart he works on during the day that people keep
open, like a trading room. What it gives up is the "was the call right?" check of a frozen chart. The
update log restores most of that. A **Snapshot** button (later) can freeze a copy under its own link
for anyone who wants a fixed record of a call.

Optional later: **Follow Cody**, a viewer mode where the viewer's cursor follows the owner's, for live
streams and teaching. Off by default, because it takes the viewer's arrows away.

## Read-only, enforced on the server

Hiding keys is not enough. A viewer's circuit gets a `SharedViewer` flag on the shared tab, and
`WorkspaceStore.Dispatch` refuses every chart-changing action on that tab (with the spoken message
above) before any reducer runs. View-only actions (cursor, zoom, pane focus, mute, speech) pass,
because they are the viewer's own and are never sent anywhere. Callers (menus, dialogs, keys) refuse before
the store, so the sentence is said once and no "removed" is spoken; edit-only dialogs refuse at open, and the
toolbar is not rendered on a read-only tab. A remote helper's toolbar renders only the buttons whose
command `LinkedTabCommands.Refusal` allows. Tests:

- every `WorkspaceAction` type is classified as chart-changing or view-only, and a new action type
  with no classification fails the test (so a future action cannot slip through as editable);
- a viewer dispatching each chart-changing action leaves the shared state byte-identical;
- the owner's change reaches a second circuit and is spoken there.

## The live channel

Both the owner and signed-in viewers run in the **terminal** service, so a small in-process hub
(`SharedChartHub`, keyed by share id) carries the owner's committed changes to every circuit
following that id. The owner's store publishes after each committed action; viewers apply the change
through their own store as a "remote" action that bypasses the read-only check.

The open question is **signed-out viewers** (the old demo process no longer exists; guests are served by the hosted head). Two choices:

- **(Recommended)** Serve signed-out viewers from the terminal service on an anonymous route
  (`/terminal/s/<id>`, like `account/status`), so there is one process and one hub. That needs a
  per-circuit read-only mode in a service that today requires sign-in for everything; the policy has
  to be per-circuit, not `DemoPolicy`'s per-process `HostMode`.
- Run the viewer in a separate process and pass changes between processes (through the database plus a
  short poll, or a socket). More moving parts; only worth it if the first proves hard.

The saved state is written to the database on every commit too, so a restart loses nothing and a new
viewer opens the current version.

## Data

- A shared chart must use a source the server can fetch for anyone: `DemoPolicy.HostedProviders`.
  The share dialog says so and refuses **My Data** (the owner's own imported files), which no one
  else can see.
- Crypto venues (Binance, Bitstamp, Kraken, MEXC and the rest) are public, no key: no concern.
- **Twelve Data** (stocks, forex, indices) uses one server key with rate limits, and its terms limit
  passing data on to others. Before stock charts can be shared: check the terms, and measure how many
  viewers the key's limit can feed. Until then stage 1 can allow crypto and the keyless sources only,
  and say why in the dialog.
- Each viewer's feed comes from the shared feed pool where one exists (`KEYED_FEEDS_DESIGN.md`: the
  hosted shared-feed pool is still on that design's list), so a thousand viewers of one BTC chart do
  not open a thousand sockets to the venue.

## Storage

A new table in `auth.db` (or its own SQLite file next to it):

| column | meaning |
|---|---|
| `Id` | random, at least 10 characters (base-58), the link; not guessable or listable |
| `OwnerId` | `AppUser.Id` |
| `Title`, `Summary` | plain text, length-capped (120 / 2,000) |
| `TabsJson` | the shared tabs (one or more `WorkspaceConfiguration` tabs, in order), drawings and chart notes included |
| `Visibility` | `link` in stage 1 (room for `listed` later) |
| `CreatedUtc`, `UpdatedUtc`, `StoppedUtc` | |
| `Hidden` | set by a takedown |

and a `SharedChartUpdates` table for the update log (share id, time, the spoken sentence, the
change). Keep the last few hundred per chart.

## Link-only, and abuse

Link-only is Cody's answer, and it also keeps abuse small. Still needed from the first public version,
because anyone can share:

- **Unguessable ids** and `noindex` on every shared page, so search engines do not turn link-only
  into public. (An owner opt-in to indexing can come later.)
- **A report button** on every shared chart (signed in or out). Reports go to Cody by email (the
  account email sender already exists) with the link.
- **Takedown**: an admin action that hides a chart at once and tells its owner.
- **Limits**: verified email to share; up to 20 shared charts per account; titles, summaries and notes
  are plain text with caps; a rate limit on updates per minute (a runaway script cannot flood
  viewers).
- **"Not investment advice"** under every shared chart, and the author's display name on it.

## The page around the link

`accessibletrader.com/s/<id>` is a website page (PHP), not the terminal:

- the title, the author, the summary and the notes as ordinary text, readable by screen readers and
  search previews;
- a picture of the chart for social previews (`og:image`), rendered by the server's own chart renderer
  (SkiaSharp already draws the hosted chart server-side);
- **Open the live chart**, which opens the terminal viewer;
- the report link and the advice line.

## The app and an account

Cody asked: should someone using the downloaded app (Windows, Mac, Linux, or a local WebHost) be able
to sign in to their website account? Someone may open Settings (F12), look for their account and find
nothing. Since the server never stores API keys, is signing in worth it for chart settings, or only
for shared charts? And how would the app show a shared chart?

**Recommendation: yes, allow it, as an optional connection and never a gate.** The app must keep
working fully with no account, exactly as now.

What signing in is for, in order of value:

1. **Sharing your own charts.** The owner's live copy has to live on the server so viewers can reach
   it, and the server has to know whose it is. This is the one thing that cannot work without an
   account.
2. **Your charts in both places (later).** Your tabs, drawings, notes, indicator templates and alert
   definitions, set up at home in the app and there in the browser on your phone. Start with two
   plain actions, **Copy my website charts here** and **Copy these charts to my website account**,
   instead of live sync: they cannot conflict, and real sync can come after if people want it.
3. **The leaderboard and paper account**, which already live in the website account.

**Settings alone are not a reason.** Speech, sounds and keys depend on the machine and the screen
reader, and differ between a desktop and a browser on purpose. They can be in the copy later; they
are not why anyone would sign in.

**API keys never leave the machine, signed in or not.** Signing in sends nothing about your venues.
The sign-in itself is a token kept in the same protected store as the keys.

**Viewing a shared chart needs no account**, in the app as in the browser: the link is the
permission (Cody's link-only answer).

### An Account tab in Settings

Even before any of this is built, Settings could have an **Account** tab, so the person looking for it
finds an answer instead of nothing: "You do not need an account to use this app. An account on
accessibletrader.com lets you share your charts. Sharing from the app is coming." With a link to
create one. When it is built, the tab gets **Sign in**, the account's name once signed in, and
**Sign out**.

**How the sign-in works:** the app opens the website's sign-in page in the browser, where the password
manager and the screen reader already work. After signing in, the site hands a token back to the app
(the way `gh auth login` works: a one-time code, or a return to a local port). The app never sees the
password. The account page lists **Devices signed in**, each of which can be signed out from there.

### Viewing a shared chart in the app

- **Open shared chart** in the Go bar (`OPEN`) and the tab menu: paste the link, press Enter. Later,
  an "Open in the app" button on the website's `/s/<id>` page, through an `accessibletrader://` link
  the installers register.
- The app fetches the share from a small public API on the terminal service: `GET /terminal/api/s/<id>`
  returns the tabs, notes and update log as JSON, and `/terminal/api/s/<id>/live` streams each change
  as it happens (server-sent events; one connection per viewer, a few bytes per change).
- The share opens as read-only tabs, named and refusing edits exactly as in the browser (the same
  `SharedViewer` flag in the app's own `WorkspaceStore`).
- **Prices come from the app's own feeds**, not from the server: the share says "BTCUSDT on Bitstamp,
  4 hours" and the app loads it the way it loads any chart. The server only carries the chart's
  description and its changes, which is very little load, and a stock share can open in the app on
  the viewer's own Twelve Data key.
- **One message format for both.** The in-process hub for browser viewers should send the same JSON
  change messages this API streams, from the start. Then the browser and the app follow a share the
  same way, and a signed-out browser viewer could even be a client of this API rather than of the hub.

## Remote assistance (Cody, 2026-12-29)

Cody, 2026-12-29: someone who needs help creates an ID and gives it to a helper; the helper "presses
the shortcut and pastes in the id and then that person can control your chart by toggling local or
remote". It is for asking for help and for showing someone a workflow. **Status: design only,
nothing built.** His answers:

1. Mainly for **requesting help**, so the feature is called **Request remote assistance**. The
   other direction (a teacher letting students follow) is Follow Cody above, for later.
2. **Both people are signed in** to a free account.
3. **The website terminal first**; the app later.
4. **No trading through it, ever:** no order from the trading dashboard, the order book, the chart's
   quick-place keys or the Go bar, live or paper.
5. **Ctrl+Alt+R** connects and disconnects; a second command switches between the two charts.
   (Alt+F2 was the first idea; GNOME and KDE take Alt+F2 for their run box before the browser sees
   it.) Ctrl+Alt+R and Ctrl+Alt+Shift+R are both unbound today; the Go bar word `REMOTE` is free.
   Firefox on Linux uses Ctrl+Alt+R for Reader View, so check that keyboard.js stops it first.

### How it goes

Sam needs help, Cody helps.

1. **Sam presses Ctrl+Alt+R.** A short dialog: **Ask for help** or **Help someone**. Sam picks Ask
   for help and hears: "Your assistance ID is K 7 M 4, Q P 2 X. It is copied. Give it to the person
   helping you. Waiting for them. Press Ctrl+Alt+R to cancel." The ID is eight characters with no
   look-alikes (no 0/O, 1/I/L), read in two groups, valid for 10 minutes or one connection.
2. **Cody presses Ctrl+Alt+R,** picks Help someone, pastes the ID (spaces, dashes and case ignored)
   and presses Enter. He hears "Waiting for Sam (…4b2c) to allow it."
3. **Sam is asked:** "Cody wants to control your chart. Allow or Deny." Nothing happens without
   Allow. The name is the helper's display name, which Help someone asks for if it is empty.
4. **Connected.** Cody hears: "Connected to Sam's chart. Press Ctrl+Alt+Shift+R to switch between
   your chart and Sam's. Press Ctrl+Alt+R to disconnect." A tab named **"Sam's chart, remote"** opens
   for him and becomes the current tab, so the switch always says which chart the keys go to. Sam
   hears: "Cody is connected and can control your chart. Press Ctrl+Alt+R to end it at any time."
5. **Cody drives.** On the remote tab his keys act on Sam's chart: arrowing, panes, zoom, chart type
   and scale, symbol and timeframe, adding and removing indicators, drawings, switching among Sam's
   chart tabs. Dialogs (Alt+A, Properties) open on Cody's screen; what he commits lands on Sam's
   chart. The cursor is shared: when Cody arrows, Sam's cursor moves and Sam hears the bar.
6. **Ctrl+Alt+Shift+R** on Cody's side jumps between Sam's chart and Cody's own last tab. On Sam's
   side it does nothing for now (Cody, 2026-12-29: "No pause or resume for now"); Sam ends the
   session with Ctrl+Alt+R.
7. **Either side presses Ctrl+Alt+R** and it ends at once, no question asked: "Cody disconnected."
   It also ends when either signs out or closes the terminal, and after 30 minutes with no key from
   the helper.

### What each hears

- **Sam hears the result of every change in his own voice and settings, and the key that did it:**
  "Cody pressed Alt+A, Add Indicator. Cody added RSI 14." The key echo is what teaches; it is on by
  default, with a setting to turn it off. Arrowing is not echoed, only the bar Sam would hear.
- **Cody hears his own speech** for everything he does, as on his own chart.
- Sam can still press keys during the session; the last key wins.

### What a helper can never do

An **allow-list**, not a block-list: the helper's actions that reach Sam are only chart viewing and
chart changes. Everything else is refused with "Sam's chart only takes chart changes from a helper",
including:

- **every order**, live or paper: dashboard, order book, quick-place keys, Go bar order words, closing
  positions, the dead-man's switch;
- API keys (Alt+K), Settings, accounts and the account page, plugins, Pine scripts, data import and
  export, alerts (they would email Sam), sharing.

Enforced on the server, the way read-only is (above): the hub carries only allow-listed actions, so an
order never travels from Cody's session to Sam's. Tests:

- every `SystemCommand` and `WorkspaceAction` is classified as allowed for a helper or not, and a new
  one with no classification fails the test;
- a helper's session sends each refused command and action, and Sam's state, orders and paper account
  stay byte-identical;
- an allowed change from Cody reaches Sam's chart and is spoken there with its key echo.

### How it is built

The same in-process hub as shared charts (both people are signed in to the terminal service), so the
two features share their hardest part: the hub, the JSON form of an action, and the classification of
every action. Cody's circuit holds a copy of Sam's chart state for the remote tab; Cody's allowed
actions go to Sam's circuit, are checked against the allow-list there, run through Sam's
`WorkspaceStore`, and the new state comes back to Cody. Bars come from the server's own sources, so
both see the same bars.

**As built (piece 2, 2026-12-29):** what crosses is not an action but the tab's saved form
(`LinkedTabForm`): Cody's change is captured as the form of his remote tab, sent, checked by the hub
and by Sam's side (`TryRead`, `Crosses`), and applied on Sam's tab in front in one step
(`LinkedTabApplier`, `WorkspaceInitializer.ApplyLinkedForm`); Sam's own changes go back the same way.
Remote assistance works on Sam's tab in front, like one shared screen: Cody's next and previous tab
switch Sam's tab, and Sam switching tabs moves Cody too. A viewer's shared tab in the background
keeps only the latest form and applies it on switching to it, saying what changed while away. Zoom
and scroll are each person's own and are not sent.

**As built (piece 3, 2026-12-29):** `RemoteAssistHub` and `SharedChartHub` in
`AccessibleTrader.WebHost/Services/Sharing/`, one of each for the server, registered only when the
service runs hosted. Every call takes the caller's user id, which the page's attachment reads from
the server's own sign-in, and checks it against the session or share. Each form is read and cleaned
by the hub before it is passed on. A page closing ends only the sessions that page was in, so a
person with the terminal open twice keeps the other. Who is told what is said after the hub's lock is
let go, and one page that fails to hear does not stop the others.

**As built (piece 4, 2026-12-29):** `ISharedChartStore` with `AuthDbSharedChartStore` (tables
`SharedCharts` and `SharedChartChanges` in auth.db). The hub keeps live shares in memory and loads a
share from the store the first time anyone asks for its link after a restart. A row is never deleted,
so a stopped or taken-down link id is never live again; its form and log are cleared. Remote sessions
stay in memory. Sharing checks the display name, then the confirmed email, then the 20-share count
(from the store, under the start lock).

Limits: one helper per session; a new ID for each request; five wrong IDs a minute per account; a log
line per session (who connected to whom, when, how long), not what was done.

**The app, later:** two apps would meet through a relay on accessibletrader.com, and a chart fed by
the person's own exchange keys cannot be loaded by the helper, so either Sam's app sends its bars along
or remote assistance in the app works on public data only.

## Accessibility requirements (accessibility lead, 2026-12-29, before any code)

Reviewed from this design before building; these bind both features.

**Dialogs.** The Share dialog and the Remote assistance dialog are real modals (role dialog,
aria-modal, labelled by a visible heading, described by their one-line explanation). Escape closes;
focus returns to what opened it (the chart, cursor unchanged).
- Share: focus starts on the **read-only link field with its text selected** (an `<input readonly>`
  with a visible label, never plain text), with a **Copy link** button beside it. "Link copied" is said
  only when the clipboard write really succeeded; otherwise "Could not copy. The link is selected,
  press Ctrl+C." Each message is said once: through the app's speech or the live region, not both.
- Stop sharing and New link ask first ("Stop sharing? Viewers keep a frozen copy."), Cancel focused;
  after New link, focus goes to the link field with the new link selected.
- Remote assistance: a radio group (Ask for help, Help someone) in a fieldset with a legend, focus on
  the first; choosing Help someone shows the ID field and moves focus to it. A bad ID marks the field
  invalid with the message tied to it ("Not a valid ID").

**The Allow or Deny prompt** (the asker's side) is an alertdialog, said through speech too, and:
- **Deny is first and focused; Enter does not allow.** The Allow button is named "Allow Cody to
  control my chart", so a stray Enter or Space while arrowing can never grant control.
- It names the helper by display name **plus the last 4 characters of their account id**, so nobody
  can call themselves "Sam's support"; display names are capped (30 characters) with control and
  direction-override characters stripped, and every user-written text (names, titles, notes) is
  spoken as plain text, never markup.
- It says what the helper can see and do: "Cody (…7f3a) wants to control your chart tabs. They can see
  and change your charts. They cannot place orders or see your accounts or keys."
- The request **expires after 2 minutes** (said at the start); no answer means Deny; both sides hear
  "Request expired, no access was given." Focus returns to where it was.

**Session messages are never muted.** The prompt, "connected", "disconnected" and "stopped sharing"
go on a channel neither F2 nor Shift+F2 mutes: someone muted must still know a person has control of
their chart. While connected, a visible **End remote assistance** button stays on screen for both
sides, besides Ctrl+Alt+R, which must work from anywhere, a text field or a dialog included. A minute
before the 30-minute idle end, the asker hears "Remote assistance ends in 1 minute."

**Live updates and the key echo** are on the F2 channel (things you asked for) and polite, never
assertive: queued while the person is arrowing (said 500 ms after their last arrow), coalesced over
the 2-second pause, capped ("Cody made 6 changes. Press the log key to hear them."). The key echo and
its result are one sentence. Arrow runs are not echoed; **typed text is never echoed** ("Cody typed in
the symbol field"). The update log key also lists a remote session's echoes.

**Read only.** A chart-changing key on a read-only tab says the full message the first time and only
"Read only" for repeats within 10 seconds; the tab shows a "Read only" text badge, not colour alone.

**Last changed** is said as relative plus absolute ("12 minutes ago, at 14:05"; "just now" under a
minute; "yesterday at 14:05"; the date after a week), on switching to the tab and in the log, never on
a timer. The visible text carries the time zone; the signed-out page uses `<time datetime>` with an
absolute time.

**Keys.** Match `event.code` (KeyR), not `event.key`; Ctrl+Alt is AltGr on European Windows layouts,
so check `getModifierState('AltGraph')`. Firefox on Linux uses Ctrl+Alt+R for Reader View (keyboard.js
must stop it, tested). **On a Mac, Ctrl+Option is VoiceOver's own modifier**, so Ctrl+Alt+R may never
reach the page there: the Go bar word `REMOTE` and a changeable key are the way in, and the manual says
so. Ctrl+Alt+Shift+R with no session, or on the asker's side, says why it does nothing.

**The signed-out page** (stage 2): one h1 (the title), h2 sections, landmarks, a skip link; "Open the
live chart in the terminal" first in main; the chart picture's alt is a short summary, with the same
facts in text and a table (symbol, venue, timeframe, chart type, indicators and settings, drawings
with prices and notes, the latest bar); notes as a list with their times; "Report this chart"; the
advice line in text.

**Testing before release:** NVDA with Firefox and Chrome, JAWS with Chrome, Orca with Firefox,
VoiceOver with Safari: the modal focus, the prompt while arrowing, copy messages, read only, and the
key echo with F2, Shift+F2 and both muted.

## Piece 5 plan, reviewed by the accessibility lead (2026-12-29, before the dialogs are written)

Accepted in full; these bind the dialogs on top of the requirements above.

1. **The Share key does not publish.** Ctrl+Alt+Shift+S (and the Go bar word SHARE) opens the Share
   dialog on a focused "Share this chart" button; Enter starts sharing and moves focus to the link
   field with the link selected. Escape or Close before that shares nothing. A tab already shared
   opens straight on its link. (Cody said "click share and a modal pops up with the url"; this adds
   one Enter so a stray key press while arrowing can never make a chart public. Tell Cody.)
2. **Confirms replace the dialog's content in place**, never a nested modal: the heading becomes
   "Stop sharing?" (or "Make a new link?", "End remote assistance?"), the container is an
   alertdialog while it shows, Cancel is first and focused, Escape acts as Cancel (a second Escape
   closes the dialog), and Cancel puts focus back on the button that asked.
3. **Update log: oldest first**, an ordered list under a heading "N changes, oldest first", each line
   "12 minutes ago, at 14:05 UTC: Cody added RSI 14." with `<time datetime>`, the remote session's
   key echoes included.
4. **The connected region** is `role="region"` named "Remote assistance", not live (the messages
   already speak), placed just before the tab bar, removed when the session ends: "Remote assistance
   with Cody (…7f3a)." and a button "End remote assistance".
5. **Names carry the account suffix on both sides**: Sam's prompt names "Cody (…7f3a)"; the helper's
   wait says "Waiting for Sam (…4b2c) to allow it."
6. **Messages and channels:** the prompt, connected, ended, expired, the 1-minute warning (asker
   only), "stopped sharing" and the viewer's opening line (an answer to their own action) on the
   Interface channel; live changes on F2. Each copy result is said once, by speech or a live region,
   not both. Tested with F2 and Shift+F2 both muted.
7. **Ctrl+Alt+R works from anywhere**, the Share dialog and the Allow or Deny prompt included; its
   confirm replaces whatever dialog is on top.
8. **The helper's remote dialog lists Sam's tabs** to pick from (browsers keep Ctrl+Tab).
9. **Small text rules:** "Left out: My script (scripts are not shared)"; viewers are counted, never
   named; the help line in each dialog names the Go bar words for Mac VoiceOver users; a missing
   display name says "Choose a display name first" with a link to the account page, for the helper too.
10. **Keys:** AltGr (German layout) and Firefox Reader View on Linux are checked by test.

### As built (piece 5, 2026-12-29)

- `LinkedChartsAttachment` (WebHost, one per hosted page, registered as both `ILinkedCharts` and
  `ILinkedChartsPanel`) joins the page's tabs (`WorkspaceLinkedTabSurface`) to the two hubs. It sends
  a tab's form only when it differs from the last one sent, so price ticks cost nothing against the
  30-in-10-seconds limit. The helper sends nothing until the remote tab has Sam's chart in it.
- `ShareChartModal`, `SharedChartLogModal`, `RemoteAssistModal` and `RemoteAssistBanner` (the
  connected region) in the Razor library, each rendering nothing without an `ILinkedChartsPanel`.
  `LinkedTime` in Core words every time.
- The lead's review of the drafts changed: a question is a new element (`@key`), so the alert dialog
  it becomes is announced; refusals are said by speech and not also tied to the field; the ID field
  is no longer described by its spelling (it was read twice); the ID is selected on open; the Allow
  button keeps the suffix; the dialog closes when the request expires, is cancelled or ends; the ask is
  not said as well as shown; the confirm buttons are "Keep sharing", "Keep this link", "Keep waiting"
  and "Keep it going"; "last Monday" not "on Monday"; the log list does not scroll inside the dialog;
  the region's border is the accent colour, not the focus ring's.
- The lead's review of the built dialogs (no Critical) changed: focus to the chart when the region
  goes while its End button had focus (S1); the region tagged `data-background-region` so it is inert
  behind a dialog (S2); choosing Help someone no longer moves focus (WCAG 3.2.2); a refused Get an ID
  keeps focus on the button; editing the ID clears `aria-invalid`; no redundant `role="region"`.
  Left: whether VoiceOver reads the Allow prompt's description (who is asking) on open; Cancel then
  Escape from the region's End lands on the chart, not back on the region (accepted).
- Not built: rule 7's replacing of another open dialog, rule 8's list of Sam's tabs, rule 9's link to
  the account page in "Choose a display name first" (it is a sentence for now), and rule 10's AltGr
  and Reader View checks for the new keys. Each is in `docs/TODO.md`.

## Piece 6 plan: the shared link's page, reviewed by the accessibility lead (2026-12-29)

What opens at `/terminal/s/<id>`, signed in or a guest. Guests already reach the terminal (the guest
cookie covers `/s/<id>`); only the route is missing. Starting a share, helping and publishing still
need an account, checked on the server.

- **P6a route.** `@page "/s/{ShareId}"` renders the same shell as Home and opens the share instead of
  the first-visit chart. A link already open brings its tab to the front ("Already open." and the
  tab's name). The download says, and shows, "Shared charts open on the website only."
- **P6b follow.** The page's attachment follows the share and opens a read-only tab. Said once, on
  the Interface channel, with no separate tab-change speech: "Cody's shared chart, BTCUSDT 1h on
  kraken. Read only. Last changed 12 minutes ago, at 14:05 UTC." For a guest, the guest notice comes
  after it. Refusals open no tab, are shown as well as said, and focus goes to the chart as on a first
  visit: "This chart is no longer shared. No tab was opened." / "Too many people are viewing this
  chart. Try again later. No tab was opened." / "You are following too many shared charts (5). Close
  a shared chart first." Changes in front: on the Chart channel, polite, close ones in one line.
  Behind: the latest kept, and "While you were away, Cody changed ..." once on switching to it.
  Stopped: "Cody stopped sharing. This copy is frozen, and you keep it." Taken down: "This chart was
  taken down." said before the tab closes.
- **P6c Copy to my charts** stops following: "Copied to your charts. This tab is now yours to edit.";
  a guest: "Copied for this visit. Sign in to keep it." Same words from the key and from COPYTAB.
- **P6d** `noindex` (meta and `X-Robots-Tag`) and `Referrer-Policy: no-referrer` on `/s/*`, signed in
  or not; the logs keep a link's first 6 characters, never the whole link, and a remote assistance
  ID's first 3.
- **P6e** the strip and the Report dialog (rules below). Reports go to the site's owner by email,
  limited (3 an hour a page, 50 a day for the site); the chart's owner is not told.
- **P6f** takedown for the admin: a loopback-only endpoint (curl over ssh on the server), so viewers
  already watching are told at once (changing the row alone reaches them only after a restart).

Rules from the lead:

1. Title on `/s/<id>`: "Cody's BTCUSDT 1h (shared) - Accessible Trader", the name cut to 40 characters
   with control characters out; it follows the front tab to and from a viewer tab.
2. The opening line once, on Interface; no tab-change speech for this open.
3. Focus where a first visit puts it; refusals visible and said, never speech only.
4. Already open: front, "Already open." and the tab name, not the opening line.
5. Live changes polite on the Chart channel (F2 mutes them; the strip shows the state), batched.
6. Catch-up on switching, once; not the live lines as well.
7. The strip: `<section aria-labelledby>` with a visually hidden h2 "Shared chart"; "Read only.
   Shared by Cody. Not investment advice."; "Last changed <time datetime>...</time>"; buttons "Copy to
   my charts" and "Report this chart"; no live region, no `role`.
8. Placed like the remote assistance region, between the toolbar and the tabs, inert behind dialogs,
   shown only while the front tab is a viewer tab; appearing and going is not announced, and does not
   move focus.
9. "Last changed" is redrawn on a change or a tab switch, never on a timer (the "ago" can go stale;
   the clock time stays right).
10. The tab's name says shared (it does since piece 1) and, once stopped, frozen.
11. Report dialog: h2 "Report this chart"; reason as a fieldset "Reason" with four radios (Spam,
    Misleading, Abusive, Other), none chosen, required: Send with none shows and says "Choose a reason."
    and focuses the first radio; "Details (optional)" textarea, 1000 characters, hint tied by
    describedby; Send and Cancel, Escape cancels; focus on open the first radio, on close back to what
    opened it, or the front tab if the strip is gone; Send disabled while sending; text kept on a
    failure.
12. "Report sent. Thank you." once, then close; "Too many reports. Try again later." once, shown in the
    dialog, which stays open with focus on Send.
13. Copy: the strip goes, focus to the tab or chart, never the page.
14. Takedown said before the tab closes, also when the tab was behind.
15. The download's sentence visible as well as said.
16. Strip contrast, focus visible, reflow at 320 px.

### As built (piece 6, 2026-12-29)

- `SharedChartAddress` reads `s/<link>` from the page's address (letters, digits, `-` and `_`, at most
  64 characters); startup opens it in place of the first-visit chart and puts its line first in the
  greeting. The download has no shared charts and says so, shown and said. A guest at the guest limit
  keeps the link through sign-in (`returnUrl`).
- `LinkedChartsAttachment` follows up to 5 shared charts a page (`MaxFollows`), opening each in the
  empty first tab or a new one, read only. A change in front is said on the Chart channel; one behind
  is kept (the latest only) and said once on switching to it, "While you were away, ...". Copy to my
  charts (strip, key or COPYTAB) stops following. Report this chart (strip or Go bar REPORT) sends
  `SharedChartReports` mail to support@ with the full link and the takedown line; 3 an hour a page,
  50 a day for the site; the chart's owner is not told.
- `SharedChartTakedown`: `POST /admin/shares/<link>/takedown`, loopback only and refused (404) when
  any forwarding header is present, so nothing through nginx reaches it. Recipe and the nginx
  access-log masking in `docs/SERVER_SETUP.md`.
- `/s/*` answers with `Referrer-Policy: no-referrer` and `X-Robots-Tag: noindex, nofollow`, and the
  page has the matching meta tags; the logs keep a link's first 6 characters.
- `SharedChartStrip` (above the tabs, under the remote assistance region) and `ReportSharedChartModal`.
- Deviations, each accepted by the lead's review of the built code: stopping leaves the viewer an
  **editable** copy, not a frozen one ("Cody stopped sharing this chart. The tab stays, as your own
  chart."; the Share dialog's question says the same), so rule 10's "frozen" no longer applies; a
  takedown closes the tab first and then says "This chart was taken down. Its tab is closed.", since
  the close says the tab now in front and would cut the line off (rule 14); changes are not batched
  on the viewer's side (the owner's side already sends at most one change per pause); the follow
  limit adds "No tab was opened."; the title is "Accessible Trade Terminal: Cody's BTCUSDT 1h on
  kraken (shared)", the app's own name (rule 1's suffix was a slip); a link that did not open shows in
  the strip's place with a Hide this message button, not as a live region; Send uses `aria-disabled`
  while sending; "Choose a reason." is a paragraph tied to the fieldset by `aria-describedby`.
- The lead's review of the built code changed: the strip is told when another tab comes to the front
  (it was only told on a change, so switching left it stale, rule 9); when the strip goes while one of
  its buttons has focus, focus goes to the chart if nothing else has it (rule 8); closing Report this
  chart puts focus back on what opened it (`ModalStack.ReturnsFocusItself`, mirrored in keyboard.js;
  the chart if the strip is gone; rule 11); a link that did not open still sends focus to the chart
  with session resume off (rule 3); a test on the real store that a new tab and its link say nothing
  (rule 2).
- Unverified: a link whose tab is already open, if the page's store outlives a reload, brings the
  tab forward and says "Tab n: ..." before the greeting's "Already open."; the page title's wiring in
  `MainLayout` has no test; the Report dialog at 320 px is not checked.

- Cody 2026-12-29, after piece 6: "shared links should skip the guest limit." `GuestGateMiddleware`
  lets a new guest past the limit only for a link `SharedChartHub.HasRoomToFollow` (shared now, a
  viewer place free); anything else at `/s/` goes to sign in with `returnUrl` as before.
- Cody 2026-12-29, after the helper's tab bar: "shared chart guest viewers should NOT count towards
  the limit. they're simply viewing so no limit is fine." The gate marks a guest who opens a live
  link as viewing (`GuestSessions.Viewing`), and `LiveCount` leaves them out; opening the chart's
  own address takes a place (`UsingTheChart`) and needs one free. A guest already in a place keeps
  it. The sweeper drops a mark five minutes on with no tab open. Cody also agreed, same message:
  the owner is not told of a report, takedown stays a curl over ssh, and stopping a share leaves
  viewers an editable copy. With SSO on, the login filter passes `full=1` on as
  `reason=guest-full` for codyhurst.com's notice (cody-79's side). Found doing it: the gate wrote
  the link's `returnUrl` without `/terminal`, so SSO dropped it (home instead of the link) and the
  local sign-in redirected to `/s/<link>` outside the terminal; fixed, with a round-trip test.

### As built (piece 7, 2026-12-29)

- `USER_MANUAL.md`, Customizing: "Shared charts and remote assistance (website)", every quote
  taken from the code. Found while writing it: on the website Ctrl+Tab is the browser's, so a helper
  steps through the other person's tabs only with Go bar `TABN`/`TABP` (filed in TODO for Cody).

### A share belongs to its tab (Cody, 2026-12-29)

Cody: "On the page refresh, the link should be tied to the tab, whether the chart is on screen or
the person who shared the link is signed out. if the tab or workspace go away then yes the link
should no longer work."

- The saved tab (`TabConfiguration.SharedChartId`) keeps the share its owner's tab sends to; a
  followed or helper tab keeps none. `LinkedTabForm` drops it both ways, so it never crosses.
- A restore puts it back as the tab's `SharedOwner` link, on one tab only (opening the same
  workspace again as new tabs gives the copy none) and only for an id shaped like a link's.
- `ILinkedChartsPanel.TabsRestored`, called by startup after the session resumes (or does not):
  a restored link whose share ended, or is not this person's, is cleared; a share of this
  person's that no tab carries, on this page or any open one, is stopped.
- Open pages hold their shares on the hub (`Hold`/`Release`, counted), so a reload whose old page
  Blazor still keeps, or a second page of the same person, never stops a share another page has.
- On a page, a share whose tab is gone (closed, or a workspace loaded in place of the tabs) stops
  at once. A page closing (reload, sign out) releases its holds and stops nothing.
- Starting, stopping or renewing a share saves the session at once, so a reload a moment later
  finds the share on its tab.

### A helper helps several people (review part E, 2026-12-29)

Up to 5 sessions per helper (`LinkedChartsAttachment.MaxHelping`), state per session id, one
`IRemoteAssistSide` adapter per helped session. The remote tab is "SYMBOL tf, Sam's chart, remote"; a
same-name clash puts "Sam (...4b2c)" in the later tab's TabLink. Ctrl+Alt+R: on a remote tab it opens the
end question for that person (`OpenRemoteAssistEvent.SessionId`), else the list. Ctrl+Alt+Shift+R toggles
the last remote tab and the last own tab. A background remote tab keeps the latest form only.
`RemotePanel.People` lists the people for the dialog and banner.

### The helper's tab bar (Cody, 2026-12-29)

Cody: "the remote person should do ctrl alt shift t then press the number of the tab they want or
use the arrows."

- `RemoteAssistHub.Tabs` (from the person helped only): their tab names, the front index and the
  last choice answered, to the helper's `TabsArrived`. `RemoteAssistHub.TabGo` (from the helper
  only, taking a move like `TabStep`): an index, the name the helper saw, and a choice number, to
  the person's `TabGoAsked`, which brings that tab up only if its name still matches.
- `ILinkedTabSurface.Names()`: "SYMBOL timeframe", "New Tab", plus ", shared" or ", read only".
- `ILinkedChartsPanel.RemoteTabs` is the list while the helper's front tab is the remote one;
  `RemoteTabGo(index)` chooses. `TabBar.razor` renders it in place of the helper's own tabs.
- Accessibility lead rules (before): same element and key, a fresh element when the mode changes
  with focus kept, a visible caption naming whose tabs, hints in `aria-describedby`, no close or +
  buttons, Insert/Delete refused by name, Escape back to the helper's own tabs, a closed tab said
  only when it was the one the helper was on, and a border so it is not told by colour alone.

## Build plan (2026-12-29, after the code map)

The code has no tab ids, keeps only the front tab's fields live, and has one `WorkspaceStore` per
browser session. So the two features share one mechanism, **tab sync by saved form**:

- A tab carries a **link** (`TabLink` on the live state and on `TabSnapshot`, so it travels with
  the tab through switching and closing): owner of a share, viewer of a share, or a helper's remote
  tab. A new tab has none.
- What crosses between people is **only a tab's saved form** (`TabConfiguration`: chart, chart type,
  scale, indicators, drawings, pane heights), plus a bar time for the shared cursor and a key-echo
  sentence. Never an action object, an order, a key or a setting: an order cannot travel from a
  helper to Sam because nothing that carries one crosses. Pine and custom-script series are stripped
  on the way in for stage 1 (the receiving side rebuilds every series from its config through
  `RestoreSeriesFromSaved`, on its own bars).
- The receiver diffs the incoming form against its tab and applies the difference (identity, style,
  scale, series added, removed or changed) inside a **linked-apply scope** the store lets through,
  then says the difference in one sentence ("Cody added RSI 14").
- **Where it is enforced.** The real line is the server's hub: only a share's owner may publish to
  it, only the connected helper may send to a remote session, and only a validated `TabConfiguration`
  is accepted. The store cannot refuse by action type, because a viewer's own tab loading its bars
  dispatches the very same actions (`SetIdentity`, series updates) that a change would.
- **What the person hears** is decided in `CommandDispatcher`: every `SystemCommand` is filed in
  `LinkedTabCommands` (View, ChartChange, NotOnRemote, NotOnLinked, TabSwitch) and
  `LinkedTabTests` fails on a command filed nowhere. A **viewer** tab refuses chart changes and
  scripts ("Read only. This is Cody's chart. Press Ctrl+Alt+Shift+D to copy it to your charts.",
  then "Read only." for the same refusal within 10 seconds), on the Interface channel, which F2 and
  Shift+F2 never mute. The viewer's own dashboard, alerts and settings still work there.
- A **helper's** remote tab edits locally as usual (dialogs and speech work unchanged); after each
  commit its saved form goes to Sam, whose tab applies it; Sam's changes come back the same way. Last
  write wins. Orders, the dashboard, keys, settings, alerts, scripts, data and sharing are refused on
  the remote tab, and closing it says to end the session with Ctrl+Alt+R. Next and previous tab move
  among Sam's tabs; browsers keep Ctrl+Tab for themselves, so on the website the helper's remote
  dialog (Ctrl+Alt+R while helping) also lists Sam's tabs to pick from.
- The hubs (`SharedChartHub`, `RemoteAssistHub`) are WebHost singletons registered only in hosted
  mode, with a scoped per-session attachment like `PaperAccountAttachment`.

Pieces, each tested and merged to local main as it is done: (1) the link, the command
classification and the spoken refusals (done 2026-12-29); (2) capture, diff, apply and describe; (3) the command
allow-list; (4) the hubs and their attachments, hosted only; (5) the share and update tables and the
limits; (6) the dialogs, keys, tab names and Go bar words (accessibility lead before and after);
(7) the `/terminal/s/<id>` route for signed-in and signed-out viewers; (8) docs and the manual.

## Order of work

0. **Chart notes on a tab** and an **Account tab in Settings** that explains itself. Both are useful
   on their own, before any sharing, and work in the app with no account.
1. **Share and view, signed in.** The table (with a list of tabs per share), the Share dialog, the
   read-only tab with its name and message, server-side refusal, the hub with the shared JSON change
   format, spoken updates and notes, the update log, Copy to my charts, Stop sharing and New link,
   notes on drawings, and the abuse basics (ids, noindex, report, takedown, limits). Crypto and keyless
   sources only.
2. **Signed-out viewers** on the anonymous route, and the website page with the picture and notes.
3. **The app:** the public share API, Open shared chart in the app, then sign-in from the app and
   sharing from it.
4. **Stocks and forex**, after the Twelve Data check.
5. **Remote assistance** (website, both signed in), built **together with stage 1** (Cody,
   2026-12-29: "I'd like both to be built at the same time"), on the same hub and action
   classification.
6. **Later:** copying charts between the app and the website account, Follow Cody, Snapshot, the
   `accessibletrader://` link, an owner's opt-in to listing, remote assistance in the app.

A rough guess: stage 1 is about a week of work, stage 2 a few days, plus testing and Cody listening to
it. Real-time sharing is the larger part of stage 1; the rest reuses what exists.

## Questions still open for Cody

1. If he changes the symbol or timeframe on a shared tab, should viewers follow? (Assumed **yes**
   above: the share is "my live chart", whatever is on it.)
2. Spoken updates on by default for viewers? (Assumed **yes**, short, with the setting to turn off.)
3. The key for Share this chart, and for the update log.
4. Should an owner be able to see who is viewing, or only how many? (Assumed **only how many**.)
5. ~~The recommendations of 2026-11-22 above~~ **Accepted** (Cody, 2026-11-22: "I like your
   additions to the shared charts implementation, file that in the doc"): a share is one tab by
   default or several picked tabs, never the session; on/stopped with the same link, plus New link;
   chart notes saved with the tab and shared with it; sign-in from the app allowed but optional, for
   sharing first and copying charts later, never for keys; viewing a share needs no account anywhere.
   They are part of the design now, not proposals.
6. ~~Remote assistance questions~~ **Answered** (Cody, 2026-12-29): no pause or resume for now; the
   helper moves among **all** of Sam's chart tabs; the helper **sets a display name first**; **both
   features are built at the same time**, website only ("I don't know how shared charts would work
   locally so website only"). Shared charts: "click share and a modal pops up with the url to copy
   and then anyone can view it and whatever you're doing to the chart and a last updated/changed
   timestamp so people know how recently someone changed the chart if they weren't viewing it during
   the change". So viewers follow everything (question 1 is yes), anyone can view (signed-out
   viewers, stage 2, are in), and every shared chart says when it last changed (below).
7. The relay (Cody, 2026-12-29: "build the relay server in the best way you can think of, make it
   secure ... this is just for the vps, no one else will be running it but me"): both features are
   website only, and every person on the website is in the one terminal service on the VPS, so the
   relay is a hub inside that service, switched on only on the hosted server. It opens no new port,
   uses the same sign-in, and is not in the downloads (the download's WebHost refuses to start it).
