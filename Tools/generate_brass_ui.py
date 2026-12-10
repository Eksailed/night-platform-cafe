#!/usr/bin/env python3
"""
Night Platform Cafe — Vintage Railway Brass & Warm Wood UI Sprite Kit Generator
===============================================================================
Generates 2x/4x super-sampled, anti-aliased, transparent RGBA PNG UI sprites
and vintage icons matching Option 1 ("Vintage Railway Brass & Warm Wood").

Outputs:
  - Assets/_Project/Art/UI/Brass/*.png  (17 core 9-slice & mechanical UI sprites)
  - Assets/_Project/Art/UI/Icons/*.png  (32 vintage HUD, action & ingredient icons)

Usage:
  python Tools/generate_brass_ui.py
"""

from __future__ import annotations

import math
import os
import sys
from pathlib import Path
from typing import Callable, Iterable, Tuple

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageChops


# ---------------------------------------------------------------------------
# Paths & Output Directories
# ---------------------------------------------------------------------------

REPO_ROOT = Path(__file__).resolve().parent.parent
BRASS_DIR = REPO_ROOT / "Assets" / "_Project" / "Art" / "UI" / "Brass"
ICONS_DIR = REPO_ROOT / "Assets" / "_Project" / "Art" / "UI" / "Icons"


# ---------------------------------------------------------------------------
# Color Palette ("Vintage Railway Brass & Warm Wood")
# ---------------------------------------------------------------------------

def hex_rgb(h: str) -> Tuple[float, float, float]:
    h = h.lstrip("#")
    return (int(h[0:2], 16) / 255.0, int(h[2:4], 16) / 255.0, int(h[4:6], 16) / 255.0)


def hex_rgba255(h: str, a: int = 255) -> Tuple[int, int, int, int]:
    h = h.lstrip("#")
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), a)


# Brass tones
BRASS_DARK = np.array(hex_rgb("#4A3214"), dtype=np.float32)
BRASS_MID = np.array(hex_rgb("#A67C37"), dtype=np.float32)
BRASS_WARM = np.array(hex_rgb("#CFA456"), dtype=np.float32)
BRASS_SPEC = np.array(hex_rgb("#F7E4A6"), dtype=np.float32)
BRONZE_DEEP = np.array(hex_rgb("#2C1B0D"), dtype=np.float32)

# Wood tones
MAHOGANY_DARK = np.array(hex_rgb("#1E1512"), dtype=np.float32)
MAHOGANY_MID = np.array(hex_rgb("#3A2117"), dtype=np.float32)
MAHOGANY_WARM = np.array(hex_rgb("#543120"), dtype=np.float32)
OAK_DARK = np.array(hex_rgb("#2E1C12"), dtype=np.float32)
OAK_MID = np.array(hex_rgb("#5A3823"), dtype=np.float32)
OAK_WARM = np.array(hex_rgb("#7C4E30"), dtype=np.float32)

# Parchment tones
CREAM_LIGHT = np.array(hex_rgb("#F4E6C8"), dtype=np.float32)
CREAM_MID = np.array(hex_rgb("#E8D4AE"), dtype=np.float32)
CREAM_DARK = np.array(hex_rgb("#CFAF7E"), dtype=np.float32)
SEPIA_INK = np.array(hex_rgb("#4B3220"), dtype=np.float32)


# ---------------------------------------------------------------------------
# Vectorized Math, SDF & Procedural Texture Primitives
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
        if (isinstance(a, np.ndarray) and a.ndim in (1, 3)) or (isinstance(b, np.ndarray) and b.ndim in (1, 3)):
            t = t[..., None]
    return a * (1.0 - t) + b * t


def make_grid(w: int, h: int) -> Tuple[np.ndarray, np.ndarray]:
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    return x + 0.5, y + 0.5


def sd_rounded_box(
    x: np.ndarray, y: np.ndarray, cx: float, cy: float, hx: float, hy: float, r: float
) -> np.ndarray:
    """Signed distance to rounded box centered at (cx, cy) with half-sizes (hx, hy) and radius r."""
    r = min(r, hx, hy)
    qx = np.abs(x - cx) - (hx - r)
    qy = np.abs(y - cy) - (hy - r)
    outside = np.hypot(np.maximum(qx, 0.0), np.maximum(qy, 0.0))
    inside = np.minimum(np.maximum(qx, qy), 0.0)
    return outside + inside - r


def sd_circle(x: np.ndarray, y: np.ndarray, cx: float, cy: float, r: float) -> np.ndarray:
    return np.hypot(x - cx, y - cy) - r


def sdf_normal(sdf: np.ndarray) -> Tuple[np.ndarray, np.ndarray]:
    gy, gx = np.gradient(sdf)
    mag = np.hypot(gx, gy) + 1e-6
    return gx / mag, gy / mag


def _blur_1d_axis(arr: np.ndarray, radius: int, axis: int) -> np.ndarray:
    if radius <= 0:
        return arr
    kernel = np.ones(radius * 2 + 1, dtype=np.float32)
    kernel /= kernel.sum()
    return np.apply_along_axis(lambda m: np.convolve(m, kernel, mode="same"), axis, arr)


def brushed_noise(h: int, w: int, seed: int = 1, streak: int = 18) -> np.ndarray:
    """Anisotropic brushed-metal micro-streaks in [-1, 1]."""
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
    scale_y: float = 0.14,
) -> np.ndarray:
    """Rich procedural mahogany/oak woodgrain RGB float32 array (H, W, 3)."""
    x, y = make_grid(w, h)
    rng = np.random.default_rng(seed)

    # Low-frequency warp so horizontal 9-slicing stays calm and natural
    warp = (
        np.sin(x * 0.012 + seed) * 2.2
        + np.sin(x * 0.031 + y * 0.015 + seed * 1.7) * 1.1
    )
    rings = np.sin((y + warp) * scale_y) * 0.5 + 0.5
    rings2 = np.sin((y * 1.9 - warp * 0.7) * scale_y + 1.4) * 0.5 + 0.5
    grain = 0.65 * (rings ** 1.4) + 0.35 * rings2

    # Fine horizontal wood fibers
    fibers = rng.standard_normal((h, w)).astype(np.float32)
    fibers = _blur_1d_axis(fibers, 12, axis=1)
    fibers = np.clip(fibers / (float(np.std(fibers)) * 2.4 + 1e-6), -1.0, 1.0)

    t = clamp01(grain * 0.78 + fibers * 0.18 + 0.10)
    col = lerp(c_dark, c_mid, smoothstep(0.0, 0.55, t))
    col = lerp(col, c_warm, smoothstep(0.55, 1.0, t))

    # Subtle vertical tone warmth
    vy = y / max(h, 1)
    col *= (1.06 - 0.14 * vy)[..., None]
    return clamp01(col)


