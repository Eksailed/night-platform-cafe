#!/usr/bin/env python3
"""
Night Platform Cafe — V2 Props, Animated Window Exterior & Shop Icons Generator
================================================================================
Generates painterly 2D illustrated RGBA PNG assets matching the warm oak & brass
vintage railway cafe aesthetic of Tools/generate_realistic_assets.py:

  1. 15 Illustrated 2D Cafe Prop Sprites -> Assets/_Project/Art/Props/
     (curtains L/R, fairy lights, plants, neon sign, vinyl player + spinning disc,
      grinder mk2, steamer mk2, pastry case, bar stools, cafe tables, bookshelf,
      heater lamp, chalkboard menu)
  2. 9 Animated Living Window Exterior Layers -> Assets/_Project/Art/Exterior/
     (bg_cafe_interior_frame cutout from bg_cafe_unified.png, platform layer,
      night express train, drifting cloud, 4 rim-lit walking passengers, sunbeam)
  3. 9 New Realistic Shop Icons (256x256 RGBA, 2x supersampled) -> Assets/_Project/Art/UI/Icons/
  4. High-res labeled visual contact sheet for verification.

Usage:
  python Tools/generate_v2_props_and_window.py [--sheet PATH]
"""

from __future__ import annotations

import argparse
import math
import sys
import time
from pathlib import Path
from typing import Callable, Optional, Sequence, Tuple

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

# Import shared 3D lighting, lathe, glass, woodgrain & spline primitives
TOOLS_DIR = Path(__file__).resolve().parent
if str(TOOLS_DIR) not in sys.path:
    sys.path.insert(0, str(TOOLS_DIR))

from generate_realistic_assets import (  # noqa: E402
    KEY_COL,
    KEY_DIR,
    add_contact_ellipse_shadow,
    add_drop_shadow,
    blur_1d_axis,
    blur_array,
    brushed_noise,
    clamp01,
    draw_capsule_mask,
    draw_ellipse_mask,
    draw_poly_mask,
    draw_spline_ribbon_mask,
    fbm_noise,
    from_pil,
    gen_ico_cinnamon_bun,
    gen_ico_lemon_cake,
    gen_ico_pastry,
    hex_rgb,
    lerp,
    make_grid,
    make_rgba,
    norm3,
    over,
    render_coffee_bean,
    render_glass_vessel,
    render_handle,
    render_lathe_vessel,
    render_leaf,
    render_saucer,
    render_steam_wisps,
    rgb,
    shade_blinn_phong,
    shade_mask_3d,
    smoothstep,
    to_pil,
    verify_png,
    woodgrain_rgb,
)

# ---------------------------------------------------------------------------
# Output Directories & Shared Material Palette
# ---------------------------------------------------------------------------

REPO_ROOT = TOOLS_DIR.parent
BG_UNIFIED_PATH = REPO_ROOT / "Assets" / "_Project" / "Art" / "Generated" / "bg_cafe_unified.png"
PROPS_DIR = REPO_ROOT / "Assets" / "_Project" / "Art" / "Props"
EXTERIOR_DIR = REPO_ROOT / "Assets" / "_Project" / "Art" / "Exterior"
ICONS_DIR = REPO_ROOT / "Assets" / "_Project" / "Art" / "UI" / "Icons"

BRASS_BASE = hex_rgb("#C99638")
BRASS_BRIGHT = hex_rgb("#E8BE62")
BRASS_DARK = hex_rgb("#7A5218")
COPPER_BASE = hex_rgb("#C96F3C")
COPPER_LIGHT = hex_rgb("#E89864")
STEEL_BASE = hex_rgb("#BCC4CC")
OAK_DARK = hex_rgb("#3C2111")
OAK_MID = hex_rgb("#754423")
OAK_WARM = hex_rgb("#AC6D3C")
MAHOG_DARK = hex_rgb("#2C120A")
MAHOG_MID = hex_rgb("#5D2816")
MAHOG_WARM = hex_rgb("#8C4224")
LEATHER_DARK = hex_rgb("#461D0D")
LEATHER_MID = hex_rgb("#8B4320")
LEATHER_LIGHT = hex_rgb("#C5713B")
VELVET_DARK = hex_rgb("#2C070F")
VELVET_MID = hex_rgb("#6E1424")
VELVET_LIGHT = hex_rgb("#A6263A")


def save_rgba(arr: np.ndarray, path: Path, target_size: Tuple[int, int]) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    im = to_pil(arr)
    if im.size != target_size:
        im = im.resize(target_size, Image.Resampling.LANCZOS)
    im.save(path, format="PNG", optimize=True)


def add_glow(
    dst: np.ndarray,
    cx: float,
    cy: float,
    rx: float,
    ry: float,
    col: np.ndarray,
    strength: float = 0.65,
    power: float = 2.0,
) -> np.ndarray:
    """Soft additive-style radial warm halo composited safely onto RGBA canvas."""
    h, w, _ = dst.shape
    pad_x = int(rx * 1.4) + 4
    pad_y = int(ry * 1.4) + 4
    ix0, ix1 = max(0, int(cx) - pad_x), min(w, int(cx) + pad_x)
    iy0, iy1 = max(0, int(cy) - pad_y), min(h, int(cy) + pad_y)
    if ix1 <= ix0 or iy1 <= iy0:
        return dst
    out = dst.copy()
    yy, xx = np.mgrid[iy0:iy1, ix0:ix1].astype(np.float32)
    d = np.hypot((xx + 0.5 - cx) / max(rx, 1.0), (yy + 0.5 - cy) / max(ry, 1.0))
    g = np.power(clamp01(1.0 - d), power) * strength
    sub = out[iy0:iy1, ix0:ix1]
    # Soft screen-over glow so it blooms richly over transparent & opaque pixels alike
    sa = g[..., None]
    da = sub[..., 3:4]
    out_a = clamp01(sa + da * (1.0 - sa))
    # Premultiplied additive-tinted blend
    num = sub[..., :3] * da + col[None, None, :] * sa * (1.0 - 0.25 * sub[..., :3] * da)
    sub[..., :3] = clamp01(num / np.maximum(out_a, 1e-5))
    sub[..., 3:4] = out_a
    out[iy0:iy1, ix0:ix1] = sub
    return out


def over_additive_glow(dst: np.ndarray, glow_mask: np.ndarray, col: np.ndarray, strength: float = 0.8) -> np.ndarray:
    """Composite a 2D bloom mask softly as warm luminous glow onto RGBA canvas."""
    sa = clamp01(glow_mask * strength)[..., None]
    da = dst[..., 3:4]
    out_a = clamp01(sa + da * (1.0 - sa))
    num = dst[..., :3] * da + col[None, None, :] * sa
    out_rgb = clamp01(num / np.maximum(out_a, 1e-5))
    return np.concatenate([out_rgb, out_a], axis=-1)


def draw_rounded_rect_mask(
    w: int, h: int, x0: float, y0: float, x1: float, y1: float, radius: float
) -> np.ndarray:
    x, y = make_grid(w, h)
    cx = 0.5 * (x0 + x1)
    cy = 0.5 * (y0 + y1)
    bx = max(1.0, 0.5 * (x1 - x0) - radius)
    by = max(1.0, 0.5 * (y1 - y0) - radius)
    qx = np.abs(x - cx) - bx
    qy = np.abs(y - cy) - by
    d = np.hypot(np.maximum(qx, 0.0), np.maximum(qy, 0.0)) + np.minimum(np.maximum(qx, qy), 0.0) - radius
    return smoothstep(1.2, -1.2, d)


def paste_rgba_scaled(
    dst: np.ndarray, src: np.ndarray, cx: float, cy: float, target_w: int, target_h: int
) -> np.ndarray:
    """Alpha-composite a rescaled RGBA numpy image centered at (cx, cy)."""
    h, w, _ = dst.shape
    im = to_pil(src).resize((max(1, target_w), max(1, target_h)), Image.Resampling.LANCZOS)
    s_arr = from_pil(im)
    x0 = int(round(cx - target_w * 0.5))
    y0 = int(round(cy - target_h * 0.5))
    dx0, dy0 = max(0, x0), max(0, y0)
    dx1, dy1 = min(w, x0 + target_w), min(h, y0 + target_h)
    if dx1 <= dx0 or dy1 <= dy0:
        return dst
    sx0, sy0 = dx0 - x0, dy0 - y0
    sx1, sy1 = sx0 + (dx1 - dx0), sy0 + (dy1 - dy0)
    out = dst.copy()
    out[dy0:dy1, dx0:dx1] = over(out[dy0:dy1, dx0:dx1], s_arr[sy0:sy1, sx0:sx1])
    return out


def load_font(candidates: Sequence[str], size: int) -> ImageFont.FreeTypeFont:
    font_dirs = [Path("C:/Windows/Fonts"), Path("/usr/share/fonts")]
    for name in candidates:
        for fd in font_dirs:
            p = fd / name
            if p.exists():
                try:
                    return ImageFont.truetype(str(p), size)
                except Exception:
                    pass
        try:
            return ImageFont.truetype(name, size)
        except Exception:
            pass
    return ImageFont.load_default()


def render_brass_bar(
    w: int, h: int, p0: Tuple[float, float], p1: Tuple[float, float], r0: float, r1: Optional[float] = None,
    albedo: Optional[np.ndarray] = None,
) -> np.ndarray:
    m = draw_capsule_mask(w, h, p0, p1, r0, r1)
    b = brushed_noise(h, w, seed=19, streak=10, axis=1)
    alb = (albedo if albedo is not None else BRASS_BASE) * (1.0 + 0.08 * b[..., None])
    return shade_mask_3d(
        m, clamp01(alb),
        bevel_blur=max(2.0, min(r0, r1 or r0) * 0.65),
        height_scale=2.2,
        metallic=0.88,
        spec_strength=0.92,
        shininess=72.0,
        fresnel_strength=0.28,
        rim_darken=0.22,
    )


def render_edison_bulb(
    canvas: np.ndarray,
    cx: float,
    cy: float,
    scale: float = 1.0,
    tilt_deg: float = 0.0,
    glow_scale: float = 1.0,
) -> np.ndarray:
    """Render a vintage warm Edison teardrop filament bulb + brass socket + golden halo."""
    h, w, _ = canvas.shape
    # Outer warm radial halo first (behind glass/socket)
    out = add_glow(canvas, cx, cy + 16 * scale, 62 * scale * glow_scale, 58 * scale * glow_scale, hex_rgb("#FFAE38"), strength=0.34, power=2.3)
    out = add_glow(out, cx, cy + 15 * scale, 32 * scale * glow_scale, 34 * scale * glow_scale, hex_rgb("#FFD46A"), strength=0.58, power=1.9)

    # Local patch for crisp tilted bulb
    pw, ph = int(84 * scale), int(104 * scale)
    pw = max(32, pw + (pw % 2))
    ph = max(40, ph + (ph % 2))
    x, y = make_grid(pw, ph)
    lx = (x - pw * 0.5) / max(scale, 0.2)
    ly = (y - ph * 0.36) / max(scale, 0.2)
    th = math.radians(tilt_deg)
    rx = lx * math.cos(th) + ly * math.sin(th)
    ry = -lx * math.sin(th) + ly * math.cos(th)

    # Brass socket cap (ry in [-12 .. 2], half-width ~ 6.2)
    sock_d = np.maximum(np.abs(rx) - 6.0, np.maximum(-13.0 - ry, ry - 2.0))
    sock_a = smoothstep(1.1, -1.1, sock_d)
    # Teardrop glass envelope (ry in [1 .. 33])
    t_b = clamp01((ry - 1.0) / 31.0)
    # Teardrop radius profile: narrow neck -> round belly -> tiny bottom tip
    rad_b = (
        5.5 * (1.0 - smoothstep(0.0, 0.28, t_b))
        + 12.6 * np.sin(np.power(t_b, 0.78) * math.pi)
        + 1.6 * np.exp(-((t_b - 0.96) / 0.06) ** 2)
    )
    bulb_a = smoothstep(1.2, -1.2, np.abs(rx) - rad_b) * smoothstep(0.0, 2.5, ry) * smoothstep(34.0, 31.0, ry)

    patch = np.zeros((ph, pw, 4), dtype=np.float32)

    # Warm amber glass bulb body with glowing core
    nx = np.clip(rx / np.maximum(rad_b, 1.0), -1.0, 1.0)
    nz = np.sqrt(np.maximum(0.04, 1.0 - nx * nx))
    fres = (1.0 - nz) ** 2.0
    core_d = np.hypot(rx / 7.5, (ry - 18.0) / 10.5)
    core_glow = np.exp(-(core_d * core_d) * 1.45)

    glass_col = lerp(hex_rgb("#D87E1E"), hex_rgb("#FFDA72"), clamp01(0.35 + 0.65 * core_glow))
    glass_col = lerp(glass_col, hex_rgb("#FFF9DE"), np.exp(-(core_d * core_d) * 5.0) * 0.85)
    # Specular glass highlight on left
    spec = np.exp(-((nx + 0.52) / 0.16) ** 2) * smoothstep(0.18, 0.42, t_b) * smoothstep(0.85, 0.55, t_b)
    glass_col = clamp01(glass_col + spec[..., None] * 0.55 + fres[..., None] * hex_rgb("#FFE5A0") * 0.25)
    patch = over(patch, make_rgba(glass_col, bulb_a * clamp01(0.76 + 0.24 * fres + 0.24 * core_glow)))

    # Glowing Edison hairpin/spiral filament inside
    fil_l = np.exp(-((np.abs(rx + 2.3) / 0.95) ** 2)) * smoothstep(5.0, 8.0, ry) * smoothstep(24.0, 20.0, ry)
    fil_r = np.exp(-((np.abs(rx - 2.3) / 0.95) ** 2)) * smoothstep(5.0, 8.0, ry) * smoothstep(24.0, 20.0, ry)
    fil_arc = np.exp(-((np.hypot(rx, ry - 20.5) - 2.3) / 1.0) ** 2) * smoothstep(18.0, 20.5, ry)
    fil = clamp01(np.maximum(np.maximum(fil_l, fil_r), fil_arc)) * bulb_a
    patch = over(patch, make_rgba(hex_rgb("#FFFDF0"), fil * 0.96))

    # Threaded antique brass socket
    snx = np.clip(rx / 6.0, -1.0, 1.0)
    snz = np.sqrt(np.maximum(0.05, 1.0 - snx * snx))
    threads = 0.5 + 0.5 * np.sin(ry * 2.1)
    s_alb = BRASS_BASE * (0.78 + 0.28 * threads)[..., None]
    s_col = shade_blinn_phong(s_alb, snx, np.full_like(snx, -0.15), snz, metallic=0.88, spec_strength=0.9, shininess=64.0)
    patch = over(patch, make_rgba(s_col, sock_a))

    # Composite patch centered so socket top is at (cx, cy)
    x0 = int(round(cx - pw * 0.5))
    y0 = int(round(cy - ph * 0.36))
    dx0, dy0 = max(0, x0), max(0, y0)
    dx1, dy1 = min(w, x0 + pw), min(h, y0 + ph)
    if dx1 > dx0 and dy1 > dy0:
        sx0, sy0 = dx0 - x0, dy0 - y0
        sx1, sy1 = sx0 + (dx1 - dx0), sy0 + (dy1 - dy0)
        out[dy0:dy1, dx0:dx1] = over(out[dy0:dy1, dx0:dx1], patch[sy0:sy1, sx0:sx1])
    return out


# ===========================================================================
# SECTION 1: ANIMATED LIVING WINDOW EXTERIOR LAYERS
# ===========================================================================


def gen_bg_cafe_interior_frame() -> np.ndarray:
    """
    Create bg_cafe_interior_frame.png (1344x756 RGBA) directly from
    Assets/_Project/Art/Generated/bg_cafe_unified.png by cleanly cutting
    transparent alpha holes ONLY inside the 18 glass window panes (3 arched
    windows x 6 panes each), preserving 100% of the oak frames, mullions,
    dark ink borders, brass sconces, paneling, and oak counter, plus adding
    subtle frosted glass edge sheen along the mullion edges.
    """
    src = Image.open(BG_UNIFIED_PATH).convert("RGBA")
    arr = from_pil(src)
    h, w, _ = arr.shape
    x, y = make_grid(w, h)

    # Exact sub-pixel-measured geometry from bg_cafe_unified.png (1344x756):
    # Horizontal wooden transom bar: y in [192 .. 203]
    # Bottom wooden sill ink edge:   y = 413
    y_upper_bot = 191.5
    y_lower_top = 203.5
    y_lower_bot = 412.5

    # Each window: (arch_cx, arch_cy, arch_R, [(pane_x0, pane_x1), ...])
    # Measured directly against the inner dark-ink outlines of bg_cafe_unified.png
    windows = [
        (245.54, 379.29, 270.3, [(96.6, 160.4), (172.6, 316.4), (327.6, 392.4)]),
        (671.32, 382.38, 273.7, [(520.6, 587.4), (598.6, 743.4), (755.6, 821.4)]),
        (1096.88, 379.73, 270.9, [(949.6, 1014.4), (1026.6, 1170.4), (1182.6, 1246.4)]),
    ]

    glass_mask = np.zeros((h, w), dtype=np.float32)
    # Track signed distance inside each pane for delicate frosted edge sheen
    edge_sheen = np.zeros((h, w), dtype=np.float32)
    diag_gleam = np.zeros((h, w), dtype=np.float32)

    aa = 1.25  # crisp anti-aliased cutout transition

    for acx, acy, ar, panes in windows:
        # Signed distance inside circular arch: negative = inside arch
        d_arch = np.hypot(x - acx, y - acy) - ar

        for px0, px1 in panes:
            # Horizontal interior signed distance (positive inside pane)
            dx_in = np.minimum(x - px0, px1 - x)

            # --- Upper arched pane ---
            dy_up_bot = y_upper_bot - y
            dy_up_arch = -d_arch
            d_up = np.minimum(dx_in, np.minimum(dy_up_bot, dy_up_arch))
            m_up = smoothstep(-aa, aa, d_up)
            glass_mask = np.maximum(glass_mask, m_up)
            # Frost hugging inner wood frame edges (14px soft band)
            edge_u = m_up * np.exp(-np.maximum(0.0, d_up) / 11.0)
            edge_sheen = np.maximum(edge_sheen, edge_u)

            # --- Lower rectangular pane ---
            dy_lo = np.minimum(y - y_lower_top, y_lower_bot - y)
            d_lo = np.minimum(dx_in, dy_lo)
            m_lo = smoothstep(-aa, aa, d_lo)
            glass_mask = np.maximum(glass_mask, m_lo)
            edge_l = m_lo * np.exp(-np.maximum(0.0, d_lo) / 13.0)
            edge_sheen = np.maximum(edge_sheen, edge_l)

            # Delicate diagonal glass sheen band per pane
            pcx = 0.5 * (px0 + px1)
            diag_u = ((x - pcx) * 0.65 + (y - 295.0) * 0.45) / 68.0
            gleam = (
                np.exp(-((diag_u + 0.35) / 0.24) ** 2) * 0.55
                + np.exp(-((diag_u - 0.52) / 0.14) ** 2) * 0.30
            ) * np.maximum(m_up, m_lo)
            diag_gleam = np.maximum(diag_gleam, gleam)

    # Cut transparent holes cleanly where glass_mask is 1
    out = arr.copy()
    keep_a = clamp01(1.0 - glass_mask)
    out[..., 3] = keep_a

    # Subtle authentic frosted-glass edge sheen & warm-cool reflection inside panes
    frost_n = fbm_noise(h, w, seed=303, octaves=(24, 56, 120))
    frost_col = lerp(hex_rgb("#D8E6F2"), hex_rgb("#FFF1D6"), 0.38)
    # Keep pane centers ~97% crystal-clear transparent (0.03), soft frost near mullions (~0.20)
    pane_sheen_a = glass_mask * (
        0.025
        + edge_sheen * (0.15 + 0.12 * frost_n)
        + diag_gleam * 0.065
    )
    sheen_layer = make_rgba(frost_col, pane_sheen_a)
    # Place glass sheen underneath the crisp wooden frame pixels
    out = over(sheen_layer, out)
    return out


