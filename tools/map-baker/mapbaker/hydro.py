"""Шаги B3/B6 (вода): маска моря по DEM + Natural Earth + исторические правки берега, линии берега,
линии воды (гравированная «обводка» берега), сеть рек по стоку DEM.

Все функции детерминированы: одинаковый кэш → одинаковый результат.
"""
from __future__ import annotations

import heapq
import math

import contourpy
import numpy as np
from scipy import ndimage

from .common import FRAME
from .vector import lakes_geometry, land_geometry, rasterize


# ------------------------------------------------------------------ море и берег

def sea_mask(dem: np.ndarray, edits: list[dict], polygon_mask, line_mask=None) -> tuple[np.ndarray, dict]:
    """Маска моря на мастер-сетке. Берег Natural Earth уточняется по DEM в полосе ±3 км,
    затем применяются исторические правки (coast_edits.yaml). Возвращает (sea, маски правок).

    Виды правок: `sea_below_m` (море ниже порога в полигоне), `channel` + `channel_width_km` (протока по
    известной трассе — пролив Уонтсам, Суэйл: на сетке 200 м узкая протока по одному DEM не открывается),
    `land_above_m` (суша выше порога в полигоне — берег, отступивший после IX в.)."""
    step = FRAME.step_km
    land_ne = rasterize(land_geometry(), 1, scale=2).astype(bool)
    sea_ne = ~land_ne
    d_sea = ndimage.distance_transform_edt(~sea_ne) * step  # расстояние от суши NE до моря NE
    d_land = ndimage.distance_transform_edt(sea_ne) * step
    core = sea_ne & (d_land > 3.0)
    band = (d_sea <= 3.0) & (d_land <= 3.0) | (sea_ne & (d_land <= 3.0)) | (land_ne & (d_sea <= 3.0))
    low = dem <= 0.5
    # Море NE остаётся морем, если DEM не показывает явную сушу (> 3 м): эстуарии Хамбера, Северна, Темзы.
    cand = core | (band & low) | (sea_ne & (dem <= 3.0))
    # Правки «море ниже порога» в полигонах — добавляются в кандидаты (связность с морем обязательна).
    extra = {}
    for e in edits:
        m = polygon_mask(e["polygon_uv"])
        thr = e.get("sea_below_m")
        if thr is not None:
            cand |= m & (dem < thr)
        if e.get("channel_uv") is not None and line_mask is not None:
            cand |= line_mask(e["channel_uv"], float(e.get("channel_width_km", 0.5)))
        extra[e["id"]] = m
    lab, _ = ndimage.label(cand)
    keep = np.unique(lab[core])
    keep = keep[keep > 0]
    sea = np.isin(lab, keep)
    # Обратные правки: «суша», если правка требует (Реколвер: берег отступил после IX в.).
    for e in edits:
        if e.get("land_above_m") is not None:
            sea &= ~(extra[e["id"]] & (dem >= e["land_above_m"]))
    # Протоки — море безусловно (после обратных правок: протока важнее «суши» соседнего полигона).
    for e in edits:
        if e.get("channel_uv") is not None and line_mask is not None:
            sea |= line_mask(e["channel_uv"], float(e.get("channel_width_km", 0.5)))
    # Озёра Natural Earth — не море, но вода.
    lakes = rasterize(lakes_geometry(), 1, scale=2).astype(bool) & ~sea
    return sea, {"lakes": lakes, "edit_masks": extra}


def smooth_mask(mask: np.ndarray, sigma_px: float = 1.2) -> np.ndarray:
    return ndimage.gaussian_filter(mask.astype(np.float32), sigma_px)


