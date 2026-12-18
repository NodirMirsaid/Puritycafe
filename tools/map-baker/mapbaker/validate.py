"""Проверка контента карты content/bi-867/map/*.yaml (VAL-G, 14 §9.3; правила claims — 12 §1.9).

Блокирующие ошибки (код возврата 1):
  MAP-V01 повтор id;            MAP-V02 ссылка на неизвестное место / графство;
  MAP-V03 источник вне закрытого реестра content/sources.yaml (как VAL-C14);
  MAP-V04 неизвестный класс достоверности (A | B | C | game);
  MAP-V05 координаты: не десятичные строки/числа или вне кадра среза (+ запас 60 км);
  MAP-V06 объект без claims (места с собственной точкой, пути, покров, правки берега, экономика);
  MAP-V07 неизвестный kind;      MAP-V08 полигон < 3 точек.
Предупреждения: «[проверить]» в локусе (счётчик), класс C у существования — только подсчёт для отчёта.
"""
from __future__ import annotations

import re

from . import content as C
from .common import FRAME, lonlat_to_uv

REL = {"A", "B", "C", "game"}
SITE_KINDS = {"royal_vill", "minster", "roman_town", "wic", "burh", "village", "camp", "ruin", "battle_site",
              "council_site", "holy_site"}
ROUTE_KINDS = {"roman_road", "herepath", "track", "sea_lane", "dyke"}
LC_KINDS = {"forest", "marsh", "moor", "heath", "down", "floodplain"}
ECO_KINDS = {"saltern", "lead_mine", "iron_works", "tin_works", "watermill", "fishery", "quarry", "mint", "market",
             "pasture", "woodland_use"}
NUM = re.compile(r"^-?\d+(\.\d+)?$")
MARGIN_KM = 60.0


class Report:
    def __init__(self):
        self.errors: list[str] = []
        self.warnings: list[str] = []
        self.check_marks = 0
        self.rel_count = {"A": 0, "B": 0, "C": 0, "game": 0}

    def err(self, code, where, msg):
        self.errors.append(f"{code} {where}: {msg}")


def _claims(rep, where, claims, srcs, required=True):
    if not claims:
        if required:
            rep.err("MAP-V06", where, "нет claims")
        return
    for c in claims:
        r = c.get("reliability")
        if r not in REL:
            rep.err("MAP-V04", where, f"класс достоверности {r!r}")
        else:
            rep.rel_count[r] += 1
        for s in c.get("sources") or []:
            if s.get("src") not in srcs:
                rep.err("MAP-V03", where, f"источник {s.get('src')!r} вне реестра")
            if "[проверить" in str(s.get("locus", "")):
                rep.check_marks += 1
        if not c.get("sources") and r != "game":
            rep.err("MAP-V06", where, "claim без sources")


def _names(rep, where, names, srcs):
    for n in names or []:
        if n.get("src") and n["src"] not in srcs:
            rep.err("MAP-V03", where, f"источник имени {n['src']!r} вне реестра")
        if n.get("reliability") and n["reliability"] not in REL:
            rep.err("MAP-V04", where, f"класс имени {n['reliability']!r}")


def _pt(rep, where, p):
    if not (isinstance(p, (list, tuple)) and len(p) == 2):
        rep.err("MAP-V05", where, f"точка {p!r}")
        return
    for x in p:
        if not (isinstance(x, (int, float)) or (isinstance(x, str) and NUM.match(x))):
            rep.err("MAP-V05", where, f"координата {x!r} не десятичная")
            return
    u, v = lonlat_to_uv(float(p[0]), float(p[1]))
    if not (-MARGIN_KM <= float(u) <= FRAME.width_km + MARGIN_KM and -MARGIN_KM <= float(v) <= FRAME.height_km + MARGIN_KM):
        rep.err("MAP-V05", where, f"точка {p} вне кадра")


def _poly(rep, where, poly):
    if not poly or len(poly) < 3:
        rep.err("MAP-V08", where, "полигон < 3 точек")
        return
    for p in poly:
        _pt(rep, where, p)


