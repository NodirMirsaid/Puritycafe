from comps import *

cards7 = "".join([
 card("tiding", "common", "Набег с моря", "Даны у устья Темзы. Решите: откупиться или собрать фирд.", "Пульс событий", 0, None, "county", None),
 card("deed", "common", "Щедрый дар", "+25 расположения на 5 лет", "Из нрава: Щедрый", 0, "25", "character", "4"),
 card("plot", "notable", "Тайная переписка", "+1 тайна о цели, скрытно", "Стезя: Интрига 12", 1, "15", "character", "4"),
 card("council", "common", "Сбор податей", "+40 % податей удела на сезон", "Совет: казначей", 1, None, "county", "3"),
 card("martial", "glorious", "Стена щитов", "+30 % обороны в фазе натиска", "Культура: англосаксы", 0, None, "army", "бой"),
 card("people", "notable", "Верный тэн", "Телохранитель: −50 % к покушениям", "Двор: Удаль 16", 0, None, "character", "8"),
 card("legacy", "glorious", "Завет Эгберта", "+10 % престижа и права на Мерсию", "Род Уэссекса", 0, None, "character", None),
 card("omen", "unique", "Хвостатая звезда", "Толкуйте: знамение победы или кары", "Летопись: 1066", 1, None, "character", "2", chron=True),
])
comp("GameCard", "Карты", 560, f'''
<div class="mk-stage mk-binding" style="gap:22px 18px;padding:28px">
 <div class="mk-caption" style="flex-basis:100%">В Руке — компактная сторона (112 px): эмблема и буква типа, цена, название, иллюстрация, цель, срок. Правило и источник — на увеличенной карте.</div>
 {cards7}
 <div style="flex-basis:100%"></div>
 {card("omen", "unique", "Хвостатая звезда", "Комета весны 1066 г. Толкование: +200 престижа победителю ближайшей битвы или Разлад всем королям.", "Летопись: апрель 1066 · класс A", 1, None, "character", "2", lg=True, chron=True)}
 {card("deed", "glorious", "Паломничество в Рим", "Благочестие +150, Разлад −50; правитель в отъезде 6–12 месяцев, регент — супруга.", "Вера: христианин, не на войне", 1, "!50", "character", "6", lg=True)}
 <div class="mk-col" style="align-self:center;gap:18px">
  <div class="mk-row"><span class="mk-card-back" style="--hand-card-w:56px">{I("seal","mk-i--20")}</span><span class="mk-rarity-label">Рубашка карты врага в бою</span></div>
  <div class="mk-col" style="gap:6px">
   <span class="mk-rarity-label">Молва: бронза — Обыденное · серебро — Примечательное</span>
   <span class="mk-rarity-label">золото с киноварью — Славное · порфира — Единственное в мире</span>
   <span class="mk-rarity-label">Цена в киновари с волной — не хватает средств</span>
  </div>
 </div>
</div>''', """# GameCard

Карта (`09` B.2): главный способ действовать на телефоне — 7 типов × 4 уровня Молвы; карты рождаются в мире, **никогда не продаются**.

**Потребитель даёт:** тип (`tiding`, `deed`, `plot`, `council`, `martial`, `people`, `legacy`, `omen`), Молву (`common`, `notable`, `glorious`, `unique`), название ≤ 22 знаков, стоимость в Печатях (0–3) и валюте, цель (`target-county` / `-army` / `-character`), правило ≤ 120 знаков с числами, строку источника («Из нрава: Щедрый», «Совет: казначей», «Летопись: 1066»), срок в сезонах (у Наследия и Регалий нет), иллюстрацию в `mk-card__art` (60 % высоты).

**Тип читается без цвета:** форма эмблемы + буква в углу.

| Тип | Эмблема | Буква | Цвет-токен |
|---|---|---|---|
| Весть | печать | В | `card-tiding` |
| Деяние | дубовый лист | Д | `card-deed` |
| Козни | полумаска | К | `card-plot` |
| Совет | ключ | С | `card-council` |
| Ратный приём | щит, киноварная кайма | Р | `card-martial` |
| Люди | овальный медальон | Л | `card-people` |
| Наследие | родовой щит | Н | `card-legacy` |
| Знамение | хвостатая звезда | З | `card-omen` |

**Молва читается без цвета:** бронзовый кант → серебро с точечной нитью → золото с киноварной нитью → порфира с двойной золотой нитью; и подписью в разборе.

- Размер: `hand-card-w` 112 в Руке — **компактная сторона** без правила и источника (иначе текст был бы мельче минимума 11 px); `mk-card--lg` 220 — увеличенная карта по тапу с правилом (13 px) и строкой источника. Это отступление от `09` B.2.1 («правила на лицевой стороне»): на телефоне правило читается на увеличенной карте.
- Историческая карта несёт печать «ЛЕТОПИСЬ»: тап — сноска с источником и классом A/B/C.
- Состояния: `is-selected` (поднята, золотая кайма), `is-unplayable` (не хватает Печатей или цели), цена `is-short` — киноварь + волнистое подчёркивание.
- Диктор: «Карта. Козни. Тайная переписка. Стоимость: 1 печать, 15 золотых. Цель: персонаж. Срок: 4 сезона».
""", width=1120)

