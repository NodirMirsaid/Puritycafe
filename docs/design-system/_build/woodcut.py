#!/usr/bin/env python3
"""Ксилограф Medieval Kingdoms — движок гравюр «на доске».

Язык — ранняя ксилография и обрезная гравюра: крупные чёрные массы,
белая линия, вырезанная по чёрному, и линейный растр переменной толщины
(тон = ширина штриха, а не частота).  Плита пишется «по-живописному»:
от дальнего к ближнему, каждый предмет сначала закрывает задний план
бумагой или чернью, затем получает свой штрих.  Так любые фигуры
собираются из перекрывающихся простых частей без булевых операций.

Примитивы (все координаты — в единицах viewBox):
  Cut.ink(rings) / Cut.paper(rings)        — заливка чернью / бумагой
  Cut.screen(rings, tone, fam, sp, col)    — растр: семейство линий,
        обрезанное по фигуре, ширина линии = tone(x, y) · шаг
  Cut.line(pts, w0, w1, col)               — резец: штрих с сужением
  Cut.contour(ring, w_lit, w_dark)         — контур, толще в тени
  Cut.wash(rings, pigment, op)             — раскраска (#wash, multiply)
Слои l0…l3 — глубина (фон → передний план) для проявления «чернила
оседают»: доска печатается от неба к ближнему плану.

Только стандартная библиотека.  Сцены — _build/engravings/*.py,
реестр — _build/engravings/plates.py.  Сборка:
  python3 _build/woodcut.py [id ...]
Выход: docs/design-system/assets/Engravings (или $MK_ENGRAVE_OUT).
"""
import math, os, random, sys, importlib

INK = '#2b1d14'      # железо-галловые чернила оттиска (pigment-iron-gall)
PAPER = '#efe3c8'    # bg-sheet: лист, на котором оттиснута доска

PIGMENTS = {
    'lapis': '#25479a', 'woad': '#3b5277', 'vermilion': '#cf3b25',
    'minium': '#dd6b35', 'verdigris': '#2e866d', 'orpiment': '#e6b42c',
    'folium': '#7a3a76', 'gold': '#d2a33e', 'shade': '#d8c29a', 'murex': '#4a1a3e',
}

# ───────────────────────── геометрия ─────────────────────────

def lerp(a, b, t):
    return a + (b - a) * t

def clamp(v, a=0.0, b=1.0):
    return a if v < a else b if v > b else v

def sstep(e0, e1, x):
    t = clamp((x - e0) / (e1 - e0)) if e1 != e0 else (1.0 if x >= e1 else 0.0)
    return t * t * (3 - 2 * t)

def dist(p, q):
    return math.hypot(p[0] - q[0], p[1] - q[1])

def rot(p, a, o=(0, 0)):
    c, s = math.cos(math.radians(a)), math.sin(math.radians(a))
    x, y = p[0] - o[0], p[1] - o[1]
    return (o[0] + x * c - y * s, o[1] + x * s + y * c)

def tf(pts, dx=0, dy=0, sx=1, sy=None, r=0, o=(0, 0)):
    sy = sx if sy is None else sy
    out = []
    for x, y in pts:
        p = (o[0] + (x - o[0]) * sx, o[1] + (y - o[1]) * sy)
        if r:
            p = rot(p, r, o)
        out.append((p[0] + dx, p[1] + dy))
    return out

def smooth(pts, closed=True, n=6):
    """Сплайн Катмулла — Рома через опорные точки."""
    P = list(pts)
    if len(P) < 3:
        return P
    out = []
    m = len(P)
    rng = range(m) if closed else range(m - 1)
    for i in rng:
        p0 = P[(i - 1) % m] if closed else P[max(i - 1, 0)]
        p1 = P[i]
        p2 = P[(i + 1) % m] if closed else P[i + 1]
        p3 = P[(i + 2) % m] if closed else P[min(i + 2, m - 1)]
        for k in range(n):
            t = k / n
            t2, t3 = t * t, t * t * t
            out.append(tuple(0.5 * ((2 * p1[j]) + (-p0[j] + p2[j]) * t +
                                    (2 * p0[j] - 5 * p1[j] + 4 * p2[j] - p3[j]) * t2 +
                                    (-p0[j] + 3 * p1[j] - 3 * p2[j] + p3[j]) * t3) for j in (0, 1)))
    if not closed:
        out.append(P[-1])
    return out

