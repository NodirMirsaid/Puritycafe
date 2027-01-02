using MK.Core;
using MK.Core.Entities;
using MK.Core.Hashing;
using MK.Sim.Life;
using MK.Sim.Loading;
using MK.Sim.State;

namespace MK.Sim.Tests.Life;

/// <summary>Succession laws (DYN-02, 05 §9.1–9.2), their day-0 assignment and the fallbacks for a title without an heir.</summary>
public class SuccessionLawsTests
{
    private static void SetLaw(LifeWorld lw, SuccessionLaw law, GenderLaw gender)
    {
        ref TitleRow k = ref lw.W.Titles.Get(lw.Kingdom);
        k.SuccessionLaw = (byte)law;
        k.GenderLaw = (byte)gender;
    }

    private static SuccessionPlan KillAndCheck(LifeWorld lw, CharacterId dead)
    {
        SuccessionPlan plan = Succession.Preview(lw.W, dead);
        LifeRules.Kill(lw.W, dead, lw.W.Date, LifeEventKind.Death, null);
        for (int i = 0; i < plan.Titles.Count; i++)
        {
            Assert.Equal(plan.To[i], lw.W.Titles.Get(plan.Titles[i]).Holder);
        }

        Assert.Empty(WorldInvariants.Check(lw.W));
        return plan;
    }

    /// <summary>«Лествица»: the eldest man of the dynasty, here the king's elder brother, takes everything before the son.</summary>
    [Fact]
    public void Seniority_EldestOfDynasty_BeatsTheSon()
    {
        LifeWorld lw = LifeWorld.Build();
        SetLaw(lw, SuccessionLaw.Seniority, GenderLaw.MaleOnly);
        CharacterId brother = lw.Add("Этельберт", false, GameDate.FromYmd(838, 1, 1), lw.HouseA);
        CharacterId aunt = lw.Add("Этельсвит", true, GameDate.FromYmd(820, 1, 1), lw.HouseA);
        CharacterId son = lw.Add("Этельхельм", false, GameDate.FromYmd(855, 1, 1), lw.HouseA, lw.King, lw.Queen);

        SuccessionPlan plan = KillAndCheck(lw, lw.King);
        Assert.Equal(SuccessionLaw.Seniority, plan.Law);
        Assert.Equal(brother, lw.W.Titles.Get(lw.Kingdom).Holder);
        Assert.Equal(5, lw.W.Indexes.TitlesOf(lw.W, brother).Length);
        Assert.Empty(lw.W.Indexes.TitlesOf(lw.W, son).ToArray());
        Assert.Empty(lw.W.Indexes.TitlesOf(lw.W, aunt).ToArray());
    }

    /// <summary>«Старший наследник»: the eldest son takes the whole realm.</summary>
    [Fact]
    public void Primogeniture_EldestSonTakesAll()
    {
        LifeWorld lw = LifeWorld.Build();
        SetLaw(lw, SuccessionLaw.Primogeniture, GenderLaw.MalePreference);
        CharacterId elder = lw.Add("Этельхельм", false, GameDate.FromYmd(855, 1, 1), lw.HouseA, lw.King, lw.Queen);
        CharacterId younger = lw.Add("Этельвольд", false, GameDate.FromYmd(857, 1, 1), lw.HouseA, lw.King, lw.Queen);

        SuccessionPlan plan = KillAndCheck(lw, lw.King);
        Assert.Single(plan.Heirs);
        Assert.Equal(5, lw.W.Indexes.TitlesOf(lw.W, elder).Length);
        Assert.Empty(lw.W.Indexes.TitlesOf(lw.W, younger).ToArray());
        Assert.Equal(elder, lw.W.Characters.Get(younger).Court);
    }

    /// <summary>«Мужская линия»: daughters are skipped while a man of the dynasty lives.</summary>
    [Fact]
    public void MaleOnly_SkipsDaughters()
    {
        LifeWorld lw = LifeWorld.Build();
        SetLaw(lw, SuccessionLaw.Partition, GenderLaw.MaleOnly);
        CharacterId daughter = lw.Add("Этельсвит", true, GameDate.FromYmd(852, 1, 1), lw.HouseA, lw.King, lw.Queen);
        CharacterId kinsman = lw.Add("Этельберт", false, GameDate.FromYmd(845, 1, 1), lw.HouseA);

        KillAndCheck(lw, lw.King);
        Assert.Equal(kinsman, lw.W.Titles.Get(lw.Kingdom).Holder);
        Assert.Empty(lw.W.Indexes.TitlesOf(lw.W, daughter).ToArray());
    }

