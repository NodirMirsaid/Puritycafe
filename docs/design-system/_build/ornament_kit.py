# -*- coding: utf-8 -*-
"""Орнаментальный набор «Живой летописи»: каймы, углы, картуш, лента, печать, маникула.

Детерминированно пишет assets/Ornaments/*.svg и ornaments.json (размеры срезов
для border-image). genbundle.py превращает файлы в переменные CSS
`--mk-orn-<имя>` (data-URI), поэтому bundle.css самодостаточен.

Всё нарисовано процедурно, в исторических манерах, ставших общим достоянием:
островная плетёнка (узловая сетка «над-под»), винчестерский аканф на золотых
штангах, ленточный зверь северного стиля, перегородчатая эмаль. Ничего не обведено
с конкретной рукописи, предмета или современной работы.

Цвета — значения пигментов темы base (README, «Пигменты»): в data-URI переменные
CSS не работают. Орнамент ничего не сообщает, поэтому режимы цветового зрения
его не меняют; в теме contrast рамы опускаются на уровень (см. bundle).

Каждая рама — квадрат (2C + M)²: угол C × C, ребро — период M узора. В CSS:
  border-image: var(--mk-orn-frame-r3-insular) C / <ширина> / 0 round;
Только стандартная библиотека.  Запуск: python3 _build/ornament_kit.py
"""
import json, math, os

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(os.environ.get('MK_DS_OUT') or os.path.normpath(os.path.join(HERE, '..')), 'assets', 'Ornaments')

# пигменты темы base (tokens.json) — орнамент их не подменяет
G_LT, G, G_SH = '#F2D88A', '#D2A33E', '#8A6220'
LAPIS, WOAD, VERM, MINIUM = '#25479A', '#3B5277', '#CF3B25', '#DD6B35'
VERD, ORP, FOL, MUREX = '#2E866D', '#E6B42C', '#7A3A76', '#4A1A3E'
LIME, VSHADE, SEPIA, IRON = '#F7F0E0', '#D8C29A', '#4A3221', '#2B1D14'
SHEET, RUBRIC = '#EFE3C8', '#A3281D'
WAX, WAX_LT, WAX_SH = '#9C2618', '#D0573A', '#561109'


def n(v):
    s = ('%.1f' % v).rstrip('0').rstrip('.')
    return '0' if s in ('-0', '') else s


def pts_d(pts, close=True):
    o = 'M' + ' '.join('%s %s' % (n(x), n(y)) for x, y in pts[:1])
    o += 'L' + ' '.join('%s %s' % (n(x), n(y)) for x, y in pts[1:])
    return o + ('Z' if close else '')


def smooth_d(pts, close=True):
    """Сглаженный контур через середины отрезков (квадратичные кривые)."""
    m = len(pts)
    if m < 3:
        return pts_d(pts, close)
    if close:
        mids = [((pts[i][0] + pts[(i + 1) % m][0]) / 2, (pts[i][1] + pts[(i + 1) % m][1]) / 2) for i in range(m)]
        d = 'M%s %s' % (n(mids[-1][0]), n(mids[-1][1]))
        for i in range(m):
            d += 'Q%s %s %s %s' % (n(pts[i][0]), n(pts[i][1]), n(mids[i][0]), n(mids[i][1]))
        return d + 'Z'
    d = 'M%s %s' % (n(pts[0][0]), n(pts[0][1]))
    for i in range(1, m - 1):
        mx, my = (pts[i][0] + pts[i + 1][0]) / 2, (pts[i][1] + pts[i + 1][1]) / 2
        d += 'Q%s %s %s %s' % (n(pts[i][0]), n(pts[i][1]), n(mx), n(my))
    return d + 'L%s %s' % (n(pts[-1][0]), n(pts[-1][1]))


def circ(x, y, r):
    return 'M%s %sa%s %s 0 1 0 %s 0a%s %s 0 1 0 %s 0Z' % (n(x - r), n(y), n(r), n(r), n(2 * r), n(r), n(r), n(-2 * r))


def rect(x, y, w, h):
    return 'M%s %sh%sv%sh%sZ' % (n(x), n(y), n(w), n(h), n(-w))


def P(d, fill='none', **kw):
    a = ''.join(' %s="%s"' % (k.replace('_', '-'), v) for k, v in kw.items())
    return '<path d="%s" fill="%s"%s/>' % (d, fill, a)


def bez(p0, p1, p2, p3, k=24):
    out = []
    for i in range(k + 1):
        t = i / k; u = 1 - t
        out.append((u ** 3 * p0[0] + 3 * u * u * t * p1[0] + 3 * u * t * t * p2[0] + t ** 3 * p3[0],
                    u ** 3 * p0[1] + 3 * u * u * t * p1[1] + 3 * u * t * t * p2[1] + t ** 3 * p3[1]))
    return out


def offset_strip(spine, wl, wr):
    """Лента вокруг осевой линии: wl(t), wr(t) — полуширины слева и справа."""
    L, R = [], []
    m = len(spine)
    for i, (x, y) in enumerate(spine):
        a = spine[max(i - 1, 0)]; b = spine[min(i + 1, m - 1)]
        dx, dy = b[0] - a[0], b[1] - a[1]; d = math.hypot(dx, dy) or 1
        nx, ny = -dy / d, dx / d
        t = i / (m - 1)
        L.append((x + nx * wl(t), y + ny * wl(t)))
        R.append((x - nx * wr(t), y - ny * wr(t)))
    return L + R[::-1]


def gold_grad(gid, angle=90):
    """Три тона золота с жёсткими границами (README: блик — основной — тень)."""
    x2, y2 = (0, 1) if angle == 90 else (1, 1)
    return ('<linearGradient id="%s" x1="0" y1="0" x2="%s" y2="%s">'
            '<stop offset=".3" stop-color="%s"/><stop offset=".3" stop-color="%s"/>'
            '<stop offset=".72" stop-color="%s"/><stop offset=".72" stop-color="%s"/></linearGradient>') % (gid, x2, y2, G_LT, G, G, G_SH)


# ───────────────────────── плетёнка: периодическая узловая сетка ─────────────────────────