def contour_lines(field: np.ndarray, level: float, step_km: float, min_len_km: float = 0.8):
    """Изолинии поля (на сетке с шагом step_km, центры ячеек) → список массивов (N, 2) в км пакета."""
    ny, nx = field.shape
    x = (np.arange(nx) + 0.5) * step_km
    y = (np.arange(ny) + 0.5) * step_km
    gen = contourpy.contour_generator(x, y, field, name="serial", line_type="Separate")
    out = []
    for ln in gen.lines(level):
        if len(ln) < 3:
            continue
        seg = np.diff(ln, axis=0)
        if np.hypot(seg[:, 0], seg[:, 1]).sum() < min_len_km:
            continue
        out.append(ln)
    return out


def simplify_line(pts: np.ndarray, tol: float) -> np.ndarray:
    """Дуглас — Пекер (итеративно)."""
    if len(pts) < 3:
        return pts
    keep = np.zeros(len(pts), dtype=bool)
    keep[0] = keep[-1] = True
    stack = [(0, len(pts) - 1)]
    while stack:
        a, b = stack.pop()
        if b <= a + 1:
            continue
        p, q = pts[a], pts[b]
        d = q - p
        L = math.hypot(d[0], d[1])
        seg = pts[a + 1:b] - p
        if L == 0:
            dist = np.hypot(seg[:, 0], seg[:, 1])
        else:
            dist = np.abs(seg[:, 0] * d[1] - seg[:, 1] * d[0]) / L
        i = int(np.argmax(dist))
        if dist[i] > tol:
            k = a + 1 + i
            keep[k] = True
            stack.append((a, k))
            stack.append((k, b))
    return pts[keep]


def chaikin(pts: np.ndarray, iters: int = 2, closed: bool = False) -> np.ndarray:
    for _ in range(iters):
        if len(pts) < 3:
            return pts
        if closed:
            p = pts
            q = np.roll(pts, -1, axis=0)
            a = 0.75 * p + 0.25 * q
            b = 0.25 * p + 0.75 * q
            pts = np.empty((len(p) * 2, 2))
            pts[0::2] = a
            pts[1::2] = b
        else:
            p = pts[:-1]
            q = pts[1:]
            a = 0.75 * p + 0.25 * q
            b = 0.25 * p + 0.75 * q
            mid = np.empty((len(p) * 2, 2))
            mid[0::2] = a
            mid[1::2] = b
            pts = np.vstack([pts[:1], mid, pts[-1:]])
    return pts


def coast_and_waterlines(sea: np.ndarray, offsets_km):
    """Линия берега и линии воды (изолинии расстояния от берега в море)."""
    step = FRAME.step_km
    sm = smooth_mask(sea, 1.0)
    coast = contour_lines(sm, 0.5, step, 0.6)
    d_in_sea = ndimage.distance_transform_edt(sea) * step
    # Сглаженное поле расстояний, чтобы линии воды шли плавнее берега (как у гравёра).
    d_sm = ndimage.gaussian_filter(d_in_sea, 2.0)
    wl = []
    for i, off in enumerate(offsets_km):
        lines = contour_lines(d_sm, off, step, 1.0 + off)
        wl.append([chaikin(simplify_line(ln, 0.03 + 0.012 * off), 2) for ln in lines])
    coast = [chaikin(simplify_line(ln, 0.03), 2) for ln in coast]
    return coast, wl, d_in_sea


def signed_distance(sea: np.ndarray) -> np.ndarray:
    """Знаковое расстояние до берега, км: > 0 в море, < 0 на суше (14 §8.3 B3)."""
    step = FRAME.step_km
    return (ndimage.distance_transform_edt(sea) - ndimage.distance_transform_edt(~sea)) * step


# ------------------------------------------------------------------ реки по стоку

_NB = [(-1, -1), (-1, 0), (-1, 1), (0, -1), (0, 1), (1, -1), (1, 0), (1, 1)]


