# Стол «Колонны»: что страница читает у ведущего

Для автора запроса `sandbox_battle` (спецификация 22, §12.1–12.4). Страница — `docs/play/js/war/line/`.
Все обращения к ведущему собраны в `host.js`; остальные модули получают готовый объект боя и ничего не считают.

## 1. Как страница зовёт ведущего

| Что | Вызов | Ждёт в ответ |
|---|---|---|
| Открыть бой | `query('sandbox_battle', { tale })`, `tale`: `trial` или `winchester_860` | объект боя §12.1 (`v: 2`) — сам или в обёртке `{ battle \| state, report }` |
| Начать заново | `query('sandbox_battle', { tale, state: 'start' })` | то же |
| Расстановка | `submit({ kind: 'sandbox_order', tale, battle, cols: [[…],[…],[…]], reserve: […] })` или `{ …, auto: true }` | новый объект боя или ничего (тогда страница переспросит `sandbox_battle`) |
| Наказ Круга | `submit({ kind: 'sandbox_order', tale, battle, round, order, col, unit, card })`, `order`: `none`, `press`, `brace`, `unit`, `card`, `auto`, `retreat` | то же |
| Прогноз строя | `forecast('deploy_preview', { battle, tale, cols, reserve })` | `{ ok, whyNotRu, chance, cols[]{ col, need, parts[], arrows[] } }` |

Страница считает, что ведущий отвечает, если на `sandbox_battle` пришёл объект с `cols[]`, `sides[]` и `v ≥ 2`.
Иначе (сейчас ведущий отвечает `{ error: 'unknown view sandbox_battle' }`) проигрывается запись
`sample-battle.json`. Отказ ведущего по ходу (`{ ok: false, error }`) показывается строкой подсказки над кнопками.

## 2. Какие поля читаются

**Бой.** `id, v, placeRu, titleRu, columns, me, attacker, step, phase, round, roundNameRu, chance, chanceTextRu, canRetreat, decided, winner`.

**`tiles[]`.** `col, nameRu, art, work{ nameRu, art }, place, notesRu[]`.

**`sides[]`.** `side, nameRu, men, lead{ nameRu, portrait }, morale, moraleStart, moraleParts[]{ ru, v }, reserveCount, handCount`.

**`cols[]`.** `col, nameRu, need, sign, signRu, parts[]{ id, ru, side, v, hintRu }, arrows[]{ from, v, textRu }, status[]{ id, side, ru, art }, main[]{ unit, side }, power[2], units[]{ id, side, nameRu, suit, suitRu, men, power, drill, gear, traits[]{ ru }, leader{ nameRu, portrait }, art, main }`.

**`reserve[]`.** Поля отряда и `ifEnter[]{ col, need, fresh, freshOk }`.

**`orders[]`.** `kind, nameRu, textRu, ifCol[]{ col, needs[3] }` (`ifCol: null` — «Надо» не меняется, годится любая Колонна).

**`hand[]`.** `id, nameRu, templateRu, textRu, ok, whyNotRu, cols[], art, ifCol[]{ col, needs[3], noteRu }`.

**`deploy`.** `canEdit, auto{ cols, reserve }, limitsRu[]`.

**`rounds[]`.** `n, nameRu, orders[]{ side, kind, textRu }, rolls[]{ col, need, dice[], kept, winner, rung, rungRu, moraleLoss[2], nat, textRu }, moraleAfter[2]`.

**Итог (`battle_report`).** `won, title, from, to, textRu, pursuit.textRu, sides[]{ side, lossPct, units[]{ nameRu, before, after } }, helped[]{ ru, art }, hurt[]{ ru, art }, cols[]{ nameRu, wonRolls, lostRolls, shakenAtEnd }, drillUp[]{ nameRu, level }, tipRu`.

Не читаются (есть в контракте, странице пока не нужны): `county, date, great, skirmish, roundEnds, needFor, sides[].rel, sides[].order, sides[].reserve, lead.martial, lead.col, hand[].rounds, hand[].src, hand[].rel, rolls[].over, rolls[].shakenSet, rolls[].shakenCleared, report.days, report.score, report.prestige, report.banner, report.kind, report.battle, report.fates`.

## 3. Где контракт неполон или неясен

Ниже — места, где страница вынуждена была выбрать толкование. Номер — порядок важности.

1. **`parts[]`: знак и основа.** В §12.1 сказано «сумма даёт `need`», но не сказано, есть ли в списке строка основы (11) и с каким
   знаком идут строки сторон. Страница читает так: строка с `side: null` — основа, показывается как есть; строка стороны игрока
   рисуется «легче» (▼, со знаком минус), строка врага — «труднее» (▲, плюс). Сумму страница не считает, «Итого» — это `need`.
   Прошу закрепить: основа приходит строкой `{ id: 'base', ru: 'Основа', side: null, v: 11 }`; `v` — всегда Надбавка той стороны, чья
   строка (положительная — в пользу этой стороны). Надёжнее было бы поле `dNeed` (на сколько строка сдвигает «Надо» игрока):
   тогда странице не нужен даже знак. Если «Надо» упёрлось в 2 или 20, нужна отдельная строка-пояснение (`id: 'clamp'`).
2. **`rolls[]` без разбора.** После Броска «Надо» в Колонне уже другое (вошёл Запас, сыгран Приём), а строк разбора для числа
   `rolls[].need` нет. Сейчас по касанию «Надо» в показе Круга открывается разбор состояния ДО Наказов с пометкой об этом.
   Прошу добавить `rolls[].parts[]` (те же строки, что в `cols[].parts`, на момент Броска).
