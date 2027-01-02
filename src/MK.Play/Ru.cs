using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Core;
using MK.Sim.War;

namespace MK.Play
{
    /// <summary>Russian wording for the play shell: dates, numbers, enum names and command refusals.</summary>
    internal static class Ru
    {
        private static readonly string[] MonthsGen =
        {
            "января", "февраля", "марта", "апреля", "мая", "июня", "июля", "августа", "сентября", "октября", "ноября", "декабря",
        };

        private static readonly string[] Seasons = { "зима", "зима", "весна", "весна", "весна", "лето", "лето", "лето", "осень", "осень", "осень", "зима" };

        /// <summary>«12 марта 868».</summary>
        public static string Date(GameDate d) => d.Day.ToString(CultureInfo.InvariantCulture) + " " + MonthsGen[d.Month - 1] + " " + d.Year.ToString(CultureInfo.InvariantCulture);

        /// <summary>«12 марта».</summary>
        public static string DayMonth(GameDate d) => d.Day.ToString(CultureInfo.InvariantCulture) + " " + MonthsGen[d.Month - 1];

        /// <summary>Genitive of the season: «не раньше осени».</summary>
        public static string SeasonGen(GameDate d)
        {
            int m = d.Month;
            return m == 12 || m <= 2 ? "зимы" : m <= 5 ? "весны" : m <= 8 ? "лета" : "осени";
        }

        /// <summary>Season name of a month.</summary>
        public static string Season(GameDate d) => Seasons[d.Month - 1];

        /// <summary>Season key for the map tint.</summary>
        public static string SeasonKey(GameDate d)
        {
            int m = d.Month;
            return m == 12 || m <= 2 ? "winter" : m <= 5 ? "spring" : m <= 8 ? "summer" : "autumn";
        }

        public static string Int(int v) => v.ToString(CultureInfo.InvariantCulture);

        /// <summary>Plural: 1 день, 2 дня, 5 дней.</summary>
        public static string Plural(int n, string one, string few, string many)
        {
            int a = Math.Abs(n) % 100;
            int b = a % 10;
            string w = a > 10 && a < 20 ? many : b == 1 ? one : b >= 2 && b <= 4 ? few : many;
            return Int(n) + " " + w;
        }

        public static string Days(int n) => Plural(n, "день", "дня", "дней");

        public static string Men(int n) => Plural(n, "воин", "воина", "воинов");

        public static string Years(int n) => Plural(n, "год", "года", "лет");

        /// <summary>Genitive after «в возрасте»: 21 года, 22 лет, 11 лет.</summary>
        public static string YearsGen(int n) => Plural(n, "года", "лет", "лет");

        public static string Cb(CasusBelli cb)
        {
            switch (cb)
            {
                case CasusBelli.Claim: return "по притязанию";
                case CasusBelli.DeJure: return "собирание земель";
                case CasusBelli.HolyWar: return "священная война";
                case CasusBelli.Conquest: return "завоевание";
                case CasusBelli.Independence: return "за независимость";
                case CasusBelli.Overthrow: return "свержение";
                case CasusBelli.Subjugation: return "покорение";
                case CasusBelli.Retaliation: return "возмездие";
                default: return "война";
            }
        }

        public static string Outcome(WarOutcome o)
        {
            switch (o)
            {
                case WarOutcome.AttackerWon: return "победа нападавших";
                case WarOutcome.DefenderWon: return "победа обороны";
                case WarOutcome.White: return "белый мир";
                case WarOutcome.Invalidated: return "война потеряла смысл — вождь пал, попал в плен или сменился";
                default: return "мир заключён";
            }
        }

        public static string Forecast(Forecast f)
        {
            switch (f)
            {
                case MK.Sim.War.Forecast.Rout: return "Разгром";
                case MK.Sim.War.Forecast.Defeat: return "Поражение";
                case MK.Sim.War.Forecast.Even: return "Равно";
                case MK.Sim.War.Forecast.Victory: return "Победа";
                default: return "Уверенная победа";
            }
        }

