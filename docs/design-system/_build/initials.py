# -*- coding: utf-8 -*-
"""Генератор буквиц «Живой летописи».

Детерминированно строит SVG-буквицы для 33 кириллических и 26 латинских
прописных в четырёх стилях (островной, Уэссекс·Винчестер, северный «Урнес»,
романский) по правилам раздела README «Рукопись: буквицы, гравюры, орнамент».

Каркас буквы — контур Alegreya SC Bold (SIL OFL, fonts/), утолщённый и
обработанный геометрически (shapely). Весь орнамент — свой, процедурный:
плетёнка строится алгоритмом узловой сетки с переплетением «над-под»,
аканф, лоза, звериные головы — собственные рисунки в исторической манере.

Выход:
  assets/Initials/<стиль>/<вариант>/U+XXXX.svg  — самостоятельный файл буквы
  assets/Initials/<стиль>/<вариант>/sprite.svg   — спрайт <symbol> для игры
  assets/Initials/initials.json                  — манифест (ширина, профиль обтекания)
  assets/Initials/budget.md                      — отчёт о весе

Запуск:  python3 _build/initials.py   (нужны fontTools, brotli, shapely)
"""
import json, math, os, re, sys
from fontTools.ttLib import TTFont
from fontTools.pens.basePen import BasePen
from shapely.geometry import Polygon, MultiPolygon, LineString, Point, box, GeometryCollection
from shapely.ops import unary_union
from shapely import affinity

HERE = os.path.dirname(os.path.abspath(__file__))
DS = os.environ.get('MK_DS_OUT') or os.path.normpath(os.path.join(HERE, '..'))
FONT = os.path.join(HERE, '..', 'fonts', 'AlegreyaSC-Bold.woff2')
OUT = os.path.join(DS, 'assets', 'Initials')

CYR = 'АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯ'
LAT = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ'
LETTERS = CYR + LAT

# ───────────────────────── числа и пути ─────────────────────────

def n(v):
    """Компактное число с точностью 0,1."""
    v = round(v, 1)
    if v == int(v):
        return str(int(v))
    s = ('%.1f' % v)
    if s.startswith('0.'): s = s[1:]
    elif s.startswith('-0.'): s = '-' + s[2:]
    return s

def _join(nums):
    out = ''
    for i, s in enumerate(nums):
        if i and not s.startswith('-') and not (s.startswith('.') and '.' in nums[i-1]):
            out += ' '
        out += s
    return out

def ring_d(coords, close=True):
    """Кольцо → компактный путь с относительными координатами."""
    pts = [(round(x, 1), round(y, 1)) for x, y in coords]
    if close and len(pts) > 1 and pts[0] == pts[-1]:
        pts = pts[:-1]
    dd = []
    px, py = pts[0]
    d = 'M' + _join([n(px), n(py)])
    rel = []
    for x, y in pts[1:]:
        dx, dy = x - px, y - py
        if dx == 0 and dy == 0: continue
        rel += [n(dx), n(dy)]
        px, py = x, y
    if rel: d += 'l' + _join(rel)
    if close: d += 'z'
    return d

def polys(g):
    if g is None or g.is_empty: return []
    if isinstance(g, Polygon): return [g]
    if isinstance(g, (MultiPolygon, GeometryCollection)):
        r = []
        for x in g.geoms: r += polys(x)
        return r
    return []

def geom_d(g, tol=0.0):
    out = []
    for p in polys(g):
        if tol: p = p.simplify(tol)
        if p.is_empty or p.area < 0.3: continue
        out.append(ring_d(p.exterior.coords))
        for r in p.interiors:
            if Polygon(r).area >= 0.3: out.append(ring_d(r.coords))
    return ''.join(out)

def rings_d(g, tol=0.0, holes=True, outer=True, minlen=0):
    """Только кольца (для штрихов: контурные точки, проволока)."""
    out = []
    for p in polys(g):
        if tol: p = p.simplify(tol)
        rs = ([p.exterior] if outer else []) + (list(p.interiors) if holes else [])
        for r in rs:
            if r.length >= minlen: out.append(ring_d(r.coords))
    return ''.join(out)

def line_d(pts):
    return ring_d(pts, close=False)

def circle_d(x, y, r):
    return 'M%s %sa%s %s 0 1 0 %s 0a%s %s 0 1 0 %s 0' % (n(x - r), n(y), n(r), n(r), n(2*r), n(r), n(r), n(-2*r))

# ───────────────────────── глифы ─────────────────────────

class FlatPen(BasePen):
    def __init__(self, gs, steps=14):
        super().__init__(gs); self.rings = []; self.cur = []; self.steps = steps
    def _moveTo(self, p): self.cur = [p]
    def _lineTo(self, p): self.cur.append(p)
    def _curveToOne(self, p1, p2, p3):
        p0 = self.cur[-1]
        for i in range(1, self.steps + 1):
            t = i / self.steps; u = 1 - t
            self.cur.append((u**3*p0[0] + 3*u*u*t*p1[0] + 3*u*t*t*p2[0] + t**3*p3[0],
                             u**3*p0[1] + 3*u*u*t*p1[1] + 3*u*t*t*p2[1] + t**3*p3[1]))
    def _qCurveToOne(self, p1, p2):
        p0 = self.cur[-1]
        for i in range(1, self.steps + 1):
            t = i / self.steps; u = 1 - t
            self.cur.append((u*u*p0[0] + 2*u*t*p1[0] + t*t*p2[0], u*u*p0[1] + 2*u*t*p1[1] + t*t*p2[1]))
    def _closePath(self):
        if len(self.cur) > 2: self.rings.append(self.cur)
        self.cur = []
    _endPath = _closePath

_FONT = None
def glyph(ch):
    """Контур глифа в единицах шрифта, y вниз; базовая линия y=0, верх прописных y=-641."""
    global _FONT
    if _FONT is None: _FONT = TTFont(FONT)
    gs = _FONT.getGlyphSet(); name = _FONT.getBestCmap()[ord(ch)]
    pen = FlatPen(gs); gs[name].draw(pen)
    g = Polygon()
    for r in pen.rings:
        p = Polygon([(x, -y) for x, y in r]).buffer(0)
        g = g.symmetric_difference(p)
    return g.buffer(0)

# ───────────────────────── плетёнка ─────────────────────────

def knot_strands(NX, NY, breaks=()):
    """Узловая сетка (метод «бильярда»): точки (x, y) с нечётной x+y, ход по диагоналям.

    На границе прямоугольника [0..NX]×[0..NY] и в точках разрывов лента поворачивает.
    breaks — {(x, y): 'h' | 'v'}: горизонтальный разрыв отражает dy, вертикальный — dx.
    Возвращает список замкнутых лент: [(точки, флаги поворота)] и словарь пересечений
    (x, y) → номер ленты, идущей сверху (правило чередования «над-под» по чётности x).
    """
    breaks = dict(breaks)
    seen = set(); strands = []
    starts = [(x, y) for y in range(NY + 1) for x in range(NX + 1) if (x + y) % 2 == 1]
    for sx, sy in starts:
        for d0 in ((1, 1), (1, -1), (-1, 1), (-1, -1)):
            if ((sx, sy), d0) in seen: continue
            # пропустить стартовое направление, ведущее за край
            if not (0 <= sx + d0[0] <= NX and 0 <= sy + d0[1] <= NY): continue
            x, y = sx, sy; dx, dy = d0; pts = []; turns = []
            for _ in range(4 * (NX + 1) * (NY + 1) + 8):
                if ((x, y), (dx, dy)) in seen: break
                seen.add(((x, y), (dx, dy)))
                pts.append((x, y))
                # поворот в этой точке?
                ndx, ndy = dx, dy; turned = False
                b = breaks.get((x, y))
                if b == 'h': ndy = -dy; turned = True
                elif b == 'v': ndx = -dx; turned = True
                if not (0 <= x + ndx <= NX): ndx = -ndx; turned = True
                if not (0 <= y + ndy <= NY): ndy = -ndy; turned = True
                turns.append(turned)
                # помечаем и обратное прохождение, чтобы не обходить ленту дважды
                seen.add(((x, y), (-ndx, -ndy)))
                x, y, dx, dy = x + ndx, y + ndy, ndx, ndy
            if len(pts) > 2: strands.append((pts, turns))
    over = {}
    for si, (pts, turns) in enumerate(strands):
        for i, (x, y) in enumerate(pts):
            if turns[i]: continue
            nxp = pts[(i + 1) % len(pts)]
            sdx, sdy = nxp[0] - x, nxp[1] - y
            slope_pos = (sdx * sdy) > 0
            is_over = (x % 2 == 0) == slope_pos
            if is_over: over[(x, y)] = (si, (sdx, sdy))
    return strands, over

