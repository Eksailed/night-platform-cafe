#!/usr/bin/env python3
"""
Night Platform Cafe — v4 Ornate Brass Podstakannik Mug & Curling Steam Generator
================================================================================
Generates 2x supersampled, analytically 3D-lit (Blinn-Phong + Fresnel + brushed
antique brass + cut-crystal glass refraction + warm walnut woodgrain) RGBA PNGs:

  1. Assets/_Project/Art/UI/Brass/ui_mug_glass_overlay.png  (512x512 RGBA)
     Variant 3A: Ornate engraved Russian railway brass podstakannik with arched
     filigree window cutouts, beaded trim rings, C-scroll cast brass handle,
     cut-crystal faceted glass stakan (transparent interior), and warm walnut
     coaster/saucer with soft grounded contact shadow.

  2. Assets/_Project/Art/UI/Brass/ui_mug_layer_mask.png     (512x512 RGBA)
     Exact-aligned solid opaque white interior liquid cavity mask matching the
     crystal glass walls and podstakannik filigree openings (zero bleed!).

  3. Assets/_Project/Art/UI/Brass/ui_steam_wisp.png         (256x256 RGBA)
     Delicate painterly translucent S-curved curling warm-white steam tendril
     with domain-warped organic vapor wisps and feathered edges (zero boxes!).

Usage:
  python Tools/generate_v4_mug_and_steam.py [--preview PATH]
"""

from __future__ import annotations

import argparse
import math
import time
from pathlib import Path
from typing import Optional, Tuple

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

# ---------------------------------------------------------------------------
# Paths
# ---------------------------------------------------------------------------

REPO_ROOT = Path(__file__).resolve().parent.parent
BRASS_DIR = REPO_ROOT / "Assets" / "_Project" / "Art" / "UI" / "Brass"

# ---------------------------------------------------------------------------
# Color & Math Utilities (matching generate_realistic_assets.py)
# ---------------------------------------------------------------------------


def hex_rgb(h: str) -> np.ndarray:
    h = h.lstrip("#")
    return np.array(
        [int(h[0:2], 16) / 255.0, int(h[2:4], 16) / 255.0, int(h[4:6], 16) / 255.0],
        dtype=np.float32,
    )


def clamp01(x: np.ndarray) -> np.ndarray:
    return np.clip(x, 0.0, 1.0)


def smoothstep(e0, e1, x: np.ndarray) -> np.ndarray:
    denom = e1 - e0
    if isinstance(denom, np.ndarray):
        safe = np.where(np.abs(denom) < 1e-6, 1.0, denom)
        t = clamp01((x - e0) / safe)
        res = t * t * (3.0 - 2.0 * t)
        return np.where(np.abs(denom) < 1e-6, (x >= e1).astype(np.float32), res).astype(np.float32)
    if abs(denom) < 1e-6:
        return (x >= e1).astype(np.float32)
    t = clamp01((x - e0) / denom)
    return (t * t * (3.0 - 2.0 * t)).astype(np.float32)


def lerp(a, b, t):
    if isinstance(t, np.ndarray) and t.ndim == 2:
        if (isinstance(a, np.ndarray) and a.ndim in (1, 3)) or (
            isinstance(b, np.ndarray) and b.ndim in (1, 3)
        ):
            t = t[..., None]
    return a * (1.0 - t) + b * t


def norm3(vx, vy, vz):
    m = np.sqrt(vx * vx + vy * vy + vz * vz) + 1e-8
    return vx / m, vy / m, vz / m


def make_grid(w: int, h: int) -> Tuple[np.ndarray, np.ndarray]:
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    return x + 0.5, y + 0.5


def fbm_noise(h: int, w: int, seed: int = 1, octaves: Tuple[int, ...] = (8, 16, 32, 64)) -> np.ndarray:
    """Fast multi-octave smooth value noise in [0, 1] using PIL bicubic upsampling."""
    rng = np.random.default_rng(seed)
    acc = np.zeros((h, w), dtype=np.float32)
    weight_sum = 0.0
    amp = 1.0
    for freq in octaves:
        gh = max(2, int(round(h / max(1, w / freq))))
        gw = max(2, freq)
        grid = rng.uniform(0.0, 1.0, (gh, gw)).astype(np.float32)
        im = Image.fromarray((grid * 255.0).astype(np.uint8), "L").resize(
            (w, h), Image.Resampling.BICUBIC
        )
        acc += (np.asarray(im, dtype=np.float32) / 255.0) * amp
        weight_sum += amp
        amp *= 0.52
    return clamp01(acc / max(weight_sum, 1e-6))


def blur_array(arr: np.ndarray, radius: float) -> np.ndarray:
    """Gaussian blur a float32 [0..1] 2D array via PIL."""
    if radius <= 0.05:
        return arr
    im = Image.fromarray(np.clip(arr * 255.0, 0, 255).astype(np.uint8), "L")
    im = im.filter(ImageFilter.GaussianBlur(radius))
    return np.asarray(im, dtype=np.float32) / 255.0


def blur_1d_axis(arr: np.ndarray, radius: int, axis: int) -> np.ndarray:
    if radius <= 0:
        return arr
    pad_w = [(0, 0)] * arr.ndim
    pad_w[axis] = (radius, radius)
    padded = np.pad(arr, pad_w, mode="edge")
    cs = np.cumsum(padded, axis=axis, dtype=np.float64)
    k = 2 * radius + 1
    if axis == 1:
        res = cs[:, k - 1 :] - np.pad(cs[:, :-k], ((0, 0), (1, 0)), mode="constant")
    else:
        res = cs[k - 1 :, :] - np.pad(cs[:-k, :], ((1, 0), (0, 0)), mode="constant")
    return (res / k).astype(np.float32)


