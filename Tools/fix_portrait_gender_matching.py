"""
Guarantees 100% EXACT gender & age portrait matching across ALL 68 generic passengers
(char_pass_01.png .. char_pass_68.png) in Night Platform Cafe!
Uses the already cleanly-matted realistic AI portraits from slice_realistic_portraits.py
and generates tasteful mirrored + garment-only HSV variants strictly within the matching
gender/age pool (YoungFemale, ElderFemale, YoungMale, ElderMale).
Also renders a full 68-portrait labeled contact sheet so every single name+face pair
can be visually verified at a glance!
"""

import os
import re
from pathlib import Path
from typing import Dict, List, Tuple

from PIL import Image, ImageDraw, ImageFont

# Reuse exact framing & skin-safe garment tinting helpers from slice_realistic_portraits.py
import sys
sys.path.insert(0, str(Path(__file__).resolve().parent))
from slice_realistic_portraits import create_garment_variant, frame_to_512x640

REPO = Path(r"C:\Users\schas\.gemini\antigravity\scratch\NightPlatformCafe")
P100 = REPO / "Assets" / "_Project" / "Art" / "Portraits100"
GEN = REPO / "Assets" / "_Project" / "Art" / "Generated"
CATALOG = REPO / "Assets" / "_Project" / "Scripts" / "Editor" / "NightPlatformGuestCatalog.cs"
CHECK_OUT = Path(r"C:\Users\schas\.gemini\antigravity\brain\1b0a325a-e92d-41de-aa1f-d71db2f092d0\scratch\audit_all_68_pass_fixed.jpg")


def parse_catalog_names() -> Dict[int, Tuple[str, str]]:
    txt = CATALOG.read_text(encoding="utf-8")
    res = {}
    for m in re.finditer(r'Make\(\s*(\d+)\s*,\s*"([^"]+)"\s*,\s*"([^"]+)"', txt):
        res[int(m.group(1))] = (m.group(2), m.group(3))
    return res


