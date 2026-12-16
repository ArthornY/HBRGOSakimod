using Godot;
using HBRGOSakiMod.Fate;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.Fonts;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Rooms;
using static HBRGOSakiMod.Runtime.ManualStyle;
using static HBRGOSakiMod.Runtime.ManualArt;

namespace HBRGOSakiMod.Runtime;

internal enum ManualPage { Senses, Equipment, Workshop, Fragments, Merchant, Rolls, Home, Glossary, Cannons }

/// <summary>Opened from the relic, combat HUD or merchant rug. Edits belong
/// to this overlay. Closing the overlay never spends unconfirmed points.</summary>
public partial class ManualOverlay : Control, IOverlayScreen, IScreenContext
{
    private const int PageSize = 12;
    private static readonly string[] Names = ["领袖魅力", "才能", "温柔", "精神力", "单纯", "疯狂"];
    private static readonly string[] Tabs = ["六感", "装备", "商店", "命运骰子", "碎片商店", "掷骰记录", "手册", "词条全解", "浮游炮"];
    private Player owner = null!;
    private ElectronicSoldierManual31O manual = null!;
    private ManualPage page;
    private Allocation draft;
    private Control rig = null!, canvas = null!, surface = null!;
    private NinePatchRect flash = null!;
    private Label info = null!;
    private Tween? transition, illumination;
    private int? submittedRevision;
    private readonly Stack<ManualPage> pages = new();
    private Control? defaultFocus;
    private ScrollContainer scroll = null!;
    private VBoxContainer body = null!;
    private Control close = null!;
    private double wait;
    private int historyPage;
    private System.Action? afterClose;
    private string notice = "";
    private bool merchantAvailable => owner.RunState.CurrentRoom is MerchantRoom;
    private bool CanEdit => ManualActions.Writable(owner) && !ManualActions.Waiting(owner);
    private bool InFight => CombatManager.Instance?.IsInProgress == true;
    private RollHistory? History => owner.GetRelic<SoulOfAnchor>()?.History;
    private (int, int, int, int, int, bool, bool, bool, string, Levels, int) stamp;
    public NetScreenType ScreenType => NetScreenType.Room;
    public bool UseSharedBackstop => false;
    public Control DefaultFocusedControl => defaultFocus ?? close ?? this;

    internal static bool ShowFor(Player player, ManualPage page, System.Action? onClose = null)
    {
        if (NOverlayStack.Instance is not { } stack || ManualActions.Find(player) is not { } manual)
            return false;
        // The proceed prompt skips the phone home screen and resumes after allocation.
        if (page == ManualPage.Senses && onClose == null) page = ManualPage.Home;
        if (stack.Peek() is ManualOverlay shown)
        {
            if (shown.owner != player) return false;
            shown.afterClose += onClose;
            shown.SelectPage(page);
        }
        else
        {
            stack.Push(new ManualOverlay
            {
                Name = "HbrManual", owner = player, manual = manual, page = page,
                draft = new(manual.SixSenseAllocationRevision), afterClose = onClose
            });
        }
        return true;
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        BuildPhone();
        Resized += Arrange;
        Arrange();
        Render();
        rig.CreateTween().TweenProperty(rig,"position",rig.Position,.25)
            .From(rig.Position + new Vector2(0,70)).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        Flash();
    }

    private void Arrange()
    {
        float scale = Math.Clamp(Math.Min(Size.X / 1920, (Size.Y - 92) / 1062), .25f, 1);
        rig.Scale = Vector2.One * scale;
        rig.Position = new((Size.X - 1920 * scale)/2,92 + 6 * scale + Math.Max(0,(Size.Y - 92 - 1062 * scale)/2));
    }

    public void AfterOverlayOpened() { }
    public void AfterOverlayClosed()
    {
        if (afterClose is { } callback)
        {
            afterClose = null;
            Callable.From(callback).CallDeferred();
        }
        QueueFree();
    }
    public void AfterOverlayHidden() => Visible = false;
    public void AfterOverlayShown()
    {
        Visible = true;
        if (IsNodeReady()) Render();
    }
    private void Close()
    {
        if (NOverlayStack.Instance?.Peek() == this) NOverlayStack.Instance.Remove(this);
    }

