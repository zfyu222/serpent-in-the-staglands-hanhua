using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;

const string text = "1. \n我钦佩他们的雄心，不\n愿看到热忱熄灭。?\n下一句";
var data = new tk2dTextMeshData { maxChars = 100, scale = new Vector3(1, 1, 1) };
var font = (tk2dFontData)RuntimeHelpers.GetUninitializedObject(typeof(tk2dFontData));
var printable = new tk2dFontChar { advance = 6, p1 = new Vector3(5, 8, 0) };
var fallback = new tk2dFontChar {
    advance = 6, p1 = new Vector3(5, 8, 0), uv0 = new Vector3(.75f, .5f, 0)
};
font.lineHeight = 10;
font.useDictionary = true;
font.charDict = new Dictionary<int, tk2dFontChar> { [0] = fallback, ['?'] = fallback };
foreach (char character in text)
    if (character != '\n' && character != '?') font.charDict[character] = printable;

var positions = new Vector3[400];
var uv = new Vector2[400];
var gradient = new Vector2[400];
var colors = new Color32[400];
var geometry = tk2dTextGeomGen.Data(data, font, text);
int previous = tk2dTextGeomGen.SetTextMeshGeom(positions, uv, gradient, colors, 0, geometry);
if (previous != text.Length || uv[12].x != .75f)
    throw new Exception("The previous dictionary should emit a fallback quad for the first newline.");

var preserve = typeof(ChineseLabels).GetMethod("PreserveMeshControls", BindingFlags.Static | BindingFlags.NonPublic);
preserve.Invoke(null, new object[] { font.charDict });
int corrected = tk2dTextGeomGen.SetTextMeshGeom(positions, uv, gradient, colors, 0, geometry);
if (corrected != text.Length - 3 || positions[12].y >= positions[0].y)
    throw new Exception("A newline should move the following character to the next line without emitting a quad.");
int questions = 0;
for (int i = 0; i < corrected; i++)
    if (uv[i * 4].x == .75f) questions++;
if (questions != 1)
    throw new Exception("The genuine question mark must remain visible.");
Console.WriteLine($"Toolkit geometry: {previous} -> {corrected} quads, 3 line breaks, 1 genuine question mark.");

const string tabText = "力\t量?";
geometry = tk2dTextGeomGen.Data(data, font, tabText);
font.charDict['力'] = printable;
font.charDict['量'] = printable;
int tabQuads = tk2dTextGeomGen.SetTextMeshGeom(positions, uv, gradient, colors, 0, geometry);
if (tabQuads != tabText.Length || positions[4] != positions[7] ||
    positions[8].x - positions[0].x != printable.advance * 2 || uv[12].x != .75f)
    throw new Exception("Tab should produce blank spacing instead of a fallback glyph.");
Console.WriteLine("Toolkit geometry: tab has zero-area geometry and one space of advance.");

var helper = typeof(ChineseLabels);
const BindingFlags privateStatic = BindingFlags.NonPublic | BindingFlags.Static;
var fitSpacing = helper.GetMethod("FitLabelSpacing", privateStatic);
if ((float)fitSpacing.Invoke(null, new object[] { -2f, 12, 1f, 12 }) != 0f ||
    (float)fitSpacing.Invoke(null, new object[] { -2f, 12, 1f, 48 }) != 1f)
    throw new Exception("Single-line quick captions must fit, and taller labels must keep their line gap.");
data.lineSpacing = -3f;
geometry = tk2dTextGeomGen.Data(data, font, "力\n量");
tk2dTextGeomGen.SetTextMeshGeom(positions, uv, gradient, colors, 0, geometry);
float originalGap = positions[0].y - positions[4].y;
var chineseFonts = (Dictionary<tk2dFontData, tk2dFontData>)helper.GetField("meshOriginals", privateStatic).GetValue(null);
chineseFonts.Add(font, font);
tk2dTextGeomGen.SetTextMeshGeom(positions, uv, gradient, colors, 0, geometry);
if (originalGap != 7f || positions[0].y - positions[4].y != 10f)
    throw new Exception("Only replacement fonts should drop the negative original line spacing.");
