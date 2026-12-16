using Godot;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.Fonts;

namespace HBRGOSakiMod.Runtime;

/// <summary>Local theme and placement in the phone's 1920×1080 design coordinates.</summary>
internal static class ManualArt
{
    internal const string Phone = "res://images/ui/hbr_manual_phone/";
    internal const string Equipment = "res://images/ui/hbr_equipment/";
    internal const string Dice = "res://images/ui/hbr_fate_dice/";
    internal static readonly Color Ice = new("c9f8fa"), Aqua = new("84e9f0"), Pink = new("f43aa8"),
        Quiet = new("9fc3c8"), Ink = new("07101c"), Sheet = new("0b2131d8"), Paper = new("e3f3f5");

    private static Font? font;
    internal static Font Face
    {
        get
        {
            if (GodotObject.IsInstanceValid(font)) return font!;
            var fallback = FontManager.GetSubstituteFont(LocManager.Instance.Language, FontType.Regular)
                ?? GD.Load<Font>("res://themes/kreon_bold_glyph_space_one.tres");
            var primary = GD.Load<FontFile>(Phone + "font/hbr_manual_ui.otf");
            if (primary != null && fallback != null) primary.Fallbacks = [fallback];
            return font = primary ?? fallback!;
        }
    }

    internal static Texture2D Load(string key) =>
        GD.Load<Texture2D>(key.StartsWith("res://", StringComparison.Ordinal) ? key : Phone + key + ".png");

    internal static T Place<T>(Control parent, T child, float x, float y, float width, float height) where T : Control
    {
        child.Position = new(x,y);
        child.Size = new(width,height);
        parent.AddChild(child);
        return child;
    }

    internal static Control Layer(Control parent, float x, float y, float width, float height, bool clip = false) =>
        Place(parent,new Control { MouseFilter = Control.MouseFilterEnum.Ignore, ClipContents = clip },x,y,width,height);

    internal static TextureRect Art(Control parent, string key, float x, float y, float w, float h, float alpha = 1) =>
        Place(parent,new TextureRect
        {
            Texture = Load(key), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            MouseFilter = Control.MouseFilterEnum.Ignore, TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            Modulate = new Color(1,1,1,alpha)
        },x,y,w,h);

    internal static NinePatchRect Patch(Control parent, string key, float x, float y, float w, float h, int cap) =>
        Place(parent,new NinePatchRect
        {
            Texture = Load(key), MouseFilter = Control.MouseFilterEnum.Ignore, PatchMarginTop = cap,
            PatchMarginBottom = cap, PatchMarginLeft = cap, PatchMarginRight = cap
        },x,y,w,h);

    internal static StyleBoxFlat Shape(Color color, int radius, Color? edge = null, int line = 1)
    {
        var shape = new StyleBoxFlat { BgColor = color };
        shape.SetCornerRadiusAll(radius);
        shape.CornerDetail = 24;
        if (edge is { } border) { shape.BorderColor = border; shape.SetBorderWidthAll(line); }
        return shape;
    }

    internal static Panel Plate(Control parent, float x, float y, float w, float h, Color fill, int radius = 12,
        Color? edge = null, int line = 1)
    {
        var panel = Place(parent,new Panel { MouseFilter = Control.MouseFilterEnum.Ignore },x,y,w,h);
        panel.AddThemeStyleboxOverride("panel", Shape(fill,radius,edge,line));
        return panel;
    }

    internal static Label Caption(Control parent,string text,int size,Color color,float x,float y,float w,float h,
        HorizontalAlignment align = HorizontalAlignment.Center, bool outline = false)
    {
        var label = Place(parent,new Label
        {
            Text = text, MouseFilter = Control.MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = align, ClipText = true
        },x,y,w,h);
        label.AddThemeFontOverride("font",Face);
        label.AddThemeFontSizeOverride("font_size",size);
        label.AddThemeColorOverride("font_color",color);
        if (outline)
        {
            label.AddThemeConstantOverride("outline_size",5);
            label.AddThemeColorOverride("font_outline_color",Ink);
        }
        return label;
    }

    internal static Button Target(Control parent,string name,float x,float y,float w,float h,Action action,
        bool disabled = false,int radius = 12)
    {
        var button = Place(parent,new Button
        {
            Name = name, Disabled = disabled, FocusMode = Control.FocusModeEnum.All,
            MouseDefaultCursorShape = disabled ? Control.CursorShape.Arrow : Control.CursorShape.PointingHand
        },x,y,w,h);
        foreach (string key in new[] { "normal","hover","pressed","disabled","hover_pressed" })
            button.AddThemeStyleboxOverride(key,new StyleBoxEmpty());
        button.AddThemeStyleboxOverride("focus",Shape(Colors.Transparent,radius,Ice,2));
        button.Pressed += action;
        return button;
    }

    internal static void Highlight(Button button, Action<bool> update)
    {
        if (button.Disabled) return;
        void Change() => update(button.IsHovered() || button.HasFocus());
        button.MouseEntered += Change;
        button.MouseExited += Change;
        button.FocusEntered += Change;
        button.FocusExited += Change;
    }

    internal static ScrollContainer Scroller(Control parent,float x,float y,float w,float h)
    {
        var scroll = Place(parent,new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true
        },x,y,w,h);
        var bar = scroll.GetVScrollBar();
        bar.AddThemeStyleboxOverride("scroll", Shape(new("31556974"),4));
        foreach (string state in new[] { "grabber","grabber_highlight","grabber_pressed" })
            bar.AddThemeStyleboxOverride(state,Shape(state == "grabber" ? Quiet : Ice,4));
        return scroll;
    }

    internal static void Skin(Control node)
    {
        if (node is Button or Label or LineEdit) node.AddThemeFontOverride("font",Face);
        if (node is PanelContainer panel)
        {
            var style = Shape(Sheet,14,new("6eb1bc65"));
            style.SetContentMarginAll(12);
            panel.AddThemeStyleboxOverride("panel",style);
        }
        if (node is Button { Text.Length: > 0 } button)
        {
            bool active = button.GetThemeColor("font_color") == ManualStyle.Navy;
            button.AddThemeStyleboxOverride("normal",Shape(active ? Aqua : new("295464e8"),18,new("77bcbc")));
            button.AddThemeStyleboxOverride("hover",Shape(Ice,18));
            button.AddThemeStyleboxOverride("pressed",Shape(Aqua,18));
            button.AddThemeStyleboxOverride("disabled",Shape(new("233742cc"),18));
            button.CustomMinimumSize = new(Math.Max(button.CustomMinimumSize.X,
                Face.GetStringSize(button.Text,fontSize:20).X+24),46);
        }
        foreach (var child in node.GetChildren().OfType<Control>()) Skin(child);
    }
}
