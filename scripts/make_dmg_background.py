#!/usr/bin/env python3
"""Render the SSHeer disk-image background (1x and @2x).

Requires Pillow and numpy. Example:
    python3 scripts/make_dmg_background.py Resources/dmg
"""
from __future__ import annotations

import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont


WIDTH, HEIGHT = 660, 420
SCALE = 2


def font_path(size: float, weight: str = "medium") -> ImageFont.FreeTypeFont:
    indices = {"bold": 0, "demi": 2, "medium": 5, "regular": 7}
    index = indices[weight]
    return ImageFont.truetype("/System/Library/Fonts/Avenir Next.ttc",
                              int(round(size * SCALE)), index=index)


def s(value: float) -> int:
    return int(round(value * SCALE))


def soft_layer() -> tuple[Image.Image, ImageDraw.ImageDraw]:
    layer = Image.new("RGBA", (s(WIDTH), s(HEIGHT)), (0, 0, 0, 0))
    return layer, ImageDraw.Draw(layer)


def gradient_base() -> Image.Image:
    width, height = s(WIDTH), s(HEIGHT)
    y, x = np.mgrid[0:height, 0:width].astype(np.float32)
    x /= width
    y /= height

    top = np.array([247, 251, 255], dtype=np.float32)
    bottom = np.array([236, 245, 255], dtype=np.float32)
    t = np.clip((x * 0.28 + y), 0.0, 1.0)[..., None]
    rgb = top * (1.0 - t) + bottom * t

    # Cyan bloom in the upper-right corner and a lavender bloom at the bottom-left.
    d1 = np.sqrt((x - 0.94) ** 2 + (y - 0.08) ** 2)
    bloom1 = np.clip(1.0 - d1 / 0.47, 0.0, 1.0) ** 2 * 0.32
    rgb = rgb * (1.0 - bloom1[..., None]) + np.array([171, 231, 255], dtype=np.float32) * bloom1[..., None]
    d2 = np.sqrt((x - 0.02) ** 2 + (y - 0.97) ** 2)
    bloom2 = np.clip(1.0 - d2 / 0.48, 0.0, 1.0) ** 2 * 0.23
    rgb = rgb * (1.0 - bloom2[..., None]) + np.array([199, 210, 255], dtype=np.float32) * bloom2[..., None]

    return Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8), "RGB").convert("RGBA")


def draw_dotted_grid(image: Image.Image) -> None:
    grid = Image.new("RGBA", image.size, (0, 0, 0, 0))
    draw = ImageDraw.Draw(grid)
    for gy in range(142, s(308), 24):
        for gx in range(28, s(WIDTH - 28), 28):
            draw.ellipse((gx - 1, gy - 1, gx + 1, gy + 1), fill=(82, 138, 218, 28))
    image.alpha_composite(grid)


def draw_top_strip(image: Image.Image) -> None:
    strip = Image.new("RGBA", image.size, (0, 0, 0, 0))
    pixels = strip.load()
    width = image.width
    for x in range(width):
        t = x / max(1, width - 1)
        r = int(70 + (36 - 70) * t)
        g = int(118 + (190 - 118) * t)
        b = int(255 + (237 - 255) * t)
        for y in range(s(3)):
            pixels[x, y] = (r, g, b, 255)
    image.alpha_composite(strip)


def draw_glow(image: Image.Image, center: tuple[float, float], radius: float,
              color: tuple[int, int, int], alpha: int) -> None:
    layer, draw = soft_layer()
    cx, cy = s(center[0]), s(center[1])
    r = s(radius)
    draw.ellipse((cx - r, cy - r, cx + r, cy + r), fill=(*color, alpha))
    layer = layer.filter(ImageFilter.GaussianBlur(s(26)))
    image.alpha_composite(layer)


def draw_icon_halo(image: Image.Image) -> None:
    layer, draw = soft_layer()
    for cx in (174, 486):
        draw.rounded_rectangle(
            (s(cx - 79), s(145), s(cx + 79), s(303)),
            radius=s(34),
            fill=(255, 255, 255, 128),
            outline=(255, 255, 255, 225),
            width=s(1.4),
        )
    shadow = layer.filter(ImageFilter.GaussianBlur(s(12)))
    image.alpha_composite(shadow)
    # A crisp copy keeps the rounded tile edges defined.
    crisp, draw = soft_layer()
    for cx in (174, 486):
        draw.rounded_rectangle(
            (s(cx - 79), s(145), s(cx + 79), s(303)),
            radius=s(34),
            fill=(255, 255, 255, 126),
            outline=(255, 255, 255, 212),
            width=s(1.2),
        )
    image.alpha_composite(crisp)


