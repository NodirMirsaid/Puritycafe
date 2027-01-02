# Референс: строительство и развитие (CK3, версия вики 1.21)

Внутренний исследовательский документ для Medieval Kingdoms (кампания Уэссекс 867). Источник: официальная вики сообщества CK3 (ck3.paradoxwikis.com) через MediaWiki API, состояние на версию 1.21 (расширение Silk & Silver, free-экономика). Числа и формулы приведены как факты о референсе для калибровки; в нашей игре будут свои названия, арт, UI и баланс. Тексты пересказаны, цитаты только короткие.

Важная находка: актуальная вики описывает **переработанную экономику патча 1.21**, которая сильно отличается от привычного CK3 «здания в слоты холдинга». Теперь: холдинг -> районы (districts) -> здания внутри районов; «Развитие» (Development) разделено на **Размер поселения** (Settlement Size, 1-10) и **Процветание** (Prosperity, 0-100); контроль и народное мнение стали «базовыми линиями» (baseline), к которым значения дрейфуют; введены торговые товары с потребностями (needs) и производством, 10 типов налогов. Всё это ниже описано подробно, потому что именно эта модель отвечает на претензию заказчика «не видно механик строительства».

Источники (страницы вики): Buildings, Districts (= Duchy buildings), Special districts, Barony (= Holdings, Terrain), County (= Development, Control, Prosperity), Great projects, Innovation (= Innovations), Tribal, Market, Resources, Warfare, Army, Council, Government, Subjects, Titles, Authority laws, Ruler decisions, Holdings modding, Patch 1.21. Ограничения чтения: вики не документирует экранный UI строительства и ИИ-логику выбора построек; эти разделы помечены «вики не описывает» и дополнены выводами для нашей игры.

---

## 1. Модель целиком: как связаны сущности

```
Графство (county) 1..N баронств (barony, 1-7)
   Баронство -> холдинг (замок / город / храм / храмовая цитадель / племенной / кочевой)
      Холдинг -> район-основа (holding district, всегда есть, определяется типом холдинга)
              -> обычные районы (число зависит от Settlement Size)
              -> специальный район (1 слот: чудо, университет, шахта, святыня)
              -> район герцогства (только столица герцогства)
              -> ресурсные районы (только столица графства)
              -> районы Королевской резиденции/торговой фактории/энтрепо (особые слоты)
         Район уровня N -> N слотов зданий (у Villages на 1 больше)
            Здание: 5 уровней (I-V), стоимость и время фиксированы по уровню
```

Ключевые числа:
- Каждый холдинг даёт 1 базовый слот района + дополнительные по Settlement Size.
- Число обычных районов = 1 + половина уровня Settlement Size, округление вверх: ур.0 -> 1; ур.1-2 -> 2; ур.3-4 -> 3; ур.5-6 -> 4; ур.7-8 -> 5; ур.9-10 -> 6. Если размер падает, лишние районы остаются, но неактивны (по порядку расстановки).
- Район уровня N вмещает N зданий; район не может быть улучшен выше уровня района-основы холдинга.
- Обычные и племенные районы можно перетаскивать: порядок определяет, в каком порядке они получают торговые товары (см. раздел 8).
- Строить и улучшать район может владелец графства **и его лорда-сюзерена** (за деньги), но отменить начатое может только владелец графства. Нельзя заменять районы в доменах вассалов.

---

## 2. Холдинги (Holdings)

### 2.1. Типы холдингов

| Холдинг | Требование | Кто может держать | Особенности |
|---|---|---|---|
| Castle | инновация Earthworks | все правления кроме кочевого | основа военных/налоговых «civic» бонусов |
| City | инновация City Planning | республика; все бюрократические правления | городская экономика |
| Temple | City Planning; не Mandala | все при доктрине Lay Clergy; церковное/теократическое при Theocratic | по завершении +1 Fervor и +500 Piety владельцу графства |
| Temple Citadel | City Planning; правление Mandala | все кроме кочевого | то же + крепость |
| Tribe | нельзя построить | племенное и Wanua | |
| Nomadic Settlement / Herder Settlement | нельзя построить / дарится пастуху | кочевое / Herder | без районов |

Правила строительства нового холдинга: стоит 200 золота (или Treasury для бюрократических правлений), строится 5 лет; в графстве должен быть полный набор Castle + City + Temple (и Temple Citadel), недостающие строятся первыми. Новый холдинг создаёт титул баронства, который можно оставить себе или раздать; в графстве вассала титул получает его владелец автоматически. В Сахаре новые холдинги строить нельзя. Племенные правления **вообще не могут строить холдинги** и не используют инновации позже племенной эры.

### 2.2. Конвертация холдингов

- Кочевое/пастушеское поселение в Tribe: 50 золота + 50/100/300 Prestige (та же культура / то же наследие / иначе); после разорения 15 золота + 25 Prestige.
- В Castle/City/Temple/Temple Citadel при небюрократическом правлении: 100 золота (та же культура) или 250 (чужая); 25 после разорения. При бюрократическом: 100-125 / 250-312.5 Treasury в зависимости от уровня authority-закона. Сибирская мерзлота +2000, зато снимает мерзлоту.
- Lieges с правлением, не умеющим держать Tribe/кочевое, могут оплатить конвертацию вассала: получают Legitimacy (и Influence, если правление его использует).
- Переход племя -> феодализм: решения Adopt Feudal Ways (500 Prestige; нужны: организованная вера, минимум два из «размер реалма >=12 / титул королевства+ / >=6 вассалов-графов+», 70% инноваций племенной эры, столица от Village, Absolute Tribal Authority, статус Distinguished, и т.д.) или «через лорда-сюзерена» (250 Prestige) при феодальном/клановом сюзерене. Для решений Adopt Feudal/Clan Ways нужно открыть 9 гражданских/военных племенных инноваций. Обратно: Embrace Tribalism (150 Prestige), если столица каждого графства - Tribe.

### 2.3. Размер поселения (Settlement Size)

Settlement Size - «урбанизация» холдинга, 11 уровней (0-10). Дрейфует к **Baseline** со скоростью 0.2/мес (без модификаторов Baseline = 150). Новый достигнутый уровень временно даёт +50 к Baseline на год. Размер виден на карте.

| Уровень | Размер | Food Supply нужен | Слотов районов | Urban tax/мес | Время стройки (районы/здания) | Рост размера | Control baseline | Popular opinion baseline | Plague resist | Цена продажи |
|---|---|---|---|---|---|---|---|---|---|---|
| Insignificant | 0 | 0 | 0 доп. | 0 | +50% / +100% | без штрафа | 0 | 0 | 0 | |
| Hamlet | 100 | 50 | 1 | 0 | +50% / +100% | -5% | 0 | 0 | 0 | |
| Village | 200 | 100 | 1 | 0.1 | +45% / +90% | -10% | -5 | -2 | -2 | |
| Town | 300 | 150 | 2 | 0.2 | +40% / +80% | -15% | -15 | -6 | -4 | |
| Large Town | 400 | 250 | 2 | 0.3 | +32% / +65% | -20% | -20 | -9 | -6 | +2% |
| City | 500 | 350 | 3 | 0.4 | +25% / +50% | -25% | -25 | -12 | -8 | +4% |
| Major City | 600 | 450 | 3 | 0.5 | +22% / +45% | -30% | -35 | -15 | -10 | +6% |
| Great City | 700 | 600 | 4 | 0.6 | +17% / +35% | -35% | -45 | -18 | -12 | +9% |
| Metropolis | 800 | 750 | 4 | 0.7 | +10% / +20% | -40% | -60 | -21 | -14 | +12% |
| Grand Metropolis | 900 | 900 | 5 | 0.8 | +5% / +10% | -45% | -70 | -23 | -16 | +15% |
| World City | 1000 | 1100 | 5 | 1.0 | 0 | -50% | -85 | -25 | -20 | +20% |

Что это даёт дизайну: чем крупнее город, тем он богаче (urban tax, районы, levy), но тем **хуже контролируется и недовольнее**, больше болеет чумой, и нуждается в еде. Малые сёла: легко держать, но мало слотов и мало денег. Это классический «рост против порядка».

**Food Supply**: каждый холдинг требует еды, растущей с размером (50 при размере 1 -> 1100 при размере 10). Еда создаётся удовлетворением потребностей района-основы в Cereals и Meats. Дефицит снижает Settlement Size Baseline на величину нехватки и Popular Opinion Baseline на 0.1 за каждую недостающую единицу. Какие именно товары нужны, зависит от наследия культуры и доктрины Dietary Restrictions. Источники Food Supply: терраса +10/+20, фермерские земли +20, здания (Cookshops, Home Grange, Soup Kitchen, Terrace Gardens, Kitchens и др.).

