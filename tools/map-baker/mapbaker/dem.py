"""Шаг B2/B4: мозаика плиток Terrarium, перепроецирование в MK-LCC-1, светотень, уклон, перепад."""
from __future__ import annotations

import math
import os

import numpy as np
from PIL import Image
from scipy import ndimage

from .common import FRAME, grid_uv, uv_to_lonlat
from .fetch import terrain_path, terrain_tile_list


def _decode(path: str) -> np.ndarray:
    a = np.asarray(Image.open(path).convert("RGB"), dtype=np.float64)
    return a[..., 0] * 256.0 + a[..., 1] + a[..., 2] / 256.0 - 32768.0


def _mosaic(tiles, z):
    tz = [(x, y) for (zz, x, y) in tiles if zz == z]
    if not tz:
        return None
    xs = [t[0] for t in tz]
    ys = [t[1] for t in tz]
    x0, x1, y0, y1 = min(xs), max(xs), min(ys), max(ys)
    arr = np.full(((y1 - y0 + 1) * 256, (x1 - x0 + 1) * 256), np.nan, dtype=np.float32)
    for x, y in tz:
        p = terrain_path(z, x, y)
        if not os.path.exists(p):
            continue
        arr[(y - y0) * 256:(y - y0 + 1) * 256, (x - x0) * 256:(x - x0 + 1) * 256] = _decode(p)
    return arr, x0, y0


def _merc_px(lon, lat, z):
    n = 2 ** z * 256
    px = (lon + 180.0) / 360.0 * n
    r = np.radians(lat)
    py = (1 - np.log(np.tan(r) + 1 / np.cos(r)) / math.pi) / 2 * n
    return px, py


def build_dem() -> np.ndarray:
    """DEM на мастер-сетке кадра (FRAME.step_km), метры над уровнем моря (float32)."""
    tiles = terrain_tile_list()
    u, v = grid_uv()
    lon, lat = uv_to_lonlat(u, v)
    out = np.full(u.shape, np.nan, dtype=np.float32)
    for z in (9, 10):  # z10 перекрывает z9 в зоне A
        m = _mosaic(tiles, z)
        if m is None:
            continue
        arr, tx0, ty0 = m
        px, py = _merc_px(lon, lat, z)
        cx = px - tx0 * 256 - 0.5
        cy = py - ty0 * 256 - 0.5
        inside = (cx >= 0) & (cy >= 0) & (cx < arr.shape[1] - 1) & (cy < arr.shape[0] - 1)
        filled = np.where(np.isnan(arr), -9999.0, arr)
        vals = ndimage.map_coordinates(filled, [cy[inside], cx[inside]], order=1, mode="nearest")
        ok = vals > -5000
        target = out[inside]
        target[ok] = vals[ok]
        out[inside] = target
    out[np.isnan(out)] = 0.0
    return out


def gradient(dem: np.ndarray):
    """Градиент (dz/du, dz/dv) в м/м; u вправо, v вниз."""
    step = FRAME.step_km * 1000.0
    gv, gu = np.gradient(dem.astype(np.float64), step)
    return gu, gv


def hillshade(dem: np.ndarray, azimuth_screen_deg: float = 315.0, altitude_deg: float = 45.0, zfactor: float = 3.0) -> np.ndarray:
    """Светотень 0..1. Свет — из левого верхнего угла листа (картографическая традиция, 14 §2.3 L6)."""
    sm = ndimage.gaussian_filter(dem.astype(np.float64), 1.0)
    gu, gv = gradient(sm)
    gu *= zfactor
    gv *= zfactor
    # Вектор на источник света в экранных осях (u вправо, v вниз): азимут 315° = вверх-влево.
    az = math.radians(azimuth_screen_deg)
    lu, lv = math.sin(az), -math.cos(az)
    alt = math.radians(altitude_deg)
    nx, ny, nz = -gu, -gv, np.ones_like(gu)
    norm = np.sqrt(nx * nx + ny * ny + nz * nz)
    shade = (nx * lu * math.cos(alt) + ny * lv * math.cos(alt) + nz * math.sin(alt)) / norm
    return np.clip(shade, 0, 1)


def slope_deg(dem: np.ndarray, sigma_px: float = 1.5) -> np.ndarray:
    sm = ndimage.gaussian_filter(dem.astype(np.float64), sigma_px)
    gu, gv = gradient(sm)
    return np.degrees(np.arctan(np.hypot(gu, gv)))


def local_relief(dem: np.ndarray, window_km: float = 3.0) -> np.ndarray:
    """R = max − min в окне 3 × 3 км (14 §3.2 п. 1)."""
    k = max(3, int(round(window_km / FRAME.step_km)) | 1)
    sm = ndimage.gaussian_filter(dem.astype(np.float64), 1.5)
    return ndimage.maximum_filter(sm, k) - ndimage.minimum_filter(sm, k)
