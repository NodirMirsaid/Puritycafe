"""PL-867-08. Погребение короля: процессия с крестом и свечами несёт тело к церкви
(так Этельред I похоронен в Уимборне, 871 [ИСТ-A]); за носилками — наследник.
Шапка системной Вести «Смерть и восшествие»."""
import math, random
from woodcut import Cut, smooth, ell, rect, sstep, clamp, lerp
from woodcut_kit import sky, sun, cloud, hill, church, bare_tree, figure, raven, grass, block_frame, glory

def plate():
    C = Cut(1600, 900, 'Погребение короля',
            'Ксилография: на закате процессия идёт к каменной церкви; впереди монах с крестом и свечники, четверо несут носилки с телом под покровом с крестом, за ними наследник в венце склонил голову.', seed=871)
    L = (-0.8, -0.5)
    sky(C, 0, 560, top=0.95, bot=0.12, sp=10, extra=lambda x, y: -0.7 * clamp(1 - math.hypot(x - 260, (y - 470) * 1.5) / 520) ** 1.2)
    sun(C, 260, 470, 70, rays=26, ray_len=1.6, wedge=0.32)
    cloud(C, 760, 160, 520, 90, seed=12, light=L, shade=0.9, lumps=6)
    raven(C, 1080, 150, 34, -1)
    C.layer(1)
    hill(C, smooth([(-10, 520), (300, 500), (700, 530), (1100, 505), (1610, 520)], False, 6), 640, base=0.3, dark=0.75, sp=7, light=L, outline=(1.5, 3))
    bare_tree(C, 980, 560, 220, seed=4, w=16, spread=34)
    church(C, 1200, 600, 330, 150, light=L, sp=6, tower=True, seed=2)
    C.ink([[(1414, 600), (1414, 520)] + ell(1440, 520, 26, 30, a0=180, a1=360, n=8) + [(1466, 600)]])
    for x in (1080, 1130, 1550):
        C.line([(x, 640), (x, 590)], 7, 6); C.line([(x - 16, 606), (x + 16, 606)], 6, 6)
    # процессия
    C.layer(2)
    gnd = smooth([(-10, 640), (400, 650), (900, 640), (1610, 630)], False, 6)
    hill(C, gnd, 900, base=0.2, dark=0.85, sp=10, light=L, outline=(2, 4))
    figure(C, 1060, 760, 300, f=1, mode='ink', garment='habit', hair='hood', beard=False, stride=0.4, held='cross', arm_f=(20, 70), light=L, seed=1, rim=0.9)
    for i, x in enumerate((940, 860)):
        figure(C, x, 765, 290, f=1, mode='ink', garment='habit', hair='tonsure', beard=False, stride=0.4, held='torch', arm_f=(20, 75), light=L, seed=2 + i, rim=0.9)
    # носилки: двое носильщиков видно, покров с крестом
    figure(C, 720, 775, 300, f=1, mode='ink', stride=0.45, beard=True, arm_f=(35, 125), arm_b=(25, 135), light=L, seed=6, rim=0.8)
    figure(C, 450, 775, 300, f=1, mode='ink', stride=0.45, beard=True, arm_f=(35, 125), arm_b=(25, 135), light=L, seed=7, rim=0.8)
    C.line([(370, 540), (800, 540)], 12, 12)
    pall = smooth([(430, 540), (445, 505), (520, 492), (700, 492), (745, 505), (755, 540), (760, 610), (690, 600), (600, 612), (510, 600), (425, 610)], True, 4)
    C.contour(pall, 3, 6, L); C.paper([pall])
    C.screen([pall], lambda x, y: 0.2 + 0.6 * sstep(500, 640, y) + 0.3 * sstep(450, 760, x), ('ang', 90), 9)
    C.ink([rect(581, 500, 18, 100), rect(548, 528, 84, 18)])
    C.line([(430, 588), (758, 588)], 4, 4)
    figure(C, 585, 790, 310, f=1, mode='ink', stride=0.45, beard=True, arm_f=(35, 125), arm_b=(25, 135), light=L, seed=8, rim=0.8)
    # наследник в венце следует за телом
    C.layer(3)
    figure(C, 250, 900, 470, f=1, mode='ink', stride=0.35, lean=8, head_tilt=25, crown=True, cloak=0.35, garment='robe', beard=True, hair='long',
           arm_f=(30, 60), arm_b=(20, 60), light=L, seed=9, rim=1.0)
    grass(C, 0, 1600, 885, 40, 40, seed=6, w=3)
    block_frame(C)
    C.wash([ell(260, 470, 420, 200)], 'orpiment', 0.32)
    C.wash([rect(0, 0, 1600, 560)], 'folium', 0.12)
    return C
