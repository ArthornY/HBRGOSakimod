using Godot;
using HarmonyLib;
using HBRGOSakiMod.Presentation;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Nodes.Debug;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;

namespace HBRGOSakiMod.Runtime;

[HarmonyPatch]
public sealed partial class TitleScreen : Control
{
    private const string TitleKey = "SakiTitle";
    private const string Art = WorkshopHud.Root + "title/";
    private static readonly Vector2 Design = new(1920, 1080);
    private NMainMenu menu = null!;
    private Control sheet = null!, controls = null!, list = null!;
    private Button start = null!;
    private NMainMenuTextButton? site;
    private bool started, refreshing;

    // Include the website in the host's own menu navigation before it collects the rows.
    [HarmonyPrefix, HarmonyPatch(typeof(NMainMenu), "_Ready")]
    private static void Website(NMainMenu __instance)
    {
        var rows = __instance.GetNodeOrNull<Control>("MainMenuTextButtons");
        if (rows == null || rows.HasNode("SakiWebsite") ||
            rows.GetNodeOrNull<NMainMenuTextButton>("MultiplayerButton") is not { } original ||
            original.GetChild(0) is not MegaLabel template) return;
        var entry = new NMainMenuTextButton
        {
            Name = "SakiWebsite", Theme = original.Theme, CustomMinimumSize = original.CustomMinimumSize,
            SizeFlagsHorizontal = original.SizeFlagsHorizontal, MouseFilter = original.MouseFilter,
            FocusMode = FocusModeEnum.All, MouseDefaultCursorShape = CursorShape.PointingHand
        };
        var caption = (MegaLabel)template.Duplicate((int)DuplicateFlags.Scripts);
        entry.AddChild(caption);
        caption.Resized += () => caption.PivotOffset = caption.Size / 2;
        rows.AddChild(entry);
        rows.MoveChild(entry, original.GetIndex() + 1);
        entry.Connect(NClickableControl.SignalName.Released, Callable.From<NButton>(_ =>
        {
            if (entry.IsEnabled && entry.IsVisibleInTree() && ActiveScreenContext.Instance.IsCurrent(__instance))
                OS.ShellOpen("https://hbrgo.com");
        }));
    }

    [HarmonyPostfix, HarmonyPatch(typeof(NMainMenu), "_Ready")]
    private static void Mount(NMainMenu __instance)
    {
        if (__instance.HasNode(TitleKey) || __instance.GetNodeOrNull<Control>("MainMenuBg") is not { } bg ||
            __instance.GetNodeOrNull<Control>("MainMenuTextButtons") is not { } buttons) return;
        var panel = new TitleScreen { Name = TitleKey, menu = __instance, list = buttons };
        __instance.AddChild(panel);
        __instance.MoveChild(panel, bg.GetIndex() + 1);
        bg.Hide();
        bg.ProcessMode = ProcessModeEnum.Disabled;
        if (ActiveScreenContext.Instance.IsCurrent(__instance)) panel.start.GrabFocus();
    }