def check() -> Report:
    rep = Report()
    srcs = C.sources()
    places = {p["id"]: p for p in C.places()}
    counties = {c["id"] for c in C.counties()}
    seen: set[str] = set()

    def uid(where, i):
        if i in seen:
            rep.err("MAP-V01", where, f"повтор id {i}")
        seen.add(i)

    for s in C.map_file("sites"):
        w = f"sites:{s.get('place')}"
        uid(w, "site:" + str(s.get("place")))
        if s.get("place") not in places:
            rep.err("MAP-V02", w, "место не найдено в places")
        if s.get("kind") not in SITE_KINDS:
            rep.err("MAP-V07", w, f"kind {s.get('kind')!r}")
        if s.get("merge_into") and s["merge_into"] not in places:
            rep.err("MAP-V02", w, f"merge_into {s['merge_into']}")
        if s.get("lonlat"):
            _pt(rep, w, s["lonlat"])
            _claims(rep, w, s.get("claims"), srcs)
        elif s.get("claims"):
            _claims(rep, w, s.get("claims"), srcs, required=False)

    for r in C.map_file("routes"):
        w = f"routes:{r.get('id')}"
        uid(w, r.get("id"))
        if r.get("kind") not in ROUTE_KINDS:
            rep.err("MAP-V07", w, f"kind {r.get('kind')!r}")
        if r.get("reliability") not in REL:
            rep.err("MAP-V04", w, f"reliability {r.get('reliability')!r}")
        for p in r.get("via") or []:
            if isinstance(p, str):
                if p not in places:
                    rep.err("MAP-V02", w, f"опорная точка {p}")
            else:
                _pt(rep, w, p)
        _names(rep, w, r.get("names"), srcs)
        _claims(rep, w, r.get("claims"), srcs, required=r.get("kind") != "track")

    for name, kinds in (("landcover", LC_KINDS), ("coast_edits", None)):
        for it in C.map_file(name):
            w = f"{name}:{it.get('id')}"
            uid(w, it.get("id"))
            if kinds and it.get("kind") not in kinds:
                rep.err("MAP-V07", w, f"kind {it.get('kind')!r}")
            if it.get("reliability") not in REL:
                rep.err("MAP-V04", w, f"reliability {it.get('reliability')!r}")
            _poly(rep, w, it.get("polygon"))
            _names(rep, w, it.get("names"), srcs)
            _claims(rep, w, it.get("claims"), srcs)

    for it in C.map_file("rivers"):
        w = f"rivers:{it.get('id')}"
        uid(w, it.get("id"))
        _pt(rep, w, it.get("label_at"))
        _names(rep, w, it.get("names"), srcs)
        _claims(rep, w, it.get("claims"), srcs)

    for it in C.map_file("labels"):
        w = f"labels:{it.get('id')}"
        uid(w, it.get("id"))
        for p in it.get("path") or []:
            _pt(rep, w, p)
        _names(rep, w, it.get("names"), srcs)

    for e in C.map_file("eco"):
        w = f"eco:{e.get('id')}"
        uid(w, e.get("id"))
        if e.get("kind") not in ECO_KINDS:
            rep.err("MAP-V07", w, f"kind {e.get('kind')!r}")
        if e.get("site") and e["site"] not in places:
            rep.err("MAP-V02", w, f"site {e['site']}")
        if e.get("county") and e["county"] not in counties:
            rep.err("MAP-V02", w, f"county {e['county']}")
        if not e.get("site") and not e.get("lonlat"):
            rep.err("MAP-V05", w, "нет ни site, ни lonlat")
        if e.get("lonlat"):
            _pt(rep, w, e["lonlat"])
        if e.get("reliability") not in REL:
            rep.err("MAP-V04", w, f"reliability {e.get('reliability')!r}")
        _claims(rep, w, e.get("claims"), srcs)
    return rep


def run() -> int:
    rep = check()
    for e in rep.errors:
        print("  ✗", e)
    rc = rep.rel_count
    print(f"контент карты: {len(rep.errors)} блокирующих; claims A/B/C/game = {rc['A']}/{rc['B']}/{rc['C']}/{rc['game']}; "
          f"локусов «[проверить]»: {rep.check_marks}")
    return 1 if rep.errors else 0
