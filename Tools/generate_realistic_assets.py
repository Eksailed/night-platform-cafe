#!/usr/bin/env python3
"""
Night Platform Cafe — Realistic Painterly 3D-Shaded Asset Generator
===================================================================
Generates 2x supersampled, analytically 3D-lit (Blinn-Phong + Fresnel +
refraction + organic fBm textures) RGBA PNG assets:

  1. 30 Realistic Painterly Ingredient & Upgrade Icons (256x256 RGBA)
     -> Assets/_Project/Art/UI/Icons/
  2. 10 Realistic Illustrated Drink Cup Pictures (384x384 RGBA)
     -> Assets/_Project/Art/UI/Drinks/
  3. 5 Tactile UI Structural Sprites (9-slice ready RGBA)
     -> Assets/_Project/Art/UI/Brass/
  4. Optional high-res visual contact sheet PNG for inspection.

Usage:
  python Tools/generate_realistic_assets.py [--sheet PATH]
"""

from __future__ import annotations

import argparse
import math
import time
from pathlib import Path
from typing import Callable, Optional, Sequence, Tuple

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

# ---------------------------------------------------------------------------
# Paths
# ---------------------------------------------------------------------------

REPO_ROOT = Path(__file__).resolve().parent.parent
ICONS_DIR = REPO_ROOT / "Assets" / "_Project" / "Art" / "UI" / "Icons"
DRINKS_DIR = REPO_ROOT / "Assets" / "_Project" / "Art" / "UI" / "Drinks"
BRASS_DIR = REPO_ROOT / "Assets" / "_Project" / "Art" / "UI" / "Brass"

# ---------------------------------------------------------------------------
# Color & Math Utilities
# ---------------------------------------------------------------------------


def hex_rgb(h: str) -> np.ndarray:
    h = h.lstrip("#")
    return np.array(
        [int(h[0:2], 16) / 255.0, int(h[2:4], 16) / 255.0, int(h[4:6], 16) / 255.0],
        dtype=np.float32,
    )


def rgb(r: int, g: int, b: int) -> np.ndarray:
    return np.array([r / 255.0, g / 255.0, b / 255.0], dtype=np.float32)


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


def brushed_noise(h: int, w: int, seed: int = 11, streak: int = 18, axis: int = 1) -> np.ndarray:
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
    scale_y: float = 0.14,
    vertical: bool = False,
) -> np.ndarray:
    if vertical:
        col = woodgrain_rgb(w, h, c_dark, c_mid, c_warm, seed=seed, scale_y=scale_y, vertical=False)
        return np.transpose(col, (1, 0, 2)).copy()
    x, y = make_grid(w, h)
    rng = np.random.default_rng(seed)
    warp = (
        np.sin(x * 0.011 + seed) * 2.4
        + np.sin(x * 0.029 + y * 0.014 + seed * 1.7) * 1.2
    )
    rings = np.sin((y + warp) * scale_y) * 0.5 + 0.5
    rings2 = np.sin((y * 1.85 - warp * 0.65) * scale_y + 1.3) * 0.5 + 0.5
    grain = 0.65 * (rings ** 1.35) + 0.35 * rings2
    fibers = rng.standard_normal((h, w)).astype(np.float32)
    fibers = blur_1d_axis(fibers, 12, axis=1)
    fibers = np.clip(fibers / (float(np.std(fibers)) * 2.4 + 1e-6), -1.0, 1.0)
    t = clamp01(grain * 0.78 + fibers * 0.18 + 0.10)
    col = lerp(c_dark, c_mid, smoothstep(0.0, 0.55, t))
    col = lerp(col, c_warm, smoothstep(0.55, 1.0, t))
    return clamp01(col)


# ---------------------------------------------------------------------------
# Canvas & Compositing Helpers
# ---------------------------------------------------------------------------


def to_pil(arr: np.ndarray) -> Image.Image:
    clean = np.nan_to_num(arr, nan=0.0, posinf=1.0, neginf=0.0)
    return Image.fromarray(np.clip(clean * 255.0, 0, 255).astype(np.uint8), "RGBA")


def from_pil(img: Image.Image) -> np.ndarray:
    return np.asarray(img.convert("RGBA"), dtype=np.float32) / 255.0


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


def add_drop_shadow(
    canvas: np.ndarray,
    dx: float = 0.0,
    dy: float = 14.0,
    blur: float = 16.0,
    opacity: float = 0.42,
    tint: Tuple[float, float, float] = (0.09, 0.04, 0.02),
) -> np.ndarray:
    h, w, _ = canvas.shape
    a_im = Image.fromarray(np.clip(canvas[..., 3] * 255.0, 0, 255).astype(np.uint8), "L")
    sh = Image.new("L", (w, h), 0)
    sh.paste(a_im, (int(round(dx)), int(round(dy))))
    sh = sh.filter(ImageFilter.GaussianBlur(blur))
    sh_a = (np.asarray(sh, dtype=np.float32) / 255.0) * opacity
    sh_rgba = make_rgba(np.array(tint, dtype=np.float32), sh_a)
    return over(sh_rgba, canvas)


def add_contact_ellipse_shadow(
    canvas: np.ndarray,
    cx: float,
    cy: float,
    rx: float,
    ry: float,
    opacity: float = 0.48,
    blur: float = 10.0,
    tint: Tuple[float, float, float] = (0.08, 0.035, 0.018),
) -> np.ndarray:
    h, w, _ = canvas.shape
    x, y = make_grid(w, h)
    d = np.hypot((x - cx) / max(rx, 1.0), (y - cy) / max(ry, 1.0))
    a = smoothstep(1.15, 0.2, d) * opacity
    a = blur_array(a, blur)
    sh = make_rgba(np.array(tint, dtype=np.float32), a)
    return over(sh, canvas)


# ---------------------------------------------------------------------------
# Analytical 3D Blinn-Phong + Fresnel Lighting Engine
# ---------------------------------------------------------------------------

# Warm cozy cafe lighting rig
KEY_DIR = np.array([-0.48, -0.60, 0.64], dtype=np.float32)
KEY_DIR /= np.linalg.norm(KEY_DIR)
KEY_COL = np.array([1.08, 0.98, 0.84], dtype=np.float32)

FILL_DIR = np.array([0.70, 0.15, 0.70], dtype=np.float32)
FILL_DIR /= np.linalg.norm(FILL_DIR)
FILL_COL = np.array([0.52, 0.66, 0.86], dtype=np.float32)  # cool night-platform bounce

BOUNCE_DIR = np.array([0.05, 0.86, 0.50], dtype=np.float32)
BOUNCE_DIR /= np.linalg.norm(BOUNCE_DIR)
BOUNCE_COL = np.array([0.55, 0.34, 0.16], dtype=np.float32)  # warm oak counter bounce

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
    spec_strength: float = 0.45,
    shininess: float = 42.0,
    metallic: float = 0.0,
    fresnel_strength: float = 0.22,
    fresnel_col: Optional[np.ndarray] = None,
    sss_strength: float = 0.0,
    sss_col: Optional[np.ndarray] = None,
) -> np.ndarray:
    """Painterly 3D Blinn-Phong + wrap diffuse + Fresnel + optional SSS shading."""
    if albedo.ndim == 1:
        albedo = np.broadcast_to(albedo[None, None, :], nx.shape + (3,)).copy()

    # Wrap diffuse for rich painterly falloff (no harsh black Terminator)
    ndotl = nx * KEY_DIR[0] + ny * KEY_DIR[1] + nz * KEY_DIR[2]
    diff_key = clamp01((ndotl + wrap) / (1.0 + wrap))
    # Subtle warm-to-cool shadow shift
    diff_fill = clamp01(nx * FILL_DIR[0] + ny * FILL_DIR[1] + nz * FILL_DIR[2])
    diff_bounce = clamp01(nx * BOUNCE_DIR[0] + ny * BOUNCE_DIR[1] + nz * BOUNCE_DIR[2])

    # Specular (key + subtle rim fill)
    ndoth = clamp01(nx * HALF_KEY[0] + ny * HALF_KEY[1] + nz * HALF_KEY[2])
    spec_key = (ndoth ** shininess) * spec_strength
    # Secondary broader satin lobe for richness
    spec_broad = (ndoth ** max(6.0, shininess * 0.22)) * (spec_strength * 0.24)

    ndoth_f = clamp01(nx * HALF_FILL[0] + ny * HALF_FILL[1] + nz * HALF_FILL[2])
    spec_fill = (ndoth_f ** max(10.0, shininess * 0.45)) * (spec_strength * 0.22)

    # Metallic vs dielectric specular tint
    spec_tint = lerp(np.array([1.0, 0.97, 0.92], dtype=np.float32), albedo * 1.25, metallic)

    # Diffuse contribution (metals have lower diffuse, stronger tinted specular/env)
    diff_scale = 1.0 - 0.58 * metallic
    lit = albedo * (
        ambient
        + diff_scale * (
            diff_key[..., None] * KEY_COL * 0.88
            + diff_fill[..., None] * FILL_COL * 0.26
            + diff_bounce[..., None] * BOUNCE_COL * 0.24
        )
    )

    # Metallic anisotropic-like environment bands along normal direction
    if metallic > 0.1:
        env_t = clamp01(0.5 + 0.5 * (nx * 0.72 - ny * 0.48))
        env_band = (
            np.exp(-((env_t - 0.22) / 0.08) ** 2) * 0.95
            + np.exp(-((env_t - 0.62) / 0.16) ** 2) * 0.42
            + np.exp(-((env_t - 0.88) / 0.07) ** 2) * 0.55
        )
        lit = lit + albedo * env_band[..., None] * (0.58 * metallic) * KEY_COL

    lit = lit + spec_tint * (spec_key + spec_broad)[..., None] * KEY_COL
    lit = lit + spec_tint * spec_fill[..., None] * FILL_COL

    # Fresnel rim glow
    if fresnel_strength > 0.0:
        fres = (clamp01(1.0 - clamp01(nz)) ** 2.8) * fresnel_strength
        fc = fresnel_col if fresnel_col is not None else np.array([1.0, 0.92, 0.78], dtype=np.float32)
        lit = lit + fres[..., None] * fc

    # Subsurface scattering (translucent fruits, leaves, foam, wax, ginger)
    if sss_strength > 0.0:
        sss = clamp01(0.45 - ndotl * 0.4 + (1.0 - nz) * 0.55) * sss_strength
        sc = sss_col if sss_col is not None else albedo * 1.35
        lit = lit + sss[..., None] * sc

    return clamp01(lit)


# ---------------------------------------------------------------------------
# 3D Sculpted Mask / SDF Heightfield Renderer
# ---------------------------------------------------------------------------


def shade_mask_3d(
    mask: np.ndarray,
    albedo: np.ndarray,
    *,
    bevel_blur: float = 14.0,
    height_scale: float = 2.6,
    dome_power: float = 0.55,
    ambient: float = 0.25,
    wrap: float = 0.30,
    spec_strength: float = 0.42,
    shininess: float = 36.0,
    metallic: float = 0.0,
    fresnel_strength: float = 0.20,
    fresnel_col: Optional[np.ndarray] = None,
    sss_strength: float = 0.0,
    sss_col: Optional[np.ndarray] = None,
    bump: Optional[np.ndarray] = None,
    bump_strength: float = 0.35,
    rim_darken: float = 0.18,
) -> np.ndarray:
    """Turn any 2D soft mask [0..1] into a genuinely 3D-shaded volumetric RGBA layer."""
    alpha = clamp01(mask)
    # Multi-scale blur produces a smooth domed pillow heightfield
    h1 = blur_array(alpha, bevel_blur * 0.35)
    h2 = blur_array(alpha, bevel_blur)
    h3 = blur_array(alpha, bevel_blur * 2.1)
    height = (0.35 * h1 + 0.42 * h2 + 0.23 * h3) * alpha
    height = np.power(clamp01(height), dome_power)

    if bump is not None:
        height = height + bump * bump_strength * alpha

    gy, gx = np.gradient(height * height_scale * bevel_blur)
    nx, ny, nz = norm3(-gx, -gy, np.ones_like(gx))

    col = shade_blinn_phong(
        albedo,
        nx,
        ny,
        nz,
        ambient=ambient,
        wrap=wrap,
        spec_strength=spec_strength,
        shininess=shininess,
        metallic=metallic,
        fresnel_strength=fresnel_strength,
        fresnel_col=fresnel_col,
        sss_strength=sss_strength,
        sss_col=sss_col,
    )

    # Soft painterly dark contour edge for crisp silhouette readability
    if rim_darken > 0.0:
        edge = smoothstep(0.0, 0.65, h1)
        col = col * (1.0 - rim_darken * (1.0 - edge))[..., None]

    return make_rgba(col, alpha)


def draw_poly_mask(
    w: int,
    h: int,
    pts: Sequence[Tuple[float, float]],
    aa_blur: float = 0.8,
) -> np.ndarray:
    im = Image.new("L", (w, h), 0)
    ImageDraw.Draw(im).polygon(pts, fill=255)
    if aa_blur > 0:
        im = im.filter(ImageFilter.GaussianBlur(aa_blur))
    return np.asarray(im, dtype=np.float32) / 255.0


def draw_ellipse_mask(
    w: int,
    h: int,
    cx: float,
    cy: float,
    rx: float,
    ry: float,
    angle_deg: float = 0.0,
) -> np.ndarray:
    x, y = make_grid(w, h)
    th = math.radians(angle_deg)
    dx = x - cx
    dy = y - cy
    ux = dx * math.cos(th) + dy * math.sin(th)
    uy = -dx * math.sin(th) + dy * math.cos(th)
    d = np.hypot(ux / max(rx, 1.0), uy / max(ry, 1.0))
    aa = 1.5 / max(min(rx, ry), 1.0)
    return smoothstep(1.0 + aa, 1.0 - aa, d)


def draw_capsule_mask(
    w: int,
    h: int,
    p0: Tuple[float, float],
    p1: Tuple[float, float],
    r0: float,
    r1: Optional[float] = None,
) -> np.ndarray:
    if r1 is None:
        r1 = r0
    x, y = make_grid(w, h)
    ax, ay = p0
    bx, by = p1
    abx, aby = bx - ax, by - ay
    ab2 = abx * abx + aby * aby + 1e-6
    t = clamp01(((x - ax) * abx + (y - ay) * aby) / ab2)
    px = ax + t * abx
    py = ay + t * aby
    rad = r0 * (1.0 - t) + r1 * t
    d = np.hypot(x - px, y - py) - rad
    return smoothstep(1.2, -1.2, d)


def _catmull_rom_subdivide(
    pts: Sequence[Tuple[float, float, float]], samples_per_seg: int = 8
) -> list[Tuple[float, float, float]]:
    if len(pts) <= 2:
        return list(pts)
    ext = [pts[0]] + list(pts) + [pts[-1]]
    out: list[Tuple[float, float, float]] = []
    for i in range(1, len(ext) - 2):
        p0, p1, p2, p3 = ext[i - 1], ext[i], ext[i + 1], ext[i + 2]
        for s_i in range(samples_per_seg):
            t = s_i / float(samples_per_seg)
            t2 = t * t
            t3 = t2 * t
            vals = []
            for k in range(3):
                v = 0.5 * (
                    (2.0 * p1[k])
                    + (-p0[k] + p2[k]) * t
                    + (2.0 * p0[k] - 5.0 * p1[k] + 4.0 * p2[k] - p3[k]) * t2
                    + (-p0[k] + 3.0 * p1[k] - 3.0 * p2[k] + p3[k]) * t3
                )
                vals.append(v)
            out.append((vals[0], vals[1], max(1.0, vals[2])))
    out.append(pts[-1])
    return out


def draw_spline_ribbon_mask(
    w: int,
    h: int,
    pts: Sequence[Tuple[float, float, float]],
) -> np.ndarray:
    """Draw a silky-smooth Catmull-Rom variable-radius stroke with bounding-box culling."""
    dense = _catmull_rom_subdivide(pts, samples_per_seg=8)
    min_d = np.full((h, w), 1e6, dtype=np.float32)
    for i in range(len(dense) - 1):
        ax, ay, ar = dense[i]
        bx, by, br = dense[i + 1]
        rmax = max(ar, br) + 3.0
        ix0 = max(0, int(min(ax, bx) - rmax))
        ix1 = min(w, int(max(ax, bx) + rmax) + 2)
        iy0 = max(0, int(min(ay, by) - rmax))
        iy1 = min(h, int(max(ay, by) + rmax) + 2)
        if ix1 <= ix0 or iy1 <= iy0:
            continue
        yy, xx = np.mgrid[iy0:iy1, ix0:ix1].astype(np.float32)
        xx += 0.5
        yy += 0.5
        abx, aby = bx - ax, by - ay
        ab2 = abx * abx + aby * aby + 1e-6
        t = clamp01(((xx - ax) * abx + (yy - ay) * aby) / ab2)
        px = ax + t * abx
        py = ay + t * aby
        rad = ar * (1.0 - t) + br * t
        d = np.hypot(xx - px, yy - py) - rad
        min_d[iy0:iy1, ix0:ix1] = np.minimum(min_d[iy0:iy1, ix0:ix1], d)
    return smoothstep(1.2, -1.2, min_d)


# ---------------------------------------------------------------------------
# True 3D Lathe (Surface of Revolution) Vessel Renderer
# ---------------------------------------------------------------------------


def eval_profile(profile: Sequence[Tuple[float, float]], t: np.ndarray) -> Tuple[np.ndarray, np.ndarray]:
    """Evaluate piecewise-smooth radius profile [(t0, r0), (t1, r1), ...] for t in [0, 1]."""
    ts = np.array([p[0] for p in profile], dtype=np.float32)
    rs = np.array([p[1] for p in profile], dtype=np.float32)
    tc = np.clip(t, ts[0], ts[-1])
    r = np.interp(tc, ts, rs).astype(np.float32)
    # Smooth numerical derivative dr/dt
    eps = 0.008
    rp = np.interp(np.clip(tc + eps, ts[0], ts[-1]), ts, rs)
    rm = np.interp(np.clip(tc - eps, ts[0], ts[-1]), ts, rs)
    dr = ((rp - rm) / (2.0 * eps)).astype(np.float32)
    return r, dr


def render_lathe_vessel(
    w: int,
    h: int,
    cx: float,
    y_top: float,
    y_bot: float,
    profile: Sequence[Tuple[float, float]],
    *,
    tilt_ratio: float = 0.24,
    albedo: np.ndarray = np.array([0.92, 0.88, 0.82], dtype=np.float32),
    albedo_map: Optional[np.ndarray] = None,
    spec_strength: float = 0.60,
    shininess: float = 55.0,
    metallic: float = 0.0,
    ambient: float = 0.24,
    fresnel_strength: float = 0.28,
    fresnel_col: Optional[np.ndarray] = None,
    interior_col: Optional[np.ndarray] = None,
    rim_thickness: float = 5.0,
    open_top: bool = True,
    texture_bump: Optional[np.ndarray] = None,
) -> np.ndarray:
    """
    Render an opaque 3D surface-of-revolution vessel (ceramic mug, copper kettle,
    steel pitcher, terracotta pot, cork lid, brass podstakannik, etc.) with
    perspective-tilted elliptical rim, visible interior opening, and true 3D normals.
    """
    x, y = make_grid(w, h)
    span = max(y_bot - y_top, 1.0)
    dx = x - cx

    # Evaluate radius along screen y, accounting for elliptical bottom cap
    t_lin = (y - y_top) / span
    r_at_y, dr_dt = eval_profile(profile, t_lin)
    r_top = float(profile[0][1])
    r_bot = float(profile[-1][1])
    ry_top = r_top * tilt_ratio
    ry_bot = r_bot * tilt_ratio

    # Body silhouette: between top ellipse front/back and bottom ellipse front
    # Bottom curved edge drops by ry_bot * sqrt(1 - (dx/r_bot)^2)
    u_bot = np.clip(dx / max(r_bot, 1.0), -1.0, 1.0)
    y_bot_curve = y_bot + ry_bot * np.sqrt(np.maximum(0.0, 1.0 - u_bot * u_bot))

    u_top = np.clip(dx / max(r_top, 1.0), -1.0, 1.0)
    y_top_front = y_top + ry_top * np.sqrt(np.maximum(0.0, 1.0 - u_top * u_top))
    y_top_back = y_top - ry_top * np.sqrt(np.maximum(0.0, 1.0 - u_top * u_top))

    # Shift y slightly for curved contour sampling near bottom
    u_body = np.clip(dx / np.maximum(r_at_y, 1.0), -1.2, 1.2)
    z_cyl = np.sqrt(np.maximum(0.0, 1.0 - np.clip(u_body, -1.0, 1.0) ** 2))
    y_eff = y - z_cyl * r_at_y * tilt_ratio * (0.4 + 0.6 * clamp01(t_lin))
    t_eff = (y_eff - y_top) / span
    r_eff, dr_eff = eval_profile(profile, t_eff)

    # Outer front-wall mask
    side_a = smoothstep(1.5, -1.5, np.abs(dx) - r_eff)
    top_cut = smoothstep(-1.5, 1.5, y - (y_top_front if open_top else y_top_back))
    bot_cut = smoothstep(1.5, -1.5, y - y_bot_curve)
    front_a = side_a * top_cut * bot_cut

    # True 3D analytical normals on front wall
    nx = np.clip(dx / np.maximum(r_eff, 1.0), -1.0, 1.0)
    nz_raw = np.sqrt(np.maximum(0.02, 1.0 - nx * nx))
    slope = dr_eff / span
    ny = -slope * nz_raw - 0.14 * nz_raw
    if texture_bump is not None:
        bgy, bgx = np.gradient(texture_bump)
        nx = nx - bgx * 0.45
        ny = ny - bgy * 0.45
    nx, ny, nz = norm3(nx, ny, nz_raw)

    base_alb = albedo_map if albedo_map is not None else albedo
    front_rgb = shade_blinn_phong(
        base_alb,
        nx,
        ny,
        nz,
        ambient=ambient,
        wrap=0.25,
        spec_strength=spec_strength,
        shininess=shininess,
        metallic=metallic,
        fresnel_strength=fresnel_strength,
        fresnel_col=fresnel_col,
    )
    # Soft ambient occlusion along bottom curve
    ao_bot = smoothstep(0.0, 0.18, (y_bot_curve - y) / span)
    front_rgb *= (0.76 + 0.24 * ao_bot)[..., None]

    # Subtle curved specular studio reflection streak on left side of glossy vessels
    if spec_strength > 0.35:
        streak_u = np.exp(-((nx + 0.44) / 0.13) ** 2) * smoothstep(0.04, 0.20, t_eff) * smoothstep(0.96, 0.72, t_eff)
        streak_col = lerp(np.array([1.0, 0.98, 0.93], dtype=np.float32), base_alb * 1.35 if base_alb.ndim == 1 else base_alb * 1.25, metallic)
        front_rgb = clamp01(front_rgb + streak_u[..., None] * streak_col * (spec_strength * 0.34))

    out = np.zeros((h, w, 4), dtype=np.float32)

    # Interior cavity (if open top)
    if open_top:
        d_top = np.hypot(dx / max(r_top, 1.0), (y - y_top) / max(ry_top, 1.0))
        rim_outer_a = smoothstep(1.0 + 1.5 / max(r_top, 1.0), 1.0 - 1.5 / max(r_top, 1.0), d_top)
        r_in = max(r_top - rim_thickness, 2.0)
        ry_in = max(ry_top - rim_thickness * tilt_ratio * 1.25, 1.5)
        d_in = np.hypot(dx / r_in, (y - y_top) / ry_in)
        in_a = smoothstep(1.0 + 1.5 / r_in, 1.0 - 1.5 / r_in, d_in)

        ic = interior_col if interior_col is not None else (
            albedo * 0.55 if albedo.ndim == 1 else np.array([0.45, 0.38, 0.32], dtype=np.float32)
        )
        # Interior back wall shaded opposite (light enters from upper-left onto inner right wall)
        inx = -np.clip(dx / r_in, -1.0, 1.0)
        inz = np.sqrt(np.maximum(0.05, 1.0 - inx * inx))
        in_light = clamp01(0.32 + 0.48 * clamp01(inx * KEY_DIR[0] + inz * 0.55) + 0.20 * ((y - y_top + ry_in) / (2 * ry_in + 1.0)))
        in_rgb = clamp01(ic * in_light[..., None])
        out = over(out, make_rgba(in_rgb, in_a))

        # Thick rim lip ellipse
        rim_a = clamp01(rim_outer_a - in_a * 0.98)
        rim_nx = np.clip(dx / max(r_top, 1.0), -1.0, 1.0) * 0.45
        rim_ny = np.clip((y - y_top) / max(ry_top, 1.0), -1.0, 1.0) * 0.55 - 0.35
        rim_nx, rim_ny, rim_nz = norm3(rim_nx, rim_ny, np.full_like(rim_nx, 0.75))
        rim_rgb = shade_blinn_phong(
            base_alb,
            rim_nx,
            rim_ny,
            rim_nz,
            ambient=ambient + 0.12,
            spec_strength=spec_strength * 1.15,
            shininess=shininess,
            metallic=metallic,
            fresnel_strength=fresnel_strength,
        )
        out = over(out, make_rgba(front_rgb, front_a))
        out = over(out, make_rgba(rim_rgb, rim_a))
    else:
        # Closed top cap (e.g. cork stopper, brass lid)
        d_top = np.hypot(dx / max(r_top, 1.0), (y - y_top) / max(ry_top, 1.0))
        top_a = smoothstep(1.0 + 1.5 / max(r_top, 1.0), 1.0 - 1.5 / max(r_top, 1.0), d_top)
        tnx = np.clip(dx / max(r_top, 1.0), -1.0, 1.0) * 0.35
        tny = np.clip((y - y_top) / max(ry_top, 1.0), -1.0, 1.0) * 0.35 - 0.55
        tnx, tny, tnz = norm3(tnx, tny, np.full_like(tnx, 0.78))
        top_rgb = shade_blinn_phong(
            base_alb,
            tnx,
            tny,
            tnz,
            ambient=ambient + 0.08,
            spec_strength=spec_strength,
            shininess=shininess,
            metallic=metallic,
            fresnel_strength=fresnel_strength * 0.8,
        )
        out = over(out, make_rgba(front_rgb, front_a))
        out = over(out, make_rgba(top_rgb, top_a))

    return out


