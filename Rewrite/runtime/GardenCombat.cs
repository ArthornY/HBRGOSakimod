using HBRGOSakiMod.Overdrive;
using MegaCrit.Sts2.Core.CardSelection;
using static HBRGOSakiMod.Runtime.GardenContent;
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

internal static partial class GardenContent
{
    internal static Task Play(PlayerChoiceContext choices, CardPlay play, GardenCard card) =>
        card.Owner.Creature.CombatState is not { } board || !card.Owner.Creature.IsAlive
            ? Task.CompletedTask : new GardenAction(choices, play, card, board, State(card.Owner)).Resolve();
    internal static void Protect(Player player, int percent, int turns)
    {
        var state = State(player);
        state.Protection = Math.Min(100, state.Protection + percent);
        state.ProtectionTurns = Math.Max(state.ProtectionTurns, turns);
    }
    internal static async Task Rice(GardenCard satomi)
    {
        if (satomi.Owner.Creature.CombatState is not { } board) return;
        var rice = board.CreateCard<KuraRiceBallHbrgoSaki>(satomi.Owner);
        rice.ForWholeTeam = satomi.U(5);
        await CardPileCmd.AddGeneratedCardToCombat(rice, PileType.Hand, satomi.Owner);
    }

    internal static void Morale(Player player, int count) =>
        State(player).Morale = Math.Clamp(State(player).Morale + count, 0, 10);
    internal static void Spend(Player player, int percent, bool maximum = true)
    {
        if (player.GetRelic<DeflectorProtection>() is { } dp)
            dp.Store(dp.Resources.SpendDp((maximum ? dp.MaxDp : dp.Dp) * percent / 100m));
    }
    internal static async Task<bool> Transfer(Player player, Squad group, Member? except = null,
        bool discard = false, bool free = false, Member? only = null)
    {
        if (player.PlayerCombatState is not { } piles) return false;
        var options = piles.DrawPile.Cards.Concat(discard ? piles.DiscardPile.Cards : [])
            .OfType<GardenCard>().Where(c => c.Actor != except && c.Entry.BelongsTo(group) &&
                (only == null || c.Actor == only)).ToArray();
        if (options.Length == 0) return false;
        var item = options[player.RunState.Rng.Niche.NextInt(options.Length)];
        if (free && !item.EnergyCost.CostsX && item.Entry.Cost >= 0) item.EnergyCost.SetThisTurn(0);
        await CardPileCmd.Add(item, PileType.Hand);
        return true;
    }
    internal static async Task<HitResult> Strike(PlayerChoiceContext choices, Player player, CardModel? card,
        Creature target, Hit hit, decimal modifier = 1m)
    {
        var unit = player.Creature;
        hit = hit.WithNativeModifiers(unit.GetPowerAmount<StrengthPower>(), unit.HasPower<WeakPower>() ? .75m : 1,
            target.HasPower<VulnerablePower>() ? 1.5m : 1);
        return await WorldBattle.Hit(choices, player, card, target, hit with
        {
            TemporaryPercent = hit.TemporaryPercent + (DriveHost.DamageFactor(player) - 1) * 100,
            FinalMultiplier = hit.FinalMultiplier * modifier
        });
    }
}

public abstract partial class GardenCard
{
    internal async Task<CardModel?> Select(PlayerChoiceContext choices, IEnumerable<CardModel> options)
    {
        var cards = options.Where(c => c != this && !c.HasBeenRemovedFromState).ToList();
        return cards.Count <= 1 ? cards.FirstOrDefault() : (await CardSelectCmd.FromSimpleGrid(choices, cards,
            Owner, new CardSelectorPrefs(SelectionScreenPrompt, 1))).FirstOrDefault();
    }
}

