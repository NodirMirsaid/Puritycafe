import json, os, sys
# Пишет tokens.json и tokens.css в docs/design-system (или в $MK_DS_OUT).
OUT = os.environ.get('MK_DS_OUT') or os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'))
THEMES = [{"id": "base", "name": "Базовая"}, {"id": "contrast", "name": "Высокий контраст"},
          {"id": "deutan", "name": "Протанопия · дейтеранопия"}, {"id": "tritan", "name": "Тританопия"}]
C = []
def c(name, base, usage, **over):
    v = {"base": base}; v.update(over); C.append({"name": name, "value": v if over else base, "usage": usage})

# Переплёт и лист
c("bg-binding", "#2B2118", "bg.binding «Тёмный орех»: фон полноэкранных экранов, HUD, главного меню. Текст на нём — ink-light.", contrast="#1A130D")
c("bg-binding-alt", "#3A2D22", "bg.binding.alt «Морёный дуб»: панели и полосы HUD на переплёте.", contrast="#271D15")
c("bg-sheet", "#EFE3C8", "bg.sheet «Пергамент»: фон карточек, листов, событий. Текст на нём — ink.", contrast="#F6EEDC")
c("bg-sheet-alt", "#E2D2AE", "bg.sheet.alt «Тёмный пергамент»: вторичные блоки на листе, строки-«зебра».", contrast="#ECE0C4")
c("scrim", "rgba(20, 15, 10, 0.5)", "Затемнение карты под модальной карточкой события (50 %). В высоком контрасте полупрозрачность почти снята.", contrast="rgba(12, 9, 6, 0.88)")
# Чернила
c("ink", "#1E1A16", "ink «Чернила»: основной и повествовательный текст на bg-sheet (13,6:1) и bg-sheet-alt (11,6:1).", contrast="#0E0B08")
c("ink-muted", "#5A4E40", "ink.muted «Выцветшие чернила»: вторичный текст на bg-sheet (6,4:1) и bg-sheet-alt (5,4:1). Спецификация `06` §13.2 обещала ≥ 7:1 — фактически 6,35:1; для повествования используйте ink.", contrast="#3A3128")
c("ink-light", "#F4EBD8", "ink.light «Светлые чернила»: текст на bg-binding (13,3:1) и bg-binding-alt (11,2:1).", contrast="#FFFDF7")
c("ink-light-muted", "#CDBFA3", "Добавлено: вторичный текст на bg-binding (8,7:1) и bg-binding-alt (7,3:1) — даты, подписи HUD.", contrast="#EDE3CC")
c("ink-link", "#2A5785", "ink.link «Лазурные чернила»: ссылки-термины на bg-sheet (5,9:1); всегда с точечным подчёркиванием.", contrast="#173F66")
# Металлы
c("metal-gold", "#C99A3B", "metal.gold «Сусальное золото»: рамки ранга, выбранное, Великие моменты; как текст — только на bg-binding (6,1:1).", contrast="#E0B456")
c("metal-brass", "#9C7B45", "metal.brass «Латунь»: контуры и разделители на переплёте, кайма вторичной кнопки (4,0:1 к bg-binding).", contrast="#C9A86A")
c("metal-silver", "#A9A9A2", "metal.silver «Серебро»: регентство, второстепенные рамки, Молва «Примечательное».")
c("metal-bronze", "#A0693A", "Добавлено: бронзовый кант Молвы «Обыденное» (`09` B.11).")
# Смысловые акценты (заливки)
c("accent-primary", "#B4332A", "accent.primary «Киноварь»: главная кнопка-«печать» (одна на экран), срочность, угроза. Текст на ней — on-primary (5,6:1).", contrast="#9E2219")
c("on-primary", "#FBF4E4", "Текст и иконки на accent-primary и card-tiding.")
c("accent-positive", "#3F7A4A", "accent.positive «Малахит»: заливки роста, союзника; всегда с ▲ или ✔. Как текст на листе — positive-ink.")
c("accent-info", "#2F5D8A", "accent.info «Лазурь»: информация, вера; значок ⓘ. Текст на bg-sheet 5,4:1.", tritan="#2E5B3C")
c("accent-warning", "#C7862E", "accent.warning «Охра»: заливка «Важно» со значком ⚠; текст на заливке — ink. Как текст на листе — warning-ink.", tritan="#E08A72")
c("accent-intrigue", "#6B3A6B", "accent.intrigue «Пурпур»: интриги, тайны, Крамола; значок маски. Текст на bg-sheet 6,8:1.")
c("state-disabled", "#8A8478", "state.disabled «Серый камень»: заливка и кайма недоступного; всегда с замком и причиной. Текст — disabled-ink.")
# Текстовые тона (добавлены: исходные заливки не проходят 4,5:1 как текст)
c("positive-ink", "#2E6038", "Добавлено: «рост/хорошо» текстом на bg-sheet (5,8:1) и bg-sheet-alt (4,9:1).", contrast="#1F4A28")
c("warning-ink", "#7A4D10", "Добавлено: «важно» текстом на bg-sheet (5,7:1) и bg-sheet-alt (4,9:1).", contrast="#5C3A0A", tritan="#9E2F22")
c("disabled-ink", "#655E53", "Добавлено: причина недоступности текстом на bg-sheet (5,0:1).", contrast="#4A443B")
c("primary-on-binding", "#E0644F", "Добавлено: киноварь как текст и знаки на bg-binding (4,6:1) — отрицательный доход в HUD.", contrast="#FF8C78")
c("positive-on-binding", "#7FB98A", "Добавлено: малахит как текст на bg-binding (6,9:1) — рост в HUD.", contrast="#A6DDB0")
c("info-on-binding", "#8FB4DC", "Добавлено: лазурь как текст на bg-binding (7,3:1).", contrast="#B9D5F2", tritan="#8CC79C")
c("warning-on-binding", "#E3A64F", "Добавлено: охра как текст на bg-binding (7,4:1).", contrast="#F5C57A", tritan="#EE8A78")
c("intrigue-on-binding", "#C79AC7", "Добавлено: пурпур как текст на bg-binding (6,7:1).", contrast="#E2C2E2")
# Смысл «хорошо/плохо» — подменяется в режимах цветового зрения (`06` §10.2)
c("good", "{positive-ink}", "«Хорошо/рост» текстом и знаком на листе. Всегда с ▲ или ✔. В режиме протанопии/дейтеранопии — лазурь.", deutan="{accent-info}")
c("bad", "{accent-primary}", "«Плохо/падение» текстом и знаком на листе (4,8:1). Всегда с ▼ или ✘. В режиме протанопии/дейтеранопии — тёмная охра.", deutan="{warning-ink}")
c("good-on-binding", "{positive-on-binding}", "«Хорошо/рост» на переплёте (HUD).", deutan="{info-on-binding}")
c("bad-on-binding", "{primary-on-binding}", "«Плохо/падение» на переплёте (HUD).", deutan="{warning-on-binding}")
c("focus-ring", "#E0B456", "Кольцо фокуса (диктор, контроллер): 2 px сплошное, 2 px отступ; ≥ 3:1 к bg-binding (8,1:1) — на листе используйте focus-ring-sheet.", contrast="#FFD36B")
c("focus-ring-sheet", "#1F4F86", "Кольцо фокуса на bg-sheet (6,5:1).", contrast="#0B2E57")
# Типы карт (`09` B.3): эмблема = форма + цвет + буква
c("card-tiding", "{accent-primary}", "Карта «Весть»: восковая печать, буква «В». Текст на ней — on-primary.")
c("card-deed", "{accent-warning}", "Карта «Деяние»: дубовый лист, буква «Д». Знак на ней — ink.")
c("card-plot", "#2C4A3A", "Карта «Козни»: полумаска, буква «К», тёмная зелень. Знак — ink-light (8,3:1).")
c("card-council", "{accent-info}", "Карта «Совет»: ключ, буква «С». Знак — ink-light.")
c("card-martial", "#4A4D50", "Карта «Ратный приём»: щит, буква «Р», железо с киноварной каймой. Знак — ink-light.")
c("card-people", "#6E5134", "Карта «Люди»: овальный медальон, буква «Л», умбра. Знак — ink-light.")
c("card-legacy", "{metal-gold}", "Карта «Наследие»: родовой щит, буква «Н». Знак — ink.")
c("card-omen", "#1F2B48", "Карта «Знамение»: хвостатая звезда, буква «З», ночная синь. Знак — ink-light.")
# Молва (`09` B.11): рамка + подпись + узор рамки
c("rarity-common", "{metal-bronze}", "Молва «Обыденное»: бронзовый кант 2 px, рамка без узора.")
c("rarity-notable", "{metal-silver}", "Молва «Примечательное»: серебряная рамка 3 px с точечным узором.")
c("rarity-glorious", "{metal-gold}", "Молва «Славное»: золотая рамка 3 px с киноварной внутренней нитью.")
c("rarity-unique", "#5B1F45", "Молва «Единственное в мире»: порфира с золотой нитью; карта в одном экземпляре.")
# Геральдика (`06` §15): 5 эмалей + 2 металла, «металл на эмали»
c("her-or", "#D8A93F", "Геральдический металл «золото». Только металл на эмали и наоборот.")
c("her-argent", "#EEE8DA", "Геральдический металл «серебро».")
c("her-gules", "#B42E28", "Геральдическая эмаль «червлень».")
c("her-azure", "#2B5A97", "Геральдическая эмаль «лазурь».")
c("her-vert", "#2F7543", "Геральдическая эмаль «зелень».")
c("her-sable", "#1E1A16", "Геральдическая эмаль «чернь».")
c("her-purpure", "#6B356D", "Геральдическая эмаль «пурпур».")
# Карта мира: образцы державных цветов (генерируются, ≈ 64 оттенка)
c("map-sea", "#BCC3B4", "Море на гравюрной карте: выцветшая зелень-серость, штриховка волн тушью.")
c("map-land", "#E6D7B5", "Неосвоенная суша и ничейные земли.")
c("realm-wessex", "#B9614A", "Образец державного цвета (Уэссекс): пергаментная гамма, насыщенность 35–60 %.")
c("realm-mercia", "#6F8F5E", "Образец державного цвета (Мерсия).")
c("realm-northumbria", "#5F7FA0", "Образец державного цвета (Нортумбрия).")
c("realm-alba", "#8E6C9E", "Образец державного цвета (Пикты/Альба).")
c("realm-east-anglia", "#B48A45", "Образец державного цвета (Восточная Англия).")

