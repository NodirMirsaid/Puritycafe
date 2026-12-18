#!/usr/bin/env python3
"""Гравировальный генератор Medieval Kingdoms.

Плита собирается из авторских слоёв-фигур (замкнутые контуры с тоном и
направлением штриха) и свободных штрихов. Генератор сам кладёт штриховку
по форме с учётом направления света, перекрёстные слои в тенях, пунктир,
утолщение контура с теневой стороны и «ореол» — разрыв штриховки заднего
плана у контура переднего. Результат — SVG одного цвета (engraving-ink)
с группами слоёв для анимации «чернила оседают» и раскраской в <defs>.

Только стандартная библиотека Python.  Сцены — в _build/engravings/*.py,
сборка всех плит:  python3 _build/engrave.py [имя ...]
Выход: docs/design-system/assets/Engravings (или $MK_ENGRAVE_OUT).
"""
import math, os, random, sys, importlib

# ───────────────────────── геометрия ─────────────────────────

def lerp(a, b, t):
    return a + (b - a) * t

def clamp(v, a=0.0, b=1.0):
    return a if v < a else b if v > b else v

def dist(p, q):
    return math.hypot(p[0] - q[0], p[1] - q[1])

def smooth(pts, closed=True, n=6):
    """Сплайн Катмулла — Рома (центростремительный) через опорные точки."""
    P = list(pts)
    if len(P) < 3:
        return P
    out = []
    m = len(P)
    rng = range(m) if closed else range(m - 1)
    for i in rng:
        p0 = P[(i - 1) % m] if closed else P[max(i - 1, 0)]
        p1 = P[i]
        p2 = P[(i + 1) % m]
        p3 = P[(i + 2) % m] if closed else P[min(i + 2, m - 1)]
        seg = max(2, int(dist(p1, p2) / 10) + 1) if n == 'auto' else n
        for k in range(seg):
            t = k / seg
            out.append(_cr(p0, p1, p2, p3, t))
    if not closed:
        out.append(P[-1])
    return out

def _cr(p0, p1, p2, p3, t):
    def tj(ti, a, b):
        d = math.hypot(b[0] - a[0], b[1] - a[1]) ** 0.5
        return ti + max(d, 1e-4)
    t0 = 0.0; t1 = tj(t0, p0, p1); t2 = tj(t1, p1, p2); t3 = tj(t2, p2, p3)
    tt = lerp(t1, t2, t)
    def L(a, b, ta, tb):
        if tb - ta < 1e-9:
            return a
        f = (tt - ta) / (tb - ta)
        return (a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f)
    A1 = L(p0, p1, t0, t1); A2 = L(p1, p2, t1, t2); A3 = L(p2, p3, t2, t3)
    B1 = L(A1, A2, t0, t2); B2 = L(A2, A3, t1, t3)
    return L(B1, B2, t1, t2)

def ell(cx, cy, rx, ry=None, rot=0.0, n=None, a0=0.0, a1=360.0):
    ry = rx if ry is None else ry
    n = n or max(16, int((rx + ry) / 3))
    c, s = math.cos(math.radians(rot)), math.sin(math.radians(rot))
    pts = []
    full = abs(a1 - a0) >= 360
    cnt = n if full else n + 1
    for i in range(cnt):
        a = math.radians(a0 + (a1 - a0) * i / n)
        x, y = rx * math.cos(a), ry * math.sin(a)
        pts.append((cx + x * c - y * s, cy + x * s + y * c))
    return pts

def rect(x, y, w, h):
    return [(x, y), (x + w, y), (x + w, y + h), (x, y + h)]

def ribbon(pts, w0, w1=None, closed_cap=True):
    """Полоса переменной ширины вдоль ломаной (руки, древки, ленты, побеги)."""
    w1 = w0 if w1 is None else w1
    n = len(pts)
    L, R = [], []
    for i, p in enumerate(pts):
        a = pts[max(i - 1, 0)]; b = pts[min(i + 1, n - 1)]
        dx, dy = b[0] - a[0], b[1] - a[1]
        d = math.hypot(dx, dy) or 1
        nx, ny = -dy / d, dx / d
        w = lerp(w0, w1, i / max(n - 1, 1)) / 2
        L.append((p[0] + nx * w, p[1] + ny * w)); R.append((p[0] - nx * w, p[1] - ny * w))
    return L + R[::-1]

