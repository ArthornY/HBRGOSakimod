using System.Runtime.CompilerServices;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Garden;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using static HBRGOSakiMod.Garden.Member;

namespace HBRGOSakiMod.Runtime;

internal sealed class GardenBattle
{
    internal readonly HashSet<GardenCard> Vows = new(ReferenceEqualityComparer.Instance), Dolls = new(ReferenceEqualityComparer.Instance);
    internal HashSet<GardenCard> Harvested = new(ReferenceEqualityComparer.Instance);
    internal readonly HashSet<Member> Active = [], Arrived = [], Played = [];
    internal HashSet<Member> ThisTurn = [];
    internal HashSet<CardType> Types = [];
    internal readonly Dictionary<GardenCard, int> Reactions = new(ReferenceEqualityComparer.Instance);
    internal readonly Dictionary<GardenCard, int> Proposals = new(ReferenceEqualityComparer.Instance);
    internal readonly Dictionary<GardenCard, bool> Dressed = new(ReferenceEqualityComparer.Instance);
    internal bool Natural, Critical, Automatic, AttackRolling, AmplifyDebuff, MakiReturned;
    internal CardModel? Current, FirstAttack;
    internal bool FirstAttackSpent;
    internal Dictionary<CardModel, CardPlay> ActiveAttacks = new(ReferenceEqualityComparer.Instance);
    internal bool BlockAmulet;
    internal int StepBonus(CardModel card) => Step is >= 0 and < 3 &&
        card.Type == ((Sequence & (1 << Step)) == 0 ? CardType.Attack : CardType.Skill) ? (Step + 1) * 10 : 0;
    internal readonly Dictionary<CardModel, int> Paint = new(ReferenceEqualityComparer.Instance);
    internal readonly Dictionary<Member, int> Growth = [];
    internal readonly Dictionary<Member, Skills> Suppressed = [];
    internal readonly Dictionary<Creature, int> Talismans = new(ReferenceEqualityComparer.Instance);
    internal HashSet<Creature> FamiliarTargets = new(ReferenceEqualityComparer.Instance);
    internal int Charges, Intel, Faith, Turn, Cards, Attacks, Memories, Morale, Amulets, ExtraDp;
    internal int TurnUp, Permanent, Protection, ProtectionTurns, NextHits, Shield, Blocked, DelayEnergy;
    internal int HitsTaken, Negative, Reflections, YotsuhaCharge, RanaTrait, PendingPaint, Combo;
    internal int SisterCalls, MutsumiStrength, MutsumiDexterity, Torque, FutureEnergy, Debuffs, EchoUsed, Step = -1;
    internal bool FamilyUsed, Reunion, DiscountUsed, FirstDefense, SumomoRetaliated, DoubleHits, Called, CounterPending;
    internal bool WakkiBonus, ReturnFromDeath, LeftAtOne, MuaSaved, MegumiTriggered, DoubleDestruction, Eye;
    internal bool BlockBonus, FirstEnergy, Followed, FirstWakki = true, Peak, Failsafe, Makeup, Parry, LossProtected;
    internal int FormationTurns, IreneEnergy, Sequence, YotsuhaTurns, EchoLayers;
    internal bool Returned, HisamePaid, MionReturned, KeepMemories, HealLock;
    internal int Vitality, FaithRestores;
    internal Dictionary<CardModel, int> Fetched = new(ReferenceEqualityComparer.Instance);
    internal int Used(Member id) => Growth.GetValueOrDefault(id);
    internal void Grow(Member id, int amount = 1) => Growth[id] = Used(id) + amount;

