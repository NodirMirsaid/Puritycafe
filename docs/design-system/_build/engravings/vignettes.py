"""Виньетки типов карт (4:3, 800 × 600): по одной гравюре на тип карты `09` B.2.

Показываются в окне `mk-card__art` при ширине 100–220 px, поэтому рисунок крупный:
одна фигура или предмет, смелые чёрные массы, редкий растр (шаг 12–16).
Содержание — общее для эпохи, без конкретных людей: тип карты, а не событие.
  tiding  — Весть: грамота с подвесной печатью на фоне сияния
  deed    — Деяние: зал под строительными лесами
  plot    — Козни: человек в капюшоне с ножом ночью у стены
  council — Совет: правитель на престоле и советник со свитком
  martial — Ратный приём: стена щитов под копьями
  people  — Люди: семья — муж, жена, ребёнок
  legacy  — Наследие: венец на подушке, за ним щит и сияние
  omen    — Знамение: хвостатая звезда над скалой, вороны
"""
import math
from woodcut import Cut, smooth, ell, rect, sstep, clamp, lerp
from woodcut_kit import (sky, sun, glory, cloud, hill, figure, raven, grass, block_frame, oak, gable_hall,
                         birds, host, shield_disc, throne, crag, palisade, stones)

W, H = 800, 600
L = (-0.6, -0.8)


def _frame(C):
    block_frame(C, outer=12, inner=3, gap=6)


def tiding():
    C = Cut(W, H, 'Весть', 'Ксилография: развёрнутая грамота с подвесной печатью на шнуре на фоне сияния.', seed=101)
    C.ink([rect(-5, -5, W + 10, H + 10)])
    glory(C, 400, 300, 40, 520, n=36, w=0.55)
    C.layer(1)
    body = smooth([(170, 170), (400, 150), (630, 172), (640, 400), (400, 420), (160, 398)], True, 3)
    C.contour(body, 4, 9, L); C.paper([body])
    C.screen([body], lambda x, y: 0.08 + 0.45 * sstep(300, 420, y), ('ang', 0), 14)
    for k in range(5):
        y = 210 + k * 34
        C.line([(215, y), (585 - (60 if k == 4 else 0), y + 2)], 5, 4)
    for x in (160, 640):
        roll = [(x - 30, 150), (x + 30, 150), (x + 30, 420), (x - 30, 420)]
        C.contour(roll, 4, 8, L); C.paper([roll])
        C.screen([roll], lambda px, py, x=x: 0.2 + 0.6 * clamp((px - x + 30) / 60), ('ang', 90), 10)
    C.layer(2)
    C.line([(400, 420), (382, 450), (405, 470)], 6, 5)
    C.contour(ell(405, 500, 56, 56), 5, 10, L); C.ink([ell(405, 500, 56, 56)])
    C.contour(ell(405, 500, 39, 39), 3, 3, L, 'p')
    C.line([(405, 474), (405, 526)], 7, 7, 'p'); C.line([(379, 500), (431, 500)], 7, 7, 'p')
    _frame(C)
    C.wash([ell(405, 500, 58, 58)], 'vermilion', 0.55)
    C.wash([ell(400, 290, 300, 160)], 'orpiment', 0.22)
    return C


def deed():
    C = Cut(W, H, 'Деяние', 'Ксилография: деревянный зал под строительными лесами, у стены стоит лестница, на земле брёвна.', seed=102)
    sky(C, 0, 330, top=0.8, bot=0.1, sp=14)
    cloud(C, 200, 110, 260, 60, seed=3, light=L, sp=12)
    C.layer(1)
    hill(C, smooth([(-10, 360), (300, 330), (600, 345), (810, 330)], False, 5), 620, base=0.25, dark=0.6, sp=13, light=L, outline=(2, 4))
    oak(C, 690, 350, 150, seed=4, light=L, mode='ink', sp=10)
    C.layer(2)
    gable_hall(C, 370, 470, 380, 120, roof=1.0, light=L, sp=10, door=True, depth=0.3, seed=2, finials=True)
    for x in (560, 640, 720, 790):
        C.line([(x, 480), (x + 4, 190)], 9, 7)
    for y in (250, 340):
        C.line([(545, y), (800, y - 6)], 8, 7)
    for x in (560, 720):
        C.line([(x, 340), (x + 75, 250)], 5, 5)
    C.layer(3)
    C.line([(470, 540), (540, 260)], 8, 7); C.line([(520, 540), (590, 260)], 8, 7)
    for k in range(7):
        t = (k + 0.5) / 7
        C.line([(lerp(470, 540, t), lerp(540, 260, t)), (lerp(520, 590, t), lerp(540, 260, t))], 6, 6)
    C.paper([rect(0, 520, W, 90)])
    C.screen([rect(0, 520, W, 90)], lambda x, y: 0.45 + 0.4 * sstep(520, 600, y), ('ang', 0), 12)
    for k in range(3):
        log = [(60 + k * 10, 540 - k * 22), (330 + k * 10, 540 - k * 22), (330 + k * 10, 562 - k * 22), (60 + k * 10, 562 - k * 22)]
        C.contour(log, 3, 6, L); C.paper([log]); C.screen([log], lambda x, y: 0.5, ('ang', 0), 7)
        C.contour(ell(330 + k * 10, 551 - k * 22, 11, 11), 3, 3, L)
    _frame(C)
    C.wash([rect(0, 0, W, 330)], 'orpiment', 0.18)
    return C


