# Server setup & deployment (WebHost)

How to build, configure, and run the `AccessibleTrader.WebHost` on a Linux server. The
desktop/MAUI heads are not covered here — this is the browser/server side only.

## The three run modes

The same binary serves two modes, selected by flags/config:

| Mode | Flag | Who | Path base | Auth | Persistence |
|---|---|---|---|---|---|
| **Local** | (none) | one user on their own machine | `/` | none | local single dir |
| **Hosted** | `--accounts` | signed-in users, and guests when `Accounts__Guests=true` | `/terminal/` | Identity login | per-user (and per-guest) under the data root |

Without `--accounts` it is the plain single-user local app. The public website runs only the
hosted head, with guests on, at `/terminal/`; `/chart/` and `/app/` are 301 redirects to `/terminal/`
in nginx. The old `--demo` mode was removed on 2026-12-26: `--demo` and `Demo__Enabled` are ignored
(they change nothing), so an old service unit still starts, as Local or Hosted. A first visit in
either mode opens Crypto, Bitstamp, BTC/USDT, 1d, loaded.

**Guests (hosted).** Off unless `Accounts__Guests=true`, so a self-hosted server that turned
accounts on stays login-only after an upgrade. With it on, a visitor who is not signed in gets
the same chart as an account, keyed by a browser-session cookie (`att.guest`, 32 hex digits,
HttpOnly, no expiry), with data under `{Accounts__DataRoot}/guests/{id}`, outside `users/`, so
the leaderboard and account tools never see it. Guests cannot set up email, Telegram or webhook
delivery and cannot import data files. Each guest gets one browser tab (the
newest wins; the older tab stops and offers a reload), at most two chart tabs, and at most
`Accounts__MaxGuestsPerAddress` guests (default 3) per network address (an IPv4 address, or an IPv6 /64).
A fourth guest from one address is sent to `account/login?network=1`. `Accounts__MaxGuests` is only an
emergency cap on all guests together, off by default (0); a new guest past it is sent to
`account/login?full=1`. Signing in always works. The address is the client address nginx
passes in `X-Forwarded-For` (see the forwarded-headers note under the nginx section: Kestrel is on loopback
and nginx appends the real peer address last, which is the one the app takes). A guest who came in on a live shared chart's link (`/s/<link>`) takes no place;
each share's 200 viewers bound those instead. With single sign-on on, `full=1` reaches the
central sign-in as `reason=guest-full` and `network=1` as `reason=guest-network`. A sweeper clears a guest folder every 15 minutes once no tab is open and nothing
has been written, or no tab closed, for `Accounts__GuestIdleHours` (default 2), and drops the
guest's paper account from memory.

The path base follows the mode. A `PathBase` configuration value (`PathBase=/anything`,
env `PathBase`) overrides it in any mode; it exists so the browser test harness can run the
local terminal under a prefix the way production is served, and it is honoured on a
deployment too if you ever mount a head somewhere else. `App.razor` derives `<base href>`
from the request's path base, so the two cannot disagree.

**Local mode only:** the plain (no-flag) local app also registers a **desktop
system-tray applet** and background-alert monitoring so the server is usable with
the browser closed (see the User Manual). Both are gated to `HostMode.Full` and
are **never** active under `--accounts` — a hosted server has no
local user at the box and stays headless.

**Hosted mode: alerts while away** (since 2026-12-29). A hosted server runs its own alert
monitor (`HostedAlertMonitor`, `DemoPolicy.AllowHostedAlertsWhileAway`) for signed-in accounts
whose email address is confirmed, and emails what fires through the account relay (the same
`IAccountEmailSender` as sign-up mail; with no relay set up nothing is emailed). Settings:

| Key | Default | What it does |
|---|---|---|
| `AlertEmail:PerDay` | 10 | Alert emails per account per UTC day. Everything one check finds is one email. Liquidations are always sent. |
| `HostedAlerts:TwelveDataPerDay` | 200 | Twelve Data requests the alert monitor may spend a day, inside the server's one Twelve Data budget. `0` stops stock alerts while away. |
| `Accounts:PublicBaseUrl` | `https://accessibletrader.com/terminal` | The address put in emailed links (confirmation, stop this alert). |

## Prerequisites

- **.NET 10 runtime** (or publish self-contained, below — then no runtime needed).
- **`bubblewrap`** (`bwrap`) if you allow custom user scripts — since 2026-07 script
  execution is **refused** when bwrap is missing (it no longer silently falls back to
  process-isolation-only). (Hosted mode disables custom scripts anyway, so this only
  matters for a local/full server.)
- **nginx** (TLS termination + reverse proxy) for any public deployment.
- Audio is **browser-side** (WebAudio) for remote users, so a headless server needs no
  audio stack. (PipeWire/PulseAudio matters only for a *local* Linux user running the
  WebHost on their own desktop, where Orca speaks over D-Bus.)

## Build / publish

Publish self-contained per-RID. **Two gotchas, both already handled by the project but
worth knowing:**

```bash
dotnet publish AccessibleTrader.WebHost/AccessibleTrader.WebHost.csproj \
    -c Release \
    --runtime linux-x64 --self-contained true \
    -p:ServerPublish=true \
    -p:PublishSingleFile=false -p:PublishTrimmed=false \
    -o /opt/accessible-trader/app
```

