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

LOD_MIN_DIST_KM = [9.0, 5.0, 2.8, 1.7]
# Минимальный перепад R для уровня: на обзорных зумах — только настоящие гряды и нагорья (Дауны, Мендипы,
# Котсуолд, Эксмур, Уэльс), равнинные «кочки» появляются лишь при приближении (иначе карта рябит).
LOD_MIN_R_M = [140.0, 95.0, 55.0, 0.0]


def _poisson_thin(pts, imp, min_dist):
    """Жадное прорежение: сначала важные; точка остаётся, если ближе min_dist нет уже взятых."""
    order = np.argsort(-imp, kind="stable")
    cell = min_dist
    grid: dict[tuple[int, int], list[int]] = {}
    kept = []
    for i in order:
        x, y = pts[i]
        gx, gy = int(x // cell), int(y // cell)
        ok = True
        for dx in (-1, 0, 1):
            for dy in (-1, 0, 1):
                for j in grid.get((gx + dx, gy + dy), ()):
                    if (pts[j][0] - x) ** 2 + (pts[j][1] - y) ** 2 < min_dist * min_dist:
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

    ny, nx = sm.shape
    # Кандидаты — максимум «важности» в каждой ячейке сетки 1,4 км (дальше — прорежение по LOD).
    cell = max(2, int(round(1.4 / step_km)))
    score = np.where(land & (R >= 30.0), R * 0.6 + np.maximum(P, 0) * 1.5 + slope * 4.0, -1.0)
    pts, imp, recs = [], [], []
    for r0 in range(0, ny, cell):
        for c0 in range(0, nx, cell):
            blk = score[r0:r0 + cell, c0:c0 + cell]
            if blk.size == 0:
                continue
            i = int(np.argmax(blk))
            if blk.flat[i] <= 0:
                continue
            r, c = divmod(i, blk.shape[1])
            r += r0
            c += c0
            # не у самой воды
            if sea[max(0, r - 2):r + 3, max(0, c - 2):c + 3].any():
                continue
            h = float(sm[r, c])
            rr = float(R[r, c])
            pp = float(P[r, c])
            sl = float(slope[r, c])
            co = float(coh[r, c])
            if h > 480 and rr > 80:
                kind = "mount"
            elif h > 280 and sl < 7.0 and rr < 160:
                kind = "moor"
            elif co > 0.55 and sl > 5.0 and rr > 55:
                kind = "ridge"
            elif rr >= 100:
                kind = "hill_l"
            elif rr >= 35:
                kind = "hill_s"
            else:
                continue
            u = (c + 0.5) * step_km
            v = (r + 0.5) * step_km
            # Ориентация гребня: угол ⟂ градиенту, сведённый к [-90°, 90°] (0 — гребень идёт «вширь» листа).
            ang = math.degrees(float(theta[r, c])) + 90.0
            while ang > 90:
                ang -= 180
            while ang < -90:
                ang += 180
            # Ширина символа: гребень, идущий вширь, рисуется шире; идущий «вглубь» — уже и выше.
            elong = 1.0 + 0.9 * co * abs(math.cos(math.radians(ang)))
            size = min(1.0, 0.35 + rr / 260.0)
            seed = stable_seed(f"hill:{r}:{c}")
            pts.append((u, v))
            imp.append(rr * (1.0 + max(pp, 0) / 60.0) * (1.4 if kind in ("mount", "moor") else 1.0))
            recs.append({
                "u": round(u, 2), "v": round(v, 2), "k": kind, "s": round(size, 3),
                "w": round(elong, 2), "a": round(ang, 1), "h": round(h), "R": round(rr),
                "var": seed % 6, "flip": (seed >> 8) % 2,
            })
    pts_a = np.array(pts)
    imp_a = np.array(imp)
    lod = np.full(len(recs), 99, dtype=int)
    R_a = np.array([r["R"] for r in recs], dtype=float)
    mount = np.array([r["k"] in ("mount", "moor") for r in recs])
    for L, md in enumerate(LOD_MIN_DIST_KM):
        # На каждом уровне — свежее прорежение среди кандидатов уровня (R ≥ порога; уже взятые — вне очереди).
        cand = np.where((R_a >= LOD_MIN_R_M[L]) | mount | (lod < 99))[0]
        kept = _poisson_thin(pts_a[cand], imp_a[cand] + (lod[cand] < 99) * 1e6, md)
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
