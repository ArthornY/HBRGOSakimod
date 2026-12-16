using System.Text.Json;
using Godot;
using HBRGOSakiMod.Garden;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Debug;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Runs;
using static HBRGOSakiMod.Runtime.GardenArt;
using Playback = HBRGOSakiMod.Story.Playback;

namespace HBRGOSakiMod.Runtime;

internal sealed record Showing(Player Owner, string? Key, string Name, Backdrop Backdrop, Speech[] Lines)
{
    private readonly MegaCrit.Sts2.Core.Rooms.AbstractRoom? room = Owner.RunState.CurrentRoom;
    internal bool Current => RunManager.Instance is { IsCleaningUp: false } run &&
        run.DebugOnlyGetState() == Owner.RunState && room != null && room == Owner.RunState.CurrentRoom;
}

public partial class PresentationStories : Node
{
    private readonly Queue<Showing> queue = [];
    private readonly HashSet<string> started = new(StringComparer.Ordinal);
    private static readonly Lazy<HashSet<string>?> Seen = new(() => ReadHistory<HashSet<string>>("seen"));
    private static string StateFile(string name) => System.IO.Path.Combine(OS.GetUserDataDir(), "mod_configs", "HBRGOSakiMod", $"garden_{name}.json");

    private static T? ReadHistory<T>(string name) where T : class, new()
    {
        try
        {
            string file = StateFile(name);
            return JsonSerializer.Deserialize<T>(File.ReadAllText(file));
        }
        catch (FileNotFoundException) { return new(); }
        catch (DirectoryNotFoundException) { return new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            GD.PushWarning("[HBRGOSakiMod] Garden story history is unavailable. " + e.Message);
            return null; // An unreadable record must never be overwritten by an empty one.
        }
    }

    private static bool WriteHistory<T>(string name, T data)
    {
        try
        {
            string file = StateFile(name);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
            File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(data));
            File.Move(file + ".tmp", file, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning("[HBRGOSakiMod] Garden story history could not be saved. " + e.Message);
            return false;
        }
    }

    internal static void Watched(string key)
    {
        if (Seen.Value is { } seen && seen.Add(key)) WriteHistory("seen", seen.Order(StringComparer.Ordinal));
    }

    // A save can be reloaded before the committed upgrade. Keep local receipts outside the
    // synchronized save and distinguish two separate runs even when they use the same seed.
    private bool Begin(Player owner, string key)
    {
        if (!started.Add(key)) return false;
        if (typeof(RunManager).GetField("_startTime", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic)?.GetValue(RunManager.Instance) is not long stamp || stamp <= 0)
            return true;
        var recent = ReadHistory<Dictionary<string,HashSet<string>>>("started");
        if (recent == null) return false;
        string run = FormattableString.Invariant($"{stamp}/{owner.NetId}/{owner.RunState.AscensionLevel}/{owner.RunState.Rng.StringSeed}");
        if (!recent.Remove(run, out var entries) || entries == null) entries = [];
        if (!entries.Add(key)) return false;
        var updated = recent.TakeLast(15).ToDictionary();
        updated.Add(run, entries);
        return WriteHistory("started", updated);
    }

    internal static bool CanOpen(Player owner) => ManualActions.Writable(owner) &&
        RunManager.Instance is { IsCleaningUp: false } session && session.DebugOnlyGetState() == owner.RunState &&
        CombatManager.Instance is not { IsInProgress: true, IsOverOrEnding: false } && NOverlayStack.Instance != null &&
        ActiveScreenContext.Instance.GetCurrentScreen() is NRestSiteRoom or NEventRoom or NRewardsScreen or GardenView
            or HBRGOSakiMod.Core.Nodes.Events.NLibraryEvent;

    internal static void Enqueue(Player player, string key, string actor, Backdrop stage, Speech[] lines)
    {
        if (NRun.Instance is not { } root) return;
        string path = "UpgradeStories" + player.NetId;
        var manager = root.GetNodeOrNull<PresentationStories>(path);
        if (manager == null)
        {
            manager = new PresentationStories { Name = path };
            root.AddChild(manager);
        }
        if (manager.started.Contains(key) || manager.queue.Any(s => s.Key == key)) return;
        manager.queue.Enqueue(new(player, key, actor, stage, lines));
        manager.SetProcess(true);
    }

    public override void _Process(double delta)
    {
        while (queue.TryPeek(out var show))
        {
            var mode = HBRGOSakiConfig.MemoryGardenUpgradeStoryPlayback;
            if (!show.Current || show.Key is not { } key || mode == HbrMemoryGardenStoryPlayback.Off ||
                mode == HbrMemoryGardenStoryPlayback.UnseenOnly && Seen.Value?.Contains(key) != false)
            {
                queue.Dequeue();
                continue;
            }
            if (!CanOpen(show.Owner) || NDevConsole.Instance is { Visible: true }) return;
            queue.Dequeue();
            if (!Begin(show.Owner, key)) continue;
            NOverlayStack.Instance!.Push(new PresentationReader { ShowData = show });
            return;
        }
        SetProcess(false);
    }
}