def tf(pts, dx=0, dy=0, sx=1, sy=None, rot=0, ox=0, oy=0):
    """Масштаб и поворот вокруг (ox, oy), затем сдвиг."""
    sy = sx if sy is None else sy
    c, s = math.cos(math.radians(rot)), math.sin(math.radians(rot))
    out = []
    for x, y in pts:
        x, y = (x - ox) * sx, (y - oy) * sy
        out.append((ox + x * c - y * s + dx, oy + x * s + y * c + dy))
    return out

def bbox(pts):
    xs = [p[0] for p in pts]; ys = [p[1] for p in pts]
    return (min(xs), min(ys), max(xs), max(ys))

def centroid(pts):
    b = bbox(pts)
    return ((b[0] + b[2]) / 2, (b[1] + b[3]) / 2)

def jitter(pts, amp, seed=0):
    r = random.Random(seed)
    return [(x + r.uniform(-amp, amp), y + r.uniform(-amp, amp)) for x, y in pts]

def resample(pts, step, closed=False):
    P = list(pts) + ([pts[0]] if closed else [])
    out = [P[0]]
    acc = 0.0
    for a, b in zip(P, P[1:]):
        d = dist(a, b)
        if d == 0:
            continue
        t = (step - acc) / d
        while t <= 1:
            out.append((lerp(a[0], b[0], t), lerp(a[1], b[1], t)))
            t += step / d
        acc = (acc + d) % step
    if dist(out[-1], P[-1]) > 0.5:
        out.append(P[-1])
    return out

def wobble(pts, amp, wl=40, seed=0):
    """Лёгкая «рука резчика»: синусоидальная дрожь вдоль нормали."""
    r = random.Random(seed); ph = r.uniform(0, 6.28); ph2 = r.uniform(0, 6.28)
    out = []
    acc = 0
    for i, p in enumerate(pts):
        a = pts[max(i - 1, 0)]; b = pts[min(i + 1, len(pts) - 1)]
        dx, dy = b[0] - a[0], b[1] - a[1]; d = math.hypot(dx, dy) or 1
        if i:
            acc += dist(pts[i - 1], p)
        o = amp * (math.sin(acc / wl * 6.28 + ph) * 0.7 + math.sin(acc / wl * 2.3 + ph2) * 0.3)
        out.append((p[0] - dy / d * o, p[1] + dx / d * o))
    return out

def _inside(pt, rings):
    x, y = pt
    c = False
    for ring in rings:
        n = len(ring)
        j = n - 1
        for i in range(n):
            xi, yi = ring[i]; xj, yj = ring[j]
            if (yi > y) != (yj > y):
                xx = xi + (y - yi) * (xj - xi) / (yj - yi)
                if xx > x:
                    c = not c
            j = i
    return c

def _seg_x(p, q, a, b):
    """Параметр t на p→q пересечения с отрезком a→b или None."""
    rx, ry = q[0] - p[0], q[1] - p[1]
    sx, sy = b[0] - a[0], b[1] - a[1]
    den = rx * sy - ry * sx
    if abs(den) < 1e-12:
        return None
    qpx, qpy = a[0] - p[0], a[1] - p[1]
    t = (qpx * sy - qpy * sx) / den
    u = (qpx * ry - qpy * rx) / den
    if 0 <= t <= 1 and 0 <= u <= 1:
        return t
    return None

# ───────────────────────── регион с индексом рёбер ─────────────────────────

