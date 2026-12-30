# Changelog

All notable changes to this project will be documented in this file.

## [Unreleased]

### Review fixes (DeepSeek's review of 2.22), 2026-12-29 (website; not live, not heard)

### Review fixes, parts A and B: read-only tabs and the remote helper's toolbar, 2026-12-29 (website; not live, not heard)

#### A. A read-only shared tab no longer offers edits

- The store itself refuses every chart-changing action on a read-only tab (`WorkspaceActionRules`, every
  `WorkspaceAction` filed ChartChange or Allowed, a test fails for an unfiled one). The owner's chart arriving
  goes through `BeginLinkedApply()`. Spoken once through `LinkedRefusalVoice`: the long sentence, then "Read only."
  for 10 s.
- No `<nav class="toolbar">` is rendered; focus held in it moves to the chart. The chart type and price scale
  focus commands are now ChartChange. IndicatorBar loses Add, Indicators and Drawings; TouchNavBar loses
  "Place drawing point". Edit-only dialogs (Properties, Add indicator, Drawing tools, brick settings, Apply
  template, drawing menu) refuse at open; the Object tree opens to read but Delete and Hide refuse without
  saying "removed". Chart context menu, ChartCommandManager (hide, delete, remove all drawings, undo, redo,
  add drawing) and the navigation engine's remove-focused-series guard too.
- "Copied to your charts. This tab is now yours to edit." already matches design P6c; unchanged.
- Tests: `ReadOnlyTabStoreTests` (9), `LinkedTabToolbarTests` (13). Sabotage: store gate off (4 red), linked
  scope ignored (1), toolbar shown (1), Allows ignored (1), focus handoff off (1), IndicatorBar Add/Drawings
  (2/1), touch bar (1), Object tree Delete (1), Add indicator/Properties/Drawing tools/Apply template/brick
  settings open guards (1 each), chart menu Remove/Hide/Properties (1 each), ChartCommandManager hide/delete/
  remove-all/undo/redo guards (1 each).
- Not proven: the AddDrawingEvent guard and the NavigationEngine REMOVE_FOCUSED_SERIES guard have no test.
  LabelTextModal is unguarded (reached only through the drawing flow). Not heard.

#### B. The remote helper's toolbar offers only what works

- Each toolbar button has a `SystemCommand` and renders only when `LinkedTabCommands.Refusal(cmd, link)` is null.
  New commands `OpenWallet` and `OpenWithdraw` (Deposit, Withdraw) are filed NotOnRemote; they needed Go bar
  entries (`DEPOSIT`, `WITHDRAW`) because every command must have exactly one. A source-scan guard requires every
  toolbar and IndicatorBar button to sit inside an `Allows(SystemCommand.X)` for a filed command. No empty
  `toolbar-group`. Keys still speak their refusal.
- Tests in `LinkedTabToolbarTests`. Not heard.

#### C. The remote-assistance dialog closed twice

Deny, Escape on the Allow prompt, "End remote assistance" and "Cancel the request" each called the panel
(which notifies, and the dialog's own change handler closes it when the stage is None) and then closed the
dialog again, so the close was published twice: two "closed" sentences and two earcons. The dialog now closes
only if it is still open after the panel call. `ModalBase` is unchanged.

- Tests: the fake panel in `SharedChartDialogsTests` now raises `Changed` from `Answer` and `EndRemote` like
  the real attachment; five tests assert exactly one `ModalStateChangedEvent(false)` for Deny, Escape on the
  prompt, a confirmed end, a cancelled request and the other side ending while the dialog is open. Sabotage
  (guard removed): the first four go red.
- Not heard. The other-side-ending test was already green before the fix (that path never closed twice).

#### D. Deleting the account under single sign-on deletes it everywhere (terminal side)

Cody: the terminal account and the codyhurst.com account are one account. The PHP side (codyhurst.com
`/account/delete`, and its call to us) is built separately and is not live.

- The account page, with single sign-on, has no delete form. "Delete your account" (same h2) says there is
  one account, not two, and links to "Delete your Cody Hurst account on codyhurst.com" (`Sso__DeleteUrl`,
  default `https://codyhurst.com/account/delete`, with `return_to` the terminal's account page). Without
  single sign-on the form is unchanged.
- `OnPostDeleteAsync` now refuses under single sign-on and deletes nothing (before, a user with no local
  password could delete with only the checkbox). `AskPassword` is false there.
- New `POST {PathBase}/sso/account-deleted`, form field `token`. Same token format and secret as sign-in,
  audience `terminal-account-deleted`, lifetime 120 s at most, a `jti` used once (the sign-in cache). It finds
  the account only by the `codyhurst` login row and the central `sub`, never by email. 200
  `{"deleted":true}`, 200 `{"deleted":false}` for no such link, 400 with an empty body for a bad token, 500 if
  the delete itself failed. No antiforgery, not in the strict rate tier (a test pins both), logged at
  Information with the user id, no email. The sign-in callback refuses a token with a `purpose` claim, and a
  deletion token presented there is refused for its audience.
- One shared `AccountDeletion` does what the form's delete did (evict paper and quick-trade hubs, forget
  the circuit counts, delete the row, delete the data folder after the safe-folder check). New in both
  paths: the user's running shared links are stopped. The deleted user's sign-in cookie is refused on its
  next request (not after the stamp re-check).
- Tests: good token deletes the account and its folder and leaves a bystander; unknown sub and a repeat
  give 200 deleted:false; wrong audience, expired, too long a life, bad signature, wrong issuer, no token,
  reused jti all 400 and delete nothing; an account whose email matches but is not linked is not deleted;
  the old form posted under single sign-on deletes nothing; the page has the link and no form (and the form
  without single sign-on); the existing cookie stops working; a PHP-minted token (made by the central
  side's helper) validates at its own time.
- Not tested or not done: live circuits of the deleted user end at their next 5 minute re-check (the
  existing delete has no way to end them sooner); the cookie refusal list is in memory, so after a restart
  the stamp re-check does it instead; the central call over the real network; not heard.

#### D2. A tab left open cannot write a deleted account's data back

- Once an account is deleted (the central site's call, or the Manage page), `UserScopedPathService` hands
  that id a throwaway folder in the temp area instead of creating `users/{id}` again, so the session
  autosave, settings and shortcuts of a tab still open write nowhere that matters. The session save on
  connection down and on circuit close skips a deleted user.
- Ending those circuits at once is not practical: Blazor gives a circuit handler no way to close a
  circuit, so they still end at their next 5 minute re-check. The folder and the alert monitor's stale-user
  sweep are now safe in that time.
- Tests: 2 in SsoIntegrationTests, both sabotage-proven. The throwaway folder is one per process and the
  operating system clears it. Not heard, no real deleted account with an open tab tried.

#### E. A helper helps several people at once

- A helper can now help up to 5 people at the same time. Each person has their own session, remote tab,
  tab bar and last form. A sixth is refused: "You are already helping 5 people. End one first." The
  helper-side "end the old session when joining another" is gone (a page that is itself asking for help
  still ends that request first).
- Every remote message names the person: "Remote assistance with Sam ended.", errors begin "Sam: ...".
- Tabs are named "ETHUSDT 1h, Sam's chart, remote". Two people with the same name show "Sam (...4b2c)" in
  the second tab's name (the earlier tab keeps "Sam": there is no way to rename a tab already open).
- The dialog lists a row per person with "End remote assistance with Sam" buttons (each asks first,
  "Keep it going" focused) and a field to help one more. The banner has a row and a button per person.
- Ctrl+Alt+R on a remote tab asks about that person; anywhere else it opens the list. Ctrl+Alt+Shift+R
  goes between the last remote tab and the last own tab.
- A remote tab in the background keeps only the latest form; coming to it says "Earlier, Sam changed ...".
- Tests: 7 in LinkedChartsAttachmentTests, 4 in SharedChartDialogsTests, each sabotage-proven (cap, person
  id in Ctrl+Alt+R, back to own tab, last remote tab, Earlier prefix, name clash, modal end by person,
  banner id, modal opening on the person). Not heard, not tried with two real browsers.
- Asking for help yourself now ends only your own earlier request, not the people you are helping
  (`RemoteAssistHub.EndAsking`; before, `Ask` ended every session you were in, so up to 5 people lost their
  helper without warning). Test sabotage-proven.
- New Go bar words from part B: `DEPOSIT` and `WITHDRAW` (open the wallet and withdraw dialogs; refused on a
  read-only or remote tab).
- Caveat: when two helped people share a name the earlier tab keeps the plain name.

#### F. Single sign-on keeps the verified email in step

Before, a linked user returned early at sign-in, so an address verified later on codyhurst.com, or changed
there, never reached the terminal. On every sign-in the central address becomes the local one and the
confirmed flag follows the central flag both ways (a changed, not yet verified address is unconfirmed). If
another local account has the address the sign-in goes on, a warning is logged and the address is left. The
user name is never changed. Tests: unverified then verified; changed address; the collision. USER_MANUAL's
delete-account and change-email text say so. Not heard.

### Website: guest limits, 2026-12-29 (not live, not tested by Cody, not heard)

Cody, 2026-12-29: replace the server-wide guest cap with limits per guest and per network.

- One browser tab per guest, newest wins. Opening the terminal in a second tab stops the older one
  (same `att.guest` cookie). The stopped tab shows an alert dialog, "This tab has stopped", with one
  button, "Reload this page", focused; the page behind is inert, the title becomes "Stopped -
  Accessible Trade Terminal", and the reload bar gives way to it. Reload is plain script, so it works with
  a dead circuit. A Blazor reconnect of the old tab does not take the place back; only a new page load
  does. A shared-link viewer page does not stop the guest's own tab.
- At most 3 guests per network address (IPv4 address, IPv6 /64), `Accounts:MaxGuestsPerAddress`. The
  same cookie never counts twice. A fourth is sent to `account/login?network=1`, with its own notice
  and the return address kept (with single sign-on: `reason=guest-network`). A place frees 60 s after the
  guest's last tab disconnects, not after Blazor's 3-minute circuit retention.
- At most 2 own chart tabs per guest, enforced in `WorkspaceStore.Dispatch` for every way of adding
  one. The refusal is spoken once on the Interface channel. The + button gets a description ("Guest: 1 of
  2 chart tabs. Alt+Shift+N"; at 2, `aria-disabled` and "Guest limit reached. Press for how to sign in. Alt+Shift+N") and a visible copy.
  Shared-link tabs are exempt. A restored session or workspace with more than 2 tabs opens the first 2
  and says how many were not opened (they are not kept). Signed-in users and the desktop app are unchanged.
- `Accounts:MaxGuests` is now only an emergency cap, default 0 (off; it was 40).
- Forwarded headers checked: correct as they are (nginx appends the real peer last, the app takes the last
  entry, Kestrel is loopback only).
- Caveats: not heard by Cody; per-address counts use the address nginx forwards, so guests behind one
  shared network (a school, an office) share three places; the codyhurst.com sign-in text for
  `reason=guest-network` is not in this repo (see TODO).

### Website: guest limits, review follow-up, 2026-12-29 (not live)

Ten items from the lead's review of the guest limits.

- **A stopped tab goes quiet and stops using the server.** Before, it kept its circuit: its speech,
  sounds, sonification, alert speech and market streams carried on next to the new tab's. Now
  `stopped.js`, when the dialog appears, cancels anything the browser is saying and calls
  `Blazor.disconnect()`, the same beacon a closing page sends, so the server ends the circuit at once and
  disposes everything it owned. `reconnect.js` stays quiet for it (nothing said, no overlay, no version
  polling). A stopped circuit also no longer saves its session over the guest's folder when it closes.
  Proof: node tests (disconnect once, speech cancelled, nothing on a page without the dialog) and a browser
  test that sees the `_blazor/disconnect` request.
- **No reload on a stopped page after a server update.** `askVersion` no longer polls, schedules a
  reload, or reloads when `#tab-stopped-dialog` is present; a reload would have claimed the place back and
  stopped the tab the guest is working in.
- The address marks (`GuestSessions._seen`, one per cookie-less page load) are swept by
  `ForgetGoneViewers` once nothing is connected and the 60 s grace has run out.
- The circuit handler's claim wiring is tested (a newer circuit stops the older, a shared link neither
  claims nor stops, a reconnect of the same handler stops nobody, a closed circuit gives the place up).
  `OnCircuitOpenedAsync` now calls `OpenedAsync(string circuitId)` because a `Circuit` cannot be made
  outside the framework.
- Focus goes back to "Reload this page" when the person returns to the tab (visibility and window focus)
  and it is not already there. Escape, Tab and Shift+Tab change nothing (pinned in bUnit and in a browser).
- The + button's hidden description now ends with the shortcut the title hint used to carry ("Guest: 1 of 2
  chart tabs. Alt+Shift+N"), and the limit text is "Guest limit reached. Press for how to sign in."
- The visible "two chart tabs" note may wrap (it was `nowrap`) so it cannot push or clip the + button at
  320 px or 400% zoom. Pinned by a source test only; not looked at in a real narrow window.
- Caveats: the browser harness has no guests, so the browser tests inject the dialog markup by hand and
  prove what the page's scripts do with it; the two-real-pages case (a server stopping a real page) is
  covered only by the handler and `GuestSessions` tests. If a stopped circuit was already disposed
  before it could draw the dialog, the old tab shows the framework's "session ended" state and the guest
  reloads by hand. The two `WorkspaceInitializer` `Take` trims (restore and load) are not guarded by a
  test of their own: the store's gate also caps tabs, so removing either trim changes nothing a test can
  see, and they are left as they are. The stopped circuit's skipped save (`SaveSessionNow` returns early
  when `VisitorSession.IsStopped`) has no test either: nothing proves the old tab cannot write its layout
  over the guest's newer one on close.

### Browser tests: the push of 7062ede6 failed on them, fixed, 2026-12-29
The full local run before the push covered AccessibleTrader.Tests only, not
AccessibleTrader.BrowserTests, so two red tests reached GitHub. Both came from the shared charts work;
neither was a product fault:
- Help gained its "Sharing charts and remote assistance (website)" section, so it has 21 Tab stops,
  not 20. The test now counts the sections (one stop each, plus Close) instead of a written number.
- The four website-only dialogs (Share, Shared chart log, Remote assistance, Report this chart) are
  listed as unreachable by the browser sweep, with why: the harness runs Full mode, which has no
  shared-charts service. bUnit and the WebHost tests cover them.
- Found while proving the Help test fails: the harness's Tab-stop counter (changed 2026-12-28) skipped
  everything in a closed section, the title line too, so a heading given `tabindex="0"` passed. It now
  counts what is inside a closed section's `<summary>`; that sabotage is red. Full browser project
  locally: 294 passed, 1 skipped.
- Caveat: `SerialDotPadTests.Driver_TranslatesThePanKeys` also failed on GitHub (its 17 s wait), the
  load flake already in TODO; it passed 5 of 5 alone.

### Website: shared chart viewers take no guest place, and the central sign-in hears why, 2026-12-29 (not live)

Cody, 2026-12-29: "shared chart guest viewers should NOT count towards the limit. they're simply
viewing so no limit is fine."

- A guest who opens a live shared chart's link is not counted toward `Accounts:MaxGuests`. Each
  share's 200 viewers bound them instead. A guest already in a guest place keeps it, and opening the
  terminal's own address afterwards needs a free place like anyone else.
- With single sign-on on, a guest turned away because the places are full reaches codyhurst.com's
  sign-in with `reason=guest-full`, so that page can say so (its notice is the other session's part,
  not live). Only a server with guests on passes it; `?full=1` typed in elsewhere adds nothing.
- Fixed, found while testing it: a guest turned away at a shared link was sent to sign in with a
  return address missing `/terminal`. With single sign-on the central sign-in dropped it and the
  person landed on the terminal's home, not the link; without it they landed on `/s/<link>` outside
  the terminal. The return address now carries `/terminal`, and a test signs in from that page and
  lands on the link.
- Cody agreed the rest the same day: the owner is not told of a report, takedown stays a command over
  ssh, and stopping a share leaves viewers a copy they can change.
- Tests: 4 more `GuestAccessTests` (a link takes no place; the chart's own address needs one; a guest
  in a place keeps it; the mark is dropped five minutes on only with no tab open), one SSO test
  (the reason is passed on, not without `full=1`, not with guests off), one round trip in
  `WebHostGuestsIntegrationTests`. Sabotage 14 of 15 red; the 15th was a duplicate clean-up in
  `GuestSessions.Forget`, removed.
- Caveat: a guest in by a link has the whole terminal and can open other charts in that page
  without a place (filed in TODO). Not heard or tried on the site.

### Remote assistance: the helper's tab bar lists the other person's tabs, 2026-12-29 (website; not live, not heard)

Cody: "the remote person should do ctrl alt shift t then press the number of the tab they want or
use the arrows. ctrl tab of course will not work which is why we made the tab bar functionality, so
that should work? if not, why?" It did not: the tab bar listed only the helper's own tabs, and the
other person's tab list never reached the helper's page; only the Go bar's `TABN`/`TABP` crossed.

- The person helped sends their tab names and the tab in front to the helper (on connecting, on
  each change, and with each answer). The hub takes them from that person only, at most 50 tabs,
  names cleaned and cut at 60 characters.
- On the remote tab, Ctrl+Alt+Shift+T's tab bar lists those tabs under a "Sam's tabs" caption with a
  dashed border, and says "Sam's tabs. Tab 2 of 4 selected." A number from 1 to 9, the arrows (they
  wrap), Home, End or a click bring that tab up on their screen; the bar shows the choice at once.
  Insert and Delete: "Only Sam can open or close their tabs." Escape: back to the helper's own
  chart, then "Back to your tabs." There are no close or new-tab buttons on their tabs.
- A choice carries the tab's name: if that tab closed before the choice arrived, nothing else comes
  up and the helper hears "Tab 3 is no longer open. Sam's tabs updated." A list sent before the
  choice is answered never undoes the choice on the helper's bar. If they close the tab the helper
  is on: "Sam closed a tab. Now on tab 1: BTCUSDT 1h." Other changes to their tabs are not said.
- The bar is a new element (ids `rm-tab-N`) when it changes between the helper's tabs and theirs,
  so a screen reader never keeps the old tab count; if focus was on it, it is put back.
- Tests: hub (`Only_sam_sends_tab_names_and_only_the_helper_chooses_one`), 4 attachment tests (the
  list and a number bringing a tab up, a stale choice, a list sent before the choice was answered,
  a closed tab said and other changes not), 9 `TabBarTests` with 17 cases (names, ids, caption, no
  close or + buttons, keys leaving the helper's own tabs alone, wrap, click, refusal, Escape, the
  announcement, every message with and without a name) and the real tabs' names
  (`LinkedTabSurfaceSpeechTests`).
- Accessibility lead, after the build: no blockers. Fixed: without the other person's name, four
  messages read " has only 4 tabs." or "Someone's tabs updated."; every message and the caption now
  come from `RemoteTabList` and say "They have only 4 tabs." and "Their tabs" alike. The bar has a
  transparent 2 px border always, coloured and dashed only for their tabs, so nothing moves when it
  changes over. Left for hearing: whether the focus move plus "Sam's tabs. Tab 2 of 4 selected."
  reads too long in NVDA or JAWS (if so, drop the key hint and keep the announcement), and the
  border's contrast in the light and high-contrast themes.
- Sabotage: 37 of 39 red (hub sides, caps, cleaning and index; the list never sent, not sent on
  connect, the answer not sent or not counted; a choice ignoring the name or never moving; the list
  shown off the remote tab; the choice not shown at once; range and same-tab checks; an older
  list taken; stale and closed tabs not said, or every change said; names without roles or blank
  behind; the bar never remote, keeping its own ids, with no caption, letting keys reach the
  helper's own tabs, off by one, not wrapping, End past the end, Insert not refused, Escape not
  switching or interrupting, no announcement, no redraw, a click asking nothing, close or new-tab
  buttons on their tabs). Two needed stronger tests first: "an older list taken" (a gate now holds
  the other page so the old list arrives between the choice and its answer) and "keys reach the
  helper's own tabs" (the bUnit store now has tabs to change). Two are equivalent: the list is
  never set on the helped person's page, so checking `_helping` again changes nothing; and a list
  left from an ended session is replaced by the one sent the moment the next session connects.
  After the review: 7 of 7 more red (each no-name message and the caption, and either side using
  its own wording again).
- Caveats: not heard with a screen reader. The focus put back after the bar changes over is not
  tested (bUnit has no focus); the number row reaches only tabs 1 to 9. Up to 50 tabs and 60
  characters of each name cross.

### Shared charts: the link belongs to its tab, 2026-12-29 (website; not live, not heard)

Cody: "the link should be tied to the tab ... if the tab or workspace go away then yes the link
should no longer work."

- A shared tab is saved with its share: after a reload, closing the browser or signing out and back
  in, the tab comes back still shared and sends changes again. The link works the whole time.
- Closing the shared tab, or loading a workspace in place of the tabs, stops the share: "Stopped
  sharing a chart: its tab is gone. Its link no longer works."
- When the page opens, a share of yours that no tab carries (here or on another open page of yours)
  stops: "Stopped sharing a chart whose tab did not come back. Its link no longer works." A restored
  tab whose share ended comes back as your own chart: "A tab you shared before is no longer shared:
  its link had ended."
- The share's id never crosses to viewers or to a helper (dropped when sent and when read).
- Tests: `SharedTabPersistenceTests` (save front and behind, owner only; never crosses; restore once,
  bad id skipped), 4 new `LinkedChartsAttachmentTests` (closing, reload with the old page still
  open, sign out, another page holding it, an orphan stopped, dead and someone else's links
  cleared) and the startup call.
- Sabotage: 20 of 20 red (front or behind tab not saved, any role saved, id crossing out or in,
  restore dropping, doubling or taking a bad id, closed tab keeping its share or not saying so,
  a closing page keeping its hold, holds not counted, the sweep ignoring holds or off, a dead or
  someone else's link kept, a restored link not owned, start not saved, startup not checking, a
  guest's page sweeping). Two needed the tests made stronger first: "holds not counted" broke the
  build until rewritten, then stayed green until a second page opened between the old page closing
  and the sign out; "guest page sweeps" stayed green while Cody's own page still held the share.
- Test fix: `Only_the_shared_tab_is_sent_not_the_owners_other_tabs` raced (3 in 15 after this change
  widened it): the fake tabs run each sync on the thread pool, so the sync sharing queued could
  capture the tab switched to after it. The page runs syncs on its own thread between changes; the
  test now lets the share settle before switching.
- Caveats: the hub's count of open pages holding a share lives in memory, so after a server
  restart, if a page of yours without the shared tab reconnects before the page with it, the share
  stops (filed in TODO). The same session open on two pages sends from both. A saved workspace
  keeps the share id too: loading it while the share is live picks the share up again; after it
  ended, the tab is your own chart again.

### Website: single sign-on with codyhurst.com merged into main, 2026-12-29 (live on the VPS before the merge)

- Branch `sso-terminal` (2 commits from another session, already running on the VPS since 2026-12-29)
  merged so a deploy from main keeps sign-in. Off unless `Sso__TerminalSecret` is set; the deploy
  guide now has its row (the settings guard caught the missing row).
- Five test guards were red after the merge, all fixed: the Share, Remote assistance and Report
  dialogs named their speech channel by position, which the F2 guard does not read
  (`Channel: SpeechChannel.Interface` now); a remote-assistance dialog test typed through a
  discarded `InvokeAsync`; `SharedChartTakedownTests` and `SsoTokenTests` were not in the
  `ProviderCredentialBridge` collection. The narrow filters used while building shared charts
  missed the first three; the full run (17,451) is green.
- Caveat: with SSO on, a guest turned away by the guest limit goes to the central sign-in page,
  which does not say the guest chart is full (`full=1` is dropped; the return to the link survives).

### Shared charts and remote assistance, being built (website only; not live)

Cody, 2026-12-29: "I'd like both to be built at the same time ... website only". Design and build plan
in `docs/SHARED_CHARTS_DESIGN.md`. Done so far:

- A tab can carry a link: your own chart shared under a link, someone else's shared chart followed read
  only, or the chart of someone you are helping. The link stays with its own tab as you switch and close
  tabs, and the tab's name says whose it is, on screen and when you switch to it ("BTCUSDT 1h on Binance,
  Cody's chart, read only"; "..., Sam's chart, remote"; "..., shared").
- On a read-only tab, a key that would change the chart says "Read only. This is Cody's chart. Press
  Ctrl+Alt+Shift+D to copy it to your charts.", then only "Read only." for the same key within 10
  seconds. Reading, moving, zooming, playing and your own speech settings all work. Your own dashboard,
  alerts and settings still open there. Scripts cannot be added to it.
- On a remote tab, chart changes are allowed; orders, the dashboard, API keys, settings, alerts,
  scripts, your data and sharing are refused, and closing it says to end the session with Ctrl+Alt+R.
  Next and previous tab move among the other person's tabs.
- New keys: Ctrl+Alt+R (remote assistance; ends a session from anywhere, even inside a dialog),
  Ctrl+Alt+Shift+R (your chart or the remote one), Ctrl+Alt+Shift+S (share), Ctrl+Alt+Shift+D (copy to
  my charts); Go bar REMOTE, SWAP, SHARE, SHARELOG and COPYTAB. In F1 Help and `SHORTCUTS.md`. The
  dialogs behind them come in a later piece; the download says they are on the website only.
- Caveats: every `SystemCommand` is filed in `LinkedTabCommands`, and `LinkedTabTests` fails on one
  filed nowhere. This is what you hear, not the safety line: the server's hub is what will refuse a
  change from anyone but the owner or the connected helper (a later piece). 10 sabotages turned the
  tests red (filing, a money key moved to View, the snapshot and restore of the link, the spoken tab
  name, the gate, the 10-second shortening, Ctrl+Alt+R under a dialog, the channel, the tab bar name).
- What crosses between two people is the tab's saved form (the same one a workspace file keeps): the
  chart, its type, scale, upside down or not, indicators, drawings and pane heights. Never an order, a
  key or a setting. Zoom and scroll stay with each person. Only the chart's own series, drawings and
  indicators built into the app cross; Pine and C# scripts, plugin indicators and your own data stay
  with you, and the receiving side checks this again with its own list.
- Everything that arrives is checked before it is used: at most 256 KB and 16 levels deep, at most 64
  series, text cut to 500 characters, direction-override and control characters taken out of names (a
  name cannot reverse or hide what is read aloud), a colour that is not a colour put back to the
  default, numbers that are not finite dropped, repeated or unusable series ids dropped, and no type
  names honoured.
- Applying it is one step and no undo step: a series that is the same is kept as it is, a changed one is
  rebuilt, and the chart opens through the same load the Go bar uses, so the website still refuses a
  provider it does not offer ("Could not open X on Y here."). Then one sentence says what changed:
  "Cody changed EMA 5 to EMA 20, added SMA 50 and removed RSI." More than three changes are counted
  ("Cody made 5 changes. The update log has them all.").
- Caveats: nothing sends or receives these yet (the hubs are the next piece), so none of it has been
  heard. Each person's sound settings for a series (muted, volume) travel with the form for now.
  `LinkedTabFormTests` (23) run on the real store and indicator engine; 18 sabotages turned them red.
- The relay is built into the website's terminal service, on the hosted server only (the download
  has none of it, and no new port is opened). `SharedChartHub`: only the person who shared a chart can
  change it, stop it or give it a new link (which ends the old one); everyone with the link gets the
  chart as it is now, with when it last changed, and every change after; what they get is the
  server's own cleaned copy, never the sender's text. Limits: 20 shared charts a person, 200 viewers
  a chart, 30 changes in 10 seconds; links are 128 random bits.
- `RemoteAssistHub`: the ID is 8 characters with no look-alikes (no 0, O, 1, I, L or U), read in two
  groups ("K 7 M 4, Q P 2 X"), typed with or without spaces, dashes or capitals; it lasts 10 minutes
  and one connection. Nothing passes until the person asking hears the helper's name and allows it
  (2 minutes to answer). Then only chart forms, the cursor's bar and the helper's next or previous
  tab pass; there is no way across for an order, a key, a setting or an alert. Someone who knows an ID
  already in use gets nothing, and hears the same words as for a wrong ID. 5 wrong IDs a minute an
  account (200 for the whole server), one session at a time, 30 forms in 10 seconds; either side
  ending it, that page closing, or 30 minutes with nothing from the helper ends it. Each session is
  logged (who, when, how long), not what was done.
- Caveats: nothing in a page uses the hubs yet (the dialogs are a later piece), so none of it has been
  heard or tried between two people. Both hubs keep everything in memory, so a server restart ends
  every share and session; keeping shares is piece 4. Cursor moves and tab steps are capped at 100 in
  10 seconds. `LinkedChartHubTests` (28) and `LinkedChartHubRegistrationTests` (2); 37 sabotages
  turned them red. The share limit holds when pages start shares at the same moment; that test is a
  race run 20 times, and it caught the narrowest wrong version (counting under the lock, adding just
  after it) in 2 runs of 3.
- Shared charts are kept in the accounts database (two new tables, added by the migration
  `20261229000000_SharedCharts`), so a link keeps working after the server restarts, with the chart as
  it last was and when it last changed. The 20-a-person limit counts the kept shares. A stopped link
  stays dead, and its chart and update log are deleted (the row stays, so the link is never reused).
  The update log keeps each chart's newest 300 lines in the server's own words, and lists every change
  even when the spoken sentence only counts them ("Cody made 5 changes. The update log has them all.").
- Sharing needs a display name (shown on every chart shared) and a confirmed email address; asking for
  help and helping need a display name (each side is told the other's). Each refusal says where to fix
  it: "Choose a display name first, on your account page."
- Takedown (`SharedChartHub.TakeDown`) hides a shared chart at once and tells its viewers "This chart
  was taken down."; nothing a visitor's page reaches can call it, and there is no admin page for it yet.
- Caveats: nothing in a page uses this yet, so none of it has been heard. Remote assistance sessions
  are still in memory only (a restart ends them; that is fine for a 30-minute session). Reporting a
  chart and `noindex` come with the shared page (piece 6). `SharedChartStoreTests` (13) on a real
  SQLite file; 25 sabotages turned the tests red (one first stayed green because a takedown also
  marks the chart stopped; a test for a takedown done by hand in the database now covers it). Until
  there is an admin page, a takedown is setting `TakenDown` on the chart's row.
- Remote assistance names each person with the last four characters of their account id, so two
  people with the same display name differ before anyone allows anything: the person helped hears
  "Cody (…7f3a)" asking, and the helper hears "Waiting for Sam (…4b2c) to allow it." The person helped
  hears "Remote assistance ends in 1 minute. Nothing has come from Cody for 29 minutes." once, a minute
  before a quiet session ends (anything from the helper starts the 30 minutes again). A request nobody
  answered in 2 minutes, or allowed too late, tells both sides "Request expired, no access was given."
  The sweep runs every 15 seconds (was every minute). Caveats: not heard; 8 sabotages turned
  `LinkedChartHubTests` red.
- Each website page is joined to the hubs (`LinkedChartsAttachment`, one per page, hosted only): the
  shared tab sends its form when it changes and only then (the chart's price ticks are not sent and
  do not use up the 30 changes in 10 seconds); only the shared tab is sent, and the helper's own tabs
  never reach the person helped. When help is allowed, the helper gets a tab with the other person's
  chart ("Sam's chart, remote"), and changes go both ways without coming back. Ending, either page
  closing, or the other side giving up closes the remote tab. A helper who gives up before Allow tells
  the person asking "Cody (…7f3a) cancelled. Press Ctrl+Alt+R to ask for help again." (was the
  wording for an ended session).
- Three dialogs, on the website only (the download has none of them): **Share this chart**
  (Ctrl+Alt+Shift+S, Go bar SHARE) opens on a "Share this chart" button, so the key alone never makes a
  chart public; once shared, focus is on the link with it selected, then Copy link, "Last changed 12
  minutes ago, at 14:05 UTC.", how many are watching, what is left out (scripts), New link and Stop
  sharing. Those two ask first in the same dialog ("Stop sharing? Viewers keep a copy as their own chart. The link
  stops working."), with Keep sharing or Keep this link first and focused; Escape keeps, a second
  Escape closes. If the browser refuses the copy, it says "Could not copy. The link is selected, press
  Ctrl+C." **The update log** (Go bar SHARELOG): "Changes to BTCUSDT 1h on kraken", the count, then
  each change oldest first with its time. **Remote assistance** (Ctrl+Alt+R, Go bar REMOTE): Ask for
  help or Help someone; asking shows the ID selected and spelled out ("K 7 M 4, Q P 2 X") with Copy ID;
  helping takes the ID and says what was wrong, once. The person asked gets "Allow remote control?"
  with Deny first and focused, the other button named "Allow Cody (…7f3a) to control my chart", what
  the helper can and cannot do, and the 2 minutes; Escape is Deny. When the request expires, is
  cancelled or the session ends, the dialog closes. While it runs, a "Remote assistance" region above
  the tabs names the other person with an End button, and Ctrl+Alt+R opens straight on "End remote
  assistance?" with Keep it going focused (one key connects and ends, as Cody asked). If the other
  side ends it while you are on the region's End button, focus goes to the chart (only when nothing
  else has it). The region goes inert behind an open dialog, like the tab bar. Choosing Help someone
  does not move you out of the two choices; Tab reaches the ID field. Editing a wrong ID takes back
  "invalid" until Connect checks it again. A refused Get an ID is said and focus stays on the button.
- Times on shared charts say both how long ago and when, in UTC: "just now", "12 minutes ago, at
  14:05 UTC", "yesterday at 09:30 UTC", "last Monday at ...", "on 22 December 2026 at ...".
- Caveats: none of it has been heard or tried by two people in two browsers. The
  ask to allow is no longer said as a separate sentence: the dialog opens as an alert dialog that says
  it (said once, as the accessibility lead asked). Not built yet: the helper's list of the other
  person's tabs (next and previous tab work instead), Ctrl+Alt+R replacing another open dialog, the
  key echo, the shared cursor, and the 1-minute warning shown in the dialog (it is said). The
  attachment's guard against sending a change it is applying is not proven by sabotage (the fake tabs
  in the tests never apply on another thread). `LinkedChartsAttachmentTests` (22),
  `SharedChartDialogsTests` (20), `LinkedTimeTests` (11); 14 sabotages turned the attachment tests
  red (two first stayed green and got new tests), 17 the dialogs', and 5 more the fixes from the
  accessibility lead's review of the built dialogs (no Critical; 2 Serious, 3 Moderate fixed).
- **Opening a shared link** (`/terminal/s/<link>`, signed in or a guest; piece 6). The chart opens in
  place of the first-visit chart, read only, and the greeting says it first: "Cody's shared chart,
  BTCUSDT 1h on kraken. Read only. Last changed 12 minutes ago, at 14:05 UTC." A link already open
  brings its tab to the front. A link that has ended, is full, or is one too many (5 followed a page)
  opens no tab and says why, and the reason also shows above the tabs with a Hide this message
  button. The download says "Shared charts open on the website only.", shown and said.
- **A shared link skips the guest limit** (Cody 2026-12-29). When the guest chart is full, a link that
  is shared now and has a viewer place free still opens for a new guest; each chart's 200 viewers
  bound how many come in this way. A made-up, stopped or full link does not get round the limit: it
  goes to sign in as before, and signing in comes back to the link, which then says why it did not
  open. Caveats: guests let in this way count toward the limit while they stay; the check reads the
  accounts database for a link it has not seen yet. Tests in `GuestAccessTests` (3) and on the real
  server with no guest place free (`WebHostGuestsIntegrationTests`); 5 sabotages turned them red.
- **The manual** has "Shared charts and remote assistance (website)" in Customizing: sharing, the
  update log, opening a link, the strip, Copy to my charts, Report, remote assistance from both
  sides, and ending it. `SHORTCUTS.md` adds Go bar `REPORT`, and `TABN`/`TABP` for a helper moving
  through the other person's tabs: on the website the browser keeps Ctrl+Tab, so these Go bar words
  are the only way today. The manual also says a reload stops your shared tab sending changes (the
  link shows the chart as it was).
- While you watch, each change is said on the Chart channel (F2 mutes it). A change to a tab you are
  not on is kept and said once when you switch to it: "While you were away, Cody changed ...". The
  page title names it: "Accessible Trade Terminal: Cody's BTCUSDT 1h on kraken (shared)".
- A strip above the tabs while a shared chart is in front: "Read only. Shared by Cody. Not investment
  advice.", "Last changed ...", and two buttons. It is not a live region; it goes inert behind a
  dialog, follows the tab in front, and if it goes while one of its buttons has focus, focus goes to
  the chart. **Copy to my charts** (also Ctrl+Alt+Shift+D and COPYTAB) makes the tab yours and stops
  following: "Copied to your charts. This tab is now yours to edit."; a guest hears "Copied for this
  visit. Sign in to keep it." **Report this chart** (also Go bar REPORT) opens a dialog: a Reason
  group (Spam, Misleading, Abusive, Other, none chosen), optional details up to 1000 characters, Send
  and Cancel. Send with no reason shows and says "Choose a reason." and focuses the first reason;
  "Report sent. Thank you." closes it and focus goes back to the Report button; "Too many reports. Try
  again later." stays in the dialog with focus on Send and your text kept.
- A report is an email to support@ with the reason, the details (control characters replaced), the full
  link, the owner's account and the reporter's (or "a guest"), and the line that takes it down. Each
  page can send 3 an hour and the site 50 a day. The chart's owner is not told.
- **Takedown** is one command on the server (`docs/SERVER_SETUP.md`): a `POST` to
  `/admin/shares/<link>/takedown` that answers only on the server itself and refuses anything that
  came through nginx. Viewers already watching lose the tab and hear "This chart was taken down. Its
  tab is closed." When the owner stops sharing, viewers keep the tab as their own editable chart:
  "Cody stopped sharing this chart. The tab stays, as your own chart." (the Share dialog's question
  now says "Viewers keep a copy as their own chart.", not "a frozen copy").
- Shared links are kept out of search and referrers: `/s/*` answers `X-Robots-Tag: noindex, nofollow`
  and `Referrer-Policy: no-referrer`, the page has the matching meta tags, and the server's log keeps
  only a link's first 6 characters. `SERVER_SETUP.md` has the nginx lines that do the same for its
  access log.
- Caveats: not heard, and not tried by two people in two browsers; the nginx log masking is not on
  the server yet (it goes with the release). Unverified: if a page's store outlives a reload, a link
  whose tab is already open says "Tab n: ..." before "Already open."; the page title's wiring has no
  test; the Report dialog at 320 px is not checked. The link in the report email came out as
  ".../terminals/<link>" until a test caught it. The accessibility lead reviewed the plan before and
  the built code after (accepted all 8 deviations; 4 fixes: the strip redrawn on a tab switch, focus
  to the chart when the strip goes, focus back to the Report button, focus to the chart after a
  refused link with session resume off; plus the takedown wording). Tests: `SharedChartAddressTests` (17), `SharedChartTakedownTests`
  (5), `LinkedChartsAttachmentTests` (40), `SharedChartDialogsTests` (29), `LinkedTabSurfaceSpeechTests` (2),
  `GuestStartupNoticeTests` (13); a wide run of 2263 had one failure, a Binance timing test that piece 6
  does not touch and that passed 5 of 5 alone. Sabotage: 32 of 32 red (one more first broke the build
  and was redone), then 9 of 9 on the review's fixes.

## [2.21.0] — 2026-12-29

Cody, 2026-12-29: "update the website so it is current, cut a new release if it requires one, push". The
website's alerts and paper trades while away, with email confirmation, are server code, so they go live
only with a release (release, server and website together). Everything since 2.20.0 is below; the contact
form and the audio tour removal were already live on the website and are here for the record. The desktop
app does not change. Runtime stays **10.0.16** (still the newest 10.0 patch on nuget.org on 2026-12-29).
The SDK list is `AccessibleTrader.Tests/Fixtures/SdkSurface/2.21.0.txt`.

The full Release run before the tag (17115, alone) found two guards the away-alerts work had missed, both
fixed here: `SERVER_SETUP.md` had no rows for `AlertEmail__PerDay` and `HostedAlerts__TwelveDataPerDay`
(`ServerSetupDocumentsEverySettingTests`), and `AwayAlertsUnitTests` was not in the
`ProviderCredentialBridge` collection although its file uses `RecordingAccountEmailSender`
(`ProviderCredentialBridgeEnrollmentTests`). The SDK list is the same as 2.20.0's, member for member.

**Released 2026-12-29.** CI green on all three workflows at aef7ae14; tag v2.21.0. Six of the seven
downloads built the first time; the Mac app's build never got a GitHub Mac runner (four tries, each
cancelled after 15 minutes with no step run; GitHub reported Actions as working). Checked by hand: the
signed update list names the same six files and hashes as `SHA256SUMS.txt`, openssl verifies its signature
with `ReleaseKey2026` and rejects a one-byte change, and `audit-release.py` finds the same payload in every
download as 2.20.0's. Server deployed 16:36 UTC (stamp `2.21.0+aef7ae14`, .NET 10.0.16, no errors, the
alert monitor active at a 60-second poll). Website on 2.21.0 the same minute: features, status, privacy,
download, llms.txt, sitemap, the docs from the tag, llms-full and FAQ 9. The download page's Mac app row
points at 2.20.0's file (the same app) until the 2.21.0 build lands. `latest.json` names 2.21.0 from 16:37
UTC: a failed hourly check is silent (no chime, no window) and the Mac app does not install updates itself,
so Windows and Linux downloads were not held back for it. Blog post 29 and the Facebook group post now say
the away alerts are live. Nothing in 2.21.0 has been heard, and no real away-alert email has been sent yet.

The Mac app's build got a runner on its sixth try (18:02 UTC) and the release job added it: the signed
update list now names all seven files, matches `SHA256SUMS.txt`, openssl verifies it, and the six earlier
hashes are unchanged. The app's Info.plist says 2.21.0 and its file list is the same as 2.20.0's. The
download page's Mac app row was pointed back at 2.21.0 at 18:10 UTC (the pin lasted about an hour and a
half).

### Website: alerts keep working after the browser closes, and email you, 2026-12-29 (released in 2.21.0, not heard)

Cody, 2026-12-29: "Yes, revert the decision made earlier for alerts. Yes on the stock alerts. I'd say 10
emails a day or maybe even 5 emails a day and in browser alerts I don't think should be capped ... and yes
confirm email before creating alerts". This reverses the 2026-09-11 gate that kept the hosted site's
server-side monitor off.

- **Confirm your email address.** Sign-up mails a confirmation link; the account page has a "Confirm your
  email address" section with a resend button (once per 5 minutes) until it is done. The link lands on
  `/account/confirmaddress`: GET only checks it (mail scanners fetch links), POST confirms. Sign-in never
  waits for it. Read as: confirmation gates the server watching and the emails, NOT making an alert. Alerts
  set in the browser work for everyone, guests included, while the page is open.
- **Who is watched while away** (`AwayAlertsEligibility`): a signed-in account with a confirmed address that has
  not unchecked "Keep watching my alerts after I close the browser". That checkbox is the older
  `alerts.serverSide` setting (default on), which until now had no control at all while the "turned off"
  message pointed at it. Guests' folders are not under `users/`, so the monitor never sees them. The alerts dialog says once per visit, after the first alert is added, why that
  account is not watched ("Confirm your email address on your account page to keep your alerts working after
  you close the browser."); Delivery settings has a "While you are away" group that says the same, or offers
  the keep-watching checkbox and, while it is checked, the email checkbox and the browser notification
  buttons (removed, not disabled, while watching is off, as the accessibility lead advised).
- **The monitor is on for the hosted site** (`DemoPolicy.AllowHostedAlertsWhileAway`, Hosted only; the
  desktop's own monitor stays desktop-only).
- **Email** (`AwayAlertMailer`): everything one look found goes in ONE email per account, each alert with a
  "To stop this alert, open:" link. Limit `AlertEmail:PerDay`, default 10 a day per account (UTC days). The
  email that reaches it says it is the last today; later ones are counted, and the next email says how many
  were held back and points to the change log (Alt+U). Browser notifications and the change log are not
  limited. The count lives in the account's folder (`alert-email-count.json`), so a restart does not reset
  it. A failed send is not counted. Bodies and addresses are never logged.
- **The stop link** (`/account/stopalert`): signed, lasts 30 days, names one alert of one account. GET shows
  the alert and a "Turn off this alert" button; POST turns it off. No sign-in needed: the link is the proof.
- **Stock alerts** (Twelve Data): looked at every 5 minutes while the US market is open, hourly while it is
  shut, at most `HostedAlerts:TwelveDataPerDay` requests a day (default 200), and the monitor now waits on
  the server's one Twelve Data budget (it used to bypass it).
- **Paper trades fill and are emailed while you are away** (Cody, 2026-12-29: "I want liquidation notices
  and limit fills to be sent to the user by email as well"). Until now a website paper order filled only
  while a tab was open, since only a tab fetched bars; with the browser shut, a stop resting since yesterday
  could not trigger. Now, for a watched account with no tab open, the monitor feeds the account the bars of
  every chart it has a position or resting order on (`HostedAlertMonitor.KeepPaperAsync`), from the last bar
  the account itself heard on that chart (the tab's last bar, or the last look's), never an older one: an
  order is stamped with that chart's last bar when placed, and an older bar fed afterwards would be judged
  against the stamp as if its dip came after the order (`PaperTradingProvider.LastBarDate`). The first
  look after a server restart feeds only the newest bar. It is the user's one shared account (`PaperAccountHub`), built from its file when no
  tab has built it since the server started, so a tab that opens later trades on the same account. What
  filled goes in the same email as the alerts, as the terminal says it with "Paper" in front ("Paper order
  filled.", "Paper stop loss hit.", "Paper take profit hit.", the trailing kinds, "Paper order rejected for
  X. <why>"); also to browser notifications and the change log (Alt+U, the terminal's own entry).
  "Paper position liquidated." is always sent, past the day's limit (`AwayPaperTrades`). Cancels are not
  sent: here they are only the other half of a pair that just filled. With a tab open the monitor leaves
  the account alone: the tab feeds it and says its fills. The email's held-back line now reads "Email
  limit reached: N more alerts or paper trades were not emailed." Subjects put the news first and end with
  "- Accessible Trader". A paper notification's title is its first sentence ("Paper order filled") and its
  body the rest, so a phone does not read it twice. An accessibility review of the wording asked for these
  three and for the manual's timing sentence to say what decides 5 minutes or an hour.
- **Defect fixed: a crossing at a bar boundary was never seen.** The monitor compared the newest bar's close
  with the last bar's close. When the last look saw the forming bar under the level and that bar then closed
  over it, the next look compared two bars both over the level: no crossing, no alert. A spike through the
  level and back inside one look was missed the same way. Price and candle crossings and touches now read
  the price as it stood at the last look against every high and low traded since (`AwayPriceWindow`, and
  `AlertEvaluator.CrossingsReadTheRange`, on only in this monitor). Indicator, line and pattern alerts read
  the real bars as before.

Tests: `AwayAlertsUnitTests` (20), `AwayPaperTradesTests` (12) and `AwayAlertsIntegrationTests` (the real
monitor loop over two real accounts with made-up bars: only the confirmed account is mailed; the email's
stop link turns the alert off on POST and not on GET; a bad link says so; a resting paper limit order
fills with no tab open and is emailed once, and the unconfirmed account's order waits; a short is
liquidated and emailed; with a tab open the account is left to the tab; a dip in a bar that closed between
looks fills; a bar from before an order, fed after a tab session, does not fill it; with the email switch off
a fill is logged and not mailed), plus `AccountConfirmAddressTests`. Paper sabotages: 23 of 24 went red and
were restored (the pass never run, run with a tab open, fills not emailed or not logged, the email switch
ignored, the resting and liquidation filters, the wording of each kind, liquidations not past the limit,
cancels mailed, the account's last bar ignored or stepped back from, every bar fed on the first look, bars
fed newest first, the notification title, its body repeating it, the subject order, "it" for one held back); the 24th, building an account that never traded, only costs memory. One first stayed
green and needed a test: the email switch. Writing the tab-session test found a defect in the first
version, which picked up from the monitor's own last look and so fed bars older than the tab's last one;
it now starts from the account's. Alert sabotages: 32 of 32 went red and were restored. They cover: the window (an old extreme counted again, closed bars ignored, stepping backwards, line alerts reading the window), the evaluator range option (ignored, or on everywhere), the email limit (off by one, no liquidation bypass, a failed send counted, the held count never cleared, the day never resetting, no "last email today" line), stocks (open and shut on the same cadence, bars not clamped, the Twelve Data allowance never spent or never reset), an unconfirmed account watched, an unsigned stop token accepted, and end to end (windowed alerts reading plain bars, no confirmation gate, the GET stopping the alert, the POST not saving), plus the accessibility fixes (the away note never said, interrupting, or tacked back onto "Alert added"; the stop page heading fixed at "Alert stopped"), and the keep-watching checkbox (shown to an unconfirmed account, writing the email key, the email checkbox kept with watching off, the choice not saved, any signed-in account counted as ready, the checkbox not linked to its hint). Two of them first stayed green and needed a test: an old high counted again, and a hand-written, unsigned stop token. The accessibility lead reviewed the dialog, the settings group, the stop page and the email: nothing critical; its five fixes are in. A second review covered the keep-watching checkbox: removing the dependent controls is right, and its hint now says they appear once it is checked and says "Uncheck" rather than "Clear" (the email footer too).

Caveats:
- Nothing here has been heard, and no real email has gone out from it.
- After a server restart the first look at each chart reads the last two bars, as before the window, so an
  alert can fire again for a crossing it already reported.
- A browser with the terminal open keeps its own copy of the alerts and can save it over a stop link's
  change; the stop page says to check the alert there.
- "Only once" alerts are not built.
- The capability manifest changes, so the deploy script's terminal caps md5 (`f5b61b9a`) will not match.

### Website: the contact form emails support@, 2026-12-29 (live 2026-12-29 14:14 UTC)

Cody, 2026-12-29: "hook up that contact form". Until now the Contact page (`/support`) only saved each
message to the `support_messages` table and told nobody; 32 messages had built up since June, two of them
from real people (reported to Cody). Now each saved message is also sent through Brevo to
support@accessibletrader.com (`SUPPORT_TO` env overrides), with the sender as Reply-To, so answering is
just Reply. The subject is "Contact form, NAME: SUBJECT"; the body lists From, Category, Subject and
Message number, then the message (the HTML copy escapes it). Saved first, then sent: a failed send logs
the status only (never the message) and the visitor still sees their message as received. The success
message no longer says replies come from a codyhurst.com address. Files: `includes/mailer.php` (new
`mail_send_support_message`, `mail_brevo_send` takes an optional Reply-To), `includes/support.php`,
`includes/handlers/support_handler.php`, in both website copies (`att-website-prep/markets/prototype`
and `vps-current`). Tested on the server against a fake Brevo (success, a 400 refusal, and header and
HTML injection in the name, subject and message), then one real message through the live form, which
Cody received; the test row was deleted. Backups: `*.bak-20261229-contact` beside each live file. The
accessibility lead found nothing blocking; its note that the success message (already in the page on
load, in a polite live region) may not be read out until the reader reaches it is not fixed and
predates this change.

### Website: the audio tour removed, 2026-12-28 (live 2026-12-29 02:23 UTC)

Cody, 2026-12-28: "remove the 3 minute audio tour I don't like it". In the website copy
(`att-website-prep/markets/prototype/site`, next to this repository's folder): the home page's "Hear what
a market sounds like" block (the player and its transcript), the features page's "Listen to the audio
tour" link (the manual link beside it stays), and their styles. The accessibility lead found nothing
to fix; on its note, the thanks page's "Hear a preview, audio walkthroughs" line (an old demo link, the
page itself forwards to /download) now reads "Try the terminal". Put live on Cody's word ("go ahead and
update the site, clean up and remove the mp3"), outside a release: the three PHP files copied, the same
three CSS edits made to the live `style.css` (its theme block is regenerated on the server, so the
prototype's copy was not used), and `/audio/sonification-tour.mp3` moved to
`~/backups/tour-removal-20261229-0223/` with the empty `audio/` folder removed; its address answers 404.

## [2.20.0] — 2026-12-28

Cody, 2026-12-28: "yes, start the 2.20 release now so everything goes out together". Everything since
2.19.0 below: Pine Script on the website, other symbols and currencies, drawings, alerts and statistics in
Pine, the Strategies window's Pine tab, one `/terminal/` page open to guests with a first-visit chart (the
demo is gone), and the markets pages (snapshot, macro data, release calendar, six markets, news, filings,
Today for you). Most of it was not heard by Cody before the cut. Runtime stays **10.0.16** (still the newest
10.0 patch on nuget.org on 2026-12-28). The SDK list is `AccessibleTrader.Tests/Fixtures/SdkSurface/2.20.0.txt`
(23 lines added since 2.19.0, none removed). This is the first release the 2.19.0 updater can install.

Release-day correction, found by `tools/update-e2e/run.sh` (failed twice, then passed with the fix):
- **After an update, "Accessible Trader X is installed." was never heard.** The update window says it on its
  first render; since the first-visit work the reopened chart finishes loading after that, and its
  "BTCUSD on Bitstamp, 1d. Ready." interrupts, so the sentence was cut off. It now waits until the chart has
  loaded or failed, at most 15 seconds (`UpdateDialog.SayOnceTheChartIsOpen`). Two bUnit tests, each red
  with its part undone (said at once; no time limit), Release. Accessibility lead: no must-fix; it confirmed
  the order (the chart's "Ready." first, then the update sentence) and asked whether the store could already
  read Ready before the restore starts (it cannot: a new session starts at `Booting`). The e2e then passed:
  2.19.0 updated itself to 2.19.1 on Linux and the tab said all three update sentences. Windows and Mac
  update paths are still not run anywhere.
- **CI's browser harness went red on the first push** (`The_help_headings_did_not_add_tab_stops`, 21 not 19;
  the browser tests run only in CI, so the 103 commits since 2.19.0 had not run them). Help gained one
  section on purpose (Data sources and credits), so 20 is right; the 21st was the section's link, counted
  while its section is closed. The harness's tab-stop counter now skips anything inside a closed `<details>`
  except that section's own `<summary>` (red with that filter removed: 21). Whole browser suite run locally
  against Chromium: 294 passed, 1 skipped.

**Deployed 2026-12-28, 21:51 UTC** (tag v2.20.0 = 7a9c1014; server and website together, `latest.json` last):
- The hosted terminal: publish `/opt/at-publish-20261228` (ServerPublish + PinShippedRuntime, 35 plugin
  hashes, runtime 10.0.16), rollback `/opt/accessible-trader-terminal.rollback-1228-215101`, backups in
  the server's `~/backups/220-20261228-2151/` and `~/backups/trade-site-20261228-2151.tgz`. 0 errors,
  0 restarts. The Capabilities line differs from 2.19.0 only by `IsDemo=off` being gone. The database
  migration `MarketsPreferences` ran at start.
- Settings added: `Accounts__Guests=true`, `Hosted__LiveSettingsFile` (the Pine limits Cody accepted, in
  `/etc/accessible-trader-terminal.live.json`), `Markets__EiaKey`. A 4 GB swap file, swappiness 10.
  `Markets__Refresh` waited for support@accessibletrader.com to take mail (the SEC writes there before
  blocking). NameSilo's three servers answered "Relay access denied" until 22:23 UTC and 250 from 22:33;
  **`Markets__Refresh=true` went on at 22:33 UTC** (env backed up as `terminal.env.before-refresh`), 0
  restarts, 0 error lines, healthz 200. First answers: the daily figures 22 of 22, the crypto summary,
  106 headlines, 5 filings (Broadcom and Oracle and Costco reports, two Coca-Cola and Johnson & Johnson
  leadership changes), and at 22:52 the Twelve Data prices at the 28 December close (12 companies, 4
  index funds, 11 sector funds, 6 commodity funds, spot gold; 34 credits, one every 15 seconds, so a
  round takes about 8.5 minutes). The live calendar check passed (no cell spills, columns aligned at
  1280/640/320 px and 100/200/400% text). Not checked: opening the five filings and EDGAR's
  `type=10-Q` list (one SEC request a day, already used).
- The demo service is stopped and disabled. Both sites send `/chart/` and `/app/` to `/terminal/`.
- The website: the 2.20.0 and markets pages (45 files), the FAQ and nav rows, the nav's Chart renamed
  Terminal, and the site and email-list name **Accessible Trader** (Cody: "change the name when you deploy
  the site"), the list's newsletter footer too. Docs and `llms-full.txt` are from the tag. `theme-sync apply`
  only reformatted the token block (all 78 values unchanged).
- **Found by the live checks and fixed the same hour: every page scrolled sideways at 320 px with the text
  doubled.** The footer's "Part of the codyhurst.com network" heading (uppercase, one unbreakable word)
  widened the footer's grid; the prototype had no network links, so its own check never saw it. The footer's
  grid children may now shrink and that heading, its links, the footer's extra text and the copyright line
  break inside long words. Reflow 48 page views ok, focus rings ok (worst 6.18:1). Accessibility lead: no
  must-fix. The calendar's alignment check cannot run until the markets data is on (no tables yet).
- **The Mac app built on the third try.** GitHub had no Mac runner free for 15 minutes twice ("The job was
  not acquired by Runner of type hosted"; no GitHub incident posted); the release published the six other
  downloads each time, and the third re-run built it at 22:21 UTC and re-signed the update manifest with all
  seven. Checked by hand: the manifest's hashes = SHA256SUMS (7), `openssl` verifies its signature with
  `ReleaseKey2026` and fails on a one-character change, and the release audit has the same payloads as
  2.19.0 (35 plugins in each download; no worker in the Mac app, as Apple's rules require).
- The website's download page went to 2.20.0 (sizes from the release API; all 8 links answer) only once
  all seven were on the tag, then `latest.json` at 22:30 UTC, last. `llms.txt` has a 2.20.0 paragraph
  ("ordering with real money is untested in 2.20.0"), and the sitemap's dates for the 8 changed pages.
- **The download page's pin was broken, found while deciding whether to pin the Mac app to 2.19.0:** a
  pinned row linked to `...download/v2.19.0/AccessibleTrader-macOS-2.20.0-universal.zip` (the file name
  kept the page's version; 404), and its `aria-label`, which replaces the link text, never said the
  version. A pinned row now names its own version's file and says ", version 2.19.0" (rendered with a
  pinned Mac row before and after; the new link answers). Not needed in the end. Accessibility lead: no
  must-fix; if a row is ever pinned, also say so in its "What it is" cell.

- **Website: the email list sends** (2026-12-28, on the live server; Cody's go). The Brevo API key is in
  the site's env file (copied from Cody's file, never printed; the old file is kept as
  `.bak-20261228-brevo`), the postal address is in `site_settings.mail_postal_address`, and Cody added
  the server's addresses to Brevo's authorised IPs (the first send was refused: "unrecognised IP
  address"). Tried end to end with support@accessibletrader.com through the live form: Brevo accepted it,
  the link's page asks before confirming, Confirm, the link again ("already"), Unsubscribe and a bad link
  each show the right page and change the row as they should; the test row was then deleted. The three
  people waiting since 2026-11-22, 12-19 and 12-28 got their confirmation emails. Fixed on the way:
  `newsletter.php confirm-pending` deleted pending signups 30 days after SIGNING UP, before sending, so
  the 2026-11-22 one would have been deleted unasked instead of emailed; the 30 days now run from the
  confirmation email (`.bak-20261228-clock`). Domain mail records: Brevo's DKIM and DMARC are in.
  Caveats: none of the three has confirmed yet; whether the emails reached inboxes is not known here.

- **Website: the terminal's address is `/terminal/` everywhere** (2026-12-28, Cody: "I want /terminal
  everywhere"; not deployed). The hosted path base and the emailed links' default are back to
  2.19.0's `/terminal` (they were `/chart` since 2026-12-26, never released), so for the server
  nothing moves: the readiness check and the proxy rules stay as they are. `/chart/` (the old Chart
  page) and `/app/` (the old demo) forward to `/terminal/` with a 301, kept until the stats show
  nobody uses them. Both cookies are `Path=/`, so a signed-in visitor stays signed in. The website's
  links, the restart page (which now says "terminal"), robots, llms and the FAQ/nav script move with
  it, by one more step in the website's prepared changes (`att-website-prep/2.20.0/terminal_address.py`).
  Two new guards: the forgot-password email's link is checked whole against the default
  (`https://accessibletrader.com/terminal/...`; before, only its path was), and a hosted head
  reached without its prefix still serves `<base href="/terminal/">`. Four sabotages (the path
  base, both emailed-link defaults, that fallback) each go red in Debug and Release. The
  accessibility lead's review caught llms.txt saying "the old addresses /terminal/ ... redirect
  here" (left from the `/chart` draft); the script now writes `/chart/` there and stops if any
  "old address" sentence names `/terminal/` (red with that line removed). FAQ 9 and 12 now say
  "terminal", as the markets pages do; the two website releases ship together. Caveats: the
  forwarding was checked by reading the nginx rules, not run; it is run in the deploy's checks.

- **Website: spot gold on the Commodities page** (2026-12-28, Cody: "Yes to one more 12 data check").
  The hourly Twelve Data check asks for `XAU/USD` too (`MarketsStocks.Spot`), so a check is 34 credits
  (was 33). After the funds' sentences (the heading above them counts the funds, so the gold sentence
  follows them; the accessibility lead) comes the gold price at its own time: "Gold was $3,587.17 a
  troy ounce at 1:38 p.m. US Eastern (18:38 UTC), down 1.3% on the day." Gold trades nearly around the clock, so its quote can be
  a day ahead of the funds' (Monday morning before the US open), and then the sentence names its day;
  a gold quote from a day older than the funds' is left out. It is in no table (it is not a fund). The
  page's lead starts "Today's gold price" (and is shorter, 155 characters, as the page's description), the credit says "Gold and fund prices from Twelve Data", and
  `/sources` lists the gold price. No spot silver: the free plan refuses `XAG/USD` ("available starting
  with the Grow or Venture plan", live 2026-12-28). 1 new test against the live answer's shape; 9
  sabotages red in Debug and Release (one puts gold back first). NOT heard by Cody, NOT deployed.

- **Website: the accessibility statement** (2026-12-28, Cody: "I test with NVDA, Orca, voiceover and
  talkback"; "support@ isn't a real address"): the testing list names NVDA on Windows, Orca on Linux,
  VoiceOver on Apple devices and TalkBack on Android; "Report a problem" points to the contact form
  only (support@accessibletrader.com was never a mailbox).

- **Website: a Commodities page** (2026-12-28, Cody: "I saw gold under the forex heading which I
  wasn't expecting"; "implement the commodities page"). `/commodities`, "Commodities: gold, silver,
  oil and gas prices and news", between Forex and Bonds in the Markets nav, the footer, the home
  snapshot, Today for you and the follow choices. **Prices:** six commodity funds in the hourly Twelve
  Data check (`MarketsStocks.Commodity`): GLD, SLV, USO, UNG, CPER and DBA, so a check is 33 credits
  (was 27). The heading counts them ("4 of 6 commodity funds are up so far on 28 December 2026"),
  then the strongest and weakest, the as-of time and a Commodity funds table, with a sentence before
  it that a fund's price is not the commodity's own number. `/api/markets` `stocks` gains
  `commoditiesHeadline`, `commoditiesSentences` and `commodities`. **Oil:** the EIA's daily WTI and
  Brent from the daily snapshot, each with its own day ("WTI crude oil rose to $81.20 a barrel on 24
  December 2026, up 1.5% from the day before."), then whether the funds are open
  (`MarketsMarketPages.Oil`). **News:** FXStreet's stories whose titles name gold, silver, oil,
  natural gas, copper, OPEC and the like (whole words) move from `/forex` to `/commodities`
  (`MarketsNewsSource.Split`, `MarketsNews.MarketOf`), five newest for each market. **Hours:** the
  funds keep US stock hours and closed days; futures nearly around the clock Sunday evening to Friday
  afternoon US Eastern, spot gold and silver nearly so on weekdays. A purple accent (7.1:1 light,
  7.8:1 dark) and a stacked-bars icon. Gold and silver are funds only (spot gold added the same day,
  above). 3 new tests; 30 sabotages red in Debug and Release (gold, silver and oil words each pinned
  after "gold" alone stayed green).
  NOT heard by Cody, NOT deployed.

- **Website: news summaries read cleanly** (2026-12-28, Cody: "make those small fixes"). Yahoo Finance
  stops its summaries at about 100 or 500 characters, sometimes inside a word ("spending on artificial
  intelli"); for Yahoo only (`MarketsNewsSource.CutsSummaries`), a summary that does not end a sentence
  now ends at its last whole sentence when that keeps at least half of it, else at its last whole word
  with "…". Other publishers end some summaries without a full stop on purpose ("October 27-28,
  2026") and are left whole. For every feed: a credit in front ("Investing.com -- ", a newswire dateline
  ending "/PRNewswire/ --") and a leading "Key Takeaways" are dropped, as is the BEA's trailing "Full
  Text" link; a trailing "..." or "[…]" reads as one "…". 1 new test from the 2026-12-28 wording; 12
  sabotages red in Debug and Release. NOT heard by Cody.

- **Website: Latest news on every market page; `/stocks` is companies, `/indices` the funds; `/news`
  retired** (2026-12-28, Cody: "the headline is the link to their site and maybe a 3 line excerpt";
  "the stocks page should give stocks like apple, tsla, amzn, mstr"; "the headlines should be part
  of the separate market pages"). Each market page and `/macro` has an h2 Latest news: each story an
  h3 whose link is the headline and opens the publisher's site, the publisher and date, and the
  publisher's own summary (plain text, about 300 characters at most, cut at a whole sentence or a
  word). The home snapshot has one "Latest news:" line under each market, never the same story
  twice. The home page's Latest headlines is gone (the Fed and ECB stay on `/macro`), and `/news`
  answers 301 to the home page; its "What changed in the figures" is on `/macro`. **Feeds**
  (`MarketsNews.Sources`, 24 a check, hourly): Yahoo Finance per company (stocks), CoinDesk, The
  Block and Decrypt (crypto), FXStreet (forex), the Fed, the ECB and CNBC Finance (bonds),
  MarketWatch and CNBC Investing (indices), the BEA and CNBC Economy (macro); MarketWatch's and
  CNBC's are kept to stories with the market's own words (`Topic`, whole words). `/api/markets` gains
  `newsByMarket`. **Stocks:** twelve companies (AMD, Netflix, Palantir and MicroStrategy added), 27
  Twelve Data symbols in all; `/stocks` leads with how many companies are up and the strongest and
  weakest; the index and sector funds and their sentences moved to `/indices`, whose "There are no
  index levels on this page" paragraph is gone. New titles: "Stocks: company prices, filings, market
  hours and latest news", "Indices: futures, funds, ETFs and news". `/sources` gains News headlines
  and Twelve Data. Most news sites' terms do not allow this; Cody accepted that risk. 6 new tests;
  sabotages red in Debug and Release. Feeds read from one sample each, 2026-12-28; NOT heard by Cody.

- **Website: a market snapshot on the home page, prices on `/stocks` and `/indices`, "terminal"
  everywhere** (2026-12-28, Cody: "the heading itself should be the link to the page ... each page will
  be the fuller more detail version of that market"). The home page's "Market snapshot for <date>" has
  one h3 per market (Stocks, Crypto, Forex, Bonds, Indices, Macro), the whole heading a link to that
  market's page stating its key fact, one sentence under it, then the six macro cards; then Latest
  headlines (retired the same day, above) and a short "The terminal". `/markets` answers 301 to the home page. A Markets nav under
  the main one links the market pages, Macro, News and the calendar. The site says "terminal" where
  it said "chart" (the address became `/terminal/` the same day, see the address entry). `/macro` ends with "From the central banks" (the
  Fed's and the ECB's releases); `/stocks` gains the latest company filings.
  **Stock and index fund prices** (`MarketsStocks`, `MarketsStocksService`): 23 Twelve Data quotes
  (SPY, QQQ, DIA, IWM, the eleven sector funds, eight large companies), one every 15 seconds on the
  same per-minute budget as the terminal's Twelve Data charts, only while someone has read the pages
  in the last hour: hourly while the market is open (`Markets:StocksEveryMinutes`) and once after
  the close. Needs `TWELVEDATA_APIKEY` and `Markets:Refresh`. `/stocks` leads with SPY's move ("The
  S&P 500 fund (SPY) is up 0.8% so far on 28 December 2026"), the other index funds, how many
  sector funds are up and the strongest and weakest, with tables of the funds and companies;
  `/indices` leads with the four index funds. `/api/markets` gains `stocks`. Twelve Data's free plan
  is for "internal non-display usage"; Cody accepted that risk. 12 new tests; 26 sabotages red in
  Debug and Release. The quote answer is read from Twelve Data's documentation, NOT seen live (no
  key here); NOT heard by Cody.

- **Markets pages: the heading is the news** (2026-12-28, Cody: "the key headlines ... should be
  the heading itself so as a screen reader user presses H ... they hear what is important"). Website
  pages in `att-website-prep/markets/prototype/site`, figures from the chart server's
  `/api/markets`, which gains two top-level fields, `crypto` and `news` (also in the 503 answer).
  `/markets` is a board: five h2s, each a market's key fact ("Crypto: Bitcoin is down 3.0% over 24
  hours, at $48,321"), one sentence and a link under each, then News, Macro data, the calendar and
  the sources; no macro data there any more. Every market page's first h2 is its own key fact, and
  its title matches its h1.

  **Crypto** (`MarketsCrypto`, `MarketsCryptoService`, every ten minutes): from CoinLore (free,
  commercial use allowed with its "Data provided by CoinLore" link), Bitcoin's 24-hour move and
  price, the altcoins' move (the ten biggest coins after Bitcoin, weighted by market value, not
  counting dollar coins or wrapped bitcoin), Bitcoin dominance with Ethereum's share, the total
  market value and Bitcoin's supply; a table of the ten biggest coins; and the Crypto Fear and
  Greed Index from alternative.me as its own heading with its date. A check that gets no usable
  answer keeps the old summary and its time; prices over an hour old say so.
  **News** (`MarketsNews`, `MarketsNewsService`, every hour): the Federal Reserve Board's monetary
  policy press releases and the ECB's press releases, five each, titles as published, links only
  to the publisher's own https host (a DTD or a non-RSS feed gives nothing; a failed feed keeps its
  old items). A new `/news` page (each story an h3 whose link is the title) and **Latest headlines**
  on the home page (five, at most three from one bank).
  **Forex**: a table of what one US dollar bought in eleven currencies, worked out from the ECB's
  euro reference rates, with the dollar's move from the day before; the headline says how many
  currencies the dollar rose against. **Stocks**: which trading is open now (overnight, pre-market,
  regular, after hours) first, then when regular trading next opens, skipping holidays, with UTC
  times and a clock-change warning. **Crypto's Coming up** has only the Fed, CPI and jobs.
  "Words to know" is now "Key <market> terms"; venues sit under "Supported crypto exchanges",
  "Supported forex brokers" and so on, followed by **In your browser** (what the chart on this
  website has); the developer line about Twelve Data is gone. `/sources` lists CoinLore,
  alternative.me, both press-release feeds and FRED, and says what is not shown and why (stock
  prices, news sites, Bank of England and Bank of Japan news, network figures).

  **Short headings** (the accessibility lead's review, 2026-12-28): each heading is the fact alone, the
  times and the size of a move in the sentence after it ("US stock markets are open now for regular
  trading", then "Regular trading ends today at 4:00 p.m. US Eastern (21:00 UTC)."; "The US 10-year
  Treasury yield rose to 5.04% on 24 December 2026", then "That is up 0.01 percentage points from the
  day before."). Indices has its own heading, about the funds that track them ("US index funds are
  open now for regular trading"), so `/markets` no longer says the stocks sentence twice. The Fear
  and Greed Index is an h2 on `/crypto` (2 reaches it); the home page's filings are h3s like `/news`,
  with the year; a story that opens a PDF says "(PDF)"; the sections headed by a long fact are no
  longer named regions (a landmarks list would repeat the sentence); `/news` keeps to news (the
  crypto summary stays on `/crypto` and `/markets`). In the chart's Help, the sources link opens in
  the browser.

  **Fewer words** (Cody, 2026-12-28, after reading the preview): the Fear and Greed heading carries
  its day ("The Fear and Greed Index for 28 December 2026 is 13/100, extreme fear", his wording) and
  one sentence explains it. The credits sprinkled through the pages ("felt like a research paper")
  are gone: `/sources` is the credit for every figure, linked as "Data sources" in every page's
  footer, with "Data provided by CoinLore" in the footer (CoinLore's terms ask for a visible
  link). The one credit left on a page is "From alternative.me" under Fear and Greed, which
  alternative.me's terms ask for next to the figure. The market pages' "In your browser" says the
  terminal also runs in the browser, free, as a guest or with an account, and what it has there for
  that market, instead of "The chart on this website, with nothing to install, has:". Three more
  sabotages red in Debug and Release.

  **Licensing** (docs/MARKETS_SITE_DESIGN.md, "Sources and their terms"): CoinGecko's and
  CoinPaprika's free plans are non-commercial, so neither is used; no crypto news site allows its
  headlines to be reused. NOT settled: the chart in the browser still uses Twelve Data (its free
  plan does not allow public display) and CoinGecko, Mempool and DefiLlama; Cody to decide before
  the release.

  12 new crypto and news tests, 7 new market-page and endpoint tests; 34 sabotages, each red in
  Debug and in Release, the files restored byte for byte. NOT tried against the live publishers beyond one saved answer each on
  2026-12-28; NOT heard by Cody. The 23/5 overnight session on holiday evenings is unverified.
- **Bonds market on the web chart** (2026-12-28, Cody's request): the hosted chart now offers
  **Bonds**, with five US Treasury yields from the Federal Reserve Board's H.15 release, published by
  FRED: 3-month, 2-year, 5-year, 10-year and 30-year, as daily bars, named in plain words ("US
  10-year Treasury yield"). FRED now also declares the Bonds market; the symbol list for it is that
  fixed set, and the plain name is turned back into the FRED series id (DGS3MO, DGS2, DGS5, DGS10,
  DGS30) for the request, so a saved "DGS10" still loads. The data service lets a Bonds provider
  be either a candle or a single-value line provider (the desktop Bonds list now shows FRED beside
  Interactive Brokers), and Bonds is in the hosted market whitelist. Tests: `BondsMarketTests`
  (five guards, each proven red by reintroducing its bug). Not yet checked against the live FRED:
  no request was made, so the five series ids returning daily values is from FRED's documentation.
  Bars are stamped by release date like every FRED series (a yield lands the day after the close).
  The FRED notice ("This product uses the FRED API but is not endorsed or certified by the Federal
  Reserve Bank of St. Louis.") is in the chart's Help, under "Data sources and credits" (guarded by
  rendering the dialog), and on the website's bonds page and `/sources`.

- **Website rework, product first** (2026-12-28, Cody's choices): the site, its titles and emails
  are "Accessible Trader" (the domain's name); the software stays "Accessible Trade Terminal". Every
  page title now ends "- Accessible Trader". The home page opens with "Serious market tools,
  without compromise", Open the chart before Download, then **Global macro metrics** (the six
  cards, What changed and Coming up), **Latest company filings**, the features in five groups
  (Chart, Analyze, Script and test, Trade, Stay informed), Why it exists and a short Accessibility
  section. The big picture page is now **Macro data** at `/macro`; `/big-picture` (with or without
  a slash or a query) answers 301 and the browser keeps the `#fragment`, so old links and every
  section id still work. A new **accessibility statement** at `/accessibility` (WCAG 2.2 AA, how
  it is tested, known gaps, how to report a problem, a section for teachers and rehabilitation
  counselors); the footer links it with Markets and Macro data. The Listen button's description
  now begins "Sound plays only when you press Listen." The morning email page's home link says
  "Back to Accessible Trader" and its summary choice says "The macro summary, in three sentences".

  **Latest company filings** (`MarketsFilings`, `MarketsFilingsFetcher`, `MarketsFilingsService`,
  `MarketsFilingsStore`): the newest annual and quarterly reports and news 8-Ks (earnings,
  bankruptcy, restatement, cyber incident, change in control, deals, write-downs, auditor change,
  listing notice, leadership change) of 25 large companies, one line per company, five lines,
  newest first: "Apple's quarterly report, filed 23 December" with New York's date, linking the
  filing on sec.gov. A static list rebuilt every hour, no carousel and no live region. One EDGAR
  request a second with a contact User-Agent; a feed under another company's name is never used;
  a failed company keeps its old line; a check in which EDGAR answered nothing keeps the saved list
  and its time. Only with `Markets:Refresh=true`. 12 filings tests and 2 endpoint tests; 18 sabotages
  red in Debug and Release.
  NOT yet tried against the live EDGAR (one request a day was the budget while building), so the
  `type=` filter giving only that form is assumed.

  The home page at 320 px with 200% text no longer scrolls sideways (it was 454 px in a 305 px
  window, WCAG 1.4.10): long words wrap in headings and text (`overflow-wrap: break-word`, not in tables), the macro bar
  values and the line charts' end labels stack under the chart when it is narrow for its text
  size (container queries, so they follow the text size, not the screen), with no
  `overflow-x: hidden` on the page. `check-reflow.mjs` beside the prototype checks 13 pages at
  320 px in both themes at 100% and 200% text (52 views, all clear) and fails if the page hides
  its overflow. The focus-ring check now presses Tab once per page, since a fresh browser
  matches `:focus-visible` on scripted focus only after a key; it covers `/macro`,
  `/accessibility` and `/features` too. The accessibility lead's after review found nothing
  critical or serious; its wording and list fixes are applied (design doc, Progress). Site files are prepared in
  `att-website-prep/markets/` (DEPLOY.md); the nav's Markets and Macro data rows and the site
  name are in the live database, set at release by `db/update_nav_and_name.php` (never run yet:
  it prints first and writes only with `--apply`).

- **Markets site review fixes** (2026-12-27): the light theme's keyboard focus ring was the
  gold accent, 2.12:1 to 2.44:1 on the pale page grounds, so the global `:focus-visible` outline is
  `--brand-primary` in the light theme (13.08:1 or more on `--bg`, `--surface` and
  `--surface-alt`), with gold kept where the background is navy (the header and footer, 6.18:1).
  Form fields in the site's forms show a 2 px focus ring in the same colours; the old 25% gold
  shadow was under 3:1. The "On this page" entries on the home page and the big picture page now
  say their section's full heading ("A free account, in your browser", "The big picture in three
  sentences", "Interbank and overnight lending"); when signed in, that home entry becomes "Your
  account" with the section's heading. The home stat band and the `/markets` market
  cards no longer widen the page at 400% text, and the `/markets` cards span the full container
  (they had been capped at 46rem, leaving the right third empty on wide screens) with
  `role="list"`. The morning email page's home link says "Back to Accessible Trade Terminal"
  (it said "Accessible Trader"); a new assertion in `MarketsAccountEndpointTests` fails with the
  old text. Prototype files are untracked; `DEPLOY.md` now lists the earlier `style.css` rules
  the review changed (focus rings, form focus, stat band) so going live carries them.

  Claude's check of the review before merging it: a new measure, `check-focus-rings.mjs` beside
  the prototype, focuses everything on eight pages in both themes and compares each ring with the
  colour really behind it. It found one regression the review brought in: the skip link is navy
  and shows over the navy header, so its new navy ring was 1:1 on every light page. The skip link
  now has the gold ring (6.18:1). Every ring is now 6.18:1 or more in the light theme and 8.43:1
  or more in the dark. The check is shown to fail: 8 failures without the skip link rule, 133
  with the old gold ring. In forced colours a focused email field had no outline at all; it now
  has a 2 px one. Not fixed: the home page still scrolls sideways at 320 px with 200% text.

- **Fed 2027 meetings corrected** (2026-12-27, found while collecting central bank dates for the
  markets pages). The seed's Fed dates were read on 2026-07-31; the Fed's calendar (updated
  2026-12-09) has since replaced the 7-8 December 2027 meeting with 16-17 November. The input in
  `strategy-lab-data/events-seed-input/events_fomc.json` was corrected (backup kept beside it), the
  seed regenerated (only that date and the Fed source's fetch date changed) and
  `MarketEventSeedTests.The2027FedDecisionsAreTheOnesTheFedPublished` pins all eight 2027 decision
  days; with 8 December put back it fails, with the existing first-and-last-dates test. The 2026 dates
  match the Fed's page. Caveat: the Fed says each date is tentative until the meeting before it.

- **Markets on the website: the plan** (2026-12-27, Cody: "write all of this down ... then begin
  building this as we just described"). `docs/MARKETS_SITE_DESIGN.md` records what is public (anything
  you can read) and what needs an account (anything that does something for you), what is shown
  nowhere (consensus forecasts, licensed indexes and PMIs, signals), the big picture page, the five
  market pages, the calendar, the home page's "Today in the markets", the custom morning email, how it
  is built (Core readers, a hosted WebHost refresh, thin site pages) and the order of work.
  The same day: each source's reuse terms were read on its own site (verdicts in the design doc;
  the Chicago Fed, Swiss National Bank and Bank of Japan allow non-commercial use only, so they wait
  for permission), the accessibility lead's decisions were recorded before any markup, and the Core
  wording was built (`AccessibleTrader.Core/Services/MarketsBrief/`: numbers said in words with
  "minus" and "percentage points", the big picture's three sentences, and the home page's "What
  changed" in a fixed priority order; 22 tests, five sabotages red). Then the readers and the daily
  fetch: each publisher's own file (New York Fed, ECB, Bank of England, Bank of Canada, Reserve Bank
  of Australia, the BIS policy rates file for Japan, Switzerland and China, the US Treasury and the
  Fed's dollar index) is read into dated series, a blank or "ND" is a missing day and never zero, and
  a publisher that is down keeps yesterday's figures with their own dates. 13 tests on recorded files,
  eight sabotages red. Also "Coming up" (the next US inflation, jobs or Fed date, or another central
  bank's decision day for 2027, read from each bank's own page; a time is printed only where that page
  states it, so the ECB, Bank of England, Bank of Japan and RBA are listed by day) and the saved
  snapshot, which says "Figures last updated <date>" once it is more than two days old. 9 tests, seven
  sabotages red. Then the server side: the hosted WebHost asks every publisher once a day at 22:30 UTC
  (and at start when its saved figures are older), keeps the last figures when every publisher fails
  so the pages go on saying when they were last updated, and serves the words and the big picture's
  tables (central bank rates with the next decision day, overnight rates with a month's change, yield
  curves with their shape since when; no empty cell) at `/terminal/api/markets`. Off unless
  `Markets:Refresh` is set. 12 tests, 14 sabotages red (Debug and Release). Then, after the
  accessibility lead read the first big picture page: table cells no longer repeat their column
  header ("Up 0.27 percentage points", not "... from a month ago"), the People's Bank of China's next
  decision says "Not announced in advance", the yield table says "United States", a dollar table (the
  Fed's broad dollar index, its move over a day and a month; WTI and Brent join it once the EIA key is
  set) and the credit lines for each table, listing only publishers that answered. The "What changed"
  link for the Chicago Fed's measure says "US borrowing conditions", which makes sense alone in a links
  list. 3 more tests, 5 more sabotages red. Caveat: the BIS
  API was down when checked, so its 4 MB bulk file is read instead (about 480 MB unzipped, streamed).
  Then the credits page and the calendar (site files in `att-website-prep`, not live): each publisher
  is listed once, in a fixed order with a fixed id (`MarketsSources.Publishers`), with what we take,
  its newest figure, its own credit wording and its terms page, so `/sources` reads the same every
  visit. The calendar (`MarketsCalendar`, `calendar` in `/terminal/api/markets`) covers this week from
  its Monday and the three after: US inflation, jobs, growth and producer prices, the Fed and the
  other central banks, each cell in words. A past release with no figure in the shipped data says
  "See the Bureau of Labor Statistics" (or the bank), never "Not out yet"; Previous is only the
  release just before, never an older figure. `/terminal/api/markets/calendar.ics` is the same calendar
  for a year ahead as a file a calendar app can follow, with fixed event ids, saved as
  `economic-calendar.ics` when opened in a browser. On the page, each day's table sits in the big
  picture's scroll box, so at 320 px words stay whole and only the box scrolls sideways (checked by
  screenshot); the calendar address stays on the page when the figures are not available, since it
  does not depend on them. 14 more tests, 18 more sabotages red (Debug and Release: 3 for the
  credits page, 15 for the calendar and its file); one test caught the `.ics` route mapped on the
  local head too, before it was committed.
  Then a fix: a publisher whose request failed kept its earlier figures but lost their date and its
  credit, so a table could show figures it did not credit. The kept figures now keep both (three
  sabotages red). Then big picture sections 5 and 6 (`MarketsEconomyTables`, `inflation`, `jobs`,
  `growth` and `leading` in `/terminal/api/markets`). Section 5, Inflation, jobs and growth, is three
  tables of Latest, Previous and Next release for the US (Bureau of Labor Statistics: consumer prices
  and core prices on a year before, unemployment, payrolls; growth from the shipped US data) and the
  euro area (Eurostat: inflation, unemployment, growth on the quarter before). Every cell names its
  month or quarter, a month BLS did not collect (October 2025) makes the figures that need it "Not
  available for ..." rather than a figure from another month, and the next US release links to its
  day on the calendar page. Section 6, Leading indicators, is the US curve's 10-year minus 3-month
  gap (normal or inverted, since when) and the Sahm rule (needs 9 of the 12 earlier three-month
  averages; read against 0.50). On the home page a new US inflation or jobs figure joins "What
  changed" on its release day ("US inflation was 2.7% in the year to November, down from 3.0% in
  October."), only once the figure it reports has been fetched. The credits page dates a monthly
  figure "November 2026" and a quarterly one "Third quarter of 2026", and credits the Bureau of
  Economic Analysis only while the growth row shows its figure. 21 tests, 34 sabotages red
  (Debug and Release); two survived the first Debug run and their tests were weak: the "before its
  figure is fetched" test used October, the one month with no year-on-year figure, so it was empty for
  another reason (it now has a full series, a control that November is news, and the case of a newer
  month already in), and the ranking test compared the priority with itself. **Caveat: the three Eurostat queries have never been answered with figures
  here**; the tests read hand-made answers in the shape of a real one (the BLS unemployment answer is
  a real recording), and the first live fetch is the check.
  Then a fix found by rendering the sample: the US growth row said "Not available" and the calendar
  left out growth and producer prices, because both kept only the shipped data's High-importance
  releases and GDP and PPI are Medium there. Both now take every release they name; "Coming up" on
  the home page still keeps to the major ones, as planned. Every earlier test built its own events,
  so a new one reads the shipped data (red before the fix; 2 sabotages red, Debug and Release).
  Then the five market pages and the `/markets` hub (site files in `att-website-prep`, not live).
  `MarketsMarketPages` (`markets` in `/terminal/api/markets`) gives each page its changing words:
  whether US stock markets are open now or when they next open, skipping weekends and holidays, in
  US Eastern and UTC, worked out per request from the clock; regular hours, with the UTC times after
  a US clock change named from its first trading day; the next six days US stock markets are closed,
  with the exchange's names and "(observed)" for a holiday kept on another day (a Saturday New Year's
  Day closes no day); whether the currency market is open or when it opens again; for bonds the US
  Treasury yields, their move in percentage points and the curve's shape, and the euro area's
  10-year; for forex the ECB's euro reference rates for the dollar, pound, yen and Swiss franc (a new
  `ecb-exr` request to the ECB) and the Fed's broad dollar index; the next two "Coming up" items; and
  credits for only the publishers whose sentences are shown. The pages share one outline (What it
  is, Today in words, Hours and holidays, What moves it, Trading it in Accessible Trade Terminal,
  Words to know), as the accessibility lead decided before any markup. Early closes are not listed:
  no rule has been checked against the exchange's own list, so the page says they exist and links
  the New York Stock Exchange's calendar. 8 tests, 10 sabotages red (Debug and Release).
  **Caveat: the `ecb-exr` reader is tested on a hand-made file only**; its first live answer is the
  check.
  The accessibility lead's after review found no must items; its fixes (plainer venue notes, the
  indices hours scoped to US indices, titles that say what each page holds) are in the design doc.
  It also found the site's gold kickers ("MARKETS" above a heading) at 2.9:1, under the 4.5:1
  small text needs: the light theme's gold is now `#80611d` (5.0:1), which changes every page's
  kicker when the site files are deployed.
  Then **oil**: WTI (Cushing) and Brent spot prices from the US Energy Information Administration's
  API version 2 (`eia-oil`, `MacroReaders.Eia`), asked for only when the server has
  `Markets:EiaKey` (environment `Markets__EiaKey`), so without the key nothing changes. They join the
  dollar table in words ("71.40 dollars a barrel", up or down over a day and a month), "What changed"
  says a move of 5% or more in a day, and the EIA is credited only while its prices are shown. The
  key travels in the request's address, so every error text is passed through
  `MarketsSources.HideKeys` (`api_key=(hidden)`) before it is saved or logged, including the
  refresh's catch-all, and the start-up log says only whether oil is on. On the site, section 7 is
  headed "The dollar and oil" (contents list, heading, caption and credits) only while an oil row is
  there, with a paragraph on the two benchmarks (accessibility lead before review: no must items;
  its plainer wording is used, with the EIA named in full). 6 tests, 10 sabotages red.
  **Caveat: the EIA reader is tested on a hand-made answer in the documented shape**; no request
  has gone to the EIA yet (one publisher request a day; the first live check is 2026-12-28), and the
  EIA's reuse terms are to be re-read then.
  Then the **account pieces** (stage 6). Each account has one saved value, `MarketsPreferences` (a
  new nullable column on the user, hand-written migration `20261227000000_MarketsPreferences`): the
  markets it follows and its morning email choices (`MarketsPreferences`, `MarketsEmailChoices`,
  `MarketsTimeZones` in Core). Reading it never fails: unknown markets are dropped, an hour outside
  0 to 23 becomes 7 a.m., and a time zone not on the list of 35 becomes New York. **The email is off
  until the person turns it on.** `MarketsToday` builds "Today for you" from the day's brief and
  those choices, in the account's own time zone (03:00 UTC on a Tuesday is still Monday in New York):
  What changed, one list per followed market, today's and tomorrow's releases (the whole week on a
  Monday when "the week ahead" is on), and the big picture, each section there only when its choice
  is on. The chart server answers `/terminal/account/markets` (signed in, follows, email on) and
  `/terminal/account/today` for the PHP site, which passes on only the visitor's own sign-in cookie; the
  email address never leaves. `POST /terminal/account/markets/follow` (the market pages' button) needs
  this site's Origin, saves the follow, and sends the browser back to the market page's notice; signed
  out, it goes to sign in and then back to the page. The new **Your morning email** page
  (`/terminal/account/email`, linked from Your account) is a plain form in labelled groups with an
  explicit Save; a bad value lists every problem at the top, each a link to its field, and saves
  nothing. Its markets are the same list the Follow buttons write. On the site, each market page ends
  with **Follow this market** (a real button, or links to sign in or create an account; a notice after
  the button shows only when the saved state agrees with it, and takes focus), and `/today` shows
  "Today for you" (not indexed by search engines). 32 tests, including one that the email page and
  the Follow button share one list, and one that the migrations describe the whole model. After the
  accessibility lead's review: the focused problem box is named by its heading, each radio button in
  a group with a problem carries the problem too, the links at the top are a list in a navigation
  landmark, and three sentences are plainer. 26 of 27 sabotages red in Release. The 27th lets an
  empty Origin past the length check and is equivalent: an empty Origin never equals this site's, and
  removing the whole check is red. A list in place of a set when following was equivalent too (the
  saved list removes repeats) and was dropped.
  Then the home page's **Markets at a glance** (`MarketsGlance`, `atAGlance` in `/terminal/api/markets`;
  Cody approved the look 2026-12-27): six cards, the US policy rate, the 10-year yield, inflation,
  unemployment, oil (Brent) and the dollar, each read as one line: its name (a link to its table on
  the big picture page), the figure, the change over the year in words ("down from 3.2% in November
  2025"; "up from the 3.50% to 3.75% range on 24 December 2025", never "up from 3.50% to 3.75%",
  which is heard as a move), and the date. A change too small to show says "unchanged". A month that
  was never published is left out, never filled from its neighbour. The decorative sparkline beside
  it is spaced by date and breaks across a gap, draws the policy rate as steps on the days it
  changed, and stands for at least a measure's smallest meaningful move (`MinSpan`), so a small move
  looks small. The home page now leads with what the site is for (accessible economic and financial
  analysis), then Today in the markets and the cards, then a shorter Why it exists (the story and
  the note for teachers fold away under their headings), then the terminal with its audio tour. The
  six feature blocks are no longer regions (too many landmarks), and every "On this page" link says
  its section's heading. 15 tests, 32 sabotages red in Debug and Release.
  Then the big picture's three **charts** (`MarketsCharts`, `charts` in `/terminal/api/markets`): oil
  (WTI then Brent), the gap between the 10-year and 2-year yields (the US and the euro area, on days
  both yields were published, said in steps: "pays 0.35 percentage points more than the 2-year",
  "it ranged from 0.10 less to 0.35 more", "no gap" at an end that rounds to zero) and central bank
  rates (bars, highest first, the Fed as its range, a bank with no figure named). Each line keeps one
  point a week over a year, but its caption's lowest and highest come from every day of the year. The
  picture is hidden from screen readers; the caption says it, a folded **Weekly figures** table
  under each line chart holds every point drawn, and a **Listen** button (only when pressed) plays
  each line as pitch after its short status has been spoken, then says "Finished." The cards' weekly
  points now come from the same code. On the prototype, the big picture tables' hidden "on the
  calendar" words had widened the whole page at 320 px; each table's scroll box now holds them.
  13 tests; 28 sabotages red in Debug and Release.
  **Market icons and accents** (prototype site): each market has a line drawing of its own (rising
  bars, a coin, two arrows swapping, a certificate with a seal, a basket), hidden from screen readers
  since its name is always beside it, and an accent colour used only for lines and borders. They mark
  each market page's name, the five cards on `/markets` and each followed market on Today for you; in
  Windows High Contrast they take the system's text colour. A check (`check-icons.php` beside the
  prototype) keeps every icon hidden, unfocusable, out of the headings and on every page; 9 sabotages
  red.
  **Calendar page, data first** (prototype site): the weeks now come straight after the page's
  contents list and "What these releases mean" after them (each row already names its release in
  full), with how to read the tables and a link to the meanings in the page head. Every day's columns
  line up down the page (fixed widths), and a long word breaks inside its cell rather than spilling
  into the next. An empty week says "None of the releases this page covers fall in this week" (it
  said "No scheduled releases", untrue for weeks with other releases, such as jobless claims).
  `check-calendar-cells.mjs` beside the prototype measures both at 320 to 1280 px and 100 to 400% text;
  each measure was shown to fail with its rule taken out.
  **Not built yet**: the email itself (stage 7, needs the Brevo key), the "major releases only"
  choice, the big picture's choice of countries, watchlist, paper account, filings and research
  sections, and the sign-up question.

- **Account pages: links and focus rings readable in the light theme** (2026-12-27, a live defect on
  the website since the account pages were added; found by the accessibility lead, confirmed by
  calculation). Sign in, Register, Your account, Security and the rest used the gold `#b48a30` for
  links and focus rings, 3.17:1 on the white card, under the 4.5:1 text needs and near the 3:1 a ring
  needs. They now use the main site's navy (`#0f2744`, 15.1:1) in the light theme and stay gold in
  the dark one; gold is kept for the note borders. `AuthCssContrastTests` works out every link and
  ring colour in `auth.css` against the card and the page in both themes (4 sabotages red).

- **Pine Script on the website, with limits that are the same for everyone** (2026-12-27, Cody
  accepted the server-limits proposal; not deployed, not heard). Five commits on branch `pine-web`.
  (1) **Processor time, not the clock.** The run limits (5 s history, 100 ms update) count the
  processor time of the thread running the script, so a busy server no longer stops a script a quiet
  one finishes. One bar past 500 ms of processor time stops with "one bar took more than 500
  milliseconds, probably a loop". A wall-clock backstop (four times the limit plus a second) still
  stops a run starved of a core, saying the computer was too busy and to press Recalculate.
  (2) **TradingView's 40 requests and 64 plot counts.** The 41st different `request.*` call (the same
  arguments again are the same request; currency rates count) and the 65th plot count (candles and
  bars 4, other plots 1, a colour that changes from bar to bar 1 more; hline and drawings nothing)
  stop the script with clear words. (3) **Memory and sizes.** Each script may keep up to 128 MB
  (`PineRunOptions.MaxMemoryBytes`, our choice: TradingView publishes no figure), counted by
  `PineMemory` over frames, series history, arrays, maps, matrices, text, drawings, the live-update
  undo list and request runners, after each bar and inside loops on a live update. Text is capped at
  1,000,000 characters, maps at 50,000 pairs, polylines at 10,000 points, and a matrix or Kronecker
  product too big to keep is refused before it is built. These three apply on the desktop too.
  (4) **Fair turns and per-account limits on the website.** `PineRunPool` gives 6 history runs at once
  to the whole site, one per visitor, round in turn, and holds each script to 20 history runs a minute
  (adding or changing a script counts too, since each is checked on made-up bars; the Check button only
  compiles and is not counted); live updates never wait. The visitor hears "Waiting for the server: 2 scripts
  ahead of yours." or "RSI is slowed for 30 seconds because it ran too often. No action needed."
  `PineAccountLimits`: 50 saved scripts and libraries per account, 200 KB each, 5 Pine scripts on a
  visitor's charts at once, each refusal spoken. `Pine:Enabled` false pauses every visitor's scripts at
  once (they draw nothing and say so once a minute); `PineMemoryWatch` pauses them while the process is
  over `Pine:PauseAboveMb` (8192) and starts them again under 85% of it. All are read from
  `Hosted:LiveSettingsFile`, reloaded when it changes (pool size and rate on the next run; the account
  limits for pages opened after the change). A guest's scripts are written to their own guest folder
  and kept for the visit with the rest of their setup, so a reload brings them back, and they hear so
  once: "You are not signed in, so this script is kept only for this visit, with the rest of your guest
  setup. To keep it, press F12 and sign in from Settings." (At first they lived in the page alone, and a
  reload brought back a chart naming a script that was gone, drawing nothing; found by hand.) A page
  that comes back while Pine is paused, with a script on its chart, ends "Resumed your last session"
  with "Pine scripts are paused on the website for now. They start again by themselves." (one
  announcement, shortened on the accessibility lead's advice; two would lose the first): the script's own sentence came before the page could speak, and the website keeps
  only the last of those (found by hand). The desktop has none of (4). (5) **The window on the website.** The
  custom indicators window and its toolbar button are on the website, Pine only, titled and spoken
  "Pine Script indicators" with no tabs; a guest reads above the list that saved scripts are kept only
  for this visit. The window is named so where it is spoken too ("Not while Pine Script indicators is
  open"), and its Close button is `pine-close` whatever tab was asked for.
  On the website, Strategies, API Keys and the AI analyst (keys and Go bar) say "The Strategies window
  is not on the website. Use the desktop app for it." instead of doing nothing. Website scripts run only
  while the chart is open. (6) **A long pasted script no longer drops the connection, on the desktop
  too** (both are the same server). A paste reaches the server as one message carrying the text twice,
  and SignalR's 32 KB default dropped the connection on a 16 KB script; the hub now takes 1 MB
  (`PastedScriptFitsTests`; pastes of 16, 40, 199 and 250 KB stayed connected on a local hosted
  server). New guards: `PineRunPoolTests`, `PineRunTurnsTests`, `PineAccountLimitsTests`,
  `PineMemoryWatchTests`, `PineOnTheWebsiteTests`, `DesktopOnlyWindowsOnTheWebsiteTests`, plus the
  limit tests in the Pine suite. Sabotage: (1) and (2) 20 of 20, (3) 46 of 46, red in Debug and Release;
  (4) and (5) see TODO. The full Release run found three guards the website dialog broke and one leak: `SERVER_SETUP.md` now lists the eight new settings; the dialog scan reads a `ModalName` made only of literal names (4 sabotages red in Debug and Release); the toolbar label is written out so the toolbar scan can read it (red in both); and `PastedScriptFitsTests` puts back the shared plugin bridges it changed, which had failed about 180 later provider tests. Accessibility lead review done; its points are fixed. Load test on a local hosted
  server: 10 visitors added 65 MB (88 MB after settling), about 9 MB each, so memory does not limit the
  visitor cap (`Accounts:MaxGuests` stays 40). Caveats: the rate is per script and visitor, so a
  visitor with five scripts can start up to 100 runs a minute; restoring a saved workspace is not held to
  the running limit; 8 GB for the watchdog is a guess for a 23 GB server; the VPS needs a swap file
  (DEPLOY step 3b).

- **Four small items Cody approved for 2.20** (2026-12-27; not deployed, not heard). One commit
  on branch `small-220`. (1) **Drawdown under TradingView's rules.** A Pine backtest run under
  TradingView's fill rules now shows and says TradingView's own max drawdown: the Results line reads
  "Max drawdown, as TradingView measures it: 5.00 percent, or 50.00 in money" (percent, then the money amount) and the
  spoken summary ends "maximum drawdown 5.0 percent, as TradingView measures it." The figure is
  `strategy.max_drawdown_percent` from the simulated broker, which marks the account at every point
  of each bar's path, so a dip inside a bar counts. Runs under the terminal's rules (and every
  Builder and C# backtest) keep the terminal's measure, marked at each bar's close, and say
  "including open trades" as before. One drawdown number per run. `PineBacktestReport` gained
  `MaxDrawdownAmount` (NaN under terminal rules). (2) **Sized from notional equity.** A Builder
  backtest whose risk-percent entries were sized from the strategy's notional equity (not the
  backtest's starting capital) says so under its Results: "Trades were sized from the strategy's own account size, 10,000, not from Starting Capital."
  (`BacktestSizing`, set by the coordinator from the instance the backtest ran, so the SDK's released
  `BacktestResult` is unchanged). Entries sized by fixed quantity, cash risk, or percent of equity
  (which use the run's own equity) give no line. Caveat: a strategy run as a spec, not an outline,
  still sizes from a connected account's balance once one has reported it (old behaviour, unchanged);
  the line follows what it did. (3) **First visit opens BTC/USD.** `FirstVisitDefaults.Symbol` is
  "BTC/USD", Bitstamp's busy book (its BTC/USDT book trades about 1 BTC a day, and the provider
  already sent a "BTCUSDT" chart to the USD book), so the greeting is "Opened BTC USD on Bitstamp,
  daily chart. Press Alt+G for the Go bar to open another." and the tab reads "BTCUSD 1d". A venue
  listing only BTCUSDT is not a stand-in. (4) **The status line wraps.** A long sentence (the
  first-visit greeting ended "Press F12 for Settings to" at 1280 wide) now wraps; the strip grows in
  the page's flow, taking room from the chart rather than covering it. Checked in Chromium: at
  1280x800 the guest greeting takes two lines (strip 44 px), at 390x844 five lines (99 px), no
  sideways scroll. New guards: `PineStrategyDrawdownTests`, `BacktestSizingTests`,
  `StatusBarWrapsTests`, a Builder Results test in `StrategiesPineTabTests`; the first-visit tests
  now offer BTCUSDT first so a loose match would take it. Sabotaged in Debug and Release (see TODO).
  Accessibility lead review: not yet run.

- **Demo mode removed; a first visit opens Bitcoin** (2026-12-26, Cody's decision; not deployed, not
  heard). Two commits. (A) `--demo`, `Demo:Enabled`, `HostMode.Demo`, `IsDemo`, the `/app/` path base,
  the demo content-security policy, the demo allow-lists and every demo branch are gone; `DemoPolicy`
  stays (Full and Hosted rules live there), and the hosted refusal names the provider: "Coinbase is
  not on the website. Use the desktop app for it." The switches are ignored, so an old service unit still starts (guard test
  `RetiredDemoSwitchIntegrationTests`). The demo tests are removed or moved to `HostedPolicyTests`;
  the `WebApplicationFactory` users take `WebHostEntryPoint`. (B) A first visit (no saved session) opens
  Crypto / Bitstamp / BTC/USDT / 1d (BTC/USD since 2026-12-27, see the entry above), loaded, in every mode: `FirstVisitDefaults` is the one place, and
  `AppStartupService` step 10b calls `OpenFirstVisitChartAsync` only when nothing was resumed. If the
  venue is missing or lists no BTCUSDT, the Welcome screen stays and nothing is loaded. A chart opened
  this way is said ("Opened BTC USD on Bitstamp, daily chart. Press Alt+G for the Go bar to open
  another."), and a first visit that cannot open it says "No chart is open. Press Alt+G for the Go
  bar to open one." (accessibility lead review; the guest notice now says "kept until you close the
  browser"). Caveats: a user
  who switched session resume off gets the Welcome screen, not the chart; Bitstamp always sits in the
  Crypto list, so in practice only the symbol check can fail; BitstampProvider maps USDT to the USD
  book (unchanged, asked of Cody). Tests that asserted the old defaults (TabKeepsItsMarketTests,
  ToolbarFollowsTheChartTests) got a one-line change each. Sabotaged: no startup open, wrong default
  timeframe, no symbol check, both already-open guards (each red); the first already-open guard and the
  `!resumed` check are redundant with the later one, so alone they go unseen. Second round, Debug and
  Release, 9 of 9 red: resume ignored, separators kept in the symbol match, load result dropped,
  framing allowed, path base kept, unnamed refusal, silent open, silent no-chart, timeframe unchecked
  (that one first survived; new test: a venue with no daily timeframe opens nothing, not some other
  timeframe).

- **First visit: one greeting, focus on the chart; the website names desktop-only venues**
  (2026-12-26, accessibility lead review round 2; not deployed, not heard). A first visit was a burst
  of three polite utterances queued before the page existed ("Opened BTC USDT...", the guest
  notice, then "BTCUSDT on Bitstamp, 1d. Ready."). Now `AppStartupService` composes ONE greeting
  (the chart sentence, then the guest notice for a guest's first arrival) and `MainLayout` says it
  after the first render, once startup has finished; the first-visit load runs inside
  `FirstVisitDefaults.QuietLoad()`, so the coordinator skips its Ready for that load only (an
  `AsyncLocal`; `WorkspaceState` is SDK surface and stays unchanged). Before the greeting, focus moves
  to the chart (`focusElementIfIdle`), only when nothing else has focus. On the website, the Go bar
  says "Coinbase is not on the website. Use the desktop app for it." for `PROV coin`,
  `PROV interactive`, `coinbase btc` and the like, where it said "No provider called ..." or
  "Nothing matches ..."; an offered provider still wins, and a free-text word needs 3 letters. The
  guest footer and the spoken notice share one clause built from `Accounts:GuestIdleHours`
  ("kept until you close the browser, or after 2 hours with no tab open"). Live check
  (Chromium, local hosted server): one utterance about 1.3 s after load, focus on
  `#chart-interact-zone`, a control the user is on keeps focus. A resumed session (a reload, or
  the desktop app's next start) now also puts focus on the chart, with no words of its own: it
  still says "Resumed your last session..." and "...Ready." as before, where focus used to stay on
  the page and the arrows did nothing until the user tabbed (lead round 2). Found on the way: the first render comes before startup
  finishes, so a greeting read at first render was always empty; it now waits for the startup task.
  Sabotaged in Debug and Release, 18 of 18 red each (quiet Ready, quiet load, separate notice,
  first part only, focus always, greeting kept, desktop too, no lookup, offered ignored, free text
  off, no 3-letter rule, one market only, allowed kept, literal footer, fixed hours, "1 hours",
  resume ignored, resume with nothing to say dropped). Caveat: not heard on a real screen reader; NVDA and
  Orca switch to focus mode on the chart (role application).

- **Website: one copy of each chart for every visitor, kept warm** (2026-12-26, Cody's idea the same
  day; not deployed, not measured under load). On the hosted head only, `SharedBarCache`
  (a singleton handed to every visitor's `DataService`) keeps the bars each chart request
  returned, keyed by provider, market, symbol, timeframe, bar count and window. A second visitor
  asking for the same chart gets a copy without a provider call; visitors asking at the same
  moment share one fetch (it runs on its own 2-minute timeout, so the first visitor leaving does
  not cancel it for the others). A live chart's copy lasts a quarter of a bar, 5 to 30 seconds
  for a streaming venue (the stream fills the rest) and 30 seconds to 5 minutes for a
  history-only provider; a window that ended more than a bar ago lasts an hour. Empty answers and
  failures are not kept; My Data is never shared; 400 charts at most, least recently asked go
  first. Twelve Data, whose key is the server's, is held to one budget for the whole server,
  `HostedData:TwelveDataPerMinute` (default 8, the basic plan), instead of 8 a minute per visitor.
  `HostedBarWarmer` refetches, every 10 seconds, the live charts visitors opened in the last 30
  minutes that are about to run out, most asked first, at most 2 Twelve Data fetches a minute; its
  own refreshes do not count as visitors asking, so a chart nobody watches stops being warmed. Every
  10 minutes the log says how many were kept, served from a copy, joined and fetched. The local
  app and the desktop are unchanged. Caveats: Twelve Data symbol search and symbol lists still
  use each visitor's own limit (lists are cached a day on disk); the daily 800-request cap is not
  tracked; after a restart the first visitor to each chart waits as before; memory per visitor,
  the other limit on how many guests the server holds, is not measured. Tests: 24 in
  `SharedBarCacheTests`, 2 in `SharedBarCacheRegistrationTests`; 18 sabotages red in Debug and
  Release (2 first survived and showed weak tests: the warmer-ask test never reached the lead
  time, and the warming test's window had closed; both fixed). Gated tests time out after 10
  seconds, so a broken join fails instead of hanging the run.

- **Website: one chart at `/terminal/` for everyone, guests without signing in** (2026-12-26, Cody's
  decision the same day; not deployed, not heard). The hosted head (`--accounts`) now serves
  visitors who are not signed in when `Accounts:Guests=true` (default false, so a self-hosted server
  that turned accounts on stays private after an upgrade). A guest is keyed by a browser-session
  cookie `att.guest` (128 random bits as 32 lowercase hex; anything else is refused and a new id
  made) and writes under `{DataRoot}/guests/{id}`, outside `users/`, so the leaderboard and the
  account tools never see it. `GuestGateMiddleware` hands out the cookie on page GETs only and sends a
  NEW guest to `account/login?full=1` once `Accounts:MaxGuests` (default 40) guests have a tab
  open; a guest already in, a signed-in user and the account pages always pass. `GuestDataSweeper`
  (start, then every 15 minutes) clears a folder with no tab open whose last write or last tab close
  is older than `Accounts:GuestIdleHours` (default 2), and evicts that guest's paper account and
  sizing cache. Guests get no email, Telegram or webhook delivery (Settings says why and links Sign
  in) and no My Data import. The guest notice "Guest session. Your setup is kept until you close the browser. Press
  F12 for Settings to sign in." is said once per guest, not on reloads. F12 > General has an Account group (Sign in
  and Create a free account for a guest; Your account and Sign out signed in), and the footer
  carries the same links. The sign-in page says when the guest chart is full and offers the chart
  as a guest; Create account names the guest option. The hosted default path stays `/terminal` (it was `/chart` from
  2026-12-26 to 12-28, never released), and emailed links stay on `https://accessibletrader.com/terminal`. The website,
  nginx redirects (`/chart/` and `/app/` to `/terminal/`), readiness check and FAQ changes are
  prepared outside the repo for the release. Manual, SERVER_SETUP and WHATSNEW updated; the
  manual's wrong lines fixed: hosted users cannot add a Finnhub key (no API Keys dialog there), the
  demo's order-log sentence and "Not in the public demo" refusal are gone. Caveats: load with many
  guests was not tried; the shared Twelve Data key's quota is shared with guests; a guest's setup
  is not carried into an account on sign-in; the `--demo` head remains in the binary.

- **Links in dialogs are readable on dark themes; links show a focus ring** (2026-12-26, accessibility
  lead review of the guest work; not heard). Links inside a dialog had no rule and took the browser's
  dark blue, about 2:1 on a dark panel: the Account group, Alert delivery's and My Data's Sign in,
  release notes, and the About tab's licence and GitHub links (those two carried an inline `#0078d4`,
  about 3.5:1). `.modal-content a` now takes `--text-on-surface`, underlined, in both stylesheets,
  and `a:focus-visible` gets the same outline as buttons. `DialogContrastScanTests` pins both and
  refuses a literal colour on any component link. On the sign-in page, "The guest chart is full" now
  takes the opening focus (a screen reader starts on it, not on Email), only on the GET, so a failed
  sign-in still opens on its error; Create a free account appears once.
- **A red scan on local main fixed: `aria-invalid` and `aria-required` may be "true" or left out**
  (2026-12-26). The Strategies outline editor (7abc6cfb) binds both as `"true" : null`, which is
  right (a missing attribute means false), but `ModalContractScanTests` only accepted a "true"/"false"
  pair and had been red on local main since; the earlier runs used filters that skipped it. The scan
  now accepts `"true" : null` only where absence means false (invalid, required, disabled, hidden,
  busy, modal, readonly, multiselectable), never for selected, expanded, pressed or checked. Proven:
  a bare bool, `"true" : null` on an `aria-expanded`, and `"false" : null` each go red (Debug and
  Release). A full run (16643 test cases) also showed two load flakes that pass alone 3 of 3:
  `TradingDashboardMoneyTests.AStaleStopLossIsNamed` (bUnit: handler gone after a re-render) and
  `SerialDotPadTests.Driver_TranslatesThePanKeys` (17 s timeout).

- **Pine Script: a strategy that stops part way no longer leaves its trade running** (2026-12-26, not
  heard). When a script stopped on an error, its step limit or the time limit, a trade it had open ran
  on to the end of the data and counted in the results, and an order it had left waiting could still
  fill (demonstrated: an entry on bar 3 and `runtime.error` on bar 8 gave a short closed at "End of
  data" for -22.50). Now its waiting orders are cancelled and its position closed, as
  `strategy.cancel_all` and `strategy.close_all` would on that bar: at the next bar's open, or that
  bar's close with `process_orders_on_close`; the exit reason is "Script stopped". The spoken sentence
  begins "Backtest stopped early on bar 8." instead of "Backtest complete.", and the note leads with the
  bar: "The script stopped on bar 8: boom. Its open position was closed at the next bar's open." A time
  limit now says "one bar took more than 5 seconds", not "The update took", which is live-chart wording.
  Wording from the accessibility lead's review. 5 new tests (7 with the time-limit pair); 11 sabotages red in Debug and Release. Wide
  Pine and strategy run: 2,907 passed. Caveats: TradingView shows no results at all for a script that
  stops, so these partial results have nothing to compare with; bar numbers are the script's
  `bar_index`, counted from 0; the Strategy Lab `pine-strategy` command gets the same notes but prints
  its own summary.

- **Pine Script: a strategy backtest no longer stops part way when the computer is busy**
  (2026-12-26, not heard). A strategy runs each bar as a closing bar, and the runtime timed that bar
  with the live chart's update limit, 100 milliseconds. A pause of the machine on one bar (a garbage
  collection, another busy program) stopped the backtest there with "The update took more than 100
  milliseconds", so the trades depended on the load: the Bitstamp regression case gave 1228 and 394
  trades instead of 1264 in two wide test runs. Each backtest bar now gets the history limit (5 seconds);
  a loop is still stopped by the step limit, which counts steps, not time. Applies to the Strategies
  window, the Strategy Lab `pine-strategy` command and any `PineStrategy`. Two tests, 3 sabotages red in
  Debug and Release. Tests: runtime tests no longer use the live time limits unless they test them
  (`PineRuntimeTestSupport.Untimed`, also in the fast-path comparison, which failed on PINE3008 under
  load); the runtime and binder timing tests run in a collection of their own, after the parallel ones
  (the 20,000-bar history took 1.5 to 2 seconds beside the rest of the suite, 166 ms alone; the 2,000-line
  parse took 1,244 ms against 500); and five bUnit flakes fixed in the tests, not the app: the Strategies
  outline, round-3, Pine input list and Pine library list tests find and act in one dispatcher turn
  (`On`; Discard, Reset all inputs and Delete failed once each on a stale handler id; the round-3
  export-box failure is likely the same, unproven), and the Go bar PINE test waits for the window's
  opening focus, which under load landed after its tab change. Its waits are on the wall clock
  (`WaitForFocus`), not on renders: no render follows a focus call, so a render-driven wait timed out in
  about half of the Blazor Pine runs (2 sabotages red in Debug and Release). Six wide Pine and strategy
  runs before these test fixes: no time-limit failures; six after them: all 2,902 tests passed each time. Caveat: a strategy stopped by
  the limit still says "The update took more than 5 seconds", though nothing live was updating.

- **Pine Script: `strategy(currency=)` is read and noted, not converted; backtests know the chart's
  symbol** (2026-12-26, not heard). A Pine tab backtest now passes the chart's symbol, so
  `syminfo.ticker`, `syminfo.currency` and `strategy.account_currency` read it (they were `na`), and a
  request naming the chart's own symbol (`request.security("BTCUSDT", "D", close)` on BTCUSDT) runs; it
  used to stop as "another symbol". When the script asks for its results in a currency other than the
  chart's, and the chart's currency is known, the Notes say "The script asks for results in USD. The
  chart is priced in USDT, so results are in USDT. They are not converted." (71 of 79 corpus strategies
  declare `currency.USD`; MEXC pairs are USDT.) Notes are not spoken, so the spoken sentence now ends
  with how many notes there are ("1 note."), not counting the live-orders note every run carries.
  Wording and the count from the accessibility lead's review. Caveats: no conversion, so
  `strategy.account_currency` gives the chart's currency where TradingView gives the one asked for; a
  stock symbol has no known currency, so no note; USD and USDT are different currencies; Check and the
  Strategy Lab have no chart symbol and do not note it. Sabotage-proven in Debug and Release (14 rules, 13
  red; the one that stayed green is equivalent: a case-sensitive compare, as both currencies are always
  upper case).
- **Tests: the Pine tab window tests no longer race bUnit's re-render** (2026-12-26). Two tests failed
  once each with `UnknownEventHandlerIdException`: an element found before a pending re-render had lost
  its handler when the event fired. Each find and its event now run in one dispatcher call. The race
  did not recur in 24 runs before or after, so the fix is by construction, not measured.

- **Pine Script: a background tab's other-symbol reads are said when you switch to it**
  (2026-12-26, item 1 part 3's follow-up, not heard). A chart in another tab writes which venue
  answered to the Journal only; its first focused run after you switch to it (the recalculation the
  switch starts, or the next tick) now says them once, as something earlier: "Earlier, Compare read
  ETHUSDT from Binance." Reads found on that same run follow in the present tense, and the two
  venues spoken are shared between the two, the rest counted ("It reads 1 more symbol. The Journal
  names it."). A chart's held reads are said on that chart only. A substituted venue ("asked for
  BTCUSDT on Bybit, but reads it from MEXC") is said on any chart already, so it is not said again.
  Wording from the accessibility lead's review. Caveat: the lead asked that the reads be forgotten
  only once heard; speech gives no word back that it played, so they are forgotten once sent, and a
  switch away before the sentence plays loses it (TODO). Sabotage-proven in Debug and Release.

- **Pine Script: TradingView backtest rules found with seven more probes** (2026-12-26, not heard).
  Probes p6 (stop entries inside the bar, cash per contract, slippage, `close_all`), p7 (orders
  processed on the close, limits given against a position, pyramiding 2 with first in, first out)
  and p8a to p8e (each commission kind with and without slippage, `default_entry_qty`), each
  plotting the statistics on every one of 6,544 bars, agree with TradingView on every closed trade
  (985, 1,266 and 1,309 each) and every plotted value, but one (caveat below). Fixed under the
  TradingView rules (STRATEGY_DESIGN 7.2 items 14, 15, 26, 27, 29, 30 and 32 to 35): an entry's
  reversal is sized when it is given, so a limit given while flat only takes its size off a short
  opened later, and one given while short still adds that short after another entry reversed it;
  a modified entry larger than the position opens the rest (p6, was unverified); a reversal shares
  out only a cash-per-order commission (a per-contract one was being split, 1.8 for 3); under
  first in, first out an exit for a whole entry fills its entry's own quantity from whichever
  trades, and keeps working after other exits closed its trade (p7 trade 346); a resting buy limit
  rounds down to the tick and a sell limit up (was the nearest tick, 27 trades); percent of equity
  sizing moves the close by the slippage against the trader and adds a per-contract commission to
  the price, and `default_entry_qty` too; the account's drawdown and run-up are marked at each
  point of the bar path as the price reaches it, with the trades as they stand then (a short a
  limit closed on the way down still counts at the high it passed first), and at a fill on the
  close; a trade filled on the close has its fill price for its first point, so its drawdown is
  at least its commission (43 trades). Committed as fixtures `10-fills-inside-the-bar` to
  `16-default-entry-qty` (16 scripts now) on Bitstamp's bars, with our own lists, plus 6 unit tests
  (`StrategyTradingViewOrderRulesTests`); all 10 rules sabotage-proven red in Debug and Release.
  On Bitstamp's bars every closed trade of 10 and 12 to 16 equals TradingView's; in 11, trade 87's
  limit is set from a low Bitstamp has 3 lower. Earlier probes unchanged (s1, s2, scripts 01 to
  09). Caveats: once the equity is below zero TradingView's `max_runup_percent` (p7, from
  2025-02-10 08:00) follows no formula tried, and ours keeps the percent it had; not probed: exit
  limits' rounding, resting entries in a reversal sized when given, a flat position with an
  opposite entry waiting. A check that an exit whose own quantity is spent is not armed again was
  dropped: it changed nothing (the exit is sized zero).

- **Pine Script: the strategy statistics, and six more TradingView backtest rules** (2026-12-26, Pine
  phase 12, not heard). The rest of `strategy.*`'s read-only values now run instead of being refused:
  `strategy.max_drawdown_percent` and `max_runup_percent`, `max_contracts_held_all`, `_long` and
  `_short`, `grossprofit_percent`, `grossloss_percent`, `netprofit_percent`, `openprofit_percent`, the
  six `avg_*` values, `account_currency`, `margin_liquidation_price`, `default_entry_qty`,
  `opentrades.capital_held`, `closedtrades.first_index`, and for open and closed trades
  `profit_percent`, `max_runup`, `max_runup_percent`, `max_drawdown` and `max_drawdown_percent`. Two
  TradingView probes written for this (s1: fixed size, percent commission, pyramiding 3; s2: 30% of
  equity, pyramiding 2) plot 35 and 16 of these values; ours equal TradingView's on every one of the
  6,544 bars (within 1e-6), and every closed trade agrees except one label in s2 (below). The rules,
  found by comparing (STRATEGY_DESIGN 7.2, items 24 to 31): the account's drawdown and run-up are
  measured at the end of each bar at the high and the low on the tick, against a peak and a
  trough that move at each fill (the realised equity less any open loss, plus any open gain); a
  trade's run-up and drawdown take whole bars before its exit bar and, on the exit bar, TradingView's
  path up to the exit price, with the entry commission added to the drawdown and taken from the
  run-up (`strategy.max_drawdown` and `max_runup`, which were measured only at each bar's close, now
  follow this in a backtest; without the simulated broker the close-only measure stays); percents are of what the trade cost to open, commission included; `grossloss` counts the
  open trades' entry commissions; the liquidation price rounds away from the position to the tick;
  `default_entry_qty` sizes from the price on the tick.
  The same probes, and p5 (`close_entries_rule`), found six backtest rules that were wrong under the
  TradingView rules, now fixed: `close_entries_rule = "FIFO"` (the default) takes an exit's or a
  close's contracts from the oldest open trades, and `"ANY"` (refused before) from the named entry's
  (p5, both ways: every closed trade agrees; a Pine strategy keeps its rule under the Terminal rules
  too, while C# and outline strategies still close from the named entry); open profit is marked at the close on the tick; percent
  of equity sizing counts a percent commission (30% of 100,000 at 42,335 with 0.05% buys 0.708279,
  not 0.708633) and sizes every order filling at one open from the account as it stood before the
  first of them; an entry given again by id while waiting modifies it, and against a position on the
  other side it only takes its own size off (oldest first), with no reversal; the pyramiding limit is
  checked when the entry is given, so one on a full side is dropped even if another order reverses
  first; a close given for an entry that has not filled yet does nothing, even once it fills (these
  last five under the TradingView rules only). No
  earlier probe changed: every closed trade of scripts 01 to 05 and the risk probes still agrees.
  Caveats: s2's trade 395 is a reversal at one price where TradingView names the closed and opened
  entries the other way round (same prices, quantity and profit); a modified entry larger than the
  position opens the rest on its side (unverified, every probe case was smaller); a cash-per-contract
  commission in percent sizing is unverified; the drawdown and run-up on a bar with an intrabar entry
  or `process_orders_on_close` are not probed; margins other than 0 and 100 are refused by the
  declaration, so the liquidation price and capital held for them are unverified;
  `opentrades.profit_percent` includes the exit commission as TradingView's does, while
  `opentrades.profit` is not compared; `strategy(currency=)` is not handled; `account_currency` comes
  from the chart's symbol and is not compared from the command line (it has no symbol currency);
  `closedtrades.first_index` is always 0, since the terminal keeps every trade; a trade that opens and
  closes at the same open with slippage is not probed. Tests: new `PineStrategyStatisticsTests`
  (18 tests), and four new conformance folders run on Bitstamp's bars
  (`06-statistics` and `07-sizing` with every 50th bar's plotted values, `08-close-entries-any`,
  `09-close-entries-fifo`) in `PineStrategyBitstampRegressionTests`; `pine-strategy --plots` writes
  a strategy's plotted values. 18 sabotages, run in Debug and Release, all fail the tests. Two more survived and turned out to be equivalent, so their code went: a same-open shortcut in the per-trade measure (the path already stops at once there) and a separate mark at the close (it always lies between the high and the low).

- **Pine Script: Check names the other symbols and currencies a script reads** (2026-12-26, item 1
  part 6, not heard). Check's trial run has no venues, so every request reads the chart's own bars, but
  it now notes what each one asked for: another symbol, as written and once each in the order first
  asked (inside a function and in `request.security_lower_tf` too), and each conversion, from the
  symbol's quote currency when it is known from the name (`BINANCE:ETHUSDT` in EUR is USDT to EUR) or
  from the chart's own currency. Not listed: the chart's own symbol (`syminfo.tickerid`, a
  `ticker.new` or `ticker.heikinashi` built from `syminfo`, an empty symbol), timeframe-only requests,
  `currency.NONE` and a currency the symbol already has. `request.currency_rate` in the trial run notes
  the rate and gives `na` instead of stopping, so requests after it are still seen. The pass sentence
  adds the clauses before "Ready to add." ("Compare, version 6 indicator: 1 plot, reads 2 other
  symbols, converts to EUR and GBP, listed under Other symbols and rates. Ready to add."), What it
  draws gets the same two items, and the Check result has a new **Other symbols and rates** section
  (an `h4`, a plain list, then an always-shown note: "When the script runs on a chart, each symbol
  comes from the first connected venue that lists it, and you hear which one. This list comes from a
  trial run, so a symbol chosen by an input you change is found later, when the script runs."). The
  wording, the heading and the order were the accessibility lead's (design review, then a final review
  of the built markup: no must-fix; the heading was renamed from "Other symbols" because a list of
  only a rate would not match it). Caveats: the trial run uses the inputs' defaults, so a symbol from
  an input is listed as its default; a hard-coded symbol that happens to be the chart's own is still
  listed, since Check has no chart; currencies are named from the ticker's letters (`PineRequestState.InfoFor`),
  not from a venue. Tests: new `PineCheckOtherSymbolTests` (5) and
  `Check_names_the_other_symbols_and_conversions_a_script_reads` in `CustomScriptsPineTests` (the
  sentence, the list, the note, What it draws, no live region, and a script reading only its own
  symbol has no section). 15 sabotages (each built, restored with cp and touched), in Debug and Release: 14 red. The
  survivor, dropping the list's clear in CheckAsync, is equivalent: CheckAsync starts by clearing the
  report, as it does for Left out; dropping both clears is red, after the test gained a second Check of
  the same script.

- **Pine Script: converting currencies, `currency=` and `request.currency_rate`** (2026-12-26, item 1
  parts 4 and 5, not heard). `request.security` and `request.security_lower_tf` with a `currency=`
  other than the symbol's own now convert its prices instead of stopping the script: open, high, low
  and close are multiplied by the rate; volume is not. This works for another symbol and for the
  chart's own (`request.security(syminfo.tickerid, "D", close, currency = currency.EUR)`), and inside
  the request `syminfo.currency` is the new currency. `request.currency_rate(from, to)` is new and
  gives the rate on each bar. The rate comes from a pair's daily bars, read like any other symbol
  (Cody's rule: the chart's venue first, then any connected venue that lists it): the terminal asks for
  the pair written from-then-to (`USDTEUR`), then to-then-from with the rate turned over (`EURUSDT`),
  then each as a forex pair (`FX:USDTEUR`, `FX:EURUSDT`). The venue that gave the rate is said like any
  other symbol's ("Compare reads EURUSDT from Kraken."). A bar converts at the close of the last daily
  bar finished before it opens, as TradingView's reference says it uses "the previous daily value";
  the first day has no rate, so `na`. While the pair is being looked for the value is `na` and the
  chart is calculated again when it comes. With no pair anywhere the script stops: "request.security
  asked for BINANCE:ETHUSDT in EUR. No connected venue lists a pair for USDT and EUR to convert with.
  Connect a venue that has one, or leave the currency out."; `request.currency_rate` with
  `ignore_invalid_currency = true` gives `na` instead. A symbol whose own currency is not known says
  so; converting off a chart (a strategy, a backtest) stops with "Converting currencies reads rates from
  the venues, so it works only on a chart." `PineSymbolInfo` is now a record (nothing compared it).
  `PINE_COVERAGE.md` regenerated. **Found and fixed while testing (part 2 defect, shown by a failing
  test first):** live, another symbol's bar that ends with the chart's bar (the chart's timeframe, or
  the last chart bar of a higher one) was taken as finished on its first update, so its value froze
  until the next chart bar; it now forms with the chart's bar and closes when it does. Tests: new
  `PineCurrencyTests` (15: the previous day's rate, volume kept, the same symbol unconverted in the same
  script, each pair spelling and its order, a forex pair, the chart's own symbol and its
  `syminfo.currency`, a lower timeframe, a forming bar changing in place, pending, no pair, unknown own
  currency, off a chart, `currency_rate` values, 1 for the same currency, a zero close, ignore) and
  `A_live_bar_ending_with_the_charts_keeps_changing_until_the_chart_bar_closes` (2 cases) in
  `PineOtherSymbolTests`; two tests that expected "not supported yet" now expect the new sentences.
  26 sabotages (each built, restored with cp and touched), in Debug and Release: 25 red. Two survived
  the first run. One, closing the other symbol's bar only on the next chart bar instead of the run that
  closes the chart's bar, showed the live-bar test checked values but not *when* the bar closed; a
  `gaps_on` plot now fails it (na on the next bar), red in both. The other, dropping the early na while
  the pair is looked for, is equivalent: the feed's bars stay null until the pair is found, so the
  value is na either way. Caveats: (1) not compared with TradingView's numbers: its rates come from other
  sources than the terminal's venues, so values will differ a little; (2) the rate is the pair's last
  close, not an average or the venue's quoted rate; (3) "connected" pairs only, so a stock in EUR needs a
  venue that lists a EUR pair; (4) the daily pair is fetched like any daily request (up to 5,000 bars).

- **Pine Script: you hear which venue answered another symbol** (2026-12-26, item 1 part 3, not
  heard; the accessibility lead reviewed the design and then the wording). The first time a script on a chart reads another
  symbol, the terminal says where it came from, once per chart, symbol and venue for the session:
  "RSI compare reads ETHUSDT and SOLUSDT from Binance, and PEPEUSDT from MEXC, this chart's venue."
  Symbols from one venue are said together, by the venue's own spelling. It is said on the Interface
  channel, as information, without interrupting. Only the focused chart says it (the orchestrator
  now marks that chart's runs, `PineIndicatorProvider.FocusedChartKey`); a background tab writes it
  to the Journal only. One case is said on any chart, first: when the script names a venue
  (`BYBIT:BTCUSDT`) and another one answered, "RSI compare asked for BTCUSDT on Bybit, but reads it
  from MEXC." Speech names two venues at most and then says "It reads 2 more symbols. The Journal
  names them.", adding "Control Alt Shift J opens the Journal." the first time. The Journal always
  has the full text, starting with the chart ("On BTC_USDT 1h, "), as Info, under Pine Script and the
  chart's symbol. A symbol first found on a live tick is said then.
  **Defect found and fixed on the way** (part 2, unreleased): the chart's symbol carries no venue,
  so `BINANCE:BTCUSDT` on a MEXC BTC_USDT chart was taken as the chart's own symbol and read MEXC's
  bars, against the rule that a connected venue the script names answers first. The host now tells
  the runtime which prefixes name another venue (`PineRuntimeOptions.NamesOtherVenue`; a stock or
  forex prefix such as `NASDAQ:` names a market, not a venue), and the runner that works out another
  symbol's expression does not inherit the chart's check (found when it made an existing host test
  go red). Demonstrated red first: the new test plotted the chart's closes, not Binance's.
  Tests: 15 in `PineSymbolReadTests` (said once with its channel and Journal entry, grouped with the
  chart's venue named, a background chart's Journal line, the named-venue fallback said anywhere and
  said first on the focused chart, a named venue or market prefix that is not a fallback, the
  two-venue cap with the Journal's key said once, another chart said again,
  found on a tick, the focused orchestrator's run, and which prefixes on the chart's own ticker make
  another symbol). 21 sabotages, all red in Debug and Release (each built, restored with cp and touched).
  Caveats: there is no readout or key that says it again (the Journal has it); a background tab's
  reads are not said when you switch to it, since they were already written to the Journal; a
  venue name is said as the terminal spells it.

- **Pine Script: `request.security` and `request.security_lower_tf` read another symbol** (2026-12-26,
  item 1 part 2, not heard). A script on a chart that asks for another symbol (`BINANCE:ETHUSDT`,
  `ETHUSDT`, `COINBASE:BTCUSD`) now gets that symbol's bars from the venue the part 1 lookup finds,
  fetched in the background at the requested timeframe (up to 5,000 bars) and matched to the chart's
  bars by time (`PineSymbolFeed`), so a symbol that skips weekends or opens at another hour still
  lines up. A requested bar is finished on the chart bar whose close reaches its end: its
  timeframe's length after it opens, or sooner if the next bar opens sooner (a day shortened by a
  clock change), with months as calendar months. Lookahead, gaps, live forming bars, Heikin Ashi
  (`ticker.heikinashi`), lower timeframes and `syminfo` inside the expression (the requested
  symbol's ticker, currency, base and kind) follow the chart's own-symbol rules. Until the lookup
  and the bars arrive the request gives `na` (an empty array for `security_lower_tf`) and the chart is
  calculated again when they do. A symbol no connected venue lists stops the script with where it
  looked, for example "request.security asked for DOGEUSDT. No connected venue lists DOGEUSDT: looked
  on MEXC (this chart's venue), Binance. Connect a venue that has it, or change the symbol, on bar
  0."; that symbol is looked for again after 5 minutes, and a look that failed (a venue's list did
  not load) after 15 seconds. Strategies, backtests and the Strategy Lab have no venue lookup and
  stop with "request.security asked for X, another symbol. Other symbols are read only on a chart."
  Refused on another symbol as on the chart's own: Renko, Kagi, Line Break and Point and Figure
  bars; for a symbol that does not trade around the clock (a stock), another session or price
  adjustment; and a currency other than the symbol's own (`currency.NONE` and the symbol's own
  currency run). Tests: 22 in `PineOtherSymbolTests`, the matching ones checked against the same script on the
  chart's own symbol (higher timeframe with all four lookahead and gaps pairs, the chart's own
  timeframe, lower timeframes, daily from 6-hour bars, Heikin Ashi with and without lookahead,
  weekdays-only matched by time, the clock-change day, the newest month's calendar end, the live
  forming hour, `syminfo`, pending, not listed, refusals), and 7 in `PineOtherSymbolSourceTests` for the host (lookup then bars with
  two recalculations, `syminfo` from the match, the 5-minute and 15-second re-looks, a look answered
  at once, a script on a
  chart through the indicator provider, and the container wiring the terminal's data service).
  Sabotages, 21 red in Debug and Release: the bar end not capped by the next open, a month of 30 days,
  lookahead and gaps ignored (three), no Heikin Ashi, a pending symbol not named, the reason dropped,
  sessions and currencies not checked, lower bars from the chart's own symbol, both answered-at-once
  fixes, never or always looking again (four), no market kind, no recalculation, the provider and the
  library not wired. Three survived first: a month of 30 days and the look answered at once got
  their own tests, and the third was a line no request could reach (removed).
  **Defect found and fixed on the way** (`PineLowerBarSource`, lower and daily bars for the chart's
  own symbol, unreleased since 2026-12-25): a fetch that the data service answered at once was marked
  as still running after it had ended, so those bars were never fetched again. The terminal's data
  service answers at once when its cache is fresh, so a second chart asking for the same bars
  within the cache's time would have kept the first answer for the session. Demonstrated red first
  (`AFetchAnsweredAtOnceIsStillFetchedAgainABarLater`: 1 fetch, not 2); not seen in the app.
  Caveats: the spoken "reads X from venue" note came in part 3 (above); no currency conversion (part 4) or `request.currency_rate` (part 5) yet; the
  found venue is kept for the session even if it later drops the symbol; one 5,000-bar fetch, so a
  long chart's early bars can be `na`; a stock's session and time zone are not known, so a stock's
  bars are matched in UTC.

- **Pine Script: finding a venue for another symbol** (2026-12-26, item 1 part 1, not yet used by a
  script). `PineSymbolResolver` looks for a symbol a script asks for on a connected venue the TradingView
  prefix names (`COINBASE:BTCUSD`), then the chart's venue, then the other connected venues in the
  terminal's order, and says where it looked when none lists it. Symbols match on their letters and
  digits (`BTCUSDT`, `BTC_USDT`, `BTC/USDT` and `BTC-USDT` are one), with Kraken's `XBT` read as `BTC`;
  USD and USDT stay different. `.P` looks in futures and skips venues without them; a stock exchange
  prefix (`NASDAQ:`) looks in stocks and a forex one (`FX:`, `OANDA:`) in forex, otherwise the chart's
  market. "Connected" is a venue set up to give bars (`DataServiceVenueCatalog`), so Binance, MEXC and the
  other public crypto venues count with no key. 17 tests in `PineSymbolResolverTests`; 12 sabotages red in
  Debug and Release (one survived first, spot over futures, and got its own test). Caveats: an exact
  match only (no `BTCUSD` to `BTCUSDT` guess, no renamed tickers); a stock with no prefix is looked for in
  the chart's market; the venues' 24-hour symbol lists are used as they are.

- **Pine Script: a chart tells a script its currency, and `currency.NONE` runs** (2026-12-26, item 1
  part 0, not heard). `syminfo.currency` and `syminfo.basecurrency` were `na` on every chart; they are
  now the pair's quote and base ("USDT" and "BTC" on BTC_USDT, BTCUSDT or BTC/USDT), from the same split
  the terminal uses for positions (`SymbolAssets.Split`). A symbol whose quote is not recognised (AAPL)
  still has none. `request.security(..., currency = currency.NONE)` stopped the script as a currency
  conversion; `NONE` is TradingView's "no conversion" and now runs as a plain request, and so does a
  request in the chart's own currency now that it is known. Tests: five cases in
  `PineRequestSecurityTests` (NONE, `syminfo.currency`, its lower case, empty, NONE with no known
  currency) and five in the new `PineChartSymbolInfoTests`; the NONE and both host cases failed first.
  Sabotages, red in Debug and Release: NONE read as a currency, no currency filled, the base set to the
  quote. One survived and is equivalent: filling an unrecognised symbol's currency with the split's empty
  quote ("" and `na` both mean no currency to a script's request). Caveats: a stock's currency is not
  known (TradingView says USD for AAPL); `syminfo.tickerid` is still the bare symbol with no venue prefix.

- **Strategies window: a Pine Script tab with saved strategies and a backtest** (2026-12-26, Cody's
  answer that day, item 4; not heard). The tab keeps a list of saved Pine strategies (in
  `pine-scripts.json` beside the imported indicators, `PineStrategyLibrary`), named by the title in each
  script's `strategy()` line; two with the same title read "Breakout" and "Breakout (2)", and one with no
  literal title is "Untitled strategy 1". New, Delete (with a question), Check, Save and Run backtest. A
  strategy is saved as pasted, problems and all, if it parses and declares `strategy(...)`. Moving to
  another strategy, starting a new one, deleting, or closing the window with unsaved text asks first
  (Save and continue, Discard changes, Cancel); closing from another tab moves to the Pine Script tab to
  ask, and the sentence starts "Closing: the Pine Script tab has unsaved changes." Run backtest runs the
  script over the chart's bars as the Strategy Lab's `pine-strategy` command does
  (`PineStrategyBacktest`): the script's `strategy()` line sets the capital, the size and the costs, and
  the fill rules on the tab (the same set the Builder offers) set the fills. Results: trades, percent
  profitable, net profit or loss, profit factor, maximum drawdown including open trades, the bars and the
  tick used, notes, and a Trade Log. The same day, from Cody's item 3, the Builder's results say what
  sets the size (the plan's size, not the starting capital) and label the drawdown "including open
  trades". Also S7 (deferred 2026-12-24): a Builder form whose apply fails now marks the field at fault
  (`aria-invalid`, described by the error, focus moved to it; only the first bad field; cleared on the
  next change), and the fields a form needs carry `aria-required`. The accessibility lead reviewed the
  tab twice; the second review (no Must findings) gave four fixes: with nothing chosen, Down went to the
  second saved strategy and Enter chose nothing, in both saved lists (the Builder's had the same fault:
  "not found" read as the first row); "Save and continue" on a close question closed in silence (now
  says "Saved Breakout." first); the unsaved question's text, including the "Closing:" lead, is now on
  screen and describes the Save button; and "No results yet" no longer shows while a backtest runs.
  Tests: 14 in `PineStrategyListTests`, 22 in `StrategiesPineTabTests`, three S7 tests in
  `StrategiesOutlineEditorTests`, one list test in `StrategiesModalTests`, and `OutlineKeyCarveOutScanTests`
  names the new list. 27 sabotages, each red in Debug and Release (`ONLY` sets, one build each): the
  backtest message said again, display names, the capital and rules descriptions, the unsaved gate and
  its focus, delete focus, the tick format, name truncation, the four S7 parts (invalid mark, focus,
  clearing, required, wrong field), the keyboard.js carve-out, the untitled number, the loss wording,
  the tick decimals, the close question (not asked, wrong tab, no lead), and the five review fixes. One
  survived and is equivalent: removing the early `return false` for `indicator`/`library`/`study` still
  returns false, because no `strategy()` line follows. Caveats: the tick is estimated from the decimals of
  the last 500 bars (the terminal has no tick size per symbol); TradingView v6's default size is 100
  percent of equity at the signal bar's close, so a gap up skips the entry with the note "not enough
  funds", as on TradingView; a terminal older than this drops the saved list from the file when it saves
  an indicator; a strategy that imports a library runs only if the library is imported on the Custom
  Indicators side; nothing here runs live (step 6), and nothing has been heard. "No results yet" while
  running has no test. `Saving_again_after_editing_the_title_updates_the_same_row` failed once while two
  other tests were hanging 10 seconds each, and passed alone and in three full runs after. Also: the manual's
  Pine paragraph under Custom indicators still said a lower timeframe stops a script and that every
  higher timeframe starts at the chart's first bar (stale since phase 9 parts 3 and the daily reach-back);
  corrected.

- **Pine Script: `alert.freq_all` is spaced** (2026-12-26, Cody's answer that day, not heard). A
  forming bar reruns on every price update, so an `alert(..., alert.freq_all)` on a true condition was
  said several times a second on a busy chart. Now a chart says a `freq_all` message at most once every
  10 seconds; messages that differ only in their numbers count as one ("up at 106" and "up at 121"),
  different words are spaced apart separately, and the next one said ends "Repeated 9 more times." (wording from the
  accessibility lead) The script still runs every call as TradingView does, the "Calls alert()" part still
  marks every bar, and the other frequencies are not spaced. Tests: four in `PineAlertCallTests` (spacing
  and its count, two messages kept apart, per chart, once-per-bar not spaced) and one wording test in
  `ScriptAlertCallDeliveryTests`; ten sabotages (no spacing, spacing every frequency, the 10-second
  boundary, exact-message match, the count lost or not kept, a sliding window, one memory for all
  charts, no count said, the wrong singular) each turned a test red in Debug and Release. Caveats: calls held
  at the end of a run are never said, because nothing runs until the next price update (if the
  condition stops, its count is lost); 10 seconds is a constant, not a setting; TradingView's own rule
  (it stops an alert that triggers too often) was not checked. Also on 2026-12-26: the three closed
  research questions (Cipher top-down, the parent strategy, Tim) and the 2.19.0 listening items were
  closed in TODO from Cody's answers, and Angelina's `{date}` token was declined (issue #3).

- **Pine Script: daily, weekly and monthly requests reach back before the chart** (2026-12-25, Pine
  phase 9, not heard). TradingView's daily and longer series come from their own feed with their whole
  history; ours were built from the chart's bars only, so they started at the chart's first bar: the
  first day was `na` (or partial), `bar_index` and `time` counted from the chart's start, and averages
  (EMA, RSI, SMA) and Heikin Ashi took their warm-up again. On a chart the terminal now fetches that
  timeframe's bars from the chart's venue too (the same 5,000-bar background fetch as lower timeframes,
  `PineLowerBarSource`; the chart is calculated again when they arrive) and runs the periods before the
  one the chart starts in before the chart's first bar (`PineRuntimeOptions.HigherBars`). A chart that
  starts part way through a period takes that period's open, high, low, volume and time from the
  venue's bar for it, when a later bar shows it has closed. With `gaps_on`, the period before the chart
  shows on the chart's first bar, as on TradingView. Intraday higher timeframes still start at the
  chart: TradingView's do too (a 4-hour request on its 1-hour chart is `na` until the first 4 hours
  close). Checked against local TradingView captures (values not committed): the daily and weekly
  BTCUSD bars as two new cases (`bars-btcusd-1d`, 5,577 days from 2011; `bars-btcusd-1w`, 802 weeks),
  read by the other cases through a new case field, `higher_bars`; a new case of 13 daily and weekly
  requests on 1 hour (`request-daily-history-btcusd-1h`, 8,616 bars: open, high, low, close, volume,
  three with `lookahead_on`, a 50-day SMA, an RSI, a 10-week EMA, `bar_index`, `gaps_on`) agrees on
  every bar; and the four request cases that disagreed at the start now agree there (daily and weekly
  `na`, a weekly `bar_index` 645 away, daily Heikin Ashi opens 881 away, EMAs and RSI). The bank went
  from 39 of 45 cases and 461 of 504 plots to 44 of 49 and 511 of 531, and to 45 and 512 once
  `time-sessions-btcusd-4h` was marked as captured with its last bar live (its `barstate.isnew` is 0
  there on TradingView, which only a live bar after its first update gives; the case had lacked the
  mark since it was captured on 2026-12-22, not an engine change). What still fails: the last bars of
  three captures that were live, and `requests-monthly-aep-1d` (agrees from 2002 on, as before). Caveats: a chart starting part
  way through a day is checked only by a second case made from the same capture with its first 7 hours
  dropped (`request-daily-history-midday-btcusd-1h`): TradingView's values hold for it only because
  its daily series does not depend on where the chart starts, and what TradingView shows there with
  `gaps_on` is not known, so that plot is left out. The fetch reaches 5,000 bars back (13 years of
  days for crypto). Strategies and backtests are not given the venue's bars, so their requests still
  start at the chart. The two capture cases' last bars (live, and a day whose `lookahead_on` values
  included the live hour) were dropped. Tests: `PineRequestHistoryTests` (14), a host test in
  `PineLowerBarSourceTests`, and `PineCaseLoaderTests` for `higher_bars`; 24 of 25 sabotages red in Debug and
  Release (the one that stays green removes the stop right after a warm-up bar fails: the chart's
  first bar reports the same error at bar 0 anyway, so the stop only ends the warm-up sooner).
- **Pine Script: requests inside functions and same-timeframe requests in branches** (2026-12-25,
  Pine phase 9, not heard). Checked against a local TradingView capture (`request-branches-btcusd-1h`,
  BITSTAMP:BTCUSD 1 hour, 8,617 history bars, values not committed), which showed two more cases of
  part 3's defect: a `request.security` inside a function was worked out only on the requested bars
  where the function ran (a 4-hour `ta.sma` in a function an `if` called on half the 4-hour bars gave
  `na` on 3,228 hours and wrong averages elsewhere), and a request at the chart's own timeframe inside
  an `if`, directly or in a function, was worked out only on the bars the `if` reached (4,306 hours
  wrong). TradingView works both out on every bar. Request calls now sit on their frame's layout, and
  after each bar every call the bar skipped is worked out, in functions as well as the top level: all
  of them on a runner answering a request, and on the chart's runner the ones at its own timeframe. Now
  4 of 4 plots agree on every bar; the rest of the local bank did not move (39 of 44 cases as before).
  Caveats: a request inside a function that has never run has no state yet, so it starts on the bar the
  function first runs (TradingView's start is not checked); a request the runtime does not support
  (another symbol, a lower timeframe where there are no lower bars) is not worked out where no branch
  reaches it, so it still does not stop the script; the capture's live last bar (TradingView's forming
  4-hour average, which our engine also gives live) was dropped from the case. Tests:
  `PineRequestSecurityTests` (three new); 7 sabotages red in Debug and Release.
- **Pine Script: lower-timeframe requests** (2026-12-25, Pine phase 9 part 3, not heard).
  `request.security_lower_tf` runs, and so does `request.security` at a timeframe below the chart's, for
  the chart's own symbol (plain or Heikin Ashi). The terminal fetches that timeframe's bars from the
  chart's venue in the background (5,000 bars, `PineLowerBarSource`); until they arrive the requests give
  `na` and empty arrays, and when they arrive the chart is calculated again. A second runner of the script
  works the expression out on every lower-timeframe bar; each chart bar reads the bars inside it, oldest
  first, as an array for `request.security_lower_tf`, and for `request.security` the last one (the first
  with `lookahead_on`, on history bars). A tuple gives a tuple of arrays; a request at the chart's own
  timeframe gives a one-item array; a higher timeframe in `request.security_lower_tf` stops the script.
  Checked against a local TradingView capture (`lower-tf-btcusd-4h`, BITSTAMP:BTCUSD 4 hours with the
  1-hour bars of another case, 14 plots: array size, first, last, sum, highest high, lowest low, an SMA
  and volume inside the request, the first bar's time, `request.security` with `lookahead` off and on, an
  EMA, and a same-timeframe request; values not committed): 14 of 14 agree on every bar. That run found a
  defect, fixed with tests that failed first: a request inside an `if` or a conditional was only worked
  out on the requested bars where the script reached it, so its series (an EMA, `ta.cum`) skipped those
  bars and a chart bar whose last hour skipped it had `na`. TradingView works the expression out on every
  requested bar whatever the branches do; a request in the script's top level now does too, at a higher
  timeframe as well as a lower one (part 1's "one inside an `if` has values only for the bars where it
  ran" was wrong and is corrected). The bank harness takes a case's `"lower_bars": {"60":
  "../other-case"}` to feed another case's captured bars. The rest of the local bank did not move (39 of
  44 cases match; the five others are phase 9's known warm-up and live last bar differences).
  Caveats: one fetch reaches back 5,000 lower bars, usually less far than the chart, so earlier chart bars
  get `na` and empty arrays (TradingView also stops at an intrabar limit, but at its own); live, the lower
  bars are fetched again about once a lower bar (between 15 seconds and 5 minutes), so they lag the venue
  by up to that; `calc_bars_count` is ignored; strategies, backtests and Strategy Lab runs have no lower
  bars and stop the script with a sentence naming the request; only a chart's recalculation picks the
  bars up; lower bars on a Heikin Ashi chart are plain candles unless the script asks for
  `ticker.heikinashi`. A request inside a function is still worked out only where the function runs, and
  the chart's own requests at its own timeframe inside an `if` are unchanged; neither is checked against
  TradingView. Tests: `PineLowerTimeframeTests` (new, 16), `PineLowerBarSourceTests` (new, 16, one of them that the app's container hands the library the bar service),
  `PineRequestSecurityTests` (two new, one corrected), `PineTickerIdTests`, `PineCaseLoaderTests` (lower bars
  load and run; four refusals); 29 sabotages red in Debug and Release (a case naming itself is refused, but
  taking that check out recurses until the test host dies, so it is not sabotage-proven).
- **Pine Script: `ticker.*` and Heikin Ashi requests** (2026-12-25, Pine phase 9 part 2, not heard).
  `ticker.new`, `ticker.modify`, `ticker.standard`, `ticker.inherit`, `ticker.heikinashi`, `ticker.renko`,
  `ticker.kagi`, `ticker.linebreak` and `ticker.pointfigure` run, and `adjustment.*`, `backadjustment.*` and
  `settlement_as_close.*` have values. The ids are spelled as TradingView spells them, probed on
  BITSTAMP:BTCUSD: `PREFIX:TICKER` when plain, a sorted JSON object with modifiers, Heikin Ashi wrapped as
  `={"inputs":{},"symbol":...,"type":"BarSetHeikenAshi@tv-basicstudies-60!"}`. `request.security` reads them:
  a Heikin Ashi request for the chart's symbol, at the chart's timeframe or a higher one, runs on Heikin Ashi
  bars built from that timeframe's bars (TradingView's formula; a live bar is built from the last finished
  one without moving it). On crypto a session or adjustment changes nothing; elsewhere the extended session,
  dividend or no adjustment, back-adjustment and settlement-as-close stop the script naming what was asked,
  and split-adjusted prices are the chart's. Renko, Kagi, Line Break and Point and Figure requests stop the
  script ("only Heikin Ashi is supported so far"); a refusal names the symbol, not the JSON. `syminfo.session`
  is now `"regular"` (it was `na`), and the bank's ATT engine gives a case's symbol as `syminfo.tickerid`
  when the case has no `syminfo` block (it was `na`; no other case moved). Checked against a local
  TradingView capture (BITSTAMP:BTCUSD 4 hours, 6,540 bars, 26 plots, values not committed): Heikin Ashi
  OHLCV at the chart's timeframe, an EMA and a previous value of it, and every id spelling agree on every
  bar; the daily Heikin Ashi agrees once warmed up (TradingView starts it from days before the chart, the
  difference halves daily and is 0 from day 60), and the live last day differs by 0.4 with `lookahead_on`.
  Caveats: other symbols, including `ticker.inherit` onto one, still stop the script and wait on Cody's
  answers about venues; the Renko, Kagi, Line Break and Point and Figure ids are not TradingView's
  spellings. Tests: `PineTickerIdTests` (new, 40), `PineRequestSecurityTests`; 15 sabotages red in Debug and
  Release.
- **Pine Script: TradingView's own `ta` library runs, and its values match TradingView's** (2026-12-25, Pine phase 8
  part 3, not heard). A bank script that imports `TradingView/ta/14` and plots 27 of its functions (dema, tema, a
  second ema and rma, frama, kama, t3, trima, the Awesome Oscillator, Aroon up and down, stochastic k and d,
  Supertrend and its direction, Ichimoku tenkan and kijun, Coppock, TRIX and its signal, the vortex lines, efficiency
  ratio, ulcer index, ultimate oscillator, RMS and VHF) gives TradingView's values on every bar: 27 of 27 plots on
  BITSTAMP:BTCUSD 4 hours (6,540 bars) and on BATS:AEP daily (16,348 bars), the worst difference about 1e-10. The
  library imports `TradingView/RelativeValue`, so a library inside a library is covered too. Running TradingView's
  code found five things we refused that TradingView accepts, all fixed: an annotation written with a space,
  `// @version=6` (TradingView's own libraries are written that way; it was read as a plain comment, so the script
  had no version); a long function header that closes with `) =>` on a line of its own; `show ? display.all :
  display.data_window` (a plain display and a plot display in one conditional); `request.security_lower_tf` asked
  for a tuple, which gives a tuple of arrays; and `_` used more than once in one tuple, `[a, _, _] = f()`. The bank
  harness takes libraries: a case's `case.json` may list `"libraries": {"TradingView/ta/14": "lib-ta-14.pine"}`, the
  loader reads each file and refuses a path that is not `user/name/version`, a value that is not a file name, a
  missing file and a list that is not an object, and the ATT engine checks the script against them. The library
  sources and TradingView's values stay in the gitignored `pine-bank`; only the harness is committed. The rest of
  the local bank is unchanged (38 of 42 cases match; the 4 others are phase 9's known warm-up and live last bar
  differences and one live-bar `isnew`). Caveats: TradingView serves only a published library's latest version,
  so the case runs RelativeValue version 4 where ta 14 imports version 3 (only `relativeVolume` uses it, and the
  script does not call it); `request.security_lower_tf` now types but still stops a script with "not available in
  the terminal yet". Also fixed: a library deleted elsewhere while its delete question was open closed the
  question and left focus on the Cancel button that had gone; focus now moves to the Import path field. The check
  of a script's kind (indicator, strategy or library) no longer binds the libraries, since the kind comes from the
  declaration alone. Tests: `PineLexerTests`, `PineParserGoldenTests`, `PineBinderTypeTests`, `PineBinderRulesTests`,
  `PineRuntimeLanguageTests` (one each for the five), `PineCaseLoaderTests` (libraries load and run; five refusals)
  and two new `Blazor/PineLibraryListTests` (a delete that cannot be saved; a library deleted elsewhere); 19 sabotages red in Debug and Release.

- **Pine Script libraries: a script that imports a library runs once you add the library** (2026-12-25, Pine
  phase 8 parts 1 and 2, not heard). The Pine Script tab of Custom indicators (Alt+Comma) has a **Pine libraries**
  section under the source field: an Import path field (`LuxAlgo/MathHelpers/2`), a Library source field and **Add
  library**. Each added library is listed with what it exports and which saved scripts import it, with Open and
  Delete. A script whose import is not in the list gets a group above the fields, "The script above imports
  cody/MathLib/1, which is not in the list.", with a **Fill in** button per path. Adding checks the source the way
  TradingView does: it must declare `library(...)`, have at least one export, give exported parameters a type, and
  its functions may not use a global that is changed with `:=`, is a collection or comes from an input; its title
  must match the path ("This library is called Other, so scripts import it as cody/Other/1, not with the name
  MathLib."). Adding or replacing says "Added cody/MathLib/1." or "Replaced cody/MathLib/1. 1 script that imports
  was loaded again; 2 charts recalculate."; Delete asks inline first, naming the saved scripts that stop running.
  Check on a script reports a missing library at its import ("The library cody/MathLib version 1 is not in your
  library list."), and a problem inside a library at the import with the library's own line. The Strategies
  window's Pine Script check uses the same library list, so a Pine strategy that imports a saved library checks.
  How it runs (`PineBinder.Libraries.cs`, `PineLowering`): each library is bound by its own binder, its types and
  enums are named `alias.Type` so they never meet the importer's, and the importer reaches only what is exported;
  the library globals its functions need run once per bar before the script. Libraries are stored in
  `pine-scripts.json` as an optional `Libraries` list, version still 1. The runner's last-resort refusal of an
  import that did not load now says "The library X version N did not load, so the script cannot run. Check names
  the reason." instead of "libraries are not available in the terminal yet". Tests: `PineImportedLibraryTests`
  (binder and runtime), `Host/PineLibraryListTests` (store, rebuild, provider), `Blazor/PineLibraryListTests` (the
  section, focus and speech) and a Strategies round-3 case; sabotages red in Debug and Release.
  Accessibility lead review: the delete question is spoken and tied to its buttons, Escape cancels an armed delete
  first, a failed delete keeps focus on that library, the add error is tied to the field in fault, the list is a
  list, and the fields are marked required. Caveats:
  - A runtime error inside a library function names the library's own line, not the importing script's.
  - Two import paths give two distinct types even when the sources match (as TradingView keeps versions apart).
  - TradingView's global-use rule is checked for every library function, exported or not.
  - A library's demo code (its plots and the like at the top level) must check like the rest, but never runs in
    the importing script.
  - An older terminal that saves `pine-scripts.json` drops the libraries list (it ignores the field).
  - Every saved script with any import is loaded again on any library change, not only those importing it.
  - The "Fill in" group appears without being spoken: Check already names the missing library.
  - Open over a library source you have not added, and Escape with one, warn once and act on the second press.
  - Not checked by ear: whether an add error's speech and the focus move to the field in fault talk over each
    other.
  - Not yet compared with TradingView on a public library (part 3, kept in `pine-bank`).

- **A Pine script that imports a library is refused by name instead of running as nothing** (2026-12-25, fixes
  what shipped in 2.19.0). The binder gave an `import` alias the type "any" and lowering had nothing to call, so a
  script such as `import TradingView/ta/7 as tvta` with `plot(tvta.hma(close, 9))` passed Check and every call into
  the library ran as na, with no word said: against the design's rule to refuse by name, never approximate. Check
  now names it at the import line: "The library TradingView/ta version 7 cannot be imported: libraries are not
  available in the terminal yet." (`PineLowering.ScanStatement`; `PineUnsupported` takes its own message.) Test
  `PineRuntimeRefusalTests.An_import_is_refused_by_name_not_run_as_na` failed before the fix; deleting the refusal
  turns it red again in Debug and Release. Pasting a library itself was already refused ("library is not available
  in the terminal yet."). Libraries themselves are phase 8 (next entry up: the refusal's wording changed with it).

- **The typing-pause tests no longer fail under load** (2026-12-25, tests only). The Settings search count, the
  closed-dialog silence and the box preview tests (`AccessibilityReviewRound3And4Tests`) waited on the real clock, so
  "a second keystroke inside the pause" was not inside it once a loaded machine let 500 ms pass between two
  keystrokes: two were red in a full local run, one had been red on 2026-12-19. They now register a `ManualClock`
  as the `TimeProvider` the dialogs already look up, and move it. Sabotages red in Debug and Release: no Cancel in
  `PausedTypingReader.Restart` (two tests), the count said after the dialog closed (one). Not covered: the token check
  for a keystroke that lands between the pause ending and the read reaching the renderer (deleting it stays green,
  as before). Green in three Blazor runs side by side.

- **A Pine script's drawings are shown and heard; Script drawings (Alt+Y) and its Tables tab (Ctrl+Alt+T)**
  (2026-12-25, Pine phase 10 part 2, not heard). This supersedes part 1's "nothing is drawn or heard yet" (next entry)
  and its Check sentences: Check now passes a script that only draws, and its counts end "draws lines and labels"
  (the list adds "listed in Script drawings, Alt+Y"). Two snapshots per script (`ScriptDrawingStamp`, stamped by
  `IndicatorOrchestrator`): the drawings that stood when the last bar closed, which speech, the dialog and the Object
  Tree read, and the current ones, forming bar included, which `ScriptDrawingPainter` paints in the script's colours in
  its pane and `ScriptTableOverlay` lays over the chart (aria-hidden, a visual mirror). Speech (`ScriptDrawingSpeech`):
  names by kind and creation order ("Label 3"), never colour; with the script focused, arrowing reads a bar's labels
  after the value (2, then "and N more labels"); the detail key reads the labels and the 5 nearest lines and boxes at
  the bar ("Box 1, 50 to 200, price inside"); bar close says a label made on the bar that closed, once. A script with
  more than 8 labels on more than a quarter of the closed bars is not read at bar close and says once "Too many labels
  to read at each bar close. They are listed in Script drawings, Alt+Y."; the Object Tree row says "labels not read at
  bar close". Script drawings (Alt+Y, Go bar `DRAWN`; Ctrl+Alt+T opens it on Tables, Go bar `PTAB`): one tab per kind
  with its count (fills listed under Lines: "Lines, 2, and 1 fill", "Fills, 1"), a captioned table each, Enter on a
  name goes to its bar with the script focused and closes, a drawing off the loaded bars is said and the dialog stays
  open; a Pine table is a real table with merged cells and no buttons. The Object Tree row says "(drew 2 lines, 12
  labels)", straight after the name in its spoken label. A script with no plot gets a hidden, muted, empty part
  "Drawings" so the chart keeps it; the alerts dialog leaves it out. The accessibility lead reviewed the dialog and
  every MUST and SHOULD is applied: focus a bar close leaves on a removed row goes to the selected tab or the heading
  (`accessibleTrader.focusIfLost`); no blank cells ("not reached", "unknown", "none"); a box's reach in its own
  column; regions "Labels table" and so on; a real label on the Script list; the overlay's text at least 0.75rem and
  drawn black or white where the script's ink would not reach 4.5:1 on what is behind it (TradingView's default
  black cell text on the dark chart). Not done (NICE): the style block inside the dialog, the muted header contrast.
  Tests: `ScriptDrawingsReadingTests` (17), `ScriptDrawingsSpeechPathTests` (6), `ScriptDrawingsModalTests` (bUnit, 8),
  `ScriptDrawingPainterTests` (3, read off the pixels); 19 sabotages, each red in Debug and Release (the first run
  found four that survived, so the tests that a forming-bar-only table is shown, the dialog does not list it, and bar
  close and the detail key read a label as it closed were added). Unverified: focus returning to the chart after Enter
  closes the dialog; the dialog takes the last closed bar as the bar count less two, one bar early on a chart with no
  forming bar. Simplified: a curved polyline is drawn straight, label shapes are plain marks, cell colours are not
  read.
- **Pine Script drawings run: lines, labels, boxes, linefills, polylines, tables and chart points** (2026-12-25, Pine
  phase 10 part 1, in Core only: nothing is drawn or heard yet). `PineLibraryDrawings` registers every constructor
  (both the x/y and the `chart.point` overloads), getter, setter, `copy`, `delete`, `.all`, `array.new_line/label/box/
  linefill/table` and identity casts; `PineDrawingStore` (on `PineRunContext.Drawings`, read by `PineRunner.Drawings`)
  holds them in creation order per kind. The constants carry TradingView's own strings (`line.style_dashed` is "dsh",
  `label.style_label_down` "ldn", `size.*` are the words, so the `size.` prefix no longer counts as a numeric
  constant). Rules, each from a TradingView probe on BITSTAMP:BTCUSD 60 (nine committed as fixtures under
  `Fixtures/PineScript/Runtime/Drawings`, 54 plot lines over 600 bars, all matching): default limit 50, set by
  `max_*_count` on `indicator()` and `strategy()`, linefills share the line limit; a kind runs up to five over and the
  creation that makes it six over trims oldest first back to the limit, skipping the new drawing and any held directly
  by a variable slot (any frame) now or at the previous bar's end (`RememberHeld` at commit), not one held only in an
  array or field; a deleted or trimmed drawing reads `na` (`PineOps.IsNa`), its getters give `na` and setters do
  nothing; deleting a line deletes its linefills, trimming does not; the same pair filled again gives the existing fill;
  one table per position (`table.new` and `set_position`); `xloc.bar_index` more than 500 ahead or 5,000 back stops the
  script (new errors PINE3014, PINE3015), by-time has no limit; `line.get_price` on a by-time line is PINE3016, on a
  vertical line `na`, else extrapolated; a table cell outside the table PINE3017. Every drawing change on a forming
  bar is journalled and undone with it. `chart.point` is a synthetic type with fields time, index, price. The binder
  now takes a method call on a dotted built-in value (`line.all.size()`). Fixed on the way: `DrawingStringConstants`
  was declared after the initializer that reads it (type initializer crash). 34 unit tests (`PineDrawingTests`, every
  setter and constant), the probe theory (`PineDrawingTradingViewProbeTests`, with a vacuity check), coverage report:
  every drawing name is matched by a capture or a unit test. Not built, refused by name: `text.format_*`,
  `*_set_text_formatting`, `tile.*`. Unverified: `label.new`'s default text colour (white, from the reference) and
  whether a reused linefill takes the new colour (ours does).
  In the app, Check now says so, naming the kinds the script makes (`PineIndicatorProvider.DrawnKinds`, from the
  `*.new` calls it uses): a script with plots gets "Its lines and labels are not shown yet." before "Ready to add.", and
  one that only draws says "{Title} draws only labels. The terminal does not show them yet, so there is nothing to
  add." instead of "draws nothing" (bUnit `Check_says_drawings_are_not_shown_yet`; wording from the accessibility
  lead's review). Before, such a script was refused by name at Check. The sentence goes when part 2 shows them.
  20 sabotages, each red in Debug and Release. Speed: `indicator()` and `strategy()` run on every bar, and reading the
  four `max_*_count` arguments each time made a 20,000-bar history about 6% slower than before (162 against 172 ms
  pinned to one core); they are now read on the first bar only (`PineDrawingStore.TakeDeclaration`), which brings it
  back. `RememberHeld` also skips its walk over the frames when no drawing is live. The history test's budget is
  1,500 ms and under full-suite load main itself measured up to 1,490 ms, so it can still fail on a busy machine
  (seen here, not in CI). Also fixed: phase 11's `PineAlertMessage` had no
  entry in `DeclaredKnobObservabilityTests.Unobservable`, so that test was red on local main since 75bfabf1; it now
  names its readers (AlertsModal, pinned by AlertsModalScriptAlertTests and PineAlertConditionTests).
- **A Pine Script indicator can ask for a higher timeframe of the chart's own symbol** (2026-12-25, Pine phase 9
  part 1, not heard). `request.security` used to give `na` in tests and was refused in practice. The binder now records
  the call (`PineSpecialBuiltins.BindRequest` was missing `RecordCallBinding`, which is why every value was `na`), and
  `PineLowering.LowerRequestSecurity` reads its arguments by parameter name. Same timeframe, `""` or `na`: worked out on
  the chart. Higher: `PineRequestState` keeps one `PineRequestFeed` per timeframe, each a second `PineRunner` of the
  same script (`options with { Request = ... }`), fed bars built from the chart's (high max, low min, close last,
  volume summed, NaN-aware). Buckets: intraday from the session's day start, `D` the trading day, `W` from Monday, `M`
  the calendar month. History reads ahead through the current higher-timeframe bar; values per call place are kept
  in `PineRequestRecords` (key = frame path + call id, so two calls of one function and calls inside functions keep
  their own). `lookahead_off` shows the finished value on the last chart bar inside it and the bar before elsewhere;
  `lookahead_on` the finished one on every bar inside it, or the forming one at the end of history; `gaps_on` only
  where a new value appears. Live, the forming higher-timeframe bar is merged with the forming chart bar on every run
  and closes when the next starts. Strategy commands are inert in the second runner (`PineStrategyRuntime.IsCommand`)
  and a request inside it gives `na`. A lower timeframe, ticks, another symbol, another currency or an unknown
  timeframe stops the script with a sentence naming it; the add-indicator probe works every request out on the chart
  (`RequestsInline`) so such a script can still be added and listed; `barmerge.lookahead_on` counts as lookahead.
  27 tests (`PineRequestSecurityTests`), 25 sabotages each red in Debug and Release. Checked against TradingView on
  three local captures (values not committed): higher-timeframe OHLCV equal the aggregation of the chart's bars on all
  6,527 BTCUSD 4h and 8,603 1h bars but the live day; AEP daily week and month boundaries agree on every bar since 2000
  but the 9/11 week (TradingView has no holiday calendar before about 2000 and ends a short week by the clock there).
  Our engine on the same captures (`pine-bank`): on BTCUSD every higher-timeframe value agrees exactly wherever both have
  one, apart from warm-up and the live last day; on AEP from 2002 on, every bar but the last week (Christmas Day closed
  the market, so TradingView ran 24 December as finished while the case treats it as live). The run found one defect,
  fixed: on a daily chart a week's or month's `time` was local midnight instead of its first bar's session open (09:30
  New York for a stock); `BucketTime` now takes the first chart bar's own time on daily and longer charts. Caveats: our higher-timeframe series starts at the chart's first bar (TradingView's reaches back), so the
  first bar is partial, `bar_index` and `time` inside a request count from the chart, and smoothed values warm up again;
  `gaps_on` live is unverified; `barstate` inside a request is approximate; `calc_bars_count` is ignored; the exchange
  prefix is not compared; a week ending before a holiday is only known finished live when the next starts; a request in a loop keeps the last iteration's value; values are copied, not references.
  WHATSNEW: the phase 11 alerts line had been added to the released 2.19.0 section; it is moved to a new Unreleased one.

- **A Pine Script indicator's `alert()` calls are heard** (2026-12-25, Pine phase 11 part 2). `alert()` used to be
  refused at Check. A run now records each call (bar, time, call line, frequency, message; `PinePlotRecorder.AlertCall`,
  newest 1000 kept; an `na` message records nothing), and `alert.freq_all`, `alert.freq_once_per_bar` and
  `alert.freq_once_per_bar_close` exist. A script that calls `alert()` gets a hidden, muted part "Any alert() call"
  (1 on a bar whose run called it); the alerts manager (Alt+J) offers it with one condition, "Calls alert() (says the
  script's own message)" (`AlertCondition.CallsAlert`), no level and no message field, names the alert after the
  script and says "Nothing else to set."; the hint on the condition is "The script writes the message and decides how
  often." Only a live chart passes calls on: the indicator orchestrator's full, tick and prepend paths and a background
  tab's alert copy stamp `__live_alerts` (`PineIndicatorProvider.LiveAlertsKey`); a backtest, the strategy lab and a
  background tab's strategy copy do not. The provider's per-chart memory says nothing on the chart's first run, drops
  calls on older bars, says `freq_all` every time, `freq_once_per_bar` once per call line and bar, and
  `freq_once_per_bar_close` only from the closing run, then publishes `PineAlertCallEvent`. The focused chart
  (`AlertOrchestrator`) and each background tab (`BackgroundWorkspaceMonitor`, its strict scope, "{symbol}: " first)
  fire the matching alerts on their own chart (`ScriptAlertCalls`): "{name}: {message}", or "{name}: alert() called.".
  The message is said as built, since TradingView does not fill placeholders in `alert()`. The ordinary evaluator never
  fires this condition. Writing the tests found the orchestrator's prepend path (`RecalculateSeriesFullAsync`) did not
  stamp the live flag, so a script recomputed there would have dropped its calls; fixed and pinned. Reviewed by the
  accessibility lead: no critical or major findings; the hint was cut from about 190 characters to one sentence and
  "Nothing else to set." added for the fields that disappear; `alert()` kept literal in the labels (lead: acceptable).
  Caveats: the string values of `alert.freq_*` are unverified (TradingView does not publish them); the app-closed
  monitor does not pass calls on (the dialog's add sentence says "a script's alert() calls are heard only while the
  app is open"); two instances of one script on a chart both fire; `freq_all` has no cooldown (question for Cody, in
  TODO). Not heard, and never run in a browser. Guards: `PineAlertCallTests` (15), `ScriptAlertCallDeliveryTests` (9),
  `AlertsModalScriptAlertCallTests` (4), the live stamp in `Every_recalculation_path_stamps_the_charts_candle_type`;
  38 sabotages across the runtime, provider, delivery, orchestrator and dialog all went red (three needed a fix to the harness or a new test step first: the "Nothing else to set." once-only guard had no test).
- **A Pine Script indicator's `alertcondition` is an alert you can set** (2026-12-25, Pine phase 11 part 1). Each
  `alertcondition` was a hidden, muted part of the indicator that nothing could watch. The alerts manager (Alt+J)
  now lists it in Component as "{title} (alert condition)" and offers one condition, "Is true (the script's
  condition holds), once per bar" (`AlertCondition.IsTrue`, saved by name), with no level. The Name is filled in
  with the title and a "Message when it fires" field with the script's message (`ComponentConfig.PineAlertMessage`;
  TradingView's stand-in "Alert Fired!" counts as no message); a name or message the user typed is kept across
  components, a name the dialog filled is cleared aloud when the user moves to an ordinary line, and after Add
  the name is left empty so a second Add cannot make a twin unheard. It fires once for the bar the value is 1,
  saying "{name}: {message}" with TradingView's placeholders filled from that bar (`ScriptAlertMessage`:
  close, open, high, low, volume, time and timenow in ISO UTC, ticker as our symbol, exchange as the provider,
  interval as Pine's `timeframe.period`, `plot_N`, `plot("title")`; numbers as plain digits; an unknown
  placeholder said as written), or "{name}: condition met." Reviewed by the accessibility lead: the hint names
  the braces in words ("Words in double curly braces, such as {{close}} ...") because screen readers rarely say
  them, and is there with the field empty; the field is announced when it appears ("Message filled in from the
  script.", "No message from the script.", "Your message kept.") and never read out; the title is not said twice
  when the option just read already says it. Caveats: whether TradingView's `{{plot_N}}` counts only `plot()`
  lines (ours) or every output is unverified; `{{ticker}}` is "BTC/USDT" where TradingView says "BTCUSDT"; a
  name the user blanks is filled in again (announced) on the next change of target or indicator (lead's
  "consider", not done); the server's no-chart monitor still does not watch imported scripts (already said at
  startup); `alert()` calls are part 2. Not heard, and never run in a browser. Guards: `PineAlertConditionTests`
  (provider, evaluator, placeholders, once per bar, save and load) and `AlertsModalScriptAlertTests`;
  28 sabotages, all red (20 over the feature, 8 over the review fixes).
- **A plugin's own reason for an empty chart is heard on the first load** (2026-12-25). A plugin says why it has
  nothing on its error stream ("AssetFeed needs a key"), but that stream was only listened to once live updates
  started, and an empty load stops before they start. So the first load of such a chart said only "No data for
  AEP from AssetFeed. The chart is empty." `DataManager.RefreshDataAsync` now listens to the provider's error
  stream for the length of the fetch, and an empty result says "No data for AEP from AssetFeed: AssetFeed needs a
  key. The chart is empty." (at most two different reasons). Caveats: if another chart on the same provider is
  already live, its listener also speaks the reason on its own, so it is heard twice; a plugin that throws instead
  of reporting still gets "Failed to load data ... Please check connection." Shown with a fake provider, not with
  AssetFeed (its source is not here), and not heard. Guard: `EmptyLoadHonestyTests` (2 new): red before the fix;
  red with the listener removed and with it left subscribed after the load.
- **Arrowing the Trading Dashboard's account tabs says what the tab holds** (2026-12-25). Left, Right, Home and
  End on the Positions/Balances/Orders/History/Order log/Order Book row selected the tab silently; only a click
  spoke "Positions, 3". Now an arrow says just the count as words ("3 open orders", "No positions", "1 log
  entry"), after focus has moved, because the screen reader already reads the tab's name; the Order Book, which
  has no rows, adds nothing. A click says the name too ("Orders: 3 open orders", "Order Book"), never the internal
  key ("Log", "Book"). Wording from the accessibility lead's second look. Not heard: whether the count lands
  cleanly after the screen reader's own tab announcement is untested. Guard:
  `TradingDashboardModalTests.ArrowingTheAccountTabs_SaysTheCount_AsAClickDoes`, red with the arrow path silent,
  with the name spoken on arrow, with the speech sent before focus moves, and with the book speaking.
- **Home and End on a tab row: shown already handled, now guarded** (2026-12-25). The review read the code and
  said the page could scroll; in Chromium, keyboard.js already cancels Home and End inside any tab row
  (`ARROW_WIDGET_SELECTOR`). `TabRowHomeEndBrowserTests` (Settings, F12) checks focus, selection and that both
  keys were cancelled; red with tab rows taken out of that selector.
- **Type-ahead in the Custom indicators saved list** (2026-12-25). Letters typed within half a second of each other
  build a prefix and move to the first name starting with it, from the current one on ("tr" reaches "Trend" past
  "Tiny"); one letter, or the same letter repeated, moves to the next name starting with it and wraps, so T walks
  through every T; a prefix that matches nothing starts over from the last key. A pause, an arrow key, Home or End
  starts the typing over. Names are matched without leading spaces. Ctrl, Alt, Meta and Shift letters are left
  alone (keyboard.js also sends a Shift+letter to the chart's commands, so it must not move the list as well); no
  match leaves the selection where it is, silently. Not heard. Guards: `IndicatorScriptsPanelTests`
  `TypingALetterOnTheSavedList_MovesToTheNextNameStartingWithIt` and
  `LettersTypedTogether_BuildAPrefix_AndAPauseStartsOver`; red with the type-ahead removed, the search starting
  at the current item, Ctrl or Shift ignored, the prefix removed, the pause never starting over, arrows keeping
  the typing, and no fallback to the last key.
- Escape in the Pine Set inputs dialog was already shown to cancel only that dialog
  (`PineGoBarAndNotRunningTests.Escape_closes_only_the_confirm_dialog_first_and_then_the_panel`); the TODO item
  that said it was unchecked is closed.
- **The Renko brick test flake was the test, not the app** (2026-12-25). `A_new_brick...` failed CI on both 2.19.0
  pushes with "Expected 0, Actual 1" at its "the feed's tick starts nothing" check, about 250 ms in. One state
  change in its setup carries two triggers (the built shape and the viewport). Usually the second folds into the
  first pass; when it arrives after that pass has begun, it is owed one more, incremental pass, which waits out
  the 250 ms gap between passes and so landed just as the test checked that nothing had run. Shown: 7 setups in
  200 had that trailing pass. The app is right to run it. Every test in the class now waits for its setup to go
  quiet (`WaitForSettledAsync`) before resetting the counters; a forced trailing pass fails the old wait and passes
  the new one, and the test is still red with the feed's tick allowed to start a pass on a built chart. The class
  takes about 17 s instead of 10. Not yet seen on CI.
- `IndicatorMetadata.SpeechTemplate`'s comment listed a `{date}` token that never existed; it now lists the tokens
  `SpeechFormatter` really replaces.

## [2.19.0] — 2026-12-25

Cody, 2026-12-25: "cut the release, update the site and make sure all docs and the site are accurate and
current". Everything since 2.18.0 below: the updater, the Strategies window with the outline editor and
OutlineStrategy engine parity, strategy risk limits, Pine Script indicators, the custom indicators window,
text-field editing keys, roving tabs, bar-close chart names, headline markers. Cody heard the Strategies
window before the cut ("works good"); the updater, the Pine work and most of the rest were not heard.
Runtime stays **10.0.16** (still the newest 10.0 patch on nuget.org on 2026-12-25). The first release the
updater can install is the one after 2.19.0: 2.18.0 has no updater. Before the tag `tools/update-e2e/run.sh`
passed (2.19.0 updated itself to 2.19.1 on Linux); the Windows and Mac update paths are not run anywhere.
The SDK list for this release is `AccessibleTrader.Tests/Fixtures/SdkSurface/2.19.0.txt` (753 lines
added since 2.18.0, none removed).

Release-day corrections, all from a What's New audit against the code:
- The Updates tab's privacy sentence said the check sends "this version number and your computer's IP
  address, and nothing else". It also sends the download kind (the User-Agent is
  `AccessibleTrader/{version} ({kind})`, `UpdateChecker.cs`), and with a newer version the app fetches its signed
  file list from GitHub. The sentence (`SettingsModal.UpdatePrivacy`), the manual and `UPDATER_DESIGN.md` now say
  so. Wording reviewed by the accessibility lead. Guard: `UpdatePrivacySentenceTests` (3) build the real
  fetcher's User-Agent and check the sentence names what it carries; all three go red with the old sentence put
  back.
- F1 Help and the Go bar still said "Strategy Manager"; both now say "Open the Strategies window", as do
  SHORTCUTS.md and two places in the manual (Export buttons named as they are).
- What's New listed two things that were never released as broken (`syminfo.mintick`, Enter in Set inputs);
  they are dropped. The risk-limits bullet now says the limits are backtest-only and live strategies say so.
- **AssetFeed listed** (Cody, 2026-12-25: "include that"). v0.1.0 was read against the three fixes asked for
  on issue #3: retries on 500/503 with only 401/403/422 remembered, no setup needed with a reason for an empty
  chart, README install through Trust. All three are in; nothing new is sent anywhere but api.assetfeed.com
  (the terminal does not enforce that). The published DLL's SHA-256 matches its release notes and Cody's
  installed copy. The manual's Plugins section names it, its maker, its key, its fingerprint and what it sends.
  Not bundled with the terminal. Her question (saying which day the talk was from) has no answer today: speech
  templates have no date token (TODO).
- **The first push of 2.19.0 (229b6f72) failed CI on one real test defect and one known flake.**
  `StrategyStep4ScriptTests` compiled an order-placing C# strategy through `ACCESSIBLETRADER_SCRIPT_IN_PROCESS=1`,
  which only Debug builds honour; CI runs Release, so it took the sandboxed path and was refused every time (the
  test had never run in CI: it came in with commits that were not pushed until release day). Split like
  `OutOfProcessScriptingTests`: the compile half expects success in Debug and the sandbox refusal in Release, and
  a new test runs a wrapped order-placing strategy through the backtest runner in both. Passed in Debug and Release;
  a wrapper that drops its orders turns the new test red. The other failure was the known Renko brick flake
  (`StaleIndicatorOnAssetChangeTests.A_new_brick...`). It failed CI on both pushes and 1 Release run in 6 alone
  here; a rerun of the xunit job passed. Not fixed (TODO).
- **Released 2026-12-25.** Tag `v2.19.0` = bf4df6d7, CI 3/3 green (xunit on its rerun). release.yml: all 7
  downloads, `SHA256SUMS.txt`, `update-manifest.json` and `.sig`. Checked by hand: the manifest's hashes match
  SHA256SUMS, the signature verifies with the shipped `ReleaseKey2026` (and fails with one byte changed), every zip
  has its `update-package.json` except the Mac app, which needs none (Mac Catalyst falls back to the Mac kind), and
  the payload audit matches 2.18.0 (35 plugins, script worker on every host but the Mac app). VPS demo and terminal
  on 2.19.0+bf4df6d7 at 16:34 UTC, every gate passed. Website: status, features, developers and download pages,
  llms.txt, llms-full.txt, the six shipped docs and the sitemap updated; `https://accessibletrader.com/latest.json`
  now names 2.19.0, so a 2.19.0 download has nothing to install until 2.19.1 is published. The features page
  lost its screenshot of your own indicators (out of date); a new one is owed. AssetFeed's reply on issue #3 was
  posted the same day.

**Strategies window, round 3 of the accessibility review and a real browser test (2026-12-25, branch strategies-window, not pushed, NOT heard).** The lead found no must items; these are its re-review findings.
- A NEW condition that went through a member form (add, apply a member, Cancel) left the condition and its members in the list. The editor now keeps the outline and undo depth from before the add (`_newBase`, `_newDepth`) and the "new" flag across the stash and restore. Cancel puts the outline back exactly; Apply leaves ONE undo step, so one Ctrl+Z takes the whole new condition out. The old fold removed the wrong undo entry. Cancelling a member form says "Cancelled. Member not added." or "Cancelled. No change.".
- Undo now puts focus on a row that exists (undoing an add removed the focused option) and clears any member-form state.
- Repeat results are spoken again for Check (Pine), Compile (C#), Walk-fwd first and last half, Clear range, Auto warmup and Delete. NOT done: New strategy, because an identical repeat message cannot happen (the name changes each time), so no test could show it.
- Pause and Resume say "Paused X." and "Resumed X.". The export box label reads "Exported strategy file: <file name>", and the box goes away when another strategy is chosen, the exported one is deleted or the editor is saved with changes.
- Browser test (`StrategiesWindowKeyBrowserTests`, headless Chromium, Full mode): on saved-list and outline options Space, PageDown, Home and End are cancelled and the dialog does not scroll, Blazor still answers (Home and End move among saved strategies, Space on a line speaks), and Alt+Down on the entry form's select is not cancelled. With the preventDefault commented out in keyboard.js two of the three go red; a deliberate Alt+Down cancel turns the third red. Caveats: Home and End on the saved list move focus, and focusing scrolls the row into view, so for those two keys the proof is the cancel, not the scroll position. Alt+Down opening the select's popup is not observed (headless), only that nothing cancels it. Never heard with a screen reader. Only Space was a real defect: PageUp, PageDown, Home and End on an option under a dialog were already cancelled by the composite-widget rule, so a PageDown-only sabotage stays green while a Space-only one turns two tests red (checked by the coordinator; the keyboard.js comment now says so).
- `aria-invalid` on the field with the error stays deferred (see TODO).

**Strategies window, accessibility review fixes and Export (2026-12-25, branch strategies-window, not pushed, NOT heard, never run in a browser).** The accessibility lead's list (M1 to M5, S1 to S11) and the Export button. Every check is a bUnit render, a speech log or a source scan; no screen reader and no browser touched any of it, so focus really landing where the log says, Space and PageDown not scrolling the dialog (keyboard.js, scan only) and the new tab order are all unverified.
- **M1** Ctrl+Z in a form field no longer closes the form and undoes an edit (it is the field's own undo). **M2** unapplied condition fields survive Add member and Edit member (Apply or Cancel). **M3** a deleted strategy's editor is released, so Close after Delete asks nothing and Save cannot bring it back. **M4** the delete question is spoken (plus "It is running and will be stopped.") and tied to Cancel. **M5** after deleting the last strategy focus goes to New strategy and "Deleted X. There are no saved strategies." is said; Remove on the Running tab says "Removed X." and focuses the next row's Pause, else the Running heading.
- **S1** a repeated identical backtest, import, lab or start result is spoken again; "Running backtest." is said at the start. **S2** Lab progress lines are shown, not spoken. **S3** the editor action row is a group. **S4** one tab stop on members, "No members yet.", Home and End, focus back on the member. **S5** tab order: list, actions, questions, New strategy, editor. **S6** selected rows have a background and a left border. **S7** a choice that adds fields names them. **S8** check summary wording from section 9. **S9** Undo says what changed; the line delete button reads "Delete this line". **S10** keyboard.js cancels Space, PageUp, PageDown, Home and End on an option inside the outline or saved list. **S11** Results heading always there; plainer labels.
- **Not done:** `aria-invalid` on the field with the error (the form errors do not name a field). The singular check sentence ("1 problem. It is ...") has no test that fails when it changes.
- **Export:** Builder fieldset before Import. Writes the saved version of the selected strategy, or all, as a bundle (version 2 with outlines); Copy to clipboard, Save as file. A dirty editor asks the unsaved question first. Copy and download are JS calls read off the bUnit log only.
- **Trailer conflict:** the coordinator said commits end "Claude Opus 5.5"; the harness attribution reminder says "Claude Sonnet 5.5". The coordinator's was used.

**Strategies window, outline-only strategies run and dead components removed (2026-12-25, branch strategies-window, not pushed, not heard).** `StrategyModalCoordinator` and `StrategyAutoLoader` take an optional `IOutlineLibrary`. A saved outline with no spec view (for example two entries) now starts, stops and backtests through `ConfigurableStrategyFactory.CreateFromOutline`. Starting it arms the outline's `IsAutoActivate`; Stop and removing it disarm; the auto-loader restarts armed ones once (an outline that still has a spec view is loaded by the spec loop only). The window's gates say "This strategy cannot be run. It has no entries or it is a script." only when `CanBuildFromOutline` says no. The Auto-mode question reads the outline's own mode. Removed the unused `BuildSetupTab`, `RiskPlanEditor`, `SummaryExport` and `BuildSetupTabTests` (`ConditionTreeEditor` stays: AlertsModal uses it). Ported to the outline editor tests: the line-cross member form (the "Crosses against" blank and its refusal), value versus second line, and the entry side and name. Found and fixed: `DismissControlNameScanTests` was red on the branch (six Cancel and Close buttons in the new window had no descriptive name). Caveats: an outline-only strategy's warm-up is the default 200 bars (the analyzer needs a spec); never run in a browser, never heard with a screen reader; the full suite was not run after the last commit (the wide Strateg/Outline/Blazor filter was). 27 sabotages red, all files restored.

**Strategies window, stage A (2026-12-25, branch strategies-window, not pushed, not heard):** the Strategy manager (`StrategyModal`) is replaced by `StrategiesModal`. Tabs (one tab stop, arrows move, named tablist "Strategy kinds"): Builder, Pine Script, C#, Running, Strategy Lab. Builder holds the Saved strategies list (a listbox, one tab stop, arrows move the selection), the "Saved strategies actions" group (Start or Stop, Delete, Run backtest, each a `GatedButton` with a spoken reason), the Backtest settings group, the Results group (plain paragraphs, trade log in a details element) and the import form. Running is the old Active table. Strategy Lab is the old Lab, now listing outlines. C# is the old Custom Script panel. Pine Script can only check a strategy. A not-migrated strategy is listed ("{Name}, not migrated") and says why; Auto strategies ask before starting; Delete asks inline. Every result sentence is spoken once through `FeedbackRequestEvent` and none is a live region. Old `StrategyModalTests` are ported to `StrategiesModalTests` (23 tests, 8 new); the tab, modal-catalog, focus-target and scan tests point at the new window. Sabotages red: Auto question removed, "not migrated" label removed, Delete asks removed (2 tests), tablist name removed (2 tests), Start gate removed. NOT built yet (stages B and C): the outline lines and forms, Undo, Check with F8, Read outline, the keyboard.js carve-out for Alt+Up and Alt+Down, the bundle version field, and Pine strategies that save and run. Caveats: nothing here was run in a browser or heard with a screen reader; the Builder tab does not edit anything yet (`BuildSetupTab` and `ConditionTreeEditor` still exist, unused by the window, with their tests); Start and Backtest still go by spec id. Decisions in `STRATEGY_DESIGN.md` 14.12.

**Strategies window, stages B and C (2026-12-25, branch strategies-window, not pushed, not heard):** the Builder tab now edits the outline. New `StrategyOutlineEditor` component: five sections, each a listbox of sentence lines with a toolbar (Add, Edit, Delete, Move up, Move down; one Tab stop, arrows rove), forms for properties, conditions (with members), entries, exits and limits, Alt+Up/Down move, Delete asks, Undo (key and button, 20 deep), Check with F8 and Shift+F8 (problems named by place), Read outline (Escape stops it), Save, New, and the unsaved-changes question (Save and continue, Discard, Cancel) before another strategy, New or closing. Escape closes one layer at a time. Pure edit functions are in Core `OutlineEdits`. `keyboard.js` leaves Alt+Up/Down and Ctrl+Z alone inside `data-owns-keys="outline"`. A defect found on the way: Escape on a dirty outline spoke the unsaved question without showing it (no re-render after `BackOutAsync`); fixed. Stage C: bundle format 2 adds an `Outlines` list; `Read` accepts 1 and 2; `Write` with outlines makes 2, without makes 1 (so the lab's spec-only files stay readable by older copies; `LabCatalogueCommandTests` now expects `SpecsOnlyFormatVersion`); `Import` takes an optional `IOutlineLibrary` (never overwrites, forces auto-start off, refuses program code); the window's Import passes the outline library. Tests: `OutlineEditsTests` 8, `OutlineKeyCarveOutScanTests` 2, `StrategiesOutlineEditorTests` 28 (includes the Auto-question Escape test), `StrategyBundleOutlineTests` 6. Sabotages red: carve-out (3), edits (3), editor 10 (Auto-question Escape, delete focus, undo depth, dirty, Ctrl+Z, Shift+F8, form Escape, reading Escape, unsaved guard, re-render after Escape), bundle 6. Caveats: nothing run in a browser or heard with a screen reader; the key carve-out is proven by a source scan only. In the bUnit tests list keys are sent straight to the list handler because bUnit throws on a stale handler when a key re-renders the list; Ctrl+Z and F8 go through the real root element. `BuildSetupTab` and its tests are still in the tree (unused); the section 9 sentence wording was not changed; outline-only strategies still cannot start or backtest. Decisions in `STRATEGY_DESIGN.md` 14.12 items 10 to 20.

**Outline sentences read the way STRATEGY_DESIGN says (2026-12-25, lane `outline-wording`, not pushed, NOT heard by Cody).** A review found three gaps. (1) A signal on another time frame read "on 1d" when the line was said without a signal catalog; it now always reads "on the daily chart" (and ", weekly" for a second line on another frame). (2) Clock times had a leading zero ("09:30"); they now read "9:30", minutes keep two digits ("9:05"), midnight is "0:00", and Check's hours message says "between 0:00 and 23:59". (3) The daily-loss and drawdown sentences said what the old outline-side check did; they now say what the broker does: daily loss closes everything and takes no more entries until the next day, and an open trade's loss counts; drawdown closes everything for good, and only closed trades count (TradingView's rule, 14.11 item 2). Also: an entry sized at a percent of equity reads "go long, 25 percent of equity, market, ..." as the design shows it, not "sized at 25 percent of equity". Guards in `OutlineOrdersSentencesTests` and `OutlineSignalNamesTests`, each sabotaged red. Caveats: wording only, no engine change; the Strategies window tests in another lane that assert the old sentences need the new text when the branches meet; nothing here has been heard through a screen reader.

**Step 5, engine half: a migrated strategy runs live as its outline (2026-12-25, lane `outline-parity`, not pushed, not heard).** `OutlineStrategy` now warms higher time frames, publishes the five setup events, says the same sentences as the old engine (retired signal, retired risk, bars loaded, higher-timeframe warming, setup skipped), and has a live mode: Suggestion and Auto on a chart, the registry and the auto-loader all get an `OutlineStrategy` for a migrated strategy through `ConfigurableStrategyFactory`. A not-migrated outline keeps running from its old spec (the library's spec view holds it again, so it is in the lists again), and so do scripts, edited copies and Strategy Lab variants. Strategy Lab runs specs (its factory has no outline library). Caveats: proven in tests with fake bars and an event bus on the 18 builder golden cases plus four entry triggers each, not on a real chart and not heard; a live suggestion cannot apply daily loss, drawdown, wait after a loss or trades a day (it says so once); stop and stop-limit entries are refused live with a sentence; live order placement is unchanged (step 6); an outline the old spec cannot hold is not reachable from the registry or auto-loader yet; the equity passed to the resolver is live only when not backtesting (the old path also passed it in an app backtest). So a backtest of a risk-percent strategy no longer changes size when an account is connected; `A_backtest_does_not_size_from_the_live_account` pins it on every golden spec case, and `OutlineFactoryWiringTests` proves the hosted container hands the outline library to the factory (both sabotage-proven red). Two storage tests were changed on purpose: a not-migrated outline is now in the spec view. No UI change was made; the Strategies window should show the engine each strategy runs on.

**The update window that did not open (one e2e run in five, 2026-12-24): found and fixed 2026-12-25 (local main, not pushed, not heard).** A new tab subscribes to the updater before it attaches, and between the two it waits for its first JS call. If the check STARTED in that gap, the tab heard it and ran its one startup offer with nothing known yet, which used the offer up; the check then found the version with no window attached, so it only chimed and sent a desktop notification; and when the tab attached, its startup offer had already been spent. Now the tab makes its startup offer only once it is attached (or when there is no update hub at all, as before). Demonstrated first: the new bUnit test holds the JS call open, runs a check that finds 2.19.0, then lets the tab attach, and it was red (focus never reached the window's heading); it is green with the fix and red again when the old line is put back. The accessibility lead reviewed the change (no must-fix; the chime and notification followed by the window, in this race only, is acceptable). Caveat: the test reproduces a sequence that fits the lost run; that run's logs were gone, so it is not proven to be the same cause.

Full local run on the test fixes (322d01fe, before this fix): 15,776 passed, 2 failed; both (the Pine 20,000-bar performance budget and the Canute wait) were timing tests while a build ran beside the run, and both pass alone.

**Three test guards red on local main since the updater (54dea4b2, 2026-12-24), found by a full local run on 2026-12-25 (never pushed, so CI never saw them).** `HostParityTests`: the desktop app's `DesktopAppUpdateHead` and `DesktopUpdateRunner` are listed as intended differences (the WebHost has `WebHostUpdateHead` and `UpdateBackgroundService` in Program.cs). `TestTempScanTests`: eleven updater test files made temp folders with `Path.GetTempPath()`; they now use `TestTemp.NewPath`, which is cleaned up when the run ends. `BunitAsyncSettleGuardTests`: four `InvokeAsync` calls in `UpdateDialogTests` were not awaited; three tests are now async and the `Open` helper blocks. Test-only, no product change. Each guard was already red before the fix, which is its proof. Caveat: wide filters missed all three because none of the filters named them; run the full suite before the 2.19 push.

**Tab rows: one Tab stop, and two focus defects, 2026-12-25 (lane `roving-tabs`, merged to local main, not pushed, not heard).** In six windows (Strategy Manager, Properties,
Trading Dashboard account tabs, Watchlist, Level Report, Asset Dossier) every `role="tab"` button was its own
Tab stop. Each now has a roving tabindex (0 on the selected tab, -1 on the rest); Strategy, Properties and
Dossier fall back to the first tab when the selected key is not rendered, so there is always exactly one stop.
Two defects found in the accessibility lead's review are fixed too:

- **B1:** the Re-measure button and checkbox (Level Report) and the Rebuild button (Dossier) sat inside the
  tablist, so arrow keys on them switched tabs. They now sit beside it in a wrapper.
- **B2:** `ModalBase.NavigateTablistAsync` moved focus before the caller assigned the new tab, so focus landed on
  a tab still marked `aria-selected="false"` (Watchlist, Level Report, Dossier). It now takes an `Action<int>`
  that applies the selection before the re-render and the focus call.

Guards: `ModalContractScanTests` (every tab tag has a tabindex, with tag counts per window and the file list;
a tablist holds only tabs, TabBar exempt by design) and `Blazor/RovingTabsTests` (one stop per window, the
fallback, focus lands on a selected tab, controls are outside the tablist). Each was sabotaged and went red:
a tabindex removed (Strategy, Dashboard), a control moved back into the tablist (Level Report, Dossier),
the selection assigned after focus again, and each fallback removed (Strategy, Properties, Dossier).
The accessibility lead's final review of the branch found no must-fix or should-fix point. One of its notes is fixed here: the Properties tab row had no name, and is now "Properties sections", with a scan guard (`EveryTablistHasAName`, sabotaged red). In my own review, three sabotages went red: the name removed, a Watchlist tab made a stop again, and the selection applied after focus.
Caveats: not heard on a real screen reader. The lead read the code; it did not run NVDA, JAWS or Orca. The lead's B3 and B4 are not done (see TODO).

**Strategies are saved in the outline form (step 5 piece 3), 2026-12-25, branch `save-format`, merged to local main, not pushed, not heard.**
`strategies.json` is now `{ "format": 2, "strategies": [outline, ...] }`, enums written as names.
- Reading the old array shape: the file is copied byte for byte to `strategies.pre-outline.json` only if that copy does not exist, and the copy is checked. Then retired built-ins move out (`RetiredBuiltInStrategies.MoveOut`), each spec is migrated, and the new form is written atomically. If the copy fails the file is not rewritten, the outlines stay in memory, and each Save tries the copy again; the first Save after the copy can be made writes every edit made while blocked. A copy that is already there counts as made, including one another tab made a moment ago (WebHost has one library per tab, so two tabs can read the old file at once; before the review fix the second tab's copy threw and that tab silently never saved).
- A spec that cannot be migrated (or read) is kept as an outline with its Id and Name, no entries, the note "Not migrated: <reason>" and the original JSON in `PreOutlineSpec`. `OutlineChecker` reports the same text as a problem. `Migrate` can throw (an unknown logic operator, an unsupported node, a null condition list); the library catches it per strategy.
- A file with a higher format, no format, or one that cannot be read is quarantined with `CorruptFileQuarantine` and never overwritten. One bad element in the old shape does not quarantine the file.
- New `IOutlineLibrary` (`Outlines`, `GetOutlineById`, `Upsert(outline)`, `RemoveOutline`, `Save`, `Reload`), implemented by `JsonStrategyLibrary` and registered as the same instance as `IStrategyLibrary` in the Blazor and WebHost containers. The member names differ from the plan (`All`, `GetById`, `Remove`) because `IStrategyLibrary` already uses them. `IStrategyLibrary` is unchanged: a cached spec view that skips outlines `ToSpec` refuses; `Upsert(spec)` migrates.
- Lossless projection: `ToSpec(Migrate(spec))` now equals the spec as JSON. Group ids and a bare leaf at the top were lost before; `OutlineCondition` gained `LegacyId` and `LegacyIsLeaf` and `StrategyOutline` gained `PreOutlineSpec`.
- Bundles (`.atstrat`) are unchanged.
- Tests: 45 added (`OutlineLosslessProjectionTests` 26 cases over the 18 golden specs, the catalogue, hand shapes and every record type through save and reload; `StrategyLibraryOutlineStorageTests` 19, plus 2 from the review: two libraries opening the same old file, and a blocked save that saves once the copy can be made). Sabotaged 17 guards (the agent) plus 5 in review (race catch off, save retry off, retry ignoring the block, newer format read, save without the copy), each red, each restored and checked with an empty `git diff`. Caveat on one: the copy-verify sabotage only proves the check is wired in, since the tests cannot make a real byte mismatch.
- Caveats: downgrade. An older version reads the new file as unreadable and moves it aside; the old file is in `strategies.pre-outline.json`. No test resolves the library through DI. A file in a NEWER format is moved aside too, so a later downgrade-then-upgrade finds an empty library until the user puts the moved-aside file back. Until the Strategies window exists, the old Strategy Manager shows only what the spec view can hold: a "Not migrated" strategy and any outline-only setting are invisible there (still saved, not lost). A copy another tab is still writing counts as made; the original stays only in that copy.

**Outline daily loss and drawdown are the broker's risk limits, 2026-12-25 (lane `risk-limits`, merged to local main, not pushed, not heard).** Cody's 14.11 item 2. `OutlineStrategy` no longer checks realised equity itself; on every bar it gives its "max daily loss" and "max drawdown halt" to the broker as percent-of-equity `RiskLimit`s, so reaching one closes everything ("Closed: daily loss limit reached" / "Closed: drawdown limit reached") and the day or the run takes no more entries. The daily loss counts the open trade's loss; the drawdown counts **closed equity only**, which is TradingView's rule (Cody was told the open loss counts for both; the probes showed otherwise, so we follow TradingView). `RiskLimit` gained `DayZone`: the outline sends its clock (the market's, 14.11 item 1) and Pine sends the symbol's zone, and the broker takes it, so the day is right on every path. Before this the app's backtester built its broker without a zone, so a Pine `max_intraday_loss` there counted UTC days whatever the symbol; only the Pine command passed the zone. A dropped entry's note is now written once, not once a bar a strategy retries it, and the zero-equity halt no longer calls itself a daily loss. Sentences: "close everything and stop entering for the day after losing 3 percent of the day's starting equity, open loss included" and "close everything and stop entering for good when closed equity is 15 percent below its best". Tests: new `OutlineStrategyRiskLimitTests` (4, end to end through `StrategyBacktester` on the golden 15-minute bars: a crypto run's day at UTC midnight, a stock run's at New York midnight, drawdown for good, a no-limit vacuity run); `StrategyRiskLimitTests` +3 (a limit's own zone moves the day, one note per dropped entry, a Pine symbol zone reaching a broker built without one); the six old outline equity tests replaced by tests that the limits and clock reach the broker. Ten sabotages, nine red (limits not given, zone dropped by the outline or by Pine, zone not taken by the broker, no note dedupe, each sentence); one survivor: re-keying the current day when a limit's zone first arrives. The zone comes with the first bar's call, when nothing can be open yet, so the day's starting equity is the same either way; kept for a host that changes the zone mid-run, which none does. Caveats: the outline is not used by the app yet (the Strategies window is still to come), so nobody can reach this from the screen; the old realised-equity rule (14.10 item 7) is gone with no setting to bring it back.

**Strategy risk limits: `strategy.risk.max_intraday_loss` and `strategy.risk.max_drawdown`, 2026-12-25 (lane `risk-limits`, merged to local main, not pushed, not heard).** The contract has `RiskLimit` (kind, value, cash or percent of equity, alert message) and `IStrategyContext.SetRiskLimit`; the latest call of each kind wins and a value of zero or less removes it, because Pine calls it on every bar. `SimulatedBroker` (new `SimulatedBroker.Risk.cs`) enforces both under both fill rules; the day zone is settable (`SimulatedBroker.DayZone`, a constructor argument; Pine passes the symbol's zone, UTC when none). Rules are in STRATEGY_DESIGN 7.2 items 21 to 23. Under the TradingView rules the loss limit looks at every path point; under the Terminal rules at the open, the extreme that hurts the position (the one a stop is tested against) and the close, with plain wording ("Closed: daily loss limit reached", "Closed: drawdown limit reached"). The other `strategy.risk.*` calls are still refused by name. `PINE_COVERAGE.md` regenerated. Checked against TradingView's own trade lists (local run, nothing from it committed): every closed trade agrees in all eight probes, mismatching only the trade still open at the end of the data in two of them (the open trade is closed at the last bar here). Tests: `StrategyRiskLimitTests` (23, hand-worked bars); the wide `Strateg|Pine` filter 2,035 green; the golden fixtures and the Bitstamp regression are untouched. Caveats: (1) drawdown is proven on reversal fills at the open only; we apply it to every closing fill. (2) The zero-equity rule is built from TradingView's reference text and one probe; the exit name is ours. (3) With a risk limit set, the TradingView walk takes the open as a path point of its own (a gap through a stop fills first, then the limit is looked at); with no limit nothing changes. (4) `alert_message` is kept with the limit; nothing sends it. (5) `strategy.risk.*` arguments follow the catalogue: a call with only some of the other limits' arguments is refused as a missing argument, by name. (6) The outline builder is wired in the entry below.

**TradingView rules: four more from probes, 2026-12-25.** Three probe strategies were run on TradingView
(`BITSTAMP:BTCUSD` 4h, chart memory, raw data gitignored): p3 long and short (a 1-tick trail entered every
bar from 2026-06-01; 1,159 and 1,152 trades) and p4 (pyramiding 3, reversals of 1+3 longs and 2+1 shorts,
`close_all` every 37th bar, 5 per order; 1,868 trades). What they showed, now built in
`TradingViewFillModel`, `SimulatedBroker` and the Pine runtime:

- **Stops on a float tick.** TradingView keeps prices as 32-bit floats; a stop within float precision
  (2^-23, relative) of a whole tick sits on it. This explains script 03's trade 263 (TradingView 79186,
  ours 79185), the one trade that did not agree; all 290 agree now.
- **Trail activation** uses the price rounded to the nearest tick (a 64657.92 high starts a 64658 trail).
  Missing it put our long-trail run 13 trades behind from 2026-07-16.
- **A reversal is one order**: a per-order commission is split by quantity across the trades it closes
  AND the entry it opens. We charged the closing part in full and the entry in full again; 1,709 of 1,868
  p4 trades had the wrong commission.
- **`strategy.close_all`'s default label** is "Close position order" (was "Closed by the strategy"), and a
  `close_all` on the same bar as a reversing entry does nothing under the TradingView rules (the entry
  closes the position itself). The label also applies under the Terminal rules, as `strategy.close`'s
  "Close entry(s) order" already did.

Result: every closed trade of the four probes and the five scripts agrees on every field (the only
differences are trades TradingView still held at capture). Probe p1 and p2 unchanged. Six new or rewritten
tests in `StrategyTradingViewStopTickTests`; seven sabotages, all red (no float snap, a looser snap, raw
activation, no reversal split, a split without the new entry, the close run beside a reversal, the
old label); a looser snap also turns the Bitstamp guard for script 04 red. Script 03's Bitstamp list and
fixtures regenerated (one line, the trade above). Caveats: only tick 1 was probed, so a relative float
closeness and a fixed fraction of a tick cannot be told apart; a `close_all` beside a same-side entry is
not seen.

**Pine strategy regression guard on Bitstamp's own candles, 2026-12-25.** A committed snapshot of
Bitstamp's public 4h BTC/USD candles (`bitstamp-btcusd-4h.csv`, 6,536 bars, 2024-01-01 to 2026-12-25 04:00,
fetched 2026-12-25) and `PineStrategyBitstampRegressionTests`: each of the five conformance scripts is run
under TradingView fill rules and its closed trades must equal a committed list from our own run
(`expected-closed-trades-bitstamp.csv` in each script folder; 1,192 trades). These are Bitstamp candles,
NOT TradingView's bars: 5 bars differ from the ones TradingView showed (2024-01-14 00:00 low, 2024-03-09
00:00 low, 2025-02-21 00:00 close, 2025-02-21 04:00 open, and the then-forming 2026-12-25 08:00 bar, which
is left out); volume differs on 219 bars but no script reads volume. On these bars every closed trade of
all five scripts equals TradingView's own trade list as checked 2026-12-25 (we reran and the closed trades
are identical to the run on TradingView's bars). Nothing from TradingView is committed. Sabotage-proven:
a one-tick change to the trailing-stop rounding in `TradingViewFillModel.ToTick` turns three scripts red
(01, 03, 04), and one changed price in an expected list turns that script red. Caveats: the expected lists
are our own output, so the test guards against change, not against being wrong; the open end-of-data
trades are not compared; script 03 trade 263 (the one known difference from TradingView) is recorded at
our value.

**Strategy builder: the clock, entries with no stop, the opposite side, 2026-12-25.** No window yet,
so nothing here can be met by a user today. Built by a Sonnet agent, reviewed by Claude (ten
sabotages, all red; one fix: clearing a host's clock went back to the last one used, not the market's). Three of Cody's 14.11 answers.

- **The clock.** `OutlineStrategy` reads trading hours, the day of max daily loss and the day of max
  trades a day on the market's clock: New York for stock, index, options, futures and bonds (daylight
  saving through `TimeZoneInfo.ConvertTimeFromUtc`), UTC otherwise and when no market is known.
  Overnight windows still work. The hours sentence names the clock ("between 09:30 and 16:00 New York
  time", "UTC", or "market time" when said without a run). Caveat: the run takes the market from the
  chart's market type, not from the symbol, and the outline does not record the clock.
- **Entries with no stop run.** Check says "Entry 1: no way out. Add a stop, a target, a trail or an
  exit." and "Entry 1: sized by risk but has no stop." `RiskPlanResolver.ResolveOpen` works out the
  plan with no stop and no invented one; no stop order goes out. The old saved spec still refuses such
  an entry. Beyond the answer, the builder made a risk-multiple target, a breakeven and an ATR trail
  with no stop into Check problems, and let a stop-only entry (no targets) run.
- **The opposite side follows the run's reverse setting.** The "reverse on opposite" exit kind is
  removed. With reverse on (the default) the broker closes and reopens; with it off the entry is
  skipped with a note.
- **Tests.** New: New York stock hours across the March and November changes, other exchange markets,
  crypto and forex on UTC, overnight hours, trades a day and the daily-loss day on both clocks, a
  target-only entry (also through the backtester), an exit-after-bars-only entry, a stop-only entry,
  the resolver with no stop, ToSpec refusing, the sentences, the Check problems. All 18 builder golden
  cases still give identical trades.
- **Sabotages.** 21 rules broken one at a time and each went red (1 to 10 tests) except one: the
  `hasStop &&` guard before the reward-to-risk gate in the resolver survives, because with no stop the
  ratio is NaN and a NaN never fails the gate. It is a safety guard, not a behaviour.

**Strategy builder: three fixes after piece 2, 2026-12-25.** No window yet; the summary export
wording is the one change a user can meet today. Built partly by a Sonnet agent, reviewed by Claude.

- **Targets set past 100 percent.** Claude told Cody that today's builder makes a fourth target close
  nothing (each new target 34 percent, 136 in all). That was wrong: Add target gives 33 percent, and
  `RiskPlanResolver` already scales a ladder that adds up to more than the whole position to its
  shares, so four targets close about 25 percent each (run through today's spec path by the agent:
  25.56, 24.81, 24.81 and 24.81 of 100). What WAS wrong is what was said: piece 2's Check called it a
  problem and the sentences said "33 percent". The scaling is now one helper,
  `RiskPlanResolver.ClosedShares`, used by the run, the outline sentences ("4 targets at 1, 2, 3 and
  4 R, set to 133 percent in all, so each closes its share: 25.6, 24.8, 24.8 and 24.8 percent.") and
  the exported summary, which now adds the same shares. The Check is gone.
- **Wait after a loss** was one bar short with bar-close fills (an entry filled 2 whole bars after
  the loss with a wait of 3). Now N whole bars pass in both fill modes; pinned to bar numbers. Bar-close
  fills cannot be chosen for an outline yet; the rule is ready for when they can.
- **Percent of equity** in the outline now sizes exactly as the Pine path does under the TradingView
  rules (open profit included, marked at the signal close, floored to six decimals), through one shared
  function, `TradingViewSizing.PercentOfEquityQuantity`. Under the Terminal rules both still use
  closed-trade equity.
- 12 new tests; sabotages by the agent (6, one survived at first and got two tests) and by Claude (2:
  the share rule, red in the run-side test and both new sentence tests; the wait rule, 4 red).
- **Caveats.** The live position manager uses the same resolver but was not run with an over-100 ladder.
  The outline has no tick size or commission setting yet, so its TradingView sizing was not checked with
  either. `AccessibilityReviewRound3And4Tests.A_search_count_is_not_said_after_the_dialog_closes` failed
  once in a wide parallel run and passed twice alone (a load flake, seen once).

**Strategy builder, step 5 piece 2: the outline runs as orders, 2026-12-25.** No window yet; nothing a
user can hear, and today's strategies run exactly as before. Built by a Sonnet agent, reviewed by Claude.

- The outline can now hold: trading hours, a maximum daily loss, a drawdown halt, a wait after a losing
  trade, a maximum number of trades a day; limit, stop and stop-limit entries priced by an offset from
  the signal close (percent or ATR) with an optional cancel time; exits after N bars, on a condition, and
  reversing on the other side's signal; a trail with its own ATR numbers; a size as a percent of equity;
  several numbered entries; the pyramiding limit and the fill rules. Each has its sentence ("limit order
  2 percent below the signal close", "after a losing trade, wait 5 bars before entering again.") and its
  checks by place.
- `OutlineStrategy` runs an outline through the step 4 orders (entries, brackets per entry, closes,
  cancels). Limits work by not entering, and each refusal is counted in the run's notes.
- An outline made from each of the 18 builder strategies in the golden trade tests gives the same trades,
  every field, as today's path. A sabotage that made every target close the whole position turned 3 of
  them red.
- The backtester hands an outline the run's reverse and same-side settings and adds its notes; nothing
  else in it changed.
- 79 new tests; 23 sabotages by the agent (6 survived at first and got new tests) and one by Claude.
- **Caveats.** Seventeen choices the design did not settle were made by the builder and are listed in the
  strategy design section 14.10 for Cody; two are open questions in TODO (hours and the daily-loss day are
  on UTC; an entry without a stop passes Check but is not run). `OutlineStrategy` has no setup events,
  speech, higher-timeframe warm-up or live path yet. The wait after a loss may be one bar off with
  bar-close fills; not checked. (A "targets more than 100 percent" check added here was
  wrong and is gone; see the next entry.)

**Strategy builder, step 5 piece 1: sentences and Check, 2026-12-25.** No window yet; nothing a user
can hear. Built by a Sonnet agent, reviewed by Claude.

- The outline (the builder's new form) now holds everything a saved strategy holds: default size,
  notional equity, each entry's size, order and trigger, its exits (stop, targets, breakeven or trail
  after target 1) and the reward-to-risk limit. Migration fills them; turning an outline back into
  today's form gives the same strategy (the equivalence tests and the strategy goldens are unchanged).
- `OutlineSentences` reads every line as its sentence, as decided in the strategy design section 14:
  the summary, every condition kind, entries ("Entry 1: when Long setup, go long, risking 0.5 percent
  of equity, market, at the next bar's open."), exits ("4 targets of 25 percent each, at 1, 2, 3 and 4
  R"), limits and properties; "Problem." on a line with a problem; a longer detail for Space with
  "Used by". Today's fixed-risk size reads "risking 1 percent of equity", since it is risk to the stop.
- Signals read by the names the builder already uses ("Price close crosses below SMA (period 50)").
  The naming moved from `ConditionTreeEditor.razor` to `SignalLineNames` in Core, so both say the same;
  the builder's rows are unchanged (a bUnit test compares them).
- Check names each problem by its place, and gained: no entries, no name, a repeated name (ignoring
  case), an entry with no condition or a missing one, no size, targets out of order ("Entry 1, exit 2:
  target 2 is below target 1."), a reward-to-risk limit of zero or less.
- 91 new tests; 43 sabotages by the agent and one by Claude (the circle check), all red.
- **Caveats.** The model cannot yet hold the other limits, limit or stop entries, exits on a condition
  or after N bars, reverse, percent-of-equity size or more than one entry (TODO). The timeframe wording
  " on the daily chart" was not reviewed.

**Update window: two guards that would have failed CI, 2026-12-25.** Found by a wide filtered test run
before any push. The update window opens on its heading (the accessibility review's change of
2026-12-24), but the focus contract still expected Download update; it now expects the heading. The
button shown while a download runs was named only "Close window", which the generic-name guard refuses;
it is now "Close update window" (accessibility lead's choice: visible text, no extra label; the
download-continues sentence is already said and shown). Manual updated. Not heard.

**Pine strategies checked against TradingView's own trade lists, 2026-12-25.** Claude captured the
Strategy Tester's report for the five conformance scripts, and two probe scripts, from Cody's TradingView
session (no CSV export was needed), together with the 6537 bars TradingView used (`BITSTAMP:BTCUSD`, 4 hour,
2024-01-01 to 2026-12-25). Our `pine-strategy --rules tradingview` run on those bars was compared trade by
trade. Before: only scripts 1 and 3 had the same trades, and no script agreed on prices, quantities or
profit; script 4 was two trades short and script 5 had 123 trades to TradingView's 71.

- **Fixed (TradingView rules only; the Terminal rules are unchanged):**
  - Prices sit on the symbol's tick: market, gap, limit and target fills to the nearest tick; a resting
    stop against the trader (buy stop up, sell stop down, trailing stops too), which also decides whether
    the bar reached it.
  - Percent-of-equity size comes from the bar the order was given on: equity with open profit at its
    close, less a cash commission, over that close on the tick, rounded down to six decimals.
  - `margin_long` and `margin_short` (0 or 100) are read; at 100 an entry the account cannot pay for is
    not opened. v6 defaults to 100, older versions to 0 (shown by a v5 probe run both ways).
  - A trade carries its entry's commission as well as its exit's, and a per-order close shared by several
    entries is split by quantity (script 1's net profit was -93.73 against TradingView's -304.26).
  - Both market orders of an OCA cancel group fill, the second reversing the first.
  - Exit rows are named as TradingView names them: an exit by its comment, a close with no comment
    "Close entry(s) order <id>". The close's default comment changed for Pine scripts under both rules.
- **Result:** every closed trade agrees on every field (ids, times, prices, quantity, commission,
  profit) except one of 1,390. Scripts 1 and 5 agree on all trades. The only other differences are trades
  TradingView still held at capture, which it values at the live price. Each folder in
  `Fixtures/PineStrategyConformance/` now holds our run (`ours-tradingview-rules.csv`) and a one-line
  `comparison.txt`. No TradingView data is committed.
- **Tests and sabotages:** sizing and margin, and commission, ticks and labels, were built
  by two Sonnet agents with their own sabotages; Claude's eight sabotages on the commission work left three
  green (the Pine mintick hand-over, the reversal split, a short's trail). A third Sonnet agent added 26
  tests for those three and for Claude's last three rules (stop ticks against the trader and the reach
  they decide, sizing from the rounded close, exit label); its 16 sabotages and Claude's floor-to-round
  sabotage all went red. Goldens byte-identical.
- **Caveats.** Margin is 0 or 100 only (other values are refused, as before). One trail exit, entered and
  left within one bar, is a tick apart and not explained. A short's trail rounding, the reversal split and
  `close_all`'s label are mirrors of what was seen, not seen. The comparison cannot be rerun from the repo
  because the bars came from TradingView (TODO).

**A stop given again keeps what it earned, 2026-12-25.** The 2026-12-24 trail fix (`KeepRunningTrail`) left
two cases unchecked; both were real. An exit given again under the same id rebuilt its leg from the order,
so (a) an ATR trail lost its ratchet and went back to the order's stop (or to none), and (b) a stop moved
to break-even by the first target went back to the original stop, and a later target could then pull an
ATR-trailed stop back to the entry. C# strategies and Pine scripts that resend their exits every bar hit
both.

- **Fixed:** `SimulatedBroker.KeepEarnedStop`: the same order again (same stop price or distance, same
  trail, same after-target rule) keeps its moved state and tightens toward the stop it had earned. Any
  different level is a new order and starts fresh, which is what a signal strategy's new signal means
  (unchanged). Both rule sets.
- **Tests:** `StrategyExitReissueTests`, seven hand-built cases; four were red before the fix. Sabotages:
  six mutations red (removing the call turned five red; Claude repeated that one on the merged branch).
  One equivalent mutant survives. The golden trades did not move.
- **Caveats.** "The same ATR trail" means the same multiple and period; a changed multiple restarts it, a
  choice, not something TradingView documents. A filled target given again is created again (seen in the
  code, not changed). The signal path was read, not run through a real `ITradingStrategy`.

**The rest of the manual checked, and the Custom Script tab gated, 2026-12-25.** The ten items the
2026-12-24 pass left unchecked were read in the code (a Sonnet agent, each verdict spot-checked by Claude).

- **Corrected:** the Backtest tab now lists every field with its default (capital 10000, commission 0.1,
  slippage 0.05, spread 0, funding 0 every 8 hours, borrow 0, warm-up 200), its buttons and the result
  labels. The Alerts form has no repeat or cooldown control (the manual said it had), and the quickstart
  no longer offers a point-of-control alert target (the form has Price, Candle and Indicator). The Pine
  colour words are explained (Pine's 17 named colours by name, any other by hue). The volume profile
  pitches are given (880, 440, 330, 220, 165, 110 Hz) with the node rules (130 percent and 40 percent of the
  average bin). The quickstart's mouse list gains swipe, drag and a focused drawing's menu. The pattern
  rate (8.1 to 9.2 percent) now names its source, `docs/CHART_PATTERN_NARRATION.md`, measured before ranges
  were detected.
- **Found right as written:** Monitoring and tray, the Plugins tab, and Appearance (all twelve controls
  preview at once and Cancel puts them back).
- **Fixed in the 2026-12-24 entry's own claim:** it said a Custom Script strategy could be compiled on
  the website and the demo and was refused with a wrong message. It cannot: the whole Strategy Manager is
  desktop-only (`MainLayout.razor` shows it only when `DemoPolicy.AllowStrategies`). The manual now says
  the Strategy Manager is in the desktop app only. The theme editor has 34 colours (3 optional), not 33.
- **Changed (code):** the Custom Script tab and its panel render only when `DemoPolicy.AllowCustomScripts`
  is true, and the arrow keys skip it; the refusal from `RoslynScriptingService` now reads "Custom scripts
  are turned off on this host: compiling your code would run it on the server, so it is only available in
  the desktop app." (it named custom indicators even for strategies). Neither can be reached today, since
  the window is desktop-only; it is a guard. Four bUnit and unit tests, three sabotages each red. The
  accessibility lead passed the tab change.
- **Caveats.** Text checked in code, nothing heard. The pattern rate was not measured again.

**The manual and the quickstart checked against the code, 2026-12-24.** Cody asked for a pass over `docs/USER_MANUAL.md` and `docs/QUICKSTART.md`: the updater, every option, custom indicators, strategies. Ten read-only audits covered the manual in sections plus the quickstart and the change log since 2.15.0; every finding was checked in the code before the text changed. Docs only, no code changed.

- **Added:** a *Settings → Updates* section (the check, the chime, the update window and its buttons, waiting while you type, the desktop notification, the signature check, how each download installs, the after-restart sentences, the Updates tab); the Donate tab; a list of every setting by tab, as the search box knows them; the downloads and which ones update themselves (Platform Support); the Custom Script strategy tab, and how a backtest fills a limit entry and tells the strategy about fills; the Lab tab in the tab list; the AI Analyst's auto-run, Re-analyse and Review setups today; the order book's Announce large orders; the Journal's Clear button and that it is in memory only (2,000 entries); the dead-man's switch pointer under Trading; the context menus saying their names; the error tone; Value Deviation's POC and value-area lines and tier settings; the dossier's Recent news tab, Checks count and Rebuild; where quick trade puts the stop; eight glossary entries (Custom indicator, Day separator, Forming signal, Go bar, Headline, Invert, Market event, Pine Script). Quickstart: custom indicators, I (invert), Narrate indicator signals as they form, the updater bullet.
- **Corrected:** Settings has up to twelve tabs (was nine; nine on the website and demo); Add indicator has a Search box, alphabetical categories (Momentum and Profiles were never dialog categories) and an Add button; Properties can have Inputs and Advanced tabs; the bar-close sentence starts with the chart's name; the 0 key does nothing on the price pane (the quickstart table and `docs/README.md` said it marked the price); order cancel, expiry, partial-fill and replace sentences; the Sized and paper-key refusal sentences; the Order Book tab name; the Narration tab's six event kinds and its Headlines, Pulse and What changed controls; Steel Gray and Braille Optimized in the theme list; the Mac app cannot compile C# (Pine works); mute exceptions (order outcomes follow Event mute includes order outcomes, errors always sound); the volume profile has no "Entering Value Area" speech (removed 584b8115); the object tree's row wording, its Delete button and no Strategy manager button; seven harmonics, not five; the drawing menu's nine items; Pine support (request.*, alert(), drawing objects not supported, alertcondition kept as a hidden muted part, strategies only in the Strategy Lab); C# causality; TalkBack dropped from the quickstart; Linux is not "the recommended build everywhere".
- **Caveats.** Only text was checked, never heard. The Updates section describes 2.19, which is not released. Not checked in the code: the Backtest tab's details, the Alerts form, the Monitoring and tray text, the Plugins text, the 33 theme colours, which Appearance choices preview at once, the Pine colour-speech thresholds, the volume profile pitches, the mouse actions in quickstart section 4, and the 8.1 to 9.2 percent chart-pattern statistics. "Up to twelve" tabs: Plugins also needs a plugin manifest path and Updates needs the updater on.

**Plugins built for 2.18.0 load again, and a release can no longer drop an SDK signature, 2026-12-24.** Cody installed the AssetFeed plugin (v0.1.0, built against the 2.18.0 SDK) and every chart of it said "Chart load failed. Check provider settings." Shown first: calling the plugin's `GetSymbolRenderHints` against main's SDK threw `MissingMethodException` for the 13-parameter `LevelDescriptor` constructor, for all three kinds of symbol (the whole method fails to compile, so even the one with no levels failed). 17ea7eff (Pine outputs B2, not released) gave `LevelDescriptor` a 14th parameter, `Role`; a parameter added to a positional record, even with a default, removes the old constructor and `Deconstruct` from the compiled SDK. A comparison of the 2.18.0 SDK with main found the same break in four records: `LevelDescriptor` (`Role`), `WorkspaceState` (`SayEmojiNamesInScripts`, added in the middle), `BacktestConfig` (`WaitBarsAfterLoss`, `MaxTradesPerDay`, `SameSideSignal`) and `BacktestResult` (`SameSideSignalUsed`, `Notes`). Nothing else of 2.18.0's 6,629 public and protected members was gone.

- `AccessibleTrader.Sdk/Compatibility/ReleasedSignatures.cs` gives the four records back their 2.18.0 constructor and `Deconstruct` (hidden from IntelliSense; the constructor passes the new parameters' defaults). The records are now `partial`. The same AssetFeed DLL, called the same way, returns its render hints for mood, mentions and buzz.
- `SdkReleasedSurfaceTests` checks every member listed in `AccessibleTrader.Tests/Fixtures/SdkSurface/<version>.txt` still exists with the same signature; 2.18.0's list is the first. A second test fails if a list is empty, in another format, or lacks the `LevelDescriptor` line. 7 sabotages red (each old constructor or `Deconstruct` made internal, and the `LevelDescriptor` line taken out of the list). `docs/RELEASING.md` now says to write the new version's list at each release.
- Not checked: Cody's terminal with the rebuilt app (he must rebuild and restart); plugins built against releases before 2.18.0 (no list for them; any break there was already shipped).

**The updater, for 2.19, 2026-12-24.** Branch att-updater, not pushed, not heard. Cody asked for an hourly check of the website, a chime when an update is found whether the browser is open or not, an update window with a Download update button when it is open, a desktop notification when it is closed, and an Updates tab in Settings that downloads, installs and relaunches. Design: `docs/UPDATER_DESIGN.md`.

- **The release job signs a manifest.** `scripts/write_update_manifest.py` lists every .zip and .exe with its SHA-256 and the shipped .NET runtime; `release.yml` signs it with the `UPDATE_SIGNING_KEY` secret (ECDSA P-256), checks the signature against the public key the app carries, and publishes `update-manifest.json` and its `.sig`. Pre-releases get no manifest. Tried locally with the real key; a wrong key and an empty secret both fail the step.
- **Every download but the Mac app knows what it is.** Each carries `app/update-package.json` naming its kind and its release file; the Windows installer installs its own marker. A copy with no marker (run from source) never checks. The release payload check refuses a marker of the wrong kind.
- **The check.** `UpdateChecker` offers a version only when the signed manifest names it, it is newer, it is not a pre-release, and the manifest lists this copy's file. `UpdateService` checks at startup and every hour while "Check for updates automatically" is on (new setting, on by default), records each version before announcing it so it is announced once, and runs one job at a time. Installing checks the website again first: a version that was withdrawn or replaced installs nothing.
- **Installing.** `UpdateInstaller` refuses before downloading when the .NET runtime the new version needs is missing, downloads to a `.part` file, discards anything whose SHA-256 does not match, and unpacks only the zip's `app/` folder into `app.new` (one top folder, no rooted or escaping names, a marker of the same kind), writing `.complete` last. Then, per kind: the Windows installer runs `/VERYSILENT /RELAUNCH`; the Windows folder and Windows browser version start the launcher with `--apply-update <pid>`, which swaps the folders with rollback and replaces itself with the copy the update carried; the Linux and macOS browser versions exit with code 75 and the starter script swaps, replaces itself and starts the new version with `--no-launch`.
- **Who hears it.** `UpdateHub` sends an announcement to the newest open window (the chime and the update window) or, with none, to the process (the chime played as a file and one desktop notification, spoken when it does not land). The server runs this as `UpdateBackgroundService` in Full mode only, never on the demo or the hosted site; the desktop app runs `DesktopUpdateRunner`.
- **The chime** is a new interface earcon, `Update` in the Sound designer (G5, D6, G6). Interface sounds off or Shift+F3 silences it.
- **The update window** (`UpdateDialog`): the heading, "Accessible Trader X is available. You have version Y.", the release notes link, Download update, Not now and Skip version X. Download update asks "Install Accessible Trader X? The terminal will close and open again." in the same window, then speaks progress at 25, 50 and 75 percent on the Interface channel. It waits while a text field has focus, another dialog is open or a key was pressed in the last 2 seconds, says once that it will open, and opens when that clears. Keys are ignored for 400 ms after it opens. Escape steps back from the question, then means Not now. Focus starts on the heading, so a key still on its way lands on nothing and the title and version are read first, and goes back where it was on close. After a failed install, Download update is described by the failure sentence (`update-failure`). On the Mac app the button opens the download page.
- **After the restart.** The version is recorded in `update-state.json` before the hand-over starts. At the next start `UpdateRules.Started` compares it with the version running: the same gives "Accessible Trader X is installed."; older gives "The update to version X did not finish. Version Y is still installed. Choose Download update to try again." (the launcher or starter put the old one back); newer says nothing. The first window to open says it once on the Interface channel. A hand-over that started nothing forgets the record; one where the terminal did not close keeps it, because the launcher is still waiting.
- **The open tab reloads after the restart.** The new server starts without opening a browser, and a Blazor circuit cannot reconnect to a new process, so the old tab used to end at "session ended". `/healthz` now sends an `X-Terminal-Version` header and the page carries a `terminal-version` meta (`TerminalVersion`); while the connection is down, `reconnect.js` asks `/healthz` every 3 seconds, and when the version differs it says "Updated to version X. Reloading." in the assertive reconnect region and reloads 4 seconds later (raised from 1.5 by the accessibility review so a screen reader finishes the sentence). An error response never reloads; a page with no version never asks. This applies to the hosted site too: a deploy of a new version reloads open tabs. Tested in Node (11 tests, 14 now) and with the real server (the header and the meta name the same version); seen across the local update run below (the tab reloaded 6 to 8 seconds after Install now).
- **A full disk** now says "There is not enough free disk space for the update. Nothing was installed. Free some space, then choose Download update to try again." instead of the network sentence (while downloading) or the damaged-download sentence (while unpacking). It is recognised from the exception's HResult: ENOSPC on Linux and macOS, checked against the real exception by writing to `/dev/full`; the two Windows codes come from the .NET source and were not seen on Windows. The unpacking case is tested with a stand-in unpack step that throws that error, and the half-unpacked folder is removed.
- **Settings > Updates** (F12, last before About, hidden on the demo, the hosted site and any copy without the updater): the version and download, the last check, Check now, the available version with its notes link, Download and install with the same question (Install now is held while other Settings changes are unsaved, with the reason), Skip version or Stop skipping, the automatic check checkbox, and the privacy sentence. The settings search finds the tab and its two controls. Viewing the tab counts as Not now for the startup window. Check now and Download and install are dimmed (`aria-disabled`) while a check or download runs, and pressing one then says why: "A check is already running." or "A download is already running." After a failure, Download and install is described by the failure line.
- **Tests.** About 150 test methods across the manifest, signature (including an openssl-made signature), rules, installer, launcher swap, starter scripts under sh and bash --posix, hub, server head, window and tab; every guard sabotaged, all red (survivors got tests or were dead code removed). Two accessibility-lead reviews of the design and one of the window and tab; must-fixes done.
- **A real update, run locally (`tools/update-e2e/run.sh`).** Builds 2.19.0 and 2.19.1 from the committed source with a throwaway signing key, installs the first in a test HOME, and has a headless tab press Download update and Install now. It passes when the new server answers as 2.19.1, the tab reloads itself in under 30 seconds without saying its session ended, and "Accessible Trader 2.19.1 is installed." is said once (through a test speech-dispatcher voice that writes each sentence to a file and takes a second per sentence, so an interrupted one is missing). Silent on the desktop. `docs/RELEASING.md` now runs it before every tag. Its first runs found four defects:
  - **Every stop with a tab open took 30 seconds**, not only an update's: Exit, Ctrl+C, the tray's Quit. SignalR closes the tab's session when the stop begins, the tab reconnects at once while Kestrel still listens, and Kestrel waits for that session until the 30 second shutdown timeout. `RefuseWhileStopping` answers 503 to every request once the stop has begun: 30.2 s became 0.20 s on a built WebHost with a headless tab, measured twice. The first fix (c37d8abe, `SocketsCloseOnStop`, aborting open websockets) never ran in the real server: `IsWebSocketRequest` is false in app-level middleware because SignalR adds the websocket feature inside its endpoint, and its tests passed only on a fake feature; it was replaced (3d660254). Guards: a real Kestrel server with a client that reconnects as soon as its session drops (hangs to the 10 s timeout without the check), a test that `/_blazor/negotiate` gets 503 after `StopApplication` in the full app, and a unit test that requests before the stop go through; 3 of 3 sabotages red.
  - **"The terminal did not close" was said during a good update**: its own 30 second timer raced the slow stop. It now waits longer than the host's shutdown timeout.
  - **"Accessible Trader 2.19.1 is installed." was cut off** by the missing-API-key sentence ("Alpaca: This provider needs an API key ..."), which the terminal says unasked at startup and which was an interrupt. It no longer interrupts.
  - **The old tab said "Your session ended ... Press the Reload the terminal button"** 1.7 s after Install now, then "Updated to version 2.19.1. Reloading." 2 s later: the new server rejected the old session before the next version poll. On a rejected session the tab now asks `/healthz` first and says only the update when it is one; the question gives up after 2 seconds, so a hung answer still gets the session sentence (the accessibility lead's review). 3 Node tests added; sabotages red.
  - Also: `packaging/webhost/package.sh` left 165 MB in `/tmp` per package when run outside CI (seven local runs filled an 8 GB tmpfs). It now removes its own temp folder; CI's `RUNNER_TEMP` path is unchanged.
  - **Explained 2026-12-25 (see the entry at the top):** in one run of five the update window never opened in the tab, although the check had found 2.19.1. A check that started while the tab was still attaching used up the tab's startup offer; fixed and pinned by a test. That run's logs were gone, so the match is by sequence, not proven.
- **Caveats.** Nothing has updated from one real release to another; that needs a 2.19 out. The local run above covers the Linux browser download only, with Chromium and no screen reader: Windows (installer and folder), the Mac app and Orca were not run. The Mac app only opens the download page (sandboxed, unsigned, never run on a Mac). The Windows tray quit compiles only on Windows CI. Not verified: that the page reports hidden when the desktop window is in the tray; that startup speech delays the window (it does not wait for it); that the session survives the restart as the confirm sentence says. The chime ignores F2. Settings knows it has unsaved changes from the `input` event (a wrapper `@onchange` was tried first and never fires, because Blazor does not bubble `change`), so settings changed by buttons (theme apply, key rebinding) do not hold Install now. A full disk while unpacking is tested only with a stand-in unpack step. A launcher that will not start already had its sentence (`UpdateHandOver.NotStarted`), and so did a starter from before 2.19 (the version goes in at the next start with the starter).

**Pine strategies on the shared strategy contract, 2026-12-24.** Built the Pine side of step 4 of `docs/STRATEGY_DESIGN.md`: declaration to properties, `strategy.*` orders and reads, a runnable strategy, and a Lab command to compare with TradingView later.

- **Declaration to properties.** `PineStrategyDeclaration` reads the `strategy()` arguments into `StrategyProperties`. It maps capital, default size type and value, pyramiding, commission kind and value (percent divided by 100), slippage ticks times the symbol tick size, and orders on bar close. It refuses `calc_on_every_tick`, `calc_on_order_fills`, `use_bar_magnifier`, `close_entries_rule` "ANY", a non-zero `backtest_fill_limits_assumption`, and margin values other than 0 or 100, each with a sentence naming the argument. Display arguments are ignored.
- **Orders and reads.** Runtime builtins map `strategy.entry`, `strategy.exit`, `strategy.close`, `strategy.close_all`, `strategy.cancel` and `strategy.cancel_all` to `IStrategyContext`. A false `when` does nothing. Exit prices and tick distances, trail fields, portion, quantity and from entry are mapped. `strategy.close` and `close_all` refuse `immediately = true` at check time. The `strategy.*` variables read the context as of the bar being run, equity includes open profit, net profit subtracts capital, drawdown and runup are tracked from equity at each bar close, and open and closed trade fields return na when the index is out of range. Every other `strategy.*` name is refused by name at check time with a sentence saying it is not available yet.
- **Runnable and command.** `PineStrategy` implements `IRunnableStrategy`. `Create` returns the strategy or the list of bind errors and refusals, and never runs a refused script. A runtime error stops further orders and is kept as a note. `StrategyLab pine-strategy --script <file.pine> --snapshot <bars.json> [--rules terminal|tradingview] [--mintick <x>]` prints the properties, refusals and trades as CSV. `--rules tradingview` runs the broker on the TradingView fill model (wired once the step 4 broker landed; it refused before).
- **Tests.** Declaration mappings and refusals, order and read mapping against a recording fake context, end to end through `StrategyRunner` and `SimulatedBroker` for market, limit and stop entries plus close, close_all and exits with one stop or one profit price, and the command arguments and one run.
- **End to end over the step 4 broker.** `PineStrategyEndToEndTests` (14 tests) runs Pine scripts through the new broker: pyramiding 2 with one id (the third skipped), a bracket in ticks measured from the fill, one bar reaching both legs under each rule set (TradingView's path takes the nearer extreme, the Terminal rules take the stop), a trail activated by trail_points and offset by trail_offset, stop-limit entries filling on the firing bar and resting as a limit after it, OCA cancel and reduce, an exit given while its entry waits, the three commission kinds on both fills, and strategy.close of one entry of two. Each expected number is worked by hand from the test's bars. 16 sabotages in the Pine runtime, the declaration and the broker all went red; the stop-limit flag survived the first set and the resting-limit test was added for it.
- **`syminfo.mintick` was na whenever the tick size came only as the run's tick (the app and StrategyLab both pass it that way).** It read the symbol's field only, which neither fills. A distance written the portable way, `profit=1500 / syminfo.mintick`, was then na, and Pine drops an na argument, so the exit or trail vanished without a word. Found by running the TradingView conformance trail script on Bitstamp BTC 4h: one trade in nine years. `PineRuntimeOptions.KnownMinTick` is now the one rule (the run's tick, else the symbol's) that `syminfo.mintick` and every argument in ticks read, so `x / syminfo.mintick` comes back as `x`. Also affects Pine indicators on a chart that read `syminfo.mintick`. Two tests; both sabotages (the old read, the priority swapped) red.
- **A trail given again with the same id started over every bar.** Pine scripts call `strategy.exit` on every bar; each call replaced the broker's exit leg, and the new leg's trail started unactivated with the fill price as its best. Under the Terminal rules, where the stop moves at the bar's end, the trail never fired; the TradingView path hid it only when one bar both activated and crossed it. Shown red first (a trail given every bar ran to the end of the data). Now a replaced leg on an open entry keeps a trail that has started: its best price and the stop it reached. Three sabotages red. Not checked: whether TradingView keeps the best price when the trail's own arguments change between calls (ours keeps it), and the same question for an ATR trail or a stop moved after a target, which a C# strategy could give again by id (not shown to be wrong, not fixed).
- **TradingView conformance scripts.** Five original scripts in `AccessibleTrader.Tests/Fixtures/PineStrategyConformance/` for Cody to run on TradingView and export trade lists: brackets in ticks with reversals and percent commission, pyramiding 3 on one id with percent-of-equity sizing and a close with no comment, a trail with a loss and commission per contract, a stop-limit breakout pair in a cancel group, and a v6 script with no size arguments. Distances are written as `dollars / syminfo.mintick` so they do not depend on the symbol's tick. All five run on Bitstamp BTC 4h under both rule sets (774, 1144, 549 and 565, 519 and 520, 333 trades). A guard test loads each with nothing refused (sabotaged red with a refused `strategy.risk` call).
- **Caveats.** Supported `strategy.*` constants are limited to the long and short direction, size modes, commission kinds and OCA kinds. `strategy.opentrades.profit` and `strategy.opentrades.*` fields without a contract counterpart are worked out from the bar close and the open trade. The defaults follow the script's version: a v6 script with no size arguments trades 100 percent of equity from capital 100000 (TradingView's v6 reference), a v5 or older script trades 1 unit from capital 1000000 (the v5 reference). Neither is checked against a TradingView trade list yet. A closed trade's commission and profit carry the entry's share and the exit's (fixed on the broker side in step 4).
- **Checks.** Built by DeepSeek V4.1 Flash; its 17 sabotages all went red. Claude's review ran 17 more: 15 red, 2 survived (an open short's profit sign, an indicator reading a `strategy.*` value), so tests were added for both and they now go red. Claude also found the v5 capital and size defaults applied to v6 scripts (the handoff's own mistake) and fixed it, with 2 more sabotages red.

### Strategy step 4: the broker takes every order kind, and the TradingView fill model
- The contract first (`AccessibleTrader.Sdk/Strategies`): `OcaType` (Cancel or Reduce) on entries; `ExitOrder` takes profit and loss distances, a quantity, and the bracket, ladder rung and protective-stop shapes, and its after-first-target move defaults to none; `TrailSpec` takes an activation distance; `CloseOrder` takes `FromEntry` and a quantity; `TradeInfo` carries commission, bar indexes, entry and exit ids and comments; `IStrategyContext.OpenProfit`. A repeated entry id adds a second open entry within the pyramiding limit, as TradingView does; the design doc's earlier rule ("a repeated id adds nothing") was wrong and is corrected in `docs/STRATEGY_DESIGN.md` 7.1 and 7.2.
- The simulated broker now handles stop-limit entries, pyramiding up to the limit (a skipped entry says "Entry N was skipped: pyramiding limit L"), reversal at one fill, exits per entry (price beats distance, quantity beats portion, portion of the initial quantity capped at what is left, trails with activation and offset, ATR trail), CloseOrder, CancelOrder, OCA Cancel and Reduce, CloseAll, risk-to-stop sizing and fill on bar close. Exits given after their entry is open now attach to it (a late-attached exit never fired in an early draft; found by test and fixed).
- Closed trades carry their pro-rata share of the entry commission: `TradeInfo.Pnl` is net of it and `Commission` is entry share plus exit. Equity is unchanged. No golden moved.
- `StrategyProperties.FillRules` picks Terminal (default) or TradingView: bar path open, nearer extreme, other extreme, close; slippage in price units; no spread or carry; the result reports the rules used.
- C# strategies that implement `IRunnableStrategy` compile and run through the runner on the in-process development path; the sandboxed worker refuses them with a reason. Their orders are not look-ahead checked yet.
- Tests: 90 step 4 tests: hand-bar tests with the expected trades worked out beside each, 18 seeded property cases and 2 script tests among them. 46 sabotages in all: 32 mine, then 11 survivors found by an independent review (limit entry slippage under TradingView, trail ratchet at path vertices, percent-of-equity divisor, trail-offset risk distance, close from one entry, partial close beside an entry, trail activation direction long and short, no-activation trail stop, exit-group copies, reduce on a fixed-quantity sibling, open-trade commission share), all now pinned and red under their sabotage.
- Not verified against TradingView: percent-of-equity sizing uses realized equity (capital plus closed profit minus entry commissions), without open profit; TradingView's strategy.equity includes open profit, so a pyramided add can size differently there.


**Higher-timeframe leaves with no timeframe service, 2026-12-24.** Local main, not pushed, not heard. Decision 9 of `docs/STRATEGY_DESIGN.md`, done after step 3 as its own change.

- **The defect.** With no timeframe service (only the Strategy Lab builds the evaluator that way; the app always gives it one), a leaf on another timeframe, such as "1d close above X" on a 5m chart, read the CHART's series and tested the 5m close. It was left in 2026-10 so Lab results would not move.
- **The fix.** `ConditionEvaluator.EvaluateLeaf` now makes such a leaf false and records why on `LastDegradation` ("nothing here can load 1d data for ..."), as the crossed-line path already did. A leaf on the chart's own timeframe still reads the chart.
- **Lab numbers before and after: none moved.** All 10 catalogue specs were run with `StrategyLab run` on `bitstamp_BTC_USDT_1d` and `bitstamp_BTC_USDT_4h`, built from main before the change and from the branch after it: all 20 reports and their trade CSVs are identical. The reason: no catalogue spec names a timeframe in its conditions, and the Lab runs catalogue specs only. `No_lab_catalogue_spec_names_a_timeframe_in_its_conditions` pins that, so a spec added with one is named before anyone reads a Lab result for it.
- **Tests and sabotages.** Three tests in `ConditionEvaluatorHtfTests`. Four sabotages, each red: the fix removed, the same-timeframe exception dropped, no reason recorded, a catalogue spec given a 1w leaf. The wide filter (strategies, conditions, alerts, Lab, docs, timeframes) passed 2557 before the tests were added; no existing test had pinned the old behaviour.
- **Caveat.** The Lab still cannot test a higher-timeframe leaf; it is now false there instead of wrong.

**Strategy design step 3, phase 2: gaps A and B, the gates, the live refusal, 2026-12-24.** Merged to local main, not pushed, not heard. Three golden cases changed on purpose and were regenerated after Cody saw the list and said yes (below).

- **Gap B: a strategy is told about its fills.** The runner calls `OnOrderFilled` for every fill, in order (a reversal's close first, then its entry), before the strategy's next `OnBar`. Live: `StrategyEngine` subscribes to `OrderFilledEvent` and routes each fill to the instance that placed the order (entry orders it placed itself, managed exits through the new `IStrategyPositionManager.ExitOrderPlaced` event, a default no-op member so the hand-written fakes still compile). A fill published before `PlaceOrderAsync` returns its id is kept (at most 64 orders, 16 fills each) and delivered when the owner is registered. This changes Kelly sizing for any strategy built on `BaseStrategy`: `Telling_a_strategy_about_its_fills_changes_what_the_Kelly_sizer_stakes` shows the sizes of one strategy told about its fills against the same strategy deaf to them (the first three trades match, later ones differ). No golden case shows it because the golden strategies' `OnOrderFilled` is empty and their metrics are fixed.
- **Gap A: a limit signal rests.** `StrategyBacktester` turns the limit flag on. A limit fills when the bar touches it (a low or high exactly at the limit counts), at the limit, or at the open when the bar opens through it. It pays commission only: no slippage and no spread. A stop entry waits for the high or low to reach it, then fills like a market order (slippage and half the spread, the open if the bar gaps through it). A resting entry is not stopped out on the bar it filled on. A waiting entry is replaced by the next signal; while a position is open it is dropped with a note. Stop-limit entries are refused with a note until step 4. The two gap A tests are unskipped.
- **Live refuses a pyramiding limit above 1 in Auto mode.** `StrategyEngine.PyramidingRefusal` reads `IRunnableStrategy.Properties.PyramidingLimit`. `AddStrategy` starts the strategy in Suggestion mode instead and says "<name> adds up to 3 entries. Adding to a position is not available live yet, so it cannot run in Auto mode. Suggestion mode still works." (Info type, so a startup restore does not take the Critical channel). `SetExecutionMode(Auto)` is refused the same way and `ExecuteSignalAsync` places nothing as a last line. The limit is never lowered. No existing live strategy states a limit, so nothing running today is affected.
- **The two gates and the same-side rule.** Wait after a loss and max trades a day live in `StrategyRunner`, so they are the same code for any caller. They flow from `BacktestConfig`. `SameSideSignal` flows the same way and the result records which was used. Live does NOT go through the runner in step 3: it keeps its own path and has no gates and no wait-after-loss yet, and its same-side rule stays re-arm. Moving live onto the runner is step 6.
- **Results say stops are not resting.** Every result carries the note that live stops and targets are sent at bar close, not left resting at the venue.
- **Tests.** `AccessibleTrader.Tests/StrategyStep3Tests.cs` (22 tests): limit touch, gap fill, limit cost, stop entry, same-side both ways, both gates, Kelly, live refusal, and five that pin rules kept from the old loop (ladder fractions, stop first, entry-bar stop, exit slippage, carry).
- **Golden cases that moved on purpose (regenerated with Cody's yes, 2026-12-24).** Exactly three of 25: `plain_limit_order`, `sizer_kelly`, `sizer_risk_percent`. All three use the limit-order strategy, so the cause is gap A in every case; gap B moves none. The first trade, before and after: entry price 38994.42747 becomes 38934.80622 (the old fill was the next open plus slippage, the new one is the limit or a better open with no slippage), pnl -320.27 becomes -260.65 for quantity 1 in `plain_limit_order`, -82.26 becomes -66.94 in `sizer_kelly`, -33.54 becomes -27.30 in `sizer_risk_percent`. Trades 6 and 8 also fill on a later bar (entry time and bars in trade change). All nine trades remain in each case. In the two sizer cases the quantities after trade 0 change as well, because the sizers read equity and equity changed; that is a knock-on of gap A, not of gap B. Regenerating with `ATT_REGENERATE_STRATEGY_GOLDEN=1` rewrote only those three files; the other 22 came out byte for byte the same. After it the wide run is 1947 passed, 0 failed.
- **Sabotages (each turned a named test red, then restored and compared identical).** `CloseQuantity` rounding: `A_ladder_closes_exact_fractions_of_the_initial_quantity`. Stop first flipped to target first: `When_one_bar_reaches_both_the_stop_and_a_target_the_stop_wins_the_whole_position`. Exit slippage dropped: `An_exit_pays_slippage_against_the_trader` and five older cost tests. Carry skipped: `Holding_a_position_costs_the_carry_for_the_interval` and nine `BacktestCarryCost`/drawdown tests. Entry-bar stop check dropped: `A_market_entry_can_be_stopped_out_on_the_bar_it_filled_on`. Limit on cross instead of touch: `A_limit_buy_the_low_only_touches_fills_at_the_limit` and the sell twin. Limit charged spread and slippage: `A_limit_fill_pays_no_slippage_and_no_spread` and `A_limit_fill_pays_commission_on_the_price_it_filled_at`. `OnOrderFilled` not called in the backtest: `B_a_strategy_run_by_the_backtester_is_told_about_its_fill`. Not called live: `B_a_strategy_run_live_by_the_engine_is_told_about_its_fill`. Same-side ignored: `A_same_side_signal_adds_nothing_when_the_rule_is_rearm_only`. Wait gate removed: `The_wait_after_a_loss_gate_skips_entries_for_that_many_bars`. Max-a-day gate removed: `The_max_trades_a_day_gate_stops_new_entries_for_the_rest_of_the_day`. Live refusal removed: `Live_refuses_Auto_for_a_pyramiding_limit_above_one_and_says_the_number` and its twin. None survived.
- **Caveats.** `StrategyEngine` routes a fill only for orders it saw placed in this run; a fill for an order placed before a restart is not delivered. Managed-exit fills reach the strategy only when the position manager places the exit through its own path. Wide run: 1853 passed, 1 failed (the golden case, on purpose), 0 skipped. `PineRuntimeRollbackTests` and `PineLibraryTaRollbackTests` failed once each in an earlier wide run and passed alone (load flakes).
- **Review fixes.** The golden test now lists every case that differs instead of stopping at the first. Turning the limit fix off makes all 25 cases match again even with fill notices on, so gap A alone moves the three. Seven more sabotages on `TerminalFillModel`: four went red at once (gap through a limit, stop entry slippage, stop entry gap, limit sell touch); three survived (per-order commission, per-unit commission, slippage in price units) because no strategy sets those yet, so `StrategyFillModelUnitTests.cs` (5 tests) now pins them and all three go red. `StrategyEngine` and `StrategyPositionManager` no longer record the venue's raw reply as an order id when the venue returns none; such a fill is simply not routed. Wide run after the fixes: 1858 passed, 1 failed (the golden case, on purpose).
- **Not routed yet.** A protective stop or target that fires at the venue (`StopHitEvent`, `TakeProfitHitEvent`) does not reach `OnOrderFilled`; only fills that arrive as `OrderFilledEvent` do.

**Strategy design step 3, phase 1: the runner and the simulated broker, 2026-12-24.** Merged to local main, not pushed, not heard. No behaviour change: all 25 golden cases pass unchanged and `git diff --stat -- AccessibleTrader.Tests/Fixtures/StrategyGolden` is empty.

- **New contracts** in `AccessibleTrader.Sdk/Strategies`: `EntryOrder`, `ExitOrder`, `CloseOrder`, `CancelOrder`, `TrailSpec`, `IStrategyContext`, `IRunnableStrategy`, `StrategyMarket`, `FillInfo`, `TradeInfo`, `StrategyProperties` (with `CommissionKind` and `SlippageUnit` from the start), `StrategyResult` and `TradeRecord`. Two small additions to section 4 of the design: `ExitOrder.AfterFirstTarget` (what the stop does after the first target) and `CloseOrder.Reason`.
- **New in Core** (`AccessibleTrader.Core/Strategies/Runner`): `IStrategyBroker`, `IFillModel`, `TerminalFillModel`, `SimulatedBroker`, `StrategyRunner`, `RunnerMetrics` and `SignalStrategyAdapter`. The broker is the old backtest loop's position, exit, carry and equity code moved over with its arithmetic in the same order.
- **`StrategyBacktester.Run` is a thin driver** over the runner. Its public surface is the same. It still does the cache clears, the Heikin-Ashi and brick guards, the date filter, the indicator-cache and profile replay per bar, and builds the speech string. `CarryCostForInterval` gained a `CarryTerms` overload; the `BacktestConfig` one calls it.
- **Public API additions** (optional trailing parameters): `BacktestConfig.WaitBarsAfterLoss`, `MaxTradesPerDay`, `SameSideSignal`; `BacktestResult.SameSideSignalUsed` and `Notes`. Nothing a plugin calls changed.
- **Causality probe** now drives each script strategy through the adapter and the runner, and still compares the signals it returns bar by bar.
- **A guard test follows the code**: `The_replay_and_the_live_walk_share_one_set_of_exit_rules` read `StrategyBacktester.cs` for the `ManagedExitRules` calls; the replay's exits now live in `SimulatedBroker.cs` and the ladder in `SignalStrategyAdapter.cs`, so it reads those.

**Strategy outline model and migration, 2026-12-24.** New files only, under `AccessibleTrader.Core/Strategies/Outline/` and tests under `AccessibleTrader.Tests/StrategyOutline/`. Nothing uses the outline yet: no UI, storage, runner, backtester or existing evaluator changed.

- **Model.** `StrategyOutline.cs` has the serialisable records and enums for properties, flat named conditions (`AllOf`, `AnyOf`, `NoneOf`, `NotAllOf`, `AtLeastPoints`, `MoreThanZeroPoints`, `InThisOrder`), members (a whole `ConditionLeaf` or a condition name, points, bars), entries keeping their `RiskPlan` whole, and the points rule (`WhenTrue` for new strategies, `TrueSignalsInside` for migrated ones). No limit kind was added because `MinRewardRiskRatio` lives inside `RiskPlan`, which the entry keeps whole.
- **Migration.** `OutlineMigrator.cs` implements section 6.1 rules 1 to 9: "Entry condition" and depth-first "Entry group N" names, Not with one child as `NoneOf` and with several as `NotAllOf`, Score threshold as `AtLeastPoints`, Score without threshold as `MoreThanZeroPoints`, points rule and note, sequence bar counts, group inside a sequence kept and noted "Never true: a group inside a sequence", non-Immediate entry trigger noted on the entry, single-leaf top as `AllOf`, and `ToSpec` to rebuild the old tree (refusing `WhenTrue` points).
- **Evaluator.** `OutlineConditionEvaluator.cs` evaluates a named condition with the existing `IConditionEvaluator` for leaves and for in-this-order signal sequences. Missing names and circles evaluate false without throwing or looping. Points follow member points and the condition's `PointsRule`, using `Math.Max(0, points)`. In-this-order with a condition member is false.
- **Checker.** `OutlineChecker.cs` returns `OutlineProblem` and `OutlineNote` lists with the exact sentences for missing conditions, self use, circles in path order, points threshold above the most possible, in-this-order fewer than 2 steps and condition members, nothing-chosen members, missing entry conditions, duplicate names ignoring case, names over 40 characters, and names with comma, colon or semicolon.
- **Tests.** Bar-by-bar equivalence on all 5416 bars of `bitstamp_BTC_USDT_1d.csv` for the 11 tree shapes and every `LeafOperator` (each shape true on at least 3 bars and false on at least 3 except the always-false group inside a sequence), round trip with `ToSpec` and `RiskPlan` record equality, new-strategy `WhenTrue` and `TrueSignalsInside` point scoring, every checker sentence, notes separated from problems, and JSON round trip. WIDE filter before: 1188 passed, 0 failed, 4 skipped, 1192 total. After: 1264 passed, 0 failed, 4 skipped, 1268 total.
- **Sabotages.** 10 mutations, all red in `StrategyOutline`, each built, cp-restored, touched and checked with `cmp`: Not with several children as NoneOf; Score with no threshold as AnyOf; `TrueSignalsInside` treated as `WhenTrue`; nested group names numbered from 0; a 0-point leaf counted as 1; sequence bar counts dropped; self-use check removed; circle check removed; name uniqueness made case-sensitive; `RiskPlan` not copied.
- **Review fixes.** An empty condition is now false whatever its kind, as an empty group is in the old evaluator. Before, "at least 0 points" of nothing was true, so an old tree holding an empty Score group with threshold 0 would have migrated to a different strategy. A test shape showed it differing from bar 0. Four test shapes were added: a Score over a false And whose true signal still scores, a Score over a Not, a nested Score and a Sequence, a negative-point leaf, and the empty Score. Two tests were added for outlines the migrator does not produce: "none of" several signals, and "in this order" using the member's bars rather than the signal's own count. Eight more sabotages in the evaluator and `ToSpec`, all red: "not all of" evaluated as "none of", negative points not clamped, the empty condition true again, a circle evaluating true, the member's bars ignored, `ToSpec` writing "none of" several as "not all of", a `WhenTrue` member scoring when false, a missing name evaluating true. Before the added tests, three of them stayed green. WIDE filter after: 1274 passed, 0 failed, 4 skipped.
- **Found.** The existing `LogicOperator.Score` comment and `ConditionGroup.ScoreThreshold` comment say a null threshold degrades to OR, but `ConditionEvaluator.EvaluateNode` returns `subtreeScore > 0`, which differs for a true 0-point leaf. Left unchanged.

**Custom indicators window: review fixes, 2026-12-22.** Found in review of the window build; not heard.

- **C# Import ran code without asking.** The old window asked "Import untrusted script?" and compiled only on Compile. The new Import checks at once, and checking C# compiles it and starts the indicator inside the script worker, so a picked file ran with no question. C# Import now reads the file, then asks inline: "{Name} is C# code from outside the terminal. Importing it runs it now and each time the terminal starts, inside the script sandbox. Only import code you trust. Import it?", with an extra sentence when `ACCESSIBLETRADER_ALLOW_UNSANDBOXED_SCRIPTS` is set. Buttons Import and run, and Cancel; focus on Cancel; Escape cancels ("Cancelled. {Name} was not imported."). Nothing is compiled or saved before Import and run. Pine imports do not ask: Pine is interpreted, not loaded as .NET code. This goes against the window spec's "Import saves at once" for C# on purpose.
- **Startup ran C# the user never ran.** `CSharpIndicatorLibrary.LoadAtStartupAsync` compiled every `scripts.custom` record, including old-window imports that were never compiled (`IsEnabled` false). Those now stay in the list, not running, with the reason "it has not run since it was imported. Open it and press Save to run it", and are not said as load failures. Save marks a record runnable (`IsEnabled` true).
- **Switching tabs threw away unsaved edits.** Only the active tab's panel was rendered, so a tab switch disposed the other panel and its unsaved text. Both panels now stay rendered and the inactive one is `hidden`. Closing the window with unsaved edits only in the hidden tab selects that tab and asks its unsaved-changes question there.
- **The Go bar's PINE emptied unsaved Pine edits** when the window was already open. It now keeps them and only switches to the Pine tab.
- **Accessibility review of the built window**, fixed: the cross-tab close question did not say the tab had changed (now "Closing: the C# tab has unsaved changes." and a question naming the tab; Cancel says "Staying on the C# tab."); Discard changes on a close question kept the edits, so a cancelled second question brought them back; Check's "1 problem. Press Tab to reach it." was wrong (the report is five or more Tab stops away), now the line, column and F8 as Save says; a new indicator is "This new Pine Script indicator" or "This new C# indicator"; the question's Cancel (trust) and Save and continue (unsaved) now have `aria-describedby` on the question; headings were h2 then h4 and h5, now h3 and h4 (log view h3), and the two `section` regions are a plain div and a group; Export and Open on an empty list say "Nothing is saved yet."; Delete with an empty field says "Open an indicator from the list first."; Import and run says "Importing {Name}." before a C# compile; the trust question ends "Import and run it?" to match its button; a passing check with nothing listed shows "No problems found." (not tested: no current check passes with nothing to draw). The source field's own Escape handler was removed: keyboard.js sends Escape to the dispatcher first, so it never ran in a browser, and its test pressed Escape on the field (vacuous); the test now goes through `SystemCommand.CloseModal`.
- **Pine tab text trimmed (`fc05b5a4`).** See the entry below.
- **Tests.** New tests (import question, Cancel imports nothing, Escape cancels the question and the window stays, startup does not run never-run code and Save marks it runnable, tab switch keeps edits, close asks about the hidden tab, PINE keeps edits) and one updated. 24 sabotages, all red (11 below, 13 on the accessibility fixes): no question, startup ignoring `IsEnabled`, Save keeping the old flag, Escape skipping the question, focus on Import and run, Cancel importing, never-run scripts said as failures, the panel remounted on a tab switch, the inactive panel not hidden, Close ignoring the hidden tab, and PINE resetting edits.

**Custom indicators window, unified Pine and C#, 2026-12-22.** The Custom Scripts window is now "Custom indicators", with two tabs, Pine Script and C#, over one shared panel. Both tabs have the saved list with Open, New, Import and Export, one source field, Check, Save, Add to chart, Delete and View log, the status paragraph and the Check result, F8 and Shift+F8, and the inline unsaved-changes question. Options say the name, "not running" first when the indicator cannot load, and where it is ("on N charts" or "not on a chart"), with no version number. Import checks and saves at once, does not save a file with problems, does not save the same source twice, and asks the unsaved question only when it will put a problem source in the field. Save checks first and refuses problems with the exact "Not saved. ..." sentence; a new script is saved without a chart and without series registration; an open script on charts calls `RebuildSeriesOf` and says "Updated on N charts.". Add to chart saves then adds, keeps the Pine Set inputs dialog for `confirm=true` inputs, closes and says "Added {Name}: ...". Delete asks with the chart clause and the unsaved clause, says "Deleted {Name}. {N} saved." and leaves chart series marked not running. C# Check, Save, Add, Delete and Export results are spoken through `SpeechChannel.Interface`. The dialog name, title, tablist "Indicator languages", tabs "Pine Script" and "C#" with roving tabindex, Close button and `data-modal-name` are as specified; the legacy C# JSON paste box and its code are removed and `.atpkg` import goes through Import. The Go bar PINE path still opens the Pine tab with a new empty indicator and focus in the source field.

**C# indicators survive a restart and are in Alt+A, 2026-12-22.** A saved C# indicator was only ever compiled when added from the dialog and lived in the in-memory `CustomIndicatorRegistry`, so after a restart a chart asked the registry, missed, and computed nothing. New `CSharpIndicatorLibrary` owns the existing `scripts.custom` setting (`CustomScript(Id, Name, Code, IsEnabled)`), compiles and registers every saved indicator at startup before the workspace resumes, keeps a failing one marked not running with its reason, says it once, and is registered in both `BlazorClient` and `WebHost` next to `PineScriptLibrary`; `AppStartupService` calls it next to Pine's step 9c when `Demo.AllowCustomScripts` and not iOS. The restart defect was shown before the fix through `IndicatorEngine.CalculateWithBandsAsync` with a fresh registry: 0 components before, the indicator's values after. A saved C# indicator is also registered in `IRuntimeIndicatorRegistry` through a small `CSharpIndicatorProvider` (name, components, display types, parameters, category "Custom") and removed on Delete, and `AddIndicatorModal` rebuilds its list, categories, filter and selection each time it opens, so a saved or imported indicator is in Alt+A in the same session and after a restart. The C# legacy JSON paste box is removed. Tests: new `CSharpIndicatorLibraryTests` (4), `CSharpIndicatorStartupTests` (1), `CSharpIndicatorAltATests` (4), `IndicatorScriptsPanelTests` (17), and updated `CustomScriptsPersistenceTests`, `CustomScriptsPineTests`, `PinePanelActionsTests`, `PinePanelEscapeTests`, `PinePanelReviewFixesTests`, `PineGoBarAndNotRunningTests`, `ModalFocusTargetContractTests`, `DrawingsButtonPlacementTests` and `BlazorTestHarness`; 27 sabotages all red (each built, restored and checked with `cmp`). Caveats: nothing was heard with a screen reader; the restart fix was tested through the engine, not with the app restarted; the native Mac app was not tested; the old `.atpkg` trust confirmation prompt was dropped so Import saves at once; the unsaved-question cancel says nothing beyond returning focus.

**Pine tab text trimmed, `fc05b5a4`.** The Pine tab no longer names an indicator in its intro; the intro says how to use it, the editing note, empty list and delete question are shorter, and the delete question keeps "This cannot be undone." in both cases.

**Two strategy gaps shown by tests, skipped, 2026-12-22.** Branch `att-strategy-design`, not merged, not heard. Tests only, no production change.

- `AccessibleTrader.Tests/StrategyDesignGapTests.cs` has four tests. Each was run unskipped and failed for the stated reason. Each is now skipped with the step that fixes it.
- **Gap A.** The backtester ignores a signal's order type and limit price. A limit buy at 90 in a market that trades 99 to 101 was booked as a trade at 100. A limit buy at 99.5 filled at 100.
- **Gap B.** `OnOrderFilled` is never called, by the backtester or by the live engine. The live test placed the order, published a fill, and the strategy was told 0 times.
- The design that fixes them is in `docs/STRATEGY_DESIGN.md`.

**Strategy golden trade snapshots, 2026-12-22.** Tests and fixtures only; no production behaviour changed.

- **What is frozen.** 25 cases in `AccessibleTrader.Tests/StrategyGolden/StrategyGoldenCases.cs` record today's `StrategyBacktester` result into 25 JSON files under `AccessibleTrader.Tests/Fixtures/StrategyGolden/` (1,799,081 bytes total). Each case is a strategy, a committed CSV and a `BacktestConfig`. The built `ConfigurableStrategy` cases cover every value of `StopSourceKind`, `TargetSourceKind`, `SizingMode` and `StopAdjustOnTp1`, every `LeafOperator`, `LogicOperator.And`, `LogicOperator.Or` and a nested group, and a multi-rung TP ladder whose close portions sum to less than 1. Plain `ITradingStrategy` cases cover a market long then reverse to short, a limit order with `LimitPrice`, a TP ladder with trailing ATR, and same-side signals while open. Config cases cover the default, `AllowReverseOnSignal: false`, spread plus funding plus borrow, a start and end date window, `RiskPercentPositionSizer`, `KellyPositionSizer`, a non-default warmup and Heikin-Ashi signals. One no-trade case is named `never_fires_no_trades`.
- **Recorder and tests.** `StrategyGoldenRecorder.cs` writes every trade row field (times, side, prices, quantity, P&L, exit reason, stop price, bars in trade, position id, feature snapshot), metrics, final equity, speech summary and the equity curve (the curve is sampled every 10th point only when a file would pass 200 KB). Key order is stable and doubles use round-trip `R` formatting. `StrategyGoldenTests.cs` has `Every_case_matches_its_golden_file`, which compares times, counts, sides and text exactly and doubles within relative 1e-9 (absolute 1e-9 near zero) and names the case, first differing trade index and field, expected and actual; missing files fail with the required regenerate message and are never created silently; `ATT_REGENERATE_STRATEGY_GOLDEN=1` writes all files and fails on purpose with `Regenerated N golden files; unset the variable and run again.`; `Every_case_is_deterministic` runs each case twice in one process; `The_cases_cover_every_risk_option` reflects over the four enums and every `LeafOperator` and fails on uncovered values and on non-no-trade cases with fewer than 3 trades; `Every_golden_file_has_a_case` fails on orphan files. All four tests took about 1 second.
- **Sabotages.** 14 mutations, each built, run against `StrategyGolden`, restored with cp, touched and checked with `cmp`: take-profit checked before stop on the same bar (`cfg_percent_long_rr_ladder_bne`), favourable exit slippage (`cfg_percent_long_rr_ladder_bne`), stop exit commission dropped (`cfg_percent_long_rr_ladder_bne`), funding not accrued (`spread_funding_borrow`), reverse branch not closing the old position (`spread_funding_borrow`), TP ladder rungs reversed (`cfg_percent_long_rr_ladder_bne`), breakeven skipped after TP1 (`cfg_percent_long_rr_ladder_bne`), ATR trail multiple plus 0.1 (`cfg_swing_long_fixed_tp_trail`), default warmup 200 to 199 (`default_config_daily`), `StartDate` ignored (`date_window_daily`), position sizer ignored (`sizer_risk_percent`), `CrossesAbove` changed to `>=` (`cfg_percent_long_rr_ladder_bne`), spread quartered instead of halved (`spread_funding_borrow`), reversal entry commission dropped (`cfg_percent_long_rr_ladder_bne`). All 14 went red; none survived and none broke the build.
- **Wide filter.** Before: 1819 total, 1818 passed; the one failure was the timing-sensitive `PineLibraryTaRollbackTests.EveryTaBuiltinRollsBackFormingUpdates` which passed alone. After: 1823 total, all 1823 passed; one earlier run under load lost 5 unrelated timing and focus tests and the immediate rerun was green.
- **Three more sabotages** after the run, all red in `Every_case_matches_its_golden_file`: borrow charged over 365 days instead of 365.25, shorts paying funding instead of receiving it, and warmup one bar longer. A missing golden file fails with the regeneration message.
- **Found.** None.

**Ctrl editing keys work in text fields, and Enter in the Pine "Set inputs" dialog adds what you typed, 2026-12-22.** Branch `att-text-keys`, not merged, not heard.

- **The defect, measured.** keyboard.js cancelled every Ctrl chord pressed in a text field and sent it to the .NET dispatcher, because its form-control exception covered only unmodified keys. With real key presses in headless Chromium (Playwright 1.64.1) against the old file, in a text input and a textarea: Ctrl+A, Ctrl+Home, Ctrl+Left, Ctrl+Backspace, Ctrl+Z, Ctrl+Shift+Left and Ctrl+A, C, V all did nothing to the field, and Ctrl+Enter never reached the field's own handler (the listener stops propagation in the window's capture phase). So on Windows and Linux a Pine script could only be pasted with Shift+Insert or the context menu. Mac Command chords were never affected (`metaKey` is not a modifier there).
- **The fix.** In a textarea, a contenteditable region or an `<input>` that takes typed text, a Ctrl chord without Alt or AltGr on a, c, v, x, z, y, Home, End, the arrows, Backspace, Delete, Insert or Enter (with or without Shift) is now left to the field and not sent to .NET. Nothing is lost: every app command on those chords is chart-scoped (Ctrl+Z/Y undo and redo a drawing edit, Ctrl+Left/Right jump, Ctrl+Up/Down move in a pane, Ctrl+Enter market quick trade), so the dispatcher already dropped it outside the chart. The same real-key run against the new file: every chord above edits the field; a checkbox, a button and the chart still send Ctrl+Z and Ctrl+Left to .NET; Alt+Comma, Escape, F2, Ctrl+T, Ctrl+Tab, Ctrl+Space and Ctrl+Alt+Shift+G from a field are unchanged. The old node test "Ctrl+Arrow (jumps) in a field are unchanged" pinned the defect and now says the opposite.
- **Enter in the "Set inputs" dialog read the value from before the typing.** A typed field commits on its change event, and the same Chromium run shows the browser fires that change after the keydown of the Enter (keydown:Enter, then change); a textarea fires none on Ctrl+Enter. The dialog's Enter handler therefore added the script with the field's previous value (type 20 over Length 14, press Enter: added at 14). This was in phase 7 as built; the browser ordering is measured, the end-to-end wrong value is shown in bUnit with the typed text planned where a browser holds it, not in a live browser. Now the Enter that acts reads the field's live text (`accessibleTrader.getElementValue`) and commits it first; the change that follows with the same text is skipped, and a refused value is said once, as "Not added. {reason}". Releasing Ctrl+Enter would otherwise have turned "nothing happens" in the textarea into "added with the old text".
- **From the accessibility lead's review.** (1) The Enter awaits its read of the field, and Blazor can handle the browser's change for the same Enter during that wait, before the Enter has recorded what it committed. The first version then judged an invalid value twice (the field's own error, then "Not added."). Not seen in a browser; shown in bUnit by holding the read open so the change lands first. Now a change that arrives while an Enter is reading its field is held for the Enter's one quiet commit (and used if the read fails), and any other key in the field or a reset forgets what an Enter committed, so a later edit to the same text is judged. (2) Ctrl+Insert (copy) was still swallowed; it is now in the list. (3) On a non-Latin layout Ctrl+V reports the layout's letter, so a letter outside A to Z is matched by its physical key (`e.code`), as the Mac Option fallback already does. (4) The manual said Ctrl with the arrows moves by word; that is Left and Right only.
- **Tests.** keyboard-tests.mjs: editing chords in every text-entry kind reach the field and not .NET; the same chords off a field keep their routing; non-editing Ctrl chords still fire; Alt keeps a chord a chord; `getElementValue` reads the text and every `accessibleTrader.*` member PineInputList calls exists. PinePanelActionsTests: Enter adds the typed value; Ctrl+Enter in a textarea adds the typed text and plain Enter does not; an invalid typed value is refused once and its change is not judged again; a change handled while the Enter reads the field is not judged twice, and is used when the read fails; typing again after a refused Enter makes the same text a new edit; Ctrl+Insert, and Ctrl letter chords on a Russian layout by `e.code`. 21 sabotages, all red (13 JS, 8 C#), each restored and checked with `cmp`.
- **Caveats.** Not heard and not tried in a real browser with a screen reader. Whether a browser on a non-Latin layout pastes on the released Ctrl+V was not checked (Playwright types a US layout). Enter while an input method is composing would commit early. Wide filter (Pine, Blazor, Modal, Doc, Manual, Shortcut; 2149 tests) twice at load average 16 to 19: one run lost `PineInputListTests.Reset_all_inputs_counts_the_changed_ones_and_focuses_the_first_field`, the other the known `PineRuntimePerformanceTests` budget; each passed alone (the Reset test three times) and in the other run. Not proven to be load, so it could flake on CI. A user who rebinds a command to one of these Ctrl chords will find it does not fire from a text field. The colour hex field (ColorField) in the dialog still commits on change; its Enter was not checked. PropertiesModal's Pine inputs have no Enter action, so they were not changed.

**Four guards that were red on local main, 2026-12-22.** Phases 4 and 5 (Pine library part B, Pine outputs B1 and B2) left four source-scan guards failing that their narrow test filters never ran; they would have failed the next push. Fixed: Pine's chart-timeframe reading fell back to the obsolete whitelist timeframe parser for spellings the app never sends, and now uses only the regex parser; `PineSpeechHeadlessTests` joins the `CircuitCoverage` collection, since it reads the process-global circuit registries; `DailyBarThresholdLivesInOnePlaceTests` exempts exactly one file, `PineSessions.cs`, whose `>= 86400` is TradingView's rule for naming a period in `timeframe.from_seconds`, not whether a bar is spoken by its date. `DeclaredKnobObservabilityTests` named 16 knobs from the Pine work that moved nothing it could see, because its sweep had no Pine series. It now has six Pine cells (a titled plot, a shape with text, a shape without, a fill, plotbar bars, plotcandle candles), and the Pine knobs are observed through them. Four exemptions name their real reader and a test: `PineIsContinuous` and `SayColourChanges` answer only before any bars load (a new `PineSpeechLoadedGateTests` theory pins that), and `ScriptOutputName` and `SpeechNote` are read only by the Properties dialog. Two were dead: `ComponentConfig.ShapeName` had no reader (speech already names a flag or label through `PineFallbackName`), so the knob is gone and the metadata field is kept as a record; `RenderScriptOhlcBars` computed a border colour it never used (Pine's `plotbar` has no border), so the local is gone. 6 sabotages red, including one proving the timeframe exemption covers that one file only. Caveat: the sweep shows each Pine knob moves something; it does not check the words are right, which the Pine speech tests do. Wide filter 6476/6476 green once; two other runs each lost one unrelated test under machine load (load average 9.5), both green alone three times: `StaleIndicatorOnAssetChangeTests` (a Renko brick recalculation) and `PineRuntimePerformanceTests` (the 300 ms history budget, median 1600 ms under load). Either could flake on CI.

**Pine Script import, phase 7 review, 2026-12-22.** Claude reviewed DeepSeek's part B and the accessibility lead reviewed the panel separately; every confirmed defect is fixed with a test. Escape in the open log, or with a Delete waiting for confirmation, closed the whole panel: the browser sends Escape to the app's modal stack before the panel's own key handler, so the panel's tests (which pressed Escape on the panel) passed while the real path closed everything. Escape now backs out one step (closes the log, or cancels the Delete) and only then closes the panel; the tests send Escape the way the browser does. F8 started from where F8 last went rather than from the caret: a fallback added so the test harness's caret (always 0) would work meant Ctrl+Home then F8 skipped problem 1. The fallback is gone and the harness keeps a real caret. The source field showed its text as child text, and a browser stops showing changes to a textarea's child text once you have typed in it (checked in headless Chromium), so Edit source and Stop editing left the old text on screen while Check and Save used the new text; it is now set through `value`. From the accessibility lead: the selected script and the tabs used fixed colours (#334 behind the selection, about 1.5:1 under a light dialog theme; #0078d4 tab text, about 3:1 on the default dialog) and now use the theme's accent, with a bold edge mark on the selection that survives forced colours; cancelling or failing an add started from the list's own Add button put focus on the top Add button (now back where it started); the Delete question is now the Confirm button's description inside a group named "Confirm deleting {Name}"; the log's Show filter says "N entries shown." or "No entries at this level." and an empty level shows that sentence instead of an empty table; View log on a log already open says it again; F8 after checking a strategy says "No problems to go to." rather than "Check the script first."; the tablist is named "Script types"; the list lost a redundant `aria-activedescendant`; log rows have separators. The chart names in the Delete question come from the tab bar's own rule (`TabLabel.For`), not a copy. Tests: `PinePanelEscapeTests` (2), `PinePanelReviewFixesTests` (6), one F8 caret test, two tests updated; 18 sabotages, all red (each built, restored and checked with `cmp`), including 2 from DeepSeek's own work re-run. Caveats: not heard by Cody; nothing run in a real browser or screen reader beyond the one Chromium textarea check; the native Mac app not tried. Left for later (TODO): the log does not say when its 500-entry cap dropped older entries; every log change redraws the whole table; closing the panel loses a pasted script that was not added; Edit source on another script drops unsaved text without saying so; on a Mac laptop F8 may need Fn; a problem at the very start of the source (line 1, column 1) cannot be reached with F8; the "Left out" list in the Check result never appears (unsupported features are Problems); Properties' own tabs keep the old fixed #0078d4.

**Pine Script import, phase 7 part A, 2026-12-22.** Imported scripts are saved (`pine-scripts.json`, per user on the hosted terminal) with a stable id and registered at startup before the session resumes; a script that no longer loads is kept, said once and journalled, and an exported `.pine` carries its id so pasting it back after a Delete reconnects saved layouts. A chart series whose script is missing (failed to load, deleted, or in a layout from another machine) stays on the chart marked not running: its name says ", not running" and every bar says "{part}: not running."; the mark clears once the script is registered again. `log.info`, `log.warning` and `log.error` are kept in each script's log: one run's messages per bar (a bar run again replaces what it logged), newest first, capped at 500 across charts, not saved, and the first error of the session is said once. The binder never accepted `log.*(format, arg0)`; it does now. The regex transpiler (D8) is removed with its Transpile button: its formulas were not TradingView's (plain-mean RSI, simple-average ATR, every input cast to int). An edited script's series follow it on every open tab (`SeriesManagementService.RebuildSeriesOf`, `ReplaceTabSeriesAction`): id, pane, inputs, switches and levels are kept, an hline the script no longer declares is dropped, and saved parts now match by plot title rather than position, so inserting a plot no longer moves your settings onto the wrong plot. 15 tests in `PineSeriesRebuildTests`, 21 sabotages red. Caveats: TradingView's realtime log behaviour and whether it formats a lone `log.*(message)` were not checked; after an edit, fill colours you set are not kept (fills are keyed by part); not heard.

**Pine Script import, phase 7 part B, 2026-12-22.** The Custom Scripts panel now has a "Pine Script" tab and a "C# scripts" tab. Alt+Comma opens the Pine Script tab the first time in a session and remembers the last-used tab after that; the Go bar command `PINE` opens the Pine Script tab and focuses the source field. Paste Pine Script source, press Check, and read the Check result: what the script draws, "Ready to add.", or the Problems list with message, line, column and the source line. Activating a problem moves the caret and says the line and column; F8 and Shift+F8 move through problems without wrapping and say "Problem N of M", with "Last problem." and "First problem." at the ends. Editing the source after a Check removes the report and status silently and blocks Add until Check is pressed again. Add uses the existing library entry for the same source instead of adding a duplicate, opens the "Set Pine inputs" dialog when the script has `confirm=true` inputs, registers the series with the values typed there, closes the panel and speaks the existing "Added" sentence once. The imported list has one Tab stop and action controls for Edit source, Add to chart, Export, Delete and View log. Edit loads the stored source, Save updates it and calls `RebuildSeriesOf`, and Stop editing clears the field. Export downloads `PineScriptLibrary.ExportText` through `accessibleTrader.downloadBlob` with a sanitised `.pine` file name. Delete uses an inline confirmation, removes the entry, calls `RebuildSeriesOf`, and leaves chart series marked not running. View log shows `log.*` messages newest first with a level filter and Clear log. Series list, object tree and Properties show "(not running)" and the Properties dialog begins with the reason. The old Pine Script dev hook and disclosure section are removed from the C# panel. Tests: new and rewritten `CustomScriptsPineTests`, `PinePanelActionsTests`, `PineGoBarAndNotRunningTests`, plus updates to `BlazorTestHarness`, `ModalCatalog`, `ModalFocusTargetContractTests`, `DisclosureHeadingSweepTests` (the old Pine disclosure removal changed the floor from 25 to 24), `Phase5KeyboardScopeTests`; 25 sabotages all red, each built, restored and checked with `cmp`. Built by DeepSeek; the review above fixed its Escape and F8 handling and the accessibility lead's findings. Caveats: the confirm dialog shows only `confirm=true` inputs and its wording was not checked against TradingView; Delete keeps series on charts marked not running by design; the log time is shown in the app display zone with `SpeechTimeFormatter.Format(BarTimeUtc, DateTimeFormat)`; export through the native Mac app was not tested. Not heard by Cody.

**Pine Script inputs in Properties, phase 6 part B, 2026-12-22.** A script's `input.*` calls now appear as controls in Properties. `PineInputList` renders them for int, float, bool, string, text_area, colour, source, timeframe, symbol, session, price, time, enum and options inputs, including groups, inline rows, tooltips, range hints, active=false, per-input Reset and "Reset all inputs". A choice of up to five options is a radio group and more than five is a select; an unknown stored value stays as a first "Custom: {value}" option. Timeframe entries are spoken ("1 hour", "1 day") and "Custom, typed in the next field" reveals a text field validated by the timeframe parser. Opacity appears only when the default colour is not opaque; otherwise the description says "Opacity is not used by this script.". Validation runs on change, speaks one Error sentence per bad field, and clears silently when the field becomes valid. Properties puts "Inputs (N)" first for a Pine series with inputs, opens on it, validates on Save, speaks one "Not applied. ..." sentence and focuses the first bad field, or on a valid Save publishes `IndicatorUpdatedEvent` with the script's name and does not say "properties applied"; built-ins keep their old Apply and tabs. Pine inputs are skipped on General and Advanced. Tests: `PineInputListTests` and `PineInputsPropertiesTests` (45 cases including the 13 bUnit assertions), one FormControlNameSweep test on a Pine series, 17 sabotages all red (each built, restored and checked with `cmp`). Caveats: time is shown and typed in UTC as `yyyy-MM-dd HH:mm` (a known simplification, a date alone means midnight UTC); other indicators' plots are not offered as sources; symbol is plain text (Go bar search comes later); inputs inside functions that are never called are not listed; there is no live recompute (Apply only); colour, source, timeframe and opacity validation messages were chosen for this screen; a custom timeframe value outside the list shows as "Custom: {raw}". The accessibility lead signed it off after four fixes, all made: the hidden Inputs panel stayed visible and in the accessibility tree on other tabs (`.tab-content` display:flex beat `hidden`; it now has its own display:none), Custom revealed its field silently (now named in the option), Reset could focus a disabled inactive field (now the next usable input, else the Inputs tab), and refused text at the default value had no Reset (now counts as a change); plus `aria-controls` no longer points at the unrendered shared panel and radio-group messages moved out of the fieldset. 6 tests, 9 sabotages red. Caveats: a bad hex typed in the colour field is refused by ColorField but not counted by `Validate()`; an input whose default is `na` gets 0 in its metadata default (unverified edge from part A); `StaleIndicatorOnAssetChangeTests.A_new_brick...` fails about 1 run in 6 (flaky, unrelated). Not heard yet.

**Pine Script decisions and marker text, 2026-12-22.** Cody took every recommendation for the plan's 16 open questions and the 10 from the phase 5 accessibility review; they are recorded in `docs/PINE_SCRIPT_DESIGN.md` under "Open questions for Cody". One changed the code: a marker's text is now its name whenever it has a letter or digit ("TP", "B"), not only at 3 or more letters; punctuation alone still falls back to the shape. Making that change found a bug: the check for whether a marker's text adds anything to its title compared letters, not words, so "L" was dropped from a marker titled "Title" because "Title" contains an l. It now compares whole words ("Long" still adds nothing to "Long entry"). 4 sabotages, all red. Not heard. Still open from decision 7: a full recalculation re-runs a stopped script.

**Pine Script chart outputs, phase 5 part B2 review, 2026-12-22.** Claude reviewed DeepSeek's part B2, the accessibility lead reviewed it separately, and every confirmed defect is fixed with a test and a sabotage. Phase 5 is done in tests; nobody has heard it yet.

- **Colour gates measured per chart.** B2 decided the "Say colour changes" default from a 64-bar probe and stored it in metadata shared by every chart. It is now measured on each chart's own loaded bars at speech time: names, changes, marker density, smooth gradients and continuous dots. The probe is only a fallback before data arrives. A click on the Properties checkbox is the user's own saved choice (`UserSayColourChanges`) and always wins. It is restored on restart and copied with the series. The checkbox shows the measured state, and its hint gives that chart's numbers.
- **Busy markers narrate off, never muted.** A marker firing on more than 25% of bars is left out of bar-close narration until picked with N. B2 muted it, which also hid it from arrowing and the detail key.
- **"Painted" by the user's theme.** The barcolor clause now compares colour families against the theme's own candle colours (teal counts as green), not fixed colours.
- **Pine markers say their look** when "Describe how markers and lines are drawn" is on.
- **Tint brake.** A background tint changing on three closes in a row says "{Name} is changing every bar, not announcing it." once. It is quiet until it holds for three closes.
- **Wording.** No doubled space in a fill between untitled plots. Tint and bar-colour readouts end with a full stop. A plot first drawn after a blank bar is not "turned". A close scanned twice counts once toward the brake.
- **Pane-edge markers.** `location.top` and `location.bottom` now sit at the pane edges.
- **Detail key.** Values are in the script's format and precision ("Share 12.35 percent"). The colour is said when the plot uses more than one. An untitled output says "from line N" instead of its code.
- **Stop messages.** The date is in the app's format, with the clock on intraday charts. A single stop during a restore says its full sentence and is journaled once.
- **Dev hook.** "Add to chart as Pine Script" now speaks every outcome once: empty code, unsupported features (also journaled), draws nothing, compile errors and success. Before, the first three were silent, and success was spoken twice (event plus live region). The counts are plain English ("1 plot, no levels. Press N on it to narrate it."). The errors are a labelled list, not an alert region. A script with no outputs is refused instead of added empty.
- **Emoji.** New names: check mark, heavy ballot x, white and small triangles, arrowheads, and flags ("flag US"). A flag is dropped whole when emoji names are off.
- **Manual.** The Pine paragraphs are rewritten as short lists of what is built, and the draft-wording flag is removed from the table row.
- **Tests.** New `PineSpeechLoadedGateTests` (7) and `PineSpeechReviewFixTests` (9 methods, 14 cases), plus 2 Properties, 5 dev hook, 1 hidden-series detail and 2 stop tests. The wide filter ran on the final code: 5680 tests, all passed.
- **Sabotages.** Batch one had 21, batch two 22 and batch three 5. In batch two one sabotage broke the build (an empty if body) and one survived: the detail key on a hidden focused series had no test. A test was added, and batch three re-ran both and added 3 for the unsupported-features outcome. After that fix every one went red (each built, restored and checked with `cmp`), and the final rebuilds were clean.
- **Caveats and Unsure.** Colour states still seed at the last loaded bar, like every other bar-close seeder. Compile error sentences keep the parser's own message. The "Pine code" feedback line stays on screen after the code is edited; it is not announced. The Transpile button's feedback is still a `role="status"` region; whether it is also spoken through the app (twice) was not checked. The gate numbers, colour words and every new sentence are owner decisions (TODO). No What's New entry, since import is phase 7.

**Pine Script chart outputs, phase 5 part B2, 2026-12-22.** A Pine script's chart outputs now speak like built-in indicators: spoken names, colour names and the noise gate, bar-close colour clauses, arrowing, markers, hlines, fills, script candles, the Properties checkbox, the emoji setting and the headless watch notice. Built on branch `att-pine-outputs-b`.

- **Spoken names.** Untitled plots are `Plot 1`, `Plot 2` counting plot calls in script order; untitled hlines are `Level {price}`; markers take their title, else text of 3 or more letters, else `{shape} {location}` (`Up triangle below bar`), with `Shapes`, `Chars` and `Arrows` kept as the Properties description; duplicates get ` 2`, ` 3`; text is trimmed and capped at 60 characters. An untitled component reads its script line on first arrival and in the detail key.
- **Colours and gate.** Pine colour names use the runtime's 17 constants by exact RGB, else the opaque ColorField name; alpha is ignored and Pine never says `faint`. A gradient (`color.from_gradient` or more than 12 names) says `Colour varies smoothly.` on arrival and is never named per bar. Colour speech defaults on only at most 3 names and at most 20% changes of drawn bars, with the result and numbers kept for the Properties description; markers use a 25% density gate and start muted with `Fires on N% of bars.` (the review above changed this to narrate-off, measured per chart).
- **Bar close.** `{Component} turned {colour}.` at TierOscillator, one per component per close, silent on the seed scan, gaps skipped, three changes in a row trip a brake until three stable closes. `bgcolor` says `turned`, `changed from X to Y`, or `cleared` after at least 3 tinted bars; `barcolor` says `{Name} turned red.`; a fill colour clause is suppressed when the same script has a cross clause on that bar. Stopped, hidden or muted components say none of it; F2 silences it, Shift+F2 does not.
- **Arrowing and detail.** Plots read `{Name}: {value}, {colour}.` on arrival and the colour again only when it changes; multi-name plots ignore `DescribeSignalLooks`, single-colour plots follow it; `not drawn` and `no value` are distinct; the detail key includes `not drawn; value ...` and the script line. `format.percent` says `12.5 percent`, `format.volume` uses the app's quantity wording. Fills have their own strategy; script candles read open, high, low and close rising or falling with no pattern names; `barcolor` adds `Painted {colour} by {Script}.` on the candle series on arrival and change only when it differs from the app's own candle.
- **Markers, levels and fills.** Markers speak at bar close with title, text or fallback name and plotarrow direction; emoji and common symbols use a bundled CLDR table (unknown: `emoji` or `symbol`) behind Settings > Speech > `Say emoji names in scripts` (default on; off drops them and falls back to the shape); continuous Dot/Cross plots are never signal clauses; hindsight markers say `N bars ago on {date}` with no forming speech. Overlay hlines join near-level by title; sub-pane hlines feed their own cross clause only; level 0, and 50 on a 0 to 100 script, is Neutral; hidden or muted levels are silent. Fills speak `between Upper ... and Lower ...` and never `inside`, bullish or bearish.
- **Properties and settings.** Each Pine component on the Speech tab has one checkbox, `Say colour changes` or `Say tint changes` for bgcolor, defaulted from the gate with its description and `aria-describedby` note. `SayEmojiNamesInScripts` is stored in `WorkspaceState`, `IAppSettings`, `PreferencePersistenceService` and `SettingsModal` (default on); `PreferenceRoundTripTests` reflects it.
- **VERIFY (B8).** The context analyzer is skipped for Pine series; a sub-pane plot crossing a script hline speaks the hline cross, never `entered overbought`; a dedicated test covers the cross.
- **VERIFY (B9).** Saved Pine series cannot be rebuilt reliably headless, so `HeadlessChartFactory` skips them, records their titles in `HeadlessChart.PineScriptsNotWatched`, and `LocalBackgroundMonitor` speaks once per watch: `Imported scripts are not watched while the browser is closed: {names}.`
- **Tests.** New `PineSpeechColourTests` (35), `PineSpeechPlotTests` (19), `PineSpeechControlTests` (4), `PineSpeechHeadlessTests` (2) and `PineSpeechPropertiesTests` (3) in `AccessibleTrader.Tests/PineScript/Host/` and `Blazor/`, plus updated provider naming tests. The filtered suite was 4574 passing before; after it ran 4637 tests with 4636 passing and the known flaky `StaleIndicatorOnAssetChangeTests.A_new_brick_is_a_full_recalculation_on_the_bricks_and_the_feed_does_not_start_one` failing under load and passing alone. `docs/PINE_COVERAGE.md` was regenerated.
- **Sabotages (filter red counts, each built and restored with `cmp`):** a alpha not stripped, 1; b constants matched by nearest, 1; c gate 3 names becomes 4, 1; d gate 20% becomes 50%, 1; e brake never trips, 1; f seed scan speaks colour, 1; g na gap counted as a change, 1; h not drawn and no value swapped, 1; i gradient names spoken while sweeping, 1; j marker text of 2 letters spoken, 1; k emoji setting ignored, 1; l density gate off, 2; m continuous dot plot spoken as a signal, 1; n sub-pane hline joins near-level, 1; o overlay hline missing from near-level, 1; p fill says inside, 1; q bgcolor cleared after 2 bars, 1; r a built-in's colour speech changes, 18 (`MarkerLookTests`).
- **Caveats and Unsure.** The manual's new Pine colour row was draft wording; the review above rewrote it as built, and Cody's approval is in TODO. No What's New entry, since import is phase 7. Headless watch reports imported scripts as not watched rather than watching them; that is the implemented behaviour. Drawing and tables, restart persistence, `alertcondition` UI and chart `syminfo` beyond symbol and timeframe remain in their later phases.

**Pine Script chart outputs, phase 5 part B1, 2026-12-22.** An imported Pine script is now a runtime indicator on the chart, built by DeepSeek and reviewed, run and sabotaged by Claude. Part B2 (colour naming and marker, level, fill, background and tint speech) is not started.

- **Provider and registry.** `PineIndicatorProvider` implements `IIndicatorProvider` over the parsed script and is registered in WebHost and BlazorClient. `RuntimeIndicatorRegistry` is scoped in WebHost and singleton in BlazorClient; its `Changed` event drives `IndicatorService`, `IndicatorEngine`, `SignalCatalog` and `BacktestWarmupAnalyzer` (unregister drops from all four). `PineIndicatorProvider` exposes `CompileErrorSentence`, `Unsupported`, `PlotCount` and `LevelCount`, plus `CalculateRuns` for tests.
- **Outputs mapped.** Plot kinds and styles map to the existing display types; `plotshape`, `plotchar`, `plotarrow`, `hline`, `fill`, `bgcolor`, `barcolor`, `plotcandle` and `plotbar` become components, entries, levels, fills or companion keys. `display.none` is hidden and muted by default, alert conditions are hidden but unmuted for phase 11, duplicate titles get TradingView's `" 2"` suffix, and lookahead scripts or negative offsets are marked `Lookahead`. `plotshape`/`plotchar`/`plotarrow` zero means no draw; `location.absolute` keeps zero; `plotbar` uses OHLC companions.
- **Calculation and stopped state.** `Calculate` and `UpdateLast` write values, `_argb`, candle open/high/low, fill `_argb`/`_argb2`/`_top`/`_bottom`, apply offsets and clip on the stop bar. Same-bar updates and next-bar appends are incremental (a 20,000-bar forming update is under 50 ms); an error writes na for the current tick, keeps earlier values, stops retrying and reports once per cause. Step and time budgets use the configured figures. `SeriesDataBuffer`, `ChartSeries` and `IndicatorOrchestrator` carry stopped flag, reason, stop index and date; speech says `"Name: stopped here, reason."` and then `"Name: no value."`, navigation says `", stopped"`, and narration skips stopped scripts. Restoring a workspace collects stopped imports into one combined line at most once per start.
- **Drawing.** `StandardRenderers` and `DataLayer` draw per-bar line, marker and fill colours, na/transparent gaps, emoji-safe marker text, all marker shapes, per-bar and gradient fills clipped to the band, zone bands, background tints, bar colours on candles (without overriding phase colours), script candles and script OHLC bars. `ComponentDisplayType` gained `Candle`, `OhlcBar` and `BarColor`; `ComponentCompanions` gained the new keys.
- **Dev hook.** `CustomScriptsModal` has an "Add to chart as Pine Script" button: success registers the provider and series, publishes `IndicatorUpdatedEvent`, announces the plot and level counts on Interface and journals errors; compile failure lists line and column problems in the panel and speaks one Interface sentence.
- **Tests.** New `PineProviderMetadataTests` (37), `PineProviderCalculateTests` (8), `PineProviderVisualTests` (12), `PineProviderErrorTests` (10) and `CustomScriptsPineTests` (2), plus a provider 20,000-bar performance case in `PineRuntimePerformanceTests`. The extended filter was 3780 passing before and 3860 passing after; `PineCoverageReportTests` and `docs/PINE_COVERAGE.md` were updated. WebHost and BlazorClient provider registrations are pinned by the existing core-registration test.
- **Sabotages (filter red counts, each built and restored with `cmp`):** (a) registry never raises `Changed`, 3; (b) `IndicatorEngine` ignores the registry, 1; (c) WebHost registry singleton, 1; (d) na `_argb` falls back to default colour, 3; (e) `LineColorAt` ignores `_argb`, 1; (f) offsets not applied, 1; (g) negative offset not lookahead, 1; (h) `last_bar_index` not lookahead, 1; (i) `display.none` starts visible, 2; (j) every update recalculates fully, 1; (k) forming update drops a companion, 1; (l) errors on Critical channel, 3; (m) same cause repeats, 1; (n) stopped script retries next tick, 1; (o) fill colours ignored, 2; (p) bar colour ignored on candles, 1; (q) dev hook skips `IndicatorUpdatedEvent`, 1; (r) step line maps to line, 1.
- **VERIFY (row 9).** An Interface error inside a Narration ladder is queued, not dropped; `InterfaceErrorQueuesBehindNarrationLadder` passes, and breaking the router's priority gate turns it red (1 failed). The provider sends `FeedbackRequestEvent` on Interface with `Interrupt: false`.
- **Caveats.** B2 is not started. Marker top/bottom locations use value placement; fill na bands leave gaps; `force_overlay`, per-plot precision and format are not mapped. Persistence/restart is phase 7, alerts phase 11, drawings and tables phase 10; chart `syminfo` fields beyond the option-supplied symbol and timeframe remain na. The restored-workspace combined line is collected from `WorkspaceInitializer` and announced at most once per process start.
- **Claude's review (369ee81b and the arrow fix after it).** Four real defects fixed, each with a test: (1) the run-time registry listed providers by name, so two imported scripts with the same title (two "My script") overwrote each other and removing one removed both; it now keys by the provider itself. (2) The restored-workspace line waited for a flush that could run on a different async flow and never arrive; the first stop now arms its own 2 second flush, the batch closes after 30 seconds, and the line is said exactly once. (3) One provider serves every chart the script is on and the orchestrator calls it from pool threads, with no lock; `Calculate`, `UpdateLast`, `TryGetStopped` and `StoppedChartKey` now share one lock, proven by a test that holds it (4 of 4 sabotages red; a parallel stress test alone did not catch its removal). (4) B1 made every down arrow use the component's second colour in the shared arrow renderer, so built-in arrows changed colour and no longer matched what was said (`MarkerLookTests` red; B1's filter had no `Marker` tests); the renderer is back as it was and a Pine arrow now carries its own up and down colours per bar, TradingView's defaults when none is given (3 of 3 sabotages red). Claude's own 13 sabotages over B1 and the fixes: 11 red, the lock as above, and "alertcondition hidden" is an equivalent mutant (part A always records alertcondition with `display.none`).
- **Known deviations, not fixed.** A full recalculation (tab or timeframe switch) clears the stopped state, so a stopped script is run again: a runtime error stops again at the same bar and is not re-announced (same cause), but a step or time budget stop may pass the second time; the plan says a stopped script is never silently retried (Cody's decision 7). `DataLayer` takes only the first bar-colour output and only from the price pane; what TradingView does with several `barcolor` calls or one in a separate pane is not captured. Each live tick copies the whole output arrays (O(bars)); a tick that skips bars falls back to a full run. A double click on the dev hook button may add the series twice (not tried).

**Pine Script outputs (phase 5), part A, 2026-12-22.** The runtime now records everything a script
draws, bar by bar, ready for the chart: every `plot` style and its width, line style, display flags,
offset and format; `plotshape`, `plotchar` and `plotarrow` with their looks; `alertcondition` and its
message; `hline`; `fill` between plots or levels, plain or gradient; `bgcolor`; `barcolor`; and
`plotcandle` and `plotbar` with all four prices. Nothing is on the chart yet (part B).

- **Checked against TradingView.** Five probe scripts (o1 to o5, built from `bar_index` and literals
  only) captured on AEP daily; their per-bar values, colours and styles are committed as fixtures and
  match, apart from one colour where TradingView's `math.sin` differs by one unit in the last place.
- **Default names and looks are TradingView's**, taken from its output: an untitled hline is "Level",
  two untitled plots are both "Plot", fills are "Plots Background" or "Hlines Background", an
  untitled alertcondition says "Alert Fired!"; hlines are dashed; fills #2962FF.
- **`display.*` add and subtract** as flags (`display.all - display.status_line` works).
- **`color.from_gradient` alpha** truncates on the 0 to 255 scale, found by probe.
- **Sabotages:** 17, all red. The alert-message sabotage first survived (the fixtures did not carry
  the text); the captured message is now a fixture row.
- **Caveats.** plotcandle and plotbar take wick and border colours from the first bar only. Colours
  TradingView reports as `rgba()` text compare within 1 on alpha. Speech, drawing and the import are
  parts B and phase 7.

**Pine Script library (phase 4), part B review; phase 4 done, 2026-12-22.** Claude reviewed, re-ran and sabotaged DeepSeek's part B. Every local bank case now matches TradingView and the self-check passes (`docs/PINE_SCRIPT_DESIGN.md`, "Phase 4 result").

- **Bank.** 37 of 37 local cases, 361 of 361 plots (32 earlier cases, 172 plots; 5 part B cases, 189 plots). Self-check: 12 same, 0 different, 3 explained.
- **Eigenvectors follow Apache Commons Math 3.** Part B left the `m1` probe's eigenvector signs (j16 to j18) as Unsure. TradingView runs on the JVM, and its signs are those of Commons Math 3's `EigenDecomposition`: a JAMA port matched 5 of 60 bars, a Commons Math 3 port 60 of 60. The symmetric path in `PineLibraryMatricesSpectral.cs` is now that port (Apache-2.0, attributed in the source; Sources table in the plan). The non-symmetric path is unchanged and not captured.
- **`ta.vwap` on old daily bars fixed.** Part B made the bank engine feed bar times in milliseconds, as Pine's own times are, but the VWAP day key still treated any time within about three years of 1970 as seconds, so the AEP daily case (bars from 1966) broke: 31 of 32. The guess is gone, `PineBar.Time` says it is milliseconds, and `VwapResetsEachDayOnDailyBarsNear1970` pins it.
- **A forming last bar in a case.** The BTCUSD 4h case's last bar was still forming when captured, so TradingView had run it as live updates (`barstate.isnew` 0). New optional `last_bar_forming` in `case.json`; the ATT engine then replays that bar as two live updates after the history. Loader and engine tests added; the README now also documents `syminfo`, which part B had left out.
- **`array.percentile_nearest_rank` was wrong.** Part B rounded `(count - 1) * p / 100` half up over the non-na values, and its notes called that captured; the `a1` probe only agreed by chance, which a surviving sabotage (half up to half even, 0 red) exposed. Two new probes captured on TradingView, `a2` (array sizes 1 to 10 against every percentage) and `a3` (na in every position), 147,105 values over 1010 bars each, show the standard nearest rank: item `ceil(size * p / 100)` of the array sorted with na last, with na counted in the size, so a high percentage can give na. The old rule was wrong on about a quarter of size and percentage pairs. Fixed in `PineLibraryArrays.cs`.
- **Probes committed.** The part B probes `a1`, `m1`, `s1`, `s2` and `t1` (built from `bar_index` or literals, captured on BTCUSD 4h and AEP daily with the same values) and the new `a2` and `a3` (AEP daily) are fixtures now: 15 files, 439 plot lines.
- **Coverage report reworked.** It read the gitignored bank, so no one else could regenerate it, and showed implemented names as "not yet". It now reads committed files only (`--bank <folder>` adds the local bank for looking, never for committing), and each name is "matches a TradingView capture" (203), "named in unit tests only" (267), "built, not checked" (42) or "not yet (phase N)" (the rest, all in phases 5 to 12). The test-name scan no longer reads `"\nmap.clear"` as `nmap.clear`.
- **`max_bars_back`** is accepted and changes nothing (history depth is the one `MaxHistory` budget).
- **Prose corrected.** Part B's notes said a time in the repeated autumn hour takes the first daylight offset; the code and the `t1` capture take the standard offset (the later instant).
- **Sabotages (`Pine` filter red counts, each built and restored with `cmp`):** (a) eigenvalue sort ascending, 1; (b) Householder sign flipped, 1; (c) the seconds guess back in the VWAP day key, 1; (d) `max_bars_back` removed, 2; (e) `map.clear` removed, 2; (f) the coverage escape strip removed, 1; (g) number text rounding half even, 3; (h) repeated autumn hour taking the earlier instant, 1; (i) nearest rank half even, 0 at first (see above), then after the fix: the old rule back, 2, size without na, 3, a high rank falling back to the last value instead of na, 1; (j) array sort with na first, 2; (k) the forming bar replayed once, 1; (l) the loader ignoring `last_bar_forming`, 1.
- **Caveats.** Nothing user-facing yet. Other rules part B called captured were checked by the probes and the bank; this one slipped through because one probe happened to agree, so a rule matched by one probe is only as good as the cases that probe reaches. Not captured: 18 `color.from_gradient` values a third of the way along (one lower on TradingView, rounding not found), `ta.lowest` on its own, non-symmetric eigen-decomposition, early closes outside the captured dates, unscheduled closures in weekly and monthly `time`. How many live updates TradingView ran on the forming bar is unknown; two is the fewest that gives its `barstate.isnew`. The bank is local (TradingView's data), so its 37 of 37 cannot be re-run by others; the committed probes can.

**Pine Script runtime core (phase 4, part A), review, 2026-12-22.** Claude reviewed, re-ran and sabotaged DeepSeek's part A, captured the rules it had guessed on TradingView, and fixed the six that were wrong.

- **TradingView probes are now test fixtures.** `Fixtures/PineScript/Runtime/Library/` holds 8 probe scripts with 205 plot lines (`ta1` to `ta4`, `tcolor`, `tcolor2`, `tmap`, `tunsure`), inputs built from `bar_index` alone, and `PineLibraryTradingViewProbeTests` runs them; the vacuity test pins the file and line counts. `PineLibraryTaRollbackTests` feeds 66 `ta` outputs random forming updates for 20 live bars and requires the plain history result.
- **Guessed rules checked on TradingView (`tunsure`, every rule then checked on all 16,345 AEP daily bars with 0 mismatches).** `ta.rising` and `ta.falling` count consecutive moves against the previous bar and are true once the count reaches length (an na on either side leaves the count alone); part A compared with the window's maximum, which is wrong. `ta.highest`, `ta.highestbars` and `ta.lowestbars` answer from bar length minus 1 on over the last length non-na values, or as many as there are so far; part A waited for length non-na values. `ta.pivothigh` and `ta.pivotlow` answer from bar left plus right on. `ta.percentile_linear_interpolation` sorts the window and reads position length times percentage over 100 minus 0.5, interpolated and held inside the window, for int and float sources alike; part A truncated the position. `color.from_gradient` treats an na colour as the other colour fully transparent (part A returned na), gives transparent black for a flat range, and mixes channels weighted by each end's alpha. The casts `color(na)` and `string(na)` now exist. `ta.highestbars` and `ta.lowestbars` keep the newest bar on a tie, and `color.rgb` truncates fractional channels (probe `tcolor2`): both were already right.
- **Self-check.** `pine-selfcheck` pairs any even number of plots, so the `ta.supertrend` example is compared too. The three manual examples that differ from the real built-in are reported as explained with the reason: `ta.ema` (the example seeds with the first value), `ta.mfi` (the example divides by zero when no money flows down) and `ta.stdev` (the example's SUM helper returns 15 for a deviation between 1e-10 and 1e-4). On AEP daily: 12 same, 0 different, 3 explained. The bank report names the missing built-ins of a refused case.
- **Bank.** 32 of 32 cases, 172 of 172 plots. Four of part A's unit tests pinned the old guesses and now pin the captured rules.
- **Sabotages (Pine filter red counts, each built and restored with `cmp`):** (a) the percentile position without the minus 0.5, 3; (b) `ta.highest` warm-up never reached on the general path, 3 (the fast-path differential test); (c) the same on the fast path, 1; (d) `ta.highest` waiting for length minus 1 non-na values instead of bars, 1; (e) `ta.highestbars` waiting one bar longer, 4; (f) `ta.highestbars` giving na for a partial window, 1; (g) pivots without the bar gate, 3; (h) rising keeping its count on a non-rise, at least 5 (the summary line was cut off); (i) the gradient ignoring alpha, 1; (j) an na top colour taken as opaque, 1; (k) removing the `color` cast, 2; (l) removing the `string` cast, 1 (a new test, `TypedNaCastsGiveNa`, after the first run found nothing red); (m) dropping one listed known gradient difference, 1.
- **Caveats.** `color.from_gradient` at exactly a third of the way is one lower on some channels in TradingView (174 for 175); the rounding was not found, and the probe test lists those 18 values as known differences that must still differ. `ta.lowest` follows `ta.highest` by symmetry and was not captured on its own. A gradient end colour that is fully transparent gives transparent black at that end, as before; not captured.

**Pine Script library phase 4, part B, 2026-12-22.** The runtime now covers strings, number and date formatting, the full array and matrix libraries, time and sessions, syminfo, chart values, globals and inputs.

- **Strings and arrays.** `str.*` number formatting uses half-up rounding on shortest round-trip text, Java DecimalFormat patterns and MessageFormat placeholders. `array.*` adds statistics, percentile rules, sorting, binary search, sorting indices, join and the remaining constructors. Array and matrix mutators are journalled for forming-bar rollback.
- **Matrices.** Every `matrix.*` catalogue function is present, including determinant, inverse, pseudoinverse, rank, power, eigenvalues, eigenvectors, elementwise operations, Kronecker product, reshape, submatrix, swaps and predicates. Singular inverse raises `PINE3013` with a spoken message.
- **Time and symbol.** `time`, `time_close`, `time_tradingday`, calendar variables and functions, sessions, timeframes, time zones with DST and rollover, `syminfo.*`, chart values and `input.*`. `PineSymbolInfo` and `PineChartOptions` are new runtime options; missing symbol fields read na or empty text and are listed once. `AttPineEngine` reads the case `syminfo` block and feeds bars in milliseconds.
- **Bank and probes.** Local part B bank cases: 4 of 5 cases match, 188 of 189 plots. `t1`, `s1`, `s2` and `a1` probes match fully; `m1` has the expected magnitudes and values except three eigenvector sign entries on some bars. The last BTCUSD capture bar's real-time `barstate.isnew` is not representable from the case metadata.
- **Coverage.** New `StrategyLab pine-coverage [--out file]` command and `docs/PINE_COVERAGE.md`: 883 catalogue names, 120 bank, 344 unit tests only, 419 not yet. A guard test compares the committed report with the live scan.
- **Tests and caveats.** New `PineStrLibraryTests`, `PineArrayLibraryTests`, `PineMatrixLibraryTests`, `PineTimeLibraryTests`, `PineSymbolInfoTests`, `PineLibraryCollectionRollbackTests` and `PineCoverageReportTests`: 20 new test cases. The handoff filter ran 818 before and 838 after, all passing (the narrower `Pine` name filter runs 715). Refusal fixtures now use still-unsupported names. Unsure items: eigenvector signs, real-time final-bar `barstate.isnew`, capture-derived early-close dates, unscheduled weekday closures, array slice aliasing and object matrix sort fields. Providers today can fill only symbol, provider/prefix, display description and main ticker; other syminfo fields remain na or empty.
- **Sabotages (filter red counts, each built and restored with `cmp`):** (a) `str.tostring` rounds half even, 1; (b) `str.tonumber` accepts `1e3`, 1; (c) `array.sort` puts na first, 1; (d) `array.stdev` defaults to the n - 1 divisor, 1; (e) singular `matrix.inv` returns na, 1; (f) eigenvalues are ascending, 1; (g) a gap time moves backwards, 1; (h) `timestamp` ignores its zone argument, 1; (i) `time(tf, session)` ignores the session, 2; (j) `syminfo.mintick` defaults to 0.01, 1; (k) the missing-symbol-info list repeats per bar, 1; (l) an `array.sort` mutator is not journalled, 1; (m) the coverage report marks a not-yet entry as verified, 1; (n) `str.replace` counts occurrences from 1, 1.

**Pine Script runtime core (phase 4, part A), 2026-12-22.** The Pine runtime now has the `math.*`, `color.*` and output calls, and the full `ta.*` library (oscillators, window statistics, trend, volume variables and session-anchored VWAP and pivot levels), with rollback of every new state. `pine-selfcheck` compares TradingView's own reference examples with the runtime.

- **Math and colour.** Variadic `math.avg`, `math.sum`, `math.round_to_mintick`, the seeded `math.random`, the transitive functions and `math.pi`, `math.e`, `math.phi` and `math.rphi`. Colours are stored as 8 bit channels and 8 bit alpha; `color.new` truncates transparency when the argument is constant or simple, `color.t` reads back the rounded stored alpha, `color.rgb` keeps fractional transparency, and `color.from_gradient` uses premultiplied alpha with truncated channels and returns transparent black for an na value. The named colour palette was checked against the reference.
- **Output.** `plot`, `plotshape`, `plotchar`, `plotarrow`, `alertcondition`, `hline`, `fill`, `bgcolor`, `barcolor`, `display.*`, `shape.*`, `location.*`, `plot.*` and the output argument rules; boolean output records 0 for false and na, numeric `plotshape` keeps na. `plotchar` accepts its second argument without `char` (probe ta4).
- **Indicators and state.** `ta.sma`, `ema`, `rma`, `wma`, `vwma`, `swma`, `hma`, `alma`, `linreg`, `stdev`, `variance`, `dev`, `cci`, `bb`, `bbw`, `kc`, `kcw`, `macd`, `rsi`, `mom`, `roc`, `cmo`, `mfi`, `stoch`, `wpr`, `tsi`, `cog`, `rci`, `dmi`, `median`, `range`, `max`, `min`, `mode`, `percentrank`, both percentile functions, `correlation`, `rising`, `falling`, `valuewhen`, `cum`, `pivothigh`, `pivotlow`, `sar`, `supertrend`, `vwap`, `pivot_point_levels`, `barssince`, `highestbars`, `lowestbars`, `cross`, `crossover`, `crossunder`, `change` and the `ta.*` variables (`tr`, `obv`, `accdist`, `iii`, `nvi`, `pvi`, `pvt`, `wad`, `wvad`). The fast paths for `ta.sma`, `ema`, `rma`, `highest` and `lowest` were updated with their na rules and the differential test stays green. `PineRuntimeOptions.TimeZone` defaults to `Etc/UTC`; the bank engine maps `BATS:`, `NYSE:` and `NASDAQ:` symbols to `America/New_York`.
- **Local probe checks.** All six probe files in `.ref/ta-probes/` (`ta1` to `ta4`, `tcolor`, `tmap`) match their expected values; no expected file was edited and no probe file was committed. The na rules came from ta2: `sma` and `highest`/`lowest` hold over na, `ema` and `rma` return na and keep state, `wma` fills na slots from the last value, `dev`, `cog` and `cci` include na, `cum` returns na without losing the sum, `percentrank` uses previous values, `rci` needs an extra warm-up bar, `correlation` runs independent sums, and pivots and rising/falling skip na in their own way.
- **Bank.** With the ATT engine: 32 of 32 cases match, 172 of 172 plots, 0 not run.
- **Self-check.** `pine-selfcheck --reference .ref/pine-reference` reports `Self-check: 13 same, 1 different, 1 not compared`; with `--bars .ref/bank-cases/ta-ohlcv-aep-1d` it reports `Self-check: 11 same, 3 different, 1 not compared`. The differences are in TradingView's own reference example scripts (`ta.ema`, `ta.mfi`, `ta.stdev` on the bank bars) and are reported, not changed.
- **Tests.** 59 new tests: 57 in nine hand-worked library test classes (math 6, colour 6, output 6, `ta` core 10, bands 8, oscillators 7, windows 8, trend 6, coverage guard 1), one rollback case, and the self-check fixture test. The filter had 751 passing before the first change and 810 after; `PineRuntimePerformanceTests` measured history of 20,000 bars at 206.8 ms, one live update at 0.040 ms and binding a 2,000-line script at 34.3 ms on this machine.
- **Sabotages (filter red counts, each built and restored with `cmp`):** (a) `ta.stdev` divides by n minus 1, 2; (b) `ta.atr` averages with `sma` instead of `rma`, 1; (c) `ta.cci` uses standard deviation, 1; (d) `ta.rsi` gives na when there are no losses, 1; (e) `ta.barssince` gives 0 before true, 1; (f) `ta.highestbars` returns a positive offset, 1; (g) `math.sum` keeps state per call, 1; (h) `color.new` takes transparency as 0 to 255, 2; (i) `plotshape` records na for na, 1; (j) `ta.linreg` ignores offset, 1; (k) `ta.cross` only detects upward crosses, 1; (l) `ta.vwap` never resets, 1; (m) removing `ta.rma`, 9 (the coverage guard included); (n) `ta.wma` weights the oldest bar most, 2.
- **Caveats.** Nothing user-facing yet; the old regex transpiler still serves the app and part B of phase 4 does strings, the rest of arrays and matrices, time, sessions, symbol information and inputs. Behaviour not pinned by the probes and chosen as the simplest rule (the review above checked these on TradingView and corrected the rising/falling, pivot, percentile and gradient rules): the time-zone mapping above; integer percentile arguments truncate their interpolation index (inferred from the `percentile_linear_interpolation 30` probe); `ta.rising` and `ta.falling` carry the previous result when the current or immediate previous bar is na and skip older na values; pivots compare the last non-na window with the right-offset value; `color.rgb` truncates fractional channels, `color.from_gradient` returns na when a boundary colour is na and uses the bottom colour when bottom equals top; `ta.highestbars` and `ta.lowestbars` keep the newest bar on a tie.

**Pine Script runtime core (phase 3), review, 2026-12-21.** Claude reviewed, re-ran and sabotaged both DeepSeek handoffs; phase 3 is done (`docs/PINE_SCRIPT_DESIGN.md`, "Phase 3 result").

- **Fast paths checked against the general built-ins.** New `PineRuntimeFastPathTests`: every probe, the performance indicator and an edge-case script (na in `math.max`, `nz`, `ta.sma`, `ta.rma`, `ta.highest`, crossings, `fixnan`, negative array indexes, every array edit) run with the fast paths on and off (`PineRuntimeOptions.DisableFastPaths`, tests only) through history and live updates; plots must be equal to the bit.
- **The `math.max` and `math.min` fast path never ran.** Both are variadic; the binder leaves the variadic parameter's slot empty, so the fast path always handed back to the general one. It now reads `VariadicArguments`. Results did not change; the speed-up now applies.
- **Daily charts' `timeframe.multiplier` was 1,440 in the bank engine.** TradingView gives 1 for "1D" (and 240 for "240"). `AttPineEngine.Timeframe` writes the period and multiplier as TradingView does, with tests for minutes, days, weeks, months and seconds. No bank case used it, so the scorecard did not move (6 of 30).
- **Rollback tests that could not fail.** The map and matrix forming-update tests wrote the same value on every tick, so a missing undo was invisible (a sabotage that dropped the matrix undo stayed green). They now count and add rows, so each tick that is not undone shows.
- **Wording.** The `for ... in` na error reads "The array a for loop walks over is na".
- **Checked independently.** The filter reproduced (728, now 751 with the new tests); performance re-measured under load: history 142 to 208 ms, a live update 0.03 to 0.06 ms, bind 26 to 43 ms. DeepSeek's map key corrections were checked against TradingView's raw reference and probe v6h.
- **Sabotages (Pine filter, each built and restored with `cmp`):** fast `array.shift` not journalled, 5 red; one-argument `ta.highest` reading lows, 1; map re-put not journalled, 1; field set not journalled, 2; time budget never checked, 2; cancellation ignored, 1; engine ignoring refusals, 1; matrix set, `add_row` and `remove_row` not journalled, 1, 2 and 3; daily multiplier in minutes, 3; fast `math.max` computing a minimum, 5; fast `math.max` dropping its variadic arguments, 2. One stays green by design: removing the fast path's na check changes nothing, because .NET's `Math.Max` already gives NaN for na.
- **Caveats.** Not wired to the app and nothing to hear. Performance is this machine's, under load. Phase 3's open choices are listed in the plan's result and the TODO.

**Pine Script runtime core (phase 3, part B), 2026-12-21.** The runtime now covers the rest of `docs/PINE_SCRIPT_DESIGN.md` phase 3: enums, user methods on every receiver type, maps and matrices, object rollback, spoken runtime errors with budgets, the ATT bank engine, and the phase's performance targets. The old regex transpiler is still untouched.

- **Binder gaps and collections.** Map methods use the map's key and value types (`K` and `V` in the catalogue corrections, probe v6h); `map.values` substitutes its element type before branch comparison; history on maps and matrices reports the new `PINE2038`; user methods are found on built-in receivers (float, array, and so on) as well as user types. `PineMap` keeps insertion order, has one key space across int and float keys, returns the previous value from `put`, and keeps shared references; `PineMatrix` implements the seeded functions, row/column access and out-of-range errors. Enums support values, comparisons, history and `var`, titles in `str.tostring` and `input.enum` defaults (probe v6g).
- **Rollback and varip.** Every forming update rolls back array, map, matrix and user-object contents through the run's undo journal as well as frame slots and built-in state. `varip` objects (arrays, maps, matrices and user-type fields) keep every forming update's changes and commit once. The undo journal ends before history close commits.
- **Spoken runtime errors and budgets.** `PineRunner` catches runtime failures and exposes `Error` (`PineRuntimeError` with code, message, bar index, line and column); it stops processing bars after the error. Codes `PINE3001` to `PINE3012` cover array and matrix index range, na indexes and collections, collection and history limits, `runtime.error`, step and time budgets, cancellation, na object fields and negative matrix sizes. New `PineRuntimeOptions` limits: `MaxStepsPerBar`, `MaxCollectionElements`, `MaxHistory`, `HistoryTimeBudget`, `UpdateTimeBudget` and `CancellationToken`. Messages name symbols in words and append the bar.
- **ATT bank engine.** `AttPineEngine` binds, lowers and runs a case, returning `Ok` with plots, `NotImplemented` with the sorted missing built-in names, `Error` with binder diagnostics or the runtime message, and honouring cancellation. `PineEnginesTests` now has one test per status and `PineBankReportTests` expects the ATT self-test case to pass.
- **Performance.** `PineLowering.FastPaths.cs` bypasses generic built-in dispatch for arrays, `nz`, `input.*`, `plot`, `math.max/min` (which did not run until the review below), `ta.sma/ema/rma/change/highest/lowest/crossover/crossunder`, `fixnan` and numeric operations; call sites reuse their argument array; loops inline the step check and unwrap single-statement bodies; bar-series history uses an enum kind; `SmaOfLast` and `HighestLowest` walk the committed list directly. Measured with the new `PineRuntimePerformanceTests` on this machine after a warm-up (median of 3): history of the typical indicator over 20,000 bars 144.7 ms (samples 144.7, 151.1, 138.7), one live forming update 0.029 ms (samples 0.026, 0.036, 0.029), parse and bind of a 2,000-line script 30.2 ms (samples 50.3, 17.3, 30.2). Ceilings are 5 times the targets: 1,500 ms, 25 ms and 500 ms.
- **TradingView behaviours pinned by the probe fixtures.** All 12 `Runtime/Probes/*.pine` scripts with 161 plot lines pass, including the three previously failing `v6g`, `v6h` and `v6i` fixtures (enums, user methods with per-call-site `ta` state, and maps/matrices). The existing probe scripts keep their 127 lines; the new fixtures add 34 more. No expected value changed and the vacuity test is untouched.
- **Tests.** New `PineBinderRuntimeGapTests` (7), `PineRuntimeCollectionTests` (11), `PineRuntimeErrorTests` (14) and `PineRuntimePerformanceTests` (3); `PineRuntimeRollbackTests` grew to 21 cases, running every probe script except the `varip` ones and covering forming updates over several bars, `var` arrays, user fields, maps and matrices, plus `varip` array and field retention. The filter had 670 passing and 3 expected probe failures before (673 total), and 728 passing with 0 failures after; 55 tests were added and the 3 probes were fixed. `PineEnginesTests` and `PineBankReportTests` were updated for the implemented ATT engine; no parser or binder expected value changed.
- **Sabotages (filter red counts, each built and restored with `cmp`):** (m) sort map keys, 2; (n) move a re-put key to the end, 4; (o) skip the undo journal, 9; (p) journal varip objects too, 2; (q) take the map key type from V again, 4; (r) drop user-method lookup on built-in receivers, 5; (s) let a 100,001st element in, 1; (t) never check the step budget, 1; (u) share one state between two call sites of the same method, 7; (v) `str.tostring` of an enum gives the name not the title, 2; (w) keep running bars after a runtime error, 3; (x) accept history on a map, 1.
- **Caveats.** Nothing user-facing yet; the old regex transpiler still serves the app and phase 4 writes the full library. Performance was measured in the test build on a shared machine, so absolute milliseconds vary with load; the tests keep generous ceilings. Behaviour not pinned by the fixtures and chosen as the simplest rule: runtime error wording and codes are this runtime's own; step budgets count loop iterations and user-function calls; time budgets use wall-clock time per history run and per forming update; map keys are equal across int and float values; `map.keys` and `map.values` return new arrays; history on arrays and user objects remains allowed while maps and matrices report `PINE2038`; and the performance indicator uses the array push/shift and latest-element read described in the handoff.

**Pine Script runtime core (phase 3, part A), 2026-12-21.** The interpreter core for Pine Script v5 and v6 is in `AccessibleTrader.Core/PineScript/Runtime/` (namespace `AccessibleTrader.Core.PineScript.Runtime`), beside the untouched old regex transpiler. `PineRunner.Create(PineBoundScript, PineRuntimeOptions)` lowers a bound script and reports refusals in `Unsupported`; `RunHistory`, `UpdateForming` and `CloseBar` drive the bar loop; `Plots` gives `PinePlotSeries` by title. The binder now exposes `PineBoundScript.CallOf(PineCallExpression)`, a `PineCallBinding` with kind, chosen user function or builtin, overload index, receiver, parameter-ordered arguments and variadic arguments, plus declaration symbols for tuples, loop variables and function parameters. No diagnostic changed.

- **Values and operations.** `PineValue` is a 16-byte readonly struct with a double number and object reference; `PineOps` holds the arithmetic and comparison rules once: v6 true division, v5 const int division truncating toward zero, division and modulo by zero giving na, truncated `%`, `int()` truncating toward zero, na propagation, absolute comparison tolerance 1e-10, every comparison with na false including `!=`, strings comparing ordinally with na as empty, and exact bool and colour comparison. `PineFrame` holds slots, `var` flags, ring-buffer series, per-call-site builtin state and child frames; every bar commits every series in every frame, so locals and parameters whose scope did not run keep their last committed value, and frames created on bar k read na before k. History on an expression uses a hidden slot; history on bars reads the bars directly. User functions get one instance per written call site (including inside loops and nested calls), and stateful builtins get one state per call site per frame instance. Loops, for-in copies, break and continue loop values, while, tuples, if and switch values with defaults, user types with `new` and shallow `copy`, arrays, inputs, `indicator`, `plot`, `timeframe` and `barstate` are lowered to delegates over slots with no dictionary lookup on the hot path.
- **Seed built-ins.** `PineBuiltinRegistry` maps names to implementations: `na`, `nz`, `fixnan`, `int`, `float`, `bool`, `math.abs/max/min/round/floor/ceil/sqrt/pow/sign/log`, `str.length`, `str.tostring`, the array functions as functions and methods, `input` and `input.int/float/bool/string/source` with title overrides, `indicator`, `plot`, `timeframe.multiplier/period`, `barstate.*`, and the stateful `ta.sma/rma/ema/change/highest/lowest/crossover/crossunder`. Unsupported built-ins such as `ta.vwma` are refused before anything runs, one entry per distinct name at its first line and column, with the message `<name> is not available in the terminal yet.`.
- **TradingView behaviours pinned by the probe fixtures.** The 8 `Runtime/Probes/*.pine` scripts with their 127 TradingView plot lines all pass: `int` variables keep fractions, v5 const int division truncates, series and input division keep fractions, division and modulo by zero give na, the 1e-10 comparison tolerance and its boundary cases, na comparisons including `!=` are false, v5 bool na acts as false with `not na` true, v6 and/or are lazy while v5 and/or evaluate both sides, v6 and v5 if/switch defaults and bool history absorb the first bar, local and function history carry the last committed value over skipped bars, history on calls still runs stateful calls every bar, function call sites keep separate `var` state, `ta.ema` inside a function keeps a state per written call, `for` counts down and re-evaluates its v6 bound, for-in iterates a copy, loop values ignore break and continue iterations, string na joins and compares as empty, negative array indexes work in v6 only, user objects keep reference history, and `ta.rma`/`ta.ema` seed from the SMA.
- **Rollback and forming bars.** Before every forming run the runner restores frame slots, `var` flags, built-in states and the frame tree to the last commit, except `varip` slots; frames created during a forming run are dropped, and history bars commit without taking a snapshot. Object contents (arrays and user objects) are not rolled back yet.
- **Tests.** New classes `PineRuntimeProbeTests` (8 probe files and 127 plot lines, vacuity checked), `PineRuntimeOpsTests` (19), `PineRuntimeLanguageTests` (72), `PineRuntimeSelfCheckTests` (Pine SMA, RMA and EMA against `ta.*` on 300 synthetic bars, equal within 1e-9 relative on every bar), `PineRuntimeRollbackTests` (3 probe scripts, a stateful built-in and `var` script, and a `varip` counter), `PineRuntimeRefusalTests` (3). The filter passed 558 before and 669 after (111 new test cases); no existing test changed. `docs/README.md` test count updated by the drift check.
- **Sabotages (filter red counts, each built and restored with `cmp`):** (a) share function state between two call sites, 5; (b) re-initialise `var` every bar, 19; (c) make na `!=` true, 5; (d) compare floats without tolerance, 8; (e) make v6 `and` eager, 3; (f) iterate for-in over the live array, 3; (g) evaluate the v6 `for` bound once, 2; (h) push series only for frames that ran this bar, 1; (i) seed `ta.rma` with the first value, 2; (j) let division by zero give infinity, 3; (k) stop truncating v5 const int division, 4; (l) keep a non-`varip` slot change across rollback, 2.
- **Caveats.** Nothing user-facing yet; the old regex transpiler still serves the app and part B (enums, methods, matrix and map, object rollback, budgets, spoken runtime errors, the bank engine, performance) is still to come. Object contents (arrays and user objects) are not rolled back yet, so probe scripts that mutate arrays do not yet survive a forming rollback. Behaviour not pinned by the fixtures and chosen as the simplest rule: `math.round` ties round away from zero, `str.tostring` uses invariant round-trip formatting, `array.insert` counts a v6 negative index from the end, empty `array.pop/shift/first/last` give na, `math.log` of zero or a negative gives na, and `barstate.islast` is true on the last bar passed to `RunHistory`. History on an array slot stores a copy of its contents at commit to match fixture r22, while history on a user object stays a live reference as fixture r21 requires.

**Pine Script binder and type checker (phase 2), 2026-12-21.** The binder and type checker for Pine Script v5 and v6 are in `AccessibleTrader.Core/PineScript/Semantics/` (namespace `AccessibleTrader.Core.PineScript.Semantics`), beside the parser and the untouched old regex transpiler. `PineBinder.Bind(PineSyntaxTree)` returns `PineBoundScript` with diagnostics sorted by position, `TypeOf` and `SymbolOf`; `PineCompiler.Check(string)` parses and binds only when parsing is clean. Every node-keyed dictionary uses reference equality. Built by DeepSeek from Claude's handoff; reviewed, checked against TradingView's own compiler and fixed by Claude.

- **The catalogue.** `Resources/PineScript/pine-builtins.json` holds names, parameters, qualifiers and types read from TradingView's v5 and v6 Reference Manuals, interface facts only (no descriptions or examples). The reference page shows one form of a function at a time, and the first capture gave every form the first form's argument types (all eight `math.abs` forms wanted `const int`); each form is now read on its own (140 functions changed). `<array_type>` and `<matrix_type>` mean the element type, so `matrix.get` returns `T`. Corrections live in `PineBuiltinCorrections.cs`, never in the JSON: optional `input.*`, `array.sort` and `array.fill` arguments; v5 `when` on the `strategy.*` order calls and v5 `transp` on the plot family; `matrix.get` returns `series T`; and the one-argument `ta.highest`, `ta.lowest`, `ta.highestbars` and `ta.lowestbars`, which the v6 reference omits but TradingView compiles (checked 2026-12-21).
- **Types, scopes and calls.** Primitives, `na`, `void`, reference and unique built-in types, arrays, matrices, maps, tuples, unions, `options<...>`, user types, enums and type variables. Qualifiers run `const < input < simple < series`; int to float and `na` to non-bool, non-unique types convert implicitly; v5 accepts numbers as bool. `int / int` stays `int` in both versions for every qualifier. A variable ever changed with `:=` is series in v6. Untyped function parameters are bound per argument signature. Qualifiers are checked on values (int, float, bool, color, string) but not on arrays, matrices, maps, labels or `chart.point`, as TradingView does. Names must be declared above their use; functions and values have separate namespaces. Calls match positional then named arguments against every form, take the applicable form with the weakest return qualifier that is no weaker than the strongest argument, and cover methods, `Type.new`/`Type.copy` and imported aliases.
- **Diagnostics.** Codes `PINE2001` to `PINE2037`, one message template each, written to be heard: reason first, plain words, types as "a whole number, int", qualifiers explained ("fixed when the script starts, simple"), no bare punctuation. Claude reworded five after review (duplicate argument, a missing argument of any type, `transp`, branch types, a v6 request with `dynamic_requests` off). `StrategyLab pine-bind <file or folder>... [--tsv <out>] [--verbose]` prints one fact per file and a summary.
- **Checked on TradingView's compiler (2026-12-21).** All 64 error fixtures were compiled on TradingView: three were wrong and were corrected (15 now uses `ta.valuewhen`'s condition, because `plotshape` does take numbers; 57 types the exported parameter; 58's missing declaration is at 1:1). Four binder rules from Claude's handoff were wrong and are fixed: `int / int` was typed float, and qualifiers were checked on arrays, maps, matrices and drawings. DeepSeek had added three corrections to quiet corpus scripts (`math.isfinite` exists; `ta.highest` and `ta.lowest` take a bool source); TradingView rejects all three, so they are removed and tests now pin the rejection.
- **Corpus.** The local corpus (228 public scripts plus the 15 bank scripts): 237 of 243 bind clean, 2 do not parse (a Markdown guide and an empty `entryLong =`), and 4 have a real error that TradingView also reports: `lnGamma` given a series where it wants simple, `color.new` with a `linewidth` argument, `math.isfinite`, and `ta.highest` on a bool. The wider source set (754 files): 508 bind clean, 225 are v4 or older (out of scope), and 18 have errors, all of kinds TradingView rejects (`ta.sum` and `math.isfinite` do not exist, `color.new` has no `linewidth`, a duplicate argument, an undeclared name, a series passed as simple).
- **Tests.** Error fixtures (all 64 give their one code at their line and column), bank scripts bind clean, rules, types, messages, catalogue, performance, and the phase 1 fuzz extended to bind every parse-clean mutant. A 2,007-line script parses and binds in 43 ms after a warm-up (target 100 ms). Sabotages, all red: DeepSeek's 11, plus Claude's: reference values qualifier-checked (6 red), `int / int` as float (8), return qualifier filter removed (1, after adding a test; it was unpinned), `dynamic_requests` ignored (6), the one-argument `ta.highest` dropped (1, after adding a test; it was unpinned), the bool-source correction put back (2).
- **Caveats.** Nothing user-facing yet; the old regex transpiler still serves the app. Not implemented: TradingView rejects `simple` on a parameter of a user-defined type ("use series"); the binder accepts it. Where TradingView reports a different column (often the statement start), the fixtures keep the more precise one. A v5 duplicate argument is a warning on TradingView and is not reported.

**Pine Script parser (phase 1), 2026-12-21.** Hand-written lexer, syntax tree, recursive-descent parser, dump and diagnostics under `AccessibleTrader.Core/PineScript/Syntax/` (namespace `AccessibleTrader.Core.PineScript.Syntax`), beside the untouched old regex transpiler. Pure code: no I/O, no static mutable state, safe to call concurrently, no new packages.

- **Positions and lexer:** `SourceSpan` keeps the UTF-16 offset, length, 1-based start and end line/column; a tab is one column and `\r\n`, `\n` and lone `\r` end lines. `PineLexer` reads decimal numbers (`14`, `1.5`, `.5`, `1.`, `1e10`, `1.5e-3`, `2E+4`), quoted strings with backslash escapes and multiline continuation that drops the newline and next line's leading whitespace, `#RRGGBB`/`#RRGGBBAA` colours, `//` comments on a side list, `//@name` annotations, and all listed operators. Keywords include the contextual `type`, `method`, `enum`, `const`, `input`, `simple` and `series`, which also work as ordinary names; `na` is an ordinary name. `PineLexer.Lines` implements Pine's indentation blocks: a newline inside `(`/`[` or after a binary operator, assignment, `?`, `:`, `,` does not end the statement; a line whose indentation is not a multiple of 4 continues the previous line; blank and comment-only lines are ignored anyway; blocks use INDENT/DEDENT with tab as 4, an inconsistent dedent and a first indented statement are errors. An unclosed bracket at a block-indentation line that starts a new statement is closed there so the rest of the script still parses.
- **Tree and parser:** immutable `sealed record` nodes for declarations (mode none/var/varip, optional type, tuple declarations), reassignments and compound assignments (name, member or parenthesised target), expression statements, comma-separated simple statements on one line, functions (export/method, typed/defaulted parameters, block or inline body), type and enum declarations, imports, break/continue, `if`/`else if`/`else`, `switch` with optional subject and default, `for ... to ... by`, `for ... in` with single or tuple variable, `while`, and expressions: names, literals (raw text plus parsed long/double/string/bool/ARGB uint), members, calls with type arguments and named arguments, history, unary and binary operators at TradingView's precedence, right-associative ternary, tuples and structures. `PineTypeRef` handles qualifiers, dotted names, generic arguments and `[]`. `PineParser.Parse` returns `PineSyntaxTree` with `Source`, `Statements`, `Version`, `Annotations`, `Comments` and `Diagnostics`, checks `//@version` (missing or outside 5 and 6 reports the exact required messages and keeps parsing), bounds nesting at 256 with "This line has too many brackets or calls inside each other.", recovers at the next line at the same or lower indentation, and reports at most one diagnostic per line. `PineSyntaxDump.Statements` emits the S-expression lines used by the golden tests.
- **Diagnostics wording:** `PineDiagnostic(string Code, string Message, SourceSpan)` with one stable `PINE1xxx` code per kind in `PineDiagnosticCodes`, each commented. Messages are one plain sentence, reason first, with punctuation and operators named in words (see the review bullet); they carry no line or column, no em dashes and no grammar jargon, because the UI adds "Line 12, column 9" and the source line before speaking them. Required messages are pinned exactly by tests.
- **Tests:** 47 golden table cases plus annotation/literal value, span and edge tests; error message and span tests for every required message, recovery keeping good statements, unclosed parenthesis followed by statements, deep nesting and odd inputs; 15 bank fixtures copied with the SPDX line plus the harness self-test script (16 files, over 300 statements, zero diagnostics); 2,000 seeded `System.Random` mutations over the 16 fixtures (character delete/insert, line delete/duplicate/swap, truncate, indentation shift) checking no exception, 2-second limit, spans inside the source, deterministic dump/diagnostics, plus a 2,000-line performance ceiling; command tests for `pine-parse`. New classes `PineLexerTests`, `PineParserGoldenTests`, `PineParserErrorTests`, `PineParserFixtureTests`, `PineParserFuzzTests` and `PineParseCommandTests`. Filter: 189 passing before (commit 5d0a1237), 293 after; 104 tests added; no existing test changed.
- **Corpus command:** `StrategyLab pine-parse <file or folder>... [--tsv <out>] [--compare <pyne-verdicts.tsv>] [--verbose]` parses `.pine` files recursively sorted by name, prints one fact per line with no tables, colour or em dashes, writes `file<TAB>ACCEPT|REJECT<TAB>milliseconds<TAB>first message`, compares verdicts by file name, and exits 0 except 2 for bad arguments. Run over `.ref/corpus/scripts` and `.ref/bank` with `--compare .ref/corpus/pyne-verdicts.tsv`: `Parsed 241 of 243 files with no problems; 2 files have problems.`, `Both accept: 239.`, `Both reject: 2.`, no files in either disagreement list, and `pynescript timed out or has no verdict: 2`. Both rejected files are rejected by pynescript too: `QuanTAlib__docs_pinescript.md.pine` is a Markdown guide with a `.pine` suffix whose first line is a `#` heading, and `pinescript-s__strategies_other_StratBase.pine` has empty assignment statements. Fixed one real parser bug found by the corpus: a `switch` value expression no longer consumes the next statement's `[` as a history index; a regression test was added from scratch.
- **Sabotages (filter red counts):** (a) `*` and `+` at the same precedence, 1; (b) `?:` left associative, 1; (c) a newline inside parentheses ends the statement, 1; (d) a 2-space indentation starts a new block instead of continuing the line, 1; (e) a tab counts as 4 columns in spans, 3; (f) recovery stops at the first error, 2; (g) the depth limit removed (guarded deep-nesting test), 2; (h) `type` reserved so it cannot be a name, 4; (i) `0x1F` accepted as a number, 2. Each built and was restored with `cmp`.
- **Review (Claude):** built by DeepSeek from a written spec (its first run, at maximum effort, used its whole reply on planning and wrote nothing; the second, given small ordered steps, finished in about 35 minutes), then re-read, probed with about 60 hand-written scripts, re-run over the corpus and sabotaged again. DeepSeek's (b), (e) and (g) re-run: 2, 3 and 2 red ((b) now also trips the fixture test). Three fixes, each with its own tests:
  - **Messages name symbols in words.** A screen reader at its default punctuation level says nothing for a bare comma, dot, bracket or colon, so "but found ," was heard as "but found". New `PineSpokenText` names every operator and bracket ("Expected a value after the plus sign, but found an asterisk.", "but found a closing parenthesis", "an arrow (=>)"), introduces short keywords and one-letter names as words ("but found the word by"), and gives a non-ASCII character its code ("The character é (U+00E9) is not used in Pine Script."). Other wording from the accessibility lead's review: "A colour is a hash sign followed by 6 or 8 digits or letters A to F.", "This if has nothing inside it. Indent the next line by 4 spaces.", "This function has nothing after the arrow (=>).", "There is extra text at the end of this line.", "This line has too many brackets or calls inside each other.", "This opening quote is never closed.", "Expected a name after the dot". Nine pinned tests were changed to the new wording (5 in `PineParserErrorTests`, 2 in `PineLexerTests`, 2 in `PineParseCommandTests`).
  - **A line ending in an operator before a new statement ends there.** `entryLong =` followed by `x = 1` was read as `entryLong = x` with "extra text" on the next line; now it is "Expected a value after the equals sign, but found the end of the line." on the line that has the problem, and `x = 1` is kept. Only when the next line is at block indentation and starts a statement; a trailing comma, or a next line indented further, still continues. The corpus's StratBase file is now reported at line 20 (its empty `entryLong =`) instead of line 21.
  - **`else` with no `if`** says "This else has no matching if above it at the same indentation." (new code PINE1029) instead of "Expected a value, but found else.".
  - New `PineSpokenMessageTests`, 18 tests. Filter 311 passing (293 after DeepSeek). Sabotages, each built and restored with `cmp`: symbols spoken as written again, 10 red; the `else` check removed, 1; operator lines never end, 2; operator lines always end, 1; no code for a non-ASCII character, 1; "after" back to the bare operator, 5; no "the word", 1. Corpus re-run after the fixes: still 239 both accept, 2 both reject, no disagreement.
- **Caveats:** nothing user-facing yet; the old regex transpiler still serves the app and is untouched. pynescript timed out on 2 corpus scripts (`PineScript___Indicator_Magnetic_Zones_-_Multi_Timeframe.txt.pine`, `pinescript-i__unicorn-model_unicorn-model.pine`); ours parses both, but nothing compared them. TradingView's own compiler was not consulted for any corpus script. `b = (` at the end of a line followed by a new statement still reports at the new statement ("Expected a closing parenthesis, but found an equals sign.") and loses it; a named argument at column 0 inside parentheses (`plot(close,` then `color = color.red)`) is accepted by us and by pynescript but not confirmed on TradingView. `docs/README.md` test count updated by the drift check.

**Pine conformance bank and harness (phase 0), 2026-12-21.** The Pine conformance bank's case format, comparer, engines, report and command are in `AccessibleTrader.StrategyLab/PineBank/`.

- **Case format and loader:** a case is a folder with `case.json`, a Pine script and an RFC 4180 capture CSV. `case.json` names the id, title, files, symbol, interval in seconds, capture date, source, licence, tolerance (default 1e-9), plots and optional notes; the id must equal the folder name. The CSV header is `time,open,high,low,close,volume,` plus the plot titles in order, with `time` in UNIX seconds, invariant-culture numbers, empty plot cells meaning `na` and an empty volume loading as `NaN`. `PineCaseLoader.Load` refuses missing files or fields, wrong headers (including plot order), wrong cell counts, non-numbers, empty OHLC cells, non-increasing times, zero bars and a mismatched id, naming the folder, file and row or field. `Discover` sorts by id, skips missing roots and refuses duplicate ids.
- **Comparer:** a number pair matches when `|ours - tv| <= tolerance * max(1, |tv|)`; `na` must match `na` exactly, and tolerance 0 means exact equality (`-0.0` equals `0.0`). It reports per-plot bars compared, na mismatches, over-tolerance bars, worst difference, first bad bar, missing plots, length mismatches and ignored extra plots.
- **Engines:** `AttPineEngine` returns `NotImplemented` with "The Pine runtime is not built yet (phase 3 onwards)". `PineTsEngine` runs `node <runner> <pinets folder> <bars.json> <script> <out.json>` through `IPineProcessRunner` (arguments as a list, timeout and cancellation enforced), returns `Unavailable` for a missing PineTS folder, module or runner, reads `null` as `NaN`, maps non-zero exit, timeout and unreadable JSON to `Error` with the first 500 characters of stderr, and deletes its temporary folder afterwards even on error.
- **Command and report:** `StrategyLab pine-bank` takes repeatable `--cases`, `--case`, `--engine att|pinets|all`, `--pinets`, `--node`, `--json` and `--verbose`, defaults to the committed fixture root and the local `strategy-lab-data/pine-bank/cases` root, prints one fact per line with no tables, colour or em dashes, prints a scorecard per engine, and exits 0 except 2 for bad arguments or a case load failure, where the other cases still run.
- **Self-test case and tests:** `AccessibleTrader.Tests/Fixtures/PineBank/harness-selftest` has 60 synthetic daily bars, a three-plot script and hand-computed CSV columns (including a comma in a title and one empty volume); a test recomputes the columns from the bars. New `PineCaseLoaderTests`, `PineComparerTests`, `PineEnginesTests`, `PineBankReportTests` and `PineConformanceTests` add 55 tests (56 with the review's). Filter: 133 passing before, 188 after; no existing test changed.
- **Sabotages (filter red counts):** (a) comparer treats na against a number as a match, 2; (b) purely absolute tolerance, 1; (c) loader reads an empty plot cell as 0, 2; (d) loader accepts equal consecutive times, 1; (e) loader accepts header plot titles in a different order, 1; (f) PineTsEngine maps JSON null to 0, 1; (g) ATT stub returns Ok with all zeros, 3; (h) temp folder kept on error, 3. Each built and was restored with `cmp`.
- **Review (Claude):** built by DeepSeek from a written spec, re-tested and sabotaged again. Two more sabotages: (i) the loader accepts an empty OHLC cell, 1 red; (j) the CSV parser drops a doubled quote inside a quoted title, which survived (65 of 65 green), so `Quoted_title_with_a_doubled_quote_and_a_comma_loads` was added and (j) then went red, 1.
- **First run on real captures:** 15 bank scripts written for indicators the terminal does not have (the list and what each pins are in `PINE_SCRIPT_DESIGN.md`, "Phase 0 result"), each captured from TradingView on BATS:AEP 1D (16,345 bars) and BITSTAMP:BTCUSD 4h (6,516 bars) into the local `strategy-lab-data/pine-bank/cases/`. `pine-bank` over the self-test plus those 30: ATT not run on all 31 (no runtime yet); PineTS 21 of 31 cases, 99 of 113 plots, 11 seconds. The misses are the runtime's first lessons: `ta.tr` is `na` on the first bar; `plotshape` and `alertcondition` series are 0 during warm-up, not `na`; offset plots are stored unshifted; and DeMarker, the Relative Volatility Index and Chaikin Volatility miss by 1.2e-9 to 9.9e-8 on AEP's 1960s prices, so the order of arithmetic inside the built-ins will have to match TradingView's.
- **Caveats:** no TradingView capture is committed (its bars and values are TradingView's data); PineTS needs Node and a separate install and is never shipped; nothing here is user-facing yet. The capture tools are local, in `strategy-lab-data/pine-bank/tools/`. `docs/README.md` test count updated by the drift check.

**Pine plan: public sources and existing engines evaluated, 2026-12-21.** Cody asked whether a public
reference or library could replace some of the work. Four were installed and run: TradingView's v6
Reference and User Manuals (the spec for the built-in catalogue); pynescript 0.3.0, an LGPL ANTLR4
grammar and parser that handled every v6 feature tried (its AGPL fork hoox-pyne overwrites its files
on install and is not used); PyneCore, which needs PyneSys's paid online compiler to run pasted Pine
and so is reference only; and PineTS 0.13.1 (AGPL-3.0), a Pine to JavaScript runtime. Against
TradingView's captured AEP 1D values PineTS matched 4 of 4 probe plots and 42 of 46 stress plots; it
misses MFI on a bar where `hlc3` does not change, ADX over long history (worst 0.02) and Supertrend's
first bars. It ran stress1 in 2.1 s inside .NET through ClearScript V8 and 49 s through Jint.
`docs/PINE_SCRIPT_DESIGN.md` gains a "Sources and existing engines" section: the direction stays an
own C# runtime (V8 for .NET has no Android, iOS or Mac Catalyst build, Jint is ten times over budget,
and PineTS already differs from TradingView), PineTS becomes a development-only second reference with
a scorecard per engine in phase 0, the parser follows pynescript's grammar and is compared with its
parser in phase 1, and the bank gains one case per PineTS miss. Caveats: one symbol and timeframe;
no real community script, crypto or intraday case tried; PineTS's live-update path and whether its
transpiler can be made to emit arbitrary JavaScript were not checked; the evaluation scripts live
outside the repository.

**Pine plan: TradingView's values can be captured without a sighted helper, 2026-12-21.** Cody cannot
use TradingView with a screen reader, and "Export chart data" needs a paid plan. A Brave window driven
over the DevTools Protocol, logged in to a spare free account, pasted a four-plot probe script into the
Pine editor, added it to the chart, scrolled back to the first bar and read every bar and plot value
from the chart's memory: BATS:AEP 1D, 16,345 bars. Recomputed outside TradingView on the same bars,
`ta.rsi(close, 14)` and `ta.atr(14)` match exactly (Wilder smoothing) and `ta.ema(close, 20)` within
7.6e-16 (SMA seed). `docs/PINE_SCRIPT_DESIGN.md` now describes this capture in place of exports, marks
open question 1 answered, and lists two new risks: TradingView's page internals can change, and the
free plan allows two indicators per chart and limits calculation time. Caveats: one symbol and one
timeframe only; no crypto pair, no intraday, no script with inputs, strings or colours captured yet;
the capture tools live in `strategy-lab-data/` and are not in the repository.

**A plan for Pine Script import, 2026-12-20.** `docs/PINE_SCRIPT_DESIGN.md`, written at Cody's
request, replaces TODO's six-step outline: a Pine Script v5 and v6 interpreter in Core (the script
is data, run under budgets, so it needs no sandbox worker and runs on the native Mac app), TradingView's
execution model (once per bar, rollback on the forming bar), each imported script a first-class
indicator with full metadata so it is heard like a built-in, TradingView's exported chart data as the
ground truth, unsupported things refused by name at import, and 13 phases with what "done" means for
each. Two code searches and a hand check of today's state found: the transpiler's RSI and ATR are not
TradingView's and its inputs are cast to whole numbers (read, not run); custom C# scripts are compiled
only by the Compile button, so they probably compute nothing after a restart (inferred, not seen).
Both are in TODO. Plan only, nothing built. The accessibility lead reviewed its UI and speech sections; its four blocking points (what Check announces and where focus goes, problem buttons and the caret, Add to chart failures, header rows in script tables) and its colour-speech rules are in the plan.

**The kept headline list survives a restart, 2026-12-19.** The Go bar's NEWS list and the chart's
headline placements lived in memory only: a restart emptied them and only the focused chart's own
symbol came back through the backfill. The list is now saved to `headlines.json` in the user's
app-data folder beside `change-log.json`, built like `ChangeLogStore`: one lock per full path
shared by every instance in the process, writes through `AtomicFile`, read or write failures
logged by exception type and never thrown, and an unparseable file moved aside with
`CorruptFileQuarantine` and the list started empty.

- **What is kept and how long:** records no older than 35 days, at most
  `HeadlineHistory.Cap` (3,000), newest kept. Pruned on load and on save. Loaded records keep
  their `Said` flag and go through the same rules as `Add` (one story once per symbol, the
  two-hour same-story test, the cap), so a file cannot break the invariants.
- **Load timing:** loaded once in the `HeadlineHistory` constructor, synchronously, before any
  reader sees the history. The store is a third optional constructor parameter
  (`bus`, `store`, `headlineStore`); null is memory only as before. A load is silent: it publishes
  nothing on the event bus (never `ChartRepaintEvent`, never `RedrawEvent`) and speaks nothing and
  plays no sound. `NewsHeadlineGate` does not consult the history when de-duplicating, so the
  restored `Said` records do not change what it says next.
- **When it saves:** not on every Add. A change marks the history dirty and arms one 30-second
  timer (injected `TimeProvider`), so three adds inside 30 seconds make one write; `MarkSaid`
  counts as a change, and `Dispose` writes a dirty list immediately. Up to 30 seconds of
  headlines can be lost on a crash.
- **Registration:** `HeadlineHistoryStore` is a singleton on the desktop (`BlazorClient`,
  beside `HeadlineHistory`) and scoped on the WebHost, the same lifetimes as `ChangeLogStore`.
  The demo has accounts off, so `WebHostPathService` gives one shared app-data folder, and
  `ChangeLogStore` uses `IPlatformPathService` with no demo branch; `HeadlineHistoryStore`
  matches it.
- **Tests:** new `HeadlineHistoryStoreTests` (round trip with news and filing records including
  `Said` and `Importance`, 35-day prune on load, cap newest kept, same-story and duplicate-key
  rules on load, corrupt file quarantined, two and eight concurrent instances on one path losing
  nothing, debounce with a manual clock, dispose save, `MarkSaid` save, and load publishing no
  event and speaking and playing nothing). Filter: 1453 passing before, 1464 after (11 new); no
  existing test changed.
- **Sabotages (filter red counts):** (a) save drops `Said`, 2; (b) load skips the 35-day prune,
  1; (c) load inserts raw bypassing the same-story and cap rules, 2; (d) one lock per store
  instance instead of per full path, 1; (e) save on every Add, 2; (f) a load publishes
  `RedrawEvent`, 1. Each built and was restored with `cmp`.
- **Caveats:** not tried by Cody; up to 30 seconds of headlines lost on a crash; the gate's
  in-memory seen set still resets on restart.
  Claude's review: `Said` only drives the NEWS list's ", not said", so a restored record cannot be
  spoken again. The public demo shares one app-data folder, so its visitors share one headlines.json
  (public data; one visitor's "said" marks show for the others). On the desktop the save on close
  depends on the app disposing its services; a hard kill loses up to 30 s. Own sabotage: a save that
  drops what another instance wrote (no merge with the file) 2 red. Wide filter (headline, news,
  EDGAR, Finnhub, change log, DI, WebHost, guards, narration) 1617 green.

**Housekeeping accessibility: theme editor ColorField, context menus named as menus, no em dashes in Settings, 2026-12-19.** Three small leftovers from the accessibility review.

- **Theme editor:** every native colour input and its hex text twin in `ThemeEditorModal.razor` is now one `ColorField` (named list plus hex field), including the two blend pickers. The existing `<label for>` still points at the `ColorField` `Id`, the labels are the full names ("Top of window", "Bottom of window", and each field's `f.Label`), the blend values still feed `ApplyBlend`, and each per-field row still calls `SetField(f, value)`. `ColorField` gained optional `DescribedBy` and `Invalid` parameters (defaults leave Properties' markup and behavior unchanged), so the row hint, the blocked contrast state and `aria-invalid` still reach the user. The old text-twin comment was replaced with one saying why ColorField. New `ColorInputScanTests` fails if any `.razor` under `AccessibleTrader.BlazorClient*` contains a native `type="color"` input; it checks the component directory and a file floor so the scan is not vacuous. Updated theme-editor tests for the ColorField markup and added `A_per_field_ColorField_pick_sets_that_override_and_says_it`.
- **Context menus:** `ModalStateChangedEvent` has a new optional last parameter `ModalKind Kind = ModalKind.Dialog` (`Dialog` or `Menu`); every existing caller compiles unchanged. `MainLayout.ModalPhrase` says "{name} menu opened/closed" for `Kind.Menu` and leaves dialogs unchanged. `ChartContextMenu` publishes `SpokenName "Chart actions"` and `Kind.Menu` on both open and close; `DrawingContextMenu` publishes `"Drawing actions"` and `Kind.Menu` on both, while keeping the `ModalName` keys `"ChartContextMenu"` and `"DrawingContextMenu"` for the modal stack and Escape routing. Tests: `A_menu_is_spoken_as_a_menu_and_a_dialog_is_unchanged`, plus open/close tests in `ChartContextMenuTests` and `DrawingContextMenuKeyboardTests`.
- **Settings text:** removed em dashes from visible text in `SettingsModal.razor`: the search result suffix is now `, ` followed by the tab name, the speech-order and theme options use colons, the license line and About platform row use colons, and the reset error message uses a comma. Checked `SettingsRegistry.cs` (its visible labels and keywords had no em dash; only comments did). New bUnit guard `SettingsModal_ShowsNoEmDashesOnAnyTabOrInSearchResults` visits every tab, checks the rendered panel text and a non-empty search result list, and asserts it visited every tab and checked over 2,000 characters.
- **Tests:** filter passed 1443 before this change and 1450 after (7 added tests; existing theme-editor test selectors and value casing updated to the ColorField hex field, no test pinned the old em-dash strings). `ColorFieldTests` adds `The_default_color_field_keeps_its_old_markup_without_extra_description_or_invalid_state` so Properties' ColorField stays unchanged; existing dialog phrase tests still pin `"dialog opened"`.
- **Sabotages (filter red counts, each built and restored with `cp`, `touch`, `cmp`):** (a) one native `type="color"` input back in `ThemeEditorModal`, 2 red (new scan guard and the form-control name sweep); (b) `ModalPhrase` ignoring `Kind` and saying "dialog" for menus, 1 red; (c) `ChartContextMenu` dropping `SpokenName` on close only, 1 red; (d) an em dash back in the Classic theme option, 1 red; (e) removing the per-field ColorField `SetField` callback, 3 red (the new per-field pick test and both contrast-gate tests that type into a field).
- **Docs:** `USER_MANUAL.md` theme-editor section now says each colour is picked from a named list or typed as hex; `README.md` test count updated. **Caveat: none of the new spoken names, ColorField behavior or Settings wording was heard or tried in a real browser by Cody.**
- **Claude's review:** the search result read "Theme , Appearance tab" (a space before the new
  comma); the label now sits against it, and the em-dash guard also asserts no " ," in any result
  (sabotage: old markup back, 1 red). The reset error's comma splice is two sentences ("may not have
  been cleared. See the log, then restart the terminal."), and the theme-editor manual line DeepSeek
  rewrote kept two em dashes, now gone. Own sabotage: the drawing menu's open event without
  `ModalKind.Menu`, 1 red. Wide filter (theme, modal, settings, Blazor, headline, narration) 1678 green.
  The accessibility lead's review (no blocking issues) found one more spoken em dash, the theme
  editor's "Flat" buttons ("Clear Chart top — use a flat colour..."); a new bUnit guard
  (`ThemeEditorModeTests.Nothing_the_editor_shows_or_names_has_an_em_dash`, every aria-label and the
  rendered text, with floors) then found two in the field hints (`ThemeFields`: grid minor, toolbar
  buttons) and the "cleared" announcement had one. All four now use a comma or colon; sabotage (the
  dash back in the button name) 1 red. Left: `SetField`'s "That isn't a colour" announcement is now
  unreachable from typing, because ColorField rejects bad hex itself (its own alert speaks instead).

**Headline markers on the chart, 2026-12-19.** Cody: "we do need to add visual markers for headlines".
A headline on a bar used to be speech only: the arrow keys named it and Alt+Shift+D read the detail,
but nothing was drawn for a sighted helper or a low-vision reader. Now a small upward triangle is
drawn under each bar that has a news headline, in the price pane after the data layers so candles
never hide it, at the candle renderer's own bar-centre x and just above the bottom of the pane.
Shape and size, not colour, tell importance apart: **High** is a filled triangle 10 px x density
wide and tall, any other is a hollow triangle at 80% of that size (8 px x density) with a 2 px x
density outline. The ink is `FormationInk.For(theme).Text` (held to 4.5:1 on every theme), with a
1 px x density `theme.Background` halo behind the shape so it stays visible over a wick or a volume
bar. No text is drawn. On heavy zoom-out overlapping markers thin out by centre distance, but an
Important marker wins over a plain one it would cover. **Settings > Appearance > Draw headline
markers** (key `appearance.showHeadlineMarkers`), **on by default**, with a Settings search row and a
live preview that saves, speaks ("Headline markers on. Headlines are still spoken." / "off. Headlines
are still spoken.") and is reverted by Cancel. Not drawn: brick charts (Renko, range bars, line
break, Kagi, point and figure; the bar map still returns nothing), market events (CPI, Fed), volume
panes; no speech or sound changed; arrowing still says what it always said. **Redraw on arrival**:
the chart only listened for `RedrawEvent`/`StateStream`, so a backfill or live headline would have
waited for the next tick; `HeadlineHistory` now takes optional `IEventBus`/`IWorkspaceStore` and
publishes a new paint-only `ChartRepaintEvent` when a new record is added for the focused chart's
symbol (duplicates and other symbols do not); only the two canvases (browser `ChartArea`, desktop
`MainPage`) listen to it. Not `RedrawEvent` (Claude's review): that one also means "indicators
recalculated", and AutoNarrationService speaks a bar close it is holding on it, so a headline landing
between a close and its recalculation would have spoken the close without its indicator readings.
Desktop and WebHost DI resolve both lifetimes unchanged. Tests: new
`HeadlineMarkerTests` (mapping, overlap, pixels through `ChartFrameRenderer`, every brick style with
the production `HeadlineBarMap`, density 1 and 3 inside the pane, no-headline frame unchanged,
theme contrast sweep, redraw on arrival, default on) and `HeadlineMarkerSettingsTests` (bUnit label,
hint, default, save, speech, Cancel revert) plus the commit-vocabulary/settings guards; filter
2099 -> 2135 green (36 new). Sabotages, each red count: (a) `Markers` ignores `viewportStart` 1;
(b) `Important` from the first headline only 1; (c) plain marker drawn filled 1; (d)
`ChartFrameRenderer` ignores the setting 1; (e) brick check removed from `HeadlineBarMap.For` 6; (f)
raw `theme.Accent` instead of the ink **0 red**: the raw accents clear the requested floors (3:1 on
all themes, 4.5:1 on HighContrastDark and HighContrastLight), so the sweep did not catch it; (g)
default false 4. Caveats: not seen by Cody's sighted helper yet; a volume overlay in the price pane
may sit under the markers (the halo keeps them visible); the contrast sweep measures the painted
pixel, not the palette alone. After the accessibility lead's review (no blocking issues) the hollow
outline went from 1.5 to 2 px and the manual says zoomed-out thinning can hide plain markers.

**The focused tab's bar close names its chart first, 2026-12-19.** Cody, the same day: "the bar close issue where the timeframe and symbol is read before each bar
close, no need to combine, I just want to hear the timeframe and symbol so I know when I hear
it." A background tab's bar close already led with `"BTCUSDT 1h: close ..."`, but the focused
tab's did not, so a focused close arriving among named background ones was the one sentence
he could not place.

- **One lead function:** `ChartSpeechLead.For(ChartIdentity)` returns `"BTCUSDT 1h: "` (symbol
  and timeframe joined by one space, blank parts skipped, `""` when both are blank).
  `BackgroundBarAnnouncer.BackgroundSentence` and `BrickNews.Sentence` now call it instead of
  computing the same words inline. Their output is byte-identical (existing tests unchanged).
- **Focused time-bar close:** `"BTCUSDT 1h: close 95,000.00 at 14:00, Doji. New bar: Open
  95,010.00 at 15:00."` after any ladder, chart-pattern outcomes or pattern suffix, which stay
  where they were. Lower-case `close` after a lead; `Close` with a capital when the identity is
  blank (no leading colon). Reaches both the direct Speak and the deferred auto-narration route.
- **Focused brick close:** `"BTCUSDT 1h: new up brick, 95,000.00 to 95,500.00."`; `New` with a
  capital when the lead is empty. The point and figure column that grows between closes also
  gets the lead: `"BTCUSDT 1h: X column, 5 boxes, 105.00."`
- **Unchanged on purpose:** background sentences (byte-identical), desktop notifications and
  toasts (their title already names the chart), forming signals, intra-bar candle commentary,
  arrow-key readouts, the headless/browser-closed monitor, and the separate-sentence rule: each
  tab's close is its own sentence, not combined.
- **Tests:** new `FocusedBarCloseLeadTests` (12 tests: time close on direct and deferred
  routes, Renko and point and figure closes, growing column, empty identity, `ChartSpeechLead`
  parts, focused lead equals background lead). Updated to the new lead in: `NewBarNarrationTests`,
  `NewBarNarrationCompositionTests`, `BarCloseStampTests`, `BuiltChartTypesTests`,
  `CandlePatternTextbookTests`, `HistoryBackfillNarrationTests`, `KagiChartTests`,
  `NewBarViewportSilenceTests`, `PointFigureChartTests`, `RenkoSpeechTests`,
  `VolumeReadingNarrationTests`. Filter: 2544 passing before, 2556 after.
- **Sabotages (filter red counts):** (a) drop lead from the focused close, 31 red; (b) drop it
  from the brick sentence only, 5 red; (c) make `ChartSpeechLead.For` return `""` when the
  timeframe is blank, 2 red (symbol-only); (d) put the lead on the open instead of the close,
  31 red (deferred-route test red); (e) re-inline `" - "` in `BackgroundSentence`, 5 red
  (focused-equals-background red). Each restored and byte-compared.
- **Docs:** `USER_MANUAL.md` examples and explanation updated; `README.md` test count
  updated, doc-drift guard green. **Caveat: not heard by Cody.**

**US release dates through December 2027, 2026-12-19.** The stored CPI, jobs, PPI and GDP dates ended on
23 December 2026, so without a FRED key the countdowns would have gone quiet after Christmas. FRED still
listed nothing for 2027 on 19 December, so `scripts/build_market_events_seed.py` now also reads
`schedule_2027.json` (gitignored, beside the other inputs in `strategy-lab-data/events-seed-input/`):
the 2027 dates from the agencies' own published schedules, BLS for CPI, jobs and PPI and BEA for GDP
(its "GDP by County" release is not GDP and is left out). Twelve dates per release, every one a
weekday and every jobs date a Friday; the builder refuses a schedule date on or before the fetch day.
The FRED dates and the ALFRED first prints were fetched again the same day, which added the three
figures released since the last fetch: CPI 10 December (-0.1%, previous 0.4%), jobs 4 December (-6k,
previous 144k; unemployment 4.0%, previous 4.1%), GDP 25 November (4.3%, second estimate, previous
3.4%). Nothing was removed: 3,487 dates (CPI 945, jobs 871, PPI 599, GDP 824, Fed 248, unchanged);
the header now lists nine sources (the four `-schedule` ones each name their page and fetch day).
A FRED key's fetched dates still merge over the seed and never remove a seed date, so a key changes
nothing here until FRED has 2027. The no-key status line now reads *"Release dates stored up to
22 December 2027."* Tests: the seed counts, sources, last dates, scheduled-no-figures ids (moved to
2027), the three new figures and the newest vintages; 495 market-event tests pass. Sabotage: the seed
with its 2027 dates and figure rows stripped, 9 red. Manual (Keeping dates current) updated. Caveat:
BLS and BEA can move a date; only a FRED key catches that. TODO: Cody's "check the website rewrite"
item removed; he read it on 2026-12-19 and it reads fine.

**Website FAQ, 2026-12-19 (no app change):** a visitor's demo (Firefox 162, Linux) showed "An unhandled
error has occurred" about a second after connecting, twice, as the first chart began loading. The demo
log held Firefox's `can't access property "insertBefore", n.parentNode is null`: something outside the
page had changed the parts it draws. Clean Firefox 159 (four tries) and a simulated page translator did
not reproduce it. Cody, the same day: the visitor's extensions (uBlock Origin and others, left on in
private windows) were the cause; turning them off fixed it. Added FAQ row 15 (category platform, order
95), "The chart says 'An unhandled error has occurred.' What should I do?", worded with the
accessibility lead's review. It also appears in the FAQ page's structured data. Backup
`~/backups/faqs-20261219.sql`.

## [2.18.0] — 2026-12-19

Cody, 2026-12-19: "push main and run ci and generate the new zips, cut the new minor release ... and
update the website and vps". Everything since 2.17.0 below; none of the app changes heard by him before
the cut. Runtime raised to **10.0.16** (2026-12-08, a security release, 23 CVEs): the WebHost zips and
the Mac app carry it, the Windows app asks for it and its setup checks for it.

**Released 2026-12-19:** tag `v2.18.0` = ee5e4d33, after CI went green on all three workflows (the two
commits before it failed CI; see below). Release run 50507778402: all 7 downloads plus `SHA256SUMS.txt`
and `plugins_trusted.manifest`; the checksums verify, and in every zip all 35 plugin DLLs hash to a line of
the shipped manifest (so a fresh install does not say "35 plugins were not loaded"); stamp
2.18.0+ee5e4d33, runtimeconfig 10.0.16. Notes set by hand from WHATSNEW, with the not-heard caveat.
**VPS** 16:08 UTC: both services on 2.18.0+ee5e4d33, /proc maps show 10.0.16, NRestarts 0, no errors,
capabilities unchanged, publish `/opt/at-publish-20261219d`, rollbacks `rollback-1219-160800`.
**Website** the same session: download sizes and "10.0.16 or later" (both places; the first pass changed
only one, caught by a grep of the live page), status, developers, llms.txt, sitemap lastmods, docs-content x6
from the tag, llms-full regenerated; all 20 public pages 200; backup `~/backups/trade-site-20261219-1608.tgz`.

The bump commit eb621833 broke What's New: the edit found "## Unreleased" inside the file's own HTML
comment, so the 2.18.0 section landed inside an unclosed comment with no heading (a blank page wherever it
is rendered). `TheReleaseDocsNameTheVersionThatIsActuallyBuilt` passed because it only asked whether the
text "## 2.18.0" appeared anywhere. It now strips HTML comments and wants the heading at the start of a
line (red on eb621833's file, green on the repair).

CI on 3227d0d2 then failed `TestTempScanTests`: the new plugin-trust tests (`PluginUserTrustTests`,
`BlazorTestHarness`, `SettingsPluginsTabTests`) made folders straight under the system temp path, which the
suite forbids because they are never cleaned up. They use `TestTemp` now. The same run failed the browser test
`Moving_focus_to_the_chart_interrupts` ("Focus on trading chart area." arrived without interrupt), and the run
on 3c643efc failed it again, plus `SettingsPluginsTabTests` with bUnit's `UnknownEventHandlerIdException`.

Both were real. The browser test was a bug in this release: the new startup plugin-trust sentence was
published as `FeedbackType.Error`, which is spoken on the Critical channel whatever the publisher's
`Interrupt: false` says, and the router holds a Critical utterance's priority for up to four seconds. So
every start with a refused plugin queued the user's first keys behind it. The browser host refuses all 35
Debug-built plugins (no manifest beside a Debug build), so it says that sentence on every start, and the
focus announcement came out queued: 3 of 3 runs locally. The sentence now goes on the Interface channel
(never muted, still plays the error earcon, still waits for the Critical quarantine warning before it,
but a key press interrupts it). The browser test is the guard: red 3 of 3 with the sentence on Critical,
green with it on Interface, and green with the announcement switched off. The bUnit test clicked
elements found on the test thread, which a re-render can replace first; it reproduced 3 of 3 under
`taskset -c 0,1` and now finds and clicks on the renderer dispatcher (5 of 5 green), the same fix as
`ObjectTreeSelectionFollowsFocusTests`.

### 2026-12-19: Trust a plugin yourself, in Settings, Plugins; startup names what it refused; zone labels from plugins kept

Prompted by the AssetFeed plugin offer (GitHub issue #3): its README told users to set
`ACCESSIBLETRADER_ALLOW_UNVERIFIED_PLUGINS`, because that was the only way to run a third-party plugin. That
switch turns the check off for **every** file, and nothing told the user it was on. A refused plugin was only
a line in the log.

- **Settings, Plugins** (local installs only; absent on the hosted and demo sites, and the server refuses
  there too). It lists plugins **waiting for your trust**, with file, SHA-256 fingerprint (read-only, with
  Copy) and a **Trust** button. Trust asks first ("It will run with your files, saved keys and the network")
  and **Confirm trust** moves it to **Trusted by you**, focus following to its Stop trusting button. A warning
  at the top says a trusted plugin runs with your access and to compare the fingerprint with the author's.
  It notes when a waiting plugin is a new version of one you trusted. Also shows your plugins folder.
  Reviewed by the accessibility lead before it was built (two steps, focus moves, "None." empty states,
  names as text only).
- **The user's list** is `plugins_trusted.user.manifest` in their data folder (no admin rights), one
  `HASH # name` line each, saved atomically; a name cannot inject a line. Stop trusting never removes a
  hash the shipped manifest trusts.
- **Startup speaks** (after the quarantine notice, not interrupting): refused plugins by name ("1 plugin
  was not loaded because you have not trusted it: AssetFeed. To trust it, open Settings, Plugins tab.",
  five names then "and N more"), and, first, a warning while the environment switch is on, naming each
  plugin it let through unchecked. Silent on hosted and demo.
- **Zone labels from plugins**: `ApplyRenderHints` copied a plugin's reference levels without their
  AboveLabel and BelowLabel, so a plugin's "overbought"/"oversold" style zone words were never spoken. Fixed
  (b167765c) through `SeriesManagementService.FromDescriptor`.
- **Docs**: SDK_GUIDE section 7 now opens by saying a DLL plugin runs with full trust; the allow-listed HTTP
  client and load isolation guard against bugs, not malice; authors should publish their DLL's SHA-256 and
  never tell users to set the variable. The user manual's Settings chapter has the Plugins tab.
- **Tests**: `PluginUserTrustTests` (policy and announcement), `SettingsPluginsTabTests` (bUnit),
  `RenderHintLevelLabelsTests`; guards sabotage-proven. The bUnit harness now registers a trust policy in a
  temp folder of its own.
- **Edge registry**: the parent strategy, Cipher-at-turns and Cipher top-down findings had no record in
  `StrategyLab/Catalogue/edges.json`, so `EveryFindingsDocumentIsRepresentedInTheRegistry` was red on local main.
  All three added as Falsified (the hindsight look's one candidate failed on fresh data in the top-down run).
- **Caveats**: not heard. A trust change takes effect at the next restart (the loader caches types). Escape
  does not cancel a pending trust; only Cancel does. No log of trust changes beyond the list file. Trust is
  per fingerprint, so every plugin update asks again. This is not a sandbox: a trusted plugin can do what
  you can.

### 2026-12-15: Cody's top-down Cipher method, pre-registered and run once (`docs/CIPHER_TOPDOWN_FINDINGS.md`)

Cody's reply to the hindsight look: he doesn't take every dot. He reads weekly money flow, then daily money flow's
side and direction, then where the larger timeframe's wave is, and takes a big red dot or a blood diamond after a
pop under the daily 10 that money flow can't hold. Written as rules in `docs/CIPHER_TOPDOWN_PREREG.md` (76197849,
committed before any outcome) and run on data the hindsight look never touched: BTC 1h 2016-09 to 2024-08, and ETH.

- **Result: no edge.** All eight counted tests null after Holm.
- **The full stack starved**: 7 BTC and 4 ETH shorts in eight years, no longs, too few to judge either way. The
  cause is arithmetic about the rule: a 1h big dot means the 1h wave is stretched, and the 4h wave is then almost
  always pointing against the trade. That is a limit of the rules, not evidence about Cody's judgment.
- **The earlier candidate failed**: 1h big red dot with 4h and daily money flow red fell 54% of the time on fresh
  BTC (96 trades) and did no better than its environment on ETH (114).
- **"Small red dots below 0 mean pressure continues": not seen.** Price fell no more after them than after a random
  bar (BTC 1h, 653 dots; ETH 4h, 189). Secondary, not counted: a wave below 0 and still falling was followed by
  bigger rises than a random bar.
- **Added**: `cipher-dump --resample 1w` (weekly Cipher from daily bars through the app's `ResamplerService`);
  `analysis/cipher_turns/topdown.py`. Data in `strategy-lab-data/fresh-2026-12-15/topdown/`.
- **Caveat**: one fixed reading of a discretionary method; 72-bar exits, not his EMA-zone exits; two correlated
  crypto assets.

### 2026-12-15: Cipher B and A at BTC's turning points, looked at from hindsight (`docs/CIPHER_TURNS_FINDINGS.md`)

Cody asked whether big Cipher B dots, or the bars just before them, plus Cipher A, EMAs, fibs and money flow across
timeframes, marked objectively good BTC entries and exits, and what the key turns had in common.

- **Result**: no. Big dots sit near a swing turn 3 to 4 times as often as a random bar, but trading them did no
  better than trading a random bar on the daily, 4h or 1h; big red daily dots were worse than random for selling.
  Blood diamonds and yellow X's are near highs less often than chance. Cipher A's red diamond is the same wave cross
  as B's big red dot (100% coincident); blood diamonds come a median 73 to 142 bars later. Fib depth at turns matched
  random numbers. Red money flow on 1h, 4h and daily was followed by bounces more often than falls.
- **One candidate, not a finding**: 1h big red dot with the 4h and daily money flow red, 23 of 36 episodes fell
  within 72h; one of about 80 cells read, so luck is a sufficient explanation. Listed in TODO.
- **Added**: `cipher-dump` lab command (`CipherDumpCommand`), every Cipher A and B component per bar to CSV;
  `AccessibleTrader.StrategyLab/analysis/cipher_turns/` scripts. Fresh BTC bars fetched to
  `strategy-lab-data/fresh-2026-12-15/` (new folder; older pre-registered inputs untouched).
- **Caveat**: exploration, not pre-registered, many looks, one asset.

### 2026-12-13: the error sound is one mono tone (NOT heard yet)

Cody: the error sound "is stereo and is too jarring ... use only one oscillator and make it mono."

- **What**: the High and Critical error earcon was two square waves, 80 Hz panned left and 85 Hz panned right; the
  5 Hz beat between them swung from ear to ear. It is now one 80 Hz square in the centre, same length (0.4 s) and
  same level per oscillator (0.2), so it is also a little quieter. Low and Medium errors were already one centred
  tone and are unchanged. A Sound Designer patch assigned to "Error" still replaces it.
- **Guard**: `EarconServiceTests.PlayError_HighAndCritical_IsOneMonoOscillator` (High and Critical); red on the old
  two-oscillator code, green on the new.

### Cosasverdes ("Tim") live-stream calls: the paused study brought into main (2026-10-18 work, merged 2026-12-13)

- **What**: the study of Tim's old live streams was paused on 2026-10-18 (Cody: usage) on a branch nobody merged.
  Its three commits are now in main with their history, so the scoring rule still shows as fixed before any call
  was scored: `Corpus/calls/cosasverdes-calls-SCORING-RULE.md`, addendum A, and the 1,580 normalised stream calls
  (`cosasverdes-calls-normalised-streams.jsonl`). Also committed now: the 436 stream transcripts
  (`Corpus/transcripts/cosasverdes-channel/`, `.txt` and `.vtt`, the slot the corpus README keeps for them) and the
  7 scripts that fetched, converted and scored them (`Corpus/scripts/cosasverdes-channel/`).
- **Not committed**: 172 video frame grabs and 121 MB of downloads, moved to
  `strategy-lab-data/tim-work-paused-2026-10-18/`. The scratch scoring files (stream_scored.csv, the summary) noted
  as saved there in October were not found on 2026-12-13, so the provisional count below cannot be re-checked from them.
- **Caveat**: no result is claimed. The agent's provisional count before the pause (320 hits of 687 scored calls,
  p about 0.09 against the base rate) was never re-verified or written up. See TODO.

### Parent strategy: pre-registered, run once, no edge (2026-10-30, research only, not in the app; merged 2026-12-13)

The study sat on its own branch (`parent-strategy`) from 2026-10-30 and was merged into main on 2026-12-13 with its
commit history intact, so the pre-registration and the frozen weights still show as committed before the results.

- **What**: Cody asked for one entry and exit system for every asset on 1- and 5-minute bars, a vote of everything
  (EMAs, volume profile, Cipher B, structure, support and resistance, RSI, money flow), with a minimum profit and an exit
  without a loss on signs of a reversal. Written down before any outcome (`docs/PARENT_STRATEGY_PREREG.md`,
  amendment 1), weights and thresholds frozen on development bars only (`docs/PARENT_STRATEGY_FROZEN.json`), then run
  once on 2025-2026 held-out data: Binance 5m and 1m (XRP, DOGE, LTC, ADA, BNB) and Alpaca 5m (IWM, DIA, AAPL).
- **Measured**: all 12 cells lose after costs, on every held-out asset. The closest, 5m equal weights with break-even
  then reversal exits: -0.345 R a trade (95% CI -0.378 .. -0.313), gross +0.024 R, 0 of 8 assets positive, 2024 the
  same sign. 1-minute cells -1.06 to -2.55 R. Stocks at 0.02% a side still -0.10 to -0.12 R. Fitted weights worse than
  equal weights. Each vote alone: all lose; the trend readings beat random entries; the dots, divergences, RSI, Stoch
  RSI and SR touches are worse than random.
- **Caveat**: parity is to Python transcriptions of the C#, not the app; beating random is most likely about costs in
  R, not direction (the random draws' gross was not recorded); flat fees, no slippage.
- **Not built**: nothing in the app; a new test would be a new pre-registration (TODO question).

### 2026-12-07: forming signals on every tab, and the tab-switch fix

Cody, 2026-12-06: *"I want to hear what's going on, then consider looking at the tab if it is
noteworthy.....so all tabs should announce the forming marker, not just the current tab."*

- **Background tabs.** `BackgroundBarAnnouncer` now watches each live background tab's forming bar
  for "Narrate indicator signals as they form": a `FormingSignalWatcher` per `ChartIdentity`, fed
  by the hub's `LiveReplace` ticks, at most one read every 2 s per tab (`FormingReadEvery`) and
  never two at once. The read is `HeadlessChart.ReadFormingAsync`, on the same off-screen chart
  the tab's bar-close ladder uses: it takes the feed's newest bar as the forming bar's values,
  recomputes the series and returns the signals on the forming bar and the bar before it. It
  seeds the chart on the first read, so a 4h or daily tab does not wait for its first close (a
  side effect: with the switch on, a background tab's FIRST close after start-up now has its
  ladder; before, the first close only seeded). Lines lead with the chart, as on the focused
  chart. The first read after a close (run straight after the close is announced) gives "did not
  confirm". Gated by the switch and the Narration master switch, NOT by "Speak bar closes on
  background tabs". Skipped for Renko and point-and-figure tabs, and during replay.
- **One chart, two readers.** `HeadlessChart.ObserveAsync` and `ReadFormingAsync` now share a
  semaphore. A forming read that finds the feed a bar ahead of the chart returns nothing, so it
  never takes a close (and with it the ladder) from `ObserveAsync`.
- **Fixed: tab switch.** The focused narrator's `FormingSignalWatcher` started over only when the
  forming bar's index changed, so after switching between two tabs with the same bar count, a
  signal said on the old tab was "gone" (or "did not confirm" at the next close) under the new
  tab's name. It now starts over when the chart identity changes. Found reading the code, not
  heard.
- **Caveats.** When you switch to a tab the focused narrator starts it fresh, and when you leave
  it the background watcher does too, so a signal still forming can be said a second time.
  Background lines can come up to 2 s later than the focused chart's. Not heard by Cody; not on
  any release yet.
- Tests: 6 in `BackgroundBarAnnouncerTests` (spoken with the chart named and without background
  bar speech, setting off, throttle, did not confirm, confirmed not repeated, a read never takes a
  close) and 1 in `FormingSignalNarrationTests` (tab switch). 9 sabotages, all red. The
  did-not-confirm test needed a longer bounded wait (15 s) under a parallel run. Seen once in a
  wide local run and not since: `StaleIndicatorOnAssetChangeTests.A_new_brick_is_a_full_recalculation...`
  failed, then passed 5/5 alone and on the rerun; it does not touch this code.

### 2026-12-07: background tabs restored at start-up load their bars

Cody, 2026-12-07, after restarting with 544bc406: *"I haven't heard anything but btc 1h and I've
ever got a 30m chart open too and nothing from that"*, then a forming line from his 4h.

- **Fixed: a tab restored at start-up and not opened since had no bars in the background.** Bars
  reach the store only for the chart in front. A restore puts each saved tab in front just until
  the next one replaces it, and that load is dropped, so every tab but the one you land on keeps a
  snapshot with no bars. `BackgroundTabFeedService.StartOneAsync` warmed the feed from that empty
  snapshot and skipped the gap-fill because the buffer was empty. The tab then ran on live ticks
  alone: one forming bar, no history. Its forming reads and bar-close ladder had nothing to compute
  on and said nothing. The 1h and 4h spoke because Cody had had them in front. Now a tab whose
  snapshot has no bars, and whose feed holds fewer than a fresh load (`ChartFeed.InitialLoadBars`,
  200), loads its history the way a fresh chart does (`ChartFeed.RefreshAsync`) when it goes live.
  It does not reach back to the saved earliest bar. Opening the tab still loads it the usual way.
  Found by reading the code after every other step in the chain checked out; not heard.
- **The Journal.** Cody asked that forming lines be written to the Journal (Ctrl+Alt+Shift+J).
  They already were: they go through the session's speech router to the speech manager, which
  writes every line it speaks to the Journal first. A test now pins it on the WebHost's own
  composition. Not written while speech is muted (F2), like every other spoken line.
- Tests: `KeyedFeedsPhaseCTests.Background_tab_restored_without_bars_loads_its_history_when_it_goes_live`
  (red before the fix) and `FormingSignalJournalTests` (red with the Journal write removed).

## [2.17.0] — 2026-12-06

Cody, 2026-12-06: "yes go ahead and prep the 2.17 release now and update the website with any
relevant information about the new version". Everything below was built from his notes of
2026-11-28 to 12-03; none of it was heard by him before the cut, and the Linux braille drivers have
never run on a device. Runtime unchanged (10.0.15 is still the newest .NET 10 patch on nuget.org).

Released: tag v2.17.0 = c432f463 after CI 3/3 (13,609 of 13,609 on the first attempt; 51f0e34f, the
first push of these commits, failed, see the next item). Release run 47743484142: all seven downloads,
SHA256SUMS matching GitHub's digests, and the VPS audit found 35 plugins and the manifest in each.
VPS: both services on 2.17.0+c432f463 at 03:36 UTC on 10.0.15 (rollbacks `*.rollback-1207-033630`).
Website: the download page (version, date, sizes, the Windows and Linux rows' braille lines),
/status, /platforms, /features, FAQ row 5 (braille: Linux Dot Pad and Canute, untried), llms.txt,
llms-full.txt, docs-content from the tag and sitemap lastmods; backups
`~/backups/trade-site-20261207-0337.tgz` and `~/backups/faqs-20261207.sql`. The page text was
reviewed by the accessibility lead before the cut.

- **CI fixes before the tag (c432f463).** The eight commits since 2.16.1 had never been through CI;
  their first run (51f0e34f) failed 183 tests. About 170 were one cause: the Dot Pad WebHost
  registration test booted hosts without restoring the process-wide plugin bridge, so every later
  venue test found no API key. Shown locally (the venue conformance class alone 173/173, beside it
  63 red, with the bridge restored 177/177). The others were each named by their guard: two temp
  directories outside TestTemp, four Dot Pad and Canute log lines formatted in the current culture,
  `IsHindsight` no longer moving a single bar's wording (named in the knob sweep's Unobservable with
  its readers) and the README test count. No user-facing behaviour changed.

- **Properties colours are chosen by name, not in a colour window (2026-12-03, built, not heard).**
  Cody: "when i hit shift f12 to go into say the 200 ema properties, click appearance and then
  click color, it's like I don't see the color modal appear ... only if I use tab but the colors
  didn't set right I don't think." Every colour in Properties was an `<input type="color">`.
  Chrome opens that input's chooser as its own window outside the page, which Orca's browse mode
  does not follow, and its colour square cannot be used by ear; the value is only sent when the
  chooser closes with a choice. (That is the likely reading: not reproduced in Orca here.) All
  seven (component colour, bullish and bearish candle colours, rule colour, the two fills, level
  colour) are now `ColorField`: a list of 22 named colours, alphabetical, each with its hex
  ("Orange (#FF9800)"), and a hex field after it that takes 3, 6 or 8 digits. A colour not in the
  list stays as "Current: Faint red (#80F23645)". Each name is the word the chart's speech uses
  for that colour, held by a test. A typed value that is not a colour is said (role alert), kept
  on the field and not applied; a typed colour that is says "Color set to orange". The swatch
  beside the list is a picture only. Nothing reaches the chart until Save, as before.
  **Bug found on the way:** Bearish Color set the colour without marking the component
  user-styled, and the renderer draws a candle's own colours only once it is, so changing only
  the bearish colour changed nothing on the chart. It now goes through
  `SetComponentColorSecondary`, written for this and never called. The theme editor's pickers
  are not changed yet (they have hex twins); see TODO. Accessibility lead reviewed the design and the code
  (its one must-fix, a stale error after a list pick, fixed). 9 new tests, 9/9 sabotages red; 936
  Blazor and Properties tests green.

- **Signal looks reach background tabs and forming signals (2026-12-02, built, not heard).**
  Cody: "are signal descripters also read with the signal it is abount, like 'btc 4h, cipher a,
  momentum turned down, large red x' ... or is this done already?" Half done already: with
  Settings > Speech "Describe how markers and lines are drawn" on, the focused chart's ladder said
  "... Large red X." But background tabs never did (`HeadlessChart` built its state with
  `DescribeSignalLooks` false whatever the setting), and the new forming lines left it out. Now
  `HeadlessChartFactory` takes `IAppSettings` and each background chart reads the setting at
  every poll (a change needs no rebuild); the browser-closed toast gets it too. Forming lines end
  with the look ("BTCUSDT 1h, Cipher B forming: Bull Signal at 64,210. Large green dot."), and
  gone / did-not-confirm say the look it had when last drawn. Still opt-in, off by default.
  Tests: one forming case, one background case (on, switched off live, off without settings);
  5 sabotages red.

- **Forming-signal lines name their chart first (2026-12-02, built, not heard).** Cody: "can the
  chart for which they are spoken also be read, like btcusdt 1h, break of structure gone". Each
  forming, gone and did-not-confirm line now starts with the symbol and timeframe, once per line:
  "BTCUSDT 1h, Market Structure Break of Structure gone." (`AutoNarrationService.OnChart`). The
  indicator name stays, so two indicators with a "Signal" can be told apart. No symbol (an empty
  chart), no lead. Tests updated plus one new; 2 sabotages red.

- **The bar-close ladder is read one indicator at a time, all of it; signals found late say how
  late; and a new opt-in heads-up for signals on the forming bar (2026-12-02, built, not heard).**
  Cody: "when the new bars read the indicator stack ladder it almost seems like signals are read
  out of order, it'll read signals for dbsi for example then cipher a then it'll read crossed above
  dbsi, then cipher b". Confirmed in the code: `ScanUtterance.Compose` sorted every clause by tier
  across ALL narrated series (all signals, then all crosses...), so one indicator's clauses were
  split up, and it kept only five clauses and dropped the rest without a word. Now (his call:
  "everything of 1 indicator should be read, not split up") clauses are grouped by indicator in
  chart order, tiers decide only inside one indicator, and speech has no cap. A desktop
  notification body carries the first five items and "And N more items." (`NarrationLadder.Brief`,
  carried on `HeadlessObservation.NarrationBrief` and the two background events); the
  in-session speech, the browser-open background speech, the browser-closed speech fallback and
  the Alt+U record keep the whole ladder. **Caveat:** with the browser closed the toast IS the
  announcement Orca reads, so there he hears the short form.
  **Bars ago.** Cody: "the market structure report swing highs and lows but I think they happen so
  many bars back but this isn't spoken". Confirmed: a hindsight mark (Market Structure's swings,
  cycle lows) said only ", on <date>", and a causal marker found late in the 20-bar window said
  nothing about its lag. Every marker found on a bar before the one that closed now says "N bars
  ago on <date>" (his wording); a confirmation says "confirmed, N bars ago on <date> at <price>".
  **Forming signals.** New Settings > Narration switch "Narrate indicator signals as they form",
  **off by default** (Cody: "have it off by default and apply to any indicator"). On the focused
  chart, for every indicator under N: a marker (dot, arrow, cross...) on the forming bar is spoken
  after it has stayed 3 s ("Cipher B forming: Bull Signal at ..."), "Cipher B Bull Signal gone."
  after 3 s away, nothing for a flicker shorter than that, and at the close "... did not confirm."
  for one he was told about that is not on the closed bar (before "New bar"). Hindsight marks are
  left out (never on the forming bar). `FormingSignalWatcher`, `NarrationScanner.SignalsOnBar`.
  **Caveats:** the 3 s are measured on chart updates, not a timer, so a quiet market can say it
  later; not for background tabs or the browser-closed monitor; the dropped-new-bar report from
  the same message is NOT addressed (Cody: don't worry about it now; suspects in TODO).
  Accessibility-lead reviewed the checkbox (nothing blocking; hint shortened as it suggested).
  Tests: grouping, uncapped speech, the notification form, the toast body, the headless plumbing,
  "N bars ago on", nine forming-signal cases; 13 sabotages each turned their guard red. 988
  narration, notification, background and settings tests pass locally; one unrelated timing test
  (`StaleIndicatorOnAssetChangeTests`, a new brick's recalculation) failed once under that load
  and passed four reruns. The full suite has not run (it runs on GitHub at the push).

- **A Canute 360 on Linux too, and whichever display is plugged in gets the chart (2026-11-28, built,
  never tried on a device).** Cody: "does brltty support other graphics displays by chance and could
  you make output models for those too and test how the terminal interacts with them as well?" Of
  BRLTTY's drivers (master e533a4e), the only real multi-line displays are the Dot Pad and Bristol
  Braille's **Canute 360** (9 lines of 40 six-dot cells); its other multi-line drivers (TTY, XWindow,
  LogText) are virtual, and it has **no APH Monarch driver**, so the Monarch is not done and its
  protocol is not guessed at. `CanuteTactileDriver` (`AccessibleTrader.Core/Services/Accessibility/Canute/`)
  is written from BRLTTY's Canute driver (LGPL 2.1+, credited in the code): `7E`-framed packets with
  `7D` escaping and a CRC-16/ISO-HDLC, the probe (column count, row count, protocol version, firmware,
  device status), and its pacing: one command at a time, the keys asked for every 100 ms, and no row
  or reset sent while the motors run (a row that replaces one costs 1.2 s, a reset 14 s; it asks the
  device status every 400 ms until they stop). Only changed rows are sent; a refused row is sent
  again after BRLTTY's 5 s retry delay. The chart goes on lines 1 to 8 (80 by 24 pins, two by three
  per cell) and the strip on line 9 (40 cells, grade 1). Keys, provisional until Cody decides: Back and
  Forward pan, line keys 1 to 4 are F1 to F4, Refresh lowers every pin and redraws, the rest do
  nothing; keys act when let go. It opens only a `/dev/ttyACM*` port whose USB device is 16C0:05E1
  with the manufacturer "bristolbraille.co.uk" and product "Canute 360" (a shared vendor ID, so the
  strings are checked), or the port in `ATT_CANUTE_PORT`; a device that does not answer the probe is
  let go and its port freed; one driver per port. **`FirstConnectedTactileDriver`** puts the Dot Pad
  and Canute drivers behind the one `ITactileDriver` the terminal already uses: connecting tries the
  Dot Pad, then the Canute, keeps the first that answers, and forwards only that display's keys and
  events (so "Canute 360 connected." is spoken by the existing coordinator). The WebHost registers it
  on Linux in Full mode only, like the Dot Pad driver. **A virtual Canute** (`VirtualCanute`, with
  `VirtualCanuteTransport`) answers like one, keeps its pins, uses a real Canute's motor times, and
  flags as a problem a bad CRC, an unknown command, a wrong cell count, a cell with dots 7 or 8, and
  any row or reset sent while its motors run; the transport can delay its answers and counts any
  command sent before the last was answered. `tools/DotPadSimulator --device canute` shows it as
  words, braille and pins (`--demo`, `--self-test` through a real pseudo-terminal, and serving one to
  the app). **A bug found by the tests and fixed:** the strip's cells came from the Dot Pad's grade 1
  translator, whose cells are in the Dot Pad's bit order (dots 4 to 6 in bits 4 to 6), while the Canute
  takes ISO 11548-1 order (dot n in bit n-1, as BRLTTY's `dotsTable_ISO11548_1` says), so every
  letter with dots 4 to 6 would have come out wrong; `DotPadBraille.ToIso` converts them, and the
  virtual Canute's braille view had the same mix-up. Tests: `CanuteTests` (25: golden frames, the CRC
  check value and residue, escaping, the frame reader, the cell layout, key bits, the port checks on a
  fake sysfs tree, the probe order and size, the pins and line 9 after a draw, no row while the pins
  move, one command at a time with a slow device, only changed rows, the newest chart wins, the retry
  delay, keys on release, Refresh, a silent port let go, unplugging, one driver per port, the composite,
  and the terminal's coordinator end to end finding the Canute behind an absent Dot Pad, drawing its
  strip and panning from its keys) and two in `DotPadRegistrationIntegrationTests` (Full mode on Linux
  builds the composite, Dot Pad first then Canute; the demo and hosted heads do not). **26 sabotages, all red** (CRC polynomial and start value, escaping and unescaping, key bit order, a cell's right column, the strip not in ISO order, ignoring the motors, no motor time, two commands outstanding, keys on press, Refresh ignored, a reset that redraws blank, resending unchanged rows, a shared port, a port kept after a failed probe, no disconnect event, either USB string unchecked, no resend, no retry delay, the composite forwarding every display's keys, trying an unavailable driver or stopping at the first, and the WebHost registering no Canute or registering it on every head). Three were green at first and their tests were strengthened: the manufacturer check (the fake sysfs tree had no device with one string wrong; now it has one for each), and the refused-row resend and its delay (the old test passed when a refused row fell back to a 14-second reset, and when it was retried at once; now the device refuses line 1 every time, and the test checks line 1 alone is tried, at least 80 ms across three tries, with no reset). The simulator was checked too: `--device canute --demo` and `--self-test` draw every pin and the strip ("BTC 43,210.5 up 2%" in grade 1), and a Python client of its own (separate framing and CRC) got the firmware from `--serve` over its pseudo-terminal and saw Back held, then let go; it first printed a blank line 9, because it checked as soon as the chart matched and the strip comes last, so it now waits for the strip.
  **Caveats:** UNVERIFIED on hardware; the tests check the driver against my reading of BRLTTY's
  driver, and a misreading shared by the driver and the virtual Canute would pass. A new chart takes
  about ten seconds on a Canute, and a strip change waits behind chart rows (rows go top first, as
  BRLTTY sends them). The F4 freeze, the two-pane layout and the strip text are the Dot Pad's, not
  designed for a 40-cell, 9-line display. Untested: the driver's own port check before opening (port
  discovery applies the same check first, so no test can reach it).

- **A Dot Pad on Linux, through our own serial driver (2026-11-28, built, never tried on a device).**
  Cody: "build this in the work tree that would be a huge improvement in marketability", with no
  device to test on ("test the packets to make sure they're formed correctly until I'm able to
  physically have a device"). Dot Inc's Linux SDK has no graphic API, and its licence (section 3.2)
  forbids reverse engineering, so nothing was taken from the SDK, its DLL or its output. The driver
  (`AccessibleTrader.Core/Services/Accessibility/Dotpad/Serial/`) is written from the protocol that
  BRLTTY's Dot Pad driver documents (BRLTTY master e533a4e, LGPL 2.1+; credited in the code): the
  `AA 55` packets and their checksum, the board-information probe, one display line at a time with
  its reply awaited, key bits, and the text strip. `SerialDotPadNative` implements `IDotPadNative`, so
  the existing `DotpadTactileDriver` (F4, the canvas, the strip, the pan keys) runs on it unchanged.
  Windows keeps the SDK. The WebHost registers it on Linux in Full mode only: the hosted and demo
  servers never get it, because their USB ports are not the user's. It opens only a USB serial port
  on an FTDI 0403:6010 chip's first interface (what BRLTTY matches), or the one port named in
  `ATT_DOTPAD_PORT`; it never tries every serial port off Windows, and a port answering no board
  information is let go after three tries. One driver holds a port at a time (the WebHost makes one per
  browser tab). When a Dot Pad's chip is plugged in but has no serial port and BRLTTY is running, the
  Dot Pad log says BRLTTY has probably claimed it and how to stop it. The strip's text goes through a
  grade 1 translator written for it (capitals, number mode kept through a decimal point and commas,
  letter sign after digits, `%` and `$`); grade 2 is not done.
  **A virtual Dot Pad** (`VirtualDotPad`) answers like a device, keeps the pins it was sent and checks
  every packet; `tools/DotPadSimulator` shows those pins as words, braille or a pin grid: `--demo` in
  process, `--self-test` through a real pseudo-terminal and .NET's serial port, and with no flag it
  serves a virtual Dot Pad on a pseudo-terminal for the app (`ATT_DOTPAD_PORT=/dev/pts/N`, F4 in a
  chart; type pan-left, pan-right or f1 to f4 to press its keys). All three were run: every pin came
  out as drawn and every packet was well formed. Tests: `SerialDotPadTests` (23 facts and theories,
  golden packet bytes, the reader's resync, key bits, the board information, the translator, the port
  checks against a fake sysfs tree, and the whole driver against the virtual Dot Pad) and
  `DotPadRegistrationIntegrationTests` (the real WebHost: Full mode on Linux builds the serial driver,
  the demo and hosted heads do not). Eleven sabotages went red: removing the Linux registration,
  registering it on every head, the checksum seed, the key bit order, the first graphic line, the port check before
  opening, one port per process, one line at a time, interface 0 only, the Windows-only fallback,
  and number mode through a decimal. The fallback one first stayed green: its test asked the real
  `SerialPort.GetPortNames`, which finds nothing on this machine, so it was moved into
  `DotpadTactileDriver.FallbackPorts` and tested with given port names, then went red. Comments in
  `IDotPadNative`, `NullDotPadNative` and `ITactileDriver` no longer say Linux cannot have one.
  PLATFORMS.md, the manual (the Tactile Display chapter, which also said the switch was on the General
  tab; it is F4, or **Braille display** on the Braille tab), docs/README and QUICKSTART say it
  is built and untried. **Caveats:** in a browser the Settings Braille tab is still hidden (it was
  hidden because a Dot Pad could never be on the server's machine), so on Linux F4 is the only switch; UNVERIFIED on hardware: whether a real Dot
  Pad answers this driver at all, which board information it sends, whether keys come on press or
  release, how the Dot Pad X differs (BRLTTY's driver names no model), and whether BRLTTY on a given
  system lets go of the device. The tests check the driver against my reading of BRLTTY's protocol,
  not against a device; a misreading shared by both would pass. Dot Inc's Windows SDK is at 3.0.3 and
  we ship 3.0.0. Bluetooth and macOS are not done.

- **The website no longer says braille and practice-account trading are untried (2026-11-28).**
  Cody: "on the website it says supports braille output but hasn't been tested on a real device this
  is incorrect. I have tested this on a dotpad second gen and will also work on the X. I've tested the
  paper account with gemini and alpaca too" (the venues' own practice accounts, he confirmed). The
  site's features, home, platforms and status pages, two FAQ answers (database rows 5 and 13,
  backed up on the VPS as ~/backups/faqs-5-13-20261129-0104.json), the search-engine feature list
  (no longer "Experimental tactile chart output") and llms.txt now say braille was tested on a
  second-generation Dot Pad and the Dot Pad X is supported, and that orders have gone through
  Gemini's and Alpaca's practice accounts but none yet with real money. An accessibility-lead review
  caught a leftover "Windows app, experimental" in the features comparison table. The braille item moved from
  /status's "not yet confirmed" list to its "Known limits" (Windows app only). README.md and
  docs/README.md say the same for trading; PLATFORMS.md already listed the second-gen as tested on
  the device. **Caveats:** the Dot Pad X has not been tried on the device (PLATFORMS still says
  confirmation pending); which orders went through the two practice accounts is not recorded, so
  TODO's per-venue trading items stay open; the release notes on GitHub for 2.16.1 still say
  ordering through any venue is untried with a real order, which remains true.

## [2.16.1] — 2026-11-28

Cody, 2026-11-28: "yes to both" (cut 2.16.1 for the runtime, and have the Windows app require it).
2.16.0's app on .NET 10.0.15: the WebHost zips and the Mac app carry it, the Windows app asks for
it, and the VPS is moved to it in the same sitting. No app code changed since 2.16.0.

Released: tag v2.16.1 = 4def4063 after CI 3/3 (xunit needed a second attempt: three known flakes,
13,521 of 13,521 on attempt 2; TODO's CI flakes item has them). Release run 46172522396: all seven
downloads, and the VPS audit found 35 plugins and the manifest in each. The accessibility lead's
review of the new text had no blockers; its one fix, dropping "(version 10)" after the runtime
version in the Windows README, is 4def4063. VPS: runtime 10.0.15 installed beside 10.0.9, both
services on 2.16.1+4def4063 at 18:02 UTC on 10.0.15 (rollbacks `*.rollback-1128-180147`).
Website: the download page (version, sizes, "10.0.15 or later", "Microsoft's download page"),
/status, llms.txt, llms-full.txt and docs-content from the tag; backup
`~/backups/trade-site-20261128-1804.tgz`.

- **The downloads carry .NET runtime 10.0.15 (2026-11-28).** 2.16.0's WebHost zips carried 10.0.11
  and its Mac app 10.0.0 (the 2.16.0 caveat below named only the WebHost), both without the Brotli
  decoder fix in 10.0.14 (GHSA-p3jp-9v83-76w9) and the rest of 10.0.14 and 10.0.15's security
  fixes. A self-contained publish bundles its SDK band's runtime; `global.json` keeps the SDK at
  10.0.3xx for rzc and the Mac job is on 10.0.100 for Xcode 26.0. Now `Directory.Build.props`
  names the runtime (`ShippedRuntimeVersion`), `Directory.Build.targets` raises the SDK's runtime
  entries to it under `PinShippedRuntime=true`, and release.yml passes that on the WebHost and Mac
  publishes. `RuntimeFrameworkVersion` was tried first and broke the Mac restore (it re-versioned
  Apple's and Android's packs too, NU1102). `verify_release_payloads.py` reads the runtime stamped in
  the zips and fails the release on any other version; it warns when nuget.org has a newer patch.
  Proven red on the real 2.16.0 Linux and Mac downloads, green on a build-only release run
  (46165186221, all seven downloads, every runtime file 10.0.15). release.yml gained a `publish`
  input (false = build and verify, no release). **Caveats:** referenced NuGet packages keep their own
  versions; the VPS is still on 10.0.9 until the next release installs 10.0.15 there. The Windows
  app, which carries no runtime, is the next entry.
- **The Windows app asks for .NET 10.0.15 or later (2026-11-28).** Cody: "yes". It is
  framework-dependent, and its runtimeconfig.json accepted any 10.0.x, so it ran on whatever
  unpatched .NET 10 the user had. `PinShippedRuntime=true` now also sets
  `TargetLatestRuntimePatch`, and the Desktop Runtime joins the raised entries, so its
  runtimeconfig names `ShippedRuntimeVersion` for .NET and the Desktop Runtime; Windows then
  refuses to start it on an older one and shows Microsoft's download message. release.yml passes
  the flag on the Windows publish and installs the pinned Desktop Runtime on the runner, because
  `package.ps1` starts the app to prove the launcher works. `package.ps1` reads the version from
  the app's own runtimeconfig and hands it to the README ("{RUNTIME} or later") and the installer,
  whose check now wants that patch or later instead of any 10.* folder, and whose message says
  "or has an older version". `verify_release_payloads.py` has a `runtimeconfig` rule: red on the
  rc1 Windows zip (10.0.0), green on a copy set to 10.0.15. Build-only run 46169446615: all seven
  downloads green, the Windows app asks for 10.0.15, the runner had it installed, and the launcher
  and install/upgrade/uninstall trials passed. README and QUICKSTART say "10.0.15 or
  later". **Caveats:** a user on an older .NET 10 now has to update it before the app starts
  (Windows Update usually has); the installer's check looks only in Program Files\dotnet, where
  Microsoft's installer puts it.
- **The rest of the hearing list heard (2026-11-28).** Cody: "all of the hearing parts I've tested like cipher be os/ob levels set by hand". Ticked in TODO: Cipher B levels in speech, live values at the bar close, your own overbought and oversold lines, volume on Heikin-Ashi, the nearby-levels switch, the three workspace audit fixes, near support and resistance on every level, no candle pattern on line charts, the "Marker" wording, the audit-tail fixes and Finnhub-only headlines. Not heard, still open: day separators (drawn only), the 9-13 against TradingView, the manual as a newcomer reads it.
- **2.16.0 released, the hosted terminal and the website moved to it, and downloads are counted (2026-11-28).** Tag `v2.16.0` = `b3467c7d`, after CI passed all three workflows on that commit. The release workflow published all seven downloads plus `plugins_trusted.manifest` and `SHA256SUMS.txt`. The VPS audit read every zip: 35 plugins and a manifest in each, and the screen reader and braille libraries in the Windows app only. The release notes say what was heard, that Hyperliquid's TWAP, vaults and dead-man's switch are untried, and that the packages carry .NET runtime 10.0.11. Both VPS services run `2.16.0+b3467c7d` (06:28 UTC; capabilities unchanged, every gate passed, rollback 1128-062807). On the website: the download page is on 2.16.0 with sizes from the release; /status says 2.16.0 and lists Hyperliquid's new tools as untried; the features page says "Backtest tab" and "Strategies and backtesting" in place of the Strategy Lab; the docs, llms.txt, llms-full.txt and the sitemap dates are updated. **Downloads are counted two ways** (Cody: "track how many downloads are hit through gotacounter"). (1) Each Download button carries `data-goatcounter-click="download-<file name without the version>"`, so the site's self-hosted GoatCounter (/stats) counts clicks per package across releases. Caveat: it counts only visitors with JavaScript on who click from the site. A test click from a browser on the VPS proved an event reaches the database; that one Linux click at 06:00 UTC on 11-28 is the test, not a person. (2) GitHub's own `download_count` per file counts every download from any link, robots included. The audit's range reads did not add to it: 2.16.0 started at 0. `~/bin/att-downloads.sh` on the VPS prints both.

## [2.16.0] — 2026-11-28

Cody, 2026-11-28: "yes cut 2.16.0". Everything below down to 2.15.0 is in it. Heard by Cody before
the cut: the new indicator groups, invert on `I`, indicators updating live, alerts on the chart
they were set on, and true buy and sell volume on MEXC. Not heard: the rest of TODO's "To hear"
(Cipher B levels, day separators, the closed-bar settle, your own overbought and oversold lines).
Not tried against a venue: Hyperliquid's dead-man's switch, TWAP, vaults and subaccounts.
**Caveat, the bundled .NET runtime is still 10.0.11**, older than the Brotli decoder fix in 10.0.14
(GHSA-p3jp-9v83-76w9). The 10.0.3xx SDK band this repo is pinned to (`global.json`, for rzc) ended
at 10.0.303, which carries 10.0.11; no 3xx SDK has the fix. No shipped code decompresses untrusted
Brotli. The way out is in TODO.

### 2026-11-28: invert and the new indicators heard; pattern names stay the market's

Cody, 2026-11-28: "inverted price pane works" and "the new indicators work good". Asked whether
chart patterns should turn over with the inverted pane: "leave patterns as they are". So the
formation drawings flip with the pane (`ChartFormationLayer`, through `RenderContext.IsInverted`)
and their names, like every other word, describe the real market. A whole-chart "mirror the
market" mode (names, directions and colours all flipped, trading off) was offered and declined;
it is not filed. Caveat: "the new indicators" was said of them together; the per-group questions
in TODO (tones apart, too many panes, too much in one detail) were not answered one by one.
Later the same day, Cody heard and confirmed the three release checks: indicators updating
live on a busy chart, alerts firing only on the chart they were set on, and true buy and sell
volume on MEXC. No code changed.

### 2026-11-27: eleven fixes from accessibility review rounds 3 and 4

Rounds 3 and 4 covered the rest of Settings, Help, the toolbar, the Go bar and the chart-type
settings dialog. I checked each finding against the code before passing it on; Cody agreed to
all eleven ("yes, proceed to address these items 1-11").

1. **Brick settings works in the public demo.** The dialog sat inside MainLayout's
   `Demo.AllowWorkspaceSaveLoad` block, so the demo offered Renko, Kagi and the rest and showed
   the settings button, and the button did nothing and said nothing. The dialog saves nothing
   (it changes the chart in memory), so it is now ungated.
2. **Settings, General, "Check every (seconds)".** The unit is in the label (it was a span beside
   the box, never read with it) and in the Settings search row. An entry outside 10 to 600 is set
   to the nearest end and said ("Background check seconds must be 10 to 600. Set to 10."); an
   entry that is not a number keeps the old one and says so. The message stays beside the field
   and in its description until a good entry, as for the dead-man's switch seconds. The hint is
   "10 to 600."
3. **Find symbol (toolbar, long symbol lists) says its match count** half a second after you stop
   typing, politely, on the interface channel. The count was only in the box's description,
   which is read when focus arrives, not while typing. Each keystroke restarts the wait, so only
   the count for what you stopped on is said. New `PausedTypingReader` does this.
4. **Settings search says its count the same way** ("3 matching settings."; "No matching
   settings."), and its count line is no longer a live region created already filled (often not
   read at all). **Export CSV says its result** ("Export complete.", "Nothing exported: no chart
   data loaded.", "Export failed: ..."), and a failure is shown as an error, not in green.
   (As first pushed, "Export complete." named no speech channel, so F2, the chart's mute,
   silenced it; CI's channel guard caught it and it is now on the interface channel.)
5. **Minimize to tray says it applies when you save** ("Minimize to tray will be off after you
   save. Closing the window will then quit the terminal..."); it said it as if it were already so.
6. **Delete theme asks first.** It now speaks "Delete the theme Mine? It cannot be undone, and
   Cancel in Settings does not bring it back. Confirm delete, or cancel." and moves focus to
   **Confirm delete** (named just that: the question has already been said); **Cancel** or Escape keeps the theme ("Cancelled. Mine was not deleted.")
   and puts focus back on Delete theme. Escape backs out of the question, not the dialog, as the
   paper and factory resets do. Choosing another theme, Cancel or Save drops the question.
7. **Dialogs are spoken by their heading.** `ModalStateChangedEvent` has a `SpokenName`, and
   MainLayout says "{SpokenName} dialog opened" when it has one. The ModalName stays the key the
   modal stack, Escape and the Go bar match. So: "Go dialog opened" (was "GoBar"), "Switching to
   analytics dialog opened" (was "ShapeChangeWarning"), and the chart-type dialog is "Kagi
   settings", "Range bar settings", "Line break settings", "Point and figure settings" or "Brick
   settings" after the chart (always "Brick settings" before, while its heading said Kagi). The
   toolbar's settings button has the same name.
8. **Fourteen Settings hints are linked to their fields** with aria-describedby (resume session,
   keep watching other tabs, live-stream other tabs, minimize to tray, touch toolbar, magnet snap,
   swing snap, where the time is read, date on every bar, 12-hour time, speech output, sound theme,
   braille, theme), so each is read with its field. The sound theme's aria-label, which hid its
   visible label, is gone. The trade status bar's two fields both pointed at one hint, read twice
   in a row when tabbing from one to the other; "Each trade shows" has its own ("The percent is of
   the margin put up.").
9. **The timeframe quick picks** say which one is in use (aria-pressed), compared case by case, so
   "1m" (a minute) and "1M" (a month) are not both pressed.
10. **The chart-type dialog's error is tied to its field.** A refused entry marks its field
    invalid and describes it with the error, so going back to it says what is wrong; typing in
    that field again clears the mark and the message. The error paragraph and the box preview
    are no longer live regions: Refuse already speaks the error, so it was said twice, and the
    preview changes on every keystroke, so it was read over and over while typing. The preview
    now describes the field it follows (ATR length, or Point and Figure's box percentage) and is
    said once, half a second after you stop typing ("Resolved box: 2.5.").
11. **Help.** It named a "Watch" button (the button is **Watch lists**) and an "Indicators button
    in the toolbar" (there is none; it is **Add indicator to chart** on the indicator bar). The
    Alt+C row listed seven of the fifteen chart types; it lists all fifteen and their Go bar codes.

Tests: `AccessibilityReviewRound3And4Tests` (new), plus the spoken name in
`ToolbarShapeChangeDialogTests`, the two-step delete in `SettingsModalTests` and "when you save"
in `MinimizeToTraySettingTests`. The Help chart-type test compares the toolbar's real options with
the Help row, so a sixteenth chart type fails it until Help names it. 26 sabotages, one per fix
and side (the dialog back in the demo gate, the key spoken instead of the heading, the reader
that never cancels or that interrupts, 1m pressing 1M, the live regions put back, Help's seven
chart types, and so on), all turned a test red; the files were restored identical and the run
after was green.

A second accessibility-lead review of the finished change found five things, all fixed: the box
preview had gone silent (above); a corrected field stayed marked invalid; Confirm delete's long
name repeated the spoken question; a search count could be said after Settings closed (Cancel or
Escape inside the half second); and "Minimize to tray on when you save" could be heard as "on
only when you save". Not changed: the quick picks' pressed state follows the timeframe shown in
the toolbar's lists, which can be one not loaded yet (it matches what the lists say); the poll
hint "10 to 600." does not repeat "seconds", which is in the label. The five have 7 sabotages of their own, all red.

Not checked: any of it in a real browser with a screen reader. The paused reads are timed in real
time in the tests (half a second), not with a fake clock. Two findings from the reviews were not
confirmed and are in TODO: Up and Down in the Go bar may move the caret as well as the
suggestion, and Help's section headings sit inside `<summary>` where NVDA's H may not reach them.

### 2026-11-26: five fixes from the accessibility review of the new trading fields

The accessibility agents were registered on 2026-11-26, and their first review covered the
dead-man's switch fields, the TWAP fields in the trading ticket and Hyperliquid's vault field. I
checked each finding against the code; Cody agreed to fixes 1 to 5.

1. **Vault or subaccount field, API keys dialog.** For Hyperliquid it is now plain text (it holds a
   public address): masked, a screen reader said "password" and echoed nothing, so a 42-character
   address could not be checked by ear. Other providers' passphrases stay masked. It has a hint
   ("Leave blank to trade your own account..."), an address that is not 0x and 40 hex characters,
   or is the main address, is refused at Save in words with the field marked invalid (editing the
   field or changing provider takes the mark and the message away), and changing the provider
   empties the field (its meaning changes with the provider).
2. **Dead-man's switch seconds.** An entry outside 30 to 3600 is corrected and said ("Dead-man's
   switch seconds must be 30 to 3600. Set to 30."); an emptied or non-numeric one keeps the old wait
   and says so. The message stays beside the field and in its description until a good entry
   (not aria-invalid: the field then holds a good number).
3. **Dead-man's switch hints.** The seconds field has its own short hint ("30 to 3600. Used only when
   the switch is on.") instead of pointing at the long one, which was read twice in a row. The long
   hint now leads with the consequence: all open orders there cancelled, which may include
   stop-losses and targets, positions left open without them.
4. **TWAP minutes.** Below 1 the field is marked invalid with a message and Place is refused, as for
   a zero quantity; before, the review said "TWAP over 0 minutes" and only Hyperliquid refused it.
5. **TWAP price in open orders.** "none filled yet" before the first slice and "average" with the
   price after, instead of a bare 0.

The reviewer also said switching the dead-man's switch on or off was silent; it is not (saving
Settings applies it and the service speaks on, off or failure). Not done, on purpose: speaking
"fields added" when TWAP is picked, and a fieldset around the two dead-man's switch fields.

A second review of the finished change found nothing blocking; two of its three small points are
fixed above (no "invalid" on a corrected seconds value; the vault error leaves with its mark). The
third is not: a Save that fails twice with the same message may not be re-read, because the
dialog's role=alert text did not change. That holds for every error in the API keys dialog, not just
this one, and is in TODO.

Tests: `AccessibilityReviewFixesTests` (16, bUnit on the three dialogs plus the three rules).
Sabotages: 17 of 17 red (vault masked again, passphrase kept across providers, no vault check, vault
not marked, clamp not said, seconds marked invalid (first that it was, then, after the second review,
that it was not), shared hint, old hint order, silent clamp rule, empty entry not said, 0 minutes not
gated, minutes not marked, bare 0 price cell, rule without TWAP, vault error kept on a provider
change, vault error kept on an edit). The aria-invalid values then moved from null to "false" to
match the dialogs' convention (ModalContractScanTests); the tests read "true" when invalid, so those
sabotages still apply, but they were not re-run after that change.

Caveats: bUnit cannot show what a browser puts in a number field, so that the seconds field shows
30 after typing 5 (the fix renders the raw entry once, then the corrected one, because Blazor diffs
against its last render) is unverified in a real browser. Nothing seen or heard in the app.

### 2026-11-26: the dead-man's switch (Hyperliquid), off by default

Cody asked for it, with his rule that orders stay until he cancels them. So it is off by default,
and a normal close or switching it off clears it; only a crash, a forced shutdown or a lost
connection lets it fire. Settings (F12) > General > Trading has "Dead-man's switch" and "Dead-man's switch seconds" (30 to
3600, 60 by default; Cody's choice), with what it does in the hint both are described by; both are
in Settings search and hidden where live trading is off.

- `IDeadMansSwitch` (SDK): a venue that cancels open orders at a time unless it is pushed further
  ahead. Hyperliquid implements it with its existing `ScheduleCancelAsync` (`scheduleCancel`, signed
  as before; a vault or subaccount profile sends it for that account).
- `DeadMansSwitchService` (Core) renews it every 20 seconds on every venue with an active trading key
  that offers it (never a withdrawal profile), so with the shortest wait one missed renewal still does
  not fire it. Saving Settings applies it at once. It is heard on: "Dead-man's switch on for
  Hyperliquid: if the terminal stops for 60 seconds, Hyperliquid cancels your open orders there, which
  may include stops and targets. Positions stay open. Closing the terminal normally keeps your
  orders." Off: "...Your open orders there stay until you cancel them." A failed renewal is said once
  per failure streak on the Critical channel, with the UTC time the last good setting still fires; the
  recovery is said once.
- Cleared on a normal close: the desktop window's Destroying handler waits up to 3 seconds for it (a
  dead network cannot hold the exit); on the WebHost the circuit's scope disposing does it. It is
  never armed where live trading is off (the hosted terminal). Paper mode does not disarm it: the
  venue's orders are real either way.
- Tests: `DeadMansSwitchServiceTests` (11) against a fake venue and a fixed clock, and 2 provider
  tests (the time goes in milliseconds and a clear sends none; no agent key means no switch, and a
  refusal comes back in Hyperliquid's words). Sabotages: 12 of 12 red (on by default, armed when hosted, a close that keeps it, no clamp, a repeated failure, off leaving it armed, ignoring the agent key, using a withdrawal profile, no recovery word, renewing after close, seconds for milliseconds, a switch without a key).

Caveats: never sent to Hyperliquid (Cody is in the US; no order has ever been sent). From the docs
alone it is unknown whether `scheduleCancel` also removes TP/SL trigger orders (the setting's text
says it may), whether a new time replaces the old one (assumed, as the SDK implies), and what the
reply looks like after the 10-a-day limit. On the WebHost two open tabs each renew it, and closing
one clears it until the other's next renewal (up to 20 seconds). The desktop's Destroying wiring
(MAUI) cannot be built here on Linux; CI's Windows-head job is the first to compile it. Nothing was
seen or heard in the app.

### 2026-11-26: three CI failures from the Hyperliquid batch fixed

The push of `40d164af` went red in CI on four tests; the session that pushed it ended before the
result came back. Three were mine: the FUND go-bar command (`SpeakFundingNow`) was missing from
the keyboard-scope list (it is global: no key, it only speaks); a TWAP progress line formatted
its end time with the ambient culture (now `ToString("HH:mm", CultureInfo.InvariantCulture)`);
and `TwapRoutingTests` was enrolled in the credential-bridge collection it never touches (the
attribute is gone). Each guard had already gone red in CI with the defect present. The fourth,
`ReconnectingWebSocketBehaviourTests.A_ping_that_gets_through_resets_the_count`, timed out at
its 20-second ceiling; its code is unchanged since 2026-09-28, it failed in 1 of the last 12
failed CI runs and passed 15 of 15 times locally, so it is recorded as intermittent, not fixed.

### 2026-11-26: Hyperliquid vaults and subaccounts

A Hyperliquid profile's third field (Passphrase, which Hyperliquid had no use for; the profile
dialog now names it "Vault or subaccount" for Hyperliquid) takes a vault or subaccount address.
Set, every exchange request carries it as the top-level `vaultAddress` and inside the signature
(the signer already hashed it; the SDK's vault test vectors pin that), and every account read,
balances, positions, open orders, fills, TWAPs, builder margins and the account mode, asks about
it, as does the order stream. The agent is still checked against the main wallet
(`extraAgents`), and the key check's message names the vault. An entry that is not an address, or
is the main address, refuses the profile before any request. **Not tried:** Hyperliquid's docs say
the main account signs for a subaccount or vault; that an agent it approved may do so is how the
official Python SDK is used but has not been seen live here. No test reaches which account the
order stream subscribes for (it needs a live socket). 12 sabotages all went red.

### 2026-11-26: Hyperliquid TWAP orders

The ticket's Type list offers **TWAP** where the venue runs one (a new SDK flag,
`ProviderCapabilities.Twap`; only Hyperliquid declares it), with Minutes and "Randomize slice
sizes". The order service refuses a TWAP to any other venue, and to paper trading, in words, so
no provider sees an order type it does not know. Hyperliquid's `twapOrder` is one signed action
(keys a, b, s, r, m, t in the docs' order) with the 60-second expiry; it is checked first like
any order (size, $10 at the mid, leverage ceiling, leverage stated) and carries no stop or
target. A running TWAP is an open order "twap:N" whose status says how much is done, at what
average and when it ends; `twapHistory` says whether any runs, and only then is `webData2`
(about 300 KB) read for the progress, otherwise the history rests a minute until the stream's
new `userTwapHistory` subscription says a TWAP changed. Cancel sends `twapCancel`, cancel-all
stops TWAPs too, modify refuses. Its start and end are announced through the order stream (the
first frame, the history, is skipped); "error" with some traded is a cancel carrying the
venue's reason, with nothing traded a refusal; the poller resolves "twap:N" from `twapHistory`.
Checked live on 2026-11-26: both actions signed from a throwaway testnet key with no account
recovered that key's address (and another address with the keys out of order); `twapHistory`,
`webData2` and the history snapshot frame recorded from a public account running TWAPs
(`recorded_twap.json`). **Not seen:** a live (non-snapshot) `userTwapHistory` frame, read as the
snapshot's shape; any real TWAP placed. Slice fills are not in the fills list (they are only in
`userTwapSliceFills`, capped at 2,000). 32 sabotages across the wire, provider, stream, order service and order log all went red.

### 2026-11-26: Hyperliquid builders' markets (HIP-3) can be traded

Orders, modifies, cancels and leverage on builders' markets (xyz:TSLA-PERP and the rest) are
sent under the builder's asset id (100000 + 10000 x its number + its place). Before the first
one, the builder's number is checked against `perpDexs`, the list Hyperliquid's own SDK numbers
from: a builder whose place differs, or a failed read of that list, refuses its orders in words
rather than risk trading another market. A builder margined in a coin other than USDC is refused
too (none with a live market was, on 2026-11-26). Each builder keeps its own margin, so
positions and open orders are read per builder (`clearinghouseState` and `frontendOpenOrders`
with `dex`) and merged; a failed builder read fails the whole read rather than drop positions.
A builder where the account held nothing is not asked again for a minute (an open-orders read
weighs 20 of the 1,200 a minute), unless an order there or the stream naming one of its markets
wakes it. On a classic account each builder's margin is its own balance row, `USDC-PERPS-XYZ`,
priced and sized as USDC; an opening order on a builder with no margin there is refused with
"move USDC to xyz on Hyperliquid's website first" (the terminal moves no money). A unified
account trades builders from its spot USDC and shows no such rows. Recorded fixtures from a
public classic account (xyz: positions and orders; para: empty) and `perpDexs`, 2026-11-26.
Sabotage 18/18. **Not tried with a real order**; the mode "portfolio margin" on a builder was not seen.

### 2026-11-26: Hyperliquid orders expire 60 seconds after they are signed

Orders and modifies now carry `expiresAfter`, 60 seconds past the nonce and inside the signature,
so an order held up on the way is refused rather than placed at a price that has moved. Cancels,
leverage changes and the dead-man's switch carry none: a late cancel is still wanted. Checked
live on Hyperliquid's testnet from a throwaway key with no account (nothing can trade): the
exchange recovered that key's address from a signature with the expiry in it, and a different
address when the expiry was sent but left out of the hash, so the stamp is signed the way the
exchange checks it. **Not recorded:** the exchange's wording for an expired order (that key is
refused before the expiry is looked at); any refusal that speaks of expiry gets a sentence added
pointing at the computer's clock. Sabotage 7/7.

### 2026-11-26: Go bar `FUND`: a perpetual's funding and open interest, now

Hyperliquid publishes funding and open interest only as they stand now (no open-interest
history), so the indicators could not show its open interest at all. `FUND` (or `OI`) in the Go
bar, with no key, asks the chart's venue and says one sentence: funding per 8 hours whatever the
venue's period (Hyperliquid pays hourly), who pays whom, how often, roughly what it comes to over
a year; open interest in the coin and in dollars; mark against index (Hyperliquid's oracle), as
a percentage; the last 24 hours' volume. A venue gives it through a new SDK capability,
`IPerpetualContextProvider`; only Hyperliquid has it, and another venue's chart says so. A spot
pair says it has no funding. Live read-only through the real provider on 2026-11-26 (BTC, HYPE,
xyz:TSLA, para:TOTAL2; PURR/USDC spot got none); recorded `metaAndAssetCtxs` fixture; sabotage
10/10. Not heard in the app.

### 2026-11-26: Hyperliquid's builder markets (HIP-3): charts, live bars, book and funding

Hyperliquid also lists perpetuals that other firms deploy on it ("HIP-3"): on 2026-11-26, 178 of
them across four builders, most of them xyz's shares, metals and indices (xyz:TSLA-PERP traded
$28M that day, its index XYZ100 $533M). The terminal listed none. They now join the Futures list
under the venue's own names ("xyz:TSLA-PERP"; a builder's "BTC" never collides with
Hyperliquid's), read in one `allPerpMetas` call, and chart, stream, show the book and feed the
Funding Rate indicator like any other market. Builders that delisted everything (flx, vntl,
hyna, km, cash, abcd) are left out. **Not traded yet:** each builder keeps its own margin, and
positions there are read per builder, so an order, a modify or a leverage change on one is
refused in words rather than opening a position the terminal could not see. Checked live and
read-only through the real provider; recorded fixture; sabotage 10/10. Not seen or heard in the app.

### 2026-11-26: Five change-log tests were a date bomb (CI red on 2aa6922f)

The push of 2aa6922f went red on GitHub: five ChangeLogStore/ChangeLogRecorder tests failed,
every run, locally too. Their entries are stamped 2026-11-18, but the store drops entries over
a week old by the REAL clock, so from 2026-11-25 10:00 UTC each entry was pruned as it was
written. The app was right; the tests now give the store a clock fixed at their own date, as
the other change-log tests already did. 66 change-log and brief tests pass.

### 2026-11-26: Funding Rate on a Hyperliquid chart is Hyperliquid's own, and keeps arriving

Cody, 2026-11-26: "continue with HL work". On a Hyperliquid chart the Funding Rate indicator asked
Binance's archive for the chart's symbol with "USDT" added: "BTC-PERP" became "BTCPERPUSDT_FUNDING",
which does not exist, so the pane stayed empty. Now `FundingRateProvider` asks the Hyperliquid
provider for "BTC-PERP_FUNDING", which reads the venue's `fundingHistory` (500 hours a page,
walked back by the cross-series cache). Hyperliquid pays every hour; the rate is shown times eight
in percent per 8 hours, so the indicator's levels mean what they mean on 8-hour venues. Checked
live and read-only: 1,500 contiguous hours each for BTC and HYPE, HYPE reading the venue's base
rate 0.0100. Open Interest and Crowding still read Binance's archive there, because Hyperliquid
publishes no open-interest history. The indicator's description also named OKX as its source; it
has been Binance's archive since April.
- **The cross-series cache now refreshes.** It fetched each series once per session, so any
  funding, open-interest or other cross-series pane stopped at the hour the chart opened. Once a
  series' timeframe has passed (at least a minute), a read starts a fetch of the newest page in
  the background and merges it in, the newer reading of an hour winning; a failed fetch keeps
  what was there and is tried again a timeframe later. Reads never wait for it.
Sabotage 10/10. Not seen or heard in the app.

### 2026-11-26: Hyperliquid fills are pushed, and a unified account's USDC is counted once

Cody, 2026-11-26: "start on hyperliquid's work" (build it fully for users outside the US; he
cannot trade it himself). Three changes, all tested against replies recorded that day from public
mainnet addresses, read without a key:
- **Balances counted the margin twice on a unified account.** Hyperliquid's unified and
  portfolio-margin accounts trade perpetuals from the spot USDC, and the provider listed both the
  spot USDC and a `USDC-PERPS` row for the same money (the recorded account: 978.324102 margin used,
  978.324102 spot USDC on hold). The provider now asks the account's mode (`userAbstraction`, kept
  ten minutes) and lists the perps row only for a classic split account. If the mode cannot be
  read, the spot reply tells them apart.
- **Order events are pushed instead of polled.** A new `HyperliquidOrderStream` subscribes to
  `orderUpdates` and `userFills` for the account address on its own socket, so fills, partial
  fills, cancels and refusals are announced as they happen, including orders placed on
  Hyperliquid's website. The live stream showed that a partial fill sends no order update, a fill
  can come before its order's "open", and fills come before the "filled" that ends them; the stream
  tallies fills per order, announces a partial only for an order whose size it knows, holds a
  "filled" up to 2 s for its fills and otherwise takes the price from the fill history, and reads
  the order type to say "stop" or "take profit". The history sent on subscribing is not announced.
  Cancels and refusals the user did not ask for carry the reason in words (25 status names). While
  the socket is down or unconfirmed, placed orders are polled as before.
- **Recorded fixtures** for positions, open orders, fills, order status and the order stream.
  A 60-second read-only run of the real provider against a busy public account gave 3,482 updates
  and showed a cancel's filled size as 0.0044299999999999895; sizes worked out by subtraction are
  now rounded to 10 decimals.
Sabotage: 5/5 balance and fill checks, 8/8 stream checks, all red and restored. Still never sent a
real order, and no triggered stop or target has been watched filling through the stream.

### 2026-11-26: the Strategy Lab stays in the repository

Cody, 2026-11-26: "keep it in repository and if users shouldn't download it specifically remove
mention from the website about it." The README's feature list called it "a strategy lab for
backtesting" as if it came with the app; it now names the terminal's own backtesting and says the
lab is repository-only. The website's features page claims the lab is in the download (two places
in `includes/features.php`); the replacement words are in TODO and go out with the next release,
not before. The manual's "The Strategy Lab" section, which explained how to clone, run and export
from the lab, is cut to one sentence saying it lives only in the repository (Cody: "cut the manual
to a one line mention"); the lab's own docs (LAB_DESIGN.md, STRATEGY_CATALOGUE.md) keep the detail.
The catalogue's strategies are not shipped in the terminal (Cody: "don't ship the strategies"):
the one control-tested spec's verdict is that its numbers carry no information, and the
2026-08-01 library policy stands.

### 2026-11-26: Gemini's limit-only and post-only markets take the orders they allow

Cody, 2026-11-26, asked whether a Gemini limit_only market should let limit orders through: "I'd
say of course". Until now `GeminiProvider.GetSymbolRulesAsync` set `NotTrading` for every status
but `open`, so closed, cancel_only, limit_only and post_only all refused every order before it was
sent. Now only closed and cancel_only (and anything unknown) do. The status is kept beside the
cached rules, and `ModeRefusal` sorts the rest by order type:
- **limit_only**: a limit order goes out. A market order is refused, because Gemini's market order
  here is an immediate-or-cancel limit priced through the book, which takes liquidity. A stop-limit
  is refused too. Both refusals are in words.
- **post_only**: only a limit with Post-only ticked goes out, as `maker-or-cancel`. Anything else is
  refused with the advice to tick Post-only.

Kraken already refuses non-limits in both modes (`KrakenPairRules.Refusal`), and Coinbase refuses
every order on a post-only market. Three tests in `GeminiVenueRulesTests`, and three sabotages went
red: the old refusal, no mode check, and post-only taking any limit. **Caveat:** these are run
against the venue's documented statuses on a fake; not tried on a live Gemini market in either mode.

### 2026-11-26: on paper, a second venue's order adds to the trade instead of being refused

Cody, 2026-11-26, on paper with several tabs and venues: "it should pull from one account balance
since the venue doesn't matter in paper mode", and "make it consistent across the board". It was
already one balance (`PaperAccountHub`). But with BTCUSDT bought on a Kraken tab, a buy from a
Bitstamp BTCUSDT tab was refused ("your paper BTCUSDT trade is on Kraken..."), while a close or a stop
from that tab was already moved onto Kraken. Now every order is treated like the close: it is placed
on the trade's venue and priced from there (Kraken's 80,600, not Bitstamp's 80,400), a limit rests
there and fills on that venue's bars, and the fill says "Added to your paper BTCUSDT trade on Kraken,
at Kraken's price: paper keeps one position per symbol." An order moved this way does not change the
chart the trade is priced from, even when the trade's venue has no tab open. **Caveat:** a resting
order's sentence is kept in memory only; after a restart it still fills on the right venue but
without the sentence. A venue's own practice account (Gemini sandbox, Hyperliquid testnet) is still
separate.

Tests: `PaperVenueTests`, where the refusal test is replaced by three:
- a market buy adds at the trade's venue's price and says so;
- a limit rests on the trade's venue, is not filled by Bitstamp trading through it, and fills on
  Kraken with the sentence;
- with Kraken's tab closed, the trade stays filed under Kraken 1 hour, not the Bitstamp 15-minute
  chart in front.

Sabotaged 4 of 4 red: no move for entries; the market fill's sentence dropped; the resting fill's
sentence dropped; and a moved order rewriting the trade's chart. Not tried by Cody.

### 2026-11-26: "entered overbought" on a closed bar follows your lines too

Cody, 2026-11-26: "If I adjust an os/ob level or any level that's customizable in an indicator, that
level must be correct when read back through speech and sound just as Cipher B." An audit of every
voice and sound that names a zone found one more that did not: the bar-close narration ("RSI: RSI
entered overbought.") came from `IndicatorContextAnalyzer`'s fixed table, 70/30 for RSI and ±53 for
Cipher B's Wave Trend, whatever the lines said. Because those components have a table row, the
level-cross route that reads the lines stands aside for them, so moving RSI's line to 80 changed the
arrowing speech, the zone noise and the alerts but not this sentence. Now the analyzer reads the
component's own overbought and oversold lines through the helper the zone alerts use
(`AlertZones.Threshold`, so the two can't disagree). The table's numbers are used only for a
component with neither line (Cipher B's Money Flow Wave answers to its zero line only, and its ±5 is
the dead band for "bullish"/"bearish"). If one line is deleted, its old number does not come back.
The lines replace the table only where the table has numbers, so an oscillator without a row is still
said once, by its line ("crossed above overbought, 80"), not twice.

The rest of the audit: the `{zone}` speech token, Cipher B's waves (8605678a), the zone noise, level
earcons, level-cross narration, Ctrl+Left/Right, zone alerts and the DSS bar summary all already read
the lines as set. Five indicators' `GetDetailFact` sentences still compare against fixed numbers (CCI
±100, DSS 80/20, Fisher ±1.5, and the Skender RSI/Stochastic ones read the parameters), but no key
speaks them: Alt+Shift+D reads the raw values on purpose (`BarDetailService.FocusedSeriesFact`).
They are left as they are and reported, not fixed.

Tests: 6 in `ZoneNarrationFollowsTheLevelsTests`, run through the real analyzer and
`AutoNarrationService`:
- raised lines leave 75 unnamed and name 85;
- a raised oversold line names 32;
- a lowered line names 65;
- a deleted oversold line does not bring back 30;
- an RSI with no lines keeps the table's 70 (the floor for the silences);
- an oscillator without a table row is said once, by its line.

Sabotaged 3 of 3 red: always the table; no table-row guard (a doubled "crossed above overbought, 80.
RSI entered overbought."); and the deleted side falling back to the table. Not heard by Cody.

### 2026-11-24: Cipher B's waves say overbought and oversold at the levels you set

Cody, 2026-11-24: "i changed the ob and os levels in cipher b to 60 and 75 and -60 and -75 but it stil
said over sold when the value was above -60". The waves' own speech (`CipherBProvider.GetWTValueSpeech`)
compared against a fixed ±53; the lines, their sound and the bar summary already followed the settings.
This was filed in TODO as a known caveat. Now a provider's own words can carry `{zone}`, which
`ProviderSpeechStrategy` fills from the series' level lines as set (the same `ResolveZone` the RSI
and Stochastic templates use), and Cipher B's waves use it: with Trigger 1/2 at ±60 and the extremes at
±75, a wave at -57.8 says just "-57.8", and one past -60 says "oversold". Defaults unchanged (±53).
Tests: 3 in `CipherBWaveZoneFollowsTheLevelsTests` (raised levels leave 53 to 60 unnamed; past them
still named; the defaults still name past 53 and no "{zone}" is ever read out). Sabotaged 4 of 4 red,
the old fixed ±53 among them. Not heard by Cody.

### 2026-11-23: indicators update on every live tick, not only on a new bar or a tab switch

Cody, 2026-11-23: "the indicator values like in cipher b don't update I have to switch tabs then go
back and then i see them updated". His server was on the newest build (main 0d181e86); the bug was
in it. **Cause:** a live tick updates the bars in the store (`UpdateDataAction`) and stamps
`LiveTickObservedAction`, but DataManager deliberately does not raise `DataUpdated` for it, and
nothing in `DataOrchestrationService` watched the ticks. So the forming bar's indicators were worked
out only when a new bar moved the view or a tab switch forced a full pass, while the candle and
Volume (which are not computed there) kept moving. **6a3a3d73's fix (2026-11-22) was real but did
not reach this:** it stopped a busy market cancelling every recalculation, and its test raised
`DataUpdated` by hand, which a production tick never does. Reproduced on a silent copy of his session
(port 5299, Bitstamp BTC/USD 1h): over three readings 80 seconds apart the Heikin-Ashi close went
61284.89, 61280.89, 61309.66 while EMA 10 stayed 61482.47 and Cipher B stayed -14.2 / -9.4 / 14.0.

**Fix:** `DataOrchestrationService` recalculates on each change of `LastTickUtc`. Two things change
with it, because every tick now asks for a pass: (1) passes start at most every 250 ms
(`MinPassGap`; ticks in between fold into the next pass, which runs on the newest bars; a full
recalculation that is owed, such as a new chart, an added indicator or a tab switch, does not wait);
(2) the order book, a network request that used to be fetched before EVERY pass, is fetched only
while an order-book heatmap is on the chart, at most once a second, the last one reused between.
Nothing but the heatmap and its history read it.

**After the fix,** the same probe read EMA 10 as 61492.13, 61490.87, 61486.39 and Cipher B's fast wave
as -13.3, -13.3, -13.5 (it is smoothed on Heikin-Ashi candles, so a small move does not change its
first decimal). Tests: 3 new in `StaleIndicatorOnAssetChangeTests` (a store tick alone recalculates on
the new close; forty ticks in 1.6 s give at most four passes a second and end on the newest; the book
is not fetched without a heatmap and at most once a second with one); the busy-market test now
carries a heatmap so it still waits on the book. Sabotaged 4 of 4 red (no tick subscription, no gap,
book always fetched, book every pass). **Not checked:** the trade-volume indicators (Buy and Sell
Volume, Volume Delta (trades)) were added on the same path and should now move live too; not probed.
Not heard by Cody; he needs to restart his server on main.

### 2026-11-23: Binance futures charts update live again

Found while adding Binance's trades. Binance moved its futures market streams (klines, trades) to a
`/market` path on `fstream.binance.com`. The old `/ws/` path still opens for them and then sends
nothing, with no error, so the plugin's socket looked connected and a futures chart simply stopped
updating. Measured 2026-11-23: `btcusdt@kline_1m` gave 0 messages in 20 seconds on `/ws/` and 50 on
`/market/ws/`; through the plugin, 0 live bars in 20 seconds before the fix and 60 after. The futures
klines now use `/market/ws/`. Depth still streams on `/ws/` and is unchanged; the testnet sends on both
paths and is unchanged. The kline URL test now expects `/market/ws/` and goes red with the fix taken
out. **Not checked:** the futures user-data socket (order fills) still opens on `/ws/` with a listen
key; whether Binance moved it as well needs a real key to see. Spot is unaffected. Cody is in the US,
where Binance is blocked, so he cannot hear this one.

### 2026-11-23: true buy and sell volume from the exchange's trades (MEXC first)

**Bitstamp added** (the demo's crypto venue): its own socket on `live_trades_<pair>`, `type` 0 = buyer
took, 1 = seller took, `microtimestamp` for the time. Checked live 2026-11-23: on 60 of 60 trades the
newer order (the taker's) was on that side, and two whole minutes of buy plus sell equalled the candle's
volume to the satoshi (0.54558938 and 5.9690261 BTC). Tests: 7 more in `TradeFlowTests` (sides, another
book's trade, a subscription notice, an unknown type, a zero amount, junk, the whole-second fallback).

**Kraken added** (spot): its own v2 socket on the `trade` channel with `snapshot:false`, so the 50 trades
before subscribing are not counted; `side` is the taker's (80 of 80 buys at the ask, sells at the bid,
checked live). A whole minute of buy plus sell equalled Kraken's candle volume exactly (6.35503979 BTC).
The ISO timestamps are read as text: `JObject.Parse` would have turned them into local-culture dates
without their fraction. Tests: 6 more (sides and UTC time, a German-culture machine, a snapshot, another
channel, another pair, junk). Sabotaged, Bitstamp's parser too: 13 of 13 red (sides flipped, each filter
removed, microseconds read as milliseconds, no whole-second fallback, dates parsed by Newtonsoft, local
time).

**Coinbase added**: its own socket on the public `market_trades` channel, plus `heartbeats` so a quiet
product's socket stays open. **Coinbase's `side` is the MAKER's, so it is turned round** (BUY means a
seller took the trade). Checked two ways on 2026-11-23: against the book, 63 trades to 13 printed on the
side the maker reading predicts; and the same trade ids carry the same side on Coinbase Exchange's REST
trades, whose side is the maker order's (21 of 21). The 100-trade snapshot sent on subscribing is skipped.
Coinbase numbers each message on a socket; a gap means one was lost, so the stream counts as dropped and
up again, and that bar is not counted. Live: a whole minute's buy plus sell equalled the Advanced Trade
candle's volume exactly (13.55263013 BTC; the Exchange candle endpoint had not published the minute yet).
Tests: 8 more. Sabotaged 10 ways, all red; one ("a new socket's first number is a gap") was green until a
test started a socket's numbering somewhere other than 0.

**Gemini added**: the plugin had no socket (it reads over REST), so the trades come from Gemini's v1
market data socket with trades only (`bids=false&offers=false&auctions=false`) and heartbeats, which
sends nothing from before connecting. v1 labels `makerSide`, the resting side, so `ask` means a buyer
took the trade: checked live against the v2 feed's taker `side` for the same trade ids, opposite on 97
of 97. An auction trade has no taker and is left out, so on a pair with an auction that bar's buy plus
sell is short of its volume. v1 numbers every message (`socket_sequence`), so a lost one marks the bar
uncounted as on Coinbase; the gap check moved to the Sdk (`MessageSequence.IsGap`) for both. The
socket follows the plugin's sandbox setting. Live: two whole minutes equalled Gemini's candle volume
exactly (0.0870194 and 0.02521027 BTC). Tests: 7 more. Sabotaged 11 ways, all red (sides flipped, an
auction read as a buy, each filter removed, the number read only from trade messages, milliseconds cut to
seconds, and the gap check's three rules); a gap not acted on in the socket code is not covered by a
test, only by the live run.

**Hyperliquid added** (perps and spot, through the plugin's own coin lookup): its own socket on the
`trades` subscription, with the plugin's ping. `side` is the taker's, `B` a buyer and `A` a seller (46 of
47 trades outside the spread, checked live). Hyperliquid sends the last few trades on subscribing without
marking them; they are older than the moment counting starts, so the tape leaves them out. Live: two
whole minutes equalled the candle volume exactly (112.1184 and 143.64028 BTC). Tests: 6 more, each
spoiling one trade of a real two-trade message and checking the other still comes through. Sabotaged 7
ways, all red.

**Kraken Futures added**: the plugin had no socket at all (REST only), so this is its first, the v1
futures socket's `trade` feed plus its `heartbeat` feed. `side` is the taker's (196 of 219 against a
ticker that lags the trades, none inside the spread). Fills and liquidations count; block trades are
agreed off the book and have no taker, so they are left out. Trades are numbered per contract and the
numbering carries on from the snapshot sent on subscribing (checked live: no jumps in 97), so a jump is a
lost trade and that bar is not counted; the snapshot's own trades are from before counting starts and
are not added. (The earlier probe that saw nothing had used PI_XBTUSD; the plugin's contracts are PF_.)
Live: a whole minute equalled the candle volume exactly (1.5802 BTC on PF_XBTUSD, a quiet contract, so
only one minute fell inside the window). Tests: 10 more. Sabotaged 10 ways, all red; one first try (taking
out the snapshot's early return) stayed green because it changes nothing, as the snapshot falls through to
the feed check, and was replaced by one that adds the snapshot's trades, which went red.

**Binance added**, spot and USD-M futures: the `aggTrade` stream (futures on the new `/market` path, see
"Binance futures charts update live again" above). `m` says the buyer was the maker, so true is a seller
taking (against the book: spot 2,096 to 522, futures 4,676 to 863, the book ticker being a separate
socket that lags). Aggregate trades are numbered one after another per symbol (no jumps in 2,790 spot
and 5,711 futures), so a jump is a lost trade and the bar is not counted. The stream takes no text ping,
so every 30 seconds it is asked for its subscriptions instead; it answers and stays open (checked on
both hosts), and a dead connection fails on the send. Live: **spot** equalled the kline volume exactly in
6 of 6 minutes (through `data-stream.binance.vision`, the same data; `stream.binance.com`, which the
plugin uses, is blocked from the US, so the plugin's own spot socket was not run). **Futures**, through
the plugin: 4 of 8 minutes exact and the rest a little short, by 0.002 to 1.472 BTC (at most 0.56
percent of the minute). The futures trade stream leaves out a few fills the kline counts. No aggregate
straddled a minute, and liquidations do not line up with the shortfall, so why is not known; the manual
says the two can add to a little less there. Tests: 13 more (including a de-DE culture test for the
decimal strings and the futures `/market` URL). Sabotaged 10 ways, all red.

**Manual fix:** the volume group's "All four are causal ... the strategy builder offers them" paragraph
had ended up under the trade-volume section when it was added, where it read as if the trade
indicators could be used in a strategy (they cannot). It is back under the four it means, which it now
names.

Cody 2026-11-23: *"true buy sell volume if only pertaining to one exchange no. if it can be useful for
any exchange, yes."* It can: almost every crypto venue streams its public trades with the taker's side.
This commit builds the shared part and MEXC; the other crypto venues follow one at a time, each checked
live against its own candles.

- `Sdk/Interfaces/ITradeStreamProvider`: an optional plugin capability, `SubscribeTradesAsync(market,
  symbol, onTrade, onCounting)`, yielding `PublicTrade(Time, Price, Quantity, TakerSide)`. `onCounting`
  is true on every (re)subscribe and false on a drop, so a bar a reconnect fell in is not counted.
- MEXC: spot reads `spot@public.aggre.deals.v3.api.pb@100ms@SYMBOL` (protobuf `PublicAggreDeals`,
  tradeType 1 = buyer took, 2 = seller took); futures reads `sub.deal` / `push.deal` (`T` 1/2, `v` in
  contracts). Checked live 2026-11-23: spot sides agreed with MEXC's REST `isBuyerMaker` on 72 of 72
  matched trades, and one minute's buy plus sell equalled its candle's volume on spot (17.1151 BTC) and
  futures (2,329,360 contracts).
- `Feeds/TradeFlowService`: one `TradeTape` per venue, market and symbol, opened the first time an
  indicator asks and closed after 10 minutes nobody has. Per-second buy and sell sums, kept 3 days, and
  the stretches the stream was up. `Sum(from, to)` answers only for a span the stream saw from its first
  second, up to now for the forming bar. A venue not loaded yet at startup is asked again on the next
  tick rather than written off; a failed stream waits 30 seconds before the next try.
- `Indicators/TradeFlowProvider`: **Buy and Sell Volume (trades)** (`TRADE_VOLUME`, buy up, sell drawn
  down) and **Volume Delta (trades)** (`TRADE_DELTA`, a running total from the first counted bar, back to
  zero after a blank one, with the zero level). Blank before counting; the detail says why (connecting,
  counting since, dropped, or the venue sends no sides). Speech: *"Buy 12.4, sell 8.1: buyers took 60
  percent."*
- The chart's market (`__market`) is now stamped on indicator parameters beside `__symbol`,
  `__provider` and `__timeframe`, on all three orchestrator paths and the headless chart: spot and
  futures are different streams.
- `SignalCatalog.LiveOnly` withholds both from the strategy builder with a reason: a backtest has no
  trades and the condition would never fire.

Tests: `TradeFlowTests` (30): MEXC spot and futures decoding (sides, junk frames, a kline frame); the
tape (split by second, a bar the stream started inside is blank, the forming bar to now, a drop, a late
trade, retention); the indicators (blank bars, sell drawn down, the running delta and its reset, no venue
means no stream, the unsupported message, speech, causality on fewer bars, withheld from strategies); the
service (one stream per symbol, trades reach the tape, a venue without the capability, a venue not loaded
yet, the retry pause, the idle close). `HeikinAshiIndicatorCandlesTests` now also checks every
recalculation path and the headless chart pass the chart's venue, symbol and market.
Sabotages: 35 of 37 red (sides flipped on spot and futures, the side, size and channel filters, the
futures array form, the tape counting a bar the stream did not see from its start, no retention, the
bar's end second included, trades appended out of order, a drop not ending the stretch, a stream per
ask, a venue not loaded yet written off, no retry pause or no retry, the capability unchecked, the idle
close never or at once, trades not wired to the tape, spot and futures sharing a tape, sell drawn up,
uncounted bars as zero, the last bar zero-width, the market not passed, the delta not reset or not
running, no reason for a blank, the share flipped, the sell speech sign, a stream with no venue, the
strategy builder offering them, and each of the four places the market is stamped). The two that
stayed green were guards that did nothing: MEXC's body-type check before a null check that already
covers it, and clamping a bar's end to now, which no up-stretch can tell apart. Both removed.

**Caveats:** not heard by Cody. MEXC, Bitstamp, Kraken spot and futures, Coinbase, Gemini, Hyperliquid and Binance spot and futures (futures a little short of the candle volume, see above); every crypto venue with a trade stream. No history, by the nature of the source: a bar is
counted only if the chart was open from its start, so a freshly opened chart shows nothing for the first
bar or two. The count lives in the server process: a restart starts it again. Not on the VPS yet (ships with
the next release; the demo's live crypto venue is Bitstamp, so the demo will have it).

### 2026-11-23: day separators

Cody 2026-11-23: *"if day separaters are a feature of other trading platforms, add them as a visual
toggle with a default of off."* They are: TradingView's session breaks, and the same in MetaTrader,
thinkorswim and NinjaTrader. **Settings → Appearance → Draw day separators**, off by default, applied
at once and put back by Cancel like the other live previews there.

- `Rendering/DaySeparatorPainter`: a dotted vertical line at the left edge of the first bar of each day,
  in every pane, over the background tints and under the data. The day is the one the time axis and
  the readouts use (`SpeechTimeFormatter.ToBarDisplay`): the user's clock, or UTC when times are set to
  UTC. A line at UTC midnight would stand six bars from the axis's new date on a Chicago hourly chart.
- No line on a daily-or-coarser chart (every bar is its own day). A gap of several days (a weekend)
  is one line, at the first bar after it. "Daily" is `SpeechTimeFormatter.IsDaily`, the one place
  the threshold lives: the first version wrote `>= 86400` out itself, which
  `DailyBarThresholdLivesInOnePlaceTests` exists to catch, and it would have failed CI. Found
  before any push, while running another sabotage; every repo-scanning test class (83 classes, 769
  tests) was then run and passes.
- `ChartRenderer.Render` takes `daySeparators`; `ChartFrameRenderer` reads `IAppSettings.ShowDaySeparators`
  each frame (key `appearance.showDaySeparators`). In the settings search as "day separator", "session
  break", "midnight".

Tests: `DaySeparatorTests` (12): where the lines go in UTC and on a Chicago clock (bar 6, not 0, in
winter), one line a day, a weekend gap, none on daily bars; pixel checks that the switch draws exactly
those columns and nothing else, that it draws nothing switched off or on a daily chart, that the frame
follows the setting, and that it is off by default. `SettingsCommitVocabularyTests` now covers the
checkbox's Cancel and reopen. Sabotages: 13 of 13 red (not painted, painted with the switch off, the frame ignoring or forcing the setting, daily bars included, the time of day compared instead of the date, the previous day never advanced, the line a bar late, UTC instead of the speech clock, a 4-pixel stub, default on, Cancel or reopen not restoring it). The Cancel one passed at first: the settings test checked the field was put back but not the saved setting, and now checks every live preview that way.

**Caveats:** not seen by Cody. It is a drawing only; the date was already spoken when the cursor
crosses into a new day. The day is always midnight to midnight on the user's clock: there is no
choice of session (a stock's 9:30 open, a forex 17:00 New York roll). Not on the VPS (ships with the
next release).

### 2026-11-23: auto Fib retracement and auto trend lines

Indicator group 6 (Cody 2026-11-22). First checked against the suite: the Fibonacci retracement was a
drawing tool (both ends placed by hand), nothing drew one from the swings, and nothing drew trend
lines. **Chart pattern recognition, the group's third item, was already built**: `ChartFormationLayer`
draws what `ChartPatternDetector` finds (Settings → Appearance, off by default) and the formations are
spoken, so nothing was added for it. Both new ones are in `AutoPatternProviders.cs`, registered in the
desktop app, the web app and the lab, and named in `NavigationFeedbackManager.LevelName` ("Near
support at ..., Fib 61.8", "..., trend line resistance").

- **`AUTO_FIB`**: at each bar, the last two ZigZag turns confirmed by that bar (`ZigZagProvider.Compute`,
  5 percent by default, the same setting), levels 0 / 23.6 / 38.2 / 50 / 61.8 / 78.6 / 100 measured back
  from the newer turn, as step lines. Marks `NewFibSwingUp` / `NewFibSwingDown` on the bar a new turn
  is confirmed and the levels are redrawn. These marks were added when the narration-route guard
  (`EveryShippedIndicator_ActuallySpeaks_WhenNarrationIsOn`) failed on the first draft: levels alone
  gave narration nothing to say. The detail gives the swing, the bars since it ended and how far the
  close has retraced, between which two levels.
- **`AUTO_TRENDLINES`**: pivots by `PivotMath.IsPivot` (10 bars each side by default). A resistance
  line through the last two pivot highs when the newer is lower, a support line through the last two
  pivot lows when the newer is higher, each drawn from the bar its second pivot is confirmed. The
  first close through a line is marked and ends it; the next pivot can start a new one.
- **Neither is drawn back over the bars before its swing or pivot was known.** On the chart a trend
  line starts `pivotBars` bars right of its second pivot. TradingView's auto tools draw from the pivot
  itself, which on past bars shows a level nobody could have seen.

Tests: `AutoPatternsTests` (15) on hand-drawn fixtures worked out on paper (the swing turns and the
bars they are confirmed on, the line's slope 5/6 a bar and its break bar), five more in
`NearLevelTests`, and the provider-wide contracts (causality, metadata, narration). Sabotages: 25 of 25 red (turns used before they are confirmed, the level arithmetic and 61.8, the marks firing every bar or on the wrong side, the reversal percent and pivot bars ignored, a pivot read before its right-hand bars, rising highs or falling lows drawing a line, the slope, the break firing twice or the line running on past it, the detail and spoken names, the near-level names, the narration marks, the web registrations).

**Caveats:** not heard. Not on the VPS (ships with the next release). The trend lines only join two
pivots; they do not look for a third touch, and they ignore wicks through the line between the
pivots. The Fib levels are retracements only, no extensions (the FIBEXT drawing tool still does those).

### 2026-11-23: session levels (previous day/week/month, session high/low and opening range); weekly pivots at New Year

Indicator group 5 (Cody 2026-11-22). First checked against the suite: PIVOTS works out the previous
period's high, low and close but draws only the pivots made from them; nothing drew the session's
high and low or an opening range. Both new ones are in `SessionLevelProviders.cs`, registered in the
desktop app, the web app and the lab, and named in `NavigationFeedbackManager.LevelName`, so arrowing
near one says "Near resistance at ..., previous day high".

- **`PREV_PERIOD_LEVELS`**: PDH/PDL/PDC (on), PWH/PWL/PWC and PMH/PML/PMC (off), held flat through the
  next period. UTC days, ISO weeks, calendar months, the same boundaries as PIVOTS (it calls PIVOTS'
  `PeriodChanged`), and its PP equals (PDH + PDL + PDC) / 3 on every bar, which a test pins. Marks the
  first close above PDH and below PDL each day.
- **`SESSION_RANGE`**: the session's running high and low, and the opening range (30 minutes by
  default, 1 to 600), drawn from the first bar at or after its end. Session "UTC day" (default) or
  "New York" 9:30 to 16:00 Eastern, DST from `ExchangeTime`; bars outside New York's hours have none.
  A bar that opens inside the range belongs to it, so on hourly bars the 30-minute range is the first
  bar. Marks the first close above and below the range each session.
- **A period or session that began on the chart's first bar draws nothing**: it may have started
  before it, and a "previous day high" from half a day would be a wrong price spoken as a level. A
  session first seen after its range ended has a high and low but no opening range.
- **Fixed: weekly pivots restarted mid-week at New Year.** The week key was
  `Calendar.GetWeekOfYear(FirstFourDayWeek, Monday)` with the calendar year, which is not ISO 8601:
  Tue 31 Dec 2024 was week 53 of 2024 and Wed 1 Jan 2025 week 1 of 2025, so Wednesday to Sunday of
  that week took their pivots from its own Monday and Tuesday. Now `ISOWeek`. The new test
  `WeeklyPivotsHoldForTheWholeIsoWeekAcrossNewYear` failed before the fix (118 expected, 132.67).

Tests: `SessionLevelsTests` (17) against the bars worked out longhand, seven more in `NearLevelTests`,
the pivot test, and the provider-wide contracts. The month lines are listed as blind spots of the
causality guard: its 1400 hourly bars from 1 Jan 2020 never complete a month. Sabotages: 28 of 28 red (the period and week boundaries, partial periods, running vs held values,
the once-a-day marks, the range's edge and length, New York hours and DST, spoken names, the web
registration). A close *on* yesterday's low counting as below first passed; the fixture now closes on it.

**Caveats:** not heard. Day separators not built (see TODO). Not on the VPS (ships with the next
release). New York has no holiday calendar: on a market holiday there are no bars, so no session.

### 2026-11-23: five trend overlays (regression channel, Chande Kroll Stop, McGinley, Envelopes, MA ribbon)

Indicator group 4, second half (Cody 2026-11-22: "adding all of the ones you listed to the inventory
that are missing"). First checked against the suite: none was there. The bands are Bollinger, Keltner
and Donchian. MA_CLOUD is two averages and the cloud between them, not a ribbon of four. The stops are
Chandelier, Supertrend and parabolic SAR. All five live in `TrendOverlayProviders.cs` and are
registered in the desktop app, the web app and the lab.

- **`LINREG_CHANNEL`**: a least-squares line over 100 closes. Its end value is the centre line,
  which is the Least Squares Moving Average (`ta.linreg(close, n, 0)`), so the LSMA is not a sixth
  indicator. Bands are 2 sample standard deviations of the residuals. Slope and Pearson's R are hidden
  lines. Rolling: each bar holds the channel as it stood then, where TradingView redraws one channel
  over the last 100 bars.
- **`CHANDE_KROLL`**: TradingView's defaults (ATR 10, ×1, stop length 9), with ATR as `ta.atr`.
- **`MCGINLEY`**: `mg[1] + (close − mg[1]) / (n · (close/mg[1])⁴)`, seeded from the EMA. **The step is
  capped at 1** (the line goes at most to the close). Uncapped, a fall of about half in one bar makes
  the step exceed 1 and the line diverges to −∞. The prepend causality guard caught it on probe
  series 1. On ordinary bars the cap never applies.
- **`ENVELOPES`**: a 20-bar SMA ±10%, any of the six average types.
- **`MA_RIBBON`**: SMA 20/50/100/200. "Stacked" is by length, not slot. Marks fire on the first bar
  stacked up or down.

Tests: `TrendOverlaysTests` (23), each against the formula written out longhand, plus the
provider-wide contracts (causality, prefix, prepend, metadata, narration). Sabotages: 27 of 27 red (formula, seed, cap, marks, detail words, a one-bar look-ahead, the web registration). The true range ignoring gaps first passed: the probe series never gap, so a gapped series was added.

**Caveats:** not heard. Not checked against a TradingView chart, only against the formulas as
published. The ribbon shares one average type for all four lines (TradingView lets each have its
own). Not on the VPS (ships with the next release).

### 2026-11-23: a bar that closes keeps its final value; skipped bars are filled, not left empty

Cody 2026-11-23, on DBSI: "saw the timestamps changed but not the bull/bear values, switched to the
15 min tab, then back to 1 hour and the bar values were different/shifted so this issue was not
addressed completely."

**Two things.** First, his local server was built from a checkout at 673f4eef, 12 commits behind
main and before the live-indicator fix (6a3a3d73, ticks cancelling each other behind the order-book
fetch). "Timestamps move, values don't" is that bug, and that build still has it.

Second, a gap the live fix left. A tick only rewrites the last bar. When the first tick of a new bar
arrived, the bar that had just closed kept whatever its last processed tick gave it. The ticks that
finished it were never computed: ones folded into the same pass while the last one ran, and the
exchange's final candle. A full recompute (a tab switch) then gave that bar its real value, which
is the "different/shifted" Cody heard. `IndicatorOrchestrator.RecalculateLastAsync` now settles the
closed bar first: one more last-bar pass over the bars up to it, once per bar, so ticks stay cheap.
When more than one bar arrives at once (a slow feed, a sleeping laptop), the series is now recomputed.
The old code left the bars in between as NaN, a hole only a tab switch filled.

Tests: `RecalculateLastAsync_NewBar_SettlesTheBarThatJustClosedOnItsFinalCandle` (red before the fix:
the closed bar read 30, its last tick, not 35, its close). `SlowDataArrival_RecomputesInsteadOfLeavingAHole`
replaces the test that pinned the NaN hole (sabotaged: skipping the recompute turns it red). Two
tests that pinned the old closed-bar value with a constant stub now use a stub that answers per bar.

**Caveats:** not heard. Proven with a stub engine, not on a live DBSI chart. The indicators that
rewrite history on every tick (`RequiresFullRecalcOnTick`) were never affected. Not on the VPS
(ships with the next release).

### 2026-11-23: eight oscillators: Elder-Ray with Bull Bear Power, Fisher, Coppock, KST, vigor, SMI Ergodic, awesome, accelerator

Group 4 of the indicator library in TODO, first half (Cody 2026-11-22: "adding all of the ones you
listed to the inventory that are missing").

**Checked for duplicates first.** None of the eight existed (the suite's oscillators are RSI, MACD,
Stoch, StochRSI, CCI, Williams %R, CMO, ROC, momentum, PPO, TRIX, DPO, STC, the ultimate oscillator,
Connors RSI and our own). Two of the list are not added as their own indicators. **Bull Bear Power**
is `high + low − 2·EMA13`, which is Elder-Ray's bull power plus its bear power, so it is Elder-Ray's
third line. **Woodies CCI** is CCI 14 and CCI 6 with patterns read between them; the existing CCI added
twice draws the same lines, so it is not built.

Eight providers in `MomentumOscillatorProviders.cs` on a shared `OscillatorProviderBase` (compute every
component, a zero level, the signal-cross dot pair at 660 and 330 Hz). Registered on the desktop, the web
host and the lab. All are causal, and each is TradingView's built-in formula:
- **Elder-Ray and Bull Bear Power** (`ELDER_RAY`): high and low minus EMA 13, and their sum.
- **Fisher Transform** (`FISHER`): Pine's recursion with its ±0.999 pin, the trigger one bar back,
  levels at ±1.5 and 0. A flat window counts as the middle, where TradingView's division by zero
  leaves a gap and restarts the recursion.
- **Coppock Curve** (`COPPOCK`): WMA 10 of ROC 14 + ROC 11, with a mark where it turns up below zero.
- **Know Sure Thing** (`KST`): ROC 10/15/20/30 smoothed 10/10/10/15, weighted 1 to 4, SMA 9 signal.
- **Relative Vigor Index** (`RVGI`): sums over 10 of the 1-2-2-1 smoothed close − open and high − low,
  smoothed the same way as its signal.
- **SMI Ergodic** (`SMI_ERGODIC`): `ta.tsi` (20, 5, between −1 and 1), EMA 5 signal, and the gap as
  columns: TradingView's Indicator and Oscillator in one.
- **Awesome Oscillator** (`AWESOME_OSC`) and **Accelerator Oscillator** (`ACCELERATOR_OSC`):
  SMA 5 − SMA 34 of the midpoint, and that minus its SMA 5.

30 tests in `MomentumOscillatorsTests`; the suite is now 13057. Each formula is written out longhand
in the test, a bar at a time, on the three probe series (from Pine's definitions, not a second call into
the providers' helpers), with each one's first bar pinned. 31 sabotages, all red: Elder-Ray on an SMA, its sum as a difference, the side word, the high read
from the next bar (the prefix causality guard); Fisher clamped instead of pinned, on the close, its
trigger the same bar, the wrong decay, the stretched word; Coppock's ROCs subtracted, an SMA in place
of the WMA, a turn above zero marked, every rise marked; KST unweighted, an EMA signal, the fourth
leg's smoothing; vigor without the 1-2-2-1 smoothing, a flat smoothing, the detail's side; SMI singly
smoothed, the oscillator's sign, scaled by 100; the awesome oscillator on the close or on EMAs, the
accelerator on an EMA, rising and falling swapped, which average is on top; a cross marked a bar late,
the down cross mirrored wrong, the signal word; and the web registration. All red on the first run. No guard exemptions were needed.

**Caveats:** not heard by Cody. The awesome and accelerator columns are coloured by sign, not by
TradingView's "rose from the last column"; the speech says rising or falling. The SMI line assumes
`ta.tsi` is unscaled (between −1 and 1), which is how its built-in plots it. Eight more panes. The lab
has not graded any of them. Not on the VPS (ships with the next release).

### 2026-11-23: volume flow: cumulative volume delta, Klinger, price volume trend, relative volume at time

Group 3 of the indicator library in TODO (Cody 2026-11-22: "adding all of the ones you listed to the
inventory that are missing"; 11-23: "the rest of the indicators").

**Checked for duplicates first.** None of the five existed. The volume studies already there are
OBV, ADL, Chaikin Money Flow and its oscillator, EOM, Force Index, MFI and VWMA. **Net Volume was not
built**: the bars carry no buy/sell split, so per bar it is each bar's volume signed by its candle.
That is what the Volume pane has drawn, sounded and said since 2026-11-22. A true trade-side delta
from MEXC's deals stream would have no history before the chart opened. It is filed in TODO as a
question for Cody.

Four providers in `VolumeFlowProviders.cs`, registered on the desktop, the web host and the lab.
All are causal, and each has its own pane:
- **Cumulative Volume Delta** (`CVD`): candle-signed volume (a doji by its close against the last
  close), summed from each anchor period's start: Auto, Day, Week (Monday), Month, Year or None.
  Auto reads the shortest gap among the first 20 bars: under a day anchors to the day, under a week
  to the month, otherwise the year. A period the chart starts partway through is blank. TradingView's
  `1D`/`1W`/`12M` spellings are read too. Columns coloured by sign, with a zero level.
- **Klinger Oscillator** (`KLINGER`): TradingView's built-in (volume signed by the change in hlc3,
  EMA 34 − EMA 55, signal EMA 13), not Klinger's range-weighted original that Skender's `GetKvo`
  computes. A dot and a tone on each signal cross, and a zero level.
- **Price Volume Trend** (`PVT`): `ta.pvt`, a running total of volume times the percentage change.
  Its detail gives the change over 20 bars, because its level depends on where the chart starts.
- **Relative Volume at Time** (`RELVOL_AT_TIME`): volume against the average at the same time of day
  over the last 10 days that had a bar then. Cumulative (the day so far) or Regular (this bar). A day
  the chart starts partway through is left out. On daily and longer charts it compares with the 10
  bars before. Levels at 1 (silent) and 2 (a tone).

29 tests in `VolumeFlowIndicatorsTests` (49 cases with the theories); the suite is now 12987. Klinger is checked against its formula
written out longhand on three probe series, from its first bar (55) and its signal's (67). PVT joins
OBV in two places: `NotStableWhenHistoryIsPrepended` (a running total from the first bar) and
narration's `KnownSilent` (no threshold to cross). 31 sabotages, all red: the delta never resetting, a doji as zero or signed the wrong way, a partial
first day counted, the week starting Sunday, Auto anchoring a 4h chart to the month, the bar step
taken as a mean (two weekend gaps), TradingView's spellings unread, the wrong side ahead; Klinger on
hlc2, an unchanged price counted as down, bar 0 counted, an SMA signal, a cross on every bar, the down
cross mirrored wrong, the detail's side; PVT as OBV, over the close, the slope sign; relative volume
with one key for every time, today in its own average, too little history accepted, the cumulative sum
not reset, the mode ignored, a partial first day, a missing bar counted as zero, a daily bar in its own
average, the daily window, the detail's mode; the web registration, and PVT not exempted. Three were
green at first (the step as a mean, the unchanged price, the down mirror, which the first patch did not
break) and two new tests or a correct patch made them red. A case counting the partial first day
against the prepend guard was dropped: the guard compares from bar 700, so it cannot see the start.

**Caveats:** not heard by Cody. The delta is the chart's own bars signed by candle, not trades;
on a daily chart that is a whole day one way, and the manual says so. Four more panes. The lab has
not graded any of them. Not on the VPS (ships with the next release).

### 2026-11-23: smart money concepts on the chart, and the lab's verdict on them

Cody, 2026-11-22: "SMC: test and report on the value provided", and 11-23: "proceed with the smc
testing and the rest of the indicators in group 2". Group 2 of the six in TODO.

**Not duplicates, checked first.** Nothing drew fair value gaps, order blocks, equal levels or a
dealing range. Market Structure (`SWING_STRUCTURE`, break of structure and change of character)
stays as it is, and the lab's `SweepReclaimCommand` tested equal-high clusters, not single swings.

**The plan came first.** `docs/archive/SMC_PREREG.md` (92b43916) was committed before any outcome
was computed, the development-era verdicts (3535e67c) before the held-out era was read, and the lab
grades the providers' own output (`SmcMath`, visible to the lab through `InternalsVisibleTo
StrategyLab`), not a second copy.

Four providers in `SmartMoneyProviders.cs`, registered on the desktop, the web host and the lab. All
are causal and recalculate on every tick:
- **Fair Value Gaps** (`FAIR_VALUE_GAPS`): a three-candle gap of at least 0.1 ATR, the newest open
  one of each kind shaded until a close goes back through it, with a square and a tone at the bar
  that makes it.
- **Order Blocks** (`ORDER_BLOCKS`): the last opposite candle in the 10 bars before a close through
  the last swing; each swing breaks once.
- **Liquidity: Equal Highs and Lows, Sweeps** (`LIQUIDITY`): equal levels within 0.1 ATR with
  nothing through them in between, drawn until taken. A sweep is the first bar through a swing
  level that closes back inside, and a breakout is not marked.
- **Premium and Discount** (`PREMIUM_DISCOUNT`): the range from the last swing low to the last swing
  high, both halves shaded. A diamond marks the bar the close enters a half. That is also its
  narration route, since step-line levels do not narrate.

Each part speaks its prices and the distance from the close, and each detail says what happened on
that bar.

**The verdict** (`docs/archive/SMC_FINDINGS.md`, `StrategyLab smc`): **no information** in any of the
five concepts in crypto 4h, crypto daily or equities daily. 0 of 15 primaries pass Holm; the closest
was order blocks in crypto daily (p 0.016, Holm 0.078). Sweeps (both crypto classes) and premium
versus discount (crypto 4h) are significant the other way, and kept the sign in 2023 to 2025: price
carried on the way it poked. Ledger row 35 and an edge record (`smart-money-concepts`). Per the plan,
the indicators stay on the chart and **`SignalCatalog.NoInformation` withholds every part of them
from the strategy builder** with the reason.

20 tests in `SmartMoneyIndicatorsTests` (the suite is 12938, with the four in every per-indicator guard). 29 sabotages, all red: the gap floor, the gap edges, the
mark bar, the down mirror, the mitigation edge, never mitigating (each side), a swing breaking
twice, the oldest candle or the wrong colour for a block, a swing known at its own bar, no check
between equal highs, no tolerance, the lower of the two, the level ending a bar early or never,
every take a sweep, a level taken twice, the low mirror, premium and discount swapped, a range from
one swing, the structure dropped, a premium mark on every bar, the detail's opened line, the
distance sign, the range percent, the desktop registration, and the catalog offering them.

Two guard exemptions, each with the measured reason. Fair value gaps' top and bottom are in
`NotStableWhenHistoryIsPrepended`: a gap from bar 28 of probe series 0 cannot be measured on the
chart that starts 17 bars later (no ATR yet) and price never closes under it, so it is the newest
open gap up to bar 1,115. `LIQUIDITY.EqualLows` is in `NotExercisedByTheseSeries`: the probe
series make no equal lows; the mirror test pins them.

**Caveats:** not heard by Cody. One reading of how SMC is taught (5-bar swings, 0.1 ATR floors, the
10-bar block search); other scripts draw them differently, and no variant was tried. Overlapping
events make the p-values optimistic, which runs against a finding that was not made. Not on the VPS
(ships with the next release).

### 2026-11-23: the braille chart turns over with the price pane

Cody, asked whether the braille chart should turn over with `I`: "Yes, the braille chart should also
invert." `TactileCanvasCoordinator.BuildSeriesCanvas` now flips the rows of the price pane's half of
the display, and of an overlay drawn in the price pane (`ChartMath.IsInvertedFor`, the screen's own
test), when the tab is inverted; an indicator pane's half stays upright. Flipping the whole raster is
the screen's flip: the highest bar sits lowest and the wicks change ends. The candles-only fallback
(nothing else on the chart) flips too. `IsPriceInverted` joined the keys that redraw the pins, so `I`
sends a frame at once instead of on the next arrow.

4 tests in `DotpadTactileDriverTests` (the suite is 12898): the candles mirror pin for pin with the
highest bar reaching the bottom row; an overlay turns over and an RSI pane does not (with a check the
probe is not symmetric); the fallback turns over; pressing `I` sends a new frame equal to the turned
canvas (the fake driver now records frames and can report connected). 6 sabotages, all red: no flip,
flip every pane, overlays left upright, fallback left upright, `I` not a redraw key, a flip one row
off. **Caveats:** not felt on a Dot Pad (Cody has none here; the frame is checked, not the pins); the
picture sent to the AI analyst still stays upright; not on the VPS (ships with the next release).

### 2026-11-22: Supertrend, ZigZag, Williams Fractals and Pivot Points High/Low

Cody, 2026-11-22, on the indicator library: "work through these, adding all of the ones you listed
to the inventory that are missing", and "make sure anything you add isn't already in the terminal
indicator suite already". Group 1 of the six in TODO.

**Not duplicates, checked first.** Market Structure (`SWING_STRUCTURE`) filters swings by an ATR
multiple and makes highs and lows alternate; `PIVOTS` is floor-trader levels; Cipher A's pivots are
support/resistance zones; nothing computed Supertrend (the pane rules named `SUPERTREND` for a
provider that never existed). The manual's new section says how each differs.

- **Supertrend** (`SupertrendProvider`, `SUPERTREND`): TradingView's `ta.supertrend` (Wilder ATR
  seeded with the mean of the first `period` true ranges, bands around the bar midpoint ratcheted
  against the previous close, first direction down). Up line green, down line red, a triangle and a
  tone at each flip, a hidden Direction step. Causal. Checked against Skender's independent
  `GetSuperTrend` on three 1,200-bar probe series: line and side agree on every bar from 300 on,
  across at least four flips each (they seed differently before that).
- **Williams Fractals** (`WILLIAMS_FRACTALS`) and **Pivot Points High/Low** (`PIVOTS_HL`), sharing
  `PivotMath`: a fractal looks past an earlier equal high (Williams' flat-top rule) and is cancelled
  by an earlier higher one; a pivot is strict on both sides with separate left/right windows (10/10).
  Marks on the pivot bar are declared **Lookahead** (known `span`/`right` bars later); the hidden
  Last High/Low levels take the price only from the confirming bar and are **Causal**.
- **ZigZag** (`ZIGZAG`): percent reversal on highs and lows (5%). The line is interpolated between
  turns (the Line renderer breaks at NaN) and runs on to the newest extreme; it and the turn marks
  are Lookahead; the last-turn levels are Causal from the confirming bar. Speech names the leg
  ("ZigZag falling leg, 110.00 to 99.00, down 10.0%.") and the last one "still moving, not confirmed".
- Registered in the desktop, the web app and the lab. A new guard,
  `Every_core_indicator_is_registered_in_the_desktop_and_the_web_app`, fails for any public Core
  provider missing from either app (the lab leaves three data-feed providers out on purpose and is
  not checked).

**Tests.** `PriceActionIndicatorsTests`, 19 tests (the suite grows by 39: the provider-wide theories add a case per new indicator); the provider-wide contracts (causality on a
prefix and with bars prepended, metadata, hidden parts, render-nothing, buffer keys, marker
legibility, pane, narration causality) pick the four up and pass. **30 sabotages, all red**
(each ratchet, the flip rule, the first direction, Wilder smoothing, each gap term of the true range,
the turn mark, the flat-top and higher-high fractal rules, strictness, the confirm delay, swapped
pivot windows, every default, ZigZag's confirm bar, threshold, extreme-following, interpolation and
last leg, the "not confirmed" words, each app's registration, and both halves of the ZigZag detail below). Four first came back wrong and
were fixed before this: the gap term of the true range passed with its line broken (the probe
series hardly gap; a gap-up and gap-down fixture now sets the ATR entirely by the gap), as did the
fractal span default (the fixture gave the same answer at 1 and 2); the ZigZag extreme sabotage did
not build; and a ZigZag helper choosing the first leg's extreme was dead code (the confirming bar
is always that extreme) and was removed.

**CI caught one I had not run locally.** The first push (2879cb4e) failed
`NarrationCausalityTests` for ZigZag: its detail named the leg's end ("falling leg, 120.87 to
89.56"), which is decided by later bars. The detail now says only what the causal last-turn levels
knew at that bar: "ZigZag: falling since the confirmed high 110.00, down 8.2% to the close. The low
before it, 99.50." Arrowing along the line, which is declared hindsight, still names the leg.

**Caveats.** Not heard. Not in the demo allow-list, so the demo does not offer them. The marks use
dots, diamonds and triangles, which other indicators also use; they differ by colour, words and tone.
A ZigZag "outside" bar (a new high and a reversal-sized low in one bar) is taken as a new high,
not a turn (not checked against TradingView). Not on the VPS (release, VPS and website go together).

### 2026-11-22: invert the price pane with I, pitch and all

Cody, 2026-11-22: "New feature: invert chart, 'i'. if invert chart applies to only the main pane,
scope it to just that." Then, asked: "pitch flip too: yes" and "Drawing and alerts set to real
prices: yes".

**What it does.** Bare `I` (and the Go bar's `INVERT`, *invert chart*, *upside down*, *flip
chart*) turns the price pane upside down, per tab, and back. Indicator panes stay upright, as
TradingView's *Invert scale* is per price scale. It says *"Price pane inverted. Higher prices are
drawn lower and sound lower; prices and directions are read as they are."* or *"Price pane
upright."*, and the chart layout (Ctrl+Alt+Shift+Y) adds *"Inverted: <top price> at the bottom,
<bottom price> at the top; the pitch is turned over with it."*

**One switch, every mapping.** `ChartMath`'s price-to-height mappings (`MapY`, `MapYToPrice`,
`PriceToScreenY`, `MapYToPriceInPane`, `PriceToCanvasY`) and `NormalizedPosition` (what the pitch
reads) take `inverted`; `ChartMath.IsInvertedFor(state, pane)` answers it, true only for the price
pane. The renderer passes it to every renderer through `RenderContext.IsInverted` (49 `MapY`
calls), the axis, its labels and the crosshair badge; the hover readout, the hit tester, "context
here" and the drawing tools read the pointer through it; `NavigationSonifier` (arrowing and the
heatmap) and `AudioSequencer` (playback) pitch through it. Upside down a candle's upper wick takes
the lower wick's tone (880 and 220 Hz trade places). The body's up and down tones do not change:
they follow the candle's colour, and the colour is the market's.

**What does not turn over.** Words, prices, "up"/"down", candle colours and patterns. A mark
"above the bar" still sits above the candle on screen (`RenderContext.HeadPrice`/`FootPrice` give
the bar's screen-top and screen-bottom price). Drawings and alerts store real prices, so a line
placed by mouse on the inverted pane holds the price clicked. Saved with each tab
(`TabConfiguration.IsPriceInverted`, restored by `WorkspaceInitializer`); a file without it loads
upright.

**Left out, on purpose.** Chart templates do not carry it (a way of looking at one tab, not a
layout). The braille/tactile chart and the picture sent to the AI analyst stay upright: both are
read as the market. The status line does not name it (it does not name log scale either).

**Tests.** `InvertedPriceChartTests` (34): the key and Alt+I left alone, the Go bar words, the
sentence both ways, the reducer, per-tab switching, the workspace file (the active tab and a
background tab, each inverted while the other is not, since they are saved by different lines), restore, the mirror and its
four inverse mappings, the price-pane-only scope, the pitch and the wick swap in the strategy,
arrowing and playback (price pane inverted, an indicator pane not), the hit tester finding a line
where it is drawn, the axis labels and badge, a mark above an inverted candle, and the layout
sentence, and a line placed by mouse near the top of the inverted pane storing the low price drawn
there. Each was made to fail by breaking the line it guards: 24 sabotages, all red. Two first
passed with their line broken (the Go bar test matched on the words alone, and the save test
inverted only the active tab); both were rewritten until they failed. F1 Help has an `I` row, and
`Phase5KeyboardScopeTests` counts it as a chart command.

**Not heard yet.** Cody has not tried it; it is in TODO "To hear". It ships with the next release,
with the VPS and the website.

### 2026-11-22: indicators update live on a busy market; volume bars say the direction they are drawn

Cody, 2026-11-22: "when indicators like cipher b are on the chart, do these indicators update in
realtime? I don't think they do ... nothing seems to move except the timestamp ... If I switch
workspaces then switch back I see the updated values". And: "if the volume bars switch when HA is
on, then that is what i should hear, colors, value, direction ... What is seen should be what is
heard".

**Why the indicators froze.** `DataOrchestrationService` cancelled the recalculation in flight on
every trigger, and each recalculation first awaits the order book, a network round trip (MEXC's
took about 300 ms from here, timed 2026-11-22). A market ticking faster than that cancelled every
tick before it reached the indicators; only a forced full recalculation (a tab switch) brought them
up to date, and the candle (not computed there) kept moving. A test with a 300 ms book and a tick
every 100 ms for two seconds counted **0** indicator updates. The engine itself was not at fault:
one Cipher B tick through `IndicatorEngine.CalculateIncrementalAsync` moved every value.

**Fixed.** One recalculation runs at a time; a trigger that arrives meanwhile asks for one more
pass on the newest bars when it finishes (`RunUntilCurrentAsync`). Only a change that makes the
work in flight wrong (another chart, Heikin-Ashi, an added indicator, a scrollback prepend, a new
built-chart shape) still cancels it. The "full recalculation owed" flag became a pair of counters
(`_fullAsked`, `_fullDone`), so a full request that lands just as a full pass finishes is not wiped
out. Tests: `Ticks_faster_than_the_order_book_still_update_the_indicators` (red with ticks
cancelling again, red without the extra pass), and the two cancellation tests rewritten for the
new rule (a tick waits for a full pass and then runs; a newer change cancels it and is a full pass
itself, red when changes stop cancelling). **Not guarded:** the cancelled-full-does-not-pay-the-debt
check; every cancel now comes from a change that asks for a full pass itself, so removing it
changes nothing a test can see. It stays as a backstop. The order book is still fetched on every
pass (at most one at a time now); fetching it only when a heatmap is on is filed.

**Volume direction.** 43022e3d made the volume TONE follow the market's candle in the panes below
the price pane (they are painted from it); the spoken "up"/"down" still came from the Heikin-Ashi
candle. `ChartMath.IsDrawnOverTheCandles(pane)` is now the one rule for the renderer's choice, the
tone (`NavigationSonifier`) and the words (`SpeechFormatter`, both the single-component and the
summary branch). The end-to-end test now also asserts "10, down" (red with the old rule).
Cody asked "if the volume bars switch when HA is on": they do not, on our chart or on TradingView,
which also colours volume by the real candle; filed as a question for him.

**A browser test race.** CI on 6a3a3d73 failed once in `Turning_speech_off_still_says_so`: it
returned on the first utterance, and F2's blank interrupt landed before "Chart speech off". A rerun
was green. The test now waits for the words themselves (red when the announcement is renamed, green
restored).

### 2026-11-22: an alert fires on the chart it was set on, and nowhere else; volume bars sound the colour they are drawn

Cody, 2026-11-22: he set "price touches 61,450" on his BTCUSDT chart and "it kept firing over and over
when the price hadn't even been near that price ... they don't need to fire on all workspaces, just
the one it was set on". And: "2 recent bars on the 4 hour btc chart sound positive but are reported as
red".

**Why the alert fired.** His saved session had six BTCUSDT tabs (1d, 4h, 1h, 15m, 1w, 1M), all
Heikin-Ashi, with background tabs watched every ten seconds. An alert records the symbol, provider
and timeframe of the chart it was set on, but only the symbol was ever checked (the timeframe was
marked "informational"). So every BTCUSDT tab tested the alert against its own newest candle. The
day, week and month candles all spanned 61,450, so they "touched". Each tab's candle has a different
date, and the "already fired on this bar" memory is kept per alert, so each tab reset it for the next
and the alert fired again on every poll.

What changed (`AlertScope`, one rule for every place that evaluates alerts):

- **An alert belongs to the chart it was set on**: same symbol, same timeframe, same provider. The
  focused chart (`AlertOrchestrator`) and each background tab (`BackgroundWorkspaceMonitor`) only
  evaluate the alerts that match them. A part an alert does not record still matches any chart, so
  alerts saved before this (no timeframe) and "current chart" alerts (no symbol) behave as before.
  Timeframes compare by length, case-sensitively: "1M" (a month) is not "1m" (a minute), and "60m"
  is "1h".
- **A price "touches" alert reads the market's own high and low** on a Heikin-Ashi chart. A
  Heikin-Ashi candle's wick can reach prices the market never traded (its open lags behind), so a
  touch was possible with the price nowhere near. "Crosses" alerts keep reading the Heikin-Ashi
  close, as Cody asked on 2026-10-22, and Renko-style charts already read the real bars.
- **Switching tabs is not a crossing.** The focused chart compared the last values of the chart you
  left with the first values of the one you switched to, so an "RSI crosses above 70" alert could
  fire just because the 1-day RSI was 50 and the 1-hour RSI was 80. The comparison now starts afresh
  on every switch of symbol, timeframe, provider or chart type.
- **The browser-closed watchers still cover what the open browser does not.** With the 1-day tab on
  screen, "BTCUSDT is on screen" used to mean every BTCUSDT alert was the browser's; now that the
  1-day tab no longer evaluates a 4-hour alert, the headless watchers (`LocalBackgroundMonitor`
  locally, `HostedAlertMonitor` on the server) take the 4-hour one. An open browser claims each
  chart it shows by symbol, timeframe and provider (`WebHostBrowserCircuitHandler`).

**Why the volume bars disagreed.** On a Heikin-Ashi chart the arrow-key tone used the Heikin-Ashi
candle for every series except price, but the volume pane is painted from the market's real candles,
and the colour word ("red bar") is said from the real candle too. When the Heikin-Ashi candle was up
and the real one down, the tone said up and the paint and words said red. The tone now uses the same
candle the renderer paints that pane with: Heikin-Ashi only for series drawn over the candles in the
price pane, the real candle for every pane below. Playback already used the real bars.

Tests: `AlertScopeTests` (10, including Cody's case: one shared evaluator and a 1d and a 4h monitor,
the 61,450 alert fires zero times and a 61,000 alert that the 4h candle reaches fires exactly once
over four polls; the Heikin-Ashi touch with its precondition checked; the tab switch; the coverage
claims) and two in `PriceLineTransformAudioTests` (a volume bar under a down candle and an up
Heikin-Ashi candle sounds the bearish tone and is said "red bar"). Each was proven red by undoing its
fix. The fake browser in `HeadlessSessionTests` and `HeadlessAlertTests` now claims what a real one
does. The alert, monitor, coverage, headless, sound and navigation tests pass locally (1,060 and
1,496).

Caveats: **not heard by Cody.** An alert's **market** is not part of the match (the strings differ
between places). Two tabs with exactly the same symbol, timeframe and provider still share one
monitor, as before. An alert saved before 2026-11-22 without a timeframe still fires on every chart of
its symbol; set it again on the chart you mean to scope it.

### 2026-11-22: shared charts, the second round of questions (design only)

`docs/SHARED_CHARTS_DESIGN.md` gains Cody's second round, answered with recommendations for him to
confirm: a share holds one tab by default or several picked tabs, never the whole session; it is on
or stopped with the same link, plus "New link"; **chart notes** are saved with the tab (useful before
anything is shared, and in the app with no account) and go live with a share, spoken to viewers,
beside the chart and on the website page; the app may sign in to a website account (optional, for
sharing first and copying charts later, never for API keys); viewing a share needs no account; the
app opens a share from a pasted link through a small public API and loads the prices from its own
feeds. An **Account** tab in Settings that explains itself is suggested before any of it is built.

### 2026-11-22: a design for shared charts (nothing built)

`docs/SHARED_CHARTS_DESIGN.md`, written for later from Cody's answers: shared charts are live (the
owner's edits reach viewers within about a second and are spoken), anyone can share, viewers can
never change a shared chart (refused in `WorkspaceStore.Dispatch`, not only hidden), and links are the
only way in. It records what exists to build on (tabs save drawings, `AppUser.DisplayName`, the
anonymous `account/status` route), the open choice for signed-out viewers (the demo runs in another
process), the Twelve Data terms check before stock charts can be shared, the abuse basics, and four
smaller questions for Cody. Listed in TODO under "Asked for, not built yet".

## [2.15.0] — 2026-11-22

Everything since 2.14.1, newest first. **On the VPS:** all of it (the tagged commit, deployed after
the tag, Cody 2026-11-22: "update, cut the release and bring the website up to date"). **The
website** carries 2.15.0's downloads and docs. Cody has heard the settings, the Donate tab, the 9-13's
reading and Cipher B's "9 components" (2026-11-22); the rest is under "To hear" in TODO. **Nothing
here has been tried with money.**

### 2026-11-22: the hover date no longer sits beside half a date; Cipher A's symbols over the top candles are drawn whole; one Donate row for the EVM chains

From Cody's BTCUSDT 1d screenshot of the hosted terminal (Cipher A, Volume, Cipher B) and his notes
on the Donate tab. He passed on a Website button in the signed-in terminal.

- **The date under the mouse pointer covered half of a tick label** ("Oc" showing beside "Oct 6,
  2026"). The tick labels are drawn on the chart image; the hover date is page text over it, so it
  could not make the axis leave a label out the way the keyboard cursor's date does on the image.
  The renderer now publishes where it drew each time-axis label (`IPaneLayoutService.TimeAxisLabels`,
  fractions of the plot width, published after the axis is drawn), and `ChartArea` covers, in the axis
  strip's own colour (`--chart-fade-top`), every label within 4 px of the hover date
  (`ChartArea.HoverDateCovers`). Tests: `The_hover_date_covers_the_tick_labels_it_would_cut_and_no_others`
  (red with the covers removed) and `Each_published_span_is_a_label_drawn_on_the_axis` (ink across
  each published span and none just past its ends; red when nothing is published). **Caveat:** the
  hover date's width is an estimate (7.5 px a character plus padding, on the generous side), since
  its real width is the browser's; a label just beyond the estimate could still touch it. Not seen
  by Cody.
- **Cipher A's symbols over the highest candles were cut off under the legend.** The symbols stack
  above the candle (since 2026-11-17), and over a candle at the top of the range the stack rose past
  the top of the plot, which is clipped just under the status lines, so the top of it was lost there.
  The price pane now keeps room between its status lines and its values for what the marks on screen
  need (`ChartRenderer.MarkHeadroom`, measured with the marks' own placement through
  `StandardRenderers.AboveBarOverhang`, stacking included, plus 2 px), none when no mark reaches the
  top, never more than a quarter of the plot. The room is part of the published status band, so the
  pointer, the hit tester and the drawing tools map values where they are drawn; drawing is still
  clipped at the band. It applies to every indicator with above-the-candle marks (DBSI's shapes too).
  Tests: `A_stack_of_marks_over_the_highest_candle_is_drawn_whole_below_the_legend` (three symbols on
  every candle with the highs at the top: as many pixels of their colours as with room over the
  candles, none in the legend's rows; 0 pixels against 12,245 with the room removed) and
  `The_room_is_kept_only_when_a_mark_reaches_the_top`. One existing test,
  `When_the_slot_is_too_narrow_no_label_is_drawn_and_zooming_in_brings_them_back`, compared a chart
  with DBSI's shapes against one without, assuming both plots start at one height; both now use a
  range with room over the candles. **Caveats:** a stack taller than a quarter of the plot is still
  cut at the band (all six Cipher A symbols on one candle on a short pane); the plot's top moves down
  by the room while such a mark is on screen, so the chart shifts a little when one scrolls in or out.
  Below-the-candle marks at the bottom of the range were not changed. Not seen by Cody.
- **One Donate row for the EVM chains.** BNB Smart Chain had its own row with the same address as
  Ethereum, Arbitrum and Base; it is one row now, "Ethereum, Arbitrum, Base or BNB Smart Chain"
  (Settings, Donate; `SettingsModalTests` updated).

### 2026-11-22: the website rewritten for the public — one Chart link, a "What is tested" page, downloads first; live 14:14 UTC

Cody asked for every suggestion from the site critique except hiding the leaderboard, one "Chart"
link instead of "Chart" plus "Open terminal", no em dashes, everything consistent, accurate and
readable by anyone, and the detail kept in the manual (the docs-content pages are unchanged).

- **One Chart link.** Signed out it opens the demo at /chart; signed in, the nav's href becomes
  /terminal/, and /chart itself asks the terminal's /terminal/account/status (localhost, 1.5 s timeout)
  and answers 302 to /terminal/ (`Cache-Control: private, no-store`, `Vary: Cookie`). Top nav: Home,
  Features, Chart, Download, Docs, FAQ, then Create account and Sign in (now /terminal/account/login)
  when signed out, My account and Sign out when signed in. Quick Start left the nav (it is under Docs
  and in the footer). No site link opens the terminal in a new tab any more.
- **New /status page, "What is tested, and what is not"**: each version (website and Linux in daily
  use; Windows app built and installed on CI with no screen-reader session on record; Mac never
  started; phones not ready), the unconfirmed features (live trading in beta with no order through any
  venue, withdrawals off, Dot Pad never on a device, Windows toast, no scripts in the Mac app) and the
  known limits. Home, Features, Download, Platforms, FAQ and llms.txt link it. **Update it at every
  release.**
- **Home**: short hero ("free, open source"), six feature blocks, a free-account section framed as
  learning with play money, the leaderboard kept and framed for early days, five questions, the two
  "why" sections merged (the voc-rehab paragraph now says "a learning tool, not a promise of income"),
  one blog post. Screenshots got short alts plus a "Describe this screenshot" expander.
- **Features**: eight short sections, each linked to its manual chapter, and a table of what the
  chart, the free account and the download each include. **Download**: the tables come first, "WebHost"
  is called "the browser version", the launcher names are 2.14.1's, the release notes moved to What's
  New and the limitations to /status. **Platforms**: a plain table (platform, what to use, screen
  readers, tested) replacing the rendered PLATFORMS.md, which is linked on GitHub for developers.
- **Smaller fixes**: Docs and Support said help was Alt+H (it is F1; Alt+H is the heatmap); Docs'
  "Training, coming soon" removed; Developers no longer says you can drop a compiled plug-in into the
  app (the trust manifest refuses it; the page now says pull request, or the .atpkg path); Privacy
  dropped the mobile key stores, describes Linux's encrypted store and discloses the self-hosted,
  cookieless GoatCounter; Privacy and Terms had a "last updated" that was always today's date; 404
  linked the retired waitlist; footer reads "Code under GPL-3.0 · Site © 2026 Cody Hurst" and says
  Contact and Donate instead of Support twice; titles and descriptions lost their em dashes;
  `twitter:card` is `summary_large_image`; structured data no longer claims Linux arm64 and labels live
  trading beta and the Dot Pad experimental; FAQ answers rewritten (no iOS VoiceOver or TalkBack
  claims, no "options and futures through the major brokers", no "for individuals") with two new
  questions (real money, the leaderboard), its categories in a sensible order; the site tagline no
  longer says "The only fully accessible trading terminal".
- **Caveats:** the signed-in /chart redirect was checked only signed out and with a cookie that is
  not a session (both 200); it has not been tried with a real session. The site's files are not in
  this repo: backups are `~/backups/trade-site-20261122-1414.tgz` (files),
  `~/backups/trade-site-db-20261122-1414.json` (nav, FAQ, settings) and `*.bak-20261122-site` beside
  each changed file on the VPS. Nothing was heard through a screen reader.

### 2026-11-22: Cody's seven notes on the manual — headlines from Finnhub only; the manual corrected on Cipher B, arrowing, platforms and the Strategy Lab — in 2.15.0; Cipher B's count heard

- **Headlines come from Finnhub only.** Alpaca's news wire (an optional second source, off by
  default) is taken out of the code, the settings and the manual. Cody: "news headlines should only
  come from finhub as it is the better source". On a free account Alpaca's stories were fiscal.ai's,
  in batches up to half an hour late, and carried no coins; Finnhub's free key covers the same
  stocks plus coins. The parts both used stay: the importance words, the once-a-minute gate, the
  wording, which charts and holdings count (now `FinnhubNewsLiveNotices.TouchedTargets`), and the
  dossier's dedupe of the same story from two publishers. Files renamed: `AlpacaNews.cs` →
  `NewsStories.cs`, `AlpacaNewsSource.cs` → `NewsSource.cs`, `AlpacaNewsTests.cs` →
  `NewsStoryTests.cs`; `AlpacaNewsLiveNotices` and the Alpaca socket, parser and REST source are
  deleted. **Caveats:** Finnhub is asked about once a minute, not pushed, and how long Finnhub takes
  to list a story after it is published is still unmeasured, so a story can now arrive later than
  Alpaca's socket would have pushed it on a paid Alpaca plan. A saved
  `narration.headlinesAlpaca` stays in settings.json and is never read. The Alpaca trading venue and
  its price data are untouched (same API Keys slot). The manual's Alpaca table and rules moved into
  the Finnhub section. Tests: 26 fewer (the parser, socket and REST tests went with their code).
  Guards proven red: the dossier's two-publisher dedupe, the touched-target order, the HTML-entity
  clean-up, the hosted container's single gate, and the desktop container text.
- **Cipher B says "9 components"** (Cody: "cipher b count, 9"). Moving onto any series now counts
  every component Up and Down stop on, muted ones included; before, it left the muted out, so Cipher
  B said 7 while Up and Down stopped on 9. The code's own comment already said "count ALL". The
  manual's three Cipher B counts say nine (two still said eighteen after 011af0e7). **Caveats:** this
  changes the count for every indicator with a muted component, not only Cipher B; a hidden
  component was already counted. Test: `The_series_switch_counts_muted_components_too`, red with the
  old muted-skipping count.
- **The mobile apps are "not ready yet"** in the manual, the Quick Start and the docs README (Cody:
  "make it clear in the manual and the site"). The docs README's platform table showed Android and
  iOS with green ticks for chart, audio, speech and trading; it now says never built, no download,
  and marks the Mac app unsigned and never run. "Desktop & mobile" headings and "the Mac and mobile
  apps" lines no longer imply a mobile app exists. **On the website (2026-11-22 12:42 UTC):** the
  download page ("will use this app too, once mobile builds ship"), the features page ("VoiceOver on
  Mac and iOS, TalkBack on Android"), the donate page ("on the way") and llms.txt now say the apps
  are not ready yet; the Manual, Quick Start, Shortcuts, What's New and Platforms pages carry these
  docs; llms-full.txt was regenerated from them (it still says 2.14.1, as the pages do, ahead of the
  download). Backup ~/backups/trade-site-20261122-1242 on the VPS.
- **The manual** (011af0e7): Cipher B speaks **seven** components, not eighteen (PageDown says
  seven; Up and Down also stop on the muted RSI and Stochastic; the Sell dot starts left out). Left
  and Right read the whole series after PageUp or PageDown and only one component after Up, Down,
  Home, End, Backslash or a jump, which the "Moving through time" section now says. The indicator
  primer describes Cipher B without Market Cipher. There is **no Android or iOS app** (never built,
  known defects in the Android keyboard bridge and audio loop); the Mac app is unsigned and has never
  been run on a real Mac; phones use the web version (PLATFORMS.md and QUICKSTART say so). The
  Strategy Lab is in the repository only, not in any download, and the terminal does not need it.
  **Caveats:** the "seven" was corrected to nine the same day (below). No code changed for the arrowing: Home, End and Backslash still
  switch to one-component reading.
- **Settings' key table said Ctrl+Shift+D** for the detailed point summary; it is Alt+Shift+D on
  every head, Windows included. The Ctrl+Shift-to-Alt+Shift remap in the web host does not depend on
  the operating system; only Ctrl+Shift+Space (and Ctrl+Shift+Tab on the desktop) stay Ctrl+Shift.

### 2026-11-22: Cody's three questions — a switch for near-level speech; the 9-13's published recycle; the last three workspace audit items — CI green, on the VPS, not heard

- **Announce nearby levels while navigating** (Settings, Speech tab; on by default). Off, arrowing
  the price says no "Near resistance at …" for any level: pivots, Cipher SR's zones, a profile's
  levels, your lines and your alert prices together. Cody: "want the option to enable or disable
  that functionality". The manual's line saying the level comes "after the prices" was wrong (it
  comes first) and is corrected. **Caveats:** there is no per-kind switch; muting one indicator
  still silences only its own levels. Tests: `NearLevelTests` (default on through the real settings;
  off silences four kinds at once while the bar is still read), red with the gate removed or the
  default flipped. The checkbox's load and save are not tested.
- **The 9-13 recycles by the published rule.** A new setup the same way as a running countdown is
  compared with the setup that countdown counts from, each measured highest true high to lowest true
  low (the running one with the bars its run went on past 9). It restarts the countdown only when at
  least as large and under 1.618 times as large; smaller, or 1.618 times or more, and the old
  countdown carries on. Alt+Shift+D on the new 9 says which, and the ratio ("Buy countdown kept,
  this setup is smaller than the one it counts from."). **Caveats:** the rule as Perl's *DeMark
  Indicators* gives it, read through Oxford Strategies' write-up; Symbolik's help (unread, 403) is
  reported to use 100 to 200%, and some platforms add an 18- or 22-bar cancel and a
  setup-within-a-setup rule, which are not here. What happens at 1.618 or more is not stated in that
  source; carrying on is our reading. **Still not compared against TradingView**: no TradingView here,
  and the open-source scripts found did not load. Tests: five new in `Sequential913Tests` (in band,
  smaller, 1.618 or more, the run past 9, true highs and lows), red under the simple recycle, either
  bound removed, never restarting, no extension, plain highs or plain lows.
- **Portfolio values stocks and currencies** (audit, archive 12311). The price lookup asked the
  Crypto market for every holding, so a share or currency balance read "no AAPL/USD market". It now
  asks the venue which markets it trades and tries crypto first (as before; the stock "BTC" is a
  fund, not bitcoin), then a stock by its ticker when the quote is dollars, then a currency pair
  (EUR/USD, EURUSD, EUR_USD). A venue whose markets are unknown is asked crypto only, as before.
  **Caveats:** not tried against a real broker account; a stock quoted in anything but dollars is
  still unpriced. Tests: four in `PortfolioValuationTests`, red with the market hardcoded again, the
  stock step removed or the unknown-venue fallback removed.
- **Heatmap history on every timeframe** (audit, archive 13159). Each bar now takes the last
  order-book snapshot inside its own time (up to the next bar's start), so an hour or a day chart
  shows its history; before, only a one-minute chart did. A bar with no snapshot of its own stays
  empty rather than borrowing an older one. **Caveats:** history is only what the app recorded while
  running, so the heatmap on a day chart shows the days it was open. Tests:
  `OrderBookHistoryTimeframeTests` (hour, day, a gap, one minute), red with the one-minute bucket put
  back or with borrowing allowed.
- **A level source that throws is said, not swallowed** (audit, archive 12682). `LevelService` used
  to skip a failing level provider silently, so a strategy whose stop or target came from it just
  never traded. The failure is now logged once (source, error) and, when it cost a setup, the
  strategy says so once: *"Strategy 'X': setup skipped, no stop: the Cipher SR levels (…) failed."*
  **Caveats:** the log line is not tested; if a target fails for another reason after a level source
  failed on the stop's query, the level source can be blamed. Tests: `LevelFailureSpokenTests` (5),
  each red with its part removed.

### 2026-11-21: Cody's notes — the 9-13 sequential; near support and resistance on every level; candle patterns follow the chart; settings say less; markers are markers; a Donate tab; the heatmap is an indicator — CI green, on the VPS, not heard

- **The 9-13 sequential** (Add Indicator, Reversal; `Sequential913Provider`). A buy setup counts
  nine closes in a row each below the close four bars before, starting only after a price flip
  (the bar before closed above its own four-bars-back close); a sell setup is the mirror. A 9 is
  **perfected** when bar 8 or 9 reaches the lows (highs) of bars 6 and 7. The **countdown** starts
  on the 9 and counts, not necessarily in a row, each close at or below the low two bars before
  (sell: at or above the high); **13** also needs its low at or below countdown bar 8's close, and a
  bar that fails only that is **deferred**. A countdown is **cancelled** by a completed setup the
  other way or by a close beyond its own setup's extreme (drawn as the dashed **Setup Resistance**
  and **Setup Support** lines), and a new setup the same way **recycles** it (starts again from 1).
  Every count is a marker with its number printed beside it; arrowing says "Buy setup 7." and
  ticks. The 9 and the 13 are components of their own (a triangle with a crystal bell, a diamond
  with a dual-tone bell), so they sound unlike the counts and Ctrl+Left/Right jumps between them.
  Focused on a 9 it says "Buy setup 9, perfected." (or "not perfected"); Alt+Shift+D says the
  count, a deferral or a cancellation and why. Not called by the trademarked name.
  **Caveats:** written from the published descriptions only; **not checked against a TradingView
  script** (none was run side by side). The recycle is the simple one: the published method also
  compares the two setups' sizes, and this does not (superseded 2026-11-22: the size comparison,
  above). Narration as a bar closes says "Buy setup 9."
  without "perfected" (the marker's spoken template has no word for it); focus or Alt+Shift+D says
  it. Tests: 14 in `Sequential913Tests`, from hand-built bar sequences for each rule; removing the
  flip, perfection, deferral, either cancellation, the recycle or the label fill each turns one red.
- **A marker's spoken template takes `{label}`**: the number or text printed beside the marker (its
  `_label` companion), in every route that speaks a marker (focus, other markers on the bar,
  narration, playback). Documented in Properties and `PLUGIN_AUTHORING.md`.
- **"Announce other markers on the bar" no longer says two full stops** ("Swing high 100.." became
  "Swing high 100."): each template's own stop is taken off before the join adds one.
- **Near support and resistance covers every level** (Cody chose option A). Arrowing the candles
  said "Near resistance at X" for Cipher SR's two zone lines only. Now also pivots (PP, R1 to R3, S1
  to S3, Camarilla), Cipher A's pivot high and low, a volume profile's point of control and value
  area edges, your horizontal lines, and the prices that active alerts on this symbol watch
  ("crosses" or "touches" a price). Each names itself after the price: "Near resistance at
  95,200.00, pivot R1." Cipher SR's sentence is unchanged; the nearest level each side wins; hidden
  or muted lines are skipped. **Caveat:** "alert lines" means fixed-price alerts; an alert on an
  indicator's value is not a price and is not counted. 13 tests in `NearLevelTests`.
- **Candle patterns follow what is drawn.** On a line, area, OHLC bars, baseline, high-low or HLC
  area chart no candle is drawn, and the bar close and the forming commentary no longer name one
  ("Close 198.50, Bullish engulfing", "Long-legged doji forming"); chart patterns are still said.
  Brick charts (Renko and the rest) were already quiet. **Correction:** I first told Cody
  "Narrate candle patterns as they form" had no brick check; it had one. Asking (Alt+Shift+D, the
  Go bar) still names a candle pattern on any chart.
- **Settings say less** (Cody's cuts on the Speech tab, then every tab: a sentence where it adds
  context, none where the name says it). Renamed, keys kept: **Announce other markers on the bar
  while navigating**, **Tick other markers on the bar while navigating**, **Describe how markers
  and lines are drawn**, **Narrate chart patterns as they form**, **Draw chart patterns**. Two of
  them are over the 42-character label guard and are allow-listed there.
- **A Donate tab** in Settings (out of the License tab): Cash App, PayPal and the coin addresses
  from codyhurst.com, each in a read-only field with a Copy button that says what it copied ("via
  Tangem" dropped, as Cody asked).
- **"Marker" for the shape, "signal" for its meaning.** The shape drawn on a bar (a dot, a
  triangle, a diamond) is a marker everywhere it is named: the type label, "N markers in view",
  "No more X markers in this direction", Properties, Help, the settings. "Signal" stays for what a
  marker means (a buy signal), MACD's Signal line and narration.
- **The heatmap is an indicator.** The toolbar's Heatmap button and Alt+H are gone; the liquidity
  heatmap is added from Add Indicator (Order Flow) or the Go bar's `HEAT`, whose description now
  says liquidity, not volume. Alt+H is free.
- **The manual is a manual, not a change log** (Cody: "the manual isn't a change log"). Every
  dated or version note ("until 2.x", "since …", "no longer", "Cody has not heard") taken out of
  `USER_MANUAL.md` and `SHORTCUTS.md`; the liquidity heatmap, near-level speech, candle patterns
  on drawn bricks, the 9-13 and the Speech tab's template words documented; eight glossary entries
  added for newcomers (brick, candle pattern, chart pattern, marker, order book, swing high/low,
  volume, watchlist) and the glossary sorted. Setting names checked against the Settings dialog.
  **Caveat:** the sections touched were checked against the code; the middle chapters (Trading,
  Automation, Monitoring) were cleaned of history but not tightened line by line. No appendix: the
  glossary is the appendix, the Settings chapter the settings reference.

### 2026-11-21: the audit tail — nine defects fixed, each with a test that fails on the old code — CI green, on the VPS, not heard

Checked against the code from `TODO.md`'s audit sections (indicators, accessibility, workspace);
each fix sabotage-proven (the old code put back turns its test red).

- **Pulse's Alt+Shift+D said "Fast NaN, Anchor NaN, MFI NaN, ADX NaN"** while warming up. Ready
  readings are said, the others left out, "Pulse: warming up." when none is ready.
- **Vol Regime's detail used a fixed 1.25 / 0.75** while its state uses your thresholds, so it
  could say "neutral" on a bar the chart called expansion. It uses yours.
- **Regime's state was 0 (flat) during its 199-bar warm-up**; it is no reading (NaN), so a
  strategy gating on "not bearish" no longer passes through the warm-up.
- **Shift+F12 (or P) with no series focused said nothing.** It says "No series focused."
- **A tab switch or close that changed nothing was silent.** It says "Already on tab 1: …",
  "No tab 5. 2 tabs open." or "The last tab stays open."; the tab bar sends 1-9, Home, End, the
  arrows and Delete to the store even when they can do nothing. **Caveat:** the store side is
  tested; the tab bar's key handling is not (no harness for it).
- **Quick trade said "$45,700.00 EUR"** on a euro pair. An amount in a known quote is said in it
  ("45,700.00 EUR"); the arming line's account amounts keep "$" (the account currency is not
  known there; the TODO follow-up stays open).
- **A level colour that does not parse** (a hand-edited workspace) threw while drawing and lost
  the whole frame; it draws in the axis ink.
- **Pane and category assignment under a Turkish culture** missed every code with an "i"
  ("CIPHER_B" lower-cased to "cıpher_b"): invariant casing.
- **The hosted server logged each fired alert's text at Information**, the user's symbol, level
  and direction beside their id. It logs the alert id there and the text only at Debug; a source
  scan fails on any WebHost log above Debug carrying the text.
- Untested: the Load Workspace reset loop stops if a tab close is refused (it could spin forever;
  unreachable since the tab reindex fix, no harness for the modal).
- Comments corrected: AVWAP Bias Soft (between the anchors is +1), Regime's EMA seeding (not every
  EMA here seeds the same way), Value Deviation's WaveTrend (not Cipher B's), Hurst's window sizes.
- Already fixed before this pass and moved to the archive: the Sound Designer's import box label,
  Cipher B's `DivergenceConfirmLag`, Cipher SR's AutoScale text. Still present and marked so:
  portfolio pricing hardcoded to Crypto, `LevelService`'s silent catch, the heatmap history's
  1-minute assumption.

## [2.14.1] — 2026-11-21

### 2026-11-21: the Linux and macOS WebHost downloads build again

- **v2.14.0's release built four of its seven downloads.** The Linux, macOS Apple Silicon and macOS
  Intel WebHost jobs stopped at "Package (Linux, macOS)" with exit code 126: `packaging/webhost/package.sh`
  (new on 2026-11-17, the one-folder WebHost zips) was committed as 644, and the workflow runs it as
  `./packaging/webhost/package.sh`. The test that runs it for all three RIDs calls `bash package.sh`,
  which never needs the bit, so nothing went red before a tag. The Windows setup, the Windows zip, the
  Windows WebHost and the macOS app built and are on v2.14.0.
- **Fixed:** the script is 755 in git. `ReleasePayloadManifestTests.EveryScriptAWorkflowRunsDirectlyIsExecutable`
  reads every workflow for `./x.sh` or `./x.py` and fails on one that is not executable; red on the 644
  script, green at 755 (checked).
- **The app is 2.14.0's.** Nothing else changed. The hosted terminal stays on the 2.14.0 build
  (a6f6d4bf, deployed 2026-11-21 14:50 UTC); its stamp says 2.14.0.
- **Released 2026-11-21 15:24 UTC, all seven downloads.** Every release job passed; the six zips were
  opened and counted (35 plugins and the trust manifest in each, the Windows zip with its NVDA, Dot
  Pad and liblouis files; the Windows WebHost holds 2.13.1's 566 files plus the launcher and README);
  the Windows setup installed, installed again over the top and uninstalled on the runner. The
  v2.14.0 release notes now begin by pointing to 2.14.1.
- **The website is on 2.14.1** (download page with the 2.14 news, sizes from the release, home page,
  llms.txt, structured data, the six docs pages, llms-full.txt). **Caveat:** the first upload wrote
  the three PHP files empty (`php -l` read the input before `cat` could) and the home and download
  pages answered 500 for about two minutes, 15:29 to 15:31 UTC, until the backup went back; the second
  upload was checked file by file against the drafts. Backup: `~/backups/trade-site-20261121-1529`.

## [2.14.0] — 2026-11-21

Everything since 2.13.1 (2026-11-16), one entry per piece of work, newest first, with what is
still unproven. The full entries as first written (every class, test and sabotage) are in
[`archive/CHANGES_DETAIL_SINCE_2.13.1.md`](archive/CHANGES_DETAIL_SINCE_2.13.1.md), condensed here
on 2026-11-21. **On the VPS:** all of it (a6f6d4bf, the tagged commit, deployed 2026-11-21 14:50 UTC,
Cody: "when done, update vps, cut 2.14"). **Nothing here has been tried with money.**

### 2026-11-21: Renko's narrow margin; the ticket's lists in full; a wider Find box; money amounts; release dates to December

Cody's answers to the second shoot's findings ("fix the renko bug", "fix order ticket being cut off",
"fix the symbol box issue", the release dates "add them if you want", "smaller nits: all of them").
In the same message: **"Headlines, brief, alt u all work"**, the first time any of the news desk has
been heard.

- **Renko, Kagi, Line break and Point and figure keep a narrow right margin.** The empty space after
  the last brick was the 10-bar margin candles have, so 23 daily bricks filled 23 of 33 slots. While a
  brick chart shows, the margin is a tenth of the bricks, from 2 to 10 (`PlaybackReducer.BrickMargin`):
  23 bricks leave 2 empty slots, 100 or more leave 10 as before. Going back to candles, and a new tab
  opened from a brick tab, give the 10 back. The smallest zoom is margin plus 10 on either. Two panning
  tests started at bar 12, which is now past the last start on their short series; they start at 10.
  Proved: with the margin fixed at 10 again, six of the new tests fail. Not looked at on screen yet.
- **The order ticket's lists show their whole choice.** Every list in the ticket was 120px wide, so the
  Margin, Time in force and Order type lists cut off past about sixteen letters ("Isolated — loss c").
  They now size to their longest choice and stop at the ticket's edge. The Margin choices are shorter
  too: "Isolated — loss capped at this position", "Cross — risks your whole balance". Measured in the
  CSS only; not re-photographed.
- **"No API key" on the ticket is amber, not green.** It is a step to take; green says all is well.
- **The Find symbol box is 12 characters wide** (was 8, which showed "TS" of TSLA).
- **A profit or loss reads as money**: "-120.00", "1,234.57", "0.50". It was formatted as a price
  ("-120.0000", "0.00250000"). An amount under a cent keeps its digits ("0.0025") so a tiny loss is
  never shown as 0.00. `PriceFormatter.FormatPnL`, used by the dashboard's positions and fills, the order log, and the
  strategy backtest's totals and trade list.
- **Shortcut names say "Comma", not ",".** Settings > Keyboard, Help and the shortcut list wrote
  "Alt+," for Custom scripts; a screen reader often skips a lone comma. Help's own table and the
  Custom scripts button's tooltip, which spelled it by hand, say "Alt+Comma" too. Every key that is a symbol
  is now written as its name, as the rebind announcements already did (`ShortcutWords.KeyWords`).
- **US release dates stored to 23 December 2026** (were 30 July). Fetched from FRED on 2026-11-21: CPI
  12 August to 10 December, jobs 7 August to 4 December, PPI 13 August to 15 December, GDP 26 August
  to 23 December. The ones already out (to 10 November) carry their first-print figures from the
  fresh ALFRED vintages; the scheduled ones (CPI 10 December, jobs 4 December, PPI and GDP from 25
  November) are kept with no figures: the builder now keeps any date after the fetch day
  (`FETCHED` in `scripts/build_market_events_seed.py`). The 3,171 earlier release dates and their figures
  are unchanged; the fresh fetch also lists 12 older dates the August one did not (for
  example CPI 29 February 2000), which were NOT added, so nothing before August changes. Proved: with
  the scheduled-date line taken out, nine seed tests fail. Without a FRED key, release countdowns stop
  after 23 December; FRED had no 2027 schedule on 2026-11-21. Fed decisions run to 2027 as before.
- **Not changed (Cody):** the non-emoji symbols (⚙ ⚠ ✔ ✕) stay as they are, and the hosted
  terminal's Compile button (no sandbox on the server) is not needed.

### 2026-11-21: every dialog laid out again; Renko opens full; no "Data link" line; no emoji — on the VPS 13:37 UTC; website re-shot

Cody, before the deploy: "the dashboard and tables read better now". Deployed c51a402f to both
services at 13:37 UTC (rollback-1121-133711; Capabilities unchanged, no error lines). The website's
ten screenshots were then shot again from the deployed build in an isolated copy (Chromium, 1280x760):
the hero's status line now says "Ready", the Renko card is the fitted first view, the TSLA shot is a
fresh copy with no paper position, and every changed image has new alt text. The dashboard card stays
cropped to the order ticket: the whole dialog shrank to about 470px in the site's two-column cards and
could not be read. The replaced images are in `~/att-release-tools/shots-archive/2.13.1-head-20261121b/`
on the VPS. The new shots showed four more small things, now in TODO ("Found by the website
screenshots").


Every dialog and every tab in it was opened in Chromium at 1280x760, 1920x1080 and 390x800 (phone
width), measured for sideways scrolling, controls past the edge, squeezed text and small targets, and
photographed. What was wrong and what changed:

- **Trading Dashboard.** The ticket and the account tables were two equal halves of a fixed 866px
  dialog, so the positions table squeezed each column to a letter ("B T C U S D" down a cell). Now the
  dialog uses the window (up to 1160px), the ticket takes 300 to 360px and the tables the rest, and
  under 900px they stack. Table cells break only between words; a table too wide for its box scrolls
  inside its own labelled box rather than the whole dialog. A row's Close buttons wrap their words
  ("Close / position") so at 1280 nothing is cut off. The ticket's rows wrap (Risk % and Size ran off
  at phone width); the Order Book tab's asks and bids stack when they do not fit side by side.
- **All dialogs (both app.css copies).** Labels wrap (the page-wide `label { white-space: nowrap }` is
  for the toolbar and pushed Alerts, Narration, Market events and the strategy builder sideways at
  phone width); fieldsets can shrink; text fields are at least 28px tall; tab rows wrap; a file
  picker's button is drawn like the dialog's other buttons (it was a white slab); a small window keeps
  a 16px gutter.
- **Settings > Keyboard and Help** name each action as the Go bar does ("Zoom in", not "ZoomIn") and
  each key in words ("Semicolon", "Menu key", not "OEM1", "CONTEXTMENU"); a chord wraps only after a
  "+"; the Rebind button is 28px. Settings is 780px wide. What a rebind SAYS uses the same words: it
  said "OpenHelp rebound. This removed the only shortcut for SpeakChartLayout" (found by CI's browser
  harness on fc09aa9c, whose rebind tests still looked up "Rebind ToggleNarration"; both fixed, and
  the harness now fails on an internal name in anything said during a rebind).
- **Levels report:** a styled table (numbers right-aligned in tabular figures, ATR to two places,
  thousands separated, dates kept whole), in its own scroll box; the summary's sentences start with a
  capital ("Below: 10 SMA at …").
- **Smaller:** Object Tree's buttons 28px with a border; Order Book, strategy walk-forward and script
  import rows wrap; the screener's timeframe field 5rem (was 8%, unreadable at phone width); Drawing
  tools' buttons and the watch list's empty option tidied.
- **Renko opens full.** A chart with fewer bricks than the view holds opened with seventeen bricks in
  its left sixth; it now opens zoomed to fit them, and going back to candles restores the zoom they
  left at (remembered per tab and in a saved workspace). The first fix passed its tests and still
  showed the half-empty view in the browser: the fresh-load `ZoomAction(100)` arrived after the fit
  and undid it; the zoom now goes to the remembered candle zoom while bricks show.
  `RenkoFirstViewTests` (9).
- **"Data link: HistoricalFilling" is gone.** The enum name was published on every chart load and,
  as nothing published the move to live, stayed on the status line. The state change is now logged
  only; every fault already says itself in words.
- **No emoji.** The paper banner's 📄, the dashboard's marks and Custom Scripts' folder (an HTML
  entity) drew as an empty box without an emoji font; they are IconSprite symbols now.
- **Guards:** `EmojiFreeUiTests` (every .razor and the UI code, comments skipped, entities caught),
  `DialogLayoutTests` (the value each rule ends on after the cascade, in both sheets and the dashboard's
  own), new `ShortcutWordsTests`. Each was reverted or sabotaged and went red: 13 sabotages in all.

**Caveats.** Measured and photographed in Chromium only (no Firefox, no Windows WebView2, no real
phone), and not seen by Cody or with a screen reader. Phone-width tables (dashboard, Levels, journal)
still scroll sideways inside their own boxes, which is deliberate. The dashboard's Details column
breaks a paper order id at its hyphen. The restored-tab Renko test pins the order of the actions as
the initializer sends them today, not the initializer itself. The `accessibility-lead` review agent
the hooks ask for is not registered, so no agent review was done.

### 2026-11-21: the brief gets Ctrl+Alt+B; the demo asks for an account; the website's Chart page and new screenshots — app changes not heard; on the VPS 10:45 UTC (after Cody's OK); website live

- **Website (live on accessibletrader.com, not in this repo):** the home page's "Drive it yourself"
  heading and small in-page demo are gone; a **Chart** link in the top navigation (and the footer)
  opens `/chart`, the demo terminal full screen under the site's own header, which stays visible.
  `/preview` now redirects there (301). The nav's "Create account" link hides once signed in.
  Sitemap and `llms.txt` updated. Backups on the server end `.bak-20261121-chart` and `-shots`.
- **New screenshots**, shot from the HEAD build (ahead of the 2.13.1 download) in an isolated copy on
  the VPS: the hero (the two toolbar rows with the chart type and price scale lists), Tesla, and one
  per feature card (Market watch, Renko, Sound Designer, the order panel, the Go bar, Market events,
  Alerts, Custom Scripts), each with written alt text; WebP checked against its PNG. The old images
  are archived on the server in `att-release-tools/shots-archive/2.13.1-head-20261121/`. The Go bar
  and News cards now name `/`, Ctrl+Alt+B and the headlines. What the shots showed wrong is in TODO
  ("Found by the website screenshots"). Not checked with a screen reader.

- **Ctrl+Alt+B** says the morning brief (Cody asked for Alt+B, which is the order book; he chose
  Ctrl+Alt+B). Saved shortcut sets pick it up through `UpgradeSavedProfile`. Help, SHORTCUTS and the
  manual list it.
- **The website demo's bottom line** is *"Create an account for full functionality."*
  (`DemoPolicy.FooterText`, Demo only; the desktop and the signed-in hosted terminal keep the
  copyright and risk line).
- Docs condensed: CHANGES 2.11.0 to 2.13.0 and this section's full text moved to the archive; the
  docs README's 2.3.0 to 2.11.0 status sections moved to `archive/README_STATUS_HISTORY.md`; the
  READMEs, Quick Start (new section 12, *The news desk*), manual intro and WHATSNEW say the terminal
  is also a news desk.
- **Shelved (Cody):** market events and headlines released while the browser is closed.

### The news desk, 2026-11-18 to 11-20 — the first market-events stage tried by Cody ("works amazing"); the rest not heard

- **Morning brief** (Go bar `BRIEF`, now also Ctrl+Alt+B): what changed, the pulse and today's
  market events as one sentence; what changed is marked heard only after it is said; at most six
  events, then "N more in the calendar". Caveat: with market events off it falls back to the
  important ones (my choice).
- **Alt+U, what changed** (stage 5b/5c): fills and stops, alerts, released events, connection
  problems, then unusual moves (a closed bar at least five times its chart's usual move, median of
  the last 46), the narration ladder of background and saved tabs, and once, how your positions
  moved since you left. Caveats: 46 and 5x are not tuned on data; the focused chart's ladder and
  formations are not recorded; no currency is named in position moves.
- **Market pulse** (Alt+P, stage 5a): a watchlist named Pulse, made on the first press, then what
  you hold, in one sentence; on a Dot Pad's braille strip an item at a time; Ctrl+Alt+P the detail
  (symbol, source, price, base, age; never fetches). Caveats: no Dot Pad has felt it; a slow
  provider is said as unavailable.
- **Go bar** (Alt+G or `/`, stages 6a to 6c): one box reaching every `SystemCommand` by code, name,
  alias, prefix or near-miss, plus settings, symbols (`GP BTC`), timeframes, chart types with their
  numbers (`RENKO 500`, `PNF 1% 3 HL`), `NEWS`, `BUY`/`SELL`/`FLAT`, templates. Caveat: symbols are
  searched on the selected venue only.
- **Market events** (stages 1 to 4b): CPI, jobs, PPI, GDP, Fed decisions, expiries, holidays and
  halvings on their bars, with first-print figures, a bell, `'`/Shift+`'`, Alt+Shift+D, live FRED
  dates and figures with a key, 15- and 1-minute countdowns that name your positions, a read-out
  with the first minute's move, the Alt+E calendar with "Alert me before" and release history,
  Kalshi's expected figures and surprise words, company **earnings** on their own charts (Finnhub
  key; EDGAR's minute when it has the filing), and the **Fed rate** from Kalshi (priced before,
  held/raised/cut after). Caveats: shipped dates end July 2026 (releases) and 2027 (Fed), so future
  CPI/jobs/PPI/GDP dates need a FRED key; Kalshi's settlement comes minutes after the statement and
  only from 2022; earnings older quarters only where EDGAR's twenty newest filings date them, and a
  coming report gets no countdown; nothing while the browser is closed (shelved).
- **Headlines** (stages 1 to 3 and the list): a stock's SEC filings from EDGAR the minute they are
  public (no key); Alpaca's Benzinga wire, optional and off by default (half-hourly batches from
  fiscal.ai on a free account, stocks only; importance retuned on 688 real headlines); Finnhub news
  for stocks and coins with each user's own key, only stories whose headline names the symbol; the
  same story from two wires or two publishers said once; one sentence a symbol a minute at most;
  each headline on the bar it arrived in, `.`/Shift+`.`, `NEWS` / `NEWS AAPL` in the Go bar, the
  dossier's Recent filings and Recent news tabs. Keys rearranged: `,` formations, `.` headlines,
  `'` events, Ctrl+Alt+Shift with each to toggle; Shift+`,` `.` `'` now reach the terminal from the
  browser. Caveats: the importance rules are my judgement; Finnhub's terms forbid a shared key, so
  the VPS cannot offer one; never run end to end against live EDGAR; the kept list empties on a
  restart; nothing is drawn on the bar for a headline; class shares (BRK.B) may be missed;
  `SymbolAssets.Split("XBTUSD")` misreads (in TODO).

### Chart types, scales and templates, 2026-11-19 to 11-20 — Cody heard the new types and approved three fixes; the rest not heard

- **Fifteen chart types** in the Chart type list (Alt+C): candles, Heikin Ashi, bars, hollow
  candles, volume candles, line, area, baseline, high-low, HLC area, Renko, range bars, line break,
  Kagi and point and figure, each with its own reading and sound; the price series takes the
  type's shape and name, so the arrows walk bricks, lines or columns. Built types have settings
  dialogs and Go bar numbers; Kagi thickness and P&F buy/sell signals are said as you arrow and once
  live; background tabs on built types say their new bricks.
- **Indicators on built types read the built bars** (they were computed on the time bars and drawn
  one value per brick; found in headless screenshots of all fifteen types); falling wicks are red.
- **Price scales** (Alt+L): regular, logarithmic, percent and indexed to 100; percent and indexed
  lead every price reading.
- **Alerts on built charts** fire on the real price; new Candle conditions New up, New down and
  Reversal.
- **Indicator templates**: `TPLS` saves a chart's indicators and panes, `TPL` replaces another
  chart's with them, Ctrl+Z undoes.
- Caveats: the percent base moves as you pan; the P&F percentage box is frozen at the price when
  chosen; a mistyped baseline base squashes the chart until changed; templates only replace, never
  add; the mouse/touch `hl2` fix is untested.

### Accounts, the leaderboard and the website, 2026-11-18 to 11-20 — deployed; not seen by Cody

- **Account page** (display name, leaderboard opt-in, password, email, data zip, delete with
  password, checkbox and 2FA), account email through Brevo, a three-second minimum on Register.
- **Leaderboard**: published from opted-in paper accounts (return, account value, trades, win rate,
  open positions); the site's "Top traders" section. Cody's practice account was copied to the
  server; he is not listed until he sets a name and opts in.
- **The website knows you are signed in** (`/terminal/account/status`), the home page rewritten
  (title, one main button, "What it does" in plain sentences, audio tour, FAQ, From the blog), and
  an **email list** that sends nothing until Cody adds a Brevo API key, a postal address and the
  timer (TODO).
- **Order log tab** in the trading dashboard: the newest 200 entries of `OrderAudit/*.jsonl`,
  filter and CSV.
- **Code review fixes**: a daily copy of the paper account, workspaces and alerts; every order
  written down; ATR-multiple stops placed from a true Wilder ATR. Caveat: replayed backtests with
  an ATR stop move a little.
- **Chart context menu** places text labels and horizontal lines in any pane (other drawings stay
  on the price pane). **Colour said the same way everywhere**; a volume profile row says its
  buying or selling share. Caveat: the split is by bar direction, not trade-by-trade.

### Indicators, speech, downloads and Cody's answers, 2026-11-16 to 11-17 — CI green, not heard

- A line's colour is said only where it changes; filled lines are "area"; DBSI's trend line has two
  tones; signals name the level they pass ("Large green dot below -60"); Cipher A's symbols sit
  above the candle; Cipher B's sell dot sits like its buy dot with the Zero line hidden. DBSI study
  closed (TradingView's Stoch RSI equals ours bit for bit).
- Cody's answers built: each Read-as form keeps its own sound; Add Indicator has an Advanced group;
  alerts can watch a left-out part; custom (Roslyn/Pine) indicators are computed in strategies,
  backtests and background tabs (they were computed nowhere off the chart); retired strategies move
  to `strategies.retired.json`; Cipher C's "Low is in" is back on weekly and 4-hour coin charts and
  "Low expected" is gone.
- The WebHost zip unzips to one tidy folder with one start file; its cache leaves the working
  folder; the browser harness is on Playwright 1.64.1 and CI back on ubuntu-latest.
- After the 2.13.1 tag: the release checked and the website moved to 2.13.1.

## [2.13.1] — 2026-11-16

### The Windows download: one folder with "Accessible Trader.exe" on top, and an installer (2026-11-16)

- **What Cody said:** "there's hundreds of files when I unzip the windows zip and finding the exe I'm
  supposed to run isn't always easy" … "do the repackaging cleanup on the zip and the exe. don't just call
  it setup.exe call it something meaningful".
- **The zip** keeps its name (`AccessibleTrader-Windows-<version>-win-x64.zip`, so links still work) and
  now unzips to one folder, `Accessible Trader <version>`, holding three things: **Accessible Trader.exe**,
  **README.txt** and **app**. The app folder is the publish as before (about 1,070 files), untouched.
  Accessible Trader.exe is a new launcher (`AccessibleTrader.Launcher`, NativeAOT, 1.5 MB): it starts
  `app\AccessibleTrader.BlazorClient.exe` with the app folder as its working directory (the Dot Pad SDK
  opens a file by a path relative to it), passes on any arguments, and exits. If the app folder is
  missing it says so in a message box, so a screen reader reads it, instead of failing silently.
- **The installer,** `AccessibleTrader-<version>-Windows-Setup.exe` (Inno Setup 6), is built from the same
  folder. It installs for the current user only, to `%LocalAppData%\Programs\Accessible Trader`, with no
  administrator prompt; adds a Start menu entry, an optional desktop icon and an uninstaller in Windows'
  installed apps list; and offers to start the app when done. The app is framework-dependent
  (`SelfContained=false`; its runtimeconfig asks for Microsoft.NETCore.App and
  Microsoft.WindowsDesktop.App 10.0, and the 2.13.0 zip has no coreclr.dll), which no doc in the repo
  said; only the website's download page did. The setup cannot carry that runtime (it installs
  machine-wide and needs admin), so it looks for
  `%ProgramFiles%\dotnet\shared\Microsoft.WindowsDesktop.App\10.*` and, if none is there, says so and
  offers Microsoft's download page (a silent install takes No). README.md, the Quick Start and the zip's
  README.txt now say it. Installing a newer version over an older
  one empties `app\` first, so no older file is left beside the new ones. Settings, workspaces and logs
  live in `%LocalAppData%\AccessibleTrader` and are never touched by installing, upgrading or uninstalling.
- **Tried on the Windows runner, every release:** `packaging/windows/package.ps1` (run by `release.yml`
  and `diagnostic-build.yml`) starts the launcher and waits for the app's process from `app\`; installs
  the setup silently and compares every installed file with the staged one by SHA-256; checks the Start
  menu entry's target; plants an older file in `app\`, runs the setup again and checks it is gone; then
  uninstalls and checks the folder and the Start menu entry are gone. Any failure fails the job.
  First run (diagnostic run 43890759698, commit 211bbbf2): every trial passed, 1,069 files installed byte
  for byte both times; the setup is 85.1 MB, the zip 136.9 MB (1,067 files in `app\`), and the payload
  check passes the zip on both Windows rule sets.
- **The payload check** (`scripts/verify_release_payloads.py`) now finds the Windows payloads under
  `Accessible Trader */app/` and requires the launcher and README at the top (new rule set
  `maui-windows-package`). Its root is matched one folder at a time: matched against the whole path, a
  `*` also crossed folders, and a launcher placed inside `app\` passed (shown: the old matching passes such
  a zip, the new one fails it; the 2.13.0 flat zip fails both new rule sets; a zip without the launcher
  fails). Two new tests: `package.ps1` stages every top-folder file the manifest requires, and the release
  job runs the script without `-SkipTrials` and publishes `release/*.exe`. Each was made to fail by
  breaking what it guards (README staged into `app\`, `release/*.exe` dropped, `-SkipTrials` added, an
  unknown `stagedBy`).
- **The release** checksums the setup too, and fails if the Windows zip was built without its setup.
- **`diagnostic-build.yml` builds again.** It publishes with `ReleasePublish=true` but never fetched the Dot
  Pad SDK, so the SDK check added after its last green run (2026-09-22) stopped every run; nobody had run it
  since. It now takes release.yml's two vendor steps (the pinned Dot Pad SDK, the VC++ runtime).
- **Caveats:** the runtime check's "missing" path has not run anywhere (the runner has .NET 10);
  on Windows on Arm, where x64 .NET lives in `dotnet\x64`, it would say missing when it is not;
  nobody has gone through the setup's screens with a screen reader (the runner installs it
  silently); both the setup and Accessible Trader.exe are unsigned, so SmartScreen still warns; a
  Strategies drop-in put by hand into `app\Strategies` is removed by an upgrade (the documented place,
  `%LocalAppData%\AccessibleTrader\Strategies`, is not); the WebHost zips are unchanged (still flat);
  the macOS zip is unchanged. Only the Windows download changed: the app inside is 2.13.0's code.
  The launcher's publish warns NU1903 (GHSA-p3jp-9v83-76w9, a Brotli decoder overflow fixed in .NET
  10.0.14; the pinned SDK 10.0.301 carries 10.0.11). The launcher decompresses nothing, so NativeAOT
  leaves that code out; the self-contained WebHosts carry the same 10.0.11 runtime (see TODO).

### After the 2.13.0 tag: the Windows zip checked, the website and the hosted terminal on 2.13.0 (2026-11-16)

No code changed. Recorded here because TODO listed them.

- **The Windows zip is not precompiled**, the same as 2.12.0: `r2r-check.py` finds IL only
  (`AccessibleTrader.Core.dll` has no ready-to-run header). 2.13's notes make no precompile claim, so the
  2.12 correction notice on the site's What's new page was deleted.
- **The hosted terminal** (demo and accounts) runs the tagged commit `33901aa5` and says 2.13.0. Every
  post-deploy check passed, and the old copies were kept for rollback.
- **accessibletrader.com:** the six docs synced from the tag, not from main; the download page's sizes and
  "What's new in 2.13.0" rewritten, starting with a warning that ordering through a venue is untested;
  the front page says what is new in 2.13 (Kalshi, Hyperliquid, Coinbase US futures, the Market Cipher
  indicators), 35 providers and 21 drawing tools; the features page says eighteen trading venues and names
  the seven with no practice account; the structured data, llms.txt and llms-full.txt say 2.13.0. The FAQ
  had nothing out of date. The screenshots were not re-shot (TODO).
- **codyhurst.com:** a banner entry about Kalshi and Hyperliquid, which says Hyperliquid is not for the US
  or Ontario and that trading through them is untested; the terminal's card says 35 providers (18 venues),
  10,578 tests, Linux in the browser and the Linux sandbox.

Older releases (2.13.0 and earlier) are in [`archive/CHANGES_HISTORY.md`](archive/CHANGES_HISTORY.md).
