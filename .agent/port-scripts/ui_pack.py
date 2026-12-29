"""Cuts dogobongocat's UI assets pack 2 (CC0) into pieces the interface can use.

    python .agent/port-scripts/ui_pack.py [--check <dir>]

Reads the sheets in Resources/Textures/_CF/UI assets pack 2/uiassetpack2 and writes
Resources/Textures/_CF/Interface/Pack: 16 pixel icons as RSIs, everything else as a PNG in a folder of its kind.
It only cuts. Nothing is drawn, and no pixel is changed but for the few pieces enlarged a whole number of times.
--check writes a picture of what no piece covers, which should be the sheets' own lettering and nothing else.
"""

import json
import shutil
import sys
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[2] / "Resources/Textures/_CF"
SHEETS = ROOT / "UI assets pack 2/uiassetpack2"
OUT = ROOT / "Interface/Pack"
SOURCE = "https://dogobongocat.itch.io/ui-assets-pack-2"
CREDIT = "UI assets pack 2 by dogobongocat, cut into pieces for CarpFinder"

UI, BOOKS, BOOK2, PANELS, RIBBONS, COOKING, WEATHER = (
    "UI2", "UI books & more", "Book2", "Interface2", "ribbon2", "UI cooking", "Time & weather")

sheets = {name: Image.open(SHEETS / f"{name}.png").convert("RGBA")
          for name in (UI, BOOKS, BOOK2, PANELS, RIBBONS, COOKING, WEATHER)}
used = {name: Image.new("L", sheet.size) for name, sheet in sheets.items()}
pictures = {}  # path without extension -> image
icons = {}  # rsi -> state -> image


def cut(sheet, x, y, w, h):
    box = (x, y, x + w, y + h)
    piece = sheets[sheet].crop(box)
    assert piece.getbbox(), f"nothing at {sheet} {box}"
    used[sheet].paste(255, box)
    return piece


def picture(name, sheet, x, y, w, h, trim=True, scale=1):
    piece = cut(sheet, x, y, w, h)
    if trim:
        piece = piece.crop(piece.getbbox())
    if scale > 1:
        piece = piece.resize((piece.width * scale, piece.height * scale), Image.NEAREST)
    assert name not in pictures, name
    pictures[name] = piece


def hollow(name, middle):
    """The same panel without the flat colour in its middle, for a frame the game fills in a colour of its own."""
    piece = pictures[name].copy()
    pixels = piece.load()
    for x in range(piece.width):
        for y in range(piece.height):
            if pixels[x, y] == (*middle, 255):
                pixels[x, y] = (0, 0, 0, 0)
    pictures[f"{name}_hollow"] = piece


def icon(rsi, state, sheet, x, y):
    states = icons.setdefault(rsi, {})
    assert state not in states, f"{rsi} {state}"
    states[state] = cut(sheet, x, y, 16, 16)


def row(rsi, sheet, x, y, names):
    """One icon a cell from the left. An empty name is an empty cell."""
    for i, name in enumerate(names.split()):
        if name != "-":
            icon(rsi, name, sheet, x + i * 16, y)


def panel(name, sheet, x, y, narrow=True, low=True):
    """The pack's panels: 48 by 48, then one 16 wide beside it, one 16 high below, and one 16 by 16."""
    picture(name, sheet, x, y, 48, 48)
    if narrow:
        picture(f"{name}_narrow", sheet, x + 48, y, 16, 48)
    if low:
        picture(f"{name}_low", sheet, x, y + 48, 48, 16)
    if narrow and low:
        picture(f"{name}_small", sheet, x + 48, y + 48, 16, 16)


