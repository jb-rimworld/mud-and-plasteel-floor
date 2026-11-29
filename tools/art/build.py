#!/usr/bin/env python3
"""Mud & Plasteel Floor: seamless terrain textures + menu icons, made the way the vanilla floors are made.

  uv run --with numpy --with pillow python3 tools/art/build.py [--ref <dir with decoded vanilla PNGs>]

Vanilla floors (1.7 shaders TerrainHard / TerrainFadeRough) map ONE texture over 16 x 16 cells and MULTIPLY it by TerrainDef.color.
Their textures are bright, calm grayscale (GenericFloorTile mean 211 / std 14, TileStone 167 / 19); every hue is the def's <color>.
So here: one grayscale texture per floor (floortex.py), the hue in <color> in Common/Defs/TerrainDefs/Terrain_MPF.xml (COLORS below
must match the defs; the build checks it). "Less is more": one soft seam per slab, stone character only as faint mottling, no studs,
no outlines, no icons in the texture.

  Plasteel floors  1024 px (64 px per cell), one slab per cell, a thin bright plasteel inlay between the slabs.
  Mud              1024 px like vanilla Mud (512 px looked soft next to it in game), soft ruts, a few straw stalks.

Output: <mod>/Common/Textures/Terrain/MPF/*.png (gray terrain), <mod>/Common/Textures/UI/MPF/*_Icon.png (128 px menu icons, tinted:
a def with uiIconPath shows the icon as it is), tools/art/out/contact_sheet.png (tinted 5 x 5-cell views next to the vanilla floors
when --ref is given), repeat_*.png (3 x 3 repeats, tinted).
"""
import re
import sys
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont

sys.path.insert(0, str(Path(__file__).resolve().parent))
import floortex as ft  # noqa: E402

ROOT = Path(__file__).resolve().parents[2]
TEX = ROOT / "Common" / "Textures"
DEFS = ROOT / "Common" / "Defs" / "TerrainDefs" / "Terrain_MPF.xml"
OUTD = Path(__file__).resolve().parent / "out"
N = 1024
SLAB = 64

# the def colours (Terrain_MPF.xml <color>): the vanilla stone tile colours (Core TileStoneBase, Vacstone from Royalty's fine tile);
# the texture is brighter than vanilla TileStone (no dark mortar), so the plasteel floors read a step finer than the stone tiles
COLORS = {
    "Mud": (94, 74, 60),
    "PlasteelSandstone": (126, 104, 94),
    "PlasteelGranite": (105, 95, 97),
    "PlasteelLimestone": (158, 153, 135),
    "PlasteelSlate": (100, 101, 104),
    "PlasteelMarble": (132, 135, 132),
    "PlasteelVacstone": (115, 106, 98),
}


# ------------------------------------------------------------------ plasteel stone floors
def stone_layer(kind, seed):
    """the stone's own character, global (it runs across the slabs), small amplitude (luminance units)"""
    n = N
    if kind == "Sandstone":   # soft horizontal banding
        return ft.fbm(n, [(30, 3.0, 5.0, 4), (10, 2.0, 3.0, 2), (3, 1.2)], seed)
    if kind == "Granite":     # fine salt and pepper, no black dots
        return ft.fbm(n, [(28, 1.8), (1.2, 4.0)], seed) + ft.specks(n, 900, 0.9, -9, seed) + ft.specks(n, 700, 0.9, 7, seed + 1)
    if kind == "Limestone":   # very soft blotches, a few tiny shell marks
        return ft.fbm(n, [(36, 3.5), (9, 1.8), (2, 1.0)], seed) + ft.specks(n, 14, 3.2, -6, seed)
    if kind == "Slate":       # faint diagonal strata, cool and flat
        return ft.fbm(n, [(14, 3.0, 7.0, -28), (4, 1.5, 4.0, -28), (1.5, 1.0)], seed)
    if kind == "Marble":      # soft clouds and a few diffuse veins that run over the seams
        v = ft.strokes(n, 22, 260, 2.2, -9, seed, curl=1.6, soft=1.4)
        v = np.real(np.fft.ifft2(np.fft.fft2(v) * np.exp(-2 * np.pi ** 2 * 1.2 ** 2 * (np.add.outer(np.fft.fftfreq(n) ** 2, np.fft.fftfreq(n) ** 2)))))
        return ft.fbm(n, [(44, 3.0), (12, 1.5)], seed) + v
    if kind == "Vacstone":    # tiny pits
        return ft.fbm(n, [(30, 2.5), (2, 1.2)], seed) + ft.specks(n, 1100, 1.4, -10, seed)
    raise KeyError(kind)


