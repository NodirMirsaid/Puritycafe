# Medieval Kingdoms — руководство разработчика ядра

Ядро игры — чистый C# без ссылок на `UnityEngine`. Один и тот же код собирается двумя способами:

- `dotnet` — для тестов и CI;
- Unity — через `.asmdef` с `noEngineReferences: true` (08 SIM-01).

## Требования

- .NET SDK 8.0.1xx. Версия зафиксирована в `global.json` с `rollForward: latestFeature`.
- Python 3.8+ — только для генераторов в `tools/`. Сборке и тестам он не нужен.

## Команды

```bash
dotnet build MedievalKingdoms.sln                  # Debug: проверки переполнения Fx включены (MK_CHECKED)
dotnet test  MedievalKingdoms.sln                  # все тесты (~3 с)
dotnet build MedievalKingdoms.sln -c Release       # Release: переполнение Fx — детерминированный wrap
dotnet test  MedievalKingdoms.sln -c Release
dotnet test  tests/MK.Core.Tests --filter "FullyQualifiedName~Fx"   # подмножество тестов
dotnet format MedievalKingdoms.sln --verify-no-changes              # проверка форматирования (как в CI)

dotnet run --project tools/mk-validate -- content --pack bi-867     # HistoryValidator: 0 блокирующих ошибок
dotnet run --project tools/mk-validate -- content --pack bi-1066    # пакет 1066 (вертикальный срез)
dotnet run --project tools/mk-validate -- content --pack bi-867 --update-id-snapshot   # переснять .ids-snapshot (VAL-P01), только без ошибок ID
dotnet run --project tools/mk-sim -c Release -- --content content --scenario bi-867 --years 10 --seeds 5 --out out/
dotnet run --project tools/mk-sim -c Release -- --scenario bi-867 --years 50 --seeds 5 --verify --out out/50y   # демография и коридоры экономики
dotnet run --project tools/mk-sim -c Release -- --scenario bi-867 --years 100 --seeds 5 --verify --out out/100y # долгий прогон: коридор родов и населения (L-08)
dotnet run --project tools/mk-sim -c Release -- --scenario bi-1066 --years 10 --seeds 3 --verify --out out/1066
dotnet run --project tools/mk-export/src -- --pack bi-867 --years 20 --seed 42    # снимок для docs/prototype/data/bi-867.json (жизненный цикл включён; так же bi-1066)
python3 -m http.server 8767 -d docs & node docs/prototype/check.js http://127.0.0.1:8767/prototype/   # проверка прототипа (Playwright), затем пережать PNG в 128 цветов
tools/mk-web/build.sh && node docs/play/check.js        # играбельный прототип в браузере (WASM, нужен wasm-tools): сборка docs/play, проход S0–S18 со снимками и долгая партия до 1453 (docs/dev/play-integ.md)
node docs/play/check-rp-integ.js                        # ролевой проход в браузере 390×844: вступление → Зарок → 3 года Вестей → листы, действия, замысел → смерть → «Теперь вы — …» (docs/dev/rp-integ.md)
node docs/play/check-court.js --shots <папка>            # лист «Двор» (20 §1.3, §5, §6) 390×844: вкладки, Дипломатия, союз, «Держава и договоры», Замыслы и мастер — на образцах ответов (?menufix=1) и на живом хосте
node docs/play/check-line.js [--shots <папка>] [--scale 2]  # стол «Колонны» на живом ведущем (22 §12–13), 390×844 и 360×640: сказание до итога, три пробы боя (воевода; своя расстановка, Приём, Запас, «Навалиться»; отступление), отказы, цели 44 px, текст 12 px
```

Ключи `mk-sim` спринта 3:

- `--life chronicle|free|off|none` — режим истории жизненного цикла (DYN-01); `none` — только экономика, как в v0;
- `--historical-deaths` — опция «исторические смерти» режима «Летопись»;
- `--require-sane` — код выхода 4, если сид вышел из коридора вменяемости демографии.