# Рукопись: пигменты (README «Рукопись: буквицы, гравюры, орнамент»). Только орнамент, буквицы и гравюры:
# смысла не несут, поэтому в deutan/tritan не подменяются; как текст допустимы только rubric и engraving-ink.
c("pigment-gold-light", "#F2D88A", "Сусальное золото, блик полировки (агатовый лощитель): верхний край, искра блеска, «проволока» перегородок на тёмном фоне (9,9:1 к pigment-murex).")
c("pigment-gold", "#D2A33E", "Сусальное золото, основной тон: тело буквицы, рамки, наконечники. На пергаменте — только с контуром ink или pigment-gold-shadow (к bg-sheet 1,8:1).")
c("pigment-gold-shadow", "#8A6220", "Сусальное золото в тени: нижний и правый край, тиснение, контур золота на пергаменте (4,3:1 к bg-sheet).", contrast="#6E4C14")
c("pigment-lapis", "#25479A", "Ультрамарин (лазурит): фон романских и византийских буквиц, плащи на гравюре-раскраске; золото на нём 3,7:1, блик золота 6,1:1.")
c("pigment-woad", "#3B5277", "Индиго (вайда): синий островных и северных буквиц — у островных писцов не было ультрамарина.")
c("pigment-vermilion", "#CF3B25", "Киноварь пигментная: рубрики-заливки, ячейки перегородчатой эмали, ягоды аканфа. Как текст не годится (3,8:1) — для текста rubric.")
c("pigment-minium", "#DD6B35", "Сурик (свинцовый): контурные точки островных буквиц, тело северного ленточного зверя.")
c("pigment-verdigris", "#2E866D", "Ярь-медянка: листья аканфа, плетёнка, ячейки эмали.")
c("pigment-orpiment", "#E6B42C", "Аурипигмент: «золото без золота» островных рукописей — заливка полостей буквы, глаза зверей.")
c("pigment-folium", "#7A3A76", "Фолиум (пурпур из лакмусника): плетёнка и листья; в «винчестерском» стиле — розово-лиловые прожилки.")
c("pigment-murex", "#4A1A3E", "Порфира (пурпурный пергамент): фон византийских буквиц и заставок; золото на нём 6,0:1.")
c("pigment-lime-white", "#F7F0E0", "Свинцовые белила / известь: жемчужные точки-тройки, блики на эмали, прожилки листьев на тёмном фоне.")
c("pigment-vellum-shade", "#D8C29A", "Потемневший край пергамента: тонирование полей, вытертые углы, подложка северной «доски».")
c("pigment-ink-sepia", "#4A3221", "Железо-галловые чернила, выцветшие в бурое: штрих гравюр, контур раскраски (9,3:1 к bg-sheet).", contrast="#33221A")
c("pigment-iron-gall", "#2B1D14", "Густые железо-галловые чернила оттиска: чернь ксилографских плит assets/Engravings (12,8:1 к bg-sheet). В SVG вписаны значением — в <img> переменные страницы не действуют.")
c("rubric", "#A3281D", "Рубрика: красный текст — капитель первого слова после буквицы, заголовки-рубрики, даты Летописи (5,7:1 к bg-sheet, 4,9:1 к bg-sheet-alt).", contrast="#861E15")
c("engraving-ink", "{pigment-ink-sepia}", "Единственный цвет линий гравюры; подписи под гравюрой (9,3:1 к bg-sheet).")
# Палитры стилей буквиц: line — контур, body — тело буквы, ground — фон рамки/поля, fill/fill-alt — орнамент, accent — точки, жемчуг, искры
for st, roles, note in [
  ("insular", dict(line="{ink}", body="{pigment-orpiment}", ground="{bg-sheet}", fill="{pigment-verdigris}", fill_alt="{pigment-folium}", accent="{pigment-minium}"), "Островной стиль (ирландцы, Альба, Нортумбрия, валлийцы)"),
  ("wessex", dict(line="{pigment-ink-sepia}", body="{pigment-gold}", ground="{bg-sheet}", fill="{pigment-verdigris}", fill_alt="{pigment-folium}", accent="{pigment-lapis}"), "Уэссекс-Винчестер (Уэссекс, Мерсия, англы)"),
  ("norse", dict(line="{ink}", body="{pigment-minium}", ground="{pigment-vellum-shade}", fill="{pigment-woad}", fill_alt="{pigment-verdigris}", accent="{pigment-gold}"), "Северный звериный стиль (даны, норвежцы, норвежско-гэлы)"),
  ("romanesque", dict(line="{ink}", body="{pigment-gold}", ground="{pigment-lapis}", fill="{pigment-verdigris}", fill_alt="{pigment-vermilion}", accent="{pigment-lime-white}"), "Каролингско-романский позолоченный (франки, нормандцы, Италия)"),
  ("byzantine", dict(line="{pigment-gold-light}", body="{pigment-gold}", ground="{pigment-murex}", fill="{pigment-lapis}", fill_alt="{pigment-vermilion}", accent="{pigment-lime-white}"), "Византийский (ромеи, Русь)")]:
    for r, v in roles.items():
        c(f"illum-{st}-{r.replace('_', '-')}", v, f"{note}: роль «{r.replace('_', '-')}».")

