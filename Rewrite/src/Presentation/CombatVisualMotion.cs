using HBRGOSakiMod.Shared;

namespace HBRGOSakiMod.Presentation;

public readonly record struct HandPortrait(string File, int X, int Y, int Width, int Height, int Body)
{
    public const string Extension = "res://images/characters/selection/hbrgo_saki_30a_scythe_extension.png";
    public static HandPortrait Choose(CombatLook look) => look switch
    {
        CombatLook.ThirtyA => new("selection/hbrgo_saki_30a_scythe.png", 19, 0, 1005, 1024, 929),
        CombatLook.Bow => new("selection/hbrgo_saki_bow.png", 0, 122, 832, 1094, 1094),
        CombatLook.Magic or CombatLook.Twin => new("selection/hbrgo_saki_dual_swords.png", 0, 121, 832, 1095, 1095),
        _ => new("hbrgo_saki_corner_normal.png", 12, 16, 691, 1200, 1200)
    };

    public string Path => "res://images/characters/" + File;
    public float Scale(float width, float height) => Math.Max(0, Math.Min(.3f * width / Width, height * 700 / (1080 * Body)));
    public static float Slide(float height, float alpha) => -height / 27 * MathF.Pow(1 - Math.Clamp(alpha, 0, 1), 3);
}

// Keep the opacity continuous when a second card is picked during fade-out.
public sealed class HandMotion
{
    private double alpha;
    private double linger;
    public float Opacity => (float)alpha;
    public bool Held { get; private set; }
    public bool Idle => !Held && linger <= 0 && alpha <= 0;
    public void Start() => Held = true;
    public void Release(bool played)
    {
        if (Held) linger = played ? 1 : 0;
        Held = false;
    }

    public void Clear() => (Held, alpha, linger) = (false, 0, 0);
    public void Advance(double seconds)
    {
        if (seconds <= 0) return;
        double rise = Held ? seconds : Math.Min(linger, seconds);
        linger = Math.Max(0, linger - seconds);
        alpha = Math.Max(0, Math.Min(1, alpha + rise * 2) - (seconds - rise) * 2);
    }
}

public readonly record struct DriveFrame(float X, float Y, float Zoom, float Angle, float Alpha, float White,
    float Rush, float Tint, float Lights, float Bubble, float Trails)
{
    public const string Art = "res://images/packed/character_select/sakikowin.png";
    public const float Exit = .28f;
    public static float Duration(float? voice) => voice is > 0 and <= 30 ? voice.Value : 1.8f;
    private static float Unit(float t) => Math.Clamp(t, 0, 1);
    private static float Ease(float t) => 1 - MathF.Pow(1 - t, 3);
    public static DriveFrame At(float age, float duration)
    {
        float t = Unit(age / Duration(duration));
        float arrival = Unit(t * 3);
        float distance = 1 - Ease(arrival);
        float settle = Unit((60 * t - 20) / 23);
        float away = Unit((60 * t - 43) / 17);
        float fly = away * away;
        float surge = Unit((t * 90 - 26) / 29);
        float alpha = Unit(age / .045f) * Unit((1 - away) / .42f);
        return new(.51f + .33f * distance + .27f * fly, .5f - .16f * distance + .26f * fly,
            1.08f - .74f * distance - .08f * Ease(settle) - .7f * fly, -.045f * distance + .075f * fly,
            alpha, .88f * distance + .12f * Unit(1 - settle / .35f) + .6f * fly,
            Math.Max(0, MathF.Sin(MathF.PI * surge)), .2f * Ease(surge), Unit((90 * t - 26) / 9),
            Unit(t * 22.5f - 1.5f), .9f * (1 - arrival - MathF.Sin(MathF.PI * away)));
    }
}

public static class CombatArt
{
    public const string Rainbow = "res://materials/relics/hotaru_iridescence.tres";
    private const string Cards = "res://images/packed/card_portraits/hbrgo_saki/";
    public const string Defend = Cards + "defend_hbrgo_saki.png";
    public const string Formation = Cards + "memory_garden/yingxia.png";
    public static string Strike(CombatLook look, bool legacy) => Cards + (legacy ? "strike" : look switch
    {
        CombatLook.ThirtyA => "strike_30a",
        CombatLook.Magic or CombatLook.Twin => "strike_31o_dual_swords",
        CombatLook.Bow => "strike_31o_bow",
        _ => "strike_31o_fist"
    }) + "_hbrgo_saki.png";
}
