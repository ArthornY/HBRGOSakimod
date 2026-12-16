using BaseLib.Config;
using HBRGOSakiMod.Settings;
using System.Globalization;
using HBRGOSakiMod.Combat;

namespace HBRGOSakiMod.Runtime;

public enum HbrMemoryGardenStoryPlayback { All, UnseenOnly, Off }

public sealed partial class HBRGOSakiConfig : SimpleModConfig
{
    private static HBRGOSakiConfig? registered;
    private static bool customHud = true;
    private static int thickness = 150, prankChance = 1;

    public HBRGOSakiConfig() => registered = this;

    internal static void SaveSettings() => registered?.Save();
    internal static void RefreshSettings() => registered?.ConfigReloaded();

    internal static void ScrollGauge(int direction, float amount)
    {
        int next = SettingsInput.Resize(thickness, direction, amount);
        if (next == thickness) return;
        HpDpThicknessPercent = next;
        registered?.SaveDebounced(250);
    }

    [ConfigHoverTip(true)]
    public static bool ModUI
    {
        get => customHud;
        set
        {
            if (value == customHud) return;
            customHud = value;
            RefreshSettings();
        }
    }

    [ConfigHoverTip(true)] public static bool UseBigDogChewCardFace { get; set; }
    [ConfigHoverTip(true)] public static bool ThirtyOneACutInPresentation { get; set; } = true;
    [ConfigHoverTip(true)] public static bool ThirtyGProposalPresentation { get; set; } = true;
    [ConfigHoverTip(true)] public static HbrMemoryGardenStoryPlayback MemoryGardenUpgradeStoryPlayback { get; set; }
    [ConfigHoverTip(true)] public static bool ForceModEliteBossEncounters { get; set; }
    [ConfigHoverTip(true)] public static bool ForceModBossEncounters { get; set; }
    [ConfigHoverTip(true)] public static bool SyncNararaFloor { get; set; }
    [ConfigHideInUI]
    public static int HpDpThicknessPercent
    {
        get => thickness;
        set => thickness = SettingsInput.Resize(value, 0, 0);
    }
    [ConfigHideInUI]
    public static int ThirtyOneXHiddenEffectPermille
    {
        get => prankChance;
        set => prankChance = Math.Clamp(value, 0, 1000);
    }
    [ConfigHideInUI, ConfigIgnoreRestoreDefaults] public static bool SeenDamageChallengeAnnouncement { get; set; }

    // One immutable snapshot per encounter, so changing a slider during a
    // fight cannot reset damage or shields already settled by the host.
    private static EnemyScaling current = new();
    internal static EnemyScaling Scaling
    {
        get => current;
        private set
        {
            if (current == value) return;
            current = value;
            RefreshSettings();
        }
    }

    [ConfigSlider(0,1000,1,Format = "{0}%"), ConfigHoverTip(true)]
    public static int EnemyHighDimensionalShellPercent
    {
        get => Scaling.ShellPercent;
        set => Scaling = Scaling with { ShellPercent = Math.Clamp(value,0,1000) };
    }

    [ConfigHideInUI, ConfigTextInput("[0-9]+",MaxLength = 4), ConfigIgnoreRestoreDefaults, ConfigHoverTip(true)]
    public static string EnemyHighDimensionalShellPercentInput
    {
        get => EnemyHighDimensionalShellPercent.ToString(CultureInfo.InvariantCulture);
        set { if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int n)) EnemyHighDimensionalShellPercent = n; }
    }

    [ConfigSlider(0,1000,1,Format = "{0}%"), ConfigHoverTip(true)]
    public static int EnemyDpGrowthPerActPercent
    {
        get => Scaling.ShellGrowthPercent;
        set => Scaling = Scaling with { ShellGrowthPercent = Math.Clamp(value,0,1000) };
    }

    [ConfigHideInUI, ConfigTextInput("[0-9]+",MaxLength = 4), ConfigIgnoreRestoreDefaults, ConfigHoverTip(true)]
    public static string EnemyDpGrowthPerActPercentInput
    {
        get => EnemyDpGrowthPerActPercent.ToString(CultureInfo.InvariantCulture);
        set { if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int n)) EnemyDpGrowthPerActPercent = n; }
    }

    [ConfigSlider(0,1000,1,Format = "{0}%"), ConfigHoverTip(true)]
    public static int EnemyMaxHpPercent
    {
        get => Scaling.HealthPercent;
        set => Scaling = Scaling with { HealthPercent = Math.Clamp(value,0,1000) };
    }

    [ConfigHideInUI, ConfigTextInput("[0-9]+",MaxLength = 4), ConfigIgnoreRestoreDefaults, ConfigHoverTip(true)]
    public static string EnemyMaxHpPercentInput
    {
        get => EnemyMaxHpPercent.ToString(CultureInfo.InvariantCulture);
        set { if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int n)) EnemyMaxHpPercent = n; }
    }

    [ConfigSlider(0,1000,1,Format = "{0}%"), ConfigHoverTip(true)]
    public static int EnemyMaxHpGrowthPerActPercent
    {
        get => Scaling.HealthGrowthPercent;
        set => Scaling = Scaling with { HealthGrowthPercent = Math.Clamp(value,0,1000) };
    }

    [ConfigHideInUI, ConfigTextInput("[0-9]+",MaxLength = 4), ConfigIgnoreRestoreDefaults, ConfigHoverTip(true)]
    public static string EnemyMaxHpGrowthPerActPercentInput
    {
        get => EnemyMaxHpGrowthPerActPercent.ToString(CultureInfo.InvariantCulture);
        set { if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int n)) EnemyMaxHpGrowthPerActPercent = n; }
    }

    [ConfigSlider(0,1000,1,Format = "{0}%"), ConfigHoverTip(true)]
    public static int EnemyDamagePercent
    {
        get => Scaling.DamagePercent;
        set => Scaling = Scaling with { DamagePercent = Math.Clamp(value,0,1000) };
    }

    [ConfigHideInUI, ConfigTextInput("[0-9]+",MaxLength = 4), ConfigIgnoreRestoreDefaults, ConfigHoverTip(true)]
    public static string EnemyDamagePercentInput
    {
        get => EnemyDamagePercent.ToString(CultureInfo.InvariantCulture);
        set { if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int n)) EnemyDamagePercent = n; }
    }

    [ConfigSlider(0,1000,1,Format = "{0}%"), ConfigHoverTip(true)]
    public static int EnemyDamageGrowthPerActPercent
    {
        get => Scaling.DamageGrowthPercent;
        set => Scaling = Scaling with { DamageGrowthPercent = Math.Clamp(value,0,1000) };
    }

    [ConfigHideInUI, ConfigTextInput("[0-9]+",MaxLength = 4), ConfigIgnoreRestoreDefaults, ConfigHoverTip(true)]
    public static string EnemyDamageGrowthPerActPercentInput
    {
        get => EnemyDamageGrowthPerActPercent.ToString(CultureInfo.InvariantCulture);
        set { if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int n)) EnemyDamageGrowthPerActPercent = n; }
    }
}