- **Keep `-p:ServerPublish=true`.** Under `OutputType=WinExe` the SDK drops `blazor.web.js` from
  the static-asset manifest → the Blazor circuit never boots ("no data loaded"). Since 2026-08-26
  the `WinExe` condition is also gated on `IsOSPlatform('Windows')`, so a Linux publish no longer
  depends on this flag to stay safe — but keep passing it: it is what the release workflow uses on
  every RID, and it keeps the command correct if you ever publish from Windows.
  `WebHostStaticAssetManifestTests` fails the build's manifest if the asset goes missing again.
- **`plugins_trusted.manifest` is generated into the publish output automatically** (the
  `GeneratePluginTrustManifestOnPublish` target hashes the published plugin DLLs). Without a
  matching manifest, `PluginTrustPolicy.RequireTrusted` refuses every plugin → no data.

Smoke test after publish:
```bash
curl -sf http://127.0.0.1:5150/terminal/_framework/blazor.web.js   # must be 200 (hosted)
```

## Deploy acceptance criteria

**HTTP 200 on every page does not prove a deploy.** A `WinExe` build serves the app shell
happily and never boots a circuit, so the pages render blank. The list below is what
"it deployed fine" actually means; a deploy that answers 200 everywhere and fails any of
these is a **failed** deploy, not a partial one. Kept here so the repo carries the criteria
rather than only the deployment box knowing them.

```
endpoints.json size                  ~107,800   (~93,700 = a WinExe build, will not boot)
/terminal/_framework/blazor.web.js      200, ~200,500 bytes
/terminal/                       →   200 and a Set-Cookie att.guest (guests on)
/terminal/_blazor/negotiate    POST →   JSON containing connectionToken
/terminal/Account/Login         GET →   200
/terminal/Account/Login        POST →   400, never 405
/chart/x and /app/               →   301 to /terminal/x and /terminal/
manifest identical across dirs       md5sum matches on terminal + publish
systemctl NRestarts                  0
journalctl -p err since deploy       empty
browser harness                      128/128
```

**`/healthz/deep`**, asked on the server itself, is the operator's one-screen check (a 404
through nginx, so the public cannot read it):

```
$ curl -s http://127.0.0.1:5150/healthz/deep
version: 2.13.1+bcb6b097
now: 2026-11-20 12:53:32 UTC
up: 3 h 12 min
memory: 410 MB
clock: 0.3 s in step next to Kraken, read 12 s ago      (WARNED when > 15 s off, 3 in a row)
disk: 41.2 GB free (52%) under the data root             (LOW under 10%)
leaderboard: written 2 min ago                           (STALE after 15 min; hosted only)
```

`/healthz` stays the trivial readiness probe (no disk, no providers); do not point systemd or
nginx at the deep one.

The single cheapest tell that a build is correct, and the only one that does not depend on
the test suite having been run:

```bash
stat -c%s <publish-dir>/AccessibleTrader.WebHost.staticwebassets.endpoints.json
```

The `400, never 405` line is a regression check with history: routing once ran before
`UsePathBase`, so login and register POSTs under a path prefix stuck at 405 off the
GET/HEAD-only static fallback. Both hosted heads are served under prefixes, so this is not
one configuration among several — it is the only one.

```bash
curl -s -o /dev/null -w '%{http_code}\n' -X POST \
  -d 'Input.Email=x@y.z&Input.Password=nope' \
  https://<host>/terminal/Account/Login
```

**Plugin trust lines differ by head, and that is normal.** The terminal loads plugins at boot
and logs its 33 "matches trusted hash" lines within a second. A hosted server loads them **lazily, on
the first chart request**, so it logs none until a visitor arrives — historically anywhere from
27 minutes to 8 hours after a restart. Reading zero on a hosted server just after a restart is not a
trust failure. The check that holds immediately is that the manifest is byte-identical
everywhere, since one rsync feeds all three directories:

```bash
md5sum /opt/accessible-trader-terminal/plugins_trusted.manifest
```

**The browser harness is the only check that proves the app *renders*** — it drives a real
Chromium against a real Kestrel running the real WebHost on the commit being deployed.
Everything else on the list proves the server answers.

```bash
npx playwright@1.64.1 install chromium     # first run, and after each Playwright move: the .NET driver wants build 1248
dotnet test AccessibleTrader.BrowserTests/AccessibleTrader.BrowserTests.csproj \
  -c Release -p:UseRazorSourceGenerator=false
```

On a machine that is already serving the terminal, add
`Kestrel__Endpoints__Http__Url=http://127.0.0.1:5199` in front of that command. The harness
binds port 0 for the host under test but the builder still reads the WebHost's
`appsettings.json`, which names 5145 — the hosted server's port — so the extra bind collides. That is a
known defect in `TerminalServerFactory`, filed in `TODO.md`; the override is the workaround
until it is fixed.

## Environment variables

