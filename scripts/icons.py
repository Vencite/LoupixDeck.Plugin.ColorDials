"""Draws all icons of the plugin as icons/*.png, each with its longest side at full size.

Our own drawings are below. Every other name or glyph used in the code comes from the Material Design Icons
font (Apache 2.0) in the LoupixDeck repository next to this one.
Run: uv run --with cairosvg,fonttools,pillow python scripts/icons.py
"""
import io
import json
import re
from pathlib import Path

import cairosvg
from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.ttLib import TTFont
from PIL import Image

ROOT = Path(__file__).parent.parent
OUT = ROOT / "icons"
FONTS = ROOT.parent / "LoupixDeck/LoupixDeck/Assets/Fonts"
SIZE = 144


def line(d, w=1.7, extra=""):
    return f'<path d="{d}" fill="none" stroke="#fff" stroke-width="{w}" stroke-linecap="round" stroke-linejoin="round" {extra}/>'


def fill(d, extra=""):
    return f'<path d="{d}" fill="#fff" {extra}/>'


def ring(x, y, r, w=1.7, extra=""):
    return f'<circle cx="{x}" cy="{y}" r="{r}" fill="none" stroke="#fff" stroke-width="{w}" {extra}/>'


def dot(x, y, r):
    return f'<circle cx="{x}" cy="{y}" r="{r}" fill="#fff"/>'


def box(x, y, w, h, stroke=1.5, extra=""):
    return f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="1" fill="none" stroke="#fff" stroke-width="{stroke}" {extra}/>'


PLUS = line("M19 2.5v5M16.5 5h5", 1.6)
MARKER = "M7 3h10a1 1 0 0 1 1 1v8.2L12 18l-6-5.8V4a1 1 0 0 1 1-1z"
GRID = line("M3 3h18v18h-18zM9 3v18M15 3v18M3 9h18M3 15h18", 0.9, 'opacity=".45"')

ICONS = {
    # Palettes
    "wheel": ring(12, 12, 9) + dot(12, 12, 1.8),
    "log": line("M12.5 19.5A8.5 8.5 0 1 1 19.5 11", 1.7) + dot(11, 11, 1.7)
           + line("M13.2 15.5v5h2.2M22.6 16.2a2 2 0 0 0-3 .6v2.4a1.6 1.6 0 0 0 3 0v-1h-1.2", 1.1)
           + f'<ellipse cx="17.3" cy="18" rx="1.2" ry="2.5" fill="none" stroke="#fff" stroke-width="1.1"/>',
    "bars": "".join(line(f"M{x} 4v16", 1.1, 'opacity=".5"') + line(f"M{x} 20V{y}", 2.4) for x, y in ((4.5, 13), (9.5, 8), (14.5, 11), (19.5, 6))),
    "curves": GRID + line("M3 21C10 20.5 9 14 12 11.5S15 3.5 21 3", 2.1),
    "high-clip": GRID + line("M3 21L14 7.5Q15.5 6 21 6", 2.1),
    "low-clip": GRID + line("M3 18Q8.500 18 10 16.500L21 3", 2.1),
    "window": '<ellipse cx="12" cy="12" rx="10" ry="7.500" fill="none" stroke="#fff" stroke-width="1.5" stroke-dasharray="2.6 2"/>'
              '<ellipse cx="12" cy="12" rx="6" ry="4" fill="#fff"/>',
    "node": box(4.5, 5.5, 15, 13) + line("M4.500 15h15", 1.2) + fill("M0.8 8.200l3 2-3 2z") + '<rect x="20.4" y="8.600" width="3" height="3" fill="#fff"/>',
    # Capture One
    "histogram": fill("M2 20V13L7 7l4 4 6-7 5 8v8z"),
    "color-circles": ring(12, 8, 5.2) + ring(7.700, 15.200, 5.2) + ring(16.300, 15.200, 5.2),
    **{f"tone-{name}": "".join(f'<rect x="{2 + 5.3 * bar}" y="{16 - 4 * bar}" width="3.900" height="{5 + 4 * bar}" fill="#fff" opacity="{1 if bar == at else .3}"/>' for bar in range(4))
       for at, name in enumerate(("black", "shadow", "highlight", "white"))},
    "vignette": fill("M2 4h20v16H2zM12 6.500C7.500 6.500 4.500 9 4.500 12s3 5.500 7.500 5.500 7.500-2.500 7.500-5.500-3-5.500-7.500-5.500z", 'fill-rule="evenodd"'),
    "single-pixel": box(2.5, 2.5, 19, 19, 1.5) + '<rect x="9" y="9" width="6" height="6" fill="#fff"/>',
    "before-after": box(1.5, 5, 8, 14) + line("M12 2v20", 1.6) + '<rect x="14" y="4.200" width="9" height="15.600" fill="#fff"/>',
    "reset-all": line("M4 4v9", 2) + line("M12.500 4L7.500 8.500l5 4.500M8 8.500h6a5.500 5.500 0 0 1 0 11H9", 2),
    # Windows
    "linear": '<rect x="4" y="4" width="16" height="16" fill="none" stroke="#fff" stroke-width="2.4"/>',
    "circle": ring(12, 12, 8, 2.4),
    "polygon": line("M5 18.500L19 5.500", 3.4, 'style="stroke-linecap:butt"'),
    "gradient": '<defs><linearGradient id="g" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#fff"/>'
                '<stop offset="1" stop-color="#fff" stop-opacity=".2"/></linearGradient></defs><rect x="4" y="4" width="16" height="16" fill="url(#g)"/>',
    "track-forward": fill("M7 4.500l12 7.500-12 7.500z"),
    "track-back": fill("M17 4.500L5 12l12 7.500z"),
    # Nodes
    "node-serial": box(1.5, 10, 8, 7) + box(14.5, 10, 8, 7) + line("M9.500 13.500h5") + PLUS,
    "node-parallel": box(6, 3, 8, 6) + box(6, 15, 8, 6) + line("M6 6H2.500v12H6M14 6h2.500v12H14", 1.3) + line("M21 9.500v5M18.500 12h5", 1.6),
    "node-layer": box(2, 11, 11, 9) + line("M6 11V7h11v9h-4", 1.5) + PLUS,
    "node-outside": box(2, 4, 9, 7) + box(13, 14, 9, 7) + line("M6.500 11v6.500H13", 1.5) + PLUS,
    "node-previous": box(9.5, 6, 12.5, 12) + line("M5.500 8.500L2 12l3.500 3.500", 2),
    "node-next": box(2, 6, 12.5, 12) + line("M18.500 8.500L22 12l-3.500 3.500", 2),
    # Markers
    "marker": fill(MARKER, 'transform="translate(0 1.500)"'),
    "clip-marker": fill(MARKER, 'transform="translate(3 -1) scale(.75)"') + box(1.5, 15.5, 21, 6, 1.6),
}

