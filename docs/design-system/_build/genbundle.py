"""Собирает components/bundle.css из _build/bundle.base.css и иконок icons.py.
Запуск: python3 docs/design-system/_build/genbundle.py (пути — относительно файла)."""
import os, sys, urllib.parse
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.environ.get('MK_DS_OUT') or os.path.normpath(os.path.join(HERE, '..'))
sys.path.insert(0, HERE)
from icons import ICONS, svg
base=open(os.path.join(HERE, 'bundle.base.css')).read()
lines=["", "/* ── Иконки (generated from icons.py): .mk-i--<name>, --mk-icon-<name> ── */", ":root {"]
for n in ICONS:
    uri=("data:image/svg+xml,"+urllib.parse.quote(svg(n,"#000"), safe=" =:/,;'")).replace('"',"'")
    lines.append(f'  --mk-icon-{n}: url("{uri}");')
lines.append("}")
for n in ICONS: lines.append(f".mk-i--{n} {{ --mk-icon: var(--mk-icon-{n}); }}")
css=base+"\n".join(lines)+"\n"; assert '</style' not in css.lower()
open(os.path.join(OUT, 'components', 'bundle.css'),'w').write(css)
