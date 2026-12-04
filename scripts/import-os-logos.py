"""Match Font Logos outlines to the Fastfetch OS catalogue."""

import argparse
import gzip
import json
import re
import shutil
from pathlib import Path

from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.pens.transformPen import TransformPen
from fontTools.ttLib import TTFont


# Font Logos IDs whose equivalent Fastfetch name or ID differs.
FASTFETCH_NAMES = {
    "aosc": "aoscos",
    "archlinux": "arch",
    "coreos": "fedora_coreos",
    "endeavour": "endeavouros",
    "gnu-guix": "guix",
    "kali-linux": "kali",
    "leap": "opensuse-leap",
    "mxlinux": "mx",
    "pop-os": "pop",
    "qubesos": "qubes",
    "raspberry-pi": "raspbian",
    "rocky-linux": "rocky",
    "tumbleweed": "opensuse-tumbleweed",
    "tux": "linux",
}


def normalize(name):
    return "".join(character for character in name.lower() if character.isalnum())


def fastfetch_names(source):
    names = {
        normalize(path.stem): path.stem.lower()
        for path in sorted(source.glob("*/*.txt"))
    }
    for path in sorted(source.glob("*.inc")):
        entries = re.findall(
            r"\.names\s*=\s*\{([^}]+)\}[^;]*?\.lines\s*=\s*FASTFETCH_DATATEXT_LOGO_(\w+)",
            path.read_text(encoding="utf-8"),
        )
        for aliases, key in entries:
            for name in re.findall(r'"([^"]+)"', aliases):
                names[normalize(name)] = key.lower()
    return names


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("fastfetch", type=Path, help="Fastfetch source directory")
    parser.add_argument("font_logos", type=Path, help="Extracted Font Logos release bundle")
    args = parser.parse_args()

    names = fastfetch_names(args.fastfetch / "src/logo/ascii")
    # This Font Logos mark represents the GNOME desktop, while the Fastfetch entry is GNOME OS.
    names.pop("gnome", None)
    css = (args.font_logos / "assets/font-logos.css").read_text(encoding="utf-8")
    codepoints = re.findall(r'\.fl-([\w-]+)::before\s*\{\s*content:\s*"\\([\da-fA-F]+)"', css)

    logos = {}
    aliases = {}
    with TTFont(args.font_logos / "assets/font-logos.ttf") as font:
        cmap = font.getBestCmap()
        glyphs = font.getGlyphSet()
        for slug, codepoint in codepoints:
            key = names.get(normalize(FASTFETCH_NAMES.get(slug, slug)))
            if key is None or key in logos:
                continue
            glyph = glyphs[cmap[int(codepoint, 16)]]
            pen = SVGPathPen(glyphs, ntos=lambda number: f"{number:g}")
            glyph.draw(TransformPen(pen, (1, 0, 0, -1, 0, 0)))
            logos[key] = "F1 " + pen.getCommands()
            aliases[normalize(slug)] = key

    for name, key in names.items():
        if key in logos:
            aliases.setdefault(name, key)

    if not {"almalinux", "macos", "linux"} <= logos.keys():
        raise SystemExit("Could not match the required OS logos")

    assets = Path(__file__).resolve().parents[1] / "Assets"
    data = json.dumps(
        {"Logos": logos, "Aliases": aliases}, sort_keys=True, separators=(",", ":"),
    ).encode()
    (assets / "OsLogos.json.gz").write_bytes(gzip.compress(data, mtime=0))
    shutil.copyfile(args.font_logos / "LICENSE", assets / "FontLogos-LICENSE.txt")
    shutil.copyfile(args.fastfetch / "LICENSE", assets / "Fastfetch-LICENSE.txt")
    print(f"Imported {len(logos)} outlines and {len(aliases)} names")


if __name__ == "__main__":
    main()
