using System.Security.Cryptography;
using System.Text;
using HBRGOSakiMod.Fate;
using static HBRGOSakiMod.Fate.Fragment;

namespace HBRGOSakiMod.Tests;

public static class FateChecks
{
    public static void Run()
    {
        Inventory();
        Encounter();
        RewardsAndShop();
        Messages();
        ReleaseVectors();
    }

    private static void Check(bool condition, string rule)
    {
        if (!condition) throw new InvalidOperationException("Fate dice " + rule);
    }

    private static FateRun Equipped(params Fragment[] ids) =>
        ids.Aggregate(FateRun.Start(3), (run, id) => run.Acquire(id));

    private static void Inventory()
    {
        Check(FateRun.Load("invalid", 2).Slots == 4, "missing relic data uses current act");
        var run = FateRun.Load("""
            {"Version":1,"Equipped":["REROLL","SEVEN_SEAL","WIDE_EDGE","REROLL"],
             "Bag":["MIRROR","REROLL","MISSING",null],"Cracks":-1,"Swordheart":-3}
            """);
        Check(run.Equipped.SequenceEqual([Reroll, SevenSeal]) && run.Bag.SequenceEqual([Mirror, WideEdge]),
            "normalize inventory and preserve overflow order");
        Check(ReferenceEquals(run.Acquire(Mirror), run) && run.Swordheart == 0, "duplicate fragment");
        Check(run.SetEquipped(Mirror, true, false) == run, "no room");
        Check(run.SetEquipped(Reroll, false, true) == run, "locked loadout");
        run = run.SetEquipped(Reroll, false, false).SetEquipped(Mirror, true, false);
        Check(run.Equipped.SequenceEqual([SevenSeal, Mirror]), "equip from bag");
        run = run.Crack().Crack().Crack().Crack();
        Check(run.Capacity == 0 && run.RawPenalty == 6 && run.Bag.SequenceEqual([WideEdge, Reroll, Mirror, SevenSeal]),
            "last fragment falls out first; excess cracks penalize raw rolls");
        Check(new FateCombat(run).Draw(() => 4) == 1, "raw floor");
        run = run.Repair().Repair().Repair().FinishCombat(19, true);
        Check(run.Swordheart == 7 && run.Capacity == 2 && run.Equipped.IsEmpty && run.Revision == 11,
            "repair, boss slot, swordheart and versioning");
        Check(FateRun.Load(run.Save()).Save() == run.Save(), "save round trip");
        Check(FateRun.Start(90).FinishCombat(13, false, 11) is { Slots: 5, Swordheart: 11 },
            "late acts and modified swordheart cap");
    }

    private static void Encounter()
    {
        var combat = new FateCombat(Equipped(Floor, Reroll, LuckyNumbers, Mirror, SevenSeal));
        var faces = new Queue<int>([10, 7, 3]);
        Check(combat.Draw(faces.Dequeue) == 7 && combat.Draw(faces.Dequeue) == 3,
            "reroll only once per encounter");
        Check(combat.Evaluate(7, true, false, false) == (7, 100, true)
            && combat.Evaluate(7, true, true, false) == (20, 20, false)
            && combat.Evaluate(7, false, false, true) == (7, 7, false), "lucky, floor and inherited dice");
        Check(combat.IsMirror(11) && combat.IsMirror(99) && !combat.IsMirror(110), "mirror range");
        Check(combat.RegularSwordheart(14) == 2 && combat.RegularSwordheart(17) == 1
            && combat.RegularSwordheart(18) == 0, "seven seal");
        combat = new(Equipped(FirstMove, ProtagonistPrivilege, Acceleration));
        Check(combat.BeginRoll(1) == 2 && combat.BeginRoll(1) == 1 && combat.BeginRoll(2) == 2
            && combat.PercentBonus == 10, "first roll and extra dice");
        combat = new(Equipped(AllIn, FirstMove, ProtagonistPrivilege, Acceleration, SwordSong));
        Check(combat.BlocksAdvantage && combat.BeginRoll(1) == 0 && combat.PercentBonus == 25
            && combat.CriticalSwordheart == 4, "all in and sword song");
        combat = new(Equipped(WideEdge, WildDie, LastStand, RoundNumber, HawkEye));
        Check(combat.CriticalRange(true) == 12 && combat.CriticalRange(false) == 7, "critical threshold");
        var effects = combat.Effects(10, true, true) + combat.Effects(100, true, false);
        Check(effects == new FateEffects(1, 1, 2), "stacked effects");
        List<int> log = [];
        ValueTask Write(int n) { log.Add(n); return ValueTask.CompletedTask; }
        effects.ResolveAsync(() => true, Write, Write, Write).GetAwaiter().GetResult();
        Check(log.SequenceEqual([7, 2, 2]), "self damage precedes fragile and draw");
        log.Clear();
        effects.ResolveAsync(() => log.Count == 0, Write, Write, Write).GetAwaiter().GetResult();
        Check(log.SequenceEqual([7]), "stop on lethal damage");
    }

