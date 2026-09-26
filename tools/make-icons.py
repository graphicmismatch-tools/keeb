#!/usr/bin/env python3
"""Builds the app icons by photobashing two CC0 photos (see THIRD_PARTY_NOTICES.md):
an IBM Model M cutout from Wikimedia Commons and a red pencil from StockSnap.

    python3 tools/make-icons.py

Downloads are cached in data/raw/icon/ (gitignored). Needs Pillow. Writes every Android mipmap and store/."""
import math, os, urllib.request
from PIL import Image, ImageChops, ImageDraw, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
RAW = os.path.join(ROOT, "data", "raw", "icon")
RES = os.path.join(ROOT, "src", "Keeb.App", "Platforms", "Android", "Resources")
STORE = os.path.join(ROOT, "store")
SOURCES = {
    "keyboard.png": "https://upload.wikimedia.org/wikipedia/commons/4/48/IBM_Model_M.png",
    "pencil.jpg": "https://cdn.stocksnap.io/img-thumbs/960w/8JXSGMMM5U.jpg",
}
BLUE_TOP, BLUE_BOTTOM = (58, 118, 240), (16, 60, 170)


def fetch(name):
    path = os.path.join(RAW, name)
    if not os.path.exists(path):
        os.makedirs(RAW, exist_ok=True)
        req = urllib.request.Request(SOURCES[name], headers={"User-Agent": "keeb-make-icons/1.0"})
        with urllib.request.urlopen(req, timeout=120) as r, open(path, "wb") as f:
            f.write(r.read())
    return Image.open(path)


def keyboard():
    kb = fetch("keyboard.png").convert("RGBA")
    # Paint out the maker's badge (a trademark) with the plain case just left of it.
    x0, y0, x1, y1 = 1125, 22, 1195, 76
    patch = kb.crop((x0 - (x1 - x0) - 10, y0, x0 - 10, y1))
    kb.paste(patch, (x0, y0))
    return kb


def pencil():
    """The upper of the two pencils, cut from its black background."""
    src = fetch("pencil.jpg").convert("RGB")
    up = ((235, 177), (730, 407))    # eraser end → tip, along the upper pencil
    low = ((220, 200), (690, 482))   # the lower one, so pixels between them go to the nearer
    def dist(p, seg):
        (ax, ay), (bx, by) = seg
        t = max(0, min(1, ((p[0] - ax) * (bx - ax) + (p[1] - ay) * (by - ay)) / ((bx - ax) ** 2 + (by - ay) ** 2)))
        return math.hypot(p[0] - ax - t * (bx - ax), p[1] - ay - t * (by - ay))
    w, h = src.size
    alpha = Image.new("L", (w, h))
    px, a = src.load(), alpha.load()
    for y in range(150, 440):
        for x in range(200, 760):
            d = dist((x, y), up)
            if d > 18 or d > dist((x, y), low): continue
            v = max(px[x, y])
            a[x, y] = max(0, min(255, int((v - 48) * 255 / 40)))  # background is ~35
    alpha = alpha.filter(ImageFilter.MedianFilter(3))
    out = src.convert("RGBA")
    out.putalpha(alpha)
    return out.crop(alpha.getbbox())


def outlined(img, width, color=(40, 30, 20, 150)):
    """A thin dark rim around the shape, the way GIMP-era icons were drawn."""
    rim = img.getchannel("A").filter(ImageFilter.MaxFilter(width * 2 + 1))
    out = Image.new("RGBA", img.size, color)
    out.putalpha(ImageChops.multiply(rim, Image.new("L", img.size, color[3])))
    out.alpha_composite(img)
    return out


