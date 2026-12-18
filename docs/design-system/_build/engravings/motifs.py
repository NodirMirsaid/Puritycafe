"""Библиотека мотивов для гравюр: небо, вода, земля, деревья, корабли,
фигуры, строения. Все мотивы рисуются через API Plate из engrave.py и
верны эпохе 867 г. (см. 06 §13.5): без рогатых шлемов, лат, гербов,
готики; корабли — клинкерные, с симметричными штевнями."""
import math, random
from engrave import (Plate, smooth, ell, rect, ribbon, tf, bbox, lerp, clamp, dist, resample,
                     wobble, jitter, densify)

# ───────────────────────── небо, облака, свет ─────────────────────────

def sky(P, y1, top=0.5, bottom=0.06, y0=0, x0=0, x1=None, ang=0, bow=0, layers=2, extra=None):
    x1 = P.w if x1 is None else x1
    def tone(x, y):
        t = lerp(top, bottom, clamp((y - y0) / max(y1 - y0, 1)) ** 0.8)
        return t + (extra(x, y) if extra else 0)
    return P.shape(rect(x0 - 6, y0 - 6, x1 - x0 + 12, y1 - y0 + 6), tone=tone, hatch=('angle', ang, bow),
                   relief=0, outline=0, layers=layers, gap=0)

