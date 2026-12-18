"""Шаг B1: скачивание исходных данных в cache/ (вне Git) с манифестом SHA-256.

Повторный запуск ничего не качает заново, если файл уже есть; `bake` работает офлайн по кэшу.
Воспроизводимость: ревизии репозиториев закреплены коммитами, а ожидаемые SHA-256 всех 481 файла лежат в Git
(`tools/map-baker/fetch.lock.json`). `fetch` и `bake` сверяют кэш с замком и останавливаются при расхождении
(`bake.py fetch --update-lock` — осознанно обновить замок после смены ревизии).
"""
from __future__ import annotations

import json
import math
import os
import time
import urllib.parse
import urllib.request

from shapely.geometry import Polygon, box

from .common import CACHE, FRAME, USER_AGENT, sha256_file, uv_to_lonlat

TERRARIUM = "https://s3.amazonaws.com/elevation-tiles-prod/terrarium/{z}/{x}/{y}.png"
NE_BASE = "https://raw.githubusercontent.com/nvkelso/natural-earth-vector/{rev}/geojson/{name}.geojson"
# Ревизии закреплены коммитами (ревизия map/baker-rev): ветки master/main меняются, и тогда тот же `fetch`
# дал бы другой пакет. Файлы по этим коммитам побайтно совпали с кэшем первого запекания (сверено SHA-256).
NE_REV = "ca96624a56bd078437bca8184e78163e5039ad19"  # nvkelso/natural-earth-vector, ветка master на 18.12.2026
NE_LAYERS = [
    "ne_10m_land",
    "ne_10m_minor_islands",
    "ne_10m_coastline",
    "ne_10m_rivers_lake_centerlines",
    "ne_10m_rivers_europe",
    "ne_10m_lakes",
    "ne_10m_lakes_europe",
]
ONS1961_REPO = "https://raw.githubusercontent.com/Helvetti20212/England-Wales1961/{rev}/"
ONS1961_REV = "759d7c4a8090a89293927f01a6037b71065cb7fb"  # Helvetti20212/England-Wales1961, main
ONS1961_DIR = "Local_Authority_Districts_(December_1961)_in_England_and_Wales_BFC_Boundaries-shp/"
ONS1961_FILES = [
    "Local_Authority_Districts_(December_1961)_in_England_and_Wales_BFC_Boundaries.shp",
    "Local_Authority_Districts_(December_1961)_in_England_and_Wales_BFC_Boundaries.shx",
    "Local_Authority_Districts_(December_1961)_in_England_and_Wales_BFC_Boundaries.dbf",
    "Local_Authority_Districts_(December_1961)_in_England_and_Wales_BFC_Boundaries.prj",
    "Local_Authority_Districts_(December_1961)_in_England_and_Wales_BFC_Boundaries.xml",
    "Administrative Counties (December 1961).shp",
    "Administrative Counties (December 1961).shx",
    "Administrative Counties (December 1961).dbf",
    "Administrative Counties (December 1961).prj",
]
PLEIADES_REV = "04c547cdeafb58680d94b1fdf5a4262c47bcdffe"  # isawnyu/pleiades.datasets, main (справочно, в пакет не идёт)
PLEIADES = f"https://raw.githubusercontent.com/isawnyu/pleiades.datasets/{PLEIADES_REV}/data/gis/places.csv"
LOCK = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "fetch.lock.json")

# Зона A (Уэссекс, детально) — грубая географическая рамка для плиток z10 (14 §1.2, §3.2).
ZONE_A_LONLAT = (-5.9, 50.0, 1.6, 52.2)


def _get(url: str, dest: str, retries: int = 6) -> None:
    if os.path.exists(dest) and os.path.getsize(dest) > 0:
        return
    os.makedirs(os.path.dirname(dest), exist_ok=True)
    delay = 2.0
    for attempt in range(retries):
        req = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
        try:
            with urllib.request.urlopen(req, timeout=120) as r:
                data = r.read()
            tmp = dest + ".part"
            with open(tmp, "wb") as f:
                f.write(data)
            os.replace(tmp, dest)
            return
        except urllib.error.HTTPError as e:
            if e.code == 404:
                raise
            if e.code not in (429, 500, 502, 503, 504) or attempt == retries - 1:
                raise
        except (urllib.error.URLError, TimeoutError, ConnectionError):
            if attempt == retries - 1:
                raise
        time.sleep(delay)
        delay *= 2


def frame_polygon_lonlat(n: int = 40) -> Polygon:
    W, H = FRAME.width_km, FRAME.height_km
    pts = []
    for t in range(n):
        pts.append((W * t / n, 0.0))
    for t in range(n):
        pts.append((W, H * t / n))
    for t in range(n):
        pts.append((W - W * t / n, H))
    for t in range(n):
        pts.append((0.0, H - H * t / n))
    lon, lat = uv_to_lonlat([p[0] for p in pts], [p[1] for p in pts])
    return Polygon(list(zip(lon, lat)))


