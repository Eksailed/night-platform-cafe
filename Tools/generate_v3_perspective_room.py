"""
Generates the final Option 2 ("Высокая диорама зала — паркет-ёлочка")
1920x1080 RGBA Café Interior Frame for Unity 6:
  - Upper (Unity y=0.594..0.905): Raised 3-arch vintage railway station windows
    (18 razor-sharp transparent glass panes + brass sconces + wainscoting + baseboard)
  - Middle (Unity y=0.257..0.594, 33.6% of screen!): Deep 1-point perspective
    herringbone oak parquet floor with dual warm oval rugs under the left & right
    dining zones, soft sconce light pools, and a built-in oak credenza on the right wall
  - Bottom (Unity y=0.000..0.257): Sleek compact elevated 3/4 oak barista countertop
"""

import os
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

REPO = r"C:\Users\schas\.gemini\antigravity\scratch\NightPlatformCafe"
ART = os.path.join(REPO, "Assets", "_Project", "Art")
EXT = os.path.join(ART, "Exterior")
PROPS = os.path.join(ART, "Props")
BRAIN = r"C:\Users\schas\.gemini\antigravity\brain\1b0a325a-e92d-41de-aa1f-d71db2f092d0"
ORIG_BACKUP = os.path.join(BRAIN, "scratch", "bg_cafe_interior_frame_v2_orig.png")

W, H = 1920, 1080


def render_herringbone_diorama_floor(width: int, y_top: int, y_bot: int, vp_y: float = 228.0) -> Image.Image:
    fh = y_bot - y_top
    yy, xx = np.mgrid[0:fh, 0:width].astype(np.float32)
    screen_y = y_top + yy
    dy = np.maximum(screen_y - vp_y, 26.0)
    z = (372.0 / dy) * 1.12
    wx = (xx - width * 0.5) * (z / 1.35)
    wz = z * 5.0

    # Herringbone / diagonal chevron parquet oak blocks
    rx = (wx + wz * 115.0) * 0.7071
    rz = (wz * 115.0 - wx) * 0.7071
    plank_w = 68.0
    plank_l = 210.0
    col_i = np.floor(rx / plank_w).astype(np.int32)
    row_i = np.floor(rz / plank_l).astype(np.int32)
    u = (rx / plank_w) - np.floor(rx / plank_w)
    v = (rz / plank_l) - np.floor(rz / plank_l)

    h_val = ((col_i * 374761393 + row_i * 668265263) ^ (col_i * 1274126177)) & 0xFFFF
    tone = (h_val.astype(np.float32) / 65535.0) - 0.5
    grain = (
        np.sin(u * 24.0 + np.sin(wz * 3.0 + col_i) * 1.4) * 0.55
        + np.sin(u * 54.0 + wz) * 0.25
    )

    base_r = 104.0 + tone * 28.0 + grain * 7.0
    base_g = 67.0 + tone * 19.0 + grain * 5.0
    base_b = 40.0 + tone * 12.0 + grain * 3.2

    seam_u = np.minimum(u, 1.0 - u)
    seam_v = np.minimum(v, 1.0 - v)
    seam = np.minimum(np.clip(seam_u * 25.0, 0.0, 1.0), np.clip(seam_v * 20.0, 0.0, 1.0))
    bevel = np.clip(1.0 - np.abs(seam_u - 0.05) * 28.0, 0.0, 1.0) * 0.14

    r = base_r * (0.45 + 0.55 * seam) + bevel * 36.0
    g = base_g * (0.45 + 0.55 * seam) + bevel * 24.0
    b = base_b * (0.45 + 0.55 * seam) + bevel * 14.0

    t_norm = yy / max(1.0, fh - 1.0)
    nx = (xx / width) - 0.5

    # Dual cozy vintage oval burgundy-and-gold rugs beneath left & right dining table zones
    for cx in (0.24, 0.70):
        ex = (xx / width - cx) / 0.165
        ey = (t_norm - 0.34) / 0.30
        ed = np.sqrt(ex * ex + ey * ey)
        in_rug = ed <= 1.0
        if np.any(in_rug):
            weave = (np.sin(xx * 1.5) * np.sin(yy * 1.9)) * 3.5
            is_gold = (ed > 0.78) & (ed < 0.90)
            is_trim = ed >= 0.90
            rr = np.where(is_trim, 58.0, np.where(is_gold, 170.0, 98.0)) + weave
            rg = np.where(is_trim, 22.0, np.where(is_gold, 130.0, 42.0)) + weave * 0.6
            rb = np.where(is_trim, 24.0, np.where(is_gold, 64.0, 38.0)) + weave * 0.5
            blend = np.where(in_rug, np.clip((1.0 - ed) * 16.0, 0.0, 1.0) * 0.85, 0.0)
            r = r * (1.0 - blend) + rr * blend
            g = g * (1.0 - blend) + rg * blend
            b = b * (1.0 - blend) + rb * blend

    # Warm amber pools from the 3 arched windows & brass sconces
    lb = np.zeros_like(r)
    for lx in (0.18, 0.50, 0.82):
        dx_l = (xx / width - lx) / 0.17
        dy_l = (t_norm - 0.36) / 0.50
        lb += np.exp(-(dx_l * dx_l + dy_l * dy_l) * 1.4) * 0.28
    for sx in (0.335, 0.665):
        dx_s = (xx / width - sx) / 0.08
        dy_s = (t_norm - 0.10) / 0.30
        lb += np.exp(-(dx_s * dx_s + dy_s * dy_s) * 1.6) * 0.20

    r *= (1.0 + lb * 1.15)
    g *= (1.0 + lb * 0.96)
    b *= (1.0 + lb * 0.66)

    ao_back = 0.50 + 0.50 * np.clip(t_norm / 0.13, 0.0, 1.0)
    ao_front = 0.56 + 0.44 * np.clip((1.0 - t_norm) / 0.11, 0.0, 1.0)
    side_v = 0.74 + 0.26 * np.clip(1.0 - (np.abs(nx) / 0.54) ** 3.0, 0.0, 1.0)
    ao = ao_back * ao_front * side_v

    return Image.fromarray(
        np.stack([
            np.clip(r * ao, 0, 255).astype(np.uint8),
            np.clip(g * ao, 0, 255).astype(np.uint8),
            np.clip(b * ao, 0, 255).astype(np.uint8),
            np.full((fh, width), 255, dtype=np.uint8),
        ], axis=-1),
        "RGBA",
    )


