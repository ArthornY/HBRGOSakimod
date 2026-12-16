using HarmonyLib;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.ThirtyA;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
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
    private int swings, buffs, copies, extraHits, shieldInstead, turnActions;
    private bool sweep;
    private readonly List<MonsterModel> nextFusion = [];
    private readonly Dictionary<Creature, int> streak = [];
    private MoveState? Intent => Main?.Monster?.NextMove;
    private bool Quiet => Intent is { } move && !move.Intents.OfType<AttackIntent>().Any();
    private bool Mixed => Intent?.Intents.Any(i => i is not AttackIntent) == true;
    private decimal IntentTotal => Intent?.Intents.OfType<AttackIntent>().Sum(i => (i.DamageCalc?.Invoke() ?? 0) * i.Repeats) ?? 0;
    private Creature? Enemy()
    {
        var list = Battle.HittableEnemies;
        return list.Count > 0 ? list[owner.RunState.Rng.CombatTargets.NextInt(list.Count)] : null;
    }

    internal static Hit Modifiers(Creature source, Creature target, CardModel? card, Hit hit)
    {
        decimal flat = source.GetPowerAmount<StrengthPower>() + source.GetPowerAmount<VigorPower>()
            + target.GetPowerAmount<PhantomPollutionPower>();
        decimal weak = source.GetPower<WeakPower>()?.ModifyDamageMultiplicative(
            target, hit.Units + flat, ValueProp.Move, source, card) ?? 1;
        decimal vulnerable = target.GetPower<VulnerablePower>()?.ModifyDamageMultiplicative(
            target, hit.Units + flat, ValueProp.Move, source, card) ?? 1;
        if (source.HasPower<DoubleDamagePower>()) hit = hit with { FinalMultiplier = 2 * hit.FinalMultiplier };
        return hit.WithNativeModifiers(flat, weak, vulnerable);
    }

    internal async Task Act(PlayerChoiceContext ctx, Creature? target = null, int extra = 0)
    {
        if (Main is not { } unit || Intent is not { } move || Battle.HittableEnemies.Count == 0) return;
        int repeat = 1 + copies;
        copies = 0;
        for (int i = 0; i < repeat && unit == Main && Battle.HittableEnemies.Count > 0; i++)
        {
            actions++;
            turnActions++;
            await Execute(ctx, unit, move, target, i == 0 ? extra : 0);
            if (Main != unit) break;
            if (!onceAction && Power(InMyName) > 0)
            {
                await PowerCmd.Apply<StrengthPower>(ctx, unit, Power(InMyName), Self, null);
                await PowerCmd.Apply<StrengthPower>(ctx, Self, Power(InMyName), Self, null);
            }
            onceAction = true;
            if (owner.GetRelic<LetterArrivesThirtyA>() is { } letter) await letter.Act(ctx);
            foreach (var card in owner.PlayerCombatState!.Hand.Cards.OfType<NowIsTheTimeToReignHbrgoSaki>())
                if (card.EnergyCost.GetWithModifiers(CostModifiers.All) > 0) card.EnergyCost.AddThisCombat(-1);
            await AfterAction(ctx, unit, move);
        }
        Advance(unit, move);
    }

    private void Advance(Creature unit, MoveState prior)
    {
        if (!unit.IsAlive || unit.CombatState != Battle || Battle.HittableEnemies.Count == 0) return;
        unit.Monster?.MoveStateMachine?.OnMovePerformed(prior);
        unit.PrepareForNextTurn(Battle.HittableEnemies);
    }

    private async Task OrderMinions(PlayerChoiceContext ctx)
    {
        foreach (var unit in Minions)
        {
            if (unit.Monster?.NextMove is not { } move || Battle.HittableEnemies.Count == 0) continue;
            await Execute(ctx, unit, move, null, 0);
            Advance(unit, move);
        }
    }

    private async Task Execute(PlayerChoiceContext ctx, Creature unit, MoveState move, Creature? target, int extra)
    {
        using var action = new NararaShibaBossMonster.SummonAction();
        bool principal = unit == Main;
        var attacks = move.Intents.OfType<AttackIntent>().ToArray();
        var aid = attacks.Length > 0 ? GardenContent.TakeSupport(unit) : default;
        extra += aid.Extra;
        if (attacks.Length == 0)
        {
            // Run the monster's own status/defense move and redirect summons only inside this call.
            var previous = Summoner.Value;
            Summoner.Value = this;
            try { await move.PerformMove(Battle.HittableEnemies); }
            finally { Summoner.Value = previous; }
            if (!principal || Main != unit) return;
            if (!onceQuiet) Charge(Power(SilentOffering));
            onceQuiet = true;
            extraHits += Power(NeverEnding);
            if (Power(NeverEnding) > 0) await PowerCmd.Apply<StrengthPower>(ctx, unit, Power(NeverEnding), Self, null);
            await Block(unit, active.Bonus("CrossbowRubyRaider"));
            return;
        }

        if (principal && shieldInstead > 0)
        {
            await Block(unit, decimal.Floor(IntentTotal / 2) + shieldInstead - 1);
            return;
        }

        var victim = target is { IsEnemy:true, IsHittable:true } ? target : Enemy();
        if (victim == null) return;
        Creature[] targets = principal && sweep ? Battle.HittableEnemies.ToArray() : [victim];
        decimal boost = 0;
        if (principal)
        {
            swings++;
            sweep = false;
            extra += extraHits + (int)active.Bonus("TurretOperator");
            extraHits = 0;
            if (swings == 1)
                extra += (int)new[] { "Mawler", "WireSlasher", "TargetWireFrameKiller", "BarrelWalker", "TriClaw" }
                    .Sum(n => active.Bonus(n));
            if (attacks.Sum(a => a.Repeats) > 1) extra += (int)active.Bonus("TrackerRubyRaider");
            boost = Attack + (owner.GetRelic<CheckmateThirtyA>()?.Consume() ?? 0);
        }
        foreach (var recipient in targets)
        {
            int combo = streak.GetValueOrDefault(recipient);
            int additional = extra;
            foreach (var part in attacks)
            {
                int n = Math.Clamp(part.Repeats + additional, 1, 1000);
                additional = 0;
                decimal damage = part.DamageCalc?.Invoke() ?? 0;
                if (principal && Gene("TheForgotten") > 0) damage += Self.GetPowerAmount<DexterityPower>();
                for (int i = 0; i < n && unit.IsAlive && recipient.IsHittable && Self.IsAlive; i++)
                {
                    var hit = Modifiers(unit, recipient, null, new Hit(damage)
                    {
                        AttackPercent = aid.Percent + (aid.Eye && WorldBattle.For(Battle).Read(recipient).Dp == 0 ? 50 : 0),
                        TemporaryPercent = boost + aid.Amplification + (principal ? Math.Min(6, combo) * 15 : 0),
                        FinalMultiplier = DriveHost.DamageFactor(owner)
                    });
                    var settled = await WorldBattle.Hit(ctx, owner, null, recipient, hit);
                    if (principal && settled.HpDamage > 0) bonusDamage += active.Bonus("FossilStalker", true);
                    if (settled.Settled <= 0 || !recipient.IsAlive) continue;
                    if (recipient.GetPowerAmount<FallingContinuallyPower>() is > 0 and var amount)
                        await PowerCmd.Apply<DoomPower>(ctx, recipient, amount, unit, null);
                    if (principal && swings % 3 == 0) await Buff(ctx, recipient, "Poison", active.Bonus("Myte"));
                }
            }
            if (!principal) continue;
            if (!recipient.IsAlive && Gene("ScrollOfBiting") > 0)
                Update(active with { ExtraHealth = active.ExtraHealth + Gene("ScrollOfBiting") });
            streak[recipient] = combo + 1;
            marked.Add(recipient);
            if (swings % 3 == 0 && recipient.IsAlive) await ThirdAttack(ctx, recipient);
        }
        if (unit.HasPower<VigorPower>()) await PowerCmd.Remove<VigorPower>(unit);
        if (!principal || unit != Main) return;
        bonusDamage += active.Bonus("SnappingJaxfruit") + active.Bonus("CeremonialBeast", true);
        await Block(unit, active.Bonus("Nibbit"));
        foreach (var material in nextFusion.ToArray())
            await Merge(ctx, new PhantomEntry(0, material.Id.ToString()), 1);
        nextFusion.Clear();
    }

    private static Task Block(Creature unit, decimal amount) =>
        amount > 0 && unit.IsAlive ? CreatureCmd.GainBlock(unit, amount, ValueProp.Unpowered, null) : Task.CompletedTask;

    private static readonly AsyncLocal<PhantomBattle?> Summoner = new();

    [HarmonyPatch(typeof(CreatureCmd), nameof(CreatureCmd.Add), typeof(MonsterModel), typeof(ICombatState),
        typeof(CombatSide), typeof(string))]
    private static class PetSummons
    {
        private static bool Prefix(MonsterModel monster, ICombatState combatState, ref Task<Creature> __result)
        {
            if (Summoner.Value is not { } source || source.Battle != combatState) return true;
            __result = source.Spawn(new BlockingPlayerChoiceContext(), monster, 1);
            return false;
        }
    }

    private async Task<Creature> Spawn(PlayerChoiceContext ctx, MonsterModel kind, int level)
    {
        var unit = Battle.CreateCreature(kind.IsMutable ? kind : kind.ToMutable(), Self.Side, null);
        var entry = new PhantomEntry(0, kind.Id.ToString()).LevelBy(level - 1);
        int maximum = entry.Maximum(unit.MaxHp, book.PhantomMaxHpAdjustment);
        unit.SetMaxHpInternal(maximum);
        unit.SetCurrentHpInternal(maximum);
        servants.Add(unit);
        await PlayerCmd.AddPet(unit, owner);
        await PowerCmd.Apply<PhantomPower>(ctx, unit, 1, Self, null);
        await PowerCmd.Apply<MinionPower>(ctx, unit, 1, Self, null);
        unit.PrepareForNextTurn(Battle.HittableEnemies);
        return unit;
    }
}