def tile_bounds(z: int, x: int, y: int):
    n = 2 ** z
    lon0 = x / n * 360.0 - 180.0
    lon1 = (x + 1) / n * 360.0 - 180.0

    def lat(yy):
        return math.degrees(math.atan(math.sinh(math.pi * (1 - 2 * yy / n))))

    return lon0, lat(y + 1), lon1, lat(y)


def tiles_for(poly: Polygon, z: int):
    lon0, lat0, lon1, lat1 = poly.bounds
    n = 2 ** z

    def tx(lon):
        return int((lon + 180.0) / 360.0 * n)

    def ty(lat):
        r = math.radians(lat)
        return int((1 - math.log(math.tan(r) + 1 / math.cos(r)) / math.pi) / 2 * n)

    out = []
    for x in range(tx(lon0), tx(lon1) + 1):
        for y in range(ty(lat1), ty(lat0) + 1):
            if box(*tile_bounds(z, x, y)).intersects(poly):
                out.append((z, x, y))
    return out


def terrain_tile_list():
    frame = frame_polygon_lonlat()
    tiles = tiles_for(frame, 9)
    zone_a = box(*ZONE_A_LONLAT).intersection(frame)
    tiles += tiles_for(zone_a, 10)
    return tiles


def terrain_path(z, x, y):
    return os.path.join(CACHE, "terrarium", str(z), str(x), f"{y}.png")


def load_lock() -> dict:
    if not os.path.exists(LOCK):
        return {}
    with open(LOCK, encoding="utf-8") as f:
        return {x["path"]: x for x in json.load(f)["files"]}


def verify_cache(strict: bool = True) -> list[str]:
    """Сверка кэша с замком: пути и SHA-256. Возвращает список расхождений (пустой — всё совпало)."""
    lock = load_lock()
    if not lock:
        return ["нет fetch.lock.json"]
    bad = []
    for path, rec in sorted(lock.items()):
        full = os.path.join(CACHE, path)
        if not os.path.exists(full):
            bad.append(f"нет файла {path}")
        elif sha256_file(full) != rec["sha256"]:
            bad.append(f"SHA-256 не совпал: {path}")
    if bad and strict:
        raise SystemExit("MAP-B02 кэш не совпадает с fetch.lock.json (" + str(len(bad)) + "): " + "; ".join(bad[:5])
                         + ("…" if len(bad) > 5 else "") + ". Удалите расходящиеся файлы из cache/ и запустите `bake.py fetch`.")
    return bad


def run(verbose: bool = True, update_lock: bool = False) -> dict:
    manifest = {"files": []}

    def add(url, path, licence):
        _get(url, path)
        manifest["files"].append({
            "path": os.path.relpath(path, CACHE).replace(os.sep, "/"),
            "url": url,
            "bytes": os.path.getsize(path),
            "sha256": sha256_file(path),
            "licence": licence,
        })

    tiles = terrain_tile_list()
    if verbose:
        print(f"terrarium: {len(tiles)} плиток")
    for i, (z, x, y) in enumerate(tiles):
        add(TERRARIUM.format(z=z, x=x, y=y), terrain_path(z, x, y), "terrain-tiles (составная, см. LICENSES/attribution.md)")
        if verbose and i % 50 == 0:
            print(f"  {i}/{len(tiles)}")
    for name in NE_LAYERS:
        add(NE_BASE.format(rev=NE_REV, name=name), os.path.join(CACHE, "natural_earth", name + ".geojson"), "Natural Earth: public domain")
    for fn in ONS1961_FILES:
        url = ONS1961_REPO.format(rev=ONS1961_REV) + urllib.parse.quote(ONS1961_DIR + fn)
        add(url, os.path.join(CACHE, "ons1961", fn), "ONS, Open Government Licence v3.0")
    add(PLEIADES, os.path.join(CACHE, "pleiades", "places.csv"), "Pleiades, CC BY 3.0")
    manifest["files"].sort(key=lambda f: f["path"])
    with open(os.path.join(CACHE, "manifest.json"), "w", encoding="utf-8") as f:
        json.dump(manifest, f, ensure_ascii=False, indent=1)
    lock = load_lock()
    if update_lock or not lock:
        rows = [json.dumps({"path": x["path"], "bytes": x["bytes"], "sha256": x["sha256"]}, ensure_ascii=False)
                for x in manifest["files"]]
        with open(LOCK, "w", encoding="utf-8", newline="\n") as f:
            f.write('{"note": "Ожидаемые SHA-256 исходников пекаря (bake.py fetch). Меняется только осознанно: '
                    'bake.py fetch --update-lock",\n "files": [\n  ' + ",\n  ".join(rows) + "\n]}\n")
        if verbose:
            print(f"замок записан: {LOCK}")
    else:
        verify_cache(strict=True)
        if verbose:
            print("кэш совпал с fetch.lock.json")
    if verbose:
        total = sum(f["bytes"] for f in manifest["files"])
        print(f"кэш: {len(manifest['files'])} файлов, {total / 1e6:.1f} МБ")
    return manifest
