#!/usr/bin/env python3
"""
Writes CarpFinder's room atlases: blank maps of slots to map hand-made rooms into, and a stock `dungeonRoom`
prototype for each slot, as stock does in Resources/Maps/Dungeon/template.yml and Procedural/Themes/*.yml.

A slot is the floor of one room, its walls left out (the generator builds those). The background around the slots
is dirt, which a room never copies. The server ignores a slot with nothing mapped in it, so every slot is listed
from the start: draw into one in the mapping editor, save, and it is used.

Run from the repo root:  python3 .agent/port-scripts/room_atlas.py [atlas ...]
With atlas names (dungeon, crypt, village) it rewrites only those maps; with none, all of them. A map that is
rewritten loses what was mapped into it, so name only a new atlas once rooms are drawn in the others. The prototypes
are always written for every atlas, and come out the same for the same slots.

Output:
  Resources/Maps/_CF/Dungeon/dungeon_rooms.yml   slots for dungeon rooms (CFDungeonPrefab)
  Resources/Maps/_CF/Dungeon/crypt_rooms.yml     slots for crypt rooms (CFCryptPrefab)
  Resources/Maps/_CF/Village/village_buildings.yml  slots for whole buildings, front to the south (CFVillage<Type>)
  Resources/Prototypes/_CF/Adventure/prefab_rooms.yml
"""
import base64
import os
import struct
import sys

# Room sizes our rooms generator makes with corridors 2 wide: 5, 8, 11 and 14 tiles across. A hand-made room goes in
# a room at least its size, so these are the sizes worth mapping. Two slots of each.
ROOM_SIZES = [(5, 5), (5, 8), (8, 5), (8, 8), (8, 11), (11, 8), (11, 11), (11, 14), (14, 11), (14, 14)]
COPIES = 2

def rooms(tag):
    return [(w, h, tag) for w, h in ROOM_SIZES for _ in range(COPIES)]


# Whole village buildings, walls included, mapped with the front (and its door) on the south row: the generator
# turns them to face the street. Width runs along the street, depth back from it. Sizes are the building types'.
VILLAGE = [
    (12, 11, 'CFVillageTavern'), (14, 12, 'CFVillageTavern'),
    (9, 13, 'CFVillageTemple'), (11, 14, 'CFVillageTemple'),
    (8, 9, 'CFVillageStore'), (10, 10, 'CFVillageStore'),
    (9, 9, 'CFVillageWorkshop'), (11, 10, 'CFVillageWorkshop'),
    (7, 9, 'CFVillageHouse'), (8, 10, 'CFVillageHouse'), (9, 10, 'CFVillageHouse'), (10, 11, 'CFVillageHouse'),
]

ATLASES = [
    # (name, file, prototype id prefix, slots, slot floor, background, street row south of each slot, comment)
    ('dungeon', 'Resources/Maps/_CF/Dungeon/dungeon_rooms.yml', 'CFDungeonRoom', rooms('CFDungeonPrefab'),
     'CFFloorStonebricks', 'CFFloorDirt', False, 'Dungeon rooms'),
    ('crypt', 'Resources/Maps/_CF/Dungeon/crypt_rooms.yml', 'CFCryptRoom', rooms('CFCryptPrefab'),
     'CFFloorMarble', 'CFFloorDirt', False, 'Crypt rooms'),
    ('village', 'Resources/Maps/_CF/Village/village_buildings.yml', '', VILLAGE,
     'CFFloorOakWoodPlanks', 'CFFloorGrass', True, 'Village buildings, front to the south'),
]

STREET = 'CFFloorCobblestone'
ROW_WIDTH = 64
CHUNK = 16

PROTOTYPES = 'Resources/Prototypes/_CF/Adventure/prefab_rooms.yml'


def layout(sizes, gap):
    """Packs slots into rows, `gap` tiles of background between rows and one between slots. Returns (x, y, w, h)."""
    slots = []
    x = 1
    y = gap
    row_height = 0
    for w, h in sizes:
        if x + w + 1 > ROW_WIDTH and x > 1:
            x = 1
            y += row_height + gap
            row_height = 0
        slots.append((x, y, w, h))
        x += w + 1
        row_height = max(row_height, h)
    return slots


