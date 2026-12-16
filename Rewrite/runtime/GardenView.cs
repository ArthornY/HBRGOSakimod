using Godot;
using HBRGOSakiMod.Garden;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.UI;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Screens.CardLibrary;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using static HBRGOSakiMod.Runtime.GardenArt;

namespace HBRGOSakiMod.Runtime;

internal enum GardenPage { Choice, Album, Upgrade, Skills, Cannon }
internal sealed record GardenOption(int Id, string Title, string Detail, string? Icon = null,
    GardenCard? Card = null, bool Owned = false, bool Enabled = true, string? Next = null);

public partial class GardenView : Control, IOverlayScreen, IScreenContext
{
    private readonly TaskCompletionSource<int?> choice = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IReadOnlyList<GardenOption> entries = [];
    private string title = "";
    private bool mandatory;
    private GardenPage page;
    private int points;
    private GardenOption? selection;
    private Control? focus;
    private Control board = null!;
    private Control footer = null!;
    private Control? preview;
    private NCard? cardFace;
    private GardenPetals? petals;
    private readonly List<Panel> options = [];
    private bool accepting;
    public Control DefaultFocusedControl => focus ?? this;
    public NetScreenType ScreenType => NetScreenType.CardSelection;
    public bool UseSharedBackstop => false;
    internal static string Local(string key, int count = 0)
    {
        var text = new LocString("rest_site_ui", "HBR_MEMORY_GARDEN." + key);
        if (key == "subtitle") text.Add("UpgradePoints",count);
        return text.GetFormattedText();
    }

    internal static Task<int?> Pick(string title, IReadOnlyList<GardenOption> entries, bool required,
        GardenPage page = GardenPage.Choice, int points = 0)
    {
        var menu = new GardenView { title = title, entries = entries, mandatory = required, page = page, points = points };
        if (page == GardenPage.Skills && NModalContainer.Instance is { OpenModal:null } host)
            host.Add(menu);
        else if (NOverlayStack.Instance is { } stack) stack.Push(menu);
        else { menu.Free(); return Task.FromResult<int?>(null); }
        return menu.choice.Task;
    }

    public override void _Ready()
    {
        if (page == GardenPage.Cannon)
        {
            board = Board(this, new("100914cd"));
            focus = HotaruUpgrade.Draw(board,entries,points, Complete);
            return;
        }
        board = Board(this,new("e7e9fc"));
        var sky = At(board,new ColorRect(),new(0,0,1920,1080));
        sky.Material = GardenPetals.MaterialFor("backdrop");
        petals = At(board,new GardenPetals(),new(0,0,1920,1080));
        if (!mandatory)
        {
            focus = Back(board, () => Complete(null));
            Keycap(board, "×",new(1776,96,104,104), () => Complete(null),"ButtonFourthCircle");
        }
        bool album = page == GardenPage.Album;
        bool upgrading = page == GardenPage.Upgrade;
        string name = album ? Local("title") : upgrading ? Local("upgradeTitle") : title;
        Line(board,name,new(168,92,1280,64),48,Ink,false,true);
        Line(board,upgrading ? "MEMORY SUBLIMATION" : "MEMORY GARDEN",new(172,158,700,28),19,Grey);
        Image(board,"MordaTitleLineEdge",new(168,190,720,10));
        string hint = album ? Local("subtitle",points) : upgrading ? Local("upgradeSubtitle") : "";
        Line(board,hint,new(170,210,1320,34),23,Grey);
        if (album || upgrading && !mandatory)
        {
            var chip = Plate(board,new(1490,112,260,52),Glass,Rim,26);
            Image(chip,"res://images/ui/memory_garden.png",new(8,1,50,50),1,true);
            Line(chip,Tr("升级点  ","Points  ")+points,new(56,0,175,52),24,Rose,true,true);
        }
        if (album) GalleryGrid();
        else Choices();
        footer = Plate(board,new(60,932,1800,136),Glass,Rim,22);
        Refresh();
    }