TYPE = {
 "fonts": [
  {"family": "Alegreya SC", "file": "fonts/AlegreyaSC-Regular.woff2", "weight": "400", "style": "normal"},
  {"family": "Alegreya SC", "file": "fonts/AlegreyaSC-Medium.woff2", "weight": "500", "style": "normal"},
  {"family": "Alegreya SC", "file": "fonts/AlegreyaSC-Bold.woff2", "weight": "700", "style": "normal"},
  {"family": "Alegreya", "file": "fonts/Alegreya-Variable.woff2", "weight": "400 900", "style": "normal"},
  {"family": "Alegreya", "file": "fonts/Alegreya-Italic-Variable.woff2", "weight": "400 900", "style": "italic"},
  {"family": "Noto Sans", "file": "fonts/NotoSans-Variable.woff2", "weight": "400 700", "style": "normal", "features": "\"tnum\" 1"},
 ],
 "families": {"display": "\"Alegreya SC\", \"PT Serif\", Georgia, serif",
              "narrative": "Alegreya, \"PT Serif\", Georgia, serif",
              "ui": "\"Noto Sans\", \"PT Sans\", system-ui, sans-serif"},
 "groups": [
  {"name": "Заголовки", "family": "display", "note": "Alegreya SC — капитель. Только заголовки и подписи карты; КАПС в тексте длиннее 3 слов запрещён.", "styles": [
    {"name": "display", "fontSize": "28px", "lineHeight": "34px", "fontWeight": 700, "letterSpacing": "0.02em", "sample": "Коронация в Вестминстере", "usage": "type.display: Великие моменты (Перелом, итог войны), главное меню."},
    {"name": "title", "fontSize": "22px", "lineHeight": "28px", "fontWeight": 500, "sample": "Альфред, сын Этельвульфа", "usage": "type.title: заголовки экранов, имя на карточке персонажа."},
    {"name": "event-title", "fontSize": "20px", "lineHeight": "26px", "fontWeight": 700, "sample": "Великая армия у Йорка", "usage": "Заголовок карточки события поверх иллюстрации (S-15)."},
    {"name": "heading", "fontSize": "18px", "lineHeight": "24px", "fontWeight": 500, "sample": "Дума и советники", "usage": "type.heading: заголовки секций и событий."},
    {"name": "card-title", "fontSize": "15px", "lineHeight": "18px", "fontWeight": 700, "letterSpacing": "0.01em", "sample": "Щедрый дар", "usage": "Название карты (≤ 22 знаков RU)."},
    {"name": "map-realm", "fontSize": "32px", "lineHeight": "36px", "fontWeight": 500, "letterSpacing": "0.15em", "sample": "Уэссекс", "usage": "type.map.realm: подписи держав, 14–48 px по зуму, разрядка +15 %, изгиб по форме."},
    {"name": "map-county", "fontSize": "12px", "lineHeight": "14px", "fontWeight": 500, "letterSpacing": "0.04em", "sample": "Винчестер", "usage": "type.map.county: подписи графств, 10–14 px по зуму, с ореолом 2 px цвета фона."}]},
  {"name": "Повествование", "family": "narrative", "note": "Alegreya — текст событий, Летописи, описаний. Курсив только для коротких цитат.", "styles": [
    {"name": "dropcap", "fontSize": "52px", "lineHeight": "44px", "fontWeight": 800, "sample": "В", "usage": "Буквица (K47): первая буква текста события и Летописи, metal-gold или accent-primary. Финальные буквицы — собственная отрисовка."},
    {"name": "narrative", "fontSize": "15px", "lineHeight": "22px", "fontWeight": 400, "sample": "Зимой 866 года войско датчан вошло в Йорк, и нортумбрийцы, занятые распрей, не встретили его.", "usage": "type.narrative: текст событий, Летописи; 45–75 знаков в строке."},
    {"name": "quote", "fontSize": "15px", "lineHeight": "22px", "fontWeight": 400, "fontStyle": "italic", "sample": "«…и было то в год 867-й от Рождества»", "usage": "Цитата источника в исторической сноске; не длиннее 2 строк."}]},
  {"name": "Интерфейс", "family": "ui", "note": "Noto Sans с табличными цифрами — интерфейс, числа, мелкие подписи. Вес не ниже 400 для текста < 14 px.", "styles": [
    {"name": "body", "fontSize": "14px", "lineHeight": "20px", "fontWeight": 400, "sample": "Ополчение соберётся за 14 дней.", "usage": "type.body: текст интерфейса, строки списков."},
    {"name": "label", "fontSize": "13px", "lineHeight": "16px", "fontWeight": 500, "sample": "Созвать знамёна", "usage": "type.label: кнопки, вкладки, подписи."},
    {"name": "number", "fontSize": "14px", "lineHeight": "16px", "fontWeight": 600, "sample": "1 240  +12,4", "usage": "type.number: валюты, навыки, таблицы; табличные цифры, тысячи — узкий неразрывный пробел."},
    {"name": "caption", "fontSize": "11px", "lineHeight": "14px", "fontWeight": 400, "sample": "12 марта 1067", "usage": "type.caption: вторичные подписи, даты в списках. Минимум — меньше нельзя."}]}]}

