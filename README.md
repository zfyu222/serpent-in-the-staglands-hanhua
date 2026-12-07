# 《斯塔格兰的蛇蝎》简体中文汉化

[下载补丁](https://github.com/zfyu222/serpent-in-the-staglands-hanhua/releases/) · [问题反馈](https://github.com/zfyu222/serpent-in-the-staglands-hanhua/issues)

适用版本为 Windows Steam Build 12904790，Unity 5.4.2f2 Mono。版本 1.0 覆盖 42,647 处正文和 9 张贴图。

## 游戏信息
- 原名：Serpent in the Staglands
- 中文名：《鹿原之蛇》（暂译）
- 开发商、发行商：Whalenought Studios
- 发行平台：Steam（App ID 335120），2015 年 5 月 28 日发售。本机 Build ID 为 `12904790`。
- 引擎：Unity 5.4.2f2，Mono（据 Windows Player、资源头及托管程序集确认）
- 原语言：英语。Steam 商店标注支持英语界面和完整音频。

## 游戏简介

这是一款受桌上角色扮演启发的队伍制 CRPG。玩家扮演受困凡间的神祇，在寒冷的鹿原半岛招募同伴、探索各处聚落，并在险恶的环境中求生。游戏强调自主探索和调查，地图不会自动标注任务目标。[Steam 商店](https://store.steampowered.com/app/335120/Serpent_in_the_Staglands/)

## 工程文件

- [正文译文](serpent-in-the-staglands_text_translated.csv)和[资源映射](serpent-in-the-staglands_text.mapping.json)
- [贴图译文](serpent-in-the-staglands_images_text_translated.csv)、[位置映射](serpent-in-the-staglands_images_text.mapping.json)及[已审贴图恢复入口](ImageText/recover_release_textures.py)
- [项目翻译配置](TranslateFiles/config/serpent.json)与[冻结术语](TranslateFiles/glossary/r2/freeze_5f6c47eb/built/glossary_reviewed.json)
- [正文提取](extract_text.py)、[贴图导出](export_textures.py)、[Unity 资源回填](repack_text.py)和[字体构建](Repack/BuildLabels.ps1)
- [Windows 增量生成](Repack/build_release_deltas.py)和[增量安装适配器](Repack/install_release.ps1)
- [发布封面来源](Dispatch/Artwork/source.json)

## 开发构建

将本库克隆为 [StaticHanHua 工作区](https://github.com/zfyu222/StaticHanHua/tree/f421b17aa580cd4d555d4ba5ee80f68a8aa668c9) 下的 `Projects/serpent-in-the-staglands`。提取与回填需要工作区的 `Tools/localization` 和 `Tools/image_text`。使用 Python 3.12、UnityPy 1.25.4、TypeTreeGeneratorAPI 0.0.10 与 Pillow。动画编辑另需 OpenCV、NumPy、fontTools。字体构建使用 .NET 8 SDK 和 `Tools/BepInEx/bin/Unity.Mono/Mono.Cecil.dll`（程序集版本 0.10.4.0，可取自 BepInEx 5 的预编译包）。

以下命令在项目目录运行。将 `Game` 指向你自己的未修改 Steam 版本游戏目录。原文本从游戏提取，翻译器读取映射以核对每个原始字段。

```powershell
python extract_text.py --output serpent-in-the-staglands_text.csv
python repack_text.py --destination Build/resources
./Repack/BuildLabels.ps1 -Destination Build/managed -Translation serpent-in-the-staglands_text_translated.csv
```

要重建 v1.0 的联合资源，从另一份已装 v1.0 的本地游戏恢复 9 张已审贴图。恢复时逐张校验 RGBA 哈希。随后用原版游戏数据回填正文和贴图；输出目录须全新。

```powershell
python ImageText/recover_release_textures.py --data "<已汉化游戏目录>/Serpent in the Staglands_Data" --output Build/textures
python repack_text.py --image-manifest Build/textures/IMAGE_PATCH_MANIFEST.json --destination Build/full-resources
```

回填器验证 Unity 对象的源字段与输出回读数据。对外安装载荷由源文件与已验证输出生成增量，安装时核对源和结果的 SHA-256。发布图与安装包分开管理。模糊装饰字沿用原画，个别由程序集拼接的动态文字仍有待排查。