    // Pending effects added by a post-hit action must survive the card that granted them.
    private readonly List<(int Percent, int Remaining)> boosts = [];
    private int consuming;
    internal void Buff(int percent, int uses) => boosts.Add((percent, uses));
    internal int Percent => Permanent + TurnUp + boosts.Sum(b => b.Percent);
    internal void BeginAttack() => consuming = boosts.Count;
    internal void EndAttack()
    {
        for (int i = Math.Min(consuming, boosts.Count) - 1; i >= 0; i--)
        {
            var effect = boosts[i];
            if (effect.Remaining <= 1) boosts.RemoveAt(i);
            else boosts[i] = (effect.Percent, effect.Remaining - 1);
        }
        consuming = 0;
    }
    // Parking a turn preserves the suspended hand's per-turn counters. Combat-wide
    // changes such as used attack charges, morale, arrivals and permanent buffs persist.
    private GardenBattle? parked;
    internal void LeaveInserted()
    {
        if (parked is not { } prior) return;
        parked = null;
        Harvested = prior.Harvested;
        FirstAttack = prior.FirstAttack;
        FirstAttackSpent = prior.FirstAttackSpent;
        ActiveAttacks = prior.ActiveAttacks;
        (Cards, Attacks, IreneEnergy, Memories, HitsTaken, Blocked, FaithRestores) =
            (prior.Cards, prior.Attacks, prior.IreneEnergy, prior.Memories, prior.HitsTaken, prior.Blocked, prior.FaithRestores);
        (ThisTurn, Types, Fetched, FamiliarTargets) = (prior.ThisTurn, prior.Types, prior.Fetched, prior.FamiliarTargets);
        (FamilyUsed, FirstDefense, SumomoRetaliated, MegumiTriggered, Followed) =
            (prior.FamilyUsed, prior.FirstDefense, prior.SumomoRetaliated, prior.MegumiTriggered, prior.Followed);
        (BlockBonus, FirstEnergy, WakkiBonus, KeepMemories, Returned, HisamePaid) =
            (prior.BlockBonus, prior.FirstEnergy, prior.WakkiBonus, prior.KeepMemories, prior.Returned, prior.HisamePaid);
        (Current, EchoUsed, TurnUp, Step, Sequence, Called, DiscountUsed) =
            (prior.Current, prior.EchoUsed, prior.TurnUp, prior.Step, prior.Sequence, prior.Called, prior.DiscountUsed);
    }
    internal void StartTurn(bool inserted)
    {
        LeaveInserted();
        if (inserted)
        {
            parked = (GardenBattle)MemberwiseClone();
            ThisTurn = [];
            Types = [];
            Fetched = new(ReferenceEqualityComparer.Instance);
            FamiliarTargets = new(ReferenceEqualityComparer.Instance);
        }
        else Turn++;
        Harvested = new(ReferenceEqualityComparer.Instance);
        FirstAttack = null;
        FirstAttackSpent = false;
        ActiveAttacks = new(ReferenceEqualityComparer.Instance);
        DiscountUsed = false;
        Cards = Attacks = IreneEnergy = Memories = HitsTaken = Blocked = 0;
        ThisTurn.Clear();
        Types.Clear();
        FamilyUsed = FirstDefense = SumomoRetaliated = MegumiTriggered = Followed = false;
        BlockBonus = FirstEnergy = WakkiBonus = KeepMemories = Returned = HisamePaid = false;
        FaithRestores = 0;
        Fetched.Clear();
        TurnUp = 0;
        if (!inserted && Turn > 1 && Negative > 0) Negative--;
        if (!inserted && ProtectionTurns > 0 && --ProtectionTurns == 0) Protection = 0;
        if (!inserted && FormationTurns > 0) FormationTurns--;
        FamiliarTargets.Clear();
        Called = false;
        Current = null;
        EchoUsed = 0;
        Step = -1;
    }
}

internal static partial class GardenContent
{
    private static readonly ConditionalWeakTable<ICombatState, Dictionary<Player, GardenBattle>> Battles = new();
    internal static GardenBattle State(Player owner)
    {
        if (owner.Creature.CombatState is not { } board) return new();
        var map = Battles.GetValue(board, _ => new(ReferenceEqualityComparer.Instance));
        if (!map.TryGetValue(owner, out var state)) map[owner] = state = new();
        return state;
    }
    internal static void Drive(Player owner, int percent)
    {
        if (owner.GetRelic<Overclock>() is { } clock) clock.Drive = clock.Drive.ChangeProgress(percent);
    }
    internal static void Recover(Player player, int percent, int cap = 100)
    {
        if (player.GetRelic<DeflectorProtection>() is not { } dp) return;
        var state = State(player);
        decimal multiplier = 1;
        if (state.Current is { } card)
            multiplier += .2m * state.Fetched.GetValueOrDefault(card) +
                Math.Min(state.StepBonus(card), Knows(player, Vritika, 5) ? 30 : 10) / 100m;
        var restored = dp.Recover(dp.MaxDp * percent * multiplier / 100m, cap);
        if (state.Current != null && restored.Restored > 0 && state.FaithRestores < 2 &&
            state.Active.Contains(Maria) && Knows(player, Maria, 4))
        {
            state.Faith++;
            state.FaithRestores++;
        }
    }
    internal static GardenCard? Held(Player owner, Member id) => owner.PlayerCombatState?.Hand.Cards
        .OfType<GardenCard>().FirstOrDefault(c => c.Actor == id);
    internal static int RollBonus(Player owner)
    {
        if (owner.Creature.CombatState == null) return 0;
        var state = State(owner);
        return -ChapterNarara.Penalty(owner) + (Held(owner, Mutsumi) != null ? -10 : 0)
            + (SharedPlay.For(owner)?.Song > 0 && Knows(owner, Tomori, 5) ? 15 : 0)
            + (state.Negative > 0 ? -10 : 0)
            + (state.AttackRolling && state.EchoLayers > 0 ? Knows(owner, Soyo, 5) ? 15 : 5 : 0);
    }
    internal static void TrackRoll(Player owner, RollResult result)
    {
        if (owner.Creature.CombatState is null) return;
        var state = State(owner);
        PresentationCue.Roll(owner, result.Best.Score);
        state.Natural |= result.NaturalCritical;
        state.Critical |= result.Best.Critical;
    }