def knot_paths(NX, NY, X0, Y0, W, H, breaks=()):
    """Геометрия узла в прямоугольнике (X0, Y0, W, H): пути лент и отрезки «над»."""
    strands, over = knot_strands(NX, NY, breaks)
    sx, sy = W / NX, H / NY
    T = lambda p: (X0 + p[0] * sx, Y0 + p[1] * sy)
    loops = []
    for pts, turns in strands:
        m = len(pts); d = ''
        mids = [((pts[i][0] + pts[(i+1) % m][0]) / 2, (pts[i][1] + pts[(i+1) % m][1]) / 2) for i in range(m)]
        a = T(mids[-1]); d = 'M%s %s' % (n(a[0]), n(a[1]))
        for i in range(m):
            c = T(pts[i]); e = T(mids[i])
            if turns[i]:
                d += 'Q%s %s %s %s' % (n(c[0]), n(c[1]), n(e[0]), n(e[1]))
            else:
                d += 'L%s %s' % (n(e[0]), n(e[1]))
        loops.append(d + 'z')
    segs = {}
    for (x, y), (si, (dx, dy)) in over.items():
        a = T((x - dx * .5, y - dy * .5)); b = T((x + dx * .5, y + dy * .5))
        segs.setdefault(si, []).append('M%s %sL%s %s' % (n(a[0]), n(a[1]), n(b[0]), n(b[1])))
    return loops, segs

# ───────────────────────── общие примитивы ─────────────────────────

def extreme(g, wx, wy):
    """Точка контура с минимальным wx·x + wy·y."""
    best = None
    for p in polys(g):
        for x, y in p.exterior.coords:
            v = wx * x + wy * y
            if best is None or v < best[0]: best = (v, x, y)
    return best[1], best[2]

def place(g, cx, cy, maxw, maxh):
    """Вписать геометрию в прямоугольник с центром (cx, cy)."""
    x0, y0, x1, y1 = g.bounds
    s = min(maxw / (x1 - x0), maxh / (y1 - y0))
    g = affinity.scale(g, s, s, origin=(0, 0))
    x0, y0, x1, y1 = g.bounds
    return affinity.translate(g, cx - (x0 + x1) / 2, cy - (y0 + y1) / 2), s

def letter_shape(ch, H, cx, cy, maxw, grow, tol=0.12, angular=0.0, base=None):
    """Форма буквы: глиф (или base) вписан по высоте прописных H и утолщён на grow."""
    g = base if base is not None else glyph(ch)
    x0, y0, x1, y1 = g.bounds
    s = min(H / 641.0, H * 1.04 / (y1 - y0))   # с выносными — вся буква не выше 1,04 H
    if (x1 - x0) * s > maxw: s = maxw / (x1 - x0)
    g = affinity.scale(g, s, s, origin=(0, 0))
    x0, y0, x1, y1 = g.bounds
    # по вертикали: прописные — по центру, буква с выносным — по габариту
    g = affinity.translate(g, cx - (x0 + x1) / 2, cy - (y0 + max(y1, 0)) / 2 if y1 < 30 * s else cy - H * .05 - (y0 + y1) / 2)
    if grow: g = g.buffer(grow, join_style=2, mitre_limit=2.2)
    if angular: g = g.simplify(angular).buffer(0)
    return g.simplify(tol).buffer(0)

def holes_of(g):
    out = []
    for p in polys(g):
        for r in p.interiors: out.append(Polygon(r))
    return sorted(out, key=lambda q: -q.area)

def tag(name, attrs, inner=None):
    a = ''.join(' %s="%s"' % (k.replace('_', '-'), v) for k, v in attrs.items() if v is not None)
    return '<%s%s/>' % (name, a) if inner is None else '<%s%s>%s</%s>' % (name, a, inner, name)

def P(d, **kw):
    return tag('path', dict(d=d, **kw)) if d else ''

def V(name):
    return 'var(--%s)' % name

# ───────────────────────── форма буквы и диакритика ─────────────────────────

BASE_OF = {'Ё': 'Е', 'Й': 'И'}

def shape_for(ch, H, cx, cy, maxw, grow, angular=0.0, mark_room=0.13):
    """Буква с учётом Ё/Й: базовая буква ниже, место сверху — под знак в стиле."""
    if ch in BASE_OF:
        Hs = H * (1 - mark_room)
        L = letter_shape(BASE_OF[ch], Hs, cx, cy + H * mark_room / 2, maxw, grow, angular=angular)
        x0, y0, x1, y1 = L.bounds
        return L, ('dots' if ch == 'Ё' else 'breve', (x0 + x1) / 2, y0 - H * mark_room * .55, (x1 - x0))
    return letter_shape(ch, H, cx, cy, maxw, grow, angular=angular), None

def is_wide(ch):
    g = glyph(BASE_OF.get(ch, ch)); x0, y0, x1, y1 = g.bounds
    return (x1 - x0) / 641.0 > 1.22

# ───────────────────────── островной стиль ─────────────────────────

INS_DEFS = (
    # голова собаки-зверя: морда вправо, точка укуса — (0,0)
    '<symbol id="mki-ins-head" viewBox="-38 -16 44 26" overflow="visible">'
    '<path d="M-22-7C-28-14-37-9-34-2-32 3-26 1-28-3" fill="none" stroke="var(--illum-insular-line)" stroke-width="4.2" stroke-linecap="round"/>'
    '<path d="M-22-7C-28-14-37-9-34-2-32 3-26 1-28-3" fill="none" stroke="var(--illum-insular-fill-alt)" stroke-width="2.2" stroke-linecap="round"/>'
    '<path d="M0-2C-4-5-9-6-12-6.5-14-11.5-20-12.5-23.5-8.5-26.5-4.5-25.5 2-21 5-17 7.5-12 6.2-9 4.6-6 3.6-3 3.6 0 3 2.5 2 2.5-1 0-2Z" fill="var(--illum-insular-fill)" stroke="var(--illum-insular-line)" stroke-width="1.6" stroke-linejoin="round"/>'
    '<path d="M0-2C2.5-4.5 5-2 2.6.2" fill="none" stroke="var(--illum-insular-line)" stroke-width="1.4" stroke-linecap="round"/>'
    '<path d="M-21-8C-17-10.5-13.5-8-12.5-6.5M-23 1.5C-19 5-15 4.6-12 3.6" fill="none" stroke="var(--pigment-lime-white)" stroke-width=".8" stroke-linecap="round" opacity=".7"/>'
    '<path d="M1.5.5-11 1.2" stroke="var(--illum-insular-line)" stroke-width="1.3" stroke-linecap="round"/>'
    '<path d="M-2.5.6-1.6 2.4-.7.6ZM-6 .8-5.1 2.6-4.2.8Z" fill="var(--pigment-lime-white)"/>'
    '<circle cx="-16" cy="-2.6" r="3.2" fill="var(--illum-insular-line)"/><circle cx="-16" cy="-2.6" r="1.8" fill="var(--illum-insular-body)"/>'
    '<circle cx="-16.6" cy="-3.3" r=".6" fill="var(--pigment-lime-white)"/>'
    '</symbol>'
    # трубчатая спираль-трискель для хвостов
    '<symbol id="mki-ins-spiral" viewBox="-12 -12 24 24" overflow="visible">'
    '<path d="M0 0C2-2 5 0 3 3S-4 5-5 0 0-8 5-6 10 3 6 8" fill="none" stroke="var(--illum-insular-line)" stroke-width="4" stroke-linecap="round"/>'
    '<path d="M0 0C2-2 5 0 3 3S-4 5-5 0 0-8 5-6 10 3 6 8" fill="none" stroke="var(--illum-insular-fill-alt)" stroke-width="2" stroke-linecap="round"/>'
    '<circle r="1.6" fill="var(--illum-insular-body)" stroke="var(--illum-insular-line)" stroke-width=".8"/>'
    '</symbol>'
)

def panels(Pn, ncuts=2, gap=1.4):
    """Разрезать внутреннюю область штрихов на панели горизонталями по самым узким местам."""
    x0, y0, x1, y1 = Pn.bounds; H = y1 - y0
    cuts = []
    targets = [(.30, .44), (.58, .72)] if ncuts == 2 else [(.42, .58)]
    for a, b in targets:
        best = None
        for i in range(15):
            y = y0 + H * (a + (b - a) * i / 14)
            L = Pn.intersection(LineString([(x0 - 1, y), (x1 + 1, y)])).length
            if L <= 0: continue
            if best is None or L < best[0] - 0.01: best = (L, y)
        if best: cuts.append(best[1])
    pieces = Pn
    for y in cuts:
        pieces = pieces.difference(box(x0 - 2, y - gap / 2, x1 + 2, y + gap / 2))
    return polys(pieces), cuts

