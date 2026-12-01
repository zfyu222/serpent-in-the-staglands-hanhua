# 翻译操作记录

- 工作流：custom
- 后端：api
- 原文：项目根目录 `serpent-in-the-staglands_text.csv`
- 正式译文：项目根目录 `serpent-in-the-staglands_text_translated.csv`
- 中间产物：`TranslateFiles/`

由 game-translate 技能调用流程程序，使用已授权的直连接口或无头 CLI。正文前完成全文术语整理及冻结。
试译：固定随机样本 → pilot_translate → pilot-report → 主 AI pilot-decide；按需 pilot-retry。
试译用于校准流程和风格，不要求逐句零错误；正式译文仍须完整独立审校和导出验收。
正文翻译 → 草稿校验 → 独立润色 → 独立审校 → 验收导出。

## 正式验收

- 正文总计 42,647 条。保留独立审校记录及定向修正来源，复查后无未决条目。正式 CSV 为 UTF-8 BOM，单列，与原文逐条对应。
- 明确保留属性和状态标签、战斗喊话分隔符、掷骰表达式、`@` 和控制标记。自然语言操作提示正常翻译。游戏要求键入的咒语拼写保持原值。
- 标准档对照物品资源、对话原节点和分支逐项裁决。物品名与说明不一致时，沿用各自原始字段的含义。
- 正式导出报告位于 `reports/final_validation.json`。鼠标提示、翡翠币、咒语、技能公式及本机字体字符覆盖的核验位于 `reports/localized_display_validation.json`。
