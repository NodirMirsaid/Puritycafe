#!/usr/bin/env python3
"""Фикстуры ролевого интерфейса (поток rp/ui): docs/play/js/rp/fixtures.json.

Ответы видов `rp.*`, прогнозов и исходов команд в форме договора `18` §18.5–§18.8, собранные из настоящих данных
пакета bi-867: каталог нравов, нравы исторических лиц, обоснование и строка «интерпретация составителей» —
из content/bi-867/personality.yaml, источники — из content/sources.yaml, тексты исторических Вестей и Зарубок —
из content/bi-867/episodes/*.yaml. Всё, чего в данных нет (состояние партии: расположение, Зарубки игры, замыслы,
Летопись этой партии, реплики [ИГРА]), — пример одной партии за Этельреда I 867–871 и помечено как игра.

    python3 tools/rp-ui/build_fixtures.py            # → docs/play/js/rp/fixtures.json
"""
import json, os, sys
import yaml

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
OUT = os.path.join(ROOT, 'docs', 'play', 'js', 'rp', 'fixtures.json')

pers_doc = yaml.safe_load(open(os.path.join(ROOT, 'content', 'bi-867', 'personality.yaml'), encoding='utf-8'))
src_doc = yaml.safe_load(open(os.path.join(ROOT, 'content', 'sources.yaml'), encoding='utf-8'))
episodes = []
for f in sorted(os.listdir(os.path.join(ROOT, 'content', 'bi-867', 'episodes'))):
    episodes += yaml.safe_load(open(os.path.join(ROOT, 'content', 'bi-867', 'episodes', f), encoding='utf-8')) or []
EP = {e['id']: e for e in episodes}

CAT = {t['id']: t for t in pers_doc if str(t.get('id', '')).startswith('tr.')}
PERS = {p['character']: p for p in pers_doc if str(p.get('id', '')).startswith('pers.')}
SRC = {s['id']: s for s in src_doc if isinstance(s, dict) and 'id' in s}
SHORT = {'src.asser': 'Ассер', 'src.asc': 'Англосаксонская хроника', 'src.sawyer1968': 'грамоты (список Сойера)',
         'src.keynes_lapidge1983': 'Кейнс и Лапидж', 'src.abbo': 'Аббон, «Страсти святого Эдмунда»', 'src.au': 'Анналы Ольстера',
         'src.pratt2007': 'Пратт', 'src.alfred_cp': 'предисловие Альфреда к «Пастырскому правилу»', 'src.keynes1998': 'Кейнс',
         'src.downham2007': 'Даунхем', 'src.yorke1995': 'Йорк', 'src.odnb': 'ODNB'}

# Мерила (18 §3.4): нимб — добродетель христианства, тень — порок; «ценят при дворе» — мерило англосаксонской культуры.
HALO = {'tr.modest', 'tr.openhanded', 'tr.meek', 'tr.industrious', 'tr.straight', 'tr.clement', 'tr.devout'}
SHADOW = {'tr.haughty', 'tr.miserly', 'tr.irascible', 'tr.sly', 'tr.idle', 'tr.doubter'}
VALUED = {'tr.openhanded', 'tr.bold', 'tr.devout'}
SCORNED = {'tr.miserly'}
DEPTH_WORD = ['Склонность', 'Нрав', 'Страсть']
SKILL_RU = {'diplomacy': 'Слово', 'martial': 'Меч', 'stewardship': 'Хозяйство', 'intrigue': 'Тень', 'learning': 'Книга'}

# Голос правителя (`inner`, 18 §11.1) — строки [ИГРА] от первого лица; поток rp/content-court пишет полный replies.yaml.
INNER = {
    'tr.devout': ('Бог даст победу тому, кто не оставил Его.', 'Уйти от алтаря до конца службы?..'),
    'tr.bold': ('Если не я — кто встанет первым?', 'Отсидеться за валом, пока другие бьются?'),
    'tr.straight': ('Слово, данное брату, — не пустое.', 'Сказать полуправду — и помнить её всю жизнь.'),
    'tr.industrious': ('Дело не ждёт, и я не стану ждать.', 'Бросить начатое на полдороге?'),
}


def src_ref(c):
    out = []
    for s in c.get('sources', []):
        name = SHORT.get(s['src']) or SRC.get(s['src'], {}).get('title_ru', s['src'])
        out.append(name + (', ' + s['locus'] if s.get('locus') else ''))
    return '; '.join(out)


def trait(tid, depth=1, basis='role', note=None, claim=None, sex='m', grown=False, generated=False):
    t = CAT[tid]
    lv = t.get('levels_ru') or [t['name_ru']] * 3
    if generated:
        basis_ru = 'Человек этой партии: нрав выпал при рождении, источников о нём нет'
    elif basis == 'source':
        basis_ru = 'Интерпретация составителей по источнику: ' + (src_ref(claim) if claim else 'см. кодекс') + (' [' + claim['reliability'] + ']' if claim else '')
    elif basis == 'inference':
        basis_ru = 'Интерпретация составителей по делам: ' + (note or '') + (' (' + src_ref(claim) + ', класс ' + claim['reliability'] + ')' if claim else '')
    else:
        basis_ru = ('Источники молчат о её нраве. Нрав задан игрой' if sex == 'f' else 'Источники молчат о его нраве. Нрав задан игрой')
    aura = 'halo' if tid in HALO else 'shadow' if tid in SHADOW else 'none'
    return {'id': tid, 'name': t['name_ru'], 'depth': depth, 'depthRu': lv[depth - 1], 'depthWordRu': DEPTH_WORD[depth - 1],
            'valued': tid in VALUED, 'scorned': tid in SCORNED, 'aura': aura,
            'auraRu': {'halo': 'В глазах церкви — добродетель', 'shadow': 'В глазах церкви — порок', 'none': 'Церковь не судит этот нрав'}[aura],
            'basis': 'game' if generated else basis, 'basisRu': basis_ru, 'noteRu': note, 'descRu': t['desc_ru'], 'grownInPlay': grown}


def hist_traits(key, sex='m'):
    p = PERS[key]
    claims = {c['field']: c for c in p.get('claims', [])}
    return [trait(t['trait'], t.get('depth', 1), t.get('basis', 'role'), t.get('note_ru'), claims.get('traits.' + t['trait']), sex) for t in p['traits']]


ID = {'aethelred_i': '8589934593', 'alfred': '8589934594', 'aethelswith': '8589934596', 'wulfthryth': '8589934601',
      'ealhswith': '8589934610', 'burgred': '8589934622', 'heahmund': '8589934640', 'aethelwulf_brk': '8589934650',
      'wulfhere_wil': '8589934651', 'aethelwold_aetheling': '8589934660', 'aethelhelm_aetheling': '8589934661',
      'imar': '8589934700', 'osric': '8589935201'}
P = {}


def person(k, name, age, rank_ru, sex='m', culture='anglo_saxon', key=True, alive=True, rank=None):
    p = {'id': ID[k], 'key': ('ch.' + k) if key else None, 'name': name, 'portrait': ('ch.' + k) if key else None, 'age': age,
         'rankRu': rank_ru, 'alive': alive, 'sex': sex, 'culture': culture}
    if rank: p['rank'] = rank
    return p


P['aethelred'] = person('aethelred_i', 'Этельред I', 20, 'Король западных саксов', rank='king')
P['alfred'] = person('alfred', 'Альфред', 18, 'Этелинг, второй после короля', rank='prince')
P['wulfthryth'] = person('wulfthryth', 'Вульфтрит', 25, 'Королева', 'f', rank='queen')
P['aethelswith'] = person('aethelswith', 'Этельсвит', 29, 'Королева мерсийцев', 'f', rank='queen')
P['burgred'] = person('burgred', 'Бургред', 47, 'Король мерсийцев', rank='king')
P['heahmund'] = person('heahmund', 'Хеахмунд', 35, 'Епископ Шерборна', rank='bishop')
P['aethelwulf'] = person('aethelwulf_brk', 'Этельвульф', 27, 'Элдормен Беркшира', rank='ealdorman')
P['wulfhere'] = person('wulfhere_wil', 'Вульфхер', 30, 'Элдормен Уилтшира', rank='ealdorman')
P['osric'] = person('osric', 'Осрик', 34, 'Тэн, рив королевского удела', key=False, rank='thegn')
P['imar'] = person('imar', 'Ивар', 37, 'Вождь великого войска', culture='norse_danish', rank='chieftain')
WHO = {k: v for k, v in P.items()}


