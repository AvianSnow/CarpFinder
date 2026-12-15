#!/usr/bin/env python3
"""Writes the guidebook's non-commercial art page from the licences beside every sprite and sound.

Run from the repo root after adding or removing art under a CC-BY-NC licence:

    python3 .agent/port-scripts/nc_assets.py

It reads every meta.json and attributions.yml under Resources/Textures and Resources/Audio, and rewrites
Resources/ServerInfo/Guidebook/_CF/NonCommercialArt.xml and licenses/NonCommercial.md. CFGuidebookTest.TheNonCommercialPageListsEveryNonCommercialAsset
fails when the page is out of date.
"""

import json
import os
import re
import sys

import yaml

ROOT = "Resources"
PAGE = os.path.join(ROOT, "ServerInfo", "Guidebook", "_CF", "NonCommercialArt.xml")
MARKDOWN = os.path.join("licenses", "NonCommercial.md")

LICENCES = {
    "CC-BY-NC-SA-3.0": "https://creativecommons.org/licenses/by-nc-sa/3.0/",
    "CC-BY-NC-SA-4.0": "https://creativecommons.org/licenses/by-nc-sa/4.0/",
    "CC-BY-NC-4.0": "https://creativecommons.org/licenses/by-nc/4.0/",
    "CC-BY-NC-3.0": "https://creativecommons.org/licenses/by-nc/3.0/",
}

INTRO = """<Document>
# Non-commercial art
Carps & Crypts is a free game. Nobody pays to play it, and it is not sold.

Some of its sprites and sounds come from other games under licences that allow only non-commercial use. They may be shared and changed, with credit to their authors, but never sold or used to make money. Anyone who wants to use this project commercially must remove or replace them first.

The licences are:
"""


def clean(text):
    """Keeps a credit from being read as page markup."""
    text = " ".join(str(text).split())
    for old, new in (("[", "("), ("]", ")"), ("<", "("), (">", ")"), ("&", "and")):
        text = text.replace(old, new)
    return text


def rel(path):
    return os.path.relpath(path, ROOT).replace(os.sep, "/")


def gather():
    found = {}  # licence -> list of (path, credit)
    for top in ("Textures", "Audio"):
        for directory, _, files in os.walk(os.path.join(ROOT, top)):
            if "meta.json" in files:
                path = os.path.join(directory, "meta.json")
                with open(path, encoding="utf-8-sig") as handle:
                    try:
                        meta = json.load(handle)
                    except json.JSONDecodeError:
                        meta = {}
                licence = str(meta.get("license", ""))
                if licence.startswith("CC-BY-NC"):
                    found.setdefault(licence, []).append((rel(directory), clean(meta.get("copyright", ""))))
            if "attributions.yml" in files:
                path = os.path.join(directory, "attributions.yml")
                with open(path, encoding="utf-8-sig") as handle:
                    entries = yaml.safe_load(handle) or []
                for entry in entries if isinstance(entries, list) else []:
                    licence = str(entry.get("license", ""))
                    if not licence.startswith("CC-BY-NC"):
                        continue
                    for name in entry.get("files", []) or []:
                        found.setdefault(licence, []).append(
                            (f"{rel(directory)}/{name}", clean(entry.get("copyright", ""))))
    return found


def main():
    if not os.path.isdir(ROOT):
        sys.exit("Run this from the repo root.")

    found = gather()
    unknown = sorted(set(found) - set(LICENCES))
    if unknown:
        sys.exit(f"Add a link for {', '.join(unknown)} to LICENCES.")

    lines = [INTRO]
    for licence in sorted(found):
        lines.append(f"- {licence}: {LICENCES[licence]}\n")
    lines.append("\nEach file below keeps its licence and author in the meta.json or attributions.yml beside it.\n")

    for licence in sorted(found):
        lines.append(f"\n## {licence}\n")
        for path, credit in sorted(found[licence]):
            lines.append(f"- {path}" + (f": {credit}" if credit else "") + "\n")

    lines.append("</Document>\n")
    with open(PAGE, "w", encoding="utf-8") as handle:
        handle.write("".join(lines))

    md = ["# Non-commercial assets\n\n",
          "Carps & Crypts is a free, non-commercial game. The files below are under licences that allow only "
          "non-commercial use. They may be shared and changed with credit to their authors, but never sold or used "
          "to make money. Anyone who wants to use this project commercially must remove or replace them first. "
          "This file is written by `.agent/port-scripts/nc_assets.py`.\n"]
    for licence in sorted(found):
        md.append(f"\n## [{licence}]({LICENCES[licence]})\n\n")
        for path, credit in sorted(found[licence]):
            md.append(f"- `Resources/{path}`" + (f": {credit}" if credit else "") + "\n")
    with open(MARKDOWN, "w", encoding="utf-8") as handle:
        handle.write("".join(md))

    print(f"{sum(len(v) for v in found.values())} files under {len(found)} licences written to {PAGE} and {MARKDOWN}")


if __name__ == "__main__":
    main()
