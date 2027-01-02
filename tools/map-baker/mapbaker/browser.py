"""Шаги B10 и предпросмотр: безголовый Chrome рисует атлас глифов и кадры карты рендерером docs/play/map.

Один и тот же JS-рендерер используется игрой (docs/play) и предпросмотром, поэтому PNG предпросмотра — честный
снимок того, что увидит игрок. Нужен Chrome/Chromium (переменная CHROME или google-chrome / chromium в PATH).
Локальный HTTP-сервер нужен потому, что ES-модули не грузятся с file://.
"""
from __future__ import annotations

import base64
import functools
import http.server
import json
import os
import re
import shutil
import subprocess
import tempfile
import threading

from .common import OUT, REPO

PREVIEW_DIR = os.path.join(REPO, "docs", "prototype-map", "preview")

# (имя файла, параметры preview.html, размер окна)
SHOTS = [
    ("wessex_all_winter.png", "view=all&season=winter", (1600, 1440)),
    ("wessex_all_summer.png", "view=all&season=summer", (1600, 1440)),
    ("wessex_z1_autumn.png", "view=wessex&season=autumn", (1600, 1000)),
    ("wessex_z2_spring.png", "view=z2&season=spring", (1400, 900)),
    ("wessex_z3_summer.png", "view=z3&season=summer", (1400, 900)),
    ("somerset_spring_flood.png", "view=somerset&season=spring", (1400, 900)),
    ("london_kent_summer.png", "view=london&season=summer", (1400, 900)),
    ("wessex_fog_winter.png", "view=wessex&season=winter&fog=1", (1600, 1000)),
]


def chrome() -> str:
    for c in (os.environ.get("CHROME"), "google-chrome", "chromium", "chromium-browser", "chrome"):
        if c and shutil.which(c):
            return shutil.which(c)
    raise SystemExit("не найден Chrome/Chromium: задайте переменную CHROME")


class _Quiet(http.server.SimpleHTTPRequestHandler):
    def log_message(self, *a):
        pass

    def end_headers(self):
        self.send_header("Cache-Control", "no-store")
        super().end_headers()


def _serve():
    handler = functools.partial(_Quiet, directory=REPO)
    srv = http.server.ThreadingHTTPServer(("127.0.0.1", 0), handler)
    threading.Thread(target=srv.serve_forever, daemon=True).start()
    return srv, f"http://127.0.0.1:{srv.server_address[1]}"


def _run(args, timeout=240):
    with tempfile.TemporaryDirectory() as prof:
        cmd = [chrome(), "--headless=new", "--no-sandbox", "--disable-gpu", "--hide-scrollbars",
               "--force-device-scale-factor=1", f"--user-data-dir={prof}", "--run-all-compositor-stages-before-draw",
               "--disable-background-timer-throttling"] + args
        return subprocess.run(cmd, capture_output=True, text=True, timeout=timeout)


def screenshot(url: str, out: str, size=(1600, 1200), budget_ms=60000) -> None:
    os.makedirs(os.path.dirname(out), exist_ok=True)
    r = _run([f"--window-size={size[0]},{size[1]}", f"--virtual-time-budget={budget_ms}", f"--screenshot={out}", url])
    if not os.path.exists(out):
        raise RuntimeError(f"скриншот не получен: {url}\n{r.stderr[-2000:]}")


def dump_dom(url: str, budget_ms=30000) -> str:
    r = _run([f"--virtual-time-budget={budget_ms}", "--dump-dom", url])
    return r.stdout


def atlas() -> None:
    """B10: атлас спрайтов (глифы, виньетки, эмблемы, корабли, миниатюры) → atlas_glyphs.png + .json."""
    srv, base = _serve()
    try:
        dom = dump_dom(f"{base}/docs/play/map/atlas.html?scale=2&w=2048&dump=1")
        m = re.search(r"ATLAS:([A-Za-z0-9+/=]+)\s*FRAMES:(\{.*?\})\s*</pre>", dom, re.S)
        if not m:
            t = re.search(r"<title>(.*?)</title>", dom)
            raise RuntimeError("атлас не получен: " + (t.group(1) if t else dom[:400]))
        png = base64.b64decode(m.group(1))
        with open(os.path.join(OUT, "atlas_glyphs.png"), "wb") as f:
            f.write(png)
        meta = json.loads(m.group(2).replace("&quot;", '"').replace("&amp;", "&"))
        with open(os.path.join(OUT, "atlas_glyphs.json"), "w", encoding="utf-8", newline="\n") as f:
            json.dump(meta, f, ensure_ascii=False, separators=(",", ":"))
            f.write("\n")
        print(f"атлас: {meta['w']}×{meta['h']}, кадров {len(meta['frames'])}")
    finally:
        srv.shutdown()


def preview(only: str | None = None) -> None:
    srv, base = _serve()
    try:
        for name, q, size in SHOTS:
            if only and only not in name:
                continue
            out = os.path.join(PREVIEW_DIR, name)
            screenshot(f"{base}/docs/play/map/preview.html?{q}&shot=1&static=1", out, size)
            print("предпросмотр:", os.path.relpath(out, REPO))
    finally:
        srv.shutdown()
