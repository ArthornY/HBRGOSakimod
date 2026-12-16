using BaseLib.Utils.Attributes;
using HarmonyLib;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Garden;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Saves.Runs;
using STS2RitsuLib.Interactions.RightClick;
using STS2RitsuLib.Relics.Visibility;
using static HBRGOSakiMod.Garden.Member;

namespace HBRGOSakiMod.Runtime;

internal static partial class GardenContent
{
    internal static readonly Type[] RelicTypes =
    [
        typeof(GardenAnchor), typeof(GardenMyGo), typeof(Garden31A), typeof(Garden31B), typeof(Garden31C),
        typeof(Garden31D), typeof(Garden31E), typeof(Garden31F), typeof(Garden31X), typeof(Garden30G),
        typeof(GardenSnack), typeof(GardenFamily), typeof(GardenFamiliar), typeof(GardenCryChic)
    ];

    internal static async Task EnsureRelics(Player owner, RosterSet team)
    {
        foreach (Type type in RelicTypes.Skip(1))
        {
            var existing = owner.Relics.OfType<GardenBond>().FirstOrDefault(r => r.GetType() == type);
            if (existing != null) { existing.Refresh(); continue; }
            var bond = (GardenBond)ModelDb.GetById<RelicModel>(ModelDb.GetId(type));
            if (bond.Kinds(team) > 0) await RelicCmd.Obtain((RelicModel)bond.ToMutable(), owner);
        }
    }
}

public abstract class GardenBond(Squad? squad = null, string image = "relics/thirty_a.png") : RewardRelic(RelicRarity.Event, image)
{
    internal virtual int Kinds(RosterSet roster) => squad is { } group ? roster.Count(group) : 0;
    public override bool ShowCounter => IsMutable;
    public override int DisplayAmount => IsMutable && Owner != null ? Kinds(GardenContent.Team(Owner)) : 0;
    internal void Refresh() => InvokeDisplayAmountChanged();

    internal void Populate(LocString line)
    {
        int count = DisplayAmount;
        var state = IsMutable && Owner?.Creature.CombatState != null ? GardenContent.State(Owner) : null;
        int tier = count / 2;
        line.Add("Kinds", count);
        line.Add("Servants", count);
        line.Add("MaximumUses", Math.Min(tier, 2));
        line.Add("RemainingUses", Math.Max(0, Math.Min(tier, 2) - (state?.Charges ?? 0)));
        line.Add("CurrentIntel", state?.Intel ?? 0);
        line.Add("IntelCap", count >= 2 ? count : 0);
        line.Add("ActiveTiers", tier > 0 ? string.Join("、", Enumerable.Range(1, tier).Select(i => $"{2*i}种")) : "尚无");
        line.Add("NextTier", tier == 3 ? "全部生效" : $"{2*tier + 2}种");
        line.Add("CounterDamage", 25);
        line.Add("Tier", tier);
        line.Add("ActiveText", count == 2 ? "已生效" : "未生效");
        line.Add("UsedText", state?.FamilyUsed == true ? "本回合已触发" : "可触发");
        line.Add("RanaBonus", (this as GardenSnack)?.RanaFoodBonuses * 10 ?? 0);
        line.Add("ByakkoBonus", (this as GardenSnack)?.ByakkoFoodBonuses * 10 ?? 0);
        line.Add("San", (this as Garden30G)?.San ?? 100);
        line.Add("Popularity", (this as Garden30G)?.Popularity ?? 0);
        line.Add("NextRoundStart", (this as Garden30G)?.NextRoundStart ?? 0);
        string TeamNames(bool arrived) => string.Join("、", Gallery.All.Where(c => c.BelongsTo(Squad.E31) &&
            (state?.Arrived.Contains(c.Id) == true) == arrived).Select(c => c.Name));
        line.Add("Arrived", TeamNames(true));
        line.Add("Missing", TeamNames(false));
        line.Add("ExtraTurnState", state?.Reunion == true ? "已获得" : "尚未获得");
        line.Add("MemberEffects", IsMutable && squad == Squad.X31 ? CrossText(tier) : "");
    }