def gen_ext_platform_layer() -> np.ndarray:
    """
    1920x640 RGBA: Cozy distant railway station platform arches, wet stone platform
    edge with warm amber puddle reflections, vintage iron railway streetlamps with
    glowing amber halos, wooden station bench, and foreground railway tracks —
    with TRANSPARENT upper sky so dynamic sky/sun/moon/clouds shine cleanly behind!
    """
    w, h = 1920, 640
    x, y = make_grid(w, h)
    c = np.zeros((h, w, 4), dtype=np.float32)

    # Horizon / platform ground line sits around y = 372
    y_hor = 372.0

    # --- 1. Distant town/station roofline silhouette & atmospheric haze (very soft low profile) ---
    ridge_y = (
        y_hor
        - 42.0
        - 18.0 * np.sin(x * 0.0042 + 0.6)
        - 12.0 * np.sin(x * 0.011 + 2.1)
        - 22.0 * np.exp(-((x - 240.0) / 140.0) ** 2)
        - 28.0 * np.exp(-((x - 1680.0) / 160.0) ** 2)
    )
    dist_a = smoothstep(-2.0, 2.0, y - ridge_y) * smoothstep(y_hor + 30.0, y_hor - 2.0, y)
    dist_col = lerp(hex_rgb("#1E2838"), hex_rgb("#2C3546"), clamp01((y - ridge_y) / 60.0))
    c = over(c, make_rgba(dist_col, dist_a * 0.88))

    # --- 2. Vintage brick & wrought-iron covered railway station arches on left & far right ---
    # Left station building & arched colonnade (x: 40 .. 680, y: 170 .. 392)
    def draw_station_canopy(x0: float, x1: float, y_roof: float, y_base: float, n_arches: int, flip: bool = False):
        nonlocal c
        # Slight perspective taper toward center of station
        u = clamp01((x - x0) / max(x1 - x0, 1.0))
        if flip:
            u = 1.0 - u
        y_r = y_roof + u * 34.0
        y_eave = y_r + 22.0 - u * 4.0

        # Sloped zinc/slate roof
        roof_m = smoothstep(-1.5, 1.5, x - x0) * smoothstep(-1.5, 1.5, x1 - x)
        roof_m *= smoothstep(-1.5, 1.5, y - y_r) * smoothstep(-1.5, 1.5, y_eave - y)
        rib = 0.5 + 0.5 * np.sin(x * 0.32)
        roof_col = lerp(hex_rgb("#242B38"), hex_rgb("#424C5C"), 0.35 + 0.45 * rib)
        c = over(c, make_rgba(roof_col, roof_m))

        # Back recessed station brick wall with warm arched windows
        wall_m = smoothstep(-1.5, 1.5, x - (x0 + 18)) * smoothstep(-1.5, 1.5, (x1 - 18) - x)
        wall_m *= smoothstep(-1.5, 1.5, y - (y_eave - 2)) * smoothstep(-1.5, 1.5, y_base - y)
        brick_n = fbm_noise(h, w, seed=401 if not flip else 402, octaves=(20, 60, 140))
        wall_col = lerp(hex_rgb("#2C2422"), hex_rgb("#4B3930"), brick_n * 0.75 + 0.15)
        c = over(c, make_rgba(wall_col, wall_m * 0.94))

        # Arched warm station windows + iron columns
        def eave_at(px_val: float) -> float:
            uv = max(0.0, min(1.0, (px_val - x0) / max(x1 - x0, 1.0)))
            if flip:
                uv = 1.0 - uv
            return (y_roof + uv * 34.0) + 22.0 - uv * 4.0

        span = (x1 - x0 - 40.0) / n_arches
        for i in range(n_arches):
            cx_a = x0 + 20.0 + (i + 0.5) * span
            rw = span * 0.32
            top_a = eave_at(cx_a) + 22.0
            bot_a = y_base - 14.0
            # Arched glowing warm window
            d_arch = np.hypot((x - cx_a) / max(rw, 1.0), (y - (top_a + rw * 0.85)) / max(rw * 0.85, 1.0))
            in_arch = smoothstep(1.04, 0.96, d_arch) * smoothstep(top_a + rw * 0.85 + 2, top_a + rw * 0.85 - 2, y)
            in_rect = smoothstep(rw + 1.2, rw - 1.2, np.abs(x - cx_a)) * smoothstep(top_a + rw * 0.85 - 2, top_a + rw * 0.85 + 2, y) * smoothstep(bot_a + 1.2, bot_a - 1.2, y)
            win_m = np.maximum(in_arch, in_rect)
            # Subtle warm window panes with dark cross muntins
            muntin = np.maximum(
                smoothstep(2.4, 1.2, np.abs(x - cx_a)),
                smoothstep(2.4, 1.2, np.abs(y - (top_a + bot_a) * 0.52)),
            )
            w_grad = clamp01(1.0 - np.abs(x - cx_a) / max(rw, 1.0) * 0.35 - clamp01((y - top_a) / max(bot_a - top_a, 1.0)) * 0.25)
            w_col = lerp(hex_rgb("#C97C32"), hex_rgb("#FFE096"), w_grad)
            w_col = lerp(w_col, hex_rgb("#261B16"), muntin * 0.85)
            c = over(c, make_rgba(w_col, win_m * 0.92))
            c = add_glow(c, cx_a, 0.5 * (top_a + bot_a), rw * 2.1, (bot_a - top_a) * 0.95, hex_rgb("#FFAE48"), strength=0.16, power=2.2)

        # Iron support pillars + ornamental spandrel arches in front
        for i in range(n_arches + 1):
            px_col = x0 + 20.0 + i * span
            py_top = eave_at(px_col)
            pil_m = draw_capsule_mask(w, h, (px_col, py_top), (px_col, y_base + 4), 5.5, 7.5)
            pil_col = shade_mask_3d(pil_m, hex_rgb("#2E343D"), bevel_blur=2.5, metallic=0.72, spec_strength=0.65, shininess=48.0)
            c = over(c, pil_col)

        # Decorative scalloped canopy valence along eave
        val_y = y_eave + 3.0 + 4.0 * np.abs(np.sin(x * 0.24))
        val_m = smoothstep(-1.2, 1.2, x - x0) * smoothstep(-1.2, 1.2, x1 - x)
        val_m *= smoothstep(-1.2, 1.2, y - (y_eave - 5)) * smoothstep(-1.2, 1.2, val_y - y)
        c = over(c, make_rgba(hex_rgb("#1E242E"), val_m))

    draw_station_canopy(24.0, 620.0, 168.0, 396.0, n_arches=4, flip=False)
    draw_station_canopy(1380.0, 1900.0, 196.0, 396.0, n_arches=3, flip=True)

    # Overhead railway catenary gantry wires & steel lattice truss across middle sky (crisp & light so sky shines!)
    for gx in [840.0, 1280.0]:
        mast = draw_capsule_mask(w, h, (gx, 165.0), (gx, 394.0), 4.2, 6.0)
        c = over(c, make_rgba(hex_rgb("#242B36"), mast * 0.82))
    # Horizontal steel truss bar + catenary sag cable
    truss = draw_capsule_mask(w, h, (610.0, 212.0), (1400.0, 212.0), 2.2, 2.2)
    c = over(c, make_rgba(hex_rgb("#242B36"), truss * 0.65))
    cat_y = 224.0 + 14.0 * np.sin(clamp01((x - 600.0) / 800.0) * math.pi)
    wire_m = smoothstep(1.5, 0.4, np.abs(y - cat_y)) * smoothstep(590, 620, x) * smoothstep(1420, 1390, x)
    c = over(c, make_rgba(hex_rgb("#1D232C"), wire_m * 0.58))

    # --- 3. Wet Flagstone Platform Deck (y: 388 .. 492) ---
    y_plat_top = 388.0
    y_plat_edge = 486.0
    y_plat_drop = 512.0
    plat_m = smoothstep(-1.5, 1.5, y - y_plat_top) * smoothstep(-1.5, 1.5, y_plat_edge - y)
    t_p = clamp01((y - y_plat_top) / (y_plat_edge - y_plat_top))

    stone_n = fbm_noise(h, w, seed=410, octaves=(16, 48, 120))
    # Perspective flagstones
    row_phase = np.power(t_p + 0.08, 0.62) * 16.0
    row_line = np.exp(-((np.abs(np.sin(row_phase * math.pi))) / 0.065) ** 2)
    col_scale = 0.018 / (0.35 + 0.85 * t_p)
    col_line = np.exp(-((np.abs(np.sin((x - 960.0) * col_scale + np.floor(row_phase) * 0.7))) / 0.055) ** 2)
    grout = clamp01(np.maximum(row_line, col_line) * 0.55)

    # Wet stone sheen + subtle puddles
    puddle_n = fbm_noise(h, w, seed=411, octaves=(6, 14, 32))
    wetness = smoothstep(0.42, 0.68, puddle_n)
    stone_col = lerp(hex_rgb("#2E3542"), hex_rgb("#4A5362"), stone_n * 0.65 + t_p * 0.25)
    stone_col = lerp(stone_col, hex_rgb("#1D222B"), grout * 0.65)
    # Warm safety yellow/cream worn platform edge stripe
    edge_stripe = smoothstep(468.0, 472.0, y) * smoothstep(480.0, 476.0, y)
    stone_col = lerp(stone_col, hex_rgb("#B89858"), edge_stripe * (0.42 + 0.25 * stone_n))
    # Subtle glossy wetness darkening + specular sky sheen
    stone_col = lerp(stone_col, stone_col * 0.75 + hex_rgb("#283850") * 0.28, wetness * 0.55)
    c = over(c, make_rgba(stone_col, plat_m))

    # Platform vertical stone curb face (y: 486 .. 514)
    curb_m = smoothstep(-1.5, 1.5, y - y_plat_edge) * smoothstep(-1.5, 1.5, y_plat_drop - y)
    curb_col = lerp(hex_rgb("#353940"), hex_rgb("#1A1D24"), clamp01((y - y_plat_edge) / 26.0))
    c = over(c, make_rgba(curb_col, curb_m))

    # --- 4. Gravel Ballast Bed & Foreground Steel Railway Tracks (y: 512 .. 640) ---
    bed_m = smoothstep(-1.5, 1.5, y - (y_plat_drop - 2))
    gravel = fbm_noise(h, w, seed=420, octaves=(36, 96, 180))
    bed_col = lerp(hex_rgb("#191A20"), hex_rgb("#333136"), gravel * 0.85)
    c = over(c, make_rgba(bed_col, bed_m))

    # Wooden timber sleepers running beneath tracks
    sleeper_band = smoothstep(524.0, 530.0, y) * smoothstep(636.0, 626.0, y)
    sl_t = clamp01((y - 524.0) / 112.0)
    # Slight perspective fanning of sleepers
    sl_x = (x - 960.0) / (0.68 + 0.55 * sl_t)
    sl_m = smoothstep(0.32, 0.42, np.sin(sl_x * 0.095)) * sleeper_band
    sl_col = lerp(hex_rgb("#241914"), hex_rgb("#3D2A20"), gravel * 0.55 + sl_t * 0.25)
    c = over(c, make_rgba(sl_col, sl_m * 0.88))

    # Two parallel gleaming steel rails (upper rail y=546, lower rail y=602)
    for ry_rail, thick in [(544.0, 4.5), (602.0, 6.5)]:
        rm = smoothstep(thick + 1.5, thick - 1.2, np.abs(y - ry_rail))
        top_glint = smoothstep(thick * 0.65, 0.0, np.abs(y - (ry_rail - thick * 0.35)))
        rail_col = lerp(hex_rgb("#2E3440"), hex_rgb("#A6B4C6"), top_glint * 0.78)
        # Warm reflected lantern pools along steel rails!
        c = over(c, make_rgba(rail_col, rm))

    # --- 5. Cozy Wooden Platform Benches ---
    for bx in [365.0, 1525.0]:
        by = 436.0
        # Iron legs
        for lx in [bx - 42, bx + 42]:
            leg = draw_capsule_mask(w, h, (lx, by - 26), (lx, by + 18), 3.0, 3.2)
            c = over(c, make_rgba(hex_rgb("#1C2028"), leg))
        # Wooden seat & backrest slats
        for sy_off in [-22, -13, -3, 6]:
            slat = draw_rounded_rect_mask(w, h, bx - 50, by + sy_off - 3.5, bx + 50, by + sy_off + 3.5, 2.0)
            c = over(c, make_rgba(hex_rgb("#5A341E"), slat))

    # --- 6. Vintage Iron Station Streetlamps with Warm Glowing Amber Lanterns & Wet Reflections ---
    lamp_positions = [
        (215.0, 232.0, 444.0, 0.92),
        (650.0, 210.0, 446.0, 1.00),
        (1065.0, 212.0, 446.0, 1.00),
        (1455.0, 224.0, 444.0, 0.95),
        (1785.0, 236.0, 444.0, 0.88),
    ]
    for lx, ltop, lbot, lsc in lamp_positions:
        # Wet amber puddle reflection on stone platform directly below each lamp!
        ref_y = lbot + 26.0
        ref_d = np.hypot((x - lx) / (58.0 * lsc), (y - ref_y) / (26.0 * lsc))
        ref_a = np.exp(-(ref_d * ref_d) * 1.6) * plat_m * (0.28 + 0.36 * wetness)
        c = over_additive_glow(c, ref_a, hex_rgb("#FFB048"), strength=0.72)

        # Warm amber reflection glint on the steel rails below too!
        for ry_rail in [544.0, 602.0]:
            rg = np.exp(-((x - lx) / (95.0 * lsc)) ** 2) * np.exp(-((y - ry_rail) / 4.5) ** 2)
            c = over_additive_glow(c, rg, hex_rgb("#FFBF5A"), strength=0.52)

        # Fluted cast-iron post & ornate pedestal base
        base_m = draw_capsule_mask(w, h, (lx, lbot - 36 * lsc), (lx, lbot + 2), 8.0 * lsc, 13.0 * lsc)
        post_m = draw_capsule_mask(w, h, (lx, ltop + 28 * lsc), (lx, lbot - 30 * lsc), 4.2 * lsc, 6.2 * lsc)
        c = over(c, shade_mask_3d(np.maximum(base_m, post_m), hex_rgb("#262D38"), bevel_blur=2.5, metallic=0.75, spec_strength=0.65, shininess=52.0))

        # Lantern hexagonal glass housing
        gl_y = ltop + 12 * lsc
        glass_m = draw_poly_mask(w, h, [
            (lx - 13 * lsc, gl_y - 16 * lsc),
            (lx + 13 * lsc, gl_y - 16 * lsc),
            (lx + 9 * lsc, gl_y + 14 * lsc),
            (lx - 9 * lsc, gl_y + 14 * lsc),
        ], aa_blur=0.8)
        # Warm glowing radial halo around lantern
        c = add_glow(c, lx, gl_y, 138 * lsc, 118 * lsc, hex_rgb("#FF9F32"), strength=0.30, power=2.4)
        c = add_glow(c, lx, gl_y, 56 * lsc, 52 * lsc, hex_rgb("#FFD97A"), strength=0.58, power=1.9)
        # Bright glowing lantern glass panes
        g_core = np.exp(-((x - lx) / (9 * lsc)) ** 2 - ((y - gl_y) / (11 * lsc)) ** 2)
        g_col = lerp(hex_rgb("#FFAA3B"), hex_rgb("#FFF8DC"), g_core)
        c = over(c, make_rgba(g_col, glass_m * 0.96))

        # Iron lantern roof cap + finial
        cap_m = draw_poly_mask(w, h, [
            (lx, gl_y - 31 * lsc),
            (lx + 18 * lsc, gl_y - 15 * lsc),
            (lx - 18 * lsc, gl_y - 15 * lsc),
        ], aa_blur=0.8)
        # Thin iron cage mullions over lantern
        rib_m = draw_capsule_mask(w, h, (lx, gl_y - 16 * lsc), (lx, gl_y + 14 * lsc), 1.3 * lsc)
        c = over(c, make_rgba(hex_rgb("#1C212A"), np.maximum(cap_m, rib_m)))

    return c


def gen_ext_train_express() -> np.ndarray:
    """
    1800x280 RGBA: Vintage European/Russian night express locomotive + 3 passenger
    carriages with warm glowing amber windows, steel roofs, brass trim, undercarriage
    bogie wheels, inter-car bellows, and front glowing headlight lamp!
    (Facing RIGHT so it glides smoothly across the window; flip X in Unity if going left.)
    """
    w, h = 1800, 280
    x, y = make_grid(w, h)
    c = np.zeros((h, w, 4), dtype=np.float32)

    # Train sits vertically: roof top ~y=64, body y=84..214, undercarriage y=214..248, wheels bottom y=262
    # Layout left-to-right:
    #   Carriage 3: x = 18 .. 430
    #   Carriage 2: x = 446 .. 858
    #   Carriage 1: x = 874 .. 1286
    #   Locomotive: x = 1304 .. 1712 (headlight cone extends to 1796!)
    car_ranges = [(18.0, 430.0), (446.0, 858.0), (874.0, 1286.0)]
    loco_x0, loco_x1 = 1304.0, 1708.0

    # --- Helper: bogie wheels & undercarriage ---
    def draw_bogie(cx_b: float, y_axle: float = 240.0):
        nonlocal c
        # Dark bogie beam frame
        beam = draw_rounded_rect_mask(w, h, cx_b - 58, y_axle - 16, cx_b + 58, y_axle + 6, 4.0)
        c = over(c, make_rgba(hex_rgb("#181B22"), beam))
        for wx in [cx_b - 36, cx_b + 36]:
            d = np.hypot(x - wx, y - y_axle)
            w_m = smoothstep(21.0, 19.2, d)
            rim = np.exp(-((d - 16.5) / 2.2) ** 2)
            hub = smoothstep(7.0, 5.5, d)
            w_col = lerp(hex_rgb("#222630"), hex_rgb("#687484"), rim * 0.72 + hub * 0.45)
            c = over(c, make_rgba(w_col, w_m))

    # --- 1. Inter-car dark accordion bellows ---
    for bx0, bx1 in [(428.0, 448.0), (856.0, 876.0), (1284.0, 1306.0)]:
        bm = draw_rounded_rect_mask(w, h, bx0, 88.0, bx1, 214.0, 3.0)
        pleat = 0.5 + 0.5 * np.sin(x * 1.45)
        bcol = lerp(hex_rgb("#151820"), hex_rgb("#2C323E"), pleat * 0.55)
        c = over(c, make_rgba(bcol, bm))

    # --- 2. Three Vintage Express Passenger Carriages ---
    body_n = fbm_noise(h, w, seed=501, octaves=(18, 56, 120))
    for ci, (cx0, cx1) in enumerate(car_ranges):
        # Undercarriage dark skirt & battery boxes
        under = draw_rounded_rect_mask(w, h, cx0 + 14, 210.0, cx1 - 14, 232.0, 3.0)
        c = over(c, make_rgba(hex_rgb("#161920"), under))
        draw_bogie(cx0 + 82.0)
        draw_bogie(cx1 - 82.0)

        # Curved riveted steel roof (y: 66 .. 90)
        roof_m = draw_rounded_rect_mask(w, h, cx0 + 4, 68.0, cx1 - 4, 96.0, 14.0)
        t_r = clamp01((y - 68.0) / 24.0)
        roof_col = lerp(hex_rgb("#6A7484"), hex_rgb("#272D38"), np.power(t_r, 0.85))
        roof_col = clamp01(roof_col + np.exp(-((t_r - 0.16) / 0.12) ** 2)[..., None] * 0.18)
        c = over(c, make_rgba(roof_col, roof_m))

        # Roof ventilator cowls
        for vx in np.linspace(cx0 + 48, cx1 - 48, 5):
            vm = draw_rounded_rect_mask(w, h, vx - 11, 59.0, vx + 11, 70.0, 4.0)
            c = over(c, make_rgba(hex_rgb("#39404E"), vm))

        # Main carriage body (classic deep emerald-forest/midnight rail blue-green with rich shading!)
        body_m = draw_rounded_rect_mask(w, h, cx0, 88.0, cx1, 216.0, 5.0)
        t_b = clamp01((y - 88.0) / 128.0)
        # Vintage Orient/Night-Express deep emerald-burgundy livery
        car_top = hex_rgb("#263E3A")
        car_mid = hex_rgb("#1B2D2B")
        car_bot = hex_rgb("#111B1C")
        car_col = lerp(car_top, car_mid, smoothstep(0.0, 0.55, t_b))
        car_col = lerp(car_col, car_bot, smoothstep(0.55, 1.0, t_b))
        # Subtle vertical panel seams & brushed patina
        car_col = clamp01(car_col * (0.92 + 0.14 * body_n)[..., None])
        # Horizontal vintage brass trim stripes (under windows & near roofline)
        stripe1 = np.exp(-((y - 96.0) / 2.2) ** 2)
        stripe2 = np.exp(-((y - 178.0) / 2.6) ** 2)
        stripe3 = np.exp(-((y - 208.0) / 2.0) ** 2)
        brass_s = clamp01(stripe1 * 0.85 + stripe2 * 0.95 + stripe3 * 0.65)
        car_col = lerp(car_col, BRASS_BRIGHT * 0.92, brass_s)
        c = over(c, make_rgba(car_col, body_m))

        # End entry doors (slightly recessed)
        for dx_door in [cx0 + 16.0, cx1 - 16.0]:
            dm = draw_rounded_rect_mask(w, h, dx_door - 11, 102.0, dx_door + 11, 210.0, 3.0)
            c = over(c, make_rgba(hex_rgb("#162322"), dm * 0.72))
            dw = draw_rounded_rect_mask(w, h, dx_door - 6, 112.0, dx_door + 6, 152.0, 2.5)
            c = over(c, make_rgba(hex_rgb("#E8A44C"), dw * 0.88))

        # 7 Cozy Warm Glowing Passenger Windows per Carriage!
        n_win = 7
        wx_starts = np.linspace(cx0 + 46.0, cx1 - 82.0, n_win)
        for wi, wx0 in enumerate(wx_starts):
            wx1 = wx0 + 38.0
            wy0, wy1 = 110.0, 164.0
            # Brass window frame bezel
            bez = draw_rounded_rect_mask(w, h, wx0 - 3, wy0 - 3, wx1 + 3, wy1 + 3, 5.0)
            c = over(c, make_rgba(BRASS_DARK * 1.15, bez))
            # Glowing warm amber window glass
            wm = draw_rounded_rect_mask(w, h, wx0, wy0, wx1, wy1, 3.5)
            wcx, wcy = 0.5 * (wx0 + wx1), 0.5 * (wy0 + wy1)
            # Warm lamp glow gradient inside each compartment
            glow_v = clamp01(1.0 - np.hypot((x - wcx) / 24.0, (y - (wy0 + 18.0)) / 36.0) * 0.55)
            # Some compartments slightly warmer/dimmer for lived-in charm!
            warm_var = 0.82 + 0.18 * math.sin(ci * 2.7 + wi * 1.9)
            w_col = lerp(hex_rgb("#C46C22"), hex_rgb("#FFE7A0"), glow_v) * warm_var
            # Tiny draped curtains on left/right corners of each train window!
            curt_l = smoothstep(wx0 + 9.5, wx0 + 4.0, x) * smoothstep(wy1 - 10, wy0 + 6, y)
            curt_r = smoothstep(wx1 - 9.5, wx1 - 4.0, x) * smoothstep(wy1 - 10, wy0 + 6, y)
            curt = clamp01(np.maximum(curt_l, curt_r))
            w_col = lerp(w_col, hex_rgb("#682226"), curt * 0.65)
            # Subtle passenger silhouette in a few windows
            if (ci + wi) % 3 == 1:
                sil_h = draw_ellipse_mask(w, h, wcx + 3, wy1 - 24, 6.0, 7.5)
                sil_s = draw_ellipse_mask(w, h, wcx + 3, wy1 - 6, 13.0, 14.0)
                w_col = lerp(w_col, hex_rgb("#3D2014"), np.maximum(sil_h, sil_s) * 0.52)
            # Upper transom divider bar across window
            trans = smoothstep(2.0, 0.8, np.abs(y - (wy0 + 14.0)))
            w_col = lerp(w_col, hex_rgb("#3C281A"), trans * 0.65)
            c = over(c, make_rgba(clamp01(w_col), wm))
            # Soft warm spill glow outside each window
            c = add_glow(c, wcx, wcy, 34.0, 34.0, hex_rgb("#FFA93C"), strength=0.14 * warm_var, power=2.2)

    # --- 3. Vintage Night Express Locomotive (x: 1304 .. 1708) ---
    # Heavy locomotive undercarriage & 3-axle twin bogies
    l_under = draw_rounded_rect_mask(w, h, loco_x0 + 12, 208.0, loco_x1 - 10, 236.0, 4.0)
    c = over(c, make_rgba(hex_rgb("#14171E"), l_under))
    draw_bogie(loco_x0 + 94.0)
    draw_bogie(loco_x1 - 104.0)

    # Classic European/Russian articulated roof pantograph on locomotive roof
    p_x = loco_x0 + 128.0
    for seg in [
        ((p_x - 24, 68), (p_x - 52, 42)),
        ((p_x - 52, 42), (p_x - 8, 18)),
        ((p_x + 24, 68), (p_x - 4, 42)),
        ((p_x - 4, 42), (p_x - 8, 18)),
        ((p_x - 36, 18), (p_x + 22, 18)),
    ]:
        pm = draw_capsule_mask(w, h, seg[0], seg[1], 2.2)
        c = over(c, make_rgba(hex_rgb("#4C5462"), pm))

    # Locomotive curved aerodynamic roof
    l_roof = draw_poly_mask(w, h, [
        (loco_x0 + 4, 92), (loco_x0 + 12, 66), (loco_x1 - 52, 66),
        (loco_x1 - 18, 92), (loco_x0 + 4, 96),
    ], aa_blur=1.2)
    t_lr = clamp01((y - 66.0) / 28.0)
    lr_col = lerp(hex_rgb("#737E90"), hex_rgb("#262D38"), np.power(t_lr, 0.85))
    c = over(c, make_rgba(lr_col, l_roof))

    # Locomotive streamlined steel body with sloping vintage nose
    l_body = draw_poly_mask(w, h, [
        (loco_x0, 88), (loco_x1 - 36, 88),
        (loco_x1 - 6, 134), (loco_x1 + 2, 198),
        (loco_x1 - 4, 218), (loco_x0, 218),
    ], aa_blur=1.2)
    t_lb = clamp01((y - 88.0) / 130.0)
    # Deep crimson-burgundy & charcoal-emerald heritage locomotive livery!
    lb_col = lerp(hex_rgb("#3C1E22"), hex_rgb("#231216"), smoothstep(0.0, 0.65, t_lb))
    lb_col = lerp(lb_col, hex_rgb("#140B0E"), smoothstep(0.65, 1.0, t_lb))
    # Iconic brass speed-stripes sweeping down onto the nose!
    s_top = np.exp(-((y - 168.0) / 3.0) ** 2)
    s_bot = np.exp(-((y - 180.0) / 2.2) ** 2)
    lb_col = lerp(lb_col, BRASS_BRIGHT, clamp01(s_top * 0.92 + s_bot * 0.82))
    # Side cooling louver grilles along engine bay
    louvers = smoothstep(loco_x0 + 36, loco_x0 + 40, x) * smoothstep(loco_x0 + 236, loco_x0 + 232, x)
    louvers *= smoothstep(110, 114, y) * smoothstep(156, 152, y)
    l_slats = 0.5 + 0.5 * np.sin(x * 0.85)
    lb_col = lerp(lb_col, hex_rgb("#120A0C"), louvers * (0.45 + 0.35 * l_slats))
    c = over(c, make_rgba(lb_col, l_body))

    # Locomotive driver cab glowing warm windshield & side cab window
    cab_s = draw_rounded_rect_mask(w, h, loco_x1 - 110, 102, loco_x1 - 58, 150, 4.0)
    cab_f = draw_poly_mask(w, h, [
        (loco_x1 - 48, 102), (loco_x1 - 22, 102),
        (loco_x1 - 10, 144), (loco_x1 - 48, 144),
    ], aa_blur=1.0)
    cab_m = np.maximum(cab_s, cab_f)
    cab_col = lerp(hex_rgb("#D88228"), hex_rgb("#FFE89C"), clamp01(1.0 - (y - 102.0) / 56.0))
    c = over(c, make_rgba(cab_col, cab_m))
    c = add_glow(c, loco_x1 - 55, 126, 48, 40, hex_rgb("#FFB44C"), strength=0.22, power=2.2)

    # Heavy iron cowcatcher / buffer beam on locomotive nose
    buf_m = draw_poly_mask(w, h, [
        (loco_x1 - 6, 200), (loco_x1 + 14, 208), (loco_x1 + 16, 236), (loco_x1 - 18, 236),
    ], aa_blur=1.0)
    c = over(c, make_rgba(hex_rgb("#262A34"), buf_m))

    # Bright Vintage Brass Headlight + Volumetric Golden Light Beam!
    hl_x, hl_y = loco_x1 + 1.0, 174.0
    # Volumetric cone extending rightward (x: hl_x .. 1796)
    dx_b = x - hl_x
    dy_b = y - hl_y
    in_cone = smoothstep(-2.0, 8.0, dx_b) * smoothstep(94.0, 0.0, dx_b)
    cone_half = 10.0 + np.maximum(0.0, dx_b) * 0.56
    cone_prof = np.exp(-((dy_b / cone_half) ** 2) * 1.4) * in_cone
    c = over_additive_glow(c, cone_prof, hex_rgb("#FFE8A6"), strength=0.42)
    c = add_glow(c, hl_x + 4, hl_y, 52, 46, hex_rgb("#FFD978"), strength=0.68, power=2.0)
    # Brass lamp housing & blinding warm lens
    hl_bez = draw_ellipse_mask(w, h, hl_x, hl_y, 9.5, 12.5)
    hl_lens = draw_ellipse_mask(w, h, hl_x + 2, hl_y, 6.5, 9.5)
    c = over(c, make_rgba(BRASS_BASE, hl_bez))
    c = over(c, make_rgba(hex_rgb("#FFFDF0"), hl_lens))

    return c


