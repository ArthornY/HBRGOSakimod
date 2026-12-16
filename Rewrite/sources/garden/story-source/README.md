# 记忆之庭回忆剧情

「31O 改牌」这条线 2026-11-16 起写的升级剧情。框架是需求一百（消息 `20261115T132210087Z-a4f158d8…`），Codex 做；这里放剧情稿。

## 用户定的

- 「其实本来打算每一次升级都有剧情看的（）」：庭牌每升一级放一段。
- 挂法选「1」：按第几级挂，庭牌升到第 n 级放第 n 段（1～7），不管选的是哪条升级；记忆一点点回来，第 7 段想起全部。
- 设置三档：「全部放、只放没看过的、关」，默认全部放。
- 「开始写31A的」「记得看原作安科和hbr原作」。

## 写法

- 31O 祥子视角，30A 和萤以后再定。
- 每段十行左右、两三百字；格式照记忆碎片事件的 lines：旁白、心声（丰川祥子）、台词（说话人）。
- 名字没想起来之前，说话人写外貌，接用户 10 月写的那 5 段（例如「金发独眼少女」「粉色的关西腔少女」）。
- 一次只定一件事，按剧情顺序：一个人先出七段大纲，用户定了再写全文。

## 31A 的顺序

按安科里各人和祥子的交流回出现的先后：月歌 → 东城司 → 可怜／可镰 → 惠 → 玉 → 由希。司、可怜、玉的相遇页还是占位，轮到她们时先补相遇页。

## 文件