def cloud_poly(cx, cy, w, h, seed=0, flat=0.28, lumps=7):
    """Кучевое облако: объединение кругов, подошва — пологая дуга."""
    r = random.Random(seed)
    circles = []
    for i in range(lumps):
        t = (i + 0.5) / lumps
        hump = math.sin(math.pi * t) ** 0.8
        rr = h * (0.22 + 0.55 * hump * r.uniform(0.6, 1.25))
        circles.append((cx - w / 2 + w * t + r.uniform(-w, w) * 0.04, cy + h * 0.3 - rr * 0.9 + r.uniform(-h, h) * 0.06, rr))
    # верхние клубы
    for i in range(max(2, lumps // 3)):
        t = r.uniform(0.3, 0.7)
        rr = h * r.uniform(0.25, 0.42)
        circles.append((cx - w / 2 + w * t, cy - h * r.uniform(0.15, 0.4), rr))
    pts = []
    n = 140
    for i in range(n):
        a = 2 * math.pi * i / n
        dx, dy = math.cos(a), math.sin(a)
        best = 0
        for (ox, oy, rr) in circles:
            fx, fy = cx - ox, cy - oy
            b = fx * dx + fy * dy
            c = fx * fx + fy * fy - rr * rr
            disc = b * b - c
            if disc >= 0:
                best = max(best, -b + math.sqrt(disc))
        px, py = cx + dx * best, cy + dy * best
        base = cy + h * flat + h * 0.06 * math.cos((px - cx) / max(w, 1) * 3.1) - h * 0.1 * ((px - cx) / max(w, 1) * 2) ** 2
        py = min(py, base)
        pts.append((px, py))
    return pts

def cloud(P, cx, cy, w, h, seed=0, tone=0.1, relief=0.45, outline=0.35, lumps=8, flat=0.34, depth=0.0):
    poly = cloud_poly(cx, cy, w, h, seed, flat, lumps)
    def tn(x, y):
        return tone + 0.35 * clamp((y - (cy - h * 0.3)) / (h * 0.8))
    return P.shape(poly, tone=tn, hatch=('angle', -4, h * 0.08), relief=relief, outline=outline, layers=2,
                   lit=(cx - w * 0.25, cy - h * 0.6), depth=depth, halo=3)

def rays(P, cx, cy, y1, x0=0, x1=None, tone=0.32, every=3.0, band=2, r0=90, r1=900):
    """Лучи низкого солнца — радиальная штриховка полосами, гаснущая к краю."""
    x1 = P.w if x1 is None else x1
    def tn(x, y):
        d = math.hypot(x - cx, y - cy)
        if d < r0:
            return 0
        a = math.degrees(math.atan2(y - cy, x - cx)) + 360
        k = int(a / every) % band
        return (tone * (1 - clamp((d - r0) / (r1 - r0)))) + 0.12 if k == 0 else 0
    return P.shape(rect(x0, 0, x1 - x0, y1), tone=tn, hatch=('radial', cx, cy, every / 4), relief=0, outline=0,
                   layers=1, occlude=False)

def birds(P, pts, s=10):
    for i, (x, y) in enumerate(pts):
        k = s * (0.7 + 0.3 * ((i * 37) % 10) / 10)
        P.stroke(smooth([(x - k, y - k * 0.3), (x - k * 0.45, y - k * 0.55), (x, y)], False, 4) +
                 smooth([(x, y), (x + k * 0.45, y - k * 0.6), (x + k, y - k * 0.2)], False, 4)[1:], 0.55, 0.45)

# ───────────────────────── вода и земля ─────────────────────────

def water(P, y0, y1, x0=0, x1=None, top=0.18, bot=0.42, refl=(), amp=1.6, wl=90, seed=3, spacing=None):
    """Горизонтальная рябь; refl — [(x0, x1, y, сила)] тёмные отражения."""
    x1 = P.w if x1 is None else x1
    r = random.Random(seed)
    streak = {}
    def tone(x, y):
        t = lerp(top, bot, clamp((y - y0) / max(y1 - y0, 1)))
        for (a, b, yy, k) in refl:
            if a <= x <= b and y >= yy:
                fall = clamp(1 - (y - yy) / (k[1] if isinstance(k, tuple) else 160))
                kk = k[0] if isinstance(k, tuple) else k
                br = 0.5 + 0.5 * math.sin(x * 0.11 + y * 0.03)
                t += kk * fall * (0.55 + 0.45 * br)
        # разрывы ряби — блики
        t -= 0.22 * max(0, math.sin(x / 37 + math.sin(y / 13) * 2.4 + y / 5.0))
        return t
    return P.shape(rect(x0 - 4, y0, x1 - x0 + 8, y1 - y0), tone=tone, hatch=('wave', amp, wl), relief=0,
                   outline=0, layers=2, seed=seed, gap=0, cross=-4, spacing=spacing)

def ground(P, top, y1, tone=0.3, relief=0.2, hatch=None, outline=1.0, depth=0.0, rough=(0.04, 30), layers=3, **kw):
    """Земля под линией top (ломаная слева направо) до y1."""
    poly = list(top) + [(top[-1][0], y1), (top[0][0], y1)]
    h = hatch or ('follow', resample(top, 20), None)
    return P.shape(poly, tone=tone, hatch=h, relief=relief, outline=outline, depth=depth, rough=rough,
                   layers=layers, **kw)

def grass(P, x0, x1, y, n=30, h=24, seed=1, w=0.5, depth=0.0):
    r = random.Random(seed)
    for _ in range(n):
        x = r.uniform(x0, x1); yy = y + r.uniform(-4, 6); hh = h * r.uniform(0.5, 1.2)
        for k in range(r.randint(2, 4)):
            lean = r.uniform(-0.6, 0.6)
            P.stroke(smooth([(x + k * 3, yy), (x + k * 3 + lean * hh * 0.3, yy - hh * 0.6), (x + k * 3 + lean * hh, yy - hh)], False, 4),
                     w, w * 0.4, depth=depth)

def reeds(P, x0, x1, y, n=20, h=60, seed=2, depth=0.0):
    r = random.Random(seed)
    for _ in range(n):
        x = r.uniform(x0, x1); hh = h * r.uniform(0.6, 1.2); lean = r.uniform(-0.25, 0.35)
        P.stroke(smooth([(x, y), (x + lean * hh * 0.4, y - hh * 0.6), (x + lean * hh, y - hh)], False, 5), 0.7, 0.3, depth=depth)
        if r.random() < 0.4:
            tx, ty = x + lean * hh, y - hh
            P.shape(ell(tx - lean * 6, ty + 10, 3.5, 11, math.degrees(math.atan2(1, lean)) - 90, 14), tone=0.75, hatch=('angle', 90, 0), outline=0.5, relief=0, depth=depth)

# ───────────────────────── деревья ─────────────────────────

def bare_tree(P, x, y, h, seed=0, lean=0.0, spread=1.0, depth=0.0, w=None):
    """Голое зимнее дерево — ветвление сужающимися штрихами."""
    r = random.Random(seed)
    w = w or h * 0.06
    trunk = [(x, y), (x + lean * h * 0.2, y - h * 0.35), (x + lean * h * 0.35, y - h * 0.6)]
    tr = ribbon(smooth(trunk, False, 5), w, w * 0.45)
    P.shape(tr, tone=0.5, hatch=('angle', 80, 0), relief=0.35, outline=1.0, depth=depth)
    def branch(px, py, ang, ln, wd, lvl):
        if lvl == 0 or ln < 8:
            return
        ex = px + math.cos(math.radians(ang)) * ln; ey = py + math.sin(math.radians(ang)) * ln
        mx = (px + ex) / 2 + r.uniform(-ln, ln) * 0.12; my = (py + ey) / 2 + r.uniform(-ln, ln) * 0.12
        P.stroke(smooth([(px, py), (mx, my), (ex, ey)], False, 4), wd, wd * 0.55, depth=depth)
        for k in range(r.choice((2, 2, 3))):
            branch(ex, ey, ang + r.uniform(-38, 38) * spread, ln * r.uniform(0.55, 0.78), wd * 0.62, lvl - 1)
    top = trunk[-1]
    for k in range(r.randint(3, 4)):
        branch(top[0], top[1], -90 + r.uniform(-55, 55) * spread, h * r.uniform(0.25, 0.4), max(0.6, w / P.ow[0] * 0.5), 4)

def leafy_tree(P, x, y, h, seed=0, depth=0.0, tone=0.35):
    r = random.Random(seed)
    w = h * 0.07
    tr = ribbon([(x, y), (x + 2, y - h * 0.45)], w, w * 0.6)
    crown = cloud_poly(x, y - h * 0.6, h * 1.05, h * 0.5, seed, flat=0.45, lumps=9)
    P.shape(tr, tone=0.55, hatch=('angle', 85, 0), relief=0.3, depth=depth)
    P.shape(crown, tone=tone, hatch=('angle', 35, h * 0.04), relief=0.5, depth=depth, outline=0.8, cross=-20,
            lit=(x - h * 0.2, y - h * 0.9), rough=(0.22, 6), stipple=0.4)

def thorn_tree(P, x, y, h, seed=4, depth=0.0, lean=-1):
    """Одинокий низкий терновник (Эшдаун, Ассер): узловатый, склонённый ветром."""
    r = random.Random(seed)
    L = lean
    trunk = smooth([(x, y), (x + L * h * 0.06, y - h * 0.18), (x - L * h * 0.02, y - h * 0.34), (x + L * h * 0.12, y - h * 0.5)], False, 5)
    P.shape(ribbon(trunk, h * 0.1, h * 0.045), tone=0.6, hatch=('angle', 75, 0), relief=0.3, depth=depth, rough=(0.1, 5))
    trunk2 = smooth([(x + h * 0.02, y - h * 0.15), (x - L * h * 0.12, y - h * 0.3), (x - L * h * 0.2, y - h * 0.42)], False, 5)
    P.shape(ribbon(trunk2, h * 0.05, h * 0.025), tone=0.6, hatch=('angle', 60, 0), relief=0.3, depth=depth)
    clumps = [(x + L * h * 0.2, y - h * 0.58, h * 0.55, h * 0.2), (x - L * h * 0.18, y - h * 0.5, h * 0.42, h * 0.17),
              (x + L * h * 0.48, y - h * 0.5, h * 0.38, h * 0.14), (x + L * h * 0.02, y - h * 0.7, h * 0.42, h * 0.16)]
    for i, (cx, cy, w, hh) in enumerate(clumps):
        poly = cloud_poly(cx, cy, w, hh, seed + i, flat=0.5, lumps=7)
        poly = jitter(poly, h * 0.012, seed + i)
        P.shape(poly, tone=0.48, hatch=('angle', 25, h * 0.02), relief=0.4, depth=depth, rough=(0.2, 5), cross=-30,
                lit=(cx - w * 0.3, cy - hh * 0.8), stipple=0.5, outline=0.8)
    for k in range(16):
        cx, cy, w, hh = clumps[k % 4]
        sx, sy = cx + r.uniform(-0.45, 0.45) * w, cy + r.uniform(-0.2, 0.3) * hh
        a = r.uniform(-160, -20); ln = h * r.uniform(0.06, 0.13)
        P.stroke([(sx, sy), (sx + math.cos(math.radians(a)) * ln, sy + math.sin(math.radians(a)) * ln)], 0.6, 0.3, depth=depth)

# ───────────────────────── корабль ─────────────────────────

def ship(P, x, y, L, d=1, tilt=0.0, shields=True, mast='furled', depth=0.0, seed=0, stem='curl', crew=0,
         oars=False, sail_tone=0.25, wash=None):
    """Корабль эпохи викингов сбоку. (x, y) — середина ватерлинии, L — длина,
    d=1 — нос вправо. Клинкерная обшивка, симметричные штевни, одна мачта.
    Рулевое весло — у правого борта в корме."""
    r = random.Random(seed)
    def T(pts):
        return tf([(px * d, py) for px, py in pts], x, y, rot=tilt * d)
    top = [(-0.455, -0.150), (-0.40, -0.098), (-0.30, -0.076), (-0.15, -0.066), (0, -0.064), (0.15, -0.066), (0.30, -0.076), (0.40, -0.098), (0.455, -0.150)]
    bot = [(0.455, -0.150), (0.475, -0.10), (0.46, -0.035), (0.39, 0.012), (0.2, 0.030), (0, 0.034), (-0.2, 0.030), (-0.39, 0.012), (-0.46, -0.035), (-0.475, -0.10)]
    sc = lambda pts: [(px * L, py * L) for px, py in pts]
    topS = smooth(sc(top), False, 8)
    botS = smooth(sc(bot), False, 8)
    hull = T(topS + botS[1:])
    # рулевое весло (правый борт): видно целиком, если нос смотрит влево
    so = [(-0.40 * L, -0.12 * L), (-0.43 * L, 0.05 * L)]
    blade = [(-0.425 * L, -0.01 * L), (-0.405 * L, 0.0), (-0.41 * L, 0.06 * L), (-0.445 * L, 0.06 * L)]
    if d == 1:
        P.shape(T(blade), tone=0.55, hatch=('angle', 80, 0), relief=0.2, depth=depth)
        P.stroke(T(so), 1.6, 1.4, depth=depth)
    # мачта и рей до корпуса (мачта стоит в корпусе)
    mx = 0.02 * L
    if mast and mast != 'lowered':
        mtop = (mx, -0.42 * L) if mast == 'sail' else (mx, -0.36 * L)
        P.shape(T(ribbon([(mx, -0.05 * L), mtop], 0.012 * L, 0.008 * L)), tone=0.4, hatch=('angle', 85, 0), relief=0.3, depth=depth, outline=0.9)
        # снасти
        P.stroke(T([mtop, (0.44 * L, -0.16 * L)]), 0.5, depth=depth)
        P.stroke(T([mtop, (-0.44 * L, -0.16 * L)]), 0.5, depth=depth)
        P.stroke(T([(mtop[0], mtop[1] + 0.02 * L), (0.25 * L, -0.08 * L)]), 0.45, depth=depth)
        P.stroke(T([(mtop[0], mtop[1] + 0.02 * L), (-0.25 * L, -0.08 * L)]), 0.45, depth=depth)
        if mast == 'sail':
            yard_y = -0.38 * L; sw = 0.215 * L; sh = 0.25 * L
            sail = [(mx - sw, yard_y), (mx + sw, yard_y), (mx + sw * 1.07, yard_y + sh * 0.5), (mx + sw * 1.05, yard_y + sh),
                    (mx + sw * 0.5, yard_y + sh * 1.07), (mx, yard_y + sh * 1.1), (mx - sw * 0.5, yard_y + sh * 1.07), (mx - sw * 1.05, yard_y + sh),
                    (mx - sw * 1.07, yard_y + sh * 0.5)]
            sail = smooth(sail, True, 6)
            # штрих — дугами по пузу паруса (полотнище выгнуто ветром)
            g = [(mx - sw * 1.1, yard_y + sh * 0.02), (mx, yard_y + sh * 0.16), (mx + sw * 1.1, yard_y + sh * 0.02)]
            P.shape(T(sail), tone=sail_tone, hatch=('follow', T(smooth(g, False, 5)), None), cross=-30, relief=0.35, depth=depth,
                    lit=T([(mx - sw * 0.5, yard_y + sh * 0.4)])[0])
            # швы полотнищ — вертикали, слегка расходящиеся книзу
            for kk in (-0.5, 0.0, 0.5):
                P.stroke(T(smooth([(mx + sw * kk, yard_y + 4), (mx + sw * kk * 1.05, yard_y + sh * 0.5), (mx + sw * kk * 1.02, yard_y + sh * (1.08 - abs(kk) * 0.04))], False, 5)), 0.45, depth=depth)
            # шкоты от нижних углов к бортам
            for sg in (-1, 1):
                P.stroke(T([(mx + sg * sw * 1.05, yard_y + sh), (mx + sg * 0.3 * L, -0.075 * L)]), 0.45, depth=depth)
            if wash:
                P.wash(T(sail), wash, 0.3, seed)
            P.shape(T(ribbon([(mx - sw * 1.08, yard_y), (mx + sw * 1.08, yard_y)], 0.012 * L)), tone=0.45, hatch=('angle', 0, 0), relief=0.2, depth=depth, outline=0.9)
        elif mast == 'furled':
            yard_y = -0.31 * L; sw = 0.17 * L
            furl = smooth([(mx - sw, yard_y - 0.004 * L), (mx, yard_y - 0.01 * L), (mx + sw, yard_y - 0.004 * L), (mx + sw * 1.03, yard_y + 0.006 * L),
                           (mx + sw * 0.5, yard_y + 0.018 * L), (mx, yard_y + 0.014 * L), (mx - sw * 0.5, yard_y + 0.018 * L), (mx - sw * 1.03, yard_y + 0.006 * L)], True, 5)
            P.shape(T(furl), tone=0.3, hatch=('angle', 70, 0), relief=0.5, depth=depth, rough=(0.1, 6))
            for k in range(6):
                xx = mx - sw * 0.85 + k * sw * 0.34
                P.stroke(T([(xx, yard_y - 0.009 * L), (xx + 0.004 * L, yard_y + 0.016 * L)]), 0.55, depth=depth)
    # экипаж за бортом — головы и древки
    for k in range(crew):
        cx = lerp(-0.3, 0.3, (k + 0.5) / crew) * L + r.uniform(-0.02, 0.02) * L
        hy = -0.085 * L - r.uniform(0.0, 0.01) * L
        hr = 0.016 * L
        sa, sb = r.uniform(-0.03, 0.03), r.uniform(-0.08, 0.08)
        if mast != 'sail':   # под парусом копья не торчат сквозь полотнище
            P.stroke(T([(cx + sa * L, -0.07 * L), (cx + sb * L, -0.26 * L)]), 0.7, depth=depth)
        P.shape(T(ell(cx, hy - hr * 0.2, hr * 1.1, hr * 0.85)), tone=0.35, hatch=('angle', 60, 0), relief=0.4, depth=depth, outline=0.8)
        P.shape(T(ell(cx, hy - hr * 0.9, hr * 1.25, hr * 0.95, 0, 20, 180, 360)), tone=0.6, hatch=('angle', 80, 0), relief=0.3, depth=depth, outline=0.8)
    # корпус: штрих вдоль ширстрека, тень нахлёста под каждым поясом
    nstr = 6
    def strake_frac(px, py):
        # доля высоты между ширстреком и килем в локальной системе
        lx = px / L
        tp = _interp(top, lx * d if True else lx) * L
        bt = _interp_b(bot, lx) * L
        return clamp((py - tp) / max(bt - tp, 1e-3))
    def htone(X, Y):
        # обратно в локальные координаты
        lx, ly = _untf(X, Y, x, y, tilt * d)
        lx *= d
        tp = _interp(top, lx / L) * L; bt = _interp_b(bot, lx / L) * L
        f = clamp((ly - tp) / max(bt - tp, 1e-3))
        band = (f * nstr) % 1.0
        return 0.24 + 0.52 * f + (0.24 if band < 0.3 else 0)
    P.shape(hull, tone=htone, hatch=('follow', T(smooth(sc([(-0.46, -0.11), (-0.3, -0.05), (0, -0.035), (0.3, -0.05), (0.46, -0.11)]), False, 6)), None),
            relief=0.15, outline=1.2, depth=depth, cross=None, seed=seed)
    for k in range(1, nstr):
        f = k / nstr
        pts = []
        for i in range(41):
            lx = lerp(-0.455, 0.455, i / 40)
            tp = _interp(top, lx); bt = _interp_b(bot, lx)
            pts.append((lx * L, lerp(tp, bt, f) * L))
        P.stroke(T(pts), 0.6, depth=depth)
    if mast == 'lowered':
        # мачта и рей со свёрнутым парусом уложены на подпорки вдоль корабля
        by = -0.118 * L
        for cxk in (-0.26, 0.0, 0.24):
            tpk = _interp(top, cxk)
            P.stroke(T([(cxk * L, tpk * L + 0.01 * L), (cxk * L, by)]), 1.1, depth=depth)
            P.stroke(T([(cxk * L - 0.02 * L, by - 0.004 * L), (cxk * L + 0.02 * L, by - 0.004 * L)]), 1.1, depth=depth)
        bundle = smooth([(-0.33 * L, by - 0.004 * L), (0.0, by - 0.018 * L), (0.3 * L, by - 0.008 * L), (0.31 * L, by + 0.0),
                         (0.0, by - 0.001 * L), (-0.325 * L, by + 0.004 * L)], True, 6)
        P.shape(T(bundle), tone=0.3, hatch=('angle', 75, 0), relief=0.5, depth=depth, rough=(0.1, 6))
        for k in range(9):
            xx = lerp(-0.3, 0.3, k / 8) * L
            P.stroke(T([(xx, by - 0.018 * L), (xx + 0.004 * L, by + 0.001 * L)]), 0.5, depth=depth)
    # штевни — завиток
    for side in (1, -1):
        base = (0.455 * side, -0.150)
        if stem == 'curl':
            sp = [(0.455, -0.150), (0.478, -0.19), (0.49, -0.235), (0.485, -0.27), (0.465, -0.285), (0.445, -0.275), (0.442, -0.255), (0.455, -0.245), (0.466, -0.255)]
        else:
            sp = [(0.455, -0.150), (0.475, -0.19), (0.488, -0.235), (0.492, -0.262)]
        sp = [(px * side * L, py * L) for px, py in sp]
        sp = smooth(sp, False, 6)
        P.shape(T(ribbon(sp, 0.026 * L, 0.008 * L)), tone=0.4, hatch=('angle', 60, 0), relief=0.35, outline=1.0, depth=depth)
        if stem == 'beast' and side == 1:
            hx, hy = 0.492 * L, -0.27 * L
            head = [(hx - 0.01 * L, hy + 0.01 * L), (hx + 0.005 * L, hy - 0.012 * L), (hx + 0.032 * L, hy - 0.006 * L), (hx + 0.03 * L, hy + 0.004 * L), (hx + 0.008 * L, hy + 0.012 * L)]
            P.shape(T(smooth(head, True, 4)), tone=0.45, hatch=('angle', 40, 0), relief=0.3, outline=1.0, depth=depth)
    # щиты по борту — только на стоянке
    if shields:
        n = int(L / (0.052 * L)) - 4
        for k in range(n):
            lx = lerp(-0.33, 0.33, k / max(n - 1, 1))
            tp = _interp(top, lx)
            cx, cy = lx * L, (tp + 0.012) * L
            rr = 0.026 * L
            tone = 0.15 if k % 2 == 0 else 0.5
            P.shape(T(ell(cx, cy, rr, rr, 0, 28)), tone=tone, hatch=('arcs', cx - rr * 0.45 * d, cy - rr * 0.5, 1.0), relief=0.35, outline=1.0, depth=depth)
            P.shape(T(ell(cx, cy, rr * 0.28)), tone=0.6, hatch=('angle', 45, 0), relief=0.4, outline=0.8, depth=depth)
    else:
        for k in range(12):
            lx = lerp(-0.33, 0.33, k / 11)
            tp = _interp(top, lx)
            P.dots(T([(lx * L, (tp + 0.014) * L)]), 1.6, layer=0)
    if oars:
        for k in range(10):
            lx = lerp(-0.3, 0.3, k / 9)
            tp = _interp(top, lx)
            P.stroke(T([(lx * L, (tp + 0.012) * L), (lx * L - 0.06 * L, 0.06 * L)]), 0.8, 0.6, depth=depth)
    if d == -1:
        P.shape(T(blade), tone=0.55, hatch=('angle', 80, 0), relief=0.2, depth=depth)
        P.stroke(T(so), 1.6, 1.4, depth=depth)
    return hull

def _interp(curve, lx):
    """y ширстрека в точке lx (локально, доли длины)."""
    pts = sorted(curve)
    if lx <= pts[0][0]:
        return pts[0][1]
    for (a, b) in zip(pts, pts[1:]):
        if a[0] <= lx <= b[0]:
            t = (lx - a[0]) / (b[0] - a[0] or 1)
            # сглаженная интерполяция
            t = t * t * (3 - 2 * t) * 0.35 + t * 0.65
            return lerp(a[1], b[1], t)
    return pts[-1][1]

def _interp_b(curve, lx):
    pts = sorted([p for p in curve if abs(p[0]) <= 0.465] + [(-0.465, -0.07), (0.465, -0.07)])
    return _interp(pts, lx)

def _untf(X, Y, x, y, rot):
    c, s = math.cos(math.radians(-rot)), math.sin(math.radians(-rot))
    dx, dy = X - x, Y - y
    return dx * c - dy * s, dx * s + dy * c

# ───────────────────────── фигуры ─────────────────────────

def figure(P, x, y, H, f=1, helm=None, shield=None, spear=None, cloak=True, mail=False, robe=False, crown=False,
           staff=None, beard=True, depth=0.0, tone=0.32, stride=0.6, arm_f=(-20, 40), arm_b=(10, 30), seed=0,
           hood=False, tonsure=False, hair=True, seated=False, kneel=False, shield_tone=None, sword=False,
           wash=None, cloak_wash=None, lean=0.0, axe=False, horn=False, lyre=False, hold=None, bow_head=0.0, brooch=False, moustache=False):
    """Фигура в рост (x, y — между ступнями, H — рост). f=1 — смотрит вправо.
    arm_f / arm_b — (плечо°, локоть°) передней и задней руки: 0 — вниз, + — вперёд.
    helm: None | 'cone' | 'round'. shield: None | 'front' | 'side' | 'back'.
    spear: угол древка в градусах от вертикали вперёд или None."""
    r = random.Random(seed)
    U = lambda px, py: (x + px * H * f + lean * H * (-py) * f, y + py * H)
    UL = lambda pts: [U(px, py) for px, py in pts]
    dp = depth
    hip_y = -0.47
    if seated:
        hip_y = -0.30
    # голова
    hx, hy = 0.012, -0.895 + (0.27 if seated else 0) + (0.2 if kneel else 0)
    hx += bow_head * 0.04
    sh_y = hy + 0.10
    hem = -0.05 if robe else -0.28
    if seated:
        hem = -0.05
    if kneel:
        hem = -0.08
    # задняя рука
    def arm(sh, a1, a2, front):
        ux, uy = math.sin(math.radians(a1)) * 0.17, math.cos(math.radians(a1)) * 0.17
        el = (sh[0] + ux, sh[1] + uy)
        fx, fy = math.sin(math.radians(a2)) * 0.16, math.cos(math.radians(a2)) * 0.16
        hd = (el[0] + fx, el[1] + fy)
        pts = UL(smooth([sh, el, hd], False, 5))
        return pts, U(*hd)
    shb = (-0.035, sh_y + 0.02)
    shf = (0.04, sh_y + 0.02)
    back_arm, hand_b = arm(shb, *arm_b, False)
    front_arm, hand_f = arm(shf, *arm_f, True)
    if shield == 'back':
        sc = U(-0.1, -0.62 + (0.27 if seated else 0))
        P.shape(ell(sc[0], sc[1], 0.06 * H, 0.2 * H), tone=0.5, hatch=('angle', 80, 0), relief=0.3, depth=dp)
    # плащ (сзади)
    if cloak:
        cl = [(0.03, sh_y - 0.01), (-0.08, sh_y + 0.01), (-0.15, sh_y + 0.18), (-0.19, hem + 0.06 if not seated else -0.12),
              (-0.06, hem + 0.04 if not seated else -0.1), (-0.02, sh_y + 0.3)]
        clp = UL(smooth(cl, True, 6))
        P.shape(clp, tone=tone + 0.18, hatch=('follow', UL([(-0.12, sh_y + 0.05), (-0.15, hem)]), None), relief=0.35, depth=dp, seed=seed)
        if cloak_wash:
            P.wash(clp, cloak_wash, 0.34, seed)
    P.shape(ribbon(back_arm, 0.07 * H, 0.05 * H), tone=tone + 0.25, hatch=('angle', 70 * f, 0), relief=0.3, depth=dp)
    # ноги
    if not robe and not seated and not kneel:
        s = stride * 0.11
        for lx, k in ((-s, 0.6), (s, 0.3)):
            leg = UL([(0.0 if lx < 0 else 0.02, hip_y - 0.0), (lx * 0.55, -0.22), (lx, -0.02)])
            P.shape(ribbon(leg, 0.075 * H, 0.05 * H), tone=tone + k * 0.3, hatch=('angle', 15, 0), relief=0.3, depth=dp)
            P.shape(ell(*U(lx + 0.03, -0.012), 0.045 * H, 0.018 * H), tone=0.6, hatch=('angle', 0, 0), relief=0.2, depth=dp, outline=0.9)
    elif seated:
        # бедро вперёд, голень вниз
        for k, off in ((0.5, -0.02), (0.25, 0.03)):
            leg = UL([(0.0 + off, -0.32), (0.2 + off, -0.3), (0.21 + off, -0.02)])
            P.shape(ribbon(leg, 0.085 * H, 0.06 * H), tone=tone + k * 0.3, hatch=('angle', 15, 0), relief=0.3, depth=dp)
        P.shape(ell(*U(0.25, -0.012), 0.045 * H, 0.018 * H), tone=0.6, hatch=('angle', 0, 0), relief=0.2, depth=dp, outline=0.9)
    elif kneel:
        leg = UL([(0.02, -0.3), (0.2, -0.28), (0.2, -0.02)])
        P.shape(ribbon(leg, 0.085 * H, 0.06 * H), tone=tone + 0.2, hatch=('angle', 15, 0), relief=0.3, depth=dp)
        leg2 = UL([(-0.02, -0.3), (-0.08, -0.04), (-0.25, -0.02)])
        P.shape(ribbon(leg2, 0.085 * H, 0.06 * H), tone=tone + 0.3, hatch=('angle', 15, 0), relief=0.3, depth=dp)
    else:
        P.shape(ell(*U(0.07, -0.015), 0.05 * H, 0.02 * H), tone=0.6, hatch=('angle', 0, 0), relief=0.2, depth=dp, outline=0.9)
    # туловище
    if seated:
        body = [(-0.11, sh_y + 0.01), (0.1, sh_y + 0.01), (0.12, sh_y + 0.12), (0.1, -0.33), (0.29, -0.33), (0.31, -0.06),
                (0.14, -0.04), (0.12, -0.25), (-0.13, -0.27), (-0.12, sh_y + 0.14)]
    elif kneel:
        body = [(-0.11, sh_y + 0.01), (0.1, sh_y + 0.01), (0.12, sh_y + 0.12), (0.1, -0.3), (0.24, -0.29), (0.25, -0.18),
                (-0.14, -0.08), (-0.13, -0.3), (-0.12, sh_y + 0.14)]
    else:
        wide = 0.2 if robe else 0.15
        body = [(-0.11, sh_y + 0.01), (0.1, sh_y + 0.01), (0.125, sh_y + 0.12), (0.1, hip_y), (wide - 0.01, hem), (0.02, hem + 0.015),
                (-wide, hem), (-0.105, hip_y), (-0.125, sh_y + 0.12)]
    bp = UL(smooth(body, True, 5))
    bt = tone + (0.15 if mail else 0)
    P.shape(bp, tone=bt, hatch=('follow', UL([(-0.02, sh_y), (0.0, hem)]), None) if not mail else ('angle', 60 * f, 0),
            relief=0.4, depth=dp, cross=(-30 * f) if mail else None, seed=seed + 1, rough=(0.12, 4) if mail else None,
            lit=U(-0.15, sh_y + 0.05))
    if wash:
        P.wash(bp, wash, 0.34, seed + 1)
    if not robe and not seated:
        P.stroke(UL([(-0.105, hip_y + 0.01), (0.1, hip_y + 0.01)]), 1.2, depth=dp)
        # складки
        for k in range(3):
            fx = -0.07 + k * 0.07
            P.stroke(UL([(fx, hip_y + 0.04), (fx * 1.4, hem - 0.01)]), 0.5, 0.3, depth=dp)
    elif robe and not seated:
        for k in range(4):
            fx = -0.11 + k * 0.075
            P.stroke(UL([(fx * 0.6, sh_y + 0.18), (fx * 1.3, hem - 0.01)]), 0.55, 0.35, depth=dp)
    if sword:
        P.stroke(UL([(-0.06, hip_y + 0.02), (-0.2, hip_y + 0.3)]), 1.6, 1.3, depth=dp)
    # голова, лицо
    face = U(hx, hy)
    hr = 0.062 * H
    if hood:
        P.shape(UL(smooth([(hx - 0.09, hy + 0.08), (hx - 0.1, hy - 0.04), (hx - 0.03, hy - 0.1), (hx + 0.06, hy - 0.08), (hx + 0.085, hy + 0.02), (hx + 0.06, hy + 0.1)], True, 5)),
                tone=tone + 0.25, hatch=('arcs', *U(hx + 0.05, hy - 0.08), 1.0), relief=0.4, depth=dp)
    head = ell(face[0], face[1], hr * 0.92, hr * 1.1, 0, 26)
    P.shape(head, tone=lambda X, Y: 0.12 + 0.45 * clamp(((X - face[0]) * -f) / hr + 0.2), hatch=None, stipple=1.3, relief=0.25, depth=dp, outline=1.0)
    # нос, глаз, бровь, рот
    P.stroke([U(hx + 0.05, hy - 0.022), U(hx + 0.074, hy + 0.016), U(hx + 0.052, hy + 0.024)], 0.8, depth=dp)
    P.stroke([U(hx + 0.012, hy - 0.03), U(hx + 0.044, hy - 0.034)], 0.75, 0.5, depth=dp)
    P.stroke([U(hx + 0.022, hy - 0.012), U(hx + 0.036, hy - 0.012)], 0.9, 0.7, depth=dp)
    if not beard:
        P.stroke([U(hx + 0.03, hy + 0.05), U(hx + 0.05, hy + 0.048)], 0.6, depth=dp)
    if hair and not helm and not hood:
        hp = smooth([(hx - 0.062, hy + 0.04), (hx - 0.07, hy - 0.035), (hx - 0.02, hy - 0.075), (hx + 0.045, hy - 0.06), (hx + 0.04, hy - 0.035),
                     (hx - 0.01, hy - 0.03), (hx - 0.03, hy + 0.0), (hx - 0.035, hy + 0.06)], True, 4)
        if tonsure:
            hp = smooth([(hx - 0.062, hy + 0.04), (hx - 0.068, hy - 0.02), (hx - 0.035, hy - 0.035), (hx - 0.03, hy + 0.0), (hx - 0.035, hy + 0.06)], True, 4)
        P.shape(UL(hp), tone=0.55, hatch=('follow', UL([(hx - 0.05, hy - 0.06), (hx - 0.06, hy + 0.05)]), None), relief=0.3, depth=dp, outline=0.8)
    if beard:
        bd = smooth([(hx + 0.035, hy + 0.035), (hx + 0.045, hy + 0.08), (hx + 0.01, hy + 0.12), (hx - 0.03, hy + 0.07), (hx - 0.02, hy + 0.04)], True, 4)
        P.shape(UL(bd), tone=0.55, hatch=('follow', UL([(hx + 0.01, hy + 0.03), (hx + 0.0, hy + 0.12)]), None), relief=0.3, depth=dp, outline=0.8)
    if helm == 'cone':
        hp = [(hx - 0.068, hy - 0.005), (hx - 0.06, hy - 0.05), (hx - 0.01, hy - 0.125), (hx + 0.02, hy - 0.11), (hx + 0.07, hy - 0.04), (hx + 0.07, hy - 0.005)]
        P.shape(UL(smooth(hp, True, 4)), tone=0.4, hatch=('arcs', *U(hx - 0.03, hy - 0.09), 1.0), relief=0.55, depth=dp, outline=1.1)
        P.shape(UL(ribbon([(hx + 0.066, hy - 0.01), (hx + 0.07, hy + 0.04)], 0.013)), tone=0.6, hatch=('angle', 90, 0), relief=0, depth=dp, outline=0.8)
    elif helm == 'round':
        hp = [(hx - 0.07, hy + 0.0), (hx - 0.062, hy - 0.06), (hx, hy - 0.1), (hx + 0.06, hy - 0.06), (hx + 0.07, hy - 0.0)]
        P.shape(UL(smooth(hp, True, 4)), tone=0.4, hatch=('arcs', *U(hx - 0.03, hy - 0.08), 1.0), relief=0.55, depth=dp, outline=1.1)
        P.stroke(UL([(hx, hy - 0.1), (hx, hy - 0.002)]), 0.8, depth=dp)
    if crown == 'band':
        cp = UL(ribbon([(hx - 0.068, hy - 0.045), (hx + 0.002, hy - 0.06), (hx + 0.07, hy - 0.045)], 0.022))
        P.shape(cp, tone=0.22, hatch=('angle', 90, 0), relief=0.4, depth=dp, outline=1.0)
        P.wash(cp, 'gold', 0.55, seed + 9, 0.5)
    elif crown:
        cr = [(hx - 0.066, hy - 0.035), (hx - 0.064, hy - 0.075), (hx - 0.04, hy - 0.06), (hx - 0.015, hy - 0.095), (hx + 0.012, hy - 0.065),
              (hx + 0.038, hy - 0.098), (hx + 0.056, hy - 0.067), (hx + 0.07, hy - 0.08), (hx + 0.07, hy - 0.035)]
        cp = UL(cr)
        P.shape(cp, tone=0.22, hatch=('angle', 90, 0), relief=0.4, depth=dp, outline=1.0)
        P.wash(cp, 'gold', 0.55, seed + 9, 0.5)
    if brooch:
        bc = U(0.06, sh_y + 0.06)
        br = 0.035 * H
        P.shape([ell(bc[0], bc[1], br, br, 0, 24), ell(bc[0], bc[1], br * 0.55, br * 0.55, 0, 24)], tone=0.25, hatch=('arcs', bc[0] - br * 0.3, bc[1] - br * 0.3, 1.0), relief=0.4, depth=dp, outline=1.0)
        P.stroke([U(0.0, sh_y + 0.0), U(0.13, sh_y + 0.13)], 1.0, depth=dp)
    if moustache:
        P.stroke([U(hx + 0.06, hy + 0.035), U(hx + 0.02, hy + 0.05), U(hx - 0.01, hy + 0.09)], 1.3, 0.6, depth=dp)
    # передняя рука и то, что в ней
    if horn:
        hd = hand_f
        hp = [(hd[0] - 0.02 * H * f, hd[1] + 0.02 * H), (hd[0] + 0.03 * H * f, hd[1] - 0.06 * H), (hd[0] + 0.09 * H * f, hd[1] - 0.1 * H),
              (hd[0] + 0.1 * H * f, hd[1] - 0.08 * H), (hd[0] + 0.04 * H * f, hd[1] - 0.02 * H), (hd[0] + 0.0, hd[1] + 0.03 * H)]
        P.shape(smooth(hp, True, 4), tone=0.3, hatch=('angle', 30 * f, 0), relief=0.4, depth=dp)
    if spear is not None:
        a = math.radians(spear)
        dx, dy = math.sin(a) * f, -math.cos(a)
        hdx, hdy = hand_f if shield != 'front' else hand_b
        L1 = 0.85 * H; L0 = 0.55 * H
        p0 = (hdx - dx * L0, hdy - dy * L0); p1 = (hdx + dx * L1, hdy + dy * L1)
        P.stroke([p0, p1], 1.15, 1.0, depth=dp)
        bl = 0.12 * H
        tip = (p1[0] + dx * bl, p1[1] + dy * bl)
        nx, ny = -dy, dx
        blade = [p1, (p1[0] + dx * bl * 0.35 + nx * 0.022 * H, p1[1] + dy * bl * 0.35 + ny * 0.022 * H), tip,
                 (p1[0] + dx * bl * 0.35 - nx * 0.022 * H, p1[1] + dy * bl * 0.35 - ny * 0.022 * H)]
        P.shape(blade, tone=0.2, hatch=('angle', 0, 0), relief=0.4, depth=dp, outline=0.9)
    if axe:
        hdx, hdy = hand_f
        P.stroke([(hdx - 0.05 * H * f, hdy + 0.15 * H), (hdx + 0.06 * H * f, hdy - 0.5 * H)], 1.3, depth=dp)
        ax = (hdx + 0.055 * H * f, hdy - 0.47 * H)
        head = [ax, (ax[0] + 0.07 * H * f, ax[1] - 0.06 * H), (ax[0] + 0.1 * H * f, ax[1] + 0.04 * H), (ax[0] + 0.02 * H * f, ax[1] + 0.03 * H)]
        P.shape(smooth(head, True, 3), tone=0.25, hatch=('angle', 60, 0), relief=0.4, depth=dp)
    if staff:
        hdx, hdy = hand_f
        top_y = hdy - 0.45 * H
        P.stroke([(hdx, hdy + 0.5 * H), (hdx, top_y)], 1.3, 1.2, depth=dp)
        if staff == 'plain':
            pass
        if staff == 'crook':
            ck = smooth([(hdx, top_y), (hdx + 0.01 * H * f, top_y - 0.06 * H), (hdx + 0.06 * H * f, top_y - 0.07 * H), (hdx + 0.075 * H * f, top_y - 0.03 * H)], False, 5)
            P.stroke(ck, 1.3, 1.0, depth=dp)
    P.shape(ribbon(front_arm, 0.075 * H, 0.055 * H), tone=tone + 0.08, hatch=('follow', front_arm, None), relief=0.35, depth=dp, lit=U(-0.1, sh_y))
    P.shape(ell(hand_f[0], hand_f[1], 0.024 * H, 0.026 * H), tone=0.25, hatch=None, stipple=0.9, relief=0.3, depth=dp, outline=0.6)
    if lyre:
        hdx, hdy = hand_b
        ly = [(hdx - 0.06 * H * f, hdy + 0.1 * H), (hdx - 0.08 * H * f, hdy - 0.12 * H), (hdx - 0.03 * H * f, hdy - 0.2 * H), (hdx + 0.03 * H * f, hdy - 0.2 * H),
              (hdx + 0.08 * H * f, hdy - 0.12 * H), (hdx + 0.06 * H * f, hdy + 0.1 * H)]
        lp = smooth(ly, True, 4)
        P.shape(lp, tone=0.4, hatch=('angle', 80, 0), relief=0.4, depth=dp)
        P.shape(smooth([(hdx - 0.04 * H * f, hdy + 0.0), (hdx - 0.045 * H * f, hdy - 0.12 * H), (hdx + 0.045 * H * f, hdy - 0.12 * H), (hdx + 0.04 * H * f, hdy)], True, 3),
                tone=0.05, hatch=None, relief=0, depth=dp, outline=0.6)
        for k in range(5):
            xx = hdx + (-0.03 + k * 0.015) * H * f
            P.stroke([(xx, hdy - 0.11 * H), (xx, hdy + 0.07 * H)], 0.35, depth=dp)
    if shield in ('front', 'side'):
        sx, sy = hand_b if shield == 'front' else hand_b
        sx, sy = U(0.13, -0.56 + (0.27 if seated else 0))
        st = shield_tone if shield_tone is not None else r.choice((0.15, 0.3, 0.45))
        if shield == 'front':
            rr = 0.2 * H
            sp = ell(sx, sy, rr * 0.8, rr, 0, 36)
            P.shape(sp, tone=st, hatch=('arcs', sx - rr * 0.4 * f, sy - rr * 0.55, 1.2), relief=0.45, depth=dp, outline=1.25, lit=(sx - rr * 0.5 * f, sy - rr * 0.6))
            P.shape(ell(sx + rr * 0.06 * f, sy, rr * 0.22, rr * 0.26), tone=0.5, hatch=('arcs', sx - rr * 0.1 * f, sy - rr * 0.15, 1.0), relief=0.5, depth=dp, outline=1.0)
            if wash:
                pass
        else:
            rr = 0.2 * H
            P.shape(ell(sx + 0.02 * H * f, sy, rr * 0.25, rr), tone=0.55, hatch=('angle', 85, 0), relief=0.3, depth=dp, outline=1.2)
    return face

def shieldwall(P, x0, x1, y, H, f=1, depth=0.0, seed=0, rows=2, helm_ratio=0.35, spear_ang=55, tones=(0.12, 0.3, 0.5),
               wash=None, y1=None, H1=None, depth1=None):
    """Стена щитов: перекрывающиеся круглые щиты, головы, лес копий.
    Перспектива: от (x0, y, H) к (x1, y1, H1)."""
    r = random.Random(seed)
    y1 = y if y1 is None else y1
    H1 = H if H1 is None else H1
    depth1 = depth if depth1 is None else depth1
    def at(x):
        t = clamp((x - x0) / max(x1 - x0, 1))
        return lerp(y, y1, t), lerp(H, H1, t), lerp(depth, depth1, t)
    for row in range(rows - 1, -1, -1):
        xs = []
        x = x0 + (at(x0)[1] * 0.16 if row % 2 else 0)
        while x <= x1:
            xs.append(x + r.uniform(-1, 1) * at(x)[1] * 0.03)
            x += at(x)[1] * 0.34
        men = []
        for xx in xs:
            yb, hb, db = at(xx)
            k = 1 - row * 0.12
            men.append((xx + (hb * 0.05 if row else 0) * -f, yb - row * hb * 0.16, hb * k, clamp(db + row * 0.22)))
        order = men if f == -1 else men[::-1]
        # копья позади щитов
        for xx, yy, hh, dd in men:
            a = math.radians(spear_ang + r.uniform(-10, 10))
            hx, hy = xx + hh * 0.1 * f, yy - hh * 0.62
            dx, dy = math.sin(a) * f, -math.cos(a)
            P.stroke([(hx - dx * hh * 0.4, hy - dy * hh * 0.4), (hx + dx * hh * 1.05, hy + dy * hh * 1.05)], 1.0, 0.9, depth=dd)
            tip = (hx + dx * hh * 1.05, hy + dy * hh * 1.05)
            nx, ny = -dy, dx
            bl = hh * 0.11
            P.shape([tip, (tip[0] + dx * bl * 0.4 + nx * hh * 0.02, tip[1] + dy * bl * 0.4 + ny * hh * 0.02), (tip[0] + dx * bl, tip[1] + dy * bl),
                     (tip[0] + dx * bl * 0.4 - nx * hh * 0.02, tip[1] + dy * bl * 0.4 - ny * hh * 0.02)], tone=0.25, hatch=('angle', 0, 0), outline=0.8, depth=dd, relief=0.3)
        for xx, yy, hh, dd in order:
            helm = 'cone' if r.random() < helm_ratio else ('round' if r.random() < 0.15 else None)
            hx, hy = xx, yy - hh * 0.895
            hr = 0.062 * hh
            # ноги под щитом
            for lx in (-0.06, 0.07):
                P.shape(ribbon([(xx + lx * hh, yy - hh * 0.3), (xx + lx * hh * 1.3, yy)], hh * 0.065, hh * 0.05), tone=0.6, hatch=('angle', 10, 0), relief=0.3, depth=dd)
            # плечи
            P.shape(smooth([(xx - hh * 0.12, yy - hh * 0.52), (xx - hh * 0.12, yy - hh * 0.76), (xx, yy - hh * 0.81), (xx + hh * 0.12, yy - hh * 0.76), (xx + hh * 0.12, yy - hh * 0.52)], True, 4),
                    tone=0.45, hatch=('angle', 70 * f, 0), relief=0.35, depth=dd)
            P.shape(ell(hx, hy, hr * 0.92, hr * 1.1, 0, 22), tone=lambda X, Y, hx=hx, hr=hr: 0.12 + 0.45 * clamp(((X - hx) * -f) / hr + 0.2), hatch=None, stipple=1.2, relief=0.25, depth=dd, outline=1.0)
            if helm == 'cone':
                hp = [(hx - hr * 1.1, hy), (hx - hr, hy - hr * 0.8), (hx - hr * 0.1, hy - hr * 2.0), (hx + hr * 0.3, hy - hr * 1.8), (hx + hr * 1.1, hy - hr * 0.6), (hx + hr * 1.1, hy)]
                P.shape(smooth(hp, True, 4), tone=0.35, hatch=('arcs', hx - hr * 0.5, hy - hr * 1.4, 1.0), relief=0.55, depth=dd, outline=1.1)
                P.stroke([(hx + hr * 0.3 * f, hy - hr * 0.1), (hx + hr * 0.3 * f, hy + hr * 0.6)], 1.0, depth=dd)
            elif helm == 'round':
                hp = [(hx - hr * 1.12, hy + hr * 0.05), (hx - hr, hy - hr), (hx, hy - hr * 1.6), (hx + hr, hy - hr), (hx + hr * 1.12, hy + hr * 0.05)]
                P.shape(smooth(hp, True, 4), tone=0.35, hatch=('arcs', hx - hr * 0.5, hy - hr * 1.3, 1.0), relief=0.55, depth=dd, outline=1.1)
            else:
                hp = [(hx - hr * 1.0, hy + hr * 0.6), (hx - hr * 1.05, hy - hr * 0.6), (hx - hr * 0.2, hy - hr * 1.2), (hx + hr * 0.8, hy - hr * 0.9), (hx + hr * 0.4, hy - hr * 0.5), (hx - hr * 0.5, hy - hr * 0.2), (hx - hr * 0.6, hy + hr * 0.9)]
                hp = [(hx + (px - hx) * f, py) for px, py in hp]
                P.shape(smooth(hp, True, 4), tone=0.55, hatch=('angle', 80, 0), relief=0.3, depth=dd, outline=0.8)
            # щит
            sx, sy = xx + hh * 0.1 * f, yy - hh * 0.47
            rr = hh * 0.22
            st = r.choice(tones)
            sp = ell(sx, sy, rr, rr, 0, 36)
            P.shape(sp, tone=st, hatch=('arcs', sx - rr * 0.45, sy - rr * 0.55, 1.0), relief=0.45, depth=dd, outline=1.3, lit=(sx - rr * 0.5, sy - rr * 0.6))
            if wash and st == tones[0] and row == 0:
                P.wash(sp, wash, 0.3, int(sx))
            P.shape(ell(sx, sy, rr * 0.24), tone=0.5, hatch=('arcs', sx - rr * 0.1, sy - rr * 0.12, 1.0), relief=0.5, depth=dd, outline=1.0)

# ───────────────────────── строения ─────────────────────────

def timber_hall(P, x, y, w, h, roof_h, depth=0.0, door=True, tone=0.35, end_view=False, seed=0):
    """Деревянный зал: стены из вертикальных досок, крыша под соломой/дранкой."""
    wall = rect(x, y - h, w, h)
    roof = smooth([(x - w * 0.04, y - h + 4), (x + w * 0.06, y - h - roof_h), (x + w * 0.94, y - h - roof_h), (x + w * 1.04, y - h + 4)], True, 3)
    roof = [(x - w * 0.05, y - h + 6), (x + w * 0.08, y - h - roof_h), (x + w * 0.92, y - h - roof_h), (x + w * 1.05, y - h + 6)]
    P.shape(wall, tone=tone, hatch=('angle', 90, 0), relief=0.3, depth=depth, lit=(x, y - h))
    for k in range(1, int(w / 26)):
        P.stroke([(x + k * w / int(w / 26), y - h + 3), (x + k * w / int(w / 26), y)], 0.5, depth=depth)
    if door:
        dw = min(w * 0.14, h * 0.5)
        dp = smooth([(x + w * 0.45, y), (x + w * 0.45, y - h * 0.62), (x + w * 0.45 + dw / 2, y - h * 0.72), (x + w * 0.45 + dw, y - h * 0.62), (x + w * 0.45 + dw, y)], False, 4)
        P.shape(dp, tone=0.85, hatch=('angle', 90, 0), relief=0.1, depth=depth, cross=0)
    P.shape(roof, tone=lambda X, Y: 0.32 + 0.25 * clamp((Y - (y - h - roof_h)) / roof_h), hatch=('angle', 78, 0), relief=0.25,
            depth=depth, rough=(0.12, 5), lit=(x, y - h - roof_h))
    P.stroke([(x + w * 0.08, y - h - roof_h), (x + w * 0.92, y - h - roof_h)], 1.4, depth=depth)

def roman_wall(P, top, y1, course=22, tone=0.32, depth=0.0, seed=0, lit=None):
    """Римская кладка: ряды тёсаных блоков; top — линия гребня (с проломами)."""
    poly = list(top) + [(top[-1][0], y1), (top[0][0], y1)]
    r = random.Random(seed)
    P.shape(poly, tone=tone, hatch=('angle', 0, 0), relief=0.3, depth=depth, rough=(0.1, 8), lit=lit)
    x0 = min(p[0] for p in top); x1 = max(p[0] for p in top)
    ytop = min(p[1] for p in top)
    yy = y1 - course
    row = 0
    while yy > ytop:
        P.stroke([(x0, yy), (x1, yy)], 0.75, depth=depth, within=poly)
        # вертикальные швы
        xx = x0 + (course * 0.9 if row % 2 else 0)
        while xx < x1:
            P.stroke([(xx, yy), (xx, yy + course)], 0.55, depth=depth, within=poly)
            xx += course * r.uniform(1.5, 2.3)
        yy -= course; row += 1
    return poly

def wall_persp(P, x0, x1, top0, top1, bot0, bot1, courses=14, tone=0.3, depth=0.0, seed=0, ruin=0.0, gap=None,
               timber=None, lit=None):
    """Римская стена в перспективе: от (x0: top0..bot0) к (x1: top1..bot1).
    ruin — неровность гребня (доля высоты); gap — (xa, xb) пролом; timber — (xa, xb) деревянная заплата."""
    r = random.Random(seed)
    def nom(x, f):
        t = (x - x0) / (x1 - x0)
        return lerp(lerp(bot0, top0, f), lerp(bot1, top1, f), t)
    top = []
    n = 60
    for i in range(n + 1):
        x = lerp(x0, x1, i / n)
        h = nom(x, 0) - nom(x, 1)
        d = ruin * h * (0.5 + 0.5 * math.sin(i * 1.7 + seed)) * r.uniform(0.2, 1)
        if gap and gap[0] <= x <= gap[1]:
            k = math.sin(math.pi * (x - gap[0]) / (gap[1] - gap[0]))
            d = max(d, h * (0.55 + 0.25 * k))
        top.append((x, nom(x, 1) + d))
    bot = [(lerp(x0, x1, i / n), nom(lerp(x0, x1, i / n), 0)) for i in range(n, -1, -1)]
    poly = top + bot
    P.shape(poly, tone=tone, hatch=('angle', math.degrees(math.atan2(bot1 - bot0, x1 - x0)) * 0.5, 0), relief=0.25, depth=depth,
            rough=(0.05, 20), lit=lit, outline=1.3)
    for c in range(1, courses):
        f = c / courses
        P.stroke([(x0, nom(x0, f)), (x1, nom(x1, f))], 0.7, depth=depth, within=poly)
        x = x0 + (r.uniform(0.2, 0.8)) * (nom(x0, 0) - nom(x0, 1)) / courses * 1.6
        while x < x1:
            h = (nom(x, 0) - nom(x, 1)) / courses
            ya, yb = nom(x, f), nom(x, f - 1 / courses)
            P.stroke([(x, ya), (x, yb)], 0.5, depth=depth, within=poly)
            x += h * r.uniform(1.6, 2.4)
    # римская кирпичная прослойка — двойная линия на трети высоты
    for f in (0.36, 0.38):
        P.stroke([(x0, nom(x0, f)), (x1, nom(x1, f))], 1.0, depth=depth, within=poly)
    if timber:
        xa, xb = timber
        tp = []
        for i in range(13):
            x = lerp(xa, xb, i / 12)
            y = nom(x, 1) - (nom(x, 0) - nom(x, 1)) * 0.08
            tp += [(x, y + (8 if i % 2 else 0))]
        mid = [(x, nom(x, 0.55)) for x in (xb, xa)]
        pal = tp + mid
        P.shape(pal, tone=0.45, hatch=('angle', 88, 0), relief=0.3, depth=depth, outline=1.2)
        x = xa
        while x < xb:
            P.stroke([(x, nom(x, 1) - 10), (x, nom(x, 0.55))], 0.7, depth=depth, within=pal)
            x += 18
    return poly

def rubble(P, cx, cy, w, h, seed=0, depth=0.0, n=14):
    r = random.Random(seed)
    P.shape(smooth([(cx - w / 2, cy), (cx - w * 0.2, cy - h * 0.7), (cx + w * 0.1, cy - h), (cx + w * 0.35, cy - h * 0.6), (cx + w / 2, cy)], True, 5),
            tone=0.35, hatch=('angle', 20, 0), relief=0.4, depth=depth, rough=(0.1, 8))
    for _ in range(n):
        x = cx + r.uniform(-0.4, 0.4) * w; y = cy - r.uniform(0.05, 0.6) * h
        s = r.uniform(8, 18)
        P.shape([(x - s, y), (x - s * 0.6, y - s * 0.7), (x + s * 0.7, y - s * 0.6), (x + s, y + s * 0.1)], tone=0.3, hatch=('angle', 60, 0), relief=0.5, depth=depth, outline=1.0)

def smoke(P, x, y, h, w=60, seed=0, tone=0.45, lean=0.5, depth=0.0, occlude=True):
    """Столб дыма: клубы вдоль наклонной оси, вверху светлее и шире."""
    r = random.Random(seed)
    for k in range(6, -1, -1):
        t = k / 6
        cx = x + lean * h * t + r.uniform(-w, w) * 0.15
        cy = y - h * t
        ww = w * (0.8 + 1.6 * t)
        P.shape(cloud_poly(cx, cy, ww, ww * 0.55, seed + k, flat=0.45, lumps=5), tone=tone * (1 - 0.55 * t), hatch=('angle', 30, ww * 0.05),
                relief=0.45, outline=0.5, depth=depth, lit=(cx - ww * 0.3, cy - ww * 0.3), halo=3, occlude=occlude)

def house(P, x, y, w, h, roof=None, depth=0.0, seed=0, door=True, tone=0.35):
    """Деревянный дом под соломой: вертикальная обшивка, высокая крыша-шатёр."""
    roof = roof or w * 0.7
    wall = rect(x, y - h, w, h)
    P.shape(wall, tone=tone, hatch=('angle', 90, 0), relief=0.35, depth=depth, outline=1.1)
    for k in range(1, int(w / 16)):
        P.stroke([(x + k * 16, y - h + 2), (x + k * 16, y)], 0.45, depth=depth)
    if door:
        P.shape(rect(x + w * 0.4, y - h * 0.7, w * 0.2, h * 0.7), tone=0.8, hatch=('angle', 90, 0), relief=0, depth=depth, cross=10, outline=0.9)
    rf = smooth([(x - w * 0.08, y - h + 6), (x + w * 0.12, y - h - roof * 0.7), (x + w * 0.5, y - h - roof), (x + w * 0.88, y - h - roof * 0.7), (x + w * 1.08, y - h + 6)], True, 4)
    P.shape(rf, tone=lambda X, Y: 0.25 + 0.3 * clamp((Y - (y - h - roof)) / roof), hatch=('angle', 75, 0), relief=0.3, depth=depth, rough=(0.1, 4), outline=1.1)
    return rf

def basilica(P, x, y, w, h, depth=0.0, tone=0.25):
    """Малая дороманская базилика: неф с двускатной крышей, круглые оконца, притвор."""
    nave = rect(x, y - h, w, h)
    P.shape(nave, tone=tone, hatch=('angle', 0, 0), relief=0.3, depth=depth, outline=1.1)
    for k in range(4):
        wx = x + w * (0.15 + k * 0.22)
        P.shape([(wx, y - h * 0.45), (wx, y - h * 0.7)] + ell(wx + 7, y - h * 0.7, 7, 7, 0, 8, 180, 360) + [(wx + 14, y - h * 0.45)],
                tone=0.85, hatch=('angle', 90, 0), relief=0, depth=depth, cross=0, outline=0.8)
    P.shape([(x - 8, y - h + 4), (x + w * 0.5, y - h - h * 0.55), (x + w + 8, y - h + 4)], tone=0.45, hatch=('angle', 80, 0), relief=0.3, depth=depth, outline=1.1)
    # притвор с крестом на щипце
    px = x - w * 0.28
    P.shape(rect(px, y - h * 0.7, w * 0.3, h * 0.7), tone=tone + 0.08, hatch=('angle', 0, 0), relief=0.3, depth=depth, outline=1.0)
    P.shape([(px - 6, y - h * 0.7 + 3), (px + w * 0.15, y - h * 1.05), (px + w * 0.3 + 6, y - h * 0.7 + 3)], tone=0.5, hatch=('angle', 80, 0), relief=0.3, depth=depth, outline=1.0)
    cx, cy = px + w * 0.15, y - h * 1.05
    P.stroke([(cx, cy), (cx, cy - 26)], 1.1, depth=depth)
    P.stroke([(cx - 9, cy - 18), (cx + 9, cy - 18)], 1.1, depth=depth)

def hall(P, vp, back, eave=0.3, tone=0.4, posts=(0.18, 0.42, 0.66), door=True, planks=26, seed=0, floor_tone=None):
    """Деревянный зал в одноточечной перспективе. vp — точка схода, back = (x0, y0, x1, y1) — торцевая стена.
    Возвращает функцию depth→(xл, xп, yпол, yбалки) для расстановки людей."""
    W, H = P.w, P.h
    bx0, by0, bx1, by1 = back
    vx, vy = vp
    def at(z):
        # z: 0 — передний план (край листа), 1 — торцевая стена
        xl = lerp(-W * 0.12, bx0, z); xr = lerp(W * 1.12, bx1, z)
        yf = lerp(H * 1.08, by1, z); yb = lerp(-H * 0.15, by0, z)
        return xl, xr, yf, yb
    # торцевая стена
    wall = rect(bx0, by0, bx1 - bx0, by1 - by0)
    P.shape(wall, tone=tone, hatch=('angle', 90, 0), relief=0.1, outline=1.2)
    x = bx0
    while x < bx1:
        P.stroke([(x, by0), (x, by1)], 0.5, within=wall)
        x += planks * (bx1 - bx0) / 500
    # щипец торца и стропила
    gable = [(bx0, by0), ((bx0 + bx1) / 2, by0 - (bx1 - bx0) * 0.42), (bx1, by0)]
    P.shape(gable, tone=tone + 0.15, hatch=('angle', 90, 0), relief=0.1, outline=1.1)
    # боковые стены
    lw = [(-10, -10), (bx0, by0), (bx0, by1), (-10, H * 1.05)]
    rw = [(W + 10, -10), (bx1, by0), (bx1, by1), (W + 10, H * 1.05)]
    for poly in (lw, rw):
        P.shape(poly, tone=tone + 0.08, hatch=('radial', vx, vy, 1.1), relief=0, outline=0, layers=3, gap=0)
    # пол
    fl = [(bx0, by1), (bx1, by1), (W + 10, H + 10), (-10, H + 10)]
    ft = floor_tone if floor_tone is not None else tone
    P.shape(fl, tone=ft, hatch=('angle', 0, 0), relief=0, outline=0, rough=(0.05, 20))
    for k in range(-8, 9):
        P.stroke([(vx + k * (bx1 - bx0) / 16, by1), (vx + k * W / 7, H + 10)], 0.5, within=fl)
    # кровля: продольные обрешётины к точке схода
    rf = [(-10, -10), (W + 10, -10), (bx1, by0), ((bx0 + bx1) / 2, by0 - (bx1 - bx0) * 0.42), (bx0, by0)]
    P.shape(rf, tone=tone + 0.15, hatch=('radial', vx, vy, 1.3), relief=0, outline=0, gap=0, layers=2)
    # стропильные фермы: стойки, балки, раскосы
    for z in sorted(posts, reverse=True):
        xl, xr, yf, yb = at(z)
        s = 1 - z * 0.75
        pw = 34 * s
        xa, xb = lerp(xl, xr, 0.2), lerp(xl, xr, 0.8)
        beam_y = lerp(yb, yf, 0.22)
        ridge = (lerp(xl, xr, 0.5), yb - 40 * s)
        P.shape(ribbon([(xl, lerp(yb, yf, 0.1)), ridge, (xr, lerp(yb, yf, 0.1))], 26 * s), tone=0.55, hatch=('angle', 0, 0), relief=0.2, outline=1.2)
        P.shape(rect(xl, beam_y - 14 * s, xr - xl, 28 * s), tone=0.5, hatch=('angle', 0, 0), relief=0.25, outline=1.3)
        for px in (xa, xb):
            P.shape(rect(px - pw / 2, beam_y, pw, yf - beam_y), tone=0.42, hatch=('angle', 90, 0), relief=0.45, outline=1.3,
                    lit=(px - pw, beam_y))
            P.shape(ribbon([(px, beam_y + 60 * s), (px + (90 * s if px == xa else -90 * s), beam_y)], 16 * s), tone=0.5, hatch=('angle', 45, 0), relief=0.2, outline=1.0)
    return at

def fire(P, cx, cy, w, h, seed=0):
    """Пламя очага: изогнутые языки с внутренними штрихами, поленья, искры."""
    r = random.Random(seed)
    for k in range(3):
        a = r.uniform(-20, 20)
        P.shape(ribbon([(cx - w * 0.55 * math.cos(math.radians(a)), cy + 6 - w * 0.1 * math.sin(math.radians(a)) + k * 6),
                        (cx + w * 0.55 * math.cos(math.radians(a)), cy + 6 + w * 0.1 * math.sin(math.radians(a)) + k * 6)], 18),
                tone=0.7, hatch=('angle', a, 0), relief=0.2, outline=1.2, noamb=True)
    for k in range(5):
        t = (k + 0.5) / 5
        x = cx - w * 0.42 + w * 0.84 * t
        hh = h * (0.5 + 0.5 * math.sin(math.pi * t)) * r.uniform(0.8, 1.1)
        ww = w * 0.24
        s = r.choice((-1, 1)) * r.uniform(0.15, 0.3)
        tongue = smooth([(x - ww / 2, cy), (x - ww * 0.55, cy - hh * 0.3), (x - ww * 0.1 + s * hh * 0.2, cy - hh * 0.62),
                         (x + s * hh * 0.35, cy - hh), (x + ww * 0.15 + s * hh * 0.1, cy - hh * 0.55), (x + ww * 0.55, cy - hh * 0.25), (x + ww / 2, cy)], True, 6)
        P.shape(tongue, tone=0.0, hatch=None, relief=0, outline=0.75, noamb=True, halo=2)
        P.stroke(smooth([(x, cy - 4), (x + s * hh * 0.1, cy - hh * 0.4), (x + s * hh * 0.25, cy - hh * 0.75)], False, 4), 0.5, 0.25)
    P.dots([(cx + r.uniform(-w, w) * 0.6, cy - h * r.uniform(1.0, 2.0)) for _ in range(16)], 1.0, layer=0)

def dog(P, x, y, s=1.0, f=1, tone=0.45, depth=0.0):
    """Лежащая гончая."""
    U = lambda pts: [(x + px * s * f, y + py * s) for px, py in pts]
    body = smooth([(-90, 0), (-100, -30), (-70, -52), (0, -56), (60, -50), (88, -30), (96, 0)], True, 5)
    P.shape(U(body), tone=tone, hatch=('follow', U([(-90, -30), (0, -50), (90, -30)]), None), relief=0.4, depth=depth, outline=1.2)
    head = smooth([(70, -50), (92, -86), (120, -92), (150, -78), (150, -66), (118, -60), (98, -40)], True, 4)
    P.shape(U(head), tone=tone - 0.1, hatch=('angle', 30, 0), relief=0.4, depth=depth, outline=1.2)
    ear = smooth([(104, -88), (96, -70), (110, -62), (116, -80)], True, 3)
    P.shape(U(ear), tone=0.7, hatch=('angle', 80, 0), relief=0.2, depth=depth, outline=1.0)
    P.stroke(U([(130, -82), (136, -82)]), 1.2, depth=depth)
    P.stroke(U(smooth([(-96, -10), (-130, -4), (-150, 10)], False, 4)), 1.4, 0.6, depth=depth)
    P.shape(U(ribbon([(60, -6), (130, -4)], 16, 12)), tone=tone, hatch=('angle', 0, 0), relief=0.3, depth=depth, outline=1.0)

def high_cross(P, x, y, h, depth=0.0, tone=0.3):
    """Высокий каменный крест с кольцом (островная традиция VIII–IX вв.)."""
    s = h / 100.0
    U = lambda pts: [(x + px * s, y - py * s) for px, py in pts]
    base = U([(-14, 0), (14, 0), (11, 12), (-11, 12)])
    P.shape(base, tone=tone + 0.1, hatch=('angle', 0, 0), relief=0.4, depth=depth, outline=1.3)
    shaft = U([(-6, 12), (6, 12), (5, 62), (-5, 62)])
    P.shape(shaft, tone=tone, hatch=('angle', 90, 0), relief=0.5, depth=depth, outline=1.3, lit=(x - 6 * s, y - 60 * s))
    # кольцо (круг минус четыре угловых отверстия — даёт форму колеса)
    ring_o = ell(x, y - 74 * s, 17 * s, 17 * s, 0, 40)
    ring_i = ell(x, y - 74 * s, 12 * s, 12 * s, 0, 40)
    P.shape([ring_o, ring_i], tone=tone + 0.05, hatch=('arcs', x - 4 * s, y - 78 * s, 1.0), relief=0.45, depth=depth, outline=1.2)
    arms = U([(-5, 62), (-5, 69), (-22, 70), (-24, 74), (-22, 78), (-5, 79), (-5, 92), (0, 95), (5, 92), (5, 79), (22, 78), (24, 74), (22, 70), (5, 69), (5, 62)])
    P.shape(arms, tone=tone, hatch=('angle', 90, 0), relief=0.5, depth=depth, outline=1.4, lit=(x - 10 * s, y - 90 * s))
    P.shape(ell(x, y - 74 * s, 4 * s, 4 * s), tone=0.6, hatch=('arcs', x, y - 74 * s, 1.0), relief=0.3, depth=depth, outline=1.0)
    # резные панели на стволе — плетёнка намёком
    for k in range(4):
        yy = 18 + k * 11
        P.stroke(U([(-4, yy), (4, yy + 8)]), 0.6, depth=depth)
        P.stroke(U([(4, yy), (-4, yy + 8)]), 0.6, depth=depth)
        P.stroke(U([(-5, yy + 9.5), (5, yy + 9.5)]), 0.5, depth=depth)

def currach(P, x, y, L, f=1, depth=0.0, tone=0.55):
    """Кожаная лодка-куррах на берегу: плетёный остов под кожей, приподнятые оконечности."""
    U = lambda pts: [(x + px * L * f, y + py * L) for px, py in pts]
    hull = smooth([(-0.5, -0.16), (-0.3, -0.1), (0, -0.09), (0.3, -0.1), (0.52, -0.2), (0.48, -0.06), (0.3, 0.02), (0, 0.04), (-0.3, 0.02), (-0.47, -0.05)], True, 5)
    P.shape(U(hull), tone=tone, hatch=('follow', U(smooth([(-0.45, -0.08), (0, -0.03), (0.45, -0.1)], False, 4)), None), relief=0.35, depth=depth, outline=1.3)
    for k in range(7):
        t = -0.36 + k * 0.12
        P.stroke(U([(t, -0.09), (t + 0.02, 0.03)]), 0.6, depth=depth, within=U(hull))
    P.stroke(U(smooth([(-0.5, -0.16), (-0.3, -0.1), (0, -0.09), (0.3, -0.1), (0.52, -0.2)], False, 5)), 1.4, depth=depth)

def throne(P, x, y, w, h, f=1, depth=0.0, tone=0.4):
    """Деревянный престол-скамья с резными звериными головами на стойках («дарственный престол»)."""
    seat = rect(x - w / 2, y - h * 0.42, w, h * 0.1)
    for sx in (x - w / 2, x + w / 2 - w * 0.12):
        post = rect(sx, y - h, w * 0.12, h)
        P.shape(post, tone=tone + 0.1, hatch=('angle', 90, 0), relief=0.4, depth=depth, outline=1.3, lit=(sx, y - h))
        hx, hy = sx + w * 0.06, y - h
        head = smooth([(hx - w * 0.07, hy + 6), (hx - w * 0.05, hy - h * 0.08), (hx + w * 0.04, hy - h * 0.12), (hx + w * 0.16 * f, hy - h * 0.09),
                       (hx + w * 0.2 * f, hy - h * 0.05), (hx + w * 0.1 * f, hy - h * 0.035), (hx + w * 0.07, hy + 6)], True, 4)
        P.shape(head, tone=tone, hatch=('angle', 30, 0), relief=0.45, depth=depth, outline=1.2)
        P.dots([(hx + w * 0.07 * f, hy - h * 0.08)], 1.6, layer=0)
        for k in range(3):
            yy = y - h * (0.85 - k * 0.12)
            P.stroke([(sx + 3, yy), (sx + w * 0.12 - 3, yy + 8)], 0.6, depth=depth)
            P.stroke([(sx + 3, yy + 8), (sx + w * 0.12 - 3, yy)], 0.6, depth=depth)
    P.shape(rect(x - w / 2, y - h * 0.86, w, h * 0.44), tone=tone + 0.25, hatch=('angle', 90, 0), relief=0.2, depth=depth, outline=1.1)
    P.shape(seat, tone=tone, hatch=('angle', 0, 0), relief=0.3, depth=depth, outline=1.3)
    P.shape(rect(x - w * 0.6, y - 16, w * 1.2, 16), tone=tone + 0.1, hatch=('angle', 0, 0), relief=0.3, depth=depth, outline=1.2)

def horse(P, x, y, s=1.0, f=1, tone=0.4, depth=0.0, head_down=0.0, seed=0, wash=None):
    """Конь сбоку (без попоны). x, y — середина под брюхом на земле; s — масштаб (высота в холке ≈ 300·s)."""
    U = lambda pts: [(x + px * s * f, y - py * s) for px, py in pts]
    ang = -head_down * 55
    def nk(pts):
        # шея и голова поворачиваются вокруг холки
        c, sn = math.cos(math.radians(ang)), math.sin(math.radians(ang))
        ox, oy = 95, 280
        return [(ox + (px - ox) * c - (py - oy) * sn, oy + (px - ox) * sn + (py - oy) * c) for px, py in pts]
    def leg(pts, w0, w1, t):
        P.shape(ribbon(U(smooth(pts, False, 4)), w0 * s, w1 * s), tone=t, hatch=('angle', 85, 0), relief=0.35, depth=depth, outline=1.1)
        hx, hy = pts[-1]
        P.shape(U([(hx - 11, 0), (hx - 8, 14), (hx + 10, 14), (hx + 15, 0)]), tone=0.75, hatch=('angle', 0, 0), relief=0.1, depth=depth, outline=1.0)
    # дальние ноги
    leg([(92, 170), (96, 95), (98, 30), (102, 2)], 30, 15, tone + 0.3)
    leg([(-120, 175), (-140, 95), (-128, 30), (-124, 2)], 34, 15, tone + 0.3)
    body = [(-165, 250), (-150, 290), (-110, 300), (-40, 284), (40, 290), (95, 305), (130, 292), (150, 240), (140, 196), (115, 165),
            (60, 150), (-40, 150), (-105, 160), (-150, 190)]
    neck = nk([(95, 305), (150, 360), (200, 410), (232, 420), (248, 404), (282, 352), (296, 330), (288, 316), (262, 316), (232, 336),
               (212, 340), (175, 290), (150, 240)])
    P.shape(U(smooth(neck, True, 4)), tone=tone, hatch=('follow', U(nk([(120, 270), (190, 360), (240, 400)])), None), relief=0.45, depth=depth,
            outline=1.3, lit=(x - 40 * s * f, y - 420 * s))
    P.shape(U(smooth(body, True, 5)), tone=tone, hatch=('follow', U(smooth([(-160, 230), (0, 230), (140, 240)], False, 5)), None), relief=0.45,
            depth=depth, outline=1.3, lit=(x - 80 * s * f, y - 300 * s), seed=seed)
    if wash:
        P.wash(U(smooth(body, True, 5)), wash, 0.3, seed)
    # грива, ухо, глаз, ноздря
    mane = nk([(92, 306), (150, 366), (200, 414), (214, 410), (168, 352), (112, 292)])
    P.shape(U(smooth(mane, True, 4)), tone=0.75, hatch=('angle', 50, 0), relief=0.2, depth=depth, outline=0.9)
    P.shape(U(nk([(222, 416), (226, 446), (238, 416)])), tone=0.5, hatch=('angle', 80, 0), relief=0.2, depth=depth, outline=0.9)
    P.dots(U(nk([(250, 386)])), 1.6, layer=0)
    P.dots(U(nk([(286, 330)])), 1.2, layer=0)
    P.stroke(U(nk([(262, 318), (232, 336)])), 0.8, depth=depth)
    # хвост
    P.shape(U(smooth([(-158, 280), (-182, 250), (-196, 190), (-190, 120), (-176, 150), (-170, 210), (-160, 250)], True, 4)), tone=0.7,
            hatch=('angle', 80, 0), relief=0.2, depth=depth, outline=1.0)
    # ближние ноги
    leg([(112, 175), (110, 95), (112, 30), (116, 2)], 36, 16, tone + 0.08)
    leg([(-100, 190), (-124, 100), (-112, 30), (-108, 2)], 42, 16, tone + 0.12)

# ───────────────────────── карта: береговая линия и «водолинии» ─────────────────────────

def bi_coast(min_pts=8):
    """Полигоны Британских островов из _build/bi_map.txt (без рамки)."""
    import os, re
    d = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'bi_map.txt')).read()
    polys = []
    for sub in d.split('M'):
        n = list(map(float, re.findall(r'-?\d+\.?\d*', sub)))
        if len(n) < min_pts * 2:
            continue
        pts = list(zip(n[0::2], n[1::2]))
        b = bbox(pts)
        if b[2] - b[0] > 700:      # рамка-подложка
            continue
        polys.append(pts)
    return polys