def ref(k, **over):
    d = dict(WHO[k]); d.update(over); return d


def cand(level, burn, cracks=0):
    return {'level': level, 'labelRu': ['Спокоен', 'Тяжело на душе', 'На пределе', 'Надрыв'][level], 'burnPermille': burn, 'cracks': cracks}


def integ(v):
    lv = 'shaky' if v < 25 else 'ordinary' if v < 60 else 'whole' if v < 85 else 'byword'
    return {'value': v, 'level': lv, 'labelRu': {'shaky': 'Шаткий', 'ordinary': 'Обычный', 'whole': 'Цельный', 'byword': 'Притча во языцех'}[lv]}


def zone(v):
    return 'enemy' if v <= -51 else 'cold' if v <= -11 else 'neutral' if v <= 10 else 'warm' if v <= 50 else 'devoted'


ZONE_RU = {'enemy': 'Враг', 'cold': 'Неприязнь', 'neutral': 'Ровно', 'warm': 'Расположен', 'devoted': 'Предан'}


def opinion(reasons, memories=(), more=None, other=0):
    total = sum(r['v'] for r in reasons) + sum(m['v'] for m in memories) + other
    allr = sorted(list(reasons) + list(memories), key=lambda r: -abs(r['v']))
    z = zone(total)
    return {'total': total, 'zone': z, 'zoneRu': ZONE_RU[z], 'reasons': allr, 'memories': {'shown': len(memories), 'more': more or 0, 'moreV': 0}, 'otherV': other}


def mem(text, v, date, kind, cls='долгая'):
    return {'textRu': 'Помнит: ' + text, 'v': v, 'memory': {'kind': kind, 'date': date, 'classRu': cls}}


# ───────── расположение к правителю (18 §5.1) ─────────
OP = {}
OP['alfred'] = opinion([{'textRu': 'Общий нрав: Ревностный', 'v': 8}, {'textRu': 'Общий нрав: Храбрый', 'v': 8},
                        {'textRu': 'Ценят при дворе: Храбрый, Ревностный', 'v': 10}, {'textRu': 'Одна вера', 'v': 10},
                        {'textRu': 'Брат', 'v': 10}, {'textRu': 'Нить: Кровная нить', 'v': 8}],
                       [mem('в 867 ты назвал его вторым при троне перед витаном', 16, '0867-04-02', 'mem.secundarius', 'вечная')])
OP['burgred'] = opinion([{'textRu': 'Общий нрав: Ревностный', 'v': 8}, {'textRu': 'Противный нрав: Робкий — Храбрый', 'v': -8},
                         {'textRu': 'Ценят при дворе: Храбрый, Ревностный', 'v': 10}, {'textRu': 'Одна вера', 'v': 10},
                         {'textRu': 'Свояк', 'v': 5}, {'textRu': 'Нить: Кровная нить', 'v': 4}])
OP['wulfhere'] = opinion([{'textRu': 'Противный нрав: Лукавый — Прямодушный', 'v': -8}, {'textRu': 'Противный нрав: Робкий — Храбрый', 'v': -8},
                          {'textRu': 'Ценят при дворе: Храбрый, Ревностный', 'v': 10}, {'textRu': 'Одна вера', 'v': 10},
                          {'textRu': 'Новый правитель', 'v': -8}],
                         [mem('в 867 ты рассудил против него', -16, '0867-06-11', 'mem.judged_against'),
                          mem('в 867 ты обошёл его, призвав в Думу другого', -8, '0867-05-01', 'mem.passed_over')])
OP['aethelwulf'] = opinion([{'textRu': 'Общий нрав: Храбрый, Прямодушный, Ревностный', 'v': 24}, {'textRu': 'Ценят при дворе: Храбрый, Ревностный', 'v': 10},
                            {'textRu': 'Одна вера', 'v': 10}, {'textRu': 'Место в Думе', 'v': 15}, {'textRu': 'Новый правитель', 'v': -8}],
                           [mem('в 867 ты призвал его в Думу', 16, '0867-05-01', 'mem.council_seat')])
OP['wulfthryth'] = opinion([{'textRu': 'Общий нрав: Ревностный', 'v': 8}, {'textRu': 'Ценят при дворе: Храбрый, Ревностный', 'v': 10},
                            {'textRu': 'Одна вера', 'v': 10}, {'textRu': 'Супруг', 'v': 10}, {'textRu': 'Нить: Лад в браке', 'v': 0}])
OP['heahmund'] = opinion([{'textRu': 'Общий нрав: Храбрый, Ревностный, Прямодушный', 'v': 24}, {'textRu': 'Добродетели короля в глазах клира', 'v': 5},
                          {'textRu': 'Одна вера', 'v': 10}, {'textRu': 'Ценят при дворе: Храбрый, Ревностный', 'v': 10}],
                         [mem('в 867 ты почтил память епископа Эалхстана вкладом в Шерборн', 8, '0867-03-20', 'mem.endowed_church')])
OP['aethelswith'] = opinion([{'textRu': 'Общий нрав: Ревностный', 'v': 8}, {'textRu': 'Ценят при дворе: Храбрый, Ревностный', 'v': 10},
                             {'textRu': 'Одна вера', 'v': 10}, {'textRu': 'Сестра', 'v': 10}, {'textRu': 'Нить: Кровная нить', 'v': 6}])
OP['osric'] = opinion([{'textRu': 'Противный нрав: Лукавый — Прямодушный', 'v': -8}, {'textRu': 'Ценят при дворе: Храбрый, Ревностный', 'v': 10},
                       {'textRu': 'Одна вера', 'v': 10}, {'textRu': 'Служит при дворе', 'v': 5}],
                      [mem('в 867 ты дал ему поручение', 8, '0867-07-01', 'mem.entrusted')])
OP['imar'] = opinion([{'textRu': 'Иная вера', 'v': -20}, {'textRu': 'Общий нрав: Храбрый', 'v': 8}, {'textRu': 'Мерило северян: Храбрый', 'v': 5},
                      {'textRu': 'Враг в войне', 'v': -25}])


def bond(k, kind, arc, warmth, step=None, steps=None, tension=None, label=None, since=None, nxt=None):
    W = {'warm': 'Тепло', 'even': 'Ровно', 'cold': 'Холодно', 'broken': 'Разрыв'}
    L = {'kin': 'Кровная нить', 'marriage': 'Лад в браке', 'friend': 'Друг', 'confidant': 'Наперсник', 'rival': 'Соперник',
         'blood_enemy': 'Кровный враг', 'mentor': 'Наставник и ученик', 'patron': 'Покровитель', 'lover': 'Любовь'}
    b = {'with': ref(k), 'bond': kind, 'arc': arc, 'labelRu': label or L[kind], 'warmth': warmth, 'warmthRu': W[warmth],
         'opinion': OP[k]['total'] if k in OP else None}
    if step is not None: b.update({'step': step, 'steps': steps})
    if tension is not None: b['tension'] = tension
    if since: b['sinceRu'] = since
    if nxt: b['nextRu'] = nxt
    return b


AETH_TRAITS = hist_traits('ch.aethelred_i')
for t in AETH_TRAITS:
    t['innerInRu'], t['innerAgainstRu'] = INNER[t['id']]
ALF_TRAITS = hist_traits('ch.alfred')
for t in ALF_TRAITS:
    if t['id'] in INNER: t['innerInRu'], t['innerAgainstRu'] = INNER[t['id']]