def inscribed_rect(comp, step=.5):
    """Наибольший (приближённо) прямоугольник внутри панели: сжимаем габарит со стороны, где он больше всего выходит."""
    x0, y0, x1, y1 = comp.bounds
    for _ in range(200):
        if x1 - x0 < 4 or y1 - y0 < 4: return None
        r = box(x0, y0, x1, y1)
        out = r.difference(comp).area
        if out < .004 * r.area: return (x0, y0, x1, y1)
        sides = [comp_out(comp, box(x0, y0, x0 + 1.2, y1)), comp_out(comp, box(x1 - 1.2, y0, x1, y1)),
                 comp_out(comp, box(x0, y0, x1, y0 + 1.2)), comp_out(comp, box(x0, y1 - 1.2, x1, y1))]
        i = max(range(4), key=lambda j: sides[j])
        if i == 0: x0 += step
        elif i == 1: x1 -= step
        elif i == 2: y0 += step
        else: y1 -= step
    return None

def comp_out(comp, strip):
    return strip.difference(comp).area / max(strip.area, 1e-6)

def knot_fill(comp, uid, k, colors, ground):
    """Плетёнка внутри панели comp: узел по её габариту, обрезанный по форме."""
    x0, y0, x1, y1 = comp.bounds; W, H = x1 - x0, y1 - y0
    g = 4.6
    NX = max(2, int(round(W / g / 2)) * 2); NY = max(2, int(round(H / g / 2)) * 2)
    breaks = {}
    if NX >= 4 and NY >= 6:   # разрывы для узора «восьмёрками»
        for y in range(3, NY - 1, 4):
            x = NX // 2
            if (x + y) % 2: breaks[(x, y)] = 'v'
    loops, segs = knot_paths(NX, NY, x0, y0, W, H, breaks)
    sx, sy = W / NX, H / NY
    w = max(2.0, 0.6 * min(sx, sy) * 1.2)
    cid = 'mki-ins-%s-c%d' % (uid, k)
    out = tag('clipPath', {'id': cid}, P(geom_d(comp)))
    inner = P(geom_d(comp), fill=ground)
    inner += P(''.join(loops), fill='none', stroke=V('illum-insular-line'), stroke_width=n(w + 1.5))
    by_col = {}
    for i, d in enumerate(loops): by_col.setdefault(colors[i % len(colors)], []).append(d)
    for c, ds in by_col.items():
        inner += P(''.join(ds), fill='none', stroke=c, stroke_width=n(w))
    allseg = ''.join(''.join(v) for v in segs.values())
    inner += P(allseg, fill='none', stroke=V('illum-insular-line'), stroke_width=n(w + 2.8))
    sc = {}
    for si, v in segs.items(): sc.setdefault(colors[si % len(colors)], []).extend(v)
    for c, ds in sc.items():
        inner += P(''.join(ds), fill='none', stroke=c, stroke_width=n(w))
    return out, tag('g', {'clip-path': 'url(#%s)' % cid}, inner)

def build_insular(ch, uid):
    W = 125 if is_wide(ch) else 100
    L, mark = shape_for(ch, 72, W / 2 + 3, 55, W - 31, 2.7, angular=0.45)
    defs = []; body = []
    line, bodyc = V('illum-insular-line'), V('illum-insular-body')
    # контурные точки сурика
    halo = L.buffer(4.4, join_style=1).simplify(0.3)
    body.append(tag('g', {'id': 'insular-%s-dots' % uid},
        P(rings_d(halo, holes=False), fill='none', stroke=V('illum-insular-accent'), stroke_width='2.6',
          stroke_linecap='round', stroke_dasharray='0 4.7')))
    # контрформа: самая большая чаша — индиго
    hs = [h for h in holes_of(L) if h.area > 30]
    if hs:
        body.append(tag('g', {'id': 'insular-%s-ground' % uid},
            P(geom_d(hs[0]), fill=V('pigment-woad')) +
            P(rings_d(hs[0].buffer(-3.2, join_style=1)), fill='none', stroke=V('illum-insular-accent'),
              stroke_width='1.8', stroke_linecap='round', stroke_dasharray='0 3.6')))
    # тело: золото-аурипигмент с чернильным контуром
    body.append(tag('g', {'id': 'insular-%s-body' % uid},
        tag('g', dict(fill=bodyc, stroke=line, stroke_width='3', stroke_linejoin='round', paint_order='stroke'), P(geom_d(L), id='insular-%s-letter' % uid, pathLength='1'))))
    Pn = L.buffer(-2.9, join_style=2)
    parts, cuts = panels(Pn)
    palettes = [[V('illum-insular-body'), V('illum-insular-fill')], [V('illum-insular-body')], [V('illum-insular-fill'), V('illum-insular-accent')]]
    fills = []
    k = 0
    for comp in sorted(parts, key=lambda c: (round(c.bounds[1]), c.bounds[0])):
        if comp.area < 14: continue
        x0, y0, x1, y1 = comp.bounds
        band = 0 if not cuts else sum(1 for c in cuts if (y0 + y1) / 2 > c)
        fills.append(P(geom_d(comp), fill=V('illum-insular-fill-alt') if band == 1 else bodyc))
        r = inscribed_rect(comp)
        if r is not None and min(r[2] - r[0], r[3] - r[1]) >= 5.5 and (r[2] - r[0]) * (r[3] - r[1]) >= 50:
            cp, g = knot_fill(box(*r), uid, k, palettes[band % 3], line); k += 1
            defs.append(cp); fills.append(g)
            fills.append(P(rings_d(box(*r)), fill='none', stroke=line, stroke_width='.9'))
        elif comp.area > 40:
            inner = comp.buffer(-2.2, join_style=1)
            if not inner.is_empty and band == 1:
                fills.append(P(rings_d(inner, minlen=8), fill='none', stroke=V('illum-insular-body'), stroke_width='1.5',
                               stroke_linecap='round', stroke_dasharray='0 3.4'))
        fills.append(P(rings_d(comp), fill='none', stroke=line, stroke_width='.9'))
    body.append(tag('g', {'id': 'insular-%s-fill' % uid}, ''.join(fills)))
    # звериная голова у верхнего левого окончания и спираль у нижнего правого
    hx, hy = extreme(L, 1, .75)
    tx, ty = extreme(L, -1, -.85)
    c = L.centroid; ang = math.degrees(math.atan2(c.y - hy, c.x - hx))
    orn = ('<use href="#mki-ins-head" x="-38" y="-16" width="44" height="26" transform="translate(%s %s) rotate(%s) scale(.7)"/>'
           % (n(hx + 2.5), n(hy + 2.5), n(ang)))
    orn += ('<use href="#mki-ins-spiral" x="-12" y="-12" width="24" height="24" transform="translate(%s %s) scale(.8)"/>'
            % (n(tx + 1), n(ty)))
    if mark:
        kind, mx, my, mw = mark
        if kind == 'dots':
            orn += ''.join(P(circle_d(mx + s * 8, my, 2.6), fill=V('illum-insular-accent'), stroke=line, stroke_width='1') for s in (-1, 1))
        else:
            orn += P('M%s %sQ%s %s %s %s' % (n(mx - 11), n(my - 3), n(mx), n(my + 5), n(mx + 11), n(my - 3)),
                     fill='none', stroke=line, stroke_width='4.4', stroke_linecap='round')
            orn += P('M%s %sQ%s %s %s %s' % (n(mx - 11), n(my - 3), n(mx), n(my + 5), n(mx + 11), n(my - 3)),
                     fill='none', stroke=V('illum-insular-accent'), stroke_width='2.2', stroke_linecap='round')
    body.append(tag('g', {'id': 'insular-%s-ornament' % uid}, orn))
    full = unary_union([L.buffer(5.5), Point(hx, hy).buffer(9)])
    return W, ''.join(defs), ''.join(body), full

# ───────────────────────── золото ─────────────────────────

GLINT = 'M0-3.2.7-.7 3.2 0 .7.7 0 3.2-.7.7-3.2 0-.7-.7Z'

def gold(S, pfx, line, outline=2.4, rim=1.3, punch=True, glint=True, pid=None):
    """Полированное сусальное золото: контур, косой отблеск, жёсткие кромки блика и тени, чеканка."""
    out = tag('g', {'fill': 'url(#%s-gold)' % pfx, 'stroke': line, 'stroke-width': n(outline), 'stroke-linejoin': 'round',
                    'paint-order': 'stroke'}, P(geom_d(S), id=pid, pathLength='1' if pid else None))
    sh = S.difference(affinity.translate(S, -rim, -rim)).buffer(-.05)
    hl = S.difference(affinity.translate(S, rim * .8, rim * .8)).buffer(-.05)
    out += P(geom_d(sh, .15), fill=V('pigment-gold-shadow'))
    out += P(geom_d(hl, .15), fill=V('pigment-gold-light'))
    if punch:
        core = S.buffer(-2.7, join_style=1)
        if not core.is_empty:
            out += P(rings_d(core, .1, minlen=10), fill='none', stroke=V('pigment-gold-shadow'), stroke_width='.9',
                     stroke_linecap='round', stroke_dasharray='0 2.4', opacity='.85')
    if glint:
        gx, gy = extreme(S.buffer(-2.2) if not S.buffer(-2.2).is_empty else S, 1, .8)
        out += P(GLINT, transform='translate(%s %s)' % (n(gx + .6), n(gy + .6)), fill=V('pigment-lime-white'))
    return out

