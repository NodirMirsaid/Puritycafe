"""Концовки (3:1, 900×300): маленькие гравюры, которыми закрывается текст
диалога, хроники или главы. Мотивы — островные (инсулярные) и англосаксонские
IX в.: плетёнка со звериными головами, перо и чернильный рог, ладья на волне,
виноградная лоза с крестом в круге. Без геральдики, готики и «кельтских»
узлов XIX в. (плетёнка — двухпрядная, как на крестах и в рукописях VIII–IX вв.)."""
import math
from engrave import Plate, smooth, ell, rect, ribbon, clamp, lerp, tf
from motifs import ship, water, birds

PW = 180   # ширина концовки на телефоне, px (README: 180 × 60)


def _beast_head(P, x, y, f, s=1.0):
    """Стилизованная звериная голова (профиль, пасть к плетёнке), f=1 — смотрит вправо."""
    U = lambda pts: [(x + px * s * f, y + py * s) for px, py in pts]
    head = smooth([(-40, -6), (-26, -26), (0, -30), (26, -20), (48, -10), (54, -2), (40, 0), (52, 8), (46, 16), (20, 14), (-6, 22), (-34, 14)], True, 4)
    P.shape(U(head), tone=0.22, hatch=('angle', 20 * f, 0), relief=0.5, outline=1.4, lit=(x - 40 * s * f, y - 30 * s))
    # глаз-миндалина и зрачок
    P.shape(U(smooth([(-6, -14), (6, -20), (16, -14), (6, -9)], True, 4)), tone=0.0, hatch=None, relief=0, outline=1.0)
    P.dots(U([(5, -14)]), 2.6)
    # завиток-хохол, уходящий назад спиралью
    sp = []
    for k in range(36):
        t = k / 35
        a = math.radians(-100 - t * 400)
        r = 26 * (1 - 0.75 * t)
        sp.append((-40 + math.cos(a) * r * 1.1 - 10, -20 + math.sin(a) * r))
    P.stroke(U(smooth([(-20, -26), (-38, -34)], False, 2) + sp), 1.3, 0.6)
    # линия губы
    P.stroke(U(smooth([(52, 6), (28, 6), (8, 10)], False, 4)), 0.8, 0.5)


def knot():
    """Двухпрядная плетёнка между двух звериных голов."""
    P = Plate(900, 300, phone_w=PW, title='Концовка: плетёнка со звериными головами',
              desc='Гравированная концовка: двухпрядная плетёнка, концы которой закусывают две звериные головы.')
    x0, x1, cy, A = 200, 700, 150, 40
    n = 8                                   # число перехлёстов
    hp = (x1 - x0) / n                      # полупериод
    W = 24
    def strand(sgn, a, b):
        pts = []
        steps = 18
        for i in range(steps + 1):
            x = lerp(a, b, i / steps)
            pts.append((x, cy + sgn * A * math.sin(math.pi * (x - x0) / hp)))
        return pts
    # куски от вершины до вершины: в каждом ровно один перехлёст;
    # сверху попеременно то одна, то другая прядь
    for c in range(n + 1):
        xc = x0 + c * hp
        a, b = max(x0 - 10, xc - hp / 2), min(x1 + 10, xc + hp / 2)
        top = 1 if c % 2 == 0 else -1
        for sgn in (-top, top):
            pts = strand(sgn, a, b)
            P.shape(ribbon(pts, W), tone=0.18, hatch=('follow', pts, None), relief=0.45, outline=1.25,
                    lit=(pts[0][0], cy - A))
            P.stroke(pts, 0.6, 0.6, within=ribbon(pts, W * 0.35))
    for xe, f in ((x0 - 62, 1), (x1 + 62, -1)):
        _beast_head(P, xe, cy + 4, f, 1.15)
    # точки-«жемчужины» над и под петлями
    pearls = []
    for c in range(n):
        xm = x0 + (c + 0.5) * hp
        pearls += [(xm, cy - A - 30), (xm, cy + A + 30)]
    P.dots(pearls, 3.2)
    for y in (cy - A - 52, cy + A + 52):
        P.stroke([(x0 + 20, y), (x1 - 20, y)], 0.7)
    return P


