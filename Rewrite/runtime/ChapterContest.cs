using System.Runtime.CompilerServices;
using BaseLib.Abstracts;
using BaseLib.Utils.Attributes;
using HarmonyLib;
using HBRGOSakiMod.Chapter;
using HBRGOSakiMod.Fate;
using HBRGOSakiMod.Overdrive;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;

namespace HBRGOSakiMod.Runtime;

public sealed partial class NararaShibaBossMonster
{
    private Dictionary<Player, SoulDice> dice = [];
    private HashSet<Player> contested = [];
    private Dictionary<CardModel,int> comparison = [];
    private HashSet<CardModel> pressured = [];
    private HashSet<CardModel> due = [];
    private Workday displayed;
    private static readonly AsyncLocal<HashSet<NararaShibaBossMonster>?> ActionHits = new();
    internal sealed class SummonAction : IDisposable
    {
        private readonly HashSet<NararaShibaBossMonster>? previous = ActionHits.Value;
        internal SummonAction() => ActionHits.Value = [];
        public void Dispose() => ActionHits.Value = previous;
    }

    protected override void AfterCloned()
    {
        base.AfterCloned();
        dice = [];
        contested = [];
        comparison = [];
        pressured = [];
        due = [];
        moves = [];
        Office = new();
        ending = guided = false;
    }
    internal bool Nullified => comparison.Values.Contains(-1);
    internal int Contest(CardModel? card) => card == null ? 0 : comparison.GetValueOrDefault(card);

    public override Task AfterPlayerTurnStartEarly(PlayerChoiceContext choices, Player player)
    {
        if (Creature.IsEnemy)
        {
            contested.Remove(player);
            Office.Begin();
            ending = false;
        }
        return Task.CompletedTask;
    }

    public override Task BeforeSideTurnStart(PlayerChoiceContext choices, CombatSide side, IReadOnlyList<Creature> participants,
        ICombatState combat)
    {
        if (!Creature.IsEnemy) return Task.CompletedTask;
        Office.Begin();
        ending = false;
        if (WorldBattle.Enemies(Creature)?.Read(Creature).Dp > 0) Office.RecoverShell();
        return Sync(choices);
    }

    public override async Task BeforeCardPlayed(CardPlay play)
    {
        var card = play.Card;
        if (!Creature.IsEnemy || !Creature.IsAlive || play.IsAutoPlay || !play.IsFirstInSeries) return;
        var player = card.Owner;
        if (Office.Manual(player.NetId)) due.Add(card);
        if (!guided || !contested.Add(player)) return;

        if (!dice.TryGetValue(player,out var roll))
            dice[player] = roll = RollControl.Create(player,
                ManualActions.Find(player) is { } manual ? new FateCombat(manual.Fate) : null);
        var kind = card.Type switch { CardType.Attack => CardKind.Attack, CardType.Power => CardKind.Power, _ => CardKind.Skill };
        var request = new RollRequest(kind)
        {
            Round = CombatState!.RoundNumber, Use = RollUse.Contest,
            Advantage = player.GetRelic<GuideLittleHand>() == null ? 0 : 1,
            Modifiers = [new("Garden", GardenContent.RollBonus(player)), ..EquipmentContent.Roll(player,card.Type)]
        };
        int score = roll.Roll(SharedPlay.For(player)?.Prepare(request) ?? request).Best.Score;
        int boss = player.RunState.Rng.Niche.NextInt(1,101);
        comparison[card] = score > boss ? 1 : -1;
        Creature.GetPower<NararaNullificationPower>()?.Record(score,boss);
        if (score <= boss) await Heal(.02m);
    }

    public override async Task AfterCardPlayedLate(PlayerChoiceContext ctx, CardPlay play)
    {
        if (!Creature.IsEnemy || !Creature.IsAlive) return;
        var card = play.Card;
        comparison.Remove(card);
        pressured.Remove(card);
        if (due.Remove(card)) await Gift(card.Owner);
        await Sync(ctx);
    }

    private async Task Gift(Player player)
    {
        if (CombatState == null || !player.Creature.IsAlive) return;
        if (Office.Sleep > 0)
        {
            await CardPileCmd.AddGeneratedCardToCombat(CombatState.CreateCard<OverworkHbrgoSaki>(player),PileType.Hand,player);
            return;
        }
        var pool = player.PlayerCombatState!.Hand.Cards.Where(c => !c.Keywords.Contains(CardKeyword.Unplayable)).ToArray();
        if (pool.Length == 0) return;
        var source = pool[player.RunState.Rng.CombatCardSelection.NextInt(pool.Length)];
        var copy = CombatState.CloneCard(source);
        ChapterGift.Mark(copy);
        await CardPileCmd.AddGeneratedCardToCombat(copy, PileType.Draw, player, CardPilePosition.Random);
    }