| Variable | Mode | Purpose |
|---|---|---|
| `Kestrel__Endpoints__Http__Url` | all | bind address, e.g. `http://127.0.0.1:5150` (behind nginx) |
| `ASPNETCORE_ENVIRONMENT` | all | `Production` for deploys |
| `Accounts__Enabled` | hosted | `true` (equivalent to `--accounts`) |
| `Accounts__Guests` | hosted (optional) | `true` lets visitors who are not signed in use the chart as guests (see *The three run modes*). Default `false`. |
| `Accounts__MaxGuests` | hosted (optional) | emergency cap on all guests together; a new guest past it is sent to sign in. Default `0` (off). |
| `Accounts__MaxGuestsPerAddress` | hosted (optional) | most guests from one network address (IPv4 address or IPv6 /64); a new guest past it is sent to sign in with its own reason. Default `3`. |
| `Sso__TerminalSecret` | hosted (optional) | single sign-on with the central accounts at codyhurst.com: the base64 of 32 random bytes, the same secret the PHP side signs with. Unset = the terminal keeps its own sign-in pages. A value that is not valid base64 stops the server starting. `Sso__LoginUrl`, `Sso__RegisterUrl`, `Sso__LogoutUrl`, `Sso__AccountUrl`, `Sso__DeleteUrl` (where the account page sends people to delete their account, default `https://codyhurst.com/account/delete`; the central site then calls `POST {PathBase}/sso/account-deleted` with a signed `token` form field, audience `terminal-account-deleted`, to remove the terminal's half; it needs no cookie and is not in the strict sign-in rate limit), `Sso__TerminalUrl` and `Sso__Issuer` override the codyhurst.com defaults. Keep it in the env file, never in git. |
| `Accounts__GuestIdleHours` | hosted (optional) | hours a closed guest's folder is kept before the sweeper clears it. Default `2`. |
| `HostedData__TwelveDataPerMinute` | hosted (optional) | Twelve Data chart fetches a minute for the whole server, shared by every visitor (the hosted head shares one copy of each chart and refreshes the most-viewed ones itself). Default `8`, the basic plan; raise it with the plan. |
| `Hosted__LiveSettingsFile` | hosted (optional) | a JSON file read again whenever it changes, for the `Pine` settings below without a restart, e.g. `/etc/accessible-trader-terminal.live.json` holding `{ "Pine": { "Enabled": true } }`. A broken file is skipped (every setting in it at its default) and the journal says so. |
| `Pine__Enabled` | hosted (optional) | `false` pauses every visitor's Pine scripts at once (they hear so); `true` starts them again. The off switch. Default `true`. |
| `Pine__PoolSlots` | hosted (optional) | Pine history runs at once for the whole server, one per visitor, given round in turn. Default `6`. |
| `Pine__RunsPerMinute` | hosted (optional) | history runs a minute per script per visitor before it is slowed (adding or changing a script counts too). Default `20`. |
| `Pine__MaxSaved` | hosted (optional) | saved Pine scripts and libraries per account. Default `50`. Applies to pages opened after a change. |
| `Pine__MaxScriptKb` | hosted (optional) | largest Pine script in kilobytes. Default `200`. Applies to pages opened after a change. |
| `Pine__MaxRunning` | hosted (optional) | Pine scripts on one visitor's charts at once. Default `5`. Applies to pages opened after a change. |
| `Pine__PauseAboveMb` | hosted (optional) | the memory watchdog: while the server uses more than this many megabytes, Pine scripts pause, and they start again under 85% of it. `0` turns it off. Default `8192`. |
| `Markets__Refresh` | hosted (optional) | `true` fetches the website's markets figures (big picture, calendar, market pages) from their publishers once a day at 22:30 UTC and serves them at `/terminal/api/markets`. Default off; set it on the one public server only, since every publisher is asked once a day per server. |
| `Markets__EiaKey` | hosted (optional) | the US Energy Information Administration's API key, for the oil prices on the big picture. Without it oil is left out and the rest is fetched as usual. Never logged. |
| `Markets__StocksEveryMinutes` | hosted (optional) | how often the stocks and indices pages' prices are fetched from Twelve Data (with `TWELVEDATA_APIKEY`), only while someone has read `/terminal/api/markets` in the last hour. Default `60`, never under `15`. Needs `Markets__Refresh`. |
| `Launch__Disabled` | all | `true` (equivalent to `--no-launch`): do not open a browser at start. A server has none to open. |
| `PathBase` | all (optional) | overrides the mode's path base; see *The three run modes* above |
| `Accounts__DataRoot` | hosted | where per-user data + `auth.db` + `dp-keys` live, e.g. `/var/lib/accessible-trader-terminal` |
| `Leaderboard__OutputPath` | hosted (optional) | where the public leaderboard JSON is written. Default `{Accounts__DataRoot}/public/leaderboard.json`; on a real server point it outside the data root — see *Public leaderboard file* below. |
| `TWELVEDATA_APIKEY` | hosted | server-side stock/forex market-data key (read-only; never a trading credential). Falls back to `DEMO_TWELVEDATA_APIKEY`. |
| `FRED_APIKEY` | hosted | server-side FRED key — unlocks the Economic market (CPI, NFP, GDP, unemployment, fed funds, yields). Read-only public research data. Falls back to `FRED_API_KEY`. |
| `ACCOUNTS_SEED_EMAIL` / `ACCOUNTS_SEED_PASSWORD` | hosted (optional) | provision one owner/admin account at startup, bypassing the public password policy. Idempotent. |
| `Accounts__OwnerEmail` | hosted (optional) | the account whose Web Push subscriptions receive operator notices (today: password-reset requests when no email service is configured). Defaults to `ACCOUNTS_SEED_EMAIL`. |
| `Accounts__PublicBaseUrl` | hosted | public base URL used in emailed links, including the PathBase. Default `https://accessibletrader.com/terminal`. The admin `--reset-link` setting (`Accounts__ResetLinkBaseUrl`) is separate and unchanged. |
| `AccountEmail__Host` | hosted (optional) | SMTP relay host. Default `smtp-relay.brevo.com`. |
| `AccountEmail__Port` | hosted (optional) | SMTP submission port. Default `587` with STARTTLS. |
| `AccountEmail__User` | hosted (optional) | SMTP username. With no user/password the email service is off and account mail is not sent. |
| `AccountEmail__Password` | hosted (optional) | **SMTP password/key — the only secret in this group.** Set it in the environment file, mode 0600. |
| `AccountEmail__From` | hosted (optional) | sender address. Default `noreply@accessibletrader.com`. |
| `AlertEmail__PerDay` | hosted (optional) | how many alert emails (alerts and paper fills found while the browser is closed) one account gets in a UTC day. Default `10`, at least `1`; later ones are counted and named in the next email, and a paper liquidation is always sent. |
| `HostedAlerts__TwelveDataPerDay` | hosted (optional) | how many Twelve Data requests a day the alerts-while-away monitor may make for stock alerts, from the server's one Twelve Data budget. Default `200`; `0` stops stock alerts while away. |
| `AccountEmail__FromName` | hosted (optional) | sender display name. Default `Accessible Trader`. |
| `Accounts__SupportEmail` | hosted (optional) | the address account emails and the forgot-password page tell people to write to. Default `support@accessibletrader.com`. |
| `ACCESSIBLETRADER_SECURITY_EVENT_PERSIST` | all (optional) | `0` or `false` keeps security events in memory only. Default: written to disk, per user (instance-wide when no user is signed in). |
| `ACCESSIBLETRADER_SECURITY_EVENT_DIR` | all (optional) | one directory for every security event file instead of the per-user folders, for operators shipping them to a log collector |
| `ACCESSIBLETRADER_ALLOW_UNVERIFIED_PLUGINS` | development only | `1` or `true` loads plugin DLLs that are not in `plugins_trusted.manifest`. Never set this on a server. |
| `XDG_DATA_HOME` / `XDG_CACHE_HOME` | optional | isolate a staging instance's state from a live one |

Every setting the server reads must have a row here; `ServerSetupDocumentsEverySettingTests` fails the
build when one is read and not listed.
| `ACCESSIBLETRADER_ALLOW_UNSANDBOXED_SCRIPTS` | desktop/local only | `1` opts into running custom scripts when the OS sandbox primitive is missing (bwrap / sandbox-exec / AppContainer). Default: script execution is **refused** without the sandbox. Every launch under the override is recorded to the security event log. Never set this on a server. |

Bitstamp crypto needs **no** key. Real broker keys are never held server-side (hosted is
paper-only; the API-keys modal is gated off).

### Public leaderboard file

The hosted head writes one public JSON file for the website to render, by default at
`{Accounts__DataRoot}/public/leaderboard.json`, every five minutes. Set
`Leaderboard__OutputPath` to choose another location.

**On a real server, point it OUTSIDE the data root.** The data root is `0700` (and
`dp-keys/` is asserted private), so the web server user cannot traverse into it to read a
file left there. A working arrangement:

```ini
Leaderboard__OutputPath=/var/lib/accessible-trader-public/leaderboard.json
```

with `/var/lib/accessible-trader-public/` a directory mode `0750`, owned by the terminal's
service user with the web server's user in its group. The publisher creates the folder if it
is missing, writes atomically (temp file + rename, so a reader never sees half a file) and
sets the file mode to `0640` explicitly on Unix — the service runs with a `077` umask, and
the web server reads through the group. If the mode cannot be set the run logs a warning;
fix the ownership/permissions rather than widening the file.

The file contains only display names and paper-trading figures. A user appears only after
opting in and setting a display name; emails and user ids are never written.

### Signed in or not, for the website

`GET {PathBase}/account/status` (hosted only, anonymous) answers
`{"signedIn": true|false, "displayName": "..."|null}` with `Cache-Control: no-store`. The
public website uses it to show "My account" and "Sign out" instead of "Create your free
account". It only works when the website and the chart share a host (accessibletrader.com
serves the chart under `/terminal/` through `snippets/terminal-proxy.conf`), because the
session cookie is `__Host-` and goes only to the host that set it; the endpoint sends no CORS
headers, so another site cannot read it. The user is looked up on every ask, so a deleted
account reads as signed out. The display name is the only thing it reveals, never the email.

