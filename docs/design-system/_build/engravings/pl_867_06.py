"""PL-867-06. Скрипторий: летописец за наклонным пюпитром — шапка «Итог года»
и голос Летописца. Перо и перочинный нож, чернильный рог, свет из малого
полуциркульного окна."""
import math, random
from woodcut import Cut, smooth, ell, rect, sstep, clamp, lerp
from woodcut_kit import figure, glory, block_frame

def plate():
    C = Cut(1600, 900, 'Скрипторий: летописец',
            'Ксилография: в келье монах-летописец сидит за наклонным пюпитром и пишет в раскрытой книге гусиным пером, в другой руке нож; сквозь полуциркульное окно падает косой луч; на стене книжные сумки, на полке чернильный рог.', seed=891)
    WIN = (420, 230)
    def beam(x, y):
        # косой луч из окна вниз-вправо
        d = abs((x - WIN[0]) * 0.55 - (y - WIN[1]) * 0.83)
        along = (x - WIN[0]) * 0.83 + (y - WIN[1]) * 0.55
        return clamp(1 - d / (150 + along * 0.25)) * sstep(-50, 80, along) * clamp(1 - along / 1300)
    C.ink([rect(-5, -5, 1610, 910)])
    C.screen([rect(0, 0, 1600, 900)], lambda x, y: 0.05 + 0.5 * beam(x, y) + 0.12 * clamp(1 - math.hypot(x - WIN[0], y - WIN[1]) / 700),
             ('ang', 0), 12, col='p', wob=0.9)
    # кладка стены — белые швы
    r = random.Random(2)
    for row in range(14):
        y = 40 + row * 60
        x = -40 + (row % 2) * 60
        while x < 1600:
            w = r.uniform(90, 140)
            C.line([(x + 6, y), (x + w - 6, y + r.uniform(-2, 2))], 2.5, 2.5, 'p')
            x += w
    # окно
    win = [(360, 330), (360, 200)] + ell(420, 200, 60, 60, a0=180, a1=360, n=14) + [(480, 330)]
    C.paper([win])
    C.contour(win, 8, 14, (0.3, 1), 'k')
    glory(C, 420, 260, 80, 260, n=22, a0=200, a1=340, w=0.25)
    # книжные сумки на колышках
    for i, x in enumerate((1180, 1320, 1450)):
        bag = smooth([(x - 50, 230), (x + 50, 230), (x + 55, 340), (x - 55, 340)], True, 2)
        C.contour(bag, 3, 5, (-0.8, -0.5), 'p'); C.paper([bag])
        C.screen([bag], lambda px, py: 0.55, ('ang', 70 + i * 10), 7)
        C.line([(x - 40, 230), (x, 170), (x + 40, 230)], 6, 6, 'p')
        C.ink([rect(x - 6, 160, 12, 16)])
        C.line([(x - 50, 262), (x + 50, 262)], 4, 4)
    # полка с рогом и пузырьками
    C.line([(1080, 470), (1560, 470)], 14, 14, 'p'); C.line([(1080, 470), (1560, 470)], 8, 8)
    C.line([(1130, 462), (1160, 420), (1210, 395)], 10, 26, 'p')
    for x in (1300, 1350, 1420):
        C.paper([ell(x, 440, 18, 24)]); C.contour(ell(x, 440, 18, 24), 2, 3)
    # пюпитр с раскрытой книгой
    C.layer(2)
    L = (-0.85, -0.5)
    post = [(560, 840), (560, 600), (600, 600), (600, 840)]
    C.contour(post, 3, 5, L); C.paper([post]); C.screen([post], lambda x, y: 0.6, ('ang', 90), 7)
    C.line([(470, 845), (690, 845)], 18, 18, 'p'); C.line([(470, 845), (690, 845)], 10, 10)
    desk = [(420, 620), (720, 520), (760, 560), (460, 665)]
    C.contour(desk, 3, 6, L); C.paper([desk]); C.screen([desk], lambda x, y: 0.7, ('ang', 70), 7)
    book_l = [(450, 600), (580, 556), (600, 586), (472, 632)]
    book_r = [(590, 552), (710, 512), (730, 542), (610, 582)]
    for b in (book_l, book_r):
        C.contour(b, 2, 3, L); C.paper([b])
    for k in range(5):
        t = 0.2 + k * 0.14
        C.line([(lerp(452, 472, t) + 8, lerp(600, 632, t) - 2), (lerp(580, 600, t) - 6, lerp(556, 586, t) - 2)], 2, 2)
        C.line([(lerp(592, 612, t) + 6, lerp(552, 582, t) - 2), (lerp(710, 730, t) - 6, lerp(512, 542, t) - 2)], 2, 2)
    # буквица на левой странице — киноварь
    C.ink([rect(470, 585, 26, 30)])
    # монах на скамье, лицом влево
    C.layer(3)
    bench = [(780, 850), (780, 700), (1040, 700), (1040, 850)]
    C.contour(bench, 3, 6, L); C.paper([bench]); C.screen([bench], lambda x, y: 0.75, ('ang', 90), 8)
    m = figure(C, 900, 845, 560, f=-1, mode='paper', seated=True, garment='habit', hair='tonsure', beard=False, lean=14, arm_f=(70, 70), arm_b=(55, 85),
               light=L, seed=3, tone=0.4, sp=7)
    hx, hy = m['hand_f']
    C.line([(hx + 6, hy + 4), (hx - 50, hy - 90)], 4, 9)
    C.line([(hx - 30, hy - 60), (hx - 60, hy - 110), (hx - 40, hy - 70)], 3, 8)
    C.contour(rect(hx - 4, hy - 6, 12, 10), 1, 1)
    bx, by = m['hand_b']
    C.line([(bx, by), (bx - 40, by + 18)], 5, 2)
    block_frame(C)
    C.wash([win], 'lapis', 0.3)
    C.wash([rect(470, 585, 26, 30)], 'vermilion', 0.9)
    C.wash([[(380, 260), (1000, 800), (700, 900), (300, 400)]], 'orpiment', 0.18)
    return C
