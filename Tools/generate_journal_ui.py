"""Generate supersampled Barista Journal (Variant 1: Wax Seal & Coffee Ring) sprites."""
import math
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

OUT_DIR = Path(__file__).resolve().parent.parent / "Assets" / "_Project" / "Art" / "UI" / "Brass"


def make_paper_texture(w, h, seed, base_rgb=(245, 231, 200), spine_side="right"):
    rng = np.random.default_rng(seed)
    y = np.linspace(0, 1, h)[:, None]
    x = np.linspace(0, 1, w)[None, :]
    img = np.zeros((h, w, 4), dtype=np.float32)
    for c in range(3):
        img[:, :, c] = base_rgb[c]

    # Subtle paper fibers & warm vignette
    noise = rng.normal(0, 3.2, (h, w))
    laid = np.sin(y * h * 0.45) * 1.4
    vignette = ((x - 0.5) ** 2 + (y - 0.5) ** 2) * 32.0

    # Book spine gutter shadow
    if spine_side == "right":
        gutter = np.exp(-((1.0 - x) / 0.09) ** 1.6) * 44.0
        outer_edge = np.exp(-(x / 0.04) ** 1.6) * 14.0
    else:
        gutter = np.exp(-(x / 0.09) ** 1.6) * 44.0
        outer_edge = np.exp(-((1.0 - x) / 0.04) ** 1.6) * 14.0

    for c, weight in enumerate((0.95, 1.0, 1.12)):
        img[:, :, c] = np.clip(img[:, :, c] + noise + laid - (vignette + gutter + outer_edge) * weight, 0, 255)
    img[:, :, 3] = 255.0
    return img


def add_coffee_ring(arr, cx, cy, r_px, seed=77):
    h, w, _ = arr.shape
    yy, xx = np.mgrid[0:h, 0:w]
    dx = xx - cx
    dy = yy - cy
    dist = np.sqrt(dx * dx + dy * dy)
    ang = np.arctan2(dy, dx)

    # Organic uneven wobble around cup rim
    wobble = 2.4 * np.sin(ang * 3 + 0.4) + 1.5 * np.cos(ang * 5 - 1.1) + 1.1 * np.sin(ang * 7 + 2.0)
    ring_d = np.abs(dist - (r_px + wobble))

    # Outer darker rim + inner softer wash + double drip smudge
    ring = np.exp(-(ring_d / 3.2) ** 2) * 0.34
    outer_rim = np.exp(-(np.abs(dist - (r_px + wobble + 2.5)) / 1.4) ** 2) * 0.24
    inner_wash = np.clip(1.0 - dist / (r_px + wobble + 1.0), 0.0, 1.0) * 0.06
    # Subtle gap modulation so ring feels hand-stamped
    gap = 0.65 + 0.35 * np.sin(ang * 2.0 - 0.8)
    stain = np.clip((ring + outer_rim) * gap + inner_wash, 0.0, 0.45)

    # Warm espresso brown tint
    espresso = np.array([104.0, 58.0, 24.0], dtype=np.float32)
    for c in range(3):
        arr[:, :, c] = arr[:, :, c] * (1.0 - stain) + espresso[c] * stain


def gen_journal_pages():
    w, h = 512, 512
    # Left page with realistic coffee-cup stain ring bottom-right
    left = make_paper_texture(w, h, seed=101, base_rgb=(245, 230, 198), spine_side="right")
    add_coffee_ring(left, cx=w * 0.77, cy=h * 0.80, r_px=78)
    add_coffee_ring(left, cx=w * 0.74, cy=h * 0.83, r_px=72)
    img_l = Image.fromarray(left.astype(np.uint8), "RGBA")
    draw_l = ImageDraw.Draw(img_l)
    draw_l.rectangle([16, 16, w - 12, h - 16], outline=(160, 122, 74, 95), width=2)
    img_l.save(OUT_DIR / "ui_journal_page_left.png")

    # Right page with delicate ruled notebook margin
    right = make_paper_texture(w, h, seed=202, base_rgb=(247, 234, 206), spine_side="left")
    img_r = Image.fromarray(right.astype(np.uint8), "RGBA")
    draw_r = ImageDraw.Draw(img_r)
    draw_r.rectangle([12, 16, w - 16, h - 16], outline=(160, 122, 74, 95), width=2)
    img_r.save(OUT_DIR / "ui_journal_page_right.png")