VOWS = {
    'vow.brothers_accord': {'id': 'vow.brothers_accord', 'nameRu': 'Согласие с братом', 'chronicle': True,
        'whyRu': 'Так было: уговор братьев о наследии (завещание Альфреда, S 1507 [A]); Альфред — «второй» при короле (Ассер, гл. 29, 38 [A])',
        'historicalRu': PERS['ch.aethelred_i']['historical_vow_ru'], 'traitRu': 'Прямодушный',
        'milestones': ['Брат назван наследником или «вторым» при троне', 'Уговор о детях при витане', 'Ни одно графство удела не уходит из дома, пока жив брат', 'Кровная нить с братом не остынет до смерти одного из вас'],
        'rewardRu': 'Престиж +250, Цельность растёт; брат запомнит навсегда: «держал слово брату»', 'failRu': 'Отказ: свеча прогорит сильно, Цельность потускнеет'},
    'vow.shield_of_land': {'id': 'vow.shield_of_land', 'nameRu': 'Щит земли', 'chronicle': False,
        'whyRu': 'По положению: язычники в Эофорвике, Нортумбрия пала', 'traitRu': 'Храбрый',
        'milestones': ['Три года не отдать столицы', 'Победа в битве, где войско вёл король или наследник', 'Два бурга с крепкой оградой', 'Пять лет мира без дани — или враг ушёл из державы'],
        'rewardRu': 'Престиж +300; вассалы запомнят навсегда: «отстоял землю»', 'failRu': 'Отказ: свеча прогорит сильно, Цельность потускнеет'},
    'vow.bookman': {'id': 'vow.bookman', 'nameRu': 'Вернуть книжность', 'chronicle': False,
        'whyRu': 'По нраву: Ревностный', 'traitRu': 'Ревностный',
        'milestones': ['Учёный муж при дворе', 'Школа при дворе', 'Книга для епископов', 'Трое элдорменов учатся письму'],
        'rewardRu': 'Благочестие +200, Книга +1; епископы запомнят: «дал книги»', 'failRu': 'Отказ: свеча прогорит сильно, Цельность потускнеет'},
    'vow.wessex_letters': {'id': 'vow.wessex_letters', 'nameRu': 'Отстоять Уэссекс и вернуть книжность', 'chronicle': True,
        'whyRu': 'Так было: война с войском (Англосаксонская хроника, 871–896 [A]) и программа переводов (предисловие к «Пастырскому правилу» [A])',
        'historicalRu': PERS['ch.alfred']['historical_vow_ru'], 'traitRu': 'Усердный',
        'milestones': ['Три года не отдать столицы', 'Победа в битве, где войско вёл король', 'Учёный муж при дворе', 'Книга для епископов', 'Свод законов'],
        'rewardRu': 'Как «Щит земли» и «Вернуть книжность» вместе, ×1,2', 'failRu': 'Отказ: свеча прогорит сильно, Цельность потускнеет'},
    'vow.peace_of_soul': {'id': 'vow.peace_of_soul', 'nameRu': 'Покой души', 'chronicle': False,
        'whyRu': 'По душе: на сердце тяжело после смерти брата', 'traitRu': 'Ревностный',
        'milestones': ['Свеча снова горит ровно', 'Исповедь', 'Дар обители'],
        'rewardRu': 'Отдушина уйдёт; Цельность +10', 'failRu': 'Отказ: свеча прогорит'},
}


def vow_state(vid, done):
    v = VOWS[vid]
    return {'id': vid, 'nameRu': v['nameRu'], 'chronicle': v['chronicle'],
            'milestones': [{'step': i + 1, 'textRu': m, 'done': i < done} for i, m in enumerate(v['milestones'])]}


def interp(key):
    return PERS[key]['interpretation_ru']


CH = {}
CH['aethelred'] = {
    'person': ref('aethelred'), 'self': True, 'traits': AETH_TRAITS,
    'education': {'id': 'tr.edu_sword', 'level': 2, 'nameRu': 'Учение меча', 'levelRu': 'Выучка', 'noteRu': 'По умениям: источники о его учении молчат [ИГРА]'},
    'extra': [], 'coping': [], 'ailment': False, 'healthRu': 'Здоров', 'health': 4,
    'candle': cand(0, 180), 'integrity': integ(62), 'vow': None,
    'skills': {'diplomacy': 8, 'martial': 11, 'stewardship': 7, 'intrigue': 5, 'learning': 6},
    'heir': ref('alfred'),
    'bonds': [bond('alfred', 'kin', 'brothers', 'warm', 1, 3, None, 'Кровная нить · братья', 'с детства', 'не раньше весны 868'),
              bond('wulfthryth', 'marriage', 'marriage', 'even', None, None, None, 'Лад в браке', 'с 866?'),
              bond('aethelwulf', 'friend', 'sworn', 'warm', None, None, None, 'Сближение — замысел идёт'),
              bond('wulfhere', 'rival', 'rivals', 'cold', 1, 3, None, 'Холодок — ещё не Соперник')],
    'wants': None, 'occasion': None, 'opinionOfPlayer': None,
    'family': [{'roleRu': 'жена', 'person': ref('wulfthryth')}, {'roleRu': 'брат и наследник', 'person': ref('alfred')},
               {'roleRu': 'сестра', 'person': ref('aethelswith')}],
    'actionsSelf': [{'action': 'trait.devout', 'labelRu': 'Всенощная', 'trait': 'tr.devout'}, {'action': 'trait.bold', 'labelRu': 'Ловы на вепря', 'trait': 'tr.bold'},
                    {'action': 'trait.straight', 'labelRu': 'Сказать в лицо', 'trait': 'tr.straight'}],
    'interpretationRu': interp('ch.aethelred_i'), 'traitBasisRu': PERS['ch.aethelred_i']['trait_basis_ru']}
# Правитель после выбора Зарока: фикстура хоста подставит vow сама, когда придёт choose_vow.


def other(k, key, traits, skills, wants=None, occasion=None, bonds=(), extra=(), family=(), cand_=None, integ_=None, generated=False, healthRu='Здоров', note=None):
    c = {'person': ref(k), 'self': False, 'traits': traits, 'education': None, 'extra': list(extra), 'coping': [], 'ailment': False,
         'healthRu': healthRu, 'candle': cand_, 'integrity': integ_, 'vow': None, 'skills': skills, 'bonds': list(bonds),
         'wants': wants, 'occasion': occasion, 'opinionOfPlayer': {'total': OP[k]['total'], 'zone': OP[k]['zone'], 'zoneRu': OP[k]['zoneRu'], 'top': OP[k]['reasons'][:3]},
         'family': list(family), 'generated': generated}
    if key:
        c['interpretationRu'] = interp(key); c['traitBasisRu'] = PERS[key]['trait_basis_ru']
    if note: c['noteRu'] = note
    return c


CH['alfred'] = other('alfred', 'ch.alfred', ALF_TRAITS, {'diplomacy': 9, 'martial': 10, 'stewardship': 9, 'intrigue': 6, 'learning': 8},
    wants={'textRu': 'Хочет быть рядом с королём в каждом походе', 'action': 'task'},
    occasion=None,
    extra=[{'id': 'tr.huntsman', 'nameRu': 'Ловчий', 'noteRu': 'Страстный охотник с юности; сам наставляет сокольничих и псарей (Ассер, гл. 22, 76)'}],
    family=[{'roleRu': 'брат и король', 'person': ref('aethelred')}, {'roleRu': 'сестра', 'person': ref('aethelswith')}],
    cand_=cand(0, 120), integ_=integ(55))
CH['alfred']['education'] = {'id': 'tr.edu_word', 'level': 1, 'nameRu': 'Учение слова', 'levelRu': 'Начатки', 'noteRu': 'Грамоте выучится позже: книжное учение придёт с 887 г. (Ассер)'}
CH['burgred'] = other('burgred', 'ch.burgred', hist_traits('ch.burgred'), {'diplomacy': 9, 'martial': 6, 'stewardship': 10, 'intrigue': 5, 'learning': 7},
    wants={'textRu': 'Хочет, чтобы Уэссекс пришёл на зов, если даны двинутся на Мерсию', 'action': 'ask_help'},
    family=[{'roleRu': 'жена — ваша сестра', 'person': ref('aethelswith')}])
CH['wulfhere'] = other('wulfhere', 'ch.wulfhere_wil', hist_traits('ch.wulfhere_wil'), {'diplomacy': 7, 'martial': 8, 'stewardship': 9, 'intrigue': 11, 'learning': 4},
    wants={'textRu': 'Хочет места в Думе — того, что отдано Этельвульфу', 'action': 'appoint'},
    occasion={'action': 'trait.straight', 'textRu': 'Он помнит суд 867 года и молчит. Прямодушный может сказать ему всё в лицо.', 'target': ID['wulfhere_wil']},
    note='Элдормен Уилтшира. Его нрав и судьба в источниках — по грамоте 901 г. о конфискации земель (S 362).')