def contours(field, nx, ny, cell, ox, oy, level):
    """Марширующие квадраты: изолинии field[j][i] = level → список ломаных."""
    segs = []
    for j in range(ny - 1):
        for i in range(nx - 1):
            v = (field[j][i], field[j][i + 1], field[j + 1][i + 1], field[j + 1][i])
            c = [(ox + i * cell, oy + j * cell), (ox + (i + 1) * cell, oy + j * cell), (ox + (i + 1) * cell, oy + (j + 1) * cell), (ox + i * cell, oy + (j + 1) * cell)]
            idx = sum((1 << k) for k in range(4) if v[k] > level)
            if idx in (0, 15):
                continue
            pts = []
            for k in range(4):
                a, b = v[k], v[(k + 1) % 4]
                if (a > level) != (b > level):
                    t = (level - a) / (b - a)
                    pts.append((lerp(c[k][0], c[(k + 1) % 4][0], t), lerp(c[k][1], c[(k + 1) % 4][1], t)))
            if len(pts) == 2:
                segs.append(tuple(pts))
            elif len(pts) == 4:
                segs.append((pts[0], pts[1])); segs.append((pts[2], pts[3]))
    # склейка отрезков в ломаные
    key = lambda p: (round(p[0], 2), round(p[1], 2))
    ends = {}
    for s in segs:
        ends.setdefault(key(s[0]), []).append(s); ends.setdefault(key(s[1]), []).append(s)
    used = set(); lines = []
    for s in segs:
        if id(s) in used:
            continue
        used.add(id(s)); line = [s[0], s[1]]
        for direction in (1, 0):
            while True:
                tip = line[-1] if direction else line[0]
                nxt = None
                for t in ends.get(key(tip), []):
                    if id(t) not in used:
                        nxt = t; break
                if not nxt:
                    break
                used.add(id(nxt))
                other = nxt[1] if key(nxt[0]) == key(tip) else nxt[0]
                if direction:
                    line.append(other)
                else:
                    line.insert(0, other)
        lines.append(line)
    return lines

