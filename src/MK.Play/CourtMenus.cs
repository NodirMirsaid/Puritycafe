using System;
using System.Collections.Generic;
using System.Globalization;
using MK.Core;
using MK.Core.Entities;
using MK.Sim;
using MK.Sim.Commands;
using MK.Sim.Economy;
using MK.Sim.Life;
using MK.Sim.Roleplay;
using MK.Sim.State;
using MK.Sim.Views;
using MK.Sim.Views.WarViews;
using MK.Sim.War;
using MK.Sim.Works;

namespace MK.Play
{
    /// <summary>
    /// The court menus (20 §5–§6): S29 «Дипломатия» (<c>diplomacy</c>, <c>alliance_quote</c>) and S30 «Замыслы»
    /// (<c>rp.intrigue</c>, <c>rp.scheme_targets</c>). Pure reads outside the world hash. A refusal always comes from the check
    /// of the command itself; every key of the contract (20 §8.3) is written, a missing value is null.
    /// </summary>
    public sealed partial class Session
    {
        private const string OpenEndedRu = "без срока — пока не бросите";
        private const int TruceSoonDays = 183;

        // Opinion of a friend (18 §5.1, reason 6: RoleplayOpinion).
        private const int FriendOpinion = 40;

        // Names of 03 §6.1–§6.2 and §7 for the ids the packs use; the screen writes «вера: единая церковь · обычай: англосаксонский».
        private static readonly Dictionary<string, string> FaithRu = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["chr_united"] = "единая церковь",
            ["chr_latin"] = "латинская церковь",
            ["chr_greek"] = "греческая церковь",
            ["norse"] = "северное язычество",
        };

