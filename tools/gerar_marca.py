"""Gera a marca do Clarion (SVG, PNG, ICO e banner do README) a partir da geometria abaixo.

Uso: python tools/gerar_marca.py
Precisa de: cairosvg, Pillow.
"""
import io
import math
from pathlib import Path

import cairosvg
from fontTools.pens.recordingPen import DecomposingRecordingPen
from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.ttLib import TTFont
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "assets" / "brand"
APP = ROOT / "src" / "Clarion.App"
FONT_BOLD = APP / "Fonts" / "SpaceGrotesk-Bold.ttf"
FONT_TEXT = APP / "Fonts" / "Inter-Medium.ttf"

TEAL = "#2DD4BF"
VIOLET = "#8B5CF6"
INK = "#07080C"
TILE = "#0C0E15"

# O símbolo: um mostrador em anel com uma abertura no canto superior direito,
# por onde sai uma faísca de quatro pontas. "Medir" e "deixar limpo" na mesma forma.
CX, CY, R = 248, 268, 150
GAP_CENTER, GAP_WIDTH = 45, 74  # graus, a partir do topo, sentido horário
SPARK = (372, 142, 74)  # centro x, centro y, raio


def point(angle_deg, radius=R):
    a = math.radians(angle_deg)
    return CX + radius * math.sin(a), CY - radius * math.cos(a)


def ring_path():
    start = GAP_CENTER + GAP_WIDTH / 2
    end = GAP_CENTER - GAP_WIDTH / 2 + 360
    x1, y1 = point(start)
    x2, y2 = point(end)
    return f"M {x1:.1f} {y1:.1f} A {R} {R} 0 1 1 {x2:.1f} {y2:.1f}"


def spark_path(cx=SPARK[0], cy=SPARK[1], r=SPARK[2], waist=0.22):
    w = r * waist
    return (f"M {cx} {cy - r} C {cx + w * 0.35} {cy - w} {cx + w} {cy - w * 0.35} {cx + r} {cy} "
            f"C {cx + w} {cy + w * 0.35} {cx + w * 0.35} {cy + w} {cx} {cy + r} "
            f"C {cx - w * 0.35} {cy + w} {cx - w} {cy + w * 0.35} {cx - r} {cy} "
            f"C {cx - w} {cy - w * 0.35} {cx - w * 0.35} {cy - w} {cx} {cy - r} Z")


def svg(tile: bool, stroke: float = 56, glow: bool = True) -> str:
    defs = f"""
  <defs>
    <linearGradient id="ring" x1="90" y1="110" x2="410" y2="430" gradientUnits="userSpaceOnUse">
      <stop offset="0" stop-color="{TEAL}"/>
      <stop offset="1" stop-color="{VIOLET}"/>
    </linearGradient>
    <linearGradient id="spark" x1="300" y1="70" x2="440" y2="210" gradientUnits="userSpaceOnUse">
      <stop offset="0" stop-color="#FFFFFF"/>
      <stop offset="1" stop-color="#B9F6EC"/>
    </linearGradient>
    <radialGradient id="tileGlow" cx="150" cy="120" r="360" gradientUnits="userSpaceOnUse">
      <stop offset="0" stop-color="{TEAL}" stop-opacity="0.22"/>
      <stop offset="1" stop-color="{TEAL}" stop-opacity="0"/>
    </radialGradient>
    <filter id="blur" x="-30%" y="-30%" width="160%" height="160%"><feGaussianBlur stdDeviation="18"/></filter>
  </defs>"""
    parts = []
    if tile:
        parts.append(f'<rect width="512" height="512" rx="116" fill="{TILE}"/>')
        parts.append('<rect width="512" height="512" rx="116" fill="url(#tileGlow)"/>')
        parts.append('<rect x="3" y="3" width="506" height="506" rx="113" fill="none" stroke="#FFFFFF" stroke-opacity="0.09" stroke-width="6"/>')
    if glow:
        parts.append(f'<path d="{ring_path()}" fill="none" stroke="url(#ring)" stroke-width="{stroke}" stroke-linecap="round" opacity="0.55" filter="url(#blur)"/>')
    parts.append(f'<path d="{ring_path()}" fill="none" stroke="url(#ring)" stroke-width="{stroke}" stroke-linecap="round"/>')
    parts.append(f'<path d="{spark_path()}" fill="url(#spark)"/>')
    body = "\n  ".join(parts)
    return f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512" width="512" height="512">{defs}\n  {body}\n</svg>\n'


