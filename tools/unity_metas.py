#!/usr/bin/env python3
"""Create missing Unity .meta files under unity/Assets with stable GUIDs (derived from the asset path), so assets
added outside the editor keep the same GUID on every machine. Unity fills in importer settings on first import."""
import os
import uuid

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
ASSETS = os.path.join(ROOT, "unity", "Assets")
NS = uuid.UUID("6f1c2b8e-4d0a-4c55-9a52-5a1d3c7e9b10")


def guid(rel):
    return uuid.uuid5(NS, rel.replace(os.sep, "/")).hex


def main():
    made = 0
    for dirpath, dirnames, filenames in os.walk(ASSETS):
        dirnames[:] = [d for d in dirnames if not d.startswith(".")]
        for name in dirnames + filenames:
            if name.endswith(".meta") or name.startswith("."):
                continue
            full = os.path.join(dirpath, name)
            meta = full + ".meta"
            if os.path.exists(meta):
                continue
            rel = os.path.relpath(full, ROOT)
            body = f"fileFormatVersion: 2\nguid: {guid(rel)}\n"
            if os.path.isdir(full):
                body += "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n"
            with open(meta, "w") as f:
                f.write(body)
            made += 1
    print(f"{made} meta files created")


if __name__ == "__main__":
    main()
