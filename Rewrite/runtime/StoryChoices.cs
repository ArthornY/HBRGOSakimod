using Godot;
using HBRGOSakiMod.Garden;
using HBRGOSakiMod.Story;
using MegaCrit.Sts2.Core.Runs;
using static HBRGOSakiMod.Runtime.ManualStyle;

namespace HBRGOSakiMod.Runtime;

public partial class StoryStage
{
    private readonly Dictionary<int, Label> voteLabels = [];
    private double voteTimer;
    private bool GroupVote => Model.IsShared && Model.Owner?.RunState.Players.Count > 1;

    private void RefreshVotes(double delta)
    {
        if (voteLabels.Count == 0 || (voteTimer -= delta) > 0 || !GroupVote || Model.IsFinished) return;
        voteTimer = .2;
        var sync = RunManager.Instance.EventSynchronizer;
        var players = Model.Owner!.RunState.Players;
        foreach (var (index, label) in voteLabels)
        {
            int votes = players.Count(p => sync.GetPlayerVote(p) == index);
            label.Text = $"{votes} / {players.Count}";
        }
    }

    private Button Action(string text, System.Action pressed, float x, float y, float w, float h,
        bool disabled = false, bool selected = false)
    {
        var owner = view;
        int revision = view.Revision;
        void Handle()
        {
            if (Active() && owner == view && view.Revision == revision && !owner.Submitted) pressed();
        }
        var button = Place(ActionButton(options, text, Handle, disabled, selected), x, y, w, h);
        button.AddThemeFontSizeOverride("font_size", 27);
        if (!disabled) Target ??= button;
        return button;
    }

    private bool ShowFace(string path)
    {
        if (Artwork(path) is not { } art) return false;
        if (path.EndsWith("/hbrgo_saki_normal.png", StringComparison.Ordinal))
        {
            var dimensions = art.GetSize();
            art = new AtlasTexture
            {
                Atlas = art, Region = new(dimensions * new Vector2(.4f, .02f), dimensions * new Vector2(.31f, .282f))
            };
        }
        var mask = Mask(options, -275, -75, 789, 1050, 394);
        Image(mask, art, 275, 75, 535, 900).StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered;
        return true;
    }

    private void Offer()
    {
        Layer(options, new ColorRect { Color = new("0b092396") });
        bool combined = Page.Combined && !Model.IsFinished;
        bool portrait = !combined && ShowFace(view.Current.Portrait);
        float x = portrait ? 532 : 300;
        float w = portrait ? 1063 : 1000;
        if (!Model.IsFinished && !cursor.ClaimDue && !string.IsNullOrWhiteSpace(Page.ChoicePrompt))
            Words(options, Page.ChoicePrompt, 36, x, 95, w, 100, true, true);
        if (combined)
        {
            Pairs();
            return;
        }
        if (cursor.ClaimDue && Model.CurrentOptions is [var claim])
        {
            Answer(0, claim.Title?.GetFormattedText() ?? HudStyle.Tr("领取回忆", "Claim memory"),
                claim.Description?.GetFormattedText() ?? "", x, 420, w);
            return;
        }
        if (Model.IsFinished)
        {
            string label = Model switch
            {
                ThebeginningHbrgoSaki => HudStyle.Tr("返回休息处", "Return to camp"),
                InsidethedoorHbrgoSaki => HudStyle.Tr("继续", "Continue"),
                _ => HudStyle.Tr("返回塔内", "Return to the Spire")
            };
            Answer(-1, label, "", x, 420, w);
            return;
        }
        int[] indices = view.OptionIndices.ToArray();
        for (int row = 0; row < indices.Length; row++)
        {
            int index = indices[row];
            var branch = Page.Choices[index];
            var option = Model.CurrentOptions[index];
            (float left, float top) = (indices.Length, row) switch
            {
                (2, _) => (527, 330 + 225 * row), (3, 0) => (527, 245), (3, 2) => (486, 655),
                _ => (532, 453)
            };
            string title = option.Title?.GetFormattedText() ?? branch.Text;
            Answer(index, title, Describe(index, title), portrait ? left : x, top, w);
        }
        if (view.OptionPages <= 1) return;
        void Change(int step)
        {
            if (view.Turn(step)) DrawFrame();
        }
        float mid = x + w / 2;
        Action("‹", () => Change(-1), mid - 180, 818, 80, 56, disabled: view.OptionPage == 0);
        Words(options, $"{view.OptionPage + 1} / {view.OptionPages}", 26, mid - 96, 818, 192, 56, true);
        Action("›", () => Change(1), mid + 100, 818, 80, 56, disabled: view.OptionPage + 1 >= view.OptionPages);
    }

