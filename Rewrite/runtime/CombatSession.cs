using HBRGOSakiMod.Presentation;
using HBRGOSakiMod.Cards;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Fate;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.Rooms;

namespace HBRGOSakiMod.Runtime;

/// <summary>One board per encounter, shared across participants. The host owns HP and block.</summary>
public sealed class EnemyBoard(ICombatState battle, EnemyScaling scaling)
{
    private readonly Dictionary<Creature, Combatant> enemies = new(ReferenceEqualityComparer.Instance);

    public ICombatState Battle => battle;
    internal decimal DamageScale => scaling.DamageMultiplier(battle.RunState.CurrentActIndex + 1);
    internal int EquipmentCap => battle.Players.Sum(p => EquipmentContent.Stats(p).Native(Equipment.AttributeId.Intelligence));

    // Apply the HP ratio once at spawn. A read for a tooltip never mutates a creature.
    internal void Prepare(Creature enemy, decimal? baseHp = null)
    {
        if (enemy.CombatState != battle || !enemy.IsEnemy || !enemy.IsAlive ||
            baseHp == null && enemies.ContainsKey(enemy)) return;
        var run = battle.RunState;
        var tier = run.CurrentRoom?.RoomType switch
        {
            RoomType.Elite => EncounterTier.Elite, RoomType.Boss => EncounterTier.Boss, _ => EncounterTier.Normal
        };
        var initial = scaling.NativeEnemy(baseHp ?? enemy.MaxHp,run.CurrentActIndex + 1,tier,run.AscensionLevel)
            .ConfigureDestruction(EquipmentCap);
        if (enemy.Monster is TezukaSaki)
            initial = GhostPhase.Shield(initial, run.CurrentActIndex + 1, scaling, run.AscensionLevel)
                .ConfigureDestruction(EquipmentCap);
        if (enemy.Monster is GoldHopper) initial = Combatant.Enemy(1, 10, tier);
        Store(enemy,initial);
        if (initial.MaxHp == enemy.MaxHp) return;
        decimal hp = Math.Max(1,decimal.Floor(enemy.CurrentHp * initial.MaxHp / Math.Max(1,enemy.MaxHp)));
        enemy.SetMaxHpInternal(initial.MaxHp);
        enemy.SetCurrentHpInternal(Math.Min(hp,initial.MaxHp));
    }

    private int lastTick = -1;
    private readonly Dictionary<Creature, int> momentum = new(ReferenceEqualityComparer.Instance);

    internal void AddMomentum(Creature target, int amount) =>
        momentum[target] = momentum.GetValueOrDefault(target) + amount;

    internal void Impact(Creature target, HitResult result)
    {
        var state = result.After;
        if (result.BrokeDp && momentum.Remove(target, out int extra)) state = state.GainDestruction(extra);
        Store(target, state);
    }

    internal void TickRound()
    {
        if (battle.RoundNumber == lastTick) return;
        lastTick = battle.RoundNumber;
        foreach (var target in enemies.Keys.ToArray())
            if (target.IsAlive && target.CombatState == battle) BeforeEnemyTurn(target);
    }

    public Combatant Read(Creature target)
    {
        if (!enemies.TryGetValue(target, out var state))
        {
            var run = battle.RunState;
            var tier = run.CurrentRoom?.RoomType switch
            {
                RoomType.Elite => EncounterTier.Elite,
                RoomType.Boss => EncounterTier.Boss,
                _ => EncounterTier.Normal
            };
            state = scaling.NativeEnemy(target.MaxHp, run.CurrentActIndex + 1, tier, run.AscensionLevel)
                .ConfigureDestruction(EquipmentCap);
            if (target.Monster is TezukaSaki)
                state = GhostPhase.Shield(state, run.CurrentActIndex + 1, scaling, run.AscensionLevel)
                    .ConfigureDestruction(EquipmentCap);
            if (target.Monster is GoldHopper) state = Combatant.Enemy(target.MaxHp, 10, tier);
            // Preview and HUD queries must not freeze spawn stats. Store only after a real effect.
        }
        return state.WithResources(target.CurrentHp, state.Dp, target.Block, state.DpCeilingPercent);
    }

