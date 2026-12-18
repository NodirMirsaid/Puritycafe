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
    """Кадр среза: прямоугольник в MK-LCC-1, повёрнутый так, чтобы истинный север в центре кадра смотрел вверх.

    Почему поворот (CR-14-MAP-01, см. docs/dev/map-baker.md): у MK-LCC-1 центральный меридиан 40° в. д., поэтому
    Британия в осях проекции наклонена на ≈ 30° (север смотрит вправо-вверх). Кадр 14 §1.2, заданный прямоугольником
    в осях проекции, захватывал Ирландию и Бискай и клал остров «набок». Поворот — подобие (без искажений),
    поэтому все свойства MK-LCC-1 (конформность, масштаб) сохраняются; обратный переход в мировые координаты —
    `uv_to_lcc_km` (параметры записаны в manifest.json пакета).
    """

    center_lonlat: tuple = (-2.0, 51.6)  # центр кадра (между Уэссексом и Мерсией)
    width_km: float = 700.0
    height_km: float = 630.0
    step_km: float = 0.2  # мастер-сетка анализа (200 м, 14 §3.2 / B2)

    @property
    def nx(self) -> int:
        return int(round(self.width_km / self.step_km))

    @property
    def ny(self) -> int:
        return int(round(self.height_km / self.step_km))


FRAME = Frame()

_to_lcc = Transformer.from_crs("EPSG:4326", MK_LCC_1, always_xy=True)
_to_geo = Transformer.from_crs(MK_LCC_1, "EPSG:4326", always_xy=True)


def lonlat_to_lcc_km(lon, lat):
    x, y = _to_lcc.transform(np.asarray(lon, dtype=float), np.asarray(lat, dtype=float))
    return np.asarray(x) / 1000.0, np.asarray(y) / 1000.0


def lcc_km_to_lonlat(x, y):
    lon, lat = _to_geo.transform(np.asarray(x, dtype=float) * 1000.0, np.asarray(y, dtype=float) * 1000.0)
    return np.asarray(lon), np.asarray(lat)


def _frame_params():
    cx, cy = lonlat_to_lcc_km(*FRAME.center_lonlat)
    nx_, ny_ = lonlat_to_lcc_km(FRAME.center_lonlat[0], FRAME.center_lonlat[1] + 0.1)
    rot = math.atan2(float(nx_ - cx), float(ny_ - cy))  # угол севера от оси y проекции, по часовой
    return float(cx), float(cy), rot


CX, CY, ROT = _frame_params()
ROT_DEG = math.degrees(ROT)


def lcc_km_to_uv(x, y):
    """MK-LCC-1 (км) → координаты пакета (u вправо, v вниз; начало — левый верхний угол кадра), км."""
    dx = np.asarray(x) - CX
    dy = np.asarray(y) - CY
    c, s = math.cos(ROT), math.sin(ROT)
    # поворот на +ROT (против часовой) кладёт север на ось y
    xr = dx * c - dy * s
    yr = dx * s + dy * c
    return xr + FRAME.width_km / 2.0, FRAME.height_km / 2.0 - yr


def uv_to_lcc_km(u, v):
    xr = np.asarray(u) - FRAME.width_km / 2.0
    yr = FRAME.height_km / 2.0 - np.asarray(v)
    c, s = math.cos(ROT), math.sin(ROT)
    dx = xr * c + yr * s
    dy = -xr * s + yr * c
    return dx + CX, dy + CY


def lonlat_to_uv(lon, lat):
    return lcc_km_to_uv(*lonlat_to_lcc_km(lon, lat))


def uv_to_lonlat(u, v):
    return lcc_km_to_lonlat(*uv_to_lcc_km(u, v))


def frame_affine() -> dict:
    """Параметры перехода пакет → MK-LCC-1 для manifest.json (метры)."""
    return {
        "crs": MK_LCC_1,
        "center_lcc_m": [round(CX * 1000.0, 1), round(CY * 1000.0, 1)],
        "rotation_deg": round(ROT_DEG, 6),
        "formula": "xr=u-W/2; yr=H/2-v; x=CX+xr*cos(r)+yr*sin(r); y=CY-xr*sin(r)+yr*cos(r) (км; r=rotation_deg)",
        "width_km": FRAME.width_km,
        "height_km": FRAME.height_km,
    }


def grid_uv(step_km: float | None = None):
    """Центры ячеек сетки (u, v), км."""
    s = step_km or FRAME.step_km
    nx = int(round(FRAME.width_km / s))
    ny = int(round(FRAME.height_km / s))
    u = (np.arange(nx) + 0.5) * s
    v = (np.arange(ny) + 0.5) * s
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