    private string Describe(int index, string title)
    {
        var branch = Page.Choices[index];
        string info = Model.CurrentOptions[index].Description?.GetFormattedText() ?? branch.Description;
        if (info == title) info = "";
        var names = Model.Book.EncounterPreview(Page, branch).Where(Gallery.ByActor.ContainsKey)
            .Select(id => Gallery.ByActor[id].Name).ToArray();
        if (names.Length > 0)
            info = (info.Length == 0 ? "" : info + "\n") + HudStyle.Tr("登场角色　", "Appears　") + string.Join("、", names);
        return info;
    }

    private void Answer(int index, string title, string details, float x, float y, float width)
    {
        bool disabled = index >= 0 && Model.CurrentOptions[index].IsLocked;
        var button = Action("", () => Submit(index), x, y, width, AnswerLayout.Height, disabled);
        button.TooltipText = details.Length == 0 ? title : title + "\n" + details;
        var atlas = Artwork(Playback.Atlas);
        Texture2D? Pill(bool selected) => atlas == null ? Artwork(selected ? Playback.Highlight : Playback.Pill) :
            new AtlasTexture { Atlas = atlas, Region = new Rect2(1088, selected ? 1398 : 1310, 200, 88) };
        if (Pill(false) is { } normal && Pill(true) is { } highlighted)
        {
            Transparent(button);
            // The supplied pill has transparent padding and circular end caps.
            // Stretch only the middle, keeping the glow outside the clickable area.
            float scale = AnswerLayout.Height / (atlas == null ? 42 : 40);
            int pad = atlas == null ? 22 : 24;
            var image = Layer(button, new NinePatchRect
            {
                Texture = normal,
                PatchMarginLeft = atlas == null ? 47 : 44,
                PatchMarginRight = atlas == null ? 47 : 44,
                Scale = Vector2.One * scale
            }, -pad * scale, -(atlas == null ? 26 : pad) * scale, width / scale + 2 * pad, atlas == null ? 94 : 88);
            // Mouse navigation moves the same focus used by keyboard and controller.
            // Keeping a single focus owner prevents two simultaneous highlights.
            button.MouseEntered += () =>
            {
                if (!button.Disabled && Active()) button.GrabFocus();
            };
            button.FocusEntered += () =>
            {
                Target = button;
                image.Texture = highlighted;
            };
            button.FocusExited += () => image.Texture = normal;
            if (disabled) image.Modulate = new(.7f, .7f, .7f, .7f);
        }
        var layout = new AnswerLayout(width, details.Length > 0, index >= 0 && GroupVote);
        Label Line(Bounds box, string text, int size, bool wrap = false) =>
            Words(button, text, size, box.X, box.Y, box.Width, box.Height, true, wrap);
        Line(layout.Title, title, 38);
        if (layout.HasDetails) Line(layout.Details, details, 22, true);
        if (layout.HasVotes) voteLabels[index] = Line(layout.Votes, "", 21);
    }

    private void Pairs()
    {
        void Pick(bool right, int row)
        {
            if (view.Link(right, row)) DrawFrame();
        }
        const int top = 222, stride = 133;
        var rightOptions = new List<Button>();
        for (int row = 0; row < 3; row++)
        {
            int cell = row, y = top + row * stride;
            Action(Page.ChoiceLeft![row], () => Pick(false, cell), 212, y, 437, 96, selected: view.Left == row);
            rightOptions.Add(Action(Page.ChoiceRight![row], () => Pick(true, cell), 951, y, 437, 96,
                disabled: !view.Left.HasValue, selected: view.Right == row));
        }
        if (view.Left is int left) Target = rightOptions[left];
        if (view.Combination is int index)
        {
            var connector = new Line2D { Width = 6, DefaultColor = Cyan, Antialiased = true };
            options.AddChild(connector);
            connector.AddPoint(new(649, top + 48 + stride * view.Left!.Value));
            connector.AddPoint(new(951, top + 48 + stride * view.Right!.Value));
            string title = Page.Choices[index].Text;
            Words(options, title, 35, 200, 608, 1200, 60, true);
            Words(options, Describe(index, title), 25, 200, 674, 1200, 75, true, true);
            if (GroupVote) voteLabels[index] = Words(options, "", 24, 1135, 745, 100, 70, true);
        }
        Action(HudStyle.Tr("重来", "Reset"), () =>
        {
            if (view.ResetLink()) DrawFrame();
        }, 406, 774, 354, 98, disabled: !view.Left.HasValue);
        var confirm = Action(HudStyle.Tr("就是它了！！", "Confirm"), () =>
        {
            if (view.Combination is int selected) Submit(selected);
        }, 846, 774, 354, 98, disabled: view.Combination is not int selected || Model.CurrentOptions[selected].IsLocked);
        if (!confirm.Disabled) Target = confirm;
    }
}