chineseFonts.Clear();

var fontFit = helper.GetMethod("FitMeshFont", privateStatic);
var originalCapital = new tk2dFontChar {
    p0 = new Vector3(0, .11f, 0), p1 = new Vector3(.10f, .01f, 0), advance = .07f
};
var capital = new CharacterInfo { maxY = 18, minY = 0, advance = 16 };
var ideograph = new CharacterInfo { maxY = 20, minY = -2, advance = 24 };
object[] fit = { originalCapital, .12f, capital, ideograph, 0f, 0f, 0f };
fontFit.Invoke(null, fit);
if (Math.Abs((float)fit[6] + 20 * (float)fit[5] - .11f) > .00001f ||
    Math.Abs((float)fit[6] - 2 * (float)fit[5] - .01f) > .00001f ||
    Math.Abs(16 * (float)fit[4] - .07f) > .00001f)
    throw new Exception("The replacement glyphs do not fit the original bitmap text row.");

var wrap = helper.Assembly.GetType("MeshTextLayout").GetMethod("Wrap", privateStatic);
const string answer = "1. 我钦佩他们的雄心，以及探索新大陆、求知的渴望，不愿看到这份热忱就此熄灭。";
foreach (char character in answer)
    font.charDict[character] = printable;
string formatted = (string)wrap.Invoke(null, new object[] { answer, font.charDict, 180f, 0f });
if (!formatted.StartsWith("1. 我", StringComparison.Ordinal) || !formatted.Contains("\n") ||
    formatted.Replace("\n", "") != answer || formatted.Contains("\n，") || formatted.Contains("\n。"))
    throw new Exception("The opening answer must wrap without losing text, isolating its number or leading with punctuation.");

var display = helper.Assembly.GetType("RuntimeDisplayText");
string raceBonus = (string)display.GetMethod("RaceTrait", privateStatic)
    .Invoke(null, new object[] { "Celestials: +1 Fearful Light" });
if (raceBonus != "天界者：惊惧之光 +1" ||
    ChineseLabels.DisplayLabelText("Celestials: +1 Fearful\nLight") != raceBonus ||
    ChineseLabels.DisplayLabelText("[ffffff]Celestials：\u00a0+1 Fearful Light") != "[ffffff]" + raceBonus ||
    ChineseLabels.DisplayLabelText("Journal: Celestials: +1 Fearful Light") != "Journal: Celestials: +1 Fearful Light" ||
    ChineseLabels.DisplayLabelText("Cumulative Item Mod for Armor Class") != "装备对护甲等级的累计修正" ||
    ChineseLabels.DisplayControlText("Festering Ooze", "Tooltip", "QS Parent", "Quick Spells") != "溃烂黏液" ||
    ChineseLabels.DisplayControlText("Celestials", "Race Attribute 1", "Race Attributes", "Race") != "天界者" ||
    ChineseLabels.DisplayControlText("Frost Jackal", "Frost Jackal", "Race Attributes", "Race") != "霜豺" ||
    ChineseLabels.DisplayControlText("Frost Jackal", "Frost Jackal", "Race Attributes", "Other") != "Frost Jackal" ||
    ChineseLabels.DisplayControlText("Festering Ooze", "Name Label", "Name", "Arbitration Parent") != "Festering Ooze")
    throw new Exception("Character modifiers and quick-slot captions must use the approved text in their own UI.");