def render_glass_vessel(
    w: int,
    h: int,
    cx: float,
    y_top: float,
    y_bot: float,
    profile: Sequence[Tuple[float, float]],
    *,
    tilt_ratio: float = 0.24,
    glass_tint: np.ndarray = np.array([0.84, 0.93, 0.97], dtype=np.float32),
    wall_opacity: float = 0.30,
    liquid_level: float = 0.28,  # t in [0..1] from top where liquid meniscus sits (None = empty)
    liquid_col_top: Optional[np.ndarray] = None,
    liquid_col_bot: Optional[np.ndarray] = None,
    liquid_meniscus_col: Optional[np.ndarray] = None,
    liquid_opacity: float = 0.92,
    liquid_layer_fn: Optional[Callable[[np.ndarray, np.ndarray, np.ndarray, np.ndarray], Tuple[np.ndarray, np.ndarray]]] = None,
    interior_fn: Optional[Callable[[np.ndarray, np.ndarray], np.ndarray]] = None,
    glass_base_thickness: float = 0.10,
    frosted: float = 0.0,
    open_top: bool = True,
    rim_highlight: float = 0.92,
) -> np.ndarray:
    """
    Render a realistic translucent 3D glass vessel (jar, carafe, syrup bottle,
    latte glass, iced coffee glass, tea glass, cloche) with:
      - Back glass wall + thick refractive base
      - Optional liquid fill (solid gradient OR custom multi-layer / marbled function)
      - Optional interior objects (tea leaves, ice cubes, cinnamon sticks, croissant)
      - Realistic elliptical meniscus & caustic glow
      - Front refractive glass edges, curved bright specular streaks & crisp rim highlight
    """
    x, y = make_grid(w, h)
    span = max(y_bot - y_top, 1.0)
    dx = x - cx

    t_lin = (y - y_top) / span
    r_at_y, _ = eval_profile(profile, t_lin)
    r_top = float(profile[0][1])
    r_bot = float(profile[-1][1])
    ry_top = r_top * tilt_ratio
    ry_bot = r_bot * tilt_ratio

    u_bot = np.clip(dx / max(r_bot, 1.0), -1.0, 1.0)
    y_bot_curve = y_bot + ry_bot * np.sqrt(np.maximum(0.0, 1.0 - u_bot * u_bot))

    u_top = np.clip(dx / max(r_top, 1.0), -1.0, 1.0)
    y_top_back = y_top - ry_top * np.sqrt(np.maximum(0.0, 1.0 - u_top * u_top))
    y_top_front = y_top + ry_top * np.sqrt(np.maximum(0.0, 1.0 - u_top * u_top))

    u_body = np.clip(dx / np.maximum(r_at_y, 1.0), -1.2, 1.2)
    z_cyl = np.sqrt(np.maximum(0.0, 1.0 - np.clip(u_body, -1.0, 1.0) ** 2))
    y_eff = y - z_cyl * r_at_y * tilt_ratio * (0.35 + 0.65 * clamp01(t_lin))
    t_eff = (y_eff - y_top) / span
    r_eff, dr_eff = eval_profile(profile, t_eff)

    # Full glass silhouette mask
    side_a = smoothstep(1.4, -1.4, np.abs(dx) - r_eff)
    top_cut = smoothstep(-1.4, 1.4, y - y_top_back)
    bot_cut = smoothstep(1.4, -1.4, y - y_bot_curve)
    glass_a = side_a * top_cut * bot_cut

    # Inner cavity mask (inset by glass wall thickness)
    wall_px = np.maximum(4.0, r_eff * 0.085)
    inner_r = np.maximum(2.0, r_eff - wall_px)
    y_inner_bot = y_bot_curve - span * glass_base_thickness
    inner_a = (
        smoothstep(1.4, -1.4, np.abs(dx) - inner_r)
        * smoothstep(-1.4, 1.4, y - y_top_back)
        * smoothstep(1.4, -1.4, y - y_inner_bot)
    )

    nx = np.clip(dx / np.maximum(r_eff, 1.0), -1.0, 1.0)
    nz = np.sqrt(np.maximum(0.02, 1.0 - nx * nx))
    fresnel = clamp01(1.0 - nz) ** 2.1

    out = np.zeros((h, w, 4), dtype=np.float32)

    # 1. Back glass wall + subtle frosted/translucent tint
    back_a = glass_a * (wall_opacity * (0.45 + 0.75 * fresnel) + frosted * 0.24)
    back_rgb = glass_tint * (0.72 + 0.25 * (1.0 - t_eff * 0.35))[..., None]
    out = over(out, make_rgba(back_rgb, back_a))

    # 2. Thick glass base refraction block
    if glass_base_thickness > 0.01:
        base_band = glass_a * smoothstep(y_inner_bot - 6.0, y_inner_bot + 3.0, y)
        base_col = glass_tint * (0.58 + 0.55 * fresnel + 0.28 * np.exp(-((nx + 0.35) / 0.22) ** 2))[..., None]
        # Internal caustic glint inside glass base
        caustic = np.exp(-((nx - 0.15) / 0.30) ** 2) * smoothstep(y_bot_curve, y_inner_bot, y) * 0.35
        base_col = clamp01(base_col + caustic[..., None])
        out = over(out, make_rgba(base_col, base_band * (0.58 + 0.28 * fresnel)))

    # 3. Liquid fill inside inner cavity
    if liquid_level is not None and (liquid_col_top is not None or liquid_layer_fn is not None):
        y_liq = y_top + span * liquid_level
        r_liq_arr, _ = eval_profile(profile, np.array([liquid_level], dtype=np.float32))
        r_liq = max(2.0, float(r_liq_arr[0]) - max(4.0, float(r_liq_arr[0]) * 0.085))
        ry_liq = r_liq * tilt_ratio

        u_liq = np.clip(dx / r_liq, -1.0, 1.0)
        y_liq_front = y_liq + ry_liq * np.sqrt(np.maximum(0.0, 1.0 - u_liq * u_liq))
        y_liq_back = y_liq - ry_liq * np.sqrt(np.maximum(0.0, 1.0 - u_liq * u_liq))

        liq_body_a = inner_a * smoothstep(-1.4, 1.4, y - y_liq_back)
        t_liq = clamp01((y - y_liq) / np.maximum(y_inner_bot - y_liq, 1.0))

        if liquid_layer_fn is not None:
            liq_rgb, liq_op = liquid_layer_fn(x, y, t_liq, nx)
            liq_body_a = liq_body_a * liq_op
        else:
            c_top = liquid_col_top
            c_bot = liquid_col_bot if liquid_col_bot is not None else c_top * 0.45
            liq_rgb = lerp(c_top, c_bot, smoothstep(0.0, 1.0, t_liq))
            liq_body_a = liq_body_a * liquid_opacity

        # Cylindrical Beer-Lambert depth + luminous center glow on light side
        depth_shade = 0.66 + 0.42 * nz + 0.26 * np.exp(-((nx + 0.25) / 0.34) ** 2) * (1.0 - 0.45 * t_liq)
        # Edge darkening near glass walls
        edge_dark = 0.62 + 0.38 * smoothstep(0.0, 0.42, nz)
        liq_rgb = clamp01(liq_rgb * (depth_shade * edge_dark)[..., None])
        out = over(out, make_rgba(liq_rgb, liq_body_a))

        # Top meniscus ellipse
        d_men = np.hypot(dx / r_liq, (y - y_liq) / max(ry_liq, 1.5))
        men_a = smoothstep(1.0 + 1.5 / r_liq, 1.0 - 1.5 / r_liq, d_men) * clamp01(liquid_opacity + 0.08)
        mc = liquid_meniscus_col if liquid_meniscus_col is not None else (
            (liquid_col_top * 1.18) if liquid_col_top is not None else np.array([0.85, 0.72, 0.52], dtype=np.float32)
        )
        # Subtle sheen across meniscus surface + dark ring at glass contact
        men_grad = 0.84 + 0.28 * clamp01(0.5 - (dx / r_liq) * 0.55 - ((y - y_liq) / max(ry_liq, 1.5)) * 0.35)
        men_rim = np.exp(-((d_men - 0.94) / 0.08) ** 2) * 0.25
        men_spec = np.exp(-(((dx / r_liq) + 0.35) ** 2 / 0.14 + (((y - y_liq) / max(ry_liq, 1.5)) + 0.2) ** 2 / 0.25)) * 0.35
        men_rgb = clamp01(mc * (men_grad - men_rim)[..., None] + men_spec[..., None] * np.array([1.0, 0.97, 0.90], dtype=np.float32))
        out = over(out, make_rgba(men_rgb, men_a))

    # 4. Optional interior objects (submerged ice, leaves, spices, pastry inside cloche)
    if interior_fn is not None:
        inner_obj = interior_fn(x, y)
        # Clip gently to inner cavity
        inner_obj = inner_obj.copy()
        inner_obj[..., 3] *= inner_a
        out = over(out, inner_obj)

    # 5. Front glass specular streaks, refractive dark/bright rim & frosted grain
    # Thick refractive edge band along left & right contour
    front_a = glass_a * smoothstep(-1.5, 1.5, y - (y_top_front if open_top else y_top_back))
    rim_band = (fresnel ** 1.2) * front_a

    # Dark refractive inner-edge line just inside bright outer rim (signature of real glass!)
    refract_dark = np.exp(-((np.abs(nx) - 0.87) / 0.055) ** 2) * front_a * 0.34
    out = over(out, make_rgba(glass_tint * 0.18, refract_dark))

    # Primary curved studio specular highlight on left side
    s1 = (
        np.exp(-((nx + 0.56) / 0.10) ** 2)
        * smoothstep(0.05, 0.18, t_eff)
        * smoothstep(0.92, 0.72, t_eff)
        * front_a
    )
    # Crisp thin bright core inside primary streak
    s1_core = (
        np.exp(-((nx + 0.59) / 0.032) ** 2)
        * smoothstep(0.08, 0.20, t_eff)
        * smoothstep(0.86, 0.68, t_eff)
        * front_a
    )
    # Secondary cool-moonlight reflection on right side
    s2 = (
        np.exp(-((nx - 0.66) / 0.065) ** 2)
        * smoothstep(0.10, 0.24, t_eff)
        * smoothstep(0.88, 0.66, t_eff)
        * front_a
    )

    spec_rgb = (
        s1[..., None] * np.array([1.0, 0.99, 0.96], dtype=np.float32) * 0.58
        + s1_core[..., None] * np.array([1.0, 1.0, 1.0], dtype=np.float32) * 0.72
        + s2[..., None] * np.array([0.85, 0.94, 1.0], dtype=np.float32) * 0.36
        + rim_band[..., None] * lerp(glass_tint, np.array([1.0, 1.0, 1.0], dtype=np.float32), 0.55) * (0.52 + frosted * 0.2)
    )
    spec_a = clamp01(s1 * 0.58 + s1_core * 0.78 + s2 * 0.38 + rim_band * (0.48 + frosted * 0.18))
    if frosted > 0.05:
        frost_n = fbm_noise(h, w, seed=91, octaves=(18, 42, 90))
        frost_a = front_a * frosted * (0.14 + 0.18 * frost_n)
        out = over(out, make_rgba(np.array([0.92, 0.96, 0.99], dtype=np.float32), frost_a))
    out = over(out, make_rgba(clamp01(spec_rgb / np.maximum(spec_a[..., None], 1e-4)), spec_a))

    # 6. Top glass rim ring highlight
    if open_top and rim_highlight > 0.0:
        d_top = np.hypot(dx / max(r_top, 1.0), (y - y_top) / max(ry_top, 1.5))
        rim_ring = np.exp(-((d_top - 0.97) / (3.2 / max(r_top, 1.0))) ** 2)
        rim_glint = 0.55 + 0.45 * clamp01(0.4 - (dx / max(r_top, 1.0)) * 0.65)
        rim_col = lerp(glass_tint, np.array([1.0, 0.99, 0.96], dtype=np.float32), 0.75)
        out = over(out, make_rgba(rim_col, rim_ring * rim_glint * rim_highlight))

    return out


# ---------------------------------------------------------------------------
# Reusable Painterly Props: Steam, Condensation, Ice Cubes, Leaves, Cinnamon,
# Saucer, Handle, Cream Swirl, Coffee Bean
# ---------------------------------------------------------------------------


def render_saucer(
    w: int,
    h: int,
    cx: float,
    cy: float,
    rx: float,
    ry: float,
    albedo: np.ndarray,
    *,
    trim_col: Optional[np.ndarray] = None,
    spec_strength: float = 0.55,
    metallic: float = 0.0,
) -> np.ndarray:
    """3D-shaded ceramic or wooden saucer/coaster."""
    x, y = make_grid(w, h)
    # Foot beneath saucer
    foot = render_lathe_vessel(
        w, h, cx, cy + ry * 0.15, cy + ry * 0.95,
        [(0.0, rx * 0.88), (0.5, rx * 0.65), (1.0, rx * 0.52)],
        tilt_ratio=ry / max(rx, 1.0),
        albedo=albedo * 0.78,
        spec_strength=spec_strength * 0.6,
        metallic=metallic,
        open_top=False,
    )
    # Main dish ellipse
    dx = (x - cx) / max(rx, 1.0)
    dy = (y - cy) / max(ry, 1.0)
    d = np.hypot(dx, dy)
    aa = 1.6 / max(ry, 1.0)
    dish_a = smoothstep(1.0 + aa, 1.0 - aa, d)

    # Concave dish profile: rim slopes inward, center recessed well
    well = smoothstep(0.62, 0.42, d)
    rim_lip = np.exp(-((d - 0.90) / 0.12) ** 2)
    nx = dx * (0.42 - 0.55 * rim_lip + 0.35 * well)
    ny = dy * (0.55 - 0.45 * rim_lip + 0.35 * well) - 0.30
    nx, ny, nz = norm3(nx, ny, np.full_like(nx, 0.82))

    col = shade_blinn_phong(
        albedo, nx, ny, nz,
        ambient=0.28, spec_strength=spec_strength, shininess=48.0,
        metallic=metallic, fresnel_strength=0.22,
    )
    # Recessed cup well shadow
    col *= (1.0 - 0.24 * smoothstep(0.58, 0.25, d))[..., None]
    if trim_col is not None:
        ring = np.exp(-((d - 0.92) / 0.032) ** 2)
        col = lerp(col, trim_col, ring * 0.85)
    # Subtle outer rim crisp edge
    col *= (0.82 + 0.18 * smoothstep(1.0, 0.90, d))[..., None]

    out = add_contact_ellipse_shadow(foot, cx + 4, cy + ry * 0.95, rx * 0.85, ry * 0.52, opacity=0.45, blur=14.0)
    out = over(out, make_rgba(col, dish_a))
    return out


def render_handle(
    w: int,
    h: int,
    pts: Sequence[Tuple[float, float, float]],
    albedo: np.ndarray,
    *,
    spec_strength: float = 0.55,
    shininess: float = 48.0,
    metallic: float = 0.0,
    glass: bool = False,
) -> np.ndarray:
    mask = draw_spline_ribbon_mask(w, h, pts)
    if glass:
        shaded = shade_mask_3d(
            mask, albedo,
            bevel_blur=6.0, height_scale=2.2,
            spec_strength=0.95, shininess=80.0, fresnel_strength=0.55, rim_darken=0.25,
        )
        shaded[..., 3] *= 0.62
        return shaded
    return shade_mask_3d(
        mask, albedo,
        bevel_blur=7.0, height_scale=2.4,
        spec_strength=spec_strength, shininess=shininess,
        metallic=metallic, fresnel_strength=0.25, rim_darken=0.20,
    )


def render_steam_wisps(
    w: int,
    h: int,
    origins: Sequence[Tuple[float, float, float, float]],
    tint: Tuple[float, float, float] = (1.0, 0.97, 0.91),
    opacity: float = 0.34,
) -> np.ndarray:
    """
    Soft painterly rising steam curls.
    origins: list of (x0, y0, height, phase)
    """
    x, y = make_grid(w, h)
    acc = np.zeros((h, w), dtype=np.float32)
    for x0, y0, sh, phase in origins:
        t = clamp01((y0 - y) / max(sh, 1.0))
        in_y = smoothstep(0.0, 0.14, t) * smoothstep(1.0, 0.18, t)
        cx_line = x0 + np.sin(t * 5.2 + phase) * (12.0 + 18.0 * t) + t * 8.0
        half_w = 5.0 + 16.0 * t
        d = np.abs(x - cx_line) / half_w
        ribbon = np.exp(-(d * d) * 1.4) * in_y
        acc = np.maximum(acc, ribbon)
    acc = blur_array(acc, 5.5) * opacity
    return make_rgba(np.array(tint, dtype=np.float32), acc)


def render_condensation_droplets(
    w: int,
    h: int,
    bounds: Tuple[float, float, float, float],
    count: int = 38,
    seed: int = 42,
    clip_mask: Optional[np.ndarray] = None,
) -> np.ndarray:
    """Sparkling 3D translucent water condensation droplets."""
    rng = np.random.default_rng(seed)
    x, y = make_grid(w, h)
    x0, y0, x1, y1 = bounds
    out = np.zeros((h, w, 4), dtype=np.float32)

    for _ in range(count):
        cx = float(rng.uniform(x0, x1))
        cy = float(rng.uniform(y0, y1))
        rx = float(rng.uniform(2.6, 6.2))
        ry = rx * float(rng.uniform(1.05, 1.45))  # slightly gravity-elongated
        # Local bounding box for speed
        pad = int(max(rx, ry) * 2.2) + 3
        ix0, ix1 = max(0, int(cx) - pad), min(w, int(cx) + pad)
        iy0, iy1 = max(0, int(cy) - pad), min(h, int(cy) + pad)
        if ix1 <= ix0 or iy1 <= iy0:
            continue
        lx = (x[iy0:iy1, ix0:ix1] - cx) / rx
        ly = (y[iy0:iy1, ix0:ix1] - cy) / ry
        d = np.hypot(lx, ly)
        a = smoothstep(1.05, 0.72, d)
        # Drop shadow underneath droplet
        sh_d = np.hypot(lx - 0.15, ly - 0.35)
        sh_a = smoothstep(1.15, 0.55, sh_d) * 0.28 * (1.0 - a * 0.8)
        # Bright bottom crescent refraction + pinpoint top-left specular
        bot_glow = np.exp(-(((lx - 0.12) ** 2) / 0.30 + ((ly - 0.52) ** 2) / 0.14)) * 0.85
        top_spec = np.exp(-(((lx + 0.34) ** 2) / 0.08 + ((ly + 0.36) ** 2) / 0.08)) * 1.15
        rim_dark = smoothstep(0.65, 1.0, d) * 0.32
        col = np.zeros((iy1 - iy0, ix1 - ix0, 3), dtype=np.float32)
        col[..., 0] = clamp01(0.75 + bot_glow * 0.35 + top_spec - rim_dark)
        col[..., 1] = clamp01(0.86 + bot_glow * 0.25 + top_spec - rim_dark)
        col[..., 2] = clamp01(0.95 + bot_glow * 0.15 + top_spec - rim_dark * 0.7)
        drop_a = clamp01(a * (0.28 + 0.55 * bot_glow + 0.75 * top_spec + 0.25 * rim_dark))
        patch = over(
            make_rgba(np.array([0.08, 0.12, 0.18], dtype=np.float32), sh_a),
            make_rgba(col, drop_a),
        )
        out[iy0:iy1, ix0:ix1] = over(out[iy0:iy1, ix0:ix1], patch)

    if clip_mask is not None:
        out[..., 3] *= clip_mask
    return out


def render_ice_cube(
    w: int,
    h: int,
    cx: float,
    cy: float,
    size: float,
    angle_deg: float = 12.0,
    tint: np.ndarray = np.array([0.74, 0.90, 0.99], dtype=np.float32),
    opacity: float = 0.86,
) -> np.ndarray:
    """Translucent faceted 3D ice cube with crisp chamfered speculars & internal refractions."""
    x, y = make_grid(w, h)
    th = math.radians(angle_deg)
    dx = x - cx
    dy = y - cy
    ux = dx * math.cos(th) + dy * math.sin(th)
    uy = -dx * math.sin(th) + dy * math.cos(th)
    hs = size * 0.5
    rad = size * 0.18

    qx = np.abs(ux) - (hs - rad)
    qy = np.abs(uy) - (hs - rad)
    sdf = np.hypot(np.maximum(qx, 0.0), np.maximum(qy, 0.0)) + np.minimum(np.maximum(qx, qy), 0.0) - rad
    a = smoothstep(1.5, -1.5, sdf)

    # Inner faceted bevel + diagonal crystal refraction planes
    inner_f = smoothstep(0.0, -size * 0.18, sdf)
    facet1 = np.exp(-((ux * 0.65 + uy * 0.76 + size * 0.12) / (size * 0.16)) ** 2) * inner_f
    facet2 = np.exp(-((ux * 0.80 - uy * 0.60 - size * 0.16) / (size * 0.11)) ** 2) * inner_f
    bevel_edge = np.exp(-((sdf + size * 0.06) / (size * 0.05)) ** 2)

    # Top-left bright chamfer reflection
    top_left_glint = smoothstep(size * 0.1, -size * 0.35, ux + uy) * bevel_edge
    bot_right_shade = smoothstep(-size * 0.1, size * 0.35, ux + uy) * (1.0 - inner_f * 0.5)

    # Internal air-bubble frost pocket near center
    bubble = np.exp(-(((ux + size * 0.05) ** 2 + (uy - size * 0.04) ** 2) / ((size * 0.22) ** 2))) * 0.35

    col = tint * (0.72 + 0.32 * inner_f - 0.28 * bot_right_shade)[..., None]
    col = col + (facet1 * 0.45 + facet2 * 0.32 + top_left_glint * 0.85 + bubble * 0.45)[..., None] * np.array([1.0, 1.0, 1.0], dtype=np.float32)
    # Crisp ice edge rim
    rim_line = np.exp(-((sdf + 1.5) / 2.2) ** 2)
    col = col + rim_line[..., None] * np.array([0.85, 0.96, 1.0], dtype=np.float32) * 0.45

    cube_a = a * clamp01(opacity * (0.48 + 0.46 * (1.0 - inner_f) + 0.35 * facet1 + 0.55 * top_left_glint + 0.35 * rim_line + 0.25 * bubble))
    return make_rgba(clamp01(col), cube_a)


def render_leaf(
    w: int,
    h: int,
    cx: float,
    cy: float,
    length: float,
    width: float,
    angle_deg: float = -30.0,
    col_base: np.ndarray = np.array([0.14, 0.50, 0.24], dtype=np.float32),
    col_tip: np.ndarray = np.array([0.34, 0.72, 0.34], dtype=np.float32),
    serrated: bool = True,
    seed: int = 1,
) -> np.ndarray:
    """Lush 3D-shaded botanical leaf with central midrib, lateral veins & serrated edges."""
    x, y = make_grid(w, h)
    th = math.radians(angle_deg)
    dx = x - cx
    dy = y - cy
    # u along leaf axis [-0.5..0.5], v perpendicular
    u = (dx * math.cos(th) + dy * math.sin(th)) / max(length, 1.0)
    v = (-dx * math.sin(th) + dy * math.cos(th)) / max(width, 1.0)
    # Slight natural arch curve
    v = v - 0.14 * (u * u - 0.12)

    # Pointed leaf silhouette width profile along u in [-0.5, 0.5]
    t = clamp01(u + 0.5)
    profile_w = (np.maximum(0.0, np.sin(t * math.pi)) ** 0.78) * (1.0 - 0.18 * t)
    if serrated:
        serr = 0.065 * np.sin(t * 28.0 + seed) * smoothstep(0.08, 0.22, t) * smoothstep(0.95, 0.75, t)
        profile_w = profile_w + serr

    in_u = (u >= -0.52) & (u <= 0.52)
    dist_edge = np.abs(v) - np.where(in_u, profile_w * 0.5, -1.0)
    mask = smoothstep(0.04, -0.04, dist_edge) * smoothstep(-0.51, -0.47, u) * smoothstep(0.51, 0.47, u)

    # Central midrib + chevron lateral veins
    midrib = np.exp(-(v / 0.035) ** 2) * smoothstep(0.96, 0.08, t)
    vein_phase = (t * 6.5 - np.abs(v) * 2.2) * math.pi * 2.0
    veins = (np.exp(-((np.sin(vein_phase * 0.5)) / 0.16) ** 2) * 0.65) * smoothstep(0.05, 0.18, np.abs(v)) * smoothstep(0.52, 0.35, np.abs(v))

    # 3D V-fold heightfield (creased down center, arched lobes)
    fold_h = (0.35 + 0.65 * smoothstep(0.0, 0.35, np.abs(v))) * (1.0 - (np.abs(v) / np.maximum(profile_w * 0.52, 0.05)) ** 2)
    fold_h = clamp01(fold_h) * mask - midrib * 0.14 - veins * 0.08

    albedo = lerp(col_base, col_tip, smoothstep(0.0, 1.0, t) * 0.7 + 0.3 * clamp01(1.0 - np.abs(v) * 2.0))
    vein_col = lerp(col_tip, np.array([0.74, 0.90, 0.52], dtype=np.float32), 0.55)
    albedo = lerp(albedo, vein_col, clamp01(midrib * 0.65 + veins * 0.25))

    return shade_mask_3d(
        mask,
        albedo,
        bevel_blur=4.0,
        height_scale=1.8,
        bump=fold_h,
        bump_strength=0.85,
        spec_strength=0.45,
        shininess=34.0,
        fresnel_strength=0.22,
        sss_strength=0.22,
        sss_col=np.array([0.45, 0.82, 0.24], dtype=np.float32),
        rim_darken=0.16,
    )


def render_cinnamon_stick(
    w: int,
    h: int,
    p0: Tuple[float, float],
    p1: Tuple[float, float],
    radius: float,
    seed: int = 5,
) -> np.ndarray:
    """3D rolled Ceylon cinnamon bark stick with fibrous bark texture & spiral end."""
    x, y = make_grid(w, h)
    ax, ay = p0
    bx, by = p1
    dx_ab, dy_ab = bx - ax, by - ay
    length = math.hypot(dx_ab, dy_ab) + 1e-6
    ux_dir, uy_dir = dx_ab / length, dy_ab / length
    vx_dir, vy_dir = -uy_dir, ux_dir

    px, py = x - ax, y - ay
    along = px * ux_dir + py * uy_dir
    across = px * vx_dir + py * vy_dir

    # Slight organic bark wobble
    wobble = np.sin(along * 0.06 + seed) * (radius * 0.08)
    ac = across + wobble
    u = ac / max(radius, 1.0)

    body_a = smoothstep(1.05, 0.90, np.abs(u)) * smoothstep(-2.0, 2.0, along) * smoothstep(length + 2.0, length - 2.0, along)

    # Cylindrical normal + rolled seam cleft down the front!
    nx_cyl = np.clip(u, -1.0, 1.0)
    nz_cyl = np.sqrt(np.maximum(0.05, 1.0 - nx_cyl * nx_cyl))
    seam = np.exp(-((u - 0.18) / 0.16) ** 2)
    # Transform local normal back to screen coords
    nx = nx_cyl * vx_dir - seam * 0.45 * vx_dir
    ny = nx_cyl * vy_dir - seam * 0.45 * vy_dir
    nx, ny, nz = norm3(nx, ny, nz_cyl)

    # Fibrous bark grain aligned along the stick
    grain = fbm_noise(h, w, seed=seed + 30, octaves=(12, 28, 64))
    striations = 0.5 + 0.5 * np.sin(ac * 0.85 + grain * 5.0)
    c_dark = hex_rgb("#4E2411")
    c_mid = hex_rgb("#8C4722")
    c_light = hex_rgb("#C47743")
    albedo = lerp(c_dark, c_mid, smoothstep(0.1, 0.6, striations * 0.65 + grain * 0.35))
    albedo = lerp(albedo, c_light, smoothstep(0.65, 1.0, grain * 0.7 + striations * 0.3))
    # Darken the rolled bark cleft seam
    albedo = albedo * (1.0 - 0.62 * seam)[..., None]

    col = shade_blinn_phong(albedo, nx, ny, nz, ambient=0.22, spec_strength=0.24, shininess=22.0, fresnel_strength=0.16)
    out = make_rgba(col, body_a)

    # Spiral concentric hollow end at p0 (top end)
    end_d = np.hypot((along) / max(radius * 0.48, 1.0), ac / max(radius * 0.96, 1.0))
    end_a = smoothstep(1.05, 0.85, end_d)
    spiral_ang = np.arctan2(ac, along * 2.0 + 1e-4)
    spiral = 0.5 + 0.5 * np.sin(end_d * 13.0 + spiral_ang * 1.5)
    end_col = lerp(hex_rgb("#3B190A"), hex_rgb("#BA6F3B"), spiral)
    out = over(out, make_rgba(end_col, end_a))
    return out


def render_coffee_bean(
    w: int,
    h: int,
    cx: float,
    cy: float,
    rx: float,
    ry: float,
    angle_deg: float = -25.0,
    seed: int = 1,
) -> np.ndarray:
    """Glossy 3D dark-roasted Arabica coffee bean with S-curve crease & roasted oil sheen."""
    x, y = make_grid(w, h)
    th = math.radians(angle_deg)
    dx = x - cx
    dy = y - cy
    ux = (dx * math.cos(th) + dy * math.sin(th)) / max(rx, 1.0)
    uy = (-dx * math.sin(th) + dy * math.cos(th)) / max(ry, 1.0)
    d = np.hypot(ux, uy)
    aa = 1.8 / max(min(rx, ry), 1.0)
    mask = smoothstep(1.0 + aa, 1.0 - aa, d)

    # Ellipsoid dome height + S-curve center cleft
    dome = np.sqrt(np.maximum(0.0, 1.0 - np.minimum(d, 1.0) ** 2))
    s_curve = 0.14 * np.sin(uy * math.pi * 1.15)
    cleft_dist = np.abs(ux - s_curve)
    cleft = np.exp(-((cleft_dist / 0.11) ** 2)) * smoothstep(0.92, 0.72, np.abs(uy))
    # Raised lips flanking the cleft
    lip = np.exp(-(((cleft_dist - 0.17) / 0.12) ** 2)) * 0.12 * smoothstep(0.92, 0.70, np.abs(uy))

    height = np.maximum(0.0, dome + lip - cleft * 0.42)
    gy, gx = np.gradient(height * min(rx, ry) * 0.95)
    nx, ny, nz = norm3(-gx, -gy, np.ones_like(gx))

    n = fbm_noise(h, w, seed=seed + 70, octaves=(10, 24, 52))
    c_deep = hex_rgb("#1E0E08")
    c_roast = hex_rgb("#482314")
    c_warm = hex_rgb("#6E3B20")
    albedo = lerp(c_deep, c_roast, smoothstep(0.15, 0.75, n * 0.5 + dome * 0.5))
    albedo = lerp(albedo, c_warm, smoothstep(0.65, 1.0, dome * 0.65 + n * 0.35) * 0.65)
    # Chaff line deep inside the crease
    chaff = np.exp(-((cleft_dist / 0.032) ** 2)) * smoothstep(0.84, 0.65, np.abs(uy))
    albedo = lerp(albedo, hex_rgb("#140804"), cleft * 0.85)
    albedo = lerp(albedo, hex_rgb("#9B6B42"), chaff * 0.48)

    col = shade_blinn_phong(
        albedo, nx, ny, nz,
        ambient=0.18, wrap=0.22,
        spec_strength=0.72, shininess=56.0,
        fresnel_strength=0.24, fresnel_col=hex_rgb("#D8A472"),
    )
    return make_rgba(col, mask)


def render_orange_wheel(
    w: int,
    h: int,
    cx: float,
    cy: float,
    radius: float,
    tilt_y: float = 1.0,
    angle_deg: float = 0.0,
    half_slice: bool = False,
) -> np.ndarray:
    """Translucent sunlit orange/lemon citrus wheel with juicy radial pulp segments."""
    x, y = make_grid(w, h)
    th = math.radians(angle_deg)
    dx = x - cx
    dy = y - cy
    ux = (dx * math.cos(th) + dy * math.sin(th)) / max(radius, 1.0)
    uy = (-dx * math.sin(th) + dy * math.cos(th)) / max(radius * tilt_y, 1.0)
    r = np.hypot(ux, uy)
    ang = np.arctan2(uy, ux)

    aa = 1.8 / max(radius, 1.0)
    mask = smoothstep(1.0 + aa, 1.0 - aa, r)
    if half_slice:
        mask *= smoothstep(-0.02, 0.04, uy)

    # Outer zest rind, white pith ring, 10 juicy pulp segments
    is_rind = smoothstep(0.87, 0.91, r)
    is_pith = smoothstep(0.79, 0.83, r) * (1.0 - is_rind)
    is_center = smoothstep(0.15, 0.07, r)

    seg_wave = np.abs(np.sin(ang * 5.0))  # 10 segments
    membrane = smoothstep(0.14, 0.04, seg_wave) * smoothstep(0.82, 0.78, r)
    pulp_zone = smoothstep(0.82, 0.76, r) * (1.0 - is_center) * (1.0 - membrane)

    # Juicy pulp vesicle micro-texture
    vesicles = 0.5 + 0.5 * np.sin(r * 34.0 + np.cos(ang * 20.0) * 1.4)
    n = fbm_noise(h, w, seed=88, octaves=(14, 36))

    c_rind = lerp(hex_rgb("#E86A0C"), hex_rgb("#FF9C22"), n)
    c_pith = hex_rgb("#FBEED3")
    c_pulp_bright = hex_rgb("#FFB12E")
    c_pulp_deep = hex_rgb("#E05E0B")
    c_pulp = lerp(c_pulp_deep, c_pulp_bright, clamp01(0.35 + 0.45 * (1.0 - r) + 0.25 * vesicles))

    col = c_pulp.copy()
    col = lerp(col, c_pith, clamp01(is_pith + membrane * 0.82 + is_center * 0.90))
    col = lerp(col, c_rind, is_rind)

    # Specular juice glints on pulp vesicles
    glint = (vesicles ** 4) * pulp_zone * smoothstep(0.6, -0.5, ux + uy) * 0.55
    # 3D shading
    height = (0.65 * mask + 0.25 * pulp_zone * vesicles - 0.12 * membrane) * mask
    shaded = shade_mask_3d(
        mask, col,
        bevel_blur=6.0, height_scale=1.6, bump=height, bump_strength=0.4,
        spec_strength=0.58, shininess=46.0, sss_strength=0.28, sss_col=hex_rgb("#FFAA22"),
        rim_darken=0.14,
    )
    shaded[..., :3] = clamp01(shaded[..., :3] + glint[..., None] * np.array([1.0, 0.98, 0.90], dtype=np.float32))
    return shaded


