#!/usr/bin/env python3
"""
Night Platform Cafe — Clean Studio Background Alpha Cutout Utility
==================================================================
Flood-fills and feathers solid dark studio backgrounds (e.g. `#141016` or
auto-sampled dark studio backdrops) from generated prop PNGs into smooth,
decontaminated transparent RGBA alpha — WITHOUT eating dark interior details.

Default targets (when invoked without positional paths):
  - Assets/_Project/Art/Generated/prop_brass_espresso.png
  - Assets/_Project/Art/Generated/prop_ceramic_mug.png
  - Assets/_Project/Art/Generated/prop_spice_shelf.png
  - Assets/_Project/Art/Generated/cat_windowsill.png

Usage:
  python Tools/cutout_props.py
  python Tools/cutout_props.py --out-dir ./preview Assets/_Project/Art/Generated/cat_windowsill.png
  python Tools/cutout_props.py --bg "#141016" --tolerance 32 --feather 1.5 path/to/prop.png
"""

from __future__ import annotations

import argparse
from collections import deque
from pathlib import Path
from typing import Iterable, Optional, Tuple

import numpy as np
from PIL import Image, ImageFilter


REPO_ROOT = Path(__file__).resolve().parent.parent
GENERATED_DIR = REPO_ROOT / "Assets" / "_Project" / "Art" / "Generated"
DEFAULT_PROPS = [
    "prop_brass_espresso.png",
    "prop_ceramic_mug.png",
    "prop_spice_shelf.png",
    "cat_windowsill.png",
]


def parse_hex_color(hex_str: str) -> np.ndarray:
    s = hex_str.strip().lstrip("#")
    if len(s) != 6:
        raise ValueError(f"Expected 6-digit hex color, got: {hex_str!r}")
    return np.array([int(s[0:2], 16), int(s[2:4], 16), int(s[4:6], 16)], dtype=np.float32)


