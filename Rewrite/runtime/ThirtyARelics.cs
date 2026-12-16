using System.Text.Json;
using BaseLib.Utils.Attributes;
using HarmonyLib;
using HBRGOSakiMod.ThirtyA;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.ValueProps;

namespace HBRGOSakiMod.Runtime;

[CustomID("ELECTRONIC_SOLDIER_MANUAL")]
public sealed class ElectronicSoldierManual : ElectronicSoldierManual31O;

[CustomID("MOMENT_OF_REIGN")]
public class MomentOfReign() : StarterRelic("restoration_moment.png")
{
    [SavedProperty] public string SummonableMonsterIds { get; protected set; } = "";
    [SavedProperty] public string ObtainedPhantomMonsterIds { get; protected set; } = "";
    [SavedProperty] public string PhantomHealthData { get; protected set; } = "";
    [SavedProperty] public string PhantomBaseMaxHpData { get; protected set; } = "";
    [SavedProperty] public string PendingPhantomReviveMonsterId { get; internal set; } = "";
    [SavedProperty] public string LastSummonedTemporaryData { get; internal set; } = "";
    [SavedProperty] public int NextSummonableMonsterInstanceId { get; protected set; } = 1;
    [SavedProperty] public int PhantomMaxHpAdjustment { get; protected set; }
    [SavedProperty] public int PhantomLostMaxDp { get; protected internal set; }
    [SavedProperty] public int LastSummonedRosterEntryId { get; internal set; }
    [SavedProperty] public int ActiveRosterEntryId { get; internal set; }
    [SavedProperty] public int PendingCombatExperience { get; internal set; }
    [SavedProperty] public int PhantomDamageTakenCount { get; internal set; }
    [SavedProperty] public int PhantomReviveTurnNumber { get; internal set; }
    [SavedProperty] public int PendingCardRemovalRewards { get; internal set; }
    [SavedProperty] public bool HasSummonedThisCombat { get; internal set; }
    [SavedProperty] public bool HasUsedFullUpgradeInheritance { get; internal set; }
    [SavedProperty] public bool HasUsedLingeringReviveThisCombat { get; internal set; }
    public override bool AddsPet => true;
    public override bool SpawnsPets => true;
    internal PhantomBattle? Live { get; private set; }
    private string? cached;
    private PhantomEntry[] entries = [];
    internal PhantomEntry[] Entries
    {
        get
        {
            if (cached != SummonableMonsterIds)
            {
                entries = PhantomEntry.Parse(SummonableMonsterIds).ToArray();
                cached = SummonableMonsterIds;
            }
            return entries;
        }
    }

    internal void Save(IEnumerable<PhantomEntry> updated)
    {
        entries = updated.OrderBy(e => e.Serial).ToArray();
        SummonableMonsterIds = cached = string.Join('\n', entries.Select(e => e.Encode()));
    }

    internal bool Update(int serial, Func<PhantomEntry, PhantomEntry> change)
    {
        if (serial <= 0 || Entries.All(e => e.Serial != serial)) return false;
        Save(Entries.Select(e => e.Serial == serial ? change(e) : e));
        return true;
    }

    internal bool Has<T>() where T : ThirtyAReward => Owner.GetRelic<T>() is { IsMelted: false };
    internal bool Ticket => Has<TicketStubThirtyA>();
    internal int InitialLevels => this is BecomeGodHbrgoSaki ? 2 : 0;

    internal void Replace(MomentOfReign old)
    {
        SummonableMonsterIds = old.SummonableMonsterIds;
        ObtainedPhantomMonsterIds = old.ObtainedPhantomMonsterIds;
        PhantomHealthData = old.PhantomHealthData;
        PhantomBaseMaxHpData = old.PhantomBaseMaxHpData;
        LastSummonedRosterEntryId = old.LastSummonedRosterEntryId;
        LastSummonedTemporaryData = old.LastSummonedTemporaryData;
        PhantomMaxHpAdjustment = old.PhantomMaxHpAdjustment;
        PhantomLostMaxDp = old.PhantomLostMaxDp;
        HasUsedFullUpgradeInheritance = old.HasUsedFullUpgradeInheritance;
        NextSummonableMonsterInstanceId = old.NextSummonableMonsterInstanceId;
    }