def brushed_noise(h: int, w: int, seed: int = 11, streak: int = 20, axis: int = 1) -> np.ndarray:
    rng = np.random.default_rng(seed)
    n = rng.standard_normal((h, w)).astype(np.float32)
    n = blur_1d_axis(n, streak, axis=axis)
    n2 = rng.standard_normal((h, w)).astype(np.float32)
    n2 = blur_1d_axis(n2, max(2, streak // 4), axis=axis)
    out = 0.65 * n + 0.35 * n2
    return np.clip(out / (float(np.std(out)) * 2.5 + 1e-6), -1.0, 1.0)


def woodgrain_rgb(
    h: int,
    w: int,
    c_dark: np.ndarray,
    c_mid: np.ndarray,
    c_warm: np.ndarray,
    seed: int = 7,
    scale_y: float = 0.08,
) -> np.ndarray:
    x, y = make_grid(w, h)
    rng = np.random.default_rng(seed)
    warp = (
        np.sin(x * 0.009 + seed) * 3.2
        + np.sin(x * 0.024 + y * 0.012 + seed * 1.7) * 1.6
    )
    rings = np.sin((y + warp) * scale_y) * 0.5 + 0.5
    rings2 = np.sin((y * 1.85 - warp * 0.65) * scale_y + 1.3) * 0.5 + 0.5
    grain = 0.65 * (rings ** 1.35) + 0.35 * rings2
    fibers = rng.standard_normal((h, w)).astype(np.float32)
    fibers = blur_1d_axis(fibers, 16, axis=1)
    fibers = np.clip(fibers / (float(np.std(fibers)) * 2.4 + 1e-6), -1.0, 1.0)
    t = clamp01(grain * 0.78 + fibers * 0.18 + 0.10)
    col = lerp(c_dark, c_mid, smoothstep(0.0, 0.55, t))
    col = lerp(col, c_warm, smoothstep(0.55, 1.0, t))
    return clamp01(col)


def to_pil(arr: np.ndarray) -> Image.Image:
    clean = np.nan_to_num(arr, nan=0.0, posinf=1.0, neginf=0.0)
    return Image.fromarray(np.clip(clean * 255.0, 0, 255).astype(np.uint8), "RGBA")


def over(dst: np.ndarray, src: np.ndarray) -> np.ndarray:
    """Porter-Duff alpha-over compositing on float32 RGBA arrays."""
    sa = src[..., 3:4]
    da = dst[..., 3:4]
    out_a = sa + da * (1.0 - sa)
    out_rgb = (src[..., :3] * sa + dst[..., :3] * da * (1.0 - sa)) / np.maximum(out_a, 1e-6)
    return np.concatenate([clamp01(out_rgb), clamp01(out_a)], axis=-1)


def make_rgba(col: np.ndarray, alpha: np.ndarray) -> np.ndarray:
    if col.ndim == 1:
        col = np.broadcast_to(col[None, None, :], alpha.shape + (3,)).copy()
    return np.concatenate([clamp01(col), clamp01(alpha)[..., None]], axis=-1)


def downsample_lanczos(arr: np.ndarray, tw: int, th: int) -> Image.Image:
    """Premultiplied-alpha LANCZOS downsample to eliminate edge dark/light halos."""
    clean = np.nan_to_num(arr, nan=0.0, posinf=1.0, neginf=0.0)
    a = clamp01(clean[..., 3:4])
    rgb_pre = clamp01(clean[..., :3] * a)
    im_rgb = Image.fromarray(np.clip(rgb_pre * 255.0, 0, 255).astype(np.uint8), "RGB").resize(
        (tw, th), Image.Resampling.LANCZOS
    )
    im_a = Image.fromarray(np.clip(a[..., 0] * 255.0, 0, 255).astype(np.uint8), "L").resize(
        (tw, th), Image.Resampling.LANCZOS
    )
    rgb_ds = np.asarray(im_rgb, dtype=np.float32) / 255.0
    a_ds = np.asarray(im_a, dtype=np.float32) / 255.0
    rgb_unpre = np.where(a_ds[..., None] > 1e-4, rgb_ds / np.maximum(a_ds[..., None], 1e-4), 0.0)
    out = np.concatenate([clamp01(rgb_unpre), clamp01(a_ds)[..., None]], axis=-1)
    return to_pil(out)


# ---------------------------------------------------------------------------
# Analytical 3D Blinn-Phong + Fresnel Lighting Engine
# ---------------------------------------------------------------------------

KEY_DIR = np.array([-0.50, -0.56, 0.66], dtype=np.float32)
KEY_DIR /= np.linalg.norm(KEY_DIR)
KEY_COL = np.array([1.10, 0.99, 0.84], dtype=np.float32)

FILL_DIR = np.array([0.74, 0.14, 0.66], dtype=np.float32)
FILL_DIR /= np.linalg.norm(FILL_DIR)
FILL_COL = np.array([0.54, 0.68, 0.88], dtype=np.float32)

BOUNCE_DIR = np.array([0.04, 0.88, 0.47], dtype=np.float32)
BOUNCE_DIR /= np.linalg.norm(BOUNCE_DIR)
BOUNCE_COL = np.array([0.60, 0.36, 0.16], dtype=np.float32)

VIEW_DIR = np.array([0.0, 0.0, 1.0], dtype=np.float32)
HALF_KEY = KEY_DIR + VIEW_DIR
HALF_KEY /= np.linalg.norm(HALF_KEY)
HALF_FILL = FILL_DIR + VIEW_DIR
HALF_FILL /= np.linalg.norm(HALF_FILL)


def shade_blinn_phong(
    albedo: np.ndarray,
    nx: np.ndarray,
    ny: np.ndarray,
    nz: np.ndarray,
    *,
    ambient: float = 0.24,
    wrap: float = 0.28,
    spec_strength: float = 0.50,
    shininess: float = 44.0,
    metallic: float = 0.0,
    fresnel_strength: float = 0.22,
    fresnel_col: Optional[np.ndarray] = None,
) -> np.ndarray:
    """Painterly 3D Blinn-Phong + wrap diffuse + metallic env reflection + Fresnel."""
    if albedo.ndim == 1:
        albedo = np.broadcast_to(albedo[None, None, :], nx.shape + (3,)).copy()

    ndotl = nx * KEY_DIR[0] + ny * KEY_DIR[1] + nz * KEY_DIR[2]
    diff_key = clamp01((ndotl + wrap) / (1.0 + wrap))
    diff_fill = clamp01(nx * FILL_DIR[0] + ny * FILL_DIR[1] + nz * FILL_DIR[2])
    diff_bounce = clamp01(nx * BOUNCE_DIR[0] + ny * BOUNCE_DIR[1] + nz * BOUNCE_DIR[2])

    ndoth = clamp01(nx * HALF_KEY[0] + ny * HALF_KEY[1] + nz * HALF_KEY[2])
    spec_key = (ndoth ** shininess) * spec_strength
    spec_broad = (ndoth ** max(6.0, shininess * 0.20)) * (spec_strength * 0.26)

    ndoth_f = clamp01(nx * HALF_FILL[0] + ny * HALF_FILL[1] + nz * HALF_FILL[2])
    spec_fill = (ndoth_f ** max(10.0, shininess * 0.42)) * (spec_strength * 0.24)

    spec_tint = lerp(np.array([1.0, 0.97, 0.92], dtype=np.float32), albedo * 1.28, metallic)

    diff_scale = 1.0 - 0.55 * metallic
    lit = albedo * (
        ambient
        + diff_scale
        * (
            diff_key[..., None] * KEY_COL * 0.90
            + diff_fill[..., None] * FILL_COL * 0.26
            + diff_bounce[..., None] * BOUNCE_COL * 0.26
        )
    )

    if metallic > 0.1:
        env_t = clamp01(0.5 + 0.5 * (nx * 0.78 - ny * 0.42))
        env_band = (
            np.exp(-((env_t - 0.20) / 0.075) ** 2) * 1.05
            + np.exp(-((env_t - 0.56) / 0.15) ** 2) * 0.42
            + np.exp(-((env_t - 0.86) / 0.065) ** 2) * 0.58
        )
        lit = lit + albedo * env_band[..., None] * (0.62 * metallic) * KEY_COL

    lit = lit + spec_tint * (spec_key + spec_broad)[..., None] * KEY_COL
    lit = lit + spec_tint * spec_fill[..., None] * FILL_COL

    if fresnel_strength > 0.0:
        fres = (clamp01(1.0 - clamp01(nz)) ** 2.6) * fresnel_strength
        fc = fresnel_col if fresnel_col is not None else np.array([1.0, 0.92, 0.78], dtype=np.float32)
        lit = lit + fres[..., None] * fc

    return clamp01(lit)


# ---------------------------------------------------------------------------
# Shared Podstakannik + Cut-Crystal Stakan Geometry (Canonical 512x512 * ss)
# ---------------------------------------------------------------------------

# Palette (Antique Russian Railway Brass + Warm Walnut + Crystal Glass)
BRASS_GOLD = hex_rgb("#D8A84C")
BRASS_WARM = hex_rgb("#B98532")
BRASS_BRIGHT = hex_rgb("#F4DA92")
BRONZE_PATINA = hex_rgb("#3B230E")
BRONZE_MID = hex_rgb("#6E461C")

WALNUT_DARK = hex_rgb("#26140B")
WALNUT_MID = hex_rgb("#4B2915")
WALNUT_WARM = hex_rgb("#7A4726")

GLASS_EDGE = hex_rgb("#EFE8DC")
GLASS_SHADOW = hex_rgb("#4A382A")
GLASS_COOL = hex_rgb("#D8E6EE")


class MugGeometry:
    """Shared exact 3D cylindrical geometry for ui_mug_layer_mask and ui_mug_glass_overlay."""

    def __init__(self, ss: int = 2):
        self.ss = ss
        self.tw = 512
        self.th = 512
        self.w = self.tw * ss
        self.h = self.th * ss

        # Center slightly left so the ornate right C-scroll handle sits centered visually
        self.cx = 224.0 * ss
        # Crystal stakan spans y=86..406 (matches Unity Base 0.18..0.48, Liquid 0.46..0.76, AddIn 0.74..0.86)
        self.y_rim = 86.0 * ss
        self.rim_ry = 14.5 * ss
        self.y_bot = 406.0 * ss
        self.wall_thick = 9.0 * ss

        # Inner liquid cavity taper (half-widths)
        self.in_rx_top = 100.0 * ss
        self.in_rx_bot = 82.0 * ss

        # Podstakannik wraps lower ~52% of glass height (y=240..440)
        self.pod_y_top = 240.0 * ss
        self.pod_y_bot = 440.0 * ss
        self.pod_sag = 10.5 * ss  # 3D cylindrical perspective downward arc at front center

        # Warm walnut saucer centered slightly right of glass to balance handle visually
        self.saucer_cx = 230.0 * ss
        self.saucer_cy = 448.0 * ss
        self.saucer_rx = 186.0 * ss
        self.saucer_ry = 34.0 * ss

    def inner_half_w(self, y: np.ndarray) -> np.ndarray:
        t = clamp01((y - self.y_rim) / max(self.y_bot - self.y_rim, 1.0))
        return self.in_rx_top + (self.in_rx_bot - self.in_rx_top) * (t ** 1.08)

    def outer_glass_half_w(self, y: np.ndarray) -> np.ndarray:
        return self.inner_half_w(y) + self.wall_thick

    def pod_half_w(self, y: np.ndarray) -> np.ndarray:
        """Outer brass wall radius of the podstakannik (flares gently into top crown & stepped pedestal foot)."""
        base_r = self.outer_glass_half_w(y) + 3.5 * self.ss
        # Top beaded crown slight flare near pod_y_top
        top_flare = np.exp(-((y - (self.pod_y_top + 6.0 * self.ss)) / (11.0 * self.ss)) ** 2) * (6.5 * self.ss)
        # Lower waist bead ring flare near y=392
        waist_flare = np.exp(-((y - (392.0 * self.ss)) / (7.5 * self.ss)) ** 2) * (4.5 * self.ss)
        # Sculpted stepped pedestal foot flare at y=400..440
        foot_t = smoothstep(398.0 * self.ss, 434.0 * self.ss, y)
        foot_flare = (foot_t ** 1.25) * (21.0 * self.ss)
        return base_r + top_flare + waist_flare + foot_flare

    def inner_cavity_sdf(self, x: np.ndarray, y: np.ndarray) -> np.ndarray:
        """Signed distance (negative inside) for the exact liquid cavity of the crystal glass."""
        hw = self.inner_half_w(y)
        r_bot = 19.0 * self.ss
        y_round = self.y_bot - r_bot

        # Top liquid boundary sits smoothly along the front-interior meniscus just under the rim ellipse
        u_top = np.clip((x - self.cx) / np.maximum(self.in_rx_top, 1.0), -1.0, 1.0)
        top_curve = self.y_rim + 1.5 * self.ss + np.sqrt(np.maximum(0.0, 1.0 - u_top * u_top)) * (self.rim_ry * 0.72)
        d_top = top_curve - y

        # Rounded bottom corners + gentle curved bottom ellipse
        u_bot = np.clip((x - self.cx) / np.maximum(self.in_rx_bot, 1.0), -1.0, 1.0)
        bot_sag = np.sqrt(np.maximum(0.0, 1.0 - u_bot * u_bot)) * (6.0 * self.ss)
        y_bot_eff = self.y_bot + bot_sag - 4.0 * self.ss

        qx = np.abs(x - self.cx) - (self.in_rx_bot - r_bot)
        qy = y - (y_bot_eff - r_bot)
        d_round_bot = np.hypot(np.maximum(qx, 0.0), np.maximum(qy, 0.0)) + np.minimum(np.maximum(qx, qy), 0.0) - r_bot
        d_sides = np.abs(x - self.cx) - hw
        d_body = np.where(y > y_round, np.maximum(d_round_bot, d_sides), d_sides)
        return np.maximum(d_body, d_top)

    def outer_glass_sdf(self, x: np.ndarray, y: np.ndarray) -> np.ndarray:
        """Signed distance (negative inside) for the outer glass cylinder silhouette."""
        hw = self.outer_glass_half_w(y)
        r_bot = 21.0 * self.ss
        u_top = np.clip((x - self.cx) / np.maximum(self.in_rx_top + self.wall_thick, 1.0), -1.0, 1.0)
        # Meets the rim ellipse cleanly at y_rim
        d_top = self.y_rim - y
        d_sides = np.abs(x - self.cx) - hw

        qx = np.abs(x - self.cx) - (self.in_rx_bot + self.wall_thick - r_bot)
        qy = y - (self.y_bot + 7.0 * self.ss - r_bot)
        d_bot = np.hypot(np.maximum(qx, 0.0), np.maximum(qy, 0.0)) + np.minimum(np.maximum(qx, qy), 0.0) - r_bot
        d_body = np.where(y > (self.y_bot - r_bot), np.maximum(d_bot, d_sides), d_sides)
        return np.maximum(d_body, d_top)


# ---------------------------------------------------------------------------
# 1. Generate ui_mug_layer_mask.png (512x512 RGBA)
# ---------------------------------------------------------------------------


def generate_mug_layer_mask() -> Image.Image:
    g = MugGeometry(ss=2)
    x, y = make_grid(g.w, g.h)

    # Inset slightly (1.2 * ss) so masked Unity liquid layers NEVER bleed past glass walls
    sdf_in = g.inner_cavity_sdf(x, y) + 1.2 * g.ss
    # Also clip strictly above the solid opaque brass pedestal floor (y=396)
    d_floor = y - (398.0 * g.ss)
    sdf_mask = np.maximum(sdf_in, d_floor)

    alpha = smoothstep(1.2, -1.2, sdf_mask)
    rgba = make_rgba(np.ones((g.h, g.w, 3), dtype=np.float32), alpha)
    return downsample_lanczos(rgba, g.tw, g.th)


# ---------------------------------------------------------------------------
# 2. Generate ui_mug_glass_overlay.png (512x512 RGBA)
# ---------------------------------------------------------------------------


def _eval_bezier_sdf(
    x: np.ndarray,
    y: np.ndarray,
    pts: list[Tuple[float, float]],
    radii: list[float],
    samples: int = 84,
) -> Tuple[np.ndarray, np.ndarray, np.ndarray]:
    """
    Evaluate minimum distance to a piecewise cubic Bezier curve with varying thickness.
    Returns (signed_dist, u_along_curve, signed_cross_offset) for 3D sculpted shading.
    """
    # Sample dense polyline along cubic Bezier segments (pts length = 3*k + 1)
    n_seg = (len(pts) - 1) // 3
    curve_x = []
    curve_y = []
    curve_r = []
    curve_t = []
    for s in range(n_seg):
        p0, p1, p2, p3 = pts[3 * s : 3 * s + 4]
        r0, r1 = radii[s], radii[s + 1]
        ts = np.linspace(0.0, 1.0, samples, endpoint=(s == n_seg - 1))
        omt = 1.0 - ts
        bx = (omt ** 3) * p0[0] + 3 * (omt ** 2) * ts * p1[0] + 3 * omt * (ts ** 2) * p2[0] + (ts ** 3) * p3[0]
        by = (omt ** 3) * p0[1] + 3 * (omt ** 2) * ts * p1[1] + 3 * omt * (ts ** 2) * p2[1] + (ts ** 3) * p3[1]
        br = r0 + (r1 - r0) * (ts * ts * (3.0 - 2.0 * ts))
        bt = (s + ts) / n_seg
        curve_x.append(bx)
        curve_y.append(by)
        curve_r.append(br)
        curve_t.append(bt)

    cx_arr = np.concatenate(curve_x).astype(np.float32)
    cy_arr = np.concatenate(curve_y).astype(np.float32)
    cr_arr = np.concatenate(curve_r).astype(np.float32)
    ct_arr = np.concatenate(curve_t).astype(np.float32)

    # Restrict computation to bounding box around curve for speed
    max_r = float(np.max(cr_arr)) + 16.0
    x0 = max(0, int(np.floor(np.min(cx_arr) - max_r)))
    x1 = min(x.shape[1], int(np.ceil(np.max(cx_arr) + max_r)))
    y0 = max(0, int(np.floor(np.min(cy_arr) - max_r)))
    y1 = min(x.shape[0], int(np.ceil(np.max(cy_arr) + max_r)))

    sdf = np.full(x.shape, 999.0, dtype=np.float32)
    best_t = np.zeros(x.shape, dtype=np.float32)
    best_norm_d = np.ones(x.shape, dtype=np.float32)

    xs = x[y0:y1, x0:x1]
    ys = y[y0:y1, x0:x1]
    min_sdf = np.full(xs.shape, 999.0, dtype=np.float32)
    min_t = np.zeros(xs.shape, dtype=np.float32)
    min_nd = np.ones(xs.shape, dtype=np.float32)

    for i in range(len(cx_arr) - 1):
        ax, ay, ra = cx_arr[i], cy_arr[i], cr_arr[i]
        bx, by, rb = cx_arr[i + 1], cy_arr[i + 1], cr_arr[i + 1]
        abx = bx - ax
        aby = by - ay
        ab2 = abx * abx + aby * aby + 1e-6
        proj = np.clip(((xs - ax) * abx + (ys - ay) * aby) / ab2, 0.0, 1.0)
        px = ax + proj * abx
        py = ay + proj * aby
        dist = np.hypot(xs - px, ys - py)
        rad = ra + proj * (rb - ra)
        d = dist - rad
        better = d < min_sdf
        min_sdf = np.where(better, d, min_sdf)
        min_t = np.where(better, ct_arr[i] + proj * (ct_arr[i + 1] - ct_arr[i]), min_t)
        min_nd = np.where(better, dist / np.maximum(rad, 1e-4), min_nd)

    sdf[y0:y1, x0:x1] = min_sdf
    best_t[y0:y1, x0:x1] = min_t
    best_norm_d[y0:y1, x0:x1] = min_nd
    return sdf, best_t, best_norm_d


def generate_mug_glass_overlay() -> Image.Image:
    g = MugGeometry(ss=2)
    ss = g.ss
    w, h = g.w, g.h
    x, y = make_grid(w, h)

    canvas = np.zeros((h, w, 4), dtype=np.float32)

    # Precompute shared procedural textures
    brass_brush_h = brushed_noise(h, w, seed=401, streak=26, axis=1)
    brass_patina_n = fbm_noise(h, w, seed=402, octaves=(8, 16, 32, 64))

    # =========================================================================
    # LAYER 1: Soft Grounded Contact Shadow + Warm Turned Walnut Saucer
    # =========================================================================
    scx, scy = g.saucer_cx, g.saucer_cy
    srx, sry = g.saucer_rx, g.saucer_ry

    # 1a. Soft warm dark drop shadow beneath saucer
    sh_d = np.hypot((x - (scx + 3.0 * ss)) / (srx * 1.06), (y - (scy + 15.0 * ss)) / (sry * 1.15))
    sh_a = smoothstep(1.18, 0.35, sh_d) * 0.56
    sh_a = blur_array(sh_a, 9.0 * ss)
    # Tight dark ambient occlusion directly under coaster lip
    sh_tight = smoothstep(1.03, 0.72, np.hypot((x - scx) / (srx * 0.96), (y - (scy + 10.0 * ss)) / (sry * 0.96))) * 0.44
    sh_tight = blur_array(sh_tight, 3.0 * ss)
    canvas = over(canvas, make_rgba(hex_rgb("#130904"), clamp01(sh_a + sh_tight * 0.75)))

    # 1b. Turned walnut saucer underside / thick rim wall
    sd_bot = np.hypot((x - scx) / (srx * 0.985), (y - (scy + 8.5 * ss)) / (sry * 1.02)) - 1.0
    bot_a = smoothstep(0.015, -0.015, sd_bot)
    wood_bot = woodgrain_rgb(h, w, WALNUT_DARK, WALNUT_MID, WALNUT_WARM, seed=410, scale_y=0.055)
    # 3D shading on lower walnut rim (cylindrical around saucer edge)
    s_nx = np.clip((x - scx) / srx, -1.0, 1.0) * 0.82
    s_ny = np.clip((y - scy) / sry, -1.0, 1.0) * 0.55 + 0.35
    s_nz = np.sqrt(np.maximum(0.05, 1.0 - np.minimum(0.95, s_nx * s_nx + s_ny * s_ny)))
    s_nx, s_ny, s_nz = norm3(s_nx, s_ny, s_nz)
    wood_bot_lit = shade_blinn_phong(
        wood_bot * 0.72, s_nx, s_ny, s_nz, ambient=0.20, spec_strength=0.22, shininess=24.0, fresnel_strength=0.10
    )
    canvas = over(canvas, make_rgba(wood_bot_lit, bot_a))

    # 1c. Walnut saucer top dish surface with recessed well & inlaid brass rim
    sd_top = np.hypot((x - scx) / srx, (y - scy) / sry) - 1.0
    top_a = smoothstep(0.014, -0.014, sd_top)
    wood_top = woodgrain_rgb(h, w, WALNUT_DARK, WALNUT_MID, WALNUT_WARM, seed=411, scale_y=0.048)

    # Dish radial profile (raised outer lip, gentle concave dish, recessed center well)
    rad_saucer = np.hypot((x - scx) / srx, (y - scy) / sry)
    well_d = np.hypot((x - g.cx) / (116.0 * ss), (y - (scy - 2.0 * ss)) / (21.0 * ss))
    well_recess = smoothstep(1.06, 0.65, well_d)
    # Subtle lathe grooves on wood dish
    lathe = np.sin(rad_saucer * 28.0) * 0.04
    dish_h = (
        smoothstep(0.68, 0.96, rad_saucer) * 0.65
        - well_recess * 0.45
        + lathe * (1.0 - well_recess)
    ) * top_a
    dgy, dgx = np.gradient(dish_h * 18.0 * ss)
    dnx, dny, dnz = norm3(-dgx * 0.45, -dgy * 0.45 - 0.18, np.ones_like(dgx))
    wood_top_lit = shade_blinn_phong(
        wood_top, dnx, dny, dnz, ambient=0.28, spec_strength=0.34, shininess=34.0, fresnel_strength=0.14
    )
    # Deep warm cast shadow from brass podstakannik foot sitting inside well
    foot_ao = smoothstep(1.12, 0.45, np.hypot((x - (g.cx + 4.0 * ss)) / (118.0 * ss), (y - (scy - 4.0 * ss)) / (22.0 * ss)))
    wood_top_lit = wood_top_lit * (1.0 - 0.62 * foot_ao)[..., None]

    # Delicate inlaid antique brass rim trim circling the walnut saucer edge
    brass_rim_band = smoothstep(0.042, 0.010, np.abs(rad_saucer - 0.965))
    br_nx = np.clip((x - scx) / srx, -1.0, 1.0) * 0.72
    br_ny = np.clip((y - scy) / sry, -1.0, 1.0) * 0.55 - 0.15
    br_nz = np.sqrt(np.maximum(0.12, 1.0 - np.minimum(0.88, br_nx * br_nx + br_ny * br_ny)))
    br_nx, br_ny, br_nz = norm3(br_nx, br_ny, br_nz)
    saucer_brass = shade_blinn_phong(
        BRASS_GOLD * (0.94 + 0.08 * brass_brush_h[..., None]),
        br_nx, br_ny, br_nz,
        ambient=0.22, spec_strength=0.78, shininess=56.0, metallic=0.88, fresnel_strength=0.24,
    )
    wood_top_lit = lerp(wood_top_lit, saucer_brass, brass_rim_band * 0.92)
    # Thin dark engraved groove just inside brass rim
    rim_groove = smoothstep(0.018, 0.0, np.abs(rad_saucer - 0.925)) * 0.45
    wood_top_lit = wood_top_lit * (1.0 - rim_groove)[..., None]

    canvas = over(canvas, make_rgba(wood_top_lit, top_a))

    # =========================================================================
    # LAYER 2: Sculpted Cast-Brass C-Scroll Podstakannik Handle (Right Side)
    # =========================================================================
    # Classic Russian railway podstakannik handle: raised thumb-rest curl at top,
    # sweeping ergonomic C-curve with central ridge, and scrolled lower bracket.
    handle_pts = [
        # Segment 1: Upper collar weld -> rising thumb-rest scroll crest
        (312.0 * ss, 258.0 * ss),
        (338.0 * ss, 234.0 * ss),
        (360.0 * ss, 214.0 * ss),
        (386.0 * ss, 224.0 * ss),
        # Segment 2: Crest -> wide sweeping outer C-bow
        (418.0 * ss, 236.0 * ss),
        (450.0 * ss, 272.0 * ss),
        (444.0 * ss, 316.0 * ss),
        # Segment 3: Outer bow -> graceful inward S-return to lower brass waist ring
        (438.0 * ss, 360.0 * ss),
        (386.0 * ss, 396.0 * ss),
        (308.0 * ss, 394.0 * ss),
    ]
    handle_radii = [11.0 * ss, 13.5 * ss, 11.5 * ss, 10.5 * ss]
    h_sdf, h_t, h_nd = _eval_bezier_sdf(x, y, handle_pts, handle_radii, samples=56)

    # Decorative curled thumb-rest finial spiral nestled right inside the upper crest
    curl_pts = [
        (384.0 * ss, 224.0 * ss),
        (366.0 * ss, 226.0 * ss),
        (356.0 * ss, 240.0 * ss),
        (366.0 * ss, 252.0 * ss),
    ]
    c_sdf, _, c_nd = _eval_bezier_sdf(x, y, curl_pts, [7.2 * ss, 5.2 * ss], samples=36)

    # Lower scroll volute curl where handle meets lower waist ring
    vol_pts = [
        (320.0 * ss, 394.0 * ss),
        (336.0 * ss, 382.0 * ss),
        (350.0 * ss, 370.0 * ss),
        (340.0 * ss, 358.0 * ss),
    ]
    v_sdf, _, v_nd = _eval_bezier_sdf(x, y, vol_pts, [6.5 * ss, 4.8 * ss], samples=32)

    handle_union_sdf = np.minimum(np.minimum(h_sdf, c_sdf), v_sdf)
    # Clip behind outer podstakannik silhouette so handle welds seamlessly onto right edge
    pod_edge_r = g.cx + g.pod_half_w(y) - 6.0 * ss
    handle_mask = smoothstep(1.3, -1.3, handle_union_sdf) * smoothstep(pod_edge_r - 4.0 * ss, pod_edge_r + 3.0 * ss, x)

    # 3D sculpted cast-brass profile with raised central spine ridge along the handle
    h_pillow = clamp01(1.0 - clamp01(np.minimum(np.minimum(h_nd, c_nd), v_nd)))
    # Raised central molding ridge (double-bevel cast brass profile)
    h_height = (np.power(h_pillow, 0.52) * 0.72 + np.power(h_pillow, 1.8) * 0.42) * handle_mask
    h_height = blur_array(h_height, 1.4 * ss)
    hgy, hgx = np.gradient(h_height * 22.0 * ss)
    hnx, hny, hnz = norm3(-hgx, -hgy, np.ones_like(hgx) * 1.05)

    h_albedo = lerp(BRASS_WARM, BRASS_GOLD, 0.55 + 0.35 * h_pillow)
    h_albedo = h_albedo * (0.94 + 0.08 * brass_brush_h[..., None])
    h_lit = shade_blinn_phong(
        h_albedo, hnx, hny, hnz,
        ambient=0.22, spec_strength=0.92, shininess=58.0, metallic=0.90, fresnel_strength=0.28,
        fresnel_col=BRASS_BRIGHT,
    )
    # Antique dark-bronze crevice edge outline for crisp silhouette
    h_outline = smoothstep(2.6 * ss, 0.0, np.abs(handle_union_sdf + 0.8 * ss))
    h_lit = lerp(h_lit, BRONZE_PATINA, h_outline * 0.58)
    # Subtle inner cast shadow near weld to body
    weld_ao = smoothstep(pod_edge_r + 18.0 * ss, pod_edge_r - 2.0 * ss, x) * 0.38
    h_lit = h_lit * (1.0 - weld_ao)[..., None]

    canvas = over(canvas, make_rgba(h_lit, handle_mask))

    # =========================================================================
    # LAYER 3: Cut-Crystal Faceted Glass Stakan (Transparent Interior!)
    # =========================================================================
    sdf_in = g.inner_cavity_sdf(x, y)
    sdf_out = g.outer_glass_sdf(x, y)
    hw_out = g.outer_glass_half_w(y)
    hw_in = g.inner_half_w(y)

    # 3a. Back arc of the elliptical crystal top rim (behind liquid, flush with outer walls)
    rim_rx = g.in_rx_top + g.wall_thick * 0.42
    rim_clip = smoothstep(g.in_rx_top + g.wall_thick + 2.0 * ss, g.in_rx_top + g.wall_thick - 1.5 * ss, np.abs(x - g.cx))
    rim_d = np.hypot((x - g.cx) / rim_rx, (y - g.y_rim) / g.rim_ry)
    back_rim = smoothstep(0.11, 0.015, np.abs(rim_d - 1.0)) * smoothstep(g.y_rim + 2.0 * ss, g.y_rim - 3.0 * ss, y) * rim_clip
    back_rim_col = lerp(GLASS_EDGE, np.array([1.0, 0.99, 0.96], dtype=np.float32), 0.52)
    canvas = over(canvas, make_rgba(back_rim_col, back_rim * 0.66))

    # 3b. Thick refractive glass side walls (left & right outer crystal rim, visible above podstakannik)
    wall_mask = smoothstep(1.3, -1.3, sdf_out) * smoothstep(-1.5, 1.5, sdf_in)
    wall_mask *= smoothstep(g.y_rim - 1.0 * ss, g.y_rim + 4.0 * ss, y)
    # Wall normal across glass thickness
    wall_u = np.clip((x - g.cx) / np.maximum(hw_out, 1.0), -1.0, 1.0)
    wall_center_t = clamp01(-sdf_out / max(g.wall_thick, 1.0))  # 0 at outer edge -> 1 at inner edge
    # Crisp refractive dark edge + luminous crystal center + bright outer rim catchlight
    wall_outer_rim = smoothstep(0.24, 0.0, wall_center_t)
    wall_inner_rim = smoothstep(0.74, 1.0, wall_center_t)
    wall_mid_glow = np.exp(-((wall_center_t - 0.45) / 0.24) ** 2)
    wall_col = lerp(GLASS_EDGE, GLASS_SHADOW, (wall_outer_rim * 0.55 + wall_inner_rim * 0.38))
    wall_col = lerp(wall_col, np.array([1.0, 0.99, 0.95], dtype=np.float32), wall_mid_glow * 0.85)
    # Key light brighter on left glass wall, cool subtle reflection on right glass wall
    left_boost = smoothstep(0.0, -0.7, wall_u)
    wall_col = lerp(wall_col, GLASS_COOL, smoothstep(0.3, 0.95, wall_u) * 0.22)
    wall_alpha = wall_mask * (0.58 + 0.24 * wall_mid_glow + 0.14 * left_boost)
    canvas = over(canvas, make_rgba(wall_col, clamp01(wall_alpha)))

    # 3c. Cut-Crystal Faceted Stakan Vertical Facets (Гранёный стакан!)
    # True cylindrical angular projection across the front hemisphere:
    u_cyl = np.clip((x - g.cx) / np.maximum(hw_in + 2.0 * ss, 1.0), -0.999, 0.999)
    theta = np.arcsin(u_cyl)  # [-pi/2, +pi/2]
    in_crystal = smoothstep(1.5, -2.5, sdf_in) * smoothstep(g.y_rim + 5.0 * ss, g.y_rim + 13.0 * ss, y)

    # Classic Mukhina faceted glass: smooth un-faceted collar down to y=126, then 10 front facets
    n_facets = 10.0  # across front pi radians (~20 facets full circumference, very refined crystal!)
    facet_phase = (theta / math.pi + 0.5) * n_facets  # 0..10
    facet_frac = facet_phase - np.floor(facet_phase)  # 0..1 within each facet
    # Arched top scalloped curve on each facet where it meets the smooth upper rim band!
    arch_lift = np.sin(facet_frac * math.pi) * (8.5 * ss)
    facet_top_y = (128.0 * ss) + np.cos(theta) * (7.0 * ss) - arch_lift
    in_facet_zone = smoothstep(facet_top_y - 2.0 * ss, facet_top_y + 3.0 * ss, y) * in_crystal

    # Vertical bevel ridges between facets (bright specular micro-edge + whisper-thin refractive shadow)
    ridge_dist = np.minimum(facet_frac, 1.0 - facet_frac)
    # Foreshorten crispness cleanly using cos(theta)
    cos_th = np.cos(theta)
    ridge_hi = np.exp(-((ridge_dist - 0.04) / 0.045) ** 2) * (0.30 + 0.45 * np.exp(-((theta + 0.52) / 0.65) ** 2))
    ridge_sh = np.exp(-((ridge_dist - 0.00) / 0.028) ** 2) * 0.20

    # Arched top bevel catchlight where each crystal facet curves into the smooth upper collar
    scallop_hi = np.exp(-((y - facet_top_y) / (2.4 * ss)) ** 2) * in_crystal * (0.28 + 0.25 * cos_th)
    scallop_sh = np.exp(-((y - (facet_top_y + 2.8 * ss)) / (2.0 * ss)) ** 2) * in_crystal * 0.12

    # Gentle specular sheen varying subtly per facet (so facets read like cut crystal catching café lamp!)
    facet_idx = np.floor(facet_phase)
    facet_angle = ((facet_idx + 0.5) / n_facets - 0.5) * math.pi
    facet_spec = np.exp(-((facet_angle + 0.62) / 0.26) ** 2) * 0.26 + np.exp(-((facet_angle - 0.92) / 0.20) ** 2) * 0.14
    facet_spec_band = facet_spec * (0.45 + 0.55 * smoothstep(0.05, 0.35, facet_frac) * smoothstep(0.95, 0.65, facet_frac))

    # Composite subtle dark crystal refractive lines first (very light so interior stays crystal clear!)
    dark_crystal_a = clamp01((ridge_sh * in_facet_zone + scallop_sh) * 0.55)
    canvas = over(canvas, make_rgba(GLASS_SHADOW, dark_crystal_a))

    # Composite luminous white/warm-cream crystal facet highlights (interior middle stays ~95% transparent!)
    light_crystal_a = clamp01((ridge_hi * in_facet_zone * 0.52 + scallop_hi * 0.62 + facet_spec_band * in_facet_zone * 0.72))
    canvas = over(canvas, make_rgba(np.array([1.0, 0.985, 0.94], dtype=np.float32), light_crystal_a))

    # Primary curved vertical specular reflection ribbon (smooth glass highlight running down left side)
    spec_key_main = np.exp(-((theta + 0.68) / 0.16) ** 2) * 0.44
    spec_key_razor = np.exp(-((theta + 0.74) / 0.048) ** 2) * 0.46
    spec_right_rim = np.exp(-((theta - 0.96) / 0.09) ** 2) * 0.28
    # Subtle glass Fresnel near inner left/right walls (keeps center 100% transparent!)
    glass_fresnel = np.power(clamp01(np.abs(u_cyl)), 4.0) * 0.24

    glass_spec_a = clamp01((spec_key_main + spec_key_razor + spec_right_rim + glass_fresnel) * in_crystal * smoothstep(g.y_bot - 4.0 * ss, g.pod_y_top, y))
    canvas = over(canvas, make_rgba(np.array([1.0, 0.99, 0.95], dtype=np.float32), glass_spec_a))

    # =========================================================================
    # LAYER 4: Ornate Antique Brushed-Brass Podstakannik (Lower ~52%, Filigree Arches!)
    # =========================================================================
    pod_hw = g.pod_half_w(y)
    u_pod = np.clip((x - g.cx) / np.maximum(pod_hw, 1.0), -0.999, 0.999)
    th_pod = np.arcsin(u_pod)  # [-pi/2, +pi/2]
    cos_pod = np.cos(th_pod)

    # Cylindrical 3D curved horizontal baseline so rings & arches wrap authentically around the glass!
    y_cyl_offset = cos_pod * g.pod_sag
    y_flat = y - y_cyl_offset  # "unwrapped" vertical coordinate along the brass cylinder

    # Outer podstakannik silhouette mask (y_flat from 238 to 424)
    pod_side_sdf = np.abs(x - g.cx) - pod_hw
    pod_top_sdf = (g.pod_y_top - 2.0 * ss) - y_flat
    pod_bot_sdf = y_flat - (g.pod_y_bot - 6.0 * ss)
    pod_outer_sdf = np.maximum(pod_side_sdf, np.maximum(pod_top_sdf, pod_bot_sdf))
    pod_silhouette = smoothstep(1.3, -1.3, pod_outer_sdf)

    # --- 4a. Graceful Arched Filigree Window Cutouts (Transparent so coffee shines through!) ---
    # 5 arched Russian railway Gothic/Art-Nouveau windows across front hemisphere [-pi/2, +pi/2]
    n_arches = 5
    arch_centers = np.linspace(-math.pi * 0.42, math.pi * 0.42, n_arches)
    arch_half_th = 0.165  # angular half-width of each window cutout
    arch_y_bot = 376.0 * ss  # flat bottom sill of window (above lower beaded ring)
    arch_y_spring = 312.0 * ss  # where vertical sides curve into pointed/rounded lancet arch
    arch_y_peak = 272.0 * ss  # graceful apex just beneath the upper beaded crown ring

    # Compute union SDF of all 5 arched window cutouts (negative INSIDE the transparent window hole!)
    cutout_sdf = np.full((h, w), 999.0, dtype=np.float32)
    for idx_a, th_c in enumerate(arch_centers):
        # Center arch slightly grander/taller for aristocratic balance
        is_center = (idx_a == n_arches // 2)
        hw_th = arch_half_th * (1.14 if is_center else 0.96)
        y_pk = arch_y_peak - (5.0 * ss if is_center else 0.0)
        y_sp = arch_y_spring - (3.0 * ss if is_center else 0.0)

        # Convert angular delta into pixel-space distance (accounting for cylindrical foreshortening)
        d_th = np.abs(th_pod - th_c)
        # Normalized arch width shrinks smoothly from springline to pointed lancet apex
        t_arch = clamp01((y_sp - y_flat) / max(y_sp - y_pk, 1.0))
        # Pointed Gothic-Russian lancet curve (graceful ogee/arch profile)
        arch_w_at_y = hw_th * np.power(np.maximum(0.0, 1.0 - (t_arch ** 1.65)), 0.62)

        # Convert angular distance to approximate pixels on cylinder surface
        px_scale = pod_hw * np.maximum(cos_pod, 0.28)
        d_arch_x = (d_th - arch_w_at_y) * px_scale
        d_arch_top = y_pk - y_flat
        d_arch_bot = y_flat - arch_y_bot
        # Slight rounded bottom sill corners
        d_win = np.maximum(d_arch_x, np.maximum(d_arch_top, d_arch_bot))
        cutout_sdf = np.minimum(cutout_sdf, d_win)

    # Also add small circular pierced filigree medallions in the upper spandrels between arches!
    spandrel_sdf = np.full((h, w), 999.0, dtype=np.float32)
    for i_sp in range(n_arches - 1):
        th_mid = 0.5 * (arch_centers[i_sp] + arch_centers[i_sp + 1])
        sp_y = 278.0 * ss
        px_dx = (th_pod - th_mid) * pod_hw * np.maximum(cos_pod, 0.25)
        px_dy = y_flat - sp_y
        d_sp = np.hypot(px_dx, px_dy) - (5.2 * ss)
        spandrel_sdf = np.minimum(spandrel_sdf, d_sp)

    # Combine main arched cutouts + spandrel eyelets
    all_holes_sdf = np.minimum(cutout_sdf, spandrel_sdf)

    # Final brass body alpha: inside outer silhouette AND outside transparent filigree holes!
    brass_body_mask = pod_silhouette * smoothstep(-1.2, 1.2, all_holes_sdf)

    # --- 4b. Rich Embossed 3D Relief Heightfield on the Brass Podstakannik ---
    # 1) Upper beaded crown molding (y_flat ~ 238..266)
    top_lip_ridge = np.exp(-((y_flat - 242.5 * ss) / (3.8 * ss)) ** 2) * 0.95
    top_groove_1 = -np.exp(-((y_flat - 248.5 * ss) / (2.0 * ss)) ** 2) * 0.55
    # Row of embossed beaded pearl dots (жемчужник) around upper collar!
    n_beads_top = 22
    bead_th_phase = ((th_pod / math.pi + 0.5) * n_beads_top) % 1.0 - 0.5
    bead_dx = bead_th_phase * (math.pi / n_beads_top) * pod_hw * np.maximum(cos_pod, 0.25)
    bead_dy_top = y_flat - 254.0 * ss
    top_beads = smoothstep(3.8 * ss, 0.6 * ss, np.hypot(bead_dx, bead_dy_top)) * 0.85
    top_fillet = np.exp(-((y_flat - 261.5 * ss) / (2.5 * ss)) ** 2) * 0.65

    # 2) Raised sculptural border molding hugging every filigree arch & spandrel cutout!
    arch_bevel = np.exp(-((all_holes_sdf - 3.6 * ss) / (2.8 * ss)) ** 2) * 0.88
    arch_inner_chamfer = smoothstep(0.0, 2.2 * ss, all_holes_sdf) * 0.35

    # 3) Slender fluted vertical pilaster ribs between the arches
    pilaster_relief = np.zeros((h, w), dtype=np.float32)
    for i_sp in range(n_arches - 1):
        th_mid = 0.5 * (arch_centers[i_sp] + arch_centers[i_sp + 1])
        px_dx = (th_pod - th_mid) * pod_hw * np.maximum(cos_pod, 0.25)
        in_pil_y = smoothstep(288.0 * ss, 296.0 * ss, y_flat) * smoothstep(378.0 * ss, 370.0 * ss, y_flat)
        pilaster_relief += np.exp(-((px_dx) / (3.2 * ss)) ** 2) * in_pil_y * 0.52

    # 4) Lower beaded waist ring (y_flat ~ 380..402)
    waist_top_fillet = np.exp(-((y_flat - 383.0 * ss) / (2.5 * ss)) ** 2) * 0.68
    bead_dy_bot = y_flat - 390.5 * ss
    bot_beads = smoothstep(3.6 * ss, 0.6 * ss, np.hypot(bead_dx, bead_dy_bot)) * 0.80
    waist_groove = -np.exp(-((y_flat - 397.0 * ss) / (2.2 * ss)) ** 2) * 0.58

    # 5) Sculpted stepped ogee pedestal foot (y_flat ~ 400..434) with ornate center emblem
    foot_step_1 = np.exp(-((y_flat - 405.0 * ss) / (4.2 * ss)) ** 2) * 0.78
    foot_cove = -np.exp(-((y_flat - 414.5 * ss) / (4.0 * ss)) ** 2) * 0.44
    foot_lip = np.exp(-((y_flat - 426.0 * ss) / (4.5 * ss)) ** 2) * 0.96
    # Embossed diamond-rosette ornament centered on the lower pedestal apron (front center)
    emblem_d = np.hypot((th_pod * pod_hw) / (15.0 * ss), (y_flat - 408.0 * ss) / (7.5 * ss))
    emblem_relief = smoothstep(1.0, 0.15, emblem_d) * 0.55

    # Combine full embossed relief heightfield
    relief = (
        top_lip_ridge
        + top_groove_1
        + top_beads
        + top_fillet
        + arch_bevel
        + arch_inner_chamfer
        + pilaster_relief
        + waist_top_fillet
        + bot_beads
        + waist_groove
        + foot_step_1
        + foot_cove
        + foot_lip
        + emblem_relief
    )
    relief = blur_array(clamp01((relief + 0.65) / 2.2), 0.7 * ss) * 2.2 - 0.65

    # Compute 3D cylindrical base normal + perturbed relief gradient normal!
    rgy, rgx = np.gradient(relief * 7.5 * ss)
    # Cylindrical normal: nx = sin(theta), nz = cos(theta), slight downward tilt on flared foot
    foot_slope_ny = smoothstep(398.0 * ss, 424.0 * ss, y_flat) * (-0.28)
    bnx, bny, bnz = norm3(
        np.sin(th_pod) * 0.92 - rgx * 0.34,
        foot_slope_ny - rgy * 0.36,
        np.maximum(0.18, cos_pod * 0.96),
    )

    # Antique brass albedo with subtle patina darkening inside recessed grooves & filigree crevices
    patina_mask = clamp01(
        smoothstep(0.15, -0.45, relief) * 0.72
        + smoothstep(4.5 * ss, 0.0, all_holes_sdf) * 0.32
        + (brass_patina_n - 0.5) * 0.22
    )
    brass_albedo = lerp(BRASS_GOLD, BRONZE_MID, patina_mask * 0.68)
    brass_albedo = lerp(brass_albedo, BRASS_BRIGHT, smoothstep(0.75, 1.45, relief) * 0.35)
    # Brushed horizontal metallic sheen micro-variation
    brass_albedo = clamp01(brass_albedo * (0.94 + 0.08 * brass_brush_h[..., None]))

    brass_lit = shade_blinn_phong(
        brass_albedo, bnx, bny, bnz,
        ambient=0.22,
        wrap=0.24,
        spec_strength=0.96,
        shininess=56.0,
        metallic=0.90,
        fresnel_strength=0.30,
        fresnel_col=BRASS_BRIGHT,
    )

    # Crisp dark antique bronze AO outline along outer silhouette and inner filigree edges
    outer_edge_ao = smoothstep(2.4 * ss, 0.0, np.abs(pod_outer_sdf + 0.6 * ss)) * 0.62
    hole_edge_ao = smoothstep(2.2 * ss, 0.0, np.abs(all_holes_sdf - 0.6 * ss)) * 0.56
    # Subtle inner thickness bevel visible inside the filigree windows (3D cast metal thickness!)
    hole_thickness_mask = pod_silhouette * smoothstep(1.2, -1.2, all_holes_sdf) * smoothstep(-4.8 * ss, -0.5 * ss, all_holes_sdf)
    # Shift slightly opposite to light to reveal inner bronze wall thickness
    brass_lit = lerp(brass_lit, BRONZE_PATINA, clamp01(outer_edge_ao + hole_edge_ao))
    # Subtle cast AO shadow at very bottom where foot meets walnut saucer
    foot_bottom_ao = smoothstep(424.0 * ss, 435.0 * ss, y_flat) * 0.45
    brass_lit = brass_lit * (1.0 - foot_bottom_ao)[..., None]

    # Render tiny inner-cutout bronze bevel thickness inside arches (adds extraordinary 3D depth!)
    inner_bevel_col = lerp(BRONZE_PATINA, BRONZE_MID, clamp01(0.45 + 0.45 * np.sin(th_pod)))
    canvas = over(canvas, make_rgba(inner_bevel_col, hole_thickness_mask * 0.72))

    # Composite the main sculpted brass podstakannik!
    canvas = over(canvas, make_rgba(brass_lit, brass_body_mask))

    # =========================================================================
    # LAYER 5: Crisp Foreground Crystal Glass Rim Lip (Over Everything!)
    # =========================================================================
    front_rim = smoothstep(0.115, 0.015, np.abs(rim_d - 1.0)) * smoothstep(g.y_rim - 2.5 * ss, g.y_rim + 2.5 * ss, y) * rim_clip
    # Crisp luminous top edge highlight + subtle dark refractive under-edge
    rim_core = smoothstep(0.065, 0.0, np.abs(rim_d - 0.995)) * front_rim
    rim_under_sh = smoothstep(0.065, 0.0, np.abs(rim_d - 1.045)) * front_rim
    front_rim_col = lerp(GLASS_EDGE, np.array([1.0, 0.995, 0.96], dtype=np.float32), 0.75 + 0.25 * rim_core)
    front_rim_col = lerp(front_rim_col, GLASS_SHADOW, rim_under_sh * 0.38)
    canvas = over(canvas, make_rgba(front_rim_col, clamp01(front_rim * (0.80 + 0.20 * rim_core))))

    # Tiny bright specular jewel glints on upper-left glass rim and upper-left brass crown bead
    glint_glass = np.exp(-(((x - (g.cx - 64.0 * ss)) / (14.0 * ss)) ** 2 + ((y - (g.y_rim + 10.5 * ss)) / (3.2 * ss)) ** 2))
    canvas = over(canvas, make_rgba(np.array([1.0, 1.0, 0.98], dtype=np.float32), glint_glass * 0.85))

    glint_brass = np.exp(-(((x - (g.cx - 52.0 * ss)) / (11.0 * ss)) ** 2 + ((y - (250.0 * ss)) / (4.2 * ss)) ** 2))
    canvas = over(canvas, make_rgba(np.array([1.0, 0.97, 0.86], dtype=np.float32), glint_brass * 0.72))

    return downsample_lanczos(canvas, g.tw, g.th)


# ---------------------------------------------------------------------------
# 3. Generate ui_steam_wisp.png (256x256 RGBA)
# ---------------------------------------------------------------------------


def generate_steam_wisp() -> Image.Image:
    """
    256x256 RGBA (2x supersampled from 512x512):
    Delicate painterly translucent S-curved curling warm-white steam tendril with
    slender convective filaments, organic vapor curls, and feathered Gaussian edges.
    Zero hard edges, zero box borders!
    """
    tw, th, ss = 256, 256, 2
    w, h = tw * ss, th * ss
    x, y = make_grid(w, h)

    # Normalized coords u in [0,1] (left->right), t in [0,1] (bottom->top!)
    u = x / w
    t = 1.0 - (y / h)  # 0 at bottom, 1 at top

    # Smooth multi-octave fBm convective turbulence fields
    n_warp_x = fbm_noise(h, w, seed=711, octaves=(4, 8, 16, 32)) - 0.5
    n_warp_y = fbm_noise(h, w, seed=712, octaves=(4, 8, 16, 32)) - 0.5
    n_vapor = fbm_noise(h, w, seed=713, octaves=(6, 12, 24, 48))
    n_wispy = fbm_noise(h, w, seed=714, octaves=(8, 18, 36))

    # Gentle convective domain warp that opens up as the steam rises
    warp_amt = 0.032 + 0.088 * (t ** 1.25)
    uw = u + n_warp_x * warp_amt
    tw_y = clamp01(t + n_warp_y * (warp_amt * 0.55))

    # 1) Primary graceful S-curved steam tendril (slender at base, sweeping S-curl, feathering wide at top)
    spine_main = (
        0.50
        + 0.175 * np.sin(tw_y * 2.25 * math.pi - 0.55) * (0.32 + 0.68 * tw_y)
        + 0.030 * np.sin(tw_y * 4.10 * math.pi + 0.40) * (tw_y ** 1.1)
    )
    # Slender graceful width: razor-thin vapor neck at bottom -> soft curling ribbon -> dreamy cloud wisp at top
    rad_main = 0.022 + 0.048 * np.sin(clamp01(tw_y) * math.pi * 0.88) + 0.058 * (tw_y ** 1.65)
    d_main = np.abs(uw - spine_main) / np.maximum(rad_main, 0.015)
    strand_main = np.exp(-(d_main ** 2) * 1.95) * (0.95 - 0.35 * (tw_y ** 1.3))

    # 2) Delicate secondary braided filament peeling gently off the middle bend into an airy curl
    spine_sub1 = (
        0.50
        + 0.145 * np.sin(tw_y * 2.10 * math.pi + 0.55) * (0.28 + 0.72 * tw_y)
        - 0.055 * (tw_y ** 1.45)
    )
    rad_sub1 = 0.018 + 0.042 * np.sin(clamp01(tw_y) * math.pi * 0.95) + 0.045 * (tw_y ** 1.6)
    d_sub1 = np.abs(uw - spine_sub1) / np.maximum(rad_sub1, 0.015)
    strand_sub1 = np.exp(-(d_sub1 ** 2) * 2.15) * 0.58 * smoothstep(0.14, 0.38, tw_y)

    # 3) Wispy upper tail curl drifting gracefully at the top of the S-curve
    spine_sub2 = (
        0.50
        + 0.200 * np.sin(tw_y * 1.75 * math.pi - 1.35) * (0.40 + 0.60 * tw_y)
        + 0.065 * (tw_y ** 1.5)
    )
    rad_sub2 = 0.030 + 0.062 * (tw_y ** 1.2)
    d_sub2 = np.abs(uw - spine_sub2) / np.maximum(rad_sub2, 0.018)
    strand_sub2 = np.exp(-(d_sub2 ** 2) * 1.75) * 0.40 * smoothstep(0.35, 0.64, tw_y)

    # Combine filaments with airy non-bloating union (soft screen-like blend instead of heavy clamping)
    raw_density = 1.0 - (1.0 - clamp01(strand_main * 0.85)) * (1.0 - clamp01(strand_sub1 * 0.60)) * (1.0 - clamp01(strand_sub2 * 0.45))

    # Vertical envelope: thin whisper rising from bottom, lush curl in middle, evaporating mist at top
    v_env = smoothstep(0.05, 0.22, t) * smoothstep(0.95, 0.44, t)

    # Organic misty breakup (real vapor has feathery translucent pockets, not flat solid opacity!)
    vapor_mod = 0.48 + 0.64 * n_vapor + 0.26 * (n_wispy - 0.5)
    density = clamp01(raw_density * v_env * vapor_mod)

    # Multi-scale Gaussian feathering: crisp delicate curling core + dreamy soft misty veil
    core_soft = blur_array(density, 3.0 * ss)
    halo_soft = blur_array(density, 10.5 * ss)
    mist_soft = blur_array(density, 22.0 * ss)
    alpha = clamp01(core_soft * 0.64 + halo_soft * 0.34 + mist_soft * 0.16)

    # Strict smooth margin falloff so EVERY border pixel (within ~15px of edges in 256px) is GUARANTEED alpha == 0!
    margin_x = smoothstep(0.06, 0.19, u) * smoothstep(0.94, 0.81, u)
    margin_y = smoothstep(0.055, 0.18, t) * smoothstep(0.945, 0.80, t)
    alpha = clamp01(alpha * margin_x * margin_y)

    # Normalize peak gracefully to ~0.84 so Unity's 0..0.55 alpha curve renders lush, airy, clearly visible steam
    peak = float(np.max(alpha))
    if peak > 1e-4:
        alpha = clamp01((alpha / peak) * 0.85) * margin_x * margin_y

    # Luminous warm-ivory RGB (bright pearl-white in filament core, warm cream mist in outer halo)
    col_core = np.array([1.00, 0.992, 0.972], dtype=np.float32)
    col_halo = np.array([0.96, 0.935, 0.885], dtype=np.float32)
    rgb = lerp(col_halo, col_core, smoothstep(0.10, 0.62, core_soft))

    rgba = make_rgba(rgb, alpha)
    return downsample_lanczos(rgba, tw, th)


# ---------------------------------------------------------------------------
# Visual Verification Contact Sheet (Optional --preview PATH)
# ---------------------------------------------------------------------------


def build_preview_sheet(
    overlay_img: Image.Image,
    mask_img: Image.Image,
    wisp_img: Image.Image,
    out_path: Path,
) -> None:
    """Compose a realistic dark-oak cafe inspection sheet showing mug + masked layers + rising steam."""
    pw, ph = 1600, 960
    # Warm dark cafe wood backdrop
    bg_rgb = woodgrain_rgb(ph, pw, hex_rgb("#1C1009"), hex_rgb("#2C1A10"), hex_rgb("#3C2416"), seed=99, scale_y=0.04)
    # Subtle warm lantern vignette
    gx, gy = make_grid(pw, ph)
    vig = 1.0 - 0.38 * clamp01(np.hypot((gx - pw * 0.5) / (pw * 0.65), (gy - ph * 0.45) / (ph * 0.65)))
    bg_rgb = clamp01(bg_rgb * (0.72 + 0.35 * vig[..., None]))
    sheet = Image.fromarray(np.clip(bg_rgb * 255.0, 0, 255).astype(np.uint8), "RGB").convert("RGBA")

    mask_a = np.asarray(mask_img.split()[3], dtype=np.float32) / 255.0

    def render_mug_state(base_hex: Optional[str], liq_hex: Optional[str], add_hex: Optional[str], steam_mode: str) -> Image.Image:
        comp = Image.new("RGBA", (512, 620), (0, 0, 0, 0))
        # Build masked liquid layers inside 512x512 matching Unity anchors:
        # Base: y_anchor 0.18..0.48 -> y_img 420..266
        # Liquid: y_anchor 0.46..0.76 -> y_img 276..123
        # AddIn: y_anchor 0.74..0.86 -> y_img 133..72
        liq_arr = np.zeros((512, 512, 4), dtype=np.float32)
        if base_hex:
            c = hex_rgb(base_hex)
            liq_arr[266:420, :, :3] = c
            liq_arr[266:420, :, 3] = 1.0
        if liq_hex:
            c = hex_rgb(liq_hex)
            liq_arr[123:276, :, :3] = c
            liq_arr[123:276, :, 3] = 1.0
        if add_hex:
            c = hex_rgb(add_hex)
            liq_arr[72:133, :, :3] = c
            liq_arr[72:133, :, 3] = 1.0

        # Apply Unity Mask clipping
        liq_arr[..., 3] *= mask_a
        liq_pil = to_pil(liq_arr)

        # Paste masked liquid at y=108, then glass+podstakannik overlay on top!
        comp.alpha_composite(liq_pil, (0, 108))
        comp.alpha_composite(overlay_img, (0, 108))

        # Add 3 staggered rising curling steam wisps above the rim!
        if steam_mode != "none":
            tint = (255, 224, 132) if steam_mode == "perfect" else (248, 242, 230)
            wisp_specs = [
                (118, 12, 130, 180, -7, 0.46),
                (172, -16, 152, 204, 5, 0.56),
                (232, 18, 126, 174, -5, 0.42),
            ]
            for wx, wy, ww, wh, rot, op in wisp_specs:
                w_resized = wisp_img.resize((ww, wh), Image.Resampling.LANCZOS).rotate(
                    rot, resample=Image.Resampling.BICUBIC, expand=True
                )
                w_arr = np.asarray(w_resized, dtype=np.float32) / 255.0
                w_arr[..., 0] *= tint[0] / 255.0
                w_arr[..., 1] *= tint[1] / 255.0
                w_arr[..., 2] *= tint[2] / 255.0
                w_arr[..., 3] *= op
                comp.alpha_composite(to_pil(w_arr), (wx, max(0, wy)))
        return comp

    # Row 1: 3 Drink States with Mug + Steam
    c1 = render_mug_state("#32180C", None, None, "normal")
    c2 = render_mug_state("#3B1C0E", "#EBDAC5", "#C9853A", "normal")
    c3 = render_mug_state("#2B140A", "#D9A05B", "#FFF4DF", "perfect")

    sheet.alpha_composite(c1.resize((420, 508), Image.Resampling.LANCZOS), (40, 60))
    sheet.alpha_composite(c2.resize((420, 508), Image.Resampling.LANCZOS), (510, 60))
    sheet.alpha_composite(c3.resize((420, 508), Image.Resampling.LANCZOS), (980, 60))

    # Row 2: Solo assets inspection (Mask, Overlay+Mask alignment check, Solo Steam Wisp)
    # 2a. Mask solo
    sheet.alpha_composite(mask_img.resize((280, 280), Image.Resampling.LANCZOS), (90, 630))

    # 2b. Alignment check (cyan mask behind overlay)
    align_arr = np.zeros((512, 512, 4), dtype=np.float32)
    align_arr[..., 0] = 0.20
    align_arr[..., 1] = 0.85
    align_arr[..., 2] = 0.90
    align_arr[..., 3] = mask_a * 0.72
    align_pil = to_pil(align_arr)
    align_pil.alpha_composite(overlay_img)
    sheet.alpha_composite(align_pil.resize((280, 280), Image.Resampling.LANCZOS), (450, 630))

    # 2c. Solo steam wisp on dark wood (showing zero box edges!)
    sheet.alpha_composite(wisp_img.resize((280, 280), Image.Resampling.LANCZOS), (820, 630))

    # 2d. Empty crystal mug solo
    sheet.alpha_composite(overlay_img.resize((280, 280), Image.Resampling.LANCZOS), (1180, 630))

    draw = ImageDraw.Draw(sheet)
    labels = [
        (110, 24, "1. Espresso Base (Filigree Windows)"),
        (580, 24, "2. Layered Latte + Normal Steam"),
        (1040, 24, "3. Perfect Brew + Golden Steam"),
        (120, 598, "4. ui_mug_layer_mask"),
        (465, 598, "5. Mask <-> Overlay Alignment"),
        (850, 598, "6. ui_steam_wisp (Solo)"),
        (1205, 598, "7. ui_mug_glass_overlay (Empty)"),
    ]
    for lx, ly, txt in labels:
        draw.text((lx, ly), txt, fill=(244, 224, 186, 255))

    out_path.parent.mkdir(parents=True, exist_ok=True)
    sheet.convert("RGB").save(out_path, "PNG")


# ---------------------------------------------------------------------------
# Main Entrypoint
# ---------------------------------------------------------------------------


def main() -> None:
    parser = argparse.ArgumentParser(description="Generate v4 podstakannik mug, mask, and curling steam PNGs.")
    parser.add_argument("--preview", type=str, default="", help="Optional path to save a visual verification sheet PNG.")
    args = parser.parse_args()

    t0 = time.perf_counter()
    BRASS_DIR.mkdir(parents=True, exist_ok=True)

    print("Generating ui_mug_layer_mask.png (512x512 RGBA, 2x supersampled)...")
    mask_img = generate_mug_layer_mask()
    mask_path = BRASS_DIR / "ui_mug_layer_mask.png"
    mask_img.save(mask_path, "PNG", optimize=True)

    print("Generating ui_mug_glass_overlay.png (512x512 RGBA, 2x supersampled)...")
    overlay_img = generate_mug_glass_overlay()
    overlay_path = BRASS_DIR / "ui_mug_glass_overlay.png"
    overlay_img.save(overlay_path, "PNG", optimize=True)

    print("Generating ui_steam_wisp.png (256x256 RGBA, 2x supersampled)...")
    wisp_img = generate_steam_wisp()
    wisp_path = BRASS_DIR / "ui_steam_wisp.png"
    wisp_img.save(wisp_path, "PNG", optimize=True)

    if args.preview:
        preview_path = Path(args.preview)
        print(f"Building visual verification sheet -> {preview_path} ...")
        build_preview_sheet(overlay_img, mask_img, wisp_img, preview_path)

    dt = time.perf_counter() - t0
    print(f"Done in {dt:.2f}s.")
    print(f"  - {mask_path} ({mask_img.size[0]}x{mask_img.size[1]})")
    print(f"  - {overlay_path} ({overlay_img.size[0]}x{overlay_img.size[1]})")
    print(f"  - {wisp_path} ({wisp_img.size[0]}x{wisp_img.size[1]})")


if __name__ == "__main__":
    main()