    private string CrossText(int tier)
    {
        Member[] group = [Carol, Yingxia, Irene, Vritika, Maria, Charlotta];
        int[] amount = [10, 1, 10, 1, 3, 5];
        var roster = GardenContent.Team(Owner);
        return string.Join("\n", group.Select((member, i) =>
        {
            var line = new LocString("relics", "THIRTY_ONE_X_COLLECTION.member." + i);
            line.Add("Value", roster.Has(member) ? amount[i] * tier : 0);
            return line.GetFormattedText();
        }));
    }
}

[CustomID("FABRICATED_SOUL_OF_ANCHOR")]
public sealed class GardenAnchor : SoulOfAnchor;
[CustomID("THIRTY_A_COLLECTION")]
public sealed class GardenMyGo() : GardenBond(Squad.MyGo);
[CustomID("THIRTY_ONE_A_COLLECTION")]
public sealed class Garden31A() : GardenBond(Squad.A31, "relics/thirty_one_a.png")
{
    [SavedProperty] public bool Live { get; internal set; }
}
[CustomID("THIRTY_ONE_B_COLLECTION")]
public sealed class Garden31B() : GardenBond(Squad.B31);
[CustomID("THIRTY_ONE_C_COLLECTION")]
public sealed class Garden31C() : GardenBond(Squad.C31, "ui/thirty_one_c/yamawaki_servant_icon.png"),
    IModRightClickableRelic, IModRightClickableModel
{
    private bool Ready => Available && Owner.Creature.IsAlive && Owner.Creature.CombatState is { CurrentSide: CombatSide.Player }
        && CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsOverOrEnding &&
        GardenContent.State(Owner).Charges < GardenContent.Team(Owner).Cavalry;
    public bool CanHandleRightClickLocal(ModRightClickContext context) => Ready && !CombatManager.Instance.PlayerActionsDisabled;
    public bool CanExecuteRightClick(ModRightClickExecutionContext context) => Ready;
    public async Task OnRightClick(ModRightClickExecutionContext context)
    {
        if (!Ready || Owner.Creature.CombatState is not { } board) return;
        var choices = new BlockingPlayerChoiceContext();
        GardenContent.State(Owner).Charges++;
        Flash();
        for (int i = 0; i < 6; i++)
            foreach (var enemy in board.HittableEnemies.ToArray())
                if (enemy.IsAlive) await WorldBattle.Hit(choices, Owner, null, enemy, new Hit(2));
        int layers = DisplayAmount >= 6 ? 2 : 1;
        await PowerCmd.Apply<WeakPower>(choices, board.HittableEnemies.ToArray(), layers, Owner.Creature, null);
        await PowerCmd.Apply<VulnerablePower>(choices, board.HittableEnemies.ToArray(), layers, Owner.Creature, null);
    }
}
[CustomID("THIRTY_ONE_D_COLLECTION")]
public sealed class Garden31D() : GardenBond(Squad.D31, "relics/thirty_one_d.png")
{
    [SavedProperty] public string ScoutingData { get; internal set; } = "";
    [SavedProperty] public bool IntelRewardGiven { get; private set; }
    internal void Paid(bool value) => IntelRewardGiven = value;
}
[CustomID("THIRTY_ONE_E_COLLECTION")]
public sealed class Garden31E() : GardenBond(Squad.E31, "relics/thirty_one_e.png")
{
    [SavedProperty] public int ArrivedMembers { get; private set; }
    [SavedProperty] public bool AllArrivedRewardGiven { get; private set; }
    internal void Sync(GardenBattle state)
    {
        ArrivedMembers = state.Arrived.Aggregate(0, (mask, id) => mask | 1 << ((int)id - (int)Ichiko));
        AllArrivedRewardGiven = state.Reunion;
    }
}
[CustomID("THIRTY_ONE_F_COLLECTION")]
public sealed class Garden31F() : GardenBond(Squad.F31, "relics/thirty_one_f.png");
[CustomID("THIRTY_ONE_X_COLLECTION")]
public sealed class Garden31X() : GardenBond(Squad.X31, "relics/thirty_one_x.png");
[CustomID("THIRTY_G_COLLECTION_RELIC")]
public sealed class Garden30G() : GardenBond(Squad.G30, "relics/thirty_g.png")
{
    [SavedProperty] public int San { get; private set; } = 100;
    [SavedProperty] public int Popularity { get; private set; }
    [SavedProperty] public int NextRoundStart { get; private set; }
    [SavedProperty] public string ThirtyGPhysicalId { get; private set; } = "";
    public override Task AfterRoomEntered(AbstractRoom room)
    {
        string act = Owner.RunState.CurrentActIndex.ToString();
        if (room is RestSiteRoom || ThirtyGPhysicalId != act) San = 100;
        ThirtyGPhysicalId = act;
        return Task.CompletedTask;
    }

