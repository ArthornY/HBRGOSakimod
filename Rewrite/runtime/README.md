# 游戏宿主适配

工程把规则源码和游戏适配代码编入同一个新程序集。依赖由游戏提供。旧版模组、反编译工程、测试项目和素材不参与 C# 编译。目录中的清单、翻译、场景和图片为本地恢复的资源差异。普通源码验证仅运行构建和离线测试。

本次测试包已包含界面更新与[庭园剧情接入](../sources/garden/README.md)。界面入口与资源核验范围见[界面还原记录](../README.md#工坊界面还原)。

## 重写测试包

2026-12-15 的 `1.4.0.18` 测试包使用 `public-beta 0.115.0` 的宿主接口，引用 BaseLib 3.4.10 与 STS2-RitsuLib 0.6.22。程序集选用 AnyCPU，构建时通过 `ModPackageVersion` 传入清单版本。下文默认发布版编译仅用于基线对照。两套游戏 API 存在签名差异。

此目录只保存有变化的资源。单独导出这个稀疏目录会漏掉未改动的图片、声音和场景。这次先使用 Godot 4.5.1 Mono 的 Windows Desktop 预设导出差异，再用同版本 PCKPacker 合入本地工坊 1.4.0.15 中未改动的资源。原包的 C# 占位文件及其旧标识已剔除，14 个场景绑定脚本沿用原资源标识。工坊原包校验值见 [Steam 清单](../contracts/steam.json)。

成品通过 8,927 项文件校验和 4,303 条资源映射检查。独立 Godot 进程挂载了成品，检查 67 个场景的依赖和 99 份 JSON，读取 2,348 张纹理、15 款字体和 1,744 段音频。离线检查覆盖场景脚本注册、鼠标按压与回弹、立绘尺寸和血条刷新顺序。31O、30A 和萤均验证了入队仪式入口与记忆碎片的区分、六个记忆事件、访问记录恢复与庭园预览。尚未安装到游戏，未实际运行战斗、联机或外部服务。

## 庭园资源

当前运行目录新增 5 份升级回忆、3 份相遇页和 169 张 PNG。[导出预设](export_presets.cfg) 明确包含两级剧情 JSON 目录。导出时先导入新增 PNG，再合并未修改的工坊资源，保留新纹理的导入映射和 UID。制作工程、验收样例和测试数据都位于运行目录之外。

## 构建与检查

使用 .NET 9 SDK、Godot.NET.Sdk 4.5.1，以及发布版使用的 `sts2.dll`、`0Harmony.dll`、`BaseLib.dll`、`STS2-RitsuLib.dll`。BaseLib 与 STS2-RitsuLib 仍是运行时依赖。这四个程序集均通过外部路径引用，不复制进输出。

从 `Rewrite` 目录运行以下命令。将引用目录替换为实际路径。默认使用 `Rewrite/libs`。本次校验所用目录见主仓库中 `.codex-tmp/steam-recovery-20261213/refs-release`。

```sh
dotnet build HBRGOSakiMod.sln -c Release -m:1 \
  -p:SkipModOutputCopy=true \
  -p:ModReferences="/absolute/path/to/refs-release"
dotnet tests/bin/Release/net9.0/Checks.dll --runtime "/absolute/path/to/refs-release"
```

`--runtime` 仅检查本地新编译的 Release 程序集。运行检查的 .NET 架构须与引用一致。本机的固定游戏引用是 x64，校验使用了主仓库内的 `.dotnet-x64/dotnet`。如果文件分散，可以在编译时分别设置 `Sts2AssemblyPath`、`HarmonyAssemblyPath`、`BaseLibAssemblyPath`、`RitsuLibAssemblyPath`。离线检查要求引用放在同一个目录内，并包含同版本的 `GodotSharp.dll` 和 `System.IO.Hashing.dll`。

### 0.115.0 测试分支

使用单独的源码目录验证，避免不同游戏分支的中间文件混用。将游戏的 `sts2.dll`、`0Harmony.dll`、`GodotSharp.dll`、`System.IO.Hashing.dll`、工坊 `BaseLib.dll` 和 RitsuLib 的 `shared` 及 `compat/0.114.0` 内的 DLL 放在同一个引用目录或使用符号链接。RitsuLib 根目录应有 `RitsuLib.References.props`。

```sh
dotnet build HBRGOSakiMod.sln -c Release -m:1 \
  -p:SkipModOutputCopy=true -p:GameApi=0.115.0 \
  -p:ModReferences="/absolute/path/to/beta-refs" \
  -p:RitsuLibRoot="/absolute/path/to/3747602295" \
  -p:RitsuLibReferenceTarget=0.114.0
dotnet tests/bin/Release/net9.0/Checks.dll --host-api "/absolute/path/to/beta-refs"
```

`--host-api` 检查场景绑定、宿主方法参数、关键字段和需要修改的回合调用位置。测试分支只做接口检查和纯规则测试。完整的宿主模型检查会触发该分支依赖原生环境的初始化。

## 注册与生命周期

- [Registration](Registration.cs) 注册共用池、31O 和各子模块。BaseLib 与 RitsuLib 处理类型发现、内容登记和网络动作。各子模块的初始形态、奖励顺序和启用条件保留独立入口。
- [30A](ThirtyAContent.cs)、[汐见萤](HotaruContent.cs)、[记忆庭园](GardenContent.cs) 与 [通用牌](SharedContent.cs) 共享 [敌人状态](WorldBattle.cs)。[装备与配置](EquipmentContent.cs) 将装备属性接入战斗和奖励。普通存档加载不进行旧版转换。
- [遭遇](WorldEncounter.cs)、[行动](WorldMonster.cs)、[地图](StoryMap.cs) 和 [事件](StoryContent.cs) 连接到 [第四幕](ChapterContent.cs)。[音效接口](PresentationBridge.cs) 维持现有可选声音包需要的类型和方法。
- [支付](PaymentHost.cs) 在游戏检查资源与实付时使用折扣后的价格。手动出牌只在首段扣除一次剑心。自动出牌和重放保留 X 的数值。[卡面预览](CardCounters.cs) 读取追击、破盾、充能、格挡和单卡成长，预览不触发选牌或掷骰。
- [CombatSession](CombatSession.cs) 依次执行 [游戏命令](HostActions.cs) 和 [角色效果](StarterActions.cs)。伤害先算格挡与 DP，再向游戏提交剩余 HP 伤害。反击由游戏回调登记 HP 损失，过载只额外计入格挡和 DP。
- [战斗面板](BattlePanel.cs) 提供魔剑开关、31C 操作、过载等级、出目和伤害记录。拖动部件可改变位置。[联机请求](BattleControls.cs) 按玩家身份和战斗状态再次验证。[过载](DriveHost.cs) 保存原回合，处理结束投票、死亡与恢复。[个人回合](PersonalTurns.cs) 管理歌曲和 31E 的逐人顺序。[伤害统计](RunSummary.cs) 分开记录各玩家的单卡伤害和战败结算。
- [降灵](GardenSpirit.cs) 处理独立灵体、护盾和移除。[侦察](GardenScout.cs) 在事件队列副本上预演未来房间。[剧情舞台](StoryStage.cs) 跟随原生事件生命周期，按脚本推进对话和分支。
- [手册](ManualOverlay.cs) 支持右键打开、六感分配、碎片装备和历史记录。[奖励](ManualRewards.cs) 在胜利结算时登记六感和碎片，商人房间也有购买入口。[HostSession](HostSession.cs) 根据玩家、房间、资金和现有装备复核请求。
- [共用掷骰](PoolRolls.cs) 处理通用牌、记忆庭园和 30A 的掷骰与派发。角色、轮次和消耗型加成在出牌时读取。充能由 [ChargeReserve](../src/Senses/ChargeReserve.cs) 按玩家和战斗保存，嵌套出牌各自结算。
- [设置](EquipmentSettings.cs) 和 [战斗界面](SettingsHud.cs) 接入 BaseLib。血条支持 Alt 加滚轮调整，[状态栏](StatusStrip.cs) 绘制当前层数和提示，[求婚演出](CombatVisualCeremony.cs) 在跳过或战斗结束后释放预览。[控制台](ConsoleTools.cs) 提供 `hbrgosakimod` 和 `hbrmemory`。
- [海克斯加载器](HextechLoader.cs) 在发现外部模组后才装入内嵌的 [Bridge](../compat/Bridge)。[Reference](../compat/Reference) 仅提供编译期签名，禁止把它当作运行时依赖。发布版检查构造 12 个委托，测试分支只反射核对签名。
- [统计与问题报告](ReportSettings.cs) 需要玩家分别授权。对局统计用随机安装编号，关闭后撤销待传任务并清理本地记录。报告可附上用户选中的截图和勾选后预览的会话日志。日志过滤常见敏感字段，发送前仍应核对内容。离线测试不会连接服务。

## 验证边界

运行时检查只加载新编译的程序集与宿主引用。它检查补丁目标方法、支付、回合调度和手册存档字段，未运行初始化入口、安装补丁或创建游戏场景。需要在实机核对 UI、其他模组改费、纯 DP 和格挡命中后的触发效果、联机中断、自动出牌、可选声音包播放和新对局读档。

本机 Steam 游戏为 `public-beta 0.115.0`。本机 RitsuLib 0.6.22 已拆为多个程序集，兼容目录最高为 0.114.0。发布版 x64 引用检查 192 个 Harmony 目标方法，测试分支 arm64 引用检查 194 个。另检查固定路线构造函数，以及 59 个工坊场景涉及的 14 个脚本绑定。尚未在游戏中运行两个分支。构建时 MSB4241 表示 SDK 解析器未返回版本字符串，项目仍校验 SDK 包版本为 4.5.1。
