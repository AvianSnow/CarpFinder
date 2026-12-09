"""Builds displacement maps that fit clothing drawn for one body onto the other bodies we have.

Run from the repo root:
    python3 .agent/port-scripts/displacements.py                    # CP14 clothes onto every body in BODIES
    python3 .agent/port-scripts/displacements.py --clothes vanilla  # stock SS14 clothes instead
    python3 .agent/port-scripts/displacements.py --preview DIR       # also write a picture of each body dressed
    python3 .agent/port-scripts/displacements.py --only Rodentia     # one body

What a displacement map is (Content.Client/DisplacementMap, Textures/Shaders/displacement.swsl): a sheet laid over a
clothing layer. For each pixel, red - 128 is how many pixels right and green - 128 how many pixels down to take the
clothing from, and alpha masks it. It pulls every pixel from somewhere, so it never leaves holes.

Clothing is drawn for one body: CP14's clothes for the Crystall Edge human, stock clothes for the stock human. The maps
the forks ship (Starlight, Impstation, DeltaV) fit stock clothes, so they put CP14 shoes, shirts and hats in the wrong
place. This script works out a map from the body parts alone: each pixel of the target body belongs to a part (the
topmost one there, or the nearest when it is outside the body), and that part's box on the target is laid onto the same
part's box on the reference body.

Output, per body, under Resources/Textures/_CF/Mobs/Displacement/<Body>/:
    displacement_<clothes>.rsi    32 pixel clothing, one state per group of parts (see GROUPS)
    displacement48_<clothes>.rsi  48 pixel clothing (most CP14 hats), the same states
    displacement_eyes.rsi         state eyes: moves the stock eyes and eyelids onto this body's eyes
The YAML (Prototypes/_CF/Character/Ancestry/displacements.yml) says which group each slot uses.
"""
import argparse
import json
import os
import sys

import struct
import zlib

TEXTURES = "Resources/Textures"
OUT = "_CF/Mobs/Displacement"

# The body each family of clothes is drawn for.
FAMILIES = {
    "cp14": "_CE/Mobs/Species/Human/parts.rsi",
    "vanilla": "Mobs/Species/Human/parts.rsi",
}

# The stock eyes are drawn for the stock human head.
EYES = ("Mobs/Customization/eyes.rsi", "eyes")
EYES_HEAD = "Mobs/Species/Human/parts.rsi"

# Parts in draw order, bottom first, as BaseSpeciesLayers draws them. Left and right are taken together: in a side
# view the forks do not agree which leg or arm is which, or how far one is mid-stride.
PARTS = {
    "torso": ["torso"],
    "head": ["head"],
    "arms": ["r_arm", "l_arm"],
    "legs": ["r_leg", "l_leg"],
    "feet": ["l_foot", "r_foot"],
    "hands": ["l_hand", "r_hand"],
}

# A group is the parts a kind of clothing follows. Body clothing leaves the head out: the reference head overlaps the
# shirt's shoulders, and a wide head (a goblin's ears) would pull them up beside it.
GROUPS = {
    "body": ["torso", "arms", "legs", "feet", "hands"],
    "feet": ["feet", "legs"],
    "hands": ["hands", "arms"],
    "head": ["head"],
    "torso": ["torso"],
    "upper": ["torso", "head"],
}

# A body drawn as one sprite is cut into head, torso, legs and feet. What each stands for on the reference body.
BAND_REF = {
    "head": ["head"],
    "torso": ["torso", "arms", "hands"],
    "legs": ["legs"],
    "feet": ["feet"],
}