    public override void _Input(InputEvent input)
    {
        if (!IsVisibleInTree() || NOverlayStack.Instance?.Peek() != this) return;
        if (page == ManualPage.Glossary && input is InputEventKey { Pressed:true, CtrlPressed:true, Keycode:Key.F })
        {
            search.GrabFocus();
            search.SelectAll();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (!input.IsActionPressed("ui_cancel") && input is not InputEventKey
            { Pressed: true, Echo: false, Keycode: Key.Escape }) return;
        GetViewport().SetInputAsHandled();
        if (page == ManualPage.Home)
        {
            if (!ManualActions.Waiting(owner)) Close();
        }
        else Back();
    }

    private (int, int, int, int, int, bool, bool, bool, string, Levels, int) ReadStamp() =>
        (manual.SixSensePoints, manual.SixSenseAllocationRevision, manual.MemoryGardenUpgradePoints,
        owner.Gold, History?.Entries.Count ?? 0, InFight, CanEdit, RewardCatalog.HideRoll(owner),
        manual.HbrFateDiceData, manual.Senses.Levels, manual.Inventory.Revision);

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        HoldPoint(delta);
        if ((buying != null || sellConfirmation > 0) && (tradeSeconds -= delta) <= 0)
        {
            buying = null;
            sellConfirmation = 0;
            Render();
        }
        if (confirming != null && (confirmTime -= delta) <= 0)
        {
            confirming = null;
            Render();
        }
        if ((wait -= delta) > 0) return;
        wait = .18;
        if (ManualActions.Find(owner) != manual) { Close(); return; }
        if (submittedRevision is { } revision && !ManualActions.Waiting(owner))
        {
            submittedRevision = null;
            if (manual.SixSenseAllocationRevision > revision) { Close(); return; }
        }
        if (stamp != ReadStamp() || page == ManualPage.Merchant && !merchantAvailable)
        {
            notice = "";
            Render();
        }
    }

    private void Back()
    {
        if (page == ManualPage.Equipment && picking)
        {
            picking = false;
            Render();
            return;
        }
        SelectPage(pages.TryPop(out var last) ? last : ManualPage.Home,false);
    }

    private void SelectPage(ManualPage next, bool remember = true)
    {
        if (remember && page != ManualPage.Home && page != next) pages.Push(page);
        if (next == ManualPage.Home) pages.Clear();
        page = next;
        repeating = 0;
        confirming = null;
        historyPage = 0;
        picking = false;
        sellConfirmation = 0;
        buying = null;
        notice = "";
        Render(true);
        defaultFocus?.GrabFocus();
        Flash();
    }

    private void Render(bool changing = false)
    {
        var focus = GetViewport().GuiGetFocusOwner();
        string? previous = !changing && focus != null && IsAncestorOf(focus) ? focus.Name.ToString() : null;
        int offset = !changing && GodotObject.IsInstanceValid(scroll) && scroll.IsInsideTree() ? scroll.ScrollVertical : 0;
        stamp = ReadStamp();
        draft = draft.Sync(manual.Senses);
        if (page == ManualPage.Merchant && !merchantAvailable) page = ManualPage.Fragments;
        defaultFocus = null;
        refreshExit(close.HasFocus() || close.GetGlobalRect().HasPoint(GetGlobalMousePosition()));
        Clear(canvas);
        var layer = Layer(canvas,0,0,1920,1080);
        if (page == ManualPage.Home) DrawHome(layer);
        else
        {
            Header(layer);
            surface = Layer(layer,540,128,836,912);
            switch (page)
            {
                case ManualPage.Senses: DrawSenses(); break;
                case ManualPage.Glossary: DrawGlossary(); break;
                case ManualPage.Cannons: DrawCannons(); break;
                case ManualPage.Fragments: DrawFragments(); break;
                case ManualPage.Equipment: DrawEquipment(); break;
                case ManualPage.Workshop: DrawWorkshop(); break;
                default:
                    StartList();
                    switch (page)
                    {
                        case ManualPage.Merchant: DrawStock(); break;
                        case ManualPage.Rolls: DrawHistory(); break;
                    }
                    Skin(body);
                    break;
            }
            if (offset > 0 && GodotObject.IsInstanceValid(scroll) && scroll.IsInsideTree())
                scroll.SetDeferred(ScrollContainer.PropertyName.ScrollVertical,offset);
            string message = !ManualActions.Writable(owner) ? "只读模式" :
                ManualActions.Waiting(owner) ? "正在同步…" : notice;
            if (message.Length > 0)
            {
                var toast = Plate(layer,570,2,776,32,Sheet,16);
                Caption(toast,message,18,Ice,0,0,776,32);
                if (notice.Length > 0) toast.CreateTween().TweenProperty(toast,"modulate:a",0,.3).SetDelay(2);
            }
        }
        if (changing)
        {
            transition?.Kill();
            transition = layer.CreateTween().SetParallel();
            transition.TweenProperty(layer,"modulate:a",1,.2).From(0);
            if (page == ManualPage.Home)
            {
                layer.PivotOffset = layer.Size / 2;
                transition.TweenProperty(layer,"scale",Vector2.One,.22).From(Vector2.One * .97f);
            }
            else transition.TweenProperty(layer,"position:x",0,.22).From(40).SetTrans(Tween.TransitionType.Quad);
        }
        if (previous != null && !previous.StartsWith('@') &&
            FindChild(previous,recursive:true,owned:false) is Control { FocusMode: not FocusModeEnum.None } restored &&
            restored is not BaseButton { Disabled:true })
            restored.GrabFocus();
    }

