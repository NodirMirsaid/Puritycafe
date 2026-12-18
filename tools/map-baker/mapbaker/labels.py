"""Шаг B8: якоря подписей — держав (по дуге вдоль главной оси), графств (в «полюсе недоступности»),
рек (вдоль русла у точки label_at), лесов и регионов (по дуге), морей. Плюс русская передача форм эпохи
по правилам 12 §3.6.3, если в контенте нет готовой `ru_period` (такие подписи помечаются auto: true).
"""
from __future__ import annotations

import math
import re
import unicodedata

import numpy as np
from scipy import ndimage
from shapely.geometry import Point

from .hydro import chaikin

# ------------------------------------------------------------------ транслитерация (12 §3.6.3)

_VOW = set("aeiouyæ")
_TRADITION = {
    "Cent": "Кент", "Temese": "Темза", "Sæfern": "Северн", "Lundenwic": "Лунденвик",
}
# Бриттские (валлийские, корнские) имена не передаются по правилам древнеанглийского: передача — по таблице
# графств 12 §5.2 (Gwynedd → Гвинед, Brycheiniog → Брихейниог и т. д.), иначе выходило «Брикхеиниог»,
# а часть имён оставалась латиницей.
BRYTHONIC = {
    "Gwynedd": "Гвинед", "Powys": "Поуис", "Seisyllwg": "Сейсиллуг", "Dyfed": "Дивед",
    "Brycheiniog": "Брихейниог", "Glywysing": "Глиуисинг", "Gwent": "Гвент", "Cerniu": "Керниу",
}


def translit_period(text: str) -> str:
    """Форма эпохи → русская передача: бриттские имена — по таблице, остальные — по правилам для древнеанглийского."""
    if text in BRYTHONIC:
        return BRYTHONIC[text]
    return translit_ang(text)


def _strip_marks(s: str) -> str:
    out = []
    for ch in unicodedata.normalize("NFD", s):
        if unicodedata.category(ch) == "Mn":
            continue
        out.append(ch)
    return unicodedata.normalize("NFC", "".join(out))


def translit_ang(text: str) -> str:
    """Древнеанглийская форма → русская передача (12 §3.6.3). Детерминированно, без словаря, кроме традиции."""
    if text in _TRADITION:
        return _TRADITION[text]
    words = re.split(r"(\s+|-)", text)
    res = []
    for w in words:
        if not w or w.isspace() or w == "-":
            res.append(w)
            continue
        res.append(_translit_word(w))
    return "".join(res)


def _translit_word(w: str) -> str:
    cap = w[:1].isupper()
    s = _strip_marks(w.lower()).replace("ǣ", "æ")
    s = s.replace("ð", "þ")
    out = []
    i = 0
    n = len(s)
    while i < n:
        ch = s[i]
        nxt = s[i + 1] if i + 1 < n else ""
        prv = s[i - 1] if i > 0 else ""
        three = s[i:i + 7]
        if three.startswith("ceaster") or three.startswith("cester"):
            out.append("честер")
            i += 7 if three.startswith("ceaster") else 6
            continue
        if ch == "s" and nxt == "c":
            out.append("ш")
            i += 2
            continue
        if ch == "c" and nxt == "g":
            out.append("дж")
            i += 2
            continue
        if ch == "h" and nxt == "w":
            out.append("хв")
            i += 2
            continue
        if ch == "þ":
            out.append("д" if (prv in _VOW and nxt in _VOW) else "т")
            i += 1
            continue
        if ch == "f":
            out.append("в" if (prv in _VOW and nxt in _VOW) or (prv in _VOW and nxt in "nl") else "ф")
            i += 1
            continue
        if ch == "e" and i == 0:
            out.append("э")
            i += 1
            continue
        if ch == "æ":
            out.append("э")
            i += 1
            continue
        m = {"a": "а", "b": "б", "c": "к", "d": "д", "e": "е", "g": "г", "h": "х", "i": "и", "k": "к", "l": "л",
             "m": "м", "n": "н", "o": "о", "p": "п", "r": "р", "s": "с", "t": "т", "u": "у", "w": "в", "x": "кс",
             "y": "и", "z": "з", "v": "в", "j": "й", "q": "к"}.get(ch, ch)
        out.append(m)
        i += 1
    r = "".join(out)
    return r[:1].upper() + r[1:] if cap else r