# Every body that needs its own maps.
#   parts      its parts RSI
#   inventory  the abstract entity in displacements.yml that carries its maps; a CF appearance lists it first
#   species    Inventory.speciesId, for clothing with a state of its own for that species
#   hands      the in-hand map the fork made for it (in-hand sprites are not clothing, so the fork's map still fits)
#   female     the body's parent has femaleDisplacements, which a female body would use in place of ours
#   ignore     parts that are not the shape their name says (a harpy's hands are wing tips), so clothing follows the rest
#   bend       a displacement map (rsi, state) the body's organs are drawn through, as stock's dwarf bends the human
#   bands      for a body drawn as one sprite, a box (x0, y0, x1, y1, inclusive) per band per direction (south, north,
#              east, west); what is outside every box is ignored
STARLIGHT = "_Starlight/Mobs/Species"
BODIES = {
    # Also the diona's: its vines widen every box, and its build is the human one.
    "Human": {"parts": "Mobs/Species/Human/parts.rsi", "inventory": "CFInventoryHumanCP14", "female": True},
    "Dwarf": {"parts": "Mobs/Species/Human/parts.rsi", "inventory": "CFInventoryDwarfCP14",
              "bend": ("Mobs/Species/Human/displacement.rsi", "dwarfism"), "eyes": False},  # OrganDwarfEyes bends its own
    "Moth": {"parts": "Mobs/Species/Moth/parts.rsi", "inventory": "CFInventoryMothCP14", "species": "moth",
             "female": True, "eyes": False},  # the moth has its own eyes organ
    "Rodentia": {"parts": f"{STARLIGHT}/Rodentia/parts.rsi", "inventory": "CFInventoryRodentia",
                 "hands": (f"{STARLIGHT}/Rodentia/displacement.rsi", "inHand", "inHand")},
    "GoblinGreen": {"parts": "_Impstation/Mobs/Species/Goblin/parts.rsi", "inventory": "CFInventoryGoblin"},
    "Harpy": {"parts": "_DV/Mobs/Species/Harpy/parts.rsi", "inventory": "CFInventoryHarpy", "ignore": ["hands"]},
    "Felionoid": {"parts": f"{STARLIGHT}/Felionoid/parts.rsi", "inventory": "CFInventoryFelionoid"},
    "Avali": {"parts": f"{STARLIGHT}/Avali/parts.rsi", "inventory": "CFInventoryAvali",
              "hands": (f"{STARLIGHT}/Avali/displacement.rsi", "hand", "hand")},
    "Resomi": {"parts": f"{STARLIGHT}/Resomi/parts.rsi", "inventory": "CFInventoryResomi",
               "hands": (f"{STARLIGHT}/Resomi/displacement.rsi", "inHand", "inHand")},
    "ElfPointed": {"parts": f"{STARLIGHT}/Elf/parts.rsi", "inventory": "CFInventoryElfPointed"},
    "Shadekin": {"parts": f"{STARLIGHT}/Shadekin/parts.rsi", "inventory": "CFInventoryShadekin"},
    "Feroxi": {"parts": "_DV/Mobs/Species/Feroxi/parts.rsi", "inventory": "CFInventoryFeroxi"},
    "Tajaran": {"parts": "_Goobstation/Mobs/Species/Tajaran/parts.rsi", "inventory": "CFInventoryTajaran"},
    "IPC": {"parts": "_EinsteinEngines/Mobs/Species/IPC/parts.rsi", "inventory": "CFInventoryIPC"},
    "Vox": {"parts": "Mobs/Species/Vox/parts.rsi", "inventory": "CFInventoryVox", "species": "vox",
            "hands": ("Mobs/Species/Vox/displacement.rsi", "hand_l", "hand_r")},
    "Vulpkanin": {"parts": "Mobs/Species/Vulpkanin/parts.rsi", "inventory": "CFInventoryVulp", "species": "vulpkanin"},
    "Reptilian": {"parts": "Mobs/Species/Reptilian/parts.rsi", "inventory": "CFInventoryReptilian",
                  "species": "reptilian"},
    "KoboldAnimal": {
        "parts": "Mobs/Animals/Ancestors/kobold.rsi",
        "inventory": "CFInventoryKoboldAnimal",
        "sprite": "kobold",
        "bands": [
            {"head": (8, 3, 23, 9), "torso": (8, 10, 23, 18), "legs": (11, 19, 20, 21), "feet": (11, 22, 20, 23)},
            {"head": (8, 3, 23, 9), "torso": (8, 10, 23, 18), "legs": (10, 19, 20, 21), "feet": (10, 22, 20, 23)},
            {"head": (8, 3, 23, 9), "torso": (8, 10, 23, 18), "legs": (11, 19, 18, 21), "feet": (13, 22, 19, 23)},
            {"head": (8, 3, 23, 9), "torso": (8, 10, 23, 18), "legs": (13, 19, 20, 21), "feet": (12, 22, 18, 23)},
        ],
    },
}

