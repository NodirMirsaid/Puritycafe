# Стол трёх Колонн: что присылает хост (пакет 1, песочница)

Источник правил — `docs/game-spec/22-kolody-stroy-relef.md` §12.1–12.4. Образцы ответов — `sample-battle.json` рядом: это настоящий вывод хоста на сиде 867 (`steps[]{noteRu, call, name, args, response}`), его сверяет тест `Sample_IsTheAnswerOfTheHost`; переписать после смены правил — тот же тест с `MK_WRITE_SAMPLES=1`. Страница ничего не считает: все числа и тексты берутся из ответа.

## Вызовы

| Вызов | Аргументы | Ответ |
|---|---|---|
| `query sandbox_battle` | `{tale: 'winchester_860' \| 'trial', seed?}` — новый бой; `{state}` — показать бой из записи | объект боя |
| `query sandbox_order` | `{state, cols: [[id…],[…],[…]], reserve: [id…]}` или `{state, auto: true}` — расстановка | объект боя |
| `query sandbox_order` | `{state, round, order, col?, unit?, card?}`; `order`: `none`, `press`, `brace`, `unit`, `card`, `auto`, `retreat` | объект боя после Круга |
| `query sandbox_order` | `{state, order: 'auto', all: true}` — остаток боя решает воевода | объект боя, `phase: 'done'` |
| `forecast deploy_preview` | `{state, cols, reserve}` | `{ok, whyNotRu, chance, chanceTextRu, cols[]{col, need, needFor, sign, signRu, parts[], arrows[]}}` |

- **`state` — вся память боя.** Хост между вызовами ничего не хранит. Страница кладёт `response.state` в следующий вызов без изменений и не читает его.
- Без `seed` берётся сид игры: один и тот же бой с теми же костями. Для «ещё раз» пришлите другое целое число.
- **Отказ** (`refusalRu` не `null`) — бой остался прежним, ответ полный. Невыполнимый запрос (нет сказания, нет `state`) — `{error: 'текст'}`.
- Мир, журнал и сохранения песочница не трогает. `ashdown_871` в пакете 1 нет: вернётся `error`.

## Порядок экранов

`deploy` (только `trial`) → `order` (Круги 0, 1, 2) → `done`. Фазы `reveal` хост не присылает: после `sandbox_order` новый Круг уже лежит последним в `rounds[]`; страница сначала показывает его кости, потом новые `cols[]`.

## Поля объекта боя

| Поле | Что это |
|---|---|
| `me`, `attacker` | сторона игрока и нападающая: 0 или 1. Нападающий всегда 0, в обоих боях игрок — 1 |
| `step` | ступень боя: 0 — открыт только Запас (сказание), 4 — всё |
| `date`, `great`, `roundEnds` | в песочнице `null`; дата словами — `dateRu` |
| `round`, `roundNameRu` | Круг, который предстоит (0…2); в `done` — последний |
| `chance`, `chanceTextRu` | шанс игрока из 100 и готовая фраза |
| `tiles[]` | `place` — сколько даёт обороне; `notesRu[]` — строки под клеткой; `work` — `null` или `{id, nameRu, art}` |
| `sides[]` | `men` врага — только люди в Колоннах, пока его Запас закрыт: вошёл отряд — число выросло; `shortRu` — как сторону звать в строках; `lead` — `null`, если полководец не назван; `lead.col: null` — он не в Колонне; `moraleParts[]` в сумме дают `moraleStart`. У врага `reserve: null` (есть только `reserveCount`; массив — если открыт «Вестью»), `order` всегда `null`: его Наказ виден в `rounds[]` после броска |
| `cols[]` | `need` — «Надо N+» игрока; `sign` −1/0/+1 и `signRu`; `power[нападающий, оборона]`; `main[]{unit, side}`; `units[]` — карты обеих сторон, сторона в `side` |
| `cols[].parts[]` | строки под числом. `side` — чья Надбавка, `v` — её величина (у «Дрогнула» отрицательная). `need` = 11 − свои + чужие, в пределах 2…20. `hintRu` — пояснение или `null`; `art` — значок. У строки `numbers` бывает `v: 0`: Колонны почти равны, число не меняется, а `hintRu` говорит, сколько Мощи не хватает до +1 |
| `cols[].arrows[]` | Стрелка рода: `from`, `to` — `id` карт, `v`, `textRu` |
| `cols[].status[]` | `id`: `shaken`, `steady`, `tight`; `side` — на ком; `ru`, `textRu`, `art` |
| `units[]`, `reserve[]` | `id` — целое, единое на бой (номера врага идут без пропусков и о Запасе не говорят); `power` — Мощь; `traits[]{id, ru, textRu}`; `leader` — `null` или `{id, nameRu, portrait, prowess}`, где `id`, `portrait` и `prowess` могут быть `null`; `main` — главная карта Колонны |
| `reserve[].ifEnter[]` | `need` этой Колонны, если ввести карту сейчас; `fresh` — сколько дают «Свежие силы» в этом Круге, `freshOk` — хватит ли карты на них. До расстановки пусто |
| `orders[]` | `press` (если открыт), `brace` (если открыт), `none`, `auto`. `ifCol[]{col, needs[]}` — «Надо» всех Колонн, если дать Наказ в `col`; `null` — число не меняется. Кнопки «Ввести отряд» и «Отступить» — по `reserve[]` и `canRetreat` |
| `hand[]` | `ok`, `whyNotRu`; `cols[]` — куда можно; `ifCol[]{col, needs[], noteRu}`. Приём без Колонны: `cols: []`, в `ifCol[0].col` — `null`, в вызове `col` не нужен (присланный не читается). До расстановки рука пуста: её раздают перед Сшибкой |
| `deploy` | `canEdit`; `auto{cols, reserve}` — строй воеводы (кнопка «Как поставил воевода»); `limitsRu[]` |
| `rounds[]` | `orders[]{side, kind, card, unit, col, textRu}`; `rolls[]`: `need`, `dice[]` (две при знаке), `kept` — всё со стороны игрока; `winner`, `over`, `rung` (`pushed`, `crushed`, `routed`), `rungRu`, `moraleLoss[2]`, `nat` (20, 1 или `null`), `shakenSet` и `shakenCleared` — сторона или `null`, `textRu`; `moraleBefore[2]`, `moraleAfter[2]` (бывает меньше нуля: строй сломлен) |
| `canRetreat`, `decided`, `winner` | `winner` — сторона или `null` |
| `report` | `null` до конца; потом `{won, textRu, helped[], hurt[], cols[]{nameRu, wonRolls, lostRolls, shakenAtEnd}, tipRu, losses, pursuit, fates}`. `helped`/`hurt` — до трёх `{ru, art}`; последние четыре поля в песочнице `null` |
| `tale` | `textRu` — перед боем; `hintRu` — строка-указатель на этот Круг или `null`; `historyRu` — что было на самом деле, только в `done`; `plate` — ключ картины или `null`; `review: 'ai_draft'` — историк ещё не проверил |

Ключи `dateRu`, `shortRu`, `textRu` у меток и свойств, `condRu`, `moraleBefore`, `report`, `tale`, `refusalRu`, `state` — сверх §12.1; остальные названы по нему.
