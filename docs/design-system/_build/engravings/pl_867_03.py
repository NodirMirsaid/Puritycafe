"""PL-867-03. Бург: вал и частокол — системная Весть «Осада / пролом в стене».
Земляной вал со рвом, частокол, деревянная надвратная башня; в проломе бьются защитники."""
import random, math
from woodcut import Cut, smooth, ell, rect, sstep, clamp, lerp
from woodcut_kit import (sky, storm, smoke, flames, blaze, palisade, hill, figure, host, raven, block_frame, glory, grass, stones)

def plate():
    C = Cut(1600, 900, 'Пролом в частоколе',
            'Ксилография: в сумерках горит надвратная башня бурга; в проломе частокола на земляном валу защитники с копьями встречают данов, которые лезут из рва, подняв щиты; к частоколу приставлена лестница.', seed=876)
    L = (0.1, -1.0)      # свет пожара из-за пролома
    FIRE = (760, 420)
    sky(C, 0, 600, top=1.0, bot=0.6, sp=10, extra=lambda x, y: -0.85 * clamp(1 - math.hypot(x - FIRE[0], (y - FIRE[1]) * 1.3) / 560) ** 1.1)
    raven(C, 330, 140, 40, 1); raven(C, 420, 110, 26, -1)
    smoke(C, 820, 330, 330, w=70, wind=0.6, seed=5)
    # пожар внутри бурга — виден сквозь пролом
    C.layer(1)
    inner = [(600, 525), (600, 330), (920, 330), (920, 525)]
    # зарево: светлое у земли, гуще кверху — защитники читаются чёрными силуэтами
    C.paper([inner])
    C.screen([inner], lambda x, y: 0.03 + 0.55 * sstep(430, 290, y) + 0.3 * sstep(90, 160, abs(x - 760)), ('ang', 90), 9)
    # горящие кровли по краям пролома
    flames(C, 655, 528, 90, 150, seed=2, n=3)
    flames(C, 885, 528, 90, 170, seed=3, n=3)
    # надвратная башня справа — тёмная, горит верх
    tower = [(1250, 520), (1250, 250), (1430, 250), (1430, 520)]
    C.contour(tower, 2.5, 5, L); C.paper([tower])
    C.screen([tower], lambda x, y: 0.55 + 0.4 * sstep(1250, 1430, x), ('ang', 90), 9)
    for k in range(5):
        C.line([(1250, 280 + k * 48), (1430, 282 + k * 48)], 5, 5)
    C.ink([[(1240, 250), (1340, 190), (1440, 250)]])
    flames(C, 1345, 215, 150, 110, seed=7, n=5)
    palisade(C, -10, 1250, 520, 200, light=(-0.6, -0.8), seed=3, stake=26, gap=(640, 880))
    palisade(C, 1430, 1620, 520, 200, light=(-0.6, -0.8), seed=4, stake=26)
    # обломки кольев
    for x, a in ((650, -28), (700, 14), (860, 32)):
        C.line([(x, 525), (x + math.sin(math.radians(a)) * 130, 525 - math.cos(math.radians(a)) * 130)], 22, 15)
    # лестница справа
    for dx in (0, 66):
        C.line([(1040 + dx, 780), (1150 + dx, 330)], 12, 10)
    for k in range(9):
        t = (k + 0.5) / 9
        C.line([(1040 + 110 * t, 780 - 450 * t), (1106 + 110 * t, 780 - 450 * t)], 8, 8)
    # защитники в проломе — силуэты против огня
    C.layer(2)
    for i, (x, H) in enumerate([(700, 310), (800, 330)]):
        figure(C, x, 575, H, f=-1, mode='ink', stride=0.6, lean=12, helm=('cap', 'cone')[i], beard=True, spear=95 + i * 8, spear_len=1.6,
               arm_f=(70, 25), shield='side', light=(0.2, -1.0), seed=60 + i, rim=1.0)
    # вал и ров: передний склон
    bank = smooth([(-10, 560), (400, 548), (800, 540), (1200, 548), (1610, 556)], False, 6)
    hill(C, bank, 905, base=0.45, dark=1.0, sp=10, light=(-0.6, -0.8), outline=(2, 5))
    # атакующие лезут вверх, щиты над головой
    r = random.Random(9)
    for i, (x, y, H) in enumerate([(560, 700, 300), (960, 690, 300), (1270, 790, 330)]):
        figure(C, x, y, H, f=1 if x < 760 else -1, mode='ink', stride=0.9, lean=22, helm=('cone', 'cap')[i % 2], hair='long', spear=55 + r.uniform(-6, 6),
               spear_len=1.5, arm_f=(70, 20), shield='front', shield_hand='b', shield_r=0.2, shield_style=('plain', 'half', 'dark')[i % 3], light=L, seed=70 + i, rim=0.8)
    C.layer(3)
    stones(C, 0, 1600, 890, 14, 26, seed=3, light=L)
    figure(C, 280, 905, 500, f=1, mode='ink', stride=0.95, lean=24, cloak=0.45, helm='cone', hair='long', beard=True, sword='raised', arm_f=(150, -10),
           arm_b=(70, 30), shield='front', shield_hand='b', shield_style='half', shield_r=0.2, light=L, seed=80, rim=1.0)
    block_frame(C)
    C.wash([ell(760, 420, 460, 280)], 'minium', 0.38)
    C.wash([ell(760, 440, 200, 150)], 'orpiment', 0.4)
    return C
