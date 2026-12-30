# TODO — Accessible Trading Terminal

This file lists only what is LEFT to do. What was done, with its caveats, is in `docs/CHANGES.md`.
Finished items and the full wording of older ones are in `docs/archive/TODO_HISTORY.md`: the whole file
as it stood on 2026-11-04 at its top, and this file's top half as it stood on 2026-11-21 (before it was
condensed) at its end. Line numbers below like "archive 9300" point into that file.

## How to work from this file

The rule that has held since 2026-08-25: **demonstrate the defect, or mark it explicitly unverified.**
Reading code for bugs filed 283 findings in 2026-08 and about half were wrong; compiling the escape or
running the sabotage is what found real ones. Test one thing, write down what the test could not show.

The order:

1. **Heard by Cody.** Everything built since 2.13.1 up to 2.14.1 is heard and verified (Cody,
   2026-11-21: the leaderboard, Cipher A above the candle, "all of the built but unheard stuff"), and
   from 2.15.0 the settings, the Donate tab, the 9-13's reading and Cipher B's "9 components" (Cody,
   2026-11-22). What is left to hear is under "To hear". What he says comes first.
2. **Trading through the venues** is built but has not been tried on a demo, practice or real account.
   Treat it as unverified until an account answers.
3. Cody's open questions (**Q**), then the open items below, then the older audit findings at the end.
   Those were filed in 2026-08 and earlier; the 2026-11-21 pass re-checked the indicator,
   accessibility and workspace ones (see its note at the head of that tail). The rest have not been
   re-checked: check CHANGES and the code before taking one.

Standing facts: the full test suite runs on GitHub Actions at the push, not locally; build in a worktree,
never in the main checkout under a running server; the DBSI study is closed (Cody, 2026-11-17).

## Review fixes: delete everywhere and the verified email (2026-12-29, terminal side done, not heard)

- Deleting on the website goes live at the release. Until then the account page's "Delete your Cody Hurst account" link points at a page that does not exist yet.
- A deleted user's open tab stays on its page until its next re-check, a few minutes. Cody to decide if that is fast enough.
- Cody to hear: the account page under single sign-on (link, no form) and that a changed or newly verified central email follows at the next sign-in.

- Deleted account with a tab still open (review D2, 2026-12-29): the folder no longer comes back; the circuit itself still ends at its next 5 minute re-check (there is no way to close it sooner).
- Helper with several people (review part E, 2026-12-29): Cody to hear two people at once, Ctrl+Alt+R on each tab, Ctrl+Alt+Shift+R, the 5 cap. Not tried with real browsers. An earlier same-name tab keeps the plain name.
- Helper follow-ups (2026-12-29): Cody to hear that a remote tab turning up while focus was on a removed button puts focus on the chart, the idle warning and ending naming the person, the tab bar hint, and the 5-person sentence in the dialog. Not heard.
- Read-only tabs and the remote helper's toolbar (review parts A and B, 2026-12-29): Cody to hear a viewer tab (no toolbar, "Read only. This is Cody's chart." once) and a remote tab (no Settings or Deposit buttons). Unproven: AddDrawingEvent and NavigationEngine remove-series guards have no test. The new Go bar words DEPOSIT and WITHDRAW exist only to satisfy the one-entry-per-command rule.

## Shared charts and remote assistance (Cody, 2026-12-29: "I'd like both to be built at the same time")

Website only, signed in, both at once; design and build plan in
[SHARED_CHARTS_DESIGN.md](SHARED_CHARTS_DESIGN.md). Cody's answers: no pause or resume for now; a helper
moves between all of Sam's tabs; set a display name first; Share opens a dialog with the link to copy,
anyone can open it and follow live, with a last changed time; the relay is part of the website's
server only, never in the downloads. Nothing pushed or live until Cody says.

- [x] Piece 1 (2026-12-29): the tab's link (shared, read only or remote) kept through switching and
  closing and said in its name; every key filed for linked tabs (`LinkedTabCommands`, guarded by
  `LinkedTabTests`); spoken refusals; keys Ctrl+Alt+R, Ctrl+Alt+Shift+R, Ctrl+Alt+Shift+S,
  Ctrl+Alt+Shift+D and Go bar REMOTE, SWAP, SHARE, SHARELOG, COPYTAB (the download says they are on
  the website only). 10 sabotages red.
- [x] Piece 2: capture a tab's saved form, diff, apply on the other side, say the difference
  (`LinkedTabForm`, `LinkedTabApplier`, `WorkspaceInitializer.ApplyLinkedForm`).
- [ ] Decide whether each person's sound settings for a series (muted, volume, narrated) should cross
  or stay with each person, like zoom. Today they cross with the form.
- [ ] Remote assistance follows Sam's tab in front: the helper's tab step switches Sam's tab, Sam's
  switch moves the helper. A viewer's shared tab in the background keeps only the latest form and
  applies it on switching to it, saying what changed while away. (Decided while building piece 2;
  put in the design doc.)
- [x] Piece 3: the hubs on the server (hosted only), owner and helper checks there
  (`SharedChartHub`, `RemoteAssistHub`, `RemoteAssistSweeper`).
- [x] Each page's attachment to the hubs (`LinkedChartsAttachment`; it names the person by the
  server's own user id and moves each call onto the page's circuit), built with the dialogs.
- [x] Piece 4: shares kept in auth.db (`SharedCharts`, `SharedChartChanges`, migration
  `20261229000000_SharedCharts`), so a link outlives a restart; a display name and a confirmed email
  to share; a display name to ask for or give help; the update log lists every change, newest 300
  kept; `SharedChartHub.TakeDown` for the admin.
- [x] Report a shared chart (an email to support@, `SharedChartReports`) and takedown over ssh
  (`SharedChartTakedown`, recipe in SERVER_SETUP); `noindex` and no-referrer on `/s/*` (piece 6).
