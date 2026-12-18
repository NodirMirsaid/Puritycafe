"""Шаги B4/B5 (рельеф): расстановка символов холмов «в профиль» по реальному DEM (14 §3.2).

Символ ставится там, где есть реальный перепад высот: локальный перепад R в окне 3 × 3 км и «выдающаяся»
над фоном вершина. Тип символа:
  hill_s  — кротовина малая (R 35–100 м);
  hill_l  — кротовина большая (R 100–250 м);
  ridge   — звено гряды (вытянутый холм) — на гребнях и эскарпах (уклон > 6°, гребень вытянут);
  moor    — нагорье-пустошь (плато выше 280 м с малым уклоном: Дартмур, Эксмур, Бодмин);
  mount   — горы края карты (выше 480 м: Уэльс, Брекон).
LOD: каждому символу назначается минимальный уровень зума (0–3) по важности (перепад × выдающаяся высота)
с прорежением по минимальному расстоянию на уровень. Всё детерминировано.
"""
from __future__ import annotations

import math

import numpy as np
from scipy import ndimage

from .common import stable_seed

# Шаг прорежения по уровням зума (км; умножается на размер символа) и минимальный перепад R уровня.
# Калибровка: на Z2 (≈ 9 px/км) малая кротовина ≈ 24 px ≈ 2,7 км — шаг 4,2 км оставляет между холмами велень,
# а на равнинах и в долинах-«вейлах» символов нет вовсе (кандидаты — только вершины над фоном, см. ниже).
LOD_MIN_DIST_KM = [12.0, 6.5, 3.4, 2.2]
LOD_MIN_R_M = [105.0, 72.0, 50.0, 38.0]