def gen_ext_cloud() -> np.ndarray:
    """512x220 RGBA: Soft painterly drifting cloud bank with warm-lit top & cool twilight underside."""
    w, h = 512, 220
    x, y = make_grid(w, h)
    # Multi-lobed organic cloud silhouette (no touching edges!)
    lobes = [
        (145, 134, 88, 44),
        (215, 102, 92, 58),
        (292, 92, 98, 62),
        (366, 124, 86, 46),
        (256, 136, 152, 44),
        (178, 128, 72, 46),
        (332, 132, 74, 42),
    ]
    field = np.zeros((h, w), dtype=np.float32)
    for cx, cy, rx, ry in lobes:
        d = np.hypot((x - cx) / rx, (y - cy) / ry)
        field = np.maximum(field, smoothstep(1.15, 0.25, d))

    n = fbm_noise(h, w, seed=601, octaves=(6, 14, 32, 64))
    # Soft billowing painterly puff breakup
    puff = clamp01(field * (0.72 + 0.56 * n) - 0.14)
    # Flatten bottom gently like a real cumulus/stratus cloud deck
    bot_flat = smoothstep(184.0, 146.0, y)
    edge_pad = (
        smoothstep(10.0, 56.0, x)
        * smoothstep(w - 10.0, w - 56.0, x)
        * smoothstep(10.0, 42.0, y)
    )
    alpha = blur_array(clamp01(puff * bot_flat * edge_pad * 1.35), 4.5)

    # Painterly cloud lighting: warm pearly cream top, soft slate-lavender underside
    t_y = clamp01((y - 42.0) / 130.0)
    top_lit = clamp01(1.0 - t_y * 1.15 + (n - 0.5) * 0.45)
    c_shadow = hex_rgb("#9AA6BD")
    c_mid = hex_rgb("#D8DFEC")
    c_lit = hex_rgb("#FFF7EB")
    col = lerp(c_shadow, c_mid, smoothstep(0.10, 0.58, top_lit))
    col = lerp(col, c_lit, smoothstep(0.55, 0.96, top_lit))
    return make_rgba(col, alpha * 0.90)


def _render_pedestrian(variant: int) -> np.ndarray:
    """
    160x280 RGBA: Atmospheric painterly dark-coat walking railway passenger in crisp
    mid-stride silhouette with warm golden station-lamp rim light & cloth texture.
    variant:
      1 = Gentleman in overcoat & fedora carrying vintage brown leather suitcase
      2 = Traveler in long navy coat with warm flowing burgundy-ochre scarf & bag
      3 = Woman in belted dark espresso trench coat & beret carrying satchel
      4 = Rainy-night passenger in belted mackintosh holding curved dome umbrella
    """
    w, h = 160, 280
    x, y = make_grid(w, h)
    c = np.zeros((h, w, 4), dtype=np.float32)

    # Render at 2x (320x560) for silky smooth edges, downsample to 160x280
    W, H = 320, 560
    X, Y = make_grid(W, H)

    def paint_part(mask: np.ndarray, base_col: np.ndarray, rim_col: np.ndarray, seed: int = 1, rim_str: float = 0.65) -> np.ndarray:
        n = fbm_noise(H, W, seed=seed, octaves=(12, 28, 60))
        alb = clamp01(base_col * (0.86 + 0.28 * n)[..., None])
        # Analytical 3D pillow shading + warm golden station-lamp rim highlight on upper/right edge!
        h1 = blur_array(mask, 5.0)
        h2 = blur_array(mask, 16.0)
        ht = (0.45 * h1 + 0.55 * h2) * mask
        gy, gx = np.gradient(ht * 24.0)
        nx, ny, nz = norm3(-gx, -gy, np.ones_like(gx))
        # Subtle cozy rim light from top-front (right-top streetlamp)
        rim_dir = np.array([0.62, -0.68, 0.38], dtype=np.float32)
        rim_dir /= np.linalg.norm(rim_dir)
        fres = clamp01(1.0 - nz) ** 1.9
        rim_dot = clamp01(nx * rim_dir[0] + ny * rim_dir[1] + nz * rim_dir[2])
        lit = shade_blinn_phong(alb, nx, ny, nz, ambient=0.22, wrap=0.35, spec_strength=0.18, shininess=20.0, fresnel_strength=0.12)
        lit = clamp01(lit + rim_col[None, None, :] * (fres * rim_dot * rim_str)[..., None])
        return make_rgba(lit, mask)

    out = np.zeros((H, W, 4), dtype=np.float32)
    warm_rim = hex_rgb("#FFBE68")

    # Subtle ground contact shadow beneath shoes
    out = add_contact_ellipse_shadow(out, 160, 532, 68, 12, opacity=0.34, blur=8.0)

    if variant == 1:
        # Gentleman in charcoal wool overcoat, fedora hat, walking right with leather suitcase
        coat_col = hex_rgb("#262A34")
        pant_col = hex_rgb("#1C1E26")
        # Back & front striding legs + shoes
        leg_b = draw_spline_ribbon_mask(W, H, [(146, 360, 18), (124, 444, 14), (104, 514, 11)])
        shoe_b = draw_ellipse_mask(W, H, 114, 520, 22, 10, 6)
        leg_f = draw_spline_ribbon_mask(W, H, [(168, 360, 19), (190, 442, 15), (212, 514, 11)])
        shoe_f = draw_ellipse_mask(W, H, 226, 520, 24, 10, -4)
        out = over(out, paint_part(np.maximum(leg_b, shoe_b), pant_col * 0.82, warm_rim, seed=701, rim_str=0.35))
        out = over(out, paint_part(np.maximum(leg_f, shoe_f), pant_col, warm_rim, seed=702, rim_str=0.55))

        # Tailored knee-length overcoat torso
        coat_m = draw_poly_mask(W, H, [
            (132, 176), (186, 178), (206, 250), (218, 396), (106, 404), (118, 252),
        ], aa_blur=3.0)
        # Collar upturned slightly
        collar = draw_ellipse_mask(W, H, 160, 174, 30, 15)
        out = over(out, paint_part(np.maximum(coat_m, collar), coat_col, warm_rim, seed=703, rim_str=0.82))

        # Head profile + vintage fedora hat
        head = draw_ellipse_mask(W, H, 166, 134, 24, 29, -4)
        out = over(out, paint_part(head, hex_rgb("#4B342A"), warm_rim, seed=704, rim_str=0.65))
        brim = draw_ellipse_mask(W, H, 168, 112, 46, 11, -6)
        crown = draw_rounded_rect_mask(W, H, 138, 80, 194, 114, 12)
        out = over(out, paint_part(np.maximum(brim, crown), hex_rgb("#1E2028"), warm_rim, seed=705, rim_str=0.92))

        # Swinging front arm holding vintage brown leather suitcase
        arm = draw_spline_ribbon_mask(W, H, [(156, 194, 16), (146, 266, 14), (168, 326, 11)])
        out = over(out, paint_part(arm, coat_col * 1.08, warm_rim, seed=706, rim_str=0.72))
        # Suitcase (rich cognac-brown leather + brass corner clasps)
        handle = draw_capsule_mask(W, H, (156, 326), (192, 326), 5.0)
        case_m = draw_rounded_rect_mask(W, H, 132, 336, 224, 412, 10.0)
        out = over(out, make_rgba(hex_rgb("#3C2012"), handle))
        out = over(out, paint_part(case_m, hex_rgb("#68371B"), warm_rim, seed=707, rim_str=0.78))
        # Brass clasps on suitcase
        for cx_c in [148, 208]:
            cl = draw_rounded_rect_mask(W, H, cx_c - 5, 336, cx_c + 5, 350, 2.0)
            out = over(out, make_rgba(BRASS_BASE, cl))

    elif variant == 2:
        # Traveler in long dark navy coat with flowing warm burgundy/ochre scarf & messenger bag
        coat_col = hex_rgb("#1E283B")
        leg_b = draw_spline_ribbon_mask(W, H, [(148, 378, 17), (126, 452, 13), (108, 516, 10)])
        shoe_b = draw_ellipse_mask(W, H, 118, 522, 22, 10, 5)
        leg_f = draw_spline_ribbon_mask(W, H, [(172, 378, 17), (196, 450, 14), (218, 516, 10)])
        shoe_f = draw_ellipse_mask(W, H, 232, 522, 23, 10, -4)
        out = over(out, paint_part(np.maximum(leg_b, shoe_b), hex_rgb("#161A24"), warm_rim, seed=711, rim_str=0.35))
        out = over(out, paint_part(np.maximum(leg_f, shoe_f), hex_rgb("#1D2230"), warm_rim, seed=712, rim_str=0.55))

        # Long billowing coat
        coat_m = draw_poly_mask(W, H, [
            (136, 172), (186, 174), (206, 260), (222, 424), (100, 434), (118, 264),
        ], aa_blur=3.0)
        out = over(out, paint_part(coat_m, coat_col, warm_rim, seed=713, rim_str=0.80))

        # Head + cozy knit beanie
        head = draw_ellipse_mask(W, H, 168, 134, 24, 28, 4)
        out = over(out, paint_part(head, hex_rgb("#52392E"), warm_rim, seed=714, rim_str=0.65))
        beanie = draw_ellipse_mask(W, H, 162, 110, 29, 24, -10)
        out = over(out, paint_part(beanie, hex_rgb("#3A2422"), warm_rim, seed=715, rim_str=0.82))

        # Messenger bag hanging at hip
        strap = draw_capsule_mask(W, H, (176, 184), (132, 316), 5.0)
        bag_m = draw_rounded_rect_mask(W, H, 92, 304, 158, 368, 10.0)
        out = over(out, make_rgba(hex_rgb("#4A2B18"), strap))
        out = over(out, paint_part(bag_m, hex_rgb("#5C351C"), warm_rim, seed=716, rim_str=0.62))

        # Flowing warm burgundy & gold-striped scarf trailing behind in the station breeze!
        scarf_neck = draw_ellipse_mask(W, H, 164, 170, 34, 18, -4)
        scarf_tail = draw_spline_ribbon_mask(W, H, [(146, 174, 16), (112, 198, 15), (76, 220, 14), (48, 240, 12)])
        scarf_m = np.maximum(scarf_neck, scarf_tail)
        out = over(out, paint_part(scarf_m, hex_rgb("#8B232C"), warm_rim, seed=717, rim_str=0.88))

        # Arm tucked gently near coat pocket
        arm = draw_spline_ribbon_mask(W, H, [(154, 196, 15), (150, 258, 14), (176, 306, 11)])
        out = over(out, paint_part(arm, coat_col * 1.12, warm_rim, seed=718, rim_str=0.72))

    elif variant == 3:
        # Woman in belted dark espresso/plum trench coat & Parisian beret with handbag
        coat_col = hex_rgb("#352028")
        leg_b = draw_spline_ribbon_mask(W, H, [(148, 392, 14), (128, 458, 11), (114, 518, 8)])
        shoe_b = draw_ellipse_mask(W, H, 124, 524, 19, 8, 6)
        leg_f = draw_spline_ribbon_mask(W, H, [(168, 392, 14), (188, 458, 11), (204, 518, 8)])
        shoe_f = draw_ellipse_mask(W, H, 216, 524, 20, 8, -4)
        out = over(out, paint_part(np.maximum(leg_b, shoe_b), hex_rgb("#1C1418"), warm_rim, seed=721, rim_str=0.38))
        out = over(out, paint_part(np.maximum(leg_f, shoe_f), hex_rgb("#261B20"), warm_rim, seed=722, rim_str=0.58))

        # Flared belted trench silhouette (cinched waist, flowing skirt hem)
        coat_m = draw_poly_mask(W, H, [
            (140, 174), (182, 176), (188, 266), (226, 424), (96, 430), (132, 266),
        ], aa_blur=3.0)
        out = over(out, paint_part(coat_m, coat_col, warm_rim, seed=723, rim_str=0.85))
        # Waist belt + warm brass buckle
        belt = draw_capsule_mask(W, H, (132, 268), (190, 268), 6.5)
        out = over(out, make_rgba(hex_rgb("#1F1116"), belt))
        buck = draw_rounded_rect_mask(W, H, 166, 262, 178, 274, 2.0)
        out = over(out, make_rgba(BRASS_BASE, buck))

        # Hair bob + head + tilted beret
        hair = draw_ellipse_mask(W, H, 152, 144, 28, 30, 8)
        out = over(out, paint_part(hair, hex_rgb("#241510"), warm_rim, seed=724, rim_str=0.55))
        head = draw_ellipse_mask(W, H, 166, 134, 21, 26, 2)
        out = over(out, paint_part(head, hex_rgb("#5A3E32"), warm_rim, seed=725, rim_str=0.68))
        beret = draw_ellipse_mask(W, H, 156, 108, 36, 16, -16)
        out = over(out, paint_part(beret, hex_rgb("#6E1E2B"), warm_rim, seed=726, rim_str=0.92))

        # Arm carrying leather tote/satchel
        arm = draw_spline_ribbon_mask(W, H, [(158, 194, 13), (170, 256, 12), (194, 308, 10)])
        out = over(out, paint_part(arm, coat_col * 1.12, warm_rim, seed=727, rim_str=0.72))
        tote_h = draw_ellipse_mask(W, H, 202, 320, 14, 18) * (1.0 - draw_ellipse_mask(W, H, 202, 322, 8, 12))
        tote_b = draw_poly_mask(W, H, [(178, 330), (226, 330), (232, 386), (172, 386)], aa_blur=1.5)
        out = over(out, make_rgba(hex_rgb("#3C2014"), tote_h))
        out = over(out, paint_part(tote_b, hex_rgb("#703A1E"), warm_rim, seed=728, rim_str=0.78))

    else:
        # Variant 4: Rainy-night passenger in belted mackintosh holding curved dome umbrella!
        coat_col = hex_rgb("#222B34")
        leg_b = draw_spline_ribbon_mask(W, H, [(148, 384, 16), (126, 456, 13), (110, 518, 10)])
        shoe_b = draw_ellipse_mask(W, H, 120, 524, 22, 9, 5)
        leg_f = draw_spline_ribbon_mask(W, H, [(172, 384, 17), (194, 454, 14), (214, 518, 10)])
        shoe_f = draw_ellipse_mask(W, H, 226, 524, 23, 9, -4)
        out = over(out, paint_part(np.maximum(leg_b, shoe_b), hex_rgb("#161C22"), warm_rim, seed=731, rim_str=0.35))
        out = over(out, paint_part(np.maximum(leg_f, shoe_f), hex_rgb("#1E262E"), warm_rim, seed=732, rim_str=0.58))

        # Rain mackintosh coat with high collar
        coat_m = draw_poly_mask(W, H, [
            (134, 182), (186, 182), (206, 266), (222, 422), (104, 428), (118, 266),
        ], aa_blur=3.0)
        out = over(out, paint_part(coat_m, coat_col, warm_rim, seed=733, rim_str=0.82))

        # Head tilted slightly forward against rain
        head = draw_ellipse_mask(W, H, 168, 148, 23, 27, 8)
        out = over(out, paint_part(head, hex_rgb("#483329"), warm_rim, seed=734, rim_str=0.62))

        # Umbrella wooden shaft & raised arm holding handle
        shaft = draw_capsule_mask(W, H, (194, 64), (192, 264), 3.2)
        out = over(out, make_rgba(hex_rgb("#4E301B"), shaft))
        arm = draw_spline_ribbon_mask(W, H, [(164, 200, 15), (178, 244, 13), (192, 258, 11)])
        out = over(out, paint_part(arm, coat_col * 1.12, warm_rim, seed=735, rim_str=0.72))

        # Rich curved rain-glistening dome umbrella overhead!
        ucx, ucy = 180.0, 116.0
        # Tilt umbrella slightly forward into rain
        th = math.radians(-10.0)
        dxu = X - ucx
        dyu = Y - ucy
        ux = dxu * math.cos(th) + dyu * math.sin(th)
        uy = -dxu * math.sin(th) + dyu * math.cos(th)
        d_dome = np.hypot(ux / 128.0, uy / 72.0)
        # Scalloped umbrella edge
        scallop = 10.0 * np.abs(np.sin((ux / 128.0) * math.pi * 2.5))
        umb_m = smoothstep(1.02, 0.96, d_dome) * smoothstep(2.0, -2.0, uy - (-6.0 + scallop))
        # Umbrella underside dark shadow
        under_m = smoothstep(1.0, 0.94, np.hypot(ux / 120.0, (uy + 2.0) / 22.0)) * smoothstep(-2.0, 2.0, uy - (-8.0 + scallop * 0.6))
        out = over(out, make_rgba(hex_rgb("#131922"), under_m * 0.85))
        # Glistening wet dark-teal/slate umbrella dome with warm amber station-lamp sheen!
        unx = np.clip(ux / 128.0, -1.0, 1.0)
        uny = np.clip(uy / 72.0, -1.0, 0.2) - 0.35
        unz = np.sqrt(np.maximum(0.05, 1.0 - np.clip(unx * unx + uny * uny * 0.5, 0.0, 0.95)))
        unx, uny, unz = norm3(unx, uny, unz)
        rib_line = np.exp(-((np.abs(np.sin((ux / 128.0) * math.pi * 2.5))) / 0.06) ** 2)
        u_alb = lerp(hex_rgb("#1E2E3B"), hex_rgb("#354C5E"), 0.35 + 0.35 * (1.0 - rib_line))
        u_col = shade_blinn_phong(u_alb, unx, uny, unz, ambient=0.22, spec_strength=0.68, shininess=48.0, fresnel_strength=0.45, fresnel_col=warm_rim)
        out = over(out, make_rgba(u_col, umb_m))
        # Brass ferrule tip on top of umbrella
        tip = draw_capsule_mask(W, H, (194, 34), (192, 52), 2.8, 3.6)
        out = over(out, make_rgba(BRASS_BASE, tip))

    # Downsample 2x -> 160x280
    im = to_pil(out).resize((w, h), Image.Resampling.LANCZOS)
    return from_pil(im)


def gen_ext_sunbeam() -> np.ndarray:
    """640x640 RGBA: Soft diagonal golden morning sunbeam shaft streaming through arched windows."""
    w, h = 640, 640
    x, y = make_grid(w, h)

    # Diagonal coordinate: ray travels from upper-left (~0, 0) toward lower-right (~640, 640) at ~38 deg
    ang = math.radians(36.0)
    ca, sa = math.cos(ang), math.sin(ang)
    # Distance along ray (u) and perpendicular across ray fan (v)
    cx, cy = 80.0, 50.0
    u = (x - cx) * ca + (y - cy) * sa
    v = -(x - cx) * sa + (y - cy) * ca

    # Fan widens gently along ray length
    spread = 95.0 + np.maximum(0.0, u) * 0.24
    vn = v / spread

    # Multi-shaft crepuscular ray modulation (3 soft golden shafts separated by subtle mullion shadows)
    shafts = (
        0.52 * np.exp(-((vn + 0.42) / 0.28) ** 2)
        + 0.72 * np.exp(-((vn - 0.04) / 0.34) ** 2)
        + 0.46 * np.exp(-((vn - 0.48) / 0.26) ** 2)
    )
    # Fine shimmering ray striations
    n_ray = fbm_noise(h, w, seed=650, octaves=(8, 20, 44))
    fine = 0.78 + 0.22 * np.sin(vn * 18.0 + n_ray * 2.2)

    # Smooth longitudinal attenuation (brightest upper-left, melting gently toward lower-right)
    along_env = smoothstep(-40.0, 95.0, u) * smoothstep(690.0, 120.0, u)
    # Smooth border feather so ZERO hard box edges appear!
    border_env = (
        smoothstep(0.0, 72.0, x)
        * smoothstep(w, w - 90.0, x)
        * smoothstep(0.0, 72.0, y)
        * smoothstep(h, h - 90.0, y)
    )

    beam_a = clamp01(shafts * fine * along_env * border_env * 0.62)

    # Subtle warm floating dust motes caught inside the golden sunbeam
    rng = np.random.default_rng(651)
    motes = np.zeros((h, w), dtype=np.float32)
    for _ in range(42):
        mx = float(rng.uniform(90, 540))
        my = float(rng.uniform(90, 540))
        mr = float(rng.uniform(1.8, 4.4))
        d = np.hypot(x - mx, y - my)
        motes = np.maximum(motes, np.exp(-((d / mr) ** 2)) * 0.55)
    motes *= smoothstep(0.08, 0.32, beam_a)

    # Golden morning palette: pale sunlit cream core -> rich honey-gold outer haze
    col = lerp(hex_rgb("#FFD272"), hex_rgb("#FFF6D2"), clamp01(beam_a * 1.45 + motes * 0.6))
    return make_rgba(col, clamp01(beam_a + motes * 0.35))


# ===========================================================================
# SECTION 2: 15 ILLUSTRATED 2D CAFE PROP SPRITES
# ===========================================================================


