using System.Text.RegularExpressions;
using Godot;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.Fonts;

namespace HBRGOSakiMod.Runtime;

// Both menus are composed in a 1920 by 1080 artboard. The viewport itself
// still owns input and the full bleed background on ultrawide monitors.
internal static class GardenArt
{
    internal const string Root = "res://images/ui/hbr_phantom_roster/";
    internal static readonly Color Ink = new("1d2340"), Grey = new("5b6283"), Rose = new("d63d8f"),
        Glass = new("fffeffce"), Rim = new("c7b7e2ab"), Blush = new("ffd0e9"), Dusk = new("171029dc");
    internal static string Tr(string zh, string en) => LocManager.Instance.Language == "eng" ? en : zh;
    internal static Texture2D? Load(string art)
    {
        string path = art.StartsWith("res://", StringComparison.Ordinal) ? art : Root + art + ".png";
        return ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
    }
    internal static T At<T>(Node parent, T control, Rect2 bounds) where T:Control
    {
        control.Position = bounds.Position;
        control.Size = bounds.Size;
        if (control is not (BaseButton or ScrollContainer))
            control.MouseFilter = Control.MouseFilterEnum.Ignore;
        parent.AddChild(control);
        return control;
    }

    internal static Control Board(Control screen, Color shade)
    {
        screen.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        screen.MouseFilter = Control.MouseFilterEnum.Stop;
        var baseLayer = At(screen, new ColorRect { Color = shade }, default);
        baseLayer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Control root = At(screen, new Control(), new(0,0,1920,1080));
        void Fit()
        {
            float scale = Math.Max(.01f, Math.Min(screen.Size.X / root.Size.X, screen.Size.Y / root.Size.Y));
            root.Scale = Vector2.One * scale;
            root.Position = (screen.Size - root.Size * scale) / 2;
        }
        Fit();
        screen.Resized += Fit;
        return root;
    }

    internal static TextureRect Image(Node parent, string art, Rect2 bounds, float opacity = 1, bool fit = false) =>
        At(parent, new TextureRect
        {
            Texture = Load(art), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = fit ? TextureRect.StretchModeEnum.KeepAspectCentered : TextureRect.StretchModeEnum.Scale,
            Modulate = new(1,1,1,opacity), PivotOffset = bounds.Size / 2
        }, bounds);

    internal static StyleBoxFlat Fill(Color color, Color border, int radius = 18)
    {
        var box = new StyleBoxFlat { BgColor = color, BorderColor = border, AntiAliasing = true };
        box.SetBorderWidthAll(2);
        box.SetCornerRadiusAll(radius);
        return box;
    }

    internal static Panel Plate(Node parent, Rect2 bounds, Color color, Color border, int radius = 18)
    {
        var plate = At(parent, new Panel(), bounds);
        plate.AddThemeStyleboxOverride("panel", Fill(color,border,radius));
        return plate;
    }

    internal static Label Line(Node parent, string value, Rect2 bounds, int size, Color color,
        bool center = false, bool bold = false)
    {
        var label = At(parent, new Label
        {
            Text = value, VerticalAlignment = VerticalAlignment.Center, ClipText = true,
            HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        }, bounds);
        if (FontManager.GetSubstituteFont(LocManager.Instance.Language, bold ? FontType.Bold : FontType.Regular) is { } font)
            label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    internal static RichTextLabel Body(Node parent, string text, Rect2 bounds, int size, Color ink, bool scroll = false)
    {
        var label = At(parent,new RichTextLabel
        {
            BbcodeEnabled = true, ScrollActive = scroll, AutowrapMode = TextServer.AutowrapMode.WordSmart
        }, bounds);
        if (scroll) label.MouseFilter = Control.MouseFilterEnum.Stop;
        if (FontManager.GetSubstituteFont(LocManager.Instance.Language, FontType.Regular) is { } font)
            label.AddThemeFontOverride("normal_font", font);
        label.AddThemeFontSizeOverride("normal_font_size", size);
        label.AddThemeColorOverride("default_color", ink);
        label.AddThemeConstantOverride("line_separation", 4);
        bool dark = ink.V > .65f;
        label.Text = Regex.Replace(text, @"\[(\/?)(gold|blue|green|red|purple|gray|orange|pink|yellow|sine|shake)\]", m =>
        {
            if (m.Groups[2].Value is "sine" or "shake") return "";
            if (m.Groups[1].Value.Length != 0) return "[/color]";
            return m.Groups[2].Value switch
            {
                "blue" => dark ? "[color=#85e1ff]" : "[color=#2269b1]",
                "green" => dark ? "[color=#9ef1ca]" : "[color=#128564]",
                "gold" or "orange" or "yellow" => dark ? "[color=#ffd578]" : "[color=#996317]",
                _ => dark ? "[color=#ff96cb]" : "[color=#bf2877]"
            };
        }).Replace("[NL]", "\n").Replace("[img]", $"[img={size+4}x{size+4}]");
        return label;
    }

    internal static Button Hit(Node parent, Rect2 bounds, Action action)
    {
        var button = At(parent, new Button { Flat = true, MouseDefaultCursorShape = Control.CursorShape.PointingHand }, bounds);
        foreach (string key in new[] { "normal", "hover", "pressed", "disabled", "hover_pressed" })
            button.AddThemeStyleboxOverride(key, new StyleBoxEmpty());
        button.Pressed += action;
        return button;
    }

    internal static Button Keycap(Node parent, string text, Rect2 bounds, Action action,
        string family = "ButtonFirst", bool disabled = false)
    {
        var button = Hit(parent, bounds, action);
        button.Disabled = disabled;
        var face = Image(button, disabled ? "ButtonFirstDisable" : family + "Normal", new(Vector2.Zero, bounds.Size));
        var caption = Line(button,text,new(8,0,bounds.Size.X-16,bounds.Size.Y),28,Colors.White,true,true);
        caption.AddThemeConstantOverride("outline_size",4);
        caption.AddThemeColorOverride("font_outline_color",new Color("4d2342a8"));
        void Draw()
        {
            string state = button.IsPressed() ? "Active" : button.IsHovered() || button.HasFocus() ? "Focused" : "Normal";
            if (family == "ButtonFourthCircle" && state == "Focused") state = "Active";
            face.Texture = Load(button.Disabled ? "ButtonFirstDisable" : family + state);
        }
        button.MouseEntered += Draw;
        button.MouseExited += Draw;
        button.FocusEntered += Draw;
        button.FocusExited += Draw;
        button.ButtonDown += Draw;
        button.ButtonUp += Draw;
        return button;
    }

    internal static Button Back(Node parent, Action action)
    {
        var button = Hit(parent, new(40,96,104,104), action);
        var sprite = Image(button, "ButtonBackDefault", new(0,0,104,104),1,true);
        button.MouseEntered += () => sprite.Scale = Vector2.One * 1.08f;
        button.MouseExited += () => sprite.Scale = Vector2.One;
        return button;
    }

    internal static Control Scroll(Node parent, Rect2 bounds, float height)
    {
        var scroll = At(parent,new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            FollowFocus = true },bounds);
        return At(scroll, new Control { CustomMinimumSize = new(bounds.Size.X-20, height) }, default);
    }

    internal static void Spin(Control layer, float period)
    {
        var tween = layer.CreateTween().SetLoops();
        tween.TweenProperty(layer, "rotation", MathF.CopySign(MathF.Tau,period), Math.Abs(period)).From(0f);
    }

    internal static void Clear(Node target)
    {
        foreach (var child in target.GetChildren())
        {
            target.RemoveChild(child);
            child.QueueFree();
        }
    }
}
