#!/usr/bin/env python3
"""Build the Windows application icon from the macOS iconset PNG files.

The macOS artwork is a rounded square with transparent padding around it. On
Windows that padding made the taskbar/title-bar icon look noticeably smaller
than neighbouring application icons, so the artwork is cropped to its visible
bounds before every frame is generated. The resulting .ico contains the common
Windows sizes (including 24 and 48 px, which the shell requests for the taskbar
at 100 % and higher display scaling).

Usage:  python scripts/make_icon.py [output.ico]
Requires Pillow.
"""
from __future__ import annotations

import io
import sys
from pathlib import Path

from PIL import Image

HERE = Path(__file__).resolve().parent
REPO = HERE.parent.parent
ICONSET = REPO / "Resources" / "AppIcon.iconset"
OUTPUT = HERE.parent / "src" / "SSHeer" / "Assets" / "app.ico"

# Sizes requested by Windows for title bars, taskbar buttons, alt-tab, Explorer
# and high-DPI displays.
SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]


def main() -> int:
    output = Path(sys.argv[1]) if len(sys.argv) > 1 else OUTPUT

    master_path = ICONSET / "icon_512x512.png"
    if not master_path.exists():
        print(f"missing icon source: {master_path}", file=sys.stderr)
        return 1

    master = Image.open(master_path).convert("RGBA")
    alpha_bounds = master.getchannel("A").getbbox()
    if alpha_bounds:
        master = master.crop(alpha_bounds)

    # Use a small transparent margin so the rounded corners can still
    # anti-alias cleanly at tiny sizes, while the artwork fills almost the
    # entire canvas.
    frames: list[Image.Image] = []
    for size in SIZES:
        margin = max(0, round(size * 0.02))
        inner = size - margin * 2
        frame = Image.new("RGBA", (size, size), (0, 0, 0, 0))
        resized = master.resize((inner, inner), Image.LANCZOS)
        frame.paste(resized, (margin, margin), resized)
        frames.append(frame)

    output.parent.mkdir(parents=True, exist_ok=True)
    buffer = io.BytesIO()
    frames[-1].save(
        buffer,
        format="ICO",
        sizes=[(size, size) for size in SIZES],
        append_images=frames[:-1],
    )
    output.write_bytes(buffer.getvalue())
    print(f"wrote {output} ({len(SIZES)} sizes: {', '.join(str(s) for s in SIZES)})")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