def free_circles(free, rmax, rmin, maxn=8, step=2.0):
    """Жадная укладка кругов в свободное поле (под завитки лозы)."""
    out = []
    x0, y0, x1, y1 = free.bounds
    region = free
    r = rmax
    while r >= rmin and len(out) < maxn:
        core = region.buffer(-r)
        best = None
        if not core.is_empty:
            # выбираем точку ядра, самую далёкую от уже поставленных кругов
            pts = []
            yy = y0
            while yy <= y1:
                xx = x0
                while xx <= x1:
                    if core.contains(Point(xx, yy)): pts.append((xx, yy))
                    xx += step
                yy += step
            for cp in polys(core):
                q = cp.representative_point(); pts.append((q.x, q.y))
            if pts:
                best = max(pts, key=lambda p: min([math.hypot(p[0] - c[0], p[1] - c[1]) - c[2] for c in out] + [99]) + 0.001 * p[0])
        if best:
            out.append((best[0], best[1], r))
            region = region.difference(Point(best).buffer(r + 1.2))
        else:
            r -= 1.0
    return out

def spiral_pts(A, C, r, turns=1.15, cw=True, k=15):
    """Побег: от точки A на букве к центру C, закручиваясь спиралью радиуса r."""
    a0 = math.atan2(A[1] - C[1], A[0] - C[0])
    sgn = 1 if cw else -1
    pts = [A]
    for i in range(1, k + 1):
        t = i / k
        ang = a0 + sgn * t * turns * 2 * math.pi
        rr = r * (1 - .78 * t)
        # плавный вход: первые точки тянутся от A
        bx, by = C[0] + rr * math.cos(ang), C[1] + rr * math.sin(ang)
        pts.append((bx, by))
    return pts

def smooth_d(pts):
    """Гладкая кривая через точки (квадратичные сегменты через середины)."""
    d = 'M%s %s' % (n(pts[0][0]), n(pts[0][1]))
    for i in range(1, len(pts) - 1):
        mx, my = (pts[i][0] + pts[i + 1][0]) / 2, (pts[i][1] + pts[i + 1][1]) / 2
        d += 'Q%s %s %s %s' % (n(pts[i][0]), n(pts[i][1]), n(mx), n(my))
    d += 'L%s %s' % (n(pts[-1][0]), n(pts[-1][1]))
    return d

# ───────────────────────── романский стиль ─────────────────────────

ROM_DEFS = (
    # белильная филигрань: тройки точек в шахматном порядке и волосные завитки
    '<pattern id="mki-rom-fil" width="15" height="15" patternUnits="userSpaceOnUse">'
    '<g fill="var(--illum-romanesque-accent)"><circle cx="3.5" cy="2.9" r=".65"/><circle cx="2.7" cy="4.2" r=".65"/><circle cx="4.3" cy="4.2" r=".65"/>'
    '<circle cx="11" cy="10.4" r=".65"/><circle cx="10.2" cy="11.7" r=".65"/><circle cx="11.8" cy="11.7" r=".65"/></g>'
    '<path d="M6.5 8.5c1.4-1.6 3.4-1 3 .6-.3.9-1.4.8-1.3 0" fill="none" stroke="var(--illum-romanesque-accent)" stroke-width=".4" opacity=".7"/>'
    '</pattern>'
    # трилистник-бутон на конце побега: смотрит вдоль +x
    '<symbol id="mki-rom-leaf" viewBox="-6 -6 12 12" overflow="visible">'
    '<path d="M-1 0C-1-3 2-4.6 3.4-3 4.6-1.6 3-.4 1.6 0 3 .4 4.6 1.6 3.4 3 2 4.6-1 3-1 0Z" fill="var(--illum-romanesque-fill-alt)" stroke="var(--illum-romanesque-line)" stroke-width=".8" stroke-linejoin="round"/>'
    '<path d="M.2 0 3 0" stroke="var(--pigment-gold-light)" stroke-width=".6" stroke-linecap="round"/>'
    '<circle cx="-1.4" cy="0" r="1.3" fill="var(--pigment-gold)" stroke="var(--illum-romanesque-line)" stroke-width=".6"/>'
    '</symbol>'
    '<symbol id="mki-rom-leaf2" viewBox="-6 -6 12 12" overflow="visible">'
    '<path d="M-1.4 0C-.4-3.4 3-4.4 4.6-2.2 3.2-1.6 2.2-.8 2.2 0 2.2.8 3.2 1.6 4.6 2.2 3 4.4-.4 3.4-1.4 0Z" fill="var(--illum-romanesque-fill)" stroke="var(--illum-romanesque-line)" stroke-width=".8" stroke-linejoin="round"/>'
    '<path d="M-.6 0C1-1.6 2.4-2 3.2-2M-.6 0C1 1.6 2.4 2 3.2 2" fill="none" stroke="var(--illum-romanesque-accent)" stroke-width=".5"/>'
    '</symbol>'
)

def rom_frame(W):
    pfx = 'mki-rom'; line = V('illum-romanesque-line')
    fr = box(1.6, 1.6, W - 1.6, 98.4); inner = box(7.2, 7.2, W - 7.2, 92.8)
    frame = fr.difference(box(4.4, 4.4, W - 4.4, 95.6))
    f = P(geom_d(box(4.4, 4.4, W - 4.4, 95.6).difference(inner)), fill=V('illum-romanesque-fill-alt'))
    f += P(rings_d(box(5.8, 5.8, W - 5.8, 94.2)), fill='none', stroke=V('illum-romanesque-accent'), stroke_width='1.2',
           stroke_linecap='round', stroke_dasharray='0 3.1')
    f += gold(frame, pfx, line, outline=1.6, rim=.8, punch=False, glint=False)
    f += P(rings_d(inner), fill='none', stroke=line, stroke_width='.8')
    for cx, cy in ((4.4, 4.4), (W - 4.4, 4.4), (4.4, 95.6), (W - 4.4, 95.6)):
        sq = box(cx - 4, cy - 4, cx + 4, cy + 4)
        f += gold(sq, pfx, line, outline=1.2, rim=.7, punch=False, glint=False)
        f += P(circle_d(cx, cy, 1.9), fill=V('illum-romanesque-fill-alt'), stroke=line, stroke_width='.6')
        f += P(circle_d(cx - .5, cy - .5, .6), fill=V('illum-romanesque-accent'))
    return '<g id="mki-rom-frame%d">%s</g>' % (W, f)

def build_romanesque(ch, uid):
    W = 125 if is_wide(ch) else 100
    pfx = 'mki-rom'
    line = V('illum-romanesque-line')
    fr = box(1.6, 1.6, W - 1.6, 98.4)
    inner = box(7.2, 7.2, W - 7.2, 92.8)
    L, mark = shape_for(ch, 60, W / 2, 51, W - 24, 2.2)
    body = []
    # фон: ультрамарин с белильной филигранью, контрформы — ярь-медянка
    g = P(geom_d(inner), fill=V('illum-romanesque-ground')) + P(geom_d(inner), fill='url(#mki-rom-fil)')
    hs = [h for h in holes_of(L) if h.area > 20]
    if hs:
        g += P(''.join(geom_d(h) for h in hs), fill=V('illum-romanesque-fill'))
    body.append(tag('g', {'id': 'romanesque-%s-ground' % uid}, g))
    body.append(tag('g', {'id': 'romanesque-%s-frame' % uid}, '<use href="#mki-rom-frame%d"/>' % W))
    # лоза: побеги растут из буквы и закручиваются в свободном поле
    free = inner.buffer(-1.5).difference(L.buffer(2.2))
    circles = free_circles(free, 12.5, 6.5, maxn=6)
    stems_ink, stems, leaves = '', '', ''
    for i, (cx, cy, r) in enumerate(circles):
        Lb = L.boundary
        A = Lb.interpolate(Lb.project(Point(cx, cy)))
        A = (A.x, A.y)
        cw = (i % 2 == 0)
        pts = spiral_pts(A, (cx, cy), r - 2.2, turns=1.05 if r > 8 else .85, cw=cw)
        d = smooth_d(pts)
        stems_ink += d; stems += d
        ex, ey = pts[-1]; px, py = pts[-3]
        ang = math.degrees(math.atan2(ey - py, ex - px))
        leaves += '<use href="#%s" x="-6" y="-6" width="12" height="12" transform="translate(%s %s) rotate(%s) scale(%s)"/>' % (
            'mki-rom-leaf' if i % 2 == 0 else 'mki-rom-leaf2', n(ex), n(ey), n(ang), n(.6 + r * .055))
        # боковой листок на внешнем витке
        j = len(pts) // 3
        bx, by = pts[j]; qx, qy = pts[j + 1]
        a2 = math.degrees(math.atan2(qy - by, qx - bx)) + (-70 if cw else 70)
        if r > 8:
            leaves += '<use href="#mki-rom-leaf2" x="-6" y="-6" width="12" height="12" transform="translate(%s %s) rotate(%s) scale(.5)"/>' % (n(bx), n(by), n(a2))
    vid = 'mki-rom-%s-v' % uid
    vdef = P(stems, id=vid) if stems else ''
    vine = ('<use href="#%s" fill="none" stroke="%s" stroke-width="3.3" stroke-linecap="round"/>'
            '<use href="#%s" fill="none" stroke="%s" stroke-width="1.9" stroke-linecap="round"/>'
            '<use href="#%s" fill="none" stroke="%s" stroke-width=".45" stroke-linecap="round" opacity=".55" transform="translate(-.35 -.35)"/>'
            % (vid, line, vid, V('illum-romanesque-fill'), vid, V('pigment-lime-white'))) if stems else ''
    vine += leaves
    body.append(tag('g', {'id': 'romanesque-%s-ornament' % uid, 'clip-path': None}, vine))
    # буква: золото с прорезью киновари
    b = gold(L, pfx, line, punch=False, pid='romanesque-%s-letter' % uid)
    slit = L.buffer(-3.4, join_style=2)
    if not slit.is_empty:
        b += P(rings_d(slit, .1, minlen=6), fill='none', stroke=V('illum-romanesque-fill-alt'), stroke_width='1.1')
    if mark:
        kind, mx, my, mw = mark
        if kind == 'dots':
            for sx in (-1, 1):
                b += P(circle_d(mx + sx * 8, my, 2.4), fill=V('illum-romanesque-accent'), stroke=line, stroke_width='.9')
        else:
            arc = LineString([(mx - 10 + 20 * t / 12, my - 2 + 4.5 * math.sin(math.pi * t / 12)) for t in range(13)]).buffer(1.7, cap_style=1)
            b += gold(arc, pfx, line, outline=1.4, rim=.7, punch=False, glint=False)
    body.append(tag('g', {'id': 'romanesque-%s-body' % uid}, b))
    return W, vdef, ''.join(body), fr