def _gen_curtain(side: str = "left") -> np.ndarray:
    """
    320x760 RGBA: Rich draped burgundy velvet curtain with golden tassel tieback,
    brass finial & rings at top, and deep painterly folded cloth shading.
    Properly lit from the cafe's upper-left key light for both left and right edges!
    """
    w, h = 320, 760
    x, y = make_grid(w, h)
    # Use canonical u_x in [0..w] where outer wall edge is u_x=0 and inner window opening is rightward
    ux = x if side == "left" else (w - x)
    t_y = clamp01((y - 36.0) / 700.0)

    # Graceful S-drape silhouette: wide at top rod (268px), pinched tightly at tieback (y=420, ~136px),
    # then flaring lusciously outward to ~236px at the bottom hem!
    pinch_t = 0.55
    upper_curve = 272.0 - 142.0 * np.power(clamp01(t_y / pinch_t), 1.45)
    lower_curve = 130.0 + 112.0 * np.power(clamp01((t_y - pinch_t) / (1.0 - pinch_t)), 0.85)
    inner_edge_x = np.where(t_y < pinch_t, upper_curve, lower_curve)
    # Soft outer edge hugs wall edge (ux ~ 14..26) with gentle bottom wave
    outer_edge_x = 14.0 + 10.0 * np.sin(t_y * math.pi * 1.1)
    # Gentle scalloped hem at bottom (y ~ 726)
    hem_y = 728.0 - 10.0 * np.sin(ux * 0.045) * smoothstep(0.85, 1.0, t_y)

    # Curtain body mask
    m_in = smoothstep(2.0, -2.0, ux - inner_edge_x)
    m_out = smoothstep(-2.0, 2.0, ux - outer_edge_x)
    m_top = smoothstep(-2.0, 2.0, y - 42.0)
    m_bot = smoothstep(2.0, -2.0, y - hem_y)
    curt_m = m_in * m_out * m_top * m_bot

    # Parametric coordinate across curtain width [0..1] follows the gather into the tieback!
    width_here = np.maximum(inner_edge_x - outer_edge_x, 30.0)
    u_across = clamp01((ux - outer_edge_x) / width_here)

    # 6 deep lush vertical velvet pleats converging toward tieback!
    pleat_freq = 6.0 * math.pi * 2.0
    pleat_phase = u_across * pleat_freq + 0.35 * np.sin(t_y * 4.5)
    fold_h = (
        0.55 * np.cos(pleat_phase)
        + 0.28 * np.cos(pleat_phase * 0.5 + 0.9)
        + 0.17 * np.sin(pleat_phase * 1.5 - 0.5)
    )
    # Pinch creases deepen right around the tieback band
    tie_prox = np.exp(-((t_y - pinch_t) / 0.09) ** 2)
    fold_h *= (1.0 + 0.45 * tie_prox)
    # Subtle micro-velvet nap texture
    nap = fbm_noise(h, w, seed=801 if side == "left" else 802, octaves=(18, 48, 110))

    # Compute true 3D surface normals from fold heightfield!
    gy, gx = np.gradient(fold_h * 22.0 + nap * 1.6)
    nx, ny, nz = norm3(-gx, -gy * 0.35, np.ones_like(gx))

    # Rich burgundy velvet albedo with warm crimson crest highlights & deep wine shadow valleys
    valley = smoothstep(-0.85, 0.75, fold_h)
    velvet_alb = lerp(VELVET_DARK, VELVET_MID, smoothstep(0.0, 0.55, valley))
    velvet_alb = lerp(velvet_alb, VELVET_LIGHT, smoothstep(0.55, 1.0, valley) * 0.85)
    # Velvet sheen (grazing-angle peach-crimson velvet luster!)
    velvet_col = shade_blinn_phong(
        velvet_alb, nx, ny, nz,
        ambient=0.22, wrap=0.32,
        spec_strength=0.28, shininess=16.0,
        fresnel_strength=0.42, fresnel_col=hex_rgb("#D85464"),
    )
    # Soft ambient occlusion right under tieback & along bottom hem
    ao_tie = 1.0 - 0.34 * np.exp(-((t_y - (pinch_t + 0.02)) / 0.045) ** 2)
    velvet_col *= ao_tie[..., None]

    # Ornate golden brocade trim band running right along the inner draped edge!
    d_inner = inner_edge_x - ux
    trim_band = smoothstep(14.0, 10.5, d_inner) * smoothstep(-1.0, 2.5, d_inner) * curt_m
    trim_pat = 0.5 + 0.5 * np.sin(y * 0.48 + d_inner * 0.3)
    trim_col = lerp(BRASS_DARK * 1.1, BRASS_BRIGHT * 1.05, 0.45 + 0.55 * trim_pat)
    velvet_col = lerp(velvet_col, trim_col, trim_band * 0.90)

    c = np.zeros((h, w, 4), dtype=np.float32)
    # Subtle drop shadow behind curtain
    curt_rgba = make_rgba(velvet_col, curt_m)
    c = over(c, add_drop_shadow(curt_rgba, 8 if side == "left" else -8, 6, 12, 0.36))

    # --- Top Antique Brass Curtain Rod, Finial & Curtain Rings ---
    rod_y = 32.0
    rod_x0 = 4.0 if side == "left" else 16.0
    rod_x1 = 304.0 if side == "left" else 316.0
    c = over(c, render_brass_bar(w, h, (rod_x0, rod_y), (rod_x1, rod_y), 7.5))
    # Finial orb on the inner end of rod
    fin_x = 296.0 if side == "left" else 24.0
    fin_m = draw_ellipse_mask(w, h, fin_x, rod_y, 16.0, 16.0)
    c = over(c, shade_mask_3d(fin_m, BRASS_BRIGHT, bevel_blur=5.0, metallic=0.90, spec_strength=0.95, shininess=76.0))
    # 6 brass rings gripping top of pleats
    for ri in range(6):
        rx_u = 34.0 + ri * 44.0
        rx = rx_u if side == "left" else (w - rx_u)
        ring_m = draw_ellipse_mask(w, h, rx, rod_y + 5.0, 8.5, 13.5)
        c = over(c, shade_mask_3d(ring_m, BRASS_BASE * 1.08, bevel_blur=2.5, metallic=0.88, spec_strength=0.92, shininess=70.0))

    # --- Braided Golden Rope Tieback & Lush Fringed Tassel (around y=422) ---
    y_tie = 422.0
    def sx(val: float) -> float:
        return val if side == "left" else (w - val)

    rope_pts = [
        (sx(10.0), y_tie - 18.0, 9.5),
        (sx(58.0), y_tie + 2.0, 10.5),
        (sx(108.0), y_tie + 10.0, 10.5),
        (sx(144.0), y_tie - 2.0, 9.5),
    ]
    rope_m = draw_spline_ribbon_mask(w, h, rope_pts)
    twist = 0.5 + 0.5 * np.sin((x + y) * 0.42)
    rope_l = shade_mask_3d(
        rope_m, lerp(BRASS_DARK * 1.15, BRASS_BRIGHT * 1.08, 0.35 + 0.65 * twist),
        bevel_blur=3.5, bump=twist * rope_m, bump_strength=0.45,
        metallic=0.72, spec_strength=0.85, shininess=56.0,
    )
    c = over(c, add_drop_shadow(rope_l, 0, 5, 6, 0.42))

    # Tassel hanging from knot at inner tieback curve
    tx = sx(138.0)
    ty = y_tie + 8.0
    # Silky golden tassel skirt (flared trapezoid with fine vertical golden thread ridges)
    skirt_m = draw_poly_mask(w, h, [
        (tx - 10, ty + 14), (tx + 10, ty + 14),
        (tx + 22, ty + 92), (tx - 22, ty + 92),
    ], aa_blur=1.2)
    threads = 0.5 + 0.5 * np.sin((x - tx) * 1.65)
    skirt_alb = lerp(BRASS_DARK * 1.1, BRASS_BRIGHT * 1.12, 0.42 + 0.58 * threads)
    skirt_l = shade_mask_3d(
        skirt_m, skirt_alb, bevel_blur=4.0, bump=threads * skirt_m, bump_strength=0.35,
        metallic=0.68, spec_strength=0.75, shininess=44.0,
    )
    # Decorative tassel collar crown & spherical knot bead
    knot_m = draw_ellipse_mask(w, h, tx, ty + 4, 14.5, 14.5)
    collar_m = draw_rounded_rect_mask(w, h, tx - 12, ty + 14, tx + 12, ty + 25, 4.0)
    c = over(c, add_drop_shadow(skirt_l, 2, 5, 6, 0.38))
    c = over(c, shade_mask_3d(collar_m, BRASS_BRIGHT, bevel_blur=2.5, metallic=0.88, spec_strength=0.92, shininess=72.0))
    c = over(c, shade_mask_3d(knot_m, BRASS_BRIGHT, bevel_blur=4.5, metallic=0.88, spec_strength=0.95, shininess=76.0))
    return c


def gen_prop_curtains_left() -> np.ndarray:
    return _gen_curtain("left")


def gen_prop_curtains_right() -> np.ndarray:
    return _gen_curtain("right")


def gen_prop_fairy_lights() -> np.ndarray:
    """
    1600x180 RGBA: Graceful catenary dark cord draped in 3 sweeping arches
    with 18 warm glowing vintage Edison filament bulbs & soft golden light halos!
    """
    w, h = 1600, 180
    c = np.zeros((h, w, 4), dtype=np.float32)

    # 3 sweeping catenary arches across x = 24 .. 1576 (anchor pins at x = 24, 541, 1059, 1576)
    anchors = [24.0, 541.0, 1059.0, 1576.0]
    y_pin = 22.0
    sag = 70.0  # lowest wire y = 92, leaving plenty of room for hanging bulbs & golden halos inside 180px height!

    bulb_coords = []
    # Draw dark woven textile cord for each arch + subtle double-twist highlight
    for ai in range(3):
        x0, x1 = anchors[ai], anchors[ai + 1]
        pts = []
        n_seg = 16
        for k in range(n_seg + 1):
            t = k / float(n_seg)
            px = x0 + (x1 - x0) * t
            # True parabolic/catenary drape
            py = y_pin + sag * 4.0 * t * (1.0 - t)
            pts.append((px, py, 2.6))
        cord_m = draw_spline_ribbon_mask(w, h, pts)
        cord_l = shade_mask_3d(cord_m, hex_rgb("#241B16"), bevel_blur=1.8, spec_strength=0.35, shininess=28.0)
        c = over(c, cord_l)

        # 6 evenly spaced Edison bulbs per arch (3 x 6 = 18 bulbs total!)
        for bi in range(6):
            t = (bi + 0.5) / 6.0
            bx = x0 + (x1 - x0) * t
            by = y_pin + sag * 4.0 * t * (1.0 - t)
            # Slight natural swing tangent angle
            slope = sag * 4.0 * (1.0 - 2.0 * t) / (x1 - x0)
            tilt = math.degrees(math.atan(slope)) * 0.45
            # Tiny drop wire stem from main cord down to brass socket
            drop_len = 8.0 + (bi % 2) * 3.0
            stem = draw_capsule_mask(w, h, (bx, by), (bx, by + drop_len), 1.6)
            c = over(c, make_rgba(hex_rgb("#241B16"), stem))
            bulb_coords.append((bx, by + drop_len + 4.0, tilt))

    # Small brass wall mounting nails at anchor pins
    for ax in anchors:
        pin = draw_ellipse_mask(w, h, ax, y_pin, 5.5, 5.5)
        c = over(c, shade_mask_3d(pin, BRASS_BRIGHT, bevel_blur=2.0, metallic=0.88, spec_strength=0.92))

    # Render all 18 glowing Edison filament bulbs with soft golden halos!
    for bx, by, tilt in bulb_coords:
        c = render_edison_bulb(c, bx, by, scale=0.82, tilt_deg=tilt, glow_scale=1.05)

    return c


def _render_monstera_leaf(
    w: int, h: int, cx: float, cy: float, length: float, width: float, angle_deg: float, seed: int = 1
) -> np.ndarray:
    """Painterly glossy fenestrated monstera leaf with midrib & slits."""
    x, y = make_grid(w, h)
    th = math.radians(angle_deg)
    dx, dy = x - cx, y - cy
    u = (dx * math.cos(th) + dy * math.sin(th)) / max(length, 1.0)  # 0 at stem base -> 1 at tip
    v = (-dx * math.sin(th) + dy * math.cos(th)) / max(width, 1.0)

    # Heart-shaped lush tropical leaf contour
    t = clamp01(u)
    w_prof = np.sin(np.power(t, 0.62) * math.pi) * (0.85 + 0.25 * np.sin(t * math.pi))
    d_body = np.abs(v) - w_prof * 0.52
    mask = smoothstep(0.04, -0.04, d_body) * smoothstep(-0.04, 0.05, u) * smoothstep(1.04, 0.96, u)

    # Iconic monstera side slits (fenestrations) on left & right!
    for slit_u, slit_side in [(0.34, 1.0), (0.58, 1.0), (0.42, -1.0), (0.68, -1.0)]:
        # Diagonal notch from outer edge inward
        su = (u - slit_u) - (np.abs(v) - 0.22) * 0.28
        in_slit = (
            smoothstep(0.055, 0.015, np.abs(su))
            * smoothstep(0.16, 0.24, v * slit_side)
        )
        mask *= (1.0 - in_slit * 0.96)

    # Midrib + side veins
    midrib = np.exp(-(v / 0.025) ** 2) * smoothstep(0.95, 0.05, t)
    n = fbm_noise(h, w, seed=seed, octaves=(10, 26))
    alb = lerp(hex_rgb("#1E5428"), hex_rgb("#3F863B"), clamp01(0.35 + 0.45 * t + 0.25 * n))
    alb = lerp(alb, hex_rgb("#68A84E"), midrib * 0.55)
    return shade_mask_3d(
        mask, alb, bevel_blur=3.5, height_scale=1.6,
        spec_strength=0.52, shininess=38.0, sss_strength=0.22, sss_col=hex_rgb("#529E32"),
    )


def gen_prop_plants() -> np.ndarray:
    """
    360x300 RGBA: Cozy terracotta & glazed ceramic pots with lush fern fronds,
    monstera leaves, and trailing ivy sitting on a windowsill!
    """
    w, h = 360, 300
    c = np.zeros((h, w, 4), dtype=np.float32)

    # --- Back Foliage: Lush Monstera Leaves behind the center terracotta pot ---
    for cx, cy, ln, wd, ang, sd in [
        (178, 152, 118, 86, -118, 901),
        (184, 148, 126, 92, -88, 902),
        (190, 154, 112, 82, -56, 903),
    ]:
        # Thin stem
        rad = math.radians(ang)
        stem = draw_capsule_mask(w, h, (cx, cy + 28), (cx + math.cos(rad) * 28, cy + math.sin(rad) * 28), 3.0)
        c = over(c, make_rgba(hex_rgb("#265826"), stem))
        c = over(c, _render_monstera_leaf(w, h, cx + math.cos(rad) * 16, cy + math.sin(rad) * 16, ln, wd, ang, seed=sd))

    # --- Left Foliage: Delicate Arching Fern Fronds rising from sage-glazed ceramic pot ---
    fx0, fy0 = 84.0, 174.0
    for f_ang, f_len in [(-142, 92), (-118, 102), (-92, 98), (-68, 84)]:
        rad = math.radians(f_ang)
        ex = fx0 + math.cos(rad) * f_len
        ey = fy0 + math.sin(rad) * f_len + 12.0
        mx = fx0 + math.cos(rad) * (f_len * 0.55)
        my = fy0 + math.sin(rad) * (f_len * 0.55) - 10.0
        rachis = draw_spline_ribbon_mask(w, h, [(fx0, fy0, 2.2), (mx, my, 1.8), (ex, ey, 1.0)])
        c = over(c, make_rgba(hex_rgb("#2C6429"), rachis))
        # Paired pinnae leaflets along frond
        for k in range(1, 7):
            t = k / 7.0
            px = (1 - t) ** 2 * fx0 + 2 * (1 - t) * t * mx + t ** 2 * ex
            py = (1 - t) ** 2 * fy0 + 2 * (1 - t) * t * my + t ** 2 * ey
            sz = (1.0 - 0.52 * t) * 24.0
            for sgn in (-1, 1):
                c = over(c, render_leaf(w, h, px, py, sz, sz * 0.46, f_ang + sgn * 56.0, hex_rgb("#2A682A"), hex_rgb("#5CA844")))

    # --- Right Foliage: Cheerful Upright Rounded Pilea / Peperomia leaves in cream pot ---
    rx0, ry0 = 276.0, 186.0
    for ang, ln in [(-125, 62), (-98, 74), (-72, 68), (-48, 56)]:
        rad = math.radians(ang)
        c = over(c, render_leaf(w, h, rx0, ry0, ln, ln * 0.54, ang, hex_rgb("#256032"), hex_rgb("#58A24A")))

    # --- Three Cozy Potted Planters (Back-to-Front) ---
    # 1. Left sage-green glazed ceramic pot
    sage_n = fbm_noise(h, w, seed=910, octaves=(12, 32))
    sage_alb = lerp(hex_rgb("#3F685B"), hex_rgb("#689886"), sage_n * 0.6 + 0.25)
    pot_l = render_lathe_vessel(
        w, h, 84.0, 174.0, 258.0,
        [(0.0, 44), (0.12, 48), (0.35, 50), (0.85, 42), (1.0, 34)],
        tilt_ratio=0.22, albedo_map=sage_alb,
        spec_strength=0.72, shininess=64.0, interior_col=hex_rgb("#2A1B12"), rim_thickness=4.0,
    )
    c = over(c, add_contact_ellipse_shadow(pot_l, 84, 266, 48, 12, opacity=0.42, blur=7.0))

    # 2. Right warm cream-speckled stoneware pot
    cr_n = fbm_noise(h, w, seed=911, octaves=(24, 64))
    cr_alb = lerp(hex_rgb("#D8C9B2"), hex_rgb("#EFE4D2"), cr_n)
    pot_r = render_lathe_vessel(
        w, h, 276.0, 184.0, 258.0,
        [(0.0, 40), (0.15, 44), (0.78, 42), (1.0, 32)],
        tilt_ratio=0.22, albedo_map=cr_alb,
        spec_strength=0.48, shininess=36.0, interior_col=hex_rgb("#2B1C12"), rim_thickness=3.5,
    )
    c = over(c, add_contact_ellipse_shadow(pot_r, 276, 266, 44, 11, opacity=0.40, blur=7.0))

    # 3. Center hero warm terracotta pot with rolled lip!
    tc_n = fbm_noise(h, w, seed=912, octaves=(14, 38, 84))
    tc_alb = lerp(hex_rgb("#9E4826"), hex_rgb("#D46C3E"), tc_n * 0.72 + 0.16)
    pot_c = render_lathe_vessel(
        w, h, 180.0, 162.0, 266.0,
        [(0.0, 58), (0.04, 62), (0.20, 62), (0.22, 54), (0.88, 46), (1.0, 40)],
        tilt_ratio=0.22, albedo_map=tc_alb,
        spec_strength=0.24, shininess=18.0, interior_col=hex_rgb("#291910"), rim_thickness=5.5,
    )
    c = over(c, add_contact_ellipse_shadow(pot_c, 180, 274, 58, 13, opacity=0.48, blur=8.0))

    # --- Foreground Trailing Ivy Vines cascading naturally over the pot rims! ---
    vines = [
        [(138, 166, 2.2), (124, 200, 2.0), (118, 240, 1.8), (110, 276, 1.4)],
        [(220, 166, 2.2), (234, 204, 2.0), (242, 244, 1.8), (252, 274, 1.4)],
        [(172, 168, 2.0), (168, 206, 1.8), (174, 236, 1.5)],
    ]
    for vi, vpts in enumerate(vines):
        vm = draw_spline_ribbon_mask(w, h, vpts)
        c = over(c, make_rgba(hex_rgb("#245222"), vm))
        for pi in range(len(vpts) - 1):
            px, py, _ = vpts[pi + 1]
            ang_l = 128.0 if vi == 0 else (52.0 if vi == 1 else 96.0)
            c = over(c, render_leaf(w, h, px, py - 4, 28.0, 18.0, ang_l + (pi * 14 - 10), hex_rgb("#286B2B"), hex_rgb("#68B648")))
            c = over(c, render_leaf(w, h, px + (6 if vi != 1 else -6), py + 4, 24.0, 15.0, ang_l - 34.0, hex_rgb("#235D28"), hex_rgb("#5AA642")))

    return c


def gen_prop_neon_sign() -> np.ndarray:
    """
    420x160 RGBA: Vintage warm ruby-amber glowing glass neon sign reading
    'КОФЕ 24/7' mounted on a subtle dark brass frame with authentic soft neon bloom!
    """
    w, h = 420, 160
    c = np.zeros((h, w, 4), dtype=np.float32)

    # 1. Subtle dark antique brass rectangular mounting frame + corner standoff posts & chains
    x0, y0, x1, y1 = 28.0, 26.0, 392.0, 134.0
    # Top hanging brass eyelets
    for hx in [84.0, 336.0]:
        c = over(c, render_brass_bar(w, h, (hx, 6.0), (hx, y0 + 2.0), 2.8))
        ring = draw_ellipse_mask(w, h, hx, 10.0, 6.0, 6.0) * (1.0 - draw_ellipse_mask(w, h, hx, 10.0, 2.6, 2.6))
        c = over(c, make_rgba(BRASS_BASE, ring))

    # Subtle dark tinted glass/wire backing frame so neon pops on ANY wall
    back_m = draw_rounded_rect_mask(w, h, x0, y0, x1, y1, 16.0)
    inner_m = draw_rounded_rect_mask(w, h, x0 + 6, y0 + 6, x1 - 6, y1 - 6, 12.0)
    frame_ring = clamp01(back_m - inner_m)
    c = over(c, make_rgba(hex_rgb("#18100E"), inner_m * 0.42))
    c = over(c, shade_mask_3d(frame_ring, BRASS_DARK * 0.95, bevel_blur=2.5, metallic=0.82, spec_strength=0.72, shininess=55.0))

    # Horizontal dark bus-wire supports behind letters
    for wy in [58.0, 102.0]:
        wire = draw_capsule_mask(w, h, (x0 + 10, wy), (x1 - 10, wy), 1.6)
        c = over(c, make_rgba(hex_rgb("#241914"), wire * 0.78))

    # 2. Outer ruby-amber neon glass border tube inset slightly inside brass frame
    tube_out = draw_rounded_rect_mask(w, h, x0 + 10, y0 + 10, x1 - 10, y1 - 10, 11.0)
    tube_in = draw_rounded_rect_mask(w, h, x0 + 15, y0 + 15, x1 - 15, y1 - 15, 7.5)
    border_tube = clamp01(tube_out - tube_in)

    # 3. Render crisp Cyrillic 'КОФЕ 24/7' mask at 2x resolution for super smooth glass tubes!
    txt_im = Image.new("L", (w * 2, h * 2), 0)
    td = ImageDraw.Draw(txt_im)
    font = load_font(["segoeuib.ttf", "arialbd.ttf", "trebucbd.ttf", "verdanab.ttf"], 104)
    text = "КОФЕ 24/7"
    bbox = td.textbbox((0, 0), text, font=font)
    tw, th = bbox[2] - bbox[0], bbox[3] - bbox[1]
    tx = (w * 2 - tw) // 2 - bbox[0]
    ty = (h * 2 - th) // 2 - bbox[1] - 4
    td.text((tx, ty), text, fill=255, font=font)
    # Slightly soften & erode to create a realistic tubular glass core + outer envelope
    txt_full = np.asarray(txt_im.resize((w, h), Image.Resampling.LANCZOS), dtype=np.float32) / 255.0
    # Inner hot filament core (eroded center of each letter stroke)
    txt_core = smoothstep(0.45, 0.92, blur_array(txt_full, 1.0))

    # Combine neon ruby border (warm ruby-coral) + golden-amber/ruby lettering!
    # Wide ambient warm ruby-amber bloom
    bloom_wide = blur_array(np.maximum(txt_full, border_tube * 0.85), 18.0)
    bloom_mid = blur_array(np.maximum(txt_full, border_tube * 0.95), 7.5)
    bloom_tight = blur_array(np.maximum(txt_full, border_tube), 2.8)

    # Multi-layered authentic neon glow: deep ruby outer halo -> rich tangerine-amber mid -> white-hot cream core!
    c = over_additive_glow(c, bloom_wide, hex_rgb("#E8322E"), strength=0.72)
    c = over_additive_glow(c, bloom_mid, hex_rgb("#FF6A28"), strength=0.82)
    c = over_additive_glow(c, bloom_tight, hex_rgb("#FFBA58"), strength=0.68)

    # Border neon glass tube (ruby-rose glass with warm bright core)
    b_core = smoothstep(0.45, 0.88, border_tube)
    b_col = lerp(hex_rgb("#FF4838"), hex_rgb("#FFE5C0"), b_core * 0.78)
    c = over(c, make_rgba(b_col, border_tube * 0.96))

    # Lettering neon glass tubes ("КОФЕ" warm ruby-amber -> "24/7" glowing golden-amber!)
    x, _ = make_grid(w, h)
    split = smoothstep(232.0, 248.0, x)
    tube_ruby = lerp(hex_rgb("#FF5A36"), hex_rgb("#FFF4D8"), txt_core * 0.88)
    tube_gold = lerp(hex_rgb("#FFA22C"), hex_rgb("#FFFBE2"), txt_core * 0.90)
    t_col = lerp(tube_ruby, tube_gold, split)
    c = over(c, make_rgba(t_col, smoothstep(0.10, 0.55, txt_full)))

    # Tiny dark rubber electrode caps at corner junctions of neon border
    for ex, ey in [(x0 + 18, y1 - 12), (x1 - 18, y1 - 12)]:
        cap = draw_ellipse_mask(w, h, ex, ey, 4.5, 4.5)
        c = over(c, make_rgba(hex_rgb("#1E1512"), cap))

    return c


