# Стройка и поле края: что страница получает от ведущего (Т2)

Источник — `docs/game-spec/24-temp-stroika-voina.md` §4.3, §4.6 и `22-kolody-stroy-relef.md` §3, §6.2, §12.4. Образец — `works-sample.json`: настоящие ответы ведущего, равенство держит тест `WorksHostTests.Sample_IsTheAnswerOfTheHost` (переписать: `MK_WRITE_SAMPLES=1`). Статус: ai_draft.

Страница ничего не считает: цена, срок, шанс, отказ и слова о пользе приходят готовыми. `null` — строки на экране нет.

## 1. `county_sheet.field` — поле края

| Ключ | Что это |
|---|---|
| `tiles[3]` | клетки слева направо со стороны обороны: `col` 0–2, `colRu`, `id`, `nameRu`, `art`, `place` (Место обороны с работой), `notesRu[]` — что клетка даёт обороне, словами |
| `tiles[].work` | стоящая работа `{id, nameRu, art}` или `null`; `tiles[].fromRu` — от чего она: «Малая работа», «Залатать стены — Винтанчестер», «Примета места» |
| `tiles[].building` | что здесь строится: `{id, nameRu, art, fromRu, monthsLeft, readyOn, readyOnRu}`; `readyOn: null` — работы стоят. Только в своей державе |
| `noteRu`, `rel`, `relRu`, `sourceRu`, `locus`, `reviewed` | примета места, оценка источника буквой и словами, источник, место в нём. У поля по рельефу всё `null`. В `locus` бывает «[проверить]» — показывать как есть, за «Подробнее» |
| `mine` | свой удел: можно заказывать |
| `worksStanding`, `worksMax` | работ на поле из скольких |
| `smallQueue {active, max}` | места малых работ всей державы (2), отдельно от мест построек |
| `underWay` | малая работа этого края или `null` (край отдан — идёт работа нового хозяина, здесь `null`); вид — как в `realm_works.fieldWorks[]` |
| `options[]` | что можно заказать, клетка за клеткой (Середина первой): `work, nameRu, art, col, colRu, cost, months, effectRu, ok, whyNotRu`. Шанса здесь нет: его даёт прогноз §2 по касанию |

## 2. Прогнозы

`forecast("field_work_quote", {county, work, col})` → `ok, whyNotRu, cost, months, readyOn, readyOnRu, gold, goldAfter, effectRu, tiles[], chance`.

- `tiles[]` — только меняющиеся клетки: `{col, colRu, before, after}`, клетка — как в §1 (без `col`).
- `chance` — «шанс дома» из единого прогноза боя: `before`, `after` (из 100), `why` (`war`, `great_host`, `neighbour`), `vsRu` («Против Великого войска»), `homeMen`, `chanceRu` («Удержим дома: 54 → 60 из 100»), `armyRu` («Дома у Винчестера: шанс +6»; не растёт — `null`). «До» и «после» — одна расстановка на поле без работ: «после» не бывает ниже «до». `chance: null` — врага, с которым сравнить, нет. Сил врага в ответе нет: их может скрывать туман.
- Неверное имя работы или клетки — `{error}`.

`forecast("build_quote", {holding, line})` получил два ключа: `armyRu` — строка «Для войска» («Залатанная стена в Середине: обороне +1, врагу тесно. Ополчение края +10 %»), `null` — Колоннам постройка ничего не даёт; `field` — `{county, countyRu, lostRu, effectRu, tiles[], chance}` (`lostRu` — «Засека справа пропадёт»: какую малую работу сотрёт постройка; `null` — никакую) или `null`, если поле края прежнее. `armyRu` есть и у построек в `holding.options[]`.

## 3. Приказы

- Заказ: `{ kind: "field_work", county, work, col }`; `work` — `ditch`, `stakes`, `abatis`.
- Отмена: `{ kind: "field_work", county, cancel: true }`; вернётся `refund`.

Отказ приходит по-русски в `reason`.

## 4. `realm_works`

- `queue` — места построек, как было; `smallQueue` — места малых работ; `fieldWorks[]` — идущие: `county, countyRu, work, nameRu, art, col, colRu, done, total, stall, stallRu, readyOn, readyOnRu, paid, refund`.
- `counties[].fieldWorksAllowed` — сколько малых работ можно заказать в крае сейчас.
- `best` — «Что построить дальше». `kind: "build"` — прежние `holding, holdingRu, county, countyRu, quote`; `kind: "field_work"` — `holding` и `quote` **равны `null`**, всё в `fieldWork` (вид — как у прогноза §2). `forArmy` — совет войску; `armyRu` — его польза строкой. `waitOn`, `waitOnRu` — день, когда достроится другая: вторая сейчас увела бы месяц в минус; `null` — начинать можно.
- Совет войску — край, где шанс дома самый низкий, работа от +2 (`advice_ru.yaml → min_home_gain`), и не та, что сотрёт малую работу.
- Чередование: после двух доходных приказов подряд (`advice_ru.yaml → army_after_income`) третий совет — войску. Если того, чья очередь, начать нельзя, а другое можно, приходит другое.

Строка `nextbuild.js` показывает и `kind: "field_work"`: «Дальше: Ров через дорогу · Эксетер · 20 зол. · дома 54 → 60».

## 5. Вести и карта

- Готовая работа — событие `built`, строка сверху без паузы. Всё, что готово в один день, — одно событие: `title`, `text`, `count`; `holding` бывает `null`.
- Враг срыл работу — тоже `built`, с `razed: true`.
- `map.works.fieldWorks[]` — малые работы своей державы для знаков на карте: `county, work, nameRu, art, col, done, total, ready`.
