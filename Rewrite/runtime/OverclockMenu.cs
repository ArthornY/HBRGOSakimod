using Godot;
using HBRGOSakiMod.Overdrive;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using static HBRGOSakiMod.Runtime.BattleArt;

namespace HBRGOSakiMod.Runtime;

public sealed partial class OverclockMenu : BattleOverlay
{
    private const string Folder = "overclock/menu/";
    private const string Fonts = Folder + "font/hbr_ui_menu";
    private const string Controls = "1 / 2 / 3  选择等级     I  超频详情     Esc / 右键  取消";
    private readonly string[] colors = ["F49DE8", "9AF4F6", "FFF3A1"];
    private readonly Action<bool>[] levels = new Action<bool>[3];
    private Control options = null!, info = null!;
    private Button cancel = null!, details = null!, dismiss = null!;
    private Label charge = null!, prompt = null!;
    private BattleBudget budget = null!;
    private ShaderMaterial grey = null!;
    private FontFile light = null!, muted = null!;
    protected override Vector2 Design => new(1820, 1024);
    protected override string Shade => "28212E8B";
    protected override bool Upscale => true;
    public override Control DefaultFocusedControl => cancel ?? (Control)this;

    private Player source = null!;
    internal static void Open(Player player, Player owner) =>
        NOverlayStack.Instance?.Push(new OverclockMenu { Viewer = player, source = owner });

    private void Choose(int n)
    {
        if (info.Visible || !DriveHost.CanStart(source, n)) return;
        Close();
        BattleControls.RequestDrive(Viewer, source, n);
    }

    private void Toggle()
    {
        info.Visible = !info.Visible;
        options.Modulate = info.Visible ? new Color(.5f, .5f, .5f) : Colors.White;
        details.Disabled = cancel.Disabled = info.Visible;
        prompt.Text = info.Visible ? "Esc / 右键  关闭详情" : Controls;
        Refresh();
        (info.Visible ? dismiss : cancel).GrabFocus();
    }

    protected override void Back()
    {
        if (info.Visible) Toggle();
        else Close();
    }

    protected override bool KeyPress(Key key)
    {
        if (key == Key.I) Toggle();
        else if (key is >= Key.Key1 and <= Key.Key3) Choose((int)key - (int)Key.Key1 + 1);
        else return false;
        return true;
    }

    protected override void Refresh()
    {
        if (BattleControls.ClockOwner(Viewer) != source || source.GetRelic<Overclock>() is not { } relic) { Close(); return; }
        int quota = relic.Budget.Remaining;
        budget.Show(quota);
        charge.Text = $"OD  {relic.Drive.Charge:0.##} / {3 * relic.Drive.Unit}    全队OD额度 {quota} / 9 级";
        for (int i = 0; i < 3; i++) levels[i](DriveHost.CanStart(source, i + 1));
    }

    private static NinePatchRect Patch(Control parent, string key, float x, float y, float w, float h, int side, int top = 0)
        => Add(parent, new NinePatchRect { Texture = Image(Folder + key), PatchMarginLeft = side, PatchMarginRight = side,
            PatchMarginTop = top, PatchMarginBottom = top }, x, y, w, h);

    private static Button Hit(Control parent, float x, float y, float w, float h, Action pressed)
    {
        var button = Add(parent, new Button { FocusMode = FocusModeEnum.All, MouseDefaultCursorShape = CursorShape.PointingHand }, x, y, w, h);
        button.MouseFilter = MouseFilterEnum.Stop;
        foreach (string state in new[] { "normal", "pressed", "focus", "disabled", "hover" })
            button.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
        button.Pressed += pressed;
        return button;
    }

    private static void Track(Button button, Action<bool, bool> repaint)
    {
        void Paint() => repaint(button.IsHovered() || button.HasFocus(), button.IsPressed());
        button.MouseEntered += Paint;
        button.MouseExited += Paint;
        button.FocusEntered += Paint;
        button.FocusExited += Paint;
        button.ButtonDown += Paint;
        button.ButtonUp += Paint;
    }

    private Label Caption(Control parent, string text, float x, float y, float w, float h, int size,
        string tint = "ffffff", Font? font = null, HorizontalAlignment align = HorizontalAlignment.Center)
    {
        var face = font ?? light;
        if (text.Any(ch => ch != '\n' && !face.HasChar(ch))) face = null;
        return Print(parent, text, x, y, w, h, size, tint, align, 0, face);
    }

