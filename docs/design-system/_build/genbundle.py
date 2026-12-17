import sys, urllib.parse
sys.path.insert(0,'/tmp/claude-0/s/824993430776/scratchpad/dsbuild')
from icons import ICONS, svg
base=open('/tmp/claude-0/s/824993430776/scratchpad/dsbuild/bundle.base.css').read()
lines=["", "/* ── Иконки (generated from icons.py): .mk-i--<name>, --mk-icon-<name> ── */", ":root {"]
for n in ICONS:
    uri=("data:image/svg+xml,"+urllib.parse.quote(svg(n,"#000"), safe=" =:/,;'")).replace('"',"'")
    lines.append(f'  --mk-icon-{n}: url("{uri}");')
lines.append("}")
for n in ICONS: lines.append(f".mk-i--{n} {{ --mk-icon: var(--mk-icon-{n}); }}")
css=base+"\n".join(lines)+"\n"; assert '</style' not in css.lower()
open('/tmp/claude-0/s/824993430776/scratchpad/ds/project/components/bundle.css','w').write(css)
