"""Floor texture kit (numpy): grayscale, seamless terrain textures in the manner of the vanilla floors.

How vanilla floors work (1.7 shaders TerrainHard / TerrainFadeRough): the texture covers 16 x 16 cells (uv = world / 16) and is
MULTIPLIED by TerrainDef.color. Vanilla surface textures are bright, low-contrast grayscale (GenericFloorTile: mean 211, std 14;
TileStone 167/19; SmoothStone 188/8) and all hue comes from <color>. This kit builds textures the same way:

  lum = base + tiles/grout + soft noise + fine grain         (float, 0..255)
  finish(lum)  -> checks mean/std, returns an 8-bit RGB image (gray; no alpha: Hard floors ignore it, FadeRough fades by vertex alpha)

Everything here is periodic by construction (FFT noise, grids that divide the size, wrapped point sets), so every texture tiles
without a seam; seam_delta() measures it. The same file lives in Mud and Plasteel Floor (tools/art/floortex.py) and in
Definitely Not Dev Mode (tools/art/dndmart/floortex.py).
"""
import numpy as np
from PIL import Image


# ---------------------------------------------------------------- noise
def _freq(n):
    f = np.fft.fftfreq(n)
    return np.meshgrid(f, f)  # fx (columns), fy (rows)


def noise(n, sigma, seed, aniso=1.0, angle=0.0):
    """Gaussian-filtered white noise on a torus (exactly tileable), std 1. sigma = feature size in px; aniso > 1 stretches the
    features along `angle` (degrees, 0 = horizontal)."""
    rng = np.random.default_rng(seed)
    w = rng.normal(0, 1, (n, n))
    fx, fy = _freq(n)
    a = np.radians(angle)
    u = fx * np.cos(a) + fy * np.sin(a)      # along the stretch direction
    v = -fx * np.sin(a) + fy * np.cos(a)
    su, sv = sigma * aniso, sigma
    g = np.exp(-2 * np.pi ** 2 * ((su * u) ** 2 + (sv * v) ** 2))
    out = np.real(np.fft.ifft2(np.fft.fft2(w) * g))
    return (out - out.mean()) / (out.std() + 1e-9)


def fbm(n, octaves, seed):
    """sum of noise() octaves: [(sigma, amplitude[, aniso, angle]), ...]"""
    out = np.zeros((n, n))
    for k, o in enumerate(octaves):
        s, amp = o[0], o[1]
        out += amp * noise(n, s, seed * 7 + k, *(o[2:] if len(o) > 2 else ()))
    return out


def grain(n, amount, seed):
    """per-pixel grain, uniform +-amount"""
    return np.random.default_rng(seed + 991).uniform(-amount, amount, (n, n))


# ---------------------------------------------------------------- tiles
def _band(d, half, soft=0.8):
    """1 inside a band of half-width `half` around d = 0, soft edge of `soft` px"""
    return np.clip((half + soft - np.abs(d)) / (2 * soft), 0, 1)


