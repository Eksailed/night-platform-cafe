"""
V5 Realistic Art & Cutout Pipeline for Night Platform Cafe:
1. Re-extracts the 6 original story portraits (char_stranger, char_matvey, char_vera,
   char_alina, char_ilya, char_daniil) from clean studio-navy JPGs with zero coat holes.
2. Extracts the new AI-generated realistic potted plants (prop_plants.png) and
   hammered copper/brass milk steamer + frothing pitcher (prop_steamer_mk2.png).
3. Renders 4x-supersampled painterly-realistic prop_grinder_mk2.png and prop_pastry_case.png
   matching the warm vintage metallic & wood realism of prop_brass_espresso.png.
4. Builds two inspection/comparison sheets:
   - v5_story6_and_props_check.jpg (all 6 fixed story portraits + all 4 new realistic props)
   - v5_counter_arrangement_options.jpg (3 concrete counter layout options for user choice)
"""

import math
import os
import random
from collections import deque

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont
from scipy import ndimage

REPO = r"C:\Users\schas\.gemini\antigravity\scratch\NightPlatformCafe"
BRAIN = r"C:\Users\schas\.gemini\antigravity\brain\1b0a325a-e92d-41de-aa1f-d71db2f092d0"
GEN_DIR = os.path.join(REPO, "Assets", "_Project", "Art", "Generated")
PROPS_DIR = os.path.join(REPO, "Assets", "_Project", "Art", "Props")
BRASS_DIR = os.path.join(REPO, "Assets", "_Project", "Art", "UI", "Brass")
EXT_DIR = os.path.join(REPO, "Assets", "_Project", "Art", "Exterior")
ICONS_DIR = os.path.join(REPO, "Assets", "_Project", "Art", "UI", "Icons")


# ---------------------------------------------------------------------------
# 1. Surgical Studio-Navy Portrait Cutout (Zero Coat Holes!)
# ---------------------------------------------------------------------------
def extract_studio_navy_portrait(jpg_path: str, out_png: str) -> dict:
    im = Image.open(jpg_path).convert("RGB")
    arr = np.array(im, dtype=np.float32)
    h, w, _ = arr.shape

    # Sample top & upper-side borders for true studio navy backdrop color
    top_strip = arr[:14, :, :].reshape(-1, 3)
    left_strip = arr[: int(h * 0.45), :12, :].reshape(-1, 3)
    right_strip = arr[: int(h * 0.45), -12:, :].reshape(-1, 3)
    samples = np.concatenate([top_strip, left_strip, right_strip], axis=0)
    bg_rgb = np.median(samples, axis=0)  # e.g. [18, 21, 38]

    # Distance to studio backdrop + chroma guard: studio navy always has B > R + 6
    diff = arr - bg_rgb[None, None, :]
    dist = np.sqrt(np.sum(diff * diff, axis=2))
    blue_excess = arr[:, :, 2] - arr[:, :, 0]
    bg_blue_excess = float(bg_rgb[2] - bg_rgb[0])

    # Strict candidate mask: close to studio navy AND shares its cool blue cast
    cand = (dist <= 20.0) & (blue_excess >= max(5.0, bg_blue_excess - 11.0))

    # Label 4-connected background components and keep ONLY those touching top/left/right
    # (NEVER seed from bottom center where dark coats touch the bottom border!)
    lbl, _ = ndimage.label(cand)
    border_labels = set(np.unique(lbl[0, :])) | set(np.unique(lbl[:, 0])) | set(np.unique(lbl[:, -1]))
    border_labels.discard(0)
    bg_mask = np.isin(lbl, list(border_labels))

    # Fill EVERY interior hole so dark lapels, buttons, scarves, hair never turn transparent
    fg_mask = ~bg_mask
    fg_mask = ndimage.binary_fill_holes(fg_mask)

    # Smooth 1-2px anti-aliased edge + color decontamination against bg_rgb
    # Slightly erode core foreground and compute smooth alpha in a 2.5px band
    fg_u8 = fg_mask.astype(np.uint8)
    dist_out = ndimage.distance_transform_edt(~fg_mask)
    dist_in = ndimage.distance_transform_edt(fg_mask)

    # Soft feather right on the boundary (0.0 at dist_out >= 1.2, 1.0 at dist_in >= 1.5)
    alpha = np.clip((dist_in - dist_out + 0.8) / 2.2, 0.0, 1.0)
    # Gently soften pixels in the immediate edge halo where color still blends with bg_rgb
    edge_band = (dist_in > 0) & (dist_in <= 3.0)
    edge_dist_bg = np.clip((dist - 10.0) / 24.0, 0.0, 1.0)
    alpha = np.where(edge_band, np.minimum(alpha, np.maximum(edge_dist_bg, (dist_in - 0.5) / 2.5)), alpha)
    alpha = np.where(dist_in >= 3.0, 1.0, alpha)
    alpha = np.where(dist_out >= 1.5, 0.0, alpha)

    # Decontaminate edge pixels from dark blue backdrop spill
    rgb = arr.copy()
    decontam = (alpha > 0.03) & (alpha < 0.96)
    a_safe = np.maximum(alpha, 0.22)
    for c in range(3):
        unmixed = (rgb[:, :, c] - (1.0 - alpha) * bg_rgb[c]) / a_safe
        rgb[:, :, c] = np.where(decontam, np.clip(unmixed, 0.0, 255.0), rgb[:, :, c])

    # Subtle bottom-edge painter's fade ONLY in the bottom 4px so coat base blends into nameplate cleanly
    rgba = np.zeros((h, w, 4), dtype=np.uint8)
    rgba[:, :, :3] = np.clip(rgb, 0, 255).astype(np.uint8)
    rgba[:, :, 3] = np.clip(alpha * 255.0, 0, 255).astype(np.uint8)

    out_img = Image.fromarray(rgba, "RGBA")
    out_img.save(out_png, optimize=True)

    # Verify zero interior holes
    a_check = rgba[:, :, 3]
    trans = a_check < 20
    l2, _ = ndimage.label(trans)
    bl2 = set(np.unique(l2[0, :])) | set(np.unique(l2[:, 0])) | set(np.unique(l2[:, -1]))
    bl2.discard(0)
    holes = int(np.sum(trans & (~np.isin(l2, list(bl2)))))
    return {"file": os.path.basename(out_png), "size": f"{w}x{h}", "bg_rgb": bg_rgb.astype(int).tolist(), "interior_holes": holes}