def render_whipped_cream_dome(
    w: int,
    h: int,
    cx: float,
    cy: float,
    rx: float,
    ry: float,
    *,
    col_base: np.ndarray = hex_rgb("#FFF8EB"),
    col_shadow: np.ndarray = hex_rgb("#E6D2B2"),
    tiers: int = 3,
    dust_col: Optional[np.ndarray] = None,
    seed: int = 19,
) -> np.ndarray:
    """Velvety pillowy 3D piped whipped cream / microfoam dome with swirled ridges."""
    x, y = make_grid(w, h)
    canvas = np.zeros((h, w, 4), dtype=np.float32)

    # Stacked piped swirl tiers narrowing to a soft curved peak
    for i in range(tiers):
        frac = i / max(tiers - 1, 1)
        ty = cy - frac * ry * 0.85
        trx = rx * (1.0 - 0.34 * frac)
        try_ = ry * (0.44 - 0.08 * frac)
        # Wavy piped-star ridges along horizontal contour
        dx = (x - cx) / max(trx, 1.0)
        dy = (y - ty) / max(try_, 1.0)
        ridge = 0.08 * np.sin(dx * 11.0 + i * 2.1)
        d = np.hypot(dx, dy + ridge)
        m = smoothstep(1.06, 0.86, d)
        bump = 0.5 + 0.5 * np.sin(dx * 9.5 - dy * 4.0 + i * 1.7)
        alb = lerp(col_shadow, col_base, clamp01(0.45 + 0.45 * (1.0 - dy * 0.5) + 0.15 * bump))
        tier_layer = shade_mask_3d(
            m, alb,
            bevel_blur=10.0, height_scale=2.4, bump=bump * m, bump_strength=0.45,
            ambient=0.34, wrap=0.40, spec_strength=0.45, shininess=32.0,
            fresnel_strength=0.18, sss_strength=0.18, sss_col=hex_rgb("#FFF3DC"),
            rim_darken=0.10,
        )
        canvas = over(canvas, tier_layer)

    # Soft curly whipped peak at top
    peak_pts = [
        (cx - rx * 0.16, cy - ry * 0.82, rx * 0.22),
        (cx + rx * 0.02, cy - ry * 1.08, rx * 0.13),
        (cx + rx * 0.14, cy - ry * 1.24, rx * 0.055),
    ]
    pm = draw_spline_ribbon_mask(w, h, peak_pts)
    peak = shade_mask_3d(
        pm, col_base,
        bevel_blur=6.0, height_scale=2.2,
        ambient=0.36, spec_strength=0.48, shininess=38.0, rim_darken=0.08,
    )
    canvas = over(canvas, peak)

    # Optional spice / cocoa / cinnamon dust sprinkles
    if dust_col is not None:
        rng = np.random.default_rng(seed)
        dust_a = np.zeros((h, w), dtype=np.float32)
        for _ in range(90):
            sx = cx + rng.normal(0, rx * 0.42)
            sy = cy - ry * 0.42 + rng.normal(0, ry * 0.36)
            sr = float(rng.uniform(1.2, 3.0))
            ix0, ix1 = max(0, int(sx - sr - 2)), min(w, int(sx + sr + 3))
            iy0, iy1 = max(0, int(sy - sr - 2)), min(h, int(sy + sr + 3))
            if ix1 <= ix0 or iy1 <= iy0:
                continue
            dd = np.hypot(x[iy0:iy1, ix0:ix1] - sx, y[iy0:iy1, ix0:ix1] - sy)
            dust_a[iy0:iy1, ix0:ix1] = np.maximum(dust_a[iy0:iy1, ix0:ix1], smoothstep(sr + 0.8, sr * 0.3, dd) * 0.78)
        dust_a *= canvas[..., 3]
        canvas = over(canvas, make_rgba(dust_col, dust_a))

    return canvas


def save_supersampled(arr: np.ndarray, out_path: Path, target_size: Tuple[int, int]) -> None:
    out_path.parent.mkdir(parents=True, exist_ok=True)
    im = to_pil(arr)
    if im.size != target_size:
        im = im.resize(target_size, Image.Resampling.LANCZOS)
    im.save(out_path, format="PNG", optimize=True)


# ===========================================================================
# PART 1: 30 REALISTIC PAINTERLY INGREDIENT & UPGRADE ICONS (512 -> 256)
# ===========================================================================

BRASS_BASE = hex_rgb("#C99A49")
BRASS_DARK = hex_rgb("#6E4B1D")
COPPER_BASE = hex_rgb("#C86D42")
STEEL_BASE = hex_rgb("#B8C2CC")
CORK_BASE = hex_rgb("#B88958")
OAK_DARK = hex_rgb("#3A2114")
OAK_MID = hex_rgb("#6A4025")
OAK_WARM = hex_rgb("#966039")
MAHOG_DARK = hex_rgb("#24120D")
MAHOG_MID = hex_rgb("#4A2419")
MAHOG_WARM = hex_rgb("#6C3625")


def _new_icon(s: int = 512) -> np.ndarray:
    return np.zeros((s, s, 4), dtype=np.float32)


def _cork_lid(s: int, cx: float, y_top: float, y_bot: float, r_top: float, r_bot: float, seed: int = 12) -> np.ndarray:
    n = fbm_noise(s, s, seed=seed, octaves=(18, 42, 90))
    pores = (fbm_noise(s, s, seed=seed + 5, octaves=(32, 72)) < 0.36).astype(np.float32)
    alb = lerp(hex_rgb("#8C5D33"), hex_rgb("#CFA16E"), n) * (1.0 - 0.32 * pores)[..., None]
    return render_lathe_vessel(
        s, s, cx, y_top, y_bot,
        [(0.0, r_top), (0.15, r_top * 1.02), (0.85, r_bot * 1.01), (1.0, r_bot)],
        tilt_ratio=0.22, albedo_map=alb,
        spec_strength=0.14, shininess=16.0, fresnel_strength=0.10, open_top=False,
        texture_bump=n * 1.4 - pores * 1.2,
    )


def _brass_lid(s: int, cx: float, y_top: float, y_bot: float, r: float, seed: int = 14) -> np.ndarray:
    bn = brushed_noise(s, s, seed=seed, streak=16)
    alb = clamp01(BRASS_BASE[None, None, :] * (1.0 + 0.10 * bn[..., None]))
    lid = render_lathe_vessel(
        s, s, cx, y_top, y_bot,
        [(0.0, r * 0.94), (0.12, r), (0.50, r * 1.02), (0.88, r), (1.0, r * 0.95)],
        tilt_ratio=0.22, albedo_map=alb,
        spec_strength=0.92, shininess=68.0, metallic=0.88, fresnel_strength=0.30, open_top=False,
    )
    # Small brass finial knob on top
    knob = render_lathe_vessel(
        s, s, cx, y_top - 22, y_top + 4,
        [(0.0, r * 0.16), (0.35, r * 0.24), (0.72, r * 0.14), (1.0, r * 0.22)],
        tilt_ratio=0.24, albedo=BRASS_BASE * 1.06,
        spec_strength=0.95, shininess=75.0, metallic=0.90, open_top=False,
    )
    return over(lid, knob)


def _vintage_label(s: int, cx: float, y0: float, y1: float, half_w: float, accent: np.ndarray, seed: int = 21) -> np.ndarray:
    x, y = make_grid(s, s)
    dx = (x - cx) / max(half_w, 1.0)
    # Curved wrap slightly drooping at center for cylinder perspective
    curve = np.sqrt(np.maximum(0.0, 1.0 - np.clip(dx, -1.0, 1.0) ** 2)) * 12.0
    m = (
        smoothstep(1.02, 0.96, np.abs(dx))
        * smoothstep(y0 - 2, y0 + 2, y - curve)
        * smoothstep(y1 + 2, y1 - 2, y - curve)
    )
    n = fbm_noise(s, s, seed=seed, octaves=(12, 32))
    paper = lerp(hex_rgb("#DEC498"), hex_rgb("#F7EAD0"), n)
    # Cylindrical lighting across paper label
    shade = 0.72 + 0.34 * np.sqrt(np.maximum(0.05, 1.0 - np.clip(dx, -1.0, 1.0) ** 2)) * (0.85 - 0.30 * dx)
    col = paper * shade[..., None]
    # Border pinstripe & subtle ornament band
    inner_x = np.abs(dx)
    yc = y - curve
    ty = (yc - y0) / max(y1 - y0, 1.0)
    border = ((inner_x > 0.86) & (inner_x < 0.93)) | ((ty > 0.08) & (ty < 0.14)) | ((ty > 0.86) & (ty < 0.92))
    col = lerp(col, accent, border.astype(np.float32) * 0.78)
    # Decorative ink lines in center
    line1 = np.exp(-((ty - 0.44) / 0.05) ** 2) * smoothstep(0.66, 0.56, inner_x)
    line2 = np.exp(-((ty - 0.62) / 0.03) ** 2) * smoothstep(0.45, 0.36, inner_x)
    col = lerp(col, hex_rgb("#4A2D18"), clamp01(line1 * 0.55 + line2 * 0.45))
    return make_rgba(clamp01(col), m)


# ---- BASES (5) ----

def gen_ico_espresso() -> np.ndarray:
    """Glossy dark-roasted Arabica beans + gleaming brass portafilter basket rim."""
    s = 512
    c = _new_icon(s)
    # Brushed-brass portafilter handle extending lower-right
    h_pts = [(305, 295, 26), (395, 368, 30), (452, 414, 34)]
    walnut_m = draw_spline_ribbon_mask(s, s, h_pts)
    wg = woodgrain_rgb(s, s, hex_rgb("#24110A"), hex_rgb("#4C2515"), hex_rgb("#733D22"), seed=4)
    handle = shade_mask_3d(walnut_m, wg, bevel_blur=8.0, height_scale=2.5, spec_strength=0.45, shininess=38.0)
    # Brass collar joining handle to basket
    collar_m = draw_capsule_mask(s, s, (280, 275), (332, 318), 25, 23)
    collar = shade_mask_3d(collar_m, BRASS_BASE, bevel_blur=6.0, metallic=0.88, spec_strength=0.92, shininess=72.0)

    # Brushed-brass portafilter basket bowl
    bn = brushed_noise(s, s, seed=3, streak=18)
    brass_alb = clamp01(BRASS_BASE[None, None, :] * (1.0 + 0.08 * bn[..., None]))
    basket = render_lathe_vessel(
        s, s, 218, 178, 342,
        [(0.0, 146), (0.10, 152), (0.20, 134), (0.68, 122), (0.90, 96), (1.0, 74)],
        tilt_ratio=0.32, albedo_map=brass_alb,
        spec_strength=0.92, shininess=70.0, metallic=0.88, fresnel_strength=0.32,
        interior_col=hex_rgb("#30180D"), rim_thickness=14.0, open_top=True,
    )
    # Dark espresso ground bed peeking inside basket
    x, y = make_grid(s, s)
    gn = fbm_noise(s, s, seed=9, octaves=(24, 56, 110))
    bed_d = np.hypot((x - 218) / 132.0, (y - 184) / 40.0)
    bed_a = smoothstep(1.02, 0.94, bed_d)
    bed_col = lerp(hex_rgb("#221008"), hex_rgb("#5A301A"), gn)
    basket = over(basket, make_rgba(bed_col, bed_a))

    c = over(c, handle)
    c = over(c, collar)
    c = over(c, basket)

    # 4 plump glossy 3D-roasted Arabica beans nestled on top & foreground
    beans = [
        (168, 166, 44, 62, -32, 1),
        (264, 154, 42, 60, 28, 2),
        (218, 186, 46, 66, -6, 3),
        (134, 342, 46, 64, -48, 4),
        (222, 372, 48, 68, 26, 5),
    ]
    for bx, by, brx, bry, bang, bseed in beans:
        b = render_coffee_bean(s, s, bx, by, brx, bry, bang, seed=bseed)
        c = over(c, add_drop_shadow(b, 4, 8, 8, 0.36))

    return add_contact_ellipse_shadow(c, 224, 398, 155, 42, opacity=0.42, blur=16.0)


def gen_ico_filter() -> np.ndarray:
    """Glass Hario V60 pour-over carafe filled with glowing dark amber filter coffee."""
    s = 512
    c = _new_icon(s)
    # Glass server handle on right
    handle = render_handle(
        s, s,
        [(312, 272, 14), (374, 284, 15), (392, 342, 15), (366, 396, 14), (322, 404, 13)],
        hex_rgb("#D8EEF7"), glass=True,
    )
    c = over(c, handle)

    # Lower flared glass server carafe filled with glowing amber-ruby filter coffee
    server_profile = [
        (0.0, 68), (0.14, 62), (0.34, 96), (0.66, 132), (0.90, 128), (1.0, 108),
    ]
    server = render_glass_vessel(
        s, s, 232, 234, 434, server_profile,
        tilt_ratio=0.22,
        glass_tint=hex_rgb("#D8EEF5"), wall_opacity=0.28,
        liquid_level=0.38,
        liquid_col_top=hex_rgb("#C95C16"),
        liquid_col_bot=hex_rgb("#2C0E05"),
        liquid_meniscus_col=hex_rgb("#E27B24"),
        liquid_opacity=0.92,
        glass_base_thickness=0.09,
    )
    c = over(c, server)

    # Coffee drip stream falling from V60 tip into liquid
    drip_m = draw_capsule_mask(s, s, (232, 238), (232, 314), 5.0, 3.2)
    drip = shade_mask_3d(drip_m, hex_rgb("#9E3D0D"), bevel_blur=2.5, spec_strength=0.85, shininess=64.0)
    c = over(c, drip)

    # Upper V60 ribbed cone dripper perched on server neck
    # Paper filter folded edge peeking slightly above cone rim
    x, y = make_grid(s, s)
    paper_pts = [(146, 102), (234, 62), (322, 102), (308, 138), (160, 138)]
    paper_m = draw_poly_mask(s, s, paper_pts, aa_blur=1.0)
    pn = fbm_noise(s, s, seed=17, octaves=(14, 34))
    paper_alb = lerp(hex_rgb("#E8DAC0"), hex_rgb("#FBF4E6"), pn)
    paper = shade_mask_3d(paper_m, paper_alb, bevel_blur=5.0, spec_strength=0.14, rim_darken=0.12)
    c = over(c, paper)

    # V60 glass ribbed cone
    v60_profile = [(0.0, 118), (0.12, 108), (0.62, 62), (0.92, 30), (1.0, 74)]
    v60 = render_glass_vessel(
        s, s, 232, 102, 240, v60_profile,
        tilt_ratio=0.22,
        glass_tint=hex_rgb("#E0F2F7"), wall_opacity=0.36,
        liquid_level=0.22,
        liquid_col_top=hex_rgb("#5E2810"),
        liquid_col_bot=hex_rgb("#351408"),
        liquid_meniscus_col=hex_rgb("#B5652E"),
        liquid_opacity=0.84,
        glass_base_thickness=0.04,
    )
    # Spiral V60 glass ribs overlay
    rib_mask = np.zeros((s, s), dtype=np.float32)
    for k in range(-3, 4):
        pts = [(232 + k * 28, 116, 3.0), (232 + k * 19 + 8, 168, 2.5), (232 + k * 8 + 10, 220, 2.0)]
        rib_mask = np.maximum(rib_mask, draw_spline_ribbon_mask(s, s, pts))
    v60 = over(v60, make_rgba(np.array([1.0, 0.99, 0.96], dtype=np.float32), rib_mask * 0.38))
    c = over(c, v60)

    c = over(c, render_steam_wisps(s, s, [(215, 88, 68, 0.5), (255, 82, 74, 2.1)], opacity=0.30))
    return add_contact_ellipse_shadow(c, 232, 444, 128, 32, opacity=0.45, blur=14.0)


def gen_ico_black_tea() -> np.ndarray:
    """Apothecary amber glass tea jar with brass lid & loose dark Assam tea leaves inside."""
    s = 512
    c = _new_icon(s)

    def tea_leaves_interior(x, y):
        rng = np.random.default_rng(33)
        layer = np.zeros((s, s, 4), dtype=np.float32)
        # Packed loose dark twisted Assam tea leaves filling lower 70% of jar
        n = fbm_noise(s, s, seed=34, octaves=(18, 42, 92))
        fill_top = 216.0 + np.sin(x * 0.05) * 8.0 + (n - 0.5) * 18.0
        fill_a = smoothstep(-2.0, 3.0, y - fill_top)
        leaf_tex = lerp(hex_rgb("#1E0C06"), hex_rgb("#5A2710"), n)
        # Golden-amber tea tip flecks
        flecks = smoothstep(0.72, 0.88, fbm_noise(s, s, seed=39, octaves=(32, 72)))
        leaf_tex = lerp(leaf_tex, hex_rgb("#B86B24"), flecks * 0.65)
        layer = over(layer, make_rgba(leaf_tex, fill_a * 0.94))
        # Discrete twisted leaf fragments near the surface
        for i in range(18):
            lx = float(rng.uniform(162, 350))
            ly = float(rng.uniform(210, 385))
            ang = float(rng.uniform(-65, 65))
            lm = draw_ellipse_mask(s, s, lx, ly, rng.uniform(14, 26), rng.uniform(5, 9), ang)
            col = hex_rgb("#2A1107") if i % 2 == 0 else hex_rgb("#4B1F0C")
            layer = over(layer, make_rgba(col, lm * 0.78))
        return layer

    jar_profile = [
        (0.0, 78), (0.10, 74), (0.22, 118), (0.34, 134),
        (0.86, 130), (0.96, 118), (1.0, 102),
    ]
    jar = render_glass_vessel(
        s, s, 256, 138, 434, jar_profile,
        tilt_ratio=0.22,
        glass_tint=hex_rgb("#D87B22"),
        wall_opacity=0.42,
        liquid_level=None,
        interior_fn=tea_leaves_interior,
        glass_base_thickness=0.09,
    )
    c = over(c, jar)
    c = over(c, _vintage_label(s, 256, 268, 368, 96, hex_rgb("#7C2A14"), seed=41))
    c = over(c, _brass_lid(s, 256, 106, 150, 86, seed=18))
    return add_contact_ellipse_shadow(c, 256, 444, 126, 32, opacity=0.46, blur=14.0)


def gen_ico_green_tea() -> np.ndarray:
    """Delicate clear glass jar with vibrant emerald matcha/sencha leaves & soft sheen."""
    s = 512
    c = _new_icon(s)

    def matcha_interior(x, y):
        n = fbm_noise(s, s, seed=55, octaves=(16, 38, 86))
        mound_y = 224.0 + 0.0018 * ((x - 256.0) ** 2) - 18.0 * np.exp(-((x - 256.0) / 58.0) ** 2) + (n - 0.5) * 14.0
        fill_a = smoothstep(-2.0, 3.0, y - mound_y)
        col = lerp(hex_rgb("#266B28"), hex_rgb("#6BB844"), n)
        # Bright sunlit emerald powder ridge at top of mound
        ridge = np.exp(-((y - mound_y - 12.0) / 22.0) ** 2) * fill_a
        col = lerp(col, hex_rgb("#9EE05C"), ridge * 0.55)
        layer = make_rgba(col, fill_a * 0.96)
        # Rolled sencha leaf flecks
        rng = np.random.default_rng(56)
        for _ in range(16):
            lx = float(rng.uniform(164, 348))
            ly = float(rng.uniform(222, 390))
            lm = draw_ellipse_mask(s, s, lx, ly, rng.uniform(12, 22), rng.uniform(4, 7), rng.uniform(-50, 50))
            layer = over(layer, make_rgba(hex_rgb("#194D1E"), lm * 0.65))
        return layer

    jar_profile = [
        (0.0, 82), (0.10, 78), (0.24, 124), (0.40, 134),
        (0.86, 128), (0.96, 114), (1.0, 98),
    ]
    jar = render_glass_vessel(
        s, s, 256, 142, 430, jar_profile,
        tilt_ratio=0.22,
        glass_tint=hex_rgb("#DCF5E6"),
        wall_opacity=0.28,
        liquid_level=None,
        interior_fn=matcha_interior,
        glass_base_thickness=0.09,
    )
    c = over(c, jar)
    c = over(c, _cork_lid(s, 256, 108, 152, 86, 76, seed=57))
    # Two fresh emerald tea leaves resting at base foreground
    l1 = render_leaf(s, s, 162, 408, 104, 48, -18, hex_rgb("#1E6B2A"), hex_rgb("#54B844"), serrated=True, seed=5)
    l2 = render_leaf(s, s, 206, 424, 86, 40, 16, hex_rgb("#175622"), hex_rgb("#48A83B"), serrated=True, seed=6)
    c = over(c, add_drop_shadow(l1, 3, 6, 6, 0.35))
    c = over(c, add_drop_shadow(l2, 3, 6, 6, 0.35))
    return add_contact_ellipse_shadow(c, 256, 442, 134, 32, opacity=0.44, blur=14.0)


def gen_ico_cocoa() -> np.ndarray:
    """Vintage copper-lidded cocoa tin with velvety dark chocolate squares & cocoa dust."""
    s = 512
    c = _new_icon(s)
    # Vintage deep burgundy-brown cocoa tin
    tin_n = fbm_noise(s, s, seed=61, octaves=(10, 28))
    tin_alb = lerp(hex_rgb("#461F18"), hex_rgb("#682E22"), tin_n)
    tin = render_lathe_vessel(
        s, s, 232, 122, 412,
        [(0.0, 116), (0.04, 122), (0.10, 114), (0.92, 114), (0.96, 120), (1.0, 112)],
        tilt_ratio=0.22, albedo_map=tin_alb,
        spec_strength=0.48, shininess=38.0, metallic=0.22, open_top=False,
    )
    c = over(c, tin)
    c = over(c, _vintage_label(s, 232, 198, 342, 98, hex_rgb("#B87438"), seed=62))
    # Gleaming hammered-copper lid
    cn = brushed_noise(s, s, seed=63, streak=14)
    cop_alb = clamp01(COPPER_BASE[None, None, :] * (1.0 + 0.09 * cn[..., None]))
    lid = render_lathe_vessel(
        s, s, 232, 92, 136,
        [(0.0, 116), (0.15, 124), (0.85, 124), (1.0, 120)],
        tilt_ratio=0.22, albedo_map=cop_alb,
        spec_strength=0.95, shininess=72.0, metallic=0.90, open_top=False,
    )
    c = over(c, lid)

    # Velvety scattered cocoa powder pile at lower-right
    x, y = make_grid(s, s)
    pn = fbm_noise(s, s, seed=64, octaves=(24, 60, 120))
    pile_d = np.hypot((x - 356) / 76.0, (y - 422) / 28.0)
    pile_a = smoothstep(1.08, 0.35, pile_d + (pn - 0.5) * 0.28)
    pile_col = lerp(hex_rgb("#3C1C10"), hex_rgb("#6A3822"), pn)
    c = over(c, make_rgba(pile_col, pile_a * 0.92))

    # Two beveled 3D dark chocolate squares leaning in front
    def choc_square(cx, cy, size, ang):
        th = math.radians(ang)
        dx, dy = x - cx, y - cy
        ux = dx * math.cos(th) + dy * math.sin(th)
        uy = -dx * math.sin(th) + dy * math.cos(th)
        hs = size * 0.5
        qx = np.abs(ux) - (hs - 7.0)
        qy = np.abs(uy) - (hs - 7.0)
        sdf = np.hypot(np.maximum(qx, 0.0), np.maximum(qy, 0.0)) + np.minimum(np.maximum(qx, qy), 0.0) - 7.0
        m = smoothstep(1.5, -1.5, sdf)
        # Classic molded chocolate trapezoid bevel heightfield
        bevel = clamp01(-sdf / (size * 0.24))
        inner_recess = smoothstep(size * 0.28, size * 0.22, np.maximum(np.abs(ux), np.abs(uy)))
        h_field = bevel * 0.85 + inner_recess * 0.15
        alb = lerp(hex_rgb("#261009"), hex_rgb("#482113"), clamp01(0.4 + 0.4 * inner_recess + 0.2 * tin_n))
        return shade_mask_3d(
            m, alb, bevel_blur=4.0, height_scale=2.2, bump=h_field * m, bump_strength=1.1,
            spec_strength=0.62, shininess=48.0, fresnel_strength=0.22,
        )

    sq1 = choc_square(334, 368, 92, 16)
    sq2 = choc_square(276, 396, 86, -14)
    c = over(c, add_drop_shadow(sq1, 4, 8, 8, 0.40))
    c = over(c, add_drop_shadow(sq2, 4, 8, 8, 0.40))
    return add_contact_ellipse_shadow(c, 256, 444, 152, 34, opacity=0.45, blur=14.0)


# ---- LIQUIDS (5) ----

def gen_ico_water() -> np.ndarray:
    """Gleaming copper gooseneck pour-over kettle with warm specular bands & gentle steam curl."""
    s = 512
    c = _new_icon(s)
    # Dark wood handle on right
    h_pts = [(332, 232, 14), (404, 224, 16), (434, 272, 18), (414, 358, 17), (356, 376, 13)]
    h_m = draw_spline_ribbon_mask(s, s, h_pts)
    wg = woodgrain_rgb(s, s, hex_rgb("#1E0F0A"), hex_rgb("#3C1E14"), hex_rgb("#5A2E1E"), seed=71)
    c = over(c, shade_mask_3d(h_m, wg, bevel_blur=6.0, spec_strength=0.38, shininess=32.0))

    # Elegant S-curved copper gooseneck spout on left
    sp_pts = [
        (178, 372, 22), (124, 356, 18), (98, 294, 14),
        (100, 218, 11), (86, 164, 9), (66, 150, 7.5),
    ]
    sp_m = draw_spline_ribbon_mask(s, s, sp_pts)
    c = over(c, shade_mask_3d(sp_m, COPPER_BASE, bevel_blur=5.5, metallic=0.90, spec_strength=0.95, shininess=75.0))

    # Tapered copper kettle body
    cn = brushed_noise(s, s, seed=72, streak=18)
    cop_alb = clamp01(COPPER_BASE[None, None, :] * (1.0 + 0.08 * cn[..., None]))
    body = render_lathe_vessel(
        s, s, 260, 188, 412,
        [(0.0, 82), (0.08, 86), (0.28, 96), (0.72, 122), (0.94, 126), (1.0, 116)],
        tilt_ratio=0.22, albedo_map=cop_alb,
        spec_strength=0.96, shininess=78.0, metallic=0.90, fresnel_strength=0.34, open_top=False,
    )
    c = over(c, body)

    # Domed copper lid + dark wooden knob
    lid = render_lathe_vessel(
        s, s, 260, 152, 194,
        [(0.0, 32), (0.28, 66), (0.72, 86), (1.0, 88)],
        tilt_ratio=0.22, albedo_map=cop_alb * 1.05,
        spec_strength=0.96, shininess=78.0, metallic=0.90, open_top=False,
    )
    c = over(c, lid)
    knob_m = draw_ellipse_mask(s, s, 260, 136, 22, 18)
    c = over(c, shade_mask_3d(knob_m, hex_rgb("#351A10"), bevel_blur=5.0, spec_strength=0.45, shininess=38.0))

    # Delicate steam curl rising from gooseneck spout tip
    c = over(c, render_steam_wisps(s, s, [(62, 138, 96, 0.3), (80, 132, 82, 2.2)], opacity=0.42))
    return add_contact_ellipse_shadow(c, 256, 426, 136, 32, opacity=0.46, blur=14.0)


