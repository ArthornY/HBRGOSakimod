# 31A 庭园回忆原稿与配图

2026-12-14 从 Etonhouse 的剧情工坊取回。原始交接保存在[私有库的独立提交](https://github.com/ArthornY/HBRGOSakiMod-dev/tree/6f9141914a2c1dcd4a6ccdee7da25b58da88f2f7/garden-recovery-to-mac-20261214)。[交接清单](MANIFEST.json) 包含 337 个文件，清单自身的 SHA-256 为 `1f04076fd4f33efaf48756e8b814f02ff402ff0466795c5608f37af0a9026249`。这组文件未随工坊 1.4.0.15 发布。

## 接入范围

| 角色 | 31O 视角升级回忆 | 相遇页 | 引用图片 |
| --- | --- | --- | --- |
| 茅森月歌 `ruka` | 7 段，77 行 | 沿用原事件 | 36 |
| 东城司 `tsukasa` | 7 段，89 行 | 录音室，25 行 | 38 |
| 朝仓可怜／可镰 `karen` | 7 段，88 行 | 健身房，23 行 | 33 |
| 逢川惠 `megumi` | 7 段，100 行 | 沿用原事件 | 26 |
| 国见玉 `tama` | 7 段，116 行 | 广场，22 行 | 36 |

[原始预览](standalone/story/events) 保留编辑器菜单。转换时按页面 ID 将 R1 至 R7 映射为角色的实际升级等级，移除预览菜单和测试跳转。MEET 仅替换 31O 在相应事件中的单行姓名占位，沿用原选项、奖励、相遇标记和后续页。没有为 30A、小萤或和泉由希生成缺失的升级台词。

- [运行剧本](../../runtime/story/memory_upgrades) 共 5 份升级剧本和 3 份相遇页。角色在某句没有指定立绘时沿用上一句，显式空数组会清空舞台。
- [运行配图](../../runtime/images/story/memory_upgrades) 收录全部 169 张预览 PNG，含 85 张完整立绘差分。清单中的 `standalone/images/story/` 对应此目录，文件内容和子目录结构保持原样。
- [正文和大纲](story-source/31a)、[生成脚本](story-source/tools)、[原图和分层素材](original-sources)、[格式说明](reference) 与[表情验收样例](test-only) 只在源码中保存。原脚本包含制作电脑的路径。测试用的眼嘴图片只供核对格式，正式立绘的眨眼和口型裁片仍缺失。

## 核对与重新生成

在 `Rewrite` 下运行 `python3 tools/import_garden.py`，检查交接文件的字节数、哈希、图片引用和运行剧本。追加 `--write` 可用原始预览重新生成上述 8 份 JSON，会覆盖这些运行文件。该工具使用 Python 3.9 及以上版本的标准库，不执行取回的制作脚本。

[升级回忆检查](../../tests/RecollectionChecks.cs) 和[相遇事件检查](../../tests/MeetingChecks.cs) 比较原文、级别、视角、图片路径和奖励跳转。实机验收时，可用控制台命令 `hbrmemory preview ruka 1 31o` 在休息站预览第一段，预览不改已读记录。还需手动核对自然升级、跳过、二次读档及联机时其他玩家的画面。
