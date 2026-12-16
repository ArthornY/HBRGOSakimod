using System.Text.Json;
using Godot;
using HBRGOSakiMod.Core.Integration;
using HBRGOSakiMod.Garden;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Saves;
using FileAccess = Godot.FileAccess;

namespace HBRGOSakiMod.Runtime;

internal sealed record Caption(string Speaker, string Text, string? Image = null, string? Sound = null, double Duration = 2.5);
internal static class PresentationCue
{
    private const string ActorImage = "res://images/characters/hbrgo_saki_normal.png";
    private static readonly Lazy<SoundIndex> Sound = new(() => Load<SoundIndex>("story_audio") ?? new SoundIndex([]));
    private static readonly Lazy<Chatter?> Lines = new(() => Load<Chatter>("thirty_one_a_cutin"));
    private static readonly (string Voice, string Text)[] DriveLines =
    [
        ("wish_you_happiness", "祝你幸福"), ("thoughts_and_solace", "思虑万千，仅得慰藉"),
        ("interested_in_bands", "你对乐队有兴趣吗？"), ("thank_you_for_the_call", "感谢您百忙之中抽空接听电话"),
        ("my_weak_past_is_dead", "过去软弱的我，已经死了"), ("tell_her_i_moved", "可以告诉她我搬家了吗"),
        ("rock_solid_lineup", "这个阵容可以说是坚如磐石"), ("let_me_forget", "让我忘掉一切"),
        ("tomori_have_some_water", "灯，要不要喝点水？"), ("trust_only_yourself", "一旦登上舞台，能相信的只有自己"),
        ("you_should_leave", "你也离开这里为宜"), ("leave_anxiety_and_regret", "将焦虑和后悔全部留在这里吧"),
        ("i_want_to_be_human", "我想要成为人类"), ("useless_father", "废物老爹"),
        ("announcement_today", "今天我是来宣布一件事的"), ("wind_band_practice", "管乐部的练习时间快到了"),
        ("the_car_is_ready", "工作人员已经准备好车子了"), ("anon_call_together", "在这里怎么叫都没问题，我们一起叫吧！"),
        ("karaoke_is_fun", "卡拉OK也太好玩了"), ("morfonica_song", "那么我就来点Morfonica的歌吧"),
        ("so_high_and_mighty", "还真是高高在上呢"), ("what_could_i_do", "我哪可能有办法……")
    ];

    private static T? Load<T>(string key) where T : class
    {
        string path = $"res://data/{key}.json";
        if (!FileAccess.FileExists(path)) return null;
        try { return JsonSerializer.Deserialize<T>(FileAccess.GetFileAsString(path).TrimStart('\uFEFF'), Recollection.Json); }
        catch (JsonException error) { GD.PushWarning($"[HBRGOSakiMod] {key}  {error.Message}"); return null; }
    }