def gen_ico_milk() -> np.ndarray:
    """Glossy cream-white ceramic milk pitcher with soft 3D wrap lighting & rich milk sheen."""
    s = 512
    c = _new_icon(s)
    cer_alb = hex_rgb("#F4ECE0")
    # Graceful ceramic handle on right
    handle = render_handle(
        s, s,
        [(316, 186, 18), (388, 198, 19), (404, 268, 18), (376, 344, 17), (324, 354, 16)],
        cer_alb, spec_strength=0.72, shininess=62.0,
    )
    c = over(c, handle)

    # Flared pouring lip on left
    lip_pts = [(176, 146), (118, 168), (156, 222), (192, 210)]
    lip_m = draw_poly_mask(s, s, lip_pts, aa_blur=1.2)
    c = over(c, shade_mask_3d(lip_m, cer_alb, bevel_blur=8.0, spec_strength=0.72, shininess=62.0))

    # Bellied glossy cream ceramic pitcher body
    body = render_lathe_vessel(
        s, s, 248, 152, 424,
        [(0.0, 84), (0.16, 72), (0.46, 118), (0.72, 128), (0.92, 108), (1.0, 92)],
        tilt_ratio=0.25, albedo=cer_alb,
        spec_strength=0.78, shininess=68.0, ambient=0.30, fresnel_strength=0.26,
        interior_col=hex_rgb("#FFFDF7"), rim_thickness=11.0, open_top=True,
    )
    c = over(c, body)

    # Rich glossy white milk pooling cleanly inside pitcher mouth
    x, y = make_grid(s, s)
    d_m = np.hypot((x - 248) / 72.0, (y - 156) / 18.0)
    ma = smoothstep(1.04, 0.92, d_m)
    m_spec = np.exp(-(((x - 226) / 22.0) ** 2 + ((y - 152) / 6.0) ** 2)) * 0.45
    m_col = clamp01(hex_rgb("#FFFBF0")[None, None, :] + m_spec[..., None] * 0.4)
    c = over(c, make_rgba(m_col, ma))

    # Subtle cobalt-blue vintage stoneware stripe around pitcher belly
    belly_ring = smoothstep(2.5, 0.0, np.abs(y - (296.0 + 18.0 * np.sqrt(np.maximum(0.0, 1.0 - np.clip((x - 248) / 124.0, -1.0, 1.0) ** 2)))) - 4.0)
    belly_ring *= body[..., 3]
    c = over(c, make_rgba(hex_rgb("#5A7FA0"), belly_ring * 0.58))

    return add_contact_ellipse_shadow(c, 248, 438, 124, 30, opacity=0.44, blur=14.0)


def gen_ico_foam() -> np.ndarray:
    """Brushed-steel barista frothing pitcher overflowing with velvety pillowy microfoam peaks."""
    s = 512
    c = _new_icon(s)
    # Brushed steel handle
    handle = render_handle(
        s, s,
        [(330, 212, 14), (398, 224, 15), (406, 308, 15), (376, 384, 14), (324, 386, 13)],
        STEEL_BASE, spec_strength=0.92, shininess=78.0, metallic=0.88,
    )
    c = over(c, handle)

    # Steel frothing pitcher body
    sn = brushed_noise(s, s, seed=81, streak=20)
    st_alb = clamp01(STEEL_BASE[None, None, :] * (1.0 + 0.09 * sn[..., None]))
    pitcher = render_lathe_vessel(
        s, s, 248, 186, 428,
        [(0.0, 102), (0.12, 98), (0.65, 114), (0.94, 118), (1.0, 108)],
        tilt_ratio=0.22, albedo_map=st_alb,
        spec_strength=0.95, shininess=82.0, metallic=0.88, fresnel_strength=0.34,
        interior_col=hex_rgb("#68707A"), rim_thickness=8.0, open_top=True,
    )
    c = over(c, pitcher)

    # Billowing velvety microfoam dome overflowing above pitcher rim
    foam = render_whipped_cream_dome(
        s, s, 248, 184, 110, 96,
        col_base=hex_rgb("#FFFDF8"), col_shadow=hex_rgb("#E5DAC8"), tiers=3, seed=82,
    )
    # Subtle microfoam drip spilling down front left lip
    drip = draw_spline_ribbon_mask(s, s, [(186, 194, 16), (182, 232, 13), (186, 260, 8)])
    drip_l = shade_mask_3d(drip, hex_rgb("#FFFBF2"), bevel_blur=5.0, ambient=0.36, spec_strength=0.50, shininess=38.0, rim_darken=0.08)
    c = over(c, foam)
    c = over(c, drip_l)

    # Tiny glossy microfoam bubbles perched near rim
    rng = np.random.default_rng(83)
    for _ in range(14):
        bx, by = float(rng.uniform(174, 322)), float(rng.uniform(140, 196))
        br = float(rng.uniform(4.5, 9.0))
        bm = draw_ellipse_mask(s, s, bx, by, br, br)
        c = over(c, shade_mask_3d(bm, hex_rgb("#FFFFFF"), bevel_blur=2.5, spec_strength=0.85, shininess=64.0, rim_darken=0.14))

    return add_contact_ellipse_shadow(c, 248, 440, 128, 30, opacity=0.44, blur=14.0)


def gen_ico_oat_milk() -> np.ndarray:
    """Rustic glass milk bottle filled with warm ivory oat milk, cork stopper & golden wheat/oat stalk."""
    s = 512
    c = _new_icon(s)
    bottle_profile = [
        (0.0, 46), (0.06, 52), (0.14, 44), (0.28, 52),
        (0.44, 102), (0.56, 114), (0.90, 112), (0.97, 102), (1.0, 88),
    ]
    bottle = render_glass_vessel(
        s, s, 238, 126, 434, bottle_profile,
        tilt_ratio=0.22,
        glass_tint=hex_rgb("#E4F2EC"), wall_opacity=0.28,
        liquid_level=0.34,
        liquid_col_top=hex_rgb("#F7EBD2"),
        liquid_col_bot=hex_rgb("#D8C19A"),
        liquid_meniscus_col=hex_rgb("#FFF6E4"),
        liquid_opacity=0.96,
        glass_base_thickness=0.08,
    )
    c = over(c, bottle)
    c = over(c, _cork_lid(s, 238, 88, 134, 44, 38, seed=85))

    # Golden oat/wheat stalk resting diagonally across lower-right foreground
    stem = draw_spline_ribbon_mask(s, s, [(254, 432, 4.5), (306, 356, 4.2), (356, 266, 3.8), (398, 178, 3.0)])
    c = over(c, shade_mask_3d(stem, hex_rgb("#C9963A"), bevel_blur=2.5, spec_strength=0.32))
    # Plump golden oat grains & delicate awns along upper half of stalk
    for i in range(9):
        t = i / 8.0
        gx = 312 + t * 88
        gy = 342 - t * 168
        for side in (-1, 1):
            ox = gx + side * 16
            oy = gy - side * 6
            ang = -58 + side * 26
            gm = draw_ellipse_mask(s, s, ox, oy, 18, 8.5, ang)
            grain = shade_mask_3d(
                gm, hex_rgb("#E2B14B") if i % 2 == 0 else hex_rgb("#CFA03E"),
                bevel_blur=3.5, spec_strength=0.45, shininess=36.0,
            )
            c = over(c, grain)
    return add_contact_ellipse_shadow(c, 250, 446, 132, 30, opacity=0.44, blur=14.0)


def gen_ico_cream() -> np.ndarray:
    """Small glass cream carafe with heavy rich golden-ivory cream swirl & brass collar."""
    s = 512
    c = _new_icon(s)
    carafe_profile = [
        (0.0, 74), (0.12, 64), (0.28, 72),
        (0.56, 134), (0.84, 136), (0.96, 114), (1.0, 94),
    ]
    carafe = render_glass_vessel(
        s, s, 256, 154, 430, carafe_profile,
        tilt_ratio=0.24,
        glass_tint=hex_rgb("#EBF4F7"), wall_opacity=0.26,
        liquid_level=0.32,
        liquid_col_top=hex_rgb("#FFF4D8"),
        liquid_col_bot=hex_rgb("#E5CB9A"),
        liquid_meniscus_col=hex_rgb("#FFF9EA"),
        liquid_opacity=0.97,
        glass_base_thickness=0.09,
    )
    c = over(c, carafe)

    # Ornate brushed-brass collar wrapped around the narrow neck
    bn = brushed_noise(s, s, seed=88, streak=14)
    br_alb = clamp01(BRASS_BASE[None, None, :] * (1.0 + 0.08 * bn[..., None]))
    collar = render_lathe_vessel(
        s, s, 256, 186, 232,
        [(0.0, 68), (0.20, 74), (0.80, 74), (1.0, 70)],
        tilt_ratio=0.22, albedo_map=br_alb,
        spec_strength=0.94, shininess=72.0, metallic=0.90, open_top=False,
    )
    c = over(c, collar)

    # Lush swirled heavy cream peak crowning the carafe mouth
    swirl = render_whipped_cream_dome(
        s, s, 256, 152, 68, 56,
        col_base=hex_rgb("#FFF8E4"), col_shadow=hex_rgb("#E8D2A4"), tiers=2, seed=89,
    )
    c = over(c, swirl)
    return add_contact_ellipse_shadow(c, 256, 444, 128, 30, opacity=0.44, blur=14.0)


# ---- ADD-INS (8) ----

def gen_ico_cinnamon() -> np.ndarray:
    """Glass spice jar with multi-layered rolled Ceylon cinnamon bark sticks & warm cork lid."""
    s = 512
    c = _new_icon(s)

    def sticks_inside(x, y):
        layer = np.zeros((s, s, 4), dtype=np.float32)
        layer = over(layer, render_cinnamon_stick(s, s, (216, 184), (194, 396), 24, seed=1))
        layer = over(layer, render_cinnamon_stick(s, s, (296, 186), (318, 396), 24, seed=2))
        layer = over(layer, render_cinnamon_stick(s, s, (256, 176), (254, 400), 26, seed=3))
        return layer

    jar_profile = [
        (0.0, 86), (0.10, 82), (0.22, 122), (0.86, 120), (0.96, 108), (1.0, 94),
    ]
    jar = render_glass_vessel(
        s, s, 256, 146, 428, jar_profile,
        tilt_ratio=0.22,
        glass_tint=hex_rgb("#F2EFE8"), wall_opacity=0.26,
        liquid_level=None, interior_fn=sticks_inside, glass_base_thickness=0.09,
    )
    c = over(c, jar)
    c = over(c, _cork_lid(s, 256, 104, 156, 92, 80, seed=91))
    # One extra cinnamon stick resting horizontally in foreground for tactile richness
    fg_stick = render_cinnamon_stick(s, s, (132, 412), (346, 442), 20, seed=4)
    c = over(c, add_drop_shadow(fg_stick, 3, 6, 8, 0.38))
    return add_contact_ellipse_shadow(c, 256, 448, 142, 30, opacity=0.45, blur=14.0)


def gen_ico_vanilla() -> np.ndarray:
    """Tall amber glass syrup bottle with brass pour spout, cream vintage label & curved dark vanilla pods."""
    s = 512
    c = _new_icon(s)
    bottle_profile = [
        (0.0, 32), (0.16, 34), (0.30, 86), (0.42, 102),
        (0.90, 98), (0.97, 88), (1.0, 76),
    ]
    bottle = render_glass_vessel(
        s, s, 248, 128, 434, bottle_profile,
        tilt_ratio=0.22,
        glass_tint=hex_rgb("#C87224"), wall_opacity=0.38,
        liquid_level=0.24,
        liquid_col_top=hex_rgb("#B55814"),
        liquid_col_bot=hex_rgb("#3C1606"),
        liquid_meniscus_col=hex_rgb("#DC7E24"),
        liquid_opacity=0.90,
        glass_base_thickness=0.08,
    )
    c = over(c, bottle)
    c = over(c, _vintage_label(s, 248, 256, 372, 82, hex_rgb("#6E3D16"), seed=94))

    # Brushed-brass pour spout & collar on bottle neck
    collar = render_lathe_vessel(
        s, s, 248, 96, 140,
        [(0.0, 30), (0.20, 36), (0.85, 36), (1.0, 33)],
        tilt_ratio=0.22, albedo=BRASS_BASE,
        spec_strength=0.95, shininess=76.0, metallic=0.90, open_top=False,
    )
    spout_m = draw_spline_ribbon_mask(s, s, [(248, 100, 12), (252, 66, 9), (274, 48, 7)])
    spout = shade_mask_3d(spout_m, BRASS_BASE * 1.05, bevel_blur=4.0, metallic=0.90, spec_strength=0.95, shininess=80.0)
    c = over(c, collar)
    c = over(c, spout)

    # Two glossy dark curved vanilla bean pods resting at foreground base
    pod1 = draw_spline_ribbon_mask(s, s, [(136, 404, 8), (192, 424, 11), (262, 434, 10), (332, 420, 7), (370, 396, 4)])
    pod2 = draw_spline_ribbon_mask(s, s, [(168, 436, 7), (236, 446, 10), (312, 438, 9), (378, 412, 5)])
    c = over(c, add_drop_shadow(shade_mask_3d(pod1, hex_rgb("#2C160D"), bevel_blur=4.0, spec_strength=0.72, shininess=56.0), 2, 5, 6, 0.35))
    c = over(c, add_drop_shadow(shade_mask_3d(pod2, hex_rgb("#1E0E08"), bevel_blur=4.0, spec_strength=0.72, shininess=56.0), 2, 5, 6, 0.35))

    # Delicate creamy 5-petal vanilla orchid blossom accent at lower-left
    ox, oy = 178, 398
    for k in range(5):
        ang = k * 72 - 18
        rad = math.radians(ang)
        px = ox + math.cos(rad) * 24
        py = oy + math.sin(rad) * 24
        pm = draw_ellipse_mask(s, s, px, py, 24, 12, ang)
        c = over(c, shade_mask_3d(pm, hex_rgb("#F7EAC4"), bevel_blur=3.5, spec_strength=0.25, sss_strength=0.18))
    center_m = draw_ellipse_mask(s, s, ox, oy, 11, 11)
    c = over(c, shade_mask_3d(center_m, hex_rgb("#E8B63E"), bevel_blur=2.5, spec_strength=0.35))
    return add_contact_ellipse_shadow(c, 252, 452, 138, 28, opacity=0.45, blur=14.0)


def gen_ico_honey() -> np.ndarray:
    """Faceted glass honey jar glowing with golden amber honey, honey drip & wooden dipper."""
    s = 512
    c = _new_icon(s)
    # Wooden honey dipper emerging diagonally at top-right
    stick_m = draw_capsule_mask(s, s, (278, 178), (412, 74), 9, 8)
    wg = woodgrain_rgb(s, s, hex_rgb("#7A4922"), hex_rgb("#B67B3E"), hex_rgb("#D8A15D"), seed=98)
    c = over(c, shade_mask_3d(stick_m, wg, bevel_blur=3.5, spec_strength=0.30))
    # Grooved wooden honey dipper head at bottom of stick (slightly peeking above rim)
    for k in range(-2, 3):
        dx_k = 286 + k * 9.5
        dy_k = 172 - k * 7.5
        gm = draw_ellipse_mask(s, s, dx_k, dy_k, 10, 22, -38)
        c = over(c, shade_mask_3d(gm, hex_rgb("#C98A32"), bevel_blur=3.0, spec_strength=0.68, shininess=56.0))

    # Faceted rounded-hex glass honey jar filled with glowing liquid gold
    jar_profile = [
        (0.0, 92), (0.08, 86), (0.20, 126), (0.36, 138),
        (0.84, 132), (0.96, 114), (1.0, 96),
    ]
    jar = render_glass_vessel(
        s, s, 236, 168, 434, jar_profile,
        tilt_ratio=0.24,
        glass_tint=hex_rgb("#FFF2C8"), wall_opacity=0.28,
        liquid_level=0.14,
        liquid_col_top=hex_rgb("#F7B825"),
        liquid_col_bot=hex_rgb("#B85808"),
        liquid_meniscus_col=hex_rgb("#FFD24C"),
        liquid_opacity=0.94,
        glass_base_thickness=0.10,
    )
    # Subtle vertical faceted glass ridges across honey jar
    x, y = make_grid(s, s)
    facet_lines = (
        np.exp(-((x - 168) / 5.5) ** 2) + np.exp(-((x - 236) / 5.5) ** 2) + np.exp(-((x - 304) / 5.5) ** 2)
    ) * smoothstep(200, 230, y) * smoothstep(420, 385, y) * jar[..., 3]
    jar = over(jar, make_rgba(hex_rgb("#FFF6D4"), clamp01(facet_lines) * 0.28))
    c = over(c, jar)

    # Thick glossy golden honey drip oozing over the front left rim
    drip_m = draw_spline_ribbon_mask(
        s, s,
        [(168, 178, 16), (160, 218, 15), (162, 266, 12), (164, 302, 14)],
    )
    drip2_m = draw_spline_ribbon_mask(s, s, [(204, 184, 14), (206, 224, 12), (208, 248, 11)])
    drip_all = np.maximum(drip_m, drip2_m)
    drip_l = shade_mask_3d(
        drip_all, hex_rgb("#F5A618"),
        bevel_blur=5.0, height_scale=2.4,
        spec_strength=0.95, shininess=82.0, sss_strength=0.35, sss_col=hex_rgb("#FFE055"),
        rim_darken=0.14,
    )
    c = over(c, drip_l)
    return add_contact_ellipse_shadow(c, 238, 446, 134, 30, opacity=0.45, blur=14.0)


def gen_ico_caramel() -> np.ndarray:
    """Amber glass syrup bottle filled with glossy liquid caramel + brass spout & caramel swirl."""
    s = 512
    c = _new_icon(s)
    bottle_profile = [
        (0.0, 34), (0.15, 36), (0.30, 96), (0.44, 110),
        (0.88, 106), (0.96, 94), (1.0, 82),
    ]
    bottle = render_glass_vessel(
        s, s, 250, 126, 424, bottle_profile,
        tilt_ratio=0.22,
        glass_tint=hex_rgb("#E8A452"), wall_opacity=0.32,
        liquid_level=0.22,
        liquid_col_top=hex_rgb("#D87818"),
        liquid_col_bot=hex_rgb("#682806"),
        liquid_meniscus_col=hex_rgb("#F2A032"),
        liquid_opacity=0.96,
        glass_base_thickness=0.08,
    )
    c = over(c, bottle)
    c = over(c, _vintage_label(s, 250, 248, 354, 88, hex_rgb("#8C3E0E"), seed=103))

    # Brass pour spout
    collar = render_lathe_vessel(
        s, s, 250, 96, 138,
        [(0.0, 32), (0.2, 38), (0.85, 38), (1.0, 34)],
        tilt_ratio=0.22, albedo=BRASS_BASE,
        spec_strength=0.95, shininess=76.0, metallic=0.90, open_top=False,
    )
    spout_m = draw_spline_ribbon_mask(s, s, [(250, 100, 12), (254, 68, 9), (278, 52, 7)])
    c = over(c, collar)
    c = over(c, shade_mask_3d(spout_m, BRASS_BASE * 1.05, bevel_blur=4.0, metallic=0.90, spec_strength=0.95, shininess=80.0))

    # Glossy ribbon swirl of thick golden caramel pooling around the base
    swirl_m = draw_spline_ribbon_mask(
        s, s,
        [(128, 412, 16), (176, 434, 20), (254, 440, 22), (336, 426, 19), (382, 398, 14), (356, 376, 10)],
    )
    swirl = shade_mask_3d(
        swirl_m, hex_rgb("#D87216"),
        bevel_blur=6.5, height_scale=2.5,
        spec_strength=0.96, shininess=84.0, sss_strength=0.28, sss_col=hex_rgb("#FFB438"),
        rim_darken=0.16,
    )
    c = over(c, add_drop_shadow(swirl, 2, 6, 8, 0.36))
    return add_contact_ellipse_shadow(c, 254, 448, 146, 30, opacity=0.45, blur=14.0)


def gen_ico_cardamom() -> np.ndarray:
    """Glass apothecary spice jar containing shaded green cardamom pods & 8-pointed star anise."""
    s = 512
    c = _new_icon(s)

    def pods_inside(x, y):
        rng = np.random.default_rng(108)
        layer = np.zeros((s, s, 4), dtype=np.float32)
        for i in range(28):
            px = float(rng.uniform(164, 344))
            py = float(rng.uniform(222, 398))
            ang = float(rng.uniform(-75, 75))
            pm = draw_ellipse_mask(s, s, px, py, rng.uniform(18, 28), rng.uniform(10, 15), ang)
            col = hex_rgb("#6E8B42") if i % 2 == 0 else hex_rgb("#88A352")
            # Subtle ribbing on cardamom pod
            rib = 0.5 + 0.5 * np.sin((x - px) * 0.65 + (y - py) * 0.45)
            pod = shade_mask_3d(pm, col, bevel_blur=3.5, bump=rib * pm, bump_strength=0.35, spec_strength=0.32)
            layer = over(layer, pod)
        return layer

    jar_profile = [
        (0.0, 82), (0.10, 78), (0.24, 124), (0.86, 122), (0.96, 110), (1.0, 96),
    ]
    jar = render_glass_vessel(
        s, s, 236, 142, 424, jar_profile,
        tilt_ratio=0.22,
        glass_tint=hex_rgb("#E8F2E4"), wall_opacity=0.28,
        liquid_level=None, interior_fn=pods_inside, glass_base_thickness=0.09,
    )
    c = over(c, jar)
    c = over(c, _cork_lid(s, 236, 102, 152, 86, 76, seed=109))

    # Detailed 8-pointed woody brown star anise in lower-right foreground
    sx, sy = 342, 384
    star_m = np.zeros((s, s), dtype=np.float32)
    seed_layer = np.zeros((s, s, 4), dtype=np.float32)
    for k in range(8):
        ang = k * 45.0 + 14.0
        rad = math.radians(ang)
        px = sx + math.cos(rad) * 38.0
        py = sy + math.sin(rad) * 38.0
        pm = draw_ellipse_mask(s, s, px, py, 36.0, 14.0, ang)
        star_m = np.maximum(star_m, pm)
        # Shiny mahogany seed peeking inside each boat-like carpel
        sdm = draw_ellipse_mask(s, s, sx + math.cos(rad) * 34.0, sy + math.sin(rad) * 34.0, 12.0, 6.0, ang)
        seed_layer = over(seed_layer, shade_mask_3d(sdm, hex_rgb("#9E4B1E"), bevel_blur=2.0, spec_strength=0.88, shininess=68.0))
    star_m = np.maximum(star_m, draw_ellipse_mask(s, s, sx, sy, 22, 22))
    sn = fbm_noise(s, s, seed=110, octaves=(18, 44))
    star_alb = lerp(hex_rgb("#482010"), hex_rgb("#7C3B1E"), sn)
    star = shade_mask_3d(star_m, star_alb, bevel_blur=5.0, height_scale=2.2, spec_strength=0.35, shininess=28.0)
    star = over(star, seed_layer)
    c = over(c, add_drop_shadow(star, 4, 8, 8, 0.42))
    return add_contact_ellipse_shadow(c, 256, 444, 146, 30, opacity=0.45, blur=14.0)


def gen_ico_ginger() -> np.ndarray:
    """Organic textured fresh golden ginger root knobs & glowing translucent slices."""
    s = 512
    c = _new_icon(s)
    x, y = make_grid(s, s)
    # Organic multi-knobby ginger rhizome silhouette
    knobs = [
        (178, 258, 72, 56, -18),
        (262, 240, 82, 60, 10),
        (342, 206, 54, 44, -22),
        (292, 168, 44, 52, 8),
        (122, 294, 48, 38, -28),
        (352, 286, 56, 42, 22),
    ]
    root_m = np.zeros((s, s), dtype=np.float32)
    for kx, ky, krx, kry, kang in knobs:
        root_m = np.maximum(root_m, draw_ellipse_mask(s, s, kx, ky, krx, kry, kang))
    root_m = smoothstep(0.32, 0.68, blur_array(root_m, 7.0))

    # Golden-tan ginger skin with papery concentric growth rings
    n = fbm_noise(s, s, seed=114, octaves=(12, 32, 72))
    rings = np.exp(-((np.sin((x * 0.065 + y * 0.025 + n * 2.4))) / 0.14) ** 2) * 0.45
    skin_alb = lerp(hex_rgb("#A6753A"), hex_rgb("#DFB164"), n)
    skin_alb = lerp(skin_alb, hex_rgb("#6E451E"), rings * 0.55)
    root = shade_mask_3d(
        root_m, skin_alb,
        bevel_blur=18.0, height_scale=2.8, bump=n * 0.5 - rings * 0.35, bump_strength=0.45,
        spec_strength=0.28, shininess=24.0, fresnel_strength=0.18, rim_darken=0.20,
    )
    c = over(c, add_drop_shadow(root, 4, 10, 12, 0.40))

    # Two luminous translucent pale-yellow freshly cut ginger coin slices in front
    def ginger_slice(cx, cy, rx, ry, ang, seed_s):
        sl_m = draw_ellipse_mask(s, s, cx, cy, rx, ry, ang)
        th = math.radians(ang)
        ux = ((x - cx) * math.cos(th) + (y - cy) * math.sin(th)) / rx
        uy = (-(x - cx) * math.sin(th) + (y - cy) * math.cos(th)) / ry
        r = np.hypot(ux, uy)
        sn = fbm_noise(s, s, seed=seed_s, octaves=(16, 40))
        is_rim = smoothstep(0.86, 0.94, r)
        flesh = lerp(hex_rgb("#E8C858"), hex_rgb("#FFF0A6"), clamp01(0.45 + 0.35 * (1.0 - r) + 0.25 * sn))
        # Subtle fibrous vascular ring inside slice
        ring = np.exp(-((r - 0.62) / 0.06) ** 2) * 0.22
        flesh = lerp(flesh, hex_rgb("#C99E34"), ring)
        alb = lerp(flesh, hex_rgb("#9B6830"), is_rim)
        return shade_mask_3d(
            sl_m, alb, bevel_blur=5.0, height_scale=1.6,
            spec_strength=0.58, shininess=44.0, sss_strength=0.35, sss_col=hex_rgb("#FFE97A"),
            rim_darken=0.12,
        )

    s1 = ginger_slice(226, 366, 72, 50, -14, 115)
    s2 = ginger_slice(334, 380, 64, 46, 18, 116)
    c = over(c, add_drop_shadow(s1, 3, 7, 8, 0.38))
    c = over(c, add_drop_shadow(s2, 3, 7, 8, 0.38))
    return add_contact_ellipse_shadow(c, 256, 428, 152, 34, opacity=0.42, blur=16.0)


def gen_ico_mint() -> np.ndarray:
    """Lush cluster of veined emerald mint leaves with tiny sparkling dew drops."""
    s = 512
    c = _new_icon(s)
    # Central woody-green stem
    stem = draw_spline_ribbon_mask(s, s, [(256, 438, 7), (254, 342, 6), (258, 224, 5)])
    c = over(c, shade_mask_3d(stem, hex_rgb("#1F5A26"), bevel_blur=3.0, spec_strength=0.30))

    # 5 overlapping lush 3D veined mint leaves
    leaves = [
        (164, 294, 210, 126, -142, "#134C22", "#358C3B", 1),
        (348, 290, 210, 126, -38, "#165426", "#3E9842", 2),
        (178, 198, 190, 116, -124, "#1A602A", "#48AA48", 3),
        (334, 196, 190, 116, -56, "#1E6A2E", "#52B84E", 4),
        (256, 156, 196, 118, -90, "#247634", "#64C858", 5),
    ]
    for lx, ly, ll, lw, lang, cb, ct, lseed in leaves:
        lf = render_leaf(s, s, lx, ly, ll, lw, lang, hex_rgb(cb), hex_rgb(ct), serrated=True, seed=lseed)
        c = over(c, add_drop_shadow(lf, 3, 7, 8, 0.34))

    # Sparkling crystal dew drops resting on the leaves
    drops = render_condensation_droplets(s, s, (124, 110, 388, 355), count=14, seed=120, clip_mask=c[..., 3])
    c = over(c, drops)
    return add_contact_ellipse_shadow(c, 256, 434, 134, 30, opacity=0.38, blur=16.0)


def gen_ico_citrus() -> np.ndarray:
    """Translucent sunlit orange wheel slice with juicy pulp segments & curled aromatic peel."""
    s = 512
    c = _new_icon(s)
    # Curled spiral orange zest peel ribbon curving behind/below the wheel
    peel_pts = [
        (320, 314, 16), (378, 342, 18), (416, 384, 16),
        (392, 424, 14), (336, 428, 12), (308, 396, 10), (336, 376, 8),
    ]
    peel_m = draw_spline_ribbon_mask(s, s, peel_pts)
    pn = fbm_noise(s, s, seed=123, octaves=(24, 60))
    peel_alb = lerp(hex_rgb("#D85408"), hex_rgb("#FF9618"), pn)
    peel = shade_mask_3d(peel_m, peel_alb, bevel_blur=5.0, bump=pn, bump_strength=0.4, spec_strength=0.62, shininess=48.0)

    # Secondary angled orange slice behind
    back_wheel = render_orange_wheel(s, s, 198, 224, 134, tilt_y=0.92, angle_deg=-22)
    # Main hero sunlit translucent orange wheel
    main_wheel = render_orange_wheel(s, s, 264, 266, 152, tilt_y=0.96, angle_deg=12)

    c = over(c, add_drop_shadow(back_wheel, 4, 8, 10, 0.36))
    c = over(c, add_drop_shadow(main_wheel, 4, 10, 12, 0.42))
    c = over(c, add_drop_shadow(peel, 3, 6, 8, 0.38))
    return add_contact_ellipse_shadow(c, 256, 436, 154, 32, opacity=0.44, blur=15.0)


# ---- PASTRIES (3) ----

