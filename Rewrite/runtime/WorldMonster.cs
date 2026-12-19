using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Cards;
using MegaCrit.Sts2.Core.Combat;
using HBRGOSakiMod.World;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.ValueProps;
using Intent = HBRGOSakiMod.World.Intent;

namespace HBRGOSakiMod.Runtime;

public abstract partial class WorldMonster(string key) : MonsterModel
{
    private readonly EnemyProfile profile = Bestiary.Enemies.Single(p => p.Id == key);
    private static bool Tough => AscensionHelper.HasAscension(AscensionLevel.ToughEnemies);
    private static bool Deadly => AscensionHelper.HasAscension(AscensionLevel.DeadlyEnemies);
    internal Spawn? Placement { get; set; }
    private int phase;
    protected int CompletedLives => phase;
    internal int VisibleLives => Math.Max(1, profile.Lives - phase);
    private bool charged;
    private BossCycle special = null!;
    private Rotation rotation = null!;
    private Dictionary<string, MoveState> actions = null!;

    // The mod's monsters table uses bestiary keys, without the registration prefix.
    public override LocString Title => LocString.GetIfExists("monsters", profile.Id + ".name") ?? base.Title;
    public override int MinInitialHp => Tough ? profile.ToughMinimum : profile.Minimum;
    public override int MaxInitialHp => Tough ? profile.ToughMaximum : profile.Maximum;
    public override bool HasDeathSfx => false;
    protected override string VisualsPath => SceneHelper.GetScenePath("creature_visuals/" +
        Presentation.Portraits.Scene(profile.Id));

    private sealed class Decision(WorldMonster monster) : MonsterState
    {
        public override string Id => "PICK_ACTION";
        public override bool ShouldAppearInLogs => false;
        public override void RegisterStates(Dictionary<string, MonsterState> monsterStates) => monsterStates[Id] = this;
        public override string GetNextState(Creature owner, Rng rng) => monster.Choose(owner, rng);
    }

    private string Choose(Creature owner, Rng rng)
    {
        if (this is RedCrimson pet) return pet.NextSkill() + "_MOVE";
        if (this is BigotryGate && owner.GetPower<StormTimer>() is { Amount: <= 1 }) return "FAINTNESS_STORM_MOVE";
        if (special.ForcedMove(profile.Id, (WorldBattle.Enemies(owner)?.Read(owner).Dp ?? 0) > 0) is { } forced)
            return forced + "_MOVE";
        var broken = WorldBattle.Enemies(owner)?.Read(owner).IsDpBroken == true;
        return rotation.Next(profile, broken, charged, rng.NextInt).Id;
    }

    protected override MonsterMoveStateMachine GenerateMoveStateMachine()
    {
        special = new();
        rotation = new();
        rotation.Reset(Placement?.Variant ?? phase, Placement?.Start ?? 0);
        var decision = new Decision(this);
        actions = profile.Moves.ToDictionary(move => move.Id, move =>
            new MoveState(move.Id, (IReadOnlyList<Creature> targets) => Perform(move, targets),
                [.. Preview(move)]) { FollowUpState = decision });
        return new MonsterMoveStateMachine([decision, .. actions.Values], decision);
    }

    private int Damage(Intent move)
    {
        if (this is RedCrimson pet) return pet.Power(move.Name);
        if (move.Name == "P1_ANGER_STRIKE")
        {
            var shield = Creature.CombatState?.Players.Where(p => p.Creature.IsAlive)
                .Select(p => p.GetRelic<DeflectorProtection>()).FirstOrDefault(s => s != null);
            return (int)decimal.Ceiling((shield?.MaxDp ?? 0) * (Deadly ? .5m : .4m));
        }
        if (move.Name == "DIVIDE_EXPLOSION" && WorldBattle.Enemies(Creature) is { } enemies)
        {
            var state = enemies.Read(Creature);
            return EnemyProfile.Explosion(state.Dp, state.MaxDp);
        }
        return move.Damage(Deadly);
    }

    private IEnumerable<AbstractIntent> Preview(Intent move)
    {
        int count = this is RedCrimson ? RedCrimson.Strikes(move.Name) : move.Count(Deadly);
        if (this is TezukaSaki saki && move.Name == "LINGXIAO_HAMMER")
            yield return new MultiAttackIntent(Damage(move), () => GhostPhase.HammerHits(saki.Ghost));
        else if (count > 1) yield return new MultiAttackIntent(Damage(move), count);
        else if (move.Normal > 0 || move.Ascended > 0 || move.Name is "DIVIDE_EXPLOSION" or "P1_ANGER_STRIKE")
            yield return new SingleAttackIntent(() => Damage(move));
        if (move.Name == "DP_REMAINING_CHECK") yield return new UnknownIntent();
        foreach (char trait in move.Traits)
            yield return trait switch
            {
                'S' => new StunIntent(), 'E' => new EscapeIntent(), 'G' => new DefendIntent(),
                'B' => new BuffIntent(), 'D' => new DebuffIntent(), 'H' => new HealIntent(),
                _ => new UnknownIntent()
            };
    }