def tiles(n, tile, grout, depth, seed, var=0.025, bevel=0.0, edge_soft=0.8, tile_h=None, offset_rows=False):
    """Square (or tile x tile_h) tiles, one grout line centred on every tile border.
    Returns (lum offset, tile id map). depth = how much darker the grout is (luminance units), var = tile-to-tile tone jitter
    (fraction of 210), bevel = light top/left + dark bottom/right edge (luminance units, 0 = none). offset_rows = running bond."""
    tile_h = tile_h or tile
    assert n % tile == 0 and n % tile_h == 0, "tiles must divide the texture"
    y, x = np.mgrid[0:n, 0:n].astype(float) + 0.5   # pixel centres: a border lies between two pixels, symmetric
    row = (y // tile_h).astype(int)
    xs = x + (np.where(row % 2 == 1, tile / 2, 0) if offset_rows else 0)
    col = ((xs // tile) % (n // tile)).astype(int)
    lx = np.mod(xs, tile)            # 0..tile
    ly = np.mod(y, tile_h)
    dx = np.minimum(lx, tile - lx)  # distance to the nearest vertical border
    dy = np.minimum(ly, tile_h - ly)
    g = np.maximum(_band(dx, grout / 2, edge_soft), _band(dy, grout / 2, edge_soft))
    ids = row * 1000 + col
    rng = np.random.default_rng(seed)
    tone = rng.uniform(-var, var, (n // tile_h + 1, n // tile + 2)) * 210
    off = tone[row % (n // tile_h), col]
    off = off * (1 - g) - depth * g
    if bevel:
        hl = _band(lx - grout / 2 - 1, 0.7, 0.6) + _band(ly - grout / 2 - 1, 0.7, 0.6)       # just inside top/left edge
        sh = _band(tile - lx - grout / 2 - 1, 0.7, 0.6) + _band(tile_h - ly - grout / 2 - 1, 0.7, 0.6)
        off += (np.clip(hl, 0, 1) - np.clip(sh, 0, 1)) * bevel * (1 - g)
    return off, ids


def lines(n, period, width, amount, axis="both", edge_soft=0.8):
    """thin straight lines every `period` px (on the period borders), +amount luminance (negative = darker)"""
    y, x = np.mgrid[0:n, 0:n].astype(float) + 0.5
    m = np.zeros((n, n))
    if axis in ("both", "x"):
        d = np.minimum(np.mod(x, period), period - np.mod(x, period))
        m = np.maximum(m, _band(d, width / 2, edge_soft))
    if axis in ("both", "y"):
        d = np.minimum(np.mod(y, period), period - np.mod(y, period))
        m = np.maximum(m, _band(d, width / 2, edge_soft))
    return m * amount, m


def cells_voronoi(n, grid, seed, jitter=0.85):
    """Periodic jittered-grid Voronoi: one point per grid cell (grid px). Returns (d1, d2, id): distance to the nearest and second
    nearest point and the nearest point's id. d2 - d1 is small along stone borders."""
    k = n // grid
    rng = np.random.default_rng(seed)
    px = (np.arange(k)[None, :] + 0.5 + rng.uniform(-jitter / 2, jitter / 2, (k, k))) * grid
    py = (np.arange(k)[:, None] + 0.5 + rng.uniform(-jitter / 2, jitter / 2, (k, k))) * grid
    y, x = np.mgrid[0:n, 0:n].astype(float)
    ci, cj = (y // grid).astype(int), (x // grid).astype(int)
    d1 = np.full((n, n), 1e9); d2 = np.full((n, n), 1e9); idm = np.zeros((n, n), int)
    for di in (-1, 0, 1):
        for dj in (-1, 0, 1):
            ii, jj = ci + di, cj + dj
            wi, wj = ii % k, jj % k
            qx = px[wi, wj] + (jj - wj) * grid
            qy = py[wi, wj] + (ii - wi) * grid
            d = np.hypot(x - qx, y - qy)
            pid = wi * k + wj
            closer = d < d1
            d2 = np.where(closer, d1, np.minimum(d2, d))
            idm = np.where(closer, pid, idm)
            d1 = np.where(closer, d, d1)
    return d1, d2, idm


def specks(n, count, radius, amount, seed, soft=0.7):
    """small round marks (wrapped), +amount luminance at the centre (negative = darker)"""
    rng = np.random.default_rng(seed + 313)
    out = np.zeros((n, n))
    r = int(np.ceil(radius + 2))
    yy, xx = np.mgrid[-r:r + 1, -r:r + 1]
    for _ in range(count):
        cx, cy = rng.uniform(0, n, 2)
        fx, fy = cx - int(cx), cy - int(cy)
        rr = radius * rng.uniform(0.6, 1.2)
        m = np.clip((rr + soft - np.hypot(xx - fx, yy - fy)) / (2 * soft), 0, 1) * amount * rng.uniform(0.6, 1.0)
        ys = (np.arange(int(cy) - r, int(cy) + r + 1)) % n
        xs = (np.arange(int(cx) - r, int(cx) + r + 1)) % n
        out[np.ix_(ys, xs)] += m
    return out


def strokes(n, count, length, width, amount, seed, curl=0.6, angle=None, soft=0.6):
    """short thin strokes (straw, veins), wrapped; amount = luminance at the stroke"""
    rng = np.random.default_rng(seed + 717)
    out = np.zeros((n, n))
    for _ in range(count):
        x, y = rng.uniform(0, n, 2)
        a = np.radians(angle if angle is not None else rng.uniform(0, 180))
        L = length * rng.uniform(0.6, 1.3)
        steps = max(4, int(L / 1.5))
        da = rng.uniform(-curl, curl) / steps
        amt = amount * rng.uniform(0.6, 1.0)
        r = int(np.ceil(width + 2))
        yy, xx = np.mgrid[-r:r + 1, -r:r + 1]
        for s in range(steps):
            x += np.cos(a) * L / steps; y += np.sin(a) * L / steps; a += da
            fx, fy = x - np.floor(x), y - np.floor(y)
            m = np.clip((width / 2 + soft - np.hypot(xx - fx, yy - fy)) / (2 * soft), 0, 1) * amt
            ys = (np.arange(int(np.floor(y)) - r, int(np.floor(y)) + r + 1)) % n
            xs = (np.arange(int(np.floor(x)) - r, int(np.floor(x)) + r + 1)) % n
            sub = out[np.ix_(ys, xs)]
            out[np.ix_(ys, xs)] = np.where(np.abs(m) > np.abs(sub), m, sub)
    return out


# ---------------------------------------------------------------- finishing + checks
def finish(lum, mean=None, std_max=None, name="", lo=None, hi=None):
    """lum (float) -> 8-bit gray RGB image; optional exact mean and asserted std (vanilla-like: mean 195-225, std <= 14..22)"""
    a = np.asarray(lum, float)
    if mean is not None:
        a = a - a.mean() + mean
    a = np.clip(a, 0, 255)
    s = a.std()
    if std_max is not None:
        assert s <= std_max, "%s: luminance std %.1f > %.1f (too much contrast for a vanilla-like floor)" % (name, s, std_max)
    if lo is not None:
        assert lo <= a.mean() <= hi, "%s: mean %.1f outside %s..%s" % (name, a.mean(), lo, hi)
    g = np.round(a).astype(np.uint8)
    return Image.fromarray(np.stack([g, g, g], -1), "RGB")


def stats(im):
    a = np.asarray(im.convert("L"), float)
    return a.mean(), a.std()


def seam_delta(im):
    """(wrap step, limit): the mean step from the last to the first column (row) against the 99th percentile of the mean steps
    between all neighbouring columns (rows) inside; a texture tiles cleanly when the wrap step is not larger than those."""
    a = np.asarray(im.convert("L"), float)
    res = []
    for b in (a, a.T):
        steps = np.abs(np.diff(b, axis=1)).mean(axis=0)
        res.append((np.abs(b[:, -1] - b[:, 0]).mean(), np.percentile(steps, 99) * 1.05 + 0.3))
    return max(r[0] for r in res), min(r[1] for r in res)


def tint(im, rgb):
    """what the shader shows: texture * color (rgb 0..255 or 0..1)"""
    c = np.array(rgb, float)
    if c.max() > 1.0:
        c = c / 255.0
    a = np.asarray(im.convert("RGB"), float) * c[None, None, :]
    return Image.fromarray(np.clip(np.round(a), 0, 255).astype(np.uint8), "RGB")


def parse_color(s):
    """'(126,104,94)' or '(0.369, 0.369, 0.369)' -> rgb 0..1"""
    v = [float(x) for x in s.strip().strip("()").split(",")[:3]]
    return [x / 255.0 for x in v] if max(v) > 1.0 else v