    private static T Read<T>(string data) where T : class, new()
    {
        if (string.IsNullOrEmpty(data)) return new();
        try { return JsonSerializer.Deserialize<T>(data) ?? new(); }
        catch (JsonException) { return new(); }
    }

    internal decimal? Health(int serial) =>
        Read<Dictionary<int, decimal>>(PhantomHealthData).TryGetValue(serial, out var value) ? value : null;
    internal void Store(int serial, decimal hp)
    {
        var data = Read<Dictionary<int, decimal>>(PhantomHealthData);
        data[serial] = Math.Max(0, hp);
        PhantomHealthData = JsonSerializer.Serialize(data);
    }

    internal IEnumerable<string> Known => Read<List<string>>(ObtainedPhantomMonsterIds)
        .Concat(Entries.Select(e => e.Monster)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);

    internal bool Add(MonsterModel kind, int level, int rank)
    {
        if (kind.Id.Entry is "BATTLE_FRIEND_V1" or "BATTLE_FRIEND_V2") return false;
        string key = kind.Id.ToString();
        var known = Known.ToHashSet();
        if (rank == 2 && !known.Contains(key) && Has<FormerFoesThirtyA>()) level++;
        known.Add(key);
        ObtainedPhantomMonsterIds = JsonSerializer.Serialize(known.Order(StringComparer.Ordinal));
        var list = Entries.ToList();
        int serial = Math.Max(NextSummonableMonsterInstanceId, 1 + list.Select(e => e.Serial).DefaultIfEmpty().Max());
        int copies = 1 + (Live?.Power(Song.DevourRemainingLife) ?? 0);
        for (int i = 0; i < copies; ++i)
            list.Add(new PhantomEntry(serial++, key, rank).LevelBy(Math.Max(1, level) - 1 + InitialLevels));
        NextSummonableMonsterInstanceId = serial;
        Save(list);
        return true;
    }

    internal void Resize(decimal signed)
    {
        int change = (int)Math.Clamp(decimal.Truncate(signed), int.MinValue, int.MaxValue);
        PhantomMaxHpAdjustment = (int)Math.Clamp(PhantomMaxHpAdjustment + (long)change, int.MinValue, int.MaxValue);
        Live?.Resize(change);
    }

    private int protectedExhausts;
    private int extraRewards;
    private int extraChoices;
#if STS2_0115
    public override CardLocation ModifyCardPlayResultLocation(CardModel card, bool isAutoPlay,
        ResourceInfo resources, CardLocation location)
    {
        (location.pileType, location.position) = ModifyCardPlayResultPileTypeAndPosition(card, isAutoPlay, resources,
            location.pileType, location.position);
        return location;
    }

    public override Task AfterModifyingCardPlayResultLocation(CardModel card, CardLocation location) =>
        AfterModifyingCardPlayResultPileOrPosition(card, location.pileType, location.position);