    /// <summary>«Равное»: the elder daughter comes before the younger son and keeps the primary title and the capital.</summary>
    [Fact]
    public void Equal_ElderDaughterFirst()
    {
        LifeWorld lw = LifeWorld.Build();
        SetLaw(lw, SuccessionLaw.Partition, GenderLaw.Equal);
        CharacterId daughter = lw.Add("Этельсвит", true, GameDate.FromYmd(852, 1, 1), lw.HouseA, lw.King, lw.Queen);
        CharacterId son = lw.Add("Этельхельм", false, GameDate.FromYmd(855, 1, 1), lw.HouseA, lw.King, lw.Queen);

        SuccessionPlan plan = KillAndCheck(lw, lw.King);
        Assert.Equal(new[] { daughter, son }, plan.Heirs);
        Assert.Equal(daughter, lw.W.Titles.Get(lw.Kingdom).Holder);
        Assert.Equal(daughter, lw.W.Titles.Get(lw.Counties[0]).Holder);
        Assert.Equal(2, lw.W.Indexes.TitlesOf(lw.W, son).Length);
    }

    /// <summary>
    /// «Мужская линия» with no man left, no liege, no holder above and no vassal: the female line takes the realm rather
    /// than leave it vacant (DYN-02: no vacancy while an heir exists).
    /// </summary>
    [Fact]
    public void MaleOnly_NoManLeft_FemaleLineFallback()
    {
        LifeWorld lw = LifeWorld.Build();
        SetLaw(lw, SuccessionLaw.Seniority, GenderLaw.MaleOnly);
        CharacterId daughter = lw.Add("Этельсвит", true, GameDate.FromYmd(852, 1, 1), lw.HouseA, lw.King, lw.Queen);

        SuccessionPlan plan = KillAndCheck(lw, lw.King);
        Assert.Equal(SuccessionRoute.FemaleLine, plan.Route);
        Assert.Equal(daughter, lw.W.Titles.Get(lw.Kingdom).Holder);
        Assert.Equal(5, lw.W.Indexes.TitlesOf(lw.W, daughter).Length);
    }

    /// <summary>No heir, no liege, no holder above: the great vassals elect the strongest of them (fallback «выборы»).</summary>
    [Fact]
    public void NoHeirs_NoLiege_GreatVassalElected()
    {
        LifeWorld lw = LifeWorld.Build(married: false);
        CharacterId weak = lw.Add("Беорн", false, GameDate.FromYmd(830, 1, 1), lw.HouseB);
        CharacterId strong = lw.Add("Беорнвульф", false, GameDate.FromYmd(832, 1, 1), lw.HouseB);
        lw.W.Characters.Get(strong).Martial = 15;
        foreach ((CharacterId v, TitleId t) in new[] { (weak, lw.Counties[2]), (strong, lw.Counties[3]) })
        {
            lw.W.Characters.Get(v).Court = CharacterId.None;
            lw.Grant(t, v);
            lw.W.SetLiege(v, lw.King);
            lw.W.Characters.Get(v).PrimaryTitle = t;
        }

        SuccessionPlan plan = KillAndCheck(lw, lw.King);
        Assert.Equal(SuccessionRoute.Election, plan.Route);
        Assert.Equal(strong, lw.W.Titles.Get(lw.Kingdom).Holder);
        Assert.Equal(strong, lw.W.Titles.Get(lw.Counties[0]).Holder);
        Assert.True(lw.W.Characters.Get(strong).Liege.IsNone);
        Assert.Equal(strong, lw.W.Characters.Get(weak).Liege);
        Assert.Equal(weak, lw.W.Titles.Get(lw.Counties[2]).Holder);
    }

    /// <summary>With the election switched off in the tables the titles stay vacant and the vassals become free.</summary>
    [Fact]
    public void NoHeirs_ElectionOff_TitlesVacant()
    {
        LifeWorld lw = LifeWorld.Build(married: false);
        CharacterId count = lw.Add("Беорн", false, GameDate.FromYmd(830, 1, 1), lw.HouseB);
        lw.W.Characters.Get(count).Court = CharacterId.None;
        lw.Grant(lw.Counties[3], count);
        lw.W.SetLiege(count, lw.King);
        lw.W.Characters.Get(count).PrimaryTitle = lw.Counties[3];

        SuccessionPlan plan = Succession.Preview(lw.W, lw.King, new SuccessionTables { VassalElection = false });
        Assert.Equal(SuccessionRoute.Vacant, plan.Route);
        Assert.All(plan.To, h => Assert.True(h.IsNone));
    }

    [Fact]
    public void Preview_IsReadOnly()
    {
        LifeWorld lw = LifeWorld.Build();
        lw.Add("Этельхельм", false, GameDate.FromYmd(855, 1, 1), lw.HouseA, lw.King, lw.Queen);
        lw.Add("Этельвольд", false, GameDate.FromYmd(857, 1, 1), lw.HouseA, lw.King, lw.Queen);
        ulong before = lw.W.ComputeHash();
        SuccessionPlan plan = Succession.Preview(lw.W, lw.King);
        Assert.Equal(before, lw.W.ComputeHash());
        Assert.Equal(2, plan.Heirs.Count);
        Assert.Equal(lw.Kingdom, plan.Primary);
    }