### 2.4. Столицы

- **Столица графства**: Settlement Size Baseline +30 (+10 если прибрежная), +1 Fort Level; холдинг нельзя уничтожить; только в столице графства можно строить Стены (Walls) и Военный район (Military) и ресурсные районы. Смена столицы возможна, если владелец держит другое баронство в графстве.
- **Столица герцогства**: дополнительный слот под район герцогства; при смене столицы район удаляется.
- **Столица реалма**: +1 Civic tax/мес; независимый правитель: +30 Settlement Size Baseline и +20% levy; герцог+ вассал +30/+10%; перенос столицы раз за жизнь (кроме де-юре столицы), не во время войны.
- **Столица рынка**: фиксируется на старте, не меняется.

### 2.5. Прибрежные, террейн

Террейн баронства определяет модификаторы армии, графства и производства. Основное:

| Террейн | Скорость армии | Защита | Размер | Supply | Prosperity | Бонус производства | Provisions | Danger |
|---|---|---|---|---|---|---|---|---|
| Plains | 100% | - | +30 | - | - | Flax, Grain +25% | 50 | +10 |
| Farmlands | 100% | - | +40 | +50% | +20% | Cereals, Flax +50% | 25 | 0 |
| Floodplains | 100% | - | +40 | +35% | +20% | Cereals, Cotton +25% | 25 | +25 |
| Forest | 80% | +3 | +10 | -10% | - | Carpentries +50%, Furs, Honey +25% | 50 | +30 |
| Hills | 80% | +5 | +20 | -10% | -10% | Stone +25%, Wine +10% | 50 | +30 |
| Mountains | 50% | +12 | +10 | -50% | -25% | Stone +50%, Wool +25% | 150 | +45 |
| Wetlands | 70% | +5 | +20 | -25% | -25% | Fish, Rice +25% | 80 | +45 |
| Taiga | 80% | +4 | 0 | -20% | -5% | Carpentries, Furs +50% | 100 | +40 |
| Desert / Oasis / Steppe / Jungle / Drylands / Terraced Hills | см. вики | | | | | | | |

Если баронство получает бонус к производству товара, его **цена покупки** падает на 0.1% на местном рынке; штраф к производству поднимает цену продажи на 0.1%.

**Зима**: все баронства вне нижней трети карты страдают с середины октября до начала марта; тяжесть растёт к зиме и зависит от широты/гор. Mild: -2 supply, -10% provisions; Normal: -5, -20%; Harsh: -10, -40%, -20% fatal casualties, +5 defender advantage. Для нашей карты Уэссекса это готовая модель сезонных эффектов.

**Чума**: у баронства есть Infection Rate; максимальная ставка уменьшается на Plague Resistance графства (пороги 10/50/80 снижают шанс распространения на 25/50/75%). Чаще вспыхивает в крупных поселениях, с районами Port, Market, Guild и в городах. Тяжёлая чума (Bubonic) даёт -50..-150 Settlement Size Baseline, -3..-8 Prosperity/мес, до -25 Popular Opinion Baseline, -50% налогов. После конца чумы 5 лет бонус роста и 50 лет четырёхкратная устойчивость.

---

## 3. Районы (Districts)

### 3.1. Район-основа (holding district)

Строится вместе с холдингом. Улучшение 5 лет.
- Ур.1: 200 золота/Treasury.
- Ур.2: 150 (культура должна достичь Early Medieval эры).
- Ур.3: 200 (High Medieval).
- Ур.4: 250 (Late Medieval).
- Исключение: Tribe - 90 золота + 175 Prestige, требует инновацию Plenary Assemblies.

Эффекты района-основы (по уровням 1/2/3/4, суммарно):

| Холдинг | Налог | Levies | Garrison | Fort Level | Прочее |
|---|---|---|---|---|---|
| Castle | Civic 0.1/0.2/0.3/0.4 | 125/225/325/425 | 150/450/750/1050 | +1/+4/+8/+13 | Stationed MAA control +2..+5; MAA damage/toughness +5..12.5%; siege effectiveness +10..25%; supply limit +5..20%; danger -5..-20; garrison reinforcement +4..10% |
| City | Urban 0.35/0.65/0.95/1.25 | 75/125/175/225 | 75/150/225/300 | - | MAA damage +2.5..10% |
| Temple | Religious 0.1/0.2/0.3/0.4 | 55/85/115/145 | 75/150/225/300 | - | +5..12.5% siege effectiveness |
| Temple Citadel | Religious 0.1..0.4 | 125/225/325/425 | 150/225/375/525 | +1/+4/+6/+8 | |
| Tribe | Tribal 0.05/0.15 (только 2 ур.) | 175/275 | 250/500 | +1/+2 | MAA control +5; county fertility +35% |

Для Castle: Fort Level растёт нелинейно (1 -> 4 -> 8 -> 13): замок - единственный холдинг, чья крепость растёт «по-настоящему».

### 3.2. Обычные (common) районы

Строятся в Castle, City, Temple, Temple Citadel. Число ограничено Settlement Size (см. 1). Район нельзя заменить районом, который он открывает.

| Район | Ур.1 | Ур.4 | Требуется (инновация по уровням) | Условие |
|---|---|---|---|---|
| Villages | +5% Agricultural/Hinterland/Mining taxes | +20% | II Communal Government, III Advanced Mills, IV Agronomy | поддерживает на 1 здание больше уровня |
| Religious Community | -10 Settlement Size Baseline, +0.15 Piety/мес | -40, +0.6 | Monasticism / Land Grants / Agronomy | нужен Villages |
| Manor Houses | +5% Agricultural, +200 Supply Limit, -10 Size | +20%, +800, -40 | Manorialism ... Land Grants, Agronomy | нужен Villages |
| Forts | -10 Size Baseline, +1 Fort Level, +5 Control Baseline, +40 Levies | -40, +4 Fort, +10 Control, +85 Levies | Earthworks / Stone Forts / Hoardings / Machicolations | графство на границе реалма |
| Walls | +10 Size, +1 Fort, +2 Defender Advantage, +10 Control Baseline, +40 Levies, +75 Garrison; меняет вид стен | +50 Size, +4 Fort, +6 Advantage, +30 Control, +85 Levies, +300 Garrison | Earthworks / Battlements / Hoardings / Machicolations | столица графства |
| Military | +10 Size, MAA damage/toughness +2.5% | +30, +10% | Barracks / Household Soldiers / Men-at-Arms / Standing Armies | столица графства |
| Mandala | +10 Size, +0.2 Religious tax, +1 Fort | +80, +0.8, +4 | Royal Prerogative / Divine Right / Exotic Regalia | правление Mandala, Temple Citadel, столица графства |

Замечание: Forts и Walls - это ответ на «нападения»: чем сильнее стены, тем дольше осада (см. раздел 10).

### 3.3. Городские (urban) районы

Housing должен быть построен первым (откроет остальные). Только City и столицы графств. Цены/время: ур.1 50 золота/6 мес; ур.2 100/8; ур.3 200/10; ур.4 300/12.

| Район | Эффект ур.1 -> ур.4 | Инновации ур.2/3/4 |
|---|---|---|
| Housing | Size Baseline +50/+100/+110/+120; рост размера +0.1..0.4/мес | Public Works / Urbanization / Bricks |
| Entertainment | Size +10..+80; Popular Opinion baseline +2/+6/+8/+10 | Communal Government / Urbanization / Bricks |
| Guild | Size +10..+80; Artisan tax +0.25/0.5/0.75/1 | Craft Ordinances / Guilds / Bricks |
| Market | Size +20..+60; Commerce tax +0.5/0.75/1/1.25; Prosperity +0.005..0.02 за размер/мес | Coinage / Merchant Law / Promissory Notes |
| Patrician | Size +50..+120; Prosperity +0.0075..0.03 за размер/мес | I,II Communal Government / Urbanization / Renaissance Thought; нужен размер City+ |
| Port | Size +50..+100; Maritime tax +0.25..1; -1 Fort Level, -1 Plague Resistance | Astrolabe / Merchant Law / Pilot Books; столица графства у воды |
| Religious Enclave | Size +50..+100; Piety +0.15..0.6; Plague Resist +2.5..10; Popular Opinion baseline +5..+8 | Monasticism / Vaulting / Bricks; Large Town+ (если не Temple/теократ) |