CH['aethelwulf'] = other('aethelwulf', 'ch.aethelwulf_brk', hist_traits('ch.aethelwulf_brk'), {'diplomacy': 7, 'martial': 13, 'stewardship': 8, 'intrigue': 4, 'learning': 5},
    wants={'textRu': 'Хочет водить фирд Беркшира сам, без чужих приказов', 'action': 'task'})
CH['wulfthryth'] = other('wulfthryth', None, [trait('tr.devout', 1, 'role', sex='f'), trait('tr.modest', 1, 'role', sex='f'), trait('tr.meek', 1, 'role', sex='f')],
    {'diplomacy': 7, 'martial': 2, 'stewardship': 9, 'intrigue': 5, 'learning': 6},
    wants={'textRu': 'Хочет сына', 'action': None}, note='Известна по одной грамоте 868 г., где названа «regina» (S 340) [B]; о её нраве источники молчат.')
CH['wulfthryth']['interpretationRu'] = 'Источники молчат о её нраве. Все три нрава заданы игрой по роли и мерилу культуры.'
CH['heahmund'] = other('heahmund', 'ch.heahmund', hist_traits('ch.heahmund'), {'diplomacy': 8, 'martial': 9, 'stewardship': 7, 'intrigue': 4, 'learning': 11},
    wants={'textRu': 'Хочет, чтобы король стоял за Шерборн, как стоял его предшественник', 'action': 'gift'})
CH['aethelswith'] = other('aethelswith', 'ch.aethelswith', hist_traits('ch.aethelswith', 'f'), {'diplomacy': 9, 'martial': 2, 'stewardship': 8, 'intrigue': 5, 'learning': 7},
    wants={'textRu': 'Хочет мира между мужем и братьями', 'action': None})
CH['osric'] = other('osric', None, [trait('tr.sociable', 1, generated=True), trait('tr.sly', 2, generated=True), trait('tr.miserly', 1, generated=True)],
    {'diplomacy': 9, 'martial': 5, 'stewardship': 12, 'intrigue': 10, 'learning': 4}, generated=True,
    wants={'textRu': 'Хочет держать ключи от кладовых удела и дальше', 'action': None},
    note='Человек этой партии: имя — из пула англосаксонских имён пакета, в источниках его нет.')
CH['osric']['interpretationRu'] = 'Человек игры: ни имени, ни нрава источники не дают.'
CH['imar'] = other('imar', 'ch.imar', hist_traits('ch.imar'), {'diplomacy': 8, 'martial': 15, 'stewardship': 7, 'intrigue': 10, 'learning': 3},
    wants={'textRu': 'Хочет серебра — или земли, которую можно пахать', 'action': None})

# Нити правителя (S20) и связи двора между собой
BONDS = {
    ID['aethelred_i']: {'bonds': CH['aethelred']['bonds'] + [bond('burgred', 'kin', 'inlaws', 'even', None, None, None, 'Кровная нить · свояки', 'с 853'),
                                                             bond('aethelswith', 'kin', 'kin', 'even', None, None, None, 'Кровная нить · сестра'),
                                                             bond('heahmund', 'patron', 'patron', 'warm', None, None, None, 'Покровитель · епископ')]},
    ID['alfred']: {'bonds': [bond('aethelred', 'kin', 'brothers', 'warm', 1, 3, None, 'Кровная нить · братья')]},
    ID['burgred']: {'bonds': [{'with': ref('aethelswith'), 'bond': 'marriage', 'arc': 'marriage', 'labelRu': 'Лад в браке', 'warmth': 'warm', 'warmthRu': 'Тепло'}]},
    ID['wulfhere_wil']: {'bonds': [{'with': ref('osric'), 'bond': 'friend', 'arc': 'sworn', 'labelRu': 'Друг', 'warmth': 'warm', 'warmthRu': 'Тепло'}]},
    ID['aethelwulf_brk']: {'bonds': [{'with': ref('heahmund'), 'bond': 'friend', 'arc': 'sworn', 'labelRu': 'Друг', 'warmth': 'warm', 'warmthRu': 'Тепло'}]},
}
for k in ('wulfthryth', 'heahmund', 'osric', 'imar', 'aethelswith'):
    BONDS.setdefault(ID[{'wulfthryth': 'wulfthryth', 'heahmund': 'heahmund', 'osric': 'osric', 'imar': 'imar', 'aethelswith': 'aethelswith'}[k]], {'bonds': []})
CH['alfred']['bonds'] = BONDS[ID['alfred']]['bonds']
CH['burgred']['bonds'] = BONDS[ID['burgred']]['bonds']
CH['wulfhere']['bonds'] = BONDS[ID['wulfhere_wil']]['bonds']

# ───────── личные действия (S19) и прогнозы ─────────
def act(action, label, available=True, cost=None, cd=None, why=None, needs=None, trait=None, mark=None, verdict=None):
    a = {'action': action, 'labelRu': label, 'available': available}
    if cost: a['costRu'] = cost
    if cd: a['cooldownRu'] = cd
    if why: a['whyRu'] = why
    if needs: a['needsArg'] = needs
    if trait: a['trait'] = trait
    if mark: a['mark'] = mark
    if verdict: a['verdict'] = verdict
    return a


def mark(tr, mode, cracks, relief=False, voice=None):
    nm = CAT[tr]['name_ru']
    return {'trait': tr, 'traitRu': nm, 'mode': mode, 'cracks': cracks, 'relief': relief,
            'innerRu': nm + ' в вас: «' + (voice or (INNER[tr][0] if mode == 'in' else INNER[tr][1])) + '»'}


def groups_for(target_k):
    g = []
    if target_k == 'wulfhere':
        g = [{'id': 'friendship', 'labelRu': 'Дружба', 'actions': [act('gift', 'Дар', cost='10–100 золота', cd='раз в год', needs='gift_amount', verdict='free'),
                                                                   act('praise', 'Похвала', cd='раз в год', verdict='free'),
                                                                   act('confide', 'Открыть душу', False, why='Только с другом')]},
             {'id': 'power', 'labelRu': 'Власть', 'actions': [act('task', 'Поручение', cost='15 золота', cd='раз в год на вид', needs='task_kind', verdict='unlikely'),
                                                              act('appoint', 'Призвать в Думу', why=None, verdict='yes'),
                                                              act('oath', 'Призвать к клятве', False, why='Отказ: расположение ниже −20'),
                                                              act('rebuke', 'Упрёк', cd='раз в год', mark=None, verdict='free')]},
             {'id': 'peace', 'labelRu': 'Мир', 'actions': [act('reconcile', 'Примирение', cost='25 престижа', cd='раз в 5 лет', verdict='no')]},
             {'id': 'secret', 'labelRu': 'Тайное', 'actions': [act('sch.find_secret', 'Сыскать тайну', False, why='Замысел уже идёт: «Сыскать тайну»'),
                                                               act('sch.undermine', 'Подорвать доверие', mark=mark('tr.straight', 'against', 1), verdict='scheme')]},
             {'id': 'trait', 'labelRu': 'По нраву', 'actions': [act('trait.straight', 'Сказать в лицо', trait='tr.straight', mark=mark('tr.straight', 'in', 0, True), verdict='sure')]}]
    elif target_k == 'burgred':
        g = [{'id': 'friendship', 'labelRu': 'Дружба', 'actions': [act('gift', 'Дар', cost='10–100 золота', cd='раз в год', needs='gift_amount', verdict='free'),
                                                                   act('praise', 'Похвала', False, why='Только придворному, вассалу или родичу при дворе'),
                                                                   act('confide', 'Открыть душу', False, why='Только с другом')]},
             {'id': 'family', 'labelRu': 'Семья', 'actions': [act('matchmake', 'Сватовство', cost='по свахе', verdict='yes')]},
             {'id': 'peace', 'labelRu': 'Мир', 'actions': [act('ask_help', 'Просить серебра', verdict='yes'), act('ask_help_army', 'Просить войска', verdict='no'),
                                                           act('reconcile', 'Примирение', False, why='Обиды на вас он не держит')]},
             {'id': 'secret', 'labelRu': 'Тайное', 'actions': [act('sch.sway', 'Склонить', verdict='scheme')]}]
    else:  # alfred
        g = [{'id': 'friendship', 'labelRu': 'Дружба', 'actions': [act('gift', 'Дар', cost='10–100 золота', cd='раз в год', needs='gift_amount', verdict='free'),
                                                                   act('praise', 'Похвала', cd='раз в год', verdict='free'),
                                                                   act('confide', 'Открыть душу', False, why='Только с другом: Кровная нить — ещё не дружба')]},
             {'id': 'family', 'labelRu': 'Семья', 'actions': [act('matchmake', 'Сватовство', cost='по свахе', verdict='yes')]},
             {'id': 'power', 'labelRu': 'Власть', 'actions': [act('task', 'Поручение', cost='15 золота', cd='раз в год на вид', needs='task_kind', verdict='yes'),
                                                              act('oath', 'Призвать к клятве', verdict='yes'),
                                                              act('banish', 'Удалить от двора', cost='50 престижа', verdict='free')]},
             {'id': 'trait', 'labelRu': 'По нраву', 'actions': [act('trait.bold', 'Ловы на вепря', trait='tr.bold', mark=mark('tr.bold', 'in', 0, True), verdict='sure'),
                                                                act('trait.straight', 'Сказать в лицо', False, trait='tr.straight', why='Только тому, кто держит на вас обиду')]}]
    return {'groups': g}


