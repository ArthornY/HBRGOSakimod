using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.ThirtyA;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using HBRGOSakiMod.Senses;
using HBRGOSakiMod.Overdrive;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Runs;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.ValueProps;
using static HBRGOSakiMod.ThirtyA.Song;

namespace HBRGOSakiMod.Runtime;

internal sealed partial class PhantomBattle
{
    private bool wounded, soaring;
    private AttackCommand? intercepted;
    private readonly HashSet<Creature> softened = [];
    internal decimal GuardedReduction => intercepted == null ? Reduction : 50 + Reduction / 2;

    internal async Task Shield(AttackCommand command)
    {
        int layers = Gene("FlatHand");
        if (Main == null || layers == 0 || command.TargetSide != Self.Side || command.Attacker is not { IsEnemy:true }
            || !command.DamageProps.IsPoweredAttack()) return;
        var dice = RollControl.Create(owner);
        var roll = dice.Roll(new RollRequest(CardKind.Other)
        {
            Use = RollUse.Additional, Round = Battle.RoundNumber,
            Charge = SharedPlay.For(owner)?.Charge ?? 0, Advantage = owner.GetRelic<GuideLittleHand>() is { Available: true } ? 1 : 0,
            Modifiers = [new("Phantom", (int)Effective.Roll, ModifierType.Flat), new("Garden", GardenContent.RollBonus(owner))]
        });
        if (roll.Best.Score > 100 - 33 * Math.Pow(1.5, Math.Min(3,layers - 1))) intercepted = command;
        await RewardCatalog.OnRoll(owner, new BlockingPlayerChoiceContext(), roll);
    }

    internal void FinishShield(AttackCommand command)
    {
        if (intercepted == command) intercepted = null;
    }

    [HarmonyPatch(typeof(AscensionHelper), nameof(AscensionHelper.HasAscension))]
    private static class Ascension
    {
        private static void Postfix(AscensionLevel level, ref bool __result)
        {
            if (!__result || level is not (AscensionLevel.DeadlyEnemies or AscensionLevel.ToughEnemies)
                || RunManager.Instance?.DebugOnlyGetState() is not { } run || Summoner.Value != null) return;
            int required = level == AscensionLevel.DeadlyEnemies ? 2 : 3;
            foreach (var player in run.Players)
                if (player.Character is HbrgoSaki30A && ThirtyABridge.Battle(player) is { Main: not null } live &&
                    live.Gene("MagiKnight") >= required) { __result = false; return; }
        }
    }

    private void SuppressAscension()
    {
        if (Gene("MagiKnight") < 1 || owner.RunState.AscensionLevel < 10 || WorldBattle.Enemies(Self) is not { } board)
            return;
        foreach (var enemy in Battle.HittableEnemies)
        {
            if (!softened.Add(enemy)) continue;
            board.Prepare(enemy);
            var prior = board.Read(enemy);
            decimal adjusted = Math.Max(1, decimal.Floor(prior.MaxDp / 1.5m));
            if (prior.MaxDp > adjusted) board.Store(enemy, prior.ChangeMaxDp(adjusted - prior.MaxDp));
        }
    }
    internal decimal Discount => Main == null ? 0 : active.Bonus("GlobeHead");

    private Task Buff(PlayerChoiceContext ctx, Creature unit, string name, decimal value)
    {
        if (decimal.Truncate(value) == 0 || !unit.IsAlive) return Task.CompletedTask;
        var model = ModelDb.AllPowers.FirstOrDefault(p => p.GetType().Name == name + "Power");
        if (model == null) return Task.CompletedTask;
        return PowerCmd.Apply(ctx, model.ToMutable(), unit, decimal.Truncate(value), Main ?? Self, null);
    }

    private async Task Child(PlayerChoiceContext ctx, string name, decimal level, decimal count = 1)
    {
        if (level <= 0 || count < 1 || ThirtyABridge.Find(name) is not { } source) return;
        for (int i = 0; i < count && Minions.Length < 6 && Main != null; ++i) await Spawn(ctx, source, (int)level);
    }