def plasteel_floor(kind, seed):
    base = 214.0
    tone, _ = ft.tiles(N, SLAB, grout=0, depth=0, seed=seed, var=0.022, bevel=0)
    core, _ = ft.lines(N, SLAB, 3, 1.0)          # the plasteel inlay, centred on the slab border
    edge, _ = ft.lines(N, SLAB, 5.4, 1.0)        # its groove on both sides
    edge = np.clip(edge - core, 0, 1)
    stone = stone_layer(kind, seed)
    lum = base + tone + stone * (1 - edge) * (1 - core)
    lum = lum * (1 - core) + (base + 24) * core   # bright inlay
    lum = lum - 20 * edge                           # thin soft groove beside it
    lum = lum + ft.grain(N, 1.5, seed)
    return ft.finish(lum, mean=204, std_max=16, name=kind)


# ------------------------------------------------------------------ mud
def mud(seed=11):
    n = N
    lum = 200 + ft.fbm(n, [(80, 11.0), (26, 9.0), (8, 7.0), (2.5, 6.0), (1.0, 4.0)], seed)
    lum += ft.strokes(n, 9, 280, 16, -15, seed, curl=1.2, soft=6.0)           # a few soft cart ruts, no outline
    lum += ft.specks(n, 5000, 1.4, -24, seed) + ft.specks(n, 2600, 1.2, 16, seed + 5)
    lum += ft.strokes(n, 90, 20, 2.0, 40, seed + 3, curl=0.4, soft=0.8)      # straw, the hay it costs
    lum += ft.grain(n, 5, seed)
    return ft.finish(lum, mean=200, std_max=24, name="Mud")


# ------------------------------------------------------------------ icons, checks, sheets
def make_icon(gray, color, cells=2):
    """128 px menu icon: a tinted crop of `cells` x `cells` cells, rounded, dark frame (the house style of the old icons)"""
    px = gray.width // 16 * cells
    im = ft.tint(gray.crop((0, 0, px, px)), color).resize((128, 128), Image.LANCZOS)
    mask = Image.new("L", (128, 128), 0)
    ImageDraw.Draw(mask).rounded_rectangle([3, 3, 124, 124], radius=12, fill=255)
    out = Image.new("RGBA", (128, 128), (0, 0, 0, 0))
    out.paste(im, (0, 0), mask)
    ImageDraw.Draw(out).rounded_rectangle([3, 3, 124, 124], radius=12, outline=(28, 20, 17, 255), width=4)
    return out


def def_colors():
    """defName-less map texture name -> <color> as written in Terrain_MPF.xml"""
    s = DEFS.read_text(encoding="utf-8")
    out = {}
    for m in re.finditer(r"<TerrainDef[^>]*>(.*?)</TerrainDef>", s, re.S):
        b = m.group(1)
        tp = re.search(r"<texturePath>Terrain/MPF/(\w+)</texturePath>", b)
        col = re.search(r"<color>(.*?)</color>", b)
        if tp:
            out[tp.group(1)] = tuple(round(c * 255) for c in ft.parse_color(col.group(1))) if col else None
    return out


def font(sz):
    for p in ("/System/Library/Fonts/Supplemental/Arial.ttf", "/System/Library/Fonts/Helvetica.ttc"):
        try:
            return ImageFont.truetype(p, sz)
        except Exception:
            pass
    return ImageFont.load_default()