SPACING = [("space-1", "4px", "space.1: внутри составных элементов."), ("space-2", "8px", "space.2: минимальный зазор между целями касания; желоб сетки телефона."),
           ("space-3", "12px", "space.3: внутренние отступы карточек на телефоне."), ("space-4", "16px", "space.4: поля экрана на телефоне; отступ от нижней кромки для жестов системы."),
           ("space-6", "24px", "space.6: поля экрана на планшете, разрыв между секциями."), ("space-8", "32px", "space.8: крупные разрывы, отступ заголовка экрана.")]
RADIUS = [("radius-sm", "4px", "Чипы, значки, поля."), ("radius-md", "8px", "Кнопки, плитки Свитков."), ("radius-lg", "12px", "Листы, карточки, карты руки."),
          ("radius-medallion", "50%", "Добавлено: эмалевые медальоны черт, валют, печатей — всегда круг.")]
SIZE = [("target-min", "44px", "Минимальная цель касания (48 dp на Android) — никогда меньше."), ("control-h", "48px", "Высота кнопки, Пояса, режимов карты."),
        ("control-primary-h", "56px", "Высота главной кнопки и вариантов события."), ("hud-bar-h", "40px", "Верхняя полоса HUD (только чтение)."),
        ("header-h", "56px", "Шапка полноэкранного экрана системы (K21)."), ("scroll-tile", "56px", "Плитка Свитка в ленте."),
        ("hand-card-w", "112px", "Ширина карты в Руке (телефон); высота 1,4 × ширина."), ("tablet-panel-w", "380px", "Правая панель планшета (класс П).")]