    public void Store(Creature target, Combatant state)
    {
        if (state.Kind != CombatantKind.Enemy || target.CombatState != battle || !target.IsEnemy)
            throw new ArgumentException("Expected an enemy in the current encounter.", nameof(target));
        enemies[target] = state;
    }

    internal bool PermanentBreak(Creature target) => target.Monster is TezukaSaki && Read(target).BreakTurns > 0;

    public void BeforeEnemyTurn(Creature target) => Store(target, GhostPhase.Tick(Read(target), PermanentBreak(target)));
}

public sealed record ResolvedCard(RolledPlay Play, int DpBreaks, decimal SettledDamage)
{
    public DamageTotals Totals { get; init; }
    public Stance After => Play.Plan.After with { Breaks = Play.Plan.After.Breaks + DpBreaks };
    public SoulPayout Payout => new SoulPayout().Add(Play.Roll);
}

/// <summary>One instance per 31O player and combat. Never share the first-roll marker between players.</summary>
public sealed class CombatSession
{
    private readonly Player owner;
    private readonly EnemyBoard board;
    private readonly SoulDice dice;
    private readonly Dictionary<CardModel, int> returned = new(ReferenceEqualityComparer.Instance);

    internal Player Owner => owner;
    internal ICombatState Battle => board.Battle;

    public CombatSession(Player owner, EnemyBoard board, FateRun fate)
    {
        this.owner = owner;
        this.board = board;
        dice = RollControl.Create(owner, new FateCombat(fate));
    }

    /// <summary>Read live host fields into the caller's mod-specific stance and power state.</summary>
    public Situation Capture(CardModel card, Creature? target, Situation state)
    {
        if (owner.Creature.CombatState != board.Battle || owner.PlayerCombatState is not { } combat
            || !card.IsMutable || card.Owner != owner)
            throw new InvalidOperationException("Card does not belong to this active player and encounter.");
        var foes = board.Battle.HittableEnemies;
        if (target != null && target != owner.Creature && !foes.Contains(target))
            throw new ArgumentException("Target is not in this encounter.", nameof(target));
        var selected = target != null && foes.Contains(target) ? board.Read(target) : null;
        return state with
        {
            Energy = combat.Energy,
            IsCopy = state.IsCopy || card.IsDupe,
            Block = owner.Creature.Block,
            BelowHalfLife = owner.Creature.CurrentHp * 2L < owner.Creature.MaxHp,
            Multiplayer = board.Battle.Players.Count > 1,
            Living = foes.Count,
            Broken = foes.Count(enemy => board.Read(enemy).BreakTurns > 0),
            TargetBroken = selected?.BreakTurns > 0,
            PermanentBreak = selected != null && board.PermanentBreak(target!),
            TargetDestruction = (int)Math.Min(int.MaxValue, selected?.DestructionPercent ?? 100m),
            AttackIncoming = foes.Any(enemy => enemy.Monster?.NextMove?.Intents.Any(intent =>
                intent.IntentType is IntentType.Attack or IntentType.DeathBlow) == true),
            ReturnedThisTurn = returned.TryGetValue(card, out int turn) && turn == combat.TurnNumber
        };
    }

