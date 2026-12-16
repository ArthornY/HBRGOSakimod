using System.Collections.Frozen;
using System.Reflection;
using BaseLib.Utils.Attributes;
using HarmonyLib;
using HBRGOSakiMod.World;
using HBRGOSakiMod.Presentation;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using STS2RitsuLib;
using STS2RitsuLib.Content;

namespace HBRGOSakiMod.Runtime;

internal static class WorldContent
{
    private static FrozenDictionary<string, Type> Types<T>() => typeof(T).Assembly.GetExportedTypes()
        .Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(T)))
        .ToFrozenDictionary(t => t.GetCustomAttribute<CustomIDAttribute>()!.ID);

    private static readonly FrozenDictionary<string, Type> Monsters = Types<WorldMonster>();
    private static readonly FrozenDictionary<string, Type> Encounters = Types<WorldEncounter>();
    internal static EncounterModel Encounter(string key) =>
        ModelDb.GetById<EncounterModel>(ModelDb.GetId(Encounters[key]));
    internal static MonsterModel Monster(string key) =>
        ModelDb.GetById<MonsterModel>(ModelDb.GetId(Monsters[key]));

    internal static void Validate()
    {
        if (!Monsters.Keys.ToHashSet().SetEquals(Bestiary.Enemies.Select(e => e.Id)) ||
            !Encounters.Keys.ToHashSet().SetEquals(Bestiary.Groups.Select(g => g.Id)))
            throw new InvalidOperationException("Encounter data and host models disagree.");
    }

    internal static void Register()
    {
        Validate();
        var content = RitsuLibFramework.GetContentRegistry("HBRGOSakiMod");
        foreach (var profile in Bestiary.Enemies)
            content.RegisterMonster(Monsters[profile.Id]);
    }
}

public abstract class WorldEncounter(string key) : EncounterModel
{
    private readonly Formation group = Bestiary.Groups.Single(g => g.Id == key);
    public override RoomType RoomType => Enum.Parse<RoomType>(group.Room);
    public override bool IsWeak => group.Weak;
    public override string BossNodePath => group.Room == "Boss"
        ? WorkshopHud.BossImage(group.Id, false) : base.BossNodePath;
    public override MegaSkeletonDataResource? BossNodeSpineResource => null;
    public override float GetCameraScaling() => group.Id == "TEZUKA_SAKI_BOSS" ? .95f : base.GetCameraScaling();
    public override IEnumerable<MonsterModel> AllPossibleMonsters =>
        group.Members.Select(m => m.Species).Distinct().Select(WorldContent.Monster);

    protected override IReadOnlyList<(MonsterModel, string?)> GenerateMonsters() =>
        group.Members.Select(member =>
        {
            var monster = (WorldMonster)WorldContent.Monster(member.Species).ToMutable();
            monster.Placement = member;
            return ((MonsterModel)monster, (string?)null);
        }).ToArray();
}

[HarmonyPatch]
internal static class WorldActPool
{
    [HarmonyPostfix, HarmonyPatch(typeof(ActModel), "get_AllEncounters")]
    private static void All(ActModel __instance, ref IEnumerable<EncounterModel> __result) =>
        Append(__instance, ref __result, _ => true);

    [HarmonyPostfix, HarmonyPatch(typeof(ActModel), "get_AllWeakEncounters")]
    private static void Weak(ActModel __instance, ref IEnumerable<EncounterModel> __result) =>
        Append(__instance, ref __result, group => group.Weak);

    [HarmonyPostfix, HarmonyPatch(typeof(ActModel), "get_AllRegularEncounters")]
    private static void Normal(ActModel __instance, ref IEnumerable<EncounterModel> __result) =>
        Append(__instance, ref __result, group => !group.Weak && group.Room == "Monster");

    [HarmonyPostfix, HarmonyPatch(typeof(ActModel), "get_AllEliteEncounters")]
    private static void Elites(ActModel __instance, ref IEnumerable<EncounterModel> __result) =>
        Append(__instance, ref __result, group => group.Room == "Elite", HBRGOSakiConfig.ForceModEliteBossEncounters);

    [HarmonyPostfix, HarmonyPatch(typeof(ActModel), "get_AllBossEncounters")]
    private static void Bosses(ActModel __instance, ref IEnumerable<EncounterModel> __result) =>
        Append(__instance, ref __result, group => group.Room == "Boss", HBRGOSakiConfig.ForceModBossEncounters);

    private static void Append(ActModel model, ref IEnumerable<EncounterModel> result,
        Func<Formation, bool> filter, bool force = false)
    {
        int act = model.Index + 1;
        if (act is < 1 or > 3) return;
        var extras = Bestiary.Groups.Where(g => g.Act == act && filter(g)).Select(g => WorldContent.Encounter(g.Id)).ToArray();
        if (extras.Length > 0) result = force ? extras : result.Concat(extras).DistinctBy(e => e.Id).ToArray();
    }
}


// Run history normally looks up the encounter ID directly. BaseLib can add
// the mod prefix, and Narara shares Flat Hand's art in this Workshop build.
[HarmonyPatch(typeof(ImageHelper), "GetRoomIconSuffix")]
internal static class BossHistoryIcon
{
    private static readonly HashSet<string> Bosses = Bestiary.Groups.Where(g => g.Room == "Boss")
        .Select(g => g.Id).ToHashSet(StringComparer.Ordinal);

    private static void Postfix(RoomType __1, ModelId? __2, ref string? __result)
    {
        if (__1 != RoomType.Boss || __2 == null) return;
        string id = __2.Entry;
        foreach (string prefix in new[] { "HBRGOSAKIMOD-", "HBRGO_SAKI_MOD_ENCOUNTER_" })
            if (id.StartsWith(prefix, StringComparison.Ordinal)) id = id[prefix.Length..];
        if (Bosses.Contains(id)) __result = Path.GetFileName(WorkshopHud.BossImage(id, true));
    }
}
