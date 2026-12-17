"""PL-867-09. Собрание ирландских королей при Аэде Финдлиахе у кургана места
возведения на царство; короли в плащах с крупными кольцевыми фибулами, длинные
волосы и усы; законник-брегон и старший поэт-олламх; заложники как залог
подчинения; кони. Без килтов, тартана, волынок, поздних арф, трилистника и круглых башен."""
import math
from engrave import Plate, smooth, ell, rect, ribbon, clamp, lerp
from motifs import sky, cloud, birds, ground, grass, figure, horse, leafy_tree

def plate():
    P = Plate(1600, 900, title='Собрание ирландских королей',
              desc='Гравюра: на склоне кургана у стоячего камня собрались короли в плащах с кольцевыми фибулами; верховный король стоит у камня, рядом законник и поэт, заложники под стражей; справа конюх держит коней.')
    sky(P, 380, top=0.46, bottom=0.08, extra=lambda x, y: -0.25 * clamp(1 - math.hypot(x - 640, (y - 230) * 1.4) / 560))
    cloud(P, 1250, 110, 760, 210, seed=61, tone=0.22, lumps=9)
    cloud(P, 300, 80, 620, 150, seed=62, tone=0.15)
    cloud(P, 760, 250, 360, 60, seed=63, tone=0.04)
    birds(P, [(980, 120), (1020, 102), (1056, 130)], 15)
    # равнина Мида
    ground(P, smooth([(-10, 356), (260, 344), (560, 352), (900, 340), (1250, 350), (1610, 342)], False, 6), 420, tone=0.22, depth=0.6, outline=0.6, layers=2)
    for tx in (1100, 1150, 1380):
        leafy_tree(P, tx, 360, 60, seed=tx, depth=0.6, tone=0.35)
    ground(P, smooth([(-10, 400), (400, 392), (900, 410), (1610, 400)], False, 6), 520, tone=0.3, depth=0.45, outline=0.6, layers=2,
           hatch=('angle', 0, 0))
    # курган
    mound = smooth([(-10, 680), (80, 640), (250, 520), (420, 470), (620, 462), (820, 480), (1000, 560), (1150, 650), (1220, 700)], False, 6)
    ground(P, mound + [(1220, 720), (-10, 720)], 720, tone=0.2, relief=0.4, hatch=('angle', -6, -60), lit=(400, 460))
    # стоячий камень
    stone = smooth([(586, 470), (582, 380), (594, 330), (612, 322), (626, 338), (632, 400), (630, 472)], True, 4)
    P.shape(stone, tone=0.35, hatch=('follow', [(600, 330), (604, 470)], None), relief=0.55, outline=1.4, rough=(0.1, 6), lit=(590, 340))
    # верховный король у камня, законник и поэт
    figure(P, 690, 478, 300, f=-1, cloak=True, beard=False, moustache=True, brooch=True, arm_f=(60, 120), seed=101, tone=0.3, cloak_wash='vermilion', crown='band')
    figure(P, 520, 488, 260, f=1, robe=True, cloak=True, beard=True, staff='plain', arm_f=(30, 10), seed=102, tone=0.35)
    figure(P, 450, 505, 250, f=1, robe=True, cloak=True, beard=True, brooch=True, arm_f=(70, 140), seed=103, tone=0.4, cloak_wash='verdigris')
    # круг королей на склоне
    for i, (kx, ky, kh, kf) in enumerate([(820, 520, 270, -1), (930, 560, 290, -1), (330, 560, 280, 1), (220, 610, 300, 1)]):
        figure(P, kx, ky, kh, f=kf, cloak=True, beard=(i % 2 == 0), moustache=(i % 2 == 1), brooch=True, seed=110 + i, tone=0.3 + 0.05 * (i % 3),
               arm_f=(20, 40), cloak_wash=('folium' if i == 1 else None))
    # заложники и страж
    for i, hx in enumerate((1010, 1070)):
        figure(P, hx, 640, 230, f=-1, cloak=False, beard=False, seed=120 + i, tone=0.45, arm_f=(5, 10), arm_b=(5, 10))
    figure(P, 1130, 650, 270, f=-1, helm=None, shield='front', spear=10, seed=125, tone=0.35, moustache=True, beard=False)
    # кони с конюхом
    ground(P, smooth([(1100, 700), (1300, 686), (1610, 690)], False, 6) + [(1610, 760)], 760, tone=0.25, relief=0.1, hatch=('angle', 0, 0), layers=2)
    horse(P, 1440, 742, 0.78, f=-1, tone=0.55, seed=8, head_down=0.7)
    horse(P, 1360, 780, 0.85, f=-1, tone=0.3, seed=7, head_down=0.0)
    figure(P, 1210, 790, 280, f=1, cloak=False, beard=False, arm_f=(70, 90), seed=130, tone=0.4)
    # ближний план
    fg = smooth([(-10, 700), (400, 710), (800, 730), (1200, 770), (1610, 790)], False, 6)
    ground(P, fg + [(1610, 900), (-10, 900)], 900, tone=lambda x, y: 0.2 + 0.18 * clamp((y - 720) / 180), relief=0.1, hatch=('angle', 2, 0), layers=2)
    grass(P, 0, 1600, 760, 40, 36, seed=3, w=0.7)
    grass(P, 0, 1600, 860, 34, 44, seed=4, w=0.8)
    P.wash(mound + [(1220, 720), (-10, 720)], 'verdigris', 0.16, 5)
    return P
