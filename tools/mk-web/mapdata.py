#!/usr/bin/env python3
"""Данные карты для docs/play: центры графств (проекция mk-export, координаты из tools/mk-export/data/place-lonlat.csv
через снимок docs/prototype/data/<pack>.json), имена эпохи и береговая линия docs/design-system/_build/bi_map.txt."""
import argparse, json, os

ap = argparse.ArgumentParser()
ap.add_argument('--root', required=True)
ap.add_argument('--pack', default='bi-867')
ap.add_argument('--out', required=True)
a = ap.parse_args()
snap = json.load(open(os.path.join(a.root, 'docs/prototype/data', a.pack + '.json'), encoding='utf-8'))
counties = []
for c in snap['counties']:
    counties.append({
        'id': c['id'],
        'xy': c['xy'],
        'name': c.get('name_ru_period') or c.get('name_period') or c['id'],
        'modern': (c.get('name_ru_modern') or '').split(' (')[0],
        'coast': bool(c.get('coast')),
        'terrain': c.get('terrain'),
        'irish': c.get('dejure_kingdom') == 'kgd.eriu',
        'kingdom': c.get('dejure_kingdom'),
    })
colors = {}
for t in snap.get('titles', []):
    if t.get('color_token'):
        colors[t['id']] = t['color_token']
coast = open(os.path.join(a.root, 'docs/design-system/_build/bi_map.txt'), encoding='utf-8').read().strip()
out = {'pack': a.pack, 'projection': snap['meta']['projection'], 'counties': counties, 'colorTokens': colors, 'coast': coast}
with open(a.out, 'w', encoding='utf-8') as fh:
    json.dump(out, fh, ensure_ascii=False, separators=(',', ':'))
print('map:', len(counties), 'counties,', os.path.getsize(a.out) // 1024, 'KB')