def draw_arrow(image: Image.Image) -> None:
    layer, draw = soft_layer()
    start_x, end_x, cy = 306, 388, 223
    count = 8
    for i in range(count):
        t = i / (count - 1)
        x = start_x + (end_x - start_x) * t
        r = s(2.3 - 0.5 * abs(t - 0.5))
        color = (int(72 + 24 * t), int(143 + 50 * t), int(255 - 2 * t), 245)
        draw.ellipse((s(x) - r, s(cy) - r, s(x) + r, s(cy) + r), fill=color)

    # Small chevron at the right end.
    draw.line([(s(391), s(cy - 7)), (s(400), s(cy)), (s(391), s(cy + 7))],
              fill=(48, 186, 244, 255), width=s(3), joint="curve")
    image.alpha_composite(layer)


def draw_bottom_pill(image: Image.Image) -> None:
    layer, draw = soft_layer()
    draw.rounded_rectangle(
        (s(136), s(326), s(524), s(370)),
        radius=s(22),
        fill=(255, 255, 255, 186),
        outline=(206, 226, 255, 235),
        width=s(1.1),
    )
    blurred = layer.filter(ImageFilter.GaussianBlur(s(8)))
    image.alpha_composite(blurred)
    crisp, draw = soft_layer()
    draw.rounded_rectangle(
        (s(136), s(326), s(524), s(370)),
        radius=s(22),
        fill=(255, 255, 255, 184),
        outline=(206, 226, 255, 232),
        width=s(1.1),
    )
    image.alpha_composite(crisp)


def draw_text(image: Image.Image) -> None:
    layer, draw = soft_layer()
    title_font = font_path(36, "bold")
    subtitle_font = font_path(13.5, "medium")
    pill_font = font_path(9.7, "demi")
    drag_font = font_path(14.8, "demi")
    ru_font = font_path(11.4, "medium")
    footer_font = font_path(9.4, "medium")

    draw.text((s(48), s(34)), "SSHeer", font=title_font, fill=(17, 35, 64, 255), anchor="lt")
    draw.text((s(50), s(82)), "Private SSH tunnel for macOS", font=subtitle_font,
              fill=(84, 108, 144, 255), anchor="lt")

    # Version badge, top right.
    draw.rounded_rectangle((s(567), s(38), s(613), s(62)), radius=s(12),
                           fill=(255, 255, 255, 190), outline=(198, 220, 252, 240), width=s(1.1))
    draw.text((s(590), s(50)), "v1.0.0", font=pill_font, fill=(79, 110, 156, 255), anchor="mm")

    # Drag instruction.
    draw.text((s(330), s(348)), "Drag SSHeer to Applications", font=drag_font,
              fill=(27, 48, 84, 255), anchor="mm")
    draw.text((s(330), s(385)), "Перетащите SSHeer в папку Applications", font=ru_font,
              fill=(97, 116, 147, 255), anchor="mm")
    draw.text((s(330), s(404)), "macOS 14+   ·   Apple Silicon", font=footer_font,
              fill=(137, 155, 185, 255), anchor="mm")
    image.alpha_composite(layer)


def draw_rings(image: Image.Image) -> None:
    layer, draw = soft_layer()
    for radius, alpha in ((120, 55), (155, 38), (190, 24)):
        cx, cy = s(628), s(42)
        r = s(radius)
        draw.ellipse((cx - r, cy - r, cx + r, cy + r), outline=(255, 255, 255, alpha),
                     width=s(1.3))
    image.alpha_composite(layer.filter(ImageFilter.GaussianBlur(s(0.3))))


def main(output_directory: str) -> None:
    out = Path(output_directory)
    out.mkdir(parents=True, exist_ok=True)

    image = gradient_base()
    draw_top_strip(image)
    draw_dotted_grid(image)
    draw_rings(image)
    draw_glow(image, (174, 223), 86, (86, 151, 255), 36)
    draw_glow(image, (486, 223), 86, (61, 193, 245), 34)
    draw_icon_halo(image)
    draw_arrow(image)
    draw_bottom_pill(image)
    draw_text(image)

    retina = image.convert("RGB")
    retina.save(out / "background@2x.png", optimize=True)
    regular = retina.resize((WIDTH, HEIGHT), Image.Resampling.LANCZOS)
    regular.save(out / "background.png", optimize=True)
    print(f"Wrote {out / 'background.png'} and {out / 'background@2x.png'}")


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("usage: make_dmg_background.py <output-directory>")
    main(sys.argv[1])