    private void StartList(float top = 0)
    {
        scroll = Scroller(surface,0,top,836,906-top);
        body = Column(scroll,10);
        body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
    }

    private void Send(FateRequest message)
    {
        notice = ManualActions.Change(owner, message) ? "已提交碎片操作。" : "操作未生效，请检查当前房间、余额和槽位。";
        Render();
    }

    private void DrawStock()
    {
        if (HostSession.CurrentRoom(owner) is not { } room) return;
        Text(body, $"现有金币    {owner.Gold}", 24, Gold);
        var stock = room.Stock(manual.Fate);
        if (stock.IsEmpty) Text(body, "没有可出售的命运碎片。", 20, Muted);
        foreach (var offer in stock)
            Item(offer.Id, offer.Sold ? "已售出" : confirming == offer.Id ? "确认购买" : $"购买   {offer.Price} 金币",
                () =>
                {
                    if (confirming == offer.Id)
                    {
                        confirming = null;
                        Send(new(FateOperation.Buy,offer.Id,ShopKey:room.Identifier));
                    }
                    else
                    {
                        confirming = offer.Id;
                        confirmTime = 3;
                        Render();
                    }
                },
                offer.Sold || !CanEdit || InFight || owner.Gold < offer.Price);
        Text(body, "购买后优先装入空槽。已装备和背包中的碎片不会再次出售。", 18, Muted);
    }

    private void Item(Fragment id, string button, System.Action command, bool disabled)
    {
        var entry = id.Info();
        var line = Row(Panel(body, Surface, 14));
        ManualFragmentArt.Token(line,64,id);
        var details = Column(line, 6);
        details.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        Text(details, $"{entry.Name}    ·    {entry.Badge.Label}", 22, new Color(entry.Badge.Color));
        Text(details, entry.Effect, 18, White, wrap: true);
        ActionButton(line, button, command, disabled).Name = "Fragment" + id;
    }

    private void DrawHistory()
    {
        if (RewardCatalog.HideRoll(owner)) { Text(body, "失忆期间无法查看掷骰记录。", 22, Muted); return; }
        if (History?.Entries is not { Count: > 0 } entries)
        {
            Text(body, "本场战斗尚无掷骰记录。", 22, Muted);
            return;
        }
        int pages = (entries.Count + PageSize - 1) / PageSize;
        historyPage = Math.Clamp(historyPage, 0, pages - 1);
        var pager = Row(body);
        Text(pager, $"共 {entries.Count} 次掷骰    ·    第 {historyPage + 1} / {pages} 页", 21, Cyan, true);
        void Go(int offset) { historyPage += offset; scroll.ScrollVertical = 0; Render(); }
        ActionButton(pager, "上一页", () => Go(-1), historyPage == 0).Name = "Previous";
        ActionButton(pager, "下一页", () => Go(1), historyPage >= pages - 1).Name = "Next";
        int first = entries.Count - 1 - historyPage * PageSize;
        for (int i = first; i >= 0 && i > first - PageSize; i--)
        {
            var (source, roll) = entries[i];
            var label = LocString.GetIfExists("cards", source + ".title")?.GetFormattedText() ?? source;
            var panel = Column(Panel(body, Surface, 12), 4);
            var head = Row(panel);
            Text(head, $"{i + 1}    {label}", 21, White, true);
            var die = roll.Best;
            string rank = die.Grade switch
            {
                RollGrade.First => "一档", RollGrade.Second => "二档", RollGrade.Third => "三档",
                RollGrade.Critical => "大成功", _ => "未达标"
            };
            Text(head, $"{die.Raw}  →  {die.Score}    {rank}", 22, die.Critical ? Gold : Cyan);
            string dice = string.Join("  ·  ", roll.Pool.Select((d, j) => j == roll.Winner ? $"【{d.Raw}】" : $"{d.Raw}"));
            Text(panel, $"原始出目    {dice}       大成功门槛    {roll.Threshold}", 18, Muted, wrap: true);
            if (roll.Modifiers.Count > 0)
                Text(panel, string.Join("    ", roll.Modifiers.Select(m => $"{m.Source} {m.Amount:+0;-0;0}" +
                    (m.Type == ModifierType.Percent ? "%" : ""))), 18, Muted, wrap: true);
        }
    }
}