def ell(cx, cy, rx, ry=None, r=0.0, n=None, a0=0.0, a1=360.0):
    ry = rx if ry is None else ry
    n = n or max(14, int((abs(rx) + abs(ry)) / 4))
    full = abs(a1 - a0) >= 360
    cnt = n if full else n + 1
    pts = []
    for i in range(cnt):
        a = math.radians(a0 + (a1 - a0) * i / n)
        pts.append((cx + rx * math.cos(a), cy + ry * math.sin(a)))
    return tf(pts, r=r, o=(cx, cy)) if r else pts

def rect(x, y, w, h):
    return [(x, y), (x + w, y), (x + w, y + h), (x, y + h)]

def ribbon(pts, w0, w1=None, wf=None):
    """Полоса переменной ширины вдоль ломаной (конечности, древки, ленты)."""
    w1 = w0 if w1 is None else w1
    n = len(pts)
    L, R = [], []
    for i, p in enumerate(pts):
        a = pts[max(i - 1, 0)]; b = pts[min(i + 1, n - 1)]
        dx, dy = b[0] - a[0], b[1] - a[1]
        d = math.hypot(dx, dy) or 1
        nx, ny = -dy / d, dx / d
        t = i / max(n - 1, 1)
        w = (wf(t) if wf else lerp(w0, w1, t)) / 2
        L.append((p[0] + nx * w, p[1] + ny * w)); R.append((p[0] - nx * w, p[1] - ny * w))
    return L + R[::-1]

def bbox(rings):
    xs = [p[0] for r in rings for p in r]; ys = [p[1] for r in rings for p in r]
    return (min(xs), min(ys), max(xs), max(ys))

def area(r):
    return 0.5 * sum(r[i][0] * r[(i + 1) % len(r)][1] - r[(i + 1) % len(r)][0] * r[i][1] for i in range(len(r)))

def densify(pts, step, closed=False):
    P = list(pts) + ([pts[0]] if closed else [])
    out = [P[0]]
    for a, b in zip(P, P[1:]):
        d = dist(a, b)
        k = max(1, int(d / step))
        for i in range(1, k + 1):
            out.append((lerp(a[0], b[0], i / k), lerp(a[1], b[1], i / k)))
    return out

def wobble(pts, amp, wl=60, seed=0):
    """Дрожь резца: плавное смещение по нормали."""
    if amp <= 0 or len(pts) < 2:
        return list(pts)
    r = random.Random(seed)
    ph1, ph2 = r.uniform(0, 6.3), r.uniform(0, 6.3)
    out = []
    s = 0.0
    for i, p in enumerate(pts):
        if i:
            s += dist(pts[i - 1], p)
        a = pts[max(i - 1, 0)]; b = pts[min(i + 1, len(pts) - 1)]
        dx, dy = b[0] - a[0], b[1] - a[1]
        d = math.hypot(dx, dy) or 1
        o = amp * (0.7 * math.sin(s / wl * 6.283 + ph1) + 0.3 * math.sin(s / wl * 15.7 + ph2))
        out.append((p[0] - dy / d * o, p[1] + dx / d * o))
    return out

def rough(ring, amp, step=14, seed=0):
    """Неровный край вырезанной формы."""
    return wobble(densify(ring, step, True)[:-1], amp, wl=step * 4, seed=seed)

def simplify(pts, tol=0.45):
    if len(pts) < 3:
        return list(pts)
    if len(pts) > 4 and dist(pts[0], pts[-1]) < 1e-6:
        m = len(pts) // 2
        return simplify(pts[:m + 1], tol) + simplify(pts[m:], tol)[1:]
    keep = [False] * len(pts)
    keep[0] = keep[-1] = True
    stack = [(0, len(pts) - 1)]
    while stack:
        i, j = stack.pop()
        a, b = pts[i], pts[j]
        dx, dy = b[0] - a[0], b[1] - a[1]
        L = math.hypot(dx, dy) or 1e-9
        md, mk = -1, -1
        for k in range(i + 1, j):
            p = pts[k]
            d = abs(dx * (a[1] - p[1]) - dy * (a[0] - p[0])) / L
            if d > md:
                md, mk = d, k
        if md > tol:
            keep[mk] = True
            stack += [(i, mk), (mk, j)]
    return [p for p, k in zip(pts, keep) if k]

def fmt(v):
    s = f'{v:.1f}'
    if s.endswith('.0'):
        s = s[:-2]
    if s == '-0':
        s = '0'
    return s

