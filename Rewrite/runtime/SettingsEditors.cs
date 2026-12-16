using System.Globalization;
using System.Reflection;
using BaseLib.Config;
using BaseLib.Config.UI;
using Godot;
using HarmonyLib;
using HBRGOSakiMod.Settings;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.addons.mega_text;

namespace HBRGOSakiMod.Runtime;

// BaseLib owns saving and restoring the six integers. The inline field is
// transient and commits via the slider, just as a drag would.
[HarmonyPatch(typeof(NConfigSlider), nameof(NConfigSlider._Ready))]
internal static class SettingsEditors
{
    private static void Postfix(ModConfig ____config, PropertyInfo ____property, NSlider ____slider,
        MegaLabel ____sliderLabel)
    {
        if (____config is not HBRGOSakiConfig || ____property?.DeclaringType != typeof(HBRGOSakiConfig) ||
            ____property.PropertyType != typeof(int) || !____property.IsDefined(typeof(ConfigSliderAttribute))) return;
        Install(____sliderLabel, ____slider);
    }

    private static void Install(MegaLabel label, NSlider slider)
    {
        const string name = "HbrEditPercent";
        if (label.HasNode(name)) return;
        var field = new LineEdit
        {
            Name = name, Visible = false, MaxLength = 16, SelectAllOnFocus = true,
            Alignment = HorizontalAlignment.Right, CaretBlink = true, ExpandToTextLength = false
        };
        label.AddChild(field);
        field.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        field.OffsetLeft = -8;
        field.OffsetRight = 8;
        field.AddThemeFontOverride("font", label.GetThemeFont("font"));
        field.AddThemeFontSizeOverride("font_size", label.GetThemeFontSize("font_size"));
        field.AddThemeStyleboxOverride("normal", HudStyle.Box("10243c", "77cddd", 3));
        label.MouseFilter = Control.MouseFilterEnum.Stop;
        label.MouseDefaultCursorShape = Control.CursorShape.Ibeam;
        field.TooltipText = label.TooltipText =
            new LocString("settings_ui", "HBRGOSAKIMOD-NUMERIC_VALUE.hover.desc").GetFormattedText();
        Color saved = label.SelfModulate;
        bool active = false;

        void Close(bool save)
        {
            if (!active) return;
            active = false;
            label.SelfModulate = saved;
            field.Hide();
            if (save && SettingsInput.TryPercent(field.Text, out int next) && GodotObject.IsInstanceValid(slider))
            {
                slider.Value = next;
                HBRGOSakiConfig.SaveSettings();
            }
        }

        label.GuiInput += e =>
        {
            if (active || e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
            label.AcceptEvent();
            saved = label.SelfModulate;
            active = true;
            label.SelfModulate = new Color(saved, 0);
            field.Text = label.Text;
            field.Show();
            field.GrabFocus();
            field.Edit();
            field.SelectAll();
        };
        field.TextSubmitted += _ => Close(true);
        field.FocusExited += () => Close(true);
        field.TreeExiting += () => Close(true);
        field.GuiInput += e =>
        {
            if (e is not InputEventKey { Pressed: true, Keycode: Key.Escape }) return;
            field.AcceptEvent();
            Close(false);
        };
    }
}

// Ritsu's BaseLib bridge creates its own slider. Its editor moved to a
// separate UI assembly in the split build, so resolve only that optional
// hook at runtime. Other mods' editors must keep their own number formats.
[HarmonyPatch]
internal static class SettingsNativeInput
{
    private const string ControlType = "STS2RitsuLib.Settings.ModSettingsSliderControl";
    private static readonly MethodInfo? Submit = FindSubmit();
    private static readonly FieldInfo? Change = Submit?.DeclaringType?.GetField("_onChanged",
        BindingFlags.Instance | BindingFlags.NonPublic);

    private static MethodInfo? FindSubmit()
    {
        var type = Type.GetType(ControlType + ", STS2-RitsuLib.Ui", false) ??
                   Type.GetType(ControlType + ", STS2-RitsuLib", false) ??
                   AccessTools.TypeByName(ControlType);
        return type?.GetMethod("TryApplyTypedValue", BindingFlags.Instance | BindingFlags.NonPublic,
            null, [typeof(string)], null);
    }

    private static bool Prepare() => Submit?.ReturnType == typeof(void) && Change?.FieldType == typeof(Action<double>);
    private static MethodBase TargetMethod() => Submit!;

    private static void Prefix(object __instance, ref string __0)
    {
        if (Change?.GetValue(__instance) is not Action<double> { Target: { } owner }) return;
        var entry = AccessTools.Field(owner.GetType(), "entry")?.GetValue(owner);
        if (entry?.GetType().FullName != "STS2RitsuLib.Settings.IntSliderModSettingsEntryDefinition") return;
        object? binding = entry.GetType().GetProperty("Binding")?.GetValue(entry);
        if (binding is null) return;
        var contract = entry.GetType().GetProperty("Binding")!.PropertyType;
        var idProperty = contract.GetProperty("ModId") ?? contract.GetInterfaces()
            .Select(t => t.GetProperty("ModId")).FirstOrDefault(p => p != null) ??
            binding.GetType().GetProperty("ModId");
        if (idProperty?.GetValue(binding) is not string mod ||
            !mod.Equals("HBRGOSakiMod", StringComparison.OrdinalIgnoreCase)) return;
        if (entry.GetType().GetProperty("Id")?.GetValue(entry) is not
            ("bl_ENEMY_HIGH_DIMENSIONAL_SHELL_PERCENT" or "bl_ENEMY_DP_GROWTH_PER_ACT_PERCENT" or
             "bl_ENEMY_MAX_HP_PERCENT" or "bl_ENEMY_MAX_HP_GROWTH_PER_ACT_PERCENT" or
             "bl_ENEMY_DAMAGE_PERCENT" or "bl_ENEMY_DAMAGE_GROWTH_PER_ACT_PERCENT")) return;
        __0 = SettingsInput.TryPercent(__0, out int amount) ? amount.ToString(CultureInfo.InvariantCulture) : "";
    }
}
