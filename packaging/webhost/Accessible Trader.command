#!/bin/sh
# Starts the Accessible Trader server from the app folder beside this file; your browser then
# opens on it. Double-clicking a .command file in Finder runs it in a Terminal window, and that
# window is the running server. Staged at the top of the macOS WebHost downloads by
# packaging/webhost/package.sh. The server reads wwwroot and appsettings.json from its working
# directory, so it has to run from inside app/.
here=$(cd "$(dirname "$0")" && pwd)
starter=$(basename "$0")
self="$here/$starter"

# Updates (docs/UPDATER_DESIGN.md section 5). The server downloads a new version into app.new
# beside app, marks it complete with app.new/.complete, and exits with code 75. This script then
# swaps the folders, puts the copy of itself that came with the update in place of this one, and
# starts the new version with --no-launch: the browser tab that was open reloads itself. An
# update left waiting (the server stopped some other way) goes in at the next start. app.new
# without .complete is a download that did not finish, and is removed.
#
# The server runs as a child, not exec'd, so its exit code can be read. A shell does not pass
# signals on to a child, so INT, TERM and HUP are passed on here as TERM (a background child of
# a script starts with INT ignored), and the script ends with the server's own exit code.
finish_update() {
    [ -d "$here/app.new" ] || return 0
    if [ ! -f "$here/app.new/.complete" ]; then rm -rf "$here/app.new"; return 0; fi
    rm -rf "$here/app.old"
    mv "$here/app" "$here/app.old" || return 0
    if ! mv "$here/app.new" "$here/app"; then mv "$here/app.old" "$here/app"; return 0; fi
    rm -f "$here/app/.complete"
    rm -rf "$here/app.old"
    echo "Accessible Trader: the update is installed."
    # Renaming over a running script is safe: this shell keeps reading the file it opened.
    if [ -f "$here/app/$starter" ] && ! cmp -s "$here/app/$starter" "$self"; then
        cp "$here/app/$starter" "$self.new" && chmod 755 "$self.new" && mv -f "$self.new" "$self" \
            && exec "$self" "$@"
        rm -f "$self.new"
    fi
}

export ATT_STARTER=restart-on-75
child=''
stopping=0
trap 'stopping=1; [ -n "$child" ] && kill -TERM "$child" 2>/dev/null' INT TERM HUP
relaunched=0
while :; do
    finish_update "$@"
    if [ ! -x "$here/app/AccessibleTrader.WebHost" ]; then
        echo "Accessible Trader could not start: $here/app/AccessibleTrader.WebHost is missing." >&2
        echo "Unzip the whole download, keeping the app folder beside this file, or download it again." >&2
        exit 1
    fi
    cd "$here/app" || exit 1
    ./AccessibleTrader.WebHost "$@" &
    child=$!
    wait "$child"; code=$?
    while kill -0 "$child" 2>/dev/null; do wait "$child"; code=$?; done
    child=''
    if [ "$code" -ne 75 ] || [ "$stopping" -eq 1 ]; then exit "$code"; fi
    if [ "$relaunched" -eq 0 ]; then set -- "$@" --no-launch; relaunched=1; fi
done