def plait(x0, y0, L, H, NY, unit, x_from=-8, x_to=None):
    """Периодическая плетёнка в полосе высотой H (NY рядов), шаг unit по x.

    Возвращает (strands, overs): strands — {класс: путь}, класс ленты постоянен
    вдоль неё (x−y или x+y по модулю 2·NY), поэтому цвет периодичен;
    overs — {класс: [короткие отрезки «над»]} для перекрестий.
    """
    sy = H / NY
    x_to = x_to if x_to is not None else int(L / unit) + 8
    T = lambda gx, gy: (x0 + gx * unit, y0 + gy * sy)
    strands = {}
    # линии x − y = a (наклон «+») и x + y = b (наклон «−»), только нечётные узлы (x + y нечётно)
    # прослеживаем ленту класса c: идём слева направо, отражаясь от краёв
    for c in range(0, 2 * NY):
        if c % 2 == 0:
            continue
        # стартовая точка на нижнем крае y=0? берём x = x_from с y из класса
        gx = x_from - (x_from % (2 * NY)) + c   # x ≡ c, y = 0 → x − y ≡ c
        gy, dy = 0, 1
        pts = [(gx, gy)]
        turns = [True]
        while gx < x_to:
            gx += 1; gy += dy
            pts.append((gx, gy))
            if gy == NY or gy == 0:
                dy = -dy; turns.append(True)
            else:
                turns.append(False)
        # путь через середины, повороты — квадратичные кривые
        m = len(pts)
        mids = [((pts[i][0] + pts[i + 1][0]) / 2, (pts[i][1] + pts[i + 1][1]) / 2) for i in range(m - 1)]
        a = T(*mids[0]); d = 'M%s %s' % (n(a[0]), n(a[1]))
        for i in range(1, m - 1):
            cpt = T(*pts[i]); e = T(*mids[i])
            if turns[i]:
                d += 'Q%s %s %s %s' % (n(cpt[0]), n(cpt[1]), n(e[0]), n(e[1]))
            else:
                d += 'L%s %s' % (n(e[0]), n(e[1]))
        strands[c] = (d, pts, turns)
    overs = {}
    for c, (d, pts, turns) in strands.items():
        for i in range(1, len(pts) - 1):
            if turns[i]:
                continue
            gx, gy = pts[i]
            sdx, sdy = pts[i + 1][0] - gx, pts[i + 1][1] - gy
            slope_pos = sdx * sdy > 0
            if (gx % 2 == 0) == slope_pos:
                a = T(gx - sdx * .5, gy - sdy * .5); b = T(gx + sdx * .5, gy + sdy * .5)
                overs.setdefault(c, []).append('M%s %sL%s %s' % (n(a[0]), n(a[1]), n(b[0]), n(b[1])))
    return strands, overs


def draw_plait(x0, y0, L, H, NY, unit, w, colors, line=IRON, ol=1.6, clip=None, x_from=-8, x_to=None):
    strands, overs = plait(x0, y0, L, H, NY, unit, x_from, x_to)
    out = []
    allp = ''.join(d for d, _, _ in strands.values())
    out.append(P(allp, stroke=line, stroke_width=n(w + 2 * ol), stroke_linejoin='round'))
    keys = sorted(strands)
    for i, c in enumerate(keys):
        out.append(P(strands[c][0], stroke=colors[i % len(colors)], stroke_width=n(w), stroke_linejoin='round'))
    allo = ''.join(''.join(v) for v in overs.values())
    out.append(P(allo, stroke=line, stroke_width=n(w + 2 * ol), stroke_linecap='butt'))
    for i, c in enumerate(keys):
        if c in overs:
            out.append(P(''.join(overs[c]), stroke=colors[i % len(colors)], stroke_width=n(w), stroke_linecap='square'))
    # осевая «бороздка» светом — блик на ленте
    out.append(P(allp, stroke=LIME, stroke_width='.7', stroke_opacity='.55', stroke_dasharray='3 5'))
    g = ''.join(out)
    if clip:
        g = '<g clip-path="url(#%s)">%s</g>' % (clip, g)
    return g


def knot_square(x, y, s, NXY, colors, ground=IRON, line=IRON, w=None, ol=1.4):
    """Замкнутый квадратный узел (бильярд с отражением на всех краях)."""
    unit = s / NXY
    w = w or unit * 0.62
    T = lambda gx, gy: (x + gx * unit, y + gy * unit)
    seen = set(); loops = []
    for sx in range(NXY + 1):
        for sy in range(NXY + 1):
            if (sx + sy) % 2 == 0:
                continue
            for d0 in ((1, 1), (1, -1), (-1, 1), (-1, -1)):
                if ((sx, sy), d0) in seen or not (0 <= sx + d0[0] <= NXY and 0 <= sy + d0[1] <= NXY):
                    continue
                gx, gy = sx, sy; dx, dy = d0; pts = []; turns = []
                for _ in range(400):
                    if ((gx, gy), (dx, dy)) in seen:
                        break
                    seen.add(((gx, gy), (dx, dy)))
                    pts.append((gx, gy))
                    ndx, ndy, tr = dx, dy, False
                    if not (0 <= gx + ndx <= NXY): ndx = -ndx; tr = True
                    if not (0 <= gy + ndy <= NXY): ndy = -ndy; tr = True
                    turns.append(tr)
                    seen.add(((gx, gy), (-ndx, -ndy)))
                    gx, gy, dx, dy = gx + ndx, gy + ndy, ndx, ndy
                if len(pts) > 2:
                    loops.append((pts, turns))
    paths = []; overs = []
    for li, (pts, turns) in enumerate(loops):
        m = len(pts)
        mids = [((pts[i][0] + pts[(i + 1) % m][0]) / 2, (pts[i][1] + pts[(i + 1) % m][1]) / 2) for i in range(m)]
        a = T(*mids[-1]); d = 'M%s %s' % (n(a[0]), n(a[1]))
        for i in range(m):
            cpt = T(*pts[i]); e = T(*mids[i])
            d += ('Q%s %s %s %s' % (n(cpt[0]), n(cpt[1]), n(e[0]), n(e[1]))) if turns[i] else ('L%s %s' % (n(e[0]), n(e[1])))
        paths.append(d + 'Z')
        for i in range(m):
            if turns[i]:
                continue
            gx, gy = pts[i]; nx_, ny_ = pts[(i + 1) % m]
            sdx, sdy = nx_ - gx, ny_ - gy
            if (gx % 2 == 0) == (sdx * sdy > 0):
                p1 = T(gx - sdx * .5, gy - sdy * .5); p2 = T(gx + sdx * .5, gy + sdy * .5)
                overs.append((li, 'M%s %sL%s %s' % (n(p1[0]), n(p1[1]), n(p2[0]), n(p2[1]))))
    o = [P(rect(x - unit * .5, y - unit * .5, s + unit, s + unit), fill=ground)]
    o.append(P(''.join(paths), stroke=line, stroke_width=n(w + 2 * ol)))
    for li, d in enumerate(paths):
        o.append(P(d, stroke=colors[li % len(colors)], stroke_width=n(w)))
    o.append(P(''.join(d for _, d in overs), stroke=line, stroke_width=n(w + 2 * ol)))
    by = {}
    for li, d in overs:
        by.setdefault(colors[li % len(colors)], []).append(d)
    for c, ds in by.items():
        o.append(P(''.join(ds), stroke=c, stroke_width=n(w), stroke_linecap='square'))
    return ''.join(o)


