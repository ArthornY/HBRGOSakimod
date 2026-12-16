using System.Text.Json;
using Godot;
using HBRGOSakiMod.ThirtyA;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib.Interactions.RightClick;
using STS2RitsuLib.Networking.ManagedActions;
using static HBRGOSakiMod.Runtime.GardenArt;

namespace HBRGOSakiMod.Runtime;

internal static class ThirtyAInventory
{
    private static readonly RitsuLibManagedNetActionDescriptor<Training> Command = new(
        "HBRGOSakiMod", "thirty_a_training", msg => JsonSerializer.SerializeToUtf8Bytes(msg),
        bytes => bytes.Length <= 16384 && JsonSerializer.Deserialize<Training>(bytes) is { Valid:true } input
            ? input : throw new InvalidDataException("Invalid training request"),
        ctx => Apply(ctx.Player, ctx.Message), GameActionType.NonCombat);

    private sealed class Open : IModRightClickHandler
    {
        public int Priority => 110;
        public bool TryHandle(ModRightClickContext context)
        {
            if (context.Model is not MomentOfReign book || !book.IsMutable || book.Owner != context.Player ||
                NOverlayStack.Instance is not { } stack || stack.Peek() is ThirtyAOverlay) return false;
            stack.Push(new ThirtyAOverlay { Book = book });
            return true;
        }
    }

    internal static void Register()
    {
        RitsuLibManagedNetActions.Register(Command);
        ModRightClickRegistry.Register(new Open());
    }
    internal static string Title(PhantomEntry entry) =>
        (ThirtyABridge.Find(entry.Monster)?.Title.GetFormattedText() ?? entry.Monster) + $"  Lv.{entry.Level}";
    internal static string NameOf(string key) => ThirtyABridge.Find(key)?.GetType().Name ?? key;
    internal static string Effect(Fusion effect) =>
        (ThirtyABridge.Find(effect.Data.Name)?.Title.GetFormattedText() ?? effect.Data.Name) + $" ×{effect.Count}  {effect.Value():0.##}" +
        (effect.Value(true) > 0 ? $" / {effect.Value(true):0.##}" : "");
    internal static string Stats(PhantomEntry entry, MomentOfReign book) =>
        $"经验 {entry.Progress}/{entry.Cost}    生命 {book.Health(entry.Serial)?.ToString("0") ?? "满"}    素材经验 {entry.Value}\n" +
        $"伤害 +{entry.Attack:0.#}%    减伤 {entry.Defense:0.#}%    出目 +{entry.Roll:0.#}\n" +
        $"强化 {entry.Effects.Count}/{entry.Slots}   " + string.Join("  ", entry.Effects.Values.Select(Effect));

    internal static bool CanTrain(MomentOfReign book) => !book.IsMelted && book.Live == null &&
        CombatManager.Instance?.IsInProgress != true && !book.Owner.Creature.IsDead;

    internal static void Request(MomentOfReign book, Training input)
    {
        var player = book.Owner;
        if (!CanTrain(book) || !ManualActions.Writable(player)) return;
        var manager = RunManager.Instance;
        if (!RitsuLibManagedNetActions.Request(manager, Command, input, player.NetId)
            && manager?.NetService?.Type is not (NetGameType.Host or NetGameType.Client)
            && player.RunState.Players.Count == 1) _ = Apply(player, input);
    }

    private static Task Apply(Player player, Training input)
    {
        if (ThirtyABridge.Relic(player) is { } book && CanTrain(book)
            && input.Apply(book.Entries, NameOf, book.Ticket, !book.HasUsedFullUpgradeInheritance, out bool spent) is { } next)
        {
            book.Save(next);
            book.HasUsedFullUpgradeInheritance |= spent;
            book.Flash();
        }
        return Task.CompletedTask;
    }
}

public partial class ThirtyAOverlay : Control, IOverlayScreen, IScreenContext
{
    internal MomentOfReign Book { get; set; } = null!;
    private enum Page { List, Inspect, Materials }
    private Page page;
    private int target;
    private readonly List<int> donors = [];
    private readonly HashSet<int> skip = [];
    private bool devour;
    private Control content = null!;
    private Control back = null!;
    private ScrollContainer? scroll;
    private ScrollContainer? effectsScroll;
    private int lastListPosition;
    private bool Writable => ManualActions.Writable(Book.Owner) && ThirtyAInventory.CanTrain(Book);
    private const string FusionButton = "black_birthday/ButtonFirst", DevourButton = "black_birthday/ButtonDevour";
    public NetScreenType ScreenType => NetScreenType.Room;
    public bool UseSharedBackstop => false;
    public Control DefaultFocusedControl => back ?? this;
    public void AfterOverlayOpened() { }
    public void AfterOverlayClosed() => QueueFree();
    public void AfterOverlayHidden() => Visible = false;
    public void AfterOverlayShown() => Visible = true;

