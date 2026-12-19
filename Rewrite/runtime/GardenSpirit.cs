using BaseLib.Abstracts;
using BaseLib.Utils.Attributes;
using HarmonyLib;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Garden;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.ValueProps;

namespace HBRGOSakiMod.Runtime;

[CustomID("KOZUE_SPIRIT_POWER")]
public sealed class KozueSpiritPower : PowerModel, ICustomPower
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Single;
    public string CustomPackedIconPath => "res://images/powers/hbr_attack_up_power.png";
    public string CustomBigIconPath => CustomPackedIconPath;
    [SavedProperty] public int EvocationSkills { get; internal set; }
    internal SpiritStats Stats => SpiritStats.Living(Owner.MaxHp, new(EvocationSkills));
    internal List<Creature> Followers { get; } = [];
    public override bool ShouldPowerBeRemovedAfterOwnerDeath() => false;

#if STS2_0115
    public override Task AfterDeath(PlayerChoiceContext choices, Creature creature, MegaCrit.Sts2.Core.Models.CardModel? cause, bool wasRemovalPrevented, float deathAnimLength)
#else
    public override Task AfterDeath(PlayerChoiceContext choices, Creature creature, bool wasRemovalPrevented, float deathAnimLength)
#endif
    =>
        !wasRemovalPrevented && creature == Owner ? Dismiss() : Task.CompletedTask;
    public override Task AfterRemoved(Creature oldOwner) => Dismiss();

    internal async Task Dismiss()
    {
        var units = Followers.ToArray();
        Followers.Clear();
        foreach (var follower in units)
            if (follower.IsAlive && follower.CombatState != null) await CreatureCmd.Kill(follower, true);
    }
}

[CustomID("KOZUE_SPIRIT_SHELL_POWER")]
public sealed class KozueSpiritShellPower : PowerModel, ICustomPower
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public string CustomPackedIconPath => "res://images/powers/phantom_high_dimensional_shell_power.png";
    public string CustomBigIconPath => CustomPackedIconPath;
    private bool shattered;
    internal decimal Block(decimal amount, decimal blocked, ValueProp props, bool dryRun)
    {
        var (remaining, stopped) = SpiritStats.Deflect(Amount, amount, blocked, props.HasFlag(ValueProp.Unblockable));
        if (dryRun || remaining == Amount) return stopped;
        shattered = remaining == 0;
        SetAmount(remaining);
        return stopped;
    }

    public override async Task AfterDamageReceived(PlayerChoiceContext context, Creature target, DamageResult result,
        ValueProp props, Creature? dealer, CardModel? cardSource)
    {
        if (target != Owner || !shattered) return;
        shattered = false;
        if (target.IsAlive) await PowerCmd.Apply<WeakPower>(context, target, 1, null, null);
        if (Amount <= 0) await PowerCmd.Remove(this);
    }
}

internal static class GardenSpirit
{
    // Ordinary pets, the main phantom and the evoked spirit can coexist. A turn sees only
    // this player's marker and only the followers present at the start of the action.
    internal static KozueSpiritPower? Find(Player player) => player.PlayerCombatState?.Pets
        .FirstOrDefault(p => p.IsAlive && p.CombatState == player.Creature.CombatState &&
            p.HasPower<KozueSpiritPower>())?.GetPower<KozueSpiritPower>();

    private static readonly AsyncLocal<KozueSpiritPower?> Acting = new();
    internal static bool ActingFor(Player summoner) => Acting.Value?.Owner.PetOwner == summoner;

    private static SpiritStats Measure(MonsterModel kind, Player player, ICombatState board, Skills skills)
    {
        var run = player.RunState;
        var monster = kind.ToMutable();
        monster.RunRng = run.Rng;
        var probe = new Creature(monster, CombatSide.Enemy, null) { CombatState = board };
        probe.SetUniqueMonsterHpValue(board.Enemies, run.Rng.Niche);
        if (board.Encounter is { } encounter)
            probe.ScaleMonsterHpForMultiplayer(encounter, board.Players.Count, run.CurrentActIndex);
        decimal full = monster is GoldHopper ? 1 : WorldBattle.For(board).Read(probe).MaxHp;
        return SpiritStats.Summon(full, skills);
    }