VANILLA = [  # (label, decoded vanilla texture, def colour) — Core TerrainDefs
    ("TileSandstone", "TileStone", (126, 104, 94)), ("TileGranite", "TileStone", (105, 95, 97)),
    ("TileMarble", "TileStone", (132, 135, 132)), ("MetalTile", "GenericFloorTile", (94, 94, 94)),
    ("SterileTile", "GenericFloorTile", (181, 181, 181)), ("WoodPlankFloor", "WoodFloor", (108, 78, 55)),
]


def view(gray, color, cells=5, ppc=64):
    px = gray.width // 16 * cells
    return ft.tint(gray.crop((0, 0, px, px)), color).resize((cells * ppc, cells * ppc), Image.LANCZOS)


def contact_sheet(ours, ref):
    cards = []
    if ref:
        for lab, tex, col in VANILLA:
            p = Path(ref) / (tex + ".png")
            if p.exists():
                cards.append(("vanilla " + lab, view(Image.open(p).convert("RGB"), col)))
    for name, (gray, col) in ours.items():
        cards.append((name, view(gray, col)))
    w, pad, lab = 320, 16, 22
    cols = 6
    rows = (len(cards) + cols - 1) // cols
    sh = Image.new("RGB", (cols * (w + pad) + pad, rows * (w + lab + pad) + pad), (40, 38, 36))
    d = ImageDraw.Draw(sh)
    f = font(15)
    for k, (t, im) in enumerate(cards):
        x, y = pad + (k % cols) * (w + pad), pad + (k // cols) * (w + lab + pad)
        sh.paste(im, (x, y))
        a = np.asarray(im.convert("L"), float)
        d.text((x, y + w + 3), "%s  (%.0f / %.1f)" % (t, a.mean(), a.std()), fill=(235, 230, 220), font=f)
    sh.save(OUTD / "contact_sheet.png")


def main(argv):
    ref = argv[argv.index("--ref") + 1] if "--ref" in argv else None
    OUTD.mkdir(parents=True, exist_ok=True)
    for p in OUTD.glob("detail_*.png"):
        p.unlink()
    (TEX / "Terrain/MPF").mkdir(parents=True, exist_ok=True)
    (TEX / "UI/MPF").mkdir(parents=True, exist_ok=True)
    defs = def_colors()
    made = {"Mud": mud()}
    for k, kind in enumerate(("Sandstone", "Granite", "Limestone", "Slate", "Marble", "Vacstone")):
        made["Plasteel" + kind] = plasteel_floor(kind, 20 + k)
    ours = {}
    bad = []
    for name, gray in made.items():
        col = COLORS[name]
        if defs.get(name) != col:
            bad.append("%s: def colour %s, build colour %s" % (name, defs.get(name), col))
        edge, inner = ft.seam_delta(gray)
        assert edge <= inner, "%s does not tile: wrap step %.2f, steps inside up to %.2f" % (name, edge, inner)
        gray.save(TEX / ("Terrain/MPF/%s.png" % name), optimize=True)
        make_icon(gray, col).save(TEX / ("UI/MPF/%s_Icon.png" % name), optimize=True)
        m, s = ft.stats(gray)
        fm = np.asarray(ft.tint(gray, col).convert("L"), float).mean()
        print("%-20s %4d px  gray mean %5.1f std %4.1f  seam %.2f/%.2f  on screen %5.1f" % (name, gray.width, m, s, edge, inner, fm))
        ours[name] = (gray, col)
        t = ft.tint(gray, col)
        rep = Image.new("RGB", (t.width * 3, t.height * 3))
        for a in range(3):
            for b in range(3):
                rep.paste(t, (a * t.width, b * t.height))
        rep.resize((900, 900), Image.LANCZOS).save(OUTD / ("repeat_%s.png" % name.replace("Plasteel", "")))
    if bad:
        raise SystemExit("colours in the defs do not match the build:\n  " + "\n  ".join(bad))
    contact_sheet(ours, ref)
    print("ok ->", OUTD / "contact_sheet.png")


if __name__ == "__main__":
    main(sys.argv[1:])
