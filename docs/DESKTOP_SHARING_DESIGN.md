# Desktop chart sharing: design for contributors

Built 2026-12-31 in slices S1 to S12. **Not released, not heard with a screen reader.** This file says how
the parts fit and what they promise. What a user does is in `USER_MANUAL.md`, "Sharing from the desktop
app". What changed is in `CHANGES.md` (Unreleased). What is left is in `TODO.md`, "Desktop sharing". The
website-only version of sharing and remote assistance is in [SHARED_CHARTS_DESIGN.md](SHARED_CHARTS_DESIGN.md);
this file is its desktop partner.

**What this file leaves out on purpose.** Nothing here names a real host, port or address, a secret, an
environment value or a server setup. How the sharing service is installed and run is private (Cody's
decision, 2026-12-31) and is not in this repository. Where a deployment detail matters, this file says only
that there is one.

## The shape

```
desktop app                         sharing service (AccessibleTrader.Relay)         website (WebHost)
-----------                         ------------------------------------------      -----------------
DeviceSignIn  --- sign in, tokens ---------------------------------------------->   device endpoints
RelayShareClient --- owner socket, access token ---> share rooms (snapshots,  <---  RelayShareFeed
                                                      log, owner online)             (signed reads, one
RelayLinkedCharts (what to send)                                                      follow per share)
                                                                                          |
                                                     signed notices  <------  RelayOutboxService
                                                                                   SharedFeedStore
                                                                                   "Shared chart" providers
                                                                                   the viewer's tab
```

Three things are separate: the person's **account** (the website), the **sharing service** that holds live
shares (a separate process with its own store, never in the downloads) and the **desktop app**. The desktop
never talks to the website for shares, only to the service. The website reads shares from the service on
the viewer's behalf.

## 1. Device sign-in (slices S2 to S5)

The app signs in to the person's website account. The website is the only issuer of tokens.