    internal static async Task UpgradeProposals(Player player, GardenCard[] selected)
    {
        if (ManualActions.Find(player) is not { } manual) return;
        foreach (var card in selected)
            if (card.CanAdvance) await Upgrade(manual, card, false);
    }

    internal static Hit Amplify(Player owner, Creature target, CardModel? card, Hit hit)
    {
        if (hit.Kind != HitKind.Attack || owner.Creature.CombatState is not { } combat ||
            card == null && GardenSpirit.ActingFor(owner)) return hit;
        var state = State(owner);
        var roster = Team(owner);
        var memory = card as GardenCard;
        int atk = state.Percent + state.Morale * 5 + state.Intel * 5 + state.Vitality * 5;
        if (card != null) atk += state.Fetched.GetValueOrDefault(card) * 20 + Math.Min(state.StepBonus(card), Knows(owner, Vritika, 5) ? 30 : 10);
        int defense = 0;
        decimal bonus = hit.FlatBonus;
        var enemy = WorldBattle.For(combat).Read(target);
        if (roster.Has(enemy.Dp > 0 ? Irene : Carol)) atk += 10 * roster.Cross;
        if (enemy.BreakTurns > 0 && Knows(owner, Miya, 4)) defense += 10 * target.Powers.OfType<FragilePower>().Count();
        if (target.HasPower<WeakPower>() && Knows(owner, Megumi, 1)) defense += 25;
        if (owner.Creature.CurrentHp * 10 < owner.Creature.MaxHp * 3 && Knows(owner, Seika, 6)) defense += 30;
        if (state.Talismans.GetValueOrDefault(target) > 0 && Knows(owner, Tama, 5)) defense += 25;
        if (card != null && state.Paint.TryGetValue(card, out int layers))
            atk += layers * (Knows(owner, Iroha, 2) ? 30 : 20) + (Knows(owner, Iroha, 4) ? 35 : 0);
        if (memory != null && roster.Snack && owner.GetRelic<GardenSnack>() is { } snack)
            bonus += .6m * (memory.Actor switch { Rana => snack.RanaFoodBonuses, Byakko => snack.ByakkoFoodBonuses, _ => 0 });
        if (roster.Familiar && (memory?.Actor == Yayoi && state.WakkiBonus ||
            memory?.Actor == Wakki && state.FamiliarTargets.Contains(target) && enemy.Dp == 0)) atk += 50;
        if (GardenSpirit.Find(owner) is { } spirit) hit = spirit.Stats.Empower(hit);
        var boost = owner.Creature.GetPower<BoostUpFormDamagePower>()?.Active ?? 0;
        hit = hit with { TemporaryPercent = hit.TemporaryPercent + state.Torque + boost };
        if ((state.Eye || IsExtra(owner) && Knows(owner, Tsukasa, 3)) && enemy.Dp == 0) atk += 50;
        if (memory?.Actor == Rana && state.RanaTrait == 1) atk += 30;
        return hit with
        {
            FlatBonus = bonus,
            ExtraBreakTurns = hit.ExtraBreakTurns + (combat.Players.Any(p => Knows(p, Yuki, 2)) ? 1 : 0),
            AttackPercent = hit.AttackPercent + atk,
            DefenseDownPercent = hit.DefenseDownPercent + defense,
            DpMultiplier = hit.DpMultiplier * (memory?.Actor == Rana && state.RanaTrait == 2 ? 1.5m : 1m),
            DestructionGainMultiplier = hit.DestructionGainMultiplier *
                (memory?.Actor == Rana && state.RanaTrait == 3 ? 2m : 1m) * (state.DoubleDestruction ? 1.5m : 1m)
        };
    }

