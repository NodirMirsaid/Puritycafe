"""PL-867-01. Корабли Великого войска у речного берега: высадка (Уз у Йорка, 866–867)."""
import math, random
from engrave import Plate, smooth, ell, rect, ribbon, clamp, lerp
from motifs import sky, cloud, rays, birds, water, ground, grass, reeds, ship, figure, bare_tree, leafy_tree

def plate():
    P = Plate(1600, 900, title='Корабли Великого войска у речного берега',
              desc='Гравюра: клинкерные корабли данов вытащены носами на берег реки, воины сходят на сушу; за рекой — лагерь с валом и шатрами.')
    SUN = (300, 318)
    def glow(x, y):
        d = math.hypot(x - SUN[0], (y - SUN[1]) * 1.4)
        return -0.45 * clamp(1 - d / 520)
    sky(P, 352, top=0.66, bottom=0.18, extra=glow)
    rays(P, SUN[0], SUN[1], 352, x0=0, x1=1100, tone=0.22, every=5, r0=70, r1=700)
    cloud(P, 1250, 95, 820, 190, seed=8, tone=0.3, lumps=9)
    cloud(P, 640, 70, 520, 120, seed=5, tone=0.22)
    cloud(P, 130, 120, 360, 90, seed=3, tone=0.12)
    cloud(P, 820, 235, 420, 60, seed=11, tone=0.05, depth=0.3)
    birds(P, [(760, 160), (800, 140), (836, 172), (712, 186), (870, 128)], 15)
    # дальний берег
    ground(P, smooth([(-10, 340), (160, 322), (380, 334), (600, 318), (860, 336), (1200, 326), (1610, 334)], False, 6), 392, tone=0.28, depth=0.55, outline=0.7)
    # лагерь: вал, шатры, дымы
    for i, x in enumerate([1010, 1075, 1150, 1225, 1310, 1385, 1450]):
        hgt = 38 + (i % 3) * 6
        P.shape([(x - 26, 368), (x - 4, 368 - hgt), (x + 4, 368 - hgt), (x + 26, 368)], tone=0.42, hatch=('angle', 75, 0), relief=0.45, depth=0.45, lit=(x - 20, 340))
        P.stroke([(x, 368 - hgt), (x, 368 - hgt - 10)], 0.6, depth=0.45)
    ground(P, smooth([(930, 392), (980, 366), (1200, 360), (1480, 362), (1540, 392)], False, 6), 400, tone=0.48, depth=0.35, outline=0.8)
    for sx in (1120, 1340):
        P.stroke(smooth([(sx, 330), (sx - 12, 290), (sx + 10, 250), (sx - 6, 205), (sx + 18, 170)], False, 6), 0.7, 0.25, depth=0.3)
    leafy_tree(P, 860, 345, 74, seed=2, depth=0.6, tone=0.3)
    leafy_tree(P, 905, 340, 58, seed=6, depth=0.6, tone=0.3)
    # река с солнечной дорожкой
    def sunpath(x, y):
        return -0.32 * clamp(1 - abs(x - SUN[0] - (y - 380) * 0.1) / 150)
    water(P, 380, 900, top=0.2, bot=0.36, refl=[(240, 1160, 650, (0.42, 230)), (1040, 1500, 540, (0.22, 110))], amp=1.4, wl=110)
    P.items[-1].tone = (lambda f: (lambda x, y: f(x, y) + sunpath(x, y)))(P.items[-1].tone)
    # корабль под парусом — силуэт на солнечной воде
    ship(P, 430, 430, 250, d=1, mast='sail', shields=False, depth=0.35, seed=4, sail_tone=0.3, crew=0)
    # второй корабль на берегу
    ship(P, 1290, 520, 540, d=1, tilt=-4, mast='lowered', shields=True, depth=0.22, seed=9, crew=4)
    # ближний берег
    shore = smooth([(960, 620), (1060, 586), (1200, 566), (1400, 556), (1610, 552)], False, 6)
    ground(P, shore + [(1610, 640)], 640, tone=0.16, relief=0.1, depth=0.05, rough=(0.1, 14), hatch=('angle', 8, 0))
    # главный корабль, нос вытащен на берег
    ship(P, 660, 650, 980, d=1, tilt=-5, mast='lowered', shields=True, depth=0.0, seed=1, crew=6)
    # сходят по сходням с носа
    P.shape(ribbon([(1095, 545), (1180, 600)], 16), tone=0.35, hatch=('angle', 33, 0), relief=0.2)
    figure(P, 1150, 590, 230, f=1, helm='round', shield='front', spear=30, seed=3, tone=0.34, mail=False, stride=0.7, shield_tone=0.45, depth=0.1)
    # ближний бугор с травой (правый нижний угол)
    bank = smooth([(1130, 900), (1180, 760), (1290, 712), (1450, 694), (1610, 688)], False, 6)
    ground(P, bank + [(1610, 900)], 900, tone=0.5, relief=0.25, rough=(0.12, 10))
    grass(P, 1190, 1600, 712, 30, 34, seed=4, w=0.7)
    # вожак указывает копьём вглубь страны; второй с щитом
    figure(P, 1330, 716, 430, f=1, helm='cone', shield='side', spear=62, arm_f=(70, 95), arm_b=(10, 40), seed=5, tone=0.3, stride=0.9, mail=True, sword=True, cloak_wash='vermilion')
    figure(P, 1500, 700, 400, f=1, helm=None, shield='front', spear=12, seed=8, tone=0.36, stride=0.45, shield_tone=0.12, wash=None)
    reeds(P, 0, 210, 690, 26, 110, seed=5)
    reeds(P, 1120, 1190, 770, 10, 90, seed=6)
    # раскраска: небо у солнца, вода, плащ
    P.wash([(0, 0), (1600, 0), (1600, 340), (0, 340)], 'lapis', 0.16, 2, 0)
    P.wash(ell(SUN[0], SUN[1], 300, 110), 'orpiment', 0.28, 3, 0)
    return P
