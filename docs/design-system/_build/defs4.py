from comps import *

comp("ScrollFeed", "HUD", 330, f'''
<div class="mk-stage mk-binding" style="min-height:0;gap:40px">
 <div class="mk-scrolls">
  <div class="mk-scroll mk-scroll--urgent" aria-label="Требует решения: Весть">{I("seal","mk-i--32")}<span class="mk-scroll__tag">решить</span></div>
  <div class="mk-scroll mk-scroll--urgent">{I("emblem-people","mk-i--32")}<span class="mk-scroll__tag">брак</span></div>
  <div class="mk-scroll mk-scroll--important">{I("war","mk-i--32")}<span class="mk-scroll__tag">битва</span></div>
  <div class="mk-scroll mk-scroll--info">{I("target-county","mk-i--32")}</div>
  <div class="mk-scroll mk-scroll--more">+3</div>
 </div>
 <div class="mk-sheet" style="width:280px;padding:12px 14px;border-radius:8px;border:2px solid var(--accent-primary);box-shadow:var(--shadow-card);align-self:flex-start">
  <div class="label" style="color:var(--accent-primary)">ТРЕБУЕТ РЕШЕНИЯ</div>
  <div class="heading" style="margin:4px 0 2px">Сватовство из Мерсии</div>
  <div class="body" style="color:var(--ink-muted)">Элдормен Этельред Мукел предлагает Альфреду в жёны свою дочь Эалсвит.</div>
  <div class="mk-row" style="margin-top:8px"><button class="mk-btn mk-btn--secondary" style="min-width:0">Открыть</button><button class="mk-btn mk-btn--tertiary">Отложить</button></div>
 </div>
</div>''', """# ScrollFeed

Лента Свитков (K39, `06` §12): плитки 56 × 56 у правой кромки, до 5 на телефоне (К: 3, П: 8), сверх — плашка «+N».

**Потребитель даёт:** Свитки по приоритету, затем по новизне; для каждого — иконку повода, короткий ярлык, приоритет.

| Приоритет | Класс | Кайма | Поведение |
|---|---|---|---|
| Требует решения | `mk-scroll--urgent` | киноварь | автопауза; не исчезает сам; сверху |
| Важно | `mk-scroll--important` | охра | без паузы; живёт 12 игровых месяцев |
| Сведения | `mk-scroll--info` | серый камень | живёт 3 месяца; не более 2 в ленте |

- Тап — карточка-превью 280 × 120 рядом с лентой («Открыть» / «Отложить»), для событий — сразу Весть.
- Свайп вправо — отложить на месяц; свайп влево не используется (конфликт с краем экрана).
- Приоритет передан каймой, ярлыком и позицией — не только цветом.
""")

comp("Clock", "HUD", 170, f'''
<div class="mk-stage mk-binding" style="min-height:0;gap:32px;align-items:flex-start">
 <div class="mk-col" style="align-items:center;gap:4px">
  <div class="mk-clock"><button class="mk-clock__btn mk-clock__btn--pause is-active" aria-label="Пауза">{I("pause")}</button><button class="mk-clock__btn" aria-label="Скорость 1">{I("play","mk-i--20")}</button><button class="mk-clock__btn" aria-label="Скорость 2"><span class="mk-clock__speed">{I("play")}{I("play")}</span></button><button class="mk-clock__btn" aria-label="Скорость 3"><span class="mk-clock__speed">{I("play")}{I("play")}{I("play")}</span></button><button class="mk-clock__btn mk-clock__btn--skip" aria-label="До развилки">{I("skip")}</button></div>
  <span class="mk-caption">Пауза вручную</span>
 </div>
 <div class="mk-col" style="align-items:center;gap:4px">
  <div class="mk-clock"><button class="mk-clock__btn mk-clock__btn--pause is-auto" aria-label="Автопауза">{I("pause")}</button><button class="mk-clock__btn" aria-label="Скорость 1">{I("play","mk-i--20")}</button><button class="mk-clock__btn is-active" aria-label="Скорость 2"><span class="mk-clock__speed">{I("play")}{I("play")}</span></button><button class="mk-clock__btn" aria-label="Скорость 3"><span class="mk-clock__speed">{I("play")}{I("play")}{I("play")}</span></button><button class="mk-clock__btn mk-clock__btn--skip">{I("skip")}</button></div>
  <span class="mk-clock__reason">Автопауза: Весть</span>
 </div>
 <div class="mk-date"><b>12 марта 868</b><span class="mk-caption">весна · сезон 2</span></div>
</div>''', """# Clock

Часы (K49): пауза 56, три скорости по 44, «До развилки» 56 × 48; дата — отдельный элемент `mk-date` по центру верхней полосы.

**Потребитель даёт:** состояние (ручная пауза `is-active` на паузе; автопауза `is-auto` + причина одной строкой `mk-clock__reason`), активную скорость, дату в повествовательной форме «12 марта 868».

- Ручная пауза — сплошной знак ❚❚, автопауза — контурный, с причиной под Часами.
- Долгое нажатие на «▶▶▶» — скорости 4–5; на «До развилки» — «До даты…».
- На паузе дата пульсирует раз в 2 с; при «Уменьшить движение» — нет.
""")