TOL = 0.9   # допуск упрощения штриха, ед. листа (≈0,18 px на телефоне)
Q = 2   # запись координат: целые в масштабе ×2 (точность 0,5 ед.), группа scale(.5)

def enc(pts, closed=False):
    """Относительная запись целыми: M x y l dx dy …"""
    out = []
    px = py = None
    for x, y in pts:
        ix, iy = int(round(x * Q)), int(round(y * Q))
        if px is None:
            out.append(f'M{ix} {iy}l')
        else:
            dx, dy = ix - px, iy - py
            if dx == 0 and dy == 0:
                continue
            out.append(f'{dx} {dy}'.replace(' -', '-') + ' ')
        px, py = ix, iy
    if len(out) < 2:
        return ''
    s = ''.join(out).rstrip()
    s = s.replace('l ', 'l')
    s = s.replace(' -', '-')
    return s + ('z' if closed else '')

def pd(pts, closed=False, tol=None):
    pts = simplify(pts, TOL if tol is None else tol) if len(pts) > 2 else pts
    if not pts:
        return ''
    return enc(pts, closed)

# ───────────────────────── области ─────────────────────────

class Region:
    """Объединение колец минус «дырки»; быстрый тест принадлежности."""

    def __init__(self, rings, holes=()):
        self.rings = [self._prep(r) for r in rings if len(r) > 2]
        self.holes = [self._prep(r) for r in holes if len(r) > 2]
        self.bb = bbox([r[0] for r in self.rings]) if self.rings else (0, 0, 0, 0)

    @staticmethod
    def _prep(r):
        b = bbox([r])
        return (r, b)

    @staticmethod
    def _pin(p, rb):
        r, b = rb
        x, y = p
        if x < b[0] or x > b[2] or y < b[1] or y > b[3]:
            return False
        ins = False
        n = len(r)
        j = n - 1
        for i in range(n):
            xi, yi = r[i]; xj, yj = r[j]
            if (yi > y) != (yj > y) and x < (xj - xi) * (y - yi) / (yj - yi) + xi:
                ins = not ins
            j = i
        return ins

    def inside(self, p):
        for rb in self.rings:
            if self._pin(p, rb):
                for hb in self.holes:
                    if self._pin(p, hb):
                        return False
                return True
        return False

# ───────────────────────── семейства линий ─────────────────────────

def fam_lines(fam, bb, sp, seed=0):
    """Семейство полилиний, покрывающее bbox с шагом sp."""
    x0, y0, x1, y1 = bb
    x0 -= sp; y0 -= sp; x1 += sp; y1 += sp
    kind = fam[0]
    out = []
    if kind == 'ang':
        a = math.radians(fam[1])
        bow = fam[2] if len(fam) > 2 else 0.0
        dx, dy = math.cos(a), math.sin(a)
        nx, ny = -dy, dx
        cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
        R = math.hypot(x1 - x0, y1 - y0) / 2 + sp
        k = -R
        while k <= R:
            ox, oy = cx + nx * k, cy + ny * k
            pts = []
            m = max(2, int(2 * R / 18))
            for i in range(m + 1):
                t = -R + 2 * R * i / m
                b = bow * (1 - (t / R) ** 2)
                pts.append((ox + dx * t + nx * b, oy + dy * t + ny * b))
            out.append(pts)
            k += sp
    elif kind == 'guide':
        # копии направляющей, сдвинутые вдоль вектора (dx, dy) на k·sp
        g, (vx, vy) = fam[1], fam[2]
        d = math.hypot(vx, vy) or 1
        vx, vy = vx / d, vy / d
        k0 = fam[3] if len(fam) > 3 else -60
        k1 = fam[4] if len(fam) > 4 else 60
        gd = densify(g, 16)
        for k in range(k0, k1 + 1):
            pts = [(x + vx * k * sp, y + vy * k * sp) for x, y in gd]
            out.append(pts)
    elif kind == 'ring':
        cx, cy, sx, sy = fam[1], fam[2], fam[3], fam[4]
        r0 = fam[5] if len(fam) > 5 else 0
        R = max(abs(x0 - cx), abs(x1 - cx)) / sx + max(abs(y0 - cy), abs(y1 - cy)) / sy
        r = r0 + sp
        while r < R:
            out.append(ell(cx, cy, r * sx, r * sy, n=max(24, int(r * (sx + sy) / 6))) + [None])
            r += sp
    elif kind == 'ray':
        cx, cy, a0, a1 = fam[1], fam[2], fam[3], fam[4]
        R = max(math.hypot(x - cx, y - cy) for x in (x0, x1) for y in (y0, y1))
        r0 = fam[5] if len(fam) > 5 else 0
        da = math.degrees(sp / 300.0)
        a = a0
        while a <= a1:
            ca, sa = math.cos(math.radians(a)), math.sin(math.radians(a))
            out.append([(cx + ca * r, cy + sa * r) for r in frange(r0, R, 20)])
            a += da
    elif kind == 'list':
        out = [densify(l, 14) for l in fam[1]]
    return out

