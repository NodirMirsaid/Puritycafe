using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Life;
using MK.Sim.State;

namespace MK.Sim.Roleplay
{
    /// <summary>One personal action of the catalogue (18 §6.2) or a trait action (§6.3).</summary>
    public sealed class InteractionDef
    {
        /// <summary>Kind byte of command 51.</summary>
        public int Kind { get; internal set; }

        /// <summary>JSON word (<c>gift</c>… or <c>trait.bold</c>).</summary>
        public string Id { get; internal set; } = string.Empty;

        /// <summary>Group: friendship, family, power, peace, secret, trait, self.</summary>
        public string Group { get; internal set; } = string.Empty;

        /// <summary>Label (Russian).</summary>
        public string LabelRu { get; internal set; } = string.Empty;

        /// <summary>Base of the acceptance score; <see cref="int.MinValue"/> when no consent is asked.</summary>
        public int Base { get; internal set; } = int.MinValue;

        /// <summary>Gold cost (gift: the argument).</summary>
        public int Gold { get; internal set; }

        /// <summary>Prestige cost.</summary>
        public int Prestige { get; internal set; }

        /// <summary>Cooldown in days.</summary>
        public int CooldownDays { get; internal set; }

        /// <summary>Cooldown is per actor (not per pair).</summary>
        public bool SelfCooldown { get; internal set; }

        /// <summary>Deed tags of the initiator.</summary>
        public string[] Tags { get; internal set; } = new string[0];

        /// <summary>Trait of a trait action (null for the catalogue).</summary>
        public string? Trait { get; internal set; }

        /// <summary>Target is the actor himself.</summary>
        public bool Self { get; internal set; }

        /// <summary>Consent asked.</summary>
        public bool Consent => Base != int.MinValue;
    }

    /// <summary>The acceptance forecast of a personal action (18 §6.1, §14.7).</summary>
    public sealed class InteractionForecast
    {
        /// <summary>Score.</summary>
        public int Score { get; internal set; }

        /// <summary><c>yes</c>, <c>unlikely</c>, <c>no</c> or <c>auto</c> (no consent asked).</summary>
        public string Verdict { get; internal set; } = "auto";

        /// <summary>Chance ‰.</summary>
        public int ChancePermille { get; internal set; } = 1000;

        /// <summary>Reasons (text, value) by |value| descending.</summary>
        public List<KeyValuePair<string, int>> Reasons { get; } = new List<KeyValuePair<string, int>>();

        /// <summary>Price of the deed for the initiator.</summary>
        public CostResult Cost { get; internal set; } = new CostResult();

        /// <summary>Gold and prestige to pay.</summary>
        public int Gold { get; internal set; }

        /// <summary>Prestige to pay.</summary>
        public int Prestige { get; internal set; }

        /// <summary>Rejection code if the command would be rejected (null when it can be sent).</summary>
        public string? Blocked { get; internal set; }

        /// <summary>Russian outcome lines.</summary>
        public string OnSuccessRu { get; internal set; } = string.Empty;