INTER = {ID['wulfhere_wil']: groups_for('wulfhere'), ID['burgred']: groups_for('burgred'), ID['alfred']: groups_for('alfred')}


def fc(verdict, chance, score, reasons, marks=(), candle=None, cost=None, on_ok=None, on_fail=None, hook=None, remembers=None):
    r = {'verdict': verdict, 'verdictRu': {'yes': 'Да', 'unlikely': 'Вряд ли', 'no': 'Нет', 'free': 'Согласия не нужно', 'sure': 'Без броска'}[verdict],
         'chancePct': chance, 'score': score, 'reasons': reasons, 'marks': list(marks),
         'candle': candle or {'from': 0, 'to': 0, 'burnFrom': 180, 'burnTo': 180}, 'cost': cost or {}, 'onSuccessRu': on_ok, 'onFailRu': on_fail}
    if hook: r['hook'] = hook
    if remembers: r['remembers'] = remembers
    return r


W, B, A = ID['wulfhere_wil'], ID['burgred'], ID['alfred']
FC = {
    'reconcile|' + W: fc('no', 0, -29, [{'textRu': 'Основа: примирение', 'v': -10}, {'textRu': 'Расположение −28 → −14', 'v': -14},
                                        {'textRu': 'Надменный: уступить — унизиться', 'v': -10}, {'textRu': 'Ваша Цельность: «Цельный»', 'v': 5}],
                         cost={'prestige': 25}, on_ok='Снимется: «в 867 ты рассудил против него»', on_fail='Отказ. Надменному — ещё одна обида',
                         hook={'available': False, 'textRu': 'Услуги над ним у вас нет. Тайна поможет: замысел «Сыскать тайну» идёт'}),
    'task|' + W: fc('unlikely', 52, 1, [{'textRu': 'Основа: поручение', 'v': 10}, {'textRu': 'Расположение −28 → −14', 'v': -14}, {'textRu': 'Ваша Цельность: «Цельный»', 'v': 5}],
                    cost={'gold': 15}, on_ok='Сыск: с шансом 33 % раскроет тайну при дворе; он запомнит поручение (+1)', on_fail='Откажет при всех — двор увидит'),
    'appoint|' + W: fc('yes', 100, 20, [{'textRu': 'Место в Думе — честь', 'v': 15}, {'textRu': 'Хочет этого сам', 'v': 20}, {'textRu': 'Расположение −28 → −14', 'v': -14}],
                       on_ok='Вульфхер запомнит: «призвал в Думу» (+2). Этельвульф уступит место — и запомнит (−2)', on_fail='—',
                       remembers=[{'person': ref('wulfhere'), 'valence': 2, 'textRu': 'призвал меня в Думу'}, {'person': ref('aethelwulf'), 'valence': -2, 'textRu': 'удалил меня из Думы'}]),
    'trait.straight|' + W: fc('sure', None, None, [{'textRu': 'Он не Прямодушный и не Кроткий', 'v': 0}],
                              marks=[mark('tr.straight', 'in', 0, True, 'Пусть услышит от меня, а не от слуг.')], candle={'from': 0, 'to': 0, 'burnFrom': 180, 'burnTo': 150},
                              on_ok='Правда сказана. Обида не снимется: Вульфхер станет вашим Соперником', on_fail='—',
                              remembers=[{'person': ref('wulfhere'), 'valence': -1, 'textRu': 'король сказал мне всё в лицо при людях'}]),
    'sch.undermine|' + W: fc('unlikely', 47, None, [{'textRu': 'Ваша Тень 5 против его Тени 11', 'v': -18}, {'textRu': 'Друг при дворе цели: нет', 'v': 0}],
                             marks=[mark('tr.straight', 'against', 1)], candle={'from': 0, 'to': 0, 'burnFrom': 180, 'burnTo': 330},
                             on_ok='Бургред услышит худое о Вульфхере', on_fail='Раскроется: риск 26 %'),
    'gift|' + W: fc('free', None, None, [{'textRu': 'Дар принимают без согласия', 'v': 0}], cost={'gold': 25}, on_ok='Он запомнит дар: +1 на пять лет', on_fail='—'),
    'gift|' + B: fc('free', None, None, [{'textRu': 'Дар принимают без согласия', 'v': 0}, {'textRu': 'Щедрый ценит дар', 'v': 0}], cost={'gold': 50}, on_ok='Он запомнит щедрый дар: +2 на пять лет', on_fail='—'),
    'ask_help|' + B: fc('yes', 100, 24, [{'textRu': 'Основа: просьба о серебре', 'v': -10}, {'textRu': 'Расположение +29 → +14', 'v': 14},
                                         {'textRu': 'Щедрый', 'v': 15}, {'textRu': 'Ваша Цельность: «Цельный»', 'v': 5}],
                        on_ok='Серебро придёт. У Бургреда появится Услуга над вами', on_fail='Вы запомните отказ'),
    'ask_help_army|' + B: fc('no', 0, -16, [{'textRu': 'Основа: просьба о войске', 'v': -20}, {'textRu': 'Расположение +29 → +14', 'v': 14},
                                            {'textRu': 'Робкий: войско — не серебро', 'v': -15}, {'textRu': 'Ваша Цельность: «Цельный»', 'v': 5}],
                             on_ok='—', on_fail='Отказ. Вы запомните: «отказал в помощи»'),
    'task|' + A: fc('yes', 100, 52, [{'textRu': 'Расположение +70 → +35', 'v': 35}, {'textRu': 'Основа: поручение', 'v': 10}, {'textRu': 'Усердный', 'v': 10}],
                    cost={'gold': 15}, on_ok='Объезд удела: Контроль +5 на год; Альфред запомнит поручение (+1)', on_fail='—'),
    'praise|' + W: fc('free', None, None, [{'textRu': 'Похвала при Думе — без согласия', 'v': 0}, {'textRu': 'Надменный рад признанию', 'v': 0}],
                      on_ok='Он запомнит похвалу: +1 на три года', on_fail='—'),
    'rebuke|' + W: fc('free', None, None, [{'textRu': 'Упрёк — слово короля', 'v': 0}], on_ok='Он запомнит упрёк: −2 на три года; Тень его не уймётся', on_fail='—',
                      remembers=[{'person': ref('wulfhere'), 'valence': -2, 'textRu': 'король упрекнул меня при всех'}]),
    'matchmake|' + B: fc('yes', 100, 31, [{'textRu': 'Основа: сватовство', 'v': 0}, {'textRu': 'Расположение +29 → +14', 'v': 14}, {'textRu': 'Брак Этельсвит скрепил союз', 'v': 17}],
                         on_ok='Откроется сваха: кого сватать и за кого', on_fail='—'),
    'praise|' + A: fc('free', None, None, [{'textRu': 'Похвала брату — без согласия', 'v': 0}], on_ok='Альфред запомнит похвалу: +1 на три года', on_fail='—'),
    'matchmake|' + A: fc('yes', 100, 45, [{'textRu': 'Расположение +70 → +35', 'v': 35}, {'textRu': 'Брату пора жениться', 'v': 10}],
                         on_ok='Откроется сваха: невеста для Альфреда', on_fail='—'),
    'oath|' + A: fc('yes', 100, 40, [{'textRu': 'Основа: клятва', 'v': -5}, {'textRu': 'Расположение +70 → +35', 'v': 35}, {'textRu': 'Ревностный: клятва — святое', 'v': 10}],
                    on_ok='Альфред принесёт клятву: Узда над ним, пока он верен', on_fail='—'),
    'banish|' + A: fc('free', None, None, [{'textRu': 'Удалить можно любого', 'v': 0}], marks=[mark('tr.straight', 'against', 1, False, 'Брат не заслужил этого.')],
                      candle={'from': 0, 'to': 0, 'burnFrom': 180, 'burnTo': 420}, cost={'prestige': 50}, on_ok='Альфред уйдёт от двора и запомнит навсегда (−40)', on_fail='—',
                      remembers=[{'person': ref('alfred'), 'valence': -40, 'textRu': 'брат прогнал меня от двора'}]),
    'trait.bold|' + A: fc('sure', None, None, [{'textRu': 'Ловы — ваш отдых', 'v': 0}], marks=[mark('tr.bold', 'in', 0, True)],
                          candle={'from': 0, 'to': 0, 'burnFrom': 180, 'burnTo': 30}, on_ok='Свеча оправится; Альфред запомнит: «бились бок о бок» (+2). 10 % — лёгкая рана', on_fail='—',
                          remembers=[{'person': ref('alfred'), 'valence': 2, 'textRu': 'мы с братом взяли вепря у Кеннета'}]),
}