def quill():
    """Перо и чернильный рог над развёрнутым свитком."""
    P = Plate(900, 300, phone_w=PW, title='Концовка: перо, рог и свиток',
              desc='Гравированная концовка: гусиное перо и коровий рог с чернилами лежат на развёрнутом свитке.')
    # свиток: лист и две трубки
    sheet = smooth([(250, 178), (450, 168), (650, 178), (650, 232), (450, 224), (250, 232)], True, 5)
    P.shape(sheet, tone=lambda x, y: 0.04 + 0.2 * clamp(abs(x - 450) / 200) ** 3, hatch=('angle', 0, 0), relief=0.1, outline=1.3)
    for k in range(4):
        y = 190 + k * 9
        P.stroke(smooth([(300, y + 2), (420, y - 2 - k), (520, y - 1 - k)], False, 4), 0.55, 0.4)
    for x, side in ((240, -1), (660, 1)):
        P.shape(rect(x - 16, 166, 32, 78), tone=0.34, hatch=('angle', 90, 0), relief=0.55, outline=1.3, lit=(x - 16, 166))
        for yy in (166, 244):
            P.shape(ell(x, yy, 16, 6, 0, 24), tone=0.05, hatch=None, relief=0, outline=1.0)
            P.stroke(ell(x, yy, 8, 3, 0, 14) + [ell(x, yy, 8, 3, 0, 14)[0]], 0.6)
    # чернильный рог (стоит в подставке, раструбом вверх)
    horn = smooth([(708, 244), (700, 196), (708, 150), (734, 112), (770, 92), (778, 118), (756, 150), (744, 196), (742, 244)], True, 4)
    P.shape(horn, tone=0.36, hatch=('follow', smooth([(718, 244), (716, 170), (760, 100)], False, 5), None), relief=0.55,
            outline=1.4, lit=(700, 110))
    P.shape(ell(774, 104, 16, 7, 68, 24), tone=0.85, hatch=('angle', 0, 0), cross=60, relief=0, outline=1.1)
    for yy in (180, 214):
        P.stroke([(702, yy), (744, yy + 3)], 1.0)
    P.shape(rect(690, 240, 70, 12), tone=0.5, hatch=('angle', 0, 0), relief=0.3, outline=1.2)
    # гусиное перо по диагонали
    shaft = smooth([(330, 250), (420, 196), (520, 120), (640, 40)], False, 6)
    vane_l = smooth([(420, 196), (470, 150), (540, 98), (612, 48), (644, 38), (630, 60), (560, 116), (494, 166), (436, 200)], True, 4)
    P.shape(vane_l, tone=lambda x, y: 0.18 + 0.2 * clamp((x - 430) / 210), hatch=('angle', -20, 0), relief=0.4, outline=1.1,
            lit=(470, 120))
    for k in range(9):
        t = 0.38 + k * 0.065
        i = int(t * (len(shaft) - 1))
        px, py = shaft[i]
        P.stroke([(px, py), (px + 18 + k, py - 40 + k * 1.5)], 0.5, 0.3)
    P.stroke(shaft, 1.6, 0.9)
    P.stroke([(330, 250), (318, 258)], 1.0, 0.5)
    return P


def longship():
    """Ладья под парусом на гравированной волне."""
    P = Plate(900, 300, phone_w=PW, title='Концовка: ладья на волне',
              desc='Гравированная концовка: ладья под полосатым парусом идёт по невысокой волне, над ней две чайки.')
    fade = lambda x, y: 0.42 * clamp(1 - abs(x - 450) / 330) ** 1.3
    water(P, 214, 266, 110, 790, top=0.26, bot=0.36, amp=2.2, wl=70, seed=12)
    # гасим края воды мягко: перекрываем светлой «бумагой» по краям
    for side in (-1, 1):
        x = 450 + side * 340
        P.shape(rect(x - 60 if side < 0 else x - 20, 206, 80, 70), tone=0.0, hatch=None, relief=0, outline=0)
    ship(P, 450, 222, 440, d=1, mast='sail', shields=False, seed=31, sail_tone=0.16, tilt=-2, stem='beast')
    birds(P, [(230, 80), (262, 64), (680, 90)], 12)
    P.stroke(smooth([(200, 268), (450, 262), (700, 268)], False, 6), 0.8, 0.8)
    return P


