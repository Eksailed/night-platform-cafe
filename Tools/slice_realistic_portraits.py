#!/usr/bin/env python3
"""
Night Platform Cafe — V4 Realistic Marina-Style Portrait Slicer & Matting Pipeline
==================================================================================
1. Slices 10 brand-new 2x2 realistic portrait sheets (40 unique Marina-style guests
   on warm cream #F2E8D5) using strictly edge-connected border-seeded flood-fill +
   deep-core foreground-projection alpha matting & color decontamination so ZERO
   cream halos and ZERO interior holes appear (teeth, eyes, white shirts, aprons,
   chef hats, silver hair, and fur collars stay 100% solid opaque):
     - char_story_07.png .. char_story_20.png (14 story regulars)
     - char_pass_01.png  .. char_pass_26.png  (26 new generic passengers)
   All saved to Assets/_Project/Art/Portraits100/ as 512x640 bottom-aligned RGBA.

2. Re-extracts Marina (char_gen_stewardess.png) and the other 11 original generic
   AI portraits in Assets/_Project/Art/Generated/char_gen_*.png from their source
   dark-studio JPGs using strictly edge-connected border-seeded flood-fill + edge
   decontamination so dark navy jackets, peacoats, and hair remain 100% solid.

3. Generates tasteful realistic variations for char_pass_27.png .. char_pass_68.png
   (42 remaining generic passenger slots) sourced from the 38 distinct realistic
   passenger bases (26 new char_pass_01..26 + 12 fixed char_gen_*), using horizontal
   mirroring + subtle garment-only HSV tint shifts strictly below the chin with
   skin-tone protection so faces, necks, and hands are NEVER shifted.

4. Renders dark warm-wood cafe background verification contact sheet:
   v4_realistic_portraits_cutout_check.jpg (16 portraits: fixed Marina, story 07..18,
   and sample passengers) plus an extended diagnostic sheet.
"""

from __future__ import annotations

from collections import deque
from pathlib import Path
from typing import Dict, List, Tuple

import cv2
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

# ---------------------------------------------------------------------------
# Paths & Configuration
# ---------------------------------------------------------------------------
SCRIPT_DIR = Path(__file__).resolve().parent
REPO_ROOT = SCRIPT_DIR.parent
PORTRAITS100_DIR = REPO_ROOT / "Assets" / "_Project" / "Art" / "Portraits100"
GENERATED_DIR = REPO_ROOT / "Assets" / "_Project" / "Art" / "Generated"

BRAIN_DIR = Path(r"C:\Users\schas\.gemini\antigravity\brain\1b0a325a-e92d-41de-aa1f-d71db2f092d0")
ALT_SHEET7_DIR = Path(r"C:\Users\schas\.gemini\antigravity\brain\122ca578-fe24-434f-ae5f-5d91fe3cd045")
CHECK_SHEET_OUT = BRAIN_DIR / "v4_realistic_portraits_cutout_check.jpg"

OUT_W, OUT_H = 512, 640

# 10 realistic 2x2 sheets -> (filename, [TL, TR, BL, BR])
SHEETS_SPEC: List[Tuple[str, Tuple[str, str, str, str]]] = [
    ("cafe_customers_grid_1796978986121.jpg",           ("char_story_07", "char_story_08", "char_story_09", "char_story_10")),
    ("cafe_customers_grid_1796979268046.jpg",           ("char_story_11", "char_story_12", "char_story_13", "char_story_14")),
    ("cafe_customers_portrait_sheet_1796979270895.jpg", ("char_story_15", "char_story_16", "char_story_17", "char_story_18")),
    ("cafe_customers_grid_2x2_1796979267601.jpg",       ("char_story_19", "char_story_20", "char_pass_01",  "char_pass_02")),
    ("cafe_customers_portrait_grid_1796979269754.jpg",  ("char_pass_03",  "char_pass_04",  "char_pass_05",  "char_pass_06")),
    ("cafe_customers_grid_2x2_1796979271706.jpg",       ("char_pass_07",  "char_pass_08",  "char_pass_09",  "char_pass_10")),
    ("cafe_customers_portrait_sheet_1796979330378.jpg", ("char_pass_11",  "char_pass_12",  "char_pass_13",  "char_pass_14")),
    ("cafe_customers_sheet_2x2_1796979328472.jpg",      ("char_pass_15",  "char_pass_16",  "char_pass_17",  "char_pass_18")),
    ("cafe_customers_portrait_grid_1796979331295.jpg",  ("char_pass_19",  "char_pass_20",  "char_pass_21",  "char_pass_22")),
    ("cozy_cafe_customers_grid_2x2_1796979329425.jpg",  ("char_pass_23",  "char_pass_24",  "char_pass_25",  "char_pass_26")),
]

# Original 11 dark-studio generic portrait source JPGs (char_gen_grandma derives from librarian)
CHAR_GEN_SOURCES: Dict[str, str] = {
    "char_gen_conductor":    "char_gen_conductor_1796889799318.jpg",
    "char_gen_courier":      "char_gen_courier_1796889811772.jpg",
    "char_gen_doctor":       "char_gen_doctor_1796889821810.jpg",
    "char_gen_librarian":    "char_gen_librarian_1796889808352.jpg",
    "char_gen_painter":      "char_gen_painter_1796889791991.jpg",
    "char_gen_photographer": "char_gen_photographer_1796889791435.jpg",
    "char_gen_sailor":       "char_gen_sailor_1796889799635.jpg",
    "char_gen_stewardess":   "char_gen_stewardess_1796889816907.jpg",
    "char_gen_student":      "char_gen_student_1796889793121.jpg",
    "char_gen_traveler":     "char_gen_traveler_1796889802143.jpg",
    "char_gen_violinist":    "char_gen_violinist_1796889813371.jpg",
}


def resolve_sheet_path(filename: str) -> Path:
    p = BRAIN_DIR / filename
    if p.exists():
        return p
    p_alt = ALT_SHEET7_DIR / filename
    if p_alt.exists():
        return p_alt
    raise FileNotFoundError(f"Could not find input sheet {filename} in {BRAIN_DIR} or {ALT_SHEET7_DIR}")


# ---------------------------------------------------------------------------
# Color & Alpha Matting Primitives
# ---------------------------------------------------------------------------
def rgb_to_lab_f32(rgb_f32: np.ndarray) -> np.ndarray:
    """Convert float32 RGB in [0..255] to true CIE Lab float32."""
    return cv2.cvtColor(np.clip(rgb_f32 / 255.0, 0.0, 1.0).astype(np.float32), cv2.COLOR_RGB2LAB)


