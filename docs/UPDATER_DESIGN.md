# Updater design

Cody's request, 2026-12-24, for 2.19: the terminal checks the website for a newer version. When it
finds one it plays a sound and sends a desktop notification. The next time the terminal opens it
says so. A tab in the F12 Settings dialog downloads the update, installs it and relaunches.

His decisions, 2026-12-24:

1. Every desktop download installs the update itself and relaunches. The one exception is the Mac
   app (section 6).
2. Signed and checked. The release job signs what may be installed. The app holds the public key
   and refuses anything unsigned or anything whose file does not match.
3. The app looks at the website. The files themselves still come from the GitHub release.
4. The updater comes before the rest of the Pine work and before step 5.

2.18 has no updater. 2.19 is the first version that can find updates, so the first automatic
update anyone gets is from 2.19 to the release after it.

## 1. Where it runs

The updater runs only in a copy that came from a release download. Each package writes
`app/update-package.json` with `{ "kind": "<kind>" }`. The kinds are:

| Kind | Download | How the new version gets in |
|---|---|---|
| `windows-setup` | `AccessibleTrader-<v>-Windows-Setup.exe` | Run the new Setup.exe silently, then relaunch |
| `windows-zip` | `AccessibleTrader-Windows-<v>-win-x64.zip` | Stage `app.new`; the launcher swaps it in and starts the app |
| `webhost-windows` | `AccessibleTrader-WebHost-<v>-win-x64.zip` | Same launcher swap; the launcher starts the server again |
| `webhost-linux` | `AccessibleTrader-WebHost-<v>-linux-x64.zip` | Stage `app.new`; the server exits with code 75; `accessible-trader` swaps and starts it again |
| `webhost-macos` | `AccessibleTrader-WebHost-<v>-osx-{arm64,x64}.zip` | Same as Linux, with `Accessible Trader.command` |
| `macos-app` | `AccessibleTrader-macOS-<v>-universal.zip` | Notice only, plus a button that opens the download page (section 6) |

With no marker the updater does nothing. That covers a source run, the hosted server and the demo.
The Settings tab then says why. A hosted or demo WebHost does not show the tab at all, as with
Plugins.

## 2. What is fetched, and what is trusted

1. **`https://accessibletrader.com/latest.json`**, which looks like
   `{ "version": "2.19.0", "tag": "v2.19.0", "notes": "<url>" }`. It only says that a version
   exists. Nothing in it is trusted for installing. It goes up at release time with `/status` and the
   download page, never before the GitHub release is published.
2. **`update-manifest.json` and `update-manifest.json.sig`** from that tag's GitHub release. The
   manifest is `{ "version": "2.19.0", "assets": { "<file name>": "<sha256>", ... } }`. The release job
   writes it from the same files as `SHA256SUMS.txt` and signs it with ECDSA P-256 (SHA-256). The
   private key is the GitHub secret `UPDATE_SIGNING_KEY`. The public key is a constant in the app.
3. **The asset for this copy's kind**, from the same release.

The app installs only when all of these hold:

- the signature verifies;
- the manifest's version equals the tag's version and is newer than the running version (so a
  signed older release cannot be pushed back on anyone);
- the asset's SHA-256 equals the manifest's.

Any failure is stated in the tab with the reason, and nothing is installed. A takeover of the
website can at most make the app look for a release that does not exist.

The key backup is kept outside the repository, and Cody keeps a copy offline. Without the key no
further update can be signed, and changing the key means a release whose app holds both keys.

Pre-release tags (with a `-`) are never offered.

## 3. When it checks

- Once at startup, after speech is listening (step 4 of `AppStartupService`), then every hour
  while the terminal runs (Cody, 2026-12-24). For the browser version that includes the time the
  browser is closed, because the server keeps running. When the terminal is not running at all,
  nothing checks.
- On request, from the Updates tab.
- Setting: "Check for updates automatically", on by default, staged with Save and Cancel like the
  rest of Settings. It is shown only where the updater runs. With it off, only Check now checks.