- [ ] At the release: put the nginx access-log masking for `/terminal/s/` (SERVER_SETUP, "Shared
  charts: the access log and takedown") on the VPS, and try the takedown curl there once.
- [x] Piece 5, hub side: names with the account id's last four characters, the 1-minute warning to
  the person helped, "Request expired, no access was given." to both sides.
- [x] Piece 5: the dialogs (Share, the update log, Remote assistance with Allow or Deny and End), the
  running-session region, Last changed; accessibility lead before (findings fixed) and after.
- [x] Copy to my charts (Ctrl+Alt+Shift+D, COPYTAB, the strip's button) on a followed tab (piece 6).
- [ ] The helper's list of the other person's tabs in the Remote assistance dialog (lead's rule 8);
  next and previous tab work meanwhile. Needs the tab names to cross the hub.
- [ ] Ctrl+Alt+R with another dialog open: close that one and open Remote assistance (lead's rule 7).
- [ ] The key echo and the shared cursor (the hub carries the cursor; nothing sends it yet).
- [ ] The 1-minute idle warning is said; it is not shown in the dialog.
- [ ] "Choose a display name first" is a sentence; the lead asked for a link to the account page in
  the dialog (rule 9).
- [ ] On a Mac with VoiceOver: is the Allow prompt's description (who is asking, what they can do)
  read when it opens? NVDA and JAWS read it; if VoiceOver does not, put the name in the spoken
  dialog name ("Allow Cody (…7f3a) remote control dialog opened"). The Allow button names them either
  way.
- [ ] AltGr (German layout) and Firefox Reader View on Linux with the new keys: no test yet (rule 10).
- [ ] Prove the attachment's "applying, do not send" guard by sabotage (`IsApplying`): the fake tabs
  never apply on another thread, so removing it stays green.
- [ ] A burst over 30 changes in 10 seconds is refused ("Changes are coming too fast"); the last state
  then reaches viewers only with the next change. Send the latest form once the window frees.
- [x] Reloading the page forgets which tab was shared. Cody 2026-12-29: "the link should be tied to
  the tab ... if the tab or workspace go away then yes the link should no longer work." Done: the
  saved tab keeps its share; closing the tab or replacing the tabs stops it; a share no restored or
  open tab carries stops when the page opens. Not heard.
- [ ] Two open pages of one person after a server restart: the hub's count of which pages hold a
  share is in memory, so if the page without the shared tab reconnects first, it stops the share
  the other page's tab still carries. Keep the holds per circuit through a restart, or wait a
  moment before stopping.
- [ ] The same session open on two pages, both with the shared tab: both send to the share (each
  sends its own edits). Decide whether the second page's tab should be read only.
- [x] Piece 6: the `/terminal/s/<id>` link for signed-in and signed-out viewers, the strip, Report
  this chart, takedown; accessibility lead before and after.
- [x] Cody 2026-12-29: "shared links should skip the guest limit." Done: a link that is shared now
  and has a viewer place free opens past the limit; a made-up, stopped or full link still goes to
  sign in (and comes back to the link).
- [x] Cody 2026-12-29: "the remote person should do ctrl alt shift t then press the number of the
  tab they want or use the arrows." Done: on the remote tab, Ctrl+Alt+Shift+T's tab bar lists the
  other person's tabs, and a number, the arrows, Home or End bring one up on their screen.
- [ ] Hear the helper's tab bar with a screen reader: the bar is a new element when it changes over,
  and focus is put back on it; check NVDA and VoiceOver say the new tab list and do not go quiet.
- [ ] The helper's tab bar at 320 px wide, and the dashed border's contrast in the light and
  high-contrast themes (3:1 not computed).
- [ ] Hear whether entering their tabs reads too long in NVDA and JAWS (the tablist's name and key
  hint, then "Sam's tabs. Tab 2 of 4 selected."). If so, drop the hint and keep the announcement.
- [ ] The helper's tab bar lists the first 50 of the other person's tabs, each name cut at 60
  characters; the number row reaches only 1 to 9 (the arrows reach the rest).
- [x] Cody 2026-12-29: "shared chart guest viewers should NOT count towards the limit." Done: a
  guest who opens a live link takes no guest place; the chart's own address still needs one.
- [ ] Someone in by a shared link has the whole terminal (it is a full page, not a viewer), so
  they can open other charts without a guest place. Cody's call was "they're simply viewing";
  watch whether links get used to get round the limit.
- [ ] At the release, AFTER the /terminal/ deploy from main (d101dbfc or later): run
  `ssh debian@codyhurst.com sh ~/staged/guest-full/deploy.sh` (cody-79 staged it 2026-12-29; it
  backs up the three live files, installs, lints, checks the page). codyhurst.com's sign-in then
  says "The guest chart in Accessible Trade Terminal is full right now. ..." for
  `reason=guest-full`. Until then the central page says nothing about it.
- [ ] Cody to hear the guest limits (2026-12-29, not live): the stopped-tab dialog when the guest chart
  is opened in a second tab (it should be read when switching back, focus on Reload this page), and the
  refusal "Guests can have two chart tabs. Sign in for more..." on Ctrl+T and the + button. Also that the
  stopped tab is silent (no speech or sound from it) and that the + button's description ends with Alt+Shift+N.
- [ ] At the release, with the guest-full deploy: codyhurst.com's central sign-in needs text for
  `reason=guest-network` (the same place that handles `reason=guest-full`; cody-79's staged
  guest-full deploy is the pattern). Suggested wording: "Three guests are already using the guest chart in
  Accessible Trade Terminal from your network. Sign in or create a free account to use it, or try again
  when one of them closes it." Until then that page says nothing about it. Not done from this repo.
- [ ] Test the page title's wiring in `MainLayout` (`TabLabel.SharedTitle` is tested; the layout's
  use of it is not).
- [ ] Check: if a page's store outlives a reload, a link whose tab is already open says "Tab n: ..."
  (the switch) before the greeting's "Already open.". Decide whether to quiet the switch.
- [ ] The Report dialog at 320 px wide (reflow), and the strip's buttons' focus ring in each theme.
- [ ] Flaky under load: `BinanceVenueRulesTests.Account_reads_are_shared_until_an_order_cancel_or_account_frame`
  failed once in a 2263-test run on 2026-12-29 and passed 5 of 5 alone. Find the timing it leans on.
- [ ] A change that came while a followed tab was behind is dropped if the owner stops before the
  viewer switches to it; the tab then keeps the older form.
- [x] Piece 7: the manual (Customizing, "Shared charts and remote assistance (website)"; the
  website section's guest limit), SHORTCUTS (`REPORT`, `TABN`/`TABP` for a helper) and CHANGES.
- [ ] Cody to hear shared charts and remote assistance, two people in two browsers.

## 2.21.0 release leftovers (2026-12-29)

- [x] The Mac app's 2.21.0 build landed on the sixth try (18:02 UTC); checked and the download page's pin
  dropped (CHANGES).
- [ ] An update check where the signed list lacks this download's file says the signature failed
  (`UpdateChecker`, `SignatureFailure`). It is silent on the hourly check, but the Updates tab shows it.
  Say instead that this release has no file for this download yet.

## Website alerts while away (Cody, 2026-12-29; released in 2.21.0, not heard)

Alerts keep working after the browser closes for signed-in accounts with a confirmed address, and email
what fired (10 a day by default, one email per check). What was built and its caveats are in CHANGES.
- [x] **Paper fills and liquidations by email** (Cody, 2026-12-29: "I want liquidation notices and limit
  fills to be sent to the user by email as well"): built, see CHANGES. To hear: a resting order filling
  with the browser closed, and its email.
- [ ] Paper trades with the browser closed are fed only on charts the account has a position or resting
  order on, at the alert monitor's pace (a minute; stocks 5 minutes or an hour), so a stop can fill up to
  a look later than a tab would have filled it, at the price the bar reached. After a server restart the
  first look feeds only the newest bar, so a dip in the bars before it (while nobody fed the chart) is
  missed.
- [ ] To hear and see: the "Confirm your email address" section and email, an alert email arriving with the
  browser closed, its stop link, the "While you are away" group in Delivery settings, the note after the
  first alert is added, the day's last email saying so.
- [ ] After a restart the first look at a chart reads the last two bars, so an alert can fire again for a
  crossing already reported. Fix: keep `AwayPriceWindow`'s last look on disk.
- [ ] A browser with the terminal open can save its own copy of the alerts over a stop link's change.
- [ ] "Only once" alerts (fire, then turn off) are not built.
- [x] At the release the terminal caps line changed as expected (`AllowHostedAlertsWhileAway=on`; md5 b48b1def to 7c0118fc).

## Updater (shipped in 2.19.0 on 2026-12-25; heard as far as 2.19.0 can show it)

Cody, 2026-12-24: check the website once an hour; a chime when an update is found, whether the browser is open or not; open: an update window with a Download update button; browser closed: a desktop notification; an Updates tab in Settings that downloads, installs and relaunches. Every desktop download installs itself, signed and checksummed. Design and decisions: `docs/UPDATER_DESIGN.md`.

Built and tested: the signed manifest written by the release job (`update-manifest.json` and `.sig` on the GitHub release beside the files; the website's `latest.json` only names the newest version, uploaded by hand last at each release), the version and state rules, download with hash check and staging, the hand-over for each kind (Windows installer, Windows folder via the launcher's `--apply-update`, WebHost starters on exit code 75), the hourly check in the server and the desktop app, the chime and notification with the browser closed, the update window (waits while the user types or another dialog is open), and the Settings > Updates tab (Check now, Download and install with a confirm step, Skip version, automatic checks, privacy sentence).

Left after 2.19.0 (the first real update is 2.19.0 to the next release):
- [ ] The first real update: when the next release is published (and `latest.json` names it), a 2.19.0 download should chime and offer it. Not yet seen on any download Cody uses; the Windows app, the Windows browser version and the Mac app's "open the download page" have never run an update anywhere. Ask Cody which one he will try first.
- [ ] The website's features page lost its screenshot of your own indicators at 2.19.0 (it was out of date). Shoot a new one of the Custom indicators window and put it back (`includes/features.php`, the card-yours figure); accessibility lead to review the alt text.
- [x] `StaleIndicatorOnAssetChangeTests.A_new_brick...` flake: found 2026-12-25, a race in the test, not the app (CHANGES, Unreleased). Watch the next CI runs to confirm it is gone.
- [ ] Two load flakes from a full Debug run (2026-12-26, web-one-chart): `TradingDashboardMoneyTests.AStaleStopLossIsNamed` (bUnit `UnknownEventHandlerIdException`: an element found before a re-render was changed after it) and `SerialDotPadTests.Driver_TranslatesThePanKeys` (its 17 s wait ran out). Both pass alone 3 of 3. Not looked into; watch CI. The DotPad one failed on GitHub too
  (push 7062ede6, 2026-12-29) and in a local Release run the same day; 5 of 5 alone.
- [ ] `StrategiesWindowRound3Tests.The_export_box_goes_away_when_another_strategy_is_chosen` failed once in a wide Debug run (2026-12-25, Pine phase 9 branch, which does not touch the window); passed 3 of 3 alone and in the Release run. Failed again 2026-12-26 in a wide Pine and strategy run (strategy-currency branch), 5 of 5 alone; the message was not kept. It finds an option and clicks it outside the dispatcher, the race fixed in `StrategiesPineTabTests` the same day (`On`); likely the same, unproven. 2026-12-26: the round-3 and outline-editor tests now find and click in one turn (CHANGES, Unreleased); watch CI.
- [x] The browser tab reloads itself once the new server answers. Done: `/healthz` names the version, the page's meta names its own, and reconnect.js says "Updated to version X. Reloading." and reloads 4 seconds later. Not seen across a real update yet; part of the end-to-end run below.
- [x] After the relaunch, say "Accessible Trader X is installed." once, and say so when a swap was rolled back. Done: the hand-over is recorded before it starts, and the first window after the next start says it (`UpdateRules.Started`). Not tried with a real swap yet; part of the end-to-end run below.
- [x] Failure sentences. The launcher will not start: already said by `UpdateHandOver.NotStarted`. A starter from before 2.19: `PlanRestart` says the version goes in at the next start with the starter. The disk is full: `UpdateInstaller.DiskFullFailure`, recognised from the real exception (a test writes to `/dev/full` on Linux); the Windows codes are taken from the .NET source, not seen on Windows.
- [x] A local end-to-end run: `tools/update-e2e/run.sh` updates a built 2.19.0 Linux WebHost to 2.19.1 for real through the update window (`docs/UPDATER_DESIGN.md` section 8). It found and fixed four defects (30 second stop with a tab open, "did not close" said during a good update, the installed sentence cut off, "session ended" said during an update). Run it before every tag (`docs/RELEASING.md`). Passed again on 2026-12-25 before the 2.19.0 tag.
- [ ] The same on Windows (installer and folder): only on the CI runner, not run.
- [ ] The Mac app only opens the download page (sandboxed, unsigned, never run on a Mac). Section 6.

Not verified:
- Whether `document.visibilityState` reports hidden when the MAUI window is hidden to the tray; the window-or-notification choice depends on it.
- "Your session and open orders are kept" in the confirm sentence: open orders are at the venue; the session survives only as far as the workspace autosave does. Not tried across an update.
- "Startup speech still going" is not one of the conditions the window waits for (the design lists it); only typing, another dialog and a key in the last 2 seconds are.
- The chime ignores F2 (the chart's mute). Only the master sound switch and interface sounds turn it off. Cody to say if F2 should silence it too.
- Escape while a download is running was not tested in the Updates tab.
- A full disk while unpacking is tested with a stand-in unpack step that throws the Linux disk-full error; no test fills a real disk at that step, and the Windows disk-full codes have not been seen on Windows.
- Settings that change without an `input` event (buttons such as a theme apply or a key rebind) do not mark Settings unsaved, so Install now is not held for them.

### To hear (updater)
Cody, 2026-12-26: everything to hear in 2.19.0 has been heard. That covers F12 > Updates and Check now. The items left need a newer release to exist, because 2.19.0 is the newest: the window offering an update, its progress, and a real update.
- [ ] The update window: chime, name, the version sentence, Download update, the confirm question, progress at 25/50/75 percent, Not now, Skip version.
- [ ] The window waiting while you type in a field, then opening when you stop.
- [x] F12 > Updates: the tab order, Check now ("Checking for updates." then the result), Download and install, Cancel, do not install, Escape stepping back, Skip and Stop skipping, the automatic check checkbox and its hint.
- [ ] With the browser closed: the chime and the desktop notification.
- [ ] A real update with Orca: the old tab says "Connection to the terminal was lost", then "Updated to version X. Reloading.", nothing about a session ending, and the new page says "Accessible Trader X is installed." once.
- [x] Exit (or Ctrl+C) with a tab open: the server stops at once instead of after 30 seconds.

## Website: one chart for everyone, with Pine (Cody 2026-12-26/27; shipped in 2.20.0, deployed 2026-12-28)

Built: guests on the hosted head (`Accounts:Guests`, off by default; cap, sweeper, session cookie),
the F12 Account group and footer links, the default path `/terminal/` (it was `/chart/` from 2026-12-26 to 12-28), emailed links to `/terminal`. The
website files, nginx snippets, readiness drop-in and FAQ/nav script are prepared outside the repo with
a step list (`att-website-prep/2.20.0/DEPLOY.md` next to this repository's folder). See CHANGES.

At the release (with Cody's go, together with the VPS):
- [x] Deployed 2026-12-28 21:51 UTC by `DEPLOY.md` (CHANGES 2.20.0, "Deployed"). Left from it:
- [x] **Turn the markets data on**: support@ took mail from 22:33 UTC and `Markets__Refresh=true` went on
  at 22:33 (CHANGES 2.20.0, "Deployed"). Every feed answered; the live calendar check passed.
- [ ] Open the five live filings and check that EDGAR's `type=10-Q` list holds only 10-Qs (needs SEC
  requests; not done on 2026-12-28, whose one request was used). Watch the first trading day's Twelve
  Data credits (expected 230 to 270 of 800).
- [x] **The audio tour is removed**, live 2026-12-29 02:23 UTC with the MP3 taken down (CHANGES,
  Unreleased).
- [ ] If a download row is ever pinned to an older version (`'ver'` in `includes/download.php`), add a
  sentence to its "What it is" cell saying it was not rebuilt for this release (accessibility lead,
  2026-12-28: the small "v2.19.0" tag is easy to miss).
- [ ] The release workflow's Mac job gives up after 15 minutes without a runner (twice for 2.20.0); a
  `macos-15` capacity shortage, not our build. Re-run it (`gh run rerun <id> --failed`) before touching
  the download page.
- [ ] Delete the demo leftovers after 2.20.0 has run a day: `/opt/accessible-trader-demo*`,
  `/etc/accessible-trader-demo.env` and `-demo-staging.env`, `/etc/nginx/snippets/demo-app-proxy.conf`.
- [ ] Cody, signed in before the deploy: still signed in at `/terminal/`; a private window opens Bitcoin
  with the greeting (DEPLOY.md step 11's browser checks, not run by me: no screen reader here).
- [x] Heard (Cody 2026-12-28: "I have done the remaining listening tests for 2.20"): the first-visit greeting (one sentence after load, focus on the chart; does the
  chart's focus announcement cut it off?), a reload (focus on the chart, no double speech), F12 > General >
  Account as a guest and signed in, the "guest chart is full" sign-in page, `PROV coinbase` in the Go
  bar on the website.

Not verified:
- [x] The status line wraps (Cody 2026-12-27, branch `small-220`): checked in Chromium at 1280x800
  (two lines) and 390x844 (five lines, the chart gives up the room). Not seen by Cody. The website
  screenshot of the first visit (`att-website-prep/2.20.0/screenshots/01`) shows the old BTCUSDT
  chart and the cut-off line: retake it.
- Load: 40 guests at once was not tried. Chart bars are now shared and warmed (`SharedBarCache`,
  `HostedBarWarmer`, 2026-12-26) and Twelve Data chart fetches hold to one server-wide budget, so
  many visitors on the same charts cost the venues little. Still open: memory per circuit (not
  measured); Twelve Data symbol search and lists still count per visitor; the daily 800 cap is not
  tracked; no per-visitor limit on venue requests beyond nginx's 10 connections per IP and the
  app's 200 requests per 10 s.
- A guest who signs in starts on the account's setup; the guest's setup is not carried over (by
  design, not asked of Cody).
- Done 2026-12-26 (not heard): the demo head is removed, and a first visit opens Crypto, Bitstamp,
  1d, loaded, in every mode (a saved session still wins). Cody 2026-12-27: BTC/USD, named so
  (branch `small-220`): "Opened BTC USD on Bitstamp, daily chart." Not heard.

Pine Script on the website (Cody 2026-12-27: in 2.20, guests too, with the limits he accepted; built on
branch `pine-web`, not pushed, not deployed, not heard). See CHANGES. Done: TradingView's limits with
spoken errors (500 ms of processor time a bar, 40 different requests, 64 plot counts, 1,000,000
characters of text, 50,000 map pairs, 10,000 polyline points, too-big matrix products refused), 128 MB
a script, counted, on the desktop too; the shared turns (6 history runs at once, one per visitor, round
in turn, 20 history runs a minute per script (Cody 2026-12-28: "Pine limit is fine"), live updates never wait); 50 saved, 200 KB each, 5
running per visitor; `Pine:Enabled` and the memory watchdog (`Pine:PauseAboveMb`), all live from
`Hosted:LiveSettingsFile`; guests' scripts kept for the visit only; the Pine-only dialog and toolbar
button; Strategies, API Keys and the AI analyst say they are not on the website. Requests from a
script go through `DataService`, so on the website they use the shared bar cache. C# never runs on the
website.
Full Release run 2026-12-27 after the guard fixes: 16788 of 16789; the one failure, `ReconnectingWebSocketBehaviourTests.A_ping_that_gets_through_resets_the_count`, hit its 20 s limit under load, is untouched by this branch, and passed 5 of 5 alone in Release.
- [ ] Deploy step 3a (live settings file) and 3b (swap file) in `DEPLOY.md`, at the release.
- [x] Heard (Cody 2026-12-28: "I have done the remaining listening tests for 2.20"): the Pine Script indicators window as a guest and signed in, the guest note and the
  one-time sentence on the first add, Alt+S on the website, and a "Waiting for the server" sentence.
- [x] Load test and memory per visitor: 10 visitors on a local hosted server added 65 MB (88 MB after
  settling), about 9 MB each, so `Accounts:MaxGuests` stays 40; memory is not what limits it.
- [x] A paste of 16 KB or more dropped the connection, desktop and website (SignalR's 32 KB default, the
  text sent twice); the hub now takes 1 MB. 16, 40, 199 and 250 KB checked by hand.
- [x] Checked by hand on a local hosted server: the window, a guest's first add, the off switch live
  (adding refused while paused, back on without a restart, a timeframe change says the pause), turns
  ("Waiting for the server: 2 scripts ahead of yours." with one slot), and a reload while paused (said
  nothing, and a guest's reload lost the script its chart named: both fixed, see CHANGES).
- [x] Sabotage of the follow-ups (Debug): 7 of 7 red (the pause after a resume: never, on any chart, not
  marked said, not appended; a guest's scripts, libraries and strategies not written). Release, all 85
  website mutations: 78 red (one by hanging), 4 no longer apply (the code moved: `pool-turn-not-counted`
  is covered by its newer spelling, and the three "a guest's scripts are written" mutations by their
  inverses above), and 3 survived. Two are judged equivalent: `pool-jumps-own-queue` (a visitor has one
  run at a time, so their own queue never has two to reorder) and `modal-close-id-follows-tab` (the
  website can no longer be on the C# tab). The third, `ui-website-cs-request`, was real: opened by the Go
  bar's C# request, the website window had no panel in charge, so Close lost typed edits without asking.
  The code was right; a new test pins it (red in Debug and Release).

Not verified:
- The rate is per script per visitor (20 history runs a minute for each script), not 20 for the
  whole account as proposed, so a chart of five scripts can change timeframe as often as a chart of
  one. Cody to confirm.
- Restoring a saved layout is not held to 5 running Pine scripts; only adding one is.
- 128 MB a script is my choice (TradingView does not publish its own); the watchdog's 8 GB is a
  guess for a 23 GB server and should be set from the load test.
- `MaxSaved`, `MaxScriptKb` and `MaxRunning` apply to pages opened after a change, not to open pages.
- The Check button compiles a script of any size, with no rate (only adding and changing are limited).
  Compiling is quick, but a visitor could send many large scripts; watch the journal.
- The source field sends the whole script to the server on every keystroke (`oninput`), so typing in a
  200 KB script on the website is heavy on the connection. Pasting is one message.
- While paused, only the chart in front of the visitor says so when it comes back; a background tab's
  script says it when that tab is opened, if a minute has passed.

## Website markets section (Cody 2026-12-27: "write all of this down ... then begin building")

The plan and every decision: `docs/MARKETS_SITE_DESIGN.md`. The big picture of global conditions
front and centre, five market pages, an accessible calendar with an .ics feed, a credits page, and a
"Today in the markets" section on the home page; later a custom morning email. Branch `markets-site`.
Site files prepared in `Github/att-website-prep/markets/`; they go live only at a release.

- [x] Check each data source's reuse terms and endpoint (done 2026-12-27; verdicts in the design doc's
  Sources section). Not shown until permission: Chicago Fed NFCI, SNB SARON, BoJ TONA, Bitstamp.
  Never: S&P DJI, ICE, ISM, S&P Global PMIs, Conference Board LEI. Unclear: Kraken, OECD.
- [x] Core wording (2026-12-27): `MarketsWords`, `BigPictureWording` (three sentences; the third is
  the US curve's shape until the Chicago Fed agrees), `WhatChanged` (home page items by fixed
  priority). 22 tests, five sabotages red.
- [x] Core readers and the daily fetch (2026-12-27): `MacroReaders` (NY Fed, ECB, Bank of England,
  Bank of Canada, RBA, BIS bulk file, Treasury, Fed H.10) on recorded files; `MarketsSources` (each
  request, about 400 days back, with its credit line) and `MarketsFetcher` (one request at a time, a
  32 MB cap, a failed publisher keeps its previous figures). 13 tests, eight sabotages red. Every
  request was made once by hand on 2026-12-27 and every full file read (the Bank of England's address
  moved; the ECB deposit rate asks for its last 20 changes because it has rows only on changes).
  Unverified: the RBA and BIS full files through `MarketsFetcher` (read by the reader tests, not live).
- [x] The snapshot file, "Coming up" and staleness (2026-12-27): `MarketsSnapshotFile` (saved by a
  temporary file and a move; a damaged file reads as none; stale after two whole days, "Figures last
  updated <date>"), `CentralBankMeetings` (2027 decision days for the ECB, Bank of England, Bank of
  Japan, Bank of Canada, RBA and SNB from each bank's page; a time only where the page states it: the
  Bank of Canada 9:45 and the SNB 9:30) and `ComingUp` (the US seed's inflation, jobs and Fed with the
  other banks, soonest first). 9 tests, seven sabotages red. The People's Bank of China is left out
  (no published list; its date moves with Chinese holidays).
- [ ] **Before October 2027:** read the 2028 decision days into
  `Resources/MarketsBrief/central_bank_meetings.json` (and the Fed's into the US seed).
- [ ] **Cody:** ask the Chicago Fed, the SNB and the Bank of Japan for permission, and Bitstamp for
  its data licence. Nothing waits on these. (The EIA key: registered 2026-12-27.)
- [x] WebHost daily refresh, saved snapshot and `/terminal/api/markets` (2026-12-27): `MarketsBriefModel`
  (every word and table row the pages print: the three sentences, "What changed" over the newest day
  of figures, the next two events, the stale notice, one credit per publisher with its newest date,
  and the central bank, overnight and yield curve tables with no empty cell), `MarketsRefreshSchedule`
  (daily at 22:30 UTC, and at start when the saved fetch is older), `MarketsRefreshService` (a fetch
  in which every publisher failed is not kept, so the day and the stale notice stay true; retries in
  an hour) and `MarketsEndpoint` (hosted only, anonymous, 503 `available: false` before the first
  fetch). 12 tests, 14 sabotages red. **Deploy:** the fetch runs only with `Markets:Refresh=true` in
  the server's settings (so no test asks the publishers); add it at the release.
- [ ] "What changed" for a US release (its actual figure) is not built: the site has no source for the
  actual figures yet (the terminal's come from Kalshi and FRED keys). Decide with the calendar page.
- [ ] Site pages: home section, `/markets`, `/macro` (was `/big-picture`), `/calendar` + `.ics`, `/sources`, nav row;
  accessibility lead before and after. In progress in `Github/att-website-prep/markets/prototype/`:
  `/big-picture` (sections 1 to 4 and the dollar reviewed twice, no must-fix left; sections 5 and 6
  built 2026-12-27, reviewed before and after: no must-fix; both should-fixes done) and the home band "Today in
  the markets" (reviewed). `/markets` built with the market pages (below); the nav row is a deploy step. `/sources` built 2026-12-27;
  `/calendar` built 2026-12-27 with its `.ics` at `/terminal/api/markets/calendar.ics`; both await the
  lead's after review.
- [x] Home page's **Markets at a glance** and the new home order (2026-12-27, Cody approved the look):
  `MarketsGlance` (six cards, the change over the year in words, `Shape` and `MinSpan` for the
  sparkline), 15 tests, 32 sabotages red in Debug and Release; site files `markets-glance.php`,
  `markets-svg.php`, a new `home.php` and style.css sections 30 to 34 (`att-website-prep/markets/DEPLOY.md`
  step 4). Accessibility lead and data-visualization after reviews done, every finding applied (design
  doc, "After review of the home page and the cards").
- [x] **Big picture charts and Listen** (2026-12-27): `MarketsCharts` (oil, the yield gap, central
  bank rates), 13 tests, 28 sabotages red in Debug and Release; site files `markets-svg.php`
  (`att_mk_chart`, `att_mk_chart_table`), `markets-listen.js` and style.css section 35
  (`att-website-prep/markets/DEPLOY.md` step 4). Accessibility lead's after review: every major and
  minor finding applied or recorded (design doc, "After review of the big picture charts").
- [x] **Market icons and accents** (2026-12-27): `includes/markets-icons.php`, the market pages'
  heads, the `/markets` cards and Today's followed markets, style.css section 36; `check-icons.php`
  beside the prototype, 9 sabotages red. Accessibility lead's before and after reviews: pass, both
  minor notes applied or recorded (design doc, "One design system").
- [x] **Calendar page, data first** (2026-12-27): the weeks before "What these releases mean", the
  columns lined up down the page, long words wrap in their cells, a truthful empty-week sentence;
  `check-calendar-cells.mjs` beside the prototype (both measures shown to fail without their rule).
  Accessibility lead's before and after reviews: pass. Today for you and the account pages were built
  today with the shared look and their own reviews, so they need no separate pass.
- [ ] **Cody: Windows High Contrast check** of the big picture charts and the market icons. Forced colours were only
  emulated in Chrome here.
- [ ] **Cody's sighted friend** looks at the home page (Cody said yes 2026-12-27).
- [x] Deployed 2026-12-28: the nav reads Home, Features, Terminal, Download, Docs, FAQ, Create account,
  Sign in, and `site_name` is "Accessible Trader" (`site_settings` is key/value rows, so the script's column
  check skipped it; set by a guarded UPDATE).
- [ ] The calendar's Actual column after the app's seed date says "See the <publisher>": a figure feed
  the site may show (FRED's website terms not checked) would fill it.
- [ ] **Cody: screen reader check of the prototype** before the other pages copy its tables: how
  "€STR", "4.00% to 4.25%", "19:00 UTC" and the table headers are said; whether the caption said twice
  (the scroll wrapper and the table share it) grates; whether the yield sentences above the table feel
  repetitive.
- [x] **Site-wide focus outline** (2026-12-27, the DeepSeek review, merged): navy in the light
  theme, gold on the navy header, footer, CTA bands and skip link; every ring 6.18:1 or more,
  `check-focus-rings.mjs` beside the prototype (8 and 133 failures when sabotaged). Goes live with
  the release (DEPLOY.md step 4). Cody approved the navy ring in the light theme (2026-12-27).
- [x] **Home page at 320 px with 200% text scrolls sideways** (454 px in a 305 px window, WCAG
  1.4.10). Fixed 2026-12-28 without hiding overflow; `check-reflow.mjs` clears 13 pages, both
  themes, 100% and 200% text.
- [x] **Account emails' sender name** (Cody, 2026-12-27): stays "Accessible Trader", the domain's
  name. Cody 2026-12-28: the WEBSITE is "Accessible Trader" too (titles end "- Accessible
  Trader", the morning email page's home link says it); the software is "Accessible Trade
  Terminal".
- [ ] **Website rework, product first** (Cody approved every suggestion 2026-12-28; built in the
  prototype, reviewed by the accessibility lead): home page order, Global macro metrics, Latest
  company filings, `/macro` (301 from `/big-picture`), `/accessibility`, five feature groups,
  titles, the Listen hint. Waiting on:
  - **Cody's review** on the local preview before any push.
  - **support@accessibletrader.com is not a mailbox** (Cody 2026-12-28: "I don't have any email
    boxes set up for accessibletrader.com"). The statement now points to the contact form only. Still
    named in EDGAR's User-Agent (`MarketsFilings.UserAgent`; the SEC writes there before blocking) and
    `Accounts:SupportEmail`'s default (account emails, the forgot-password page). DECIDED (Cody
    2026-12-28: "email, use free forwarding"): **Cody sets up free forwarding** of
    support@accessibletrader.com to his inbox at the domain's host BEFORE the release (send a test
    mail to it); the address stays as it is in the code. Set up at NameSilo 2026-12-28, but the domain
    had NO MX record when checked (20:23 UTC, Google and Cloudflare resolvers, authoritative dnsowl):
    forwarding cannot work until NameSilo's forwarding MX records are in. **Works from 2026-12-28 22:33
    UTC** (all three NameSilo servers accept support@; Cody to send a test from a non-Gmail address).
    The statement can now name it again beside the contact form.
  - **The filings live**: never fetched for real (the day's one EDGAR request was the fixture).
    After the release's first hour, check five lines, each opening its filing, and that `type=10-Q`
    returns only 10-Qs (assumed, not seen).
  - Screen readers in the statement's testing list: DONE 2026-12-28 (Cody: "I test with NVDA, Orca,
    voiceover and talkback"); JAWS and Narrator are not named.
  - `layout.php`'s `<main role="main" aria-label="...">`: the role is redundant and the label
    repeats the title (accessibility lead, minor, every page; not changed here).
  - The statement's "Last reviewed" date and gaps list are kept by hand: update them when a gap
    closes (Windows High Contrast, the Canute and Dot Pad Linux drivers on a device).
- [ ] **Markets pages, the heading is the news** (Cody approved 2026-12-28; built in the prototype,
  see CHANGES): the `/markets` board, crypto summary and top ten, Fear and Greed, `/news` and the
  home page's Latest headlines, the forex dollar table, stock trading sessions, Bonds on the web
  chart. Waiting on:
  - The chart's providers: DECIDED by Cody 2026-12-28 ("until it gains traction it will be for
    personal use, so can we just use that 12 data data? the chart would be broken and useless
    otherwise"): the free Twelve Data key stays on the website chart, risk accepted. Accounts use the same key
    (Cody 2026-12-28: "just leave the accounts open to use that same 12 data. I think it is low risk."). CoinGecko's free
    plan (non-commercial) is taken as the same decision unless he says otherwise. Mempool and
    DefiLlama: terms unclear.
  - **The first live answers** (one request each, 2026-12-29 at the earliest; today's were used
    for the samples): CoinLore and alternative.me (the summary every ten minutes, keeps the old one
    on failure), the Fed and ECB feeds (hourly), FRED's five Treasury series on the hosted chart.
  - Heard (Cody 2026-12-28: "I have done the remaining listening tests for 2.20"): the home snapshot, `/crypto` and a market page's Latest news with H and 1 to 6.
    Still to ask: is Listen's second line better as a sine?
  - "What changed in the figures": moved to `/macro` when `/news` was retired (2026-12-28).
  - **Preview only, not a defect:** the home page's broad dollar index (120.00) and `/forex`'s
    (125.88) differ in the local preview because the sample generator makes up the macro figure;
    both read the same series in production.
  - **Unverified:** the 23/5 overnight session on holiday evenings (Nasdaq and NYSE Arca's own
    holiday lists not read); Treasury auctions in the bonds Coming up (not built).
  - **Later:** chart deep links (`/terminal/?market=&symbol=`) so each page's link opens that market;
    trading-style profiles; network figures if a publisher's terms allow them.
  - **Deploy:** `includes/news.php` and `includes/home-headlines.php` were retired the same day
    (below); `includes/markets-today.php` is gone; the server makes requests to `api.coinlore.net`,
    `api.alternative.me`, `www.federalreserve.gov` and `www.ecb.europa.eu` (only with
    `Markets:Refresh=true`).
- [ ] **Cody previews the markets site locally** before the release (asked 2026-12-27).
  - 2026-12-28 notes done (terminal wording, shorter Fear and Greed, credits to `/sources` + footer).
    "Terminal" everywhere: DONE 2026-12-28 (below).
- [ ] **Market snapshot, prices on `/stocks` and `/indices`, "terminal"** (Cody agreed 2026-12-28;
  built, see CHANGES and the design doc's "Market snapshot and terminal"). Waiting on:
  - **Cody's review** on the local preview (8154 visitor, 8157 signed in).
  - **The address** (Cody 2026-12-28: "keep /chart for backwards compatibility, if the stats show no
    use of that url we can get rid of it later"; then: "I want /terminal everywhere and yes you have
    it correct"). DECIDED: the terminal moves to `/terminal/` everywhere (path base, links, the
    site's pages, nginx, the 2.20.0 deploy guide) and `/chart/` keeps working by forwarding to it,
    dropped later if the stats show no use. BUILT 2026-12-28 (local main): the path base and emailed
    links are back to 2.19.0's `/terminal`; the site, nginx snippets, readiness and deploy guide in
    `att-website-prep` say `/terminal/`. Signed-in visitors stay signed in (both cookies are `Path=/`).
    After the release: watch the stats for `/chart/` and drop the forward when nobody uses it.
  - Which headlines: DECIDED 2026-12-28 (Cody: "use whichever ones fill the requirement"); built,
    see the next item.
  - **The first live Twelve Data answer:** DONE locally 2026-12-28 18:30 to 18:37 UTC with Cody's key
    (from his keys folder, env only, never printed), through `MarketsStocksFetcher` itself, 15 s apart:
    33 of 33 answered, SPY answered, every field the reader needs was there, and the summary read "2 of
    12 US companies are up", "0 of 4 US index funds are up", "All 6 commodity funds are down so far on
    28 December 2026" (the natural gas fund down 11.94%). Still to see on the server after the release:
    `/terminal/api/markets` has `stocks` with a `headline`, and the day's credits (34 a check).
  - **Twelve Data's terms:** the free plan is "internal non-display usage"; Cody accepted the risk.
    A paid plan if Twelve Data objects.
  - **Deploy:** `TWELVEDATA_APIKEY` in the terminal's env beside `Markets__Refresh=true`; delete
    `includes/markets.php`, `home-macro.php`, `home-filings.php` on the server; the nav script now
    only renames Chart to Terminal (DEPLOY.md steps 2, 4 and 5).
- [ ] **Latest news on every market page, `/stocks` companies, `/news` retired** (Cody 2026-12-28,
  built; CHANGES, design doc "Latest news on every market page"). Waiting on:
  - **Cody's review** on the local preview (8154, 8157): every market page's Latest news and the
    snapshot's one headline per market.
  - **Ask Cody:** MarketWatch's and CNBC's stories are kept only when they have the market's words;
    bonds has no bond-only feed (Fed, ECB, CNBC Finance); Yahoo's feeds point half their stories to
    other sites, which are dropped. Better feeds: Cody knows none (2026-12-28), closed.
  - **The terms risk** (accepted by Cody): CoinDesk, The Block, Decrypt, FXStreet, MarketWatch, CNBC
    and Yahoo do not clearly allow this on a commercial site; the excerpt goes beyond a headline. The
    `/sources` Twelve Data terms link (`twelvedata.com/terms`) was not opened here.
  - **The first live hourly check** after the release: `/terminal/api/markets` `newsByMarket` has six
    stories a market; 24 feeds a second apart. Each feed was read from ONE sample on 2026-12-28.
  - **Deploy:** delete `includes/news.php` and `includes/home-headlines.php` on the server.
- [ ] **Commodities page** (Cody 2026-12-28: "implement the commodities page"; built, CHANGES and
  the design doc's "Commodities page"). Waiting on:
  - Cody's review: DONE 2026-12-28 ("everything looks great now on the site").
  - Spot gold: BUILT 2026-12-28 (Cody: "Yes to one more 12 data check"; CHANGES), not heard. Silver
    stays a fund (SLV): the free plan refuses `XAG/USD` ("available starting with the Grow or Venture
    plan"). Still to see on the server: the first gold sentence from a real check.
  - **Twelve Data credits:** 34 a check (was 27); watch the day's total after the release.
  - The FXStreet split reads only the title, from one day's sample (2026-12-28): a gold story whose
    title says none of the words stays on `/forex`.
  - Not built: the EIA's weekly oil stocks report in Coming up; wheat, corn, soybeans and coffee each
    on their own (DBA is farm goods as one fund).
  - **Deploy:** `includes/commodities.php` and the edited prototype files (DEPLOY.md).
- [ ] **Members area: FILED by Cody 2026-12-28** ("file the members area away for now"). Talked over,
  nothing decided: accounts stay free; maybe a paid "Supporter" tier that never puts accessibility
  behind a paywall; ideas for members: Strategy Lab reports, an audio morning briefing, risk views of
  what you hold, shared models and workspaces, the AssetFeed sentiment, a community space, courses,
  early access to builds. Needs payments, tax and terms work first. Do not start until Cody brings it
  back.
- [ ] **2026-12-28, once per publisher:** the first live fetch of the BLS and Eurostat requests. The
  three Eurostat queries (`prc_hicp_minr`, `une_rt_m`, `namq_10_gdp`) have never been answered with
  figures here; if one reads no series, its rows say "Not available" (never a wrong figure) and the
  query needs fixing. Record each answer as a fixture in place of the hand-made one.
- [x] Big picture section 7's oil (2026-12-27): `eia-oil`, WTI and Brent, only with `Markets:EiaKey`;
  the key hidden in every error text; the site's heading becomes "The dollar and oil" with oil rows.
- [x] **2026-12-28:** the first live EIA answer (Cody's key, env only, never printed; the answer does not
  echo it): `MacroReaders.Eia` read 273 WTI and 274 Brent days, latest 22 December 2026 (WTI 86.64,
  Brent 93.05). Saved outside the repo; still to do: record it as `eia_spot.json` in place of the
  hand-made fixture, and re-read the EIA's reuse terms.
- [x] `Markets__EiaKey` is in the server's environment (2026-12-28); it does nothing until
  `Markets__Refresh=true`, which went on 2026-12-28 22:33 UTC.
- [ ] The Chicago Fed's index in section 6 if it agrees.
- [ ] The five market pages and the `/markets` hub: Core (`MarketsMarketPages`, `ecb-exr`) and the
  site files built 2026-12-27 in `att-website-prep/markets/prototype/` (`includes/market.php`, one
  file per market, `includes/markets.php`, the shared `markets-coming-up.php`). Rendered at 320 and
  1280 px and after-reviewed by the accessibility lead (fixes in the design doc, including the
  site-wide kicker gold, now 5.0:1). To do: on 2026-12-28 the first live `ecb-exr` answer (record it
  as the fixture in place of the hand-made one); Cody hears one page with his screen reader.
- [ ] Early closes (1:00 p.m. US Eastern) on the stocks and indices pages: not listed until a rule is
  checked against the New York Stock Exchange's own list.
- [x] Account pieces (Follow this market, Today for you, email settings): built 2026-12-27, see
  CHANGES. Not deployed, not heard.
- [ ] Cody hears the Follow button round trip (the focused notice) and /today with his screen reader.
- [ ] At the release: the account pages' navy links (auth.css, fixes a live contrast defect) go out
  with the WebHost; nothing to do on the PHP side.
- [ ] The email itself (stage 7). Choices recorded but not built: "major releases only", the big
  picture's countries, watchlist, paper account, filings, research, the sign-up question.
  The sender must keep two promises the email page already makes: with no section chosen, no email is
  sent ("If you choose none, no email is sent."); on a quiet day, "Send nothing" sends nothing.
- [x] **Cody:** the Brevo API key (added 2026-12-28; the postal address is set on the server).

## Manual and quickstart accuracy pass (Cody, 2026-12-24, after the updater)

- [x] Read `docs/USER_MANUAL.md` and `docs/QUICKSTART.md` against the code as it is now and fix what is out of date or missing (done 2026-12-24, see CHANGES). Original: the updater, every option in Settings, custom indicators (Pine Script and C#), strategies, and anything else that has changed. Cody: "make sure everything is current and accurate according to the current version of the codebase."

Left from the pass:
- [x] The ten unchecked items (Backtest tab, Alerts form, Monitoring and tray, Plugins, theme colours, Appearance preview, Pine colour words, profile pitches, quickstart mouse actions, pattern statistics) were checked and fixed on 2026-12-25; see CHANGES.
- [x] Custom Script refusal wording: the tab is gated and the message names custom scripts (2026-12-25). Not reachable before either: the Strategy Manager is desktop-only.
- [x] Tab rows, left from the 2026-12-25 roving tabindex fix: B3 done 2026-12-25 (the Dashboard's arrow path says the count, with the shown name; bUnit test added); B4 shown already handled by keyboard.js and guarded in Chromium (`TabRowHomeEndBrowserTests`). Still open from the final review (note N2): if the selected tab is ever not rendered, focus sits on tab 0 with no tab selected, and Home there does nothing, because `TablistNavigator.Target` reads -1 as 0. Not shown to be reachable. None of it heard by Cody on a real screen reader.
- [ ] The chart-pattern rate (8.1 to 9.2 percent) was measured before range detection; measure again if the manual should keep a number.
- [x] When 2.19 ships, check the manual's *Settings → Updates* section against what Cody heard. Cody, 2026-12-26: all of 2.19.0 heard; nothing reported wrong.

## Strategy design (2026-12-22): one system for builder, Pine and C#

Design is in `docs/STRATEGY_DESIGN.md` (status: design, before build). The two gap tests are done and skipped (step 1). The design and the accessibility review of the builder outline (section 14) are done (step 2). Cody accepted every recommendation in sections 12 and 14.9 on 2026-12-24. The golden trade fixtures are on main (25 cases). What is left: steps 4 to 6 (new orders and Pine `strategy.*`, the builder and Strategies window, the live broker). The outline model and migration of saved strategies are built and proven in `AccessibleTrader.Core/Strategies/Outline/` (nothing uses them yet). Step 5 piece 1 is done (2026-12-25): the model holds everything a saved strategy holds, every line reads as its sentence (`OutlineSentences`, signals named from the catalog by `SignalLineNames`, shared with today's builder), and Check names each problem by its place. Step 5 piece 2 is done (2026-12-25): the outline holds the other limits, limit/stop/stop-limit entries, exits on a condition or after N bars, reverse, its own ATR trail, percent of equity, several entries, pyramiding and fill rules, and `OutlineStrategy` runs it as orders (identical trades to today's path on all 18 builder golden cases). The engine half is done (2026-12-25, lane `outline-parity`, not pushed, not heard): `OutlineStrategy` warms higher time frames, publishes the five setup events, says the old sentences, and runs live; the factory gives it for a migrated strategy (registry, auto-loader, Suggestion and Auto go through the factory), and a not-migrated outline, script, edited copy or Lab variant keeps the old engine (Lab runs specs). Left for step 5: the Strategies window should show which engine each strategy runs on; outlines the old spec cannot hold are not reachable from the registry or auto-loader until the window or step 6 brings them; live suggestions cannot apply the fill-based limits. Three of Cody's answers are built (2026-12-25, merged to local main): the market's own clock for trading hours and the day of trades a day and daily loss (14.10 item 18), entries with no stop run with the two new Check problems (item 16), and the opposite side follows the run's reverse setting with the reverse exit kind removed (item 10). Daily loss and drawdown are the broker's risk limits (2026-12-25, lane `risk-limits`): reaching one closes everything; the daily loss counts the open trade, the drawdown counts closed equity only, as TradingView does. Step 5 piece 3 is done (2026-12-25, merged to local main): `strategies.json` is saved in the outline form (format 2) with the one-time `strategies.pre-outline.json` copy, `IOutlineLibrary`, and a lossless spec projection. Bundles (`.atstrat`) are unchanged; the bundle version field and exporting outlines the old spec cannot hold belong with the Strategies window. Until that window exists, a "Not migrated" strategy is invisible in the old Strategy Manager (saved, not lost); the window must show it. Still to build in step 5: the Strategies window; setup events, speech, higher-timeframe warm-up and the live path for `OutlineStrategy`. **Cody answered 2026-12-25: every recommendation accepted, all of step 5 ships in 2.19** (STRATEGY_DESIGN 14.11): the market's own clock for hours and the daily-loss day; daily loss and drawdown count the open trade and close everything, after checking TradingView's rule on a real run; entries with no stop run, Check needs some way out and a risk-sized entry needs a stop; the opposite side's signal follows the run's reverse setting and the reverse exit kind goes; save format and window in 2.19. For the window's accessibility review: a signal on another timeframe crossing a line on a third reads "Price close crosses above SMA (period 50), weekly on the daily chart", which is hard to follow; the " on the daily chart" wording is now used with or without a catalog (2026-12-25) but is still unreviewed; the limit, clock and percent-of-equity sentences now follow STRATEGY_DESIGN section 9 and 14.11 (done, not heard); reading and writing `strategies.json` in the new form, with the one-time `strategies.pre-outline.json` copy, is part of step 5. Small doc fix: the comments on `LogicOperator.Score` and `ConditionGroup.ScoreThreshold` say a missing threshold works as OR, but the evaluator uses "more than 0 points", which differs when a true signal is worth 0 points. **Risk limits (2026-12-25, lane `risk-limits`):** `strategy.risk.max_intraday_loss` and `max_drawdown` are built in the broker and Pine and agree with TradingView on every closed trade of eight probes (STRATEGY_DESIGN 7.2 items 21 to 23). The outline builder is wired (the daily loss on the run's clock). Left: tell Cody the drawdown counts closed equity only (TradingView's rule, not the open-loss count he accepted); run a drawdown probe that stops on a stop or target fill (only reversals at the open are proven); a probe for the zero-equity exit name and for percent sizing without a risk limit; `alert_message` sends nothing; the other `strategy.risk.*` calls (`allow_entry_in`, `max_cons_loss_days`, `max_intraday_filled_orders`, `max_position_size`) are still refused.

**Step 4 status, broker side (2026-12-24, on local main, not pushed, not heard):** done to the contract. The simulated broker takes stop-limit entries, pyramiding to the limit, one-fill reversal, per-entry exits (brackets, rungs, protective stops, distances from each entry's fill, trails with activation and offset, ATR trail), CloseOrder, CancelOrder, OCA Cancel and Reduce for entries, Cancel for exits, CloseAll, RiskToStop, FillOnBarClose, and the new TradeInfo fields (a closed trade is net of its share of the entry commission). `TradingViewFillModel` (path open, near extreme, far extreme, close) is chosen by `StrategyProperties.FillRules`; `Result` says which rules ran. C# script strategies implementing `IRunnableStrategy` compile and backtest through the runner. Gaps: `ExitOrder` has no `OcaType` (exit groups cancel only); the sandboxed worker pipe does not carry orders, so such scripts load on the in-process development path only; the causality probe does not check order streams; live pyramiding is still refused; `Lot.NoExitBar` is read only where the Terminal order of events already makes it dead, and `leg.TrailBest = leg.Activation` (vs the entry price) cannot differ because TrailBest is maxed with a high that already reached the activation (both are equivalent sabotage survivors). Percent-of-equity sizing uses realized equity, not open profit: unverified against TradingView. Pine side (2026-12-24): `strategy.*` runs on this broker end to end (pyramiding, brackets and trails in ticks, stop-limit, OCA cancel and reduce, exits waiting on an entry, both fill rule sets, the commission kinds, close by entry id), and `StrategyLab pine-strategy --rules tradingview` uses the TradingView fill model. Two defects found by running the conformance scripts and fixed: `syminfo.mintick` was na (so `x / syminfo.mintick` dropped the argument) and a trail given again every bar started over. An ATR trail or a stop moved after a target, given again by id, did start over the same way; fixed 2026-12-25 (`KeepEarnedStop`, see CHANGES). Left for step 4: compare against Cody's TradingView trade lists (below). Then step 5 (builder and Strategies window).
**Step 3 status (2026-12-24, on local main, not pushed, not heard):** done. Runner, simulated broker, adapter; gap B (`OnOrderFilled` called, backtest and live); gap A (resting limit and stop entries, a limit fills on touch with commission only); live refuses Auto for a pyramiding limit above 1; the two gates and the same-side choice on the runner; every result says live stops are sent at bar close. Three golden cases moved on purpose (`plain_limit_order`, `sizer_kelly`, `sizer_risk_percent`, all gap A) and were regenerated after Cody said yes. Left open: a protective stop or target that fires at the venue (`StopHitEvent`, `TakeProfitHitEvent`) does not reach `OnOrderFilled`; the order-owner map is in memory only, so a fill after a restart is not routed; managed-exit fill timing per venue is untested. Live does not go through the runner yet (no gates there, same-side stays re-arm); that is step 6. The higher-timeframe defect in `ConditionEvaluator` is fixed (2026-12-24, its own change, see CHANGES); no Lab number moved. Next: step 4 (C# orders, then Pine `strategy.*`). Pine lane (2026-12-24, not pushed): declaration to properties, `strategy.*` orders and reads on `IStrategyContext`, `PineStrategy` as `IRunnableStrategy`, and `StrategyLab pine-strategy` are built and tested, and every other `strategy.*` name is refused by name; TradingView fill rules and the broker-side features are still open. Open, not scheduled: the Strategy Lab has no timeframe service, so a spec with a higher-timeframe leaf is false in every Lab run; a service that builds the higher timeframe from the Lab's own snapshot would let the Lab test them.

**Strategies window (2026-12-25, shipped in 2.19.0; heard, Cody 2026-12-25 "strategies modal works good" and 2026-12-26 all of 2.19.0):** stages A, B and C are built (see CHANGES). The outline sentences' section 9 wording ("on the daily chart" suffix, clock without a leading zero, daily loss and drawdown sentences) was done in 1fd06db0 (2026-12-25, see CHANGES); Export is built. The accessibility review fixes M1 to M5 and the other S items are in (CHANGES). The Pine strategy list and backtest on the Pine Script tab, and S7 (a wrong field marked invalid, described by the error and focused), are done in tests (2026-12-26, local main, CHANGES), not heard. To hear: paste a Pine strategy on the Pine Script tab (Alt+S), Save it, Run backtest on a chart and hear the one sentence; arrow the saved list; edit and choose another to hear the unsaved question; Delete; in a Builder form, type a letter into a number field and Apply. Not built: running a Pine strategy live (paper or broker), which is step 6.

## Cody to do

### AssetFeed plugin in the terminal (2026-12-24)
- [x] Cody: rebuild and restart, then load an AssetFeed chart. Done 2026-12-24: "it seems to work good now".
- [x] Listed in the manual (Settings, Plugins) for 2.19.0, Cody 2026-12-25 ("include that"). v0.1.0 was read
  against the three fixes asked for on issue #3 (all in); its DLL hash matches its release notes and Cody's copy.
- [x] Angelina asked how to say which day the talk was from. Declined by Cody 2026-12-26: the bar's date is
  already read, and a plugin should not override the user's own date and time format, so no `{date}` token.
  Posted on issue #3 the same day. Her README still says word labels are not read aloud; that was fixed in 2.18.0.
- [x] A plugin's own reason for an empty chart is heard on the first load (2026-12-26, local main, CHANGES). Was
  "No data for ... The chart is empty." only. Shown by a test before the fix, not with AssetFeed itself.
- [ ] Hear it: an AssetFeed chart with no key should say "No data for AEP from AssetFeed: <its reason>. The chart
  is empty." Only if AssetFeed reports the reason on its error stream; if it throws instead, the terminal still
  says "Failed to load data ... Please check connection." (not changed).
- [x] Doc fix: `IndicatorMetadata.SpeechTemplate` no longer claims a `{date}` token (2026-12-26).

### Strategy step 4: TradingView trade lists (built 2026-12-24)

- [x] TradingView trade lists for the five scripts: captured by Claude on 2026-12-25 from the Strategy Tester's report in Cody's TradingView session (no CSV export or reader needed), with the 6537 bars TradingView used. Compared trade by trade: six TradingView rules were wrong or missing and are fixed; every closed trade but one now agrees on every field (see CHANGES and each fixture folder's `comparison.txt`). Raw TradingView data stays in `strategy-lab-data/pine-bank/conformance/` (gitignored).
- [x] Script 3, trade 263 (2026-12-25): TradingView keeps prices as 32-bit floats, so a stop within float precision of a whole tick sits on it. Found with probe p3 (2,256 of 2,257 same-bar trails); it also showed that a trail activates on the price rounded to the tick. All 290 trades of script 3 agree now.
- [x] The mirrors, probed 2026-12-25 (p3 long and short trails, p4 reversals with `close_all`): the short's trail was right except for the float rule; the reversal commission was WRONG (one order of closing plus opening quantity, split across both), `close_all`'s label was wrong ("Close position order"), and a `close_all` beside a reversing entry does nothing there. All fixed; every closed trade of the four probes agrees.
- [ ] Not settled: whether the float closeness is relative or a fixed part of a tick (only tick 1 at BTC prices was probed); a `close_all` beside a same-side entry. A probe on a symbol with tick 0.01 would settle the first.
- [x] A rerunnable conformance test (2026-12-25): the TradingView bars cannot be committed, so a Bitstamp snapshot (5 bars differ from TradingView's, listed in CHANGES) plus our own closed-trade lists guard the five scripts: `PineStrategyBitstampRegressionTests`. The lists are ours, so it catches change, not error.

### Pine phase 12: strategy statistics (built 2026-12-26, local main, not pushed, not heard)

- [x] The rest of `strategy.*`'s values (statistics, trade percents, run-up and drawdown, liquidation price, `default_entry_qty`) and six backtest rules found on the way (`close_entries_rule`, sizing with a percent commission, a modified entry, pyramiding when given, the mark on the tick, closes for entries not yet filled). Probes s1, s2 and p5 agree with TradingView on every bar and every closed trade but one label (CHANGES, STRATEGY_DESIGN 7.2 items 24 to 31).
- [ ] To hear: a Pine strategy that plots `strategy.max_drawdown` and `strategy.closedtrades.max_runup(strategy.closedtrades - 1)`, backtested on the Pine Script tab. Nothing new is spoken; the plots are read like any other.
- [x] Decided by Cody 2026-12-27, built on branch `small-220`: under TradingView's rules the Results' "Max drawdown" is TradingView's (`strategy.max_drawdown_percent`, then the amount), said "as TradingView measures it"; terminal rules keep the terminal's. One number per run. To hear: any Pine strategy backtested under each fill rule. A Builder backtest sized from notional equity says "Trades were sized from the strategy's own account size, 10,000, not from Starting Capital." under its Results (to hear too).
- [x] Sabotage of the `small-220` guards, Debug and Release (2026-12-27): 19 mutations, all red in both, each restored by copy and diffed clean, baseline 74/74 after each run. Drawdown: TV override dropped, amount dropped, summary without "as TradingView measures it", summary ignoring the rules, Results label back to the old one. Sizing: always null, ignores percent of equity, spec ignores the account, coordinator never sets it, Results line dropped. First visit: symbol back to BTC/USDT, loose symbol match. Status line: fixed height, nowrap, overflow hidden, no min-width, no word break, ellipsis. Also fixed a flake in `GuestStartupNoticeTests` (a persistence test running alongside filled the process-wide quarantine reports, so startup's settings-file warning landed in the spy bus; red 3 runs in 4 on a wide filter, green 4 in 4 after); its narrowed check still goes red, Debug and Release, when startup says the greeting itself. Seen once, not fixed, not ours: `StrategiesWindowReviewFixTests.M5_...` bUnit `UnknownEventHandlerIdException`.
- [x] Accessibility lead review of the `small-220` wording done 2026-12-27; fixes applied on the branch: drawdown value now "5.00 percent, or 50.00 in money", terminal label "Max drawdown, including open trades", sizing line "Trades were sized from the strategy's own account size, 10,000, not from Starting Capital." (manual explains notional equity), stale "BTC USDT" example in CHANGES, manual guest notice names the 2 hour clause, page height: shell 100dvh (100vh fallback) with the chart as the flexible child, guarded by `StatusLineFitsThePageBrowserTests` (page no taller than the window at 390x844 and 1280x800 with the greeting). Not seen by Cody.
- [x] Probed 2026-12-26 (p6, p7, p8a to p8e, fixtures 10 to 16): a modified entry larger than the position; a cash-per-contract commission in percent sizing; drawdown and run-up with an intrabar entry and `process_orders_on_close`. All agree now; seven rules fixed (CHANGES).
- [ ] Open: TradingView's `max_runup_percent` once the equity is below zero (p7 from 2025-02-10 08:00: 75.83 where ours keeps 52.31). Brute-force search over run-up, equity, peak and trough found no formula. A probe that falls below zero sooner and climbs back might show it.
- [ ] Not probed: a trade opening and closing at one open with slippage; whether exit limits round to their price or better as entry limits do; resting entries in a reversal sized when given; a flat position with an opposite entry waiting; s2's trade 395 names its reversal's two entries the other way round from TradingView (same numbers).
- [x] `strategy(currency=)` read, not converted (2026-12-26, see CHANGES), not heard: a Pine tab backtest notes when the chart's currency is known and differs, and the spoken sentence counts the notes ("1 note."). To hear: any published strategy with `currency = currency.USD` backtested on a MEXC USDT chart.
- [ ] Not built: converting a strategy's results to its `strategy(currency=)` (with `strategy.account_currency` giving that currency, as TradingView does; ours gives the chart's); `strategy.convert_to_account` and `convert_to_symbol`; `strategy.order`; the other `strategy.risk.*` calls. `closedtrades.first_index` is always 0 (the terminal keeps every trade, TradingView drops the oldest past 9,000).

### Custom indicators and C# startup (built 2026-12-22, in 2.19.0)

Cody, 2026-12-26: everything to hear in 2.19.0 has been heard. The listening items here are ticked; the checks that are not by ear stay open.

- [x] Hear the Custom indicators window with a screen reader: both tabs, the saved list, Open, New, Import, Export, Check, Save, Add to chart, Delete, View log, the unsaved question and the C# spoken results.
- [ ] Restart the app with a saved C# indicator on a chart and confirm it runs. The fix is tested through `IndicatorEngine.CalculateWithBandsAsync`, not with the app restarted.
- [ ] Check the native Mac app for C# compile and import; it was not tried.
- [x] Hear the C# Import question ("Only import code you trust. Import and run it?") and a close with unsaved text only on the other tab ("Closing: the C# tab has unsaved changes.", then the question naming the tab).
- [ ] Decide: should Delete also act on the indicator selected in the list, not only the open one? Now it says "Open an indicator from the list first.".
- [ ] Left from the accessibility review: focus stays on Confirm after a delete is confirmed (agreed earlier, revisit if it sounds wrong). Done 2026-12-25: first-letter type-ahead in the saved list; Escape in Set inputs was already tested to cancel only that dialog.
- [x] Hear the remaining Pine Script work from phase 7 and do the Pine restart check (see the Pine Script import item below).

- **The website's email list SENDS** (2026-12-28, see CHANGES): key, postal address and Brevo's
  authorised IPs are in; the 3 waiting signups got their confirmation emails; new signups get theirs at
  once. Left:
  1. Watch the 3 confirm (`php /home/debian/att-mail/newsletter.php status`); nobody else can press
     Confirm for them.
  2. Optional: the 10-minute retry timer (needs sudo, my install was refused): `sudo cp
     /home/debian/att-mail/systemd/att-mail-confirm.* /etc/systemd/system/`, `sudo systemctl
     daemon-reload`, `sudo systemctl enable --now att-mail-confirm.timer`. Only matters when a send fails
     (Brevo's cap, an outage); without it I run `confirm-pending` by hand.
  3. First issue: Cody writes it (Markdown, first line `Subject: ...`); I send a `test` to him, then
     `send ISSUE.md --confirm`.
  4. The sender name is still "Accessible Trade Terminal" (mailer default, `MAIL_FROM_NAME` in the site
     env overrides it); change it to "Accessible Trader" with the markets release's rename.
- **Screen-reader pass of the Windows setup** (NVDA or JAWS). The runner installs, upgrades and
  uninstalls it silently and checks every file; nobody has gone through its screens.

- **Try 2.19.0** (released 2026-12-25; the VPS runs the same build): the Windows setup or zip from
  the download page, or your local server after a restart. What is not yet heard is listed under
  "To hear". 2.19.0 is the first version with the updater; the first update it can install is the next release.
- **Downloads** (since 2026-11-28): `~/bin/att-downloads.sh` on the VPS prints GitHub's count per
  release file and the site's GoatCounter Download clicks. Subtract the one Linux test click from 11-28.
- **Look at the chart's two 2.15.0 fixes** (Cody's 2026-11-22 screenshot): the date under the mouse
  pointer no longer sits beside half a date ("Oc"), and Cipher A's symbols over the highest candles
  are drawn whole below the legend. Neither has been seen by Cody.
- **Look at the rest of the dialogs** (2026-11-21 layout pass, CHANGES; on the VPS since 13:37 UTC):
  Settings > Keyboard, the Levels report, and anything at a narrow window. The dashboard and tables:
  Cody, 11-21, "read better now".

## To hear (from 2.15.0 to 2.19.0)

**Cody, 2026-12-26: "everything by ear has been heard in 2.19".** Every listening item below is ticked. Still open, because they are not by ear: headline markers and day separators (drawn only, for a sighted helper), the 9-13 against TradingView, and the manual read as a newcomer. Work after 2.19.0 (Pine phases 8 to 11, the 2026-12-26 small batch) is on local main only and not heard.

Everything before this, from 2.13.1 to 2.14.1, Cody verified on 2026-11-21. On 2026-11-22 he heard the
settings ("looks good on the short text"), the Donate tab (its BNB Smart Chain row is now one with
Ethereum, Arbitrum and Base, as he asked), the 9-13 sequential ("reads good") and Cipher B's "9
components". Caveats for these are in CHANGES (2.15.0).

**Cody, 2026-11-28: "all of the hearing parts I've tested like cipher be os/ob levels set by hand".** Every
item below that is heard is ticked. Still open, because they are not heard: day separators (drawn only),
the 9-13 against TradingView (a side-by-side check), and the manual read as a newcomer.

**Cody, 2026-12-19: "the audio listen items have been heard and are fine".** That ticks the 2.17.0 speech
items below (the ladder, bars ago, forming signals, background looks, colours by name) and the mono error
sound (2058cbf6). His local server was then the 2026-12-13 build 2.17.0+2058cbf6, which has no plugin
trust, so that item stays open until he has run 2.18.0.

- [x] **Ctrl editing keys in text fields** (2026-12-22, branch `att-text-keys`, not merged). In the
  Custom Scripts panel's Pine source field: paste with Ctrl+V, select all with Ctrl+A, undo with Ctrl+Z,
  move by word with Ctrl+Left and Ctrl+Right, Ctrl+Home to the top. Then Add a script with `confirm=true`
  inputs, type a new value and press Enter: it should be added with the value you typed. Measured in
  headless Chromium only.
- [x] **The NEWS list after a restart** (2026-12-19, local main, not in 2.18.0). Let headlines come in
  for a few minutes, close the terminal, open it again, and type NEWS in the Go bar: what you had
  should still be there, including other symbols and filings, with the ones you heard not marked
  "not said". Up to 30 seconds of the newest can be lost if the terminal crashes rather than closes.
- [x] **Context menus and the theme editor's colours** (2026-12-19, local main, not in 2.18.0).
  Open the chart's context menu (Shift+F10 or the Applications key on the chart): it should say
  "Chart actions menu opened", and on Escape "Chart actions menu closed"; a drawing's menu says
  "Drawing actions menu". In the theme editor, each colour is now a list of named colours plus a hex
  field, like the Properties dialog; Tab should never land on the browser's own colour chooser.
  Settings options and search results no longer read "dash" (the theme list reads "Classic: familiar
  dark navy (default)").
- [ ] **Headline markers, for a sighted helper** (2026-12-19, local main, not in 2.18.0; rebuild and
  restart). On a stock chart with headlines (or a coin with a Finnhub key), each bar with a headline
  should have a small triangle under it near the bottom of the price pane: filled when a headline on
  it is important, hollow otherwise. Check it can be seen on your usual theme and on a light one, and
  that Settings, Appearance, "Draw headline markers" turns them off and says so. Nothing spoken changed.
- [x] **The focused chart's bar close names its chart** (2026-12-19, local main, not in 2.18.0; rebuild
  and restart your local server). With two or three tabs open on different timeframes, wait for a close
  on the tab you are on: it should start like the others, *"BTCUSDT 1h: close ... New bar: Open ..."*,
  each tab still its own sentence. On a Renko or point and figure tab: *"BTCUSDT 1h: new up brick, ..."*,
  and a growing point and figure column *"BTCUSDT 1h: X column, 6 boxes, ..."*. A Kagi line's turn
  (*"Kagi turns thick at ..."*) is NOT led: it is not a close, and background tabs do not say it.
- [x] **Settings, Plugins: trust one plugin at a time** (2026-12-19, in 2.18.0; restart
  your local server). Put any third-party `AccessibleTrader.Plugins.*.dll` (AssetFeed's, issue #3, once
  built) in your plugins folder and restart, with `ACCESSIBLETRADER_ALLOW_UNVERIFIED_PLUGINS` NOT set.
  Startup should say "1 plugin was not loaded because you have not trusted it: AssetFeed. To trust it,
  open Settings, Plugins tab." On that tab: does the warning read first and make sense; is the
  fingerprint row usable; Trust, then Confirm trust (focus should land on Stop trusting); the restart
  line; restart and check it loads and startup is quiet. Then set the variable once and check the
  warning at startup names what it let through. Left out, say if you want them: Escape does not cancel a
  pending trust (only the Cancel button does), and there is no log of trust changes beyond the list
  file itself.
- [x] **The ladder, one indicator at a time** (2026-12-02, in 2.17.0; restart your local server):
  narrate two or three indicators (say DBSI, Cipher A, Cipher B) and wait for a close. Each
  indicator's clauses should come together, in the order the chart lists them, and none dropped. A
  background tab's toast (window hidden, or browser closed) should stop at five items and say
  "And N more items."
- [x] **Bars ago** (2026-12-02): narrate Market Structure. A swing should say "Swing high ..., 5 bars
  ago on <date>" (however many bars), not just the date.
- [x] **Forming signals** (2026-12-02, off by default): Settings > Narration, "Narrate indicator
  signals as they form". With Cipher B under N on a 1-minute chart, a dot that stays 3 s should say
  "BTCUSDT 1h, Cipher B forming: ...", one that leaves "BTCUSDT 1h, ... gone.", and at the close
  "BTCUSDT 1h, ... did not confirm." for one that vanished (chart named first: Cody 12-02).
  Since 2026-12-07 every open tab speaks them, not only the focused one: leave a background tab
  with Cipher B under N and listen for "ETHUSDT 4h, Cipher B forming: ..." while on another tab.
  Switching tabs should no longer give a stray "gone" under the new tab's name.
  Cody 12-07 heard the 4h from the background; the 30m was silent because tabs not opened since
  the restart had no bars (fixed 12-07, not heard): after a restart, without visiting the 30m,
  listen for its forming lines, then find them in the Journal (Ctrl+Alt+Shift+J, Speech filter).
- [x] **Signal looks on background tabs and forming lines** (2026-12-02): with Settings > Speech
  "Describe how markers and lines are drawn" on, a background tab's close should end a signal
  with "Large red X." (or whatever it is), and a forming line too. Say whether 3 s is right and whether "gone" is wanted.
- [x] **Colours by name in Properties** (2026-12-03): Shift+F12 on the EMA 200, Appearance. Each
  colour is now a list of named colours (type a letter to jump: "o" for Orange) and a hex field
  after it, no colour window. Pick Orange, Save: the line should be orange, and with looks
  described a signal on it says "orange". Type "zz" in the hex field and Enter: it should say it is
  not a colour and change nothing. On a candle chart's Body, change Bearish Color alone: the red
  candles should change (they did not before). Not yet tried in Orca.
- [x] **Cipher B levels in speech** (2026-11-24, not in 2.15.0): set Trigger 1/2 to 60/-60, arrow the fast
  wave to a bar between -53 and -60. It should say the number alone; past -60, "oversold".
- [x] **Indicators update live** (2026-11-23, not in 2.15.0; restart the server on main first): leave
  a chart with Cipher B and an EMA open, arrow to the last bar of each, wait a minute while the price
  moves, arrow again. The values should have changed without switching tabs. CPU should stay calm on
  a busy market (passes are capped at four a second). Buy and Sell Volume (trades) should also grow
  live; that one was not probed. **Heard and confirmed, Cody 2026-11-28.**
- [x] **Invert the price pane, `I`** (2026-11-22, not in 2.15.0): press `I` on a chart. It should
  say "Price pane inverted..." and arrowing should sound a rising market FALLING in pitch, while the
  words still say the real prices and "up". An RSI pane below should sound as before. `I` again says
  "Price pane upright". Ctrl+Alt+Shift+Y (the chart layout) names it; switch tabs and back, it stays per tab; save and reopen
  the workspace, it comes back. A line or alert placed with the mouse on the inverted pane should
  land on the price you clicked. If a Dot Pad is ever connected, `I` should turn the candles over on the pins
  (the top half when candles are focused) and leave an indicator pane's half as it was. **Heard, Cody 2026-11-28:** "inverted price pane works." Pattern names stay the market's when inverted (his call, same day).
- [x] **Supertrend, ZigZag, Williams Fractals, Pivot Points High/Low** (2026-11-22, not in 2.15.0):
  add each from Alt+A, Overlays, on your BTC 4h chart and arrow along it. Supertrend should say
  "Supertrend up, support ..." and ping at each flip; ZigZag should say the leg ("falling leg, ...
  down 6.2%") and "still moving, not confirmed" on the last one; the fractal and pivot marks should
  say their price. Do the tones sit apart from Market Structure's on the same chart? **Heard, Cody 2026-11-28:** "the new indicators work good" (said of the new indicators together; the questions in this item were not answered one by one).
- [x] **Smart money overlays** (2026-11-23, not in 2.15.0): add Fair Value Gaps, Order Blocks,
  Liquidity and Premium and Discount from Alt+A, Overlays, on BTC 4h. Arrowing over a gap band
  should say "Open gap up, ... to ...", and a new gap should ping on its third bar. A sweep should
  say "Swept the high ..., closed back below". Premium and Discount's middle line should say
  "Equilibrium ..., price in premium". Six marker tones on one chart: can you tell them apart?
  In the strategy builder, none of them should be offered. **Heard, Cody 2026-11-28:** "the new indicators work good" (said of the new indicators together; the questions in this item were not answered one by one).
- [x] **Volume flow indicators** (2026-11-23, not in 2.15.0): add Cumulative Volume Delta, Klinger,
  Price Volume Trend and Relative Volume at Time from Alt+A, Volume, on BTC 1h or 4h. The delta
  should say "Volume delta plus ..., buyers ahead" and start again at zero each day; Klinger should
  ping when it crosses its signal; relative volume should sit near 1 most of the time and sound when
  it crosses 2. Are four more panes too many to arrow through, or should some share one? **Heard, Cody 2026-11-28:** "the new indicators work good" (said of the new indicators together; the questions in this item were not answered one by one).
- [x] **Live values at the bar close** (2026-11-23, not in 2.15.0): on a busy 1-minute chart with
  DBSI, let a few bars close while you arrow the newest ones, then switch tabs and back. The bars
  should read the same before and after. Your local server was 12 commits behind main; pull and
  restart it first, or you will hear the old bug.
- [x] **Your own overbought and oversold lines** (2026-11-24 and 11-26, not in 2.15.0): on Cipher B,
  set Trigger 1 and 2 to 60 and -60; a wave at -57 should say just the number, and one past -60
  "oversold". Then add RSI, move its overbought line to 80 in Properties, and turn narration on: a bar
  closing at 75 should say nothing about overbought, and one closing past 80 "RSI entered overbought".
- [x] **True buy and sell volume** (2026-11-23, not in 2.15.0): on MEXC BTCUSDT 1-minute, add Buy and
  Sell Volume (trades) and Volume Delta (trades) from Alt+A, Volume. The bars before you opened it are
  blank (the detail says since when); after a minute or two the new bars should say *"Buy ..., sell
  ...: buyers took N percent."* and the two should add up to the Volume pane's bar. Try MEXC futures
  too, and Bitstamp BTC/USD. Is a minute's wait before the first count acceptable? **Heard and confirmed, Cody 2026-11-28.**
- [ ] **Day separators** (2026-11-23, not in 2.15.0; for a sighted helper, nothing is spoken): Settings →
  Appearance → Draw day separators. On a 1-hour chart a dotted line should stand at each midnight on
  your clock, where the time axis changes date, in every pane; on a daily chart, none. Off again, gone.
- [x] **Auto Fib and auto trend lines** (2026-11-23, not in 2.15.0): add Auto Fib Retracement
  (Reference Level) and Auto Trend Lines (Overlays). Arrow near a Fib line or a trend line and hear
  "Near support at ..., Fib 61.8" or "..., trend line resistance"; hear the mark when a new swing
  redraws the Fibs and when a close breaks a trend line; read the detail (D) on each. Check that the
  lines start where the swing or second pivot became known, not back at the pivot itself. **Heard, Cody 2026-11-28:** "the new indicators work good" (said of the new indicators together; the questions in this item were not answered one by one).
- [x] **Session levels** (2026-11-23, not in 2.15.0): add Previous Day, Week and Month Levels and
  Session High, Low and Opening Range from Alt+A, Reference Level, on BTC 15m. Arrowing near
  yesterday's high should say "Near resistance at ..., previous day high"; the detail should give
  yesterday's high, low and close and where the close is; the opening range should appear 30 minutes
  into the UTC day. Try Session "New York" on a stock: nothing outside 9:30 to 16:00. **Heard, Cody 2026-11-28:** "the new indicators work good" (said of the new indicators together; the questions in this item were not answered one by one).
- [x] **Five trend overlays** (2026-11-23, not in 2.15.0): add the regression channel, Chande Kroll Stop,
  McGinley Dynamic, Envelopes and the ribbon from Alt+A, Overlays. The regression channel's detail
  should give the centre, slope, fit R and how many deviations the close is from the centre; the
  ribbon's should name its order from the top and where the close sits. Too much in one detail? **Heard, Cody 2026-11-28:** "the new indicators work good" (said of the new indicators together; the questions in this item were not answered one by one).
- [x] **Eight oscillators** (2026-11-23, not in 2.15.0): add Elder-Ray, Fisher, Coppock, KST, Relative
  Vigor, SMI Ergodic, Awesome and Accelerator from Alt+A, Oscillators. Elder-Ray's detail should say
  where the high and the low were against the average; Fisher should say "stretched high" past 1.5;
  the signal-line ones should ping on each cross. Can you tell the cross tones from the zero-line tone? **Heard, Cody 2026-11-28:** "the new indicators work good" (said of the new indicators together; the questions in this item were not answered one by one).
- [x] **Alerts on the chart they were set on** (2026-11-22, not in 2.15.0): your six BTCUSDT tabs,
  background monitoring on, a "price touches" alert set on the 4h tab at a price only the daily
  candle reaches. It should stay silent; one at a price the 4h candle reaches should fire once.
  Switch tabs back and forth with an RSI "crosses" alert set: nothing should fire. Old alerts with no
  timeframe still fire on every tab of their symbol; set them again. **Heard and confirmed, Cody 2026-11-28.**
- [x] **Volume on Heikin-Ashi** (2026-11-22): the two BTC 4h bars that sounded up but were said red
  should now sound down AND say "down", matching their red paint. Every pane below the price pane
  reads the market's candle; the price pane reads Heikin-Ashi.
- [x] **Indicators live on a busy market** (2026-11-22): Cipher B on your 15m chart, leave it a few
  minutes without switching tabs; the waves and money flow at the newest bar should keep changing
  with the price. Before this, every tick was cancelled by the next one while the price moved fast. **Heard and confirmed, Cody 2026-11-28** (the same check as "Indicators update live").
- [ ] **The 9-13 against TradingView** (it reads right, Cody 2026-11-22): put a community
  "Sequential" script on the same chart and compare where the 9s and 13s land; the 9s should match
  any of them, the 13s only one using the same published recycle. **Q:** should narration as a bar
  closes say "perfected" too (needs a template word)?
- [x] **Announce nearby levels while navigating** (Settings, Speech): off, no "Near resistance".
- [x] **The three workspace audit fixes** (2026-11-22): a stock or currency balance priced on a
  broker; the heatmap's history on an hour or day chart; a strategy saying a level source failed.
- [x] **Near support and resistance on every level** (pivots, Cipher A pivots, profile levels, your
  lines, price alerts), each named after the price.
- [x] **No candle pattern said unprompted on line-style charts.**
- [x] **"Marker" wording, the heatmap under Add Indicator.**
- [x] **The audit-tail fixes you can hear:** Shift+F12 with nothing focused; a tab key with nowhere
  to go (1 to 9 past the last tab, Delete on the only tab, Home on the first) in the tab bar, whose
  key handling has no test; Pulse's Alt+Shift+D on its first bars; a quick trade on a euro pair.
- [ ] **The manual:** read a chapter or two as a newcomer would; say what still assumes too much.
- [x] **Headlines from Finnhub only** (2026-11-22): with the Finnhub key, stock and
  coin stories still said; the Alpaca checkbox gone from Settings → Narration; the dossier's Recent
  news footnote names Finnhub alone.

Cody's decision (2026-11-22): **no Website button in the signed-in terminal.** Clicking Chart on the
website opens the terminal without the site's navigation; he passed on adding a way back.

Open questions from Cody's seven notes (2026-11-22):

- ~~**Arrowing after Home or End**~~: **answered by Cody 2026-11-26**: keep it; Home and End read
  only the component in focus, not the whole bar. Nothing to change.
- ~~**The Strategy Lab:** offer its exported strategy list (a JSON) as a download, or leave it in the
  repository only?~~ **Answered by Cody 2026-11-26: repository only**, and take it off the website
  (prepared, see the Website item; it goes out with the release). On shipping the useful strategies
  in the terminal: the catalogue was checked. One spec is control-tested (the trend baseline,
  whose own verdict is that its specific numbers carry no information), and two live ones have a
  plain walk-forward. Cody 2026-11-26: don't ship them (the 2026-08-01 policy stands).
- **Phones:** to try Android, a CI job building an APK (not built yet); for iOS, a Mac with Xcode and
  an Apple ID (a free one installs for 7 days; TestFlight needs the paid developer program). Until
  then, phones use the web version.

Open questions kept from the heard items:

- **Headlines Q:** is the importance table right for EDGAR filings (should a Form 4 insider trade be
  medium for a held stock?) and for the wire (plain "declares quarterly dividend" moved from medium to
  low; is a minute per symbol the right cap)? Too many Finnhub stories per event (twelve on one AMD
  short-seller report on 2026-11-20)? If so, a per-symbol cap per quarter hour, or Medium and up only.
  Should a first look at a stock also say a filing from the last 15 minutes rather than 5?
- **Unusual moves Q:** the 46-bar median and the 5x line are my choice, not tuned on data.
- **Morning brief:** with market events off it falls back to the important ones (my choice).
- **Chart types Q:** is a brick's direction right in the type slot? Line break reads as "Block".
- **Unchecked by anyone:** the Dot Pad's pulse line (no Dot Pad here; Grade 2 may make an item longer
  or shorter than the 20 cells); slash for the Go bar on a German keyboard (Shift+7); the new keys
  (`,` `.` `'`) with a screen reader on a real browser other than Chromium.

## News desk: what is left

- [ ] **SHELVED (Cody, 2026-11-21: "shelve the headline notification for later"): market events and
  headlines while the browser is closed.** Countdowns, read-outs, watched events and headlines are said
  only while a session is open, and Alt+U does not record a market event released with the browser
  closed. It needs ONE process-wide owner, as `LocalBackgroundMonitor` and `CircuitAlertCoverage` are for
  alerts: with a plain second subscriber, a closed tab's circuit (alive about three minutes) and the
  headless session would both speak it, and the bell would ring twice. Not to be started until Cody
  brings it back.
- [ ] **Measure Finnhub's listing delay** (a story's `datetime` to the moment it is listed) during US
  weekday hours; the 2026-11-20 recorder ran after the close.
- [ ] **Unchecked**: class shares (BRK.B) in EDGAR and Finnhub; foreign listings' (20-F) company names.
  Finnhub is polled per window (each at most 15 a minute of the key's 60).
- [ ] **The stored US release dates end in December 2027** (refreshed 2026-12-19; last CPI 10 Dec,
  jobs 3 Dec, PPI 15 Dec, GDP 22 Dec). The 2027 dates are the BLS and BEA published schedules, because
  FRED listed nothing after 23 December 2026 that day; the agencies sometimes move a date (a shutdown
  did in 2025), and only a FRED key corrects that in the app. Refresh with
  `scripts/build_market_events_seed.py` (inputs in `strategy-lab-data/events-seed-input/`, the 2027
  dates in its `schedule_2027.json`) for the next release after the figures move on, and before 2028
  with the 2028 schedules.
- [ ] **Never run end to end against the live services from the app**: EDGAR's poller (parsers pinned
  by real captures), Finnhub earnings (shapes checked live), FRED (no network where it was built),
  Kalshi (fixtures are real responses).
- [ ] **Earnings**: no countdown for a coming report (Finnhub gives a day and a session, not a minute);
  dividends and splits not built; how soon Finnhub fills in the actuals after a report is not measured.
- [ ] **Token unlocks: blocked.** DefiLlama's unlocks API now wants its paid plan (2026-11-18); needs a
  paid source or Cody's decision.
- [ ] **CryptoPanic**: only if crypto news proves thin (Finnhub's crypto list is Cointelegraph and
  CoinDesk, about 90 stories over two days). If added: the credit goes in the user manual, never in
  speech, and check its terms first.
- [ ] **Companies' own press releases (RSS)**: assessed, not needed now; the releases that move a stock
  are 8-Ks, which EDGAR gives within a minute. Revisit only if Finnhub's listing delay proves long.

## Found by the website screenshots (2026-11-21)

Seen in the HEAD build shot on the VPS (an isolated copy on port 5199, Chromium, 1280x760). Each one is
what the screen showed; why is not yet proven unless it says so.

Fixed 2026-11-21 (CHANGES, "every dialog laid out again"): the "Data link: HistoricalFilling" line, the
positions table's one-letter columns, the half-empty Renko first view, the paper banner's emoji box.

Seen in the second shoot (c51a402f) and answered by Cody, 2026-11-21: Renko's wide right margin with
few bricks, the ticket's clipped lists, the narrow Find box and the release dates ending in July are
fixed (CHANGES, "Renko's narrow margin"). The symbols drawn as text (⚙ ⚠ ✔ ✕) stay: "text symbols are
ok / already known". The hosted terminal's Compile button failing (no bwrap on the server) is not
needed: "don't worry about the custom scripts on the hosted vps".

- [ ] **Dialogs in other browsers**: the 2026-11-21 layout pass measured Chromium only. Check Firefox,
  the Windows desktop app's WebView2 and a real phone.

## Asked for, not built yet

- [ ] **Try the Linux Dot Pad driver on a device** (built 2026-11-28, see CHANGES; never tried). When
  the Dot Pad X arrives: stop BRLTTY (`sudo systemctl stop brltty`) or tell it to leave the Dot Pad
  alone, plug the Dot Pad in, start the app in Full mode, open a chart and press F4. If nothing comes,
  `dotpad.log` says which ports were found and why each was refused. Without a device,
  `tools/DotPadSimulator` (no flag) serves a virtual one: start the app with the port it prints in
  `ATT_DOTPAD_PORT`. To find out on the device: does it answer the board-information request, which
  layout it reports, whether keys come on press or release, and whether the strip's text reads right.
  Also: ask Dot Inc for the protocol document and whether the X speaks the same one; move the Windows
  SDK from 3.0.0 to their 3.0.3; grade 2 on the strip (liblouis); Bluetooth; macOS.
- [ ] **Try the Linux Canute 360 driver on a device** (built 2026-11-28, see CHANGES; never tried;
  no one here has a Canute). Same steps as the Dot Pad: stop BRLTTY, plug it in (it should appear as
  `/dev/ttyACM*`), Full mode, F4; `dotpad.log` lines start "Canute:". Without one,
  `tools/DotPadSimulator --device canute` serves a virtual Canute for `ATT_CANUTE_PORT`. To find out on
  a device: does it answer the probe, does a row that is new since a reset really need no wait (BRLTTY
  assumes so and so do we), and are the keys reported as BRLTTY's bit numbers say.
  **For Cody to decide (my provisional choices, built that way):** (1) the keys: Back and Forward pan,
  line keys 1 to 4 are F1 to F4, Refresh redraws everything, Help, Menu and line keys 5 to 9 do nothing;
  (2) line 9 as the text strip (the chart gets lines 1 to 8), or the whole nine lines for the chart and
  no strip; (3) rows go out top first, as BRLTTY sends them, so a strip change waits behind a chart
  redraw (up to about ten seconds); sending line 9 first would keep the value current while the chart
  catches up. APH Monarch: not possible from public sources (BRLTTY has no driver for it).
- [ ] **Show the Settings Braille tab on the local Linux web host.** It is hidden in every browser
  (`SettingsModal.SettingsTabs`, `SettingsRegistry.IsAvailable("s-braille-enabled")`) because a Dot Pad
  could never be on the server's machine; with the Linux driver it can be, in Full mode, so F4 is
  today the only switch there. A UI change: needs the accessibility lead's review. Not started.
- [ ] **Request remote assistance** and **Shared charts**: being built, see the section near the top,
  "Shared charts and remote assistance".
- [x] **Invert chart on `I`**: built 2026-11-22, see CHANGES and "To hear". Left out on purpose:
  the picture the AI analyst is sent stays upright (it is read as the market, not as the screen);
  templates do not carry it (it is a way of looking at one tab, not a
  layout); the status line does not name it (it does not name log scale either). Chart pattern names do not turn over with it (Cody 2026-11-28, "leave patterns as they are"): the formation drawings flip with the pane, the names stay the market's. A whole-chart "mirror the market" mode was offered and declined the same day; not to be filed. The braille chart turns over
  too (Cody 2026-11-23: "Yes, the braille chart should also invert"), built the same day.
- [x] **A larger indicator library** (all six groups built 2026-11-22 and 11-23, heard by Cody
  2026-11-28: "the new indicators work good"; shipped in 2.16.0) (Cody, 2026-11-22: "I really want to expand our indicator library
  and make it super robust"; then "work through these, adding all of the ones you listed to the
  inventory that are missing", and for SMC "test and report on the value provided"). Each group is
  checked against the suite first so nothing is added twice. We have about 50 classic studies (Skender) and 30 of our own. The gaps
  against TradingView's built-ins, in the order proposed (most useful read aloud first):
  1. ~~**Supertrend**, **ZigZag**, **Williams Fractals**, **Pivot Points High/Low**~~: **built
     2026-11-22** (see CHANGES); not heard, not in the demo allow-list yet.
  2. ~~**Smart money concepts**: fair value gaps, order blocks, equal highs/lows, liquidity sweeps,
     premium/discount~~: **built and graded 2026-11-23** (see CHANGES, `docs/archive/SMC_FINDINGS.md`).
     No information in any of the five concepts or three classes. In crypto, sweeps were followed by
     continuation and premium beat discount. On the chart, withheld from the strategy builder; not
     heard.
  3. ~~**Volume and order-flow**: Volume Delta / CVD, Klinger, Price Volume Trend, Net Volume,
     Relative Volume at Time~~: **built 2026-11-23** (see CHANGES), except **Net Volume**. The bars
     carry no buy/sell split, so per bar it would be the Volume pane's up/down bars again. CVD signs
     each bar by its candle. A **true trade-side delta** from MEXC's deals stream (taker buys minus
     sells) would exist only from when the chart was opened, with no history behind it. It is a
     separate feature. Cody 2026-11-23: build it only if it serves every exchange, not one.
     **Built for MEXC, Bitstamp, Kraken spot and futures, Coinbase, Gemini, Hyperliquid and Binance spot
     and futures 2026-11-23** (Buy and Sell Volume (trades), Volume Delta (trades); see CHANGES), each
     checked live against its candles; Binance futures runs a little short (why unknown). **Binance futures user-data socket** (fills)
     still opens on `/ws/`: unchecked whether Binance moved it like the klines (needs a real key; see
     CHANGES "Binance futures charts update live again"). Stocks and forex feeds carry no side. **Net Volume
     declined by Cody** 2026-11-23 ("no net volume or woodies cci").
  4. **Trend/oscillators**: ~~Elder-Ray, Fisher Transform, Coppock, Know Sure Thing, Relative Vigor,
     SMI Ergodic, Awesome/Accelerator Oscillator, Bull Bear Power~~: **built 2026-11-23** (see
     CHANGES). Bull Bear Power is Elder-Ray's third line. **Woodies CCI not built**: it is CCI 14 and
     CCI 6, which the existing CCI draws twice; **declined by Cody** 2026-11-23. ~~Linear Regression channel and slope (with the Least
     Squares MA as its centre line), Chande Kroll Stop, McGinley Dynamic, Envelopes, Moving Average
     Ribbon~~: **built 2026-11-23** (see CHANGES). McGinley is capped where TradingView's formula diverges.
  5. **Session and time tools**: ~~session high/low and opening range, previous day/week/month
     high-low-close~~: **built 2026-11-23** (see CHANGES), each a level the "Near resistance" speech
     names. ~~Day separators~~: **built 2026-11-23** as Cody asked ("a visual toggle with a default
     of off"): Settings → Appearance → Draw day separators (see CHANGES).
  6. ~~**Auto patterns**: auto Fibonacci retracement from the last swing, auto trend lines~~:
     **built 2026-11-23** (see CHANGES), each line a level the "Near resistance" speech names. **Chart
     pattern recognition was already there**: `ChartFormationLayer` draws the formations
     `ChartPatternDetector` finds (Settings → Appearance, off by default), and they are spoken
     (Settings → General → Describe chart patterns), so nothing new was added for it.
  Every one ships with a spoken form, sonification and the usual causality test (no future bars).
  LuxAlgo is a TradingView vendor: paid toolkits (Signals & Overlays, Price Action Concepts,
  Oscillator Matrix) and many free open-source scripts (their free "Smart Money Concepts" is one of
  TradingView's most used). Their paid code is closed; their free scripts are CC BY-NC-SA, so we can
  learn from them but not copy them into this repo; ours are written from the published definitions.
- ~~**Social feed and chatter**~~ **DROPPED by Cody 2026-11-26**: "no x or social posting
  implementation then as it would be expensive and not useful. Headlines may already cover this."
- [ ] **Other languages** (Cody, 2026-11-26: "what would it take for this to be done correctly?").
  Under discussion. Today everything is English by design (`CultureInvariantScanTests`).
- [ ] **Kill switch** (Cody, 2026-11-20). The dead-man's switch half was built 2026-11-26 for
  Hyperliquid only (Settings > General > Trading; see CHANGES); still to hear and to try once on
  testnet, and no other venue offers one through its API yet. Design to agree with Cody before building:
  1. **Close everything** on one key: cancel every working order and close every position on the
     focused venue (then optionally all venues), after one spoken confirmation that says what it will do
     ("Close 3 positions and cancel 5 orders on MEXC?"), then read back what each venue answered.
  2. **A daily loss limit** you set (an amount or a percent): once the day's realised loss reaches it,
     new entries are refused out loud until the next day; stops, targets and closes still work. Open:
     the day's boundary (local or UTC), whether unrealised loss counts, whether it can be lifted early.
- [ ] **"Add symbol (own pane)"**: a third Compare mode putting any of the 17 analytics sources (FRED,
  Glassnode, DefiLlama, …) in its own pane under a price chart, with a picker from the toolbar's choices.
  To solve: FRED dates a figure by the period it measures, not its release (needs a release delay or
  ALFRED vintages). Untested: whether Compare already accepts an analytics market.
- [ ] **Formula charts** (BTC/ETH, spreads, baskets): a "Formula" source with a builder and a typed form
  (`Bitstamp:"BTC/USD" / Bitstamp:"ETH/USD"`); legs matched by time, last value held when one market is
  closed; high and low approximate; no volume; never tradeable.
- [ ] **Pine phase 11, alerts** (order 11, 9, 10, 8: `docs/PINE_SCRIPT_DESIGN.md`, "The phases"). Part 1,
  `alertcondition`, and part 2, `alert()` calls, are done in tests (2026-12-25, see CHANGES), not heard: hear
  an "Is true" alert fire with its message filled, and an "Any alert() call" alert say a script's message on
  the chart and on a background tab. Unverified: whether TradingView's `{{plot_N}}` counts only `plot()` lines
  (ours does) or every output, and the string values of `alert.freq_*`; compare against TradingView. Left
  from part 2: the app-closed monitor (HeadlessChart / LocalBackgroundMonitor) does not pass `alert()` calls
  on (the dialog says so); two instances of one script on a chart both fire an alert set on it (no instance
  match). `freq_all` is spaced (2026-12-26, local main, not heard): the same message at most once every 10
  seconds per chart, with a count; hear it on a 1-minute chart with a `freq_all` call on a true condition.
  Not done: calls held at the end of a run are never said (no timer).
- [ ] **Pine phase 8, libraries.** Parts 1 (binder and runtime) and 2 (the Pine libraries section, store,
  reload, Strategies check) are done in tests (2026-12-25, see CHANGES), not heard. To hear: add a library on the
  Pine Script tab, Fill in from a script that imports it, replace it and hear the reload count, delete it and hear
  the question; whether an add error's speech and the focus move to the field talk over each other, and the same
  for a library deleted elsewhere while its question is open ("cody/MathLib/1 is no longer in the list.", then
  focus moves to Import path; the lead review asks whether the move cuts the sentence off). Part 3 is done
  (2026-12-25): TradingView's `ta` library version 14 matches TradingView on 27 of 27 plots on BTC 4 hours and AEP
  daily (cases in the gitignored `pine-bank`). Left: the Strategies
  window has no place to add a library (uses the Custom indicators list); every script with any import reloads on
  any library change, not only its importers' (cheap now, revisit if lists grow).
- [ ] **Pine phase 10, drawings and tables.** Parts 1 and 2 are done in tests (2026-12-25, see CHANGES), not heard
  or seen by Cody. To hear: a script that labels its signals (arrowing with it focused, bar close, the detail key),
  Script drawings (Alt+Y) and a script's table (Ctrl+Alt+T); to see: the drawings and the table on the chart. Left:
  no "Table updated" sound or speech when a cell changes, and no guessing of a header row (the dialog's Pine tables
  have none); NICE items from the lead's review (the dialog's style block, the muted header text's contrast, a
  region name heard just before a caption that says nearly the same).
  Not built: `text.format_*` and the `*_set_text_formatting` setters, `tile.*`. Unverified: `label.new`'s default
  text colour (white, not probed); whether filling the same two lines again takes the new colour (ours does); focus
  returning to the chart after Enter in Script drawings; the dialog's last closed bar on a chart with no forming bar.
- [ ] **Pine phase 9, requests.** Part 1 is done in tests (2026-12-25, see CHANGES), not heard:
  `request.security` on the chart's own symbol at its own or a higher timeframe, built from the chart's
  bars. Checked against three local TradingView captures (BTCUSD 4h and 1h, AEP daily). To hear: a
  script plotting the daily close on a 4h chart, live, crossing midnight UTC. Unverified: `gaps_on` on
  live bars; `barstate.*` inside a request (the second runner never has `islast`). Known: live, a week
  or month ending before a market holiday is only closed when the next starts (no holiday calendar
  in the request's time check); the app passes no session or exchange time zone
  (`PineIndicatorProvider.BuildOptions`), so on an intraday stock chart `240` bars count from
  midnight UTC, not the 09:30 open, and a `D`, `W` or `M` bar's `time` is midnight UTC (daily charts
  are right: they take the first bar's own time). Part 2 is done in tests (2026-12-25, see CHANGES),
  not heard: `ticker.*` ids spelled as TradingView spells them, and Heikin Ashi requests on the
  chart's symbol (checked against a local capture). To hear: a Heikin Ashi strategy that asks for
  `ticker.heikinashi(syminfo.tickerid)`. Part 3 is done in tests (2026-12-25, see CHANGES), not
  heard: `request.security_lower_tf` and lower-timeframe `request.security` on the chart's symbol,
  14 of 14 plots against a local capture. To hear: a script reading the 5-minute closes inside each
  hour on a 1-hour chart, first while the bars load (empty), then after (recalculated). Requests
  inside functions and same-timeframe requests inside an `if` are now worked out on every bar, as
  TradingView does (2026-12-25, checked against a local capture, see CHANGES). Left for part 3: a
  request in a function that has never run starts when it first runs (TradingView's start is not
  checked); strategies and backtests have no lower bars (they stop with a sentence); lower bars
  on a Heikin Ashi chart are plain candles; one 5,000-bar fetch, so a long chart's early bars get
  `na`. Left: other symbols, being built (Cody, 2026-12-26: the chart's venue first, then any
  connected venue that lists the symbol, ask only if none does; say which venue answered;
  `currency_rate` from a pair on those venues). Defaults chosen, to confirm with Cody: "connected" is
  a venue set up to give bars (so keyless public crypto venues count); a prefix that names a connected
  venue (`COINBASE:`, `BINANCE:`) goes to that venue, as premium scripts compare two venues; USD and
  USDT are different currencies; `.P` looks in futures. Part 0 done (2026-12-26, see CHANGES):
  `syminfo.currency` and `basecurrency` are known on a chart, and `currency.NONE` runs. Part 1 done (2026-12-26): the venue lookup. Part 2 done
  in tests (2026-12-26, see CHANGES), not heard: `request.security` and `security_lower_tf` read
  another symbol's bars from the venue found, matched to the chart by time. To hear: on a MEXC
  BTCUSDT 1-hour chart, a script plotting `request.security("ETHUSDT", "D", close)`: `na` at first,
  then values once the chart is calculated again. Part 3 done in tests (2026-12-26), not heard: the
  focused chart says once which venue answered ("Compare reads ETHUSDT from Binance."), other tabs
  write it to the Journal; to hear, the same script: the sentence once the values arrive. A background tab's reads
  are said on the switch to it, as "Earlier, ..." (2026-12-26, see CHANGES), not heard. To hear: put
  the same script on a second tab, switch away before it loads, wait, switch back. Left from part 3:
  a readout or key to hear them again; the reads are forgotten once the sentence is sent, not once
  it is heard (speech gives no word back), so switching away before it plays loses it (the
  accessibility lead asked for "once heard"). Parts 4 and 5 done
  in tests (2026-12-26, see CHANGES), not heard: `currency=` converts at the previous day's close of a
  pair found like any symbol, and `request.currency_rate` gives the rate; not compared with
  TradingView's numbers (different sources). To hear: a script plotting
  `request.currency_rate("USDT", "EUR")` on a MEXC chart says which venue gave the pair. Part 6 done
  in tests (2026-12-26), not heard: Check says "reads 2 other symbols, converts to EUR, listed under
  Other symbols and rates" and the result lists them; to hear, Check a script that reads ETHUSDT.
  Left from part 6: a symbol chosen by an input is listed as the input's default only. Left from part
  2: a found venue is kept for the session; strategies and backtests stop on another symbol; a
  stock's bars are matched in UTC. Then Renko, Kagi, Line Break and Point and Figure requests,
  `calc_bars_count`. Daily, weekly and monthly requests now reach back before the chart's first
  bar, as TradingView's do (2026-12-25, checked against local captures, see CHANGES); intraday
  higher timeframes start at the chart on TradingView too. Left from it: strategies and backtests
  are not given the venue's bars, so their daily requests still start at the chart; the fetch
  reaches back 5,000 bars; a chart starting part way through a day is checked only on a capture
  with its first hours dropped, and `gaps_on` there is not checked.
- [ ] **Pine Script import: THE NEXT STAGE** (Cody, 2026-12-20: "fully and properly", by copy and
  paste from TradingView). The plan is `docs/PINE_SCRIPT_DESIGN.md`: a Pine interpreter in Core (not
  a translation to C#), TradingView's bar-by-bar and rollback model, each script a first-class
  indicator (heard like a built-in), TradingView's own values as the test, unsupported things
  refused by name. 13 phases; the first release line is after phase 7. Question 1 is answered: Cody
  cannot use TradingView with a screen reader, so Claude captures TradingView's values from the
  chart's memory on a spare free account (proven 2026-12-21, see CHANGES). Questions 2 to 7 go with
  the plan's recommendations until Cody says otherwise. **Phase 0 done 2026-12-21** (plan, "Phase 0
  result"): `StrategyLab pine-bank`, 30 local cases (15 new indicators on AEP 1D and BTCUSD 4h),
  PineTS 99 of 113 plots; captured cases stay local (TradingView's data). **Phase 1 done 2026-12-21**
  (plan, "Phase 1 result"): the parser in `Core/PineScript/Syntax/`, 241 of 243 local scripts parse,
  no disagreement with pynescript; not wired to the app yet. **Phase 2 done 2026-12-21** (plan,
  "Phase 2 result"): the binder in `Core/PineScript/Semantics/`, 64 error fixtures each checked on
  TradingView's compiler, 237 of 243 local scripts bind clean and the other 4 are real errors.
  **Phase 3 done 2026-12-21** (plan, "Phase 3 result"): the runtime in `Core/PineScript/Runtime/`,
  161 of 161 TradingView probe lines match, rollback matches a plain history run, performance under
  target; the bank's ATT engine matches 6 of 30 cases exactly and refuses the rest by name. Not wired
  to the app yet. **Phase 4 done 2026-12-22** (plan, "Phase 4 result"): the
  library (`ta`, `math`, `str`, `color`, `array`, `matrix`, `map`, time and sessions, `syminfo`,
  `timeframe`, `barstate`); 37 of 37 local bank cases match TradingView (361 plots), 15 probe files
  (439 lines) committed as fixtures, self-check 12 same and 3 explained; coverage in
  `docs/PINE_COVERAGE.md`. **Phase 5 in progress (2026-12-22):** part A done (the runtime records
  every output, checked against 5 TradingView probes; plan, "Phase 5 part A result"); part B1 done
  (plan, "Phase 5, part B1 result": `PineIndicatorProvider` draws imported indicators through the
  runtime registry and all four consumers, with per-bar colours, fills, backgrounds, bar colours,
  script candles and OHLC bars, stopped-state speech, restored-workspace combined notices and a
  script-panel dev hook); part B2 done and reviewed (plan, "Phase 5, part B2 review result": gates
  measured per chart, user choice saved, busy markers narrate-off, theme-aware Painted, tint brake,
  detail key in the script's format, stop dates with the clock, dev hook speaks every outcome once;
  48 sabotages, all red once one missing test was added). **Phase 5 done in tests, not heard.** B2 itself: (spoken names, Pine colour
  names and the noise gate, bar-close colour clauses and brake, arrowing, markers and emoji setting,
  overlay and sub-pane hlines, fills, script candles, the Properties checkboxes and the headless
  skip notice; 18 sabotages red; filtered suite 4637 tests, 4636 passed plus the known flaky brick test). **Phase 6 part A and part B done 2026-12-22** (plan, "Phase 6 result"): every `input.*` is offered as parameter metadata, and the Inputs tab in Properties is built with validation, reset, grouping, inline rows, opacity and the recalculate announcement; 45 new bUnit cases and 17 sabotages red; the accessibility lead signed it off after four fixes (made, 6 tests, 9 sabotages red). **Remaining for phase 6: Cody hearing it.** Unverified: an input whose default is `na` gets 0 as its metadata default; a bad hex in the colour field is not counted by `Validate()`; `StaleIndicatorOnAssetChangeTests.A_new_brick...` flakes about 1 in 6. **Phase 7 done in tests 2026-12-22** (plan, "Phase 7 result"): the Pine Script tab, Check report and F8 problems, Add with the Set inputs dialog, imported list, Edit/Save, Export, inline Delete keeping chart series not running, log view, "(not running)" text and Go bar PINE are built; 25 sabotages red. Reviewed the same day: Escape closed the whole panel from the log or an armed Delete, F8 ignored a caret moved to the top, the source field could show text that was not what Check and Save used, plus the accessibility lead's colour, focus and speech findings; all fixed, 9 tests, 18 sabotages, all red. **Remaining for phase 7: Cody pasting an indicator and hearing it, a restart check, and the native Mac app.** Deferred from the review: the log does not say when its 500 cap dropped older entries, and redraws the whole table on every change (a chatty live script churns the screen reader's view); closing the panel loses a pasted, unadded script; Edit source on another script drops unsaved text silently; F8 on a Mac laptop may need Fn; a problem at line 1 column 1 is unreachable with F8; the never-shown "Left out" list; Properties' tabs still use fixed #0078d4 (about 3:1 on the default dialog) and #222/#fff fields. Left from part A: plotcandle/plotbar wick and border colours from the first bar only;
  TradingView's `math.sin` one-ulp difference (one o1 colour). Left from part B1: fill na bands leave gaps;
  `force_overlay` not mapped (marker top/bottom now sit at the pane edges, and per-plot format and
  precision are read, since the B2 review). A full recalculation re-runs a stopped script (budget stops may pass the second time; decision 7
  says stopped scripts stay stopped); only the first price-pane `barcolor` is drawn (TradingView's rule
  for several or sub-pane `barcolor` calls not captured); live ticks copy whole arrays. Cody took every recommendation 2026-12-22, for questions 1 to 16 and the 10 from the accessibility review (plan, "Open questions for Cody"); still to hear them, and to make a full recalculation leave a stopped script stopped (review decision 7). Left from phase 4: 18
  `color.from_gradient` values a third of the way along are one lower on TradingView (rounding not
  found); `ta.lowest` not captured on its own; non-symmetric `matrix.eigenvalues`/`eigenvectors` not
  captured; US stock early closes only from the captured dates (2019, 2021 onward), not an exchange
  calendar; unscheduled closures in `time("W")`/`time("M")`; `array.slice` copies rather than views;
  `matrix.sort` ignores object fields; where a chart gets `syminfo.type`, `currency`, `timezone`,
  `session`, `mintick` and `pointvalue` (providers give only the symbol, provider and display name;
  phase 5 decides). Left from phase 3: the binder misses two
  compile errors TradingView gives (a literal `== na`, a literal division by zero); removing from a
  map rebuilds its index (slow for large maps); unconfirmed choices (error wording and codes, the
  step budget's unit, wall-clock time budgets, 1 and 1.0 as one map key, `map.keys` and `map.values`
  returning new arrays) are listed in the plan's result. Left from phase 2: `simple` on a user-type parameter is not
  rejected (TradingView says "use series"); v5 duplicate-argument warnings not reported.
  Left from phase 1: `b = (` at a line end before a new statement loses that statement; pynescript's 2
  timeouts not compared; a column-0 named argument inside parentheses not confirmed on TradingView.
  Left from phase 0: the three PineTS-miss cases the plan names (MFI, ADX, Supertrend's
  first bars) are not captured yet; real community scripts; a second US stock with early closes;
  confirm the `ta.cci` zero-deviation rule. Sources evaluated 2026-12-21 (plan, "Sources and
  existing engines"): direction unchanged (own C# runtime); PineTS joins phase 0 as a development-only
  second reference; pynescript's LGPL grammar is the parser's spec. Not yet tried: PineTS's
  live-update path.
- [x] **The Pine transpiler's formulas are not TradingView's** (read from the C# it emits, not run,
  2026-12-20): RSI with a plain average instead of Wilder's, ATR with a simple average instead of
  `ta.rma`, every input cast to a whole number, MACD, Bollinger Bands and Stochastic keep only their
  first line. Resolved 2026-12-22 in phase 7 (D8): the regex transpiler is removed, so the Transpile
  path and these formula defects are gone.
- [ ] **Custom C# scripts may compute nothing after a restart** (inferred 2026-12-20, not seen at
  runtime): the only caller of `CompileIndicatorAsync` is the script panel's Compile button
  (`CustomScriptsModal.razor:372`), and nothing compiles enabled scripts at startup, so a saved custom
  series probably stays empty until the user compiles again. Demonstrate first, then fix (compile
  enabled scripts at load, or say on the chart that the script must be compiled).
- [ ] **Other drawings in other panes**: only text labels and horizontal lines can leave the price pane.
- [ ] **Indicator templates**: an "add to this chart" mode (today they only replace); volume is not
  included.
- [ ] **Profiles**: the buying/selling split is by bar direction; true delta needs lower-timeframe or
  tick data.
- [x] **Website, at the next release (Strategy Lab, Cody 2026-11-26: "keep it in repository and ...
  remove mention from the website")**: `includes/features.php` on the server says two false things.
  Line 166, "test it on years of history in the Strategy Lab", becomes "test it on years of history
  in the Strategy Manager's Backtest tab". The table row at line 234, "Strategies and the Strategy
  Lab" (Yes for the download), becomes "Strategies and backtesting". The manual's "The Strategy Lab"
  section was cut to one sentence (Cody 11-26); the site's /docs and llms-full.txt pick it up when
  synced at the release. Cody 11-26: the catalogue's strategies are NOT shipped in the terminal.
  **Done at 2.16.0 (2026-11-28):** both lines changed on the server, docs and llms-full.txt synced
  from the tag.
- [ ] **Website**: on a
  phone the leaderboard's caption scrolls off with the table. The terminal does not listen (speech
  input), so the site says keyboard or touchscreen in.
- Not picked for now (Cody, 2026-11-18): several charts on one screen with a linked crosshair;
  extended-hours sessions. Declined (2026-11-20): a "Restore from yesterday" button (the daily copies
  exist; going back is a hand copy). Deferred (2026-10-22, again 2026-11-16): Heatmap and Profile
  Ctrl+Left/Right stops.

## Trading not yet tried on a practice or real account

Cody, 2026-11-16: "I'll get to this as I can." **Cody 2026-11-28: "I've tested the paper account with
gemini and alpaca too"**, meaning orders through Gemini's sandbox and Alpaca's paper account (his
answer when asked). Which orders he placed (market, limit, bracket, stop) is not recorded; the items
below still stand until he names them. Every item below is proven only against fixtures copied
from each venue's public answers or docs. The README and WHATSNEW say so. The full lists of unverified
shapes are in the archive (the 2026-11-21 block at its end).

- [ ] **Kalshi perpetual futures** (2026-11-14): Cody to make a demo account first. Unverified: the
  margin orders, positions, risk, balance and fills shapes; exit-trigger brackets (fire on the mark as an
  immediate limit, so a fast market can leave part unfilled). Daily candles close at midnight New York.
  No websocket (polled). Trailing stops not built.
- [ ] **Coinbase US futures** (2026-11-14): Cody is applying. Unverified: `base_size` in contracts, the
  `cfm/*` shapes. Not built: Coinbase's attached bracket, the liquidation line, funding. MEXC futures
  positions carry no `ContractSize`, so their percent move is off.
- [ ] **Kraken** (2026-11-10, spot BTC, TAO and KAS planned): on the desktop with a live key, check the
  Balances tab (USD under Free, Locked after a resting limit), a 100 KAS order refused ("smallest KAS/USD
  order is 170 KAS"), the KAS leverage hint ("2 or 3"). Unverified: BalanceEx, `.HOLD`, the margin
  close, the account's margin permission and rate tier, Futures leverage preferences. Kraken Futures
  could attach real legs instead of refusing (needs a funded account); it gives no liquidation price.
  **Cody's paper take-profit edit error (2026-11-10)** did not reproduce on 2026-11-13; if it happens
  again, the exact words and the position are needed.
- [ ] **Gemini, Binance, Coinbase, Bitstamp, MEXC, Hyperliquid** (2026-11-10): Cody to try a tiny order
  under a minimum (refused in words before anything is sent), 1x after a higher leverage, leverage above
  a market's maximum (refused, named). ~~Gemini's limit_only/post_only markets refuse every order~~
  **DONE 2026-11-26** (Cody: let limits through): a limit order goes out on limit_only; a market or
  stop-limit is refused in words. post_only takes a limit with Post-only ticked (sent maker-or-cancel,
  as Kraken and Coinbase also require). Not tried on a live Gemini market in either mode. Binance: a different leverage from an open position is refused:
  keep, or change the position's after asking? MEXC futures placement has been "under maintenance" in
  its docs since 2022. Not checked: a market order's minimum value on Coinbase, MEXC spot and Binance
  futures (no price to hand).
- [ ] **Several tabs and venues, on PAPER** (2026-11-05): move a stop with a take profit set (silent,
  target kept); arm a quick trade, switch tabs, Ctrl+Enter (says where it was armed, places nothing);
  BTCUSDT on Kraken and Bitstamp, buy on one then the other: **since 2026-11-26 the second ADDS to
  the first** at the first venue's price and the fill says "Added to your paper BTCUSDT trade on
  Kraken..." (Cody 11-26: "make it consistent across the board"; one paper balance whatever the
  venue, `PaperAccountHub`). A venue's own practice account (Gemini sandbox, Hyperliquid testnet) is a
  Paper environment on that venue's profile and is separate.
- [ ] **Hyperliquid** (2026-11-04, no order ever sent): Cody to make a testnet agent wallet, add a Paper
  profile, place a small limit, cancel it, place a bracket; then I record real replies for the fixtures.
  **Cody 2026-11-26: build it fully for users outside the US**, though he cannot trade it himself. The
  remaining work is in `docs/HYPERLIQUID_PROVIDER.md` (Follow-ups, Unverified); a tester outside the US
  is needed for anything past the testnet. **Done 2026-11-26:** unified-account balances (margin was
  counted twice), the pushed order stream (`orderUpdates` + `userFills`, tested live read-only on a
  public account), recorded account fixtures, Hyperliquid's own funding in the Funding Rate
  indicator on its charts + the cross-series cache refreshing (it fetched once per session).
  Builders' markets (HIP-3, 178 listed: shares, metals, indices) chart, stream and show funding.
  Go bar `FUND`: funding, open interest, mark against oracle and volume now (not heard).
  Orders and modifies expire 60 s after signing (`expiresAfter`; the exchange's expired wording
  is not recorded).
  Builders' markets trade (number checked against `perpDexs`, per-builder positions, orders and
  margin rows, empty-margin refusal on classic accounts); no real order sent.
  TWAP orders (ticket Type, open-orders row with progress, cancel, start/end heard; paper refuses);
  no real TWAP sent, a live `userTwapHistory` frame not seen, slice fills not in the fills list.
  Vaults and subaccounts (the profile's third field): an agent signing for one not tried live;
  the order stream's account not reached by a test.
  **Not built:** open-interest HISTORY from Hyperliquid (none published, so
  the Open Interest and Crowding indicators on its charts still read Binance's).
  **Still to see:** a triggered stop or target filling
  through the stream ("stop hit" needs the order type from `orderStatus` on that id).
- [ ] **Position P&L since you left** has not been read against a live venue; no currency is named.

## Known limits and smaller open items

- **Dropped background new-bar announcements (Cody, 2026-12-02), UNVERIFIED, parked on his word**
  ("I wouldn't worry about this right now"). With the browser open he heard the 30m and 4h closes
  but thinks the 1h one was missing. Not demonstrated: no speech journal exists to check. Suspects
  from the code: an interrupting utterance (an alert on the Event channel, or an arrow key after the
  4 s MaxProtectedSpeech) runs `spd-say -S` and cuts the queued Orca sentence with no replay; an
  exception computing a tab's ladder drops its whole sentence (logged only); tabs past
  MaxLiveBackgroundFeeds = 8 are never announced; a feed-restart GapFill is ignored by the
  announcer. First step when taken up: a speech journal file, then catch one.

- [ ] **Left from accessibility review rounds 3 and 4** (the eleven fixes are done; see CHANGES
  2026-11-27). Not confirmed, check before fixing: Up and Down in the Go bar may move the text
  caret as well as the suggestion (test in a real browser); Help's section headings are inside
  `<summary>`, where NVDA's H and 3 may not reach them. (The Settings em dashes and the context
  menus' spoken names were fixed 2026-12-19.)
  A timeframe quick pick shows as pressed for the timeframe selected in the toolbar, which may
  not be loaded yet (second review; left, it matches the lists). None of the eleven fixes, nor
  the five from the second review, has been heard in a real browser.
- [ ] **Accessibility review, rounds 1 and 2: what is left.** Left from round 2 on purpose (Cody agreed fixes 1 to 5 only): speaking "Minutes and
  Randomize fields added" when TWAP is picked, and a fieldset around the two dead-man's switch
  fields. Not checked in a real browser: that the seconds field shows the corrected number after
  an out-of-range entry (bUnit cannot show it; the fix renders the raw entry once first).
  Also left: in the API keys dialog a Save that fails twice with the same message may not be
  re-read (the role=alert text did not change); true of every error there, not only the vault's.

- [ ] **Intermittent: `ReconnectingWebSocketBehaviourTests.A_ping_that_gets_through_resets_the_count`**
  timed out at 20 s in CI on 2026-11-26 (1 of the last 12 failed runs; 15/15 locally). The heartbeat
  loop counts only while the socket is Open, so a socket that drops and is slow to reconnect on a
  loaded runner would never reach the third failure. Not diagnosed; fix if it recurs.
- [ ] **Other tests may be date bombs.** Five change-log tests broke on 2026-11-25 because they stamped
  entries at a fixed date while the store pruned by the real clock (fixed 2026-11-26). A sweep would
  run the suite with the clock set a month or a year ahead (`faketime`, not installed here) and give
  every test that changes a fixed clock.
- Volume bars stay coloured by the market's own candle on Heikin-Ashi charts (Cody 2026-11-26: "if no
  other platform does it, don't implement it"). The order book is now fetched only with a heatmap on
  (2ccfc65a).
- [x] **The .NET runtime in the downloads** (fixed 2026-11-28, ships in the next release). 2.16.0's
  WebHost zips carried runtime 10.0.11 and the Mac app 10.0.0, older than the Brotli decoder fix in
  10.0.14 (GHSA-p3jp-9v83-76w9) and 10.0.15's other security fixes. They now carry
  `ShippedRuntimeVersion` from `Directory.Build.props` (10.0.15), and the release job refuses any
  other. Proven on a build-only release run (46165186221, all seven downloads): every runtime file in
  the WebHost zips and the Mac app is 10.0.15. The SDK did not move, so rzc is as before.
  Caveats: the NuGet packages the app references keep their own versions (MAUI's Blazor WebView
  10.0.0, Microsoft.Extensions 10.0.5 and others); the Windows app is not part of this, it runs on
  the user's installed .NET 10 Desktop Runtime, and its runtimeconfig still accepts 10.0.0.
- [x] **Runtime 10.0.15 on the VPS** (2026-11-28, with 2.16.1). Installed beside 10.0.9 from
  Microsoft's tarball (sha512 checked against `release-metadata/10.0/releases.json`); the server
  publish now pins it (`-p:PinShippedRuntime=true`), and both services' processes map
  NETCore.App and AspNetCore.App 10.0.15. 10.0.9 is still installed (nothing asks for it now;
  remove it once 2.16.1 has run a while).
- [ ] **Raise `ShippedRuntimeVersion` before each release** to the newest 10.0.x patch
  (RELEASING.md says how). The release job warns when it is behind.
- [x] **The Windows app requires the patched .NET** (Cody 2026-11-28: yes). Its runtimeconfig asks
  for 10.0.15 or a later patch, its installer checks for that, and the release job refuses a build
  that asks for less. Proven on build-only run 46169446615 (see CHANGES).
- [ ] **Unsigned Windows setup and exe** (SmartScreen warns; signing needs a certificate). An upgrade
  empties `app\` (a Strategies drop-in put there by hand would go; the documented place is under
  `%LocalAppData%`).
- [ ] **Packaging never run**: `packaging/webhost/package.ps1` (no pwsh here), the WebHost launcher's
  message box, the macOS `Accessible Trader.command`.
- [ ] **The VPS's browser harness is on Playwright 1.55's Chromium**; run
  `npx playwright@1.64.1 install chromium` there before its next run.
- [ ] **CI flakes**: c0b44e9e needed three attempts (a WebSocket heartbeat test, then three bUnit waits,
  different each time); `TabKeepsItsMarketTests.A_stock_tab_on_a_provider_that_also_serves_crypto_stays_on_stock`
  failed once locally (2026-11-04). Watch for a repeat; force the one that recurs.
  - **Fixed 2026-12-25, the typing-pause tests**: `A_search_count_is_not_said_after_the_dialog_closes` (red 2026-12-19
    and twice on 2026-12-25) and `The_Settings_search_says_its_count_once_typing_pauses_politely` (red once in the
    2026-12-25 full run) now run on a clock the test moves, as does `The_box_preview_is_said_once_typing_pauses`.
    The one race they still do not cover: a keystroke that lands after the pause ended but before the read reached
    the renderer (`PausedTypingReader`'s token check; deleting it leaves them green).
  - **Local, 2026-12-25, 12 runs of the Pine and Blazor filters (about 3,000 tests) back to back, 6 red**:
    `PineRuntimePerformanceTests.HistoryOfTwentyThousandBars...` 3 times (median 1,520 to 1,917 ms against a 1,500 ms
    budget; 160 to 280 ms alone; main measured up to 1,490 ms under the same load), the search-count test above once
    more (fixed since), and bUnit `UnknownEventHandlerIdException` once each in
    `StrategiesWindowRound3Tests.The_export_box_goes_away_when_another_strategy_is_chosen` and
    `TradingDashboardMoneyTests.AStaleStopLossIsNamed` (an element found before a re-render, then clicked);
    `PineInputListTests.Reset_after_refused_custom_timeframe_text_leaves_nothing_behind` once in a separate run
    (message not captured). Fix the two stale-handler tests by finding the element again after each render, and
    run the performance test alone (or raise its budget) if CI ever trips it.
  - **Local, 2026-12-25, once**: `PineStrategyBitstampRegressionTests...(name: "02-pyramiding")` failed in a Pine
    filter run while a sabotage run loaded the machine (message not captured); the test has no time limit and
    nothing on its path is shared between tests that we found, and four reruns of the same filter were green.
  - **Local, 2026-12-25, once**: `PineGoBarAndNotRunningTests.PINE_event_on_an_open_panel_switches_to_Pine_tab_and_focuses_source_not_title`
    failed in a Debug Pine filter run (message not captured; the change in that commit was runtime-only), then
    passed alone three times. Watch for a repeat.
    Unverified; capture the message if it recurs.
  - **Local, 2026-12-25, once**: `PineBinderPerformanceTests.TwoThousandLineScriptParsesAndBindsUnderHalfASecond`
    took 847 ms in a Release Pine filter run (whole Pine filter at once, machine busy), then passed alone. A
    timing budget under load; raise it or run it alone if it recurs.
  - **It recurred on CI** (4def4063, xunit run 46170939862 attempt 1, 2026-11-28: `Assert.Contains`
    looked for "DIA" in ["AAVE/USD", "BTC/USD"], so the stock tab got the crypto list), with two
    `SettledEventDispatchTests.A_trigger_fired_while_the_renderer_is_busy_has_run_its_handler_when_it_returns`
    cases (KeyDown, Input) timing out at 10 s ("never reached the dispatcher"). The commit changed one
    line of the Windows README.txt. Force the tab one next: it has now failed twice.
  - **`DataOrchestratorResilienceTests.A_tripped_provider_fails_fast_and_leaves_every_other_provider_alone`
    is timing-bound, and failed once** (a6f6d4bf, xunit attempt 1, 2026-11-21: line 117, expected 10
    calls, got 11; the test took 23 s, not its usual 7). The breaker stays open 5 s; a runner stalled
    past that between tripping it and the `"polygon"` check lets the half-open trial call through, which
    is the breaker working. Fix: give `DataOrchestrator` a `TimeProvider` (or the break length) so the
    test holds the clock still. Attempt 2 was 12,770 of 12,770.
- [ ] **Cipher C** (later, Cody: yes): read the check-box marks as events in the strategy catalog. Limits:
  4-hour daily and yearly readings off; 1-hour and shorter charts unmeasured; weekly charts match the
  original's weekly lows less well than daily (.516 vs .658 F1).
- [ ] **Cipher B**: the pane's floor is
  −103, so Trigger 2 below −53 clips the bar; a Different Timeframe shorter than the chart falls back to
  the chart; 4-hour and daily buckets on stocks are UTC-aligned.
- [ ] **Heikin-Ashi**: custom compiled indicators on HA candles not tried in the app; a background tab's
  candle type is read when its monitor starts; compiled and plugin strategies ignore "Signals from
  Heikin-Ashi candles".
- [ ] **Drawings**: an alert on a drawn level stays at its price if the drawing moves; sloped lines are
  not offered as alert lines; a drawing anchored before the reachable history is drawn wrong.
- [ ] **Smaller limits, mine**: 7h buckets count from 1970 (check TradingView); a 7h chart from Bitstamp's
  1h loads about 142 bars; no key speaks the trade status bar's trades; no percent on the market Close
  position button; "Size in" not remembered; profiles left out of playback; the heatmap's sound unheard;
  the hidden window's bar-close notification has no ladder; with two browser windows the browser-closed
  monitor watches the one that saved last; Bitstamp's new-bar open is provisional for its first seconds;
  Cipher A pivots on sessions crossing midnight UTC and on weekly charts unchecked; the browser-closed
  monitor's memory of a left-out part has no test of its own.
- [ ] **Cody's 2026-10-22 design point**: nothing out of reach (every drawn thing named at least in the
  series summary or Alt+Shift+D).

## From the 2026-09-25 to 2026-10-01 test and mutation passes (status unclear, check)

**Audit tail pass, 2026-11-21** (Cody: "hit that tail of audit items if you can"): the indicator,
accessibility and workspace items checked against the code. Nine fixed with sabotage-proven tests,
one guard added untested, three found already fixed and moved to the archive; three marked "still
present". The rest of this tail (strategy engine, market data, SDK, audio, StrategyLab, the research
questions) was not re-checked in that pass.

The 81st pass (archive 2090) ended with these. Later passes (A2q merged 2026-10-01 with 44 of 44
survivors closed) may have settled some. Decisions for Cody:

- [ ] Where should Page Up/Down land on the candles? The engine says component 0 (upper wick), the reducer's
  default is the body, and the tests pin component 0.
- [ ] A signal that printed while F2 was on is heard after unmuting. Is that wanted?
- [ ] A same-chart reload that returns more history is treated as history loaded in front. OK?
- [ ] The survey's section 4 item 8 design questions (`scratchpad/a2q_SURVEY.md`) are still open.
- [ ] Should any Interface/Event/OrderEvent classification in the 2026-10-01 F2 entry in CHANGES move?
- [ ] The Tab-trap flake now has a message ("AIAnalystModal reports 2 focusable controls but Tab only ever
  reached 1"). Root-cause it.
- [ ] Unverified: Dot Pad shows values below 0.001 as "0" (read only); `dotpad.log` growth; the Dot Pad fixes on
  hardware; all new wording by ear.
- [ ] Not yet mutated: StrategyLab (25,804 lines); `ModalBrowserContractTests` Tab/Shift+Tab (not reproduced in
  eight loaded runs); `SettingsModalTests.SettingsModal_OpenedOnATab...` (one co-failure, no message kept);
  `ValueDeviationTests.BarsBeforeTheWindowFills_HaveNoReading` looks vacuous (flat fixture); a bUnit upgrade
  may break `SettledEventDispatch`'s reflection route (its guard names it); the browser probes rewrite
  `scratchpad/` files on every run.

## Still open from earlier audits

Every line below was an unchecked `[ ]` item in the old TODO, quoted by its first line, in the order it
appears there, under the section it was filed in. The group names are the old section titles. Items from the
2026-10-18 to 2026-10-21 passes are recent; everything from "The work A2b creates" down was filed in
2026-08 or earlier and is **(status unclear, check)**: many have been fixed since, and the archive holds the
full finding with file and line references. Open the archive line before starting one.

Not lifted, because they are superseded or answered: the questions for Cody in the 2026-10-17 blocks about
Cipher B, Cipher A, Cipher SR, the old DBSI-style indicator, Spider Lines and formations (all of those
indicators were rebuilt as Market Cipher copies on 2026-10-23 and 2026-10-31, Spider Lines were removed, and
the 2026-10-17 answers are recorded as DONE in CHANGES); every NEXT list in the START HERE blocks from
2026-09-03 to 2026-09-24 (each repeated the one before it; the work was done, or is carried in the items
above or below); and all `[x]` items, finished audit write-ups and phase plans.

### 2026-12-15 — Cipher at BTC turns: NO EDGE from hindsight; candidate and top-down stack FAILED pre-registered (`docs/CIPHER_TURNS_FINDINGS.md`)
- [x] The candidate (1h big red dot with 4h and daily money flow red) was pre-registered and tested 2026-12-15 with
  Cody's top-down stack: failed on fresh BTC and ETH (`docs/CIPHER_TOPDOWN_FINDINGS.md`).
- [x] CLOSED by Cody 2026-12-26 ("we're at the end of our road"; he reopens it if he wants). Was: his top-down stack starved as rules (7 BTC and 4 ETH shorts in eight years, no longs), because
  "where the larger timeframe's cycle is" was read as "the 4h wave points the trade's way". If he can say what he
  looks for on the larger wave when he takes a 1h green dot (4h wave low and turning? below 0?), that is a new
  pre-registration. Otherwise leave it: everything that did fire was null.

### 2026-10-30 — the parent strategy: RUN ONCE, NO EDGE (`docs/PARENT_STRATEGY_FINDINGS.md`; merged 2026-12-13)
- [x] CLOSED by Cody 2026-12-26 (he reopens it if he wants). Was: the pre-registered vote of 13 readings on 1- and 5-minute bars lost after costs in all 12
  cells and on every held-out asset (gross about 0 R a trade). A new pre-registration on a higher timeframe
  (1h/4h/daily), or with the trend readings only (the only votes better than random)? Or leave it closed? Nothing
  built in the app.

### 2026-10-18 — Cosasverdes ("Tim") live-stream calls: CLOSED by Cody 2026-12-26, not finished (material merged 2026-12-13)
- [x] CLOSED by Cody 2026-12-26 (he reopens it if he wants). It would have needed: score the video calls, fold the frame and video readings
  into `Corpus/rules/cosasverdes.md`, write up the method and the result. Provisional and not re-verified: 320 hits
  of 687 scored stream calls, p about 0.09, not distinguishable from the base rate. Frames and downloads are in
  `strategy-lab-data/tim-work-paused-2026-10-18/`. Do not fetch more from YouTube (bot checks).

### 2026-10-21 — the hand-drawn trend line study, and text label placement fixed; ...
- [ ] Cody to look at text labels in the app: one on the newest bar, two on one bar, a long one. (archive 1459)
- [ ] A label's text in a script no installed font covers (Japanese on this machine) still shows (archive 1461)
- [ ] Not checked: whether a label's colour set in Properties changes anything visible (the plate (archive 1463)
- [ ] The trend line rule. One dated case separates the candidate rules: the Dow's 23 Jul 2026 (archive 1465)
- [ ] The trend line is NOT part of CF as far as can be told: CF is hidden on every frame with a (archive 1480)
- [ ] Cody to open `strategy-lab-data/trendlines/Camel cycles trend lines.json`: a copy of his (archive 1483)

### 2026-10-21 — Cipher C rebuilt as cycle lows after CF's Cycle Trading Indicator; ...
- [ ] Cody to hear it with Orca: a daily Bitcoin and an SPX chart, a weekly chart (no "daily cycle (archive 1496)
- [ ] Merge (both branches), push (the full suite runs there), restart the server: Cody's go-ahead. (archive 1498)
- [ ] CF's future cycle low range (FCLR) boxes to the right of the last bar: the chart has no future (archive 1499)
- [ ] Confluence that upgrades LOW → MID → HIGH over the bars after a low, as CF's demo shows. Ours is (archive 1501)
- [ ] A yearly cycle low has never been seen on CF's screens; ours is unchecked against it. Same for (archive 1504)
- [ ] Still estimated: NDQ, DJI, DXY, SILVER, USOIL, GDXJ, SILJ. Twelve more videos searched (archive 1517)
- [ ] "Days since Last DCL : N" is bars from the low to the last bar (Bitcoin: 46 on 7 Aug 2025 = (archive 1520)
- [ ] More of CF's look, not built: (archive 1527)
- [ ] The cancelled low's green box around the original stack (ours is a red cross on the cancelling bar). (archive 1532)
- [ ] CF puts the check under the low's own stack once confirmed; ours sits above the confirming bar. (archive 1533)
- [ ] CF's LOW / MID / HIGH text on the pending label; ours is spoken only (the tag itself is the original's since 2026-10-27). (archive 1534)
- [ ] Re-test the retired Pulse Reversal Long on `CIPHER_C.DCL Confirmed` before reviving it. (archive 1544)
- [ ] Drawing the window tint as CF's band is: only the past part is drawn. (archive 1545)

### 2026-10-21 — the Camel cycles workspace broke on load: five defects FIXED on branch ...
- [ ] Not pushed, not deployed, and Cody's running server is still on the old build. Merge, push (archive 1552)
- [ ] The GLD 1d tab's "400 (Bad Request)": the reason is unknown because the body was never read. (archive 1554)
- [ ] One Bitstamp "400 BadRequest" for BTCUSDT from the MarketFeedHub live subscription. Every (archive 1556)
- [ ] The session file already saved the DIA tab as Crypto Alpaca AAVE/USD, and dropped the Loukas (archive 1558)
- [ ] The Alpaca live stream: the log showed 409 "insufficient subscription" (the plan is IEX only) (archive 1561)
- [ ] The DIA 1d tab "freezes" and Orca crashed on it (Cody, 2026-10-21). Not explained: DIA's (archive 1568)
- [ ] `LocalBackgroundMonitor.FetchAsync` (WebHost alert poll) asks the provider for the watch's (archive 1593)
- [ ] Untested live on stocks: no stock request with the new `start`/`sort=desc` has been sent with (archive 1601)
- [ ] Re-score the dated calls in `Corpus/rules/*.md` against prices (Camel Finance's 358 first, (archive 1620)
- [ ] Fold the 35 later educator transcripts (Trader Geo's 93-minute tutorial among them) and the (archive 1625)

### 2026-10-18 — setup grader round 3, Market Cipher with Cipher SR location: DONE, No ...
- [ ] Questions for Cody (nothing applied): (archive 1633)
- [ ] Not pushed: the branch is committed locally. The full suite runs on GitHub Actions at the push. (archive 1644)

### 2026-10-18 — the cycle school: stage 2 DONE, results in ...
- [ ] Decide (Cody): fix the old `cftc-cot` downloader to choose contracts by code and stamp (archive 1654)
- [ ] Unverified: the CFTC release dates before 2026 are a holiday rule plus the CFTC's (archive 1658)
- [ ] If the design is ever revised (a new pre-registration): drop the "low due" rule (B5 found it (archive 1661)

### 2026-10-18 — the cycle school: stage 1 DONE (method, design, pre-registration); see ...
- [ ] Stage 2: build and run the 56 pre-registered tests exactly as written, results into a new (archive 1674)
- [ ] Before using COT in the score: confirm which CFTC report each `xs_cftc_*` file came from. The (archive 1676)
- [ ] Questions for Cody (nothing applied): the "90+ metrics" claim for the CF indicator is in (archive 1679)

### 2026-10-18 — macro, Fed, liquidity and sentiment data: FETCHED, point in time; see ...
- [ ] Decide on Cboe put/call after 2019-10-04. It exists only as one HTML page per day, about (archive 1700)
- [ ] Decide on NFCI as-known-then values. ALFRED returned HTTP 504 on the initial-release file. (archive 1702)
- [ ] Optional: a loader that registers the macro CSVs in the cross-series cache, so indicators can (archive 1704)

### 2026-10-18 — Cody's BTCUSDT 1D screenshot: axis tags and empty status-line plots DONE; ...
- [ ] General tag drift rule (recommendation, Cody's call). `StackScaleLabels` has no limit on (archive 1715)
- [ ] Ctrl+Up/Down still stops on a plot with no value on this chart (Cipher SR's Range/VWAP on a (archive 1723)

### 2026-10-18 — setup grader round 2, Market Cipher school: DONE, No edge; see CHANGES ...
- [ ] Question for Cody (nothing applied): in equities, the first bearish divergence exit beat (archive 1734)
- [ ] Not pushed: the branch is committed locally. The full suite runs on GitHub Actions at the push. (archive 1737)

### 2026-10-18 — setup grader for the Cipher B Buy dot: DONE, No edge; see CHANGES and ...
- [ ] The equities side results (non-vetoed dots +0.115R over a random bar in the same context; (archive 1742)
- [ ] If the grading idea is to be tried again, it needs a new dated pre-registration (the old one (archive 1746)

### 2026-10-18 — three lab defects verified and fixed: R after a stop move, HTF ...
- [ ] Re-record every engine R figure on a two-rung ladder with breakeven or trail. R is now one (archive 1752)
- [ ] Re-run the COT battery cells (`battery` v5a-v5h, BTC CFTC_COT) and `cipher-a-battery`'s COT gate (archive 1763)
- [ ] Optional: re-download the COT snapshots with the fixed `cftc-cot` so the files themselves carry (archive 1765)
- [ ] `docs/archive/SETUP_GRADER_PREREG.md` section 2.2 still lists the HTF and R caveats; it is a frozen (archive 1767)

### 2026-10-17 night — Cipher strategy re-run on the new Cipher A/B/SR: DONE; see CHANGES ...
- [ ] Delete `CIPHER_A.Buy Signal` and `CIPHER_SR.Support` from bare-bull-pulse, faber-pulse and (archive 1776)
- [ ] The 1h Cipher SR proximity result (old Cipher B +0.308R p 0.006, new +0.164R p 0.069, KAS and (archive 1782)
- [ ] CatalogueProvenance's rolling-window figures were all computed before the 2026-08-24 (archive 1784)
- [ ] The battery's cells that need retired leaves inside an AND (v23+A, v23+SR, v23+ASR, v23+ALL, (archive 1787)
- [ ] ML confidence model: retrain on the new Cipher B export when lightgbm/scikit-learn are (archive 1790)

### The work A2b creates (status unclear, check)
- [ ] Re-check what else parked behind `ShowModalAsync`. Until 2026-08-28 every line a concrete (archive 10537)

### The work A3 creates (status unclear, check)
- [ ] (F4) Read the timeout in (archive 11123)
- [ ] Teach the harness to seed a chart and credentials, which unlocks the seven unswept dialogs (archive 11126)
- [ ] Sweep controls behind `<details>` expanders and populated lists, not just the initial render (archive 11129)

### Trading dashboard decoupling (roadmap adopted 2026-08-23) (status unclear, check)
- [ ] Spec Appendix B follow-ups (separate from the decoupling): duplicate protective legs (archive 11717)

### Hosted deployment — notes back from the server (2026-08-24) (status unclear, check)
- [ ] `AudioEngine.RingBuffer<T>.Enqueue` is single-producer and now has FOUR producers (note §5b). (archive 11820)
- [ ] Process, not code: tell the server before the SDK band moves (note §4). `global.json` pins (archive 11857)
- [ ] Run the integration suite a second time under a non-empty `PathBase` (note §3). Re-checked (archive 11955)

### Money path, batch two — follow-ups filed 2026-08-24 (status unclear, check)
- [ ] A withdrawal still shares its provider instance with the order path for the length of one (archive 12255)
- [ ] No guard stops the next `WaitForAssertion` over non-render state. bUnit re-evaluates (archive 12262)
- [ ] The shared paper account still holds its creating tab's scoped `IDataService`. (archive 12273)
- [ ] API-key secrets are stored under the nickname alone, so one nickname across two providers (archive 12279)
- [ ] A failed secure-storage read makes every credential silently absent (archive 12286)
- [ ] Follow-up from the money-path batch: the quick-trade sizing seam cannot see the instrument. (archive 12299)

### Health audit — strategy engine and backtest↔live parity (grade D+) (status unclear, check)
- [ ] Two deliberate live-vs-replay divergences left open by the 2026-08-25 parity work, both in (archive 12470)
- [ ] An account selector for Schwab. Carved out of the multi-account finding closed (archive 12591)
- [ ] `StrategyEngine.AddStrategy:255`, `PauseStrategy:280-282` and `SetExecutionMode:287-289` (archive 12690)
- [ ] `StrategyEngine._pendingSignals` is written and never read — Suggestion mode has no confirmation (archive 12697)
- [ ] The announced entry price and R:R are never the ones the backtest fills at. (archive 12704)
- [ ] (amends TODO:2084/2092) Add two more copies to the hand-rolled-ATR census: (archive 12759)

### Health audit — alerts and notification delivery (grade D) (status unclear, check)
- [ ] `AlertOrchestrator` is scoped per circuit in WebHost, so two browser tabs silently delete each (archive 12978)
- [ ] The VAPID private key is written in plaintext with default permissions and the VAPID subject is (archive 12992)
- [ ] Nothing checks bar freshness, so a stale feed reads as a live market — (archive 13005)
- [ ] Two load-bearing comments describe behaviour the code does not have. (archive 13011)
- [ ] (amends TODO:1281) That entry says "Adding or deleting an alert produces no feedback and (archive 13019)

### Health audit — market-data flow (grade C+) (status unclear, check)
- [ ] Opt the providers into the cancellable fetch, one at a time. Carved out of the (archive 13152)
- [ ] `DataOrchestrationService` issues a live order-book network request on every single data update, (archive 13168)
- [ ] The provider-timeframe verification only catches data that is too FINE, never too COARSE (archive 13178)
- [ ] The tab-switch handler assigns the composite market string to the SUB-TYPE field (archive 13188)
- [ ] `MarketFeedHub.TryStartFeedLiveAsync` reports `Started` when it lost the race and threw its (archive 13217)
- [ ] `ChartFeed`'s cap-trimming loops reallocate the entire backing array once per bar (archive 13226)
- [ ] Two `CancellationTokenSource`s are replaced without being disposed, once per tick and once per (archive 13234)
- [ ] `DataService`'s constructor takes an `IPluginLoaderService` it drops on the floor and stores an (archive 13240)

### Health audit — SDK and the 16 market-data / trading provider plugins (grade B-) (status unclear, check)
- [ ] The SDK is not dependency-free, contradicting `docs/CODEBASE_KNOWLEDGE_BASE.md:30`. (archive 13546)

### Health audit — analytics / alternative-data plugins (grade C) (status unclear, check)
- [ ] (amends TODO:5825-5834) `ProviderFetchOhlcvTests.cs` gives the analytics plugins one (archive 14187)

### Health audit — indicators (grade C+) (status unclear, check)
- [ ] A parameter can silently flip a component from causal to look-ahead, and the declaration cannot (archive 14400)
- [ ] `CipherSProvider.cs:193-213` sorts a freshly allocated copy of the whole rolling window on every (archive 14431)
- [ ] `IndicatorService.cs:151-201` and `IndicatorEngine.cs:46-51` call `provider.GetIndicators()` on (archive 14438)
- [ ] `AccessibleTrader.Sdk/Indicators/IndicatorMath.cs` has no unit test. It is the shared library — (archive 14469)
- [ ] The causality guard has two remaining structural blind spots its own doc does not name: (archive 14482)
- [ ] Comments that are actively wrong and load-bearing. `RegimeProvider.cs:106-107` — "seeded with (archive 14491) 2026-11-21: the Regime, Value Deviation and Hurst comments corrected (dba9c00a); `IndicatorCausalityTests`' blind-spot list is still stale.
- [ ] `IndicatorStateMapper.cs:28-30` maps provider output to components by substring in both (archive 14505)
- [ ] (amends TODO:2084) `CipherCProvider.cs:819-831` re-implements Hull MA next to (archive 14525)

### Health audit — accessibility layer (grade B-) (status unclear, check)
- [ ] A chart load failure still cannot say WHY. Filed out of the 2026-08-27 MEDIUM batch, which (archive 14858)
- [ ] Sub-pane navigation names no pane on the first feedback event of a session. Filed out of (archive 14865)
- [ ] Five price/size formatters coexist in the speech layer. `SpeechPriceFormatter.FormatPrice` (archive 14873)
- [ ] (amends TODO:960-968) Those citations have drifted ~17 lines since the 2026-08-23 edits: the (archive 14885)
- [ ] The speech-layer components that still have no tests. Carved out of the (archive 14918)
- [ ] The candle-summary tests assert only the *bullish* prefix (archive 14928)

### Health audit — workspace state, settings, persistence (grade C+) (status unclear, check)
- [ ] `ImportVisualProfile`/`ImportAudioProfile` mutate live state objects without dispatching — (archive 15105)
- [ ] `SettingsManager`'s `JObject` is mutated from multiple threads with no lock — (archive 15122)
- [ ] `WorkspaceConfiguration` has no schema version, and an indicator that no longer exists is restored (archive 15132)
- [ ] `CaptureConfig` mutates the live series during a save — `WorkspaceLibraryService.cs:205-209`. (archive 15144)
- [ ] `AtomicFile` never fsyncs the parent directory and never cleans stale temps — (archive 15170)
- [ ] `AppDbContext` declares an index identical to its primary key, and its fallback path ignores the (archive 15178)
- [ ] `MarketFeeds.GetBarsAsync` drops its `CancellationToken` at the fetch — (archive 15185)
- [ ] Indicator parameters round-trip through the ambient culture and are re-parsed as invariant — (archive 15190)
- [ ] (amends TODO:4495-4497) "`WorkspaceStore` immutable snapshots. Replace direct property mutation (archive 15201)

### Health audit — audio engine and sonification (grade C+) (status unclear, check)
- [ ] A self-terminating voice is deactivated with no release fade, and the note envelope's (archive 15271)
- [ ] The engine's `DataIndex` → `PointReached` plumbing is dead, and per-frame work in the render loop (archive 15310)
- [ ] `WebHostAudioDriver` is `AddScoped` — one `AudioEngine`, one OS thread and one `pw-cat` child (archive 15321)
- [ ] The audio callback runs on the general .NET ThreadPool on Windows, under a lock — (archive 15357)
- [ ] `WebHostBrowserAudioSink`'s class doc is actively wrong about its own lifetime — (archive 15367)
- [ ] Playback tempo is `Task.Delay` with no clock anchoring, so it drifts and quantises — (archive 15373)
- [ ] Two `CancellationTokenSource` leaks in the playback path. `AudioSequencer.Stop:554-559` does (archive 15381)
- [ ] `SonifyProfile` and `SonifyHeatmap` are the only sonifiers that never pan, and `SonifyHeatmap` (archive 15386)
- [ ] `AudioDiagnosticTests.Coordinator_ShouldCoalesce_RapidStateChanges:84-119` asserts nothing and says (archive 15395)
- [ ] (amends TODO:1024) The no-output-limiting item understates the measurement: 20 sine voices at (archive 15401)

### Health audit — chart rendering, drawing tools, coordinate math, theming (grade C+) (status unclear, check)
- [ ] `ExtendLeft`/`ExtendRight` are accepted and ignored — (archive 15529)
- [ ] Audio series volume is used as the heatmap's visual alpha — `HeatmapRenderer.cs:35-36`. (archive 15548)
- [ ] The pane-divider drag uses a hardcoded 600 px container height that is never updated — (archive 15555)
- [ ] Zone-band shading and zone audio are two independent declarations with nothing keeping them in (archive 15562)
- [ ] The TBD "distribution ≥ 0.5" tint has no non-visual counterpart — `ChartRenderer.cs:391-424`. (archive 15573)
- [ ] `RenderZoneBand`'s new-level test uses a signed threshold — `StandardRenderers.cs:1134`. (archive 15581)
- [ ] Crosshair value labels are drawn on a hardcoded dark plate with theme-coloured ink — (archive 15588)
- [ ] The colour-vision-safe override reaches only candles and directional bars — (archive 15598)
- [ ] Candle bodies vanish at wide zoom — `StandardRenderers.cs:195`. (archive 15607)
- [ ] A render failure is logged but never spoken — `ChartRenderer.cs:269-273`, (archive 15620)
- [ ] Dash `SKPathEffect`s are disposed at two of four creation sites — `StylingService.cs:69,76` and (archive 15628)
- [ ] Heikin-Ashi is recomputed over the entire history three times per keystroke — (archive 15636)
- [ ] Two crosshairs are drawn on the main pane every frame — `OverlayLayer.cs:24-40` and (archive 15643)
- [ ] A formation whose trigger is off-screen also loses its floor and its target — (archive 15679)
- [ ] Area fills stretch across the empty right margin — `StandardRenderers.cs:267-270`. (archive 15684)
- [ ] Stale constructor comment — `ThemeService.cs:58`. "fall back to HighContrastDark if not set" (archive 15700)
- [ ] (amends TODO:3665 / 5105 / 5521) TODO:3665 ("shared coordinate math consolidated into (archive 15714)

### Health audit — hosted WebHost, auth, multi-user security (grade B) (status unclear, check)
- [ ] `Register` has no email confirmation and anyone can register any address — (archive 16122)

### Health audit — StrategyLab research methodology (grade B-) (status unclear, check)
- [ ] `ExitCommand.cs:164-165` asserts trades do not overlap; for at least four of the eight exit rules (archive 16273)
- [ ] `ExitCommand`'s stop and target rules exit at the trigger bar's CLOSE, not at the stop or target (archive 16284)
- [ ] `TradingCrossCommand`'s fill-timing comment contradicts its own code by one bar (`:168-172` vs (archive 16292)
- [ ] `TradingCrossCommand.RunEras` leaks the next era into the first era's result (`:472-476`). (archive 16303)
- [ ] `TradingCrossCommand.RunDca:273` computes DCA's CAGR as `(finalValue / totalDeployed)^(1/years) - (archive 16312)
- [ ] Two commands derive a noise seed as `base + hash % 1000`, guaranteeing correlated noise across (archive 16320)
- [ ] `LabStats.PermutationP` silently computes a wrong statistic when `nA + nB > pool.Length`, and it (archive 16331)
- [ ] `XsMomentumRobustness.cs:66` and `:72` carry two undocumented magic constants inside the cost model (archive 16342)
- [ ] `ml/train.py:39-46` splits chronologically but applies no purge or embargo, and the split boundary (archive 16350)
- [ ] `OnChainCommand.cs:248-249` prints a dynamically-counted metric total next to two hardcoded (archive 16359)
- [ ] `GateCommand.cs:52` holds mutable static accumulator state (`_barsSeen`, `_crossBarsOpen`, (archive 16365)
- [ ] `ExitCommand.SignalExitAt:269-273` recomputes the full `ZScore` array on every bar of every trade (archive 16370)
- [ ] `WalkForwardCommand` blemishes (the strongest command in the file set, recorded so they are not (archive 16376)
- [ ] Cost model absent from most commands. No costs in `xsmom` (disclosed at (archive 16381)
- [ ] The forward universe recorder holds two days and there is a gap. `universe-archive/` contains (archive 16389)
- [ ] `RegimePersistenceCommand:187,312,338` hardcodes 252 bars/year for crypto too. Every use is a (archive 16393)
- [ ] The lab has no machine-readable output mode, which is its biggest accessibility gap. (archive 16396)
- [ ] (amends TODO:2028) The permutation-clamp count is wrong: it says "four commands" and there are (archive 16408)
- [ ] Have each command print its own test count and a Bonferroni threshold, the way (archive 16510)
- [ ] Commit content-addressed snapshots for the samples that back a recorded edge, and (archive 16517)
- [ ] The 59 lab files with zero test references, and the absent arithmetic guards. Carved (archive 16525)

### The scrollback smear (reported from use, 2026-08-25) (status unclear, check)
- [ ] The heatmap series has the same prepend bug and is not covered by that fix. (archive 16598)
- [ ] Known full-suite flake: `ModalDisposeLeakTests.Dialog_DisposeReleasesEveryEventBusSubscription` (archive 16785)

### Causality for scripted indicators — closed 2026-08-25 (status unclear, check)
- [ ] Nothing consults `ICustomIndicatorRegistry.IsPublishable` yet, because nothing publishes (archive 16849)
- [ ] The strategy probe hands over an empty `ActiveSeries`, so an indicator-reading strategy is (archive 16890)

### Open (status unclear, check)
- [ ] A script strategy cannot reach the host services a script strategy might want. Filed out (archive 17032)
- [x] Pine dialect fidelity was not assessed. `Core/PineScript/PineTranspiler.cs` (649 lines) (archive 17132). Closed 2026-12-22: the transpiler is removed (Pine design D8); Pine now runs through the parser, binder and runtime in `Core/PineScript/`, checked against TradingView captures (`docs/PINE_COVERAGE.md`).

### Still open from the patch's own list (status unclear, check)
- [ ] The impossible tab. Nothing validates a symbol/provider pair on workspace restore — (archive 17279)

### Ship-blockers — data pipeline — FIRST TWO FIXED 2026-08-22 (status unclear, check)
- [ ] `OhlcvStore` can write bars that were never real, and being insert-only can never repair (archive 17461)
- [ ] `EventBus` has no exception isolation between subscribers. `Publish` is (archive 17472)
- [ ] `DataState.LiveStreaming` is unreachable; the pipeline reports `Initializing` while (archive 17477)
- [ ] `AnalyticsDataResolver` ignores its `asset` parameter, so requesting ETH returns BTC (archive 17495)
- [ ] Live ticks never recalculate indicators. `DataManager.OnFocusedFeedUpdated` deliberately (archive 17500)
- [ ] Zero-price bars are silently deleted from every fetch. (archive 17506)
- [ ] `"1y"` datasets are unchartable with a misleading error. `MyDataProvider` advertises (archive 17511)
- [ ] Two `MyDataStore` instances over one user directory destroy each other's imports. (archive 17516)

### Ship-blockers — indicator lookahead (the backtest-validity cluster) — ALL SIX FIXED 2026-08-21 (status unclear, check)
- [ ] `ScreenerService.ReadColumns` still reads a component value by descriptor without consulting (archive 17559)
- [ ] Surface `ConditionEvaluator.LastDegradation` in the UI. Some strategies (archive 17569)
- [ ] `IchimokuProvider.cs:264-266` — the Chikou Span array is a raw 26-bar future price, exposed (archive 17623)
- [ ] `CipherAProvider.cs:400-427` — Cipher A's divergences are still stamped at the pivot bar; (archive 17632)
- [ ] `CipherSRProvider.cs:245,299,321` — the historic "Cipher SR backtest lookahead" is still (archive 17641)
- [ ] `SwingStructureProvider.cs:196-201` contradicts its own class doc. The doc at `:37-40` (archive 17647)
- [ ] `SwingStructureAnalyzer.cs:141-159` — pass 2 retroactively deletes swings, so the same bar (archive 17653)
- [ ] The only causality test in the codebase is vacuous. VERIFIED — (archive 17661)

### Ship-blockers — indicator computation (status unclear, check)
- [ ] `IndicatorEngine.cs:127-133` — on a same-bar tick the buffer is handed to the provider (archive 17681)
- [ ] `IndicatorResultBuffer.cs:65,75` zero-fills where the codebase's own stated convention is (archive 17694)
- [ ] `SkenderCalculationCore.cs:193-201` — ten registered Skender indicators resolve to no method (archive 17699)
- [ ] NOT IN THE AUDIT — seven more Skender indicators resolve fine and then write to component (archive 17706)
- [ ] `SkenderCalculationCore.cs:172-178` — every Skender indicator's live bar is recomputed from (archive 17732)
- [ ] `SkenderCalculationCore.cs:173-178` reads uninitialised `ArrayPool` memory. The temp buffer (archive 17738)
- [ ] `SkenderCalculationCore.cs:139-157` — the synthetic `__CROSSOVER`/`__SQUEEZE` flags are (archive 17742)
- [ ] `CoinMetricsProvider.cs:204` — daily metrics are stamped at the START of the day they (archive 17746)
- [ ] `Plugins/Analytics/…Cftc/CftcProvider.cs:197` — COT "release date" is a synthesised (archive 17751)
- [ ] `OpenInterestProvider.cs:203` and `CrowdingIndexProvider.cs:258` — zero-valued OI rows are (archive 17755)

### Indicator correctness — HIGH (status unclear, check)
- [ ] `BarDetailService.cs:227-282` — both indicator narrative facts are dead code. (archive 17763)
- [ ] `IndicatorContextAnalyzer.cs:85-91` — the Money Flow Wave thresholds are calibrated to a (archive 17769)
- [ ] `IndicatorContextAnalyzer.cs:197-213` — `DetermineZone` never compares price to a band. (archive 17773)
- [ ] `CipherSProvider.cs:96-109` speaks unhedged trading instructions — *"strong DCA (archive 17777)
- [ ] `CipherSRProvider.cs:448-455` — pivot speech scans FORWARD to report a touch count from the (archive 17786)
- [ ] `AnchoredVwapProvider.cs:142-163` anchors to the confirmation bar, not the pivot, silently (archive 17793)
- [ ] Skender component names that resolve to nothing or to duplicates. `Vip`/`Vim` on Vortex (archive 17796)
- [ ] `IndicatorMath.cs:141-151` — `ComputeStochRsi` fabricates 50.0 across the entire RSI (archive 17808)
- [ ] `FundingRateProvider.cs:60` (+ OpenInterest, Crowding — verbatim triplicate) mangles (archive 17812)
- [ ] `CrossSeriesCache.cs:97,153` — no TTL on success, no negative caching on failure. A (archive 17817)
- [ ] `CoinMetricsProvider.cs:279` attributes ETH's on-chain metrics to a BTC chart whenever the (archive 17822)
- [ ] `CotPositioningProvider.cs:281` starts emitting Crowded markers off a 5-sample population (archive 17825)
- [ ] Chart-pattern geometry defects. `ChartPatternDetector.cs:388-391` — the H&S neckline (archive 17833)
- [ ] `ChartPatternNarrator.cs:189-190` — the exact wording defect the class doc at `:199-207` (archive 17841)

### Ship-blockers — audio and speech (status unclear, check)
- [ ] Component metadata has no way to say "this value is a price." The fix above changed the (archive 17876)
- [ ] Saved workspaces persist `SpeechTemplate`, so existing users keep the old `{value:F2}` (archive 17883)
- [ ] Zone-proximity speech overwrites the bar reading on the web head. VERIFIED as a second (archive 17930)
- [ ] Component-context speech reads RAW OHLC under Heikin-Ashi. `NavigationFeedbackManager` (archive 17955)
- [ ] Muting is not absolute for Cloud components. `NavigationSonifier:352` and (archive 17963)
- [ ] `LevelCrossingMonitor` ignores series mute and every volume tier. `:113` filters on (archive 17971)
- [ ] The earcon round-robin overwrites the "dedicated" cross-chirp and level-cue slots. (archive 17988)
- [ ] No output limiting anywhere. `AudioEngine:621-624` writes `leftSum * _masterGain` (archive 17994)
- [ ] The volume bed and the candle body play the same two pitches. (archive 18001)
- [ ] `AutoNarrationService:179` re-introduces the F2 bypass the router redesign removed. A (archive 18010)
- [ ] Hitting the first or last series is a silent no-op. `NavigationEngine:178-190` clamps and (archive 18024)
- [ ] `SoundPatchLibrary` mutates a plain `List<SoundPatch>` that the navigation path enumerates. (archive 18028)

### Ship-blockers — UI and accessibility (status unclear, check)
- [ ] Every feedback message is spoken twice, and F2 silences only one of the speakers. (archive 18180)
- [ ] The assertive double buffer fails on even-numbered batches. `MainLayout.razor:186-194` (archive 18186)
- [ ] `role="menu"` popups are counted as open modals but are not covered by the Tab trap. (archive 18193)
- [ ] Keyboard rebinding cannot capture any modifier chord. `captureNextKey` registers on (archive 18199)
- [ ] The inline stop-loss / take-profit editor opens with `autofocus`, which browsers ignore for (archive 18205)
- [ ] `LoadWorkspaceModal` arrow keys change the highlight silently. `:96-120` implements a (archive 18211)
- [ ] `OrderBookModal` rows are `@key`ed on price, so a live depth update destroys and recreates (archive 18216)
- [ ] The chart's failure state is visual-only. `ChartArea.razor:128-149` puts "Connection (archive 18228)
- [ ] ~15 modals render status text into a `role="status"` region created in the same render as (archive 18233)
- [ ] Silent early returns. `TradingDashboardModal:788` returns before `_isVisible = true` when (archive 18258)
- [ ] MAUI: `MainPage.xaml.cs:61-129` subscribes on every `OnHandlerChanged` and unsubscribes only (archive 18288)
- [ ] MAUI: the Android hardware-keyboard bridge is dead for navigation keys and double-dispatches (archive 18294)
- [ ] MAUI: `TrayIconService.cs` is the highest compile risk in the tree. Behind `#if TRAY_ICON`, (archive 18307)
- [ ] MAUI: `BlazorAudioDriver.cs:205-213` (Android) exits its PCM push loop on (archive 18311)
- [ ] Two copies of `app.css` (763 and 782 lines) differing by exactly two hunks — and the (archive 18314)
- [ ] `.sr-only` is defined only inside `TradingDashboardModal`'s `<style>` block but used by (archive 18317)
- [ ] Three independent modal-open counters (`keyboard.js`, `CommandDispatcher`, (archive 18320)
- [ ] `role="dialog"` markup is copy-pasted 25 times. `ModalBase` captures the *event* contract (archive 18328)

### Ship-blockers — trading providers and the SDK order contract (status unclear, check)
- [ ] Tradier equity sides ignore position effect: `sell` vs `sell_short`, `buy` vs (archive 18578)
- [ ] `ReconnectingWebSocket` — three defects in the SDK's shared socket. `SendAsync` is (archive 18687)
- [ ] `KrakenFuturesProvider.cs:367` silently turns an IOC request into a GTC order — it sets (archive 18693)
- [ ] `InteractiveBrokersProvider.cs:649-668` auto-confirms every IBKR risk warning — up to 8 in (archive 18699)
- [ ] `PolygonProvider.cs:126-131` hardcodes the 15-minute-delayed WebSocket while (archive 18702)
- [ ] `FinnhubProvider.cs:155` processes only the last trade in each batched frame (archive 18706)
- [ ] Capability flags declared with nothing behind them. IB declares `L2` and does not implement (archive 18709)
- [ ] `BaseMarketDataProvider.GetCapability<T>` returns null for everything except market data, (archive 18717)
- [ ] No `CancellationToken` on `IMarketDataProvider` or `ITradingProvider`, while (archive 18738)
- [ ] `BarBucketConsolidator.cs:52` drops every negative-valued tick (`tick.Open > 0 && …`), so (archive 18742)
- [ ] `ProviderResult<T>` has zero callers repo-wide, and `ProviderErrors`/`SurfaceError` has (archive 18841)

### Duplication swept 2026-08-22, and what the sweep found (status unclear, check)
- [ ] 36 copies of the indicator parameter accessors, in 15 distinct implementations, and they (archive 19012)
- [ ] `ValueDeviationProvider.Ema` is a different algorithm from every other EMA in the tree. (archive 19030)
- [ ] Three near-identical JSON-backed list stores. `JsonScreenerLibrary`, (archive 19044)

### Correctness / duplication debt found by this audit (status unclear, check)
- [ ] `VolumeProfileLevelProvider:61` silently falls back to a known future-leaking profile. (archive 19067)
- [ ] Three candle classifiers — and the 2026-08-20 entry understates it on two counts. That (archive 19075)
- [ ] ATR is hand-rolled five times with different warmups. `ChartPatternDetector.cs:675-699` (archive 19104)
- [ ] Signal polarity is classified twice and they disagree. `NavigationSonifier.IsPositiveSignal` (archive 19130)
- [ ] Order-failure classification exists three times in three non-equivalent forms. (archive 19150)
- [ ] "Order placed" is spoken unconditionally, including for orders the broker refused. (archive 19159)
- [ ] A forced liquidation is announced as an ordinary fill. `PaperTradingProvider` builds (archive 19163)
- [ ] Paper order updates are published synchronously while the account lock is held. `Emit` → (archive 19168)
- [ ] Stops and take-profits fill at the trigger even when the bar gapped through it. (archive 19182)
- [ ] Realized P&L excludes fees, so the spoken result of a trade is wrong by the round-trip (archive 19187)
- [ ] `GetBalancesAsync` nets a short against a long in the same base asset, so a BTC/USDT long (archive 19189)

### Documentation drift (status unclear, check)
- [ ] README is two to three releases stale in its most prominent sections. Line 14 still says (archive 19283)
- [ ] `ServiceCollectionExtensions.cs:487-490` (WebHost) describes a silent unsandboxed (archive 19307)

### Untested code that decides money, security, or research truth (status unclear, check)
- [ ] The block bootstrap is non-circular, so the sample edges are under-drawn. Found while (archive 19668)
- [ ] Zero tests for (MOSTLY CLOSED 2026-08-22 — five clusters tested, two remain): (archive 19766)

### Flake risk (status unclear, check)
- [ ] OBSERVED 2026-08-25 — `LinuxBwrapSandboxTests.A_script_cannot_read_the_hosts_environment` (archive 19905)
- [ ] No time abstraction anywhere. Every timeout, throttle, debounce, poll interval and (archive 19958)

### Tests that should exist and do not (status unclear, check)
- [ ] Orphaned legs after a manual close: close the position, drive price to the stop, assert no (archive 20031)
- [ ] The focused pump must not deliver a tick for a different identity. Set focus to B, push an (archive 20033)
- [ ] Replace `DataOrchestratorResilienceTests`' hand-copied `Transition` switch with a test (archive 20062)

### Open after the 2026-08-20 hosted-tier and audio batch (status unclear, check)
- [ ] `trader_local.db` is not under `Accounts__DataRoot`. It resolves to (archive 20243)
- [ ] `OhlcvStore` has no schema migration path. `EnsureCreated` will not alter an existing (archive 20248)
- [ ] Server-side state migration for existing hosted installs. Workspaces, `alerts.json` and (archive 20251)
- [ ] The analytics cache key has no user or credential dimension. Correct today — hosted keys (archive 20263)
- [ ] Three candle classifiers. `BarDetailService.ClassifyBar`, (archive 20266)
- [ ] Upper and lower wicks share a waveform. They are now correctly distinguished by pitch (archive 20271)
- [ ] `AccessibleTrader.BlazorClient` cannot be built on this machine (`NETSDK1147: (archive 20282)

### Terminal / lab split (2026-08-01) (status unclear, check)
- [ ] Bundle export from the terminal. Import exists; the app can only write the old (archive 20306)
- [ ] Per-spec confirmation before starting an `ExecutionMode.Auto` import. The count (archive 20309)

### Platform tiers + signal service — designed, not built (2026-08-02) (status unclear, check)
- [ ] `CoinMarketCapProvider` — now optional. Only worth it for fields CoinGecko lacks (archive 20346)
- [ ] `SecEdgarProvider`, `GdeltProvider` — larger, gated on the revision-breadth result. (archive 20348)
- [ ] Signal service LAST, when there is more than one control-tested edge to serve. (archive 20349)

### Company / macro data layer — designed, not built (2026-08-02) (status unclear, check)
- [ ] Start the GDELT recorder. (archive 20374)
- [ ] First test if the layer is greenlit: analyst estimate revision breadth, through the (archive 20375)

### Post-2.0 polish batch (2026-07-26) (status unclear, check)
- [ ] CoinGlass + extra trading brokers (Tastytrade / Bybit / Kraken Futures / (archive 20421)

### Provider system — quality pass (2026-07-24 → 07-25) (status unclear, check)
- [ ] Coinbase live candle volume. Live candles are synthesized from the (archive 20443)
- [ ] MEXC live-price responsiveness on thin markets. The live title price is (archive 20448)
- [ ] Migrate the other crypto providers onto the shared REST base. MEXC uses (archive 20456)

### Follow-ups (status unclear, check)
- [ ] Keyed-feed DataManager refactor if tick-level background evaluation is ever (archive 20547)
- [ ] Auth: HaveIBeenPwned password validator — k-anonymity range API, (archive 20591)
- [ ] Ops: systemd `UMask=0077` drop-in on the hosted unit so future files (archive 20600)
- [ ] FINRA Query API short-interest metric (needs free dev registration — Cody). (archive 20612)
- [ ] Tiered RiskPercent by setup quality (2-tier, evidence-based) in RiskPlan. (archive 20613)
- [ ] Sector risk governor as an optional *enforcing* mode (default stays warn-only). (archive 20614)
- [ ] Pre-registered lab test: wider ladder (3R/6R or trail) for the gated v23 variants. (archive 20615)
- [ ] Schwab streamer ACCT_ACTIVITY (~2-3d, riskier) — requires the full Schwab (archive 20637)
- [ ] MAUI native window title: add the live price (WebHost browser-tab title has it, (archive 20642)

### [2026-07-22] — Local background monitoring core (SHIPPED) (status unclear, check)
- [ ] Factory sound bank — Cody's event WAVs as bundled defaults per earcon key (archive 20659)

### [2026-07-22] — My Data: CSV import (Wave 2 CSV item SHIPPED) (status unclear, check)
- [ ] Windows tray VERIFY — MAUI head close-to-tray (H.NotifyIcon.Maui 2.3.0, (archive 20700)
- [ ] xlsx import — future; needs a spreadsheet-parsing dependency. The (archive 20718)

### Mute-tier redesign (the F-key row) (~2-3d total, ship as one coherent change) (status unclear, check)
- [ ] Shift+F4 dedicated braille display picker modal — PARTLY CLOSED 2026-09-06. (archive 20743)

### Follow-ups raised by this pass (status unclear, check)
- [ ] Mexc full contract enrollment after per-plugin dependency folders land. (archive 20791)

### Still open (the honest remainder) (status unclear, check)
- [ ] Native touch layer — iOS adjustable `UIAccessibilityElement` + rotor (archive 20828)
- [ ] Play range — sequencer needs an end-index concept; shift+click summary (archive 20835)
- [ ] Price-axis drag to scale (needs a manual y-range override in state); (archive 20837)
- [ ] "Recent events" visual journal ticker (visual earcons cover the alerting half). (archive 20839)

### Phase D remaining (deferred, tracked) (status unclear, check)
- [ ] "Recent events" visual ticker surfacing the Journal ambiently (deaf/HoH). (archive 20878)

### Phase C second pass (native, deferred — needs macOS + physical devices) (status unclear, check)
- [ ] iOS: `UIAccessibilityElement` with adjustable trait over the canvas (archive 20908)
- [ ] Android: `ExploreByTouchHelper` virtual nodes (adjustable first; per-pane (archive 20911)
- [ ] On-device VoiceOver + TalkBack verification of the shipped web layer inside the (archive 20913)
- [ ] JS test infra (Vitest) so the gesture state machine gets direct tests (Tier-4). (archive 20915)

### Phase B second pass (deferred, tracked) (status unclear, check)
- [ ] Price-axis drag to scale; time-axis drag to zoom; double-click axis to reset. (archive 20956)

### Deliberately deferred (tracked, not forgotten) (status unclear, check)
- [ ] Plugin trust manifest cryptographic signing (hash-based TOFU fine until (archive 20999)
  2026-12-19: users now trust third-party plugins one at a time in Settings, Plugins (by SHA-256,
  saved in their own data folder); signing would let a known author's updates through without asking
  again. Still not a sandbox: a trusted DLL runs with full trust (SDK_GUIDE section 7).
- [ ] Per-user (post-auth) rate limiting. (archive 21001)
- [ ] CAPTCHA-alternative / accessible fallback flow on 429 for shared-IP users. (archive 21002)

### Open (status unclear, check)
- [ ] Multi-layer patch preview vs component parity — verify by ear that the (archive 21117)
- [ ] `AudioSequencer.BuildVoicePlan` slot packing / budget-overflow / (archive 21129)

### Medium-value tests still pending (status unclear, check)
- [ ] `WebHostProgramStartupSmokeTests` (1 case) — boots host via (archive 21270)
- [ ] `DiagJournalEndpointTests` (2 cases) — empty / newest-first. (archive 21274)

### WebHost phases — L5 / L6 / L7 / L8 / L9 (L6 docs is the only one still open) (status unclear, check)
- [ ] L8 — Desktop shell. SKIPPED per user choice (2026-05-16). (archive 21345)
- [ ] Shared connection pool keyed by symbol (per-visitor upstream connections are (archive 21362)
- [ ] Follow-ups: transactional email (confirmation + password reset); tier (archive 21372)

### Cosmetic + known issues (status unclear, check)
- [ ] Chart pixel density. Server renders at fixed 1280×720; CSS (archive 21378)
- [ ] Drawing-tool mouse interactions in browser. With the chart (archive 21396)

### Empirical verification (status unclear, check)
- [ ] PgDn/PgUp cycle skips price-line and produces sensible top/bottom (archive 21516)
- [ ] F4 pause resumes cleanly after workspace identity change (auto-reset). (archive 21518)
- [ ] Pan keys empirically belong to graphic vs strip on the actual device. (archive 21519)
- [ ] Strip X-value timeout (~1.5 s) feels right under live arrow nav. (archive 21522)
- [ ] Body+wick+gap structure is tactile-distinguishable at 4 dot rows (archive 21523)
- [ ] Dot Pad X on-device verification. The Dot Pad X is supported (same (archive 21526)

### Out of scope (deferred to future iterations) (status unclear, check)
- [ ] 3-pane mode. F-key chord toggle (e.g. F12) cycling 1 / 2 / 3 (archive 21536)

### Empirical verification (after each ship) (status unclear, check)
- [ ] Splash actually centers in 60×40 with the chosen font table. (archive 21552)
- [ ] PgDn/PgUp cycle skips price-line and produces sensible top/bottom (archive 21553)
- [ ] F4 pause resumes cleanly after workspace identity change (auto-reset). (archive 21555)
- [ ] Pan keys empirically belong to graphic vs strip on the actual device. (archive 21556)
- [ ] Strip X-value timeout (~1.5 s) feels right under live arrow nav. (archive 21557)

### Important security (status unclear, check)
- [ ] Sign ScriptWorker.exe + plugin DLLs. Use a code-signing cert; verify (archive 21728)
- [ ] Coinbase + remaining-providers credential-checkout migration. (archive 21731)
- [ ] CPU quota uses sliding window. `OutOfProcessScriptHost.cs:262-301` (archive 21735)
- [ ] Sync-over-async cleanup (3 sites). `StrategyAutoLoader.cs:73-74` (archive 21738)

### Build-system safeguards (status unclear, check)
- [ ] RCL platform-code Roslyn analyzer. Error on (archive 21745)
- [ ] DI lifetime validator. Add a startup pass that walks the registered (archive 21749)

### Documentation (status unclear, check)
- [ ] Customer-facing README rewrite. Current README is 90% architecture. (archive 21756)
- [ ] USER_GUIDE coverage gaps. Add sections for: strategy building, (archive 21759)
- [ ] Sample plugin DLL. Ship `Plugins/Samples/SimpleRsiProvider.cs` (or (archive 21762)
- [ ] `Tests/README.md` — fixture conventions, `BlazorTestHarness` recipe, (archive 21765)

### Architectural follow-ups (post-1.0; large) (status unclear, check)
- [ ] God-modal split. `PropertiesModal.razor` (826 lines), (archive 21770)
- [ ] `WorkspaceStore` immutable snapshots. Replace direct property (archive 21775)
- [ ] Plugin manifest v2. Version, signature chain, capability declaration (archive 21778)
- [ ] Modal close-on-Esc + open-on-app-key as single dispatcher cases. (archive 21781)
- [ ] Per-strategy timeout override. `OutOfProcessScriptHost` (archive 21783)

### Genuinely-future research (unblocked, not backlog) (status unclear, check)
- [ ] AssetClassifier on equity snapshots. Pull TSLA/AMZN/SPY via the Alpaca (archive 21819)
- [ ] `v23r-SRRES` fires ZERO times in nine years and is a broken cell, not a null. (archive 21853)
- [ ] v23or weekly cross-asset. OR-gate may broaden coverage on smaller-cap (archive 21869)

### Open follow-ups for v22 (revised after walk-windows analysis) (status unclear, check)
- [ ] Default `walk-windows` over `walk` for strategy validation. (archive 22151)
- [ ] ConfirmThreshold sweep — try 0.5, 0.6, 0.7, 0.8 on v22-LONG (archive 22158)

### Open follow-ups for the timeframe work (status unclear, check)
- [ ] Cross-asset 1d rolling-window for v22-LONG. Walk-windows says (archive 22210)
- [ ] Weekly confirmation across other markets. With adaptation, (archive 22215)
- [ ] Score-component adaptation review. The current weekly (archive 22219)

### Remaining follow-ups (optional, no security impact) (status unclear, check)
- [ ] On-device / on-AppContainer integration tests — a test (archive 23044)

### Next priorities (broader codebase audit — 2026-04-17) (status unclear, check)
- [ ] Toolbar button labels showing raw shortcut keys (surfaced (archive 23125)
- [ ] Phase 5 v2: order book large-order detection. Adaptive (archive 23133)

### Open gaps — next session (status unclear, check)
- [ ] Delete redundant BNVISION_FUNDING / BNVISION_OI lab providers — now duplicating what Core FUNDING_RATE / OPEN_INTEREST provide. Stil... (archive 23204)

### Strategy work — future (status unclear, check)
- [ ] Cross-asset matrix rerun with v18 asset-aware: once Core providers accept `__symbol`, re-run v18 on ETH/SOL/XRP/DOGE in LIVE mode to... (archive 23211)
- [ ] v13/v14/v15 cross-asset walk-forward — never tested on non-BTC. May reveal additional survivors or confirm BTC-specialist pattern. (archive 23212)

### Research / Next Session (status unclear, check)
- [ ] Adaptive WT thresholds for Cipher B — dynamic OB/OS levels based on oscillator's own distribution (percentile-based) (archive 23260)
- [ ] Pulse indicator simplification — consider decomposing v1/v2/v3 signal tiers into strategy conditions (archive 23261)
- [ ] Phase 12 Session 3 — v9 backtest + thesis validation (archive 23262)

### Phase 11 Audit Fixes (2026-04-07) — DONE (status unclear, check)
- [ ] Custom Script tab Roslyn strategy persistence — Roslyn-compiled strategies still aren't saved as `StrategySpec`s. (archive 23394)

### Session 3 — v9 backtest + thesis verdict (planned, next session) (status unclear, check)
- [ ] Test the refactor + CrowdingIndex end-to-end — confirm shared cache means no duplicate fetches when multiple cross-series indicators... (archive 23427)
- [ ] Run v9 backtest on BTC/USDT 1h Bitstamp, recent 30-90 day range (OKX history depth) (archive 23428)
- [ ] Verdict on the strategy thesis — does v9 produce materially different walk-forward metrics than v7/v8? (archive 23429)

### Session 4 — Glassnode + multi-asset (deferred) (status unclear, check)
- [ ] `GlassnodeProvider` plugin — when API key is purchased. Deep history (back to 2019) for funding/OI/sentiment. Same source-name swap... (archive 23433)
- [ ] Multi-asset support — once Glassnode is in or v9 thesis validated, expose `Source` and `Symbol` as string parameters on each cross-s... (archive 23434)

### Session 5 — Glassnode plugin (deferred — paid) (status unclear, check)
- [ ] `GlassnodeProvider` — when API key is purchased. Same pattern as OkxDerivatives. Unlocks deep history for funding/OI/on-chain that t... (archive 23438)

### CommandDispatcher — Chart-Focus Gate + Structural Clarity (status unclear, check)
- [ ] Full Command Pattern (extract `ICommandHandler<T>` per domain) — deferred to Phase 5+ if dispatcher grows beyond current size. (archive 23543)

### SkenderIndicatorProvider — GetDetailFact Extraction (status unclear, check)
- [ ] Split `SkenderIndicatorProvider` into `SkenderIndicatorDiscovery` + `SkenderResultMapper` — deferred to Phase 5+ when a second Skend... (archive 23556)

### Feature Completion (status unclear, check)
- [ ] Multi-Symbol Watchlist: Extend `WorkspaceState` to hold collection of `ChartState`. (archive 23812)

### Performance (from previous Phase 6) (status unclear, check)
- [ ] Span-Based Indicator Pipeline: `ReadOnlySpan<Ohlcv>` + `ArrayPool<double>` in `SkenderIndicatorFactory`. (archive 23824)
- [ ] Full Channels Migration: `Channel<Ohlcv>` from plugin → `DataManager` for live ticks. (archive 23825)

### Phase 10-D — Custom Indicator Platform (Roslyn) ✅ (status unclear, check)
- [ ] `ICustomScriptService.RunScriptAsync` full pipeline: Compiled `ICustomIndicator.Calculate` routed through `IndicatorOrchestrator` →... (archive 23985)

### v7 strategy build (AFTER infrastructure is in place) (status unclear, check)
- [ ] Build v7 — Score-based multi-source confluence (archive 24221)

### Bigger systemic improvements (future, lower priority) (status unclear, check)
- [ ] Walk-forward parameter optimization (expanding window) — re-tune Cipher periods every N months using only data prior to that point.... (archive 24232)
- [ ] Regime classifier with regime-conditional strategy routing — classify each bar as trending/ranging/volatile via ADX + ATR percentile... (archive 24233)
- [ ] Indicator-on-HTF computation (deferred from Session B) — sync `IIndicatorRunner` so HTF leaves can reference indicators not just pri... (archive 24234)
- [ ] Expand SignalCatalog companion-array support — generic mechanism for indicators to expose multiple value streams per component (not... (archive 24235)

## Where the rest went

Everything else is in `docs/archive/TODO_HISTORY.md`: the 2026-08 audits (A1, A2, A3, B1, B2), the 2026-09
START HERE passes, the health-assessment write-ups, the phase plans from March and April 2026, and the old
release sections. Open `docs/CHANGES.md` for what shipped.