def sample_corner_bg_rgb(rgb: np.ndarray, patch: int = 16) -> np.ndarray:
    """Sample median RGB from all 4 outer corners of a quadrant."""
    h, w, _ = rgb.shape
    p = min(patch, h // 8, w // 8)
    corners = np.concatenate(
        [
            rgb[:p, :p].reshape(-1, 3),
            rgb[:p, w - p :].reshape(-1, 3),
            rgb[h - p :, :p].reshape(-1, 3),
            rgb[h - p :, w - p :].reshape(-1, 3),
        ],
        axis=0,
    )
    return np.median(corners, axis=0).astype(np.float32)


def sample_top_bg_rgb(rgb: np.ndarray, strip: int = 36) -> np.ndarray:
    """Sample median RGB from top studio border (pure backdrop for bust portraits)."""
    h, w, _ = rgb.shape
    s = min(strip, h // 8)
    return np.median(rgb[:s, :, :].reshape(-1, 3), axis=0).astype(np.float32)


def border_bfs_flood_fill(
    rgb: np.ndarray,
    candidate: np.ndarray,
    local_step: float,
    seed_mask: np.ndarray,
) -> np.ndarray:
    """
    4-connected BFS flood-fill starting strictly from `seed_mask` pixels,
    expanding only through `candidate` pixels where neighbor RGB step <= `local_step`.
    """
    h, w, _ = rgb.shape
    visited = np.zeros((h, w), dtype=bool)
    queue: deque[Tuple[int, int]] = deque()

    sy, sx = np.nonzero(seed_mask & candidate)
    for y, x in zip(sy.tolist(), sx.tolist()):
        visited[y, x] = True
        queue.append((y, x))

    step_sq = float(local_step * local_step)
    while queue:
        y, x = queue.popleft()
        cur = rgb[y, x]
        if y > 0 and candidate[y - 1, x] and not visited[y - 1, x]:
            d = rgb[y - 1, x] - cur
            if float(d[0] * d[0] + d[1] * d[1] + d[2] * d[2]) <= step_sq:
                visited[y - 1, x] = True
                queue.append((y - 1, x))
        if y + 1 < h and candidate[y + 1, x] and not visited[y + 1, x]:
            d = rgb[y + 1, x] - cur
            if float(d[0] * d[0] + d[1] * d[1] + d[2] * d[2]) <= step_sq:
                visited[y + 1, x] = True
                queue.append((y + 1, x))
        if x > 0 and candidate[y, x - 1] and not visited[y, x - 1]:
            d = rgb[y, x - 1] - cur
            if float(d[0] * d[0] + d[1] * d[1] + d[2] * d[2]) <= step_sq:
                visited[y, x - 1] = True
                queue.append((y, x - 1))
        if x + 1 < w and candidate[y, x + 1] and not visited[y, x + 1]:
            d = rgb[y, x + 1] - cur
            if float(d[0] * d[0] + d[1] * d[1] + d[2] * d[2]) <= step_sq:
                visited[y, x + 1] = True
                queue.append((y, x + 1))

    return visited


def projection_edge_matte_and_decontaminate(
    rgb: np.ndarray,
    bg_mask: np.ndarray,
    bg_rgb: np.ndarray,
    edge_band_px: float = 5.5,
    core_depth_px: float = 6.5,
    bottom_band_px: float = 0.0,
    bottom_core_depth_px: float = 16.0,
    bottom_frac: float = 0.18,
    min_fg_bg_sep: float = 28.0,
    perp_err_max: float = 24.0,
    alpha_gamma: float = 1.12,
    feather_sigma: float = 0.45,
) -> np.ndarray:
    """
    Given a strictly edge-connected `bg_mask` (with ZERO interior holes in `~bg_mask`):
    1. Samples true uncontaminated solid foreground color `fg_est` from strictly
       deep inside the character (`edt_fg >= core_depth_px`, and `>= bottom_core_depth_px`
       along the soft painterly bottom fade of cream-sheet busts).
    2. Projects fringe pixels `(I - B)` onto `(F - B)` to compute exact continuous
       semi-transparency for wispy hair strands and watercolor bottom fades — while
       protecting bright white hats, pearl earrings, and silver hair (where `proj <= 0.02`
       or `||F - B|| < min_fg_bg_sep`).
    3. Decontaminates background color out of every fringe pixel so dark wood café
       backdrops show ZERO cream halo!
    """
    h, w, _ = rgb.shape
    fg_mask = ~bg_mask
    edt_fg = ndimage.distance_transform_edt(fg_mask)
    edt_bg = ndimage.distance_transform_edt(bg_mask)

    # Identify optional bottom watercolor fade zone (bottom_frac of bust height)
    bottom_zone = np.zeros((h, w), dtype=bool)
    if bottom_band_px > edge_band_px:
        ys, _ = np.nonzero(fg_mask)
        if len(ys) > 0:
            y_min, y_max = int(ys.min()), int(ys.max())
            y_cut = y_max - int((y_max - y_min) * bottom_frac)
            yy = np.arange(h)[:, None]
            bottom_zone = np.broadcast_to(yy >= y_cut, (h, w)).copy()

    # Solid core strictly free of background bleed (deeper at the bottom painterly fade!)
    solid_core = (fg_mask & (~bottom_zone) & (edt_fg >= core_depth_px)) | (
        fg_mask & bottom_zone & (edt_fg >= bottom_core_depth_px)
    )
    if not np.any(solid_core):
        solid_core = fg_mask

    # Propagate nearest uncontaminated foreground color outward into the fringe band
    _, nearest_idx = ndimage.distance_transform_edt(~solid_core, return_indices=True)
    fg_est = rgb[nearest_idx[0], nearest_idx[1]].copy()
    fg_est_smooth = np.stack(
        [ndimage.gaussian_filter(fg_est[..., c], sigma=1.4) for c in range(3)],
        axis=-1,
    )
    fg_est = np.where(solid_core[..., None], rgb, fg_est_smooth)

    # Fringe band: strictly outer `edge_band_px` on sides/top + `bottom_band_px` on bottom fade
    band = (fg_mask & (~bottom_zone) & (edt_fg <= edge_band_px)) | (
        fg_mask & bottom_zone & (edt_fg <= bottom_band_px)
    )

    bg3 = bg_rgb[None, None, :]
    v_fb = fg_est - bg3
    v_ib = rgb - bg3
    fb_len_sq = np.sum(v_fb * v_fb, axis=-1)
    fb_len = np.sqrt(fb_len_sq + 1e-6)
    ib_len = np.sqrt(np.sum(v_ib * v_ib, axis=-1) + 1e-6)

    proj = np.sum(v_ib * v_fb, axis=-1) / (fb_len_sq + 1e-6)
    proj_clamped = np.clip(proj, 0.0, 1.0)

    # Perpendicular color distance from segment B -> F
    recon = bg3 + proj_clamped[..., None] * v_fb
    perp_err = np.sqrt(np.sum((rgb - recon) ** 2, axis=-1))

    alpha = fg_mask.astype(np.float32)

    # Pixel is a genuine blend of B and F if:
    # - F and B are well separated (not white-on-cream or dark-navy-on-dark-navy)
    # - Pixel lies along B -> F (`perp_err <= perp_err_max`)
    # - Projection is positive (`proj > 0.02`, protecting brighter-than-bg white pearls/hats)
    #   OR the pixel is literally nearly pure background (`ib_len <= 20.0`)
    is_blend = (
        band
        & (fb_len >= min_fg_bg_sep)
        & (perp_err <= perp_err_max)
        & ((proj > 0.02) | (ib_len <= 20.0))
    )

    # Map projection smoothly into [0..1] with gentle gamma so faint cream wisps vanish cleanly
    alpha_proj = np.clip((proj - 0.05) / 0.88, 0.0, 1.0)
    if alpha_gamma != 1.0:
        alpha_proj = np.power(alpha_proj, alpha_gamma)

    alpha = np.where(is_blend, np.minimum(alpha, alpha_proj), alpha)

    # Even if a pixel in the very outer 2.5px rim has slightly higher perp_err (e.g. colored
    # hair highlight blended with cream), if it's clearly close to bg (ib_len < 0.45 * fb_len
    # and proj > 0.02), still pull its alpha down smoothly!
    outer_rim_blend = (
        fg_mask
        & (edt_fg <= 2.8)
        & (fb_len >= min_fg_bg_sep * 1.4)
        & (proj > 0.02)
        & (proj < 0.72)
        & (perp_err <= perp_err_max * 1.65)
    )
    alpha = np.where(outer_rim_blend, np.minimum(alpha, alpha_proj), alpha)

    # For low-separation edges (white chef hat / silver hair on cream, or dark blazer on dark navy),
    # apply crisp geometric 1.5px anti-aliasing strictly on the outermost 1.5px edge
    low_sep_rim = fg_mask & (edt_fg <= 1.5) & (~is_blend) & (~outer_rim_blend)
    geo_aa = np.clip((edt_fg - 0.30) / 1.20, 0.0, 1.0)
    alpha = np.where(low_sep_rim, np.minimum(alpha, geo_aa), alpha)

    # Subtle micro-smoothing strictly along the alpha transition zone (never touches interior)
    if feather_sigma > 0:
        alpha_blur = ndimage.gaussian_filter(alpha, sigma=feather_sigma)
        smooth_zone = (band | (bg_mask & (edt_bg <= 1.5))) & (alpha < 0.995)
        alpha = np.where(smooth_zone, alpha_blur, alpha)

    # Guarantee interior outside fringe band is 100% solid opaque
    alpha = np.where(fg_mask & (~band), 1.0, alpha)
    alpha = np.where(alpha < 0.025, 0.0, alpha)
    alpha = np.clip(alpha, 0.0, 1.0)

    # Aggressive Foreground Color Decontamination:
    # Remove ALL background color bleed from semi-transparent pixels AND from any
    # fringe pixel in `is_blend | outer_rim_blend` (even up to alpha ~0.99!)
    need_decontam = ((alpha > 0.02) & (alpha < 0.99)) | (
        (is_blend | outer_rim_blend) & (proj < 0.94)
    )
    a_safe = np.maximum(alpha, 0.35)[..., None]
    c_unmix = np.clip((rgb - (1.0 - alpha[..., None]) * bg3) / a_safe, 0.0, 255.0)
    # Blend toward true deep-core `fg_est` as alpha drops (eliminates ALL bright cream tint!)
    w_est = np.clip((0.88 - alpha) / 0.58, 0.0, 1.0)[..., None]
    c_clean = (1.0 - w_est) * c_unmix + w_est * fg_est

    out_rgb = np.where(need_decontam[..., None], c_clean, rgb)
    # Fill fully transparent pixels with `fg_est` so bilinear/Lanczos filtering NEVER picks up bg
    out_rgb = np.where((alpha <= 0.025)[..., None], fg_est, out_rgb)

    rgba = np.dstack([np.clip(out_rgb, 0, 255), np.clip(alpha * 255.0, 0, 255)]).astype(np.uint8)
    return rgba


def find_fringe_hair_loop_pockets(
    rgb: np.ndarray,
    lab: np.ndarray,
    bg_lab: np.ndarray,
    fg_filled: np.ndarray,
    dist_rgb: np.ndarray,
    dist_lab: np.ndarray,
) -> np.ndarray:
    """
    Removes ONLY tiny enclosed warm-cream background triangles trapped inside
    outer wispy hair curls or flower stems (e.g. Opera Singer, Baker, Botanist,
    Florist), while 100% protecting teeth, eyes, chef hats, aprons, white shirts,
    and silver hair via strict spatial + area + warm-cream chroma guards.
    """
    h, w = fg_filled.shape
    ys, xs = np.nonzero(fg_filled)
    if len(ys) == 0:
        return np.zeros((h, w), dtype=bool)

    y_min, y_max = int(ys.min()), int(ys.max())
    x_min, x_max = int(xs.min()), int(xs.max())
    bh = max(1, y_max - y_min)
    bw = max(1, x_max - x_min)
    cx = 0.5 * (x_min + x_max)

    edt_fg = ndimage.distance_transform_edt(fg_filled)
    yy, xx = np.mgrid[0:h, 0:w]

    # Spatial guard:
    # - Strictly near outer silhouette (edt_fg <= 18 px)
    # - Outside center face/teeth column (|x - cx| >= 0.19 * bw)
    # - Upper 72% of bust (never in bottom apron/blouse/coat)
    spatial_ok = (
        fg_filled
        & (edt_fg <= 18.0)
        & (np.abs(xx - cx) >= 0.19 * bw)
        & (yy <= y_min + int(0.72 * bh))
    )

    # Strict pure warm-cream match (excludes cool white hats, silver hair, pearls)
    cream_ok = (
        (dist_rgb <= 15.0)
        & (dist_lab <= 6.2)
        & (lab[..., 0] >= bg_lab[0] - 4.0)
        & (lab[..., 2] >= bg_lab[2] - 2.2)
    )

    cand = spatial_ok & cream_ok
    labeled, num = ndimage.label(cand)
    pockets = np.zeros((h, w), dtype=bool)
    if num == 0:
        return pockets

    slices = ndimage.find_objects(labeled)
    for idx, sl in enumerate(slices, start=1):
        if sl is None:
            continue
        sub = labeled[sl] == idx
        area = int(sub.sum())
        if area < 6 or area > 420:
            continue
        # Ensure the pocket sits very close to the exterior silhouette (min edt <= 8px)
        # and is genuinely flat warm-cream paper (low std, close to bg_rgb)
        if float(edt_fg[sl][sub].min()) > 8.0:
            continue
        sub_std = float(np.mean(np.std(rgb[sl][sub], axis=0)))
        if float(dist_rgb[sl][sub].mean()) <= 10.5 and sub_std <= 3.6:
            pockets[sl] |= sub

    return pockets


def mat_cream_quadrant(quad_img: Image.Image) -> Tuple[Image.Image, Dict[str, float]]:
    """
    Strictly edge-connected border-seeded flood-fill + deep-core projection matting
    for a 512x512 warm-cream (#F2E8D5) portrait quadrant.
    ZERO interior holes (teeth, chef hats, white coats, aprons stay 100% opaque).
    ZERO cream halos on dark wood cafe backgrounds.
    """
    rgb = np.asarray(quad_img.convert("RGB"), dtype=np.float32)
    h, w, _ = rgb.shape
    bg_rgb = sample_corner_bg_rgb(rgb, patch=16)

    lab = rgb_to_lab_f32(rgb)
    bg_lab = rgb_to_lab_f32(bg_rgb.reshape(1, 1, 3))[0, 0]

    dist_rgb = np.linalg.norm(rgb - bg_rgb[None, None, :], axis=-1)
    dist_lab = np.linalg.norm(lab - bg_lab[None, None, :], axis=-1)

    # Crisp exterior cream barrier: stops strictly outside the Chef's white coat hem
    # (dist ~29..39) and cool white hats/silver hair, while cleanly reaching hair edges.
    candidate = (
        (dist_rgb <= 18.0)
        & (dist_lab <= 7.5)
        & (lab[..., 2] >= bg_lab[2] - 4.2)
    )

    seed = np.zeros((h, w), dtype=bool)
    seed[0, :] = True
    seed[h - 1, :] = True
    seed[:, 0] = True
    seed[:, w - 1] = True

    bg_mask = border_bfs_flood_fill(rgb, candidate=candidate, local_step=11.0, seed_mask=seed)

    # Fill ALL interior holes strictly — ZERO teeth/hat/shirt/apron pinholes ever!
    fg_filled = ndimage.binary_fill_holes(~bg_mask)

    # Remove tiny isolated exterior dust specks (< 55 px), keep main bust + flower tips
    labeled_fg, n_fg = ndimage.label(fg_filled)
    if n_fg > 1:
        sizes = ndimage.sum(fg_filled, labeled_fg, range(1, n_fg + 1))
        main_idx = int(np.argmax(sizes)) + 1
        keep_fg = np.zeros_like(fg_filled)
        for i, sz in enumerate(sizes, start=1):
            if i == main_idx or sz >= 55:
                keep_fg |= labeled_fg == i
        fg_filled = keep_fg

    # Torso solid-span guard: prevents cream-white coats/aprons/blouses whose bottom hem
    # blends into #F2E8D5 (e.g. Chef char_story_19) from letting bottom-edge BFS tunnel
    # upward into the chest between the left and right sleeve/shoulder outlines!
    # Restricted strictly to the lower torso (y >= 0.68 * bh) so neck-to-hair gaps stay open.
    ys_fg, xs_fg = np.nonzero(fg_filled)
    if len(ys_fg) > 0:
        y_min, y_max = int(ys_fg.min()), int(ys_fg.max())
        x_min, x_max = int(xs_fg.min()), int(xs_fg.max())
        bh = max(1, y_max - y_min)
        bw = max(1, x_max - x_min)
        torso_y0 = y_min + int(0.68 * bh)
        torso_y1 = max(torso_y0, y_max - 14)
        for y in range(torso_y0, torso_y1 + 1):
            row_xs = np.nonzero(fg_filled[y])[0]
            if len(row_xs) >= 2:
                lx, rx = int(row_xs[0]), int(row_xs[-1])
                if (rx - lx) >= int(0.50 * bw):
                    fg_filled[y, lx : rx + 1] = True
        fg_filled = ndimage.binary_fill_holes(fg_filled)

    # Clean ONLY tiny enclosed cream triangles inside outer curly hair loops / flower stems
    hair_pockets = find_fringe_hair_loop_pockets(rgb, lab, bg_lab, fg_filled, dist_rgb, dist_lab)
    bg_final = (~fg_filled) | hair_pockets

    rgba = projection_edge_matte_and_decontaminate(
        rgb=rgb,
        bg_mask=bg_final,
        bg_rgb=bg_rgb,
        edge_band_px=5.5,
        core_depth_px=6.5,
        bottom_band_px=18.0,
        bottom_core_depth_px=18.0,
        bottom_frac=0.19,
        min_fg_bg_sep=28.0,
        perp_err_max=26.0,
        alpha_gamma=1.18,
        feather_sigma=0.45,
    )

    # Guarantee zero unintended interior pinholes (ignoring intentionally cleared hair-loop pockets)
    a = rgba[..., 3]
    fg_a = a > 128
    hole_mask = ndimage.binary_fill_holes(fg_a) & (~fg_a) & (~ndimage.binary_dilation(hair_pockets, iterations=3))
    if np.any(hole_mask):
        edt_outer = ndimage.distance_transform_edt(fg_filled)
        interior_holes = hole_mask & (edt_outer >= 5.5)
        if np.any(interior_holes):
            rgba[..., 3] = np.where(interior_holes, 255, rgba[..., 3])
            rgba[..., :3] = np.where(interior_holes[..., None], np.clip(rgb, 0, 255).astype(np.uint8), rgba[..., :3])

    fg_a = rgba[..., 3] > 128
    holes_after = int((ndimage.binary_fill_holes(fg_a) & (~fg_a) & (~ndimage.binary_dilation(hair_pockets, iterations=3))).sum())
    stats = {
        "bg_r": float(bg_rgb[0]),
        "bg_g": float(bg_rgb[1]),
        "bg_b": float(bg_rgb[2]),
        "trans_pct": float((rgba[..., 3] < 128).mean() * 100.0),
        "pockets_px": int(hair_pockets.sum()),
        "holes": holes_after,
    }
    return Image.fromarray(rgba, mode="RGBA"), stats


def mat_dark_studio_portrait(img: Image.Image) -> Tuple[Image.Image, Dict[str, float]]:
    """
    Strictly edge-connected border-seeded flood-fill + edge decontamination for
    original 864x1152 char_gen_*.jpg portraits on dark navy studio backdrop (#14192C).
    Guarantees 100% solid dark navy jackets, peacoats, and hair (ZERO holes!).
    """
    rgb = np.asarray(img.convert("RGB"), dtype=np.float32)
    h, w, _ = rgb.shape
    bg_rgb = sample_top_bg_rgb(rgb, strip=36)

    dist_rgb = np.linalg.norm(rgb - bg_rgb[None, None, :], axis=-1)
    blue_cast = rgb[..., 2] - rgb[..., 0]
    bg_blue_cast = float(bg_rgb[2] - bg_rgb[0])  # ~24

    candidate = (dist_rgb <= 10.5) & (blue_cast >= bg_blue_cast - 8.5)

    # Seed from top, left, right borders.
    # NEVER seed the middle of the bottom border when the torso touches the bottom edge
    # (prevents dark navy shadow folds on Sailor/Doctor/Marina coats from ever leaking!);
    # only seed bottom row if >= 85% of the bottom row is pure studio backdrop (e.g. Courier).
    seed = np.zeros((h, w), dtype=bool)
    seed[0, :] = dist_rgb[0, :] <= 9.5
    seed[:, 0] = dist_rgb[:, 0] <= 9.5
    seed[:, w - 1] = dist_rgb[:, w - 1] <= 9.5
    bot_bg_frac = float((dist_rgb[h - 1, :] <= 8.0).mean())
    if bot_bg_frac >= 0.85:
        seed[h - 1, :] = dist_rgb[h - 1, :] <= 8.0

    bg_mask = border_bfs_flood_fill(rgb, candidate=candidate, local_step=5.0, seed_mask=seed)

    # Fill 100% of interior holes — dark blazers/peacoats/hair stay completely solid!
    fg_filled = ndimage.binary_fill_holes(~bg_mask)

    # Keep only the main character silhouette
    labeled_fg, n_fg = ndimage.label(fg_filled)
    if n_fg > 1:
        sizes = ndimage.sum(fg_filled, labeled_fg, range(1, n_fg + 1))
        main_idx = int(np.argmax(sizes)) + 1
        fg_filled = labeled_fg == main_idx

    bg_final = ~fg_filled

    rgba = projection_edge_matte_and_decontaminate(
        rgb=rgb,
        bg_mask=bg_final,
        bg_rgb=bg_rgb,
        edge_band_px=2.4,
        core_depth_px=4.0,
        bottom_band_px=0.0,
        min_fg_bg_sep=22.0,
        perp_err_max=22.0,
        alpha_gamma=1.05,
        feather_sigma=0.40,
    )

    fg_a = rgba[..., 3] > 128
    holes_after = int((ndimage.binary_fill_holes(fg_a) & (~fg_a)).sum())
    stats = {
        "bg_r": float(bg_rgb[0]),
        "bg_g": float(bg_rgb[1]),
        "bg_b": float(bg_rgb[2]),
        "trans_pct": float((rgba[..., 3] < 128).mean() * 100.0),
        "holes": holes_after,
    }
    return Image.fromarray(rgba, mode="RGBA"), stats


# ---------------------------------------------------------------------------
# Framing to 512x640 Bottom-Aligned RGBA
# ---------------------------------------------------------------------------
def frame_to_512x640(
    rgba_img: Image.Image,
    target_w: int = OUT_W,
    target_h: int = OUT_H,
    side_pad: int = 16,
    top_min_pad: int = 44,
    soft_bottom_if_sharp: bool = True,
) -> Image.Image:
    """
    Tightly crops around the character's non-transparent bounding box, scales
    cleanly using premultiplied-alpha Lanczos resampling, and places bottom-aligned
    onto 512x640 RGBA.
    """
    arr = np.asarray(rgba_img.convert("RGBA"))
    a = arr[..., 3]
    ys, xs = np.nonzero(a > 15)
    if len(ys) == 0:
        return Image.new("RGBA", (target_w, target_h), (0, 0, 0, 0))

    x0, x1 = max(0, int(xs.min()) - 2), min(arr.shape[1], int(xs.max()) + 3)
    y0, y1 = max(0, int(ys.min()) - 2), min(arr.shape[0], int(ys.max()) + 2)
    cropped = rgba_img.crop((x0, y0, x1, y1))
    cw, ch = cropped.size

    crop_a = np.asarray(cropped)[..., 3]
    bottom_row_density = float((crop_a[-3:, :] > 180).mean())

    max_w = target_w - 2 * side_pad
    max_h = target_h - top_min_pad
    scale = min(max_w / cw, max_h / ch)
    new_w = max(1, int(round(cw * scale)))
    new_h = max(1, int(round(ch * scale)))

    # Premultiplied-alpha Lanczos resize eliminates resampling edge halos
    c_arr = np.asarray(cropped, dtype=np.float32)
    a_f = c_arr[..., 3:4] / 255.0
    premul = np.concatenate([c_arr[..., :3] * a_f, c_arr[..., 3:4]], axis=-1)
    premul_img = Image.fromarray(np.clip(premul, 0, 255).astype(np.uint8), mode="RGBA")
    resized_pm = np.asarray(premul_img.resize((new_w, new_h), Image.Resampling.LANCZOS), dtype=np.float32)
    a_r = resized_pm[..., 3:4]
    rgb_r = np.where(a_r > 2.0, np.clip(resized_pm[..., :3] * 255.0 / np.maximum(a_r, 1.0), 0, 255), 0.0)
    resized_arr = np.concatenate([rgb_r, a_r], axis=-1).astype(np.uint8)

    # Apply ultra-soft bottom feather ONLY if the bust ends sharply (straight cut)
    if soft_bottom_if_sharp and bottom_row_density > 0.35:
        fade_h = 8
        ramp = np.linspace(1.0, 0.35, fade_h, dtype=np.float32)[:, None]
        resized_arr[-fade_h:, :, 3] = np.clip(
            resized_arr[-fade_h:, :, 3].astype(np.float32) * ramp, 0, 255
        ).astype(np.uint8)

    canvas = Image.new("RGBA", (target_w, target_h), (0, 0, 0, 0))
    px = (target_w - new_w) // 2
    py = target_h - new_h  # Bottom-aligned
    canvas.paste(Image.fromarray(resized_arr, mode="RGBA"), (px, py))
    return canvas


# ---------------------------------------------------------------------------
# Tasteful Garment-Only Variation Generator (NEVER shifts skin tones!)
# ---------------------------------------------------------------------------
def build_skin_protection_mask(rgb_u8: np.ndarray) -> np.ndarray:
    """
    Returns float32 mask in [0..1] where 1.0 = skin (face/neck/hands) and is
    100% protected from any garment hue/tint shifts.
    """
    ycrcb = cv2.cvtColor(rgb_u8, cv2.COLOR_RGB2YCrCb)
    Y, Cr, Cb = ycrcb[..., 0], ycrcb[..., 1], ycrcb[..., 2]

    hsv = cv2.cvtColor(rgb_u8, cv2.COLOR_RGB2HSV)
    H, S, V = hsv[..., 0], hsv[..., 1], hsv[..., 2]

    skin_ycrcb = (Cr >= 131) & (Cr <= 182) & (Cb >= 72) & (Cb <= 130) & (Y >= 45)
    skin_hsv = ((H <= 26) | (H >= 166)) & (S >= 22) & (S <= 185) & (V >= 55)
    skin = (skin_ycrcb & skin_hsv).astype(np.float32)

    skin = ndimage.maximum_filter(skin, size=7)
    skin = ndimage.gaussian_filter(skin, sigma=4.5)
    return np.clip(skin, 0.0, 1.0)


def create_garment_variant(
    base_rgba: Image.Image,
    mirror: bool,
    hue_shift_deg: float,
    sat_scale: float = 1.0,
    val_scale: float = 1.0,
    warm_cool_tint: Tuple[float, float, float] = (0.0, 0.0, 0.0),
    chin_frac: float = 0.54,
) -> Image.Image:
    """
    Creates a tasteful realistic portrait variation:
      - Optional horizontal mirror flip
      - Subtle garment-only HSV hue/saturation/value + tint shift strictly below
        the chin (y >= y_top + chin_frac * char_h) with full skin-tone protection
        so faces, necks, ears, hair, and hands NEVER shift!
    """
    img = base_rgba.transpose(Image.Transpose.FLIP_LEFT_RIGHT) if mirror else base_rgba.copy()
    arr = np.asarray(img, dtype=np.uint8)
    rgb_u8 = arr[..., :3]
    alpha_u8 = arr[..., 3]

    ys, _ = np.nonzero(alpha_u8 > 20)
    if len(ys) == 0:
        return img
    y_top, y_bot = int(ys.min()), int(ys.max())
    char_h = max(1, y_bot - y_top)

    h, w = alpha_u8.shape
    yy = np.arange(h, dtype=np.float32)[:, None]
    y_start = y_top + chin_frac * char_h
    y_ramp = max(12.0, 0.08 * char_h)
    below_chin = np.clip((yy - y_start) / y_ramp, 0.0, 1.0)

    skin_mask = build_skin_protection_mask(rgb_u8)
    hsv_u8 = cv2.cvtColor(rgb_u8, cv2.COLOR_RGB2HSV)
    H = hsv_u8[..., 0].astype(np.float32)
    S = hsv_u8[..., 1].astype(np.float32)
    V = hsv_u8[..., 2].astype(np.float32)

    chroma_weight = np.clip((S - 14.0) / 30.0, 0.0, 1.0)
    garment_mask = below_chin * (1.0 - skin_mask) * (alpha_u8 > 10).astype(np.float32)

    H_new = (H + (hue_shift_deg / 2.0)) % 180.0
    S_new = np.clip(S * sat_scale, 0.0, 232.0)
    V_new = np.clip(V * val_scale, 0.0, 248.0)

    hsv_shifted = np.stack([H_new, S_new, V_new], axis=-1).astype(np.uint8)
    rgb_shifted = cv2.cvtColor(hsv_shifted, cv2.COLOR_HSV2RGB).astype(np.float32)

    rgb_f = rgb_u8.astype(np.float32)
    tint_arr = np.array(warm_cool_tint, dtype=np.float32)[None, None, :]
    lum = (0.299 * rgb_f[..., 0] + 0.587 * rgb_f[..., 1] + 0.114 * rgb_f[..., 2]) / 255.0
    midtone_w = np.clip(1.0 - np.abs(lum - 0.38) * 1.9, 0.15, 1.0)
    rgb_tinted = np.clip(rgb_f + tint_arr * midtone_w[..., None], 0.0, 255.0)

    cw = chroma_weight[..., None]
    rgb_garment = cw * rgb_shifted + (1.0 - cw) * rgb_tinted

    gm = garment_mask[..., None]
    rgb_out = np.clip((1.0 - gm) * rgb_f + gm * rgb_garment, 0.0, 255.0).astype(np.uint8)

    return Image.fromarray(np.dstack([rgb_out, alpha_u8]), mode="RGBA")


# ---------------------------------------------------------------------------
# Dark Warm-Wood Cafe Contact Sheet Renderer (Visual Verification)
# ---------------------------------------------------------------------------
def make_warm_wood_tile(w: int, h: int) -> Image.Image:
    """Generates a dark warm wooden cafe backdrop so any cream halo or pinhole jumps out."""
    yy = np.linspace(0, 1, h, dtype=np.float32)[:, None]
    xx = np.linspace(0, 1, w, dtype=np.float32)[None, :]
    grain = (
        np.sin(yy * 75.0 + np.sin(xx * 9.0) * 1.4) * 4.0
        + np.sin(yy * 190.0) * 1.8
        + np.cos(xx * 22.0) * 1.5
    )
    vig = 1.0 - 0.32 * (((xx - 0.5) * 1.7) ** 2 + ((yy - 0.45) * 1.5) ** 2)
    r = np.clip((52.0 + grain) * vig, 14, 95)
    g = np.clip((34.0 + grain * 0.7) * vig, 9, 68)
    b = np.clip((24.0 + grain * 0.45) * vig, 7, 50)
    for seam_y in range(0, h, max(48, h // 5)):
        r[seam_y : seam_y + 2, :] *= 0.65
        g[seam_y : seam_y + 2, :] *= 0.65
        b[seam_y : seam_y + 2, :] *= 0.65
    return Image.fromarray(np.dstack([r, g, b]).astype(np.uint8), mode="RGB")


def render_contact_sheet(
    items: List[Tuple[str, Path]],
    out_path: Path,
    cols: int = 4,
    cell_w: int = 340,
    cell_h: int = 425,
    title: str = "V4 Realistic Portraits Cutout Check (Dark Warm Wood Cafe Background)",
) -> None:
    rows = (len(items) + cols - 1) // cols
    header_h = 44
    pad = 10
    W = cols * cell_w + (cols + 1) * pad
    H = header_h + rows * cell_h + (rows + 1) * pad

    sheet = Image.new("RGB", (W, H), (22, 14, 10))
    draw = ImageDraw.Draw(sheet)
    draw.text((16, 14), title, fill=(245, 224, 182))

    wood_tile = make_warm_wood_tile(cell_w, cell_h)

    for idx, (label, img_path) in enumerate(items):
        r, c = divmod(idx, cols)
        x = pad + c * (cell_w + pad)
        y = header_h + pad + r * (cell_h + pad)

        tile = wood_tile.copy().convert("RGBA")
        im = Image.open(img_path).convert("RGBA")
        iw, ih = im.size
        scale = min((cell_w - 12) / iw, (cell_h - 32) / ih)
        nw, nh = int(round(iw * scale)), int(round(ih * scale))
        im_r = im.resize((nw, nh), Image.Resampling.LANCZOS)
        tile.alpha_composite(im_r, ((cell_w - nw) // 2, cell_h - nh))

        sheet.paste(tile.convert("RGB"), (x, y))
        draw.rectangle([x, y, x + cell_w, y + 24], fill=(18, 12, 9))
        draw.text((x + 8, y + 6), label, fill=(248, 232, 195))

    out_path.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(out_path, quality=93)
    print(f"[OK] Saved contact sheet: {out_path} ({W}x{H})")


# ---------------------------------------------------------------------------
# Main Pipeline
# ---------------------------------------------------------------------------
def main() -> None:
    PORTRAITS100_DIR.mkdir(parents=True, exist_ok=True)
    GENERATED_DIR.mkdir(parents=True, exist_ok=True)

    print("=== Step 1: Slicing & Matting 10 Realistic 2x2 Portrait Sheets (40 characters) ===")
    quad_boxes = [
        (0, 0, 512, 512),       # TL
        (512, 0, 1024, 512),    # TR
        (0, 512, 512, 1024),    # BL
        (512, 512, 1024, 1024), # BR
    ]
    new_pass_images: Dict[str, Image.Image] = {}

    for sheet_idx, (sheet_name, names) in enumerate(SHEETS_SPEC, start=1):
        sheet_path = resolve_sheet_path(sheet_name)
        sheet_img = Image.open(sheet_path).convert("RGB")
        if sheet_img.size != (1024, 1024):
            sheet_img = sheet_img.resize((1024, 1024), Image.Resampling.LANCZOS)

        for q_idx, (box, char_id) in enumerate(zip(quad_boxes, names)):
            quad = sheet_img.crop(box)
            matted, stats = mat_cream_quadrant(quad)
            framed = frame_to_512x640(matted, side_pad=16, top_min_pad=48, soft_bottom_if_sharp=False)
            out_file = PORTRAITS100_DIR / f"{char_id}.png"
            framed.save(out_file, format="PNG", optimize=True)
            if char_id.startswith("char_pass_"):
                new_pass_images[char_id] = framed
            print(
                f"  [S{sheet_idx:02d}-Q{q_idx+1}] {char_id:14s} -> {out_file.name} "
                f"(bg=[{stats['bg_r']:.0f},{stats['bg_g']:.0f},{stats['bg_b']:.0f}] "
                f"trans={stats['trans_pct']:4.1f}% holes={stats['holes']})"
            )

    print("\n=== Step 2: Re-extracting Marina & Original 12 char_gen_*.png (Dark Studio Matting) ===")
    fixed_char_gen: Dict[str, Image.Image] = {}
    for char_id, jpg_name in sorted(CHAR_GEN_SOURCES.items()):
        src_path = BRAIN_DIR / jpg_name
        if not src_path.exists():
            raise FileNotFoundError(f"Missing char_gen source: {src_path}")
        src_img = Image.open(src_path).convert("RGB")
        matted, stats = mat_dark_studio_portrait(src_img)
        out_file = GENERATED_DIR / f"{char_id}.png"
        matted.save(out_file, format="PNG", optimize=True)
        fixed_char_gen[char_id] = matted
        print(
            f"  [GEN] {char_id:22s} -> {out_file.name} ({matted.size[0]}x{matted.size[1]}) "
            f"trans={stats['trans_pct']:4.1f}% holes={stats['holes']}"
        )

    # Re-create char_gen_grandma.png cleanly from newly extracted char_gen_librarian
    # (horizontally flipped + warm plum/berry cardigan shift matching Cust_gen_grandma accentColor)
    grandma_fixed = create_garment_variant(
        fixed_char_gen["char_gen_librarian"],
        mirror=True,
        hue_shift_deg=-135.0,
        sat_scale=0.84,
        val_scale=0.96,
        warm_cool_tint=(10.0, -4.0, 8.0),
        chin_frac=0.48,
    )
    grandma_out = GENERATED_DIR / "char_gen_grandma.png"
    grandma_fixed.save(grandma_out, format="PNG", optimize=True)
    fixed_char_gen["char_gen_grandma"] = grandma_fixed
    print(f"  [GEN] {'char_gen_grandma':22s} -> {grandma_out.name} ({grandma_fixed.size[0]}x{grandma_fixed.size[1]}) clean mirrored+plum variant")

    print("\n=== Step 3: Generating 42 Realistic Variations for char_pass_27..68 ===")
    base_pool: List[Tuple[str, Image.Image, float]] = []
    for i in range(1, 27):
        cid = f"char_pass_{i:02d}"
        base_pool.append((cid, new_pass_images[cid], 0.56))

    gen_order = [
        "char_gen_painter",
        "char_gen_photographer",
        "char_gen_sailor",
        "char_gen_student",
        "char_gen_traveler",
        "char_gen_violinist",
        "char_gen_conductor",
        "char_gen_courier",
        "char_gen_doctor",
        "char_gen_librarian",
        "char_gen_grandma",
        "char_gen_stewardess",
    ]
    for gid in gen_order:
        framed_g = frame_to_512x640(
            fixed_char_gen[gid],
            side_pad=18,
            top_min_pad=38,
            soft_bottom_if_sharp=True,
        )
        base_pool.append((gid, framed_g, 0.48))

    # Rich, cozy muted cafe garment palette shifts (hue_deg, sat, val, (dR, dG, dB))
    garment_palettes: List[Tuple[float, float, float, Tuple[float, float, float]]] = [
        (42.0,   0.90, 0.98, ( 14.0,   5.0,  -8.0)),  # warm ochre / amber coat
        (-48.0,  0.88, 0.96, (-10.0,   6.0,  14.0)),  # deep slate / cool teal
        (145.0,  0.82, 0.95, ( 12.0,  -4.0,  10.0)),  # vintage burgundy / plum
        (-135.0, 0.84, 0.96, ( -8.0,  10.0,  -4.0)),  # pine / forest olive
        (72.0,   0.85, 0.95, ( 10.0,   8.0,  -6.0)),  # muted moss / khaki
        (-78.0,  0.86, 0.96, ( 12.0,  -2.0,  12.0)),  # dusty mauve / mulberry
        (115.0,  0.80, 0.95, (-10.0,   8.0,  12.0)),  # midnight petrol / indigo
        (-105.0, 0.84, 0.97, ( 14.0,   3.0,  -6.0)),  # warm chestnut / russet
        (28.0,   0.88, 1.02, ( 10.0,   5.0,  -8.0)),  # caramel / cinnamon
        (-30.0,  0.88, 0.94, ( -8.0,   2.0,  12.0)),  # twilight navy
    ]

    for idx, pass_num in enumerate(range(27, 69)):
        base_id, base_img, chin_frac = base_pool[idx % len(base_pool)]
        cycle = idx // len(base_pool)
        mirror = (cycle == 0)
        pal = garment_palettes[(idx * 3 + cycle * 5) % len(garment_palettes)]
        hue_deg, sat_s, val_s, tint = pal

        variant = create_garment_variant(
            base_img,
            mirror=mirror,
            hue_shift_deg=hue_deg,
            sat_scale=sat_s,
            val_scale=val_s,
            warm_cool_tint=tint,
            chin_frac=chin_frac,
        )
        out_name = f"char_pass_{pass_num:02d}.png"
        out_file = PORTRAITS100_DIR / out_name
        variant.save(out_file, format="PNG", optimize=True)
        print(
            f"  [VAR] {out_name:18s} <- {base_id:22s} "
            f"(flip={str(mirror):5s} hue={hue_deg:+6.1f} sat={sat_s:.2f})"
        )

    print("\n=== Step 4: Rendering Dark Warm-Wood Verification Contact Sheets ===")
    check_items: List[Tuple[str, Path]] = [
        ("Marina (FIXED char_gen_stewardess)", GENERATED_DIR / "char_gen_stewardess.png"),
        ("char_story_07 (Clockmaker)",         PORTRAITS100_DIR / "char_story_07.png"),
        ("char_story_08 (Opera Singer)",       PORTRAITS100_DIR / "char_story_08.png"),
        ("char_story_09 (Baker)",              PORTRAITS100_DIR / "char_story_09.png"),
        ("char_story_10 (Astronomer)",         PORTRAITS100_DIR / "char_story_10.png"),
        ("char_story_11 (Bookseller)",         PORTRAITS100_DIR / "char_story_11.png"),
        ("char_story_12 (Tram Driver)",        PORTRAITS100_DIR / "char_story_12.png"),
        ("char_story_13 (Botanist)",           PORTRAITS100_DIR / "char_story_13.png"),
        ("char_story_14 (Jazz Saxophonist)",   PORTRAITS100_DIR / "char_story_14.png"),
        ("char_story_15 (Postmaster)",         PORTRAITS100_DIR / "char_story_15.png"),
        ("char_story_16 (Actress)",            PORTRAITS100_DIR / "char_story_16.png"),
        ("char_story_17 (Grandmaster)",        PORTRAITS100_DIR / "char_story_17.png"),
        ("char_story_18 (Meteorologist)",      PORTRAITS100_DIR / "char_story_18.png"),
        ("char_story_19 (Chef - white hat!)",  PORTRAITS100_DIR / "char_story_19.png"),
        ("char_pass_11 (Florist)",             PORTRAITS100_DIR / "char_pass_11.png"),
        ("char_pass_32 (Garment Variant)",     PORTRAITS100_DIR / "char_pass_32.png"),
    ]
    render_contact_sheet(check_items, CHECK_SHEET_OUT, cols=4)

    scratch_dir = Path(r"C:\Users\schas\.gemini\antigravity\brain\5b42c853-7034-42ae-adcc-c54b95356e84\scratch")
    gen_check_items = [
        (f"{cid} (FIXED)", GENERATED_DIR / f"{cid}.png")
        for cid in sorted(fixed_char_gen.keys())
    ] + [
        ("char_pass_17 (Silver hair)",   PORTRAITS100_DIR / "char_pass_17.png"),
        ("char_pass_25 (White curls)",   PORTRAITS100_DIR / "char_pass_25.png"),
        ("char_pass_40 (Variant)",       PORTRAITS100_DIR / "char_pass_40.png"),
        ("char_pass_60 (Gen Variant)",   PORTRAITS100_DIR / "char_pass_60.png"),
    ]
    render_contact_sheet(
        gen_check_items,
        scratch_dir / "v4_all_chargen_and_edgecases_check.jpg",
        cols=4,
        title="All 12 Fixed char_gen_* + Tricky White-Hair & Variant Cutout Check",
    )

    # Also inspect the remaining 24 brand-new portraits (story_20 + pass_01..26) so every
    # single sliced portrait is visually verified on dark warm wood!
    rest_ids = ["char_story_20"] + [f"char_pass_{i:02d}" for i in range(1, 27) if i not in (11, 17, 25)]
    rest_items = [(cid, PORTRAITS100_DIR / f"{cid}.png") for cid in rest_ids]
    render_contact_sheet(
        rest_items,
        scratch_dir / "v4_remaining_24_new_portraits_check.jpg",
        cols=6,
        cell_w=240,
        cell_h=300,
        title="Remaining 24 Brand-New Sliced Portraits Cutout Check (Dark Wood)",
    )

    total_p100 = len(list(PORTRAITS100_DIR.glob("*.png")))
    print(f"\n[DONE] Portraits100 total PNGs: {total_p100} (expected 82), Fixed char_gen: {len(fixed_char_gen)} (expected 12)")


if __name__ == "__main__":
    main()