    internal static async Task<bool> Call(PlayerChoiceContext context, GardenCard card, ICombatState board)
    {
        var summoner = card.Owner;
        if (!summoner.Creature.IsAlive || summoner.PlayerCombatState == null) return false;
        foreach (var former in summoner.PlayerCombatState.Pets.Where(p => p.HasPower<KozueSpiritPower>()).ToArray())
        {
            await former.GetPower<KozueSpiritPower>()!.Dismiss();
            if (former.IsAlive) await CreatureCmd.Kill(former, true);
        }
        var run = summoner.RunState;
        var category = board.Encounter?.RoomType ?? run.CurrentRoom?.RoomType ?? RoomType.Monster;
        var available = run.Act.AllEncounters.Where(room => room.RoomType == category)
            .SelectMany(room => room.AllPossibleMonsters)
            .Where(m => m != null && SpiritStats.Eligible(m.GetType().Name, m.ShouldShowInCompendium))
            .DistinctBy(m => m.Id).ToArray();
        if (available.Length == 0 || !summoner.Creature.IsAlive) return false;
        var selected = available[run.Rng.Niche.NextInt(available.Length)];
        var stats = Measure(selected, summoner, board, card.Effects);
        var unit = board.CreateCreature(selected.ToMutable(), summoner.Creature.Side, null);
        void SetVitals()
        {
            unit.SetMaxHpInternal(stats.Hp);
            unit.SetCurrentHpInternal(stats.Hp);
        }
        SetVitals();
        await PlayerCmd.AddPet(unit, summoner);
        var marker = (KozueSpiritPower)ModelDb.Power<KozueSpiritPower>().ToMutable();
        marker.EvocationSkills = card.Effects.Mask;
        await PowerCmd.Apply(context, marker, unit, 1, summoner.Creature, null);
        await Tag(context, summoner, unit);
        var previous = Acting.Value;
        Acting.Value = marker;
        try
        {
            // Queen's room script creates a hostile entourage before a valid move exists.
            if (unit.Monster is { } model && model is not Queen)
            {
                await model.AfterAddedToRoom();
                model.InvokeExecutionFinished();
            }
        }
        finally { Acting.Value = previous; }
        if (!unit.IsAlive || !board.ContainsCreature(unit)) return false;
        SetVitals();
        if (stats.Dp > 0)
            await PowerCmd.Apply<KozueSpiritShellPower>(context, unit, stats.Dp, summoner.Creature, null);
        unit.PrepareForNextTurn(board.HittableEnemies);
#if STS2_0115
        NCombatRoom.Instance?.GetCreatureNode(unit)?.SetIsInteractable(true, true);
#else
        NCombatRoom.Instance?.SetCreatureIsInteractable(unit, true);
#endif
        return true;
    }

    private static async Task Tag(PlayerChoiceContext context, Player player, Creature unit)
    {
        await PowerCmd.Apply<PhantomPower>(context, unit, 1, player.Creature, null);
        await PowerCmd.Apply<MinionPower>(context, unit, 1, player.Creature, null);
    }

    internal static async Task Act(PlayerChoiceContext context, Player owner)
    {
        if (Acting.Value != null || owner.Creature.CombatState is not { } board || !owner.Creature.IsAlive ||
            Find(owner) is not { } spirit) return;
        var party = spirit.Followers.Prepend(spirit.Owner).ToArray();
        Acting.Value = spirit;
        using var scope = new NararaShibaBossMonster.SummonAction();
        try
        {
            foreach (var unit in party)
            {
                if (!owner.Creature.IsAlive || !spirit.Owner.IsAlive || board.HittableEnemies.Count == 0) break;
                if (!unit.IsAlive || !board.ContainsCreature(unit) ||
                    unit.Monster is not { IsPerformingMove: false, NextMove: { } move } model) continue;
                var attacks = move.Intents.OfType<AttackIntent>().ToArray();
                if (attacks.Length == 0) await move.PerformMove(board.HittableEnemies.ToArray());
                else
                {
                    var aid = GardenContent.TakeSupport(unit);
                    var extra = aid.Extra;
                    var enemies = board.HittableEnemies.ToArray();
                    var target = enemies[owner.RunState.Rng.CombatTargets.NextInt(enemies.Length)];
                    foreach (var part in attacks)
                    {
                        var basis = part.DamageCalc?.Invoke() ?? 0;
                        int repeats = Math.Clamp(part.Repeats + extra, 1, 1000);
                        extra = 0;
                        for (int i = 0; i < repeats && unit.IsAlive &&
                            owner.Creature.IsAlive && target.IsHittable; i++)
                        {
                            var hit = PhantomBattle.Modifiers(unit, target, null, new Hit(basis)
                                { AttackPercent = aid.Percent + (aid.Eye && WorldBattle.For(board).Read(target).Dp == 0 ? 50 : 0), TemporaryPercent = aid.Amplification, FinalMultiplier = DriveHost.DamageFactor(owner) });
                            var dealt = await WorldBattle.Hit(context, owner, null, target, hit);
                            if (dealt.Settled > 0 && target.IsAlive &&
                                target.GetPowerAmount<FallingContinuallyPower>() is > 0 and var doom)
                                await PowerCmd.Apply<DoomPower>(context, target, doom, unit, null);
                        }
                    }
                    if (unit.HasPower<VigorPower>()) await PowerCmd.Remove<VigorPower>(unit);
                }
                if (unit.IsAlive && board.ContainsCreature(unit) && board.HittableEnemies.Count != 0)
                {
                    model.MoveStateMachine?.OnMovePerformed(move);
                    unit.PrepareForNextTurn(board.HittableEnemies);
                }
            }
        }
        finally { Acting.Value = null; }
    }

