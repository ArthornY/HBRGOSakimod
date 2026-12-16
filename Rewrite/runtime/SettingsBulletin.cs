using Godot;
using HarmonyLib;
using HBRGOSakiMod.Settings;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using System.Text.Json;

namespace HBRGOSakiMod.Runtime;

[HarmonyPatch(typeof(NMainMenu), nameof(NMainMenu._Ready))]
internal static class BulletinEntry
{
    private static string Cache => Path.Combine(OS.GetUserDataDir(), "mod_configs", "HBRGOSakiMod", "page.json");
    internal static PublicPage? Last { get; private set; }

    private static void Postfix(NMainMenu __instance)
    {
        const string id = "HbrBulletin";
        if (__instance.HasNode(id)) return;
        Load();
        Button entry = null!;
        bool pending = !HBRGOSakiConfig.SeenDamageChallengeAnnouncement;
        bool Ready() => __instance.IsVisibleInTree() && ActiveScreenContext.Instance?.IsCurrent(__instance) == true &&
            NGame.Instance?.Transition?.InTransition != true && NModalContainer.Instance is { OpenModal: null } &&
            !__instance.GetTree().Root.GetChildren().OfType<Window>().Any(w => w.Visible && w.Exclusive);
        void Open()
        {
            if (!Ready()) return;
            var notice = new SettingsBulletin { ReturnTo = pending ? __instance.DefaultFocusedControl : entry };
            var host = NModalContainer.Instance!;
            host.Add(notice);
            if (host.OpenModal == notice) pending = false;
            else notice.QueueFree();
        }

        entry = HudStyle.Action("HBRGO · 公告 / NGA", Open);
        entry.Name = id;
        entry.Visible = !__instance.HasNode("SakiTitle");
        __instance.AddChild(entry);
        entry.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        entry.OffsetRight = -36;
        entry.OffsetBottom = -114;
        entry.OffsetLeft = -256;
        entry.OffsetTop = -158;
        var timer = new Godot.Timer { WaitTime = .35, Autostart = true };
        entry.AddChild(timer);
        timer.Timeout += () =>
        {
            if (!pending) { timer.QueueFree(); return; }
            Open();
        };
    }

    private static void Load()
    {
        try
        {
            if (Last != null || new FileInfo(Cache) is not { Exists: true, Length: <= 65536 }) return;
            var value = JsonSerializer.Deserialize<PublicPage>(File.ReadAllBytes(Cache));
            if (value is { Page: > 0, Author.Length: <= 48, Subject.Length: <= 110, Excerpts.Length: > 0 and <= 4 } &&
                value.Excerpts.All(e => e is { Length: <= 480 })) Last = value;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
    }

    // Invoked exclusively from the explicit refresh action in the notice.
    internal static async Task<bool> Refresh(CancellationToken token)
    {
        using var client = new System.Net.Http.HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false,
            AutomaticDecompression = System.Net.DecompressionMethods.All
        }) { Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = PublicPage.Limit };
        using var request = new FormUrlEncodedContent([new("tid", "41989465"),
            new("authorid", "62906407"), new("page", "e")]);
        try
        {
            using var response = await client.PostAsync("https://ngabbs.com/app_api.php?__lib=post&__act=list", request, token);
            if (!response.IsSuccessStatusCode ||
                PublicPage.Parse(await response.Content.ReadAsByteArrayAsync(token)) is not { } page) return false;
            token.ThrowIfCancellationRequested();
            Last = page;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Cache)!);
                File.WriteAllBytes(Cache + ".tmp", JsonSerializer.SerializeToUtf8Bytes(page));
                File.Move(Cache + ".tmp", Cache, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return true;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException) { return false; }
    }
}

