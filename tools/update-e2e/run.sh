#!/usr/bin/env bash
# The updater, end to end, on this Linux machine (docs/UPDATER_DESIGN.md section 8).
#
# Builds the Linux browser download twice from the committed source, as 2.19.0 and 2.19.1, signs a
# manifest for the second with a throwaway key, serves it as the website and the GitHub release
# would, installs the first, and has a headless browser press Download update and Install now. It
# passes when the server that answers afterwards is 2.19.1, the open tab reloaded by itself in
# under 30 seconds without saying its session ended, and the reloaded page said "Accessible Trader
# 2.19.1 is installed."
#
# Only the copy built here is changed, and only in three places: the website address, the download
# address (both a local server) and the public key (the throwaway one). The shipped code has no
# switch for any of them. Run it before a release; it takes a few minutes and about 1 GB.
#
# Silent and separate: the test server gets its own HOME, XDG folders and runtime folder, no
# session bus (no notification, no tray, no Orca) and no sound server. Where spd-say is installed
# the server speaks through it, and the speech-dispatcher it starts reads the test HOME's config,
# whose only voice writes each sentence to spoken.txt. The browser runs headless and muted with no
# accessibility bridge. Nothing reaches the desktop or the screen reader.
#
# Usage: tools/update-e2e/run.sh [work dir]    (default: ../att-update-e2e next to the repo)
#        REUSE=1 tools/update-e2e/run.sh ...   (skip the build; reuse the last run's downloads)
# Needs: dotnet, node 22+, openssl, unzip, zip, python3, gawk, and a Chromium (CHROME=..., or Playwright's).

set -euo pipefail

repo=$(cd "$(dirname "$0")/../.." && pwd -P)
work=${1:-$(dirname "$repo")/att-update-e2e}
site_port=${SITE_PORT:-5291}
app_port=${APP_PORT:-5292}
old=2.19.0 new=2.19.1
rid=linux-x64

chrome=${CHROME:-$(ls -d "$HOME"/.cache/ms-playwright/chromium-*/chrome-linux64/chrome 2>/dev/null | sort -V | tail -1)}
[ -x "$chrome" ] || { echo "No Chromium found; set CHROME." >&2; exit 2; }
for p in "$site_port" "$app_port"; do
    if (exec 3<>"/dev/tcp/127.0.0.1/$p") 2>/dev/null; then echo "Port $p is in use." >&2; exit 2; fi
done

zip_old="$work/dist/$old/AccessibleTrader-WebHost-$old-$rid.zip"
zip_new="$work/dist/$new/AccessibleTrader-WebHost-$new-$rid.zip"
# REUSE=1 keeps the key, the source and both downloads from the last run, and starts again from
# the install (a minute instead of several).
if [ "${REUSE:-0}" = 1 ] && [ -f "$zip_old" ] && [ -f "$zip_new" ] && [ -f "$work/key/test.pem" ]; then
    echo "Work folder: $work (reusing the last build)"
    rm -rf "${work:?}"/{site,install,home,run,browser}
    mkdir -p "$work"/{site,install,home,run,browser}
    chmod 700 "$work/run"
else
rm -rf "${work:?}"
mkdir -p "$work"/{src,dist,site,install,home,run,browser,key}
chmod 700 "$work/run"
echo "Work folder: $work"

# ── A throwaway key ──────────────────────────────────────────────────────────────────────────
openssl ecparam -name prime256v1 -genkey -noout -out "$work/key/test.pem" 2>/dev/null
public=$(openssl pkey -in "$work/key/test.pem" -pubout -outform DER 2>/dev/null | base64 -w0)

# ── The committed source, pointed at the local site and the throwaway key ──────────────────
git -C "$repo" archive HEAD | tar -x -C "$work/src"
python3 -I - "$work/src" "http://127.0.0.1:$site_port" "$public" <<'PY'
import pathlib, re, sys
src, site, key = pathlib.Path(sys.argv[1]), sys.argv[2], sys.argv[3]
def edit(rel, old, new):
    p = src / rel; s = p.read_text(encoding="utf-8")
    if s.count(old) != 1: sys.exit(f"{rel}: expected one '{old}', found {s.count(old)}. Update tools/update-e2e/run.sh.")
    p.write_text(s.replace(old, new), encoding="utf-8")
u = "AccessibleTrader.Core/Services/Updates/"
edit(u + "UpdateChecker.cs", '"https://accessibletrader.com/latest.json"', f'"{site}/latest.json"')
edit(u + "UpdateChecker.cs", '"https://github.com/churst90/accessible-trade-terminal/releases/download/"', f'"{site}/releases/download/"')
edit(u + "UpdateChecker.cs", "if (uri.Scheme != Uri.UriSchemeHttps)", "if (uri.Scheme != Uri.UriSchemeHttps && !uri.IsLoopback)")
s = (src / (u + "UpdateSignature.cs")).read_text(encoding="utf-8")
m = re.search(r'ReleaseKey2026 =\s*"([^"]+)"', s)
if not m: sys.exit("UpdateSignature.cs: ReleaseKey2026 not found. Update tools/update-e2e/run.sh.")
edit(u + "UpdateSignature.cs", m.group(1), key)
print("patched the copy: site, download base, key")
PY

