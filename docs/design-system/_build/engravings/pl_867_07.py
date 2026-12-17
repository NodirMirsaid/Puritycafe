"""PL-867-07. Пир в чертоге: длинный деревянный зал, очаг посреди пола,
дымник в крыше, скамьи вдоль стен, высокое место господина; питьевые рога,
у сказителя-скопа — круглая лира; собаки. Без вилок, каминов и люстр."""
import math
from engrave import Plate, smooth, ell, rect, ribbon, clamp, lerp
from motifs import hall, figure, fire, smoke, dog

def plate():
    P = Plate(1600, 900, title='Пир в чертоге',
              desc='Гравюра: длинный деревянный зал, посреди пола горит очаг, дым уходит в дымник; дружина на скамьях поднимает питьевые рога, скоп играет на круглой лире, у очага лежит собака.')
    FX, FY = 800, 640
    P.ambient = lambda x, y: 0.3 * clamp(math.hypot(x - FX, (y - FY) * 1.3) / 700) - 0.28 * clamp(1 - math.hypot(x - FX, (y - FY) * 1.3) / 330) + 0.05
    at = hall(P, (800, 420), (560, 250, 1040, 500), tone=0.3, posts=(0.12, 0.4, 0.66))
    # высокое место господина у торца
    P.shape(rect(700, 470, 200, 30), tone=0.5, hatch=('angle', 0, 0), relief=0.2, outline=1.1)
    P.shape(rect(760, 400, 80, 76), tone=0.55, hatch=('angle', 90, 0), relief=0.3, outline=1.1)
    figure(P, 790, 492, 130, f=1, robe=True, seated=True, crown='band', beard=True, cloak=True, arm_f=(60, 110), horn=True, seed=70, depth=0.35, tone=0.35)
    # скамьи и дружина вдоль стен
    for side, f in ((-1, 1), (1, -1)):
        for z in (0.72, 0.55, 0.38):
            xl, xr, yf, yb = at(z)
            x = lerp(xl, xr, 0.25 if side < 0 else 0.75)
            H = lerp(560, 150, z)
            bench = rect(x - H * 0.25, yf - H * 0.32, H * 0.5, H * 0.06)
            figure(P, x, yf - H * 0.02, H, f=f, robe=False, seated=True, beard=True, cloak=True, horn=(z != 0.55), arm_f=(150, 170) if z != 0.55 else (60, 100),
                   seed=int(z * 100) + side, depth=clamp(z * 0.5), tone=0.33, cloak_wash='vermilion' if z == 0.38 and side < 0 else None)
    # длинный очаг
    hz0, hz1 = 0.2, 0.62
    def hx(z, k):
        xl, xr, yf, yb = at(z)
        return lerp(xl, xr, 0.5 + k * lerp(0.05, 0.06, z))
    hearth = [(hx(hz1, -1), at(hz1)[2] - 6), (hx(hz1, 1), at(hz1)[2] - 6), (hx(hz0, 1.4), at(hz0)[2] - 210), (hx(hz0, -1.4), at(hz0)[2] - 210)]
    P.shape(hearth, tone=0.55, hatch=('angle', 0, 0), relief=0.2, outline=1.4)
    P.shape([(p[0], p[1] - 10) for p in hearth], tone=0.7, hatch=('angle', 20, 0), relief=0.2, outline=0.8)
    fire(P, FX, FY, 150, 150, seed=3)
    smoke(P, 812, 480, 300, 40, seed=11, tone=0.12, lean=0.12, occlude=False)
    # скоп с круглой лирой — ближний план слева
    figure(P, 330, 900, 520, f=1, robe=True, cloak=True, beard=True, lyre=True, arm_b=(40, 90), arm_f=(50, 120), seed=77, tone=0.3,
           cloak_wash='lapis')
    dog(P, 1150, 860, 1.25, f=-1, tone=0.4)
    P.wash(ell(FX, FY - 40, 260, 160), 'minium', 0.3, 4)
    P.wash(ell(FX, FY - 30, 120, 90), 'orpiment', 0.45, 5)
    return P