def plot():
    C = Cut(W, H, 'Козни', 'Ксилография: ночь, у каменной стены стоит человек в капюшоне и прячет за спиной нож; над стеной серп луны.', seed=103)
    C.ink([rect(-5, -5, W + 10, H + 10)])
    r = C.rnd
    C.dots([(r.uniform(30, 770), r.uniform(30, 300)) for _ in range(40)], 2.6, 'p')
    C.paper([ell(170, 120, 58, 58)]); C.ink([ell(196, 104, 54, 54)])
    C.layer(1)
    wall = [(-10, 600), (-10, 300), (500, 300), (500, 600)]
    C.paper([wall])
    def wt(x, y):
        return 0.35 + 0.5 * clamp((x - 80) / 420)
    C.screen([wall], wt, ('ang', 0), 13)
    for row in range(9):
        y = 300 + row * 34
        off = 40 if row % 2 else 0
        C.line([(-10, y), (500, y)], 4, 4)
        for x in range(-40 + off, 500, 80):
            C.line([(x, y), (x, y + 34)], 4, 4)
    C.paper([rect(500, 300, 8, 300)])
    C.layer(3)
    figure(C, 600, 600, 470, f=-1, mode='ink', stride=0.1, cloak=0.7, garment='robe', hair='hood', beard=False,
           arm_f=(15, 20), arm_b=(-35, 70), light=(0.8, -0.6), seed=31, rim=1.4)
    blade = [(700, 380), (760, 330), (770, 336), (712, 390)]
    C.paper([blade]); C.line([(690, 392), (712, 372)], 8, 8, 'p')
    _frame(C)
    C.wash([ell(170, 120, 100, 100)], 'orpiment', 0.28)
    return C


def council():
    C = Cut(W, H, 'Совет', 'Ксилография: правитель в венце сидит на престоле с резными звериными головами, перед ним советник со свитком.', seed=104)
    C.ink([rect(-5, -5, W + 10, H + 10)])
    C.screen([rect(0, 0, W, H)], lambda x, y: 0.1 + 0.55 * clamp(1 - math.hypot(x - 330, y - 260) / 520), ('ang', 90), 13, col='p', wob=0.8)
    C.layer(1)
    C.paper([rect(0, 520, W, 90)])
    C.screen([rect(0, 520, W, 90)], lambda x, y: 0.55, ('ang', 0), 12)
    throne(C, 300, 520, 230, 330, f=1, light=L, sp=9)
    C.layer(2)
    figure(C, 300, 520, 400, f=1, mode='paper', seated=True, garment='robe', cloak=0.5, crown=True, beard=True, hair='long',
           arm_f=(60, 50), arm_b=(30, 40), held='cross', light=L, seed=41, tone=0.35, sp=9)
    C.layer(3)
    figure(C, 610, 560, 380, f=-1, mode='ink', stride=0.12, garment='robe', hair='short', beard=True, arm_f=(70, 60), arm_b=(10, 20),
           held='scroll', light=L, seed=42, rim=1.1)
    _frame(C)
    C.wash([ell(330, 250, 260, 200)], 'orpiment', 0.25)
    C.wash([ell(300, 330, 90, 140)], 'lapis', 0.22)
    return C


def martial():
    C = Cut(W, H, 'Ратный приём', 'Ксилография: стена щитов под лесом копий, над ней стяг; на переднем плане круглый щит с умбоном.', seed=105)
    sky(C, 0, 360, top=0.85, bot=0.15, sp=14)
    sun(C, 600, 250, 44, rays=18, ray_len=2.2)
    C.layer(1)
    hill(C, smooth([(-10, 380), (400, 350), (810, 370)], False, 5), 620, base=0.3, dark=0.75, sp=13, light=L, outline=(2, 4))
    host(C, 20, 780, 420, 13, 110, seed=7, spears=True, shields=True, banner=430)
    C.layer(3)
    shield_disc(C, (190, 520), 150, 150, style='boards', tone=0.25, light=L, mode='paper', seed=2, sp=12)
    _frame(C)
    C.wash([ell(190, 520, 140, 140)], 'vermilion', 0.3)
    C.wash([rect(0, 0, W, 360)], 'orpiment', 0.16)
    return C