def shadow(img, blur, opacity):
    s = Image.new("RGBA", img.size, (0, 0, 0, 0))
    s.putalpha(img.getchannel("A").point(lambda v: v * opacity // 255).filter(ImageFilter.GaussianBlur(blur)))
    return s


def logo(size=1024):
    """The keyboard with the pencil lying across it, on a transparent square."""
    canvas = Image.new("RGBA", (size, size))
    pad = size // 16
    kb = keyboard()
    kb = kb.resize((size - 2 * pad, int(kb.height * (size - 2 * pad) / kb.width)), Image.LANCZOS)
    # Tilt it back a little, as if on a desk: the far edge a bit narrower.
    inset = kb.width * 0.05
    kb = kb.transform(kb.size, Image.PERSPECTIVE, perspective(
        [(inset, 0), (kb.width - inset, 0), (kb.width, kb.height), (0, kb.height)], kb.size), Image.BICUBIC)
    kb = outlined(kb, max(1, size // 400))
    top = (size - kb.height) // 2 + size // 20
    canvas.alpha_composite(shadow(kb, size // 60, 140), (pad, top + size // 40))
    canvas.alpha_composite(kb, (pad, top))

    pen = pencil().rotate(-8, Image.BICUBIC, expand=True)  # a touch steeper than in the photo
    scale = size * 0.95 / pen.width
    pen = outlined(pen.resize((int(pen.width * scale), int(pen.height * scale)), Image.LANCZOS), max(1, size // 300))
    px, py = (size - pen.width) // 2, top - pen.height // 2 + kb.height // 3
    canvas.alpha_composite(shadow(pen, size // 90, 170), (px + size // 70, py + size // 30))
    canvas.alpha_composite(pen, (px, py))
    return canvas.crop(canvas.getbbox())


def perspective(dst, size):
    """Coefficients for Image.transform mapping the output rectangle onto the quad dst."""
    import numpy as np
    src = [(0, 0), (size[0], 0), (size[0], size[1]), (0, size[1])]
    m = []
    for (x, y), (u, v) in zip(src, dst):
        m.append([x, y, 1, 0, 0, 0, -u * x, -u * y]); m.append([0, 0, 0, x, y, 1, -v * x, -v * y])
    return np.linalg.solve(np.array(m, float), np.array([c for p in dst for c in p], float)).tolist()


def gradient(w, h):
    g = Image.new("RGBA", (w, h))
    d = ImageDraw.Draw(g)
    for y in range(h):
        t = y / max(1, h - 1)
        d.line([(0, y), (w, y)], fill=tuple(int(a + (b - a) * t) for a, b in zip(BLUE_TOP, BLUE_BOTTOM)) + (255,))
    return g


def place(art, w, h, share):
    """art scaled to share of the canvas width (or height, if that binds), centered, on transparent."""
    s = min(w * share / art.width, h * share / art.height)
    a = art.resize((max(1, int(art.width * s)), max(1, int(art.height * s))), Image.LANCZOS)
    out = Image.new("RGBA", (w, h))
    out.alpha_composite(a, ((w - a.width) // 2, (h - a.height) // 2))
    return out


def masked(img, mask):
    out = img.copy()
    out.putalpha(ImageChops.multiply(img.getchannel("A"), mask))
    return out


def rounded(n, r):
    m = Image.new("L", (n * 4, n * 4))
    ImageDraw.Draw(m).rounded_rectangle([0, 0, n * 4 - 1, n * 4 - 1], r * 4, fill=255)
    return m.resize((n, n), Image.LANCZOS)


def circle(n):
    m = Image.new("L", (n * 4, n * 4))
    ImageDraw.Draw(m).ellipse([0, 0, n * 4 - 1, n * 4 - 1], fill=255)
    return m.resize((n, n), Image.LANCZOS)


def main():
    art = logo()
    for density, k in {"mdpi": 1, "hdpi": 1.5, "xhdpi": 2, "xxhdpi": 3, "xxxhdpi": 4}.items():
        d = os.path.join(RES, "mipmap-" + density)
        os.makedirs(d, exist_ok=True)
        a, l = int(108 * k), int(48 * k)
        fg = place(art, a, a, 0.56)  # pencil ends inside the 66dp safe zone
        fg.save(os.path.join(d, "appicon_foreground.png"))
        gradient(a, a).save(os.path.join(d, "appicon_background.png"))
        mono = Image.new("RGBA", (a, a), (255, 255, 255, 0))
        mono.putalpha(fg.getchannel("A"))
        mono.save(os.path.join(d, "appicon_monochrome.png"))
        legacy = gradient(l, l)
        legacy.alpha_composite(place(art, l, l, 0.9))
        masked(legacy, rounded(l, l // 6)).save(os.path.join(d, "appicon.png"))
        round_ = gradient(l, l)
        round_.alpha_composite(place(art, l, l, 0.8))
        masked(round_, circle(l)).save(os.path.join(d, "appicon_round.png"))
    os.makedirs(STORE, exist_ok=True)
    icon = gradient(512, 512)
    icon.alpha_composite(place(art, 512, 512, 0.84))
    icon.convert("RGB").convert("RGBA").save(os.path.join(STORE, "icon-512.png"))
    feature = gradient(1024, 500)
    feature.alpha_composite(place(art, 1024, 500, 0.8))
    feature.convert("RGB").save(os.path.join(STORE, "feature-graphic-1024x500.png"))


if __name__ == "__main__":
    main()
