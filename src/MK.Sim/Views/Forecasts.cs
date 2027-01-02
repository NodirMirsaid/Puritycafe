using System;
using System.Collections.Generic;
using MK.Core;
using MK.Core.Entities;
using MK.Sim.Balance;
using MK.Sim.Economy;
using MK.Sim.State;
using MK.Sim.War;
using MK.Sim.Works;

namespace MK.Sim.Views
{
    /// <summary>
    /// Forecasts of the prototype (17 §4.1 S4, S5, S11): construction quotes with the refusal, effects and payback, the burh sheet,
    /// siege days. Read-only, outside the hash: the same rules the commands check, so «Строить» is active exactly when the command passes.
    /// </summary>
    public static class Forecasts
    {
        /// <summary>Reference besiegers of the sheets (16 §2.3.2 examples: 2 000 men, Меч 10, no engines).</summary>
        public const int ReferenceMen = 2000;

        /// <summary>Martial of the reference commander.</summary>
        public const int ReferenceMartial = 10;

        private static readonly Dictionary<string, string> RefusalRu = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["NoGold"] = "Не хватает золота на задаток",
            ["QueueFull"] = "Все места для строек заняты: новую можно начать, когда закончится одна из идущих",
            ["NeedInnovation"] = "Нужно новшество",
            ["NeedPlace"] = "Место не подходит",
            ["NeedRiver"] = "Нужна река",
            ["EnemyInCounty"] = "В графстве враг",
            ["NotOwner"] = "Не ваш удел",
            ["MaxLevel"] = "Высший уровень",
            ["NoSuchConstruction"] = "Нет такой стройки",
            ["NoFreeSlot"] = "Нет места для поселения",
            ["PlaceNotAttested"] = "Места нет в росписи",
            ["NotBurh"] = "Это не бург",
            ["OutOfRange"] = "Число вне пределов",
            ["PlanFull"] = "План полон",
            ["NoSuchHolding"] = "Нет такого поселения",
            ["AlreadyBuilding"] = "Здесь уже строят",
            ["NeedEra"] = "Откроется в следующей эпохе",
            ["NoBuildingSlot"] = "Нет свободного слота",
            ["NeedDevelopment"] = "Мало Обжитости",
            ["GreatWorkOnly"] = "Место Великой стройки",
            ["NotEligible"] = "Здесь так не строят",
            ["BadTarget"] = "Неверная цель",
        };