- The request is a plain GET with the User-Agent `AccessibleTrader/<version> (<kind>)`.
- The version is announced only after its signed manifest verifies (section 2), so a forged
  `latest.json` cannot even make the chime play.

## 4. What the user hears and sees

Cody, 2026-12-24: a chime when an update is found, whether the window is open or not. If it is
open, an update window opens with a Download update button so Settings is not needed. If the
browser is closed, a desktop notification. Accessibility review, 2026-12-24, folded in below.

- **Each version is announced once.** The last announced version is written to `update-state.json`
  before anything is said or shown, so a restart loop cannot repeat it.
- **The chime** is a new earcon, `Update`, that can be re-skinned in the Sound designer like the
  others. It plays once per announced version.
- **Window open: the update window** opens over the terminal. It is a dialog with focus trapped and
  returned on close, like the other dialogs. It contains:
  - a heading, "Update available";
  - the text "Accessible Trader 2.19.0 is available. You have version 2.18.0.";
  - a link, "Release notes for 2.19.0 (opens in browser)";
  - the buttons "Download update", "Not now" and "Skip version 2.19.0".

  Focus starts on the heading (third accessibility review, 2026-12-24: an unprompted window should
  not put focus on an action, and on the Mac app that action is a link a keystroke in flight could
  open). Escape is Not now. Download update starts the same download,
  check and confirm step as the Updates tab, inside the same window. The Mac app's button is "Open
  download page" (section 6).
- **The window does not open on top of work** (second accessibility review, 2026-12-24). It waits
  while any of these is true:
  - a text field has focus;
  - another dialog is open;
  - a key was pressed in the last 2 seconds.

  Startup speech was in the first list but is not built: nothing reports when it ends. Not
  verified that the window and the startup sentence do not talk over each other.

  While it waits, the chime plays and one Interface sentence is spoken: "Accessible Trader 2.19.0 is
  available. It will open when you finish typing." It opens when the condition clears, checked when
  a dialog closes, a field loses focus or the keys go quiet, not on a timer. When it opens at once
  there is no extra speech: the chime, the dialog's name and its described-by text say it.
- **The window's build:**
  - it copies `PineConfirmDialog.razor`: `role="dialog"` (not alertdialog), `aria-modal`, labelled by
    the heading and described by the version sentence;
  - it registers with the modal stack and Escape goes through `CloseTopModalEvent`, with an "armed"
    flag so Escape cancels the confirm step first;
  - keys are ignored for 400 ms after it opens, so a keystroke already in flight cannot press
    Download update;
  - on close, focus goes back to where it was, or to the chart if that is gone;
  - Not now hides it for this run only;
  - the window and the Updates tab share one state, so closing the window during a download does not
    stop the download, and the tab shows the same progress line. The progress line says so.
  - After a relaunch on the version just installed, nothing opens. The first window says once
    "Accessible Trader 2.19.0 is installed.", or, when the launcher or starter put the old version
    back, "The update to version 2.19.0 did not finish. Version 2.18.0 is still installed. Choose
    Download update to try again." (the version handed over is recorded before the hand-over).
  - The notes link opens the system browser.
- **Browser closed (browser version only):**
  - the chime;
  - one desktop notification, titled "Accessible Trader 2.19.0 is available" with the body "Open the
    terminal to install it.";
  - the update window opens the next time the browser connects, if the version has not been
    installed or skipped.

  The toast and the speech both reach the screen reader, so the toast is the only text when the
  browser is closed.
- **At startup, when a newer version is known and has not been skipped or dismissed with Not now
  this run:** the update window, as above.
