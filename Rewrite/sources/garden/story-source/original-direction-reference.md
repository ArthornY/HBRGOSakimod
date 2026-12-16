# 原作剧情演出对照（需求一百零一的依据）

2026-11-16「31O 改牌」整理。用户原话：「wow」「能做吗（）」「还原原作那样」。这一轮是在剧情工坊预览了月歌七段之后说的；本线当时问的是「真的画面震动、淡入淡出、音效和 BGM 要不要做」。

## 资料从哪来

- 原作剧本：`D:\stsmod\HeavenBurnsRedEditor\extracted\story\decoded\`，共 6,144 份 Lua，只读。
- 演出指令的 Lua 定义在原作的 `Assets/Lua/Foundation/`：`adv_system`、`adv_custom`、`layout_system`、`sound_system`、`talk_system`、`enum`。
  - 本线用剧情同一套 Base64 + AES 参数解成明文，放在 `D:\stsmod\outputs\garden-recall-story-20261116\lua\`。
  - 解码脚本是本目录的 `tools\decode_lua_assets.py`。解包库只读，没写回。
- C# 绑定 `LuaMethod.*` 的参数名，从 `HeavenBurnsRedEditor\analysis\story-loader\` 里解开的元数据读出，脚本 `tools\lua_method_params.py`。
- 380 种指令的调用次数和例子：`D:\stsmod\outputs\garden-recall-story-20261116\adv-inventory.txt`（脚本 `tools\adv_inventory.py`）。参数取值的分布用 `tools\adv_args.py` 统计。
- 音频：解包库 `extracted\audio\` 有 2,789 个 cue sheet、约 19 万条 cue，编码 HCA。
  - BGM（SB…）、音效（AS_…、SY_…）、环境音（EN_…）、语音（VC_…）都有。
  - 31A 插嘴已经用过这批语音：解成 OGG 后放在模组 `res://sounds/thirty_one_a_cutin/`，走 `Voice` 总线。

## 原作「回想」的固定做法

例：MC01_12_09_03 第 46～66 行。`Adventure/Recollect` 在剧本里一共用了 187 次：`Adv.effect` 118 次、`Adv.effectAsync` 56 次，其余是 `showEffect` 等写法（统计脚本 `tools\effect_usage.py`）。

开场：

```
Sound.play("AS_Recollection_Coming")
Adv.whiteOut(1) Wait(0.5)
local fx = Adv.effect("Adventure/Recollect/Recollect", "ForegroundEffect")
（白屏底下换背景和人物，Adv.show(…, 0)）
Adv.show(fx, 0) Adv.setPostEffectSepiaColor(1, 0.5, SepiaColor2, 0)
Adv.whiteIn(3, true) Wait(2)
```

收尾：

```
Wait(0.2) Adv.whiteOut(2)
Adv.setPostEffectSepiaColor(0, 0, SepiaColor2, 0) Adv.remove(fx)
（白屏底下换回现在的背景和人物）
Wait(1) Adv.whiteIn(2, true) Wait(1)
```

- `setPostEffectSepiaColor` 对应 C# 的 `Adv_setPostEffectSepiaColor(grayPower, sepiaPower, r, g, b, duration)`：先去色 1，再混入 0.5 的棕褐色。
- 棕褐色 `SepiaColor2` = (1.07, 0.74, 0.43)；另一档 `SepiaColor1` = (240, 200, 146)/255。
- `Recollect` 特效：预制体是两组循环粒子，每组最多 40 粒，粒子大小 30，寿命 5 秒，初速 0，挂在前景层。
  - 贴图和材质在别的 CAB 里，这次没追。
  - 另有 `RecollectV2`，结构一样。
- 收尾之外还有 `AS_Recollection_Memory_Start`、`AS_Recollection_Memory_End` 等音效。

## 第一批指令（回忆剧情用得到的）

默认值照原作 Lua，「常用」一栏是剧本里最多的写法。时间单位都是秒。

