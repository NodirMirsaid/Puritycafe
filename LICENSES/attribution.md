# Лицензии и атрибуция внешних данных (14 §8.7)

Каждый набор данных, использованный пекарем карты (`tools/map-baker`) или художниками, записывается сюда
**до** коммита производного артефакта. Сырые файлы лежат в `tools/map-baker/cache/` (вне Git, см. `.gitignore`);
их URL, размер и SHA-256 пишутся в `tools/map-baker/cache/manifest.json` при `bake.py fetch`, а ожидаемые
SHA-256 всех файлов закреплены в Git — `tools/map-baker/fetch.lock.json` (ревизии репозиториев — коммиты, не ветки).
Производные артефакты — пакет `docs/prototype-map/data/wessex/` и предпросмотры `docs/prototype-map/preview/`.

Строка для экрана «Об игре / Источники карты» (обязательна в любой сборке, где показана карта):

> Рельеф: Mapzen/Tilezen terrain tiles (AWS Open Data) — SRTM, GMTED2010 © USGS; ETOPO1 © NOAA; EU-DEM —
> produced using Copernicus data and information funded by the European Union; United Kingdom terrain data
> © Environment Agency copyright and/or database right 2015. Берега, реки, озёра: Made with Natural Earth.
> Границы графств: Office for National Statistics, Open Government Licence v3.0; contains OS data © Crown
> copyright and database right. Античные названия и координаты: Pleiades (CC BY 3.0).

## Наборы данных

| Набор | Откуда (кэш) | Что берём | Лицензия | Атрибуция | Статус |
|---|---|---|---|---|---|
| **Terrain tiles, формат Terrarium** (Mapzen/Tilezen, AWS Open Data, бакет `elevation-tiles-prod`) | `s3.amazonaws.com/elevation-tiles-prod/terrarium/{z}/{x}/{y}.png`, z9 — весь кадр, z10 — зона A; 464 плитки (`cache/terrarium/`) | Высоты → `heightmap16.png`, `hillshade.png`, подложки `base_*.webp` (светотень, снег), расстановка холмов `relief.json`, сток рек `water.json` | **Составная**: SRTM, GMTED2010, 3DEP — общественное достояние (USGS); ETOPO1 — общественное достояние (NOAA); EU-DEM — Copernicus (свободное использование с атрибуцией); Великобритания — Environment Agency (в тексте атрибуции Tilezen: «© Environment Agency copyright and/or database right 2015. All rights reserved») | Обязательна — текст по `tilezen/joerd` `docs/attribution.md` (строка выше) | **Разрешено с атрибуцией; [проверить юристом]**: формулировка «All rights reserved» у данных Environment Agency в тексте Tilezen расходится с публикацией LIDAR EA под OGL. На z9–z10 для Британии, по документации Tilezen, работают в основном SRTM/GMTED/EU-DEM, но это нужно подтвердить до релиза. Для прототипа — допустимо |
| **Natural Earth 1:10m** (Physical: `ne_10m_land`, `ne_10m_minor_islands`, `ne_10m_coastline`, `ne_10m_rivers_lake_centerlines`, `ne_10m_rivers_europe`, `ne_10m_lakes`, `ne_10m_lakes_europe`) | `raw.githubusercontent.com/nvkelso/natural-earth-vector/ca96624a56bd078437bca8184e78163e5039ad19/geojson/*.geojson` (`cache/natural_earth/`) | Маска суши/моря (с уточнением по DEM и правками `content/bi-867/map/coast_edits.yaml`), озёра | Общественное достояние | Не требуется; ставим «Made with Natural Earth» | Разрешено (`12` §3.2). Ревизия — коммит `ca96624` (ветка `master` на 18.12.2026); SHA-256 — `fetch.lock.json` |
| **ONS: Local Authority Districts (December 1961) in England and Wales BFC** и слитый слой «Administrative Counties (December 1961)» | Копия в GitHub-репозитории `Helvetti20212/England-Wales1961` (коммит `759d7c4`), `cache/ons1961/` | Полигоны графств зоны A и B (`shires.json`, `counties_id.png`) после слияния по `tools/map-baker/config/shires_867.yaml` | **Open Government Licence v3.0** (так в метаданных файла `.xml`: «Office for National Statistics licensed under the Open Government Licence v.3.0»; «Contains both Ordnance Survey and ONS Intellectual Property Rights»; оцифровка границ 1961 г. — группа Солфордского университета, по тем же метаданным). Слитый слой «Administrative Counties (December 1961)» собственного `.xml` не имеет — вероятно, производная автора зеркала от слоя районов; берём из него только состав районов, геометрию — из слоя районов той же лицензии | «Source: Office for National Statistics licensed under the Open Government Licence v.3.0; Contains OS data © Crown copyright and database right» | Разрешено. Репозиторий-зеркало своей лицензии не объявляет — опираемся на лицензию первоисточника (ONS); при сомнении — перекачать с портала ONS Open Geography |
| **Pleiades** (`places.csv`) | `raw.githubusercontent.com/isawnyu/pleiades.datasets/04c547c…/data/gis/places.csv` (`cache/pleiades/`) | Справочно: координаты римских опорных точек дорог в `content/bi-867/map/routes.yaml` (id `pl:` в комментариях; ревизия `map/baker-rev` сверила все 25 — совпадают до 10 м); в пакет сам файл не идёт | CC BY 3.0 | Да (строка выше) | Разрешено (`12` §3.2) |
| Шрифты Alegreya, Alegreya SC, Noto Sans | `docs/design-system/fonts/` | Подписи карты в рендерере `docs/play/map` | SIL OFL 1.1 | `docs/design-system/fonts/OFL-*.txt` | Разрешено |

## Что НЕ использовано (проверено и отложено)

| Набор | Почему не используем сейчас |
|---|---|
| Itiner-e / DARE (римские дороги) | Лицензия не проверена (возможно CC BY-SA — тогда только справочно, `12` §3.2). Трассы дорог оцифрованы нашей группой по опорным точкам — римским поселениям (Pleiades, CC BY) и номерам Маргари (`src.margary1973`), класс трассы B/C |
| Open Domesday | Не скачивался: факты Domesday в `eco.yaml` даны ссылкой на реестр `src.domesday` (класс C для 867 г.) |
| Wikimedia Commons | Картинки в карту не входят (портреты и монеты — другой поток, `14` §7.3) |

## Собственные данные проекта

- `content/bi-867/map/*.yaml` — авторская работа проекта (ai_draft), каждая запись с `claims` и источниками из
  закрытого реестра `content/sources.yaml`.
- Глифы, виньетки, корабли, эмблемы, рамка, роза ветров — рисуются кодом (`docs/play/map/glyphs.js`,
  `renderer.js`) без трассировки чужих карт (`12` §3.4.2 «чистая комната», `14` АК-6). Это **временные** глифы
  прототипа: финальные символы рисуют художники (`08` PM-07).
