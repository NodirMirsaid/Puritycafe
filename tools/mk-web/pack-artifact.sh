#!/usr/bin/env bash
# Упаковать собранный docs/play в папку для страницы-артефакта (UAT / F&F).
# Использование: tools/mk-web/pack-artifact.sh <out-dir> <env: uat|ff> "<метка>"
# Перед этим: tools/mk-web/build.sh. Сервер артефактов резервирует префикс «_», поэтому _framework → framework;
# корневой index.html — копия play/index.html с <base href="play/">, относительные пути docs/ сохраняются.
set -euo pipefail
OUT=${1:?out dir}; ENV=${2:?env}; LABEL=${3:-$ENV}
ROOT=$(cd "$(dirname "$0")/../.." && pwd); D="$ROOT/docs"
rm -rf "$OUT"; mkdir -p "$OUT"
cp -r "$D/play" "$OUT/play"
( cd "$OUT/play" && rm -f check.js check-court.js check-line.js check-contrast.js check-muster.js check-field.js battle-walk.js dice-demo.html text-budget.json js/menus/fixtures-court.json js/menus/fixtures-realm.json check-music.js check-pace.js check-rp-integ.js playtest.js js/rp/playtest-rp.js js/rp/check-rp.js js/rp/fixtures.json rp.html map/preview.html map/atlas.html .gitignore )
mv "$OUT/play/_framework" "$OUT/play/framework"
sed -i "s#\.\./_framework/#../framework/#" "$OUT/play/js/worker.js"
mkdir -p "$OUT/design-system/components/PortraitGen" "$OUT/design-system/assets/Initials/insular" "$OUT/design-system/assets/Initials/wessex"
cp "$D/design-system/tokens.css" "$OUT/design-system/"
cp "$D"/design-system/components/{bundle.css,mk.js,initial.js} "$OUT/design-system/components/"
cp "$D"/design-system/components/PortraitGen/*.js "$D"/design-system/components/PortraitGen/*.css "$OUT/design-system/components/PortraitGen/"
cp -r "$D/design-system/fonts" "$OUT/design-system/"
cp -r "$D/design-system/assets/Engravings" "$D/design-system/assets/Ornaments" "$OUT/design-system/assets/"
cp -r "$D/design-system/assets/Initials/insular/867" "$OUT/design-system/assets/Initials/insular/"
cp -r "$D/design-system/assets/Initials/wessex/1066" "$OUT/design-system/assets/Initials/wessex/"
mkdir -p "$OUT/prototype-map/data" && cp -r "$D/prototype-map/data/wessex" "$OUT/prototype-map/data/"
printf '{"env":"%s","label":"%s","feedback":true}\n' "$ENV" "$LABEL" > "$OUT/play/data/env.json"
META='<meta name="claude:search" content="Играбельная ранняя сборка исторической стратегии о средневековой династии: партия за Уэссекс с 867 года на живой симуляции в браузере. Ролевой отыгрыш: нравы правителя по источникам, Вести с выбором в нраве или против нрава, мнения двора с причинами, замыслы, Летопись рода. Стройки, набеги данов, битвы и осады на пергаментной карте Британии. Кнопка «Метка» — отметить ошибку или пожелание прямо на экране.">'
python3 - "$OUT" "$META" <<'PY'
import sys; out, meta = sys.argv[1], sys.argv[2]
s = open(out + '/play/index.html').read()
open(out + '/index.html', 'w').write(s.replace('<meta charset="utf-8">', '<meta charset="utf-8">\n<base href="play/">\n' + meta, 1))
open(out + '/play/index.html', 'w').write(s.replace('<meta charset="utf-8">', '<meta charset="utf-8">\n' + meta, 1))
PY
find "$OUT" -name '.*' -type f -delete
echo "packed $(find "$OUT" -type f | wc -l) files → $OUT ($ENV)"