    private (PileType, CardPilePosition) ModifyCardPlayResultPileTypeAndPosition(CardModel card,
#else
    public override (PileType, CardPilePosition) ModifyCardPlayResultPileTypeAndPosition(CardModel card,
#endif
        bool isAutoPlay, ResourceInfo resources, PileType pileType, CardPilePosition position)
    {
        if (card.Owner == Owner && Live != null && protectedExhausts < Live.Gene("SpectralKnight") &&
            pileType == PileType.Exhaust && card.Keywords.Contains(CardKeyword.Exhaust)) return (PileType.Discard,position);
        return (pileType,position);
    }

#if STS2_0115
    private Task AfterModifyingCardPlayResultPileOrPosition(CardModel card, PileType pileType,
#else
    public override Task AfterModifyingCardPlayResultPileOrPosition(CardModel card, PileType pileType,
#endif
        CardPilePosition position)
    {
        if (card.Owner == Owner && pileType == PileType.Discard && card.Keywords.Contains(CardKeyword.Exhaust))
            protectedExhausts++;
        return Task.CompletedTask;
    }

    public override bool TryModifyRewards(Player player, List<Reward> rewards, AbstractRoom? room)
    {
        if (player != Owner || room is not CombatRoom fight) return false;
        int count = Live?.Gene("ThievingHopper") ?? extraRewards;
        int choices = Live?.Gene("ThievingHopper", true) ?? extraChoices;
        for (int i = 0; i < Math.Min(50,count); i++)
            rewards.Add(new CardReward(CardCreationOptions.ForRoom(player,fight.RoomType),3 + Math.Min(20,choices),player));
        return count > 0;
    }

    public override Task BeforeCombatStart()
    {
        protectedExhausts = extraRewards = extraChoices = 0;
        if (Owner.Character is not HbrgoSaki30A) return Task.CompletedTask;
        HasSummonedThisCombat = HasUsedLingeringReviveThisCombat = false;
        PendingCombatExperience = PendingCardRemovalRewards = PhantomDamageTakenCount = PhantomReviveTurnNumber = 0;
        ActiveRosterEntryId = 0;
        PendingPhantomReviveMonsterId = "";
        Live = new(this);
        return Live.Start(new BlockingPlayerChoiceContext());
    }

    public override async Task AfterCombatEnd(CombatRoom room)
    {
        if (Live == null) return;
        Live.Commit();
        int count = PendingCardRemovalRewards;
        PendingCardRemovalRewards = ActiveRosterEntryId = PendingCombatExperience = PhantomReviveTurnNumber = 0;
        PendingPhantomReviveMonsterId = "";
        HasSummonedThisCombat = false;
        int gold = Live.Gold;
        extraRewards = Live.Gene("ThievingHopper");
        extraChoices = Live.Gene("ThievingHopper",true);
        Live = null;
        if (!Owner.Creature.IsAlive) return;
        for (int i = 0; i < count; ++i) room.AddExtraReward(Owner, new CardRemovalReward(Owner));
        if (gold > 0) await PlayerCmd.GainGold(gold, Owner);
    }

    public override Task BeforeSideTurnStart(PlayerChoiceContext context, CombatSide side, IReadOnlyList<Creature> participants,
        ICombatState combatState) =>
        side == Owner.Creature.Side && participants.Contains(Owner.Creature) && Live != null ?
            Live.BeginTurn(context) : Task.CompletedTask;

    public override Task AfterSideTurnEndLate(PlayerChoiceContext context, CombatSide side, IEnumerable<Creature> participants) =>
        side == Owner.Creature.Side && participants.Contains(Owner.Creature) && Live != null ?
            Live.EndTurn(context) : Task.CompletedTask;

    public override Task AfterPlayerTurnStart(PlayerChoiceContext context, Player player) =>
        player == Owner && Live != null ? Live.TurnReady(context) : Task.CompletedTask;

    public override Task BeforeAttack(AttackCommand command) =>
        Live?.Shield(command) ?? Task.CompletedTask;

    public override Task AfterAttack(PlayerChoiceContext ctx, AttackCommand command)
    {
        Live?.FinishShield(command);
        return Task.CompletedTask;
    }

#if STS2_0115
    public override Task AfterDeath(PlayerChoiceContext context, Creature creature, MegaCrit.Sts2.Core.Models.CardModel? cause, bool wasRemovalPrevented, float deathAnimLength)
#else
    public override Task AfterDeath(PlayerChoiceContext context, Creature creature, bool wasRemovalPrevented, float deathAnimLength)
#endif
    =>
        !wasRemovalPrevented && Live != null ? Live.Death(context, creature) : Task.CompletedTask;

    public override Task AfterDamageReceived(PlayerChoiceContext context, Creature target, DamageResult result, ValueProp props,
        Creature? dealer, CardModel? cardSource) => Live?.Injury(context, target, result, props, dealer) ?? Task.CompletedTask;

    public override Task AfterCardExhausted(PlayerChoiceContext context, CardModel card, bool causedByEthereal) =>
        card.Owner == Owner && Live != null ? Live.Exhausted(context) : Task.CompletedTask;

    public override decimal ModifyMerchantPrice(Player player, MerchantEntry entry, decimal cost) =>
        player != Owner ? cost : cost * (1 - Math.Clamp(Entries.Select(e => e.Bonus("FakeMerchant")).DefaultIfEmpty().Max(), 0, 100) / 100);

#if STS2_0115
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? cardSource, MegaCrit.Sts2.Core.Entities.Cards.CardPlay? played)
#else
    public override decimal ModifyDamageMultiplicative(Creature? target, decimal amount, ValueProp props,
        Creature? dealer, CardModel? cardSource)
#endif
    =>
        Live != null && target != null && props.IsPoweredAttack()
            ? 1 - (target == Live.Main ? Live.GuardedReduction : target == Owner.Creature ? Live.InheritedDefense : 0) / 100 : 1;

    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        modifiedCost = originalCost;
        if (Live == null || card.Owner != Owner || card.Type != CardType.Power || originalCost <= 0) return false;
        modifiedCost = Math.Max(0, originalCost - Live.Discount);
        return modifiedCost != originalCost;
    }

