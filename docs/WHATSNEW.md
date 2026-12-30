# What's New

<!-- This file holds the CURRENT RELEASE ONLY. The section below belongs to the tag named in
     its heading; anything written after that tag goes under a NEW `## Unreleased` heading above
     it, and the previous release's section moves out (its history is already in CHANGES.md).
     Check with `git diff <lasttag> HEAD -- docs/WHATSNEW.md` before every cut — this file has
     accumulated post-tag entries under an old heading before. -->

## Unreleased

- **An error with a number like 403 in it no longer tells you to check your key.** Only a real refusal
  from the venue does. Also for plugin authors: a fractional timestamp is read under a decimal-comma
  language setting, the retry helper stops repeating mistakes that cannot clear, and the plugin guides
  match the code again.
- **Every paper order on the website is kept while you are away.** A resting limit order, stop loss,
  take profit or trailing stop now fills with the browser closed for every signed-in account, not
  only one with a confirmed email address and alert watching switched on. It goes in the change log
  (Alt+U) and your browser notifications; the email still needs a confirmed address. A restart of
  the site no longer skips the price in between, so a stop touched while it came back still fills.

## 2.21.0: website alerts keep working after you close the browser

Released 2026-12-29. Nothing here has been heard yet; each item passed its tests. The desktop app
does not change in this release; it is the website's turn. The downloads still carry .NET 10.0.16;
on Windows the app still asks for the .NET 10 Desktop Runtime 10.0.16 or later. If you have 2.19.0
or 2.20.0, the app installs this one for you: you hear the Update chime within the hour.

- **Alerts on the website keep working after you close the browser.** Sign in, set your alerts and
  close the browser: the site keeps checking them, and when one fires you get an email and, if you
  turned them on, a browser notification. Crypto charts are checked every minute; stocks every 5
  minutes while the US market is open and once an hour while it is shut. Everything one check finds
  comes in one email, up to 10 emails a day; the next email says how many were held back, and they
  are all in the change log (Alt+U). Browser notifications are not limited. Each alert in an email
  has a link that turns that one alert off without signing in. In the alerts dialog (Alt+J),
  Delivery settings has a "While you are away" group: one checkbox keeps the alerts watched after
  you close the browser, another sends the emails. Alerts in an open chart work for everyone,
  guests included, as before.
- **Confirm your email address.** Watching alerts with the browser closed, and emailing you, needs
  a free account with a confirmed address, so the site never mails a stranger on someone else's
  say-so. Sign-up now emails you a link to confirm it; if you signed up before, your account page
  has a "Confirm your email address" section that sends the link. Signing in never waits for it.
- **Paper trades are looked after while you are away.** With the browser closed, a resting limit
  order, stop loss or take profit on the website fills when the price gets there, and the email
  says what filled, for example "Paper order filled. Bought 1 BTC/USDT at 95000.00." A forced close,
  "Paper position liquidated", is always emailed, even past the day's limit.
- **A crossing at the edge of a bar is no longer missed.** An alert now reads every high and low
  traded since the last check, so a price that crossed as one bar closed, or spiked through the
  level and back between two checks, fires the alert.

Two limits. With the browser closed, an alert or a fill can come up to one check later than with
the chart open: up to a minute for crypto, longer for stocks. And after the server restarts, an alert
can fire once more for a crossing it already reported.
