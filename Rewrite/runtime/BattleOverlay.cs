using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;

namespace HBRGOSakiMod.Runtime;

public abstract partial class BattleOverlay : Control, IOverlayScreen, IScreenContext
{
    protected Player Viewer { get; init; } = null!;
    protected Control Canvas { get; private set; } = null!;
    protected abstract Vector2 Design { get; }
    protected abstract string Shade { get; }
    protected abstract void Build();
    protected abstract void Refresh();
    protected virtual bool KeyPress(Key key) => false;
    protected virtual void Back() => Close();
    protected virtual bool Upscale => false;
    private double delay;
    private bool closing;
    public NetScreenType ScreenType => NetScreenType.Room;
    public bool UseSharedBackstop => false;
    public abstract Control DefaultFocusedControl { get; }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var shade = new ColorRect { Color = new Color(Shade), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Canvas = BattleArt.Add(this, new Control(), 0, 0, Design.X, Design.Y);
        Build();
        Resized += Arrange;
        Arrange();
        Refresh();
    }

    private void Arrange()
    {
        var room = Upscale ? Size : Size - Vector2.One * 64;
        float scale = Math.Clamp(Math.Min(room.X / Design.X, room.Y / Design.Y), .1f, Upscale ? 5 : 1);
        Canvas.Position = (Size - Design * scale) / 2;
        Canvas.Scale = Vector2.One * scale;
    }

    public override void _Process(double delta)
    {
        if (closing || !Visible || (delay -= delta) > 0) return;
        delay = .07;
        if (CombatManager.Instance?.IsInProgress != true || !Viewer.Creature.IsAlive ||
            BattleControls.LocalPlayer() != Viewer) Close();
        else Refresh();
    }

    public override void _Input(InputEvent input)
    {
        if (closing || !IsVisibleInTree() || NOverlayStack.Instance?.Peek() != this) return;
        if (input.IsActionPressed("ui_cancel") || input is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }
            or InputEventKey { Keycode: Key.Escape or Key.Backspace, Pressed: true, Echo: false })
            Back();
        else if (input is not InputEventKey { Pressed: true, Echo: false } k || !KeyPress(k.Keycode)) return;
        GetViewport().SetInputAsHandled();
    }

    public void AfterOverlayOpened() => NHoverTipSet.Clear();
    public void AfterOverlayShown() => Visible = true;
    public void AfterOverlayHidden() => Visible = false;
    public void AfterOverlayClosed() { closing = true; QueueFree(); }

    protected void Close()
    {
        if (closing || NOverlayStack.Instance?.Peek() != this) return;
        closing = true;
        NOverlayStack.Instance.Remove(this);
    }

    protected static FontFile Bitmap(string name)
    {
        var font = GD.Load<FontFile>(BattleArt.Root + name + ".fnt");
        font.FixedSizeScaleMode = TextServer.FixedSizeScaleMode.Enabled;
        font.ModulateColorGlyphs = true;
        return font;
    }
}
