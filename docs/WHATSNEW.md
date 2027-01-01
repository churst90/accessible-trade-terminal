# What's New

<!-- This file holds the CURRENT RELEASE ONLY. The section below belongs to the tag named in
     its heading; anything written after that tag goes under a NEW `## Unreleased` heading above
     it, and the previous release's section moves out (its history is already in CHANGES.md).
     Check with `git diff <lasttag> HEAD -- docs/WHATSNEW.md` before every cut — this file has
     accumulated post-tag entries under an old heading before. -->

## 2.23.1: share a chart from the desktop app

Released 2026-12-31. 2.23.1 is 2.23.0 with the Mac app: 2.23.0's Mac download did not build, so
nobody was offered 2.23.0. Everything below is new since 2.22.0. Nothing here has been heard with a screen reader yet, and the Windows and Mac
apps have not run the sign-in or a share; each item passed its tests. The downloads still carry
.NET 10.0.16; on Windows the app still asks for the .NET 10 Desktop Runtime 10.0.16 or later. If you
have 2.19.0 or later, the app installs this one for you: you hear the Update chime within the hour.

- **Sign the desktop app in to your account.** In Settings, Account, **Sign in** opens your browser,
  where you choose Allow. **Sign in with a code** gives you 8 letters to type at
  accessibletrader.com/terminal/device instead. The app says who you are signed in as and stays
  signed in. Sign out is on the same tab. You need a free account at accessibletrader.com.
- **Share a chart from the desktop app.** Press Ctrl+Alt+Shift+S, or **Share chart** on the toolbar.
  Under **What to include** you choose whether your own indicators and My Data go too. If anything
  needs a look first, such as your own scripts or prices from a source the website cannot show, a
  **Check before you share** step lists it, with Cancel first and Share anyway second. You get a link.
  Anyone who opens it on the website follows your chart live, read only. If your connection drops you
  hear "Sharing paused, reconnecting." and then "Sharing resumed." Closing the app keeps the link;
  viewers hear that your app is offline until it is back.
- **Following a chart shared from the desktop app.** On the website it reads like any shared chart.
  New bars arrive in place and your cursor stays on its bar. You hear when the owner's app goes
  offline and comes back, when the connection is lost and comes back, and when the owner stops.
  Lines for levels (like the RSI's 30 and 70) are not drawn yet, and a new bar's indicator values can
  take up to 15 seconds to arrive.
- **Signed-in devices** on your account page lists every desktop app signed in to your account, with
  a button to sign out each one and one for all of them. Deleting your account signs them all out and
  ends their shares.
- **Saved passwords and keys on Windows** now use Windows' own protection (DPAPI), tied to your Windows
  account. Nothing looks different. On Linux and Mac you can try the system keyring by setting
  `ACCESSIBLETRADER_SECRET_STORE` to `os`.
- **Share chart and Remote assistance buttons** on the website's toolbar, just before Settings and
  Help. The desktop app has **Share chart**; Remote assistance is still on the website only.
- **The indicator template buttons moved** to the bar under the chart, after Drawings.
- **Every chart keeps your place** when older bars load at the front or the oldest bar drops off:
  the cursor stays on its bar. It used to land on another bar.