### 3.4. Королевские районы (только столица реалма королей+)

Цены ур.1-4: 75/150/300/450 золота, 6/8/10/12 мес; Bureaucratic 100/200/400/600.
- **Royal Household**: +30..80 Size, Prestige +0.1..0.4/мес, Civic tax +0.1..0.4 и +5..20% civic tax в графстве; инновации Plenary Assemblies / Royal Prerogative / Heraldry / Noblesse Oblige; правление феодальное/клановое/бюрократическое (бюрократы - только независимые).
- **Bureaucratic**: барония от Town+; Control baseline +10/+15/+30/+35; Vassal Tax Contribution +2.5..15%; Ledger / Magistrates / Merchant Law / Court Officials.

### 3.5. Племенные районы (только Tribe, цены в золоте 50/100/200/300)

- **Feast Halls**: +25..100 Size, Tribal tax +0.1..0.4/мес, Prestige +0.15..0.6/мес (City Planning, Communal Government).
- **War Lodges** (Tribal, не Wanua): Levies +70/+140/+210/+280; MAA damage/toughness +2.5..10% (Barracks, Household Soldiers).
- **Wantilans** (Wanua): Barter Goods +0.25..1/мес, +1..2 Domain Limit и Vassal Limit на ур.3-4 (Plenary Assemblies, Hereditary Rule).

### 3.6. Ресурсные районы (только столица графства; зависят от потенциала графства)

Ур.1-10, цена 15/25/40/60/90/135/200/300/450/675 золота; время 6/9/12/24/36/36/36/36/36/36 мес. Производят золото 0.1..1.0 и товар 60/105/150/195/240/285/330/375/420/465; слотов зданий 1/1/2/2/3/3/4/4/4/4. Ур.3-4 нужен холдинг-район ур.2, 5-6 - ур.3, 7-10 - ур.4.
Инновации по группам:
- Фермерские (Cattle, Cotton, Flax, Fruit, Grain, Hemp, Horse, Millet, Olive, Rice, Sheep, Sugar, Vineyard): Crop Rotation (1-2), Heavy Plow (3-4), Advanced Mills (5-6), Putting-Out System (7-10).
- Минеральные (Mining, Amber, Quarry, Salt): Prospecting (3-4), Advanced Mills (5-6), Deep Mining (7-10).
- Лесные (Apiary, Forestry, Furrier, Ivory): Coppicing, Advanced Mills, Putting-Out System.
- Ремесленные/экзотика (Ceramics, Dye, Incense, Medicinal, Silk, Spice, Tea): Craft Ordinances, Advanced Mills, Putting-Out System.
- Fishing: Astrolabe, Merchant Law, Pilot Books. Vineyard только при доктрине, разрешающей алкоголь.

### 3.7. Районы герцогства

Только владелец герцогского титула (не Tribal/Wanua/Nomadic), один район на герцогство, на столице герцогства; при переносе столицы удаляется. Для республики активен, если графство - столица республики и правитель не ниже герцога. Цена 50/100/200/300, время 6/8/10/12 мес; улучшение требует район-основу того же или большего уровня. Здания отключаются, если владелец графства не держит герцогский титул.

| Район | Эффект ур.1 -> ур.4 | Инновации |
|---|---|---|
| Assay | Civic и Mining tax +2..10%; Control +0.2..0.8/мес | Prospecting, Vaulting, Deep Mining |
| Bailiwick | Agricultural и Hinterland tax +2..10%; +1 Trade Route на ур.3-4 | Magistrates, Scutage, Agronomy |
| Ducal Residence | Prestige +0.1..0.4/мес; Court Grandeur +1..4; Prosperity growth +2.5..10%; Popular Opinion +1..4 | Manorialism, Vaulting, Exotic Regalia |
| Endowment | Religious tax +0.4..1.3/мес и +2..10%; Popular Opinion +2..5 | Monasticism, Vaulting, Bricks |
| Mustering Grounds | Fort Level +1..4; Levy size +5..20%; MAA damage/toughness +2.5..10%; defensive buildings build time -5..-20% | Stone Forts, Castle Baileys, Royal Armory |
| Staple | Artisan/Commerce/Maritime/Urban tax +2..10%; +1 Trade Route на ур.3-4 | Coinage, Banking, Bricks |
| Governance Quarter | (Celestial) Control baseline +5 в графстве и +5..12 в герцогстве | Ledger..Court Officials |

Исторические районы герцогства (например Aurelian Walls, Theodosian Walls) стартуют построенными, имеют 4 слота зданий, не улучшаются и работают, даже если графство держит не владелец герцогства.

### 3.8. Особые слоты

- **Энтрепо (Entrepôt)**: 42 исторических торговых узла (Venezia, Novgorod, Kyiv, Reims, Regensburg и др.), строить нельзя, не занимает обычный слот. Не производит товар; его здания (Aromatic, Mercers', Additive, Fabric, Jewelers') питаются **импортом** по profit-route и перепродают товар. Размер +20/40/60/80; улучшение 600/900/1200 золота за 8/10/12 мес (Coinage, Merchant Law, Promissory Notes). Позволяет перепродажу на большие расстояния.
- **Trade Post**: только патриции республики, в том числе в чужих реалмах; отдельный слот; лимит фактории стартует с 2; неактивна вне дипломатической досягаемости. Здания: Trade Office, Counting House, Treasurer's Office, Recruitment Office, Warehouse, Store Cells, Cellar, Grain Bins, Consulate, Loom Hall, Forge Yard, Gem Exchange, Arsenal, League Treasury и др.; стоимость 50 -> 300-400, **время 3 мес**.
- **Великие районы республики (Great Plaza)**: см. раздел 6.

---

## 4. Здания (Buildings): линейки, уровни, стоимость, эффекты

### 4.1. Общие правила

Стандартная шкала (если не указано иное; здания районов):

| Уровень | Цена (золото или Treasury) | Время |
|---|---|---|
| I | 30 | 6 месяцев |
| II | 60 | 9 месяцев |
| III | 120 | 1 год |
| IV | 240 | 3 года |
| V | 480 | 5 лет |

Прочие шкалы: здания ресурсных районов 15 -> до 675 за уровень X (время 6 мес ... 3 года), здания торговой фактории 50-400 за 3 мес, Legendary 1000-1500 за 6 лет, племенные здания дополнительно имеют вторую цену (в Prestige: 60 ... 300). Здания районов Great Plaza строятся только через «великие проекты».
Модификаторы времени/цены: Settlement Size (см. 2.3: малые поселения строят дольше), Corruption «Guilds» (+25/40/60% цена и время), Carpenters' Guild (-2..-10% цена), Builder's Guild (-5% время и снижение цены фортов/стен/Enclave/Patrician), инновация Cranes (-15% время), steward-задача Increase Prosperity (-0.7% время базово, -1.225% за очко навыка), Civic Ward, великие проекты.
Здание уровня I открывается при достижении нужного уровня района (колонка «Требует», в данных это district_level_requirement); уровни самого здания ограничены уровнем района (район ур.N вмещает N зданий, а здание не может быть выше района).
Эффекты зданий состоят из: (а) **базового эффекта** (налог, левайи, контроль, мнение и т.п.), (б) **потребностей (needs)**: для каждого здания перечислены товары, при удовлетворении которых даётся доп. бонус «за каждые 5/10 единиц товара (до максимума)», (в) **влияния на цены**: здание поднимает цену продажи товаров, которые ему нужны (+0.5%/ур.), и снижает цену покупки произведённых.

Для краткости ниже: «ур.I -> ур.V» показывает диапазон основного эффекта.

### 4.2. Районы холдингов

**Castle (замок)**
| Здание | Требует | Эффект ур.I -> V |
|---|---|---|
| Castle Court | район-основа ур.2 | Civic tax +0.05 -> +0.25; Control growth +0.1 -> +0.5; +0.5 контроля от размещённых MAA |
| Castle Garrison | - | Supply +200 -> +1000; Levies +40 -> +100; Garrison +75 -> +375; Levy size +5%; на ур.V +7.5% урон/стойкость размещённой тяжёлой пехоты и копейщиков |
| Castle Larder | ур.3 | Civic tax +0.05 -> +0.25; MAA maintenance -2%; ур.V +7.5% тяжёлой кавалерии |
| Citadel | - | Civic tax +0.05 -> +0.25; Hostile Raid Time +2% -> +12%; Size baseline +10; рост размера +0.05 |
| Great Hall | - | Popular Opinion monthly change +0.1 -> +0.5 |
| Training Grounds | - | Размещённые MAA урон/стойкость +2.5% -> +12.5%; cavalry maintenance -0.02 |