    protected override void Build()
    {
        light = Bitmap(Fonts);
        muted = Bitmap(Fonts + "_gray");
        grey = Grey();
        Picture(Canvas, Folder + "GradationLine", 0, 486, 1820, 52);
        Picture(Canvas, Folder + "EnergySequenceColor_0", 0, 492, 1820, 40);
        foreach (bool right in new[] { false, true })
        {
            var path = Folder + (right ? "PartsoverdriveBgRight" : "PartsoverdriveBgLeft");
            float x = right ? 1084.5f : 38.63f;
            Picture(Canvas, path, x, 409.91f, 676, 92).FlipV = true;
            Picture(Canvas, path, x, 520.68f, 676, 92);
        }
        options = Add(Canvas, new Control(), 0, 0, Design.X, Design.Y);
        for (int n = 1; n <= 3; n++) Level(n);
        CancelButton();
        details = Hit(options, 1706, 250.5f, 80, 80, Toggle);
        var icon = Picture(details, Folder + "BtnInformationSmallDefault", 0, 0, 80, 80);
        Track(details, (over, down) => icon.Scale = Vector2.One * (down ? .95f : over ? 1.1f : 1));
        budget = new(options, 790.3f, 790);
        charge = Caption(options, "OD  全队OD额度 级", 460, 750, 900, 36, 26, "E4C8ED");
        prompt = Caption(Canvas, Controls, 890, 976, 900, 36, 21, "DDAAE1", muted, HorizontalAlignment.Right);
        Information();
    }

    private void Level(int n)
    {
        int i = n - 1;
        var button = Hit(options, 264 + 480 * i, 346, 332, 332, () => Choose(n));
        var path = Folder + "ButtonOverdrive" + n;
        var face = Picture(button, path + "Default", -12, -12, 356, 356);
        var normal = face.Texture;
        var hover = Image(path + "Active");
        var number = Picture(button, Folder + "NumberOverdrive" + n, 124, 121, 84, 90);
        var ring = Folder + "PartsOverdriveCircleLv" + n;
        var bottom = Picture(button, ring, 23.35f, 181.5f, 280, 128);
        var top = Picture(button, ring, 28.65f, 22.5f, 280, 128);
        top.Rotation = Mathf.Pi;
        var lit = bottom.Texture;
        var dark = Image(Folder + "PartsOverdriveCircleDisable");
        for (int k = 0; k < n; k++)
            Picture(button, Folder + "IconOverDriveToken", 148 + (k - i * .5f) * 37, -14.48f, 36, 36);
        Caption(button, n.ToString(), 136, 336, 60, 48, 27, colors[i]);
        Track(button, (over, down) => face.Texture = !button.Disabled && (over || down) ? hover : normal);
        levels[i] = available =>
        {
            button.Disabled = !available || info.Visible;
            face.Material = number.Material = available ? null : grey;
            if (button.Disabled) face.Texture = normal;
            bottom.Texture = top.Texture = available ? lit : dark;
            bottom.Modulate = top.Modulate = available ? Colors.White : new Color("d4d4d4");
        };
    }

    private void CancelButton()
    {
        cancel = Hit(options, 708, 844, 404, 114, Close);
        var background = Patch(cancel, "BtnDefL2Normal", 0, 0, 404, 114, 60);
        var deco = new Color("817773");
        Picture(cancel, Folder + "BtnDefDecoCenter", 142.5f, 9, 119, 96).Modulate = deco;
        Picture(cancel, Folder + "BtnDefDecoSide", 29, 24.5f, 130, 65).Modulate = deco;
        var right = Picture(cancel, Folder + "BtnDefDecoSide", 245, 24.5f, 130, 65);
        right.Modulate = deco;
        right.FlipH = true;
        Caption(cancel, "取消", 0, 0, 404, 114, 50, font: muted);
        var normal = background.Texture;
        var down = Image(Folder + "BtnDefL2Active");
        var focus = Image(Folder + "BtnDefL2Focused");
        Track(cancel, (over, pressed) =>
        {
            bool hot = over || pressed;
            background.Texture = pressed ? down : hot ? focus : normal;
            background.Position = hot ? new(-16, -16) : Vector2.Zero;
            background.PatchMarginLeft = background.PatchMarginRight = hot ? 72 : 60;
            background.PatchMarginTop = background.PatchMarginBottom = hot ? 66 : 0;
            background.Size = cancel.Size - background.Position * 2;
        });
        foreach (bool mirror in new[] { false, true })
        {
            var trim = Patch(options, "cancelParts", mirror ? 1569.9f : 250.1f, 877, 412.8f, 48, 199);
            trim.PatchMarginRight = 60;
            if (mirror) trim.Scale = new(-1, 1);
        }
    }