def sample_border_bg(rgb: np.ndarray, strip: int = 8) -> np.ndarray:
    """Robustly estimate studio background RGB from the outer image border."""
    h, w, _ = rgb.shape
    s = max(1, min(strip, h // 10, w // 10))
    border_pixels = np.concatenate(
        [
            rgb[:s, :, :].reshape(-1, 3),
            rgb[h - s :, :, :].reshape(-1, 3),
            rgb[s : h - s, :s, :].reshape(-1, 3),
            rgb[s : h - s, w - s :, :].reshape(-1, 3),
        ],
        axis=0,
    )
    # Use median (robust even if prop touches bottom edge like a mug saucer or windowsill)
    return np.median(border_pixels, axis=0).astype(np.float32)


def color_distance(rgb: np.ndarray, ref: np.ndarray) -> np.ndarray:
    """Perceptually weighted Euclidean RGB distance in [0..~441]."""
    diff = rgb - ref[None, None, :]
    # Slight red/green/blue perceptual weights
    return np.sqrt(
        0.299 * (diff[..., 0] ** 2) * 3.0
        + 0.587 * (diff[..., 1] ** 2) * 3.0
        + 0.114 * (diff[..., 2] ** 2) * 3.0
    ).astype(np.float32)


def border_flood_fill(
    rgb: np.ndarray,
    bg_color: np.ndarray,
    tolerance: float,
    local_step: float,
) -> np.ndarray:
    """
    Fast 8-connected border-seeded flood fill.
    Removes ONLY background pixels reachable from the outer image perimeter so
    dark interior details (coffee liquid, cat pupils, shadow crevices) stay intact.
    """
    h, w, _ = rgb.shape
    dist_bg = color_distance(rgb, bg_color)
    candidate = dist_bg <= tolerance

    # Seed from all border pixels that match background
    visited = np.zeros((h, w), dtype=bool)
    queue: deque[Tuple[int, int]] = deque()

    for x in range(w):
        if candidate[0, x]:
            visited[0, x] = True
            queue.append((0, x))
        if candidate[h - 1, x] and not visited[h - 1, x]:
            visited[h - 1, x] = True
            queue.append((h - 1, x))
    for y in range(1, h - 1):
        if candidate[y, 0] and not visited[y, 0]:
            visited[y, 0] = True
            queue.append((y, 0))
        if candidate[y, w - 1] and not visited[y, w - 1]:
            visited[y, w - 1] = True
            queue.append((y, w - 1))

    # 4-connected BFS (prevents diagonal leaks across thin 1px prop rims)
    # with local gradient gate so subtle studio vignettes flow smoothly without jumping edges
    rgb_f = rgb
    local_sq = local_step * local_step
    while queue:
        y, x = queue.popleft()
        cur = rgb_f[y, x]
        if y > 0 and candidate[y - 1, x] and not visited[y - 1, x]:
            d = rgb_f[y - 1, x] - cur
            if float(d[0] * d[0] + d[1] * d[1] + d[2] * d[2]) <= local_sq:
                visited[y - 1, x] = True
                queue.append((y - 1, x))
        if y + 1 < h and candidate[y + 1, x] and not visited[y + 1, x]:
            d = rgb_f[y + 1, x] - cur
            if float(d[0] * d[0] + d[1] * d[1] + d[2] * d[2]) <= local_sq:
                visited[y + 1, x] = True
                queue.append((y + 1, x))
        if x > 0 and candidate[y, x - 1] and not visited[y, x - 1]:
            d = rgb_f[y, x - 1] - cur
            if float(d[0] * d[0] + d[1] * d[1] + d[2] * d[2]) <= local_sq:
                visited[y, x - 1] = True
                queue.append((y, x - 1))
        if x + 1 < w and candidate[y, x + 1] and not visited[y, x + 1]:
            d = rgb_f[y, x + 1] - cur
            if float(d[0] * d[0] + d[1] * d[1] + d[2] * d[2]) <= local_sq:
                visited[y, x + 1] = True
                queue.append((y, x + 1))

    return visited


def detect_enclosed_studio_holes(
    rgb: np.ndarray,
    bg_mask: np.ndarray,
    bg_color: np.ndarray,
    strict_tolerance: float,
    min_hole_area: int = 500,
) -> np.ndarray:
    """
    Optionally detect large, ultra-uniform enclosed studio background pockets
    (such as the hollow opening inside a mug handle or espresso lever loop)
    while ignoring small or textured dark interior shadows.
    """
    h, w, _ = rgb.shape
    dist = color_distance(rgb, bg_color)
    strict_cand = (dist <= strict_tolerance) & (~bg_mask)
    if not np.any(strict_cand):
        return np.zeros((h, w), dtype=bool)

    visited = np.zeros((h, w), dtype=bool)
    holes = np.zeros((h, w), dtype=bool)
    ys, xs = np.nonzero(strict_cand)

    for sy, sx in zip(ys.tolist(), xs.tolist()):
        if visited[sy, sx]:
            continue
        comp: list[Tuple[int, int]] = []
        q: deque[Tuple[int, int]] = deque([(sy, sx)])
        visited[sy, sx] = True
        while q:
            y, x = q.popleft()
            comp.append((y, x))
            for ny, nx in ((y - 1, x), (y + 1, x), (y, x - 1), (y, x + 1)):
                if 0 <= ny < h and 0 <= nx < w and strict_cand[ny, nx] and not visited[ny, nx]:
                    visited[ny, nx] = True
                    q.append((ny, nx))
        if len(comp) >= min_hole_area:
            # Verify the region is genuinely flat/uniform studio backdrop (low std dev)
            coords_y = np.array([p[0] for p in comp])
            coords_x = np.array([p[1] for p in comp])
            std_dev = float(np.mean(np.std(rgb[coords_y, coords_x], axis=0)))
            if std_dev <= 8.5:
                holes[coords_y, coords_x] = True

    return holes


def _dilate_bool(mask: np.ndarray, iterations: int = 1) -> np.ndarray:
    out = mask.copy()
    for _ in range(iterations):
        p = np.pad(out, 1, mode="constant", constant_values=False)
        out = (
            p[1:-1, 1:-1]
            | p[:-2, 1:-1]
            | p[2:, 1:-1]
            | p[1:-1, :-2]
            | p[1:-1, 2:]
            | p[:-2, :-2]
            | p[:-2, 2:]
            | p[2:, :-2]
            | p[2:, 2:]
        )
    return out


def _erode_bool(mask: np.ndarray, iterations: int = 1) -> np.ndarray:
    return ~_dilate_bool(~mask, iterations=iterations)


def cutout_image(
    img: Image.Image,
    bg_hex: Optional[str] = None,
    tolerance: float = 34.0,
    local_step: float = 28.0,
    feather_px: float = 1.4,
    detect_holes: bool = True,
) -> Tuple[Image.Image, np.ndarray, float]:
    """
    Cut out solid dark studio background from `img` into clean, feathered,
    decontaminated RGBA. Returns `(cutout_img, bg_color_rgb, transparent_pct)`.
    """
    rgba = np.asarray(img.convert("RGBA"), dtype=np.float32)
    rgb = rgba[..., :3]
    orig_alpha = rgba[..., 3] / 255.0

    # Determine reference studio background color
    if bg_hex and bg_hex.lower() != "auto":
        bg_color = parse_hex_color(bg_hex)
    else:
        bg_color = sample_border_bg(rgb)

    # 1) Border-connected flood fill (protects all dark interior prop details)
    bg_mask = border_flood_fill(rgb, bg_color, tolerance=tolerance, local_step=local_step)

    # 2) Optional flat studio hole removal (e.g. inside mug handle loop)
    if detect_holes:
        holes = detect_enclosed_studio_holes(
            rgb, bg_mask, bg_color, strict_tolerance=tolerance * 0.55, min_hole_area=500
        )
        bg_mask = bg_mask | holes

    fg_mask = ~bg_mask

    # 3) Soft anti-aliased edge band: compute ramp strictly on the 2px foreground edge touching background
    edge_band = fg_mask & _dilate_bool(bg_mask, iterations=2)
    dist_bg = color_distance(rgb, bg_color)

    alpha = fg_mask.astype(np.float32)
    # Smooth color-key transition on the 2px boundary fringe
    ramp_lo = tolerance * 0.72
    ramp_hi = tolerance * 1.65
    edge_alpha = np.clip((dist_bg - ramp_lo) / max(ramp_hi - ramp_lo, 1e-5), 0.0, 1.0)
    alpha = np.where(edge_band, edge_alpha, alpha)

    # Optional gentle Gaussian feathering strictly along the silhouette edge
    if feather_px > 0.0:
        a_img = Image.fromarray(np.clip(alpha * 255.0, 0, 255).astype(np.uint8), mode="L")
        a_blur = np.asarray(a_img.filter(ImageFilter.GaussianBlur(radius=feather_px)), dtype=np.float32) / 255.0
        # Apply blur only within a 3px collar around the silhouette so interior stays 100% solid
        collar = _dilate_bool(bg_mask, iterations=2) & _dilate_bool(fg_mask, iterations=2)
        alpha = np.where(collar, np.minimum(alpha, a_blur) * 0.45 + a_blur * 0.55, alpha)

    # Zero out tiny alpha dust in background
    alpha = np.where(alpha < 0.02, 0.0, alpha)
    alpha = alpha * orig_alpha

    # 4) Color decontamination on semi-transparent boundary pixels (eliminates dark #141016 halo fringe!)
    out_rgb = rgb.copy()
    semi = (alpha > 0.02) & (alpha < 0.96)
    if np.any(semi):
        a_safe = np.maximum(alpha[semi], 0.18)[..., None]
        # Un-premultiply studio background matte: C_fg = (C_obs - (1 - a) * C_bg) / a
        decontam = (rgb[semi] - (1.0 - alpha[semi][..., None]) * bg_color[None, :]) / a_safe
        out_rgb[semi] = np.clip(decontam, 0.0, 255.0)
    # Keep fully transparent pixels cleanly zeroed in RGB for clean mipmaps/bilinear filtering
    out_rgb[alpha <= 0.0] = 0.0

    out_rgba = np.empty_like(rgba, dtype=np.uint8)
    out_rgba[..., :3] = np.clip(out_rgb + 0.5, 0, 255).astype(np.uint8)
    out_rgba[..., 3] = np.clip(alpha * 255.0 + 0.5, 0, 255).astype(np.uint8)

    transparent_pct = float(np.mean(alpha < 0.05) * 100.0)
    return Image.fromarray(out_rgba, mode="RGBA"), bg_color, transparent_pct


def resolve_targets(paths: Iterable[str]) -> list[Path]:
    raw = list(paths)
    if not raw:
        return [GENERATED_DIR / name for name in DEFAULT_PROPS]
    resolved: list[Path] = []
    for p_str in raw:
        p = Path(p_str)
        if p.is_dir():
            resolved.extend(sorted(p.glob("*.png")))
        else:
            resolved.append(p)
    return resolved


def main(argv: Optional[list[str]] = None) -> int:
    parser = argparse.ArgumentParser(
        description="Flood-fill & feather solid dark studio backgrounds from prop PNGs into transparent RGBA."
    )
    parser.add_argument(
        "paths",
        nargs="*",
        help="PNG file(s) or directory to process. Defaults to the 4 generated café props in Assets/_Project/Art/Generated/.",
    )
    parser.add_argument(
        "--bg",
        default="auto",
        help="Background hex color (e.g. '#141016') or 'auto' to sample border pixels (default: auto).",
    )
    parser.add_argument(
        "--tolerance",
        type=float,
        default=34.0,
        help="Color distance tolerance for studio background flood-fill (default: 34.0).",
    )
    parser.add_argument(
        "--local-step",
        type=float,
        default=28.0,
        help="Max neighbor-to-neighbor RGB jump during flood-fill (default: 28.0).",
    )
    parser.add_argument(
        "--feather",
        type=float,
        default=1.4,
        help="Gaussian edge feather radius in pixels (default: 1.4).",
    )
    parser.add_argument(
        "--no-holes",
        action="store_true",
        help="Disable removal of enclosed uniform studio background pockets (e.g. inside handles).",
    )
    parser.add_argument(
        "--out-dir",
        type=Path,
        default=None,
        help="Output directory (defaults to overwriting input files in place).",
    )
    parser.add_argument(
        "--dry-run",
        action="store_true",
        help="Compute cutouts and report stats without writing files.",
    )
    args = parser.parse_args(argv)

    targets = resolve_targets(args.paths)
    processed = 0
    for src in targets:
        if not src.exists():
            print(f"  [SKIP] Not found yet: {src}")
            continue
        with Image.open(src) as im:
            out_img, bg_rgb, transp_pct = cutout_image(
                im,
                bg_hex=args.bg,
                tolerance=args.tolerance,
                local_step=args.local_step,
                feather_px=args.feather,
                detect_holes=not args.no_holes,
            )
        dst = (args.out_dir / src.name) if args.out_dir else src
        bg_hex_str = f"#{int(bg_rgb[0]):02X}{int(bg_rgb[1]):02X}{int(bg_rgb[2]):02X}"
        if args.dry_run:
            print(f"  [DRY ] {src.name:28s} bg={bg_hex_str} transparent={transp_pct:5.1f}% -> {dst}")
        else:
            dst.parent.mkdir(parents=True, exist_ok=True)
            out_img.save(dst, format="PNG", optimize=True)
            print(f"  [OK  ] {src.name:28s} bg={bg_hex_str} transparent={transp_pct:5.1f}% -> {dst}")
        processed += 1

    if processed == 0:
        print("No existing target PNGs found to process.")
    else:
        print(f"Finished cutting out {processed} prop PNG(s).")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
