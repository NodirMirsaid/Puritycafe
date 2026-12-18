# `unity/` — оболочка клиента Unity 6

Здесь будет Unity-проект клиента (SIM-12; карта, UI, портреты). Сейчас в каталоге только заготовка `Packages/manifest.json`, которая подключает ядро. Полноценный проект (`ProjectSettings/`, `Assets/`) создаёт клиентская команда в Unity 6 (`6000.0` LTS).

## Как Unity видит ядро

Ядро — это три сборки из `src/`. Их исходники не копируются в `unity/`: Unity компилирует те же `.cs`-файлы, что и `dotnet build`.

| Сборка | `.asmdef` | Ссылки | `noEngineReferences` |
|---|---|---|---|
| `MK.Core` | `src/MK.Core/MK.Core.asmdef` | — | `true` |
| `MK.Content` | `src/MK.Content/MK.Content.asmdef` | `MK.Core`, `YamlDotNet.dll` | `true` |
| `MK.Sim` | `src/MK.Sim/MK.Sim.asmdef` | `MK.Core`, `MK.Content`, `YamlDotNet.dll` | `true` |
| `MK.Play` | `src/MK.Play/MK.Play.asmdef` | `MK.Core`, `MK.Content`, `MK.Sim`, `YamlDotNet.dll` | `true` |
| `MK.Web` | `src/MK.Web/MK.Web.asmdef` | `MK.Play`; только для браузера (WASM), в Unity не компилируется: `defineConstraints: MK_WEB_HOST` | `true` |

- **`noEngineReferences: true`** запрещает сборкам ссылаться на `UnityEngine` и `UnityEditor`. Попытка использовать API движка в ядре — ошибка компиляции в Unity. В `dotnet` то же правило проверяет тест `DeterminismGuardTests` (07 ADR-02).
- **`.asmdef` лежат рядом с `.csproj`.** `dotnet build` игнорирует `.asmdef`, а Unity не компилирует `.csproj` и `Directory.Build.props` (импортирует их как обычные файлы). Выход сборки `dotnet` пишется в `artifacts/` (`UseArtifactsOutput`). Поэтому в `src/` нет `bin/` и `obj/`, которые Unity импортировала бы как ассеты.
- **Каталог `src/` — локальный UPM-пакет** `com.medievalkingdoms.core` (`src/package.json`). Unity-проект подключает его строкой в `Packages/manifest.json`:

  ```json
  { "dependencies": { "com.medievalkingdoms.core": "file:../../src" } }
  ```

  Путь `file:` считается от `unity/Packages/`. Пакет не копируется: правка `.cs` в `src/` сразу видна и в Unity, и в `dotnet`.

## Совместимость кода ядра с Unity 6

- `netstandard2.1`, C# 9, `Nullable` (`src/Directory.Build.props`). Unity 6 компилирует C# 9. Новые возможности языка в `src/` запрещены, тестам и инструментам (`net8.0`, C# 12) — можно.
- `record` и `init` работают благодаря `src/MK.Content/Internal/IsExternalInit.cs`. Тип `internal`, поэтому он не конфликтует с определением в Unity.
- Детерминизм (07 ADR-04): без `float`/`double`, без `System.Random`, без часов. Хеш мира должен совпадать на CoreCLR (CI) и IL2CPP (Android/iOS). Проверку на IL2CPP (кроссплатформенный golden «bi-867, сид 42, 10 лет») добавит SIM-12 — сцена-раннер, которая сравнит хеш с `tests/MK.Sim.Tests/Golden/bi867_seed42_10y.txt`.

## Что сделать при создании проекта

1. Создать проект Unity 6 в этом каталоге (`unity/`) и сохранить строку пакета `com.medievalkingdoms.core` в `Packages/manifest.json`. Unity допишет туда свои пакеты.
2. Положить `YamlDotNet.dll` 16.3.0 (сборка `netstandard2.1` из NuGet-пакета `YamlDotNet`) в `unity/Assets/Plugins/YamlDotNet/`. На неё ссылаются `MK.Content.asmdef` и `MK.Sim.asmdef` (`overrideReferences: true`, `precompiledReferences`). Бинарник в репозиторий не кладётся: его скачивает скрипт подготовки, который появится вместе с проектом.
3. Для IL2CPP добавить `unity/Assets/link.xml` с `<assembly fullname="YamlDotNet" preserve="all"/>`. Ядро использует только `RepresentationModel`, без сериализатора на рефлексии, но защита от вырезания кода дешевле отладки на устройстве.
4. Закоммитить `.meta`-файлы, которые Unity создаст в `src/` при первом импорте. GUID должны быть стабильны у всех. `dotnet` эти файлы игнорирует.
5. Не добавлять в `src/` ничего, что зависит от Unity. Мосты к движку (`MonoBehaviour`, загрузка `TextAsset` → `BalanceLoader.Load(...)`, `ContentLoader`) живут в отдельных сборках внутри `unity/Assets/` и ссылаются на `MK.*` как на обычные asmdef.

## Данные в рантайме

Загрузчики ядра принимают и пути, и текст:

- `BalanceLoader.Load(string…)` и `BalanceLoader.ParseStartRules(string, …)` разбирают таблицы баланса из строк, например из `TextAsset`.
- `WorldLoader.Build(ContentPack, …)` строит мир из пакета в памяти.

С S1 YAML будет заменён упакованным `.mkpak` (SIM-16). До этого клиент может читать YAML из `StreamingAssets/`.
