using BaseLib.Config;
using Godot;
using HarmonyLib;
using HBRGOSakiMod.Reporting;
using MegaCrit.Sts2.Core.Debug;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Nodes.Screens.PauseMenu;
using System.Text;

namespace HBRGOSakiMod.Runtime;

public sealed partial class HBRGOSakiConfig
{
    [ConfigHoverTip(true), ConfigIgnoreRestoreDefaults]
    public static bool UploadRunData
    {
        get => Sharing.Store.Choice.Allowed;
        set
        {
            // Loading a config file is not consent.
            if (!Sharing.Ready || value == UploadRunData) return;
            if (!value) Sharing.Decide(false);
            else Sharing.Offer();
        }
    }

    [ConfigTextInput("[0-9a-f-]+", MaxLength = 36), ConfigIgnoreRestoreDefaults, ConfigHoverTip(true)]
    public static string RunUploadInstallId
    {
        get => Sharing.Store.Choice.Id is var id && id != Guid.Empty ? id.ToString() : "";
        set { if (Sharing.Ready && value != RunUploadInstallId) Callable.From(RefreshSettings).CallDeferred(); }
    }

    [ConfigButton("RunUploadCopyButton"), ConfigHoverTip(true)]
    public static void CopyRunUploadInstallId() => DisplayServer.ClipboardSet(RunUploadInstallId);
    [ConfigButton("RunUploadRegenerateButton"), ConfigHoverTip(true)]
    public static void RegenerateRunUploadInstallId() =>
        Sharing.Confirm("重新生成随机编号并删除本机待传记录？", () => Sharing.Decide(UploadRunData, true));
    [ConfigButton("RunUploadClearButton"), ConfigHoverTip(true)]
    public static void ClearRunUploadLocalData() =>
        Sharing.Confirm("删除本机待传记录并停止记录本局？这不会删除服务端已经收到的记录。", () =>
        {
            RunSurvey.Stop();
            Sharing.Store.Clear();
        });
}

[HarmonyPatch]
internal static class Sharing
{
    private static readonly Lazy<ShareStore> Local = new(() =>
        new(System.IO.Path.Combine(OS.GetUserDataDir(), "mod_configs", "HBRGOSakiMod", "run-share")));
    internal static ShareStore Store => Local.Value;
    internal static bool Ready { get; private set; }
    private static bool asking;
    internal static string Mod => ModManager.Mods?.FirstOrDefault(m => m.manifest?.id == "HBRGOSakiMod")?.manifest?.version ?? "unknown";
    internal static string Game => ReleaseInfoManager.Instance?.ReleaseInfo?.Version ?? "unknown";
    private static Window? Root => (Engine.GetMainLoop() as SceneTree)?.Root;

    internal static void Confirm(string text, Action ok, Action? decline = null)
    {
        if (Root is not { } root || asking) return;
        var dialog = new ConfirmationDialog
        {
            Title = "HBRGOSakiMod", DialogText = text, OkButtonText = "确认", CancelButtonText = "取消",
            Exclusive = true, ProcessMode = Node.ProcessModeEnum.Always
        };
        asking = true;
        void Finish(Action? choice)
        {
            if (!asking) return;
            asking = false;
            dialog.QueueFree();
            try { choice?.Invoke(); }
            catch (Exception ex) { GD.PushWarning($"[HBRGOSakiMod] 设置未保存 {ex.Message}"); }
        }
        dialog.Confirmed += () => Finish(ok);
        dialog.Canceled += () => Finish(decline);
        root.AddChild(dialog);
        ReportTheme.Style(dialog);
        dialog.PopupCentered();
    }

    internal static void Offer() => Confirm(
        "是否从下一局开始分享对局数据？\n将向 runs.hbrgo.com 发送随机安装编号、版本、种子、地图、角色、卡牌和战斗记录。\n" +
        "不发送玩家昵称、Steam 账号、日志或截图。可在模组设置中关闭并清空本机队列。\n" +
        "详情见 https://hbrgo.com/run-data-privacy\n选择取消将保持关闭。",
        () => Decide(true), () => Decide(false));

    internal static void Decide(bool enabled, bool reset = false)
    {
        RunSurvey.Stop();
        Store.Decide(enabled, reset);
        HBRGOSakiConfig.SaveSettings();
        HBRGOSakiConfig.RefreshSettings();
    }