# ---------------------------------------------------------------------------
# 2. Surgical Warm-Cream AI Prop Cutout (Plants & Milk Steamer)
# ---------------------------------------------------------------------------
def extract_cream_prop(
    jpg_path: str,
    out_png: str,
    target_w: int,
    target_h: int,
    allow_interior_pockets_y_max: float = 0.0,
    pocket_min_area: int = 35,
    pocket_max_area: int = 25000,
    pad_frac: float = 0.04,
):
    im = Image.open(jpg_path).convert("RGB")
    arr = np.array(im, dtype=np.float32)
    h, w, _ = arr.shape

    # Sample corners for exact warm cream background (#F2E8D5)
    corners = np.concatenate([
        arr[:24, :24].reshape(-1, 3),
        arr[:24, -24:].reshape(-1, 3),
        arr[-24:, :24].reshape(-1, 3),
        arr[-24:, -24:].reshape(-1, 3),
    ], axis=0)
    bg_rgb = np.median(corners, axis=0)

    diff = arr - bg_rgb[None, None, :]
    dist = np.sqrt(np.sum(diff * diff, axis=2))
    # Also detect soft cast shadows on the cream floor (slightly darker neutral warm gray near bottom)
    lum = 0.299 * arr[:, :, 0] + 0.587 * arr[:, :, 1] + 0.114 * arr[:, :, 2]
    bg_lum = float(0.299 * bg_rgb[0] + 0.587 * bg_rgb[1] + 0.114 * bg_rgb[2])
    sat = np.max(arr, axis=2) - np.min(arr, axis=2)

    # Soft backdrop candidate: close to cream, OR pale neutral studio floor shadow near base
    # (catches soft light-gray/beige cast shadows on #F2E8D5 so zero light halo remains on dark wood!)
    cand = (dist <= 24.0) | ((dist <= 62.0) & (lum > bg_lum - 58.0) & (sat < 38.0))

    lbl, _ = ndimage.label(cand)
    border_labels = (
        set(np.unique(lbl[0, :]))
        | set(np.unique(lbl[-1, :]))
        | set(np.unique(lbl[:, 0]))
        | set(np.unique(lbl[:, -1]))
    )
    border_labels.discard(0)
    bg_mask = np.isin(lbl, list(border_labels))

    # Optional: cut out enclosed cream background pockets ONLY in upper foliage / between wand & boiler
    if allow_interior_pockets_y_max > 0.0:
        y_cut = int(h * allow_interior_pockets_y_max)
        strict_cream = (dist <= 16.5) & (lum >= bg_lum - 16.0) & (sat <= 32.0)
        strict_cream[y_cut:, :] = False
        plbl, pn = ndimage.label(strict_cream & (~bg_mask))
        if pn > 0:
            sizes = ndimage.sum(strict_cream & (~bg_mask), plbl, range(1, pn + 1))
            for idx, sz in enumerate(sizes, start=1):
                if pocket_min_area <= sz <= pocket_max_area:
                    bg_mask |= (plbl == idx)

    fg_mask = ~bg_mask

    # Soft alpha matte + cream fringe decontamination
    dist_in = ndimage.distance_transform_edt(fg_mask)
    dist_out = ndimage.distance_transform_edt(~fg_mask)
    alpha = np.clip((dist_in - dist_out + 0.7) / 2.2, 0.0, 1.0)

    # Extra feathering where edge pixels are close to cream
    edge_band = (dist_in > 0) & (dist_in <= 3.5)
    color_alpha = np.clip((dist - 12.0) / 26.0, 0.0, 1.0)
    alpha = np.where(edge_band, np.minimum(alpha, np.maximum(color_alpha, (dist_in - 0.6) / 3.0)), alpha)
    alpha = np.where(dist_in >= 3.5, 1.0, alpha)
    alpha = np.where(dist_out >= 1.5, 0.0, alpha)

    # Unmix cream halo from anti-aliased edge
    rgb = arr.copy()
    decontam = (alpha > 0.03) & (alpha < 0.96)
    a_safe = np.maximum(alpha, 0.25)
    for c in range(3):
        unmixed = (rgb[:, :, c] - (1.0 - alpha) * bg_rgb[c]) / a_safe
        rgb[:, :, c] = np.where(decontam, np.clip(unmixed, 0.0, 255.0), rgb[:, :, c])

    # Warm café color grading (slight amber warmth so props sit naturally in our cozy night lighting)
    rgb[:, :, 0] = np.clip(rgb[:, :, 0] * 1.01, 0, 255)
    rgb[:, :, 1] = np.clip(rgb[:, :, 1] * 0.99, 0, 255)
    rgb[:, :, 2] = np.clip(rgb[:, :, 2] * 0.94, 0, 255)

    rgba = np.zeros((h, w, 4), dtype=np.uint8)
    rgba[:, :, :3] = rgb.astype(np.uint8)
    rgba[:, :, 3] = np.clip(alpha * 255.0, 0, 255).astype(np.uint8)

    # Tight crop to non-zero foreground bbox & fit neatly into target canvas with subtle grounded shadow
    ys, xs = np.where(rgba[:, :, 3] > 18)
    y0, y1 = int(ys.min()), int(ys.max()) + 1
    x0, x1 = int(xs.min()), int(xs.max()) + 1
    cropped = Image.fromarray(rgba[y0:y1, x0:x1], "RGBA")

    canvas = Image.new("RGBA", (target_w, target_h), (0, 0, 0, 0))
    usable_w = int(target_w * (1.0 - 2 * pad_frac))
    usable_h = int(target_h * (1.0 - 2 * pad_frac))
    scale = min(usable_w / cropped.width, usable_h / cropped.height)
    nw = max(1, int(round(cropped.width * scale)))
    nh = max(1, int(round(cropped.height * scale)))
    resized = cropped.resize((nw, nh), Image.Resampling.LANCZOS)

    px = (target_w - nw) // 2
    py = target_h - nh - int(target_h * 0.04)

    # Soft grounded contact shadow underneath base
    sh = Image.new("RGBA", (target_w, target_h), (0, 0, 0, 0))
    sd = ImageDraw.Draw(sh)
    sh_y = py + nh - int(target_h * 0.03)
    sd.ellipse([px + int(nw * 0.08), sh_y - 10, px + int(nw * 0.92), sh_y + 16], fill=(16, 8, 4, 115))
    sh = sh.filter(ImageFilter.GaussianBlur(radius=9))
    canvas.alpha_composite(sh)
    canvas.alpha_composite(resized, (px, py))
    canvas.save(out_png, optimize=True)
    return {"file": os.path.basename(out_png), "size": f"{target_w}x{target_h}"}


# ---------------------------------------------------------------------------
# 3. 4x Supersampled Painterly-Realistic Antique Coffee Grinder (prop_grinder_mk2.png)
# ---------------------------------------------------------------------------
def _wood_texture(w: int, h: int, base_rgb=(98, 56, 30), seed=42) -> np.ndarray:
    rng = np.random.default_rng(seed)
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    grain = (
        np.sin(yy * 0.14 + np.sin(xx * 0.035) * 2.2) * 0.55
        + np.sin(yy * 0.42 + np.cos(xx * 0.08) * 1.4) * 0.25
        + rng.normal(0, 0.12, (h, w))
    )
    # Horizontal vignette for 3D cylindrical/box shading + warm left key light
    lx = (xx / max(1, w - 1)) * 2.0 - 1.0
    ly = (yy / max(1, h - 1)) * 2.0 - 1.0
    shade = 0.88 - 0.26 * lx - 0.14 * ly - 0.12 * (lx * lx)
    out = np.zeros((h, w, 3), dtype=np.float32)
    for c in range(3):
        out[:, :, c] = base_rgb[c] * (shade + grain * 0.09)
    return np.clip(out, 0, 255).astype(np.uint8)


