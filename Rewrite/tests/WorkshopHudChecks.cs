using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using HBRGOSakiMod.Presentation;
using HBRGOSakiMod.World;

namespace HBRGOSakiMod.Tests;

internal static class WorkshopHudChecks
{
    private static void Require(bool ok, string name)
    {
        if (!ok) throw new InvalidDataException("Workshop UI " + name);
    }

    internal static void Run()
    {
        var press = new CursorPress();
        press.Set(true, 1);
        press.Set(false, 1);
        Require(press.Frame(1) == 2 && press.Frame(1.04) == 0, "same-frame press and release");
        press.Set(true, 2);
        Require(press.Frame(2.08) == 8 && CursorPress.Scale(press.Frame(2.08)) == .75f, "held cursor");
        press.Set(false, 2.08);
        Require(press.Frame(2.14) == 4 && press.Frame(2.21) == 0, "cursor rebound");
        press.Set(true, 3);
        press.Reset();
        Require(!press.Down && press.Frame(3.1) == 0 && CursorPress.Scale(0) == 1, "focus loss");

        var counter = new TurnDisplay();
        counter.Update(1, 1, false);
        counter.Update(1, 2, true);
        counter.Update(1, 2, true);
        Require(counter is { Extra: 1, Round: 1 }, "duplicate banner");
        counter.Update(1, 3, true);
        Require(counter.Extra == 2, "chained turns");
        counter.Update(2, 4, false);
        Require(counter is { Extra: 0, Round: 2 }, "reset after bonus");
        Require(WorkshopHud.Icon(PileFace.Discard, true, true) == "IconExitActive" &&
            WorkshopHud.Command(false, true) == "BtnCmdStartDisable", "hover and disabled priority");
        foreach (int width in new[] { 1280, 1600, 1920, 2560 })
        {
            var draw = WorkshopHud.Slot(PileFace.Draw);
            var discard = WorkshopHud.Slot(PileFace.Discard);
            var exhaust = WorkshopHud.Slot(PileFace.Exhaust);
            Require(draw.X >= 0 && draw.X + 80 < width + discard.X && exhaust.Y + 80 <= discard.Y &&
                discard.X + 80 < -305 && discard.X == exhaust.X && draw.X + draw.Dx + 80 <= 0 &&
                discard.Y + discard.Dy >= 0, "pile layout");
        }
        Require(WorkshopHud.BossImage("RED_CRIMSON_BOSS", false).EndsWith("/red_crimson_boss") &&
            WorkshopHud.BossImage("NARARA_SHIBA_BOSS", false).EndsWith("/flat_hand"), "boss aliases");
    }

    internal static void Assets(Action<string> check, HashSet<string> index)
    {
        // Path fingerprint for the 1.4.0.15 Workshop inventory. Keep the
        // archive check separate from exercising the runtime name builders.
        var imports = index.Where(p => p.StartsWith("images/ui/", StringComparison.Ordinal) &&
            Path.GetExtension(p) is ".png" or ".jpg" or ".otf" or ".fnt").Order(StringComparer.Ordinal).ToArray();
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', imports)));
        Require(Convert.ToHexString(digest) == "5DABB14C70DF27EB093A19273CD016480DE6B9F314372AD6A7A92CD79684017E",
            "unexpected image or font inventory");
        check(WorkshopHud.Font);
        check(WorkshopHud.Cursor);
        check(WorkshopHud.MapPortrait);
        check("fonts/story/DFPKingGothicSC-Regular-novel.ttf");
        check("fonts/kreon_bold.ttf");
        foreach (string name in new[] { "sakiko_title_cover_4k", "sts2_logo_static", "title_atlas",
            "tap_to_start", "tap_to_start_active" }) check(WorkshopHud.Root + "title/" + name + ".png");
        foreach (var boss in Bestiary.Groups.Where(g => g.Room == "Boss"))
            foreach (var tail in new[] { ".png", "_outline.png" })
            {
                check(WorkshopHud.BossImage(boss.Id, false) + tail);
                check(WorkshopHud.BossImage(boss.Id, true) + tail);
            }
        var keys = new HashSet<string>
        {
            "auraCircle", "MordaTitleLineEdge", "StatusEffect", "circle1", "gaugeCircleOff01", "dot10", "HalftoneBase"
        };
        foreach (bool hover in new[] { false, true })
            foreach (bool empty in new[] { false, true })
            {
                foreach (var face in Enum.GetValues<PileFace>()) keys.Add(WorkshopHud.Icon(face, empty, hover));
                keys.Add(WorkshopHud.Command(!empty, hover));
            }
        foreach (var face in Enum.GetValues<TurnFace>())
            foreach (var baseName in new[] { "DuelModalBG", "vsFaceBaseLinePlayer01", "vsFaceBaseLinePlayer02" })
                keys.Add(WorkshopHud.Banner(baseName, face));
        foreach (var state in new[] { "Active", "TempActive", "Default" })
            foreach (var variant in new[] { "", "_amnesia" }) keys.Add("ButtonBattleAutoOnOff" + state + variant);
        var hud = keys.Select(WorkshopHud.Picture).ToHashSet();
        foreach (var path in hud) check(path);
        Require(hud.SetEquals(imports.Where(p => p.StartsWith("images/ui/hbr_battle_hud/") && p.EndsWith(".png"))
            .Select(path => "res://" + path)), "battle HUD state coverage");
        foreach (var name in new[] { "BaseEnemy", "BaseFront", "HPDPBaseBattle", "HPDPFlameBattle",
            "DamageBattle", "HPBattleLarge", "DPBattleLarge" }) check(WorkshopHud.Gauge(name));
        foreach (var key in new[] { "shape", "fill", "mask" }) check(WorkshopHud.Battle + "gauge_" + key + ".gdshader");
        foreach (var key in new[] { "backdrop", "seal", "reflection", "rainbow" })
            check("shaders/hbr_memory_garden_" + key + ".gdshader");
        check(WorkshopHud.Numbers(false));
        check(WorkshopHud.Numbers(true));
        Console.WriteLine($"PASS  Workshop inventory of {imports.Length} UI imports, {hud.Count} combat HUD sprites and 12 boss routes");
    }

    internal static void ValidateHost(Assembly runtime)
    {
        var game = runtime.GetType("HBRGOSakiMod.Runtime.SoulOfAnchor", true)!.BaseType!.BaseType!.Assembly;
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        void Check(string type, params string[] names)
        {
            var host = game.GetType("MegaCrit.Sts2.Core.Nodes." + type, throwOnError: true)!;
            foreach (string name in names) Require(host.GetField(name, flags) != null, type + " " + name);
        }
        Check("Combat.NCombatCardPile", "_showPosition", "_hidePosition", "_countLabel");
        Check("Combat.NExhaustPileButton", "_posOffset");
        Check("Combat.NEndTurnButton", "_state", "_isShiny");
        Check("CommonUi.NCursorManager", "_cursorTilted", "_cursorNotTilted", "_overriddenHotSpot");
        Console.WriteLine("PASS  Native card piles, end-turn animation and cursor bindings");
    }
}