internal static class ManualStyle
{
    internal static readonly Color Navy = new("111E36"), Surface = new("1B3150"), Cyan = new("76E8EE"),
        Gold = new("FFD076"), White = new("F1F6FF"), Muted = new("B2C6E2");

    internal static StyleBoxFlat Box(Color fill, int padding = 0)
    {
        var box = new StyleBoxFlat { BgColor = fill };
        box.SetCornerRadiusAll(10);
        box.SetContentMarginAll(padding);
        return box;
    }

    internal static PanelContainer Panel(Control parent, Color fill, int margin)
    {
        var result = new PanelContainer();
        result.AddThemeStyleboxOverride("panel", Box(fill, margin));
        parent.AddChild(result);
        return result;
    }

    internal static HBoxContainer Row(Control parent)
    {
        var line = new HBoxContainer();
        line.AddThemeConstantOverride("separation", 16);
        parent.AddChild(line);
        return line;
    }

    internal static VBoxContainer Column(Control parent, int gap)
    {
        var group = new VBoxContainer();
        group.AddThemeConstantOverride("separation", gap);
        parent.AddChild(group);
        return group;
    }

    private static void Font(Control target, int size)
    {
        if (FontManager.GetSubstituteFont(LocManager.Instance.Language, FontType.Regular) is { } font)
            target.AddThemeFontOverride("font", font);
        target.AddThemeFontSizeOverride("font_size", size);
    }

    internal static Label Text(Control parent, string words, int size, Color color,
        bool expand = false, bool wrap = false)
    {
        var label = new Label { Text = words, MouseFilter = Control.MouseFilterEnum.Ignore };
        if (expand) label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        if (wrap) label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Font(label, size);
        label.AddThemeColorOverride("font_color", color);
        parent.AddChild(label);
        return label;
    }

    internal static Button ActionButton(Control parent, string caption, System.Action action,
        bool disabled = false, bool active = false)
    {
        var button = new Button
        {
            Text = caption, Disabled = disabled, FocusMode = Control.FocusModeEnum.All,
            MouseDefaultCursorShape = disabled ? Control.CursorShape.Arrow : Control.CursorShape.PointingHand,
            CustomMinimumSize = new(52, 46), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        Font(button, 20);
        button.AddThemeColorOverride("font_color", active ? Navy : White);
        button.AddThemeColorOverride("font_hover_color", Navy);
        button.AddThemeColorOverride("font_pressed_color", Navy);
        button.AddThemeColorOverride("font_disabled_color", new Color("91A5BD"));
        button.AddThemeStyleboxOverride("normal", Box(active ? Cyan : new Color("29476A"), 10));
        button.AddThemeStyleboxOverride("pressed", Box(Gold, 10));
        button.AddThemeStyleboxOverride("hover", Box(new Color("A4F0F5"), 10));
        button.AddThemeStyleboxOverride("disabled", Box(new Color("203551"), 10));
        button.Pressed += action;
        parent.AddChild(button);
        return button;
    }

    internal static void Clear(Control container)
    {
        foreach (var child in container.GetChildren())
        {
            container.RemoveChild(child);
            child.QueueFree();
        }
    }
}