def chunks(tiles, tilemap):
    """tiles: {(x, y): name}. Returns {(cx, cy): base64} in the version 6 chunk format (y rows, then x)."""
    out = {}
    keys = {(x // CHUNK, y // CHUNK) for x, y in tiles}
    for cx, cy in sorted(keys):
        raw = bytearray()
        for ly in range(CHUNK):
            for lx in range(CHUNK):
                name = tiles.get((cx * CHUNK + lx, cy * CHUNK + ly))
                raw += struct.pack('<iBB', tilemap[name] if name else 0, 0, 0)
        out[(cx, cy)] = base64.b64encode(bytes(raw)).decode()
    return out


def atlas_map(slots, floor, background, street):
    tiles = {}
    width = max(x + w for x, y, w, h in slots) + 1
    height = max(y + h for x, y, w, h in slots) + 1
    for x in range(width):
        for y in range(height):
            tiles[(x, y)] = background
    for sx, sy, w, h in slots:
        for x in range(sx, sx + w):
            for y in range(sy, sy + h):
                tiles[(x, y)] = floor
            if street:
                tiles[(x, sy - 1)] = STREET

    tilemap = {'Space': 0, background: 1, floor: 2}
    if street:
        tilemap[STREET] = 3
    lines = [
        'meta:',
        '  format: 6',
        '  postmapinit: false',
        'tilemap:',
    ]
    lines += [f'  {i}: {name}' for name, i in sorted(tilemap.items(), key=lambda kv: kv[1])]
    lines += [
        'entities:',
        '- proto: ""',
        '  entities:',
        '  - uid: 1',
        '    components:',
        '    - type: MetaData',
        '    - type: Transform',
        '    - type: Map',
        '    - type: Broadphase',
        '    - type: OccluderTree',
        '    - type: MapGrid',
        '      chunks:',
    ]
    for (cx, cy), data in chunks(tiles, tilemap).items():
        lines += [
            f'        {cx},{cy}:',
            f'          ind: {cx},{cy}',
            f'          tiles: {data}',
            '          version: 6',
        ]
    lines += [
        '    - type: Gravity',
        '      gravityShakeSound: !type:SoundPathSpecifier',
        '        path: /Audio/Effects/alert.ogg',
        '    - type: DecalGrid',
        '      chunkCollection:',
        '        version: 2',
        '        nodes: []',
        '    - type: LoadedMap',
        '    - type: SpreaderGrid',
        '    - type: GridTree',
        '    - type: GridPathfinding',
        '...',
    ]
    return '\n'.join(lines) + '\n'


def letter(i):
    return 'abcdefghijklmnopqrstuvwxyz'[i]


def main():
    wanted = set(sys.argv[1:]) or {atlas[0] for atlas in ATLASES}
    protos = [
        '# Hand-made rooms and buildings: one stock dungeonRoom per slot of the atlases in Resources/Maps/_CF/.',
        '# Generated by .agent/port-scripts/room_atlas.py. A slot with nothing mapped in it is never used, so all are',
        '# listed. Map into a slot in the mapping editor and save the atlas: dungeons (CFDungeonPrefab) and crypts',
        '# (CFCryptPrefab) drop a room in, centred in a room at least its size, so keep its edge tiles walkable for',
        '# doorways. A village building (CFVillage<Type>) is whole, walls, door and roof included, with its front and',
        '# door on the south row, next to the cobblestone: the village turns it to face its street.',
        '# See .agent/adventures.md.',
        '',
    ]
    for name, path, prefix, slot_list, floor, background, street, comment in ATLASES:
        slots = layout([(w, h) for w, h, _ in slot_list], 2 if street else 1)
        if name in wanted:
            os.makedirs(os.path.dirname(path), exist_ok=True)
            with open(path, 'w') as f:
                f.write(atlas_map(slots, floor, background, street))
            print(f'{path}: {len(slots)} slots')

        protos.append(f'# {comment}: /{path.removeprefix("Resources/")}')
        protos.append('')
        counts = {}
        for (x, y, w, h), (_, _, tag) in zip(slots, slot_list):
            key = (tag, w, h)
            n = counts.get(key, 0)
            counts[key] = n + 1
            protos += [
                '- type: dungeonRoom',
                f'  id: {prefix or tag}{w}x{h}{letter(n)}',
                f'  size: {w},{h}',
                f'  atlas: /{path.removeprefix("Resources/")}',
                f'  offset: {x},{y}',
                '  tags:',
                f'  - {tag}',
                '',
            ]

    with open(PROTOTYPES, 'w') as f:
        f.write('\n'.join(protos).rstrip() + '\n')
    print(PROTOTYPES)


if __name__ == '__main__':
    main()
