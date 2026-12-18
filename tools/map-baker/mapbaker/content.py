"""Чтение контента карты: content/bi-867/map/*.yaml, places пакета, реестр источников."""
from __future__ import annotations

import glob
import os

import numpy as np
import yaml
from PIL import Image, ImageDraw

from .common import CONTENT, FRAME, MAP_CONTENT, PACK_DIR, lonlat_to_uv


def load_yaml(path: str):
    with open(path, encoding="utf-8") as f:
        return yaml.safe_load(f)


def map_file(name: str):
    p = os.path.join(MAP_CONTENT, name + ".yaml")
    return load_yaml(p) if os.path.exists(p) else []


def fx(v) -> float:
    return float(v)


def lonlat_list_to_uv(pts):
    lon = np.array([fx(p[0]) for p in pts])
    lat = np.array([fx(p[1]) for p in pts])
    u, v = lonlat_to_uv(lon, lat)
    return np.stack([u, v], axis=1)


def places():
    out = []
    files = [os.path.join(PACK_DIR, "places.yaml")] + sorted(glob.glob(os.path.join(PACK_DIR, "places", "*.yaml")))
    for f in files:
        if os.path.exists(f):
            out += load_yaml(f) or []
    return out


def sources():
    return {s["id"]: s for s in load_yaml(os.path.join(CONTENT, "sources.yaml"))}


def counties():
    return load_yaml(os.path.join(PACK_DIR, "counties.yaml"))


def polygon_mask_factory(step_km: float | None = None, scale: int = 1):
    step = step_km or FRAME.step_km
    nx = int(round(FRAME.width_km / step))
    ny = int(round(FRAME.height_km / step))

    def mask(poly_uv):
        img = Image.new("L", (nx * scale, ny * scale), 0)
        d = ImageDraw.Draw(img)
        k = scale / step
        d.polygon([(float(x) * k, float(y) * k) for x, y in poly_uv], fill=255)
        a = np.asarray(img) > 127
        if scale > 1:
            a = a.reshape(ny, scale, nx, scale).mean(axis=(1, 3)) > 0.5
        return a

    return mask


def line_mask_factory(step_km: float | None = None, scale: int = 1):
    """Маска полосы вдоль ломаной (км пакета) заданной ширины, км — для проток (coast_edits: channel)."""
    step = step_km or FRAME.step_km
    nx = int(round(FRAME.width_km / step))
    ny = int(round(FRAME.height_km / step))

    def mask(line_uv, width_km):
        img = Image.new("L", (nx * scale, ny * scale), 0)
        d = ImageDraw.Draw(img)
        k = scale / step
        pts = [(float(x) * k, float(y) * k) for x, y in line_uv]
        w = max(1, int(round(width_km * k)))
        d.line(pts, fill=255, width=w, joint="curve")
        r = w / 2.0
        for x, y in pts:
            d.ellipse([x - r, y - r, x + r, y + r], fill=255)
        a = np.asarray(img) > 127
        if scale > 1:
            a = a.reshape(ny, scale, nx, scale).mean(axis=(1, 3)) > 0.25
        return a

    return mask