# ───────── Вести (S13R) ─────────
sec = EP['ev.p_secundarius_867']


def badge(icon, text, good):
    return {'icon': icon, 'textRu': text, 'good': good}


EVENTS = {
    '3': {'instance': 3, 'eventId': 'ev.p_secundarius_867', 'historical': True, 'titleRu': sec['title_ru'], 'textRu': sec['text_ru'],
          'kickerRu': 'Весть · Уэссекс · весна 867', 'plate': 'pl-867-05-witan', 'plateAltRu': 'Гравюра: король и витан в зале',
          'daysLeft': 58, 'defaultOption': 0,
          'actors': [{'key': 'a', 'person': ref('alfred'), 'labelRu': 'брат · 18 лет', 'opinion': 70, 'zoneRu': 'Предан', 'topRu': 'Брат и одна вера'}],
          'replyRu': 'Даны уже в Эофорвике. Скажи витану, кто я при тебе.', 'replyKindRu': 'игровая реплика', 'situation': 'ask',
          'options': [
              {'index': 0, 'labelRu': sec['options'][0]['label_ru'], 'hintRu': sec['options'][0]['hint_ru'],
               'badges': [badge('target-character', 'Нить с братом теплее', True), badge('prestige', 'витан увидит наследника', True)],
               'marks': [mark('tr.straight', 'in', 0, True, sec['options'][0]['inner_ru'])], 'candle': {'from': 0, 'to': 0, 'burnFrom': 180, 'burnTo': 130},
               'remembers': [{'person': ref('alfred'), 'valence': 2, 'classRu': 'навсегда', 'textRu': 'Брат назвал меня вторым при троне перед витаном'}]},
              {'index': 1, 'labelRu': sec['options'][1]['label_ru'], 'hintRu': sec['options'][1]['hint_ru'],
               'badges': [badge('prestige', '+10 престижа', True), badge('target-character', 'Нить с братом прохладнее', False)],
               'marks': [mark('tr.straight', 'against', 1, False, 'Дать дело, а имя придержать — это та же полуправда.')], 'candle': {'from': 0, 'to': 0, 'burnFrom': 180, 'burnTo': 340}},
              {'index': 2, 'labelRu': sec['options'][2]['label_ru'], 'hintRu': sec['options'][2]['hint_ru'],
               'badges': [badge('target-character', 'Нить с братом холодеет', False)],
               'marks': [mark('tr.straight', 'against', 2, False, 'Слово брату — и взять его назад?')], 'candle': {'from': 0, 'to': 1, 'burnFrom': 180, 'burnTo': 80},
               'remembers': [{'person': ref('alfred'), 'valence': -2, 'classRu': 'надолго', 'textRu': 'Брат отказал мне в месте при троне, когда даны стояли у Эофорвика'}]}],
          'hidden': [], 'sources': ['Ассер, гл. 29, 38, 42 [A]', 'Ассер, гл. 1: Альфред родился в 849 г. [A]'],
          'after': {'0': {'replyRu': 'Я буду рядом, брат. В каждой битве — рядом.', 'replyKind': 'thank', 'asHistory': True,
                          'historyRu': 'Как было: Ассер называет Альфреда «вторым» (secundarius) при короле-брате. Сама сцена перед витаном — игровая.',
                          'annalsRu': 'Король поставил Альфреда вторым после себя.', 'vowRu': 'Веха Зарока «Согласие с братом»: брат назван вторым при троне'},
                    '1': {'replyRu': 'Дело так дело. Но витан запомнит, что имени ты не сказал.', 'replyKind': 'grudge', 'asHistory': False,
                          'historyRu': 'Иначе, чем было: по Ассеру, Альфред был «вторым» при брате.', 'annalsRu': 'Король дал Альфреду отряд и поручения, но не назвал его вторым.'},
                    '2': {'replyRu': 'Сыновья, которых ещё нет? Пусть так. Но меч свой я понесу сам.', 'replyKind': 'grudge', 'asHistory': False,
                          'historyRu': 'Иначе, чем было: по Ассеру, Альфред был «вторым» при брате.', 'annalsRu': 'Король не назвал брата вторым и сберёг наследие для будущих сыновей.'}}},
}
feast = EP['ev.c_feast_hall']
EVENTS['5'] = {'instance': 5, 'eventId': 'ev.c_feast_hall', 'historical': False, 'titleRu': feast['title_ru'],
               'textRu': feast['text_ru'].replace('{a}', 'Тэн Осрик'), 'kickerRu': 'Весть двора · Винчестер · зима 867', 'plate': 'pl-867-07-feast', 'plateAltRu': 'Гравюра: пир в зале',
               'daysLeft': 18, 'defaultOption': 0,
               'actors': [{'key': 'a', 'person': ref('osric'), 'labelRu': 'тэн · рив удела', 'opinion': OP['osric']['total'], 'zoneRu': OP['osric']['zoneRu'], 'topRu': 'Помнит поручение'}],
               'replyRu': 'Государь, пусть певец споёт про Эллендун! Кто поднимет чашу первым?', 'replyKindRu': 'игровая реплика', 'situation': 'greet',
               'options': [{'index': 0, 'labelRu': feast['options'][0]['label_ru'], 'hintRu': feast['options'][0]['hint_ru'], 'badges': [badge('gold', '−15', False), badge('target-character', 'Осрик +10', True)], 'marks': []},
                           {'index': 1, 'labelRu': feast['options'][1]['label_ru'], 'hintRu': feast['options'][1]['hint_ru'], 'badges': [badge('target-character', 'Осрик −5', False)], 'marks': []},
                           {'index': 2, 'labelRu': feast['options'][2]['label_ru'], 'hintRu': feast['options'][2]['hint_ru'], 'badges': [badge('gold', '−40', False), badge('prestige', '+20', True)], 'marks': [],
                            'remembers': [{'person': ref('osric'), 'valence': 1, 'classRu': 'надолго', 'textRu': 'На зимнем пиру король дал мне кольцо из своих рук'}]},
                           {'index': 3, 'labelRu': feast['options'][3]['label_ru'], 'hintRu': feast['options'][3]['hint_ru'], 'onlyTraitRu': 'только для Храброго',
                            'badges': [badge('prestige', '+15', True), badge('target-character', 'Осрик +10', True)],
                            'marks': [mark('tr.bold', 'in', 0, True, feast['options'][3]['inner_ru'])], 'candle': {'from': 0, 'to': 0, 'burnFrom': 180, 'burnTo': 130}}],
               'hidden': [{'countRu': 'Есть ещё 1 вариант для другого нрава'}], 'sources': [],
               'after': {'3': {'replyRu': 'Ха! Король — первый среди своих, и спина у меня это помнит!', 'replyKind': 'thank', 'asHistory': None, 'annalsRu': None}}}