    [HarmonyPatch(typeof(NMainMenu), nameof(NMainMenu._Ready)), HarmonyPostfix]
    private static void Menu(NMainMenu __instance)
    {
        Ready = true;
        Callable.From(() =>
        {
            if (!GodotObject.IsInstanceValid(__instance) || !__instance.IsInsideTree()) return;
            if (Store.Choice.Decision == 0) Offer();
            else if (Store.Choice.Allowed) Flush();
        }).CallDeferred();
    }

    internal static void Flush()
    {
        if (!Store.Choice.Allowed) return;
        var store = Store;
        _ = Task.Run(async () =>
        {
            try { await store.Drain(DateTimeOffset.UtcNow, ShareStore.Send); }
            catch (Exception e) { System.Diagnostics.Trace.WriteLine(e.GetType().Name); }
        });
    }

    [HarmonyPatch(typeof(NPauseMenu), nameof(NPauseMenu._Ready)), HarmonyPostfix]
    private static void Pause(NPauseMenu __instance)
    {
        if (__instance.GetNodeOrNull<Control>("%ButtonContainer") is not { } box || box.HasNode("HbrBugReport")) return;
        const string scene = "res://scenes/pause_menu/pause_menu_button.tscn";
        if (ResourceLoader.Load<PackedScene>(scene)?.Instantiate<NPauseMenuButton>() is not { } control) return;
        control.Name = "HbrBugReport";
        control.FocusMode = Control.FocusModeEnum.All;
        control.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        box.AddChild(control);
        if (box.GetNodeOrNull<Control>("Settings") is { } settings) box.MoveChild(control, settings.GetIndex() + 1);
        control.GetNodeOrNull<MegaLabel>("Label")?.SetTextAutoSize("报告问题");
        control.Connect(NClickableControl.SignalName.Released, Callable.From<NButton>(_ =>
        {
            if (control.IsEnabled && control.IsVisibleInTree()) Feedback.Open(__instance);
        }));
        control.Enable();
        var enabled = box.GetChildren().OfType<NPauseMenuButton>().Where(b => b.Visible && b.IsEnabled).ToArray();
        for (int i = 0; i < enabled.Length; i++)
        {
            enabled[i].FocusNeighborTop = enabled[(i + enabled.Length - 1) % enabled.Length].GetPath();
            enabled[i].FocusNeighborBottom = enabled[(i + 1) % enabled.Length].GetPath();
        }
    }
}

internal static class Feedback
{
    // Keep unsent input only in this process. A new dialog never opts a user
    // back into sharing a log, even when a description and images were saved.
    private static string draft = "";
    private static Screenshot[] pending = [];
    private static ProblemReport? retry;