public partial class PresentationReader : Control, IOverlayScreen, IScreenContext
{
    internal Showing ShowData { get; init; } = null!;
    private Control dialogue = null!, plate = null!, thumbnail = null!;
    private StoryEffectsStage stage = null!;
    private Label speaker = null!, body = null!, pageIndex = null!, caption = null!;
    private Button next = null!;
    private readonly Dictionary<string,AudioStreamPlayer> channels = [];
    private int lineIndex, instruction, part;
    private string[] parts = [];
    private float elapsed, wait;
    private bool advancing, confirmation, speaking;
    private Direction? overlay;
    private Speech LineData => ShowData.Lines[lineIndex];
    private bool Foreground => IsVisibleInTree() && NOverlayStack.Instance?.Peek() == this &&
        NDevConsole.Instance is not { Visible: true } && ActiveScreenContext.Instance.IsCurrent(this);
    public Control DefaultFocusedControl => next;
    public NetScreenType ScreenType => NetScreenType.Room;
    public bool UseSharedBackstop => false;

    public override void _Ready()
    {
        var board = Board(this,Colors.Black);
        var canvas = At(board,new Control { Scale = Vector2.One*1.2f },new(0,0,1600,900));
        stage = At(canvas,new StoryEffectsStage(),new(0,0,1600,900));
        dialogue = At(canvas,new Control(),new(0,0,1600,900));
        (plate,speaker,body) = StoryChrome.Dialogue(dialogue);
        thumbnail = At(dialogue,new Control(),new(0,0,1600,900));
        pageIndex = Line(dialogue,"",new(50,856,166,40),21,Blush,true);
        var strip = Plate(canvas,new(36,28,382,48),new("07091296"),Colors.Transparent,16);
        Line(strip,ShowData.Name+Tr("  ·  记忆之庭","  ·  Memory Garden"),new(10,4,362,40),20,Colors.White,true);
        Keycap(canvas,Tr("跳过","Skip"),new(1360,10,220,88),Close);
        next = Hit(canvas,new(0,100,1600,800),Continue);
        caption = Line(next,"",new(1340,735,236,56),26,Blush,true,true);
        StartLine();
    }

    private bool VoicePlaying => channels.TryGetValue("voice",out var voice) && GodotObject.IsInstanceValid(voice) && voice.Playing;
    private void Replace(string channel,string key,float volume=1,float fadeOut=0,float fadeIn=0)
    {
        if (channels.Remove(channel,out var previous) && GodotObject.IsInstanceValid(previous))
        {
            if (fadeOut <= 0) previous.QueueFree();
            else
            {
                var release = previous.CreateTween();
                release.TweenProperty(previous,"volume_db",-65f,fadeOut);
                release.TweenCallback(Callable.From(previous.QueueFree));
            }
        }
        if (PresentationCue.Play(this,key,volume,channel != "voice") is not { } audio) return;
        channels[channel] = audio;
        if (fadeIn > 0)
        {
            float volumeDb = audio.VolumeDb;
            audio.VolumeDb = -65;
            audio.CreateTween().TweenProperty(audio,"volume_db",volumeDb,fadeIn);
        }
    }

    private void StartLine()
    {
        Replace("voice","");
        stage.Speak("",false);
        advancing = true;
        speaking = confirmation = false;
        overlay = null;
        instruction = 0;
        elapsed = wait = 0;
        caption.Text = "";
        dialogue.Hide();
        if (LineData.Direction?.Any(d => d.Op == "scene") != true)
            stage.Scene(LineData,ShowData.Backdrop,lineIndex == 0);
        Direct();
    }