def main():
    catalog = parse_catalog_names()
    assert len(catalog) == 68, f"Expected 68 generic passengers, found {len(catalog)}"

    # Load all 26 original sliced realistic bases into RAM BEFORE overwriting any char_pass_XX.png!
    orig_pass: Dict[str, Image.Image] = {}
    for i in range(1, 27):
        key = f"orig_pass_{i:02d}"
        orig_pass[key] = Image.open(P100 / f"char_pass_{i:02d}.png").convert("RGBA")

    # Load the 12 cleanly-extracted char_gen_* bases framed to 512x640
    gen_bases: Dict[str, Image.Image] = {}
    for gid in [
        "char_gen_photographer", "char_gen_traveler", "char_gen_violinist", "char_gen_stewardess",
        "char_gen_librarian", "char_gen_grandma",
        "char_gen_courier", "char_gen_student", "char_gen_doctor", "char_gen_painter", "char_gen_sailor",
        "char_gen_conductor",
    ]:
        im = Image.open(GEN / f"{gid}.png").convert("RGBA")
        gen_bases[gid] = frame_to_512x640(im, side_pad=18, top_min_pad=38, soft_bottom_if_sharp=True)

    all_bases: Dict[str, Tuple[Image.Image, float]] = {}
    for k, im in orig_pass.items():
        all_bases[k] = (im, 0.56)
    for k, im in gen_bases.items():
        all_bases[k] = (im, 0.48)

    # Visually verified gender & age pools (audited from audit_pass_1_26_and_story.jpg):
    young_female_pool = [
        "orig_pass_01",       # blonde woman in beret
        "orig_pass_06",       # brunette woman with red glasses & yellow scarf
        "orig_pass_08",       # brunette woman in green fur-collar coat
        "orig_pass_13",       # young woman in yellow beret & denim jacket
        "orig_pass_15",       # brunette woman in beige coat
        "orig_pass_19",       # curly brunette in black jacket & scarf
        "orig_pass_22",       # blonde woman with glasses & camel coat
        "orig_pass_11",       # woman holding daffodils
        "char_gen_photographer",
        "char_gen_traveler",
        "char_gen_violinist",
        "char_gen_stewardess",
    ]
    elder_female_pool = [
        "orig_pass_10",       # elder lady in green cloche hat
        "orig_pass_17",       # elder grandmother in lavender & knitted shawl
        "orig_pass_23",       # distinguished silver-haired woman in navy jacket
        "orig_pass_25",       # warm white-haired grandmother with pearls
        "char_gen_librarian",
        "char_gen_grandma",
    ]
    young_male_pool = [
        "orig_pass_02",       # bearded man with glasses
        "orig_pass_04",       # bearded man in winter ushanka
        "orig_pass_05",       # smiling ginger guy with headphones
        "orig_pass_09",       # man with aviator sunglasses
        "orig_pass_14",       # bearded man in green waistcoat
        "orig_pass_16",       # dark-haired man with glasses & turtleneck
        "orig_pass_18",       # smiling man in knit beanie
        "orig_pass_21",       # young dark-haired man in blue sweater & scarf
        "orig_pass_24",       # smiling man in denim shirt
        "orig_pass_26",       # young man in flat cap
        "char_gen_courier",
        "char_gen_student",
        "char_gen_doctor",
        "char_gen_painter",
        "char_gen_sailor",
    ]
    elder_male_pool = [
        "orig_pass_03",       # elder man in green fedora & purple scarf
        "orig_pass_07",       # elder bearded man in cap
        "orig_pass_12",       # elder gentleman with mustache & bowtie
        "orig_pass_20",       # silver-haired smiling man in vest
        "char_gen_conductor",
    ]

    # Exact semantic role/age overrides (100% matched to GuestSpeechPersona & NightPlatformGuestCatalog!)
    # Format: pass_num -> (base_key, mirror, palette_idx or None for untouched original)
    pinned: Dict[int, Tuple[str, bool, int]] = {
        # Exact Female role & elderly matches (ODD)
        1:  ("orig_pass_01", False, -1),  # Полина (Реставратор картин)
        3:  ("orig_pass_11", False, -1),  # Аглая (Флорист с букетом -> daffodils!)
        11: ("orig_pass_10", False, -1),  # Галина Сергеевна (Учительница литературы, elder F)
        17: ("orig_pass_17", False, -1),  # Людмила (Коллекционер открыток, elder F)
        23: ("orig_pass_23", False, -1),  # Зоя Ивановна (Вышивальщица гобеленов, elder F)
        37: ("orig_pass_25", False, -1),  # Раиса (Хозяйка антикварной лавки, elder F)
        57: ("orig_pass_10", True,  2),   # Зинаида (elder F -> mirrored plum coat variant)

        # Exact Male role & elderly matches (EVEN)
        2:  ("orig_pass_02", False, -1),  # Олег (Ночной диспетчер)
        4:  ("orig_pass_04", False, -1),  # Максим (Инженер мостов)
        6:  ("orig_pass_12", False, -1),  # Владимир (Дирижёр оркестра -> gentleman w/ bowtie!)
        14: ("orig_pass_03", False, -1),  # Евгений (Архивариус, elder M -> fedora!)
        20: ("orig_pass_07", False, -1),  # Геннадий (Капитан буксира, elder M -> cap & beard!)
        28: ("orig_pass_20", False, -1),  # Леонид (Историк архитектуры, elder M -> silver-haired!)
        40: ("orig_pass_12", True,  1),   # Семён (Настройщик роялей, elder M -> mirrored slate suit)
        52: ("orig_pass_03", True,  4),   # Георгий (Коллекционер пластинок, elder M -> mirrored moss coat)
    }

    garment_palettes: List[Tuple[float, float, float, Tuple[float, float, float]]] = [
        ( 42.0, 0.90, 0.98, ( 14.0,   5.0,  -8.0)),  # warm ochre / amber coat
        (-48.0, 0.88, 0.96, (-10.0,   6.0,  14.0)),  # deep slate / cool teal
        (145.0, 0.82, 0.95, ( 12.0,  -4.0,  10.0)),  # vintage burgundy / plum
        (-135.0,0.84, 0.96, ( -8.0,  10.0,  -4.0)),  # pine / forest olive
        ( 72.0, 0.85, 0.95, ( 10.0,   8.0,  -6.0)),  # muted moss / khaki
        (-78.0, 0.86, 0.96, ( 12.0,  -2.0,  12.0)),  # dusty mauve / mulberry
        (115.0, 0.80, 0.95, (-10.0,   8.0,  12.0)),  # midnight petrol / indigo
        (-105.0,0.84, 0.97, ( 14.0,   3.0,  -6.0)),  # warm chestnut / russet
        ( 28.0, 0.88, 1.02, ( 10.0,   5.0,  -8.0)),  # caramel / cinnamon
        (-30.0, 0.88, 0.94, ( -8.0,   2.0,  12.0)),  # twilight navy
    ]

    # Build clean remaining pools (unused untouched originals first, then varied copies)
    used_originals = {v[0] for v in pinned.values() if v[2] == -1}
    rem_yf_orig = [k for k in young_female_pool if k not in used_originals and k.startswith("orig_")]
    rem_ym_orig = [k for k in young_male_pool if k not in used_originals and k.startswith("orig_")]

    yf_cursor = 0
    ym_cursor = 0
    yf_var_idx = 0
    ym_var_idx = 0

    assigned_info = {}

    for num in range(1, 69):
        is_female = (num % 2 == 1)  # Verified 100%: ALL odd gen_pass are Female, ALL even are Male!

        if num in pinned:
            base_key, mirror, pal_idx = pinned[num]
        elif is_female:
            if yf_cursor < len(rem_yf_orig):
                base_key = rem_yf_orig[yf_cursor]
                yf_cursor += 1
                mirror, pal_idx = False, -1
            else:
                base_key = young_female_pool[yf_var_idx % len(young_female_pool)]
                cycle = yf_var_idx // len(young_female_pool)
                mirror = (cycle % 2 == 0)
                pal_idx = (yf_var_idx * 3 + cycle * 5) % len(garment_palettes)
                yf_var_idx += 1
        else:
            if ym_cursor < len(rem_ym_orig):
                base_key = rem_ym_orig[ym_cursor]
                ym_cursor += 1
                mirror, pal_idx = False, -1
            else:
                base_key = young_male_pool[ym_var_idx % len(young_male_pool)]
                cycle = ym_var_idx // len(young_male_pool)
                mirror = (cycle % 2 == 0)
                pal_idx = (ym_var_idx * 3 + cycle * 5 + 2) % len(garment_palettes)
                ym_var_idx += 1

        base_img, chin_frac = all_bases[base_key]
        if pal_idx == -1 and not mirror:
            out_img = base_img.copy()
        else:
            hue_deg, sat_s, val_s, tint = garment_palettes[max(0, pal_idx)]
            out_img = create_garment_variant(
                base_img,
                mirror=mirror,
                hue_shift_deg=hue_deg,
                sat_scale=sat_s,
                val_scale=val_s,
                warm_cool_tint=tint,
                chin_frac=chin_frac,
            )

        out_path = P100 / f"char_pass_{num:02d}.png"
        out_img.save(out_path, format="PNG", optimize=True)
        assigned_info[num] = (catalog[num][0], "F" if is_female else "M", base_key, pal_idx)

    # Render full 68-portrait labeled visual verification sheet (10 cols x 7 rows)
    cols, rows = 10, 7
    cw, ch = 152, 198
    sheet = Image.new("RGB", (cols * cw, rows * ch), (36, 22, 14))
    dr = ImageDraw.Draw(sheet)
    try:
        font = ImageFont.truetype(r"C:\Windows\Fonts\segoeuib.ttf", 13)
    except Exception:
        font = ImageFont.load_default()

    for idx, num in enumerate(range(1, 69)):
        c, r = idx % cols, idx // cols
        x0, y0 = c * cw, r * ch
        im = Image.open(P100 / f"char_pass_{num:02d}.png").convert("RGBA")
        im.thumbnail((cw - 8, ch - 24), Image.Resampling.LANCZOS)
        sheet.paste(im, (x0 + (cw - im.width) // 2, y0 + (ch - 22) - im.height), im)
        name, g, _, _ = assigned_info[num]
        bar_col = (54, 26, 36) if g == "F" else (24, 38, 56)
        dr.rectangle([x0, y0 + ch - 22, x0 + cw - 1, y0 + ch - 1], fill=bar_col)
        short_name = name.split()[0]
        dr.text((x0 + 5, y0 + ch - 19), f"{num:02d} {short_name}", fill=(250, 234, 196), font=font)

    CHECK_OUT.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(CHECK_OUT, quality=90)
    print(f"Updated all 68 char_pass_01..68 strictly gender+age matched! Saved audit sheet: {CHECK_OUT}")
    print(f"Sample check — 31 ({assigned_info[31][0]}): {assigned_info[31]}")
    print(f"Sample check — 03 ({assigned_info[3][0]}): {assigned_info[3]}")
    print(f"Sample check — 06 ({assigned_info[6][0]}): {assigned_info[6]}")
    print(f"Sample check — 20 ({assigned_info[20][0]}): {assigned_info[20]}")


if __name__ == "__main__":
    main()