    public override bool TryModifyPowerAmountReceived(PowerModel canonicalPower, Creature target, decimal amount,
        Creature? applier, out decimal modifiedAmount)
    {
        modifiedAmount = amount;
        if (target != Owner.Creature || Live?.Power(Song.ImmaculateDress) is not > 0 ||
            Live.Main?.HasPower<MegaCrit.Sts2.Core.Models.Powers.ArtifactPower>() != true ||
            canonicalPower.GetTypeForAmount(amount) != MegaCrit.Sts2.Core.Entities.Powers.PowerType.Debuff) return false;
        modifiedAmount = 0;
        return true;
    }

    public override async Task AfterModifyingPowerAmountReceived(PowerModel power)
    {
        if (Live?.Power(Song.ImmaculateDress) > 0 &&
            Live.Main?.GetPower<MegaCrit.Sts2.Core.Models.Powers.ArtifactPower>() is { } shield)
            await PowerCmd.ModifyAmount(new BlockingPlayerChoiceContext(),shield,-1,Owner.Creature,null);
    }

    protected override void AfterCloned()
    {
        base.AfterCloned();
        Live = null;
        cached = null;
        entries = [];
    }
}

[CustomID("BECOME_GOD_HBRGO_SAKI")]
public sealed class BecomeGodHbrgoSaki : MomentOfReign
{
    public override Task AfterObtained()
    {
        Save(Entries.Select(e => e.LevelBy(2)));
        return Task.CompletedTask;
    }
}

public abstract class ThirtyAReward(RelicRarity grade) : RewardRelic(grade, "relics/restoration_moment.png")
{
    internal override bool Available => base.Available && Owner.Character is HbrgoSaki30A;
}

[CustomID("LETTER_ARRIVES_THIRTY_A")]
public sealed class LetterArrivesThirtyA() : ThirtyAReward(RelicRarity.Common)
{
    [SavedProperty] public bool UsedThisCombat { get; private set; }
    public override Task BeforeCombatStart()
    {
        UsedThisCombat = false;
        return Task.CompletedTask;
    }
    internal async Task Act(PlayerChoiceContext context)
    {
        if (UsedThisCombat || !Available) return;
        UsedThisCombat = true;
        Flash();
        await CardPileCmd.Draw(context, Owner);
    }
}

[CustomID("FORMER_FOES_THIRTY_A")]
public sealed class FormerFoesThirtyA() : ThirtyAReward(RelicRarity.Uncommon);

[CustomID("TICKET_STUB_THIRTY_A")]
public sealed class TicketStubThirtyA() : ThirtyAReward(RelicRarity.Uncommon);