### Account email (Brevo SMTP)

Account mail is optional. It is off unless **both** `AccountEmail__User` and
`AccountEmail__Password` are non-empty; when it is off, ForgotPassword falls back to the
admin-mediated flow below and the change-email section on `/account/manage` shows no form.
When it is on, the server sends plain-text mail through `smtp-relay.brevo.com:587` with
STARTTLS: password-reset links, change-email confirmation links (to the new address), and
"your password/email was changed" notices (to the old address). Every message ends with the
support address from `Accounts__SupportEmail`.

Only `AccountEmail__Password` is secret. Put it in `/etc/accessible-trader-terminal.env`
(mode 0600) and never in the unit file or a repository. The application logs the
recipient's **domain**, the subject and success/failure — never the password, a token, or a
link that carries a token. The reset-email throttle (one per address per five minutes) is
in memory, so a restart forgets it.

Brevo setup: verify `accessibletrader.com` as a sender/domain, copy Brevo's DNS records
into the DNS provider, create an SMTP key, and use the Brevo account's SMTP login as
`AccountEmail__User` and the key as `AccountEmail__Password`.

### Market data available

Neither server-keyed build holds user broker keys, so both curate the provider/market lists
down to sources that work without one — but they curate to **different widths**, and that
distinction is the whole design.