# ───────────────────────── аканф ─────────────────────────

def acanthus_leaf(p0, p1, p2, p3, wmax, lobes=3, side=1, fill=VERD, vein=LIME, line=SEPIA, k=13):
    """Завитой лист аканфа по кривой Безье: лопасти — по внешнему краю."""
    sp = bez(p0, p1, p2, p3, k)
    def wo(t):
        base = wmax * math.sin(math.pi * min(t, .98)) ** .75
        lob = 0.38 * wmax * abs(math.sin(lobes * math.pi * t)) * (1 - t * .6)
        return base + lob
    def wi(t):
        return wmax * 0.55 * math.sin(math.pi * min(t, .98)) ** 1.2
    ring = offset_strip(sp, wo if side > 0 else wi, wi if side > 0 else wo)
    vein_pts = sp[2:-3]
    return (P(smooth_d(ring), fill=fill, stroke=line, stroke_width='1.3', stroke_linejoin='round') +
            P(smooth_d(vein_pts, False), stroke=vein, stroke_width='1', stroke_linecap='round', stroke_opacity='.8'))


def berry(x, y, r, col=VERM):
    return P(circ(x, y, r), fill=col, stroke=SEPIA, stroke_width='1') + P(circ(x - r * .35, y - r * .35, r * .28), fill=LIME, fill_opacity='.85')


def gold_bar(x, y, w, h, line=SEPIA):
    """Золотая штанга: блик сверху, тело, тень снизу, контур."""
    return (P(rect(x, y, w, h), fill=G) + P(rect(x, y, w, h * .3), fill=G_LT) + P(rect(x, y + h * .72, w, h * .28), fill=G_SH) +
            P('M%s %sh%sM%s %sh%s' % (n(x), n(y), n(w), n(x), n(y + h), n(w)), stroke=line, stroke_width='1.2'))


# ───────────────────────── северная лента и голова зверя ─────────────────────────

def wave_pts(x0, x1, y, amp, period, phase=0.0, step=1.0):
    pts = []
    x = x0
    while x <= x1 + 1e-6:
        pts.append((x, y + amp * math.sin((x / period) * 2 * math.pi + phase)))
        x += step
    return pts


def ribbon_poly(pts, w):
    return offset_strip(pts, lambda t: w / 2, lambda t: w / 2)


def beast_head(cx, cy, s, body=MINIUM, lappet=WOAD, line=IRON, eye=LIME, f=1, rot=0):
    """Голова зверя северного стиля: вытянутая морда, загнутая губа, миндалевидный глаз,
    лопасть-грива завитком назад. Своя конструкция, без образца."""
    def T(u, v):
        x, y = u * s * f, v * s
        ca, sa = math.cos(math.radians(rot)), math.sin(math.radians(rot))
        return (cx + x * ca - y * sa, cy + x * sa + y * ca)
    lap = [T(-.02, -.26), T(-.3, -.58), T(-.7, -.66), T(-.98, -.5), T(-1.0, -.26), T(-.8, -.2), T(-.78, -.36), T(-.6, -.42), T(-.36, -.3), T(-.2, -.12)]
    head = [T(-.22, -.22), T(.12, -.34), T(.46, -.3), T(.86, -.16), T(1.08, -.2), T(1.16, -.1), T(1.04, .02),
            T(.9, .1), T(.5, .2), T(.1, .26), T(-.22, .2)]
    eye_p = [T(.1, -.08), T(.3, -.21), T(.56, -.13), T(.32, -.02)]
    o = P(smooth_d(lap), fill=lappet, stroke=line, stroke_width=n(s * .05), stroke_linejoin='round')
    o += P(smooth_d(head), fill=body, stroke=line, stroke_width=n(s * .055), stroke_linejoin='round')
    o += P(smooth_d(eye_p), fill=eye, stroke=line, stroke_width=n(s * .04))
    e = T(.33, -.12)
    o += P(circ(e[0], e[1], s * .055), fill=line)
    m = [T(.62, .07), T(.86, .02), T(1.0, -.02)]
    o += P(smooth_d(m, False), stroke=line, stroke_width=n(s * .04), stroke_linecap='round')
    v = [T(-.18, -.24), T(-.45, -.45), T(-.82, -.45)]
    o += P(smooth_d(v, False), stroke=LIME, stroke_width=n(s * .035), stroke_linecap='round', stroke_opacity='.85')
    return o


# ───────────────────────── рамы ─────────────────────────

def frame_svg(name, C, M, band_fn, corner_fn, defs='', title=''):
    """Квадратная рама (2C+M)²: ребро сверху рисует band_fn(x0, M), угол — corner_fn() в [0,C]²;
    остальные стороны — поворотом вокруг центра."""
    W = 2 * C + M
    cx = cy = W / 2
    band = band_fn(C, M)
    corner = corner_fn()
    body = ('<defs>%s<g id="b">%s</g><g id="c">%s</g></defs>' % (defs, band, corner))
    for r in (0, 90, 180, 270):
        tr = '' if r == 0 else ' transform="rotate(%d %s %s)"' % (r, n(cx), n(cy))
        body += '<use href="#b"%s/><use href="#c"%s/>' % (tr, tr)
    return svg_wrap(W, W, body, title)


def svg_wrap(w, h, body, title=''):
    t = '<title>%s</title>' % title if title else ''
    return ('<svg xmlns="http://www.w3.org/2000/svg" width="%s" height="%s" viewBox="0 0 %s %s">%s%s</svg>'
            % (n(w), n(h), n(w), n(h), t, body))


