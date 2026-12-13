"""
Turns a z-level saved as a map that is itself a grid into a map holding a real grid.

The engine never checks a grid against a map-grid for contacts (the broadphase looks for grids with
includeMap: false), so an airship flew straight through such a level's floor. A real grid on the map is met by
ships as any island is, and CFAnchoredGrid keeps it from being shoved.

Usage, from the repo root:
    python .agent/port-scripts/zlevel_grids.py Resources/Maps/_CF/Islands/SkyCastle/SkyCastle1.yml [more files]

What it does to each file:
- The map entity (uid 1) keeps what belongs to a map: MetaData, Transform, Map, MapAtmosphere, Parallax,
  MapLight, LightCycle, CFVoid, Broadphase, GridTree and OccluderTree, and gets an empty ChunkContainer.
- A new entity, parented to the map at its origin, takes the grid: MapGrid with its chunks, the decal
  ChunkContainer, Gravity, Roof and the rest, a static Physics body, Shuttle and CFAnchoredGrid.
- Every entity parented to the map is parented to the new grid instead. The grid sits at the origin unturned,
  so no position changes.
A file that is already a map with no MapGrid on uid 1 is left alone. Line endings are kept.
"""

import re
import sys

# Components that stay on the map entity. Broadphase and OccluderTree are copied to the grid as well.
MAP_ONLY = {"MetaData", "Transform", "Map", "MapAtmosphere", "Parallax", "MapLight", "LightCycle", "CFVoid",
            "GridTree"}
BOTH = {"Broadphase", "OccluderTree"}
# Dropped: the grid gets a fresh static body below.
DROP = {"Physics", "Fixtures"}

GRID_HEAD = [
    "    - type: MetaData",
    "      name: {name}",
    "    - type: Transform",
    "      parent: 1",
    "    - type: Physics",
    "      bodyStatus: OnGround",
    "      fixedRotation: True",
    "      bodyType: Static",
    "    - type: Fixtures",
    "      fixtures: {{}}",
]
GRID_TAIL = [
    "    - type: Shuttle",
    "    - type: CFAnchoredGrid",
]


def split_components(lines):
    """Splits a uid's component lines into (type, lines) pairs."""
    blocks = []
    for line in lines:
        m = re.match(r"^    - type: (\S+)\s*$", line)
        if m:
            blocks.append([m.group(1), [line]])
        elif blocks:
            blocks[-1][1].append(line)
    return blocks


def convert(path):
    with open(path, encoding="utf-8-sig", newline="") as f:
        text = f.read()

    eol = "\r\n" if "\r\n" in text else "\n"
    lines = text.split(eol)

    start = lines.index("  - uid: 1")
    end = start + 1
    # The block is every line indented under it: it ends at the next uid, the next prototype or the document end.
    while end < len(lines) and lines[end].startswith("    "):
        end += 1

    blocks = split_components(lines[start + 2:end])
    types = [t for t, _ in blocks]
    if "MapGrid" not in types:
        print(f"{path}: uid 1 has no MapGrid, left alone")
        return

    uids = [int(m.group(1)) for m in (re.match(r"^  - uid: (\d+)\s*$", l) for l in lines) if m]
    grid_uid = max(uids) + 1

    name = "level grid"
    map_lines = []
    grid_lines = []
    for kind, block in blocks:
        if kind in MAP_ONLY:
            map_lines += block
        elif kind in BOTH:
            map_lines += block
            grid_lines += block
        elif kind in DROP:
            continue
        else:
            grid_lines += block

    if not any(l == "    - type: ChunkContainer" for l in map_lines):
        map_lines += ["    - type: ChunkContainer", "      chunkEntities: []"]

    grid_entity = ["  - uid: " + str(grid_uid), "    components:"]
    grid_entity += [l.format(name=name) for l in GRID_HEAD]
    grid_entity += grid_lines
    grid_entity += GRID_TAIL

    new = lines[:start + 2] + map_lines + grid_entity + lines[end:]

    # Children of the map become children of the grid.
    # The grid's own "parent: 1" is the one line that stays.
    own_parent = start + 2 + len(map_lines) + grid_entity.index("      parent: 1")
    new = [("      parent: " + str(grid_uid)) if l == "      parent: 1" and i != own_parent else l
           for i, l in enumerate(new)]

    # The header names the grid and counts the new entity.
    out = []
    in_grids = False
    for l in new:
        if l.startswith("  entityCount: "):
            l = "  entityCount: " + str(int(l.split(": ")[1]) + 1)
        if l == "grids:":
            in_grids = True
            out.append(l)
            continue
        if in_grids:
            if l == "- 1":
                l = "- " + str(grid_uid)
            in_grids = l.startswith("- ")
        out.append(l)

    with open(path, "w", encoding="utf-8", newline="") as f:
        f.write(eol.join(out))

    print(f"{path}: grid is uid {grid_uid}, {sum(1 for l in out if l == '      parent: ' + str(grid_uid))} children moved")


if __name__ == "__main__":
    for p in sys.argv[1:]:
        convert(p)
