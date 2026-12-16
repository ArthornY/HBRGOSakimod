using HBRGOSakiMod.Combat;

namespace HBRGOSakiMod.Tests;

public static class CombatChecks
{
    public static void Run()
    {
        SkillValues();
        DamageRouting();
        Destruction();
        Protection();
        Scaling();
        SettingsChecks.Run();
        Limits();
    }

    private static void Check(bool condition, string reason)
    {
        if (!condition) throw new InvalidOperationException($"Combat rule failed: {reason}");
    }

    private static void SkillValues()
    {
        Check(SkillPower.Damage(100) == 6 && SkillPower.Damage(150) == 9, "strike and upgrade");
        Check(SkillPower.Block(100) == 5 && SkillPower.Block(160) == 8, "defend and upgrade");
        Check(SkillPower.DamagePercent(0.06m) == 1 && SkillPower.BlockPercent(4) == 80, "reverse conversion");
        Check(SkillPower.Damage(125, 3) == 2.5m, "retain fractions between stages");
        var enemy = Combatant.Enemy(100, 20);
        var native = new Hit(6) { DefenseDownPercent = 30 }.WithNativeModifiers(2 + 3, .75m, 1.5m);
        Check(native.Preview(enemy) == 14 && native.DefenseDownPercent == 80,
            "strength and dummy before weak, vulnerable adds to fragile");
        Check(enemy.TakeHit(native).DpDamage == 14 && enemy.WithResources(100, 0).TakeHit(native).HpDamage == 14,
            "modifiers enter both resource routes exactly once");
        Check(new Hit(6) { Kind = HitKind.Fixed }.WithNativeModifiers(5, .75m, 1.5m).Preview(enemy) == 6,
            "fixed damage bypasses host modifiers");
        var split = Hit.Skill(125, 3) with { FlatBonus = .5m, DpMultiplier = 2 };
        Check(split.Preview(enemy) == 6, "round only after modifiers");
        var hit = new Hit(10)
        {
            FormMultiplier = 1.25m, ManualPercent = 20, AttackPercent = 30, TemporaryPercent = 20,
            DefenseDownPercent = 50, DpDefenseDownPercent = 25, FinalMultiplier = .75m
        };
        // 10 x (1.25 x 1.20 + 0.30 + 0.20) x (1 + 0.50 + 0.25) x 0.75
        Check(hit.Preview(enemy) == 26, "separate attack and defense groups");
        Check(hit.Preview(enemy.WithResources(100, 0)) == 22, "DP defense applies only to active DP");
        Check((hit with { Kind = HitKind.Fixed }).Preview(enemy) == 10, "fixed costs skip amplification");
        Check((hit with { AttackPercent = -200 }).Preview(enemy) == 0, "nonnegative damage");
        var strike = new Hit(20) { AttackPercent = 50, DefenseDownPercent = 50 };
        Check(strike.WithStrongestShield(1, 67).Preview(enemy) == 45, "shield threshold is strict");
        Check(strike.WithStrongestShield(1, 68).Preview(enemy) == 30, "shield subtracts from attack");
        Check(strike.WithStrongestShield(2, 51, true).Preview(enemy) == 22, "enhanced shield");
    }