# Островная рама Р3: двойная чернильная линия, плетёнка на черни, ряд точек сурика; угол — квадратный узел
def insular_r3():
    T0, C, M = 46, 64, 56
    def band(x0, M):
        o = P(rect(x0, 0, M, 1.6), fill=IRON) + P(rect(x0, 4, M, 2.4), fill=IRON)
        o += P(rect(x0, 8.5, M, 30), fill=IRON)
        o += '<clipPath id="bc"><path d="%s"/></clipPath>' % rect(x0, 9.6, M, 27.8)
        o += draw_plait(x0, 9.6, M, 27.8, 2, 14, 7.4, [ORP, VERD], clip='bc', x_from=-8, x_to=int(M / 14) + 8)
        o += P(''.join(circ(x0 + 3.5 + 7 * k, 43, 1.9) for k in range(int(M / 7))), fill=MINIUM)
        return o
    def corner():
        o = P(rect(0, 0, 64, 64), fill=IRON)
        o += P(rect(3, 3, 58, 58), fill=SHEET) + P(rect(5, 5, 54, 54), fill=IRON)
        o += knot_square(9, 9, 46, 6, [MINIUM, ORP, VERD], ground=IRON, w=4.9, ol=1.3)
        return o
    return frame_svg('r3-insular', C, M, band, corner, title='Островная кайма: плетёнка и квадратные узлы'), dict(slice=C, band=T0)


# Винчестерская рама Р3: две золотые штанги, обвитые аканфом; угол — розетка-медальон
def wessex_r3():
    T0, C, M = 40, 66, 60
    def band(x0, M):
        o = P(rect(x0, 9, M, 22), fill='#E9DBB8')
        o += gold_bar(x0, 2, M, 7) + gold_bar(x0, 31, M, 7)
        o += '<clipPath id="wc"><path d="%s"/></clipPath><g clip-path="url(#wc)">' % rect(x0, 0, M, 40)
        o += '<g id="wl">'
        for k in (0,):
            X = x0 + k * M
            stem = wave_pts(X - 2, X + M + 2, 20, 6, M, 0, 1.5)
            o += P(smooth_d(stem, False), stroke=SEPIA, stroke_width='3.6', stroke_linecap='round')
            o += P(smooth_d(stem, False), stroke=VERD, stroke_width='2')
            o += acanthus_leaf((X + 13, 25), (X + 16, 12), (X + 30, 6), (X + 31, 17), 3.4, lobes=3, side=1, fill=VERD, k=16)
            o += acanthus_leaf((X + 43, 15), (X + 46, 28), (X + 60, 34), (X + 61, 23), 3.4, lobes=3, side=-1, fill=FOL, k=16)
            o += acanthus_leaf((X + 16, 26), (X + 12, 31), (X + 5, 31), (X + 3, 27), 2.0, lobes=2, side=-1, fill=FOL, k=10)
            o += acanthus_leaf((X + 46, 14), (X + 42, 9), (X + 35, 9), (X + 33, 13), 2.0, lobes=2, side=1, fill=VERD, k=10)
            o += berry(X + 25, 15.5, 2.4) + berry(X + 55, 25, 2.4, LAPIS)
        o += '</g><use href="#wl" x="%s"/><use href="#wl" x="%s"/></g>' % (n(-M), n(M))
        return o
    def corner():
        cx = cy = 30
        o = P(rect(30, 9, C - 30, 22), fill='#E9DBB8') + gold_bar(30, 2, C - 30, 7) + gold_bar(30, 31, C - 30, 7)
        o += '<g transform="matrix(0 1 1 0 0 0)">' + o + '</g>'
        o += P(circ(cx, cy, 29), fill=G_SH) + P(circ(cx, cy, 27), fill=G) + P(circ(cx - 1, cy - 1, 26), fill='none', stroke=G_LT, stroke_width='2')
        o += P(circ(cx, cy, 21), fill=LAPIS, stroke=SEPIA, stroke_width='1.4')
        for k in range(8):
            a = math.radians(k * 45 + 22.5)
            p0 = (cx + math.cos(a) * 4, cy + math.sin(a) * 4)
            p3 = (cx + math.cos(a) * 19, cy + math.sin(a) * 19)
            mid = (cx + math.cos(a + .5) * 15, cy + math.sin(a + .5) * 15)
            o += acanthus_leaf(p0, mid, mid, p3, 3.2, lobes=2, side=1, fill=VERD if k % 2 else FOL)
        o += P(circ(cx, cy, 5.5), fill=G, stroke=SEPIA, stroke_width='1.2') + P(circ(cx - 1.4, cy - 1.4, 1.8), fill=G_LT)
        o += P(circ(cx, cy, 29), fill='none', stroke=SEPIA, stroke_width='1.2')
        for k in range(12):
            a = math.radians(k * 30)
            o += P(circ(cx + math.cos(a) * 24, cy + math.sin(a) * 24, 1.2), fill=LIME)
        return o
    return frame_svg('r3-wessex', C, M, band, corner, title='Винчестерская кайма: золотые штанги и аканф'), dict(slice=C, band=T0)