def people():
    C = Cut(W, H, 'Люди', 'Ксилография: семья у дома — муж с посохом, жена в покрывале, между ними ребёнок.', seed=106)
    sky(C, 0, 380, top=0.75, bot=0.1, sp=14)
    C.layer(1)
    hill(C, smooth([(-10, 400), (300, 380), (810, 395)], False, 5), 620, base=0.25, dark=0.6, sp=13, light=L, outline=(2, 4))
    gable_hall(C, 640, 400, 200, 70, roof=1.1, light=L, sp=9, door=True, depth=0.3, seed=6, finials=False, smoke_=True)
    C.layer(2)
    figure(C, 250, 590, 460, f=1, mode='paper', stride=0.08, garment='tunic', cloak=0.45, beard=True, hair='short',
           arm_f=(15, 25), arm_b=(-10, 10), held='crook', light=L, seed=61, tone=0.35, sp=10)
    figure(C, 520, 590, 430, f=-1, mode='paper', stride=0.04, garment='robe', hair='hood', beard=False,
           arm_f=(30, 40), arm_b=(-5, 10), light=L, seed=62, tone=0.5, sp=10)
    C.layer(3)
    figure(C, 390, 595, 250, f=1, mode='ink', stride=0.1, garment='tunic', hair='short', beard=False, arm_f=(20, 30), arm_b=(-20, 10),
           light=L, seed=63, rim=1.0)
    grass(C, 0, 800, 596, 26, 40, seed=5, w=4)
    _frame(C)
    C.wash([ell(520, 420, 80, 160)], 'lapis', 0.22)
    C.wash([ell(250, 420, 80, 160)], 'verdigris', 0.2)
    return C


def legacy():
    C = Cut(W, H, 'Наследие', 'Ксилография: венец на подушке с кистями, за ним круглый щит и сияние.', seed=107)
    C.ink([rect(-5, -5, W + 10, H + 10)])
    glory(C, 400, 260, 60, 560, n=44, w=0.5)
    C.layer(1)
    shield_disc(C, (400, 250), 190, 190, style='boards', tone=0.35, light=L, mode='paper', seed=3, sp=13)
    C.layer(2)
    cush = smooth([(180, 470), (230, 400), (400, 385), (570, 400), (620, 470), (570, 520), (400, 530), (230, 520)], True, 4)
    C.contour(cush, 4, 9, L); C.paper([cush])
    C.screen([cush], lambda x, y: 0.15 + 0.6 * sstep(420, 530, y), ('ang', 0), 12)
    for x in (180, 620):
        C.line([(x, 470), (x + (-20 if x < 400 else 20), 540)], 8, 4)
    crown = [(270, 420), (270, 300), (300, 330), (335, 260), (370, 320), (400, 240), (430, 320), (465, 260), (500, 330), (530, 300), (530, 420)]
    C.contour(crown, 5, 10, L); C.paper([crown])
    C.screen([crown], lambda x, y: 0.15 + 0.5 * clamp((x - 270) / 260), ('ang', 90), 10)
    C.line([(270, 395), (530, 395)], 12, 12)
    for x in (305, 360, 440, 495):
        C.paper([ell(x, 395, 9, 6)])
    for x, y in ((335, 258), (400, 238), (465, 258), (300, 328), (500, 328)):
        C.contour(ell(x, y, 12, 12), 3, 5, L); C.paper([ell(x, y, 12, 12)])
    _frame(C)
    C.wash([crown], 'gold', 0.55)
    C.wash([cush], 'vermilion', 0.3)
    return C


def omen():
    C = Cut(W, H, 'Знамение', 'Ксилография: ночью над скалой летит хвостатая звезда, под ней кружат вороны.', seed=108)
    C.ink([rect(-5, -5, W + 10, H + 10)])
    r = C.rnd
    C.dots([(r.uniform(30, 770), r.uniform(30, 380)) for _ in range(46)], 2.4, 'p')
    # хвост звезды: пучок белых лучей к верхнему левому углу
    hx, hy = 560, 170
    for k in range(9):
        a = math.radians(205 + (k - 4) * 3.2)
        Ln = 560 - abs(k - 4) * 60
        C.line([(hx, hy), (hx + math.cos(a) * Ln, hy + math.sin(a) * Ln)], 12 - abs(k - 4) * 2, 0.6, 'p')
    C.paper([ell(hx, hy, 26, 26)])
    for k in range(12):
        a = math.radians(k * 30)
        C.line([(hx + math.cos(a) * 32, hy + math.sin(a) * 32), (hx + math.cos(a) * (50 if k % 2 else 64), hy + math.sin(a) * (50 if k % 2 else 64))], 5, 0.5, 'p')
    C.layer(1)
    rock = smooth([(-10, 610), (-10, 430), (120, 380), (220, 400), (300, 330), (380, 350), (470, 440), (600, 470), (810, 460), (810, 610)], True, 3)
    C.paper([rock])
    crag(C, rock, light=(0.6, -0.8), sp=12, base=0.35, dark=0.95, seed=4)
    C.layer(3)
    for x, y, s in ((330, 440, 56), (420, 480, 44), (240, 470, 40)):
        raven(C, x, y, s, 1)
    _frame(C)
    C.wash([ell(hx, hy, 120, 90)], 'orpiment', 0.4)
    C.wash([rect(0, 0, W, 400)], 'lapis', 0.18)
    return C
