#!/usr/bin/env python3
"""Writes update-manifest.json for a release folder (docs/UPDATER_DESIGN.md section 2).

The in-app updater installs a file only when this manifest's signature verifies, the manifest
names the release's version, and the file's SHA-256 is the one listed here. The release job
signs the output with openssl after this runs.

    write_update_manifest.py <release dir> <version> <Directory.Build.props>
"""
import hashlib
import json
import pathlib
import re
import sys


def shipped_runtime(props: pathlib.Path) -> str:
    m = re.search(r"<ShippedRuntimeVersion>([0-9.]+)</ShippedRuntimeVersion>", props.read_text(encoding="utf-8"))
    if not m:
        sys.exit("ShippedRuntimeVersion not found in " + str(props))
    return m.group(1)


def main() -> None:
    if len(sys.argv) != 4:
        sys.exit(__doc__)
    folder, version, props = pathlib.Path(sys.argv[1]), sys.argv[2], pathlib.Path(sys.argv[3])
    if not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+", version):
        sys.exit("not a release version: " + version)
    files = sorted(p for p in folder.iterdir() if p.is_file() and (p.suffix in (".zip", ".exe")))
    if not files:
        sys.exit("no .zip or .exe in " + str(folder))
    assets = {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in files}
    manifest = {"version": version, "dotnetRuntime": shipped_runtime(props), "assets": assets}
    (folder / "update-manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(f"update-manifest.json: {version}, {len(assets)} files")


if __name__ == "__main__":
    main()
