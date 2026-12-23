"""Bygger Skojjts logotyp, favicons, appikoner och Blazor-komponenten SkojjtLogo.

Logotypen är ordet "skojjt" i Nunito Black (som konturer, så att inget typsnitt behövs) där o:et är
en prick med en bock. Se README.md i samma mapp.

Användning: python build_brand.py [sökväg till Skojjt.Web]
"""
import hashlib
import io
import os
import sys
import urllib.request

import resvg_py
import uharfbuzz as hb
from fontTools.pens.boundsPen import BoundsPen
from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.pens.transformPen import TransformPen
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
WEB = os.path.abspath(sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "..", "..", "src", "Skojjt.Web"))
WWW = os.path.join(WEB, "wwwroot")

# Nunito (SIL Open Font License) från Google Fonts, låst till en version så att bygget blir likadant varje gång.
# Typsnittet checkas inte in utan laddas ner till .cache/.
FONT_URL = ("https://raw.githubusercontent.com/google/fonts/604936664fd62c14271209b51f98e7f495dd1a3e/"
            "ofl/nunito/Nunito%5Bwght%5D.ttf")
FONT_SHA256 = "bb55a5ca5c2042335b3991af27c4d0705d0ef41cac6164ac737fd8f2a1e85207"
FONT_PATH = os.path.join(HERE, ".cache", "Nunito-wght.ttf")


def font_bytes():
    if os.path.exists(FONT_PATH):
        with open(FONT_PATH, "rb") as f:
            data = f.read()
    else:
        with urllib.request.urlopen(FONT_URL) as r:
            data = r.read()
    if hashlib.sha256(data).hexdigest() != FONT_SHA256:
        sys.exit(f"Fel kontrollsumma för typsnittet {FONT_PATH} (ta bort filen och försök igen)")
    os.makedirs(os.path.dirname(FONT_PATH), exist_ok=True)
    with open(FONT_PATH, "wb") as f:
        f.write(data)
    return data

SCOUTBLA = "#003946"
DIS = "#F2EEE6"
GUL = "#F9C04E"

# Tick in the dot's own 0..100 space (y down).
TICK = [(27, 52), (43, 67), (73, 35)]


def fmt(v):
    return ("%.1f" % v).rstrip("0").rstrip(".")


def tick_d(scale=1.0, ox=0.0, oy=0.0):
    return "M" + " L".join(f"{fmt(ox + x * scale)} {fmt(oy + y * scale)}" for x, y in TICK)


# --------------------------------------------------------------------------------------------- wordmark
tt = TTFont(io.BytesIO(font_bytes()))
inst = instantiateVariableFont(tt, {"wght": 900})
buf = io.BytesIO()
inst.save(buf)
data = buf.getvalue()
font = TTFont(io.BytesIO(data))
gs = font.getGlyphSet()
order = font.getGlyphOrder()
upm = font["head"].unitsPerEm
hbfont = hb.Font(hb.Face(hb.Blob(data)))


def bounds(g):
    bp = BoundsPen(gs)
    gs[g].draw(bp)
    return bp.bounds


hbuf = hb.Buffer()
hbuf.add_str("skojjt")
hbuf.guess_segment_properties()
hb.shape(hbfont, hbuf, {"kern": True, "liga": False})
track = -0.01 * upm
x = 0.0
letters = []
dot = None
for idx, (info, pos) in enumerate(zip(hbuf.glyph_infos, hbuf.glyph_positions)):
    g = order[info.codepoint]
    if idx == 2:
        b = bounds(g)
        dot = (x + pos.x_offset, b)
    else:
        pen = SVGPathPen(gs, ntos=fmt)
        gs[g].draw(TransformPen(pen, (1, 0, 0, -1, x + pos.x_offset, -pos.y_offset)))
        letters.append(pen.getCommands())
    x += pos.x_advance + track
width = x - track
letters_d = "".join(letters)

ox, (xmin, ymin, xmax, ymax) = dot
D = (ymax - ymin) * 1.06
CX = ox + (xmin + xmax) / 2
CY = -(ymin + ymax) / 2
S = D / 100
dot_left, dot_top = CX - D / 2, CY - D / 2
TICK_W = 14 * S
dot_tick = tick_d(S, dot_left, dot_top)

PAD = 10
top_y = -max(bounds("k")[3], bounds("t")[3], bounds("j")[3]) - PAD
bottom = -bounds("j")[1] + PAD
VB = (-PAD, top_y, width + 2 * PAD, bottom - top_y)
VB_S = " ".join(fmt(v) for v in VB)