        /// <summary>Russian outcome on refusal.</summary>
        public string OnFailRu { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// Personal actions (18 §6, command 51): the catalogue, availability, the acceptance score (<c>RPACC</c> roll for «Вряд ли»),
    /// the outcome with memories and the price. A refusal by the AI is an outcome, not a rejection.
    /// </summary>
    public static class Interactions
    {
        private static readonly List<InteractionDef> Catalogue = Build();

        /// <summary>All actions in kind order (17 catalogue actions, then 18 trait actions by trait catalogue order).</summary>
        public static IReadOnlyList<InteractionDef> All => Catalogue;

        /// <summary>The action of a word (null when unknown).</summary>
        public static InteractionDef? Find(string word)
        {
            foreach (InteractionDef d in Catalogue)
            {
                if (d.Id == word)
                {
                    return d;
                }
            }

            return null;
        }

        /// <summary>The action of a kind byte (null when unknown).</summary>
        public static InteractionDef? Of(int kind) => kind >= 0 && kind < Catalogue.Count ? Catalogue[kind] : null;

        private static List<InteractionDef> Build()
        {
            var l = new List<InteractionDef>();
            void A(string id, string group, string label, int bas, int gold, int prestige, int cdDays, bool self, params string[] tags)
                => l.Add(new InteractionDef { Kind = l.Count, Id = id, Group = group, LabelRu = label, Base = bas, Gold = gold, Prestige = prestige, CooldownDays = cdDays, SelfCooldown = self, Tags = tags });
            const int No = int.MinValue;
            A("gift", "friendship", "Дар", No, 0, 0, 365, false, "give.gift");
            A("feast", "friendship", "Созвать пир", No, 40, 0, 730, true, "social");
            A("praise", "friendship", "Похвала", No, 0, 0, 365, false);
            A("confide", "friendship", "Открыть душу", 20, 0, 0, 1095, false, "truth");
            A("matchmake", "family", "Сватовство", No, 0, 0, 0, false);
            A("guardian", "family", "Назначить воспитателя", No, 0, 0, 0, false);
            A("teach_heir", "family", "Наставить самому", No, 0, 0, 365, false, "duty");
            A("task", "power", "Поручение", 10, 15, 0, 365, false);
            A("appoint", "power", "Призвать в витан", No, 0, 0, 0, false);
            A("oath", "power", "Призвать к клятве", 10, 0, 0, 3650, false, "duty");
            A("rebuke", "power", "Упрёк", No, 0, 0, 365, false, "punish");
            A("banish", "power", "Удалить от двора", No, 0, 0, 0, false, "punish", "pride");
            A("reconcile", "peace", "Примирение", -10, 0, 25, 1825, false, "humble", "forgive");
            A("wergild", "peace", "Вира", 0, 60, 0, 3650, false, "forgive", "humble");
            A("ask_help", "peace", "Просить помощи", -10, 0, 0, 730, false, "humble");
            A("confess", "peace", "Исповедь", No, 10, 0, 730, true, "faith.devout", "humble");
            A("coping", "self", "Отдушина", No, 0, 0, 730, true);
            string[] traits = { "tr.bold", "tr.devout", "tr.doubter", "tr.haughty", "tr.idle", "tr.industrious", "tr.irascible", "tr.meek", "tr.miserly", "tr.modest", "tr.openhanded", "tr.pitiless", "tr.sly", "tr.sociable", "tr.solitary", "tr.straight", "tr.timid", "tr.clement" };
            Array.Sort(traits, string.CompareOrdinal);
            foreach (string t in traits)
            {
                string label = TraitLabel(t);
                bool self = t == "tr.bold" || t == "tr.timid" || t == "tr.openhanded" || t == "tr.industrious" || t == "tr.idle" || t == "tr.modest" || t == "tr.devout" || t == "tr.solitary";
                var d = new InteractionDef
                {
                    Kind = l.Count,
                    Id = "trait." + t.Substring(3),
                    Group = "trait",
                    LabelRu = label,
                    CooldownDays = 730,
                    SelfCooldown = true,
                    Trait = t,
                    Self = self,
                    Gold = t == "tr.openhanded" ? 40 : t == "tr.modest" ? 15 : 0,
                };
                l.Add(d);
            }

            return l;
        }

        private static string TraitLabel(string t)
        {
            switch (t)
            {
                case "tr.bold": return "Ловы на вепря";
                case "tr.timid": return "Укрепить покои";
                case "tr.openhanded": return "Открыть сундук";
                case "tr.miserly": return "Сверить счёт";
                case "tr.meek": return "Простить долг";
                case "tr.irascible": return "Выбранить при всех";
                case "tr.straight": return "Сказать в лицо";
                case "tr.sly": return "Пустить слух";
                case "tr.industrious": return "Объезд удела";
                case "tr.idle": return "Отложить дела";
                case "tr.clement": return "Помиловать";
                case "tr.pitiless": return "Показательная кара";
                case "tr.modest": return "Стол для нищих";
                case "tr.haughty": return "Указать место";
                case "tr.devout": return "Всенощная";
                case "tr.doubter": return "Спор с книжником";
                case "tr.sociable": return "Позвать к столу";
                default: return "Уйти в покои";
            }
        }

        /// <summary>Gold cost of an action with its argument.</summary>
        public static int GoldOf(World w, InteractionDef d, CharacterId target, int arg)
        {
            if (d.Id == "gift")
            {
                return arg == 10 || arg == 25 || arg == 50 || arg == 100 ? arg : 25;
            }

            if (d.Id == "wergild" && Rp.Living(w, target))
            {
                ref CharacterRow t = ref w.Characters.Get(target);
                return !t.PrimaryTitle.IsNone && (t.Flags & CharacterFlags.Ruler) != 0 ? 120 : 60;
            }

            return d.Gold;
        }

        private static int PrestigeOf(World w, InteractionDef d, CharacterId author, CharacterId target)
        {
            if (d.Id == "banish" && Rp.Living(w, target) && w.Characters.Get(target).House == w.Characters.Get(author).House)
            {
                return 50;
            }

            return d.Prestige;
        }

        private static ushort CooldownWhat(InteractionDef d, World w, int arg)
        {
            if (d.Trait != null)
            {
                return (ushort)(100 + Math.Max(0, w.RpContent.Traits.IndexOf(d.Trait)));
            }

            return d.Id == "task" ? (ushort)(d.Kind * 4 + Math.Max(0, Math.Min(2, arg)) + 1000 - 1000) : (ushort)d.Kind;
        }

        /// <summary>The day the action is free again after <c>rp.cooldown</c> (a pure read for the view: the same row <see cref="Check"/> asks).</summary>
        public static GameDate FreeOn(World w, CharacterId author, InteractionDef d, CharacterId target, int arg)
        {
            CharacterId t = d.Self || d.Id == "feast" || d.Id == "coping" ? author : target;
            return w.Roleplay.CooldownUntil(author, d.SelfCooldown ? CharacterId.None : t, CooldownWhat(d, w, arg));
        }

        /// <summary>
        /// The opinion of <paramref name="target"/> about <paramref name="author"/> after a gift of <paramref name="gold"/>: the memory
        /// <see cref="Outcome"/> leaves, weighed as <see cref="Rp.AddMemory"/> and <see cref="Rp.MemorySum"/> weigh it. A pure read.
        /// </summary>
        public static int OpinionAfterGift(World w, CharacterId author, CharacterId target, int gold)
        {
            int now = RoleplayOpinion.Total(w, target, author);
            PersonalityRow? p = Rp.Living(w, target) ? w.Roleplay.PersonalityOf(target) : null;
            if (p == null || p.Detail != RpDetail.Full)
            {
                // Only people of full detail keep memories.
                return now;
            }

            int v = MemoryKinds.All[MemoryKinds.K(GiftMemory(w, target, gold))].Valence;
            v = RpMath.Clamp(v + (v > 0 && Rp.Depth(w, target, "tr.miserly") > 0 ? 1 : 0), -3, 3);
            List<MemoryRow> all = w.Roleplay.Memories;
            int sum = 0;
            for (int i = w.Roleplay.FirstMemoryOf(target, author); i < all.Count && all[i].Holder == target && all[i].Subject == author; i++)
            {
                sum += Rp.MemoryValue(w, all[i], w.Date);
            }

            return RpMath.Clamp(now - RpMath.Clamp(sum, -60, 60) + RpMath.Clamp(sum + (v * 8), -60, 60), -100, 100);
        }

        private static string GiftMemory(World w, CharacterId target, int gold)
            => gold == 10 && Rp.HasTrait(w, target, "tr.haughty") ? "gift_scorned" : gold >= 50 ? "rich_gift" : "gift";

        /// <summary>Why the action cannot be sent (rejection code), or null.</summary>
        public static string? Check(World w, CharacterId author, InteractionDef? d, CharacterId target, int arg)
        {
            if (d == null)
            {
                return "rp.unknown_kind";
            }

            if (d.Id == "matchmake" || d.Id == "guardian" || d.Id == "appoint")
            {
                // Done by «Сваха» (command 45) and commands 55; the council is not modelled in the sim.
                return "rp.locked";
            }

            if (d.Trait != null && Rp.Depth(w, author, d.Trait) == 0)
            {
                return "rp.locked";
            }

            CharacterId t = d.Self || d.SelfCooldown && d.Id != "confess" ? author : target;
            if (d.Self || d.Id == "feast" || d.Id == "coping")
            {
                t = author;
            }

            if (!Valid(w, author, d, t, arg))
            {
                return "rp.target_invalid";
            }

            CharacterId cdTarget = d.SelfCooldown ? CharacterId.None : t;
            if (w.Roleplay.CooldownUntil(author, cdTarget, CooldownWhat(d, w, arg)) > w.Date)
            {
                return "rp.cooldown";
            }

            int gold = GoldOf(w, d, t, arg);
            if (gold > 0 && (!w.Rulers.Contains(author) || w.Rulers.Get(author).Gold < Fx.FromInt(gold)))
            {
                return "rp.no_gold";
            }

            int prestige = PrestigeOf(w, d, author, t);
            if (prestige > 0 && (!w.Rulers.Contains(author) || w.Rulers.Get(author).Prestige < Fx.FromInt(prestige)))
            {
                return "rp.no_prestige";
            }

            return null;
        }

        private static bool Valid(World w, CharacterId author, InteractionDef d, CharacterId t, int arg)
        {
            if (!Rp.Living(w, author) || !Rp.Living(w, t))
            {
                return false;
            }

            bool self = t == author;
            if (d.Self || d.Id == "feast" || d.Id == "coping")
            {
                if (d.Id == "coping")
                {
                    InnerRow? inner = w.Roleplay.InnerOf(author);
                    return inner != null && arg >= 0 && arg < 8 && (inner.Coping & (1 << arg)) != 0;
                }

                return self;
            }

            if (self)
            {
                return false;
            }

            ref CharacterRow r = ref w.Characters.Get(t);
            bool adult = Rp.Adult(w, t);
            RpCircle? c = null;
            bool InCircle()
            {
                c ??= RpCircle.Of(w, author);
                return c.Contains(t);
            }

            switch (d.Id)
            {
                case "gift":
                    return adult;
                case "praise":
                case "rebuke":
                case "oath":
                case "task":
                    return adult && InCircle();
                case "confide":
                    return w.Roleplay.BondOf(author, t, Rp.Friend) != null || w.Roleplay.BondOf(author, t, Rp.Confidant) != null;
                case "teach_heir":
                {
                    int age = Rp.Age(w, t);
                    return (r.Father == author || r.Mother == author) && age >= 6 && age <= 15;
                }

                case "banish":
                    return adult && r.PrimaryTitle.IsNone && LifeRules.CourtOf(w, t) == author;
                case "reconcile":
                    return Rp.MemorySum(w, t, author) <= -10 || w.Roleplay.BondOf(author, t, Rp.Rival) != null;
                case "wergild":
                    return w.Roleplay.BondOf(author, t, Rp.Nemesis) != null || HasMemory(w, t, author, "kin_fell_in_your_war") || HasMemory(w, t, author, "executed_kin");
                case "ask_help":
                    return adult && (w.Rulers.Contains(t) || InCircle()) && arg >= 0 && arg <= 2;
                case "confess":
                    return Rp.Clergy(w, t) && InCircle();
                case "trait.miserly":
                case "trait.irascible":
                case "trait.haughty":
                case "trait.sociable":
                case "trait.pitiless":
                    return adult && InCircle();
                case "trait.meek":
                {
                    HookRow? h = w.Roleplay.HookOf(author, t);
                    return h != null && !h.Strong;
                }

                case "trait.straight":
                    return Rp.MemorySum(w, t, author) <= -16;
                case "trait.sly":
                    return adult && InCircle();
                case "trait.clement":
                    return Rp.MemorySum(w, t, author) < 0 || (r.Flags & CharacterFlags.Prisoner) != 0;
                case "trait.doubter":
                    return Rp.Clergy(w, t);
                default:
                    return adult;
            }
        }

        private static bool HasMemory(World w, CharacterId holder, CharacterId subject, string kind)
        {
            int k = MemoryKinds.IndexOf(kind);
            List<MemoryRow> m = w.Roleplay.Memories;
            for (int i = w.Roleplay.FirstMemoryOf(holder, subject); i < m.Count && m[i].Holder == holder && m[i].Subject == subject; i++)
            {
                if (m[i].Kind == k)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The acceptance forecast and the price (one code for the view and the command: AC-RP-03).</summary>
        public static InteractionForecast Forecast(World w, CharacterId author, InteractionDef? d, CharacterId target, int arg, CharacterId hookOver)
        {
            var f = new InteractionForecast();
            f.Blocked = Check(w, author, d, target, arg);
            if (d == null)
            {
                return f;
            }

            f.Gold = GoldOf(w, d, target, arg);
            f.Prestige = Rp.Living(w, target) ? PrestigeOf(w, d, author, target) : d.Prestige;
            ulong tags = ActTags.Mask(Tags(w, d, author));
            f.Cost = ActCost.ForTags(w, author, tags, false, ActCost.DeedKind.Action);
            f.OnSuccessRu = SuccessRu(d);
            f.OnFailRu = d.Consent ? "Откажет — запомнит и это" : string.Empty;
            if (!d.Consent || !Rp.Living(w, target))
            {
                f.Verdict = "auto";
                f.ChancePermille = 1000;
                return f;
            }

            int score = d.Base;
            f.Reasons.Add(new KeyValuePair<string, int>("Само действие", d.Base));
            int op = RoleplayOpinion.Total(w, target, author);
            f.Reasons.Add(new KeyValuePair<string, int>("Расположение " + Signed(op) + " → " + Signed(op / 2), op / 2));
            score += op / 2;
            foreach (KeyValuePair<string, int> m in TraitMods(w, d, target, arg))
            {
                score += m.Value;
                f.Reasons.Add(m);
            }

            InnerRow? inner = w.Roleplay.InnerOf(author);
            int integ = inner?.Integrity ?? 50;
            int im = integ < 25 ? -5 : integ >= 85 ? 10 : integ >= 60 ? 5 : 0;
            if (im != 0)
            {
                score += im;
                f.Reasons.Add(new KeyValuePair<string, int>("Цельность: " + Rp.IntegrityLabelRu(integ), im));
            }

            HookRow? hook = hookOver == target ? Secrets.Usable(w, author, target) : null;
            if (hook != null)
            {
                if (hook.Strong)
                {
                    f.Score = score;
                    f.Verdict = "yes";
                    f.ChancePermille = 1000;
                    f.Reasons.Add(new KeyValuePair<string, int>("Узда: принуждение", 100));
                    Sort(f);
                    return f;
                }

                score += 50;
                f.Reasons.Add(new KeyValuePair<string, int>("Услуга", 50));
            }

            if (d.Id == "oath" && op < -20)
            {
                score = Math.Min(score, -11);
                f.Reasons.Add(new KeyValuePair<string, int>("Не клянётся тому, кого не любит", -50));
            }

            f.Score = score;
            if (score >= 10)
            {
                f.Verdict = "yes";
                f.ChancePermille = 1000;
            }
            else if (score >= -10)
            {
                f.Verdict = "unlikely";
                f.ChancePermille = RpMath.Clamp(500 + score * 25, 0, 1000);
            }
            else
            {
                f.Verdict = "no";
                f.ChancePermille = 0;
            }

            Sort(f);
            return f;
        }

        private static void Sort(InteractionForecast f)
            => f.Reasons.Sort((a, b) => Math.Abs(a.Value) != Math.Abs(b.Value) ? Math.Abs(b.Value).CompareTo(Math.Abs(a.Value)) : string.CompareOrdinal(a.Key, b.Key));

        private static string Signed(int v) => (v >= 0 ? "+" : "−") + Math.Abs(v).ToString(System.Globalization.CultureInfo.InvariantCulture);

        private static string[] Tags(World w, InteractionDef d, CharacterId author)
        {
            if (d.Trait != null)
            {
                // A trait action is always «в нраве» for its bearer: its first «in» tag.
                int ti = w.RpContent.Traits.IndexOf(d.Trait);
                List<string> words = ActTags.Words(w.RpContent.Traits.InTags(ti));
                return words.Count > 0 ? new[] { words[0] } : new string[0];
            }

            return d.Tags;
        }

        private static List<KeyValuePair<string, int>> TraitMods(World w, InteractionDef d, CharacterId target, int arg)
        {
            var l = new List<KeyValuePair<string, int>>();
            void M(string trait, int v)
            {
                if (Rp.HasTrait(w, target, trait))
                {
                    l.Add(new KeyValuePair<string, int>(w.RpContent.Traits.NameOf(w.RpContent.Traits.IndexOf(trait)), v));
                }
            }

            switch (d.Id)
            {
                case "confide":
                    M("tr.solitary", -10);
                    break;
                case "task":
                    M("tr.idle", -15);
                    M("tr.industrious", 10);
                    break;
                case "oath":
                    M("tr.straight", 10);
                    M("tr.sly", 20);
                    M("tr.haughty", -10);
                    break;
                case "reconcile":
                    M("tr.meek", 15);
                    M("tr.clement", 10);
                    M("tr.irascible", -15);
                    M("tr.haughty", -10);
                    if (Rp.Axes(w, target)[TraitCatalog.Vengefulness] >= 30)
                    {
                        l.Add(new KeyValuePair<string, int>("Мстительность", -10));
                    }

                    break;
                case "wergild":
                    M("tr.miserly", 15);
                    M("tr.clement", 10);
                    M("tr.irascible", -10);
                    M("tr.pitiless", -10);
                    break;
                case "ask_help":
                    if (arg == 0)
                    {
                        M("tr.openhanded", 15);
                        M("tr.miserly", -15);
                    }
                    else if (arg == 1)
                    {
                        l.Add(new KeyValuePair<string, int>("Просьба о войске", -10));
                        M("tr.bold", 10);
                        M("tr.timid", -15);
                    }
                    else
                    {
                        l.Add(new KeyValuePair<string, int>("Поддержка притязания", -15));
                    }

                    break;
            }

            return l;
        }

        private static string SuccessRu(InteractionDef d)
        {
            switch (d.Id)
            {
                case "gift": return "Расположение вырастет: он запомнит дар";
                case "feast": return "Разлад отступит; двор запомнит пир";
                case "praise": return "Он доволен; его соперник уязвлён";
                case "confide": return "Разлад −20; дружба крепнет";
                case "teach_heir": return "+3 очка учения; нить с ребёнком теплее";
                case "task": return "Поручение исполнят с шансом по навыку";
                case "oath": return "10 лет клятвы: +5 расположения";
                case "rebuke": return "Он запомнит упрёк";
                case "banish": return "Он покинет двор";
                case "reconcile": return "Снимется самая тяжёлая обида";
                case "wergild": return "Кровь искуплена: вражда остынет";
                case "ask_help": return "Помощь будет; за ним Услуга";
                case "confess": return "Разлад отступит; духовник запомнит покаяние";
                case "coping": return "Отдушина снимет часть Разлада";
                default: return "Действие нрава: в нраве";
            }
        }

        /// <summary>Applies a validated action (command 51): payment, the roll, the outcome, memories, cooldown, price.</summary>
        public static bool Apply(World w, CharacterId author, InteractionDef d, CharacterId target, int arg, CharacterId hookOver)
        {
            CharacterId t = d.Self || d.Id == "feast" || d.Id == "coping" ? author : target;
            InteractionForecast f = Forecast(w, author, d, t, arg, hookOver);
            if (f.Gold > 0)
            {
                w.Rulers.Get(author).Gold -= Fx.FromInt(f.Gold);
            }

            if (f.Prestige > 0)
            {
                w.Rulers.Get(author).Prestige -= Fx.FromInt(f.Prestige);
            }

            w.Roleplay.SetCooldown(author, d.SelfCooldown ? CharacterId.None : t, CooldownWhat(d, w, arg), w.Date.AddDays(Math.Max(1, d.CooldownDays)));
            ActCost.Apply(w, author, f.Cost);
            w.RpLog.Metrics.Interactions++;
            bool ok = true;
            if (d.Consent)
            {
                HookRow? hook = hookOver == t ? Secrets.Usable(w, author, t) : null;
                if (hook != null)
                {
                    Secrets.Use(w, hook);
                }

                if (f.Verdict == "no")
                {
                    ok = false;
                }
                else if (f.Verdict == "unlikely")
                {
                    Rng rng = Rng.For(w.Seed, Rp.StreamAccept, Rp.PairKey(author, t), (ulong)w.Date.Days);
                    ok = rng.NextInt(1000) < f.ChancePermille;
                }
            }

            if (!ok)
            {
                w.RpLog.Metrics.InteractionsRefused++;
                Refused(w, author, d, t);
                if (author == Rp.Ruler(w))
                {
                    w.RpLog.Toast(w.Date, "refused", Rp.NameOf(w, t) + " не принял: " + d.LabelRu.ToLowerInvariant(), t);
                }

                return false;
            }

            Outcome(w, author, d, t, arg);
            if (author == Rp.Ruler(w) && d.Consent)
            {
                w.RpLog.Toast(w.Date, "accepted", Rp.NameOf(w, t) + " согласился: " + d.LabelRu.ToLowerInvariant(), t);
            }

            return true;
        }

        private static void Refused(World w, CharacterId author, InteractionDef d, CharacterId t)
        {
            switch (d.Id)
            {
                case "reconcile":
                    if (Rp.HasTrait(w, author, "tr.haughty"))
                    {
                        Rp.AddStress(w, author, 10);
                    }

                    break;
                case "ask_help":
                    Rp.AddMemory(w, author, t, MemoryKinds.K("refused_help"));
                    break;
                case "oath":
                    Rp.AddMemory(w, author, t, MemoryKinds.K("refused_help"), -1);
                    break;
            }
        }

        private static void Mem(World w, CharacterId holder, CharacterId subject, string kind, int? v = null) => Rp.AddMemory(w, holder, subject, MemoryKinds.K(kind), v);

        private static void Outcome(World w, CharacterId a, InteractionDef d, CharacterId t, int arg)
        {
            GameDate date = w.Date;
            RpCircle? circle = null;
            RpCircle Circle() => circle ??= RpCircle.Of(w, a);
            switch (d.Id)
            {
                case "gift":
                {
                    int g = GoldOf(w, d, t, arg);
                    if (w.Rulers.Contains(t))
                    {
                        w.Rulers.Get(t).Gold += Fx.FromInt(g);
                    }

                    Mem(w, t, a, GiftMemory(w, t, g));
                    break;
                }

                case "feast":
                {
                    int relief = Rp.HasTrait(w, a, "tr.sociable") ? 40 : 20;
                    if (Rp.HasTrait(w, a, "tr.solitary"))
                    {
                        Rp.AddStress(w, a, 15);
                    }
                    else
                    {
                        Rp.Relieve(w, a, relief);
                    }

                    int n = 0;
                    foreach (CharacterId c in Circle().All())
                    {
                        if (n >= 12)
                        {
                            break;
                        }

                        if (Rp.Adult(w, c))
                        {
                            Mem(w, c, a, "feasted");
                            n++;
                        }
                    }

                    break;
                }

                case "praise":
                    Mem(w, t, a, "praised");
                    foreach (BondRow b in w.Roleplay.Bonds.ToArray())
                    {
                        if ((b.A == t || b.B == t) && b.Kind == Rp.Rival)
                        {
                            Mem(w, b.Other(t), a, "passed_over");
                        }
                    }

                    break;
                case "confide":
                {
                    Rp.Relieve(w, a, 20);
                    BondRow? b = w.Roleplay.BondOf(a, t, Rp.Friend);
                    if (b != null)
                    {
                        b.Tension = (short)Math.Min(100, b.Tension + 15);
                        if (b.Tension >= 60)
                        {
                            Rp.AddBond(w, a, t, Rp.Confidant, b.Tension, b.Arc, b.Step + 1);
                        }
                    }

                    break;
                }

                case "teach_heir":
                {
                    ChildWeightsRow cw = w.Roleplay.EnsureChild(t);
                    cw.EduPoints = (byte)Math.Min(15, cw.EduPoints + 3);
                    PersonalityRow? pa = w.Roleplay.PersonalityOf(a);
                    int slot = Math.Max(0, Math.Min(2, arg));
                    if (pa != null && pa.Trait[slot] != PersonalityRow.NoTrait && pa.Trait[slot] < cw.Weight.Length)
                    {
                        cw.Weight[pa.Trait[slot]] += 10;
                    }

                    BondRow? kin = w.Roleplay.BondOf(a, t, Rp.Kin) ?? Rp.AddBond(w, a, t, Rp.Kin, 20, Rp.ArcIndex("kin"), 1);
                    if (kin != null)
                    {
                        kin.Tension = (short)Math.Min(100, kin.Tension + 5);
                    }

                    break;
                }

                case "task":
                {
                    ref CharacterRow r = ref w.Characters.Get(t);
                    int skill = arg == 0 ? r.Diplomacy : arg == 1 ? r.Stewardship : r.Intrigue;
                    int chance = RpMath.Clamp(30 + skill * 4, 10, 90);
                    Rng rng = Rng.For(w.Seed, Rp.StreamAccept, Rp.PairKey(a, t), (ulong)date.Days, 7);
                    Mem(w, t, a, "entrusted");
                    if (rng.NextInt(100) < chance)
                    {
                        if (arg == 0)
                        {
                            w.EnsureRuler(a).Prestige += Fx.FromInt(10);
                        }
                        else if (arg == 1)
                        {
                            CountyId cap = MK.Sim.War.WarQueries.Capital(w, a);
                            if (w.Counties.Contains(cap))
                            {
                                w.Events.CountyModifiers.Add(new MK.Sim.Events.CountyModifier { County = cap, Kind = MK.Sim.Events.CountyModifierKind.Control, Amount = 1, Until = LifeRules.AddMonths(date, 5), Source = Rp.Key("rp.task") });
                            }
                        }
                        else
                        {
                            foreach (SecretRow s in w.Roleplay.Secrets)
                            {
                                if (!s.Revealed && !s.IsKnownBy(a) && Circle().Contains(s.About))
                                {
                                    s.AddKnower(a);
                                    break;
                                }
                            }
                        }
                    }

                    break;
                }

                case "oath":
                    w.Roleplay.SetRegard(t, a, RegardKind.Oath, 5, date.AddYears(10));
                    Mem(w, t, a, "oath_sworn");
                    break;
                case "rebuke":
                    Mem(w, t, a, "rebuked");
                    break;
                case "banish":
                    w.Characters.Get(t).Court = CharacterId.None;
                    Mem(w, t, a, "banished");
                    foreach (CharacterId c in Circle().All())
                    {
                        if (c != t && LifeRules.AreCloseKin(w, c, t))
                        {
                            Mem(w, c, a, "insulted_kin");
                        }
                    }

                    break;
                case "reconcile":
                    DropWorst(w, t, a, -2);
                    BondRow? rival = w.Roleplay.BondOf(a, t, Rp.Rival);
                    if (rival != null && rival.Tension > -80)
                    {
                        w.Roleplay.Bonds.Remove(rival);
                    }

                    Mem(w, t, a, "reconciled");
                    break;
                case "wergild":
                {
                    if (w.Rulers.Contains(t))
                    {
                        w.Rulers.Get(t).Gold += Fx.FromInt(GoldOf(w, d, t, arg));
                    }

                    List<MemoryRow> m = w.Roleplay.Memories;
                    for (int i = w.Roleplay.FirstMemoryOf(t, a); i < m.Count && m[i].Holder == t && m[i].Subject == a; i++)
                    {
                        if (m[i].Valence <= -3)
                        {
                            m[i].Valence = -1;
                            break;
                        }
                    }

                    if (w.Roleplay.BondOf(a, t, Rp.Nemesis) != null)
                    {
                        Rp.RemoveBond(w, a, t, Rp.Nemesis);
                        Rp.AddBond(w, a, t, Rp.Rival, -40, Rp.ArcIndex("rivals"), 1, false);
                    }

                    Mem(w, t, a, "reconciled");
                    break;
                }

                case "ask_help":
                    if (arg == 0 && w.Rulers.Contains(t) && w.Rulers.Contains(a))
                    {
                        Fx give = Fx.FromInt(50);
                        if (w.Rulers.Get(t).Gold >= give)
                        {
                            w.Rulers.Get(t).Gold -= give;
                            w.Rulers.Get(a).Gold += give;
                        }
                    }

                    w.Roleplay.AddHook(t, a, false, date, 0);
                    Mem(w, a, t, "helped");
                    break;
                case "confess":
                {
                    int relief = 20;
                    if (Rp.HasTrait(w, a, "tr.devout"))
                    {
                        relief = 30;
                    }
                    else if (Rp.HasTrait(w, a, "tr.doubter"))
                    {
                        relief = 10;
                    }

                    Rp.Relieve(w, a, relief);
                    Mem(w, t, a, "penance");
                    break;
                }

                case "coping":
                    Rp.AddStress(w, a, -30, true);
                    break;
                default:
                    TraitAction(w, a, d, t);
                    break;
            }
        }

        private static void DropWorst(World w, CharacterId holder, CharacterId subject, int floor)
        {
            List<MemoryRow> m = w.Roleplay.Memories;
            int worst = -1;
            for (int i = w.Roleplay.FirstMemoryOf(holder, subject); i < m.Count && m[i].Holder == holder && m[i].Subject == subject; i++)
            {
                if (m[i].Valence < 0 && m[i].Valence >= floor && (worst < 0 || m[i].Valence < m[worst].Valence))
                {
                    worst = i;
                }
            }

            if (worst >= 0)
            {
                m.RemoveAt(worst);
            }
        }

        private static void TraitAction(World w, CharacterId a, InteractionDef d, CharacterId t)
        {
            GameDate date = w.Date;
            Rng rng = Rng.For(w.Seed, Rp.StreamAccept, Rp.PairKey(a, t), (ulong)date.Days, 11);
            RpCircle circle = RpCircle.Of(w, a);
            switch (d.Trait)
            {
                case "tr.bold":
                    Rp.Relieve(w, a, 15);
                    foreach (CharacterId c in circle.Court)
                    {
                        if (Rp.Adult(w, c) && !w.Characters.Get(c).IsFemale)
                        {
                            Mem(w, c, a, "fought_beside");
                            break;
                        }
                    }

                    if (!Rp.HasTrait(w, a, "tr.huntsman") && rng.NextInt(100) < 10)
                    {
                        ref CharacterRow r = ref w.Characters.Get(a);
                        r.Health = r.Health - Fx16.FromInt(1) < Fx16.Zero ? Fx16.Zero : r.Health - Fx16.FromInt(1);
                    }

                    break;
                case "tr.timid":
                    w.Roleplay.EnsureInner(a).GuardUntil = date.AddYears(2);
                    break;
                case "tr.openhanded":
                {
                    int n = 0;
                    foreach (CharacterId c in circle.All())
                    {
                        if (n++ >= 12)
                        {
                            break;
                        }

                        Mem(w, c, a, "gift");
                    }

                    foreach (CharacterId v in circle.Vassals)
                    {
                        w.Roleplay.SetRegard(v, a, RegardKind.Largesse, 5, date.AddYears(2));
                    }

                    break;
                }

                case "tr.miserly":
                    if (rng.NextInt(100) < w.Characters.Get(a).Stewardship * 4)
                    {
                        Secrets.Create(w, t, SecretKinds.Theft).AddKnower(a);
                        Mem(w, t, a, "fined");
                    }
                    else
                    {
                        w.EnsureRuler(a).Gold += Fx.FromInt(20);
                    }

                    break;
                case "tr.meek":
                {
                    HookRow? h = w.Roleplay.HookOf(a, t);
                    if (h != null)
                    {
                        w.Roleplay.Hooks.Remove(h);
                    }

                    Mem(w, t, a, "pardoned");
                    Rp.Relieve(w, a, 15);
                    break;
                }

                case "tr.irascible":
                    Rp.Relieve(w, a, 20);
                    Mem(w, t, a, "rebuked");
                    foreach (CharacterId c in circle.All())
                    {
                        if (c != t && LifeRules.AreCloseKin(w, c, t))
                        {
                            Mem(w, c, a, "insulted_kin");
                            break;
                        }
                    }

                    break;
                case "tr.straight":
                    if (Rp.HasTrait(w, t, "tr.straight") || Rp.HasTrait(w, t, "tr.meek"))
                    {
                        DropWorst(w, t, a, -2);
                        Mem(w, t, a, "reconciled");
                    }
                    else
                    {
                        Rp.AddBond(w, a, t, Rp.Rival, -30, Rp.ArcIndex("rivals"), 1);
                    }

                    break;
                case "tr.sly":
                    if (rng.NextInt(100) < 70)
                    {
                        foreach (CharacterId c in circle.All())
                        {
                            if (c != t)
                            {
                                Mem(w, c, t, "rumour");
                                break;
                            }
                        }
                    }
                    else
                    {
                        Mem(w, t, a, "scheme_discovered");
                    }

                    break;
                case "tr.industrious":
                {
                    CountyId cap = MK.Sim.War.WarQueries.Capital(w, a);
                    if (w.Counties.Contains(cap))
                    {
                        w.Events.CountyModifiers.Add(new MK.Sim.Events.CountyModifier { County = cap, Kind = MK.Sim.Events.CountyModifierKind.Control, Amount = 1, Until = LifeRules.AddMonths(date, 5), Source = Rp.Key("rp.trait.industrious") });
                    }

                    break;
                }

                case "tr.idle":
                    Rp.Relieve(w, a, 25);
                    break;
                case "tr.clement":
                    Mem(w, t, a, "spared_me");
                    break;
                case "tr.pitiless":
                {
                    Mem(w, t, a, "fined");
                    CountyId cap = MK.Sim.War.WarQueries.Capital(w, a);
                    if (w.Counties.Contains(cap))
                    {
                        w.Events.CountyModifiers.Add(new MK.Sim.Events.CountyModifier { County = cap, Kind = MK.Sim.Events.CountyModifierKind.Control, Amount = 1, Until = LifeRules.AddMonths(date, 5), Source = Rp.Key("rp.trait.pitiless") });
                    }

                    break;
                }

                case "tr.modest":
                    w.EnsureRuler(a).Piety += Fx.FromInt(20);
                    Rp.Relieve(w, a, 15);
                    foreach (CharacterId c in circle.Clergy)
                    {
                        Mem(w, c, a, "penance");
                    }

                    break;
                case "tr.haughty":
                    w.EnsureRuler(a).Prestige += Fx.FromInt(20);
                    Mem(w, t, a, "rebuked");
                    if (Rp.HasTrait(w, t, "tr.haughty"))
                    {
                        Rp.AddBond(w, a, t, Rp.Rival, -30, Rp.ArcIndex("rivals"), 1);
                    }

                    break;
                case "tr.devout":
                    Rp.Relieve(w, a, 20);
                    w.EnsureRuler(a).Piety += Fx.FromInt(15);
                    w.Roleplay.EnsureInner(a).NoFeastUntil = date.AddDays(30);
                    break;
                case "tr.doubter":
                {
                    ref CharacterRow r = ref w.Characters.Get(a);
                    if (r.Learning < 30)
                    {
                        r.Learning++;
                    }

                    if (Rp.HasTrait(w, t, "tr.devout") && rng.NextInt(100) < 30)
                    {
                        Mem(w, t, a, "defied_bishop");
                    }

                    break;
                }

                case "tr.sociable":
                    Rp.Relieve(w, a, 10);
                    Mem(w, t, a, "feasted");
                    if (HasMemory(w, t, a, "feasted") && CountMemory(w, t, a, "feasted") >= 2 && Rp.AnyBond(w, a, t) == null)
                    {
                        Rp.AddBond(w, a, t, Rp.Friend, 30, Rp.ArcIndex("sworn"), 1);
                    }

                    break;
                default:
                    Rp.Relieve(w, a, 25);
                    w.Roleplay.EnsureInner(a).NoFeastUntil = date.AddDays(60);
                    break;
            }
        }

        private static int CountMemory(World w, CharacterId holder, CharacterId subject, string kind)
        {
            int k = MemoryKinds.IndexOf(kind);
            int n = 0;
            List<MemoryRow> m = w.Roleplay.Memories;
            for (int i = w.Roleplay.FirstMemoryOf(holder, subject); i < m.Count && m[i].Holder == holder && m[i].Subject == subject; i++)
            {
                if (m[i].Kind == k)
                {
                    n++;
                }
            }

            return n;
        }
    }
}