def parchment_texture(
    h: int,
    w: int,
    c_light: np.ndarray = CREAM_LIGHT,
    c_mid: np.ndarray = CREAM_MID,
    c_dark: np.ndarray = CREAM_DARK,
    seed: int = 23,
) -> np.ndarray:
    """Warm vintage railway parchment with subtle paper grain and aged edges."""
    x, y = make_grid(w, h)
    rng = np.random.default_rng(seed)

    # Multi-scale paper fiber speckles
    fine = rng.standard_normal((h, w)).astype(np.float32)
    fine = np.clip(fine * 0.018, -0.045, 0.045)

    # Soft mottled tea-stained paper variation
    small = rng.uniform(0.0, 1.0, (max(4, h // 24), max(4, w // 24))).astype(np.float32)
    mottle_img = Image.fromarray((small * 255).astype(np.uint8), mode="L").resize(
        (w, h), Image.Resampling.BICUBIC
    )
    mottle = (np.asarray(mottle_img, dtype=np.float32) / 255.0 - 0.5) * 0.14

    # Gentle horizontal laid-paper lines
    laid = np.sin(y * 0.65) * 0.008

    # Gentle top-to-bottom warmth gradient
    vy = y / max(h, 1)
    col = lerp(c_light, c_mid, clamp01(vy * 0.72 + 0.12 + mottle))
    # Subtle edge darkening toward c_dark
    nx = (x / max(w, 1) - 0.5) * 2.0
    ny = (y / max(h, 1) - 0.5) * 2.0
    edge = smoothstep(0.55, 1.15, np.maximum(np.abs(nx), np.abs(ny)))
    col = lerp(col, c_dark, edge * 0.28)
    col += (fine + laid)[..., None]
    return clamp01(col)


def brass_surface(
    h: int,
    w: int,
    nx: np.ndarray,
    ny: np.ndarray,
    bevel_profile: np.ndarray,
    seed: int = 11,
) -> np.ndarray:
    """
    Physically-inspired brushed brass shader.
    nx, ny: unit surface normals along the bevel.
    bevel_profile: 0 at outer/inner edges, 1 at ridge crest.
    """
    x, y = make_grid(w, h)
    u = x / max(w, 1)
    v = y / max(h, 1)

    # Directional anisotropic sheen across the frame (warm top-left light)
    diag = np.sin((u * 1.35 + v * 0.85) * math.pi) * 0.5 + 0.5
    sheen = 0.35 + 0.45 * diag + 0.20 * (1.0 - v)

    # Normal-based bevel illumination (light from top-left (-0.65, -0.76))
    ndotl = -(nx * 0.62 + ny * 0.78)
    bevel_lit = clamp01(0.52 + ndotl * 0.48)

    # Anisotropic horizontal brush lines
    brush = brushed_noise(h, w, seed=seed, streak=max(8, w // 32))

    val = clamp01(0.28 + 0.44 * bevel_lit + 0.22 * sheen + 0.14 * bevel_profile + 0.055 * brush)

    col = lerp(BRASS_DARK, BRASS_MID, smoothstep(0.05, 0.48, val))
    col = lerp(col, BRASS_WARM, smoothstep(0.42, 0.78, val))
    col = lerp(col, BRASS_SPEC, smoothstep(0.76, 0.99, val) * 0.88)

    # Sharp metallic specular catch on top-left bevel slopes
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

    # Recessed dark ring around rivet
    ring_a = smoothstep(radius * 1.48, radius * 1.10, dist) * 0.62
    ring_rgb = np.broadcast_to(BRONZE_DEEP, rgb.shape)
    rgb, alpha = composite_over(rgb, alpha, ring_rgb, ring_a)

    # Rivet dome
    dome_a = smoothstep(radius + 1.0, radius - 0.8, dist)
    r_norm = clamp01(dist / max(radius, 1e-5))
    nz = np.sqrt(np.maximum(0.0, 1.0 - r_norm * r_norm))
    nx = dx / max(radius, 1e-5)
    ny = dy / max(radius, 1e-5)
    # Light from top-left-front
    ndotl = clamp01(-0.48 * nx - 0.56 * ny + 0.68 * nz)
    spec = np.power(clamp01(-0.42 * nx - 0.52 * ny + 0.74 * nz), 10.0)

    r_col = lerp(BRASS_DARK, BRASS_WARM, smoothstep(0.12, 0.82, ndotl))
    r_col = lerp(r_col, BRASS_SPEC, clamp01(spec * 0.95))
    rgb, alpha = composite_over(rgb, alpha, r_col, dome_a)
    return rgb, alpha


def to_pil_downsampled(rgb: np.ndarray, alpha: np.ndarray, target_w: int, target_h: int) -> Image.Image:
    rgba = np.empty((rgb.shape[0], rgb.shape[1], 4), dtype=np.uint8)
    rgba[..., :3] = np.clip(rgb * 255.0 + 0.5, 0, 255).astype(np.uint8)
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
# PART 1: Core 9-Slice & Mechanical Brass UI Sprites (2x / 4x Supersampled)
# ---------------------------------------------------------------------------

def gen_ui_wood_header() -> Image.Image:
    """512x128, 9-slice border 24,24,24,24: dark mahogany header + brushed-brass bottom molding rail + rivets."""
    tw, th, ss = 512, 128, 2
    w, h = tw * ss, th * ss
    x, y = make_grid(w, h)

    rgb = np.zeros((h, w, 3), dtype=np.float32)
    alpha = np.zeros((h, w), dtype=np.float32)

    # Subtle drop shadow beneath the brass bottom rail
    shadow_a = smoothstep(h - 1.0, h - 14.0, y) * smoothstep(h - 32.0, h - 18.0, y) * 0.55
    rgb, alpha = composite_over(rgb, alpha, np.zeros_like(rgb), shadow_a)

    # Main mahogany wood slab occupies y = [0 .. h - 12]
    body_bottom = h - 12.0
    wood_mask = smoothstep(body_bottom + 1.0, body_bottom - 1.0, y)
    wood = woodgrain_texture(h, w, MAHOGANY_DARK, MAHOGANY_MID, MAHOGANY_WARM, seed=101, scale_y=0.11)

    # Recessed inner bevel on wood panel (top shadow, left/right subtle dark groove, inner lower highlight)
    top_trim = smoothstep(14.0, 2.0, y)
    wood = lerp(wood, BRONZE_DEEP, top_trim * 0.55)
    # Subtle gold hairline inset along top (y=14..17)
    hairline = smoothstep(3.0, 0.0, np.abs(y - 16.0)) * smoothstep(24.0, 34.0, x) * smoothstep(w - 24.0, w - 34.0, x)
    wood = lerp(wood, BRASS_MID, hairline * 0.42)

    # Side dark recessed bevel within 24px border (48px at 2x)
    side_dist = np.minimum(x, w - x)
    side_bevel = smoothstep(18.0, 0.0, side_dist)
    wood = lerp(wood, MAHOGANY_DARK * 0.55, side_bevel * 0.7)

    # Subtle warm gas-lamp glow across center
    glow = np.exp(-((y - body_bottom * 0.46) / (h * 0.38)) ** 2) * 0.12
    wood = clamp01(wood + np.array([0.35, 0.22, 0.10], dtype=np.float32) * glow[..., None])
    rgb, alpha = composite_over(rgb, alpha, wood, wood_mask)

    # Brushed-brass bottom molding rail: y = [h - 36 .. h - 10]
    rail_top = h - 36.0
    rail_bot = h - 10.0
    rail_cy = 0.5 * (rail_top + rail_bot)
    rail_hy = 0.5 * (rail_bot - rail_top)
    rail_sdf = np.abs(y - rail_cy) - rail_hy
    rail_mask = smoothstep(1.2, -1.2, rail_sdf)

    # Moulded cylindrical bevel profile on the brass rail
    rel_y = (y - rail_cy) / rail_hy  # -1 (top) to +1 (bottom)
    # Stepped double molding ridge
    ridge = np.cos(clamp01((np.abs(rel_y)) * 0.95) * math.pi * 0.5)
    ny = np.clip(rel_y * 1.15, -1.0, 1.0)
    nx = np.zeros_like(ny)
    rail_brass = brass_surface(h, w, nx, ny, ridge, seed=102)
    # Thin dark engraved groove along middle-lower rail
    groove = smoothstep(2.2, 0.0, np.abs(y - (rail_top + 7.0)))
    rail_brass = lerp(rail_brass, BRONZE_DEEP, groove * 0.65)

    # Drop shadow cast onto wood right above rail
    rail_shadow = smoothstep(rail_top - 10.0, rail_top, y) * smoothstep(rail_top + 2.0, rail_top - 1.0, y) * 0.55
    rgb, alpha = composite_over(rgb, alpha, np.zeros_like(rgb), rail_shadow)
    rgb, alpha = composite_over(rgb, alpha, rail_brass, rail_mask)

    # Side brass end-caps (strictly inside 24px=48px@2x border)
    cap_mask = smoothstep(14.0, 12.0, side_dist) * wood_mask
    cap_nx = np.where(x < w * 0.5, -1.0, 1.0) * smoothstep(14.0, 2.0, side_dist)
    cap_brass = brass_surface(h, w, cap_nx, np.zeros_like(cap_nx), smoothstep(14.0, 4.0, side_dist), seed=103)
    rgb, alpha = composite_over(rgb, alpha, cap_brass, cap_mask * 0.92)

    # Subtle brass rivets strictly inside the 24px (48px@2x) left & right margins
    rivet_r = 6.5
    for rx in (28.0, w - 28.0):
        for ry in (30.0, rail_top - 18.0):
            rgb, alpha = add_rivet(rgb, alpha, x, y, rx, ry, rivet_r)
        # Rivet on the rail itself at ends
        rgb, alpha = add_rivet(rgb, alpha, x, y, rx, rail_cy, 5.5)

    return to_pil_downsampled(rgb, alpha, tw, th)


def gen_ui_splitflap_slot() -> Image.Image:
    """128x160, 9-slice border 18,18,18,18: mechanical split-flap clock tile."""
    tw, th, ss = 128, 160, 2
    w, h = tw * ss, th * ss
    x, y = make_grid(w, h)
    cx, cy = w * 0.5, h * 0.5

    rgb = np.zeros((h, w, 3), dtype=np.float32)
    alpha = np.zeros((h, w), dtype=np.float32)

    pad = 8.0
    hx, hy = w * 0.5 - pad, h * 0.5 - pad
    r_outer = 18.0

    # Soft drop shadow
    sdf_sh = sd_rounded_box(x, y - 4.0, cx, cy, hx + 1.0, hy + 1.0, r_outer + 1.0)
    sh_a = smoothstep(10.0, -2.0, sdf_sh) * 0.48
    rgb, alpha = composite_over(rgb, alpha, np.zeros_like(rgb), sh_a)

    # Outer brushed-brass frame
    sdf_out = sd_rounded_box(x, y, cx, cy, hx, hy, r_outer)
    frame_a = smoothstep(1.4, -1.4, sdf_out)
    frame_t = 18.0
    sdf_in = sd_rounded_box(x, y, cx, cy, hx - frame_t, hy - frame_t, max(6.0, r_outer - 8.0))

    # Bevel normal for frame
    # Distance to frame center ridge
    ridge_d = np.abs(sdf_out + frame_t * 0.5)
    profile = smoothstep(frame_t * 0.55, 0.0, ridge_d)
    nx_o, ny_o = sdf_normal(sdf_out)
    nx_i, ny_i = sdf_normal(sdf_in)
    # Outer edge slopes out, inner edge slopes inward
    inner_blend = smoothstep(-frame_t * 0.65, -frame_t * 0.35, sdf_out)
    nx = nx_o * inner_blend - nx_i * (1.0 - inner_blend)
    ny = ny_o * inner_blend - ny_i * (1.0 - inner_blend)
    brass = brass_surface(h, w, nx, ny, profile, seed=201)
    # Dark outer rim outline for crisp silhouette
    outer_rim = smoothstep(3.5, 0.0, np.abs(sdf_out + 1.2))
    brass = lerp(brass, BRONZE_DEEP, outer_rim * 0.55)
    rgb, alpha = composite_over(rgb, alpha, brass, frame_a)

    # Recessed dark slate split-flap face
    face_a = smoothstep(1.2, -1.2, sdf_in)
    slate_top = np.array(hex_rgb("#21262E"), dtype=np.float32)
    slate_mid = np.array(hex_rgb("#161A20"), dtype=np.float32)
    slate_bot = np.array(hex_rgb("#111419"), dtype=np.float32)

    vy = clamp01((y - (cy - (hy - frame_t))) / (2.0 * (hy - frame_t)))
    is_top = (y < cy).astype(np.float32)
    face_top = lerp(slate_top, slate_mid, smoothstep(0.0, 0.5, vy))
    face_bot = lerp(slate_mid * 0.92, slate_bot, smoothstep(0.5, 1.0, vy))
    face = face_top * is_top[..., None] + face_bot * (1.0 - is_top[..., None])

    # Subtle top glass gloss on upper flap
    gloss = smoothstep(0.46, 0.02, vy) * 0.14 * is_top
    face = clamp01(face + gloss[..., None])

    # Recessed cavity shadow around inner frame edge
    inner_sh = smoothstep(-14.0, 0.0, sdf_in) * 0.65
    face = lerp(face, np.zeros_like(face), inner_sh)

    # Fine micro-grain on matte flap
    rng = np.random.default_rng(202)
    face = clamp01(face + rng.standard_normal((h, w, 1)).astype(np.float32) * 0.008)

    # Exact center horizontal split seam at y = cy
    seam_d = np.abs(y - cy)
    seam_dark = smoothstep(3.6, 0.8, seam_d)
    face = lerp(face, np.array([0.02, 0.02, 0.03], dtype=np.float32), seam_dark * 0.92)
    # Subtle highlight right below seam (top edge of bottom flap catching light)
    seam_hl = smoothstep(2.5, 0.0, np.abs(y - (cy + 3.2)))
    face = clamp01(face + np.array([0.16, 0.15, 0.14], dtype=np.float32) * seam_hl[..., None])

    rgb, alpha = composite_over(rgb, alpha, face, face_a)

    # Mechanical brass hinge notches on left & right of the split seam (inside 18px=36px@2x border)
    for hx_pos in (pad + frame_t - 1.0, w - pad - frame_t + 1.0):
        sdf_hinge = sd_rounded_box(x, y, hx_pos, cy, 8.0, 11.0, 3.0)
        h_a = smoothstep(1.2, -1.2, sdf_hinge)
        hnx, hny = sdf_normal(sdf_hinge)
        h_col = brass_surface(h, w, hnx, hny, smoothstep(8.0, 0.0, np.abs(sdf_hinge + 4.0)), seed=203)
        rgb, alpha = composite_over(rgb, alpha, h_col, h_a)

    # Four tiny corner rivets tucked cleanly inside 18px (36px@2x) corners
    for rx in (pad + 10.0, w - pad - 10.0):
        for ry in (pad + 10.0, h - pad - 10.0):
            rgb, alpha = add_rivet(rgb, alpha, x, y, rx, ry, 4.2)

    return to_pil_downsampled(rgb, alpha, tw, th)


def gen_ui_brass_pill() -> Image.Image:
    """256x80, 9-slice border 24,24,24,24: rounded dark oak recessed pill framed in warm beveled brass."""
    tw, th, ss = 256, 80, 2
    w, h = tw * ss, th * ss
    x, y = make_grid(w, h)
    cx, cy = w * 0.5, h * 0.5

    rgb = np.zeros((h, w, 3), dtype=np.float32)
    alpha = np.zeros((h, w), dtype=np.float32)

    # Keep entire curved endcap inside 24px (48px@2x) 9-slice border
    pad = 8.0
    hx, hy = w * 0.5 - pad, h * 0.5 - pad
    r_out = 40.0  # 20px at 1x -> fits cleanly inside 24px border!

    # Soft grounding shadow
    sdf_sh = sd_rounded_box(x, y - 4.0, cx, cy, hx + 1.0, hy + 1.0, r_out + 1.0)
    rgb, alpha = composite_over(rgb, alpha, np.zeros_like(rgb), smoothstep(10.0, -2.0, sdf_sh) * 0.45)

    # Brushed brass outer bezel
    sdf_out = sd_rounded_box(x, y, cx, cy, hx, hy, r_out)
    frame_a = smoothstep(1.4, -1.4, sdf_out)
    bezel_t = 12.0
    sdf_in = sd_rounded_box(x, y, cx, cy, hx - bezel_t, hy - bezel_t, r_out - bezel_t * 0.85)

    profile = smoothstep(bezel_t * 0.58, 0.0, np.abs(sdf_out + bezel_t * 0.5))
    nx_o, ny_o = sdf_normal(sdf_out)
    nx_i, ny_i = sdf_normal(sdf_in)
    blend = smoothstep(-bezel_t * 0.65, -bezel_t * 0.35, sdf_out)
    brass = brass_surface(
        h, w, nx_o * blend - nx_i * (1.0 - blend), ny_o * blend - ny_i * (1.0 - blend), profile, seed=301
    )
    brass = lerp(brass, BRONZE_DEEP, smoothstep(3.0, 0.0, np.abs(sdf_out + 1.0)) * 0.55)
    rgb, alpha = composite_over(rgb, alpha, brass, frame_a)

    # Recessed dark oak interior
    inner_a = smoothstep(1.2, -1.2, sdf_in)
    wood = woodgrain_texture(h, w, MAHOGANY_DARK, OAK_DARK, OAK_MID, seed=302, scale_y=0.14)
    # Inner bevel recessed shadow (stronger on top edge)
    top_sh = smoothstep(22.0, 0.0, y - (cy - (hy - bezel_t))) * 0.55
    edge_sh = smoothstep(-12.0, 0.0, sdf_in) * 0.58
    wood = lerp(wood, np.zeros_like(wood), clamp01(top_sh + edge_sh * 0.65))
    # Warm subtle inner glow at bottom-center
    glow = smoothstep(hy - bezel_t, 0.0, np.abs(y - (cy + 8.0))) * 0.14
    wood = clamp01(wood + np.array([0.45, 0.28, 0.12], dtype=np.float32) * glow[..., None])
    rgb, alpha = composite_over(rgb, alpha, wood, inner_a)

    return to_pil_downsampled(rgb, alpha, tw, th)


def gen_ui_brass_round_btn() -> Image.Image:
    """160x160: ornate circular brushed-brass medallion button with double gold bevel rim & dark bronze center."""
    tw, th, ss = 160, 160, 4
    w, h = tw * ss, th * ss
    x, y = make_grid(w, h)
    cx, cy = w * 0.5, h * 0.5
    dist = np.hypot(x - cx, y - cy)
    angle = np.arctan2(y - cy, x - cx)

    rgb = np.zeros((h, w, 3), dtype=np.float32)
    alpha = np.zeros((h, w), dtype=np.float32)

    r_outer = w * 0.455  # leaves clean room for drop shadow

    # Soft drop shadow
    dist_sh = np.hypot(x - cx, y - (cy + 10.0))
    sh_a = smoothstep(r_outer + 22.0, r_outer - 8.0, dist_sh) * 0.52
    rgb, alpha = composite_over(rgb, alpha, np.zeros_like(rgb), sh_a)

    # Outer brushed-brass medallion disc
    outer_a = smoothstep(r_outer + 2.0, r_outer - 2.0, dist)
    # Concentric double bevel profile across r = [r_inner .. r_outer]
    r_inner = w * 0.345
    r_mid = 0.5 * (r_outer + r_inner)

    radial_nx = (x - cx) / np.maximum(dist, 1e-5)
    radial_ny = (y - cy) / np.maximum(dist, 1e-5)

    # Outer ring bevel + inner fillet ring separated by engraved groove
    outer_ring_p = smoothstep(w * 0.042, 0.0, np.abs(dist - (r_outer - w * 0.032)))
    inner_ring_p = smoothstep(w * 0.025, 0.0, np.abs(dist - (r_inner + w * 0.020)))
    profile = np.maximum(outer_ring_p, inner_ring_p * 0.92)

    # Slope sign flips across each ring peak
    slope = np.sin(clamp01((dist - r_inner) / (r_outer - r_inner)) * math.pi * 3.0)
    brass = brass_surface(h, w, radial_nx * slope, radial_ny * slope, profile, seed=401)

    # Dark engraved concentric channel between double rims
    channel = smoothstep(w * 0.015, 0.0, np.abs(dist - (r_mid - w * 0.004)))
    brass = lerp(brass, BRONZE_DEEP, channel * 0.78)
    # Crisp dark outer rim edge
    brass = lerp(brass, BRONZE_DEEP, smoothstep(w * 0.012, 0.0, np.abs(dist - (r_outer - 3.0))) * 0.65)
    rgb, alpha = composite_over(rgb, alpha, brass, outer_a)

    # Dark recessed warm-bronze dome center
    center_a = smoothstep(r_inner + 2.0, r_inner - 2.0, dist)
    r_norm = clamp01(dist / r_inner)
    bronze_hi = np.array(hex_rgb("#4A2F1E"), dtype=np.float32)
    bronze_mid = np.array(hex_rgb("#2C1A11"), dtype=np.float32)
    bronze_lo = np.array(hex_rgb("#180E09"), dtype=np.float32)

    # Subtle dome lighting from top-left
    d_lit = np.hypot((x - (cx - w * 0.08)) / r_inner, (y - (cy - h * 0.11)) / r_inner)
    center_col = lerp(bronze_hi, bronze_mid, smoothstep(0.0, 0.78, d_lit))
    center_col = lerp(center_col, bronze_lo, smoothstep(0.70, 1.05, r_norm))

    # Recessed rim shadow
    rim_sh = smoothstep(0.84, 1.0, r_norm) * 0.68
    center_col = lerp(center_col, np.zeros_like(center_col), rim_sh)

    # Subtle delicate inner gold ring accent
    fillet = smoothstep(3.5, 0.0, np.abs(dist - (r_inner - 14.0)))
    center_col = lerp(center_col, BRASS_WARM, fillet * 0.35)

    # Subtle arched specular highlight at top of dome
    arc_y = (y - (cy - r_inner * 0.48)) / (r_inner * 0.42)
    arc_x = (x - cx) / (r_inner * 0.72)
    spec_mask = smoothstep(1.0, 0.15, arc_x * arc_x + arc_y * arc_y) * smoothstep(0.92, 0.65, r_norm)
    center_col = clamp01(center_col + np.array([0.32, 0.25, 0.16], dtype=np.float32) * spec_mask[..., None] * 0.55)
    rgb, alpha = composite_over(rgb, alpha, center_col, center_a)

    # 8 delicate embossed brass micro-beads on the outer bezel rim
    bead_ring_r = r_outer - w * 0.032
    for k in range(8):
        ang = k * (math.pi / 4.0)
        bx = cx + math.cos(ang) * bead_ring_r
        by = cy + math.sin(ang) * bead_ring_r
        rgb, alpha = add_rivet(rgb, alpha, x, y, bx, by, w * 0.014)

    return to_pil_downsampled(rgb, alpha, tw, th)


def gen_ui_ticket_card() -> Image.Image:
    """512x256, 9-slice border 48,36,48,36: authentic perforated cream railway ticket with semicircular cutouts."""
    tw, th, ss = 512, 256, 2
    w, h = tw * ss, th * ss
    x, y = make_grid(w, h)
    cx, cy = w * 0.5, h * 0.5

    rgb = np.zeros((h, w, 3), dtype=np.float32)
    alpha = np.zeros((h, w), dtype=np.float32)

    pad_x, pad_y = 22.0, 22.0
    hx, hy = w * 0.5 - pad_x, h * 0.5 - pad_y
    r_corner = 18.0
    notch_r = 36.0  # 18px at 1x -> crisp semicircular ticket punch on left & right edges

    # Ticket SDF = rounded box MINUS left & right semicircular punch cutouts
    sdf_box = sd_rounded_box(x, y, cx, cy, hx, hy, r_corner)
    sdf_notch_l = sd_circle(x, y, pad_x, cy, notch_r)
    sdf_notch_r = sd_circle(x, y, w - pad_x, cy, notch_r)
    sdf_ticket = np.maximum(sdf_box, np.maximum(-sdf_notch_l, -sdf_notch_r))

    # Soft drop shadow on transparent canvas
    sdf_sh_box = sd_rounded_box(x - 3.0, y - 9.0, cx, cy, hx, hy, r_corner)
    sdf_sh_nl = sd_circle(x - 3.0, y - 9.0, pad_x, cy, notch_r)
    sdf_sh_nr = sd_circle(x - 3.0, y - 9.0, w - pad_x, cy, notch_r)
    sdf_sh = np.maximum(sdf_sh_box, np.maximum(-sdf_sh_nl, -sdf_sh_nr))
    sh_a = smoothstep(20.0, -4.0, sdf_sh) * 0.42
    rgb, alpha = composite_over(rgb, alpha, np.array([0.08, 0.05, 0.03], dtype=np.float32) * np.ones_like(rgb), sh_a)

    # Solid warm opaque cream vintage parchment body (guaranteed alpha = 255 across paper interior)
    body_a = smoothstep(1.5, -1.5, sdf_ticket)
    ticket_cream_light = np.array(hex_rgb("#F7EBD2"), dtype=np.float32)
    ticket_cream_mid = np.array(hex_rgb("#ECD9B4"), dtype=np.float32)
    ticket_cream_dark = np.array(hex_rgb("#D7BA89"), dtype=np.float32)
    paper = parchment_texture(h, w, ticket_cream_light, ticket_cream_mid, ticket_cream_dark, seed=501)

    # Subtle lighter cream bevel on top-left paper edge & darker sepia lip on bottom-right
    tnx, tny = sdf_normal(sdf_ticket)
    edge_band = smoothstep(-8.0, 0.0, sdf_ticket)
    edge_lit = -(tnx * 0.55 + tny * 0.75)
    paper = lerp(paper, np.ones_like(paper), clamp01(edge_lit) * edge_band * 0.25)
    paper = lerp(paper, SEPIA_INK, clamp01(-edge_lit) * edge_band * 0.35)

    # Fine outer sepia hairline edge
    outer_ink = smoothstep(2.6, 0.0, np.abs(sdf_ticket + 1.5))
    paper = lerp(paper, SEPIA_INK, outer_ink * 0.62)

    # Inner decorative sepia double hairline border (strictly following ticket contour inset!)
    sdf_inner_1 = sd_rounded_box(x, y, cx, cy, hx - 20.0, hy - 18.0, 10.0)
    sdf_inner_nl = sd_circle(x, y, pad_x, cy, notch_r + 18.0)
    sdf_inner_nr = sd_circle(x, y, w - pad_x, cy, notch_r + 18.0)
    sdf_border = np.maximum(sdf_inner_1, np.maximum(-sdf_inner_nl, -sdf_inner_nr))
    line_outer = smoothstep(2.6, 0.4, np.abs(sdf_border))
    line_inner = smoothstep(1.8, 0.2, np.abs(sdf_border + 8.0))
    paper = lerp(paper, SEPIA_INK, clamp01(line_outer * 0.72 + line_inner * 0.35))

    # Subtle darker warm-tan tint on the left stub (x < ~30% width)
    perf_x = pad_x + (w - 2.0 * pad_x) * 0.30
    stub_mask = smoothstep(perf_x + 4.0, perf_x - 4.0, x)
    paper = lerp(paper, CREAM_MID * 0.96, stub_mask * 0.35)

    # Vertical dashed perforation line at ~30% width separating stub from body
    # Consists of crisp dark sepia dashes + tiny pin-hole dots + subtle notch ticks at top/bottom edge
    in_perf_y = (y > pad_y + 10.0) & (y < h - pad_y - 10.0)
    dash_period = 22.0
    dash_phase = (y - pad_y) % dash_period
    dash_y = (dash_phase > 5.0) & (dash_phase < 16.0)
    perf_dx = np.abs(x - perf_x)
    perf_line = smoothstep(2.8, 0.5, perf_dx) * (in_perf_y & dash_y).astype(np.float32)
    # Subtle recessed shadow right beside perforation
    perf_hl = smoothstep(2.2, 0.0, np.abs(x - (perf_x + 3.0))) * (in_perf_y & dash_y).astype(np.float32)
    paper = lerp(paper, SEPIA_INK * 0.85, perf_line * 0.78)
    paper = lerp(paper, np.ones_like(paper), perf_hl * 0.35)

    # Tiny triangular/semicircular perforation nick at top and bottom of perf_x
    nick_top = sd_circle(x, y, perf_x, pad_y, 7.0)
    nick_bot = sd_circle(x, y, perf_x, h - pad_y, 7.0)
    nick_cut = np.minimum(nick_top, nick_bot)
    body_a = body_a * smoothstep(-1.0, 1.5, nick_cut)

    # Decorative corner brass/sepia rosette dots inside the 48x36 border
    for rx in (pad_x + 34.0, w - pad_x - 34.0):
        for ry in (pad_y + 30.0, h - pad_y - 30.0):
            d_dot = sd_circle(x, y, rx, ry, 4.0)
            paper = lerp(paper, SEPIA_INK, smoothstep(1.2, -0.8, d_dot) * 0.55)

    rgb, alpha = composite_over(rgb, alpha, paper, body_a)
    # Guarantee 100% solid opaque paper body (alpha = 255) everywhere inside the ticket contour
    alpha = np.where(body_a >= 0.99, 1.0, alpha)
    return to_pil_downsampled(rgb, alpha, tw, th)


def _gen_enamel_button(
    c_top: str,
    c_mid: str,
    c_bot: str,
    c_pinstripe: str,
    seed: int,
) -> Image.Image:
    """Shared generator for 320x112 (9-slice 28,24,28,24) glossy enamel buttons in double-beveled brass frame."""
    tw, th, ss = 320, 112, 2
    w, h = tw * ss, th * ss
    x, y = make_grid(w, h)
    cx, cy = w * 0.5, h * 0.5

    rgb = np.zeros((h, w, 3), dtype=np.float32)
    alpha = np.zeros((h, w), dtype=np.float32)

    pad_x, pad_y = 10.0, 10.0
    hx, hy = w * 0.5 - pad_x, h * 0.5 - pad_y
    r_out = 26.0  # 13px at 1x -> cleanly inside 28,24 border

    # Grounded drop shadow
    sdf_sh = sd_rounded_box(x, y - 5.0, cx, cy, hx + 1.0, hy + 1.0, r_out + 1.0)
    rgb, alpha = composite_over(rgb, alpha, np.zeros_like(rgb), smoothstep(13.0, -2.0, sdf_sh) * 0.50)

    # Thick double-beveled brushed-brass frame (thickness 22px @2x = 11px @1x)
    sdf_out = sd_rounded_box(x, y, cx, cy, hx, hy, r_out)
    frame_a = smoothstep(1.5, -1.5, sdf_out)
    frame_t = 22.0
    sdf_in = sd_rounded_box(x, y, cx, cy, hx - frame_t, hy - frame_t, max(8.0, r_out - 12.0))

    # Double bevel ridge: outer ridge + inner lip ridge
    d_from_outer = -sdf_out  # 0 at outer edge -> frame_t at inner edge
    u_frame = clamp01(d_from_outer / frame_t)
    profile = np.maximum(
        smoothstep(0.32, 0.0, np.abs(u_frame - 0.30)),
        smoothstep(0.24, 0.0, np.abs(u_frame - 0.78)) * 0.90,
    )
    nx_o, ny_o = sdf_normal(sdf_out)
    nx_i, ny_i = sdf_normal(sdf_in)
    # Normal flips across ridge crests
    slope = np.cos(u_frame * math.pi * 2.0)
    nx = nx_o * slope
    ny = ny_o * slope
    brass = brass_surface(h, w, nx, ny, profile, seed=seed)

    # Dark engraved groove separating outer & inner brass bevel
    groove = smoothstep(0.11, 0.0, np.abs(u_frame - 0.58))
    brass = lerp(brass, BRONZE_DEEP, groove * 0.72)
    # Crisp dark outer border outline
    brass = lerp(brass, BRONZE_DEEP, smoothstep(3.2, 0.0, np.abs(sdf_out + 1.2)) * 0.62)
    rgb, alpha = composite_over(rgb, alpha, brass, frame_a)

    # Glossy porcelain/enamel recessed center
    enamel_a = smoothstep(1.3, -1.3, sdf_in)
    top_c = np.array(hex_rgb(c_top), dtype=np.float32)
    mid_c = np.array(hex_rgb(c_mid), dtype=np.float32)
    bot_c = np.array(hex_rgb(c_bot), dtype=np.float32)
    pin_c = np.array(hex_rgb(c_pinstripe), dtype=np.float32)

    vy = clamp01((y - (cy - (hy - frame_t))) / (2.0 * (hy - frame_t)))
    enamel = lerp(top_c, mid_c, smoothstep(0.0, 0.52, vy))
    enamel = lerp(enamel, bot_c, smoothstep(0.50, 1.0, vy))

    # Subtle radial warm center glow
    rx_n = (x - cx) / max(hx - frame_t, 1.0)
    ry_n = (y - (cy - 10.0)) / max(hy - frame_t, 1.0)
    radial = np.exp(-(rx_n * rx_n * 0.65 + ry_n * ry_n * 1.1)) * 0.14
    enamel = clamp01(enamel + radial[..., None])

    # Crisp glazed enamel highlight band across upper 40% (vintage enameled railway plaque look)
    gloss_band = smoothstep(0.44, 0.35, vy) * smoothstep(0.02, 0.14, vy)
    gloss_fade_x = smoothstep(0.98, 0.80, np.abs(rx_n))
    gloss = gloss_band * gloss_fade_x * (0.14 - 0.08 * vy)
    enamel = clamp01(enamel + np.array([1.0, 0.97, 0.88], dtype=np.float32) * gloss[..., None])

    # Recessed inner shadow along frame lip
    inner_sh = smoothstep(-14.0, 0.0, sdf_in) * 0.58
    enamel = lerp(enamel, np.zeros_like(enamel), inner_sh)

    # Delicate inner gold/cream enamel pinstripe
    pinstripe = smoothstep(2.2, 0.0, np.abs(sdf_in + 10.0))
    enamel = lerp(enamel, pin_c, pinstripe * 0.45)

    rgb, alpha = composite_over(rgb, alpha, enamel, enamel_a)

    # Four corner brass rivets cleanly inside 28,24 (56,48 @2x) border
    for rx in (pad_x + 15.0, w - pad_x - 15.0):
        for ry in (pad_y + 15.0, h - pad_y - 15.0):
            rgb, alpha = add_rivet(rgb, alpha, x, y, rx, ry, 5.2)

    return to_pil_downsampled(rgb, alpha, tw, th)


def gen_ui_enamel_btn_green() -> Image.Image:
    return _gen_enamel_button("#30634F", "#264D3E", "#132B21", "#E8D39A", seed=601)


def gen_ui_enamel_btn_amber() -> Image.Image:
    return _gen_enamel_button("#CC7E2B", "#B56B24", "#763F10", "#F8E3AE", seed=602)


def gen_ui_enamel_btn_crimson() -> Image.Image:
    return _gen_enamel_button("#873535", "#6D2929", "#421515", "#E6C79C", seed=603)


def gen_ui_brass_modal_panel() -> Image.Image:
    """512x512, 9-slice border 44,44,44,44: deep warm mahogany modal framed in ornate double brass borders + rivets."""
    tw, th, ss = 512, 512, 2
    w, h = tw * ss, th * ss
    x, y = make_grid(w, h)
    cx, cy = w * 0.5, h * 0.5

    rgb = np.zeros((h, w, 3), dtype=np.float32)
    alpha = np.zeros((h, w), dtype=np.float32)

    pad = 16.0
    hx, hy = w * 0.5 - pad, h * 0.5 - pad
    r_out = 30.0

    # Deep ambient drop shadow
    sdf_sh = sd_rounded_box(x, y - 8.0, cx, cy, hx + 2.0, hy + 2.0, r_out + 2.0)
    rgb, alpha = composite_over(rgb, alpha, np.zeros_like(rgb), smoothstep(22.0, -4.0, sdf_sh) * 0.55)

    # Ornate double brushed-brass outer frame (40px @2x = 20px @1x, all well inside 44px=88px@2x border!)
    sdf_out = sd_rounded_box(x, y, cx, cy, hx, hy, r_out)
    frame_a = smoothstep(1.6, -1.6, sdf_out)
    frame_t = 36.0
    sdf_in = sd_rounded_box(x, y, cx, cy, hx - frame_t, hy - frame_t, max(10.0, r_out - 14.0))

    d_from_outer = -sdf_out
    u_f = clamp01(d_from_outer / frame_t)
    # Three-step architectural brass molding: outer lip, dark bronze channel, inner gold beading
    p_outer = smoothstep(0.24, 0.0, np.abs(u_f - 0.22))
    p_inner = smoothstep(0.20, 0.0, np.abs(u_f - 0.80))
    profile = np.maximum(p_outer, p_inner * 0.92)
    nx_o, ny_o = sdf_normal(sdf_out)
    slope = np.cos(u_f * math.pi * 2.5)
    brass = brass_surface(h, w, nx_o * slope, ny_o * slope, profile, seed=701)

    # Recessed dark bronze molding channel at u_f ~ 0.54
    channel = smoothstep(0.14, 0.0, np.abs(u_f - 0.54))
    brass = lerp(brass, BRONZE_DEEP, channel * 0.82)
    brass = lerp(brass, BRONZE_DEEP, smoothstep(3.5, 0.0, np.abs(sdf_out + 1.5)) * 0.65)
    rgb, alpha = composite_over(rgb, alpha, brass, frame_a)

    # Deep warm mahogany interior (#1E1512 with subtle woodgrain & warm lantern inner glow)
    inner_a = smoothstep(1.4, -1.4, sdf_in)
    mahog_deep = np.array(hex_rgb("#160F0D"), dtype=np.float32)
    mahog_base = np.array(hex_rgb("#1E1512"), dtype=np.float32)
    mahog_warm = np.array(hex_rgb("#312019"), dtype=np.float32)
    wood = woodgrain_texture(h, w, mahog_deep, mahog_base, mahog_warm, seed=702, scale_y=0.06)

    # Subtle inner warm lantern glow in center
    rx_n = (x - cx) / (hx - frame_t)
    ry_n = (y - cy) / (hy - frame_t)
    glow = np.exp(-(rx_n * rx_n + ry_n * ry_n) * 1.15) * 0.16
    wood = clamp01(wood + np.array([0.46, 0.28, 0.14], dtype=np.float32) * glow[..., None])

    # Inner recessed perimeter shadow
    inner_sh = smoothstep(-28.0, 0.0, sdf_in) * 0.62
    wood = lerp(wood, np.zeros_like(wood), inner_sh)

    # Subtle inner gold filigree hairline (inset 16px inside mahogany -> still inside 88px@2x border!)
    filigree = smoothstep(2.4, 0.0, np.abs(sdf_in + 16.0))
    wood = lerp(wood, BRASS_MID, filigree * 0.45)

    rgb, alpha = composite_over(rgb, alpha, wood, inner_a)

    # Ornate corner brass gusset brackets + rivets (strictly inside 44px=88px@2x border!)
    corner_offsets = [
        (pad + 26.0, pad + 26.0),
        (w - pad - 26.0, pad + 26.0),
        (pad + 26.0, h - pad - 26.0),
        (w - pad - 26.0, h - pad - 26.0),
    ]
    for gx, gy in corner_offsets:
        sdf_g = sd_rounded_box(x, y, gx, gy, 24.0, 24.0, 8.0)
        g_a = smoothstep(1.4, -1.4, sdf_g) * frame_a
        gnx, gny = sdf_normal(sdf_g)
        g_col = brass_surface(h, w, gnx, gny, smoothstep(14.0, 0.0, np.abs(sdf_g + 6.0)), seed=703)
        g_col = lerp(g_col, BRONZE_DEEP, smoothstep(2.5, 0.0, np.abs(sdf_g + 1.0)) * 0.6)
        rgb, alpha = composite_over(rgb, alpha, g_col, g_a)
        rgb, alpha = add_rivet(rgb, alpha, x, y, gx, gy, 7.5)

    return to_pil_downsampled(rgb, alpha, tw, th)


def gen_ui_parchment_row() -> Image.Image:
    """512x128, 9-slice border 24,20,24,20: warm cream/tan card strip with thin brass-brown border."""
    tw, th, ss = 512, 128, 2
    w, h = tw * ss, th * ss
    x, y = make_grid(w, h)
    cx, cy = w * 0.5, h * 0.5

    rgb = np.zeros((h, w, 3), dtype=np.float32)
    alpha = np.zeros((h, w), dtype=np.float32)

    pad_x, pad_y = 10.0, 10.0
    hx, hy = w * 0.5 - pad_x, h * 0.5 - pad_y
    r_out = 20.0  # 10px @1x -> well inside 24,20 border

    # Soft shadow
    sdf_sh = sd_rounded_box(x, y - 4.0, cx, cy, hx, hy, r_out)
    rgb, alpha = composite_over(rgb, alpha, np.zeros_like(rgb), smoothstep(10.0, -2.0, sdf_sh) * 0.36)

    # Thin brass-brown outer frame
    sdf_out = sd_rounded_box(x, y, cx, cy, hx, hy, r_out)
    outer_a = smoothstep(1.4, -1.4, sdf_out)
    border_t = 7.5
    sdf_in = sd_rounded_box(x, y, cx, cy, hx - border_t, hy - border_t, max(6.0, r_out - 5.0))

    nx_o, ny_o = sdf_normal(sdf_out)
    border_col = brass_surface(h, w, nx_o, ny_o, smoothstep(border_t, 0.0, -sdf_out), seed=801)
    # Warm darker antique brass-brown tone
    border_col = lerp(border_col, SEPIA_INK, 0.32)
    rgb, alpha = composite_over(rgb, alpha, border_col, outer_a)

    # Warm cream/tan parchment interior
    inner_a = smoothstep(1.2, -1.2, sdf_in)
    paper = parchment_texture(
        h, w,
        np.array(hex_rgb("#F2E4C8"), dtype=np.float32),
        np.array(hex_rgb("#E5D1AA"), dtype=np.float32),
        np.array(hex_rgb("#CBAE82"), dtype=np.float32),
        seed=802,
    )
    # Crisp bright cream inner top highlight & subtle bottom shade
    top_hl = smoothstep(10.0, 0.0, y - (cy - (hy - border_t))) * 0.25
    paper = lerp(paper, np.ones_like(paper), top_hl)
    # Thin subtle sepia inner pinstripe
    pin = smoothstep(1.8, 0.0, np.abs(sdf_in + 8.0))
    paper = lerp(paper, SEPIA_INK, pin * 0.26)
    rgb, alpha = composite_over(rgb, alpha, paper, inner_a)

    return to_pil_downsampled(rgb, alpha, tw, th)


def gen_ui_wood_tile_btn() -> Image.Image:
    """192x160, 9-slice border 20,20,20,20: warm carved oak + thin brass-bezel ingredient tile."""
    tw, th, ss = 192, 160, 2
    w, h = tw * ss, th * ss
    x, y = make_grid(w, h)
    cx, cy = w * 0.5, h * 0.5

    rgb = np.zeros((h, w, 3), dtype=np.float32)
    alpha = np.zeros((h, w), dtype=np.float32)

    pad = 8.0
    hx, hy = w * 0.5 - pad, h * 0.5 - pad
    r_out = 24.0  # 12px @1x -> well inside 20px border

    # Grounding drop shadow
    sdf_sh = sd_rounded_box(x, y - 5.0, cx, cy, hx + 1.0, hy + 1.0, r_out + 1.0)
    rgb, alpha = composite_over(rgb, alpha, np.zeros_like(rgb), smoothstep(12.0, -2.0, sdf_sh) * 0.48)

    # Thin brushed-brass bezel
    sdf_out = sd_rounded_box(x, y, cx, cy, hx, hy, r_out)
    outer_a = smoothstep(1.4, -1.4, sdf_out)
    bezel_t = 10.0
    sdf_in = sd_rounded_box(x, y, cx, cy, hx - bezel_t, hy - bezel_t, max(8.0, r_out - 8.0))

    nx_o, ny_o = sdf_normal(sdf_out)
    brass = brass_surface(h, w, nx_o, ny_o, smoothstep(bezel_t * 0.6, 0.0, np.abs(sdf_out + bezel_t * 0.5)), seed=901)
    brass = lerp(brass, BRONZE_DEEP, smoothstep(2.8, 0.0, np.abs(sdf_out + 1.0)) * 0.58)
    rgb, alpha = composite_over(rgb, alpha, brass, outer_a)

    # Warm carved oak center
    inner_a = smoothstep(1.2, -1.2, sdf_in)
    oak = woodgrain_texture(h, w, OAK_DARK, OAK_MID, OAK_WARM, seed=902, scale_y=0.12)

    # Carved raised inner pillow bevel (bright top catchlight, darker bottom recess)
    inx, iny = sdf_normal(sdf_in)
    bevel_band = smoothstep(-20.0, 0.0, sdf_in)
    carve_lit = -(inx * 0.45 + iny * 0.85)
    oak = lerp(oak, np.array(hex_rgb("#B07A4A"), dtype=np.float32), clamp01(carve_lit) * bevel_band * 0.42)
    oak = lerp(oak, MAHOGANY_DARK * 0.5, clamp01(-carve_lit) * bevel_band * 0.65)

    # Subtle warm center lift so icons read with strong contrast
    rx_n = (x - cx) / (hx - bezel_t)
    ry_n = (y - (cy - 10.0)) / (hy - bezel_t)
    center_lift = np.exp(-(rx_n * rx_n + ry_n * ry_n) * 1.1) * 0.10
    oak = clamp01(oak + np.array([0.45, 0.28, 0.14], dtype=np.float32) * center_lift[..., None])
    rgb, alpha = composite_over(rgb, alpha, oak, inner_a)

    return to_pil_downsampled(rgb, alpha, tw, th)


def gen_ui_ring_circle() -> Image.Image:
    """256x256: super-crisp anti-aliased pure white hollow circular ring (outer r=116px, thickness=26px)."""
    tw, th, ss = 256, 256, 4
    w, h = tw * ss, th * ss
    x, y = make_grid(w, h)
    cx, cy = w * 0.5, h * 0.5
    dist = np.hypot(x - cx, y - cy)

    r_out = 116.0 * ss
    r_in = (116.0 - 26.0) * ss  # 90px

    # Pure white everywhere so Unity tinting has zero dark edge artifacts
    a_out = smoothstep(r_out + 1.5, r_out - 1.5, dist)
    a_in = smoothstep(r_in - 1.5, r_in + 1.5, dist)
    alpha = a_out * a_in
    rgb = np.ones((h, w, 3), dtype=np.float32)
    return to_pil_downsampled(rgb, alpha, tw, th)


def gen_ui_ring_bg() -> Image.Image:
    """256x256: matching dark recessed circular ring track with subtle thin brass outer/inner rim."""
    tw, th, ss = 256, 256, 4
    w, h = tw * ss, th * ss
    x, y = make_grid(w, h)
    cx, cy = w * 0.5, h * 0.5
    dist = np.hypot(x - cx, y - cy)

    rgb = np.zeros((h, w, 3), dtype=np.float32)
    alpha = np.zeros((h, w), dtype=np.float32)

    r_outer_rim = 122.0 * ss
    r_track_out = 116.5 * ss
    r_track_in = 89.5 * ss
    r_inner_rim = 84.0 * ss

    # Subtle outer ring drop shadow
    dist_sh = np.hypot(x - cx, y - (cy + 2.5 * ss))
    sh_a = smoothstep(r_outer_rim + 4.0 * ss, r_outer_rim - 1.0 * ss, dist_sh) * smoothstep(
        r_inner_rim - 4.0 * ss, r_inner_rim + 1.0 * ss, dist_sh
    ) * 0.42
    rgb, alpha = composite_over(rgb, alpha, np.zeros_like(rgb), sh_a)

    # Full ring carrier alpha
    ring_a = smoothstep(r_outer_rim + 1.5, r_outer_rim - 1.5, dist) * smoothstep(
        r_inner_rim - 1.5, r_inner_rim + 1.5, dist
    )

    # Dark recessed trough
    trough = np.array(hex_rgb("#1A120E"), dtype=np.float32)
    trough_mid = np.array(hex_rgb("#261A14"), dtype=np.float32)
    r_center = 0.5 * (r_track_out + r_track_in)
    trough_p = smoothstep(14.0 * ss, 0.0, np.abs(dist - r_center))
    col = lerp(trough, trough_mid, trough_p * 0.75)

    # Thin brushed-brass outer rim [116.5..122] and inner rim [84..89.5]
    radial_nx = (x - cx) / np.maximum(dist, 1e-5)
    radial_ny = (y - cy) / np.maximum(dist, 1e-5)
    out_rim_m = smoothstep(r_track_out - 1.0, r_track_out + 1.5, dist)
    in_rim_m = smoothstep(r_track_in + 1.0, r_track_in - 1.5, dist)
    rim_m = clamp01(out_rim_m + in_rim_m)

    rim_prof = np.maximum(
        smoothstep(3.2 * ss, 0.0, np.abs(dist - 119.2 * ss)),
        smoothstep(3.2 * ss, 0.0, np.abs(dist - 86.8 * ss)),
    )
    brass = brass_surface(h, w, radial_nx, radial_ny, rim_prof, seed=1001)
    col = lerp(col, brass, rim_m)

    rgb, alpha = composite_over(rgb, alpha, col, ring_a)
    return to_pil_downsampled(rgb, alpha, tw, th)


def gen_ui_gauge_dial() -> Image.Image:
    """256x256: vintage brushed-brass espresso pressure gauge with cream dial, 240 deg ticks & 55..80% sweet-spot arc."""
    tw, th, ss = 256, 256, 4
    w, h = tw * ss, th * ss
    x, y = make_grid(w, h)
    cx, cy = w * 0.5, h * 0.5
    dx, dy = x - cx, y - cy
    dist = np.hypot(dx, dy)
    # Clockwise angle from 12 o'clock (0 deg = UP, -120 = 8 o'clock, +120 = 4 o'clock)
    ang_deg = np.degrees(np.arctan2(dx, -dy))

    rgb = np.zeros((h, w, 3), dtype=np.float32)
    alpha = np.zeros((h, w), dtype=np.float32)

    r_case = 120.0 * ss
    r_dial = 98.0 * ss

    # Grounding drop shadow
    dist_sh = np.hypot(dx, dy - 3.5 * ss)
    sh_a = smoothstep(r_case + 7.0 * ss, r_case - 3.0 * ss, dist_sh) * 0.52
    rgb, alpha = composite_over(rgb, alpha, np.zeros_like(rgb), sh_a)

    # Brushed-brass circular pressure gauge housing
    case_a = smoothstep(r_case + 1.5, r_case - 1.5, dist)
    radial_nx = dx / np.maximum(dist, 1e-5)
    radial_ny = dy / np.maximum(dist, 1e-5)
    u_bezel = clamp01((r_case - dist) / (r_case - r_dial))
    profile = np.maximum(
        smoothstep(0.28, 0.0, np.abs(u_bezel - 0.30)),
        smoothstep(0.22, 0.0, np.abs(u_bezel - 0.78)) * 0.88,
    )
    slope = np.cos(u_bezel * math.pi * 2.2)
    brass = brass_surface(h, w, radial_nx * slope, radial_ny * slope, profile, seed=1101)
    # Dark engraved ring on bezel
    brass = lerp(brass, BRONZE_DEEP, smoothstep(0.09, 0.0, np.abs(u_bezel - 0.58)) * 0.75)
    brass = lerp(brass, BRONZE_DEEP, smoothstep(2.0 * ss, 0.0, np.abs(dist - (r_case - 1.0 * ss))) * 0.65)
    rgb, alpha = composite_over(rgb, alpha, brass, case_a)

    # Warm cream vintage dial face
    dial_a = smoothstep(r_dial + 1.5, r_dial - 1.5, dist)
    r_norm = clamp01(dist / r_dial)
    dial = parchment_texture(h, w, CREAM_LIGHT, CREAM_MID, CREAM_DARK, seed=1102)
    # Radial vintage aging vignette + recessed bezel shadow
    dial = lerp(dial, CREAM_DARK * 0.88, smoothstep(0.62, 1.0, r_norm) * 0.55)
    dial = lerp(dial, BRONZE_DEEP, smoothstep(0.88, 1.0, r_norm) * 0.65)

    # Subtle sepia concentric decorative track circles
    outer_track = smoothstep(1.2 * ss, 0.0, np.abs(dist - 88.0 * ss)) * (np.abs(ang_deg) <= 122.0)
    inner_track = smoothstep(1.0 * ss, 0.0, np.abs(dist - 66.0 * ss)) * (np.abs(ang_deg) <= 122.0)
    dial = lerp(dial, SEPIA_INK, clamp01(outer_track * 0.55 + inner_track * 0.30))

    # Painted golden-emerald sweet-spot arc spanning 55%..80% of [-120..+120] => [+12 deg .. +72 deg]
    a_sweet_start = -120.0 + 0.55 * 240.0  # +12.0 deg
    a_sweet_end = -120.0 + 0.80 * 240.0    # +72.0 deg
    in_sweet_ang = smoothstep(a_sweet_start - 1.2, a_sweet_start + 0.8, ang_deg) * smoothstep(
        a_sweet_end + 1.2, a_sweet_end - 0.8, ang_deg
    )
    in_sweet_rad = smoothstep(69.0 * ss, 71.0 * ss, dist) * smoothstep(86.5 * ss, 84.5 * ss, dist)
    sweet_mask = in_sweet_ang * in_sweet_rad

    # Rich golden-emerald blend across the sweet-spot band
    t_sweet = clamp01((ang_deg - a_sweet_start) / (a_sweet_end - a_sweet_start))
    emerald_col = np.array(hex_rgb("#266B4E"), dtype=np.float32)
    gold_em_col = np.array(hex_rgb("#5A8F4A"), dtype=np.float32)
    sweet_col = lerp(emerald_col, gold_em_col, np.sin(t_sweet * math.pi) * 0.45)
    # Warm golden outline along inner/outer arc edge of sweet spot
    sweet_rim = (
        smoothstep(2.0 * ss, 0.0, np.abs(dist - 70.5 * ss))
        + smoothstep(2.0 * ss, 0.0, np.abs(dist - 85.0 * ss))
    ) * in_sweet_ang
    dial = lerp(dial, sweet_col, sweet_mask * 0.88)
    dial = lerp(dial, BRASS_WARM, clamp01(sweet_rim) * 0.80)

    # Subtle muted vintage burgundy over-pressure arc (86%..100% => +86.4..+120 deg)
    in_hot_ang = smoothstep(85.5, 87.5, ang_deg) * smoothstep(121.0, 119.0, ang_deg)
    in_hot_rad = smoothstep(73.0 * ss, 75.0 * ss, dist) * smoothstep(85.0 * ss, 83.0 * ss, dist)
    dial = lerp(dial, np.array(hex_rgb("#8C3028"), dtype=np.float32), in_hot_ang * in_hot_rad * 0.72)

    # Subtle lower brass crest medallion arc at bottom of dial (6 o'clock)
    crest_m = smoothstep(1.2 * ss, 0.0, np.abs(dist - 50.0 * ss)) * (np.abs(ang_deg) > 142.0)
    dial = lerp(dial, SEPIA_INK, crest_m * 0.35)

    # Composite dial face first
    rgb, alpha = composite_over(rgb, alpha, dial, dial_a)

    # 4 tiny bezel screws at diagonal 45 deg positions
    screw_r = 109.0 * ss
    for deg in (45.0, 135.0, 225.0, 315.0):
        rad = math.radians(deg)
        rgb, alpha = add_rivet(rgb, alpha, x, y, cx + math.cos(rad) * screw_r, cy + math.sin(rad) * screw_r, 3.6 * ss)

    # Convert to PIL at 4x to draw ultra-crisp radial tick marks & vintage dial accents, then glass reflection
    rgba = np.empty((h, w, 4), dtype=np.uint8)
    rgba[..., :3] = np.clip(rgb * 255.0 + 0.5, 0, 255).astype(np.uint8)
    rgba[..., 3] = np.clip(alpha * 255.0 + 0.5, 0, 255).astype(np.uint8)
    img = Image.fromarray(rgba, mode="RGBA")
    draw = ImageDraw.Draw(img, "RGBA")

    # Tick marks across -120 deg to +120 deg (24 steps = every 10 deg; major every 40 deg)
    ink_major = hex_rgba255("#332014", 240)
    ink_minor = hex_rgba255("#5A3E2A", 200)
    ink_sweet = hex_rgba255("#F6E7C1", 230)
    for i in range(25):
        deg = -120.0 + i * 10.0
        is_major = (i % 4 == 0)
        is_mid = (i % 2 == 0) and not is_major
        rad = math.radians(deg)
        ux, uy = math.sin(rad), -math.cos(rad)

        r_out_t = 88.0 * ss
        r_in_t = (67.0 if is_major else (73.5 if is_mid else 78.5)) * ss
        width_t = int((3.8 if is_major else (2.4 if is_mid else 1.5)) * ss)

        in_sweet = (a_sweet_start <= deg <= a_sweet_end)
        tick_col = ink_major if is_major else ink_minor
        draw.line(
            [(cx + ux * r_in_t, cy + uy * r_in_t), (cx + ux * r_out_t, cy + uy * r_out_t)],
            fill=tick_col,
            width=width_t,
        )
        # Tiny bright cream pip on major sweet-spot ticks
        if in_sweet and (is_major or is_mid):
            pr = 77.5 * ss
            draw.ellipse(
                [cx + ux * pr - 2.6 * ss, cy + uy * pr - 2.6 * ss, cx + ux * pr + 2.6 * ss, cy + uy * pr + 2.6 * ss],
                fill=ink_sweet,
            )

    # Vintage "PRESSURE" decorative bar emblem at bottom center of dial (no font dependency -> crisp geometric crest)
    # Three small horizontal vintage brass bars + diamond pip at y = cy + 44*ss
    by = cy + 46.0 * ss
    draw.polygon(
        [(cx, by - 6 * ss), (cx + 7 * ss, by), (cx, by + 6 * ss), (cx - 7 * ss, by)],
        fill=hex_rgba255("#8C622B", 210),
    )
    draw.line([(cx - 34 * ss, by), (cx - 13 * ss, by)], fill=hex_rgba255("#5A3E2A", 180), width=int(2.2 * ss))
    draw.line([(cx + 13 * ss, by), (cx + 34 * ss, by)], fill=hex_rgba255("#5A3E2A", 180), width=int(2.2 * ss))

    # Subtle curved glass reflection on upper-left quadrant of dial
    arr = np.asarray(img, dtype=np.float32) / 255.0
    gx = (x - (cx - 28.0 * ss)) / (66.0 * ss)
    gy = (y - (cy - 34.0 * ss)) / (46.0 * ss)
    glass_hi = smoothstep(1.0, 0.25, gx * gx + gy * gy) * smoothstep(r_dial - 4.0 * ss, r_dial - 16.0 * ss, dist)
    arr[..., :3] = clamp01(arr[..., :3] + np.array([1.0, 0.97, 0.90], dtype=np.float32) * (glass_hi * 0.14)[..., None])

    out_rgba = np.clip(arr * 255.0 + 0.5, 0, 255).astype(np.uint8)
    return Image.fromarray(out_rgba, mode="RGBA").resize((tw, th), Image.Resampling.LANCZOS)


def gen_ui_gauge_needle() -> Image.Image:
    """256x256: antique brass/crimson pressure pointer needle pointing straight UP (12 o'clock), pivot at (128,128)."""
    tw, th, ss = 256, 256, 4
    w, h = tw * ss, th * ss
    cx, cy = w * 0.5, h * 0.5

    # Draw crisp high-res needle polygon + drop shadow + 3D brass center cap pin
    shadow_img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    sdraw = ImageDraw.Draw(shadow_img, "RGBA")

    # Needle geometry pointing straight UP from (cx, cy)
    tip_y = cy - 86.0 * ss
    tail_y = cy + 32.0 * ss
    needle_poly = [
        (cx, tip_y),
        (cx + 3.2 * ss, tip_y + 18.0 * ss),
        (cx + 6.8 * ss, cy - 2.0 * ss),
        (cx + 5.2 * ss, cy + 16.0 * ss),
        (cx + 10.5 * ss, tail_y - 4.0 * ss),
        (cx, tail_y + 5.0 * ss),
        (cx - 10.5 * ss, tail_y - 4.0 * ss),
        (cx - 5.2 * ss, cy + 16.0 * ss),
        (cx - 6.8 * ss, cy - 2.0 * ss),
        (cx - 3.2 * ss, tip_y + 18.0 * ss),
    ]
    sh_poly = [(px + 3.5 * ss, py + 4.0 * ss) for (px, py) in needle_poly]
    sdraw.polygon(sh_poly, fill=(18, 10, 6, 130))
    sdraw.ellipse([cx - 16 * ss + 3.5 * ss, cy - 16 * ss + 4 * ss, cx + 16 * ss + 3.5 * ss, cy + 16 * ss + 4 * ss], fill=(18, 10, 6, 135))
    shadow_img = shadow_img.filter(ImageFilter.GaussianBlur(radius=3.5 * ss))

    needle_img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    ndraw = ImageDraw.Draw(needle_img, "RGBA")

    # Deep bronze outer outline
    ndraw.polygon(needle_poly, fill=hex_rgba255("#3E1A16", 255))

    # Left bright crimson-brass facet & right deeper crimson facet for crisp 3D ridge
    left_poly = [
        (cx, tip_y + 2.0 * ss),
        (cx, cy + 16.0 * ss),
        (cx - 4.2 * ss, cy + 14.0 * ss),
        (cx - 5.6 * ss, cy - 2.0 * ss),
        (cx - 2.4 * ss, tip_y + 18.5 * ss),
    ]
    right_poly = [
        (cx, tip_y + 2.0 * ss),
        (cx + 2.4 * ss, tip_y + 18.5 * ss),
        (cx + 5.6 * ss, cy - 2.0 * ss),
        (cx + 4.2 * ss, cy + 14.0 * ss),
        (cx, cy + 16.0 * ss),
    ]
    ndraw.polygon(left_poly, fill=hex_rgba255("#C94234", 255))
    ndraw.polygon(right_poly, fill=hex_rgba255("#86221B", 255))

    # Antique brass counterweight spade tail
    tail_poly = [
        (cx, cy + 10.0 * ss),
        (cx + 4.4 * ss, cy + 16.0 * ss),
        (cx + 8.8 * ss, tail_y - 4.5 * ss),
        (cx, tail_y + 2.8 * ss),
        (cx - 8.8 * ss, tail_y - 4.5 * ss),
        (cx - 4.4 * ss, cy + 16.0 * ss),
    ]
    ndraw.polygon(tail_poly, fill=hex_rgba255("#B98E44", 255))
    # Subtle golden spine highlight up the needle
    ndraw.line([(cx - 0.8 * ss, tip_y + 12.0 * ss), (cx - 0.8 * ss, cy - 10.0 * ss)], fill=hex_rgba255("#F5D0A8", 180), width=int(1.4 * ss))

    # Combine shadow and needle
    comp = Image.alpha_composite(shadow_img, needle_img)
    arr = np.asarray(comp, dtype=np.float32) / 255.0
    rgb, alpha = arr[..., :3], arr[..., 3]

    # Add 3D brushed-brass center cap pin right at (cx, cy)
    x, y = make_grid(w, h)
    # Outer brass collar ring
    rgb, alpha = add_rivet(rgb, alpha, x, y, cx, cy, 15.5 * ss)
    # Inner bright brass pin
    rgb, alpha = add_rivet(rgb, alpha, x, y, cx, cy, 7.8 * ss)

    return to_pil_downsampled(rgb, alpha, tw, th)


def _mug_inner_sdf(x: np.ndarray, y: np.ndarray, ss: int) -> np.ndarray:
    """Shared exact interior cavity SDF for both ui_mug_layer_mask and ui_mug_glass_overlay."""
    # Center slightly left (x=112) so the mug handle on the right fits comfortably inside 256x256
    cx = 112.0 * ss
    y_top = 66.0 * ss
    y_bot = 198.0 * ss
    t = clamp01((y - y_top) / (y_bot - y_top))
    # Gentle vintage café glass taper: wider at rim (half-width 56px), narrower at base (half-width 45px)
    half_w = (56.0 - 11.0 * (t ** 1.15)) * ss
    # Smoothly rounded bottom bowl
    cy_mid = 0.5 * (y_top + y_bot)
    hy = 0.5 * (y_bot - y_top)
    # Use rounded box with bottom rounding
    r_bot = 22.0 * ss
    # Compute smooth distance to tapered cavity
    dx = np.abs(x - cx) - (half_w - r_bot * (t ** 2.2))
    # Top flat rim (slightly curved downward ellipse)
    top_curve = y_top + np.sqrt(np.maximum(0.0, 1.0 - np.minimum(1.0, ((x - cx) / (56.0 * ss)) ** 2))) * 6.0 * ss
    d_top = top_curve - y
    d_bot = y - (y_bot - r_bot)
    # Bottom corner rounded distance
    qx = np.abs(x - cx) - (45.0 * ss - r_bot)
    qy = y - (y_bot - r_bot)
    d_bot_round = np.where(
        y > (y_bot - r_bot),
        np.hypot(np.maximum(qx, 0.0), np.maximum(qy, 0.0)) + np.minimum(np.maximum(qx, qy), 0.0) - r_bot,
        np.abs(x - cx) - half_w,
    )
    return np.maximum(d_bot_round, d_top)


def gen_ui_mug_layer_mask() -> Image.Image:
    """256x256: crisp pure-white interior mug cavity mask aligned 1:1 with ui_mug_glass_overlay."""
    tw, th, ss = 256, 256, 4
    w, h = tw * ss, th * ss
    x, y = make_grid(w, h)

    sdf_in = _mug_inner_sdf(x, y, ss)
    alpha = smoothstep(1.5, -1.5, sdf_in)
    rgb = np.ones((h, w, 3), dtype=np.float32)
    return to_pil_downsampled(rgb, alpha, tw, th)


def gen_ui_mug_glass_overlay() -> Image.Image:
    """256x256: specular glass rim/walls, brass collar & handle, and carved wooden saucer base."""
    tw, th, ss = 256, 256, 4
    w, h = tw * ss, th * ss
    x, y = make_grid(w, h)

    rgb = np.zeros((h, w, 3), dtype=np.float32)
    alpha = np.zeros((h, w), dtype=np.float32)

    cx = 112.0 * ss

    # 1) Carved mahogany/oak wooden saucer base beneath mug (y ~ 202..238)
    saucer_cy = 216.0 * ss
    # Drop shadow under saucer
    sd_sh = np.hypot((x - cx) / (94.0 * ss), (y - (saucer_cy + 10.0 * ss)) / (20.0 * ss)) - 1.0
    rgb, alpha = composite_over(rgb, alpha, np.zeros_like(rgb), smoothstep(0.18, -0.05, sd_sh) * 0.48)

    # Saucer underside bevel
    sd_saucer_bot = np.hypot((x - cx) / (88.0 * ss), (y - (saucer_cy + 5.0 * ss)) / (18.0 * ss)) - 1.0
    s_bot_a = smoothstep(0.02, -0.02, sd_saucer_bot)
    wood_s = woodgrain_texture(h, w, MAHOGANY_DARK, OAK_DARK, OAK_MID, seed=1201, scale_y=0.06)
    wood_s = lerp(wood_s, np.zeros_like(wood_s), smoothstep(0.0, 1.0, (y - saucer_cy) / (22.0 * ss)) * 0.45)
    rgb, alpha = composite_over(rgb, alpha, wood_s, s_bot_a)

    # Saucer top dish face
    sd_saucer_top = np.hypot((x - cx) / (90.0 * ss), (y - saucer_cy) / (17.5 * ss)) - 1.0
    s_top_a = smoothstep(0.02, -0.02, sd_saucer_top)
    wood_top = woodgrain_texture(h, w, OAK_DARK, OAK_MID, OAK_WARM, seed=1202, scale_y=0.06)
    # Recessed cup well in center of saucer
    well = smoothstep(0.75, 0.25, np.hypot((x - cx) / (58.0 * ss), (y - (saucer_cy - 1.0 * ss)) / (11.5 * ss)))
    wood_top = lerp(wood_top, MAHOGANY_DARK, well * 0.62)
    # Subtle thin brushed-brass rim around saucer edge
    saucer_brass_rim = smoothstep(0.06, 0.0, np.abs(sd_saucer_top + 0.03))
    snx, sny = sdf_normal(sd_saucer_top)
    s_brass = brass_surface(h, w, snx, sny, saucer_brass_rim, seed=1203)
    wood_top = lerp(wood_top, s_brass, saucer_brass_rim * 0.85)
    rgb, alpha = composite_over(rgb, alpha, wood_top, s_top_a)

    # 2) Glass & brass mug handle on right side (x ~ 162..216, y ~ 90..176)
    hx_c, hy_c = 166.0 * ss, 134.0 * ss
    # Elliptical ring for handle (right half only: x > 158*ss)
    hd = np.hypot((x - hx_c) / (40.0 * ss), (y - hy_c) / (38.0 * ss))
    handle_ring = np.abs(hd - 1.0) - 0.19
    handle_mask = smoothstep(0.03, -0.03, handle_ring) * smoothstep(154.0 * ss, 165.0 * ss, x)
    # Clip inner mug cavity out of handle
    sdf_in = _mug_inner_sdf(x, y, ss)
    sdf_wall_outer = sdf_in - 8.5 * ss
    handle_mask *= smoothstep(-1.0, 2.0, sdf_wall_outer)

    hnx, hny = sdf_normal(handle_ring)
    h_prof = smoothstep(0.20, 0.0, np.abs(hd - 1.0))
    h_brass = brass_surface(h, w, hnx, hny, h_prof, seed=1204)
    h_brass = lerp(h_brass, BRONZE_DEEP, smoothstep(0.05, 0.0, np.abs(handle_ring)) * 0.55)
    rgb, alpha = composite_over(rgb, alpha, h_brass, handle_mask)

    # 3) Vintage railway brass podstakannik (base cup holder collar) around bottom of glass (y ~ 172..212)
    collar_top = 176.0 * ss + np.sin((x - cx) / (50.0 * ss) * math.pi * 0.5) * 0.0
    collar_mask = smoothstep(1.5, -1.5, sdf_wall_outer) * smoothstep(173.0 * ss, 176.0 * ss, y)
    # Curved top lip of collar
    c_nx = (x - cx) / (55.0 * ss)
    c_ny = (y - 194.0 * ss) / (24.0 * ss)
    c_prof = np.cos(clamp01(np.abs(c_nx) * 0.92) * math.pi * 0.5)
    collar_brass = brass_surface(h, w, c_nx, c_ny * 0.35, c_prof, seed=1205)
    # Decorative engraved gold band along top of collar
    band_line = smoothstep(2.5 * ss, 0.0, np.abs(y - 180.0 * ss))
    collar_brass = lerp(collar_brass, BRASS_SPEC, band_line * 0.55)
    collar_brass = lerp(collar_brass, BRONZE_DEEP, smoothstep(2.0 * ss, 0.0, np.abs(y - 176.0 * ss)) * 0.70)
    rgb, alpha = composite_over(rgb, alpha, collar_brass, collar_mask * 0.96)

    # 4) Translucent glass mug walls (outer silhouette minus inner cavity stays semi-opaque glass;
    #    interior cavity stays ~transparent except for subtle glass specular reflection streaks!)
    wall_band = smoothstep(1.5, -1.5, sdf_wall_outer) * smoothstep(-2.0, 2.0, sdf_in)
    # Keep above collar
    wall_band *= smoothstep(182.0 * ss, 174.0 * ss, y)
    # Glass edge tint: warm cream-glass with subtle dark outline so it reads on light & dark backgrounds
    glass_tint = np.array(hex_rgb("#EDE4D5"), dtype=np.float32)
    outer_outline = smoothstep(2.2 * ss, 0.0, np.abs(sdf_wall_outer + 1.0 * ss))
    glass_wall_col = lerp(glass_tint, np.array(hex_rgb("#5A4230"), dtype=np.float32), outer_outline * 0.65)
    rgb, alpha = composite_over(rgb, alpha, glass_wall_col, wall_band * 0.72)

    # 5) Crisp elliptical top glass rim lip (y ~ 56..72)
    rim_y = 63.0 * ss
    rim_d = np.hypot((x - cx) / (60.5 * ss), (y - rim_y) / (10.0 * ss))
    rim_ring = smoothstep(0.18, 0.0, np.abs(rim_d - 1.0))
    # Brighter front lip, softer back lip
    front_lip = smoothstep(rim_y - 3.0 * ss, rim_y + 4.0 * ss, y)
    rim_col = lerp(np.array(hex_rgb("#DCCEB8"), dtype=np.float32), np.array([1.0, 0.98, 0.93], dtype=np.float32), front_lip)
    rgb, alpha = composite_over(rgb, alpha, rim_col, rim_ring * (0.55 + 0.35 * front_lip))

    # 6) Specular vertical curved glass highlights across the transparent mug interior
    #    (left bold vertical reflection ribbon + subtle right rim catchlight)
    in_glass = smoothstep(2.0, -3.0, sdf_in) * smoothstep(176.0 * ss, 168.0 * ss, y) * smoothstep(68.0 * ss, 78.0 * ss, y)
    t_y = clamp01((y - 66.0 * ss) / (132.0 * ss))
    left_curve_x = cx - (42.0 - 8.5 * t_y) * ss
    right_curve_x = cx + (45.0 - 9.0 * t_y) * ss

    spec_left = np.exp(-((x - left_curve_x) / (6.8 * ss)) ** 2) * 0.42
    spec_left_sharp = np.exp(-((x - (left_curve_x - 2.0 * ss)) / (2.2 * ss)) ** 2) * 0.35
    spec_right = np.exp(-((x - right_curve_x) / (3.2 * ss)) ** 2) * 0.24
    # Subtle glass tint vignette near inner edges (Fresnel)
    fresnel = smoothstep(-16.0 * ss, 0.0, sdf_in) * 0.16

    spec_total = clamp01((spec_left + spec_left_sharp + spec_right + fresnel) * in_glass)
    spec_col = np.array([1.0, 0.98, 0.92], dtype=np.float32) * np.ones_like(rgb)
    rgb, alpha = composite_over(rgb, alpha, spec_col, spec_total)

    # Small brass rivets where handle attaches to collar/rim
    rgb, alpha = add_rivet(rgb, alpha, x, y, 165.0 * ss, 102.0 * ss, 4.2 * ss)
    rgb, alpha = add_rivet(rgb, alpha, x, y, 161.0 * ss, 178.0 * ss, 4.5 * ss)

    return to_pil_downsampled(rgb, alpha, tw, th)


# ---------------------------------------------------------------------------
# PART 2: 32 Crisp Vintage Icons (128x128 RGBA, 4x Supersampled -> 512x512)
# ---------------------------------------------------------------------------

# Shared icon palette (warm brass gold, vintage cream, espresso ink, rich botanical accents)
C_INK = hex_rgba255("#23150E", 255)
C_GOLD_HI = hex_rgba255("#F7E2A2", 255)
C_GOLD = hex_rgba255("#D6A954", 255)
C_GOLD_DK = hex_rgba255("#9B6F2A", 255)
C_BRONZE = hex_rgba255("#69431C", 255)
C_CREAM = hex_rgba255("#F5E8CD", 255)
C_CREAM_DK = hex_rgba255("#D7BE94", 255)
C_ESPRESSO = hex_rgba255("#3E2315", 255)
C_COFFEE = hex_rgba255("#6B3D22", 255)
C_COFFEE_LT = hex_rgba255("#9A5E35", 255)
C_EMERALD = hex_rgba255("#337A58", 255)
C_EMERALD_LT = hex_rgba255("#5FB282", 255)
C_EMERALD_DK = hex_rgba255("#1E4C36", 255)
C_CRIMSON = hex_rgba255("#A63830", 255)
C_CRIMSON_LT = hex_rgba255("#D45B4D", 255)
C_WATER = hex_rgba255("#7BB4C9", 255)
C_WATER_HI = hex_rgba255("#CFEAF4", 255)
C_WATER_DK = hex_rgba255("#43768C", 255)
C_AMBER = hex_rgba255("#D9892B", 255)
C_AMBER_HI = hex_rgba255("#F7C460", 255)
C_AMBER_DK = hex_rgba255("#9A5514", 255)
C_CITRUS = hex_rgba255("#E58E2E", 255)
C_CITRUS_HI = hex_rgba255("#FAD06B", 255)


def make_icon_canvas() -> Tuple[Image.Image, ImageDraw.ImageDraw]:
    img = Image.new("RGBA", (512, 512), (0, 0, 0, 0))
    return img, ImageDraw.Draw(img, "RGBA")


def finish_icon(img: Image.Image) -> Image.Image:
    """Adds a crisp subtle warm espresso drop shadow + outline polish, then LANCZOS downsamples 512->128."""
    # Extract silhouette alpha for soft grounding shadow
    a = img.getchannel("A")
    shadow = Image.new("RGBA", img.size, (26, 15, 9, 0))
    sh_a = a.filter(ImageFilter.GaussianBlur(radius=9))
    sh_a = sh_a.point(lambda p: int(p * 0.55))
    shadow.putalpha(sh_a)

    # Shift shadow slightly downward
    shifted = Image.new("RGBA", img.size, (0, 0, 0, 0))
    shifted.paste(shadow, (0, 10))
    comp = Image.alpha_composite(shifted, img)
    return comp.resize((128, 128), Image.Resampling.LANCZOS)


def draw_outlined_poly(
    draw: ImageDraw.ImageDraw,
    pts: Iterable[Tuple[float, float]],
    fill: Tuple[int, int, int, int],
    outline: Tuple[int, int, int, int] = C_INK,
    width: int = 12,
) -> None:
    pts_list = list(pts)
    draw.polygon(pts_list, fill=fill)
    draw.line(pts_list + [pts_list[0]], fill=outline, width=width, joint="curve")


def draw_star_pts(cx: float, cy: float, r_out: float, r_in: float, points: int = 5, rot_deg: float = -90.0):
    pts = []
    for i in range(points * 2):
        ang = math.radians(rot_deg + i * (180.0 / points))
        r = r_out if i % 2 == 0 else r_in
        pts.append((cx + math.cos(ang) * r, cy + math.sin(ang) * r))
    return pts


def draw_leaf(
    draw: ImageDraw.ImageDraw,
    cx: float,
    cy: float,
    length: float,
    width: float,
    angle_deg: float,
    fill: Tuple[int, int, int, int],
    fill_hi: Tuple[int, int, int, int],
    vein: Tuple[int, int, int, int] = C_GOLD_HI,
) -> None:
    rad = math.radians(angle_deg)
    ca, sa = math.cos(rad), math.sin(rad)

    def rot(px: float, py: float) -> Tuple[float, float]:
        return (cx + px * ca - py * sa, cy + px * sa + py * ca)

    steps = 20
    top_pts = []
    bot_pts = []
    for i in range(steps + 1):
        t = i / steps
        lx = (t - 0.5) * length
        ly = math.sin(t * math.pi) ** 0.85 * (width * 0.5)
        top_pts.append(rot(lx, -ly))
        bot_pts.append(rot(lx, ly))
    poly = top_pts + list(reversed(bot_pts))
    draw.polygon(poly, fill=fill)
    # Lighter upper half of leaf
    half_poly = top_pts + [rot((0.5 - i / steps) * length, 0.0) for i in range(steps + 1)]
    draw.polygon(half_poly, fill=fill_hi)
    draw.line(poly + [poly[0]], fill=C_INK, width=10, joint="curve")
    # Center vein + side veins
    draw.line([rot(-length * 0.44, 0), rot(length * 0.36, 0)], fill=vein, width=7)
    for frac in (-0.18, 0.04, 0.22):
        draw.line([rot(length * frac, 0), rot(length * (frac + 0.14), -width * 0.24)], fill=vein, width=5)
        draw.line([rot(length * frac, 0), rot(length * (frac + 0.14), width * 0.24)], fill=vein, width=5)


def draw_droplet(
    draw: ImageDraw.ImageDraw,
    cx: float,
    top_y: float,
    bot_y: float,
    rx: float,
    fill: Tuple[int, int, int, int],
    fill_hi: Tuple[int, int, int, int],
    fill_dk: Tuple[int, int, int, int],
) -> None:
    pts = []
    h = bot_y - top_y
    steps = 40
    for i in range(steps + 1):
        t = i / steps  # 0 at tip, 1 at bottom
        y = top_y + t * h
        # Classic teardrop profile
        w = rx * (math.sin(t * math.pi) ** 0.72) * (0.35 + 0.85 * (t ** 0.55))
        if t > 0.72:
            # Smooth hemispherical bottom
            u = (t - 0.72) / 0.28
            w = rx * math.sqrt(max(0.0, 1.0 - u * u))
        pts.append((cx + w, y))
    for i in range(steps, -1, -1):
        t = i / steps
        y = top_y + t * h
        w = rx * (math.sin(t * math.pi) ** 0.72) * (0.35 + 0.85 * (t ** 0.55))
        if t > 0.72:
            u = (t - 0.72) / 0.28
            w = rx * math.sqrt(max(0.0, 1.0 - u * u))
        pts.append((cx - w, y))
    draw.polygon(pts, fill=fill)
    # Lower crescent shading
    draw.arc([cx - rx * 0.82, bot_y - rx * 1.55, cx + rx * 0.82, bot_y - 12], 15, 165, fill=fill_dk, width=18)
    # Crisp curved specular highlight on upper-left
    draw.arc([cx - rx * 0.65, top_y + h * 0.34, cx + rx * 0.20, bot_y - h * 0.16], 155, 235, fill=fill_hi, width=16)
    draw.line(pts + [pts[0]], fill=C_INK, width=12, joint="curve")


# --- HUD & Action Icons (13) ---

def ico_book() -> Image.Image:
    img, d = make_icon_canvas()
    # Open vintage leather-bound railway recipe book with brass clasps & crimson bookmark
    # Back leather cover
    d.rounded_rectangle([54, 128, 458, 404], radius=24, fill=C_BRONZE, outline=C_INK, width=12)
    # Left page stack
    d.polygon([(78, 114), (252, 134), (252, 384), (78, 368)], fill=C_CREAM, outline=C_INK, width=10)
    # Right page stack
    d.polygon([(434, 114), (260, 134), (260, 384), (434, 368)], fill=C_CREAM_DK, outline=C_INK, width=10)
    # Subtle inner spine shadow
    d.line([(256, 132), (256, 392)], fill=C_INK, width=12)
    # Recipe lines on left & right pages
    for ly in (180, 224, 268, 312):
        d.line([(114, ly), (222, ly + 10)], fill=C_BRONZE, width=10)
    for ly in (180, 224, 268):
        d.line([(290, ly + 10), (398, ly)], fill=C_BRONZE, width=10)
    # Gold bookmark ribbon hanging from center
    draw_outlined_poly(d, [(236, 136), (276, 136), (276, 444), (256, 412), (236, 444)], C_CRIMSON, C_INK, 10)
    # Brass corner clasps
    for bx, by in ((66, 384), (446, 384)):
        d.ellipse([bx - 16, by - 16, bx + 16, by + 16], fill=C_GOLD, outline=C_INK, width=8)
    return finish_icon(img)


def ico_shop() -> Image.Image:
    img, d = make_icon_canvas()
    # Vintage railway café stall awning + warm wood counter
    # Counter body
    d.rounded_rectangle([88, 224, 424, 434], radius=16, fill=C_COFFEE, outline=C_INK, width=12)
    # Warm glowing shop window
    d.rounded_rectangle([126, 256, 286, 368], radius=12, fill=C_GOLD_HI, outline=C_INK, width=10)
    d.line([(206, 256), (206, 368)], fill=C_BRONZE, width=8)
    d.line([(126, 312), (286, 312)], fill=C_BRONZE, width=8)
    # Brass door on right
    d.rounded_rectangle([314, 256, 394, 426], radius=10, fill=C_ESPRESSO, outline=C_INK, width=10)
    d.ellipse([328, 336, 346, 354], fill=C_GOLD_HI, outline=C_INK, width=4)
    # Striped scalloped vintage emerald & cream awning
    stripes = 5
    left_x, right_x = 64, 448
    sw = (right_x - left_x) / stripes
    for i in range(stripes):
        x0 = left_x + i * sw
        x1 = x0 + sw
        col = C_EMERALD if i % 2 == 0 else C_CREAM
        top_x0 = 96 + i * ((416 - 96) / stripes)
        top_x1 = 96 + (i + 1) * ((416 - 96) / stripes)
        d.polygon([(top_x0, 92), (top_x1, 92), (x1, 206), (x0, 206)], fill=col)
        d.pieslice([x0, 170, x1, 244], 0, 180, fill=col, outline=C_INK, width=10)
        d.line([(top_x0, 92), (x0, 206)], fill=C_INK, width=10)
    d.line([(416, 92), (448, 206)], fill=C_INK, width=10)
    d.rounded_rectangle([86, 76, 426, 108], radius=12, fill=C_GOLD, outline=C_INK, width=10)
    # Base plinth
    d.rounded_rectangle([66, 412, 446, 448], radius=12, fill=C_GOLD, outline=C_INK, width=10)
    return finish_icon(img)


def ico_pause() -> Image.Image:
    img, d = make_icon_canvas()
    # Two bold beveled brushed-brass pause bars with subtle rivets
    for x0 in (122, 294):
        x1 = x0 + 96
        d.rounded_rectangle([x0, 96, x1, 416], radius=22, fill=C_GOLD, outline=C_INK, width=12)
        d.rounded_rectangle([x0 + 14, 112, x0 + 44, 400], radius=10, fill=C_GOLD_HI)
        d.rounded_rectangle([x1 - 28, 112, x1 - 12, 400], radius=8, fill=C_GOLD_DK)
        # Top and bottom micro-rivets
        for ry in (132, 380):
            d.ellipse([x0 + 48 - 10, ry - 10, x0 + 48 + 10, ry + 10], fill=C_CREAM, outline=C_INK, width=5)
    return finish_icon(img)


def ico_star() -> Image.Image:
    img, d = make_icon_canvas()
    cx, cy = 256, 266
    pts = draw_star_pts(cx, cy, 198, 86, 5, -90)
    # Faceted antique gold star
    d.polygon(pts, fill=C_GOLD)
    for i in range(5):
        p_out = pts[i * 2]
        p_next_in = pts[i * 2 + 1]
        p_prev_in = pts[(i * 2 - 1) % 10]
        d.polygon([(cx, cy), p_prev_in, p_out], fill=C_GOLD_HI if i in (0, 4) else C_GOLD)
        d.polygon([(cx, cy), p_out, p_next_in], fill=C_GOLD_DK if i in (1, 2) else C_GOLD)
    d.line(pts + [pts[0]], fill=C_INK, width=14, joint="curve")
    # Center highlight pip
    d.ellipse([cx - 18, cy - 18, cx + 18, cy + 18], fill=C_GOLD_HI)
    return finish_icon(img)


def ico_coin() -> Image.Image:
    img, d = make_icon_canvas()
    cx, cy = 256, 256
    # Outer milled gold rim
    d.ellipse([66, 66, 446, 446], fill=C_GOLD_DK, outline=C_INK, width=14)
    d.ellipse([86, 86, 426, 426], fill=C_GOLD, outline=C_BRONZE, width=10)
    # Diagonal metallic sheen
    d.pieslice([86, 86, 426, 426], 195, 290, fill=C_GOLD_HI)
    # Inner recessed coin face
    d.ellipse([116, 116, 396, 396], fill=C_GOLD, outline=C_GOLD_DK, width=8)
    # Embossed 4-point railway star/diamond emblem inside coin
    pts = draw_star_pts(cx, cy, 94, 42, 4, -90)
    draw_outlined_poly(d, pts, C_GOLD_HI, C_BRONZE, 8)
    # Small rim ticks
    for k in range(12):
        ang = math.radians(k * 30)
        x0, y0 = cx + math.cos(ang) * 150, cy + math.sin(ang) * 150
        x1, y1 = cx + math.cos(ang) * 162, cy + math.sin(ang) * 162
        d.line([(x0, y0), (x1, y1)], fill=C_BRONZE, width=6)
    return finish_icon(img)


def ico_clock() -> Image.Image:
    img, d = make_icon_canvas()
    cx, cy = 256, 274
    # Pocket watch top crown & brass ring
    d.ellipse([212, 46, 300, 126], outline=C_INK, width=22)
    d.ellipse([212, 46, 300, 126], outline=C_GOLD, width=10)
    d.rounded_rectangle([232, 92, 280, 134], radius=8, fill=C_GOLD, outline=C_INK, width=10)
    # Brass watch case
    d.ellipse([78, 96, 434, 452], fill=C_GOLD, outline=C_INK, width=14)
    # Cream clock dial
    d.ellipse([112, 130, 400, 418], fill=C_CREAM, outline=C_BRONZE, width=10)
    # 12 hour ticks
    for k in range(12):
        ang = math.radians(k * 30 - 90)
        r0 = 104 if k % 3 == 0 else 116
        r1 = 130
        d.line(
            [(cx + math.cos(ang) * r0, cy + math.sin(ang) * r0), (cx + math.cos(ang) * r1, cy + math.sin(ang) * r1)],
            fill=C_INK,
            width=12 if k % 3 == 0 else 7,
        )
    # Hands at 10:10
    d.line([(cx, cy), (cx - 64, cy - 42)], fill=C_INK, width=16)
    d.line([(cx, cy), (cx + 76, cy - 58)], fill=C_CRIMSON, width=12)
    d.ellipse([cx - 18, cy - 18, cx + 18, cy + 18], fill=C_GOLD_HI, outline=C_INK, width=8)
    return finish_icon(img)


def ico_moon() -> Image.Image:
    img, d = make_icon_canvas()
    # Golden crescent moon using clean mask subtraction
    mask_full = Image.new("L", (512, 512), 0)
    md = ImageDraw.Draw(mask_full)
    md.ellipse([78, 76, 416, 414], fill=255)
    md.ellipse([168, 52, 464, 348], fill=0)

    # Shaded crescent fill
    moon_layer = Image.new("RGBA", (512, 512), (0, 0, 0, 0))
    mld = ImageDraw.Draw(moon_layer, "RGBA")
    mld.ellipse([78, 76, 416, 414], fill=C_GOLD)
    mld.ellipse([94, 92, 370, 368], fill=C_GOLD_HI)
    # Outline via dilated mask
    outline_mask = mask_full.filter(ImageFilter.MaxFilter(25))
    outline_layer = Image.new("RGBA", (512, 512), C_INK)
    outline_layer.putalpha(outline_mask)
    moon_layer.putalpha(mask_full)
    img = Image.alpha_composite(img, outline_layer)
    img = Image.alpha_composite(img, moon_layer)
    d = ImageDraw.Draw(img, "RGBA")

    # Two twinkling brass stars
    for sx, sy, sr in ((356, 134, 44), (414, 232, 28)):
        pts = draw_star_pts(sx, sy, sr, sr * 0.34, 4, -90)
        draw_outlined_poly(d, pts, C_GOLD_HI, C_INK, 9)
    return finish_icon(img)


def ico_rain() -> Image.Image:
    img, d = make_icon_canvas()
    # Vintage cream-silver cloud
    cloud_circles = [(154, 206, 72), (242, 166, 92), (344, 204, 72), (250, 224, 76)]
    # Dark outline pass
    for cx, cy, r in cloud_circles:
        d.ellipse([cx - r - 12, cy - r - 12, cx + r + 12, cy + r + 12], fill=C_INK)
    d.rounded_rectangle([136, 210, 364, 288], radius=34, fill=C_INK)
    # Cream fill pass
    for cx, cy, r in cloud_circles:
        d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=C_CREAM)
    d.rounded_rectangle([148, 210, 352, 276], radius=28, fill=C_CREAM)
    # Lower cloud shade
    d.rounded_rectangle([132, 240, 372, 276], radius=22, fill=C_CREAM_DK)

    # 3 crisp angled shimmering rain droplets
    for rx, ry in ((162, 316), (254, 336), (346, 316)):
        draw_droplet(d, rx, ry, ry + 114, 30, C_WATER, C_WATER_HI, C_WATER_DK)
    return finish_icon(img)


def ico_snow() -> Image.Image:
    img, d = make_icon_canvas()
    cx, cy = 256, 256
    # Crisp 6-spoke crystalline snowflake (outline pass then bright cream-ice pass)
    for is_outline in (True, False):
        col = C_INK if is_outline else C_WATER_HI
        w_main = 34 if is_outline else 18
        w_branch = 26 if is_outline else 12
        for k in range(6):
            ang = math.radians(k * 60 - 90)
            ca, sa = math.cos(ang), math.sin(ang)
            x1, y1 = cx + ca * 182, cy + sa * 182
            d.line([(cx, cy), (x1, y1)], fill=col, width=w_main)
            # Chevrons at two radii
            for frac, blen in ((0.48, 48), (0.74, 42)):
                bx, by = cx + ca * (182 * frac), cy + sa * (182 * frac)
                for side in (-1, 1):
                    bang = ang + side * math.radians(52)
                    d.line(
                        [(bx, by), (bx + math.cos(bang) * blen, by + math.sin(bang) * blen)],
                        fill=col,
                        width=w_branch,
                    )
            # End crystal pip
            r_pip = 18 if is_outline else 10
            d.ellipse([x1 - r_pip, y1 - r_pip, x1 + r_pip, y1 + r_pip], fill=col)
    # Center golden-ice jewel
    d.ellipse([cx - 34, cy - 34, cx + 34, cy + 34], fill=C_WATER, outline=C_INK, width=10)
    d.ellipse([cx - 14, cy - 14, cx + 14, cy + 14], fill=C_CREAM)
    return finish_icon(img)


def ico_fog() -> Image.Image:
    img, d = make_icon_canvas()
    # Stylized drifting vintage railway mist ribbons with curled ends
    ribbons = [
        (78, 146, 350, C_CREAM),
        (146, 240, 434, C_CREAM_DK),
        (74, 334, 376, C_CREAM),
    ]
    for x0, y0, x1, col in ribbons:
        # Wavy ribbon polyline
        pts = []
        for i in range(25):
            t = i / 24.0
            px = x0 + (x1 - x0) * t
            py = y0 + math.sin(t * math.pi * 2.0) * 18.0
            pts.append((px, py))
        d.line(pts, fill=C_INK, width=54, joint="curve")
        # Rounded endcaps outline
        for ex, ey in (pts[0], pts[-1]):
            d.ellipse([ex - 27, ey - 27, ex + 27, ey + 27], fill=C_INK)
        d.line(pts, fill=col, width=32, joint="curve")
        for ex, ey in (pts[0], pts[-1]):
            d.ellipse([ex - 16, ey - 16, ex + 16, ey + 16], fill=col)
        # Warm brass highlight strand
        hl_pts = [(px, py - 5) for (px, py) in pts[2:-2]]
        d.line(hl_pts, fill=C_GOLD_HI, width=8, joint="curve")
    return finish_icon(img)


def ico_dump() -> Image.Image:
    img, d = make_icon_canvas()
    # Vintage tilted mug pouring out liquid with a bold crimson-gold discard splash
    # Pouring splash stream at bottom-left
    draw_droplet(d, 134, 280, 444, 42, C_CRIMSON, C_CRIMSON_LT, hex_rgba255("#6E1E1A"))
    draw_droplet(d, 214, 356, 452, 24, C_CRIMSON, C_CRIMSON_LT, hex_rgba255("#6E1E1A"))

    # Tilted mug rotated ~-42 degrees
    mug = Image.new("RGBA", (512, 512), (0, 0, 0, 0))
    md = ImageDraw.Draw(mug, "RGBA")
    # Handle
    md.arc([314, 152, 412, 266], -90, 90, fill=C_INK, width=38)
    md.arc([314, 152, 412, 266], -90, 90, fill=C_GOLD, width=18)
    # Mug body
    md.rounded_rectangle([168, 124, 344, 316], radius=28, fill=C_CREAM, outline=C_INK, width=14)
    # Brass band on mug
    md.rectangle([176, 250, 336, 282], fill=C_GOLD, outline=C_INK, width=8)
    # Dark opening at top
    md.ellipse([172, 108, 340, 156], fill=C_ESPRESSO, outline=C_INK, width=12)
    mug = mug.rotate(48, resample=Image.Resampling.BICUBIC, center=(268, 224))
    img = Image.alpha_composite(img, mug)
    return finish_icon(img)


def ico_ice() -> Image.Image:
    img, d = make_icon_canvas()
    # Two stacked faceted crystalline ice cubes
    def draw_cube(cx: float, cy: float, size: float, rot: float):
        c_img = Image.new("RGBA", (512, 512), (0, 0, 0, 0))
        cd = ImageDraw.Draw(c_img, "RGBA")
        r = size * 0.5
        cd.rounded_rectangle([cx - r, cy - r, cx + r, cy + r], radius=size * 0.18, fill=C_WATER, outline=C_INK, width=14)
        # Inner bright frost facet
        cd.rounded_rectangle(
            [cx - r * 0.78, cy - r * 0.78, cx + r * 0.62, cy + r * 0.56],
            radius=size * 0.12,
            fill=C_WATER_HI,
        )
        # Diagonal crystal glint
        cd.polygon(
            [(cx - r * 0.6, cy - r * 0.65), (cx + r * 0.1, cy - r * 0.65), (cx - r * 0.6, cy + r * 0.05)],
            fill=(255, 255, 255, 210),
        )
        # Lower shadow edge
        cd.arc([cx - r * 0.85, cy - r * 0.85, cx + r * 0.85, cy + r * 0.85], 20, 110, fill=C_WATER_DK, width=14)
        return c_img.rotate(rot, resample=Image.Resampling.BICUBIC, center=(cx, cy))

    img = Image.alpha_composite(img, draw_cube(306, 200, 178, 16))
    img = Image.alpha_composite(img, draw_cube(202, 314, 192, -12))
    return finish_icon(img)


def ico_relaxed() -> Image.Image:
    img, d = make_icon_canvas()
    # Cozy steaming vintage café teacup on saucer with warm curling steam wisps
    # Steam curls
    for sx, h_off in ((188, 0), (256, -24), (324, 6)):
        pts = []
        for i in range(20):
            t = i / 19.0
            px = sx + math.sin(t * math.pi * 2.0) * 16.0
            py = 204 + h_off - t * 116.0
            pts.append((px, py))
        d.line(pts, fill=C_INK, width=24, joint="curve")
        d.line(pts, fill=C_GOLD_HI, width=11, joint="curve")
    # Saucer
    d.ellipse([72, 366, 424, 434], fill=C_GOLD, outline=C_INK, width=14)
    d.ellipse([110, 380, 386, 416], fill=C_GOLD_DK)
    # Handle
    d.arc([326, 246, 434, 344], -85, 95, fill=C_INK, width=36)
    d.arc([326, 246, 434, 344], -85, 95, fill=C_GOLD, width=16)
    # Rounded teacup body
    d.pieslice([104, 180, 376, 404], 0, 180, fill=C_CREAM, outline=C_INK, width=14)
    d.rectangle([104, 224, 376, 294], fill=C_CREAM)
    d.line([(104, 224), (104, 294)], fill=C_INK, width=14)
    d.line([(376, 224), (376, 294)], fill=C_INK, width=14)
    # Decorative emerald band on teacup
    d.arc([114, 190, 366, 390], 18, 162, fill=C_EMERALD, width=16)
    # Warm tea surface rim
    d.ellipse([104, 198, 376, 254], fill=C_COFFEE_LT, outline=C_INK, width=12)
    return finish_icon(img)


# --- Ingredient Icons (19) ---

def ico_espresso() -> Image.Image:
    img, d = make_icon_canvas()
    # Pair of glossy roasted espresso coffee beans with signature S-crease
    def draw_bean(cx: float, cy: float, rx: float, ry: float, rot: float):
        b = Image.new("RGBA", (512, 512), (0, 0, 0, 0))
        bd = ImageDraw.Draw(b, "RGBA")
        bd.ellipse([cx - rx, cy - ry, cx + rx, cy + ry], fill=C_ESPRESSO, outline=C_INK, width=14)
        # Warm roasted coffee highlight on left lobe
        bd.ellipse([cx - rx * 0.78, cy - ry * 0.76, cx + rx * 0.15, cy + ry * 0.70], fill=C_COFFEE)
        bd.arc([cx - rx * 0.72, cy - ry * 0.68, cx + rx * 0.45, cy + ry * 0.60], 140, 240, fill=C_COFFEE_LT, width=18)
        # Classic S-shaped central bean crease
        pts = []
        for i in range(25):
            t = (i / 24.0) * 2.0 - 1.0
            px = cx + math.sin(t * math.pi) * (rx * 0.22)
            py = cy + t * (ry * 0.82)
            pts.append((px, py))
        bd.line(pts, fill=C_INK, width=18, joint="curve")
        bd.line([(px + 6, py) for (px, py) in pts], fill=C_GOLD_DK, width=5, joint="curve")
        return b.rotate(rot, resample=Image.Resampling.BICUBIC, center=(cx, cy))

    img = Image.alpha_composite(img, draw_bean(316, 224, 96, 134, 24))
    img = Image.alpha_composite(img, draw_bean(204, 294, 104, 146, -22))
    return finish_icon(img)


def ico_filter() -> Image.Image:
    img, d = make_icon_canvas()
    # Vintage pour-over brass & ceramic V60 dripper cone with falling golden-amber coffee drop
    # Falling drop
    draw_droplet(d, 256, 336, 456, 38, C_COFFEE_LT, C_GOLD_HI, C_ESPRESSO)
    # Dripper base collar
    d.rounded_rectangle([126, 274, 386, 314], radius=16, fill=C_GOLD, outline=C_INK, width=12)
    # Ceramic filter cone
    draw_outlined_poly(d, [(92, 108), (420, 108), (308, 282), (204, 282)], C_CREAM, C_INK, 14)
    # Side shading & ribbed filter lines
    d.polygon([(276, 114), (408, 114), (302, 276), (256, 276)], fill=C_CREAM_DK)
    for dx0, dx1 in ((152, 224), (210, 244), (268, 266), (326, 286)):
        d.line([(dx0, 122), (dx1, 268)], fill=C_BRONZE, width=7)
    # Brass top rim & coffee pool
    d.ellipse([90, 84, 422, 136], fill=C_COFFEE, outline=C_INK, width=12)
    d.arc([90, 84, 422, 136], 0, 180, fill=C_GOLD_HI, width=8)
    # Handle on right
    d.arc([340, 144, 444, 254], -75, 85, fill=C_INK, width=32)
    d.arc([340, 144, 444, 254], -75, 85, fill=C_GOLD, width=14)
    return finish_icon(img)


def ico_black_tea() -> Image.Image:
    img, d = make_icon_canvas()
    # Vintage tea bag silhouette with brass-gold tag + warm amber infusion leaf
    # String loop
    d.arc([168, 56, 356, 224], 180, 355, fill=C_INK, width=18)
    d.arc([168, 56, 356, 224], 180, 355, fill=C_GOLD_HI, width=8)
    # Tea bag sachet body
    bag_pts = [(134, 152), (294, 152), (324, 206), (324, 426), (104, 426), (104, 206)]
    draw_outlined_poly(d, bag_pts, C_CREAM, C_INK, 14)
    # Rich amber-mahogany steeped tea fill inside lower bag
    tea_pts = [(116, 266), (312, 266), (312, 414), (116, 414)]
    d.polygon(tea_pts, fill=C_AMBER_DK)
    d.rectangle([116, 266, 312, 294], fill=C_AMBER)
    # Small tea leaf motif on bag
    draw_leaf(d, 214, 340, 118, 62, -32, C_COFFEE, C_AMBER_HI, C_CREAM)
    # Hanging brass-bordered tag on right
    d.rounded_rectangle([326, 224, 434, 326], radius=16, fill=C_GOLD, outline=C_INK, width=12)
    d.rounded_rectangle([344, 242, 416, 308], radius=10, fill=C_CRIMSON, outline=C_BRONZE, width=6)
    return finish_icon(img)


def ico_green_tea() -> Image.Image:
    img, d = make_icon_canvas()
    # Two lush overlapping emerald-jade green tea leaves joined cleanly to a curved stem
    stem_pts = [(134, 412), (174, 376), (222, 326), (256, 286)]
    d.line(stem_pts, fill=C_INK, width=28, joint="curve")
    d.line(stem_pts, fill=C_EMERALD_DK, width=14, joint="curve")
    # Branch stem to upper-left leaf
    d.line([(212, 336), (210, 272)], fill=C_INK, width=22)
    d.line([(212, 336), (210, 272)], fill=C_EMERALD_DK, width=10)
    # Back leaf
    draw_leaf(d, 198, 214, 240, 130, -118, C_EMERALD_DK, C_EMERALD, C_GOLD_HI)
    # Front bright jade leaf
    draw_leaf(d, 314, 268, 276, 148, -30, C_EMERALD, C_EMERALD_LT, C_GOLD_HI)
    return finish_icon(img)


def ico_cocoa() -> Image.Image:
    img, d = make_icon_canvas()
    # Rich vintage dark chocolate bar squares + glossy cocoa sheen
    bar = Image.new("RGBA", (512, 512), (0, 0, 0, 0))
    bd = ImageDraw.Draw(bar, "RGBA")
    bd.rounded_rectangle([106, 86, 406, 426], radius=24, fill=C_ESPRESSO, outline=C_INK, width=14)
    # 2x3 beveled chocolate squares
    for row in range(3):
        for col in range(2):
            x0 = 128 + col * 132
            y0 = 108 + row * 100
            x1 = x0 + 116
            y1 = y0 + 84
            bd.rounded_rectangle([x0, y0, x1, y1], radius=10, fill=C_COFFEE, outline=C_INK, width=6)
            bd.rounded_rectangle([x0 + 12, y0 + 10, x1 - 12, y1 - 14], radius=6, fill=C_COFFEE_LT)
            bd.line([(x0 + 14, y0 + 14), (x1 - 16, y0 + 14)], fill=C_GOLD_HI, width=5)
    # Vintage gold foil wrapper folded diagonally across bottom
    bd.polygon([(92, 316), (420, 266), (420, 434), (92, 434)], fill=C_GOLD, outline=C_INK, width=12)
    bd.polygon([(98, 336), (414, 286), (414, 428), (98, 428)], fill=C_CRIMSON)
    bd.line([(98, 336), (414, 286)], fill=C_GOLD_HI, width=12)
    bar = bar.rotate(-12, resample=Image.Resampling.BICUBIC, center=(256, 256))
    img = Image.alpha_composite(img, bar)
    return finish_icon(img)


def ico_water() -> Image.Image:
    img, d = make_icon_canvas()
    # Crisp vintage water droplet with subtle brass-blue ripple rings beneath
    d.ellipse([104, 384, 408, 444], outline=C_INK, width=16)
    d.ellipse([104, 384, 408, 444], outline=C_WATER_HI, width=8)
    draw_droplet(d, 256, 68, 406, 118, C_WATER, C_WATER_HI, C_WATER_DK)
    return finish_icon(img)


def ico_milk() -> Image.Image:
    img, d = make_icon_canvas()
    # Classic vintage glass milk bottle with creamy fill and brass-foil cap
    bottle_pts = [
        (202, 110), (310, 110),
        (314, 174), (366, 232),
        (366, 422), (344, 444),
        (168, 444), (146, 422),
        (146, 232), (198, 174),
    ]
    # Glass bottle silhouette
    draw_outlined_poly(d, bottle_pts, C_WATER_HI, C_INK, 14)
    # Creamy warm milk filling lower 70%
    milk_pts = [(158, 236), (354, 236), (354, 418), (338, 432), (174, 432), (158, 418)]
    d.polygon(milk_pts, fill=C_CREAM)
    d.ellipse([158, 222, 354, 254], fill=(255, 252, 244, 255), outline=C_CREAM_DK, width=5)
    # Right side gentle cream shading
    d.rectangle([310, 240, 352, 428], fill=C_CREAM_DK)
    # Vertical glass specular highlight
    d.line([(186, 250), (186, 406)], fill=(255, 255, 255, 230), width=14)
    # Redrawn crisp outer bottle outline
    d.line(bottle_pts + [bottle_pts[0]], fill=C_INK, width=14, joint="curve")
    # Brass foil milk bottle cap
    d.rounded_rectangle([188, 72, 324, 118], radius=14, fill=C_GOLD, outline=C_INK, width=12)
    d.line([(204, 88), (308, 88)], fill=C_GOLD_HI, width=7)
    return finish_icon(img)


def ico_foam() -> Image.Image:
    img, d = make_icon_canvas()
    # Fluffy microfoam cloud peak with delicate espresso-gold latte swirl
    circles = [(150, 298, 86), (256, 224, 118), (362, 298, 84), (256, 314, 98)]
    for cx, cy, r in circles:
        d.ellipse([cx - r - 13, cy - r - 13, cx + r + 13, cy + r + 13], fill=C_INK)
    d.rounded_rectangle([90, 286, 422, 398], radius=48, fill=C_INK)
    for cx, cy, r in circles:
        d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=C_CREAM)
    d.rounded_rectangle([104, 290, 408, 384], radius=40, fill=C_CREAM)
    # Soft caramel underside shading
    d.rounded_rectangle([118, 344, 394, 384], radius=24, fill=C_CREAM_DK)
    # Soft warm highlight along upper foam crest
    d.arc([160, 128, 352, 314], 200, 320, fill=(255, 253, 248, 255), width=14)
    # Delicate golden latte-art spiral on the foam
    pts = []
    for i in range(45):
        t = i / 44.0
        ang = t * math.pi * 2.8
        rad = 10.0 + t * 58.0
        pts.append((256 + math.cos(ang) * rad, 274 + math.sin(ang) * rad * 0.72))
    d.line(pts, fill=C_COFFEE_LT, width=12, joint="curve")
    return finish_icon(img)


def ico_oat_milk() -> Image.Image:
    img, d = make_icon_canvas()
    # Golden oat grain stalk crossed with a creamy oat-milk drop
    # Creamy oat drop on right
    draw_droplet(d, 312, 160, 434, 92, C_CREAM, (255, 252, 244, 255), C_CREAM_DK)
    # Golden oat stalk arching up left side
    stalk_pts = [(118, 434), (146, 326), (192, 212), (242, 92)]
    d.line(stalk_pts, fill=C_INK, width=24, joint="curve")
    d.line(stalk_pts, fill=C_GOLD_DK, width=10, joint="curve")
    # Plump golden oat kernels along the stalk
    kernels = [
        (164, 314, -55), (206, 326, 25),
        (188, 240, -52), (232, 250, 25),
        (214, 168, -48), (254, 178, 22),
        (246, 108, -14),
    ]
    for kx, ky, kang in kernels:
        draw_leaf(d, kx, ky, 76, 40, kang, C_GOLD, C_GOLD_HI, C_BRONZE)
    return finish_icon(img)


def ico_cream() -> Image.Image:
    img, d = make_icon_canvas()
    # Classic tiered whipped cream rosette peak in warm ivory & caramel shading
    tiers = [
        (256, 362, 172, 62),
        (256, 290, 134, 54),
        (256, 224, 96, 46),
    ]
    for cx, cy, rx, ry in tiers:
        d.ellipse([cx - rx, cy - ry, cx + rx, cy + ry], fill=C_CREAM, outline=C_INK, width=14)
        d.arc([cx - rx + 12, cy - ry + 10, cx + rx - 12, cy + ry - 10], 15, 165, fill=C_CREAM_DK, width=18)
        d.arc([cx - rx + 18, cy - ry + 14, cx + rx - 18, cy + ry - 14], 200, 315, fill=(255, 253, 248, 255), width=12)
    # Curly swirl tip at very top
    tip = [(186, 206), (222, 118), (294, 78), (274, 146), (326, 206)]
    draw_outlined_poly(d, tip, C_CREAM, C_INK, 14)
    d.line([(216, 192), (242, 134), (274, 102)], fill=(255, 253, 248, 255), width=10)
    return finish_icon(img)


def ico_cinnamon() -> Image.Image:
    img, d = make_icon_canvas()
    # Two crossed rolled Ceylon cinnamon quills tied with warm twine
    def draw_stick(rot: float):
        s = Image.new("RGBA", (512, 512), (0, 0, 0, 0))
        sd = ImageDraw.Draw(s, "RGBA")
        sd.rounded_rectangle([84, 214, 428, 298], radius=26, fill=C_COFFEE, outline=C_INK, width=14)
        # Bark highlight & grain lines
        sd.line([(114, 236), (398, 236)], fill=C_AMBER, width=12)
        sd.line([(122, 266), (390, 266)], fill=C_ESPRESSO, width=8)
        # Rolled spiral end on right
        sd.ellipse([386, 214, 434, 298], fill=C_AMBER_DK, outline=C_INK, width=10)
        sd.arc([396, 228, 426, 284], 0, 320, fill=C_INK, width=7)
        return s.rotate(rot, resample=Image.Resampling.BICUBIC, center=(256, 256))

    img = Image.alpha_composite(img, draw_stick(-36))
    img = Image.alpha_composite(img, draw_stick(36))
    # Warm gold twine knot wrapping the intersection
    d = ImageDraw.Draw(img, "RGBA")
    d.rounded_rectangle([218, 214, 294, 298], radius=24, fill=C_GOLD, outline=C_INK, width=12)
    d.line([(234, 226), (278, 286)], fill=C_BRONZE, width=8)
    d.line([(278, 226), (234, 286)], fill=C_GOLD_HI, width=8)
    return finish_icon(img)


def ico_vanilla() -> Image.Image:
    img, d = make_icon_canvas()
    # Two dark aromatic vanilla bean pods behind a 5-petal cream vanilla orchid flower
    for ang, offset in ((-38, -28), (-16, 22)):
        p = Image.new("RGBA", (512, 512), (0, 0, 0, 0))
        pd = ImageDraw.Draw(p, "RGBA")
        pd.rounded_rectangle([74, 232 + offset, 438, 276 + offset], radius=20, fill=C_ESPRESSO, outline=C_INK, width=12)
        pd.line([(104, 246 + offset), (408, 246 + offset)], fill=C_COFFEE_LT, width=8)
        p = p.rotate(ang, resample=Image.Resampling.BICUBIC, center=(256, 256))
        img = Image.alpha_composite(img, p)

    d = ImageDraw.Draw(img, "RGBA")
    # 5-petal cream vanilla blossom
    cx, cy = 266, 266
    for k in range(5):
        ang = k * 72 - 90
        rad = math.radians(ang)
        px = cx + math.cos(rad) * 78
        py = cy + math.sin(rad) * 78
        draw_leaf(d, px, py, 144, 80, ang, C_CREAM_DK, C_CREAM, C_GOLD)
    # Warm golden flower heart
    d.ellipse([cx - 38, cy - 38, cx + 38, cy + 38], fill=C_GOLD, outline=C_INK, width=10)
    d.ellipse([cx - 18, cy - 18, cx + 18, cy + 18], fill=C_GOLD_HI)
    return finish_icon(img)


def ico_honey() -> Image.Image:
    img, d = make_icon_canvas()
    # Wooden honey dipper dripping a glossy golden-amber drop
    # Falling golden honey drop below dipper
    draw_droplet(d, 232, 314, 456, 46, C_AMBER, C_AMBER_HI, C_AMBER_DK)

    dip = Image.new("RGBA", (512, 512), (0, 0, 0, 0))
    dd = ImageDraw.Draw(dip, "RGBA")
    # Wooden handle extending up-right
    dd.rounded_rectangle([244, 196, 456, 234], radius=16, fill=C_COFFEE_LT, outline=C_INK, width=12)
    dd.line([(260, 208), (438, 208)], fill=C_GOLD_HI, width=6)
    # Grooved honey dipper head
    dd.ellipse([108, 134, 280, 294], fill=C_AMBER, outline=C_INK, width=14)
    for gx in (148, 184, 220, 252):
        dd.line([(gx, 146), (gx, 282)], fill=C_AMBER_DK, width=14)
        dd.line([(gx - 8, 152), (gx - 8, 276)], fill=C_AMBER_HI, width=6)
    # Glossy honey glaze coating
    dd.arc([124, 150, 266, 278], 180, 320, fill=C_GOLD_HI, width=12)
    dip = dip.rotate(34, resample=Image.Resampling.BICUBIC, center=(256, 220))
    img = Image.alpha_composite(img, dip)
    return finish_icon(img)


def ico_caramel() -> Image.Image:
    img, d = make_icon_canvas()
    # Glossy 3D butterscotch caramel cube with melted golden-amber glaze dripping down
    # Top diamond face
    top_pts = [(256, 98), (416, 178), (256, 258), (96, 178)]
    left_pts = [(96, 178), (256, 258), (256, 424), (96, 344)]
    right_pts = [(416, 178), (416, 344), (256, 424), (256, 258)]

    draw_outlined_poly(d, left_pts, C_AMBER, C_INK, 14)
    draw_outlined_poly(d, right_pts, C_AMBER_DK, C_INK, 14)
    draw_outlined_poly(d, top_pts, C_AMBER_HI, C_INK, 14)
    # Glossy melted caramel drip over front corner
    drip_pts = [
        (170, 214), (256, 258), (336, 218),
        (336, 294), (308, 316), (294, 274),
        (268, 356), (242, 356), (222, 276),
        (190, 308), (170, 286),
    ]
    draw_outlined_poly(d, drip_pts, C_GOLD_HI, C_BRONZE, 9)
    # Specular highlight on top face
    d.polygon([(256, 122), (350, 170), (256, 216), (162, 170)], fill=C_GOLD_HI)
    return finish_icon(img)


def ico_cardamom() -> Image.Image:
    img, d = make_icon_canvas()
    # Trio of ribbed sage-green & gold cardamom pods
    sage = hex_rgba255("#6E8F5B")
    sage_hi = hex_rgba255("#A3BE82")
    sage_dk = hex_rgba255("#456139")

    def draw_pod(cx: float, cy: float, length: float, width: float, rot: float):
        p = Image.new("RGBA", (512, 512), (0, 0, 0, 0))
        pd = ImageDraw.Draw(p, "RGBA")
        # Pod hull
        draw_leaf(pd, cx, cy, length, width, 0, sage, sage_hi, sage_dk)
        # Characteristic longitudinal ribs
        for ry in (-width * 0.22, width * 0.22):
            pd.arc([cx - length * 0.42, cy + ry - 18, cx + length * 0.42, cy + ry + 18], 0, 180, fill=sage_dk, width=6)
        return p.rotate(rot, resample=Image.Resampling.BICUBIC, center=(cx, cy))

    img = Image.alpha_composite(img, draw_pod(202, 206, 224, 118, -32))
    img = Image.alpha_composite(img, draw_pod(318, 228, 224, 118, 42))
    img = Image.alpha_composite(img, draw_pod(248, 338, 240, 126, 8))
    # Tiny dark aromatic seeds peeking beside bottom pod
    d = ImageDraw.Draw(img, "RGBA")
    for sx, sy in ((378, 362), (404, 388), (364, 396)):
        d.ellipse([sx - 14, sy - 14, sx + 14, sy + 14], fill=C_ESPRESSO, outline=C_INK, width=6)
    return finish_icon(img)


def ico_ginger() -> Image.Image:
    img, d = make_icon_canvas()
    # Warm golden-tan knobby ginger root with bright pale-gold sliced coin
    tan = hex_rgba255("#C99658")
    tan_hi = hex_rgba255("#E6BE82")
    tan_dk = hex_rgba255("#8C5D2E")

    # Knobby ginger lobes (outline pass, then shaded fill pass)
    lobes = [
        (114, 244, 260, 386),
        (198, 204, 358, 366),
        (292, 138, 412, 272),
        (132, 152, 246, 276),
    ]
    for box in lobes:
        d.ellipse([box[0] - 13, box[1] - 13, box[2] + 13, box[3] + 13], fill=C_INK)
    for box in lobes:
        d.ellipse(box, fill=tan)
    for box in lobes:
        d.ellipse([box[0] + 14, box[1] + 12, box[2] - 26, box[3] - 30], fill=tan_hi)
    # Ginger skin ring lines
    d.arc([168, 220, 266, 344], 120, 240, fill=tan_dk, width=9)
    d.arc([258, 198, 356, 314], 125, 240, fill=tan_dk, width=9)
    # Bright freshly sliced cross-section on bottom-right
    d.ellipse([268, 280, 412, 416], fill=C_GOLD_HI, outline=C_INK, width=12)
    d.ellipse([292, 304, 388, 392], fill=C_CREAM, outline=tan, width=7)
    return finish_icon(img)


def ico_mint() -> Image.Image:
    img, d = make_icon_canvas()
    # Trio of crisp emerald peppermint leaves radiating from a central stem
    d.line([(256, 444), (256, 264)], fill=C_INK, width=26)
    d.line([(256, 444), (256, 264)], fill=C_EMERALD_DK, width=12)
    # Left & right spreading leaves + bold upright center leaf
    draw_leaf(d, 152, 274, 210, 124, -148, C_EMERALD, C_EMERALD_LT, C_GOLD_HI)
    draw_leaf(d, 360, 274, 210, 124, -32, C_EMERALD, C_EMERALD_LT, C_GOLD_HI)
    draw_leaf(d, 256, 196, 250, 146, -90, C_EMERALD, C_EMERALD_LT, C_GOLD_HI)
    return finish_icon(img)


def ico_citrus() -> Image.Image:
    img, d = make_icon_canvas()
    cx, cy = 256, 256
    # Vivid vintage orange/lemon wheel slice with warm rind, cream pith & juicy segments
    d.ellipse([66, 66, 446, 446], fill=C_CITRUS, outline=C_INK, width=14)
    d.ellipse([96, 96, 416, 416], fill=C_CREAM, outline=C_AMBER_DK, width=6)
    # 8 juicy translucent citrus segments
    for k in range(8):
        a0 = k * 45 + 5
        a1 = (k + 1) * 45 - 5
        seg_col = C_CITRUS_HI if k % 2 == 0 else C_CITRUS
        d.pieslice([112, 112, 400, 400], a0, a1, fill=seg_col, outline=C_CREAM, width=6)
    # Center pith hub
    d.ellipse([cx - 26, cy - 26, cx + 26, cy + 26], fill=C_CREAM, outline=C_CITRUS, width=5)
    # Crisp glossy highlight arc
    d.arc([118, 118, 394, 394], 200, 265, fill=(255, 255, 240, 190), width=14)
    return finish_icon(img)


def ico_pastry() -> Image.Image:
    img, d = make_icon_canvas()
    # Flaky golden-brown French croissant with layered crescent folds
    pastry_lt = hex_rgba255("#F0BC66")
    pastry_mid = hex_rgba255("#D18B38")
    pastry_dk = hex_rgba255("#9A571A")

    # Outer curved crescent tips -> central plump rolled segments (back to front)
    segs = [
        # Left & right curved tips
        (114, 316, 66, 56, 28, pastry_dk),
        (398, 316, 66, 56, -28, pastry_dk),
        # Mid-left & mid-right flaky folds
        (172, 256, 86, 80, 18, pastry_mid),
        (340, 256, 86, 80, -18, pastry_mid),
        # Central plump golden puff
        (256, 224, 96, 106, 0, pastry_lt),
    ]
    for cx, cy, rx, ry, rot, col in segs:
        s = Image.new("RGBA", (512, 512), (0, 0, 0, 0))
        sd = ImageDraw.Draw(s, "RGBA")
        sd.ellipse([cx - rx, cy - ry, cx + rx, cy + ry], fill=col, outline=C_INK, width=14)
        # Golden baked highlight crescent on top
        sd.arc([cx - rx * 0.72, cy - ry * 0.76, cx + rx * 0.72, cy + ry * 0.68], 205, 335, fill=C_GOLD_HI, width=14)
        # Warm toasted lower shadow
        sd.arc([cx - rx * 0.80, cy - ry * 0.75, cx + rx * 0.80, cy + ry * 0.80], 25, 155, fill=pastry_dk, width=14)
        s = s.rotate(rot, resample=Image.Resampling.BICUBIC, center=(cx, cy))
        img = Image.alpha_composite(img, s)
    return finish_icon(img)


# ---------------------------------------------------------------------------
# Manifest & Runner
# ---------------------------------------------------------------------------

BRASS_MANIFEST: list[tuple[str, tuple[int, int], Callable[[], Image.Image]]] = [
    ("ui_wood_header.png", (512, 128), gen_ui_wood_header),
    ("ui_splitflap_slot.png", (128, 160), gen_ui_splitflap_slot),
    ("ui_brass_pill.png", (256, 80), gen_ui_brass_pill),
    ("ui_brass_round_btn.png", (160, 160), gen_ui_brass_round_btn),
    ("ui_ticket_card.png", (512, 256), gen_ui_ticket_card),
    ("ui_enamel_btn_green.png", (320, 112), gen_ui_enamel_btn_green),
    ("ui_enamel_btn_amber.png", (320, 112), gen_ui_enamel_btn_amber),
    ("ui_enamel_btn_crimson.png", (320, 112), gen_ui_enamel_btn_crimson),
    ("ui_brass_modal_panel.png", (512, 512), gen_ui_brass_modal_panel),
    ("ui_parchment_row.png", (512, 128), gen_ui_parchment_row),
    ("ui_wood_tile_btn.png", (192, 160), gen_ui_wood_tile_btn),
    ("ui_ring_circle.png", (256, 256), gen_ui_ring_circle),
    ("ui_ring_bg.png", (256, 256), gen_ui_ring_bg),
    ("ui_gauge_dial.png", (256, 256), gen_ui_gauge_dial),
    ("ui_gauge_needle.png", (256, 256), gen_ui_gauge_needle),
    ("ui_mug_layer_mask.png", (256, 256), gen_ui_mug_layer_mask),
    ("ui_mug_glass_overlay.png", (256, 256), gen_ui_mug_glass_overlay),
]

ICON_MANIFEST: list[tuple[str, Callable[[], Image.Image]]] = [
    # HUD & Action icons (13)
    ("ico_book.png", ico_book),
    ("ico_shop.png", ico_shop),
    ("ico_pause.png", ico_pause),
    ("ico_star.png", ico_star),
    ("ico_coin.png", ico_coin),
    ("ico_clock.png", ico_clock),
    ("ico_moon.png", ico_moon),
    ("ico_rain.png", ico_rain),
    ("ico_snow.png", ico_snow),
    ("ico_fog.png", ico_fog),
    ("ico_dump.png", ico_dump),
    ("ico_ice.png", ico_ice),
    ("ico_relaxed.png", ico_relaxed),
    # Ingredient icons (19)
    ("ico_espresso.png", ico_espresso),
    ("ico_filter.png", ico_filter),
    ("ico_black_tea.png", ico_black_tea),
    ("ico_green_tea.png", ico_green_tea),
    ("ico_cocoa.png", ico_cocoa),
    ("ico_water.png", ico_water),
    ("ico_milk.png", ico_milk),
    ("ico_foam.png", ico_foam),
    ("ico_oat_milk.png", ico_oat_milk),
    ("ico_cream.png", ico_cream),
    ("ico_cinnamon.png", ico_cinnamon),
    ("ico_vanilla.png", ico_vanilla),
    ("ico_honey.png", ico_honey),
    ("ico_caramel.png", ico_caramel),
    ("ico_cardamom.png", ico_cardamom),
    ("ico_ginger.png", ico_ginger),
    ("ico_mint.png", ico_mint),
    ("ico_citrus.png", ico_citrus),
    ("ico_pastry.png", ico_pastry),
]


def verify_png(path: Path, expected_size: Tuple[int, int]) -> None:
    if not path.exists() or path.stat().st_size == 0:
        raise RuntimeError(f"Missing or empty PNG: {path}")
    with Image.open(path) as im:
        if im.mode != "RGBA":
            raise RuntimeError(f"Expected RGBA mode for {path}, got {im.mode}")
        if im.size != expected_size:
            raise RuntimeError(f"Expected size {expected_size} for {path}, got {im.size}")
        extrema = im.getchannel("A").getextrema()
        if extrema[1] == 0:
            raise RuntimeError(f"Completely transparent PNG: {path}")


def main() -> int:
    print(f"Generating {len(BRASS_MANIFEST)} Brass UI sprites -> {BRASS_DIR}")
    for filename, expected_size, fn in BRASS_MANIFEST:
        out_path = BRASS_DIR / filename
        img = fn()
        save_png(img, out_path)
        verify_png(out_path, expected_size)
        print(f"  [OK] {filename:28s} {expected_size[0]:3d}x{expected_size[1]:<3d} ({out_path.stat().st_size:,} bytes)")

    print(f"\nGenerating {len(ICON_MANIFEST)} Vintage Icons -> {ICONS_DIR}")
    for filename, fn in ICON_MANIFEST:
        out_path = ICONS_DIR / filename
        img = fn()
        save_png(img, out_path)
        verify_png(out_path, (128, 128))
        print(f"  [OK] {filename:28s} 128x128 ({out_path.stat().st_size:,} bytes)")

    print(f"\nDone! Verified {len(BRASS_MANIFEST)} UI sprites + {len(ICON_MANIFEST)} icons.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