def write_text(rel, text):
    path = os.path.join(WEB, rel)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    print("wrote", rel)


def logo_svg(ink, dark):
    if dark:
        dot_svg = (f'<mask id="t" maskUnits="userSpaceOnUse" x="{fmt(dot_left)}" y="{fmt(dot_top)}" width="{fmt(D)}" height="{fmt(D)}">'
                   f'<rect x="{fmt(dot_left)}" y="{fmt(dot_top)}" width="{fmt(D)}" height="{fmt(D)}" fill="#fff"/>'
                   f'<path d="{dot_tick}" fill="none" stroke="#000" stroke-width="{fmt(TICK_W)}" stroke-linecap="round" stroke-linejoin="round"/></mask>'
                   f'<circle cx="{fmt(CX)}" cy="{fmt(CY)}" r="{fmt(D / 2)}" fill="{GUL}" mask="url(#t)"/>')
    else:
        dot_svg = (f'<circle cx="{fmt(CX)}" cy="{fmt(CY)}" r="{fmt(D / 2)}" fill="{SCOUTBLA}"/>'
                   f'<path d="{dot_tick}" fill="none" stroke="{GUL}" stroke-width="{fmt(TICK_W)}" stroke-linecap="round" stroke-linejoin="round"/>')
    return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="{VB_S}" role="img" aria-label="Skojjt">'
            f'<title>Skojjt</title><path fill="{ink}" d="{letters_d}"/>{dot_svg}</svg>\n')


light_svg = logo_svg(SCOUTBLA, False)
write_text("wwwroot/img/logo.svg", light_svg)
write_text("wwwroot/img/logo-dark.svg", logo_svg(DIS, True))


# --------------------------------------------------------------------------------------------- icons
def dot_icon_svg(size_frac=0.92, bg=None, small=False, disc=SCOUTBLA, tick=GUL):
    """Square 100x100 icon: the dot centred, diameter size_frac of the side."""
    d = 100 * size_frac
    off = (100 - d) / 2
    s = d / 100
    w = (16 if small else 14) * s
    bg_svg = f'<rect width="100" height="100" fill="{bg}"/>' if bg else ""
    return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100">{bg_svg}'
            f'<circle cx="50" cy="50" r="{fmt(d / 2)}" fill="{disc}"/>'
            f'<path d="{tick_d(s, off, off)}" fill="none" stroke="{tick}" stroke-width="{fmt(w)}" stroke-linecap="round" stroke-linejoin="round"/></svg>')


def render(svg, px):
    png = bytes(resvg_py.svg_to_bytes(svg_string=svg, width=px, height=px))
    return Image.open(io.BytesIO(png)).convert("RGBA")


def save_png(rel, img):
    path = os.path.join(WEB, rel)
    img.save(path, optimize=True)
    print("wrote", rel, img.size)


transparent = dot_icon_svg()
transparent_small = dot_icon_svg(small=True)
opaque = dot_icon_svg(size_frac=0.64, bg=DIS)

save_png("wwwroot/favicon-16x16.png", render(transparent_small, 16))
save_png("wwwroot/favicon-32x32.png", render(transparent_small, 32))
save_png("wwwroot/favicon.png", render(transparent_small, 32))
ico_sizes = [16, 32, 48]
ico_imgs = [render(transparent_small if s <= 32 else transparent, s) for s in ico_sizes]
ico_imgs[-1].save(os.path.join(WWW, "favicon.ico"), sizes=[(s, s) for s in ico_sizes], append_images=ico_imgs[:-1])
print("wrote wwwroot/favicon.ico", ico_sizes)

save_png("wwwroot/apple-touch-icon.png", render(opaque, 180).convert("RGB"))
save_png("wwwroot/img/android-chrome-144x144.png", render(transparent, 144))
save_png("wwwroot/img/mstile-150x150.png", render(dot_icon_svg(size_frac=0.5), 270))
save_png("wwwroot/img/icon-192x192.png", render(opaque, 192))
save_png("wwwroot/img/icon-512x512.png", render(opaque, 512))

# Light logo as PNG for places that cannot take SVG.
lw = 480
lh = round(lw * VB[3] / VB[2])
png = bytes(resvg_py.svg_to_bytes(svg_string=light_svg, width=lw, height=lh))
Image.open(io.BytesIO(png)).save(os.path.join(WWW, "img", "logo.png"), optimize=True)
print("wrote wwwroot/img/logo.png", (lw, lh))

