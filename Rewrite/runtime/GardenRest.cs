using System.Text.Json;
using HarmonyLib;
using HBRGOSakiMod.Garden;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves.Runs;
using STS2RitsuLib.Scaffolding.Content;

namespace HBRGOSakiMod.Runtime;

public partial class ElectronicSoldierManual31O
{
    [SavedProperty] public int ThirtyACollectionUpgradeTier { get; protected set; }
    [SavedProperty] public string ThirtyACollectionUpgradeClaims { get; protected set; } = "";
    internal bool InGarden { get; set; }
    internal bool ResolvingAwards { get; set; }
    internal void Remember(IEnumerable<string> ids) => MemoryGardenMetCharacters = Album.Meet(MemoryGardenMetCharacters, ids);

    internal void MarkGarden(RosterSet team, string current)
    {
        int mask = (team.Has(Member.Taki) ? 1 : 0) | (team.Has(Member.Tomori) ? 4 : 0) |
            (team.Has(Member.Soyo) ? 8 : 0) | (team.Has(Member.Mutsumi) ? 16 : 0);
        if (mask != 29) MemoryGardenRestStoryReadyAt = "";
        else if (MemoryGardenObtainedCardMask != 29 || string.IsNullOrEmpty(MemoryGardenRestStoryReadyAt))
            MemoryGardenRestStoryReadyAt = current;
        MemoryGardenObtainedCardMask = mask;
        ThirtyACollectionUpgradeTier = Math.Max(ThirtyACollectionUpgradeTier, team.AwardLevels);
    }
    internal void GardenSeen() => MemoryGardenRestStorySeen = true;
    internal void SaveAwards(SortedDictionary<string, int> entries) => ThirtyACollectionUpgradeClaims = JsonSerializer.Serialize(entries);
    internal void Publish(Album state) => MemoryGardenSharedUpgrades = state.Save();
    internal bool SpendPoint()
    {
        if (MemoryGardenUpgradePoints < 1) return false;
        MemoryGardenUpgradePoints--;
        return true;
    }
    internal void RefundPoint() => MemoryGardenUpgradePoints++;
}

internal static partial class GardenContent
{
    private static string Location(Player owner)
    {
        var run = owner.RunState;
        return run.CurrentMapCoord is { } coord ? $"{run.CurrentActIndex}:{coord.col}:{coord.row}" : $"{run.CurrentActIndex}:none";
    }

    internal static bool TryRestStory(Player owner)
    {
        var run = owner.RunState;
        var manuals = run.Players.Select(ManualActions.Find).OfType<ElectronicSoldierManual31O>().ToArray();
        if (run.CurrentRoom is not RestSiteRoom || manuals.Any(m => m.MemoryGardenRestStorySeen)) return false;
        string here = Location(owner);
        foreach (var m in manuals) m.MarkGarden(Team(m.Owner), here);
        if (!manuals.Any(m => m.MemoryGardenObtainedCardMask == 29 && m.MemoryGardenRestStoryReadyAt != here)) return false;
        foreach (var m in manuals) m.GardenSeen();
        return true;
    }

    private static void Publish(ElectronicSoldierManual31O manual, Member member, int[] order)
    {
        var book = new Album(manual.MemoryGardenSharedUpgrades);
        book.Set(member, order);
        var cards = Deck(manual.Owner).Concat(manual.Owner.PlayerCombatState?.AllCards.OfType<GardenCard>() ?? []);
        foreach (var copy in cards.Where(c => c.Actor == member && !c.HasBeenRemovedFromState).ToArray())
            copy.ApplyOrder(Album.Visible(order, Hidden(copy)));
        manual.Publish(book);
    }

