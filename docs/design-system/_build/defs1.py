from comps import *

comp("Button", "Действия", 250, f'''
<div class="mk-stage mk-sheet">
 <div class="mk-col">
  <div class="mk-row">
   <button class="mk-btn mk-btn--primary">{I("seal","mk-btn__seal")}Созвать знамёна</button>
   <button class="mk-btn mk-btn--secondary">Предложить брак</button>
   <button class="mk-btn mk-btn--tertiary">Почему такой шанс</button>
   <button class="mk-btn mk-btn--danger">Отречься</button>
   <button class="mk-btn mk-btn--secondary mk-btn--icon" aria-label="Закрыть">{I("close")}</button>
  </div>
  <div class="mk-row">
   <button class="mk-btn mk-btn--primary is-pressed">{I("seal","mk-btn__seal")}Нажато</button>
   <button class="mk-btn mk-btn--secondary is-focus">Фокус</button>
   <div><button class="mk-btn mk-btn--secondary" disabled>{I("lock","mk-i--20")}Объявить войну</button><span class="mk-btn__reason">Нужно 150 престижа (есть 90)</span></div>
  </div>
 </div>
</div>
<div class="mk-stage mk-binding" style="min-height:0">
 <div class="mk-row">
  <button class="mk-btn mk-btn--primary">{I("seal","mk-btn__seal")}Начать правление</button>
  <button class="mk-btn mk-btn--secondary">Летопись</button>
  <button class="mk-btn mk-btn--tertiary">Подробнее</button>
  <button class="mk-btn mk-btn--danger">Отступить</button>
 </div>
</div>''', """# Button

Кнопка (K01): главная киноварь-«печать», вторичная латунный контур, третичная текстовая, опасная, кнопка-иконка.

**Потребитель даёт:** текст-глагол в повелительном наклонении («Созвать ополчение», не «ОК»), необязательную иконку слева, для недоступной — причину строкой `mk-btn__reason`.

| Вариант | Класс | Высота | Когда |
|---|---|---|---|
| Главная | `mk-btn--primary` + печать `mk-btn__seal` | `control-primary-h` 56 | Одно главное действие экрана — **одна киноварь на экран** |
| Вторичная | `mk-btn--secondary` | `control-h` 48 | Остальные действия |
| Третичная | `mk-btn--tertiary` | 48 | Ссылки «почему», «подробнее» |
| Опасная | `mk-btn--danger` | 48 | Необратимое: отречение, отступление (вместе с K02 удержанием) |
| Иконка | `mk-btn--icon` | 44 × 44 | Закрыть, назад, свернуть; всегда `aria-label` |

**Состояния:** обычное, нажатие (`:active` / `is-pressed`: сжатие 0,97 за `duration-instant`), фокус (кольцо `focus-ring-sheet` на листе, `focus-ring` на переплёте, 2 px + 2 px отступ), недоступно (`disabled`: серый камень + замок + причина — недоступность без объяснения запрещена), загрузка (перо K13 вместо текста).

**Нельзя:** две киноварные кнопки на экране; «ОК» и «Да/Нет» вместо глаголов; кнопка ниже 44 px; стилизация «под старину» в тексте кнопок — язык интерфейса современный и ясный.
""")

comp("HoldButton", "Действия", 120, f'''
<div class="mk-stage mk-sheet mk-stage--center" style="min-height:0">
 <div class="mk-row">
  <button class="mk-btn mk-btn--primary mk-hold"><svg class="mk-hold__ring" viewBox="0 0 30 30" style="--p:0.65"><circle class="track" cx="15" cy="15" r="12"/><circle class="fill" cx="15" cy="15" r="12"/></svg>Удерживайте: присягнуть</button>
  <button class="mk-btn mk-btn--danger mk-hold"><svg class="mk-hold__ring" viewBox="0 0 30 30" style="--p:0.25"><circle class="track" cx="15" cy="15" r="12"/><circle class="fill" cx="15" cy="15" r="12"/></svg>Удерживайте: отступить</button>
 </div>
</div>''', """# HoldButton

Кнопка удержания (K02) для необратимых решений: кольцо заполняется за 0,8 с, отпускание раньше — отмена.

**Потребитель даёт:** долю заполнения `--p` (0…1) из жеста, текст «Удерживайте: <глагол>», обработчики начала, отмены и завершения; тактильный отклик в начале и в конце.

- Основа — `mk-btn--primary` или `mk-btn--danger` плюс `mk-hold` и SVG-кольцо `mk-hold__ring` (track + fill).
- Длительность удержания настраивается (0,5 / 0,8 / 1,2 с) в Настройках; при «Уменьшить движение» кольцо всё равно заполняется — это не анимация, а индикатор.
- Для диктора — обычная кнопка с подтверждением.

**Когда:** варианты событий из списка необратимых, отступление из боя, отречение, казнь. **Не для** повседневных действий.
""")

