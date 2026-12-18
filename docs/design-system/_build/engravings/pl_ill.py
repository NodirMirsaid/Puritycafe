"""Хворь правителя: ночь в покое, король на ложе, у изголовья свеча,
священник молится, королева у ног ложа. Шапка системной Вести «Недуг»."""
import math, random
from woodcut import Cut, smooth, ell, rect, sstep, clamp, lerp
from woodcut_kit import figure, glory, block_frame

def plate():
    C = Cut(1600, 900, 'Хворь правителя',
            'Ксилография: ночной покой; король лежит на резном ложе под тяжёлым покрывалом, у изголовья горит свеча; священник на коленях молится, королева стоит у ног ложа; в оконце — серп луны.', seed=870)
    CAND = (470, 330)
    def lit(x, y):
        return clamp(1 - math.hypot(x - CAND[0], (y - CAND[1]) * 0.9) / 950) ** 1.4
    C.ink([rect(-5, -5, 1610, 910)])
    C.screen([rect(0, 0, 1600, 900)], lambda x, y: 0.03 + 0.62 * lit(x, y), ('ang', 90), 12, col='p', wob=0.9)
    # оконце с луной
    win = [(1300, 300), (1300, 180)] + ell(1350, 180, 50, 50, a0=180, a1=360, n=12) + [(1400, 300)]
    C.contour(win, 6, 10, (0, -1), 'p')
    C.ink([win])
    C.paper([ell(1365, 200, 26, 26)]); C.ink([ell(1378, 192, 22, 22)])
    C.dots([(1325, 240), (1380, 270), (1340, 165)], 3, 'p')
    C.line([(1300, 240), (1400, 240)], 6, 6, 'p'); C.line([(1350, 130), (1350, 300)], 6, 6, 'p')
    # свеча на высоком подсвечнике и сияние
    C.layer(1)
    glory(C, CAND[0], CAND[1] - 30, 50, 230, n=28, w=0.3)
    C.line([(CAND[0], 760), (CAND[0], CAND[1] + 60)], 16, 11)
    C.line([(CAND[0] - 60, 770), (CAND[0], 740), (CAND[0] + 60, 770)], 12, 12)
    C.line([(CAND[0] - 34, CAND[1] + 62), (CAND[0] + 34, CAND[1] + 62)], 10, 10)
    C.contour(rect(CAND[0] - 12, CAND[1] - 10, 24, 70), 3, 4)
    C.paper([rect(CAND[0] - 12, CAND[1] - 10, 24, 70)])
    fl = smooth([(CAND[0] - 12, CAND[1] - 12), (CAND[0] - 9, CAND[1] - 40), (CAND[0], CAND[1] - 80), (CAND[0] + 9, CAND[1] - 40), (CAND[0] + 12, CAND[1] - 12)], True, 4)
    C.paper([fl])
    C.ink([ell(CAND[0], CAND[1] - 26, 4, 12)])
    # ложе: резные столбы, изголовье, тяжёлое покрывало
    C.layer(2)
    L = (-0.9, -0.4)
    frame = [(560, 760), (560, 560), (1420, 600), (1420, 760)]
    C.contour(frame, 3, 6, L); C.paper([frame])
    C.screen([frame], lambda x, y: 0.4 + 0.5 * (1 - lit(x, y)), ('ang', 90), 9)
    for k in range(6):
        C.contour(ell(640 + k * 140, 690, 34, 34), 4, 4, L)
    head_post = [(540, 770), (540, 420), (600, 420), (600, 770)]
    foot_post = [(1400, 770), (1400, 500), (1450, 500), (1450, 770)]
    for pst in (head_post, foot_post):
        C.contour(pst, 3, 6, L); C.paper([pst]); C.screen([pst], lambda x, y: 0.3 + 0.6 * (1 - lit(x, y)), ('ang', 90), 7)
    for px, py in ((570, 420), (1425, 500)):
        C.paper([ell(px, py - 22, 34, 26)]); C.contour(ell(px, py - 22, 34, 26), 3, 5, L)
    # подушка и голова (лежит на спине, лицом вверх)
    pil = smooth([(600, 565), (606, 505), (700, 492), (760, 520), (740, 570)], True, 4)
    C.contour(pil, 2, 4, L); C.paper([pil]); C.screen([pil], lambda x, y: 0.3 * sstep(505, 570, y), ('ang', 0), 6)
    C.ink([smooth([(630, 505), (650, 470), (700, 455), (700, 500), (660, 520)], True, 3)])          # волосы
    face = smooth([(680, 500), (690, 462), (730, 452), (760, 470), (768, 500), (740, 512)], True, 4)
    C.contour(face, 3, 5, L); C.paper([face])
    C.ink([[(722, 455), (734, 426), (744, 456)]])                                                  # нос вверх
    C.line([(700, 470), (716, 466)], 4, 2)                                                         # сомкнутое веко
    C.ink([smooth([(748, 462), (790, 452), (812, 470), (790, 492), (760, 500)], True, 3)])         # борода
    # покрывало: горб тела и свес через край ложа складками
    top = smooth([(740, 520), (820, 498), (980, 505), (1120, 520), (1260, 540), (1410, 560)], False, 6)
    cover = top + [(1425, 700), (1300, 712), (1150, 700), (1000, 714), (850, 700), (740, 708), (735, 560)]
    C.contour(cover, 3, 7, L); C.paper([cover])
    C.screen([cover], lambda x, y: 0.12 + 0.75 * sstep(540, 705, y) + 0.25 * (1 - lit(x, y)), ('ang', 90), 9)
    C.line(top, 6, 6, 'p')
    for k in range(6):
        x = 800 + k * 110
        C.line([(x, 560), (x + 10, 705)], 2, 6)
    # корона на ларце у изголовья
    chest = [(380, 770), (380, 690), (540, 690), (540, 770)]
    C.contour(chest, 3, 5, L); C.paper([chest]); C.screen([chest], lambda x, y: 0.5, ('ang', 90), 7)
    crown = [(410, 690), (410, 655), (425, 640), (440, 655), (460, 630), (480, 655), (495, 640), (510, 655), (510, 690)]
    C.contour(crown, 2, 3, L); C.paper([crown]); C.line([(410, 676), (510, 676)], 6, 6)
    # пол
    C.paper([rect(0, 770, 1600, 130)])
    C.screen([rect(0, 770, 1600, 130)], lambda x, y: 0.4 + 0.55 * (1 - lit(x, y)), ('ang', 0), 9)
    # священник на коленях у ложа, королева у ног
    C.layer(3)
    figure(C, 860, 890, 400, f=-1, mode='paper', kneel=True, garment='habit', hair='tonsure', beard=False, arm_f=(85, 70), arm_b=(75, 75),
           light=(-0.9, -0.3), seed=4, tone=0.3, sp=7)
    figure(C, 1290, 860, 520, f=-1, mode='ink', stride=0.05, garment='robe', hair='hood', beard=False, cloak=0.15, arm_f=(60, 80), arm_b=(55, 85),
           light=(-0.9, -0.3), seed=6, rim=1.0)
    block_frame(C)
    C.wash([ell(CAND[0], CAND[1], 380, 300)], 'orpiment', 0.3)
    C.wash([cover], 'folium', 0.25)
    C.wash([win], 'lapis', 0.35)
    return C