    internal static async Task DeckChanged(ElectronicSoldierManual31O manual, CardModel card)
    {
        if (card is not GardenCard memory || manual.ResolvingAwards) return;
        var player = manual.Owner;
        var team = Team(player);
        manual.MarkGarden(team, Location(player));
        if (card.Pile?.Type == PileType.Deck)
        {
            var book = new Album(manual.MemoryGardenSharedUpgrades);
            var copies = Deck(player).Where(c => c.Actor == memory.Actor);
            var highest = copies.OrderByDescending(c => c.CurrentUpgradeLevel).FirstOrDefault() ?? memory;
            Publish(manual, memory.Actor, book.Effects(memory.Actor, highest.UpgradeEffectOrder.Take(highest.CurrentUpgradeLevel)));
        }
        if (team.Has(Member.Chie))
            foreach (var payload in Deck(player).Where(c => c.Rita == 0)) payload.Rita = player.PlayerRng.Rewards.NextInt(1, 101);
        await EnsureRelics(player, team);
        if (team.Count(Squad.D31) >= 4 && player.RunState is RunState run && run.Map != null)
            GardenScout.Prepare(run, run.Map, run.CurrentActIndex);
        if (manual.ThirtyACollectionUpgradeTier < 1 || player.Creature.CombatState != null) return;
        manual.ResolvingAwards = true;
        try
        {
            SortedDictionary<string,int> claims;
            try { claims = JsonSerializer.Deserialize<SortedDictionary<string,int>>(manual.ThirtyACollectionUpgradeClaims) ?? new(); }
            catch (JsonException) { claims = new(StringComparer.Ordinal); }
            foreach (var owned in Deck(player).Where(c => c.Entry.BelongsTo(Squad.MyGo)).DistinctBy(c => c.Actor).ToArray())
            {
                int level = claims.GetValueOrDefault(owned.Entry.Key);
                while (level < manual.ThirtyACollectionUpgradeTier)
                {
                    if (owned.CanAdvance && !await Upgrade(manual, owned, false)) return;
                    claims[owned.Entry.Key] = ++level;
                    manual.SaveAwards(claims);
                }
            }
        }
        finally { manual.ResolvingAwards = false; }
    }

    internal static async Task<int?> Choose(Player owner, string title, IReadOnlyList<GardenOption> items, bool required = false,
        GardenPage page = GardenPage.Choice, int points = 0)
    {
        if (items.Count == 0 && page != GardenPage.Album) return null;
        var run = owner.RunState;
        var room = run.CurrentRoom;
        var manager = RunManager.Instance;
        var choices = manager.PlayerChoiceSynchronizer;
        uint token = choices.ReserveChoiceId(owner);
        int? selected;
        if (ManualActions.Writable(owner))
        {
            selected = await GardenView.Pick(title, items, required, page, points);
            choices.SyncLocalChoice(owner, token, PlayerChoiceResult.FromIndex(selected));
        }
        else selected = (await choices.WaitForRemoteChoice(owner, token)).AsIndexOrNull();
        if (manager.IsCleaningUp || manager.DebugOnlyGetState() != run || room != run.CurrentRoom ||
            selected == null || !items.Any(item => item.Enabled && item.Id == selected)) return null;
        return selected;
    }

    private static async Task<bool> Upgrade(ElectronicSoldierManual31O manual, GardenCard card, bool spend)
    {
        int level = card.CurrentUpgradeLevel;
        var player = manual.Owner;
        var reserved = Reserved(card);
        if (level + reserved.Count >= card.MaxUpgradeLevel) return false;
        var options = card.Effects.Offers(card.Actor, length => player.PlayerRng.Rewards.NextInt(length), reserved)
            .Select(i => new GardenOption(i, card.SkillTitle(i), card.SkillDescription(i), Card:card)).ToList();
        var selected = await Choose(player, card.Title + (spend ? " · 选择一项升级" : " · 免费升级"), options, !spend, GardenPage.Upgrade, manual.MemoryGardenUpgradePoints);
        if (selected is not { } effect || level != card.CurrentUpgradeLevel || !player.Deck.Cards.Contains(card) ||
            !card.Effects.CanLearn(card.Actor, effect, Reserved(card)) || ManualActions.Find(player) != manual || spend && !manual.SpendPoint())
            return false;
        try
        {
            Commit(card, [.. card.UpgradeEffectOrder.Take(level), effect]);
            bool applied = card.CurrentUpgradeLevel == level + 1;
            if (applied) PresentationCue.Upgrade(player, card.Entry, level + 1);
            return applied;
        }
        finally { if (spend && card.CurrentUpgradeLevel == level) manual.RefundPoint(); }
    }

