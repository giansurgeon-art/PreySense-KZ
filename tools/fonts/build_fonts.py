"""Build PreySense's embedded UI fonts.

PreySense Sans  <- Google Sans (variable; OFL 1.1, https://github.com/googlefonts/googlesans)
PreySense Mono  <- OpenMono Nerd (static; OFL 1.1, derived from Iosevka and Ioskeley Mono; Anomaly)

WPF cannot select variable-font instances, so Google Sans is instanced to static Regular/Medium/SemiBold/Bold.
Both fonts are subset to the Latin scripts the app's languages use (English, Spanish, French, Turkish) plus the
symbols the UI draws; Chinese and Hindi text falls back to the system fonts. The families are renamed (OFL allows
modified versions under a new name) and keep their OFL licence (see PreySense.Frontend/Fonts/FONT-LICENSES.md).

usage:
  python -m pip install fonttools
  python build_fonts.py <GoogleSans[GRAD,opsz,wght].ttf> <OpenMonoNerd-Regular.ttf> <OpenMonoNerd-Bold.ttf> <out dir>
"""
import os
import sys

from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.varLib import instancer

UNICODES = [
    *range(0x0020, 0x007F),   # Basic Latin
    *range(0x00A0, 0x0100),   # Latin-1 (accents, °, ·, ±, ×)
    *range(0x0100, 0x0250),   # Latin Extended-A/B (Turkish, French ligatures)
    *range(0x2010, 0x2028),   # dashes, quotes, bullet, ellipsis
    *range(0x2030, 0x203B),   # per-mille, primes, guillemets
    0x20AC, 0x2122, 0x2190, 0x2191, 0x2192, 0x2193, 0x2212, 0x2248, 0x2264, 0x2265, 0x2715, 0x00D7,
]


def rename(font, family, style):
    name = font['name']
    for record in list(name.names):
        if record.nameID in (1, 2, 3, 4, 6, 16, 17, 21, 22, 25):
            name.removeNames(nameID=record.nameID)
    ribbi = style in ('Regular', 'Bold')
    name.setName(family if ribbi else f'{family} {style}', 1, 3, 1, 0x409)
    name.setName(style if ribbi else 'Regular', 2, 3, 1, 0x409)
    name.setName(f'{family}-{style}', 3, 3, 1, 0x409)
    name.setName(f'{family} {style}', 4, 3, 1, 0x409)
    name.setName(f'{family.replace(" ", "")}-{style}', 6, 3, 1, 0x409)
    name.setName(family, 16, 3, 1, 0x409)
    name.setName(style, 17, 3, 1, 0x409)
    os2 = font['OS/2']
    os2.fsSelection = (os2.fsSelection & ~0b1100001) | (0b100000 if style == 'Bold' else 0b1000000 if style == 'Regular' else 0)
    font['head'].macStyle = 1 if style == 'Bold' else 0


def subset_font(font):
    options = subset.Options()
    options.layout_features = ['kern', 'liga', 'calt', 'tnum', 'lnum', 'case', 'locl', 'mark', 'mkmk']
    options.name_IDs = ['*']
    options.notdef_outline = True
    options.hinting = True
    subsetter = subset.Subsetter(options)
    subsetter.populate(unicodes=UNICODES)
    subsetter.subset(font)


def main():
    if len(sys.argv) != 5:
        sys.exit(__doc__)
    sans_src, mono_regular, mono_bold, out = sys.argv[1:]
    os.makedirs(out, exist_ok=True)
    for weight, style in [(400, 'Regular'), (500, 'Medium'), (600, 'SemiBold'), (700, 'Bold')]:
        font = TTFont(sans_src)
        font = instancer.instantiateVariableFont(font, {'wght': weight, 'opsz': 18, 'GRAD': 0}, updateFontNames=False)
        font['OS/2'].usWeightClass = weight
        subset_font(font)
        rename(font, 'PreySense Sans', style)
        font.save(os.path.join(out, f'PreySenseSans-{style}.ttf'))
    for path, style in [(mono_regular, 'Regular'), (mono_bold, 'Bold')]:
        font = TTFont(path)
        subset_font(font)
        rename(font, 'PreySense Mono', style)
        font.save(os.path.join(out, f'PreySenseMono-{style}.ttf'))
    for file in sorted(os.listdir(out)):
        if file.startswith('PreySense') and file.endswith('.ttf') and 'Symbols' not in file:
            print(f'{file}: {os.path.getsize(os.path.join(out, file)) // 1024} KB')


if __name__ == '__main__':
    main()