def _brass_cyl_gradient(w: int, h: int, horizontal=True) -> np.ndarray:
    """Rich antique brushed brass metallic reflection with warm café key light."""
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    u = xx / max(1, w - 1) if horizontal else yy / max(1, h - 1)
    v = yy / max(1, h - 1) if horizontal else xx / max(1, w - 1)
    # Metallic multi-band specular reflection (dark patina -> bright warm gold -> specular -> bronze shadow)
    stops_x = np.array([0.00, 0.12, 0.28, 0.42, 0.58, 0.78, 0.92, 1.00])
    stops_r = np.array([92,   178,  248,  218,  164,  112,  148,  78], dtype=np.float32)
    stops_g = np.array([62,   132,  206,  168,  116,  76,   106,  52], dtype=np.float32)
    stops_b = np.array([26,   58,   114,  76,   44,   28,   46,   20], dtype=np.float32)
    r = np.interp(u, stops_x, stops_r)
    g = np.interp(u, stops_x, stops_g)
    b = np.interp(u, stops_x, stops_b)
    # Subtle brushed horizontal micro-lines + vertical curvature darkening
    brush = np.sin(v * h * 0.85) * 4.5 + np.sin(v * h * 2.3) * 2.0
    vert_shade = 1.02 - 0.16 * ((v - 0.38) ** 2)
    out = np.stack([r * vert_shade + brush, g * vert_shade + brush * 0.8, b * vert_shade + brush * 0.4], axis=2)
    return np.clip(out, 0, 255).astype(np.uint8)