# ───────────────────────── Уэссекс · Винчестер ─────────────────────────

WES_DEFS = (
    # лист аканфа: основание в (0,0), смотрит вдоль +x, завиток вверх; цвет — --mk-leaf
    '<symbol id="mki-wes-leaf" viewBox="-2 -14 30 19" overflow="visible">'
    '<path d="M0 0C2-4 6-6 9-5.5 9.5-8.5 12.5-10 14.5-8.5 15.5-11 19-12 20.5-10 22.5-11.5 25.8-10 25.2-6.8 24.6-4.2 21.4-3.8 21-5.8 20-4 18.5-3 17-3.5 17.5-1 15.5 1 13.5 0 12 2.5 7.5 3 5 1.5 3 3 .5 2.5 0 0Z" '
    'fill="var(--mk-leaf,var(--illum-wessex-fill))" stroke="var(--illum-wessex-line)" stroke-width=".9" stroke-linejoin="round"/>'
    '<path d="M.6 .8C6 0 12-1.6 17-3.5 17.5-1 15.5 1 13.5 0 12 2.5 7.5 3 5 1.5 3 3 .5 2.5.6.8Z" fill="var(--illum-wessex-line)" opacity=".3"/>'
    '<path d="M3-3C5.5-5 8-5.6 9.6-5.4M11-8.2C12.4-9.4 13.6-9.2 14.2-8.6M16.4-10.4C18-11.4 19.4-11 20-10.2M22.4-10.4C24-10.6 25-9.4 24.8-7.8" fill="none" stroke="var(--pigment-lime-white)" stroke-width="1.1" stroke-linecap="round" opacity=".6"/>'
    '<path d="M1 .3C6-1.4 13-4.4 22.6-7.4" fill="none" stroke="var(--pigment-lime-white)" stroke-width=".7" stroke-linecap="round"/>'
    '<path d="M9-5.5 11.6-4.6M14.5-8.5 16.4-5.8M20.5-10 21-7.4" fill="none" stroke="var(--illum-wessex-line)" stroke-width=".6" stroke-linecap="round" opacity=".7"/>'
    '</symbol>'
    '<symbol id="mki-wes-berry" viewBox="-3 -3 6 6" overflow="visible">'
    '<circle r="2.1" fill="var(--illum-wessex-accent)" stroke="var(--illum-wessex-line)" stroke-width=".7"/>'
    '<circle cx="-.7" cy="-.7" r=".6" fill="var(--pigment-lime-white)"/></symbol>'
)

def leaf(x, y, ang, sc=1.0, col=None, flip=False):
    st = ' style="--mk-leaf:var(--%s)"' % col if col else ''
    fl = ' scale(1 -1)' if flip else ''
    return '<use href="#mki-wes-leaf" x="-2" y="-14" width="30" height="19"%s transform="translate(%s %s) rotate(%s) scale(%s)%s"/>' % (
        st, n(x), n(y), n(ang), n(sc), fl)

def berry(x, y, sc=1.0):
    return '<use href="#mki-wes-berry" x="-3" y="-3" width="6" height="6" transform="translate(%s %s) scale(%s)"/>' % (n(x), n(y), n(sc))

def cluster(x, y, ang, sc=1.0, berries=True):
    """Пучок аканфа: три листа веером и ягоды."""
    o = leaf(x, y, ang - 42, sc * .85, 'illum-wessex-fill-alt', flip=True)
    o += leaf(x, y, ang + 42, sc * .85, 'illum-wessex-fill-alt')
    o += leaf(x, y, ang + 8, sc)
    if berries:
        r = 21 * sc; a = math.radians(ang)
        for da in (-22, 22):
            b = math.radians(ang + da)
            o += berry(x + r * math.cos(b), y + r * math.sin(b), sc * .9)
    return o

def wes_frame(W):
    pfx = 'mki-wes'; line = V('illum-wessex-line')
    o = 8.5
    outer = box(o, o, W - o, 100 - o).difference(box(o + 3.2, o + 3.2, W - o - 3.2, 100 - o - 3.2))
    inner = box(o + 5.6, o + 5.6, W - o - 5.6, 100 - o - 5.6).difference(box(o + 8.6, o + 8.6, W - o - 8.6, 100 - o - 8.6))
    f = P(geom_d(box(o + 8.6, o + 8.6, W - o - 8.6, 100 - o - 8.6)), fill='var(--mk-ini-ground,var(--illum-wessex-ground))')
    f += P(geom_d(box(o + 3.2, o + 3.2, W - o - 3.2, 100 - o - 3.2).difference(box(o + 5.6, o + 5.6, W - o - 5.6, 100 - o - 5.6))), fill=V('illum-wessex-accent'))
    f += P(rings_d(box(o + 4.4, o + 4.4, W - o - 4.4, 100 - o - 4.4)), fill='none', stroke=V('pigment-lime-white'), stroke_width='.9',
           stroke_linecap='round', stroke_dasharray='0 2.6')
    f += gold(outer.union(inner), pfx, line, outline=1.4, rim=.8, punch=False, glint=False)
    # листья, обвивающие штанги посередине сторон
    c = o + 4.4
    deco = ''
    for (x, y, a) in ((W / 2, c, 0), (W / 2, 100 - c, 180), (c, 50, 90), (W - c, 50, -90)):
        # листья лежат вдоль штанг и обвивают их, расходясь от ягоды
        deco += leaf(x, y, a + 180 + 12, .66, None, flip=(a in (0, 180)))
        deco += leaf(x, y, a - 12, .66, None, flip=(a in (90, -90)))
        deco += leaf(x, y, a + 180 - 30, .42, 'illum-wessex-fill-alt', flip=(a in (90, -90)))
        deco += leaf(x, y, a + 30, .42, 'illum-wessex-fill-alt', flip=(a in (0, 180)))
        deco += berry(x, y, 1.3)
    # угловые розетки: пучок вырывается наружу, два листа обвивают штанги
    for cx, cy, a in ((c, c, -135), (W - c, c, -45), (c, 100 - c, 135), (W - c, 100 - c, 45)):
        deco += leaf(cx, cy, a - 40, .5, 'illum-wessex-fill-alt', flip=True) + leaf(cx, cy, a + 40, .5, 'illum-wessex-fill-alt')
        deco += leaf(cx, cy, a + 135, .6, None) + leaf(cx, cy, a - 135, .6, None, flip=True)
    f += deco
    for cx, cy, a in ((c, c, -135), (W - c, c, -45), (c, 100 - c, 135), (W - c, 100 - c, 45)):
        f += gold(Point(cx, cy).buffer(5.8, 24), pfx, line, outline=1.2, rim=.7, punch=False, glint=False)
        f += P(circle_d(cx, cy, 3.1), fill=V('illum-wessex-accent'), stroke=line, stroke_width='.7')
        f += P(circle_d(cx, cy, 2.0), fill='none', stroke=V('pigment-lime-white'), stroke_width='.8', stroke_dasharray='0 1.6', stroke_linecap='round')
    return '<g id="mki-wes-frame%d">%s</g>' % (W, f)