def render(svg_text: str, size: int, height: int | None = None) -> Image.Image:
    png = cairosvg.svg2png(bytestring=svg_text.encode(), output_width=size, output_height=height or size)
    return Image.open(io.BytesIO(png)).convert("RGBA")


# ---------- Nome (wordmark) ----------
# "Clarion" em Space Grotesk Bold convertido em contornos (não depende da fonte instalada).
# O pingo do "i" vira a mesma faísca do símbolo.

TRACKING = -12  # unidades da fonte entre letras (aperta um pouco o desenho)


def wordmark_paths(text="Clarion"):
    font = TTFont(str(FONT_BOLD))
    glyphs = font.getGlyphSet()
    cmap = font.getBestCmap()
    hmtx = font["hmtx"]
    x = 0
    paths = []
    spark_at = None
    for ch in text:
        name = cmap[ord(ch)]
        rec = DecomposingRecordingPen(glyphs)
        glyphs[name].draw(rec)
        contours, current = [], []
        for op, args in rec.value:
            current.append((op, args))
            if op in ("closePath", "endPath"):
                contours.append(current)
                current = []
        if ch == "i":
            # Tira o pingo (o contorno mais alto) e guarda onde ele ficava.
            def bottom(c):
                return min(pt[1] for _, a in c for pt in a if isinstance(pt, tuple))
            dot = max(contours, key=bottom)
            contours.remove(dot)
            xs = [pt[0] for _, a in dot for pt in a if isinstance(pt, tuple)]
            ys = [pt[1] for _, a in dot for pt in a if isinstance(pt, tuple)]
            spark_at = (x + (min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2, (max(xs) - min(xs)))
        pen = SVGPathPen(glyphs)
        for c in contours:
            for op, args in c:
                getattr(pen, op)(*args)
        paths.append((x, pen.getCommands()))
        x += hmtx[name][0] + TRACKING
    return paths, x - TRACKING, spark_at


def wordmark_group(color="#EEF0F5", height=100.0):
    """Grupo SVG com o nome; a altura é a das maiúsculas (700 unidades)."""
    paths, width, (sx, sy, sw) = wordmark_paths()
    scale = height / 700
    glyphs = "".join(f'<path transform="translate({gx} 0)" d="{d}"/>' for gx, d in paths)
    # A faísca fica um pouco maior que o pingo original, para aparecer.
    r = sw * 0.82
    sy += sw * 0.28  # sobe um pouco para não encostar na haste do "i"
    w = r * 0.22
    spark = (f"M {sx} {sy + r} C {sx + w*0.35} {sy + w} {sx + w} {sy + w*0.35} {sx + r} {sy} "
             f"C {sx + w} {sy - w*0.35} {sx + w*0.35} {sy - w} {sx} {sy - r} "
             f"C {sx - w*0.35} {sy - w} {sx - w} {sy - w*0.35} {sx - r} {sy} "
             f"C {sx - w} {sy + w*0.35} {sx - w*0.35} {sy + w} {sx} {sy + r} Z")
    group = (f'<g transform="scale({scale:.5f} {-scale:.5f})">'
             f'<g fill="{color}">{glyphs}</g>'
             f'<path d="{spark}" fill="url(#wmSpark)"/></g>')
    top = (sy + r) * scale  # a faísca passa um pouco das maiúsculas
    return group, width * scale, max(height, top)


WM_DEFS = f"""<defs>
    <linearGradient id="wmSpark" x1="0" y1="0" x2="1" y2="1">
      <stop offset="0" stop-color="{TEAL}"/>
      <stop offset="1" stop-color="{VIOLET}"/>
    </linearGradient>
    <linearGradient id="ring" x1="90" y1="110" x2="410" y2="430" gradientUnits="userSpaceOnUse">
      <stop offset="0" stop-color="{TEAL}"/>
      <stop offset="1" stop-color="{VIOLET}"/>
    </linearGradient>
    <linearGradient id="spark" x1="300" y1="70" x2="440" y2="210" gradientUnits="userSpaceOnUse">
      <stop offset="0" stop-color="#FFFFFF"/>
      <stop offset="1" stop-color="#B9F6EC"/>
    </linearGradient>
  </defs>"""


def symbol_group():
    return (f'<path d="{ring_path()}" fill="none" stroke="url(#ring)" stroke-width="56" stroke-linecap="round"/>'
            f'<path d="{spark_path()}" fill="url(#spark)"/>')


# O símbolo ocupa x 70..446, y 68..446 no quadro de 512.
SYM_BOX = (70, 68, 446, 446)


def logo_svgs(color):
    cap = 100.0
    wm, wm_w, wm_top = wordmark_group(color, cap)
    pad = 24

    # 1) Só o nome.
    w, h = wm_w + pad * 2, wm_top + pad * 2
    nome = (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w:.1f} {h:.1f}" width="{w:.0f}" height="{h:.0f}">{WM_DEFS}'
            f'<g transform="translate({pad} {pad + wm_top:.1f})">{wm}</g></svg>')

    # 2) Símbolo + nome, lado a lado. O símbolo tem 1,5x a altura das maiúsculas.
    sx0, sy0, sx1, sy1 = SYM_BOX
    sym_h = cap * 1.55
    k = sym_h / (sy1 - sy0)
    sym_w = (sx1 - sx0) * k
    gap = cap * 0.42
    w = pad + sym_w + gap + wm_w + pad
    h = pad * 2 + sym_h
    base = pad + sym_h / 2 + cap / 2
    horizontal = (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w:.1f} {h:.1f}" width="{w:.0f}" height="{h:.0f}">{WM_DEFS}'
                  f'<g transform="translate({pad - sx0 * k:.2f} {pad - sy0 * k:.2f}) scale({k:.5f})">{symbol_group()}</g>'
                  f'<g transform="translate({pad + sym_w + gap:.2f} {base:.2f})">{wm}</g></svg>')

    # 3) Símbolo em cima do nome, centralizados.
    sym_h = cap * 2.6
    k = sym_h / (sy1 - sy0)
    sym_w = (sx1 - sx0) * k
    gap = cap * 0.55
    w = max(sym_w, wm_w) + pad * 2
    h = pad + sym_h + gap + wm_top + pad
    vertical = (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w:.1f} {h:.1f}" width="{w:.0f}" height="{h:.0f}">{WM_DEFS}'
                f'<g transform="translate({(w - sym_w) / 2 - sx0 * k:.2f} {pad - sy0 * k:.2f}) scale({k:.5f})">{symbol_group()}</g>'
                f'<g transform="translate({(w - wm_w) / 2:.2f} {pad + sym_h + gap + wm_top:.2f})">{wm}</g></svg>')
    return nome, horizontal, vertical