    private static void DamageRouting()
    {
        var player = Combatant.Player(35).GainBlock(5);
        var guard = player.TakeHit(new(3));
        Check(guard.BlockSpent == 3 && guard.After.Dp == 70 && guard.After.Block == 2, "block first");
        var wall = guard.After.TakeHit(new(200));
        Check(wall.Damage == 200 && wall.BlockSpent == 2 && wall.DpDamage == 70 && wall.HpDamage == 0,
            "a DP break absorbs the rest of that hit");
        Check(wall.WeakApplied == 1 && wall.VulnerableApplied == 1 && wall.ClearCharge, "player break effects");
        Check(player.Block == 5 && player.Dp == 70, "preview and hits leave snapshots intact");
        var loss = wall.After.TakeHit(new(8));
        Check(loss.After.Hp == 27 && !loss.BrokeDp && loss.WeakApplied == 0, "follow-up hits HP");
        var fatal = loss.After.TakeHit(new(50));
        Check(fatal.HpDamage == 27 && !fatal.After.IsAlive && fatal.After.Heal(10).Hp == 0, "overkill");
        Check(fatal.After.TakeHit(new(50)).Damage == 0, "a dead target ignores later hits");

        var direct = player.TakeHit(new Hit(9) { Route = HitRoute.HpOnly, AttackPercent = 100 });
        Check(direct.HpDamage == 9 && direct.After is { Dp: 70, Block: 5 }, "direct HP loss");
        var shield = player.TakeHit(new Hit(12) { Route = HitRoute.DpOnly, DamageCap = 7 });
        Check(shield.DpDamage == 7 && shield.After.Block == 5, "direct DP loss obeys caps");
        Check(loss.After.TakeHit(new Hit(50) { Route = HitRoute.DpOnly }).HpDamage == 0, "no DP to spend");
        var piercing = new Hit(15) { Route = HitRoute.Unblockable };
        Check(player.TakeHit(piercing).After is { Dp: 55, Block: 5 }, "player DP catches unblockable hits");
        var phantom = Combatant.Phantom(54).GainBlock(12);
        Check(phantom.TakeHit(piercing).After is { Dp: 10, Hp: 39, Block: 12 }, "phantom bypass");
        var broken = phantom.TakeHit(new(28)).After;
        Check(broken.BreakTurns == 0 && broken.RecoverDp(7).After.Dp == 7, "phantom repairs after break");
    }

    private static void Destruction()
    {
        var enemy = Combatant.Enemy(1000, 10);
        var first = enemy.TakeHit(new Hit(6) { ExtraDpDamage = 1 });
        Check(first.DpDamage == 7 && first.After.Dp == 3, "shell bonus without passive mitigation");
        var broken = first.After.TakeHit(new Hit(30) { BreakPower = 3 });
        Check(broken.BrokeDp && broken.After is { BreakTurns: 2, DestructionPercent: 100, Hp: 1000 },
            "no gain from the breaking hit");
        Check(broken is { WeakApplied: 1, VulnerableApplied: 0, ClearCharge: true }, "enemy break effects");
        var second = broken.After.TakeHit(new Hit(5) { BreakPower = 1.5m, DestructionGainMultiplier = 1.5m });
        Check(second.After.DestructionPercent == 111.25m, "fractional break gain");
        var third = second.After.TakeHit(new(20));
        Check(third.HpDamage == 22 && third.After.DestructionPercent == 133.25m, "resolve each hit in order");
        foreach (var kind in new[] { HitKind.Effect, HitKind.Reaction })
        {
            var trigger = third.After.TakeHit(new Hit(20) { Kind = kind });
            Check(trigger.HpDamage == 26 && trigger.After.DestructionPercent == 133.25m, "non-attack effects");
        }
        var capped = third.After.TakeHit(new(40)).After;
        Check(capped.DestructionPercent == 150 && capped.TickBreak().BreakTurns == 1, "ordinary encounter");
        var restored = capped.TickBreak().TickBreak();
        Check(restored is { Dp: 10, DestructionPercent: 100, BreakTurns: 0 }, "break expires on owner turn");
        Check(restored.ExtendBreak(3).BreakTurns == 0, "extend only an active break");
        foreach (var tier in new[] { EncounterTier.Boss, EncounterTier.Elite })
        {
            var boss = Combatant.Enemy(100, 1, tier).TakeHit(new(100)).After;
            Check(boss is { BreakTurns: 3, DestructionLimit: 300 }, "boss and elite rules");
            Check(boss.ExtendBreak(2).BreakTurns == 5 && boss.DoubleDestruction().DestructionPercent == 200,
                "card actions can extend break and double total rate");
            Check(boss.ConfigureDestruction(210, true).DestructionLimit == 1020, "bonuses before doubling");
        }

        var early = Combatant.Enemy(100, 100).TakeHit(new Hit(20) { DestructionThroughDp = true }).After;
        Check(early.DestructionPercent == 120 && new Hit(20).Preview(early) == 20, "early destruction is personal");
        Check(new Hit(20) { DestructionThroughDp = true }.Preview(early) == 22, "half effect through DP");
    }

