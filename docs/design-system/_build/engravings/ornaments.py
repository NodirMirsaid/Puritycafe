"""Гравированный орнамент: картуш карты, роза ветров, четыре концовки."""
import math, random
from woodcut import Cut, smooth, ell, rect, sstep, clamp, lerp, ribbon, densify
from woodcut_kit import longship, waves, glory, banner_ribbon, shield_disc

LT = (-0.6, -0.8)

def strand_piece(C, pts, w, outline=3.0):
    """Белая лента с чёрным контуром — прядь плетёнки."""
    rg = ribbon(pts, w, w)
    C.ink([ribbon(pts, w + outline * 2, w + outline * 2)])
    C.paper([rg])
    C.line(pts, w * 0.16, w * 0.16)        # осевая бороздка

def plait(C, x0, x1, y, amp, period, w, outline=3.0):
    """Двухпрядная плетёнка: на каждом перекрестье пряди по очереди сверху."""
    def strand(ph):
        return [(x, y + amp * math.sin((x - x0) / period * 2 * math.pi + ph)) for x in [x0 + (x1 - x0) * k / 240 for k in range(241)]]
    a, b = strand(0), strand(math.pi)
    strand_piece(C, a, w, outline); strand_piece(C, b, w, outline)
    # перекрестья: каждые полпериода; сверху — по очереди
    n = int((x1 - x0) / (period / 2))
    for k in range(1, n):
        xc = x0 + k * period / 2
        top = a if k % 2 else b
        seg = [p for p in top if abs(p[0] - xc) < period * 0.16]
        if len(seg) > 2:
            strand_piece(C, seg, w, outline)

def beast_head(C, x, y, s, f=1):
    """Звериная голова в духе стилей Борре/Еллинге: вытянутая морда с загнутой
    губой, миндалевидный глаз, грива-«лопасть» завитком назад."""
    P = lambda u, v: (x + f * u * s, y + v * s)
    # грива-лопасть
    C.line([P(0.15, -0.3), P(-0.2, -0.62), P(-0.55, -0.55), P(-0.6, -0.3), P(-0.42, -0.2)], s * 0.16, s * 0.05)
    head = smooth([P(0, -0.34), P(0.45, -0.46), P(0.95, -0.36), P(1.28, -0.2), P(1.36, 0.02), P(1.2, 0.0), P(0.95, -0.05),
                   P(1.05, 0.14), P(1.3, 0.28), P(1.18, 0.42), P(0.6, 0.38), P(0.0, 0.34)], True, 5)
    C.ink([head])
    eye = smooth([P(0.3, -0.14), P(0.5, -0.3), P(0.72, -0.2), P(0.52, -0.06)], True, 4)
    C.paper([eye])
    C.ink([ell(*P(0.53, -0.18), s * 0.06, s * 0.06)])
    C.line([P(0.75, 0.06), P(1.1, 0.08)], s * 0.045, s * 0.02, 'p')
    for k in range(3):
        C.line([P(0.18 + k * 0.12, 0.12), P(0.1 + k * 0.12, 0.3)], s * 0.035, s * 0.01, 'p')
    C.line([P(1.32, -0.18), P(1.45, -0.34), P(1.36, -0.42)], s * 0.08, s * 0.03)

def tail_knot():
    C = Cut(900, 300, 'Концовка: плетёнка со звериными головами', 'Ксилографская концовка: чёрная полоса с белой двухпрядной плетёнкой, концы закусывают две звериные головы.', seed=1, bg=False)
    C.ink([rect(170, 110, 560, 80)])
    plait(C, 170, 730, 150, 26, 120, 16, 3)
    C.line([(150, 96), (750, 96)], 5, 5); C.line([(150, 204), (750, 204)], 5, 5)
    C.dots([(170 + 70 * k, 96) for k in range(9)] + [(170 + 70 * k, 204) for k in range(9)], 7)
    beast_head(C, 150, 150, 120, -1)
    beast_head(C, 750, 150, 120, 1)
    C.wash([rect(170, 110, 560, 80)], 'gold', 0.4)
    return C

