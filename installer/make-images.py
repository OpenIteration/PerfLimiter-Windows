#!/usr/bin/env python3
"""Draws the pictures of the installer: the gauge of PerfLimiter's icon (site/assets/icon.svg) in its colors.
Needs nothing but Python. The sizes are the ones Inno Setup 6.6 and later shows at 100, 125, 150, 175 and 200 % scaling.

Usage: python3 installer/make-images.py"""
import math, os, struct, zlib

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "images")
SIDE = [(202, 386), (269, 515), (336, 643), (403, 772), (430, 824)]
SMALL = [58, 77, 97, 116, 124]
BLUE, VIOLET, AMBER, WHITE = (0x29, 0x6B, 0xFA), (0x9E, 0x47, 0xF2), (0xFF, 0xB3, 0x33), (255, 255, 255)
# The gauge as the icon has it, on its 1024 grid: the needle's axis, and around it the arc, which begins at START and is lit to TOP.
AXIS, RADIUS, START, TOP, END = (512.0, 554.0), 270.0, 160.0, 265.0, 380.0

def mix(a, b, t): return tuple(x + (y - x) * t for x, y in zip(a, b))
def cover(distance): return min(1.0, max(0.0, 0.5 - distance))      # how much of a pixel lies inside an edge
def line(x, y, ax, ay, bx, by, width):
    dx, dy = bx - ax, by - ay
    t = min(1.0, max(0.0, ((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy)))
    return math.hypot(x - ax - t * dx, y - ay - t * dy) - width / 2
def arc(x, y, start, end, width):
    """Distance to an arc around 0,0 with round ends. Degrees, clockwise from the right, as on a screen."""
    turn = (math.degrees(math.atan2(y, x)) - start) % 360
    if turn <= end - start: return abs(math.hypot(x, y) - RADIUS) - width / 2
    ends = (math.radians(a) for a in (start, end))
    return min(math.hypot(x - RADIUS * math.cos(a), y - RADIUS * math.sin(a)) for a in ends) - width / 2

def gauge(x, y, pixel, color):
    """The gauge over a color. x and y count from the needle's axis on the icon's grid; pixel is the size of one pixel there."""
    color = mix(color, WHITE, 0.25 * cover(arc(x, y, START, END, 64) / pixel))
    color = mix(color, AMBER, cover(arc(x, y, START, TOP, 64) / pixel))
    color = mix(color, WHITE, cover(line(x, y, 0, 0, 385.8 - AXIS[0], 373.8 - AXIS[1], 34) / pixel))
    return mix(color, WHITE, cover((math.hypot(x, y) - 48) / pixel))

def side(w, h, dark):
    top, bottom = ((0x10, 0x1E, 0x4A), (0x2C, 0x14, 0x4A)) if dark else (BLUE, VIOLET)
    scale = w / 900.0; cx, cy = w * 0.5, h * 0.40
    for py in range(h):
        row = []
        for px in range(w):
            x, y = (px + 0.5 - cx) / scale, (py + 0.5 - cy) / scale; r = math.hypot(x, y)
            color = mix(top, bottom, (px / w * 0.35 + py / h * 0.65))
            # A soft light behind the gauge, and the marks of a dial around it.
            color = mix(color, WHITE, 0.10 * max(0.0, 1 - r / 620) ** 2)
            turn = (math.degrees(math.atan2(y, x)) - START + 6) % 360 - 6; mark = round(turn / 11.0)
            if 0 <= mark <= 20 and 340 < r < 420:
                off = math.radians(turn - mark * 11.0) * r; long = mark % 5 == 0
                d = max(abs(off) - (5 if long else 3), 352 - r, r - (396 if long else 378))
                color = mix(color, AMBER if mark * 11 <= TOP - START else WHITE, (0.9 if long else 0.5) * cover(d * scale))
            # The dial repeats below, fainter each time, like a level that has been turned down.
            for n, y0 in enumerate((560, 650, 740, 830)):
                half = 210 - n * 45; d = line(x, y, -half, y0, half, y0, 12)
                color = mix(color, AMBER if n == 3 else WHITE, (0.85 if n == 3 else 0.42 - n * 0.09) * cover(d * scale))
            row.append(gauge(x, y, 1 / scale, color) + (255,))
        yield row

def small(n):
    scale = n / 824.0
    for py in range(n):
        row = []
        for px in range(n):
            x, y = (px + 0.5) / scale + 100, (py + 0.5) / scale + 100
            qx, qy = abs(x - 512) - (412 - 185), abs(y - 512) - (412 - 185)
            edge = math.hypot(max(qx, 0), max(qy, 0)) + min(max(qx, qy), 0) - 185
            tile = mix(BLUE, VIOLET, ((x - 100) + (y - 100)) / 1648)
            row.append(gauge(x - AXIS[0], y - AXIS[1], 1 / scale, tile) + (255 * cover(edge * scale),))
        yield row

def save(name, w, h, rows):
    raw = b"".join(b"\0" + bytes(min(255, max(0, round(v))) for p in row for v in p) for row in rows)
    def part(kind, data): return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))
    data = b"\x89PNG\r\n\x1a\n" + part(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)) + part(b"IDAT", zlib.compress(raw, 9)) + part(b"IEND", b"")
    with open(os.path.join(OUT, name), "wb") as f: f.write(data)
    print(f"{name}  {w} x {h}  {len(data)} bytes")

if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    for w, h in SIDE:
        save(f"side-{w}.png", w, h, side(w, h, False)); save(f"side-dark-{w}.png", w, h, side(w, h, True))
    for n in SMALL: save(f"small-{n}.png", n, n, small(n))
