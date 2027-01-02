"""Original icon set for Medieval Kingdoms (24x24, single ink, fill-based)."""
import math

def scallop(cx, cy, r, bumps, depth, inner=None):
    pts = []
    n = bumps * 8
    for i in range(n + 1):
        a = 2 * math.pi * i / n - math.pi / 2
        rr = r + depth * math.cos(bumps * a)
        pts.append((cx + rr * math.cos(a), cy + rr * math.sin(a)))
    return "M" + "L".join(f"{x:.2f} {y:.2f}" for x, y in pts) + "Z"

def star(cx, cy, ro, ri, n, rot=-90):
    pts = []
    for i in range(2 * n):
        r = ro if i % 2 == 0 else ri
        a = math.radians(rot + 180 * i / n)
        pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    return "M" + "L".join(f"{x:.2f} {y:.2f}" for x, y in pts) + "Z"

def oak_leaf():
    right, left = [], []
    N = 60
    for i in range(N + 1):
        t = i / N
        y = 2.5 + 16.5 * t
        w = 6.6 * (math.sin(math.pi * t) ** 0.7) * (0.55 + 0.45 * abs(math.sin(3.5 * math.pi * t)))
        right.append((12 + w, y)); left.append((12 - w, y))
    pts = right + left[::-1]
    leaf = "M" + "L".join(f"{x:.2f} {y:.2f}" for x, y in pts) + "Z"
    return f'<path d="{leaf}"/><path d="M11.2 17h1.6v5.2h-1.6z"/>'

def laurel():
    out = []
    R_X, R_Y, CY = 7.6, 9.6, 11.4
    P = lambda side, ph: (12 + side * R_X * math.sin(ph), CY + R_Y * math.cos(ph))
    for side in (-1, 1):
        stem = [P(side, 0.12 + (2.05 - 0.12) * i / 24) for i in range(25)]
        out.append('<path d="M' + 'L'.join(f"{x:.2f} {y:.2f}" for x, y in stem) + '" fill="none" stroke="#000" stroke-width="1.2"/>')
        for ph in [0.62, 0.95, 1.28, 1.61, 1.94, 2.2]:
            x, y = P(side, ph)
            tx, ty = side * R_X * math.cos(ph), -R_Y * math.sin(ph)
            ang = math.degrees(math.atan2(ty, tx))
            n = math.hypot(tx, ty); nx, ny = -ty / n, tx / n
            pairs = ((1, 32), (-1, -32)) if ph < 2.1 else ((0, 0),)
            for o, tilt in pairs:
                d = 1.35
                px, py = x + o * d * nx, y + o * d * ny
                a = ang - 90 + tilt
                lx, ly = px + 0.9 * math.cos(math.radians(ang)), py + 0.9 * math.sin(math.radians(ang))
                out.append(f'<ellipse cx="{lx:.2f}" cy="{ly:.2f}" rx="0.95" ry="2.05" transform="rotate({a:.1f} {lx:.2f} {ly:.2f})"/>')
    return "".join(out)

def swords():
    g = ('<path d="M11 1h2v14.2h-2zM12 -.4 13 1h-2Z"/><rect x="7.8" y="15" width="8.4" height="1.9" rx=".7"/>'
         '<rect x="11.2" y="16.9" width="1.6" height="3.6"/><circle cx="12" cy="21.6" r="1.5"/>')
    return f'<g transform="rotate(38 12 12)">{g}</g><g transform="rotate(-38 12 12)">{g}</g>'