    [Fact]
    public void DayZero_LawsFromCulture()
    {
        World w = WorldLoaderTests.LoadBi867().World;
        TitleRow Find(string id)
        {
            ulong key = Fnv1a64.Hash(id);
            foreach (TitleId t in w.Titles)
            {
                if (w.Titles.Get(t).ContentKey == key)
                {
                    return w.Titles.Get(t);
                }
            }

            throw new InvalidOperationException(id);
        }

        Assert.Equal((byte)SuccessionLaw.Seniority, Find("kgd.eriu").SuccessionLaw);
        Assert.Equal((byte)GenderLaw.MaleOnly, Find("kgd.eriu").GenderLaw);
        Assert.Equal((byte)SuccessionLaw.Seniority, Find("kgd.picts").SuccessionLaw);
        // Wessex 867: the by_title override of balance/succession.yaml (seniority within the house, Æthelred I → Alfred).
        Assert.Equal((byte)SuccessionLaw.EldestAdultOfHouse, Find("kgd.wessex").SuccessionLaw);
        Assert.Equal((byte)GenderLaw.MaleOnly, Find("kgd.wessex").GenderLaw);
    }

    /// <summary>
    /// DYN-02 acceptance: the preview «Если я умру сейчас» equals the real succession for every death, and a title is never
    /// left vacant while a member of the dead's dynasty who may inherit is alive. 1000 deaths of titled characters in
    /// bi-867: 20 rounds over the day-0 roster, each killing the titled in a different order until none is left.
    /// </summary>
    [Fact]
    public void Bi867_1000Deaths_PreviewEqualsResult_NoVacancyWithDynasty()
    {
        int deaths = 0;
        var titled = new List<CharacterId>();
        for (int round = 0; deaths < 1000 && round < 40; round++)
        {
            World w = WorldLoaderTests.LoadBi867().World;
            GameDate date = w.Date;
            for (int step = 0; deaths < 1000; step++)
            {
                titled.Clear();
                foreach (CharacterId id in w.Characters)
                {
                    if (w.Characters.Get(id).IsAlive && w.Indexes.TitlesOf(w, id).Length > 0)
                    {
                        titled.Add(id);
                    }
                }

                if (titled.Count == 0)
                {
                    break;
                }

                CharacterId dead = titled[((round * 7) + (step * 13)) % titled.Count];
                SuccessionPlan plan = Succession.Preview(w, dead, TestPaths.Balance.Succession);
                bool dynastyAlive = DynastyHasLivingHeir(w, dead);
                date = date.AddDays(1);
                LifeRules.Kill(w, dead, date, LifeEventKind.Death, null, TestPaths.Balance);
                deaths++;
                for (int i = 0; i < plan.Titles.Count; i++)
                {
                    CharacterId holder = w.Titles.Get(plan.Titles[i]).Holder;
                    Assert.Equal(plan.To[i], holder);
                    Assert.True(!holder.IsNone || !dynastyAlive, "vacant while the dynasty lives: " + plan.Titles[i]);
                }
            }

            Assert.Empty(WorldInvariants.Check(w));
        }

        Assert.Equal(1000, deaths);
    }

    private static bool DynastyHasLivingHeir(World w, CharacterId dead)
    {
        HouseId house = w.Characters.Get(dead).House;
        if (!w.Houses.Contains(house))
        {
            return false;
        }

        DynastyId dyn = w.Houses.Get(house).Dynasty;
        foreach (CharacterId id in w.Characters)
        {
            ref CharacterRow c = ref w.Characters.Get(id);
            if (id != dead && c.IsAlive && (c.Flags & CharacterFlags.Clergy) == 0 && w.Houses.Contains(c.House) && w.Houses.Get(c.House).Dynasty == dyn)
            {
                return true;
            }
        }

        return false;
    }

    [Theory]
    [InlineData("by_culture:\n  martian:\n    law: seniority\n    gender: male_only\n", "unknown culture")]
    [InlineData("by_culture:\n  irish:\n    law: tanistry\n    gender: male_only\n", "expected partition")]
    [InlineData("by_culture: {}\nextra: 1\n", "extra")]
    public void Loader_RejectsUnknownCultureLawOrKey(string body, string expected)
    {
        string yaml = "schema: mk.balance.succession/1\nowner: game_designer\nstatus: draft\ndefault:\n  law: partition\n  gender: male_preference\n"
            + body + (body.Contains("fallback") ? string.Empty : "fallback:\n  vassal_election: true\n");
        SuccessionLoadException ex = Assert.Throws<SuccessionLoadException>(() => SuccessionLoader.Parse(yaml, "succession.yaml"));
        Assert.Contains(expected, ex.Message);
    }

    [Fact]
    public void Loader_ReadsRepositoryTable()
    {
        SuccessionTables t = SuccessionLoader.LoadDirectory(TestPaths.BalanceDir);
        Assert.Equal(SuccessionLaw.Partition, t.Default.Law);
        Assert.True(t.VassalElection);
        Assert.Equal(3, t.CultureCount);
    }
}