def _render_croissant(s: int, cx: float, cy: float, scale: float = 1.0, seed: int = 130) -> np.ndarray:
    """Reusable realistic flaky butter croissant with overlapping laminated crescent segments."""
    x, y = make_grid(s, s)
    c = np.zeros((s, s, 4), dtype=np.float32)
    n = fbm_noise(s, s, seed=seed, octaves=(14, 34, 78))

    # 5 overlapping crescent pastry segments from outer tips inward to plump center
    # (dx, dy, rx, ry, angle_deg, toast_darkness)
    segs = [
        (-138, 62, 54, 36, -42, 0.25),
        (138, 56, 54, 36, 40, 0.25),
        (-86, 18, 72, 56, -26, 0.14),
        (86, 14, 72, 56, 24, 0.14),
        (0, -10, 88, 74, -2, 0.04),
    ]
    for idx, (dx, dy, rx, ry, ang, toast) in enumerate(segs):
        sx = cx + dx * scale
        sy = cy + dy * scale
        srx = rx * scale
        sry = ry * scale
        m = draw_ellipse_mask(s, s, sx, sy, srx, sry, ang)
        # Flaky laminated pastry ridges running across each segment
        th = math.radians(ang)
        ux = ((x - sx) * math.cos(th) + (y - sy) * math.sin(th)) / max(srx, 1.0)
        uy = (-(x - sx) * math.sin(th) + (y - sy) * math.cos(th)) / max(sry, 1.0)
        flakes = 0.5 + 0.5 * np.sin(uy * 16.0 + n * 4.5 + idx)
        r_dist = np.hypot(ux, uy)

        c_golden = hex_rgb("#E29A3E")
        c_crust = hex_rgb("#964716")
        c_crumb = hex_rgb("#F4C46B")
        alb = lerp(c_crust, c_golden, smoothstep(0.15, 0.72, (1.0 - r_dist * 0.45) * 0.65 + n * 0.35 - toast))
        alb = lerp(alb, c_crumb, smoothstep(0.68, 0.96, flakes * 0.65 + (1.0 - r_dist) * 0.35) * 0.42)
        # Dark toasted crisp edge along segment seam
        seam_dark = smoothstep(0.65, 1.0, r_dist) * 0.35
        alb = alb * (1.0 - seam_dark)[..., None]

        seg_l = shade_mask_3d(
            m, alb,
            bevel_blur=14.0 * scale, height_scale=2.8,
            bump=flakes * 0.45 + n * 0.35, bump_strength=0.42,
            ambient=0.24, spec_strength=0.62, shininess=44.0,  # glossy egg-wash sheen!
            fresnel_strength=0.22, fresnel_col=hex_rgb("#FFE4A6"), rim_darken=0.22,
        )
        c = over(c, add_drop_shadow(seg_l, 2 * scale, 5 * scale, 6 * scale, 0.32))
    return c


def gen_ico_pastry() -> np.ndarray:
    """Realistic layered golden-brown flaky butter croissant with glossy egg-wash highlights."""
    s = 512
    c = _render_croissant(s, 256, 266, scale=1.08, seed=131)
    return add_contact_ellipse_shadow(c, 256, 386, 174, 42, opacity=0.45, blur=16.0)


def gen_ico_cinnamon_bun() -> np.ndarray:
    """Spiral baked cinnamon roll drizzled with glossy vanilla cream glaze."""
    s = 512
    c = _new_icon(s)
    x, y = make_grid(s, s)
    cx, cy = 256.0, 264.0
    rx, ry = 176.0, 146.0

    # Slightly organic scalloped bun contour
    dx = (x - cx) / rx
    dy = (y - cy) / ry
    r = np.hypot(dx, dy)
    ang = np.arctan2(dy, dx)
    wobble = 0.045 * np.sin(ang * 5.0 + 0.6) + 0.025 * np.cos(ang * 3.0 - 0.8)
    bun_m = smoothstep(1.0 + wobble + 0.015, 1.0 + wobble - 0.015, r)

    # Baked dough spiral coil pattern — crisp, deep, unmistakable swirled cinnamon layers!
    n = fbm_noise(s, s, seed=135, octaves=(14, 34, 72))
    spiral_val = np.sin(r * 21.5 - ang * 1.0 + n * 0.85)
    # Deep caramelized cinnamon-sugar crevice vs puffy golden dough coil
    crevice = smoothstep(0.18, -0.78, spiral_val) * smoothstep(0.95, 0.78, r)
    coil_dome = clamp01(0.5 + 0.5 * spiral_val) * smoothstep(1.0, 0.80, r)

    c_dough = lerp(hex_rgb("#B86822"), hex_rgb("#F0AF56"), clamp01(0.35 + 0.48 * coil_dome + 0.22 * n))
    c_cinn = hex_rgb("#3C1608")
    alb = lerp(c_dough, c_cinn, crevice * 0.92)
    # Slightly deeper baked golden crust along outer edge
    alb = lerp(alb, hex_rgb("#783712"), smoothstep(0.76, 1.02, r) * 0.62)

    bun = shade_mask_3d(
        bun_m, alb,
        bevel_blur=18.0, height_scale=3.1,
        bump=coil_dome * 1.05 - crevice * 0.85 + n * 0.22, bump_strength=0.82,
        ambient=0.26, spec_strength=0.44, shininess=34.0,
        fresnel_strength=0.20, rim_darken=0.22,
    )
    c = over(c, bun)

    # Graceful glossy vanilla cream glaze drizzled in clean S-ribbons so the golden spiral shines through!
    glaze_m = np.zeros((s, s), dtype=np.float32)
    ribbons = [
        [(132, 206, 9), (192, 184, 11), (266, 198, 10), (338, 188, 9), (386, 214, 7)],
        [(118, 256, 8), (186, 232, 11), (258, 252, 12), (332, 238, 10), (394, 266, 7)],
        [(132, 304, 8), (202, 282, 10), (274, 304, 11), (344, 288, 9), (384, 314, 6)],
        [(172, 348, 7), (242, 332, 9), (314, 348, 8), (354, 362, 6)],
    ]
    for rpts in ribbons:
        glaze_m = np.maximum(glaze_m, draw_spline_ribbon_mask(s, s, rpts))
    glaze_m = smoothstep(0.32, 0.68, blur_array(glaze_m, 2.2)) * bun_m

    glaze = shade_mask_3d(
        glaze_m, hex_rgb("#FFF9EE"),
        bevel_blur=4.5, height_scale=2.2,
        ambient=0.38, spec_strength=0.94, shininess=80.0,
        fresnel_strength=0.24, rim_darken=0.08,
    )
    c = over(c, add_drop_shadow(glaze, 2, 4, 5, 0.26))
    return add_contact_ellipse_shadow(c, 256, 412, 178, 38, opacity=0.45, blur=16.0)


def gen_ico_lemon_cake() -> np.ndarray:
    """Golden sponge lemon loaf slice topped with glossy white citrus icing & lemon zest."""
    s = 512
    c = _new_icon(s)
    x, y = make_grid(s, s)
    n = fbm_noise(s, s, seed=140, octaves=(18, 44, 96))
    pores = (fbm_noise(s, s, seed=141, octaves=(36, 84)) < 0.34).astype(np.float32)

    # Side baked golden-brown crust (3D depth perspective to the upper-right)
    side_pts = [(346, 164), (416, 198), (410, 368), (344, 410)]
    side_m = draw_poly_mask(s, s, side_pts, aa_blur=1.0)
    crust_alb = lerp(hex_rgb("#8C4E1A"), hex_rgb("#C98332"), n)
    side = shade_mask_3d(side_m, crust_alb, bevel_blur=8.0, bump=n * 0.4, spec_strength=0.25, rim_darken=0.22)
    c = over(c, side)

    # Front golden porous lemon sponge loaf slice face
    front_pts = [
        (114, 192), (168, 152), (262, 146), (348, 164),
        (344, 410), (112, 404),
    ]
    front_m = draw_poly_mask(s, s, front_pts, aa_blur=1.2)
    # Soft toasted outer border around sponge crumb
    edge_blur = blur_array(front_m, 14.0)
    is_crust = smoothstep(0.86, 0.45, edge_blur)
    crumb_alb = lerp(hex_rgb("#E8B938"), hex_rgb("#FCE076"), n) * (1.0 - 0.16 * pores)[..., None]
    front_alb = lerp(crumb_alb, hex_rgb("#B56D24"), is_crust * 0.72)
    front = shade_mask_3d(
        front_m, front_alb,
        bevel_blur=10.0, height_scale=1.8, bump=n * 0.4 - pores * 0.55, bump_strength=0.55,
        ambient=0.30, spec_strength=0.22, shininess=22.0, sss_strength=0.14, sss_col=hex_rgb("#FFE668"),
    )
    c = over(c, front)

    # Thick glossy white lemon icing cap + luscious drips running down front sponge
    icing_pts = [
        (106, 196), (164, 146), (268, 134), (358, 156), (422, 194),
        (414, 224), (352, 196), (318, 226), (296, 198), (242, 238),
        (216, 202), (162, 258), (144, 214), (108, 222),
    ]
    icing_m = draw_poly_mask(s, s, icing_pts, aa_blur=1.2)
    # Rounded thick drips
    drip1 = draw_spline_ribbon_mask(s, s, [(158, 204, 16), (156, 268, 14), (158, 294, 12)])
    drip2 = draw_spline_ribbon_mask(s, s, [(240, 194, 17), (242, 252, 14), (244, 274, 12)])
    drip3 = draw_spline_ribbon_mask(s, s, [(318, 196, 15), (320, 244, 12)])
    icing_m = smoothstep(0.32, 0.65, blur_array(np.maximum.reduce([icing_m, drip1, drip2, drip3]), 3.0))

    icing = shade_mask_3d(
        icing_m, hex_rgb("#FCFBF5"),
        bevel_blur=8.0, height_scale=2.5,
        ambient=0.38, spec_strength=0.92, shininess=78.0, fresnel_strength=0.24, rim_darken=0.10,
    )
    c = over(c, add_drop_shadow(icing, 2, 6, 7, 0.28))

    # Bright yellow grated lemon zest curls sprinkled over the white icing
    rng = np.random.default_rng(142)
    for _ in range(28):
        zx = float(rng.uniform(138, 378))
        zy = float(rng.uniform(148, 204))
        zm = draw_ellipse_mask(s, s, zx, zy, rng.uniform(5.5, 11.0), rng.uniform(2.2, 3.8), rng.uniform(-80, 80))
        zm *= icing_m
        c = over(c, make_rgba(hex_rgb("#F7D018"), zm * 0.92))

    # Tiny sunlit lemon slice resting atop right corner
    lemon = render_orange_wheel(s, s, 326, 146, 56, tilt_y=0.72, angle_deg=-24, half_slice=False)
    # Shift hue from orange toward bright lemon yellow
    lemon_y = lemon.copy()
    lemon_y[..., 1] = clamp01(lemon_y[..., 1] * 1.28)
    lemon_y[..., 2] = clamp01(lemon_y[..., 2] * 0.72)
    c = over(c, add_drop_shadow(lemon_y, 2, 5, 6, 0.32))
    return add_contact_ellipse_shadow(c, 260, 418, 168, 36, opacity=0.45, blur=16.0)


# ---- ICE & SHOP UPGRADES (9) ----

def gen_ico_ice() -> np.ndarray:
    """Glistening stack of translucent crystal-blue ice cubes with crisp white internal refractions."""
    s = 512
    c = _new_icon(s)
    # Three overlapping tumbled crystal-blue ice cubes
    q1 = render_ice_cube(s, s, 192, 306, 174, angle_deg=-16, tint=hex_rgb("#80C4F4"), opacity=0.90)
    q2 = render_ice_cube(s, s, 324, 314, 168, angle_deg=18, tint=hex_rgb("#74B8EE"), opacity=0.90)
    q3 = render_ice_cube(s, s, 256, 194, 172, angle_deg=6, tint=hex_rgb("#94D4FF"), opacity=0.92)
    c = over(c, add_drop_shadow(q1, 4, 8, 10, 0.34, tint=(0.06, 0.14, 0.24)))
    c = over(c, add_drop_shadow(q2, 4, 8, 10, 0.34, tint=(0.06, 0.14, 0.24)))
    c = over(c, add_drop_shadow(q3, 4, 10, 12, 0.36, tint=(0.06, 0.14, 0.24)))

    # Crisp cold sparkle glints
    x, y = make_grid(s, s)
    for gx, gy, gr in [(194, 146, 22), (316, 258, 18), (154, 272, 16)]:
        star = (
            np.exp(-((np.abs(x - gx) / 2.2) ** 2 + ((y - gy) / gr) ** 2))
            + np.exp(-((np.abs(y - gy) / 2.2) ** 2 + ((x - gx) / gr) ** 2))
            + np.exp(-(((x - gx) ** 2 + (y - gy) ** 2) / (gr * 0.22) ** 2))
        )
        c = over(c, make_rgba(np.array([1.0, 1.0, 1.0], dtype=np.float32), clamp01(star) * 0.92))
    return add_contact_ellipse_shadow(c, 256, 422, 164, 34, opacity=0.40, blur=16.0, tint=(0.05, 0.12, 0.20))


def gen_ico_upg_grinder() -> np.ndarray:
    """Vintage brushed-brass & oak hand-crank burr coffee grinder."""
    s = 512
    c = _new_icon(s)
    x, y = make_grid(s, s)
    wg = woodgrain_rgb(s, s, OAK_DARK, OAK_MID, OAK_WARM, seed=150)

    # Oak wooden base plinth & box body
    plinth_m = draw_poly_mask(s, s, [(112, 412), (400, 412), (392, 444), (120, 444)], aa_blur=1.0)
    box_m = draw_poly_mask(s, s, [(134, 248), (378, 248), (378, 416), (134, 416)], aa_blur=1.0)
    top_trim_m = draw_poly_mask(s, s, [(118, 226), (394, 226), (384, 254), (128, 254)], aa_blur=1.0)

    c = over(c, shade_mask_3d(plinth_m, wg * 0.88, bevel_blur=6.0, spec_strength=0.35))
    c = over(c, shade_mask_3d(box_m, wg, bevel_blur=10.0, spec_strength=0.32, rim_darken=0.24))
    c = over(c, shade_mask_3d(top_trim_m, wg * 1.06, bevel_blur=6.0, spec_strength=0.42))

    # Recessed front coffee grounds drawer + brass pull knob
    drw_m = draw_poly_mask(s, s, [(164, 286), (348, 286), (348, 392), (164, 392)], aa_blur=1.0)
    # Dark drawer gap shadow
    c = over(c, make_rgba(hex_rgb("#1A0B05"), blur_array(drw_m, 4.0) * 0.85))
    drw_in = draw_poly_mask(s, s, [(172, 294), (340, 294), (340, 384), (172, 384)], aa_blur=1.0)
    c = over(c, shade_mask_3d(drw_in, wg * 1.08, bevel_blur=6.0, spec_strength=0.36))
    knob_m = draw_ellipse_mask(s, s, 256, 340, 20, 20)
    c = over(c, add_drop_shadow(shade_mask_3d(knob_m, BRASS_BASE, bevel_blur=5.0, metallic=0.90, spec_strength=0.95, shininess=76.0), 2, 5, 5, 0.45))

    # Flared brushed-brass burr hopper bowl atop the oak box
    bn = brushed_noise(s, s, seed=151, streak=14)
    br_alb = clamp01(BRASS_BASE[None, None, :] * (1.0 + 0.09 * bn[..., None]))
    hopper = render_lathe_vessel(
        s, s, 256, 134, 228,
        [(0.0, 96), (0.14, 84), (0.52, 56), (0.85, 62), (1.0, 78)],
        tilt_ratio=0.22, albedo_map=br_alb,
        spec_strength=0.96, shininess=76.0, metallic=0.90, fresnel_strength=0.34,
        interior_col=hex_rgb("#3C2210"), rim_thickness=9.0, open_top=True,
    )
    c = over(c, hopper)

    # Central brass spindle + S-curved hand crank + turned wooden handle knob
    spindle = render_lathe_vessel(
        s, s, 256, 86, 146,
        [(0.0, 14), (0.3, 18), (0.6, 12), (1.0, 14)],
        tilt_ratio=0.20, albedo=BRASS_BASE * 1.08,
        spec_strength=0.96, metallic=0.92, open_top=False,
    )
    crank_m = draw_spline_ribbon_mask(s, s, [(256, 102, 11), (316, 98, 10), (364, 118, 10), (402, 112, 9)])
    crank = shade_mask_3d(crank_m, BRASS_BASE * 1.05, bevel_blur=4.0, metallic=0.90, spec_strength=0.96, shininess=78.0)
    handle_knob = render_lathe_vessel(
        s, s, 404, 52, 114,
        [(0.0, 18), (0.35, 24), (0.75, 16), (1.0, 12)],
        tilt_ratio=0.22, albedo_map=wg * 1.12,
        spec_strength=0.48, shininess=42.0, open_top=False,
    )
    c = over(c, spindle)
    c = over(c, crank)
    c = over(c, handle_knob)
    return add_contact_ellipse_shadow(c, 256, 452, 162, 30, opacity=0.46, blur=14.0)


def gen_ico_upg_steamer() -> np.ndarray:
    """Gleaming brass espresso steam wand & pressure valve releasing soft steam."""
    s = 512
    c = _new_icon(s)
    bn = brushed_noise(s, s, seed=155, streak=16)
    br_alb = clamp01(BRASS_BASE[None, None, :] * (1.0 + 0.08 * bn[..., None]))

    # Soft translucent steam plume billowing from wand tip at lower-right
    steam_plume = render_steam_wisps(
        s, s,
        [(334, 444, 146, 0.2), (366, 452, 152, 1.8), (398, 434, 134, 3.1)],
        tint=(0.98, 0.99, 1.0), opacity=0.52,
    )
    # Extra radial steam puff at nozzle tip
    x, y = make_grid(s, s)
    puff = np.exp(-(((x - 368) / 76.0) ** 2 + ((y - 388) / 58.0) ** 2)) * 0.44
    puff += np.exp(-(((x - 398) / 58.0) ** 2 + ((y - 422) / 48.0) ** 2)) * 0.32
    c = over(c, make_rgba(np.array([0.98, 0.98, 1.0], dtype=np.float32), clamp01(puff)))
    c = over(c, steam_plume)

    # Curved gleaming brass & chrome steam wand pipe
    wand_pts = [
        (164, 186, 17), (192, 248, 15), (242, 306, 13), (308, 344, 12), (344, 362, 14),
    ]
    wand_m = draw_spline_ribbon_mask(s, s, wand_pts)
    wand = shade_mask_3d(wand_m, STEEL_BASE * 1.05, bevel_blur=5.0, metallic=0.92, spec_strength=0.98, shininess=84.0)
    # Dark rubber heat-guard grip sleeve midway down wand
    grip_m = draw_capsule_mask(s, s, (206, 266), (254, 314), 19, 18)
    grip = shade_mask_3d(grip_m, hex_rgb("#261F1E"), bevel_blur=5.0, spec_strength=0.45, shininess=38.0)
    # Brass multi-hole steam nozzle tip
    tip_m = draw_capsule_mask(s, s, (318, 348), (352, 366), 15, 17)
    tip = shade_mask_3d(tip_m, BRASS_BASE, bevel_blur=4.5, metallic=0.92, spec_strength=0.98, shininess=80.0)
    c = over(c, wand)
    c = over(c, grip)
    c = over(c, tip)

    # Heavy brass manifold valve block & knurled steam wheel at top-left
    manifold = render_lathe_vessel(
        s, s, 162, 132, 212,
        [(0.0, 44), (0.18, 52), (0.82, 52), (1.0, 42)],
        tilt_ratio=0.22, albedo_map=br_alb,
        spec_strength=0.96, shininess=76.0, metallic=0.90, open_top=False,
    )
    c = over(c, manifold)

    # Round vintage brass pressure gauge mounted atop valve
    g_ring = draw_ellipse_mask(s, s, 272, 148, 72, 72)
    g_face = draw_ellipse_mask(s, s, 272, 148, 56, 56)
    gauge = shade_mask_3d(g_ring, br_alb, bevel_blur=8.0, metallic=0.90, spec_strength=0.96, shininess=76.0)
    # Cream vintage dial face with ticks & crimson needle
    dial_col = lerp(hex_rgb("#E8D6B2"), hex_rgb("#FBF4E2"), clamp01(1.0 - np.hypot(x - 272, y - 148) / 60.0))
    ang_g = np.arctan2(y - 148, x - 272)
    rad_g = np.hypot(x - 272, y - 148)
    ticks = (np.abs(np.sin(ang_g * 9.0)) < 0.14) & (rad_g > 38) & (rad_g < 50)
    dial_col = lerp(dial_col, hex_rgb("#2C1A10"), ticks.astype(np.float32) * 0.78)
    gauge = over(gauge, make_rgba(dial_col, g_face))
    needle = draw_capsule_mask(s, s, (272, 148), (308, 118), 4.5, 2.0)
    gauge = over(gauge, make_rgba(hex_rgb("#B8241C"), needle))
    pin = draw_ellipse_mask(s, s, 272, 148, 9, 9)
    gauge = over(gauge, shade_mask_3d(pin, BRASS_BASE, bevel_blur=2.5, metallic=0.90))
    c = over(c, add_drop_shadow(gauge, 3, 6, 8, 0.36))

    # Knurled dark-mahogany & brass steam knob on left
    knob_ring = draw_ellipse_mask(s, s, 118, 128, 52, 52)
    c = over(c, add_drop_shadow(shade_mask_3d(knob_ring, hex_rgb("#3A1D12"), bevel_blur=7.0, spec_strength=0.55), 3, 6, 8, 0.38))
    knob_cap = draw_ellipse_mask(s, s, 118, 128, 22, 22)
    c = over(c, shade_mask_3d(knob_cap, BRASS_BASE, bevel_blur=4.0, metallic=0.92, spec_strength=0.96))

    return add_drop_shadow(c, 4, 12, 14, 0.36)


def gen_ico_upg_pastry_case() -> np.ndarray:
    """Warm oak pedestal tray under a specular glass pastry dome cloche with a golden croissant inside."""
    s = 512
    c = _new_icon(s)
    wg = woodgrain_rgb(s, s, OAK_DARK, OAK_MID, OAK_WARM, seed=160)

    # Turned oak pedestal stand & platter
    pedestal = render_lathe_vessel(
        s, s, 256, 366, 444,
        [(0.0, 56), (0.35, 42), (0.72, 74), (0.92, 112), (1.0, 108)],
        tilt_ratio=0.24, albedo_map=wg,
        spec_strength=0.45, shininess=38.0, open_top=False,
    )
    platter = render_saucer(s, s, 256, 356, 186, 46, hex_rgb("#8C5730"), trim_col=BRASS_BASE, spec_strength=0.50)
    c = over(c, pedestal)
    c = over(c, platter)

    # Golden flaky butter croissant resting inside the cloche on the oak platter
    croiss = _render_croissant(s, 256, 314, scale=0.72, seed=161)
    c = over(c, croiss)

    # Lustrous 3D specular glass pastry dome cloche covering the croissant
    dome_profile = [
        (0.0, 18), (0.06, 56), (0.18, 104), (0.36, 142),
        (0.62, 162), (0.92, 166), (1.0, 168),
    ]
    cloche = render_glass_vessel(
        s, s, 256, 144, 344, dome_profile,
        tilt_ratio=0.22,
        glass_tint=hex_rgb("#E4F4FA"),
        wall_opacity=0.26,
        liquid_level=None,
        glass_base_thickness=0.02,
        open_top=False,
        rim_highlight=0.0,
    )
    # Crisp specular arc reflection hugging the curved upper-left dome shoulder
    x, y = make_grid(s, s)
    d_arc = np.hypot((x - 256) / 146.0, (y - 266) / 128.0)
    arc_glint = np.exp(-((d_arc - 0.86) / 0.06) ** 2) * smoothstep(245, 165, x) * smoothstep(290, 175, y)
    cloche = over(cloche, make_rgba(np.array([1.0, 1.0, 0.98], dtype=np.float32), arc_glint * 0.72))
    # Thick glass rim resting on oak platter
    d_rim = np.hypot((x - 256) / 168.0, (y - 344) / 36.0)
    rim_l = np.exp(-((d_rim - 0.98) / 0.04) ** 2) * smoothstep(340, 354, y)
    cloche = over(cloche, make_rgba(hex_rgb("#F2FAFF"), rim_l * 0.80))
    c = over(c, cloche)

    # Glass spherical finial knob at top of dome
    knob_m = draw_ellipse_mask(s, s, 256, 126, 26, 24)
    knob = shade_mask_3d(knob_m, hex_rgb("#DCEEF6"), bevel_blur=6.0, spec_strength=0.98, shininess=84.0, fresnel_strength=0.45)
    knob[..., 3] *= 0.82
    c = over(c, knob)
    return add_contact_ellipse_shadow(c, 256, 452, 134, 28, opacity=0.46, blur=14.0)


def gen_ico_upg_vinyl() -> np.ndarray:
    """Glossy grooved black vinyl LP record with amber center label & brass tonearm."""
    s = 512
    c = _new_icon(s)
    x, y = make_grid(s, s)
    cx, cy = 236.0, 268.0
    dx = x - cx
    dy = y - cy
    r = np.hypot(dx, dy)
    ang = np.arctan2(dy, dx)

    disc_a = smoothstep(190.0, 186.0, r)
    hole_a = smoothstep(14.0, 17.0, r)
    vinyl_a = disc_a * hole_a

    # Concentric micro-grooves + iconic bowtie anisotropic specular light fan!
    grooves = 0.5 + 0.5 * np.sin(r * 2.1)
    # Anisotropic fan sheen along two opposite diagonal lobes
    fan = (np.cos(2.0 * (ang + 0.65)) * 0.5 + 0.5) ** 4.5
    fan_ring = smoothstep(66.0, 78.0, r) * smoothstep(186.0, 174.0, r)
    # Track gaps (3 subtle darker shiny bands between tracks)
    track_gap = (
        np.exp(-((r - 112.0) / 2.2) ** 2) + np.exp(-((r - 148.0) / 2.2) ** 2)
    )

    base_black = lerp(hex_rgb("#0D0D10"), hex_rgb("#1F2026"), grooves * 0.55)
    sheen_col = lerp(hex_rgb("#5A5E6A"), hex_rgb("#F2DCB4"), fan * 0.55)
    col = base_black + sheen_col * (fan * fan_ring * 0.58 + track_gap * 0.14)[..., None]
    # Crisp outer bevel highlight
    outer_rim = np.exp(-((r - 186.0) / 2.4) ** 2) * (0.45 + 0.55 * clamp01(-dx / 186.0 - dy / 186.0))
    col = clamp01(col + outer_rim[..., None] * 0.55)

    # Warm vintage amber-gold center record label
    label_a = smoothstep(70.0, 67.0, r) * hole_a
    ln = fbm_noise(s, s, seed=165, octaves=(14, 34))
    label_col = lerp(hex_rgb("#B85E18"), hex_rgb("#E8A438"), clamp01(0.45 + 0.35 * (1.0 - r / 72.0) + 0.20 * ln))
    # Decorative cream ring & spindle ring on label
    l_ring = np.exp(-((r - 54.0) / 2.0) ** 2)
    label_col = lerp(label_col, hex_rgb("#FFF0CA"), l_ring * 0.78)
    col = lerp(col, label_col, label_a[..., None])

    record = make_rgba(col, vinyl_a)
    c = over(c, add_drop_shadow(record, 5, 10, 14, 0.45))

    # Brushed-brass turntable tonearm pivoting from upper-right onto vinyl grooves
    pivot_m = draw_ellipse_mask(s, s, 412, 134, 40, 40)
    c = over(c, add_drop_shadow(shade_mask_3d(pivot_m, BRASS_BASE, bevel_blur=7.0, metallic=0.90, spec_strength=0.96, shininess=78.0), 3, 6, 8, 0.42))
    arm_m = draw_spline_ribbon_mask(s, s, [(412, 134, 9), (416, 232, 8.5), (402, 314, 8), (364, 356, 8)])
    c = over(c, add_drop_shadow(shade_mask_3d(arm_m, BRASS_BASE * 1.06, bevel_blur=4.0, metallic=0.92, spec_strength=0.96, shininess=82.0), 3, 7, 8, 0.38))
    # Headshell cartridge resting on groove
    head_m = draw_capsule_mask(s, s, (370, 350), (336, 382), 16, 13)
    c = over(c, add_drop_shadow(shade_mask_3d(head_m, hex_rgb("#2C221E"), bevel_blur=4.0, spec_strength=0.58), 2, 5, 6, 0.40))
    return c


