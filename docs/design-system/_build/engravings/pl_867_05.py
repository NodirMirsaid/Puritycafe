"""PL-867-05. Король и уитан; шапка «Призыв Бургреда» (868): посол Мерсии
на коленях подаёт королю Этельреду грамоту с просьбой о помощи против данов у Ноттингема
(«Англосаксонская хроника», 868 [ИСТ-A])."""
import math, random
from woodcut import Cut, smooth, ell, rect, sstep, clamp, lerp
from woodcut_kit import figure, throne, shield_disc, flames, glory, block_frame

def plate():
    C = Cut(1600, 900, 'Король и уитан: призыв Бургреда',
            'Ксилография: в деревянном зале король Этельред на престоле с резными звериными головами; рядом стоит Альфред; посол Мерсии на коленях подаёт свиток; за ними советники и епископ с посохом; на стенах щиты, слева свет из дверей.', seed=868)
    L = (-0.85, -0.5)
    DOOR = (90, 520)
    def lit(x, y):
        return clamp(1 - math.hypot(x - DOOR[0], (y - DOOR[1]) * 0.9) / 1150) ** 1.2
    # стены зала: чёрные доски, белые швы, свет из дверей
    C.ink([rect(-5, -5, 1610, 910)])
    C.screen([rect(0, 0, 1600, 720)], lambda x, y: 0.05 + 0.7 * lit(x, y), ('ang', 90), 13, col='p', wob=0.9)
    # балки и столбы
    for x in (430, 1010, 1520):
        C.line([(x, 0), (x, 720)], 36, 30, 'p')
        C.line([(x, 0), (x, 720)], 24, 18, 'k')
        C.line([(x - 6, 30), (x - 6, 700)], 3, 3, 'p')
    C.line([(0, 70), (1600, 90)], 26, 26, 'p'); C.line([(0, 70), (1600, 90)], 16, 16, 'k')
    # щиты на стенах
    for i, x in enumerate((250, 650, 800, 1180, 1340)):
        shield_disc(C, (x, 200 + (i % 2) * 20), 58, 58, style=('half', 'plain', 'quarter', 'plain', 'half')[i], tone=0.15, light=L, sp=7)
    # дверь слева — свет
    door = [(0, 720), (0, 260), (60, 230), (160, 260), (160, 720)]
    C.paper([door])
    C.contour(door, 4, 8, L)
    # пол
    C.paper([rect(0, 720, 1600, 180)])
    C.screen([rect(0, 720, 1600, 180)], lambda x, y: 0.35 + 0.55 * (1 - lit(x, y)), ('ang', 2), 9)
    # ── советники в глубине
    C.layer(1)
    for i, (x, H, kw) in enumerate([(560, 330, {}), (650, 345, {'beard': 'long'}), (760, 330, {'held': 'crook', 'hair': 'tonsure', 'beard': False, 'garment': 'robe'}),
                                    (1320, 340, {'beard': True}), (1420, 325, {'hair': 'long'})]):
        kw2 = dict(garment='robe', cloak=0.1, beard=True, arm_f=(25, 45), arm_b=(10, 30), stride=0.05)
        kw2.update(kw)
        figure(C, x, 760, H, f=1 if x < 1000 else -1, mode='paper', light=L, seed=20 + i, tone=0.45, sp=6, **kw2)
    # ── Альфред за престолом, король на престоле
    C.layer(2)
    figure(C, 1345, 800, 450, f=-1, mode='paper', stride=0.1, cloak=0.2, beard=True, hair='short', sword='hip', arm_f=(15, 30), arm_b=(-10, 20),
           spear=-4, spear_len=1.5, light=L, seed=6, tone=0.45, sp=7)
    throne(C, 1150, 810, 250, 560, f=-1, light=L, sp=6)
    figure(C, 1150, 800, 440, f=-1, mode='paper', seated=True, crown=True, cloak=0.25, garment='robe', beard='long', hair='long',
           arm_f=(60, 35), arm_b=(30, 50), light=L, seed=5, tone=0.35, sp=7)
    # ── посол Мерсии на коленях со свитком
    C.layer(3)
    figure(C, 760, 880, 470, f=1, mode='paper', kneel=True, cloak=0.35, beard=True, hair='long', arm_f=(78, 20), arm_b=(40, 60),
           held='scroll', light=L, seed=8, tone=0.3, sp=7)
    block_frame(C)
    C.wash([door], 'orpiment', 0.3)
    C.wash([rect(0, 0, 600, 720)], 'gold', 0.14)
    C.wash([ell(1110, 560, 150, 220)], 'folium', 0.2)
    return C