def svg_size(text):
    import re
    m = re.search(r'width="(\d+)" height="(\d+)"', text)
    return int(m.group(1)), int(m.group(2))


def logos():
    """As 4 imagens da marca: nome, nome + ícone (horizontal e empilhado) e ícone."""
    sheet_items = []
    for suffix, color in (("", "#EEF0F5"), ("-escuro", INK)):
        nome, horizontal, vertical = logo_svgs(color)
        for name, text in (("clarion-nome", nome), ("clarion-horizontal", horizontal), ("clarion-vertical", vertical)):
            (OUT / f"{name}{suffix}.svg").write_text(text, encoding="utf-8")
            w, h = svg_size(text)
            img = render(text, w * 4, h * 4)
            img.save(OUT / f"{name}{suffix}.png")
            if not suffix:
                sheet_items.append((name, img))
    (OUT / "clarion-icone.svg").write_text(svg(tile=True), encoding="utf-8")
    icon = render(svg(tile=True), 1024)
    icon.save(OUT / "clarion-icone.png")
    sheet_items.append(("clarion-icone", icon))
    return sheet_items


def sheet(items):
    """Prancha com as 4 versões sobre o fundo do app, para apresentar."""
    w, h = 2400, 1500
    img = Image.new("RGBA", (w, h), INK)
    glow = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(glow)
    d.ellipse((-300, -500, 1300, 700), fill=(45, 212, 191, 40))
    d.ellipse((1400, 700, 2800, 1900), fill=(139, 92, 246, 50))
    img.alpha_composite(glow.filter(ImageFilter.GaussianBlur(200)))
    draw = ImageDraw.Draw(img)
    label = ImageFont.truetype(str(FONT_TEXT), 30)
    cells = [(0, 0), (1, 0), (0, 1), (1, 1)]
    titles = {"clarion-nome": "Nome", "clarion-horizontal": "Nome + ícone (horizontal)",
              "clarion-vertical": "Nome + ícone (empilhado)", "clarion-icone": "Ícone"}
    for (name, logo), (cx, cy) in zip(items, cells):
        x0, y0 = 60 + cx * 1170, 60 + cy * 700
        card = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        ImageDraw.Draw(card).rounded_rectangle((x0, y0, x0 + 1110, y0 + 640), radius=36, fill=(255, 255, 255, 10),
                                               outline=(255, 255, 255, 30), width=2)
        img.alpha_composite(card)
        box_w, box_h = 900, 440
        scale = min(box_w / logo.width, box_h / logo.height)
        logo = logo.resize((int(logo.width * scale), int(logo.height * scale)), Image.LANCZOS)
        img.alpha_composite(logo, (x0 + (1110 - logo.width) // 2, y0 + 70 + (440 - logo.height) // 2))
        draw.text((x0 + 44, y0 + 570), titles[name], font=label, fill="#A9AEBC")
    img.convert("RGB").save(OUT / "clarion-logos.png")


def banner():
    w, h = 1600, 520
    img = Image.new("RGBA", (w, h), INK)
    glow = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(glow)
    d.ellipse((-200, -420, 900, 520), fill=(45, 212, 191, 60))
    d.ellipse((1000, 120, 1900, 1000), fill=(139, 92, 246, 70))
    glow = glow.filter(ImageFilter.GaussianBlur(160))
    img.alpha_composite(glow)
    mark = render(svg(tile=False), 300)
    img.alpha_composite(mark, (150, 110))
    draw = ImageDraw.Draw(img)
    title = ImageFont.truetype(str(FONT_BOLD), 132)
    text = ImageFont.truetype(str(FONT_TEXT), 38)
    draw.text((500, 150), "Clarion", font=title, fill="#EEF0F5")
    draw.text((506, 318), "Limpeza de disco e memória para Windows,", font=text, fill="#A9AEBC")
    draw.text((506, 368), "sem apagar nada que você não revisou.", font=text, fill="#A9AEBC")
    img.convert("RGB").save(OUT / "banner.png")


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    (OUT / "simbolo.svg").write_text(svg(tile=False, glow=False), encoding="utf-8")
    (OUT / "icone.svg").write_text(svg(tile=True), encoding="utf-8")
    for size in (1024, 512, 256):
        render(svg(tile=True), size).save(OUT / f"icone-{size}.png")
    render(svg(tile=False, glow=False), 1024).save(OUT / "simbolo-1024.png")

    # Tamanhos pequenos ganham traço mais grosso e sem brilho, para continuarem legíveis.
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    frames = [render(svg(tile=True, stroke=72 if s <= 32 else 56, glow=s >= 64), s) for s in sizes]
    frames[-1].save(APP / "Assets" / "Clarion.ico", sizes=[(s, s) for s in sizes], append_images=frames[:-1])
    banner()
    sheet(logos())

    # Geometria para o XAML (mesmo desenho, usado dentro do app).
    print("RING", ring_path())
    print("SPARK", spark_path())


if __name__ == "__main__":
    (APP / "Assets").mkdir(exist_ok=True)
    main()