    private static async Task<Creature> AddFollower(KozueSpiritPower parent, MonsterModel kind, ICombatState board)
    {
        var owner = parent.Owner.PetOwner!;
        var child = board.CreateCreature(kind.IsMutable ? kind : kind.ToMutable(), parent.Owner.Side, null);
        parent.Followers.Add(child);
        await PlayerCmd.AddPet(child, owner);
        await Tag(new BlockingPlayerChoiceContext(), owner, child);
        child.PrepareForNextTurn(board.HittableEnemies);
        return child;
    }

    [HarmonyPatch(typeof(CreatureCmd), nameof(CreatureCmd.Add), typeof(MonsterModel), typeof(ICombatState),
        typeof(CombatSide), typeof(string))]
    private static class Followers
    {
        private static bool Prefix(MonsterModel monster, ICombatState combatState, ref Task<Creature> __result)
        {
            if (Acting.Value is not { } parent || parent.Owner.CombatState != combatState) return true;
            __result = AddFollower(parent, monster, combatState);
            return false;
        }
    }

    [HarmonyPatch(typeof(CreatureCmd), nameof(CreatureCmd.Damage), typeof(PlayerChoiceContext),
        typeof(IEnumerable<Creature>), typeof(decimal), typeof(ValueProp), typeof(Creature), typeof(CardModel)
#if STS2_0115
        , typeof(MegaCrit.Sts2.Core.Entities.Cards.CardPlay), typeof(MegaCrit.Sts2.Core.Hooks.ModifyDamageHookType)
#endif
        )]
    private static class Bodyguard
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(ref IEnumerable<Creature> targets)
        {
            var victims = targets.ToArray();
            bool changed = false;
            for (int i = 0; i < victims.Length; i++)
            {
                var victim = victims[i];
                if (victim.Player is not { } player || player.Creature != victim || Find(player) is not { } spirit) continue;
                changed = true;
                victims[i] = spirit.Owner;
            }
            targets = changed ? victims.Distinct().ToArray() : victims;
        }
    }

    [HarmonyPatch(typeof(Creature), nameof(Creature.DamageBlockInternal))]
    private static class Shell
    {
        private static void Postfix(Creature __instance, decimal amount, ValueProp props, ref decimal __result
#if STS2_0115
            , bool dryRun
#endif
            )
        {
#if !STS2_0115
            const bool dryRun = false;
#endif
            if (__instance.GetPower<KozueSpiritShellPower>() is { } dp)
                __result = dp.Block(amount, __result, props, dryRun);
        }
    }

    [HarmonyPatch(typeof(AdaptablePower), nameof(AdaptablePower.AfterDeath))]
    private static class NoNativeRevival
    {
        private static bool Prefix(AdaptablePower __instance, Creature creature, ref Task __result)
        {
            if (__instance.Owner != creature || !creature.HasPower<KozueSpiritPower>()) return true;
            __result = Task.CompletedTask;
            return false;
        }
    }

    [HarmonyPatch(typeof(Hook), nameof(Hook.ShouldDie))]
    private static class NoSecondPhase
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Creature creature, ref AbstractModel? preventer, ref bool __result)
        {
            if (__result || !creature.HasPower<KozueSpiritPower>()) return;
            preventer = null;
            __result = true;
        }
    }

    [HarmonyPatch(typeof(Hook), nameof(Hook.ShouldCreatureBeRemovedFromCombatAfterDeath))]
    private static class Departure
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Creature creature, ref bool __result)
        {
            if (creature.HasPower<KozueSpiritPower>()) __result = true;
        }
    }
}
