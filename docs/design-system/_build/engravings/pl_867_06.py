"""PL-867-06. Скрипторий: писец за работой.
Наклонный пюпитр, гусиное перо и перочинный нож, чернильный рог, разлинованный
пергамент, образец на подставке; римская тонзура (англосакс); свет из малого
полуциркульного окна. Без очков, бумаги, готических окон и стульев со спинкой."""
import math
from engrave import Plate, smooth, ell, rect, ribbon, clamp, lerp, dist
from motifs import cloud_poly

def _beam(x, y):
    # световой столб из окна (230..330, 150..330) к странице (560..760, 430..500)
    ax, ay, bx, by = 280, 230, 640, 470
    dx, dy = bx - ax, by - ay
    L = math.hypot(dx, dy)
    t = ((x - ax) * dx + (y - ay) * dy) / (L * L)
    if t < -0.05 or t > 1.35:
        return 0
    px, py = ax + dx * t, ay + dy * t
    off = math.hypot(x - px, y - py)
    w = 70 + 120 * clamp(t)
    return clamp(1 - off / w) * (1 - 0.35 * clamp(t - 0.6))

def plate():
    P = Plate(1600, 900, title='Скрипторий: писец за работой',
              desc='Гравюра: монах с римской тонзурой пишет гусиным пером на разлинованном пергаменте за наклонным пюпитром; свет падает из малого полуциркульного окна.')
    P.ambient = lambda x, y: 0.34 * clamp(math.hypot(x - 300, y - 260) / 900) - 0.5 * _beam(x, y) + 0.1 * clamp((x - 1100) / 500) - 0.12
    # стена: кладка
    wall = rect(-6, -6, 1612, 676)
    P.shape(wall, tone=0.2, hatch=('angle', 0, 0), relief=0.0, outline=0, rough=(0.04, 40), layers=3, gap=0)
    for row in range(1, 14):
        y = row * 50
        P.stroke([(0, y), (1600, y)], 0.55, within=wall)
        x = (row % 2) * 60
        while x < 1600:
            P.stroke([(x, y - 50), (x, y)], 0.45, within=wall)
            x += 120 + (row * 37 % 50)
    # окно: глубокий откос и полуциркульный проём
    reveal = [(200, 360), (200, 190)] + ell(280, 190, 80, 80, 0, 24, 180, 360) + [(360, 190), (360, 360)]
    P.shape(reveal, tone=0.35, hatch=('follow', ell(280, 190, 60, 60, 0, 24, 180, 360), None), relief=0.3, outline=1.4, noamb=True)
    opening = [(235, 330), (235, 200)] + ell(280, 200, 45, 45, 0, 20, 180, 360) + [(325, 200), (325, 330)]
    P.shape(opening, tone=0.0, hatch=None, relief=0, outline=1.0)
    P.items[-1].noamb = True
    P.shape(cloud_poly(282, 290, 80, 34, seed=3, flat=0.4, lumps=5), tone=0.08, hatch=('angle', 0, 0), relief=0.3, outline=0.4)
    P.items[-1].noamb = True
    P.shape(rect(194, 356, 172, 16), tone=0.2, hatch=('angle', 0, 0), relief=0.2, outline=1.1)
    # шкаф-армарий с книгами справа
    P.shape(rect(1180, 150, 330, 500), tone=0.45, hatch=('angle', 90, 0), relief=0.25, outline=1.4)
    for k, sy in enumerate((270, 400, 530)):
        P.shape(rect(1200, sy - 100, 290, 100), tone=0.75, hatch=('angle', 90, 0), relief=0.1, outline=0.9, cross=0)
        x = 1210
        for b in range(4 + k % 2):
            w = 52 + (b * 17 + k * 11) % 20; h = 22 + (b * 7) % 10
            for j in range(3 - (b + k) % 2):
                P.shape(rect(x, sy - h * (j + 1) - 2 * j, w, h), tone=0.35 + 0.1 * ((b + j) % 2), hatch=('angle', 0, 0), relief=0.3, outline=1.0)
                P.stroke([(x + 6, sy - h * (j + 1) - 2 * j + h / 2), (x + w - 6, sy - h * (j + 1) - 2 * j + h / 2)], 0.5)
            x += w + 8
        P.shape(rect(1190, sy, 310, 14), tone=0.4, hatch=('angle', 0, 0), relief=0.2, outline=1.1)
    # пол
    floor = rect(-6, 660, 1612, 246)
    P.shape(floor, tone=lambda x, y: 0.2 + 0.2 * clamp((y - 660) / 240), hatch=('angle', 4, 0), relief=0, outline=0)
    for k in range(-6, 12):
        P.stroke([(800 + k * 60, 664), (800 + k * 170, 900)], 0.55, within=floor)
    for y in (700, 760, 840):
        P.stroke([(0, y), (1600, y)], 0.55, within=floor)
    P.stroke([(0, 662), (1600, 662)], 1.3)
    # скамья
    P.shape(rect(820, 640, 300, 26), tone=0.45, hatch=('angle', 0, 0), relief=0.3, outline=1.3)
    for lx in (840, 1080):
        P.shape([(lx, 666), (lx + 22, 666), (lx + 26, 850), (lx + 2, 850)], tone=0.6, hatch=('angle', 85, 0), relief=0.3, outline=1.2)
    # подставка с образцом (слева от пюпитра)
    P.shape([(440, 420), (452, 420), (470, 800), (456, 800)], tone=0.6, hatch=('angle', 85, 0), relief=0.3)
    exb = [(380, 300), (520, 285), (530, 420), (392, 432)]
    P.shape(exb, tone=0.12, hatch=('angle', 80, 0), relief=0.3, outline=1.3)
    for k in range(7):
        y = 318 + k * 15
        P.stroke([(402, y + 1.5 * (7 - k) * 0), (510, y - 10)], 0.5, 0.4)
    # пюпитр: наклонная доска на тумбе
    P.shape([(600, 540), (650, 540), (680, 820), (560, 820)], tone=0.5, hatch=('angle', 88, 0), relief=0.3, outline=1.3)
    P.shape([(520, 840), (720, 840), (730, 862), (510, 862)], tone=0.55, hatch=('angle', 0, 0), relief=0.3, outline=1.2)
    desk = [(486, 372), (742, 420), (770, 530), (506, 474)]
    P.shape(desk, tone=0.5, hatch=('angle', 10, 0), relief=0.3, outline=1.4)
    P.shape([(506, 474), (770, 530), (772, 546), (506, 490)], tone=0.65, hatch=('angle', 12, 0), relief=0.2, outline=1.2)
    # раскрытый кодекс на пюпитре
    book = smooth([(506, 380), (610, 392), (624, 404), (640, 400), (734, 424), (756, 512), (652, 494), (630, 500), (612, 488), (524, 470)], True, 3)
    P.shape(book, tone=0.03, hatch=('angle', 10, 0), relief=0.25, outline=1.2)
    P.stroke([(624, 404), (630, 498)], 0.8)
    for k in range(8):
        y0 = 396 + k * 10
        P.stroke([(522 + k * 2, y0), (612 + k * 1.5, y0 + 10)], 0.42, within=book)
        P.stroke([(642 + k * 1.5, y0 + 12), (736 + k * 2.4, y0 + 34)], 0.42, within=book)
    P.stroke([(524, 398), (600, 409)], 1.1)          # уже написанные строки
    P.stroke([(526, 408), (606, 419)], 0.9)
    P.stroke([(528, 418), (590, 427)], 0.9)
    P.stroke([(644, 410), (700, 422)], 0.9)
    P.shape(smooth([(530, 430), (560, 428), (566, 460), (532, 462)], True, 3), tone=0.5, hatch=('angle', 45, 0), relief=0.2, outline=0.8)  # буквица
    # чернильный рог в гнезде пюпитра
    horn = smooth([(492, 420), (462, 372), (474, 366), (508, 408), (506, 428)], True, 4)
    P.shape(horn, tone=0.5, hatch=('follow', [(498, 424), (468, 372)], None), relief=0.4, outline=1.2)
    # писец (группа сдвинута вправо на DX, чтобы руки не закрывали кодекс)
    DX = 70
    M = lambda pts: [(x + DX, y) for x, y in pts]
    hx, hy = 850 + DX, 320
    P.shape(M(smooth([(870, 372), (935, 360), (975, 400), (960, 450), (905, 440), (868, 405)], True, 5)), tone=0.5,
            hatch=('arcs', 900 + DX, 360, 1.0), relief=0.4, outline=1.3)
    habit = M(smooth([(860, 380), (810, 400), (782, 460), (760, 560), (720, 610), (690, 640), (700, 760), (690, 860),
                      (1020, 860), (1010, 760), (1000, 650), (992, 520), (965, 430), (905, 392)], True, 6))
    P.shape(habit, tone=0.42, hatch=('follow', M(smooth([(930, 400), (990, 560), (1005, 860)], False, 6)), None), relief=0.4, outline=1.6,
            lit=(760 + DX, 420), cross=-35)
    P.wash(habit, 'woad', 0.22, 3)
    for fx in (760, 820, 880, 940):
        P.stroke(M(smooth([(fx + 30, 640), (fx + 10, 760), (fx, 856)], False, 5)), 0.7, 0.4, within=habit)
    P.stroke(M(smooth([(700, 636), (800, 640), (900, 652), (1000, 650)], False, 5)), 0.8, within=habit)
    head = smooth([(hx + 42, hy - 34), (hx + 8, hy - 52), (hx - 28, hy - 44), (hx - 44, hy - 22), (hx - 46, hy - 6), (hx - 60, hy + 18),
                   (hx - 50, hy + 24), (hx - 48, hy + 34), (hx - 54, hy + 40), (hx - 46, hy + 48), (hx - 42, hy + 60), (hx - 24, hy + 72),
                   (hx - 4, hy + 70), (hx + 10, hy + 86), (hx + 48, hy + 70), (hx + 52, hy + 30), (hx + 54, hy - 6)], True, 5)
    P.shape(head, tone=lambda x, y: 0.06 + 0.45 * clamp((x - hx + 4) / 58), hatch=None, stipple=1.7, relief=0.15, outline=1.3)
    hair = smooth([(hx - 30, hy - 34), (hx + 10, hy - 46), (hx + 44, hy - 30), (hx + 52, hy + 2), (hx + 40, hy + 22), (hx + 30, hy - 8), (hx + 4, hy - 24), (hx - 26, hy - 20)], True, 4)
    P.shape(hair, tone=0.6, hatch=('follow', smooth([(hx - 26, hy - 28), (hx + 20, hy - 34), (hx + 46, hy + 10)], False, 4), None), relief=0.3, outline=1.0)
    P.stroke([(hx - 34, hy + 2), (hx - 22, hy + 4)], 1.2)
    P.stroke([(hx - 40, hy - 12), (hx - 18, hy - 14)], 0.9)
    P.stroke([(hx - 46, hy + 41), (hx - 32, hy + 42)], 0.75)
    P.stroke(smooth([(hx + 12, hy - 4), (hx + 20, hy + 6), (hx + 14, hy + 16)], False, 4), 0.8)
    # дальняя кисть с пером над правой страницей
    P.shape(smooth([(690, 440), (716, 434), (730, 452), (712, 466), (688, 460)], True, 4), tone=0.2, stipple=1.4, hatch=None, outline=1.0)
    P.stroke([(692, 452), (770, 330)], 1.2, 0.8)
    vane = smooth([(732, 388), (740, 362), (758, 336), (774, 320), (768, 346), (752, 374)], True, 4)
    P.shape(vane, tone=0.15, hatch=('angle', -30, 0), relief=0.3, outline=0.9)
    # ближняя рука с ножом, широкий рукав
    near = smooth([(935, 440), (890, 540), (800, 512), (772, 492)], False, 5)
    P.shape(ribbon(near, 62, 50), tone=0.36, hatch=('follow', near, None), relief=0.35, outline=1.5, lit=(850, 450))
    P.shape(smooth([(748, 480), (776, 474), (786, 496), (764, 508), (746, 500)], True, 4), tone=0.2, stipple=1.4, hatch=None, outline=1.1)
    P.stroke([(752, 488), (724, 462)], 1.6, 1.0)
    # пыль в луче — редкие точки
    P.dots([(400 + (k * 73) % 260, 250 + (k * 41) % 200) for k in range(14)], 0.9)
    P.wash(book, 'orpiment', 0.18, 4)
    P.wash(smooth([(530, 430), (560, 428), (566, 460), (532, 462)], True, 3), 'vermilion', 0.5, 5, 0.5)
    return P
