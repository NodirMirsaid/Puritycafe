"""PL-867-07. Пир в чертоге; шапка «Свадьба в Мерсии» (868): Альфред берёт в жёны
Эалхсвит, дочь мерсийского элдормена (Ассер, гл. 29 [ИСТ-A]). Очаг посреди зала,
скоп с круглой лирой, питьевые рога."""
import math, random
from woodcut import Cut, smooth, ell, rect, sstep, clamp, lerp
from woodcut_kit import figure, flames, smoke, shield_disc, glory, block_frame, stones

def lyre(C, x, y, s):
    """Круглая лира (тип Саттон-Ху): закруглённая рама, шесть струн."""
    out = smooth([(x - s * 0.3, y), (x - s * 0.34, y - s * 0.7), (x - s * 0.2, y - s), (x + s * 0.2, y - s), (x + s * 0.34, y - s * 0.7), (x + s * 0.3, y)], True, 4)
    C.contour(out, 4, 6, (0.8, -0.5), 'p')
    C.paper([out])
    C.screen([out], lambda px, py: 0.5, ('ang', 60), 5)
    win = smooth([(x - s * 0.18, y - s * 0.3), (x - s * 0.22, y - s * 0.72), (x, y - s * 0.86), (x + s * 0.22, y - s * 0.72), (x + s * 0.18, y - s * 0.3)], True, 4)
    C.paper([win])
    for k in range(6):
        xx = x - s * 0.15 + s * 0.06 * k
        C.line([(xx, y - s * 0.05), (xx, y - s * 0.84)], 2.2, 2.2)

def plate():
    C = Cut(1600, 900, 'Пир в чертоге: свадьба в Мерсии',
            'Ксилография: длинный стол в деревянном зале при свете очага; в середине жених и невеста под покрывалом; гости поднимают питьевые рога, скоп играет на круглой лире; дым уходит в дымник.', seed=868)
    FIRE = (800, 830)
    def lit(x, y):
        return clamp(1 - math.hypot(x - FIRE[0], (y - FIRE[1]) * 0.8) / 900) ** 1.3
    C.ink([rect(-5, -5, 1610, 910)])
    C.screen([rect(0, 0, 1600, 900)], lambda x, y: 0.04 + 0.6 * lit(x, y), ('ang', 90), 13, col='p', wob=0.9)
    # стропила и дымник
    for x0, x1 in ((0, 760), (1600, 840)):
        C.line([(x0, 250), (x1 - (x1 - 800) * 0.2, 20)], 22, 18, 'p'); C.line([(x0, 250), (x1 - (x1 - 800) * 0.2, 20)], 12, 10, 'k')
    C.line([(0, 250), (1600, 250)], 20, 20, 'p'); C.line([(0, 250), (1600, 250)], 10, 10, 'k')
    C.paper([[(770, 8), (830, 8), (836, 40), (764, 40)]])
    for i, x in enumerate((140, 380, 1220, 1460)):
        shield_disc(C, (x, 175), 52, 52, style=('half', 'quarter', 'plain', 'half')[i], tone=0.2, light=(0.2, 0.9), sp=7)
    # ── гости за столом
    C.layer(1)
    guests = [(230, 390, dict(beard=True, arm_f=(150, -20), held='horn')), (370, 380, dict(beard='long', hair='long', arm_f=(60, 50))),
              (660, 400, dict(beard=True, hair='short', arm_f=(70, 50), cloak=0.15)),             # жених
              (820, 375, dict(beard=False, hair='hood', arm_f=(40, 60), garment='robe')),        # невеста
              (1000, 390, dict(beard='long', arm_f=(140, -10), held='horn')), (1150, 380, dict(beard=True, hair='long', arm_f=(70, 45))),
              (1300, 390, dict(beard=True, arm_f=(150, -25), held='horn'))]
    for i, (x, H, kw) in enumerate(guests):
        f = 1 if x < 720 else -1
        lv = (FIRE[0] - x, FIRE[1] - 500)
        d = math.hypot(*lv)
        figure(C, x, 820, H, f=f, mode='paper', stride=0.05, light=(lv[0] / d, lv[1] / d), seed=30 + i, tone=0.35, sp=6, **kw)
    # стол
    table = [(120, 620), (1480, 620), (1480, 650), (120, 650)]
    C.contour(table, 2, 4); C.paper([table])
    cloth = [(120, 648), (1480, 648), (1480, 830), (120, 830)]
    C.paper([cloth]); C.contour(cloth, 2, 4)
    C.screen([cloth], lambda x, y: 0.2 + 0.75 * sstep(650, 830, y) * (1 - lit(x, y) * 0.5), ('ang', 90), 9)
    C.line([(120, 690), (1480, 690)], 5, 5)
    for i in range(30):
        C.dots([(140 + i * 46, 672)], 4)
    for i in range(18):
        x = 170 + i * 75
        C.line([(x - 10 + (i % 3) * 6, 720), (x + (i % 3) * 6, 690)], 0, 0) if False else None
    # посуда: рога, чаши, хлебы
    r = random.Random(3)
    for i in range(14):
        x = 180 + i * 92 + r.uniform(-10, 10)
        k = i % 3
        if k == 0:
            C.ink([[(x - 14, 620), (x - 18, 590), (x + 18, 590), (x + 14, 620)]])
            C.line([(x - 12, 596), (x + 10, 596)], 2.5, 2.5, 'p')
        elif k == 1:
            C.contour(ell(x, 610, 28, 13, a0=180, a1=360), 2, 4); C.paper([ell(x, 610, 28, 13, a0=180, a1=360)])
            C.screen([ell(x, 610, 28, 13, a0=180, a1=360)], lambda px, py: 0.5, ('ang', 70), 5)
        else:
            C.line([(x - 18, 618), (x, 600), (x + 20, 584)], 6, 14)
    # ── скоп с лирой слева, на скамье
    C.layer(2)
    figure(C, 120, 880, 360, f=1, mode='ink', seated=True, beard='long', hair='long', cloak=0.2, arm_f=(40, 70), arm_b=(30, 80), light=(1, -0.3), seed=9, rim=1.0)
    lyre(C, 178, 790, 150)
    # ── очаг: каменное кольцо, огонь
    C.layer(3)
    stones(C, 640, 960, 880, 9, 34, seed=2, light=(0, -1))
    flames(C, FIRE[0], 875, 250, 170, seed=4, n=8)
    block_frame(C)
    C.wash([ell(FIRE[0], 760, 330, 220)], 'minium', 0.35)
    C.wash([ell(FIRE[0], 560, 700, 380)], 'orpiment', 0.18)
    C.wash([[(720, 480), (860, 480), (860, 620), (720, 620)]], 'lapis', 0.18)
    return C
