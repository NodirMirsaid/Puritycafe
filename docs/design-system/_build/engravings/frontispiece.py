"""Фронтиспис стартового экрана «Уэссекс, 867»: король на мысу против флота Великого войска."""
import random, math
from woodcut import Cut, smooth, ell, rect, sstep, clamp, lerp
from woodcut_kit import (sky, sun, glory, cloud, raven, figure, host, longship, waves, crag, hill, banner_ribbon,
                         water, block_frame, grass)

W, H = 900, 1950

def plate():
    C = Cut(W, H, 'Уэссекс, 867',
            'Ксилография-фронтиспис: король Уэссекса с дружиной стоит на мысу под закатным солнцем; к берегу идут паруса Великого войска, на переднем плане — ладья с завитым штевнем.', seed=867)
    L = (0.45, -0.85)                     # солнце за королём — контровый свет
    SUN = (610, 760)
    # небо: тёмный верх, сияние у солнца
    sky(C, 0, 1110, top=0.96, bot=0.1, sp=10,
        extra=lambda x, y: -0.9 * clamp(1 - math.hypot(x - SUN[0], (y - SUN[1]) * 1.1) / 380) ** 1.2)
    glory(C, SUN[0], SUN[1], 80, 1150, n=52, w=0.34)
    sun(C, SUN[0], SUN[1], 96, rays=30, ray_len=1.45, wedge=0.3)
    cloud(C, 200, 560, 330, 110, seed=3, light=L, shade=0.9, lumps=5)
    raven(C, 180, 700, 60, 1); raven(C, 300, 640, 38, 1); raven(C, 120, 610, 26, -1)
    # лента-заглавие (текст — HTML поверх)
    banner_ribbon(C, 175, 725, 258, 100, light=(-0.4, -0.9), sag=0.12)
    # горизонт и дальнее море
    C.layer(1)
    water(C, 1100, 1560, t0=0.15, t1=0.55, sp=9, seed=2,
          glint=lambda x, y: 0.6 * clamp(1 - abs(x - SUN[0] + (y - 1100) * 0.15) / (90 + (y - 1100) * 0.5)))
    hill(C, smooth([(-10, 1090), (80, 1070), (200, 1078), (300, 1096), (360, 1104)], False, 5), 1104, base=0.5, dark=0.8, sp=5, light=L, outline=(1, 2))
    r = random.Random(5)
    for i, (x, y, Ls) in enumerate([(90, 1150, 90), (250, 1140, 70), (380, 1170, 110), (150, 1235, 150), (420, 1262, 130), (300, 1340, 210)]):
        longship(C, x, y, Ls, f=1, sail='full', shields=False, crew=0, light=L, seed=i, sail_shade=0.7)
    # мыс справа
    C.layer(2)
    cliff = smooth([(450, 1700), (470, 1420), (520, 1260), (600, 1160), (700, 1110), (820, 1095), (910, 1100), (910, 1700)], False, 6)
    crag(C, cliff + [(910, 1700)], light=L, sp=8, base=0.25, dark=1.0, seed=4)
    grass(C, 610, 900, 1108, 16, 30, seed=2, w=3, yf=lambda x: 1100 + max(0, (720 - x)) * 0.5)
    # дружина и король — силуэты против солнца
    host(C, 760, 890, 1106, 5, 120, seed=7, lean=-8)
    figure(C, 850, 1108, 250, f=-1, mode='ink', stride=0.3, helm='cone', spear=-8, shield='side', light=L, seed=4, rim=0.9, held=None)
    figure(C, 790, 1104, 300, f=-1, mode='ink', stride=0.2, helm='cap', held='banner', arm_f=(30, 40), light=L, seed=5, rim=0.9)
    figure(C, 680, 1112, 420, f=-1, mode='ink', stride=0.55, lean=-4, crown=True, cloak=0.5, beard='long', hair='long',
           sword='raised', arm_f=(150, -20), arm_b=(20, 25), light=L, seed=6, rim=1.0)
    # большая ладья на переднем плане
    C.layer(3)
    waves(C, 1540, 1950, rows=6, seed=3, dark=0.95)
    longship(C, 330, 1665, 640, f=1, sail='full', shields=True, crew=7, light=L, seed=11, sail_shade=0.55, tilt=-4)
    waves(C, 1700, 1950, rows=3, seed=8, dark=1.0, sp=11)
    block_frame(C, outer=14)
    C.wash([rect(0, 0, W, 1100)], 'minium', 0.2)
    C.wash([ell(SUN[0], SUN[1], 380, 300)], 'orpiment', 0.38)
    C.wash([rect(0, 1100, W, 850)], 'woad', 0.16)
    return C
