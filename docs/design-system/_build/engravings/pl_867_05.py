"""PL-867-05. Король и уитан: король на деревянном престоле с резными звериными
головами среди совета мудрых; плащ с фибулой, простой обруч; элдормены и тэны
на скамьях, епископ с простым крюкообразным посохом без митры; писец записывает
грамоту, свидетели. Без митр, горностая, гербов, державы и витражей."""
import math
from engrave import Plate, smooth, ell, rect, ribbon, clamp, lerp
from motifs import hall, figure, throne

def plate():
    P = Plate(1600, 900, title='Король и уитан',
              desc='Гравюра: король в простом обруче сидит на деревянном престоле с резными звериными головами; перед ним епископ с посохом и элдормены на скамьях; писец за столиком записывает грамоту; свет падает из открытой двери.')
    DX, DY = 640, 380
    def amb(x, y):
        d = math.hypot(x - DX, (y - DY) * 0.7)
        beam = clamp(1 - abs((x - DX) - (y - 500) * 0.25) / (60 + (y - 500) * 0.35)) if y > 500 else 0
        return 0.26 * clamp(d / 800) - 0.18 * clamp(1 - d / 300) - 0.22 * beam + 0.04
    P.ambient = amb
    at = hall(P, (700, 400), (480, 250, 920, 500), tone=0.3, posts=(0.1, 0.4, 0.7))
    # открытая дверь в торце — источник света
    door = [(600, 500), (600, 330), (680, 330), (680, 500)]
    P.shape(door, tone=0.0, hatch=None, relief=0, outline=1.4, noamb=True)
    P.shape([(600, 330), (680, 330), (690, 318), (590, 318)], tone=0.5, hatch=('angle', 0, 0), relief=0.2, outline=1.1)
    # свидетели у стены
    for i, z in enumerate((0.72, 0.62)):
        xl, xr, yf, yb = at(z)
        H = lerp(560, 150, z)
        figure(P, lerp(xl, xr, 0.3), yf, H, f=1, cloak=True, beard=True, seed=40 + i, depth=0.35, tone=0.4)
    # элдормены на скамье слева
    for i, z in enumerate((0.55, 0.42, 0.3)):
        xl, xr, yf, yb = at(z)
        H = lerp(560, 150, z)
        x = lerp(xl, xr, 0.24)
        P.shape(rect(x - H * 0.18, yf - H * 0.32, H * 0.42, H * 0.06), tone=0.5, hatch=('angle', 0, 0), relief=0.2, outline=1.0, depth=z * 0.4)
        figure(P, x, yf - H * 0.02, H, f=1, seated=True, cloak=True, beard=True, seed=50 + i, depth=clamp(z * 0.5), tone=0.33,
               arm_f=(40, 80), cloak_wash='verdigris' if i == 2 else None)
    # престол и король справа
    throne(P, 1230, 860, 330, 560, f=-1, tone=0.34)
    figure(P, 1225, 848, 600, f=-1, seated=True, robe=True, crown='band', cloak=True, beard=True, arm_f=(30, 62), arm_b=(30, 70), staff='plain',
           seed=90, tone=0.3, cloak_wash='vermilion', sword=False)
    # епископ с крюкообразным посохом
    figure(P, 860, 820, 470, f=1, robe=True, tonsure=True, beard=True, cloak=True, staff='crook', arm_f=(40, 0), seed=91, tone=0.28,
           cloak_wash='folium')
    # писец за столиком (передний план)
    tbl = rect(150, 700, 260, 26)
    P.shape([(180, 726), (200, 726), (210, 900), (190, 900)], tone=0.6, hatch=('angle', 85, 0), relief=0.3)
    P.shape([(360, 726), (380, 726), (372, 900), (352, 900)], tone=0.6, hatch=('angle', 85, 0), relief=0.3)
    P.shape(tbl, tone=0.45, hatch=('angle', 0, 0), relief=0.3, outline=1.3)
    P.shape([(200, 700), (215, 676), (340, 680), (330, 702)], tone=0.03, hatch=('angle', 0, 0), relief=0.2, outline=1.0)
    for k in range(3):
        P.stroke([(222 + k * 2, 684 + k * 5), (318 + k * 2, 688 + k * 5)], 0.5)
    figure(P, 470, 900, 470, f=-1, seated=True, robe=True, tonsure=True, beard=False, cloak=False, arm_f=(80, 120), seed=92, tone=0.35)
    P.stroke([(338, 686), (360, 640)], 1.0, 0.7)
    return P