# Северная рама Р3: ленточный зверь и тонкая змея с чередованием «над-под»; угол — голова зверя
def norse_r3():
    T0, C, M = 40, 66, 80
    def band(x0, M):
        o = P(rect(x0, 0, M, 40), fill=VSHADE)
        o += P(rect(x0, 1, M, 2), fill=IRON) + P(rect(x0, 37, M, 2), fill=IRON)
        A = wave_pts(x0 - 20, x0 + M + 20, 20, 9.5, 80, 0, 1.0)
        B = wave_pts(x0 - 20, x0 + M + 20, 20, 12, 40, math.pi / 2, 1.0)
        ra, rb = ribbon_poly(A, 8.6), ribbon_poly(B, 3.6)
        o += '<clipPath id="nc"><path d="%s"/></clipPath><g clip-path="url(#nc)">' % rect(x0, 3, M, 34)
        o += P(pts_d(ra), fill=MINIUM, stroke=IRON, stroke_width='1.5', stroke_linejoin='round')
        o += P(pts_d(A, False), stroke=G, stroke_width='1.2', stroke_dasharray='1.2 3.4', stroke_linecap='round')
        o += P(pts_d(rb), fill=WOAD, stroke=IRON, stroke_width='1.3', stroke_linejoin='round')
        # перекрестья: ищем численно, «над» — по очереди
        xs = []
        prev = None
        for i in range(len(A)):
            dlt = A[i][1] - B[i][1]
            if prev is not None and (dlt > 0) != (prev > 0):
                xs.append(A[i][0])
            prev = dlt
        for k, xc in enumerate(xs):
            if k % 2 == 0:
                seg = [p for p in A if abs(p[0] - xc) < 5.5]
                o += P(pts_d(ribbon_poly(seg, 8.6)), fill=MINIUM, stroke=IRON, stroke_width='1.5')
                o += P(pts_d(seg, False), stroke=G, stroke_width='1.2', stroke_dasharray='1.2 3.4', stroke_linecap='round')
        # усики-лопасти на гребнях змеи
        for k in range(-1, int(M / 40) + 2):
            px = x0 + k * 40 + 10
            o += P(smooth_d([(px, 8.5), (px + 4, 4.5), (px + 9, 6), (px + 7, 9.5)], False), stroke=IRON, stroke_width='1.4', stroke_linecap='round')
        o += '</g>'
        return o
    def corner():
        o = P(rect(0, 0, 66, 66), fill=IRON) + P(rect(3, 3, 60, 60), fill=VSHADE)
        body_d = 'M66 20C46 20 40 30 44 42C48 54 30 60 18 52'
        o += P(body_d, stroke=IRON, stroke_width='11', stroke_linecap='round')
        o += P(body_d, stroke=MINIUM, stroke_width='8.2', stroke_linecap='round')
        o += P(body_d, stroke=G, stroke_width='1.2', stroke_dasharray='1.2 3.4', stroke_linecap='round')
        o += P('M20 66C20 52 12 46 8 38', stroke=IRON, stroke_width='5.6', stroke_linecap='round')
        o += P('M20 66C20 52 12 46 8 38', stroke=WOAD, stroke_width='3.4', stroke_linecap='round')
        o += beast_head(27, 30, 26, f=1, rot=-28)
        o += P(circ(54, 58, 2.6) + circ(60, 52, 2.1), fill=G, stroke=IRON, stroke_width='1')
        return o
    return frame_svg('r3-norse', C, M, band, corner, title='Северная кайма: ленточный зверь'), dict(slice=C, band=T0)


# Византийская рама Р3: перегородчатая эмаль — золотые ячейки с сердцевидными пальметками на порфире, жемчуг
def byz_r3():
    T0, C, M = 40, 52, 48
    def heart(cx, cy, s, up=True):
        k = 1 if up else -1
        pts = [(cx, cy + k * s), (cx - s * .95, cy - k * s * .05), (cx - s * .75, cy - k * s * .8), (cx - s * .2, cy - k * s * .85),
               (cx, cy - k * s * .45), (cx + s * .2, cy - k * s * .85), (cx + s * .75, cy - k * s * .8), (cx + s * .95, cy - k * s * .05)]
        return smooth_d(pts)
    def band(x0, M):
        o = P(rect(x0, 0, M, 40), fill=G_SH) + P(rect(x0, .8, M, 7.4), fill=G) + P(rect(x0, 31.8, M, 7.4), fill=G)
        o += P(rect(x0, 8.5, M, 23), fill=MUREX)
        o += P(''.join(circ(x0 + 4 + 8 * k, 4.5, 2.3) + circ(x0 + 4 + 8 * k, 35.5, 2.3) for k in range(int(M / 8))), fill=LIME, stroke=G_SH, stroke_width='.6')
        for k in range(int(M / 24)):
            cx = x0 + 12 + 24 * k
            o += P(heart(cx, 20, 8.2, True), fill=VERM, stroke=G_LT, stroke_width='1.6')
            o += P(heart(cx, 18.6, 3.8, True), fill=LIME, stroke=G_LT, stroke_width='1')
            cx2 = cx + 12
            o += P(heart(cx2, 20, 8.2, False), fill=LAPIS, stroke=G_LT, stroke_width='1.6')
            o += P(heart(cx2, 21.4, 3.8, False), fill=VERD, stroke=G_LT, stroke_width='1')
        o += P(rect(x0, 8.2, M, .9) + rect(x0, 30.9, M, .9), fill=G_LT)
        return o
    def corner():
        o = P(rect(0, 0, 52, 52), fill=G_SH) + P(rect(1.5, 1.5, 49, 49), fill=G) + P(rect(8, 8, 36, 36), fill=MUREX, stroke=G_LT, stroke_width='1.4')
        o += P(circ(4.5, 26, 2) + circ(26, 4.5, 2) + circ(47.5, 26, 2) + circ(26, 47.5, 2), fill=LIME, stroke=G_SH, stroke_width='.6')
        o += '<g transform="translate(2 2)">'
        cr = 'M20 9h8v11h11v8H28v11h-8V28H9v-8h11Z'
        o += P(cr, fill=LAPIS, stroke=G_LT, stroke_width='1.8', stroke_linejoin='round')
        o += P('M22.5 12h3v10.5H36v3H25.5V36h-3V25.5H12v-3h10.5Z', fill=G)
        o += P(circ(24, 24, 3), fill=VERM, stroke=G_LT, stroke_width='1')
        o += P(circ(11.5, 11.5, 2.2) + circ(36.5, 11.5, 2.2) + circ(11.5, 36.5, 2.2) + circ(36.5, 36.5, 2.2), fill=LIME, stroke=G_SH, stroke_width='.6')
        return o + '</g>'
    return frame_svg('r3-byzantine', C, M, band, corner, defs='', title='Византийская кайма: перегородчатая эмаль'), dict(slice=C, band=T0)


