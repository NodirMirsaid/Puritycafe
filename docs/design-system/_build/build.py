import os, sys, shutil
# УСТАРЕЛО. Генератор первой версии превью и README (defs1–4.py + comps.py) из временного
# рабочего каталога. С манускриптной редакции превью и README правятся вручную, а bundle.css
# собирает genbundle.py — запуск этого файла перезаписал бы их. См. _build/README.md.
if os.environ.get('MK_LEGACY_BUILD') != '1':
    sys.exit('build.py устарел и перезапишет превью; bundle.css собирается: python3 _build/genbundle.py')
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
