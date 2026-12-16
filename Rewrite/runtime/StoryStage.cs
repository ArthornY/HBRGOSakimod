using Godot;
using HarmonyLib;
using HBRGOSakiMod.Story;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Events;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Runs;

namespace HBRGOSakiMod.Runtime;

[HarmonyPatch]
internal static class StoryScreen
{
    private const string NodeName = "HbrStoryStage";

    [HarmonyPatch(typeof(NEventRoom), nameof(NEventRoom.Create)), HarmonyPostfix]
    private static void Register(NEventRoom __result, EventModel eventModel, bool isPreFinished)
    {
        if (eventModel is not StoryEvent story || __result == null || isPreFinished && story is not InsidethedoorHbrgoSaki) return;
        var room = __result;
        void Cancel()
        {
            room.TreeExiting -= Cancel;
            story.StateChanged -= Resume;
        }
        void Resume(EventModel model)
        {
            if (model != story || story.Displayed == null) return;
            Cancel();
            Connect();
        }
        void Connect()
        {
            room.Ready -= Connect;
            if (room.Layout == null || room.HasNode(NodeName)) return;
            if (story.Displayed == null)
            {
                // Some resumed event rooms are created before EventModel.Resume.
                room.TreeExiting += Cancel;
                story.StateChanged += Resume;
                return;
            }
            var stage = new StoryStage { Name = NodeName, Model = story, Host = room };
            try
            {
                room.AddChild(stage);
                stage.Open();
            }
            catch (Exception error) { stage.Fallback(error); }
        }
        if (room.IsNodeReady()) Connect();
        else room.Ready += Connect;
    }

    [HarmonyPatch(typeof(NEventRoom), nameof(NEventRoom.DefaultFocusedControl), MethodType.Getter), HarmonyPrefix]
    private static bool Focus(NEventRoom __instance, ref Control __result)
    {
        if (__instance.GetNodeOrNull<StoryStage>(NodeName) is not { Visible: true, Target: { } button } ||
            !GodotObject.IsInstanceValid(button) || !button.IsVisibleInTree()) return true;
        __result = button;
        return false;
    }
}

/// <summary>The native event still owns voting, choice history, rewards and room transitions.
/// This child of the event room is replaced along with the room, including on camp return.</summary>
public partial class StoryStage : Control
{
    internal NEventRoom Host { get; init; } = null!;
    internal StoryEvent Model { get; init; } = null!;
    internal Button? Target { get; private set; }
    private NEventLayout? native;
    private bool wasVisible, hadInput, live, focused;
    private Reading cursor = null!;
    private int version;
    private Playback view = null!;
    private Scene Page => cursor.Current;
    private bool Current => cursor == Model.Displayed && version == cursor.Version;
    private bool Active()
    {
        if (!live || !IsVisibleInTree() || Model.Suspended || !Current ||
            NEventRoom.Instance is { } room && room != Host ||
            RunManager.Instance is not { IsCleaningUp: false } || NOverlayStack.Instance?.ScreenCount > 0) return false;
        var screen = ActiveScreenContext.Instance?.GetCurrentScreen();
        return screen == null || ReferenceEquals(screen, Host) || ReferenceEquals(screen, native) ||
            screen is Node node && Host.IsAncestorOf(node);
    }

    internal void Open(bool custom = false)
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        ClipContents = true;
        Build();
        Resized += Fit;
        Fit();
        LoadPage();
        if (custom) { live = true; return; }
        native = Host.Layout ?? throw new InvalidOperationException("Missing event layout");
        wasVisible = native.Visible;
        hadInput = native.IsProcessingInput();
        native.SetProcessInput(false);
        native.Hide();
        live = true;
    }

    private void LoadPage()
    {
        cursor = Model.Displayed!;
        version = cursor.Version;
        view = new Playback(Model.Book.Presentation, Page, Fits, cursor.ClaimDue, cursor.Claimed);
        DrawFrame();
    }

    private void Restore()
    {
        live = false;
        Target = null;
        Resized -= Fit;
        if (native != null && GodotObject.IsInstanceValid(native) && !native.IsQueuedForDeletion())
        {
            native.Visible = wasVisible;
            native.SetProcessInput(hadInput);
        }
        native = null;
    }

    internal void Fallback(Exception exception)
    {
        Restore();
        GD.PushWarning("[HBRGOSakiMod] Story presentation unavailable. " + exception.Message);
        Hide();
        QueueFree();
    }

    public override void _ExitTree()
    {
        Restore();
        textures.Clear();
    }

    public override void _Process(double delta)
    {
        if (!live) return;
        try
        {
            if (Model.InCombat)
            {
                Hide();
                focused = false;
                return;
            }
            if (Model.Suspended || Model.Displayed == null) return;
            if (!Visible) Show();
            if (!Current) LoadPage();
            bool active = Active() && DisplayServer.WindowIsFocused();
            if (active && !focused && Target is { Disabled: false }) Target.GrabFocus();
            focused = active;
            if (!active) return;
            if (fade < 1) Fade(delta);
            if (view.AtOptions) { RefreshVotes(delta); return; }
            int prior = view.Revision;
            if (view.Tick(delta, Input.IsKeyPressed(Key.Ctrl))) Refresh(prior);
        }
        catch (Exception problem) { Fallback(problem); }
    }

    private void Refresh(int prior)
    {
        if (prior == view.Revision) Reveal();
        else DrawFrame();
    }

    private void Advance()
    {
        if (!Active()) return;
        int prior = view.Revision;
        if (view.Next()) Refresh(prior);
    }

    private void Back()
    {
        if (Active() && view.Back()) DrawFrame();
    }

    public override void _Input(InputEvent input)
    {
        if (input is not InputEventKey { Pressed: true, Echo: false } key || !Active()) return;
        if (key.Keycode == Key.Backspace) Back();
        else if (!view.AtOptions && key.Keycode is Key.Space or Key.Enter or Key.KpEnter &&
            GetViewport().GuiGetFocusOwner() != previous) Advance();
        else return;
        GetViewport().SetInputAsHandled();
    }

    private void Submit(int index)
    {
        if (!Active() || !view.AtOptions || Model.IsFinished != (index == -1) ||
            index >= 0 && (index >= Model.CurrentOptions.Count || Model.CurrentOptions[index].IsLocked)) return;
        var sync = RunManager.Instance.EventSynchronizer;
        if (sync.GetLocalEvent() != Model || !view.Submit(view.Revision, index)) return;
        foreach (var item in options.GetChildren().OfType<Button>()) item.Disabled = true;
        Target = null;
        if (index == -1)
        {
            TaskHelper.RunSafely(Leave(view));
            return;
        }
        try { sync.ChooseLocalOption(index); }
        catch (Exception problem) { Retry(view, problem); }
    }

    private async Task Leave(Playback origin)
    {
        try
        {
            await NEventRoom.Proceed();
            // Ordinary event rooms may be redisplayed if the player closes the map.
            if (Model is not (ThebeginningHbrgoSaki or InsidethedoorHbrgoSaki)) Retry(origin, null);
        }
        catch (Exception problem) { Retry(origin, problem); }
    }

    private void Retry(Playback origin, Exception? error)
    {
        if (error != null) GD.PushWarning("[HBRGOSakiMod] Story action failed. " + error.Message);
        if (!live || origin != view || !Current || !GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
        origin.Retry();
        DrawFrame();
    }
}
