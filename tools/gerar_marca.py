"""Gera a marca do Limpador (SVG, PNG, ICO e banner do README) a partir da geometria abaixo.

Uso: python tools/gerar_marca.py
Precisa de: cairosvg, Pillow.
"""
import io
import math
from pathlib import Path

import cairosvg
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "assets" / "brand"
APP = ROOT / "src" / "Limpador.App"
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


def render(svg_text: str, size: int) -> Image.Image:
    png = cairosvg.svg2png(bytestring=svg_text.encode(), output_width=size, output_height=size)
    return Image.open(io.BytesIO(png)).convert("RGBA")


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
    draw.text((500, 150), "Limpador", font=title, fill="#EEF0F5")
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
    frames[-1].save(APP / "Assets" / "Limpador.ico", sizes=[(s, s) for s in sizes], append_images=frames[:-1])
    banner()

    # Geometria para o XAML (mesmo desenho, usado dentro do app).
    print("RING", ring_path())
    print("SPARK", spark_path())


if __name__ == "__main__":
    (APP / "Assets").mkdir(exist_ok=True)
    main()