comp("Chip", "Действия", 96, f'''
<div class="mk-stage mk-sheet" style="min-height:0">
 <div class="mk-row">
  <button class="mk-chip is-selected"><span>Все</span></button>
  <button class="mk-chip"><span>Вассалы</span></button>
  <button class="mk-chip is-selected"><span>Придворные</span></button>
  <button class="mk-chip"><span>{I("prestige","mk-i--16")}Претенденты</span></button>
  <button class="mk-chip"><span>Иноземцы</span></button>
 </div>
</div>''', """# Chip

Чип-фильтр (K03): одиночный или множественный выбор над списками.

**Потребитель даёт:** подпись (1–2 слова), необязательную иконку 16 px, состояние `is-selected`.

- Видимая высота 36 px, зона касания `target-min` 44 px — внешний `button.mk-chip` выше видимой «плашки».
- Выбранный чип: переплёт `bg-binding-alt`, золотая кайма и галочка — выбор виден без цвета.
- Ряд чипов прокручивается по горизонтали; не более 7 в ряду на телефоне.
""")

comp("Tabs", "Навигация", 150, f'''
<div class="mk-stage mk-binding" style="min-height:0;display:block">
 <div class="mk-tabs" role="tablist">
  <button class="mk-tab is-active" role="tab" aria-selected="true">Удел</button>
  <button class="mk-tab" role="tab">Вассалы</button>
  <button class="mk-tab" role="tab">Законы</button>
  <button class="mk-tab" role="tab">Крамола<span class="mk-badge" style="position:static;box-shadow:none">2</span></button>
  <button class="mk-tab" role="tab">Титулы</button>
 </div>
 <div class="mk-sheet" style="margin-top:22px;padding:16px;border-radius:8px">
  <div class="mk-tabs" role="tablist">
   <button class="mk-tab" role="tab">Нрав</button><button class="mk-tab is-active" role="tab" aria-selected="true">Навыки</button><button class="mk-tab" role="tab">Род</button>
  </div>
 </div>
</div>''', """# Tabs

Вкладки (K04) с индикатором-«закладкой»: киноварная ленточка свисает под активной вкладкой, над ней — золотая нить.

**Потребитель даёт:** до 5 вкладок на телефоне (больше — горизонтальная прокрутка), подписи-существительные, необязательный счётчик `mk-badge`.

- Работает на переплёте (`mk-binding`) и на листе (`mk-sheet`) — цвета текста подменяются сами.
- Активность передаётся тремя признаками: цвет текста, золотая нить, закладка — не только цветом.
- `role="tablist"` / `role="tab"` / `aria-selected` обязательны для диктора.
""")

comp("Toggle", "Управление", 150, f'''
<div class="mk-stage mk-sheet" style="min-height:0">
 <div class="mk-col">
  <label class="mk-toggle is-on"><span class="mk-toggle__track"></span><span class="mk-toggle__state">ВКЛ</span>Автопауза на Вестях</label>
  <label class="mk-toggle"><span class="mk-toggle__track"></span><span class="mk-toggle__state">ВЫКЛ</span>Показывать числа</label>
  <label class="mk-toggle is-on is-locked"><span class="mk-toggle__track"></span><span class="mk-toggle__state">{I("lock","mk-i--16")}</span>Историческая точность (режим кампании)</label>
 </div>
</div>''', """# Toggle

Переключатель (K06): ВКЛ/ВЫКЛ для настроек; вариант с замком — неизменяемый в этой кампании.

**Потребитель даёт:** подпись справа, состояние `is-on`, при блокировке `is-locked` и причину в подписи или разборе.

- Трек 51 × 31, зона касания 44; включено — малахит `accent-positive`, выключено — серый камень.
- Состояние продублировано словом ВКЛ/ВЫКЛ (`mk-toggle__state`) — не только положением и цветом.
""")