    internal static decimal Defend(Player player, decimal damage, ValueProp props, bool dryRun)
    {
        if (damage <= 0 || !props.IsPoweredAttack() || player.Creature.CombatState == null) return damage;
        var state = State(player);
        int defense = state.Protection;
        if (Team(player).Count(Squad.B31) >= 4) defense += 3 * state.Amulets;
        if (state.Makeup) defense += 10;
        if (state.Active.Contains(Erika) && state.Blocked < (Knows(player, Erika, 0) ? 2 : 1))
        {
            if (dryRun) return 0;
            state.Blocked++;
            if (Knows(player, Erika, 3)) state.Buff(30, 1);
            return 0;
        }
        if (!dryRun && !state.FirstDefense && state.Active.Contains(Chiroru))
        {
            state.FirstDefense = true;
            state.Combo++;
        }
        if (state.Shield > 0)
        {
            var rng = player.RunState.Rng.Niche;
#if STS2_0115
            if (dryRun) rng = new MegaCrit.Sts2.Core.Random.Rng(rng.ToSerializable());
#endif
            var modified = new Hit(damage).WithStrongestShield(state.Shield,
                rng.NextInt(1, 101), Knows(player, Anon, 3));
            if (modified.AttackMultiplier < 1)
            {
                if (!dryRun && Knows(player, Anon, 4)) state.Reflections += (int)(damage * (1 - modified.AttackMultiplier));
                damage *= modified.AttackMultiplier;
            }
        }
        damage = decimal.Floor(damage * Math.Max(0, 100 - defense) / 100);
        if (!state.Parry && Knows(player, Satomi, 6))
        {
            damage = decimal.Floor(damage / 2);
            if (!dryRun) state.Parry = true;
        }
        if (Team(player).Count(Squad.F31) >= 6 && !state.LossProtected &&
            player.GetRelic<DeflectorProtection>() is { Dp: > 0 } shell &&
            damage >= shell.Dp + (props.HasFlag(ValueProp.Unblockable) ? 0 : player.Creature.Block))
        {
            if (!dryRun) state.CounterPending = state.LossProtected = true;
            return 0;
        }
        return damage;
    }

    internal static Measure Preview(Player owner, GardenCard card, Creature? target = null)
    {
        if (owner.Creature.CombatState is not { } combat) return default;
        var targets = combat.HittableEnemies;
        target ??= targets.FirstOrDefault();
        var board = WorldBattle.For(combat);
        var state = State(owner);
        var team = Team(owner);
        var dp = owner.GetRelic<DeflectorProtection>();
        return new()
        {
            Alive = targets.Count(), Single = targets.Count() == 1,
            Cancer = target?.Monster?.Id.Entry.Contains("CANCER", StringComparison.Ordinal) == true,
            Broken = target != null && board.Read(target).BreakTurns > 0,
            AnyBroken = targets.Any(e => board.Read(e).BreakTurns > 0),
            HighDestruction = targets.Any(e => board.Read(e).DestructionPercent >= 200),
            HasBuff = target?.Powers.Any(p => p.Type == PowerType.Buff) == true,
            Overdrive = DriveHost.IsPlaying(owner), Negative = state.Negative > 0,
            First = card.Actor == Wakki ? state.FirstWakki : !state.Played.Contains(card.Actor),
            Buffs = owner.Creature.Powers.Count(p => p.Type == PowerType.Buff),
            X = owner.PlayerCombatState?.Energy ?? 0, Morale = state.Morale, Servants = team.Count(Squad.C31),
            PriorTypes = state.Types.Count, PriorMemories = state.Memories, PriorCards = state.Cards,
            Belief = state.Faith, Growth = state.Used(card.Actor),
            OtherF = team.Count(Squad.F31) - (team.Has(card.Actor) && card.Entry.BelongsTo(Squad.F31) ? 1 : 0),
            DpRatio = dp?.MaxDp > 0 ? dp.Dp / (decimal)dp.MaxDp : 0
        };
    }
}