def render_realistic_grinder(out_png: str):
    """Render 1024x1280 -> 512x640 painterly-realistic antique walnut & brass coffee burr mill."""
    W, H = 1024, 1280
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)

    # 1. Soft grounded contact shadow
    sh = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    sd = ImageDraw.Draw(sh)
    sd.ellipse([155, 1085, 870, 1185], fill=(14, 7, 3, 155))
    sh = sh.filter(ImageFilter.GaussianBlur(24))
    img.alpha_composite(sh)

    # 2. Stepped turned walnut plinth base
    base_tex = Image.fromarray(_wood_texture(660, 90, (72, 38, 20), seed=11)).convert("RGBA")
    base_mask = Image.new("L", (660, 90), 0)
    ImageDraw.Draw(base_mask).rounded_rectangle([0, 0, 659, 89], radius=16, fill=255)
    img.paste(base_tex, (182, 1055), base_mask)
    d.rounded_rectangle([182, 1055, 841, 1144], radius=16, outline=(42, 20, 10, 240), width=4)
    d.line([(204, 1062), (820, 1062)], fill=(158, 108, 62, 145), width=4)

    # 3. Main walnut wood body box (with rich woodgrain, bevels, corner brass plates & drawer)
    bx0, by0, bx1, by1 = 224, 650, 800, 1066
    bw, bh = bx1 - bx0, by1 - by0
    body_tex = Image.fromarray(_wood_texture(bw, bh, (108, 60, 32), seed=23)).convert("RGBA")
    body_mask = Image.new("L", (bw, bh), 0)
    ImageDraw.Draw(body_mask).rounded_rectangle([0, 0, bw - 1, bh - 1], radius=12, fill=255)
    img.paste(body_tex, (bx0, by0), body_mask)
    d.rounded_rectangle([bx0, by0, bx1, by1], radius=12, outline=(46, 22, 10, 245), width=5)

    # Recessed front bevel frame
    d.rounded_rectangle([bx0 + 22, by0 + 24, bx1 - 22, by1 - 24], radius=8, outline=(58, 28, 14, 210), width=4)
    d.line([(bx0 + 24, by0 + 26), (bx1 - 24, by0 + 26)], fill=(166, 112, 66, 130), width=3)

    # Brass corner reinforcement brackets with rivets
    brass_small = Image.fromarray(_brass_cyl_gradient(54, 54)).convert("RGBA")
    for cx, cy in [(bx0, by0), (bx1 - 54, by0), (bx0, by1 - 54), (bx1 - 54, by1 - 54)]:
        bm = Image.new("L", (54, 54), 0)
        ImageDraw.Draw(bm).rounded_rectangle([0, 0, 53, 53], radius=8, fill=255)
        img.paste(brass_small, (cx, cy), bm)
        d.rounded_rectangle([cx, cy, cx + 53, cy + 53], radius=8, outline=(72, 46, 16, 230), width=3)
        # Rivet
        d.ellipse([cx + 18, cy + 18, cx + 34, cy + 34], fill=(238, 198, 112, 255), outline=(82, 52, 18, 255), width=2)

    # Coffee grounds drawer inset
    dx0, dy0, dx1, dy1 = bx0 + 54, by0 + 135, bx1 - 54, by1 - 52
    d.rounded_rectangle([dx0 - 6, dy0 - 6, dx1 + 6, dy1 + 6], radius=10, fill=(38, 18, 9, 255))
    dr_tex = Image.fromarray(_wood_texture(dx1 - dx0, dy1 - dy0, (124, 70, 38), seed=37)).convert("RGBA")
    dr_mask = Image.new("L", (dx1 - dx0, dy1 - dy0), 0)
    ImageDraw.Draw(dr_mask).rounded_rectangle([0, 0, dx1 - dx0 - 1, dy1 - dy0 - 1], radius=8, fill=255)
    img.paste(dr_tex, (dx0, dy0), dr_mask)
    d.rounded_rectangle([dx0, dy0, dx1, dy1], radius=8, outline=(172, 118, 68, 150), width=3)

    # Brass engraved plaque + turned brass drawer knob
    px0, py0, px1, py1 = 412, by0 + 42, 612, by0 + 108
    plaque = Image.fromarray(_brass_cyl_gradient(px1 - px0, py1 - py0)).convert("RGBA")
    pm = Image.new("L", (px1 - px0, py1 - py0), 0)
    ImageDraw.Draw(pm).rounded_rectangle([0, 0, px1 - px0 - 1, py1 - py0 - 1], radius=12, fill=255)
    img.paste(plaque, (px0, py0), pm)
    d.rounded_rectangle([px0, py0, px1, py1], radius=12, outline=(74, 48, 18, 240), width=3)
    d.rounded_rectangle([px0 + 8, py0 + 8, px1 - 8, py1 - 8], radius=8, outline=(105, 72, 26, 175), width=2)
    # Drawer knob with cast shadow
    kx, ky = (dx0 + dx1) // 2, (dy0 + dy1) // 2 + 4
    d.ellipse([kx - 36, ky - 28, kx + 42, ky + 46], fill=(24, 11, 5, 130))
    d.ellipse([kx - 36, ky - 36, kx + 36, ky + 36], fill=(146, 102, 42, 255), outline=(66, 40, 14, 255), width=4)
    d.ellipse([kx - 28, ky - 28, kx + 26, ky + 26], fill=(214, 166, 78, 255))
    d.ellipse([kx - 20, ky - 22, kx + 8, ky + 6], fill=(252, 232, 168, 235))

    # 4. Moulded upper walnut crown cornice
    cr_tex = Image.fromarray(_wood_texture(644, 58, (92, 50, 26), seed=55)).convert("RGBA")
    cr_m = Image.new("L", (644, 58), 0)
    ImageDraw.Draw(cr_m).rounded_rectangle([0, 0, 643, 57], radius=14, fill=255)
    img.paste(cr_tex, (190, 606), cr_m)
    d.rounded_rectangle([190, 606, 833, 663], radius=14, outline=(44, 22, 10, 245), width=4)
    d.line([(212, 614), (812, 614)], fill=(176, 122, 72, 160), width=4)

    # 5. Stepped antique brass burr dome collar
    def paste_brass_rect(x0, y0, x1, y1, rad=14):
        bw2, bh2 = x1 - x0, y1 - y0
        bt = Image.fromarray(_brass_cyl_gradient(bw2, bh2)).convert("RGBA")
        bm2 = Image.new("L", (bw2, bh2), 0)
        ImageDraw.Draw(bm2).rounded_rectangle([0, 0, bw2 - 1, bh2 - 1], radius=rad, fill=255)
        img.paste(bt, (x0, y0), bm2)
        d.rounded_rectangle([x0, y0, x1, y1], radius=rad, outline=(72, 46, 16, 240), width=4)

    paste_brass_rect(318, 560, 706, 612, rad=16)
    paste_brass_rect(354, 514, 670, 568, rad=18)

    # 6. Faceted Crystal Glass Hopper filled with 3D-shaded glossy dark roasted coffee beans!
    # Hopper trapezoid polygon
    hop_poly = [(316, 286), (708, 286), (656, 522), (368, 522)]
    hop_mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(hop_mask).polygon(hop_poly, fill=255)
    # Dark roasted bean bed inside glass
    bean_layer = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    bd = ImageDraw.Draw(bean_layer)
    bd.polygon([(324, 326), (700, 326), (652, 520), (372, 520)], fill=(38, 20, 11, 255))

    rng = random.Random(1912)
    # Layered realistic coffee beans (back-to-front, rich espresso roast tones + crease + oil specular)
    for row_y in range(336, 514, 17):
        t = (row_y - 286) / (522 - 286)
        half_w = int(186 - t * 44)
        for _ in range(16):
            bx = 512 + rng.randint(-half_w, half_w)
            by = row_y + rng.randint(-8, 8)
            rx = rng.randint(15, 22)
            ry = rng.randint(10, 15)
            ang = rng.uniform(0, 180)
            tone = rng.uniform(0.75, 1.22)
            col_dark = (int(44 * tone), int(23 * tone), int(12 * tone), 255)
            col_mid = (int(86 * tone), int(48 * tone), int(25 * tone), 255)
            col_hi = (int(156 * tone), int(102 * tone), int(62 * tone), 215)

            b_im = Image.new("RGBA", (rx * 3, ry * 3), (0, 0, 0, 0))
            bdr = ImageDraw.Draw(b_im)
            cx0, cy0 = b_im.width // 2, b_im.height // 2
            bdr.ellipse([cx0 - rx, cy0 - ry, cx0 + rx, cy0 + ry], fill=col_dark, outline=(24, 11, 5, 255), width=2)
            bdr.ellipse([cx0 - rx + 3, cy0 - ry + 2, cx0 + rx - 4, cy0 + ry - 3], fill=col_mid)
            # Center roast cleft
            bdr.arc([cx0 - rx + 4, cy0 - 5, cx0 + rx - 4, cy0 + 8], 190, 350, fill=(24, 11, 6, 230), width=3)
            # Roasted bean oil sheen
            bdr.ellipse([cx0 - rx + 6, cy0 - ry + 4, cx0 + 2, cy0 - 1], fill=col_hi)
            b_rot = b_im.rotate(ang, resample=Image.Resampling.BICUBIC, expand=True)
            bean_layer.alpha_composite(b_rot, (bx - b_rot.width // 2, by - b_rot.height // 2))

    # Mask beans strictly inside the glass hopper
    bean_clipped = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    bean_clipped.paste(bean_layer, (0, 0), hop_mask)
    img.alpha_composite(bean_clipped)

    # Glass walls specular reflection & faceted ribs
    glass = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    gd = ImageDraw.Draw(glass)
    # Soft warm glass tint & Fresnel left/right edge glow
    gd.polygon([(320, 290), (376, 290), (412, 518), (372, 518)], fill=(255, 244, 218, 92))
    gd.polygon([(386, 290), (408, 290), (434, 518), (418, 518)], fill=(255, 248, 228, 55))
    gd.polygon([(644, 290), (696, 290), (648, 518), (618, 518)], fill=(255, 232, 186, 65))
    # Subtle glass facets
    for fx0, fx1 in [(440, 456), (512, 512), (584, 568)]:
        gd.line([(fx0, 292), (fx1, 518)], fill=(255, 244, 216, 48), width=3)
    glass = glass.filter(ImageFilter.GaussianBlur(2.2))
    img.alpha_composite(glass)

    # Hopper glass outline & brass top rim collar
    d.polygon(hop_poly, outline=(232, 214, 178, 210), width=5)
    paste_brass_rect(298, 260, 726, 296, rad=16)

    # 7. Ornate Curved Brass Crank Arm + Center Finial + Turned Walnut Handle!
    # Center spindle & acorn finial
    paste_brass_rect(488, 176, 536, 266, rad=10)
    d.ellipse([482, 152, 542, 206], fill=(228, 182, 92, 255), outline=(72, 46, 16, 255), width=4)
    d.ellipse([492, 160, 516, 184], fill=(255, 242, 192, 220))

    # Sweeping cast-brass S-curve crank extending cleanly right
    crank_pts = []
    for i in range(41):
        t = i / 40.0
        cx = 512 + t * 250
        cy = 200 - math.sin(t * math.pi) * 58 + t * 14
        crank_pts.append((cx, cy))
    # Shadow + bronze outline + bright gold core
    for width, col in [(28, (64, 38, 12, 255)), (20, (186, 136, 56, 255)), (9, (250, 220, 136, 255))]:
        d.line(crank_pts, fill=col, width=width, joint="curve")

    # Vertical brass pin & turned dark-mahogany wooden grip knob
    hx, hy = int(crank_pts[-1][0]), int(crank_pts[-1][1])
    paste_brass_rect(hx - 14, hy - 18, hx + 14, hy + 20, rad=8)
    # Turned wooden pear handle
    grip_tex = Image.fromarray(_wood_texture(68, 118, (118, 52, 26), seed=88)).convert("RGBA")
    grip_m = Image.new("L", (68, 118), 0)
    ImageDraw.Draw(grip_m).ellipse([6, 0, 62, 74], fill=255)
    ImageDraw.Draw(grip_m).rounded_rectangle([14, 42, 54, 116], radius=16, fill=255)
    img.paste(grip_tex, (hx - 34, hy - 122), grip_m)
    d.ellipse([hx - 28, hy - 122, hx + 28, hy - 48], outline=(48, 22, 10, 240), width=4)
    # Top brass cap on handle
    d.ellipse([hx - 14, hy - 130, hx + 14, hy - 110], fill=(240, 198, 104, 255), outline=(72, 46, 16, 245), width=3)

    # Downsample 2x for ultra-crisp painterly anti-aliasing
    final = img.resize((512, 640), Image.Resampling.LANCZOS)
    final.save(out_png, optimize=True)
    return {"file": os.path.basename(out_png), "size": "512x640"}


# ---------------------------------------------------------------------------
# 4. 4x Supersampled Painterly-Realistic Glass Cloche Pastry Display (prop_pastry_case.png)
# ---------------------------------------------------------------------------
def render_realistic_pastry_case(out_png: str):
    """Render 1200x1040 -> 600x520 ornate brass/walnut cake stand + blown-glass cloche + realistic pastries."""
    W, H = 1200, 1040
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)

    # 1. Grounded table contact shadow
    sh = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(sh).ellipse([280, 905, 920, 995], fill=(14, 7, 3, 155))
    sh = sh.filter(ImageFilter.GaussianBlur(22))
    img.alpha_composite(sh)

    # 2. Turned Antique Brass & Walnut Pedestal Foot
    # Brass foot ring
    foot_t = Image.fromarray(_brass_cyl_gradient(480, 74)).convert("RGBA")
    foot_m = Image.new("L", (480, 74), 0)
    ImageDraw.Draw(foot_m).ellipse([0, 0, 479, 73], fill=255)
    img.paste(foot_t, (360, 888), foot_m)
    d.ellipse([360, 888, 839, 961], outline=(68, 42, 14, 245), width=4)

    # Fluted brass pedestal stem
    stem_t = Image.fromarray(_brass_cyl_gradient(124, 146)).convert("RGBA")
    stem_m = Image.new("L", (124, 146), 0)
    ImageDraw.Draw(stem_m).polygon([(24, 0), (100, 0), (120, 145), (4, 145)], fill=255)
    img.paste(stem_t, (538, 768), stem_m)
    d.polygon([(562, 768), (638, 768), (658, 912), (542, 912)], outline=(68, 42, 14, 235), width=4)
    # Turned decorative brass collar bead on stem
    bead_t = Image.fromarray(_brass_cyl_gradient(156, 38)).convert("RGBA")
    bead_m = Image.new("L", (156, 38), 0)
    ImageDraw.Draw(bead_m).ellipse([0, 0, 155, 37], fill=255)
    img.paste(bead_t, (522, 826), bead_m)
    d.ellipse([522, 826, 677, 863], outline=(72, 46, 16, 235), width=3)

    # 3. Turned Walnut Platter with Inlaid Brass Rim
    # Brass outer rim
    rim_t = Image.fromarray(_brass_cyl_gradient(960, 166)).convert("RGBA")
    rim_m = Image.new("L", (960, 166), 0)
    ImageDraw.Draw(rim_m).ellipse([0, 0, 959, 165], fill=255)
    img.paste(rim_t, (120, 646), rim_m)
    d.ellipse([120, 646, 1079, 811], outline=(66, 40, 14, 250), width=5)

    # Inner dark walnut wood tray surface
    tray_t = Image.fromarray(_wood_texture(904, 134, (108, 60, 32), seed=71)).convert("RGBA")
    tray_m = Image.new("L", (904, 134), 0)
    ImageDraw.Draw(tray_m).ellipse([0, 0, 903, 133], fill=255)
    img.paste(tray_t, (148, 654), tray_m)
    d.ellipse([148, 654, 1051, 787], outline=(196, 148, 72, 220), width=3)

    # Subtle cream paper doily under pastries
    doily = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    dd = ImageDraw.Draw(doily)
    dd.ellipse([238, 672, 962, 766], fill=(246, 236, 214, 190), outline=(228, 212, 180, 220), width=3)
    img.alpha_composite(doily)

    # 4. Richly Shaded Realistic Bakery Pastries Seated on the Platter!
    pastries = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    pd = ImageDraw.Draw(pastries)

    # Contact shadows on doily
    psh = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    pshd = ImageDraw.Draw(psh)
    pshd.ellipse([270, 678, 520, 744], fill=(42, 24, 12, 120))
    pshd.ellipse([440, 692, 765, 762], fill=(42, 24, 12, 135))
    pshd.ellipse([710, 672, 935, 742], fill=(42, 24, 12, 125))
    psh = psh.filter(ImageFilter.GaussianBlur(10))
    img.alpha_composite(psh)

    # (A) Left: Warm Glazed Cinnamon Roll (Булочка с корицей)
    cx, cy = 394, 646
    # Baked golden-brown bun base
    pd.ellipse([cx - 118, cy - 68, cx + 118, cy + 72], fill=(138, 74, 30, 255), outline=(74, 36, 12, 255), width=4)
    pd.ellipse([cx - 108, cy - 78, cx + 108, cy + 52], fill=(184, 108, 46, 255))
    pd.ellipse([cx - 92, cy - 72, cx + 88, cy + 36], fill=(212, 138, 66, 255))
    # Cinnamon swirl layers
    swirl_pts = []
    for k in range(110):
        th = k * 0.16
        r_s = 6 + k * 0.86
        swirl_pts.append((cx + math.cos(th) * r_s, cy - 18 + math.sin(th) * r_s * 0.56))
    pd.line(swirl_pts, fill=(84, 38, 14, 240), width=11, joint="curve")
    # Glossy drizzled cream-cheese vanilla icing on top
    for ox, oy, rx, ry in [(-46, -42, 46, 22), (10, -48, 54, 24), (48, -28, 40, 20), (-18, -16, 62, 22)]:
        pd.ellipse([cx + ox - rx, cy + oy - ry, cx + ox + rx, cy + oy + ry], fill=(252, 246, 232, 235))
    # Icing drips running down bun side
    for dx_i, len_i in [(-66, 48), (-22, 62), (24, 54), (64, 40)]:
        pd.rounded_rectangle([cx + dx_i - 8, cy - 18, cx + dx_i + 8, cy - 18 + len_i], radius=8, fill=(250, 243, 226, 230))

    # (B) Right: Golden Glazed Lemon Pound Cake (Лимонный кекс)
    lx, ly = 816, 622
    # Loaf body in 3/4 view (front slice + side crust)
    pd.polygon([(lx - 92, ly + 88), (lx + 68, ly + 96), (lx + 114, ly + 52), (lx + 108, ly - 88), (lx - 48, ly - 98), (lx - 96, ly - 52)],
               fill=(218, 166, 72, 255), outline=(102, 62, 22, 255), width=4)
    # Bright golden crumb front face
    pd.polygon([(lx - 90, ly + 84), (lx + 66, ly + 92), (lx + 64, ly - 52), (lx - 92, ly - 52)],
               fill=(244, 206, 108, 255))
    # Subtle baked crumb pores
    rng_c = random.Random(77)
    for _ in range(55):
        px_c = rng_c.randint(lx - 80, lx + 56)
        py_c = rng_c.randint(ly - 40, ly + 80)
        pd.ellipse([px_c - 3, py_c - 2, px_c + 3, py_c + 2], fill=(214, 168, 76, 145))
    # Caramelized darker side crust
    pd.polygon([(lx + 66, ly + 92), (lx + 112, ly + 50), (lx + 106, ly - 86), (lx + 64, ly - 52)],
               fill=(172, 106, 42, 255))
    # Thick glossy lemon sugar glaze cap + drips
    pd.polygon([(lx - 96, ly - 50), (lx + 66, ly - 48), (lx + 110, ly - 88), (lx - 48, ly - 98)],
               fill=(254, 250, 230, 250), outline=(228, 212, 166, 230), width=3)
    for dx_l, len_l in [(-72, 46), (-30, 62), (16, 44), (50, 56)]:
        pd.rounded_rectangle([lx + dx_l - 9, ly - 54, lx + dx_l + 9, ly - 54 + len_l], radius=9, fill=(254, 249, 226, 245))
    # Candied lemon wedge perched on top!
    pd.pieslice([lx - 26, ly - 122, lx + 44, ly - 54], 180, 360, fill=(246, 204, 46, 255), outline=(188, 134, 18, 255), width=3)
    pd.pieslice([lx - 18, ly - 114, lx + 36, ly - 62], 185, 355, fill=(255, 236, 120, 255))

    # (C) Center Foreground: Flaky Multi-Layered Golden French Butter Croissant (Круассан)
    kx, ky = 598, 668
    # 5 overlapping curved pastry segments forming a true crescent croissant
    segs = [
        (-112, 18, 42, 28, -22, (164, 88, 30)),
        (-62, -6, 56, 44, -12, (198, 114, 40)),
        (0, -18, 68, 56, 0, (226, 142, 54)),
        (64, -6, 56, 44, 12, (194, 110, 38)),
        (114, 18, 42, 28, 22, (156, 82, 28)),
    ]
    for sx, sy, rx, ry, ang, base_col in segs:
        seg_im = Image.new("RGBA", (rx * 3, ry * 3), (0, 0, 0, 0))
        sgd = ImageDraw.Draw(seg_im)
        scx, scy = seg_im.width // 2, seg_im.height // 2
        # Dark crispy base fold
        sgd.ellipse([scx - rx, scy - ry, scx + rx, scy + ry], fill=(116, 54, 18, 255), outline=(68, 30, 10, 255), width=4)
        # Golden baked body
        sgd.ellipse([scx - rx + 5, scy - ry + 4, scx + rx - 5, scy + ry - 8], fill=base_col + (255,))
        # Butter-brushed warm specular top ridge
        hi_col = (min(255, base_col[0] + 38), min(255, base_col[1] + 46), min(255, base_col[2] + 34), 230)
        sgd.ellipse([scx - int(rx * 0.72), scy - int(ry * 0.78), scx + int(rx * 0.65), scy + int(ry * 0.05)], fill=hi_col)
        # Crisp flaky ridge shine
        sgd.arc([scx - int(rx * 0.6), scy - int(ry * 0.7), scx + int(rx * 0.55), scy + int(ry * 0.1)], 200, 340, fill=(255, 232, 174, 210), width=4)
        seg_rot = seg_im.rotate(ang, resample=Image.Resampling.BICUBIC, expand=True)
        pastries.alpha_composite(seg_rot, (kx + sx - seg_rot.width // 2, ky + sy - seg_rot.height // 2))

    img.alpha_composite(pastries)

    # 5. Crystal-Clear Blown-Glass Cloche Dome (Fresnel edge luminance + curved window reflections + brass finial!)
    dome = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    # Dome geometry: semicircular arch top (center 600, 560, rx=418, ry=356) extending straight down to y=706
    dx = (xx - 600.0) / 418.0
    dy_top = (yy - 555.0) / 355.0
    r_arch = np.sqrt(dx * dx + np.minimum(dy_top, 0.0) ** 2)
    in_upper = (yy <= 555.0) & (r_arch <= 1.0)
    in_lower = (yy > 555.0) & (yy <= 708.0) & (np.abs(dx) <= 1.0)
    # Elliptical bottom rim cut matching the walnut platter perspective
    rim_y = 706.0 + np.sqrt(np.maximum(0.0, 1.0 - np.clip(dx * dx, 0.0, 1.0))) * 46.0
    in_dome = (in_upper | ((yy > 555.0) & (yy <= rim_y) & (np.abs(dx) <= 1.0)))

    # Surface normal distance to edge -> realistic Fresnel glass reflectivity!
    edge_r = np.where(yy <= 555.0, r_arch, np.abs(dx))
    fresnel = np.power(np.clip(edge_r, 0.0, 1.0), 3.4)
    glass_arr = np.zeros((H, W, 4), dtype=np.float32)

    # Base subtle warm-clear glass tint (keeps pastries 90% crystal-clear!)
    glass_arr[:, :, 0] = 248.0
    glass_arr[:, :, 1] = 244.0
    glass_arr[:, :, 2] = 232.0
    glass_alpha = np.where(in_dome, 14.0 + fresnel * 126.0, 0.0)

    # Bright arched café window reflection on upper-left glass curve
    spec_l = np.exp(-((dx + 0.56) ** 2 / 0.016 + (dy_top + 0.52) ** 2 / 0.14))
    spec_l2 = np.exp(-((dx + 0.34) ** 2 / 0.008 + (dy_top + 0.64) ** 2 / 0.08))
    # Subtle warm right rim bounce light
    spec_r = np.exp(-((dx - 0.78) ** 2 / 0.012 + (dy_top + 0.30) ** 2 / 0.16))
    spec = np.clip(spec_l * 1.15 + spec_l2 * 0.65 + spec_r * 0.55, 0.0, 1.2)
    glass_alpha = np.where(in_dome, np.clip(glass_alpha + spec * 135.0, 0.0, 210.0), 0.0)

    # Crisp glass rim outline at outer edge
    rim_band = in_dome & ((edge_r > 0.968) | (np.abs(yy - rim_y) < 5.5))
    glass_alpha = np.where(rim_band, np.maximum(glass_alpha, 165.0), glass_alpha)

    glass_arr[:, :, 3] = glass_alpha
    dome_img = Image.fromarray(np.clip(glass_arr, 0, 255).astype(np.uint8), "RGBA")
    img.alpha_composite(dome_img)

    # Turned Antique Brass Top Finial Knob on Cloche Crown
    # Brass washer collar seated on glass apex
    col_t = Image.fromarray(_brass_cyl_gradient(124, 34)).convert("RGBA")
    col_m = Image.new("L", (124, 34), 0)
    ImageDraw.Draw(col_m).ellipse([0, 0, 123, 33], fill=255)
    img.paste(col_t, (538, 184), col_m)
    d.ellipse([538, 184, 661, 217], outline=(72, 46, 16, 240), width=3)

    # Sculpted brass spherical finial ball
    d.ellipse([562, 114, 638, 190], fill=(168, 120, 48, 255), outline=(68, 42, 14, 250), width=4)
    d.ellipse([570, 122, 628, 180], fill=(224, 178, 86, 255))
    d.ellipse([578, 128, 606, 156], fill=(255, 244, 196, 235))

    final = img.resize((600, 520), Image.Resampling.LANCZOS)
    final.save(out_png, optimize=True)
    return {"file": os.path.basename(out_png), "size": "600x520"}


# ---------------------------------------------------------------------------
# 5. Build Inspection Sheet & 3-Option Counter Arrangement Mockup Sheet
# ---------------------------------------------------------------------------
def load_font(size: int, bold: bool = False):
    candidates = [
        r"C:\Windows\Fonts\segoeuib.ttf" if bold else r"C:\Windows\Fonts\segoeui.ttf",
        r"C:\Windows\Fonts\arialbd.ttf" if bold else r"C:\Windows\Fonts\arial.ttf",
    ]
    for p in candidates:
        if os.path.exists(p):
            return ImageFont.truetype(p, size)
    return ImageFont.load_default()


def build_verification_sheet():
    """Shows all 6 fixed story portraits + all 4 new realistic props next to AI Espresso Machine."""
    W, H = 1600, 1080
    sheet = Image.new("RGB", (W, H), (44, 27, 17))
    draw = ImageDraw.Draw(sheet)
    f_title = load_font(26, bold=True)
    f_lbl = load_font(18, bold=True)

    draw.text((28, 18), "V5 Проверка: 6 сюжетных портретов (0 дырок на пальто) + новые реалистичные модели (растения и техника)", fill=(248, 224, 170), font=f_title)

    # Row 1: 6 Fixed Story Portraits on warm dark wood
    story_names = [
        ("char_stranger.png", "Пассажир в пальто"),
        ("char_matvey.png", "Матвей"),
        ("char_vera.png", "Вера Павловна"),
        ("char_alina.png", "Алина"),
        ("char_ilya.png", "Илья"),
        ("char_daniil.png", "Даниил"),
    ]
    cw = 250
    for i, (fn, label) in enumerate(story_names):
        x0 = 28 + i * (cw + 10)
        y0 = 70
        draw.rounded_rectangle([x0, y0, x0 + cw, y0 + 360], radius=12, fill=(64, 40, 25), outline=(146, 108, 56), width=2)
        im = Image.open(os.path.join(GEN_DIR, fn)).convert("RGBA")
        im.thumbnail((cw - 16, 315), Image.Resampling.LANCZOS)
        sheet.paste(im, (x0 + (cw - im.width) // 2, y0 + 322 - im.height), im)
        draw.text((x0 + 14, y0 + 330), label, fill=(248, 232, 198), font=f_lbl)

    # Row 2: 5 Realistic Café Props side-by-side (AI Plants, AI Steamer, AI Espresso ref, New Grinder, New Pastry Dome)
    props = [
        (os.path.join(PROPS_DIR, "prop_plants.png"), "Растения (AI, 4 скрин)"),
        (os.path.join(PROPS_DIR, "prop_steamer_mk2.png"), "Паровик Mk2 (AI)"),
        (os.path.join(GEN_DIR, "prop_brass_espresso.png"), "Эспрессо-машина (Эталон AI)"),
        (os.path.join(PROPS_DIR, "prop_grinder_mk2.png"), "Кофемолка Mk2 (3D-реализм)"),
        (os.path.join(PROPS_DIR, "prop_pastry_case.png"), "Витрина выпечки (3D-реализм)"),
    ]
    pw = 298
    for i, (path, label) in enumerate(props):
        x0 = 28 + i * (pw + 12)
        y0 = 465
        draw.rounded_rectangle([x0, y0, x0 + pw, y0 + 575], radius=14, fill=(62, 39, 24), outline=(168, 126, 66), width=2)
        im = Image.open(path).convert("RGBA")
        im.thumbnail((pw - 24, 495), Image.Resampling.LANCZOS)
        sheet.paste(im, (x0 + (pw - im.width) // 2, y0 + 520 - im.height), im)
        draw.text((x0 + 16, y0 + 534), label, fill=(250, 230, 186), font=f_lbl)

    out_path = os.path.join(BRAIN, "v5_story6_and_props_check.jpg")
    sheet.save(out_path, quality=93)
    return out_path


def build_counter_options_sheet():
    """Renders 3 concrete counter arrangement options using the REAL café frame + REAL new props."""
    bg_full = Image.open(os.path.join(EXT_DIR, "bg_cafe_interior_frame.png")).convert("RGBA")
    # Crop lower half (hall floor + oak bar counter: y from 36% to 100% of 1920x1080)
    # Using full 1920x1080 compositing first, then cropping y=380..1080 so coordinates match Unity EXACTLY!
    steamer = Image.open(os.path.join(PROPS_DIR, "prop_steamer_mk2.png")).convert("RGBA")
    espresso = Image.open(os.path.join(GEN_DIR, "prop_brass_espresso.png")).convert("RGBA")
    grinder = Image.open(os.path.join(PROPS_DIR, "prop_grinder_mk2.png")).convert("RGBA")
    pastry = Image.open(os.path.join(PROPS_DIR, "prop_pastry_case.png")).convert("RGBA")
    plants = Image.open(os.path.join(PROPS_DIR, "prop_plants.png")).convert("RGBA")
    stools = Image.open(os.path.join(PROPS_DIR, "prop_bar_stools.png")).convert("RGBA")
    gauge = Image.open(os.path.join(BRASS_DIR, "ui_gauge_dial.png")).convert("RGBA")
    mug = Image.open(os.path.join(BRASS_DIR, "ui_mug_glass_overlay.png")).convert("RGBA")
    btn_green = Image.open(os.path.join(BRASS_DIR, "ui_enamel_btn_green.png")).convert("RGBA")
    btn_red = Image.open(os.path.join(BRASS_DIR, "ui_enamel_btn_crimson.png")).convert("RGBA")
    pill = Image.open(os.path.join(BRASS_DIR, "ui_brass_pill.png")).convert("RGBA")
    kettle = Image.open(os.path.join(ICONS_DIR, "ico_kettle_hotwater.png")).convert("RGBA")
    shelf = Image.open(os.path.join(BRASS_DIR, "ui_brass_modal_panel.png")).convert("RGBA")

    f_btn = load_font(24, bold=True)
    f_sm = load_font(17, bold=True)
    f_hdr = load_font(25, bold=True)
    f_sub = load_font(18, bold=False)

    def place_unity(canvas, sp, x0, y0, x1, y1, keep_aspect=True):
        """Unity normalized coords (0,0 = bottom-left, 1,1 = top-right) -> PIL 1920x1080."""
        px0, px1 = int(x0 * 1920), int(x1 * 1920)
        py0, py1 = int((1.0 - y1) * 1080), int((1.0 - y0) * 1080)
        rw, rh = max(1, px1 - px0), max(1, py1 - py0)
        if keep_aspect:
            sc = min(rw / sp.width, rh / sp.height)
            nw, nh = max(1, int(sp.width * sc)), max(1, int(sp.height * sc))
            rs = sp.resize((nw, nh), Image.Resampling.LANCZOS)
            canvas.alpha_composite(rs, (px0 + (rw - nw) // 2, py0 + (rh - nh) // 2))
        else:
            rs = sp.resize((rw, rh), Image.Resampling.LANCZOS)
            canvas.alpha_composite(rs, (px0, py0))

    def draw_btn(canvas, sp, label, x0, y0, x1, y1, font=f_btn):
        place_unity(canvas, sp, x0, y0, x1, y1, keep_aspect=False)
        px0, px1 = int(x0 * 1920), int(x1 * 1920)
        py0, py1 = int((1.0 - y1) * 1080), int((1.0 - y0) * 1080)
        dr = ImageDraw.Draw(canvas)
        bbox = dr.textbbox((0, 0), label, font=font)
        tw, th = bbox[2] - bbox[0], bbox[3] - bbox[1]
        dr.text((px0 + (px1 - px0 - tw) // 2, py0 + (py1 - py0 - th) // 2 - 2), label, fill=(250, 240, 216, 255), font=font)

    def render_variant(cfg: dict) -> Image.Image:
        c = Image.new("RGBA", (1920, 1080), (14, 22, 42, 255))
        c.alpha_composite(bg_full)
        # Background hall plants & bar stools for grounded context
        place_unity(c, plants, 0.015, 0.50, 0.135, 0.665)
        place_unity(c, stools, 0.18, 0.265, 0.47, 0.445)
        place_unity(c, stools, 0.45, 0.265, 0.74, 0.445)

        # Props according to variant config
        place_unity(c, steamer, *cfg["steamer"])
        place_unity(c, espresso, *cfg["espresso"])
        place_unity(c, grinder, *cfg["grinder"])
        place_unity(c, pastry, *cfg["pastry"])
        place_unity(c, gauge, *cfg["gauge"])

        draw_btn(c, btn_green, "Пролив", *cfg["brew"])
        draw_btn(c, btn_red, "Вылить", *cfg["dump"])
        place_unity(c, mug, *cfg["mug"])
        draw_btn(c, btn_green, "Подать", *cfg["serve"])
        place_unity(c, pill, *cfg["kettle"], keep_aspect=False)
        place_unity(c, kettle, cfg["kettle"][0] + 0.005, cfg["kettle"][1] + 0.032, cfg["kettle"][2] - 0.005, cfg["kettle"][3] - 0.006)
        dr = ImageDraw.Draw(c)
        kx0 = int(cfg["kettle"][0] * 1920)
        ky1 = int((1.0 - cfg["kettle"][1]) * 1080)
        dr.text((kx0 + 10, ky1 - 26), "Кипяток", fill=(250, 238, 210, 255), font=f_sm)
        draw_btn(c, pill, "Лёд", *cfg["ice"], font=f_sm)

        # Right Oak Spice Rack
        place_unity(c, shelf, 0.645, 0.018, 0.990, 0.368, keep_aspect=False)
        dr.text((int(0.75 * 1920), int(0.80 * 1080)), "Полка ингредиентов", fill=(238, 214, 168, 210), font=f_btn)

        # Crop to bottom 54% (y=495..1080) -> 1920x585 crisp widescreen strip
        return c.crop((0, 495, 1920, 1080)).convert("RGB")

    variants = [
        (
            "Вариант A (Рекомендую) — «Классическая кофейная линия бариста»",
            "Слева единый ряд техники [Паровик → Эспрессо → Кофемолка], манометр аккуратно встроен рядом, кнопки и подстаканник по центру, а витрина с выпечкой стоит справа прямо на верхнем краю стойки у полки (как в венской кофейне).",
            {
                "steamer":  (0.006, 0.060, 0.088, 0.275),
                "espresso": (0.082, 0.055, 0.212, 0.345),
                "grinder":  (0.206, 0.085, 0.278, 0.305),
                "gauge":    (0.284, 0.110, 0.368, 0.295),
                "brew":     (0.376, 0.175, 0.456, 0.278),
                "dump":     (0.376, 0.072, 0.456, 0.156),
                "mug":      (0.460, 0.088, 0.548, 0.320),
                "serve":    (0.554, 0.175, 0.636, 0.278),
                "kettle":   (0.554, 0.070, 0.594, 0.158),
                "ice":      (0.597, 0.070, 0.636, 0.158),
                "pastry":   (0.548, 0.292, 0.642, 0.435),
            },
        ),
        (
            "Вариант B — «Компактный кофейный блок + Витрина на крышке полки»",
            "Манометр перенесён НАД кнопкой «Пролив» (как приборная панель), кофемолка стоит вплотную у эспрессо-машины, освобождая много дерева в центре вокруг подстаканника, а стеклянный колпак с выпечкой стоит НАВЕРХУ дубовой полки справа.",
            {
                "steamer":  (0.012, 0.065, 0.100, 0.290),
                "espresso": (0.098, 0.055, 0.232, 0.355),
                "grinder":  (0.228, 0.080, 0.305, 0.310),
                "gauge":    (0.338, 0.235, 0.422, 0.388),
                "brew":     (0.330, 0.132, 0.430, 0.222),
                "dump":     (0.330, 0.052, 0.430, 0.120),
                "mug":      (0.440, 0.078, 0.538, 0.330),
                "serve":    (0.546, 0.165, 0.636, 0.270),
                "kettle":   (0.546, 0.062, 0.589, 0.150),
                "ice":      (0.593, 0.062, 0.636, 0.150),
                "pastry":   (0.755, 0.352, 0.875, 0.505),
            },
        ),
        (
            "Вариант C — «Просторный центр: Витрина слева у кофемолки, вся подача справа»",
            "Эспрессо-машина и паровик образуют компактный угол слева, витрина с выпечкой стоит на видном месте между кофемолкой и зоной подачи (рядом с гостями!), а подстаканник и кнопки сдвинуты в удобный правый рабочий кластер у полки.",
            {
                "steamer":  (0.004, 0.060, 0.082, 0.265),
                "espresso": (0.076, 0.055, 0.198, 0.340),
                "grinder":  (0.192, 0.088, 0.260, 0.295),
                "pastry":   (0.258, 0.245, 0.356, 0.395),
                "gauge":    (0.268, 0.065, 0.346, 0.238),
                "brew":     (0.362, 0.172, 0.448, 0.276),
                "dump":     (0.362, 0.068, 0.448, 0.154),
                "mug":      (0.456, 0.086, 0.546, 0.322),
                "serve":    (0.554, 0.172, 0.636, 0.276),
                "kettle":   (0.554, 0.068, 0.594, 0.154),
                "ice":      (0.597, 0.068, 0.636, 0.154),
            },
        ),
    ]

    SW, SH = 1540, 1780
    sheet = Image.new("RGB", (SW, SH), (28, 18, 12))
    sd = ImageDraw.Draw(sheet)
    sd.text((28, 18), "Варианты расстановки новых реалистичных моделей на барной стойке (Скрин 5)", fill=(250, 224, 166), font=load_font(28, bold=True))

    y_cur = 72
    for title, desc, cfg in variants:
        sd.rounded_rectangle([20, y_cur, SW - 20, y_cur + 550], radius=16, fill=(46, 29, 19), outline=(172, 128, 68), width=2)
        sd.text((38, y_cur + 10), title, fill=(252, 218, 140), font=f_hdr)
        # Word-wrap description neatly so nothing clips on the right edge
        words = desc.split()
        lines, cur = [], ""
        for w in words:
            test = (cur + " " + w).strip()
            if sd.textbbox((0, 0), test, font=f_sub)[2] <= SW - 84:
                cur = test
            else:
                lines.append(cur)
                cur = w
        if cur:
            lines.append(cur)
        for li, line in enumerate(lines[:2]):
            sd.text((38, y_cur + 42 + li * 22), line, fill=(226, 210, 186), font=f_sub)
        strip = render_variant(cfg).resize((SW - 64, 444), Image.Resampling.LANCZOS)
        sheet.paste(strip, (32, y_cur + 92))
        y_cur += 566

    out_path = os.path.join(BRAIN, "v5_counter_arrangement_options.jpg")
    sheet.save(out_path, quality=92)
    return out_path


def main():
    print("1) Re-extracting 6 original story portraits cleanly...")
    story_map = [
        ("char_stranger_1796833721231.jpg", "char_stranger.png"),
        ("char_matvey_1796641079319.jpg", "char_matvey.png"),
        ("char_vera_1796641088599.jpg", "char_vera.png"),
        ("char_alina_1796833707648.jpg", "char_alina.png"),
        ("char_ilya_1796833721726.jpg", "char_ilya.png"),
        ("char_daniil_1796833733051.jpg", "char_daniil.png"),
    ]
    for src, dst in story_map:
        info = extract_studio_navy_portrait(os.path.join(BRAIN, src), os.path.join(GEN_DIR, dst))
        print("  ", info)

    print("2) Extracting AI realistic plants & milk steamer...")
    p_info = extract_cream_prop(
        os.path.join(BRAIN, "cafe_potted_plants_prop_1796981844231.jpg"),
        os.path.join(PROPS_DIR, "prop_plants.png"),
        target_w=540,
        target_h=540,
        allow_interior_pockets_y_max=0.66,  # monstera leaf fenestrations!
        pocket_min_area=20,
        pocket_max_area=18000,
    )
    print("  ", p_info)

    s_info = extract_cream_prop(
        os.path.join(BRAIN, "milk_steamer_wand_pitcher_prop_1796981854992.jpg"),
        os.path.join(PROPS_DIR, "prop_steamer_mk2.png"),
        target_w=540,
        target_h=540,
        allow_interior_pockets_y_max=0.48,  # enclosed space under gooseneck wand arch (safely above pitcher milk!)
        pocket_min_area=80,
        pocket_max_area=40000,
    )
    print("  ", s_info)

    print("3) Rendering 4x-supersampled painterly realistic grinder & pastry cloche...")
    print("  ", render_realistic_grinder(os.path.join(PROPS_DIR, "prop_grinder_mk2.png")))
    print("  ", render_realistic_pastry_case(os.path.join(PROPS_DIR, "prop_pastry_case.png")))

    print("4) Building visual verification & 3-option counter layout sheets...")
    v1 = build_verification_sheet()
    v2 = build_counter_options_sheet()
    print("  Verification:", v1)
    print("  Counter options:", v2)


if __name__ == "__main__":
    main()