def tail_quill():
    C = Cut(900, 300, 'Концовка: перо и чернильный рог', 'Ксилографская концовка: развёрнутый свиток, гусиное перо и чернильный рог.', seed=2, bg=False)
    sc = smooth([(220, 210), (230, 150), (680, 140), (690, 200)], True, 3)
    sc = [(220, 210), (225, 150), (680, 140), (685, 200)]
    C.contour(sc, 3, 6, LT); C.paper([sc])
    C.screen([sc], lambda x, y: 0.15 + 0.5 * sstep(150, 210, y), ('ang', 0), 7)
    for x in (220, 685):
        rl = [(x - 22, 215), (x - 22, 135), (x + 22, 135), (x + 22, 215)]
        C.contour(rl, 3, 5, LT); C.paper([rl]); C.screen([rl], lambda px, py, x=x: clamp((px - x + 22) / 44), ('ang', 90), 5)
    for k in range(3):
        C.line([(280, 165 + k * 14), (620, 160 + k * 14)], 2.5, 2.5)
    # перо
    q = [(330, 235), (420, 190), (560, 110), (640, 62), (600, 100), (520, 160), (420, 208)]
    C.contour(smooth(q, True, 3), 2, 4, LT); C.paper([smooth(q, True, 3)])
    C.screen([smooth(q, True, 3)], lambda x, y: 0.6, ('ang', 60), 5)
    C.line([(300, 250), (640, 62)], 4, 2)
    # рог
    horn = smooth([(720, 230), (730, 160), (760, 110), (790, 100), (780, 150), (765, 230)], True, 4)
    C.contour(horn, 3, 5, LT); C.paper([horn]); C.screen([horn], lambda x, y: 0.4 + 0.5 * sstep(730, 785, x), ('guide', [(720, 230), (770, 100)], (1, 0.2), -8, 8), 6)
    C.line([(712, 232), (772, 232)], 10, 10)
    C.wash([horn], 'gold', 0.35)
    return C

def tail_longship():
    C = Cut(900, 300, 'Концовка: ладья на волне', 'Ксилографская концовка: ладья под прямым парусом на гребнях волн.', seed=3, bg=False)
    C.paper([rect(120, 200, 660, 80)])
    for k in range(6):
        x = 140 + k * 110
        C.line([(x, 240), (x + 30, 222), (x + 60, 226), (x + 80, 240)], 4, 7)
        C.line([(x + 46, 222), (x + 56, 212), (x + 66, 220)], 4, 1)
    for k in range(3):
        C.line([(180 + k * 40, 262 + k * 8), (720 - k * 40, 262 + k * 8)], 3 - k * 0.7, 3 - k * 0.7)
    longship(C, 450, 222, 430, f=1, sail='full', shields=True, crew=0, light=LT, seed=5, sail_shade=0.6)
    C.wash([rect(120, 200, 660, 80)], 'woad', 0.3)
    return C

