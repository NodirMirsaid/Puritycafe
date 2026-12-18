"""Сборка пакета карты docs/prototype-map/data/wessex (шаги B2–B9 14 §8.3), офлайн по кэшу.

Выход (координаты — км пакета: u вправо, v вниз от левого верхнего угла кадра):
  manifest.json      — кадр, переход в MK-LCC-1, файлы, хэши, LOD, лицензии
  base_{season}.webp — подложка 4 px/км по сезонам (велень + отмывки + светотень)
  heightmap16.png    — высоты, 16 бит: h = v / 10 − 1000 м (400 м/px)
  hillshade.png      — светотень 8 бит (400 м/px)
  watermask.png      — RGBA: R море, G озёра, B болото, A весенний разлив (400 м/px)
  coast_sdf.png      — знаковое расстояние до берега: d_км = (v − 128) / 8 (> 0 — море), 400 м/px
  counties_id.png    — R = индекс графства в shires.json + 1 (400 м/px) — хит-тест
  water.json, relief.json, vegetation.json, routes.json, shires.json, sites.json, labels.json, sea.json
"""
from __future__ import annotations

import json
import math
import os
import time

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

from . import content as C
from . import dem as D
from . import fields as FL
from . import hydro as H
from . import labels as L
from . import landcover as LC
from . import paint as PT
from . import relief as R
from . import shires as SH
from . import sites as ST
from .common import FRAME, OUT, frame_affine, sha256_file, stable_seed, write_json

STEP = FRAME.step_km  # 0,2 км
STEP4 = 0.4
WATERLINE_KM = [0.35, 0.8, 1.4, 2.2, 3.2, 4.5, 6.2]


