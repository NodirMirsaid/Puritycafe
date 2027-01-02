"""PL-867-04. Йорк, 21 марта 867: нортумбрийцы идут на приступ римских стен
Эофорвика, занятого данами («Англосаксонская хроника» [ИСТ-A]). Шапка «Вести из Эофорвика»."""
import random
from woodcut import Cut, smooth, ell, rect, sstep, clamp, lerp
from woodcut_kit import (sky, storm, smoke, flames, roman_wall, masonry, palisade, figure, host, bare_tree, hill, grass, raven,
                         block_frame, gable_hall)

def plate():
    C = Cut(1600, 900, 'Йорк, 867',
            'Ксилография: над римскими стенами Эофорвика с деревянной заплатой в проломе встают чёрные дымы; на стене вороний стяг данов; нортумбрийцы с копьями и щитами бегут на приступ; голые весенние деревья.', seed=867)
    L = (-0.6, -0.8)
    sky(C, 0, 470, top=0.98, bot=0.3, sp=10, extra=lambda x, y: -0.35 * clamp(1 - abs(x - 260) / 300) * sstep(470, 200, y))
    storm(C, 0, 1600, 0, 140, seed=4, sp=10)
    # крыши города за стеной
    C.layer(1)
    for i, (x, w, h) in enumerate([(120, 170, 60), (300, 150, 55), (470, 210, 70), (980, 160, 55), (1180, 170, 62), (1360, 200, 60)]):
        gable_hall(C, x, 420, w, h * 0.55, roof=1.3, light=L, sp=6, door=False, depth=0.3, seed=i)
    # церковь Св. Петра: малая базилика
    nave = [(780, 420), (780, 330), (930, 330), (930, 420)]
    C.contour(nave, 2, 4, L); C.paper([nave]); C.screen([nave], lambda x, y: 0.2 + 0.5 * sstep(780, 930, x), ('ang', 0), 6)
    rf = [(770, 332), (855, 280), (940, 332)]
    C.contour(rf, 2, 4, L); C.paper([rf]); C.screen([rf], lambda x, y: 0.6, ('ang', 60), 6)
    C.line([(855, 280), (855, 240)], 6, 6); C.line([(840, 255), (870, 255)], 6, 6)
    smoke(C, 420, 400, 380, w=60, wind=0.5, seed=3)
    smoke(C, 1280, 400, 420, w=70, wind=0.45, seed=7)
    flames(C, 420, 410, 120, 70, seed=2)
    flames(C, 1280, 410, 130, 80, seed=5)
    # римская стена с проломом и башней
    C.layer(2)
    wall = roman_wall(C, -10, 1610, 600, 200, light=L, sp=7, seed=2, breach=(640, 230), tone=(0.2, 0.7))
    palisade(C, 545, 735, 600, 150, light=L, seed=4, stake=19)
    tw = [(1040, 600), (1040, 330), (1220, 330), (1220, 600)]
    C.contour(tw, 2.5, 6, L); C.paper([tw])
    C.screen([tw], lambda x, y: 0.1 + 0.75 * sstep(1080, 1220, x), ('ang', 0), 7)
    masonry(C, tw, 1040, 1220, 330, 600, course=24, w=2.5, seed=8)
    for k in range(4):
        C.ink([rect(1040 + k * 52, 296, 30, 36)])
    C.ink([[(1120, 450), (1120, 400), (1130, 390), (1140, 400), (1140, 450)]])
    # вороний стяг данов над башней
    C.line([(1180, 300), (1180, 150)], 7, 6)
    fl = smooth([(1180, 152), (1260, 160), (1320, 185), (1290, 205), (1330, 232), (1250, 230), (1180, 215)], True, 4)
    C.ink([fl])
    C.paper([smooth([(1220, 190), (1250, 180), (1275, 186), (1262, 195), (1290, 204), (1255, 205), (1230, 200)], True, 3)])
    host(C, 850, 1030, 400, 6, 60, seed=6, lean=-10, shields=True)
    # передний план: склон, грязь, нортумбрийцы на приступ
    C.layer(3)
    gnd = smooth([(-10, 640), (300, 620), (640, 600), (1000, 640), (1610, 660)], False, 6)
    hill(C, gnd, 900, base=0.3, dark=0.9, sp=10, light=L, outline=(2, 4))
    bare_tree(C, 110, 760, 420, seed=3, w=26, spread=30)
    r = random.Random(3)
    for i, (x, y, H) in enumerate([(820, 690, 230), (930, 705, 250), (1050, 690, 230), (390, 700, 250), (500, 720, 270)]):
        f = -1 if x > 640 else 1
        figure(C, x, y, H, f=f, mode='ink', stride=0.9, lean=14, helm=('cone', 'cap', None)[i % 3], spear=55 * 1 + r.uniform(-8, 8), spear_len=1.6,
               shield='side', arm_f=(60, 10), light=L, seed=i, rim=0.6)
    figure(C, 700, 905, 440, f=1, mode='ink', stride=0.95, lean=16, cloak=0.5, helm='cone', beard=True, sword='raised', arm_f=(155, -20), arm_b=(40, 40),
           shield='front', shield_hand='b', shield_style='cross', shield_r=0.2, light=L, seed=12, rim=1.0)
    raven(C, 560, 200, 44, -1); raven(C, 640, 160, 28, 1)
    block_frame(C)
    C.wash([ell(420, 380, 160, 90), ell(1280, 380, 170, 100)], 'minium', 0.4)
    C.wash([[(0, 600), (1600, 640), (1600, 900), (0, 900)]], 'shade', 0.35)
    return C
