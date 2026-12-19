import os, sys, json
# УСТАРЕЛО: используется только build.py (см. _build/README.md); пути — временные каталоги первой сборки.
sys.path.insert(0, '/tmp/claude-0/s/824993430776/scratchpad/dsbuild')
OUT = '/tmp/claude-0/s/824993430776/scratchpad/ds/project/components'
MAP = open('/tmp/claude-0/s/824993430776/scratchpad/dsbuild/bi_map.txt').read()
I = lambda n, cls="": f'<i class="mk-i mk-i--{n}{(" " + cls) if cls else ""}" aria-hidden="true"></i>'

SHIELD = "M4 4h56v30c0 20-13 32-28 38C17 66 4 54 4 34Z"
_uid = [0]
def arms(field, div=None, tinct2=None, charge=None, ctinct=None, size=64, cy=34):
    _uid[0] += 1; cid = f"s{_uid[0]}"
    parts = [f'<clipPath id="{cid}"><path d="{SHIELD}"/></clipPath>', f'<g clip-path="url(#{cid})"><rect class="{field}" width="64" height="76"/>']
    if div == "pale": parts.append(f'<rect class="{tinct2}" x="32" width="32" height="76"/>')
    if div == "fess": parts.append(f'<rect class="{tinct2}" y="26" width="64" height="16"/>')
    if div == "bend": parts.append(f'<path class="{tinct2}" d="M-4 6 8-4 68 62 56 72Z"/>')
    if div == "cross": parts.append(f'<rect class="{tinct2}" x="26" width="12" height="76"/><rect class="{tinct2}" y="22" width="64" height="12"/>')
    if div == "chevron": parts.append(f'<path class="{tinct2}" d="M-2 52 32 22l34 30v14L32 36-2 66Z"/>')
    if div == "chief": parts.append(f'<rect class="{tinct2}" width="64" height="20"/>')
    if charge == "roundel": parts.append(f'<circle class="{ctinct}" cx="32" cy="{cy}" r="8"/>')
    if charge == "mullet": parts.append(f'<path class="{ctinct}" transform="translate(0 {cy - 34})" d="M32 22l3.3 9.6h10.1l-8.2 6 3.1 9.7-8.3-6-8.3 6 3.1-9.7-8.2-6h10.1Z"/>')
    if charge == "lozenges": parts += [f'<path class="{ctinct}" d="M{x} {y-7}l5 7-5 7-5-7Z"/>' for x, y in ((18, 10), (32, 10), (46, 10))]
    parts.append('<path class="shade" d="M4 4h56v8H4Z"/></g>')
    parts.append(f'<path class="rim" d="{SHIELD}"/>')
    return f'<svg class="mk-arms" viewBox="0 0 64 76" style="width:{size}px;height:{size*76/64:.0f}px" role="img">{"".join(parts)}</svg>'

def gonfanon(t1, t2, size=64):
    return (f'<svg class="mk-arms" viewBox="0 0 64 76" style="width:{size}px;height:{size*76/64:.0f}px" role="img">'
            f'<rect class="sable" x="6" y="2" width="3" height="72"/><path class="{t1}" d="M9 6h50v34l-6 14-6-12-7 14-6-14-7 14-6-14-6 12-6-14Z"/>'
            f'<path class="{t2}" d="M9 18h50v8H9Z"/><path class="rim" d="M9 6h50v34l-6 14-6-12-7 14-6-14-7 14-6-14-6 12-6-14Z"/></svg>')

def portrait(mono, rank="count", size="", culture="--realm-wessex", candle=None, states=(), arms_svg="", dead=False):
    cls = f"mk-portrait mk-portrait--{rank}" + (f" mk-portrait--{size}" if size else "") + (" is-dead" if dead else "")
    st = "".join(f'<span class="mk-portrait__state" title="{t}">{I(n, "mk-i--16")}</span>' for n, t in states)
    c = f'<span class="mk-portrait__candle" data-level="{candle}" title="Разлад">{I("candle-discord", "mk-i--20")}</span>' if candle is not None else ""
    a = f'<span class="mk-portrait__arms">{arms_svg}</span>' if arms_svg else ""
    return (f'<div class="{cls}"><div class="mk-portrait__frame" style="--_culture: var({culture})"><span class="mk-portrait__mono">{mono}</span></div>'
            f'{"<div class=mk-portrait__states>" + st + "</div>" if st else ""}{c}{a}</div>')

