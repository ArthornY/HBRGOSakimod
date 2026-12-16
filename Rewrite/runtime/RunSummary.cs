using Godot;
using HarmonyLib;
using HBRGOSakiMod.Combat;
using HBRGOSakiMod.Core.Nodes.Combat;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Screens.GameOverScreen;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.ValueProps;

namespace HBRGOSakiMod.Runtime;

[HarmonyPatch(typeof(CardModel), nameof(CardModel.OnPlayWrapper))]
internal static class RunDamage
{
    private static void Prefix(CardModel __instance, out PlayDamage<Player>? __state)
    {
        __state = null;
        if (PlayDamage<Player>.Current != null || !__instance.IsMutable || __instance.Owner is not { } player ||
            player.Creature.CombatState is not { } combat || !WorldBattle.IsHero(player)) return;
        var update = SharedPlay.For(player)?.Plays.Track(combat.RoundNumber, __instance.Title);
        __state = PlayDamage<Player>.Begin(player, update);
    }

    private static void Finalizer(PlayDamage<Player>? __state, ref Task __result)
    {
        if (__state != null) __result = __state.Leave(__result);
    }

    internal static void Hit(Creature target, decimal amount)
    {
        if (amount <= 0 || PlayDamage<Player>.Current is not { } play) return;
        var actor = play.Owner.Creature;
        if (actor.CombatState == null || actor.CombatState != target.CombatState || actor.Side == target.Side) return;
        var total = play.Add(amount);
        play.Owner.GetRelic<SoulOfAnchor>()?.Observe(total);
    }
}

public partial class SoulOfAnchor
{
    [SavedProperty] public string RunPeakTotalDamageData { get; protected set; } = "";
    internal decimal Peak => PlayDamage<Player>.Parse(RunPeakTotalDamageData);

    internal void Observe(decimal amount)
    {
        if (amount > Peak) RunPeakTotalDamageData = PlayDamage<Player>.Save(amount);
    }

    public override Task AfterDamageGiven(PlayerChoiceContext choices, Creature? dealer, DamageResult result,
        ValueProp props, Creature target, CardModel? source)
    {
        // The host dispatches this callback to every participating relic.
        if (PlayDamage<Player>.Current?.Owner == Owner)
            RunDamage.Hit(target, (decimal)result.BlockedDamage + result.UnblockedDamage + result.OverkillDamage);
        return Task.CompletedTask;
    }
}

[HarmonyPatch(typeof(NGameOverScreen), nameof(NGameOverScreen._Ready))]
internal static class RunSummary
{
    private static void Postfix(Player? ____localPlayer, RunHistory? ____history,
        MegaRichTextLabel? ____deathQuote, ref string ____encounterQuote,
        Control? ____creatureContainer, Node? ____summaryContainer)
    {
        if (____localPlayer is not { } player || !WorldBattle.IsHero(player)) return;
        if (____history is { Win: false } && player.Character is Hero31O or HbrgoSaki30A)
        {
            if (____deathQuote != null) ____deathQuote.Text = "hidesuwa";
            ____encounterQuote = "兵败如山倒啊desuwa";
            if (____creatureContainer != null) BindPortrait(____creatureContainer);
        }

        var box = ____summaryContainer?.GetNodeOrNull<VBoxContainer>("Container");
        if (box == null || box.HasNode("HbrgoRunPeakTotalDamage")) return;
        var peak = player.GetRelic<SoulOfAnchor>()?.Peak ?? 0;
        var label = new Label
        {
            Name = "HbrgoRunPeakTotalDamage",
            Text = "最高总伤：" + PlayDamage<Player>.Display(peak),
            HorizontalAlignment = HorizontalAlignment.Center,
            CustomMinimumSize = new(0, 48),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        label.AddThemeFontSizeOverride("font_size", 24);
        box.AddChild(label);
        box.MoveChild(label, 0);
    }

    private static void BindPortrait(Control container)
    {
        // The game may reparent the combat portrait after the screen is ready.
        foreach (var child in container.GetChildren())
            if (child is NHBRGOSakiCreatureVisuals existing) { existing.ShowDefeat(); return; }

        container.ChildEnteredTree += Entered;
        void Entered(Node child)
        {
            if (child is not NHBRGOSakiCreatureVisuals portrait) return;
            container.ChildEnteredTree -= Entered;
            portrait.ShowDefeat();
        }
    }
}
