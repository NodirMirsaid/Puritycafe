"""Полигоны графств среза (12 §5.2) из административных графств Англии и Уэльса на 1961 г. (ONS, OGL v3.0).

Алгоритм и обоснование — config/shires_867.yaml. Выход: полигоны графств игры (координаты пакета, км),
классы достоверности unit/boundary, держава на 1.1.867, полигоны держав и общие рёбра границ.
"""
from __future__ import annotations

import os

import numpy as np
import shapefile
import yaml
from pyproj import Transformer
from shapely.geometry import LineString, MultiLineString, Polygon, shape
from shapely.ops import linemerge, transform, unary_union

from .common import CACHE, CONFIG, lonlat_to_uv
from .vector import frame_uv_box, lines_of, polygons_of

_bng = Transformer.from_crs("EPSG:27700", "EPSG:4326", always_xy=True)


def _to_uv(g):
    def f(x, y, z=None):
        lon, lat = _bng.transform(np.asarray(x), np.asarray(y))
        return lonlat_to_uv(lon, lat)

    return transform(f, g)


def load_config():
    with open(os.path.join(CONFIG, "shires_867.yaml"), encoding="utf-8") as fh:
        return yaml.safe_load(fh)


def build():
    cfg = load_config()
    path = os.path.join(CACHE, "ons1961", "Administrative Counties (December 1961)")
    r = shapefile.Reader(path)
    recs = []
    for sr in r.iterShapeRecords():
        name = sr.record["LA61NM"]
        g = shape(sr.shape.__geo_interface__)
        if not g.is_valid:
            g = g.buffer(0)
        g = g.simplify(60.0)  # 60 м в BNG — достаточно для 200-м сетки
        recs.append({"name": name, "geom": g})
    hist: dict[int, str] = {}
    key = cfg["key_district"]
    over = cfg.get("district_override", {})
    def _match(name: str, table: dict):
        # Имена районов сами содержат запятые («Bristol, City and County of CB», «Peterborough, City of MB»),
        # поэтому ключ ищется и среди частей списка, и как подстрока полного имени записи — иначе такие ключи
        # молча не срабатывали (ревизия: Бристоль уходил в Сомерсет, Сок Питерборо — в Линкольншир).
        members = [m.strip() for m in name.split(",")]
        for k, val in table.items():
            if k in members or ("," in k and k in name):
                return val
        return None

    for i, rc in enumerate(recs):
        h = _match(rc["name"], over) or _match(rc["name"], key)
        if h:
            hist[i] = h
    unmatched = [k for k in list(over) + list(key) if not any(_match(rc["name"], {k: 1}) for rc in recs)]
    if unmatched:
        raise SystemExit("MAP-B03 ключи config/shires_867.yaml не найдены в слое 1961 г.: " + ", ".join(unmatched))
    # Оставшиеся (городские графства, части) — графство соседа с самой длинной общей границей.
    pending = [i for i in range(len(recs)) if i not in hist]
    for _ in range(10):
        if not pending:
            break
        nxt = []
        for i in pending:
            gi = recs[i]["geom"]
            best, blen = None, 0.0
            for j, h in hist.items():
                gj = recs[j]["geom"]
                if not gi.buffer(1.0).intersects(gj):
                    continue
                ln = gi.buffer(30.0).intersection(gj.boundary).length
                if ln > blen:
                    best, blen = h, ln
            if best is None:
                nxt.append(i)
            else:
                hist[i] = best
        pending = nxt
    # Острова и отрезанные куски — графство ближайшего назначенного полигона (≤ 50 км: Силли).
    still = []
    for i in pending:
        gi = recs[i]["geom"]
        best, bd = None, 50000.0
        for j, h in hist.items():
            d = gi.distance(recs[j]["geom"])
            if d < bd:
                best, bd = h, d
        if best is None:
            still.append(i)
        else:
            hist[i] = best
    unknown = [recs[i]["name"] for i in still]
    by_hist: dict[str, list] = {}
    for i, h in hist.items():
        by_hist.setdefault(h, []).append(recs[i]["geom"])
    fb = frame_uv_box().buffer(40)
    counties = []
    for cid, c in cfg["cty"].items():
        parts = []
        for h in c["parts"]:
            parts += by_hist.get(h, [])
        if not parts:
            continue
        g = unary_union(parts).buffer(25.0).buffer(-25.0)  # закрыть щели между районами
        g = _to_uv(g).intersection(fb)
        if g.is_empty:
            continue
        g = g.simplify(0.12)
        counties.append({"id": cid, "geom": g, "unit": c["unit"], "boundary": c["boundary"], "note": c["note"]})
    realm_of = {}
    for realm, ids in cfg["realm"].items():
        for cid in ids:
            realm_of[cid] = realm
    for c in counties:
        c["realm"] = realm_of.get(c["id"])
    return counties, unknown


def shared_edges(counties, tol: float = 0.25):
    """Общие рёбра соседних графств (для пунктира границ графств и полос держав)."""
    edges = []
    n = len(counties)
    for i in range(n):
        gi = counties[i]["geom"]
        bi = gi.boundary
        for j in range(i + 1, n):
            gj = counties[j]["geom"]
            if not gi.buffer(tol).intersects(gj):
                continue
            seg = bi.intersection(gj.buffer(tol))
            ls = [l for l in lines_of(seg) if l.length > 0.5]
            if not ls:
                continue
            merged = linemerge(MultiLineString(ls)) if len(ls) > 1 else ls[0]
            for ln in lines_of(merged):
                if ln.length < 1.0:
                    continue
                edges.append({
                    "a": counties[i]["id"], "b": counties[j]["id"],
                    "realm_a": counties[i]["realm"], "realm_b": counties[j]["realm"],
                    "line": ln,
                })
    return edges


def realm_polygons(counties):
    by: dict[str, list] = {}
    for c in counties:
        if c["realm"]:
            by.setdefault(c["realm"], []).append(c["geom"])
    return {k: unary_union(v).buffer(0.05).buffer(-0.05) for k, v in by.items()}