С спринта 4 в `summary.txt` добавлены: наследования по закону и по запасному пути (избрание, женская линия, вакансии), повторные браки и «люди времени» (поток dynasty); сводка экономики по всем сидам — медианы казны в МД12 и долей валового по рангу и индекс накопления мира по сидам (поток econ_sinks).

Вывод `mk-sim`:

| Файл | Содержимое |
|---|---|
| `seed_<seed>.csv` | казна и доходы правителей по годам |
| `economy_<seed>.csv` | разбор доходов и расходов и флаги коридоров `11` §10.2–§10.4 |
| `demography.csv`, `demography_decades.csv` | живые, рождения, смерти, династии, наследования |
| `hashes.csv`, `summary.txt` | хеши и сводка |

Результаты сборки складываются в `artifacts/` (`UseArtifactsOutput`). В каталогах `src/` нет `bin/` и `obj/`, поэтому Unity может импортировать исходники напрямую.

CI (`.github/workflows/ci.yml`) выполняет шаги в таком порядке:

1. restore;
2. build и test в Debug;
3. `mk-validate content --pack bi-867` и `--pack bi-1066` (красный на блокирующих ошибках);
4. отдельный шаг golden-тестов (синтетический мир и «bi-867, сид 42, 10 лет»);
5. build и test в Release;
6. `mk-sim --scenario bi-867 --years 10 --seeds 5 --verify`; хеш сида 42 обязан совпасть с golden;
7. `mk-sim --scenario bi-1066 --years 10 --seeds 3 --verify`;
8. `dotnet format --verify-no-changes`.

Отдельные задания `golden-cross-platform` (ubuntu и macos) и `compare-platform-hashes` сверяют хеши всех сидов и лет между платформами (R-10).

Вывод `mk-sim` сохраняется артефактом `mk-sim-bi-867`.

## Структура решения