# ── Two downloads ────────────────────────────────────────────────────────────────────────────
for v in "$old" "$new"; do
    echo "Publishing $v ..."
    dotnet publish "$work/src/AccessibleTrader.WebHost/AccessibleTrader.WebHost.csproj" \
        --configuration Release --runtime "$rid" --self-contained true \
        -p:Version="$v" -p:ServerPublish=true -p:PublishSingleFile=false -p:PublishTrimmed=false \
        -p:UseRazorSourceGenerator=false -v q -nologo --output "$work/publish-$v" > "$work/publish-$v.log" 2>&1 \
        || { tail -30 "$work/publish-$v.log" >&2; exit 1; }
    "$work/src/packaging/webhost/package.sh" --publish-dir "$work/publish-$v" --version "$v" --rid "$rid" \
        --out-dir "$work/dist/$v" --skip-trial > "$work/package-$v.log" 2>&1 \
        || { tail -30 "$work/package-$v.log" >&2; exit 1; }
    rm -rf "${work:?}/publish-$v"
done
fi

# ── The website and the release ─────────────────────────────────────────────────────────────
rel="$work/site/releases/download/v$new"
mkdir -p "$rel"
cp "$zip_new" "$rel/"
python3 -I "$work/src/scripts/write_update_manifest.py" "$rel" "$new" "$work/src/Directory.Build.props"
openssl dgst -sha256 -sign "$work/key/test.pem" -out "$rel/update-manifest.json.sig" "$rel/update-manifest.json"
printf '{ "version": "%s", "tag": "v%s", "notes": "https://github.com/churst90/accessible-trade-terminal/releases/tag/v%s" }\n' \
    "$new" "$new" "$new" > "$work/site/latest.json"

# ── The test's own speech-dispatcher: one voice, which writes instead of speaking ─────────────
sd="$work/home/.config/speech-dispatcher"
mkdir -p "$sd/modules"
: > "$work/spoken.txt"
cat > "$sd/speechd.conf" <<CONF
CommunicationMethod "unix_socket"
SocketPath "default"
DefaultModule e2e
AddModule "e2e" "sd_generic" "e2e.conf"
DefaultLanguage "en"
CONF
# A second per sentence, as a real voice takes: an interrupt that comes while a sentence is being
# said stops it before it is written, as it would cut it off on a desktop.
cat > "$sd/modules/e2e.conf" <<CONF
GenericExecuteSynth "sleep 1; echo \\'\$DATA\\' >> $work/spoken.txt"
AddVoice "en" "MALE1" "e2e"
CONF

pids=()
cleanup() {
    # Everything running with the test's runtime folder is the test's own: the starter, the server
    # it restarted and the speech daemon the server started. They go first, so the pipe from the
    # server to its log ends and the wait below returns.
    for p in /proc/[0-9]*; do
        { tr '\0' '\n' < "$p/environ"; } 2>/dev/null | grep -qx "XDG_RUNTIME_DIR=$work/run" && kill -9 "${p#/proc/}" 2>/dev/null || true
    done
    for p in "${pids[@]}"; do kill "$p" 2>/dev/null || true; done
    wait 2>/dev/null || true
}
trap cleanup EXIT

python3 -I -m http.server --bind 127.0.0.1 --directory "$work/site" "$site_port" > "$work/site.log" 2>&1 &
pids+=($!)

# ── Install the old one and start it ─────────────────────────────────────────────────────────
unzip -q "$zip_old" -d "$work/install"
folder="$work/install/AccessibleTrader-WebHost-$old"
[ -x "$folder/accessible-trader" ] || { echo "No starter in $folder." >&2; exit 1; }
(
    cd "$work/home"
    exec env -i PATH="$PATH" HOME="$work/home" XDG_RUNTIME_DIR="$work/run" \
        DBUS_SESSION_BUS_ADDRESS='disabled:' PULSE_SERVER='unix:/nonexistent' PIPEWIRE_REMOTE='/nonexistent' \
        NO_AT_BRIDGE=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 \
        Kestrel__Endpoints__Http__Url="http://127.0.0.1:$app_port" \
        "$folder/accessible-trader" --no-launch
) 2>&1 | gawk '{ print strftime("%T"), $0; fflush() }' > "$work/server.log" &
pids+=($!)

served() { curl -s -o /dev/null -D - "http://127.0.0.1:$app_port/healthz" 2>/dev/null | tr -d '\r' | sed -n 's/^[Xx]-[Tt]erminal-[Vv]ersion: //p'; }
for _ in $(seq 1 120); do [ -n "$(served)" ] && break; sleep 1; done
[ "$(served)" = "$old" ] || { echo "The old server did not come up as $old." >&2; tail -40 "$work/server.log" >&2; exit 1; }
echo "Running $old on port $app_port."

# ── Press the buttons ───────────────────────────────────────────────────────────────────────
env -i PATH="$PATH" HOME="$work/browser" XDG_RUNTIME_DIR="$work/run" NO_AT_BRIDGE=1 \
    DBUS_SESSION_BUS_ADDRESS='disabled:' PULSE_SERVER='unix:/nonexistent' \
    node "$repo/tools/update-e2e/drive.mjs" "$chrome" "http://127.0.0.1:$app_port/" "$work/browser" "$old" "$new" "$work/spoken.txt" \
    | tee "$work/drive.log"

# ── What is on disk now ─────────────────────────────────────────────────────────────────────
echo "Server speech: $(grep -o 'Speech: [^(;]*' "$work/server.log" | sort -u | tr '\n' ' ')"
[ "$(served)" = "$new" ] || { echo "FAIL: the server answering is '$(served)', not $new." >&2; exit 1; }
[ ! -e "$folder/app.new" ] || { echo "FAIL: app.new is still there." >&2; exit 1; }
echo "Left beside app/: $(cd "$folder" && ls -d app.* 2>/dev/null | tr '\n' ' ')"
echo "PASS: $old updated itself to $new; the tab reloaded and said so."
