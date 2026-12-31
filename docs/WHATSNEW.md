# What's New

<!-- This file holds the CURRENT RELEASE ONLY. The section below belongs to the tag named in
     its heading; anything written after that tag goes under a NEW `## Unreleased` heading above
     it, and the previous release's section moves out (its history is already in CHANGES.md).
     Check with `git diff <lasttag> HEAD -- docs/WHATSNEW.md` before every cut — this file has
     accumulated post-tag entries under an old heading before. -->

## Unreleased

- **Share chart and Remote assistance have buttons.** On the website the toolbar now has a **Share chart**
  and a **Remote assistance** button, just before Settings and Help, so you can find them by tabbing along
  the top. They do what Ctrl+Alt+Shift+S and Ctrl+Alt+R do. A helper on someone else's chart has only
  Remote assistance. The desktop app has neither button, since both features are on the website only.
- **The indicator template buttons moved to the bar under the chart.** **Save indicator template** and
  **Apply indicator template** now come after Drawings, with the other things you put on a chart. Save
  workspace and Load workspace stay on the top toolbar.

## 2.22.0: share a chart, and get help with yours

Released 2026-12-30. Nothing here has been heard yet, and the shared charts and remote assistance have
not been tried by two people in two browsers; each item passed its tests. Shared charts and remote
assistance are on the website only. The downloads still carry .NET 10.0.16; on Windows the app still
asks for the .NET 10 Desktop Runtime 10.0.16 or later. If you have 2.19.0 or later, the app installs
this one for you: you hear the Update chime within the hour.

- **Share a chart.** On the website, press Ctrl+Alt+Shift+S (or type SHARE in the Go bar), then the
  "Share this chart" button. You get a link to copy. Anyone who opens it gets your chart read only,
  hears each change you make ("Cody changed EMA 5 to EMA 20 and added SMA 50."), and can copy it to
  their own charts with Ctrl+Alt+Shift+D. The update log (SHARELOG) lists every change with its time.
  Only the chart crosses: its symbol, type, scale, indicators, drawings and pane heights. Never an
  order, a key, a setting or a script. The link belongs to its tab: it survives a reload and signing
  out, and closing the tab or pressing Stop sharing ends it. Sharing needs a display name and a
  confirmed email address. A viewer can report a chart (REPORT in the Go bar).
- **Remote assistance.** Press Ctrl+Alt+R (or REMOTE in the Go bar). The person who wants help chooses
  Ask for help and reads out an 8-character ID; the helper chooses Help someone and types it. The
  person asking hears who it is and chooses Allow or Deny, with Deny first. Once allowed, the helper
  gets a tab with the other person's chart, can move among their tabs (Ctrl+Alt+Shift+T, then a number
  or the arrows), and chart changes go both ways. Orders, keys, settings, alerts and scripts never
  cross. Either person can end it, and 30 minutes of nothing from the helper ends it, with a warning a
  minute before. Both people need a free account with a display name. A helper can help up to 5 people.
- **Paper orders fill while you are away, for every account.** A resting limit order, stop loss, take
  profit or trailing stop on the website now fills with the browser closed for every signed-in
  account, not only one with alert emails switched on. It goes in the change log (Alt+U). A restart of
  the site no longer skips the price in between. Emails still need a confirmed address.
- **Guests.** A guest on the website uses one browser tab and up to two chart tabs; opening the terminal
  in a second browser tab stops the older one, which says so and offers to reload. A few guests can use
  it from one network at once; past that, you are asked to sign in. A shared link always opens if it
  has room, and does not count. A free account has none of these limits.
- **One account.** Deleting your account on the website deletes it everywhere, the terminal's side too:
  paper account, saved charts, settings, alerts and shared links. A changed email address follows you
  into the terminal the next time you sign in.
- **Fewer false "check your key" errors.** An error with a number like 403 in it no longer tells you to
  check your key's permissions; only a real refusal from the venue does.
- **For plugin authors:** seven SDK fixes (a fractional timestamp under a decimal-comma language, the
  retry helper no longer repeats mistakes, the HTTP helper checks allowed hosts in your own tests too,
  and more), and the plugin guides match the code again. Nothing a plugin calls was removed.

The desktop app gains the error fix and the SDK fixes; everything else here is the website.
