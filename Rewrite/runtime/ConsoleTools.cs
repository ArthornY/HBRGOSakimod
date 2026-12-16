using System.Runtime.CompilerServices;
using HBRGOSakiMod.Fate;
using HBRGOSakiMod.Garden;
using HBRGOSakiMod.Senses;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using FileAccess = Godot.FileAccess;

namespace HBRGOSakiMod.Runtime;

internal static class RollControl
{
    private static readonly ConditionalWeakTable<Player, object> Fixed = new();

    internal static void Set(Player owner, bool fixedRoll)
    {
        if (fixedRoll) Fixed.GetOrCreateValue(owner);
        else Fixed.Remove(owner);
    }

    internal static int Next(Player owner) => Fixed.TryGetValue(owner, out _) ? 100 : owner.RunState.Rng.Niche.NextInt(1, 101);
    private static readonly ConditionalWeakTable<HBRGOSakiMod.Shared.SharedState, SoulDice> Dice = new();
    internal static SoulDice Create(Player owner, FateCombat? fragments = null)
    {
        SoulDice Build()
        {
            if (fragments == null && ManualActions.Find(owner) is { } book) fragments = new FateCombat(book.Fate);
            return new(() => Next(owner), fragments, () => Fixed.TryGetValue(owner, out _));
        }
        return SharedPlay.For(owner) is { } shared ? Dice.GetValue(shared, _ => Build()) : Build();
    }
}

public sealed class SakiConsole : AbstractConsoleCmd
{
    public override string CmdName => "hbrgosakimod";
    public override string Args => "watashikakamininanimashu <true|false>";
    public override string Description => "切换固定 100 点出目。";
    public override bool DebugOnly => false;
    public override bool IsNetworked => true;

    public override CmdResult Process(Player? player, string[] args)
    {
        if (player == null || !WorldBattle.IsHero(player)) return new(false, "需要使用已启用掷骰的角色。");
        if (args is ["__summon_red_crimson"])
            return player.GetRelic<RestorationMoment>() is { Eligible: true } relic
                ? new CmdResult(relic.Summon(), true, "已召唤。") : new(false, "当前无法召唤。");
        if (args is ["__activate_overclock", var input] && int.TryParse(input, out int level))
            return level is >= 1 and <= 3 && DriveHost.CanStart(player, level)
                ? new CmdResult(DriveHost.Start(player, new ThrowingPlayerChoiceContext(), level), true, "已开启过载。")
                : new(false, "当前无法开启过载。");
        if (args.Length != 2 || !args[0].Equals("watashikakamininanimashu", StringComparison.OrdinalIgnoreCase)
            || !bool.TryParse(args[1], out bool enabled)) return new(false, CmdName + " " + Args);
        RollControl.Set(player, enabled);
        return new(true, enabled ? "掷骰固定为 100。" : "掷骰恢复随机。");
    }
}

public sealed class StoryPreviewConsole : AbstractConsoleCmd
{
    public override string CmdName => "hbrmemory";
    public override string Args => "preview <actorId> <1-7> <31o|30a|hotaru>";
    public override string Description => "本地预览庭园升级剧情，不改变已读记录。";
    public override bool DebugOnly => false;
    public override bool IsNetworked => false;

    public override CmdResult Process(Player? player, string[] args)
    {
        if (player == null || args is not ["preview", var actor, var step, var perspective] ||
            !int.TryParse(step, out int level) || level is < 1 or > 7 ||
            perspective is not ("31o" or "30a" or "hotaru") ||
            Gallery.All.FirstOrDefault(c => c.Actor.Equals(actor, StringComparison.OrdinalIgnoreCase)) is not { } entry)
            return new(false, CmdName + " " + Args);
        var path = $"res://story/memory_upgrades/{entry.Actor}.json";
        if (!FileAccess.FileExists(path)) return new(false, $"尚未提供 {entry.Actor} 的剧情文件。");
        try
        {
            var story = Recollection.Parse(entry.Actor, FileAccess.GetFileAsString(path));
            if (story.Find(level, perspective) is not { } scene || !PresentationStories.CanOpen(player) ||
                NOverlayStack.Instance is not { } ui)
                return new(false, "找不到该段剧情或当前无法显示。");
            ui.Push(new PresentationReader
            {
                ShowData = new(player, null, entry.Name, scene.Presentation ?? story.Presentation, scene.Lines)
            });
            return new(true, "开始预览。");
        }
        catch (Exception error) when (error is InvalidDataException or System.Text.Json.JsonException)
        { return new(false, error.Message); }
    }
}