def gen_prop_vinyl_disc() -> np.ndarray:
    """
    220x220 RGBA: Separate top-down circular gleaming black vinyl record with
    fine concentric microgrooves, dual anisotropic light-sheen wedges, and a
    warm vintage amber-gold center label + spindle hole so Unity can spin it!
    """
    # Render 2x (440x440) -> 220x220 for razor-crisp microgrooves
    s = 440
    x, y = make_grid(s, s)
    cx, cy = s * 0.5, s * 0.5
    dx, dy = x - cx, y - cy
    r = np.hypot(dx, dy)
    ang = np.arctan2(dy, dx)

    R = 204.0
    disc_m = smoothstep(R + 1.8, R - 1.8, r)
    hole_m = smoothstep(9.5, 11.5, r)
    mask = disc_m * hole_m

    # Concentric vinyl microgrooves + 3 wider track-gap bands
    grooves = 0.5 + 0.5 * np.sin(r * 2.45)
    track_gaps = (
        np.exp(-((r - 166.0) / 2.6) ** 2)
        + np.exp(-((r - 130.0) / 2.4) ** 2)
        + np.exp(-((r - 96.0) / 2.8) ** 2)
    )
    # Classic dual opposing anisotropic vinyl sheen wedges (upper-left & lower-right)
    sheen_w = (
        np.exp(-((np.sin(ang + 0.72)) / 0.28) ** 2)
        * smoothstep(74.0, 92.0, r)
        * smoothstep(R, R - 8.0, r)
    )
    sheen_w2 = (
        np.exp(-((np.sin(ang + 0.52)) / 0.11) ** 2)
        * smoothstep(78.0, 96.0, r)
        * smoothstep(R, R - 10.0, r)
    )

    vinyl_base = lerp(hex_rgb("#0E0E12"), hex_rgb("#1F2028"), grooves * 0.65)
    # Glossy sheen across grooves
    vinyl_col = vinyl_base + (sheen_w * (0.28 + 0.22 * grooves))[..., None] * hex_rgb("#96A0B4")
    vinyl_col = vinyl_col + sheen_w2[..., None] * hex_rgb("#FFE8C4") * 0.30
    vinyl_col = lerp(vinyl_col, hex_rgb("#09090C"), clamp01(track_gaps) * 0.65)
    # Beveled glossy outer rim highlight
    rim_gl = np.exp(-((r - (R - 3.0)) / 3.0) ** 2) * (0.45 + 0.55 * clamp01(-dx / R - dy / R))
    vinyl_col = clamp01(vinyl_col + rim_gl[..., None] * 0.32)

    # Warm vintage amber-gold center label (r < 72)
    lbl_m = smoothstep(73.5, 71.0, r) * hole_m
    lbl_ring_out = np.exp(-((r - 64.0) / 2.0) ** 2)
    lbl_ring_in = np.exp(-((r - 24.0) / 1.8) ** 2)
    lbl_grad = clamp01(0.55 - dx / 160.0 - dy / 160.0)
    lbl_col = lerp(hex_rgb("#BA6618"), hex_rgb("#F2B84B"), lbl_grad)
    # Cream decorative rings & vintage arched dark-espresso band on top half of label
    top_band = smoothstep(28.0, 32.0, r) * smoothstep(58.0, 54.0, r) * smoothstep(-6.0, -14.0, dy)
    lbl_col = lerp(lbl_col, hex_rgb("#3B1A0C"), top_band * 0.72)
    lbl_col = lerp(lbl_col, hex_rgb("#FFF0C4"), clamp01(lbl_ring_out + lbl_ring_in) * 0.85)
    # Small asymmetrical golden star/dot marker on lower label so rotation is unmistakably visible!
    mark = draw_ellipse_mask(s, s, cx, cy + 44.0, 7.5, 7.5)
    lbl_col = lerp(lbl_col, hex_rgb("#FFF5D4"), mark * 0.92)

    col = lerp(vinyl_col, lbl_col, lbl_m)
    out = make_rgba(col, mask)
    im = to_pil(out).resize((220, 220), Image.Resampling.LANCZOS)
    return from_pil(im)


def gen_prop_vinyl_player() -> np.ndarray:
    """
    360x260 RGBA: Vintage walnut-wood turntable cabinet with brass trim, rotary
    knobs, warm amber pilot LED, gleaming black vinyl platter, and S-shaped brass tonearm!
    """
    w, h = 360, 260
    c = np.zeros((h, w, 4), dtype=np.float32)

    # 1. Walnut-wood plinth base (cozy 3/4 front-top perspective: front face + top deck!)
    # Feet underneath plinth
    for fx in [54.0, 306.0]:
        foot = render_lathe_vessel(
            w, h, fx, 214.0, 238.0,
            [(0.0, 16), (0.3, 18), (1.0, 14)],
            tilt_ratio=0.22, albedo=BRASS_DARK * 1.1, metallic=0.84, spec_strength=0.85, open_top=False,
        )
        c = over(c, foot)

    # Front walnut panel (y: 162 .. 224)
    front_m = draw_rounded_rect_mask(w, h, 26.0, 162.0, 334.0, 224.0, 8.0)
    wood_f = woodgrain_rgb(h, w, MAHOG_DARK, MAHOG_MID, MAHOG_WARM, seed=920, scale_y=0.18)
    front_l = shade_mask_3d(front_m, wood_f, bevel_blur=4.5, height_scale=1.6, spec_strength=0.35, shininess=32.0)
    c = over(c, add_contact_ellipse_shadow(front_l, 180, 240, 152, 16, opacity=0.45, blur=9.0))

    # Top angled walnut deck trapezoid (y: 52 .. 170)
    deck_m = draw_poly_mask(w, h, [
        (54.0, 56.0), (306.0, 56.0), (334.0, 168.0), (26.0, 168.0),
    ], aa_blur=1.2)
    wood_t = woodgrain_rgb(h, w, OAK_DARK, MAHOG_MID * 1.15, OAK_WARM, seed=921, scale_y=0.14)
    deck_l = shade_mask_3d(deck_m, wood_t, bevel_blur=5.0, height_scale=1.4, spec_strength=0.42, shininess=40.0)
    c = over(c, deck_l)

    # Brass front trim rail & brushed brass nameplate on front panel
    c = over(c, render_brass_bar(w, h, (32.0, 167.0), (328.0, 167.0), 2.5))
    plate = draw_rounded_rect_mask(w, h, 46.0, 182.0, 128.0, 206.0, 4.0)
    c = over(c, shade_mask_3d(plate, BRASS_BASE, bevel_blur=2.0, metallic=0.88, spec_strength=0.90, shininess=68.0))

    # Front warm amber pilot LED + twin brass rotary volume/tone knobs
    c = add_glow(c, 156.0, 194.0, 16.0, 16.0, hex_rgb("#FFAE36"), strength=0.68, power=2.0)
    led = draw_ellipse_mask(w, h, 156.0, 194.0, 4.5, 4.5)
    c = over(c, make_rgba(hex_rgb("#FFF4C2"), led))
    for kx in [248.0, 294.0]:
        km = draw_ellipse_mask(w, h, kx, 194.0, 14.0, 14.0)
        c = over(c, shade_mask_3d(km, BRASS_BRIGHT, bevel_blur=3.5, metallic=0.90, spec_strength=0.95, shininess=76.0))
        # Dark indicator tick
        tk = draw_capsule_mask(w, h, (kx, 184.0), (kx + 4.0, 190.0), 1.5)
        c = over(c, make_rgba(hex_rgb("#24140A"), tk))

    # 2. Gleaming Strobe-Edged Brass Platter + Black Vinyl Record resting on deck!
    pcx, pcy = 152.0, 110.0
    platter = render_lathe_vessel(
        w, h, pcx, 102.0, 118.0,
        [(0.0, 96), (0.5, 98), (1.0, 96)],
        tilt_ratio=0.44, albedo=BRASS_BASE * 0.95, metallic=0.88, spec_strength=0.90, open_top=False,
    )
    c = over(c, platter)
    # Overlay crisp perspective-squashed vinyl disc onto platter!
    disc_top = gen_prop_vinyl_disc()
    c = paste_rgba_scaled(c, disc_top, pcx, pcy - 2.0, 184, 82)
    # Brass center spindle pin
    spindle = draw_capsule_mask(w, h, (pcx, pcy - 12.0), (pcx, pcy - 1.0), 2.5)
    c = over(c, shade_mask_3d(spindle, BRASS_BRIGHT, bevel_blur=1.5, metallic=0.92, spec_strength=0.95))

    # 3. Brass Tonearm Pivot Gimbal, Counterweight, S-Shaped Brass Arm & Walnut Headshell!
    gx, gy = 278.0, 82.0
    gimbal_b = render_lathe_vessel(
        w, h, gx, 74.0, 92.0,
        [(0.0, 19), (0.4, 21), (1.0, 22)],
        tilt_ratio=0.45, albedo=BRASS_BASE, metallic=0.90, spec_strength=0.92, open_top=False,
    )
    c = over(c, gimbal_b)
    # Counterweight behind pivot
    cw = draw_ellipse_mask(w, h, gx + 12, gy - 12, 9.0, 7.0, -32)
    c = over(c, shade_mask_3d(cw, BRASS_DARK * 1.15, bevel_blur=2.5, metallic=0.88, spec_strength=0.90))
    # Graceful S-curved gleaming brass tonearm reaching onto the record groove
    arm_m = draw_spline_ribbon_mask(w, h, [
        (gx, gy - 2, 3.6), (gx - 6, gy + 26, 3.2), (gx - 22, gy + 50, 3.0), (gx - 54, gy + 56, 3.0),
    ])
    arm_l = shade_mask_3d(arm_m, BRASS_BRIGHT, bevel_blur=2.0, metallic=0.92, spec_strength=0.96, shininess=78.0)
    c = over(c, add_drop_shadow(arm_l, 2, 6, 4, 0.36))
    # Walnut cartridge headshell
    hs_m = draw_capsule_mask(w, h, (gx - 50, gy + 56), (gx - 66, gy + 52), 5.5, 4.8)
    c = over(c, shade_mask_3d(hs_m, MAHOG_WARM, bevel_blur=2.2, spec_strength=0.48, shininess=38.0))

    return c


def gen_prop_grinder_mk2() -> np.ndarray:
    """
    260x340 RGBA: Antique brass & mahogany hand/burr coffee grinder with a
    transparent glass bean hopper on top visibly filled with glossy roasted coffee beans!
    """
    w, h = 260, 340
    c = np.zeros((h, w, 4), dtype=np.float32)
    cx = 130.0

    # 1. Mahogany wood base cabinet with bevel top & molded bottom skirt (y: 196 .. 314)
    wood_m = woodgrain_rgb(h, w, MAHOG_DARK, MAHOG_MID, MAHOG_WARM, seed=930, scale_y=0.16)
    base_skirt = draw_poly_mask(w, h, [(40, 314), (220, 314), (206, 294), (54, 294)], aa_blur=1.0)
    box_body = draw_rounded_rect_mask(w, h, 52, 206, 208, 300, 5.0)
    top_crown = draw_poly_mask(w, h, [(42, 192), (218, 192), (208, 210), (52, 210)], aa_blur=1.0)

    c = over(c, add_contact_ellipse_shadow(
        shade_mask_3d(box_body, wood_m, bevel_blur=5.0, height_scale=1.8, spec_strength=0.38, shininess=34.0),
        cx, 318, 92, 14, opacity=0.46, blur=8.0,
    ))
    c = over(c, shade_mask_3d(base_skirt, wood_m * 0.92, bevel_blur=3.5, spec_strength=0.36))
    c = over(c, shade_mask_3d(top_crown, wood_m * 1.08, bevel_blur=3.5, spec_strength=0.45))

    # Pull-out mahogany grounds drawer + gleaming round brass pull knob
    drawer = draw_rounded_rect_mask(w, h, 72, 224, 188, 282, 5.0)
    c = over(c, add_drop_shadow(
        shade_mask_3d(drawer, wood_m * 1.06, bevel_blur=3.5, height_scale=1.6, spec_strength=0.42),
        0, 3, 4, 0.42,
    ))
    knob = draw_ellipse_mask(w, h, cx, 253, 12.5, 12.5)
    c = over(c, add_drop_shadow(
        shade_mask_3d(knob, BRASS_BRIGHT, bevel_blur=3.8, metallic=0.92, spec_strength=0.96, shininess=78.0),
        1, 3, 4, 0.40,
    ))

    # 2. Gleaming Antique Brass Burr Collar Waist (y: 138 .. 194)
    collar = render_lathe_vessel(
        w, h, cx, 136.0, 192.0,
        [(0.0, 44), (0.18, 48), (0.48, 36), (0.82, 46), (1.0, 56)],
        tilt_ratio=0.22, albedo=BRASS_BASE, metallic=0.90, spec_strength=0.95, shininess=76.0, open_top=False,
    )
    c = over(c, collar)

    # 3. Transparent Glass Bean Hopper visibly packed with glossy dark-roasted coffee beans!
    def beans_in_hopper(gx, gy):
        rng = np.random.default_rng(932)
        layer = np.zeros((h, w, 4), dtype=np.float32)
        for bi in range(34):
            by = float(rng.uniform(76.0, 134.0))
            # Hopper tapers narrower near bottom
            t_hop = (by - 58.0) / 80.0
            hw = 54.0 * (1.0 - 0.35 * t_hop)
            bx = float(rng.uniform(cx - hw, cx + hw))
            ang = float(rng.uniform(-80.0, 80.0))
            layer = over(layer, render_coffee_bean(w, h, bx, by, 10.5, 7.2, angle_deg=ang, seed=940 + bi))
        return layer

    hopper_prof = [(0.0, 62), (0.15, 64), (0.65, 56), (0.92, 44), (1.0, 40)]
    hopper = render_glass_vessel(
        w, h, cx, 56.0, 140.0, hopper_prof,
        tilt_ratio=0.22,
        glass_tint=hex_rgb("#E8F2F6"), wall_opacity=0.26,
        liquid_level=None, interior_fn=beans_in_hopper,
        glass_base_thickness=0.06, open_top=True, rim_highlight=0.92,
    )
    c = over(c, hopper)

    # Brass rim band on top of glass hopper + decorative dome cap & crank spindle
    lid = render_lathe_vessel(
        w, h, cx, 42.0, 58.0,
        [(0.0, 26), (0.35, 58), (0.75, 64), (1.0, 62)],
        tilt_ratio=0.22, albedo=BRASS_BASE * 1.05, metallic=0.90, spec_strength=0.95, shininess=76.0, open_top=False,
    )
    c = over(c, lid)

    # 4. Curved Antique Brass Hand Crank + Turned Mahogany Wooden Handle!
    spindle = render_lathe_vessel(
        w, h, cx, 26.0, 44.0,
        [(0.0, 9), (0.4, 11), (1.0, 10)],
        tilt_ratio=0.22, albedo=BRASS_BRIGHT, metallic=0.92, spec_strength=0.95, open_top=False,
    )
    crank_m = draw_spline_ribbon_mask(w, h, [
        (cx, 32, 6.0), (cx + 42, 30, 5.5), (cx + 76, 48, 5.2), (cx + 96, 40, 5.0),
    ])
    c = over(c, spindle)
    c = over(c, add_drop_shadow(
        shade_mask_3d(crank_m, BRASS_BRIGHT, bevel_blur=2.5, metallic=0.90, spec_strength=0.95, shininess=76.0),
        0, 5, 5, 0.34,
    ))
    # Turned wooden crank knob
    grip = render_lathe_vessel(
        w, h, cx + 96, 12.0, 46.0,
        [(0.0, 9), (0.32, 15), (0.72, 12), (1.0, 8)],
        tilt_ratio=0.24, albedo=MAHOG_WARM, spec_strength=0.55, shininess=44.0, open_top=False,
    )
    c = over(c, grip)
    return c


def gen_prop_steamer_mk2() -> np.ndarray:
    """
    220x300 RGBA: Gleaming copper milk steamer wand (with brass valve manifold,
    mini pressure gauge & walnut knob) + brushed steel frothing pitcher with tiny steam wisps!
    """
    w, h = 220, 300
    c = np.zeros((h, w, 4), dtype=np.float32)

    # 1. Brushed Stainless-Steel Milk Frothing Pitcher sitting at bottom-right (y: 138 .. 270)
    pcx = 128.0
    br = brushed_noise(h, w, seed=950, streak=14, axis=1)
    st_alb = clamp01(STEEL_BASE * (0.92 + 0.14 * br)[..., None])
    # Steel handle on right of pitcher
    h_pts = [(pcx + 48, 166, 6.2), (pcx + 74, 178, 6.0), (pcx + 76, 224, 5.8), (pcx + 52, 246, 5.8)]
    c = over(c, render_handle(w, h, h_pts, STEEL_BASE * 0.96, metallic=0.88, spec_strength=0.94, shininess=78.0))
    # Pitcher body (flared base -> tapered neck -> slight pouring lip)
    pitcher = render_lathe_vessel(
        w, h, pcx, 146.0, 266.0,
        [(0.0, 44), (0.12, 42), (0.55, 52), (0.92, 58), (1.0, 52)],
        tilt_ratio=0.24, albedo_map=st_alb,
        metallic=0.86, spec_strength=0.96, shininess=82.0,
        interior_col=hex_rgb("#F4ECDF"), rim_thickness=3.5, open_top=True,
    )
    c = over(c, add_contact_ellipse_shadow(pitcher, pcx, 274, 62, 13, opacity=0.45, blur=8.0))
    # Creamy warm frothy milk top inside pitcher rim
    milk_m = draw_ellipse_mask(w, h, pcx, 149.0, 39.0, 9.0)
    c = over(c, shade_mask_3d(milk_m, hex_rgb("#FAF3E6"), bevel_blur=2.5, spec_strength=0.42, shininess=30.0))

    # 2. Gleaming Copper Steam Wand curving down from upper-left manifold into the pitcher!
    wand_m = draw_spline_ribbon_mask(w, h, [
        (78, 86, 5.5), (76, 118, 5.2), (96, 144, 4.8), (118, 166, 4.5),
    ])
    wand_l = shade_mask_3d(wand_m, COPPER_BASE * 1.06, bevel_blur=2.2, metallic=0.90, spec_strength=0.96, shininess=80.0)
    c = over(c, wand_l)
    # Dark heat-proof walnut grip sleeve halfway down wand
    grip_m = draw_capsule_mask(w, h, (80, 116), (96, 138), 7.2)
    c = over(c, shade_mask_3d(grip_m, hex_rgb("#2C1810"), bevel_blur=2.5, spec_strength=0.42, shininess=32.0))
    # Brass steam nozzle tip right above milk surface
    tip_m = draw_capsule_mask(w, h, (112, 158), (121, 169), 5.6, 4.2)
    c = over(c, shade_mask_3d(tip_m, BRASS_BRIGHT, bevel_blur=2.0, metallic=0.92, spec_strength=0.96))

    # 3. Brass & Copper Top Steam Manifold + Mini Pressure Gauge + Walnut Steam Wheel
    man_body = render_lathe_vessel(
        w, h, 78.0, 44.0, 90.0,
        [(0.0, 18), (0.2, 22), (0.8, 22), (1.0, 16)],
        tilt_ratio=0.22, albedo=COPPER_BASE, metallic=0.90, spec_strength=0.95, shininess=78.0, open_top=False,
    )
    c = over(c, man_body)
    # Walnut steam valve wheel on left
    wheel = draw_ellipse_mask(w, h, 42.0, 56.0, 22.0, 22.0)
    c = over(c, add_drop_shadow(shade_mask_3d(wheel, MAHOG_MID, bevel_blur=4.0, spec_strength=0.48), 2, 4, 4, 0.36))
    w_hub = draw_ellipse_mask(w, h, 42.0, 56.0, 8.5, 8.5)
    c = over(c, shade_mask_3d(w_hub, BRASS_BRIGHT, bevel_blur=2.0, metallic=0.92, spec_strength=0.96))

    # Brass pressure gauge on upper right of manifold
    gx, gy = 122.0, 56.0
    g_bez = draw_ellipse_mask(w, h, gx, gy, 28.0, 28.0)
    g_face = draw_ellipse_mask(w, h, gx, gy, 21.5, 21.5)
    c = over(c, add_drop_shadow(shade_mask_3d(g_bez, BRASS_BRIGHT, bevel_blur=3.5, metallic=0.90, spec_strength=0.95), 2, 4, 5, 0.36))
    c = over(c, make_rgba(hex_rgb("#F7EDD8"), g_face))
    # Tiny gauge ticks & crimson needle
    for ti in range(9):
        ang = math.radians(-210 + ti * 30)
        p0 = (gx + math.cos(ang) * 14, gy + math.sin(ang) * 14)
        p1 = (gx + math.cos(ang) * 18, gy + math.sin(ang) * 18)
        c = over(c, make_rgba(hex_rgb("#3C2818"), draw_capsule_mask(w, h, p0, p1, 0.9)))
    ndl = draw_capsule_mask(w, h, (gx, gy), (gx + 13, gy - 11), 1.6, 0.8)
    c = over(c, make_rgba(hex_rgb("#B8241C"), ndl))
    c = over(c, make_rgba(BRASS_DARK, draw_ellipse_mask(w, h, gx, gy, 3.2, 3.2)))

    # 4. Soft painterly curling white steam wisps rising from pitcher & wand!
    steam = render_steam_wisps(
        w, h,
        [(122, 152, 86, 0.4), (138, 150, 96, 2.2), (112, 158, 66, 4.1)],
        opacity=0.42,
    )
    c = over(c, steam)
    return c


def gen_prop_pastry_case() -> np.ndarray:
    """
    380x300 RGBA: Elegant glass dome cloche & brass-trimmed wooden pastry display
    stand filled with golden croissants, cinnamon rolls, and lemon cake slices!
    """
    w, h = 380, 300
    c = np.zeros((h, w, 4), dtype=np.float32)
    cx = 190.0

    # 1. Turned Walnut Pedestal Stand + Brass-Trimmed Platter Base (y: 212 .. 282)
    wood_a = woodgrain_rgb(h, w, OAK_DARK, MAHOG_MID, OAK_WARM, seed=960, scale_y=0.14)
    pedestal = render_lathe_vessel(
        w, h, cx, 224.0, 276.0,
        [(0.0, 72), (0.28, 36), (0.62, 42), (0.86, 86), (1.0, 92)],
        tilt_ratio=0.18, albedo_map=wood_a, spec_strength=0.45, shininess=38.0, open_top=False,
    )
    c = over(c, add_contact_ellipse_shadow(pedestal, cx, 282, 108, 15, opacity=0.46, blur=9.0))

    # Wide walnut platter with brass trim rim
    platter = render_saucer(
        w, h, cx, 218.0, 156.0, 34.0,
        albedo=MAHOG_WARM * 0.92, trim_col=BRASS_BRIGHT, spec_strength=0.52,
    )
    c = over(c, platter)

    # 2. Delicious Painterly Pastries arranged neatly on the stand (reusing game's realistic pastry art!)
    # Left: Glazed Cinnamon Roll; Right: Frosted Lemon Cake Slice; Center-Front: Golden Flaky Croissant!
    p_cinn = gen_ico_cinnamon_bun()
    p_cake = gen_ico_lemon_cake()
    p_crois = gen_ico_pastry()

    c = paste_rgba_scaled(c, p_cinn, cx - 64.0, 188.0, 106, 106)
    c = paste_rgba_scaled(c, p_cake, cx + 66.0, 184.0, 106, 106)
    c = paste_rgba_scaled(c, p_crois, cx - 2.0, 198.0, 128, 128)

    # 3. Elegant Refractive Glass Dome Cloche covering all the pastries! (y: 44 .. 220)
    # Smooth hemispherical bell dome profile
    dome_prof = []
    for k in range(15):
        t = k / 14.0
        # t=0 apex (r=12) -> spherical dome -> vertical lower wall (r=136)
        if t < 0.65:
            u = t / 0.65
            rad = 12.0 + 124.0 * math.sin(u * math.pi * 0.5)
        else:
            rad = 136.0
        dome_prof.append((t, rad))

    cloche = render_glass_vessel(
        w, h, cx, 50.0, 214.0, dome_prof,
        tilt_ratio=0.19,
        glass_tint=hex_rgb("#E8F3F8"), wall_opacity=0.22,
        liquid_level=None, glass_base_thickness=0.0,
        open_top=False, rim_highlight=0.0,
    )
    c = over(c, cloche)

    # Crisp glass bottom rim ring resting on the wooden platter
    x, y = make_grid(w, h)
    d_rim = np.hypot((x - cx) / 136.0, (y - 214.0) / 26.0)
    rim_glint = np.exp(-((d_rim - 0.99) / 0.028) ** 2) * smoothstep(206.0, 224.0, y)
    c = over(c, make_rgba(hex_rgb("#FFFDF8"), rim_glint * 0.72))

    # Gleaming Antique Brass Finial Knob on top of glass cloche
    fin_stem = render_lathe_vessel(
        w, h, cx, 36.0, 54.0,
        [(0.0, 8), (0.5, 6), (1.0, 16)],
        tilt_ratio=0.22, albedo=BRASS_BASE, metallic=0.90, spec_strength=0.94, open_top=False,
    )
    fin_ball = draw_ellipse_mask(w, h, cx, 32.0, 15.0, 15.0)
    c = over(c, fin_stem)
    c = over(c, shade_mask_3d(fin_ball, BRASS_BRIGHT, bevel_blur=4.5, metallic=0.92, spec_strength=0.96, shininess=78.0))
    return c