def build_wessex(ch, uid):
    W = 125 if is_wide(ch) else 100
    pfx = 'mki-wes'; line = V('illum-wessex-line')
    L, mark = shape_for(ch, 46, W / 2, 51, W - 48, 1.9)
    body = [tag('g', {'id': 'wessex-%s-frame' % uid}, '<use href="#mki-wes-frame%d"/>' % W)]
    orn = ''
    # аканф прорастает из окончаний буквы
    for wx, wy, a in ((1, .9, -150), (-1, -.9, 30)):
        x, y = extreme(L, wx, wy)
        orn += cluster(x, y, a, .6, berries=False)
    body.append(tag('g', {'id': 'wessex-%s-ornament' % uid}, orn))
    b = gold(L, pfx, line, pid='wessex-%s-letter' % uid)
    slit = L.buffer(-3.2, join_style=2)
    if not slit.is_empty:
        b += P(rings_d(slit, .1, minlen=6), fill='none', stroke=V('illum-wessex-fill'), stroke_width='1')
    if mark:
        kind, mx, my, mw = mark
        if kind == 'dots':
            b += berry(mx - 7, my, 1.3) + berry(mx + 7, my, 1.3)
        else:
            b += leaf(mx, my + 1, -160, .55, None, flip=True) + leaf(mx, my + 1, -20, .55) + berry(mx, my + 1, 1.1)
    body.append(tag('g', {'id': 'wessex-%s-body' % uid}, b))
    return W, '', ''.join(body), box(0, 0, W, 100)

# ───────────────────────── северный «Урнес» ─────────────────────────

NOR_DEFS = (
    # голова зверя в профиль: шея в (0,0), морда вдоль +x; миндалевидный глаз, губная лопасть, хохол
    '<symbol id="mki-nor-head" viewBox="-16 -12 42 20" overflow="visible">'
    '<path d="M2-3.6C-2-10-10-11-13-6-14.4-3-11.4-1.4-10-3.6" fill="none" stroke="var(--illum-norse-line)" stroke-width="3.2" stroke-linecap="round"/>'
    '<path d="M2-3.6C-2-10-10-11-13-6-14.4-3-11.4-1.4-10-3.6" fill="none" stroke="var(--mk-snake,var(--illum-norse-body))" stroke-width="1.6" stroke-linecap="round"/>'
    '<path d="M21 1.2C22.4 4.4 19.4 6.6 17 4.8" fill="none" stroke="var(--illum-norse-line)" stroke-width="2.8" stroke-linecap="round"/>'
    '<path d="M21 1.2C22.4 4.4 19.4 6.6 17 4.8" fill="none" stroke="var(--mk-snake,var(--illum-norse-body))" stroke-width="1.2" stroke-linecap="round"/>'
    '<path d="M-1-3.4C4-5.6 8-6.4 12-5.8 15.6-5.2 19-3.8 22.6-1.2 23.8-.2 23.2 1.4 21.4 1.4 17.4 1.2 14 1.8 11 3.4 7.6 5 3 4.6-1 3.6Z" '
    'fill="var(--mk-snake,var(--illum-norse-body))" stroke="var(--illum-norse-line)" stroke-width="1.2" stroke-linejoin="round"/>'
    '<path d="M8.4-2.4C10.6-4.4 13.6-4.4 15.6-2.4 13.6-1 10.6-1 8.4-2.4Z" fill="var(--pigment-lime-white)" stroke="var(--illum-norse-line)" stroke-width=".9"/>'
    '<circle cx="12.2" cy="-2.5" r=".95" fill="var(--illum-norse-line)"/>'
    '<path d="M1-1.6C6-3.2 12-4 19-2.2" fill="none" stroke="var(--pigment-lime-white)" stroke-width=".6" stroke-linecap="round" opacity=".7"/>'
    '</symbol>'
    # насечки резьбы на теле ленты
    '<pattern id="mki-nor-hatch" width="3.2" height="3.2" patternUnits="userSpaceOnUse" patternTransform="rotate(35)">'
    '<path d="M0 0V3.2" stroke="var(--illum-norse-line)" stroke-width=".55" opacity=".55"/></pattern>'
    # заклёпка доски
    '<symbol id="mki-nor-rivet" viewBox="-3 -3 6 6" overflow="visible">'
    '<circle r="2.4" fill="var(--illum-norse-accent)" stroke="var(--illum-norse-line)" stroke-width=".8"/>'
    '<circle cx="-.7" cy="-.7" r=".8" fill="var(--pigment-gold-light)"/></symbol>'
)

def ribbon(pts, widths):
    """Лента переменной ширины: (полигон, левая кромка, правая кромка)."""
    L, R = [], []
    m = len(pts)
    for k in range(m):
        a = pts[max(0, k - 1)]; b = pts[min(m - 1, k + 1)]
        dx, dy = b[0] - a[0], b[1] - a[1]; ln = math.hypot(dx, dy) or 1
        nx, ny = -dy / ln, dx / ln; w = widths[k] / 2
        L.append((pts[k][0] + nx * w, pts[k][1] + ny * w)); R.append((pts[k][0] - nx * w, pts[k][1] - ny * w))
    return L, R

def ribbon_svg(L, R, i0, i1, fill, line, ends=False, lw=.9):
    l, r = L[i0:i1 + 1], R[i0:i1 + 1]
    if len(l) < 2: return ''
    o = P(ring_d(l + r[::-1]), fill=fill)
    if ends:
        o += P(ring_d(l + r[::-1]), fill='none', stroke=line, stroke_width=n(lw), stroke_linejoin='round')
    else:
        o += P(line_d(l) + line_d(r), fill='none', stroke=line, stroke_width=n(lw), stroke_linecap='round')
    return o

def resample(pts, step=1.0):
    out = [pts[0]]; acc = 0
    for k in range(1, len(pts)):
        a, b = pts[k - 1], pts[k]; d = math.hypot(b[0] - a[0], b[1] - a[1])
        t = step - acc
        while t <= d:
            out.append((a[0] + (b[0] - a[0]) * t / d, a[1] + (b[1] - a[1]) * t / d)); t += step
        acc = (acc + d) % step
    if out[-1] != pts[-1]: out.append(pts[-1])
    return out

def seg_x(p1, p2, p3, p4):
    d = (p2[0] - p1[0]) * (p4[1] - p3[1]) - (p2[1] - p1[1]) * (p4[0] - p3[0])
    if abs(d) < 1e-9: return None
    t = ((p3[0] - p1[0]) * (p4[1] - p3[1]) - (p3[1] - p1[1]) * (p4[0] - p3[0])) / d
    u = ((p3[0] - p1[0]) * (p2[1] - p1[1]) - (p3[1] - p1[1]) * (p2[0] - p1[0])) / d
    return (t, u) if 0 <= t < 1 and 0 <= u < 1 else None

def snake_over(pts, Lg):
    """Чередование «над-под» змеи с буквой и с самой собой. Возвращает интервалы индексов, идущие сверху."""
    m = len(pts); ev = []
    inside = [Lg.contains(Point(p)) for p in pts]
    k = 0
    while k < m:
        if inside[k]:
            j = k
            while j + 1 < m and inside[j + 1]: j += 1
            ev.append((k, 'L', (k, j))); k = j + 1
        else: k += 1
    xs = []
    for a in range(m - 1):
        for b in range(a + 3, m - 1):
            if seg_x(pts[a], pts[a + 1], pts[b], pts[b + 1]): xs.append((a, b))
    for a, b in xs:
        ev.append((a, 'S', (a, b))); ev.append((b, 'S2', (a, b)))
    ev.sort()
    over = []; state = True; seen = {}
    for idx, kind, data in ev:
        if kind == 'S2':
            o = not seen.get(data, True)
        else:
            o = state
        if kind == 'S': seen[data] = o
        if o:
            if kind == 'L': over.append(data)
            else: over.append((max(0, idx - 3), min(m - 1, idx + 4)))
        state = not o
    return over

def snake_path(seed, W, kind):
    """Змея Урнеса: открытая «восьмёрка» по диагонали буквы, петли пересекаются под острым углом.
    Начинается у внешнего конца петли (голова — снаружи буквы, на виду), кончается хвостом-усиком."""
    cx, cy = W / 2, 52
    rot = math.radians(-38 if kind == 0 else 52) + ((seed % 5) - 2) * .06
    A, B = (W * .46, 15 + (seed % 3) * 2) if kind == 0 else (W * .3, 9 + (seed % 2) * 2)
    pts = []
    N = 200
    t0 = math.pi / 2 - .12
    for k in range(N + 1):
        t = t0 + k / N * (2 * math.pi - .95)
        x, y = A * math.sin(t), B * math.sin(2 * t)
        pts.append((cx + x * math.cos(rot) - y * math.sin(rot), cy + x * math.sin(rot) + y * math.cos(rot)))
    return resample(pts, 1.9)