def paper():
    for i, name in enumerate(("notebook_grey_lined", "notebook_lined", "ragged", "dashed", "rollers")):
        picture(f"Paper/{name}", BOOKS, 464 + i * 48, 16, 48, 64)
    for i, name in enumerate(("notebook_grey", "notebook", "brown", "ornate", "framed")):
        picture(f"Paper/{name}", BOOKS, 464 + i * 48, 80, 48, 64)
    picture("Paper/torn_dashed", BOOKS, 768, 64, 48, 48)
    panel("Paper/cut", UI, 288, 80)
    panel("Paper/torn", UI, 352, 144)
    panel("Paper/scroll", UI, 352, 80, low=False)
    picture("Paper/scroll_sideways", UI, 352, 128, 48, 16)
    panel("Paper/note", UI, 288, 144, narrow=False)
    picture("Paper/envelope", BOOKS, 352, 48, 48, 48)
    picture("Paper/envelope_open", BOOKS, 400, 16, 48, 80)
    picture("Paper/divider", BOOK2, 304, 16, 80, 16)
    picture("Paper/divider_dotted", BOOK2, 304, 32, 80, 16)
    picture("Paper/divider_large", BOOK2, 304, 16, 80, 16, scale=3)
    picture("Paper/sword_seal_large", UI, 288, 272, 16, 16, scale=4)
    for name, *box in (
            ("stain_1", 352, 128, 14, 16), ("stain_2", 366, 128, 12, 16), ("stain_3", 433, 128, 15, 16),
            ("stain_4", 433, 144, 15, 16), ("stain_5", 352, 144, 15, 16), ("stain_6", 367, 144, 17, 16),
            ("stain_specks", 352, 160, 15, 16), ("stain_large", 384, 128, 30, 32), ("stain_long", 414, 128, 19, 32),
            ("mud_1", 368, 160, 16, 16), ("mud_2", 384, 160, 16, 16), ("mud_3", 400, 160, 15, 16),
            ("mud_large", 415, 160, 33, 16)):
        picture(f"Paper/{name}", BOOKS, *box)
    for i, name in enumerate(("traveller", "creature", "mushrooms")):
        picture(f"Paper/sketch_{name}", BOOK2, 224 + i * 48, 160, 48, 64)
    picture("Paper/circle_warding", BOOK2, 224, 240, 48, 48)
    picture("Paper/circle_rings", BOOK2, 272, 240, 48, 48)
    picture("Paper/circle_moon", BOOK2, 320, 240, 48, 64)
    picture("Paper/circle_compass", BOOK2, 224, 288, 48, 48)


def books():
    picture("Books/open", BOOKS, 16, 32, 96, 48)
    picture("Books/open_large", BOOK2, 16, 32, 160, 96)
    picture("Books/cover_large", BOOK2, 192, 32, 80, 96)
    picture("Books/tab_cream", BOOK2, 96, 16, 16, 16)
    picture("Books/tab_brown", BOOK2, 112, 16, 16, 16)
    picture("Books/notebook_open_lined", BOOKS, 16, 128, 96, 48)
    picture("Books/notebook_open", BOOKS, 16, 176, 96, 48)
    # Bits the artist drew for making a book longer or wider.
    picture("Books/parts_open", BOOKS, 112, 32, 32, 48, trim=False)
    picture("Books/parts_notebook_lined", BOOKS, 112, 128, 32, 48, trim=False)
    picture("Books/parts_notebook", BOOKS, 112, 176, 32, 48, trim=False)
    for i, name in enumerate(("red", "brown", "gold", "green", "blue", "navy")):
        x, y = 160 + i % 3 * 48, i // 3 * 48
        picture(f"Books/cover_{name}", BOOKS, x, 16 + y, 48, 48)
        picture(f"Books/notebook_{name}", BOOKS, x, 128 + y, 48, 48)
    for i, name in enumerate(("red", "green", "brown", "blue", "gold", "navy")):
        picture(f"Books/parts_cover_{name}", BOOKS, 304, 16 + i * 16, 32, 16, trim=False)
        picture(f"Books/parts_notebook_{name}", BOOKS, 304, 128 + i * 16, 32, 16, trim=False)


