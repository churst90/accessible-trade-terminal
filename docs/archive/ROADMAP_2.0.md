# Road to 2.0 — audit, grades, and the three tiers

Recorded 2026-07-22 from the full-codebase audit (five parallel subsystem
audits + hand verification of every critical claim). Cody's directive: no
release until 2.0; make big improvements and get everything rock solid first;
the order/trading dashboard must reach A+ with every provider supported to the
fullest reliable extent.

## Audit grades (2026-07-22, pre-Tier-1)

| Component | Grade | Note |
|---|---|---|
| Audio engine & sonification | A | Thread-safe slots, tier gating, wavetables wired end to end |
| Speech & accessibility | A− | One channel bypass (fixed in Tier 1) |
| Alerts | B− | Silent eval failures, simple/tree asymmetry (fixed in Tier 1) |
| Strategies & Lab | B | Persistence gap was workspace-side; seed descriptors unvalidated at startup |
| Trading & orders | C+ | Tradier/Schwab dropped SL/TP; fills Binance-only (fixed in Tier 1) |
| Chart data pipeline | B− | Tick/backfill race, disposal gaps, dead code (fixed in Tier 1) |
| Workspaces & persistence | D+ | Strategies + drawings not saved (fixed in Tier 1) |
| My Data / compare / OCO | A− | Binance OCO unverified against the live exchange |
| Hosted / auth / WebHost | B+ | Server-side alerts still session-bound (Tier 2) |
| Documentation | B+ | One stale manual keybinding, stale README counts (fixed in Tier 1) |

Overall pre-Tier-1: **B**. The accessibility core is the strength; persistence
and broker parity were the gap.

## Tier 1 — Make it rock solid (STARTED 2026-07-22; see CHANGES.md)

- [x] Workspace persistence: active strategies (SpecId through the engine,
  workspace-level SavedActiveStrategy records, REPLACE-on-load, saved-symbol
  binding) and drawings (anchors persisted on SeriesConfig, rehydrated on
  restore, arrays recomputed by the indicator orchestrator).
- [x] Alert failure surfacing (spoken once per alert, gate resets on edit),
  RepeatIfStillActive/Cooldown parity for simple level alerts, webhook
  missing-target warnings.
- [x] Pipeline: tick/backfill race closed via the prepend lock; live loop
  awaited on stop/dispose; subscription double-window closed; dead code swept
  (DataStream, InitialLoadStream, OnTickReceived, StopFallbackPolling).
- [x] Speech: Dot Pad connection announcements on the Event channel.
- [x] Broker parity: Tradier native OTO/OTOCO brackets + standalone TP;
  Schwab native TRIGGER/OCO bracket trees; Kraken single-slot limitation
  declared (SupportsSimultaneousStopAndTarget) and spoken; fill history on
  Kraken, Tradier, Alpaca, Coinbase, Schwab (was Binance-only).
- [x] Docs: manual F4→Shift+F1 correction, README counts, stale code comments.
- [ ] Remaining Tier-1 candidates: seed signal-descriptor validation at
  startup (spoken "missing signal" instead of silent dead seed); external
  alert channel per-alert opt-out design decision; paper hedge-mode/lot
  tracking decision.

## Tier 2 — The big rocks (why 2.0 is 2.0)

1. **Keyed-feeds pipeline refactor** — **DONE 2026-07-22** (three commits,
   docs/KEYED_FEEDS_DESIGN.md): per-ChartIdentity ChartFeeds in a
   MarketFeedHub; DataManager is now the focused-feed store binder; SDK
   multi-live capability implemented on Binance; opt-in live background tabs
   (`workspace.liveBackgroundTabs`, 8-feed cap); instant warm-feed tab
   switches; MarketFeeds serves live hub buffers to background monitors;
   strategies finally evaluate on live bar closes (long-standing silent gap);
   kline volume-inflation fixed fleet-wide via LiveTickStyle. Remaining on
   top: more exchanges in SubscribeLiveAsync, split view, hosted shared-feed
   pool (item 2's work).
2. **Hosted server-side alerts + Web Push** — **DONE 2026-07-22**:
   HostedAlertMonitor evaluates every registered user's saved alerts on a 60s
   poll (bars shared across users, per-user scopes seeded with ICurrentUser,
   users with live circuits skipped), delivering via their configured
   webhook/Telegram/email channels plus Web Push (instance VAPID keys,
   service worker, per-user subscriptions, gone-endpoint pruning; opt-in
   "Browser notifications" in Settings > Alerts on hosted).
3. Optional on top: split-view rendering; live-streaming background tabs UI.

## Tier 3 — Parity & polish

- Windows tray: now defaults ON (`EnableWindowsTrayIcon` flipped to true); still
  needs a real Windows-session verification of close-to-tray / restore / exit.
- WebHost desktop tray (local Full mode) SHIPPED 2026-07-23 — cross-platform
  StatusNotifier / Shell_NotifyIcon applet + `/alerts/recent` page (Linux
  verified; Windows pending smoke test; macOS actions-only, native tray is the
  MAUI head's job).
- Live-OCO first-fire verification on real Binance (tiny pair); extend native
  OCO to other exchanges as demand asks.
- Schwab ACCT_ACTIVITY streamer (needs Cody's developer app + real account).
- Factory sound bank (deferred until Cody's WAV set arrives).
- Per-user workspace scoping on the hosted terminal.
- Paper hedge-mode / lot-level position tracking (if wanted).
- xlsx import for My Data.

## Standing external dependencies (Cody)

- developer.schwab.com app approval (Schwab streamer + live verification).
- Event sound WAVs (factory sound bank).
- Windows session (tray verify, MAUI title-bar price).
- hosted server egress check for HIBP (`curl https://api.pwnedpasswords.com/range/AAAAA`).