| 类 | 原作指令 | 参数（默认值） | 常用 | 说明 |
|---|---|---|---|---|
| 转场 | `Adv.fadeOut` / `Adv.fadeIn` | 时间 1，不等待 = 否 | 0、1 | 黑屏遮罩淡入淡出 |
| 转场 | `Adv.whiteOut` / `Adv.whiteIn` | 时间 1，不等待 = 否 | 1、2、0.3 | 白屏；`whiteIn(3, true)` 表示不等它播完 |
| 转场 | `Wait` | 时间 | — | 停顿 |
| 转场 | `Layout.crossFade` | 时间（0.01） | 0.5 | 背景和人物整体交叉淡化 |
| 人物 | `Adv.show` / `Adv.hide` | show 0.5，hide 0 | 0.3 | 出场、退场淡入淡出 |
| 人物 | `Adv.actEnum` / `Adv.act` | 表情渐变 | 0.3 | 换表情时新旧两张交叉淡化 |
| 人物 | `Adv.moveBy` / `Adv.moveTo` | 位移，时间 0，缓入 1，缓出 1 | — | C# `MoveBy(x, y, z, duration, excludeAlt, easeIn, easeOut)` |
| 人物 | `Adv.scale`、`Adv.alpha` | 时间 0 | — | 缩放、透明度 |
| 人物 | `Adv.appear` | 位移 0，缩放＝当前，时间 0.3，模糊 1 | (-100, 0, 1, 0.5) | 从模糊处滑入 |
| 人物 | `Adv.swelling` | 位移 0，放大 1.1，时间 0.3，模糊 1.5，消失时间＝时间 | — | 位移、放大、变模糊，同时淡出 |
| 震动 | `Adv.shake` | 对象，时间 1，幅度 1 | **0.5 秒、幅度 0.1**（620 次） | C# `Shake(key, sizeX, sizeY, time, type)` |
| 震动 | `Adv.shakeXY` / `Adv.stopShake` | 横竖分开的幅度 | — | |
| 镜头 | `Layout.createStageFixBg` | 取景位置 | — | 原作背景 2772×1176，画面只露一段 |
| 镜头 | `Layout.createStageZoomIn` / `ZoomOut` | 位置居中，时间 3，倍数 1.1 | (0.3, 1.1) | 推近、拉远 |
| 镜头 | `Layout.createStagePanL` / `PanR` | 位置左或右，偏移 -100 | — | 横移；`stagePan` 默认 3 秒、偏移 -80 |
| 滤镜 | `Adv.setPostEffectSepiaColor` | 去色，棕褐，颜色，时间 0 | (1, 0.5, SepiaColor2, 0) | 回想用；(0, 0) 关闭 |
| 滤镜 | `Adv.setPostEffectVignetteIntensity` | 强度，时间 0 | (0.7, 2) | 暗角 |
| 滤镜 | `Adv.setPostEffectChromaticAberration` | 强度，时间 0 | (1, 1.5) | 色差，可用在头痛、记忆错乱 |
| 滤镜 | `Adv.setBackgroundBlur` / `setForegroundBlur` / `setGaussianBlur` | 模糊量，时间 0 | (1.5, 1) | 背景、前景或单个人物模糊 |
| 特效 | `Adv.effect` / `Adv.showEffect` / `Adv.remove` | 特效路径，层 | 见下 | 前景层或背景层 |
| cut-in | `Adv.playCutIn` | 角色，服装 Default，表情，台词，语音，时长 2.5，横向偏移 | (…, 2～3, ±350～400) | 播完再隐藏，之后停 0.3 秒 |
| 声音 | `Sound.playBGM` / `Sound.stopBGM` | 淡出 0.5，淡入＝淡出 | — | C# `PlayBgm(key, fadeOutTime, fadeInTime, …)` |
| 声音 | `Sound.play` / `playEx` / `playEx2` | 音量 1 | — | 音效 |
| 声音 | `Sound.playENV` / `Sound.stopENV` | 淡入 0.5，淡出 0.5 | — | 循环环境音 |
| 声音 | 对白语音（`talk…` 的第 3 个参数） | — | — | 心声语音加混响 0.6（`talkWithFacialInMonolog`、`ReverbValue.Monolog`） |