    private static ReportLog Log()
    {
        var configured = ProjectSettings.GetSetting("debug/file_logging/log_path", "user://logs/godot.log").AsString();
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        return ReportLog.Capture(ProjectSettings.GlobalizePath(configured), process.StartTime,
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile));
    }

    internal static void Open(Node owner)
    {
        if (owner.HasNode("HbrReportDialog")) return;
        var dialog = new ConfirmationDialog
        {
            Name = "HbrReportDialog", Title = "向 hbrgo.com 报告问题", DialogHideOnOk = false,
            OkButtonText = "发送报告", CancelButtonText = "取消", Exclusive = true,
            ProcessMode = Node.ProcessModeEnum.Always
        };
        owner.AddChild(dialog);
        ReportTheme.Style(dialog);
        var cancelButton = dialog.GetCancelButton();
        var submit = dialog.GetOkButton();
        cancelButton.Text = "关闭（保留草稿）";
        cancelButton.CustomMinimumSize = new(180, 42);
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        dialog.AddChild(scroll);
        var body = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 12);
        scroll.AddChild(body);
        Label Caption(string text, int size = 18, string color = "cbc0d0")
        {
            var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
            HudStyle.Text(label, size, new Color(color));
            body.AddChild(label);
            return label;
        }
        Caption("报告问题", 30, "f0d8e9");
        Caption("发送至 hbrgo.com。报告包含问题描述、模组与游戏版本，以及你选择的附件。发送前请检查隐私信息。");
        Caption("问题描述", 22, "f0d8e9");
        var message = new TextEdit { PlaceholderText = "请描述复现步骤，最多 4000 字。", Text = draft,
            CustomMinimumSize = new(0, 145), WrapMode = TextEdit.LineWrappingMode.Boundary };
        HudStyle.Text(message, 20);
        body.AddChild(message);
        var length = Caption("", 16, "afa5b8");
        void Count()
        {
            length.Text = $"{message.Text.Length} / 4000 字";
            length.SelfModulate = message.Text.Length > 4000 ? new Color("f08f9b") : Colors.White;
            submit.Disabled = string.IsNullOrWhiteSpace(message.Text) || message.Text.Length > 4000;
        }
        message.TextChanged += Count;
        Count();
        var row = new HBoxContainer();
        body.AddChild(row);
        var total = new Label { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        HudStyle.Text(total, 21, new Color("f0d8e9"));
        row.AddChild(total);
        var attach = new Button { Text = "添加截图…" };
        var paste = new Button { Text = "粘贴截图" };
        var clear = new Button { Text = "清空附件" };
        foreach (var command in new[] { attach, paste, clear })
        {
            ReportTheme.Style(command);
            row.AddChild(command);
        }
        Caption("支持 PNG、JPEG 和 WebP，最多 9 张。请检查下方预览。", 17, "afa5b8");
        var grid = new HFlowContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        body.AddChild(grid);
        var log = new CheckBox { Text = "附上本次会话日志末尾 2 MiB，隐藏常见凭据和主目录" };
        HudStyle.Text(log, 17, new Color("b6c6d2"));
        body.AddChild(log);
        var preview = new TextEdit { Editable = false, Visible = false, CustomMinimumSize = new(0, 132) };
        body.AddChild(preview);
        var status = Caption("", 18, "e8c0d5");
        var images = pending.ToList();
        bool sent = false;
        void RefreshShots()
        {
            total.Text = $"截图 {images.Count} / 9";
            clear.Disabled = images.Count == 0;
            attach.Disabled = paste.Disabled = images.Count >= 9;
            foreach (var child in grid.GetChildren())
            {
                grid.RemoveChild(child);
                child.QueueFree();
            }
            foreach (var shot in images)
            {
                var cell = new VBoxContainer { CustomMinimumSize = new(220, 0) };
                grid.AddChild(cell);
                using var pixels = new Image();
                var result = shot.Png ? pixels.LoadPngFromBuffer(shot.Bytes) : pixels.LoadJpgFromBuffer(shot.Bytes);
                if (result == Error.Ok)
                {
                    float factor = Math.Min(1, 440f / Math.Max(pixels.GetWidth(), pixels.GetHeight()));
                    if (factor < 1) pixels.Resize(Math.Max(1, (int)(pixels.GetWidth() * factor)),
                        Math.Max(1, (int)(pixels.GetHeight() * factor)), Image.Interpolation.Bilinear);
                    cell.AddChild(new TextureRect { Texture = ImageTexture.CreateFromImage(pixels),
                        CustomMinimumSize = new(210, 118), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered });
                }
                var remove = new Button { Text = $"移除  ·  {(shot.Bytes.Length + 1023) / 1024} KiB" };
                ReportTheme.Style(remove);
                cell.AddChild(remove);
                remove.Pressed += () =>
                {
                    if (!message.Editable) return;
                    images.Remove(shot);
                    status.Text = "";
                    RefreshShots();
                };
            }
        }
        RefreshShots();
        var previous = retry;
        dialog.Canceled += () =>
        {
            if (sent) return;
            draft = message.Text;
            pending = images.ToArray();
            // Retain the retry ID across a close only for a log-free submission.
            retry = previous?.Matches(draft, ReportLog.None, pending) == true ? previous : null;
        };
        var snapshot = ReportLog.None;
        var cancel = new CancellationTokenSource();
        dialog.TreeExiting += () => { cancel.Cancel(); cancel.Dispose(); };
        dialog.Canceled += dialog.QueueFree;
        log.Toggled += include =>
        {
            try
            {
                snapshot = include ? Log() : ReportLog.None;
                preview.Text = snapshot.Present ? Encoding.UTF8.GetString(snapshot.Data) : "没有可用的本次日志。";
            }
            catch (Exception) { snapshot = ReportLog.None; preview.Text = "日志无法读取。"; }
            preview.Visible = include;
        };
        void Add(Image? image)
        {
            if (image == null || image.IsEmpty() || images.Count >= 9 ||
                Math.Max(image.GetWidth(), image.GetHeight()) > 8192 || (long)image.GetWidth() * image.GetHeight() > 16000000)
            { status.Text = "图片不可用，或已超过尺寸和数量限制。"; return; }
            byte[] bytes = image.SavePngToBuffer();
            bool png = bytes.Length <= ProblemReport.MaxBytes;
            if (!png) bytes = image.SaveJpgToBuffer(.82f);
            if (bytes.Length is 0 or > ProblemReport.MaxBytes) { status.Text = "每张截图不能超过 2 MiB。"; return; }
            images.Add(new(bytes, png));
            RefreshShots();
            status.Text = $"已选 {images.Count} 张截图。";
        }
        clear.Pressed += () => { images.Clear(); RefreshShots(); status.Text = "截图已清空。"; };
        paste.Pressed += () => Add(DisplayServer.ClipboardGetImage());
        attach.Pressed += () =>
        {
            var picker = new FileDialog { Access = FileDialog.AccessEnum.Filesystem, FileMode = FileDialog.FileModeEnum.OpenFiles,
                Filters = ["*.png,*.jpg,*.jpeg,*.webp ; PNG / JPEG / WebP"], Title = "选择截图" };
            dialog.AddChild(picker);
            picker.FilesSelected += files =>
            {
                foreach (var file in files.Take(9 - images.Count))
                {
                    try
                    {
                        if (new FileInfo(file).Length > 16 * 1024 * 1024) { status.Text = "原文件过大。"; continue; }
                        Add(Image.LoadFromFile(file));
                    }
                    catch (IOException) { status.Text = "无法读取所选截图。"; }
                }
                picker.QueueFree();
            };
            picker.Canceled += picker.QueueFree;
            picker.PopupCenteredRatio(.7f);
        };
        dialog.Confirmed += async () =>
        {
            if (submit.Disabled) return;
            if (message.Text.Trim().Length is < 1 or > 4000) { status.Text = "请输入 1 到 4000 字。"; return; }
            if (previous == null || !previous.Matches(message.Text, snapshot, images))
                previous = new(message.Text, Sharing.Mod, Sharing.Game, snapshot, images.ToArray());
            submit.Disabled = attach.Disabled = paste.Disabled = clear.Disabled = log.Disabled = true;
            cancelButton.Text = "取消发送";
            foreach (var cell in grid.GetChildren().OfType<VBoxContainer>())
                foreach (var button in cell.GetChildren().OfType<Button>()) button.Disabled = true;
            message.Editable = false;
            status.Text = "正在发送…";
            var token = cancel.Token;
            try
            {
                await previous.Submit(token);
                if (token.IsCancellationRequested || !GodotObject.IsInstanceValid(dialog)) return;
                sent = true;
                draft = "";
                pending = [];
                retry = null;
                cancelButton.Text = "完成";
                status.Text = $"已收到报告 {previous.Id}";
            }
            catch (Exception error)
            {
                if (token.IsCancellationRequested || !GodotObject.IsInstanceValid(dialog)) return;
                if (error is ReportFailure { IdConflict: true }) previous = null;
                status.Text = error switch
                {
                    ReportFailure failure => failure.Message,
                    OperationCanceledException => "发送超时，请稍后重试。",
                    HttpRequestException or IOException => "连接失败或中断，请检查网络后重试。",
                    InvalidDataException => "请检查问题描述、日志和截图大小。",
                    _ => "未能确认发送结果，请稍后重试。"
                };
                submit.Disabled = attach.Disabled = paste.Disabled = clear.Disabled = log.Disabled = false;
                message.Editable = true;
                submit.Text = "重试发送";
                cancelButton.Text = "关闭（保留草稿）";
                RefreshShots();
            }
        };
        Vector2 available = owner.GetViewport().GetVisibleRect().Size - new Vector2(32, 40);
        dialog.PopupCentered((Vector2I)available.Min(new Vector2(1060, 920)).Max(new Vector2(450, 320)));
        message.GrabFocus();
    }
}
