"""Общие константы пекаря: проекция MK-LCC-1 (12 §3.1), кадр среза (14 §1.2), сетка, пути."""
from __future__ import annotations

import hashlib
import json
import math
import os
from dataclasses import dataclass

import numpy as np
from pyproj import Transformer

# 12 §3.1, решение D5: рендер и все пиксельные данные — в MK-LCC-1.
MK_LCC_1 = "+proj=lcc +lat_1=30 +lat_2=60 +lat_0=42 +lon_0=40 +datum=WGS84 +units=m +no_defs"

HERE = os.path.dirname(os.path.abspath(__file__))
TOOL_DIR = os.path.dirname(HERE)
REPO = os.path.abspath(os.path.join(TOOL_DIR, "..", ".."))
CACHE = os.path.join(TOOL_DIR, "cache")
CONFIG = os.path.join(TOOL_DIR, "config")
CONTENT = os.path.join(REPO, "content")
PACK_DIR = os.path.join(CONTENT, "bi-867")
MAP_CONTENT = os.path.join(PACK_DIR, "map")
OUT = os.path.join(REPO, "docs", "prototype-map", "data", "wessex")

USER_AGENT = "MedievalKingdomsDataBot/0.1 (map-baker)"


@dataclass(frozen=True)
class Frame:
    """Кадр среза в MK-LCC-1, км (14 §1.2) и шаг мастер-сетки."""

    x0: float = -3060.0  # км, левый край
    x1: float = -2360.0  # км, правый край
    y0: float = 1430.0  # км, нижний край
    y1: float = 2060.0  # км, верхний край
    step_km: float = 0.2  # мастер-сетка анализа (200 м, 14 §3.2 / B2)

    @property
    def width_km(self) -> float:
        return self.x1 - self.x0

    @property
    def height_km(self) -> float:
        return self.y1 - self.y0

    @property
    def nx(self) -> int:
        return int(round(self.width_km / self.step_km))

    @property
    def ny(self) -> int:
        return int(round(self.height_km / self.step_km))


FRAME = Frame()

_to_lcc = Transformer.from_crs("EPSG:4326", MK_LCC_1, always_xy=True)
_to_geo = Transformer.from_crs(MK_LCC_1, "EPSG:4326", always_xy=True)
_bng_to_geo = Transformer.from_crs("EPSG:27700", "EPSG:4326", always_xy=True)


def lonlat_to_lcc_km(lon, lat):
    x, y = _to_lcc.transform(lon, lat)
    return np.asarray(x) / 1000.0, np.asarray(y) / 1000.0


def lcc_km_to_lonlat(x, y):
    return _to_geo.transform(np.asarray(x) * 1000.0, np.asarray(y) * 1000.0)


def bng_to_lonlat(e, n):
    return _bng_to_geo.transform(e, n)


def lonlat_to_uv(lon, lat):
    """Географические координаты → локальные координаты пакета (u, v) в км: начало — левый верхний угол кадра, v вниз."""
    x, y = lonlat_to_lcc_km(lon, lat)
    return x - FRAME.x0, FRAME.y1 - y


def uv_to_lonlat(u, v):
    return lcc_km_to_lonlat(np.asarray(u) + FRAME.x0, FRAME.y1 - np.asarray(v))


def grid_uv():
    """Центры ячеек мастер-сетки (u, v), км."""
    s = FRAME.step_km
    u = (np.arange(FRAME.nx) + 0.5) * s
    v = (np.arange(FRAME.ny) + 0.5) * s
    return np.meshgrid(u, v)


def north_angle_deg(lon: float, lat: float) -> float:
    """Угол истинного севера относительно «вверх» кадра в точке (по часовой стрелке, градусы)."""
    u0, v0 = lonlat_to_uv(lon, lat)
    u1, v1 = lonlat_to_uv(lon, lat + 0.05)
    return math.degrees(math.atan2(float(u1 - u0), float(v0 - v1)))


def sha256_file(path: str) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def write_json(path: str, data, compact: bool = True) -> None:
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        if compact:
            json.dump(data, f, ensure_ascii=False, separators=(",", ":"), sort_keys=False)
        else:
            json.dump(data, f, ensure_ascii=False, indent=1, sort_keys=False)
        f.write("\n")


def r2(x: float) -> float:
    """Округление координат до 10 м — компактный и детерминированный JSON."""
    return round(float(x), 2)


def stable_seed(text: str) -> int:
    """Детерминированный сид от ID объекта (одинаково на всех устройствах, 14 §2.4.2)."""
    return int.from_bytes(hashlib.sha256(text.encode("utf-8")).digest()[:8], "little")