        public static string ArmyState(MK.Sim.State.ArmyState s)
        {
            switch (s)
            {
                case MK.Sim.State.ArmyState.Idle: return "стоит";
                case MK.Sim.State.ArmyState.Marching: return "в походе";
                case MK.Sim.State.ArmyState.Sieging: return "осаждает";
                case MK.Sim.State.ArmyState.Fighting: return "в бою";
                case MK.Sim.State.ArmyState.Retreating: return "отступает";
                case MK.Sim.State.ArmyState.Mustering: return "собирается";
                default: return "—";
            }
        }

        public static string Terrain(string id)
        {
            switch (id)
            {
                case "plains": return "равнина";
                case "floodplain": return "пойма";
                case "hills": return "холмы";
                case "forest": return "лес";
                case "mountains": return "горы";
                case "marsh": return "болото";
                case "steppe": return "степь";
                case "desert": return "пустошь";
                default: return id;
            }
        }

        private static readonly KeyValuePair<string, string>[] Reasons =
        {
            new KeyValuePair<string, string>("deed is not done", "Дело ещё не сделано"),
            new KeyValuePair<string, string>("deed is already claimed", "Награда за это дело уже получена"),
            new KeyValuePair<string, string>("unknown deed", "Такого дела нет"),
            new KeyValuePair<string, string>("deeds are off", "В этой партии нет Глав и Дел"),
            new KeyValuePair<string, string>("only the player claims a deed", "Награду берёт только сам правитель"),
            new KeyValuePair<string, string>("the shire is resting", "Шир отдыхает после стражи — ещё рано"),
            new KeyValuePair<string, string>("in peace the household stays on its own land", "В мирное время двор ходит только по своей земле"),
            new KeyValuePair<string, string>("army cards are not loaded", "Карты войска не загружены"),
            new KeyValuePair<string, string>("character does not exist", "Такого человека нет"),
            new KeyValuePair<string, string>("not of your court or vassals", "Он не из вашего двора и не ваш вассал"),
            new KeyValuePair<string, string>("the character is a prisoner", "Он в плену"),
            new KeyValuePair<string, string>("the character is too young", "Он слишком молод для войны"),
            new KeyValuePair<string, string>("the character commands another army", "Он уже ведёт другое войско"),
            new KeyValuePair<string, string>("the character already commands this army", "Он уже ведёт это войско"),
            new KeyValuePair<string, string>("the character is in another army", "Он в другом войске"),
            new KeyValuePair<string, string>("no such noble slot", "Нет такого места знати"),
            new KeyValuePair<string, string>("no noble to lead the card", "Некому вести карту"),
            new KeyValuePair<string, string>("the commander is not a noble", "Полководец не входит в знать"),
            new KeyValuePair<string, string>("the card is not of this army", "Это карта другого войска"),
            new KeyValuePair<string, string>("the same army", "Это одно и то же войско"),
            new KeyValuePair<string, string>("the armies are not in one county", "Войска стоят в разных графствах"),
            new KeyValuePair<string, string>("an army is besieging", "Войско ведёт осаду"),
            new KeyValuePair<string, string>("this army cannot be merged", "Это войско нельзя слить"),
            new KeyValuePair<string, string>("no cards chosen", "Не выбраны карты"),
            new KeyValuePair<string, string>("a card is chosen twice", "Карта выбрана дважды"),
            new KeyValuePair<string, string>("at least one card stays", "В войске должна остаться хоть одна карта"),
            new KeyValuePair<string, string>("this army cannot be split", "Это войско нельзя разделить"),
            new KeyValuePair<string, string>("the household is already in the field", "Двор уже в поле"),
            new KeyValuePair<string, string>("no capital", "Нет столицы"),
            new KeyValuePair<string, string>("no men-at-arms at home", "Дружина вся в поле"),
            new KeyValuePair<string, string>("AlreadyMarried", "Уже в браке"),
            new KeyValuePair<string, string>("NotAdult", "Нет 16 лет"),
            new KeyValuePair<string, string>("Kin", "Близкая родня — венчать нельзя"),
            new KeyValuePair<string, string>("Refused", "Откажут"),
            new KeyValuePair<string, string>("Expired", "Срок ответа вышел"),
            new KeyValuePair<string, string>("NotOwner", "Это не ваша Весть"),
            new KeyValuePair<string, string>("BadOption", "Нет такого варианта"),
            new KeyValuePair<string, string>("NotRuler", "Только правитель может это сделать"),
            new KeyValuePair<string, string>("a block needs a bridge or a burh", "Заслон держат у моста или бурга"),
            new KeyValuePair<string, string>("no navigable river here", "Здесь нет судоходной реки"),
            new KeyValuePair<string, string>("no raiders threaten the realm", "Набега на край нет"),
            new KeyValuePair<string, string>("no such offer", "Предложения уже нет"),
            new KeyValuePair<string, string>("not a raid army", "Это не набег"),
            new KeyValuePair<string, string>("not an own army", "Это не наше войско"),
            new KeyValuePair<string, string>("peace is bought only from the Great Army", "Мир покупают только у Великого войска"),
            new KeyValuePair<string, string>("the army already blocks the river", "Заслон уже стоит"),
            new KeyValuePair<string, string>("the army is on the march", "Войско в походе"),
            new KeyValuePair<string, string>("the county is not in the realm", "Графство не наше"),
            new KeyValuePair<string, string>("the host refuses the silver", "Войско не берёт серебро"),
            new KeyValuePair<string, string>("the levy of this county is already raised", "Фирд края уже поднят"),
            new KeyValuePair<string, string>("the war is over", "Война окончена"),
            new KeyValuePair<string, string>("too early to talk", "Говорить о мире рано"),
            new KeyValuePair<string, string>("too few men to block a river", "Мало людей для заслона"),
            new KeyValuePair<string, string>("not at war", "Пока мир — звать некого"),
            new KeyValuePair<string, string>("unknown muster", "Такого зова нет"),
            new KeyValuePair<string, string>("the muster point is not your county", "Это не ваш край"),
            new KeyValuePair<string, string>("enemy at the muster point", "Там стоит враг — не собраться"),
            new KeyValuePair<string, string>("no men to raise", "Звать некого: все уже в поле или не вернулись"),
            new KeyValuePair<string, string>("unknown muster", "Такого зова нет"),
            new KeyValuePair<string, string>("the army is still mustering", "Войско ещё собирается"),
            new KeyValuePair<string, string>("the army is retreating", "Войско отступает и не слушает приказов"),
            new KeyValuePair<string, string>("county is unreachable", "Туда нет пути"),
            new KeyValuePair<string, string>("county is not hostile", "Это графство не вражеское — осаждать нечего"),
            new KeyValuePair<string, string>("target army does not exist", "Этой армии больше нет"),
            new KeyValuePair<string, string>("target army is not an enemy", "Это не враг"),
            new KeyValuePair<string, string>("the army is in battle", "Войско в бою"),
            new KeyValuePair<string, string>("no such battle", "Этого боя уже нет — воевода решил его сам"),
            new KeyValuePair<string, string>("the author does not fight in this battle", "Ваших войск в этом бою нет"),
            new KeyValuePair<string, string>("the battle is decided", "Исход боя уже решён"),
            new KeyValuePair<string, string>("not the current round", "Сейчас идёт другой Круг"),
            new KeyValuePair<string, string>("retreat only from", "Отступить можно не раньше Сечи"),
            new KeyValuePair<string, string>("unknown card", "Такого Приёма нет"),
            new KeyValuePair<string, string>("the card is not in the hand", "Этого Приёма нет на руке"),
            new KeyValuePair<string, string>("unknown mode", "Неизвестная настройка карт в бою"),

            // 23 §7.2: the refusals of set_array (72) and of a Готовый строй at the table (65); the limits they name are added by Session.LineReasonRu.
            new KeyValuePair<string, string>("the line is changed at the table", "Войско в бою: строй меняют на столе"),
            new KeyValuePair<string, string>("unknown formation", "Такого строя нет"),
            new KeyValuePair<string, string>("too few cards for the formation", "Для этого строя мало карт"),
            new KeyValuePair<string, string>("the formation is for the defence", "Этот строй — для обороны"),
            new KeyValuePair<string, string>("no high ground for the formation", "На этом поле нет высоты"),
            new KeyValuePair<string, string>("no formation in a skirmish", "В Стычке строя нет"),
            new KeyValuePair<string, string>("army belongs to another ruler", "Это не ваше войско"),
            new KeyValuePair<string, string>("army does not exist", "Этого войска больше нет"),

            // 22 §11.2: the refusals of battle_deploy (65), battle_order (66) and set_battle_step (71).
            new KeyValuePair<string, string>("the battle does not await the line", "Бой не ждёт расстановки: строй уже стоит"),
            new KeyValuePair<string, string>("the battle awaits the line", "Сначала поставьте строй или доверьте его воеводе"),
            new KeyValuePair<string, string>("the battle step does not open the line", "На этой ступени боя строй ставит воевода"),
            new KeyValuePair<string, string>("the battle step does not open this order", "Этот Наказ ещё не открыт на вашей ступени боя"),
            new KeyValuePair<string, string>("not a card of the author's side", "Это не ваша карта"),
            new KeyValuePair<string, string>("a card is placed twice", "Одна карта поставлена дважды"),
            new KeyValuePair<string, string>("not every card is placed", "Не все карты поставлены: каждая стоит в Колонне или в Запасе"),
            new KeyValuePair<string, string>("a column is empty", "В каждой Колонне нужна хотя бы одна карта"),
            new KeyValuePair<string, string>("too many cards in the reserve", "В Запасе слишком много карт"),
            new KeyValuePair<string, string>("too many cards", "В одном войске столько карт не поместится"),
            new KeyValuePair<string, string>("the reserve is too strong", "В Запасе слишком много Мощи войска"),
            new KeyValuePair<string, string>("no such column", "Такой Колонны в этом бою нет"),
            new KeyValuePair<string, string>("the card is not in the reserve", "Этой карты нет в Запасе"),
            new KeyValuePair<string, string>("no press in a skirmish", "В Стычке не навалиться: Колонна одна"),
            new KeyValuePair<string, string>("the card is not for this round", "Этот Приём не для этого Круга"),
            new KeyValuePair<string, string>("the card does not fit this column", "Условие Приёма в этой Колонне не выполнено"),
            new KeyValuePair<string, string>("unknown order", "Такого Наказа нет"),
            new KeyValuePair<string, string>("unknown battle step", "Такой ступени боя нет: от 0 до 4"),
            new KeyValuePair<string, string>("truce with the defender", "Перемирие с этим правителем ещё действует"),
            new KeyValuePair<string, string>("already at war with the defender", "Война с ним уже идёт"),
            new KeyValuePair<string, string>("the enemy refuses", "Враг отказывается"),
            new KeyValuePair<string, string>("war score below", "Перевес слишком мал для требования"),
            new KeyValuePair<string, string>("not enough gold", "Не хватает золота"),
            new KeyValuePair<string, string>("not enough prestige", "Не хватает престижа"),
            new KeyValuePair<string, string>("an assault needs", "Для штурма мало людей"),
            new KeyValuePair<string, string>("the siege is not at its fork", "Осада не у развилки"),
            new KeyValuePair<string, string>("cannot grant the primary title", "Главный титул не жалуют"),
            new KeyValuePair<string, string>("author is dead", "Правитель мёртв"),
            new KeyValuePair<string, string>("the realms do not border", "Державы не граничат"),
            new KeyValuePair<string, string>("target realm is not small enough", "Цель недостаточно мала для покорения"),
            new KeyValuePair<string, string>("contract already at", "Такой Ряд уже действует"),
            new KeyValuePair<string, string>("contract", "Ряд меняли недавно"),
            new KeyValuePair<string, string>("attacker has no claim", "Нет притязания: его готовят ≈ 27 месяцев"),
            new KeyValuePair<string, string>("the attacker's customs do not allow conquest", "Обычаи не позволяют завоевать без притязания"),
            new KeyValuePair<string, string>("attacker holds no duchy or higher de jure title", "Нет де-юре титула над этим графством"),
            new KeyValuePair<string, string>("no county of the duchy is held by a ruler of another faith", "Здесь нет иноверцев"),
            new KeyValuePair<string, string>("target government cannot be subjugated", "Эту державу нельзя покорить"),
            new KeyValuePair<string, string>("subjugation needs the same faith", "Покорять можно только единоверцев"),
            new KeyValuePair<string, string>("no grievance", "Нет обиды для возмездия"),
            new KeyValuePair<string, string>("target must be", "Не та цель"),
            new KeyValuePair<string, string>("claim already exists", "Притязание уже есть"),
            new KeyValuePair<string, string>("claim is already being pressed", "Притязание уже готовится"),
            new KeyValuePair<string, string>("too many claims", "Слишком много притязаний готовится разом"),
            new KeyValuePair<string, string>("no claim is needed", "Притязание не нужно"),
            new KeyValuePair<string, string>("a vassal cannot declare", "Вассал не объявляет такую войну"),
            new KeyValuePair<string, string>("no siege at the county", "Здесь нет осады"),
            new KeyValuePair<string, string>("author does not lead the siege", "Осаду ведёт не наше войско"),
            new KeyValuePair<string, string>("author does not lead a side", "Мир заключает только глава стороны"),
            new KeyValuePair<string, string>("the enemy player decides", "Решает другой игрок"),
            new KeyValuePair<string, string>("the partner refuses", "Он не хочет союза: мало расположения к вам"),
            new KeyValuePair<string, string>("too many alliances", "Союзов уже слишком много"),
            new KeyValuePair<string, string>("already allied", "Вы уже в союзе"),
            new KeyValuePair<string, string>("only independent rulers conclude alliances", "Союз заключают только независимые правители"),
            new KeyValuePair<string, string>("at war", "Вы воюете друг с другом"),
            new KeyValuePair<string, string>("unknown partner", "Такого правителя нет"),
            new KeyValuePair<string, string>("a liege and his free vassal need no alliance", "Он ваш вольный вассал: союз между вами не нужен"),
            new KeyValuePair<string, string>("the liege is at war with the partner", "Сюзерен воюет с этим правителем"),
            new KeyValuePair<string, string>("a free vassal of the author is at war with the partner", "С ним воюет ваш вольный вассал"),
            new KeyValuePair<string, string>("a free vassal of the partner is at war with the author", "С вами воюет его вольный вассал"),
            new KeyValuePair<string, string>("a free vassal starts no conquest", "Вольный вассал завоеваний не начинает"),
            new KeyValuePair<string, string>("a free vassal takes no land from his liege", "Он вольный вассал: земли от вас не примет"),
            new KeyValuePair<string, string>("a free vassal keeps peace", "Вольный вассал не воюет с державой своего сюзерена"),
            new KeyValuePair<string, string>("the target is an ally of the liege", "Это союзник сюзерена"),
            new KeyValuePair<string, string>("the liege has a truce with the target", "У сюзерена с ним перемирие"),
            new KeyValuePair<string, string>("a free vassal does not agree to serve", "Вольный вассал не согласен служить в вашем войске"),
            new KeyValuePair<string, string>("author does not hold the county", "Графство не ваше"),
            new KeyValuePair<string, string>("the county is already held this way", "Графство и так держат этим образом"),
            new KeyValuePair<string, string>("the county is occupied or besieged", "Графство занято врагом"),
            new KeyValuePair<string, string>("the capital stays in the domain", "Столицу не отдают"),
            new KeyValuePair<string, string>("a construction of the author runs", "Идёт ваша стройка: доведите или остановите её"),
            new KeyValuePair<string, string>("the domain is at its absolute cap", "Удел на пределе державы"),
            new KeyValuePair<string, string>("the tenure was changed lately", "Меняли недавно"),
        };

        /// <summary>Russian refusal for an engine reason (English, for logs); unknown reasons get a generic line.</summary>
        public static string Reason(string? reason)
        {
            if (string.IsNullOrEmpty(reason))
            {
                return string.Empty;
            }

            if (reason!.StartsWith("rp.", StringComparison.Ordinal))
            {
                return Session.RpReasonRu(reason);
            }

            const string NoNear = "no near shires:";
            if (reason.StartsWith(NoNear, StringComparison.Ordinal) && int.TryParse(reason.Substring(NoNear.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int first))
            {
                return "Ближних нет: первые придут через " + Days(first) + " — зовите всех";
            }

            for (int i = 0; i < Reasons.Length; i++)
            {
                if (reason!.StartsWith(Reasons[i].Key, StringComparison.Ordinal))
                {
                    return Reasons[i].Value;
                }
            }

            string code = reason!;
            int colon = code.IndexOf(':');
            string t = MK.Sim.Views.Forecasts.RefusalText(colon > 0 ? code.Substring(0, colon) : code);
            return t.Length > 0 ? t : "Сейчас нельзя";
        }
    }
}