3. **`phase: 'reveal'`.** Не описано, как страница сообщает, что бросок показан. Запись сразу отдаёт состояние следующего Круга
   (`phase: 'order'`) с новым элементом в `rounds[]`; страница сама показывает последний Круг и ждёт «Дальше». Если ведущий
   вернёт `reveal`, страница покажет Круг и по «Дальше» перейдёт к выбору Наказа без нового запроса. Прошу либо не отдавать
   `reveal` в песочнице, либо описать команду подтверждения.
4. **`sandbox_battle` и `sandbox_order`: форма.** Не сказано: (а) возвращает ли `sandbox_battle` сам объект боя или обёртку и что
   значит аргумент `state`; (б) что возвращает `sandbox_order` (страница примет и объект боя, и пустой ответ); (в) как отличить
   расстановку от Наказа — страница шлёт те же поля, что `battle_deploy` и `battle_order`, одной командой.
5. **Итог в песочнице.** `battle_report` приходит событием, а у песочницы событий нет. Страница ждёт итог полем `report` в ответе
   `sandbox_battle` (или внутри объекта боя), когда `decided: true`. Без него экран итога покажет только победу или поражение и Дух.
6. **`battle_report.sides[].side`.** В 19 §10.4 стороны названы `att` и `def`, в 22 — индексами 0 и 1. Страница ждёт индексы,
   как в `battles`. Суммарных потерь числом людей в отчёте нет — показываю `lossPct`, по отрядам — «было → стало» в записи боя.
   У `tipRu` нет действия (в §13.6 рядом кнопка «Показать»): нужна цель, например `tip{ ru, sheet, target }`. Ключа картины
   итога нет — страница берёт `res-field-held` при победе и `res-field-lost` при поражении (осада — `res-walls-held` — не различима).
7. **`arrows[]`.** Не сказано, что такое `from` и `to` — сторона или отряд. Страница читает `from` как сторону, в чью пользу стрелка.
   Стрелка также должна быть строкой в `parts[]` (в записи — `id: 'arrow'`), иначе разбор не сойдётся с «Надо».
8. **`rolls[].nat`.** Значения не перечислены. Страница ждёт `'glory'` (выпало 20), любое другое непустое значение рисует как
   неудачу с трещиной; в записи — `'panic'` (выпала 1). `kept` читается как значение кости, а не номер в `dice[]`.
9. **`hand[].ok` и Круг.** Не сказано, учитывает ли `ok` Круг (`rounds[]`). Страница верит только `ok` и `whyNotRu`.
   Приём без цели (сбор Духа) в записи приходит с `cols: []`, и страница шлёт его без `col`.
10. **«Пусть решает воевода».** §4.7 — один Круг, §4.13 — «одно касание до итога». Страница шлёт `order: 'auto'` на один Круг.
11. **Роды войск.** Ключи `suit` в §12.1 не перечислены. Страница знает `spears, household, shooters, riders, engines`
    (как ключи значков §14); неизвестный род рисуется значком «?», подпись берётся из `suitRu`.
12. **Тексты обучения.** Вступление сказания (две сцены с подписями), строки подсказок ступени 0 и лист «Как играть» —
    на странице (`table.js`: `INTRO`, `HELP`, `hintText`). Если это должно приходить от ведущего, нужно поле вроде
    `tale{ scenes[]{ art, titleRu, textRu }, hintRu }` в ответе `sandbox_battle`.
13. **`deploy_preview`.** Нет `chanceTextRu` — страница сама ставит слово «Удержим» или «Возьмём» по `attacker`. Отказ
    (`ok: false`) страница показывает строкой `whyNotRu` и гасит «В бой».
14. **Сказание и Дух.** Чтобы «Винчестер, 860» кончался за два Броска, в записи у рати Дух 4 (строка `moraleParts`: «гружена
    добычей»). Это ниже границ §4.9 (6…10). Нужно решение автора правил: либо разрешить сказанию свой Дух, либо иной сценарий.
15. **Мелочи.** `sides[].lead` бывает `null` (рать без названного вождя) — страница это переносит. `lead.portrait` может быть `null`
    (нет лица в наборе) — тогда лицо не рисуется. `status[]` без числа: «Дрогнула −2» видно только в разборе.

## 4. Запись `sample-battle.json`

Только данные, которые отдаёт ведущий, и тела ходов:

```
tales.<tale>.start                     — с какого ответа начинать
tales.<tale>.answers.<id>.battle       — ответ sandbox_battle (§12.1)
tales.<tale>.answers.<id>.accepts[]    — { body, to }: тело sandbox_order, которое запись принимает, и id следующего ответа
tales.<tale>.answers.<id>.previews[]   — { body, answer }: ответы deploy_preview (§12.3)
tales.<tale>.answers.<id>.report       — battle_report (§12.2), когда бой решён
```

- `winchester_860`: одна Колонна, 9 ответов, все ветки (ввести Запас или нет в каждом Круге).
- `trial`: три Колонны, расстановка и три Круга, 56 ответов. Записаны не все ходы: в Сшибке — Запас в Середину или на
  Левое крыло, «Стена щитов» в Середине, «Навалиться» справа, без Наказа; дальше по два-три хода на Круг, отступление — на
  главной линии. Бой принимается только в строю воеводы; прогнозы расстановки записаны для строя воеводы и для
  перестановки любой одной карты. Незаписанный ход запись отклоняет, страница помечает его «нет в записи».
- Числа записи согласованы между собой по §4 спецификации (составлены вне страницы). `chance` в записи — оценка по простой модели,
  а не расчёт ведущего. Потери и погоня в отчётах условны.