internal sealed partial class GardenAction(PlayerChoiceContext choices, CardPlay play, GardenCard card,
    ICombatState board, GardenBattle state)
{
    private static readonly Action<CardPlay, PileType>? SetPile = typeof(CardPlay).GetProperty(nameof(CardPlay.ResultPile))
        ?.SetMethod?.CreateDelegate<Action<CardPlay, PileType>>();
    private Member Id => card.Actor;
    private Player Owner => card.Owner;
    private Creature Self => Owner.Creature;
    private DeflectorProtection? Shell => Owner.GetRelic<DeflectorProtection>();
    private Creature[] Enemies => board.HittableEnemies.Where(c => c.IsAlive).ToArray();
    private Player[] Allies => board.Players.Where(p => p.Creature.IsAlive && p.Creature.Side == Self.Side).ToArray();
    private Creature? Target => play.Target is { IsEnemy: true, IsAlive: true } ? play.Target : null;
    private Creature? RandomTarget() => Enemies is { Length: > 0 } targets ? targets[Random(targets.Length)] : null;
    private int Random(int n) => Owner.RunState.Rng.Niche.NextInt(n);
    private bool U(int i) => card.U(i);
    private int Values(int n) => roll?.Bonus.AmplifyCount(n) ?? n;
    private RollResult? roll;
    private Measure initial;
    private readonly HashSet<Creature> touched = new(ReferenceEqualityComparer.Instance);
    private bool broke, cancer;
    private decimal drained;
    private int kills, extra;
    private Task Energy(int n = 1) => n > 0 && Self.IsAlive ? PlayerCmd.GainEnergy(n, Owner) : Task.CompletedTask;
    private Task Draw(int n = 1) => n > 0 && Self.IsAlive ? CardPileCmd.Draw(choices, n, Owner) : Task.CompletedTask;
    private Task Apply<T>(Creature target, int count) where T : PowerModel =>
        PowerCmd.Apply<T>(choices, target, count, Self, card);
    private Task All<T>(int count) where T : PowerModel =>
        PowerCmd.Apply<T>(choices, Enemies, count, Self, card);
    private async Task Fragile(IEnumerable<Creature> targets, int amount = 3, int turns = 1)
    {
        foreach (var target in targets.Where(c => c.IsAlive))
            await FragilePower.Apply(choices, target, amount, Self, card, turns);
    }
    private async Task<int> Remove(Creature target, int count, PowerType type = PowerType.Debuff)
    {
        var pool = target.Powers.Where(p => p.IsVisible && p.TypeForCurrentAmount == type).ToList();
        int removed = 0;
        while (pool.Count > 0 && count-- > 0)
        {
            var power = pool.FirstOrDefault(p => p.Id.Entry.Contains("VIRUS", StringComparison.Ordinal))
                ?? pool[Random(pool.Count)];
            pool.Remove(power);
            await PowerCmd.Remove(power);
            removed++;
        }
        if (type == PowerType.Buff) state.Grow(Irene, removed);
        if (type == PowerType.Debuff && state.Negative > 0 && count >= 0)
        {
            state.Negative = 0;
            removed++;
        }
        return removed;
    }

    internal async Task Resolve()
    {
        if (SharedPlay.For(Owner) is not { } shared || Owner.PlayerCombatState == null) return;
        if (state.Proposals.GetValueOrDefault(card) < 0)
        {
            if (Id != Miya) state.Proposals[card] = ProposalRules.Resolving;
            return;
        }
        initial = Preview(Owner, card, Target);
        bool attack = card.Type == CardType.Attack;
        if (shared.FateDraw == 0)
        {
            roll = StarterHost.RollPool(play, shared, new(Enum.Parse<CardKind>(card.Entry.Type.ToString()))
            {
                Round = board.RoundNumber,
                AddedRange = Knows(Owner, Megumi, 0) ? Team(Owner).Count(Squad.A31) : 0
            });
            Owner.GetRelic<SoulOfAnchor>()?.Record(card.Entry.Key, roll);
            await RewardCatalog.OnRoll(Owner, choices, roll);
        }
        if (card.Type == CardType.Power) state.Active.Add(Id);
        if (attack)
        {
            await BeforeStrike();
            state.BeginAttack();
            extra += AdditionalHits(play);
            if (state.Dressed.ContainsKey(card) && Knows(Owner, Chie, 2)) extra += 2;
            await Attack(attack);
            state.DoubleHits = state.Eye = state.DoubleDestruction = false;
            await AfterStrike();
        }
        else await Assist();
        state.Played.Add(Id);
        state.ThisTurn.Add(Id);
        if (roll != null) await StarterHost.SettlePool(choices, play, roll);
    }

    private async Task Attack(bool attack, bool random = false)
    {
        bool randomAim = random || Id == Rana;
        bool area = !randomAim && (!attack || card.Effects.All(Id, initial.Servants));
        var bow = StarterHost.BowPlan(Owner, area, board.HittableEnemies.Count);
        var targets = area || bow.Spread ? Enemies
            : randomAim ? (RandomTarget() is { } foe ? new[] { foe } : [])
            : Target != null ? [Target] : Array.Empty<Creature>();
        if (attack && state.Active.Contains(Megumi) && roll?.NaturalCritical == true)
        {
            var affected = Knows(Owner, Megumi, 3) && !state.MegumiTriggered ? Enemies : targets;
            state.MegumiTriggered = true;
            foreach (var enemy in affected)
            {
                await Apply<WeakPower>(enemy, 2);
                await Apply<VulnerablePower>(enemy, (Knows(Owner, Megumi, 7) ? 2 : 1) * (Knows(Owner, Megumi, 5) ? 2 : 1));
            }
        }
        foreach (Creature original in targets)
        {
            if (!original.IsAlive || !Self.IsAlive) continue;
            if (Id == Irene && (!bow.Spread || original == Target))
            {
                int removed = await Remove(original, U(3) ? 3 : 1, PowerType.Buff);
                if (U(4))
                {
                    int amount = Math.Min(2 - state.IreneEnergy, removed);
                    state.IreneEnergy += amount;
                    await Energy(amount);
                }
            }
            Measure Context(Creature e) => Preview(Owner, card, e) with
            {
                X = play.Resources.EnergyValue, Die = roll?.Best.Score ?? 0, Removed = state.Used(Irene),
                Growth = (card.DeckVersion as GardenCard ?? card).LastingSkill + state.Used(Id),
                OtherF = Owner.PlayerCombatState!.Hand.Cards.OfType<GardenCard>().Count(c => c != card && c.Entry.BelongsTo(Squad.F31))
            };
            var snapshot = Context(original);
            var volley = Volley.For(card.Entry, card.Effects, snapshot);
            int count = volley.Hits * (attack && state.DoubleHits ? 2 : 1) + (attack ? extra : 0);
            for (int i = 0; i < count && Self.IsAlive; i++)
            {
                var enemy = Id == Rana && i > 0 && !bow.Spread ? RandomTarget() : original;
                if (enemy?.IsAlive != true) break;
                if (Id == Rana) volley = Volley.For(card.Entry, card.Effects, Context(enemy));
                var hit = volley.Strike;
                if (bow.Multiplier != 1) hit = hit with { FormMultiplier = hit.FormMultiplier * bow.Multiplier };
                if (Id == Rana && U(3) && !touched.Contains(enemy))
                    hit = hit with { DefenseDownPercent = hit.DefenseDownPercent + 10 * enemy.Powers.OfType<FragilePower>().Count() };
                if (Id == Taki && U(0)) hit = hit with { FlatBonus = Self.Block };
                if (Id == Maki && U(2) || Id == Kanata && U(2))
                    hit = hit with { DpDefenseDownPercent = Id == Maki ? 60 : 50 };
                if (Id == Akari) hit = hit with { DpMultiplier = 1.3m };
                if (hit.FinalMultiplier <= 0) continue;
                var result = await Strike(choices, Owner, card, enemy, hit, roll?.Bonus.DamageAndBlock ?? 1m);
                drained += result.DpDamage + result.HpDamage;
                touched.Add(enemy);
                broke |= result.BrokeDp;
                cancer |= snapshot.Cancer;
                if (Id == Yayoi && result.BrokeDp) state.FamiliarTargets.Add(enemy);
                if (!enemy.IsAlive) kills++;
            }
        }
    }
}
