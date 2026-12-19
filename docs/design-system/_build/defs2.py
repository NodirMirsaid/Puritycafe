from comps import *

comp("ScreenHeader", "Контейнеры", 110, f'''
<div class="mk-stage mk-binding" style="min-height:0;display:block;padding:0">
 <header class="mk-header"><button class="mk-btn mk-btn--secondary">{I("back","mk-i--20")}К карте</button><h2 class="mk-header__title title" style="margin:0">Держава Уэссекс</h2><button class="mk-btn mk-btn--icon" aria-label="Закрыть">{I("close")}</button></header>
 <div style="padding:12px 16px" class="mk-caption">Шапка 56 px · фон — переплёт · «К карте» слева, «×» справа</div>
</div>''', """# ScreenHeader

Шапка полноэкранного экрана системы (K21): высота `header-h` 56, «‹ К карте» слева, заголовок по центру, «×» справа.

**Потребитель даёт:** заголовок (стиль `title`), обработчики «К карте» и «Закрыть»; под шапкой — `Tabs` и контент.

- Фон — переплёт; глубина экранов от карты — не более 3 (правило навигации `06` §3).
- Системный «Назад» Android = закрыть верхний контейнер.
""")

comp("BottomSheet", "Контейнеры", 300, f'''
<div class="mk-stage mk-binding" style="min-height:0;align-items:flex-end;padding-bottom:0">
 <section class="mk-bottomsheet mk-sheet" style="width:100%">
  <span class="mk-bottomsheet__handle" aria-hidden="true"></span>
  <div class="mk-bottomsheet__head"><h3 class="heading" style="margin:0">Графство Винчестер</h3><span class="mk-caption">Уэссекс · Этельред I</span></div>
  <div class="mk-ornament" style="margin:10px 0"><i></i></div>
  <div class="mk-row" style="gap:24px">
   <span class="mk-currency mk-currency--gold" style="color:var(--ink)"><span class="mk-currency__ico">{I("gold")}</span><span><span class="mk-currency__val">3,4</span> <span class="mk-caption">в месяц</span></span></span>
   <span class="body">Развитие <b class="mk-num">14</b></span><span class="body">Контроль <b class="mk-num">92 %</b></span>
  </div>
  <div class="mk-row" style="margin-top:12px"><button class="mk-btn mk-btn--secondary">Строить</button><button class="mk-btn mk-btn--secondary">Владения</button><button class="mk-btn mk-btn--tertiary">Подробнее</button></div>
 </section>
</div>''', """# BottomSheet

Нижний лист (K20): «пик» / развёрнут / полный, ручка-закладка 36 × 5 вверху, свайп вниз закрывает; на планшете — правая панель 380.

**Потребитель даёт:** заголовок (`heading`), подпись, содержимое листа (L-01 графство, L-02 персонаж, L-03 армия), высоту по классу экрана (до 60–70 %).

- Фон — пергамент, тень `shadow-sheet`; разделы — орнаментальный разделитель `mk-ornament`.
- Лист не ставит паузу; карта под ним остаётся живой.
""")

comp("Breakdown", "Контейнеры", 330, f'''
<div class="mk-stage mk-binding" style="min-height:0">
 <div class="mk-breakdown mk-sheet" role="dialog" aria-label="Разбор: доход">
  <h4 class="heading" style="margin:0">Доход в месяц</h4>
  <p class="mk-breakdown__def">Золото, поступающее в казну державы ежемесячно.</p>
  <ul class="mk-breakdown__rows">
   <li><span>Подати удела (4 графства)</span><span class="mk-num mk-good">+8,4</span></li>
   <li><span>Подати вассалов</span><span class="mk-num mk-good">+5,1</span></li>
   <li><span>Содержание дружины</span><span class="mk-num mk-bad">−2,6</span></li>
   <li><span><span class="mk-term">Предел удела</span> превышен</span><span class="mk-num mk-bad">−1,8</span></li>
   <li><span>Ещё 3 мелких</span><span class="mk-num mk-good">+0,4</span></li>
  </ul>
  <div class="mk-breakdown__total"><span>Итого</span><span class="mk-num">+9,5</span></div>
 </div>
 <div class="mk-breakdown mk-sheet" style="width:260px;margin-top:40px">
  <div class="mk-row" style="gap:4px"><button class="mk-btn mk-btn--tertiary" style="min-height:32px;padding:0">{I("back","mk-i--16")}Назад</button></div>
  <h4 class="heading" style="margin:2px 0 0">Предел удела</h4>
  <p class="mk-breakdown__def">Сколько графств правитель держит лично без штрафа: 3 + Хозяйство/10, не более 8.</p>
 </div>
</div>''', """# Breakdown

Карточка-разбор числа (K23): долгое нажатие на любое число, иконку или термин открывает её над пальцем.

**Потребитель даёт:** термин-заголовок, одну строку определения, до 5 строк причин с числами (`mk-good` / `mk-bad`), строку «Ещё N мелких», итог.

- Термины внутри — ссылки `mk-term`; тап открывает **вторую карточку поверх** со «‹ Назад». Глубина стека — не больше 2.
- Знак числа дублирован треугольником ▲/▼ из `mk-good::before` / `mk-bad::before` — цвет не единственный признак; в режиме протанопии «хорошо/плохо» становятся лазурью и охрой.
- Не ставит паузу, закрывается тапом вне или свайпом вниз.
""")