const string rawBook = "恶臭蔓延\n@@@\n魔法伤害：1d1 + 1d(FullInt/2)";
const string localizedBook = "恶臭蔓延\n魔法伤害：1d1 + 1d(总智力/2)";
if (ChineseLabels.DisplayControlText(rawBook, "Label", "Scroll View", "Spells Parent") != localizedBook ||
    ChineseLabels.DisplayControlText("fdasfdasfasd", "Label", "Scroll View", "Spells Parent") != "" ||
    ChineseLabels.DisplayControlText("fdasfdasfasd", "Label", "Scroll View", "Other") != "fdasfdasfasd" ||
    ChineseLabels.DisplayControlText(rawBook, "Label 1", "Scroll View", "Book") != localizedBook ||
    ChineseLabels.DisplayControlText(rawBook, "Label", "Scroll View", "Incantation Parent") != rawBook ||
    ChineseLabels.DisplayControlText("1d(2 + Number of Unbroken Successful Hits) + 2d(1dIntMod)",
        "Label", "Scroll View", "Combat Parent") != "1d(2 + 连续命中次数) + 2d(1d智力修正)" ||
    ChineseLabels.DisplayControlText("持续时间：5+IntMod\n（IntMod = Intelligence # > 10）",
        "Label", "Scroll View", "Spells Parent") != "持续时间：5+智力修正\n（智力修正 = 智力值 > 10）")
    throw new Exception("Only book descriptions should hide section markers and localize formula variables.");
const string rawItem = "灵药瓶\n\nValue: 10$\nQuantity: 100\n[Damage: 0d1]\n[AS: 3.5]\n[AC: 2]\n[CS: 2.5]\n[Phys DC: -1]\n[SPELL DC: 5]\n[SR: 3]\nWpn Type: Elixir";
const string localizedItem = "灵药瓶\n\n价值：10 $\n数量：100\n[伤害： 0d1]\n[攻击速度： 3.5]\n[护甲等级： 2]\n[施法速度： 2.5]\n[物理闪避几率： -1]\n[法术闪避几率： 5]\n[法术抗力： 3]\n武器类型：灵药";
if (ChineseLabels.DisplayItemDetails(rawItem) != localizedItem ||
    ChineseLabels.DisplayItemDetails("Value for stack of 3: 34 $\r\nWpn Type: Heavy") != "整组价值（3 件）：34 $\r\n武器类型：重型武器" ||
    ChineseLabels.DisplayItemDetails("Weapon Dmg: 1d9\nAttack Speed: 3.5\nArmor Class: 2") != "武器伤害： 1d9\n攻击速度： 3.5\n护甲等级： 2" ||
    ChineseLabels.DisplayLabelText("Cannot change equipped items while polymorphed\n \n") != "变形时无法更换装备" ||
    ChineseLabels.DisplayItemDetails("[abcdef]Value: 30$ in lore\n[Other: 3]") != "[abcdef]Value: 30$ in lore\n[Other: 3]")
    throw new Exception("Merchant and inventory captions must preserve quantities, dice, color tags and description text.");
string npc = (string)display.GetMethod("NpcCaption", privateStatic).Invoke(null, new object[] { "Erlein" });
if (npc != "厄莱因" || ChineseLabels.DisplayLabelText("Erlein") != "Erlein")
    throw new Exception("The NPC caption must localize independently of the English identity.");
if (ChineseLabels.DisplayLabelText("[666666]与Erlein的对话：\n\n对白") != "[666666]与厄莱因的对话：\n\n对白" ||
    ChineseLabels.DisplayLabelText("[51483a][51483a]Conversation with Erlein:\r\n\r\n对白") !=
        "[51483a][51483a]与厄莱因的对话：\r\n\r\n对白" ||
    ChineseLabels.DisplayLabelText("Conversation with Erlein: notes") != "Conversation with Erlein: notes" ||
    ChineseLabels.DisplayLabelText("Running: v.") != "运行版本" ||
    ChineseLabels.DisplayLabelText("Running: v. 19") != "运行版本 v. 19")
    throw new Exception("Journal headers and the startup version must retain names, colors and version values.");
if (ChineseLabels.DisplayLabelText("1. [Exit]") != "1. [离开]" ||
    ChineseLabels.DisplayLabelText("[Exit]") != "[离开]" ||
    ChineseLabels.DisplayLabelText("[ffffff]1. [Exit][-]") != "[ffffff]1. [离开][-]" ||
    ChineseLabels.DisplayLabelText("Journal: [Exit]") != "Journal: [Exit]")
    throw new Exception("Only the displayed exit choice should be translated.");