    internal async Task Landed(PlayerChoiceContext ctx, CardModel? card)
    {
        if (!Creature.IsAlive || !Creature.IsEnemy) return;
        Office.ObserveHp(Creature.CurrentHp, Creature.MaxHp, PlayerTurn);
        if (guided && (card != null ? pressured.Add(card) : ActionHits.Value?.Add(this) ?? true)) Office.HitOnce();
        if (displayed == Workday.Sleep && Office.Next != displayed && moves.TryGetValue(Office.Next, out var wake))
            SetMoveImmediate(wake,true);
        await Sync(ctx);
        if (!Office.EndTurn || ending || !PlayerTurn) return;
        ending = true;
        foreach (var player in CombatState!.Players.Where(p => p.Creature.IsAlive &&
            p.PlayerCombatState?.Phase == PlayerTurnPhase.Play).ToArray())
            PlayerCmd.EndTurn(player,false);
    }

    private async Task Sync(PlayerChoiceContext ctx)
    {
        if (!Creature.IsAlive || !Creature.IsEnemy) return;
        if (displayed != Office.Next && (Office.Next == Workday.Sleep || displayed == Workday.Sleep)) due.Clear();
        displayed = Office.Next;
        var me = LocalContext.GetMe(CombatState!.Players);
        int left = me == null ? Narara.Interval : Office.UntilGift(me.NetId);
        await Set<TourGuidePower>(1);
        await Set<NararaSleepingPower>(Office.Sleep);
        await Set<NararaLayeredHpPower>(Office.Lives);
        await Set<NararaOverworkPower>(Office.Sleep > 0 ? left : 0);
        await Set<NararaGiveYouPower>(Office.Sleep == 0 ? left : 0);
        if (guided)
        {
            await Set<NararaLayeredDpPower>(Office.Layers);
            await Set<NararaNullificationPower>(1);
            await Set<NararaPressurePower>(Office.Pressure);
        }
        async Task Set<T>(int amount) where T: NararaPower
        {
            if (Creature.GetPower<T>() is { } power)
            {
                if (amount == 0) await PowerCmd.Remove(power);
                else if (power.Amount != amount) await PowerCmd.ModifyAmount(ctx,power,amount-power.Amount,Creature,null,true);
            }
            else if (amount > 0) await PowerCmd.Apply<T>(ctx,Creature,amount,Creature,null,true);
        }
    }

#if STS2_0115
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source, MegaCrit.Sts2.Core.Entities.Cards.CardPlay? played)
#else
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source)
#endif
    =>
        dealer == Creature && props.IsPoweredAttack() ? 1 + Office.Rage/100 : 1;

#if STS2_0115
    public override decimal ModifyHpLostAfterOstyLate(Creature target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source, DamagePreviewTiming timing)
#else
    public override decimal ModifyHpLostAfterOstyLate(Creature target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? source)
#endif
    {
        if (target != Creature || !target.IsEnemy || !IsMutable) return amount;
        return Contest(source) < 0 ? 0 : Office.Allowed(target.CurrentHp,amount);
    }

    public override bool TryModifyPowerAmountReceived(PowerModel canonicalPower, Creature target, decimal amount,
        Creature? applier, out decimal modifiedAmount)
    {
        modifiedAmount = amount;
        if (target != Creature || !Creature.IsEnemy || applier?.Player is not { } owner ||
            canonicalPower.GetTypeForAmount(amount) != PowerType.Debuff ||
            !comparison.Any(pair => pair.Key.Owner == owner && pair.Value < 0)) return false;
        modifiedAmount = 0;
        return true;
    }

    public override Task AfterDamageReceived(PlayerChoiceContext ctx, Creature target, DamageResult result, ValueProp props,
        Creature? dealer, CardModel? card)
    {
        if (target != Creature || !target.IsAlive || !target.IsEnemy || result.UnblockedDamage < 1) return Task.CompletedTask;
        // WorldBattle.Settle dispatches one callback after HP and DP have both settled.
        if (card == null && dealer?.Player != null && props.HasFlag(ValueProp.Unblockable) &&
            props.HasFlag(ValueProp.Unpowered) && guided) return Task.CompletedTask;
        return Landed(ctx,card);
    }
}

[HarmonyPatch]
internal static class ChapterGift
{
    private sealed class Marked;
    private static readonly ConditionalWeakTable<CardModel,Marked> Copies = new();
    private static readonly ConditionalWeakTable<CardEnergyCost,Marked> GiftCosts = new();
    internal static void Mark(CardModel card)
    {
        Copies.GetOrCreateValue(card);
        if (card.EnergyCost.CostsX) GiftCosts.GetOrCreateValue(card.EnergyCost);
        if (!card.Keywords.Contains(CardKeyword.Exhaust)) CardCmd.ApplyKeyword(card,CardKeyword.Exhaust);
    }

