# Builds the 2x2 fir branch-card atlas (albedo+alpha, tangent normal) from render_cards.py output.
# usage: python -I build_atlas.py <render_dir> <out_dir>
import sys, os, numpy as np
from PIL import Image, ImageFilter
rd, out = sys.argv[1], sys.argv[2]
os.makedirs(out, exist_ok=True)
tiles = [("fir_fir_sapling_a_top", 0, 0), ("fir_fir_sapling_b_top", 1, 0), ("fir_fir_sapling_a_side", 0, 1), ("fir_fir_sapling_b_side", 1, 1)]
T = 1024; N = 2 * T
alb = np.zeros((N, N, 4), np.float32); nrm = np.zeros((N, N, 3), np.float32); nrm[..., 2] = 1
def s2l(c): return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
for name, tx, ty in tiles:
    a = np.asarray(Image.open(os.path.join(rd, name + "_alb.png")).convert("RGBA").resize((T, T), Image.LANCZOS), np.float32) / 255
    n = np.asarray(Image.open(os.path.join(rd, name + "_nrm.png")).convert("RGBA").resize((T, T), Image.LANCZOS), np.float32) / 255
    v = s2l(n[..., :3]) * 2 - 1
    v[..., 2] = -v[..., 2]                       # cycles camera space: +z forward -> flip
    back = v[..., 2] < 0
    v[back] = -v[back]                           # needles face either way on a double-sided card
    v = v * 0.75 + np.array([0, 0, 1], np.float32) * 0.45  # soften
    v /= np.linalg.norm(v, axis=-1, keepdims=True) + 1e-6
    m = (n[..., 3] > 0.5)[..., None]
    v = np.where(m, v, np.array([0, 0, 1], np.float32))
    y0, x0 = ty * T, tx * T
    alb[y0:y0 + T, x0:x0 + T] = a; nrm[y0:y0 + T, x0:x0 + T] = v
# dilate colour into transparent texels (premultiplied blur pyramid) so mips don't bleed black
rgb = alb[..., :3]; al = (alb[..., 3] > 0.5).astype(np.float32)
fill = rgb.copy(); have = al.copy()
for r in (2, 4, 8, 16, 32, 64):
    pm = Image.fromarray(np.uint8(np.clip(np.concatenate([rgb * al[..., None], al[..., None]], -1) * 255, 0, 255)))
    b = np.asarray(pm.filter(ImageFilter.GaussianBlur(r)), np.float32) / 255
    w = b[..., 3:4]; c = b[..., :3] / np.maximum(w, 1e-4)
    take = (have < 0.5) & (w[..., 0] > 0.002)
    fill[take] = c[take]; have[take] = 1
fill[have < 0.5] = rgb[al > 0.5].mean(0)
outa = np.concatenate([fill, alb[..., 3:4]], -1)
Image.fromarray(np.uint8(np.clip(outa * 255 + 0.5, 0, 255)), "RGBA").save(os.path.join(out, "fir_cards_albedo.png"))
Image.fromarray(np.uint8(np.clip((nrm * 0.5 + 0.5) * 255 + 0.5, 0, 255)), "RGB").save(os.path.join(out, "fir_cards_normal.png"))
print("coverage per tile:", [float(alb[ty*T:(ty+1)*T, tx*T:(tx+1)*T, 3].mean()) for _, tx, ty in tiles])
