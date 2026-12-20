"""Draws the app icon (timer ring + 'time left' arc + cross) and writes app.ico and a PNG preview.

Each icon size is drawn on its own (not just shrunk), so the 16 and 24 pixel versions use
thicker lines and drop the small details that would turn to mush.
Run:  python tools/make_icon.py
"""
from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
OUT_ICO = ROOT / "ChurchCountdownTimer" / "app.ico"
OUT_PNG = ROOT / "ChurchCountdownTimer" / "app-icon.png"

NAVY_TOP = (22, 44, 96)
NAVY_BOTTOM = (10, 20, 48)
WHITE = (255, 255, 255)
RING_TRACK = (62, 82, 132)   # solid, so nothing behind the icon shows through
GOLD = (255, 193, 7)


def render(size: int) -> Image.Image:
    ss = 8 if size <= 64 else 4           # draw big, then shrink: smooth edges
    S = size * ss
    small = size <= 24
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))

    # Rounded tile with a vertical gradient
    grad = Image.new("RGBA", (S, S))
    gd = ImageDraw.Draw(grad)
    for y in range(S):
        t = y / (S - 1)
        c = tuple(int(NAVY_TOP[i] + (NAVY_BOTTOM[i] - NAVY_TOP[i]) * t) for i in range(3))
        gd.line([(0, y), (S, y)], fill=c + (255,))
    mask = Image.new("L", (S, S), 0)
    pad = 0 if small else S * 0.03
    ImageDraw.Draw(mask).rounded_rectangle([pad, pad, S - 1 - pad, S - 1 - pad], radius=S * 0.22, fill=255)
    img.paste(grad, (0, 0), mask)
    d = ImageDraw.Draw(img)

    # Timer ring: faint full track + gold arc for the time left (from 12 o'clock, clockwise, 3/4 of the way)
    cx = cy = S / 2 + (0 if small else S * 0.03)
    r = S * (0.36 if small else 0.33)
    w = S * (0.13 if small else 0.085)
    box = [cx - r, cy - r, cx + r, cy + r]
    d.ellipse(box, outline=RING_TRACK, width=int(w))
    d.arc(box, start=-90, end=180, fill=GOLD, width=int(w))
    # round caps on the arc ends
    import math
    for ang in (-90, 180):
        a = math.radians(ang)
        ex, ey = cx + (r - w / 2) * math.cos(a), cy + (r - w / 2) * math.sin(a)
        d.ellipse([ex - w / 2, ey - w / 2, ex + w / 2, ey + w / 2], fill=GOLD)

    # Stopwatch crown on top (skipped at tiny sizes)
    if not small:
        bw, bh = S * 0.12, S * 0.06
        top = cy - r - w / 2 - bh * 1.15
        d.rounded_rectangle([cx - bw / 2, top, cx + bw / 2, top + bh], radius=bh * 0.35, fill=WHITE)

    # Cross in the middle
    arm = S * (0.20 if small else 0.17)
    t = S * (0.085 if small else 0.06)
    vy0, vy1 = cy - arm, cy + arm * 1.05
    d.rounded_rectangle([cx - t / 2, vy0, cx + t / 2, vy1], radius=t * 0.3, fill=WHITE)
    hy = cy - arm * 0.35
    d.rounded_rectangle([cx - arm * 0.62, hy - t / 2, cx + arm * 0.62, hy + t / 2], radius=t * 0.3, fill=WHITE)

    return img.resize((size, size), Image.LANCZOS)


def main() -> None:
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    frames = [render(s) for s in sizes]
    frames[-1].save(OUT_ICO, format="ICO", sizes=[(s, s) for s in sizes], append_images=frames[:-1])
    render(512).save(OUT_PNG)

    # Contact sheet for checking how it looks at every size
    sheet = Image.new("RGBA", (sum(sizes) + 20 * len(sizes) + 20, 300), (40, 40, 40, 255))
    x = 20
    for f in frames:
        sheet.paste(f, (x, 280 - f.height), f)
        x += f.width + 20
    sheet.save(ROOT / "tools" / "icon-sizes-preview.png")
    print("wrote", OUT_ICO, OUT_PNG)


if __name__ == "__main__":
    main()