LETTER = {"tiding": "В", "deed": "Д", "plot": "К", "council": "С", "martial": "Р", "people": "Л", "legacy": "Н", "omen": "З"}
def card(kind, rarity, title, rules, source, seals=0, price=None, target="character", term="4", lg=False, chron=False, cls="", style=""):
    s = "".join(I("seal") for _ in range(seals))
    p = f'<span class="mk-card__price{" is-short" if price and price.startswith("!") else ""}">{I("gold")}{price.lstrip("!")}</span>' if price else ""
    t = f'<span class="mk-card__term">{I("hourglass")}{term}</span>' if term else '<span class="mk-card__term">∞</span>'
    return (f'<article class="mk-card mk-card--{kind} mk-card--{rarity}{" mk-card--lg" if lg else ""}{(" " + cls) if cls else ""}"{f" style={chr(34)}{style}{chr(34)}" if style else ""} aria-label="Карта. {title}">'
            f'<header class="mk-card__head"><span class="mk-card__emblem">{I("emblem-" + kind)}<b>{LETTER[kind]}</b></span>'
            f'<span class="mk-card__cost"><span class="mk-card__seals">{s}</span>{p}</span></header>'
            f'<h3 class="mk-card__title">{title}</h3>'
            f'<div class="mk-card__art">{I("emblem-" + kind)}<span class="mk-card__target">{I("target-" + target)}</span>{"<span class=mk-card__chronicle>ЛЕТОПИСЬ</span>" if chron else ""}<span class="mk-card__term-badge">{I("hourglass") + term if term else "∞"}</span></div>'
            f'<p class="mk-card__rules">{rules}</p><footer class="mk-card__foot"><span>{source}</span>{t}</footer></article>')

def mapsvg(vb="0 0 760 885", realms=()):
    """Гравюрная карта: море с волнами, суша-пергамент, акварельные пятна держав вокруг столиц (без выдуманных границ)."""
    _uid[0] += 1; u = _uid[0]
    x0, y0, w, h = [float(v) for v in vb.split()]
    grads = "".join(f'<radialGradient id="rg{u}_{i}"><stop offset="0" style="stop-color:var(--{c});stop-opacity:.55"/><stop offset=".6" style="stop-color:var(--{c});stop-opacity:.32"/><stop offset="1" style="stop-color:var(--{c});stop-opacity:0"/></radialGradient>' for i, (cx, cy, r, c) in enumerate(realms))
    blobs = "".join(f'<circle cx="{cx}" cy="{cy}" r="{r}" fill="url(#rg{u}_{i})"/>' for i, (cx, cy, r, c) in enumerate(realms))
    return (f'<svg class="mk-map__land" viewBox="{vb}" preserveAspectRatio="xMidYMid slice" aria-hidden="true"><defs>'
            f'<pattern id="wv{u}" width="14" height="7" patternUnits="userSpaceOnUse"><path d="M0 4c2.3-2 4.7-2 7 0s4.7 2 7 0" fill="none" style="stroke:var(--ink-muted)" stroke-width=".5" opacity=".35"/></pattern>'
            f'<clipPath id="ld{u}"><path d="{MAP}"/></clipPath>{grads}</defs>'
            f'<rect x="{x0}" y="{y0}" width="{w}" height="{h}" style="fill:var(--map-sea)"/><rect x="{x0}" y="{y0}" width="{w}" height="{h}" fill="url(#wv{u})"/>'
            f'<path d="{MAP}" style="fill:none;stroke:var(--map-land);stroke-width:7;opacity:.55"/>'
            f'<path class="land" d="{MAP}"/><g clip-path="url(#ld{u})">{blobs}</g><path d="{MAP}" style="fill:none;stroke:var(--ink);stroke-width:1.2;stroke-linejoin:round"/></svg>')

C = {}
def comp(name, group, height, body, readme, script="", width=None, page=False):
    C[name] = dict(group=group, height=height, body=body, readme=readme, script=script, width=width, page=page)
