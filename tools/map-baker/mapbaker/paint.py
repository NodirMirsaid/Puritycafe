"""Шаг B9 (подложка): «велень + отмывки» по сезонам — растр 4 px/км на весь кадр.

Что запекается в подложку (только мягкие слои L0, L1, L4, L6 и сезонные отмывки L8–L11, 14 §2.3):
  велень (волокна, пятна времени, потемнение к краям), морская отмывка (гуще у берега — «пигмент у кромки»),
  отмывки покрова (лес, болото, пустошь, мел, луг/жатва), светотень сепией (≤ 30 %), снег, разлив.
Всё «чернильное» (берег, линии воды, реки, дороги, символы, подписи) — вектор/спрайты рендерера.
Края отмывок «растекаются» по шуму и темнеют (кромка акварели), как у раскрашенной от руки карты.
"""
from __future__ import annotations

import numpy as np
from PIL import Image
from scipy import ndimage

PX_PER_KM = 4.0


def hexrgb(h: str):
    h = h.lstrip("#")
    return np.array([int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4)], dtype=np.float32)


PAL = {
    "vellum": hexrgb("#EAD9B5"),
    "vellum_shade": hexrgb("#D3BA8C"),
    "ink": hexrgb("#3B2A1C"),
    "sepia": hexrgb("#6B4A2E"),
    "sea": hexrgb("#8FAAA6"),
    "sea_deep": hexrgb("#7E9C9B"),
    "meadow": hexrgb("#B9C49A"),
    "meadow_spring": hexrgb("#AFC487"),
    "wood": hexrgb("#8E9F74"),
    "wood_autumn": hexrgb("#B8874A"),
    "wood_winter": hexrgb("#9C9A86"),
    "marsh": hexrgb("#A7B3A0"),
    "down": hexrgb("#D9C79A"),
    "moor": hexrgb("#C2A98A"),
    "heather": hexrgb("#B79A93"),
    "harvest": hexrgb("#D6B25E"),
    "snow": hexrgb("#F6F1E4"),
    "flood": hexrgb("#9DB4B2"),
}

SEASONS = {
    # alpha-коэффициенты отмывок по сезонам (14 §4.2); значения — [ИГРА-арт], подбираются арт-директором
    "winter": dict(land_cool=0.18, meadow=0.0, wood=0.30, wood_col="wood_winter", down=0.16, moor=0.28, marsh=0.42,
                   harvest=0.0, snow=0.85, flood=0.30, sea_cool=0.12),
    "spring": dict(land_cool=0.0, meadow=0.24, wood=0.46, wood_col="meadow_spring", down=0.22, moor=0.26, marsh=0.48,
                   harvest=0.0, snow=0.0, flood=0.78, sea_cool=0.0),
    "summer": dict(land_cool=0.0, meadow=0.15, wood=0.52, wood_col="wood", down=0.38, moor=0.36, marsh=0.44,
                   harvest=0.10, snow=0.0, flood=0.0, sea_cool=0.0),
    "autumn": dict(land_cool=0.0, meadow=0.06, wood=0.50, wood_col="wood_autumn", down=0.34, moor=0.40, marsh=0.40,
                   harvest=0.34, snow=0.0, flood=0.10, sea_cool=0.04),
}


def _noise(shape, sigma, seed, amp=1.0):
    rng = np.random.default_rng(seed)
    n = ndimage.gaussian_filter(rng.standard_normal(shape).astype(np.float32), sigma)
    n /= (n.std() + 1e-9)
    return n * amp


def _resample(a, shape, order=1):
    zy = shape[0] / a.shape[0]
    zx = shape[1] / a.shape[1]
    return ndimage.zoom(a.astype(np.float32), (zy, zx), order=order)[: shape[0], : shape[1]]


