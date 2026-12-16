using System.Text.RegularExpressions;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Potions;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Potions;
using MegaCrit.Sts2.Core.TestSupport;
using static HBRGOSakiMod.Runtime.WorkshopTipsGeometry;

namespace HBRGOSakiMod.Runtime;

[HarmonyPatch(typeof(PotionModel),nameof(PotionModel.DynamicDescription),MethodType.Getter)]
internal static class WorkshopPotionDamage
{
    internal static WorkshopTipsAim? Selection;
    private static readonly System.Reflection.MethodInfo? Cursor =
        AccessTools.PropertyGetter(typeof(NTargetManager),"HoveredNode");

    internal static bool Damaging(PotionModel potion) => potion.DynamicVars.Values.Any(v => v is DamageVar);

    internal static bool CanShow(PotionModel potion) =>
        potion is { IsMutable:true, HasBeenRemovedFromState:false, Owner.Creature.IsAlive:true } &&
        potion.Owner.Creature.CombatState is { } combat && combat.RunState == potion.Owner.RunState &&
        CombatManager.Instance is { IsInProgress:true, IsEnding:false } && Damaging(potion);

    internal static Creature? Target(PotionModel potion)
    {
        var aim = Selection;
        if (!Alive(aim) || aim!.Model != potion || aim.SelectionTask.IsCompleted ||
            aim.Manager is not { IsInSelection:true } manager || !Alive(manager) ||
            Cursor?.Invoke(manager,null) is not NCreature node || node.Entity is not { IsAlive:true } target)
            return null;
        return potion.Owner.Creature.CombatState is { } combat && combat == target.CombatState &&
            combat.Creatures.Contains(target) && potion.IsValidTarget(target) ? target : null;
    }

    private static Creature[] Group(PotionModel potion)
    {
        var state = potion.Owner.Creature.CombatState!;
        if (potion is FoulPotion)
            return state.Creatures.Where(c => c.IsAlive && !c.IsPet && c.CombatState == state).ToArray();
        return potion.TargetType is TargetType.AllEnemies or TargetType.RandomEnemy
            ? state.HittableEnemies.Where(c => c.IsAlive && c.CombatState == state).ToArray() : [];
    }

    private static decimal Amount(PotionModel potion,DamageVar value,Creature? target)
    {
        var actor = potion.Owner.Creature;
        decimal amount = Hook.ModifyDamage(potion.Owner.RunState,actor.CombatState,target,actor,
            value.BaseValue,value.Props,null,
#if STS2_0115
            null,
#endif
            ModifyDamageHookType.All,CardPreviewMode.Normal,out _);
        return decimal.Floor(Math.Clamp(amount,0,HBRGOSakiMod.Combat.Hit.SingleHitLimit));
    }

    // The LocString is ephemeral. Keep damage and preview values on the live potion unchanged.
    private static void Postfix(PotionModel __instance,LocString? __result)
    {
        if (__result == null || !CanShow(__instance)) return;
        string text = __result.GetRawText();
        var enemies = Group(__instance);
        var selected = Target(__instance);
        foreach (var value in __instance.DynamicVars.Values.OfType<DamageVar>())
        {
            var key = value.Name;
            bool structured = Regex.IsMatch(text,@"\{\s*"+Regex.Escape(key)+@"\s*[:.\[]");
            decimal amount;
            if (enemies.Length > 0)
            {
                var values = enemies.Select(t => Amount(__instance,value,t)).ToArray();
                var low = values.Min();
                var high = values.Max();
                if (!structured && low != high)
                {
                    __result.Add(key,$"{low:0}–{high:0}");
                    continue;
                }
                amount = high == low ? low : Amount(__instance,value,null);
            }
            else amount = Amount(__instance,value,selected);
            if (structured) __result.Add(new DamageVar(key,amount,value.Props));
            else __result.Add(key,amount);
        }
    }

    internal static string Detail(PotionModel model)
    {
        if (!CanShow(model)) return "";
        var enemies = Group(model);
        if (enemies.Length < 2) return "";
        var values = model.DynamicVars.Values.OfType<DamageVar>().ToArray();
        var rows = enemies.Select(unit => values.Select(v => Amount(model,v,unit)).ToArray()).ToArray();
        if (rows.All(row => row.SequenceEqual(rows[0]))) return "";
        static string Safe(string s) => s.Replace("[","[lb]",StringComparison.Ordinal);
        return "\n"+string.Join("\n",enemies.Select((unit,i) => Safe(unit.Name)+"　"+
            string.Join("　",values.Select((v,j) => (values.Length == 1 ? "" : Safe(v.Name)+" ")+
                $"[blue]{rows[i][j]:0}[/blue]"))));
    }
}

[HarmonyPatch(typeof(NPotionHolder),"TargetNode")]
internal static class WorkshopPotionSelection
{
    private static void Postfix(NPotionHolder __instance,Task __result)
    {
        if (TestMode.IsOn || __result.IsCompleted || !Alive(__instance) ||
            __instance.Potion?.Model is not { } model || !WorkshopPotionDamage.CanShow(model) ||
            !LocalContext.IsMe(model.Owner) || NRun.Instance?.GlobalUi?.TargetManager is not { } manager) return;
        __instance.AddChild(new WorkshopTipsAim
        {
            Model = model, SelectionTask = __result, Manager = manager,
            MouseFilter = Control.MouseFilterEnum.Ignore, Size = __instance.Size
        });
    }
}

/// <summary>The selection task remains owned by the game. A short-lived anchor
/// displays live values only while that same selection is active.</summary>
public partial class WorkshopTipsAim : Control
{
    internal Task SelectionTask = null!;
    internal PotionModel Model = null!;
    internal NTargetManager Manager = null!;
    private static readonly System.Reflection.MethodInfo? Below =
        typeof(NHoverTipSet).GetMethod("SetAlignmentBelow",[typeof(Vector2)]);

    internal void Align(NHoverTipSet tips)
    {
        if (Below != null) Below.Invoke(tips,[GlobalPosition+Vector2.Down*Size.Y*1.5f]);
        else if (Enum.TryParse<HoverTipAlignment>("Center",out var center)) tips.SetAlignment(this,center);
        else tips.GlobalPosition = GlobalPosition+Vector2.Down*Size.Y*1.5f;
    }

    public override void _Ready()
    {
        WorkshopPotionDamage.Selection = this;
        bool hidden = NHoverTipSet.shouldBlockHoverTips;
        try
        {
            NHoverTipSet.shouldBlockHoverTips = false;
            var tips = NHoverTipSet.CreateAndShow(this,Model.HoverTips,HoverTipAlignment.None);
            if (tips != null) Align(tips);
        }
        finally { NHoverTipSet.shouldBlockHoverTips = hidden; }
    }

    public override void _Process(double delta)
    {
        if (SelectionTask.IsCompleted || !Alive(Manager) || !Manager.IsInSelection ||
            !WorkshopPotionDamage.CanShow(Model)) QueueFree();
    }

    public override void _ExitTree()
    {
        if (WorkshopPotionDamage.Selection == this) WorkshopPotionDamage.Selection = null;
        NHoverTipSet.Remove(this);
    }
}