# ------------------------------------------------------------------ геометрия подписей


def principal_arc(geom, frac=0.62, bend=0.06, n=24):
    """Дуга вдоль главной оси полигона через его «центр тяжести внутренности»; v растёт вниз."""
    if geom.is_empty:
        return None
    pts = np.array(geom.exterior.coords) if hasattr(geom, "exterior") else np.vstack([np.array(p.exterior.coords) for p in geom.geoms])
    c = np.array(interior_center(geom))
    X = pts - pts.mean(axis=0)
    cov = X.T @ X / max(1, len(X))
    w, V = np.linalg.eigh(cov)
    d = V[:, np.argmax(w)]
    if d[0] < 0:
        d = -d
    # не круче 35° — подпись должна читаться
    ang = math.atan2(d[1], d[0])
    ang = max(-0.61, min(0.61, ang))
    d = np.array([math.cos(ang), math.sin(ang)])
    proj = X @ d
    L = (proj.max() - proj.min()) * frac
    nrm = np.array([-d[1], d[0]])
    t = np.linspace(-0.5, 0.5, n)
    arc = c[None, :] + np.outer(t * L, d) - np.outer((1 - (2 * t) ** 2) * bend * L, nrm) * np.sign(nrm[1] or 1)
    return arc


def medial_arc(geom, frac=0.55, n=24, res=1.0, max_ang=0.45):
    """Подпись державы «по телу» страны: осевая линия (гребень поля расстояний до края) вдоль главной оси,
    отрезок длиной frac·L вокруг центра масс. Так «УЭССЕКС» ложится от Сомерсета к Суссексу, а не в самой
    широкой точке полуострова (Девон), как дал бы «полюс недоступности»."""
    from PIL import Image, ImageDraw
    minx, miny, maxx, maxy = geom.bounds
    nx, ny = max(4, int((maxx - minx) / res) + 1), max(4, int((maxy - miny) / res) + 1)
    img = Image.new("L", (nx, ny), 0)
    dr = ImageDraw.Draw(img)
    polys = [geom] if geom.geom_type == "Polygon" else list(geom.geoms)
    for p in polys:
        dr.polygon([((x - minx) / res, (y - miny) / res) for x, y in p.exterior.coords], fill=255)
        for h in p.interiors:
            dr.polygon([((x - minx) / res, (y - miny) / res) for x, y in h.coords], fill=0)
    a = np.asarray(img) > 0
    if a.sum() < 20:
        return principal_arc(geom, frac=frac)
    D = ndimage.distance_transform_edt(a) * res
    yy, xx = np.nonzero(a)
    P = np.stack([minx + (xx + 0.5) * res, miny + (yy + 0.5) * res], axis=1)
    w = D[yy, xx] ** 2
    c = (P * w[:, None]).sum(0) / w.sum()
    X = P - c
    cov = (X * w[:, None]).T @ X / w.sum()
    ev, EV = np.linalg.eigh(cov)
    d = EV[:, np.argmax(ev)]
    if d[0] < 0:
        d = -d
    ang = max(-max_ang, min(max_ang, math.atan2(d[1], d[0])))
    d = np.array([math.cos(ang), math.sin(ang)])
    nrm = np.array([-d[1], d[0]])
    t = X @ d
    s = X @ nrm
    t0, t1 = float(t.min()), float(t.max())
    L = t1 - t0
    half = 0.5 * frac * L
    tc = float((t * w).sum() / w.sum())
    lo, hi = max(t0 + 0.05 * L, tc - half), min(t1 - 0.05 * L, tc + half)
    bins = np.linspace(lo, hi, n)
    out = []
    w3 = D[yy, xx] ** 4
    for b in bins:
        m = np.abs(t - b) < max(res * 1.5, L / n)
        if m.sum() == 0:
            out.append(np.nan)
            continue
        out.append(float((s[m] * w3[m]).sum() / w3[m].sum()))
    sv = np.array(out)
    if np.isnan(sv).all():
        return principal_arc(geom, frac=frac)
    idx = np.arange(n)
    sv = np.interp(idx, idx[~np.isnan(sv)], sv[~np.isnan(sv)])
    # плавная дуга: парабола по осевой, наклон хорды не круче max_ang
    tt = (bins - bins.mean()) / max(1e-9, bins.max() - bins.mean())
    c2, c1, c0 = np.polyfit(tt, sv, 2)
    half_len = max(1e-9, bins.max() - bins.mean())
    tot = math.atan2(math.sin(ang) * half_len + c1 * math.cos(ang), math.cos(ang) * half_len - c1 * math.sin(ang))
    if abs(tot) > max_ang:
        # подобрать c1 так, чтобы общий наклон хорды был ровно ±max_ang
        tgt = math.copysign(max_ang, tot)
        c1 = half_len * math.sin(tgt - ang) / math.cos(tgt - ang)
    c2 = max(-0.12 * half_len, min(0.12 * half_len, c2))
    sv = c2 * tt ** 2 + c1 * tt + c0
    return c[None, :] + np.outer(bins, d) + np.outer(sv, nrm)