def frange(a, b, s):
    x = a
    while x <= b + 1e-9:
        yield x
        x += s

# ───────────────────────── доска ─────────────────────────

class Cut:
    def __init__(self, w, h, title='', desc='', seed=1, ink=INK, paper=PAPER, bg=True):
        self.w, self.h = w, h
        self.title, self.desc = title, desc
        self.ink_c, self.paper_c = ink, paper
        self.L = 0
        self.ops = [[], [], [], []]
        self.washes = []
        self.rnd = random.Random(seed)
        self.seed = seed
        self.clips = []
        if bg:
            self.paper([rect(-2, -2, w + 4, h + 4)])

    # слой глубины
    def layer(self, i):
        self.L = i
        return self

    def _op(self, kind, col, d, w=0):
        if not d:
            return
        ops = self.ops[self.L]
        if ops and ops[-1][0] == kind and ops[-1][1] == col and ops[-1][3] == w and ops[-1][4] is None:
            ops[-1][2].append(d)
        else:
            ops.append([kind, col, [d], w, None])

    # заливки
    def fill(self, rings, col='k'):
        if rings and isinstance(rings[0], tuple):
            rings = [rings]
        d = ''
        for r in rings:
            if len(r) < 3:
                continue
            if area(r) < 0:
                r = r[::-1]
            d += pd(r, True)
        self._op('f', col, d)

    def ink(self, rings):
        self.fill(rings, 'k')

    def paper(self, rings):
        self.fill(rings, 'p')

    # резец: штрих переменной ширины (полигон)
    def line(self, pts, w0, w1=None, col='k', wf=None, wob=0.0, seed=None):
        pts = densify(pts, 8)
        if wob:
            pts = wobble(pts, wob, 50, self.rnd.randint(0, 9999) if seed is None else seed)
        self.fill([ribbon(pts, w0, w1, wf)], col)

    # штрих постоянной ширины (дешевле для тонких и многих)
    def stroke(self, pts, w, col='k', closed=False):
        self._op('s', col, pd(pts, closed), round(w, 1))

    def strokes(self, lines, w, col='k'):
        self._op('s', col, ''.join(pd(l) for l in lines if len(l) > 1), round(w, 1))

    def dots(self, pts, r, col='k'):
        self._op('s', col, ''.join(f'M{int(round(x * Q))} {int(round(y * Q))}h0' for x, y in pts), round(2 * r, 1))

    def contour(self, ring, w_lit=2.0, w_dark=5.0, light=(-0.6, -0.8), col='k', closed=True, wob=0.5):
        """Контур, утолщённый на теневой стороне (свет из light).  Пишется
        заливкой-кольцом, чтобы сливаться с соседними заливками в один path."""
        bb = bbox([ring])
        big = max(bb[2] - bb[0], bb[3] - bb[1])
        st = 10 if big > 120 else 5
        pts = densify(list(ring), st)
        if closed and dist(pts[0], pts[-1]) > 0.01:
            pts = pts + densify([pts[-1], pts[0]], st)[1:]
        if wob and big > 60:
            pts = wobble(pts, wob, 90, self.rnd.randint(0, 9999))
        if closed:
            pts[-1] = pts[0]
        n = len(pts)
        if n < 2:
            return
        ccw = area(ring) > 0 if closed else True
        lx, ly = light
        ll = math.hypot(lx, ly) or 1
        L, R = [], []
        for i in range(n):
            if closed:
                a = pts[(i - 1) % (n - 1)] if i > 0 else pts[-2]
                b = pts[(i + 1) % (n - 1)]
            else:
                a = pts[max(i - 1, 0)]; b = pts[min(i + 1, n - 1)]
            dx, dy = b[0] - a[0], b[1] - a[1]
            d = math.hypot(dx, dy) or 1
            nx, ny = (dy / d, -dx / d) if ccw else (-dy / d, dx / d)
            s = clamp(0.5 - 0.5 * (nx * lx + ny * ly) / ll)
            w = lerp(w_lit, w_dark, s) / 2
            L.append((pts[i][0] + nx * w, pts[i][1] + ny * w)); R.append((pts[i][0] - nx * w, pts[i][1] - ny * w))
        poly = simplify(L, TOL) + simplify(R[::-1], TOL)
        if area(poly) < 0:
            poly = poly[::-1]
        self._op('f', col, enc(poly, True))

    # растр: семейство линий переменной ширины, обрезанное по области
    def screen(self, rings, tone, fam=('ang', 0), sp=10.0, col='k', holes=(), minw=0.9, maxk=0.96,
               wob=0.6, step=None, gamma=1.0, bb=None, jit=0.0):
        """tone(x, y) ∈ [0, 1] — доля краски col; ширина = tone·sp·maxk."""
        if rings and isinstance(rings[0], tuple):
            rings = [rings]
        reg = Region(rings, holes)
        if not reg.rings:
            return
        bb = bb or reg.bb
        step = step or max(6.0, min(16.0, sp * 1.4))
        lines = fam_lines(fam, bb, sp)
        d = []
        seed = self.rnd.randint(0, 99999)
        for li, l in enumerate(lines):
            closed = bool(l) and l[-1] is None
            if closed:
                l = l[:-1] + [l[0]]
            pts = densify(l, step)
            # отбросить заведомо внешние
            xs = [p[0] for p in pts]; ys = [p[1] for p in pts]
            if max(xs) < bb[0] or min(xs) > bb[2] or max(ys) < bb[1] or min(ys) > bb[3]:
                continue
            if wob:
                pts = wobble(pts, wob, 80, seed + li)
            jw = 1.0 + (random.Random(seed + li * 7).uniform(-jit, jit) if jit else 0)
            runs = []
            cur = []
            prev_in = False
            for i, p in enumerate(pts):
                ins = reg.inside(p)
                w = 0.0
                if ins:
                    t = tone(p[0], p[1])
                    if gamma != 1.0 and t > 0:
                        t = t ** gamma
                    w = clamp(t) * sp * maxk * jw
                if ins and w >= minw:
                    if not cur and i > 0 and not prev_in:
                        # точная граница входа
                        q = self._edge(reg, pts[i - 1], p)
                        cur.append((q, w))
                    cur.append((p, w))
                else:
                    if cur:
                        if not ins:
                            q = self._edge(reg, pts[i - 1], p, inv=True)
                            cur.append((q, cur[-1][1]))
                        else:
                            # растаяло по тону — остриём
                            cur.append((p, 0.0))
                        runs.append(cur)
                        cur = []
                prev_in = ins
            if cur:
                runs.append(cur)
            for run in runs:
                if len(run) < 2:
                    continue
                if run[0][1] > 0 and not (len(run) > 1 and dist(run[0][0], run[1][0]) < 0.01):
                    pass
                P = [q for q, _ in run]
                W = [w for _, w in run]
                d.append(self._ribbon_var(P, W))
        if d:
            self._op('f', col, ''.join(d))

    @staticmethod
    def _edge(reg, a, b, inv=False):
        lo, hi = 0.0, 1.0
        for _ in range(7):
            m = (lo + hi) / 2
            q = (lerp(a[0], b[0], m), lerp(a[1], b[1], m))
            ins = reg.inside(q)
            if ins != inv:
                hi = m
            else:
                lo = m
        m = (lo + hi) / 2
        return (lerp(a[0], b[0], m), lerp(a[1], b[1], m))

    @staticmethod
    def _ribbon_var(P, W):
        n = len(P)
        L, R = [], []
        for i in range(n):
            a = P[max(i - 1, 0)]; b = P[min(i + 1, n - 1)]
            dx, dy = b[0] - a[0], b[1] - a[1]
            dd = math.hypot(dx, dy) or 1
            nx, ny = -dy / dd, dx / dd
            w = W[i] / 2
            L.append((P[i][0] + nx * w, P[i][1] + ny * w)); R.append((P[i][0] - nx * w, P[i][1] - ny * w))
        ring = simplify(L, TOL) + simplify(R[::-1], TOL)
        if area(ring) < 0:
            ring = ring[::-1]
        return enc(ring, True)

    # обрезка группы по области (clipPath) — для белой линии по силуэту
    def clip_begin(self, rings):
        cid = f'c{len(self.clips)}'
        d = ''.join(pd(r if area(r) > 0 else r[::-1], True) for r in rings if len(r) > 2)
        self.clips.append((cid, d))
        self.ops[self.L].append(['g<', cid, [], 0, cid])
        return cid

    def clip_end(self):
        self.ops[self.L].append(['g>', None, [], 0, 'end'])

    def wash(self, rings, pigment, op=0.3, soft=None):
        """Ручная раскраска (слой #wash, multiply).  soft — край растекается
        (радиальный градиент); по умолчанию мягкие все округлые пятна (> 12 точек)."""
        if rings and isinstance(rings[0], tuple):
            rings = [rings]
        if soft is None:
            soft = all(len(r) > 12 for r in rings)
        self.washes.append((rings, pigment, op, soft))

    # ───────── вывод ─────────
    def svg(self, pid):
        o = [f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {self.w} {self.h}" role="img" aria-labelledby="{pid}-t">',
             f'<title id="{pid}-t">{esc(self.title)}</title>']
        if self.desc:
            o.append(f'<desc>{esc(self.desc)}</desc>')
        o.append('<style>'
                 f'.k{{fill:{self.ink_c}}}.p{{fill:{self.paper_c}}}'
                 f'.ks{{fill:none;stroke:{self.ink_c};stroke-linecap:round;stroke-linejoin:round}}'
                 f'.ps{{fill:none;stroke:{self.paper_c};stroke-linecap:round;stroke-linejoin:round}}'
                 'svg:has(.L:target) .L:not(:target){display:none}'
                 '#wash{display:none;mix-blend-mode:multiply}#wash:target{display:inline}'
                 + ''.join(f'.w-{k}{{fill:{v}}}' for k, v in PIGMENTS.items()) +
                 '</style>')
        if self.clips:
            o.append('<defs>' + ''.join(f'<clipPath id="{c}"><path d="{d}"/></clipPath>' for c, d in self.clips) + '</defs>')
        for li in range(4):
            parts = []
            for kind, col, ds, w, extra in self.ops[li]:
                if kind == 'f':
                    parts.append(f'<path class="{col}" d="{"".join(ds)}"/>')
                elif kind == 's':
                    parts.append(f'<path class="{col}s" stroke-width="{fmt(w * Q)}" d="{"".join(ds)}"/>')
                elif kind == 'g<':
                    parts.append(f'<g clip-path="url(#{extra})">')
                elif kind == 'g>':
                    parts.append('</g>')
            if parts:
                o.append(f'<g id="l{li}" class="L" transform="scale(.5)">' + ''.join(parts) + '</g>')
        if self.washes:
            grads = []
            body = []
            for i, (rings, pig, op, soft) in enumerate(self.washes):
                if soft:
                    d = ''.join(pd(r, True) for r in rings)
                    grads.append(f'<radialGradient id="g{i}"><stop offset=".35" stop-color="{PIGMENTS[pig]}" stop-opacity="{op}"/>'
                                 f'<stop offset="1" stop-color="{PIGMENTS[pig]}" stop-opacity="0"/></radialGradient>')
                    body.append(f'<path fill="url(#g{i})" d="{d}"/>')
                else:
                    d = ''.join(pd(rough(r, 2.5, 18, 3), True) for r in rings)
                    body.append(f'<path class="w-{pig}" opacity="{op}" d="{d}"/>')
            o.append('<g id="wash" class="L" transform="scale(.5)">' + (f'<defs>{"".join(grads)}</defs>' if grads else '') + ''.join(body) + '</g>')
        o.append('</svg>')
        return '\n'.join(o) + '\n'


def esc(s):
    return s.replace('&', '&amp;').replace('<', '&lt;').replace('>', '&gt;').replace('"', '&quot;')

def out_dir():
    here = os.path.dirname(os.path.abspath(__file__))
    return os.environ.get('MK_ENGRAVE_OUT') or os.path.join(os.path.dirname(here), 'assets', 'Engravings')

def main(argv):
    here = os.path.dirname(os.path.abspath(__file__))
    sys.path.insert(0, os.path.join(here, 'engravings'))
    sys.path.insert(0, here)
    plates = importlib.import_module('plates').PLATES
    want = argv or list(plates)
    od = out_dir()
    os.makedirs(od, exist_ok=True)
    for pid in want:
        mod, fn = plates[pid]
        cut = getattr(importlib.import_module(mod), fn)()
        s = cut.svg(pid)
        with open(os.path.join(od, pid + '.svg'), 'w', encoding='utf-8') as f:
            f.write(s)
        print(f'{pid}: {len(s) / 1024:.1f} KB')

if __name__ == '__main__':
    main(sys.argv[1:])
