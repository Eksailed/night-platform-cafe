#!/usr/bin/env python3
"""
Night Platform Cafe — v6 Gameplay Tactile Brass & Wood UI Asset Generator
=========================================================================
Generates 2x-supersampled, anti-aliased, transparent RGBA PNG UI sprites
matching the existing Vintage Railway Brass & Warm Wood kit:

  1. Assets/_Project/Art/UI/Brass/ui_latte_cup_topdown.png  (512x512 RGBA)
     Top-down ornate antique brass & cream porcelain coffee cup rim + sculpted
     curved brass handle on the right + warm walnut saucer beneath, with a
     crystal-clear transparent circular center (r = 0.365 * 512).

  2. Assets/_Project/Art/UI/Brass/ui_grind_dial.png         (256x256 RGBA)
     Ornate antique brushed-brass 3-notch rotary grinder selector bezel with
     warm dark-walnut center recess.

  3. Assets/_Project/Art/UI/Brass/ui_combo_tray.png         (256x160 RGBA)
     Ornate antique brass & mahogany cafe serving tray icon with curved side
     handles.

Usage:
  python Tools/generate_v6_gameplay_assets.py
"""

from __future__ import annotations

import math
from pathlib import Path
from typing import Tuple

import numpy as np
from PIL import Image


# ---------------------------------------------------------------------------
# Paths
# ---------------------------------------------------------------------------

REPO_ROOT = Path(__file__).resolve().parent.parent
BRASS_DIR = REPO_ROOT / "Assets" / "_Project" / "Art" / "UI" / "Brass"


# ---------------------------------------------------------------------------
# Color Palette (matching Assets/_Project/Art/UI/Brass/)
# ---------------------------------------------------------------------------

def hex_rgb(h: str) -> Tuple[float, float, float]:
    h = h.lstrip("#")
    return (int(h[0:2], 16) / 255.0, int(h[2:4], 16) / 255.0, int(h[4:6], 16) / 255.0)


# Antique brushed brass tones
BRASS_DARK = np.array(hex_rgb("#4A3214"), dtype=np.float32)
BRASS_MID = np.array(hex_rgb("#A67C37"), dtype=np.float32)
BRASS_WARM = np.array(hex_rgb("#CFA456"), dtype=np.float32)
BRASS_SPEC = np.array(hex_rgb("#F7E4A6"), dtype=np.float32)
BRONZE_DEEP = np.array(hex_rgb("#26170B"), dtype=np.float32)

# Warm walnut & mahogany wood tones
WALNUT_DARK = np.array(hex_rgb("#24150D"), dtype=np.float32)
WALNUT_MID = np.array(hex_rgb("#4A2C1B"), dtype=np.float32)
WALNUT_WARM = np.array(hex_rgb("#6E442A"), dtype=np.float32)

MAHOGANY_DARK = np.array(hex_rgb("#221410"), dtype=np.float32)
MAHOGANY_MID = np.array(hex_rgb("#442419"), dtype=np.float32)
MAHOGANY_WARM = np.array(hex_rgb("#633522"), dtype=np.float32)

# Glazed cream porcelain tones
PORCELAIN_SHADOW = np.array(hex_rgb("#C9B495"), dtype=np.float32)
PORCELAIN_MID = np.array(hex_rgb("#EFE2C9"), dtype=np.float32)
PORCELAIN_LIGHT = np.array(hex_rgb("#FAF3E4"), dtype=np.float32)
PORCELAIN_SPEC = np.array(hex_rgb("#FFFDF7"), dtype=np.float32)

# Enamel cream index pip
CREAM_PIP = np.array(hex_rgb("#F8ECCE"), dtype=np.float32)


# ---------------------------------------------------------------------------
# Vectorized Math, SDF & Procedural Shading Helpers
# ---------------------------------------------------------------------------

def clamp01(x: np.ndarray) -> np.ndarray:
    return np.clip(x, 0.0, 1.0)


def smoothstep(edge0: float, edge1: float, x: np.ndarray) -> np.ndarray:
    denom = edge1 - edge0
    if abs(denom) < 1e-6:
        return (x >= edge1).astype(np.float32)
    t = clamp01((x - edge0) / denom)
    return t * t * (3.0 - 2.0 * t)


def lerp(a: np.ndarray, b: np.ndarray, t: np.ndarray) -> np.ndarray:
    if isinstance(t, np.ndarray) and t.ndim == 2:
        if (isinstance(a, np.ndarray) and a.ndim in (1, 3)) or (
            isinstance(b, np.ndarray) and b.ndim in (1, 3)
        ):
            t = t[..., None]
    return a * (1.0 - t) + b * t


def make_grid(w: int, h: int) -> Tuple[np.ndarray, np.ndarray]:
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    return x + 0.5, y + 0.5


def sd_rounded_box(
    x: np.ndarray, y: np.ndarray, cx: float, cy: float, hx: float, hy: float, r: float
) -> np.ndarray:
    r = min(r, hx, hy)
    qx = np.abs(x - cx) - (hx - r)
    qy = np.abs(y - cy) - (hy - r)
    outside = np.hypot(np.maximum(qx, 0.0), np.maximum(qy, 0.0))
    inside = np.minimum(np.maximum(qx, qy), 0.0)
    return outside + inside - r


def sd_segment(
    x: np.ndarray, y: np.ndarray, ax: float, ay: float, bx: float, by: float
) -> np.ndarray:
    pax = x - ax
    pay = y - ay
    bax = bx - ax
    bay = by - ay
    denom = max(bax * bax + bay * bay, 1e-6)
    h = clamp01((pax * bax + pay * bay) / denom)
    return np.hypot(pax - bax * h, pay - bay * h)


def _blur_1d_axis(arr: np.ndarray, radius: int, axis: int) -> np.ndarray:
    if radius <= 0:
        return arr
    kernel = np.ones(radius * 2 + 1, dtype=np.float32)
    kernel /= kernel.sum()
    return np.apply_along_axis(lambda m: np.convolve(m, kernel, mode="same"), axis, arr)


