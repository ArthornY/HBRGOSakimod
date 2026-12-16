namespace HBRGOSakiMod.Presentation;

public enum PileFace { Draw, Discard, Exhaust }
public enum TurnFace { Player, Enemy, Extra }

public static class WorkshopHud
{
    public const string Root = "res://images/ui/";
    public const string Hud = Root + "hbr_battle_hud/";
    public const string Battle = Root + "hbr_battle/";
    public const string Font = Hud + "font/hbr_hud_ui.otf";
    public const string MapPortrait = Root + "map_character_status.jpg";
    public const string Cursor = Root + "cursor/hbr_cursor.png";
    public static string BossImage(string encounter, bool history)
    {
        string id = encounter.ToLowerInvariant();
        if (id == "narara_shiba_boss") id = "flat_hand_boss";
        if (history) return Root + "run_history/" + id;
        return "res://images/map/boss_nodes/" + (id == "red_crimson_boss" ? id : id[..^5]);
    }

    public static string Numbers(bool red) => Battle + "font/hbr_ui_numbers" + (red ? "_red" : "") + ".fnt";
    public static string Picture(string name) => Hud + name + ".png";
    public static string Gauge(string name) => Battle + "Gauge" + name + ".png";

    public static (int X, int Y, int Dx, int Dy, int Icon) Slot(PileFace face) => face switch
    {
        PileFace.Draw => (35, -150, -150, 100, 40),
        PileFace.Discard => (-405, -182, 0, 192, 36),
        _ => (-405, -280, 70, 0, 46)
    };

    public static string Icon(PileFace face, bool empty, bool hover)
    {
        if (face == PileFace.Exhaust) return "IconCemetery";
        var key = face == PileFace.Draw ? "IconCardGame" : "IconExit";
        return key + (hover ? "Active" : empty ? "Disable" : "Default");
    }

    public static string Command(bool enabled, bool hover) =>
        "BtnCmdStart" + (!enabled ? "Disable" : hover ? "Active" : "Normal");

    public static string Banner(string name, TurnFace face) => name + (face switch
    {
        TurnFace.Enemy => "_enemy",
        TurnFace.Extra => "_extra",
        _ => ""
    });
}

// The banner and the persistent counter can observe a turn in either order.
public sealed class TurnDisplay
{
    private int? observed;
    public int Round { get; private set; } = 1;
    public int Extra { get; private set; }

    public void Update(int round, int personalTurn, bool extra)
    {
        if (Round != round) Extra = 0;
        Round = Math.Max(1, round);
        if (observed == personalTurn) return;
        observed = personalTurn;
        Extra = extra ? Extra + 1 : 0;
    }
}
