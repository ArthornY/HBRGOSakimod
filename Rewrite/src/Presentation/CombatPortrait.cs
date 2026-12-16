using HBRGOSakiMod.Shared;

namespace HBRGOSakiMod.Presentation;

public enum CombatLook { Normal, Bow, Twin, Magic, Scythe, ThirtyA, Narby }

public static class CombatPortrait
{
    public static CombatLook Choose(Requirement form, bool thirtyA, bool magic, bool crimson, bool defeat) =>
        (defeat, thirtyA, form) switch
        {
            (true, _, _) => CombatLook.Narby,
            (_, true, _) => CombatLook.ThirtyA,
            (_, _, Requirement.Scythe) => CombatLook.Scythe,
            (_, _, Requirement.Bow) => CombatLook.Bow,
            _ when magic => CombatLook.Magic,
            _ when crimson || form == Requirement.Dual => CombatLook.Twin,
            _ => CombatLook.Normal
        };

    public static string Image(CombatLook look)
    {
        string id = look switch
        {
            CombatLook.Twin => "dual_swords",
            CombatLook.Magic => "magic_sword",
            CombatLook.ThirtyA => "30a",
            _ => look.ToString().ToLowerInvariant()
        };
        return $"res://images/characters/hbrgo_saki_{id}.png";
    }

    // A change of texture must preserve the scene's original baseline and
    // mirrored scale. The dual portrait's subject is at 64% of the canvas.
    public static (float Zoom, float X) Place(CombatLook look, int width, int height, float scale, float x)
    {
        if (height <= 0 || look == CombatLook.Narby) return (1, x);
        float zoom = (look switch
        {
            CombatLook.Twin or CombatLook.Magic => 941 * 1.6f,
            CombatLook.Bow => 1536f,
            _ => 1700f
        }) / height;
        return (zoom, look switch
        {
            CombatLook.Twin => -.14f * scale * zoom * width,
            CombatLook.Magic => 0,
            _ => x
        });
    }
}
