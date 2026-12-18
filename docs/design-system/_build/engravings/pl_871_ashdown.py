"""Эшдаун, 871: король Этельред слушает мессу в шатре и не выйдет, пока
священник не кончит службу; в проёме шатра на гребне у одинокого терновника
уже сошлись стены щитов (Ассер, «Жизнь Альфреда», гл. 37–39 [ИСТ-A])."""
import math, random
from woodcut import Cut, smooth, ell, rect, sstep, clamp, lerp, ribbon
from woodcut_kit import (sky, cloud, hill, bare_tree, host, figure, flames, glory, raven, block_frame, grass)

def candle(C, x, y, h):
    C.line([(x - 14, y), (x + 14, y)], 6, 6)
    C.line([(x, y), (x, y - h * 0.55)], 9, 6)
    C.line([(x - 10, y - h * 0.55), (x + 10, y - h * 0.55)], 6, 6)
    C.paper([rect(x - 6, y - h, 12, h * 0.45)])
    C.contour(rect(x - 6, y - h, 12, h * 0.45), 1.5, 3)
    fl = smooth([(x - 7, y - h - 2), (x - 5, y - h - 18), (x, y - h - 40), (x + 5, y - h - 18), (x + 7, y - h - 2)], True, 4)
    C.paper([fl])
    C.contour(fl, 1.5, 2.5)
    C.ink([ell(x, y - h - 10, 2.5, 7)])

def plate():
    C = Cut(1600, 900, 'Эшдаун, 871: король на мессе',
            'Ксилография: в тёмном шатре король Этельред на коленях перед походным алтарём, священник поднимает чашу; вестник у входа зовёт в бой; в проёме на гребне у терновника сошлись стены щитов.', seed=871)
    OPEN = [(930, 900), (1010, 520), (1090, 150), (1180, 150), (1330, 520), (1440, 900)]
    # ── вид в проёме: светлый день, гребень, терновник, битва
    C.clip_begin([OPEN])
    sky(C, 0, 520, top=0.55, bot=0.05, sp=10, x0=880, x1=1500)
    cloud(C, 1240, 250, 260, 70, seed=2, light=(-0.5, -0.8), shade=0.6, lumps=5)
    raven(C, 1080, 300, 30, 1); raven(C, 1130, 270, 20, -1)
    hill(C, smooth([(880, 560), (1040, 520), (1200, 505), (1360, 520), (1500, 545)], False, 6), 700, base=0.15, dark=0.6, sp=7, outline=(1.5, 3))
    bare_tree(C, 1205, 512, 150, seed=9, w=12, spread=40)
    host(C, 960, 1180, 565, 9, 62, seed=3, lean=35)
    host(C, 1225, 1460, 570, 9, 62, seed=4, lean=-35, banner=1390)
    hill(C, smooth([(880, 640), (1100, 610), (1300, 625), (1500, 600)], False, 6), 900, base=0.25, dark=0.75, sp=8, outline=(1.5, 3))
    grass(C, 900, 1480, 700, 20, 40, seed=5, w=3)
    C.clip_end()
    # ── шатёр: чёрная ткань, белые швы, свет свечей
    C.layer(1)
    CAND = [(175, 480), (485, 480)]
    def light_at(x, y):
        v = 0
        for cx, cy in CAND:
            v += clamp(1 - math.hypot(x - cx, (y - cy) * 1.1) / 520) ** 1.6
        return clamp(v)
    left = [(0, 0), (1090, 0), (1090, 150), (1010, 520), (930, 900), (0, 900)]
    right = [(1180, 0), (1600, 0), (1600, 900), (1440, 900), (1330, 520), (1180, 150)]
    C.ink([left, right, [(1085, -5), (1185, -5), (1185, 155), (1085, 155)]])
    C.screen([left], lambda x, y: 0.12 + 0.75 * light_at(x, y), ('ang', 90), 11, col='p', wob=0.8)
    C.screen([right], lambda x, y: 0.1 + 0.25 * sstep(1600, 1300, x), ('ang', 90), 11, col='p', wob=0.8)
    # подвязанные полы входа
    for flap, ang in (([(1090, 150), (1010, 520), (930, 900), (870, 900), (950, 560), (1000, 330), (1060, 160)], 75),
                      ([(1180, 150), (1330, 520), (1440, 900), (1520, 900), (1400, 560), (1260, 300), (1200, 160)], 105)):
        C.contour(flap, 2.5, 5)
        C.paper([flap])
        C.screen([flap], lambda x, y: 0.45 + 0.4 * sstep(150, 900, y), ('ang', ang), 8)
    C.line([(960, 560), (1010, 545), (1035, 575)], 7, 5)
    C.line([(1400, 565), (1355, 548), (1330, 578)], 7, 5)
    # конёк и шест
    C.line([(1135, 0), (1135, 150)], 16, 16)
    # пол: камыш
    C.paper([[(0, 760), (930, 760), (930, 900), (0, 900)]])
    C.screen([[(0, 760), (930, 760), (930, 900), (0, 900)]], lambda x, y: 0.35 + 0.5 * sstep(760, 900, y) + 0.3 * (1 - light_at(x, y)), ('ang', 4), 9)
    # ── алтарь с покровом, крест, свечи
    C.layer(2)
    glory(C, 330, 250, 30, 300, n=34, a0=180, a1=360, w=0.4)
    alt = [(150, 770), (150, 600), (510, 600), (510, 770)]
    C.contour(alt, 3, 6, (-0.3, -0.9))
    C.paper([alt])
    
    cloth = [(140, 600), (520, 600), (520, 670), (470, 700), (420, 672), (330, 710), (240, 672), (190, 700), (140, 670)]
    # ── священник за алтарём поднимает чашу
    figure(C, 330, 780, 520, f=1, mode='paper', garment='robe', stride=0.0, arm_f=(168, -10), arm_b=(150, 10), hair='tonsure', beard=False,
           held='chalice', light=(-0.5, -0.8), seed=3, tone=0.25, sp=7)
    C.contour(alt, 3, 6, (-0.3, -0.9))
    C.paper([alt])
    C.screen([alt], lambda x, y: 0.25 + 0.6 * sstep(600, 770, y), ('ang', 90), 9)
    C.contour(cloth, 2, 4); C.paper([cloth])
    C.screen([cloth], lambda x, y: 0.5 * sstep(660, 710, y), ('ang', 0), 6)
    for i in range(5):
        C.line([(150 + i * 74 + 8, 612), (150 + i * 74 + 66, 612)], 3, 3)
    C.ink([rect(322, 622, 16, 46), rect(308, 636, 44, 14)])
    for x in (175, 485):
        candle(C, x, 600, 120)
    # ── король на коленях
    C.layer(3)
    figure(C, 640, 885, 430, f=-1, mode='paper', kneel=True, crown=True, cloak=0.25, beard=True, hair='long', arm_f=(70, 60), arm_b=(60, 70),
           light=(-0.8, -0.6), seed=5, tone=0.3, sp=8)
    # вестник в проёме — силуэт против света, зовёт рукой
    figure(C, 1010, 900, 470, f=-1, mode='ink', stride=0.7, lean=-6, helm='cone', beard=True, arm_f=(95, 15), arm_b=(-20, 30), shield='back',
           spear=None, light=(0.4, -0.9), seed=8, rim=0.6, sword='hip')
    block_frame(C)
    C.wash([OPEN], 'orpiment', 0.18)
    C.wash([ell(330, 450, 260, 230)], 'gold', 0.3)
    C.wash([[(140, 600), (520, 600), (520, 700), (140, 700)]], 'vermilion', 0.25)
    return C
