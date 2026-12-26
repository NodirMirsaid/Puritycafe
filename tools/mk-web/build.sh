#!/usr/bin/env bash
# Сборка играбельного прототипа (17 §9.1): публикует src/MK.Web (WASM), собирает JSON-пакет контента и баланса,
# данные карты и копирует всё в docs/play/. Результат сборки в git не коммитится (см. docs/play/.gitignore).
#
#   tools/mk-web/build.sh [--pack bi-867] [--out docs/play] [--keep-br]
#
# --keep-br  оставить сжатые .br рядом с .wasm (для хостинга, который их отдаёт); по умолчанию — только несжатые.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
PACK="bi-867"
OUT="$ROOT/docs/play"
KEEP_BR=0
while [ $# -gt 0 ]; do
  case "$1" in
    --pack) PACK="$2"; shift 2 ;;
    --out) OUT="$2"; shift 2 ;;
    --keep-br) KEEP_BR=1; shift ;;
    *) echo "unknown argument $1" >&2; exit 2 ;;
  esac
done

PUB="$ROOT/artifacts/mk-web-publish"
# Старые файлы рантайма дают «mono runtime and class libraries are out of sync»: чистим всё перед публикацией.
rm -rf "$ROOT/artifacts/bin/MK.Web" "$ROOT/artifacts/obj/MK.Web" "$ROOT/artifacts/publish/MK.Web" "$PUB" "$OUT/_framework"
dotnet publish "$ROOT/src/MK.Web/MK.Web.csproj" -c Release -o "$PUB" -nologo -v quiet

FW="$PUB/wwwroot/_framework"
[ -d "$FW" ] || { echo "no _framework in $PUB" >&2; exit 1; }
mkdir -p "$OUT/_framework" "$OUT/data"
for f in "$FW"/*; do
  name="$(basename "$f")"
  case "$name" in
    *.gz|*.pdb) continue ;;
    *.br) [ "$KEEP_BR" = 1 ] || continue ;;
  esac
  cp "$f" "$OUT/_framework/"
done

python3 "$ROOT/tools/mk-web/bundle.py" --root "$ROOT" --pack "$PACK" --out "$OUT/data/bundle-$PACK.json"
python3 "$ROOT/tools/mk-web/mapdata.py" --root "$ROOT" --pack "$PACK" --out "$OUT/data/map-$PACK.json"

# Номер сборки для кеша Service Worker (docs/play/sw.js): хеш рантайма, данных и всех скриптов страницы —
# js/ со всеми подкаталогами (js/music/, js/rp/) и map/, иначе правка там не сменит кеш
( cd "$OUT" && cat _framework/blazor.boot.json data/bundle-$PACK.json data/map-$PACK.json $(find js map -name '*.js' | LC_ALL=C sort) css/*.css index.html | sha1sum | cut -c1-12 | xargs -I{} printf '{"v":"%s"}\n' {} > data/version.json )
# окружение по умолчанию — разработка (pack-artifact.sh пишет uat/ff поверх); без файла консоль ругалась 404 на каждом старте
[ -f "$OUT/data/env.json" ] || printf '{"env":"dev","label":"DEV","feedback":true}\n' > "$OUT/data/env.json"

# Дизайн-система, гравюры, портреты и пакет карты не копируются: страница берёт их из соседних каталогов docs/
# (../design-system/, ../prototype-map/data/wessex/), поэтому docs/ нужно отдавать целиком (корень сайта — docs/).
rm -rf "$OUT/ds"

echo "mk-web: $(du -sh "$OUT/_framework" | cut -f1) runtime, $(du -sh "$OUT/data" | cut -f1) data → $OUT"