### 坐标和单位

- 人物位置：原作是 1920×1080 画面的像素。`Position.CHR_LEFT2` = -550、`CHR_LEFT` = -400、`CHR_RIGHT` = 400、`CHR_RIGHT2` = 550。本格式的画布是 1600×900，要乘 5/6。
- 背景取景：`Position.BG_LEFT` = -370、`BG_LEFT_CENTER` = -170、`BG_CENTER` = 0、`BG_RIGHT_CENTER` = 170、`BG_RIGHT` = 370，单位是背景原图像素。本格式按高度铺满时，左右各只多出约 340 像素，超出就贴边。
- 震动幅度：原作单位没查到。`moveBy` 用的是像素，`shake` 最常用的却是 0.1，推测按 1 = 100 像素换算，0.1 约 10 像素。这是起始值，要进游戏对着画面调一次。

### 原作的情绪 BGM（`enum.lua` 的 `AdvBGM`）

| 情绪 | cue |
|---|---|
| Happy1／2／3 | SB0012、SB0014、SB0026 |
| Peace1／2／3／4 | SB0013、SB0022、SB0023、SB0028 |
| Fun1／2 | SB0011、SB0040 |
| Fun_31A | SB0048 |
| Sad1／2／3 | SB0015、SB0016、SB0019 |
| Sad_Ex | SB0027 |
| Back1／2／3／4 | SB0024、SB0043、SB0044、SB0047 |
| Gag1／2／3 | SB0032、SB0033、SB0034 |
| Serious1／2 | SB0025、SB0042 |
| Danger1／2 | SB0038、SB0039 |
| Suspense1／2 | SB0037、SB0041 |
| Shop | SB0020 |

- 原作指挥课（MC01_07_03_00）用 SB0004。
- 安科正文标了 1,687 处 BGM、284 首曲名，前几名是「通常运転」212 处、「暴走列車」134 处、「天才少女たちのルーティン」83 处、「31A is Here I」55 处、「基地の日常 -noon-」20 处。曲名和 SB 编号的对照还没找到。

### 原作特效的使用次数

统计口径：`effect`、`effectAsync`、`showEffect`、`showEffectRoutine`、`showEffectRotationTo` 五种写法都算，`showEffectLineWork`、`zoomShakeWithEffect` 计入 LineWork。脚本 `tools\effect_usage.py`。

| 特效（用到的剧本数） | 次数 | 变体 |
|---|---|---|
| LineWork 集中线（1313） | 3385 | 经 showEffectLineWork 1193、经 zoomShakeWithEffect 1155、直接用 932、SpeedLine01 71 |
| SpeedLine（134） | 306 | SpeedLine_black 161、SpeedLine 145 |
| Slashing 斩击（142） | 291 | 另有 Slashing02 78、Slashing03 23、Slashing05 17、SlashingMC03 10 |
| Recollect 回想光点（167） | 187 | |
| Muzzleflash 枪口火光（70） | 144 | |
| Dreamy（90） | 106 | Dreamy 72、Dreamy02 30 |
| Donyori 阴沉（81） | 100 | |
| Psychic（50） | 88 | |
| Damage01（37） | 64 | |
| LightLeak（25） | 51 | |
| Fog（35） | 47 | Fog01_LightBlue、TextFog_Blue、Fog01、Fog02 |
| Deflector01 | 24 | |
| InvertColor | 23 | |
| Mist02 | 21 | |
| Smoke | 19 | |
| Explosion | 18 | 「ui修改」会话已还原成 41 帧，模组里有 |
| LightShaft | 17 | |
| TrailEffect | 14 | |
| Rain | 11 | |
| Wind | 10 | |
| Kanden | 10 | |

