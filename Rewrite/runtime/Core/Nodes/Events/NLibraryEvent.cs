using Godot;
using HBRGOSakiMod.Runtime;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Events;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;

namespace HBRGOSakiMod.Core.Nodes.Events;

// A custom library scene can also be instantiated by a room restored from a
// fight. Reuse the same reader and native event model as the regular layout.
public sealed partial class NLibraryEvent : Control, ICustomEventNode, IScreenContext
{
    private StoryEvent? story;
    private StoryStage? reader;
    public IScreenContext CurrentScreenContext => this;
    public Control? DefaultFocusedControl => reader?.Target;

    public void Initialize(EventModel eventModel)
    {
        if (story != null) story.StateChanged -= Changed;
        story = eventModel as StoryEvent;
        if (story == null) return;
        story.StateChanged += Changed;
        Changed(story);
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        if (story != null) Changed(story);
    }

    private void Changed(EventModel model)
    {
        if (!IsInsideTree() || reader != null || story?.Displayed == null || model != story ||
            NEventRoom.Instance is not { } room || room.Layout != null) return;
        reader = new StoryStage { Model = story, Host = room };
        AddChild(reader);
        reader.Open(custom: true);
    }

    public override void _ExitTree()
    {
        if (story != null) story.StateChanged -= Changed;
    }
}