def engraved_map(P, polys, tfm, clip_poly, levels=(5, 11, 19, 30, 44), cell=6, sea_tone=0.28, land_wash='shade', depth=0.0):
    """Гравированная карта: суша — светлая, у берегов — «водолинии», дальше — штрих моря."""
    from engrave import Region
    land = [tfm(p) for p in polys]
    LR = Region(land)
    b = bbox([p for r in clip_poly if isinstance(r, list) for p in r] if isinstance(clip_poly[0], list) else clip_poly)
    ox, oy = b[0] - cell, b[1] - cell
    nx = int((b[2] - b[0]) / cell) + 3; ny = int((b[3] - b[1]) / cell) + 3
    coast = [p for r in land for p in densify(r + [r[0]], 5)]
    # грубая сетка ближайших точек
    G = 40
    buckets = {}
    for p in coast:
        buckets.setdefault((int(p[0] // G), int(p[1] // G)), []).append(p)
    field = []
    for j in range(ny):
        row = []
        for i in range(nx):
            x, y = ox + i * cell, oy + j * cell
            gx, gy = int(x // G), int(y // G)
            best = 1e9
            for rr in range(0, 4):
                for dx in range(-rr, rr + 1):
                    for dy in range(-rr, rr + 1):
                        if max(abs(dx), abs(dy)) != rr:
                            continue
                        for p in buckets.get((gx + dx, gy + dy), ()):
                            d = (p[0] - x) ** 2 + (p[1] - y) ** 2
                            if d < best:
                                best = d
                if best < ((rr) * G) ** 2:
                    break
            dd = math.sqrt(best) if best < 1e8 else 200
            row.append(-dd if LR.inside((x, y)) else dd)
        field.append(row)
    def sea_t(x, y):
        i = int((x - ox) / cell); j = int((y - oy) / cell)
        if 0 <= j < ny and 0 <= i < nx:
            d = field[j][i]
            return sea_tone * clamp((d - levels[-1] - 6) / 40)
        return sea_tone
    P.shape(clip_poly, tone=sea_t, hatch=('angle', 0, 0), relief=0, outline=0, layers=1, occlude=False, depth=depth)
    for k, lv in enumerate(levels):
        for line in contours(field, nx, ny, cell, ox, oy, lv):
            if len(line) > 3:
                P.stroke(line, lerp(0.62, 0.38, k / max(len(levels) - 1, 1)), depth=depth, within=clip_poly)
    for r in land:
        P.shape(r, tone=0.0, hatch=None, relief=0, outline=1.25, depth=depth, halo=0)
        if land_wash:
            P.wash(r, land_wash, 0.5, 1, 0.5)
    return land, LR

def banderole(P, x0, x1, y, h=70, curl=60, depth=0.0, tone=0.08):
    """Пустая лента-бандероль для подписи (текст кладётся поверх в HTML)."""
    mid = (x0 + x1) / 2
    top = smooth([(x0, y + 12), (mid - (x1 - x0) * 0.25, y - 6), (mid, y - 10), (mid + (x1 - x0) * 0.25, y - 6), (x1, y + 12)], False, 6)
    bot = [(px, py + h) for px, py in top]
    band = top + bot[::-1]
    # загнутые концы
    for side in (-1, 1):
        ex = x0 if side < 0 else x1
        ey = y + 12
        tail = [(ex, ey + h * 0.25), (ex + side * curl, ey + h * 0.15), (ex + side * curl * 0.7, ey + h * 0.65), (ex + side * curl * 1.25, ey + h * 1.25),
                (ex + side * curl * 0.1, ey + h * 1.15), (ex, ey + h)]
        P.shape(smooth(tail, True, 4), tone=0.45, hatch=('angle', 90 + side * 20, 0), relief=0.3, depth=depth, outline=1.2)
        fold = [(ex, ey), (ex + side * curl * 0.35, ey + h * 0.2), (ex + side * curl * 0.35, ey + h * 1.2), (ex, ey + h)]
        P.shape(fold, tone=0.7, hatch=('angle', 90, 0), relief=0.1, depth=depth, outline=1.1)
    P.shape(band, tone=lambda X, Yy: tone + 0.25 * clamp(abs(X - mid) / ((x1 - x0) / 2)) ** 2, hatch=('angle', 90, 0), relief=0.1,
            depth=depth, outline=1.4)
    P.stroke([(px, py + 6) for px, py in top], 0.5, depth=depth)
    P.stroke([(px, py - 6) for px, py in bot], 0.5, depth=depth)
    return band

def compass_rose(P, cx, cy, R, depth=0.0, ring=True, wash=None):
    """Гравированная роза ветров: 8 лучей в две тени, кольцо с делениями, лилия-указатель на север заменена крестом."""
    if ring:
        P.shape([ell(cx, cy, R * 1.04, R * 1.04, 0, 90), ell(cx, cy, R * 0.92, R * 0.92, 0, 90)], tone=0.08, hatch=None, relief=0, outline=1.2, depth=depth)
        for k in range(64):
            a = math.radians(k * 360 / 64)
            r0 = R * (0.92 if k % 8 == 0 else 0.96 if k % 2 == 0 else 0.98)
            P.stroke([(cx + math.cos(a) * r0, cy + math.sin(a) * r0), (cx + math.cos(a) * R * 1.04, cy + math.sin(a) * R * 1.04)], 0.6 if k % 2 else 0.8, depth=depth)
    for k in range(8):
        a = math.radians(k * 45 - 90)
        L = R * (0.9 if k % 2 == 0 else 0.58)
        w = R * (0.13 if k % 2 == 0 else 0.1)
        tip = (cx + math.cos(a) * L, cy + math.sin(a) * L)
        left = (cx + math.cos(a - math.pi / 2) * w, cy + math.sin(a - math.pi / 2) * w)
        right = (cx + math.cos(a + math.pi / 2) * w, cy + math.sin(a + math.pi / 2) * w)
        ang = math.degrees(a)
        if k % 2:
            P.shape([(cx, cy), left, tip], tone=0.75, hatch=('angle', ang + 90, 0), cross=ang + 30, relief=0, depth=depth, outline=1.0)
            P.shape([(cx, cy), tip, right], tone=0.05, hatch=None, relief=0, depth=depth, outline=1.0)
    for k in range(0, 8, 2):
        a = math.radians(k * 45 - 90)
        L = R * 0.9
        w = R * 0.13
        tip = (cx + math.cos(a) * L, cy + math.sin(a) * L)
        left = (cx + math.cos(a - math.pi / 2) * w, cy + math.sin(a - math.pi / 2) * w)
        right = (cx + math.cos(a + math.pi / 2) * w, cy + math.sin(a + math.pi / 2) * w)
        ang = math.degrees(a)
        P.shape([(cx, cy), left, tip], tone=0.85, hatch=('angle', ang + 90, 0), cross=ang + 30, relief=0, depth=depth, outline=1.1)
        P.shape([(cx, cy), tip, right], tone=0.05, hatch=None, relief=0, depth=depth, outline=1.1)
        if wash and k == 0:
            P.wash([(cx, cy), left, tip, right], wash, 0.55, 3, 0.4)
    P.shape([ell(cx, cy, R * 0.1, R * 0.1, 0, 24), ell(cx, cy, R * 0.05, R * 0.05, 0, 16)], tone=0.4, hatch=('arcs', cx, cy, 1.0), relief=0, depth=depth, outline=1.0)
    # крест над севером (без геральдических лилий — их нет в IX в.)
    nx, ny = cx, cy - R * 1.16
    P.stroke([(nx, ny + R * 0.08), (nx, ny - R * 0.12)], 1.3, depth=depth)
    P.stroke([(nx - R * 0.06, ny - R * 0.04), (nx + R * 0.06, ny - R * 0.04)], 1.3, depth=depth)

def king(P, x, y, H, f=1, hold='spear', depth=0.0, tone=0.3, cloak_wash=None, seed=0, beard=True):
    """Венчанный король 867 г. в рост, вполоборота: простой обруч, плащ на фибуле,
    длинная туника с каймой; копьё или меч остриём вниз."""
    U = lambda pts: [(x + px * H * f, y + py * H) for px, py in pts]
    S = lambda pts, n=5: U(smooth(pts, True, n))
    dp = depth
    # плащ сзади
    cloak = [(0.07, -0.835), (-0.06, -0.85), (-0.15, -0.76), (-0.2, -0.5), (-0.24, -0.2), (-0.25, -0.03), (-0.12, 0.0), (-0.02, -0.05), (0.0, -0.4), (0.04, -0.7)]
    cp = S(cloak)
    P.shape(cp, tone=tone + 0.2, hatch=('follow', U(smooth([(-0.05, -0.83), (-0.17, -0.5), (-0.2, 0.0)], False, 5)), None), relief=0.45, depth=dp, outline=1.4,
            lit=U([(-0.25, -0.8)])[0], seed=seed)
    if cloak_wash:
        P.wash(cp, cloak_wash, 0.36, seed)
    for k, (a, b) in enumerate([((-0.08, -0.78), (-0.16, -0.05)), ((-0.12, -0.7), (-0.22, -0.06)), ((-0.04, -0.6), (-0.07, -0.04))]):
        P.stroke(U(smooth([a, ((a[0] + b[0]) / 2 - 0.02, (a[1] + b[1]) / 2), b], False, 5)), 0.9, 0.4, depth=dp, within=cp)
    # туника до щиколоток
    body = [(-0.1, -0.83), (0.09, -0.835), (0.125, -0.72), (0.105, -0.52), (0.135, -0.25), (0.16, -0.03), (0.02, -0.015), (-0.13, -0.03), (-0.1, -0.3), (-0.105, -0.52), (-0.12, -0.72)]
    bp = S(body)
    P.shape(bp, tone=tone, hatch=('follow', U(smooth([(0.0, -0.82), (0.01, -0.4), (0.02, -0.02)], False, 5)), None), relief=0.45, depth=dp, outline=1.5,
            lit=U([(-0.12, -0.8)])[0], cross=-40)
    for fx in (-0.06, 0.0, 0.06, 0.11):
        P.stroke(U(smooth([(fx * 0.7, -0.48), (fx * 0.9, -0.25), (fx * 1.15, -0.06)], False, 4)), 0.8, 0.35, depth=dp, within=bp)
    # кайма подола и пояс
    hem = U([(-0.13, -0.075), (0.155, -0.075), (0.16, -0.03), (0.02, -0.015), (-0.13, -0.03)])
    P.shape(hem, tone=0.55, hatch=('angle', 90, 0), relief=0.2, depth=dp, outline=1.1)
    P.dots(U([(-0.11 + k * 0.028, -0.05) for k in range(10)]), 1.3, layer=0)
    P.shape(U(ribbon([(-0.105, -0.52), (0.105, -0.52)], 0.028)), tone=0.6, hatch=('angle', 0, 0), relief=0.2, depth=dp, outline=1.1)
    P.shape(U(ribbon([(-0.02, -0.52), (0.0, -0.42)], 0.018)), tone=0.6, hatch=('angle', 90, 0), relief=0.2, depth=dp, outline=0.9)
    # ступни
    P.shape(S([(0.03, -0.02), (0.13, -0.02), (0.16, 0.0), (0.03, 0.005)], 3), tone=0.6, hatch=('angle', 0, 0), relief=0.2, depth=dp, outline=1.1)
    # волосы сзади
    P.shape(S([(-0.02, -0.96), (-0.07, -0.93), (-0.085, -0.86), (-0.075, -0.79), (-0.03, -0.8), (-0.025, -0.88)], 4), tone=0.6,
            hatch=('follow', U([(-0.05, -0.95), (-0.07, -0.8)]), None), relief=0.3, depth=dp, outline=1.0)
    # лицо в три четверти
    face = S([(-0.035, -0.955), (0.025, -0.965), (0.055, -0.93), (0.062, -0.9), (0.07, -0.875), (0.058, -0.868), (0.055, -0.845), (0.03, -0.83),
              (-0.02, -0.84), (-0.045, -0.89)], 4)
    hx = x
    P.shape(face, tone=lambda X, Y: 0.08 + 0.4 * clamp(((X - x) * -f) / (0.05 * H) + 0.4), hatch=None, stipple=1.6, relief=0.1, depth=dp, outline=1.2)
    P.stroke(U([(0.01, -0.905), (0.036, -0.907)]), 1.0, depth=dp)
    P.stroke(U([(0.0, -0.92), (0.04, -0.924)]), 0.8, depth=dp)
    P.stroke(U([(0.052, -0.915), (0.066, -0.877), (0.054, -0.872)]), 0.8, depth=dp)
    if beard:
        P.shape(S([(-0.03, -0.875), (0.0, -0.86), (0.05, -0.862), (0.052, -0.84), (0.02, -0.795), (-0.02, -0.815), (-0.04, -0.85)], 4), tone=0.5,
                hatch=('follow', U([(0.0, -0.87), (0.02, -0.8)]), None), relief=0.3, depth=dp, outline=1.0)
        P.stroke(U([(0.03, -0.86), (0.058, -0.862)]), 0.8, depth=dp)
    # обруч
    band = U(ribbon([(-0.04, -0.948), (0.01, -0.958), (0.058, -0.94)], 0.024))
    P.shape(band, tone=0.25, hatch=('angle', 90, 0), relief=0.4, depth=dp, outline=1.1)
    P.dots(U([(-0.02, -0.952), (0.012, -0.957), (0.042, -0.946)]), 1.4, layer=0)
    P.wash(band, 'gold', 0.6, seed + 1, 0.4)
    # фибула
    bc = U([(0.065, -0.79)])[0]
    br = 0.028 * H
    P.shape([ell(bc[0], bc[1], br, br, 0, 24), ell(bc[0], bc[1], br * 0.55, br * 0.55, 0, 20)], tone=0.25, hatch=('arcs', bc[0] - br * 0.3, bc[1] - br * 0.3, 1.0),
            relief=0.4, depth=dp, outline=1.0)
    if hold == 'spear':
        sx = 0.2
        P.stroke(U([(sx, 0.0), (sx, -1.18)]), 1.5, 1.3, depth=dp)
        P.shape(S([(sx, -1.18), (sx - 0.022, -1.23), (sx, -1.32), (sx + 0.022, -1.23)], 3), tone=0.2, hatch=('angle', 0, 0), relief=0.4, depth=dp, outline=1.1)
        arm = smooth([(0.09, -0.8), (0.13, -0.66), (sx, -0.62)], False, 5)
        P.shape(U(ribbon(arm, 0.065, 0.05)), tone=tone + 0.05, hatch=('follow', U(arm), None), relief=0.35, depth=dp, outline=1.3)
        P.shape(S([(sx - 0.025, -0.645), (sx + 0.02, -0.648), (sx + 0.025, -0.6), (sx - 0.02, -0.598)], 3), tone=0.2, stipple=1.4, hatch=None, depth=dp, outline=1.0)
        P.stroke(U([(sx - 0.03, -0.63), (sx + 0.03, -0.63)]), 1.0, depth=dp)
    else:
        sx = 0.03
        P.shape(U([(sx - 0.016, -0.48), (sx + 0.016, -0.48), (sx + 0.012, -0.08), (sx, -0.04), (sx - 0.012, -0.08)]), tone=0.1, hatch=('angle', 90, 0), relief=0.4, depth=dp, outline=1.2)
        P.shape(U(ribbon([(sx - 0.07, -0.49), (sx + 0.07, -0.49)], 0.018)), tone=0.4, hatch=('angle', 0, 0), relief=0.3, depth=dp, outline=1.1)
        P.shape(U(ribbon([(sx, -0.5), (sx, -0.57)], 0.022)), tone=0.6, hatch=('angle', 0, 0), relief=0.2, depth=dp, outline=1.0)
        for side, sh in ((-1, (-0.09, -0.8)), (1, (0.09, -0.8))):
            arm = smooth([sh, (sh[0] + side * 0.04, -0.66), (sx + side * 0.025, -0.58)], False, 5)
            P.shape(U(ribbon(arm, 0.062, 0.05)), tone=tone + (0.15 if side < 0 else 0.03), hatch=('follow', U(arm), None), relief=0.35, depth=dp, outline=1.3)
        P.shape(S([(sx - 0.045, -0.6), (sx + 0.045, -0.6), (sx + 0.04, -0.555), (sx - 0.04, -0.555)], 3), tone=0.2, stipple=1.4, hatch=None, depth=dp, outline=1.0)
