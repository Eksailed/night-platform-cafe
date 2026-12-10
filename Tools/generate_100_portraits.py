#!/usr/bin/env python3
"""
Night Platform Cafe — 100 Guests Painterly Portrait Generator
Generates 82 unique, high-craft painterly 2D half-body RGBA cutout portraits (384x480)
with warm golden cafe rim-lighting to pair with the 18 existing AI-illustrated portraits:
  - 14 new story regulars: char_story_07.png .. char_story_20.png
  - 68 new generic passengers: char_pass_01.png .. char_pass_68.png
Also generates a 24-portrait preview grid (14 story + 10 diverse passengers).
"""

import math
import os
import random
from dataclasses import dataclass, field
from typing import List, Optional, Tuple

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

# Work at 2x resolution and Lanczos-downsample to 384x480 for crisp painterly antialiasing
OUT_W, OUT_H = 384, 480
W, H = OUT_W * 2, OUT_H * 2  # 768 x 960

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO_ROOT = os.path.dirname(SCRIPT_DIR)
OUT_DIR = os.path.join(REPO_ROOT, "Assets", "_Project", "Art", "Portraits100")
PREVIEW_PATH = r"C:\Users\schas\.gemini\antigravity\brain\1b0a325a-e92d-41de-aa1f-d71db2f092d0\v2_cast_portraits_preview.png"


# ---------------------------------------------------------------------------
# Color Utilities
# ---------------------------------------------------------------------------
def hex_rgb(h: str) -> Tuple[int, int, int]:
    h = h.lstrip("#")
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16))


def clamp(v: float, lo: float = 0.0, hi: float = 255.0) -> int:
    return int(max(lo, min(hi, round(v))))


def shade(rgb: Tuple[int, int, int], factor: float, warm_shift: float = 0.0) -> Tuple[int, int, int]:
    r, g, b = rgb
    if factor < 1.0:
        # Shadows shift subtly warmer/deeper (sepia-plum shadow tint)
        r = r * factor + (1.0 - factor) * 14
        g = g * (factor * 0.96) + (1.0 - factor) * 6
        b = b * (factor * 0.94) + (1.0 - factor) * 12
    else:
        r = r + (255 - r) * (factor - 1.0) * 0.65
        g = g + (255 - g) * (factor - 1.0) * 0.58
        b = b + (255 - b) * (factor - 1.0) * 0.44
    r += warm_shift * 14
    g += warm_shift * 6
    b -= warm_shift * 8
    return (clamp(r), clamp(g), clamp(b))


def mix_rgb(c1: Tuple[int, int, int], c2: Tuple[int, int, int], t: float) -> Tuple[int, int, int]:
    return (
        clamp(c1[0] * (1 - t) + c2[0] * t),
        clamp(c1[1] * (1 - t) + c2[1] * t),
        clamp(c1[2] * (1 - t) + c2[2] * t),
    )


def rgba(rgb: Tuple[int, int, int], a: int = 255) -> Tuple[int, int, int, int]:
    return (rgb[0], rgb[1], rgb[2], clamp(a))


# Warm sepia-umber ink line color (matches char_alina / char_matvey cozy storybook look)
INK = (44, 28, 20, 255)
INK_SOFT = (66, 44, 32, 255)
INK_DARK = (32, 20, 15, 255)


# ---------------------------------------------------------------------------
# Smooth Geometry Helpers
# ---------------------------------------------------------------------------
def cubic_bezier(p0, p1, p2, p3, steps=20):
    pts = []
    for i in range(steps + 1):
        t = i / steps
        mt = 1.0 - t
        x = mt**3 * p0[0] + 3 * mt**2 * t * p1[0] + 3 * mt * t**2 * p2[0] + t**3 * p3[0]
        y = mt**3 * p0[1] + 3 * mt**2 * t * p1[1] + 3 * mt * t**2 * p2[1] + t**3 * p3[1]
        pts.append((x, y))
    return pts


def quad_bezier(p0, p1, p2, steps=16):
    pts = []
    for i in range(steps + 1):
        t = i / steps
        mt = 1.0 - t
        x = mt**2 * p0[0] + 2 * mt * t * p1[0] + t**2 * p2[0]
        y = mt**2 * p0[1] + 2 * mt * t * p1[1] + t**2 * p2[1]
        pts.append((x, y))
    return pts


def catmull_rom_closed(points, steps_per_seg=12):
    n = len(points)
    out = []
    for i in range(n):
        p0 = points[(i - 1) % n]
        p1 = points[i]
        p2 = points[(i + 1) % n]
        p3 = points[(i + 2) % n]
        for s in range(steps_per_seg):
            t = s / steps_per_seg
            t2 = t * t
            t3 = t2 * t
            x = 0.5 * (
                (2 * p1[0])
                + (-p0[0] + p2[0]) * t
                + (2 * p0[0] - 5 * p1[0] + 4 * p2[0] - p3[0]) * t2
                + (-p0[0] + 3 * p1[0] - 3 * p2[0] + p3[0]) * t3
            )
            y = 0.5 * (
                (2 * p1[1])
                + (-p0[1] + p2[1]) * t
                + (2 * p0[1] - 5 * p1[1] + 4 * p2[1] - p3[1]) * t2
                + (-p0[1] + 3 * p1[1] - 3 * p2[1] + p3[1]) * t3
            )
            out.append((x, y))
    return out


def draw_smooth_polyline(draw: ImageDraw.ImageDraw, pts, color, width: float):
    if len(pts) < 2:
        return
    w_int = max(1, int(round(width)))
    draw.line(pts, fill=color, width=w_int, joint="curve")
    r = width * 0.48
    if r >= 1.0:
        for p in (pts[0], pts[-1]):
            draw.ellipse([p[0] - r, p[1] - r, p[0] + r, p[1] + r], fill=color)


def draw_tapered_stroke(draw: ImageDraw.ImageDraw, pts, color, w_start: float, w_mid: float, w_end: float):
    n = len(pts)
    if n < 2:
        return
    for i in range(n - 1):
        t = i / max(1, n - 2)
        if t < 0.5:
            w = w_start + (w_mid - w_start) * (t * 2.0)
        else:
            w = w_mid + (w_end - w_mid) * ((t - 0.5) * 2.0)
        p0, p1 = pts[i], pts[i + 1]
        draw.line([p0, p1], fill=color, width=max(1, int(round(w))))
        r = w * 0.45
        if r >= 0.9:
            draw.ellipse([p0[0] - r, p0[1] - r, p0[0] + r, p0[1] + r], fill=color)


# ---------------------------------------------------------------------------
# NumPy Painterly Shading Primitives (Fast & Rich)
# ---------------------------------------------------------------------------
Y_GRID, X_GRID = np.mgrid[0:H, 0:W].astype(np.float32)


