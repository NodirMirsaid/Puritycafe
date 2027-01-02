"""Места, экономические объекты и пути: из контента пакета в координаты пакета."""
from __future__ import annotations

import math

import numpy as np

from .common import FRAME, lonlat_to_uv
from .content import fx, map_file, places

TYPE_TO_KIND = {
    "monastery": "minster",
    "settlement": "village",
    "longphort": "camp",
    "burh": "burh",
    "battle_site": "battle_site",
    "council_site": "council_site",
    "holy_site": "holy_site",
}


def _name(p, lang):
    for n in p.get("names", []):
        if n.get("lang") == lang and not n.get("modern"):
            return n["text"]
    return None


def _modern(p):
    for n in p.get("names", []):
        if n.get("lang") == "ru":
            return n["text"]
    return None


def build_sites():
    pl = {p["id"]: p for p in places()}
    over = {s["place"]: s for s in map_file("sites")}
    out = []
    missing = []
    for pid, p in pl.items():
        o = over.get(pid, {})
        ll = o.get("lonlat") or p.get("lonlat")
        if not ll:
            if o:
                missing.append(pid)
            continue
        lon, lat = fx(ll[0]), fx(ll[1])
        u, v = lonlat_to_uv(lon, lat)
        u, v = float(u), float(v)
        if not (0 <= u <= FRAME.width_km and 0 <= v <= FRAME.height_km):
            continue
        kind = o.get("kind") or TYPE_TO_KIND.get(p["type"], "village")
        name = _name(p, "ang") or _name(p, "cy") or _name(p, "sga") or _name(p, "la") or _modern(p)
        rel = (o.get("claims") or [{}])[0].get("reliability") if o.get("lonlat") else p.get("location_reliability")
        out.append({
            "id": pid,
            "name": name,
            "ru": _modern(p),
            "kind": kind,
            "rank": int(o.get("rank", 4)),
            "level": int(o.get("level", 1)),
            "state": o.get("state", "active"),
            "county": p.get("county"),
            "u": round(u, 2),
            "v": round(v, 2),
            "loc": rel or "B",
            "merge": o.get("merge_into"),
            "label_kind": o.get("label_kind"),
        })
    out.sort(key=lambda s: (s["rank"], s["id"]))
    return out, missing


def _via_to_uv(via, site_index):
    pts = []
    for w in via:
        if isinstance(w, str):
            s = site_index.get(w)
            if s is None:
                raise KeyError(f"route via unknown place {w}")
            pts.append((s["u"], s["v"]))
        else:
            u, v = lonlat_to_uv(fx(w[0]), fx(w[1]))
            pts.append((float(u), float(v)))
    return np.array(pts)


def _densify(pts, step=1.5):
    out = [pts[0]]
    for a, b in zip(pts[:-1], pts[1:]):
        d = math.hypot(b[0] - a[0], b[1] - a[1])
        n = max(1, int(d / step))
        for k in range(1, n + 1):
            out.append(a + (b - a) * (k / n))
    return np.array(out)


def build_routes(sites):
    idx = {s["id"]: s for s in sites}
    routes = []
    for r in map_file("routes"):
        pts = _via_to_uv(r["via"], idx)
        name = None
        ru = None
        for n in r.get("names", []):
            if n.get("lang") == "ang":
                name = n["text"]
            if n.get("lang") == "ru":
                ru = n["text"]
        kind = r["kind"]
        if kind in ("herepath", "dyke", "sea_lane"):
            # тропы и валы идут не по линейке: лёгкое сглаживание (рукой), морские пути — плавные дуги
            from .hydro import chaikin
            pts = chaikin(_densify(pts, 4.0), 3)
        else:
            pts = _densify(pts, 2.0)
        routes.append({
            "id": r["id"], "kind": kind, "margary": r.get("margary"), "name": name, "ru": ru,
            "cond": r.get("condition_867", "usable"), "rel": r.get("reliability", "C"),
            "pts": pts,
        })
    return routes


def build_eco(sites):
    idx = {s["id"]: s for s in sites}
    out = []
    for e in map_file("eco"):
        if e.get("lonlat"):
            u, v = lonlat_to_uv(fx(e["lonlat"][0]), fx(e["lonlat"][1]))
            u, v = float(u), float(v)
        elif e.get("site") in idx:
            s = idx[e["site"]]
            # эмблема — рядом с виньеткой места, со сдвигом (14 §2.4.7: «у места, к которому относится»)
            ang = {"mint": -40, "market": 40, "watermill": 140, "saltern": 200,
                                                "quarry": 100, "fishery": 160}.get(e["kind"], 60)
            u = s["u"] + 2.2 * math.cos(math.radians(ang))
            v = s["v"] + 1.6 * math.sin(math.radians(ang))
        else:
            continue
        if not (0 <= u <= FRAME.width_km and 0 <= v <= FRAME.height_km):
            continue
        ru = None
        for n in e.get("names", []):
            if n.get("lang") == "ru":
                ru = n["text"]
        out.append({"id": e["id"], "kind": e["kind"], "site": e.get("site"), "county": e.get("county"), "goods": e.get("goods"),
                    "u": round(u, 2), "v": round(v, 2), "rel": e.get("reliability", "C"), "ru": ru,
                    "state": e.get("state", "active")})
    return out