- 只属于某张 CG 或某个角色的不做：Still/… 49 次、AliceAAfterImage 12 次、MC05C/RingGlow 11 次。
- 原作喊话的常见做法：镜头推近（0.3 秒、1.1 倍），同时放集中线 0.5 秒。
- Slashing、LineWork 跟 Explosion 一样，是 `.vfxb` 加 `.desktop.vfxt` 的格式。「ui修改」会话还原 Explosion 用的脚本在 `ui-concepts\proposal-30g-20261115\vfx\` 和 `explosion.py`。

## 第二批（用户「一起发」，和第一批同在需求一百零一）

| 内容 | 原作指令 | 参数和默认值 |
|---|---|---|
| 拟声字 | `Adv.bubbleSeActNoWait` | 文字、位置、缩放 0.7，可带音效，不等待；原作如「どん！」「かさ…」 |
| 对话泡 | `Adv.bubbleTalkAsync`、`Adv.bubbleAngerAsync` | 类型 Talk 或 Angry，挂在人物旁边，可带语音，记进回看 |
| 小 cut-in | `Adv.miniCutIn` | 角色、图号 01～05、台词、语音、气泡类型 Normal 或 Shout；出来后等点击（有语音等语音播完），停 0.5 秒收起，再停 0.3 秒 |
| CG | `Adv.showStill`、`Adv.hideStill` | 时间、方向（`Velocity.*_STILL` 偏移 200）、推近或拉远（`ScaleValue.STILL_LONG` 1.0、`STILL_NORMAL` 1.05、`STILL_UP` 1.1） |
| 黑底居中文字 | `Adv.showBlackTextInMiddle` | 文字、淡入 0.5、淡出 0.5；原作如「次の日…」 |
| 推近震动加集中线 | `Adv.zoomShakeWithEffect` | 人物位置放集中线；背景震动 (1, 0.05)、人物震动 (0.5, 0.1)；0.2 秒内背景放大到 1.27、人物放大到 1.1；可同时换表情 |
| 集中线 | `Adv.showEffectLineWork` | 缩放 0.8，可带音效 `AS_Deforme_Proud` |
| 眨眼 | `Adv.setBlinkEnabledV2` | 按人物开关 |
| 口型 | `Adv.playLipSync` | 按语音开合 |

- 素材在解包库里的位置：
  - 小 cut-in 图是各角色的 `MiniCutIn01～05`，例如 `TTojoMiniCutIn01`。
  - CG 是 `Still_*`，2276×1424。
  - 对话泡在原作里由 `_private_ADD_MESSAGE` 画，底图要去 ADV 界面素材里找。
- 眨眼、口型的素材由本线出，格式见需求一百零一第五部分第 7 条：立绘旁边放 `.face.json`，写闭眼小图和三档嘴的小图及坐标。

## 月歌七段能直接对上原作的地方

- 原句和语音完全对得上的台词：

  | 段 | 台词 | 原作语音 |
  |---|---|---|
  | 第 3 段 | 诶嘿啾咪 = てへぺりんこ！ | `VC_MC00_00_09_06_Novel_00143_RKayamori` |
  | 第 4 段 | 应该是六点钟方向！ = クロックポジションにそんな時間はない！　６時方向でしょ！ | `VC_MC01_07_03_00_Novel_00125_STezuka` |
  | 第 4 段 | 十八点方向！ = １８時方向！ | `VC_MC01_07_03_00_Novel_00124_RKayamori` |
  | 第 4 段 | 我要辞去队长 = 隊長を辞退します。 | `VC_MC01_07_03_00_Novel_00114_RKayamori` |
  | 第 7 段 | 我的传说，从此开始！ = あたしの伝説はこれから始まる。 | `VC_MC01_01_06_01_Novel_00081_RKayamori` |

  - 「十八点方向」前面多了安科的「呃，这个我知道……」，配音时要么删掉，要么照放。
- 原作里同一场戏的演出：
  - 指挥课（MC01_07_03_00 第 410～424 行）：手冢每骂一句，都是先 `fadeIn(0.5)` 再 `shake(…, 0.5, 0.7)`，BGM 是 SB0004。
  - 「てへぺりんこ」之后（`Include/Teheperinko`，本线已解成明文）：
    - 前三次由希一次比一次烦，问「流行ってんのか」，最后说「イラッとするからやめてくれ」。
    - 第四次起是由希的 cut-in「それ二度と言うなーー！！」（Anger，3 秒，偏移 400）。