# ───────── Замыслы и тайны (S21) ─────────
SCHEMES = {'mine': [
    {'id': 4, 'scheme': 'sch.befriend', 'labelRu': 'Сблизиться', 'kind': 'personal', 'target': ref('aethelwulf'), 'third': None,
     'chancePct': 72, 'riskPct': None, 'monthsLeft': 3, 'months': 6, 'decision': False, 'skillRu': 'Слово 8 · общие нравы ×3',
     'onSuccessRu': 'Нить «Друг»: +40 к расположению, свеча легче'},
    {'id': 5, 'scheme': 'sch.find_secret', 'labelRu': 'Сыскать тайну', 'kind': 'hostile', 'target': ref('wulfhere'), 'third': None,
     'chancePct': 41, 'riskPct': 31, 'monthsLeft': 3, 'months': 6, 'decision': True, 'skillRu': 'Тень 5 против Тени 11',
     'mark': mark('tr.straight', 'against', 1, False, 'Рыться в чужих сундуках? Не так меня учили.'),
     'onSuccessRu': 'Одна из его тайн — ваша (если она есть)', 'onFailRu': 'Раскроется — он запомнит навсегда (−3)',
     'choices': [{'choice': 'hasten', 'labelRu': 'Ускорить', 'effRu': '−3 мес., риск +15'}, {'choice': 'wait', 'labelRu': 'Выждать', 'effRu': 'всё как есть'},
                 {'choice': 'lie_low', 'labelRu': 'Затаиться', 'effRu': '+3 мес., риск −15'}, {'choice': 'abandon', 'labelRu': 'Бросить', 'effRu': 'без последствий'}]}],
    'against': [{'id': 9, 'scheme': 'sch.undermine', 'labelRu': 'Подорвать доверие', 'ownerKnown': False, 'owner': None,
                 'suspect': ref('wulfhere'), 'whyRu': 'Соглядатай слышал: о вас худо говорят при дворе Бургреда', 'strengthRu': 'набирает силу', 'progressPct': 40,
                 'targetRu': 'Цель — ваше доброе имя у Бургреда'}]}
SECRETS = {'secrets': [{'id': 7, 'about': ref('osric'), 'secret': 'embezzlement', 'labelRu': 'Казнокрадство', 'severity': 'medium', 'severityRu': 'средняя',
                        'decided': False, 'inYourAnnalsRu': 'в летописи этой партии', 'howRu': 'Узнали, когда король сверял счёт удела',
                        'choices': [{'choice': 'hold', 'labelRu': 'Держать в руке', 'effRu': 'Услуга над Осриком', 'mark': mark('tr.straight', 'against', 1, False, 'Держать человека его грехом — та же ложь, только долгая.')},
                                    {'choice': 'reveal', 'labelRu': 'Разгласить', 'effRu': 'Снять с места без пени', 'mark': mark('tr.straight', 'in', 0, True, 'Пусть все знают — так честнее.')},
                                    {'choice': 'keep', 'labelRu': 'Сохранить', 'effRu': 'Он будет благодарен (+2)'}]}],
           'hooks': [], 'hooksOverMe': []}

CIRCLE = {'limit': 7, 'circle': [
    {'person': ref('alfred'), 'tagRu': 'Брат, второй при троне', 'opinion': OP['alfred']['total'], 'zone': OP['alfred']['zone'], 'lastSeenRu': 'вчера', 'newFace': False},
    {'person': ref('wulfthryth'), 'tagRu': 'Королева', 'opinion': OP['wulfthryth']['total'], 'zone': OP['wulfthryth']['zone'], 'lastSeenRu': 'сегодня', 'newFace': False},
    {'person': ref('heahmund'), 'tagRu': 'Новый епископ Шерборна', 'opinion': OP['heahmund']['total'], 'zone': OP['heahmund']['zone'], 'lastSeenRu': 'на Пасху', 'newFace': False},
    {'person': ref('aethelwulf'), 'tagRu': 'Верный меч Беркшира', 'opinion': OP['aethelwulf']['total'], 'zone': OP['aethelwulf']['zone'], 'lastSeenRu': 'весной', 'newFace': False},
    {'person': ref('wulfhere'), 'tagRu': 'Обойдён и помнит', 'opinion': OP['wulfhere']['total'], 'zone': OP['wulfhere']['zone'], 'lastSeenRu': 'на суде', 'newFace': False, 'plots': True},
    {'person': ref('burgred'), 'tagRu': 'Свояк из Мерсии', 'opinion': OP['burgred']['total'], 'zone': OP['burgred']['zone'], 'lastSeenRu': 'письмом', 'newFace': False},
    {'person': ref('osric'), 'tagRu': 'Рив удела, душа пира', 'opinion': OP['osric']['total'], 'zone': OP['osric']['zone'], 'lastSeenRu': 'вчера', 'newFace': True}]}

# ───────── Летопись рода (S24) — партия за Этельреда, 867–871 ─────────
ANNALS = {'years': [
    {'year': 867, 'lines': [
        {'textRu': 'В этот год войско данов взяло Эофорвик, и оба нортумбрийских короля пали у его стен.', 'asHistory': True, 'marginRu': 'как было', 'noteRu': 'Англосаксонская хроника, 867 [A]', 'weight': 4},
        {'textRu': 'Король поставил Альфреда вторым после себя перед витаном.', 'asHistory': True, 'marginRu': 'как было', 'noteRu': 'Ассер называет Альфреда «вторым» при короле (гл. 29, 38) [A]; сцена перед витаном — игровая', 'weight': 5},
        {'textRu': 'Король рассудил тяжбу людей Вульфхера против него, и элдормен не простил.', 'asHistory': None, 'marginRu': None, 'noteRu': 'Летопись этой партии', 'weight': 3}]},
    {'year': 868, 'lines': [
        {'textRu': 'В этот год Альфред взял в жёны Эалсвит, дочь элдормена гайни.', 'asHistory': True, 'marginRu': 'как было', 'noteRu': 'Ассер, гл. 29 [A]', 'weight': 4},
        {'textRu': 'Король повёл фирд к Снотенгахаму на помощь Бургреду, но битвы не было.', 'asHistory': True, 'marginRu': 'как было', 'noteRu': 'Англосаксонская хроника, 868 [A]', 'weight': 4},
        {'textRu': 'На свадебном пиру Альфреда скрутила боль без имени, и король оставил пир, чтобы молиться у ложа брата.', 'asHistory': None, 'marginRu': None, 'noteRu': 'Приступ — по Ассеру (гл. 74); поступок короля — выбор этой партии', 'weight': 5}]},
    {'year': 869, 'lines': [
        {'textRu': 'В этот год у короля родился сын, и нарекли его Этельвольд.', 'asHistory': None, 'marginRu': None, 'noteRu': 'Год рождения в пакете — допущение', 'weight': 4},
        {'textRu': 'Тэн Осрик утаил серебро из кладовых удела, и король узнал об этом, но промолчал.', 'asHistory': None, 'marginRu': None, 'noteRu': 'Летопись этой партии; Осрик — человек игры', 'weight': 3}]},
    {'year': 870, 'lines': [
        {'textRu': 'В этот год войско зимовало в Тетфорде, и король восточных англов Эадмунд пал от его рук.', 'asHistory': True, 'marginRu': 'как было', 'noteRu': 'Англосаксонская хроника, 870 [A]', 'weight': 4},
        {'textRu': 'Король и элдормен Этельвульф поклялись в дружбе на мощах.', 'asHistory': False, 'marginRu': 'иначе, чем было', 'noteRu': 'На деле: о дружбе короля и элдормена источники молчат', 'weight': 3}]},
    {'year': 871, 'lines': [
        {'textRu': 'В этот год даны пришли в Рэдинг. Этельвульф разбил их при Энглфилде и через четыре дня пал у вала.', 'asHistory': True, 'marginRu': 'как было', 'noteRu': 'Англосаксонская хроника, 871; Ассер, гл. 35–36 [A]', 'weight': 5},
        {'textRu': 'При Эшдауне король не встал от мессы, пока не кончилась служба, а Альфред повёл людей вверх по склону.', 'asHistory': True, 'marginRu': 'как было', 'noteRu': 'Ассер, гл. 37–38 [A как рассказ Ассера]', 'weight': 5},
        {'textRu': 'После Пасхи король Этельред умер, и Альфред, его брат, принял королевство.', 'asHistory': True, 'marginRu': 'как было', 'noteRu': 'Англосаксонская хроника, 871 [A]', 'weight': 5}]}]}