- **Two ways in** (`Core/Services/Account/DeviceSignIn.cs`): a browser flow (authorization code with PKCE S256 and a
  redirect to a one-shot listener on the loopback address only, `LoopbackReceiving.cs`; the MAUI head uses
  `TcpLoopbackReceiver`, the desktop WebHost answers on its own loopback server) and a code flow (the app shows
  a short code of 8 consonants, the person types it on the website's code page and the app polls). The code uses 20
  consonants so it cannot spell a word and is read letter by letter by `DeviceSignIn.Spell`.
- **Website side** (`WebHost/Account`): `DeviceEndpoints`, the allow and code pages (`Pages/Account/Device.cshtml`),
  `DeviceSession` rows in the account database with the refresh token kept only as a hash, compared in constant time.
  Refresh tokens rotate on every use; presenting an old one signs the device out. A password change, a sign-out
  from the account page (`Signed-in devices`) and account deletion all revoke.
- **Access tokens** (`Sharing.Contracts/DeviceAccessToken.cs`): ES256, a key id (`kid`), issuer and audience
  constants, `sub` the account, `dev` the device, a scope (`share`), at most a 15 minute life (issued for 10).
  The website holds the private key; the service holds only public keys, so it can check a token and never make
  one. A `kid` not in the set, a wrong algorithm or format, a wrong audience, an expired token or a bad
  subject is refused before anything else happens. A token is meant to be shown many times in its life, so replay
  is not checked; a device's access ends when its refresh token is revoked (within the token life).
- **Staying signed in.** A network failure never signs the app out. Only the website saying the grant is gone
  (`invalid_grant`) does, and the app then says "You were signed out on the website. Sign in again in Settings,
  Account." The refresh token is written only through `ISecureStorageService`. Access tokens stay in memory.
- **Secret store** (`WebHostSecureStorageService`): DPAPI on Windows; the system keyring (Secret Service on Linux,
  Keychain on macOS) is opt-in; old files stay as the fallback everywhere. All three real backends are unverified.
- **Speech.** `DeviceSignIn` says each line once, on the Interface channel. On the WebHost it is one object per
  machine with no event bus, so each window's settings dialog attaches a speaker and the line goes to the window
  that last claimed it. Secrets (codes, verifier, tokens) are never spoken, logged or put in a message.

## 2. The share document, format v1 (slice S9)

`AccessibleTrader.Sharing.Contracts` is a small project both the website and the desktop app reference (the
desktop ships it). It holds the format, the token, the notice and the wire protocol, so the two ends cannot
drift apart.

- **Model:** `ShareDocument` (`format` "accessibletrader.share", `version` 1, `id`, `owner`, `changedAt`,
  `source` with `kind` desktop or website and `ownerOnline`, `instrument` with `websiteLoadable`, `view`,
  `bars`, `series`, `drawings`, and an optional app-only `app` block that other readers ignore).
- **Columnar:** `ShareBars` holds equal-length arrays (`time` as Unix ms UTC, open, high, low, close, volume).
  A series output's `values` is a `double?[]` of the same length, `null` for no value.
- **Words:** `ShareWords` lists every kind, style and chart type a reader accepts and every cap. A word not in the
  list is refused. Adding a word is a format change and goes there and nowhere else.
- **Caps:** 8 MB, depth 16, 5000 bars (the newest kept), 64 series, 16 outputs and 16 levels a series, 200 drawings,
  6 points a drawing, text 500 characters, names 30.
- **Reading is strict and never repairs** (`ShareDocumentCodec.TryRead`, `ShareDocumentValidator`): a higher major
  version, a non-finite number, unequal column lengths, a time out of range, a word not in the list or text with markup,
  control or direction-override characters is refused. Unknown fields are ignored. Writing runs the same validator,
  so what the writer (`Core/Services/Sharing/ShareDocumentWriter.cs`) returns is what a reader accepts; the write side
  also checks the byte cap.
- **Code is never shared.** A Pine, C# or plugin indicator goes as its computed values (`kind: custom`), never its
  source or the plugin.

## 3. ShareCheck: what a share would send (slices S9 and S10)

`Core/Services/Sharing/ShareCheck.cs` is pure: no settings, no network. The caller supplies where an indicator came
from (`IIndicatorEngine.OriginOf`, which gives Plugin for a code it does not know) and whether the website loads a
provider itself (`DemoPolicy.HostedProviders`).

- **Options** (`ShareOptions`): `IncludeCustomIndicators` default on, `IncludeMyData` default off.
- **Result** (`ShareCheckResult`): the included series ids in chart order, each one's origin, `WebsiteLoadable`,
  `Blocked` (a chart that cannot be shared with these options, for example the person's own imported data with
  My Data off) and the reasons. A reason `NeedsConfirmation` (a warning) or is a plain note (what was left out).
- **Warn first, then allow** (Cody, 2026-12-31): no warning stops a share. The dialog (`ShareChartModal.razor`)
  asks for "Share anyway". The branches: a provider the website cannot load (the person's own key or a paid feed);
  Pine, C# or plugin indicators (values only); My Data (and a chart that is My Data itself). Spoken text names at
  most three items (`ShareReason.SpokenText`); the dialog shows up to five.
- **The dialog** (desktop only, `ILinkedChartsPanel.HasShareOptions`): a "What to include" group, then, when
  `NeedsConfirmation`, a second step with the heading focused, Cancel first, "Share anyway" second, Escape going back
  first and closing second. The boxes' result is spoken once, after a short pause, never per press.

## 4. The desktop client: snapshot and update policy (slice S10)

- **`RelayShareClient`** owns the one connection to the sharing service for the whole app: an owner socket, the
  person's access token sent in the first frame (`RelayShareProtocol.Hello`), ping and keep-alive, a backoff from
  1 s up to 30 s, and a reply timeout. It speaks only the frames in `RelayShareProtocol` (hello, auth, ping, start,
  snapshot, update, stop, new-link; replies ack, started, stopped, error, ended, owner).
- **Local address.** `RelayEndpoint` builds the service address and accepts only a secure socket address (or a loopback
  one, for tests). The real address lives in the app's build and is not in this file.
- **Status lines, once each** (Interface channel): "Sharing needs an account. Sign in under Settings, then Account."
  (signed out), "Sharing is unavailable right now." (cannot reach it), "Sharing paused, reconnecting." once per outage
  and only while a share is live, "Sharing resumed." once after it, and only if paused was said. Sign-out stops all
  publishing at once.
- **`RelayLinkedCharts`** (`ILinkedCharts` and `ILinkedChartsPanel`, one per window) decides what to send, and when.
  The service allows `MaxChangesPerWindow` (30) changes per 10 seconds for the whole account and every full copy counts:
  - a full snapshot on start (the first carries the id `pending`, then the real id), on a new link and on every reconnect;
  - a **structural change** (the recipe, the shared series, the instrument): a full snapshot once the change is 400 ms
    old, and at most one a second;
  - **bars only**: a small `bars.upsert` of the last two bars (no series values) at most once a second, and a full
    snapshot at most every 15 seconds while anything changed, so a late joiner sees a fresh chart;
  - the client never sends more than `RelayShareClient.Budget` (24) in any 10 seconds, and updates stop at
    `UpdateBudget` (20) so a structural snapshot always has room; a held-back change is sent by the next pass or covered
    by the next snapshot.
- **What the service keeps.** Only full snapshots; updates pass through. A viewer arriving late gets the newest
  snapshot, so the owner's next snapshot is what brings every value back into line.
- **Tabs restored** from a saved workspace carry on sharing when the person is signed in, and are unlinked when they
  are not. The share is the tab's, as on the website. `CanRemoteAssist` is false here: remote assistance is
  website-only, and the desktop says so. Show log, Copy to my charts and Report say "... is on the website for now."
- **Ending.** The service tells the owner when a share ended or was taken down ("A chart you shared is no longer shared."
  or "... was taken down."); the app unlinks the tab.

## 5. How the website viewer reads a desktop share (slice S11)

- **Routing.** `SharedChartAddress` tells the two kinds of link apart by length: 22 characters for a share the website
  holds itself, 24 (`RelayIdLength`) for one from the desktop app.
- **One follow per share.** `RelayShareFeed` (`WebHost/Services/Sharing`) opens one signed follow to the sharing
  service for a share when its first viewer arrives, closes it when the last leaves and re-opens it with a growing wait.
  Reads and follows are signed with the same notice scheme (below); the site never adds a forwarding header. Every
  document passes `ShareDocumentCodec.TryRead` and is kept only if good. A `bars.upsert` applies to the last good
  document (`ShareBarsUpsert`: the same time replaces, a later time is added, anything else is refused and the chart
  stays as it was).
- **Feed store and providers.** `SharedFeedStore` keeps each share's newest document and a version that rises only when
  something a chart draws changes. The "Shared chart" data provider (`SharedFeedProvider`) and series provider
  (`SharedFeedSeriesProvider`) draw from it: the bars are the owner's, and every indicator is only the owner's numbers.
  Nothing is recomputed. `SharedFeedForm` makes the chart form the ordinary tab applier reads, so a shared chart is a
  normal read-only tab.
- **A cursor that keeps its bar.** Updates replace bars in place and the cursor stays on its bar by time. This is done by
  `ViewportReducer` (`Core/Services/Workspace/Reducers`), and it is general: any data update that moves the front of the
  list keeps the cursor and view by time, for a rolling window and for a prepend as well.
- **What a viewer hears** is in `ILinkedChartsPanel` (owner offline and back, lost connection and reconnected, could
  not be updated and up to date again, stopped sharing in another tab), once per spell, on the Interface channel.
  A guest owner is spoken as "Someone".
- **Stop or Copy.** When the website can load the owner's instrument the tab becomes a real chart; otherwise the tab keeps
  what the viewer has seen and says it cannot update. A restored kept copy is closed ("This shared chart is no longer
  available.").

## 6. The limits

| Limit | Value | Where |
|-------|-------|-------|
| Live shares an owner | 20 | `RelayShareLimits.MaxSharesPerOwner` |
| Viewers a share | 200 | `RelayShareLimits.MaxViewers` |
| Changes per 10 s (one account) | 30 | `MaxChangesPerWindow`, `ChangeWindow` |
| Bars a snapshot | 5000, newest kept | `MaxSnapshotBars`, `ShareWords.MaxBars` |
| Snapshot frame | 8 MB | `MaxSnapshotBytes` |
| Any other owner frame (an update) | 256 KB | `MaxUpdateFrameBytes` |
| Recipe kept with a share | 64 KB | `MaxRecipeBytes` |
| Log | 300 lines kept, 500 characters each | `LogLinesKept`, `MaxLogLine` |
| Owner name | 30 characters | `MaxOwnerName` |
| Access token | at most 15 min, 10 min issued | `DeviceAccessToken` |

The website's own limits are compared with the service's in tests, so the two cannot drift. An owner needs a display
name and a confirmed email address, on the desktop as on the website, and the service checks it (`eligible`).

## 7. Privacy and safety properties

These are the promises the code and tests hold. If you change any of them, say so in `CHANGES.md`.

- **The share id is a bearer secret.** Anyone who has it can read the share, so it is never spoken, never shown as a
  name, never a chart's symbol, never listed and never logged. The service's and the site's request logs are filtered so
  an address carrying an id is not written at the information level.
- **Per-page keys.** A page reads a desktop share only by a key it was given when it opened the share
  (`SharedFeedStore.Grant`): the chart's display name, the owner's venue and 128 random bits, joined with `~`. Only the
  name is spoken or shown; the venue is spoken as the provider. The key is never the share id, never shared between pages
  and ends when the tab, the page or the share ends (`Revoke`). Another person's page, a saved or restored tab, an
  imported workspace or a typed name cannot reach another share's bars; two shares of one instrument never share bars.
  A workspace export imported while the exporter's own key is live still resolves (open item).
- **Feed codes are never listed.** A shared series is found by its code (`SHARED_SR_{key}~{seriesId}`), which holds a
  viewer's key, so `SharedFeedSeriesProvider` lists nothing and answers only a code the caller already knows, and the
  data provider's symbol list is always empty. No indicator dialog, Properties list, plugin or API list can show one.
- **Shared bars are never written to disk** by the website's history store.
- **Only the owner publishes.** The service checks the token's subject against the share's owner for every write.
  Stopped is stopped forever: a stopped or taken-down id is never live again, one condition for every read and write.
  Ending a share (stop, new link or takedown) clears its chart and update log;
  only the id, owner and times stay, so the id is never handed out again.
- **Account deletion ends everything.** Deleting an account signs every device out and queues a signed notice; the
  service then deletes that user's shares in one transaction and closes their sockets. Single-device sign-out queues
  no notice (its access token expires within minutes). Delivery retries with a doubling wait.
- **Signed notices** (`RelayNotice`): the website tells the service things (a user was deleted, a device signed out, a
  share taken down) with an HMAC over a version line, the notice number, the timestamp, the kind and the body. The
  service refuses a timestamp outside a 5 minute window and a replayed signature; a resend of the same notice with a new
  time is answered as already done. The secret, the signatures and the bodies are never logged.
- **The service is a separate process** that only the tests reference, with a packaging guard that keeps it out of the
  downloads. It is never reached by a public address for anything except the owner's socket.
- **Plain text only.** Every user-written text in a share (names, drawing labels, log lines) is stripped of markup,
  control and direction-override characters on read and spoken as plain text.
- **No code crosses.** Scripts and plugins cross as numbers only.

## 8. What is not built, or not verified

See `TODO.md`, "Desktop sharing". In short: levels are not drawn on a desktop share; an upserted bar has no indicator
values until the next snapshot; the desktop has no viewer count; the MAUI head, Windows and Mac have never run or
built with this; no screen reader has been used on any of it; the sharing service has never run as a real deployment
with the real site; the three OS secret stores are untried; and release means shipping the sharing service, the
website and the desktop app together.

## Tests

`AccessibleTrader.Tests` holds them, named for what they pin: `DeviceAccessTokenTests`, `ShareDocumentTests`,
`ShareCheckTests`, `SharedFeedApplierTests`, `SharedFeedRefreshTests` (under `Sharing/`), the device sign-in
integration tests and the relay tests. Every guard was proven by putting its bug back and watching it go red.
