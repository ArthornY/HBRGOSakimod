using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;

namespace HBRGOSakiMod.Runtime;

// Attach to the host HP bar so an enemy without a shield is still resizable.
[HarmonyPatch]
public partial class SettingsGauge : Node
{
    private const string SizeMethod = "SetHpBarContainerSizeWithOffsetsImmediately";
    private static readonly Action<NHealthBar, Vector2> Resize =
        AccessTools.Method(typeof(NHealthBar), SizeMethod, [typeof(Vector2)])
            .CreateDelegate<Action<NHealthBar, Vector2>>();

    private static float Height => HBRGOSakiConfig.HpDpThicknessPercent * .16f;
    private Creature? enemy;
    private NHealthBar bar = null!;
    private int lastSize;

    [HarmonyPrefix, HarmonyPatch(typeof(NHealthBar), SizeMethod)]
    private static void SizeEnemy(Creature? ____creature, ref Vector2 __0)
    {
        if (____creature?.Monster != null) __0.Y = Height;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(NHealthBar), nameof(NHealthBar.SetCreature))]
    private static void Watch(NHealthBar __instance, Creature __0)
    {
        const string name = "HbrGaugeSizing";
        var watcher = __instance.GetNodeOrNull<SettingsGauge>(name);
        if (__0.Monster == null)
        {
            if (watcher != null) watcher.enemy = null;
            return;
        }
        if (watcher == null)
        {
            watcher = new SettingsGauge { Name = name, bar = __instance };
            __instance.AddChild(watcher);
        }
        watcher.enemy = __0;
        watcher.lastSize = 0;
    }

    public override void _Process(double delta)
    {
        if (enemy == null || lastSize == HBRGOSakiConfig.HpDpThicknessPercent ||
            bar.HpBarContainer is not { Size.X: > 0 } hp) return;
        lastSize = HBRGOSakiConfig.HpDpThicknessPercent;
        Resize(bar, new Vector2(hp.Size.X, Height));
        bar.RefreshValues();
    }

    private static bool Over(Control? surface, Vector2 pointer)
    {
        if (surface == null || !surface.IsVisibleInTree()) return false;
        for (Node? n = surface; n != null; n = n.GetParent())
            if (n is CanvasItem item && item.Modulate.A <= .01f) return false;
        var world = surface.GetGlobalTransformWithCanvas();
        return !Mathf.IsZeroApprox(world.Determinant()) &&
            new Rect2(Vector2.Zero, surface.Size).HasPoint(world.AffineInverse() * pointer);
    }

    public override void _Input(InputEvent input)
    {
        if (enemy is not { IsAlive: true } ||
            input is not InputEventMouseButton { Pressed: true, AltPressed: true,
                ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } mouse ||
            NCombatRoom.Instance is not { } room || !room.IsVisibleInTree() ||
            ActiveScreenContext.Instance?.IsCurrent(room) != true ||
            CombatManager.Instance is not { IsInProgress: true, IsOverOrEnding: false }) return;
        var health = bar.HpBarContainer;
        if (!Over(health, mouse.Position) &&
            bar.GetNodeOrNull<ProtectionBar>("HbrProtection")?.ContainsGauge(mouse.Position) != true &&
            !(health?.GetNodeOrNull<Control>("HbrHpReserveLayers") is { } extra &&
              extra.GetChildren().OfType<Control>().Any(c => Over(c, mouse.Position)))) return;

        HBRGOSakiConfig.ScrollGauge(mouse.ButtonIndex == MouseButton.WheelUp ? 1 : -1, mouse.Factor);
        GetViewport().SetInputAsHandled();
    }
}