def panels():
    for i, name in enumerate(("square_raised", "square", "round_raised", "round")):
        panel(f"Panels/blue_{name}", UI, 16 + i * 64, 16)
        panel(f"Panels/beige_{name}", UI, 16 + i * 64, 80)
    panel("Panels/wood", UI, 288, 16, narrow=False)
    panel("Panels/speech", UI, 352, 16)
    panel("Panels/copper", UI, 416, 16)
    panel("Panels/navy", UI, 416, 80)
    panel("Panels/silver", UI, 416, 144)
    picture("Panels/gilded_blue", BOOKS, 720, 16, 48, 48)
    hollow("Panels/gilded_blue", (64, 82, 115))
    picture("Panels/gilded_silver", BOOKS, 768, 16, 48, 48)
    picture("Panels/slate", BOOKS, 720, 64, 48, 48)
    # Frames of one line, with nothing inside, to lay over a page or a panel.
    for i, name in enumerate(("hatched", "stepped", "knotted", "bracket", "line", "key", "looped", "studded", "stair")):
        panel(f"Frames/{name}", BOOK2, 16 + i % 3 * 64, 160 + i // 3 * 64)


def slots():
    for i, name in enumerate(("grey", "white", "grey_gilded", "white_gilded")):
        y = 176 + i * 64
        panel(f"Slots/grid_{name}", UI, 752, y)
        picture(f"Slots/{'square' if i > 1 else 'round'}_{name}", UI, 816, y, 64, 48, trim=False)
        picture(f"Slots/{'square' if i > 1 else 'round'}_{name}_low", UI, 816, y + 48, 64, 16, trim=False)
    panel("Slots/grid_outline", UI, 560, 368)
    panel("Slots/grid_blue", UI, 640, 368, low=False)
    picture("Slots/grid_blue_low", UI, 640, 416, 48, 16)
    for name, sheet, x, y in (("glass", PANELS, 96, 32), ("navy", PANELS, 288, 32), ("brown", PANELS, 208, 128),
                              ("green", PANELS, 368, 128), ("pan", COOKING, 16, 32), ("pot", COOKING, 208, 32),
                              ("blender", COOKING, 208, 128), ("plate", COOKING, 416, 128),
                              ("board", COOKING, 16, 176), ("microwave", COOKING, 16, 256),
                              ("oven", COOKING, 272, 256)):
        panel(f"Slots/{name}", sheet, x, y)


def bars():
    for i, name in enumerate(("health", "mana", "stamina", "shield")):
        y = 16 + i * 32
        picture(f"Bars/{name}", UI, 768, y, 48, 16)
        picture(f"Bars/{name}_short", UI, 816, y, 32, 16)
        picture(f"Bars/{name}_empty", UI, 768, y + 16, 48, 16)
        picture(f"Bars/{name}_middle", UI, 816, y + 16, 16, 16)
        picture(f"Bars/{name}_fill", UI, 864, y, 48, 16)
        picture(f"Bars/{name}_fill_parts", UI, 864, y + 16, 48, 16)
    for i, name in enumerate(("round", "round_empty", "diamond", "diamond_empty")):
        picture(f"Bars/versus_{name}", UI, 496, 144 + i * 32, 96, 32)
        picture(f"Bars/versus_{name}_thin", UI, 592, 160 + i * 16, 112, 16)
    for i, name in enumerate(("full", "empty", "parts")):
        picture(f"Bars/progress_{name}", UI, 512, 272 + i * 16, 64, 16)
        picture(f"Bars/progress_thin_{name}", UI, 624, 224 + i * 16, 48, 16)
    for name, y in (("silver", 256), ("brown", 288)):
        picture(f"Bars/slider_{name}", UI, 96, y, 64, 16)
        picture(f"Bars/slider_{name}_left", UI, 88, y, 8, 16)
        picture(f"Bars/slider_{name}_right", UI, 160, y, 8, 16)
        picture(f"Bars/slider_{name}_grip_raised", UI, 96, y - 16, 16, 16)
        picture(f"Bars/slider_{name}_grip", UI, 128, y - 16, 16, 16)
    for name, grip, x in (("silver", 176, 208), ("brown", 224, 256)):
        picture(f"Bars/slider_upright_{name}", UI, x, 176, 16, 64)
        picture(f"Bars/slider_upright_{name}_up", UI, x, 160, 16, 16)
        picture(f"Bars/slider_upright_{name}_down", UI, x, 240, 16, 16)
        picture(f"Bars/slider_upright_{name}_grip_raised", UI, grip, 176, 16, 16)
        picture(f"Bars/slider_upright_{name}_grip", UI, grip, 192, 16, 16)


def ribbons():
    shapes = ("rounded", "square", "pointed", "swallow", "octagon")
    for colour, x in (("cream", 16), ("brown", 80), ("red", 160), ("navy", 224), ("green", 288), ("gold", 352)):
        name = f"Ribbons/{colour}"
        picture(f"{name}_tile", BOOKS, x, 256, 16, 16)
        for i, shape in enumerate(shapes):
            picture(f"{name}_{shape}", BOOKS, x, 272 + i * 16, 32, 16)
            tailed = "diamond" if shape == "pointed" else shape
            picture(f"{name}_{tailed}_tailed", BOOKS, x + 32, 272 + i * 16, 32, 16)
        for shape, dx, y, h in (("tile", 0, 368, 16), ("rounded", 0, 384, 32), ("pointed", 0, 416, 32),
                                ("square", 16, 368, 32), ("swallow", 16, 400, 32), ("octagon", 16, 432, 32),
                                ("square_tailed", 32, 368, 32), ("swallow_tailed", 32, 400, 32),
                                ("octagon_tailed", 32, 432, 32), ("rounded_tailed", 48, 384, 32),
                                ("diamond_tailed", 48, 416, 32)):
            picture(f"{name}_upright_{shape}", BOOKS, x + dx, y, 16, h)
    trimmed = [f"{colour}_{trim}" for trim in ("gilded", "silvered", "bronzed") for colour in ("red", "navy", "green")]
    for i, name in enumerate(trimmed + ["parchment"]):
        for j, shape in enumerate(("tile", "square" if name == "parchment" else "meander", "pointed", "swallow", "octagon")):
            start = max(0, j * 32 - 16)
            size = 16 if j == 0 else 32
            picture(f"Ribbons/{name}_upright_{shape}", RIBBONS, i * 16, start, 16, size)
            picture(f"Ribbons/{name}_{shape}", RIBBONS, 176 + start, i * 16, size, 16)


def weather():
    times = ("dawn", "noon", "afternoon", "dusk", "night", "late_night")
    picture("Weather/frame_round", WEATHER, 64, 16, 48, 48, trim=False)
    picture("Weather/frame_square", WEATHER, 224, 16, 48, 48, trim=False)
    for shape, x, plain in (("round", 16, 16), ("square", 176, 128)):
        for i, time in enumerate(times):
            dx, dy = i % 3 * 48, i // 3 * 48
            picture(f"Weather/{shape}_{time}", WEATHER, x + dx, 64 + dy, 48, 48, trim=False)
            picture(f"Weather/{shape}_plain_{time}", UI, 1056 + dx, plain + dy, 48, 48, trim=False)
        for i, sky in enumerate(("cloudy", "storm", "rain")):
            for j, time in enumerate(("day", "dusk", "night")):
                picture(f"Weather/{shape}_{sky}_{time}", WEATHER, x + j * 48, 176 + i * 48, 48, 48, trim=False)
            picture(f"Weather/{shape}_plain_{sky}", UI, 1056 if shape == "round" else 1104, 240 + i * 48, 48, 48, trim=False)


def stations():
    for name, *box in (
            ("flask", 16, 16, 48, 80), ("flask_neck", 64, 16, 16, 16), ("flask_part", 64, 48, 16, 48),
            ("rack", 160, 16, 48, 48), ("rack_narrow", 208, 16, 16, 48), ("rack_low", 160, 64, 48, 16),
            ("rack_part", 160, 80, 32, 16), ("mortar", 240, 32, 48, 64), ("pestle", 352, 32, 16, 48),
            ("beaker", 16, 128, 48, 64), ("beaker_mirrored", 64, 128, 48, 64), ("beaker_part", 112, 128, 32, 16),
            ("furnace", 160, 128, 48, 80), ("furnace_side_left", 272, 128, 16, 48), ("furnace_side_right", 288, 128, 16, 48),
            ("cauldron", 320, 128, 48, 64), ("cauldron_handle", 440, 144, 64, 48)):
        picture(f"Stations/{name}", PANELS, *box)
    for name, *box in (
            ("pan", 80, 48, 48, 48), ("pan_upright_parts", 128, 48, 48, 96), ("pan_sideways_parts", 32, 96, 96, 48),
            ("blender", 272, 128, 48, 64), ("blender_marked", 336, 128, 48, 64), ("blender_blade", 272, 192, 16, 16),
            ("blender_blade_wide", 272, 208, 32, 16), ("blender_base", 304, 192, 48, 32),
            ("blender_buttons", 352, 192, 48, 16), ("plate", 480, 128, 48, 48), ("board", 80, 192, 48, 48),
            ("board_handled", 128, 176, 64, 64), ("microwave", 80, 256, 48, 80), ("microwave_panel", 128, 288, 16, 48),
            ("microwave_handle", 144, 256, 16, 80), ("microwave_open", 160, 272, 48, 48),
            ("microwave_closed", 208, 272, 48, 48), ("oven", 336, 240, 48, 112), ("oven_open", 384, 240, 48, 96),
            ("oven_open_part", 400, 336, 16, 16), ("oven_closed", 432, 272, 48, 64),
            ("oven_closed_part", 448, 336, 16, 16), ("hob_hot", 480, 240, 48, 48), ("hob_cold", 480, 288, 48, 48),
            ("display_empty", 528, 304, 48, 16), ("display", 528, 320, 48, 16)):
        picture(f"Stations/{name}", COOKING, *box)
    for i, name in enumerate(("steel", "red", "green", "blue", "gold")):
        picture(f"Stations/pot_{name}", COOKING, 272 + i * 48, 32, 48, 80)
        picture(f"Stations/pot_{name}_handles", COOKING, 512 + i * 32, 32, 32, 48)
        picture(f"Stations/pot_{name}_handles_small", COOKING, 512 + i * 32, 80, 32, 16)
    for i, name in enumerate(("fork", "fork_down", "knife", "knife_down", "knife_mirrored", "knife_mirrored_down",
                              "spoon", "spoon_down")):
        picture(f"Stations/{name}", COOKING, 528 + i * 16, 112, 16, 80)
    for name, sheet, x, y in (("red", COOKING, 352, 208), ("steel", COOKING, 528, 240)):
        row("knobs", sheet, x, y, f"{name}_right {name}_down")
        row("knobs", sheet, x, y + 16, f"{name}_up {name}_left")
    row("knobs", COOKING, 528, 272, "power blank")
    row("knobs", COOKING, 528, 288, "minus plus")


def small_icons():
    for i, look in enumerate(("", "_silver", "_gold")):  # the colour of the line round it
        names = ("book_red book_green book_brown book_blue book_yellow book_open coin_bronze coins_bronze bar_bronze "
                 "coin_silver coins_silver bar_silver coin_gold coins_gold bar_gold star_bronze star_silver star_gold")
        row("icons", BOOKS, 464, 176 + i * 16, " ".join(n + ("_outlined" + look if look else "") for n in names.split()))
        names = ("notebook_red notebook_green notebook_brown notebook_blue notebook_yellow notebook_open letter "
                 "letter_open alert marker skull anvil hearts pawn lock")
        row("icons", BOOKS, 464, 224 + i * 16, " ".join(n + ("_outlined" + look if look else "") for n in names.split()))
        # The same kind of icon in the other sheet, drawn a little differently.
        end = "_outlined" + look if look else ""
        for y, (one, two) in enumerate((("tome", "tome_open"), ("money_silver", "money_pile_silver"), ("money_gold", "money_pile_gold"))):
            row("icons", UI, 928 + i * 32, 256 + y * 16, f"{one}{end} {two}{end}")
        for y, (one, two) in enumerate((("letter_sealed", "arrow_up"), ("chest", "gem"), ("notice", "cart"))):
            icon("icons", one + end, UI, 928 + i * 16, 304 + y * 16)
            icon("icons", two + end, UI, 976 + i * 16, 304 + y * 16)
    row("icons", BOOKS, 768, 176, "undo redo")
    row("icons", BOOKS, 768, 192, "turn_right turn_left")
    row("icons", BOOKS, 768, 208, "tick cross")
    row("icons", BOOKS, 768, 224, "tick_raised cross_raised")
    row("icons", BOOK2, 16, 16, "page_back page_on")
    row("icons", BOOK2, 48, 16, "close")
    picture("Books/close_right", BOOK2, 72, 16, 9, 16)
    row("icons", BOOKS, 368, 192, "stamp_blank stamp_day stamp_night stamp_fox")
    row("icons", BOOKS, 400, 208, "cross_gold wax_seal_red")
    row("icons", BOOKS, 400, 224, "cross_iron wax_seal_blue")
    row("icons", UI, 272, 272, "medal_cross medal_sword")
    picture("Paper/medal_cross", UI, 272, 272, 16, 16)
    picture("Ribbons/medal_cross_banner", UI, 240, 272, 16, 32)
    picture("Ribbons/medal_sword_banner", UI, 256, 272, 16, 32)
    used[BOOKS].paste(255, (368, 208, 400, 240))  # the same two banners again
    row("icons", UI, 656, 320, "small_skull small_flag_red small_star_gold small_lock")
    row("icons", UI, 656, 336, "small_skull_red small_flag_blue small_star_silver")
    row("icons", UI, 688, 352, "small_star_bronze")

    for y, colour in ((64, "brown"), (80, "navy")):
        row("map", BOOK2, 288, y, " ".join(f"{n}_{colour}" for n in ("coins", "skull", "anvil", "alert", "letter")))
        row("map", BOOK2, 288, y + 32, " ".join(f"{n}_{colour}" for n in ("marker", "arrow", "map", "castle", "swords")))

    for y, colour in ((112, "white"), (176, "navy")):
        for i, names in enumerate(("money settings sound mute tick cross more",
                                   "return rewind back pause play forward repeat",
                                   "folder save letter letter_new stop list cart", "heart person help home lock")):
            row("symbols", UI, 928, y + i * 16, " ".join(f"{n}_{colour}" for n in names.split()))
    arrows = "right_long right_short tag_right tag_left left_short left_long dot"
    row("symbols", UI, 928, 64, " ".join(f"{n}_dark" for n in arrows.split()))
    row("symbols", UI, 928, 80, " ".join(f"{n}_light" for n in arrows.split()))

    row("status", UI, 496, 80, "vial_outlined vial flask_outlined flask orb_outlined orb - boot_outlined boot "
                               "bolt_outlined bolt - shield_outlined shield buckler_outlined buckler")
    row("status", UI, 496, 96, "vial_outlined_empty vial_empty flask_outlined_empty flask_empty orb_outlined_empty "
                               "orb_empty - boot_outlined_empty boot_empty bolt_outlined_empty bolt_empty - "
                               "shield_outlined_empty shield_empty buckler_outlined_empty buckler_empty")
    picture("Bars/shield_icon", UI, 704, 80, 16, 16, trim=False)
    for i, colour in enumerate(("red", "blue", "green", "gold")):
        for j, look in enumerate(("dithered_outlined", "dithered", "smooth_outlined", "smooth")):
            for k, much in enumerate(("full", "three_quarters", "half", "quarter")):
                icon("hearts", f"{colour}_{look}_{much}", UI, 496 + i * 64 + j * 16, 16 + k * 16)


def controls():
    for x, end in ((16, "_raised"), (96, "")):
        for y, colour in ((160, "blue"), (176, "red_green"), (192, "gold")):
            row("toggles", UI, x, y, f"{colour}_square{end}_off {colour}_square{end}_on "
                                     f"{colour}_round{end}_off {colour}_round{end}_on")
    row("buttons", UI, 16, 240, "blue_raised grey_raised white_raised")
    row("buttons", UI, 16, 256, "blue grey white")
    # The UI theme skins need these as pictures of their own: a packaged client has no PNGs inside an RSI.
    picture("Slots/button_blue", UI, 16, 256, 16, 16, trim=False)
    picture("Slots/button_grey", UI, 32, 256, 16, 16, trim=False)
    hollow("Slots/button_grey", (99, 102, 99))
    picture("Slots/corners_gold", UI, 208, 272, 16, 16, trim=False)
    row("buttons", UI, 176, 272, "corners_red corners_white corners_gold")
    row("buttons", UI, 704, 368, "key_grey")
    row("buttons", UI, 704, 384, "key_dark")
    row("cursors", UI, 928, 16, "pack_hourglass pack_zoom_out pack_zoom_out_mirrored pack_zoom_in "
                                "pack_zoom_in_mirrored pack_zoom pack_zoom_mirrored")
    row("cursors", UI, 928, 32, "pack_hourglass_turned pack_pointer_mirrored pack_pointer pack_arrow_up_right "
                                "pack_arrow_up_left pack_hand_right pack_hand_left")
    for y, end in ((304, "_raised"), (384, "")):
        for i, names in enumerate((
                "move_all resize_across hourglass hand_right hand_left zoom_out zoom_out_mirrored arrow_down_right "
                "arrow_down_left pointer_mirrored pointer text - target_near",
                "resize_upright move hourglass_turned hand_down hand_up zoom_in zoom_in_mirrored arrow_up_right "
                "arrow_up_left pointer_mirrored_barred pointer_barred text_sideways - target",
                "- - - fist fist_mirrored zoom zoom_mirrored resize_falling resize_rising pointer_mirrored_help "
                "pointer_help scroll - target_far",
                "right_long right_short tag_right dot tag_left left_short left_long resize_rising_large "
                "resize_falling_large")):
            row("cursors", BOOKS, 432, y + i * 16, " ".join(n if n == "-" else n + end for n in names.split()))


def write():
    if OUT.exists():
        shutil.rmtree(OUT)
    folders = {}
    for name, image in pictures.items():
        path = OUT / f"{name}.png"
        path.parent.mkdir(parents=True, exist_ok=True)
        image.save(path, optimize=True)
        folders.setdefault(path.parent, []).append(path.name)
    for folder, files in folders.items():
        lines = "".join(f"  - {name}\n" for name in sorted(files))
        (folder / "attributions.yml").write_text(
            f"# Written by .agent/port-scripts/ui_pack.py.\n- files:\n{lines}"
            f'  license: "CC0-1.0"\n  copyright: "{CREDIT}"\n  source: "{SOURCE}"\n', newline="\n")
    for rsi, states in icons.items():
        folder = OUT / f"{rsi}.rsi"
        folder.mkdir(parents=True, exist_ok=True)
        for state, image in states.items():
            image.save(folder / f"{state}.png", optimize=True)
        meta = {"version": 1, "license": "CC0-1.0", "copyright": f"{CREDIT}. {SOURCE}",
                "size": {"x": 16, "y": 16}, "states": [{"name": state} for state in sorted(states)]}
        (folder / "meta.json").write_text(json.dumps(meta, indent=2) + "\n", newline="\n")
    print(f"{len(pictures)} pictures, {sum(map(len, icons.values()))} icons in {len(icons)} RSIs")


def check(folder):
    for name, sheet in sheets.items():
        left = sheet.copy()
        left.paste((0, 0, 0, 0), (0, 0), used[name])
        back = Image.new("RGBA", left.size, "#50606a")
        back.alpha_composite(left)
        back.resize((left.width * 2, left.height * 2), Image.NEAREST).save(Path(folder) / f"left_{name.replace(' ', '_')}.png")
        print(name, "uncut:", left.getbbox())


for part in (paper, books, panels, slots, bars, ribbons, weather, stations, small_icons, controls):
    part()

if __name__ == "__main__":
    write()
    if "--check" in sys.argv:
        check(sys.argv[sys.argv.index("--check") + 1])
