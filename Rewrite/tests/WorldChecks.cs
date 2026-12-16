using HBRGOSakiMod.World;
using HBRGOSakiMod.Shared;
using Form = HBRGOSakiMod.Cards.Form;
using System.Text.Json;

namespace HBRGOSakiMod.Tests;

internal static class WorldChecks
{
    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }

    internal static void Run()
    {
        var index = Bestiary.Enemies.ToDictionary(p => p.Id);
        Require(index.Count == 42 && Bestiary.Groups.Select(g => g.Id).Distinct().Count() == 63, "encounter counts");
        foreach (var group in Bestiary.Groups)
        {
            Require(group.Members.Length > 0 && group.Act is >= 0 and <= 4, group.Id);
            foreach (var member in group.Members)
            {
                var pattern = index[member.Species].Variants[member.Variant];
                Require(member.Start >= 0 && member.Start < pattern.Armored.Length, group.Id + " opener");
            }
        }
        foreach (var foe in Bestiary.Enemies)
        {
            Require(foe.Minimum > 0 && foe.Minimum <= foe.Maximum && foe.ToughMinimum <= foe.ToughMaximum, foe.Id);
            for (int n = 0; n < foe.Variants.Length; n++)
            {
                var sequence = foe.Variants[n];
                Require(sequence.Armored.Length > 0, foe.Id + " rotation");
                foreach (var step in sequence.Armored.Concat(sequence.Broken))
                foreach (var pick in step.Options)
                    Require(pick.Weight > 0 && foe.ByName.ContainsKey(pick.Name), foe.Id + " " + pick.Name);
                foreach (bool last in new[] { false, true })
                {
                    var cycle = new Rotation();
                    cycle.Reset(n);
                    for (int turn = 0; turn < 60; turn++)
                    {
                        bool broken = turn >= 20 && turn < 40;
                        var action = cycle.Next(foe, broken, turn % 3 == 1, limit => last ? limit - 1 : 0);
                        Require(action.Count(last) > 0 && cycle.Exposed == (broken && sequence.Broken.Length > 0), foe.Id);
                    }
                }
            }
            for (int phase = 1; phase < foe.Lives; phase++)
                Require(foe.NextLife(phase, true) > foe.NextLife(phase, false) && foe.NextLife(phase, false) > 0, foe.Id);
        }
        var boss = new BossCycle();
        boss.Complete("LASER_BIND");
        boss.Complete("PRISM_RAY");
        Require(boss.ForcedMove("DIAMOND_EYEBALL", true) == "DP_REMAINING_CHECK", "DP warning");
        boss.Complete("DP_REMAINING_CHECK");
        Require(boss.ForcedMove("DIAMOND_EYEBALL", true) == "DIVIDE_EXPLOSION", "DP explosion");
        boss.Break();
        Require(boss.ForcedMove("DIAMOND_EYEBALL", true) == null, "break cancels pending explosion");
        boss.Warp();
        for (int step = 0; step < 3; step++)
        {
            Require(boss.ForcedMove("FLAT_HAND", true) == null, "early death spear");
            boss.Complete("ATTACK_ALL");
        }
        Require(boss.ForcedMove("FLAT_HAND", true) == "DEATH_SPEAR" && !boss.Accepts(false, 100) &&
            boss.Accepts(true, 1) && boss.Accepts(null, 40) && !boss.Accepts(null, 39), "phase warp");
        boss.Complete("DEATH_SPEAR");
        Require(boss.ForcedMove("FLAT_HAND", false) == null, "spear fired twice");
        Require(EnemyProfile.Explosion(24, 100) == 9 && EnemyProfile.Explosion(25, 100) == 16 &&
            EnemyProfile.Explosion(50, 100) == 25 && EnemyProfile.Explosion(75, 100) == 51, "explosion boundaries");
    }

    internal static void Shared()
    {
        using var data = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"contracts/steam.json")));
        var cards = data.RootElement.GetProperty("cards").EnumerateArray().ToDictionary(e => e.GetProperty("id").GetString()!);
        Require(SharedCatalog.ById.Count == 81 && SharedCatalog.Order.Select(c => c.Key).Distinct().Count() == 81, "shared count");
        foreach (var spec in SharedCatalog.Order)
        {
            var expected = cards[spec.Key];
            Require(spec.Pool == expected.GetProperty("pools")[0].GetString(), spec.Key);
            if (expected.TryGetProperty("cost", out var price))
                Require(spec.Price == price.GetInt32() && spec.Kind == expected.GetProperty("kind").GetString() &&
                    spec.Grade == expected.GetProperty("rarity").GetString() &&
                    spec.Target == expected.GetProperty("target").GetString(), spec.Key);
        }
        var concert = new SharedState { Crimson = 2 };
        Require(concert.CrimsonLoss(49) == 4 && concert.CrimsonLoss(9) == 0, "current DP rounding");
        concert.LiveConcert();
        concert.FinishTurn();
        concert.LiveConcert();
        Require(concert.AttackBoost == 60 && concert.Crimson == 1, "overlapping live buffs");
        concert.FinishTurn();
        Require(concert.AttackBoost == 30 && concert.CrimsonLoss(80) == 0, "independent expiration");
        concert.FinishTurn();
        Require(concert.AttackBoost == 0, "all concerts expired");
        CheckSongs();
        CheckSelections();
        var fate = new SharedState { FateDraw = 1, Guaranteed = true };
        var silent = HBRGOSakiMod.Cards.Play.RollAndPlan(HBRGOSakiMod.Cards.Card.Strike, false,
            new HBRGOSakiMod.Cards.Situation(default, 1),
            new HBRGOSakiMod.Senses.SoulDice(() => throw new InvalidDataException("Fate drew a die")), 1, shared: fate);
        Require(silent?.Roll == HBRGOSakiMod.Senses.RollResult.Disabled && fate.Guaranteed, "Fate bypass");
        var music = new SharedState { Song = 2, TinyMoments = true, Crimson = 1 };
        var rolled = music.Prepare(new(HBRGOSakiMod.Overdrive.CardKind.Attack));
        Require(rolled.Traits.HasFlag(HBRGOSakiMod.Senses.RollTraits.TinyMoments) &&
            rolled.Traits.HasFlag(HBRGOSakiMod.Senses.RollTraits.CrimsonBlade), "song and crimson roll traits");
        music.PrepareTurn();
        Require(music.SongLevel == 3 && !music.TinyMoments, "song growth");
        music.ReturnSongToDraw = false;
        music.PrepareTurn();
        Require(music.SongLevel == 1, "spent song resets");
        Require(BowAttack.Plan(Requirement.Bow, false, 2, true) == new BowAttack(true, 1m) &&
            BowAttack.Plan(Requirement.Bow, true, 2, true) == new BowAttack(false, 1.5m) &&
            BowAttack.Plan(Requirement.Bow, false, 1, false) == new BowAttack(true, 1.25m) &&
            BowAttack.Plan(Requirement.Dual, false, 2, false, true) == new BowAttack(true, 1m) &&
            BowAttack.Plan(Requirement.Dual, true, 1, true) == new BowAttack(false, 1m), "bow targeting and bonus");
        var c = new Context(11, 19, 6, 20, 75, false);
        Require(SharedRules.Damage(Technique.SoulFinisher, true, c) == 19 &&
            SharedRules.Damage(Technique.DpSoulStrike, true, c) == 12 &&
            SharedRules.Damage(Technique.FatePoints, false, c with { Critical = true }) == 77, "conditional damage");
        Require(SharedRules.PayDp(Technique.SelfSacrificeSlash, false, 3) == 3 &&
            SharedRules.Counter(Technique.DpSoulStrike, true, c) == 9, "DP spending");
        int[] tiers = [0, 15, 30, 55, 80, 160];
        for (int i = 1; i < tiers.Length; i++)
            Require(SharedRules.RedLevel(tiers[i] - 1) == i && SharedRules.RedLevel(tiers[i]) == i + 1, "summon level");
    }

    private static void CheckSongs()
    {
        var music = new SharedState();
        Require(!music.PrepareSong(1) && music.Preparation == 1, "first preparation");
        music.PrepareTurn();
        Require(music.Song == 0 && !music.PrepareSong(1) && music.PrepareSong(1) && music.Song == 1,
            "third preparation grants one level-one song");
        Require(!music.PrepareSong(3) && music.Song == 1, "no duplicate high song");
        var opening = new SharedState();
        Require(opening.PrepareSong(3) && opening.Song == 1, "upgraded opener starts at level one");
        Require(SharedRules.SongAmount(0, 2) == 3 && SharedRules.SongAmount(5, 2) == 5, "song fallback");
        music.PrepareTurn();
        music.PrepareTurn();
        music.PrepareTurn();
        Require(music.Song == 3, "ordinary cap");
        music.ScheduleSong(Technique.ShadowDanceSong);
        music.RaiseSongStart();
        Require(music.ReturnSongToDraw == false && music.Song == 3, "growth applies on return");
        music.BlueSkyBonus = 12;
        music.Guard = music.TinyMoments = true;
        music.LostMelody = 1;
        music.PrepareTurn();
        Require(music.Song == 2 && !music.Guard && !music.TinyMoments && music.BlueSkyBonus == 0 &&
            music.LostMelody == 1, "next turn resets temporary buffs only");
        music.ReturnSongToDraw = null;
        music.PrepareTurn();
        music.RaiseSongStart();
        music.RaiseSongStart();
        music.AddCriticalSongs(long.MaxValue);
        Require(music.Song == 4 && music.SongLevel == 3, "critical layers capped by starting level");
        music.ScheduleSong(Technique.LostDaysSong);
        Require(music.ReturnSongToDraw == true, "lost days returns to draw");
        Require(!Selections.WaiveEnergy(2, 1.99m, false) && !Selections.WaiveEnergy(2, 2, true) &&
            Selections.WaiveEnergy(1, 2, false) && !Selections.WaiveEnergy(0, 3, false), "lost melody price");
        Require(Selections.SpendWaiver(true, false, true, false) && !Selections.SpendWaiver(true, true, true, false) &&
            !Selections.SpendWaiver(true, false, false, false) && !Selections.SpendWaiver(false, false, true, false),
            "pay a free play only once");
    }

    private static void CheckSelections()
    {
        var offers = SharedCatalog.Order.Where(c => Selections.ArrowOption(c.Id)).Select(c => c.Id).ToHashSet();
        Require(offers.SetEquals([Technique.SlideStep, Technique.MimicExorcismArrow, Technique.MimicFullBodyShot,
            Technique.HangingShot, Technique.ChargedShot, Technique.PiercingShot, Technique.MimicDivineCraft,
            Technique.MimicIceFlowerThousandArrows]), "arrow candidates exclude itself and Focused Shot");
        Require(Selections.ReturnCount(false, 8) == 3 && Selections.ReturnCount(true, 8) == 5 &&
            Selections.ReturnCount(true, 2) == 2, "discard recovery count");
        var stack = new Stack<int>();
        foreach (int card in Selections.PushOrder(new[] { 7, 3, 9 })) stack.Push(card);
        Require(stack.SequenceEqual([7, 3, 9]), "first selected first drawn");
        Require(Selections.Imitable(true, true, true, false) && !Selections.Imitable(false, true, true, false) &&
            !Selections.Imitable(true, false, true, false) && !Selections.Imitable(true, true, false, false) &&
            !Selections.Imitable(true, true, true, true), "imitation history boundaries");
        Require(Selections.ReuseTarget(true, false, true, false) && Selections.ReuseTarget(true, true, false, true)
            && !Selections.ReuseTarget(false, false, true, false) && !Selections.ReuseTarget(true, true, true, false)
            && !Selections.ReuseTarget(true, true, false, false), "imitation target must be alive and eligible");
        Require(Selections.Replay(2, false) && !Selections.Replay(2, true) && !Selections.Replay(0, false),
            "manual replay charges");
        Require(Selections.Opposite(Form.Bow, true, true, false, false) == Requirement.Dual &&
            Selections.Opposite(Form.Dual, true, true, false, false) == Requirement.Bow &&
            Selections.Opposite(Form.Bow, true, true, true, false) == Requirement.None &&
            Selections.Opposite(Form.Dual, true, true, false, true) == Requirement.None &&
            Selections.Opposite(Form.Normal, true, true, false, false) == Requirement.None,
            "opposite stance follows the owner and suppresses recursion");
        var shot = SharedCatalog.ById[Technique.MimicFullBodyShot];
        Require(Selections.ForUnfettered(shot, Requirement.Bow, false) &&
            !Selections.ForUnfettered(shot, Requirement.Bow, true) &&
            !Selections.ForUnfettered(shot with { Pool = "Deprecated" }, Requirement.Bow, false), "attack filters");
        var synergy = new SharedState { Synergy = true };
        for (int i = 0; i < 3; i++) synergy.Count(Requirement.Dual, true);
        Require(synergy.DualCount == 0, "dual copies excluded");
        synergy.Count(Requirement.Bow, false);
        synergy.Count(Requirement.Bow, true);
        Require(synergy.Count(Requirement.Bow, true) == Requirement.Dual && synergy.BowCount == 0, "bow copies counted");
        Require(!SharedRules.DirectAttack(Technique.HangingShot, true) &&
            !SharedRules.DirectAttack(Technique.ChargedShot, true) &&
            !SharedRules.DirectAttack(Technique.MimicFullBodyShot, false) &&
            SharedRules.DirectAttack(Technique.MimicFullBodyShot, true) &&
            !SharedRules.DirectAttack(Technique.DrinkTea, true), "skip non-damage actions");
        Require(SharedRules.Hits(Technique.MimicDreamBubble, 1, false) == 5 &&
            SharedRules.Hits(Technique.ConsecutiveSlash, 1, true) == 6 &&
            SharedRules.FullBodyDestruction(46.875m, false) == 4 &&
            SharedRules.FullBodyDestruction(46.875m, true) == 9, "multi-hit and destruction math");
    }
}
