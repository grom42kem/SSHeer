#!/usr/bin/env python3
"""Render the SSHeer app icon into an .iconset directory.

Requires Pillow and numpy. Run from any directory:
    python3 scripts/make_icon.py Resources/AppIcon.iconset
"""
from __future__ import annotations

import math
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter


S = 2048  # render at 2x for smoother edges
CENTER = S // 2


def rounded_mask(radius: int) -> Image.Image:
    mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(mask).rounded_rectangle((200, 200, S - 200, S - 200), radius=radius, fill=255)
    return mask


def make_background() -> Image.Image:
    y, x = np.mgrid[0:S, 0:S].astype(np.float32) / float(S)
    t = np.clip((x + y) / 1.55, 0.0, 1.0)[..., None]
    top = np.array([44, 92, 255], dtype=np.float32)
    bottom = np.array([31, 190, 231], dtype=np.float32)
    rgb = top * (1.0 - t) + bottom * t

    # Soft highlight in the upper-left and depth toward the bottom.
    distance = np.sqrt((x - 0.17) ** 2 + (y - 0.11) ** 2)
    highlight = np.clip(1.0 - distance / 0.70, 0.0, 1.0) ** 2 * 0.24
    rgb = rgb * (1.0 - highlight[..., None]) + 255.0 * highlight[..., None]
    shade = np.clip((x * 0.3 + y) - 0.72, 0.0, 1.0)[..., None] * 0.20
    rgb = rgb * (1.0 - shade)

    image = Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8), "RGB").convert("RGBA")
    image.putalpha(rounded_mask(370))
    return image


def draw_glow(draw_fn, blur: int, alpha: int) -> Image.Image:
    layer = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    draw_fn(d, alpha)
    return layer.filter(ImageFilter.GaussianBlur(blur))


def main(output_dir: str) -> None:
    image = make_background()

    # Ring halo.
    def glow_ring(d: ImageDraw.ImageDraw, alpha: int) -> None:
        d.ellipse((CENTER - 540, CENTER - 540, CENTER + 540, CENTER + 540),
                  outline=(157, 236, 255, alpha), width=150)

    image = Image.alpha_composite(image, draw_glow(glow_ring, 46, 74))
    overlay = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(overlay)

    # Outer tunnel ring, an inner orbit, and small orbit markers.
    d.ellipse((CENTER - 540, CENTER - 540, CENTER + 540, CENTER + 540),
              outline=(255, 255, 255, 238), width=108)
    d.ellipse((CENTER - 404, CENTER - 404, CENTER + 404, CENTER + 404),
              outline=(255, 255, 255, 60), width=14)

    for angle in (-52, -128, 38, 142):
        rad = math.radians(angle)
        px = CENTER + math.cos(rad) * 540
        py = CENTER + math.sin(rad) * 540
        d.ellipse((px - 35, py - 35, px + 35, py + 35), fill=(255, 255, 255, 242))
        d.ellipse((px - 14, py - 14, px + 14, py + 14), fill=(61, 119, 246, 255))

    # Lock: shackle first, then the body covers its legs.
    d.rounded_rectangle((830, 642, 1218, 1110), radius=194, outline=(255, 255, 255, 255), width=122)

    # Soft shadow under the lock body.
    shadow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(shadow).rounded_rectangle((774, 926, 1276, 1410), radius=104, fill=(6, 24, 85, 95))
    overlay = Image.alpha_composite(overlay, shadow.filter(ImageFilter.GaussianBlur(28)))
    d = ImageDraw.Draw(overlay)

    d.rounded_rectangle((778, 898, 1270, 1378), radius=102, fill=(255, 255, 255, 255))

    # Keyhole in a deep indigo matching the background.
    d.ellipse((CENTER - 61, 1046, CENTER + 61, 1168), fill=(22, 46, 128, 255))
    d.rounded_rectangle((CENTER - 34, 1100, CENTER + 34, 1262), radius=30, fill=(22, 46, 128, 255))

    # A small glint on the lock body to make it feel like an app icon.
    glint = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(glint).ellipse((806, 916, 1054, 1048), fill=(255, 255, 255, 50))
    glint = glint.filter(ImageFilter.GaussianBlur(38))
    overlay = Image.alpha_composite(overlay, glint)

    image = Image.alpha_composite(image, overlay)

    # Fine inner highlight around the rounded tile.
    border = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(border).rounded_rectangle((202, 202, S - 202, S - 202), radius=368,
                                             outline=(255, 255, 255, 55), width=8)
    image = Image.alpha_composite(image, border)

    master = image.resize((1024, 1024), Image.Resampling.LANCZOS)
    os.makedirs(output_dir, exist_ok=True)
    for point_size in (16, 32, 128, 256, 512):
        scaled = master.resize((point_size, point_size), Image.Resampling.LANCZOS)
        scaled.save(os.path.join(output_dir, f"icon_{point_size}x{point_size}.png"))
        scaled2 = master.resize((point_size * 2, point_size * 2), Image.Resampling.LANCZOS)
        scaled2.save(os.path.join(output_dir, f"icon_{point_size}x{point_size}@2x.png"))
    master.save(os.path.join(output_dir, "icon_512x512@2x.png"))
    print(f"Wrote icon set to {output_dir}")


if __name__ == "__main__":
    destination = sys.argv[1] if len(sys.argv) > 1 else "Resources/AppIcon.iconset"
    main(destination)