# The group of parts each inventory slot's clothing follows.
SLOTS = {
    "jumpsuit": "body",
    "outerClothing": "body",
    "gloves": "hands",
    "shoes": "feet",
    "head": "head",
    "eyes": "head",
    "ears": "head",
    "mask": "head",
    "neck": "upper",
    "back": "upper",
    "belt": "torso",
    "suitstorage": "torso",
    "id": "torso",
}

YAML = "Resources/Prototypes/_CF/Character/Ancestry/displacements.yml"

DIRECTIONS = 4


# ---------------------------------------------------------------- PNG

def read_png(path):
    d = open(path, "rb").read()
    assert d[:8] == b"\x89PNG\r\n\x1a\n", path
    i = 8
    idat = b""
    pal = None
    trns = None
    while i < len(d):
        n, = struct.unpack(">I", d[i:i + 4])
        kind = d[i + 4:i + 8]
        c = d[i + 8:i + 8 + n]
        i += 12 + n
        if kind == b"IHDR":
            w, h, depth, ctype, _, _, interlace = struct.unpack(">IIBBBBB", c)
        elif kind == b"PLTE":
            pal = [tuple(c[j:j + 3]) for j in range(0, len(c), 3)]
        elif kind == b"tRNS":
            trns = c
        elif kind == b"IDAT":
            idat += c
    assert interlace == 0, f"{path}: interlaced PNGs are not read"
    assert depth == 8 or (depth < 8 and ctype in (0, 3)), f"{path}: {depth} bit colour is not read"
    raw = zlib.decompress(idat)
    bpp = {6: 4, 2: 3, 3: 1, 4: 2, 0: 1}[ctype]
    stride = w * bpp if depth == 8 else (w * depth + 7) // 8
    rows = []
    prev = bytearray(stride)
    p = 0
    for _ in range(h):
        f = raw[p]
        p += 1
        line = bytearray(raw[p:p + stride])
        p += stride
        for x in range(stride):
            a = line[x - bpp] if x >= bpp else 0
            b = prev[x]
            c = prev[x - bpp] if x >= bpp else 0
            if f == 1:
                line[x] = (line[x] + a) & 255
            elif f == 2:
                line[x] = (line[x] + b) & 255
            elif f == 3:
                line[x] = (line[x] + (a + b) // 2) & 255
            elif f == 4:
                pp = a + b - c
                pa, pb, pc = abs(pp - a), abs(pp - b), abs(pp - c)
                line[x] = (line[x] + (a if pa <= pb and pa <= pc else (b if pb <= pc else c))) & 255
        if depth < 8:   # palette or grey packed several to a byte: spread them out
            per = 8 // depth
            mask = (1 << depth) - 1
            unpacked = bytearray((line[x // per] >> (8 - depth * (x % per + 1))) & mask for x in range(w))
            if ctype == 0:
                unpacked = bytearray(v * 255 // mask for v in unpacked)
            source = unpacked
            step = 1
        else:
            source = line
            step = bpp
        row = []
        for x in range(w):
            q = source[x * step:(x + 1) * step]
            if ctype == 6:
                row.append(tuple(q))
            elif ctype == 2:   # a tRNS chunk here names the one colour that is transparent
                key = trns is not None and len(trns) == 6 and tuple(q) == struct.unpack(">HHH", trns)
                row.append(tuple(q) + (0 if key else 255,))
            elif ctype == 3:
                k = q[0]
                row.append(pal[k] + ((trns[k] if trns and k < len(trns) else 255),))
            elif ctype == 4:
                row.append((q[0],) * 3 + (q[1],))
            else:
                key = trns is not None and len(trns) == 2 and q[0] == struct.unpack(">H", trns)[0]
                row.append((q[0],) * 3 + (0 if key else 255,))
        rows.append(row)
        prev = line
    return rows


def write_png(path, rows):
    h = len(rows)
    w = len(rows[0])
    raw = bytearray()
    for row in rows:
        raw.append(0)
        for px in row:
            raw.extend(bytes(px))

    def chunk(kind, c):
        return struct.pack(">I", len(c)) + kind + c + struct.pack(">I", zlib.crc32(kind + c) & 0xffffffff)

    os.makedirs(os.path.dirname(path) or ".", exist_ok=True)
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n"
                + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(bytes(raw), 9))
                + chunk(b"IEND", b""))


# ---------------------------------------------------------------- RSI

def meta(rsi):
    with open(os.path.join(TEXTURES, rsi, "meta.json"), encoding="utf-8-sig") as f:
        return json.load(f)


def frames(rsi, state):
    """The four direction frames of a state, as rows of RGBA tuples. A one-direction state repeats its frame."""
    m = meta(rsi)
    sx, sy = m["size"]["x"], m["size"]["y"]
    dirs = next((s.get("directions", 1) for s in m["states"] if s["name"] == state), None)
    if dirs is None:
        return None
    px = read_png(os.path.join(TEXTURES, rsi, state + ".png"))
    cols = len(px[0]) // sx
    out = []
    for d in range(DIRECTIONS):
        i = d if dirs >= DIRECTIONS else 0
        fx, fy = (i % cols) * sx, (i // cols) * sy
        out.append([[px[fy + y][fx + x] for x in range(sx)] for y in range(sy)])
    return out


def sheet(frame_list, size):
    """Lays frames out as an RSI does: a square-ish grid, left to right, top to bottom."""
    cols = 1
    while cols * cols < len(frame_list):
        cols += 1
    rows_n = (len(frame_list) + cols - 1) // cols
    out = [[(0, 0, 0, 0)] * (cols * size) for _ in range(rows_n * size)]
    for i, fr in enumerate(frame_list):
        fx, fy = (i % cols) * size, (i // cols) * size
        for y in range(size):
            for x in range(size):
                out[fy + y][fx + x] = fr[y][x]
    return out


def write_rsi(rsi, size, states, source, extra=""):
    """states: name -> list of 4 frames."""
    path = os.path.join(TEXTURES, rsi)
    os.makedirs(path, exist_ok=True)
    for old in os.listdir(path):
        if old.endswith(".png"):
            os.remove(os.path.join(path, old))
    src = meta(source)
    for name, frs in states.items():
        rows = sheet(frs, size)
        check_frame(rows, size, f"{rsi} {name}")
        write_png(os.path.join(path, name + ".png"), rows)
    data = {
        "version": 1,
        "license": src.get("license", "CC-BY-SA-3.0"),
        "copyright": f"Displacement map made by CarpFinder's .agent/port-scripts/displacements.py from {source}{extra}. "
                     f"That body: {src.get('copyright', '')}",
        "size": {"x": size, "y": size},
        # A map holds numbers, not colours: loaded as sRGB, 128 reads as about 55 and every pixel jumps ~70 pixels
        # across the atlas, drawing other sprites (a furnace, a hammer) over the body.
        "load": {"srgb": False},
        "states": [{"name": n, "directions": DIRECTIONS} for n in states],
    }
    with open(os.path.join(path, "meta.json"), "w", encoding="utf-8") as f:
        json.dump(data, f, indent=2)
        f.write("\n")


# ---------------------------------------------------------------- Bodies

def part_frames(rsi, part):
    """A part's frames, trying the sexed and split names bodies use."""
    names = {
        "torso": [["torso_m"], ["torso"], ["chest_m", "groin_m"], ["chest_m"]],
        "head": [["head_m"], ["head"]],
    }.get(part, [[part], [part + "_m"]])
    states = {s["name"] for s in meta(rsi)["states"]}
    for option in names:
        if all(n in states for n in option):
            fr = [frames(rsi, n) for n in option]
            return [[[next((f[d][y][x] for f in fr if f[d][y][x][3]), (0, 0, 0, 0)) for x in range(32)]
                     for y in range(32)] for d in range(DIRECTIONS)]
    if part == "torso" and "groin" in states and "torso" in states:
        return part_frames(rsi, "torso")
    return None


def pixels(frame):
    return {(x, y) for y, row in enumerate(frame) for x, p in enumerate(row) if p[3]}


def box(points):
    if not points:
        return None
    xs = [p[0] for p in points]
    ys = [p[1] for p in points]
    return min(xs), min(ys), max(xs), max(ys)


def load(conf):
    return Body(conf["parts"], conf.get("bands"), conf.get("sprite"), conf.get("ignore", ()), conf.get("bend"))


class Body:
    """A body's parts as pixel sets, per direction."""

    def __init__(self, rsi, bands=None, sprite=None, ignore=(), bend=None):
        self.rsi = rsi
        self.bend = frames(*bend) if bend else None
        self.parts = [dict() for _ in range(DIRECTIONS)]   # direction -> part -> set of pixels
        self.banded = bool(bands)
        self.sprite = sprite
        if bands:
            full = frames(rsi, sprite)
            for d in range(DIRECTIONS):
                body = pixels(full[d])
                for band, (x0, y0, x1, y1) in bands[d].items():
                    self.parts[d][band] = {(x, y) for (x, y) in body if x0 <= x <= x1 and y0 <= y <= y1}
            self.order = ["torso", "head", "legs", "feet"]
            return
        self.order = list(PARTS)
        for unit, names in PARTS.items():
            if unit in ignore:
                continue
            for part in names:
                fr = self.part(part)
                if fr is None:
                    continue
                for d in range(DIRECTIONS):
                    self.parts[d].setdefault(unit, set()).update(pixels(fr[d]))

    def part(self, name):
        """A part's frames as the body draws them: bent through its organ map, if it has one."""
        fr = part_frames(self.rsi, name)
        if fr is None or self.bend is None:
            return fr
        return [displace(fr[d], self.bend[d]) for d in range(DIRECTIONS)]

    def box(self, d, names):
        pts = set()
        for n in names:
            pts |= self.parts[d].get(n, set())
        return box(pts)


def texel(X, Y, ox, oy, size):
    """One map pixel. The shader samples the texture atlas with no clamp, so a pixel whose source is outside the
    clothing frame would draw whatever lies beside it in the atlas (other clothes, furnaces): it is masked out."""
    if 0 <= X + ox < size and 0 <= Y + oy < size:
        return (128 + ox, 128 + oy, 0, 255)
    return (128, 128, 0, 0)


def check_frame(rows, size, name):
    """Refuses a map with any visible pixel that samples outside its own frame."""
    for Y, row in enumerate(rows):
        for X, (r, g, _, a) in enumerate(row):
            fx, fy = X % size + r - 128, Y % size + g - 128
            if a and not (0 <= fx < size and 0 <= fy < size):
                raise SystemExit(f"{name}: pixel {X},{Y} samples outside its frame")


def make_map(target, ref, d, group, size):
    """One direction of one group's map, size x size, with the 32 pixel body centred."""
    pad = (size - 32) // 2
    parts = [p for p in target.order if p in GROUPS[group] and target.parts[d].get(p)]
    if not parts:
        parts = [p for p in target.order if p in ("torso", "upper") and target.parts[d].get(p)] or \
                [p for p in target.order if target.parts[d].get(p)]

    # Where each part is laid: its box on the target, and the box of the same thing on the reference.
    boxes = {}
    for p in parts:
        tb = box(target.parts[d][p])
        refs = BAND_REF[p] if target.banded else [p]
        rb = ref.box(d, refs) or ref.box(d, ["torso"])
        boxes[p] = (tb, rb)

    owner = {}
    for p in parts:   # later parts are drawn on top
        for px in target.parts[d][p]:
            owner[px] = p

    out = [[(0, 0, 0, 0)] * size for _ in range(size)]
    for Y in range(size):
        for X in range(size):
            x, y = X - pad, Y - pad
            p = owner.get((x, y))
            if p is None:
                best = None
                for q in parts:
                    tb = boxes[q][0]
                    dx = max(tb[0] - x, 0, x - tb[2])
                    dy = max(tb[1] - y, 0, y - tb[3])
                    dist = dx * dx + dy * dy
                    if best is None or dist < best[0]:  # ties go to the part drawn lower: the torso over the head
                        best = (dist, q)
                p = best[1]
            (tx0, ty0, tx1, ty1), (rx0, ry0, rx1, ry1) = boxes[p]
            # Inside the part's box the box is stretched onto the reference's. Outside it, the nearest point of the
            # box is, and the rest is a plain shift, so clothing that hangs past the body is not smeared.
            cx, cy = min(max(x, tx0), tx1), min(max(y, ty0), ty1)
            sx = rx0 + (cx - tx0 + 0.5) * (rx1 - rx0 + 1) / (tx1 - tx0 + 1) - 0.5 + (x - cx)
            sy = ry0 + (cy - ty0 + 0.5) * (ry1 - ry0 + 1) / (ty1 - ty0 + 1) - 0.5 + (y - cy)
            ox = max(-127, min(127, int(round(sx)) - x))
            oy = max(-127, min(127, int(round(sy)) - y))
            out[Y][X] = texel(X, Y, ox, oy, size)
    return out


def centre(points):
    if not points:
        return None
    return (sum(p[0] for p in points) / len(points), sum(p[1] for p in points) / len(points))


def eyes_map(body, conf):
    """Moves the stock eyes onto this body's own eyes, or where the head mapping puts them. None if they already fit."""
    if conf.get("eyes") is False:
        return None
    stock = frames(*EYES)
    own = frames(body.rsi, "eyes") if not conf.get("bands") and "eyes" in {s["name"] for s in meta(body.rsi)["states"]} else None
    stock_head = Body(EYES_HEAD)
    out = []
    moved = False
    for d in range(DIRECTIONS):
        sc = centre(pixels(stock[d]))
        if sc is None:
            out.append([[(128, 128, 0, 255)] * 32 for _ in range(32)])
            continue
        if own is not None and pixels(own[d]):
            tc = centre(pixels(own[d]))
        else:
            hb = stock_head.box(d, ["head"])
            tb = body.box(d, ["head"])
            if hb is None or tb is None:
                tc = sc
            else:
                tc = (tb[0] + (sc[0] - hb[0] + 0.5) * (tb[2] - tb[0] + 1) / (hb[2] - hb[0] + 1) - 0.5,
                      tb[1] + (sc[1] - hb[1] + 0.5) * (tb[3] - tb[1] + 1) / (hb[3] - hb[1] + 1) - 0.5)
        tx = int(round(tc[0] - sc[0]))
        ty = int(round(tc[1] - sc[1]))
        # A shift of one pixel sideways is the two eye sprites differing in shape, not in place.
        moved |= ty != 0 or abs(tx) >= 2
        out.append([[texel(X, Y, -tx, -ty, 32) for X in range(32)] for Y in range(32)])
    return out if moved else None


# ---------------------------------------------------------------- Preview

def displace(cloth, dmap):
    n = len(cloth)
    out = [[(0, 0, 0, 0)] * n for _ in range(n)]
    for y in range(n):
        for x in range(n):
            m = dmap[y][x]
            if not m[3]:
                continue
            sx, sy = x + m[0] - 128, y + m[1] - 128
            if 0 <= sx < n and 0 <= sy < n:
                out[y][x] = cloth[sy][sx]
    return out


def over(base, top, pad=0):
    for y, row in enumerate(top):
        for x, p in enumerate(row):
            by, bx = y - pad, x - pad
            if p[3] and 0 <= by < len(base) and 0 <= bx < len(base[0]):
                a = p[3] / 255
                q = base[by][bx]
                base[by][bx] = tuple(int(p[i] * a + q[i] * (1 - a)) for i in range(3)) + (255,)


PREVIEW = [  # (rsi, state, slot group, drawn in which outfit column)
    ("_CP14/Clothing/Pants/brown.rsi", "equipped-PANTS", "body", 1),
    ("_CP14/Clothing/Shirt/Roles/General/Shirts/white.rsi", "equipped-SHIRT", "body", 1),
    ("_CP14/Clothing/Shoes/black.rsi", "equipped-FEET", "feet", 1),
    ("_CP14/Clothing/Gloves/blacksmith_gloves.rsi", "equipped-HAND", "hands", 2),
    ("_CP14/Clothing/OuterClothing/chainmail.rsi", "equipped-OUTERCLOTHING", "body", 2),
    ("_CP14/Clothing/Back/Backpacks/backpack_t2.rsi", "equipped-BACKPACK", "upper", 2),
    ("_CP14/Clothing/Head/ModularArmor/Helmet/capellina.rsi", "equipped-HELMET", "head", 2),
]


def preview(path, body, maps, maps48, eyes):
    """Columns: bare (with eyes in red), common clothes, armour. Rows: south, north, east, west. Scaled 4 times."""
    scale = 4
    tiles = []
    for d in range(DIRECTIONS):
        row = []
        for col in range(3):
            canvas = [[(70, 70, 80, 255)] * 32 for _ in range(32)]
            # The body sprites are grey and tinted by skin colour in game; tint them here so a white shirt shows.
            skin = [[(p[0] * 120 // 255, p[1] * 170 // 255, p[2] * 110 // 255, p[3]) for p in r] for r in body_image(body, d)]
            over(canvas, skin)
            if col == 0:
                stock = frames(*EYES)[d]
                red = [[(255, 0, 0, 255) if p[3] else (0, 0, 0, 0) for p in r] for r in stock]
                over(canvas, displace(red, eyes[d]) if eyes else red)
            for rsi, state, group, c in PREVIEW:
                if c > col or col == 0:
                    continue
                fr = frames(rsi, state)
                if fr is None:
                    continue
                n = len(fr[d])
                m = (maps48 if n == 48 else maps)[group][d]
                over(canvas, displace(fr[d], m), (n - 32) // 2)
            row.append(canvas)
        tiles.append(row)
    h = DIRECTIONS * 32 * scale
    w = 3 * 32 * scale
    out = [[(0, 0, 0, 255)] * w for _ in range(h)]
    for d, row in enumerate(tiles):
        for c, canvas in enumerate(row):
            for y in range(32 * scale):
                for x in range(32 * scale):
                    out[d * 32 * scale + y][c * 32 * scale + x] = canvas[y // scale][x // scale]
    write_png(path, out)


def body_image(body, d):
    """The body as drawn, from its own sprites."""
    canvas = [[(0, 0, 0, 0)] * 32 for _ in range(32)]
    if body.banded:
        over(canvas, frames(body.rsi, body.sprite)[d])
        return canvas
    for names in PARTS.values():
        for part in names:
            fr = body.part(part)
            if fr is not None:
                over(canvas, fr[d])
    return canvas


# ---------------------------------------------------------------- YAML

def size_maps(folder, clothes, state, indent):
    pad = " " * indent
    return (f"{pad}sizeMaps:\n"
            f"{pad}  32:\n{pad}    sprite: {folder}/displacement_{clothes}.rsi\n{pad}    state: {state}\n"
            f"{pad}  48:\n{pad}    sprite: {folder}/displacement48_{clothes}.rsi\n{pad}    state: {state}\n")


def write_yaml(clothes, moved_eyes):
    out = ["""# Generated by .agent/port-scripts/displacements.py. Change the script and run it again: edits here are lost.
#
# The clothing displacement maps of every body that is not a Crystall Edge one (those carry their own, in
# sprites-ce.yml). Our clothes are CP14 art, drawn for the Crystall Edge human, and the maps the forks ship fit stock
# clothes, so the script makes new ones from the body parts. A CF appearance lists its CFInventory entity as its first
# parent: a field comes whole from the first parent that has it, so ours must come before AppearanceHuman's
# femaleDisplacements.
#
# Each body whose eyes are not where the stock eyes are drawn gets an eyes organ that moves them, eyelids and eye
# markings with them.

"""]
    for name, conf in BODIES.items():
        folder = f"{OUT}/{name}"
        out.append(f"- type: entity\n  abstract: true\n  id: {conf['inventory']}\n  components:\n")
        if conf.get("hands"):
            rsi, left, right = conf["hands"]
            out.append("  - type: Hands\n")
            for side, state in (("left", left), ("right", right)):
                out.append(f"    {side}HandDisplacement:\n      sizeMaps:\n        32:\n"
                           f"          sprite: {rsi}\n          state: {state}\n")
        out.append("  - type: Inventory\n")
        if conf.get("species"):
            out.append(f"    speciesId: {conf['species']}\n")
        fields = ["displacements"] + (["femaleDisplacements"] if conf.get("female") else [])
        for field in fields:
            out.append(f"    {field}:\n")
            for slot, group in SLOTS.items():
                out.append(f"      {slot}:\n" + size_maps(folder, clothes, group, 8))
        out.append("\n")
        if name in moved_eyes:
            eyes = f"{folder}/displacement_eyes.rsi"
            out.append(f"""- type: displacementData
  id: CFEyes{name}
  displacement:
    sizeMaps:
      32:
        sprite: {eyes}
        state: eyes

- type: entity
  parent: OrganHumanEyes
  id: OrganCF{name}Eyes
  components:
  - type: VisualOrgan
    data:
      sprite: Mobs/Customization/eyes.rsi
    displacement: CFEyes{name}
  - type: VisualOrganMarkings
    markingsDisplacement:
      Eyes:
        sizeMaps:
          32:
            sprite: {eyes}
            state: eyes
      OverEyes:
        sizeMaps:
          32:
            sprite: {eyes}
            state: eyes

""")
    with open(YAML, "w", encoding="utf-8") as f:
        f.write("".join(out).rstrip("\n") + "\n")


# ---------------------------------------------------------------- Main

def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--clothes", choices=sorted(FAMILIES), default="cp14")
    ap.add_argument("--only", nargs="*", help="bodies to build, by name in BODIES")
    ap.add_argument("--preview", help="folder to write a dressed picture of each body to")
    args = ap.parse_args()

    if not os.path.isdir(TEXTURES):
        sys.exit("Run from the repo root.")

    ref = Body(FAMILIES[args.clothes])
    moved_eyes = []
    for name, conf in BODIES.items():
        body = load(conf)
        if eyes_map(body, conf) is not None:
            moved_eyes.append(name)
    for name, conf in BODIES.items():
        if args.only and name not in args.only:
            continue
        body = load(conf)
        maps = {g: [make_map(body, ref, d, g, 32) for d in range(DIRECTIONS)] for g in GROUPS}
        maps48 = {g: [make_map(body, ref, d, g, 48) for d in range(DIRECTIONS)] for g in GROUPS}
        folder = f"{OUT}/{name}"
        extra = f", for clothes drawn for {FAMILIES[args.clothes]}"
        write_rsi(f"{folder}/displacement_{args.clothes}.rsi", 32, maps, conf["parts"], extra)
        write_rsi(f"{folder}/displacement48_{args.clothes}.rsi", 48, maps48, conf["parts"], extra)
        eyes = eyes_map(body, conf)
        if eyes is not None:
            write_rsi(f"{folder}/displacement_eyes.rsi", 32, {"eyes": eyes}, conf["parts"], ", for the stock eyes")
        print(f"{name}: maps written{'' if eyes is None else ', eyes moved'}")
        if args.preview:
            preview(os.path.join(args.preview, f"{name}_{args.clothes}.png"), body, maps, maps48, eyes)

    if args.clothes == "cp14":
        write_yaml(args.clothes, moved_eyes)
        print(f"{YAML} written")
    else:
        print(f"{YAML} left alone: it wires the cp14 maps. Point a body at displacement_{args.clothes}.rsi by hand.")


if __name__ == "__main__":
    main()