| Путь | Назначение |
|---|---|
| `src/MK.Core` | Fixed-point `Fx` (Q32.32) и `Fx16` (Q16.16), `GameDate` (юлианский календарь), счётный ГСЧ `Rng`, хеши FNV-1a 64 и xxHash64, типизированные ID с поколениями и `EntityTable<TId,TRow>` |
| `src/MK.Content` | Модель исторических данных и YAML-загрузчик с диагностикой; EDTF-даты. Формат описан в `content/README.md` |
| `src/MK.Sim` | `World`: таблицы сущностей (Character, Dynasty, House, Title, County, Holding, Army), таблицы правителей, имён и беременностей, `ComputeHash()`, инварианты 07 §16.2; тик `Simulation`; экономика v1 и бюджет ИИ (`Economy/`); жизненный цикл DYN-01 и временное наследование (`Life/`); таблицы баланса, коридоры и демография (`Balance/`, `Life/DemographyLoader`); загрузчик дня 0 `Loading/WorldLoader`; стройки, новшества и лёгкая Дума (`Works/`); команды игрока (`Commands/`); вне хеша — тревоги, советы, прогнозы и модели экранов для хоста (`Views/`, `docs/dev/play-sim-build.md`) |
| `tests/MK.*.Tests` | xUnit-тесты, net8.0 |
| `tools/mk-validate` | CLI `HistoryValidator` (net8.0), см. `content/README.md` |
| `tools/mk-sim` | Headless-стенд (net8.0): сценарий из пакета (`bi-867`, `bi-1066`), N лет, M сидов → CSV, хеши, демография и проверка коридоров экономики, см. `docs/dev/sprint-3-demo.md`, `docs/dev/sprint-4-demo.md` |
| `tools/mk-export` | JSON-снимок пакета после N лет с жизненным циклом (`mk.export.snapshot/2`: `life_events`, `born_characters`, `county_changes`, `ruler_changes`) для веб-прототипа; `src/` — CLI, `tests/` — тесты детерминизма и формы, `data/place-lonlat.csv` — временные координаты |
| `docs/prototype` | Статический прототип на JS по дизайн-системе: данные из `mk-export`, проверка `check.js` (Playwright), скриншоты, см. `docs/prototype/README.md` |
| `tools/map-baker` | Пекарь карты среза «Уэссекс, 867» (Python 3): кэш высот/берегов/графств → пакет `docs/prototype-map/data/wessex/`, атлас и предпросмотры; рендерер карты — `docs/play/map/`, см. `docs/dev/map-baker.md` |
| `tools/testvectors` | Эталонный генератор тест-векторов `Fx` на Python (точная арифметика) |
| `tools/codegen` | Генератор `EntityIds.cs` |
| `tools/schema` | Проверка YAML по JSON Schema (`validate_content.py`) |
| `content/` | YAML-данные (пакеты `bi-867`, `bi-1066`, образец `_sample`; в пакете также `births_arrivals.yaml`, `name_pools/`, `id_migrations.yaml`, `.ids-snapshot`), JSON Schema, реестр источников |
| `balance/` | Таблицы баланса (`economy.yaml`, CSV), коридоры `corridors.yaml`, демография `demography.yaml` (схема `/2`), законы наследования `succession.yaml`, война `war.yaml`, наёмники `mercenaries.yaml` и значения дня 0 `start_867.yaml`, `start_1066.yaml`, см. `balance/README.md` |
| `docs/dev/` | Заметки разработчиков: `sprint-1-2-demo.md`, `review-sprint-1-2.md`, заметки потоков спринта 3 `s3-*.md`, итог `sprint-3-demo.md`, заметки потоков спринта 4 `s4-*.md`, итог `sprint-4-demo.md`, заметки потоков войны `w-war-core.md`, `w-war-ext.md`, `w-adjacency.md` и их слияние `integ-war.md`, потоки прототипа `play-sim-build.md`, `play-web.md`, `play-sim-attacks.md`, `play-sim-life.md` и их слияние `play-integ.md`, ролевой слой `rp-sim.md`, `rp-ui.md` и их слияние `rp-integ.md`, «Ратный стол» (SIM, части 1 и 2) `war-ratny-stol-sim.md`, ADR в `adr/` |
| `unity/` | Оболочка Unity 6: `src/` подключается как локальный UPM-пакет, сборки — через `.asmdef` с `noEngineReferences: true`. См. `unity/README.md` |

Общие настройки задаются в `Directory.Build.props`.

- **Библиотеки (`src/`)**:
  - `netstandard2.1`, C# 9, `Nullable`.
  - `TreatWarningsAsErrors`.
  - XML-документация обязательна для всех публичных членов.
- **Тесты**: `net8.0`, C# 12.
- **Зависимости**:
  - `MK.Content` → YamlDotNet 16.3.0. В Unity его нужно положить как `YamlDotNet.dll` (см. `MK.Content.asmdef`).
  - Тесты → xUnit. FluentAssertions не используется: у v8 коммерческая лицензия.

## Правила детерминизма (07 §4.4)

Ядро обязано давать одинаковый результат на x86 и ARM, на CoreCLR и IL2CPP.

1. **Без `float`, `double` и `decimal`** в состоянии и логике симуляции. Для дробных величин используется `Fx`, для массовых полей — `Fx16`. Значения из YAML (`lonlat` и др.) парсятся сразу в `Fx` из десятичной строки.
2. **Без `System.Random`.** Используется только `Rng(seed, stream, counter)`: результат зависит от аргументов, а не от числа предыдущих вызовов.
3. **Без часов.** `DateTime.Now`, `Stopwatch` и `Environment.TickCount` в ядре запрещены. Время — это `GameDate`.
4. **Без итерации по `Dictionary` и `HashSet`.** Словари используются только для поиска; для перечисления — `EntityTable` (порядок индексов) или отсортированные списки.
5. **Без `string.GetHashCode()`** (в .NET Core он рандомизирован). Для строк используются `Fnv1a64` и `XxHash64`.
6. **Полный порядок в сортировках.** Последний ключ сравнения — ID.
7. **Без `UnityEngine`** в `src/`.