    public override void _Ready()
    {
        var scene = Board(this,new("100a20"));
        Image(scene,"DimensionNightSky",new(0,0,1920,1080));
        At(scene,new ColorRect { Color = new("10062287") },new(0,0,1920,1080));
        Spin(Image(scene,"DimentionEffectLine",new(632,72,1015,1015),.45f),224);
        Spin(Image(scene,"DimentionEffect01",new(820,260,640,640),.3f),-140);
        Image(scene,"DencyoEffect03",new(0,0,1920,1080),.32f,true);
        Image(scene,"DencyoEffect04",new(0,0,1920,1080),.25f,true);
        back = Back(scene,Return);
        Keycap(scene,"×",new(1776,96,104,104),Close,"ButtonFourthCircle");
        Image(scene,"MordaTitleLineEdge",new(168,182,720,10));
        content = At(scene,new Control(),new(0,0,1920,1080));
        Refresh();
    }

    private void Close()
    {
        if (NOverlayStack.Instance?.Peek() == this) NOverlayStack.Instance.Remove(this);
    }
    private void Return()
    {
        if (page == Page.List) { Close(); return; }
        donors.Clear();
        skip.Clear();
        page = page == Page.Materials ? Page.Inspect : Page.List;
        Refresh(page == Page.List ? lastListPosition : 0);
    }
    public override void _Input(InputEvent e)
    {
        if (e is InputEventKey { Pressed:true, Echo:false, Keycode:Key.Escape } && NOverlayStack.Instance?.Peek() == this)
        {
            GetViewport().SetInputAsHandled();
            Return();
        }
    }

    private void Refresh(int position = 0)
    {
        GardenArt.Clear(content);
        scroll = null;
        var list = Book.Entries;
        var subject = list.FirstOrDefault(e => e.Serial == target);
        if (subject == null) page = Page.List;
        bool choosing = page == Page.Materials;
        string headline = page switch
        {
            Page.List => Tr("幻影召唤列表","Phantom roster"),
            Page.Inspect => ThirtyAInventory.Title(subject!),
            _ => devour ? Tr("吞噬","Devour") : Tr("融合","Fusion")
        };
        Line(content,headline,new(168,92,1180,62),44,Colors.White,false,true);
        Line(content,page == Page.List ? "PHANTOM ROSTER" : choosing ? "SELECT MATERIALS" : "PHANTOM DATA",
            new(172,152,650,26),18,Blush);
        string description = page switch
        {
            Page.List => Tr("查看幻影的能力、经验与强化效果。","Select a phantom to view its stats and enhancements."),
            Page.Inspect => Writable ? Tr("选择培养方式。","Choose a training method.") : Tr("战斗中只能查看幻影。","Read-only during combat."),
            _ => devour ? Tr("吞噬素材获得双倍经验。","Consume materials for double experience.")
                : Tr("融合素材获得经验并继承强化。","Fuse materials to gain experience and inherit enhancements.")
        };
        Line(content,description,new(170,196,1280,52),22,Blush);
        var count = Plate(content,new(1440,108,284,66),Dusk,Blush,33);
        Image(count,"IconDimensionBattleStar",new(12,4,58,58),1,true);
        Line(count,Tr("幻影  ","Phantoms  ")+list.Length,new(70,0,192,66),24,Colors.White,true);
        if (page == Page.Inspect) { Details(subject!,list.Length); return; }
        if (list.Length == 0)
        {
            Line(content,Tr("本局尚未击败可召唤的怪物。","No summonable monsters defeated yet."),
                new(160,400,1600,150),29,Blush,true);
            return;
        }
        var pool = list.Where(e => !choosing || e.Serial != target).ToArray();
        int columns = choosing ? 5 : 7;
        int spacing = choosing ? 215 : 246;
        int height = choosing ? 285 : 314;
        var grid = Scroll(content,new(86,252,columns*spacing+24,choosing ? 649 : 784),
            28+height*((pool.Length+columns-1)/columns));
        scroll = grid.GetParent<ScrollContainer>();
        if (position > 0) scroll.SetDeferred("scroll_vertical",position);
        for (int i=0;i<pool.Length;i++)
        {
            var entry = pool[i];
            int serial = entry.Serial;
            bool active = Book.ActiveRosterEntryId == serial;
            var medal = RosterMedal.Create(grid,new(4+i%columns*spacing,12+i/columns*height),entry,
                choosing ? 160 : 190,active,choosing,donors.Contains(serial), () =>
                {
                    if (!choosing)
                    {
                        lastListPosition = scroll.ScrollVertical;
                        target = serial;
                        page = Page.Inspect;
                        Refresh();
                        return;
                    }
                    if (!donors.Remove(serial) && donors.Count < 1024) donors.Add(serial);
                    skip.Clear();
                    Refresh(scroll.ScrollVertical);
                });
            medal.TooltipText = ThirtyAInventory.Title(entry)+"\n"+ThirtyAInventory.Stats(entry,Book);
        }
        if (choosing) Materials(list,subject!,pool);
    }

