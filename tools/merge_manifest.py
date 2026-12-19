#!/usr/bin/env python3
r"""Merge Packages/manifest.additions.json into a Unity project's Packages/manifest.json (stdlib only).

Usage (Windows):  py tools\merge_manifest.py "C:\Unity\LightOrbs\Packages\manifest.json"
Makes a .bak copy first. Adds the Meta scoped registry and Meta/XR dependencies without touching others.
"""
import json, os, shutil, sys

HERE = os.path.dirname(os.path.abspath(__file__))
ADD = os.path.join(HERE, "..", "Packages", "manifest.additions.json")


def merge(target_path, additions_path=ADD):
    with open(target_path, encoding="utf-8") as f:
        target = json.load(f)
    with open(additions_path, encoding="utf-8") as f:
        add = json.load(f)
    regs = target.setdefault("scopedRegistries", [])
    for reg in add.get("scopedRegistries", []):
        existing = next((r for r in regs if r.get("url", "").rstrip("/") == reg["url"].rstrip("/")), None)
        if existing is None:
            regs.append(reg)
        else:
            existing["scopes"] = sorted(set(existing.get("scopes", [])) | set(reg["scopes"]))
    target.setdefault("dependencies", {}).update(add.get("dependencies", {}))
    return target


if __name__ == "__main__":
    if len(sys.argv) != 2:
        print(__doc__)
        sys.exit(2)
    path = sys.argv[1]
    merged = merge(path)
    shutil.copyfile(path, path + ".bak")
    with open(path, "w", encoding="utf-8") as f:
        json.dump(merged, f, indent=2)
        f.write("\n")
    print("Merged. Backup at", path + ".bak")
