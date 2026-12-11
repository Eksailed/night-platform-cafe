"""
Generates the V3 Elevated 3/4-Perspective Café Interior Frame (1920x1080 RGBA)
with genuine architectural depth:
  - Upper (Unity y=0.546..0.905): Raised 3-arch mahogany railway station windows
    (18 sub-pixel-clean transparent glass panes + warm brass sconces + wainscoting + baseboard)
  - Middle (Unity y=0.305..0.546): Real 1-point 3D-perspective warm oak parquet floor,
    vintage burgundy-gold railway runner rug, ambient occlusion wall shadow, warm sconce
    light pools, and a built-in oak vinyl credenza against the far-right wainscoting wall
  - Bottom (Unity y=0.000..0.305): Elevated 3/4 oak barista workbench with brass corners

Also adds subtle grounded contact shadows beneath floor/counter props so tables,
bar stools, plants, heater, and pastry dome sit physically planted with zero floating.
"""

import math
import os
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

REPO = r"C:\Users\schas\.gemini\antigravity\scratch\NightPlatformCafe"
ART = os.path.join(REPO, "Assets", "_Project", "Art")
EXT = os.path.join(ART, "Exterior")
GEN = os.path.join(ART, "Generated")
PROPS = os.path.join(ART, "Props")
BRASS = os.path.join(ART, "UI", "Brass")
ICONS = os.path.join(ART, "UI", "Icons")
BRAIN = r"C:\Users\schas\.gemini\antigravity\brain\1b0a325a-e92d-41de-aa1f-d71db2f092d0"

W, H = 1920, 1080