    private async Task SummonEffects(PlayerChoiceContext ctx, Creature unit)
    {
        soaring = wounded = false;
        if (active.Effects.Count == 0) return;
        SuppressAscension();
        decimal Sum(params string[] keys) => keys.Sum(k => active.Bonus(k));
        (string Name, decimal Amount)[] grants =
        [
            ("DoubleDamage", Sum("SoulNexus")),
            ("Strength", Sum("MysteriousKnight", "CeremonialBeast") + active.Bonus("TheLost", true)),
            ("CurlUp", Sum("LouseProgenitor")),
            ("Artifact", Sum("CubexConstruct", "PunchConstruct", "Chomper", "MechaKnight")),
            ("Slippery", Sum("Vantom", "Inklet")),
            ("Plating", Sum("LagavulinMatriarch", "SewerClam", "SlumberingBeetle", "LivingShield", "FrogKnight")
                + active.Bonus("MysteriousKnight", true)),
            ("Ritual", Sum("DampCultist", "CalcifiedCultist", "DevotedSculptor")),
            ("Territorial", Sum("Byrdonis")),
            ("Thorns", Sum("Toadpole", "SpinyToad")),
            ("Suck", Sum("FossilStalker")),
            ("Skittish", Sum("PhantasmalGardener"))
        ];
        foreach (var (name, amount) in grants) await Buff(ctx, unit, name, amount);
        await Buff(ctx, Self, "Strength", -Sum("TheLost"));
        await Buff(ctx, Self, "Dexterity", active.Bonus("TheForgotten",true));
        foreach (var (gene, power) in new[] { ("SkulkingColony", "HardenedShell"), ("Exoskeleton", "HardToKill") })
            if (active.Effects.Values.Any(f => f.Data.Name == gene))
                await Buff(ctx, unit, power, Math.Max(1, decimal.Floor(unit.MaxHp * Sum(gene) / 100)));
        var byHealth = Battle.HittableEnemies.OrderByDescending(e => e.CurrentHp).ToArray();
        foreach (var foe in byHealth.Take((int)Sum("BygoneEffigy"))) await Buff(ctx, foe, "Slow", 1);
        foreach (var foe in byHealth.Take((int)Sum("BowlbugRock"))) await Buff(ctx, foe, "Imbalanced", 1);
        await Child(ctx, "KinFollower", Sum("KinPriest"), active.Bonus("KinPriest", true));
        await Child(ctx, "ToughEgg", Sum("Ovicopter"), active.Bonus("Ovicopter", true));
        await Child(ctx, "Parafright", Sum("TheObscura"));
        await Child(ctx, "TorchHeadAmalgam", Sum("Queen"));
        await Child(ctx, "Axebot", Sum("Axebot"));
        string[] robots = ["Guardbot", "Noisebot", "Stabbot", "Zapbot"];
        for (int i = 0; i < Math.Min(6, active.Bonus("Fabricator", true)); i++)
            await Child(ctx, robots[owner.RunState.Rng.Niche.NextInt(robots.Length)], Sum("Fabricator"));
        await Fetch(ctx, (int)Sum("Aeonglass"));
        if (active.Bonus("BowlbugEgg", true) > 0)
        {
            var wave = Battle.CreateCard<MegaCrit.Sts2.Core.Models.Cards.IronWave>(owner);
            wave.EnergyCost.AddThisCombat(-1);
            CardCmd.ApplyKeyword(wave, CardKeyword.Exhaust);
            wave.DynamicVars.Damage.BaseValue += Sum("BowlbugEgg");
            wave.DynamicVars.Block.BaseValue += Sum("BowlbugEgg");
            await CardPileCmd.AddGeneratedCardToCombat(wave, PileType.Hand, owner);
        }
    }

    private async Task HalfLife(PlayerChoiceContext ctx, Creature unit)
    {
        if (!soaring && unit.IsAlive && unit.CurrentHp * 4m < unit.MaxHp && Gene("OwlMagistrate") > 0)
        {
            soaring = true;
            await Buff(ctx, unit, "Soar", 1);
        }
        if (wounded || unit.CurrentHp * 2m >= unit.MaxHp) return;
        wounded = true;
        await Buff(ctx, unit, "Strength", -active.Bonus("CeremonialBeast"));
        foreach (var enemy in Battle.HittableEnemies.ToArray())
        {
            await Buff(ctx, enemy, "Vulnerable", active.Bonus("TerrorEel"));
            await FragilePower.Apply(ctx, enemy, (int)active.Bonus("TerrorEel", true), unit);
        }
    }

