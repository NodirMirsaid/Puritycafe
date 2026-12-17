import os, sys, shutil
sys.path.insert(0, '/tmp/claude-0/s/824993430776/scratchpad/dsbuild')
import comps
for m in ("defs1", "defs2", "defs3", "defs4"): __import__(m)
from comps import C, OUT
for name, c in C.items():
    d = f"{OUT}/{name}"; os.makedirs(d, exist_ok=True)
    attrs = f'group="{c["group"]}" height={c["height"]}' + (f' width={c["width"]}' if c["width"] else "") + (" page" if c["page"] else "")
    html = (f'<!-- @dsCard {attrs} -->\n<!doctype html>\n<html lang="ru">\n<head><meta charset="utf-8"><title>{name} — превью</title></head>\n'
            f'<body style="margin:0">\n{c["body"].strip()}\n</body>\n</html>\n')
    assert "<iframe" not in html
    open(f"{d}/preview.html", "w").write(html)
    open(f"{d}/README.md", "w").write(c["readme"].strip() + "\n")
print(len(C), "components")
