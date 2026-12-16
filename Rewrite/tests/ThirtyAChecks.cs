using System.Text.Json;
using HBRGOSakiMod.ThirtyA;
using static HBRGOSakiMod.ThirtyA.Song;

namespace HBRGOSakiMod.Tests;

internal static class ThirtyAChecks
{
    private static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("30A • " + reason);
    }

    internal static void Run()
    {
        using var contract = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "contracts/steam.json")));
        var exclusive = contract.RootElement.GetProperty("cards").EnumerateArray()
            .Where(item => item.GetProperty("pools").EnumerateArray().Select(p => p.GetString()).SequenceEqual(["30A"]))
            .Select(item => item.GetProperty("id").GetString()!).ToHashSet(StringComparer.Ordinal);
        Check(exclusive.Count == 86 && Songs.All.Length == exclusive.Count && Songs.ById.Count == exclusive.Count
            && exclusive.SetEquals(Songs.All.Select(song => song.Key)), "exclusive cards");
        var ready = new SongState(true, false, true, 1, 2, 4, true, true, 37, 24, 5, 6);
        foreach (var sheet in Songs.All)
        {
            Check(sheet.Cost >= 0 && sheet.UpgradedCost <= sheet.Cost, sheet.Key);
            Check(sheet.Stats.Select(v => v.Key).Distinct().Count() == sheet.Stats.Length, sheet.Key);
            Check(ready.Allows(sheet, true) == !sheet.Has(Trait.Fallen), sheet.Key);
        }
        var empty = default(SongState);
        Check(!empty.Allows(Songs.ById[Gluttony], false) && !empty.Allows(Songs.ById[Embrace], true), "missing phantom");
        Check((empty with { Fallen=true }).Allows(Songs.ById[Embrace], false), "revive");
        Check(!ready.Allows(Songs.ById[WorldThatWillCome], false), "40 actions needed");
        Check(!(ready with { SpareLevels=1 }).Allows(Songs.ById[OpenDestiny], true), "training material sum");
        Check(ready.Damage(Songs.ById[ScarLedger], false) == 62 && ready.Damage(Songs.ById[ScarLedger], true) == 96,
            "capped ledger");
        Check(ready.Damage(Songs.ById[SacrificialAttack], true) == 35 &&
            ready.Damage(Songs.ById[BuryYesterday], false) == 48, "level damage");

        var plain = new PhantomEntry(1, "MONSTER.SMALL_HOPPER");
        var elite = new PhantomEntry(2, "MONSTER.ELITE", 2);
        var boss = new PhantomEntry(3, "MONSTER.BOSS", 4);
        Check(plain.Level == 1 && plain.Cost == 10 && plain.Gain(9).Level == 1 && plain.Gain(10).Cost == 15 &&
            plain.Gain(24).Level == 2 && plain.Gain(25).Level == 3, "level thresholds");
        Check(plain.Gain(100).LevelBy(-100).Level == 1 && plain.Gain(long.MaxValue).Experience == 1_000_000_000,
            "bounded gains");
        Check(plain.Attack == 30 && elite.Attack == 12 && boss.Attack == 0 && boss.Maximum(600, -4) == 56
            && elite.Maximum(150, 3) == 78 && plain.Maximum(1,-40) == 1, "rank and HP scaling");
        Check(plain.LevelBy(11).Defense == 50 && plain.LevelBy(2).Roll == 2, "mitigation and roll");
        Check(PhantomEntry.Reward(3,true) == 4 && PhantomEntry.Reward(4,true,true) == 12, "XP multipliers");

        var donor = elite.LevelBy(2).Fuse(boss, "AssassinRubyRaider");
        var joined = plain.Fuse(donor, "SmallHopper");
        Check(joined.ExtraAttack == 10 && joined.ExtraHealth == 5 && joined.BonusDp == 1 &&
            joined.Bonus("AssassinRubyRaider") == 2.5m, "half inheritance");
        Check(PhantomEntry.Parse(joined.Encode()).Single().Encode() == joined.Encode(), "nested save round trip");
        Check(PhantomEntry.Parse(joined.Encode() + "\n" + joined.Encode()).Select(e => e.Serial).Distinct().Count() == 2,
            "stable unique serials");
        var training = new Training(1, [2, 3], false, []);
        var result = training.Apply([plain, donor, boss], s => s, true, true, out bool full);
        Check(full && result is [{ Experience:9, ExtraAttack:20 }] && result[0].Bonus("AssassinRubyRaider") == 5,
            "full inheritance only once");
        Check((training with { Devour=true }).Apply([plain, donor, boss], s => s, true, true, out full)
            is [{ Experience:18, ExtraAttack:0 }] && !full, "double XP without upgrades");
        Check(!(training with { Materials=[1,2] }).Valid && !(training with { Materials=[2,2] }).Valid &&
            training.Apply([plain, donor], s => s, true, true, out _) == null, "reject stale or duplicate materials");
        var filled = plain.Fuse(elite,"Flyconid").Fuse(elite,"BruteRubyRaider")
            .Fuse(elite,"AxeRubyRaider").Fuse(elite,"AssassinRubyRaider");
        var overflow = new Training(1, [2], false, []);
        Check(overflow.Apply([filled,elite], _ => "SmallHopper", false, true, out _) == null, "no silent slot replacement");
        var trimmed = (overflow with { Discard=[1] }).Apply([filled,elite], _ => "SmallHopper", false,true,out _);
        Check(trimmed is [{ BonusDp:1 }] && trimmed[0].Effects.Count == 4, "explicit replacement");
    }
}