        private static readonly Dictionary<string, string> CultureRu = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["anglo_saxon"] = "англосаксонский",
            ["norse_danish"] = "датский",
            ["norse_gaelic"] = "норвежско-гэльский",
            ["pictish_gaelic"] = "пиктский и гэльский",
            ["cumbric"] = "кумбрийский",
            ["welsh"] = "валлийский",
            ["cornish"] = "корнский",
            ["irish"] = "ирландский",
            ["anglo_danish"] = "англо-датский",
            ["scottish_gaelic"] = "гэльский",
            ["norman"] = "нормандский",
            ["norwegian"] = "норвежский",
            ["danish"] = "датский",
            ["breton"] = "бретонский",
            ["frankish"] = "франкский",
        };

        // The wars «Как напасть?» names first: the ones that rest on a right, then the bare ones.
        private static readonly CasusBelli[] CbOrder = { CasusBelli.DeJure, CasusBelli.Claim, CasusBelli.Retaliation, CasusBelli.HolyWar, CasusBelli.Subjugation, CasusBelli.Conquest };

        private static string Signed(int v) => v > 0 ? "+" + Ru.Int(v) : v < 0 ? "−" + Ru.Int(-v) : "0";

        private static string? NameOfId(IReadOnlyList<string> ids, ushort oneBased, Dictionary<string, string> names)
            => oneBased >= 1 && oneBased <= ids.Count && names.TryGetValue(ids[oneBased - 1], out string? ru) ? ru : null;

        // ------------------------------------------------------------------ diplomacy (S29)

        private sealed class RulerEntry
        {
            public CharacterId Id;
            public string Group = "far";
            public int Order = 3;
            public int Opinion;
            public bool Borders;
            public bool BySea;
            public bool Host;
            public bool Grievance;
            public WarId War = WarId.None;
            public string? AllianceWhy;
            public GameDate TruceUntil;
            public bool HasTruce;
            public readonly List<CountyId> Counties = new List<CountyId>();
        }

        /// <summary>Every independent ruler but the player, in the groups and the order of 20 §5.2.</summary>
        private List<RulerEntry> DiplomacyRulers()
        {
            World w = World;
            CharacterId host = HostTop();
            var list = new List<RulerEntry>();
            var byId = new Dictionary<ulong, RulerEntry>();
            void Add(CharacterId id)
            {
                if (id.IsNone || id == Player || byId.ContainsKey(id.Packed) || !WarQueries.IsLiving(w, id))
                {
                    return;
                }

                var e = new RulerEntry { Id = id };
                byId.Add(id.Packed, e);
                list.Add(e);
            }

            foreach (CharacterId id in WarExt.IndependentRulers(w))
            {
                Add(id);
            }

            Add(host);
            foreach (CountyId c in w.Counties)
            {
                CharacterId h = WarQueries.CountyHolder(w, c);
                if (!h.IsNone && w.Characters.Contains(h) && byId.TryGetValue(WarQueries.TopLiege(w, h).Packed, out RulerEntry? e))
                {
                    e.Counties.Add(c);
                }
            }

            foreach (RulerEntry e in list)
            {
                e.Opinion = OpinionOf(e.Id, Player);
                e.Borders = WarDiplomacy.BordersRealms(w, Player, e.Id);
                e.BySea = e.Borders && !WarDiplomacy.BordersRealms(w, Player, e.Id, true);
                e.Host = e.Id == host;
                e.War = WarQueries.EnemyWar(w, Player, e.Id);
                e.AllianceWhy = new ProposeAllianceCommand(Player, e.Id).Validate(w, Balance);
                foreach (Grievance g in w.Wars.Ext.Grievances)
                {
                    e.Grievance |= g.Victim == Player && g.Raider == e.Id && g.Until > w.Date;
                }

                foreach (Truce t in w.Wars.Truces)
                {
                    if (t.Until > w.Date && ((t.A == Player && t.B == e.Id) || (t.A == e.Id && t.B == Player)) && (!e.HasTruce || t.Until > e.TruceUntil))
                    {
                        e.HasTruce = true;
                        e.TruceUntil = t.Until;
                    }
                }

                (e.Group, e.Order) = Relation(e.Id) == "ally" ? ("ally", 0)
                    : !e.War.IsNone || e.Opinion <= -20 || e.Grievance || e.Host ? ("foe", 1)
                    : e.Borders ? ("neighbour", 2) : ("far", 3);
            }

            list.Sort((a, b) =>
            {
                if (a.Order != b.Order)
                {
                    return a.Order.CompareTo(b.Order);
                }

                // Foes: those at war with us first, then the worst disposed; the others from the best disposed.
                if (a.Order == 1 && a.War.IsNone != b.War.IsNone)
                {
                    return a.War.IsNone ? 1 : -1;
                }

                int op = a.Order == 1 ? a.Opinion.CompareTo(b.Opinion) : b.Opinion.CompareTo(a.Opinion);
                return op != 0 ? op : a.Id.Packed.CompareTo(b.Id.Packed);
            });
            return list;
        }

        /// <summary>The opinion the alliance check itself uses (05 §15.3, 18 §14.4).</summary>
        private int OpinionOf(CharacterId from, CharacterId to)
            => Rules != null ? WarExt.Of(World, Balance, Rules).Opinion(World, from, to) : World.RoleplayEnabled ? RoleplayOpinion.Total(World, from, to) : 0;

        private void QDiplomacy(JsonOut o)
        {
            World w = World;
            List<RulerEntry> rulers = DiplomacyRulers();
            int truces = 0;
            int allies = 0;
            bool dot = false;
            foreach (RulerEntry e in rulers)
            {
                truces += e.HasTruce ? 1 : 0;
                allies += AllianceWith(e.Id, out _, out _) ? 1 : 0;
                dot |= e.AllianceWhy == null || (e.HasTruce && e.TruceUntil.Days - w.Date.Days <= TruceSoonDays);
            }

            var ours = new List<WarId>();
            var others = new List<WarId>();
            foreach (WarId id in w.Wars.Wars)
            {
                (WarQueries.SideOf(w, id, Player) != WarSide.None ? ours : others).Add(id);
            }

            o.Obj();
            if (SeatPerson(o, "envoy", CouncilSeatKind.Envoy))
            {
                o.End();
            }

            o.Key("summary").Obj().Prop("wars", ours.Count).Prop("allies", allies).Prop("truces", truces).End();
            o.Key("ourWars").Arr();
            foreach (WarId id in ours)
            {
                WarRow row = w.Wars.Wars.Get(id);
                WarSide side = WarQueries.SideOf(w, id, Player);
                CharacterId enemy = side == WarSide.Attacker ? row.Defender : row.Attacker;
                o.Obj().Prop("id", H(id.Packed)).Prop("nameRu", WarTitle(row)).Prop("enemyRu", SideName(enemy)).Prop("enemy", H(enemy.Packed));
                if (Rules != null)
                {
                    o.Prop("scorePct", WarDiplomacy.ScoreFor(w, Rules, id, side).RoundToInt());
                }
                else
                {
                    o.Key("scorePct").Null();
                }

                o.End();
            }

            o.End();
            o.Key("rulers").Arr();
            foreach (RulerEntry e in rulers)
            {
                WriteRuler(o, e);
            }

            o.End();
            WriteFreeVassals(o);
            o.Key("otherWars").Arr();
            foreach (WarId id in others)
            {
                WarRow row = w.Wars.Wars.Get(id);
                bool inner = SideName(row.Attacker) == SideName(row.Defender);
                o.Obj().Prop("id", H(id.Packed)).Prop("nameRu", WarTitle(row))
                    .Prop("attackerRu", inner ? Name(row.Attacker) : SideName(row.Attacker)).Prop("defenderRu", inner ? Name(row.Defender) : SideName(row.Defender))
                    .Prop("since", row.Started.ToString()).Prop("sinceRu", Ru.Date(row.Started)).Prop("ours", false).End();
            }

            o.End();
            o.Key("badge").Obj().Prop("count", WarThreats.Offers(w, Player).Count).Prop("dot", dot).End();
            o.End();
        }

        /// <summary>
        /// Writes the member of a council seat: null when the seat is empty (false), else an object with id, nameRu and skill
        /// left open for the caller to add keys and close (true).
        /// </summary>
        private bool SeatPerson(JsonOut o, string key, CouncilSeatKind kind)
        {
            World w = World;
            CouncilSeat seat = w.Rulers.Contains(Player) ? w.Rulers.Get(Player).GetSeat(kind) : default;
            o.Key(key);
            if (!Council.SeatValid(w, Balance, Player, seat))
            {
                o.Null();
                return false;
            }

            o.Obj().Prop("id", H(seat.Member.Packed)).Prop("nameRu", Name(seat.Member)).Prop("skill", Council.Skill(w.Characters.Get(seat.Member), kind));
            return true;
        }

        /// <summary>
        /// <c>freeVassals</c> of «diplomacy» (20 §9.5): rulers under a liege who keep their own wars and alliances — ours first. They are no
        /// row of <c>rulers</c>: an attack on their land is a war with the liege.
        /// </summary>
        private void WriteFreeVassals(JsonOut o)
        {
            World w = World;
            var list = new List<CharacterId>();
            foreach (CharacterId id in w.Rulers)
            {
                if (id != Player && VassalContracts.IsFree(w, id) && WarQueries.IsLiving(w, id))
                {
                    list.Add(id);
                }
            }

            list.Sort((a, b) =>
            {
                bool mineA = w.Characters.Get(a).Liege == Player;
                bool mineB = w.Characters.Get(b).Liege == Player;
                return mineA != mineB ? (mineA ? -1 : 1) : a.Packed.CompareTo(b.Packed);
            });
            o.Key("freeVassals").Arr();
            foreach (CharacterId id in list)
            {
                CharacterId liege = w.Characters.Get(id).Liege;
                int op = OpinionOf(id, Player);
                o.Obj().Prop("id", H(id.Packed)).Prop("nameRu", Name(id)).Prop("titleRu", TitleRu(id)).Prop("ours", liege == Player)
                    .Prop("liege", H(liege.Packed)).Prop("liegeRu", Name(liege)).Prop("liegeRealmRu", SideName(liege))
                    .Prop("opToUs", op).Prop("opToUsZone", ZoneUi(op)).Prop("opToUsZoneRu", ZoneUiRu(op));
                WriteWhy(o, id);
                WriteAutonomy(o, id, true);
                o.Key("wars").Arr();
                foreach (WarId war in w.Wars.Wars)
                {
                    WarRow row = w.Wars.Wars.Get(war);
                    if (row.Attacker == id || row.Defender == id)
                    {
                        o.Obj().Prop("id", H(war.Packed)).Prop("nameRu", WarTitle(row)).End();
                    }
                }

                o.End();
                o.Key("allies").Arr();
                foreach (AllianceRecord a in w.Wars.Ext.Alliances)
                {
                    if (a.A == id || a.B == id)
                    {
                        CharacterId ally = a.A == id ? a.B : a.A;
                        o.Obj().Prop("id", H(ally.Packed)).Prop("nameRu", Name(ally)).Prop("realmRu", SideName(ally)).End();
                    }
                }

                o.End();
                PersonProp(o, "person", id);
                o.End();
            }

            o.End();
        }

        private void WriteRuler(JsonOut o, RulerEntry e)
        {
            World w = World;
            CharacterRow c = w.Characters.Get(e.Id);
            o.Obj().Prop("id", H(e.Id.Packed)).Prop("nameRu", Name(e.Id)).Prop("titleRu", RankRu(e.Id)).Prop("realmRu", SideName(e.Id))
                .Prop("counties", e.Counties.Count).Prop("borders", e.Borders).Prop("bySea", e.BySea)
                .Prop("faithRu", NameOfId(MK.Content.Validation.ReferenceData.Faiths, c.Faith, FaithRu))
                .Prop("cultureRu", NameOfId(MK.Content.Validation.ReferenceData.Cultures, c.Culture, CultureRu))
                .Prop("group", e.Group).Prop("host", e.Host)
                .Prop("opToUs", e.Opinion).Prop("opToUsZone", ZoneUi(e.Opinion)).Prop("opToUsZoneRu", ZoneUiRu(e.Opinion));
            WriteWhy(o, e.Id);
            o.Prop("opFromUs", OpinionOf(Player, e.Id));
            o.Key("alliance");
            if (AllianceWith(e.Id, out bool marriage, out GameDate since))
            {
                o.Obj().Prop("kind", marriage ? "marriage" : "pact").Prop("since", since.ToString()).Prop("sinceRu", Ru.Date(since))
                    .Prop("helpRu", marriage && Rules is { } war && war.Ext.MarriageDefensiveOnly ? "должен вступиться, если на вас нападут; в ваш поход идти не обязан" : "должен вступиться, если на вас нападут, и идти в ваш поход").End();
            }
            else
            {
                o.Null();
            }

            o.Prop("truceUntil", e.HasTruce ? e.TruceUntil.ToString() : null).Prop("truceUntilRu", e.HasTruce ? Ru.Date(e.TruceUntil) : null)
                .Prop("atWarWithUs", !e.War.IsNone).Prop("warId", e.War.IsNone ? null : H(e.War.Packed));
            WriteWarsOf(o, e.Id);
            WritePaid(o, e);
            o.Prop("grievance", e.Grievance);
            o.Key("ourClaims").Arr();
            foreach (ClaimRecord r in w.Wars.Ext.Claims)
            {
                if (r.Claimant == Player && HeldBy(r.Title, e.Id))
                {
                    o.Obj().Prop("title", Loaded.ContentId(r.Title)).Prop("nameRu", TitleName(r.Title)).Prop("strong", r.Strong).End();
                }
            }

            o.End();
            o.Key("allianceCheck").Obj().Prop("ok", e.AllianceWhy == null).Prop("reasonRu", AllianceReasonRu(e.AllianceWhy, e.Id)).End();
            WriteCasusBelli(o, e);
            PersonProp(o, "person", e.Id);
            o.End();
        }

        /// <summary>
        /// <c>wars</c> of a ruler with others than the player: against whom, and whether he attacks or defends («Великое войско
        /// (обороняется)»). A war he fights on our side is there too; a war against us has its own mark.
        /// </summary>
        private void WriteWarsOf(JsonOut o, CharacterId who)
        {
            World w = World;
            o.Key("wars").Arr();
            foreach (WarId id in w.Wars.Wars)
            {
                WarSide side = WarQueries.SideOf(w, id, who);
                WarSide ours = WarQueries.SideOf(w, id, Player);
                if (side == WarSide.None || ours == WarQueries.Opposite(side))
                {
                    continue;
                }

                WarRow row = w.Wars.Wars.Get(id);
                CharacterId lead = side == WarSide.Attacker ? row.Attacker : row.Defender;
                CharacterId enemy = side == WarSide.Attacker ? row.Defender : row.Attacker;
                string against = SideName(enemy) == SideName(who) ? Name(enemy) : SideName(enemy);
                bool own = WarQueries.TopLiege(w, lead) == WarQueries.TopLiege(w, who);
                string role = !own ? "помогает: " + SideName(lead) : side == WarSide.Attacker ? "нападает" : "обороняется";
                o.Obj().Prop("id", H(id.Packed)).Prop("vsRu", against).Prop("side", side == WarSide.Attacker ? "attacker" : "defender").Prop("withUs", ours == side)
                    .Prop("textRu", against + " (" + role + ")").End();
            }

            o.End();
        }

        private bool HeldBy(TitleId title, CharacterId top)
        {
            World w = World;
            CharacterId h = w.Titles.Contains(title) ? w.Titles.Get(title).Holder : CharacterId.None;
            return !h.IsNone && w.Characters.Contains(h) && WarQueries.TopLiege(w, h) == top;
        }

        /// <summary>The three weightiest reasons of the opinion about the player: «Одна вера +10».</summary>
        private void WriteWhy(JsonOut o, CharacterId who)
        {
            World w = World;
            o.Key("opWhyRu").Arr();
            if (w.RoleplayEnabled && w.Characters.Contains(Player))
            {
                var reasons = new List<OpinionReason>();
                RoleplayOpinion.Explain(w, who, Player, reasons);
                reasons.Sort((a, b) => Math.Abs(b.Amount) != Math.Abs(a.Amount) ? Math.Abs(b.Amount).CompareTo(Math.Abs(a.Amount)) : string.CompareOrdinal(a.TextRu, b.TextRu));
                for (int i = 0; i < reasons.Count && i < 3; i++)
                {
                    // «Вы склоняете его: +20» already carries its number.
                    string v = Signed(reasons[i].Amount);
                    o.Str(reasons[i].TextRu.EndsWith(v, StringComparison.Ordinal) ? reasons[i].TextRu : reasons[i].TextRu + " " + v);
                }
            }

            o.End();
        }

        /// <summary>The alliance with the player (05 §15.3); a treaty hides a marriage one, it binds to more.</summary>
        private bool AllianceWith(CharacterId who, out bool marriage, out GameDate since)
        {
            marriage = false;
            since = default;
            bool found = false;
            foreach (AllianceRecord a in World.Wars.Ext.Alliances)
            {
                if (((a.A == Player && a.B == who) || (a.A == who && a.B == Player)) && (!found || (marriage && !a.Marriage)))
                {
                    found = true;
                    marriage = a.Marriage;
                    since = a.Since;
                }
            }

            return found;
        }

        /// <summary>
        /// Money the player paid this ruler's house for peace while it is remembered: danegelds to raiders (11 §7.4, they raise the
        /// next price) and a peace bought in a war (16 §2.4). Null when nothing was paid.
        /// </summary>
        private void WritePaid(JsonOut o, RulerEntry e)
        {
            World w = World;
            o.Key("danegeld");
            int raids = 0;
            int times = 0;
            GameDate last = default;
            if (Rules != null)
            {
                foreach (DanegeldRecord d in w.Wars.Ext.Danegeld)
                {
                    if (d.Payer == Player && SameHouse(d.Raider, e.Id))
                    {
                        raids++;
                        times++;
                        last = Later(last, d.Until.AddYears(-Math.Max(Rules.Ext.DanegeldTruceYears, Rules.Ext.DanegeldMemoryYears)));
                    }
                }

                foreach (DanegeldRecord d in w.Wars.Ext.Attack.BoughtPeace)
                {
                    if (d.Payer == Player && SameHouse(d.Raider, e.Id))
                    {
                        times++;
                        last = Later(last, d.Until.AddYears(-Rules.Attacks.DiscountYears));
                    }
                }
            }

            if (times == 0)
            {
                o.Null();
                return;
            }

            Fx mult = Fx.One;
            for (int i = 0; i < raids; i++)
            {
                mult *= Rules!.Ext.DanegeldGrowth;
            }

            o.Obj().Prop("paidTimes", times).Prop("lastOn", last.ToString()).Prop("lastOnRu", Ru.Date(last)).Prop("nextMult", mult, 2)
                .Prop("truceUntil", e.HasTruce ? e.TruceUntil.ToString() : null).End();
        }

        private static GameDate Later(GameDate a, GameDate b) => b > a ? b : a;

        private bool SameHouse(CharacterId a, CharacterId b)
        {
            if (a == b)
            {
                return true;
            }

            World w = World;
            HouseId h = w.Characters.Contains(b) ? w.Characters.Get(b).House : HouseId.None;
            return !h.IsNone && w.Characters.Contains(a) && w.Characters.Get(a).House == h;
        }

        /// <summary>
        /// «Как напасть?»: the best lawful war on this ruler by the checks of the war core, and the county whose sheet shows it
        /// (the capital when there is none); the state of a claim on his land.
        /// </summary>
        private void WriteCasusBelli(JsonOut o, RulerEntry e)
        {
            World w = World;
            CountyId cap = WarQueries.Capital(w, e.Id);
            CountyId county = w.Counties.Contains(cap) ? cap : e.Counties.Count > 0 ? e.Counties[0] : CountyId.None;
            string? best = null;
            string? prep = null;
            if (Rules != null && !county.IsNone)
            {
                int rank = int.MaxValue;
                var tried = new HashSet<ulong>();
                Try(county);
                foreach (CountyId c in e.Counties)
                {
                    if (rank == 0)
                    {
                        break;
                    }

                    if (c != cap)
                    {
                        Try(c);
                    }
                }

                void Try(CountyId c)
                {
                    TitleId title = w.Counties.Get(c).Title;
                    for (int k = 0; k < CbOrder.Length && k < rank; k++)
                    {
                        TitleId target = CbOrder[k] == CasusBelli.HolyWar ? w.Titles.Get(title).DejureParent : CbOrder[k] == CasusBelli.Subjugation ? w.Characters.Get(e.Id).PrimaryTitle : title;
                        if (target.IsNone || !tried.Add(((ulong)CbOrder[k] << 56) ^ target.Packed))
                        {
                            continue;
                        }

                        if (WarDiplomacy.CheckDeclare(w, Rules!, Player, CbOrder[k], target, out CharacterId defender) == null && defender == e.Id)
                        {
                            rank = k;
                            county = c;
                            best = Ru.Cb(CbOrder[k]) + " · " + TitleName(target);
                        }
                    }
                }

                foreach (ClaimPrep p in w.Wars.Ext.Prep)
                {
                    if (p.Claimant == Player && prep == null && HeldBy(p.Title, e.Id))
                    {
                        prep = "Притязание готовится: " + TitleName(p.Title) + " · " + Ru.Date(p.Ready);
                    }
                }

                TitleId seat = w.Counties.Get(county).Title;
                if (best == null && prep == null && WarExt.Of(w, Balance, Rules).CheckPrepareClaim(w, Player, seat) == null)
                {
                    prep = "Можно готовить притязание: " + TitleName(seat) + " · ≈ " + Ru.Int(Rules.Ext.ClaimPrepareMonths) + " мес.";
                }
            }

            string? reason = best != null ? null : !e.War.IsNone ? "Вы уже воюете" : e.HasTruce ? "Перемирие до " + Ru.Date(e.TruceUntil) : "Законного повода нет";
            o.Key("casusBelli").Obj().Prop("any", best != null).Prop("bestRu", best).Prop("prepRu", prep).Prop("reasonRu", reason)
                .Prop("county", county.IsNone ? null : CountyKey(county)).End();
        }

        // ------------------------------------------------------------------ alliance_quote

        /// <summary>The refusal of an alliance with its numbers (20 §5.3); null when there is none.</summary>
        private string? AllianceReasonRu(string? why, CharacterId partner)
        {
            if (why == null)
            {
                return null;
            }

            World w = World;
            if (why == "the partner refuses" && Rules != null)
            {
                bool female = (w.Characters.Get(partner).Flags & CharacterFlags.Female) != 0;
                return (female ? "Она" : "Он") + " не хочет: расположение " + Signed(OpinionOf(partner, Player)) + ", нужно " + Signed(Rules.Ext.AiAllianceAccept);
            }

            if (why == "too many alliances")
            {
                int mine = WarExt.AllianceCount(w.Wars.Ext, Player);
                int his = WarExt.AllianceCount(w.Wars.Ext, partner);

                bool own = Rules == null || mine >= Rules.Ext.AllianceMax;
                return (own ? "У вас уже " : "У соседа уже ") + Ru.Plural(own ? mine : his, "союз", "союза", "союзов");
            }

            return Ru.Reason(why);
        }

        private void FAlliance(JsonOut o, CharacterId partner)
        {
            World w = World;
            string? why = new ProposeAllianceCommand(Player, partner).Validate(w, Balance);
            bool known = !partner.IsNone && w.Characters.Contains(partner);
            o.Obj().Prop("ok", why == null).Prop("reasonRu", AllianceReasonRu(why, partner));
            if (Rules != null && known)
            {
                o.Prop("need", Rules.Ext.AiAllianceAccept).Prop("have", OpinionOf(partner, Player));
            }
            else
            {
                o.Key("need").Null().Key("have").Null();
            }

            // What WarExt.OnDeclared does with a treaty ally: he is called to both sides, joins at this opinion, else the treaty
            // breaks. The player himself is not called to an ally's wars in the sim: the text says that he owes nothing. The
            // alliance lives as long as both men (WarExt.SyncAlliances).
            string call = Rules != null ? Signed(Rules.Ext.CallMinOpinion) : "0";
            o.Prop("textRu", "Без платы. Союзник встанет за вас и в обороне, и в войне, которую начнёте вы, — если его расположение в тот день не ниже " + call + ". Иначе откажется, и союз порвётся. Вы вступаться за него не обязаны. Союз действует, пока живы оба государя.");
            o.End();
        }

        // ------------------------------------------------------------------ rp.intrigue (S30)

        /// <summary>A scheme that never rolls (sway works every month) is certain; the others by 18 §7.1.</summary>
        private int SchemeChance(SchemeRow s) => s.Kind == SchemeKinds.Sway ? 100 : SchemeSystem.Chance(World, s);

        private static string SchemeTermRu(int months) => months > 0 ? "≈ " + Ru.Int(months) + " мес." : OpenEndedRu;

        private static string SchemeReasonRu(string why, int kind)
            => why.StartsWith("rp.scheme_slot_busy", StringComparison.Ordinal) && kind >= 0
                ? SchemeKinds.IsHostile(kind) ? "Место недоброго замысла занято" : "Место дружеского замысла занято"
                : RpReasonRu(why);

        private static string SchemeWhatRu(int kind) => kind switch
        {
            SchemeKinds.Sway => "Каждый месяц расположение " + Signed(SchemeSystem.SwayStep) + ", до " + Signed(SchemeSystem.SwayMax),
            SchemeKinds.Befriend => "Удастся — станете друзьями: расположение " + Signed(FriendOpinion) + ", и ему можно открыться, когда на душе тяжело",
            SchemeKinds.FindSecret => "Удастся — узнаете одну тайну этого человека, если она есть",
            SchemeKinds.Undermine => "Удастся — третий, кого вы назовёте, поверит худым слухам о цели",
            _ => SchemeKinds.NameRu[kind],
        };

        private bool HasSpymaster()
            => World.Rulers.Contains(Player) && Council.SeatValid(World, Balance, Player, World.Rulers.Get(Player).GetSeat(CouncilSeatKind.Spymaster));

        private string NothingHeardRu() => HasSpymaster() ? "Соглядатаи ничего не слышали" : "Некому слушать: место Соглядатая пусто";

        private static readonly CouncilTask[] SpyTasks = { CouncilTask.Watch, CouncilTask.GuardCourt, CouncilTask.FindSecrets };

        // «Чужих тайн вы не знаете» with what to do about it (20 §6.5).
        private string NoSecretsRu()
        {
            const string None = "Чужих тайн вы не знаете.";
            return !HasSpymaster() ? None + " Искать их некому: место Соглядатая пусто."
                : World.Rulers.Get(Player).GetSeat(CouncilSeatKind.Spymaster).Task == CouncilTask.FindSecrets ? None + " Соглядатай ищет их."
                : None + " Поручите Соглядатаю искать их.";
        }

        internal const string PlottedRu = "уличён в замысле против вас";

        /// <summary>What «Искать тайны» has brought so far: the last find with its day, or since when nothing; null for the other tasks.</summary>
        private string? SpyLastRu(CouncilTask task)
        {
            if (task != CouncilTask.FindSecrets)
            {
                return null;
            }

            return _spyFoundRu != null ? "Последняя находка: " + _spyFoundRu + ", " + Ru.Date(_spyFoundOn)
                : _spyTask == task && _spySince.Days > 0 ? "Ищет с " + Ru.Date(_spySince) + ", пока ничего не нашёл" : "Только что взялся за поиски";
        }

        /// <summary>
        /// <c>appoint_quote</c> {seat, character}: what the present task of the seat gives now and what it would give with another man on it
        /// (the effect lines of the seat itself), how he is disposed to the player, and the check of the order.
        /// </summary>
        private void FAppoint(JsonOut o, string? seatName, CharacterId who)
        {
            World w = World;
            if (NoRuler(o))
            {
                return;
            }

            if (!Enum.TryParse(seatName, true, out CouncilSeatKind kind) || !w.Characters.Contains(who))
            {
                o.Obj().Prop("error", "seat or character").End();
                return;
            }

            CouncilSeat seat = w.Rulers.Get(Player).GetSeat(kind);
            bool valid = Council.SeatValid(w, Balance, Player, seat);
            string? why = new AppointCouncilCommand(Player, kind, who).Validate(w, Balance);
            // The order keeps the task of the seat; an idle seat takes its first task (AppointCouncilCommand.Apply).
            CouncilTask task = seat.Task == CouncilTask.None ? Council.DefaultTask(kind) : seat.Task;
            CountyId target = seat.Task != CouncilTask.None ? seat.Target : Council.NeedsCounty(task) ? Council.DefaultTarget(w, Balance, Player, task) : CountyId.None;
            o.Obj().Prop("ok", why == null).Prop("reasonRu", why == null ? null : Ru.Reason(why)).Prop("nameRu", Name(who)).Prop("taskRu", task == CouncilTask.None ? null : Sheets.TaskName(task))
                .Prop("nowRu", seat.Task == CouncilTask.None || !valid ? null : Sheets.TaskEffectRu(w, Balance, Player, seat.Member, seat.Task, seat.Target))
                .Prop("thenRu", task == CouncilTask.None ? null : Sheets.TaskEffectRu(w, Balance, Player, who, task, target))
                .Prop("plottedRu", PlottedAgainstMe(who) ? PlottedRu : null);
            OpinionProps(o, who);
            o.End();
        }

        private void RpIntrigue(JsonOut o)
        {
            World w = World;
            CharacterId me = Player;
            if (!Known(o, me))
            {
                return;
            }

            o.Obj();
            if (SeatPerson(o, "spymaster", CouncilSeatKind.Spymaster))
            {
                CouncilTask task = w.Rulers.Get(me).GetSeat(CouncilSeatKind.Spymaster).Task;
                CharacterId spy = w.Rulers.Get(me).GetSeat(CouncilSeatKind.Spymaster).Member;
                o.Prop("lastRu", SpyLastRu(task)).Prop("plottedRu", PlottedAgainstMe(spy) ? PlottedRu : null);
                o.Prop("task", task.ToString()).Prop("taskRu", Sheets.TaskName(task)).Prop("effectRu", Sheets.TaskEffectRu(w, Balance, me, spy, task, CountyId.None)).Key("tasks").Arr();
                foreach (CouncilTask t in SpyTasks)
                {
                    o.Obj().Prop("task", t.ToString()).Prop("ru", Sheets.TaskName(t)).Prop("effectRu", Sheets.TaskEffectRu(w, Balance, me, spy, t, CountyId.None)).Prop("current", t == task).End();
                }

                o.End().End();
            }

            SchemeDefence d = SchemeSystem.DefenceOf(w, me);
            o.Key("defence").Obj().Prop("value", d.Total).Key("parts").Arr();
            DefencePart(o, "Тень правителя", d.Skill, true);
            DefencePart(o, "государь", d.Crown, false);
            DefencePart(o, "мнительность", d.Suspicion, false);
            DefencePart(o, "покои укреплены", d.Guard, false);
            DefencePart(o, "Соглядатай", d.Spymaster, false);
            DefencePart(o, "Соглядатай бережёт двор", d.Watch, false);
            o.End().End();

            int personal = 0;
            int hostile = 0;
            var mids = new List<int>();
            var exposed = new List<int>();
            foreach (SchemeRow s in w.Roleplay.Schemes)
            {
                if (s.Owner == me)
                {
                    personal += SchemeKinds.IsHostile(s.Kind) ? 0 : 1;
                    hostile += SchemeKinds.IsHostile(s.Kind) ? 1 : 0;
                    if (s.Midpoint == 1)
                    {
                        mids.Add(s.Id);
                    }
                }
                else if (s.Target == me && SchemeKinds.IsHostile(s.Kind) && KnowsOfScheme(s, me))
                {
                    // Its secret may already wait among «Ждут решения»: one matter is counted once.
                    if (!PlotIsDue(s.Owner))
                    {
                        exposed.Add(s.Id);
                    }
                }
            }

            o.Key("slots").Obj();
            o.Key("personal").Obj().Prop("used", personal).Prop("max", 1).End();
            o.Key("hostile").Obj().Prop("used", hostile).Prop("max", 1).End();
            o.End();
            o.Key("kinds").Arr();
            foreach (int kind in PlayerSchemes)
            {
                bool bad = SchemeKinds.IsHostile(kind);
                bool busy = (bad ? hostile : personal) > 0;
                o.Obj().Prop("scheme", SchemeKinds.All[kind]).Prop("action", "sch." + SchemeKinds.All[kind]).Prop("ru", SchemeKinds.NameRu[kind]).Prop("whatRu", SchemeWhatRu(kind))
                    .Prop("hostile", bad).Prop("needsThird", kind == SchemeKinds.Undermine).Prop("ok", !busy).Prop("reasonRu", busy ? SchemeReasonRu("rp.scheme_slot_busy", kind) : null).End();
            }

            o.End();
            int due = mids.Count;
            o.Key("due").Arr();
            foreach (int id in mids)
            {
                o.Obj().Prop("type", "scheme_mid").Prop("schemeId", id).End();
            }

            foreach (SecretRow s in w.Roleplay.Secrets)
            {
                if (s.IsKnownBy(me) && !s.Revealed && s.Decision == 0)
                {
                    due++;
                    o.Obj().Prop("type", "secret").Prop("secretId", s.Id).End();
                }
            }

            o.End();
            o.Key("court").Arr();
            foreach (SchemeRow s in w.Roleplay.Schemes)
            {
                // Only what the player really knows (18 §7.3): the owner's plot is in his hands, or the
                // spymaster on «Беречь двор» has noticed the scheme (20 §6.2). The sim is not touched.
                if (s.Owner == me || s.Target == me || !SchemeKinds.IsHostile(s.Kind) || !(OfMyCourt(s.Owner) || OfMyCourt(s.Target)) || !(KnowsOfScheme(s, me) || Spies.Noticed(w, me, s)))
                {
                    continue;
                }

                o.Obj().Prop("owner", H(s.Owner.Packed)).Prop("ownerRu", Name(s.Owner)).Prop("target", H(s.Target.Packed)).Prop("targetRu", Name(s.Target))
                    .Prop("kindRu", SchemeKinds.NameRu[s.Kind]).Prop("progressPct", s.Months > 0 ? Math.Min(100, s.Elapsed * 100 / s.Months) : 0).End();
            }

            o.End();
            WriteMySchemes(o);
            WriteSchemesAgainst(o);
            o.Prop("againstEmptyRu", NothingHeardRu());
            WriteSecretsAndHooks(o);
            o.Prop("secretsEmptyRu", NoSecretsRu());

            // «fresh»: exposed plots without a decision. The screen adds the ones the player has not looked at yet to the count.
            o.Key("badge").Obj().Prop("count", due).Prop("dot", (personal == 0 || hostile == 0) && HasSpymaster()).Key("fresh").Arr();
            foreach (int id in exposed)
            {
                o.Num(id);
            }

            o.End().End();
            o.End();
        }

        private bool PlotIsDue(CharacterId owner)
        {
            foreach (SecretRow s in World.Roleplay.Secrets)
            {
                if (s.About == owner && s.Kind == SecretKinds.Plot && s.IsKnownBy(Player) && !s.Revealed && s.Decision == 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// What the hook may be used for, by the check of command 56 (18 §7.5). A marriage needs a second person and goes through «Сваха».
        /// A plot of his the player does not know of stays unknown: the answer is the same whether there is one or not.
        /// </summary>
        private void HookPurposes(JsonOut o, HookRow h)
        {
            World w = World;
            bool plot = false;
            foreach (SchemeRow s in w.Roleplay.Schemes)
            {
                plot |= s.Owner == h.Over && s.Target == Player && SchemeKinds.IsHostile(s.Kind) && KnowsOfScheme(s, Player);
            }

            o.Key("purposes").Arr();
            foreach (string p in UseHookCommand.Purposes)
            {
                if (p == "marry")
                {
                    continue;
                }

                string? why = new UseHookCommand(Player, h.Over, p, 0UL).Validate(w, Balance);
                string? ru = why == null ? null
                    : why.StartsWith("rp.hook_cooldown", StringComparison.Ordinal) ? "Рычаг недавно пускали: снова можно с " + Ru.Date(h.CooldownUntil)
                    : why.Contains("a favour is not enough", StringComparison.Ordinal) ? "Услуги мало — нужна Узда"
                    : why.Contains("no war to join", StringComparison.Ordinal) ? "Нет вашей войны, куда его позвать"
                    : why.Contains("no claim on", StringComparison.Ordinal) ? "На ваши земли он не притязает"
                    : p == "leave_plot" ? null : RpReasonRu(why);
                if (p == "leave_plot" && ru == null && !plot)
                {
                    ru = "О его замысле против вас вам ничего не известно";
                }

                o.Obj().Prop("purpose", p).Prop("ok", ru == null).Prop("reasonRu", ru).End();
            }

            o.End();
        }

        private static void DefencePart(JsonOut o, string ru, int v, bool always)
        {
            if (always || v != 0)
            {
                o.Obj().Prop("ru", ru).Prop("v", v).End();
            }
        }

        private bool OfMyCourt(CharacterId c) => World.Characters.Contains(c) && (InMyRealm(c) || LifeRules.CourtOf(World, c) == Player);

        // ------------------------------------------------------------------ rp.scheme_targets (the wizard)

        private void RpSchemeTargets(JsonOut o, string? scheme, CharacterId third)
        {
            World w = World;
            int kind = SchemeKinds.IndexOf(scheme);
            if (Array.IndexOf(PlayerSchemes, kind) < 0)
            {
                o.Obj().Prop("error", "unknown scheme").End();
                return;
            }

            var seen = new HashSet<ulong> { Player.Packed };
            var rulers = new List<CharacterId>();
            var vassals = new List<CharacterId>();
            var court = new List<CharacterId>();
            foreach (CharacterId id in WarExt.IndependentRulers(w))
            {
                Take(id, rulers);
            }

            foreach (CharacterId id in w.Characters)
            {
                if (WarQueries.IsLiving(w, id) && InMyRealm(id) && w.Indexes.TitlesOf(w, id).Length > 0)
                {
                    Take(id, vassals);
                }
            }

            RpCircle circle = RpCircle.Of(w, Player);
            foreach (List<CharacterId> part in new[] { circle.House, circle.Court, circle.Clergy })
            {
                foreach (CharacterId id in part)
                {
                    Take(id, court);
                }
            }

            void Take(CharacterId id, List<CharacterId> into)
            {
                if (Rp.Living(w, id) && Rp.Adult(w, id) && seen.Add(id.Packed))
                {
                    into.Add(id);
                }
            }

            bool needsThird = kind == SchemeKinds.Undermine;
            _wizardHeir = HeirOf(Player);
            o.Obj().Prop("scheme", SchemeKinds.All[kind]).Prop("needsThird", needsThird).Key("groups").Arr();
            TargetGroup(o, "court", "При дворе", court, kind, third);
            TargetGroup(o, "vassal", "Вассалы", vassals, kind, third);
            TargetGroup(o, "ruler", "Правители", rulers, kind, third);
            o.End().End();
        }

        private CharacterId _wizardHeir = CharacterId.None;

        /// <summary>Who he is to us, and how he is disposed: the line under the name in the lists of the wizard.</summary>
        private void WriteWho(JsonOut o, CharacterId c)
        {
            string who = WhoRu(c, _wizardHeir, out bool near);
            int op = RoleplayOpinion.Total(World, c, Player);
            o.Prop("roleRu", who).Prop("near", near).Prop("op", op).Prop("opZone", ZoneUi(op)).Prop("opZoneRu", ZoneUiRu(op));
        }

        private void TargetGroup(JsonOut o, string key, string ru, List<CharacterId> people, int kind, CharacterId third)
        {
            World w = World;
            var rows = new List<(int Chance, CharacterId Id, SchemeRow Draft)>();
            foreach (CharacterId id in people)
            {
                SchemeRow s = SchemeSystem.Draft(w, Player, id, third, kind);
                rows.Add((SchemeChance(s), id, s));
            }

            rows.Sort((a, b) => a.Chance != b.Chance ? b.Chance.CompareTo(a.Chance) : a.Id.Packed.CompareTo(b.Id.Packed));
            o.Obj().Prop("key", key).Prop("ru", ru).Key("rows").Arr();
            foreach ((int chance, CharacterId id, SchemeRow s) in rows)
            {
                List<CharacterId>? options = kind == SchemeKinds.Undermine ? ThirdOptions(id) : null;
                string? why = SchemeWhy(kind, id, third, options);
                o.Obj().Prop("id", H(id.Packed)).Prop("nameRu", Name(id)).Prop("rankRu", RankRu(id)).Prop("age", LifeRules.Age(w.Characters.Get(id), w.Date))
                    .Prop("chancePct", chance).Prop("riskPct", (int)s.Risk);
                WriteWho(o, id);
                if (s.Months > 0)
                {
                    o.Prop("months", (int)s.Months);
                }
                else
                {
                    o.Key("months").Null();
                }

                o.Prop("monthsRu", SchemeTermRu(s.Months)).Prop("ok", why == null).Prop("reasonRu", why);
                o.Key("thirdOptions");
                if (options == null)
                {
                    o.Null();
                }
                else
                {
                    o.Arr();
                    foreach (CharacterId t in options)
                    {
                        o.Obj().Prop("id", H(t.Packed)).Prop("nameRu", Name(t)).Prop("rankRu", RankRu(t));
                        WriteWho(o, t);
                        o.End();
                    }

                    o.End();
                }

                PersonProp(o, "person", id);
                o.End();
            }

            o.End().End();
        }

        /// <summary>
        /// Why the scheme cannot be started, by the check of command 52; null when it can. Before the third person is chosen the
        /// check runs with the first one on offer.
        /// </summary>
        private string? SchemeWhy(int kind, CharacterId target, CharacterId third, List<CharacterId>? options)
        {
            if (options != null && third.IsNone)
            {
                if (options.Count == 0)
                {
                    return "Не в чьих глазах: третьего рядом нет";
                }

                third = options[0];
            }

            string? why = new StartSchemeCommand(Player, SchemeKinds.All[kind], target, third).Validate(World, Balance);
            return why == null ? null : SchemeReasonRu(why, kind);
        }

        /// <summary>
        /// In whose eyes a person may be undermined: for our own people — our vassals and the council, for a foreign ruler — the
        /// other independent rulers and his own vassals.
        /// </summary>
        private List<CharacterId> ThirdOptions(CharacterId target)
        {
            World w = World;
            var list = new List<CharacterId>();
            void Take(CharacterId id)
            {
                if (id != target && id != Player && Rp.Living(w, id) && Rp.Adult(w, id) && !list.Contains(id))
                {
                    list.Add(id);
                }
            }

            bool foreign = w.Characters.Contains(target) && !OfMyCourt(target) && w.Indexes.TitlesOf(w, target).Length > 0;
            CharacterId lord = foreign ? target : Player;
            foreach (CharacterId v in w.Indexes.VassalsOf(w, lord))
            {
                if (w.Indexes.TitlesOf(w, v).Length > 0)
                {
                    Take(v);
                }
            }

            if (foreign)
            {
                foreach (CharacterId r in WarExt.IndependentRulers(w))
                {
                    Take(r);
                }
            }
            else if (w.Rulers.Contains(Player))
            {
                RulerRow r = w.Rulers.Get(Player);
                for (int k = 0; k < RulerRow.CouncilSeats; k++)
                {
                    Take(r.GetSeat((CouncilSeatKind)k).Member);
                }
            }

            return list;
        }
    }
}