    [SavedProperty] public int ProposalSerial { get; private set; }

    internal static void SetStage(GardenBattle battle, GardenCard card, int stage)
    {
        if (stage == 0) battle.Proposals.Remove(card);
        else battle.Proposals[card] = stage;
        card.ProposalStage = stage;
        if (card.DeckVersion is GardenCard deck) deck.ProposalStage = stage;
        if (!card.HasBeenRemovedFromState && !card.EnergyCost.CostsX) card.InvokeEnergyCostChanged();
    }

    internal void Prepare(GardenBattle battle)
    {
        if (Owner.PlayerCombatState == null) return;
        foreach (var card in Owner.PlayerCombatState.AllCards.OfType<GardenCard>())
            if (card.ProposalStage != 0) battle.Proposals[card] = card.ProposalStage;
    }

    public override Task AfterCombatEnd(CombatRoom room)
    {
        foreach (var card in GardenContent.Deck(Owner).Where(c => c.ProposalStage == ProposalRules.WholeBattle))
        {
            card.ProposalStage = 0;
            card.LastingPlays = 1;
        }
        return Task.CompletedTask;
    }

    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        bool reduced = card is GardenCard { IsMutable: true, ProposalStage: ProposalRules.Pending } && card.Owner == Owner &&
            !card.EnergyCost.CostsX && originalCost > 0;
        modifiedCost = reduced ? Math.Max(0, originalCost - 1) : originalCost;
        return reduced;
    }

    internal async Task Propose(PlayerChoiceContext choices, GardenBattle state)
    {
        int kinds = DisplayAmount;
        if (San <= 0 || kinds < 2 || Owner.PlayerCombatState == null) return;
        var pool = Owner.PlayerCombatState.AllCards.OfType<GardenCard>().Where(c => c.IsMutable && c.Owner == Owner &&
            !c.HasBeenRemovedFromState && ProposalRules.Eligible(c.Actor, c.ProposalStage, c.LastingPlays) &&
            !state.Proposals.ContainsKey(c)).Distinct().ToArray();
        if (pool.Length == 0) return;
        var rng = new MegaCrit.Sts2.Core.Random.Rng(Owner.RunState.Rng.Seed, $"hbrgo_30g_proposal_{Owner.NetId}_{ProposalSerial}");
        int? index = GardenContent.Knows(Owner, Yuina, 5)
            ? await GardenContent.Choose(Owner, "选择求婚对象", pool.Select((c, i) =>
                new GardenOption(i, c.Entry.Name, c.Title, c.PortraitPath)).ToArray(), true)
            : rng.NextInt(pool.Length);
        if (index == null || index < 0 || index >= pool.Length) return;
        var card = pool[index.Value];
        int reaction = kinds >= 6 ? rng.NextInt(1, 4) : 0;
        int loss = rng.NextInt(1, 101);
        ProposalSerial++;
        var next = ProposalRules.Advance(kinds, San, loss, Popularity, NextRoundStart);
        state.Reactions[card] = reaction;
        SetStage(state, card, ProposalRules.Start(card.Actor));
        if (card.DeckVersion is GardenCard deck) deck.InMarriageVote = true;
        foreach (var yuina in GardenContent.Deck(Owner).Where(c => c.Actor == Yuina && c.U(6))) yuina.LastingSkill++;
        var before = Owner.Creature.CombatState;
        await PresentationCue.Proposal(Owner, card, San, next.San, next.Vote ? 10 : next.Popularity, reaction, loss, next.Vote);
        if (before == null || before != Owner.Creature.CombatState || CombatManager.Instance.IsOverOrEnding) return;
        (San, Popularity, NextRoundStart) = (next.San, next.Popularity, next.Next);
        Refresh();
        if (reaction == 2 && Owner.Creature.CombatState is { } board)
        {
            var shock = new Hit(3.06m) { DestructionGainMultiplier = .4m };
            for (int hit = 0; hit < 3 && Owner.Creature.IsAlive; hit++)
                foreach (var enemy in board.HittableEnemies.ToArray())
                    if (enemy.IsAlive) await GardenContent.Strike(choices, Owner, null, enemy, shock);
        }
        if (next.Vote)
        {
            var selected = GardenContent.Deck(Owner).Where(c => c.InMarriageVote).ToArray();
            foreach (var candidate in selected) candidate.InMarriageVote = false;
            await GardenContent.UpgradeProposals(Owner, selected);
        }
    }
}
[CustomID("TIGERS_MOUTH_SNACK_BOND")]
public sealed class GardenSnack() : GardenBond()
{
    [SavedProperty] public int RanaFoodBonuses { get; private set; }
    [SavedProperty] public int ByakkoFoodBonuses { get; private set; }
    internal override int Kinds(RosterSet roster) => (roster.Has(Rana) ? 1 : 0) + (roster.Has(Byakko) ? 1 : 0);
    internal void Food(string id)
    {
        if (!Available || DisplayAmount != 2 || id is not ("STRAWBERRY" or "PEAR" or "MANGO" or "FAKE_MANGO" or
            "DRAGON_FRUIT" or "LEES_WAFFLE" or "FAKE_LEES_WAFFLE" or "CHOSEN_CHEESE" or "BREAD" or "YUMMY_COOKIE"
            or "ICE_CREAM" or "LASTING_CANDY" or "LUNAR_PASTRY" or "MEAT_ON_THE_BONE" or "NUTRITIOUS_SOUP" or
            "BONE_TEA" or "EMBER_TEA" or "RED_VINE_TEA" or "TEA_OF_DISCOURTESY" or "VERY_HOT_COCOA")) return;
        if (Owner.PlayerRng.Rewards.NextInt(2) == 0) RanaFoodBonuses++;
        else ByakkoFoodBonuses++;
        Flash();
    }
}
[CustomID("FAMILY_IS_LIKE_THIS_BOND")]
public sealed class GardenFamily() : GardenBond()
{
    internal override int Kinds(RosterSet roster) => (roster.Has(Ichigo) ? 1 : 0) + (roster.Has(Sumomo) ? 1 : 0);
}
[CustomID("DEMON_KING_AND_FAMILIAR_BOND")]
public sealed class GardenFamiliar() : GardenBond()
{
    internal override int Kinds(RosterSet roster) => (roster.Has(Wakki) ? 1 : 0) + (roster.Has(Yayoi) ? 1 : 0);
}
[CustomID("CRY_CHIC_COLLECTION")]
public sealed class GardenCryChic() : GardenBond(Squad.CryChic);

[HarmonyPatch(typeof(RelicCmd), nameof(RelicCmd.Obtain), typeof(RelicModel), typeof(Player), typeof(int))]
internal static class GardenSnackAward
{
    private static void Postfix(Player player, ref Task<RelicModel> __result)
    {
        if (!GardenTreasure.InsideGrant && player.GetRelic<GardenSnack>() is { } bond) __result = Credit(__result, bond);
    }
    private static async Task<RelicModel> Credit(Task<RelicModel> task, GardenSnack bond)
    {
        var relic = await task;
        if (relic != null) bond.Food(relic.Id.Entry);
        return relic!;
    }
}

[HarmonyPatch(typeof(RelicModel), "get_" + nameof(RelicModel.DynamicDescription))]
internal static class GardenBondDescription
{
    private static void Postfix(RelicModel __instance, LocString __result)
    {
        if (__instance is GardenBond bond) bond.Populate(__result);
    }
}