Пока анализаторов LOC001–LOC010 нет (08 SIM-08), правила 1–3, 5 и 7 проверяет тест `MK.Sim.Tests/DeterminismGuardTests`. Он сканирует `src/**/*.cs`, игнорируя комментарии и строки, и падает при нарушении.

## Fixed-point: правило округления

- **`Fx`**: Q32.32 на `long`. Диапазон [−2³¹, 2³¹ − 2⁻³²], шаг 2⁻³².
- **`Fx16`**: Q16.16 на `int`. Диапазон [−2¹⁵, 2¹⁵ − 2⁻¹⁶].

В 07 §4.2 этот тип назван `Fx32`; имя `Fx16` взято из 08 SIM-02.

**Округление.** Результат `*`, `/`, `FromRatio`, `Parse` и `Fx16.FromFx` округляется к **ближайшему** представимому значению. Точная середина округляется **от нуля**. Правило симметрично: `(−a)·b = −(a·b)`.

- Сложение, вычитание и `Fx16 → Fx` точны.
- `%` и `FloorToInt` / `CeilToInt` / `TruncateToInt` / `RoundToInt` описаны в XML-документации.

**Переполнение.**

- В Debug и при `MK_CHECKED` бросается `OverflowException`.
- В Release результат — детерминированный wrap.
- Деление на ноль бросает исключение всегда.

**Умножение** выполняется через переносимое 64×64→128 (`FixedMath.Mul64`), без `Math.BigMul`, ради netstandard2.1 и IL2CPP. **Деление** — длинным делением.

**Строки.** `ToString()` даёт 10 знаков для `Fx` и 5 для `Fx16`; этого достаточно для точного обратного разбора. `Parse` принимает только десятичную запись без экспоненты.

**Тесты.**

- `FxVectorTests.g.cs` — 225 векторов от независимого эталона на Python.
- `FxPropertyTests` — по 10⁶ случайных случаев для `*` и `/` у `Fx` и для `Fx16` против `BigInteger`.
- `FxTests` — алгебраические свойства и крайние значения.

Регенерация векторов:

```bash
python3 tools/testvectors/gen_fx_vectors.py > tests/MK.Core.Tests/FxVectorTests.g.cs
```

## ГСЧ

`Rng` — счётный генератор на основе SplitMix64:

- `value(seed, stream, counter) = Mix(key(seed, stream) + (counter + 1)·γ)`;
- `Rng.For(seed, a, b, c…)` строит поток из нескольких ключей (подсистема, сущность, день, соль).

Методы:

| Метод | Что делает |
|---|---|
| `NextU64` / `NextU32` | Сырые значения |
| `NextInt(max)` | Без смещения, метод Лемира |
| `NextFx01` | Значение в [0, 1) |
| `Chance(p)` | Всегда расходует ровно одно значение |

Тесты закрепляют эталонные значения: их изменение означает несовместимость сохранений и реплеев. Также есть хи-квадрат на 10⁶ выборок.

## Типизированные ID и таблицы

**ID.** `CharacterId`, `DynastyId`, `HouseId`, `TitleId`, `CountyId`, `HoldingId`, `ArmyId` устроены как `readonly struct` из `int Index` и `ushort Generation`. Поколение 0 означает `None`.

- Структуры генерируются из одного шаблона, руками файл не правится:

  ```bash
  python3 tools/codegen/gen_entity_ids.py > src/MK.Core/Entities/EntityIds.cs
  ```

- Новый тип ID — новая строка в `ENTITIES` внутри скрипта.

**Таблица `EntityTable<TId,TRow>`** — массив структур со списком свободных слотов (LIFO) и поколениями.

- Удаление увеличивает поколение при следующем создании, поэтому старый ID становится «висячим»: `Contains` возвращает `false`, `Get` бросает `StaleEntityIdException`.
- Слот с исчерпанным поколением (65535) выводится из оборота навсегда.
- Итерация `foreach` идёт по возрастанию индекса и не выделяет память.

**Хеш мира.** `World.ComputeHash()` считает xxHash64 в каноническом порядке:

1. версия формата, сид, дата;
2. таблицы в фиксированном порядке;
3. для каждой таблицы — поколения и признак жизни всех слотов, строки живых слотов (поля в порядке объявления, little-endian) и порядок свободного списка.

Если формат хеша меняется, нужно увеличить `World.HashLayoutVersion` и обновить эталоны в `WorldHashTests`.

**Инварианты.** `WorldInvariants.Check(world)` проверяет:

- целостность таблиц;
- «висячие» и обязательные ссылки;
- живых держателей титулов;
- де-юре-дерево (ранг и отсутствие циклов);
- отсутствие циклов сеньор → вассал;
- связи графство ↔ владение;
- диапазоны (Смятение, здоровье, навыки);
- лимит в 15 000 живых персонажей.
- жизненный цикл (DYN-01): взаимность браков (`INV-SPOUSE`), нет живых, привязанных к мёртвому сюзерену, двору, владению или войску (`INV-DEADLINK`), корректность беременностей и счётчиков династий.

Отчёт детерминирован: проход идёт по порядку слотов.

## Контент

Формат YAML, правила перевода EDTF в игровую дату, статус `ai_draft`, метки `[проверить]` и коды диагностики описаны в `content/README.md`.

Загрузка:

```csharp
var result = ContentLoader.Load("content", "_sample", new LoadOptions());
foreach (var d in result.Diagnostics.Items) Console.WriteLine(d);  // file:line: error CODE at path: message
```

JSON Schema лежат в `content/schema/`. Тест `SchemaSyncTests` сверяет списки полей схем с загрузчиком (`ContentSchema`).

## Загрузчик дня 0 (SIM-16)

`MK.Sim.Loading.WorldLoader` строит `World` на дату старта пакета:

```csharp
BalanceTables balance = BalanceLoader.LoadDirectory("balance");
StartRules start = BalanceLoader.LoadStartRules("balance", "867");        // balance/start_867.yaml
LoadedWorld lw = WorldLoader.Load("content", "bi-867", balance, start, new WorldLoadOptions { Seed = 42 });
var sim = new Simulation(lw.World, balance);
```

Порядок работы:

1. **Проверка.** Пакет проверяется `HistoryValidator`. При блокирующих ошибках или персонаже категории `generated` (HIST-001) бросается `WorldLoadException` с отчётом (`ex.Report`).
2. **Создание сущностей** в порядке контента:
   - династии и дома;
   - персонажи: живые на старте и мёртвые записи для генеалогии; исторические рождения и пришельцы откладываются;
   - титулы: из `titles.yaml` и графские из `counties.yaml`;
   - графства и владения.
3. **Держатели.** Держатель графства берётся из `assignments.yaml`; при `held_by_liege` графство уходит в удел сеньора. Держатель высшего титула берётся из `start_states.titles`.
4. **Связи:** родители, супруг (главным супругом становится только связь типа `marriage`; `more_danico` и `concubinage` в симуляции пока не моделируются), сеньор, двор, место, главный титул.
5. **Казна держав:** уклад, стартовая дружина и казна по `start_<эра>.yaml`, абстрактные держания сверх Предела удела (ADR-S3-01).
6. **История для DYN-01** (`lw.Life`): браки после старта, исторические рождения и пришельцы (`births_arrivals.yaml`), пулы имён.
7. **Инварианты.** В конце проверяются `WorldInvariants`.

`LoadedWorld` хранит соответствие ID контента ↔ handle и русские имена для отчётов. Эти данные не входят в хеш. `ContentKey` строк — FNV-1a 64 от ID контента.

Решения загрузчика (временные):

- **Технические «основные дома».** Модель мира привязывает персонажа к дому, а не к роду. Для членов рода без явного дома загрузчик создаёт технический «основной дом» рода (`ContentKey = FNV(<род>#main)`); людей при этом не создаёт.
- **Неизвестная дата рождения у мёртвых записей** (`XXXX`) хранится как `default(GameDate)`. Живым персонажам игровая дата рождения обязательна.
- **Рельеф `farmland` из контента** соответствует `floodplain` в `terrain.csv` («Пойма / пашня», `11` §4.3). Соответствие задано в `terrain_aliases` файла `start_867.yaml`.
- **Индексы культуры и веры** — позиция в `ReferenceData` + 1; 0 — не задано. Изменение порядка списков меняет хеш.