    private void Details(PhantomEntry entry,int count)
    {
        var card = Plate(content,new(120,264,716,698),Dusk,new("e59ac68f"),32);
        RosterMedal.Create(card,new(155,123),entry,352,Book.ActiveRosterEntryId == target,false,false,null);
        var details = Plate(content,new(884,264,910,520),Dusk,new("e59ac68f"),32);
        Line(details,ThirtyAInventory.Title(entry),new(40,18,825,68),32,Blush,false,true);
        Body(details,ThirtyAInventory.Stats(entry,Book),new(40,100,825,135),23,Colors.White,true);
        var effects = Scroll(details,new(32,248,846,244),Math.Max(1,entry.Effects.Count)*50);
        int index=0;
        foreach (var effect in entry.Effects.Values)
            Line(effects,ThirtyAInventory.Effect(effect),new(16,50*index++,790,48),21,Blush);
        if (index == 0) Line(effects,Tr("暂无强化效果","No enhancements"),new(16,0,790,48),21,Blush);
        void Start(bool eat)
        {
            devour = eat;
            page = Page.Materials;
            Refresh();
        }
        bool disabled = !Writable || count < 2;
        Keycap(content,Tr("融合","Fusion"),new(906,820,400,160),()=>Start(false),FusionButton,disabled);
        Keycap(content,Tr("吞噬","Devour"),new(1364,820,400,160),()=>Start(true),DevourButton,disabled);
    }

    private void Materials(PhantomEntry[] list, PhantomEntry subject, PhantomEntry[] pool)
    {
        int limit = Math.Min(1024,pool.Length);
        bool all = donors.Count == limit;
        Keycap(content,all ? Tr("取消全选","Clear all") : Tr("全选","Select all"),new(84,914,310,124),() =>
        {
            skip.Clear();
            donors.Clear();
            if (!all) donors.AddRange(pool.Take(limit).Select(entry => entry.Serial));
            Refresh(scroll!.ScrollVertical);
        },FusionButton);
        Line(content,Tr("已选素材  ","Materials  ")+donors.Count+" / "+limit,new(428,932,480,80),24,Blush);
        var plan = new Training(target,donors.ToArray(),devour,skip.Order().ToArray());
        var candidate = plan.Preview(list,ThirtyAInventory.NameOf,Book.Ticket,!Book.HasUsedFullUpgradeInheritance,out bool spent);
        var result = candidate ?? subject;
        var sidebar = Plate(content,new(1210,250,635,654),Dusk,new("e59ac68f"),24);
        RosterMedal.Create(sidebar,new(204,18),result,170,false,false,false,null);
        Body(sidebar,ThirtyAInventory.Stats(result,Book),new(24,314,585,104),19,Colors.White,true);
        int excess = Math.Max(0,result.Effects.Count-result.Slots);
        string status = excess > 0 ? Tr("请选择要舍弃的强化  ","Discard effects  ")+skip.Count+" / "+excess
            : spent ? Tr("首次完整继承","First full inheritance") : Tr("强化效果","Enhancements");
        Line(sidebar,status,new(24,422,585,42),22,Blush);
        var effects = Scroll(sidebar,new(21,470,596,166),result.Effects.Count*52);
        effectsScroll = effects.GetParent<ScrollContainer>();
        int index = 0;
        foreach (var item in result.Effects.Values)
        {
            var line = Plate(effects,new(0,52*index++,566,46),skip.Contains(item.Id) ? new("862249") : Dusk,
                new("efb1d165"),8);
            Line(line,ThirtyAInventory.Effect(item),new(14,0,532,46),19,Colors.White);
            if (excess < 1) continue;
            var hit = Hit(line,new(0,0,566,46),() =>
            {
                if (!skip.Remove(item.Id) && skip.Count < excess) skip.Add(item.Id);
                int y = effects.GetParent<ScrollContainer>().ScrollVertical;
                Refresh(scroll!.ScrollVertical);
                effectsScroll?.SetDeferred("scroll_vertical",y);
            });
            hit.TooltipText = ThirtyAInventory.Effect(item);
        }
        Keycap(content,Tr("返回","Back"),new(1214,917,304,122),Return,FusionButton);
        Keycap(content,Tr("确认","Confirm"),new(1530,917,312,125),() =>
        {
            ThirtyAInventory.Request(Book,plan);
            Close();
        },devour ? DevourButton : FusionButton,!Writable || candidate == null || skip.Count != excess);
    }
}
