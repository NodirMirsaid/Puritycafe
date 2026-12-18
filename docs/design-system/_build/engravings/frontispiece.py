"""Фронтиспис стартового экрана (9:19,5): лента для названия под сиянием,
гравированная карта Британских островов в круге-лимбе, по сторонам — венчанные
короли 867 г. на постаментах (простые обручи, плащи с фибулами), внизу — флот
Великого войска на штормовом море."""
import math
from engrave import Plate, smooth, ell, rect, ribbon, clamp, lerp
from motifs import sky, cloud, rays, birds, water, ship, figure, king, banderole, bi_coast, engraved_map, compass_rose

def plate():
    P = Plate(900, 1950, spacing=900 / 390 * 2.6, great=True, title='Medieval Kingdoms — фронтиспис',
              desc='Гравюра: под сиянием — лента для названия; в круге — карта Британских островов; по сторонам на постаментах стоят два венчанных короля; внизу к берегам идёт флот Великого войска.')
    # небо с сиянием сверху
    sky(P, 1400, top=0.4, bottom=0.18, extra=lambda x, y: -0.5 * clamp(1 - math.hypot(x - 450, (y + 40) * 0.8) / 640) + 0.1 * clamp((y - 900) / 400))
    rays(P, 450, -60, 700, x0=0, x1=900, tone=0.22, every=6, r0=200, r1=760)
    cloud(P, 120, 520, 420, 120, seed=71, tone=0.22)
    cloud(P, 800, 470, 380, 110, seed=72, tone=0.25)
    birds(P, [(300, 400), (330, 384), (360, 410), (560, 396), (590, 380)], 12)
    # море и флот
    water(P, 1330, 1950, top=0.18, bot=0.3, refl=[(80, 600, 1700, (0.3, 200))], amp=2.6, wl=120, seed=6, spacing=P.sp * 1.45)
    for i, (sx, sy, L, dd) in enumerate([(700, 1360, 120, 0.6), (560, 1372, 140, 0.55), (820, 1385, 130, 0.55), (420, 1395, 170, 0.5),
                                        (640, 1440, 230, 0.4), (250, 1475, 270, 0.35)]):
        ship(P, sx, sy, L, d=-1, mast='sail', shields=False, depth=dd, seed=80 + i, sail_tone=0.72, tilt=(-2 if i % 2 else 2))
    ship(P, 430, 1690, 720, d=-1, mast='sail', shields=False, depth=0.0, seed=90, sail_tone=0.5, tilt=-3, crew=5, wash='vermilion', stem='beast')
    # круг-лимб с картой
    C, R = (450, 800), 330
    disc = ell(C[0], C[1], R, R, 0, 160)
    P.shape([ell(C[0], C[1], R + 34, R + 34, 0, 160), ell(C[0], C[1], R + 6, R + 6, 0, 160)], tone=0.12, hatch=('arcs', C[0] - 30, C[1] - 30, 1.0),
            relief=0.35, outline=1.6)
    for k in range(72):
        a = math.radians(k * 5)
        r0 = R + (6 if k % 6 else 0)
        P.stroke([(C[0] + math.cos(a) * (R + 6), C[1] + math.sin(a) * (R + 6)), (C[0] + math.cos(a) * (R + (22 if k % 6 == 0 else 14)), C[1] + math.sin(a) * (R + (22 if k % 6 == 0 else 14)))],
                 0.8 if k % 6 else 1.2)
    polys = bi_coast()
    s = 0.66
    ox, oy = C[0] - 370 * s, C[1] - 430 * s
    engraved_map(P, polys, lambda pts: [(ox + x * s, oy + y * s) for x, y in pts], disc, sea_tone=0.3, cell=5, levels=(4, 9, 15, 23), land_wash=None)
    compass_rose(P, C[0] + 205, C[1] + 175, 58, ring=False, wash='vermilion')
    # короли на постаментах
    for (kx, f, seed, cw) in ((140, 1, 201, 'vermilion'), (760, -1, 202, 'lapis')):
        P.shape(rect(kx - 120, 1250, 240, 70), tone=0.3, hatch=('angle', 0, 0), relief=0.4, outline=1.5, lit=(kx - 120, 1250))
        P.shape(rect(kx - 140, 1236, 280, 18), tone=0.4, hatch=('angle', 0, 0), relief=0.3, outline=1.3)
        P.shape(rect(kx - 140, 1318, 280, 18), tone=0.5, hatch=('angle', 0, 0), relief=0.3, outline=1.3)
        king(P, kx, 1238, 560, f=f, hold=('spear' if f == 1 else 'sword'), seed=seed, tone=0.26, cloak_wash=cw)
    # лента для названия
    banderole(P, 150, 750, 210, h=96, curl=70)
    return P
