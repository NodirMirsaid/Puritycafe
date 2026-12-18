"""Набор мотивов ксилографа: небо, земля, вода, деревья, дым и огонь,
фигуры, корабли, постройки.  Всё рисуется на Cut из woodcut.py.

Свет по умолчанию — слева сверху (LIGHT указывает на источник).
"""
import math, random
from woodcut import (Cut, lerp, clamp, sstep, dist, rot, tf, smooth, ell, rect, ribbon, bbox,
                     area, densify, wobble, rough, Region)

LIGHT = (-0.62, -0.78)

def _shadow_dir(light):
    d = math.hypot(*light) or 1
    return (-light[0] / d, -light[1] / d)

# ───────────────────────── небо ─────────────────────────

def sky(C, y0, y1, top=0.75, bot=0.08, sp=11, extra=None, x0=0, x1=None, wob=0.8):
    """Небо горизонтальными линиями: толстые наверху, истончаются к горизонту."""
    x1 = C.w if x1 is None else x1
    def tone(x, y):
        t = lerp(top, bot, sstep(y0, y1, y) ** 0.8)
        if extra:
            t += extra(x, y)
        return t
    C.screen([rect(x0, y0, x1 - x0, y1 - y0)], tone, ('ang', 0), sp, wob=wob, jit=0.06)

def sun(C, cx, cy, r, rays=24, ray_len=2.6, wedge=0.55, ink_rays=True):
    """Солнце: белые клинья-лучи режут штрих неба, диск с ободом."""
    for i in range(rays):
        a = 360 * i / rays + 7
        a0, a1 = math.radians(a - 360 / rays * wedge / 2), math.radians(a + 360 / rays * wedge / 2)
        R = r * ray_len * (1.0 if i % 2 == 0 else 0.62)
        C.paper([[(cx + math.cos(a0) * r * 0.9, cy + math.sin(a0) * r * 0.9), (cx + math.cos((a0 + a1) / 2) * R, cy + math.sin((a0 + a1) / 2) * R),
                  (cx + math.cos(a1) * r * 0.9, cy + math.sin(a1) * r * 0.9)]])
    C.paper([ell(cx, cy, r * 1.25)])
    if ink_rays:
        for i in range(rays * 2):
            a = math.radians(360 * i / (rays * 2))
            C.line([(cx + math.cos(a) * r * 1.08, cy + math.sin(a) * r * 1.08), (cx + math.cos(a) * r * (1.22 if i % 2 else 1.32), cy + math.sin(a) * r * (1.22 if i % 2 else 1.32))], r * 0.05, 0.3)
    C.contour(ell(cx, cy, r), r * 0.04, r * 0.08)

def glory(C, cx, cy, r0, r1, n=40, a0=0, a1=360, w=0.5):
    """Сияние: белые лучи, вырезанные в чёрном/штрихованном фоне."""
    for i in range(n):
        a = a0 + (a1 - a0) * (i + 0.5) / n
        da = (a1 - a0) / n * w / 2
        R = r1 * (1.0 if i % 2 == 0 else 0.7)
        p = lambda ang, rr: (cx + math.cos(math.radians(ang)) * rr, cy + math.sin(math.radians(ang)) * rr)
        C.paper([[p(a, r0), p(a - da, R), p(a + da, R)]])

def cloud_ring(x, y, w, h, seed=0, lumps=7, flat=0.25):
    r = random.Random(seed)
    top = []
    for i in range(lumps + 1):
        t = i / lumps
        px = x - w / 2 + w * t
        hh = h * (0.45 + 0.55 * math.sin(math.pi * t) ** 0.7) * r.uniform(0.75, 1.1)
        top.append((px, y - hh))
    pts = []
    for i in range(len(top) - 1):
        a, b = top[i], top[i + 1]
        mx, my = (a[0] + b[0]) / 2, min(a[1], b[1]) - abs(b[0] - a[0]) * r.uniform(0.25, 0.45)
        for k in range(7):
            t = k / 7
            # дуга-«клуб»
            q = ((1 - t) ** 2 * a[0] + 2 * (1 - t) * t * mx + t * t * b[0], (1 - t) ** 2 * a[1] + 2 * (1 - t) * t * my + t * t * b[1])
            pts.append(q)
    pts.append(top[-1])
    base = [(x + w / 2, y), (x + w * 0.2, y + h * flat * 0.4), (x - w * 0.25, y + h * flat * 0.3), (x - w / 2, y)]
    return pts + base