def _render_single_bar_stool(
    w: int, h: int, cx: float, y_seat: float, y_floor: float, scale: float = 1.0, seed: int = 1
) -> np.ndarray:
    """Reusable high-craft vintage walnut & tufted cognac-leather bar stool with brass footrest ring."""
    c = np.zeros((h, w, 4), dtype=np.float32)
    x, y = make_grid(w, h)
    sw = 62.0 * scale  # seat half-width
    sh = 18.0 * scale
    leg_h = y_floor - y_seat

    # Ground contact shadow
    c = add_contact_ellipse_shadow(c, cx, y_floor + 3 * scale, sw * 1.12, 11 * scale, opacity=0.42, blur=7.0)

    # 1. Back two walnut legs (slightly darker for depth)
    wood_leg = woodgrain_rgb(h, w, MAHOG_DARK, MAHOG_MID, OAK_WARM * 0.85, seed=seed, scale_y=0.14, vertical=True)
    for sgn in (-1, 1):
        p0 = (cx + sgn * sw * 0.44, y_seat + 16 * scale)
        p1 = (cx + sgn * sw * 0.62, y_floor - 8 * scale)
        lm = draw_capsule_mask(w, h, p0, p1, 6.2 * scale, 4.6 * scale)
        c = over(c, shade_mask_3d(lm, wood_leg * 0.72, bevel_blur=2.5, spec_strength=0.32))

    # Back half of circular gleaming brass footrest ring
    y_ring = y_seat + leg_h * 0.68
    rx_ring = sw * 0.76
    ry_ring = 13.0 * scale
    d_r = np.hypot((x - cx) / rx_ring, (y - y_ring) / ry_ring)
    ring_band = np.exp(-((d_r - 1.0) / (4.8 * scale / rx_ring)) ** 2)
    back_ring = ring_band * smoothstep(y_ring + 2, y_ring - 2, y)
    c = over(c, shade_mask_3d(back_ring, BRASS_DARK * 1.15, bevel_blur=1.8, metallic=0.88, spec_strength=0.90))

    # 2. Front two tapered walnut legs with brass ferrule caps at feet!
    for sgn in (-1, 1):
        p0 = (cx + sgn * sw * 0.62, y_seat + 18 * scale)
        p1 = (cx + sgn * sw * 0.80, y_floor)
        lm = draw_capsule_mask(w, h, p0, p1, 7.2 * scale, 5.2 * scale)
        c = over(c, shade_mask_3d(lm, wood_leg, bevel_blur=2.8, spec_strength=0.42, shininess=38.0))
        # Brass foot ferrule
        f0 = (cx + sgn * sw * 0.77, y_floor - 16 * scale)
        fm = draw_capsule_mask(w, h, f0, p1, 5.8 * scale, 5.4 * scale)
        c = over(c, shade_mask_3d(fm, BRASS_BRIGHT, bevel_blur=2.0, metallic=0.92, spec_strength=0.95))

    # Front half of gleaming brass footrest ring (passes in front of front legs!)
    front_ring = ring_band * smoothstep(y_ring - 2, y_ring + 2, y)
    c = over(c, shade_mask_3d(front_ring, BRASS_BRIGHT, bevel_blur=2.2, metallic=0.92, spec_strength=0.96, shininess=76.0))

    # 3. Turned Walnut Under-Seat Apron Ring
    apron = render_lathe_vessel(
        w, h, cx, y_seat + 10 * scale, y_seat + 30 * scale,
        [(0.0, sw * 0.96), (0.5, sw * 0.92), (1.0, sw * 0.84)],
        tilt_ratio=0.28, albedo=MAHOG_MID, spec_strength=0.42, open_top=False,
    )
    c = over(c, apron)

    # 4. Plump Tufted Cognac-Leather Cushion Seat + Brass Nailhead Studs!
    seat_side = render_lathe_vessel(
        w, h, cx, y_seat - 8 * scale, y_seat + 18 * scale,
        [(0.0, sw * 0.98), (0.35, sw * 1.05), (0.8, sw * 1.03), (1.0, sw * 0.96)],
        tilt_ratio=0.30, albedo=LEATHER_MID, spec_strength=0.52, shininess=38.0, open_top=False,
    )
    c = over(c, seat_side)

    # Top tufted cushion pillow with leather grain & recessed button dimple
    dx = (x - cx) / (sw * 1.02)
    dy = (y - (y_seat - 8 * scale)) / (sh * 1.15)
    d = np.hypot(dx, dy)
    top_m = smoothstep(1.03, 0.95, d)
    dome = np.sqrt(np.maximum(0.0, 1.0 - np.minimum(d, 1.0) ** 2))
    # Subtle 6-fold radial tufting creases converging into center brass button!
    ang = np.arctan2(dy, dx)
    tuft = 0.08 * np.cos(ang * 6.0) * smoothstep(0.12, 0.72, d) * smoothstep(1.0, 0.75, d)
    dimple = np.exp(-((d / 0.24) ** 2)) * 0.42
    ln = fbm_noise(h, w, seed=seed + 10, octaves=(16, 42))
    ht = clamp01(dome + tuft - dimple) * top_m
    gy, gx = np.gradient(ht * 24.0 * scale + ln * 1.2)
    nx, ny, nz = norm3(-gx, -gy, np.ones_like(gx))
    l_alb = lerp(LEATHER_DARK, LEATHER_MID, smoothstep(0.0, 0.55, ht * 0.8 + ln * 0.25))
    l_alb = lerp(l_alb, LEATHER_LIGHT, smoothstep(0.55, 1.0, ht) * 0.85)
    l_col = shade_blinn_phong(l_alb, nx, ny, nz, ambient=0.22, spec_strength=0.58, shininess=36.0, fresnel_strength=0.25)
    c = over(c, make_rgba(l_col, top_m))

    # Center tufted cognac/brass button
    btn = draw_ellipse_mask(w, h, cx, y_seat - 8 * scale, 6.2 * scale, 3.6 * scale)
    c = over(c, shade_mask_3d(btn, BRASS_BRIGHT, bevel_blur=1.8, metallic=0.88, spec_strength=0.95))

    # Row of gleaming brass nailhead studs wrapping around front lower cushion seam!
    for si in range(9):
        u = -0.88 + si * (1.76 / 8.0)
        sx = cx + u * sw * 0.98
        sy = y_seat + 11 * scale + math.sqrt(max(0.0, 1.0 - u * u)) * (sh * 0.92)
        stud = draw_ellipse_mask(w, h, sx, sy, 3.1 * scale, 2.8 * scale)
        c = over(c, shade_mask_3d(stud, BRASS_BRIGHT, bevel_blur=1.2, metallic=0.92, spec_strength=0.96))

    return c


def gen_prop_bar_stools() -> np.ndarray:
    """520x260 RGBA: Pair of vintage walnut & tufted cognac-leather bar stools with brass footrest rings."""
    w, h = 520, 260
    c = np.zeros((h, w, 4), dtype=np.float32)
    c = over(c, _render_single_bar_stool(w, h, 148.0, 56.0, 236.0, scale=1.08, seed=970))
    c = over(c, _render_single_bar_stool(w, h, 372.0, 56.0, 236.0, scale=1.08, seed=975))
    return c


def _render_bistro_table_with_lamp(
    w: int, h: int, cx: float, y_top: float, y_floor: float, scale: float = 1.0, with_chairs: bool = True, seed: int = 1
) -> np.ndarray:
    """Reusable cozy round oak bistro cafe table with flickering brass candle lamp & optional bentwood chairs."""
    c = np.zeros((h, w, 4), dtype=np.float32)
    wood_oak = woodgrain_rgb(h, w, OAK_DARK, OAK_MID, OAK_WARM, seed=seed, scale_y=0.14)

    # Optional flanking vintage wooden bistro chairs behind left/right of table
    if with_chairs:
        for sgn in (-1, 1):
            chx = cx + sgn * 76.0 * scale
            chy_seat = y_top + 38.0 * scale
            # Curved bentwood backrest loop
            back_pts = [
                (chx - sgn * 12 * scale, chy_seat - 2 * scale, 4.0 * scale),
                (chx + sgn * 24 * scale, chy_seat - 44 * scale, 4.0 * scale),
                (chx + sgn * 20 * scale, chy_seat - 76 * scale, 3.8 * scale),
                (chx - sgn * 4 * scale, chy_seat - 72 * scale, 3.6 * scale),
                (chx - sgn * 16 * scale, chy_seat - 36 * scale, 3.6 * scale),
            ]
            bm = draw_spline_ribbon_mask(w, h, back_pts)
            c = over(c, shade_mask_3d(bm, MAHOG_MID * 0.95, bevel_blur=2.0, spec_strength=0.40))
            # Chair legs
            for lx_off in [-18, 18]:
                lm = draw_capsule_mask(
                    w, h,
                    (chx + lx_off * scale, chy_seat + 4 * scale),
                    (chx + (lx_off * 1.15) * scale, y_floor - 4 * scale),
                    3.4 * scale, 2.8 * scale,
                )
                c = over(c, shade_mask_3d(lm, MAHOG_DARK * 1.25, bevel_blur=1.6, spec_strength=0.35))
            # Round chair seat
            seat = render_saucer(w, h, chx, chy_seat, 26.0 * scale, 8.5 * scale, albedo=MAHOG_WARM * 0.85, spec_strength=0.40)
            c = over(c, seat)

    # Cast-iron / dark-brass pedestal base & tripod claw feet
    c = add_contact_ellipse_shadow(c, cx, y_floor + 4 * scale, 64 * scale, 12 * scale, opacity=0.44, blur=8.0)
    ped = render_lathe_vessel(
        w, h, cx, y_top + 14 * scale, y_floor,
        [(0.0, 14 * scale), (0.14, 10 * scale), (0.72, 11 * scale), (0.86, 28 * scale), (1.0, 44 * scale)],
        tilt_ratio=0.22, albedo=hex_rgb("#262220"), metallic=0.72, spec_strength=0.72, shininess=52.0, open_top=False,
    )
    c = over(c, ped)

    # Round warm oak bistro tabletop with gleaming brass gallery edge rim!
    rx_t = 68.0 * scale
    ry_t = 21.0 * scale
    # Brass rim side skirt
    rim_side = render_lathe_vessel(
        w, h, cx, y_top, y_top + 11 * scale,
        [(0.0, rx_t), (0.5, rx_t + 1.5 * scale), (1.0, rx_t)],
        tilt_ratio=ry_t / max(rx_t, 1.0), albedo=BRASS_BASE, metallic=0.88, spec_strength=0.92, open_top=False,
    )
    c = over(c, rim_side)
    # Warm oak grain oval tabletop
    top_m = draw_ellipse_mask(w, h, cx, y_top, rx_t - 2.5 * scale, ry_t - 1.5 * scale)
    c = over(c, shade_mask_3d(top_m, wood_oak, bevel_blur=3.0, height_scale=0.9, spec_strength=0.46, shininess=42.0))

    # Warm flickering tabletop brass candle lamp (center of table!)
    ly_base = y_top - 2.0 * scale
    # Warm golden candlelight pool reflecting on oak tabletop!
    c = add_glow(c, cx, ly_base - 30 * scale, 74 * scale, 62 * scale, hex_rgb("#FFA832"), strength=0.34, power=2.3)
    c = add_glow(c, cx, ly_base - 30 * scale, 34 * scale, 34 * scale, hex_rgb("#FFE082"), strength=0.62, power=1.9)

    # Turned brass candle holder pedestal
    holder = render_lathe_vessel(
        w, h, cx, ly_base - 14 * scale, ly_base + 4 * scale,
        [(0.0, 12 * scale), (0.35, 8 * scale), (0.75, 16 * scale), (1.0, 18 * scale)],
        tilt_ratio=0.26, albedo=BRASS_BRIGHT, metallic=0.90, spec_strength=0.95, open_top=False,
    )
    c = over(c, holder)
    # Cream wax pillar candle + bright teardrop flame
    wax = render_lathe_vessel(
        w, h, cx, ly_base - 32 * scale, ly_base - 12 * scale,
        [(0.0, 6.5 * scale), (1.0, 7.0 * scale)],
        tilt_ratio=0.24, albedo=hex_rgb("#F4E8CF"), spec_strength=0.32, open_top=False,
    )
    c = over(c, wax)
    # Glowing teardrop candle flame
    x, y = make_grid(w, h)
    fy = ly_base - 40 * scale
    fl_d = np.hypot((x - cx) / (4.5 * scale), (y - fy) / (8.5 * scale))
    fl_a = smoothstep(1.05, 0.15, fl_d)
    fl_col = lerp(hex_rgb("#FF8818"), hex_rgb("#FFFDF0"), smoothstep(0.95, 0.2, fl_d))
    c = over(c, make_rgba(fl_col, fl_a))

    # Curved clear glass hurricane chimney around candle
    chimney = render_glass_vessel(
        w, h, cx, ly_base - 52 * scale, ly_base - 12 * scale,
        [(0.0, 11 * scale), (0.25, 14 * scale), (0.65, 15 * scale), (1.0, 11 * scale)],
        tilt_ratio=0.24, glass_tint=hex_rgb("#FFF0D4"), wall_opacity=0.22,
        liquid_level=None, glass_base_thickness=0.0, open_top=True, rim_highlight=0.85,
    )
    c = over(c, chimney)
    return c


def gen_prop_cafe_tables() -> np.ndarray:
    """520x320 RGBA: Cozy round oak bistro cafe tables with flickering brass candle lamps & wooden chairs."""
    w, h = 520, 320
    c = np.zeros((h, w, 4), dtype=np.float32)
    c = over(c, _render_bistro_table_with_lamp(w, h, 144.0, 168.0, 294.0, scale=1.08, with_chairs=True, seed=980))
    c = over(c, _render_bistro_table_with_lamp(w, h, 376.0, 168.0, 294.0, scale=1.08, with_chairs=True, seed=985))
    return c


def gen_prop_bookshelf() -> np.ndarray:
    """
    300x360 RGBA: Wall-mounted warm oak bookshelf holding colorful vintage books,
    rolled newspapers tied with twine, and a small antique brass bookend!
    """
    w, h = 300, 360
    c = np.zeros((h, w, 4), dtype=np.float32)
    wood_s = woodgrain_rgb(h, w, OAK_DARK, OAK_MID, OAK_WARM, seed=990, scale_y=0.14)

    def draw_shelf_plank(y_plank: float):
        nonlocal c
        # Ornate scrolled brass wall brackets underneath each end of shelf
        for bx, sgn in [(50.0, 1.0), (250.0, -1.0)]:
            br_v = draw_capsule_mask(w, h, (bx, y_plank + 12), (bx, y_plank + 48), 4.2)
            br_c = draw_spline_ribbon_mask(w, h, [
                (bx, y_plank + 42, 3.6), (bx + sgn * 16, y_plank + 28, 3.2), (bx + sgn * 32, y_plank + 14, 3.4),
            ])
            br_m = np.maximum(br_v, br_c)
            c = over(c, add_drop_shadow(
                shade_mask_3d(br_m, BRASS_BASE, bevel_blur=2.0, metallic=0.88, spec_strength=0.92),
                2, 4, 4, 0.36,
            ))
        # Thick warm oak shelf plank with beveled front edge
        plank = draw_rounded_rect_mask(w, h, 20.0, y_plank, 280.0, y_plank + 20.0, 4.0)
        c = over(c, add_drop_shadow(
            shade_mask_3d(plank, wood_s, bevel_blur=3.5, height_scale=1.6, spec_strength=0.42, shininess=38.0),
            0, 6, 7, 0.42,
        ))

    def draw_book(x0: float, y_base: float, bw: float, bh: float, col_hex: str, tilt_deg: float = 0.0, gold_bands: bool = True):
        nonlocal c
        cx_b = x0 + bw * 0.5
        cy_b = y_base - bh * 0.5
        th = math.radians(tilt_deg)
        x, y = make_grid(w, h)
        dx, dy = x - cx_b, y - cy_b
        ux = dx * math.cos(th) + dy * math.sin(th)
        uy = -dx * math.sin(th) + dy * math.cos(th)
        bm = smoothstep(bw * 0.5 + 1.0, bw * 0.5 - 1.0, np.abs(ux)) * smoothstep(bh * 0.5 + 1.0, bh * 0.5 - 1.0, np.abs(uy))
        # Slight rounded spine shading across ux
        nx_sp = np.clip(ux / max(bw * 0.5, 1.0), -1.0, 1.0)
        nz_sp = np.sqrt(np.maximum(0.08, 1.0 - nx_sp * nx_sp))
        alb = hex_rgb(col_hex)
        if gold_bands:
            b1 = np.exp(-((uy + bh * 0.32) / 2.2) ** 2)
            b2 = np.exp(-((uy - bh * 0.32) / 2.2) ** 2)
            b3 = np.exp(-((uy + bh * 0.22) / 1.4) ** 2)
            gold = clamp01(b1 + b2 + b3 * 0.7)
            alb = lerp(alb[None, None, :], BRASS_BRIGHT[None, None, :], gold[..., None] * 0.88)
        col = shade_blinn_phong(alb, nx_sp, np.zeros_like(nx_sp), nz_sp, ambient=0.22, spec_strength=0.35, shininess=28.0)
        c = over(c, make_rgba(col, bm))

    # --- Top Shelf (y = 152) ---
    draw_shelf_plank(152.0)
    # Row of cozy vintage hardcover books on left/center of top shelf
    top_books = [
        (36, 22, 96, "#7A1F28", 0.0),
        (59, 18, 84, "#244D3A", 0.0),
        (78, 25, 102, "#1E3454", 0.0),
        (104, 19, 88, "#B4742A", 0.0),
        (124, 22, 94, "#5E2B3E", 0.0),
        (148, 20, 82, "#C8B692", -12.0),  # charming slightly leaning cream volume!
    ]
    for bx, bw, bh, bcol, btilt in top_books:
        draw_book(bx, 152.0, bw, bh, bcol, btilt)

    # Small antique brass owl/arch bookend holding books on right of top shelf!
    be_x = 186.0
    be_base = draw_rounded_rect_mask(w, h, be_x - 10, 144, be_x + 28, 153, 2.0)
    be_arch = draw_poly_mask(w, h, [(be_x - 4, 148), (be_x - 4, 96), (be_x + 12, 86), (be_x + 24, 102), (be_x + 24, 148)], aa_blur=1.2)
    c = over(c, shade_mask_3d(np.maximum(be_base, be_arch), BRASS_BASE * 1.05, bevel_blur=3.0, metallic=0.90, spec_strength=0.95, shininess=74.0))

    # Two rolled vintage newspapers tied with twine resting on far right of top shelf!
    for nx_r, ny_r in [(238.0, 140.0), (248.0, 126.0)]:
        roll = draw_rounded_rect_mask(w, h, nx_r - 24, ny_r - 9, nx_r + 24, ny_r + 9, 8.0)
        paper_n = fbm_noise(h, w, seed=992, octaves=(18, 48))
        p_alb = lerp(hex_rgb("#D6C6A6"), hex_rgb("#EFE4CC"), paper_n)
        c = over(c, shade_mask_3d(roll, p_alb, bevel_blur=2.5, spec_strength=0.22))
        # Spiral rolled newsprint end
        end = draw_ellipse_mask(w, h, nx_r - 22, ny_r, 6.0, 8.5)
        c = over(c, make_rgba(hex_rgb("#9E8E72"), end))
        # Reddish-brown twine ribbon around middle
        twine = draw_capsule_mask(w, h, (nx_r, ny_r - 9), (nx_r, ny_r + 9), 2.2)
        c = over(c, make_rgba(hex_rgb("#8C3E22"), twine))

    # --- Bottom Shelf (y = 296) ---
    draw_shelf_plank(296.0)
    # Horizontal stacked vintage books on left side of bottom shelf
    for sy_b, bw_s, bh_s, col_h in [
        (296.0, 92.0, 22.0, "#2E4C3E"),
        (274.0, 84.0, 19.0, "#8A2B26"),
        (255.0, 74.0, 18.0, "#C48A34"),
    ]:
        bm = draw_rounded_rect_mask(w, h, 34.0, sy_b - bh_s, 34.0 + bw_s, sy_b, 3.0)
        c = over(c, shade_mask_3d(bm, hex_rgb(col_h), bevel_blur=2.5, spec_strength=0.35))
        # Cream page block visible slightly
        pg = draw_rounded_rect_mask(w, h, 38.0, sy_b - bh_s + 4, 30.0 + bw_s, sy_b - 4, 1.5)
        c = over(c, make_rgba(hex_rgb("#EFE2C4"), pg * 0.25))

    # Upright vintage books on right half of bottom shelf
    bot_books = [
        (146, 22, 92, "#24344C", 8.0),
        (170, 20, 98, "#6E2228", 0.0),
        (191, 24, 88, "#3B5936", 0.0),
        (216, 18, 94, "#A66A28", 0.0),
        (235, 23, 86, "#4C2E46", 0.0),
    ]
    for bx, bw, bh, bcol, btilt in bot_books:
        draw_book(bx, 296.0, bw, bh, bcol, btilt)

    return c


def gen_prop_heater_lamp() -> np.ndarray:
    """
    240x380 RGBA: Vintage brass & glowing ember-amber cafe patio/counter warmer
    lamp radiating cozy warm ember light!
    """
    w, h = 240, 380
    c = np.zeros((h, w, 4), dtype=np.float32)
    cx = 120.0
    x, y = make_grid(w, h)

    # 1. Rich Multi-Layered Warm Cozy Ember Light Aura behind the lamp!
    c = add_glow(c, cx, 146.0, 114.0, 112.0, hex_rgb("#FF6E1A"), strength=0.38, power=2.3)
    c = add_glow(c, cx, 146.0, 68.0, 68.0, hex_rgb("#FFAE32"), strength=0.62, power=1.9)

    # 2. Turned Antique Brass Pedestal Base & Fluted Column (y: 192 .. 354)
    stand = render_lathe_vessel(
        w, h, cx, 192.0, 352.0,
        [(0.0, 34), (0.08, 38), (0.16, 22), (0.28, 12), (0.72, 14), (0.82, 26), (0.92, 54), (1.0, 60)],
        tilt_ratio=0.22, albedo=BRASS_BASE, metallic=0.90, spec_strength=0.95, shininess=76.0, open_top=False,
    )
    c = over(c, add_contact_ellipse_shadow(stand, cx, 360, 64, 13, opacity=0.46, blur=8.0))

    # 3. Glowing Radiant Ember Heating Core + Quartz Cylinder (y: 102 .. 196)
    core_m = draw_rounded_rect_mask(w, h, cx - 32, 104, cx + 32, 194, 12.0)
    # Glowing heated nichrome coils / glowing amber ceramic mantle!
    coils = 0.5 + 0.5 * np.sin(y * 0.72)
    d_core = np.hypot((x - cx) / 34.0, (y - 148.0) / 48.0)
    heat = clamp01(1.0 - d_core * 0.65 + coils * 0.25)
    ember_col = lerp(hex_rgb("#D83B0E"), hex_rgb("#FFAE2A"), smoothstep(0.15, 0.70, heat))
    ember_col = lerp(ember_col, hex_rgb("#FFF8CC"), smoothstep(0.72, 1.0, heat))
    c = over(c, make_rgba(ember_col, core_m * 0.96))

    # Protective dark-brass wire mesh lantern cage bars around ember core
    cage_m = np.zeros((h, w), dtype=np.float32)
    for bx in [cx - 34, cx - 18, cx, cx + 18, cx + 34]:
        cage_m = np.maximum(cage_m, draw_capsule_mask(w, h, (bx, 98), (bx, 196), 2.1))
    for by in [124.0, 150.0, 174.0]:
        cage_m = np.maximum(cage_m, draw_capsule_mask(w, h, (cx - 36, by), (cx + 36, by), 1.8))
    c = over(c, shade_mask_3d(cage_m, BRASS_DARK * 1.15, bevel_blur=1.4, metallic=0.88, spec_strength=0.90))

    # 4. Flared Vintage Brass Reflector Dome Hood & Top Finial (y: 28 .. 106)
    # Warm golden glowing underside of dome reflector
    under_d = draw_ellipse_mask(w, h, cx, 102.0, 82.0, 18.0)
    u_glow = clamp01(1.0 - np.hypot((x - cx) / 82.0, (y - 102.0) / 18.0))
    c = over(c, make_rgba(lerp(hex_rgb("#C9681A"), hex_rgb("#FFE58C"), u_glow), under_d))

    hood = render_lathe_vessel(
        w, h, cx, 42.0, 100.0,
        [(0.0, 14), (0.18, 32), (0.55, 62), (0.88, 82), (1.0, 86)],
        tilt_ratio=0.18, albedo=BRASS_BASE * 1.04, metallic=0.90, spec_strength=0.96, shininess=78.0, open_top=False,
    )
    c = over(c, hood)
    # Top finial ring & orb
    fin = draw_ellipse_mask(w, h, cx, 32.0, 11.0, 11.0)
    c = over(c, shade_mask_3d(fin, BRASS_BRIGHT, bevel_blur=3.0, metallic=0.92, spec_strength=0.96))

    # Extra soft foreground ember bloom glaze right over the center bars
    c = add_glow(c, cx, 148.0, 44.0, 44.0, hex_rgb("#FFC452"), strength=0.34, power=2.0)
    return c