def _down2(a, how="mean"):
    ny, nx = a.shape
    a = a[: ny // 2 * 2, : nx // 2 * 2]
    r = a.reshape(ny // 2, 2, nx // 2, 2)
    if how == "max":
        return r.max(axis=(1, 3))
    return r.mean(axis=(1, 3))


def _flat(pts, nd=2):
    return [round(float(v), nd) for p in pts for v in p]


def _png16(a, path):
    Image.fromarray(a.astype(np.uint16)).save(path, optimize=True)


def _log(t0, msg):
    print(f"[{time.time() - t0:6.1f} с] {msg}", flush=True)


def _report_site_placement(sites, counties, cid, sea4):
    """Сверка слоёв (предупреждения): точка места в море по маске пакета; графство места (контент) ≠ графство
    под точкой (полигоны 1961 г.). Места вне полигонов среза (Ирландия) на графство не проверяются."""
    ids = [c["id"] for c in counties]
    known = set(ids)
    for s in sites:
        r, c = int(s["v"] / STEP4), int(s["u"] / STEP4)
        if not (0 <= r < sea4.shape[0] and 0 <= c < sea4.shape[1]):
            continue
        if sea4[r, c]:
            print(f"  ! место в море (маска 400 м): {s['id']}")
        k = int(cid[r, c]) - 1
        got = ids[k] if k >= 0 else None
        if s.get("county") and got and s["county"] != got:
            note = "" if s["county"] in known else " (графства нет в config/shires_867.yaml)"
            print(f"  ! {s['id']}: графство в контенте {s['county']}, под точкой {got}{note}")


def _lock_digest() -> str:
    from .fetch import LOCK
    return sha256_file(LOCK)


def _check_islands(sea, edits):
    """Острова, которые обязаны быть островами в 867 г. (12 §3.3.2: Танет — C03, Шеппи — C25): точка
    `island_at` правки не должна быть связана по суше с точкой `mainland_at`. Ошибка останавливает пекаря —
    иначе грубая сетка тихо «сухопутит» пролив."""
    bad = []
    # Проверка на мастер-сетке (200 м) и на сетке пакета (400 м: watermask.png, по которой рисует рендерер).
    for step, m in ((STEP, sea), (STEP4, _down2(sea.astype(np.float32)) > 0.5)):
        lab, _ = ndimage.label(~m)
        for e in edits:
            if not (e.get("island_at") and e.get("mainland_at")):
                continue
            ids = []
            for p in (e["island_at"], e["mainland_at"]):
                u, v = C.lonlat_list_to_uv([p])[0]
                ids.append(int(lab[int(v / step), int(u / step)]))
            if ids[0] == 0 or ids[1] == 0:
                bad.append(f"{e['id']} ({step * 1000:.0f} м): контрольная точка попала в море")
            elif ids[0] == ids[1]:
                bad.append(f"{e['id']} ({step * 1000:.0f} м): остров связан с большой землёй")
    if bad:
        raise SystemExit("MAP-B01 острова 867 г.: " + "; ".join(bad))


def run():
    t0 = time.time()
    from .fetch import verify_cache
    verify_cache(strict=True)  # MAP-B02: пакет печётся только из кэша, совпавшего с fetch.lock.json
    os.makedirs(OUT, exist_ok=True)
    pmask = C.polygon_mask_factory(STEP, 2)

    # ---------------------------------------------------------------- B2 DEM
    dem = D.build_dem()
    _log(t0, f"DEM {dem.shape}")

    # ---------------------------------------------------------------- B3 море и правки берега
    edits = C.map_file("coast_edits")
    for e in edits:
        e["polygon_uv"] = C.lonlat_list_to_uv(e["polygon"])
        if e.get("channel"):
            e["channel_uv"] = C.lonlat_list_to_uv(e["channel"])
    sea, extra = H.sea_mask(dem, edits, pmask, C.line_mask_factory(STEP, 2))
    for e in edits:
        e["_mask"] = extra["edit_masks"][e["id"]]
    _check_islands(sea, edits)
    lakes = extra["lakes"]
    # Ямы DEM на суше (артефакты плиток: карьеры, водохранилища с отрицательными отметками) — заполняются
    # ближайшей нормальной отметкой суши, иначе светотень даёт «кляксы».
    pits = (dem < 0.0) & ~sea
    if pits.any():
        idx = ndimage.distance_transform_edt(pits | sea, return_distances=False, return_indices=True)
        filled = dem[tuple(idx)]
        dem = np.where(pits, np.maximum(filled, 0.5), dem).astype(np.float32)
    _log(t0, "море")

    # ---------------------------------------------------------------- покров
    lc_items = C.map_file("landcover")
    for it in lc_items:
        it["polygon_uv"] = C.lonlat_list_to_uv(it["polygon"])
    lcm, per_item = LC.masks(dem, sea, lc_items, edits, pmask)
    _log(t0, "покров")

    # ---------------------------------------------------------------- места (нужны для «обжитости» подложки)
    sites, missing = ST.build_sites()
    if missing:
        print("  ! места без координат:", missing)
    settled = np.zeros(dem.shape, bool)
    for s in sites:
        if s["kind"] in ("battle_site", "council_site", "holy_site") or s["state"] in ("not_yet", "ruin"):
            continue
        r = int(s["v"] / STEP)
        c = int(s["u"] / STEP)
        rad = int((3.0 + (4 - min(4, s["rank"])) * 1.6) / STEP)
        r0, r1 = max(0, r - rad), min(dem.shape[0], r + rad + 1)
        c0, c1 = max(0, c - rad), min(dem.shape[1], c + rad + 1)
        yy, xx = np.ogrid[r0:r1, c0:c1]
        settled[r0:r1, c0:c1] |= (yy - r) ** 2 + (xx - c) ** 2 <= rad * rad
    settled &= ~sea

    # ---------------------------------------------------------------- B3 берег, линии воды
    coast, wlines, d_in_sea = H.coast_and_waterlines(sea, WATERLINE_KM)
    sdf = H.signed_distance(sea)
    _log(t0, f"берег: {len(coast)} колец, линии воды: {sum(len(w) for w in wlines)}")

    # ---------------------------------------------------------------- B6 реки по стоку (400 м)
    dem4 = _down2(dem)
    sea4 = _down2(sea.astype(np.float32)) > 0.5
    marsh4 = _down2(lcm["marsh"].astype(np.float32)) > 0.5
    rivers_raw, acc, _ = H.river_network(dem4, sea4 | (_down2(lakes.astype(np.float32)) > 0.5), STEP4, 40.0)
    rivers = []
    for k, r in enumerate(rivers_raw):
        pts, area = r["pts"], r["area"]
        # мелкие реки обрываются в болоте (растворяются в маршах — как на старых картах)
        if area[-1] < 1500:
            rr = (pts[:, 1] / STEP4).astype(int).clip(0, marsh4.shape[0] - 1)
            cc = (pts[:, 0] / STEP4).astype(int).clip(0, marsh4.shape[1] - 1)
            inm = marsh4[rr, cc]
            if inm.any():
                cut = int(np.argmax(inm))
                if cut < 3:
                    continue
                pts, area = pts[: cut + 1], area[: cut + 1]
        sm = H.chaikin(H.simplify_line(pts, 0.12), 3)
        # площадь водосбора интерполируется на сглаженные вершины по длине
        seg = np.hypot(*np.diff(pts, axis=0).T)
        cum = np.concatenate([[0], np.cumsum(seg)])
        seg2 = np.hypot(*np.diff(sm, axis=0).T)
        cum2 = np.concatenate([[0], np.cumsum(seg2)])
        cum2 *= cum[-1] / max(cum2[-1], 1e-9)
        a2 = np.interp(cum2, cum, area)
        rivers.append({"pts": sm, "area": a2})
    _log(t0, f"реки: {len(rivers)}")

    # ---------------------------------------------------------------- B4/B5 рельеф
    hills, rel = R.place_hills(dem4, sea4, STEP4)
    _log(t0, f"холмы: {len(hills)}")

    # ---------------------------------------------------------------- B5 деревья и тростник
    slope200 = D.slope_deg(dem)
    trees = LC.scatter_trees(per_item, lc_items, lcm["forest"], STEP, sea, slope200, lcm["marsh"], settled)
    reeds = LC.scatter_reeds(lcm["marsh"], STEP)
    _log(t0, f"деревья: {len(trees)}, тростник: {len(reeds)}")
    fields, hamlets = FL.build(sites, sea, lcm["forest"], lcm["marsh"], slope200, STEP)
    _log(t0, f"полосы пашни: {len(fields)}, хутора: {len(hamlets)} [ИГРА]")

    # ---------------------------------------------------------------- графства, державы
    counties, unknown = SH.build()
    if unknown:
        print("  ! районы 1961 без графства:", unknown)
    edges = SH.shared_edges(counties)
    realms = SH.realm_polygons(counties)
    _log(t0, f"графства: {len(counties)}, рёбра: {len(edges)}")

    # ---------------------------------------------------------------- пути, экономика
    routes = ST.build_routes(sites)
    eco = ST.build_eco(sites)

    # ---------------------------------------------------------------- подписи
    labels = build_labels(counties, realms, rivers, lc_items, per_item, sites, sea)
    _log(t0, f"подписи: {len(labels)}")

    # ---------------------------------------------------------------- море: волны, корабли
    sea_glyphs = build_sea_glyphs(sea, d_in_sea, routes)

    # ---------------------------------------------------------------- B9 подложка по сезонам
    hill200 = D.hillshade(dem, zfactor=2.2)
    bases = PT.paint_all(dem, sea, lcm, hill200, d_in_sea, settled, FRAME.width_km, FRAME.height_km)
    files = {}
    for name, arr in bases.items():
        p = os.path.join(OUT, f"base_{name}.webp")
        PT.save_webp(arr, p)
        files[f"base_{name}.webp"] = p
    # малая подложка для обзора/первого показа
    small = Image.fromarray(bases["summer"]).resize((bases["summer"].shape[1] // 4, bases["summer"].shape[0] // 4), Image.LANCZOS)
    small.save(os.path.join(OUT, "base_summer_low.webp"), "WEBP", quality=80, method=6)
    files["base_summer_low.webp"] = os.path.join(OUT, "base_summer_low.webp")
    _log(t0, "подложки")

    # ---------------------------------------------------------------- растры данных (400 м)
    _png16(np.clip((dem4 + 1000.0) * 10.0, 0, 65535).round(), os.path.join(OUT, "heightmap16.png"))
    hs4 = _down2(hill200)
    Image.fromarray((hs4 * 255).clip(0, 255).astype(np.uint8)).save(os.path.join(OUT, "hillshade.png"), optimize=True)
    wm = np.zeros(dem4.shape + (4,), np.uint8)
    wm[..., 0] = sea4 * 255
    wm[..., 1] = (_down2(lakes.astype(np.float32)) > 0.5) * 255
    wm[..., 2] = marsh4 * 255
    wm[..., 3] = (_down2(lcm["flood"].astype(np.float32)) > 0.5) * 255
    Image.fromarray(wm, "RGBA").save(os.path.join(OUT, "watermask.png"), optimize=True)
    sdf4 = _down2(sdf)
    Image.fromarray(np.clip(128 + sdf4 * 8.0, 0, 255).astype(np.uint8)).save(os.path.join(OUT, "coast_sdf.png"), optimize=True)
    cid = county_id_raster(counties, dem4.shape, STEP4, sea4)
    Image.fromarray(cid).save(os.path.join(OUT, "counties_id.png"), optimize=True)
    _report_site_placement(sites, counties, cid, sea4)
    for n in ("heightmap16.png", "hillshade.png", "watermask.png", "coast_sdf.png", "counties_id.png"):
        files[n] = os.path.join(OUT, n)

    # ---------------------------------------------------------------- векторные слои
    write_json(os.path.join(OUT, "water.json"), {
        "coast": [_flat(c) for c in coast],
        "waterlines": [{"d": d, "lines": [_flat(l) for l in ls]} for d, ls in zip(WATERLINE_KM, wlines)],
        "rivers": [{"pts": _flat(r["pts"]), "a": [round(float(x)) for x in r["area"]]} for r in rivers],
    })
    write_json(os.path.join(OUT, "relief.json"), {"hills": hills})
    write_json(os.path.join(OUT, "vegetation.json"), {
        "trees": [[t["u"], t["v"], t["sp"], t["s"], t["var"], t["lod"], 1 if t.get("game") else 0] for t in trees],
        "tree_fields": ["u", "v", "species", "scale", "variant", "lod", "game"],
        "reeds": [[r["u"], r["v"], r["k"], r["var"], r["lod"]] for r in reeds],
        "reed_fields": ["u", "v", "kind", "variant", "lod"],
        "areas": [{"id": it["id"], "kind": it["kind"], "rel": it.get("reliability"), "label": bool(it.get("label"))}
                  for it in lc_items],
    })
    write_json(os.path.join(OUT, "routes.json"), {"routes": [
        {k: v for k, v in r.items() if k != "pts"} | {"pts": _flat(r["pts"])} for r in routes]})
    write_json(os.path.join(OUT, "shires.json"), shires_json(counties, edges, realms))
    write_json(os.path.join(OUT, "sites.json"), {"sites": sites, "eco": eco})
    write_json(os.path.join(OUT, "labels.json"), {"labels": labels})
    write_json(os.path.join(OUT, "sea.json"), sea_glyphs)
    write_json(os.path.join(OUT, "fields.json"), {
        "game": True, "note": "[ИГРА] узор пашни и хуторов (14 §2.3 L11/L13, D14-04), не историческое утверждение",
        "fields": [[f["u"], f["v"], f["a"], f["l"], f["w"], f["n"], f["lvl"], f["var"], f["site"]] for f in fields],
        "field_fields": ["u", "v", "angle", "len", "wid", "strips", "lvl", "variant", "site"],
        "hamlets": [[h["u"], h["v"], h["lvl"], h["var"], h["site"]] for h in hamlets],
        "hamlet_fields": ["u", "v", "lvl", "variant", "site"],
    })
    for n in ("fields.json", "water.json", "relief.json", "vegetation.json", "routes.json", "shires.json", "sites.json", "labels.json", "sea.json"):
        files[n] = os.path.join(OUT, n)

    manifest = {
        "id": "map-wessex-867",
        "format": 1,
        "frame": frame_affine(),
        "units": "км пакета: u вправо, v вниз от левого верхнего угла кадра",
        "base_px_per_km": PT.PX_PER_KM,
        "data_px_km": STEP4,
        "seasons": ["winter", "spring", "summer", "autumn"],
        "season_months": {"winter": [12, 1, 2], "spring": [3, 4, 5], "summer": [6, 7, 8], "autumn": [9, 10, 11]},
        "lod_px_per_km": [1.2, 3.0, 7.0, 14.0],
        "encodings": {
            "heightmap16.png": "h_m = v / 10 - 1000",
            "coast_sdf.png": "d_km = (v - 128) / 8; > 0 — море",
            "watermask.png": "R море, G озёра, B болото, A весенний разлив",
            "counties_id.png": "R = индекс в shires.json counties + 1; 0 — вне графств",
        },
        "counts": {"hills": len(hills), "trees": len(trees), "reeds": len(reeds), "rivers": len(rivers),
                   "sites": len(sites), "eco": len(eco), "routes": len(routes), "counties": len(counties), "fields": len(fields), "hamlets": len(hamlets),
                   "labels": len(labels)},
        "files": {k: {"bytes": os.path.getsize(p), "sha256": sha256_file(p)} for k, p in sorted(files.items())},
        "licences": "LICENSES/attribution.md",
        "attribution": ("Рельеф: Mapzen/Tilezen terrain tiles — SRTM, GMTED2010 © USGS; ETOPO1 © NOAA; EU-DEM © Copernicus (EU); "
                        "UK terrain © Environment Agency 2015. Made with Natural Earth. Графства: ONS, OGL v3.0; contains OS data "
                        "© Crown copyright and database right. Pleiades, CC BY 3.0."),
        "generator": "tools/map-baker (python3 tools/map-baker/bake.py bake)",
        # отпечаток исходников: SHA-256 замка tools/map-baker/fetch.lock.json (ревизии и хэши всех 481 файла кэша)
        "sources_lock_sha256": _lock_digest(),
    }
    write_json(os.path.join(OUT, "manifest.json"), manifest, compact=False)
    total = sum(v["bytes"] for v in manifest["files"].values())
    _log(t0, f"пакет: {len(files)} файлов, {total / 1e6:.1f} МБ → {OUT}")
    return manifest


# ====================================================================== вспомогательные


def county_id_raster(counties, shape, step, sea):
    img = Image.new("L", (shape[1], shape[0]), 0)
    d = ImageDraw.Draw(img)
    for i, c in enumerate(counties):
        g = c["geom"]
        polys = [g] if g.geom_type == "Polygon" else [p for p in getattr(g, "geoms", []) if p.geom_type == "Polygon"]
        for p in polys:
            d.polygon([(x / step, y / step) for x, y in p.exterior.coords], fill=i + 1)
            for h in p.interiors:
                d.polygon([(x / step, y / step) for x, y in h.coords], fill=0)
    a = np.asarray(img).copy()
    # Суша без графства у края полигона 1961 г. (берег, возвращённый правками IX в. — Реколвер; приливная
    # Темза, вырезанная из слоя BFC, — Челси) получает ближайшее графство в пределах 2 км: иначе касание
    # такой суши «проваливается» мимо шира.
    gap = (a == 0) & ~sea
    if gap.any():
        dist, idx = ndimage.distance_transform_edt(a == 0, return_indices=True)
        near = a[tuple(idx)]
        fill = gap & (dist * step <= 2.0)
        a[fill] = near[fill]
    a[sea] = 0
    return a


def _rings(g):
    polys = [g] if g.geom_type == "Polygon" else [p for p in getattr(g, "geoms", []) if p.geom_type == "Polygon"]
    out = []
    for p in polys:
        if p.area < 0.5:
            continue
        out.append([_flat(p.exterior.coords)] + [_flat(h.coords) for h in p.interiors])
    return out


def shires_json(counties, edges, realms):
    cty = C.counties()
    by = {c["id"]: c for c in cty}
    out = []
    for c in counties:
        meta = by.get(c["id"], {})
        unit = (meta.get("unit") or {}).get("867", "")
        period = unit.split(" (")[0] if unit else None
        out.append({
            "id": c["id"], "realm": c["realm"], "unit": period, "unit_ru": L.translit_period(period) if period else period,
            "rel_unit": c["unit"], "rel_boundary": c["boundary"], "polys": _rings(c["geom"]),
        })
    return {
        "counties": out,
        "edges": [{"a": e["a"], "b": e["b"], "ra": e["realm_a"], "rb": e["realm_b"], "pts": _flat(np.array(e["line"].coords))} for e in edges],
        "realms": [{"id": k, "polys": _rings(g)} for k, g in sorted(realms.items())],
    }


def build_labels(counties, realms, rivers, lc_items, per_item, sites, sea):
    out = []
    titles = {t["id"]: t for t in C.load_yaml(os.path.join(C.PACK_DIR, "titles.yaml"))}
    realm_name = {}
    for rid in realms:
        t = titles.get(rid)
        if t:
            nb = (t.get("names_by_era") or {}).get("867") or {}
            realm_name[rid] = (nb.get("ru"), (nb.get("period") or {}).get("text"))
    realm_name.setdefault("cornwall_vassal", ("Корнуолл", "Cerniu"))
    realm_name.setdefault("wales", ("Уэльс", "Wealas"))
    for rid, g in sorted(realms.items()):
        big = max((p for p in ([g] if g.geom_type == "Polygon" else g.geoms)), key=lambda p: p.area)
        arc = L.medial_arc(big, frac=0.6)
        if arc is None:
            continue
        ru, per = realm_name.get(rid, (rid, None))
        out.append({"id": f"lbl.{rid}", "kind": "realm", "text": (ru or rid).upper(), "period": per,
                    "path": L.flat(arc), "lod": [0, 1], "prio": 100})
    # графства
    for c in counties:
        g = c["geom"]
        big = max((p for p in ([g] if g.geom_type == "Polygon" else g.geoms)), key=lambda p: p.area)
        if big.area < 300:
            continue
        cx, cy = L.interior_center(big)
        meta = {x["id"]: x for x in C.counties()}.get(c["id"], {})
        unit = ((meta.get("unit") or {}).get("867") or "").split(" (")[0]
        if not unit:
            continue
        parts = [u.strip() for u in unit.split("+")]
        if len(parts) == 2:  # Суссекс + Суррей — две подписи по частям графства (14 CR-14-02)
            pos = [(cx, cy + 14.0), (cx - 8.0, cy - 26.0)]
        else:
            pos = [(cx, cy)]
        for txt, (x, y) in zip(parts, pos):
            ru = L.translit_period(txt)
            out.append({"id": f"lbl.{c['id']}.{txt}", "kind": "county", "text": ru, "period": txt, "auto": True,
                        "at": [round(x, 2), round(y, 2)], "lod": [1, 2], "prio": 80, "county": c["id"]})
    # реки
    for rv in C.map_file("rivers"):
        at = C.lonlat_list_to_uv([rv["label_at"]])[0]
        best, bd, bl = None, 1e9, None
        for r in rivers:
            P = r["pts"]
            d = np.min(np.hypot(P[:, 0] - at[0], P[:, 1] - at[1]))
            if d < bd and r["area"][-1] > 150:
                best, bd = r, d
        per = next((n["text"] for n in rv["names"] if n.get("lang") == "ang"), None)
        ru_mod = next((n["text"] for n in rv["names"] if n.get("lang") == "ru"), None)
        text = L.translit_ang(per) if per else ru_mod
        kind = rv.get("label_kind") or "river"
        if kind == "sea_arm" or best is None or bd > 6.0:
            out.append({"id": f"lbl.{rv['id']}", "kind": "sea_arm" if kind == "sea_arm" else "river", "text": text,
                        "period": per, "modern": ru_mod, "at": [round(float(at[0]), 2), round(float(at[1]), 2)],
                        "lod": [1, 3], "prio": 60, "missing_period": per is None})
            continue
        length = 26.0 if (rv.get("nav") or {}).get("class") == "R1" else 18.0
        path, _ = L.path_along(best["pts"], at, length)
        out.append({"id": f"lbl.{rv['id']}", "kind": "river", "text": text, "period": per, "modern": ru_mod,
                    "path": L.flat(path), "lod": [1, 3] if length > 20 else [2, 3], "prio": 55,
                    "missing_period": per is None})
    # леса с именем
    for it in lc_items:
        if not it.get("label"):
            continue
        m = per_item.get(it["id"])
        from shapely.geometry import Polygon
        poly = Polygon(it["polygon_uv"])
        arc = L.principal_arc(poly, frac=0.7, bend=0.08, n=16)
        per = next((n["text"] for n in it["names"] if n.get("lang") == "ang"), None)
        ru = next((n["text"] for n in it["names"] if n.get("lang") == "ru"), None)
        text = L.translit_ang(per) if per else ru
        out.append({"id": f"lbl.{it['id']}", "kind": "forest", "text": text, "period": per, "modern": ru,
                    "path": L.flat(arc), "lod": [1, 3], "prio": 50})
    # регионы, моря (контент labels.yaml)
    for rg in C.map_file("labels"):
        pts = C.lonlat_list_to_uv(rg["path"]) if rg.get("path") else None
        per = next((n["text"] for n in rg["names"] if n.get("lang") not in ("ru", "en") and not n.get("modern")), None)
        ru = next((n["text"] for n in rg["names"] if n.get("lang") == "ru"), None)
        text = L.translit_ang(per) if (per and rg.get("translit", True)) else (ru or per)
        rec = {"id": f"lbl.{rg['id']}", "kind": rg["kind"], "text": text, "period": per, "modern": ru,
               "lod": rg.get("lod", [0, 2]), "prio": rg.get("prio", 40), "missing_period": per is None}
        if pts is not None and len(pts) > 1:
            rec["path"] = L.flat(H.chaikin(pts, 3))
        elif pts is not None:
            rec["at"] = [round(float(pts[0][0]), 2), round(float(pts[0][1]), 2)]
        out.append(rec)
    return out


def build_sea_glyphs(sea, d_in_sea, routes):
    """Штрихи волн (Пуассон в открытом море, ≥ 4 км от берега) и стартовые позиции кораблей на морских путях."""
    from .landcover import poisson_in_mask
    open_sea = sea & (d_in_sea > 5.0)
    pts = poisson_in_mask(open_sea, STEP, 7.0, 86720, jitter=0.4)
    rng = np.random.default_rng(86721)
    waves = []
    for x, y in pts:
        h = int(rng.integers(0, 64))
        waves.append([round(float(x), 2), round(float(y), 2), int(rng.integers(0, 4)),
                      round(float(0.8 + rng.random() * 0.5), 2), 0 if h < 16 else 1 if h < 40 else 2])
    lanes = [r["id"] for r in routes if r["kind"] == "sea_lane"]
    ships = []
    kinds = {"sea.hamwic_quentovic": "trader", "sea.lundenwic_frisia": "trader", "sea.sandwich_quentovic": "trader",
             "sea.northern_coast": "longship"}
    for i, lid in enumerate(lanes):
        for k in range(2):
            ships.append({"lane": lid, "kind": kinds.get(lid, "trader"), "t0": round((stable_seed(lid + str(k)) % 1000) / 1000, 3),
                          "speed": 0.012 + (stable_seed(lid) % 7) * 0.001})
    return {"waves": waves, "wave_fields": ["u", "v", "variant", "scale", "lod"], "ships": ships}
