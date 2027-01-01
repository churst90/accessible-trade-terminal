# Accessible Trading Terminal

A trading and market-analysis terminal built for blind and visually impaired traders — not a
sighted terminal with labels bolted on afterwards.

The chart is something you **hear**. Price becomes pitch, volume becomes texture, position in
the viewport becomes stereo placement, and your screen reader speaks the numbers alongside it.
Arrow keys walk the chart bar by bar. Everything the terminal does has a keystroke, and
everything that happens says so out loud.

It is free, donation-supported, and developed in the open by a blind trader who uses it.

## What it does

- **Live and historical charts** from 35 data sources — 14 trading venues (Kraken, Coinbase,
  Kalshi, Hyperliquid, Alpaca, Interactive Brokers, Schwab, Oanda and more), 4 market-data feeds
  (Finnhub, FMP, Polygon, Twelve Data) and 17 analytics feeds (macro, on-chain, positioning,
  sentiment).
- **Sonification.** Indicators, candles, volume profiles and heatmaps each have their own
  voice, so you can tell them apart by timbre rather than by reading a legend.
- **Speech that is designed, not generated.** What gets spoken, when, in what order and on
  which channel is all under your control — and money events (fills, stops, take-profits)
  are on a channel that never goes quiet.
- **Trading**, live or paper, with a spoken order review before anything is sent.
  **Mostly untested:** paper trading has been used for months, and orders have gone through Gemini's
  sandbox and Alpaca's paper account, but no other venue's practice account has been tried and no order
  has gone through with money. Otherwise each venue's orders and refusals are checked only against
  copies of its public answers. Try a venue on its demo or practice account, with small sizes, before
  trusting it with money.
- **A news desk, because you cannot trade without all the information.** Market events (CPI,
  jobs, the Fed, earnings) on the bars they happened on, with the expected figure and a spoken
  read-out at release; headlines from SEC filings (EDGAR) and Finnhub's news on
  the bars and in a list; a one-sentence market pulse (Alt+P); what changed while you were away
  (Alt+U); a morning brief of all three (Ctrl+Alt+B); and a Go bar (Alt+G or `/`) that reaches
  every command by typing a short code, as on a Bloomberg Terminal.
- **Fifteen chart types and four price scales**, from candles and Heikin Ashi to Renko, Kagi and
  point and figure, each heard as well as drawn: the arrows speak bricks, lines or columns.
- **Indicators, drawings and alerts**, all reachable and editable from the keyboard.
- **Your own indicators**, written in C# or transpiled from Pine Script, compiled and run in
  an OS-level sandbox.
- **On the website too.** The same terminal runs in your browser at accessibletrader.com/terminal,
  with no install: paper trading only, as a guest or with a free account. You can share a chart
  as a read-only link, from the website or the desktop app, or ask someone to help you on your own chart while you both listen.
- **Strategies and backtesting** in the terminal, with a first-half / last-half walk-forward
  check. The research **Strategy Lab**, with the statistical controls that stop a backtest from
  flattering itself, lives in this repository and is not in the downloads.

## Getting it

Pre-built binaries are on the [Releases page](https://github.com/churst90/accessible-trade-terminal/releases).

The **WebHost** build is the recommended one on every platform: run it and the terminal opens
in your browser, works with your existing screen reader, and runs on Linux, Windows and macOS.
Each WebHost zip unzips to one folder, `AccessibleTrader-WebHost-<version>`, holding a
`README.txt`, the program in `app`, and one file to start it: **Accessible Trader.exe** on Windows,
`./accessible-trader` on Linux, **Accessible Trader.command** on macOS. It needs nothing installed.
Native desktop builds are also attached but are unsigned, so expect a SmartScreen or Gatekeeper
prompt. The Windows desktop app comes two ways: `AccessibleTrader-<version>-Windows-Setup.exe`
installs it for you alone, with no administrator prompt, a Start menu entry and an uninstaller; or
unzip `AccessibleTrader-Windows-<version>-win-x64.zip` anywhere and run **Accessible Trader.exe** in
the folder it makes. Either way it needs Microsoft's
[.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (x64), 10.0.16 or later;
the setup checks for it and offers the download.

From source:

```
dotnet run --project AccessibleTrader.WebHost
```

See [`docs/PLATFORMS.md`](docs/PLATFORMS.md) for which build to choose.

## Learning it

- [**Quick start**](docs/QUICKSTART.md) — first chart, first trade, in a few minutes.
- [**Keyboard shortcuts**](docs/SHORTCUTS.md) — the complete list. `F1` in the app has it too.
- [**User manual**](docs/USER_MANUAL.md) — the long-form guide.
- [**What's new**](docs/WHATSNEW.md) — the current release, in plain language.
- [**Changelog**](docs/CHANGES.md) — every release.

## For developers

- [**Architecture and subsystems**](docs/README.md) — the technical reference: rendering,
  the audio engine, the data pipeline, the plugin and sandbox model.
- [**Diagrams**](Diagrams/README.md) — the same thing in pictures, each with a prose summary.
- [**TODO**](docs/TODO.md) — what is being worked on and why, including the open design
  questions.

Contributions are welcome. Accessibility is not a feature area here — it is the acceptance
criterion for everything, and a change that cannot be operated and heard from the keyboard is
not finished.

## Licence

See [LICENSE](LICENSE).
