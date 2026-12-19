using MK.Sim.War;

namespace MK.Sim.Tests.War;

/// <summary>
/// The battles of 19 §14 «WarScenarioTests» as tables: numbers are estimates ([оценка], ASC 871, Asser ch. 35–39); the
/// Danish host is made of the cards of <c>great_host.composition_cards</c> (дружины, корабельные дружины, стрелки), the
/// jarls of 870-10 stand with it until they fall at Ashdown (ASC 871, A). The chips are those <see cref="DiceBuild"/> gives
/// for such sides (power by the cards, ground, walls, commanders), Дух by 19 §5.3 (<see cref="DiceBuild.MoraleOf"/>).
/// Both sides play by the commanders (19 §6).
/// </summary>
internal static class DiceScenarios
{
    /// <summary>Ashdown 871: ~2 500 against ~2 500, the Danes on the hill, Alfred with «Вверх по склону».</summary>
    public static BattleSetup Ashdown()
    {
        var t = new DiceTable();
        t.S.Terrain = BattleSetup.Hills;
        t.Unit(true, "u.hired", 300).Unit(true, "u.thegns", 600).Unit(true, "u.fyrd", 1400).Unit(true, "u.landfyrd", 200)
            .Person(true, "ch.aethelred_i", 5, 5, commander: true, ruler: true).Person(true, "ch.alfred", 5, 5)
            .Person(true, "ch.aelfstan_dux", 5, 5).Person(true, "ch.eadwulf_dux", 5, 5)
            .Unit(false, "u.retinue", 240).Unit(false, "u.crew", 1950).Unit(false, "u.n_bow", 300)
            .Person(false, "ch.halfdan", 5, 5, commander: true, ruler: true);
        Jarls(t);
        t.Great("ashdown");
        return t.Done();
    }

    /// <summary>Reading 871: ~2 200 attack ~2 800 in the camp between the rivers (U = 1), «Вылазка изо всех ворот».</summary>
    public static BattleSetup Reading() => Reading(200, 400, 1600, 2250);

    public static BattleSetup Reading(int hired, int thegns, int fyrd, int crews)
    {
        var t = new DiceTable();
        t.S.Camp = true;
        t.S.Fort = 1;
        t.S.RiverCounty = true;
        t.Unit(true, "u.hired", hired).Unit(true, "u.thegns", thegns).Unit(true, "u.fyrd", fyrd)
            .Person(true, "ch.aethelred_i", 5, 5, commander: true, ruler: true).Person(true, "ch.alfred", 5, 5)
            .Person(true, "ch.aethelwulf_brk", 5, 5).Person(true, "ch.aelfstan_dux", 5, 5)
            .Chip(true, DiceBattle.OnceChip, 2)
            .Unit(false, "u.retinue", 240).Unit(false, "u.crew", crews).Unit(false, "u.n_bow", 300)
            .Person(false, "ch.halfdan", 5, 5, commander: true, ruler: true);
        Jarls(t);
        t.Great("reading");
        t.S.D.Host = true;
        return t.Done();
    }

    /// <summary>Wilton 871: Alfred ~1 000 against ~2 800.</summary>
    public static BattleSetup Wilton()
    {
        var t = new DiceTable();
        t.Unit(true, "u.hired", 200).Unit(true, "u.fyrd", 800)
            .Person(true, "ch.alfred", 5, 5, commander: true, ruler: true)
            .Person(true, "ch.wulfhere_wil", 5, 5).Person(true, "ch.aelfstan_dux", 5, 5)
            .Unit(false, "u.retinue", 120).Unit(false, "u.crew", 2400).Unit(false, "u.n_bow", 300)
            .Person(false, "ch.halfdan", 5, 5, commander: true, ruler: true);
        return t.Done();
    }

    private static void Jarls(DiceTable t) =>
        t.Person(false, "ch.sidroc_old", 5, 5).Person(false, "ch.sidroc_young", 5, 5).Person(false, "ch.osbearn_jarl", 5, 5);