    /// <summary>Called inside the host's OnPlay after energy payment. Mod effects are awaited in order.
    /// Apply the returned stance and deferred soul payout once, after this call completes.</summary>
    public async Task<ResolvedCard> OnPlay(PlayerChoiceContext choices, CardPlay play, Situation state,
        Func<Effect, ValueTask> modEffect, IReadOnlyList<RollModifier>? modifiers = null,
        Func<Creature, Hit, Hit>? modifyHit = null)
    {
        ArgumentNullException.ThrowIfNull(modEffect);
        CardModel card = play.Card;
        if (!Deck.ByKey.TryGetValue(card.Id.Entry, out var spec))
            throw new ArgumentException("Unknown 31O card.", nameof(play));
        var current = Capture(card, play.Target, state) with
        {
            // The first play paid once, including any swordheart shortfall.
            // Later plays in the same series inherit X, but not the paid dice.
            EnergySpent = play.Resources.EnergySpent,
            CopiedX = state.CopiedX ?? (spec.CostsX && (play.IsAutoPlay || !play.IsFirstInSeries)
                ? play.Resources.EnergyValue : null),
            AutoPlay = play.IsAutoPlay,
            Replay = !play.IsFirstInSeries
        };
        var preview = Play.Plan(spec.Id, card.IsUpgraded, current) ??
            throw new InvalidOperationException("The card's play requirements are no longer satisfied.");
        if (preview.Effects.Any(effect => effect is Attack { Target: Target.AnyEnemy }
                or ActionEffect { Target: Target.AnyEnemy }) && play.Target?.IsEnemy != true)
            throw new InvalidOperationException("Missing target for single-enemy action.");

        var rolled = Play.RollAndPlan(spec.Id, card.IsUpgraded, current, dice, board.Battle.RoundNumber, modifiers, SharedPlay.For(owner))!;
        if (rolled.Roll != RollResult.Disabled) await RewardCatalog.OnRoll(owner, choices, rolled.Roll);
        current = current with { IsCritical = rolled.Roll.Best.Critical, Roll = rolled.Roll.Best.Score };
        var actions = new HostActions(choices, play, board, rolled.Roll.Bonus, current, modEffect, modifyHit);
        foreach (var effect in rolled.Plan.Effects)
        {
            if (!owner.Creature.IsAlive || owner.Creature.CombatState != board.Battle) break;
            await actions.Run(effect);
            if (effect is ActionEffect { Kind: ActionKind.ReturnToHand } && play.IsFirstInSeries
                && owner.PlayerCombatState is { } combat)
                returned[card] = combat.TurnNumber;
        }
        if (current.Echo != Form.Normal && owner.Creature.IsAlive && owner.Creature.CombatState == board.Battle &&
            board.Battle.HittableEnemies.Count > 0 && card is ThirtyOneOModel model &&
            ThirtyOneOBinding.Resolve(model) is { } binding &&
            Play.Echo(spec.Id, card.IsUpgraded, current, rolled, Capture(model, null, binding.Host.Read(model))) is { } echo)
        {
            actions.BrokenOnly = current.Echo == Form.Bow;
            foreach (var effect in echo.Effects)
            {
                if (!owner.Creature.IsAlive || owner.Creature.CombatState != board.Battle) break;
                await actions.Run(effect);
            }
        }
        await actions.Finish();
        return new(rolled, actions.Breaks, actions.Totals.Settled) { Totals = actions.Totals };
    }

    /// <summary>Run once after card effects, using the current balances rather than the quote.
    /// Incoming self damage and fragile use the caller's DP and custom power handlers.</summary>
    public async ValueTask<SenseRun> Settle(PlayerChoiceContext choices, ResolvedCard resolution,
        Situation after, SenseRun senses, Func<Effect, ValueTask> modEffect, Func<int, ValueTask> hitSelf,
        Action<int> rolledHearts, int bonusCapacity = 0)
    {
        var payout = resolution.Payout;
        bool Alive() => owner.Creature.IsAlive && owner.Creature.CombatState == board.Battle;
        int lost = after.Charge - payout.ChargeAfter(after.Charge, after.Has(Card.Fermata));
        if (lost > 0 && Alive()) await modEffect(new ActionEffect(ActionKind.Charge, -lost));
        int gain = payout.HeartsGained(after.Swordhearts, after.Has(Card.SwordheartClarity), bonusCapacity);
        if (gain > 0 && Alive() && !after.MagicMode)
            rolledHearts(gain);
        await payout.Fragments.ResolveAsync(Alive, hitSelf,
            n => modEffect(new ActionEffect(ActionKind.Fragile, n, Target.AllEnemies)),
            async n => { await CardPileCmd.Draw(choices, n, owner); });
        return payout.Credit(senses);
    }
}
