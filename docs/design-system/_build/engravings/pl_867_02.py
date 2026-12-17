"""PL-867-02. Стена щитов: фирд Уэссекса против данов (тип Эшдауна, 871).
Даны держат гребень; на склоне — одинокий низкий терновник (Ассер, гл. 39)."""
import math
from engrave import Plate, smooth, ell, rect, ribbon, clamp, lerp
from motifs import sky, cloud, birds, ground, grass, shieldwall, thorn_tree, figure

def plate():
    P = Plate(1600, 900, title='Стена щитов: фирд Уэссекса против данов',
              desc='Гравюра: даны стоят стеной щитов на гребне холма, на склоне — одинокий терновник; снизу наступает стена круглых щитов Уэссекса с копьями.')
    def storm(x, y):
        return 0.12 * clamp(1 - abs(x - 1350) / 500) - 0.5 * clamp(1 - math.hypot(x - 930, (y - 330) * 1.8) / 520)
    sky(P, 470, top=0.72, bottom=0.2, extra=storm, ang=-6)
    cloud(P, 1300, 80, 820, 190, seed=21, tone=0.42, lumps=10)
    cloud(P, 300, 70, 700, 160, seed=22, tone=0.34, lumps=9)
    cloud(P, 760, 250, 420, 70, seed=23, tone=0.04)
    birds(P, [(1180, 190), (1225, 168), (1268, 204), (1130, 214), (1310, 160)], 17)
    # дальние холмы
    ground(P, smooth([(-10, 372), (240, 352), (480, 368), (700, 356), (900, 372)], False, 6), 470, tone=0.22, depth=0.6, outline=0.6, layers=2)
    # гребень с данами
    ridge = smooth([(-10, 470), (300, 520), (640, 548), (800, 500), (1000, 440), (1250, 405), (1610, 392)], False, 6)
    ground(P, ridge + [(1610, 700), (-10, 700)], 700, tone=lambda x, y: 0.22 + 0.25 * clamp((y - 420) / 260), depth=0.25, relief=0.2,
           hatch=('follow', smooth([(-10, 520), (640, 600), (1000, 470), (1610, 420)], False, 6), None), layers=2)
    shieldwall(P, 1050, 1640, 432, 140, f=-1, depth=0.35, seed=7, rows=2, helm_ratio=0.5, spear_ang=58, tones=(0.25, 0.45, 0.6), y1=410, H1=125, depth1=0.45)
    # знамя данов — простое полотнище на древке, без изображений
    P.stroke([(1330, 370), (1322, 205)], 1.2, depth=0.3)
    P.shape(smooth([(1323, 208), (1262, 214), (1220, 232), (1258, 242), (1320, 256)], True, 5), tone=0.55, hatch=('angle', 15, 0), relief=0.35, depth=0.3)
    # терновник на фоне просвета
    thorn_tree(P, 960, 520, 250, seed=4, depth=0.1, lean=1)
    # ближний склон
    near = smooth([(-10, 610), (300, 618), (700, 650), (1000, 690), (1300, 700), (1610, 690)], False, 6)
    ground(P, near + [(1610, 900), (-10, 900)], 900, tone=lambda x, y: 0.2 + 0.25 * clamp(1 - x / 1000) + 0.12 * clamp((y - 700) / 200), relief=0.15, rough=(0.04, 30),
           hatch=('follow', smooth([(-10, 640), (700, 690), (1610, 730)], False, 6), None), layers=3)
    # стена щитов Уэссекса — по диагонали в глубину
    shieldwall(P, -60, 640, 700, 400, f=1, depth=0.0, seed=3, rows=2, helm_ratio=0.25, spear_ang=60, tones=(0.1, 0.3, 0.5),
               wash='vermilion', y1=575, H1=230, depth1=0.2)
    # вожак выходит вперёд (Альфред у Эшдауна «как вепрь»)
    figure(P, 760, 720, 360, f=1, helm='cone', shield='front', spear=72, arm_f=(85, 100), seed=11, tone=0.32, mail=True, stride=1.0,
           shield_tone=0.1, sword=True, cloak_wash='folium')
    grass(P, 600, 1600, 760, 36, 40, seed=9, w=0.75)
    grass(P, 0, 1600, 860, 40, 46, seed=10, w=0.8)
    P.wash([(0, 0), (1600, 0), (1600, 470), (0, 470)], 'woad', 0.14, 5, 0)
    P.wash(near + [(1610, 900), (-10, 900)], 'verdigris', 0.16, 6, 0)
    return P
