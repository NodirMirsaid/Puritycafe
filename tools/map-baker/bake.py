#!/usr/bin/env python3
"""CLI пекаря карты среза «Уэссекс, 867».

    python3 tools/map-baker/bake.py fetch      # B1: скачать исходники в tools/map-baker/cache (нужна сеть) и сверить с fetch.lock.json
    python3 tools/map-baker/bake.py fetch --update-lock   # то же, но переписать замок (после смены ревизий)
    python3 tools/map-baker/bake.py validate   # проверка контента content/bi-867/map/*.yaml
    python3 tools/map-baker/bake.py bake       # B2–B9: собрать пакет docs/prototype-map/data/wessex (офлайн)
    python3 tools/map-baker/bake.py atlas      # B10: атлас спрайтов из docs/play/map/glyphs.js (headless Chrome)
    python3 tools/map-baker/bake.py preview    # PNG-предпросмотры рендерером docs/play/map (headless Chrome)
    python3 tools/map-baker/bake.py all        # validate + bake + atlas + preview (кэш уже скачан)
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))


def main(argv):
    cmd = argv[1] if len(argv) > 1 else "all"
    known = ("fetch", "validate", "bake", "atlas", "preview", "all")
    if cmd not in known:
        print(__doc__)
        return 2
    if cmd == "fetch":
        from mapbaker import fetch
        fetch.run(update_lock="--update-lock" in argv)
    if cmd in ("validate", "all"):
        from mapbaker import validate
        if validate.run() != 0:
            return 1
    if cmd in ("bake", "all"):
        from mapbaker import pipeline
        pipeline.run()
    if cmd in ("atlas", "all"):
        from mapbaker import browser
        browser.atlas()
    if cmd in ("preview", "all"):
        from mapbaker import browser
        browser.preview()
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