    // Cosmetic choices must never advance a player's reward or battle RNG.
    internal static void Roll(Player player, int score) =>
        HbrgoSakiPresentationBridge.Send(provider => provider.OnRollResolved(player, score));
    internal static void PersonalTurn()
    {
        if (HBRGOSakiConfig.ModUI && !WorkshopCombatHud.Personal())
            Show(new("", new MegaCrit.Sts2.Core.Localization.LocString("gameplay_ui", "PLAYER_TURN_EXTRA").GetFormattedText(),
                Duration: 1.5));
    }
    internal static void DriveStart(Player player)
    {
        if (!ManualActions.Writable(player)) return;
        var line = DriveLines[System.Random.Shared.Next(DriveLines.Length)];
        float? seconds = null;
        HbrgoSakiPresentationBridge.Send(provider => seconds = provider.PlayOverclockVoice(line.Voice));
        if (HBRGOSakiConfig.ModUI && !CombatVisual.ShowDrive(player, line.Text, seconds))
            Show(new("OVERDRIVE", line.Text, ActorImage, Duration: Math.Clamp(seconds ?? 2.5f, 1.2f, 7)));
    }
    internal static void DriveEnd() => HbrgoSakiPresentationBridge.Send(p => p.StopOverclockVoice());
    internal static void Interject(Player player, Member speaker, bool live = false, int raw = 0)
    {
        if (!HBRGOSakiConfig.ThirtyOneACutInPresentation || !ManualActions.Writable(player) ||
            Lines.Value is not { } library) return;
        var lines = library.Pick(speaker,GardenContent.Team(player),live,System.Random.Shared.Next,raw);
        if (lines.Length != 0) CutInQueue.Enqueue(lines,raw);
    }
    internal static async Task Proposal(Player player, GardenCard card, int previous, int san, int popularity,
        int reaction, int loss, bool vote)
    {
        if (!HBRGOSakiConfig.ThirtyGProposalPresentation || !ManualActions.Writable(player)) return;
        if (await ProposalCurtain.Present(player, card, previous, san, reaction, loss)) return;
        var entry = card.Entry;
        string response = reaction switch { 1 => "　吐槽！", 2 => "　放电！", 3 => "　认真！", _ => "" };
        string caption = $"{entry.Name}，请和我结婚！{response}\n人气 {popularity}　SAN −{loss} → {san}";
        if (vote) caption += "　婚姻投票";
        Show(new("白河由依奈", caption, GardenContent.Model(entry.Id).PortraitPath));
    }
    internal static void Sequence(Player player, int sequence)
    {
        if (ManualActions.Writable(player))
            Show(new("芙莉缇卡 · 计算", string.Join("   →   ", Enumerable.Range(0, 3)
                .Select(i => (sequence & (1 << i)) == 0 ? "攻击" : "技能")), GardenContent.Model(Member.Vritika).PortraitPath, Duration: 4));
    }

    private static void Show(Caption message)
    {
        if (NCombatRoom.Instance is not { } room || !GodotObject.IsInstanceValid(room) || !room.IsInsideTree()) return;
        var queue = room.GetNodeOrNull<PresentationBanner>("GardenVoices");
        if (queue == null)
        {
            queue = new PresentationBanner { Name = "GardenVoices" };
            room.AddChild(queue);
        }
        queue.Post(message);
    }

    internal static AudioStreamPlayer? Play(Node parent, string? key, float volume = 1, bool loop = false)
    {
        if (string.IsNullOrWhiteSpace(key) || Sound.Value.Resolve(key) is not { } path ||
            !ResourceLoader.Exists(path) || GD.Load<AudioStream>(path) is not { } stream) return null;
        if (loop && stream.Duplicate() is AudioStreamOggVorbis bgm)
        {
            bgm.Loop = true;
            if (Sound.Value.Cues.GetValueOrDefault(key) is { LoopStart: long start, SampleRate: > 0 } cue)
                bgm.LoopOffset = (double)start / cue.SampleRate;
            stream = bgm;
        }
        var settings = SaveManager.Instance?.SettingsSave;
        float gain = Math.Clamp(volume, 0, 4) * (settings?.VolumeMaster ?? .5f) *
            ((loop ? settings?.VolumeBgm : settings?.VolumeSfx) ?? .5f);
        if (gain <= 0) return null;
        var audio = new AudioStreamPlayer { Stream = stream, VolumeDb = Mathf.LinearToDb(gain) };
        parent.AddChild(audio);
        audio.Finished += audio.QueueFree;
        audio.Play();
        return audio;
    }

    internal static void Upgrade(Player player, Memory entry, int level)
    {
        if (HBRGOSakiConfig.MemoryGardenUpgradeStoryPlayback == HbrMemoryGardenStoryPlayback.Off ||
            !ManualActions.Writable(player)) return;
        string? perspective = player.Character switch
        {
            Hero31O => "31o", HbrgoHotaru => "hotaru", HbrgoSaki30A => "30a", _ => null
        };
        if (perspective == null) return;
        string file = $"res://story/memory_upgrades/{entry.Actor}.json";
        if (!FileAccess.FileExists(file)) return;
        try
        {
            var book = Recollection.Parse(entry.Actor, FileAccess.GetFileAsString(file));
            if (book.Find(level, perspective) is { } episode)
                PresentationStories.Enqueue(player, $"{perspective}/{entry.Actor}/{level}", entry.Name,
                    episode.Presentation ?? book.Presentation, episode.Lines);
        }
        catch (Exception error) when (error is InvalidDataException or JsonException)
        {
            GD.PushWarning($"[HBRGOSakiMod] {file}  {error.Message}");
        }
    }
}
