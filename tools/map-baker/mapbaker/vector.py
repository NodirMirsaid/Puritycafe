"""Векторные слои: Natural Earth 1:10m (берег, реки, озёра), проекция в координаты пакета, растеризация."""
from __future__ import annotations

import json
import os

import numpy as np
from PIL import Image, ImageDraw
from shapely import affinity
from shapely.geometry import LineString, MultiLineString, MultiPolygon, Polygon, mapping, shape
from shapely.ops import linemerge, transform, unary_union

from .common import CACHE, FRAME, lonlat_to_uv
from .fetch import frame_polygon_lonlat


def _ne(name: str):
    with open(os.path.join(CACHE, "natural_earth", name + ".geojson"), encoding="utf-8") as f:
        return json.load(f)["features"]


def to_uv(geom):
    def f(x, y, z=None):
        u, v = lonlat_to_uv(np.asarray(x), np.asarray(y))
        return u, v

    return transform(f, geom)


def frame_uv_box():
    return Polygon([(0, 0), (FRAME.width_km, 0), (FRAME.width_km, FRAME.height_km), (0, FRAME.height_km)])


def load_clipped(name: str, pad_deg: float = 0.5):
    frame = frame_polygon_lonlat().buffer(pad_deg)
    out = []
    for ft in _ne(name):
        g = shape(ft["geometry"])
        if not g.intersects(frame):
            continue
        g = g.intersection(frame)
        if g.is_empty:
            continue
        out.append((ft["properties"], to_uv(g)))
    return out


def land_geometry():
    parts = [g for _, g in load_clipped("ne_10m_land")] + [g for _, g in load_clipped("ne_10m_minor_islands")]
    return unary_union(parts).buffer(0)


def lakes_geometry():
    parts = [g for _, g in load_clipped("ne_10m_lakes")] + [g for _, g in load_clipped("ne_10m_lakes_europe")]
    return unary_union(parts).buffer(0) if parts else Polygon()


def polygons_of(g):
    if g.is_empty:
        return []
    if isinstance(g, Polygon):
        return [g]
    if isinstance(g, MultiPolygon):
        return list(g.geoms)
    return [p for p in getattr(g, "geoms", []) if isinstance(p, Polygon)]


def lines_of(g):
    if g.is_empty:
        return []
    if isinstance(g, LineString):
        return [g]
    if isinstance(g, MultiLineString):
        return list(g.geoms)
    out = []
    for p in getattr(g, "geoms", []):
        out += lines_of(p)
    return out


def rasterize(geom, value: int = 1, base: np.ndarray | None = None, scale: int = 1) -> np.ndarray:
    """Растеризация полигонов (с дырами) в сетку кадра. scale — суперсэмплинг для гладкого края."""
    nx, ny = FRAME.nx * scale, FRAME.ny * scale
    img = Image.new("L", (nx, ny), 0)
    d = ImageDraw.Draw(img)
    k = scale / FRAME.step_km
    for p in polygons_of(geom):
        d.polygon([(x * k, y * k) for x, y in p.exterior.coords], fill=255)
        for hole in p.interiors:
            d.polygon([(x * k, y * k) for x, y in hole.coords], fill=0)
    a = np.asarray(img) > 127
    if scale > 1:
        a = a.reshape(FRAME.ny, scale, FRAME.nx, scale).mean(axis=(1, 3)) > 0.5
    if base is None:
        return a.astype(np.uint8) * value
    base = base.copy()
    base[a] = value
    return base


def coords_r(line, nd: int = 2):
    return [[round(x, nd), round(y, nd)] for x, y in line.coords]


def rivers():
    """Реки NE 1:10m (+ европейское дополнение), склеенные по имени, в координатах пакета."""
    by_name: dict[str, list] = {}
    meta: dict[str, dict] = {}
    for layer in ("ne_10m_rivers_lake_centerlines", "ne_10m_rivers_europe"):
        for props, g in load_clipped(layer):
            name = props.get("name_en") or props.get("name") or ""
            key = name or f"_anon_{len(by_name)}"
            for ln in lines_of(g.intersection(frame_uv_box())):
                by_name.setdefault(key, []).append(ln)
            sr = props.get("scalerank")
            m = meta.setdefault(key, {"name": name, "scalerank": sr, "layer": layer})
            if sr is not None and (m["scalerank"] is None or sr < m["scalerank"]):
                m["scalerank"] = sr
    out = []
    for key in sorted(by_name):
        merged = linemerge(unary_union(by_name[key]))
        for ln in lines_of(merged):
            if ln.length < 2.0:
                continue
            out.append({"name": meta[key]["name"], "scalerank": meta[key]["scalerank"], "line": ln.simplify(0.15)})
    return out


def coastline_rings(land):
    """Кольца берега (внешние и внутренние контуры суши) внутри кадра, по убыванию длины."""
    rings = []
    fb = frame_uv_box()
    for p in polygons_of(land):
        for ring in [p.exterior] + list(p.interiors):
            ln = LineString(ring.coords).intersection(fb.buffer(5))
            rings += [r for r in lines_of(ln) if r.length > 0.6]
    rings.sort(key=lambda r: -r.length)
    return rings