## Golden-тесты

| Тест | Сценарий | Эталон |
|---|---|---|
| `GoldenTests` | Синтетический мир, сид 42, 10 лет, скрипт команд | `tests/MK.Sim.Tests/Golden/synthetic_seed42_10y.txt` |
| `Bi867GoldenTests` | `content/bi-867` + `balance/`, сид 42, 10 лет (867–877), без команд, с жизненным циклом (режим «Летопись») | `tests/MK.Sim.Tests/Golden/bi867_seed42_10y.txt` (раскладка хеша v12 — «Ратный стол», `docs/dev/war-ratny-stol-sim.md`; до неё после слияния `rp/integ`, раскладка хеша v11 — ролевой слой `rp/sim` поверх `play/integ`, см. `docs/dev/rp-integ.md`; до него `play/integ`, раскладка v10 — см. `docs/dev/play-integ.md`; до него потоки `play/sim-build`, `play/sim-attacks`, `play/sim-life` меняли эталон каждый по-своему; до них — `0x8A2590B503A16D14` / `0x57EF046A37A198F0` после слияния войны `integ/war`, `docs/dev/integ-war.md`) |

Эталон `bi-867` содержит хеш дня 0, хеш на каждое 1 января и финальный хеш. Его меняет любая правка `content/bi-867`, `balance/*`, загрузчика или систем симуляции. Так и задумано: golden ловит непреднамеренные изменения правил (SIM-07).

**Как обновить эталон** (только вместе с осознанным изменением, 07 §16.3):

```bash
MK_UPDATE_GOLDEN=1 dotnet test tests/MK.Sim.Tests --filter "FullyQualifiedName~Bi867GoldenTests.MatchesPinnedGolden"
git diff tests/MK.Sim.Tests/Golden/       # проверить, что изменились именно ожидаемые хеши
```

Можно и без переменной окружения: сообщение упавшего теста содержит блок `actual`, его копируют в файл эталона. В описании PR указывают причину изменения хеша: какая правка контента, баланса или правил. CI дополнительно сверяет финальный хеш эталона с выводом `mk-sim` для сида 42. Синтетический эталон обновляется так же, копированием блока `actual`.

## Ещё не сделано (следующие задачи)

- Анализаторы LOC001–LOC010 (SIM-08). Сейчас их временно заменяет тест-сканер.
- Таблицы `exp` / `log` / `sqrt` для `Fx`.
- Индекс «графства державы» и прочие side-tables (индексы детей, вассалов и титулов уже есть: `WorldIndexes`).
- Загрузчик дня 0 из `.mkpak` вместо YAML (SIM-16, с S1).
- `dev_start_867.csv` вместо заглушки Обжитости по классу плотности (`balance/start_867.yaml`).
- «Выборный стол» как отдельный закон, смена закона (`05` §9.3), регентство (`05` §9.6), «Сваха» игрока. Законы наследования (DYN-02), «Сваха» ИИ (DYN-04) и регулятор населения (L-08) сделаны в спринте 4 — `docs/dev/s4-dynasty.md`.
- Военный сток золота и наёмники ИИ: стройки ИИ, Великие стройки и пиры-сток избытка сделаны в спринте 4 (`docs/dev/s4-econ-sinks.md`), но у малых богатых держав (Дублин) казна выходит из коридора `11` §10.4, а доля строек — выше §10.3.
- Сводный список открытых вопросов — `docs/dev/sprint-4-demo.md` §9 (спринт 3 — `sprint-3-demo.md` §8).
- Unity-проект в `unity/` (сейчас только `Packages/manifest.json`) и кроссплатформенный golden на IL2CPP (SIM-12).