    private static void RewardsAndShop()
    {
        var room = new FateRoom(0, "0:3:4:1:Elite:ABC");
        var run = FateRun.Start();
        var elite = room.Rewards(run, false);
        Check(elite.Choices.SequenceEqual([WildDie, Reroll, RoundNumber]), "elite offer order");
        Check(room.Rewards(run, true).Choices.SequenceEqual([FirstMove, SevenSeal, Mirror]), "boss offer order");
        Check(run.Claim(elite.Receipt, Reroll) == run, "missing receipt");
        var claimed = elite.State.Claim(elite.Receipt, Reroll);
        Check(claimed.Revision == 3 && claimed.Claim(elite.Receipt, WildDie) == claimed
            && room.Rewards(claimed, false).Choices.IsEmpty, "single claim");
        Check(room.Stock(run).SequenceEqual([new ShopItem(WildDie, 120, false), new ShopItem(RoundNumber, 80, false)]),
            "shop prices");
        string key = FateRoom.Key(0, (3, 4), 1, "Elite", "ABC");
        Check(room.Buy(run, key, WildDie, 119).State == run && room.Buy(run, "other", WildDie, 900).State == run
            && room.Buy(run, key, SevenSeal, 900).State == run, "funds, room and stock checks");
        var purchase = room.Buy(run, key, WildDie, 120);
        Check(purchase.GoldSpent == 120 && purchase.State.Revision == 2 && room.Stock(purchase.State)[0].Sold
            && room.Buy(purchase.State, key, WildDie, 120).GoldSpent == 0, "sold slot remains visible");
        var taken = room.Steal(purchase.State, true);
        Check(room.Steal(run, false) == run && room.Stock(taken).All(i => i.Sold)
            && room.Steal(taken, true) == taken, "parasol skips sold entries");
        for (int i = 0; i < 65; i++)
            run = new FateRoom(0, $"r{i}").Rewards(run, true).State;
        Check(run.Receipts.Length == 64 && run.Receipts[0] == "fate:r1", "receipt eviction");
    }

    private static void Messages()
    {
        var room = new FateRoom(0, "0:3:4:1:Elite:ABC");
        var reward = room.Rewards(FateRun.Start(), false);
        var state = reward.State;
        var request = new FateRequest(FateOperation.Claim, Reroll, reward.Receipt);
        var bytes = request.Encode();
        Check(Encoding.UTF8.GetString(bytes) ==
            """{"Op":2,"Fragment":"REROLL","Receipt":"fate:0:3:4:1:Elite:ABC","ShopKey":null}"""
            && FateRequest.Decode(bytes) == request, "release message format");
        Check(FateRequest.Decode("""{"Op":3,"Fragment":"REROLL"}"""u8) == null
            && FateRequest.Decode("""{"Op":17,"Fragment":"MIRROR"}"""u8) == null
            && FateRequest.Decode("{"u8) == null, "invalid requests");
        Check(request.Apply(state, false, reward).State.Owns(Reroll)
            && (request with { Id = SevenSeal }).Apply(state, false, reward).State == state,
            "only offered fragments can be claimed");
        var buy = new FateRequest(FateOperation.Buy, WildDie, ShopKey: "0:3:4:1:Elite:ABC");
        var result = buy.Apply(state, false, shop: room, gold: 120);
        Check(result.GoldSpent == 120 && result.State.Owns(WildDie), "local shop pricing");
        var unequip = new FateRequest(FateOperation.Unequip, WildDie);
        Check(unequip.Apply(result.State, true).State == result.State
            && unequip.Apply(result.State, false).State.Bag.Contains(WildDie), "combat lock");
    }

    private static void ReleaseVectors()
    {
        // Captured from 1.4.0.15. Each line combines elite, boss and shop results in order.
        // Include non-BMP text because room keys use UTF-16 units, not Unicode scalar values.
        var lines = new StringBuilder();
        for (int i = 0; i < 1024; i++)
        {
            ulong seed = unchecked(0x834789CC52614ACDUL * (ulong)i);
            var room = new FateRoom(seed, FateRoom.Key(2, (i % 7, i % 15), 1, "Elite", "遭遇🎲"));
            var run = FateRun.Start();
            foreach (var f in Fragments.Catalog)
                if ((seed & (1UL << (int)f.Id)) != 0)
                    run = run.Acquire(f.Id);
            foreach (var boss in new[] { false, true })
                lines.AppendJoin(',', room.Rewards(run, boss).Choices.Select(id => id.Info().Key)).Append('|');
            foreach (var item in room.Stock(run))
                lines.Append(item.Id.Info().Key).Append(':').Append(item.Price).Append(',');
            lines.Append('\n');
        }
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(lines.ToString())));
        Check(digest == "BFE2B9F91DE3C60A60B9DBF4FBF0D97F62E6E92F863F1F320BD9183F2B946B52",
            $"release offer digest ({digest})");
    }
}