def flow_tree(dem: np.ndarray, outlet: np.ndarray):
    """Priority-flood (Barnes et al. 2014) с запоминанием «откуда пришли»: даёт направление стока
    для каждой ячейки, включая плоские низины, и порядок обхода (по возрастанию отметки заполнения)."""
    ny, nx = dem.shape
    n = nx * ny
    flat = dem.ravel().astype(np.float64)
    down = np.full(n, -1, dtype=np.int64)
    visited = np.zeros(n, dtype=bool)
    order = np.empty(n, dtype=np.int64)
    k = 0
    heap = []
    border = np.zeros_like(outlet)
    border[0, :] = border[-1, :] = border[:, 0] = border[:, -1] = True
    seeds = np.flatnonzero((outlet | border).ravel())
    for s in seeds:
        visited[s] = True
        heap.append((flat[s] if not outlet.ravel()[s] else -1e9, int(s)))
    heapq.heapify(heap)
    outlet_flat = outlet.ravel()
    push = heapq.heappush
    pop = heapq.heappop
    eps = 1e-4
    while heap:
        z, c = pop(heap)
        order[k] = c
        k += 1
        r, q = divmod(c, nx)
        for dr, dq in _NB:
            rr, qq = r + dr, q + dq
            if rr < 0 or qq < 0 or rr >= ny or qq >= nx:
                continue
            m = rr * nx + qq
            if visited[m]:
                continue
            visited[m] = True
            down[m] = c
            zm = flat[m]
            if outlet_flat[m]:
                zm = -1e9
            elif zm <= z:
                zm = z + eps
            push(heap, (zm, m))
    return down, order[:k]


def accumulation(down: np.ndarray, order: np.ndarray, weight: np.ndarray | None = None) -> np.ndarray:
    acc = np.ones(len(down), dtype=np.float64) if weight is None else weight.ravel().astype(np.float64).copy()
    for c in order[::-1]:
        d = down[c]
        if d >= 0:
            acc[d] += acc[c]
    return acc


def river_network(dem400: np.ndarray, sea400: np.ndarray, step_km: float, min_area_km2: float, land_mask=None):
    """Реки как полилинии от истоков к устью. Возвращает список {pts (N,2) км, area (N,) км², id}."""
    ny, nx = dem400.shape
    # Слабый детерминированный шум (σ ≈ 0,4 м) ломает прямые «диагонали» стока на плоских низинах.
    rng = np.random.default_rng(867)
    noise = ndimage.gaussian_filter(rng.standard_normal(dem400.shape), 2.0) * 3.0
    dem_s = ndimage.gaussian_filter(dem400.astype(np.float64), 0.6) + noise
    down, order = flow_tree(dem_s, sea400)
    acc = accumulation(down, order) * step_km * step_km
    is_r = (acc >= min_area_km2) & ~sea400.ravel()
    # Истоки: речные ячейки, в которые не впадает ни одна речная ячейка.
    has_up = np.zeros(len(down), dtype=bool)
    rc = np.flatnonzero(is_r)
    dd = down[rc]
    ok = dd >= 0
    has_up[dd[ok]] = True
    sources = [c for c in rc if not has_up[c]]
    # Трассировка от истоков вниз до устья или до уже пройденной ячейки (слияние).
    taken = np.zeros(len(down), dtype=bool)
    # Сначала длинные: сортируем истоки по площади в устье их пути — проще: по убыванию отметки истока.
    sources.sort(key=lambda c: -dem_s.ravel()[c])
    rivers = []
    for s in sources:
        path = [s]
        c = s
        taken[c] = True
        while True:
            d = down[c]
            if d < 0:
                break
            path.append(d)
            if taken[d] or sea400.ravel()[d]:
                break
            taken[d] = True
            c = d
        if len(path) < 3:
            continue
        rows, cols = np.divmod(np.array(path), nx)
        pts = np.stack([(cols + 0.5) * step_km, (rows + 0.5) * step_km], axis=1)
        rivers.append({"pts": pts, "area": acc[np.array(path)]})
    return rivers, acc.reshape(ny, nx), down.reshape(ny, nx)
