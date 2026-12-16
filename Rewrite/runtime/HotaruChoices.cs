using HarmonyLib;
using HBRGOSakiMod.Hotaru;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using STS2RitsuLib.Scaffolding.Content;

namespace HBRGOSakiMod.Runtime;

internal static class HotaruChoice
{
    internal static HotaruCard Token(Player player, string title, string body)
    {
        var option = (HotaruCard)ModelDb.Card<HotaruCannonChoiceToken>().ToMutable();
        option.Owner = player;
        option.ChoiceTitle = title;
        option.ChoiceText = body;
        return option;
    }

    internal static HotaruCard Token(Player player, Gun gun, Battery b, bool upgrade)
    {
        string key = gun == Gun.Endgame ? "FINAL" : gun.ToString().ToUpperInvariant();
        string title = new LocString("monsters", "HOTARU_" + key + "_CANNON.name").GetFormattedText();
        int lv = b.Level(gun);
        int level = upgrade ? lv+1 : lv;
        string body = $"Lv.{lv}  {b.Soul(gun)}% / {b.Max(gun)}%";
        if (gun != Gun.Endgame)
        {
            string suffix = upgrade ? level.ToString() : "base";
            var tip = new LocString("rest_site_ui", $"HOTARU_CANNON_UPGRADE.{gun.ToString().ToLowerInvariant()}.{suffix}");
            if (gun == Gun.Absolution && level == 4 && upgrade) tip.Add("energyPrefix",player.Character.CardPool.EnergyColorName);
            body += "\n" + tip.GetFormattedText();
        }
        return Token(player, title + $" · {level}", body);
    }

    internal static async Task<int> Pick(PlayerChoiceContext ctx, Player player, CardModel[] previews, bool skip)
    {
        if (previews.Length == 0) return -1;
        try
        {
            var selected = previews.Length <= 3
                ? await CardSelectCmd.FromChooseACardScreen(ctx, previews, player, skip)
                : (await CardSelectCmd.FromSimpleGrid(ctx, previews, player,
                    new CardSelectorPrefs(new LocString("rest_site_ui","HOTARU_CANNON_UPGRADE.choosePrompt"),
                        skip ? 0 : 1, 1))).FirstOrDefault();
            return Array.IndexOf(previews, selected);
        }
        finally
        {
            foreach (var card in previews)
                if (!card.HasBeenRemovedFromState && card.Pile == null) card.RemoveFromState();
        }
    }
}

internal sealed class HotaruRest(Player player) : ModRestSiteOptionTemplate(player)
{
    private const string Key = "HOTARU_CANNON_UPGRADE";
    public override string OptionId => Key;
    public override string CustomIconPath => "res://images/relics/millsage.webp";
    private Millsage? Relic => Owner.GetRelic<Millsage>();
    private HotaruElectronicSoldierManual? Manual => Owner.GetRelic<HotaruElectronicSoldierManual>();
    private Gun[] Options => Relic is not { } relic ? [] :
        Battery.Originals.Where(g => !relic.Run.Lost(g) && relic.Run.Level(g) < 7).ToArray();
    private bool picking;
    public override bool IsEnabled => !picking && Manual?.MemoryGardenUpgradePoints > 0 && Options.Length > 0;
    public override LocString Description
    {
        get
        {
            string suffix = Options.Length == 0 ? "Maxed" : Manual?.MemoryGardenUpgradePoints > 0 ? "" : "NoPoints";
            var text = new LocString("rest_site_ui", "OPTION_" + Key + ".description" + suffix);
            text.Add("points", Manual?.MemoryGardenUpgradePoints ?? 0);
            return text;
        }
    }

    public override async Task<bool> OnSelect()
    {
        if (!IsEnabled || Owner.RunState.CurrentRoom is not RestSiteRoom room || Relic is not { } relic ||
            Manual is not { } manual) return false;
        picking = true;
        try
        {
            var ctx = new BlockingPlayerChoiceContext();
            var options = Options;
            var levels = options.Select(relic.Run.Level).ToArray();
            bool Current() => Owner.RunState.CurrentRoom == room && Relic == relic && Manual == manual;
            var choices = Battery.Originals.Select(g => HotaruUpgrade.Option(Owner,relic.Run,g)).ToArray();
            var selectedGun = await GardenContent.Choose(Owner,"",choices,page:GardenPage.Cannon,
                points:manual.MemoryGardenUpgradePoints);
            int index = selectedGun is int gun ? Array.IndexOf(options,(Gun)gun) : -1;
            if (index < 0 || !Current() || !manual.Spend(relic.Run, options[index], levels[index])) return false;
            if (!relic.Run.Offer(options[index])) return false;
            CardModel[] forms = [ModelDb.Card<HotaruSacrifice>().ToMutable(), ModelDb.Card<HotaruRedemption>().ToMutable()];
            foreach (var form in forms) form.Owner = Owner;
            int selected = await HotaruChoice.Pick(ctx, Owner, forms, true);
            if (!Current()) return false;
            if (selected < 0) relic.Run.Declined = true;
            else
            {
                CardModel reward = selected == 0 ? ModelDb.Card<HotaruSacrifice>() : ModelDb.Card<HotaruRedemption>();
                var actual = Owner.RunState.CreateCard(reward, Owner);
                await CardPileCmd.Add(actual, PileType.Deck);
            }
        }
        finally { picking = false; }
        // Purchasing an upgrade does not consume a campfire action.
        return false;
    }
}

[HarmonyPatch(typeof(RestSiteOption), "Generate")]
internal static class HotaruRestHook
{
    private static void Postfix(Player player, List<RestSiteOption> __result)
    {
        if (player.Character is HbrgoHotaru && player.GetRelic<Millsage>() != null && !__result.Any(x => x is HotaruRest))
            __result.Add(new HotaruRest(player));
    }
}

[HarmonyPatch]
internal static class HotaruDescription
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.PropertyGetter(typeof(RelicModel), nameof(RelicModel.DynamicDescription));
        yield return AccessTools.PropertyGetter(typeof(RelicModel), nameof(RelicModel.DynamicEventDescription));
    }

    private static void Postfix(RelicModel __instance, ref LocString __result)
    {
        if (__instance is HotaruIridescence glow) glow.Describe(__result);
        if (__instance is Millsage { Layers: 6 }) __result = new LocString("relics","MILLSAGE.fullChargeDescription");
    }
}

[HarmonyPatch(typeof(RelicCmd),nameof(RelicCmd.Obtain),typeof(RelicModel),typeof(Player),typeof(int))]
internal static class HotaruDuplicateRelic
{
    private static bool Prefix(RelicModel relic, Player player, ref Task<RelicModel> __result)
    {
        if (relic is not (Millsage or HotaruIridescence) || player.GetRelic<Millsage>() is not { } existing)
            return true;
        RelicModel result;
        if (relic is Millsage)
        {
            existing.Run.Millsage = Math.Min(existing.Layers + 1, 6);
            result = existing;
        }
        else if (player.GetRelic<HotaruIridescence>() is { } glow)
        {
            existing.Run.Rainbow = Math.Min(6,glow.Layers + 1);
            result = glow;
        }
        else return true;
        existing.Changed();
        __result = Task.FromResult(result);
        return false;
    }
}
