"""PL-867-01. Паруса у берега: ладьи данов вытащены на берег, воины бегут к
горящей усадьбе и церкви на холме. Шапка системной Вести «Набег»."""
import random, math
from woodcut import Cut, smooth, ell, rect, sstep, clamp, lerp
from woodcut_kit import (sky, storm, cloud, water, waves, longship, hill, figure, smoke, flames, church, gable_hall, stones, grass, raven,
                         block_frame, palisade)

def plate():
    C = Cut(1600, 900, 'Паруса у берега: набег',
            'Ксилография: на рассвете клинкерные ладьи данов вытащены носами на галечный берег, ещё одна идёт под парусом; воины с копьями и щитами бегут вверх к усадьбе и церкви, над которыми встают чёрные дымы.', seed=865)
    L = (-0.75, -0.6)
    sky(C, 0, 450, top=0.9, bot=0.05, sp=10, extra=lambda x, y: -0.6 * clamp(1 - math.hypot(x - 200, (y - 430) * 1.6) / 600))
    cloud(C, 420, 170, 520, 90, seed=6, light=L, shade=0.85, lumps=6)
    raven(C, 760, 120, 40, 1); raven(C, 830, 90, 26, 1)
    C.layer(1)
    water(C, 430, 900, t0=0.12, t1=0.6, sp=9, seed=2, glint=lambda x, y: 0.5 * clamp(1 - abs(x - 200 - (y - 430) * 0.3) / (60 + (y - 430) * 0.6)))
    longship(C, 260, 520, 360, f=1, sail='full', shields=False, crew=4, light=L, seed=3, sail_shade=0.55)
    # берег и холм с усадьбой
    land = smooth([(720, 905), (760, 700), (860, 560), (1000, 430), (1180, 360), (1400, 345), (1610, 350)], False, 6)
    smoke(C, 1180, 330, 330, w=55, wind=-0.35, seed=2)
    smoke(C, 1440, 320, 300, w=50, wind=-0.3, seed=9)
    hill(C, land, 905, base=0.15, dark=0.85, sp=9, light=L, outline=(2, 5))
    church(C, 1250, 360, 200, 70, light=L, sp=6, tower=False, seed=1)
    gable_hall(C, 1040, 380, 170, 45, roof=1.2, light=L, sp=6, door=True, depth=0.3, seed=2)
    gable_hall(C, 1460, 366, 140, 40, roof=1.2, light=L, sp=6, door=False, depth=0.3, seed=3)
    flames(C, 1120, 340, 110, 80, seed=3)
    flames(C, 1440, 330, 90, 70, seed=6)
    palisade(C, 980, 1600, 395, 40, light=L, seed=2, stake=14)
    # ладья на берегу, нос на гальке
    C.layer(2)
    longship(C, 470, 690, 800, f=1, sail='furled', shields=True, crew=6, light=L, seed=11, tilt=-6)
    stones(C, 760, 1000, 780, 9, 22, seed=4, light=L)
    r = random.Random(7)
    for i, (x, y, H) in enumerate([(930, 600, 190), (1010, 560, 175), (860, 660, 210), (1080, 530, 160)]):
        figure(C, x, y, H, f=1, mode='ink', stride=0.95, lean=18, helm=('cone', 'cap')[i % 2], hair='long', spear=50 + r.uniform(-8, 8), spear_len=1.6,
               shield='side', arm_f=(55, 15), light=L, seed=40 + i, rim=0.5)
    # передний план: вожак прыгает на берег
    C.layer(3)
    figure(C, 1180, 905, 470, f=1, mode='ink', stride=1.0, lean=20, cloak=0.5, helm='cone', hair='long', beard=True, spear=42, spear_len=1.7,
           arm_f=(95, 10), arm_b=(30, 40), shield='front', shield_hand='b', shield_style='half', shield_r=0.19, light=L, seed=50, rim=1.0)
    block_frame(C)
    C.wash([ell(200, 430, 520, 220)], 'orpiment', 0.3)
    C.wash([ell(1300, 330, 260, 120)], 'minium', 0.35)
    C.wash([rect(0, 430, 760, 470)], 'woad', 0.15)
    return C