if (ChineseLabels.DisplayLabelText("[ffffff]1. 留下吧。[Bind soul][-]") != "[ffffff]1. 留下吧。[束缚灵魂][-]" ||
    ChineseLabels.DisplayLabelText("3. 你得听我的。[Bind soul to you will.]") != "3. 你得听我的。[束缚灵魂，使其听命]" ||
    ChineseLabels.DisplayLabelText("2. [Bind soul to your bidding]") != "2. [束缚灵魂，使其听命]" ||
    ChineseLabels.DisplayLabelText("日志 [Bind soul] 附录") != "日志 [Bind soul] 附录")
    throw new Exception("Dialogue choice annotations must localize without changing answer or color markup.");
var mapPlace = display.GetMethod("MapPlace", privateStatic);
if ((string)mapPlace.Invoke(null, new object[] { "Lumen Forten" }) != "卢门福滕" ||
    (string)mapPlace.Invoke(null, new object[] { "Player's Marker" }) != "Player's Marker")
    throw new Exception("Map text must localize known places and keep player marker names.");
var bookGrade = display.GetMethod("BookGrade", privateStatic);
if ((string)bookGrade.Invoke(null, new object[] { "Grade  - 21 total STR + DEX2 - 21 total STR + DEX" })
    != "等级 2 - 力量与灵巧合计 21")
    throw new Exception("The combat grade must keep the rank and both ability requirements.");
var encounterCaption = display.GetMethod("EncounterCaption", privateStatic);
var localizedEncounter = (string)encounterCaption.Invoke(null, new object[] { "Wolves 遇见了 wolves。", "wolves", "Wolves" });
if ((string)encounterCaption.Invoke(null, new object[] { "Wolves 出发了。", "wolves", "Wolves" }) != "Wolves 出发了。" ||
    !localizedEncounter.StartsWith("Wolves 遇见了", StringComparison.Ordinal) || localizedEncounter.Contains("wolves"))
    throw new Exception("An encounter caption must preserve player names and translate the enemy type.");
var barText = display.GetMethod("CharacterBar", privateStatic);
const string rawNpcBar = "Lumen Acolyte\r\nNear Death\n@护盾";
if ((string)barText.Invoke(null, new object[] { rawNpcBar, true }) != "卢门侍从\r\n濒死\n@护盾" ||
    (string)barText.Invoke(null, new object[] { rawNpcBar, false }) != "Lumen Acolyte\r\n濒死\n@护盾")
    throw new Exception("An NPC badge must translate its name and health without rewriting player names or effect lines.");
if (ChineseLabels.DisplayLabelText("Select All (V)") != "全选（V）" ||
    ChineseLabels.DisplayLabelText("Quick War Book (F8)") != "快捷战斗书（F8）" ||
    ChineseLabels.DisplayLabelText("Mod: [ffffff]-0.15 sec.") != "修正：[ffffff]-0.15 秒" ||
    !ChineseLabels.DisplayLabelText("Str unlocks combat grades & determines hit damage with all weapons, giving a natural bonus to hit damage.").StartsWith("力量"))
    throw new Exception("The runtime hints must keep hotkeys, color tags and numeric values.");
if (ChineseLabels.DisplayLabelText("Select All (Joystick1Button19)") != "全选（Joystick1Button19）" ||
    ChineseLabels.DisplayLabelText("Character Sheet (F8)") != "角色面板（F8）" ||
    ChineseLabels.DisplayLabelText("Options (Escape)") != "选项（Escape）" ||
    ChineseLabels.DisplayLabelText("@ 17 brewing pouches @") != "@ 17 个酿药袋 @" ||
    ChineseLabels.DisplayLabelText("Store: 512 $") != "商店持有翡翠币：512" ||
    ChineseLabels.DisplayLabelText("Available Points: 2") != "可用点数：2" ||
    ChineseLabels.DisplayLabelText("0.35 sec.") != "0.35 秒" ||
    ChineseLabels.DisplayLabelText("Store: $") != "Store: $" ||
    ChineseLabels.DisplayLabelText("@ brewing pouches @") != "@ brewing pouches @")
    throw new Exception("Composed display labels must retain their variable values and reject incomplete templates.");
