import glob, os, re, sys, urllib.parse
# Собирает components/bundle.css без шагов сборки у потребителя:
#   1) bundle.base.css           — базовые компоненты (mk-*), буквицы, гравюры;
#   2) маски иконок              — из icons.py (--mk-icon-<имя>, .mk-i--<имя>);
#   3) орнамент                  — assets/Ornaments/*.svg → --mk-orn-<имя> (data-URI; сначала python3 _build/ornament_kit.py);
#   4) css/*.css по порядку имён — манускриптный слой (рамы, печати, ленты, Весть-лист, диалог…).
# Запуск: python3 _build/genbundle.py
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.environ.get('MK_DS_OUT') or os.path.normpath(os.path.join(HERE, '..'))
sys.path.insert(0, HERE)
from icons import ICONS, svg


def uri(s):
    return ("data:image/svg+xml," + urllib.parse.quote(s, safe=" =:/,;'")).replace('"', "'")


def uri_min(s):
    """Минимальное экранирование SVG для data-URI: только %, #, <, >, кавычки и не-ASCII."""
    s = s.replace('"', "'").replace('%', '%25').replace('#', '%23').replace('<', '%3C').replace('>', '%3E')
    return "data:image/svg+xml," + ''.join(c if ord(c) < 128 else urllib.parse.quote(c) for c in s)


base = open(os.path.join(HERE, 'bundle.base.css'), encoding='utf-8').read()
lines = ["", "/* ── Иконки (generated from icons.py): .mk-i--<name>, --mk-icon-<name> ── */", ":root {"]
for n in ICONS:
    lines.append(f'  --mk-icon-{n}: url("{uri(svg(n, "#000"))}");')
lines.append("}")
for n in ICONS:
    lines.append(f".mk-i--{n} {{ --mk-icon: var(--mk-icon-{n}); }}")

orn_dir = os.path.join(OUT, 'assets', 'Ornaments')
orn = sorted(glob.glob(os.path.join(orn_dir, '*.svg')))
lines += ["", "/* ── Орнамент (generated from assets/Ornaments by genbundle.py): --mk-orn-<name> ── */", ":root {"]
for f in orn:
    name = os.path.splitext(os.path.basename(f))[0]
    s = open(f, encoding='utf-8').read().strip()
    s = re.sub(r'<title>.*?</title>', '', s)   # подписи — в файлах для художников, в CSS не нужны
    lines.append(f'  --mk-orn-{name}: url("{uri_min(s)}");')
lines.append("}")

parts = [base + "\n".join(lines) + "\n"]
for f in sorted(glob.glob(os.path.join(HERE, 'css', '*.css'))):
    parts.append(open(f, encoding='utf-8').read())
css = "".join(parts)
assert '</style' not in css.lower()
open(os.path.join(OUT, 'components', 'bundle.css'), 'w', encoding='utf-8').write(css)
print('bundle.css: %.1f KB, ornaments: %d' % (len(css.encode('utf-8')) / 1024, len(orn)))