    private void GalleryGrid()
    {
        var met = entries.Select(item => (CardModel)item.Card!).ToList();
        var seen = entries.Select(item => item.Card!.Actor).ToHashSet();
        var cards = met.Concat(Gallery.All.Where(memory => !seen.Contains(memory.Id))
            .Select(memory => GardenContent.Model(memory.Id).ToMutable())).ToList();
        var grid = PreloadManager.Cache.GetScene(SceneHelper.GetScenePath("cards/card_grid")).Instantiate<NCardGrid>();
        grid.ClipContents = true;
        grid.SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft);
        float width = 6 * NCard.defaultSize.X * NCardHolder.smallScale.X + 296;
        float scale = 1728 / width;
        grid.Scale = Vector2.One * scale;
        grid.Position = new(96,250);
        grid.Size = new(width,674/scale);
        var inner = grid.GetNode<Control>("%ScrollContainer");
        inner.OffsetLeft = 48;
        inner.OffsetRight = -48;
        var scroll = grid.GetNode<Control>("Scrollbar");
        scroll.OffsetLeft = -36;
        scroll.OffsetRight = -12;
        board.AddChild(grid);
        grid.Connect(NCardGrid.SignalName.HolderAltPressed, Callable.From<NCardHolder>(holder =>
        {
            int index = cards.IndexOf(holder.CardModel!);
            if (!accepting && index >= 0 && index < met.Count) NGame.Instance?.GetInspectCardScreen().Open(met,index);
        }));
        grid.Connect(NCardGrid.SignalName.HolderPressed,Callable.From<NCardHolder>(holder =>
        {
            int index = cards.IndexOf(holder.CardModel!);
            if (index < 0 || index >= met.Count || accepting) return;
            if (selection?.Card is { } previous) grid.UnhighlightCard(previous);
            selection = entries[index];
            grid.HighlightCard(holder.CardModel!);
            petals!.Sakura = selection.Card?.Actor == Member.Anon;
            Refresh();
        }));
        Callable.From(() =>
        {
            if (!GodotObject.IsInstanceValid(grid) || !grid.IsInsideTree()) return;
            grid.SetCards(cards,PileType.None,[SortingOrders.Ascending]);
            // Keep decorations outside the game's pool of recycled holders.
            var overlay = At(board,new GardenSlots { ClipContents = true },new(96,250,1728,674));
            overlay.Bind(grid,entries);
        }).CallDeferred();
    }

    private void Choices()
    {
        bool skills = page == GardenPage.Skills;
        bool upgrading = page == GardenPage.Upgrade;
        int width = upgrading ? 990 : 1690;
        var list = Scroll(board,new(96,262,width+24,648),218*entries.Count);
        if (upgrading)
        {
            preview = Plate(board,new(1130,262,700,640),Glass,Rim);
            Line(preview,Local("upgradePreviewTitle"),new(12,22,676,40),28,new("b8862a"),true,true);
            Line(preview,Local("upgradePreviewPrompt"),new(22,80,656,520),24,Grey,true);
        }
        for (int i=0; i<entries.Count; i++)
        {
            var item = entries[i];
            var row = Plate(list,new(2,218*i,width-4,198),Glass,Rim);
            options.Add(row);
            int left = 36;
            if (item.Icon != null)
            {
                Image(row,item.Icon,new(18,14,220,168),1,true);
                left = 260;
            }
            Line(row,(item.Owned ? "✓  " : "")+item.Title,new(left,12,width-left-22,46),28,
                item.Owned ? new("23946f") : Ink,false,true);
            Body(row,item.Detail,new(left,64,width-left-45,122),22,Grey,skills);
            if (skills) continue;
            var hit = Hit(row,new(0,0,width-4,198),() =>
            {
                if (accepting) return;
                if (!upgrading) { Complete(item.Id); return; }
                selection = item;
                Preview(item);
                Refresh();
            });
            focus ??= hit;
            hit.MouseEntered += () => row.SelfModulate = new(1, .95f, .99f);
            hit.MouseExited += () => row.SelfModulate = Colors.White;
        }
    }

    private void Preview(GardenOption item)
    {
        var original = item.Card!;
        var model = (GardenCard)GardenContent.Model(original.Actor).ToMutable();
        model.Owner = original.Owner;
        model.Rita = original.Rita;
        model.LastingPlays = original.LastingPlays;
        model.ProposalStage = original.ProposalStage;
        model.InMarriageVote = original.InMarriageVote;
        model.ApplyOrder([..original.UpgradeEffectOrder.Take(original.CurrentUpgradeLevel),item.Id]);
        if (cardFace == null)
        {
            cardFace = NCard.Create(model);
            if (cardFace == null) return;
            preview!.GetChild<Label>(1).Hide();
            preview.AddChild(cardFace);
            cardFace.Position = new(350,346);
            cardFace.Scale = Vector2.One*Math.Min(1,540/NCard.defaultSize.Y);
            var edge = NCard.defaultSize*cardFace.Scale/2;
            var reflection = At(preview,new ColorRect(),new(350-edge.X,346+edge.Y,edge.X*2,70));
            reflection.Material = GardenPetals.MaterialFor("reflection");
        }
        else cardFace.Model = model;
        cardFace.UpdateVisuals(PileType.None,CardPreviewMode.Normal);
        petals!.Sakura = original.Actor == Member.Anon;
        for (int i=0;i<options.Count;i++)
            options[i].AddThemeStyleboxOverride("panel",entries[i] == item
                ? Fill(new("fff3fbf6"),Rose) : Fill(Glass,Rim));
    }

    private void Refresh()
    {
        GardenArt.Clear(footer);
        if (!mandatory) Keycap(footer, Local("cancel"),new(1090,2,330,132),() => Complete(null));
        if (page is not (GardenPage.Album or GardenPage.Upgrade)) return;
        bool upgrade = page == GardenPage.Upgrade;
        var item = selection;
        string name = item?.Title ?? Local(upgrade ? "upgradeChoosePrompt" : entries.Count == 0 ? "empty" : "choosePrompt");
        string label = upgrade ? "upgradeConfirm" : item == null ? "confirm" : item.Owned ? "upgrade" : "obtain";
        Line(footer,name,new(28,16,1040,36),26,Ink,false,true);
        Line(footer,upgrade ? title : item == null ? "" : item.Detail.Split('\n')[0],new(28,58,1040,32),22,Rose);
        Line(footer,Local(upgrade ? mandatory ? "upgradeNotice" : "upgradePointNotice" : "actionNotice"),
            new(28,96,1040,28),18,Grey);
        Keycap(footer,Local(label),new(1440,2,330,132),() => Accept(item),disabled:item?.Enabled != true);
    }

    private void Accept(GardenOption? item)
    {
        if (accepting || item is not { Enabled:true }) return;
        if (page != GardenPage.Upgrade || cardFace == null) { Complete(item.Id); return; }
        accepting = true;
        var flash = At(preview!,new ColorRect(),new(cardFace.Position - NCard.defaultSize*cardFace.Scale/2,
            NCard.defaultSize*cardFace.Scale));
        flash.Material = GardenPetals.MaterialFor("rainbow");
        flash.PivotOffset = flash.Size/2;
        var fade = flash.CreateTween();
        var ring = flash.CreateTween();
        ring.TweenProperty(flash,"scale",Vector2.One*1.85f,.43).From(Vector2.One*.45f);
        fade.TweenProperty(flash,"modulate:a",1f,.17).From(0f);
        fade.TweenProperty(flash,"modulate:a",0f,.26);
        fade.TweenCallback(Callable.From(() => { accepting = false; Complete(item.Id); }));
    }
    private void Complete(int? selected)
    {
        if (NModalContainer.Instance?.OpenModal == this)
        {
            choice.TrySetResult(null);
            NModalContainer.Instance.Clear();
            return;
        }
        if (accepting || NOverlayStack.Instance?.Peek() != this || !choice.TrySetResult(selected)) return;
        NOverlayStack.Instance.Remove(this);
    }
    public override void _Input(InputEvent e)
    {
        if (!mandatory && IsVisibleInTree() && ActiveScreenContext.Instance.IsCurrent(this) &&
            (e.IsActionPressed("ui_cancel") || e is InputEventKey { Pressed:true, Echo:false, Keycode:Key.Escape }
                or InputEventJoypadButton { Pressed:true, ButtonIndex:JoyButton.B }))
        {
            GetViewport().SetInputAsHandled();
            Complete(null);
        }
    }
    public override void _ExitTree() => choice.TrySetResult(null);
    public void AfterOverlayOpened()
    {
        CreateTween().TweenProperty(this,"modulate:a",1f,.18).From(0f);
    }
    public void AfterOverlayClosed() { choice.TrySetResult(null); QueueFree(); }
    public void AfterOverlayHidden() => Visible = false;
    public void AfterOverlayShown() => Visible = true;
}