def interior_center(geom, res=0.5):
    """Точка, наиболее удалённая от края (приближённо, по растру)."""
    minx, miny, maxx, maxy = geom.bounds
    nx = max(4, int((maxx - minx) / res))
    ny = max(4, int((maxy - miny) / res))
    if nx * ny > 2_000_000:
        res *= math.sqrt(nx * ny / 2_000_000)
        nx = max(4, int((maxx - minx) / res))
        ny = max(4, int((maxy - miny) / res))
    from PIL import Image, ImageDraw
    img = Image.new("L", (nx, ny), 0)
    dr = ImageDraw.Draw(img)
    polys = [geom] if geom.geom_type == "Polygon" else list(geom.geoms)
    for p in polys:
        dr.polygon([((x - minx) / res, (y - miny) / res) for x, y in p.exterior.coords], fill=255)
        for h in p.interiors:
            dr.polygon([((x - minx) / res, (y - miny) / res) for x, y in h.coords], fill=0)
    a = np.asarray(img) > 0
    if not a.any():
        c = geom.representative_point()
        return (c.x, c.y)
    d = ndimage.distance_transform_edt(a)
    r, c = np.unravel_index(int(np.argmax(d)), d.shape)
    return (minx + (c + 0.5) * res, miny + (r + 0.5) * res)


def path_along(polyline, at_uv, length_km):
    """Отрезок полилинии длиной length_km вокруг ближайшей к at_uv точки; направление — слева направо."""
    P = np.asarray(polyline, dtype=float)
    seg = np.hypot(*np.diff(P, axis=0).T)
    cum = np.concatenate([[0], np.cumsum(seg)])
    i = int(np.argmin(np.hypot(P[:, 0] - at_uv[0], P[:, 1] - at_uv[1])))
    s0 = max(0.0, cum[i] - length_km / 2)
    s1 = min(cum[-1], s0 + length_km)
    s0 = max(0.0, s1 - length_km)
    ss = np.linspace(s0, s1, 20)
    x = np.interp(ss, cum, P[:, 0])
    y = np.interp(ss, cum, P[:, 1])
    out = np.stack([x, y], axis=1)
    out = chaikin(out, 3)
    # сгладить скользящим средним — подпись не должна «прыгать» по меандрам
    k = 9
    if len(out) > k:
        ker = np.ones(k) / k
        sx = np.convolve(np.pad(out[:, 0], (k // 2, k // 2), mode="edge"), ker, mode="valid")
        sy = np.convolve(np.pad(out[:, 1], (k // 2, k // 2), mode="edge"), ker, mode="valid")
        out = np.stack([sx, sy], axis=1)
    if out[-1, 0] < out[0, 0]:
        out = out[::-1]
    return out, float(np.hypot(P[i, 0] - at_uv[0], P[i, 1] - at_uv[1]))


def flat(pts, nd=2):
    return [round(float(v), nd) for p in pts for v in p]