def paint_shaded_mask(
    base_img: Image.Image,
    mask_img: Image.Image,
    base_rgb: Tuple[int, int, int],
    light_pos: Tuple[float, float],
    light_radius: float,
    highlight_rgb: Optional[Tuple[int, int, int]] = None,
    shadow_rgb: Optional[Tuple[int, int, int]] = None,
    rim_left: float = 0.0,
    noise_amp: float = 4.5,
    rng_seed: int = 0,
):
    """Fill an L-mode mask with rich 2D radial lighting, warm shadow shift, and subtle gouache grain."""
    mask = np.asarray(mask_img, dtype=np.float32) / 255.0
    if mask.max() < 0.01:
        return

    # Bounding box optimization so shading stays super fast!
    ys, xs = np.where(mask > 0.01)
    y0, y1 = max(0, int(ys.min()) - 2), min(H, int(ys.max()) + 3)
    x0, x1 = max(0, int(xs.min()) - 2), min(W, int(xs.max()) + 3)

    m = mask[y0:y1, x0:x1]
    xg = X_GRID[y0:y1, x0:x1]
    yg = Y_GRID[y0:y1, x0:x1]

    lx, ly = light_pos
    dist = np.sqrt(((xg - lx) / light_radius) ** 2 + ((yg - ly) / (light_radius * 1.15)) ** 2)
    illum = np.clip(1.0 - dist, 0.0, 1.0)
    # Soft S-curve for painterly falloff
    illum = illum * illum * (3.0 - 2.0 * illum)

    hi = highlight_rgb if highlight_rgb is not None else shade(base_rgb, 1.24, warm_shift=0.35)
    lo = shadow_rgb if shadow_rgb is not None else shade(base_rgb, 0.72, warm_shift=-0.1)

    # Three-stop interpolation: shadow -> base -> highlight
    t_hi = np.clip((illum - 0.48) / 0.52, 0.0, 1.0)
    t_lo = np.clip((0.48 - illum) / 0.48, 0.0, 1.0)

    col = np.zeros((y1 - y0, x1 - x0, 3), dtype=np.float32)
    for c in range(3):
        val = base_rgb[c] * (1.0 - t_hi - t_lo) + hi[c] * t_hi + lo[c] * t_lo
        col[:, :, c] = val

    # Optional directional warm rim along the left edge of the mask
    if rim_left > 0.0:
        # Approximate left-facing edge via horizontal mask shift
        shifted = np.pad(m[:, :-6], ((0, 0), (6, 0)), mode="constant")
        edge = np.clip(m - shifted, 0.0, 1.0)
        rim_col = np.array([255.0, 198.0, 118.0], dtype=np.float32)
        for c in range(3):
            col[:, :, c] = col[:, :, c] * (1.0 - edge * rim_left) + rim_col[c] * (edge * rim_left)

    # Subtle painterly grain
    if noise_amp > 0:
        rng = np.random.default_rng(rng_seed)
        # Coarse brushy noise
        gh = max(2, (y1 - y0) // 4)
        gw = max(2, (x1 - x0) // 4)
        n_small = rng.normal(0.0, noise_amp, size=(gh, gw)).astype(np.float32)
        n_img = Image.fromarray(np.clip(n_small + 128, 0, 255).astype(np.uint8), mode="L").resize(
            (x1 - x0, y1 - y0), Image.Resampling.BILINEAR
        )
        n = (np.asarray(n_img, dtype=np.float32) - 128.0)[:, :, None]
        col = col + n

    col = np.clip(col, 0, 255).astype(np.uint8)
    alpha = np.clip(m * 255.0, 0, 255).astype(np.uint8)
    patch = Image.fromarray(np.dstack([col, alpha]), mode="RGBA")
    base_img.alpha_composite(patch, dest=(x0, y0))


def add_soft_blob(
    canvas: Image.Image,
    cx: float,
    cy: float,
    rx: float,
    ry: float,
    rgb: Tuple[int, int, int],
    max_alpha: int,
    clip_mask: Optional[Image.Image] = None,
    blur: float = 16.0,
):
    layer = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    d.ellipse([cx - rx, cy - ry, cx + rx, cy + ry], fill=rgba(rgb, max_alpha))
    if blur > 0:
        layer = layer.filter(ImageFilter.GaussianBlur(radius=blur))
    if clip_mask is not None:
        a = np.asarray(layer.split()[3], dtype=np.float32)
        cm = np.asarray(clip_mask, dtype=np.float32) / 255.0
        new_a = Image.fromarray(np.clip(a * cm, 0, 255).astype(np.uint8), mode="L")
        layer.putalpha(new_a)
    canvas.alpha_composite(layer)


# ---------------------------------------------------------------------------
# Character Specification Data Structure
# ---------------------------------------------------------------------------
@dataclass
class CharacterSpec:
    art_key: str
    name: str
    role: str
    gender: str  # "F" or "M"
    age: str  # "young", "adult", "middle", "elder"
    skin: str
    hair_color: str
    hair_style: str
    eye_color: str
    face_shape: str  # "oval", "heart", "square", "round", "slender", "broad"
    expression: str  # "warm_smile", "serene", "cheerful", "thoughtful", "confident", "gentle_elder", "rosy_glam"
    brow_style: str  # "arched", "soft", "thick", "refined", "thoughtful"
    facial_hair: str = "none"  # "none", "full_beard", "salt_beard", "goatee", "mustache", "curled_mustache", "stubble"
    headwear: str = "none"  # 15+ styles
    headwear_color: str = "#3B4A62"
    eyewear: str = "none"  # "none", "round_gold", "round_tortoise", "rect_dark", "cat_eye", "half_moon", "monocle", "loupe", "sunglasses"
    outfit: str = "overcoat"  # 14+ styles
    outfit_color: str = "#3C4C5E"
    inner_color: str = "#D9CBB8"
    scarf_style: str = "none"  # "none", "plaid", "striped", "knit", "starry", "fur_stole", "silk", "neckerchief"
    scarf_color: str = "#8C3B38"
    earrings: str = "none"  # "none", "pearl", "gold_hoop", "stud"
    freckles: bool = False
    story_prop: str = "none"  # custom story character props!
    seed: int = 42


# ---------------------------------------------------------------------------
# Palettes (Warm Cozy Railway Station Aesthetic)
# ---------------------------------------------------------------------------
SKINS = {
    "fair_warm": "#F3D3BA",
    "ivory_peach": "#F6DDD0",
    "light_rosy": "#EEC5AC",
    "warm_beige": "#E5B996",
    "golden_tan": "#D6A37A",
    "olive_warm": "#CEA17C",
    "amber_brown": "#B57F58",
    "deep_caramel": "#915E40",
}

HAIRS = {
    "espresso": "#2C1D18",
    "chestnut": "#4D2F20",
    "auburn": "#7D3922",
    "copper": "#A64B2A",
    "honey": "#B88A4C",
    "ash_blonde": "#C6B18D",
    "raven": "#1F2029",
    "ginger": "#B85828",
    "salt_pepper": "#6A6869",
    "silver": "#A9ABB0",
    "snow": "#D8D6D0",
    "burgundy_dark": "#4A2229",
    "warm_brown": "#63402B",
    "dark_blonde": "#8E6D42",
}

EYES = {
    "warm_brown": "#5A3622",
    "hazel": "#6D5B30",
    "amber": "#8E5A24",
    "deep_blue": "#314F75",
    "slate_grey": "#576878",
    "forest_green": "#3E6245",
    "espresso": "#362018",
    "teal_blue": "#32646E",
}


# ---------------------------------------------------------------------------
# Core Painterly Portrait Renderer
# ---------------------------------------------------------------------------
def build_face_polygon(cx: float, cy: float, rx: float, ry: float, shape: str) -> List[Tuple[float, float]]:
    """Construct an anatomically natural, smooth jawline & cranium contour."""
    if shape == "heart":
        ctrl = [
            (cx, cy - ry * 1.00),
            (cx + rx * 0.80, cy - ry * 0.80),
            (cx + rx * 0.99, cy - ry * 0.14),
            (cx + rx * 0.84, cy + ry * 0.42),
            (cx + rx * 0.46, cy + ry * 0.84),
            (cx, cy + ry * 1.02),
            (cx - rx * 0.46, cy + ry * 0.84),
            (cx - rx * 0.84, cy + ry * 0.42),
            (cx - rx * 0.99, cy - ry * 0.14),
            (cx - rx * 0.80, cy - ry * 0.80),
        ]
    elif shape == "square":
        ctrl = [
            (cx, cy - ry * 1.00),
            (cx + rx * 0.84, cy - ry * 0.82),
            (cx + rx * 1.00, cy - ry * 0.10),
            (cx + rx * 0.94, cy + ry * 0.56),
            (cx + rx * 0.62, cy + ry * 0.91),
            (cx, cy + ry * 1.00),
            (cx - rx * 0.62, cy + ry * 0.91),
            (cx - rx * 0.94, cy + ry * 0.56),
            (cx - rx * 1.00, cy - ry * 0.10),
            (cx - rx * 0.84, cy - ry * 0.82),
        ]
    elif shape == "round":
        ctrl = [
            (cx, cy - ry * 0.98),
            (cx + rx * 0.86, cy - ry * 0.76),
            (cx + rx * 1.04, cy - ry * 0.04),
            (cx + rx * 0.94, cy + ry * 0.54),
            (cx + rx * 0.56, cy + ry * 0.92),
            (cx, cy + ry * 1.00),
            (cx - rx * 0.56, cy + ry * 0.92),
            (cx - rx * 0.94, cy + ry * 0.54),
            (cx - rx * 1.04, cy - ry * 0.04),
            (cx - rx * 0.86, cy - ry * 0.76),
        ]
    elif shape == "slender":
        ctrl = [
            (cx, cy - ry * 1.03),
            (cx + rx * 0.76, cy - ry * 0.82),
            (cx + rx * 0.93, cy - ry * 0.12),
            (cx + rx * 0.82, cy + ry * 0.48),
            (cx + rx * 0.44, cy + ry * 0.90),
            (cx, cy + ry * 1.05),
            (cx - rx * 0.44, cy + ry * 0.90),
            (cx - rx * 0.82, cy + ry * 0.48),
            (cx - rx * 0.93, cy - ry * 0.12),
            (cx - rx * 0.76, cy - ry * 0.82),
        ]
    elif shape == "broad":
        ctrl = [
            (cx, cy - ry * 0.99),
            (cx + rx * 0.88, cy - ry * 0.80),
            (cx + rx * 1.04, cy - ry * 0.06),
            (cx + rx * 0.98, cy + ry * 0.56),
            (cx + rx * 0.64, cy + ry * 0.92),
            (cx, cy + ry * 1.02),
            (cx - rx * 0.64, cy + ry * 0.92),
            (cx - rx * 0.98, cy + ry * 0.56),
            (cx - rx * 1.04, cy - ry * 0.06),
            (cx - rx * 0.88, cy - ry * 0.80),
        ]
    else:  # oval
        ctrl = [
            (cx, cy - ry * 1.00),
            (cx + rx * 0.80, cy - ry * 0.80),
            (cx + rx * 0.98, cy - ry * 0.10),
            (cx + rx * 0.88, cy + ry * 0.48),
            (cx + rx * 0.52, cy + ry * 0.88),
            (cx, cy + ry * 1.02),
            (cx - rx * 0.52, cy + ry * 0.88),
            (cx - rx * 0.88, cy + ry * 0.48),
            (cx - rx * 0.98, cy - ry * 0.10),
            (cx - rx * 0.80, cy - ry * 0.80),
        ]
    return catmull_rom_closed(ctrl, steps_per_seg=10)


def draw_back_hair(canvas: Image.Image, spec: CharacterSpec, cx: float, cy: float, rx: float, ry: float, hair_rgb):
    style = spec.hair_style
    mask = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(mask)
    poly_outlines = []

    if style in ("long_waves", "wavy_shoulder", "flowing_copper", "straight_long"):
        bottom_y = cy + ry * (2.10 if style in ("long_waves", "flowing_copper", "straight_long") else 1.56)
        spread = rx * (1.58 if style in ("long_waves", "flowing_copper") else 1.38)
        pts = catmull_rom_closed([
            (cx, cy - ry * 1.24),
            (cx + rx * 1.24, cy - ry * 0.72),
            (cx + spread * 0.96, cy + ry * 0.35),
            (cx + spread, bottom_y - 30),
            (cx + spread * 0.72, bottom_y + 20),
            (cx, bottom_y - 10),
            (cx - spread * 0.72, bottom_y + 20),
            (cx - spread, bottom_y - 30),
            (cx - spread * 0.96, cy + ry * 0.35),
            (cx - rx * 1.24, cy - ry * 0.72),
        ], 10)
        d.polygon(pts, fill=255)
        poly_outlines.append(pts)
    elif style in ("bob", "retro_bob", "pageboy"):
        bottom_y = cy + ry * 1.18
        pts = catmull_rom_closed([
            (cx, cy - ry * 1.22),
            (cx + rx * 1.25, cy - ry * 0.65),
            (cx + rx * 1.36, cy + ry * 0.38),
            (cx + rx * 1.10, bottom_y),
            (cx, bottom_y - 12),
            (cx - rx * 1.10, bottom_y),
            (cx - rx * 1.36, cy + ry * 0.38),
            (cx - rx * 1.25, cy - ry * 0.65),
        ], 10)
        d.polygon(pts, fill=255)
        poly_outlines.append(pts)
    elif style in ("high_bun", "updo_pearl", "kerchief_bun"):
        bun_y = cy - ry * 1.34
        d.ellipse([cx - rx * 0.54, bun_y - ry * 0.42, cx + rx * 0.54, bun_y + ry * 0.34], fill=255)
        d.ellipse([cx - rx * 1.14, cy - ry * 1.12, cx + rx * 1.14, cy + ry * 0.45], fill=255)
    elif style == "low_chignon":
        d.ellipse([cx - rx * 1.16, cy - ry * 1.14, cx + rx * 1.16, cy + ry * 0.72], fill=255)
        d.ellipse([cx + rx * 0.45, cy + ry * 0.48, cx + rx * 1.34, cy + ry * 1.22], fill=255)
        d.ellipse([cx - rx * 1.34, cy + ry * 0.48, cx - rx * 0.45, cy + ry * 1.22], fill=255)
    elif style == "ponytail":
        d.ellipse([cx - rx * 1.16, cy - ry * 1.16, cx + rx * 1.16, cy + ry * 0.55], fill=255)
        tail = catmull_rom_closed([
            (cx + rx * 0.78, cy + ry * 0.25),
            (cx + rx * 1.52, cy + ry * 0.55),
            (cx + rx * 1.68, cy + ry * 1.36),
            (cx + rx * 1.18, cy + ry * 1.48),
            (cx + rx * 0.84, cy + ry * 0.92),
        ], 8)
        d.polygon(tail, fill=255)
        poly_outlines.append(tail)
    elif style == "side_braid":
        d.ellipse([cx - rx * 1.18, cy - ry * 1.16, cx + rx * 1.18, cy + ry * 0.68], fill=255)
        bx, by = cx - rx * 0.90, cy + ry * 0.55
        for k in range(5):
            seg_y = by + k * 42
            seg_x = bx - k * 8 + (6 if k % 2 == 0 else -6)
            d.ellipse([seg_x - 32, seg_y - 26, seg_x + 32, seg_y + 26], fill=255)
    elif style == "curly_afro":
        rng = random.Random(spec.seed + 71)
        for ang_deg in range(-200, 30, 18):
            ang = math.radians(ang_deg)
            rad_x = rx * (1.28 + rng.uniform(-0.08, 0.14))
            rad_y = ry * (1.24 + rng.uniform(-0.08, 0.14))
            px = cx + math.cos(ang) * rad_x
            py = cy + math.sin(ang) * rad_y - ry * 0.12
            r_puff = rx * rng.uniform(0.36, 0.48)
            d.ellipse([px - r_puff, py - r_puff, px + r_puff, py + r_puff], fill=255)
        d.ellipse([cx - rx * 1.26, cy - ry * 1.15, cx + rx * 1.26, cy + ry * 0.85], fill=255)
    elif style in ("medium_shag", "messy_artist"):
        pts = catmull_rom_closed([
            (cx, cy - ry * 1.28),
            (cx + rx * 1.26, cy - ry * 0.72),
            (cx + rx * 1.32, cy + ry * 0.35),
            (cx + rx * 1.14, cy + ry * 1.05),
            (cx + rx * 0.70, cy + ry * 0.88),
            (cx - rx * 0.70, cy + ry * 0.88),
            (cx - rx * 1.14, cy + ry * 1.05),
            (cx - rx * 1.32, cy + ry * 0.35),
            (cx - rx * 1.26, cy - ry * 0.72),
        ], 8)
        d.polygon(pts, fill=255)
        poly_outlines.append(pts)
    elif style == "receding_elder":
        d.ellipse([cx - rx * 1.12, cy - ry * 0.78, cx + rx * 1.12, cy + ry * 0.38], fill=255)
    else:
        top_mult = 1.24 if style not in ("crew",) else 1.10
        side_mult = 1.16 if style not in ("crew",) else 1.06
        d.ellipse([cx - rx * side_mult, cy - ry * top_mult, cx + rx * side_mult, cy + ry * 0.42], fill=255)

    back_col = shade(hair_rgb, 0.68, warm_shift=-0.1)
    paint_shaded_mask(
        canvas,
        mask,
        back_col,
        light_pos=(cx - rx * 1.1, cy - ry * 0.9),
        light_radius=rx * 3.1,
        highlight_rgb=shade(hair_rgb, 0.95, warm_shift=0.15),
        shadow_rgb=shade(hair_rgb, 0.45, warm_shift=-0.2),
        rim_left=0.22,
        noise_amp=4.0,
        rng_seed=spec.seed + 11,
    )

    cd = ImageDraw.Draw(canvas, "RGBA")
    for pts in poly_outlines:
        draw_smooth_polyline(cd, pts + [pts[0]], INK_SOFT, 4.0)


def draw_torso_and_outfit(
    canvas: Image.Image,
    spec: CharacterSpec,
    cx: float,
    cy: float,
    rx: float,
    ry: float,
    skin_rgb: Tuple[int, int, int],
):
    neck_top = cy + ry * 0.76
    shoulder_y = cy + ry * 1.44
    # Natural storybook shoulder proportions (matching char_alina & char_matvey!)
    sw = rx * (2.34 if spec.gender == "M" else 2.08)
    if spec.outfit in ("parka", "peacoat", "overcoat", "evening_stole"):
        sw *= 1.05

    outfit_rgb = hex_rgb(spec.outfit_color)
    inner_rgb = hex_rgb(spec.inner_color)
    scarf_rgb = hex_rgb(spec.scarf_color)

    # 1. Gracefully sloped natural shoulders & torso silhouette
    torso_pts = catmull_rom_closed([
        (cx - rx * 0.48, shoulder_y - 26),
        (cx, shoulder_y - 12),
        (cx + rx * 0.48, shoulder_y - 26),
        (cx + sw * 0.72, shoulder_y + 30),
        (cx + sw * 1.02, shoulder_y + 130),
        (cx + sw * 1.10, H + 18),
        (cx, H + 26),
        (cx - sw * 1.10, H + 18),
        (cx - sw * 1.02, shoulder_y + 130),
        (cx - sw * 0.72, shoulder_y + 30),
    ], 10)

    torso_mask = Image.new("L", (W, H), 0)
    td = ImageDraw.Draw(torso_mask)
    td.polygon(torso_pts, fill=255)

    # Paint main garment body
    paint_shaded_mask(
        canvas,
        torso_mask,
        outfit_rgb,
        light_pos=(cx - sw * 0.65, shoulder_y + 40),
        light_radius=sw * 2.15,
        highlight_rgb=shade(outfit_rgb, 1.32, warm_shift=0.30),
        shadow_rgb=shade(outfit_rgb, 0.56, warm_shift=-0.10),
        rim_left=0.34,
        noise_amp=5.0,
        rng_seed=spec.seed + 21,
    )

    # Draw outer torso contour BEFORE neck/collar/scarf so no line ever cuts across the throat!
    cd = ImageDraw.Draw(canvas, "RGBA")
    draw_smooth_polyline(cd, torso_pts + [torso_pts[0]], INK, 4.8)

    # Subtle draped sleeve fold creases (opaque deep fabric shadow — zero alpha pinholes!)
    crease_col = rgba(mix_rgb(outfit_rgb, shade(outfit_rgb, 0.32), 0.58), 255)
    for side in (-1, 1):
        sleeve_pts = quad_bezier(
            (cx + side * sw * 0.60, shoulder_y + 150),
            (cx + side * sw * 0.66, shoulder_y + 260),
            (cx + side * sw * 0.58, H - 5),
            12,
        )
        draw_smooth_polyline(cd, sleeve_pts, crease_col, 4.2)

    # 2. Inner neck + chest V / collar (layered cleanly OVER torso outline!)
    neck_w = rx * (0.40 if spec.gender == "M" else 0.34)
    neck_mask = Image.new("L", (W, H), 0)
    nd = ImageDraw.Draw(neck_mask)
    neck_pts = [
        (cx - neck_w, neck_top - 10),
        (cx + neck_w, neck_top - 10),
        (cx + neck_w * 1.24, shoulder_y + 46),
        (cx, shoulder_y + 76),
        (cx - neck_w * 1.24, shoulder_y + 46),
    ]
    nd.polygon(neck_pts, fill=255)
    paint_shaded_mask(
        canvas,
        neck_mask,
        skin_rgb,
        light_pos=(cx - rx * 0.45, neck_top + 35),
        light_radius=rx * 1.3,
        highlight_rgb=shade(skin_rgb, 1.15, warm_shift=0.2),
        shadow_rgb=shade(skin_rgb, 0.72, warm_shift=0.1),
        noise_amp=2.5,
        rng_seed=spec.seed + 22,
    )
    # Warm cast shadow of chin onto neck
    add_soft_blob(
        canvas,
        cx + 4,
        neck_top + 28,
        neck_w * 1.18,
        ry * 0.36,
        shade(skin_rgb, 0.56, warm_shift=0.2),
        165,
        clip_mask=neck_mask,
        blur=12.0,
    )
    draw_smooth_polyline(cd, [(cx - neck_w, neck_top + 8), (cx - neck_w * 1.08, shoulder_y + 10)], INK_SOFT, 3.8)
    draw_smooth_polyline(cd, [(cx + neck_w, neck_top + 8), (cx + neck_w * 1.08, shoulder_y + 10)], INK_SOFT, 3.8)

    # 3. Garment-specific architectural detailing!
    ot = spec.outfit

    def paint_subpoly(pts, col, seed_off=0, outline_w=4.0, rim=0.15):
        sm = Image.new("L", (W, H), 0)
        ImageDraw.Draw(sm).polygon(pts, fill=255)
        paint_shaded_mask(
            canvas,
            sm,
            col,
            light_pos=(cx - sw * 0.55, shoulder_y + 30),
            light_radius=sw * 1.9,
            highlight_rgb=shade(col, 1.28, warm_shift=0.25),
            shadow_rgb=shade(col, 0.58, warm_shift=-0.1),
            rim_left=rim,
            noise_amp=5.0,
            rng_seed=spec.seed + 30 + seed_off,
        )
        if outline_w > 0:
            draw_smooth_polyline(ImageDraw.Draw(canvas, "RGBA"), pts + [pts[0]], INK_SOFT, outline_w)
        return sm

    # Inner V-shirt / turtleneck / sweater insert
    if ot in ("trench", "overcoat", "peacoat", "cardigan", "vest_tie", "leather", "denim", "uniform", "blazer", "evening_stole", "hoodie_jacket"):
        v_depth = shoulder_y + (195 if ot in ("cardigan", "vest_tie", "blazer", "trench") else 135)
        inner_v = [
            (cx - neck_w * 1.18, shoulder_y - 12),
            (cx + neck_w * 1.18, shoulder_y - 12),
            (cx + neck_w * 0.96, v_depth * 0.52 + shoulder_y * 0.48),
            (cx, v_depth),
            (cx - neck_w * 0.96, v_depth * 0.52 + shoulder_y * 0.48),
        ]
        paint_subpoly(inner_v, inner_rgb, seed_off=1, outline_w=3.5, rim=0.05)

    # Turtleneck ribbed collar
    if ot in ("turtleneck", "peacoat") or (ot in ("overcoat", "leather") and spec.seed % 3 == 0):
        tn_col = outfit_rgb if ot == "turtleneck" else inner_rgb
        tn_pts = catmull_rom_closed([
            (cx - neck_w * 1.14, neck_top + 46),
            (cx, neck_top + 56),
            (cx + neck_w * 1.14, neck_top + 46),
            (cx + neck_w * 1.26, shoulder_y + 24),
            (cx, shoulder_y + 42),
            (cx - neck_w * 1.26, shoulder_y + 24),
        ], 8)
        paint_subpoly(tn_pts, tn_col, seed_off=2, outline_w=4.0, rim=0.15)
        # Vertical rib lines (opaque shaded fabric tone)
        rib_col = rgba(mix_rgb(tn_col, shade(tn_col, 0.48), 0.55), 255)
        for dx in range(-int(neck_w * 0.95), int(neck_w * 0.98), 16):
            cd.line([(cx + dx, neck_top + 54), (cx + dx * 1.06, shoulder_y + 28)], fill=rib_col, width=3)

    # Cable knit texture for turtleneck / cardigan / sweater
    if ot in ("turtleneck", "sweater", "cardigan"):
        kn = Image.new("RGBA", (W, H), (0, 0, 0, 0))
        kd = ImageDraw.Draw(kn)
        dark_k = rgba(shade(outfit_rgb, 0.62), 130)
        lite_k = rgba(shade(outfit_rgb, 1.24, warm_shift=0.2), 115)
        for col_x in range(int(cx - sw * 0.8), int(cx + sw * 0.85), 54):
            for y_pos in range(int(shoulder_y + 30), H, 42):
                kd.arc([col_x - 18, y_pos - 16, col_x + 18, y_pos + 22], 20, 160, fill=dark_k, width=5)
                kd.arc([col_x - 16, y_pos - 19, col_x + 16, y_pos + 19], 200, 340, fill=lite_k, width=4)
        # Clip knit to torso
        ka = np.asarray(kn.split()[3], dtype=np.float32) * (np.asarray(torso_mask, dtype=np.float32) / 255.0)
        kn.putalpha(Image.fromarray(np.clip(ka, 0, 255).astype(np.uint8), mode="L"))
        canvas.alpha_composite(kn)

    # Lapels & structured collars
    if ot in ("trench", "overcoat", "peacoat", "blazer", "leather"):
        lapel_col = shade(outfit_rgb, 1.08, warm_shift=0.1)
        for side in (-1, 1):
            lapel = [
                (cx + side * neck_w * 1.15, shoulder_y - 16),
                (cx + side * (neck_w * 2.28), shoulder_y + 38),
                (cx + side * (neck_w * 1.72), shoulder_y + 105),
                (cx + side * (neck_w * 2.05), shoulder_y + 126),
                (cx + side * 12, shoulder_y + 215),
                (cx + side * (neck_w * 0.92), shoulder_y + 84),
            ]
            paint_subpoly(lapel, lapel_col, seed_off=4 + side, outline_w=4.0, rim=0.18 if side == -1 else 0.0)
        # Double or single row of brass/horn buttons
        btn_col = (196, 152, 74) if ot in ("peacoat", "trench") else shade(outfit_rgb, 0.45)
        cols = (-46, 46) if ot in ("peacoat", "trench") else (0,)
        for bx in cols:
            for by in (shoulder_y + 185, shoulder_y + 265, shoulder_y + 345):
                if by < H - 10:
                    cd.ellipse([cx + bx - 13, by - 13, cx + bx + 13, by + 13], fill=rgba(btn_col), outline=INK, width=3)
                    cd.ellipse([cx + bx - 6, by - 7, cx + bx - 1, by - 2], fill=(248, 224, 168, 190))

    elif ot == "denim":
        # Shearling cream collar!
        shear_col = (232, 218, 194)
        for side in (-1, 1):
            col_pts = catmull_rom_closed([
                (cx + side * neck_w * 1.02, shoulder_y - 20),
                (cx + side * neck_w * 2.35, shoulder_y + 14),
                (cx + side * neck_w * 2.10, shoulder_y + 102),
                (cx + side * neck_w * 0.72, shoulder_y + 115),
            ], 8)
            paint_subpoly(col_pts, shear_col, seed_off=6 + side, outline_w=4.0)
        # Contrast vertical denim stitching
        st_col = (210, 162, 92, 175)
        for sx in (-125, -45, 45, 125):
            cd.line([(cx + sx, shoulder_y + 95), (cx + sx, H)], fill=st_col, width=3)

    elif ot == "uniform":
        # Crisp railway/postal/station uniform with epaulettes, standing collar & brass buttons!
        gold = (212, 166, 72)
        for side in (-1, 1):
            ep = [
                (cx + side * neck_w * 1.45, shoulder_y - 2),
                (cx + side * sw * 0.84, shoulder_y + 26),
                (cx + side * sw * 0.80, shoulder_y + 62),
                (cx + side * neck_w * 1.38, shoulder_y + 34),
            ]
            paint_subpoly(ep, shade(outfit_rgb, 0.78), seed_off=8 + side, outline_w=3.5)
            # Gold trim stripe
            cd.line([ep[0], ep[1]], fill=rgba(gold, 225), width=5)
        # Standing collar
        collar = [
            (cx - neck_w * 1.24, shoulder_y - 28),
            (cx + neck_w * 1.24, shoulder_y - 28),
            (cx + neck_w * 1.38, shoulder_y + 36),
            (cx, shoulder_y + 52),
            (cx - neck_w * 1.38, shoulder_y + 36),
        ]
        paint_subpoly(collar, shade(outfit_rgb, 0.82), seed_off=10, outline_w=4.0)
        # Center placket + brass buttons + badge
        cd.line([(cx, shoulder_y + 52), (cx, H)], fill=INK_SOFT, width=4)
        for by in (shoulder_y + 110, shoulder_y + 185, shoulder_y + 260, shoulder_y + 335):
            cd.ellipse([cx - 12, by - 12, cx + 12, by + 12], fill=rgba(gold), outline=INK, width=3)
            cd.ellipse([cx - 5, by - 6, cx, by - 1], fill=(255, 240, 195, 210))
        # Chest winged railway badge
        bx, by = cx + sw * 0.36, shoulder_y + 135
        cd.rounded_rectangle([bx - 34, by - 16, bx + 34, by + 16], radius=6, fill=rgba(gold), outline=INK, width=3)
        cd.ellipse([bx - 9, by - 9, bx + 9, by + 9], fill=(150, 44, 42, 255))

    elif ot == "vest_tie":
        # Crisp collared shirt + tie/bow-tie + tailored vest
        shirt_col = inner_rgb
        # Shirt collar
        for side in (-1, 1):
            sh = [
                (cx + side * neck_w * 1.05, shoulder_y - 24),
                (cx + side * neck_w * 1.42, shoulder_y + 34),
                (cx + side * 12, shoulder_y + 54),
                (cx, shoulder_y + 26),
            ]
            paint_subpoly(sh, shirt_col, seed_off=12 + side, outline_w=3.5)
        # Tie or bow-tie
        tie_col = scarf_rgb
        if spec.seed % 2 == 0:
            # Bow tie
            for side in (-1, 1):
                bow = [
                    (cx, shoulder_y + 44),
                    (cx + side * 52, shoulder_y + 20),
                    (cx + side * 48, shoulder_y + 68),
                ]
                paint_subpoly(bow, tie_col, seed_off=14 + side, outline_w=3.5)
            cd.ellipse([cx - 14, shoulder_y + 32, cx + 14, shoulder_y + 58], fill=rgba(shade(tie_col, 0.85)), outline=INK, width=3)
        else:
            # Necktie
            tie = [
                (cx - 14, shoulder_y + 36),
                (cx + 14, shoulder_y + 36),
                (cx + 26, shoulder_y + 225),
                (cx, shoulder_y + 265),
                (cx - 26, shoulder_y + 225),
            ]
            paint_subpoly(tie, tie_col, seed_off=15, outline_w=3.5)
        # Vest buttons
        for by in (shoulder_y + 195, shoulder_y + 260, shoulder_y + 325):
            cd.ellipse([cx - 10, by - 10, cx + 10, by + 10], fill=(190, 148, 76, 255), outline=INK, width=3)

    elif ot == "chef":
        # Double-breasted crisp white chef jacket!
        lapel = [
            (cx - neck_w * 1.12, shoulder_y - 8),
            (cx + neck_w * 1.12, shoulder_y - 8),
            (cx + neck_w * 1.35, H),
            (cx - neck_w * 0.45, H),
        ]
        paint_subpoly(lapel, shade(outfit_rgb, 1.04), seed_off=16, outline_w=4.0)
        for bx in (-42, 54):
            for by in (shoulder_y + 115, shoulder_y + 185, shoulder_y + 255, shoulder_y + 325):
                cd.ellipse([cx + bx - 10, by - 10, cx + bx + 10, by + 10], fill=(56, 46, 42, 255), outline=INK, width=2)

    elif ot == "apron":
        # Baker's warm blouse + linen apron with straps & pocket
        apron_col = inner_rgb
        apron_pts = [
            (cx - sw * 0.44, shoulder_y + 88),
            (cx + sw * 0.44, shoulder_y + 88),
            (cx + sw * 0.62, H + 10),
            (cx - sw * 0.62, H + 10),
        ]
        # Straps
        for side in (-1, 1):
            strap = [
                (cx + side * sw * 0.38, shoulder_y - 6),
                (cx + side * sw * 0.50, shoulder_y + 4),
                (cx + side * sw * 0.44, shoulder_y + 105),
                (cx + side * sw * 0.30, shoulder_y + 105),
            ]
            paint_subpoly(strap, shade(apron_col, 0.94), seed_off=17 + side, outline_w=3.5)
        paint_subpoly(apron_pts, apron_col, seed_off=19, outline_w=4.0)
        # Apron front pocket + subtle flour dusting
        cd.rounded_rectangle([cx - 88, shoulder_y + 215, cx + 88, shoulder_y + 310], radius=12, outline=INK_SOFT, width=4)
        add_soft_blob(canvas, cx - 35, shoulder_y + 245, 58, 32, (255, 250, 242), 90, blur=14.0)

    elif ot == "parka":
        # Quilted horizontal seams + plush fur collar trim!
        quilt_col = rgba(mix_rgb(outfit_rgb, shade(outfit_rgb, 0.42), 0.58), 255)
        for qy in range(int(shoulder_y + 110), H, 78):
            cd.line([(cx - sw * 0.95, qy), (cx + sw * 0.95, qy)], fill=quilt_col, width=4)
        cd.line([(cx, shoulder_y + 55), (cx, H)], fill=INK, width=5)
        # Fur collar clouds
        fur_col = (218, 198, 172)
        fur_mask = Image.new("L", (W, H), 0)
        fd = ImageDraw.Draw(fur_mask)
        for i in range(11):
            t = i / 10.0
            ang = math.pi * (0.08 + 0.84 * t)
            fx = cx + math.cos(ang) * neck_w * 2.25
            fy = shoulder_y + 8 + math.sin(ang) * 58
            fd.ellipse([fx - 42, fy - 34, fx + 42, fy + 34], fill=255)
        paint_shaded_mask(
            canvas,
            fur_mask,
            fur_col,
            light_pos=(cx - 120, shoulder_y - 20),
            light_radius=260,
            highlight_rgb=(248, 238, 222),
            shadow_rgb=(150, 128, 102),
            noise_amp=8.0,
            rng_seed=spec.seed + 29,
        )

    elif ot == "shawl":
        # Draped woven embroidered shawl across shoulders!
        sh_pts = catmull_rom_closed([
            (cx - neck_w * 1.15, shoulder_y - 18),
            (cx + neck_w * 1.15, shoulder_y - 18),
            (cx + sw * 0.92, shoulder_y + 42),
            (cx + sw * 0.84, shoulder_y + 225),
            (cx, shoulder_y + 305),
            (cx - sw * 0.84, shoulder_y + 225),
            (cx - sw * 0.92, shoulder_y + 42),
        ], 10)
        sm = paint_subpoly(sh_pts, scarf_rgb, seed_off=21, outline_w=4.0, rim=0.25)
        # Embroidered border trim
        trim_col = (232, 186, 98, 210)
        for k in range(-6, 7):
            px = cx + k * 42
            py = shoulder_y + 245 - abs(k) * 14
            cd.ellipse([px - 8, py - 8, px + 8, py + 8], fill=trim_col)

    elif ot == "hoodie_jacket":
        # Cozy hoodie collar peeking out of open utility jacket
        hood_col = inner_rgb
        hood_pts = catmull_rom_closed([
            (cx - neck_w * 1.85, shoulder_y - 24),
            (cx, shoulder_y - 42),
            (cx + neck_w * 1.85, shoulder_y - 24),
            (cx + neck_w * 2.15, shoulder_y + 56),
            (cx, shoulder_y + 92),
            (cx - neck_w * 2.15, shoulder_y + 56),
        ], 8)
        paint_subpoly(hood_pts, hood_col, seed_off=23, outline_w=4.0)
        # Drawstrings
        for side in (-1, 1):
            cd.line(
                [(cx + side * 26, shoulder_y + 72), (cx + side * 34, shoulder_y + 185)],
                fill=(240, 232, 216, 230),
                width=6,
            )

    # 4. Scarves & Stoles (Layered cleanly over collar/shoulders!)
    draw_scarf(canvas, spec, cx, shoulder_y, neck_w, sw, scarf_rgb)

    # 5. Story-specific signature props on chest/shoulders!
    draw_story_prop(canvas, spec, cx, cy, rx, ry, shoulder_y, sw)


def draw_scarf(canvas: Image.Image, spec: CharacterSpec, cx: float, shoulder_y: float, neck_w: float, sw: float, scarf_rgb):
    st = spec.scarf_style
    if st == "none":
        return

    cd = ImageDraw.Draw(canvas, "RGBA")

    if st == "fur_stole":
        # Glamorous plush cream/champagne fur stole wrapped around shoulders (Opera Singer!)
        stole_mask = Image.new("L", (W, H), 0)
        sd = ImageDraw.Draw(stole_mask)
        pts = catmull_rom_closed([
            (cx - sw * 0.88, shoulder_y + 18),
            (cx - neck_w * 1.1, shoulder_y - 16),
            (cx + neck_w * 1.1, shoulder_y - 16),
            (cx + sw * 0.88, shoulder_y + 18),
            (cx + sw * 0.94, shoulder_y + 115),
            (cx + sw * 0.32, shoulder_y + 150),
            (cx, shoulder_y + 135),
            (cx - sw * 0.32, shoulder_y + 150),
            (cx - sw * 0.94, shoulder_y + 115),
        ], 10)
        sd.polygon(pts, fill=255)
        paint_shaded_mask(
            canvas,
            stole_mask,
            scarf_rgb,
            light_pos=(cx - 140, shoulder_y),
            light_radius=340,
            highlight_rgb=shade(scarf_rgb, 1.25, warm_shift=0.3),
            shadow_rgb=shade(scarf_rgb, 0.72, warm_shift=0.1),
            rim_left=0.28,
            noise_amp=8.0,
            rng_seed=spec.seed + 41,
        )
        # Soft fur wisps (opaque shaded fur tone)
        wisp_col = rgba(mix_rgb(scarf_rgb, shade(scarf_rgb, 0.58), 0.45), 255)
        for k in range(-9, 10):
            wx = cx + k * 28
            wy = shoulder_y + 52 + abs(k) * 4
            cd.line([(wx, wy), (wx + 10, wy + 34)], fill=wisp_col, width=3)
        draw_smooth_polyline(cd, pts + [pts[0]], INK_SOFT, 4.0)
        return

    if st == "neckerchief":
        # Tied chef / retro silk neckerchief
        nk_pts = [
            (cx - neck_w * 1.18, shoulder_y - 24),
            (cx + neck_w * 1.18, shoulder_y - 24),
            (cx + neck_w * 1.26, shoulder_y + 24),
            (cx, shoulder_y + 74),
            (cx - neck_w * 1.26, shoulder_y + 24),
        ]
        sm = Image.new("L", (W, H), 0)
        ImageDraw.Draw(sm).polygon(nk_pts, fill=255)
        paint_shaded_mask(canvas, sm, scarf_rgb, (cx - 60, shoulder_y), 180, noise_amp=4.0, rng_seed=spec.seed + 42)
        draw_smooth_polyline(cd, nk_pts + [nk_pts[0]], INK_SOFT, 3.8)
        return

    if st == "silk":
        # Draped flowing theatre silk scarf
        wrap = catmull_rom_closed([
            (cx - neck_w * 1.38, shoulder_y - 26),
            (cx, shoulder_y - 12),
            (cx + neck_w * 1.38, shoulder_y - 26),
            (cx + neck_w * 1.56, shoulder_y + 42),
            (cx, shoulder_y + 82),
            (cx - neck_w * 1.56, shoulder_y + 42),
        ], 8)
        tail = [
            (cx + neck_w * 0.45, shoulder_y + 48),
            (cx + neck_w * 1.48, shoulder_y + 44),
            (cx + neck_w * 1.72, shoulder_y + 265),
            (cx + neck_w * 0.65, shoulder_y + 285),
        ]
        sm = Image.new("L", (W, H), 0)
        sd = ImageDraw.Draw(sm)
        sd.polygon(tail, fill=255)
        sd.polygon(wrap, fill=255)
        paint_shaded_mask(
            canvas,
            sm,
            scarf_rgb,
            (cx - 80, shoulder_y + 10),
            260,
            highlight_rgb=shade(scarf_rgb, 1.38, warm_shift=0.35),
            shadow_rgb=shade(scarf_rgb, 0.58),
            rim_left=0.25,
            noise_amp=3.0,
            rng_seed=spec.seed + 43,
        )
        draw_smooth_polyline(cd, tail + [tail[0]], INK_SOFT, 3.5)
        draw_smooth_polyline(cd, wrap + [wrap[0]], INK_SOFT, 4.0)
        return

    # Cozy winter wrap scarves: plaid / striped / knit / starry
    # Hanging tail first
    tail = [
        (cx + neck_w * 0.25, shoulder_y + 40),
        (cx + neck_w * 1.35, shoulder_y + 38),
        (cx + neck_w * 1.44, shoulder_y + 275),
        (cx + neck_w * 0.28, shoulder_y + 275),
    ]
    wrap = catmull_rom_closed([
        (cx - neck_w * 1.48, shoulder_y - 38),
        (cx, shoulder_y - 16),
        (cx + neck_w * 1.48, shoulder_y - 38),
        (cx + neck_w * 1.74, shoulder_y + 36),
        (cx, shoulder_y + 84),
        (cx - neck_w * 1.74, shoulder_y + 36),
    ], 10)

    sm = Image.new("L", (W, H), 0)
    sd = ImageDraw.Draw(sm)
    sd.polygon(tail, fill=255)
    sd.polygon(wrap, fill=255)

    paint_shaded_mask(
        canvas,
        sm,
        scarf_rgb,
        (cx - 110, shoulder_y),
        270,
        highlight_rgb=shade(scarf_rgb, 1.28, warm_shift=0.25),
        shadow_rgb=shade(scarf_rgb, 0.56, warm_shift=-0.1),
        rim_left=0.28,
        noise_amp=6.5,
        rng_seed=spec.seed + 44,
    )

    # Pattern overlay clipped to scarf mask!
    pat = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    pd = ImageDraw.Draw(pat)
    accent_stripe = shade(scarf_rgb, 1.45, warm_shift=0.55)
    dark_stripe = shade(scarf_rgb, 0.45)

    if st == "plaid":
        for x in range(int(cx - 220), int(cx + 220), 34):
            pd.line([(x, shoulder_y - 60), (x, shoulder_y + 300)], fill=rgba(dark_stripe, 115), width=8)
            pd.line([(x + 12, shoulder_y - 60), (x + 12, shoulder_y + 300)], fill=rgba(accent_stripe, 130), width=3)
        for y in range(int(shoulder_y - 50), int(shoulder_y + 295), 34):
            pd.line([(cx - 220, y), (cx + 220, y)], fill=rgba(dark_stripe, 115), width=8)
            pd.line([(cx - 220, y + 12), (cx + 220, y + 12)], fill=rgba(accent_stripe, 130), width=3)
    elif st == "striped":
        for y in range(int(shoulder_y - 45), int(shoulder_y + 285), 28):
            pd.line([(cx - 220, y), (cx + 220, y)], fill=rgba(accent_stripe, 165), width=9)
    elif st == "starry":
        # Astronomer's golden constellation stars!
        rng = random.Random(spec.seed + 45)
        star_pts = []
        for _ in range(18):
            sx = cx + rng.uniform(-140, 140)
            sy = shoulder_y + rng.uniform(-25, 250)
            star_pts.append((sx, sy))
            r_s = rng.uniform(3, 6)
            pd.ellipse([sx - r_s, sy - r_s, sx + r_s, sy + r_s], fill=(248, 224, 148, 230))
        for i in range(0, len(star_pts) - 1, 2):
            pd.line([star_pts[i], star_pts[i + 1]], fill=(248, 224, 148, 95), width=2)
    else:  # knit ribs
        for x in range(int(cx - 200), int(cx + 200), 18):
            pd.line([(x, shoulder_y - 50), (x, shoulder_y + 290)], fill=rgba(dark_stripe, 80), width=3)

    pa = np.asarray(pat.split()[3], dtype=np.float32) * (np.asarray(sm, dtype=np.float32) / 255.0)
    pat.putalpha(Image.fromarray(np.clip(pa, 0, 255).astype(np.uint8), mode="L"))
    canvas.alpha_composite(pat)

    # Fringe tassels at bottom of scarf tail
    for fx in range(int(cx + neck_w * 0.34), int(cx + neck_w * 1.40), 14):
        cd.line([(fx, shoulder_y + 272), (fx, shoulder_y + 306)], fill=rgba(shade(scarf_rgb, 0.85)), width=5)

    draw_smooth_polyline(cd, tail + [tail[0]], INK_SOFT, 4.0)
    draw_smooth_polyline(cd, wrap + [wrap[0]], INK, 4.5)


def draw_story_prop(canvas: Image.Image, spec: CharacterSpec, cx: float, cy: float, rx: float, ry: float, shoulder_y: float, sw: float):
    prop = spec.story_prop
    if prop == "none":
        return
    cd = ImageDraw.Draw(canvas, "RGBA")

    if prop == "pocket_watch_chain":
        # Clockmaker's gleaming brass watch chain draped across vest
        pts = quad_bezier(
            (cx - 96, shoulder_y + 210),
            (cx - 4, shoulder_y + 266),
            (cx + 96, shoulder_y + 210),
            20,
        )
        draw_smooth_polyline(cd, pts, (112, 74, 24, 255), 8.0)
        draw_smooth_polyline(cd, pts, (238, 194, 96, 255), 4.5)
        # Brass fob charm in center
        cd.ellipse([cx - 18, shoulder_y + 242, cx + 18, shoulder_y + 278], fill=(224, 178, 82, 255), outline=INK, width=3)
        cd.ellipse([cx - 10, shoulder_y + 250, cx + 10, shoulder_y + 270], fill=(248, 240, 220, 255))

    elif prop == "antique_book":
        # Bookseller holding a warm leather-bound antique book (inspired by Alina's sketchbook!)
        book_pts = [
            (cx - sw * 0.64, shoulder_y + 170),
            (cx - sw * 0.04, shoulder_y + 205),
            (cx + sw * 0.04, H + 10),
            (cx - sw * 0.56, H + 10),
        ]
        bm = Image.new("L", (W, H), 0)
        ImageDraw.Draw(bm).polygon(book_pts, fill=255)
        paint_shaded_mask(canvas, bm, (124, 62, 42), (cx - 150, shoulder_y + 180), 220, noise_amp=5.0, rng_seed=spec.seed + 51)
        draw_smooth_polyline(cd, book_pts + [book_pts[0]], INK, 4.5)
        # Gold spine bands & cream page block
        cd.line([(cx - sw * 0.60, shoulder_y + 215), (cx - sw * 0.02, shoulder_y + 248)], fill=(228, 188, 96, 230), width=6)
        cd.line([(cx - sw * 0.56, shoulder_y + 315), (cx + sw * 0.01, shoulder_y + 345)], fill=(228, 188, 96, 230), width=6)

    elif prop == "botanical_sprig":
        # Botanist's fresh green leafy sprig tucked in lapel pocket!
        px, py = cx + sw * 0.36, shoulder_y + 165
        # Pocket slit
        cd.line([(px - 38, py + 18), (px + 38, py + 12)], fill=INK, width=5)
        # Stem & leaves
        cd.line([(px, py + 14), (px + 14, py - 68)], fill=(58, 98, 52, 255), width=6)
        for lx, ly, ang in [(-18, -18, -35), (22, -26, 35), (-14, -46, -28), (24, -54, 28), (14, -74, 8)]:
            leaf = [
                (px + lx, py + ly),
                (px + lx + (18 if ang > 0 else -18), py + ly - 16),
                (px + lx + (6 if ang > 0 else -6), py + ly - 32),
                (px + lx - (6 if ang > 0 else -6), py + ly - 12),
            ]
            cd.polygon(leaf, fill=(92, 154, 84, 255), outline=INK_SOFT)
        # Tiny bright citrus blossom
        cd.ellipse([px + 16, py - 42, px + 34, py - 24], fill=(246, 174, 62, 255), outline=INK_SOFT, width=2)

    elif prop == "saxophone_bell":
        # Jazz saxophonist's unmistakable gleaming brass saxophone with flared bell & pearl keys!
        # Lower bow + upright flared bell
        bow_pts = quad_bezier(
            (cx + sw * 0.22, shoulder_y + 155),
            (cx + sw * 0.14, H - 25),
            (cx + sw * 0.56, shoulder_y + 215),
            20,
        )
        draw_smooth_polyline(cd, bow_pts, INK, 42.0)
        draw_smooth_polyline(cd, bow_pts, (212, 162, 62, 255), 32.0)
        draw_smooth_polyline(cd, bow_pts, (252, 226, 134, 210), 12.0)
        # Flared golden bell opening
        bx, by = cx + sw * 0.58, shoulder_y + 196
        bell_poly = [
            (bx - 34, by + 58),
            (bx - 52, by - 22),
            (bx + 54, by - 4),
            (bx + 26, by + 68),
        ]
        bm = Image.new("L", (W, H), 0)
        ImageDraw.Draw(bm).polygon(bell_poly, fill=255)
        paint_shaded_mask(
            canvas,
            bm,
            (224, 174, 68),
            (bx - 24, by),
            110,
            highlight_rgb=(255, 240, 172),
            shadow_rgb=(128, 84, 26),
            noise_amp=2.0,
            rng_seed=spec.seed + 52,
        )
        draw_smooth_polyline(cd, bell_poly + [bell_poly[0]], INK, 4.0)
        cd.ellipse([bx - 52, by - 36, bx + 54, by + 10], fill=(116, 70, 22, 255), outline=(252, 226, 140, 255), width=6)
        cd.ellipse([bx - 52, by - 36, bx + 54, by + 10], outline=INK, width=3)
        # Pearl key buttons along the tube
        for ky in (shoulder_y + 210, shoulder_y + 246, shoulder_y + 282):
            cd.ellipse([cx + sw * 0.17 - 9, ky - 9, cx + sw * 0.17 + 9, ky + 9], fill=(248, 244, 232, 255), outline=INK, width=3)

    elif prop == "mail_satchel":
        # Postmaster's leather crossbody strap + wax-sealed letter peeking from pocket!
        strap = [
            (cx - sw * 0.72, shoulder_y + 4),
            (cx - sw * 0.54, shoulder_y - 2),
            (cx + sw * 0.56, H + 10),
            (cx + sw * 0.32, H + 10),
        ]
        sm = Image.new("L", (W, H), 0)
        ImageDraw.Draw(sm).polygon(strap, fill=255)
        paint_shaded_mask(canvas, sm, (112, 66, 36), (cx - 100, shoulder_y + 80), 260, noise_amp=4.0, rng_seed=spec.seed + 53)
        draw_smooth_polyline(cd, strap + [strap[0]], INK, 4.0)
        # Cream envelope with red wax seal
        ex, ey = cx + sw * 0.34, shoulder_y + 148
        env = [(ex - 42, ey - 24), (ex + 42, ey - 32), (ex + 46, ey + 24), (ex - 38, ey + 30)]
        cd.polygon(env, fill=(244, 232, 206, 255), outline=INK)
        cd.line([env[0], (ex + 2, ey + 4), env[1]], fill=INK_SOFT, width=3)
        cd.ellipse([ex - 9, ey - 7, ex + 11, ey + 13], fill=(176, 44, 42, 255), outline=INK, width=2)

    elif prop == "chess_pin":
        # Chess grandmaster's silver knight lapel pin!
        px, py = cx + sw * 0.28, shoulder_y + 120
        cd.ellipse([px - 22, py - 22, px + 22, py + 22], fill=(42, 46, 56, 255), outline=(220, 212, 190, 255), width=3)
        knight = [
            (px - 8, py + 12),
            (px + 10, py + 12),
            (px + 8, py - 6),
            (px + 2, py - 14),
            (px - 10, py - 6),
            (px - 4, py + 2),
        ]
        cd.polygon(knight, fill=(238, 232, 216, 255))

    elif prop == "neck_headphones":
        # Cozy over-ear headphones resting around neck (Meteorologist / passengers)
        neck_w_local = rx * (0.43 if spec.gender == "M" else 0.36)
        for side in (-1, 1):
            hx = cx + side * (neck_w_local * 1.42)
            hy = shoulder_y + 42
            cd.rounded_rectangle([hx - 24, hy - 34, hx + 24, hy + 34], radius=14, fill=(64, 72, 84, 255), outline=INK, width=4)
            cd.rounded_rectangle([hx - 14, hy - 22, hx + 14, hy + 22], radius=8, fill=(198, 166, 114, 255))

    elif prop == "bread_loaf":
        # Warm golden braided loaf tucked in bakery owner's arm
        loaf = catmull_rom_closed([
            (cx - sw * 0.68, shoulder_y + 245),
            (cx - sw * 0.25, shoulder_y + 215),
            (cx + sw * 0.04, shoulder_y + 265),
            (cx - sw * 0.14, H + 15),
            (cx - sw * 0.68, H + 15),
        ], 8)
        lm = Image.new("L", (W, H), 0)
        ImageDraw.Draw(lm).polygon(loaf, fill=255)
        paint_shaded_mask(canvas, lm, (206, 140, 68), (cx - 120, shoulder_y + 240), 170, noise_amp=6.0, rng_seed=spec.seed + 54)
        draw_smooth_polyline(cd, loaf + [loaf[0]], INK, 4.0)
        for s in range(3):
            sx = cx - sw * 0.50 + s * 46
            sy = shoulder_y + 255 + s * 16
            cd.line([(sx, sy), (sx + 28, sy - 18)], fill=(138, 78, 28, 200), width=5)


def draw_face_and_features(
    canvas: Image.Image,
    spec: CharacterSpec,
    cx: float,
    cy: float,
    rx: float,
    ry: float,
    skin_rgb: Tuple[int, int, int],
    hair_rgb: Tuple[int, int, int],
):
    cd = ImageDraw.Draw(canvas, "RGBA")

    # 1. Ears (behind face contour)
    ear_y = cy + ry * 0.06
    ear_rx, ear_ry = rx * 0.21, ry * 0.25
    ear_mask = Image.new("L", (W, H), 0)
    ed = ImageDraw.Draw(ear_mask)
    for side in (-1, 1):
        ex = cx + side * (rx * 0.96)
        ed.ellipse([ex - ear_rx, ear_y - ear_ry, ex + ear_rx, ear_y + ear_ry], fill=255)
    paint_shaded_mask(
        canvas,
        ear_mask,
        shade(skin_rgb, 0.93, warm_shift=0.15),
        light_pos=(cx - rx, ear_y - 20),
        light_radius=rx * 2.2,
        noise_amp=3.0,
        rng_seed=spec.seed + 61,
    )
    for side in (-1, 1):
        ex = cx + side * (rx * 0.96)
        cd.arc(
            [ex - ear_rx, ear_y - ear_ry, ex + ear_rx, ear_y + ear_ry],
            start=260 if side == 1 else 80,
            end=110 if side == 1 else 280,
            fill=INK_SOFT,
            width=4,
        )
        # Inner ear curve
        cd.arc(
            [ex - ear_rx * 0.52, ear_y - ear_ry * 0.55, ex + ear_rx * 0.52, ear_y + ear_ry * 0.55],
            start=270 if side == 1 else 90,
            end=90 if side == 1 else 270,
            fill=rgba(shade(skin_rgb, 0.68, warm_shift=0.2), 185),
            width=3,
        )
        # Earrings!
        if spec.earrings == "pearl":
            ey_e = ear_y + ear_ry * 0.98
            cd.ellipse([ex - 9, ey_e - 9, ex + 9, ey_e + 9], fill=(248, 242, 232, 255), outline=INK_SOFT, width=2)
            cd.ellipse([ex - 4, ey_e - 5, ex, ey_e - 1], fill=(255, 255, 255, 230))
        elif spec.earrings == "gold_hoop":
            ey_e = ear_y + ear_ry * 1.05
            cd.ellipse([ex - 13, ey_e - 13, ex + 13, ey_e + 13], outline=(228, 184, 86, 255), width=4)
        elif spec.earrings == "stud":
            ey_e = ear_y + ear_ry * 0.80
            cd.ellipse([ex - 5, ey_e - 5, ex + 5, ey_e + 5], fill=(238, 206, 118, 255), outline=INK_SOFT, width=2)

    # 2. Main Face Contour + Warm Multi-Tone Shading
    face_pts = build_face_polygon(cx, cy, rx, ry, spec.face_shape)
    face_mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(face_mask).polygon(face_pts, fill=255)

    paint_shaded_mask(
        canvas,
        face_mask,
        skin_rgb,
        light_pos=(cx - rx * 0.48, cy - ry * 0.32),
        light_radius=rx * 2.15,
        highlight_rgb=shade(skin_rgb, 1.18, warm_shift=0.22),
        shadow_rgb=shade(skin_rgb, 0.80, warm_shift=0.14),
        rim_left=0.26,
        noise_amp=3.2,
        rng_seed=spec.seed + 62,
    )

    # Rosy warm cheek blush & gentle temple/jaw shading (classic cozy storybook look!)
    blush_col = mix_rgb(skin_rgb, (224, 112, 98), 0.44)
    blush_alpha = 95 if spec.gender == "F" or spec.age == "young" else 62
    for side in (-1, 1):
        add_soft_blob(
            canvas,
            cx + side * rx * 0.54,
            cy + ry * 0.22,
            rx * 0.30,
            ry * 0.17,
            blush_col,
            blush_alpha,
            clip_mask=face_mask,
            blur=18.0,
        )
    # Subtle warm blush across nose bridge
    add_soft_blob(
        canvas,
        cx,
        cy + ry * 0.16,
        rx * 0.22,
        ry * 0.09,
        blush_col,
        int(blush_alpha * 0.55),
        clip_mask=face_mask,
        blur=14.0,
    )
    # Soft right-side jawline contour shadow
    add_soft_blob(
        canvas,
        cx + rx * 0.78,
        cy + ry * 0.46,
        rx * 0.42,
        ry * 0.52,
        shade(skin_rgb, 0.68, warm_shift=-0.05),
        75,
        clip_mask=face_mask,
        blur=22.0,
    )

    # Freckles if enabled
    if spec.freckles:
        rng = random.Random(spec.seed + 63)
        fcol = rgba(shade(skin_rgb, 0.62, warm_shift=0.35), 145)
        for side in (-1, 1):
            for _ in range(7):
                fx = cx + side * rng.uniform(rx * 0.22, rx * 0.62)
                fy = cy + rng.uniform(ry * 0.12, ry * 0.28)
                cd.ellipse([fx - 2.2, fy - 2.2, fx + 2.2, fy + 2.2], fill=fcol)

    # Age lines (opaque warm-skin shadow tone!)
    age_col = rgba(mix_rgb(skin_rgb, shade(skin_rgb, 0.62, warm_shift=0.2), 0.55), 255)
    if spec.age in ("middle", "elder"):
        # Gentle forehead lines
        n_lines = 2 if spec.age == "elder" else 1
        for k in range(n_lines):
            fy = cy - ry * (0.48 + k * 0.10)
            pts = quad_bezier((cx - rx * 0.36, fy), (cx, fy - 4), (cx + rx * 0.36, fy), 10)
            draw_smooth_polyline(cd, pts, age_col, 2.4)
        # Warm laugh/nasolabial folds
        for side in (-1, 1):
            pts = quad_bezier(
                (cx + side * rx * 0.26, cy + ry * 0.34),
                (cx + side * rx * 0.38, cy + ry * 0.50),
                (cx + side * rx * 0.34, cy + ry * 0.64),
                10,
            )
            draw_smooth_polyline(cd, pts, age_col, 2.5 if spec.age == "elder" else 2.0)

    # Crisp soft face outline
    draw_smooth_polyline(cd, face_pts + [face_pts[0]], INK, 4.2)

    # 3. Expressive Storybook Eyes (luminous, soulful, slightly larger to match char_alina/char_matvey!)
    eye_y = cy - ry * 0.04
    eye_dx = rx * 0.41
    eye_w = rx * (0.295 if spec.gender == "F" else 0.265)
    eye_h = ry * (0.168 if spec.gender == "F" else 0.138)
    if spec.age == "elder":
        eye_h *= 0.90
    iris_rgb = hex_rgb(EYES.get(spec.eye_color, "#5A3622"))

    for side in (-1, 1):
        ex = cx + side * eye_dx
        # Gentle eye socket warmth
        add_soft_blob(
            canvas,
            ex,
            eye_y - eye_h * 0.2,
            eye_w * 1.15,
            eye_h * 1.35,
            shade(skin_rgb, 0.84, warm_shift=0.15),
            65,
            clip_mask=face_mask,
            blur=9.0,
        )

        # Almond eye sclera polygon
        top_lid = quad_bezier((ex - eye_w, eye_y + 2), (ex, eye_y - eye_h * 1.25), (ex + eye_w, eye_y + 2), 14)
        bot_lid = quad_bezier((ex + eye_w, eye_y + 2), (ex, eye_y + eye_h * 0.88), (ex - eye_w, eye_y + 2), 14)
        eye_poly = top_lid + bot_lid

        eye_mask = Image.new("L", (W, H), 0)
        ImageDraw.Draw(eye_mask).polygon(eye_poly, fill=255)

        # Warm ivory sclera
        sclera = Image.new("RGBA", (W, H), (0, 0, 0, 0))
        sd = ImageDraw.Draw(sclera)
        sd.polygon(eye_poly, fill=(249, 241, 231, 255))
        # Soft top-lid shadow on sclera
        sd.rectangle([ex - eye_w - 4, eye_y - eye_h * 1.3, ex + eye_w + 4, eye_y - eye_h * 0.35], fill=(214, 198, 186, 110))

        # Shaded iris (clipped cleanly to eye_mask!)
        ir_r = min(eye_w * 0.60, eye_h * 1.02)
        ir_y = eye_y - 1
        # Limbal ring
        sd.ellipse([ex - ir_r, ir_y - ir_r, ex + ir_r, ir_y + ir_r], fill=rgba(shade(iris_rgb, 0.55)))
        # Main iris
        ir_in = ir_r * 0.86
        sd.ellipse([ex - ir_in, ir_y - ir_in, ex + ir_in, ir_y + ir_in], fill=rgba(iris_rgb))
        # Lower glowing iris crescent
        ir_glow = ir_r * 0.62
        sd.pieslice(
            [ex - ir_glow, ir_y - ir_glow + 2, ex + ir_glow, ir_y + ir_glow + 2],
            start=25,
            end=155,
            fill=rgba(shade(iris_rgb, 1.48, warm_shift=0.35), 210),
        )
        # Crisp dark pupil
        pup_r = ir_r * 0.44
        sd.ellipse([ex - pup_r, ir_y - pup_r, ex + pup_r, ir_y + pup_r], fill=(28, 18, 15, 255))
        # Warm café golden-white catchlights!
        cl_r = max(3.2, ir_r * 0.24)
        sd.ellipse([ex - ir_r * 0.42 - cl_r, ir_y - ir_r * 0.42 - cl_r, ex - ir_r * 0.42 + cl_r, ir_y - ir_r * 0.42 + cl_r], fill=(255, 250, 238, 245))
        cl2 = max(1.8, ir_r * 0.12)
        sd.ellipse([ex + ir_r * 0.28 - cl2, ir_y + ir_r * 0.22 - cl2, ex + ir_r * 0.28 + cl2, ir_y + ir_r * 0.22 + cl2], fill=(255, 244, 224, 195))

        # Clip sclera + iris to eye opening
        sa = np.asarray(sclera.split()[3], dtype=np.float32) * (np.asarray(eye_mask, dtype=np.float32) / 255.0)
        sclera.putalpha(Image.fromarray(np.clip(sa, 0, 255).astype(np.uint8), mode="L"))
        canvas.alpha_composite(sclera)

        # Expressive upper lashline (tapered, thicker on outer corner for feminine charm)
        lash_mid = 6.2 if spec.gender == "F" else 4.8
        lash_out = 5.4 if spec.gender == "F" else 3.2
        if side == 1:
            draw_tapered_stroke(cd, top_lid, INK_DARK, 2.5, lash_mid, lash_out)
        else:
            draw_tapered_stroke(cd, top_lid, INK_DARK, lash_out, lash_mid, 2.5)
        # Subtle feminine lash flick
        if spec.gender == "F":
            outer_pt = top_lid[-1] if side == 1 else top_lid[0]
            cd.line([outer_pt, (outer_pt[0] + side * 7, outer_pt[1] - 5)], fill=INK_DARK, width=3)

        # Delicate lower lid hint & eyelid crease (opaque warm-skin tone)
        draw_smooth_polyline(cd, bot_lid[3:-3], rgba(mix_rgb(skin_rgb, shade(skin_rgb, 0.52, warm_shift=0.1), 0.62), 255), 2.2)

        crease = quad_bezier(
            (ex - eye_w * 0.78, eye_y - eye_h * 0.55),
            (ex, eye_y - eye_h * 1.48),
            (ex + eye_w * 0.78, eye_y - eye_h * 0.55),
            10,
        )
        draw_smooth_polyline(cd, crease, rgba(mix_rgb(skin_rgb, shade(skin_rgb, 0.56, warm_shift=0.15), 0.58), 255), 2.3)

        # Kind crow's feet for elder/middle
        if spec.age == "elder":
            ox = ex + side * (eye_w * 1.04)
            cd.line([(ox, eye_y), (ox + side * 12, eye_y - 4)], fill=age_col, width=2)
            cd.line([(ox, eye_y + 5), (ox + side * 11, eye_y + 7)], fill=age_col, width=2)

        # 4. Eyebrows
        brow_rgb = shade(hair_rgb, 0.78 if spec.hair_color not in ("silver", "snow") else 0.88)
        brow_y = eye_y - eye_h * 1.92
        b_thick = 8.2 if spec.brow_style == "thick" else (5.0 if spec.brow_style in ("arched", "refined") else 6.4)
        if spec.gender == "M" and spec.brow_style != "refined":
            b_thick += 1.5
        inner_x = ex - side * eye_w * 0.96
        outer_x = ex + side * eye_w * 1.06
        arch_x = ex + side * eye_w * 0.25
        arch_lift = 14 if spec.brow_style == "arched" else (4 if spec.brow_style == "thoughtful" else 9)
        inner_drop = 5 if spec.brow_style == "thoughtful" else 0
        brow_pts = quad_bezier(
            (inner_x, brow_y + inner_drop),
            (arch_x, brow_y - arch_lift),
            (outer_x, brow_y + 4),
            12,
        )
        draw_tapered_stroke(cd, brow_pts, rgba(brow_rgb, 255), b_thick * 0.85, b_thick, b_thick * 0.35)

    # 5. Sculpted Painterly Nose
    nose_top = eye_y + eye_h * 0.3
    nose_tip_y = cy + ry * 0.28
    nose_w = rx * (0.14 if spec.gender == "F" else 0.18)
    # Soft right-side bridge shadow
    add_soft_blob(
        canvas,
        cx + nose_w * 0.55,
        (nose_top + nose_tip_y) * 0.52,
        nose_w * 0.45,
        (nose_tip_y - nose_top) * 0.48,
        shade(skin_rgb, 0.76, warm_shift=0.18),
        95,
        clip_mask=face_mask,
        blur=8.0,
    )
    # Soft under-nose shadow
    add_soft_blob(
        canvas,
        cx + 2,
        nose_tip_y + 6,
        nose_w * 0.92,
        nose_w * 0.46,
        shade(skin_rgb, 0.70, warm_shift=0.22),
        125,
        clip_mask=face_mask,
        blur=6.5,
    )
    # Nose tip warm specular dot
    add_soft_blob(
        canvas,
        cx - 4,
        nose_tip_y - 6,
        nose_w * 0.40,
        nose_w * 0.30,
        shade(skin_rgb, 1.24, warm_shift=0.25),
        130,
        clip_mask=face_mask,
        blur=5.0,
    )
    # Delicate nose contour + subtle nostrils (opaque warm-skin shadow tone!)
    nose_ink = rgba(mix_rgb(skin_rgb, shade(skin_rgb, 0.46, warm_shift=0.18), 0.72), 255)
    nose_curve = quad_bezier(
        (cx - nose_w * 0.85, nose_tip_y - 2),
        (cx, nose_tip_y + 8),
        (cx + nose_w * 0.85, nose_tip_y - 2),
        10,
    )
    draw_smooth_polyline(cd, nose_curve, nose_ink, 3.0)
    for side in (-1, 1):
        cd.ellipse(
            [cx + side * nose_w * 0.54 - 3.2, nose_tip_y - 1.5, cx + side * nose_w * 0.54 + 3.2, nose_tip_y + 2.8],
            fill=rgba(mix_rgb(skin_rgb, shade(skin_rgb, 0.42, warm_shift=0.12), 0.65), 255),
        )

    # 6. Facial Hair (under-lip / beard layer drawn BEFORE mouth so mouth sits cleanly inside!)
    mouth_y = cy + ry * 0.54
    mouth_w = rx * (0.32 if spec.gender == "F" else 0.35)
    draw_facial_hair_base(canvas, spec, cx, cy, rx, ry, mouth_y, face_mask, hair_rgb)

    # 7. Expressive Mouth & Lips
    lip_base = mix_rgb(skin_rgb, (192, 92, 86), 0.52 if spec.gender == "F" else 0.30)
    if spec.expression == "rosy_glam":
        lip_base = (182, 54, 68)
    lip_hi = shade(lip_base, 1.24, warm_shift=0.2)
    lip_dark = shade(lip_base, 0.56, warm_shift=0.1)

    expr = spec.expression
    if expr in ("warm_smile", "rosy_glam", "gentle_elder"):
        smile_lift = 10
        m_pts = quad_bezier((cx - mouth_w, mouth_y - smile_lift * 0.35), (cx, mouth_y + smile_lift), (cx + mouth_w, mouth_y - smile_lift * 0.35), 14)
        # Soft full lips
        up_lip = [
            (cx - mouth_w * 0.92, mouth_y - 2),
            (cx - mouth_w * 0.32, mouth_y - 11),
            (cx, mouth_y - 7),
            (cx + mouth_w * 0.32, mouth_y - 11),
            (cx + mouth_w * 0.92, mouth_y - 2),
            (cx, mouth_y + 6),
        ]
        lo_lip = quad_bezier((cx - mouth_w * 0.78, mouth_y + 4), (cx, mouth_y + 21), (cx + mouth_w * 0.78, mouth_y + 4), 10)
        if spec.gender == "F" or expr == "rosy_glam":
            cd.polygon(up_lip, fill=rgba(lip_base, 215))
            cd.polygon(lo_lip + [(cx - mouth_w * 0.78, mouth_y + 4)], fill=rgba(shade(lip_base, 1.08), 205))
            # Lower lip glossy highlight
            cd.ellipse([cx - mouth_w * 0.28, mouth_y + 7, cx + mouth_w * 0.16, mouth_y + 13], fill=rgba(lip_hi, 155))
        else:
            cd.polygon(lo_lip + [(cx - mouth_w * 0.78, mouth_y + 4)], fill=rgba(lip_base, 115))
        draw_tapered_stroke(cd, m_pts, rgba(lip_dark, 230), 2.2, 3.8, 2.2)

    elif expr == "cheerful":
        # Open happy smile with warm ivory teeth!
        top_arc = quad_bezier((cx - mouth_w * 1.05, mouth_y - 4), (cx, mouth_y + 3), (cx + mouth_w * 1.05, mouth_y - 4), 12)
        bot_arc = quad_bezier((cx + mouth_w * 1.05, mouth_y - 4), (cx, mouth_y + 30), (cx - mouth_w * 1.05, mouth_y - 4), 12)
        cd.polygon(top_arc + bot_arc, fill=(248, 240, 228, 255))
        # Subtle lower pink lip rim
        cd.line(bot_arc, fill=rgba(lip_base, 210), width=5)
        draw_smooth_polyline(cd, top_arc, rgba(lip_dark, 235), 3.6)

    elif expr == "confident":
        # Charming asymmetrical half-smile
        m_pts = quad_bezier((cx - mouth_w * 0.90, mouth_y + 2), (cx, mouth_y + 7), (cx + mouth_w * 1.05, mouth_y - 9), 14)
        if spec.gender == "F":
            lo_lip = quad_bezier((cx - mouth_w * 0.72, mouth_y + 5), (cx, mouth_y + 18), (cx + mouth_w * 0.78, mouth_y - 2), 10)
            cd.polygon(lo_lip + [(cx - mouth_w * 0.72, mouth_y + 5)], fill=rgba(lip_base, 190))
        draw_tapered_stroke(cd, m_pts, rgba(lip_dark, 230), 2.4, 3.6, 2.4)

    elif expr == "thoughtful":
        # Calm, gentle, reflective closed curve
        m_pts = quad_bezier((cx - mouth_w * 0.82, mouth_y + 1), (cx, mouth_y + 4), (cx + mouth_w * 0.82, mouth_y - 1), 12)
        if spec.gender == "F":
            lo_lip = quad_bezier((cx - mouth_w * 0.65, mouth_y + 4), (cx, mouth_y + 15), (cx + mouth_w * 0.65, mouth_y + 2), 10)
            cd.polygon(lo_lip + [(cx - mouth_w * 0.65, mouth_y + 4)], fill=rgba(lip_base, 175))
        draw_tapered_stroke(cd, m_pts, rgba(lip_dark, 220), 2.2, 3.4, 2.2)

    else:  # serene
        m_pts = quad_bezier((cx - mouth_w * 0.92, mouth_y - 1), (cx, mouth_y + 7), (cx + mouth_w * 0.92, mouth_y - 1), 14)
        if spec.gender == "F":
            lo_lip = quad_bezier((cx - mouth_w * 0.72, mouth_y + 4), (cx, mouth_y + 17), (cx + mouth_w * 0.72, mouth_y + 4), 10)
            cd.polygon(lo_lip + [(cx - mouth_w * 0.72, mouth_y + 4)], fill=rgba(lip_base, 185))
        draw_tapered_stroke(cd, m_pts, rgba(lip_dark, 225), 2.0, 3.4, 2.0)

    # Subtle chin dimple shadow below lower lip
    add_soft_blob(
        canvas,
        cx,
        mouth_y + 26,
        mouth_w * 0.45,
        8,
        shade(skin_rgb, 0.72, warm_shift=0.15),
        85,
        clip_mask=face_mask,
        blur=5.0,
    )

    # 8. Mustache overlay (sits naturally over upper lip!)
    draw_mustache_overlay(canvas, spec, cx, mouth_y, rx, hair_rgb)

    return face_mask


def draw_facial_hair_base(canvas, spec, cx, cy, rx, ry, mouth_y, face_mask, hair_rgb):
    fh = spec.facial_hair
    if fh in ("none", "mustache", "curled_mustache"):
        return

    b_col = hair_rgb
    if fh == "salt_beard":
        b_col = mix_rgb(hair_rgb, (190, 188, 184), 0.52)

    if fh == "stubble":
        # Soft textured lower-jaw stubble clipped to face_mask
        sm = Image.new("L", (W, H), 0)
        sd = ImageDraw.Draw(sm)
        sd.ellipse([cx - rx * 0.96, cy + ry * 0.24, cx + rx * 0.96, cy + ry * 1.12], fill=135)
        sm = sm.filter(ImageFilter.GaussianBlur(radius=14))
        cm = np.asarray(face_mask, dtype=np.float32) / 255.0
        sm_arr = np.asarray(sm, dtype=np.float32) * cm
        paint_shaded_mask(
            canvas,
            Image.fromarray(np.clip(sm_arr * 0.55, 0, 255).astype(np.uint8), mode="L"),
            shade(b_col, 0.78),
            (cx - 80, mouth_y),
            180,
            noise_amp=16.0,
            rng_seed=spec.seed + 70,
        )
        return

    bm = Image.new("L", (W, H), 0)
    bd = ImageDraw.Draw(bm)

    if fh in ("full_beard", "salt_beard"):
        beard_pts = catmull_rom_closed([
            (cx - rx * 0.96, cy + ry * 0.14),
            (cx - rx * 0.64, cy + ry * 0.34),
            (cx - rx * 0.36, mouth_y - 4),
            (cx, mouth_y - 2),
            (cx + rx * 0.36, mouth_y - 4),
            (cx + rx * 0.64, cy + ry * 0.34),
            (cx + rx * 0.96, cy + ry * 0.14),
            (cx + rx * 0.98, cy + ry * 0.58),
            (cx + rx * 0.68, cy + ry * 1.02),
            (cx, cy + ry * 1.16),
            (cx - rx * 0.68, cy + ry * 1.02),
            (cx - rx * 0.98, cy + ry * 0.58),
        ], 10)
        bd.polygon(beard_pts, fill=255)
    elif fh == "goatee":
        beard_pts = catmull_rom_closed([
            (cx - rx * 0.34, mouth_y + 10),
            (cx, mouth_y + 16),
            (cx + rx * 0.34, mouth_y + 10),
            (cx + rx * 0.40, cy + ry * 0.88),
            (cx, cy + ry * 1.04),
            (cx - rx * 0.40, cy + ry * 0.88),
        ], 8)
        bd.polygon(beard_pts, fill=255)
    else:
        return

    paint_shaded_mask(
        canvas,
        bm,
        b_col,
        (cx - rx * 0.55, mouth_y + 10),
        rx * 1.9,
        highlight_rgb=shade(b_col, 1.32, warm_shift=0.25),
        shadow_rgb=shade(b_col, 0.58),
        rim_left=0.22,
        noise_amp=7.0,
        rng_seed=spec.seed + 71,
    )
    # Individual beard hair strokes (opaque warm blended tones — zero alpha pinholes!)
    cd = ImageDraw.Draw(canvas, "RGBA")
    rng = random.Random(spec.seed + 72)
    hi_s = rgba(mix_rgb(b_col, shade(b_col, 1.32, warm_shift=0.2), 0.48), 255)
    lo_s = rgba(mix_rgb(b_col, shade(b_col, 0.52), 0.52), 255)
    span = rx * (0.76 if fh != "goatee" else 0.28)
    for _ in range(34 if fh != "goatee" else 14):
        sx = cx + rng.uniform(-span, span)
        sy = mouth_y + rng.uniform(16, ry * 0.40)
        col_s = hi_s if sx < cx else lo_s
        cd.line([(sx, sy), (sx + rng.uniform(-3, 3), sy + rng.uniform(10, 20))], fill=col_s, width=2)
    draw_smooth_polyline(cd, beard_pts + [beard_pts[0]], INK, 2.8)


def draw_mustache_overlay(canvas, spec, cx, mouth_y, rx, hair_rgb):
    fh = spec.facial_hair
    if fh not in ("full_beard", "salt_beard", "goatee", "mustache", "curled_mustache"):
        return

    m_col = hair_rgb
    if fh == "salt_beard":
        m_col = mix_rgb(hair_rgb, (206, 204, 200), 0.55)

    mm = Image.new("L", (W, H), 0)
    md = ImageDraw.Draw(mm)
    cd = ImageDraw.Draw(canvas, "RGBA")

    if fh == "curled_mustache":
        # Jovial chef / vintage curled handlebar mustache!
        for side in (-1, 1):
            pts = catmull_rom_closed([
                (cx, mouth_y - 16),
                (cx + side * rx * 0.28, mouth_y - 20),
                (cx + side * rx * 0.56, mouth_y - 6),
                (cx + side * rx * 0.66, mouth_y - 20),
                (cx + side * rx * 0.56, mouth_y + 4),
                (cx + side * rx * 0.24, mouth_y - 2),
                (cx, mouth_y - 5),
            ], 8)
            md.polygon(pts, fill=255)
    else:
        w_m = rx * (0.48 if fh in ("full_beard", "salt_beard", "mustache") else 0.38)
        pts = catmull_rom_closed([
            (cx, mouth_y - 18),
            (cx + w_m * 0.55, mouth_y - 17),
            (cx + w_m, mouth_y - 1),
            (cx + w_m * 0.72, mouth_y + 6),
            (cx, mouth_y - 4),
            (cx - w_m * 0.72, mouth_y + 6),
            (cx - w_m, mouth_y - 1),
            (cx - w_m * 0.55, mouth_y - 17),
        ], 8)
        md.polygon(pts, fill=255)

    paint_shaded_mask(
        canvas,
        mm,
        m_col,
        (cx - 35, mouth_y - 16),
        120,
        highlight_rgb=shade(m_col, 1.32, warm_shift=0.25),
        shadow_rgb=shade(m_col, 0.58),
        noise_amp=5.0,
        rng_seed=spec.seed + 74,
    )
    # Crisp mustache hairs
    for side in (-1, 1):
        cd.line([(cx + side * 6, mouth_y - 12), (cx + side * rx * 0.40, mouth_y - 3)], fill=rgba(shade(m_col, 0.50), 175), width=2)


def draw_front_hair(
    canvas: Image.Image,
    spec: CharacterSpec,
    cx: float,
    cy: float,
    rx: float,
    ry: float,
    hair_rgb: Tuple[int, int, int],
    face_mask: Image.Image,
):
    style = spec.hair_style
    hm = Image.new("L", (W, H), 0)
    hd = ImageDraw.Draw(hm)
    cd = ImageDraw.Draw(canvas, "RGBA")
    outlines = []

    if style == "receding_elder":
        # Distinguished silver tufts on temples + light wispy crown
        for side in (-1, 1):
            tuft = catmull_rom_closed([
                (cx + side * rx * 0.72, cy - ry * 0.78),
                (cx + side * rx * 1.14, cy - ry * 0.52),
                (cx + side * rx * 1.10, cy + ry * 0.04),
                (cx + side * rx * 0.88, cy + ry * 0.08),
                (cx + side * rx * 0.84, cy - ry * 0.38),
            ], 8)
            hd.polygon(tuft, fill=255)
            outlines.append(tuft)
    elif style == "crew":
        # Clean short crew cut hugging skull
        crown = catmull_rom_closed([
            (cx, cy - ry * 1.10),
            (cx + rx * 0.86, cy - ry * 0.86),
            (cx + rx * 1.04, cy - ry * 0.24),
            (cx + rx * 0.88, cy - ry * 0.14),
            (cx + rx * 0.78, cy - ry * 0.56),
            (cx, cy - ry * 0.64),
            (cx - rx * 0.78, cy - ry * 0.56),
            (cx - rx * 0.88, cy - ry * 0.14),
            (cx - rx * 1.04, cy - ry * 0.24),
            (cx - rx * 0.86, cy - ry * 0.86),
        ], 8)
        hd.polygon(crown, fill=255)
        outlines.append(crown)
    elif style in ("side_part", "swept_back"):
        # Classic side-part or swept-back waves (like Matvey!)
        part_x = cx - rx * 0.34
        crown = catmull_rom_closed([
            (cx + rx * 0.08, cy - ry * 1.24),
            (cx + rx * 0.94, cy - ry * 0.94),
            (cx + rx * 1.12, cy - ry * 0.18),
            (cx + rx * 0.90, cy - ry * 0.02),
            (cx + rx * 0.84, cy - ry * 0.52),
            (cx + rx * 0.18, cy - ry * 0.56),
            (part_x, cy - ry * 0.72),
            (cx - rx * 0.82, cy - ry * 0.50),
            (cx - rx * 0.90, cy - ry * 0.02),
            (cx - rx * 1.10, cy - ry * 0.22),
            (cx - rx * 0.90, cy - ry * 0.94),
        ], 8)
        hd.polygon(crown, fill=255)
        outlines.append(crown)
    elif style in ("short_tousled", "messy_artist", "medium_shag"):
        # Lively layered bangs & tousled locks across forehead
        crown = catmull_rom_closed([
            (cx, cy - ry * 1.28),
            (cx + rx * 0.96, cy - ry * 0.92),
            (cx + rx * 1.18, cy - ry * 0.10),
            (cx + rx * 0.96, cy + ry * 0.18),
            (cx + rx * 0.82, cy - ry * 0.36),
            (cx + rx * 0.42, cy - ry * 0.32),
            (cx + rx * 0.16, cy - ry * 0.48),
            (cx - rx * 0.08, cy - ry * 0.26),
            (cx - rx * 0.42, cy - ry * 0.46),
            (cx - rx * 0.78, cy - ry * 0.30),
            (cx - rx * 0.96, cy + ry * 0.18),
            (cx - rx * 1.18, cy - ry * 0.10),
            (cx - rx * 0.96, cy - ry * 0.92),
        ], 8)
        hd.polygon(crown, fill=255)
        outlines.append(crown)
    elif style in ("curly_afro",):
        rng = random.Random(spec.seed + 81)
        for dx in np.linspace(-rx * 0.88, rx * 0.88, 9):
            px = cx + dx
            py = cy - ry * (0.86 - 0.22 * (dx / rx) ** 2)
            r_c = rx * rng.uniform(0.24, 0.32)
            hd.ellipse([px - r_c, py - r_c, px + r_c, py + r_c], fill=255)
    else:
        # Soft parted curtain bangs & face-framing wisps (inspired by char_alina!)
        bang_drop = ry * (0.34 if style in ("bob", "retro_bob", "pixie", "pageboy") else 0.44)
        crown = catmull_rom_closed([
            (cx, cy - ry * 1.24),
            (cx + rx * 0.96, cy - ry * 0.92),
            (cx + rx * 1.18, cy - ry * 0.04),
            (cx + rx * 1.06, cy + ry * 0.58),
            (cx + rx * 0.86, cy + ry * 0.22),
            (cx + rx * 0.80, cy - ry * 0.42),
            (cx + rx * 0.22, cy - bang_drop),
            (cx, cy - ry * 0.68),
            (cx - rx * 0.22, cy - bang_drop),
            (cx - rx * 0.80, cy - ry * 0.42),
            (cx - rx * 0.86, cy + ry * 0.22),
            (cx - rx * 1.06, cy + ry * 0.58),
            (cx - rx * 1.18, cy - ry * 0.04),
            (cx - rx * 0.96, cy - ry * 0.92),
        ], 9)
        hd.polygon(crown, fill=255)
        outlines.append(crown)

    # Soft forehead shadow cast by front hair onto face
    shadow_m = Image.new("L", (W, H), 0)
    shadow_m.paste(hm, (0, 14))
    shadow_m = shadow_m.filter(ImageFilter.GaussianBlur(radius=9))
    sh_arr = (np.asarray(shadow_m, dtype=np.float32) / 255.0) * (np.asarray(face_mask, dtype=np.float32) / 255.0)
    sh_rgba = np.zeros((H, W, 4), dtype=np.uint8)
    sh_rgba[:, :, 0] = 68
    sh_rgba[:, :, 1] = 36
    sh_rgba[:, :, 2] = 28
    sh_rgba[:, :, 3] = np.clip(sh_arr * 86, 0, 255).astype(np.uint8)
    canvas.alpha_composite(Image.fromarray(sh_rgba, mode="RGBA"))

    # Paint shaded front hair volume
    paint_shaded_mask(
        canvas,
        hm,
        hair_rgb,
        light_pos=(cx - rx * 0.68, cy - ry * 0.95),
        light_radius=rx * 2.25,
        highlight_rgb=shade(hair_rgb, 1.46, warm_shift=0.35),
        shadow_rgb=shade(hair_rgb, 0.56, warm_shift=-0.12),
        rim_left=0.34,
        noise_amp=5.0,
        rng_seed=spec.seed + 82,
    )

    # Glossy warm hair highlight band + painterly curved strand lines clipped to hm!
    hl = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    hld = ImageDraw.Draw(hl)
    gloss_col = rgba(shade(hair_rgb, 1.65, warm_shift=0.45), 110)
    hld.arc([cx - rx * 0.92, cy - ry * 1.05, cx + rx * 0.92, cy - ry * 0.35], start=195, end=335, fill=gloss_col, width=18)
    # Strand strokes
    strand_hi = rgba(shade(hair_rgb, 1.45, warm_shift=0.3), 130)
    strand_lo = rgba(shade(hair_rgb, 0.52), 140)
    for k in range(-5, 6):
        t = k / 5.0
        p0 = (cx + t * rx * 0.30, cy - ry * 1.15)
        p1 = (cx + t * rx * 0.85, cy - ry * 0.72)
        p2 = (cx + t * rx * 1.02, cy - ry * 0.05)
        pts = quad_bezier(p0, p1, p2, 10)
        draw_smooth_polyline(hld, pts, strand_hi if k < 1 else strand_lo, 3.0)
    hla = np.asarray(hl.split()[3], dtype=np.float32) * (np.asarray(hm, dtype=np.float32) / 255.0)
    hl.putalpha(Image.fromarray(np.clip(hla, 0, 255).astype(np.uint8), mode="L"))
    canvas.alpha_composite(hl)

    # Pearl hairpin for opera singer / updo_pearl
    if style == "updo_pearl":
        for k in range(3):
            px = cx + rx * (0.28 + k * 0.16)
            py = cy - ry * (1.28 - k * 0.06)
            cd.ellipse([px - 9, py - 9, px + 9, py + 9], fill=(250, 244, 232, 255), outline=INK_SOFT, width=2)

    # Soft storybook hair outline + charming stray wisps
    for pts in outlines:
        draw_smooth_polyline(cd, pts + [pts[0]], INK, 4.0)
    if style not in ("crew", "receding_elder"):
        for side in (-1, 1):
            wisp = quad_bezier(
                (cx + side * rx * 0.96, cy + ry * 0.04),
                (cx + side * rx * 1.12, cy + ry * 0.44),
                (cx + side * rx * 0.88, cy + ry * 0.76),
                10,
            )
            draw_tapered_stroke(cd, wisp, rgba(shade(hair_rgb, 0.72), 210), 4.0, 3.2, 1.0)


def draw_eyewear(canvas: Image.Image, spec: CharacterSpec, cx: float, cy: float, rx: float, ry: float):
    ew = spec.eyewear
    if ew == "none":
        return

    cd = ImageDraw.Draw(canvas, "RGBA")
    eye_y = cy - ry * 0.04
    eye_dx = rx * 0.41
    rad = rx * 0.35

    if ew == "loupe":
        # Clockmaker's iconic hollow brass jeweler's loupe over right eye (eye stays visible through translucent lens!)
        lx = cx + eye_dx
        cd.line([(lx + rad, eye_y), (cx + rx * 1.02, eye_y - 12)], fill=(48, 34, 24, 235), width=6)
        cd.line([(lx - rad, eye_y - 8), (cx - rx * 0.98, eye_y - 26)], fill=(48, 34, 24, 235), width=5)
        # Translucent magnifying lens tint + warm golden gleam
        lens = Image.new("RGBA", (W, H), (0, 0, 0, 0))
        ld = ImageDraw.Draw(lens)
        ld.ellipse([lx - rad * 0.88, eye_y - rad * 0.88, lx + rad * 0.88, eye_y + rad * 0.88], fill=(246, 238, 212, 58))
        ld.arc([lx - rad * 0.64, eye_y - rad * 0.64, lx + rad * 0.64, eye_y + rad * 0.64], 200, 290, fill=(255, 252, 236, 210), width=6)
        canvas.alpha_composite(lens)
        # Outer stepped brass barrel ring (hollow!)
        cd.ellipse([lx - rad * 1.12, eye_y - rad * 1.12, lx + rad * 1.12, eye_y + rad * 1.12], outline=(176, 128, 46, 255), width=14)
        cd.ellipse([lx - rad * 1.02, eye_y - rad * 1.02, lx + rad * 1.02, eye_y + rad * 1.02], outline=(238, 194, 96, 255), width=6)
        cd.ellipse([lx - rad * 1.14, eye_y - rad * 1.14, lx + rad * 1.14, eye_y + rad * 1.14], outline=INK, width=4)
        cd.ellipse([lx - rad * 0.88, eye_y - rad * 0.88, lx + rad * 0.88, eye_y + rad * 0.88], outline=INK_SOFT, width=3)
        return

    if ew == "monocle":
        lx = cx + eye_dx
        lens = Image.new("RGBA", (W, H), (0, 0, 0, 0))
        ImageDraw.Draw(lens).ellipse([lx - rad, eye_y - rad, lx + rad, eye_y + rad], fill=(235, 244, 250, 52))
        canvas.alpha_composite(lens)
        cd.ellipse([lx - rad, eye_y - rad, lx + rad, eye_y + rad], outline=(218, 174, 78, 255), width=5)
        # Delicate gold chain draping down right cheek
        chain = quad_bezier((lx + rad, eye_y + 4), (lx + rad + 18, eye_y + 110), (lx + rad - 16, eye_y + 215), 14)
        draw_smooth_polyline(cd, chain, (218, 174, 78, 225), 3.0)
        return

    # Subtle glass tint layer
    glass = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    gd = ImageDraw.Draw(glass)
    tint = (46, 56, 72, 185) if ew == "sunglasses" else (244, 248, 252, 46)

    frame_col = (196, 154, 76, 255) if ew == "round_gold" else (
        (114, 62, 34, 255) if ew == "round_tortoise" else (46, 38, 36, 255)
    )
    frame_w = 5 if ew in ("round_gold", "half_moon") else 7

    for side in (-1, 1):
        gx = cx + side * eye_dx
        if ew in ("round_gold", "round_tortoise", "sunglasses"):
            gd.ellipse([gx - rad, eye_y - rad, gx + rad, eye_y + rad], fill=tint)
            gd.line([(gx - rad * 0.5, eye_y - rad * 0.45), (gx - rad * 0.12, eye_y - rad * 0.72)], fill=(255, 252, 240, 145), width=5)
        elif ew == "rect_dark":
            gd.rounded_rectangle([gx - rad * 1.12, eye_y - rad * 0.74, gx + rad * 1.12, eye_y + rad * 0.78], radius=12, fill=tint)
        elif ew == "cat_eye":
            pts = [
                (gx - rad * 1.08, eye_y - rad * (0.42 if side == 1 else 0.76)),
                (gx + rad * 1.08, eye_y - rad * (0.76 if side == 1 else 0.42)),
                (gx + rad * 0.86, eye_y + rad * 0.72),
                (gx - rad * 0.86, eye_y + rad * 0.72),
            ]
            gd.polygon(pts, fill=tint)
        elif ew == "half_moon":
            gd.chord([gx - rad, eye_y - rad * 0.55, gx + rad, eye_y + rad * 0.92], 0, 180, fill=tint)

    canvas.alpha_composite(glass)

    # Frame outlines + bridge + temples
    for side in (-1, 1):
        gx = cx + side * eye_dx
        if ew in ("round_gold", "round_tortoise", "sunglasses"):
            cd.ellipse([gx - rad, eye_y - rad, gx + rad, eye_y + rad], outline=frame_col, width=frame_w)
            cd.line([(gx + side * rad, eye_y - 4), (cx + side * rx * 0.98, eye_y - 10)], fill=frame_col, width=4)
        elif ew == "rect_dark":
            cd.rounded_rectangle([gx - rad * 1.12, eye_y - rad * 0.74, gx + rad * 1.12, eye_y + rad * 0.78], radius=12, outline=frame_col, width=frame_w)
            cd.line([(gx + side * rad * 1.12, eye_y - 6), (cx + side * rx * 0.98, eye_y - 10)], fill=frame_col, width=5)
        elif ew == "cat_eye":
            pts = [
                (gx - rad * 1.08, eye_y - rad * (0.42 if side == 1 else 0.76)),
                (gx + rad * 1.08, eye_y - rad * (0.76 if side == 1 else 0.42)),
                (gx + rad * 0.86, eye_y + rad * 0.72),
                (gx - rad * 0.86, eye_y + rad * 0.72),
            ]
            draw_smooth_polyline(cd, pts + [pts[0]], (122, 38, 48, 255), 6.5)
        elif ew == "half_moon":
            cd.arc([gx - rad, eye_y - rad * 0.55, gx + rad, eye_y + rad * 0.92], 0, 180, fill=frame_col, width=5)
            cd.line([(gx - rad, eye_y + rad * 0.18), (gx + rad, eye_y + rad * 0.18)], fill=frame_col, width=4)

    # Nose bridge
    bridge_y = eye_y + (rad * 0.18 if ew == "half_moon" else -4)
    cd.arc([cx - eye_dx + rad * 0.82, bridge_y - 12, cx + eye_dx - rad * 0.82, bridge_y + 12], 190, 350, fill=frame_col, width=4)


def draw_headwear(
    canvas: Image.Image,
    spec: CharacterSpec,
    cx: float,
    cy: float,
    rx: float,
    ry: float,
    face_mask: Image.Image,
):
    hw = spec.headwear
    if hw == "none":
        return

    col = hex_rgb(spec.headwear_color)
    hm = Image.new("L", (W, H), 0)
    hd = ImageDraw.Draw(hm)
    cd = ImageDraw.Draw(canvas, "RGBA")
    outlines = []
    extra_draws = []

    if hw == "beret":
        # Tilted cozy artist/theatre velvet beret!
        pts = catmull_rom_closed([
            (cx - rx * 1.38, cy - ry * 0.68),
            (cx - rx * 1.18, cy - ry * 1.48),
            (cx + rx * 0.24, cy - ry * 1.62),
            (cx + rx * 1.24, cy - ry * 1.12),
            (cx + rx * 1.14, cy - ry * 0.60),
            (cx, cy - ry * 0.74),
        ], 10)
        hd.polygon(pts, fill=255)
        outlines.append(pts)
        extra_draws.append(("stem", (cx - rx * 0.10, cy - ry * 1.56)))

    elif hw == "fedora":
        # Classic jazz / detective fedora with ribbon band
        crown = catmull_rom_closed([
            (cx - rx * 1.06, cy - ry * 0.78),
            (cx - rx * 0.88, cy - ry * 1.64),
            (cx, cy - ry * 1.52),
            (cx + rx * 0.88, cy - ry * 1.64),
            (cx + rx * 1.06, cy - ry * 0.78),
        ], 8)
        brim = catmull_rom_closed([
            (cx - rx * 1.68, cy - ry * 0.66),
            (cx, cy - ry * 0.94),
            (cx + rx * 1.68, cy - ry * 0.66),
            (cx + rx * 1.54, cy - ry * 0.44),
            (cx, cy - ry * 0.64),
            (cx - rx * 1.54, cy - ry * 0.44),
        ], 8)
        hd.polygon(crown, fill=255)
        hd.polygon(brim, fill=255)
        outlines.extend([crown, brim])
        extra_draws.append(("ribbon", (cx - rx * 1.02, cy - ry * 0.94, cx + rx * 1.02, cy - ry * 0.72)))

    elif hw in ("beanie", "beanie_pom"):
        # Ribbed winter knit beanie with folded cuff
        dome = catmull_rom_closed([
            (cx - rx * 1.14, cy - ry * 0.60),
            (cx - rx * 1.04, cy - ry * 1.48),
            (cx, cy - ry * 1.72),
            (cx + rx * 1.04, cy - ry * 1.48),
            (cx + rx * 1.14, cy - ry * 0.60),
            (cx, cy - ry * 0.72),
        ], 10)
        hd.polygon(dome, fill=255)
        outlines.append(dome)
        if hw == "beanie_pom":
            hd.ellipse([cx - 34, cy - ry * 1.98, cx + 34, cy - ry * 1.56], fill=255)
        extra_draws.append(("beanie_cuff", None))

    elif hw == "ushanka":
        # Authentic Russian winter fur ushanka with warm ear flaps!
        main = catmull_rom_closed([
            (cx - rx * 1.24, cy - ry * 0.56),
            (cx - rx * 1.18, cy - ry * 1.52),
            (cx, cy - ry * 1.68),
            (cx + rx * 1.18, cy - ry * 1.52),
            (cx + rx * 1.24, cy - ry * 0.56),
        ], 8)
        hd.polygon(main, fill=255)
        outlines.append(main)
        for side in (-1, 1):
            flap = catmull_rom_closed([
                (cx + side * rx * 0.96, cy - ry * 0.64),
                (cx + side * rx * 1.38, cy - ry * 0.50),
                (cx + side * rx * 1.42, cy + ry * 0.42),
                (cx + side * rx * 1.08, cy + ry * 0.52),
                (cx + side * rx * 0.94, cy + ry * 0.08),
            ], 8)
            hd.polygon(flap, fill=255)
            outlines.append(flap)
        extra_draws.append(("ushanka_front", None))

    elif hw in ("railway_cap", "postman_cap", "keeper_cap"):
        # Peaked railway / tram / postman / bridge keeper cap with brass emblem!
        crown = catmull_rom_closed([
            (cx - rx * 1.28, cy - ry * 0.90),
            (cx - rx * 1.22, cy - ry * 1.52),
            (cx, cy - ry * 1.66),
            (cx + rx * 1.22, cy - ry * 1.52),
            (cx + rx * 1.28, cy - ry * 0.90),
            (cx + rx * 1.04, cy - ry * 0.68),
            (cx - rx * 1.04, cy - ry * 0.68),
        ], 8)
        hd.polygon(crown, fill=255)
        outlines.append(crown)
        extra_draws.append(("visor_and_badge", hw))

    elif hw == "chef_toque":
        # Tall pleated white chef's toque!
        puff = catmull_rom_closed([
            (cx - rx * 1.00, cy - ry * 0.88),
            (cx - rx * 1.26, cy - ry * 1.48),
            (cx - rx * 0.72, cy - ry * 1.92),
            (cx, cy - ry * 2.02),
            (cx + rx * 0.72, cy - ry * 1.92),
            (cx + rx * 1.26, cy - ry * 1.48),
            (cx + rx * 1.00, cy - ry * 0.88),
        ], 10)
        band = [
            (cx - rx * 1.02, cy - ry * 1.02),
            (cx + rx * 1.02, cy - ry * 1.02),
            (cx + rx * 1.04, cy - ry * 0.64),
            (cx - rx * 1.04, cy - ry * 0.64),
        ]
        hd.polygon(puff, fill=255)
        hd.polygon(band, fill=255)
        outlines.extend([puff, band])
        extra_draws.append(("toque_pleats", None))

    elif hw == "newsboy":
        pts = catmull_rom_closed([
            (cx - rx * 1.24, cy - ry * 0.64),
            (cx - rx * 1.18, cy - ry * 1.32),
            (cx, cy - ry * 1.46),
            (cx + rx * 1.18, cy - ry * 1.32),
            (cx + rx * 1.24, cy - ry * 0.64),
            (cx, cy - ry * 0.74),
        ], 8)
        hd.polygon(pts, fill=255)
        outlines.append(pts)
        extra_draws.append(("small_visor", None))

    elif hw == "wide_brim":
        crown = catmull_rom_closed([
            (cx - rx * 1.02, cy - ry * 0.72),
            (cx - rx * 0.88, cy - ry * 1.44),
            (cx, cy - ry * 1.56),
            (cx + rx * 0.88, cy - ry * 1.44),
            (cx + rx * 1.02, cy - ry * 0.72),
        ], 8)
        brim = catmull_rom_closed([
            (cx - rx * 1.88, cy - ry * 0.56),
            (cx, cy - ry * 0.92),
            (cx + rx * 1.88, cy - ry * 0.56),
            (cx + rx * 1.72, cy - ry * 0.34),
            (cx, cy - ry * 0.64),
            (cx - rx * 1.72, cy - ry * 0.34),
        ], 8)
        hd.polygon(crown, fill=255)
        hd.polygon(brim, fill=255)
        outlines.extend([crown, brim])

    elif hw == "pillbox_fur":
        pts = catmull_rom_closed([
            (cx - rx * 1.12, cy - ry * 0.68),
            (cx - rx * 1.16, cy - ry * 1.42),
            (cx, cy - ry * 1.54),
            (cx + rx * 1.16, cy - ry * 1.42),
            (cx + rx * 1.12, cy - ry * 0.68),
            (cx, cy - ry * 0.78),
        ], 8)
        hd.polygon(pts, fill=255)
        outlines.append(pts)

    elif hw == "headband":
        # Stylish fabric headband / kerchief ribbon across crown!
        band = catmull_rom_closed([
            (cx - rx * 1.12, cy - ry * 0.32),
            (cx - rx * 0.92, cy - ry * 1.08),
            (cx, cy - ry * 1.24),
            (cx + rx * 0.92, cy - ry * 1.08),
            (cx + rx * 1.12, cy - ry * 0.32),
            (cx + rx * 0.94, cy - ry * 0.28),
            (cx + rx * 0.74, cy - ry * 0.86),
            (cx, cy - ry * 0.98),
            (cx - rx * 0.74, cy - ry * 0.86),
            (cx - rx * 0.94, cy - ry * 0.28),
        ], 8)
        hd.polygon(band, fill=255)
        outlines.append(band)

    elif hw == "kerchief":
        # Cozy baker's/grandma head-scarf wrap!
        wrap = catmull_rom_closed([
            (cx - rx * 1.22, cy - ry * 0.36),
            (cx - rx * 1.08, cy - ry * 1.26),
            (cx, cy - ry * 1.42),
            (cx + rx * 1.08, cy - ry * 1.26),
            (cx + rx * 1.22, cy - ry * 0.36),
            (cx + rx * 0.94, cy - ry * 0.56),
            (cx, cy - ry * 0.74),
            (cx - rx * 0.94, cy - ry * 0.56),
        ], 8)
        hd.polygon(wrap, fill=255)
        outlines.append(wrap)

    elif hw == "hood":
        # Soft wool hood framing the face!
        hood = catmull_rom_closed([
            (cx - rx * 1.42, cy + ry * 0.96),
            (cx - rx * 1.52, cy - ry * 0.22),
            (cx - rx * 1.18, cy - ry * 1.32),
            (cx, cy - ry * 1.52),
            (cx + rx * 1.18, cy - ry * 1.32),
            (cx + rx * 1.52, cy - ry * 0.22),
            (cx + rx * 1.42, cy + ry * 0.96),
            (cx + rx * 1.10, cy + ry * 0.72),
            (cx + rx * 1.16, cy - ry * 0.22),
            (cx + rx * 0.88, cy - ry * 0.98),
            (cx, cy - ry * 1.08),
            (cx - rx * 0.88, cy - ry * 0.98),
            (cx - rx * 1.16, cy - ry * 0.22),
            (cx - rx * 1.10, cy + ry * 0.72),
        ], 8)
        hd.polygon(hood, fill=255)
        outlines.append(hood)

    elif hw == "headphones_on":
        # Retro over-ear headphones worn on head!
        cd.arc(
            [cx - rx * 1.24, cy - ry * 1.36, cx + rx * 1.24, cy + ry * 0.42],
            start=182,
            end=358,
            fill=rgba(col),
            width=18,
        )
        cd.arc(
            [cx - rx * 1.24, cy - ry * 1.36, cx + rx * 1.24, cy + ry * 0.42],
            start=182,
            end=358,
            fill=INK,
            width=4,
        )
        for side in (-1, 1):
            hx = cx + side * rx * 1.14
            hy = cy + ry * 0.04
            cd.rounded_rectangle([hx - 24, hy - 44, hx + 24, hy + 44], radius=16, fill=rgba(col), outline=INK, width=4)
            cd.rounded_rectangle([hx - 12, hy - 28, hx + 12, hy + 28], radius=9, fill=(214, 174, 96, 255))
        return

    # Cast soft brim shadow on forehead
    sh_m = Image.new("L", (W, H), 0)
    sh_m.paste(hm, (0, 16))
    sh_m = sh_m.filter(ImageFilter.GaussianBlur(radius=10))
    sh_arr = (np.asarray(sh_m, dtype=np.float32) / 255.0) * (np.asarray(face_mask, dtype=np.float32) / 255.0)
    sh_rgba = np.zeros((H, W, 4), dtype=np.uint8)
    sh_rgba[:, :, 0:3] = (48, 28, 22)
    sh_rgba[:, :, 3] = np.clip(sh_arr * 95, 0, 255).astype(np.uint8)
    canvas.alpha_composite(Image.fromarray(sh_rgba, mode="RGBA"))

    # Paint shaded headwear
    paint_shaded_mask(
        canvas,
        hm,
        col,
        light_pos=(cx - rx * 0.85, cy - ry * 1.45),
        light_radius=rx * 2.5,
        highlight_rgb=shade(col, 1.32, warm_shift=0.3),
        shadow_rgb=shade(col, 0.56, warm_shift=-0.1),
        rim_left=0.34,
        noise_amp=7.0 if hw in ("ushanka", "pillbox_fur", "beanie", "beanie_pom") else 4.5,
        rng_seed=spec.seed + 91,
    )

    for pts in outlines:
        draw_smooth_polyline(cd, pts + [pts[0]], INK, 4.2)

    # Extra headwear detailing
    for kind, data in extra_draws:
        if kind == "stem":
            sx, sy = data
            cd.line([(sx, sy), (sx - 8, sy - 20)], fill=INK, width=7)
        elif kind == "ribbon":
            x0, y0, x1, y1 = data
            rib_col = hex_rgb(spec.scarf_color) if spec.scarf_color else (196, 134, 58)
            cd.rectangle([x0, y0, x1, y1], fill=rgba(rib_col), outline=INK, width=3)
        elif kind == "beanie_cuff":
            cuff = catmull_rom_closed([
                (cx - rx * 1.18, cy - ry * 0.92),
                (cx, cy - ry * 1.02),
                (cx + rx * 1.18, cy - ry * 0.92),
                (cx + rx * 1.20, cy - ry * 0.56),
                (cx, cy - ry * 0.68),
                (cx - rx * 1.20, cy - ry * 0.56),
            ], 8)
            cm = Image.new("L", (W, H), 0)
            ImageDraw.Draw(cm).polygon(cuff, fill=255)
            paint_shaded_mask(canvas, cm, shade(col, 0.92), (cx - 80, cy - ry * 0.9), 220, noise_amp=6.0, rng_seed=spec.seed + 92)
            for rx_line in range(int(cx - rx * 1.08), int(cx + rx * 1.10), 18):
                cd.line([(rx_line, cy - ry * 0.96), (rx_line, cy - ry * 0.60)], fill=rgba(shade(col, 0.58), 140), width=3)
            draw_smooth_polyline(cd, cuff + [cuff[0]], INK, 4.0)
        elif kind == "ushanka_front":
            fp = catmull_rom_closed([
                (cx - rx * 1.04, cy - ry * 1.38),
                (cx, cy - ry * 1.46),
                (cx + rx * 1.04, cy - ry * 1.38),
                (cx + rx * 1.12, cy - ry * 0.62),
                (cx, cy - ry * 0.72),
                (cx - rx * 1.12, cy - ry * 0.62),
            ], 8)
            fm = Image.new("L", (W, H), 0)
            ImageDraw.Draw(fm).polygon(fp, fill=255)
            paint_shaded_mask(canvas, fm, shade(col, 1.12, warm_shift=0.15), (cx - 70, cy - ry * 1.2), 240, noise_amp=9.0, rng_seed=spec.seed + 93)
            draw_smooth_polyline(cd, fp + [fp[0]], INK_SOFT, 3.8)
        elif kind == "visor_and_badge":
            # Glossy dark leather visor + brass emblem!
            visor = catmull_rom_closed([
                (cx - rx * 1.10, cy - ry * 0.72),
                (cx, cy - ry * 0.84),
                (cx + rx * 1.10, cy - ry * 0.72),
                (cx + rx * 0.98, cy - ry * 0.42),
                (cx, cy - ry * 0.56),
                (cx - rx * 0.98, cy - ry * 0.42),
            ], 8)
            vm = Image.new("L", (W, H), 0)
            ImageDraw.Draw(vm).polygon(visor, fill=255)
            paint_shaded_mask(canvas, vm, (34, 30, 32), (cx - 70, cy - ry * 0.65), 180, highlight_rgb=(112, 104, 108), shadow_rgb=(16, 14, 16), noise_amp=2.0, rng_seed=spec.seed + 94)
            draw_smooth_polyline(cd, visor + [visor[0]], INK, 4.0)
            # Gold cap cord
            cd.line([(cx - rx * 1.04, cy - ry * 0.76), (cx + rx * 1.04, cy - ry * 0.76)], fill=(224, 178, 76, 245), width=7)
            # Centered brass railway/keeper emblem
            ex, ey = cx, cy - ry * 1.12
            cd.ellipse([ex - 20, ey - 20, ex + 20, ey + 20], fill=(226, 180, 80, 255), outline=INK, width=3)
            cd.ellipse([ex - 9, ey - 9, ex + 9, ey + 9], fill=(148, 44, 42, 255) if data != "keeper_cap" else (38, 66, 102, 255))
        elif kind == "small_visor":
            visor = catmull_rom_closed([
                (cx - rx * 0.98, cy - ry * 0.72),
                (cx, cy - ry * 0.80),
                (cx + rx * 0.98, cy - ry * 0.72),
                (cx + rx * 0.86, cy - ry * 0.50),
                (cx, cy - ry * 0.60),
                (cx - rx * 0.86, cy - ry * 0.50),
            ], 8)
            cd.polygon(visor, fill=rgba(shade(col, 0.68)), outline=INK)
        elif kind == "toque_pleats":
            for px in range(int(cx - rx * 0.78), int(cx + rx * 0.80), 34):
                cd.line([(px, cy - ry * 1.72), (px, cy - ry * 1.04)], fill=(198, 190, 178, 170), width=4)


def apply_cafe_rim_lighting(canvas: Image.Image, seed: int) -> Image.Image:
    """
    Apply authentic cozy night railway cafe atmospheric lighting strictly inside the alpha cutout:
    - Warm golden amber rim light (#FFB95C) kissing the left silhouette edge (counter lamp!)
    - Subtle cool night-window blue bounce (#304B7A) on the far-right contour edge
    - Gentle painterly warm vignette & paper micro-grain
    """
    arr = np.asarray(canvas, dtype=np.float32)
    alpha = arr[:, :, 3] / 255.0
    if alpha.max() < 0.01:
        return canvas

    # Compute smooth silhouette distance-from-left-edge and distance-from-right-edge
    a_blur = np.asarray(canvas.split()[3].filter(ImageFilter.GaussianBlur(radius=9.0)), dtype=np.float32) / 255.0
    grad_x = np.zeros_like(a_blur)
    grad_x[:, 1:-1] = (a_blur[:, 2:] - a_blur[:, :-2]) * 0.5

    # Left-facing silhouette rim (grad_x > 0 means interior is to the right -> this is the LEFT edge!)
    left_rim = np.clip(grad_x * 9.5, 0.0, 1.0) * alpha
    # Right-facing silhouette rim (grad_x < 0 -> RIGHT edge!)
    right_rim = np.clip(-grad_x * 7.5, 0.0, 1.0) * alpha

    # Top-left warm lamp falloff
    lamp_glow = np.clip(1.0 - np.sqrt(((X_GRID - 120.0) / 680.0) ** 2 + ((Y_GRID - 220.0) / 760.0) ** 2), 0.0, 1.0)

    rgb = arr[:, :, :3].copy()

    # Golden amber rim light on left edge
    gold = np.array([255.0, 192.0, 102.0], dtype=np.float32)
    rim_strength = left_rim * (0.42 + 0.32 * lamp_glow)
    for c in range(3):
        rgb[:, :, c] = rgb[:, :, c] * (1.0 - rim_strength) + gold[c] * rim_strength

    # Subtle warm overall cafe ambiance wash from upper-left
    warm_wash = lamp_glow * alpha * 0.075
    rgb[:, :, 0] += 255.0 * warm_wash
    rgb[:, :, 1] += 186.0 * warm_wash
    rgb[:, :, 2] += 95.0 * warm_wash

    # Subtle cool night-window bounce on far-right edge
    cool = np.array([48.0, 74.0, 122.0], dtype=np.float32)
    cool_strength = right_rim * 0.24
    for c in range(3):
        rgb[:, :, c] = rgb[:, :, c] * (1.0 - cool_strength) + cool[c] * cool_strength

    # Subtle fine gouache paper grain inside silhouette
    rng = np.random.default_rng(seed + 999)
    grain = rng.normal(0.0, 2.6, size=(H // 2, W // 2)).astype(np.float32)
    grain_up = np.asarray(
        Image.fromarray(np.clip(grain + 128, 0, 255).astype(np.uint8), mode="L").resize((W, H), Image.Resampling.BILINEAR),
        dtype=np.float32,
    ) - 128.0
    rgb += grain_up[:, :, None] * alpha[:, :, None]

    out = np.dstack([np.clip(rgb, 0, 255).astype(np.uint8), arr[:, :, 3].astype(np.uint8)])
    return Image.fromarray(out, mode="RGBA")


def render_portrait(spec: CharacterSpec) -> Image.Image:
    canvas = Image.new("RGBA", (W, H), (0, 0, 0, 0))

    skin_rgb = hex_rgb(SKINS[spec.skin])
    hair_rgb = hex_rgb(HAIRS[spec.hair_color])

    # Slight vertical adjustment for tall headwear (chef toque, fedora, ushanka) so nothing clips top edge!
    tall_hats = ("chef_toque", "fedora", "beanie_pom", "ushanka", "railway_cap", "postman_cap", "keeper_cap")
    cy = 344.0 if spec.headwear == "chef_toque" else (324.0 if spec.headwear in tall_hats else 296.0)
    cx = W * 0.5

    # Generous expressive portrait head proportions (matches char_alina / char_matvey framing!)
    rx = 118.0 if spec.gender == "M" else 110.0
    ry = 144.0 if spec.gender == "M" else 138.0
    if spec.face_shape == "broad":
        rx *= 1.06
    elif spec.face_shape == "slender":
        rx *= 0.93
        ry *= 1.03
    elif spec.face_shape == "round":
        rx *= 1.04
        ry *= 0.96

    # Layer order: Back Hair -> Torso/Outfit/Scarf/Prop -> Ears & Face & Eyes/Mouth -> Front Hair -> Eyewear -> Headwear -> Cafe Rim Lighting
    draw_back_hair(canvas, spec, cx, cy, rx, ry, hair_rgb)
    draw_torso_and_outfit(canvas, spec, cx, cy, rx, ry, skin_rgb)
    face_mask = draw_face_and_features(canvas, spec, cx, cy, rx, ry, skin_rgb, hair_rgb)
    draw_front_hair(canvas, spec, cx, cy, rx, ry, hair_rgb, face_mask)
    draw_eyewear(canvas, spec, cx, cy, rx, ry)
    draw_headwear(canvas, spec, cx, cy, rx, ry, face_mask)

    canvas = apply_cafe_rim_lighting(canvas, spec.seed)

    # Downsample 2x -> 384x480 with Lanczos for razor-clean painterly antialiasing
    return canvas.resize((OUT_W, OUT_H), Image.Resampling.LANCZOS)


# ---------------------------------------------------------------------------
# Full Roster Definitions: 14 Story Regulars + 68 Generic Passengers = 82
# ---------------------------------------------------------------------------
def build_story_specs() -> List[CharacterSpec]:
    return [
        # 07. Григорий Семёнович — Часовщик с вокзальной башни
        CharacterSpec(
            art_key="char_story_07",
            name="Григорий Семёнович",
            role="Часовщик с вокзальной башни",
            gender="M",
            age="elder",
            skin="light_rosy",
            hair_color="silver",
            hair_style="receding_elder",
            eye_color="warm_brown",
            face_shape="oval",
            expression="gentle_elder",
            brow_style="thick",
            facial_hair="salt_beard",
            headwear="none",
            eyewear="loupe",
            outfit="vest_tie",
            outfit_color="#5B4634",
            inner_color="#F0E6D2",
            scarf_style="none",
            scarf_color="#8E3B32",
            story_prop="pocket_watch_chain",
            seed=107,
        ),
        # 08. Элеонора — Оперная певица
        CharacterSpec(
            art_key="char_story_08",
            name="Элеонора",
            role="Оперная певица",
            gender="F",
            age="adult",
            skin="ivory_peach",
            hair_color="espresso",
            hair_style="updo_pearl",
            eye_color="forest_green",
            face_shape="heart",
            expression="rosy_glam",
            brow_style="arched",
            headwear="none",
            eyewear="none",
            outfit="evening_stole",
            outfit_color="#5C243D",
            inner_color="#2A1622",
            scarf_style="fur_stole",
            scarf_color="#EDE0CC",
            earrings="pearl",
            seed=108,
        ),
        # 09. Марфа Петровна — Хозяйка ночной пекарни
        CharacterSpec(
            art_key="char_story_09",
            name="Марфа Петровна",
            role="Хозяйка ночной пекарни",
            gender="F",
            age="middle",
            skin="light_rosy",
            hair_color="chestnut",
            hair_style="kerchief_bun",
            eye_color="hazel",
            face_shape="round",
            expression="cheerful",
            brow_style="soft",
            headwear="kerchief",
            headwear_color="#C65D3B",
            eyewear="none",
            outfit="apron",
            outfit_color="#A84C32",
            inner_color="#F2E7D3",
            earrings="stud",
            story_prop="bread_loaf",
            seed=109,
        ),
        # 10. Арсений — Астроном из обсерватории
        CharacterSpec(
            art_key="char_story_10",
            name="Арсений",
            role="Астроном из обсерватории",
            gender="M",
            age="young",
            skin="fair_warm",
            hair_color="raven",
            hair_style="short_tousled",
            eye_color="deep_blue",
            face_shape="slender",
            expression="thoughtful",
            brow_style="thoughtful",
            headwear="none",
            eyewear="round_gold",
            outfit="overcoat",
            outfit_color="#A88254",
            inner_color="#2B3248",
            scarf_style="starry",
            scarf_color="#263B6B",
            seed=110,
        ),
        # 11. Иосиф Маркович — Букинист-антиквар
        CharacterSpec(
            art_key="char_story_11",
            name="Иосиф Маркович",
            role="Букинист-антиквар",
            gender="M",
            age="elder",
            skin="fair_warm",
            hair_color="snow",
            hair_style="receding_elder",
            eye_color="slate_grey",
            face_shape="slender",
            expression="gentle_elder",
            brow_style="thick",
            facial_hair="mustache",
            headwear="none",
            eyewear="round_tortoise",
            outfit="cardigan",
            outfit_color="#6E2D36",
            inner_color="#E8DEC8",
            scarf_style="none",
            story_prop="antique_book",
            seed=111,
        ),
        # 12. Светлана — Водитель ночного трамвая
        CharacterSpec(
            art_key="char_story_12",
            name="Светлана",
            role="Водитель ночного трамвая",
            gender="F",
            age="adult",
            skin="warm_beige",
            hair_color="auburn",
            hair_style="bob",
            eye_color="teal_blue",
            face_shape="oval",
            expression="confident",
            brow_style="arched",
            headwear="railway_cap",
            headwear_color="#253A52",
            eyewear="none",
            outfit="uniform",
            outfit_color="#28405A",
            inner_color="#D9E2EA",
            scarf_style="plaid",
            scarf_color="#943E34",
            earrings="stud",
            seed=112,
        ),
        # 13. Ксения — Ботаник из оранжереи
        CharacterSpec(
            art_key="char_story_13",
            name="Ксения",
            role="Ботаник из оранжереи",
            gender="F",
            age="young",
            skin="ivory_peach",
            hair_color="honey",
            hair_style="side_braid",
            eye_color="forest_green",
            face_shape="heart",
            expression="warm_smile",
            brow_style="soft",
            headwear="none",
            eyewear="none",
            outfit="overcoat",
            outfit_color="#536846",
            inner_color="#C9963A",
            scarf_style="none",
            freckles=True,
            story_prop="botanical_sprig",
            seed=113,
        ),
        # 14. Руслан — Джазовый саксофонист
        CharacterSpec(
            art_key="char_story_14",
            name="Руслан",
            role="Джазовый саксофонист",
            gender="M",
            age="adult",
            skin="golden_tan",
            hair_color="espresso",
            hair_style="short_tousled",
            eye_color="amber",
            face_shape="square",
            expression="confident",
            brow_style="thick",
            facial_hair="goatee",
            headwear="fedora",
            headwear_color="#2C2B30",
            eyewear="none",
            outfit="leather",
            outfit_color="#2B2322",
            inner_color="#742C36",
            scarf_style="none",
            scarf_color="#C88432",
            story_prop="saxophone_bell",
            seed=114,
        ),
        # 15. Пётр Алексеевич — Почтмейстер ночной сортировки
        CharacterSpec(
            art_key="char_story_15",
            name="Пётр Алексеевич",
            role="Почтмейстер ночной сортировки",
            gender="M",
            age="middle",
            skin="light_rosy",
            hair_color="salt_pepper",
            hair_style="side_part",
            eye_color="deep_blue",
            face_shape="square",
            expression="warm_smile",
            brow_style="thick",
            facial_hair="mustache",
            headwear="postman_cap",
            headwear_color="#2A4064",
            eyewear="none",
            outfit="uniform",
            outfit_color="#2D456A",
            inner_color="#E8E4DA",
            scarf_style="none",
            story_prop="mail_satchel",
            seed=115,
        ),
        # 16. Валерия — Актриса камерного театра
        CharacterSpec(
            art_key="char_story_16",
            name="Валерия",
            role="Актриса камерного театра",
            gender="F",
            age="adult",
            skin="fair_warm",
            hair_color="copper",
            hair_style="flowing_copper",
            eye_color="hazel",
            face_shape="heart",
            expression="rosy_glam",
            brow_style="arched",
            headwear="beret",
            headwear_color="#8E2836",
            eyewear="none",
            outfit="overcoat",
            outfit_color="#275246",
            inner_color="#EEDCC8",
            scarf_style="silk",
            scarf_color="#C68E48",
            earrings="gold_hoop",
            seed=116,
        ),
        # 17. Борис Львович — Шахматный гроссмейстер
        CharacterSpec(
            art_key="char_story_17",
            name="Борис Львович",
            role="Шахматный гроссмейстер",
            gender="M",
            age="elder",
            skin="fair_warm",
            hair_color="silver",
            hair_style="swept_back",
            eye_color="slate_grey",
            face_shape="slender",
            expression="thoughtful",
            brow_style="thoughtful",
            facial_hair="none",
            headwear="none",
            eyewear="half_moon",
            outfit="overcoat",
            outfit_color="#48505C",
            inner_color="#242730",
            scarf_style="none",
            story_prop="chess_pin",
            seed=117,
        ),
        # 18. Дарья — Метеоролог северной станции
        CharacterSpec(
            art_key="char_story_18",
            name="Дарья",
            role="Метеоролог северной станции",
            gender="F",
            age="young",
            skin="ivory_peach",
            hair_color="ash_blonde",
            hair_style="wavy_shoulder",
            eye_color="deep_blue",
            face_shape="round",
            expression="cheerful",
            brow_style="soft",
            headwear="beanie_pom",
            headwear_color="#DFD2BC",
            eyewear="none",
            outfit="parka",
            outfit_color="#2E6472",
            inner_color="#D9CBB8",
            scarf_style="none",
            freckles=True,
            story_prop="neck_headphones",
            seed=118,
        ),
        # 19. Андрей — Шеф вагона-ресторана
        CharacterSpec(
            art_key="char_story_19",
            name="Андрей",
            role="Шеф вагона-ресторана",
            gender="M",
            age="adult",
            skin="warm_beige",
            hair_color="chestnut",
            hair_style="short_tousled",
            eye_color="warm_brown",
            face_shape="broad",
            expression="cheerful",
            brow_style="thick",
            facial_hair="curled_mustache",
            headwear="chef_toque",
            headwear_color="#F2ECE0",
            eyewear="none",
            outfit="chef",
            outfit_color="#EAE4D8",
            inner_color="#FFFFFF",
            scarf_style="neckerchief",
            scarf_color="#8C2C32",
            seed=119,
        ),
        # 20. Фёдор Иванович — Смотритель разводного моста
        CharacterSpec(
            art_key="char_story_20",
            name="Фёдор Иванович",
            role="Смотритель разводного моста",
            gender="M",
            age="elder",
            skin="olive_warm",
            hair_color="salt_pepper",
            hair_style="swept_back",
            eye_color="teal_blue",
            face_shape="broad",
            expression="gentle_elder",
            brow_style="thick",
            facial_hair="salt_beard",
            headwear="keeper_cap",
            headwear_color="#202F42",
            eyewear="none",
            outfit="peacoat",
            outfit_color="#233246",
            inner_color="#D4C7B0",
            scarf_style="knit",
            scarf_color="#8E562E",
            seed=120,
        ),
    ]


# 68 Distinct Generic Passengers — matched 1-to-1 with NightPlatformGuestCatalog.cs!
PASSENGER_MANIFEST = [
    # (idx, name, role, gender, age, outfit_hint, headwear_hint, eyewear_hint, scarf_hint)
    (1, "Полина", "Реставратор картин", "F", "adult", "cardigan", "beret", "round_gold", "silk"),
    (2, "Олег", "Ночной диспетчер", "M", "middle", "uniform", "railway_cap", "rect_dark", "none"),
    (3, "Аглая", "Флорист с букетом", "F", "young", "overcoat", "headband", "none", "knit"),
    (4, "Максим", "Инженер мостов", "M", "adult", "trench", "none", "rect_dark", "plaid"),
    (5, "Екатерина", "Путешественник-блогер", "F", "young", "parka", "beanie_pom", "none", "striped"),
    (6, "Владимир", "Дирижёр камерного оркестра", "M", "elder", "overcoat", "fedora", "half_moon", "silk"),
    (7, "Надежда", "Переводчица с французского", "F", "adult", "trench", "beret", "cat_eye", "silk"),
    (8, "Сергей", "Мастер по ремонту часов", "M", "elder", "vest_tie", "newsboy", "round_tortoise", "none"),
    (9, "Варвара", "Иллюстратор детских книг", "F", "young", "sweater", "beret", "round_gold", "knit"),
    (10, "Николай", "Геолог из экспедиции", "M", "middle", "parka", "ushanka", "none", "plaid"),
    (11, "Галина Сергеевна", "Учительница литературы", "F", "elder", "cardigan", "pillbox_fur", "round_gold", "shawl"),
    (12, "Роман", "Звукорежиссёр кино", "M", "adult", "hoodie_jacket", "headphones_on", "none", "none"),
    (13, "Юлия", "Кондитер-шоколатье", "F", "young", "apron", "headband", "none", "neckerchief"),
    (14, "Евгений", "Архивариус железной дороги", "M", "elder", "vest_tie", "none", "round_tortoise", "plaid"),
    (15, "Инна", "Стеклодув-художник", "F", "adult", "denim", "beanie", "none", "striped"),
    (16, "Павел", "Фельдшер скорой помощи", "M", "adult", "parka", "beanie", "none", "knit"),
    (17, "Людмила", "Коллекционер винтажных открыток", "F", "middle", "overcoat", "wide_brim", "cat_eye", "silk"),
    (18, "Антон", "Велокурьер ночного города", "M", "young", "hoodie_jacket", "beanie", "none", "striped"),
    (19, "Милана", "Виолончелистка", "F", "young", "turtleneck", "none", "none", "silk"),
    (20, "Геннадий", "Капитан буксира", "M", "elder", "peacoat", "keeper_cap", "none", "knit"),
    (21, "Алиса", "Графический дизайнер", "F", "young", "denim", "headphones_on", "round_gold", "none"),
    (22, "Станислав", "Театральный критик", "M", "middle", "overcoat", "fedora", "monocle", "plaid"),
    (23, "Зоя Ивановна", "Вышивальщица гобеленов", "F", "elder", "shawl", "kerchief", "half_moon", "none"),
    (24, "Вадим", "Оператор маяка", "M", "middle", "peacoat", "beanie", "none", "knit"),
    (25, "Кристина", "Балерина после репетиции", "F", "young", "overcoat", "none", "none", "fur_stole"),
    (26, "Богдан", "Плотник-краснодеревщик", "M", "adult", "denim", "newsboy", "none", "plaid"),
    (27, "Татьяна", "Ветеринар ночной клиники", "F", "adult", "parka", "hood", "round_tortoise", "knit"),
    (28, "Леонид", "Историк архитектуры", "M", "elder", "trench", "fedora", "round_gold", "plaid"),
    (29, "Ольга", "Журналистка газеты", "F", "adult", "trench", "none", "rect_dark", "silk"),
    (30, "Артём", "Инди-разработчик игр", "M", "young", "hoodie_jacket", "beanie", "rect_dark", "none"),
    (31, "Елена", "Керамист из мастерской", "F", "adult", "sweater", "headband", "none", "knit"),
    (32, "Юрий", "Пилот грузового рейса", "M", "middle", "leather", "none", "sunglasses", "striped"),
    (33, "Диана", "Парфюмер-технолог", "F", "adult", "overcoat", "beret", "none", "silk"),
    (34, "Михаил", "Картограф-топограф", "M", "middle", "trench", "newsboy", "round_tortoise", "plaid"),
    (35, "Снежана", "Инструктор по фигурному катанию", "F", "young", "parka", "beanie_pom", "none", "knit"),
    (36, "Константин", "Дипломатический курьер", "M", "adult", "overcoat", "fedora", "none", "silk"),
    (37, "Раиса", "Хозяйка антикварной лавки", "F", "elder", "shawl", "pillbox_fur", "cat_eye", "none"),
    (38, "Глеб", "Сварщик-монтажник", "M", "adult", "parka", "ushanka", "none", "striped"),
    (39, "Яна", "Студентка-филолог", "F", "young", "cardigan", "none", "round_gold", "plaid"),
    (40, "Семён", "Настройщик роялей", "M", "elder", "vest_tie", "none", "half_moon", "none"),
    (41, "Вероника", "Фотожурналист в дороге", "F", "adult", "leather", "beanie", "none", "striped"),
    (42, "Иван", "Егерь заповедника", "M", "middle", "parka", "ushanka", "none", "knit"),
    (43, "Наталья", "Экскурсовод по старому городу", "F", "middle", "overcoat", "wide_brim", "none", "plaid"),
    (44, "Филипп", "Бариста-путешественник", "M", "young", "denim", "beanie", "round_tortoise", "none"),
    (45, "Анна", "Скрипичный мастер", "F", "adult", "cardigan", "none", "round_gold", "silk"),
    (46, "Валерий", "Инженер-связист", "M", "middle", "uniform", "none", "rect_dark", "none"),
    (47, "Лидия", "Дизайнер шляпок", "F", "middle", "overcoat", "wide_brim", "none", "fur_stole"),
    (48, "Егор", "Сноубордист на пересадке", "M", "young", "parka", "beanie_pom", "sunglasses", "none"),
    (49, "Маргарита", "Ювелир-гравёр", "F", "adult", "turtleneck", "none", "cat_eye", "silk"),
    (50, "Александр", "Судовой механик", "M", "middle", "peacoat", "newsboy", "none", "striped"),
    (51, "Ульяна", "Аспирантка-биолог", "F", "young", "sweater", "hood", "round_gold", "none"),
    (52, "Георгий", "Коллекционер пластинок", "M", "adult", "leather", "headphones_on", "round_tortoise", "none"),
    (53, "Лариса", "Модельер зимних пальто", "F", "middle", "overcoat", "beret", "none", "fur_stole"),
    (54, "Виталий", "Водитель-дальнобойщик", "M", "middle", "denim", "ushanka", "none", "plaid"),
    (55, "Карина", "Актриса дубляжа", "F", "young", "turtleneck", "headband", "none", "silk"),
    (56, "Степан", "Кузнец художественной ковки", "M", "adult", "leather", "none", "none", "knit"),
    (57, "Зинаида", "Агроном-селекционер", "F", "elder", "cardigan", "kerchief", "round_gold", "shawl"),
    (58, "Никита", "Астрофотограф", "M", "young", "parka", "beanie", "none", "starry"),
    (59, "Жанна", "Режиссёр документального кино", "F", "adult", "trench", "beret", "rect_dark", "striped"),
    (60, "Эдуард", "Сомелье чая и специй", "M", "middle", "vest_tie", "fedora", "monocle", "none"),
    (61, "Майя", "Аниматор кукольного театра", "F", "young", "sweater", "beanie_pom", "none", "knit"),
    (62, "Тарас", "Полярный радист", "M", "middle", "peacoat", "ushanka", "none", "knit"),
    (63, "Елизавета", "Редактор книжного издательства", "F", "adult", "overcoat", "none", "cat_eye", "silk"),
    (64, "Захар", "Стеклоочиститель высоток", "M", "young", "hoodie_jacket", "beanie", "none", "striped"),
    (65, "Ирина", "Преподаватель фортепиано", "F", "middle", "cardigan", "pillbox_fur", "half_moon", "silk"),
    (66, "Давид", "Скульптор по камню", "M", "adult", "turtleneck", "beret", "none", "plaid"),
    (67, "Алёна", "Декоратор витрин", "F", "young", "denim", "headband", "none", "knit"),
    (68, "Всеволод", "Поэт-романтик", "M", "adult", "overcoat", "none", "round_gold", "silk"),
]

# Cozy autumn/winter curated palette lists for rich diversity across all 68 passengers
COAT_PALETTE = [
    "#3B4D63", "#6B333D", "#355343", "#7D5838", "#4D455C", "#2F4550",
    "#8A4B34", "#4E5B3E", "#5A3A48", "#3D556E", "#735F42", "#2C3848",
    "#6B4236", "#3E5D58", "#5E4B3E", "#4A3A54", "#82613C", "#2D473C",
]
INNER_PALETTE = [
    "#E8DEC8", "#D9C5A8", "#C8B69E", "#2D303C", "#6E3538", "#3B5246",
    "#D4A556", "#8E6E52", "#E2D2C0", "#4A5A6E", "#A66A48", "#F0E8D8",
]
SCARF_PALETTE = [
    "#8E3436", "#3A5F52", "#B87A32", "#344C74", "#6B3858", "#9E4D32",
    "#4C6E66", "#C49246", "#543C66", "#7E3C3C", "#2D5262", "#A4643A",
]
HAT_PALETTE = [
    "#4B362E", "#2D3D52", "#6E2E3A", "#385244", "#7E5B3C", "#3A3A44",
    "#8C4632", "#4E425C", "#2B4854", "#A4845E", "#5A383E", "#344234",
]

F_HAIR_STYLES = ["long_waves", "wavy_shoulder", "bob", "high_bun", "low_chignon", "ponytail", "side_braid", "curly_afro", "retro_bob", "flowing_copper", "pixie"]
M_HAIR_STYLES = ["short_tousled", "side_part", "swept_back", "crew", "medium_shag", "messy_artist", "curly_afro"]
ELDER_M_HAIR = ["receding_elder", "swept_back", "side_part"]
ELDER_F_HAIR = ["low_chignon", "kerchief_bun", "bob", "wavy_shoulder"]

SKIN_KEYS = list(SKINS.keys())
HAIR_KEYS_YOUNG = ["espresso", "chestnut", "auburn", "copper", "honey", "ash_blonde", "raven", "ginger", "warm_brown", "dark_blonde", "burgundy_dark"]
HAIR_KEYS_ELDER = ["silver", "salt_pepper", "snow"]
EYE_KEYS = list(EYES.keys())
FACE_SHAPES_F = ["oval", "heart", "round", "slender"]
FACE_SHAPES_M = ["square", "oval", "broad", "slender", "round"]
EXPR_F = ["warm_smile", "serene", "cheerful", "confident", "thoughtful", "rosy_glam"]
EXPR_M = ["warm_smile", "serene", "cheerful", "confident", "thoughtful"]
M_FACIAL_HAIR = ["none", "none", "stubble", "full_beard", "goatee", "mustache", "curled_mustache"]


def build_passenger_specs() -> List[CharacterSpec]:
    specs = []
    for idx, name, role, gender, age, outfit, headwear, eyewear, scarf in PASSENGER_MANIFEST:
        rng = random.Random(2000 + idx * 37)
        skin = SKIN_KEYS[(idx * 3 + rng.randint(0, 2)) % len(SKIN_KEYS)]
        if age == "elder":
            hair_color = HAIR_KEYS_ELDER[idx % len(HAIR_KEYS_ELDER)]
            hair_style = ELDER_F_HAIR[idx % len(ELDER_F_HAIR)] if gender == "F" else ELDER_M_HAIR[idx % len(ELDER_M_HAIR)]
        else:
            hair_color = HAIR_KEYS_YOUNG[(idx * 5 + rng.randint(0, 3)) % len(HAIR_KEYS_YOUNG)]
            hair_style = F_HAIR_STYLES[idx % len(F_HAIR_STYLES)] if gender == "F" else M_HAIR_STYLES[idx % len(M_HAIR_STYLES)]

        eye_color = EYE_KEYS[(idx * 2 + rng.randint(0, 3)) % len(EYE_KEYS)]
        face_shape = FACE_SHAPES_F[idx % len(FACE_SHAPES_F)] if gender == "F" else FACE_SHAPES_M[idx % len(FACE_SHAPES_M)]

        if age == "elder":
            expr = "gentle_elder" if idx % 3 != 0 else "warm_smile"
        else:
            expr = EXPR_F[idx % len(EXPR_F)] if gender == "F" else EXPR_M[idx % len(EXPR_M)]

        brow = rng.choice(["arched", "soft", "refined"] if gender == "F" else ["thick", "soft", "thoughtful"])
        facial_hair = "none"
        if gender == "M":
            if age == "elder":
                facial_hair = ["salt_beard", "mustache", "none", "full_beard"][idx % 4]
            elif age == "young":
                facial_hair = ["none", "none", "stubble", "goatee"][idx % 4]
            else:
                facial_hair = M_FACIAL_HAIR[idx % len(M_FACIAL_HAIR)]

        outfit_color = COAT_PALETTE[(idx * 5) % len(COAT_PALETTE)]
        inner_color = INNER_PALETTE[(idx * 3 + 1) % len(INNER_PALETTE)]
        scarf_color = SCARF_PALETTE[(idx * 7 + 2) % len(SCARF_PALETTE)]
        if scarf == "fur_stole":
            scarf_color = "#E9DEC8" if idx % 2 == 0 else "#CFC2AE"
        elif scarf == "starry":
            scarf_color = "#23365E"
        headwear_color = HAT_PALETTE[(idx * 4 + 3) % len(HAT_PALETTE)]

        earrings = "none"
        if gender == "F" and headwear not in ("ushanka", "hood", "headphones_on"):
            earrings = ["none", "pearl", "gold_hoop", "stud"][idx % 4]

        freckles = (age == "young" and hair_color in ("ginger", "copper", "auburn", "honey")) or (idx % 11 == 0)

        specs.append(
            CharacterSpec(
                art_key=f"char_pass_{idx:02d}",
                name=name,
                role=role,
                gender=gender,
                age=age,
                skin=skin,
                hair_color=hair_color,
                hair_style=hair_style,
                eye_color=eye_color,
                face_shape=face_shape,
                expression=expr,
                brow_style=brow,
                facial_hair=facial_hair,
                headwear=headwear,
                headwear_color=headwear_color,
                eyewear=eyewear,
                outfit=outfit,
                outfit_color=outfit_color,
                inner_color=inner_color,
                scarf_style=scarf if outfit != "shawl" else "none",
                scarf_color=scarf_color,
                earrings=earrings,
                freckles=freckles,
                seed=500 + idx,
            )
        )
    return specs


# ---------------------------------------------------------------------------
# Visual Preview Sheet Builder (14 New Story + 10 Diverse Generic = 24)
# ---------------------------------------------------------------------------
def build_preview_sheet(story_specs: List[CharacterSpec], pass_specs: List[CharacterSpec], rendered_map: dict):
    sample_pass_indices = [0, 3, 5, 9, 11, 16, 19, 24, 31, 46]  # 10 highly varied passengers
    chosen = story_specs + [pass_specs[i] for i in sample_pass_indices]

    cols, rows = 6, 4
    cell_w, cell_h = 240, 330
    pad = 16
    header_h = 64

    sheet_w = cols * cell_w + (cols + 1) * pad
    sheet_h = header_h + rows * cell_h + (rows + 1) * pad
    sheet = Image.new("RGBA", (sheet_w, sheet_h), (26, 20, 18, 255))
    draw = ImageDraw.Draw(sheet)

    # Try loading a Cyrillic-capable Windows font
    font_title = None
    font_name = None
    font_role = None
    for fpath in (
        r"C:\Windows\Fonts\georgia.ttf",
        r"C:\Windows\Fonts\segoeui.ttf",
        r"C:\Windows\Fonts\arial.ttf",
    ):
        if os.path.exists(fpath):
            font_title = ImageFont.truetype(fpath, 26)
            font_name = ImageFont.truetype(fpath, 15)
            font_role = ImageFont.truetype(fpath, 12)
            break
    if font_title is None:
        font_title = ImageFont.load_default()
        font_name = font_title
        font_role = font_title

    draw.text(
        (pad, 18),
        "Night Platform Cafe — V2 Cast Preview (14 New Story Regulars + 10 Sample Passengers)",
        fill=(244, 214, 148, 255),
        font=font_title,
    )

    for idx, spec in enumerate(chosen):
        r = idx // cols
        c = idx % cols
        x0 = pad + c * (cell_w + pad)
        y0 = header_h + pad + r * (cell_h + pad)

        # Warm café booth backdrop card behind each cutout so alpha & rim-light are crystal clear!
        is_story = spec.art_key.startswith("char_story_")
        card_bg = (46, 34, 28, 255) if is_story else (34, 38, 46, 255)
        border_col = (218, 166, 78, 255) if is_story else (118, 126, 138, 255)
        draw.rounded_rectangle([x0, y0, x0 + cell_w, y0 + cell_h], radius=12, fill=card_bg, outline=border_col, width=2)

        # Subtle warm radial lamp behind character
        lamp = Image.new("RGBA", (cell_w, 260), (0, 0, 0, 0))
        ld = ImageDraw.Draw(lamp)
        ld.ellipse([20, 15, cell_w - 20, 235], fill=(235, 164, 78, 38))
        lamp = lamp.filter(ImageFilter.GaussianBlur(radius=22))
        sheet.alpha_composite(lamp, dest=(x0, y0 + 4))

        img = rendered_map[spec.art_key]
        # Scale 384x480 -> 216x270 cleanly
        thumb = img.resize((216, 270), Image.Resampling.LANCZOS)
        sheet.alpha_composite(thumb, dest=(x0 + (cell_w - 216) // 2, y0 + 6))

        # Label bar
        draw.rectangle([x0 + 2, y0 + 276, x0 + cell_w - 2, y0 + cell_h - 2], fill=(24, 18, 16, 238))
        tag = "STORY" if is_story else "GUEST"
        name_txt = f"{spec.name}"
        role_txt = f"{spec.role[:28]}"
        draw.text((x0 + 10, y0 + 281), name_txt, fill=(248, 232, 198, 255), font=font_name)
        draw.text((x0 + 10, y0 + 302), role_txt, fill=(198, 174, 138, 255), font=font_role)
        draw.text((x0 + cell_w - 48, y0 + 8), tag, fill=border_col, font=font_role)

    os.makedirs(os.path.dirname(PREVIEW_PATH), exist_ok=True)
    sheet.convert("RGB").save(PREVIEW_PATH, format="PNG")
    print(f"Saved preview sheet: {PREVIEW_PATH}")


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    story_specs = build_story_specs()
    pass_specs = build_passenger_specs()
    all_specs = story_specs + pass_specs
    print(f"Generating {len(all_specs)} painterly RGBA portraits ({len(story_specs)} story + {len(pass_specs)} generic)...")

    rendered = {}
    for i, spec in enumerate(all_specs, 1):
        img = render_portrait(spec)
        out_path = os.path.join(OUT_DIR, f"{spec.art_key}.png")
        img.save(out_path, format="PNG", optimize=True)
        rendered[spec.art_key] = img
        if i % 10 == 0 or i == len(all_specs):
            print(f"  [{i}/{len(all_specs)}] rendered {spec.art_key}.png ({spec.name})")

    build_preview_sheet(story_specs, pass_specs, rendered)
    print("Done! All 82 portraits generated cleanly.")


if __name__ == "__main__":
    main()