def tendril(x, y, a0, r0, turns=1.0, cw=1, w0=2.4, k=22):
    """Лопастной усик Рингерике: сужающаяся лента, свёрнутая в завиток."""
    pts = []
    for i in range(k):
        t = i / (k - 1)
        ang = a0 + cw * t * turns * 2 * math.pi * .62
        r = r0 * (1 - t * .62)
        pts.append((x + r * math.cos(ang) - r0 * math.cos(a0), y + r * math.sin(ang) - r0 * math.sin(a0)))
    pts = resample(pts, 1.1)
    ws = [w0 * (1 - .8 * i / len(pts)) for i in range(len(pts))]
    return ribbon(pts, ws)

def build_norse(ch, uid):
    W = 125 if is_wide(ch) else 100
    line = V('illum-norse-line')
    L, mark = shape_for(ch, 68, W / 2 + 2, 54, W - 30, 1.6)
    body = []
    # доска (4–5 строк): включается переменной --mk-ini-board
    board = P('M10 4H%s l6 6V%s l-6 6H10 l-6-6V10Z' % (n(W - 10), n(90)), fill=V('illum-norse-ground'), stroke=line, stroke_width='1.2')
    board += P('M11 7H%s l3.4 3.4V%s l-3.4 3.4H11 l-3.4-3.4V10.4Z' % (n(W - 11), n(89.6)), fill='none', stroke=V('pigment-gold-shadow'),
               stroke_width='.8', stroke_dasharray='3 1.4')
    for x, y in ((11, 11), (W - 11, 11), (11, 89), (W - 11, 89)):
        board += '<use href="#mki-nor-rivet" x="-3" y="-3" width="6" height="6" transform="translate(%s %s)"/>' % (n(x), n(y))
    body.append(tag('g', {'id': 'norse-%s-frame' % uid, 'style': 'display:var(--mk-ini-board,none)'}, board))
    seed = ord(ch)
    snakes = []
    for kind, col in ((0, 'illum-norse-fill-alt'),):
        pts = snake_path(seed + kind * 3, W, kind)
        m = len(pts); w0 = 4.2
        # шея чуть толще у головы, к хвосту — на нет
        ws = [w0 * (1.15 - .15 * min(1, k / 8)) if k < m * .66 else w0 * max(.12, 1 - (k - m * .66) / (m * .34)) for k in range(m)]
        cut = next((k for k in range(m) if ws[k] < 1.5), m)   # хвост тоньше 1,5 — не рисуем: в 54 px это волосок
        pts, ws = pts[:cut], ws[:cut]
        Lr, Rr = ribbon(pts, ws)
        snakes.append((pts, Lr, Rr, V(col), col))
    under = ''
    for pts, Lr, Rr, c, col in snakes:
        under += ribbon_svg(Lr, Rr, 0, len(pts) - 1, c, line, ends=True, lw=1.1)
        # бусинная средняя линия змеи — как на раме Р3
        under += P(line_d(pts[3:int(len(pts) * .8)]), fill='none', stroke=V('pigment-lime-white'), stroke_width='.8',
                   stroke_dasharray='.1 2.6', stroke_linecap='round', opacity='.8')
    body.append(tag('g', {'id': 'norse-%s-ornament' % uid}, under))
    # тело-лента зверя: двойной контур резьбы и бусинная золотая «жилка» по середине ленты
    b = tag('g', dict(fill=V('illum-norse-body'), stroke=line, stroke_width='2.6', stroke_linejoin='round', paint_order='stroke'), P(geom_d(L), id='norse-%s-letter' % uid, pathLength='1'))
    inner = L.buffer(-2.0, join_style=1)
    if not inner.is_empty:
        b += P(rings_d(inner, .1, minlen=5), fill='none', stroke=line, stroke_width='.75')
    core = L.buffer(-4.6, join_style=1).buffer(.4, join_style=1)
    if not core.is_empty:
        b += P(rings_d(core, .2, minlen=6), fill='none', stroke=V('illum-norse-accent'), stroke_width='1.25',
               stroke_dasharray='.1 2.9', stroke_linecap='round')
    hl = L.difference(affinity.translate(L, 1.1, 1.1)).buffer(-.05)
    b += P(geom_d(hl, .15), fill=V('pigment-lime-white'), opacity='.5')
    c = L.centroid
    # хвост у конца последнего штриха: лопастные усики Рингерике
    tx, ty = extreme(L, -1, -.8)
    a0 = math.atan2(ty - c.y, tx - c.x)
    for (aa, rr, cw, w0) in ((a0, 8.5, 1, 3.0), (a0 - 1.1, 5.2, -1, 2.2)):
        tl, tr = tendril(tx, ty, aa, rr, cw=cw, w0=w0)
        b += ribbon_svg(tl, tr, 0, len(tl) - 1, V('illum-norse-body'), line, ends=True, lw=.85)
    if mark:
        kind, mx, my, mw = mark
        if kind == 'dots':
            b += ''.join('<use href="#mki-nor-rivet" x="-3" y="-3" width="6" height="6" transform="translate(%s %s) scale(1.15)"/>' % (n(mx + sx * 8), n(my)) for sx in (-1, 1))
        else:
            arc = [(mx - 10 + 20 * t / 16, my - 2 + 4.5 * math.sin(math.pi * t / 16)) for t in range(17)]
            al, ar = ribbon(arc, [2.8] * len(arc))
            b += ribbon_svg(al, ar, 0, len(arc) - 1, V('illum-norse-fill-alt'), line, ends=True)
    body.append(tag('g', {'id': 'norse-%s-body' % uid}, b))
    # змея сверху там, где по чередованию идёт «над»; голова змеи и голова зверя — поверх всего
    top = ''
    Lg = L.buffer(.6)
    for pts, Lr, Rr, c2, col in snakes:
        for i0, i1 in snake_over(pts, Lg):
            if i1 >= len(pts) - 4: continue   # кончик хвоста уходит под букву, а не обрывается поверх
            top += ribbon_svg(Lr, Rr, max(0, i0 - 2), min(len(pts) - 1, i1 + 2), c2, line, lw=1.1)
        a = math.degrees(math.atan2(pts[0][1] - pts[4][1], pts[0][0] - pts[4][0]))
        top += '<use href="#mki-nor-head" x="-16" y="-12" width="42" height="20" style="--mk-snake:var(--%s)" transform="translate(%s %s) rotate(%s) scale(.62)"/>' % (
            col, n(pts[1][0]), n(pts[1][1]), n(a))
    # голова зверя-буквы у начала первого штриха: профиль, миндалевидный глаз, губная лопасть
    hx, hy = extreme(L, 1, .8)
    top += '<use href="#mki-nor-head" x="-16" y="-12" width="42" height="20" transform="translate(%s %s) rotate(-24) scale(.8)"/>' % (n(hx + 3), n(hy + 4))
    body.append(tag('g', {'id': 'norse-%s-fill' % uid}, top))
    full = unary_union([L.buffer(3)] + [LineString(sn[0]).buffer(3) for sn in snakes] + [Point(hx, hy).buffer(10)])
    return W, '', ''.join(body), full

# ───────────────────────── сборка ─────────────────────────

def base_tokens():
    css = open(os.path.join(HERE, '..', 'tokens.css'), encoding='utf-8').read()
    blk = css[css.index(':root, [data-theme="base"]'):]
    blk = blk[:blk.index('}')]
    t = dict(re.findall(r'--([a-z0-9-]+):\s*([^;]+);', blk))
    def res(v, depth=0):
        m = re.fullmatch(r'var\(--([a-z0-9-]+)\)', v.strip())
        return res(t[m.group(1)], depth + 1) if m and depth < 8 else v.strip()
    return {k: res(v) for k, v in t.items()}

def used_vars(s):
    return sorted(set(re.findall(r'var\(--([a-z0-9-]+)\)', s)))

STYLES = {}   # id -> dict(variant, title, build, defs, grad)

def gold_grad(pfx):
    """Полированное сусальное золото: жёсткие ступени блик / основной / тень и косой отблеск."""
    return ('<linearGradient id="%s-gold" x1="0" y1="0" x2="1" y2="1">'
            '<stop offset="0" stop-color="var(--pigment-gold-light)"/>'
            '<stop offset=".2" stop-color="var(--pigment-gold-light)"/>'
            '<stop offset=".26" stop-color="var(--pigment-gold)"/>'
            '<stop offset=".46" stop-color="var(--pigment-gold)"/>'
            '<stop offset=".5" stop-color="var(--pigment-gold-light)"/>'
            '<stop offset=".55" stop-color="var(--pigment-gold)"/>'
            '<stop offset=".8" stop-color="var(--pigment-gold)"/>'
            '<stop offset=".86" stop-color="var(--pigment-gold-shadow)"/>'
            '<stop offset="1" stop-color="var(--pigment-gold-shadow)"/>'
            '</linearGradient>') % pfx