    private void Information()
    {
        info = Add(Canvas, new Control { Visible = false }, 0, 0, 1820, 1024);
        info.MouseFilter = MouseFilterEnum.Stop;
        Add(info, new ColorRect { Color = new Color("3E32484D") }, 0, 0, 1820, 1024);
        var window = Add(info, new Control(), 153, 190, 1514, 643.4f);
        var art = Add(window, new Control { ClipContents = true }, 0, 0, 1514, 643.4f);
        Picture(art, Folder + "WindowType2", 0, 0, 1514, 643.4f).Modulate = new("1D1626F2");
        void Trim(string path, float x, float y, float w, float h, float angle)
        {
            Control node = path == "WindowLine" ? Patch(art, path, x - w/2, y - h/2, w, h, 30) :
                Picture(art, Folder + path, x - w/2, y - h/2, w, h);
            node.PivotOffset = node.Size / 2;
            node.RotationDegrees = angle;
        }
        Trim("WindowEmblem", 123.8f, 287.5f, 336, 420, 0);
        Trim("WindowEmblem", 432, 167.7f, 336, 420, -120);
        Trim("WindowEmblem", 178, -35.3f, 336, 420, -240);
        Trim("WindowLine", 457.7f, 370.4f, 1042.364f, 56, -30);
        Trim("WindowLine", 1057, 272.9f, 1042.364f, 56, -210);
        Trim("WindowLines", 1474.9f, 517.1f, 512, 616, -30);
        Patch(window, "WindowLineType2", -21, -21, 1556, 680.4f, 53, 53);
        Caption(window, "INFORMATION", 300, 40, 914, 54, 32, "BE9898");
        dismiss = Hit(window, 1400, 0, 112, 112, Toggle);
        var x = Picture(dismiss, Folder + "btnCloseNormal", 0, 0, 112, 112);
        var normal = x.Texture;
        var focus = Image(Folder + "btnCloseActive");
        var pressed = Image(Folder + "btnCloseDisable");
        Track(dismiss, (over, down) => x.Texture = down ? pressed : over ? focus : normal);
        var table = Patch(window, "WindowBaseType1", 48, 141, 1418, 425, 17, 17);
        Patch(table, "box2", 26, 28, 1366, 44, 17, 17).SelfModulate = new("64546f");
        string[] header = ["效果", "即时额外回合", "伤害加成", "OD 回合能量", "OD 回合抽牌", "OD 消耗"];
        for (int r = 0; r < header.Length; r++)
        {
            float y = 28 + r * 64;
            Caption(table, header[r], 26, y, 380, 44, 27);
            if (r > 1) Add(table, new ColorRect { Color = new("776F7977") }, 26, y - 7, 1366, 2);
        }
        var icon = "res://images/packed/sprite_fonts/" + source.Character.CardPool.EnergyColorName + "_energy_icon";
        for (int n = 1; n <= 3; n++)
        {
            float left = 406 + (n - 1) * 322, w = n == 3 ? 342 : 322;
            var bonus = Meter.BonusFor(n);
            for (int r = 0; r < 6; r++) Add(table, new ColorRect { Color = new("BDB5BF77") }, left, 31 + 64 * r, 3, 38);
            Caption(table, "LEVEL" + n, left, 28, w, 44, 30, colors[n - 1], Bitmap(Fonts + "_level" + n));
            Caption(table, "1 回合", left, 92, w, 44, 28, "92E3EC");
            Caption(table, $"+{100 * (bonus.DamageFactor - 1):0}%", left, 156, w, 44, 28, "92E3EC");
            for (int i = 0; i < bonus.Energy; i++)
                Picture(table, icon, left + (w - bonus.Energy * 35) / 2 + i * 35, 224, 35, 35);
            Caption(table, $"{bonus.Draw} 张", left, 284, w, 44, 28, "92E3EC");
            Caption(table, $"-{n} 级", left, 348, w, 44, 28, "F79FA6");
        }
        Caption(window, "全队共享 OD 额度，上限 9 级，跨幕保留。每幕开始 +2 级，第一幕额外 +1 级。击败精英 +1 级，首领 +3 级。免费启动时不扣额度或计量。\n每点结算伤害积累 1 点计量，含格挡、DP 和 HP。打出攻击、技能、能力牌分别积累 2、5、10 点，均受获取倍率影响。\n启动时暂存手牌与能量，幻影与爪牙各行动一次。正面能力的持续时间暂停，触发照常消耗。结束后恢复原回合，战斗结束时计量清零。",
            60, 568, 1394, 72, 17, "D9CADC");
    }
}
