# Shared charts and remote assistance: design and what shipped

Written 2026-11-22 from a discussion with Cody, extended 2026-12-29 with remote assistance and built the
same day. **Shipped in 2.22.0, website only** (the download says "Shared charts open on the website
only."). What was built and its caveats are in `CHANGES.md`, 2.22.0; what is still open is in `TODO.md`.
Nothing here has been tried by two people in two real browsers.

Cody's answers are the basis of everything below:

1. **Live, not frozen.** "I'll update it in realtime and want people to see so they can keep that
   open and when I update it, it updates it in realtime in their view", with a "read only" tag on
   the tab when a viewer switches to it.
2. **Anyone can share**, and every shared chart is read-only to everyone but its owner, "so people
   can't mess up your own charts".
3. **Link-only.** No public gallery.
4. **Click share and a modal pops up with the url** to copy, and a last-changed time "so people know
   how recently someone changed the chart if they weren't viewing it during the change".
5. **Both features at the same time, website only** ("I don't know how shared charts would work
   locally"). The relay is a hub inside the hosted terminal service ("build the relay server in the
   best way you can think of, make it secure ... this is just for the hosted site"): no new port, the
   same sign-in, and not in the downloads.

The point, in Cody's words: "this way I can do analysis and share my analysis with people", the way
TradingView lets you share a chart only you can change.

## What shipped

**A share is one tab.** "Share this chart" (Ctrl+Alt+Shift+S, Go bar `SHARE`) shares the tab you are on,
never the session, which holds paper positions, alerts and private data. It needs a display name
(shown on every shared chart) and a confirmed email address, and each refusal says where to fix it.
Up to 20 live shares per person and 200 viewers per share.

- **The Share key does not publish.** It opens a dialog on a focused "Share this chart" button; Enter
  shares and moves focus to the read-only link field with the link selected. Escape before that shares
  nothing, so a stray key while arrowing cannot make a chart public.
- **Live.** The owner's committed changes reach viewers within about a second. What crosses is only
  the tab's saved form (`LinkedTabForm`: chart, type, scale, invert, indicators, drawings, pane
  heights). Never an order, a key or a setting. Zoom and scroll stay with each person. Pine and C#
  scripts, plugin indicators and My Data stay with the owner.
- **The link belongs to its tab** (Cody: "if the tab or workspace go away then yes the link should no
  longer work"). It survives a reload, closing the browser, and signing out and in. Closing the tab, or
  loading a workspace in place of the tabs, stops the share. Open pages hold their shares on the hub
  (counted), so a reload or a second page of the same person never stops a share another page has.
- **Stop sharing and New link** ask first, in the same dialog (never a nested modal), with the safe
  choice focused. Stopping leaves viewers their tab as their own editable chart (Cody agreed). A New
  link kills the old one. A stopped or taken-down link id is never live again.
- **Update log** (Go bar `SHARELOG`): every change, oldest first, with times said as "12 minutes ago,
  at 14:05 UTC".
- **Last changed** is said on switching to a viewer tab, in the log and on the strip, never on a timer.

**Opening a link** (`/terminal/s/<link>`, signed in or a guest).

- The chart opens read only in place of the first-visit chart, named "BTCUSDT 1h on Binance, Cody's
  chart, read only". The opening line is said once on the Interface channel. A link already open
  comes to the front ("Already open."). A page follows at most 5 shared charts. A link that is
  stopped, full or one too many opens no tab, and says why, shown as well as said.
- **Read only is enforced on the server.** A viewer tab draws no toolbar; a key that would change the
  chart says "Read only. This is Cody's chart. Press Ctrl+Alt+Shift+D to copy it to your charts.", then
  only "Read only." for the same refusal within 10 seconds. The viewer's own dashboard, alerts and
  settings still work. Every `SystemCommand` is filed in `LinkedTabCommands` (View, ChartChange,
  NotOnRemote, NotOnLinked, TabSwitch) and `LinkedTabTests` fails on one filed nowhere. The hub's line
  is that only a share's owner may publish to it and only a validated `TabConfiguration` is accepted.
- **Hearing the changes.** In front, a change is said on the Chart channel (F2 mutes it), counted when
  there are more than three. Behind, only the latest form is kept and "While you were away, Cody
  changed ..." is said once on switching to it.
- **The strip** above the tabs: "Read only. Shared by Cody. Not investment advice.", last changed, and
  Copy to my charts (also Ctrl+Alt+Shift+D, `COPYTAB`) and Report this chart (also `REPORT`). Copy
  makes the tab the viewer's own; a guest hears "Copied for this visit. Sign in to keep it."
- **Abuse.** Link ids are unguessable. `/s/*` sends `Referrer-Policy: no-referrer` and
  `X-Robots-Tag: noindex, nofollow`, and the logs keep a link's first 6 characters (a remote
  assistance ID's first 3). Reports go by email to the site's operator, with the full link, limited
  per page per hour and per day for the site; the owner is not told. Takedown is an operator action,
  a request made on the server itself (`SERVER_SETUP.md`); watching viewers hear "This chart was taken
  down. Its tab is closed."
- **Guests.** A guest in by a live shared link takes no guest place (Cody: "they're simply viewing so
  no limit is fine"); anything else at `/s/` goes to sign in and comes back to the link.

**Remote assistance** (Ctrl+Alt+R, Go bar `REMOTE`), for asking for help and for showing someone a
workflow. Cody's answers: mainly for requesting help; both people signed in; website first; **no
trading through it, ever**; no pause or resume for now; the helper moves among all of the other
person's tabs; the helper must set a display name first.

1. Sam presses Ctrl+Alt+R and picks Ask for help. The ID is eight characters with no look-alikes (no
   0/O, 1/I/L), spelled out in two groups, valid for 10 minutes or one connection, and copied.
2. Cody presses Ctrl+Alt+R, picks Help someone and pastes the ID (spaces, dashes and case ignored).
   Five wrong IDs a minute per account are allowed.
3. Sam hears who is asking, as "Cody (...7f3a)": the helper's display name plus the last four
   characters of their account id, so nobody can pass as "Sam's support". "Allow remote control?" is an
   alertdialog with **Deny first and focused**, so Enter or a stray key never allows. The request
   expires after 2 minutes ("Request expired, no access was given.").
4. Connected: Cody gets a tab "Sam's chart, remote". A "Remote assistance" region above the tabs
   names the person, with an End button. Either side ends it with the End button or Ctrl+Alt+R,
   which opens "End remote assistance?" with "Keep it going" focused; closing a page, signing out, or
   30 minutes with nothing from the helper also ends it (a minute before, the person helped hears the
   warning).
5. Ctrl+Alt+Shift+R goes between the helper's last remote tab and their own.
6. The helper works on Sam's **tab in front**, like one shared screen: next and previous tab switch
   Sam's tab, and Sam switching moves Cody too. The helper's tab bar (Ctrl+Alt+Shift+T, Go bar
   `TABN`/`TABP`, because browsers keep Ctrl+Tab) lists Sam's tabs ("Sam's tabs", up to 50, names cut at
   60) to pick by number, arrows, Home, End or a click; Insert and Delete say only Sam can open or
   close their tabs.
7. A helper can help up to 5 people at once (`MaxHelping`), each a remote tab, "Sam (...4b2c)" if two
   names clash. Asking for help yourself ends only your own earlier request.

**What a helper can never do.** An allow-list, not a block-list: only chart viewing and chart changes
reach the other person. Refused: every order (live or paper, from the dashboard, order book, quick-place
keys or Go bar), API keys, Settings, accounts, plugins, Pine scripts, data import and export, alerts
(they would email Sam) and sharing. Nothing that carries an order crosses, because only the tab's saved
form does. Both sides send at most 30 changes in 10 seconds, and the hub logs one line per session (who
connected to whom, when, how long), not what was done.

**How it is built.** `SharedChartHub` and `RemoteAssistHub` in `AccessibleTrader.WebHost/Services/Sharing/`
are server singletons, registered only when the service runs hosted. Every call takes the caller's user id,
read from the server's own sign-in, and checks it against the session or share. A scoped
`LinkedChartsAttachment` per page joins the page's tabs (`WorkspaceLinkedTabSurface`) to the hubs; it sends
a tab's form only when it differs from the last one sent. The receiver diffs the form against its tab and
applies the difference in one step (`LinkedTabApplier`), then says it in one sentence. Last write wins.
Shares are stored in `auth.db` (`SharedCharts` and `SharedChartChanges`); a link works after a restart, and
remote sessions stay in memory. The owner's tab carries `TabConfiguration.SharedChartId`.

## Accessibility rules that bind both features

Set by the accessibility lead before the code was written, and the built code was reviewed against them.

- **Dialogs** are real modals (role dialog, aria-modal, labelled by a visible heading, described by a
  one-line explanation). Escape closes; focus returns to what opened it. The share link is a read-only
  `<input>` with a visible label and a Copy link button; "Link copied" is said only when the clipboard
  write succeeded, otherwise "Could not copy. The link is selected, press Ctrl+C.", and each message is
  said once, by speech or a live region, not both. Confirms replace the dialog's content in place as an
  alertdialog, Cancel first and focused, Escape acting as Cancel.
- **Names carry the account suffix** on both sides; display names are capped at 30 characters with
  control and direction-override characters stripped, and every user-written text is spoken as plain
  text, never markup.
- **Session messages are never muted.** The prompt, connected, ended, expired, the 1-minute warning
  and "stopped sharing" go on the Interface channel, which neither F2 nor Shift+F2 mutes: someone
  muted must still know a person has control of their chart. Live changes are on the Chart channel
  (F2), polite, never assertive. Typed text is never echoed.
- **Ctrl+Alt+R works from anywhere**, a text field or dialog included. Keys match `event.code`, not
  `event.key`, and check `getModifierState('AltGraph')` (Ctrl+Alt is AltGr on European Windows
  layouts). Firefox on Linux uses Ctrl+Alt+R for Reader View, so keyboard.js stops it. On a Mac,
  Ctrl+Option is VoiceOver's own modifier, so the Go bar word `REMOTE` is the way in.
- **Not by colour alone:** a "Read only" text badge on the tab, a dashed border on the helper's tab
  bar, a visible caption naming whose tabs. The connected and strip regions are not live regions and
  are inert behind a dialog; their appearing and going does not move focus, except to the chart when
  the region goes while one of its buttons has focus.
- **The Report dialog:** a "Reason" fieldset of four radios (Spam, Misleading, Abusive, Other), none
  chosen, required ("Choose a reason."), an optional details box of 1000 characters, Send disabled
  while sending, "Report sent. Thank you." once.
- **Before release** (open in TODO): NVDA with Firefox and Chrome, JAWS with Chrome, Orca with Firefox
  and VoiceOver with Safari, for the modal focus, the prompt while arrowing, the copy messages, read
  only, and the helper's tab bar, with F2, Shift+F2 and both muted.

Deviations from the first plan, each accepted by the lead's review: stopping leaves viewers an editable
copy, not a frozen one; a takedown closes the tab first and then says it was taken down; changes are not
batched on the viewer's side (the owner's side already sends one per pause); the page title is the app's
own name, "Accessible Trade Terminal: Cody's BTCUSDT 1h on kraken (shared)".

## Not built, kept for later

- **Chart notes** on a tab (plain text, 500 characters each, the last 200 kept; saved with the tab, so
  useful in the app with no account, shared live with it, spoken politely to viewers and read on a key,
  also in the update log), and **notes on drawings** that the owner and every viewer hear when arrowing
  onto the drawing.
- **A title and summary** on a share, and the website's own page for a link (title, author, notes as
  text, a picture of the chart for previews, "Open the live chart"). Today the link opens the
  terminal.
