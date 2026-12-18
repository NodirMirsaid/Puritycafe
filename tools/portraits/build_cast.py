#!/usr/bin/env python3
"""Собирает состав персонажей пакета bi-867 для генератора портретов.

Вход:  content/bi-867/characters.yaml, content/bi-867/characters/*.yaml, content/bi-867/births_arrivals.yaml
Выход: docs/design-system/components/PortraitGen/cast-bi867.js (ES-модуль: export const CAST = [...])

Портрету нужно немного: пол, год рождения (игровой), родители (для наследования облика),
культура, род, ранг (одежда и рамка). Ранг выводится из сана (clergy), титулов на 867 г. и
небольшой таблицы уточнений RANK_OVERRIDES ниже — каждая строка с основанием.
Запуск:  python3 tools/portraits/build_cast.py
"""
import glob
import json
import os
import re
import sys

import yaml

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
SRC = os.path.join(ROOT, 'content', 'bi-867')
OUT = os.path.join(ROOT, 'docs', 'design-system', 'components', 'PortraitGen', 'cast-bi867.js')

# Уточнения ранга, которых нет в полях пакета (сан и должность — по источникам).
RANK_OVERRIDES = {
    'ch.ceolnoth': ('archbishop', 'архиепископ Кентерберийский 833–870 (ASC) [A]'),
    'ch.wulfhere_york': ('archbishop', 'архиепископ Йоркский 854–892 (ASC, Симеон) [A]'),
    'ch.aethelwulf': ('king', 'король Уэссекса 839–858 (ASC) [A]'),
    'ch.ealhstan': ('bishop', 'епископ Шерборна с ≈ 817, ум. 867 (ASC s.a. 867) [A]'),
    'ch.ealhferth': ('bishop', 'епископ Винчестера (списки епископов) [B]'),
    'ch.wulfthryth': ('queen', '«regina» в свидетельском списке хартии S 340 [B]'),
    'ch.aethelswith': ('queen', 'королева Мерсии, жена Бургреда (ASC s.a. 853; перстень BM) [A]'),
    'ch.alfred': ('prince', 'этелинг, «secundarius» при брате (Ассер) [A]'),
    'ch.aethelwulf_brk': ('ealdorman', 'элдормен Беркшира (ASC s.a. 860, 871) [A]'),
    'ch.aethelred_mucel': ('ealdorman', 'элдормен гайнов (Ассер, гл. 29) [A]'),
    'ch.imar': ('chieftain', 'вождь Великого войска; «rex Nordmannorum» в AU — как вождь [B]'),
    'ch.halfdan': ('chieftain', 'вождь Великого войска (ASC s.a. 871) [A]'),
    'ch.ubba': ('chieftain', 'вождь (dux) Великого войска (Passio s. Eadmundi, ASC s.a. 878) [B]'),
    'ch.amlaib': ('king', '«rí Gall» Дублина (AU) [A]'),
    'ch.osberht': ('king', 'король Нортумбрии, низложенный, примирён с Эллой к 867 (ASC s.a. 867) [A]'),
}
ROYAL_HOUSES = {'house.wessex', 'dyn.wessex'}


def year_of(b):
    if b is None:
        return None
    if isinstance(b, int):
        return b
    if isinstance(b, list):
        return year_of(b[0])
    if isinstance(b, dict):
        if b.get('game'):
            return year_of(str(b['game']))
        return year_of(b.get('edtf'))
    s = str(b)
    m = re.match(r'^\[(\d{4})\.\.(\d{4})\]', s)
    if m:
        return (int(m.group(1)) + int(m.group(2))) // 2
    m = re.search(r'(\d{4})', s)
    return int(m.group(1)) if m else None


def load():
    files = [os.path.join(SRC, 'characters.yaml')] + sorted(glob.glob(os.path.join(SRC, 'characters', '*.yaml')))
    out = []
    for f in files + [os.path.join(SRC, 'births_arrivals.yaml')]:
        data = yaml.safe_load(open(f, encoding='utf-8'))
        if isinstance(data, dict):
            data = data.get('characters') or []
        for c in data or []:
            c['_file'] = os.path.relpath(f, ROOT)
            out.append(c)
    return out


def rank_of(c):
    cid = c['id']
    if cid in RANK_OVERRIDES:
        return RANK_OVERRIDES[cid]
    cl = c.get('clergy') or {}
    if cl.get('order') == 'bishop':
        return 'bishop', 'сан в пакете (clergy.order: bishop)'
    if cl.get('order') == 'priest':
        return 'priest', 'сан в пакете (clergy.order: priest; у части записей — условность формата)'
    titles = ((c.get('start_states') or {}).get('867') or {}).get('titles') or []
    if any(t['title'].split('.')[0] in ('kgd', 'dch') for t in titles):
        return ('queen' if c['sex'] == 'f' else 'king'), 'титул на 867 г. в пакете'
    if cid.endswith('_dux'):
        return 'ealdorman', 'dux в свидетельских списках (поток s4)'
    if cid.endswith('_thegn'):
        return 'thegn', 'minister в свидетельских списках (поток s4)'
    if (c.get('house') in ROYAL_HOUSES or c.get('dynasty') in ROYAL_HOUSES) and c.get('father'):
        return ('princess' if c['sex'] == 'f' else 'prince'), 'дети королевского дома'
    if c.get('culture') in ('norse_danish',):
        return 'chieftain', 'знать Великого войска'
    return ('noblewoman' if c['sex'] == 'f' else 'noble'), 'по умолчанию'


def main():
    rows = []
    for c in load():
        born = year_of(c.get('birth') if 'birth' in c else c.get('birth_window'))
        rank, why = rank_of(c)
        sp = c.get('spouses') or []
        married_from = None
        for s in sp:
            y = year_of(s.get('from')) or 0
            married_from = y if married_from is None else min(married_from, y)
        st = (c.get('start_states') or {}).get('867') or {}
        names = c.get('names') or {}
        rows.append({
            'id': c['id'],
            'ru': names.get('regnal_ru') or names.get('ru'),
            'en': names.get('en'),
            'sex': c.get('sex'),
            'born': born,
            'bornAssumed': bool((c.get('birth') or c.get('birth_window') or {}).get('is_assumption')) if isinstance(c.get('birth') or c.get('birth_window'), dict) else False,
            'died': year_of(c.get('death')),
            'father': c.get('father'),
            'mother': c.get('mother'),
            'culture': c.get('culture'),
            'house': c.get('house') or c.get('dynasty'),
            'rank': rank,
            'rankWhy': why,
            'marriedFrom': married_from,
            'alive867': bool(st.get('alive')),
            'tier': (c.get('significance') or {}).get('tier'),
            'kind': c.get('kind') or 'start',
            'src': c['_file'],
        })
    rows.sort(key=lambda r: (r['kind'] != 'start', r['tier'] or 'S9', r['id']))
    with open(OUT, 'w', encoding='utf-8') as f:
        f.write('// Сгенерировано tools/portraits/build_cast.py из content/bi-867 — руками не править.\n')
        f.write('// Поля: см. README генератора, раздел «Состав bi-867».\n')
        f.write('export const CAST = [\n')
        for r in rows:
            f.write('  ' + json.dumps(r, ensure_ascii=False, separators=(',', ':')) + ',\n')
        f.write('];\nexport default CAST;\n')
    print('cast:', len(rows), '->', os.path.relpath(OUT, ROOT))


if __name__ == '__main__':
    sys.exit(main())