    private void Direct()
    {
        var script = LineData.Direction ?? [];
        while (instruction < script.Length)
        {
            var command = script[instruction++];
            switch (command.Op)
            {
                case "scene": stage.Scene(LineData,ShowData.Backdrop,lineIndex == 0); break;
                case "bgm": case "env":
                    Replace(command.Op,command.Cue,command.Volume,command.FadeOut,command.FadeIn); break;
                case "bgmStop": case "stopBgm": Replace("bgm","",fadeOut:command.FadeOut); break;
                case "envStop": case "stopEnv": Replace("env","",fadeOut:command.FadeOut); break;
                case "se": PresentationCue.Play(this,command.Cue,command.Volume); break;
                case "voice": Replace("voice",command.Voice,command.Volume); break;
                default:
                    if (command.Op is "cutIn" or "miniCutIn" or "showBlackTextInMiddle")
                    {
                        overlay = command;
                        confirmation = command.Op != "cutIn";
                        caption.Text = confirmation ? "▼" : "";
                        if (!string.IsNullOrEmpty(command.Voice)) Replace("voice",command.Voice,command.Volume);
                    }
                    else if (command.Op is "bubbleAngerAsync" or "bubbleTalkAsync")
                        PresentationCue.Play(this,command.Voice,command.Volume);
                    if (command.Op is "showEffectLineWork" or "bubbleSeActNoWait")
                        PresentationCue.Play(this,command.Cue,command.Volume);
                    wait = stage.Execute(command);
                    if (wait > 0 || overlay != null) return;
                    break;
            }
        }
        advancing = false;
        StoryChrome.Nameplate(plate,speaker,LineData.Speaker);
        pageIndex.Text = $"{lineIndex+1} / {ShowData.Lines.Length}";
        Clear(thumbnail);
        if (StoryEffectsStage.Picture(LineData.PortraitFor(ShowData.Backdrop)) is { } face)
            StoryStage.Portrait(thumbnail,face,LineData.PortraitLayout ?? ShowData.Backdrop.PortraitLayout ?? new());
        body.AddThemeColorOverride("font_color",LineData.Kind == "thought" ? new Color("e0ecff") : Colors.White);
        parts = Playback.Split(LineData.Text.Replace("\r",""),text => StoryStage.Fits(body,text)).ToArray();
        ShowPart(0);
        if (!string.IsNullOrEmpty(LineData.Voice)) Replace("voice",LineData.Voice);
        speaking = VoicePlaying;
        stage.Speak(LineData.Speaker,speaking);
    }

    // A wrapped line advances without replaying the line's effects or restarting the voice.
    private void ShowPart(int index)
    {
        part = index;
        elapsed = 0;
        body.Text = parts.Length == 0 ? "" : parts[part];
        body.VisibleCharacters = 0;
        dialogue.Visible = parts.Length > 0;
        caption.Text = lineIndex+1 == ShowData.Lines.Length && part+1 >= parts.Length ? Tr("结束  ◆","End  ◆") : "▼";
    }

    public override void _Process(double delta)
    {
        if (!ShowData.Current)
        {
            if (NOverlayStack.Instance?.Peek() == this) NOverlayStack.Instance.Remove(this);
            return;
        }
        if (!Foreground || lineIndex >= ShowData.Lines.Length) return;
        if (advancing)
        {
            wait -= (float)delta;
            if (wait > 0 || confirmation) return;
            if (overlay is { } current)
            {
                if (current.Op == "miniCutIn" && VoicePlaying) return;
                wait = current.Op == "showBlackTextInMiddle" ? current.FadeOut : .3f;
                stage.Dismiss(wait);
                overlay = null;
                return;
            }
            Direct();
            return;
        }
        if (speaking && !VoicePlaying) { speaking = false; stage.Speak("",false); }
        elapsed += (float)delta;
        if (!dialogue.Visible && !VoicePlaying) { Continue(); return; }
        if (body.VisibleRatio < 1) body.VisibleCharacters = Math.Min(body.GetTotalCharacterCount(),(int)(elapsed*34));
    }

    public override void _Input(InputEvent input)
    {
        if (!Foreground || !ShowData.Current) return;
        if (input.IsActionPressed("ui_cancel") || input is InputEventKey { Pressed:true, Echo:false, Keycode:Key.Escape }
            or InputEventJoypadButton { Pressed:true, ButtonIndex:JoyButton.B })
        {
            GetViewport().SetInputAsHandled();
            Close();
        }
        else if (input is InputEventKey { Pressed:true,Echo:false, Keycode:Key.Enter or Key.KpEnter or Key.Space })
        {
            GetViewport().SetInputAsHandled();
            Continue();
        }
    }

    private void Continue()
    {
        if (!Foreground || !ShowData.Current || lineIndex >= ShowData.Lines.Length) return;
        if (advancing)
        {
            if (confirmation) confirmation = false;
            else wait = 0;
            return;
        }
        if (dialogue.Visible && body.VisibleRatio < 1) { body.VisibleRatio = 1; return; }
        if (part+1 < parts.Length) { ShowPart(part+1); return; }
        if (++lineIndex >= ShowData.Lines.Length) Close();
        else StartLine();
    }
    private void Close()
    {
        if (!Foreground) return;
        if (ShowData.Current && ShowData.Key is { } key) PresentationStories.Watched(key);
        NOverlayStack.Instance!.Remove(this);
    }
    public void AfterOverlayOpened() { }
    public void AfterOverlayClosed() => QueueFree();
    public void AfterOverlayHidden() { Hide(); ProcessMode = ProcessModeEnum.Disabled; }
    public void AfterOverlayShown() { ProcessMode = ProcessModeEnum.Inherit; Show(); }
}