BORDER = [("border-hair", "1px", "Волосяная линия разделителей на листе."), ("border-control", "2px", "Кайма вторичной кнопки, кольцо фокуса; в высоком контрасте — у всех кнопок."),
          ("border-frame", "3px", "Рамка ранга портрета и рамка Молвы «Примечательное» и выше.")]
DURATION = [("duration-instant", "80ms", "motion.instant, linear: нажатие (затемнение и сжатие 0,97)."), ("duration-fast", "150ms", "motion.fast, ease-out: чипы, вкладки, тосты; замена всех переходов при «Уменьшить движение»."),
            ("duration-base", "250ms", "motion.base: листы, карточки-разборы."), ("duration-slow", "400ms", "motion.slow, ease-in-out: полноэкранные экраны, центрирование карты."),
            ("duration-moment", "1800ms", "motion.moment (1 200–2 500 мс): Перелом, итог битвы, наследство — прерываемо тапом."),
            ("duration-page-turn", "420ms", "Добавлено (Рукопись): перелистывание страницы при открытии Вести; при «Уменьшить движение» — растворение duration-fast."),
            ("duration-ink-draw", "900ms", "Добавлено (Рукопись): «перо выводит» контур буквицы (stroke-dashoffset); при «Уменьшить движение» — сразу готовая буквица."),
            ("duration-gilding", "1200ms", "Добавлено (Рукопись): однократный блик сусального золота при первом показе; при «Уменьшить движение» — не играется.")]