def gen_journal_cover():
    # 9-slice leather cover with brass corners and warm stitched inner trim (512x320)
    scale = 2
    w, h = 512 * scale, 320 * scale
    rng = np.random.default_rng(303)
    y = np.linspace(0, 1, h)[:, None]
    x = np.linspace(0, 1, w)[None, :]
    arr = np.zeros((h, w, 4), dtype=np.float32)

    # Rich dark saddle leather gradient + grain
    grain = rng.normal(0, 4.0, (h, w))
    grad = (1.0 - y) * 18.0 - ((x - 0.5) ** 2) * 24.0
    arr[:, :, 0] = np.clip(64 + grad + grain, 0, 255)
    arr[:, :, 1] = np.clip(38 + grad * 0.7 + grain * 0.7, 0, 255)
    arr[:, :, 2] = np.clip(24 + grad * 0.5 + grain * 0.5, 0, 255)
    arr[:, :, 3] = 255.0

    # Rounded mask
    mask = Image.new("L", (w, h), 0)
    md = ImageDraw.Draw(mask)
    pad = 14
    md.rounded_rectangle([pad, pad, w - pad, h - pad], radius=32, fill=255)

    # Soft shadow behind cover
    shadow = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    sd = ImageDraw.Draw(shadow)
    sd.rounded_rectangle([pad + 2, pad + 6, w - pad + 2, h - pad + 8], radius=34, fill=(0, 0, 0, 175))
    shadow = shadow.filter(ImageFilter.GaussianBlur(10))

    leather = Image.fromarray(arr.astype(np.uint8), "RGBA")
    leather.putalpha(mask)
    canvas = Image.alpha_composite(shadow, leather)
    d = ImageDraw.Draw(canvas)

    # Outer brass rim
    d.rounded_rectangle([pad, pad, w - pad, h - pad], radius=32, outline=(206, 158, 76, 255), width=6)
    d.rounded_rectangle([pad + 6, pad + 6, w - pad - 6, h - pad - 6], radius=26, outline=(128, 90, 38, 220), width=3)

    # Corner brass brackets + rivets
    c_len = 56
    for cx, cy, sx, sy in [(pad + 4, pad + 4, 1, 1), (w - pad - 4, pad + 4, -1, 1),
                           (pad + 4, h - pad - 4, 1, -1), (w - pad - 4, h - pad - 4, -1, -1)]:
        pts = [(cx, cy), (cx + sx * c_len, cy), (cx + sx * c_len, cy + sy * 16),
               (cx + sx * 16, cy + sy * 16), (cx + sx * 16, cy + sy * c_len), (cx, cy + sy * c_len)]
        d.polygon(pts, fill=(214, 168, 84, 255), outline=(120, 82, 32, 255))
        rx, ry = cx + sx * 12, cy + sy * 12
        d.ellipse([rx - 5, ry - 5, rx + 5, ry + 5], fill=(248, 220, 148, 255), outline=(105, 72, 26, 255))

    canvas = canvas.resize((512, 320), Image.Resampling.LANCZOS)
    canvas.save(OUT_DIR / "ui_journal_cover.png")


def gen_wax_seal():
    scale = 4
    s = 128 * scale
    yy, xx = np.mgrid[0:s, 0:s]
    cx = cy = s / 2.0
    dx = (xx - cx) / (s * 0.42)
    dy = (yy - cy) / (s * 0.42)
    dist = np.sqrt(dx * dx + dy * dy)
    ang = np.arctan2(dy, dx)

    # Organic melted wax edge
    edge = 1.0 + 0.065 * np.sin(ang * 5 + 0.3) + 0.045 * np.cos(ang * 7 - 1.0) + 0.03 * np.sin(ang * 3 + 2.1)
    alpha = np.clip((edge - dist) * 28.0, 0.0, 1.0)

    # Raised outer rim + recessed stamped inner disc
    rim = np.exp(-((dist - 0.82) / 0.14) ** 2)
    light = np.clip(0.55 - 0.35 * dx - 0.42 * dy + rim * 0.25, 0.15, 1.25)
    # Specular wax highlight top-left
    spec = np.exp(-(((dx + 0.32) ** 2 + (dy + 0.35) ** 2) / 0.16)) * 0.45

    arr = np.zeros((s, s, 4), dtype=np.float32)
    arr[:, :, 0] = np.clip(178 * light + spec * 140, 0, 255)
    arr[:, :, 1] = np.clip(38 * light + spec * 70, 0, 255)
    arr[:, :, 2] = np.clip(32 * light + spec * 60, 0, 255)
    arr[:, :, 3] = alpha * 255.0

    # Soft drop shadow
    seal = Image.fromarray(arr.astype(np.uint8), "RGBA")
    sh_alpha = seal.split()[3].filter(ImageFilter.GaussianBlur(10))
    shadow = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    shadow.paste((25, 10, 8, 160), (6, 10), sh_alpha)
    out = Image.alpha_composite(shadow, seal)

    # Stamped inner brass-red ring
    d = ImageDraw.Draw(out)
    r_in = int(s * 0.31)
    d.ellipse([cx - r_in, cy - r_in, cx + r_in, cy + r_in], outline=(98, 18, 16, 210), width=6)
    d.ellipse([cx - r_in + 4, cy - r_in + 4, cx + r_in - 4, cy + r_in - 4], outline=(232, 118, 106, 120), width=3)

    out = out.resize((128, 128), Image.Resampling.LANCZOS)
    out.save(OUT_DIR / "ui_wax_seal.png")


def gen_ribbon_bookmark():
    scale = 4
    w, h = 48 * scale, 160 * scale
    img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    pad = 16
    pts = [(pad, 0), (w - pad, 0), (w - pad, h - 18), (w // 2, h - 68), (pad, h - 18)]
    # Shadow
    spts = [(x + 6, y + 8) for x, y in pts]
    d.polygon(spts, fill=(0, 0, 0, 110))
    img = img.filter(ImageFilter.GaussianBlur(6))
    d = ImageDraw.Draw(img)
    d.polygon(pts, fill=(142, 34, 32, 255), outline=(92, 20, 18, 255))
    # Subtle satin sheen & gold stitched lines
    d.line([(pad + 14, 0), (pad + 14, h - 34)], fill=(214, 168, 92, 175), width=3)
    d.line([(w - pad - 14, 0), (w - pad - 14, h - 34)], fill=(214, 168, 92, 175), width=3)
    img = img.resize((48, 160), Image.Resampling.LANCZOS)
    img.save(OUT_DIR / "ui_ribbon_bookmark.png")


if __name__ == "__main__":
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    gen_journal_pages()
    gen_journal_cover()
    gen_wax_seal()
    gen_ribbon_bookmark()
    print("Generated 5 Barista Journal sprites in", OUT_DIR)