    [HarmonyPrefix, HarmonyPatch(typeof(NMainMenu), "DefaultFocusedControl", MethodType.Getter)]
    private static bool Focus(NMainMenu __instance, ref Control __result)
    {
        var panel = __instance.GetNodeOrNull<TitleScreen>(TitleKey);
        if (panel == null || panel.started || panel.start == null) return true;
        __result = panel.start;
        return false;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(NMainMenu), "RefreshButtons")]
    private static void Changed(NMainMenu __instance) => __instance.GetNodeOrNull<TitleScreen>(TitleKey)?.Sync();

    [HarmonyPostfix, HarmonyPatch(typeof(NMainMenu), "OnSubmenuStackChanged")]
    private static void Stack(NMainMenu __instance) => Changed(__instance);

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        HudArt.Put(this, new ColorRect { Color = Colors.White }, default).SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        sheet = HudArt.Put(this, new Control(), new(Vector2.Zero, Design));
        sheet.PivotOffset = Vector2.Zero;
        HudArt.Image(sheet, Art + "sakiko_title_cover_4k.png", new(Vector2.Zero, Design));
        controls = HudArt.Put(sheet, new Control(), new(Vector2.Zero, Design));
        HudArt.Image(controls, Art + "sts2_logo_static.png", new(145, 250, 650, 328), "5D465F");
        start = CreateEntry("TapToStart", new(210, 784, 520, 101),
            GD.Load<Texture2D>(Art + "tap_to_start.png"), GD.Load<Texture2D>(Art + "tap_to_start_active.png"));
        var atlas = GD.Load<Texture2D>(Art + "title_atlas.png");
        var hamburger = CreateEntry("Menu", new(40, 40, 148, 148),
            new AtlasTexture { Atlas = atlas, Region = new(0, 139, 101, 101) },
            new AtlasTexture { Atlas = atlas, Region = new(0, 364, 148, 148) }, 23.5f);
        start.FocusNeighborLeft = start.FocusNeighborTop = hamburger.GetPath();
        hamburger.FocusNeighborRight = hamburger.FocusNeighborBottom = start.GetPath();
        if (menu.GetNodeOrNull<Label>("ModdedWarning") is { } warning)
        {
            warning.AddThemeColorOverride("font_outline_color", new Color("362e43"));
            warning.AddThemeConstantOverride("outline_size", 2);
        }
        site = list.GetNodeOrNull<NMainMenuTextButton>("SakiWebsite");
        foreach (var entry in list.GetChildren().OfType<NMainMenuTextButton>())
        {
            if (entry.label == null) continue;
            entry.label.AddThemeColorOverride("font_color", new Color("65516f"));
            entry.label.AddThemeColorOverride("font_outline_color", Colors.White);
            entry.label.AddThemeConstantOverride("outline_size", 2);
        }
        Resized += Fit;
        Fit();
        ActiveScreenContext.Instance.Updated += Sync;
        Sync();
    }

    private void Fit()
    {
        float scale = Math.Max(.1f, Math.Min(Size.X / Design.X, Size.Y / Design.Y));
        sheet.Scale = Vector2.One * scale;
        sheet.Position = (Size - Design * scale) / 2;
    }

    private Button CreateEntry(string id, Rect2 target, Texture2D idle, Texture2D hot, float inset = 0)
    {
        var button = new Button
        {
            Flat = true, Name = id, Position = target.Position, Size = target.Size,
            FocusMode = FocusModeEnum.All, MouseDefaultCursorShape = CursorShape.PointingHand
        };
        foreach (string mode in new[] { "normal", "hover", "pressed", "focus", "hover_pressed" })
            button.AddThemeStyleboxOverride(mode, new StyleBoxEmpty());
        controls.AddChild(button);
        var image = HudArt.Put(button, new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize }, default);
        bool over = false;
        void Refresh()
        {
            bool on = over || button.HasFocus();
            image.Texture = on ? hot : idle;
            image.Position = Vector2.One * (on ? 0 : inset);
            image.Size = button.Size - image.Position * 2;
        }
        button.MouseEntered += () => { over = true; Refresh(); };
        button.MouseExited += () => { over = false; Refresh(); };
        button.FocusEntered += Refresh;
        button.FocusExited += Refresh;
        button.Pressed += Open;
        Refresh();
        return button;
    }

    private void Open()
    {
        if (started || !ActiveScreenContext.Instance.IsCurrent(menu)) return;
        started = true;
        Sync();
        menu.DefaultFocusedControl?.GrabFocus();
    }

    public override void _Input(InputEvent e)
    {
        if (started || !IsVisibleInTree() || e is not InputEventKey { Keycode: Key.Z, Pressed: true, Echo: false } ||
            NDevConsole.Instance?.Visible == true || !ActiveScreenContext.Instance.IsCurrent(menu) ||
            GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit ||
            GetTree().Root.GetChildren().OfType<Window>().Any(w => w.Visible && w.Exclusive)) return;
        GetViewport().SetInputAsHandled();
        Open();
    }

    private void Sync()
    {
        if (refreshing || controls == null || !IsInsideTree()) return;
        refreshing = true;
        try
        {
            bool current = ActiveScreenContext.Instance.IsCurrent(menu);
            bool main = !menu.SubmenuStack.SubmenusOpen;
            controls.Visible = !started && current && main;
            list.Visible = main && started;
            foreach (var path in new[] { "ButtonReticleLeft", "ButtonReticleRight", "ChangeProfileButton", "HbrBulletin" })
                if (menu.GetNodeOrNull<Control>(path) is { } child) child.Visible = list.Visible;
            menu.GetNodeOrNull<NButton>("ChangeProfileButton")?.SetEnabled(started && current);
            if (menu.GetNodeOrNull<NButton>("PatchNotesButton") is { } patch)
            {
                patch.Visible = main;
                patch.SetEnabled(current);
            }
            if (site?.label != null)
            {
                site.label.Text = "HBRGO网站";
                site.SetEnabled(current && list.Visible);
            }
            if (!started) menu.ContinueRunInfo?.AnimHide();
        }
        finally { refreshing = false; }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged && start != null) Sync();
    }

    public override void _ExitTree() => ActiveScreenContext.Instance.Updated -= Sync;
}