    private static void Protection()
    {
        var player = Combatant.Player(35).WithResources(20, 45);
        var charged = player.RecoverDp(50, ceilingPercent: 110);
        Check(charged.Restored == 39 && charged.Overflow == 11 && charged.After.Dp == 84, "120% overcharge");
        Check(charged.After.RecoverDp(3).After.Dp == 84, "ordinary recovery preserves excess");
        Check(charged.After.TakeHit(new(14)).After.DpCeilingPercent == 100, "forget exhausted ceiling");
        Check(player.RecoverDp(100, ceilingPercent: 125.1m).After.Dp == 88, "store whole ceiling percentages");
        Check(player.Rest(7) is { Hp: 27, Dp: 59 }, "same share recovered on rest");
        Check(player.AncientRecovery(true) is { Hp: 32, Dp: 65 }, "80% of both missing resources");
        Check(player.ChangeMaxHp(4) is { MaxHp: 35, MaxDp: 74, Dp: 49 }, "permanent max HP redirects to DP");
        Check(player.ChangeMaxHp(-30) is { MaxHp: 35, MaxDp: 40, Dp: 40 }, "shrunken maximum");
        var broken = player.SpendDp(45);
        Check(broken.Rest(7).Dp == 0 && broken.ChangeMaxDp(10).Dp == 0, "ordinary gains cannot revive a player");
        Check(broken.ReviveDp().Dp == 21 && player.ReviveDp().Dp == 45, "campfire revive");
        Check(broken.AncientRecovery(true) is { Hp: 20, Dp: 56 }, "ancient revive replaces HP healing");
        Check(broken.ReviveDp(30, Combatant.DpRecoveryFactor(1)).Dp == 10, "disabled halves recovery");
        Check(player.RecoverDp(8, Combatant.DpRecoveryFactor(2)).Restored == 0, "two disabled stacks");
    }

    private static void Scaling()
    {
        var settings = new EnemyScaling();
        Check(settings.NativeEnemy(100, 1).MaxDp == 30, "first act shell");
        Check(settings.NativeEnemy(100, 2).MaxDp == 45, "second act shell");
        Check(settings.NativeEnemy(100, 3, ascension: 10).MaxDp == 97, "enhanced late shell");
        Check(settings.NativeEnemy(100, 4, ascension: 10, suppressShellBonus: true).MaxDp == 65, "suppression");
        var scaled = settings with
        {
            HealthPercent = 125, HealthGrowthPercent = 20, ShellGrowthPercent = 50,
            DamagePercent = 200, DamageGrowthPercent = 25
        };
        Check(scaled.NativeEnemy(100, 2) is { MaxHp: 150, MaxDp: 101 }, "scale HP before scaling the shell");
        Check(scaled.DamageMultiplier(3) == 3.125m, "compound per-act damage growth");
        Check((scaled with { ShellPercent = 0 }).NativeEnemy(50, 3).Dp == 0, "shell disabled");
        Check(scaled.DamageMultiplier(int.MaxValue) == 999_999_999, "endless run damage cap");
        Check(scaled.NativeEnemy(100, int.MaxValue).MaxDp == Combatant.StatLimit, "endless run DP cap");
    }

    private static void Limits()
    {
        var target = Combatant.Enemy(decimal.MaxValue, 0);
        Check(target.Hp == Combatant.StatLimit, "large HP cap");
        var hit = new Hit(decimal.MaxValue) { FormMultiplier = decimal.MaxValue, TemporaryPercent = decimal.MaxValue };
        Check(hit.Preview(target) == 2_000_000_000, "saturate before the single-hit limit");
        Check(hit.AttackMultiplier == 21_474_837.48m, "temporary cap includes intrinsic excess");
        Check((hit with { DamageCap = 12.8m }).Preview(target) == 12, "lower local cap");
        var phantom = Combatant.Phantom(100);
        Check(hit.WithHealthCap(phantom, 30).WithHealthCap(phantom, 60, 27).Preview(phantom) == 30,
            "per-hit limit tighter than remaining turn limit");
        Check(hit.WithHealthCap(phantom, 60, 61).Preview(phantom) == 0, "turn limit exhausted");
        Check((hit with { FinalMultiplier = 0 }).Preview(target) == 0, "zero can negate a saturated hit");
        Check(SkillPower.DamagePercent(decimal.MaxValue) == decimal.MaxValue, "saturate conversions");
    }
}
