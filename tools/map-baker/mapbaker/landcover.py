"""Шаг B5 (покров): маски лесов, болот, пустошей, меловых холмов и разлива; россыпь глифов деревьев и тростника.

Источники: content/bi-867/map/landcover.yaml (леса, пустоши, мел) и coast_edits.yaml (болота, разлив).
Россыпь — детерминированный шум Пуассона с сидом от ID массива (14 §2.4.2). Мелкие безымянные рощи вне
массивов — [ИГРА]: декоративная «текстура» обжитой земли, не историческое утверждение (помечены game: true).
"""
from __future__ import annotations

import math

import numpy as np
from scipy import ndimage

from .common import FRAME, stable_seed


def warp_mask(mask, amp_px, scale_px, seed):
    """Органический контур: выборка маски со сдвигом по низкочастотному шуму (амплитуда amp_px) плюс мелкая «рвань»."""
    ny, nx = mask.shape
    rng = np.random.default_rng(seed)
    out = np.zeros_like(mask)
    rows = np.flatnonzero(mask.any(axis=1))
    cols = np.flatnonzero(mask.any(axis=0))
    if len(rows) == 0:
        return mask
    pad = int(amp_px * 2 + 4)
    r0, r1 = max(0, rows[0] - pad), min(ny, rows[-1] + pad + 1)
    c0, c1 = max(0, cols[0] - pad), min(nx, cols[-1] + pad + 1)
    sub = mask[r0:r1, c0:c1].astype(np.float32)
    sh = sub.shape
    def n(sig, a):
        f = ndimage.gaussian_filter(rng.standard_normal(sh).astype(np.float32), sig)
        return f / (f.std() + 1e-9) * a
    dy = n(scale_px, amp_px) + n(scale_px / 4, amp_px * 0.35)
    dx = n(scale_px, amp_px) + n(scale_px / 4, amp_px * 0.35)
    yy, xx = np.mgrid[0:sh[0], 0:sh[1]].astype(np.float32)
    w = ndimage.map_coordinates(ndimage.gaussian_filter(sub, 1.0), [yy + dy, xx + dx], order=1, mode="constant") > 0.5
    out[r0:r1, c0:c1] = w
    return out


def masks(dem, sea, lc_items, edits, polygon_mask):
    """Все маски на мастер-сетке (200 м)."""
    land = ~sea
    out = {k: np.zeros(dem.shape, dtype=bool) for k in ("forest", "moor", "heath", "down", "marsh", "flood")}
    per_item = {}
    for it in lc_items:
        m = polygon_mask(it["polygon_uv"])
        if it["kind"] in ("forest", "heath", "down"):
            # авторский полигон — грубая рамка; контур массива «рукой природы»: деформация шумом ~2 км
            m = warp_mask(m, 11.0, 22.0, stable_seed(it["id"]) % (2 ** 32))
        m &= land
        rule = it.get("rule") or {}
        if "above_m" in rule:
            m &= dem > float(rule["above_m"])
        if "below_m" in rule:
            m &= dem < float(rule["below_m"])
        if it["kind"] in ("moor", "heath", "down"):
            # сгладить «рваный» контур по высоте
            m = ndimage.binary_opening(m, iterations=2)
            m = ndimage.binary_closing(m, iterations=3) & land
        per_item[it["id"]] = m
        out[it["kind"]] |= m
    for e in edits:
        pm = e["_mask"]
        if e.get("marsh_below_m") is not None:
            mm = pm & land & (dem < float(e["marsh_below_m"]))
            mm = ndimage.binary_opening(mm, iterations=1)
            out["marsh"] |= mm
            per_item[e["id"]] = mm
        if e.get("flood_below_m") is not None:
            out["flood"] |= pm & land & (dem < float(e["flood_below_m"]))
    out["flood"] = ndimage.binary_opening(out["flood"], iterations=1)
    # лес не растёт на болоте; мел под лесом остаётся мелом только вне леса
    out["forest"] &= ~out["marsh"]
    out["down"] &= ~out["forest"]
    return out, per_item


def poisson_in_mask(mask, step_km, spacing_km, seed, jitter=0.45, edge_spacing_km=None):
    """Точки на джиттер-сетке внутри маски (быстрый «синий шум»): шаг spacing, на опушке — реже."""
    rng = np.random.default_rng(seed)
    ny, nx = mask.shape
    W, H = nx * step_km, ny * step_km
    xs = np.arange(spacing_km * 0.5, W, spacing_km)
    ys = np.arange(spacing_km * 0.5, H, spacing_km * 0.866)
    pts = []
    for j, y in enumerate(ys):
        off = (spacing_km * 0.5) if j % 2 else 0.0
        for x in xs:
            pts.append((x + off, y))
    pts = np.array(pts)
    pts += rng.uniform(-jitter, jitter, pts.shape) * spacing_km
    c = np.clip((pts[:, 0] / step_km).astype(int), 0, nx - 1)
    r = np.clip((pts[:, 1] / step_km).astype(int), 0, ny - 1)
    keep = mask[r, c]
    return pts[keep]