class Region:
    CELL = 48

    def __init__(self, rings):
        self.rings = [list(r) for r in rings if len(r) >= 3]
        allp = [p for r in self.rings for p in r]
        self.bb = bbox(allp)
        self.grid = {}
        for r in self.rings:
            for i in range(len(r)):
                a, b = r[i], r[(i + 1) % len(r)]
                x0, x1 = sorted((a[0], b[0])); y0, y1 = sorted((a[1], b[1]))
                for cx in range(int(x0 // self.CELL), int(x1 // self.CELL) + 1):
                    for cy in range(int(y0 // self.CELL), int(y1 // self.CELL) + 1):
                        self.grid.setdefault((cx, cy), []).append((a, b))

    def hit_bb(self, b, pad=0):
        return not (b[2] < self.bb[0] - pad or b[0] > self.bb[2] + pad or b[3] < self.bb[1] - pad or b[1] > self.bb[3] + pad)

    def inside(self, p):
        if p[0] < self.bb[0] or p[0] > self.bb[2] or p[1] < self.bb[1] or p[1] > self.bb[3]:
            return False
        return _inside(p, self.rings)

    def crossings(self, p, q):
        x0, x1 = sorted((p[0], q[0])); y0, y1 = sorted((p[1], q[1]))
        if x1 < self.bb[0] or x0 > self.bb[2] or y1 < self.bb[1] or y0 > self.bb[3]:
            return []
        C = self.CELL
        seen = set(); ts = []
        for cx in range(int(x0 // C), int(x1 // C) + 1):
            for cy in range(int(y0 // C), int(y1 // C) + 1):
                for e in self.grid.get((cx, cy), ()):
                    k = id(e)
                    if k in seen:
                        continue
                    seen.add(k)
                    t = _seg_x(p, q, e[0], e[1])
                    if t is not None:
                        ts.append(t)
        return ts

# ───────────────────────── элементы плиты ─────────────────────────

class Shape:
    """Замкнутая фигура: штриховка по форме + контур.

    hatch: ('angle', град, изгиб) | ('arcs', cx, cy, [ry/rx, поворот]) |
           ('follow', ломаная) | ('wave', амплитуда, длина волны) | ('radial', cx, cy) | None
    tone:  0…1 базовый тон, либо функция (x, y) → тон.
    relief: насколько свет моделирует форму (0 — плоский тон).
    """

    def __init__(self, rings, tone=0.3, hatch=('angle', 60, 0), relief=0.35, outline=1.0,
                 cross=None, stipple=0.0, occlude=True, depth=0.0, spacing=None, seed=0,
                 wash=None, layers=3, halo=None, lit=None, rough=None, washpoly=None, gap=None, noamb=False):
        if rings and isinstance(rings[0][0], (int, float)):
            rings = [rings]
        self.rings = rings
        self.tone = tone; self.hatch = hatch; self.relief = relief; self.outline = outline
        self.cross = cross; self.stipple = stipple; self.occlude = occlude; self.depth = depth
        self.spacing = spacing; self.seed = seed; self.wash = wash; self.layers = layers
        self.halo = halo; self.lit = lit; self.rough = rough; self.washpoly = washpoly; self.gap = gap; self.noamb = noamb
        self.region = Region(rings)
        allp = [p for r in rings for p in r]
        self.bb = bbox(allp)
        self.c = ((self.bb[0] + self.bb[2]) / 2, (self.bb[1] + self.bb[3]) / 2)
        self.R = max(1.0, math.hypot(self.bb[2] - self.bb[0], self.bb[3] - self.bb[1]) / 2)


class Stroke:
    """Свободный штрих: древко, снасть, складка, волос. Ширина может сужаться."""

    def __init__(self, pts, w=1.0, w1=None, depth=0.0, layer=0, within=None):
        self.pts = list(pts); self.w = w; self.w1 = w if w1 is None else w1
        self.depth = depth; self.layer = layer
        self.bb = bbox(self.pts)
        if within and isinstance(within[0][0], (int, float)):
            within = [within]
        self.within = Region(within) if within else None


class Dots:
    def __init__(self, pts, r=1.0, layer=2):
        self.pts = list(pts); self.r = r; self.layer = layer
        self.bb = bbox(self.pts) if self.pts else (0, 0, 0, 0)


class Fill:
    """Сплошная заливка чернилом (глубокая тень гравюры на дереве). Рисуется
    поверх всего, поэтому годится только там, где ничего не лежит спереди."""

    def __init__(self, rings, layer=3):
        if rings and isinstance(rings[0][0], (int, float)):
            rings = [rings]
        self.rings = rings; self.layer = layer
        self.bb = bbox([p for r in rings for p in r])


class Plate:
    THRESH = (0.10, 0.42, 0.70)

    def __init__(self, w, h, phone_w=390, title='', desc='', light=(1.0, 0.9), spacing=None, seed=1, great=False):
        self.w, self.h = w, h
        self.k = w / phone_w                     # единиц мастера на 1 px телефона
        self.items = []
        L = math.hypot(*light); self.L = (light[0] / L, light[1] / L)
        self.title, self.desc = title, desc
        self.sp = spacing or round(self.k * 2.15, 1)   # шаг штриха ≈ 2,15 px на телефоне
        self.rng = random.Random(seed)
        # толщины (в px телефона) из README: штрих 0,5–0,9, контур 1,25–1,75, акцент до 2,4
        self.hw = [0.52 * self.k, 0.68 * self.k, 0.86 * self.k]
        self.ow = [1.2 * self.k, 1.5 * self.k, 1.9 * self.k]
        self.washes = []
        self.great = great                      # лист Великого момента: можно золото (≤ 2 предмета)
        self.ambient = None                     # общий световой режим: (x, y) → добавка к тону
        self.halo = 1.4 * self.k                # белый зазор у контура переднего плана, px телефона

    # API авторов сцены
    def shape(self, rings, **kw):
        s = Shape(rings, **kw); self.items.append(s); return s

    def stroke(self, pts, w=1.0, w1=None, **kw):
        s = Stroke(pts, w, w1, **kw); self.items.append(s); return s

    def dots(self, pts, r=1.0, layer=2):
        d = Dots(pts, r, layer); self.items.append(d); return d

    def fill(self, rings, layer=3):
        f = Fill(rings, layer); self.items.append(f); return f

    def wash(self, rings, pigment, opacity=0.32, seed=0, spread=2.0):
        if rings and isinstance(rings[0][0], (int, float)):
            rings = [rings]
        self.washes.append((rings, pigment, opacity, seed, spread))

    def _ruled_washes(self):
        """Правила раскраски README: прозрачность 25–45 %; золото — только на листах
        Великих моментов и не больше двух предметов; не больше трёх пигментов
        (остаются самые крупные по площади, золото — в счёт трёх)."""
        out, gold = [], 0
        for rings, pig, op, seed, spread in self.washes:
            if pig == 'gold':
                if not self.great or gold >= 2:
                    continue
                gold += 1
            out.append((rings, pig, round(clamp(op, 0.25, 0.45), 2), seed, spread))
        area = {}
        for rings, pig, *_ in out:
            area[pig] = area.get(pig, 0) + sum(abs(polyarea(r)) for r in rings)
        rest = sorted((p for p in area if p != 'gold'), key=lambda p: -area[p])
        keep = set(rest[:2] + ['gold']) if 'gold' in area else set(rest[:3])
        return [w for w in out if w[1] in keep]

    # ─── построение ───
    def _tone(self, s, x, y):
        t = s.tone(x, y) if callable(s.tone) else s.tone
        if s.relief:
            lc = s.lit or s.c
            pr = ((x - lc[0]) * self.L[0] + (y - lc[1]) * self.L[1]) / s.R
            t += s.relief * clamp(pr, -1, 1)
        if s.rough:
            amp, wl = s.rough
            t += amp * (math.sin(x / wl * 1.7 + y / wl * 0.6) * 0.6 + math.sin(y / wl * 1.3 - x / wl * 0.4 + 2) * 0.4)
        if self.ambient and not getattr(s, 'noamb', False):
            t += self.ambient(x, y)
        return clamp(t * (1 - 0.45 * s.depth), 0, 1)

    def _curves(self, s, layer):
        """Семейство кривых штриха для слоя layer (0 — по форме, 1–2 — перекрёстные)."""
        b = s.bb
        pad = 4
        x0, y0, x1, y1 = b[0] - pad, b[1] - pad, b[2] + pad, b[3] + pad
        sp = (s.spacing or self.sp) * (1 + 0.12 * s.depth)
        kind = s.hatch[0] if s.hatch else None
        if layer > 0:
            base_ang = s.hatch[1] if kind == 'angle' else (s.cross if s.cross is not None else 30)
            if s.cross is not None:
                ang = s.cross + (0 if layer == 1 else 50)
            else:
                ang = base_ang + (52 if layer == 1 else -38)
            return self._angle_lines(x0, y0, x1, y1, ang, 0, sp * (1.0 if layer == 1 else 1.1))
        if kind == 'angle':
            return self._angle_lines(x0, y0, x1, y1, s.hatch[1], s.hatch[2] if len(s.hatch) > 2 else 0, sp)
        if kind == 'arcs':
            cx, cy = s.hatch[1], s.hatch[2]
            ratio = s.hatch[3] if len(s.hatch) > 3 else 1.0
            rot = s.hatch[4] if len(s.hatch) > 4 else 0.0
            far = max(dist((cx, cy), c) for c in [(x0, y0), (x1, y0), (x0, y1), (x1, y1)])
            out = []
            r = sp * 0.7
            while r < far / max(ratio, 0.2) + sp:
                n = max(12, int(r * 2 * math.pi / 7))
                out.append(ell(cx, cy, r, r * ratio, rot, n) + [ell(cx, cy, r, r * ratio, rot, n)[0]])
                r += sp
            return out
        if kind == 'follow':
            g = resample(s.hatch[1], 7)
            span = s.hatch[2] if len(s.hatch) > 2 else None
            out = []
            # нормали к направляющей
            N = []
            for i, p in enumerate(g):
                a = g[max(i - 1, 0)]; c = g[min(i + 1, len(g) - 1)]
                dx, dy = c[0] - a[0], c[1] - a[1]; d = math.hypot(dx, dy) or 1
                N.append((-dy / d, dx / d))
            reach = span or (s.R * 2.4)
            k = -int(reach / sp)
            while k * sp <= reach:
                off = k * sp
                out.append([(p[0] + n[0] * off, p[1] + n[1] * off) for p, n in zip(g, N)])
                k += 1
            return out
        if kind == 'wave':
            amp, wl = s.hatch[1], s.hatch[2]
            out = []
            y = y0
            r = random.Random(s.seed)
            while y <= y1:
                ph = r.uniform(0, 6.28)
                out.append([(x, y + amp * math.sin(x / wl * 6.283 + ph)) for x in frange(x0, x1, 8)])
                y += sp
            return out
        if kind == 'radial':
            cx, cy = s.hatch[1], s.hatch[2]
            far = max(dist((cx, cy), c) for c in [(x0, y0), (x1, y0), (x0, y1), (x1, y1)])
            out = []
            step = s.hatch[3] if len(s.hatch) > 3 else 2.2
            a = 0
            while a < 360:
                out.append([(cx, cy), (cx + far * math.cos(math.radians(a)), cy + far * math.sin(math.radians(a)))])
                a += step
            return out
        return []

    def _angle_lines(self, x0, y0, x1, y1, ang, bow, sp):
        a = math.radians(ang)
        d = (math.cos(a), math.sin(a)); n = (-d[1], d[0])
        cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
        R = math.hypot(x1 - x0, y1 - y0) / 2 + abs(bow) + 2
        out = []
        k = -int(R / sp) - 1
        steps = 2 if not bow else 14
        while k * sp <= R:
            o = k * sp
            line = []
            for i in range(steps + 1):
                t = -R + 2 * R * i / steps
                bb = bow * (1 - (t / R) ** 2) if bow else 0
                line.append((cx + d[0] * t + n[0] * (o + bb), cy + d[1] * t + n[1] * (o + bb)))
            out.append(line)
            k += 1
        return out

    def _clip(self, pts, own, occ, halo_own=1.6, halo_occ=5.0):
        """Режет ломаную: внутри own (или везде, если None) и вне всех occ.
        Возвращает список кусков-ломаных с отступом от границ."""
        runs = []
        cur = []
        cur_start_kind = None
        for a, b in zip(pts, pts[1:]):
            if a == b:
                continue
            ev = []
            if own is not None:
                ev += [(t, 'o') for t in own.crossings(a, b)]
            for r in occ:
                ev += [(t, 'x') for t in r.crossings(a, b)]
            ev.sort()
            tt = [0.0] + [e[0] for e in ev] + [1.0]
            kinds = [None] + [e[1] for e in ev] + [None]
            for i in range(len(tt) - 1):
                ta, tb = tt[i], tt[i + 1]
                if tb - ta < 1e-9:
                    continue
                m = (lerp(a[0], b[0], (ta + tb) / 2), lerp(a[1], b[1], (ta + tb) / 2))
                ok = (own is None or own.inside(m)) and not any(r.inside(m) for r in occ)
                pa = (lerp(a[0], b[0], ta), lerp(a[1], b[1], ta))
                pb = (lerp(a[0], b[0], tb), lerp(a[1], b[1], tb))
                if ok:
                    if not cur:
                        cur = [pa]; cur_start_kind = kinds[i]
                    cur.append(pb)
                    if kinds[i + 1] is not None:
                        runs.append((cur, cur_start_kind, kinds[i + 1])); cur = []
                else:
                    if cur:
                        runs.append((cur, cur_start_kind, kinds[i])); cur = []
        if cur:
            runs.append((cur, cur_start_kind, None))
        out = []
        for run, ks, ke in runs:
            h0 = halo_occ if ks == 'x' else halo_own if ks == 'o' else 0
            h1 = halo_occ if ke == 'x' else halo_own if ke == 'o' else 0
            r = trim(run, h0, h1)
            if r:
                out.append(r)
        return out

    def build(self):
        """→ dict слоя → dict ширины → список ломаных; плюс точки и заливки."""
        layers = {i: {} for i in range(4)}
        dots = {}
        fills = []
        items = self.items
        occl = [(i, it.region) for i, it in enumerate(items) if isinstance(it, Shape) and it.occlude]

        def occ_for(i, bb, pad):
            return [r for j, r in occl if j > i and r.hit_bb(bb, pad)]

        def add(layer, w, pts):
            layers[layer].setdefault(round(w, 1), []).append(pts)

        for i, it in enumerate(items):
            if isinstance(it, Fill):
                fills.append(it)
                continue
            if isinstance(it, Dots):
                occ = occ_for(i, it.bb, 4)
                for p in it.pts:
                    if not any(r.inside(p) for r in occ):
                        dots.setdefault((it.layer, round(it.r * self.k * 0.9, 1)), []).append(p)
                continue
            if isinstance(it, Stroke):
                occ = occ_for(i, it.bb, 8)
                pts = it.pts
                wa = it.w * self.ow[0] * (1 - 0.35 * it.depth); wb = it.w1 * self.ow[0] * (1 - 0.35 * it.depth)
                own = it.within
                if abs(wa - wb) < 0.3:
                    for r in self._clip(densify(pts, 12) if own else pts, own, occ, 1.5, 5):
                        add(it.layer, wa, r)
                else:
                    # сужающийся штрих — кусками
                    n = 5
                    tot = len(pts) - 1
                    for q in range(n):
                        a = int(tot * q / n); b = int(tot * (q + 1) / n)
                        seg = pts[a:b + 1]
                        if len(seg) < 2:
                            continue
                        w = lerp(wa, wb, (q + 0.5) / n)
                        for r in self._clip(seg, own, occ, 1.5, 5):
                            add(it.layer, w, r)
                continue
            s = it
            occ = occ_for(i, s.bb, 8)
            halo = s.halo if s.halo is not None else self.halo
            # штриховка
            if s.hatch:
                for layer in range(min(s.layers, 3)):
                    thr = self.THRESH[layer]
                    for curve in self._curves(s, layer):
                        curve = densify(curve, 10)
                        for run in self._clip(curve, s.region, occ, s.gap if s.gap is not None else 1.4, halo):
                            self._emit_toned(s, run, thr, layer, add)
            # пунктир (лица, туман)
            if s.stipple:
                r = random.Random(s.seed + 7)
                b = s.bb
                area = (b[2] - b[0]) * (b[3] - b[1])
                n = int(area / (self.sp * self.sp) * 0.55 * s.stipple)
                for _ in range(n):
                    p = (r.uniform(b[0], b[2]), r.uniform(b[1], b[3]))
                    if not s.region.inside(p) or any(o.inside(p) for o in occ):
                        continue
                    t = self._tone(s, *p)
                    if r.random() < t * 1.25 - 0.1:
                        w = 0.55 if t < 0.5 else 0.8
                        dots.setdefault((2, round(w * self.k, 1)), []).append(p)
            # контур с утолщением в тени
            if s.outline:
                for ring in s.rings:
                    closed = ring + [ring[0]]
                    closed = densify(closed, 14)
                    for run in self._clip(closed, None, occ, 0, halo):
                        self._emit_outline(s, run, add)
        return layers, dots, fills

    def _emit_toned(self, s, run, thr, layer, add):
        """Делит кусок по тону: ниже порога — пропуск, выше — ширина по тону."""
        pts = densify(run, 9)
        cur = []; cw = None
        def flush():
            if len(cur) >= 2 and polylen(cur) > 3.5:
                add(layer + 1 if layer < 3 else 3, cw, list(cur))
        for p in pts:
            t = self._tone(s, *p)
            if t <= thr:
                if cur:
                    flush(); cur = []; cw = None
                continue
            f = clamp((t - thr) / 0.32)
            w = self.hw[0] if f < 0.34 else self.hw[1] if f < 0.7 else self.hw[2]
            w *= (1 - 0.3 * s.depth)
            if cw is None:
                cw = w; cur = [p]
            elif abs(w - cw) > 0.01:
                cur.append(p); flush(); cur = [p]; cw = w
            else:
                cur.append(p)
        if cur:
            flush()

    def _emit_outline(self, s, run, add):
        if s.outline <= 0:
            return
        pts = run
        cur = []; cw = None
        for i in range(len(pts) - 1):
            a, b = pts[i], pts[i + 1]
            dx, dy = b[0] - a[0], b[1] - a[1]; d = math.hypot(dx, dy) or 1
            # внешняя нормаль у обхода не известна — берём по центру фигуры
            m = ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2)
            vx, vy = m[0] - s.c[0], m[1] - s.c[1]
            facing = (vx * self.L[0] + vy * self.L[1]) / (math.hypot(vx, vy) or 1)
            idx = 0 if facing < -0.2 else 1 if facing < 0.45 else 2
            w = self.ow[idx] * s.outline * (1 - 0.4 * s.depth)
            if cw is None:
                cw = w; cur = [a, b]
            elif abs(w - cw) > 0.01:
                add(0, cw, cur); cur = [a, b]; cw = w
            else:
                cur.append(b)
        if cur:
            add(0, cw, cur)

    # ─── вывод ───
    def svg(self, pid, ink_var='--engraving-ink', ink_rgb='74,50,33'):
        layers, dots, fills = self.build()
        o = []
        o.append(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {self.w} {self.h}" role="img" aria-labelledby="{pid}-t">')
        o.append(f'<title id="{pid}-t">{esc(self.title)}</title>')
        if self.desc:
            o.append(f'<desc>{esc(self.desc)}</desc>')
        o.append('<style>'
                 f'.i{{fill:none;stroke:var({ink_var},rgb({ink_rgb}));stroke-linecap:round;stroke-linejoin:round}}'
                 f'.f{{fill:var({ink_var},rgb({ink_rgb}))}}'
                 '.w{mix-blend-mode:multiply}'
                 'svg:has(.L:target) .L:not(:target){display:none}'
                 '#wash{display:none}#wash:target{display:inline}'
                 + PIG_CSS +
                 '</style>')
        # раскраска — отдельный слой, видим только по #wash
        washes = self._ruled_washes()
        if washes:
            o.append('<g id="wash" class="L w">')
            for rings, pig, op, seed, spread in washes:
                d = ''
                for ring in rings:
                    rr = jitter(ring, spread * self.k * 0.5, seed)
                    d += path_d(rr, closed=True)
                o.append(f'<path class="p-{pig}" opacity="{op}" d="{d}"/>')
            o.append('</g>')
        names = ['l0', 'l1', 'l2', 'l3']
        for li in range(4):
            parts = []
            for w, runs in sorted(layers[li].items()):
                d = ''.join(path_d(r) for r in runs)
                if d:
                    parts.append(f'<path stroke-width="{fmt(w)}" d="{d}"/>')
            for (lay, w), pts in sorted(dots.items()):
                if lay == li and pts:
                    d = ''.join(f'M{fmt(x)} {fmt(y)}h0' for x, y in pts)
                    parts.append(f'<path stroke-width="{fmt(w)}" d="{d}"/>')
            fl = [f for f in fills if f.layer == li]
            if fl:
                d = ''.join(path_d(r, True) for f in fl for r in f.rings)
                parts.append(f'<path class="f" stroke="none" fill-rule="evenodd" d="{d}"/>')
            if parts:
                o.append(f'<g id="{names[li]}" class="L i">' + ''.join(parts) + '</g>')
        o.append('</svg>')
        return '\n'.join(o) + '\n'


PIGMENTS = {
    'lapis': ('--pigment-lapis', '37,71,154'),
    'woad': ('--pigment-woad', '59,82,119'),
    'vermilion': ('--pigment-vermilion', '207,59,37'),
    'minium': ('--pigment-minium', '221,107,53'),
    'verdigris': ('--pigment-verdigris', '46,134,109'),
    'orpiment': ('--pigment-orpiment', '230,180,44'),
    'folium': ('--pigment-folium', '122,58,118'),
    'gold': ('--pigment-gold', '210,163,62'),
    'shade': ('--pigment-vellum-shade', '216,194,154'),
}
PIG_CSS = ''.join(f'.p-{k}{{fill:var({v},rgb({c}))}}' for k, (v, c) in PIGMENTS.items())


def frange(a, b, s):
    x = a
    while x <= b:
        yield x
        x += s

def polyarea(r):
    return 0.5 * sum(r[i][0] * r[(i + 1) % len(r)][1] - r[(i + 1) % len(r)][0] * r[i][1] for i in range(len(r)))

def polylen(p):
    return sum(dist(a, b) for a, b in zip(p, p[1:]))

def densify(pts, step):
    out = [pts[0]]
    for a, b in zip(pts, pts[1:]):
        d = dist(a, b)
        n = max(1, int(d / step))
        for i in range(1, n + 1):
            out.append((lerp(a[0], b[0], i / n), lerp(a[1], b[1], i / n)))
    return out

def trim(pts, h0, h1):
    """Срезает h0 с начала и h1 с конца ломаной."""
    if polylen(pts) <= h0 + h1 + 1.0:
        return None
    def cut(p, h):
        if h <= 0:
            return p
        acc = 0
        for i in range(len(p) - 1):
            d = dist(p[i], p[i + 1])
            if acc + d >= h:
                t = (h - acc) / d
                q = (lerp(p[i][0], p[i + 1][0], t), lerp(p[i][1], p[i + 1][1], t))
                return [q] + p[i + 1:]
            acc += d
        return None
    a = cut(pts, h0)
    if not a:
        return None
    b = cut(a[::-1], h1)
    return b[::-1] if b else None

def fmt(v):
    s = f'{v:.1f}'
    if s.endswith('.0'):
        s = s[:-2]
    if s == '-0':
        s = '0'
    return s

def simplify(pts, tol=0.6):
    """Дуглас — Пейкер для экономии байтов."""
    if len(pts) < 3:
        return pts
    a, b = pts[0], pts[-1]
    dx, dy = b[0] - a[0], b[1] - a[1]
    d = math.hypot(dx, dy)
    best, bi = -1, 0
    for i in range(1, len(pts) - 1):
        p = pts[i]
        if d < 1e-9:
            e = dist(p, a)
        else:
            e = abs(dy * p[0] - dx * p[1] + b[0] * a[1] - b[1] * a[0]) / d
        if e > best:
            best, bi = e, i
    if best > tol:
        return simplify(pts[:bi + 1], tol)[:-1] + simplify(pts[bi:], tol)
    return [a, b]

def path_d(pts, closed=False, tol=0.6):
    pts = simplify(pts, tol)
    q = [(round(x), round(y)) for x, y in pts]
    out = [f'M{q[0][0]} {q[0][1]}']
    rel = []
    for (x0, y0), (x1, y1) in zip(q, q[1:]):
        if (x0, y0) == (x1, y1):
            continue
        rel.append(f'{x1 - x0} {y1 - y0}')
    if not rel:
        return out[0] + 'h0'
    s = out[0] + 'l' + ' '.join(rel).replace(' -', '-')
    return s + ('z' if closed else '')

def esc(s):
    return s.replace('&', '&amp;').replace('<', '&lt;')


# ───────────────────────── сборка ─────────────────────────

def out_dir():
    return os.environ.get('MK_ENGRAVE_OUT') or os.path.normpath(
        os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'assets', 'Engravings'))

def main(argv):
    here = os.path.dirname(os.path.abspath(__file__))
    sys.path.insert(0, os.path.join(here, 'engravings'))
    sys.path.insert(0, here)
    from plates import PLATES  # реестр: id → (модуль, функция)
    os.makedirs(out_dir(), exist_ok=True)
    for pid, (mod, fn) in PLATES.items():
        if argv and not any(a in pid for a in argv):
            continue
        m = importlib.import_module(mod)
        plate = getattr(m, fn)()
        s = plate.svg(pid)
        path = os.path.join(out_dir(), pid + '.svg')
        open(path, 'w').write(s)
        print(f'{pid}: {len(s.encode()) / 1024:.1f} KB, {s.count("<path")} paths')

if __name__ == '__main__':
    main(sys.argv[1:])