def render_perspective_parquet_floor(width: int, y_top: int, y_bot: int, vp_y: float) -> Image.Image:
    """
    Renders a rich hand-painted 1-point perspective oak plank & herringbone-accent
    wooden café floor from y_top (back wall baseboard) to y_bot (bar counter lip),
    complete with warm sconce reflections, baseboard ambient occlusion, subtle ink
    plank outlines, and a vintage burgundy/gold woven runner rug under the window seating.
    """
    fh = y_bot - y_top
    yy, xx = np.mgrid[0:fh, 0:width].astype(np.float32)
    screen_y = y_top + yy
    # Perspective depth z proportional to 1 / (screen_y - vp_y)
    dy = np.maximum(screen_y - vp_y, 20.0)
    z = 360.0 / dy  # larger z = farther back near wall, smaller z = closer to bar
    # World X centered at width/2
    wx = (xx - width * 0.5) * (z / 1.45)
    wz = z * 5.2

    # Plank grid coordinates (staggered oak floorboards running toward the back wall!)
    plank_w = 138.0
    plank_l = 1.95
    col_idx = np.floor(wx / plank_w).astype(np.int32)
    stagger = ((col_idx * 73) % 100) * 0.01 * plank_l
    row_idx = np.floor((wz + stagger) / plank_l).astype(np.int32)

    u = (wx / plank_w) - np.floor(wx / plank_w)
    v = ((wz + stagger) / plank_l) - np.floor((wz + stagger) / plank_l)

    # Deterministic per-plank warm wood tone variation
    h_val = ((col_idx * 374761393 + row_idx * 668265263) ^ (col_idx * 1274126177)) & 0xFFFF
    tone = (h_val.astype(np.float32) / 65535.0) - 0.5  # -0.5 .. +0.5

    # Painterly wood grain along plank length
    grain = (
        np.sin(u * 26.0 + np.sin(wz * 3.5 + col_idx * 1.7) * 1.6) * 0.5
        + np.sin(u * 61.0 + wz * 1.8) * 0.25
        + np.sin((u * 13.0 + v * 4.0) * 2.1 + tone * 6.0) * 0.25
    )

    # Rich warm walnut-chestnut oak base (harmonizes with bg_cafe_unified.png)
    base_r = 96.0 + tone * 26.0 + grain * 7.5
    base_g = 62.0 + tone * 18.0 + grain * 5.2
    base_b = 38.0 + tone * 11.0 + grain * 3.4

    # Crisp perspective plank seams (dark ink-wood grooves, slightly thicker closer to camera)
    seam_u = np.minimum(u, 1.0 - u)
    seam_v = np.minimum(v, 1.0 - v)
    edge_x = np.clip(seam_u * 26.0, 0.0, 1.0)
    edge_z = np.clip(seam_v * 20.0, 0.0, 1.0)
    seam = np.minimum(edge_x, edge_z)
    # Warm highlight right beside seam for tactile wood bevel
    bevel = np.clip(1.0 - np.abs(seam_u - 0.05) * 28.0, 0.0, 1.0) * 0.14

    r = base_r * (0.42 + 0.58 * seam) + bevel * 38.0
    g = base_g * (0.42 + 0.58 * seam) + bevel * 24.0
    b = base_b * (0.42 + 0.58 * seam) + bevel * 14.0

    # Cozy Vintage Burgundy & Gold Woven Railway Runner Rug in the seating hall!
    # World bounds of rug: wx in [-780, 780], wz in [3.2, 8.0] (roughly middle-back of floor)
    t_norm = yy / max(1.0, fh - 1.0)  # 0 at back wall, 1 at bar counter lip
    rug_y0, rug_y1 = 0.16, 0.78
    # Perspective trapezoid for rug sides
    rug_half_w = 0.375 + 0.055 * t_norm
    nx = (xx / width) - 0.5
    in_rug = (t_norm >= rug_y0) & (t_norm <= rug_y1) & (np.abs(nx) <= rug_half_w)

    if np.any(in_rug):
        # Normalized rug U, V (0..1)
        ru = (nx + rug_half_w) / (2.0 * rug_half_w)
        rv = (t_norm - rug_y0) / (rug_y1 - rug_y0)
        border_dist = np.minimum(np.minimum(ru, 1.0 - ru) * 2.2, np.minimum(rv, 1.0 - rv))
        # Subtle woven textile texture
        weave = (np.sin(xx * 1.4) * np.sin(yy * 1.8)) * 4.0
        # Deep warm burgundy center + antique gold outer & inner geometric border
        is_gold_outer = (border_dist > 0.045) & (border_dist < 0.095)
        is_gold_inner = (border_dist > 0.135) & (border_dist < 0.160)
        is_dark_trim = border_dist <= 0.045
        # Subtle diamond damask pattern in center
        diam = np.abs(((ru * 18.0) % 1.0) - 0.5) + np.abs(((rv * 5.0) % 1.0) - 0.5)
        is_motif = (border_dist >= 0.175) & (np.abs(diam - 0.36) < 0.055)

        rug_r = np.full_like(r, 98.0) + weave
        rug_g = np.full_like(g, 32.0) + weave * 0.5
        rug_b = np.full_like(b, 34.0) + weave * 0.5

        rug_r = np.where(is_dark_trim, 56.0, rug_r)
        rug_g = np.where(is_dark_trim, 20.0, rug_g)
        rug_b = np.where(is_dark_trim, 22.0, rug_b)

        gold_mask = is_gold_outer | is_gold_inner
        rug_r = np.where(gold_mask, 166.0 + weave, rug_r)
        rug_g = np.where(gold_mask, 126.0 + weave * 0.8, rug_g)
        rug_b = np.where(gold_mask, 62.0 + weave * 0.4, rug_b)

        rug_r = np.where(is_motif, 122.0 + weave, rug_r)
        rug_g = np.where(is_motif, 46.0 + weave * 0.6, rug_g)
        rug_b = np.where(is_motif, 40.0 + weave * 0.5, rug_b)

        # Feather edges cleanly + drop subtle shadow under rug edges
        edge_a = np.clip(border_dist * 45.0, 0.0, 1.0)
        rug_blend = np.where(in_rug, 0.88 * edge_a, 0.0)
        r = r * (1.0 - rug_blend) + rug_r * rug_blend
        g = g * (1.0 - rug_blend) + rug_g * rug_blend
        b = b * (1.0 - rug_blend) + rug_b * rug_blend

    # Warm amber pools of light falling from the 3 arched windows & brass sconces onto the floor
    light_boost = np.zeros_like(r)
    for lx in (0.18, 0.50, 0.82):
        dx_l = (xx / width - lx) / 0.16
        dy_l = (t_norm - 0.38) / 0.52
        pool = np.exp(-(dx_l * dx_l + dy_l * dy_l) * 1.45)
        light_boost += pool * 0.24
    # Sconce warm bounce pools at x=0.335 and x=0.665 near back wall
    for sx in (0.335, 0.665):
        dx_s = (xx / width - sx) / 0.08
        dy_s = (t_norm - 0.10) / 0.32
        light_boost += np.exp(-(dx_s * dx_s + dy_s * dy_s) * 1.6) * 0.20

    r *= (1.0 + light_boost * 1.15)
    g *= (1.0 + light_boost * 0.96)
    b *= (1.0 + light_boost * 0.68)

    # Ambient occlusion shadow along back wall baseboard (top of floor) and front bar skirt (bottom)
    ao_back = 0.52 + 0.48 * np.clip(t_norm / 0.14, 0.0, 1.0)
    ao_front = 0.58 + 0.42 * np.clip((1.0 - t_norm) / 0.12, 0.0, 1.0)
    # Vignette gently at far left & right walls
    side_vign = 0.72 + 0.28 * np.clip(1.0 - (np.abs(nx) / 0.52) ** 3.2, 0.0, 1.0)
    ao = ao_back * ao_front * side_vign

    r = np.clip(r * ao, 0, 255).astype(np.uint8)
    g = np.clip(g * ao, 0, 255).astype(np.uint8)
    b = np.clip(b * ao, 0, 255).astype(np.uint8)
    a = np.full((fh, width), 255, dtype=np.uint8)

    floor_img = Image.fromarray(np.stack([r, g, b, a], axis=-1), "RGBA")
    return floor_img