def _soft(mask, shape, blur_px, noise, edge_amp=0.22):
    """Маска → мягкая «акварельная» маска с растёкшимся по шуму краем; возвращает (alpha, кромка).
    Шум действует только в переходной полосе края (иначе на чистой велени появляются «кляксы»)."""
    m = _resample(mask.astype(np.float32), shape, order=1)
    m = ndimage.gaussian_filter(m, blur_px)
    band = 4.0 * m * (1.0 - m)
    m = np.clip((m - 0.5 + noise * edge_amp * band) * 2.6 + 0.5, 0, 1)
    m = m * m * (3 - 2 * m)
    edge = np.clip(m - ndimage.gaussian_filter(m, 2.2), 0, 1) * 2.2
    return m, edge


def mix(base, col, a):
    a = a[..., None]
    return base * (1 - a) + col * a


def multiply(base, col, a):
    a = a[..., None]
    return base * (1 - a + col * a)


def paint_all(dem200, sea200, lc_masks, hill200, d_sea_km200, settled200, width_km, height_km, seasons=SEASONS):
    W = int(round(width_km * PX_PER_KM))
    H = int(round(height_km * PX_PER_KM))
    shape = (H, W)
    # --- общие поля
    sea = _resample(sea200.astype(np.float32), shape) > 0.5
    seaf = ndimage.gaussian_filter(sea.astype(np.float32), 0.8)
    dem = _resample(dem200, shape)
    shade = _resample(hill200, shape)
    dsea = _resample(d_sea_km200, shape)
    n_low = _noise(shape, 60, 1, 1.0)
    n_mid = _noise(shape, 9, 2, 1.0)
    n_fine = _noise(shape, 1.2, 3, 1.0)
    rng = np.random.default_rng(4)
    fib = ndimage.gaussian_filter(rng.standard_normal(shape).astype(np.float32), (0.5, 7.0))
    fib = fib / (fib.std() + 1e-9)
    edge_noise = _noise(shape, 3.0, 5, 1.0) * 0.7 + n_mid * 0.3

    # --- велень
    vel = np.broadcast_to(PAL["vellum"], shape + (3,)).copy()
    vel *= (1.0 + n_low[..., None] * 0.022 + n_mid[..., None] * 0.012 + fib[..., None] * 0.010 + n_fine[..., None] * 0.006)
    # пятна времени: редкие кольца
    stains = np.zeros(shape, np.float32)
    srng = np.random.default_rng(867)
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    for _ in range(9):
        cx, cy = srng.uniform(0, W), srng.uniform(0, H)
        r = srng.uniform(90, 320)
        d = np.sqrt((xx - cx) ** 2 + (yy - cy) ** 2) / r
        ring = np.exp(-((d - 1.0) ** 2) / 0.004) * 0.6 + np.clip(1 - d, 0, 1) * 0.25
        stains += ring * srng.uniform(0.3, 1.0)
    del yy, xx
    vel = mix(vel, PAL["vellum_shade"], np.clip(stains * 0.10, 0, 0.12))
    # потемнение краёв листа
    ey = np.minimum(np.arange(H), np.arange(H)[::-1]) / H
    ex = np.minimum(np.arange(W), np.arange(W)[::-1]) / W
    edge_d = np.minimum(ey[:, None], ex[None, :])
    vign = np.clip(1 - edge_d / 0.07, 0, 1) ** 1.6 * 0.55
    vel = mix(vel, PAL["vellum_shade"], vign.astype(np.float32))

    # --- маски покрова (мягкие)
    soft = {}
    for k, blur in (("forest", 2.2), ("marsh", 1.6), ("moor", 3.0), ("heath", 3.0), ("down", 3.4), ("flood", 1.2)):
        soft[k] = _soft(lc_masks[k], shape, blur, edge_noise)
    low = np.clip((140.0 - dem) / 100.0, 0, 1) * (~sea)
    valley = ndimage.gaussian_filter(low, 6)
    settled = ndimage.gaussian_filter(_resample(settled200.astype(np.float32), shape), 8)
    slope_ok = np.clip(1 - _resample(np.abs(np.gradient(dem200)[0]) + np.abs(np.gradient(dem200)[1]), shape) / 25.0, 0, 1)
    fields = np.clip(valley * 0.8 + settled * 1.6, 0, 1) * slope_ok * np.clip(0.55 + n_mid * 0.45, 0, 1)
    fields *= 1 - soft["forest"][0]
    fields *= 1 - soft["marsh"][0]
    # светотень: только тени (сепия), свет — лёгкое осветление
    dark = np.clip((0.70 - shade) / 0.70, 0, 1) ** 0.9
    light = np.clip((shade - 0.74) / 0.26, 0, 1)
    out = {}
    for name, S in seasons.items():
        img = vel.copy()
        land = ~sea
        if S["land_cool"]:
            img = mix(img, hexrgb("#DCD8CC"), (land * S["land_cool"]).astype(np.float32))
        # луга в долинах и жатва (сезон)
        if S["meadow"]:
            col = PAL["meadow_spring"] if name == "spring" else PAL["meadow"]
            img = mix(img, col, (valley * S["meadow"] * (0.75 + 0.25 * n_low)).clip(0, 1).astype(np.float32) * land)
        if S["harvest"]:
            hv = np.clip((n_mid * 0.5 + 0.35), 0, 1) * fields
            img = mix(img, PAL["harvest"], (hv * S["harvest"]).astype(np.float32))
        # мел, пустоши
        for k, colk, a in (("down", "down", S["down"]), ("moor", "moor", S["moor"]), ("heath", "heather", S["moor"] * 0.8)):
            m, e = soft[k]
            if a:
                img = mix(img, PAL[colk], np.clip(m * a + e * a * 0.6, 0, 1))
        # лес
        m, e = soft["forest"]
        img = mix(img, PAL[S["wood_col"]], np.clip(m * S["wood"] * (0.85 + 0.15 * n_mid) + e * 0.22, 0, 1))
        # болото
        m, e = soft["marsh"]
        img = mix(img, PAL["marsh"], np.clip(m * S["marsh"] + e * 0.25, 0, 1))
        # разлив (весна)
        if S["flood"]:
            m, e = soft["flood"]
            fl = np.clip(m * S["flood"] * (0.8 + 0.2 * n_mid) + e * 0.3 * S["flood"], 0, 1)
            img = mix(img, PAL["flood"], fl)
        # светотень
        img = multiply(img, PAL["sepia"] * 1.25, (dark * 0.38 * land).astype(np.float32))
        img = mix(img, np.array([1.0, 0.98, 0.93], np.float32), (light * 0.10 * land).astype(np.float32))
        # снег на высотах (зима)
        if S["snow"]:
            sn = np.clip((dem - 190.0) / 160.0, 0, 1) * land
            sn = np.clip(sn + n_mid * 0.15 * (sn > 0), 0, 1)
            sn += np.clip((dem - 110.0) / 300.0, 0, 0.25) * land  # лёгкая изморозь на холмах
            img = mix(img, PAL["snow"], np.clip(sn * S["snow"], 0, 0.92).astype(np.float32))
        # море: отмывка; у кромки берега пигмент гуще (кромка акварели), в открытом море — чуть темнее
        coast_band = np.exp(-dsea / 1.6)
        sea_a = (0.50 + 0.30 * coast_band + 0.08 * np.clip(dsea / 40.0, 0, 1) + n_low * 0.04 + n_mid * 0.02)
        sea_col = PAL["sea"] * (1 - np.clip(dsea / 60.0, 0, 1)[..., None] * 0.06)
        if S["sea_cool"]:
            sea_col = sea_col * (1 - S["sea_cool"]) + hexrgb("#8EA3AE") * S["sea_cool"]
        sa = np.clip(sea_a, 0, 1) * seaf
        img = mix(img, sea_col, sa.astype(np.float32))
        # волокна поверх всего (бумага просвечивает сквозь краску)
        img *= (1.0 + fib[..., None] * 0.006 + n_fine[..., None] * 0.006)
        out[name] = np.clip(img * 255.0 + 0.5, 0, 255).astype(np.uint8)
    return out


def save_webp(arr, path, quality=86):
    Image.fromarray(arr).save(path, "WEBP", quality=quality, method=6)


def save_jpeg(arr, path, quality=88):
    Image.fromarray(arr).save(path, "JPEG", quality=quality, optimize=True, progressive=True)