def scatter_trees(per_item, lc_items, forest_mask, step_km, sea, slope, marsh, settled_mask):
    """Деревья-глифы: в массивах (ядро плотнее, опушка реже и мельче) + редкие рощи [ИГРА]."""
    trees = []
    dist_in = ndimage.distance_transform_edt(forest_mask) * step_km  # расстояние от края леса внутрь
    for it in lc_items:
        if it["kind"] != "forest":
            continue
        m = per_item[it["id"]]
        if not m.any():
            continue
        sd = stable_seed(it["id"])
        pts = poisson_in_mask(m, step_km, 1.05, sd % (2 ** 32))
        rng = np.random.default_rng(sd % (2 ** 31))
        for x, y in pts:
            r, c = int(y / step_km), int(x / step_km)
            d = dist_in[min(r, dist_in.shape[0] - 1), min(c, dist_in.shape[1] - 1)]
            edge = d < 1.6
            if edge and rng.random() < 0.35:
                continue
            sl = slope[min(r, slope.shape[0] - 1), min(c, slope.shape[1] - 1)]
            sp = "beech" if (sl > 4.5 and it["id"] in ("lc.chiltern_woods",)) else ("conifer" if rng.random() < 0.04 else "oak")
            trees.append({"u": round(float(x), 2), "v": round(float(y), 2), "sp": sp,
                          "s": round(float((0.72 if edge else 0.95) + rng.random() * 0.25), 2),
                          "var": int(rng.integers(0, 4)), "lod": 0, "f": it["id"]})
    # Рощи [ИГРА]: по склонам долин вне массивов, вне болот, не у моря; редкие кучки по 2–5 деревьев.
    land = ~sea
    groves_mask = land & ~forest_mask & ~marsh & (slope > 2.0) & ~settled_mask
    groves_mask &= ndimage.distance_transform_edt(~sea) * step_km > 2.0
    pts = poisson_in_mask(groves_mask, step_km, 7.5, 86701)
    rng = np.random.default_rng(86702)
    for x, y in pts:
        n = int(rng.integers(2, 6))
        for k in range(n):
            a = rng.random() * 2 * math.pi
            rr = rng.random() * 0.9
            trees.append({"u": round(float(x + math.cos(a) * rr), 2), "v": round(float(y + math.sin(a) * rr * 0.7), 2),
                          "sp": "oak", "s": round(float(0.6 + rng.random() * 0.25), 2), "var": int(rng.integers(0, 4)),
                          "lod": 0, "f": "game.grove", "game": True})
    # Пойменные ивы/ольхи [ИГРА-размещение] — вдоль края болот
    edge_marsh = marsh & ~ndimage.binary_erosion(marsh, iterations=3)
    pts = poisson_in_mask(edge_marsh, step_km, 2.2, 86703)
    rng = np.random.default_rng(86704)
    for x, y in pts:
        trees.append({"u": round(float(x), 2), "v": round(float(y), 2), "sp": "willow",
                      "s": round(float(0.55 + rng.random() * 0.2), 2), "var": int(rng.integers(0, 4)), "lod": 0,
                      "f": "game.carr", "game": True})
    # LOD: прорежение по сетке — уровень 0 (обзор) 1 из 16, 1 — 1 из 5, 2 — 1 из 2, 3 — все.
    for i, t in enumerate(trees):
        h = stable_seed(f"t{i}:{t['u']}:{t['v']}") % 64
        t["lod"] = 0 if h < 4 else 1 if h < 14 else 2 if h < 34 else 3
    trees.sort(key=lambda t: (t["v"], t["u"]))
    return trees


def scatter_reeds(marsh, step_km):
    pts = poisson_in_mask(marsh, step_km, 0.95, 86710)
    rng = np.random.default_rng(86711)
    out = []
    for i, (x, y) in enumerate(pts):
        h = int(rng.integers(0, 64))
        out.append({"u": round(float(x), 2), "v": round(float(y), 2), "k": "reed" if rng.random() < 0.55 else "tuft",
                    "var": int(rng.integers(0, 4)), "lod": 1 if h < 10 else 2 if h < 30 else 3})
    out.sort(key=lambda t: (t["v"], t["u"]))
    return out