def svg_file(style, variant, ch, W, defs, body, tokens, shape=''):
    code = 'U+%04X' % ord(ch)
    content = defs + body
    vs = used_vars(content)
    dflt = ';'.join('--%s:%s' % (v, tokens[v]) for v in vs if v in tokens)
    return ('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 %d 100" width="%d" height="100" '
            'data-letter="%s" data-style="%s" data-variant="%s"%s>'
            '<style>svg:root{%s}</style><defs>%s</defs>%s</svg>\n') % (W, W, code, style, variant,
            (' data-shape="%s"' % shape) if shape else '', dflt, defs, body)

def def_items(defs):
    """Разбить общие определения стиля на элементы верхнего уровня: [(id, xml)]."""
    items = []; i = 0
    while i < len(defs):
        m = re.compile(r'<([a-zA-Z]+)\b[^>]*\bid="([^"]+)"').match(defs, i)
        tagn, eid = m.group(1), m.group(2)
        depth = 0; j = i
        for t in re.compile(r'<(/?)%s\b[^>]*?(/?)>' % tagn).finditer(defs, i):
            if t.group(1): depth -= 1
            elif not t.group(2): depth += 1
            if depth == 0: j = t.end(); break
        items.append((eid, defs[i:j])); i = j
    return items

def needed_defs(items, content):
    """Только те общие определения, на которые ссылается буква (с замыканием)."""
    refs = lambda x: set(re.findall(r'(?:href="#|url\(#)([^")]+)', x))
    need = refs(content); keep = []
    changed = True
    while changed:
        changed = False
        for eid, xml in items:
            if eid in need and eid not in keep:
                keep.append(eid); need |= refs(xml); changed = True
    return ''.join(xml for eid, xml in items if eid in keep)

def build_style(sid, chars=LETTERS):
    st = STYLES[sid]
    tokens = base_tokens()
    vdir = os.path.join(OUT, sid, st['variant'])
    os.makedirs(vdir, exist_ok=True)
    syms = []; meta = {}; sizes = {}
    for ch in chars:
        uid = 'u%04x' % ord(ch)
        W, defs, body, full = st['build'](ch, uid)
        shared = st['defs']
        # «перо выводит»: контур буквы поверх заливок; заливки проявляются по --mk-fill
        body = ('<g style="opacity:var(--mk-fill,1)">%s</g>'
                '<g id="%s-%s-outline" style="opacity:var(--mk-ink-o,0);stroke-dasharray:1;stroke-dashoffset:var(--mk-ink,0)">'
                '<use href="#%s-%s-letter" fill="none" stroke="var(--illum-%s-line)" stroke-width="1.6"/></g>') % (body, sid, uid, sid, uid, sid)
        shape = ','.join('%s%% %s%%' % (n(x), n(y)) for x, y in [(0, 0)] + profile(full, W) + [(0, 100)]) if st.get('frameless') else ''
        # самостоятельный файл: общие определения стиля + свои
        f = svg_file(sid, st['variant'], ch, W, needed_defs(def_items(shared), defs + body) + defs, body, tokens, shape)
        open(os.path.join(vdir, 'U+%04X.svg' % ord(ch)), 'w', encoding='utf-8').write(f)
        sizes[ch] = len(f.encode('utf-8'))
        syms.append('<symbol id="mki-%s-%s" viewBox="0 0 %d 100"%s>%s%s</symbol>' % (sid, uid, W, (' data-shape="%s"' % shape) if shape else '',
                    ('<defs>%s</defs>' % defs) if defs else '', body))
        meta[ch] = {'w': W}
        if shape: meta[ch]['shape'] = shape
    sprite = ('<svg xmlns="http://www.w3.org/2000/svg" aria-hidden="true" focusable="false" '
              'style="position:absolute;width:0;height:0;overflow:hidden" data-mk-initials="%s/%s">'
              '<defs>%s</defs>%s</svg>\n') % (sid, st['variant'], st['defs'], ''.join(syms))
    open(os.path.join(vdir, 'sprite.svg'), 'w', encoding='utf-8').write(sprite)
    return meta, sizes, len(sprite.encode('utf-8'))

def profile(full, W, bands=8, pad=3.0):
    """Правый край буквицы по полосам — многоугольник для shape-outside (в % габарита)."""
    pts = []
    for i in range(bands):
        y0, y1 = 100 * i / bands, 100 * (i + 1) / bands
        sl = full.intersection(box(0, y0, W, y1))
        x = (sl.bounds[2] + pad) if not sl.is_empty else 0
        x = min(W, max(x, W * .35))
        pts += [(x, y0), (x, y1)]
    return [[round(100 * x / W, 1), round(y, 1)] for x, y in pts]

STYLES['insular'] = dict(variant='867', title='Островной', build=build_insular, defs=INS_DEFS, frameless=True)
STYLES['wessex'] = dict(variant='1066', title='Уэссекс · Винчестер', build=build_wessex, defs=gold_grad('mki-wes') + WES_DEFS + wes_frame(100) + wes_frame(125))
STYLES['norse'] = dict(variant='1066', title='Северный · Урнес', build=build_norse, defs=NOR_DEFS, frameless=True)
STYLES['romanesque'] = dict(variant='1066', title='Романский', build=build_romanesque, defs=gold_grad('mki-rom') + ROM_DEFS + rom_frame(100) + rom_frame(125))

def report(man):
    """budget.md — вес и число элементов по стилям (бюджет README: ≤ 25 КБ и ≤ 150 элементов на букву)."""
    import gzip
    rows = []; worst = []
    for sid, m in man.items():
        vdir = os.path.join(OUT, sid, m['variant'])
        sz, gz, el = [], [], []
        for ch in m['sizes']:
            b = open(os.path.join(vdir, 'U+%04X.svg' % ord(ch)), 'rb').read()
            sz.append(len(b)); gz.append(len(gzip.compress(b, 9)))
            el.append(len(re.findall(rb'<(?!/|style)[a-zA-Z]', b)) - 1)
            if len(b) > 25 * 1024 or el[-1] > 150: worst.append('%s %s' % (sid, ch))
        sp = open(os.path.join(vdir, 'sprite.svg'), 'rb').read()
        rows.append('| `%s` / `%s` | %s | %d | %.1f | %.1f | %.1f | %.1f | %d | %.0f | %.0f |' % (
            sid, m['variant'], STYLES[sid]['title'], len(sz), min(sz) / 1024, sum(sz) / len(sz) / 1024, max(sz) / 1024,
            max(gz) / 1024, max(el), len(sp) / 1024, len(gzip.compress(sp, 9)) / 1024))
    md = ['# Буквицы: отчёт о весе', '',
          'Генерируется `_build/initials.py` — не править руками. Бюджет README: файл буквы ≤ 25 КБ без сжатия, ≤ 150 элементов.', '',
          '| Стиль / вариант | Название | Букв | Мин., КБ | Сред., КБ | Макс., КБ | Макс. gzip, КБ | Макс. элементов | Спрайт, КБ | Спрайт gzip, КБ |',
          '|---|---|---|---|---|---|---|---|---|---|'] + rows + ['',
          'Превышений бюджета нет.' if not worst else 'Превышения: ' + ', '.join(worst), '',
          'Игра по умолчанию грузит один файл буквы (`MKInitials.mode = \'file\'`): на экране обычно одна буквица. '
          'Спрайт — для страниц, где букв много (Книга знаний, справочник), и для запекания атласов в Unity.', '']
    open(os.path.join(OUT, 'budget.md'), 'w', encoding='utf-8').write('\n'.join(md))
    return worst

def main(argv):
    only = [a for a in argv if a in STYLES] or list(STYLES)
    chars = ''.join(a for a in argv if a not in STYLES) or LETTERS
    man = {}
    for sid in only:
        meta, sizes, sp = build_style(sid, chars)
        man[sid] = dict(variant=STYLES[sid]['variant'], sprite=sp, letters=meta, sizes=sizes)
        print('%-11s sprite %6.1f KB  max letter %5.1f KB (%s)' % (sid, sp / 1024, max(sizes.values()) / 1024,
              max(sizes, key=sizes.get)))
    if chars == LETTERS and len(only) == len(STYLES):
        wide = ''.join(ch for ch in LETTERS if is_wide(ch))
        js = os.path.join(DS, 'components', 'initial.js')
        t = open(js, encoding='utf-8').read()
        t = re.sub(r"var WIDE = '[^']*';", "var WIDE = '%s';" % wide, t)
        open(js, 'w', encoding='utf-8').write(t)
        mf = {'generator': '_build/initials.py', 'letters': LETTERS, 'wide': wide,
              'styles': {sid: {'variant': m['variant'], 'title': STYLES[sid]['title'],
                               'frameless': bool(STYLES[sid].get('frameless')),
                               'letters': {('U+%04X' % ord(ch)): v for ch, v in m['letters'].items()}}
                         for sid, m in man.items()}}
        open(os.path.join(OUT, 'initials.json'), 'w', encoding='utf-8').write(json.dumps(mf, ensure_ascii=False, indent=1) + '\n')
        bad = report(man)
        print('budget:', 'ok' if not bad else bad)
    return man

if __name__ == '__main__':
    main(sys.argv[1:])