def gen_prop_chalkboard_menu() -> np.ndarray:
    """
    300x360 RGBA: Ornate wood-framed chalkboard hanging on brass chains with cozy
    chalk lettering 'МЕНЮ НОЧИ', decorative flourishes, menu items & sketched steaming cup!
    """
    w, h = 300, 360
    c = np.zeros((h, w, 4), dtype=np.float32)
    cx = 150.0

    # 1. Brass wall hook & twin angled brass hanging chains (y: 12 .. 78)
    hook = draw_ellipse_mask(w, h, cx, 20.0, 9.0, 9.0)
    c = over(c, shade_mask_3d(hook, BRASS_BRIGHT, bevel_blur=2.5, metallic=0.90, spec_strength=0.95))
    for ex in [64.0, 236.0]:
        # Chain links along segment from (cx, 22) to (ex, 76)
        n_links = 11
        for li in range(n_links):
            t0 = li / float(n_links)
            t1 = (li + 0.85) / float(n_links)
            p0 = (cx + (ex - cx) * t0, 22.0 + (76.0 - 22.0) * t0)
            p1 = (cx + (ex - cx) * t1, 22.0 + (76.0 - 22.0) * t1)
            lm = draw_capsule_mask(w, h, p0, p1, 2.4)
            c = over(c, shade_mask_3d(lm, BRASS_BASE * (1.1 if li % 2 == 0 else 0.88), bevel_blur=1.2, metallic=0.88, spec_strength=0.92))

    # 2. Ornate Warm Oak Wood Frame (x: 24..276, y: 74..342)
    wood_f = woodgrain_rgb(h, w, OAK_DARK, OAK_MID, OAK_WARM, seed=995, scale_y=0.14)
    frame_out = draw_rounded_rect_mask(w, h, 24.0, 74.0, 276.0, 342.0, 14.0)
    frame_in = draw_rounded_rect_mask(w, h, 42.0, 92.0, 258.0, 324.0, 6.0)
    frame_m = clamp01(frame_out - frame_in * 0.96)
    c = over(c, add_drop_shadow(
        shade_mask_3d(frame_out, wood_f, bevel_blur=5.0, height_scale=2.0, spec_strength=0.45, shininess=38.0),
        3, 7, 8, 0.42,
    ))
    # Brass corner brackets on all 4 wooden frame corners
    for bx, by in [(34, 84), (266, 84), (34, 332), (266, 332)]:
        stud = draw_ellipse_mask(w, h, bx, by, 5.5, 5.5)
        c = over(c, shade_mask_3d(stud, BRASS_BRIGHT, bevel_blur=1.8, metallic=0.92, spec_strength=0.96))

    # 3. Matte Dusty Dark-Slate Chalkboard Surface inside Frame
    slate_n = fbm_noise(h, w, seed=996, octaves=(10, 28, 72))
    dust_n = fbm_noise(h, w, seed=997, octaves=(6, 16))
    slate_col = lerp(hex_rgb("#1B2120"), hex_rgb("#2C3533"), slate_n * 0.65 + dust_n * 0.35)
    # Soft inner frame shadow around edges of chalkboard
    x, y = make_grid(w, h)
    d_in = np.minimum(np.minimum(x - 42.0, 258.0 - x), np.minimum(y - 92.0, 324.0 - y))
    in_ao = smoothstep(0.0, 14.0, d_in)
    slate_col *= (0.62 + 0.38 * in_ao)[..., None]
    c = over(c, make_rgba(slate_col, frame_in))

    # 4. Cozy Dusty Hand-Chalked Text 'МЕНЮ НОЧИ', Menu Lines & Sketched Steaming Cup!
    chalk_im = Image.new("RGBA", (w * 2, h * 2), (0, 0, 0, 0))
    cd = ImageDraw.Draw(chalk_im)

    # Inner double chalk border line
    cd.rounded_rectangle([96, 198, 504, 634], radius=10, outline=(240, 224, 188, 175), width=3)

    # Title: МЕНЮ / НОЧИ in warm cream-gold serif/handwritten feel
    f_title = load_font(["georgiab.ttf", "cambriab.ttf", "segoeuib.ttf", "arialbd.ttf"], 54)
    f_sub = load_font(["georgiai.ttf", "segoepr.ttf", "georgia.ttf", "arial.ttf"], 28)

    for line, ly, col_t, fnt in [
        ("МЕНЮ", 220, (250, 232, 186, 245), f_title),
        ("НОЧИ", 282, (246, 212, 148, 245), f_title),
    ]:
        bb = cd.textbbox((0, 0), line, font=fnt)
        tw = bb[2] - bb[0]
        cd.text(((w * 2 - tw) // 2 - bb[0], ly - bb[1]), line, fill=col_t, font=fnt)

    # Decorative chalk swirl divider line
    cd.line([(146, 352), (454, 352)], fill=(232, 206, 158, 210), width=3)
    cd.ellipse([290, 344, 310, 360], fill=(244, 216, 152, 220))

    # Cozy nightly specials lines
    for item, ly in [
        ("• Эспрессо", 376),
        ("• Латте", 418),
        ("• Какао", 460),
    ]:
        cd.text((146, ly), item, fill=(238, 234, 222, 220), font=f_sub)

    # Tiny charming chalk-sketched steaming coffee cup at bottom center!
    # Saucer
    cd.arc([230, 586, 370, 616], start=0, end=180, fill=(244, 236, 218, 225), width=4)
    # Cup body
    cd.rounded_rectangle([254, 536, 346, 594], radius=18, outline=(248, 242, 228, 235), width=4)
    # Cup handle
    cd.arc([336, 546, 370, 580], start=-90, end=90, fill=(248, 242, 228, 230), width=4)
    # 3 whimsical wavy chalk steam wisps above cup
    for sx_s in [280, 300, 320]:
        cd.line([(sx_s, 526), (sx_s - 6, 514), (sx_s + 5, 502), (sx_s - 2, 492)], fill=(244, 228, 192, 205), width=3)

    # Downsample chalk overlay & modulate alpha with chalk grain noise for authentic dusty slate look!
    chalk_arr = from_pil(chalk_im.resize((w, h), Image.Resampling.LANCZOS))
    chalk_grain = fbm_noise(h, w, seed=998, octaves=(48, 120))
    chalk_arr[..., 3] *= clamp01(0.72 + 0.42 * chalk_grain) * frame_in
    c = over(c, chalk_arr)
    return c


# ===========================================================================
# SECTION 3: 9 NEW REALISTIC SHOP ICONS (256x256 RGBA, 2x SUPERSAMPLED @ 512)
# ===========================================================================


def gen_ico_upg_stools() -> np.ndarray:
    """256x256 (rendered 512): Single hero tufted cognac-leather & brass bar stool icon."""
    s = 512
    return _render_single_bar_stool(s, s, 256.0, 124.0, 444.0, scale=1.95, seed=1101)


def gen_ico_upg_tables() -> np.ndarray:
    """256x256 (rendered 512): Round oak bistro table with flickering brass candle lamp."""
    s = 512
    return _render_bistro_table_with_lamp(s, s, 256.0, 224.0, 448.0, scale=2.15, with_chairs=False, seed=1102)


def gen_ico_upg_bookshelf() -> np.ndarray:
    """256x256 (rendered 512): Warm wooden shelf with stacked colorful vintage hardcover books."""
    s = 512
    c = np.zeros((s, s, 4), dtype=np.float32)
    wood_s = woodgrain_rgb(s, s, OAK_DARK, OAK_MID, OAK_WARM, seed=1103, scale_y=0.12)

    # Brass brackets underneath shelf
    for bx, sgn in [(106.0, 1.0), (406.0, -1.0)]:
        br_v = draw_capsule_mask(s, s, (bx, 374), (bx, 438), 7.5)
        br_c = draw_spline_ribbon_mask(s, s, [(bx, 428, 6.5), (bx + sgn * 28, 404, 6.0), (bx + sgn * 56, 378, 6.0)])
        c = over(c, add_drop_shadow(
            shade_mask_3d(np.maximum(br_v, br_c), BRASS_BASE, bevel_blur=3.5, metallic=0.88, spec_strength=0.92),
            3, 6, 7, 0.38,
        ))

    # Thick oak shelf ledge
    shelf = draw_rounded_rect_mask(s, s, 48.0, 344.0, 464.0, 384.0, 8.0)
    c = over(c, add_drop_shadow(
        shade_mask_3d(shelf, wood_s, bevel_blur=5.0, height_scale=2.0, spec_strength=0.45, shininess=38.0),
        0, 10, 10, 0.42,
    ))

    # Colorful upright & leaning vintage books resting on the oak shelf!
    x, y = make_grid(s, s)
    books = [
        (84, 52, 224, "#7E1F28", 0.0),
        (138, 46, 202, "#24523E", 0.0),
        (186, 56, 236, "#1E365C", 0.0),
        (244, 48, 210, "#C47D2A", 0.0),
        (294, 52, 222, "#5E2B42", 0.0),
        (360, 48, 200, "#CBB68E", -14.0),
    ]
    for bx, bw, bh, bcol, tilt in books:
        cx_b = bx + bw * 0.5
        cy_b = 344.0 - bh * 0.5
        th = math.radians(tilt)
        dx, dy = x - cx_b, y - cy_b
        ux = dx * math.cos(th) + dy * math.sin(th)
        uy = -dx * math.sin(th) + dy * math.cos(th)
        bm = smoothstep(bw * 0.5 + 1.5, bw * 0.5 - 1.5, np.abs(ux)) * smoothstep(bh * 0.5 + 1.5, bh * 0.5 - 1.5, np.abs(uy))
        nx_sp = np.clip(ux / max(bw * 0.5, 1.0), -1.0, 1.0)
        nz_sp = np.sqrt(np.maximum(0.08, 1.0 - nx_sp * nx_sp))
        b1 = np.exp(-((uy + bh * 0.32) / 4.2) ** 2)
        b2 = np.exp(-((uy - bh * 0.32) / 4.2) ** 2)
        b3 = np.exp(-((uy + bh * 0.22) / 2.8) ** 2)
        gold = clamp01(b1 + b2 + b3 * 0.75)
        alb = lerp(hex_rgb(bcol)[None, None, :], BRASS_BRIGHT[None, None, :], gold[..., None] * 0.90)
        col = shade_blinn_phong(alb, nx_sp, np.zeros_like(nx_sp), nz_sp, ambient=0.22, spec_strength=0.38, shininess=30.0)
        c = over(c, make_rgba(col, bm))

    return add_drop_shadow(c, 0, 8, 12, 0.32)


def gen_ico_upg_heater() -> np.ndarray:
    """256x256 (rendered 512): Glowing vintage brass & ember-amber cafe heater lamp icon."""
    s = 512
    c = np.zeros((s, s, 4), dtype=np.float32)
    # Generate crisp heater at high scale and frame centered inside 512x512
    prop = gen_prop_heater_lamp()
    c = paste_rgba_scaled(c, prop, 256.0, 258.0, 294, 466)
    return c


def gen_ico_upg_chalkboard() -> np.ndarray:
    """256x256 (rendered 512): Mini ornate wooden chalkboard menu icon."""
    s = 512
    c = np.zeros((s, s, 4), dtype=np.float32)
    prop = gen_prop_chalkboard_menu()
    c = paste_rgba_scaled(c, prop, 256.0, 256.0, 386, 464)
    return c


def gen_ico_upg_double_portafilter() -> np.ndarray:
    """
    256x256 (rendered 512): Gleaming dual-spout antique brass espresso portafilter
    with turned walnut handle & dark freshly tamped espresso coffee puck!
    """
    s = 512
    c = np.zeros((s, s, 4), dtype=np.float32)
    x, y = make_grid(s, s)

    # 1. Turned Walnut Ergonomic Handle sweeping from basket toward lower-right!
    h_pts = [
        (254, 244, 16), (318, 286, 20), (382, 330, 26), (442, 370, 29),
    ]
    hm = draw_spline_ribbon_mask(s, s, h_pts)
    wood_h = woodgrain_rgb(s, s, MAHOG_DARK, MAHOG_MID, MAHOG_WARM * 1.12, seed=1110, scale_y=0.14)
    c = over(c, add_drop_shadow(
        shade_mask_3d(hm, wood_h, bevel_blur=8.0, height_scale=2.4, spec_strength=0.58, shininess=48.0),
        4, 12, 12, 0.42,
    ))
    # Brass pommel end-cap on handle & brass ferrule collar connecting to basket
    pom = draw_ellipse_mask(s, s, 448, 374, 22, 24, 34)
    fer = draw_capsule_mask(s, s, (238, 232), (278, 260), 19.0, 16.0)
    c = over(c, shade_mask_3d(pom, BRASS_BRIGHT, bevel_blur=5.0, metallic=0.92, spec_strength=0.96, shininess=78.0))
    c = over(c, shade_mask_3d(fer, BRASS_BASE * 1.05, bevel_blur=4.5, metallic=0.90, spec_strength=0.95, shininess=76.0))

    # 2. Gleaming Dual-Spout Brass Y-Spouts underneath the portafilter head!
    bcx, bcy = 186.0, 198.0
    stem_m = draw_capsule_mask(s, s, (bcx, 268), (bcx, 314), 17.0, 14.0)
    sp_l = draw_spline_ribbon_mask(s, s, [(bcx, 304, 13), (bcx - 38, 320, 11), (bcx - 58, 366, 9)])
    sp_r = draw_spline_ribbon_mask(s, s, [(bcx, 304, 13), (bcx + 38, 320, 11), (bcx + 58, 366, 9)])
    spouts_m = np.maximum(stem_m, np.maximum(sp_l, sp_r))
    c = over(c, add_drop_shadow(
        shade_mask_3d(spouts_m, BRASS_BRIGHT, bevel_blur=5.5, metallic=0.92, spec_strength=0.96, shininess=80.0),
        4, 10, 10, 0.40,
    ))
    # Two glossy espresso droplets gleaming at the tips of the dual spouts!
    for sx_d in [bcx - 58, bcx + 58]:
        drop = draw_ellipse_mask(s, s, sx_d, 386, 8.5, 12.0)
        c = over(c, shade_mask_3d(drop, hex_rgb("#4A210D"), bevel_blur=3.0, spec_strength=0.95, shininess=84.0))

    # 3. Heavy Machined Brass Portafilter Basket Head + Locking Ears!
    # Locking ear tabs on left & back-right
    ear_l = draw_rounded_rect_mask(s, s, bcx - 134, 174, bcx - 86, 206, 8.0)
    c = over(c, shade_mask_3d(ear_l, BRASS_BASE, bevel_blur=3.5, metallic=0.90, spec_strength=0.94))

    basket = render_lathe_vessel(
        s, s, bcx, 162.0, 276.0,
        [(0.0, 104), (0.14, 110), (0.30, 104), (0.80, 92), (1.0, 62)],
        tilt_ratio=0.34, albedo=BRASS_BASE * 1.06,
        metallic=0.92, spec_strength=0.96, shininess=82.0,
        interior_col=hex_rgb("#3C1E10"), rim_thickness=11.0, open_top=True,
    )
    c = over(c, add_drop_shadow(basket, 4, 12, 12, 0.42))

    # 4. Rich Freshly Tamped Espresso Grounds Bed inside the gleaming brass basket!
    d_puck = np.hypot((x - bcx) / 90.0, (y - 166.0) / 30.0)
    puck_m = smoothstep(1.03, 0.94, d_puck)
    gn = fbm_noise(s, s, seed=1112, octaves=(24, 64, 140))
    p_alb = lerp(hex_rgb("#261209"), hex_rgb("#5A2C16"), gn * 0.78 + 0.14)
    c = over(c, shade_mask_3d(puck_m, p_alb, bevel_blur=3.0, height_scale=1.1, spec_strength=0.22))

    return c


def _gen_vinyl_sleeve_icon(theme: str) -> np.ndarray:
    """
    256x256 (rendered 512): Vintage vinyl record sleeve with a gleaming black vinyl
    record peeking out the right side!
      theme='waltz': warm cream/burgundy jazz-waltz sleeve + warm gold center label
      theme='lofi':  cozy midnight-blue rainy-window sleeve + glowing cyan-amber label
    """
    s = 512
    c = np.zeros((s, s, 4), dtype=np.float32)
    x, y = make_grid(s, s)

    # 1. Gleaming Black Vinyl Disc peeking out on the right side (cx=316, cy=258, R=164)
    dcx, dcy, R = 316.0, 258.0, 162.0
    dx, dy = x - dcx, y - dcy
    r = np.hypot(dx, dy)
    ang = np.arctan2(dy, dx)
    disc_m = smoothstep(R + 1.8, R - 1.8, r) * smoothstep(8.0, 10.5, r)
    grooves = 0.5 + 0.5 * np.sin(r * 2.2)
    sheen = np.exp(-((np.sin(ang + 0.70)) / 0.28) ** 2) * smoothstep(64.0, 82.0, r)
    v_col = lerp(hex_rgb("#0F1014"), hex_rgb("#22242E"), grooves * 0.65)
    v_col = clamp01(v_col + sheen[..., None] * hex_rgb("#96A4BC") * 0.35)

    # Center label on peeking disc
    lbl_m = smoothstep(62.0, 59.5, r) * smoothstep(8.0, 10.5, r)
    if theme == "waltz":
        lbl_col = lerp(hex_rgb("#C4741C"), hex_rgb("#FFE082"), clamp01(0.55 - dx / 130.0 - dy / 130.0))
    else:
        lbl_col = lerp(hex_rgb("#227A9E"), hex_rgb("#76E4F7"), clamp01(0.55 - dx / 130.0 - dy / 130.0))
        # Subtle warm amber inner ring on lofi disc label
        ring = np.exp(-((r - 36.0) / 3.2) ** 2)
        lbl_col = lerp(lbl_col, hex_rgb("#FFB84C"), ring * 0.85)
    v_col = lerp(v_col, lbl_col, lbl_m)
    c = over(c, add_drop_shadow(make_rgba(v_col, disc_m), 4, 10, 12, 0.42))

    # 2. Square Cardboard Album Sleeve on the left (x: 42..334, y: 102..414)
    sl_m = draw_rounded_rect_mask(s, s, 42.0, 102.0, 334.0, 414.0, 10.0)
    pap_n = fbm_noise(s, s, seed=1120 if theme == "waltz" else 1121, octaves=(14, 42))

    if theme == "waltz":
        # Classic warm cream & deep burgundy vintage jazz-waltz sleeve with golden arch & music note!
        bg_c = lerp(hex_rgb("#7A1A26"), hex_rgb("#A82C38"), clamp01(1.0 - (y - 102.0) / 312.0) * 0.7 + pap_n * 0.3)
        # Cream vintage inner art frame
        in_f = draw_rounded_rect_mask(s, s, 66.0, 126.0, 310.0, 368.0, 8.0)
        cream = lerp(hex_rgb("#E8D6B4"), hex_rgb("#F7EBD2"), pap_n)
        sl_alb = lerp(bg_c, cream, in_f)
        # Golden decorative arch & warm vinyl-waltz emblem inside sleeve
        arch_d = np.hypot((x - 188.0) / 84.0, (y - 264.0) / 92.0)
        arch_m = smoothstep(1.02, 0.96, arch_d) * smoothstep(336, 330, y)
        sl_alb = lerp(sl_alb, lerp(hex_rgb("#C98628"), hex_rgb("#F2C45A"), clamp01(1.0 - (y - 170) / 170.0)), arch_m * 0.88)
        # Subtle worn sleeve ring-wear crease
        rw = np.exp(-((np.hypot(x - 188.0, y - 258.0) - 122.0) / 8.0) ** 2)
        sl_alb = clamp01(sl_alb + rw[..., None] * 0.08)
        sl_l = shade_mask_3d(sl_m, sl_alb, bevel_blur=4.0, height_scale=1.2, spec_strength=0.25, shininess=24.0)
        c = over(c, add_drop_shadow(sl_l, 8, 10, 12, 0.45))

        # Crisp dark-burgundy musical eighth-note emblem centered in sleeve art!
        nh1 = draw_ellipse_mask(s, s, 164, 294, 22, 16, -24)
        nh2 = draw_ellipse_mask(s, s, 222, 280, 22, 16, -24)
        st1 = draw_capsule_mask(s, s, (182, 290), (182, 206), 6.0)
        st2 = draw_capsule_mask(s, s, (240, 276), (240, 192), 6.0)
        bm = draw_capsule_mask(s, s, (182, 208), (240, 194), 9.0)
        note_m = np.maximum.reduce([nh1, nh2, st1, st2, bm])
        c = over(c, shade_mask_3d(note_m, hex_rgb("#5A141E"), bevel_blur=2.5, spec_strength=0.35))
    else:
        # Cozy Midnight-Blue Rainy-Window Lo-Fi Sleeve with glowing warm window & raindrops!
        bg_c = lerp(hex_rgb("#16243D"), hex_rgb("#27446B"), clamp01(1.0 - (y - 102.0) / 312.0) * 0.75 + pap_n * 0.25)
        # Soft cyan-indigo border frame
        in_f = draw_rounded_rect_mask(s, s, 62.0, 122.0, 314.0, 394.0, 8.0)
        in_f2 = draw_rounded_rect_mask(s, s, 68.0, 128.0, 308.0, 388.0, 6.0)
        sl_alb = lerp(bg_c, hex_rgb("#58B8D8"), clamp01(in_f - in_f2) * 0.65)
        # Cozy glowing amber-lit arched window silhouette inside the blue rain cover!
        win_arch = smoothstep(1.02, 0.96, np.hypot((x - 188.0) / 64.0, (y - 246.0) / 64.0)) * smoothstep(250, 244, y)
        win_rect = draw_rounded_rect_mask(s, s, 124.0, 240.0, 252.0, 336.0, 4.0)
        win_m = np.maximum(win_arch, win_rect)
        w_col = lerp(hex_rgb("#E8882C"), hex_rgb("#FFE596"), clamp01(1.0 - (y - 184.0) / 156.0))
        # Dark window crossbars
        munt = np.maximum(smoothstep(5.0, 2.5, np.abs(x - 188.0)), smoothstep(5.0, 2.5, np.abs(y - 260.0)))
        w_col = lerp(w_col, hex_rgb("#182438"), munt * 0.88)
        sl_alb = lerp(sl_alb, w_col, win_m)
        sl_l = shade_mask_3d(sl_m, sl_alb, bevel_blur=4.0, height_scale=1.2, spec_strength=0.28, shininess=26.0)
        c = over(c, add_drop_shadow(sl_l, 8, 10, 12, 0.45))

        # Soft warm glow + diagonal sparkling blue-cyan rain streaks across sleeve!
        c = add_glow(c, 188.0, 260.0, 92.0, 92.0, hex_rgb("#FFA844"), strength=0.26, power=2.2)
        rng = np.random.default_rng(1125)
        for _ in range(18):
            rx = float(rng.uniform(76, 300))
            ry = float(rng.uniform(136, 360))
            rl = float(rng.uniform(18, 36))
            rm = draw_capsule_mask(s, s, (rx, ry), (rx - rl * 0.32, ry + rl), 1.8, 1.0)
            c = over(c, make_rgba(hex_rgb("#A6ECFF"), rm * 0.72 * sl_m))

    return c


def gen_ico_upg_vinyl_waltz() -> np.ndarray:
    return _gen_vinyl_sleeve_icon("waltz")


def gen_ico_upg_vinyl_lofi() -> np.ndarray:
    return _gen_vinyl_sleeve_icon("lofi")


def gen_ico_kettle_hotwater() -> np.ndarray:
    """
    256x256 (rendered 512): Gleaming copper gooseneck pouring kettle with dark
    walnut ergonomic handle, brass lid knob, rich metallic specular streaks, and
    delicate curling wisps of hot steam for the physical Hot Water tap button!
    """
    s = 512
    c = np.zeros((s, s, 4), dtype=np.float32)

    # 1. Sleek S-Curved Copper Gooseneck Pouring Spout on the left!
    spout_m = draw_spline_ribbon_mask(s, s, [
        (178, 370, 18), (118, 354, 15), (94, 286, 12), (82, 206, 10), (54, 166, 8),
    ])
    c = over(c, add_drop_shadow(
        shade_mask_3d(spout_m, COPPER_BASE * 1.04, bevel_blur=5.0, metallic=0.92, spec_strength=0.96, shininess=82.0),
        3, 8, 8, 0.36,
    ))

    # 2. Ergonomic Dark Walnut & Brass Handle arching on the right!
    h_pts = [
        (322, 224, 13), (398, 226, 14), (434, 280, 15), (416, 364, 14), (350, 386, 12),
    ]
    c = over(c, add_drop_shadow(
        render_handle(s, s, h_pts, MAHOG_MID * 0.95, spec_strength=0.52, shininess=44.0),
        3, 10, 10, 0.40,
    ))

    # 3. Gleaming Tapered Copper Kettle Body (y: 196 .. 412)
    kc_x = 258.0
    br = brushed_noise(s, s, seed=1130, streak=18, axis=1)
    cop_alb = clamp01(COPPER_BASE * (0.94 + 0.14 * br)[..., None])
    body = render_lathe_vessel(
        s, s, kc_x, 198.0, 408.0,
        [(0.0, 74), (0.14, 78), (0.48, 102), (0.86, 120), (0.96, 118), (1.0, 106)],
        tilt_ratio=0.22, albedo_map=cop_alb,
        metallic=0.92, spec_strength=0.98, shininess=84.0,
        fresnel_strength=0.35, fresnel_col=COPPER_LIGHT, open_top=False,
    )
    c = over(c, add_contact_ellipse_shadow(body, kc_x, 424, 126, 24, opacity=0.46, blur=12.0))

    # Perspective-curved decorative brass belly band wrapping cleanly around kettle waist!
    x, y = make_grid(s, s)
    u_k = np.clip((x - kc_x) / 118.0, -1.0, 1.0)
    y_band = 368.0 + 118.0 * 0.22 * np.sqrt(np.maximum(0.0, 1.0 - u_k * u_k))
    band_m = smoothstep(4.2, 1.4, np.abs(y - y_band)) * smoothstep(119.0, 114.0, np.abs(x - kc_x)) * body[..., 3]
    band_shade = 0.65 + 0.55 * np.exp(-((u_k + 0.35) / 0.25) ** 2)
    c = over(c, make_rgba(clamp01(BRASS_BRIGHT * band_shade[..., None]), band_m * 0.72))

    # 4. Domed Copper Lid + Turned Walnut Lid Knob with Brass Collar!
    lid = render_lathe_vessel(
        s, s, kc_x, 166.0, 204.0,
        [(0.0, 28), (0.35, 62), (0.82, 76), (1.0, 74)],
        tilt_ratio=0.22, albedo=COPPER_LIGHT * 0.94,
        metallic=0.92, spec_strength=0.96, shininess=82.0, open_top=False,
    )
    c = over(c, lid)
    knob = render_lathe_vessel(
        s, s, kc_x, 128.0, 170.0,
        [(0.0, 14), (0.32, 24), (0.68, 22), (0.88, 10), (1.0, 14)],
        tilt_ratio=0.24, albedo=MAHOG_WARM * 0.85, spec_strength=0.52, shininess=44.0, open_top=False,
    )
    c = over(c, knob)

    # 5. Delicate Painterly Rising Steam Wisps curling from the gooseneck spout tip!
    steam = render_steam_wisps(
        s, s,
        [(54, 158, 118, 0.3), (72, 150, 102, 2.1), (42, 154, 88, 4.0)],
        opacity=0.52,
    )
    c = over(c, steam)
    return c


# ===========================================================================
# SECTION 4: MANIFESTS, CONTACT SHEET & CLI ENTRYPOINT
# ===========================================================================

PROPS_MANIFEST: list[tuple[str, str, Tuple[int, int], Callable[[], np.ndarray]]] = [
    ("prop_curtains_left.png", "Curtains Left", (320, 760), gen_prop_curtains_left),
    ("prop_curtains_right.png", "Curtains Right", (320, 760), gen_prop_curtains_right),
    ("prop_fairy_lights.png", "Fairy Lights (18)", (1600, 180), gen_prop_fairy_lights),
    ("prop_plants.png", "Windowsill Plants", (360, 300), gen_prop_plants),
    ("prop_neon_sign.png", "Neon КОФЕ 24/7", (420, 160), gen_prop_neon_sign),
    ("prop_vinyl_player.png", "Vinyl Player", (360, 260), gen_prop_vinyl_player),
    ("prop_vinyl_disc.png", "Vinyl Disc", (220, 220), gen_prop_vinyl_disc),
    ("prop_grinder_mk2.png", "Grinder Mk2", (260, 340), gen_prop_grinder_mk2),
    ("prop_steamer_mk2.png", "Steamer Mk2", (220, 300), gen_prop_steamer_mk2),
    ("prop_pastry_case.png", "Pastry Case", (380, 300), gen_prop_pastry_case),
    ("prop_bar_stools.png", "Bar Stools", (520, 260), gen_prop_bar_stools),
    ("prop_cafe_tables.png", "Cafe Tables", (520, 320), gen_prop_cafe_tables),
    ("prop_bookshelf.png", "Oak Bookshelf", (300, 360), gen_prop_bookshelf),
    ("prop_heater_lamp.png", "Heater Lamp", (240, 380), gen_prop_heater_lamp),
    ("prop_chalkboard_menu.png", "Chalkboard Menu", (300, 360), gen_prop_chalkboard_menu),
]

EXTERIOR_MANIFEST: list[tuple[str, str, Tuple[int, int], Callable[[], np.ndarray]]] = [
    ("bg_cafe_interior_frame.png", "Interior Cutout Frame", (1344, 756), gen_bg_cafe_interior_frame),
    ("ext_platform_layer.png", "Platform Layer", (1920, 640), gen_ext_platform_layer),
    ("ext_train_express.png", "Night Express Train", (1800, 280), gen_ext_train_express),
    ("ext_cloud.png", "Drifting Cloud", (512, 220), gen_ext_cloud),
    ("ext_pedestrian_1.png", "Passenger 1 (Suitcase)", (160, 280), lambda: _render_pedestrian(1)),
    ("ext_pedestrian_2.png", "Passenger 2 (Scarf)", (160, 280), lambda: _render_pedestrian(2)),
    ("ext_pedestrian_3.png", "Passenger 3 (Beret)", (160, 280), lambda: _render_pedestrian(3)),
    ("ext_pedestrian_umbrella.png", "Passenger 4 (Umbrella)", (160, 280), lambda: _render_pedestrian(4)),
    ("ext_sunbeam.png", "Dawn Sunbeam", (640, 640), gen_ext_sunbeam),
]

ICONS_MANIFEST: list[tuple[str, str, Callable[[], np.ndarray]]] = [
    ("ico_upg_stools.png", "Bar Stools", gen_ico_upg_stools),
    ("ico_upg_tables.png", "Cafe Tables", gen_ico_upg_tables),
    ("ico_upg_bookshelf.png", "Bookshelf", gen_ico_upg_bookshelf),
    ("ico_upg_heater.png", "Heater Lamp", gen_ico_upg_heater),
    ("ico_upg_chalkboard.png", "Chalkboard", gen_ico_upg_chalkboard),
    ("ico_upg_double_portafilter.png", "Dual Portafilter", gen_ico_upg_double_portafilter),
    ("ico_upg_vinyl_waltz.png", "Vinyl Waltz", gen_ico_upg_vinyl_waltz),
    ("ico_upg_vinyl_lofi.png", "Vinyl Lo-Fi", gen_ico_upg_vinyl_lofi),
    ("ico_kettle_hotwater.png", "Hot Water Kettle", gen_ico_kettle_hotwater),
]


def _fit_contain(im: Image.Image, max_w: int, max_h: int) -> Image.Image:
    scale = min(max_w / max(im.width, 1), max_h / max(im.height, 1))
    nw, nh = max(1, int(round(im.width * scale))), max(1, int(round(im.height * scale)))
    return im.resize((nw, nh), Image.Resampling.LANCZOS)


def build_contact_sheet(sheet_path: Path) -> None:
    """
    Build a comprehensive labeled visual contact sheet showing:
      1. Live Window Composite: bg_cafe_interior_frame.png over a test dawn sky +
         drifting clouds + ext_platform_layer + ext_train_express + 4 pedestrians + ext_sunbeam
         AND a zoomed crop of the center window mullions to verify cutout precision!
      2. All 15 Cafe Props (on subtle dark checkerboard cards so alpha & glows read cleanly)
      3. All 9 New Shop Icons (256x256)
      4. Standalone Exterior Layers strip (platform, train, cloud, 4 pedestrians, sunbeam)
    """
    W, H = 1920, 2720
    sheet = Image.new("RGBA", (W, H), (24, 19, 16, 255))
    d = ImageDraw.Draw(sheet)

    f_hdr = load_font(["segoeuib.ttf", "arialbd.ttf"], 30)
    f_sec = load_font(["segoeuib.ttf", "arialbd.ttf"], 20)
    f_lbl = load_font(["segoeui.ttf", "arial.ttf"], 15)

    d.text((34, 18), "Night Platform Cafe V2 — Animated Window Cutout, Exterior Layers, 15 Cafe Props & 9 Shop Icons", fill=(246, 220, 166, 255), font=f_hdr)

    # --- SECTION 1: LIVE WINDOW COMPOSITE TEST (Dawn Sky + Cloud + Platform + Train + Pedestrians + Sunbeam + Cutout Frame) ---
    d.text((34, 64), "1. Living Window Composite Test (bg_cafe_interior_frame.png cutout over Dawn Sky + Clouds + Platform + Train + Pedestrians + Sunbeam)", fill=(216, 178, 118, 255), font=f_sec)

    comp_w, comp_h = 1344, 756
    # Test cozy rosy-amber dawn sky gradient behind the cutout windows
    cy_g, cx_g = np.mgrid[0:comp_h, 0:comp_w].astype(np.float32)
    ty = clamp01((cy_g - 80.0) / 360.0)
    sky_top = hex_rgb("#1E3156")
    sky_mid = hex_rgb("#7A5272")
    sky_hor = hex_rgb("#F4A460")
    sky_rgb = lerp(sky_top, sky_mid, smoothstep(0.0, 0.55, ty))
    sky_rgb = lerp(sky_rgb, sky_hor, smoothstep(0.45, 1.0, ty))
    # Rising dawn sun glow peeking through left-center window!
    sun_d = np.hypot((cx_g - 660.0) / 210.0, (cy_g - 290.0) / 140.0)
    sky_rgb = clamp01(sky_rgb + np.exp(-(sun_d * sun_d) * 1.4)[..., None] * hex_rgb("#FFE59A") * 0.65)
    comp = to_pil(make_rgba(sky_rgb, np.ones((comp_h, comp_w), dtype=np.float32)))

    # Drifting clouds in upper window panes
    cloud = Image.open(EXTERIOR_DIR / "ext_cloud.png").convert("RGBA")
    comp.alpha_composite(cloud.resize((280, 120), Image.Resampling.LANCZOS), (110, 108))
    comp.alpha_composite(cloud.resize((320, 138), Image.Resampling.LANCZOS), (550, 96))
    comp.alpha_composite(cloud.resize((270, 116), Image.Resampling.LANCZOS), (990, 112))

    # Platform layer aligned to window vista (y=72..448)
    plat = Image.open(EXTERIOR_DIR / "ext_platform_layer.png").convert("RGBA")
    comp.alpha_composite(plat.resize((1344, 448), Image.Resampling.LANCZOS), (0, 20))

    # Express train gliding right through middle & right windows!
    train = Image.open(EXTERIOR_DIR / "ext_train_express.png").convert("RGBA")
    comp.alpha_composite(train.resize((1040, 162), Image.Resampling.LANCZOS), (330, 240))

    # Walking station passengers on the platform!
    for p_idx, (pfname, px) in enumerate([
        ("ext_pedestrian_1.png", 178),
        ("ext_pedestrian_2.png", 316),
        ("ext_pedestrian_3.png", 624),
        ("ext_pedestrian_umbrella.png", 1044),
    ]):
        pim = Image.open(EXTERIOR_DIR / pfname).convert("RGBA")
        comp.alpha_composite(pim.resize((64, 112), Image.Resampling.LANCZOS), (px, 268))

    # Cutout interior cafe frame on top!
    frame = Image.open(EXTERIOR_DIR / "bg_cafe_interior_frame.png").convert("RGBA")
    comp.alpha_composite(frame, (0, 0))

    # Golden dawn sunbeam streaming through the arched windows into the cafe!
    beam = Image.open(EXTERIOR_DIR / "ext_sunbeam.png").convert("RGBA")
    comp.alpha_composite(beam.resize((520, 520), Image.Resampling.LANCZOS), (420, 84))

    # Paste main composite scaled cleanly on left (1180x664)
    sheet.alpha_composite(comp.resize((1180, 664), Image.Resampling.LANCZOS), (34, 96))
    d.rectangle([34, 96, 34 + 1180, 96 + 664], outline=(168, 128, 72, 200), width=2)

    # Right column beside composite: 1:1 Zoomed Mullion Alignment Verification Crop + Dawn Sunbeam preview!
    crop_box = (496, 90, 846, 434)  # Center arched window full height at 1:1 native resolution!
    zoom_crop = comp.crop(crop_box).resize((650, 638), Image.Resampling.LANCZOS)
    sheet.alpha_composite(zoom_crop, (1236, 96))
    d.rectangle([1236, 96, 1236 + 650, 96 + 638], outline=(168, 128, 72, 200), width=2)
    d.text((1242, 740), "Center Window 1.85x Zoom — Mullions, Arch & Frost Edge Alignment Check", fill=(238, 212, 168, 255), font=f_lbl)

    # --- SECTION 2: ALL 15 ILLUSTRATED CAFE PROPS ---
    y_sec2 = 786
    d.text((34, y_sec2), "2. Illustrated 2D Cafe Prop Sprites (15 files -> Assets/_Project/Art/Props/)", fill=(216, 178, 118, 255), font=f_sec)

    # Wide fairy lights banner across top of section 2
    fl_im = Image.open(PROPS_DIR / "prop_fairy_lights.png").convert("RGBA")
    d.rounded_rectangle([34, y_sec2 + 30, 1886, y_sec2 + 190], radius=10, fill=(32, 24, 20, 255), outline=(92, 68, 44, 255))
    fl_fit = _fit_contain(fl_im, 1820, 146)
    sheet.alpha_composite(fl_fit, (34 + (1852 - fl_fit.width) // 2, y_sec2 + 36))
    d.text((46, y_sec2 + 168), "prop_fairy_lights.png (1600x180)", fill=(236, 216, 178, 255), font=f_lbl)

    # Remaining 14 props in 2 rows x 7 columns
    other_props = [p for p in PROPS_MANIFEST if p[0] != "prop_fairy_lights.png"]
    cols = 7
    cw, ch = 256, 272
    gx0, gy0 = 34, y_sec2 + 204
    for idx, (fname, lbl, sz, _) in enumerate(other_props):
        row, col = divmod(idx, cols)
        cx0 = gx0 + col * (cw + 10)
        cy0 = gy0 + row * (ch + 12)
        # Subtle cozy dark slate card so alpha transparency & warm halos pop
        d.rounded_rectangle([cx0, cy0, cx0 + cw, cy0 + ch], radius=10, fill=(36, 28, 24, 255), outline=(90, 68, 46, 255))
        im = Image.open(PROPS_DIR / fname).convert("RGBA")
        fit = _fit_contain(im, cw - 20, ch - 46)
        sheet.alpha_composite(fit, (cx0 + (cw - fit.width) // 2, cy0 + 8 + (ch - 46 - fit.height) // 2))
        d.text((cx0 + 10, cy0 + ch - 34), f"{lbl} ({sz[0]}x{sz[1]})", fill=(242, 224, 190, 255), font=f_lbl)
        d.text((cx0 + 10, cy0 + ch - 18), fname, fill=(176, 150, 118, 255), font=f_lbl)

    # --- SECTION 3: 9 NEW REALISTIC SHOP ICONS (256x256) ---
    y_sec3 = gy0 + 2 * (ch + 12) + 22
    d.text((34, y_sec3), "3. New Realistic Shop & Kettle Icons (9 files, 256x256 RGBA -> Assets/_Project/Art/UI/Icons/)", fill=(216, 178, 118, 255), font=f_sec)
    icw, ich = 196, 236
    for idx, (fname, lbl, _) in enumerate(ICONS_MANIFEST):
        ix0 = 34 + idx * (icw + 11)
        iy0 = y_sec3 + 30
        d.rounded_rectangle([ix0, iy0, ix0 + icw, iy0 + ich], radius=10, fill=(42, 32, 26, 255), outline=(104, 78, 50, 255))
        im = Image.open(ICONS_DIR / fname).convert("RGBA").resize((172, 172), Image.Resampling.LANCZOS)
        sheet.alpha_composite(im, (ix0 + 12, iy0 + 10))
        d.text((ix0 + 10, iy0 + 188), lbl, fill=(246, 226, 188, 255), font=f_lbl)
        d.text((ix0 + 10, iy0 + 208), fname.replace(".png", ""), fill=(176, 150, 118, 255), font=f_lbl)

    # --- SECTION 4: STANDALONE EXTERIOR LAYERS ---
    y_sec4 = y_sec3 + 286
    d.text((34, y_sec4), "4. Standalone Exterior Layers (Assets/_Project/Art/Exterior/) — Transparent Sky & Cutout Sprites", fill=(216, 178, 118, 255), font=f_sec)

    # Left: Platform Layer & Express Train stacked over dark-indigo test swatch
    d.rounded_rectangle([34, y_sec4 + 32, 954, y_sec4 + 340], radius=10, fill=(22, 30, 48, 255), outline=(88, 72, 54, 255))
    sheet.alpha_composite(plat.resize((900, 300), Image.Resampling.LANCZOS), (44, y_sec4 + 36))
    d.text((46, y_sec4 + 344), "ext_platform_layer.png (1920x640, transparent upper sky)", fill=(238, 218, 182, 255), font=f_lbl)

    d.rounded_rectangle([34, y_sec4 + 372, 954, y_sec4 + 528], radius=10, fill=(22, 30, 48, 255), outline=(88, 72, 54, 255))
    sheet.alpha_composite(train.resize((900, 140), Image.Resampling.LANCZOS), (44, y_sec4 + 380))
    d.text((46, y_sec4 + 532), "ext_train_express.png (1800x280, locomotive + 3 carriages)", fill=(238, 218, 182, 255), font=f_lbl)

    # Right: Cloud, Sunbeam & 4 Rim-Lit Pedestrians
    d.rounded_rectangle([976, y_sec4 + 32, 1416, y_sec4 + 240], radius=10, fill=(26, 36, 58, 255), outline=(88, 72, 54, 255))
    sheet.alpha_composite(_fit_contain(cloud, 410, 180), (990, y_sec4 + 46))
    d.text((988, y_sec4 + 244), "ext_cloud.png (512x220)", fill=(238, 218, 182, 255), font=f_lbl)

    d.rounded_rectangle([1436, y_sec4 + 32, 1886, y_sec4 + 240], radius=10, fill=(26, 22, 20, 255), outline=(88, 72, 54, 255))
    sheet.alpha_composite(_fit_contain(beam, 200, 200), (1560, y_sec4 + 36))
    d.text((1448, y_sec4 + 244), "ext_sunbeam.png (640x640)", fill=(238, 218, 182, 255), font=f_lbl)

    # 4 Pedestrians row
    ped_files = [
        ("ext_pedestrian_1.png", "Pedestrian 1"),
        ("ext_pedestrian_2.png", "Pedestrian 2"),
        ("ext_pedestrian_3.png", "Pedestrian 3"),
        ("ext_pedestrian_umbrella.png", "Umbrella"),
    ]
    for pi, (pf, pl) in enumerate(ped_files):
        px0 = 976 + pi * 230
        py0 = y_sec4 + 276
        d.rounded_rectangle([px0, py0, px0 + 216, py0 + 256], radius=10, fill=(26, 32, 46, 255), outline=(88, 72, 54, 255))
        pim = Image.open(EXTERIOR_DIR / pf).convert("RGBA")
        fit = _fit_contain(pim, 180, 224)
        sheet.alpha_composite(fit, (px0 + (216 - fit.width) // 2, py0 + 8))
        d.text((px0 + 12, py0 + 234), f"{pl} (160x280)", fill=(238, 218, 182, 255), font=f_lbl)

    sheet_path.parent.mkdir(parents=True, exist_ok=True)
    sheet.convert("RGB").save(sheet_path, format="PNG", optimize=True)
    print(f"\n[SHEET] Saved visual contact sheet -> {sheet_path} ({sheet_path.stat().st_size:,} bytes)")


def main() -> int:
    parser = argparse.ArgumentParser(description="Generate Night Platform Cafe V2 props, window exterior & icons.")
    parser.add_argument("--sheet", type=str, default="", help="Optional path to save visual contact sheet PNG.")
    parser.add_argument("--only", type=str, default="", help="Optional comma-separated filename substrings to regenerate.")
    parser.add_argument("--skip-existing", action="store_true", help="Skip files that already exist on disk.")
    args = parser.parse_args()

    filters = [f.strip().lower() for f in args.only.split(",") if f.strip()]

    def should_run(fname: str, out_path: Path) -> bool:
        if filters:
            return any(f in fname.lower() for f in filters)
        if args.skip_existing and out_path.exists() and out_path.stat().st_size > 0:
            return False
        return True

    t0 = time.perf_counter()

    print(f"=== Generating {len(EXTERIOR_MANIFEST)} Window & Exterior Layers -> {EXTERIOR_DIR} ===")
    for fname, label, size, fn in EXTERIOR_MANIFEST:
        out_path = EXTERIOR_DIR / fname
        if not should_run(fname, out_path):
            print(f"  [SKIP] {fname}")
            continue
        arr = fn()
        save_rgba(arr, out_path, size)
        verify_png(out_path, size)
        print(f"  [OK] {fname:30s} {size[0]}x{size[1]:<4d} ({out_path.stat().st_size:,} bytes)")

    print(f"\n=== Generating {len(PROPS_MANIFEST)} Illustrated Cafe Props -> {PROPS_DIR} ===")
    for fname, label, size, fn in PROPS_MANIFEST:
        out_path = PROPS_DIR / fname
        if not should_run(fname, out_path):
            print(f"  [SKIP] {fname}")
            continue
        arr = fn()
        save_rgba(arr, out_path, size)
        verify_png(out_path, size)
        print(f"  [OK] {fname:30s} {size[0]}x{size[1]:<4d} ({out_path.stat().st_size:,} bytes)")

    print(f"\n=== Generating {len(ICONS_MANIFEST)} Realistic Shop Icons (256x256) -> {ICONS_DIR} ===")
    for fname, label, fn in ICONS_MANIFEST:
        out_path = ICONS_DIR / fname
        if not should_run(fname, out_path):
            print(f"  [SKIP] {fname}")
            continue
        arr = fn()
        save_rgba(arr, out_path, (256, 256))
        verify_png(out_path, (256, 256))
        print(f"  [OK] {fname:30s} 256x256  ({out_path.stat().st_size:,} bytes)")

    if args.sheet:
        build_contact_sheet(Path(args.sheet))

    elapsed = time.perf_counter() - t0
    total = len(EXTERIOR_MANIFEST) + len(PROPS_MANIFEST) + len(ICONS_MANIFEST)
    print(f"\nAll {total} V2 art assets generated & verified in {elapsed:.1f}s!")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