- **Updates tab (F12),** last before About, in this order:
  - the current version and kind (static);
  - "Last checked: <date>. <result>.", updated only by Check now;
  - Check now. While checking it is aria-disabled and its label stays the same, and pressing it says
    "A check is already running." Focus stays on it;
  - the heading "Available version", with the version and its notes link;
  - Download and install, shown only when an update is known. While a download runs, pressing it
    says "A download is already running."; on the Mac app it is the link "Open download page";
  - the progress line;
  - Skip version 2.19.0, or Stop skipping;
  - the automatic check checkbox, described by "Checks when the terminal starts and every hour.";
  - the privacy sentence.

  No network work happens when the tab is opened. The settings search gets rows for the tab.
- **The confirm step** is in the same dialog, never a native confirm or a nested modal. Choosing
  Download update or Download and install shows "Install Accessible Trader 2.19.0? The terminal will
  close and open again. Your session and open orders are kept.", with the buttons "Install now" and
  "Cancel, do not install".
  - Focus moves to that paragraph (tabindex -1).
  - Escape cancels the step first. A second Escape closes the dialog.
  - In the Updates tab, Install now is aria-disabled while other Settings changes are unsaved, with
    the reason "Save or cancel your settings changes first."
- **Progress is spoken on one channel.** On the Interface channel: start, then 25, 50 and 75
  percent, then done or the failure. The on-screen line is a plain paragraph that is not live.
  There is no `role="status"` copy: the hosted site has no updater, and every head that has one
  speaks.
- **Failures** say what happened, that nothing changed, and what to do. Focus goes back to the
  button, which is described by the failure sentence, so it is read again on focus.
  - Signature: "The update was not installed. Its signature did not match, so the file was
    discarded. Your current version is unchanged. Try again later; if it keeps happening, download
    Accessible Trader from the website."
  - Damaged file: "The download was damaged and was discarded. Nothing was installed. Choose Download
    update to try again."
  - Network: "Could not reach the update server. Nothing was changed. Check your connection and
    choose Check now."
  - Missing runtime: "Version 2.19.0 needs the .NET 10.0.16 Desktop Runtime, which is not installed.
    Install it from dot.net, then try again."
  - Full disk: "There is not enough free disk space for the update. Nothing was installed. Free some
    space, then choose Download update to try again."
- **Privacy sentence:** "Checking for updates asks the Accessible Trader website for the newest
  version once an hour. The request includes this version number, which kind of download you have, and
  your computer's IP address. When a newer version exists, the terminal also fetches its signed file list
  from GitHub, where the downloads are kept. Turn off automatic checks to stop it running by itself;
  Check now still checks." (Until 2026-12-25 it said "and nothing else", which was wrong: the
  User-Agent names the download kind.)
- **Colours** come from theme variables at 4.5:1 or better, always with words. There is no
  animation.

## 5. Installing, per kind