def gen_ico_upg_lights() -> np.ndarray:
    """Draped warm glowing vintage amber Edison fairy bulbs on dark cord."""
    s = 512
    c = _new_icon(s)
    x, y = make_grid(s, s)

    # Draped catenary braided dark cord across upper third
    cord_pts = [
        (36, 134, 6.5), (128, 186, 6.5), (256, 214, 6.5), (384, 186, 6.5), (476, 134, 6.5),
    ]
    cord_m = draw_spline_ribbon_mask(s, s, cord_pts)
    cord = shade_mask_3d(cord_m, hex_rgb("#2A1E18"), bevel_blur=3.0, spec_strength=0.35)
    c = over(c, add_drop_shadow(cord, 2, 6, 8, 0.35))

    # 4 glowing vintage amber Edison bulbs hanging along the cord
    bulbs = [
        (114, 182, 268, 46, -10),
        (206, 206, 312, 54, -4),
        (306, 206, 312, 54, 4),
        (398, 182, 268, 46, 10),
    ]
    for bx, cord_y, bulb_y, br, bang in bulbs:
        # Soft warm amber halo glow behind each bulb
        halo = np.exp(-(((x - bx) / (br * 2.1)) ** 2 + ((y - bulb_y) / (br * 2.2)) ** 2))
        c = over(c, make_rgba(hex_rgb("#FFAE34"), halo * 0.48))

        # Short drop wire + brass screw socket
        wire_m = draw_capsule_mask(s, s, (bx, cord_y), (bx, bulb_y - br * 1.05), 4.5, 4.5)
        c = over(c, shade_mask_3d(wire_m, hex_rgb("#2A1E18"), bevel_blur=2.0))
        sock = render_lathe_vessel(
            s, s, bx, bulb_y - br * 1.15, bulb_y - br * 0.62,
            [(0.0, br * 0.36), (0.3, br * 0.42), (0.7, br * 0.42), (1.0, br * 0.38)],
            tilt_ratio=0.22, albedo=BRASS_BASE, spec_strength=0.95, metallic=0.90, open_top=False,
        )
        c = over(c, sock)

        # Teardrop amber glass Edison bulb
        b_profile = [
            (0.0, br * 0.36), (0.20, br * 0.52), (0.52, br * 0.94),
            (0.76, br * 0.98), (0.94, br * 0.68), (1.0, br * 0.28),
        ]
        bulb = render_glass_vessel(
            s, s, bx, bulb_y - br * 0.68, bulb_y + br * 1.12, b_profile,
            tilt_ratio=0.18,
            glass_tint=hex_rgb("#FFD888"), wall_opacity=0.38,
            liquid_level=None, glass_base_thickness=0.02, open_top=False, rim_highlight=0.0,
        )
        # Warm glowing inner core + bright hairpin tungsten filament!
        inner_glow = np.exp(-(((x - bx) / (br * 0.72)) ** 2 + ((y - (bulb_y + br * 0.16)) / (br * 0.85)) ** 2))
        c = over(c, make_rgba(hex_rgb("#FFCC54"), inner_glow * 0.82))
        # Hairpin filament lines
        fil_m = np.maximum(
            draw_spline_ribbon_mask(s, s, [(bx - br * 0.16, bulb_y - br * 0.42, 2.6), (bx - br * 0.24, bulb_y + br * 0.42, 2.6), (bx, bulb_y + br * 0.56, 2.6)]),
            draw_spline_ribbon_mask(s, s, [(bx + br * 0.16, bulb_y - br * 0.42, 2.6), (bx + br * 0.24, bulb_y + br * 0.42, 2.6), (bx, bulb_y + br * 0.56, 2.6)]),
        )
        fil_glow = blur_array(fil_m, 4.5)
        c = over(c, make_rgba(hex_rgb("#FFE27A"), fil_glow * 0.95))
        c = over(c, make_rgba(np.array([1.0, 0.99, 0.92], dtype=np.float32), fil_m))
        c = over(c, bulb)

    return c


def gen_ico_upg_plants() -> np.ndarray:
    """Terracotta clay pot with lush 3D-shaded trailing ivy leaves."""
    s = 512
    c = _new_icon(s)
    n = fbm_noise(s, s, seed=170, octaves=(16, 40, 88))
    clay_alb = lerp(hex_rgb("#9B4728"), hex_rgb("#D47248"), n)

    # Back lush ivy foliage mound behind rim
    back_leaves = [
        (192, 214, 138, 86, -135, "#154E24", "#348A3B", 1),
        (256, 178, 146, 90, -90, "#195A28", "#429A44", 2),
        (320, 212, 138, 86, -45, "#154E24", "#38903D", 3),
        (158, 248, 120, 74, -158, "#1A5C2A", "#46A048", 4),
        (354, 246, 120, 74, -22, "#1A5C2A", "#46A048", 5),
    ]
    for lx, ly, ll, lw, lang, cb, ct, lseed in back_leaves:
        c = over(c, render_leaf(s, s, lx, ly, ll, lw, lang, hex_rgb(cb), hex_rgb(ct), serrated=False, seed=lseed))

    # 3D terracotta clay pot with thick rim collar & dark soil
    pot = render_lathe_vessel(
        s, s, 256, 246, 434,
        [(0.0, 126), (0.04, 134), (0.22, 132), (0.26, 114), (0.94, 88), (1.0, 82)],
        tilt_ratio=0.22, albedo_map=clay_alb,
        spec_strength=0.18, shininess=18.0, fresnel_strength=0.14,
        interior_col=hex_rgb("#2C1A10"), rim_thickness=14.0, open_top=True,
        texture_bump=n * 0.6,
    )
    c = over(c, pot)

    # Graceful trailing ivy vines cascading over the front rim of the terracotta pot
    vine1 = draw_spline_ribbon_mask(s, s, [(216, 246, 4.5), (186, 306, 4.0), (174, 376, 3.5), (192, 424, 3.0)])
    vine2 = draw_spline_ribbon_mask(s, s, [(302, 248, 4.5), (336, 304, 4.0), (354, 368, 3.5), (336, 412, 3.0)])
    c = over(c, shade_mask_3d(np.maximum(vine1, vine2), hex_rgb("#1D5626"), bevel_blur=2.0))

    front_leaves = [
        (248, 242, 118, 76, -86, "#1E6A2E", "#56BA50", 6),
        (194, 276, 108, 68, -148, "#1A5F2A", "#4CAE48", 7),
        (314, 278, 108, 68, -32, "#1A5F2A", "#4CAE48", 8),
        (174, 344, 96, 62, 152, "#1C662C", "#54B64E", 9),
        (348, 342, 92, 60, 28, "#1C662C", "#54B64E", 10),
        (196, 404, 82, 54, 128, "#227432", "#62C458", 11),
        (332, 398, 78, 52, 52, "#227432", "#62C458", 12),
    ]
    for lx, ly, ll, lw, lang, cb, ct, lseed in front_leaves:
        lf = render_leaf(s, s, lx, ly, ll, lw, lang, hex_rgb(cb), hex_rgb(ct), serrated=False, seed=lseed)
        c = over(c, add_drop_shadow(lf, 2, 5, 6, 0.34))

    return add_contact_ellipse_shadow(c, 256, 444, 112, 28, opacity=0.45, blur=14.0)


def gen_ico_upg_neon() -> np.ndarray:
    """Glowing warm amber-rose vintage glass cafe neon sign tube."""
    s = 512
    c = _new_icon(s)
    x, y = make_grid(s, s)

    # Dark vintage iron rounded-frame backing board behind the glass neon tubes
    qx = np.abs(x - 256) - 178.0
    qy = np.abs(y - 256) - 134.0
    board_sdf = np.hypot(np.maximum(qx, 0.0), np.maximum(qy, 0.0)) + np.minimum(np.maximum(qx, qy), 0.0) - 36.0
    board_m = smoothstep(2.0, -2.0, board_sdf)
    bn = fbm_noise(s, s, seed=174, octaves=(12, 32))
    board = shade_mask_3d(board_m, lerp(hex_rgb("#1A1318"), hex_rgb("#2C1E26"), bn), bevel_blur=10.0, spec_strength=0.25)
    c = over(c, add_drop_shadow(board, 4, 10, 14, 0.50))

    # Neon tube geometry: outer warm rose-pink rounded border + warm amber glowing cafe cup + steam!
    border_ring = np.exp(-((board_sdf + 22.0) / 5.5) ** 2)
    # Neon coffee cup tube
    cup_tube = np.maximum.reduce([
        draw_spline_ribbon_mask(s, s, [(172, 242, 6.5), (186, 332, 6.5), (248, 344, 6.5), (310, 332, 6.5), (324, 242, 6.5), (172, 242, 6.5)]),
        draw_spline_ribbon_mask(s, s, [(322, 256, 6.0), (358, 266, 6.0), (356, 306, 6.0), (316, 314, 6.0)]),
        draw_spline_ribbon_mask(s, s, [(148, 362, 6.0), (248, 370, 6.0), (348, 362, 6.0)]),
    ])
    # Sinuous neon steam tubes above cup
    steam_tube = np.maximum.reduce([
        draw_spline_ribbon_mask(s, s, [(212, 222, 5.5), (198, 194, 5.5), (222, 168, 5.5), (208, 146, 5.5)]),
        draw_spline_ribbon_mask(s, s, [(254, 222, 5.5), (242, 192, 5.5), (266, 164, 5.5), (252, 140, 5.5)]),
        draw_spline_ribbon_mask(s, s, [(296, 222, 5.5), (284, 194, 5.5), (306, 168, 5.5), (294, 146, 5.5)]),
    ])

    def add_neon_tube(canvas_in, tube_mask, glow_col, core_col):
        wide_bloom = blur_array(tube_mask, 24.0)
        mid_bloom = blur_array(tube_mask, 9.0)
        tight_core = smoothstep(0.35, 0.85, tube_mask)
        out = over(canvas_in, make_rgba(glow_col, clamp01(wide_bloom * 1.15) * 0.65))
        out = over(out, make_rgba(glow_col * 1.15, clamp01(mid_bloom * 1.35) * 0.82))
        out = over(out, make_rgba(core_col, tight_core))
        return out

    c = add_neon_tube(c, border_ring, hex_rgb("#FF4D7A"), hex_rgb("#FFE6EE"))
    c = add_neon_tube(c, cup_tube, hex_rgb("#FF9C2E"), hex_rgb("#FFF8DC"))
    c = add_neon_tube(c, steam_tube, hex_rgb("#FF6688"), hex_rgb("#FFF0F5"))
    return c


def gen_ico_upg_curtains() -> np.ndarray:
    """Rich draped burgundy velvet theatre/cafe curtains with gold tassel tieback."""
    s = 512
    c = _new_icon(s)
    x, y = make_grid(s, s)

    # Brushed-brass curtain rod & finial spheres across top
    rod_m = draw_capsule_mask(s, s, (56, 84), (456, 84), 10, 10)
    c = over(c, shade_mask_3d(rod_m, BRASS_BASE, bevel_blur=4.0, metallic=0.90, spec_strength=0.96, shininess=78.0))
    for fx in (52, 460):
        fm = draw_ellipse_mask(s, s, fx, 84, 20, 20)
        c = over(c, shade_mask_3d(fm, BRASS_BASE * 1.05, bevel_blur=5.0, metallic=0.92, spec_strength=0.98))

    # Symmetrical swept burgundy velvet curtain panels gathered at waist (y ~ 312)
    def render_curtain_side(side: int) -> np.ndarray:
        # side = -1 (left panel) or +1 (right panel)
        sx = (x - 256.0) * side  # positive toward outer edge
        # Outer edge stays near 186; inner edge curves gracefully outward around tieback at y=308
        t_y = clamp01((y - 84.0) / 352.0)
        inner_edge = 12.0 + 114.0 * (np.maximum(0.0, np.sin(t_y * math.pi * 0.85)) ** 1.35)
        # Flare out again below the tieback
        inner_edge = inner_edge - 42.0 * smoothstep(0.62, 1.0, t_y)
        outer_edge = 186.0 + 12.0 * np.sin(t_y * math.pi)
        m = (
            smoothstep(inner_edge - 2.0, inner_edge + 2.0, sx)
            * smoothstep(outer_edge + 2.0, outer_edge - 2.0, sx)
            * smoothstep(82.0, 88.0, y)
            * smoothstep(442.0, 434.0, y)
        )
        # Deep 3D velvet vertical drapery folds converging smoothly toward the tieback pinch!
        u_pan = clamp01((sx - inner_edge) / np.maximum(outer_edge - inner_edge, 12.0))
        folds = 0.5 + 0.5 * np.sin(u_pan * math.pi * 7.0 + 0.5 * np.sin(t_y * math.pi))
        velvet_n = fbm_noise(s, s, seed=180 + side, octaves=(20, 50))
        # Velvet grazing sheen: rich crimson-burgundy crests, deep wine-black troughs
        c_trough = hex_rgb("#2B070E")
        c_mid = hex_rgb("#7A1426")
        c_velvet_sheen = hex_rgb("#C9364E")
        alb = lerp(c_trough, c_mid, smoothstep(0.08, 0.72, folds))
        alb = lerp(alb, c_velvet_sheen, smoothstep(0.72, 1.0, folds) * (0.55 + 0.35 * velvet_n))
        # Subtle gold embroidered hem border at inner edge
        hem = np.exp(-((sx - inner_edge - 10.0) / 4.5) ** 2) * m
        alb = lerp(alb, BRASS_BASE * 1.12, hem * 0.82)

        return shade_mask_3d(
            m, alb,
            bevel_blur=8.0, height_scale=2.2,
            bump=folds * 1.2 + velvet_n * 0.15, bump_strength=1.1,
            ambient=0.22, wrap=0.35, spec_strength=0.28, shininess=18.0,
            fresnel_strength=0.28, fresnel_col=hex_rgb("#E8607A"), rim_darken=0.22,
        )

    left_p = render_curtain_side(-1)
    right_p = render_curtain_side(1)
    c = over(c, add_drop_shadow(left_p, 4, 8, 10, 0.40))
    c = over(c, add_drop_shadow(right_p, 4, 8, 10, 0.40))

    # Braided gold cord & lush gold tassel tiebacks on both sides
    for side in (-1, 1):
        cx_t = 256 + side * 144
        cy_t = 304
        cord_tie = draw_spline_ribbon_mask(
            s, s,
            [(256 + side * 192, 294, 9), (256 + side * 150, 310, 10), (256 + side * 116, 304, 9)],
        )
        c = over(c, add_drop_shadow(shade_mask_3d(cord_tie, BRASS_BASE * 1.1, bevel_blur=3.5, metallic=0.82, spec_strength=0.85), 2, 4, 5, 0.38))
        # Gold tassel bell + silk fringe hanging down
        kn = draw_ellipse_mask(s, s, 256 + side * 124, 318, 15, 14)
        fringe = draw_poly_mask(s, s, [
            (256 + side * 114, 326), (256 + side * 134, 326),
            (256 + side * 144, 386), (256 + side * 106, 386),
        ], aa_blur=1.0)
        fringe_tex = 0.5 + 0.5 * np.sin(x * 1.8)
        fringe_alb = lerp(hex_rgb("#9B6B1E"), hex_rgb("#F4CF68"), fringe_tex)
        c = over(c, add_drop_shadow(shade_mask_3d(fringe, fringe_alb, bevel_blur=3.5, bump=fringe_tex * 0.5, spec_strength=0.65), 2, 5, 6, 0.35))
        c = over(c, shade_mask_3d(kn, BRASS_BASE * 1.15, bevel_blur=3.5, metallic=0.88, spec_strength=0.92))

    # Brass curtain rings across top rod
    for rx in (92, 134, 176, 218, 294, 336, 378, 420):
        rm = draw_ellipse_mask(s, s, rx, 86, 11, 16)
        c = over(c, shade_mask_3d(rm, BRASS_BASE * 1.08, bevel_blur=2.5, metallic=0.90, spec_strength=0.95))

    return c


# ===========================================================================
# PART 2: 10 REALISTIC ILLUSTRATED DRINK CUP PICTURES (768 -> 384)
# ===========================================================================


def _new_drink(s: int = 768) -> np.ndarray:
    return np.zeros((s, s, 4), dtype=np.float32)


def _oak_coaster(s: int, cx: float, cy: float, rx: float, ry: float, seed: int = 201) -> np.ndarray:
    wg = woodgrain_rgb(s, s, OAK_DARK, OAK_MID, OAK_WARM, seed=seed, scale_y=0.09)
    # Lathe wooden disc coaster with beveled brass edge ring
    coaster = render_lathe_vessel(
        s, s, cx, cy - ry * 0.25, cy + ry * 0.35,
        [(0.0, rx * 0.96), (0.18, rx), (0.85, rx), (1.0, rx * 0.95)],
        tilt_ratio=ry / max(rx, 1.0), albedo_map=wg,
        spec_strength=0.38, shininess=36.0, open_top=False,
    )
    return add_contact_ellipse_shadow(coaster, cx + 6, cy + ry * 0.48, rx * 0.96, ry * 0.62, opacity=0.48, blur=18.0)


def gen_drink_espresso() -> np.ndarray:
    """Ceramic demitasse cup on saucer with thick golden tiger-stripe espresso crema + tiny brass spoon."""
    s = 768
    c = _new_drink(s)
    x, y = make_grid(s, s)
    cer_alb = hex_rgb("#F2E8D8")

    # Warm porcelain saucer with delicate gold pinstripe
    saucer = render_saucer(s, s, 384, 574, 248, 72, cer_alb, trim_col=BRASS_BASE, spec_strength=0.68)
    c = over(c, saucer)

    # Tiny vintage brass demitasse spoon resting on right saucer edge
    spoon_handle = draw_spline_ribbon_mask(s, s, [(464, 594, 8), (546, 566, 9), (602, 548, 12)])
    spoon_bowl = draw_ellipse_mask(s, s, 444, 602, 34, 15, -18)
    spoon = shade_mask_3d(np.maximum(spoon_handle, spoon_bowl), BRASS_BASE * 1.04, bevel_blur=4.0, metallic=0.90, spec_strength=0.96, shininess=78.0)
    c = over(c, add_drop_shadow(spoon, 3, 7, 8, 0.38))

    # Demitasse cup handle on right
    handle = render_handle(
        s, s,
        [(502, 374, 22), (576, 386, 22), (586, 448, 20), (544, 502, 18), (484, 504, 17)],
        cer_alb, spec_strength=0.72, shininess=64.0,
    )
    c = over(c, handle)

    # Thick-walled flared porcelain demitasse cup
    cup = render_lathe_vessel(
        s, s, 366, 326, 566,
        [(0.0, 156), (0.14, 152), (0.58, 134), (0.88, 102), (1.0, 86)],
        tilt_ratio=0.32, albedo=cer_alb,
        spec_strength=0.76, shininess=68.0, ambient=0.28, fresnel_strength=0.26,
        interior_col=hex_rgb("#D8CBB8"), rim_thickness=16.0, open_top=True,
    )
    # Subtle warm espresso glaze rim band on upper cup exterior
    band = smoothstep(3.0, 0.0, np.abs(y - (378 + 44 * np.sqrt(np.maximum(0.0, 1.0 - np.clip((x - 366) / 150.0, -1.0, 1.0) ** 2)))) - 4.0) * cup[..., 3]
    cup = over(cup, make_rgba(BRASS_BASE, band * 0.72))
    c = over(c, cup)

    # Rich golden-hazelnut tiger-stripe espresso crema inside demitasse!
    rx_c, ry_c = 138.0, 42.0
    dx = (x - 366.0) / rx_c
    dy = (y - 332.0) / ry_c
    d = np.hypot(dx, dy)
    crema_a = smoothstep(1.02, 0.94, d)

    n = fbm_noise(s, s, seed=210, octaves=(14, 34, 72))
    # Authentic marbled tiger-stripe crema bands (dark roasted chestnut streaks in golden-caramel foam)
    swirl_angle = np.arctan2(dy, dx) + d * 2.8 + (n - 0.5) * 2.2
    tiger = 0.5 + 0.5 * np.sin(swirl_angle * 4.0 + n * 5.0)
    micro_bubbles = fbm_noise(s, s, seed=211, octaves=(48, 104))
    crema_col = lerp(hex_rgb("#3C1808"), hex_rgb("#B86824"), smoothstep(0.18, 0.78, tiger * 0.65 + n * 0.35))
    crema_col = lerp(crema_col, hex_rgb("#E8A44C"), smoothstep(0.62, 0.96, n * 0.6 + (1.0 - d) * 0.4) * 0.65)
    # Darker roasted crema edge ring where coffee meets porcelain wall
    crema_col = lerp(crema_col, hex_rgb("#260D05"), smoothstep(0.76, 1.0, d) * 0.55)
    crema_col *= (0.92 + 0.16 * micro_bubbles)[..., None]
    # Glossy surface sheen on top-left of crema
    spec = np.exp(-(((dx + 0.35) ** 2) / 0.18 + ((dy + 0.25) ** 2) / 0.24)) * 0.26
    crema_col = clamp01(crema_col + spec[..., None] * hex_rgb("#FFF4D8"))
    c = over(c, make_rgba(crema_col, crema_a))

    # Soft rising warm espresso steam
    c = over(c, render_steam_wisps(s, s, [(332, 306, 168, 0.4), (398, 298, 186, 2.2)], opacity=0.36))
    return c


def gen_drink_americano() -> np.ndarray:
    """Warm dark glazed ceramic mug of rich black Americano with glowing amber surface reflection."""
    s = 768
    c = _new_drink(s)
    x, y = make_grid(s, s)

    c = over(c, _oak_coaster(s, 376, 614, 212, 56, seed=214))

    # Rich speckled stoneware espresso-brown glaze
    gn = fbm_noise(s, s, seed=215, octaves=(16, 40, 96))
    specks = (fbm_noise(s, s, seed=216, octaves=(52, 110)) > 0.72).astype(np.float32)
    mug_alb = lerp(hex_rgb("#2B1A14"), hex_rgb("#4C2F22"), gn) + specks[..., None] * 0.06
    mug_alb = clamp01(mug_alb)

    # Sturdy stoneware handle
    handle = render_handle(
        s, s,
        [(496, 336, 24), (586, 354, 25), (598, 444, 24), (558, 524, 22), (492, 526, 20)],
        hex_rgb("#3C241B"), spec_strength=0.65, shininess=56.0,
    )
    c = over(c, handle)

    # Tall warm ceramic cafe mug
    mug = render_lathe_vessel(
        s, s, 364, 268, 598,
        [(0.0, 148), (0.08, 146), (0.72, 138), (0.94, 126), (1.0, 114)],
        tilt_ratio=0.28, albedo_map=mug_alb,
        spec_strength=0.72, shininess=62.0, ambient=0.24, fresnel_strength=0.28,
        fresnel_col=hex_rgb("#D8A67A"),
        interior_col=hex_rgb("#22120B"), rim_thickness=15.0, open_top=True,
    )
    c = over(c, mug)

    # Deep mirror-like black Americano liquid with glowing ruby-amber edge reflection & faint crema halo!
    rx_l, ry_l = 132.0, 36.0
    dx = (x - 364.0) / rx_l
    dy = (y - 278.0) / ry_l
    d = np.hypot(dx, dy)
    liq_a = smoothstep(1.02, 0.94, d)

    # Deep obsidian-mahogany core glowing warm ruby-amber toward light
    amber_glow = np.exp(-(((dx + 0.24) ** 2) / 0.42 + ((dy + 0.14) ** 2) / 0.48))
    liq_col = lerp(hex_rgb("#140703"), hex_rgb("#6E2408"), amber_glow * 0.85)
    # Delicate golden-tan thin crema ring hugging the inner ceramic wall
    crema_ring = np.exp(-((d - 0.88) / 0.09) ** 2) * (0.65 + 0.35 * fbm_noise(s, s, seed=217, octaves=(24, 60)))
    liq_col = lerp(liq_col, hex_rgb("#C97C36"), crema_ring * 0.72)
    # Crisp specular café-window reflection crescent on glossy black coffee surface
    refl = np.exp(-(((dx + 0.42) ** 2) / 0.12 + ((dy + 0.24) ** 2) / 0.16)) * 0.65
    liq_col = clamp01(liq_col + refl[..., None] * hex_rgb("#FFE8C2"))
    c = over(c, make_rgba(liq_col, liq_a))

    c = over(c, render_steam_wisps(s, s, [(318, 254, 188, 0.2), (376, 248, 206, 1.9), (424, 258, 174, 3.6)], opacity=0.38))
    return c


def gen_drink_cappuccino() -> np.ndarray:
    """Wide ivory ceramic cup with detailed heart/rosetta latte art & cinnamon dust."""
    s = 768
    c = _new_drink(s)
    x, y = make_grid(s, s)
    cer_alb = hex_rgb("#F7EFE2")

    saucer = render_saucer(s, s, 384, 590, 266, 74, cer_alb, trim_col=hex_rgb("#C89B54"), spec_strength=0.68)
    c = over(c, saucer)

    handle = render_handle(
        s, s,
        [(528, 376, 23), (612, 392, 24), (620, 464, 22), (576, 524, 20), (506, 526, 19)],
        cer_alb, spec_strength=0.72, shininess=64.0,
    )
    c = over(c, handle)

    # Classic wide rounded Italian cappuccino bowl cup
    cup = render_lathe_vessel(
        s, s, 368, 316, 582,
        [(0.0, 182), (0.14, 178), (0.48, 166), (0.78, 134), (0.94, 102), (1.0, 88)],
        tilt_ratio=0.36, albedo=cer_alb,
        spec_strength=0.76, shininess=68.0, ambient=0.30, fresnel_strength=0.26,
        interior_col=hex_rgb("#E2D4BE"), rim_thickness=15.0, open_top=True,
    )
    c = over(c, cup)

    # Velvety domed cappuccino foam surface with crisp rosetta-heart latte art!
    rx_f, ry_f = 166.0, 60.0
    dx = (x - 368.0) / rx_f
    dy = (y - 318.0) / ry_f
    d = np.hypot(dx, dy)
    foam_a = smoothstep(1.02, 0.94, d)

    # Base rich caramel-espresso crema background around edges
    n = fbm_noise(s, s, seed=220, octaves=(18, 44))
    crema_bg = lerp(hex_rgb("#8C481C"), hex_rgb("#B86E34"), clamp01(0.45 + 0.35 * (1.0 - d) + 0.25 * n))

    # Crisp multi-layered tulip/rosetta heart latte art in silky white microfoam!
    # Heart / tulip lobes built from warped polar/implicit curves
    hx = dx * 1.45
    hy = (dy - 0.05) * 1.55
    # Outer heart contour: (x^2 + (y - 0.55*|x|^0.7)^2)
    h1 = np.hypot(hx, hy + 0.38 * (np.abs(hx) ** 0.85) - 0.12)
    outer_heart = smoothstep(0.86, 0.72, h1)
    # Inner dark espresso ring inside outer heart
    mid_ring = smoothstep(0.68, 0.58, h1)
    # Inner white tulip heart
    h2 = np.hypot(hx * 1.35, (hy + 0.14) * 1.35 + 0.35 * (np.abs(hx * 1.35) ** 0.85) - 0.12)
    inner_heart = smoothstep(0.68, 0.54, h2)
    # Feathering rosetta leaves flanking the base
    rosetta_wave = smoothstep(0.15, 0.55, np.cos((hy + 0.1) * 14.0 - np.abs(hx) * 4.0)) * smoothstep(0.75, 0.30, h1) * smoothstep(0.08, 0.22, np.abs(hx))
    # Central barista pour pull-through line
    pull_line = np.exp(-((hx / 0.045) ** 2)) * smoothstep(0.75, -0.55, hy) * smoothstep(-0.78, -0.45, hy)

    white_foam_mask = clamp01(outer_heart * (1.0 - mid_ring * 0.72) + inner_heart + rosetta_wave * 0.45) * (1.0 - pull_line * 0.65)
    white_foam_mask = blur_array(white_foam_mask, 1.4)

    foam_col = lerp(crema_bg, hex_rgb("#FFF8EC"), white_foam_mask)
    # Soft 3D microfoam dome shading
    dome_shade = 0.82 + 0.24 * clamp01(1.0 - d * 0.65 - dx * 0.25 - dy * 0.25)
    foam_col = clamp01(foam_col * dome_shade[..., None])

    # Delicate cinnamon powder dusting across one crescent side
    rng = np.random.default_rng(222)
    dust = np.zeros((s, s), dtype=np.float32)
    for _ in range(130):
        px = 368 + rng.normal(34, 52)
        py = 316 + rng.normal(-6, 22)
        pr = float(rng.uniform(1.2, 2.8))
        ix0, ix1 = max(0, int(px - pr - 2)), min(s, int(px + pr + 3))
        iy0, iy1 = max(0, int(py - pr - 2)), min(s, int(py + pr + 3))
        if ix1 <= ix0 or iy1 <= iy0:
            continue
        dd = np.hypot(x[iy0:iy1, ix0:ix1] - px, y[iy0:iy1, ix0:ix1] - py)
        dust[iy0:iy1, ix0:ix1] = np.maximum(dust[iy0:iy1, ix0:ix1], smoothstep(pr + 0.8, pr * 0.2, dd) * 0.68)
    foam_col = lerp(foam_col, hex_rgb("#6E3012"), dust * foam_a)
    c = over(c, make_rgba(foam_col, foam_a))

    c = over(c, render_steam_wisps(s, s, [(324, 282, 178, 0.7), (392, 274, 196, 2.5)], opacity=0.36))
    return c


def gen_drink_latte() -> np.ndarray:
    """Tall clear glass mug showing 3 distinct realistic layers: creamy milk, dark espresso, microfoam."""
    s = 768
    c = _new_drink(s)
    x, y = make_grid(s, s)

    saucer = render_saucer(s, s, 384, 646, 208, 56, hex_rgb("#E8DEC8"), trim_col=BRASS_BASE, spec_strength=0.62)
    c = over(c, saucer)

    # Clear glass handle on right
    handle = render_handle(
        s, s,
        [(484, 278, 20), (558, 294, 21), (566, 396, 20), (528, 488, 19), (464, 496, 18)],
        hex_rgb("#E2F2F8"), glass=True,
    )
    c = over(c, handle)

    # Three-layer Latte Macchiato liquid shader:
    # Bottom (t_liq 0.56..1.0): creamy warm milk
    # Middle (t_liq 0.24..0.56): bold espresso band with delicate marbled transition!
    # Top (t_liq 0.0..0.24): billowy silky ivory microfoam cap!
    marble_n = fbm_noise(s, s, seed=230, octaves=(10, 24, 56))

    def latte_layers(xg, yg, t_liq, nx):
        wobble = (marble_n - 0.5) * 0.085
        tw = t_liq + wobble
        c_foam = hex_rgb("#FFF8EB")
        c_esp_top = hex_rgb("#4A1E0A")
        c_esp_mid = hex_rgb("#7C3B16")
        c_milk_blend = hex_rgb("#D8B084")
        c_milk_bot = hex_rgb("#F7ECD6")

        col = lerp(c_foam, c_esp_top, smoothstep(0.18, 0.27, tw))
        col = lerp(col, c_esp_mid, smoothstep(0.32, 0.48, tw))
        col = lerp(col, c_milk_blend, smoothstep(0.48, 0.62, tw))
        col = lerp(col, c_milk_bot, smoothstep(0.62, 0.78, tw))
        op = np.full_like(t_liq, 0.96)
        return col, op

    glass_profile = [
        (0.0, 126), (0.14, 122), (0.66, 104), (0.88, 86), (0.94, 96), (1.0, 108),
    ]
    glass = render_glass_vessel(
        s, s, 368, 194, 636, glass_profile,
        tilt_ratio=0.25,
        glass_tint=hex_rgb("#E4F3F9"), wall_opacity=0.28,
        liquid_level=0.06,
        liquid_layer_fn=latte_layers,
        liquid_meniscus_col=hex_rgb("#FFF9EE"),
        glass_base_thickness=0.11,
    )
    c = over(c, glass)

    # Signature espresso macchiato dot & slight pillowy microfoam rise at very top
    dot = draw_ellipse_mask(s, s, 368, 214, 24, 9)
    c = over(c, make_rgba(hex_rgb("#683214"), blur_array(dot, 3.0) * 0.85))
    c = over(c, render_steam_wisps(s, s, [(334, 184, 134, 0.6), (402, 178, 148, 2.4)], opacity=0.35))
    return c