**Hosted (`--accounts`, logged in)** — the full app minus the desktop-only differentiators.
Every provider that needs no user key is offered, and the choice between them is the user's:

- **Crypto** — Bitstamp, Binance, Kraken, MEXC (all live WebSocket); Gemini and
  Kraken Futures historical-only
- **Stock / Forex / Index** — Twelve Data (seeded key). Its free-tier symbol-*list* endpoints
  are unusable (`/stocks` is empty, `/forex_pairs` returns 1000+ obscure pairs), so a curated
  starter list of majors is shown; **symbol search still charts any other valid ticker.**
- **Economic** — FRED (seeded key: CPI, NFP, GDP, unemployment, fed funds, yields), SEC EDGAR
- **OnChain** — CoinGecko, CoinMetrics, DefiLlama, Mempool, BGeometrics
- **Derivatives** — BinanceDerivatives, OkxDerivatives, Deribit, BinanceVision, CFTC, FINRA
- **Sentiment** — AlternativeMe, Wikipedia
- **MyData** — the user's own imported datasets, from their per-user directory

Hosted keeps the full timeframe + indicator suite and free symbol search.

The membership rule for hosted, kept in `DemoPolicy.HostedProviders`: a provider belongs there
if its public data needs **no credential at all**, or the server **seeds** its key at startup.
Anything else must stay out — hosted has the API-keys modal switched off, so a key-required
provider can only ever render as a dead-end "API key required". Live streaming is a separate,
narrower list (`HostedStreamingProviders`): only venues with a public WebSocket, because asking
a historical-only provider to stream just loops on reconnects.

To offer more, seed the key in the `seeds` table in `Program.cs` and add the provider to
`HostedProviders` (and `HostedStreamingProviders` if it streams).

### Analytics series cache

Economic / on-chain / derivatives / sentiment fetches are cached to `CacheDirectory` (shared
across hosted users — public data, one copy for everyone), keyed by
provider+market+symbol+timeframe+window. TTL is half the bar interval, clamped to 15 min … 12 h,
so a daily FRED series is fetched at most twice a day however many people chart it. Tradeable
markets are never cached: their last bar moves on every tick.

## Data layout (hosted)