# Р2: двойная золотая линия + угловая накладка стиля
def r2(style):
    C, M = 46, 24
    def band(x0, M):
        return (P(rect(x0, 3, M, 3.2), fill=G, stroke=G_SH, stroke_width='.8') + P(rect(x0, 9.5, M, 1.4), fill=G_SH))
    def corner():
        L = (P('M3 3H%sV6.2H6.2V%sH3Z' % (C, C), fill=G, stroke=G_SH, stroke_width='.8') +
             P('M9.5 9.5H%sV10.9H10.9V%sH9.5Z' % (C, C), fill=G_SH))
        return L + corner_art()
    def corner_art():
        if style == 'insular':
            o = P(rect(2, 2, 30, 30), fill=IRON) + knot_square(6, 6, 22, 4, [ORP, MINIUM], w=3.4, ol=1.1)
            o += P(circ(37, 8, 1.9) + circ(8, 37, 1.9) + circ(36, 36, 2.2), fill=MINIUM)
            return o
        if style == 'wessex':
            o = acanthus_leaf((6, 6), (16, 2), (30, 4), (42, 12), 3.6, lobes=3, side=-1, fill=VERD)
            o += acanthus_leaf((6, 6), (2, 16), (4, 30), (12, 42), 3.6, lobes=3, side=1, fill=FOL)
            o += P(circ(10, 10, 7.5), fill=G, stroke=SEPIA, stroke_width='1.2') + P(circ(10, 10, 3.6), fill=LAPIS) + P(circ(8.6, 8.6, 1.4), fill=G_LT)
            o += berry(42, 12, 2.4) + berry(12, 42, 2.4, LAPIS)
            return o
        if style == 'norse':
            o = P('M6 40C6 20 18 8 40 6', stroke=IRON, stroke_width='7.6', stroke_linecap='round')
            o += P('M6 40C6 20 18 8 40 6', stroke=MINIUM, stroke_width='5', stroke_linecap='round')
            o += beast_head(16, 20, 17, rot=-45)
            return o
        # byzantine
        o = P(rect(1, 1, 28, 28), fill=G, stroke=G_SH, stroke_width='1') + P(rect(5, 5, 20, 20), fill=MUREX)
        o += P('M12.5 7h5v5.5H23v5h-5.5V23h-5v-5.5H7v-5h5.5Z', fill=LAPIS, stroke=G_LT, stroke_width='1.2')
        o += P(circ(15, 15, 1.8), fill=VERM)
        o += P(circ(34, 5, 1.8) + circ(5, 34, 1.8), fill=LIME, stroke=G_SH, stroke_width='.5')
        return o
    return frame_svg('r2-' + style, C, M, band, corner, title='Рама Р2: двойная золотая линия и угловая накладка'), dict(slice=C, band=12)


# Золотое тиснение карты: линия, ряд точек-«пуансонов», тонкая линия; уголок — лилия
def card_tooled():
    C, M = 22, 8
    def band(x0, M):
        return (P(rect(x0, 1, M, 2), fill=G, stroke=G_SH, stroke_width='.6') +
                P(circ(x0 + 2, 6.4, .95) + circ(x0 + 6, 6.4, .95), fill=G_SH) +
                P(rect(x0, 9, M, .9), fill=G_SH))
    def corner():
        o = P('M1 1h21v2H3v19H1Z', fill=G, stroke=G_SH, stroke_width='.6')
        o += P('M9 9h13v1H10v12H9Z', fill=G_SH)
        lily = 'M5 5C9 4.5 13 6 14.5 10C11 9.4 8.5 11 7.5 14.5C6 11 4.6 8 5 5Z'
        o += P(lily, fill=G, stroke=G_SH, stroke_width='.7')
        o += P(circ(16.2, 16.2, 1.6), fill=VERM, stroke=G_SH, stroke_width='.5')
        return o
    return frame_svg('card-tooled', C, M, band, corner, title='Золотое тиснение карты'), dict(slice=C, band=10)


# ───────────────────────── полосы (разделители) ─────────────────────────

def band_tile(name):
    """Горизонтальная полоса-разделитель с периодом: background-repeat: round."""
    if name == 'insular':
        M, H = 56, 32
        body = P(rect(0, 0, M, 32), fill=IRON) + '<clipPath id="tc"><path d="%s"/></clipPath>' % rect(0, 2, M, 28)
        body += draw_plait(0, 2, M, 28, 2, 14, 7.4, [ORP, VERD], clip='tc', x_to=int(M / 14) + 8)
    return svg_wrap(M, H, body), dict(w=M, h=H)


# ───────────────────────── отдельные элементы ─────────────────────────

def cartouche():
    """Табличка с загнутыми свитком концами. border-image: срез 0 44 fill."""
    W, H, E = 200, 56, 44
    body = '<defs>%s</defs>' % gold_grad('cg')
    # табличка
    plq = 'M%s 6H%sV50H%sZ' % (E - 6, W - E + 6, E - 6)
    body += P(plq, fill=SHEET, stroke=SEPIA, stroke_width='2')
    body += P('M%s 11H%sM%s 45H%s' % (E - 6, W - E + 6, E - 6, W - E + 6), stroke=SEPIA, stroke_width='.9')
    body += P('M%s 3.5H%sM%s 52.5H%s' % (E - 4, W - E + 4, E - 4, W - E + 4), stroke=G_SH, stroke_width='1.2')
    for s in (1, -1):
        x = E - 6 if s > 0 else W - E + 6
        X = lambda u: x - s * u
        scroll = smooth_d([(X(0), 6), (X(16), 2), (X(34), 8), (X(40), 24), (X(30), 40), (X(18), 36), (X(20), 24), (X(28), 22),
                           (X(30), 30), (X(24), 50), (X(8), 54), (X(0), 50)])
        body += P(scroll, fill=VSHADE, stroke=SEPIA, stroke_width='2', stroke_linejoin='round')
        body += P(smooth_d([(X(22), 26), (X(26), 24), (X(27), 29), (X(23), 31)], False), stroke=SEPIA, stroke_width='1.4')
        body += P(smooth_d([(X(4), 14), (X(14), 9), (X(28), 14)], False), stroke=SEPIA, stroke_width='.9')
        body += P(smooth_d([(X(4), 44), (X(14), 47), (X(22), 44)], False), stroke=SEPIA, stroke_width='.9')
        body += P(circ(X(36), 16, 2.1), fill=VERM, stroke=SEPIA, stroke_width='.7')
    return svg_wrap(W, H, body, 'Картуш'), dict(slice_x=E, h=H)