    private async Task Perform(Intent move, IReadOnlyList<Creature> targets)
    {
        if (this is RedCrimson pet) { await pet.PerformSkill(move.Name); return; }
        var context = new ThrowingPlayerChoiceContext();
        if (move.Traits.Contains('E')) { await CreatureCmd.Escape(Creature); return; }
        if (move.Name == "DEATH_SPEAR")
            foreach (var target in targets) await WorldStatus.Debuff(context, move.Name, Creature, target);
        var before = targets.Distinct().ToDictionary(t => t, WorldStatus.Track);
        // Anger Strike previews the DP loss, settled by Debuff for each player.
        int damage = move.Name == "P1_ANGER_STRIKE" ? 0 : Damage(move);
        if (damage > 0)
        {
            charged = false;
            int hits = this is TezukaSaki saki && move.Name == "LINGXIAO_HAMMER"
                ? GhostPhase.HammerHits(saki.Ghost) : move.Count(Deadly);
            await DamageCmd.Attack(damage).FromMonster(this).WithHitCount(hits).Execute(context);
        }
        if (!Creature.IsAlive) return;
        if (move.Traits.Contains('D') && move.Name != "DEATH_SPEAR")
        {
            foreach (var target in before.Keys.Where(t => t.IsAlive))
                await WorldStatus.Debuff(context, move.Name, Creature, target, WorldStatus.Passed(target, before[target]));
        }
        if (move.Traits.Contains('H') && Creature.PetOwner != null)
            await GardenContent.RepairCompanion(context, Creature, profile.Recovery);
        else if (move.Traits.Contains('H') && Creature.IsEnemy && WorldBattle.Enemies(Creature) is { } board)
        {
            var state = board.Read(Creature);
            board.Store(Creature, state.RecoverDp(state.MaxDp * profile.Recovery).After);
        }
        if (move.Traits.Contains('G'))
            await CreatureCmd.GainBlock(Creature, WorldStatus.Block(move.Name, Deadly), ValueProp.Move, null);
        if (move.Name.EndsWith("CHARGE", StringComparison.Ordinal)) charged = true;
        else if (move.Name == "FAINTNESS_STORM")
        {
            var guard = (StormGuard)ModelDb.Power<StormGuard>().ToMutable();
            guard.Strength = 50;
            await PowerCmd.Apply(context,guard,Creature,2,Creature,null);
        }
        else if (move.Traits.Contains('B') && move.Name != "SHIELD_LOCK_BROKEN")
            await PowerCmd.Apply<StrengthPower>(context, Creature, this is TezukaSaki && move.Name == "CHARGE" ? 2 : WorldStatus.Buff(move.Name, Deadly), Creature, null);

        Creature.GetPower<StormTimer>()?.Advance();
        special.Complete(move.Name);
        if (move.Name == "SHIELD_LOCK_BROKEN") await RemoveLock(context, 1);
        if (move.Name == "DEATH_SPEAR") rotation.Reset(2);
        if (this is FlatHand && move.Name == "CHARGE")
            await PowerCmd.Apply<StrengthPower>(context, Creature, 3, Creature, null);
    }

    public override bool ShouldDie(Creature creature) =>
        !IsMutable || creature != Creature || phase + 1 >= profile.Lives;

    public override async Task AfterPreventingDeath(Creature creature)
    {
        if (creature != Creature || phase + 1 >= profile.Lives) return;
        int hp = profile.NextLife(++phase, Tough);
        await CreatureCmd.SetMaxAndCurrentHp(creature, hp);
        if (WorldBattle.Enemies(creature) is { } board)
        {
            board.Prepare(creature,hp);
        }
        var context = new ThrowingPlayerChoiceContext();
        if (this is FlatHand && phase == 1)
            await PowerCmd.Apply<StrengthPower>(context, creature, 3, creature, null);
        if (phase == 2)
        {
            await ThirdPhase(context);
            await RemoveLock(context, 3);
        }
        charged = false;
        rotation.Reset(phase);
        var first = rotation.Next(profile, false, false, creature.CombatState!.RunState.Rng.CombatTargets.NextInt);
        SetMoveImmediate(actions[first.Id], true);
    }
}

public sealed partial class TezukaSaki
{
    internal bool Ghost => IsMutable && Creature != null && WorldBattle.Enemies(Creature)?.PermanentBreak(Creature) == true;

    public override async Task BeforeSideTurnStart(PlayerChoiceContext context, CombatSide side,
        IReadOnlyList<Creature> participants, ICombatState battle)
    {
        if (side == Creature.Side && Creature.IsAlive && participants.Contains(Creature) && Ghost)
            await PowerCmd.Apply<StrengthPower>(context, Creature, 2, Creature, null);
    }

#if STS2_0115
    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props, Creature? dealer,
        CardModel? source, MegaCrit.Sts2.Core.Entities.Cards.CardPlay? played)
#else
    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props, Creature? dealer,
        CardModel? source)
#endif
        => target != null && dealer == Creature && props.HasFlag(ValueProp.Move) && NextMove?.Id == "FOCUSED_BREAKTHROUGH_MOVE"
            ? GhostPhase.PiercingBonus(Ghost, target.GetPower<VulnerablePower>()?.Amount ?? 0) : 0;

#if STS2_0115
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props, Creature? dealer,
        CardModel? source, MegaCrit.Sts2.Core.Entities.Cards.CardPlay? played)
#else
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props, Creature? dealer,
        CardModel? source)
#endif
        => target == Creature && amount > 0 && props.IsPoweredAttack() && Ghost ? 1.5m : 1m;
}