EASING = [("ease-out", "cubic-bezier(0.2, 0, 0, 1)", "motion.base: появление. Исчезновение — 70 % длительности, ease-in."), ("ease-in", "cubic-bezier(0.4, 0, 1, 1)", "Исчезновение, растворение."),
          ("ease-in-out", "cubic-bezier(0.4, 0, 0.2, 1)", "motion.slow: смена экранов, центрирование карты.")]
SHADOW = [("shadow-card", {"base": "0 1px 0 #1A140F, 0 6px 14px rgba(20, 14, 8, 0.45)", "contrast": "0 0 0 2px #FFFDF7"}, "Добавлено: карта в Руке и плитка Свитка над картой мира."),
          ("shadow-sheet", {"base": "0 -2px 0 #1A140F, 0 -10px 24px rgba(20, 14, 8, 0.4)", "contrast": "0 -2px 0 #FFFDF7"}, "Добавлено: нижний лист над картой."),
          ("shadow-emboss", "inset 0 1px 0 rgba(255, 240, 200, 0.35), inset 0 -2px 0 rgba(40, 10, 6, 0.35)", "Добавлено: тиснение главной кнопки-«печати» и медальонов.")]

fam = lambda rows: {"tokens": [{"name": n, "value": v, "usage": u} for n, v, u in rows]}
tokens = {"name": "Medieval Kingdoms", "version": 1,
  "meta": {"source": "docs/game-spec/06-ux-ui-art.md §2.2, §9.1, §10.2, §13, §15, §19; 09 B.2–B.3, B.11; 00-TZ §8.2 (DS-01…DS-07)"},
  "color": {"themes": THEMES, "tokens": C}, "type": TYPE,
  "spacing": fam(SPACING), "radius": fam(RADIUS), "shadow": fam(SHADOW),
  "size": fam(SIZE), "border": fam(BORDER), "duration": fam(DURATION), "easing": fam(EASING)}