def _thin(pts, imp, rad, ang, ridge, keep_first=None):
    """Жадное прорежение «сначала важные» с радиусом на точку. Звенья гряды с близкой ориентацией
    сцепляются вдоль гребня (расстояние вдоль гребня считается ×0,5) — получаются цепочки, как на старых картах."""
    order = np.argsort(-imp, kind="stable")
    cell = float(rad.max())
    grid: dict[tuple[int, int], list[int]] = {}
    kept = []
    ca = np.cos(np.radians(ang))
    sa = np.sin(np.radians(ang))
    for i in order:
        x, y = pts[i]
        gx, gy = int(x // cell), int(y // cell)
        ok = True
        for dx in (-1, 0, 1):
            for dy in (-1, 0, 1):
                for j in grid.get((gx + dx, gy + dy), ()):
                    ddx, ddy = pts[j][0] - x, pts[j][1] - y
                    lim = 0.5 * (rad[i] + rad[j])
                    if ridge[i] and ridge[j] and abs(((ang[i] - ang[j]) + 90) % 180 - 90) < 30:
                        along = ddx * ca[i] + ddy * sa[i]
                        across = -ddx * sa[i] + ddy * ca[i]
                        d2 = (along * 0.55) ** 2 + (across * 1.15) ** 2
                    else:
                        d2 = ddx * ddx + ddy * ddy
                    if d2 < lim * lim:
                        ok = False
                        break
                if not ok:
                    break
            if not ok:
                break
        if ok:
            grid.setdefault((gx, gy), []).append(i)
            kept.append(i)
    return kept


def place_hills(dem: np.ndarray, sea: np.ndarray, step_km: float):
    """dem, sea — на сетке step_km (обычно 0,4 км). Возвращает список символов."""
    sm = ndimage.gaussian_filter(dem.astype(np.float64), 0.75)  # σ = 300 м при 400-м сетке
    land = ~sea
    k3 = max(3, int(round(3.0 / step_km)) | 1)
    R = ndimage.maximum_filter(sm, k3) - ndimage.minimum_filter(sm, k3)
    bg = ndimage.gaussian_filter(sm, 4.0 / step_km)
    P = sm - bg  # выдающаяся над фоном высота
    gv, gu = np.gradient(sm, step_km * 1000.0)
    slope = np.degrees(np.arctan(np.hypot(gu, gv)))
    # Тензор структуры: доминирующее направление градиента в окне ~3 км → направление гребня ⟂ ему.
    s = 3.0 / step_km / 2.0
    Juu = ndimage.gaussian_filter(gu * gu, s)
    Jvv = ndimage.gaussian_filter(gv * gv, s)
    Juv = ndimage.gaussian_filter(gu * gv, s)
    theta = 0.5 * np.arctan2(2 * Juv, Juu - Jvv)  # направление градиента
    tr = Juu + Jvv + 1e-12
    coh = np.sqrt((Juu - Jvv) ** 2 + 4 * Juv ** 2) / tr  # вытянутость 0..1

    # Кандидаты — только «вершины над фоном»: локальные максимумы выдающейся высоты P в окне 2 км
    # (P = рельеф минус фон σ = 5 км). Склоны, днища долин и вейлы (Пьюси, Уайт-Хорс, Блэкмор) символов не получают;
    # бровка эскарпа (Котсуолд, Чилтерны, Даунс) — получает, потому что P там максимален.
    bg5 = ndimage.gaussian_filter(sm, 5.0 / step_km)
    P5 = sm - bg5
    crest = land & (R >= LOD_MIN_R_M[-1]) & ((P5 >= np.maximum(8.0, 0.12 * R)) | (sm > 300))
    score = np.where(crest, P5 + 0.25 * R, -1e9)
    cell = max(2, int(round(0.8 / step_km)))
    ny, nx = sm.shape
    rows, cols = [], []
    for r0 in range(0, ny, cell):
        for c0 in range(0, nx, cell):
            blk = score[r0:r0 + cell, c0:c0 + cell]
            i = int(np.argmax(blk))
            if blk.flat[i] <= -1e8:
                continue
            r, c = divmod(i, blk.shape[1])
            rows.append(r0 + r)
            cols.append(c0 + c)
    pts, imp, recs = [], [], []
    for r, c in zip(rows, cols):
        if sea[max(0, r - 2):r + 3, max(0, c - 2):c + 3].any():
            continue
        h = float(sm[r, c])
        rr = float(R[r, c])
        pp = float(P5[r, c])
        sl = float(slope[r, c])
        co = float(coh[r, c])
        if h > 480 and rr > 80:
            kind = "mount"
        elif h > 280 and sl < 7.0 and rr < 170:
            kind = "moor"
        elif co > 0.42 and sl > 3.0 and rr > 45:
            kind = "ridge"
        elif rr >= 100:
            kind = "hill_l"
        else:
            kind = "hill_s"
        u = (c + 0.5) * step_km
        v = (r + 0.5) * step_km
        # Ориентация гребня: угол ⟂ градиенту, сведённый к [-90°, 90°] (0 — гребень идёт «вширь» листа).
        ang = math.degrees(float(theta[r, c])) + 90.0
        while ang > 90:
            ang -= 180
        while ang < -90:
            ang += 180
        elong = 1.0 + 0.9 * co * abs(math.cos(math.radians(ang)))
        size = min(1.0, 0.25 + rr / 240.0)
        seed = stable_seed(f"hill:{r}:{c}")
        pts.append((u, v))
        imp.append(rr * (1.0 + max(pp, 0) / 40.0) * (1.3 if kind in ("mount", "moor") else 1.0))
        recs.append({
            "u": round(u, 2), "v": round(v, 2), "k": kind, "s": round(size, 3),
            "w": round(elong, 2), "a": round(ang, 1), "h": round(h), "R": round(rr),
            "var": seed % 6, "flip": (seed >> 8) % 2,
        })
    pts_a = np.array(pts)
    imp_a = np.array(imp)
    size_a = np.array([r["s"] for r in recs])
    ang_a = np.array([r["a"] for r in recs])
    ridge_a = np.array([float(coh[int(r["v"] / step_km), int(r["u"] / step_km)]) > 0.3 for r in recs])
    lod = np.full(len(recs), 99, dtype=int)
    R_a = np.array([r["R"] for r in recs], dtype=float)
    upland = np.array([r["k"] in ("mount", "moor") for r in recs])
    for L, md in enumerate(LOD_MIN_DIST_KM):
        # На каждом уровне — новое прорежение среди кандидатов уровня; взятые раньше идут первыми и остаются.
        cand = np.where((R_a >= LOD_MIN_R_M[L]) | (upland & (R_a >= LOD_MIN_R_M[L] * 0.6)) | (lod < 99))[0]
        rad = md * (0.7 + 0.6 * size_a[cand]) * np.where(upland[cand], 1.25, 1.0)
        kept = _thin(pts_a[cand], imp_a[cand] + (lod[cand] < 99) * 1e6, rad, ang_a[cand], ridge_a[cand])
        for j in kept:
            i = cand[j]
            if lod[i] == 99:
                lod[i] = L
    out = []
    for i, rec in enumerate(recs):
        if lod[i] == 99:
            continue
        rec["lod"] = int(lod[i])
        out.append(rec)
    out.sort(key=lambda r: (r["v"], r["u"]))
    return out, {"R": R, "slope": slope, "P": P}