ev = f'''
<div class="mk-stage mk-binding mk-stage--center" style="min-height:0">
 <article class="mk-event is-urgent" aria-label="Весть">
  <div class="mk-event__art">
   <span class="mk-event__mark">{I("emblem-tiding")}</span>
   <div class="mk-event__figures">{portrait("Æ", "king", "", "--realm-wessex", candle=1)}{portrait("B", "king", "", "--realm-mercia")}</div>
   <div class="mk-event__plate"><span class="mk-event__chain">Цепочка «Великая армия» · глава 2 из 4</span><h3 class="event-title" style="margin:2px 0 0">Датчане в Ноттингеме</h3></div>
  </div>
  <div class="mk-event__body mk-sheet" style="position:relative">
   <p class="mk-event__text"><span class="mk-dropcap">В</span>еликая армия, взявшая Йорк в день Всех Святых, ушла на юг и засела в Ноттингеме. Бургред Мерсийский, муж твоей сестры Этельсвиты, просит тебя и брата Альфреда прийти на помощь.</p>
   <div class="mk-event__note"><span class="mk-chronicle-seal" aria-label="Печать Летописи">{I("seal")}</span><span>Исторический факт: Англосаксонская хроника, 868 · класс A</span></div>
   <button class="mk-option"><span>Выступить к Ноттингему с ополчением</span><span class="mk-consequences"><span class="mk-good">{I("prestige")}+50</span><span class="mk-bad">{I("gold")}−40</span><span class="mk-chance">успех ≈ 55 %</span></span></button>
   <button class="mk-option is-against"><span>Ждать: Уэссекс не воюет за Мерсию</span><span class="mk-consequences"><span class="mk-bad">{I("candle-discord")}Разлад +20</span><span class="mk-bad">{I("target-character")}Бургред −25</span></span></button>
   <button class="mk-option" disabled><span>{I("lock","mk-i--16")} Выкупить мир у датчан</span><span class="mk-chance">Нужно 300 золота (есть 112)</span></button>
  </div>
 </article>
</div>'''
comp("EventCard", "События", 470, ev, """# EventCard

Карточка события — «Весть» (S-15): иллюстрация слева 55 %, текст и 2–4 варианта справа 45 %, карта мира под затемнением `scrim`.

**Потребитель даёт:** иллюстрацию (60–80 сцен-фонов), до 3 портретов участников, заголовок (`event-title` на подложке ≥ 70 %), текст ≤ 300 знаков с буквицей `mk-dropcap`, варианты `mk-option` с рядом последствий, для исторических — печать «Летопись» и сноску с классом достоверности.

- **Варианты:** высота ≥ 56, во всю ширину колонки, в нижних 60 % экрана. Последствия — иконка + знак + число (`mk-consequences`), вероятностные — «≈ 55 %», против нрава — свеча Разлада. Недоступный вариант показан с замком и причиной.
- **Состояния:** обычное; срочное `is-urgent` (кайма киноварь); историческое (печать «Л» + сноска: источник и класс A/B/C); цепочка («глава 2 из 4»).
- **Историчность:** текст исторических Вестей пишется только по источнику из `content/sources.yaml`; вымышленные события и люди запрещены (`12`).
- В портрете телефона — одна колонка: иллюстрация 30 % сверху.
""", width=820)

comp("MomentFrame", "События", 470, f'''
<div class="mk-stage mk-binding mk-stage--center" style="min-height:0">
 <section class="mk-moment mk-binding">
  <span class="mk-moment__corner tl"></span><span class="mk-moment__corner tr"></span><span class="mk-moment__corner bl"></span><span class="mk-moment__corner br"></span>
  <div class="mk-moment__kicker">ПЕРЕЛОМ · 23 АПРЕЛЯ 871</div>
  <h2 class="mk-moment__title">Корона переходит к Альфреду</h2>
  <div class="mk-moment__cast">{portrait("Æ", "king", "l", "--realm-wessex", dead=True)}<span class="mk-moment__arrow">❯</span>{portrait("A", "king", "l", "--realm-wessex")}</div>
  <p class="mk-moment__text">Этельред умер после Пасхи, вскоре после битвы при Мертоне. По уговору братьев корона перешла не к его малолетним сыновьям, а к Альфреду.</p>
  <button class="mk-btn mk-btn--primary">{I("seal","mk-btn__seal")}Принять корону</button>
 </section>
</div>''', """# MomentFrame

Рамка «Великого момента» (K48): Перелом, коронация, итог войны, конец кампании — полноэкранная торжественная сцена.

**Потребитель даёт:** «кикер» (тип и дата капителью), заголовок `display`, участников (портреты L; ушедший — `is-dead`, сепия), 1–2 строки повествования, одну главную кнопку.

- Рамка: двойная — латунная нить и золотая рамка 3 px с угловыми накладками и киноварными ромбами.
- Движение `duration-moment` (1,2–2,5 с, прерывается тапом): свеча гаснет, портрет уходит в сепию. При «Уменьшить движение» — статичная миниатюра.
- Только для настоящих поворотов судьбы — частота не выше 1 в 10–15 минут игры, иначе величие обесценивается.
""", width=800)