json.dump(tokens, open(f'{OUT}/tokens.json', 'w'), ensure_ascii=False, indent=1)

# tokens.css as compiled
def val(v, th):
    s = v if isinstance(v, str) else v.get(th)
    if s is None: return None
    return f"var(--{s[1:-1]})" if s.startswith('{') else s
L = ["/* Medieval Kingdoms — generated from tokens.json */"]
for f in TYPE["fonts"]:
    feat = f'; font-feature-settings: {f["features"]}' if f.get("features") else ''
    L.append(f'@font-face {{ font-family: "{f["family"]}"; src: url("fonts/{f["file"].split("/")[-1]}") format("woff2"); font-weight: {f["weight"]}; font-style: {f["style"]}; font-display: swap{feat}; }}')
L.append(':root, [data-theme="base"] {')
for t in C: L.append(f'  --{t["name"]}: {val(t["value"], "base")};')
for n, v, u in SHADOW: L.append(f'  --{n}: {val(v, "base")};')
L.append('}')
for th in [t["id"] for t in THEMES[1:]]:
    L.append(f'[data-theme="{th}"] {{')
    for t in C:
        if isinstance(t["value"], dict) and th in t["value"]: L.append(f'  --{t["name"]}: {val(t["value"], th)};')
        elif isinstance(t["value"], dict) and str(t["value"]["base"]).startswith('{'): L.append(f'  --{t["name"]}: {val(t["value"], "base")};')
        elif isinstance(t["value"], str) and t["value"].startswith('{'): L.append(f'  --{t["name"]}: {val(t["value"], "base")};')
    for n, v, u in SHADOW:
        if isinstance(v, dict) and th in v: L.append(f'  --{n}: {v[th]};')
    L.append('}')
L.append(':root {')
for rows in (SPACING, RADIUS, SIZE, BORDER, DURATION, EASING):
    for n, v, u in rows: L.append(f'  --{n}: {v};')
for k, v in TYPE["families"].items(): L.append(f'  --font-{k}: {v};')
L.append('}')
for g in TYPE["groups"]:
    for s in g["styles"]:
        props = [f'font-family: var(--font-{s.get("family", g["family"])})', f'font-size: {s["fontSize"]}', f'line-height: {s["lineHeight"]}', f'font-weight: {s["fontWeight"]}']
        if s.get("letterSpacing"): props.append(f'letter-spacing: {s["letterSpacing"]}')
        if s.get("fontStyle"): props.append(f'font-style: {s["fontStyle"]}')
        L.append(f'.{s["name"]} {{ {"; ".join(props)}; }}')
open(f'{OUT}/tokens.css', 'w').write("\n".join(L) + "\n")
print(len(C), "colors")