    // Charge the surcharge once at capture. Re-reading the same X during
    // previews, upgrades and repeated attacks must not keep subtracting it.
    [HarmonyPatch(typeof(CardEnergyCost), "set_CapturedXValue"), HarmonyPrefix]
    private static void Reserve(CardEnergyCost __instance, ref int __0)
    {
        if (GiftCosts.TryGetValue(__instance,out _)) __0 = Math.Max(0, __0 - 1);
    }

    [HarmonyPatch(typeof(PlayerCombatState),nameof(PlayerCombatState.HasEnoughResourcesFor)), HarmonyPostfix]
    private static void Minimum(PlayerCombatState __instance, CardModel card, ref UnplayableReason reason, ref bool __result)
    {
        if (!__result || !card.EnergyCost.CostsX || __instance.Energy > 0 || !Copies.TryGetValue(card,out _)) return;
        __result = false;
        reason |= UnplayableReason.EnergyCostTooHigh;
    }

    internal static bool Surcharge(CardModel card) => !card.EnergyCost.CostsX && Copies.TryGetValue(card,out _);
}

[HarmonyPatch]
internal static class ChapterControl
{
    private static bool Denied(Creature unit) => unit is { IsEnemy:true, Monster:NararaShibaBossMonster { Nullified:true } };

    [HarmonyPatch(typeof(CreatureCmd),nameof(CreatureCmd.Stun),typeof(Creature),typeof(string)), HarmonyPrefix]
    private static bool Stun(Creature creature, ref Task __result) => Check(creature, ref __result);

    [HarmonyPatch(typeof(CreatureCmd),nameof(CreatureCmd.Kill),typeof(Creature),typeof(bool)), HarmonyPrefix]
    private static bool Kill(Creature creature, ref Task __result) => Check(creature, ref __result);

    private static bool Check(Creature creature, ref Task result)
    {
        if (!Denied(creature)) return true;
        result = Task.CompletedTask;
        return false;
    }

    [HarmonyPatch(typeof(CreatureCmd),nameof(CreatureCmd.Kill),typeof(IReadOnlyCollection<Creature>),typeof(bool)), HarmonyPrefix]
    private static bool KillAll(ref IReadOnlyCollection<Creature> creatures, ref Task __result)
    {
        if (!creatures.Any(Denied)) return true;
        creatures = creatures.Where(c => !Denied(c)).ToArray();
        if (creatures.Count > 0) return true;
        __result = Task.CompletedTask;
        return false;
    }
}

public abstract class NararaPower : PowerModel, ICustomPower
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public string CustomPackedIconPath => this switch
    {
        NararaGiveYouPower => "res://images/powers/narara_give_you_power.png",
        NararaOverworkPower => "res://images/packed/card_portraits/hbrgo_saki/overwork_hbrgo_saki.png",
        NararaLayeredDpPower or NararaLayeredHpPower => "res://images/atlases/power_atlas.sprites/high_dimensional_shell_power.tres",
        TourGuidePower => "res://images/powers/tour_guide_power.png",
        NararaNullificationPower => "res://images/powers/six_sense_resistance_power.png",
        _ => "res://images/powers/narara_sleeping_power.png"
    };
    public string CustomBigIconPath => CustomPackedIconPath;
    public override LocString Description
    {
        get
        {
            var text = base.Description;
            text.Add("Layers", IsMutable ? Amount : 1);
            text.Add("hbrgoSakiEnergyPrefix","hbrgosaki31o");
            return text;
        }
    }
}

[CustomID("NARARA_SLEEPING_POWER")] public sealed class NararaSleepingPower : NararaPower;
[CustomID("NARARA_LAYERED_DP_POWER")] public sealed class NararaLayeredDpPower : NararaPower;
[CustomID("NARARA_LAYERED_HP_POWER")] public sealed class NararaLayeredHpPower : NararaPower;
[CustomID("NARARA_OVERWORK_POWER")] public sealed class NararaOverworkPower : NararaPower;
[CustomID("NARARA_GIVE_YOU_POWER")]
public sealed class NararaGiveYouPower : NararaPower;
[CustomID("TOUR_GUIDE_POWER")]
public sealed class TourGuidePower : NararaPower
{
    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        bool applies = ChapterGift.Surcharge(card);
        modifiedCost = applies ? originalCost + 1 : originalCost;
        return applies;
    }
}
[CustomID("NARARA_PRESSURE_POWER")] public sealed class NararaPressurePower : NararaPower;

[CustomID("NARARA_NULLIFICATION_POWER")]
public sealed class NararaNullificationPower : NararaPower
{
    private int lastPlayer, lastBoss;
    public override LocString Description => lastBoss > 0
        ? StoryContent.Text("CHAPTER.CONTEST", $"出目 {lastPlayer}  对  {lastBoss}    " +
            (lastPlayer > lastBoss ? "胜出，伤害增幅 +50%" : "平局或落败，效果无效") +
            "\n" + base.Description.GetFormattedText())
        : base.Description;

    internal void Record(int player, int boss)
    {
        lastPlayer = player;
        lastBoss = boss;
        Flash();
    }
}
