"""PL-867-02. Стена щитов: фирд Уэссекса против данов (тип Эшдауна, 871). Шапка окна битвы."""
import random
from woodcut import Cut, smooth, ell, rect, sstep, clamp, lerp
from woodcut_kit import sky, cloud, sun, raven, hill, figure, host, bare_tree, grass, ground_band, block_frame

def plate():
    C = Cut(1600, 900, 'Стена щитов',
            'Ксилография: две стены щитов сходятся на склоне; над ними копья, вороний стяг данов и одинокий терновник на гребне.', seed=21)
    LIGHT = (0.55, -0.8)   # закатное солнце справа
    sky(C, 0, 560, top=0.92, bot=0.04, sp=10,
        extra=lambda x, y: -0.75 * clamp(1 - ((x - 1120) ** 2 + ((y - 330) * 1.6) ** 2) ** 0.5 / 620))
    sun(C, 1120, 330, 62, rays=28, ray_len=4.2, wedge=0.42)
    cloud(C, 330, 150, 560, 110, seed=4, light=LIGHT, shade=0.9)
    cloud(C, 1400, 120, 420, 80, seed=7, light=LIGHT, shade=0.9)
    raven(C, 560, 250, 46, 1); raven(C, 640, 210, 30, -1); raven(C, 720, 270, 22, 1)
    # гребень с терновником
    C.layer(1)
    ridge = smooth([(-10, 520), (300, 470), (620, 452), (900, 470), (1250, 505), (1610, 520)], False, 8)
    hill(C, ridge, 720, base=0.18, dark=0.8, sp=8, light=LIGHT, outline=(2, 4))
    bare_tree(C, 760, 462, 170, seed=5, w=14, spread=38)
    # дальние ряды — силуэты на гребне
    host(C, 120, 560, 520, 15, 70, seed=2, lean=18)
    host(C, 1000, 1500, 545, 15, 70, seed=3, lean=-18, banner=1380)
    # стены щитов: второй ряд — силуэты, первый — фигуры
    C.layer(2)
    gnd = smooth([(-10, 690), (400, 680), (800, 700), (1200, 684), (1610, 694)], False, 6)
    hill(C, gnd, 900, base=0.4, dark=0.95, sp=11, light=LIGHT, outline=None)
    host(C, 40, 600, 700, 12, 150, seed=5, lean=40, shields=True)
    host(C, 1000, 1580, 700, 12, 150, seed=6, lean=-40, shields=True, banner=1300)
    r = random.Random(4)
    for i in range(5):
        x = 330 + i * 78 + r.uniform(-6, 6)
        figure(C, x, 745 + r.uniform(-4, 6), 290, f=1, mode='ink', stride=0.6, lean=12, helm=('cone', None, 'cap')[i % 3],
               hair='short', spear=62 + r.uniform(-5, 5), spear_len=1.6, shield='side', shield_r=0.25, arm_f=(60, 12), light=LIGHT, seed=i, rim=0)
    for i in range(5):
        x = 1240 - i * 78 + r.uniform(-6, 6)
        figure(C, x, 745 + r.uniform(-4, 6), 290, f=-1, mode='ink', stride=0.6, lean=12, helm='cone' if i % 2 else 'cap', hair='long',
               spear=64 + r.uniform(-5, 5), spear_len=1.6, shield='side', shield_r=0.25, arm_f=(60, 12), light=LIGHT, seed=10 + i, rim=0.8)
    # передний план: тэн с мечом
    C.layer(3)
    grass(C, 0, 1600, 885, 50, 46, seed=3, w=3.2)
    figure(C, 300, 905, 540, f=1, mode='ink', stride=0.9, lean=12, cloak=0.4, helm='cone', beard=True, sword='raised', arm_f=(160, -35),
           arm_b=(35, 45), shield='front', shield_hand='b', shield_style='quarter', shield_r=0.2, light=LIGHT, seed=33, rim=1.0)
    block_frame(C)
    C.wash([rect(0, 0, 1600, 560)], 'minium', 0.22)
    C.wash([ell(1120, 330, 360, 200)], 'orpiment', 0.35)
    return C
