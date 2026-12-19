"""Ополчение просится домой: срок службы фирда вышел, жатва ждёт — люди
уходят по дороге к закату, на поле стоят снопы. Шапка системной Вести."""
import math, random
from woodcut import Cut, smooth, ell, rect, sstep, clamp, lerp, ribbon
from woodcut_kit import sky, sun, cloud, hill, figure, raven, grass, block_frame, oak, gable_hall, birds

def stook(C, x, y, s, light):
    ring = [(x - s * 0.5, y), (x - s * 0.3, y - s * 0.8), (x, y - s * 1.05), (x + s * 0.3, y - s * 0.8), (x + s * 0.5, y)]
    C.ink([ring])
    for k in range(-2, 3):
        C.line([(x + k * s * 0.08, y - s * 0.95), (x + k * s * 0.2, y - s * 0.05)], s * 0.035, s * 0.06, 'p')
    C.line([(x - s * 0.32, y - s * 0.55), (x + s * 0.32, y - s * 0.55)], s * 0.05, s * 0.05, 'p')

def plate():
    C = Cut(1600, 900, 'Ополчение уходит домой',
            'Ксилография: на закате вереница ополченцев с копьями на плечах уходит по дороге между сжатыми полями со снопами к дальней деревне; на переднем плане тэн с поднятой рукой зовёт их вернуться.', seed=869)
    SUN = (1180, 470)
    L = (0.7, -0.5)
    sky(C, 0, 500, top=0.92, bot=0.05, sp=10, extra=lambda x, y: -0.85 * clamp(1 - math.hypot(x - SUN[0], (y - SUN[1]) * 1.5) / 640) ** 1.2)
    sun(C, SUN[0], SUN[1], 66, rays=28, ray_len=2.4, wedge=0.3)
    cloud(C, 380, 180, 460, 80, seed=5, light=L, shade=0.9, lumps=6)
    birds(C, [(900, 220), (940, 200), (975, 230), (860, 250)], 14, 3)
    C.layer(1)
    hill(C, smooth([(-10, 500), (400, 470), (800, 490), (1200, 480), (1610, 490)], False, 6), 600, base=0.35, dark=0.7, sp=6, light=L, outline=(1.5, 3))
    for i, x in enumerate((1330, 1400, 1480)):
        gable_hall(C, x, 498, 60, 18, roof=1.2, light=L, sp=4, door=False, depth=0.35, seed=i, finials=False)
    oak(C, 620, 500, 130, seed=3, light=L, mode="ink", sp=6)
    oak(C, 1560, 500, 120, seed=5, light=L, mode='ink', sp=6)
    # поля и дорога
    field = smooth([(-10, 520), (500, 505), (1000, 505), (1610, 512)], False, 6)
    C.paper([field + [(1610, 905), (-10, 905)]])
    C.screen([field + [(1610, 905), (-10, 905)]], lambda x, y: 0.2 + 0.7 * sstep(505, 900, y) * (0.6 + 0.4 * math.sin(x * 0.004 + y * 0.002)),
             ('guide', [(-10, 505), (1610, 505)], (0.6, 1), 0, 90), 10, wob=0.6)
    road = [(1150, 506), (1185, 506), (1100, 600), (900, 720), (800, 905), (420, 905), (650, 720), (980, 590)]
    road = smooth(road, True, 4)
    C.contour(road, 2, 4, L); C.paper([road])
    C.screen([road], lambda x, y: 0.12 * sstep(600, 900, y), ('ang', 0), 9)
    r = random.Random(4)
    for i in range(16):
        x = r.uniform(0, 1600); y = r.uniform(540, 760)
        if 420 < x < 1150 and y > 540:
            continue
        stook(C, x, y, 30 + (y - 520) * 0.22, L)
    # вереница уходящих: копья на плечах
    C.layer(2)
    walkers = [(1120, 540, 90), (1080, 570, 120), (1020, 610, 155), (950, 660, 200), (870, 720, 250), (760, 790, 320)]
    for i, (x, y, H) in enumerate(walkers):
        figure(C, x, y, H, f=1, mode='ink', stride=0.6, lean=6, helm=None, hair=('short', 'long', 'hood')[i % 3], beard=True,
               spear=-40, spear_len=1.4, arm_f=(30, 120), arm_b=(-15, 25), light=L, seed=90 + i, rim=0.8, shield='back' if i % 2 else None)
    # тэн на переднем плане
    C.layer(3)
    grass(C, 0, 400, 890, 20, 50, seed=2, w=3.5)
    figure(C, 260, 905, 500, f=1, mode='ink', stride=0.3, cloak=0.4, beard=True, hair='long', sword='hip', arm_f=(120, 30), arm_b=(5, 25),
           light=L, seed=99, rim=1.0)
    block_frame(C)
    C.wash([ell(SUN[0], SUN[1], 520, 260)], 'orpiment', 0.35)
    C.wash([rect(0, 500, 1600, 400)], 'gold', 0.18)
    return C