def draw_credenza(canvas: Image.Image, x0: int, y0: int, x1: int, y1: int):
    sh = Image.new("RGBA", canvas.size, (0, 0, 0, 0))
    ImageDraw.Draw(sh).ellipse([x0 - 10, y1 - 12, x1 + 10, y1 + 16], fill=(12, 6, 3, 155))
    canvas.alpha_composite(sh.filter(ImageFilter.GaussianBlur(7)))

    ov = Image.new("RGBA", canvas.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(ov)
    fh = 15
    d.rectangle([x0 + 16, y1 - fh, x0 + 32, y1 + 2], fill=(48, 28, 16, 255), outline=(24, 14, 8, 255), width=2)
    d.rectangle([x1 - 32, y1 - fh, x1 - 16, y1 + 2], fill=(48, 28, 16, 255), outline=(24, 14, 8, 255), width=2)
    by1 = y1 - fh + 2
    th = 22
    d.rectangle([x0 + 6, y0 + th, x1 - 6, by1], fill=(78, 48, 26, 255), outline=(28, 16, 10, 255), width=3)
    mx = (x0 + x1) // 2
    for dx0, dx1 in [(x0 + 18, mx - 6), (mx + 6, x1 - 18)]:
        d.rectangle([dx0, y0 + th + 9, dx1, by1 - 9], fill=(64, 38, 22, 255), outline=(34, 20, 12, 255), width=2)
        d.rectangle([dx0 + 5, y0 + th + 14, dx1 - 5, by1 - 14], outline=(112, 74, 42, 150), width=1)
    ky = (y0 + th + by1) // 2
    d.ellipse([mx - 20, ky - 5, mx - 10, ky + 5], fill=(220, 176, 88, 255), outline=(72, 46, 18, 255), width=1)
    d.ellipse([mx + 10, ky - 5, mx + 20, ky + 5], fill=(220, 176, 88, 255), outline=(72, 46, 18, 255), width=1)
    d.polygon([(x0 + 10, y0), (x1 - 10, y0), (x1 + 5, y0 + th - 6), (x0 - 5, y0 + th - 6)], fill=(142, 95, 54, 255), outline=(36, 22, 12, 255))
    d.rectangle([x0 - 5, y0 + th - 6, x1 + 5, y0 + th + 3], fill=(98, 62, 34, 255), outline=(28, 16, 10, 255), width=2)
    d.line([(x0, y0 + th - 5), (x1, y0 + th - 5)], fill=(198, 152, 98, 170), width=2)
    canvas.alpha_composite(ov)


def main():
    src = Image.open(ORIG_BACKUP).convert("RGBA")
    sw, sh = src.size
    wall_crop = src.crop((0, 0, sw, 515))
    counter_crop = src.crop((0, 515, sw, sh))

    # Option 2 High Diorama proportions at 1920x1080:
    WALL_TOP = 79
    FLOOR_TOP = 439    # Unity y = 0.594
    COUNTER_TOP = 802  # Unity y = 0.257 (363px deep herringbone parquet floor = 33.6% of screen!)

    canvas = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    canvas.alpha_composite(wall_crop.crop((0, 0, sw, 46)).resize((W, WALL_TOP + 12), Image.LANCZOS), (0, 0))
    canvas.alpha_composite(wall_crop.resize((W, FLOOR_TOP - WALL_TOP), Image.LANCZOS), (0, WALL_TOP))

    # Baseboard molding separating back wall & herringbone floor
    bd = ImageDraw.Draw(canvas)
    bd.rectangle([0, FLOOR_TOP - 12, W, FLOOR_TOP + 2], fill=(60, 36, 20, 255))
    bd.line([(0, FLOOR_TOP - 12), (W, FLOOR_TOP - 12)], fill=(134, 92, 54, 220), width=2)
    bd.line([(0, FLOOR_TOP + 1), (W, FLOOR_TOP + 1)], fill=(22, 12, 6, 255), width=3)

    # Deep 3D Herringbone Parquet Floor + Dual Oval Rugs
    floor_img = render_herringbone_diorama_floor(W, FLOOR_TOP + 2, COUNTER_TOP + 6, vp_y=228.0)
    canvas.alpha_composite(floor_img, (0, FLOOR_TOP + 2))

    # Converging subtle left & right side-wall baseboards
    side_ov = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    sd = ImageDraw.Draw(side_ov)
    sd.polygon([(0, FLOOR_TOP - 12), (48, FLOOR_TOP - 12), (0, COUNTER_TOP)], fill=(52, 30, 18, 220))
    sd.line([(48, FLOOR_TOP - 12), (0, COUNTER_TOP)], fill=(24, 14, 8, 240), width=3)
    sd.polygon([(W, FLOOR_TOP - 12), (W - 48, FLOOR_TOP - 12), (W, COUNTER_TOP)], fill=(52, 30, 18, 220))
    sd.line([(W - 48, FLOOR_TOP - 12), (W, COUNTER_TOP)], fill=(24, 14, 8, 240), width=3)
    canvas.alpha_composite(side_ov)

    # Oak side credenza on far right back wall (for Vinyl Player & Station Cat!)
    draw_credenza(canvas, x0=1572, y0=408, x1=1880, y1=506)

    # Counter apron contact shadow
    bar_sh = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(bar_sh).rectangle([0, COUNTER_TOP - 16, W, COUNTER_TOP + 10], fill=(16, 8, 4, 150))
    canvas.alpha_composite(bar_sh.filter(ImageFilter.GaussianBlur(8)))

    # Compact elevated 3/4 oak barista workbench
    canvas.alpha_composite(counter_crop.resize((W, H - COUNTER_TOP), Image.LANCZOS), (0, COUNTER_TOP))

    out_path = os.path.join(EXT, "bg_cafe_interior_frame.png")
    canvas.save(out_path)

    arr = np.array(canvas)
    glass_rows = np.where((arr[:, :, 3] < 128).any(axis=1))[0]
    print(f"Option 2 High Diorama Frame saved: {out_path} ({W}x{H})")
    print(f"  Transparent glass Y (top-down px): {glass_rows[0]}..{glass_rows[-1]}")
    print(f"  Transparent glass Unity Y anchors: {1.0 - glass_rows[-1]/H:.3f} .. {1.0 - glass_rows[0]/H:.3f}")
    print(f"  Herringbone floor Unity Y anchors: {1.0 - COUNTER_TOP/H:.3f} .. {1.0 - FLOOR_TOP/H:.3f}")
    print(f"  Barista counter Unity Y anchors:   0.000 .. {1.0 - COUNTER_TOP/H:.3f}")


if __name__ == "__main__":
    main()