# SVG favicon that follows the browser's colour scheme.
write_text("wwwroot/favicon.svg",
           '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100">'
           f'<style>.d{{fill:{SCOUTBLA}}}.t{{stroke:{GUL}}}'
           f'@media (prefers-color-scheme:dark){{.d{{fill:{GUL}}}.t{{stroke:{SCOUTBLA}}}}}</style>'
           f'<circle class="d" cx="50" cy="50" r="48"/>'
           f'<path class="t" d="{tick_d(0.96, 2, 2)}" fill="none" stroke-width="{fmt(15 * 0.96)}" stroke-linecap="round" stroke-linejoin="round"/></svg>\n')

# --------------------------------------------------------------------------------------------- component
component = f'''@* Skojjts logotyp. GENERERAD av tools/brand/build_brand.py: ändra där, inte här.
   Bokstäverna är Nunito Black som konturer och tar temats textfärg. Pricken är Scoutblå med gul
   bock i ljust läge och gul med urstansad bock i mörkt läge. Stilar i SkojjtLogo.razor.css. *@
@using Skojjt.Web.Services
@inject ThemeService ThemeService
@implements IDisposable

<svg class="skojjt-logo @(ThemeService.IsDarkMode ? "skojjt-logo--dark" : null) @Class" style="@Style"
     viewBox="{VB_S}" role="img" aria-label="Skojjt" width="@Width">
    <title>Skojjt</title>
    <mask id="skojjt-logo-tick" maskUnits="userSpaceOnUse" x="{fmt(dot_left)}" y="{fmt(dot_top)}" width="{fmt(D)}" height="{fmt(D)}">
        <rect x="{fmt(dot_left)}" y="{fmt(dot_top)}" width="{fmt(D)}" height="{fmt(D)}" fill="#fff" />
        <path d="{dot_tick}" fill="none" stroke="#000" stroke-width="{fmt(TICK_W)}" stroke-linecap="round" stroke-linejoin="round" />
    </mask>
    <path class="skojjt-logo-letters" d="{letters_d}" />
    <g class="skojjt-logo-dot-light">
        <circle cx="{fmt(CX)}" cy="{fmt(CY)}" r="{fmt(D / 2)}" />
        <path d="{dot_tick}" fill="none" stroke-width="{fmt(TICK_W)}" stroke-linecap="round" stroke-linejoin="round" />
    </g>
    <circle class="skojjt-logo-dot-dark" cx="{fmt(CX)}" cy="{fmt(CY)}" r="{fmt(D / 2)}" mask="url(#skojjt-logo-tick)" />
</svg>

@code {{
    /// <summary>Bredd i px (höjden följer). Utelämna för att styra storleken med CSS.</summary>
    [Parameter] public int? Width {{ get; set; }}

    [Parameter] public string? Class {{ get; set; }}

    [Parameter] public string? Style {{ get; set; }}

    protected override void OnInitialized() => ThemeService.OnThemeChanged += OnThemeChanged;

    private void OnThemeChanged() => _ = InvokeAsync(StateHasChanged);

    public void Dispose() => ThemeService.OnThemeChanged -= OnThemeChanged;
}}
'''
write_text("Components/Shared/SkojjtLogo.razor", component)

write_text("Components/Shared/SkojjtLogo.razor.css", f'''/* Ljust läge: Scoutblå bokstäver (temats textfärg) och Scoutblå prick med gul bock. */
.skojjt-logo {{
    display: block;
    height: auto;
}}
.skojjt-logo-letters {{
    fill: var(--mud-palette-text-primary, {SCOUTBLA});
}}
.skojjt-logo-dot-light circle {{
    fill: {SCOUTBLA};
}}
.skojjt-logo-dot-light path {{
    stroke: {GUL};
}}
.skojjt-logo-dot-dark {{
    display: none;
    fill: {GUL};
}}

/* Mörkt läge: Dis bokstäver (temats textfärg) och gul prick med urstansad bock. dark-preload gäller
   innan kretsen har läst temat från localStorage (App.razor), så att logotypen inte blinkar. */
.skojjt-logo--dark .skojjt-logo-dot-light,
.dark-preload .skojjt-logo-dot-light {{
    display: none;
}}
.skojjt-logo--dark .skojjt-logo-dot-dark,
.dark-preload .skojjt-logo-dot-dark {{
    display: inline;
}}
.dark-preload .skojjt-logo-letters {{
    fill: {DIS};
}}
''')
