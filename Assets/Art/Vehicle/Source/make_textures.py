"""Generates the vehicle's procedural textures (gauge faces, windshield dirt) with Pillow.
Run: python -I Assets/Art/Vehicle/Source/make_textures.py  (from the project root). Output -> Assets/Art/Vehicle/Tex/"""
import math, os, random, sys
from PIL import Image, ImageDraw, ImageFilter, ImageFont

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Tex")
os.makedirs(OUT, exist_ok=True)
FONT = "C:/Windows/Fonts/bahnschrift.ttf" if os.path.exists("C:/Windows/Fonts/bahnschrift.ttf") else "C:/Windows/Fonts/arial.ttf"


def font(sz):
    try:
        return ImageFont.truetype(FONT, sz)
    except Exception:
        return ImageFont.load_default()


def gauge(name, vmax, major, minor, label, unit, red_from=None, scale_div=1):
    """Dial: 0 at +120 deg (CCW from up), vmax at -120 deg. Matches CarController needle formula."""
    S = 512
    c = S / 2
    base = Image.new("RGB", (S, S), (6, 6, 7))
    emis = Image.new("RGB", (S, S), (0, 0, 0))
    db, de = ImageDraw.Draw(base), ImageDraw.Draw(emis)
    # face: subtle radial gradient + chrome ring
    for r in range(int(c), 0, -2):
        k = 10 + int(10 * (1 - r / c))
        db.ellipse([c - r, c - r, c + r, c + r], fill=(k, k, k + 1))
    db.ellipse([4, 4, S - 4, S - 4], outline=(70, 70, 72), width=8)

    def ang(v):  # degrees, measured CCW from up
        return 120.0 - v / vmax * 240.0

    def pt(a_deg, r):
        a = math.radians(a_deg)
        return (c - math.sin(a) * r, c - math.cos(a) * r)

    glow = (255, 236, 205)
    red = (255, 40, 25)
    v = 0.0
    while v <= vmax + 1e-6:
        is_major = abs((v / major) - round(v / major)) < 1e-6
        a = ang(v)
        col = red if (red_from is not None and v >= red_from) else glow
        r0 = 196 if is_major else 212
        w = 7 if is_major else 3
        for d in (db, de):
            d.line([pt(a, r0), pt(a, 232)], fill=col, width=w)
        if is_major:
            txt = str(int(round(v / scale_div)))
            f = font(44)
            tw = d.textlength(txt, font=f)
            x, y = pt(a, 158)
            for d in (db, de):
                d.text((x - tw / 2, y - 26), txt, font=f, fill=col)
        v += minor
    for d in (db, de):
        f = font(30)
        tw = d.textlength(unit, font=f)
        d.text((c - tw / 2, c + 70), unit, font=f, fill=(200, 190, 170))
        f2 = font(22)
        tw = d.textlength(label, font=f2)
        d.text((c - tw / 2, c - 110), label, font=f2, fill=(150, 145, 135))
    # alpha: round dial
    mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(mask).ellipse([0, 0, S - 1, S - 1], fill=255)
    base.putalpha(mask)
    base.save(os.path.join(OUT, name + "_base.png"))
    emis = emis.filter(ImageFilter.GaussianBlur(0.6))
    emis.save(os.path.join(OUT, name + "_emis.png"))


def glass_dirt():
    """RGBA: rgb = grime colour, a = grime amount (wiper arcs clean, edges/bottom dirtier, specks, smudges)."""
    S = 1024
    rnd = random.Random(7)
    a = Image.new("L", (S, S), 0)
    d = ImageDraw.Draw(a)
    # base grime gradient: dirtier near edges and bottom
    for y in range(S):
        for x in range(0, S, 4):
            ex = min(x, S - 1 - x) / (S / 2)
            ey = y / S  # 0 = top in image space -> uv v=1 top; bottom of glass dirtier
            k = (1 - ex) ** 3 * 60 + (ey ** 3) * 50
            d.line([(x, y), (x + 3, y)], fill=int(min(255, k)))
    # specks / bug splats / rain spots
    for _ in range(2600):
        x, y = rnd.randrange(S), rnd.randrange(S)
        r = rnd.choice([1, 1, 1, 2, 2, 3, 4])
        d.ellipse([x - r, y - r, x + r, y + r], fill=rnd.randrange(70, 200))
    # smeared streaks
    for _ in range(60):
        x, y = rnd.randrange(S), rnd.randrange(S)
        ln = rnd.randrange(30, 180)
        ang = rnd.uniform(-0.4, 0.4) + math.pi / 2
        d.line([(x, y), (x + math.cos(ang) * ln, y + math.sin(ang) * ln)], fill=rnd.randrange(30, 80), width=rnd.randrange(3, 12))
    a = a.filter(ImageFilter.GaussianBlur(1.4))
    # wiper arcs: two pivots at the bottom; clean the swept area (keeps a dirty arc edge)
    clean = Image.new("L", (S, S), 255)
    dc = ImageDraw.Draw(clean)
    for px in (int(S * 0.22), int(S * 0.62)):
        R = int(S * 0.52)
        dc.pieslice([px - R, S - R, px + R, S + R], 180, 360, fill=70)
        dc.pieslice([px - int(R * 0.18), S - int(R * 0.18), px + int(R * 0.18), S + int(R * 0.18)], 180, 360, fill=255)
    clean = clean.filter(ImageFilter.GaussianBlur(6))
    a = Image.composite(a, Image.new("L", (S, S), 0), clean.point(lambda v: v))
    a = Image.eval(a, lambda v: int(v * 0.85))
    rgb = Image.new("RGB", (S, S), (150, 140, 120))
    rgb.putalpha(a)
    rgb.save(os.path.join(OUT, "glass_dirt.png"))


def headlight_cookie():
    """Low-beam pattern (grayscale): sharp horizontal cut-off slightly above centre, 15 deg step-up on the right
    (kerb side), hot spot just below the cut-off, soft round falloff, faint lens streaks. Saved into Resources."""
    S = 256
    img = Image.new("L", (S, S), 0)
    px = img.load()
    for y in range(S):
        for x in range(S):
            u = (x + 0.5) / S * 2 - 1        # -1 left .. 1 right
            v = 1 - (y + 0.5) / S * 2        # -1 bottom .. 1 top
            r = math.sqrt(u * u + v * v)
            fall = max(0.0, 1 - r) ** 0.9
            cut = 0.06 + (max(0.0, u - 0.05) * 0.27 if u > 0.05 else 0)  # step-up on the right
            edge = 1 / (1 + math.exp((v - cut) * 60))                   # sharp cut-off
            spill = 0.10 * max(0.0, 1 - r) ** 2                          # a little light above the cut (fog)
            hot = math.exp(-((u * 1.6) ** 2 + ((v + 0.05) * 4.5) ** 2)) * 0.6
            streak = 1 + 0.06 * math.sin(u * 40) * math.exp(-(v * 3) ** 2)
            val = (fall * 0.75 + hot) * edge * streak + spill
            px[x, y] = int(max(0, min(1, val)) * 255)
    img = img.filter(ImageFilter.GaussianBlur(1.0))
    out = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "..", "Resources", "Vehicle")
    os.makedirs(out, exist_ok=True)
    img.convert("RGB").save(os.path.join(out, "HeadlightCookie.png"))


if __name__ == "__main__":
    headlight_cookie()
    gauge("gauge_speed", 160, 20, 10, "km/h", "SPEED", None, 1)
    gauge("gauge_tach", 8000, 1000, 500, "x1000 r/min", "RPM", 6500, 1000)
    glass_dirt()
    print("ok", os.listdir(OUT))