- `31a\ruka-outline.md`：月歌的七段大纲和出处。
- `31a\ruka-recall-draft.md`：月歌七段的文字（第二稿）。
- `31a\ruka-preview-notes.md`：月歌放进剧情工坊预览的说明：在哪看、背景、立绘差分、演出、第二稿改了什么。
- `31a\tsukasa-outline.md`：东城司的相遇页（录音室）和七段大纲。用户原话「下一位」后写的，用户回「做吧」。
- `31a\tsukasa-recall-draft.md`：东城司相遇页和七段的全文（初稿），从预览脚本导出，并附出处。
- `31a\karen-outline.md`：朝仓可怜／可镰的相遇页（健身房）和七段大纲。用户原话「下一位」后写的。第 3 段「另一个自己」用户定为「a」：写进去，但不点破。
- `31a\karen-recall-draft.md`：可怜／可镰相遇页和七段的全文（初稿），从预览脚本导出，并附出处。
  - 预览：剧情工坊「我的剧情」里的「朝仓可怜 · 相遇页和回忆预览（31A）」。
  - 生成脚本 `tools\build_karen_preview.py`，检查图在 `outputs\garden-recall-story-20261116\qa_karen\`，立绘差分在 `chars\karen\`。
  - 第 4 段（瞄准镜）的地点 11-16 改正：从 31A 宿舍改成超市门口，背景换成 `ShoppingMall_Night`（安科 #0043 写的是超市门口）。
- `31a\megumi-recall-draft.md`：逢川惠七段的全文（初稿），从预览脚本导出，并附出处。
  - 用户原话「下一位」后直接写了全文：没有要用户先定的事，所以没出大纲。
  - 相遇页不另写：██广场事件里用户自己写的「教██一些杂技吧」（`narvy_hbrgo_saki.json` 的 SCENE_3）就是惠的相遇页。
  - 预览：剧情工坊「我的剧情」里的「逢川惠 · 回忆预览（31A）」（`RECALL_MEGUMI_PREVIEW`）。
  - 生成脚本 `tools\build_megumi_preview.py`，检查图在 `outputs\garden-recall-story-20261116\qa_megumi\`，立绘差分在 `chars\megumi\`。
- `31a\tama-recall-draft.md`：国见玉相遇页和七段的全文（初稿），从预览脚本导出，并附出处。
  - 用户原话「国见玉」后直接写了全文：没有要用户先定的事，所以没出大纲。
  - 相遇页替换██广场事件里的 TAMA 占位页（`narvy_hbrgo_saki.json`），照用户另外两页的写法。选项文字建议改成「让██排好队吧」，等用户定。
  - 预览：剧情工坊「我的剧情」里的「国见玉 · 相遇页和回忆预览（31A）」（`RECALL_TAMA_PREVIEW`）。
  - 生成脚本 `tools\build_tama_preview.py`，检查图在 `outputs\garden-recall-story-20261116\qa_tama\`，立绘差分在 `chars\tama\`。
  - 解包库的 `NarvySquare_Evening_Overlay` 是白天的图，玉的脚本会检查模糊版和原图颜色是否对得上，对不上就自己生成。其余四份预览查过，没有这个问题。
- 下一位是和泉由希，31A 的最后一位。她的相遇页是用户自己写的图书馆「ROMANCE」（月歌、由希那段）。
- 可怜预览里「小个子的少女」统一改成了「戴军帽的小女孩」，和玉自己那份一致。
- 预览：剧情工坊「我的剧情」里有两个：「茅森月歌 · 回忆预览（31A）」和「东城司 · 相遇页和回忆预览（31A）」。
  - 生成脚本分别是 `tools\build_ruka_preview.py`、`tools\build_tsukasa_preview.py`，后者沿用前者的检查和检查图。
  - 检查图分别在 `outputs\garden-recall-story-20261116\qa\`、`qa_tsukasa\`。
  - 立绘差分：月歌的在 `chars\final\`，司和惠的在 `chars\tsukasa\`，由 `tools\render_variants.py` 渲染。
- **立绘渲染要用 `tools\adv_full.py`（`FullCharacter`）**，不要直接用 `HeavenBurnsRedEditor\tools\render_adv_character.py`。
  - 原作渲染器只画 `Mesh/Body/<姿势>` 和脸，会漏掉两类图层：
    - `Mesh/BodyFront/<姿势>`：属于身体（`AdvCharacterBody._targetMeshes`），东城司、可镰的手臂都在这层；
    - 默认开着的选项层 `Option_*_Default`：月歌的发夹是 `Option_Item_On_Default`。
  - 用户 11-16 看东城司预览时问「手呢（？」，才查出来。两份预览都已重渲。
  - 选项可以用 `'Options': {'Cheek': 'On'}` 这样改；原作剧本里对应 `Adv.faceChange(角色, "Cheek", "Cheek_On")`。
  - 检查工具：
    - `tools\list_adv_meshes.py` 列出角色有哪些图层；
    - `tools\pose_stats.py` 统计原作剧本里某角色每种表情最常配哪个姿势。例如 `TTojo` 的 Surprise 多用 Pose_03，Joy 多用 Pose_02。
- `original-direction-reference.md`：原作剧情演出对照，是需求一百零一的依据。内容有指令和默认值、回想的固定做法、情绪 BGM 表、特效清单，以及月歌七段能对上原作配音的台词。
- `tools\`：`build_ruka_preview.py`（生成预览、检查、出检查图）、`decode_lua_assets.py`（解原作 Foundation 等 Lua）、`adv_inventory.py`、`adv_args.py`（统计原作演出指令）、`lua_method_params.py`（读 C# 参数名）、`inspect_prefab.py`（看特效预制体）、`match_pose.py`（拿参考图对表情）、`ruka_chars.py`（渲染立绘差分）、`adv_sheet.py`（某个角色全部表情一览）、`bg_find.py`（按名字找解包背景）、`list_adv_faces.py`（列出某个角色有哪些姿势和表情）。都用 ComfyUI 的 Python 加 `-I` 跑，解包库只读。
- 安科原文：`D:\stsmod\outputs\garden-recall-story-20261116\anko\anko.txt`（EPUB 复制后解出的纯文本，374 段）。脚本 `..\31o-gaipai-resume-20261115\tools\anko_extract.py`、`anko_grep.py`，用 ComfyUI 的 Python 加 `-I` 跑。
- 原作调研：统筹共享笔记 `31a-story-research-20261114.md`、`hbrgo-anko-fulltext-research-20261115.md`。
- 安科目录在导出本 #0002（主楼目录），里面的楼号和导出本对不上，按内容关键词找。
