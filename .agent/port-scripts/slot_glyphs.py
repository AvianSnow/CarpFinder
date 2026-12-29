"""Cuts the pictures out of stock's item slots (Textures/Interface/Default/Slots), leaving their dark boxes behind, so a
UI theme with slots of its own can show them (CFSlotSkin). Nothing is drawn: a pixel is kept as it is or left out.

    python .agent/port-scripts/slot_glyphs.py
"""
import json
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parents[2] / "Resources/Textures"
SOURCE = ROOT / "Interface/Default/Slots"
OUT = ROOT / "_CF/Interface/SlotGlyphs"
LEFT_OUT = {"toggle", "wallet", "web"}  # their boxes are the picture

OUT.mkdir(parents=True, exist_ok=True)
names = []
for path in sorted(SOURCE.glob("*.png")):
    if path.stem in LEFT_OUT:
        continue
    image = Image.open(path).convert("RGBA")
    pixels = image.load()
    for x in range(image.width):
        for y in range(image.height):
            r, g, b, a = pixels[x, y]
            edge = 6 if path.stem == "hand_m" else 3  # its box has blue corners
            inside = edge <= x < image.width - edge and edge <= y < image.height - edge
            # The pictures are blue, their boxes grey.
            if not inside or b - r < 16:
                pixels[x, y] = (0, 0, 0, 0)
    image.save(OUT / path.name)
    names.append(path.name)

# Whose they are is in stock's own meta.json.
meta = json.loads((SOURCE.parent / "meta.json").read_text(encoding="utf-8"))
(OUT / "attributions.yml").write_text(
    "- files: [" + ", ".join(f'"{n}"' for n in names) + "]\n"
    f'  license: "{meta["license"]}"\n'
    f'  copyright: "{meta["copyright"]}. Cut out of their boxes by .agent/port-scripts/slot_glyphs.py"\n'
    '  source: "https://github.com/goonstation/goonstation"\n', encoding="utf-8")
print(len(names))