Console.WriteLine("Toolkit/NGUI: bitmap-row bounds, Chinese wrap, NPC caption, stat hints and hotkeys passed.");

const string scrollHelp = "Available stat points remain after character creation, and you may distribute at any time after. Skills and spells can be found within your character sheet";
foreach (string suffix in new[] { "", "." })
{
    if (ChineseLabels.DisplayLabelText("[2c2c2c]" + scrollHelp + suffix) !=
        "[2c2c2c]创建角色后仍可分配剩余属性点。技能和法术可在角色面板中查看。")
        throw new Exception("The character-creation FSM adds an NGUI color prefix before displaying its help.");
}
const string untranslated = "[2c2c2c]Unknown label";
if (ChineseLabels.DisplayLabelText(untranslated) != untranslated)
    throw new Exception("An unrecognized colored label must retain its original formatting.");
if (ChineseLabels.DisplayLabelText("Type Name Here") != "在此输入名称")
    throw new Exception("The character name placeholder must be translated only at display time.");
foreach (var toggle in new[] { "On", "ON", "on", "Off", "OFF", "off" })
{
    string expected = toggle.Length == 2 ? "开" : "关";
    if (ChineseLabels.DisplayLabelText(toggle) != expected)
        throw new Exception("Settings captions must translate without changing the FSM's input text.");
}
if (ChineseLabels.DisplayControlText("High", "Number", "Quality", "Tab 1") != "高" ||
    ChineseLabels.DisplayControlText("Low", "Number", "Quality", "Tab 1") != "低" ||
    ChineseLabels.DisplayControlText("Male", "Label", "Gender", "Arbitration Parent") != "男" ||
    ChineseLabels.DisplayControlText("Female", "Label", "Gender", "Arbitration Parent") != "女" ||
    ChineseLabels.DisplayControlText("Ameythevian", "Label", "Race", "Arbitration Parent") != "阿梅瑟维亚人" ||
    ChineseLabels.DisplayControlText("Male", "Name Label", "Name", "Arbitration Parent") != "Male")
    throw new Exception("Graphics and character selection tokens must have localized captions.");
var scrollEntries = (Dictionary<string, string>)helper.Assembly.GetType("RuntimeScrollText")
    .GetField("Translations", privateStatic).GetValue(null);
if (scrollEntries.Count == 0)
    throw new Exception("The character-creation scroll needs its approved translations.");
foreach (var entry in scrollEntries)
{
    if (ChineseLabels.DisplayLabelText("[2c2c2c]" + entry.Key + " ") != "[2c2c2c]" + entry.Value ||
        ChineseLabels.DisplayLabelText(entry.Key) != entry.Key ||
        ChineseLabels.DisplayLabelText("[2c2c2c]" + entry.Key.Replace("______", "\r\n")) !=
            "[2c2c2c]" + entry.Value.Replace("______", "\n"))
        throw new Exception("A character-creation entry must translate only through its colored scroll label.");
}

RuntimeHelpers.PrepareMethod(typeof(UILabel).GetMethod("ProcessText", BindingFlags.Instance |
    BindingFlags.NonPublic, null, new[] { typeof(bool), typeof(bool) }, null).MethodHandle);
RuntimeHelpers.PrepareMethod(typeof(UILabel).GetMethod("UpdateNGUIText").MethodHandle);
RuntimeHelpers.PrepareMethod(typeof(tk2dTextMesh).GetMethod("FormatText", BindingFlags.Instance |
    BindingFlags.NonPublic, null, new[] { typeof(string).MakeByRefType(), typeof(string) }, null).MethodHandle);
RuntimeHelpers.PrepareMethod(typeof(tk2dTextMesh).GetMethod("GetEstimatedMeshBoundsForString").MethodHandle);
Console.WriteLine("The modified UI layout methods compiled under the test runtime.");