def vine():
    """Лоза с гроздьями и листьями по сторонам креста в круге."""
    P = Plate(900, 300, phone_w=PW, title='Концовка: лоза и крест',
              desc='Гравированная концовка: в круге — равноконечный крест, от него в обе стороны идут побеги лозы с листьями и гроздьями.')
    cx, cy = 450, 150
    for f in (1, -1):
        X = lambda dx: cx + dx * f
        stem = [(X(48 + t * 330), cy + 34 * math.sin(math.pi * t * 2.2)) for t in [i / 40 for i in range(41)]]
        P.shape(ribbon(stem, 13, 4), tone=0.32, hatch=('follow', stem, None), relief=0.5, outline=1.2, lit=(cx, cy - 60))
        for j, t in enumerate((0.23, 0.68, 0.98)):
            i = int(t * 40)
            px, py = stem[min(i, 40)]
            up = -1 if math.sin(math.pi * t * 2.2) > 0 else 1
            # усик-спираль внутрь петли
            sp = []
            for k in range(30):
                u = k / 29
                a = math.radians(90 * up + u * 420 * f * -up)
                r = 26 * (1 - 0.7 * u)
                sp.append((px + f * (8 + 26 - math.cos(a) * r) * 0.9, py + up * 30 + math.sin(a) * r * 0.9 * -up))
            P.stroke([(px, py)] + sp, 1.1, 0.5)
            # лист-трилистник
            lx, ly = px + f * 6, py + up * 52
            for a in (-40, 0, 40):
                ang = math.radians(a + (90 if up > 0 else -90))
                tip = (lx + math.cos(ang) * 30 * f, ly + math.sin(ang) * 30)
                leaf = smooth([(lx, ly), ((lx + tip[0]) / 2 - 8, (ly + tip[1]) / 2 - 4), tip, ((lx + tip[0]) / 2 + 8, (ly + tip[1]) / 2 + 4)], True, 4)
                P.shape(leaf, tone=0.3, hatch=('angle', 45 * f, 0), relief=0.45, outline=1.0, lit=(lx - 20, ly - 20))
            P.stroke([(px, py), (lx, ly)], 1.0, 0.8)
            # гроздь
            if j < 2:
                gx, gy = px + f * 40, py - up * 14
                berries = [(gx + dx * f, gy + dy * -up) for dx, dy in ((0, 0), (10, 2), (20, 6), (4, 10), (14, 13), (8, 21))]
                for b in berries:
                    P.shape(ell(b[0], b[1], 6, 6, 0, 14), tone=0.5, hatch=('arcs', b[0] + 3, b[1] + 3, 1.0), relief=0.6, outline=0.9)
    # круг с крестом
    P.shape([ell(cx, cy, 54, 54, 0, 60), ell(cx, cy, 44, 44, 0, 60)], tone=0.4, hatch=('arcs', cx, cy, 1.0), relief=0.5, outline=1.4)
    arm = 30
    cross = [(cx - 8, cy - arm), (cx + 8, cy - arm), (cx + 6, cy - 8), (cx + arm, cy - 8), (cx + arm, cy + 8), (cx + 6, cy + 8),
             (cx + 8, cy + arm), (cx - 8, cy + arm), (cx - 6, cy + 8), (cx - arm, cy + 8), (cx - arm, cy - 8), (cx - 6, cy - 8)]
    P.shape(cross, tone=0.12, hatch=('angle', 90, 0), relief=0.6, outline=1.3, lit=(cx - 30, cy - 30))
    P.dots([(cx - 24, cy - 24), (cx + 24, cy - 24), (cx - 24, cy + 24), (cx + 24, cy + 24)], 3.0)
    return P