def gen_drink_raf() -> np.ndarray:
    """Golden-ivory creamy glass mug topped with whipped cream dome, spice dust & cinnamon stick."""
    s = 768
    c = _new_drink(s)

    saucer = render_saucer(s, s, 384, 634, 224, 62, hex_rgb("#EADCC4"), trim_col=BRASS_BASE, spec_strength=0.64)
    c = over(c, saucer)

    handle = render_handle(
        s, s,
        [(496, 344, 20), (572, 358, 21), (576, 444, 20), (536, 514, 19), (476, 518, 18)],
        hex_rgb("#E8F2F6"), glass=True,
    )
    c = over(c, handle)

    # Flared clear glass cafe mug filled with luminous velvety vanilla-golden Raf coffee
    raf_profile = [
        (0.0, 146), (0.14, 138), (0.64, 114), (0.90, 96), (1.0, 108),
    ]
    glass = render_glass_vessel(
        s, s, 368, 276, 622, raf_profile,
        tilt_ratio=0.25,
        glass_tint=hex_rgb("#EDF5F8"), wall_opacity=0.26,
        liquid_level=0.06,
        liquid_col_top=hex_rgb("#F2D29B"),
        liquid_col_bot=hex_rgb("#B57B3E"),
        liquid_meniscus_col=hex_rgb("#FAE6BE"),
        liquid_opacity=0.96,
        glass_base_thickness=0.10,
    )
    c = over(c, glass)

    # Rolled Ceylon cinnamon stick tucked diagonally into the rim
    cinn = render_cinnamon_stick(s, s, (498, 152), (424, 304), 19, seed=236)
    c = over(c, add_drop_shadow(cinn, 3, 6, 8, 0.35))

    # Tall piped whipped-cream dome generously dusted with warm vanilla-cinnamon spice!
    cream = render_whipped_cream_dome(
        s, s, 366, 278, 136, 116,
        col_base=hex_rgb("#FFF8E8"), col_shadow=hex_rgb("#E6CFA6"),
        tiers=3, dust_col=hex_rgb("#8C441A"), seed=237,
    )
    c = over(c, cream)
    c = over(c, render_steam_wisps(s, s, [(316, 174, 128, 0.3), (384, 146, 132, 2.0)], opacity=0.34))
    return c


def gen_drink_iced_coffee() -> np.ndarray:
    """Tall chilled glass with marbled iced milk+espresso swirls, floating ice cubes & condensation droplets."""
    s = 768
    c = _new_drink(s)
    x, y = make_grid(s, s)

    c = over(c, _oak_coaster(s, 384, 654, 188, 50, seed=240))

    # Vintage brushed-brass straw peeking out of upper-right
    straw_m = draw_capsule_mask(s, s, (408, 240), (496, 88), 11, 11)
    c = over(c, shade_mask_3d(straw_m, BRASS_BASE * 1.04, bevel_blur=4.0, metallic=0.88, spec_strength=0.95, shininess=76.0))

    # Gorgeous organic marbled milk + espresso swirl pattern inside tall glass!
    n1 = fbm_noise(s, s, seed=241, octaves=(6, 14, 32, 68))
    n2 = fbm_noise(s, s, seed=242, octaves=(8, 18, 42))

    def marbled_iced_coffee(xg, yg, t_liq, nx):
        # Ribboning espresso swirls descending into cold milk!
        swirl = np.sin(t_liq * 11.0 + nx * 4.2 + n1 * 7.5) * 0.5 + 0.5
        espresso_bias = clamp01((1.0 - t_liq) * 0.65 + swirl * 0.55 + (n2 - 0.5) * 0.40)
        c_milk = hex_rgb("#F7ECD6")
        c_caramel = hex_rgb("#B5743C")
        c_esp = hex_rgb("#2C1207")
        col = lerp(c_milk, c_caramel, smoothstep(0.28, 0.62, espresso_bias))
        col = lerp(col, c_esp, smoothstep(0.60, 0.88, espresso_bias))
        return col, np.full_like(t_liq, 0.94)

    def floating_ice_inside(xg, yg):
        layer = np.zeros((s, s, 4), dtype=np.float32)
        cubes = [
            (334, 266, 98, -18),
            (430, 276, 94, 16),
            (384, 232, 92, 5),
            (346, 356, 86, 22),
            (422, 366, 82, -14),
        ]
        for ix, iy, isz, iang in cubes:
            cb = render_ice_cube(s, s, ix, iy, isz, iang, tint=hex_rgb("#D8C2A2"), opacity=0.72)
            layer = over(layer, cb)
        return layer

    glass_profile = [
        (0.0, 134), (0.20, 128), (0.80, 108), (0.95, 102), (1.0, 96),
    ]
    glass = render_glass_vessel(
        s, s, 384, 174, 646, glass_profile,
        tilt_ratio=0.24,
        glass_tint=hex_rgb("#DDF0F8"), wall_opacity=0.28,
        liquid_level=0.14,
        liquid_layer_fn=marbled_iced_coffee,
        liquid_meniscus_col=hex_rgb("#9E5C2A"),
        interior_fn=floating_ice_inside,
        glass_base_thickness=0.10,
        frosted=0.16,
    )
    c = over(c, glass)

    # Extra crisp glistening crystal ice cubes bobbing right at & slightly above the meniscus!
    top_cube1 = render_ice_cube(s, s, 344, 232, 84, -14, tint=hex_rgb("#BEE4FA"), opacity=0.84)
    top_cube2 = render_ice_cube(s, s, 424, 240, 80, 18, tint=hex_rgb("#B2DCFA"), opacity=0.82)
    c = over(c, top_cube1)
    c = over(c, top_cube2)

    # Sparkling chilled condensation water droplets beading all over the exterior glass!
    drops = render_condensation_droplets(s, s, (268, 224, 502, 594), count=56, seed=244, clip_mask=glass[..., 3])
    c = over(c, drops)
    return c


def gen_drink_cocoa() -> np.ndarray:
    """Cozy burgundy-brown ceramic mug of dark glossy hot chocolate topped with cream & grated chocolate."""
    s = 768
    c = _new_drink(s)
    x, y = make_grid(s, s)

    saucer = render_saucer(s, s, 384, 608, 242, 66, hex_rgb("#E8DAC2"), trim_col=hex_rgb("#782822"), spec_strength=0.64)
    c = over(c, saucer)

    # Cozy deep burgundy-mahogany glazed stoneware
    gn = fbm_noise(s, s, seed=250, octaves=(12, 32))
    mug_alb = lerp(hex_rgb("#481618"), hex_rgb("#7A2628"), gn)

    handle = render_handle(
        s, s,
        [(508, 362, 24), (594, 380, 25), (602, 464, 24), (558, 536, 22), (496, 538, 20)],
        hex_rgb("#5C1D20"), spec_strength=0.72, shininess=62.0,
    )
    c = over(c, handle)

    # Rounded belly cozy cocoa mug
    mug = render_lathe_vessel(
        s, s, 368, 304, 596,
        [(0.0, 152), (0.14, 158), (0.52, 166), (0.86, 146), (1.0, 120)],
        tilt_ratio=0.30, albedo_map=mug_alb,
        spec_strength=0.78, shininess=68.0, ambient=0.24, fresnel_strength=0.28,
        fresnel_col=hex_rgb("#E89A8A"),
        interior_col=hex_rgb("#260C08"), rim_thickness=16.0, open_top=True,
    )
    c = over(c, mug)

    # Glossy rich dark melted hot chocolate pool inside rim
    dx = (x - 368.0) / 138.0
    dy = (y - 310.0) / 42.0
    choc_a = smoothstep(1.02, 0.94, np.hypot(dx, dy))
    choc_col = lerp(hex_rgb("#220B05"), hex_rgb("#54200E"), clamp01(0.55 - dx * 0.35 - dy * 0.3))
    c = over(c, make_rgba(choc_col, choc_a))

    # Cloud of velvety whipped cream topped with dark chocolate drizzle & grated curls!
    cream = render_whipped_cream_dome(
        s, s, 368, 304, 128, 108,
        col_base=hex_rgb("#FFF9EE"), col_shadow=hex_rgb("#E4D0B4"),
        tiers=3, dust_col=hex_rgb("#3C180B"), seed=252,
    )
    c = over(c, cream)

    # Glossy dark chocolate sauce drizzle ribbons over the whipped cream
    driz = np.maximum(
        draw_spline_ribbon_mask(s, s, [(296, 266, 6), (344, 248, 7), (416, 264, 6), (446, 294, 5)]),
        draw_spline_ribbon_mask(s, s, [(316, 224, 5.5), (368, 212, 6), (424, 232, 5)]),
    )
    driz *= cream[..., 3]
    c = over(c, shade_mask_3d(driz, hex_rgb("#2E1007"), bevel_blur=2.5, spec_strength=0.92, shininess=78.0))

    # Grated dark chocolate curls perched on the cream
    rng = np.random.default_rng(254)
    for _ in range(18):
        cx_s = float(rng.uniform(284, 452))
        cy_s = float(rng.uniform(208, 296))
        sm = draw_ellipse_mask(s, s, cx_s, cy_s, rng.uniform(8, 15), rng.uniform(3.5, 6.0), rng.uniform(-75, 75))
        sm *= cream[..., 3]
        c = over(c, shade_mask_3d(sm, hex_rgb("#3A160B"), bevel_blur=2.0, spec_strength=0.58))

    c = over(c, render_steam_wisps(s, s, [(314, 198, 146, 0.4), (414, 188, 156, 2.2)], opacity=0.38))
    return c


def gen_drink_black_tea() -> np.ndarray:
    """Clear glass in vintage ornate brass podstakannik filled with glowing ruby-amber tea & floating lemon wheel."""
    s = 768
    c = _new_drink(s)
    x, y = make_grid(s, s)

    # Vintage scrolled ornate brass podstakannik handle on right
    handle_pts = [
        (492, 344, 16), (576, 336, 17), (602, 392, 16),
        (574, 464, 15), (534, 526, 14), (484, 548, 14),
    ]
    scroll_loop = draw_spline_ribbon_mask(s, s, [(564, 338, 11), (596, 304, 10), (558, 286, 9), (536, 316, 8)])
    hm = np.maximum(draw_spline_ribbon_mask(s, s, handle_pts), scroll_loop)
    bn = brushed_noise(s, s, seed=260, streak=16)
    br_alb = clamp01(BRASS_BASE[None, None, :] * (1.0 + 0.09 * bn[..., None]))
    c = over(c, shade_mask_3d(hm, br_alb, bevel_blur=5.0, metallic=0.90, spec_strength=0.96, shininess=78.0))

    # Tall clear railway tea glass (stakan) filled with luminous ruby-amber black tea!
    def lemon_inside(xg, yg):
        lemon = render_orange_wheel(s, s, 396, 268, 76, tilt_y=0.44, angle_deg=-16)
        # Shift orange to luminous sunlit lemon yellow
        lemon_y = lemon.copy()
        lemon_y[..., 1] = clamp01(lemon_y[..., 1] * 1.32)
        lemon_y[..., 2] = clamp01(lemon_y[..., 2] * 0.65)
        return lemon_y

    stakan_profile = [
        (0.0, 124), (0.14, 122), (0.85, 106), (1.0, 102),
    ]
    stakan = render_glass_vessel(
        s, s, 368, 206, 588, stakan_profile,
        tilt_ratio=0.26,
        glass_tint=hex_rgb("#F2F6F8"), wall_opacity=0.24,
        liquid_level=0.14,
        liquid_col_top=hex_rgb("#D84A10"),
        liquid_col_bot=hex_rgb("#4A0C04"),
        liquid_meniscus_col=hex_rgb("#F2781E"),
        liquid_opacity=0.88,
        interior_fn=lemon_inside,
        glass_base_thickness=0.06,
    )
    c = over(c, stakan)

    # Floating lemon slice gleaming right at the ruby tea meniscus
    top_lemon = render_orange_wheel(s, s, 392, 266, 78, tilt_y=0.38, angle_deg=-12)
    top_lemon[..., 1] = clamp01(top_lemon[..., 1] * 1.34)
    top_lemon[..., 2] = clamp01(top_lemon[..., 2] * 0.65)
    c = over(c, top_lemon)

    # Ornate filigree brushed-brass Podstakannik lower sleeve & flared pedestal foot!
    # Cutout arched Gothic/railway windows reveal the glowing ruby tea inside!
    pod = render_lathe_vessel(
        s, s, 368, 336, 628,
        [
            (0.0, 130), (0.06, 136), (0.12, 124), (0.68, 114),
            (0.76, 102), (0.86, 126), (0.94, 146), (1.0, 142),
        ],
        tilt_ratio=0.25, albedo_map=br_alb,
        spec_strength=0.96, shininess=78.0, metallic=0.90, fresnel_strength=0.34,
        rim_thickness=10.0, open_top=False,
    )
    # Carve decorative filigree vertical oval arches in the mid-body so glowing ruby tea shines through!
    u_pod = (x - 368.0) / 122.0
    arch_y = (y - 446.0) / 62.0
    cutout = np.zeros((s, s), dtype=np.float32)
    for ax_u in (-0.64, -0.22, 0.22, 0.64):
        d_arch = np.hypot((u_pod - ax_u) / 0.13, arch_y / 0.82)
        cutout = np.maximum(cutout, smoothstep(1.06, 0.86, d_arch))
    # Leave embossed brass border around cutout arches
    pod_masked = pod.copy()
    pod_masked[..., 3] *= (1.0 - cutout * 0.92)
    # Embossed horizontal brass beading bands above & below filigree
    bead_top = np.exp(-((y - 366.0 - 24 * np.sqrt(np.maximum(0.0, 1.0 - np.clip(u_pod, -1.0, 1.0) ** 2))) / 4.0) ** 2) * pod[..., 3]
    bead_bot = np.exp(-((y - 530.0 - 22 * np.sqrt(np.maximum(0.0, 1.0 - np.clip(u_pod, -1.0, 1.0) ** 2))) / 4.0) ** 2) * pod[..., 3]
    pod_masked = over(pod_masked, make_rgba(hex_rgb("#FFF0B8"), clamp01(bead_top + bead_bot) * 0.55))
    c = over(c, pod_masked)

    c = over(c, render_steam_wisps(s, s, [(334, 194, 134, 0.5), (398, 186, 146, 2.3)], opacity=0.38))
    return add_contact_ellipse_shadow(c, 368, 654, 166, 42, opacity=0.48, blur=16.0)


def gen_drink_green_tea() -> np.ndarray:
    """Clear glass teacup filled with luminous jade-green tea & fresh emerald mint sprig."""
    s = 768
    c = _new_drink(s)
    x, y = make_grid(s, s)

    # Clear delicate glass saucer with subtle warm rim reflection
    saucer = render_saucer(s, s, 384, 594, 242, 66, hex_rgb("#DDEEE4"), spec_strength=0.88)
    saucer[..., 3] *= 0.78
    c = over(c, saucer)

    handle = render_handle(
        s, s,
        [(516, 376, 18), (594, 392, 19), (598, 456, 18), (556, 510, 17), (496, 514, 16)],
        hex_rgb("#DFF4EA"), glass=True,
    )
    c = over(c, handle)

    # Subtle steeped rolled tea leaves resting at the bottom of the luminous jade tea
    def steeped_leaves(xg, yg):
        rng = np.random.default_rng(270)
        layer = np.zeros((s, s, 4), dtype=np.float32)
        for _ in range(12):
            lx = float(rng.uniform(308, 440))
            ly = float(rng.uniform(508, 558))
            lm = draw_ellipse_mask(s, s, lx, ly, rng.uniform(14, 24), rng.uniform(5, 9), rng.uniform(-45, 45))
            layer = over(layer, make_rgba(hex_rgb("#1E5222"), lm * 0.62))
        return layer

    cup_profile = [
        (0.0, 166), (0.14, 162), (0.52, 152), (0.82, 122), (0.95, 96), (1.0, 88),
    ]
    glass = render_glass_vessel(
        s, s, 368, 326, 584, cup_profile,
        tilt_ratio=0.32,
        glass_tint=hex_rgb("#E2F7EC"), wall_opacity=0.25,
        liquid_level=0.12,
        liquid_col_top=hex_rgb("#A6DE4E"),
        liquid_col_bot=hex_rgb("#3C8824"),
        liquid_meniscus_col=hex_rgb("#CCF26E"),
        liquid_opacity=0.82,
        interior_fn=steeped_leaves,
        glass_base_thickness=0.09,
    )
    c = over(c, glass)

    # Fresh emerald veined mint sprig perched gracefully atop the luminous jade tea surface
    l1 = render_leaf(s, s, 344, 346, 128, 68, -152, hex_rgb("#165A26"), hex_rgb("#4AC048"), serrated=True, seed=7)
    l2 = render_leaf(s, s, 424, 340, 124, 66, -26, hex_rgb("#1A662C"), hex_rgb("#58CE52"), serrated=True, seed=8)
    l3 = render_leaf(s, s, 386, 314, 112, 60, -88, hex_rgb("#227634"), hex_rgb("#6CE060"), serrated=True, seed=9)
    c = over(c, add_drop_shadow(l1, 2, 5, 6, 0.28))
    c = over(c, add_drop_shadow(l2, 2, 5, 6, 0.28))
    c = over(c, add_drop_shadow(l3, 2, 5, 6, 0.28))

    c = over(c, render_steam_wisps(s, s, [(326, 294, 166, 0.3), (402, 286, 178, 2.0)], opacity=0.34))
    return c


def gen_drink_iced_tea() -> np.ndarray:
    """Tall frosted glass of chilled amber-peach iced tea with ice cubes, orange slice & mint leaf."""
    s = 768
    c = _new_drink(s)

    c = over(c, _oak_coaster(s, 384, 654, 190, 50, seed=280))

    # Vintage striped straw peeking out upper-left
    straw_m = draw_capsule_mask(s, s, (356, 232), (274, 88), 11, 11)
    c = over(c, shade_mask_3d(straw_m, hex_rgb("#E8D6B2"), bevel_blur=4.0, spec_strength=0.45))

    def iced_tea_contents(xg, yg):
        layer = np.zeros((s, s, 4), dtype=np.float32)
        # Translucent sunlit orange slice tucked vertically inside the chilled amber tea
        orange_in = render_orange_wheel(s, s, 424, 412, 92, tilt_y=0.92, angle_deg=24)
        layer = over(layer, orange_in)
        # Floating translucent ice cubes inside the tea
        for ix, iy, isz, iang in [(336, 284, 96, -16), (428, 296, 92, 18), (376, 376, 86, 8), (344, 464, 82, -20)]:
            layer = over(layer, render_ice_cube(s, s, ix, iy, isz, iang, tint=hex_rgb("#FFDCA6"), opacity=0.72))
        return layer

    glass_profile = [
        (0.0, 136), (0.18, 130), (0.82, 108), (0.95, 102), (1.0, 96),
    ]
    glass = render_glass_vessel(
        s, s, 384, 176, 646, glass_profile,
        tilt_ratio=0.24,
        glass_tint=hex_rgb("#E8F4FA"), wall_opacity=0.28,
        liquid_level=0.14,
        liquid_col_top=hex_rgb("#F49628"),
        liquid_col_bot=hex_rgb("#A8340A"),
        liquid_meniscus_col=hex_rgb("#FFBC4A"),
        liquid_opacity=0.84,
        interior_fn=iced_tea_contents,
        glass_base_thickness=0.10,
        frosted=0.26,  # chilled frosted glass!
    )
    c = over(c, glass)

    # Crystal ice cubes bobbing at the top + juicy half orange wheel perched on glass rim + mint sprig!
    c = over(c, render_ice_cube(s, s, 344, 244, 82, -12, tint=hex_rgb("#D8F0FF"), opacity=0.82))
    c = over(c, render_ice_cube(s, s, 414, 250, 78, 16, tint=hex_rgb("#CEE8FF"), opacity=0.80))

    rim_orange = render_orange_wheel(s, s, 496, 198, 78, tilt_y=0.92, angle_deg=32)
    c = over(c, add_drop_shadow(rim_orange, 3, 6, 8, 0.36))

    m1 = render_leaf(s, s, 356, 206, 118, 62, -138, hex_rgb("#165A26"), hex_rgb("#48C048"), serrated=True, seed=11)
    m2 = render_leaf(s, s, 424, 196, 110, 58, -42, hex_rgb("#1D6C2E"), hex_rgb("#5AD454"), serrated=True, seed=12)
    c = over(c, add_drop_shadow(m1, 2, 5, 6, 0.30))
    c = over(c, add_drop_shadow(m2, 2, 5, 6, 0.30))

    # Glistening chilled condensation water droplets on frosted glass exterior
    drops = render_condensation_droplets(s, s, (268, 224, 502, 594), count=60, seed=284, clip_mask=glass[..., 3])
    c = over(c, drops)
    return c


# ===========================================================================
# PART 3: 5 TACTILE UI STRUCTURAL SPRITES (Assets/_Project/Art/UI/Brass/)
# ===========================================================================


def _sd_rbox(x: np.ndarray, y: np.ndarray, x0: float, y0: float, x1: float, y1: float, r: float) -> np.ndarray:
    cx = 0.5 * (x0 + x1)
    cy = 0.5 * (y0 + y1)
    hx = 0.5 * (x1 - x0)
    hy = 0.5 * (y1 - y0)
    r = min(r, hx, hy)
    qx = np.abs(x - cx) - (hx - r)
    qy = np.abs(y - cy) - (hy - r)
    return np.hypot(np.maximum(qx, 0.0), np.maximum(qy, 0.0)) + np.minimum(np.maximum(qx, qy), 0.0) - r


def _rivet_layer(w: int, h: int, centers: Sequence[Tuple[float, float]], r: float) -> np.ndarray:
    x, y = make_grid(w, h)
    out = np.zeros((h, w, 4), dtype=np.float32)
    for cx, cy in centers:
        d = np.hypot(x - cx, y - cy)
        # Subtle recessed socket shadow
        sh = smoothstep(r * 1.45, r * 0.85, d) * 0.52
        out = over(out, make_rgba(hex_rgb("#1C0E06"), sh))
        m = smoothstep(r + 1.2, r - 1.2, d)
        nx = np.clip((x - cx) / max(r, 1.0), -1.0, 1.0)
        ny = np.clip((y - cy) / max(r, 1.0), -1.0, 1.0)
        nz = np.sqrt(np.maximum(0.05, 1.0 - np.minimum(1.0, nx * nx + ny * ny)))
        col = shade_blinn_phong(BRASS_BASE * 1.10, nx, ny, nz, ambient=0.26, spec_strength=0.98, shininess=80.0, metallic=0.92)
        out = over(out, make_rgba(col, m))
    return out


def gen_ui_oak_clipboard() -> np.ndarray:
    """
    640x800 (rendered at 2x = 1280x1600), 9-slice border L=48, T=96, R=48, B=48.
    Warm oak wood clipboard frame + centered 3D brushed-brass spring clip at top
    + pinned cream parchment invoice sheet cleanly filling the stretchable center.
    """
    sc = 2
    w, h = 640 * sc, 800 * sc
    x, y = make_grid(w, h)
    c = np.zeros((h, w, 4), dtype=np.float32)

    # 1. Warm oak wood board (outer margin 12px at 1x -> 24px at 2x for soft drop shadow)
    bx0, by0, bx1, by1 = 10 * sc, 28 * sc, (640 - 10) * sc, (800 - 10) * sc
    board_sdf = _sd_rbox(x, y, bx0, by0, bx1, by1, 24 * sc)
    board_m = smoothstep(1.8, -1.8, board_sdf)

    wg = woodgrain_rgb(h, w, OAK_DARK, OAK_MID, OAK_WARM, seed=301, scale_y=0.08, vertical=True)
    # Beveled wooden rim lighting from SDF
    bevel = clamp01(-board_sdf / (18.0 * sc))
    gy, gx = np.gradient(np.sqrt(bevel) * 24.0)
    nx, ny, nz = norm3(-gx, -gy, np.ones_like(gx))
    board_rgb = shade_blinn_phong(wg, nx, ny, nz, ambient=0.30, spec_strength=0.42, shininess=34.0, fresnel_strength=0.14)
    # Subtle brass corner accent pins along oak frame
    board_layer = make_rgba(board_rgb, board_m)
    c = over(c, add_drop_shadow(board_layer, 0, 8 * sc, 10 * sc, 0.45))

    # 2. Pinned cream parchment invoice sheet inside [36..604] x [72..764] (at 1x)
    px0, py0, px1, py1 = 36 * sc, 72 * sc, (640 - 36) * sc, (800 - 36) * sc
    paper_sdf = _sd_rbox(x, y, px0, py0, px1, py1, 6 * sc)
    paper_m = smoothstep(1.5, -1.5, paper_sdf)
    # Soft shadow cast by paper sheet onto oak board
    paper_sh = smoothstep(10 * sc, -2 * sc, _sd_rbox(x, y - 3 * sc, px0, py0, px1, py1, 6 * sc)) * 0.42 * board_m
    c = over(c, make_rgba(hex_rgb("#1C0E06"), paper_sh))

    pn = fbm_noise(h, w, seed=302, octaves=(14, 36, 84))
    paper_col = lerp(hex_rgb("#EFE0BE"), hex_rgb("#FAF2DE"), pn)
    # Subtle warm vignette only near the outer 12px of the paper (so inner [48..592]x[96..752] stays super clean!)
    edge_warm = smoothstep(14 * sc, 0.0, -paper_sdf) * 0.14
    paper_col = lerp(paper_col, hex_rgb("#C9A672"), edge_warm)
    # Delicate thin sepia invoice border just inside paper edge (at 42px from canvas edge, outside 48px stretch box)
    rule_sdf = np.abs(_sd_rbox(x, y, 42 * sc, 82 * sc, (640 - 42) * sc, (800 - 42) * sc, 4 * sc))
    rule_a = smoothstep(2.2, 0.6, rule_sdf) * 0.36
    paper_col = lerp(paper_col, hex_rgb("#7A5230"), rule_a)
    c = over(c, make_rgba(paper_col, paper_m))

    # 3. 3D Brushed-brass spring clip mechanism centered at top edge (cleanly within y <= 92*sc!)
    cx = 320 * sc
    bn = brushed_noise(h, w, seed=303, streak=26)
    br_alb = clamp01(BRASS_BASE[None, None, :] * (1.0 + 0.08 * bn[..., None]))

    # Top hanging brass arch loop protruding above board top edge (y: 4..34 at 1x)
    arch_outer = _sd_rbox(x, y, cx - 44 * sc, 5 * sc, cx + 44 * sc, 44 * sc, 20 * sc)
    arch_inner = _sd_rbox(x, y, cx - 26 * sc, 17 * sc, cx + 26 * sc, 36 * sc, 10 * sc)
    arch_m = smoothstep(1.5, -1.5, arch_outer) * smoothstep(-1.5, 1.5, arch_inner)
    c = over(c, add_drop_shadow(shade_mask_3d(arch_m, br_alb, bevel_blur=5.0, metallic=0.90, spec_strength=0.96, shininess=76.0), 0, 4 * sc, 5 * sc, 0.40))

    # Wide brushed-brass base mounting plate (x: cx-112..cx+112, y: 24..64 at 1x)
    plate_sdf = _sd_rbox(x, y, cx - 112 * sc, 24 * sc, cx + 112 * sc, 64 * sc, 10 * sc)
    plate_m = smoothstep(1.5, -1.5, plate_sdf)
    plate = shade_mask_3d(plate_m, br_alb * 0.94, bevel_blur=6.0, metallic=0.88, spec_strength=0.94, shininess=72.0)
    c = over(c, add_drop_shadow(plate, 0, 5 * sc, 7 * sc, 0.48))

    # Raised hinged spring clamp jaw pinching the top of the parchment (x: cx-92..cx+92, y: 50..90 at 1x)
    jaw_sdf = _sd_rbox(x, y, cx - 92 * sc, 52 * sc, cx + 92 * sc, 90 * sc, 11 * sc)
    jaw_m = smoothstep(1.5, -1.5, jaw_sdf)
    # Cylindrical horizontal rib bulge across the clamp hinge
    hinge_bump = np.exp(-((y - 60 * sc) / (9 * sc)) ** 2) * jaw_m
    jaw = shade_mask_3d(jaw_m, br_alb * 1.06, bevel_blur=7.0, bump=hinge_bump, bump_strength=1.2, metallic=0.92, spec_strength=0.98, shininess=82.0)
    c = over(c, add_drop_shadow(jaw, 0, 6 * sc, 8 * sc, 0.50))

    # Two brass rivets anchoring the clip plate + subtle corner screws on oak board
    c = over(c, _rivet_layer(w, h, [(cx - 88 * sc, 44 * sc), (cx + 88 * sc, 44 * sc)], 7.5 * sc))
    c = over(c, _rivet_layer(w, h, [(24 * sc, 44 * sc), ((640 - 24) * sc, 44 * sc), (24 * sc, (800 - 24) * sc), ((640 - 24) * sc, (800 - 24) * sc)], 5.0 * sc))
    return c