public partial class SettingsBulletin : Control, IScreenContext
{
    internal Control? ReturnTo;
    private readonly CancellationTokenSource lifetime = new();
    private Button close = null!;
    private NHotkeyManager? manager;
    public Control DefaultFocusedControl => close ?? (Control)this;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        HudArt.Put(this, new ColorRect { Color = new Color("050607e6") }, default)
            .SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var backdrop = new Panel();
        backdrop.AddThemeStyleboxOverride("panel", HudStyle.Box("171922", "554354", 12));
        AddChild(backdrop);
        void Center()
        {
            backdrop.Size = (Size - new Vector2(32, 48)).Max(Vector2.One).Min(new Vector2(1040, 900));
            backdrop.Position = (Size - backdrop.Size) / 2;
        }
        Resized += Center;
        Center();
        var column = new VBoxContainer();
        backdrop.AddChild(column);
        column.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        column.OffsetLeft = column.OffsetTop = 24;
        column.OffsetRight = column.OffsetBottom = -24;
        column.AddThemeConstantOverride("separation", 14);
        var body = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var title = new Label();
        HudStyle.Text(title, 30, new Color("f0d8e9"));
        HudStyle.Text(body, 20, new Color("ece6ef"));
        body.AddThemeConstantOverride("line_spacing", 4);
        column.AddChild(title);
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        column.AddChild(scroll);
        var pages = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        pages.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(pages);
        pages.AddChild(body);
        var list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        pages.AddChild(list);
        list.AddThemeConstantOverride("separation", 10);
        foreach (var rule in Bulletin.Rules)
        {
            var card = new PanelContainer { FocusMode = FocusModeEnum.All };
            var normal = HudStyle.Box("24212b", "403747");
            var focus = HudStyle.Box("302637", "f0d8e9");
            foreach (var style in new[] { normal, focus })
            {
                style.ContentMarginTop = style.ContentMarginBottom = 13;
                style.ContentMarginLeft = style.ContentMarginRight = 19;
            }
            card.AddThemeStyleboxOverride("panel", normal);
            card.FocusEntered += () => { card.AddThemeStyleboxOverride("panel", focus); scroll.EnsureControlVisible(card); };
            card.FocusExited += () => card.AddThemeStyleboxOverride("panel", normal);
            list.AddChild(card);
            var words = new Label { Text = rule, AutowrapMode = TextServer.AutowrapMode.WordSmart };
            HudStyle.Text(words, 22, new Color("ece6ef"));
            card.AddChild(words);
        }
        var commands = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        column.AddChild(commands);

        void ShowRules()
        {
            title.Text = Bulletin.Title + " · 已截止";
            list.Show();
            body.Text = "挑战规则";
            scroll.ScrollVertical = 0;
        }
        void ShowPage(string status)
        {
            list.Hide();
            var page = BulletinEntry.Last;
            title.Text = "NGA · 楼主更新";
            body.Text = status + "\n\n" + (page == null ? "暂无本机缓存。" :
                $"{page.Subject}\n{page.Author} · 第 {page.Page} 页\n\n" + string.Join("\n\n", page.Excerpts)) +
                "\n\n点击“联网刷新”会向 ngabbs.com 读取公开帖的楼主末页，并在本机保存最近四条文字节选，供“过劳”卡面显示。";
            scroll.ScrollVertical = 0;
        }
        Button Command(string text, Action act)
        {
            var button = HudStyle.Action(text, act);
            ReportTheme.Style(button);
            button.CustomMinimumSize = new(125, 46);
            button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            commands.AddChild(button);
            return button;
        }
        var rules = Command("挑战规则", ShowRules);
        var cache = Command("本机缓存", () => ShowPage("仅显示已保存内容"));
        Button read = null!;
        read = Command("联网刷新", async () =>
        {
            if (read.Disabled) return;
            var token = lifetime.Token;
            cache.Disabled = rules.Disabled = read.Disabled = true;
            ShowPage("正在读取公开帖子…");
            bool ok = await BulletinEntry.Refresh(token);
            if (token.IsCancellationRequested || !IsInstanceValid(this)) return;
            cache.Disabled = rules.Disabled = read.Disabled = false;
            ShowPage(ok ? "已更新" : "读取失败，保留上次内容。");
        });
        read.TooltipText = "仅在点击时访问 ngabbs.com，缓存文字并用于过劳卡面。";
        close = Command("我知道了", Dismiss);
        ShowRules();
        manager = NHotkeyManager.Instance;
        manager?.AddBlockingScreen(this);
        Callable.From(() => { if (IsInstanceValid(close) && close.IsVisibleInTree()) close.GrabFocus(); }).CallDeferred();
    }

    public override void _Input(InputEvent input)
    {
        if (NModalContainer.Instance?.OpenModal != this) return;
        if (input.IsActionPressed("ui_cancel") || input is InputEventKey { Pressed: true, Keycode: Key.Escape }
            or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.B })
        {
            GetViewport().SetInputAsHandled();
            Dismiss();
        }
    }

    private void Dismiss()
    {
        if (NModalContainer.Instance is not { } host || host.OpenModal != this) return;
        try
        {
            if (!HBRGOSakiConfig.SeenDamageChallengeAnnouncement)
            {
                HBRGOSakiConfig.SeenDamageChallengeAnnouncement = true;
                HBRGOSakiConfig.SaveSettings();
            }
        }
        finally
        {
            var previous = ReturnTo;
            host.Clear();
            Callable.From(() => { if (IsInstanceValid(previous) && previous!.IsVisibleInTree()) previous.GrabFocus(); }).CallDeferred();
        }
    }

    public override void _ExitTree()
    {
        lifetime.Cancel();
        lifetime.Dispose();
        if (IsInstanceValid(manager)) manager!.RemoveBlockingScreen(this);
    }
}