**City (город)**: Council Hall (ур.3 района; Urban tax +1% -> +5%, Size +10 -> +50), Local Shrine (Popular Opinion +1, monthly +0.1 -> +0.5), Magistrate (ур.2; Urban +0.05 -> 0.25, Control growth +0.1 -> +0.5), Town Market (Commerce +0.05 -> +0.25, Prosperity growth +0.01), Town Watch (Urban +0.05 -> 0.25, Levy size +2% -> +12%, Garrison +75 -> +375, Levy reinforcement +5%).

**Temple / Temple Citadel**: Almshouses (ур.2; Size +10 -> +50, Plague Resistance +1 -> +5), Hostel (Religious tax +0.05 -> +0.25, Travel Danger -4 -> -20), Megalith (нужна вера с тенетом Megalithic Constructions; Piety +0.1 -> +0.5, Prosperity growth +2 -> +10%), Religious Fairs and Festivals (Religious tax +1% -> +5%, Popular Opinion monthly +0.1 -> +0.5), Reliquary (Religious +0.05 -> +0.25, Popular Opinion monthly +0.1 -> +0.5). Temple Citadel: Outer Wall (+1 Fort Level, +1 Defender Holding Advantage, -8 Travel Danger), Shrine (Piety +0.1), Tithe Barns (Religious tax +2.5%), Training Grounds.

### 4.3. Обычные районы

**Border Forts (приграничные форты)** - ключевая линейка «защиты границы» (8 зданий): Watchtowers (Levies +70 -> +350, Hostile Raid Time +2.5% -> +12.5%, лучники +5% -> +25%), Scout Camps (Defender Holding Advantage +1 -> +2, застрельщики +5 -> +25%), Toll Gates (Control baseline +1 -> +5), Militia Musterhouses (Travel Danger -2 -> -10, контроль MAA +1 -> +5, Garrison size +2.5%), Victualizing Depots (ур.2; Levy reinforcement +5 -> +25%, Supply +5 -> +25%), Palisaded Villages (ур.2; Siege Phase Time +2.5 -> +12.5%, копейщики +5 -> +25%), Marcher Garrisons (ур.3; Garrison +75 -> +375, MAA +5 -> +25%), Border Bulwarks (ур.4; Garrison size +2.5 -> +12.5%, Siege Phase Time +2.5 -> +12.5%).

**Walls (стены)** (только столицы графств; 9 зданий): Moats (Defender Holding Advantage +2 -> +6, Siege Phase Time +2% -> +12.5%), Ramparts (+1 -> +5 Fort Level, Garrison +75 -> +375, Hostile Raid Time +10%), City Watch (Garrison size +5 -> +25%, контроль размещённой пехоты +1 -> +5), Outer Walls (+1 -> +5 Fort Level, +75 -> +375 Garrison), Gatehouses (Control baseline +5, Plague Resistance +0.5 -> +2.5, Urban tax +2% -> +10%), Wall Wardens' Office (Garrison size +2.5 -> +12.5%, Siege Phase Time, Supply +100 -> +500; нужда Carpentries -> Stone после инновации Stone Forts), Ceremony Office (Popular Opinion +1 -> +5; контроль кавалерии), Bulwarks (порох: +1 -> +6 Fort Level; контроль handgunners), Borghi (Commerce +0.2 -> +1, Size +20 -> +100).

**Bureaucratic (12 зданий)**: City Archive (Control baseline +5 -> +25), State Mint (Prosperity growth, снижение содержания MAA; только один Mint на холдинг), Postmasters Office (Civic tax +2.5% -> +12.5%), Census Register (Agricultural и Hinterland tax +4 -> +20%, Levy size +2.5 -> +12.5%; нужен район ур.3), College of Arms (Vassal Tax Contribution +2% -> +12.5%, Influence), Printing Press (Court Officials; Civic +0.2 -> +1, Influence, Fascination progress), Court of Law (Civic +4 -> +20%, Control baseline +5 -> +25), Notary Office (Artisan +5 -> +15%, Control +5 -> +25), Diwan al-Zimam (клановое правление; Tax Collector Aptitude +4 -> +20), Administrative Palace (ур.4 района; Governor Efficiency), Family Lineage Archive, Capital Magistracy (бюрократы, столица, независимый).

**Entertainment (10)**: Tavern Street, Cookshops (+5 Food Supply), Public Execution Site (Control baseline +1 -> +5 и Popular Opinion +1 -> +5), Performance Stages, Bathhouses (Plague Resistance), Brothels (Control baseline -2 -> -5), Guild Feast Hall (Parochial vassal opinion), Enclosed Lists (Glory Hound opinion, MAA toughness), Banquet Hall (Stress loss +2 -> +10%, Courtly vassal opinion), Tea House (Tea Culture; нужен только один).

**Guild (14)**: Brewers', Carpet Workshop, Weavers' (Textiles), Carpenters' (стоимость стройки -2 -> -10%), Butchers', Builder's (время стройки -5%, цена фортов/стен -5%), Tanners', Parchment Workshop, Blacksmiths' (MAA +5% урон/стойкость), Bladesmiths of Toledo, Silk Weaver's, Glassmaker's, Goldsmith's, Guild Hall (ур.4; Artisan tax +1.75, Size +50, Prestige +0.5). Artisan tax на здание ~0.15 -> 0.75 или 0.3 -> 1.2/мес.

**Household (11, только столица реалма королей+)**: Great Halls & Kitchens (Feast cost -30%, Civic +0.5, Size +50), Royal Chapel (Popular Opinion +15), Royal Stables (Hunt, cavalry control, Travel speed +10%), Knight's Hall (Knighthood; +3 Knights, Knight Effectiveness +10%), Court Workshops, Royal Wardrobe, Royal Mausoleum (Renown, Legitimacy +10%), Palace Library, Royal Guesthouse, Inner Court, Chapter House (ур.4; рыцари).

**Mandala (8)**: Temple Viharas, Audience Pavilions, Donation Store, Martial Cloisters, Sacred Steles, Temple Treasuries, Dharma Halls, Devaraja Image (Religious tax, Piety, Devotion).

**Manor Houses (8)**: Manor Tower (столица графства; Levies +100, +1..2 Fort Level), Hunting Grounds, Kitchens (Supply +1000 на ур.V), Lord's Chamber, Study (ур.4), Buying Agent's Chamber, Reeves' Office (Levy size +25%), Parlor.

**Market (9)**: Day Market (Commerce +0.5, Prosperity growth), Livestock Market, Fabric Market, Merchant Lodgings, Money Changers, Market Court (Commerce +10%, Popular Opinion +10), Tailors' Shops, Wholesale Market, High Street Market (ур.4; Commerce +1.6).

**Military (17)**: Mustering Grounds (Levies +275, Supply +1000, Levy size +25%, Reinforcement +25%), Militia Camps, Archery Ranges, Light Cavalry Stables, Horse Archer Paddocks (степь), Armorer, Heavy Cavalry Compound, Military Infirmaries, Regimental Fort, Gunsmiths, Elephantry Barracks, Camelry Compound, Jungle Fort, Workers' Camps (осадные), Siegecraft Academies (осадная эффективность +45%), Powder Mills, Surveyor's Hall (Siege Phase Time -12.5%). Каждое «казарменное» здание усиливает **размещённых** (stationed) MAA своего типа: урон/стойкость до +25%, pursuit/screen до +35%.

**Patrician (14)**: Reception Suites, Confectionaries, Wine Cellars, Family Chapels, Fine Tailors (Civic +35%, Size +100), Confraternity Hall, Patrician Audience Halls (византийское), Funerary Complexes (ислам), Garden Calligraphy Houses (Celestial), Garden Complex, Writing Offices, Menageries, Perfume Street, Fortified Compounds (+1 Fort Level).

**Port (7)**: Shipyards, Wharf, Victualing Quarter, Customs House (Maritime +25%), Sailors' Taverns, Foreign Trade Quarter, Maritime Court.