    internal static async Task Visit(ElectronicSoldierManual31O manual)
    {
        if (manual.InGarden || manual.MemoryGardenUpgradePoints <= 0) return;
        var owner = manual.Owner;
        if (owner.RunState.CurrentRoom is not RestSiteRoom) return;
        manual.InGarden = true;
        try
        {
            var available = new List<GardenOption>();
            foreach (var memory in Album.Encounters(manual.MemoryGardenMetCharacters))
            {
                var owned = Owned(owner, memory.Id);

                var preview = owned ?? (GardenCard)Model(memory.Id).ToMutable();
                if (owned == null) preview.Owner = owner;
                string detail = preview.GetDescriptionForPile(PileType.Deck);
                available.Add(new((int)memory.Id, memory.Name + " · " + preview.Title,
                    (owned == null ? "获得这张牌" : owned.CanAdvance ? $"升级  {owned.CurrentUpgradeLevel}/{owned.MaxUpgradeLevel}" : "已全部升级") + "\n" + detail,
                    Card:preview, Owned:owned != null, Enabled:owned?.CanAdvance ?? true));
            }
            int? choice = await Choose(owner, $"记忆之庭 · 升级点 {manual.MemoryGardenUpgradePoints}", available, page:GardenPage.Album, points:manual.MemoryGardenUpgradePoints);
            if (choice == null || ManualActions.Find(owner) != manual || manual.MemoryGardenUpgradePoints <= 0) return;
            var member = (Member)choice.Value;
            if (Owned(owner, member) is { } previous) { await Upgrade(manual, previous, true); return; }
            if (!manual.SpendPoint()) return;
            GardenCard? granted = null;
            try
            {
                granted = (GardenCard)owner.RunState.CreateCard(Model(member), owner);
                granted.ApplyOrder(new Album(manual.MemoryGardenSharedUpgrades).Effects(member));
                await GardenAcquisition.Give(granted);
            }
            finally
            {
                if (granted == null || !owner.Deck.Cards.Contains(granted))
                {
                    if (granted is { Pile: null, HasBeenRemovedFromState: false }) granted.RemoveFromState();
                    manual.RefundPoint();
                }
            }
        }
        finally { manual.InGarden = false; }
    }
}

internal sealed class GardenRest(Player owner) : ModRestSiteOptionTemplate(owner)
{
    internal const string Key = "HBR_MEMORY_GARDEN";
    public override string OptionId => Key;
    public override string CustomIconPath => "res://images/ui/memory_garden.png";
    public override bool IsEnabled => ManualActions.Find(Owner) is { MemoryGardenUpgradePoints: > 0, InGarden: false };
    public override LocString Description
    {
        get
        {
            int points = ManualActions.Find(Owner)?.MemoryGardenUpgradePoints ?? 0;
            var text = new LocString("rest_site_ui", "OPTION_HBR_MEMORY_GARDEN." +
                (points == 0 ? "descriptionNoPoints" : "description"));
            text.Add("points", points);
            return text;
        }
    }
    public override async Task<bool> OnSelect()
    {
        if (ManualActions.Find(Owner) is { } manual) await GardenContent.Visit(manual);
        return false; // Gallery visits never consume the campfire.
    }
}

[HarmonyPatch(typeof(RestSiteOption), "Generate")]
internal static class GardenRestBinding
{
    private static void Postfix(Player player, List<RestSiteOption> __result)
    {
        if (WorldBattle.IsHero(player) && ManualActions.Find(player) != null && __result.All(r => r.OptionId != GardenRest.Key))
            __result.Add(new GardenRest(player));
    }
}

// Garden upgrades require an explicit skill selection shared by all copies.
// Exclude them from the vanilla smith and from generic random upgrades.
[HarmonyPatch(typeof(CardModel), "get_" + nameof(CardModel.IsUpgradable))]
internal static class GardenSmithFilter
{
    private static void Postfix(CardModel __instance, ref bool __result)
    {
        if (__instance is GardenCard) __result = false;
    }
}