def draw_oak_credenza(canvas: Image.Image, x0: int, y0: int, x1: int, y1: int):
    """
    Draws a charming grounded vintage walnut/oak side credenza against the far-right
    back wall so the Vinyl Player and Station Cat have a real physical surface!
    """
    overlay = Image.new("RGBA", canvas.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(overlay)

    # Soft grounded shadow on the parquet floor underneath the cabinet feet
    sh = Image.new("RGBA", canvas.size, (0, 0, 0, 0))
    sd = ImageDraw.Draw(sh)
    sd.ellipse([x0 - 10, y1 - 12, x1 + 10, y1 + 18], fill=(12, 7, 4, 155))
    sh = sh.filter(ImageFilter.GaussianBlur(7))
    canvas.alpha_composite(sh)

    # Tapered wooden feet
    foot_h = 16
    d.rectangle([x0 + 18, y1 - foot_h, x0 + 34, y1 + 2], fill=(48, 28, 16, 255), outline=(24, 14, 8, 255), width=2)
    d.rectangle([x1 - 34, y1 - foot_h, x1 - 18, y1 + 2], fill=(48, 28, 16, 255), outline=(24, 14, 8, 255), width=2)

    body_y1 = y1 - foot_h + 2
    top_h = 22

    # Main cabinet body
    d.rectangle([x0 + 6, y0 + top_h, x1 - 6, body_y1], fill=(76, 46, 26, 255), outline=(28, 16, 10, 255), width=3)

    # Two recessed paneled cabinet doors with brass knobs
    mid_x = (x0 + x1) // 2
    for dx0, dx1 in [(x0 + 18, mid_x - 6), (mid_x + 6, x1 - 18)]:
        d.rectangle([dx0, y0 + top_h + 10, dx1, body_y1 - 10], fill=(64, 38, 22, 255), outline=(34, 20, 12, 255), width=2)
        d.rectangle([dx0 + 5, y0 + top_h + 15, dx1 - 5, body_y1 - 15], outline=(112, 74, 42, 160), width=1)
    # Brass door pulls
    ky = (y0 + top_h + body_y1) // 2
    d.ellipse([mid_x - 20, ky - 5, mid_x - 10, ky + 5], fill=(218, 174, 86, 255), outline=(72, 46, 18, 255), width=1)
    d.ellipse([mid_x + 10, ky - 5, mid_x + 20, ky + 5], fill=(218, 174, 86, 255), outline=(72, 46, 18, 255), width=1)

    # Top overhanging oak tabletop seen in 3/4 perspective (trapezoid top face + beveled front edge)
    top_poly = [(x0 + 10, y0), (x1 - 10, y0), (x1 + 4, y0 + top_h - 6), (x0 - 4, y0 + top_h - 6)]
    d.polygon(top_poly, fill=(138, 92, 52, 255), outline=(36, 22, 12, 255))
    d.rectangle([x0 - 4, y0 + top_h - 6, x1 + 4, y0 + top_h + 3], fill=(96, 60, 32, 255), outline=(28, 16, 10, 255), width=2)
    # Specular wood highlight along front lip
    d.line([(x0, y0 + top_h - 5), (x1, y0 + top_h - 5)], fill=(198, 152, 98, 170), width=2)

    canvas.alpha_composite(overlay)


def add_contact_shadow_to_prop(prop_path: str, shadow_width_ratio: float = 0.78, shadow_height_px: int = 24, y_offset_from_bottom: int = 8, opacity: int = 135):
    """Adds a subtle grounded contact shadow underneath a prop's feet/base so it never looks pasted."""
    if not os.path.exists(prop_path):
        return
    im = Image.open(prop_path).convert("RGBA")
    pw, ph = im.size
    a = np.array(im)[:, :, 3]
    rows = np.where((a > 24).any(axis=1))[0]
    cols = np.where((a > 24).any(axis=0))[0]
    if len(rows) == 0 or len(cols) == 0:
        return

    bot_y = int(rows[-1])
    x_min, x_max = int(cols[0]), int(cols[-1])
    span = max(20, x_max - x_min)
    cx = (x_min + x_max) // 2
    rx = int(span * shadow_width_ratio * 0.5)
    ry = max(6, shadow_height_px // 2)
    cy = min(ph - ry - 2, bot_y - y_offset_from_bottom + ry // 2)

    # Create shadow underneath existing prop (only draw behind transparent/semi-transparent pixels!)
    sh = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
    sd = ImageDraw.Draw(sh)
    sd.ellipse([cx - rx, cy - ry, cx + rx, cy + ry], fill=(16, 9, 5, opacity))
    sh = sh.filter(ImageFilter.GaussianBlur(radius=max(4, ry // 2)))

    out = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
    out.alpha_composite(sh)
    out.alpha_composite(im)
    out.save(prop_path)


def build_v3_interior_frame():
    src_frame_path = os.path.join(EXT, "bg_cafe_interior_frame.png")
    src_unified_path = os.path.join(GEN, "bg_cafe_unified.png")

    # Always derive from the clean original cutout if we have a backup, otherwise save one first!
    backup_path = os.path.join(BRAIN, "scratch", "bg_cafe_interior_frame_v2_orig.png")
    os.makedirs(os.path.dirname(backup_path), exist_ok=True)
    if not os.path.exists(backup_path):
        Image.open(src_frame_path).save(backup_path)

    src = Image.open(backup_path).convert("RGBA")
    sw, sh = src.size  # 1344 x 756

    # Measure exact vertical bands in original 1344x756:
    #   - Top wall + 3 arched windows + sill + wainscoting: y = 0 .. 515
    #   - Foreground oak barista counter:                   y = 515 .. 756
    wall_crop = src.crop((0, 0, sw, 515))
    counter_crop = src.crop((0, 515, sw, sh))

    # Target 1920 x 1080 architectural bands (top-down pixels):
    #   0 .. 95    : Top ceiling header wood strip (sits behind Top HUD)
    #   82 .. 505  : Raised 3-arch railway windows + sconces + wainscoting (423px tall!)
    #                -> 18 transparent glass panes live cleanly at y = 172 .. 420 (Unity y = 0.611 .. 0.841)
    #   505 .. 752 : REAL 1-point perspective oak parquet FLOOR + burgundy runner rug (247px deep!)
    #                -> Unity y = 0.304 .. 0.532
    #   752 .. 1080: Elevated 3/4 oak barista workbench countertop with brass corners (328px tall!)
    #                -> Unity y = 0.000 .. 0.304
    WALL_TOP = 82
    FLOOR_TOP = 505
    COUNTER_TOP = 752

    canvas = Image.new("RGBA", (W, H), (0, 0, 0, 0))

    # 1. Top ceiling molding header (behind Top HUD y=0..113)
    top_strip = wall_crop.crop((0, 0, sw, 48)).resize((W, WALL_TOP + 12), Image.LANCZOS)
    canvas.alpha_composite(top_strip, (0, 0))

    # 2. Raised back wall with 3 arched transparent windows (preserving exact transparent alpha!)
    wall_resized = wall_crop.resize((W, FLOOR_TOP - WALL_TOP), Image.LANCZOS)
    canvas.alpha_composite(wall_resized, (0, WALL_TOP))

    # 3. Crisp mahogany baseboard molding along FLOOR_TOP separating wall from floor
    bd = ImageDraw.Draw(canvas)
    bd.rectangle([0, FLOOR_TOP - 14, W, FLOOR_TOP + 2], fill=(64, 38, 22, 255))
    bd.line([(0, FLOOR_TOP - 14), (W, FLOOR_TOP - 14)], fill=(134, 92, 54, 220), width=2)
    bd.line([(0, FLOOR_TOP - 12), (W, FLOOR_TOP - 12)], fill=(36, 20, 12, 220), width=2)
    bd.line([(0, FLOOR_TOP + 1), (W, FLOOR_TOP + 1)], fill=(22, 12, 6, 255), width=3)

    # 4. Real 3D-perspective warm oak parquet floor + woven runner rug!
    floor_img = render_perspective_parquet_floor(W, FLOOR_TOP + 2, COUNTER_TOP + 6, vp_y=320.0)
    canvas.alpha_composite(floor_img, (0, FLOOR_TOP + 2))

    # 5. Subtle converging left & right wooden wall side-columns (frames room depth!)
    side_ov = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    sd = ImageDraw.Draw(side_ov)
    # Left wall perspective baseboard corner
    sd.polygon([(0, FLOOR_TOP - 14), (44, FLOOR_TOP - 14), (0, COUNTER_TOP)], fill=(52, 30, 18, 220))
    sd.line([(44, FLOOR_TOP - 14), (0, COUNTER_TOP)], fill=(24, 14, 8, 240), width=3)
    # Right wall perspective baseboard corner
    sd.polygon([(W, FLOOR_TOP - 14), (W - 44, FLOOR_TOP - 14), (W, COUNTER_TOP)], fill=(52, 30, 18, 220))
    sd.line([(W - 44, FLOOR_TOP - 14), (W, COUNTER_TOP)], fill=(24, 14, 8, 240), width=3)
    canvas.alpha_composite(side_ov)

    # 6. Built-in oak side credenza against the far-right wainscoting wall (for Vinyl Player & Station Cat!)
    draw_oak_credenza(canvas, x0=1515, y0=462, x1=1868, y1=568)

    # 7. Grounded shadow lip just behind the oak barista counter
    bar_sh = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    bsd = ImageDraw.Draw(bar_sh)
    bsd.rectangle([0, COUNTER_TOP - 18, W, COUNTER_TOP + 10], fill=(16, 8, 4, 145))
    bar_sh = bar_sh.filter(ImageFilter.GaussianBlur(9))
    canvas.alpha_composite(bar_sh)

    # 8. Foreground elevated 3/4 oak barista countertop (with brass corners!)
    counter_resized = counter_crop.resize((W, H - COUNTER_TOP), Image.LANCZOS)
    canvas.alpha_composite(counter_resized, (0, COUNTER_TOP))

    # Verify glass cutout alpha is genuinely transparent!
    arr = np.array(canvas)
    glass_rows = np.where((arr[:, :, 3] < 128).any(axis=1))[0]
    print(f"V3 Interior Frame saved: {W}x{H}")
    print(f"  Transparent glass Y (top-down px): {glass_rows[0]}..{glass_rows[-1]}")
    print(f"  Transparent glass Unity Y anchors: {1.0 - glass_rows[-1]/H:.3f} .. {1.0 - glass_rows[0]/H:.3f}")
    print(f"  Parquet floor Unity Y anchors:     {1.0 - COUNTER_TOP/H:.3f} .. {1.0 - FLOOR_TOP/H:.3f}")
    print(f"  Barista counter Unity Y anchors:   0.000 .. {1.0 - COUNTER_TOP/H:.3f}")

    canvas.save(src_frame_path)

    # Also add grounded contact shadows to floor/counter props (idempotent via backup!)
    prop_shadow_specs = [
        ("prop_bar_stools.png", 0.86, 22, 6, 130),
        ("prop_cafe_tables.png", 0.88, 24, 6, 135),
        ("prop_plants.png", 0.84, 22, 6, 125),
        ("prop_heater_lamp.png", 0.72, 22, 6, 135),
        ("prop_pastry_case.png", 0.82, 20, 6, 120),
        ("prop_grinder_mk2.png", 0.76, 18, 5, 120),
    ]
    for fn, wr, hp, yoff, op in prop_shadow_specs:
        src_p = os.path.join(PROPS, fn)
        bk_p = os.path.join(BRAIN, "scratch", f"v2_orig_{fn}")
        if os.path.exists(src_p):
            if not os.path.exists(bk_p):
                Image.open(src_p).save(bk_p)
            else:
                Image.open(bk_p).save(src_p)
            add_contact_shadow_to_prop(src_p, wr, hp, yoff, op)

    return canvas


def render_verification_composite(frame_img: Image.Image):
    """Renders an exact 1:1 Unity-anchor composite preview with ALL 15 props + train + sunrise + 3 guests."""
    comp = Image.new("RGBA", (W, H), (22, 30, 56, 255))

    def paste_u(img, ax0, ay0, ax1, ay1, preserve_aspect=True, alpha=1.0):
        x0, x1 = int(ax0 * W), int(ax1 * W)
        y0, y1 = int((1.0 - ay1) * H), int((1.0 - ay0) * H)
        bw, bh = max(1, x1 - x0), max(1, y1 - y0)
        if preserve_aspect:
            iw, ih = img.size
            s = min(bw / iw, bh / ih)
            nw, nh = max(1, int(iw * s)), max(1, int(ih * s))
            r = img.resize((nw, nh), Image.LANCZOS)
            px, py = x0 + (bw - nw) // 2, y0 + (bh - nh) // 2
        else:
            r = img.resize((bw, bh), Image.LANCZOS)
            px, py = x0, y0
        if alpha < 1.0:
            cr, cg, cb, ca = r.split()
            ca = ca.point(lambda v: int(v * alpha))
            r = Image.merge("RGBA", (cr, cg, cb, ca))
        comp.alpha_composite(r, (px, py))

    # 1. Exterior world behind raised window (Unity y = 0.58..0.92)
    sky = Image.new("RGBA", (W, int(H * 0.45)), (0, 0, 0, 255))
    sd = ImageDraw.Draw(sky)
    for y in range(sky.height):
        t = y / max(1, sky.height - 1)
        # Warm twilight-to-dawn sky gradient
        sr = int(42 + 168 * (t ** 1.3))
        sg = int(48 + 112 * (t ** 1.2))
        sb = int(88 + 40 * (1 - t))
        sd.line([(0, y), (W, y)], fill=(sr, sg, sb, 255))
    comp.alpha_composite(sky, (0, 0))

    paste_u(Image.open(os.path.join(EXT, "ext_platform_layer.png")).convert("RGBA"), 0.0, 0.58, 1.0, 0.89, False)
    paste_u(Image.open(os.path.join(EXT, "ext_train_express.png")).convert("RGBA"), 0.08, 0.62, 0.96, 0.77, True)
    paste_u(Image.open(os.path.join(EXT, "ext_pedestrian_1.png")).convert("RGBA"), 0.44, 0.61, 0.50, 0.75, True)

    # 2. V3 Elevated 3/4 Café Interior Frame!
    comp.alpha_composite(frame_img, (0, 0))

    # 3. ALL 15 Props placed at exact grounded Unity anchors!
    # Curtains & Fairy lights along raised windows
    paste_u(Image.open(os.path.join(PROPS, "prop_curtains_left.png")).convert("RGBA"), 0.00, 0.535, 0.095, 0.90, True)
    paste_u(Image.open(os.path.join(PROPS, "prop_curtains_right.png")).convert("RGBA"), 0.905, 0.535, 1.00, 0.90, True)
    paste_u(Image.open(os.path.join(PROPS, "prop_fairy_lights.png")).convert("RGBA"), 0.04, 0.815, 0.96, 0.905, False)
    # Wall-mounted on wood pillars & upper right window
    paste_u(Image.open(os.path.join(PROPS, "prop_chalkboard_menu.png")).convert("RGBA"), 0.292, 0.635, 0.378, 0.825, True)
    paste_u(Image.open(os.path.join(PROPS, "prop_bookshelf.png")).convert("RGBA"), 0.622, 0.635, 0.708, 0.825, True)
    paste_u(Image.open(os.path.join(PROPS, "prop_neon_sign.png")).convert("RGBA"), 0.76, 0.76, 0.905, 0.855, True)

    # FLOOR-GROUNDED Props (standing solidly on the 3D oak parquet floor!)
    paste_u(Image.open(os.path.join(PROPS, "prop_plants.png")).convert("RGBA"), 0.045, 0.445, 0.165, 0.595, True)
    paste_u(Image.open(os.path.join(PROPS, "prop_cafe_tables.png")).convert("RGBA"), 0.53, 0.425, 0.80, 0.605, True)
    paste_u(Image.open(os.path.join(PROPS, "prop_bar_stools.png")).convert("RGBA"), 0.17, 0.325, 0.45, 0.485, True)
    paste_u(Image.open(os.path.join(PROPS, "prop_heater_lamp.png")).convert("RGBA"), 0.90, 0.335, 0.99, 0.565, True)

    # CREDENZA-GROUNDED Props (sitting on top of the right oak credenza!)
    paste_u(Image.open(os.path.join(PROPS, "prop_vinyl_player.png")).convert("RGBA"), 0.812, 0.548, 0.935, 0.665, True)
    paste_u(Image.open(os.path.join(GEN, "cat_windowsill.png")).convert("RGBA"), 0.90, 0.555, 0.975, 0.675, True)

    # COUNTERTOP-GROUNDED Equipment Props (sitting solidly ON the oak barista counter!)
    paste_u(Image.open(os.path.join(PROPS, "prop_grinder_mk2.png")).convert("RGBA"), 0.145, 0.215, 0.225, 0.375, True)
    paste_u(Image.open(os.path.join(PROPS, "prop_steamer_mk2.png")).convert("RGBA"), 0.005, 0.075, 0.085, 0.265, True)
    paste_u(Image.open(os.path.join(PROPS, "prop_pastry_case.png")).convert("RGBA"), 0.535, 0.235, 0.640, 0.380, True)

    # Espresso Machine + Top HUD bar for framing check
    paste_u(Image.open(os.path.join(GEN, "prop_brass_espresso.png")).convert("RGBA"), 0.015, 0.035, 0.185, 0.395, True)
    paste_u(Image.open(os.path.join(BRASS, "ui_wood_header.png")).convert("RGBA"), 0.0, 0.895, 1.0, 1.0, False)

    out_path = os.path.join(BRAIN, "v3_perspective_check.jpg")
    comp.convert("RGB").save(out_path, quality=92)
    print(f"Verification composite saved to: {out_path}")


if __name__ == "__main__":
    frame = build_v3_interior_frame()
    render_verification_composite(frame)
