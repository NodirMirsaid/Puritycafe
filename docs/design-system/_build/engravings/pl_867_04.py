"""PL-867-04. Йорк, 21 марта 867: нортумбрийцы штурмуют Йорк, занятый данами;
гибнут оба короля, Осберт и Элла (Англосаксонская хроника) [ИСТ-A].
Обветшалые римские стены Эборакума с деревянной заплатой, ранняя весна,
деревянные дома, малая базилика. Без готики, требушетов и «кровавого орла»."""
import math
from engrave import Plate, smooth, ell, rect, ribbon, clamp, lerp
from motifs import (sky, cloud, birds, ground, grass, shieldwall, figure, bare_tree, wall_persp, rubble, smoke, house, basilica)

def plate():
    P = Plate(1600, 900, title='Йорк, 21 марта 867 года',
              desc='Гравюра: нортумбрийцы со щитами и копьями бегут к пролому в обветшалой римской стене Йорка, занятого данами; за стеной горят деревянные дома и видна малая церковь.')
    sky(P, 420, top=0.52, bottom=0.12, ang=-4)
    cloud(P, 280, 70, 640, 140, seed=41, tone=0.25)
    cloud(P, 1330, 60, 700, 150, seed=42, tone=0.3)
    # город за стеной
    smoke(P, 820, 360, 330, 70, seed=5, tone=0.6, lean=0.55)
    smoke(P, 1290, 300, 240, 50, seed=8, tone=0.45, lean=0.7)
    ground(P, [(-10, 420), (1610, 410)], 560, tone=0.32, depth=0.4, layers=2)
    basilica(P, 900, 432, 190, 92, depth=0.35)
    for i, (hx, hw) in enumerate([(600, 96), (700, 84), (1110, 104), (1240, 90), (1380, 100)]):
        house(P, hx, 440 + (i % 2) * 6, hw, 48, depth=0.42, door=False)
    bare_tree(P, 1050, 440, 130, seed=3, depth=0.45)
    # стена: фронтально, с проломом и деревянной заплатой справа
    wall_persp(P, -20, 1620, 330, 340, 640, 630, courses=13, tone=0.24, seed=4, ruin=0.05, gap=(600, 1000), timber=(1180, 1440), lit=(0, 200))
    rubble(P, 800, 650, 520, 190, seed=2, n=20)
    # римская интервальная башня
    front = rect(220, 190, 150, 470)
    side = [(370, 190), (410, 205), (410, 650), (370, 660)]
    P.shape(side, tone=0.6, hatch=('angle', 90, 0), relief=0.2, outline=1.4, cross=10)
    P.shape(front, tone=0.22, hatch=('angle', 0, 0), relief=0.35, outline=1.6, lit=(220, 190), rough=(0.05, 18))
    for k in range(1, 19):
        y = 190 + k * 25
        P.stroke([(220, y), (370, y)], 0.65, within=front)
        P.stroke([(370, y), (410, y + 12)], 0.65, within=side)
        x = 220 + (k % 2) * 22
        while x < 370:
            P.stroke([(x, y - 25), (x, y)], 0.45, within=front)
            x += 44
    for f in (0.4, 0.42):
        P.stroke([(220, 190 + 470 * f), (370, 190 + 470 * f)], 1.0, within=front)
    P.shape([(270, 330), (270, 296)] + ell(285, 296, 15, 15, 0, 10, 180, 360) + [(300, 330)], tone=0.85, hatch=('angle', 90, 0), cross=0, relief=0, outline=1.0)
    for k, (mx, mh) in enumerate([(222, 34), (262, 30), (302, 18), (342, 34)]):
        P.shape(rect(mx, 190 - mh, 26, mh), tone=0.3, hatch=('angle', 0, 0), relief=0.3, outline=1.2)
    # даны на стене и в проломе
    figure(P, 1250, 330, 120, f=-1, helm='cone', shield='front', spear=40, seed=31, depth=0.25, tone=0.45)
    figure(P, 1330, 332, 116, f=-1, helm=None, shield='front', spear=20, seed=32, depth=0.25, tone=0.45)
    figure(P, 760, 520, 170, f=-1, helm='cone', shield='front', spear=62, seed=21, tone=0.4, depth=0.12, stride=0.7)
    figure(P, 860, 512, 160, f=-1, helm=None, shield='front', axe=True, arm_f=(150, 170), seed=22, tone=0.45, depth=0.15)
    # земля перед стеной: слякоть
    mud = smooth([(-10, 634), (500, 640), (900, 660), (1300, 630), (1610, 626)], False, 6)
    ground(P, mud + [(1610, 900), (-10, 900)], 900, tone=lambda x, y: 0.18 + 0.2 * clamp((y - 680) / 220), relief=0.1, hatch=('angle', 3, 0), layers=2)
    for (px, py, pw) in [(1050, 790, 150), (1300, 840, 200), (820, 860, 120)]:
        P.shape(ell(px, py, pw, 14), tone=0.16, hatch=('angle', 0, 0), relief=0, outline=0, layers=1, halo=2)
    # нортумбрийцы — волной к пролому
    shieldwall(P, -40, 640, 900, 360, f=1, seed=13, rows=2, helm_ratio=0.3, spear_ang=35, tones=(0.12, 0.32, 0.5),
               y1=690, H1=210, depth1=0.1, wash='vermilion')
    bare_tree(P, 1530, 900, 480, seed=9, lean=-0.25, depth=0.0, spread=1.1)
    birds(P, [(520, 120), (560, 100), (600, 135), (480, 150)], 15)
    P.wash(smooth([(760, 360), (900, 40), (1100, 60), (960, 380)], True, 4), 'shade', 0.45, 2)
    P.wash(smooth([(560, 440), (1000, 430), (1000, 460), (560, 470)], True, 4), 'minium', 0.25, 3)
    return P