hand = "".join(card(k, r, t, ru, src, se, pr, tg, tm, cls=c, style=f"--i:{i}") for i, (k, r, t, ru, src, se, pr, tg, tm, c) in enumerate([
 ("council", "common", "Сбор податей", "+40 % податей удела", "Совет: казначей", 1, None, "county", "3", ""),
 ("deed", "common", "Пир в столице", "Разлад −30, +10 гостям", "Любой правитель", 1, "20", "character", "4", ""),
 ("people", "notable", "Верный тэн", "Телохранитель", "Двор: Удаль 16", 0, None, "character", "8", "is-selected"),
 ("plot", "notable", "Тайная переписка", "+1 тайна о цели", "Стезя: Интрига", 1, "15", "character", "4", ""),
 ("deed", "common", "Покаяние", "Беззаконие −15", "Беззаконие ≥ 10", 1, None, "character", "4", "is-unplayable"),
], start=-2))
comp("Hand", "Карты", 420, f'''
<div class="mk-stage mk-binding" style="display:block;padding:20px 28px">
 <div class="mk-row" style="justify-content:space-between">
  <div class="mk-col" style="gap:4px"><span class="mk-caption">ПЕЧАТИ СЕЗОНА · весна 868</span><div class="mk-seals" aria-label="Печати: 3 из 4">{I("seal")}{I("seal")}{I("seal")}{I("seal","is-spent")}</div></div>
  <div class="mk-col" style="gap:4px;align-items:flex-end"><span class="mk-caption">РЯД РЕГАЛИЙ · король</span>
   <div class="mk-regalia">
    <div class="mk-regalia__slot">{I("target-army","mk-i--20")}<span>Созвать знамёна</span></div>
    <div class="mk-regalia__slot">{I("war","mk-i--20")}<span>Объявить войну</span></div>
    <div class="mk-regalia__slot">{I("emblem-people","mk-i--20")}<span>Сватовство</span></div>
    <div class="mk-regalia__slot">{I("emblem-plot","mk-i--20")}<span>Замыслить</span></div>
    <div class="mk-regalia__slot">{I("emblem-council","mk-i--20")}<span>Суд господина</span></div>
    <div class="mk-regalia__slot is-temp">{I("prestige","mk-i--20")}<span>Великий совет</span></div>
   </div></div>
 </div>
 <div class="mk-hand" style="margin-top:36px" aria-label="Рука: 5 карт">{hand}</div>
</div>''', """# Hand

Рука, Печати и Ряд Регалий (`09` B.5): нижняя зона экрана карт — веер 5–7 карт, счётчик Печатей сезона, постоянные Регалии.

**Потребитель даёт:** карты Руки (`GameCard` с `--i` — позицией от центра веера, от −3 до +3), число Печатей сезона и потраченных (`is-spent`), ячейки Регалий по рангу: 4 (граф), 5 (герцог), 6 (король и выше), временная 7-я — `is-temp`.

- Печати: 2–5 за сезон, **никогда не продаются**; пустая Печать — пунктирный круг.
- Выбор карты — `is-selected` (поднята); розыгрыш — тап по цели («тап-цель» всегда включён, перетаскивание — необязательно).
- Левша-режим зеркалирует Ряд Регалий.
- При «Уменьшить движение» веер раскрыт без анимации, розыгрыш — без полёта.
- Бюджет: веер из 7 карт и Ряд Регалий ≤ 3 мс CPU на кадр UI.
""", width=900)