Under `Accounts__DataRoot`:
```
auth.db          Identity accounts (AspNetUsers, …)
users/{userId}/  per-user data — settings, sound design, paper-trading, journal, and:
                   Workspaces/       saved layouts, alerts.json, __last-session__ autosave
                   Workspaces/Backups/, Backups/  a copy a day (7 kept) of each saved layout,
                                     alerts.json and paper_account.json — the file as it stood
                                     before the day's first save (UTC)
                   IndicatorPrefs/   per-indicator colours, thickness, sonification
                   SecurityEvents/   this user's audit log
                   OrderAudit/       orders-yyyy-MM.jsonl: one line per order sent, refused,
                                     cancelled or reported back (20 MB a month at most). On the
                                     local app there is one folder, so one file.
                   change-log.json   Alt+U's change log (at most 500 entries, 7 days)
                   headlines.json    the Go bar's NEWS list (at most 3,000, 35 days)
cache/           SHARED HTTP / analytics-series cache (public market data, one for everyone)
dp-keys/         DataProtection key ring (auth cookies + antiforgery; persisted so restarts
                 don't log everyone out). Owner-only 0700, asserted at startup.
secrets/         encrypted process-wide market-data secrets (e.g. the Twelve Data key),
                 pinned under the data root so the instance is self-contained
SecurityEvents/  INSTANCE-level audit log — sandbox fallbacks, plugin trust rejections,
                 OAuth token failures. Properties of the server, not of one account;
                 per-user auth events live in users/{userId}/SecurityEvents/ instead
vapid-keys.json  Web Push keypair. Public key plain, private key DataProtection-encrypted
                 (file mode 0600); losing it orphans every browser push subscription
reset-links/     0600 files holding admin-minted password-reset URLs, swept after 2 days
```
`users/anon/` may appear empty in unauthenticated contexts — harmless (the app gates with
`RequireAuthorization`, so anonymous requests can't persist anything).

> Until 2026-08-27 that was **not** harmless: every authentication audit event is written
> from a Razor Page, a Razor Page request is not a Blazor circuit, and `ICurrentUser` was
> only ever populated by the circuit handler — so all users' sign-ins, failures, lockouts,
> 2FA changes and password resets pooled into `users/anon/SecurityEvents/`, email
> addresses and client IPs included, in a directory whose name says it holds no user data
> (and which `HostedAlertMonitor` skips when pruning). If you have an `anon` directory
> with a `SecurityEvents/` folder in it, that is the old pooled log: it is PII, it is not
> attributable to any one account, and it can be deleted once you have read it.

> **Anything under `users/{id}/` is per-user by virtue of going through `IPlatformPathService`.**
> A service that builds its own path from `Environment.GetFolderPath(LocalApplicationData)`
> silently opts out of that and gets one shared directory for the whole server — which is how
> workspaces, indicator preferences and the security event log all came to be shared. Use
> `IPlatformPathService` for user state and `PlatformPaths` for machine-level paths; never
> `GetFolderPath` directly. See the warning under *Upgrading* for why the latter is unsafe on
> Unix even in the single-user case.

### Upgrading an instance that predates per-user workspaces

Workspaces, indicator preferences and security events used to live in ONE shared directory.
After upgrading they resolve under `users/{userId}/`, so existing state has to be moved or it
simply disappears from the UI — the files are still on disk, the app just no longer looks there.
Saved layouts, **`alerts.json`** (background alert monitoring goes quiet without it) and the
`__last-session__` autosave are the ones that matter. Move the old directory's contents into the
right account's folder rather than copying only the autosave:

```bash
systemctl stop accessible-trader-terminal
OLD=/var/lib/accessible-trader-terminal/xdg-data/AccessibleTrader
NEW=$OLD/users/<userId>
cp -rn "$OLD/Workspaces"/.      "$NEW/Workspaces/"      2>/dev/null || true
cp -rn "$OLD/IndicatorPrefs"/.  "$NEW/IndicatorPrefs/"  2>/dev/null || true
systemctl start accessible-trader-terminal
```

Leave the originals in place as a backup until the account confirms its layouts and alerts are
back. With more than one account there is no correct automatic answer — the shared directory has
no record of who wrote what, so pick the account it belonged to deliberately.

> **Check where the old state actually is before you start.** On Unix,
> `Environment.GetFolderPath(LocalApplicationData)` returns an **empty string** when the
> directory it resolves to does not exist — including when `XDG_DATA_HOME` names a directory
> nobody created. The resulting path is *relative* and resolves against the process's working
> directory, so state could be sitting in the deployment directory (which a redeploy replaces)
> rather than the state root the unit file names. Create the XDG directories in `ExecStartPre`.

### Historical OHLCV store

Closed bars are written to `trader_local.db` on every successful fetch and served back on
scrollback, so panning through history stops re-hitting the provider. Retention is the newest
50,000 bars per (market, provider, symbol, timeframe). The live edge is always fetched fresh.

Note the location: this database is **not** under `Accounts__DataRoot`. It resolves to
`$XDG_DATA_HOME/AccessibleTrader/trader_local.db` (default `~/.local/share/AccessibleTrader/`),
because the factory must stay a singleton and so cannot read the per-circuit path service. Its
contents are public market data, so sharing is harmless — but two services on one box **will**
write to the same file unless each gets its own `XDG_DATA_HOME`, which is the same isolation the
secret store needs. Set it per service.

The schema is created with EF's `EnsureCreated`, which is **create-or-nothing**: it will not
alter a database that already has tables. There is no migration path, so if `OhlcvEntity` ever
gains a column, delete `trader_local.db` on deploy and let it rebuild — it is a cache, and
nothing in it is authoritative. The store logs at **Error** when its table is unusable, which is
the signal to do that; ordinary misses log at Warning.

> **Two services on one box:** when `Accounts__DataRoot` is set, the shared secret store
> lives under it (`secrets/`). This matters if you run two `--accounts`
> services on the same box: without it, both resolve their secret store to the default
> `~/.local/share/AccessibleTrader` and clobber each other's encrypted market-data secret
> (last writer wins, because each persists DataProtection keys to a different ring). Pinning
> the secret store under each instance's own data root makes them independent. Setting
> `XDG_DATA_HOME`/`XDG_CACHE_HOME` per service achieves the same isolation for everything else.

## systemd unit (hosted example)

`/etc/systemd/system/accessible-trader-terminal.service`:
```ini
[Unit]
Description=Accessible Trader (hosted accounts terminal)
After=network.target

[Service]
User=debian
WorkingDirectory=/opt/accessible-trader/app
ExecStart=/opt/accessible-trader/app/AccessibleTrader.WebHost --accounts --no-launch
EnvironmentFile=-/etc/accessible-trader-terminal.env
Restart=on-failure

[Install]
WantedBy=multi-user.target
```
`/etc/accessible-trader-terminal.env`:
```ini
ASPNETCORE_ENVIRONMENT=Production
Kestrel__Endpoints__Http__Url=http://127.0.0.1:5150
Accounts__Enabled=true
Accounts__DataRoot=/var/lib/accessible-trader-terminal
TWELVEDATA_APIKEY=xxxxxxxx
# ACCOUNTS_SEED_EMAIL=owner@example.com
# ACCOUNTS_SEED_PASSWORD=...
# Account email (optional; only the Password is secret)
# AccountEmail__User=your-brevo-smtp-login
# AccountEmail__Password=your-brevo-smtp-key
# AccountEmail__From=noreply@accessibletrader.com
# Accounts__PublicBaseUrl=https://accessibletrader.com/terminal
# Guests (the public website turns them on)
# Accounts__Guests=true
# Accounts__MaxGuestsPerAddress=3
# Accounts__MaxGuests=0
# Accounts__GuestIdleHours=2
```
Keep this file `0600` and owned by the service user.

## nginx reverse proxy

TLS terminates at nginx; the app trusts `X-Forwarded-Proto`/`-For` (via
`UseForwardedHeaders`, enabled in accounts mode) so cookies are marked `Secure` and the
rate limiter sees real client IPs. Proxy the subpath to the app's loopback port, and pass
the WebSocket upgrade for the `/_blazor` SignalR circuit:

```nginx
# in the trade.codyhurst.com server { } block
location = /terminal { return 301 /terminal/; }
location ^~ /terminal/ {
    proxy_pass http://127.0.0.1:5150;
    proxy_http_version 1.1;
    proxy_set_header Upgrade $http_upgrade;
    proxy_set_header Connection $connection_upgrade;   # map: ""→"", "websocket"→"upgrade"
    proxy_set_header Host $host;
    proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
    proxy_set_header X-Forwarded-Proto $scheme;
    limit_conn att_terminal 10;                        # per-IP connection cap
}
```
### Shared charts: the access log and takedown

A shared chart's link (`/terminal/s/<link>`) is the only key to it, and nginx's default access log
keeps every address in full. The app's own logs keep a link's first 6 characters only; do the same
in nginx with a log format that cuts the link (add the `map` and `log_format` in `http { }`, the
`access_log` in the server block):

```nginx
map $request_uri $att_logged_uri {
    "~^(?<keep>/terminal/s/[A-Za-z0-9_-]{6})[A-Za-z0-9_-]*(?<rest>.*)$" "${keep}...${rest}";
    default $request_uri;
}
log_format att_masked '$remote_addr - $remote_user [$time_local] '
                      '"$request_method $att_logged_uri $server_protocol" $status $body_bytes_sent '
                      '"$http_referer" "$http_user_agent"';
access_log /var/log/nginx/access.log att_masked;
```

The shared page sends `Referrer-Policy: no-referrer`, so the link does not come back in the referer
field of later requests. Check with `sudo nginx -t` before reloading.

A reported chart is taken down on the server itself (the report email has this line, with the link
filled in). Viewers already watching are told "This chart was taken down." at once, and the link
cannot be followed or shared again:

```bash
ssh debian@codyhurst.com 'curl -sS -X POST http://127.0.0.1:5150/admin/shares/<link>/takedown'
```

It answers only a request made on the server, not through nginx: anything carrying
`X-Forwarded-For`, `Forwarded` or (after the forwarded-headers step) `X-Original-For` gets 404, as
does any address that is not loopback. "Taken down. Its viewers were told." means done; 404 with "No
chart is shared under that link." means it was already gone or the link is wrong.

The old addresses are permanent redirects, so bookmarks and emailed links keep working:

```nginx
location = /chart { return 301 /terminal/; }
location ^~ /chart/ { rewrite ^/chart/(.*)$ /terminal/$1 permanent; }
location = /app { return 301 /terminal/; }
location ^~ /app/ { return 301 /terminal/; }
```

The app *also* runs an
in-process per-IP fixed-window rate limiter in accounts mode, so nginx `limit_conn` and
the app limiter are belt-and-braces. Since 2026-07 the app limiter has two tiers per
client IP (`AuthRateLimitPolicy`): 200 req / 10 s for general traffic, and a strict
10 attempts / 5 min for POSTs to `/account/login` and `/account/register`, so one IP
cannot brute-force credentials at page-load rates. Identity's per-account lockout is
the second layer behind it.

## Security checklist (hosted)

- HTTPS only at nginx; `Secure` + `HttpOnly` + `SameSite=Lax` auth cookie (14-day sliding),
  named `__Host-att.auth` since 2026-07 — the `__Host-` prefix pins it to the exact host
  over HTTPS (Path=/, no Domain) and the neutral name drops the ASP.NET Identity
  fingerprint. NOTE: deploying this rename signs every existing session out once.
  `SameSite=Lax` also blocks cross-site WebSocket hijacking of the Blazor circuit —
  browsers do not attach Lax cookies to cross-site WebSocket handshakes.
- Identity lockout: 10 failed attempts → 15-minute cool-off, enforced for new accounts.
  Sign-in shows the same generic message whether the password was wrong or the account
  is locked (no enumeration oracle); the real reason is in the security event log,
  which since 2026-07 records login success/failure/lockout and registration with the
  real client IP (via `X-Forwarded-For`). Registration has a screen-reader-safe
  honeypot and returns a generic message on duplicate email.
- Optional TOTP two-factor authentication (2026-07): any user can enroll an
  authenticator app at `/account/security` → "Set up two-factor authentication".
  Enrollment is accessible-first (copyable setup key grouped in fours; the QR code
  is the phone-scan convenience), issues ten single-use recovery codes shown once,
  and every 2FA event (enable, disable, challenge success/failure, recovery-code
  use, code regeneration) lands in the security event log with the client IP.
  Disabling 2FA or regenerating codes requires the CURRENT password (a hijacked
  session can't quietly strip the second factor), and disabling resets the
  authenticator key so re-enrollment always mints a fresh secret. Failed codes
  count toward the same 10-attempt lockout as passwords. No new infrastructure —
  Identity's default token providers, same auth.db.
- Response security headers are set by the app on every response (`SecurityHeadersPolicy`,
  added 2026-07): CSP (`script-src 'self'`, `frame-ancestors 'none'`),
  `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy`,
  `Permissions-Policy`, and HSTS on HTTPS requests (accurate behind nginx because
  `X-Forwarded-Proto` is honoured). Don't set conflicting duplicates in nginx.
- `dp-keys/` persisted and **backed up** (losing it invalidates all sessions/antiforgery
  and orphans the encrypted secret store). Restrict it to the service user:
  `chmod -R 700` on the directory, owned by the service account, no other readers.
  Since 2026-08-27 the app also asserts this at startup — it tightens `dp-keys/` to
  `0700` itself and **refuses to start** if the directory is still readable or writable
  beyond its owner. The keys are stored unencrypted, so read access to that directory is
  read access to every session; a documented `chmod` is not a control, and the matching
  `UMask=0077` unit drop-in is still an open item.
- Back up `auth.db` + `users/` + `dp-keys/` (single instance = single disk).

## Password reset (email, with admin fallback)

Users who forget their password use **Forgot password** on the sign-in page, which never
confirms whether an address exists. With the email service configured it emails a one-day
Identity reset link straight to the address on file
(`{Accounts__PublicBaseUrl}/account/resetpassword?email=…&token=…`), at most once per
address per five minutes; the page's neutral answer is identical whether the address exists,
whether the send happened, or the throttle swallowed it. Without the email service it falls
back to the original support-contact flow described below. Either way the request is logged
as an `AuthPasswordResetRequested` security event with the client IP.

**Where there is no email service, you are told rather than left to find it.** The request
is pushed to the owner account's Web Push subscriptions — "Password reset requested:
user@example.com asked for a reset link from 203.0.113.9. Run --reset-link …" — and written
to the journal at **Warning**, which a log scrape can key on. The owner account is
`Accounts__OwnerEmail`, falling back to `ACCOUNTS_SEED_EMAIL`; sign in as it once and enable
push notifications in the terminal so the subscription exists. Two requests sat unread in
the security-event file for ten days each before this existed; neither was real, and that
was luck. The page still never looks up the account that was named, so nothing here leaks
whether an address is registered.

You can then mint a reset link out of band (still useful when mail is down or disabled):

```
dotnet AccessibleTrader.WebHost.dll --accounts --reset-link user@example.com
```

This mints a one-time reset URL (Identity token, default 1-day expiry) WITHOUT starting
the server, writes it to an owner-only (`0600`) file under `reset-links/` in the data
root, and prints **the path** — not the token. Read the file, deliver the link to the
user through a trusted channel, then delete it; links older than two days are swept on
the next run. The user sets their own new password on the ResetPassword page (the admin
never sees it); success is audited as `AuthPasswordReset`. Unknown emails produce the
same generic CLI output (no enumeration even at the console).

> The command used to print the URL to stdout. Under `systemctl` that is the journal,
> so a live password-reset token — a full password change with no second-factor
> challenge — was persisted to disk, readable by anyone in `systemd-journal`,
> indefinitely, long after the reset had been used. If you ran an older build this way,
> scrub the journal (`journalctl --vacuum-time=…`) and rotate any link that was minted.
- Real-money trading and broker keys are **desktop-only** — never on the server.
- Custom user scripts are **off** in hosted mode (server-side Roslyn = RCE risk). Anywhere
  scripts ARE enabled (local WebHost / desktop Linux), `bubblewrap` must be installed —
  without it, script execution is refused rather than silently unsandboxed.
- Bind Kestrel to loopback (`127.0.0.1`); nginx is the only public entry.

## Known limitations (current)

- **No registration email confirmation** (`RequireConfirmedAccount=false`): anyone can
  register any address. Transactional email now exists for password resets and email
  changes, but registration does not yet send a confirmation.
- **Per-user OHLCV cache** (first cut); a shared symbol-keyed connection pool is the
  documented efficiency optimisation (see `HOSTED_ACCOUNTS_STRATEGY.md`).

See also: `HOSTED_AUTH_PERSISTENCE_DESIGN.md`, `HOSTED_ACCOUNTS_STRATEGY.md`,
`WEBHOST_MULTI_USER_SCOPING.md`, and `RELEASING.md`.