her = "".join(f'<div class="mk-col" style="align-items:center;gap:6px">{a}<span class="mk-caption">{t}</span></div>' for a, t in [
 (arms("gules", "pale", "azure", "mullet", "argent"), "рассечено"), (arms("azure", "bend", "argent"), "перевязь"),
 (arms("or", "cross", "gules"), "крест"), (arms("vert", "chevron", "argent", "roundel", "or", cy=57), "стропило"),
 (arms("purpure", "chief", "or", "lozenges", "gules"), "глава"), (arms("sable", "fess", "or"), "пояс")])
pre = "".join(f'<div class="mk-col" style="align-items:center;gap:6px">{g}<span class="mk-caption">{t}</span></div>' for g, t in [
 (gonfanon("gules", "or"), "стяг Уэссекса*"), (gonfanon("azure", "argent"), "стяг Мерсии*"), (gonfanon("sable", "or"), "знамя дружины")])
tinct = "".join(f'<span class="mk-row" style="gap:6px"><span style="width:18px;height:18px;border-radius:50%;background:var(--her-{k});box-shadow:0 0 0 1px var(--metal-brass)"></span><span class="mk-caption">{t}</span></span>' for k, t in [
 ("or", "золото"), ("argent", "серебро"), ("gules", "червлень"), ("azure", "лазурь"), ("vert", "зелень"), ("sable", "чернь"), ("purpure", "пурпур")])
comp("CoatOfArms", "Геральдика", 400, f'''
<div class="mk-stage mk-binding" style="min-height:0;display:block">
 <div class="mk-caption" style="margin-bottom:8px">1066 и позже — гербы по правилам блазона: 8 делений, до 2 фигур, «металл на эмали»</div>
 <div class="mk-row" style="gap:22px">{her}</div>
 <div class="mk-caption" style="margin:18px 0 8px">867 — до геральдики (она складывается в XII в.): стяги, знамёна и печати эпохи</div>
 <div class="mk-row" style="gap:22px">{pre}</div>
 <div class="mk-row" style="gap:14px;margin-top:18px">{tinct}</div>
</div>''', """# CoatOfArms

Герб (K43, `06` §15): процедурный щит по правилам блазона — поле, деление, до 2 фигур, до 3 тинктур из 5 эмалей и 2 металлов.

**Потребитель даёт:** описание герба (поле, деление, фигура, тинктуры), форму щита по культуре, размер (256 лист титула, 128 списки, 64/32 карта и значки).

- Тинктуры — только токены `her-*`; правило «металл на эмали»: золото и серебро не кладутся на металл, эмаль — на эмаль.
- Деления: рассечение, пересечение, перевязь, столб, пояс, крест, косой крест, стропило, глава.
- **Историчность (DS-06):** геральдика складывается в XII веке. Для 867 и 1066 показываем не гербы, а стяги, знамёна и печати эпохи (`gonfanon`); «условная геральдика» помечается в Книге знаний. *Цвета стягов в превью — условные, не исторические утверждения.
- Фигуры (≈ 120) рисуются монохромно в стиле эмали и тонируются; узнаваемые гербы реальных родов — только там, где они засвидетельствованы.
""")

comp("TitleCrumbs", "Навигация", 110, f'''
<div class="mk-stage mk-sheet" style="min-height:0">
 <nav class="mk-crumbs" aria-label="Иерархия титулов">
  <a href="#">{arms("gules","pale","or",size=18)}Королевство Уэссекс</a><span class="sep">⊃</span>
  <a href="#">{arms("azure","chief","or",size=18)}Элдорменство Гэмпшир</a><span class="sep">⊃</span>
  <a href="#" aria-current="page">{I("target-county","mk-i--20")}Графство Винчестер</a>
 </nav>
</div>''', """# TitleCrumbs

Хлебные крошки титулов (K46): графство ⊂ область ⊂ королевство — путь по иерархии де-юре.

**Потребитель даёт:** цепочку титулов от верхнего к текущему, знак каждого (герб или стяг по эпохе), текущий — `aria-current`.

- Каждый элемент — цель касания ≥ 44; названия — исторические формы эпохи (для 867: «элдорменство», не «герцогство», где это верно для региона).
""")