        /// <summary>«Здесь так не строят» с причиной (UAT BUILD-09): не тот род владения, не та эпоха или предел на державу.</summary>
        private static string NotEligibleRu(World world, BalanceTables b, CharacterId ruler, HoldingId holding, int line)
        {
            if (line < 0 || line >= b.Buildings.Count)
            {
                return RefusalText("NotEligible");
            }

            BuildingDef bd = b.Buildings[line];
            HoldingKind kind = world.Holdings.Get(holding).Kind;
            if (!bd.CanBuildIn(kind))
            {
                var kinds = new List<string>();
                foreach (HoldingKind k in BuildKinds)
                {
                    if (bd.CanBuildIn(k))
                    {
                        kinds.Add(KindRu(k));
                    }
                }

                return kinds.Count > 0 ? "Здесь так не строят — только в поселениях: " + string.Join(", ", kinds) : RefusalText("NotEligible");
            }

            if (line == b.Works.MintLine && Construction.MintsOf(world, b, ruler) >= b.Works.MintMaxPerRealm)
            {
                return "Монетных дворов в державе — не больше " + b.Works.MintMaxPerRealm.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            return "В эту эпоху такого ещё не строят";
        }

        private static readonly HoldingKind[] BuildKinds = { HoldingKind.Castle, HoldingKind.Town, HoldingKind.Temple, HoldingKind.Hillfort };

        /// <summary>One-line Russian text of a refusal code.</summary>
        public static string RefusalText(string? code) => code != null && RefusalRu.TryGetValue(code, out string? t) ? t : string.Empty;

        /// <summary>Quote of the next level of <paramref name="line"/> in <paramref name="holding"/> for <paramref name="ruler"/> (S4).</summary>
        public static BuildQuoteView BuildQuote(World world, BalanceTables b, CharacterId ruler, HoldingId holding, int line)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            var v = new BuildQuoteView { Line = line, Holding = holding.Packed };
            BuildRefusal plan = Construction.CheckPlan(world, b, ruler, holding, line);
            v.PlanAllowed = plan == BuildRefusal.None;
            v.PlanReasonRu = v.PlanAllowed ? null : PlanRefusalRu(b, plan);
            BuildRefusal r = Construction.CheckBuild(world, b, ruler, holding, line, out BuildQuote q);
            if (!world.Holdings.Contains(holding) || line < 0 || line >= b.Buildings.Count)
            {
                v.Refusal = Construction.Code(r) ?? string.Empty;
                v.RefusalRu = RefusalText(v.Refusal);
                return v;
            }

            if (q.Months == 0)
            {
                q = Construction.QuoteBuild(world, b, ruler, holding, line);
            }

            ref HoldingRow h = ref world.Holdings.Get(holding);
            Fill(v, q, r);
            if (r == BuildRefusal.AlreadyBuilding)
            {
                // UAT BUILD-09: «Здесь уже строят» — общая причина владения; если сама линия здесь не строится,
                // игрок видит её собственный отказ, а не цену, будто её можно заказать потом.
                BuildRefusal own = Construction.CheckTarget(world, b, ruler, holding, line, true);
                if (own != BuildRefusal.None && own != BuildRefusal.NoGold && own != BuildRefusal.QueueFull && own != BuildRefusal.EnemyInCounty)
                {
                    v.Refusal = Construction.Code(own) ?? v.Refusal;
                    v.RefusalRu = RefusalText(v.Refusal);
                }
            }

            if (v.Refusal == "NotEligible")
            {
                v.RefusalRu = NotEligibleRu(world, b, ruler, holding, line);
            }

            v.NameRu = LevelName(b, line, q.Level);
            for (int lv = Math.Max(1, q.Level); lv <= BuildingDef.MaxLevel && v.LockRu.Length == 0; lv++)
            {
                LevelSlice? slice = b.Works.Level(line, lv);
                if (slice != null && slice.RequiresInnovation >= 0 && slice.RequiresInnovation < b.Works.Innovations.Defs.Count
                    && !Construction.Knows(world, b, ruler, slice.RequiresInnovation))
                {
                    InnovationDef d = b.Works.Innovations.Defs[slice.RequiresInnovation];
                    v.LockRu = LevelName(b, line, lv) + ": нужно новшество «" + d.NameRu + "»"
                        + (d.ExpectedYear > 0 ? ", ожидается ≈ " + (d.ExpectedYear / 10 * 10).ToString(System.Globalization.CultureInfo.InvariantCulture) + "-е" : string.Empty);
                }
            }

            if (r == BuildRefusal.NeedInnovation)
            {
                v.Refusal = Construction.Reason(world, b, r, holding, line) ?? v.Refusal;
                int colon = v.Refusal.IndexOf(':');
                int inn = colon > 0 ? b.Works.Innovations.IndexOf(v.Refusal.Substring(colon + 1)) : -1;
                if (inn >= 0)
                {
                    v.RefusalRu = "Нужно новшество «" + b.Works.Innovations.Defs[inn].NameRu + "»";
                }
            }
            Fx gain = AutoBuild.Gain(b, h, world.Counties.Get(h.County), line);
            if (gain > Fx.Zero)
            {
                ref CountyRow c = ref world.Counties.Get(h.County);
                Fx yearly = gain * EconomyMath.ControlFactor(c) * 12;
                v.PaybackYears = (q.Price / yearly).ToString(1);
                v.EffectsRu.Add("Налог +" + Ru(gain, 2) + " зол./мес");
            }

            LevelSlice? s = b.Works.Level(line, q.Level);
            if (s != null)
            {
                Effects(v.EffectsRu, s);
            }

            if (b.Buildings[line].DevelopmentGrowthPerLevel > Fx.Zero)
            {
                v.EffectsRu.Add("Рост Обжитости +" + Ru(b.Buildings[line].DevelopmentGrowthPerLevel * q.Level, 2) + " в год");
            }

            v.ArmyRu = ArmyRu(world, b, holding, line, q.Level);

            return v;
        }

        /// <summary>Quote of founding a holding on site <paramref name="site"/> (S3 «Основать»).</summary>
        public static BuildQuoteView FoundQuote(World world, BalanceTables b, CharacterId ruler, int site)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            var v = new BuildQuoteView { Line = -1, PlanReasonRu = "Основание в план не кладут" };
            BuildRefusal r = Construction.CheckFound(world, b, ruler, site, out BuildQuote q);
            if (q.Months == 0 && world.Sites.Get(site) != null)
            {
                q = Construction.QuoteFound(world, b, site);
            }