def save(name, svg):
    picture = Image.open(io.BytesIO(cairosvg.svg2png(bytestring=svg.encode(), output_width=4 * SIZE)))
    picture = picture.crop(picture.getchannel("A").getbbox())
    scale = SIZE / max(picture.size)
    picture = picture.resize([max(1, round(side * scale)) for side in picture.size], Image.LANCZOS)
    square = Image.new("RGBA", (SIZE, SIZE), (255, 255, 255, 0))
    square.paste(picture, ((SIZE - picture.width) // 2, (SIZE - picture.height) // 2))
    square.save(OUT / f"{name}.png", optimize=True)


def main():
    OUT.mkdir(exist_ok=True)
    for old in OUT.glob("*.png"):
        old.unlink()
    for name, body in ICONS.items():
        save(name, f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="-2 -2 28 28">{body}</svg>')
    codes = {icon[0]: int(icon[1], 16) for icon in json.loads((FONTS / "mdi-catalog.json").read_text())["icons"]}
    font = TTFont(FONTS / "materialdesignicons-webfont.ttf")
    glyphs, characters, em = font.getGlyphSet(), font.getBestCmap(), font["head"].unitsPerEm
    code = "".join(path.read_text() for folder in ("", "Commands", "Resolve", "CaptureOne") for path in (ROOT / folder).glob("*.cs"))
    wanted = {match: int(match, 16) for match in re.findall(r"\\U000(F[0-9A-F]{4})", code)}
    looks = "".join((ROOT / "Commands" / file).read_text() for file in ("KeyLook.cs", "DialLook.cs", "CaptureOneLook.cs"))
    wanted |= {name: codes[name] for name in re.findall(r'"([a-z0-9-]+)"', looks) if name in codes and name not in ICONS}
    for name, character in wanted.items():
        pen = SVGPathPen(glyphs)
        glyphs[characters[character]].draw(pen)
        save(name, f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 {-em} {em} {1.3 * em}" width="{em}" height="{1.3 * em}">'
                   f'<path transform="scale(1 -1)" fill="#fff" d="{pen.getCommands()}"/></svg>')
    print(len(ICONS) + len(wanted), "icons")


if __name__ == "__main__":
    main()