# --- Map labels ---
VB = (330, 390, 380, 270); SC = 2
P = lambda x, y: ((x - VB[0]) * SC, (y - VB[1]) * SC)
def at(x, y): px, py = P(x, y); return f"left:{px:.0f}px;top:{py:.0f}px"
flag = lambda t1, t2: f'<svg viewBox="0 0 18 22"><path class="{t1}" d="M2 1h15v12l-3 4-3-4-3 4-3-4-3 4Z" style="fill:var(--her-{t1})"/><path d="M2 6h15v3H2Z" style="fill:var(--her-{t2})"/></svg>'
maplab = f'''
<div class="mk-stage mk-binding" style="min-height:0;padding:16px;display:block">
 <div class="mk-map" style="width:760px;height:540px;border-radius:12px;box-shadow:0 0 0 2px var(--metal-brass)">
  {mapsvg(" ".join(map(str, VB)), realms=[(541, 470, 120, "realm-northumbria"), (509, 606, 115, "realm-mercia"), (640, 626, 70, "realm-east-anglia"), (529, 750, 110, "realm-wessex")])}
  <span class="mk-map-realm" style="{at(508, 442)}">Нортумбрия</span>
  <span class="mk-map-realm" style="{at(452, 578)}">Мерсия</span>
  <span class="mk-map-realm" style="{at(628, 598)};font-size:18px">Восточная Англия</span>
  <span class="mk-map-county" style="{at(541, 483)}">Эофорвик (Йорк)</span>
  <span class="mk-map-county" style="{at(509, 606)}">Тамуэрт</span>
  <span class="mk-map-county" style="{at(640, 626)}">Тетфорд</span>
  <span class="mk-siege" style="{at(538, 573)};--p:35%">{I("target-county")}</span>
  <span class="mk-map-county" style="{at(538, 586)}">Снотенгахам</span>
  <span class="mk-marker mk-marker--enemy" style="{at(552, 566)}"><span class="mk-marker__flag">{flag("sable","gules")}Великая армия · 3 000</span><span class="mk-marker__pole"></span></span>
  <span class="mk-marker" style="{at(512, 640)}"><span class="mk-marker__flag">{flag("gules","or")}Этельред и Альфред · 2 400</span><span class="mk-marker__pole"></span></span>
  <span class="mk-marker__route" style="{at(512, 640)};width:122px;transform:rotate(-69deg)"></span>
  <span class="mk-cluster" style="{at(556, 492)}">3</span>
 </div>
 <div class="mk-row" style="gap:22px;margin-top:12px">
  <span class="mk-row" style="gap:6px"><span class="mk-battle" style="position:relative;transform:none">{I("war")}</span><span class="mk-caption">Битва</span></span>
  <span class="mk-row" style="gap:6px"><span class="mk-siege" style="position:relative;transform:none;--p:60%">{I("target-county")}</span><span class="mk-caption">Осада 60 %</span></span>
  <span class="mk-row" style="gap:6px"><span class="mk-cluster" style="position:relative;transform:none">3</span><span class="mk-caption">Кластер армий</span></span>
  <span class="mk-caption">Контур суши — Natural Earth 1:50m (современный), заглушка до карты эпохи</span>
 </div>
</div>'''
comp("MapLabels", "Карта", 640, maplab, """# MapLabels

Метки карты (K50) и подписи: держава — капитель с разрядкой +15 %, графство — с точкой и ореолом 2 px цвета суши, знамя армии, осада, битва, кластер.

**Потребитель даёт:** мировые координаты (проекция карты), названия в форме эпохи (с современной формой в скобках или в разборе), численность армий, прогресс осады `--p`.

- `map-realm`: 14–48 px по зуму, изгибается по форме державы (в движке — текст по кривой); на мелком зуме — только державы.
- `map-county`: 10–14 px, ореол обязателен — подпись читается на любой заливке.
- Знамя: своя армия — золотая кайма, враг — киноварная (`mk-marker--enemy`); маршрут — пунктир.
- Осада — кольцо прогресса; битва — звезда киновари; кластер — число армий.
- **Точность:** береговая линия, реки и границы — по эпохе (`12`, ГИС-ведущий). В превью — современный контур Natural Earth как заглушка. Сюжет превью — осада Ноттингема (868): Великая армия в городе, войско Уэссекса и Мерсии подходит с юга.
""", width=820)

# --- HUD page ---
HVB = (330, 437, 380, 175.6); HS = 844 / 380
HP = lambda x, y: f"left:{(x - HVB[0]) * HS:.0f}px;top:{(y - HVB[1]) * HS:.0f}px"
belt = "".join(f'<div class="mk-belt__btn">{I(i)}{t}{b}</div>' for i, t, b in [
 ("emblem-legacy", "Род", ""), ("prestige", "Держава", '<span class="mk-badge">2</span>'), ("emblem-council", "Дума", '<span class="mk-badge mk-badge--dot"></span>'),
 ("war", "Войско", ""), ("emblem-people", "Двор", ""), ("emblem-plot", "Замыслы", ""), ("menu", "Ещё", "")])