SEAL = scallop(12, 12, 9.2, 9, 0.9)
ICONS = {
  # currencies
  "gold":     ('<path fill-rule="evenodd" d="M12 2.5a9.5 9.5 0 1 0 0 19 9.5 9.5 0 0 0 0-19Zm0 2a7.5 7.5 0 1 1 0 15 7.5 7.5 0 0 1 0-15Z"/>'
               '<path fill-rule="evenodd" d="M12 6.4a5.6 5.6 0 1 0 0 11.2 5.6 5.6 0 0 0 0-11.2Zm-.9 2.4h1.8v2.3h2.3v1.8h-2.3v2.3h-1.8v-2.3H8.8v-1.8h2.3Z"/>',
               "Золото: монета с крестом, как пенни XI века"),
  "prestige": ('<path d="M3 8.2l4.2 3.6L12 4.6l4.8 7.2L21 8.2 19.2 18H4.8Z"/><circle cx="3" cy="7" r="1.4"/><circle cx="12" cy="3.4" r="1.4"/><circle cx="21" cy="7" r="1.4"/><path d="M4.8 19.4h14.4V21H4.8z"/>',
               "Престиж: корона с тремя зубцами"),
  "piety":    ('<path d="M12 1.8c2 2.4 2.9 4 2.9 5.4a2.9 2.9 0 0 1-5.8 0c0-1.4.9-3 2.9-5.4Z"/><path d="M9.6 11.2h4.8V20H9.6z"/><path d="M6.6 20h10.8v1.8H6.6z"/>',
               "Благочестие: свеча (символ веры подставляется по вере)"),
  "renown":   (laurel(), "Слава рода: лавровый венок"),
  "seal":     (f'<path fill-rule="evenodd" d="{SEAL} {star(12,12,4.6,2.0,5)}"/>', "Печать: восковая печать со звездой"),
  "hourglass":('<path d="M5.5 2.5h13v2h-1.3c0 3.2-1.9 5-3.7 7.5 1.8 2.5 3.7 4.3 3.7 7.5h1.3v2h-13v-2h1.3c0-3.2 1.9-5 3.7-7.5C8.7 9.5 6.8 7.7 6.8 4.5H5.5Z"/>',
               "Срок карты: песочные часы"),
  "candle-discord": ('<path fill-rule="evenodd" d="M12 1.5c2.4 2.7 3.4 4.6 3.4 6.2a3.4 3.4 0 0 1-6.8 0c0-1.6 1-3.5 3.4-6.2Zm0 4.1c-.9 1-1.3 1.8-1.3 2.4a1.3 1.3 0 0 0 2.6 0c0-.6-.4-1.4-1.3-2.4Z"/><path d="M9.8 12.4h4.4v9.1H9.8z"/>',
               "Разлад: свеча у портрета правителя"),
  # card emblems
  "emblem-tiding":  (f'<path fill-rule="evenodd" d="{SEAL} M10.6 7.5h2.8v9h-2.8Z"/>', "Весть: печать"),
  "emblem-deed":    (oak_leaf(), "Деяние: дубовый лист"),
  "emblem-plot":    ('<path fill-rule="evenodd" d="M2.2 9.4c0-1.9 1.7-2.8 3.9-2.8 2.8 0 4.2 1.4 5.9 1.4s3.1-1.4 5.9-1.4c2.2 0 3.9.9 3.9 2.8 0 3.9-2.4 7.4-5.6 7.4-2.2 0-3.1-1.7-4.2-1.7s-2 1.7-4.2 1.7c-3.2 0-5.6-3.5-5.6-7.4Zm3.6 1.2c1-1.1 2.9-1.1 3.9.1-1 1.2-2.9 1.2-3.9-.1Zm12.4 0c-1-1.1-2.9-1.1-3.9.1 1 1.2 2.9 1.2 3.9-.1Z"/>',
                     "Козни: полумаска"),
  "emblem-council": ('<path fill-rule="evenodd" d="M7.5 2.5a4.8 4.8 0 1 0 0 9.6 4.8 4.8 0 0 0 0-9.6Zm0 2.3a2.5 2.5 0 1 1 0 5 2.5 2.5 0 0 1 0-5Z"/><path d="M10.5 10.6l1.6-1.6 9.3 9.3-1.6 1.6-1.2-1.2-1.7 1.7-1.5-1.5 1.7-1.7-1.1-1.1-1.7 1.7-1.5-1.5 1.7-1.7Z"/>',
                     "Совет: ключ"),
  "emblem-martial": ('<path fill-rule="evenodd" d="M3.5 3.5h17v7.4c0 5.4-3.8 9-8.5 10.6-4.7-1.6-8.5-5.2-8.5-10.6Zm2 2v5.4c0 4.1 2.8 7 6.5 8.5 3.7-1.5 6.5-4.4 6.5-8.5V5.5Z"/><path d="M6.6 12.6 12 8.4l5.4 4.2v2.4L12 10.8l-5.4 4.2Z"/>',
                     "Ратный приём: щит со стропилом"),
  "emblem-people":  ('<path fill-rule="evenodd" d="M12 1.8c4.2 0 7.3 4.5 7.3 10.2S16.2 22.2 12 22.2 4.7 17.7 4.7 12 7.8 1.8 12 1.8Zm0 2c-3 0-5.3 3.7-5.3 8.2s2.3 8.2 5.3 8.2 5.3-3.7 5.3-8.2S15 3.8 12 3.8Z"/><circle cx="12" cy="9.6" r="2.6"/><path d="M7.9 18.2c.4-3 2-4.8 4.1-4.8s3.7 1.8 4.1 4.8c-1.1 1-2.5 1.6-4.1 1.6s-3-.6-4.1-1.6Z"/>',
                     "Люди: овальный медальон с бюстом"),
  "emblem-legacy":  ('<path fill-rule="evenodd" d="M4 5.5h16v6c0 5.3-3.6 8.8-8 10.4-4.4-1.6-8-5.1-8-10.4Zm0 3.3v1.7h16V8.8Z"/><path d="M7 1.6h2v2.6H7zM11 1.2h2v3h-2zM15 1.6h2v2.6h-2z"/>',
                     "Наследие: родовой щит под венцом"),
  "emblem-omen":    (f'<path d="{star(15.5,8.5,5.6,2.1,8,-90)}"/><path d="M2.5 21.5 11 13l1 1-8.5 8.5ZM2 17.2 9.6 11.6l.8 1.1-7.6 5.6ZM6.8 22l5.6-7.6 1.1.8L7.9 22.8Z"/>',
                     "Знамение: хвостатая звезда"),
  # targets
  "target-county":  ('<path d="M5.5 21.5v-12L4 8.4V3.5h3v2h2v-2h6v2h2v-2h3v4.9l-1.5 1.1v12h-5v-4.6a1.5 1.5 0 0 0-3 0v4.6Z"/>', "Цель: графство (башня)"),
  "target-army":    ('<path d="M4.5 2h1.8v20.5H4.5Z"/><path d="M6.3 3.5H20l-3.4 4.3L20 12H6.3Z"/>', "Цель: армия (знамя)"),
  "target-character": ('<circle cx="12" cy="7.5" r="4.2"/><path d="M3.8 21.5c.6-5 3.9-8 8.2-8s7.6 3 8.2 8Z"/>', "Цель: персонаж"),
  "war":            (swords(), "Война: скрещённые мечи"),
  # system
  "menu":   ('<path d="M3.5 6h17v2h-17zM3.5 11h17v2h-17zM3.5 16h17v2h-17z"/>', "Меню"),
  "close":  ('<path d="m5.6 4.2 6.4 6.4 6.4-6.4 1.4 1.4-6.4 6.4 6.4 6.4-1.4 1.4-6.4-6.4-6.4 6.4-1.4-1.4 6.4-6.4-6.4-6.4Z"/>', "Закрыть"),
  "back":   ('<path d="M15.6 3.6 17 5l-7 7 7 7-1.4 1.4L7.2 12Z"/>', "Назад"),
  "collapse": ('<path d="M3.6 8.4 5 7l7 7 7-7 1.4 1.4-8.4 8.4Z"/>', "Свернуть"),
  "pause":  ('<path d="M6.5 4.5h4v15h-4zM13.5 4.5h4v15h-4z"/>', "Пауза"),
  "play":   ('<path d="M7 4.2 19.5 12 7 19.8Z"/>', "Скорость"),
  "skip":   ('<path d="M3.5 4.5 12 12l-8.5 7.5ZM12 4.5l8.5 7.5-8.5 7.5Z"/>', "До развилки"),
  "info":   ('<path fill-rule="evenodd" d="M12 2.5a9.5 9.5 0 1 0 0 19 9.5 9.5 0 0 0 0-19Zm-1.1 7.8h2.2V17h-2.2Zm1.1-4a1.4 1.4 0 1 1 0 2.8 1.4 1.4 0 0 1 0-2.8Z"/>', "Сведения"),
  "warning":('<path fill-rule="evenodd" d="M12 2.5 22.5 20.5h-21Zm-1.1 6.3v6h2.2v-6Zm1.1 7.6a1.3 1.3 0 1 0 0 2.6 1.3 1.3 0 0 0 0-2.6Z"/>', "Важно"),
  "up":     ('<path d="M12 5 20 18H4Z"/>', "Рост"),
  "down":   ('<path d="M12 19 4 6h16Z"/>', "Падение"),
  "check":  ('<path d="M9.3 17.6 3.6 11.9 5 10.5l4.3 4.3 9.7-9.7 1.4 1.4Z"/>', "Условие выполнено"),
  "cross":  ('<path d="m6 4.6 6 6 6-6 1.4 1.4-6 6 6 6-1.4 1.4-6-6-6 6L4.6 18l6-6-6-6Z"/>', "Условие не выполнено"),
  "lock":   ('<path d="M8.2 10.5V7.6a3.8 3.8 0 0 1 7.6 0v2.9" fill="none" stroke="#000" stroke-width="2.2"/><rect x="5.5" y="10" width="13" height="11.5" rx="1.5"/>', "Недоступно"),
  "quill":  ('<path d="M21 2.8C13.6 3.4 8.4 8.6 6.9 15.2L5.3 21.4l1.5-.5C8.3 16.3 11.4 12.6 15.6 10.6c-2.7.2-4.8 1.4-6.4 3.1C10.9 9 15.4 5.1 21 2.8Z"/>', "Перо (загрузка)"),
  "map":    ('<path fill-rule="evenodd" d="M2.5 5.2 8.8 3l6.4 2.2L21.5 3v15.8L15.2 21l-6.4-2.2-6.3 2.2Zm7.3.2v11.5l4.4 1.6V7Z"/>', "Режимы карты"),
}

def svg(name, ink="#000"):
    body, _ = ICONS[name]
    body = body.replace('stroke="#000"', f'stroke="{ink}"')
    return f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" fill="{ink}">{body}</svg>'