RULER_PAGE = {ID['aethelred_i']: {
    'person': ref('aethelred', age=24, alive=False), 'nameLineRu': 'Этельред, сын Этельвульфа', 'reignRu': 'на престоле 865–871 · в этой летописи с 867', 'yearsRu': '6 зим',
    'bynameRu': None, 'traits': AETH_TRAITS, 'integrity': integ(71),
    'vow': {'id': 'vow.brothers_accord', 'nameRu': 'Согласие с братом', 'state': 'done', 'stateRu': 'исполнен', 'done': 4, 'of': 4},
    'deeds': [{'textRu': 'Назвал брата вторым при троне перед витаном', 'dateRu': '867', 'asHistory': True},
              {'textRu': 'Оставил свадебный пир, чтобы молиться у ложа брата', 'dateRu': '868', 'asHistory': None},
              {'textRu': 'При Эшдауне не встал от мессы до конца службы', 'dateRu': '871', 'asHistory': True}],
    'lastWordsRu': 'Сыновья мои малы. Держи королевство, брат, и не обидь их.', 'lastWordsKind': 'игровая реплика',
    'saidRu': {'person': ref('alfred', age=22), 'textRu': 'Он назвал меня вторым, когда мог ждать сыновей. Такое не забывают.', 'kindRu': 'игровая реплика'},
    'diffRu': 'Правил, как было, в 4 из 5 развилок'}}
DEEDS = {ID['aethelred_i']: {'deeds': RULER_PAGE[ID['aethelred_i']]['deeds']}, ID['alfred']: {'deeds': []}}

# ───────── «Кто вы теперь» (S22) — Альфред, 871 ─────────
ALF71 = ref('alfred', age=22, rankRu='Король западных саксов', rank='king')
WHO_NOW = {'person': ALF71, 'traits': ALF_TRAITS, 'interpretationRu': interp('ch.alfred'),
           'extra': [{'id': 'tr.hidden_ailment', 'nameRu': 'Тайный недуг', 'noteRu': 'С 868 г.: приступ на свадебном пиру, боль без имени (Ассер, гл. 74)'},
                     {'id': 'tr.huntsman', 'nameRu': 'Ловчий', 'noteRu': 'Страстный охотник с юности (Ассер, гл. 22, 76)'}],
           'candle': cand(1, 420), 'integrity': integ(50), 'ailment': True, 'skills': {'diplomacy': 10, 'martial': 13, 'stewardship': 10, 'intrigue': 6, 'learning': 9},
           'predecessor': ref('aethelred', age=24, alive=False), 'predecessorKinRu': 'брату', 'reign': 2, 'dateRu': 'после Пасхи 871',
           'remember': [{'textRu': 'Брат назвал меня вторым при троне перед витаном', 'dateRu': '867', 'valence': 2},
                        {'textRu': 'Брат оставил пир и молился у моего ложа в день свадьбы', 'dateRu': '868', 'valence': 2},
                        {'textRu': 'Умирая, брат вручил мне королевство', 'dateRu': '871', 'valence': 3}],
           'lastWordsRu': 'Сыновья мои малы. Держи королевство, брат, и не обидь их.',
           'near': [],
           'court': {'devoted': 6, 'neutral': 11, 'hostile': 2, 'memoryRu': 'В память об Этельреде: +10', 'memoryCount': 8,
                     'shadowRu': 'Тень брата: −10', 'shadowCount': 1},
           'inherited': {'memories': 14, 'bonds': 3}, 'vowOffer': True}
P['ealhswith'] = person('ealhswith', 'Эалсвит', 19, 'Королева, жена Альфреда', 'f', rank='queen')
P['aethelwold'] = person('aethelwold_aetheling', 'Этельвольд', 2, 'Сын Этельреда I', rank='prince')
WHO.update(P)
WHO_NOW['near'] = [{'person': ref('ealhswith'), 'labelRu': 'жена · Лад в браке', 'warmthRu': 'Тепло'},
                   {'person': ref('aethelwold'), 'labelRu': 'сын брата · «Обделённые»', 'warmthRu': 'Ровно'},
                   {'person': ref('aethelswith', age=33), 'labelRu': 'сестра', 'warmthRu': 'Тепло'},
                   {'person': ref('burgred', age=51), 'labelRu': 'свояк', 'warmthRu': 'Ровно'}]

VOW_OFFER = {ID['aethelred_i']: {'offers': [VOWS['vow.brothers_accord'], VOWS['vow.shield_of_land'], VOWS['vow.bookman']], 'cooldownRu': None,
                                 'abandonRu': 'Отказаться потом можно: свеча прогорит сильно, Цельность потускнеет, новый Зарок — через пять лет'},
             ID['alfred']: {'offers': [VOWS['vow.wessex_letters'], VOWS['vow.shield_of_land'], VOWS['vow.peace_of_soul']], 'cooldownRu': None,
                            'abandonRu': 'Отказаться потом можно: свеча прогорит сильно, Цельность потускнеет, новый Зарок — через пять лет'}}

CHAR_BY_ID = {WHO[k]['id']: v for k, v in CH.items()}
CHAR_BY_ID[ID['alfred'] + '@871'] = dict(CH['alfred'], person=ALF71, self=True, candle=cand(1, 420), integrity=integ(50), ailment=True,
    extra=WHO_NOW['extra'], opinionOfPlayer=None, wants=None, occasion=None, heir=None,
    actionsSelf=[{'action': 'trait.devout', 'labelRu': 'Всенощная', 'trait': 'tr.devout'}, {'action': 'trait.industrious', 'labelRu': 'Объезд удела', 'trait': 'tr.industrious'},
                 {'action': 'trait.bold', 'labelRu': 'Ловы на вепря', 'trait': 'tr.bold'}],
    bonds=[{'with': ref('ealhswith'), 'bond': 'marriage', 'arc': 'marriage', 'labelRu': 'Лад в браке', 'warmth': 'warm', 'warmthRu': 'Тепло', 'opinion': 46},
           {'with': ref('aethelwold'), 'bond': 'kin', 'arc': 'dispossessed', 'labelRu': 'Кровная нить · «Обделённые»', 'warmth': 'even', 'warmthRu': 'Ровно', 'opinion': 12}])

OPINION = {}
for k in OP:
    OPINION[WHO[k]['id'] + '>' + ID['aethelred_i']] = dict(OP[k], a=ref(k), b=ref('aethelred'))

out = {
    'meta': {'pack': 'bi-867', 'date': '0867-03-15', 'dateRu': '15 марта 867', 'player': ID['aethelred_i'], 'heirAfter': ID['alfred'],
             'generatedBy': 'tools/rp-ui/build_fixtures.py', 'contract': 'docs/game-spec/18-rolevoy-otygrysh-igrabelnyi-srez.md §18.5–§18.8',
             'noteRu': 'Нравы, обоснования, интерпретации и тексты исторических Вестей — из данных bi-867 (review: ai_draft). Расположение, Зарубки, замыслы, тайны и Летопись — пример одной партии [ИГРА].'},
    'views': {
        'rp.character': CHAR_BY_ID, 'rp.opinion': OPINION, 'rp.interactions': INTER, 'rp.bonds': BONDS,
        'rp.schemes': SCHEMES, 'rp.secrets': SECRETS, 'rp.event': EVENTS, 'rp.vow_offer': VOW_OFFER, 'rp.who_now': WHO_NOW,
        'rp.annals': ANNALS, 'rp.ruler_page': RULER_PAGE, 'rp.memorable_deeds': DEEDS, 'rp.court_circle': CIRCLE,
        'rp.occasion': {ID['wulfhere_wil']: CH['wulfhere']['occasion']}},
    'forecast': {'interaction': FC},
    'vows': VOWS,
}
os.makedirs(os.path.dirname(OUT), exist_ok=True)
with open(OUT, 'w', encoding='utf-8') as f:
    json.dump(out, f, ensure_ascii=False, indent=1)
    f.write('\n')
print('fixtures →', os.path.relpath(OUT, ROOT), os.path.getsize(OUT), 'bytes')