comp("Portrait", "Персонажи", 240, f'''
<div class="mk-stage mk-binding" style="min-height:0;gap:34px;align-items:flex-end;padding-top:40px">
 <div class="mk-col" style="align-items:center">{portrait("Æ", "king", "l", "--realm-wessex", candle=1, states=[("target-army","В походе")], arms_svg=gonfanon("gules","or",24))}<span class="mk-caption">L · король, Разлад средний</span></div>
 <div class="mk-col" style="align-items:center">{portrait("B", "king", "", "--realm-mercia", candle=0)}<span class="mk-caption">M · король</span></div>
 <div class="mk-col" style="align-items:center">{portrait("E", "regent", "", "--realm-northumbria", states=[("lock","В плену")])}<span class="mk-caption">M · регент, в плену</span></div>
 <div class="mk-col" style="align-items:center">{portrait("C", "count", "s", "--realm-alba")}<span class="mk-caption">S · граф</span></div>
 <div class="mk-col" style="align-items:center">{portrait("O", "count", "xs", "--realm-northumbria")}<span class="mk-caption">XS</span></div>
 <div class="mk-col" style="align-items:center">{portrait("Æ", "king", "", "--realm-wessex", dead=True)}<span class="mk-caption">умер · сепия</span></div>
</div>''', """# Portrait

Портрет (K30): рамка ранга, фон культуры, значки состояний (до 3), свеча Разлада у правителя, герб или стяг рода.

**Потребитель даёт:** изображение (2D-«кукла» по слоям DS-08; пока не загружено — монограмма в `mk-portrait__mono`), ранг (`king`, `duke`, `count`, `regent`), фон культуры `--_culture`, размер (`xs` 32, `s` 44, по умолчанию 64, `l` 120), состояния, уровень Разлада 0–2, знак рода.

- Рамка ранга: золото — король и герцог (у короля венец), серебро — регент, бронза — граф.
- Умерший — `is-dead`: сепия, без цвета культуры.
- Свеча Разлада — только у правителя игрока; три уровня пламени: светлая, охра, киноварь.
- **Историчность:** портреты рисуются только для реальных людей; облик, неизвестный по источникам, — процедурный, но человек — настоящий. Одежда и регалии — по эпохе и культуре, без анахронизмов.
""")

comp("CharacterRow", "Персонажи", 230, f'''
<div class="mk-stage mk-sheet" style="min-height:0;display:block;padding:12px 16px">
 <div class="mk-charrow">{portrait("Æ","king","s","--realm-wessex")}<div class="mk-charrow__main"><div class="mk-charrow__name">Этельред I</div><div class="mk-charrow__sub">Король Уэссекса · ≈ 20 лет · Ратное дело 12</div></div><div class="mk-charrow__vals"><span class="mk-num mk-good">48</span></div></div>
 <div class="mk-charrow">{portrait("A","count","s","--realm-wessex")}<div class="mk-charrow__main"><div class="mk-charrow__name">Альфред</div><div class="mk-charrow__sub">Брат, наследник · 18 лет · Книга 15</div></div><div class="mk-charrow__vals"><span class="mk-num mk-good">72</span></div></div>
 <div class="mk-charrow">{portrait("B","king","s","--realm-mercia")}<div class="mk-charrow__main"><div class="mk-charrow__name">Бургред</div><div class="mk-charrow__sub">Король Мерсии · зять · союзник</div></div><div class="mk-charrow__vals"><span class="mk-num mk-bad">12</span></div></div>
</div>''', """# CharacterRow

Строка персонажа (K31): портрет S + имя + подпись + 1–3 значения справа — для списков Двора, Думы, вассалов, претендентов.

**Потребитель даёт:** портрет S, имя (`Alegreya SC`), подпись «титул · возраст · ключевой навык» (по-русски — через систему падежей шаблонов), до 3 значений (расположение, сила, стоимость) с треугольником-знаком.

- Высота ≥ 60, вся строка — цель касания; долгое нажатие на значение — разбор.
- Имена — исторические формы эпохи, с вариантами написания в разборе.
""")

comp("TraitMedallion", "Персонажи", 150, f'''
<div class="mk-stage mk-binding" style="min-height:0;gap:26px">
 <div class="mk-col" style="align-items:center"><span class="mk-medal mk-medal--good">{I("emblem-deed")}</span><span class="mk-caption">Щедрый · выгодная</span></div>
 <div class="mk-col" style="align-items:center"><span class="mk-medal mk-medal--good">{I("piety")}</span><span class="mk-caption">Ревностный</span></div>
 <div class="mk-col" style="align-items:center"><span class="mk-medal mk-medal--bad">{I("war")}</span><span class="mk-caption">Гневливый · вредная</span></div>
 <div class="mk-col" style="align-items:center"><span class="mk-medal mk-medal--neutral">{I("emblem-plot")}</span><span class="mk-caption">Скрытный · нейтральная</span></div>
 <div class="mk-col" style="align-items:center"><span class="mk-medal mk-medal--neutral">{I("emblem-council")}</span><span class="mk-caption">Учёный</span></div>
</div>''', """# TraitMedallion

Иконка черты (K33): эмалевый медальон, тип черты передан **формой каймы** и цветом — круг (выгодная, малахит), ромб (вредная, киноварь), зубчатый (нейтральная, серебро).

**Потребитель даёт:** иконку черты (силуэт читается в монохроме на 24 px), тип, подпись под медальоном или в разборе.

- Размеры 32 / 40 / 48; долгое нажатие — разбор (что даёт черта, Глубина нрава).
- В режиме протанопии/дейтеранопии кайма — лазурь и охра, форма не меняется.
""")