comp("Banner", "Отклик", 230, f'''
<div class="mk-stage mk-binding" style="min-height:0">
 <div class="mk-col" style="width:100%;max-width:560px">
  <div class="mk-banner mk-banner--info">{I("info")}<div><b>Перемирие с Мерсией до 870 года</b>Нарушение перемирия: −300 престижа и Беззаконие.</div></div>
  <div class="mk-banner mk-banner--warning">{I("warning")}<div><b>Казна иссякнет через 4 месяца</b>Расход превышает доход на 6,2 в месяц. <span class="mk-term">Открыть Свод</span></div></div>
  <div class="mk-banner mk-banner--danger">{I("war")}<div><b>Великая армия идёт на Мерсию</b>Войско датчан в 3 днях пути от Ноттингема.</div></div>
 </div>
</div>''', """# Banner

Баннер (K11) вверху экрана системы: сведения, предупреждение, опасность.

**Потребитель даёт:** иконку (`info`, `warning`, тематическую), заголовок одной строкой, текст «причина + что делать», необязательную ссылку-термин.

- Тон задаётся каймой 2 px и иконкой; фон — всегда лист, текст — `ink` (контраст ≥ 13:1).
- Не более одного баннера на экран; ошибки формулируются как «Нужно 150 ⦿ (есть 90). Доход +12/мес.».
""")

comp("Toast", "Отклик", 110, f'''
<div class="mk-stage mk-binding mk-stage--center" style="min-height:0">
 <div class="mk-col">
  <div class="mk-toast">Указ разослан вассалам<button class="mk-btn mk-btn--tertiary">Отменить</button></div>
  <div class="mk-toast">{I("info","mk-i--20")}Постройка завершена: Винчестер, торг II</div>
 </div>
</div>''', """# Toast

Тост (K10): одна строка внизу по центру над Поясом и Часами, 4 с, «Отменить» или «Информация».

**Потребитель даёт:** текст ≤ 1 строки, необязательное действие «Отменить» (только для обратимого).

- Одновременно не более одного; очередь. Появление `duration-fast`, при «Уменьшить движение» — растворение.
- Не используйте тост для того, что требует решения — это Свиток «Требует решения» или Весть.
""")

comp("Badge", "Отклик", 96, f'''
<div class="mk-stage mk-binding" style="min-height:0">
 <div class="mk-row">
  <div class="mk-belt"><div class="mk-belt__btn">{I("prestige")}Держава<span class="mk-badge">3</span></div><div class="mk-belt__btn">{I("emblem-council")}Дума<span class="mk-badge mk-badge--dot"></span></div><div class="mk-belt__btn">{I("war")}Войско</div></div>
 </div>
</div>''', """# Badge

Значок-счётчик (K12): число или точка на кнопках Пояса и вкладках — «здесь требуется внимание».

**Потребитель даёт:** число (99+ сокращается) или вариант-точку `mk-badge--dot`; родитель — `position: relative`.

- Киноварь с обводкой цвета переплёта; не используйте для украшения — только «свободное место в Думе», «нераспределённое ополчение», «доступно Деяние».
""")

comp("InkLoader", "Отклик", 110, f'''
<div class="mk-stage mk-binding mk-stage--center" style="min-height:0">
 <div class="mk-ink" role="status"><span class="mk-ink__line"><span class="mk-ink__quill">{I("quill")}</span></span>Летописец записывает…</div>
</div>''', """# InkLoader

Индикатор загрузки (K13): перо выводит золотую строку — вместо крутящегося спиннера.

**Потребитель даёт:** короткую подпись в голосе Летописца («Летописец записывает…», «Сверяем грамоты…»).

- При «Уменьшить движение» строка показана целиком, перо стоит в конце — без движения.
- `role="status"` для диктора.
""")