    private async Task TurnEffects(PlayerChoiceContext ctx, Creature unit)
    {
        SuppressAscension();
        bonusDamage += active.Bonus("CalcifiedCultist", true);
        if (Turn == 2) await Block(unit, active.Bonus("Tunneler"));
        if (Turn == 6) await Buff(ctx, unit, "Strength", active.Bonus("TheInsatiable"));
        if (Turn == Math.Max(1, 5 - active.Bonus("BowlbugNectar")))
            await Buff(ctx, unit, "Strength", active.Bonus("BowlbugNectar", true));
    }

    private async Task ThirdAttack(PlayerChoiceContext ctx, Creature foe)
    {
        await Buff(ctx, foe, "Vulnerable", active.Bonus("Flyconid"));
        await Buff(ctx, foe, "Weak", active.Bonus("BowlbugSilk"));
        decimal extra = new[] { "AbyssKnocker", "TargetWireFrame", "DarkKnockerKiller", "AbyssKnockerKiller", "MolArms" }
            .Sum(name => active.Bonus(name));
        if (extra > 0) await WorldBattle.Hit(ctx, owner, null, foe, new Hit(extra) { Kind=HitKind.Fixed });
    }

    private async Task AfterAction(PlayerChoiceContext ctx, Creature unit, MoveState move)
    {
        if (active.Effects.Count == 0) return;
        var targets = Battle.HittableEnemies.ToArray();
        if (move.Intents.OfType<BuffIntent>().Any())
        {
            if (++buffs % 2 == 0)
                await Buff(ctx, unit, "Strength", active.Bonus("BruteRubyRaider") + active.Bonus("FlailKnight"));
            if (active.Bonus("HealHopper") > 0) await ShiftDp(ctx, (int)active.Bonus("HealHopper"));
            await Block(unit, active.Bonus("Seapunk"));
            foreach (var enemy in targets) await Buff(ctx, enemy, "Poison", active.Bonus("PhrogParasite"));
        }
        bonusDamage += active.Bonus("DevotedSculptor", true);
        await Buff(ctx, unit, "SteamEruption", active.Bonus("WaterfallGiant"));
        if (actions == 1) await Child(ctx, "EyeWithTeeth", active.Bonus("Fogmog"));
        bool third = swings > 0 && swings % 3 == 0 && move.Intents.OfType<AttackIntent>().Any();
        if (third)
        {
            await Child(ctx, "GasBomb", 1, active.Bonus("LivingFog"));
            var highest = targets.MaxBy(c => c.Monster?.NextMove?.Intents.OfType<AttackIntent>()
                .Sum(i => (i.DamageCalc?.Invoke() ?? 0) * i.Repeats) ?? 0);
            if (highest != null) await Buff(ctx, highest, "Strength", -active.Bonus("HauntedShip", true));
        }
        foreach (var enemy in targets)
        {
            if (actions == 1) await Buff(ctx, enemy, "Constrict", active.Bonus("SlitheringStrangler"));
            if (actions == 2) await Buff(ctx, enemy, "Weak", active.Bonus("ShrinkerBeetle"));
            if (actions > 1 && actions % 4 == 1) await Buff(ctx, enemy, "Strength", -active.Bonus("VineShambler"));
            if (third) await Buff(ctx, enemy, "Weak", active.Bonus("HauntedShip"));
            if (turnActions % 3 == 0)
            {
                await Buff(ctx, enemy, "Strength", -active.Bonus("HunterKiller"));
                await Buff(ctx, enemy, "Dexterity", -active.Bonus("HunterKiller"));
            }
            if (active.Bonus("SludgeSpinner") > 0 && actions % Math.Max(1, 5 - active.Bonus("SludgeSpinner")) == 0)
            {
                await Buff(ctx, enemy, "Weak", 1);
                await FragilePower.Apply(ctx, enemy, 1, unit);
            }
            if (actions % Math.Max(1,5 - active.Bonus("KnowledgeDemon",true)) == 0)
                await Buff(ctx, enemy, "Doom", active.Bonus("KnowledgeDemon"));
        }
    }
}