- **A share of several tabs** ("Add other tabs": a checklist of the open tabs, each opening as its own
  read-only tab). Today a share is one tab.
- **The app.** An Account tab in Settings (sign in through the website's page in the browser, a token
  kept in the same protected store as the keys, a list of devices signed in; never for API keys),
  **Open shared chart** in the app (`GET /terminal/api/s/<id>` and a server-sent stream, prices from the
  app's own feeds, so a stock share can open on the viewer's own key), an `accessibletrader://` link,
  and copying charts between the app and the website account (two plain actions, not live sync). Remote
  assistance in the app would need a relay on the hosting site, and a chart fed by the person's own
  exchange keys cannot be loaded by the helper.
- **Stocks and forex.** Twelve Data's one server key has rate limits and its terms limit passing data
  on to others: check the terms and measure how many viewers the limit feeds before they are shared.
  A share can only use sources the server fetches for anyone (`DemoPolicy.HostedProviders`) and refuses
  My Data. Not checked here: whether the code today limits shares to crypto.
- **Follow Cody**, a viewer mode where the cursor follows the owner's (off by default, because it takes
  the viewer's arrows away), a **Snapshot** that freezes a copy under its own link, an owner's opt-in
  to listing a share on a public profile, and the shared feed pool (`KEYED_FEEDS_DESIGN.md`) so a
  thousand viewers of one chart do not open a thousand sockets to the venue.
- **Open items from the build** (the key echo and shared cursor, rule 7's replacing of another open
  dialog, the link to the account page in "Choose a display name first", the 320 px checks, and the
  rest) are listed in `TODO.md`, "Shared charts and remote assistance".

## Settings an operator can change

None. The limits above are fixed in the code. Shared charts and remote assistance need the hosted head
(`--accounts`); see `SERVER_SETUP.md` for the proxy log format that masks links and the takedown call.
Guest limits (`Accounts__MaxGuestsPerAddress`, `Accounts__MaxGuests`, `Accounts__GuestIdleHours`) are
documented there too.