def cloud(C, x, y, w, h, seed=0, lumps=7, shade=0.85, sp=9, light=LIGHT, line=(1.4, 3.4)):
    """Кучевое облако из клубов: контур каждого клуба, бумага, тень снизу штрихом."""
    r = random.Random(seed)
    blobs = []
    for i in range(lumps):
        t = (i + 0.5) / lumps
        rr = h * (0.32 + 0.5 * math.sin(math.pi * t) ** 0.8) * r.uniform(0.8, 1.1)
        bx = x - w / 2 + w * t + r.uniform(-w / lumps * 0.2, w / lumps * 0.2)
        by = y - rr * 0.55 + r.uniform(-h * 0.05, h * 0.05)
        blobs.append(ell(bx, by, rr * 1.1, rr * 0.85, n=26))
    for i in range(max(2, lumps // 2)):
        t = (i + 0.5) / max(2, lumps // 2)
        rr = h * 0.22 * r.uniform(0.8, 1.2)
        blobs.append(ell(x - w * 0.42 + w * 0.84 * t, y + rr * 0.1, rr * 1.4, rr * 0.6, n=20))
    for b in blobs:
        C.contour(b, line[0], line[1], light)
    C.paper(blobs)
    sd = _shadow_dir(light)
    def tone(px, py):
        v = (py - (y - h * 0.8)) / (h * 1.0)
        return shade * sstep(0.3, 1.0, v) ** 1.2 + 0.3 * sstep(0.3, 1.0, (px - x) / (w / 2) * (1 if sd[0] > 0 else -1)) * sstep(0.0, 0.8, v)
    C.screen(blobs, tone, ('ang', 0), sp, wob=0.5)

def storm(C, x0, x1, y0, y1, seed=3, sp=10):
    """Грозовая туча: густой штрих с прорезанными белыми гребнями."""
    r = random.Random(seed)
    C.screen([rect(x0, y0, x1 - x0, y1 - y0)], lambda x, y: 0.92 - 0.25 * sstep(y0, y1, y), ('ang', 0), sp, wob=1.0)
    for i in range(int((x1 - x0) / 140)):
        cx = r.uniform(x0, x1); cy = r.uniform(y0 + 20, y1 - 10)
        ww = r.uniform(120, 260)
        pts = [(cx - ww / 2 + ww * t, cy - math.sin(math.pi * t) * r.uniform(14, 30)) for t in [k / 10 for k in range(11)]]
        C.line(pts, 0.5, 0.5, 'p', wf=lambda t: 5 * math.sin(math.pi * t) ** 0.6 + 0.3)

def birds(C, pts, s, w=2.4):
    for x, y in pts:
        C.line([(x - s, y - s * 0.25), (x - s * 0.45, y - s * 0.4), (x, y)], w * 0.4, w * 1.2)
        C.line([(x, y), (x + s * 0.45, y - s * 0.45), (x + s, y - s * 0.3)], w * 1.2, w * 0.4)

def raven(C, x, y, s, f=1):
    """Ворон в полёте — чёрный силуэт."""
    body = [(0, 0), (0.25, -0.08), (0.5, -0.05), (0.6, 0.0), (0.5, 0.06), (0.2, 0.07), (-0.2, 0.08), (-0.38, 0.16), (-0.32, 0.04)]
    wing = [(0.05, -0.02), (-0.15, -0.35), (-0.05, -0.62), (0.12, -0.42), (0.3, -0.08)]
    wing2 = [(0.1, 0.03), (0.0, 0.36), (0.2, 0.55), (0.3, 0.3), (0.35, 0.04)]
    for part in (wing2, body, wing):
        C.ink([[(x + f * px * s, y + py * s) for px, py in smooth(part, True, 4)]])
    C.ink([[(x + f * (0.6 + 0.12) * s, y + 0.0 * s), (x + f * 0.58 * s, y - 0.03 * s), (x + f * 0.58 * s, y + 0.03 * s)]])

# ───────────────────────── земля ─────────────────────────

def hill(C, top, bottom, base=0.15, dark=0.55, sp=9, light=LIGHT, angle=None, outline=(1.5, 4.0), rough_amp=1.2,
         edge=0.0, fade=None):
    """Холм/берег: бумага ниже кривой top, штрих по направляющей (копии кривой)."""
    top = densify(top, 10)
    if rough_amp:
        top = wobble(top, rough_amp, 90, C.rnd.randint(0, 999))
    ring = top + [(top[-1][0], bottom), (top[0][0], bottom)]
    C.paper([ring])
    xs = [p[0] for p in top]
    x0, x1 = min(xs), max(xs)
    sd = _shadow_dir(light)
    def ytop(x):
        for a, b in zip(top, top[1:]):
            if (a[0] - x) * (b[0] - x) <= 0 and a[0] != b[0]:
                return lerp(a[1], b[1], (x - a[0]) / (b[0] - a[0]))
        return top[0][1]
    def slope(x):
        return (ytop(x + 8) - ytop(x - 8)) / 16
    def tone(x, y):
        s = slope(x)  # >0 — склон опускается вправо
        face = clamp(0.5 + 0.9 * (s * sd[0] * -1 if False else (-s * -sd[0]) - s * 0) )
        lit = clamp(0.5 + 1.6 * s * (1 if sd[0] > 0 else -1))
        depth = sstep(0, 160, y - ytop(x))
        t = base + (dark - base) * (0.55 * lit + 0.45 * depth)
        if edge:
            t += edge * (1 - sstep(0, 30, y - ytop(x)))
        if fade:
            t *= fade(x, y)
        return t
    fam = ('guide', top, (0, 1), 0, int((bottom - min(p[1] for p in top)) / sp) + 2) if angle is None else ('ang', angle)
    C.screen([ring], tone, fam, sp, wob=0.3)
    if outline:
        C.contour(top, outline[0], outline[1], light, closed=False)
    return ring

def ground_band(C, y0, y1, x0=0, x1=None, t0=0.2, t1=0.75, sp=8, angle=0):
    x1 = C.w if x1 is None else x1
    C.paper([rect(x0, y0, x1 - x0, y1 - y0)])
    C.screen([rect(x0, y0, x1 - x0, y1 - y0)], lambda x, y: lerp(t0, t1, sstep(y0, y1, y)), ('ang', angle), sp, wob=1.0)

def grass(C, x0, x1, y, n, h, seed=0, w=2.2, col='k', yf=None):
    r = random.Random(seed)
    for i in range(n):
        x = r.uniform(x0, x1)
        yy = yf(x) if yf else y
        hh = h * r.uniform(0.5, 1.1)
        for k in range(r.randint(3, 5)):
            a = r.uniform(-28, 28)
            tip = (x + math.sin(math.radians(a)) * hh + r.uniform(-4, 4), yy - math.cos(math.radians(a)) * hh)
            mid = ((x + tip[0]) / 2 + a * 0.08, (yy + tip[1]) / 2)
            C.line([(x + k * 1.5, yy), mid, tip], w, 0.2, col)

def reeds(C, x0, x1, y, n, h, seed=0, w=2.4):
    r = random.Random(seed)
    for i in range(n):
        x = r.uniform(x0, x1)
        hh = h * r.uniform(0.6, 1.1)
        a = r.uniform(-8, 12)
        tip = (x + math.sin(math.radians(a)) * hh, y - hh)
        C.line([(x, y), ((x + tip[0]) / 2, (y + tip[1]) / 2), tip], w, 0.3)
        if r.random() < 0.4:
            m = ((x * 0.3 + tip[0] * 0.7), (y * 0.3 + tip[1] * 0.7))
            C.ink([ell(m[0], m[1], w * 1.4, h * 0.07, r=a)])

def stones(C, x0, x1, y, n, s, seed=0, light=LIGHT):
    r = random.Random(seed)
    for i in range(n):
        x = r.uniform(x0, x1); ss = s * r.uniform(0.5, 1.2)
        ring = rough(ell(x, y - ss * 0.3, ss, ss * 0.55), ss * 0.08, 6, r.randint(0, 99))
        C.paper([ring])
        C.screen([ring], lambda px, py, x=x, ss=ss: clamp((px - x) / ss * 0.5 + 0.5) * 0.9, ('ang', 70), max(4, ss / 4))
        C.contour(ring, 1.0, 3.0, light)

# ───────────────────────── вода ─────────────────────────

def water(C, y0, y1, x0=0, x1=None, t0=0.25, t1=0.7, sp=9, refl=(), glint=None, seed=0):
    """Вода: горизонтальные ломаные штрихи, толще к ближнему краю.
    refl — [(x0, x1, y_top, strength)] тёмные отражения; glint(x, y) — светлая дорожка."""
    x1 = C.w if x1 is None else x1
    C.paper([rect(x0, y0, x1 - x0, y1 - y0)])
    r = random.Random(seed)
    y = y0 + sp * 0.6
    lines = []
    while y < y1:
        # штрих рвётся на отрезки разной длины
        x = x0 - r.uniform(0, 60)
        while x < x1:
            L = r.uniform(30, 150) * (0.6 + 0.8 * (y - y0) / (y1 - y0 + 1))
            seg = [(x + k * L / 6, y + math.sin((x + k * L / 6) / 37.0 + y) * 1.2) for k in range(7)]
            lines.append(seg)
            x += L + r.uniform(4, 16)
        y += sp * r.uniform(0.85, 1.15)
    def tone(px, py):
        t = lerp(t0, t1, sstep(y0, y1, py))
        for (a, b, yt, st) in refl:
            if a <= px <= b and py >= yt:
                edge = min(px - a, b - px)
                t += st * sstep(0, 40, edge) * (1 - sstep(yt, yt + (b - a) * 0.35, py)) * (0.65 + 0.35 * math.sin(py * 0.9))
        if glint:
            t -= glint(px, py)
        return clamp(t)
    C.screen([rect(x0, y0, x1 - x0, y1 - y0)], tone, ('list', lines), sp, wob=0, step=6)

# ───────────────────────── деревья ─────────────────────────

def bare_tree(C, x, y, h, seed=0, w=None, lean=0, depth=6, spread=34, col='k'):
    """Голое дерево ветвлением: зимний и тревожный мотив, терновник Эшдауна."""
    r = random.Random(seed)
    w = w or h * 0.07
    def br(p, ang, L, wd, d):
        if d == 0 or L < 6:
            return
        pts = [p]
        a = ang
        q = p
        for k in range(4):
            a += r.uniform(-14, 14)
            q = (q[0] + math.sin(math.radians(a)) * L / 4, q[1] - math.cos(math.radians(a)) * L / 4)
            pts.append(q)
        C.line(smooth(pts, False, 3), wd, wd * 0.62, col)
        n = 2 if r.random() < 0.75 else 3
        for i in range(n):
            na = a + r.uniform(-spread, spread) + (i - (n - 1) / 2) * spread * 0.9
            br(q, na, L * r.uniform(0.62, 0.8), wd * 0.62, d - 1)
    br((x, y), lean, h * 0.36, w, depth)
    # корни
    for s in (-1, 1):
        C.line([(x, y - h * 0.03), (x + s * w * 1.2, y), (x + s * w * 2.2, y + w * 0.3)], w * 0.6, 0.5, col)

def oak(C, x, y, h, seed=0, light=LIGHT, mode='paper', sp=7):
    """Лиственное дерево: ствол и крона «клубами»; mode='ink' — чёрный силуэт с белыми бликами."""
    r = random.Random(seed)
    cw = h * 0.62
    cy = y - h * 0.62
    blobs = []
    for i in range(9):
        a = r.uniform(0, 6.28)
        rr = r.uniform(0.15, 0.32) * cw
        bx = x + math.cos(a) * cw * r.uniform(0.0, 0.45)
        by = cy + math.sin(a) * cw * r.uniform(0.0, 0.32)
        blobs.append(rough(ell(bx, by, rr * 1.1, rr * 0.9), rr * 0.08, 8, r.randint(0, 999)))
    trunk = ribbon([(x, y), (x + r.uniform(-6, 6), y - h * 0.3), (x + r.uniform(-10, 10), y - h * 0.5)], h * 0.09, h * 0.05)
    sd = _shadow_dir(light)
    if mode == 'ink':
        C.ink([trunk] + blobs)
        C.screen(blobs, lambda px, py: clamp(0.9 * sstep(0.1, 1.0, -((px - x) * sd[0] + (py - cy) * sd[1]) / (cw * 0.5))) * 0.8,
                 ('ang', -35), sp, col='p')
        return
    C.ink([trunk])
    for b in blobs:
        C.contour(b, 2.5, 6, light)
    C.paper(blobs)
    C.screen(blobs, lambda px, py: clamp(0.15 + 0.85 * sstep(-0.4, 0.9, ((px - x) * sd[0] + (py - cy) * sd[1]) / (cw * 0.5))),
             ('ang', -35), sp)
    # штрихи-листва по краю
    for b in blobs[::2]:
        for p in b[::3]:
            if (p[0] - x) * sd[0] + (p[1] - cy) * sd[1] > 0:
                C.line([p, (p[0] + 3, p[1] + 7)], 2.5, 0.3)

def pine(C, x, y, h, seed=0, col='k'):
    r = random.Random(seed)
    C.line([(x, y), (x, y - h)], h * 0.03, h * 0.01, col)
    n = 7
    for i in range(n):
        t = i / n
        yy = y - h * (0.18 + 0.8 * t)
        ww = h * 0.28 * (1 - t) + 4
        C.fill([[(x - ww, yy + h * 0.06), (x, yy - h * 0.1), (x + ww, yy + h * 0.06), (x + ww * 0.3, yy + h * 0.03), (x - ww * 0.4, yy + h * 0.04)]], col)

# ───────────────────────── дым и огонь ─────────────────────────

def smoke(C, x, y, h, w=60, wind=0.6, seed=0, dark=True, light=LIGHT):
    """Столб дыма клубами; dark — густой чёрный (пожар), иначе светлый очажный."""
    r = random.Random(seed)
    blobs = []
    for i in range(11):
        t = i / 10
        bx = x + wind * h * t ** 1.6 + r.uniform(-w * 0.2, w * 0.2)
        by = y - h * t
        rr = w * (0.45 + 1.1 * t) * r.uniform(0.8, 1.1)
        blobs.append(rough(ell(bx, by, rr, rr * 0.7), rr * 0.07, 8, r.randint(0, 999)))
    if dark:
        C.ink(blobs)
        sd = _shadow_dir(light)
        for b in blobs:
            c = (sum(p[0] for p in b) / len(b), sum(p[1] for p in b) / len(b))
            rr = (max(p[0] for p in b) - min(p[0] for p in b)) / 2
            C.screen([b], lambda px, py, c=c, rr=rr: 0.75 * sstep(0.2, 0.95, -((px - c[0]) * sd[0] + (py - c[1]) * sd[1]) / rr),
                     ('ang', -20), 7, col='p')
    else:
        for b in blobs:
            C.contour(b, 1.5, 3.0, light)
        C.paper(blobs)
        C.screen(blobs, lambda px, py: 0.25, ('ang', -20), 8)

def blaze(C, x, y, w, h, seed=0, n=9):
    """Пожар на тёмном: белые языки с чёрной сердцевинной линией."""
    r = random.Random(seed)
    for i in range(n):
        fx = x - w / 2 + w * (i + 0.5) / n + r.uniform(-w / n * 0.3, w / n * 0.3)
        fh = h * r.uniform(0.45, 1.0) * (1 - abs(i - n / 2) / n * 0.8)
        fw = w / n * 0.95
        tipx = fx + r.uniform(-fw * 0.8, fw * 0.8)
        tongue = smooth([(fx - fw / 2, y), (fx - fw * 0.4, y - fh * 0.4), (tipx, y - fh), (fx + fw * 0.45, y - fh * 0.45), (fx + fw / 2, y)], True, 5)
        C.paper([tongue])
        C.line([(fx, y), (fx + (tipx - fx) * 0.4, y - fh * 0.45), (tipx * 0.85 + fx * 0.15, y - fh * 0.85)], fw * 0.12, 0.5)


def flames(C, x, y, w, h, seed=0, n=7):
    """Языки пламени: чёрные языки с белой сердцевиной."""
    r = random.Random(seed)
    for i in range(n):
        fx = x - w / 2 + w * (i + 0.5) / n + r.uniform(-w / n * 0.3, w / n * 0.3)
        fh = h * r.uniform(0.5, 1.0) * (1 - abs(i - n / 2) / n)
        fw = w / n * 1.3
        tipx = fx + r.uniform(-fw, fw)
        tongue = smooth([(fx - fw / 2, y), (fx - fw * 0.35, y - fh * 0.45), (tipx, y - fh), (fx + fw * 0.4, y - fh * 0.4), (fx + fw / 2, y)], True, 5)
        C.ink([tongue])
        inner = smooth([(fx - fw * 0.22, y), (fx - fw * 0.12, y - fh * 0.35), ((fx + tipx) / 2, y - fh * 0.7), (fx + fw * 0.15, y - fh * 0.3), (fx + fw * 0.2, y)], True, 4)
        C.paper([inner])

# ───────────────────────── фигура ─────────────────────────

class Fig:
    """Фигура в рост: локальные координаты (y вверх, рост = 1), ступни в (0, 0)."""

    def __init__(self, x, y, H, f=1):
        self.x, self.y, self.H, self.f = x, y, H, f

    def P(self, p):
        return (self.x + self.f * p[0] * self.H, self.y - p[1] * self.H)

    def R(self, pts):
        return [self.P(p) for p in pts]


def _pol(o, ang, L):
    """Точка на расстоянии L от o; угол от вертикали вниз, «+» — вперёд (y вверх)."""
    a = math.radians(ang)
    return (o[0] + math.sin(a) * L, o[1] - math.cos(a) * L)


def figure(C, x, y, H, f=1, mode=None, light=LIGHT, sp=None,
           stride=0.15, lean=0, legs=None, arm_f=(25, 30), arm_b=(-12, 12),
           garment='tunic', cloak=0.0, cloak_tone=0.55, tone=0.35,
           head='bare', hair='short', beard=True, crown=False, helm=None,
           spear=None, spear_len=1.55, shield=None, shield_style='plain', shield_r=0.21, shield_tone=0.2,
           sword=None, held=None, shield_hand='f', head_tilt=0, seed=0, hem=True, shade=0.75, rim=0.9, kneel=False, seated=False,
           wash=None):
    """Фигура в рост.  mode: 'paper' (светлая, контур и штрих тени) или 'ink'
    (чёрный силуэт с белой линией по освещённому краю); по умолчанию —
    по размеру.  Углы рук и ног — в градусах от вертикали вниз, «+» — вперёд.
    Возвращает словарь точек (рука, голова) для сборки сцены."""
    F = Fig(x, y, H, f)
    if mode is None:
        mode = 'paper' if H >= 230 else 'ink'
    sp = sp or max(5.0, H * 0.022)
    rr = random.Random(seed)
    # ── ноги
    if legs:
        (af, kf), (ab, kb) = legs
    elif kneel:
        (af, kf), (ab, kb) = (80, 80), (-4, 86)
    elif seated:
        (af, kf), (ab, kb) = (86, 80), (80, 92)
    else:
        (af, kf), (ab, kb) = (stride * 24, stride * 6), (-stride * 22, stride * 22)
    hip = (0.0, 0.5)
    def leg(a, k, dx):
        h = (hip[0] + dx, hip[1])
        kn = _pol(h, a, 0.245)
        an = _pol(kn, a - k, 0.235)
        return h, kn, an
    lf = leg(af, kf, 0.015)
    lb = leg(ab, kb, -0.02)
    low = min(lf[2][1], lb[2][1], lf[1][1] if kneel else 9, lb[1][1] if kneel else 9)
    dy = 0.035 - low
    def sh(p):
        return (p[0], p[1] + dy)
    lf = tuple(sh(p) for p in lf); lb = tuple(sh(p) for p in lb)
    hip = sh(hip)
    # ── торс (наклон вокруг таза)
    def T(p):
        return rot((p[0] + hip[0], p[1] + hip[1]), -lean, hip)
    neck = T((0.01, 0.335))
    shf = T((0.035, 0.305)); shb = T((-0.045, 0.3))
    hc = (neck[0] + 0.012 + math.sin(math.radians(lean + head_tilt)) * 0.06, neck[1] + 0.06)
    long = garment in ('robe', 'alb', 'habit', 'gown')
    hem_y = (0.06 if long else 0.31) + dy
    torso = [T((-0.08, 0.3)), T((-0.035, 0.338)), T((0.04, 0.338)), T((0.088, 0.29)), T((0.09, 0.19)), T((0.07, 0.06))]
    if seated:
        knee = lf[1]
        torso += [(knee[0] + 0.03, knee[1] + 0.03), (knee[0] + 0.03, knee[1] - (0.2 if long else 0.06)),
                  (knee[0] - 0.08, knee[1] - (0.21 if long else 0.07)), (hip[0] - 0.08, hip[1] - 0.04)]
    elif kneel:
        torso += [(lf[1][0] + 0.03, lf[1][1] + 0.02), (lf[1][0] + 0.02, lf[1][1] - 0.06), (lb[1][0], lb[1][1] - 0.01),
                  (lb[1][0] - 0.06, lb[1][1] + 0.03), (hip[0] - 0.09, hip[1] - 0.02)]
    else:
        fl = 0.11 + stride * 0.06 + (0.06 if long else 0)
        torso += [(lf[1][0] + 0.05 if not long else fl, hem_y + (0.03 if not long else 0)),
                  (lb[1][0] - 0.04 if not long else -fl - 0.01, hem_y + 0.005), (hip[0] - 0.09, hip[1] - 0.04)]
    torso += [T((-0.075, 0.06)), T((-0.09, 0.2))]
    torso = smooth(torso, True, 3)
    # ── руки
    def arm(s, a, e, sleeve):
        el = _pol(s, a, 0.165)
        hd = _pol(el, a + e, 0.15)
        return s, el, hd
    af_ = arm(shf, *arm_f, True)
    ab_ = arm(shb, *arm_b, True)
    parts = []   # (группа, кольцо_локальное, ось_локальная, полуширина)
    def limb(pts, w0, w1, grp):
        ring = ribbon(smooth(list(pts), False, 3), w0, w1)
        parts.append((grp, ring, list(pts), (w0 + w1) / 4))
    # плащ
    if cloak:
        cw = cloak
        top = T((-0.02, 0.345))
        cl = [shf, top, T((-0.1, 0.27)), (hip[0] - 0.14 - cw * 0.5, hip[1] - 0.12),
              (hip[0] - 0.17 - cw, (0.12 if not seated else hip[1] - 0.12) + dy * (0 if seated else 1)), (hip[0] - 0.05 - cw * 0.6, (0.1 + dy + cw * 0.05) if not seated else hip[1] - 0.12),
              (hip[0] + 0.02, (0.14 if not seated else hip[1] - 0.05) + dy), T((0.05, 0.1)), T((0.07, 0.24))]
        parts.append((0, smooth(cl, True, 4), [top, (hip[0] - 0.1 - cw * 0.6, 0.15 + dy)], 0.12))
    limb(ab_, 0.058, 0.04, 1)
    parts.append((1, ell(ab_[2][0], ab_[2][1], 0.025, 0.028), [ab_[2]], 0.025))
    limb(lb, 0.075, 0.042, 2)
    foot_b = [(lb[2][0] - 0.02, lb[2][1] + 0.01), (lb[2][0] + 0.07, lb[2][1] - 0.02), (lb[2][0] + 0.075, lb[2][1] - 0.035), (lb[2][0] - 0.025, lb[2][1] - 0.035)]
    if not kneel:
        parts.append((2, foot_b, [lb[2]], 0.03))
    else:
        parts.append((2, [(lb[2][0] + 0.02, lb[2][1] + 0.03), (lb[2][0] - 0.06, lb[2][1] - 0.01), (lb[2][0] - 0.055, lb[2][1] - 0.035), (lb[2][0] + 0.02, lb[2][1] - 0.02)], [lb[2]], 0.03))
    limb(lf, 0.08, 0.045, 3)
    foot_f = [(lf[2][0] - 0.02, lf[2][1] + 0.01), (lf[2][0] + 0.075, lf[2][1] - 0.02), (lf[2][0] + 0.08, lf[2][1] - 0.035), (lf[2][0] - 0.025, lf[2][1] - 0.035)]
    parts.append((3, foot_f, [lf[2]], 0.03))
    parts.append((3, torso, [hip, neck], 0.085))
    # шея и голова
    parts.append((3, ribbon([neck, (hc[0] - 0.005, hc[1] - 0.03)], 0.045, 0.045), [neck, hc], 0.025))
    hr = (0.058, 0.07)
    hd_ = {}
    hd_['head'] = ell(hc[0], hc[1], hr[0], hr[1], n=22)
    hd_['nose'] = [(hc[0] + hr[0] * 0.8, hc[1] + 0.012), (hc[0] + hr[0] + 0.017, hc[1] - 0.013), (hc[0] + hr[0] * 0.75, hc[1] - 0.02)]
    hd_['face'] = (ell(hc[0], hc[1], hr[0], hr[1], a0=-80, a1=72, n=14) +
                   [(hc[0] + hr[0] * 0.25, hc[1] + hr[1] * 0.75), (hc[0] + hr[0] * 0.05, hc[1] + hr[1] * 0.1), (hc[0] + hr[0] * 0.2, hc[1] - hr[1] * 0.85)])
    if beard:
        bl = 0.075 if beard == 'long' else 0.045
        hd_['beard'] = smooth([(hc[0] - 0.025, hc[1] - 0.005), (hc[0] + hr[0] * 0.55, hc[1] - 0.022), (hc[0] + hr[0] * 1.0, hc[1] - 0.03), (hc[0] + hr[0] * 0.8, hc[1] - 0.05 - bl * 0.5),
                               (hc[0] + 0.01, hc[1] - 0.045 - bl), (hc[0] - 0.03, hc[1] - 0.05)], True, 3)
    if hair == 'long':
        hd_['hair'] = smooth([(hc[0] - 0.045, hc[1] + 0.035), (hc[0] + 0.02, hc[1] + 0.064), (hc[0] + 0.045, hc[1] + 0.03), (hc[0] - 0.005, hc[1] + 0.045), (hc[0] - 0.03, hc[1] + 0.0),
                              (hc[0] - 0.03, hc[1] - 0.07), (hc[0] - 0.07, hc[1] - 0.085), (hc[0] - 0.066, hc[1] - 0.01)], True, 3)
    elif hair == 'short':
        hd_['hair'] = smooth([(hc[0] - 0.05, hc[1] + 0.005), (hc[0] - 0.035, hc[1] + 0.05), (hc[0] + 0.015, hc[1] + 0.064), (hc[0] + 0.048, hc[1] + 0.035),
                              (hc[0] + 0.01, hc[1] + 0.042), (hc[0] - 0.02, hc[1] + 0.02), (hc[0] - 0.035, hc[1] - 0.03)], True, 3)
    elif hair == 'tonsure':
        hd_['hair'] = smooth([(hc[0] - 0.05, hc[1] + 0.0), (hc[0] - 0.045, hc[1] + 0.04), (hc[0] - 0.02, hc[1] + 0.05), (hc[0] - 0.02, hc[1] + 0.03), (hc[0] - 0.035, hc[1] - 0.03)], True, 3)
    elif hair == 'hood':
        hd_['hood'] = smooth([(hc[0] - 0.07, hc[1] - 0.09), (hc[0] - 0.075, hc[1] + 0.03), (hc[0] - 0.01, hc[1] + 0.08), (hc[0] + 0.055, hc[1] + 0.04),
                              (hc[0] + 0.035, hc[1] + 0.02), (hc[0] - 0.015, hc[1] + 0.045), (hc[0] - 0.03, hc[1] - 0.03), (hc[0] + 0.0, hc[1] - 0.1)], True, 3)
    if helm == 'cone':
        hd_['helm'] = [(hc[0] - hr[0] * 1.1, hc[1] + 0.006), (hc[0] - hr[0] * 0.82, hc[1] + 0.052), (hc[0] + 0.006, hc[1] + 0.1),
                       (hc[0] + hr[0] * 0.88, hc[1] + 0.052), (hc[0] + hr[0] * 1.14, hc[1] + 0.006)]
        hd_['nasal'] = rect(hc[0] + hr[0] * 0.92, hc[1] - 0.026, 0.013, 0.036)
    elif helm == 'cap':
        hd_['helm'] = ell(hc[0] - 0.002, hc[1] + 0.01, hr[0] * 1.14, hr[1] * 0.98, a0=180, a1=360, n=16)
        hd_['helm'] = [(x_, hc[1] + 0.01 + (hc[1] + 0.01 - y_)) for x_, y_ in hd_['helm']]
        hd_['nasal'] = rect(hc[0] + hr[0] * 0.92, hc[1] - 0.024, 0.013, 0.036)
    parts.append((3.5, hd_['head'], [hc], hr[0]))
    # передняя рука
    limb(af_, 0.06, 0.042, 4)
    parts.append((4, ell(af_[2][0], af_[2][1], 0.027, 0.03), [af_[2]], 0.027))
    # корона-обруч
    crown_ring = None
    if crown:
        cy0 = hc[1] + 0.03
        pts = [(hc[0] - hr[0] * 1.02, cy0 - 0.005)]
        n = 4
        for i in range(n + 1):
            cx_ = hc[0] - hr[0] * 1.02 + (hr[0] * 2.05) * i / n
            pts += [(cx_ - 0.006, cy0 + 0.02), (cx_, cy0 + 0.042), (cx_ + 0.006, cy0 + 0.02)]
        pts += [(hc[0] + hr[0] * 1.03, cy0 - 0.005)]
        crown_ring = pts

    # ── в координаты листа
    def toP(pts):
        return F.R(pts)
    sd = _shadow_dir(light)
    groups = {}
    for g, ring, axis, hw in parts:
        groups.setdefault(g, []).append((toP(ring), toP(axis), hw * H))

    def raw_fn(items):
        regs = [Region([ring]) for ring, _, _ in items]
        def fn(px, py):
            best = None
            sel = [it for it, rg in zip(items, regs) if rg.inside((px, py))]
            for ring, axis, hw in (sel[-1:] or items):
                if len(axis) == 1:
                    c = axis[0]
                else:
                    c, bd = axis[0], 1e18
                    for a, b in zip(axis, axis[1:]):
                        dx, dy_ = b[0] - a[0], b[1] - a[1]
                        L2 = dx * dx + dy_ * dy_ or 1
                        t = clamp(((px - a[0]) * dx + (py - a[1]) * dy_) / L2)
                        q = (a[0] + dx * t, a[1] + dy_ * t)
                        d2 = (px - q[0]) ** 2 + (py - q[1]) ** 2
                        if d2 < bd:
                            c, bd = q, d2
                s = ((px - c[0]) * sd[0] + (py - c[1]) * sd[1]) / max(hw, 1)
                if best is None or s > best:
                    best = s
            return clamp(best, -1.2, 1.2)
        return fn

    ang = 78 if f > 0 else 102
    ow = max(1.6, H * 0.008)
    for g in sorted(groups):
        items = groups[g]
        rings = [r for r, _, _ in items]
        if g == 3.5:
            _head(C, {k: toP(v) for k, v in hd_.items()}, F.P(hc), hr[0] * H, mode, light, sp, crown and toP(crown_ring), H)
            continue
        if mode == 'paper':
            gt = cloak_tone if g == 0 else (tone + 0.25 if g in (1, 2) else tone)
            for r in rings:
                C.contour(r, ow * 1.6, ow * 3.2, light)
            C.paper(rings)
            rf = raw_fn(items)
            C.screen(rings, lambda px, py, rf=rf, gt=gt: gt * 0.15 + min(1.0, gt + shade * 0.7) * sstep(-0.1, 1.0, rf(px, py)) ** 1.2, ('ang', ang), sp, wob=0.4)
        else:
            if g >= 4 or (g > 0 and H >= 350):
                for r in rings:
                    C.contour(r, max(1.5, H * 0.006), max(2.0, H * 0.009), light, 'p', wob=0.3)
            C.ink(rings)
            if rim:
                rf = raw_fn(items)
                C.screen(rings, lambda px, py, rf=rf, k=(0.45 if g == 0 else 0.9): rim * k * sstep(-0.25, 1.0, -rf(px, py)) ** 1.1,
                         ('ang', ang), max(4.0, sp * 0.9), col='p', minw=0.7)
    # детали (бумага на чёрном / чернила на бумаге)
    dcol = 'k' if mode == 'paper' else 'p'
    belt_a, belt_b = F.P(T((-0.075, 0.06))), F.P(T((0.072, 0.065)))
    C.line([belt_a, belt_b], H * 0.012, H * 0.012, dcol)
    if hem and not seated and not kneel and mode == 'paper':
        pass
    # складки
    if (mode == 'paper' or H > 120) and not seated and not kneel:
        for k in range(3 if not long else 5):
            t = (k + 1) / (4 if not long else 6)
            a = F.P((lerp(hip[0] - 0.07, hip[0] + 0.09, t), hip[1] - 0.07))
            b = F.P((lerp(hip[0] - 0.12, hip[0] + 0.13, t) + rr.uniform(-0.01, 0.01), hem_y + 0.02))
            C.line([a, b], 0.3, H * 0.008, dcol)
    out = {'hand_f': F.P(af_[2]), 'hand_b': F.P(ab_[2]), 'head': F.P(hc), 'neck': F.P(neck), 'hip': F.P(hip), 'H': H, 'f': f}
    # ── оружие и предметы (поверх)
    if sword == 'hip':
        a = F.P((hip[0] - 0.04, hip[1] + 0.02)); b = F.P((hip[0] - 0.2, hip[1] - 0.2))
        C.line([a, b], H * 0.022, H * 0.018, 'k' if mode == 'paper' else 'k')
        if mode == 'paper':
            C.line([a, b], H * 0.008, H * 0.006, 'p')
    if sword == 'raised':
        hd = af_[2]
        dx_, dy_ = hd[0] - af_[1][0], hd[1] - af_[1][1]
        dl = math.hypot(dx_, dy_) or 1
        ux, uy = dx_ / dl, dy_ / dl
        nx, ny = -uy, ux
        L_ = 0.42
        base = (hd[0] + ux * 0.03, hd[1] + uy * 0.03)
        tip = (base[0] + ux * L_, base[1] + uy * L_)
        bw = 0.024
        blade = [(base[0] + nx * bw, base[1] + ny * bw), (tip[0] - ux * 0.05 + nx * bw * 0.8, tip[1] - uy * 0.05 + ny * bw * 0.8), tip,
                 (tip[0] - ux * 0.05 - nx * bw * 0.8, tip[1] - uy * 0.05 - ny * bw * 0.8), (base[0] - nx * bw, base[1] - ny * bw)]
        C.contour(F.R(blade), max(1.5, H * 0.004), max(2.5, H * 0.008), light)
        C.paper([F.R(blade)])
        C.line([F.P((base[0] + ux * 0.02, base[1] + uy * 0.02)), F.P((tip[0] - ux * 0.06, tip[1] - uy * 0.06))], H * 0.009, H * 0.003)
        C.line([F.P((base[0] + nx * 0.06, base[1] + ny * 0.06)), F.P((base[0] - nx * 0.06, base[1] - ny * 0.06))], H * 0.02, H * 0.02)
        C.ink([F.R(ell(hd[0] - ux * 0.045, hd[1] - uy * 0.045, 0.022, 0.022, n=10))])
    if spear is not None:
        hd = af_[2]
        a = math.radians(spear)
        d = (math.sin(a), math.cos(a))
        p0 = (hd[0] - d[0] * spear_len * 0.35, hd[1] - d[1] * spear_len * 0.35)
        p1 = (hd[0] + d[0] * spear_len * 0.65, hd[1] + d[1] * spear_len * 0.65)
        C.line([F.P(p0), F.P(p1)], H * 0.014, H * 0.011)
        bl = 0.11
        tip = (p1[0] + d[0] * bl, p1[1] + d[1] * bl)
        n = (-d[1], d[0])
        blade = [F.P((p1[0] - d[0] * 0.01, p1[1] - d[1] * 0.01)), F.P((p1[0] + d[0] * bl * 0.4 + n[0] * 0.018, p1[1] + d[1] * bl * 0.4 + n[1] * 0.018)),
                 F.P(tip), F.P((p1[0] + d[0] * bl * 0.4 - n[0] * 0.018, p1[1] + d[1] * bl * 0.4 - n[1] * 0.018))]
        C.ink([blade])
        if mode == 'paper' or H > 150:
            C.line([F.P(p1), F.P((p1[0] + d[0] * bl * 0.8, p1[1] + d[1] * bl * 0.8))], H * 0.003, 0.3, 'p')
        out['spear_tip'] = F.P(tip)
    if held:
        _held(C, F, held, af_, ab_, mode, light)
    if shield:
        hd = (af_[2] if shield_hand == 'f' else ab_[2]) if shield != 'back' else T((-0.09, 0.22))
        if shield == 'front':
            c = (hd[0] + 0.02, hd[1] + 0.01); rx, ry = shield_r, shield_r
        elif shield == 'side':
            c = (hd[0] + 0.03, hd[1] + 0.02); rx, ry = shield_r * 0.42, shield_r
        else:
            c = (hd[0] - 0.02, hd[1]); rx, ry = shield_r * 0.5, shield_r
        shield_disc(C, F.P(c), rx * H, ry * H, style=shield_style, tone=shield_tone, light=light, mode=mode, seed=seed, sp=sp)
        out['shield'] = (F.P(c), rx * H, ry * H)
    if wash:
        C.wash([r for g in groups for r, _, _ in groups[g] if g in (0,)] or [toP(torso)], wash, 0.3)
    return out


def _head(C, d, c, r, mode, light, sp, crown, H):
    """Голова: лицо всегда светлое (бумага), борода и волосы тёмные, шлем — чернь с бликом."""
    sd = _shadow_dir(light)
    f = 1 if d['nose'][1][0] > c[0] else -1
    lw = max(1.4, r * 0.09)
    def sh(t0, t1, cc=c, rr=r):
        return lambda px, py: t0 + (t1 - t0) * sstep(-0.2, 1.0, ((px - cc[0]) * sd[0] + (py - cc[1]) * sd[1]) / rr)
    if 'hood' in d:
        if mode == 'paper':
            C.contour(d['hood'], lw * 1.5, lw * 3, light); C.paper([d['hood']]); C.screen([d['hood']], sh(0.35, 0.95), ('ang', 80), sp)
        else:
            C.ink([d['hood']])
    if 'hair' in d and mode == 'paper':
        C.contour(d['hair'], lw * 1.5, lw * 3, light)
    if mode == 'paper':
        for k in ('head', 'nose'):
            C.contour(d[k], lw * 1.4, lw * 2.6, light)
        C.paper([d['head'], d['nose']])
        C.screen([d['head']], sh(0.0, 0.55), ('ang', 80 if f > 0 else 100), max(3.5, sp * 0.7))
    else:
        C.ink([d['head'], d['nose']])
        C.paper([d['face'], d['nose']])
        C.screen([d['face']], sh(0.0, 0.6), ('ang', 80 if f > 0 else 100), max(3.5, sp * 0.7))
        C.contour(d['nose'][1:] , lw * 0.8, lw * 1.2, light, closed=False)
    # глаз и бровь
    e = (c[0] + f * r * 0.42, c[1] - r * 0.08)
    C.line([(c[0] + f * r * 0.12, c[1] - r * 0.3), (c[0] + f * r * 0.78, c[1] - r * 0.27)], lw * 1.3, lw * 0.6)
    C.dots([e], lw * 0.9)
    if 'hair' in d:
        C.ink([d['hair']])
        if mode == 'paper' or r > 12:
            for k in range(3):
                p0 = d['hair'][len(d['hair']) * k // 4]
                C.line([p0, (p0[0] - f * r * 0.3, p0[1] + r * 0.6)], lw * 0.7, 0.2, 'p')
    if 'beard' in d:
        C.ink([d['beard']])
        b = d['beard']
        cx_ = sum(p[0] for p in b) / len(b); cy_ = sum(p[1] for p in b) / len(b)
        for k in range(-1, 2):
            C.line([(cx_ + k * r * 0.25, cy_ - r * 0.25), (cx_ + k * r * 0.3 - f * r * 0.05, cy_ + r * 0.35)], lw * 0.8, 0.2, 'p')
        # усы
        C.line([(c[0] + f * r * 0.95, c[1] + r * 0.42), (c[0] + f * r * 0.45, c[1] + r * 0.48), (c[0] + f * r * 0.1, c[1] + r * 0.62)], lw * 1.6, lw * 0.5)
    if 'helm' in d:
        C.ink([d['helm'], d['nasal']])
        hb = d['helm']
        # блик полированного железа
        top = min(hb, key=lambda p: p[1])
        C.line([(top[0] - f * r * 0.2, top[1] + r * 0.35), (c[0] - f * r * 0.7, c[1] - r * 0.05)], r * 0.14, r * 0.03, 'p')
        C.line([(c[0] - r * 1.05, c[1] - r * 0.02), (c[0] + r * 1.08, c[1] - r * 0.02)], max(1.2, r * 0.07), max(1.2, r * 0.07), 'p')
    if crown:
        C.contour(crown, lw, lw * 1.6, light)
        C.paper([crown])
        bb = bbox([crown])
        C.line([(bb[0], bb[3] - r * 0.18), (bb[2], bb[3] - r * 0.18)], r * 0.12, r * 0.12)
        C.dots([((bb[0] + bb[2]) / 2 + k * r * 0.5, bb[3] - r * 0.18) for k in (-1, 0, 1)], r * 0.08, 'p')


def shield_disc(C, c, rx, ry, style='plain', tone=0.2, light=LIGHT, mode='paper', seed=0, sp=None, rim_w=None):
    """Круглый щит: доски, обтянутые кожей, железный умбон.  Без гербов."""
    sp = max(sp or 0, 4.5, ry * 0.12)
    ring = ell(c[0], c[1], rx, ry, n=max(20, int((rx + ry) / 4)))
    sd = _shadow_dir(light)
    rim_w = rim_w or max(2.0, ry * 0.07)
    if mode == 'ink' and ry < 40:
        C.ink([ring])
        C.contour(ell(c[0], c[1], rx * 0.82, ry * 0.82), rim_w * 0.35, rim_w * 0.35, light, 'p')
        C.paper([ell(c[0] - rx * 0.06, c[1] - ry * 0.06, rx * 0.16, ry * 0.16)])
        return ring
    C.contour(ring, rim_w * 1.2, rim_w * 2.2, light)
    C.paper([ring])
    def base(px, py):
        u = ((px - c[0]) * sd[0] / max(rx, 1) + (py - c[1]) * sd[1] / max(ry, 1))
        return tone + 0.5 * sstep(-0.2, 1.0, u)
    if style == 'half':
        half = [(c[0], c[1] - ry * 1.1)] + [p for p in ring if p[0] >= c[0]] + [(c[0], c[1] + ry * 1.1)]
        half = [p for p in ell(c[0], c[1], rx, ry, a0=-90, a1=90, n=24)] + [(c[0], c[1] - ry)]
        C.ink([half])
        C.screen([half], lambda px, py: 0.55 * (1 - base(px, py)), ('ang', 90), sp, col='p')
        C.screen([ell(c[0], c[1], rx, ry, a0=90, a1=270, n=24)], base, ('ang', 90), sp)
    elif style == 'quarter':
        for a0 in (0, 180):
            q = ell(c[0], c[1], rx, ry, a0=a0, a1=a0 + 90, n=12) + [c]
            C.ink([q])
        C.screen([ring], base, ('ring', c[0], c[1], rx / ry, 1.0), sp)
    elif style == 'cross':
        C.screen([ring], base, ('ring', c[0], c[1], rx / ry, 1.0), sp)
        w = 0.16
        C.ink([[(c[0] - rx * w, c[1] - ry), (c[0] + rx * w, c[1] - ry), (c[0] + rx * w, c[1] + ry), (c[0] - rx * w, c[1] + ry)]])
        C.ink([[(c[0] - rx, c[1] - ry * w), (c[0] + rx, c[1] - ry * w), (c[0] + rx, c[1] + ry * w), (c[0] - rx, c[1] + ry * w)]])
        C.contour(ring, rim_w * 1.2, rim_w * 2.2, light)
    elif style == 'dark':
        C.ink([ring])
        # тёмный щит: белые прорези досок, светлее к свету
        C.screen([ring], lambda px, py: 0.55 * (1 - base(px, py) + tone), ('ang', 90 + (8 if rx < ry * 0.8 else 0)), sp * 1.3, col='p')
        C.contour(ring, rim_w * 0.5, rim_w * 0.5, light, 'p')
    else:
        # доски
        C.screen([ring], base, ('ang', 90 + (8 if rx < ry * 0.8 else 0)), sp)
    # обод и умбон
    bx, by = rx * 0.22, ry * 0.22
    if ry < 100:
        C.ink([ell(c[0] + rx * 0.03, c[1] + ry * 0.02, bx * 1.1, by * 1.1, n=12)])
        C.dots([(c[0] - rx * 0.03 * (1 if sd[0] > 0 else -1), c[1] - ry * 0.04)], max(1.2, by * 0.35), 'p')
        return ring
    C.contour(ell(c[0], c[1], rx * 0.9, ry * 0.9), rim_w * 0.4, rim_w * 0.7, light)
    boss = ell(c[0] + rx * 0.02, c[1], bx, by)
    C.ink([ell(c[0] + rx * 0.05, c[1] + ry * 0.04, bx * 1.05, by * 1.05)])
    C.contour(boss, rim_w * 0.5, rim_w * 0.9, light)
    C.paper([boss])
    C.screen([boss], lambda px, py: 0.9 * sstep(-0.2, 1.0, ((px - c[0]) * sd[0] / bx + (py - c[1]) * sd[1] / by)), ('ring', c[0] + rx * 0.02, c[1], bx / by, 1.0), max(3.0, sp * 0.6))
    C.contour(boss, rim_w * 0.4, rim_w * 0.8, light)
    return ring


def _held(C, F, what, af, ab, mode, light):
    hd = af[2]
    H = F.H
    if what == 'chalice':
        c = (hd[0], hd[1] + 0.03)
        cup = [(c[0] - 0.035, c[1] + 0.05), (c[0] + 0.035, c[1] + 0.05), (c[0] + 0.02, c[1] + 0.01), (c[0] + 0.005, c[1]), (c[0] + 0.006, c[1] - 0.03),
               (c[0] + 0.03, c[1] - 0.045), (c[0] - 0.03, c[1] - 0.045), (c[0] - 0.006, c[1] - 0.03), (c[0] - 0.005, c[1]), (c[0] - 0.02, c[1] + 0.01)]
        C.ink([F.R(cup)])
        C.line([F.P((c[0] - 0.02, c[1] + 0.035)), F.P((c[0] - 0.012, c[1] + 0.015))], H * 0.006, H * 0.002, 'p')
    elif what == 'crook':
        top = (hd[0] + 0.02, hd[1] + 0.35)
        C.line([F.P((hd[0] - 0.01, hd[1] - 0.45)), F.P(top)], H * 0.014, H * 0.012)
        C.line([F.P(p) for p in [top, (top[0] + 0.01, top[1] + 0.05), (top[0] + 0.05, top[1] + 0.06), (top[0] + 0.065, top[1] + 0.03)]], H * 0.012, H * 0.008)
    elif what == 'cross':
        top = (hd[0] + 0.015, hd[1] + 0.5)
        C.line([F.P((hd[0] - 0.01, hd[1] - 0.35)), F.P(top)], H * 0.014, H * 0.012)
        cc = (top[0], top[1] - 0.04)
        C.ink([F.R(rect(cc[0] - 0.012, cc[1] + 0.07, 0.024, -0.16)), F.R(rect(cc[0] - 0.06, cc[1] + 0.012, 0.12, -0.024))])
    elif what == 'banner':
        top = (hd[0] + 0.02, hd[1] + 0.75)
        C.line([F.P((hd[0] - 0.01, hd[1] - 0.3)), F.P(top)], H * 0.014, H * 0.011)
        fl = [top, (top[0] - 0.02, top[1] - 0.02), (top[0] - 0.33, top[1] - 0.05), (top[0] - 0.42, top[1] - 0.12), (top[0] - 0.31, top[1] - 0.15),
              (top[0] - 0.36, top[1] - 0.22), (top[0] - 0.12, top[1] - 0.2), (top[0] + 0.005, top[1] - 0.2)]
        ring = F.R(smooth(fl, True, 3))
        C.contour(ring, H * 0.006, H * 0.012, light)
        C.paper([ring])
        C.screen([ring], lambda x, y: 0.45, ('ang', 80), max(4, H * 0.02))
    elif what == 'torch':
        top = (hd[0] + 0.03, hd[1] + 0.18)
        C.line([F.P((hd[0] - 0.01, hd[1] - 0.05)), F.P(top)], H * 0.016, H * 0.02)
        p = F.P(top)
        flames(C, p[0], p[1], H * 0.06, H * 0.13, seed=3, n=3)
    elif what == 'book':
        c = (hd[0] + 0.01, hd[1] + 0.03)
        C.ink([F.R(rect(c[0] - 0.05, c[1] + 0.035, 0.1, -0.07))])
        C.line([F.P((c[0] - 0.035, c[1] + 0.02)), F.P((c[0] + 0.035, c[1] + 0.02))], H * 0.004, H * 0.004, 'p')
    elif what == 'horn':
        pts = [(hd[0] - 0.02, hd[1] - 0.01), (hd[0] + 0.04, hd[1] + 0.03), (hd[0] + 0.08, hd[1] + 0.1)]
        C.line([F.P(p) for p in pts], H * 0.012, H * 0.04)
    elif what == 'scroll':
        c = (hd[0] + 0.03, hd[1])
        r = F.R(rect(c[0] - 0.01, c[1] + 0.06, 0.08, -0.12))
        C.contour(r, 2, 3, light); C.paper([r])
        C.ink([F.R(rect(c[0] + 0.01, c[1] - 0.04, 0.03, -0.02))])


# ───────────────────────── толпа: копья, шлемы, щиты ─────────────────────────

def host(C, x0, x1, y, n, h, seed=0, spears=True, shields=True, lean=0, col='k', banner=None, dense=1.0):
    """Дальнее войско: ряд голов в шлемах, щиты, лес копий — один чёрный силуэт."""
    r = random.Random(seed)
    rings = []
    tips = []
    for i in range(n):
        x = lerp(x0, x1, (i + r.uniform(-0.3, 0.3)) / max(n - 1, 1))
        hh = h * r.uniform(0.9, 1.08)
        # голова+плечи
        rings.append(ell(x, y - hh * 0.88, hh * 0.07, hh * 0.08, n=10))
        if r.random() < 0.6:
            rings.append([(x - hh * 0.075, y - hh * 0.88), (x, y - hh * 1.0), (x + hh * 0.075, y - hh * 0.88)])
        rings.append([(x - hh * 0.16, y - hh * 0.6), (x - hh * 0.1, y - hh * 0.78), (x + hh * 0.1, y - hh * 0.78), (x + hh * 0.16, y - hh * 0.6), (x + hh * 0.13, y), (x - hh * 0.13, y)])
        if spears and r.random() < 0.85 * dense:
            a = math.radians(lean + r.uniform(-6, 6))
            L = hh * r.uniform(1.6, 2.1)
            b = (x + hh * 0.05, y - hh * 0.5)
            t = (b[0] + math.sin(a) * L, b[1] - math.cos(a) * L)
            tips.append((b, t, hh))
    C.fill(rings, col)
    for b, t, hh in tips:
        C.line([b, t], max(1.6, hh * 0.028), max(1.2, hh * 0.022), col)
        dx, dy = t[0] - b[0], t[1] - b[1]
        d = math.hypot(dx, dy)
        ux, uy = dx / d, dy / d
        bl = hh * 0.16
        C.fill([[t, (t[0] - ux * bl * 0.45 - uy * hh * 0.035, t[1] - uy * bl * 0.45 + ux * hh * 0.035), (t[0] - ux * bl, t[1] - uy * bl),
                 (t[0] - ux * bl * 0.45 + uy * hh * 0.035, t[1] - uy * bl * 0.45 - ux * hh * 0.035)]], col)
    if shields:
        for i in range(n):
            x = lerp(x0, x1, (i + 0.5) / n) + r.uniform(-3, 3)
            rr = h * 0.25
            ring = ell(x, y - h * 0.38, rr, rr, n=18)
            if col == 'k':
                C.ink([ring])
                C.stroke(ell(x, y - h * 0.38, rr * 0.8, rr * 0.8, n=14) + [ell(x, y - h * 0.38, rr * 0.8, rr * 0.8, n=14)[0]], max(1.2, rr * 0.13), 'p')
                C.dots([(x - rr * 0.05, y - h * 0.38 - rr * 0.05)], max(1.2, rr * 0.18), 'p')
            else:
                C.fill([ring], col)
    if banner:
        bx = banner
        top = (bx, y - h * 2.6)
        C.line([(bx, y), top], h * 0.04, h * 0.03, col)
        fl = smooth([top, (top[0] + h * 0.6, top[1] + h * 0.08), (top[0] + h * 0.85, top[1] + h * 0.3), (top[0] + h * 0.55, top[1] + h * 0.42), (top[0] + h * 0.6, top[1] + h * 0.6), (top[0], top[1] + h * 0.5)], True, 4)
        C.fill([fl], col)

# ───────────────────────── корабль ─────────────────────────

def longship(C, x, y, L, f=1, sail=None, shields=True, oars=False, crew=0, light=LIGHT, mode='ink', tilt=0,
             head='curl', seed=0, sail_shade=0.5, reflect=None):
    """Клинкерная ладья: низкий борт, высокие штевни, одна мачта, прямой парус.
    (x, y) — середина киля у ватерлинии.  mode 'ink' — тёмный смолёный корпус с
    белыми поясами обшивки."""
    r = random.Random(seed)
    Hh = L * 0.11            # высота борта в миделе
    def sheer(t):            # t ∈ [-1, 1]
        return -Hh * (1 + 1.6 * abs(t) ** 4.2)
    def keel(t):
        return Hh * 0.18 * (1 - t * t) - Hh * 0.75 * abs(t) ** 6
    def P(t, yy):
        p = (x + f * t * L / 2, y + yy)
        return rot(p, tilt, (x, y)) if tilt else p
    N = 48
    top = [P(-1 + 2 * i / N, sheer(-1 + 2 * i / N)) for i in range(N + 1)]
    bot = [P(1 - 2 * i / N, keel(1 - 2 * i / N)) for i in range(N + 1)]
    hull = top + bot
    # штевни: подъём и завиток внутрь
    stems = []
    for s_ in (-1, 1):
        E = P(s_ * 0.995, sheer(s_ * 0.995))
        fx = f * s_
        pts = [P(s_ * 0.9, sheer(s_ * 0.9) + Hh * 0.05), E, (E[0] + fx * L * 0.03, E[1] - Hh * 0.7), (E[0] + fx * L * 0.045, E[1] - Hh * 1.5)]
        c0 = (E[0] + fx * L * 0.005, E[1] - Hh * 1.55)
        R0 = Hh * 0.62
        for k in range(1, 17):
            u = k / 16
            ang = math.pi * (0.0 + 1.45 * u)      # от наружной стороны вверх и внутрь
            rr = R0 * (1 - 0.62 * u)
            pts.append((c0[0] + fx * math.cos(ang) * rr * 1.0 * 0.9 + fx * R0 * 0.0, c0[1] - math.sin(ang) * rr * 1.25))
        stems.append(pts)
    # мачта и парус
    mast_top = P(0, -L * 0.55)
    if sail == 'full':
        rigs = [[P(-0.95, sheer(-0.95)), mast_top], [P(0.95, sheer(0.95)), mast_top]]
        for rg in rigs:
            C.stroke(rg, max(1.2, L * 0.0025))
    elif sail == 'furled':
        C.line([P(0, sheer(0)), P(0, -L * 0.42)], L * 0.008, L * 0.006)
        C.line([P(-0.32, -L * 0.4), P(0.32, -L * 0.4)], L * 0.012, L * 0.012)
        C.stroke([P(-0.9, sheer(-0.9)), P(0, -L * 0.42), P(0.9, sheer(0.9))], max(1.2, L * 0.002))
    # корпус
    if mode == 'ink':
        C.ink([hull] + [ribbon(smooth(s, False, 3), Hh * 0.3, Hh * 0.07) for s in stems])
        # пояса обшивки — белые линии, толще к свету
        for k in range(1, 5):
            fr = k / 5
            ln = [P(-0.97 + 1.94 * i / 40, lerp(sheer(-0.97 + 1.94 * i / 40), keel(-0.97 + 1.94 * i / 40), fr) * 1.0) for i in range(41)]
            C.line(ln, Hh * 0.05, Hh * 0.05, 'p', wf=lambda t, k=k: Hh * 0.07 * (1 - abs(t - 0.5) * 1.6) * (1.2 - k * 0.18) + 0.6)
        C.line(top, Hh * 0.05, Hh * 0.05, 'p', wf=lambda t: Hh * 0.08 * (1 - abs(t - 0.5) * 1.5) + 0.6)
        for s in stems:
            C.line(smooth(s[1:], False, 3)[:-6], Hh * 0.06, Hh * 0.015, 'p')
    else:
        C.contour(hull, 2.5, 5, light)
        C.paper([hull])
        C.screen([hull], lambda px, py: 0.4 + 0.5 * sstep(y - Hh, y, py), ('guide', top, (0, 1), 0, 12), Hh * 0.18)
        C.ink([ribbon(smooth(s, False, 3), Hh * 0.3, Hh * 0.07) for s in stems])
    # головы гребцов/воинов над бортом
    if crew:
        heads = []
        for i in range(crew):
            t = -0.6 + 1.2 * (i + 0.5) / crew + r.uniform(-0.04, 0.04)
            p = P(t, sheer(t) - Hh * 0.45)
            heads.append(ell(p[0], p[1], Hh * 0.2, Hh * 0.24, n=10))
            heads.append([(p[0] - Hh * 0.2, p[1]), (p[0], p[1] - Hh * 0.42), (p[0] + Hh * 0.2, p[1])])
        C.ink(heads)
    # щиты на борту (на стоянке)
    if shields:
        n = int(L / (Hh * 0.62))
        for i in range(n):
            t = -0.78 + 1.56 * (i + 0.5) / n
            p = P(t, sheer(t) + Hh * 0.08)
            rr = Hh * 0.36
            ring = ell(p[0], p[1], rr, rr, n=16)
            C.ink([ell(p[0], p[1], rr * 1.12, rr * 1.12, n=16)])
            C.paper([ring])
            if i % 2:
                C.ink([ell(p[0], p[1], rr, rr, a0=-90, a1=90, n=10)])
            C.ink([ell(p[0], p[1], rr * 0.28, rr * 0.28, n=8)])
    if oars:
        for i in range(oars):
            t = -0.55 + 1.1 * (i + 0.5) / oars
            p = P(t, sheer(t) + Hh * 0.25)
            q = (p[0] - f * L * 0.05, p[1] + L * 0.1)
            C.line([p, q], max(1.5, L * 0.006), max(1.5, L * 0.008))
    # рулевое весло (правый борт, корма)
    sp_ = P(-0.82, sheer(-0.82) + Hh * 0.2)
    C.line([sp_, (sp_[0] - f * L * 0.02, sp_[1] + Hh * 1.6)], L * 0.012, L * 0.022)
    if sail == 'full':
        C.line([P(0, sheer(0) - 2), mast_top], L * 0.011, L * 0.007)
        yl, yr = P(-0.34, -L * 0.5), P(0.34, -L * 0.5)
        bl, br = P(-0.38, -L * 0.17), P(0.38, -L * 0.17)
        bulge = f * L * 0.035
        mx = lambda a, b, t: (lerp(a[0], b[0], t), lerp(a[1], b[1], t))
        sail_ring = smooth([yl, mx(yl, yr, 0.5), yr, (mx(yr, br, 0.5)[0] + bulge, mx(yr, br, 0.5)[1]), br,
                            (mx(bl, br, 0.5)[0] + bulge * 0.5, mx(bl, br, 0.5)[1] + L * 0.025), bl, (mx(yl, bl, 0.5)[0] + bulge, mx(yl, bl, 0.5)[1])], True, 5)
        C.contour(sail_ring, max(2, L * 0.004), max(4, L * 0.009), light)
        C.paper([sail_ring])
        sd = _shadow_dir(light)
        cx_ = (yl[0] + yr[0]) / 2
        C.screen([sail_ring], lambda px, py: clamp(sail_shade * sstep(-0.35, 1.0, (px - cx_) / (L * 0.34) * (1 if sd[0] > 0 else -1))),
                 ('ang', 90), max(5, L * 0.016))
        for k in (1, 2):
            C.line([mx(yl, bl, k / 3), (mx(mx(yl, bl, k / 3), mx(yr, br, k / 3), 0.5)[0] + bulge * 0.8, mx(mx(yl, bl, k / 3), mx(yr, br, k / 3), 0.5)[1]), mx(yr, br, k / 3)],
                   max(1.2, L * 0.004), max(1.2, L * 0.004), 'p')
        C.line([yl, yr], L * 0.013, L * 0.013)
        for c_, e_ in ((bl, P(-0.62, sheer(-0.62))), (br, P(0.62, sheer(0.62)))):
            C.stroke([c_, e_], max(1.2, L * 0.0025))
    if reflect:
        refl_y = y + Hh * 0.3
        for i in range(int(L / 9)):
            t = -0.95 + 1.9 * i / (L / 9)
            px = x + f * t * L / 2
            ln = Hh * r.uniform(0.6, 2.2) * (1 - abs(t) ** 2)
            yy = refl_y + r.uniform(0, Hh * 1.3)
            C.line([(px - 8, yy), (px + 8, yy + 1)], 3.0, 3.0)
    return {'hull': hull, 'top': top, 'mast': mast_top}

# ───────────────────────── постройки ─────────────────────────

def masonry(C, ring, x0, x1, y0, y1, course=14, tone_fn=None, light=LIGHT, col='k', w=2.0, seed=0, bond=0.5):
    """Кладка: горизонтальные швы и вертикальные стыки в перевязку."""
    r = random.Random(seed)
    reg = Region([ring])
    lines = []
    y = y0 + course
    row = 0
    while y < y1:
        lines.append([(x0, y + r.uniform(-1, 1)), (x1, y + r.uniform(-1, 1))])
        x = x0 + (row % 2) * course * 1.6 * bond + r.uniform(0, course)
        while x < x1:
            lines.append([(x, y - course + 2), (x + r.uniform(-1.5, 1.5), y - 1)])
            x += course * r.uniform(1.6, 2.6)
        y += course
        row += 1
    # обрезать по области грубо — точками
    keep = []
    for l in lines:
        pts = densify(l, 6)
        cur = []
        for p in pts:
            if reg.inside(p):
                cur.append(p)
            elif cur:
                keep.append(cur); cur = []
        if len(cur) > 1:
            keep.append(cur)
    C.strokes(keep, w, col)

def gable_hall(C, x, y, w, h, roof=0.9, light=LIGHT, sp=7, door=True, depth=0.35, seed=0, finials=True, smoke_=False):
    """Длинный деревянный зал: стена из вертикальных досок, крутая крыша
    (солома/дранка), торец с перекрещенными причелинами."""
    r = random.Random(seed)
    ew = w * depth          # торец
    lw = w - ew             # длинная стена
    rh = h * roof           # высота крыши
    # торец слева (освещён), длинная стена справа (тень)
    end = [(x, y), (x, y - h), (x + ew / 2, y - h - rh), (x + ew, y - h), (x + ew, y)]
    side = [(x + ew, y), (x + ew, y - h), (x + w, y - h * 0.96), (x + w, y + 2)]
    roof_side = [(x + ew / 2, y - h - rh), (x + ew / 2 + lw, y - h * 0.96 - rh * 0.97), (x + w + 10, y - h * 0.96 + 6), (x + ew + 4, y - h + 6)]
    for ring, t0, t1, fam in ((side, 0.55, 0.85, ('ang', 90)), (roof_side, 0.35, 0.75, ('ang', 74)), (end, 0.1, 0.35, ('ang', 90))):
        C.contour(ring, 2, 5, light)
        C.paper([ring])
        bb = bbox([ring])
        C.screen([ring], lambda px, py, t0=t0, t1=t1, bb=bb: lerp(t0, t1, sstep(bb[1], bb[3], py)), fam, sp)
    # стрехи — тень под крышей
    C.line([(x + ew + 4, y - h + 6), (x + w + 10, y - h * 0.96 + 6)], 7, 7)
    C.line([(x - 6, y - h + 4), (x + ew / 2, y - h - rh), (x + ew + 6, y - h + 4)], 5, 5)
    if finials:
        tip = (x + ew / 2, y - h - rh)
        C.line([tip, (tip[0] - ew * 0.14, tip[1] - rh * 0.22), (tip[0] - ew * 0.2, tip[1] - rh * 0.18)], 5, 3)
        C.line([tip, (tip[0] + ew * 0.14, tip[1] - rh * 0.22), (tip[0] + ew * 0.2, tip[1] - rh * 0.18)], 5, 3)
    if door:
        dw = ew * 0.28
        dr = [(x + ew / 2 - dw / 2, y), (x + ew / 2 - dw / 2, y - h * 0.62), (x + ew / 2, y - h * 0.7), (x + ew / 2 + dw / 2, y - h * 0.62), (x + ew / 2 + dw / 2, y)]
        C.ink([dr])
    # опорные столбы снаружи длинной стены
    for i in range(1, 6):
        px = x + ew + lw * i / 6
        C.line([(px, y + 2), (px - 6, y - h * 0.95)], 6, 5)
    return end, side, roof_side

def church(C, x, y, w, h, light=LIGHT, sp=6, tower=True, seed=0):
    """Малая каменная церковь дороманских форм: неф, алтарная часть, башня."""
    nave = [(x, y), (x, y - h), (x + w * 0.62, y - h), (x + w * 0.62, y)]
    roof = [(x - 6, y - h + 2), (x + w * 0.1, y - h - h * 0.55), (x + w * 0.62 + 4, y - h - h * 0.55), (x + w * 0.66, y - h + 2)]
    chancel = [(x + w * 0.62, y), (x + w * 0.62, y - h * 0.75), (x + w, y - h * 0.75), (x + w, y)]
    croof = [(x + w * 0.62, y - h * 0.75 + 2), (x + w * 0.62, y - h * 1.1), (x + w + 4, y - h * 0.75 + 2)]
    parts = [(nave, 0.08, 0.3, ('ang', 0)), (chancel, 0.5, 0.75, ('ang', 0)), (croof, 0.6, 0.9, ('ang', 70)), (roof, 0.35, 0.65, ('ang', 70))]
    if tower:
        tw = w * 0.22
        tx = x - tw * 0.55
        tower_r = [(tx, y), (tx, y - h * 1.75), (tx + tw, y - h * 1.75), (tx + tw, y)]
        troof = [(tx - 4, y - h * 1.75), (tx + tw / 2, y - h * 2.2), (tx + tw + 4, y - h * 1.75)]
        parts = [(tower_r, 0.1, 0.4, ('ang', 0)), (troof, 0.5, 0.8, ('ang', 70))] + parts
    for ring, t0, t1, fam in parts:
        C.contour(ring, 2, 4.5, light)
        C.paper([ring])
        bb = bbox([ring])
        C.screen([ring], lambda px, py, t0=t0, t1=t1, bb=bb: lerp(t0, t1, sstep(bb[0], bb[2], px)), fam, sp)
    # окна полуциркульные
    for i in range(3):
        wx = x + w * (0.12 + 0.18 * i)
        win = [(wx, y - h * 0.35)] + ell(wx + w * 0.03, y - h * 0.6, w * 0.03, w * 0.04, a0=180, a1=360, n=8) + [(wx + w * 0.06, y - h * 0.35)]
        C.ink([win])
    C.ink([[(x + w * 0.66, y), (x + w * 0.66, y - h * 0.4)] + ell(x + w * 0.71, y - h * 0.4, w * 0.05, w * 0.06, a0=180, a1=360, n=8) + [(x + w * 0.76, y)]])
    # крест на щипце
    cx_ = x + w * 0.62 + 2
    C.line([(cx_, y - h - h * 0.55), (cx_, y - h - h * 0.9)], 5, 5)
    C.line([(cx_ - 12, y - h - h * 0.8), (cx_ + 12, y - h - h * 0.8)], 5, 5)

def palisade(C, x0, x1, y, h, light=LIGHT, seed=0, stake=None, gap=None):
    """Частокол: заострённые колья, чёрная тень между кольями."""
    r = random.Random(seed)
    stake = stake or h * 0.13
    x = x0
    rings = []
    while x < x1:
        if gap and gap[0] < x < gap[1]:
            x += stake
            continue
        hh = h * r.uniform(0.9, 1.06)
        top = y - hh
        rings.append([(x, y), (x, top + stake * 0.6), (x + stake / 2, top), (x + stake, top + stake * 0.6), (x + stake, y)])
        x += stake * r.uniform(1.0, 1.08)
    for ring in rings:
        C.contour(ring, 1.5, 3.5, light)
    C.paper(rings)
    C.screen(rings, lambda px, py: 0.15 + 0.7 * ((px - x0) % stake) / stake, ('ang', 90), max(3.5, stake * 0.28))
    segs = [(x0, x1)] if not gap else [(x0, gap[0]), (gap[1], x1)]
    for a, b in segs:
        C.line([(a, y - h * 0.3), (b, y - h * 0.3)], h * 0.035, h * 0.035)
        C.line([(a, y - h * 0.72), (b, y - h * 0.72)], h * 0.035, h * 0.035)

def roman_wall(C, x0, x1, y, h, light=LIGHT, sp=7, merlon=None, seed=0, breach=None, course=None, tone=(0.15, 0.55)):
    """Римская стена: кладка рядами, зубцы; breach=(x, w) — пролом."""
    r = random.Random(seed)
    merlon = merlon or h * 0.16
    top = []
    x = x0
    while x < x1:
        top += [(x, y - h), (x, y - h - merlon), (x + merlon, y - h - merlon), (x + merlon, y - h)]
        x += merlon * 1.9
    ring = [(x0, y)] + top + [(x1, y - h), (x1, y)]
    if breach:
        bx, bw = breach
        ring2 = []
        for p in ring:
            if bx - bw / 2 < p[0] < bx + bw / 2 and p[1] < y - 5:
                d = abs(p[0] - bx) / (bw / 2)
                ring2.append((p[0], max(p[1], y - h * (0.25 + 0.7 * d ** 1.5) + r.uniform(-8, 8))))
            else:
                ring2.append(p)
        ring = ring2
    C.contour(ring, 2, 5, light)
    C.paper([ring])
    C.screen([ring], lambda px, py: lerp(tone[0], tone[1], sstep(y - h, y, py)), ('ang', 0), sp)
    masonry(C, ring, x0, x1, y - h - merlon, y, course or h * 0.12, w=max(1.5, h * 0.012), seed=seed)
    return ring

def tent(C, x, y, w, h, light=LIGHT, sp=6, seed=0, dark=False):
    """Шатёр стоянки: двускатный, со скрещёнными резными досками на торце."""
    ring = [(x - w / 2, y), (x - w * 0.05, y - h), (x + w * 0.05, y - h), (x + w / 2, y)]
    side = [(x + w * 0.05, y - h), (x + w * 0.9, y - h * 0.93), (x + w * 1.2, y + 2), (x + w / 2, y)]
    for rg, t in ((side, 0.75), (ring, 0.2 if not dark else 0.6)):
        C.contour(rg, 1.5, 3.5, light)
        C.paper([rg])
        C.screen([rg], lambda px, py, t=t: t, ('ang', 90 if rg is ring else 60), sp)
    C.ink([[(x - w * 0.12, y), (x, y - h * 0.55), (x + w * 0.12, y)]])
    tip = (x, y - h)
    C.line([tip, (tip[0] - w * 0.18, tip[1] - h * 0.2)], 4, 2.5)
    C.line([tip, (tip[0] + w * 0.18, tip[1] - h * 0.2)], 4, 2.5)

# ───────────────────────── рамка доски ─────────────────────────

def block_frame(C, w=None, h=None, outer=14, inner=4, gap=6, seed=0):
    """Край доски: чёрная рамка с неровным краем и тонкой внутренней линией."""
    w = w or C.w; h = h or C.h
    o = [rough(rect(0, 0, w, h), 0.0, 40, seed)]
    inner_r = rough(rect(outer, outer, w - 2 * outer, h - 2 * outer), 1.2, 30, seed + 1)
    # рамка = внешний прямоугольник минус внутренний: рисуем четырьмя полосами
    C.ink([rect(-4, -4, w + 8, outer + 4), rect(-4, h - outer, w + 8, outer + 4), rect(-4, -4, outer + 4, h + 8), rect(w - outer, -4, outer + 4, h + 8)])
    C.contour(rect(outer + gap, outer + gap, w - 2 * (outer + gap), h - 2 * (outer + gap)), inner, inner, LIGHT, wob=0.4)

# ───────────────────────── лента, волны, скала ─────────────────────────

def banner_ribbon(C, x0, x1, y, h, light=LIGHT, sag=0.18, sp=6, tails=True):
    """Лента-свиток под надпись: средняя часть светлая (текст кладётся HTML),
    концы загнуты назад и раздвоены «ласточкиным хвостом»."""
    w = x1 - x0
    def mid(t):
        return y + math.sin(math.pi * t) * h * sag
    top = [(x0 + w * t, mid(t) - h / 2) for t in [k / 24 for k in range(25)]]
    bot = [(x0 + w * t, mid(t) + h / 2) for t in [k / 24 for k in range(25)]][::-1]
    body = top + bot
    if tails:
        for s in (-1, 1):
            ex = x0 if s < 0 else x1
            ey = mid(0 if s < 0 else 1)
            back = [(ex - s * h * 0.3, ey - h / 2 + h * 0.3), (ex + s * h * 0.9, ey - h / 2 + h * 0.42), (ex + s * h * 1.55, ey - h / 2 + h * 0.3),
                    (ex + s * h * 1.15, ey + h * 0.35), (ex + s * h * 1.6, ey + h * 0.95), (ex + s * h * 0.3, ey + h * 0.92), (ex - s * h * 0.3, ey + h / 2 + h * 0.3)]
            C.contour(back, 2, 4.5, light)
            C.paper([back])
            C.screen([back], lambda px, py: 0.35, ('ang', 70 if s < 0 else 110), sp)
            fold = [(ex, ey + h / 2), (ex - s * h * 0.3, ey + h / 2 + h * 0.3), (ex - s * h * 0.3, ey - h / 2 + h * 0.3), (ex, ey - h / 2)]
            C.ink([fold])
    C.contour(body, 2.5, 5, light)
    C.paper([body])
    C.screen([body], lambda px, py: 0.55 * sstep(0.82, 1.0, abs(px - (x0 + x1) / 2) / (w / 2)) + 0.25 * sstep(0.3, 1.0, (py - mid((px - x0) / w) + h / 2) / h) * 0.0,
             ('ang', 90), sp)
    C.line([(x0 + w * t, mid(t) - h / 2 + h * 0.13) for t in [k / 24 for k in range(2, 23)]], 1.6, 1.6)
    C.line([(x0 + w * t, mid(t) + h / 2 - h * 0.13) for t in [k / 24 for k in range(2, 23)]], 1.6, 1.6)
    return body

def waves(C, y0, y1, x0=0, x1=None, rows=6, seed=0, crest=True, dark=0.85, sp=10):
    """Бурное море ксилографа: тёмная вода штрихом по валам и белые
    вырезанные гребни с завитком; к зрителю валы крупнее и чернее."""
    x1 = C.w if x1 is None else x1
    r = random.Random(seed)
    C.paper([rect(x0, y0, x1 - x0, y1 - y0)])
    crests = []
    ys = [lerp(y0, y1, ((i + 0.35) / rows) ** 1.1) for i in range(rows)]
    for i, yy in enumerate(ys):
        t = (i + 0.5) / rows
        ww = lerp(90, 300, t ** 1.1)
        hh = ww * 0.2
        x = x0 - r.uniform(0.2, 0.8) * ww
        while x < x1 + ww:
            w_ = ww * r.uniform(0.8, 1.2)
            crests.append((x, yy + r.uniform(-hh * 0.2, hh * 0.2), w_, hh, t))
            x += w_ * r.uniform(0.95, 1.25)
    def swell(px, py):
        # высота над ближайшим гребнем: светлее на гребне, темнее в ложбине
        best = 1.0
        for (x, yy, w_, hh, t) in crests:
            if x <= px <= x + w_ and yy - hh * 1.2 <= py <= yy + hh * 2.2:
                u = (px - x) / w_
                ytop = yy - math.sin(math.pi * u) * hh
                if py >= ytop:
                    best = min(best, sstep(0, hh * 1.6, py - ytop))
        return best
    C.screen([rect(x0, y0, x1 - x0, y1 - y0)], lambda px, py: clamp(lerp(0.35, dark, sstep(y0, y1, py)) * (0.25 + 0.75 * swell(px, py))),
             ('ang', 0), sp, wob=1.2, step=8)
    for (x, yy, w_, hh, t) in crests:
        th = lerp(3.0, 13.0, t)
        top = [(x + w_ * u, yy - math.sin(math.pi * u) * hh) for u in [k / 10 for k in range(11)]]
        C.line(top[1:-1], th * 0.2, th * 0.2, 'p', wf=lambda u, th=th: th * (0.15 + 0.85 * math.sin(math.pi * u)))
        if crest and t > 0.25:
            cx, cy = x + w_ * 0.62, yy - hh * 0.95
            crl = [(cx - w_ * 0.12, cy - hh * 0.05)] + [(cx + math.cos(a) * hh * 0.4, cy + hh * 0.42 + math.sin(a) * hh * 0.4) for a in [math.radians(-100 + 48 * k) for k in range(7)]]
            C.line(crl, th * 0.9, th * 0.25, 'p')

def crag(C, ring, light=LIGHT, sp=8, base=0.1, dark=0.95, seed=0, strata=True):
    """Скала: светлая грань к свету, тёмная от света, трещины."""
    r = random.Random(seed)
    sd = _shadow_dir(light)
    bb = bbox([ring])
    cx = (bb[0] + bb[2]) / 2
    C.contour(ring, 2.5, 6, light)
    C.paper([ring])
    def tone(px, py):
        u = (px - cx) / ((bb[2] - bb[0]) / 2 + 1) * (1 if sd[0] > 0 else -1)
        v = (py - bb[1]) / (bb[3] - bb[1] + 1)
        return clamp(base + (dark - base) * (0.6 * sstep(-0.6, 0.8, u) + 0.4 * v) + 0.12 * math.sin(py * 0.05 + px * 0.01))
    C.screen([ring], tone, ('ang', 78), sp, wob=1.0)
    if strata:
        reg = Region([ring])
        for i in range(int((bb[3] - bb[1]) / 40)):
            yy = bb[1] + 30 + i * 40 + r.uniform(-8, 8)
            xs = r.uniform(bb[0], bb[2]); L = r.uniform(40, 140)
            pts = [p for p in densify([(xs, yy), (xs + L, yy + r.uniform(-15, 15))], 8) if reg.inside(p)]
            if len(pts) > 2:
                C.line(pts, 3.5, 0.5)


def throne(C, x, y, w, h, f=1, light=LIGHT, sp=6):
    """Престол-скамья с резными звериными головами на столбах («дарственный престол»).
    (x, y) — середина сиденья у пола; f — куда смотрит сидящий."""
    back_x = x - f * w * 0.45
    post_b = [(back_x - 14, y), (back_x - 14, y - h), (back_x + 14, y - h), (back_x + 14, y)]
    post_f = [(x + f * w * 0.42 - 12, y), (x + f * w * 0.42 - 12, y - h * 0.48), (x + f * w * 0.42 + 12, y - h * 0.48), (x + f * w * 0.42 + 12, y)]
    seat = [(x - w / 2, y - h * 0.3), (x + w / 2, y - h * 0.3), (x + w / 2, y - h * 0.38), (x - w / 2, y - h * 0.38)]
    front = [(x - w / 2, y), (x - w / 2, y - h * 0.3), (x + w / 2, y - h * 0.3), (x + w / 2, y)]
    for ring, t in ((post_b, 0.6), (front, 0.45), (seat, 0.2), (post_f, 0.5)):
        C.contour(ring, 2, 5, light); C.paper([ring])
        C.screen([ring], lambda px, py, t=t: t, ('ang', 90 if ring is not seat else 0), sp)
    # резьба на передней доске: плетёнка-кольца
    for k in range(4):
        cx = x - w / 2 + w * (k + 0.5) / 4
        C.contour(ell(cx, y - h * 0.15, w * 0.08, h * 0.08), 2.5, 2.5, light)
    # звериные головы — завиток с глазом
    for px_, top in ((back_x, y - h), (x + f * w * 0.42, y - h * 0.48)):
        head = smooth([(px_ - 16, top + 4), (px_ - 14, top - 30), (px_ + f * 10, top - 46), (px_ + f * 44, top - 38), (px_ + f * 50, top - 22),
                       (px_ + f * 24, top - 18), (px_ + f * 14, top - 2), (px_ + 16, top + 4)], True, 4)
        C.contour(head, 2, 4, light); C.paper([head])
        C.screen([head], lambda px, py: 0.55, ('ang', 60), 5)
        C.dots([(px_ + f * 18, top - 32)], 5, 'k')
        C.line([(px_ + f * 30, top - 25), (px_ + f * 48, top - 26)], 3, 2)