    /// <summary>Eoforwic 867: Osberht and Ælle with ~2 000 storm the host of ~3 000 in York (Укрепление 0).</summary>
    public static BattleSetup Eoforwic()
    {
        var t = new DiceTable();
        t.S.Year = 867;
        t.Unit(true, "u.hired", 200).Unit(true, "u.thegns", 400).Unit(true, "u.fyrd", 1400)
            .Person(true, "ch.osberht", 5, 5, commander: true, ruler: true).Person(true, "ch.aelle", 5, 5, ruler: true)
            .Unit(false, "u.retinue", 240).Unit(false, "u.crew", 2400).Unit(false, "u.n_bow", 300)
            .Person(false, "ch.imar", 5, 5, commander: true, ruler: true).Person(false, "ch.halfdan", 5, 5).Person(false, "ch.ubba", 5, 5);
        t.S.D.Host = true;
        return t.Done();
    }

    /// <summary>Englefield 870: Æthelwulf with ~700 catches ~500 foragers pillaging (19 §5.2: «Грабит»).</summary>
    public static BattleSetup Englefield()
    {
        var t = new DiceTable();
        t.S.Year = 870;
        t.Unit(true, "u.thegns", 200).Unit(true, "u.fyrd", 500)
            .Person(true, "ch.aethelwulf_brk", 5, 5, commander: true)
            .Chip(true, DiceBattle.OnceChip, 2)
            .Unit(false, "u.band", 500)
            .Person(false, "ch.sidroc_young", 5, 5, commander: true)
            .Great("englefield");
        t.S.D.Raid = true;
        t.S.D.Scattered = true;
        return t.Done();
    }

    /// <summary>Basing 871: Æthelred and Alfred with ~1 800 against ~2 300 (both may «Удержать место сечи»).</summary>
    public static BattleSetup Basing()
    {
        var t = new DiceTable();
        t.Unit(true, "u.hired", 200).Unit(true, "u.thegns", 400).Unit(true, "u.fyrd", 1200)
            .Person(true, "ch.aethelred_i", 5, 5, commander: true, ruler: true).Person(true, "ch.alfred", 5, 5)
            .Person(true, "ch.aelfstan_dux", 5, 5).Person(true, "ch.eadwulf_dux", 5, 5)
            .Unit(false, "u.retinue", 120).Unit(false, "u.crew", 1900).Unit(false, "u.n_bow", 300)
            .Person(false, "ch.halfdan", 5, 5, commander: true, ruler: true)
            .Great("basing");
        t.S.D.Host = true;
        return t.Done();
    }

    /// <summary>Cynwit 878: Odda with ~800 in the fort, Ubba's ~1 200 attack, «Вылазка на рассвете».</summary>
    public static BattleSetup Cynwit()
    {
        var t = new DiceTable();
        t.S.Year = 878;
        t.S.Fort = 1;
        t.S.Siege = true;
        t.Unit(false, "u.thegns", 200).Unit(false, "u.fyrd", 600)
            .Person(false, "ch.odda_devon", 5, 5, commander: true)
            .Unit(true, "u.retinue", 120).Unit(true, "u.crew", 1080)
            .Person(true, "ch.ubba", 5, 5, commander: true)
            .Great("cynwit")
            .Home();
        t.S.A.Host = true;
        return t.Done();
    }

    /// <summary>Edington 878: Alfred with ~3 000 against Guthrum's ~2 500.</summary>
    public static BattleSetup Edington()
    {
        var t = new DiceTable();
        t.S.Year = 878;
        t.Unit(true, "u.hired", 300).Unit(true, "u.thegns", 600).Unit(true, "u.fyrd", 2100)
            .Person(true, "ch.alfred", 5, 5, commander: true, ruler: true).Person(true, "ch.odda_devon", 5, 5).Person(true, "ch.aethelnoth_som", 5, 5)
            .Unit(false, "u.retinue", 120).Unit(false, "u.crew", 2100).Unit(false, "u.n_bow", 300)
            .Person(false, "ch.guthrum", 5, 5, commander: true, ruler: true)
            .Great("edington");
        t.S.D.Host = true;
        return t.Done();
    }
}