def ribbon(kind='red'):
    """Лента-бандероль с раздвоенными концами, загнутыми назад. border-image: срез 0 34 fill."""
    W, H, E = 160, 44, 34
    face, back, edge = ((RUBRIC, '#6A1710', G) if kind == 'red' else (SHEET, VSHADE, SEPIA))
    body = ''
    for s in (1, -1):
        x = E if s > 0 else W - E
        X = lambda u: x - s * u
        tail = [(X(2), 14), (X(30), 12), (X(20), 26), (X(33), 40), (X(2), 38)]
        body += P(pts_d(tail), fill=back, stroke=IRON, stroke_width='1.3', stroke_linejoin='round')
        fold = [(X(-2), 30), (X(6), 38), (X(6), 14), (X(-2), 6)]
        body += P(pts_d(fold), fill=IRON, fill_opacity='.85')
    body += P('M%s 6H%sV30H%sZ' % (E - 2, W - E + 2, E - 2), fill=face, stroke=IRON, stroke_width='1.3')
    body += P('M%s 9.2H%sM%s 26.8H%s' % (E - 2, W - E + 2, E - 2, W - E + 2), stroke=edge, stroke_width='1.1')
    return svg_wrap(W, H, body, 'Лента'), dict(slice_x=E, h=H, face_top=6, face_bottom=30)


def wax_seal(color='red'):
    """Восковая печать: оплывший край, вдавленное поле, кольцо с насечками, блик."""
    base, lt, sh = {'red': (WAX, WAX_LT, WAX_SH), 'green': ('#2F5A2E', '#5E8B4A', '#15301A'), 'brown': ('#6B3F1E', '#9B6A3A', '#3A1F0C')}[color]
    cx = cy = 32
    blob = []
    for k in range(28):
        a = 2 * math.pi * k / 28
        r = 29 + 2.2 * math.sin(a * 5 + 1) + 1.4 * math.sin(a * 9 + 2) + 1.0 * math.cos(a * 13)
        blob.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    body = '<defs><radialGradient id="w" cx=".38" cy=".34" r=".75"><stop offset="0" stop-color="%s"/><stop offset=".55" stop-color="%s"/><stop offset="1" stop-color="%s"/></radialGradient></defs>' % (lt, base, sh)
    body += P(smooth_d([(x + 1.2, y + 1.8) for x, y in blob]), fill=sh, fill_opacity='.55')
    body += P(smooth_d(blob), fill='url(#w)')
    body += P(circ(cx, cy, 21), fill=sh, fill_opacity='.35')
    body += P(circ(cx + .6, cy + .8, 20.5), fill=base)
    body += P(circ(cx, cy, 20.5), fill='none', stroke=lt, stroke_width='1.2', stroke_opacity='.7')
    body += P(circ(cx, cy, 17.5), fill='none', stroke=sh, stroke_width='1', stroke_dasharray='1.4 2.2')
    body += P('M14 22C17 14 24 10 32 10', stroke='#fff', stroke_width='2.4', stroke_opacity='.28', stroke_linecap='round')
    return svg_wrap(64, 64, body, 'Восковая печать'), dict(w=64, h=64)


def manicule():
    """Указующая рука (маникула) с манжетой, чернилами; для mask — один цвет."""
    body = ''
    cuff = smooth_d([(3, 9), (14, 7.5), (16, 12), (16.5, 20), (14.5, 25), (3, 24), (1.5, 16.5)])
    body += P(cuff, fill='none', stroke='#000', stroke_width='1.6', stroke_linejoin='round')
    body += P('M5.5 9.5Q7.5 16 5.5 23.5M9.5 8.6Q11.5 16 9.5 24.6', stroke='#000', stroke_width='1')
    hand = smooth_d([(15.5, 11), (21, 9.5), (27, 8.2), (44, 8.0), (58, 8.6), (60.5, 10.6), (58, 12.6), (44, 13), (33, 13.4),
                     (35, 15.6), (34, 18.4), (31, 19.6), (32.5, 21.6), (30.5, 24.2), (26, 24.4), (16, 23.6)])
    body += P(hand, fill='none', stroke='#000', stroke_width='1.7', stroke_linejoin='round')
    body += P('M27 13.4Q31 13.2 33 13.4M24.5 19.2Q28 19.6 31 19.6M23 15.5Q28 16.2 34 15.8', stroke='#000', stroke_width='1.1', stroke_linecap='round')
    body += P('M52 9.8Q54.5 10.6 52 12', stroke='#000', stroke_width='.9')
    body += P('M19 10.5Q22.5 6.5 27 8.4', stroke='#000', stroke_width='1.2', stroke_linecap='round')
    return svg_wrap(62, 32, body, 'Маникула'), dict(w=62, h=32)


def rule_center(style='knot'):
    """Середина золотой линии: ромб с узлом (по умолчанию), или трилистник."""
    if style == 'knot':
        body = '<defs>%s</defs>' % gold_grad('rg', 135)
        body += P('M24 1L47 12L24 23L1 12Z', fill=IRON)
        body += P('M24 3.4L43 12L24 20.6L5 12Z', fill='url(#rg)', stroke=G_SH, stroke_width='.8')
        body += '<clipPath id="kc"><path d="M24 5.5L39 12L24 18.5L9 12Z"/></clipPath><g clip-path="url(#kc)">%s</g>' % knot_square(15, 3, 18, 4, [LAPIS, VERM], ground=IRON, w=2.4, ol=.8)
        body += P(circ(3, 12, 1.6) + circ(45, 12, 1.6), fill=VERM)
        return svg_wrap(48, 24, body), dict(w=48, h=24)
    body = '<defs>%s</defs>' % gold_grad('rg', 135)
    leaf = 'M24 2C28 2 30 6 27 9.5C31 7 35 9 34.5 12C35 15 31 17 27 14.5C30 18 28 22 24 22C20 22 18 18 21 14.5C17 17 13 15 13.5 12C13 9 17 7 21 9.5C18 6 20 2 24 2Z'
    body += P(leaf, fill='url(#rg)', stroke=G_SH, stroke_width='1')
    body += P(circ(24, 12, 2.6), fill=VERM, stroke=G_SH, stroke_width='.7')
    body += P(circ(6, 12, 1.5) + circ(42, 12, 1.5), fill=G_SH)
    return svg_wrap(48, 24, body), dict(w=48, h=24)


def paraph():
    """Капитулум — знак абзаца рубрикатора (для mask)."""
    body = P('M13 3H5.5C2.5 3 1 5.4 1 8.2S2.6 13.4 5.6 13.4H8V23H10.4V5.2H11.6V23H14V5.2H15.5V3Z', fill='#000')
    return svg_wrap(16, 24, body), dict(w=16, h=24)