def tail_vine():
    C = Cut(900, 300, 'Концовка: лоза и крест в круге', 'Ксилографская концовка: виноградная лоза с гроздьями расходится от креста в круге.', seed=4, bg=False)
    for s in (-1, 1):
        stem = [(450 + s * 70, 150)] + [(450 + s * (70 + 50 * k), 150 + 26 * math.sin(k * 1.3)) for k in range(1, 8)]
        C.line(smooth(stem, False, 4), 9, 3)
        for k in range(1, 7):
            px, py = 450 + s * (70 + 50 * k), 150 + 26 * math.sin(k * 1.3)
            up = -1 if k % 2 else 1
            # лист
            leaf = smooth([(px, py), (px + s * 10, py + up * 24), (px + s * 30, py + up * 40), (px + s * 36, py + up * 18), (px + s * 22, py + up * 6)], True, 3)
            C.ink([leaf]); C.line([(px + s * 4, py + up * 4), (px + s * 28, py + up * 30)], 2, 1, 'p')
            if k % 2 == 0:
                for i in range(6):
                    gx = px - s * 6 + (i % 3) * 9 * s
                    gy = py - up * (18 + (i // 3) * 10 + (i % 2) * 3)
                    C.paper([ell(gx, gy, 6, 6)]); C.contour(ell(gx, gy, 6, 6), 2, 3)
            C.line([(px, py), (px - s * 10, py - up * 20), (px - s * 2, py - up * 30), (px - s * 12, py - up * 34)], 2.5, 1)
    C.ink([ell(450, 150, 66, 66)])
    C.paper([ell(450, 150, 54, 54)])
    C.ink([rect(440, 104, 20, 92), rect(404, 140, 92, 20)])
    C.ink([ell(450, 150, 16, 16)]); C.paper([ell(450, 150, 7, 7)])
    C.wash([ell(450, 150, 66, 66)], 'vermilion', 0.4)
    return C

def rose():
    C = Cut(600, 600, 'Роза ветров', 'Гравированная роза ветров: восемь лучей, разделённых на чёрную и белую грани; на севере — крест.', seed=5, bg=False)
    c = (300, 310)
    C.contour(ell(c[0], c[1], 250, 250, n=80), 8, 8, LT)
    C.contour(ell(c[0], c[1], 222, 222, n=80), 3, 3, LT)
    for k in range(64):
        a = math.radians(k * 360 / 64)
        r0 = 226 if k % 2 else 214
        C.line([(c[0] + math.cos(a) * r0, c[1] + math.sin(a) * r0), (c[0] + math.cos(a) * 244, c[1] + math.sin(a) * 244)], 3, 3)
    def point(a, R, w):
        a = math.radians(a)
        tip = (c[0] + math.cos(a) * R, c[1] + math.sin(a) * R)
        l = (c[0] + math.cos(a + math.pi / 2) * w, c[1] + math.sin(a + math.pi / 2) * w)
        r = (c[0] + math.cos(a - math.pi / 2) * w, c[1] + math.sin(a - math.pi / 2) * w)
        C.contour([c, l, tip], 2, 3, LT); C.paper([[c, l, tip]])
        C.ink([[c, tip, r]])
    for k in range(8):
        a = -90 + 45 * k + 22.5
        point(a, 120, 18)
    for k in range(4):
        point(-45 + 90 * k, 160, 26)
    for k in range(4):
        point(-90 + 90 * k, 212, 34)
    C.ink([ell(c[0], c[1], 26, 26)]); C.paper([ell(c[0], c[1], 14, 14)]); C.ink([ell(c[0], c[1], 6, 6)])
    C.ink([rect(292, 18, 16, 62), rect(274, 36, 52, 14)])
    C.wash([ell(c[0], c[1], 250, 250)], 'gold', 0.18)
    return C

def cartouche():
    C = Cut(1000, 600, 'Картуш карты', 'Гравированный картуш: светлая табличка в чёрной рамке с белой плетёнкой, по сторонам звериные головы, внизу лента для года.', seed=6, bg=False)
    # чёрная рамка-доска
    outer = [(170, 150), (830, 150), (860, 180), (860, 420), (830, 450), (170, 450), (140, 420), (140, 180)]
    C.ink([outer])
    inner = [(215, 180), (785, 180), (800, 195), (800, 405), (785, 420), (215, 420), (200, 405), (200, 195)]
    C.paper([inner])
    C.contour(inner, 3, 5, LT)
    plait(C, 200, 800, 165, 8, 50, 6, 2)
    plait(C, 200, 800, 435, 8, 50, 6, 2)
    for x in (155, 845):
        C.paper([ell(x, 300, 9, 9)])
        for k in range(4):
            C.paper([ell(x, 210 + k * 60, 5, 5)])
    beast_head(C, 140, 300, 110, -1)
    beast_head(C, 860, 300, 110, 1)
    # навершие: крест в круге
    C.ink([ell(500, 112, 42, 42)]); C.paper([ell(500, 112, 32, 32)])
    C.ink([rect(493, 84, 14, 56), rect(472, 105, 56, 14)])
    # лента под годом
    banner_ribbon(C, 320, 680, 492, 62, light=LT, sag=0.1, sp=5)
    C.wash([outer], 'gold', 0.3)
    return C
