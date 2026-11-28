"""Build PreySense.Frontend/Fonts/PreySenseSymbols.ttf from Google's Material Symbols Rounded variable font.

The app embeds a static, subset instance: Rounded, weight 400, outlined (FILL 0), GRAD 0, optical size 20.
WPF cannot set variable-font axes, and the full font is ~15 MB; the subset is a few KB.

usage:
  python -m pip install fonttools
  python make_symbols.py <MaterialSymbolsRounded[FILL,GRAD,opsz,wght].ttf> <...codepoints> <out.ttf> [icons.txt]

Source: https://github.com/google/material-design-icons/tree/master/variablefont (Apache License 2.0).
Add an icon: put its Material name in icons.txt, rebuild, and add its code point to Controls/Glyphs.cs.
"""
import os
import sys

from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.varLib import instancer

AXES = {"wght": 400, "FILL": 0, "GRAD": 0, "opsz": 20}


def main() -> None:
    if len(sys.argv) not in (4, 5):
        sys.exit(__doc__)
    src, codepoints_path, out = sys.argv[1:4]
    icons_path = sys.argv[4] if len(sys.argv) == 5 else os.path.join(os.path.dirname(__file__), "icons.txt")

    with open(icons_path, encoding="utf-8") as fh:
        names = [line.split("#")[0].strip() for line in fh]
    names = [n for n in names if n]

    codepoints = {}
    with open(codepoints_path, encoding="utf-8") as fh:
        for line in fh:
            name, cp = line.split()
            codepoints[name] = int(cp, 16)
    missing = [n for n in names if n not in codepoints]
    if missing:
        sys.exit(f"unknown icons: {missing}")

    static = instancer.instantiateVariableFont(TTFont(src), AXES)
    options = subset.Options()
    options.layout_features = []  # the app uses code points, not ligatures
    options.name_IDs = ["*"]
    options.notdef_outline = True
    options.hinting = False
    options.desubroutinize = True
    subsetter = subset.Subsetter(options)
    subsetter.populate(unicodes=[codepoints[n] for n in names])
    subsetter.subset(static)
    static.save(out)
    for n in names:
        print(f"{n:24} U+{codepoints[n]:04X}")


if __name__ == "__main__":
    main()