[CustomID("CHECKMATE_THIRTY_A")]
public sealed class CheckmateThirtyA() : ThirtyAReward(RelicRarity.Uncommon)
{
    [SavedProperty] public int OrdinaryTurn { get; private set; } = -1;
    [SavedProperty] public bool OrdinaryUsed { get; private set; }
    [SavedProperty] public bool OrdinaryArmed { get; private set; }
    private object? extra;
    public override Task BeforeCombatStart()
    {
        OrdinaryUsed = OrdinaryArmed = false;
        OrdinaryTurn = -1;
        extra = null;
        return Task.CompletedTask;
    }
    public override Task BeforeCardPlayed(CardPlay play)
    {
        if (!Available || play.Card.Owner != Owner || play.Card.Type != CardType.Attack) return Task.CompletedTask;
        int turn = Owner.PlayerCombatState!.TurnNumber;
        var token = DriveHost.CurrentToken(Owner);
        if (turn != OrdinaryTurn || token != extra)
        {
            extra = token;
            OrdinaryTurn = turn;
            OrdinaryArmed = OrdinaryUsed = false;
        }
        if (!OrdinaryUsed) OrdinaryArmed = OrdinaryUsed = true;
        return Task.CompletedTask;
    }
    internal int Consume()
    {
        if (!Available || !OrdinaryArmed || OrdinaryTurn != Owner.PlayerCombatState?.TurnNumber ||
            DriveHost.CurrentToken(Owner) != extra) return 0;
        OrdinaryArmed = false;
        Flash();
        return 25;
    }
}

[CustomID("PHANTOMS_OF_BYGONE_DAYS_THIRTY_A")]
public sealed class PhantomsOfBygoneDaysThirtyA() : ThirtyAReward(RelicRarity.Rare)
{
    [SavedProperty] public int PendingRewards { get; private set; }
    public override bool ShowCounter => IsMutable && PendingRewards > 0;
    public override int DisplayAmount => PendingRewards;
    internal async Task Revive(PlayerChoiceContext context)
    {
        if (!Available) return;
        PendingRewards++;
        if (Owner.PlayerCombatState?.Phase == PlayerTurnPhase.Play) await Grant(context);
    }
    internal async Task Grant(PlayerChoiceContext context)
    {
        if (PendingRewards <= 0 || !Available) return;
        int total = PendingRewards;
        PendingRewards = 0;
        Flash();
        await PlayerCmd.GainEnergy(total, Owner);
        await CardPileCmd.Draw(context, total, Owner);
    }
    public override Task AfterCombatEnd(CombatRoom room)
    {
        PendingRewards = 0;
        return Task.CompletedTask;
    }
}

[CustomID("SHELTER_RATION_COUPON_THIRTY_A")]
public sealed class ShelterRationCouponThirtyA() : ThirtyAReward(RelicRarity.Shop)
{
    public override Task AfterItemPurchased(Player player, MerchantEntry itemPurchased, int goldSpent)
    {
        if (Available && player == Owner && ThirtyABridge.Relic(player) is { } book &&
            book.Update(book.LastSummonedRosterEntryId, e => e.Gain(PhantomEntry.Reward(1, book.Ticket)))) Flash();
        return Task.CompletedTask;
    }
}

[HarmonyPatch(typeof(TouchOfOrobas), "GetStarterRelic")]
internal static class ThirtyAStarter
{
    private static bool Prefix(Player __0, ref RelicModel? __result)
    {
        if (__0.Character is not HbrgoSaki30A) return true;
        __result = __0.Relics.FirstOrDefault(r => r is MomentOfReign and not BecomeGodHbrgoSaki);
        return false;
    }
}

[HarmonyPatch(typeof(TouchOfOrobas), nameof(TouchOfOrobas.GetUpgradedStarterRelic))]
internal static class ThirtyAReplacement
{
    private static void Postfix(RelicModel starterRelic, ref RelicModel __result)
    {
        if (starterRelic is MomentOfReign and not BecomeGodHbrgoSaki) __result = ModelDb.Relic<BecomeGodHbrgoSaki>();
    }
}

[HarmonyPatch(typeof(RelicCmd), nameof(RelicCmd.Replace))]
internal static class ThirtyATransfer
{
    private static void Prefix(RelicModel original, RelicModel replace)
    {
        if (original is MomentOfReign old && replace is BecomeGodHbrgoSaki next) next.Replace(old);
    }
}