**Religious Community (13)**: Hostelry, Herbal Gardens, Home Grange, Schools, Cemeteries, Infirmary Hall, Walled Compound, Water Canal, Forges & Bloomeries, Spiritual Endowment, Temple Archives (Religious +4 -> +20%), Ribat, Sacred Grove. **Religious Enclave (13)**: Sacristy, Processional Path, Bell Tower, Minaret, Scriptorium, Temple School, Clerical Housing, Soup Kitchen, Hospitals, Relic Chapel, Ecclesiastical Court, Sacred Pool, Sacred Forge. Общий шаблон: Religious tax +0.2 -> +1/мес, Piety +0.01 -> +0.05, Popular Opinion, Plague Resistance.

**Villages (≈17)**: Meadowlands and Pastures, Farming Fields, Communal Plantations, Communal Woodlands, Pit Mines (все дают Agricultural/Hinterland/Mining tax +0.1 -> +0.5, но -10 -> -30/-50 Size Baseline: сельские здания «ограничивают рост города»), Village Market, Village Butcher, Blacksmiths Forge, Communal Mill (Agricultural +4 -> +20%), Roadside Inn, Bailiff's House (Agricultural/Hinterland/Mining +4 -> +20%, Control growth +0.25), Village Granaries, Village Council, Village Hunter, Terrace Gardens (Food Supply +20 -> +100, Prosperity growth +5 -> +25%), Turbary Common, Caravanserai, Castello (+1..3 Fort Level, Control baseline +5..10), Village Weaver.

**Urban housing (≈8)**: Communal Wells (Size +20 -> +100), Burgage Plots, Noble Townhouses, Suburb (Size +20 -> +100, но Control baseline -1 -> -5), Travelers' Inns, Civic Works, Foreigners' Quarter, Cereal Stockpile.

**Ресурсные районы**: каждый товарный район (Grain, Cattle, Iron, Wine, Silk, Salt, Spices, Stone, Sugar, Tea, Wood, Wool, Alum, Amber, Ivory и др.) содержит: первичное производственное здание (например Grain Fields: +60 -> +465 Grain и +1 -> +4 слота зданий), цепочку переработки (Beer Brewery, Grain Distillery, Biscuit Bakery; Butchery, Cheesemaker; Blast Furnace, Weaponsmith и т.п.), вторичные «минор»-здания. Переработка потребляет первичный товар и даёт бонусы цены/налогов. Общие «shared»: Irrigation Network, Qanats & Windcatchers, Reservoirs & Cisterns (Heavy Plow), Coopery, Tanneries, Paper Workshop, Dyehouse, Seasonal Labor Quarters, Cordwainers, Saddlers.

**Племенные здания** (Tribal Economy & Prestige, Tribal Military; цены в золоте и Prestige): Chief's Hall (Tribal tax +2.5 -> +12.5%, контроль MAA +2 -> +10), Hunters' Lodges, Foragers' Storage, Communal Fields, Pastures, Trophy Hall (Prestige +0.1 -> +0.25), Temple Sanctuary, Traders' Meet, Tinkerers' Shops (Supply +200 -> +1000, MAA maintenance -3%); военные: Warrior Households (Levies +75 -> +275), Armed Clans (копейщики +5 -> +25%), Hunter Lodgings (лучники), War Storage (Garrison +150 -> +750, рейд-аттриция -5 -> -25%), Martial Festivals (+1 -> +3 Knight limit), Fortified Holds (+1 -> +5 Fort Level, Defender Advantage +2 -> +10), Weaponsmiths' Forge, Retainers' Hall. **Wanua**: Barter Markets, Idjang Forts, Hall of Elders, Subak Water-Temples, Festival Grounds, Kora-Kora Yards, Chiefly Longhouse, Wantilan Compound, Storehouses.

### 4.4. Баланс и закономерности (важно для дизайна)

1. Линейная лесенка: эффект уровня V ровно в 5 раз больше уровня I; стоимость x2 за уровень (30 -> 480), время растёт ступенями (полгода -> 5 лет). Последние уровни - долгие вложения («построить на века»).
2. Здания часто привязаны к **потребностям**: бонус «за каждые 5 единиц товара» растёт только если район реально получает нужный товар (см. раздел 8). Это связывает постройки с торговлей.
3. Каждый район - это «профиль» (военный, рыночный, религиозный, сельский...) и размер поселения жёстко ограничивает число профилей. Игрок выбирает специализацию, а не просто «строит всё».
4. Контр-баланс: городские районы повышают Settlement Size -> падает Control и Popular Opinion; сельские здания снижают Size Baseline. Расширение города требует «компенсирующих» зданий порядка (Public Execution Site, Gatehouses, Courts).

---

## 5. Специальные районы и чудеса

Special districts занимают отдельный слот баронства, без зданий внутри, многие имеют 3D-модели на карте.