            Fill(v, q, r);
            SiteDef? def = world.Sites.Get(site);
            v.NameRu = def != null ? def.NameRu : string.Empty;
            if (def != null)
            {
                v.EffectsRu.Add("Новое поселение: " + KindRu(def.Kind) + ", налог +" + Ru(b.Holding(def.Kind).Tax, 2) + " зол./мес");
            }

            return v;
        }

        // CheckPlan says AlreadyBuilding only for an entry that is in the plan already.
        private static string PlanRefusalRu(BalanceTables b, BuildRefusal r)
        {
            switch (r)
            {
                case BuildRefusal.AlreadyBuilding: return "Уже в плане";
                case BuildRefusal.PlanFull: return "План полон (" + b.Works.PlanSize.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";
                default:
                    {
                        string t = RefusalText(Construction.Code(r));
                        return t.Length > 0 ? t : "Сейчас нельзя";
                    }
            }
        }

        private static void Fill(BuildQuoteView v, in BuildQuote q, BuildRefusal r)
        {
            v.Allowed = r == BuildRefusal.None;
            v.Refusal = Construction.Code(r) ?? string.Empty;
            v.RefusalRu = RefusalText(v.Refusal);
            v.Level = q.Level;
            v.Price = q.Price.RoundToInt();
            v.Deposit = q.Deposit.RoundToInt();
            v.Monthly = q.Monthly.ToString(2);
            v.Months = q.Months;
            v.ReadyOn = q.Months > 0 ? q.ReadyOn.ToString() : string.Empty;
        }

        private static void Effects(List<string> lines, LevelSlice s)
        {
            if (s.FortU > Fx.Zero)
            {
                lines.Add(s.Burh ? "Укрепления бурга: сила " + Ru(s.FortU, s.FortU == Fx.FromInt(s.FortU.FloorToInt()) ? 0 : 1) + ", а с людьми на стенах — больше" : "Укрепления: сила " + Ru(s.FortU, s.FortU == Fx.FromInt(s.FortU.FloorToInt()) ? 0 : 1));
            }

            if (s.Garrison > 0)
            {
                lines.Add("Гарнизон " + s.Garrison);
            }

            if (s.LevyPct > Fx.Zero)
            {
                lines.Add("Ополчение +" + (s.LevyPct * 100).RoundToInt() + " %");
            }

            if (s.Supply > 0)
            {
                lines.Add("Снабжение +" + s.Supply);
            }

            if (s.Piety > Fx.Zero)
            {
                lines.Add("Благочестие +" + Ru(s.Piety, 2) + " в месяц");
            }

            if (s.DomainIncomePct > Fx.Zero)
            {
                lines.Add("Доход удела +" + (s.DomainIncomePct * 100).RoundToInt() + " %");
            }

            if (s.InnovationPct > Fx.Zero)
            {
                lines.Add("Новшества быстрее на " + (s.InnovationPct * 100).RoundToInt() + " %");
            }

            if (s.MarchSpeedPct > Fx.Zero)
            {
                lines.Add("Марш быстрее на " + (s.MarchSpeedPct * 100).RoundToInt() + " %");
            }

            if (s.RaidDevLossMult < Fx.One)
            {
                lines.Add("Потери Обжитости от набега ×" + Ru(s.RaidDevLossMult, 2));
            }
        }

        private static readonly string[] FieldWhereRu = { "слева", "в Середине", "справа" };

        /// <summary>«слева», «в Середине», «справа» — a column of the field (0–2) as part of a phrase.</summary>
        public static string FieldWhere(int col) => FieldWhereRu[col];

        /// <summary>
        /// «Для войска» (24 §4.3): what the level gives the Колонны, by the rules that are really counted — the field of the county
        /// (<see cref="FieldWorks.Field"/>) and the levy of the shire (<see cref="Fortifications.LevyPercent"/>). Null when it gives
        /// them nothing: nothing is promised that no battle would show.
        /// </summary>
        public static string? ArmyRu(World world, BalanceTables b, HoldingId holding, int line, int level)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            if (!world.Holdings.Contains(holding) || line < 0 || line >= b.Buildings.Count || level < 1 || level > BuildingDef.MaxLevel)
            {
                return null;
            }

            HoldingRow h = world.Holdings.Get(holding);
            var parts = new List<string>();
            LineRules? rules = b.War?.Line;
            if (rules != null && world.Counties.Contains(h.County))
            {
                var tiles = new byte[LineRules.MaxColumns];
                var before = new byte[LineRules.MaxColumns];
                var after = new byte[LineRules.MaxColumns];
                FieldWorks.Field(world, rules, h.County, default, tiles, before);
                FieldWorks.Field(world, rules, h.County, FieldPlan.OfBuilding(holding, line, level), tiles, after);
                string field = FieldChangeRu(rules.Ground, tiles, before, after);
                if (field.Length > 0)
                {
                    parts.Add(field);
                }
            }

            int now = Construction.LevelOf(h, line);
            Fx levy = (b.Works.Level(line, level)?.LevyPct ?? Fx.Zero) - (now > 0 ? b.Works.Level(line, now)?.LevyPct ?? Fx.Zero : Fx.Zero);
            if (levy > Fx.Zero)
            {
                parts.Add("Ополчение края +" + (levy * 100).RoundToInt().ToString(System.Globalization.CultureInfo.InvariantCulture) + " %");
            }

            return parts.Count == 0 ? null : string.Join(". ", parts);
        }

        /// <summary>
        /// The change of a field in words: «Вал в Середине: обороне +1, врагу тесно». Only what the defence gains is named; a cell
        /// whose rule stays the same (a Вал that becomes a part of a Бург) is not. Empty — nothing is gained.
        /// </summary>
        public static string FieldChangeRu(LineGround ground, byte[] tiles, byte[] before, byte[] after)
        {
            if (ground is null || tiles is null || before is null || after is null)
            {
                throw new ArgumentNullException(ground is null ? nameof(ground) : tiles is null ? nameof(tiles) : before is null ? nameof(before) : nameof(after));
            }

            var parts = new List<string>();
            for (int c = 0; c < tiles.Length; c++)
            {
                if (after[c] == LineField.NoWork || after[c] == before[c])
                {
                    continue;
                }

                LineTileDef tile = ground.Tiles[tiles[c]];
                LineWorkDef work = ground.Works[after[c]];
                LineWorkDef rule = LineField.Rule(ground, work);
                LineWorkDef? old = before[c] == LineField.NoWork ? null : LineField.Rule(ground, ground.Works[before[c]]);
                var gains = new List<string>();
                int place = Math.Min(ground.PlaceCap, tile.Place + rule.Place) - Math.Min(ground.PlaceCap, tile.Place + (old?.Place ?? 0));
                if (place > 0)
                {
                    gains.Add("обороне +" + place.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }

                if (rule.TightCap != 0 && (old?.TightCap ?? 0) == 0)
                {
                    gains.Add("врагу тесно");
                }

                if ((rule.DefenderGoodSignRounds & ~(old?.DefenderGoodSignRounds ?? 0)) != 0)
                {
                    gains.Add("обороне легче отбиться");
                }

                if (rule.OwnerIgnoresFord && !(old?.OwnerIgnoresFord ?? false))
                {
                    gains.Add("брод вам не помеха");
                }

                if (gains.Count > 0)
                {
                    parts.Add(work.NameRu + " " + FieldWhereRu[c] + ": " + string.Join(", ", gains));
                }
            }

            return string.Join("; ", parts);
        }

        /// <summary>Siege of <paramref name="county"/> by <paramref name="men"/> (16 §2.3.2), the Marshal's «Укрепить рубеж» included.</summary>
        public static SiegeForecastView Siege(World world, BalanceTables b, CountyId county, int men, bool engines, int martial)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            Fx u = Fortifications.CountyU(world, b, county);
            bool marshal = Council.TaskActiveOn(world, b, Construction.CountyHolder(world, county), CouncilSeatKind.Marshal, CouncilTask.Defend, county);
            return new SiegeForecastView
            {
                U = u.ToString(2),
                Garrison = Fortifications.CountyGarrison(world, b, county),
                Days = Fortifications.SiegeDays(b, u, men, engines, martial, marshal).RoundToInt(),
                NoWalls = u <= Fx.Zero,
            };
        }

        /// <summary>Burh sheet of <paramref name="holding"/> (S5); with <paramref name="hides"/> ≥ 0 the slider position is previewed.</summary>
        public static BurhView Burh(World world, BalanceTables b, HoldingId holding, int hides) => Burh(world, b, holding, hides, false);

        /// <summary>
        /// <see cref="Burh(World, BalanceTables, HoldingId, int)"/>; with <paramref name="assumeWalls"/> a holding without burh walls is
        /// previewed as if the rampart and palisade were built (V-05, play/fix: «5 → 14 → 57» instead of «5 → 5»).
        /// </summary>
        public static BurhView Burh(World world, BalanceTables b, HoldingId holding, int hides, bool assumeWalls)
        {
            if (world is null || b is null)
            {
                throw new ArgumentNullException(world is null ? nameof(world) : nameof(b));
            }

            HoldingRow h = world.Holdings.Get(holding);
            if (assumeWalls && !Construction.HasBurh(world, b, h) && b.Works.WallsLine >= 0)
            {
                int at = Construction.SlotOf(h, b.Works.WallsLine);
                for (int s = 0; at < 0 && s < HoldingRow.BuildingSlots; s++)
                {
                    at = (h.GetBuilding(s) & 0xFF) == 0 ? s : -1;
                }

                if (at >= 0)
                {
                    h.SetBuilding(at, HoldingRow.PackBuilding(b.Works.WallsLine, 2));
                }
            }

            if (hides >= 0)
            {
                h.BurhHides = (ushort)Math.Min(hides, Construction.BurhHidesOf(world, b, h));
            }

            Fx u = Fortifications.HoldingU(world, b, h);
            int garrison = Fortifications.HoldingGarrison(world, b, h);
            int levyAll = b.War != null ? (WarMath.CountyLevyRaw(world, b, b.War, h.County)).RoundToInt() : 0;
            int burhMen = Construction.HasBurh(world, b, h) ? Fortifications.BurhGarrison(b, h) : 0;
            Fx old = Construction.IsRoman(world, h) ? b.Works.RomanTownU : Fx.Zero;
            return new BurhView
            {
                Holding = holding.Packed,
                Hides = h.BurhHides,
                HidesListed = Construction.BurhHidesOf(world, b, h),
                Completeness = Fortifications.Completeness(world, b, h).ToString(2),
                U = u.ToString(2),
                Garrison = garrison,
                FieldLevyBefore = levyAll,
                FieldLevyAfter = Math.Max(0, levyAll - (b.Works.BurhFieldLevyShare * burhMen).RoundToInt()),
                SiegeDaysBefore = Fortifications.SiegeDays(b, old, ReferenceMen, false, ReferenceMartial, false).RoundToInt(),
                SiegeDaysAfter = Fortifications.SiegeDays(b, u, ReferenceMen, false, ReferenceMartial, false).RoundToInt(),
                Upkeep = (b.Works.BurhUpkeepPerMan * burhMen).ToString(2),
            };
        }

        /// <summary>Name of a level (slice name, else «line, ур. N»).</summary>
        public static string LevelName(BalanceTables b, int line, int level)
        {
            if (b is null)
            {
                throw new ArgumentNullException(nameof(b));
            }

            LevelSlice? s = b.Works.Level(line, level);
            if (s != null && s.NameRu.Length > 0)
            {
                return s.NameRu;
            }

            return LineName(b, line) + ", ур. " + level;
        }

        /// <summary>Name of a line.</summary>
        public static string LineName(BalanceTables b, int line)
        {
            if (b is null)
            {
                throw new ArgumentNullException(nameof(b));
            }

            LineSlice? s = line >= 0 && line < b.Works.Lines.Length ? b.Works.Lines[line] : null;
            return s != null && s.NameRu.Length > 0 ? s.NameRu : line >= 0 && line < b.Buildings.Count ? b.Buildings[line].Id : string.Empty;
        }

        /// <summary>Russian name of a holding type.</summary>
        public static string KindRu(HoldingKind k)
        {
            switch (k)
            {
                case HoldingKind.Castle: return "усадьба";
                case HoldingKind.Town: return "торг";
                case HoldingKind.Temple: return "обитель";
                case HoldingKind.Hillfort: return "городище";
                case HoldingKind.Camp: return "стан";
                default: return string.Empty;
            }
        }

        /// <summary>A number with a decimal comma.</summary>
        public static string Ru(Fx v, int decimals) => v.ToString(decimals).Replace('.', ',');
    }
}