hud = f'''
<div class="mk-stage mk-binding mk-stage--center" style="min-height:0;padding:24px">
 <div class="mk-hud mk-map">
  {mapsvg(" ".join(map(str, HVB)), realms=[(541, 470, 120, "realm-northumbria"), (509, 606, 115, "realm-mercia")])}
  <span class="mk-map-realm" style="{HP(505, 470)};font-size:22px">Нортумбрия</span>
  <span class="mk-map-realm" style="{HP(470, 560)};font-size:22px">Мерсия</span>
  <span class="mk-map-county" style="{HP(541, 483)}">Эофорвик</span>
  <span class="mk-marker mk-marker--enemy" style="{HP(556, 478)}"><span class="mk-marker__flag">{flag("sable","gules")}3 000</span><span class="mk-marker__pole"></span></span>
  <span class="mk-marker" style="{HP(470, 520)}"><span class="mk-marker__flag">{flag("gules","or")}2 400</span><span class="mk-marker__pole"></span></span>
  <div class="mk-hud__top">
   <button class="mk-btn mk-btn--icon" style="position:absolute;left:0;top:-2px" aria-label="Меню">{I("menu","mk-i--20")}</button>
   <span class="mk-currency mk-currency--gold"><span class="mk-currency__ico">{I("gold")}</span><span class="mk-currency__val">1 240</span><span class="mk-currency__delta mk-good">+12</span></span>
   <span class="mk-currency mk-currency--prestige"><span class="mk-currency__ico">{I("prestige")}</span><span class="mk-currency__val">860</span></span>
   <span class="mk-currency mk-currency--piety"><span class="mk-currency__ico">{I("piety")}</span><span class="mk-currency__val">310</span></span>
   <span class="mk-currency mk-currency--renown"><span class="mk-currency__ico">{I("renown")}</span><span class="mk-currency__val">45</span></span>
   <span class="mk-hud__date"><span class="mk-date"><b>12 марта 868</b></span></span>
   <span class="mk-hud__war">{I("war","mk-i--16")}Война <span class="mk-good">34 %</span></span>
  </div>
  <div class="mk-hud__goals mk-sheet"><h4>Цели (2/3)</h4>
   <div class="mk-hud__goal"><span>Снять осаду</span><span class="mk-num" style="font-size:12px">35 %</span></div><div class="mk-meter__bar"><span class="mk-meter__fill" style="--v:35%"></span></div>
   <div class="mk-hud__goal"><span>Брак Альфреда</span><span class="mk-good" style="font:600 12px/15px var(--font-ui)">готово</span></div>
  </div>
  <div class="mk-hud__scrolls mk-scrolls">
   <div class="mk-scroll mk-scroll--urgent">{I("seal","mk-i--32")}</div>
   <div class="mk-scroll mk-scroll--important">{I("war","mk-i--32")}</div>
   <div class="mk-scroll mk-scroll--more">+3</div>
  </div>
  <div class="mk-hud__modes"><button class="mk-btn mk-btn--icon" style="border:1px solid var(--metal-brass);background:var(--bg-binding-alt);color:var(--metal-gold)" aria-label="Режимы карты">{I("map")}</button></div>
  <div class="mk-hud__bottom">
   {portrait("Æ", "king", "", "--realm-wessex", candle=1)}
   <div class="mk-belt">{belt}</div>
   <span class="mk-hud__spacer"></span>
   <div class="mk-clock"><button class="mk-clock__btn mk-clock__btn--pause" aria-label="Пауза">{I("pause")}</button><button class="mk-clock__btn is-active">{I("play","mk-i--20")}</button><button class="mk-clock__btn"><span class="mk-clock__speed">{I("play")}{I("play")}</span></button><button class="mk-clock__btn"><span class="mk-clock__speed">{I("play")}{I("play")}{I("play")}</span></button><button class="mk-clock__btn mk-clock__btn--skip">{I("skip")}</button></div>
  </div>
 </div>
</div>'''
comp("MapHUD", "Экраны", 460, hud, """# MapHUD

Главный экран — карта и HUD (S-05) на телефоне класса Т в ландшафте 844 × 390: всё собрано из компонентов этой системы.

**Состав:** верхняя полоса 40 (меню, 4 валюты, дата по центру, индикатор войны), виджет Целей слева, лента Свитков справа, режимы карты над Часами, внизу — портрет правителя со свечой Разлада, Пояс из 7 разделов и Часы.

- Зоны большого пальца: частые действия — по нижним углам; верх — только чтение.
- Безопасные зоны: 44 px слева и справа под вырез камеры, 12–16 px снизу под жесты системы.
- Класс К (компактный): Пояс 4 + «Ещё», Свитков 3. Класс П (планшет): правая панель 380.
""", width=900, page=True)
