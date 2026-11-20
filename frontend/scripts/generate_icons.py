# /// script
# requires-python = ">=3.12"
# dependencies = [
#   "cairosvg==2.9.1",
#   "fonttools==4.68.0",
#   "pillow==13.0.0",
# ]
# ///
"""Gera os ícones do app a partir do desenho escolhido em 19/11/2026: o R do Racha, na
Bitter ExtraBold, em mostarda sobre o azulejo, rachado ao meio, com a sombra de carimbo.

O R vira contorno vetorial (os ícones não dependem da fonte instalada). A Bitter tem licença
SIL Open Font License, que permite usar as letras num logotipo.

Uso, na pasta frontend (depois do npm ci, que traz a fonte):

    uv run scripts/generate_icons.py

As dependências deste script ficam num ambiente isolado do uv e não entram no projeto.
Os arquivos gerados vão para public/ e entram no repositório.
"""

import io
import math
from pathlib import Path

import cairosvg
from fontTools.pens.boundsPen import BoundsPen
from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.ttLib import TTFont
from PIL import Image

FRONTEND = Path(__file__).resolve().parent.parent
FONT = FRONTEND / 'node_modules/@fontsource/bitter/files/bitter-latin-800-normal.woff'
PUBLIC = FRONTEND / 'public'

AZULEJO = '#1E4C96'
MOSTARDA = '#E3A92B'
TINTA = '#2B2118'

# O desenho usa uma grade de 100 por 100, com o fundo até a borda
FONT_SIZE = 78
BASELINE = 77
SHADOW = 3.5
CORNER_RADIUS = 22  # cantos dos ícones que o sistema não recorta (aba e computador)

# A rachadura: cada pedaço do R fica de um lado da linha em zigue-zague e se afasta um pouco
PIECES = (
    ('a', 'M-10 -10H57L49 30L56 45L46 62L52 110H-10Z', -3.5, 2),
    ('b', 'M57 -10H110V110H52L46 62L56 45L49 30Z', 3.5, -2),
)

# Área segura dos ícones "maskable": o Android pode recortar o ícone em círculo, e só o
# círculo central de raio 40 (de 100) aparece sempre
SAFE_RADIUS = 40


def load_letter():
    font = TTFont(FONT)
    glyphs = font.getGlyphSet()
    name = font.getBestCmap()[ord('R')]
    path = SVGPathPen(glyphs)
    glyphs[name].draw(path)
    bounds = BoundsPen(glyphs)
    glyphs[name].draw(bounds)
    advance = font['hmtx'][name][0]
    return path.getCommands(), advance, font['head'].unitsPerEm, bounds.bounds


def letter_box(advance, units, bounds):
    """O retângulo que o R ocupa na grade de 100, com a sombra e o afastamento dos pedaços."""
    scale = FONT_SIZE / units
    left = 50 - advance * scale / 2
    x_min, y_min, x_max, y_max = bounds
    spread = max(abs(dx) for _, _, dx, _ in PIECES)
    lift = max(abs(dy) for _, _, _, dy in PIECES)
    return (
        left + x_min * scale - spread,
        BASELINE - y_max * scale - lift,
        left + x_max * scale + SHADOW + spread,
        BASELINE - y_min * scale + SHADOW + lift,
    )


def icon_svg(letter, *, rounded, scale=1.0):
    commands, advance, units, _ = letter
    size = FONT_SIZE / units
    left = 50 - advance * size / 2

    def shape(offset, color):
        return (
            f'<path d="{commands}" fill="{color}" '
            f'transform="translate({left + offset:.3f} {BASELINE + offset:.3f}) scale({size:.6f} {-size:.6f})"/>'
        )

    pieces = ''.join(
        f'<g transform="translate({dx} {dy})"><g clip-path="url(#{key})">{shape(SHADOW, TINTA)}{shape(0, MOSTARDA)}</g></g>'
        for key, _, dx, dy in PIECES
    )
    if scale != 1.0:
        pieces = f'<g transform="translate(50 50) scale({scale}) translate(-50 -50)">{pieces}</g>'
    clips = ''.join(f'<clipPath id="{key}"><path d="{path}"/></clipPath>' for key, path, _, _ in PIECES)
    corners = f' rx="{CORNER_RADIUS}"' if rounded else ''
    return (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100">'
        f'<defs>{clips}</defs><rect width="100" height="100"{corners} fill="{AZULEJO}"/>{pieces}</svg>\n'
    )


def png(svg, size):
    return cairosvg.svg2png(bytestring=svg.encode(), output_width=size, output_height=size)


def main():
    letter = load_letter()
    box = letter_box(*letter[1:])
    farthest = max(math.hypot(x - 50, y - 50) for x in (box[0], box[2]) for y in (box[1], box[3]))
    # Encolhe o desenho só no ícone maskable, e só o necessário para caber na área segura
    maskable_scale = min(1.0, math.floor(SAFE_RADIUS / farthest * 100) / 100)

    rounded = icon_svg(letter, rounded=True)
    full = icon_svg(letter, rounded=False)
    maskable = icon_svg(letter, rounded=False, scale=maskable_scale)

    # Aba do navegador: SVG para os navegadores atuais e .ico (16 e 32 px) para os antigos
    (PUBLIC / 'favicon.svg').write_text(rounded, encoding='utf-8')
    small = Image.open(io.BytesIO(png(rounded, 16)))
    Image.open(io.BytesIO(png(rounded, 32))).save(PUBLIC / 'favicon.ico', sizes=[(32, 32), (16, 16)], append_images=[small])

    # Manifesto do app: cantos arredondados no computador; no Android, o maskable, que o
    # sistema recorta no formato dos outros ícones
    (PUBLIC / 'icon-192.png').write_bytes(png(rounded, 192))
    (PUBLIC / 'icon-512.png').write_bytes(png(rounded, 512))
    (PUBLIC / 'icon-maskable-512.png').write_bytes(png(maskable, 512))

    # iPhone: fundo até a borda e sem transparência (o próprio iOS arredonda os cantos)
    (PUBLIC / 'apple-touch-icon.png').write_bytes(png(full, 180))

    print(f'R mais longe do centro: {farthest:.1f} de 100; maskable em {maskable_scale:.0%}')


if __name__ == '__main__':
    main()
