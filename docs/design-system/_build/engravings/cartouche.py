"""Картуш карты (5:3): табличка с загнутыми свитком концами, лента, роза ветров.
Текст названия и легенды кладётся поверх в HTML (название ≥ 13 px, лента ≥ 11 px)."""
import math
from engrave import Plate, smooth, ell, rect, ribbon, clamp, lerp
from motifs import banderole, compass_rose

def scroll_end(P, x, y0, y1, side, w=46):
    """Свёрнутый в трубку край пергамента: цилиндр со спиралью на торцах."""
    body = [(x - w / 2, y0), (x + w / 2, y0), (x + w / 2, y1), (x - w / 2, y1)]
    P.shape(body, tone=0.32, hatch=('angle', 90, 0), relief=0.55, outline=1.4, lit=(x - w * side, y0))
    for yy, sgn in ((y0, -1), (y1, 1)):
        P.shape(ell(x, yy, w / 2, w * 0.2, 0, 30), tone=0.06, hatch=None, relief=0, outline=1.2)
        sp = []
        for k in range(50):
            t = k / 49
            a = math.radians(t * 600)
            r = w * 0.45 * (1 - 0.8 * t)
            sp.append((x + math.cos(a) * r, yy + math.sin(a) * r * 0.42))
        P.stroke(sp, 0.8, 0.5)

def plate():
    P = Plate(1000, 600, phone_w=240, title='Картуш карты', desc='Гравированный картуш: табличка со свитками по краям, лента и роза ветров.')
    # тень-подложка таблички
    tab = smooth([(170, 170), (500, 150), (830, 170), (850, 300), (830, 430), (500, 450), (170, 430), (150, 300)], True, 6)
    P.shape([(p[0] + 10, p[1] + 12) for p in tab], tone=0.55, hatch=('angle', 45, 0), relief=0, outline=0, layers=2)
    P.shape(tab, tone=lambda x, y: 0.02 + 0.22 * clamp(abs(x - 500) / 340) ** 3, hatch=('angle', 0, 0), relief=0.1, outline=1.8)
    inner = smooth([(200, 194), (500, 176), (800, 194), (818, 300), (800, 406), (500, 424), (200, 406), (182, 300)], True, 6)
    P.stroke(inner + [inner[0]], 0.7)
    for side, x in ((-1, 160), (1, 840)):
        scroll_end(P, x, 150, 450, side)
    # акантовые листья в углах
    for sx, sy, f in ((170, 170, 1), (830, 170, -1), (170, 430, 1), (830, 430, -1)):
        for k in range(3):
            a = math.radians((-60 + k * 35) * (1 if sy < 300 else -1))
            lx = sx - f * 10
            leaf = smooth([(lx, sy), (lx - f * 40 * math.cos(a) - 12, sy - 40 * math.sin(a) * (1 if sy < 300 else -1) - 6),
                           (lx - f * 70 * math.cos(a), sy - 70 * math.sin(a) * (1 if sy < 300 else -1)),
                           (lx - f * 40 * math.cos(a) + 12, sy - 40 * math.sin(a) * (1 if sy < 300 else -1) + 6)], True, 4)
            P.shape(leaf, tone=0.3, hatch=('angle', 60 * f, 0), relief=0.4, outline=1.0)
    banderole(P, 300, 700, 470, h=62, curl=48)
    compass_rose(P, 500, 92, 62, ring=True, wash='vermilion')
    return P

def rose():
    P = Plate(600, 600, phone_w=144, title='Роза ветров', desc='Гравированная роза ветров с кольцом делений и крестом над севером.')
    compass_rose(P, 300, 318, 230, ring=True, wash='vermilion')
    return P