def radial_brushed_noise(
    x: np.ndarray, y: np.ndarray, cx: float, cy: float, seed: int = 11
) -> np.ndarray:
    """Subtle circular lathe-brushed metallic micro-grain in [-1, 1]."""
    h, w = x.shape
    rng = np.random.default_rng(seed)
    dx = x - cx
    dy = y - cy
    r = np.hypot(dx, dy)
    ang = np.arctan2(dy, dx)

    # Fine concentric lathe micro-rings + subtle angular variation
    rings = (
        np.sin(r * 1.45 + seed) * 0.45
        + np.sin(r * 3.10 + np.sin(ang * 3.0) * 0.4) * 0.35
        + np.sin(r * 6.40 - ang * 2.0) * 0.20
    )
    fine = rng.standard_normal((h, w)).astype(np.float32)
    fine = _blur_1d_axis(fine, 4, axis=1)
    fine = np.clip(fine / (float(np.std(fine)) * 2.5 + 1e-6), -1.0, 1.0)
    return np.clip(rings * 0.65 + fine * 0.35, -1.0, 1.0)


def linear_brushed_noise(h: int, w: int, seed: int = 19, streak: int = 14) -> np.ndarray:
    rng = np.random.default_rng(seed)
    n = rng.standard_normal((h, w)).astype(np.float32)
    n = _blur_1d_axis(n, streak, axis=1)
    n_fine = rng.standard_normal((h, w)).astype(np.float32)
    n_fine = _blur_1d_axis(n_fine, max(3, streak // 4), axis=1)
    out = 0.65 * n + 0.35 * n_fine
    std = float(np.std(out)) + 1e-6
    return np.clip(out / (2.5 * std), -1.0, 1.0)


def woodgrain_texture(
    h: int,
    w: int,
    c_dark: np.ndarray,
    c_mid: np.ndarray,
    c_warm: np.ndarray,
    seed: int = 7,
    scale_y: float = 0.12,
) -> np.ndarray:
    """Rich procedural walnut/mahogany woodgrain RGB float32 array (H, W, 3)."""
    x, y = make_grid(w, h)
    rng = np.random.default_rng(seed)

    warp = (
        np.sin(x * 0.014 + seed) * 3.2
        + np.sin(x * 0.035 + y * 0.018 + seed * 1.9) * 1.4
    )
    rings = np.sin((y + warp) * scale_y) * 0.5 + 0.5
    rings2 = np.sin((y * 1.85 - warp * 0.65) * scale_y + 1.3) * 0.5 + 0.5
    grain = 0.65 * (rings ** 1.35) + 0.35 * rings2

    fibers = rng.standard_normal((h, w)).astype(np.float32)
    fibers = _blur_1d_axis(fibers, 12, axis=1)
    fibers = np.clip(fibers / (float(np.std(fibers)) * 2.4 + 1e-6), -1.0, 1.0)

    t = clamp01(grain * 0.76 + fibers * 0.18 + 0.10)
    col = lerp(c_dark, c_mid, smoothstep(0.0, 0.55, t))
    col = lerp(col, c_warm, smoothstep(0.55, 1.0, t))

    # Top-left warm lamp sheen across wood
    u = x / max(w, 1)
    v = y / max(h, 1)
    lamp = np.exp(-((u - 0.34) ** 2 + (v - 0.30) ** 2) / 0.38) * 0.14
    col = clamp01(col * (0.94 + 0.14 * (1.0 - v))[..., None] + np.array([0.28, 0.17, 0.08], dtype=np.float32) * lamp[..., None])
    return clamp01(col)


def brass_shade(
    x: np.ndarray,
    y: np.ndarray,
    nx: np.ndarray,
    ny: np.ndarray,
    bevel_profile: np.ndarray,
    brush: np.ndarray,
    w: int,
    h: int,
) -> np.ndarray:
    """Physically-inspired brushed antique brass shader (top-left light)."""
    u = x / max(w, 1)
    v = y / max(h, 1)

    diag = np.sin((u * 1.35 + v * 0.85) * math.pi) * 0.5 + 0.5
    sheen = 0.34 + 0.44 * diag + 0.22 * (1.0 - v)

    ndotl = -(nx * 0.62 + ny * 0.78)
    bevel_lit = clamp01(0.52 + ndotl * 0.48)

    val = clamp01(0.28 + 0.44 * bevel_lit + 0.22 * sheen + 0.14 * bevel_profile + 0.052 * brush)

    col = lerp(BRASS_DARK, BRASS_MID, smoothstep(0.05, 0.48, val))
    col = lerp(col, BRASS_WARM, smoothstep(0.42, 0.78, val))
    col = lerp(col, BRASS_SPEC, smoothstep(0.76, 0.99, val) * 0.86)

    spec = np.power(clamp01(ndotl * 0.92 + 0.18), 5.0) * (0.45 + 0.55 * bevel_profile)
    col = lerp(col, BRASS_SPEC, clamp01(spec * 0.65))
    return clamp01(col)


def composite_over(
    dst_rgb: np.ndarray,
    dst_a: np.ndarray,
    src_rgb: np.ndarray,
    src_a: np.ndarray,
) -> Tuple[np.ndarray, np.ndarray]:
    """Porter-Duff src-over compositing on float32 [0..1] arrays."""
    sa = clamp01(src_a)
    da = clamp01(dst_a)
    out_a = sa + da * (1.0 - sa)
    safe_a = np.maximum(out_a, 1e-6)
    out_rgb = (src_rgb * sa[..., None] + dst_rgb * (da * (1.0 - sa))[..., None]) / safe_a[..., None]
    return clamp01(out_rgb), clamp01(out_a)


def add_rivet(
    rgb: np.ndarray,
    alpha: np.ndarray,
    x: np.ndarray,
    y: np.ndarray,
    cx: float,
    cy: float,
    radius: float,
) -> Tuple[np.ndarray, np.ndarray]:
    """Composite a 3D hemispherical brushed-brass rivet with recessed socket shadow."""
    dx = x - cx
    dy = y - cy
    dist = np.hypot(dx, dy)

    ring_a = smoothstep(radius * 1.50, radius * 1.08, dist) * 0.64
    ring_rgb = np.broadcast_to(BRONZE_DEEP, rgb.shape)
    rgb, alpha = composite_over(rgb, alpha, ring_rgb, ring_a)

    dome_a = smoothstep(radius + 1.0, radius - 0.8, dist)
    r_norm = clamp01(dist / max(radius, 1e-5))
    nz = np.sqrt(np.maximum(0.0, 1.0 - r_norm * r_norm))
    nx = dx / max(radius, 1e-5)
    ny = dy / max(radius, 1e-5)

    ndotl = clamp01(-0.48 * nx - 0.56 * ny + 0.68 * nz)
    spec = np.power(clamp01(-0.42 * nx - 0.52 * ny + 0.74 * nz), 10.0)

    r_col = lerp(BRASS_DARK, BRASS_WARM, smoothstep(0.12, 0.82, ndotl))
    r_col = lerp(r_col, BRASS_SPEC, clamp01(spec * 0.95))
    rgb, alpha = composite_over(rgb, alpha, r_col, dome_a)
    return rgb, alpha


def to_pil_downsampled(rgb: np.ndarray, alpha: np.ndarray, target_w: int, target_h: int) -> Image.Image:
    # Premultiply-aware clean RGB zeroing where alpha is 0 so Lanczos avoids dark/colored halo bleed
    clean_rgb = np.where(alpha[..., None] > 1e-4, rgb, 0.0)
    rgba = np.empty((rgb.shape[0], rgb.shape[1], 4), dtype=np.uint8)
    rgba[..., :3] = np.clip(clean_rgb * 255.0 + 0.5, 0, 255).astype(np.uint8)
    rgba[..., 3] = np.clip(alpha * 255.0 + 0.5, 0, 255).astype(np.uint8)
    img = Image.fromarray(rgba, mode="RGBA")
    if img.size != (target_w, target_h):
        img = img.resize((target_w, target_h), Image.Resampling.LANCZOS)
    return img


def save_png(img: Image.Image, path: Path) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    if img.mode != "RGBA":
        img = img.convert("RGBA")
    img.save(path, format="PNG", optimize=True)


# ---------------------------------------------------------------------------
# 1. Top-Down Latte Cup Rim + Sculpted Brass Handle + Walnut Saucer (512x512)
# ---------------------------------------------------------------------------

def gen_ui_latte_cup_topdown() -> Image.Image:
    tw, th, ss = 512, 512, 2
    w, h = tw * ss, th * ss
    x, y = make_grid(w, h)
    cx, cy = w * 0.5, h * 0.5

    dx = x - cx
    dy = y - cy
    r = np.hypot(dx, dy)
    safe_r = np.maximum(r, 1e-5)
    rx = dx / safe_r
    ry = dy / safe_r

    # Exact transparent circular center: r = 0.365 * 512 (373.76px at 2x)
    r_hole = 0.365 * w
    r_inner_brass_out = r_hole + 10.0     # Gilt brass inner lip
    r_porcelain_out = r_hole + 38.0       # Cream glazed porcelain rim (~411.8px)
    r_outer_brass_out = r_hole + 48.0     # Antique brass outer cup collar (~421.8px)
    r_saucer_out = 456.0                  # Warm turned-walnut saucer (~228px at 1x)
    r_saucer_brass_in = 445.0             # Thin brass saucer edge inlay

    rgb = np.zeros((h, w, 3), dtype=np.float32)
    alpha = np.zeros((h, w), dtype=np.float32)
    black_rgb = np.zeros((h, w, 3), dtype=np.float32)

    lathe_brush = radial_brushed_noise(x, y, cx, cy, seed=41)

    # 1) Soft saucer drop shadow (shifted bottom-right, vanishes cleanly before canvas edge)
    r_sh = np.hypot(dx - 6.0, dy - 11.0)
    saucer_sh_a = smoothstep(r_saucer_out + 24.0, r_saucer_out - 6.0, r_sh) * 0.46
    rgb, alpha = composite_over(rgb, alpha, black_rgb, saucer_sh_a)

    # 2) Warm turned-walnut saucer (annulus from cup hole out to r_saucer_out)
    saucer_mask = smoothstep(r_saucer_out + 1.5, r_saucer_out - 1.5, r)
    walnut = woodgrain_texture(h, w, WALNUT_DARK, WALNUT_MID, WALNUT_WARM, seed=42, scale_y=0.095)

    # Subtle turned saucer concavity & decorative concentric rim groove
    saucer_t = clamp01((r - r_outer_brass_out) / max(r_saucer_out - r_outer_brass_out, 1.0))
    saucer_lip_lit = -(rx * 0.62 + ry * 0.78)
    # Dish gently curves upward toward outer saucer edge
    walnut = clamp01(walnut * (0.86 + 0.22 * saucer_t + 0.14 * saucer_lip_lit * saucer_t)[..., None])
    # Lathe-turned decorative groove at r = 435px
    groove = smoothstep(4.5, 0.0, np.abs(r - 435.0))
    walnut = lerp(walnut, WALNUT_DARK * 0.62, groove * 0.72)
    # Outer dark walnut edge chamfer
    edge_dark = smoothstep(r_saucer_out - 6.0, r_saucer_out, r)
    walnut = lerp(walnut, BRONZE_DEEP, edge_dark * 0.55)
    rgb, alpha = composite_over(rgb, alpha, walnut, saucer_mask)

    # Subtle brushed-brass trim ring inlaid at saucer edge
    sb_mid = 0.5 * (r_saucer_brass_in + r_saucer_out)
    sb_hw = 0.5 * (r_saucer_out - r_saucer_brass_in)
    sb_mask = smoothstep(sb_hw + 1.2, sb_hw - 1.2, np.abs(r - sb_mid))
    sb_rel = np.clip((r - sb_mid) / max(sb_hw, 1.0), -1.0, 1.0)
    sb_prof = np.cos(sb_rel * math.pi * 0.5)
    sb_col = brass_shade(x, y, rx * sb_rel, ry * sb_rel, sb_prof, lathe_brush, w, h)
    # Thin dark socket border on inner side of saucer brass ring
    sb_seam = smoothstep(2.5, 0.0, np.abs(r - r_saucer_brass_in)) * 0.55
    rgb, alpha = composite_over(rgb, alpha, np.broadcast_to(BRONZE_DEEP, rgb.shape), sb_seam)
    rgb, alpha = composite_over(rgb, alpha, sb_col, sb_mask)

    # 3) Cast shadow of the cup onto the walnut saucer
    r_cup_sh = np.hypot(dx - 8.0, dy - 13.0)
    cup_sh_a = smoothstep(r_outer_brass_out + 22.0, r_outer_brass_out - 4.0, r_cup_sh) * saucer_mask * 0.52
    rgb, alpha = composite_over(rgb, alpha, black_rgb, cup_sh_a)

    # 4) Sculpted curved antique brass handle on the right (+X side)
    # Graceful top-down curved barista cup handle sweeping gently out from the brass collar
    # over the walnut saucer rim (extending from x = cx + 414 to cx + 488, with 24px margin for shadow)
    def cup_handle_sdf(px: np.ndarray, py: np.ndarray) -> np.ndarray:
        ldx = px - cx
        ldy = py - cy
        hx_r = ldx - (r_outer_brass_out - 10.0)  # 0 at cup mount, ~76px at outer tip
        # Subtle graceful curved ear silhouette: slight organic taper + sculpted scroll tip
        ht_loc = clamp01(hx_r / 76.0)
        # Flared collar base -> sleek curved neck -> sculpted ergonomic thumb-rest -> rounded tip
        hw = (
            26.0 * np.exp(-((ht_loc) / 0.18) ** 2)
            + 13.5
            + 5.5 * np.exp(-((ht_loc - 0.62) / 0.25) ** 2)
        )
        # Gentle vertical arch sweep so handle feels sculpted and organic
        center_curve_y = -4.0 * np.sin(ht_loc * math.pi)
        ady = np.abs(ldy - center_curve_y)

        # Smooth rounded-capsule tip centered at hx_r = 58
        tip_cx = 56.0
        tip_rx = 21.0
        tip_ry = 18.5
        tip_d = (np.hypot((hx_r - tip_cx) / tip_rx, (ldy - center_curve_y) / tip_ry) - 1.0) * 18.5
        shaft_d = np.where(
            hx_r < 0.0,
            np.hypot(hx_r, np.maximum(ady - hw, 0.0)),
            ady - hw,
        )
        d_body = np.where(hx_r > tip_cx, np.minimum(np.maximum(ady - hw, hx_r - 77.0), tip_d), shaft_d)
        # Clean join emerging from the cup outer collar
        lr = np.hypot(ldx, ldy)
        return np.maximum(d_body, r_outer_brass_out - 16.0 - lr)

    handle_sdf = cup_handle_sdf(x, y)
    # Soft cast shadow beneath handle onto walnut saucer & tabletop (stays cleanly inside 1024px)
    h_sdf_sh = cup_handle_sdf(x - 5.0, y - 9.0)
    handle_shadow_a = smoothstep(14.0, -3.0, h_sdf_sh) * 0.44
    rgb, alpha = composite_over(rgb, alpha, black_rgb, handle_shadow_a)

    handle_mask = smoothstep(1.5, -1.5, handle_sdf)
    h_gy, h_gx = np.gradient(handle_sdf)
    h_mag = np.hypot(h_gx, h_gy) + 1e-6
    h_nx = h_gx / h_mag
    h_ny = h_gy / h_mag
    h_depth = clamp01(-handle_sdf / 14.0)
    h_prof = np.sin(h_depth * math.pi * 0.5)

    hx_rel = dx - (r_outer_brass_out - 10.0)
    ht = clamp01(hx_rel / 76.0)
    center_curve_y = -4.0 * np.sin(ht * math.pi)
    cross_ny = np.clip((dy - center_curve_y) / 18.0, -1.0, 1.0)
    final_h_nx = lerp(h_nx, np.clip((hx_rel - 36.0) / 50.0, -0.45, 0.65), h_depth * 0.55)
    final_h_ny = lerp(h_ny, cross_ny, 0.65)

    lin_brush = linear_brushed_noise(h, w, seed=43, streak=12)
    handle_col = brass_shade(x, y, final_h_nx, final_h_ny, h_prof, lin_brush, w, h)

    # Fine central brushed ridge & subtle bronze recessed bevel along handle border
    groove_mask = smoothstep(2.0, 0.0, np.abs(handle_sdf + 6.5)) * smoothstep(8.0, 18.0, hx_rel)
    handle_col = lerp(handle_col, BRONZE_DEEP, groove_mask * 0.50)
    spine_spec = np.exp(-((dy - center_curve_y + 3.5) / 5.5) ** 2) * smoothstep(6.0, 20.0, hx_rel) * smoothstep(76.0, 56.0, hx_rel)
    handle_col = lerp(handle_col, BRASS_SPEC, spine_spec * 0.55)
    h_edge = smoothstep(2.8, 0.0, np.abs(handle_sdf))
    handle_col = lerp(handle_col, BRONZE_DEEP, h_edge * 0.48)

    rgb, alpha = composite_over(rgb, alpha, handle_col, handle_mask)
    # Miniature antique brass rivets on the flared handle collar
    rgb, alpha = add_rivet(rgb, alpha, x, y, cx + r_outer_brass_out + 2.0, cy - 19.0, 4.0)
    rgb, alpha = add_rivet(rgb, alpha, x, y, cx + r_outer_brass_out + 2.0, cy + 19.0, 4.0)

    # 5) Outer antique brass cup collar (r_porcelain_out .. r_outer_brass_out)
    ob_mid = 0.5 * (r_porcelain_out + r_outer_brass_out)
    ob_hw = 0.5 * (r_outer_brass_out - r_porcelain_out)
    ob_mask = smoothstep(r_outer_brass_out + 1.4, r_outer_brass_out - 1.4, r) * smoothstep(
        r_porcelain_out - 2.0, r_porcelain_out + 1.0, r
    )
    ob_rel = np.clip((r - ob_mid) / max(ob_hw, 1.0), -1.0, 1.0)
    ob_prof = np.cos(ob_rel * math.pi * 0.5)
    ob_col = brass_shade(x, y, rx * ob_rel, ry * ob_rel, ob_prof, lathe_brush, w, h)
    # Outer contour dark rim
    ob_edge = smoothstep(2.4, 0.0, np.abs(r - r_outer_brass_out))
    ob_col = lerp(ob_col, BRONZE_DEEP, ob_edge * 0.52)
    rgb, alpha = composite_over(rgb, alpha, ob_col, ob_mask)

    # 6) Glazed cream porcelain cup rim (r_inner_brass_out .. r_porcelain_out)
    porc_mid = 0.5 * (r_inner_brass_out + r_porcelain_out)
    porc_hw = 0.5 * (r_porcelain_out - r_inner_brass_out)
    porc_mask = smoothstep(r_porcelain_out + 1.2, r_porcelain_out - 1.2, r) * smoothstep(
        r_inner_brass_out - 1.5, r_inner_brass_out + 1.0, r
    )
    porc_rel = np.clip((r - porc_mid) / max(porc_hw, 1.0), -1.0, 1.0)
    # Domed porcelain lip normal
    porc_nz = np.sqrt(np.maximum(0.05, 1.0 - (porc_rel * 0.88) ** 2))
    porc_nx = rx * porc_rel * 0.88
    porc_ny = ry * porc_rel * 0.88

    # Top-left warm lighting on smooth glazed ceramic
    p_ndotl = clamp01(-0.56 * porc_nx - 0.64 * porc_ny + 0.52 * porc_nz)
    # Global top-left to bottom-right glaze gradient around the cup ring
    ring_lit = clamp01(0.55 - 0.42 * (rx * 0.65 + ry * 0.76))
    p_val = clamp01(0.28 + 0.44 * p_ndotl + 0.34 * ring_lit)

    porc_col = lerp(PORCELAIN_SHADOW, PORCELAIN_MID, smoothstep(0.05, 0.52, p_val))
    porc_col = lerp(porc_col, PORCELAIN_LIGHT, smoothstep(0.48, 0.88, p_val))

    # Crisp glazed ceramic specular streak on top-left arc
    p_spec = np.power(clamp01(-0.48 * porc_nx - 0.56 * porc_ny + 0.68 * porc_nz), 14.0)
    top_left_arc = smoothstep(-0.1, 0.85, -(rx * 0.65 + ry * 0.76))
    porc_col = lerp(porc_col, PORCELAIN_SPEC, clamp01(p_spec * (0.45 + 0.55 * top_left_arc)))

    # Delicate inlaid antique gold pinstripe along outer third of porcelain rim
    gold_r = r_porcelain_out - 7.5
    gold_line = smoothstep(2.6, 0.5, np.abs(r - gold_r))
    gold_col = brass_shade(x, y, rx * 0.25, ry * 0.25, np.ones_like(r) * 0.85, lathe_brush, w, h)
    porc_col = lerp(porc_col, gold_col, gold_line * 0.88)

    # Subtle seam shadows against brass trims
    outer_seam = smoothstep(3.0, 0.0, np.abs(r - r_porcelain_out))
    inner_seam = smoothstep(3.0, 0.0, np.abs(r - r_inner_brass_out))
    porc_col = lerp(porc_col, BRONZE_DEEP, np.maximum(outer_seam, inner_seam) * 0.42)

    rgb, alpha = composite_over(rgb, alpha, porc_col, porc_mask)

    # 7) Inner gilded antique brass rim lip (r_hole .. r_inner_brass_out)
    ib_mid = 0.5 * (r_hole + r_inner_brass_out)
    ib_hw = 0.5 * (r_inner_brass_out - r_hole)
    ib_mask = smoothstep(r_inner_brass_out + 1.2, r_inner_brass_out - 1.2, r) * smoothstep(
        r_hole - 0.6, r_hole + 1.4, r
    )
    ib_rel = np.clip((r - ib_mid) / max(ib_hw, 1.0), -1.0, 1.0)
    ib_prof = np.cos(ib_rel * math.pi * 0.5)
    ib_col = brass_shade(x, y, rx * ib_rel, ry * ib_rel, ib_prof, lathe_brush, w, h)
    # Warm darkened lip bevel sloping down into the espresso cup interior
    inner_bevel_dark = smoothstep(r_hole + 5.0, r_hole, r)
    ib_col = lerp(ib_col, BRONZE_DEEP, inner_bevel_dark * 0.68)
    rgb, alpha = composite_over(rgb, alpha, ib_col, ib_mask)

    # 8) Guarantee crystal-clear transparent circular center (r <= 0.365 * 512)
    center_cutout = smoothstep(r_hole - 0.6, r_hole + 1.4, r)
    alpha *= center_cutout

    img = to_pil_downsampled(rgb, alpha, tw, th)
    # Eliminate any sub-1% Lanczos filter ringing inside the transparent circular center
    arr = np.asarray(img, dtype=np.uint8).copy()
    tx, ty = make_grid(tw, th)
    tr = np.hypot(tx - tw * 0.5, ty - th * 0.5)
    inner_clear = tr <= (0.365 * tw - 0.5)
    arr[inner_clear] = 0
    return Image.fromarray(arr, mode="RGBA")


# ---------------------------------------------------------------------------
# 2. Ornate Antique Brass 3-Notch Grinder Selector Dial (256x256)
# ---------------------------------------------------------------------------

def gen_ui_grind_dial() -> Image.Image:
    tw, th, ss = 256, 256, 2
    w, h = tw * ss, th * ss
    x, y = make_grid(w, h)
    cx, cy = w * 0.5, h * 0.5

    dx = x - cx
    dy = y - cy
    r = np.hypot(dx, dy)
    safe_r = np.maximum(r, 1e-5)
    rx = dx / safe_r
    ry = dy / safe_r
    # Angle clockwise from 12 o'clock (top = 0, right = +pi/2, left = -pi/2)
    theta = np.arctan2(dx, -dy)

    r_outer = 234.0
    r_ridge_mid = 207.0
    r_groove = 188.0
    r_bezel_in = 156.0
    r_walnut_inlay = 134.0

    rgb = np.zeros((h, w, 3), dtype=np.float32)
    alpha = np.zeros((h, w), dtype=np.float32)
    black_rgb = np.zeros((h, w, 3), dtype=np.float32)

    lathe_brush = radial_brushed_noise(x, y, cx, cy, seed=61)

    # 1) Soft drop shadow under bezel
    r_sh = np.hypot(dx - 4.0, dy - 7.0)
    sh_a = smoothstep(r_outer + 18.0, r_outer - 8.0, r_sh) * 0.50
    rgb, alpha = composite_over(rgb, alpha, black_rgb, sh_a)

    # 2) Sculpted outer brass bezel ring with 3 crisp outer selector notch detents
    notch_angles = (-math.radians(54.0), 0.0, math.radians(54.0))
    # Compute subtle machined semicircular notch scallops at the 3 grind settings
    outer_r_eff = np.full_like(r, r_outer)
    for ang in notch_angles:
        nx_c = cx + math.sin(ang) * (r_outer + 5.0)
        ny_c = cy - math.cos(ang) * (r_outer + 5.0)
        d_notch = np.hypot(x - nx_c, y - ny_c)
        # Carve a crisp 11px-radius detent scallop into outer rim edge
        indent = smoothstep(14.0, 0.0, d_notch) * 8.5
        outer_r_eff = np.minimum(outer_r_eff, r_outer - indent)

    bezel_sdf = r - outer_r_eff
    bezel_mask = smoothstep(1.5, -1.5, bezel_sdf)

    # Multi-stepped concentric brushed brass profile across r_bezel_in .. r_outer
    t_bezel = clamp01((r - r_bezel_in) / max(r_outer - r_bezel_in, 1.0))
    # Outer crown slope + inner collar slope separated by decorative groove at r_groove
    outer_crown = np.sin(clamp01((r - r_groove) / max(r_outer - r_groove, 1.0)) * math.pi)
    inner_collar = np.sin(clamp01((r - r_bezel_in) / max(r_groove - r_bezel_in, 1.0)) * math.pi)
    bezel_prof = np.where(r >= r_groove, outer_crown, inner_collar * 0.85)

    # Radial normal slope from bevel profile
    radial_slope = np.where(
        r >= r_groove,
        np.clip((r - r_ridge_mid) / 22.0, -1.0, 1.0),
        np.clip((r - 0.5 * (r_bezel_in + r_groove)) / 18.0, -1.0, 1.0),
    )
    # Include outer detent edge normal perturbation so notches catch real metallic light!
    b_gy, b_gx = np.gradient(bezel_sdf)
    b_mag = np.hypot(b_gx, b_gy) + 1e-6
    edge_blend = smoothstep(14.0, 2.0, -bezel_sdf)
    bnx = lerp(rx * radial_slope, b_gx / b_mag, edge_blend * 0.85)
    bny = lerp(ry * radial_slope, b_gy / b_mag, edge_blend * 0.85)

    bezel_col = brass_shade(x, y, bnx, bny, bezel_prof, lathe_brush, w, h)

    # Engraved concentric bronze grooves
    g_main = smoothstep(3.2, 0.0, np.abs(r - r_groove))
    g_outer = smoothstep(2.6, 0.0, np.abs(bezel_sdf + 2.0))
    g_inner_lip = smoothstep(3.0, 0.0, np.abs(r - r_bezel_in))
    bezel_col = lerp(bezel_col, BRONZE_DEEP, clamp01(g_main * 0.72 + g_outer * 0.55 + g_inner_lip * 0.75))

    # Fine engraved secondary graduation ticks symmetrically around 0 deg (-63 to +63, step 9)
    for deg in (-63, -45, -36, -27, -18, -9, 9, 18, 27, 36, 45, 63):
        rad = math.radians(deg)
        ax = cx + math.sin(rad) * (r_bezel_in + 8.0)
        ay = cy - math.cos(rad) * (r_bezel_in + 8.0)
        bx = cx + math.sin(rad) * (r_groove - 6.0)
        by = cy - math.cos(rad) * (r_groove - 6.0)
        d_tick = sd_segment(x, y, ax, ay, bx, by)
        tick_a = smoothstep(2.2, 0.6, d_tick) * 0.68
        bezel_col = lerp(bezel_col, BRONZE_DEEP, tick_a)

    # Bold engraved major notch pointers at Coarse (-54°), Medium (0°), Fine (+54°)
    for ang in notch_angles:
        ax = cx + math.sin(ang) * (r_bezel_in + 4.0)
        ay = cy - math.cos(ang) * (r_bezel_in + 4.0)
        bx = cx + math.sin(ang) * (r_groove - 2.0)
        by = cy - math.cos(ang) * (r_groove - 2.0)
        d_maj = sd_segment(x, y, ax, ay, bx, by)
        # Dark bronze recessed bar + thin gold highlight bevel
        bezel_col = lerp(bezel_col, BRONZE_DEEP, smoothstep(4.2, 1.5, d_maj) * 0.90)
        bezel_col = lerp(bezel_col, BRASS_SPEC, smoothstep(2.0, 0.0, np.abs(d_maj - 4.0)) * 0.35)

    rgb, alpha = composite_over(rgb, alpha, bezel_col, bezel_mask)

    # Cream-enamel inlaid detent pips seated in brass sockets at the 3 notch positions
    for ang in notch_angles:
        px = cx + math.sin(ang) * 207.0
        py = cy - math.cos(ang) * 207.0
        d_pip = np.hypot(x - px, y - py)
        # Dark socket ring
        rgb, alpha = composite_over(rgb, alpha, np.broadcast_to(BRONZE_DEEP, rgb.shape), smoothstep(10.5, 7.2, d_pip) * 0.80)
        # Warm cream enamel dome pip
        pip_a = smoothstep(7.2, 5.6, d_pip)
        pip_rn = clamp01(d_pip / 6.5)
        pip_nz = np.sqrt(np.maximum(0.0, 1.0 - pip_rn * pip_rn))
        pip_lit = clamp01(0.45 - 0.35 * ((x - px) / 6.5) - 0.40 * ((y - py) / 6.5) + 0.55 * pip_nz)
        pip_col = lerp(BRASS_WARM, CREAM_PIP, smoothstep(0.15, 0.85, pip_lit))
        rgb, alpha = composite_over(rgb, alpha, pip_col, pip_a)

    # 3 antique brass structural rivets on the lower bezel arc
    for deg in (-126.0, 180.0, 126.0):
        rad = math.radians(deg)
        rv_x = cx + math.sin(rad) * 209.0
        rv_y = cy - math.cos(rad) * 209.0
        rgb, alpha = add_rivet(rgb, alpha, x, y, rv_x, rv_y, 7.5)

    # 3) Warm dark-walnut circular center recess (r <= r_bezel_in)
    recess_mask = smoothstep(r_bezel_in + 1.2, r_bezel_in - 1.2, r)
    walnut = woodgrain_texture(h, w, WALNUT_DARK, WALNUT_MID, WALNUT_WARM, seed=62, scale_y=0.14)

    # Deep concave dish shading: warm top-left subtle highlight, deep bezel shadow along top-left inner wall
    r_inner_sh = np.hypot(dx + 7.0, dy + 9.0)
    wall_ao = smoothstep(r_bezel_in - 26.0, r_bezel_in, r) * 0.62
    cast_bezel_sh = smoothstep(r_bezel_in - 32.0, r_bezel_in - 2.0, r_inner_sh) * 0.45
    walnut = lerp(walnut, WALNUT_DARK * 0.40, clamp01(wall_ao + cast_bezel_sh))

    # Subtle warm ambient center glow so the recessed wood feels inviting & readable
    center_glow = np.exp(-((r / (r_bezel_in * 0.72)) ** 2)) * 0.14
    walnut = clamp01(walnut + np.array([0.36, 0.22, 0.11], dtype=np.float32) * center_glow[..., None])

    # Delicate inlaid brass hairline ring inside the walnut recess
    inlay_a = smoothstep(2.4, 0.4, np.abs(r - r_walnut_inlay)) * 0.72
    inlay_col = brass_shade(x, y, rx * 0.2, ry * 0.2, np.ones_like(r) * 0.75, lathe_brush, w, h)
    walnut = lerp(walnut, inlay_col, inlay_a)

    # Tiny recessed center pivot pin socket (subtle decorative center dot)
    center_ring = smoothstep(14.0, 11.5, r) * smoothstep(7.5, 9.5, r) * 0.48
    walnut = lerp(walnut, BRASS_MID, center_ring)

    rgb, alpha = composite_over(rgb, alpha, walnut, recess_mask)

    # Crisp dark bronze inner lip edge where brass meets walnut recess
    lip_shadow = smoothstep(3.5, 0.0, np.abs(r - r_bezel_in)) * 0.68
    rgb, alpha = composite_over(rgb, alpha, np.broadcast_to(BRONZE_DEEP, rgb.shape), lip_shadow)

    return to_pil_downsampled(rgb, alpha, tw, th)


# ---------------------------------------------------------------------------
# 3. Ornate Antique Brass & Mahogany Cafe Serving Tray (256x160)
# ---------------------------------------------------------------------------

def gen_ui_combo_tray() -> Image.Image:
    tw, th, ss = 256, 160, 2
    w, h = tw * ss, th * ss
    x, y = make_grid(w, h)
    cx, cy = w * 0.5, h * 0.5

    rgb = np.zeros((h, w, 3), dtype=np.float32)
    alpha = np.zeros((h, w), dtype=np.float32)
    black_rgb = np.zeros((h, w, 3), dtype=np.float32)

    lin_brush = linear_brushed_noise(h, w, seed=81, streak=16)

    # Tray geometry (at 2x: 512x320)
    tray_hx = 186.0
    tray_hy = 122.0
    tray_r = 46.0
    rim_w = 22.0

    # Curved brass side handles geometry (symmetric left & right)
    def handles_sdf(px: np.ndarray, py: np.ndarray) -> np.ndarray:
        # Left handle loop: rounded-box ring centered at x = cx - tray_hx + 8, protruding left to ~x=24
        l_cx = cx - tray_hx + 8.0
        r_cx = cx + tray_hx - 8.0
        loop_hx = 48.0
        loop_hy = 56.0
        loop_r = 34.0
        tube_half = 8.5

        d_left_ring = np.abs(sd_rounded_box(px, py, l_cx, cy, loop_hx, loop_hy, loop_r)) - tube_half
        d_right_ring = np.abs(sd_rounded_box(px, py, r_cx, cy, loop_hx, loop_hy, loop_r)) - tube_half

        # Keep only the exterior loops outside the tray inner deck
        tray_clip = sd_rounded_box(px, py, cx, cy, tray_hx - 8.0, tray_hy - 8.0, tray_r - 6.0)
        d_left = np.maximum(d_left_ring, -tray_clip)
        d_right = np.maximum(d_right_ring, -tray_clip)

        # Small flared brass mounting ferrules where handles join the tray rim
        mounts = np.full_like(px, 1e6)
        for sx in (-1.0, 1.0):
            mx = cx + sx * (tray_hx + 3.0)
            for sy in (-1.0, 1.0):
                my = cy + sy * loop_hy
                d_m = sd_rounded_box(px, py, mx, my, 12.0, 13.5, 6.0)
                mounts = np.minimum(mounts, d_m)

        return np.minimum(np.minimum(d_left, d_right), mounts)

    sdf_tray = sd_rounded_box(x, y, cx, cy, tray_hx, tray_hy, tray_r)
    sdf_deck = sd_rounded_box(x, y, cx, cy, tray_hx - rim_w, tray_hy - rim_w, max(12.0, tray_r - rim_w * 0.72))
    sdf_handles = handles_sdf(x, y)

    # 1) Unified soft drop shadow beneath tray + handles
    sdf_sh_tray = sd_rounded_box(x - 4.0, y - 9.0, cx, cy, tray_hx + 2.0, tray_hy + 2.0, tray_r + 2.0)
    sdf_sh_handles = handles_sdf(x - 4.0, y - 9.0)
    sdf_sh = np.minimum(sdf_sh_tray, sdf_sh_handles)
    sh_a = smoothstep(18.0, -4.0, sdf_sh) * 0.46
    rgb, alpha = composite_over(rgb, alpha, black_rgb, sh_a)

    # 2) Sculpted curved antique brass side handles
    h_mask = smoothstep(1.5, -1.5, sdf_handles)
    h_gy, h_gx = np.gradient(sdf_handles)
    h_mag = np.hypot(h_gx, h_gy) + 1e-6
    h_nx = h_gx / h_mag
    h_ny = h_gy / h_mag
    h_depth = clamp01(-sdf_handles / 8.5)
    h_prof = np.sin(h_depth * math.pi * 0.5)
    h_col = brass_shade(x, y, h_nx, h_ny, h_prof, lin_brush, w, h)
    # Crisp bronze contour around handle tubes
    h_outline = smoothstep(2.4, 0.0, np.abs(sdf_handles))
    h_col = lerp(h_col, BRONZE_DEEP, h_outline * 0.54)
    rgb, alpha = composite_over(rgb, alpha, h_col, h_mask)

    # 3) Raised sculpted antique brass gallery rim
    rim_mask = smoothstep(1.5, -1.5, sdf_tray)
    t_gy, t_gx = np.gradient(sdf_tray)
    t_mag = np.hypot(t_gx, t_gy) + 1e-6
    t_nx = t_gx / t_mag
    t_ny = t_gy / t_mag

    # Convex tubular rim ridge between sdf_tray (0) and sdf_deck (0)
    rim_t = clamp01(-sdf_tray / max(rim_w, 1.0))  # 0 at outer rim edge, 1 at inner deck edge
    rim_rel = (rim_t - 0.5) * 2.0                # -1 outer -> 0 crest -> +1 inner
    rim_prof = np.cos(np.clip(rim_rel, -1.0, 1.0) * math.pi * 0.5)
    rim_col = brass_shade(x, y, t_nx * (-rim_rel), t_ny * (-rim_rel), rim_prof, lin_brush, w, h)

    # Decorative engraved gallery molding groove along outer third of brass rim
    rim_groove = smoothstep(2.4, 0.0, np.abs(sdf_tray + 6.5))
    rim_outer_edge = smoothstep(2.5, 0.0, np.abs(sdf_tray))
    rim_col = lerp(rim_col, BRONZE_DEEP, clamp01(rim_groove * 0.62 + rim_outer_edge * 0.58))
    rgb, alpha = composite_over(rgb, alpha, rim_col, rim_mask)

    # 4) Rich mahogany serving tray deck inside the brass rim
    deck_mask = smoothstep(1.4, -1.4, sdf_deck)
    mahogany = woodgrain_texture(h, w, MAHOGANY_DARK, MAHOGANY_MID, MAHOGANY_WARM, seed=82, scale_y=0.14)

    # Cast inner shadow from raised brass gallery wall (stronger on top & left inner edges)
    inner_ao = smoothstep(22.0, 0.0, -sdf_deck) * 0.56
    sdf_deck_sh = sd_rounded_box(x - 6.0, y - 8.0, cx, cy, tray_hx - rim_w, tray_hy - rim_w, max(12.0, tray_r - rim_w * 0.72))
    wall_cast = smoothstep(18.0, -2.0, -sdf_deck_sh) * 0.34
    mahogany = lerp(mahogany, MAHOGANY_DARK * 0.42, clamp01(inner_ao + wall_cast))

    # Satin varnish diagonal warm sheen across the polished mahogany deck
    u = x / w
    v = y / h
    varnish = np.exp(-(((u - 0.42) * 1.4 + (v - 0.36) * 1.1) ** 2) / 0.14) * 0.12
    mahogany = clamp01(mahogany + np.array([0.34, 0.20, 0.10], dtype=np.float32) * varnish[..., None])

    # Delicate inlaid antique gold pinstripe rectangle inside mahogany deck
    inlay_line = smoothstep(2.6, 0.4, np.abs(sdf_deck + 14.0))
    inlay_col = brass_shade(x, y, t_nx * 0.25, t_ny * 0.25, np.ones_like(sdf_deck) * 0.80, lin_brush, w, h)
    mahogany = lerp(mahogany, inlay_col, inlay_line * 0.78)

    # Tiny ornamental brass corner diamonds inside the gold inlay
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            dcx = cx + sx * (tray_hx - rim_w - 28.0)
            dcy = cy + sy * (tray_hy - rim_w - 24.0)
            diamond = np.abs(x - dcx) + np.abs(y - dcy)
            d_mask = smoothstep(6.2, 4.2, diamond)
            mahogany = lerp(mahogany, BRASS_WARM, d_mask * 0.82)

    rgb, alpha = composite_over(rgb, alpha, mahogany, deck_mask)

    # Crisp inner dark bronze seam between raised rim and mahogany deck
    deck_seam = smoothstep(3.0, 0.0, np.abs(sdf_deck)) * 0.65
    rgb, alpha = composite_over(rgb, alpha, np.broadcast_to(BRONZE_DEEP, rgb.shape), deck_seam)

    # Small antique brass rivets on the 4 handle mounting ferrules
    for sx in (-1.0, 1.0):
        rx_pos = cx + sx * (tray_hx - 10.5)
        for sy in (-1.0, 1.0):
            ry_pos = cy + sy * 56.0
            rgb, alpha = add_rivet(rgb, alpha, x, y, rx_pos, ry_pos, 4.8)

    return to_pil_downsampled(rgb, alpha, tw, th)


# ---------------------------------------------------------------------------
# Main Entrypoint
# ---------------------------------------------------------------------------

def main() -> None:
    targets = [
        ("ui_latte_cup_topdown.png", gen_ui_latte_cup_topdown),
        ("ui_grind_dial.png", gen_ui_grind_dial),
        ("ui_combo_tray.png", gen_ui_combo_tray),
    ]

    for filename, fn in targets:
        out_path = BRASS_DIR / filename
        img = fn()
        save_png(img, out_path)
        print(f"[OK] Generated {out_path.relative_to(REPO_ROOT)} ({img.size[0]}x{img.size[1]} {img.mode})")


if __name__ == "__main__":
    main()