comp("Currency", "HUD", 160, f'''
<div class="mk-stage mk-binding" style="min-height:0;gap:6px">
 <span class="mk-currency mk-currency--gold"><span class="mk-currency__ico">{I("gold")}</span><span class="mk-col" style="gap:0"><span class="mk-currency__val">1 240</span><span class="mk-currency__delta mk-good">+12,4</span></span></span>
 <span class="mk-currency mk-currency--prestige"><span class="mk-currency__ico">{I("prestige")}</span><span class="mk-col" style="gap:0"><span class="mk-currency__val">860</span><span class="mk-currency__delta mk-good">+2,1</span></span></span>
 <span class="mk-currency mk-currency--piety"><span class="mk-currency__ico">{I("piety")}</span><span class="mk-col" style="gap:0"><span class="mk-currency__val">310</span><span class="mk-currency__delta mk-good">+0,8</span></span></span>
 <span class="mk-currency mk-currency--renown"><span class="mk-currency__ico">{I("renown")}</span><span class="mk-col" style="gap:0"><span class="mk-currency__val">45</span><span class="mk-currency__delta mk-good">+0,1</span></span></span>
 <span class="mk-currency mk-currency--gold"><span class="mk-currency__ico">{I("gold")}</span><span class="mk-col" style="gap:0"><span class="mk-currency__val mk-bad">−36</span><span class="mk-currency__delta mk-bad">−4,0</span></span></span>
</div>''', """# Currency

Значение-валюта (K34): эмалевый медальон + число + месячная дельта — Золото, Престиж, Благочестие, Слава рода.

**Потребитель даёт:** валюту (`gold`, `prestige`, `piety`, `renown`), значение, дельту в месяц со знаком.

- Числа — табличные цифры Noto Sans, тысячи разделяются узким неразрывным пробелом (RU), большие сокращаются: 12,4 тыс.
- Отрицательный доход — киноварь + ▼; рост — малахит + ▲ и короткая вспышка +N (при «Уменьшить движение» — без полёта).
- Символ веры у Благочестия меняется по вере правителя.
- Тап — Свод (S-18), долгое нажатие — разбор дохода и расхода.
""")

comp("Meter", "HUD", 200, f'''
<div class="mk-stage mk-binding" style="min-height:0">
 <div class="mk-col" style="width:100%;max-width:520px;gap:22px">
  <div class="mk-meter"><div class="mk-row" style="justify-content:space-between"><span class="label">Осада Йорка</span><span class="mk-num">60 %</span></div><div class="mk-meter__bar" style="margin-top:6px"><span class="mk-meter__fill" style="--v:60%"></span></div><div class="mk-meter__legend"><span>≈ 40 дней</span><span>Гарнизон 420</span></div></div>
  <div class="mk-meter mk-warscore"><div class="mk-row" style="justify-content:space-between"><span class="label">Перевес в войне за Нортумбрию</span><span class="mk-num mk-good">+34</span></div>
   <div class="mk-meter__bar" style="margin-top:6px"><span class="mk-warscore__cover" style="left:0;width:50%"></span><span class="mk-warscore__cover" style="left:67%;right:0"></span><span class="mk-warscore__zero"></span><span class="mk-meter__mark" style="left:85%"></span></div>
   <div class="mk-meter__legend"><span>−100</span><span>0</span><span>требование +70 ▸</span><span>+100</span></div></div>
 </div>
</div>''', """# Meter

Полоса прогресса и шкала Перевеса (K35, K36): линейная шкала с порогами и подписями; Перевес — от −100 до +100 с нулём по центру.

**Потребитель даёт:** значение, пороги-отметки (`mk-meter__mark`), подписи легенды, для Перевеса — текущее значение и порог требования.

- Шкала Перевеса закрашивает только участок от нуля до значения: малахит вправо, киноварь влево; ноль — золотая риска.
- Значение всегда продублировано числом со знаком — не только цветом.
""")
