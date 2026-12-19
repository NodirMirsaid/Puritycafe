#!/usr/bin/env python3
"""Пакет контента для браузера (17 §9.1): {относительный путь: текст} для content/<pack>/**, content/sources.yaml и
balance/**. C#-хост (MK.Web.SimHost) пишет его во внутреннюю файловую систему и грузит обычными загрузчиками."""
import argparse, json, os

ap = argparse.ArgumentParser()
ap.add_argument('--root', required=True)
ap.add_argument('--pack', default='bi-867')
ap.add_argument('--out', required=True)
a = ap.parse_args()
out = {}
for base in ('content/' + a.pack, 'balance'):
    for d, dirs, files in os.walk(os.path.join(a.root, base)):
        dirs.sort()
        for f in sorted(files):
            if not (f.endswith('.yaml') or f.endswith('.yml') or f.endswith('.csv') or f.endswith('.md')):
                continue
            p = os.path.join(d, f)
            out[os.path.relpath(p, a.root).replace(os.sep, '/')] = open(p, encoding='utf-8').read()
out['content/sources.yaml'] = open(os.path.join(a.root, 'content/sources.yaml'), encoding='utf-8').read()
os.makedirs(os.path.dirname(a.out), exist_ok=True)
with open(a.out, 'w', encoding='utf-8') as fh:
    json.dump(out, fh, ensure_ascii=False, separators=(',', ':'), sort_keys=True)
print('bundle:', len(out), 'files,', os.path.getsize(a.out) // 1024, 'KB')
