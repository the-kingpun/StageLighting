"""Packs a Release build into a Thunderstore / mod manager zip.

Usage: python3 tools/package.py <output folder>
"""
import json, os, sys, zipfile

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
manifest = json.load(open(os.path.join(ROOT, "package", "manifest.json")))
# Mod managers read the author from the manifest or from an Author-Name-Version file name.
name = "{author}-{name}-{version_number}.zip".format(**manifest)
out = os.path.join(sys.argv[1], name)
with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
    for source, target in [("package/manifest.json", "manifest.json"), ("package/icon.png", "icon.png"), ("README.md", "README.md"), ("CHANGELOG.md", "CHANGELOG.md"),
                           ("src/StageLighting/bin/Release/net48/StageLighting.dll", "plugins/StageLighting.dll")]:
        z.write(os.path.join(ROOT, source), target)
print(out)
