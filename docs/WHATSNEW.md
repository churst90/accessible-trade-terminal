# What's New

<!-- This file holds the CURRENT RELEASE ONLY. The section below belongs to the tag named in
     its heading; anything written after that tag goes under a NEW `## Unreleased` heading above
     it, and the previous release's section moves out (its history is already in CHANGES.md).
     Check with `git diff <lasttag> HEAD -- docs/WHATSNEW.md` before every cut — this file has
     accumulated post-tag entries under an old heading before. -->

## Unreleased

- **Signals as they form, on every tab.** "Narrate indicator signals as they form" now speaks for
  every open chart tab, not only the one you are on, so you hear a dot or cross forming on another
  chart and can decide whether to go and look ("ETHUSDT 4h, Cipher B forming: ..."). Each line
  names its chart. Background tabs are checked about every 2 seconds. Renko and point-and-figure
  tabs in the background are left out.
- **Fixed: a forming signal heard on one tab was said "gone" on the next.** After switching tabs,
  a signal you had been told about on the old chart could be announced as "gone" or "did not
  confirm" under the new chart's name.
- **Fixed: tabs you had not opened since starting the terminal said nothing in the background.**
  After a restart, only the tab you landed on had its price history; the others ran on live
  prices alone, so their forming signals and bar-close readings stayed silent until you visited
  them. Each tab now loads its history when it starts watching in the background.
- Forming-signal lines are written to the Journal (Ctrl+Alt+Shift+J) with everything else spoken.

## 2.17.0: bar-close speech one indicator at a time, signals as they form, colours by name, and braille displays on Linux

Released 2026-12-06. Cody has not heard these changes yet. The Linux braille drivers have never
run on a real Dot Pad or Canute; they are written from BRLTTY's published protocols and tested
against virtual displays. The downloads still carry .NET 10.0.15, the newest patch.

- **The bar-close readout keeps each indicator together, and says all of it.** When a bar closes,
  everything one indicator has to say is read together, indicators in chart order, instead of
  every indicator's signals first, then every cross, and so on. Nothing is cut off any more: it
  used to keep five items and drop the rest without a word. A desktop notification shows the first
  five and "And N more items." With the browser closed that notification is what your screen
  reader reads, so you hear the short form there; Alt+U still has the whole readout.
- **Signals found late say how late.** A mark that belongs to an earlier bar (Market Structure's
  swing highs and lows, cycle lows, or a signal noticed late) now says "3 bars ago on <date>",
  and a confirmation says "confirmed, 3 bars ago on <date> at <price>".
- **Hear signals as they form (off unless you turn it on).** Settings, Narration, "Narrate
  indicator signals as they form". On the chart you are on, any indicator's dot, arrow or cross on
  the bar still forming is spoken once it has stayed about 3 seconds ("BTCUSDT 1h, Cipher B
  forming: Bull Signal at 64,210."), "gone" if it disappears for 3 seconds, and "did not confirm"
  at the close if it is not on the finished bar. A flicker shorter than that says nothing. Each
  line names the chart first. Not for background tabs.
- **Signal looks on background tabs too.** With Settings, Speech, "Describe how markers and lines
  are drawn" on, background tabs and the forming lines now end with the marker's look ("Large
  green dot."), as the chart you are on already did.
- **Colours in Properties are picked by name.** Every colour in an indicator's Properties
  (Shift+F12, Appearance) was a browser colour window that screen readers cannot follow. It is now
  a list of 22 named colours, each with its hex code ("Orange (#FF9800)"), and a hex field that
  takes 3, 6 or 8 digits. A colour not in the list shows as "Current". A value that is not a colour
  is said and not applied. Changes still reach the chart at Save.
- **Fixed: Bearish Color did nothing.** Changing only a candle indicator's bearish colour left the
  chart unchanged. It is drawn now.
- **Braille displays on Linux (built, never tried on a device).** The Linux download, run on your
  own computer, can now drive a **Dot Pad** through its own
  serial driver, with no Dot Inc software needed, and a **Canute 360** from Bristol Braille (the
  chart on lines 1 to 8, the strip on line 9). Whichever display answers first gets the chart; F4
  turns it on. If BRLTTY has claimed the Dot Pad, the Dot Pad log says so and how to stop it. A
  Canute takes about ten seconds to draw a new chart, and its keys are provisional: Back and Forward
  pan, line keys 1 to 4 act as F1 to F4. The hosted terminal and the online demo never use them.
  On Windows the Dot Pad still goes through Dot Inc's SDK, tested on a second-generation Dot Pad.
  There is no APH Monarch driver (BRLTTY has none to learn from). Settings' Braille tab is still
  hidden in the browser, so F4 is the switch on Linux.

