"""PL-867-11. Монастырь на острове (тип Ионы): малая церковь, ограда-валлум,
высокий крест с кольцом, кельи, кожаные лодки-курраги; монахи в куколях.
Тревожная сцена: на горизонте паруса (набеги 795–825 [ИСТ-A]).
Без круглых башен (с X в.), готического аббатства и каменных замков."""
import math
from engrave import Plate, smooth, ell, rect, ribbon, clamp, lerp
from motifs import sky, cloud, birds, water, ground, grass, ship, figure, high_cross, currach

def plate():
    P = Plate(1600, 900, title='Монастырь на острове',
              desc='Гравюра: малая каменная церковь и кельи внутри земляной ограды на острове, высокий крест с кольцом; монахи на берегу у кожаных лодок смотрят на паруса на горизонте.')
    def gloom(x, y):
        return 0.22 * clamp((x - 900) / 700) - 0.3 * clamp(1 - math.hypot(x - 420, (y - 250) * 1.6) / 500)
    sky(P, 360, top=0.62, bottom=0.15, extra=gloom, ang=-3)
    cloud(P, 1300, 90, 760, 170, seed=51, tone=0.45, lumps=9)
    cloud(P, 260, 70, 540, 120, seed=52, tone=0.2)
    cloud(P, 700, 210, 380, 60, seed=53, tone=0.05)
    birds(P, [(980, 170), (1018, 152), (1052, 182), (940, 196)], 14)
    # море и паруса на горизонте
    water(P, 330, 900, top=0.15, bot=0.38, refl=[(1180, 1540, 344, (0.3, 90))], amp=1.6, wl=120, seed=4)
    P.items[-1].tone = (lambda f: (lambda x, y: f(x, y) + 0.2 * clamp((x - 800) / 800) * clamp(1 - (y - 330) / 300)))(P.items[-1].tone)
    for i, (sx, ss) in enumerate([(1250, 110), (1370, 92), (1470, 80)]):
        ship(P, sx, 342 - i * 2, ss, d=-1, mast='sail', shields=False, depth=0.6, seed=60 + i, sail_tone=0.9)
    # дальний берег (Малл)
    ground(P, smooth([(-10, 336), (180, 300), (420, 318), (620, 306), (820, 334)], False, 6), 340, tone=0.3, depth=0.65, outline=0.6, layers=2)
    # остров
    isle = smooth([(-10, 470), (120, 420), (300, 396), (520, 402), (760, 430), (980, 470), (1120, 520), (1200, 560)], False, 6)
    ground(P, isle + [(1200, 640), (-10, 640)], 640, tone=0.24, relief=0.25, depth=0.15,
           hatch=('follow', smooth([(-10, 440), (500, 420), (1150, 540)], False, 6), None))
    # валлум — земляной вал дугой
    vall = smooth([(160, 470), (300, 440), (520, 444), (720, 470), (860, 510)], False, 6)
    P.stroke(vall, 1.3, depth=0.1)
    P.stroke([(x, y + 8) for x, y in vall], 0.6, depth=0.1)
    # церковь и кельи
    nave = [(420, 448), (420, 392), (560, 384), (560, 442)]
    P.shape([(410, 394), (490, 344), (570, 386)], tone=0.42, hatch=('angle', 75, 0), relief=0.35, depth=0.12, rough=(0.08, 5))
    P.shape(nave, tone=0.2, hatch=('angle', 0, 0), relief=0.35, depth=0.12, outline=1.2)
    P.shape([(560, 442), (560, 384), (600, 394), (600, 448)], tone=0.55, hatch=('angle', 90, 0), relief=0.2, depth=0.12, outline=1.1)
    P.shape([(470, 446), (470, 418)] + ell(480, 418, 10, 10, 0, 8, 180, 360) + [(490, 446)], tone=0.85, hatch=('angle', 90, 0), cross=0, depth=0.12, outline=1.0)
    for cx in (300, 350, 650, 700):
        P.shape(ell(cx, 452, 26, 30, 0, 24, 180, 360) + [(cx + 26, 452)], tone=0.4, hatch=('arcs', cx - 10, 420, 1.0), relief=0.4, depth=0.15, rough=(0.08, 5))
    # высокий крест — главный акцент
    ground(P, smooth([(-10, 640), (120, 600), (300, 590), (420, 610), (520, 650)], False, 6), 700, tone=0.38, relief=0.3)
    high_cross(P, 250, 618, 380, tone=0.28)
    # берег с куррахами и монахами
    beach = smooth([(-10, 700), (300, 690), (700, 676), (1000, 690), (1300, 720), (1610, 740)], False, 6)
    ground(P, beach + [(1610, 790), (-10, 790)], 790, tone=0.12, relief=0.1, hatch=('angle', 2, 0), layers=2, outline=0.8)
    currach(P, 760, 716, 300, f=1)
    currach(P, 1030, 736, 240, f=-1, tone=0.45)
    figure(P, 1180, 744, 260, f=1, robe=True, hood=True, beard=False, cloak=False, arm_f=(120, 150), seed=81, tone=0.4)
    figure(P, 1290, 752, 250, f=1, robe=True, tonsure=True, beard=True, cloak=False, arm_f=(10, 30), seed=82, tone=0.45, staff='plain')
    figure(P, 1400, 760, 236, f=-1, robe=True, hood=True, beard=False, cloak=False, seed=83, tone=0.5)
    grass(P, 0, 560, 640, 30, 30, seed=7)
    P.wash([(0, 330), (1600, 330), (1600, 900), (0, 900)], 'woad', 0.16, 2, 0)
    P.wash(isle + [(1200, 640), (-10, 640)], 'verdigris', 0.18, 3)
    return P
