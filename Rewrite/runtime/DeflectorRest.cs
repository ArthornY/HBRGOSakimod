using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.Localization;
using STS2RitsuLib.Scaffolding.Content;

namespace HBRGOSakiMod.Runtime;

internal sealed class DeflectorRest(Player player) : ModRestSiteOptionTemplate(player)
{
    internal const string Key = "HBR_DP_REVIVE";
    private DeflectorProtection? Shield => Owner.GetRelic<DeflectorProtection>();
    public override string OptionId => Key;
    public override string CustomIconPath => "res://images/relics/deflector_protection.png";
    public override bool IsEnabled => Shield?.Resources is { IsAlive: true, IsDpBroken: true };
    public override LocString Description
    {
        get
        {
            var line = new LocString("rest_site_ui", "OPTION_" + Key + ".description");
            line.Add("DP", (int)((Shield?.MaxDp ?? 0) * .30m));
            return line;
        }
    }

    public override Task<bool> OnSelect() => Task.FromResult(IsEnabled && Shield?.Revive() > 0);
}

[HarmonyPatch(typeof(RestSiteOption), "Generate")]
internal static class DeflectorRestBinding
{
    private static void Postfix(Player player, List<RestSiteOption> __result)
    {
        if (player.GetRelic<DeflectorProtection>() != null && __result.All(item => item.OptionId != DeflectorRest.Key))
            __result.Add(new DeflectorRest(player));
    }
}
