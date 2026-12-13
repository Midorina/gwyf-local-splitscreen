#!/usr/bin/env python3
"""Build dist/ zips from build/LocalSplitScreen.dll and the launchers.

dist/LocalSplitScreen-<ver>-thunderstore.zip  -> upload to Thunderstore
dist/LocalSplitScreen-<ver>.zip               -> manual install: extract into BepInEx/plugins/
"""
import json, os, zipfile

root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
manifest = json.load(open(os.path.join(root, "thunderstore/manifest.json")))
ver = manifest["version_number"]
dist = os.path.join(root, "dist")
os.makedirs(dist, exist_ok=True)

payload = [
    ("build/LocalSplitScreen.dll", "LocalSplitScreen.dll"),
    ("launchers/Start-SplitScreen.bat", "Start-SplitScreen.bat"),
    ("launchers/SplitScreen.ps1", "SplitScreen.ps1"),
    ("launchers/start-splitscreen.sh", "start-splitscreen.sh"),
    ("launchers/kwin-tiler.js", "kwin-tiler.js"),
]
for src, _ in payload:
    if not os.path.isfile(os.path.join(root, src)):
        raise SystemExit(f"missing {src} (build first)")

def add(z, src, arc, executable=False):
    info = zipfile.ZipInfo.from_file(os.path.join(root, src), arc)
    info.compress_type = zipfile.ZIP_DEFLATED
    if executable:
        info.external_attr = 0o100755 << 16
    with open(os.path.join(root, src), "rb") as f:
        z.writestr(info, f.read())

ts = os.path.join(dist, f"LocalSplitScreen-{ver}-thunderstore.zip")
with zipfile.ZipFile(ts, "w") as z:
    add(z, "thunderstore/manifest.json", "manifest.json")
    add(z, "thunderstore/icon.png", "icon.png")
    add(z, "README.md", "README.md")
    add(z, "CHANGELOG.md", "CHANGELOG.md")
    for src, arc in payload:
        add(z, src, arc, executable=arc.endswith(".sh"))

manual = os.path.join(dist, f"LocalSplitScreen-{ver}.zip")
with zipfile.ZipFile(manual, "w") as z:
    for src, arc in payload + [("README.md", "README.md"), ("LICENSE", "LICENSE")]:
        add(z, src, "LocalSplitScreen/" + arc, executable=arc.endswith(".sh"))

for p in (ts, manual):
    print(p)
    for n in zipfile.ZipFile(p).namelist():
        print("   ", n)
