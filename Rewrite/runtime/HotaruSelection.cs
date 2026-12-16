using System.Reflection;
using System.Reflection.Emit;
using Godot;
using HarmonyLib;
using HBRGOSakiMod.Chapter;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;

namespace HBRGOSakiMod.Runtime;

// Keep the portrait and compendium available during the numeric redesign.
// Unlock animations must not remove the temporary lock.
[HarmonyPatch]
internal static class HotaruSelection
{
    [HarmonyPostfix, HarmonyPatch(typeof(NCharacterSelectButton),nameof(NCharacterSelectButton.Init))]
    private static void Initialize(CharacterModel character, ref bool ____isLocked, TextureRect? ____lock)
    {
        if (character is not HbrgoHotaru || !Journey.RedesignLocked) return;
        ____isLocked = true;
        ____lock?.Show();
    }

    [HarmonyPrefix, HarmonyPatch(typeof(NCharacterSelectButton),"UnlockIfPossible")]
    private static bool CanUnlock(NCharacterSelectButton __instance) =>
        __instance.Character is not HbrgoHotaru || !Journey.RedesignLocked;
}

[HarmonyPatch(typeof(NCreature),nameof(NCreature._Ready))]
internal static class HotaruPetView
{
    internal static void Postfix(NCreature __instance)
    {
        if (__instance.Entity?.Monster is not HotaruPet) return;
#if STS2_0115
        __instance.SetIsInteractable(true, true);
#else
        __instance.ToggleIsInteractable(true);
#endif
        __instance.GetNodeOrNull<Control>("HealthBar/HealthBar")?.Hide();
        if (__instance.GetNodeOrNull<HotaruOrbit>("CannonOrbit") == null)
            __instance.AddChild(new HotaruOrbit { Name = "CannonOrbit" });
    }
}

// A cannon is a valid selection for its owner's cannon cards. It is never
// made generally hittable, including while the mouse rests over a pet.
[HarmonyPatch(typeof(NTargetManager),nameof(NTargetManager._Process))]
internal static class HotaruHover
{
    private static readonly AccessTools.FieldRef<NTargetManager,TargetType> Mode =
        AccessTools.FieldRefAccess<NTargetManager,TargetType>("_validTargetsType");
    private static readonly MethodInfo Hovered = AccessTools.PropertyGetter(typeof(NTargetManager),"HoveredNode");

    private static bool Available(Creature unit, NTargetManager menu)
    {
        if (unit.IsHittable) return true;
        if (!menu.IsInSelection || unit.Monster is not HotaruPet) return false;
        var type = Mode(menu);
        return (type == HotaruAim.Ordinary || type == HotaruAim.Either || type == HotaruAim.Maximum) &&
            Hovered.Invoke(menu,null) is NCreature node && node.Entity == unit && menu.AllowedToTargetNode(node);
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var getter = AccessTools.PropertyGetter(typeof(Creature),nameof(Creature.IsHittable));
        var check = AccessTools.Method(typeof(HotaruHover),nameof(Available));
        foreach (var op in instructions)
        {
            if (!op.Calls(getter)) yield return op;
            else
            {
                yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(op);
                yield return new CodeInstruction(OpCodes.Call,check).MoveBlocksFrom(op);
            }
        }
    }
}
