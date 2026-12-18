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

# Дизайн-система (токены, шрифты, компоненты, буквицы) — копия, чтобы docs/play работал как отдельный артефакт.
DS="$ROOT/docs/design-system"
rm -rf "$OUT/ds"
mkdir -p "$OUT/ds/components" "$OUT/ds/assets"
cp "$DS/tokens.css" "$OUT/ds/"
cp -r "$DS/fonts" "$OUT/ds/"
cp "$DS/components/bundle.css" "$DS/components/initial.js" "$DS/components/mk.js" "$OUT/ds/components/"
cp -r "$DS/assets/Initials" "$DS/assets/Engravings" "$DS/assets/Ornaments" "$OUT/ds/assets/"
# Ролевой слой (docs/play/js/rp): PortraitGen — книжные миниатюры персонажей.
mkdir -p "$OUT/ds/components/PortraitGen"
cp "$DS/components/PortraitGen/portrait.js" "$DS/components/PortraitGen/cast-bi867.js" "$OUT/ds/components/PortraitGen/"
[ -f "$DS/components/PortraitGen/portrait-gen.css" ] && cp "$DS/components/PortraitGen/portrait-gen.css" "$OUT/ds/components/PortraitGen/"

echo "mk-web: $(du -sh "$OUT/_framework" | cut -f1) runtime, $(du -sh "$OUT/data" | cut -f1) data → $OUT"