def gen_ui_door_sign_pause() -> np.ndarray:
    """
    512x600 (rendered at 2x = 1024x1200), 9-slice border L=44, T=72, R=44, B=44.
    Charming hanging mahogany-and-brass cafe door plaque with two brass eyelets
    & short brass chains at top, plus recessed dark-oak/parchment interior.
    """
    sc = 2
    w, h = 512 * sc, 600 * sc
    x, y = make_grid(w, h)
    c = np.zeros((h, w, 4), dtype=np.float32)

    bn = brushed_noise(h, w, seed=310, streak=20)
    br_alb = clamp01(BRASS_BASE[None, None, :] * (1.0 + 0.08 * bn[..., None]))

    # 1. Two short brass hanging chains descending from top edge to brass eyelets at y=42 (1x)
    for ex_1x in (112, 400):
        ex = ex_1x * sc
        # 3 interlocked oval brass chain links
        for k, ly_1x in enumerate((8, 22, 35)):
            ly = ly_1x * sc
            if k % 2 == 0:
                link_o = _sd_rbox(x, y, ex - 7 * sc, ly - 9 * sc, ex + 7 * sc, ly + 9 * sc, 6 * sc)
                link_i = _sd_rbox(x, y, ex - 3 * sc, ly - 5 * sc, ex + 3 * sc, ly + 5 * sc, 2.5 * sc)
                lm = smoothstep(1.5, -1.5, link_o) * smoothstep(-1.5, 1.5, link_i)
            else:
                lm = draw_capsule_mask(w, h, (ex, ly - 8 * sc), (ex, ly + 8 * sc), 3.8 * sc, 3.8 * sc)
            c = over(c, shade_mask_3d(lm, br_alb * 1.06, bevel_blur=3.0, metallic=0.92, spec_strength=0.96))

    # 2. Main beveled mahogany cafe door plaque (x: 12..500, y: 34..588 at 1x)
    px0, py0, px1, py1 = 12 * sc, 34 * sc, (512 - 12) * sc, (600 - 12) * sc
    outer_sdf = _sd_rbox(x, y, px0, py0, px1, py1, 24 * sc)
    outer_m = smoothstep(1.8, -1.8, outer_sdf)

    mwg = woodgrain_rgb(h, w, MAHOG_DARK, MAHOG_MID, MAHOG_WARM, seed=311, scale_y=0.09, vertical=False)
    bevel = clamp01(-outer_sdf / (22.0 * sc))
    gy, gx = np.gradient(np.sqrt(bevel) * 26.0)
    nx, ny, nz = norm3(-gx, -gy, np.ones_like(gx))
    plaque_rgb = shade_blinn_phong(mwg, nx, ny, nz, ambient=0.26, spec_strength=0.48, shininess=40.0, fresnel_strength=0.16)
    plaque = make_rgba(plaque_rgb, outer_m)
    c = over(c, add_drop_shadow(plaque, 0, 8 * sc, 10 * sc, 0.50))

    # 3. Brass outer molding trim ring (inset 12px from plaque edge)
    trim_sdf = np.abs(_sd_rbox(x, y, 24 * sc, 46 * sc, (512 - 24) * sc, (600 - 24) * sc, 18 * sc))
    trim_m = smoothstep(4.5 * sc, 2.0 * sc, trim_sdf)
    c = over(c, shade_mask_3d(trim_m, br_alb, bevel_blur=3.0, metallic=0.90, spec_strength=0.96, shininess=78.0))

    # 4. Recessed rich dark-oak interior panel inside [36..476] x [64..564] (stretchable [44..468]x[72..556] is 100% clean!)
    in_sdf = _sd_rbox(x, y, 36 * sc, 64 * sc, (512 - 36) * sc, (600 - 36) * sc, 12 * sc)
    in_m = smoothstep(1.5, -1.5, in_sdf)
    # Recessed inner shadow
    in_dark_wg = woodgrain_rgb(h, w, hex_rgb("#180E0A"), hex_rgb("#2C1A12"), hex_rgb("#3E251A"), seed=312, scale_y=0.08)
    inset_sh = smoothstep(14 * sc, 0.0, -in_sdf) * 0.45
    in_col = in_dark_wg * (1.0 - inset_sh)[..., None]
    # Delicate gold pinstripe framing the recessed interior (at 40px from edge -> outside 44px center)
    pin_sdf = np.abs(_sd_rbox(x, y, 40 * sc, 68 * sc, (512 - 40) * sc, (600 - 40) * sc, 10 * sc))
    pin_a = smoothstep(2.0 * sc, 0.5 * sc, pin_sdf) * 0.65
    in_col = lerp(in_col, hex_rgb("#DFB262"), pin_a)
    c = over(c, make_rgba(in_col, in_m))

    # 5. Two mounted brass eyelets at top (x=112, 400; y=44 at 1x) + 4 corner brass rivets
    for ex_1x in (112, 400):
        ex, ey = ex_1x * sc, 45 * sc
        d = np.hypot(x - ex, y - ey)
        ring_m = smoothstep(13 * sc, 11 * sc, d) * smoothstep(5 * sc, 7 * sc, d)
        hole_m = smoothstep(6.5 * sc, 5 * sc, d)
        c = over(c, make_rgba(hex_rgb("#140804"), hole_m))
        c = over(c, shade_mask_3d(ring_m, br_alb * 1.08, bevel_blur=3.0, metallic=0.92, spec_strength=0.98))

    c = over(c, _rivet_layer(w, h, [
        (26 * sc, 48 * sc), ((512 - 26) * sc, 48 * sc),
        (26 * sc, (600 - 26) * sc), ((512 - 26) * sc, (600 - 26) * sc),
    ], 5.5 * sc))
    return c


def gen_ui_oak_shelf_ledge() -> np.ndarray:
    """
    512x48 (rendered at 2x = 1024x96), 9-slice border L=16, T=12, R=16, B=12.
    Rich 3D oak wooden shelf plank with warm top bevel highlight, front woodgrain face,
    and soft drop shadow cast underneath!
    """
    sc = 2
    w, h = 512 * sc, 48 * sc
    x, y = make_grid(w, h)
    c = np.zeros((h, w, 4), dtype=np.float32)

    # Shelf plank spans y: 2..32 (at 1x), leaving y: 32..48 (16px) for warm cast drop shadow!
    # End caps fit within left/right 14px so [16..496] stretches seamlessly horizontally!
    plank_sdf = _sd_rbox(x, y, 4 * sc, 2 * sc, (512 - 4) * sc, 33 * sc, 4 * sc)
    plank_m = smoothstep(1.5, -1.5, plank_sdf)

    # Cast drop shadow beneath plank
    sh_y = smoothstep(30 * sc, 34 * sc, y) * smoothstep(47 * sc, 33 * sc, y)
    sh_x = smoothstep(4 * sc, 14 * sc, x) * smoothstep((512 - 4) * sc, (512 - 14) * sc, x)
    # Tight dark ambient occlusion directly under shelf lip + softer falloff
    ao_tight = np.exp(-((np.maximum(0.0, y - 32 * sc)) / (3.8 * sc)) ** 1.4) * 0.62
    ao_soft = np.exp(-((np.maximum(0.0, y - 32 * sc)) / (11.5 * sc)) ** 1.6) * 0.32
    sh_a = clamp01(ao_tight + ao_soft) * smoothstep(30 * sc, 33 * sc, y) * sh_x
    c = over(c, make_rgba(hex_rgb("#100703"), sh_a))

    # Rich horizontal oak woodgrain (calm horizontal waves for seamless 9-slice stretching)
    wg = woodgrain_rgb(h, w, OAK_DARK, OAK_MID, OAK_WARM, seed=320, scale_y=0.22, vertical=False)

    # 3D sculpted shelf profile along Y:
    # y 2..11 (1x): warm lit angled top surface catching overhead café lamp!
    # y 11..14 (1x): crisp bright specular front bevel edge!
    # y 14..28 (1x): rich front vertical woodgrain apron face
    # y 28..33 (1x): darker underside chamfer molding
    y1 = y / sc
    top_face = smoothstep(12.5, 9.5, y1)
    front_bevel = np.exp(-((y1 - 11.2) / 1.8) ** 2)
    under_lip = smoothstep(26.5, 31.5, y1)
    # Subtle end-cap bevels inside left/right 12px
    end_shade = smoothstep(4.0, 12.0, x / sc) * smoothstep(508.0, 500.0, x / sc)

    col = wg * (0.86 + 0.42 * top_face - 0.34 * under_lip)[..., None]
    col = col * (0.78 + 0.22 * end_shade)[..., None]
    # Warm golden café specular highlight along front top edge bevel
    col = clamp01(col + front_bevel[..., None] * hex_rgb("#F7D49A") * 0.46)
    # Subtle engraved molding groove along lower front face (y=25 at 1x)
    groove = np.exp(-((y1 - 25.0) / 1.1) ** 2)
    col = col * (1.0 - 0.28 * groove)[..., None]
    # Crisp thin dark contour at very bottom edge
    col = col * (1.0 - 0.35 * smoothstep(30.5, 33.0, y1))[..., None]

    c = over(c, make_rgba(col, plank_m))
    return c


def gen_ui_brass_nameplate() -> np.ndarray:
    """
    256x56 (rendered at 2x = 512x112), 9-slice border L=18, T=12, R=18, B=12.
    Crisp tiny riveted brushed-brass nameplate tag: #3B2616 recessed dark bronze center
    with bright gold beveled rim and 2 tiny side rivets!
    """
    sc = 2
    w, h = 256 * sc, 56 * sc
    x, y = make_grid(w, h)
    c = np.zeros((h, w, 4), dtype=np.float32)

    # Outer brass bezel plaque (2px margin for crisp AA + tiny shadow)
    outer_sdf = _sd_rbox(x, y, 2 * sc, 2 * sc, (256 - 2) * sc, (56 - 3) * sc, 8 * sc)
    outer_m = smoothstep(1.5, -1.5, outer_sdf)

    bn = brushed_noise(h, w, seed=330, streak=18)
    gold_alb = clamp01(hex_rgb("#D8AC58")[None, None, :] * (1.0 + 0.08 * bn[..., None]))

    # Beveled outer gold rim normals
    bev = clamp01(-outer_sdf / (8.0 * sc))
    gy, gx = np.gradient(np.sqrt(bev) * 14.0)
    nx, ny, nz = norm3(-gx, -gy, np.ones_like(gx))
    rim_rgb = shade_blinn_phong(gold_alb, nx, ny, nz, ambient=0.30, spec_strength=0.98, shininess=76.0, metallic=0.92, fresnel_strength=0.28)
    # Bright crisp top bevel highlight so nameplate pops against dark oak shelf
    top_glint = np.exp(-((y / sc - 4.5) / 1.8) ** 2) * outer_m
    rim_rgb = clamp01(rim_rgb + top_glint[..., None] * hex_rgb("#FFF3C8") * 0.42)
    c = over(c, add_drop_shadow(make_rgba(rim_rgb, outer_m), 0, 2 * sc, 2.5 * sc, 0.55))

    # Recessed dark bronze center (#3B2616) cleanly inside [14..242] x [8..47] (at 1x)
    # Center text box [18..238] x [12..44] is completely unobstructed!
    in_sdf = _sd_rbox(x, y, 16 * sc, 8 * sc, (256 - 16) * sc, (56 - 9) * sc, 4 * sc)
    in_m = smoothstep(1.5, -1.5, in_sdf)
    bronze_base = hex_rgb("#3B2616")
    bronze_col = clamp01(bronze_base[None, None, :] * (0.96 + 0.08 * bn[..., None]))
    # Subtle top-inner shadow and bottom-inner brass catchlight for recessed depth
    top_in_sh = np.exp(-((np.maximum(0.0, y / sc - 8.0)) / 3.2) ** 1.5) * 0.34
    bot_in_hi = np.exp(-((np.maximum(0.0, 47.0 - y / sc)) / 2.2) ** 1.5) * 0.16
    bronze_col = clamp01(bronze_col * (1.0 - top_in_sh)[..., None] + bot_in_hi[..., None] * hex_rgb("#D8A854"))
    c = over(c, make_rgba(bronze_col, in_m))

    # Two crisp 3D brushed-brass side rivets centered in the left/right 18px end caps (at x=9 and x=247!)
    c = over(c, _rivet_layer(w, h, [(9 * sc, 27.5 * sc), ((256 - 9) * sc, 27.5 * sc)], 4.2 * sc))
    return c


def gen_ui_ribbon_tab() -> np.ndarray:
    """
    160x64 (rendered at 2x = 320x128), 9-slice border L=16, T=12, R=16, B=12.
    Tactile rounded-top bookmark ribbon tab in clean white-tinted linen/parchment
    so Unity can cleanly tint it emerald, amber, burgundy, teal, or gold!
    """
    sc = 2
    w, h = 160 * sc, 64 * sc
    x, y = make_grid(w, h)
    c = np.zeros((h, w, 4), dtype=np.float32)

    # Rounded top corners (r=12 at 1x), square flush bottom edge (extending past bottom for clean tab seating!)
    tab_sdf = _sd_rbox(x, y, 4 * sc, 4 * sc, (160 - 4) * sc, (64 + 14) * sc, 12 * sc)
    tab_m = smoothstep(1.5, -1.5, tab_sdf) * smoothstep((64) * sc, (63) * sc, y)

    # Subtle woven linen / cotton bookmark texture (pure bright white-neutral base for lossless Unity tinting!)
    weave_h = 0.5 + 0.5 * np.sin(y * 1.45)
    weave_v = 0.5 + 0.5 * np.sin(x * 1.45)
    fn = fbm_noise(h, w, seed=340, octaves=(14, 36))
    linen = 0.94 + 0.035 * (weave_h * 0.5 + weave_v * 0.5) + 0.025 * (fn - 0.5)

    # Soft 3D top & side pillow bevel + delicate bottom fold shadow where tab meets shelf/ledger
    bev = clamp01(-tab_sdf / (10.0 * sc))
    top_hi = smoothstep(14.0, 4.0, y / sc) * 0.07
    bot_sh = smoothstep(52.0, 64.0, y / sc) * 0.14
    side_sh = (1.0 - bev) * 0.12

    val = clamp01(linen + top_hi - bot_sh - side_sh)
    # Neutral warm-white (RGB ~ 0.97..1.0) so Unity multiplicative Color tints stay crisp & vibrant!
    col = np.stack([val, val * 0.992, val * 0.978], axis=-1)

    # Delicate embossed stitched inner border line (inset 9px from top & sides -> outside 16,12 center!)
    stitch_sdf = np.abs(_sd_rbox(x, y, 10 * sc, 10 * sc, (160 - 10) * sc, (64 + 20) * sc, 7 * sc))
    dash = (np.sin((x + y) * 0.42) > -0.15).astype(np.float32)
    stitch_a = smoothstep(1.8, 0.5, stitch_sdf) * dash * 0.24 * smoothstep(58 * sc, 54 * sc, y)
    col = col * (1.0 - stitch_a)[..., None]

    # Crisp thin outer highlight rim
    rim_a = smoothstep(2.6, 0.8, np.abs(tab_sdf + 1.5)) * 0.18
    col = clamp01(col * (1.0 - rim_a * 0.6)[..., None])

    c = over(c, add_drop_shadow(make_rgba(col, tab_m), 0, 2 * sc, 3 * sc, 0.28))
    return c


# ===========================================================================
# MANIFESTS, VERIFICATION & CONTACT SHEET
# ===========================================================================

ICON_MANIFEST: list[tuple[str, str, Callable[[], np.ndarray]]] = [
    # Bases (5)
    ("ico_espresso.png", "Espresso", gen_ico_espresso),
    ("ico_filter.png", "Filter", gen_ico_filter),
    ("ico_black_tea.png", "Black Tea", gen_ico_black_tea),
    ("ico_green_tea.png", "Green Tea", gen_ico_green_tea),
    ("ico_cocoa.png", "Cocoa", gen_ico_cocoa),
    # Liquids (5)
    ("ico_water.png", "Water", gen_ico_water),
    ("ico_milk.png", "Milk", gen_ico_milk),
    ("ico_foam.png", "Foam", gen_ico_foam),
    ("ico_oat_milk.png", "Oat Milk", gen_ico_oat_milk),
    ("ico_cream.png", "Cream", gen_ico_cream),
    # Add-ins (8)
    ("ico_cinnamon.png", "Cinnamon", gen_ico_cinnamon),
    ("ico_vanilla.png", "Vanilla", gen_ico_vanilla),
    ("ico_honey.png", "Honey", gen_ico_honey),
    ("ico_caramel.png", "Caramel", gen_ico_caramel),
    ("ico_cardamom.png", "Cardamom", gen_ico_cardamom),
    ("ico_ginger.png", "Ginger", gen_ico_ginger),
    ("ico_mint.png", "Mint", gen_ico_mint),
    ("ico_citrus.png", "Citrus", gen_ico_citrus),
    # Pastries (3)
    ("ico_pastry.png", "Croissant", gen_ico_pastry),
    ("ico_cinnamon_bun.png", "Cinn Bun", gen_ico_cinnamon_bun),
    ("ico_lemon_cake.png", "Lemon Cake", gen_ico_lemon_cake),
    # Ice & Shop Upgrades (9)
    ("ico_ice.png", "Ice", gen_ico_ice),
    ("ico_upg_grinder.png", "Grinder", gen_ico_upg_grinder),
    ("ico_upg_steamer.png", "Steamer", gen_ico_upg_steamer),
    ("ico_upg_pastry_case.png", "Pastry Case", gen_ico_upg_pastry_case),
    ("ico_upg_vinyl.png", "Vinyl", gen_ico_upg_vinyl),
    ("ico_upg_lights.png", "Lights", gen_ico_upg_lights),
    ("ico_upg_plants.png", "Plants", gen_ico_upg_plants),
    ("ico_upg_neon.png", "Neon", gen_ico_upg_neon),
    ("ico_upg_curtains.png", "Curtains", gen_ico_upg_curtains),
]

DRINK_MANIFEST: list[tuple[str, str, Callable[[], np.ndarray]]] = [
    ("drink_espresso.png", "Espresso", gen_drink_espresso),
    ("drink_americano.png", "Americano", gen_drink_americano),
    ("drink_cappuccino.png", "Cappuccino", gen_drink_cappuccino),
    ("drink_latte.png", "Latte", gen_drink_latte),
    ("drink_raf.png", "Raf Coffee", gen_drink_raf),
    ("drink_iced_coffee.png", "Iced Coffee", gen_drink_iced_coffee),
    ("drink_cocoa.png", "Hot Cocoa", gen_drink_cocoa),
    ("drink_black_tea.png", "Black Tea", gen_drink_black_tea),
    ("drink_green_tea.png", "Green Tea", gen_drink_green_tea),
    ("drink_iced_tea.png", "Iced Tea", gen_drink_iced_tea),
]

UI_MANIFEST: list[tuple[str, str, Tuple[int, int], Callable[[], np.ndarray]]] = [
    ("ui_oak_clipboard.png", "Oak Clipboard (640x800)", (640, 800), gen_ui_oak_clipboard),
    ("ui_door_sign_pause.png", "Door Sign Pause (512x600)", (512, 600), gen_ui_door_sign_pause),
    ("ui_oak_shelf_ledge.png", "Oak Shelf Ledge (512x48)", (512, 48), gen_ui_oak_shelf_ledge),
    ("ui_brass_nameplate.png", "Brass Nameplate (256x56)", (256, 56), gen_ui_brass_nameplate),
    ("ui_ribbon_tab.png", "Ribbon Tab (160x64)", (160, 64), gen_ui_ribbon_tab),
]


def verify_png(path: Path, expected_size: Tuple[int, int]) -> None:
    if not path.exists() or path.stat().st_size == 0:
        raise RuntimeError(f"Missing or empty PNG: {path}")
    with Image.open(path) as im:
        if im.mode != "RGBA":
            raise RuntimeError(f"Expected RGBA for {path}, got {im.mode}")
        if im.size != expected_size:
            raise RuntimeError(f"Expected {expected_size} for {path}, got {im.size}")
        lo, hi = im.getchannel("A").getextrema()
        if hi == 0:
            raise RuntimeError(f"Completely transparent PNG: {path}")


def build_contact_sheet(sheet_path: Path) -> None:
    """Render one high-res visual contact sheet displaying all 30 icons, 10 drinks & 5 UI sprites."""
    bg_w = 1920
    # Layout:
    # Section 1: 30 icons (6 cols x 5 rows, cell 176x196) -> ~1020px tall
    # Section 2: 10 drinks (5 cols x 2 rows, cell 236x256) -> ~560px tall
    # Section 3: 5 UI sprites shown neatly scaled on warm cafe dark-wood backdrop -> ~480px tall
    bg_h = 2220
    sheet = Image.new("RGBA", (bg_w, bg_h), (28, 21, 17, 255))
    d = ImageDraw.Draw(sheet)

    try:
        font_title = ImageFont.truetype("arial.ttf", 28)
        font_sub = ImageFont.truetype("arial.ttf", 17)
    except Exception:
        font_title = ImageFont.load_default()
        font_sub = ImageFont.load_default()

    # Header
    d.text((36, 20), "Night Platform Cafe — Realistic Painterly Icons (30), Drinks (10) & Tactile UI Sprites (5)", fill=(244, 218, 162, 255), font=font_title)

    # --- Section 1: 30 Icons ---
    y_sec1 = 72
    d.text((36, y_sec1), "1. Ingredient, Pastry & Shop Upgrade Icons (256x256 RGBA)", fill=(214, 176, 114, 255), font=font_sub)
    cols = 10
    cell_w, cell_h = 182, 204
    ox = 50
    oy = y_sec1 + 30
    for idx, (fname, label, _) in enumerate(ICON_MANIFEST):
        r, col = divmod(idx, cols)
        cx = ox + col * cell_w
        cy = oy + r * cell_h
        # Warm dark card tile so transparent shadows & glass highlights show clearly
        d.rounded_rectangle([cx, cy, cx + cell_w - 10, cy + cell_h - 10], radius=12, fill=(46, 34, 26, 255), outline=(92, 68, 44, 255), width=1)
        im = Image.open(ICONS_DIR / fname).resize((156, 156), Image.Resampling.LANCZOS)
        sheet.alpha_composite(im, (cx + 8, cy + 6))
        d.text((cx + 12, cy + 168), label, fill=(242, 226, 194, 255), font=font_sub)

    # --- Section 2: 10 Realistic Drinks ---
    y_sec2 = oy + 3 * cell_h + 26
    d.text((36, y_sec2), "2. Realistic Illustrated Drink Cup Pictures for Recipe Book (384x384 RGBA)", fill=(214, 176, 114, 255), font=font_sub)
    d_cols = 5
    d_cw, d_ch = 364, 348
    d_ox = 50
    d_oy = y_sec2 + 30
    for idx, (fname, label, _) in enumerate(DRINK_MANIFEST):
        r, col = divmod(idx, d_cols)
        cx = d_ox + col * d_cw
        cy = d_oy + r * d_ch
        # Parchment-tinted preview tile (since drinks appear inside Open Recipe Book!)
        d.rounded_rectangle([cx, cy, cx + d_cw - 16, cy + d_ch - 14], radius=14, fill=(236, 222, 194, 255), outline=(146, 108, 62, 255), width=2)
        im = Image.open(DRINKS_DIR / fname).resize((296, 296), Image.Resampling.LANCZOS)
        sheet.alpha_composite(im, (cx + 26, cy + 6))
        d.text((cx + 20, cy + 306), f"{label}  ({fname})", fill=(62, 38, 22, 255), font=font_sub)

    # --- Section 3: 5 Tactile UI Structural Sprites ---
    y_sec3 = d_oy + 2 * d_ch + 24
    d.text((36, y_sec3), "3. Tactile 9-Slice UI Structural Sprites (Assets/_Project/Art/UI/Brass/)", fill=(214, 176, 114, 255), font=font_sub)
    u_oy = y_sec3 + 34

    # Clipboard (scaled nicely to 320x400)
    cb = Image.open(BRASS_DIR / "ui_oak_clipboard.png").resize((320, 400), Image.Resampling.LANCZOS)
    sheet.alpha_composite(cb, (60, u_oy))
    d.text((64, u_oy + 408), "ui_oak_clipboard (640x800)", fill=(242, 226, 194, 255), font=font_sub)

    # Door Sign Pause (scaled to 340x400)
    ds = Image.open(BRASS_DIR / "ui_door_sign_pause.png").resize((340, 400), Image.Resampling.LANCZOS)
    sheet.alpha_composite(ds, (430, u_oy))
    d.text((434, u_oy + 408), "ui_door_sign_pause (512x600)", fill=(242, 226, 194, 255), font=font_sub)

    # Oak Shelf Ledge (full 512x48 + 2x preview)
    sh = Image.open(BRASS_DIR / "ui_oak_shelf_ledge.png")
    d.rounded_rectangle([830, u_oy, 1840, u_oy + 122], radius=12, fill=(42, 30, 22, 255), outline=(92, 68, 44, 255))
    sheet.alpha_composite(sh.resize((960, 72), Image.Resampling.LANCZOS), (856, u_oy + 18))
    d.text((856, u_oy + 96), "ui_oak_shelf_ledge (512x48, border 16,12,16,12)", fill=(242, 226, 194, 255), font=font_sub)

    # Brass Nameplate (actual + enlarged)
    np_im = Image.open(BRASS_DIR / "ui_brass_nameplate.png")
    d.rounded_rectangle([830, u_oy + 140, 1840, u_oy + 258], radius=12, fill=(42, 30, 22, 255), outline=(92, 68, 44, 255))
    sheet.alpha_composite(np_im, (856, u_oy + 168))
    sheet.alpha_composite(np_im.resize((384, 84), Image.Resampling.LANCZOS), (1150, u_oy + 154))
    d.text((856, u_oy + 234), "ui_brass_nameplate (256x56, border 18,12,18,12) — 1x & 1.5x preview", fill=(242, 226, 194, 255), font=font_sub)

    # Ribbon Tab (base white + tinted emerald/amber/burgundy/teal/gold swatches!)
    rt = Image.open(BRASS_DIR / "ui_ribbon_tab.png")
    d.rounded_rectangle([830, u_oy + 276, 1840, u_oy + 404], radius=12, fill=(42, 30, 22, 255), outline=(92, 68, 44, 255))
    swatches = [
        ("White", (1.0, 1.0, 1.0)),
        ("Emerald", (0.20, 0.62, 0.42)),
        ("Amber", (0.86, 0.56, 0.16)),
        ("Burgundy", (0.64, 0.18, 0.24)),
        ("Teal", (0.18, 0.54, 0.64)),
        ("Gold", (0.88, 0.72, 0.28)),
    ]
    rt_arr = from_pil(rt)
    for idx, (sname, (tr, tg, tb)) in enumerate(swatches):
        tinted = rt_arr.copy()
        tinted[..., 0] *= tr
        tinted[..., 1] *= tg
        tinted[..., 2] *= tb
        tx = 852 + idx * 162
        sheet.alpha_composite(to_pil(tinted).resize((150, 60), Image.Resampling.LANCZOS), (tx, u_oy + 294))
        d.text((tx + 24, u_oy + 362), sname, fill=(242, 226, 194, 255), font=font_sub)
    d.text((856, u_oy + 382), "ui_ribbon_tab (160x64, border 16,12,16,12) — Base + Unity Tint Swatches", fill=(214, 176, 114, 255), font=font_sub)

    sheet_path.parent.mkdir(parents=True, exist_ok=True)
    sheet.convert("RGB").save(sheet_path, format="PNG", optimize=True)
    print(f"\n[SHEET] Saved visual contact sheet -> {sheet_path} ({sheet_path.stat().st_size:,} bytes)")


def main() -> int:
    parser = argparse.ArgumentParser(description="Generate realistic painterly Night Platform Cafe assets.")
    parser.add_argument("--sheet", type=str, default="", help="Optional path to save visual contact sheet PNG.")
    args = parser.parse_args()

    t0 = time.perf_counter()

    print(f"=== Generating {len(ICON_MANIFEST)} Realistic Icons (256x256) -> {ICONS_DIR} ===")
    for fname, label, fn in ICON_MANIFEST:
        out_path = ICONS_DIR / fname
        arr = fn()
        save_supersampled(arr, out_path, (256, 256))
        verify_png(out_path, (256, 256))
        print(f"  [OK] {fname:26s} 256x256  ({out_path.stat().st_size:,} bytes)")

    print(f"\n=== Generating {len(DRINK_MANIFEST)} Realistic Drinks (384x384) -> {DRINKS_DIR} ===")
    for fname, label, fn in DRINK_MANIFEST:
        out_path = DRINKS_DIR / fname
        arr = fn()
        save_supersampled(arr, out_path, (384, 384))
        verify_png(out_path, (384, 384))
        print(f"  [OK] {fname:26s} 384x384  ({out_path.stat().st_size:,} bytes)")

    print(f"\n=== Generating {len(UI_MANIFEST)} Tactile UI Sprites -> {BRASS_DIR} ===")
    for fname, label, size, fn in UI_MANIFEST:
        out_path = BRASS_DIR / fname
        arr = fn()
        save_supersampled(arr, out_path, size)
        verify_png(out_path, size)
        print(f"  [OK] {fname:26s} {size[0]}x{size[1]:<4d} ({out_path.stat().st_size:,} bytes)")

    if args.sheet:
        build_contact_sheet(Path(args.sheet))

    elapsed = time.perf_counter() - t0
    print(f"\nAll {len(ICON_MANIFEST) + len(DRINK_MANIFEST) + len(UI_MANIFEST)} assets generated & verified in {elapsed:.1f}s!")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