- **`windows-setup`:**
  1. Download to `%TEMP%\AccessibleTrader-update\`.
  2. Check the .NET runtime the new version asks for (from the manifest). If it is missing, refuse
     and name it rather than run a silent install that would fail.
  3. Start `Setup.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /RELAUNCH` and exit.
  4. The installer gets a `[Run]` entry that runs only under `/RELAUNCH` in silent mode. It starts
     the app the same way the shortcuts do.
- **`windows-zip` and `webhost-windows`:**
  1. Unzip to `app.new` beside `app`, check it against the manifest, and write
     `app.new/.complete` last.
  2. Start `..\Accessible Trader.exe --apply-update <pid>` and exit.
  3. The launcher waits for that process to end, renames `app` to `app.old` and `app.new` to `app`,
     starts the app, and deletes `app.old`.
  4. On any failure the launcher renames `app.old` back.
  5. At every start the launcher also applies a staged `app.new` that has `.complete`.
- **`webhost-linux` and `webhost-macos`:**
  1. Unzip and check the same way.
  2. Exit with code 75.
  3. The starter script runs the server in a loop. On 75 it swaps in `app.new`, the same way with
     the same rollback, and starts the server again. The open browser tab cannot reconnect to a new
     process: while it is down it asks `/healthz` for its `X-Terminal-Version`, and when that differs
     from the page's `terminal-version` meta it says "Updated to version X. Reloading." and reloads
     4 seconds later (`reconnect.js`). The Windows browser version reloads the same way.
  4. A starter from before this change has no loop, so the swap also runs at the script's start.
- **The starter itself:** the launcher or the script lives outside `app` and does not change by
  itself. The new app carries a copy. After a swap, the started app replaces an outdated starter by
  write and rename. That is safe for a running shell script, and the launcher has already exited.
- **The top folder name:** the zip's top folder keeps its old name, for example
  `Accessible Trader 2.18.0`. The tab says the version that is running.

## 6. The Mac app

The Mac app (`macos-app`) runs in Apple's app sandbox, is unsigned, and has never been run on a real
Mac (README platform table). A sandboxed app cannot replace its own bundle. Making it update itself
means removing the sandbox, which moves its data out of the sandbox container, and that would need
a migration nobody can test without a Mac. So in 2.19 the Mac app gets the check, the sound, the
notification and the startup sentence, and its Install button opens the download page. The Mac
browser version (`webhost-macos`) updates itself.

## 7. Tests (each one sabotaged)

- Signature: a good one is accepted. A flipped byte, the wrong key, a missing `.sig` and a version
  mismatch are each refused.
- No downgrade. A pre-release is never offered.
- Hash mismatch refused.
- Each version is announced once (chime, window or toast). The window does not open after Skip. Nothing runs without
  the marker or on hosted.
- The launcher swap, with rollback on failure (Windows logic tested as plain C#). The script loop
  tested in bash with a fake server that exits with 75.
- Inno: a source scan that the `/RELAUNCH` `[Run]` entry exists.
- Release job: the manifest lists every asset in `SHA256SUMS.txt`, and its signature verifies with
  the app's public key.
- Settings tab: arrow-key reach, last before About, hidden on hosted and demo (the existing tab
  tests).

## 8. Not checked until a real release

The whole path from 2.19 to a newer version can only be run once a 2.19 is out. Before the release,
build a local "2.19.0" and a "2.19.1" signed with a test key, and run the update on each kind
available here (Linux WebHost directly, Windows under the CI runner).

**The Linux WebHost run is `tools/update-e2e/run.sh`** (2026-12-24). It builds both versions from
`git archive HEAD`, changes only the website address, the download address and the public key in
that copy, serves `latest.json` and the release from a local web server, installs 2.19.0 in a test
HOME with no session bus and no sound server, and drives a headless Chromium over the DevTools
protocol: the update window, Download update, Install now, then the reload. The server's speech
goes to a test speech-dispatcher whose one voice takes a second per sentence and writes it to a
file, so a sentence cut off by an interrupt is missing, as it would be on a desktop. It passes when
the new server answers as 2.19.1, the tab reloads itself in under 30 seconds, neither "session
ended" nor the error banner is shown, and "Accessible Trader 2.19.1 is installed." is said once.
`REUSE=1` skips the build.

Its first runs found four defects, each fixed with a test:
- Every stop of the server with a tab open took 30 seconds (the host's shutdown timeout). SignalR
  closes the tab's session when the stop begins, the tab reconnects at once while Kestrel still
  listens, and Kestrel waits for that session. `RefuseWhileStopping` answers 503 once the stop has
  begun: 30.2 s became 0.2 s. A first fix that aborted open websockets never ran: SignalR adds the
  websocket feature inside its own endpoint, so app-level middleware does not see one.
- The update's own "The terminal did not close" timer was 30 seconds too, so it raced that stop and
  was said during a good update. It now waits longer than the host's timeout.
- "Accessible Trader 2.19.1 is installed." was cut off by the missing-API-key sentence, which the
  terminal says unasked at startup as an interrupt. It no longer interrupts.
- The old tab said "Your session ended ... Press the Reload the terminal button" 1.7 seconds after
  Install now, because the new server rejected its session before the next version poll. The tab
  now asks for the version first when its session is rejected.

Not explained: in one run of five the update window never opened in the tab (the check had found
2.19.1; the logs of that run were overwritten). It did not recur in the next four.