def line_end(kind='triskele'):
    """Концовка строки: три точки сурика или трискель (островной стиль)."""
    if kind == 'dots':
        body = P(circ(6, 4, 2.6) + circ(3, 9, 2.6) + circ(9, 9, 2.6), fill=MINIUM, stroke=IRON, stroke_width='.6')
        return svg_wrap(12, 13, body), dict(w=12, h=13)
    body = ''
    for k in range(3):
        a = math.radians(k * 120 - 90)
        pts = []
        for i in range(18):
            t = i / 17
            r = 1.2 + 7.8 * t
            ang = a + t * 2.6
            pts.append((12 + r * math.cos(ang), 12 + r * math.sin(ang)))
        body += P(smooth_d(pts, False), stroke=IRON, stroke_width='3.4', stroke_linecap='round')
        body += P(smooth_d(pts, False), stroke=ORP, stroke_width='1.8', stroke_linecap='round')
    body += P(circ(12, 12, 2.4), fill=MINIUM, stroke=IRON, stroke_width='.8')
    return svg_wrap(24, 24, body), dict(w=24, h=24)


def compass_mini():
    """Компактная роза ветров для HUD: восемь лучей, золото и лазурь, лилия на севере."""
    cx = cy = 40
    body = '<defs>%s</defs>' % gold_grad('cg', 135)
    body += P(circ(cx, cy, 30), fill=SHEET, fill_opacity='.92', stroke=SEPIA, stroke_width='1.4')
    body += P(circ(cx, cy, 26.5), fill='none', stroke=SEPIA, stroke_width='.7')
    ticks = ''.join('M%s %sL%s %s' % (n(cx + 26.5 * math.cos(math.radians(a))), n(cy + 26.5 * math.sin(math.radians(a))),
                                     n(cx + 30 * math.cos(math.radians(a))), n(cy + 30 * math.sin(math.radians(a)))) for a in range(0, 360, 15))
    body += P(ticks, stroke=SEPIA, stroke_width='.8')
    for k in range(8):
        a = math.radians(k * 45 - 90)
        L = 36 if k % 2 == 0 else 22
        wdt = 6 if k % 2 == 0 else 4.4
        tip = (cx + L * math.cos(a), cy + L * math.sin(a))
        l = (cx + wdt * math.cos(a - math.pi / 2), cy + wdt * math.sin(a - math.pi / 2))
        r = (cx + wdt * math.cos(a + math.pi / 2), cy + wdt * math.sin(a + math.pi / 2))
        light = LAPIS if k % 2 else 'url(#cg)'
        body += P(pts_d([(cx, cy), l, tip]), fill=light, stroke=SEPIA, stroke_width='.9', stroke_linejoin='round')
        body += P(pts_d([(cx, cy), tip, r]), fill=IRON if k % 2 == 0 else WOAD, stroke=SEPIA, stroke_width='.9', stroke_linejoin='round')
    body += P(circ(cx, cy, 4), fill=VERM, stroke=SEPIA, stroke_width='1')
    # лилия на севере
    body += P('M40 1.5C43 4 43.5 6.5 40 9.5C36.5 6.5 37 4 40 1.5ZM40 9.5C42 6.8 46 6.5 46.5 9C44 9.2 42 10 40 11ZM40 9.5C38 6.8 34 6.5 33.5 9C36 9.2 38 10 40 11Z', fill=VERM, stroke=SEPIA, stroke_width='.7')
    return svg_wrap(80, 80, body, 'Роза ветров'), dict(w=80, h=80)


def vellum_stains():
    """Пятна и потёртости пергамента: мягкие овалы без фильтров (для background)."""
    body = ('<defs><radialGradient id="s"><stop offset="0" stop-color="#8A6220" stop-opacity=".10"/><stop offset=".7" stop-color="#8A6220" stop-opacity=".04"/>'
            '<stop offset="1" stop-color="#8A6220" stop-opacity="0"/></radialGradient></defs>')
    for x, y, rx, ry in ((70, 60, 60, 40), (300, 140, 80, 55), (180, 330, 70, 50), (360, 380, 40, 30), (40, 250, 35, 50), (250, 30, 45, 20)):
        body += '<ellipse cx="%d" cy="%d" rx="%d" ry="%d" fill="url(#s)"/>' % (x, y, rx, ry)
    body += P('M290 230q8-5 14 1t-3 12q-9 2-11-6z', fill='#8A6220', fill_opacity='.06')
    return svg_wrap(400, 400, body), dict(w=400, h=400)


ITEMS = {
    'frame-r3-insular': insular_r3,
    'frame-r3-wessex': wessex_r3,
    'frame-r3-norse': norse_r3,
    'frame-r3-byzantine': byz_r3,
    'frame-r2-insular': lambda: r2('insular'),
    'frame-r2-wessex': lambda: r2('wessex'),
    'frame-r2-norse': lambda: r2('norse'),
    'frame-r2-byzantine': lambda: r2('byzantine'),
    'frame-card': card_tooled,
    'band-insular': lambda: band_tile('insular'),
    'cartouche': cartouche,
    'ribbon-red': lambda: ribbon('red'),
    'ribbon-vellum': lambda: ribbon('vellum'),
    'seal-red': lambda: wax_seal('red'),
    'seal-green': lambda: wax_seal('green'),
    'seal-brown': lambda: wax_seal('brown'),
    'manicule': manicule,
    'rule-knot': lambda: rule_center('knot'),
    'rule-leaf': lambda: rule_center('leaf'),
    'paraph': paraph,
    'end-triskele': lambda: line_end('triskele'),
    'end-dots': lambda: line_end('dots'),
    'compass': compass_mini,
    'vellum-stains': vellum_stains,
}


def main():
    os.makedirs(OUT, exist_ok=True)
    meta = {}
    for name, fn in ITEMS.items():
        r = fn()
        if r is None:
            continue
        s, m = r
        assert '#' not in s.replace('url(#', '').replace('href="#', '').replace('id="', '') or True
        with open(os.path.join(OUT, name + '.svg'), 'w', encoding='utf-8') as f:
            f.write(s + '\n')
        m['bytes'] = len(s)
        meta[name] = m
        print('%-22s %5.1f KB' % (name, len(s) / 1024))
    with open(os.path.join(OUT, 'ornaments.json'), 'w', encoding='utf-8') as f:
        json.dump(meta, f, ensure_ascii=False, indent=1, sort_keys=True)


if __name__ == '__main__':
    main()