- **Святые районы (Holy districts)**: нужна инновация Public Works и вера, считающая баронство святым местом (или синкретизм). Цена 1000 золота, 6 лет. Дают Religious tax +1/мес, Piety +0.25/мес, Renown +5%, контроль в столице +0.05/мес, специфические бонусы религии (например -15% найм военных орденов, +15% налог с иноверцев). Исторические (Mecca, Samarra, Cologne Cathedral, Hagia Sophia, Saint Peter's Basilica, Mahabodhi и др.): строятся на старте или требуют инноваций (Public Works, Cranes), дают +20..30% Religious tax, Piety до +1/мес, -10..-15% стоимость/время строительства (Samarra, Djenne).
- **Hall of Heroes** (решения Defenders of Dievas/Rod/Ukko): 5 уровней, Levies +105 -> +490, Garrison +75 -> +260, Prowess +1..+3, Knight Effectiveness +5..25%; улучшение 16 мес (225/300/375/450 золота).
- **Университеты** (Prosperity графства >= 30, владелец - герцог+ с уровнем славы Exalted Among Men): +10% Prosperity growth, +0.1 Prosperity/мес, +1 Learning за уровень славы, +10% опыта образа жизни; ~35 исторических баронств (Oxford, Bologna, Cambridge, Paris-регион и др.); строитель получает прозвище The Scholar.
- **Шахты**: 4 уровня, 5 лет на каждый. Цены: Mining Settlement 175.5, Mine 247.5 (Prospecting + холдинг ур.2), Large Mine 360 (Advanced Mills, ур.3), Mining Complex 522 (Deep Mining, ур.4). Generic Copper/Silver/Gold дают Mining tax +0.5/+1/+1.5 и товар +30/+25/+25 за уровень; исторические шахты усиливают местное производство на +25-50% (I) до +70-140% (IV). Новые шахты появляются в 0.013-0.15% случаев при Inspection-активности.
- **Исторические районы**: уникальные (Alamut, Alhambra, Cilician Gates, Aurelian/Theodosian Walls, Great Wall, Toledo, Silk Road hubs, восточноазиатские чудеса). Многие улучшаются (например Alhambra: 2 -> 6 Fort Level, +250 -> +750 Garrison; Alamut до +8 Fort и -50 Danger), требуют инновации (Battlements, Hoardings). Пример эффектов: +2..+8 Fort Level, +100..300% Hostile Raid Time, +5..6 Defender Advantage, +250..1000 Garrison.
- **Decision districts** (создаются решениями): Glass Monument, Parliament (+25% Prosperity growth, +15 Popular Opinion, Prestige +0.75), Hashshashin Castle, Pleasure Dome.
- **Legendary (Legends of the Dead)**: решение Clear Ground for a Legendary Building (баронство - столица графства без особого слота): Shrine, Palace, Statue, Watchtower, Hunting Lodge; 1000-1500 золота + 5-6 лет, требуют завершённой легенды.

Дизайн-вывод: «чудеса» привязаны к конкретным местам карты, уникальны, придают региону идентичность и дают цели для путешествий/завоеваний (особенно сильные оборонительные - аналог наших burh/аббатств).

---

## 6. Великие проекты (Great projects)

Механика коллективной стройки для **независимых правителей**: старт стоит первоначальный взнос (отмена с возвратом пока не оплачен первый вклад); затем обязательные вклады оплачивает правитель или подданные; когда все обязательные оплачены, проект идёт N лет; пока он не на половине, можно платить необязательные вклады. Вассал, чьи титулы покрывают место проекта, платя вклад получает +35 Prestige и +30 Influence (плюс опыт Governor); сюзерен может «попросить» вассала заплатить: вассал, которому проект выгоден, соглашается всегда, иначе нужно убедить (Influence, hook, сильный hook = принуждение). Проект отменяется, если место захвачено другим.

| Проект | Кто/условия | Стоимость | Время | Награды |
|---|---|---|---|---|
| Mass Conversion | дуки+, мир, церковное правление (с DLC) | 500 Piety + 100 Treasury | ~20 лет | все графства герцогства меняют религию; взносы: миссионеры (75 за графство), святилища (-20% время/цена храмов на 20 лет), переселение верующих |
| Grand Cathedral | герцоги+ христиане; цель Temple или столица | Romanesque 333 золота/4.5 года; Gothic 525/20 лет; Flamboyant 788/30 лет | см. слева; множитель 0.5-1.2 | старт: +5-10 Spiritual Fulfillment, +2-3% Prestige/Piety; завершение: 1000-2250 Piety, +5-8% Prestige/Piety gain, +10-15 Same Faith Opinion, +1 Personal Tenet; взносы: Bronze Bells, Vast Quantities of Stone (+0.4 Prosperity в столице 5 лет, -20% время стройки), Master Mason, фрески, витражи и т.д. |
| Develop Communities | Administrative/Celestial/Ritsuryō/Meritocratic | растёт с доходом Treasury | 10 лет | все графства герцогства получают Prosperity, каждый холдинг получает или улучшает случайное здание; 2 обязательных вклада (Send Construction Crew, Provide Engineers, от 250 Treasury / 150 золота) |
| Capital Temple Complex | независимый Mandala | 250 Piety за уровень | 5 лет на уровень | +350 Prestige, +100 Legitimacy, +150 Renown; столица становится Temple Citadel или улучшает район; лимит 2 на де-юре королевство |
| Great Plaza (республики) | глава ассамблеи, закон Republic Title >= герцогство | старт >= 500 Treasury (300 золота) район / 250 здание; взносы >= 250/150 | 5 лет | создаёт/улучшает Great Plaza: City Hall до IV (слоты 1->4) и здания (Communal Loggia, Hall of Statutes, Great Council Chamber, Public Debt Office, Civic Hospital, Public Weigh House, Civic Clock Tower, Civic Ward, League Chapter House, Podestà's Residence, Fountains, Grand Basilica, Patron Saint Sanctuary) |
| Civic Works | республика | >= 500 Treasury | 5 лет | столица графства: +50 Prosperity growth, +40 Popular Opinion, -10% цена и время стройки на 10 лет; 3 обязательных + 5 необязательных (по уровню Civic Ward) вклада: Fund the Watch, Expand the Market, Support Urban Development, Finance Schools, Endow Artisan Guilds |
| Hegemony of China | см. вики | | | серия проектов Hegemon |

Дизайн-вывод: проект-стройка - социальная механика (вассалы платят, получают престиж/влияние), отличный каркас для «строительства бурха/собора всем королевством» в Уэссексе.

---

## 7. Развитие графства: Prosperity, Control, Popular Opinion, Corruption

### 7.1. Prosperity (замена Development)

- Диапазон 0-100. **100 накопленного роста = +1 Prosperity**.
- Эффекты: +150 Supply Limit за 1 пункт; +0.25% налогов за 1 пункт (до +25% при 100; не для Tribal/Wanua/Nomadic/Herder); ускоряет инновации (самый важный фактор прогресса культуры); поднимает цены продажи на рынке (+0.5% за пункт средней Prosperity рынка; ниже 50 цены покупки -0.3% за пункт); на карте видно больше построек вокруг холдингов при высоком Prosperity; повышает штрафы шанса охоты.
- **Распространение**: Prosperity «излучается» от процветающих соседей по сухопутной связи со скоростью 0.1 за разницу уровней (учитывается только лучший сосед).
- **Быстрый рост**: задача стюарда Increase Prosperity in County: +0.1 роста/мес базово +0.175 за очко навыка; при накоплении 100% - +1 Prosperity; «штраф существующего процветания»: -0.9% за пункт, максимум -87.5% при 10, но порог максимального штрафа сдвигается инновациями Public Works (20), Communal Government (35), Urbanization (55), Renaissance Thought (90). Задача также даёт -0.7% время стройки (+1.225% за навык).
- Для племён: нет пассивного роста; задача стюарда даёт -50%, если нет феодального/кланового лиege/вассала/соседа.
- Много зданий дают «Prosperity Growth +0.01 -> +0.05» и «Prosperity за каждую единицу Size ниже максимума».
- Чума и осада снижают Prosperity (осада отнимает 10-25 прогресса).

### 7.2. Control (контроль)

Контроль 0-100 (21 уровень), дрейфует к **Control Baseline** со скоростью 0.1/мес. Baseline формируется: зданиями графства, **размещёнными (stationed) MAA** (каждый тип имеет «control stat»), размером поселения (чем больше, тем ниже), эпохами культуры, Dread, Popular Opinion. Падение: завоевание графства (-20), захват баронства в осаде (-30, до -70 при легенде Pillage), коррупция, стихийные бедствия, грабёж.

| Уровень контроля | Levy size | Prosperity/мес | Налоги холдингов | Прочее |
|---|---|---|---|---|
| 0 (0-4) | -90% | -5 | -90% | Barter -50% |
| 3 (15-19) | -60% | -1 | -60% | |
| 5 (25-29) | -40% | -0.5 | -40% | |
| 7 (35-39) | -20% | | -20% | |
| 10 (50-54) | 0 | 0 | 0 | нейтраль |
| 12 (60-64) | +4% | | | Supply +4%, Reinforcement +5% |
| 16 (80-84) | +10% | | | Supply +12%, Reinforcement +15% |
| 20 (100) | +25% | | | Supply +20%, Reinforcement +25%, +3 Defender Advantage |

Контроль **активно поддерживается**: строить «порядок» (стены, форты, Courts, Toll Gates, Public Execution Site), ставить войска «на гарнизон» (stationed MAA) и назначать советнику Increase Control in County (поднимает контроль к baseline, снимает коррупцию; после достижения baseline -10/-25 контроля).

### 7.3. Popular Opinion (мнение народа)

-100..100 (9 уровней), дрейф к baseline 0.5/мес. Влияют: различие веры (до -30), культуры (до -15), размер поселения (от -2 Village до -25 World City), наступательные войны дольше 6 мес (-0.5), здания (Great Hall, Local Shrine, Entertainment, Religious), Food Supply. Эффекты: от -20% (Hated) до +20% (Beloved) на Civic/Urban налоги; Levy size от -20% до +25%; Control baseline -15..+10; при отрицательном мнении возникают популярные фракции (народные мятежи).

### 7.4. Коррупция (Corruption)

Появляется на 10 лет, если Control < 25 или правитель в долгах >3 мес; также от слабого стюарда (5 лет). Каждый модификатор имеет 3 уровня, снижает Control baseline. Примеры: Smuggling Ring (-30..-50% Supply, -30..-80% Prosperity growth), Banditry, Incompetent Tax Collection (-40..-70% Artisan/Civic/Urban taxes), Deserting Levies (-30..-50% Levy size), Census Collapse, Lack of Sheriffs, Distrust of Courts (Popular Opinion -25..-45), Unsafe Highways, **Uncooperative Guilds (+25/40/60% цена и время стройки)**, Lackluster Administration (-50..-80% Levy reinforcement). Снимаются задачей Increase Control in County.

### 7.5. Рынок и «процветание рынка»

Средняя Prosperity графств герцогства = Market Prosperity: +0.5% к цене продажи за пункт, -0.3% к цене покупки за пункт ниже 50. Тем самым богатство региона масштабирует доходы производителей.

---

## 8. Экономика зданий: товары, потребности, налоги

### 8.1. Десять видов налогов (вместо одного Domain tax)

Agricultural (фермы), Hinterland (лес/охота), Mining (шахты), Religious (храмы, особые здания), Urban (город + Settlement Size), Artisan (гильдии), Maritime (порты/рыба), Commerce (рынки, дороги), Civic (холдинги, правительственные здания), Tribal (племенные здания). Каждый вид имеет собственные модификаторы; навыки правителя усиливают разные виды: Diplomacy - Civic/Maritime; Martial - Tribal/Hinterland; Stewardship - Agricultural/Mining/Artisan; Intrigue - Commerce; Learning - Religious/Urban. Все налоги масштабируются с Settlement Size; Prosperity +25% при 100.

### 8.2. Товары и потребности

20 категорий. **Базовые** (можно распределять между рынками): Alcohol, Base Metals, Beasts of Burden, Carpentries, Cereals, Meats, Precious Metals, Stone. **Продвинутые** (только внутри рынка): Alum, Books, Clothes, Comforts, Dyes, Fabric, Incense, Luxury Consumables, Luxury Items, Medicaments, Precious Stones, Salt. Базовая цена продажи ~0.021-0.16 (Jewelry 0.160, Gold 0.118, Iron 0.075, Textiles 0.100, Grain 0.040, Stone 0.023); цена покупки на 5% ниже.

Рынок = герцогство; все холдинги внутри делят товары. Распределение: профит-маршруты с монополией -> столица рынка -> остальные холдинги графства -> столицы графств по убыванию размера -> распределительные маршруты -> профит-маршруты. Внутри холдинга: район-основа -> ресурсный -> торговая фактория -> энтрепо -> особый -> остальные в порядке расстановки (**порядок районов - тактическая настройка игрока**).

Владелец столицы рынка (market owner) может выдавать монополии и устанавливать пошлину 0-5% (по умолчанию 3%).

Маршруты: распределительные (герцог 1, король 2, император 3, гегемон 4; не приносят золота, закрывают потребности зданий), комиссионные и торговые (профит-маршруты приносят разницу цен; для республики/купцов). Опыт торговли (Expertise 0-100 по категориям): +15 прогресса/мес за маршрут; даёт бонусы каждые 5/10/25 уровней.

Дизайн-вывод: «здание нужно -> товар нужен -> товар производится в соседних районах/регионах -> торговые маршруты». Это глубокая, но сложная для мобильной версии цепочка (см. раздел 13).

### 8.3. Содержание и взаимодействие с армией

- Levies: берутся из **холдинга** (здания + размер), масштабируются контролем (-90%..+25%); стоят 3 золота за 1000 в месяц при поднятии; бесплатны в содержании, нет в гарнизоне.
- Garrison: параметр холдинга (районы, здания, стены), определяет, можно ли начать осаду (армия должна превышать Garrison) и скорость осады.
- Размещённые MAA (stationed): прибавляют Control Baseline, получают бонусы казарм холдинга (урон/стойкость до +25%), снижают maintenance.
- Supply Limit баронства: база 2000, минимум 1000, побережье +25%, +150 за пункт Prosperity, до +20% от контроля, + здания; армия потребляет Supply раз в месяц, если лимит ниже её размера. Нехватка = штрафы Advantage и аттриция 5%/мес.
- Fort Level холдингов: Castle до 13, стены до +5.., Forts до +4, Ribat +1 и т.д.

---

## 9. Поток строительства для игрока (вики не описывает UI; ниже реконструкция из правил)

Вики не содержит скриншотного описания экранов, поэтому последовательность ниже - логический вывод из правил (флаг: `[вывод]`).

1. Карта графства (county view): выбор графства -> отображаются Prosperity, Control, Popular Opinion, Settlement Size, коррупция, Food Supply. `[вывод]`
2. Выбор баронства/холдинга -> экран холдинга с районами (слоты по Settlement Size): иллюстрация (background) по культуре; районы можно **перетаскивать** (порядок распределения товаров); цвет иконки района на карте графства. (Из modding-описания: у района есть background и tint-color.)
3. Слот района -> меню строительства: виден список доступных районов (с причинами недоступности: «нужна инновация X», «нужен район уровня N», «только столица графства»), цена и время с учётом всех модификаторов (подсказки по модификаторам: Settlement Size, коррупция, навык стюарда).
4. Район -> слот здания -> список зданий с стоимостью/временем/эффектом уровня; доступные «следующие уровни» отображаются как улучшение.
5. Подтверждение -> очередь строительства с таймером; **владелец графства и его лорд могут заказать**; отмена только владельцем.
6. По завершении: изменение 3D-модели/иллюстрации по уровню; события/уведомление. При улучшении холдинга-основы временно +50 Settlement Size Baseline на год.
7. Условия недоступности показываются «серо» (в данных: show_disabled / can_construct_showing_failures_only — отображаются причины отказа).

Ограничения: оккупированный холдинг не позволяет строить ни владельцу, ни оккупанту; «разорённый» холдинг теряет уровни.

---

## 10. Фортификации и нападения (связь строительства с боевой моделью)

**Fort Level / Garrison / осада** - прямой результат строительства.

- Осада стартует автоматически, когда не-рейдерская армия останавливается в баронстве с Fort Level, при условии, что число солдат > Garrison. Если армия уходит - прогресс теряется.
- Нужно прогресса осады: **100 + 75 за каждый Fort Level**, умножается на долю текущего гарнизона от максимума.
- Дневной прогресс: 1 + 0.05 за каждые 200 солдат сверх Garrison; осадные MAA добавляют ещё; минимум 0.5/день; штраф при больших фортах без достаточных осадных орудий (таблица: форт 31+ без осадных = 17% прогресса, при полном наборе 70%).
- Состояния обороны: Supplies, Sickness, Walls, каждое по 3 стадии; **событие осады каждые 20 дней** (14 с Military Engineer). Веса: Stalemate 20, Desertion 20 (+5 прогресса), Starvation 15, Disease 15, Breach = 30*тир осадных орудий - 2*Fort Level. Без осадных орудий пролом невозможен: штурм недоступен.
- После пролома штурм: +0.2 дневного прогресса за каждые 100 солдат, ценой потерь (2.5%/день или 1%/день).
- Оккупированное баронство: полосатая заливка на карте; нулевые налоги, левайи, контроль и Prosperity; строить нельзя; Garrison сбрасывается до 25 и восстанавливается; контроль графства -30, Prosperity -10..25 (отменяется перком «A Man's Home»). Баронства без Fort Level не осаждаются, но автоматически оккупируются, когда оккупированы все укреплённые баронства графства.
- Осаждающий несёт 1% аттриции в месяц; осаждённая крепость даёт «штраф преимущества» рядом; добыча переходит к осаждающему, холдинг получает «Recently Looted».
- Здания, ускоряющие оборону: Walls/Forts/Moats/Ramparts/Bulwarks/Palisaded Villages (Siege Phase Time +%), Defender Holding Advantage (+1..+10), Garrison size/reinforcement, Mustering Grounds duchy district (-5..-20% время обороных построек).
- Здания, ускоряющие нападение: Workers' Camps, Siegecraft Academies (+45% siege weapon progress), Surveyor's Hall (-12.5% Siege Phase Time), Powder Mills; осадные MAA открываются инновациями Onager, Mangonels, Trebuchet, Gunpowder.

---

## 11. Сборка в игровой поток: инновации как «древо зданий»

Эпохи культуры определяют максимальный уровень района-основы: Tribal (с 476), Early Medieval (843), High Medieval (1050), Late Medieval (1200). Переход при наличии >=10 инноваций эпохи и минимального года; скорость зависит от средней Prosperity культуры. Стоимость событий/MAA/активностей растёт с эпохой (например MAA maintenance +15/+30/+45%).

**Прогресс инновации**: ежемесячный шанс 5% + Fascination% (+40% если инновация - «культурное распространение» от соседа); каждый успех = +0.3 прогресса + 0.02 за средний уровень Prosperity. Глава культуры выбирает «Fascination» (10% + 1% за навык 1-10 и т.д., макс 45%). Влияет «экспозиция» - число соседей другой культуры, уже знающих инновацию.

Ключевые гражданские инновации (стройка): ранние (Tribal): Crop Rotation, Public Works (Housing II), City Planning (городские холдинги, Feast Halls II), Ledger, Plenary Assemblies, Currency; Early Medieval: Astrolabe (Port II), Coinage (Market II, Staple, Mint), Communal Government (Patrician, Entertainment II), Heavy Plow (фермерские районы 3-4), Manorialism (Manor Houses, Ducal Residence), Monasticism (Religious Community/Enclave II), Magistrates, Stone Forts, Battlements (Walls II), Household Soldiers (Military II); High Medieval: Advanced Mills, Banking, Guilds (Guild III), Land Grants, Merchant Law, Urbanization, Vaulting, Hoardings, Castle Baileys, Men-at-Arms (Military III), Trebuchet; Late Medieval: Agronomy, Bricks (IV-е уровни городских районов), Court Officials, Cranes (-15% время стройки), Pilot Books, Promissory Notes, Putting-Out System, Renaissance Thought, Machicolations, Royal Armory, Standing Armies, Gunpowder.
Региональные/культурные: Longships, Mead Brewing, Carpet Weaving, Elephantry, War Camels и т.д. открывают уникальные здания и MAA региона.

---

## 12. Племя против феодала: что меняется для строителя

| Аспект | Tribal | Feudal / Clan | Заметки |
|---|---|---|---|
| Новые холдинги | нельзя | можно (200 золота, 5 лет) | |
| Инновации | только Tribal-эра (потолок эпохи) | все эпохи | глава культуры с племенным правлением блокирует переход эпохи |
| Валюта | Prestige для MAA и многих построек (содержание MAA -30%) | золото | племенные здания имеют вторую цену в Prestige |
| Районы | Tribe: Feast Halls, War Lodges (Wanua: Wantilans) | общие/городские/королевские | |
| Налоги | -50% от всех, кроме Tribal tax | полные виды налогов | вассалы дают долю по Level of Fame (0% -> до 50% налога и 100% levies, +8/10% за уровень) |
| Prosperity | не растёт пассивно; задача стюарда -50% | растёт | штраф снимается соседом/сюзереном феодала |
| Рейды | можно (+100 Prestige за победу в бою) | ограничено | |
| Supply | племенные баронства дают чужим армиям лишь половину Supply | норма | |
| Конверсия | Adopt Feudal Ways (500 Prestige, условия по размеру, инновациям, организованной вере), через лорда 250; конверсия холдингов 100/250 золота | обратно: Embrace Tribalism 150 | |

---

## 13. ИИ и стоимость: чего вики не говорит

Вики не описывает выбор построек ИИ (в Holdings modding есть только структура данных построек: триггеры can_construct, цена, время). Для дизайна нашей игры достаточно принять: ИИ-правитель выбирает по весам профиля (военный/экономический/религиозный), тратит золото при положительном балансе и держит резерв. Эти веса мы определим сами (открытый вопрос).

---

## 14. Что это значит для мобильной версии

### 14.1. Что оставить из референса (суть, а не копия)

1. **Три уровня: холдинг -> район -> здание** сводит «слотовое строительство» к понятной вложенности. Для мобилки: холдинг -> 3-4 слота-«квартала» -> здание в квартале с 3 уровнями (не 5), чтобы экран не перегружался.
2. **Специализация вместо «построил всё»**: число кварталов зависит от размера поселения. Игрок выбирает профиль (защита, рынок, церковь, ферма).
3. **Fort Level / Garrison / осада как прямой результат стройки** - это и есть «нападения»: сильная защита делает осаду долгой, осадные орудия и подготовка (разведка, припасы) - ответ.
4. **Рост против порядка**: чем больше город, тем ниже контроль и довольство - игроку нужны «здания порядка» (стража, суд, стены, церковь). Это мягкий, интуитивный баланс.
5. **Время стройки как стратегический ресурс**: ранние уровни быстрые (сезон), поздние долгие (годы), большие проекты - коллективные (взносы вассалов).
6. **Эпохи и «инновации» как древо зданий**: новые уровни открываются знаниями и событиями (приход монастырей, burh-реформа Альфреда), а не просто деньгами.
7. **Видимость на карте**: холдинг меняет вид по уровням, Prosperity видно по числу построек вокруг; оккупация - полосатая заливка; зимой серые/заснеженные баронства.
8. **Чудеса/исторические места** как цели и маркеры региона.

### 14.2. Что упростить

- Вместо 10 видов налогов - 3-4 (зерно/ремесло/торговля/церковь + военные люди). Вместо 20 категорий товаров и потребностей - 5-6 товаров (зерно, шерсть, металл, дерево/камень, соль/вино, серебро), показанных иконками, и один простой тип «потребностей»: здание получает бонус, если рядом есть нужный товар. Полная сеть торговых маршрутов - позже (этап «экономика и торговля»).
- Вместо Control + Popular Opinion + Corruption - **одна шкала «Порядок»** графства (со знаком), baseline виден как маркер, плюс 3-4 типа «бед» (бандиты, чума, голод).
- Prosperity и Settlement Size: на старте одна шкала «Развитие» 0-10 у графства (уровни: деревня, посад, город, бург...), число кварталов от неё. Prosperity как отдельный счёт - позже.
- Вместо 5 уровней зданий - 3; стоимость и время можно держать в той же пропорции (x2 за уровень, время сезон/год/три года), но время измерять в ходах-сезонах.

### 14.3. Touch-дружелюбный поток (первый стиль)

1. Тап по графству на карте -> нижняя «шторка» с иконками показателей (Развитие, Порядок, Мнение, Припасы, Форт) и строкой «лента кварталов».
2. Тап по баронству/холдингу -> экран с 3-4 крупными слотами-кварталами (иллюстрация-гравюра), порядок кварталов меняется long-press + drag (как приоритет распределения товаров).
3. Тап по пустому слоту -> карусель кварталов (карточки с гравюрой, ценой, сроком, значком «почему недоступно» - тап раскрывает причину и показывает ближайшее решение: «нужна инновация», «нужен суд»).
4. Тап по зданию внутри квартала -> карточка улучшения «ур.2 -> ур.3» с предпросмотром «что изменится в графстве» (иконки +/-).
5. Подтверждение одной кнопкой; сверху очередь стройки с таймером (сезоны) и ускорением за ресурс; уведомление/мини-анимация (леса на здании, потом новая гравюра).
6. «Рекомендуемая стройка» (подсветка по ситуации: рядом война - форт, голод - зерно).
7. Отмена - долгий тап по очереди; возврат части средств.
8. Для лордов-сюзеренов: кнопка «Приказать построить в графстве вассала» (платит король, вассал получает бонусы лояльности).

### 14.4. Привязка к кампании Уэссекс 867 (по порядку погружения: войска -> здания -> титулы -> экономика)

- **Этап войск и войн**: Fort Level и гарнизон видны сразу (форт и бург на карте), игрок учится осаде: «в вашей крепости 120 человек, им нужно больше»; здания пока не строятся, а выдаются (фиксированные уровни).
- **Этап зданий**: открываются 3 линейки: оборона (Частокол -> Стена -> Бург; исторически аналог «burghal»), поле/мельница (ферма -> мельница -> житница), церковь/монастырь (часовня -> минстер -> аббатство); затем рынок/порт. Каждая линейка меняет вид здания (дерево -> камень) и имеет «ветку выбора» на уровне 2 (например защита: «Бург» или «Сторожевая башня»).
- **Этап титулов**: районы герцогства и королевские районы привязать к титулам (эльдормен, король): расширяют слоты и дают проекты.
- **Этап экономики**: потребности, торговые маршруты, налоги по типам - постепенно.
- Сезоны: зимний штраф снабжению/скорости (-2/-5/-10 Supply, -10/-20/-40% provisions, +5 защиты в «суровую зиму»), весна/лето - рост Prosperity, осень - сбор налога.
- Чума, набеги викингов (Hostile Raid Time, Travel Danger) и коррупция - события, которые «откатывают» развитие и объясняют, зачем нужны здания порядка.

### 14.5. Метрики для калибровки нашего баланса (из референса)

- Здание: стоимость x2 за уровень, эффект x(уровень), время 6 мес -> 5 лет.
- Район-основа: 4 уровня, стоимость 200/150/200/250 (деньги) и 5 лет на уровень.
- Новый холдинг: 200 золота, 5 лет.
- Осада: прогресс 100 + 75*Fort Level; ежедневно 1 + 0.05 на 200 лишних солдат; событие каждые 20 дней.
- Контроль: от -90% налогов/levies при нуле до +25% levies при 100.
- Levies: 3 золота за 1000 в мес при поднятии.
- Supply: база 2000, мин. 1000, +150/пункт Prosperity.
- Prosperity: 100 прогресса = 1 пункт; соседское влияние 0.1/разницу уровней; задача стюарда +0.1 +0.175/навык.

---

## Открытые вопросы / пробелы

1. Экранный UI строительства не описан на вики: потребуется отдельный анализ скриншотов/видео.
2. ИИ строительства не описан в вики (только данные); нужно решить свои веса приоритетов.
3. Не прочитаны подробно страницы Holy sites, Culture, Traditions, Domicile (влияют на здания косвенно); Hegemony of China и Silk Road проекты только упомянуты.
4. Таблицы Resource-зданий и Trade Post прочитаны выборочно (структура и крайние уровни), полный перечень в вики Buildings (около 800 КБ викитекста).
5. Страницы Development/Control/Prosperity в вики - перенаправления на County; подробности формул роста Settlement Size в вики не раскрыты (только baseline и дрейф 0.2/мес).
