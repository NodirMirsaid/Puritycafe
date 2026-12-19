"""Шаг B5 (угодья): полосы пашни и хутора вокруг мест (14 §2.3 L11, L13; §5.1) — [ИГРА].

Полосы пашни и «условная заселённость» — игровой узор, а не историческое утверждение (D14-04): их число и
расположение не утверждают, где именно пахали в 867 г. Но узор честно привязан к реальной местности:
не в море, не в лесу и болоте из контента покрова, не на крутых склонах (> 6°), у засвидетельствованных мест.

Каждый участок несёт порог развития `lvl` (1–4): рендер показывает участки с lvl ≤ текущему уровню места,
поэтому рост Обжитости «распахивает» новые полосы на карте (анимация А-15), а разорение их убирает.
"""
from __future__ import annotations

import math

import numpy as np

from .common import r2, stable_seed

SKIP_KINDS = {"battle_site", "council_site", "holy_site", "ruin", "camp"}


def build(sites, sea, forest, marsh, slope, step_km):
    ny, nx = sea.shape
    bad = sea | forest | marsh | (slope > 6.0)

    def ok(u, v):
        r, c = int(v / step_km), int(u / step_km)
        if r < 1 or c < 1 or r >= ny - 1 or c >= nx - 1:
            return False
        return not bad[r - 1:r + 2, c - 1:c + 2].any()

    fields, hamlets = [], []
    taken: list[tuple[float, float]] = []

    def free(u, v, d):
        for x, y in taken[-600:]:
            if (x - u) ** 2 + (y - v) ** 2 < d * d:
                return False
        return True

    for s in sorted(sites, key=lambda s: (s["rank"], s["id"])):
        if s.get("merge") or s["kind"] in SKIP_KINDS or s["state"] in ("not_yet", "ruin"):
            continue
        rng = np.random.default_rng(stable_seed("fields:" + s["id"]) % (2 ** 32))
        # две-три господствующие ориентации полос у места (поля «фурлонгов» лежат пучками разных направлений)
        dirs = rng.uniform(-90, 90, size=3)
        n_f = {1: 44, 2: 34, 3: 24, 4: 14}.get(s["rank"], 14)
        for i in range(n_f * 3):
            if sum(1 for f in fields if f["site"] == s["id"]) >= n_f:
                break
            lvl = 1 + min(3, int(i / max(1, n_f * 3 / 4)))  # ближние участки — ур. 1, дальние — 2–4
            rad = 1.4 + (lvl - 1) * 1.9 + rng.uniform(0, 2.2) + (4 - min(4, s["rank"])) * 0.6
            a = rng.uniform(0, 2 * math.pi)
            u = s["u"] + rad * math.cos(a)
            v = s["v"] + rad * math.sin(a) * 0.85
            if not ok(u, v) or not free(u, v, 1.25):
                continue
            taken.append((u, v))
            fields.append({
                "site": s["id"], "u": r2(u), "v": r2(v),
                "a": round(float(dirs[int(rng.integers(0, 3))] + rng.uniform(-12, 12)), 1),
                "l": round(float(rng.uniform(1.1, 2.1)), 2), "w": round(float(rng.uniform(0.6, 1.1)), 2),
                "n": int(rng.integers(4, 9)), "lvl": lvl, "var": int(rng.integers(0, 4)),
            })
        # хутора (L13): 2–3 крыши без подписи, тоже по уровню
        n_h = {1: 10, 2: 8, 3: 6, 4: 4}.get(s["rank"], 4)
        k = 0
        for i in range(n_h * 4):
            if k >= n_h:
                break
            lvl = 1 + min(3, k // 2)
            rad = 2.5 + rng.uniform(0, 6.5)
            a = rng.uniform(0, 2 * math.pi)
            u = s["u"] + rad * math.cos(a)
            v = s["v"] + rad * math.sin(a)
            if not ok(u, v) or not free(u, v, 0.9):
                continue
            taken.append((u, v))
            hamlets.append({"site": s["id"], "u": r2(u), "v": r2(v), "lvl": lvl, "var": int(rng.integers(0, 4))})
            k += 1
    return fields, hamlets
