#!/usr/bin/env python3
"""CLI пекаря карты среза «Уэссекс, 867».

    python3 tools/map-baker/bake.py fetch     # B1: скачать исходники в tools/map-baker/cache (нужна сеть)
    python3 tools/map-baker/bake.py bake      # B2–B8: собрать пакет docs/prototype-map/data/wessex (офлайн)
    python3 tools/map-baker/bake.py preview   # статичный предпросмотр всех слоёв (PNG)
    python3 tools/map-baker/bake.py all
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))


def main(argv):
    cmd = argv[1] if len(argv) > 1 else "all"
    if cmd in ("fetch", "all"):
        from mapbaker import fetch
        fetch.run()
    if cmd in ("bake", "all"):
        from mapbaker import pipeline
        pipeline.run()
    if cmd in ("preview", "all"):
        from mapbaker import preview
        preview.run()
    if cmd not in ("fetch", "bake", "preview", "all"):
        print(__doc__)
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
