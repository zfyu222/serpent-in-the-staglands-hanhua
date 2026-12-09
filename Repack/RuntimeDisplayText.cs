using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

internal static class RuntimeDisplayText
{
    private static readonly Dictionary<string, string> Labels = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        { "Available stat points remain after character creation, and you may distribute at any time after. Skills and spells can be found within your character sheet", "创建角色后仍可分配剩余属性点。技能和法术可在角色面板中查看。" },
        { "Available stat points remain after character creation, and you may distribute at any time after. Skills and spells can be found within your character sheet.", "创建角色后仍可分配剩余属性点。技能和法术可在角色面板中查看。" },
        { "Str unlocks combat grades & determines hit damage with all weapons, giving a natural bonus to hit damage.", "力量解锁战斗等级，提高各类武器的命中伤害。" },
        { "Per increases natural hit chance for spells and combat. Hit chance is rolled against a target's dodge chance.", "感知提高攻击与法术的基础命中率。命中检定与目标闪避率对抗。" },
        { "Int unlocks spell grades & adds potency to spells that curse and deal damage. (spell specific)", "智力解锁法术等级，增强部分诅咒和伤害法术。" },
        { "Occ unlocks spell grades, builds spell resistance & adds potency to spells that buff, block and shield party. (spell specific)", "神秘学解锁法术等级，提高法术抗力，并增强部分队伍增益和防护法术。" },
        { "Dex unlocks combat grades & increases initial cast speed for spells and natural attack speed.", "灵巧解锁战斗等级，提高基础施法速度和攻击速度。" },
        { "Select All (V)", "全选（V）" },
        { "Quick Slots", "快捷栏" },
        { "Journal (J)", "日志（J）" },
        { "Options (Esc)", "选项（Esc）" },
        { "Quick Save (Q)", "快速存档（Q）" },
        { "Inventory (I)", "物品栏（I）" },
        { "Character (C)", "角色（C）" },
        { "Map (M)", "地图（M）" },
        { "Reform Party", "重整队伍" },
        { "Stop All", "全部停止" },
        { "Spell Specific", "法术专属修正" },
        { "Cumulative Item Mod for Armor Class", "装备对护甲等级的累计修正" },
        { "Cumulative Item Mod for Physical Damage", "装备对物理伤害的累计修正" },
        { "Cumulative Item Mod for Physical Dodge Chance", "装备对物理闪避几率的累计修正" },
        { "Cumulative Item Mod for Spell Dodge Chance", "装备对法术闪避几率的累计修正" },
        { "Cumulative Item Mod for Spell Resistance", "装备对法术抗力的累计修正" },
        { "Cumulative item mod for Cast Speed", "装备对施法速度的累计修正" },
        { "Equipped Weapon Speed", "当前装备武器的速度" },
        { "Botanical Skill: Dunce", "植物学技能：笨蛋" },
        { "Botanical Skill: Half-Wit", "植物学技能：半吊子" },
        { "Botanical Skill: Useless", "植物学技能：不中用" },
        { "Botanical Skill: Dolt", "植物学技能：蠢货" },
        { "Botanical Skill: Lumpish", "植物学技能：木头脑袋" },
        { "[Exit]", "[离开]" },
        { "Running: v.", "运行版本" },
        { "Cannot equip item while polymorphed", "变形时无法装备物品" },
        { "Cannot change equipped items while polymorphed", "变形时无法更换装备" },
        { "The merchant does not have enough emeralds to buy this from you.", "商人的翡翠币不足，无法购买这件物品。" },
        { "Full stack needed to sell item.", "此物品须凑满一组才能出售。" },
    };

    private static readonly Dictionary<string, string> RaceBonuses = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        { "Celestials: +1 Fearful Light", "天界者：惊惧之光 +1" },
        { "Unshaken: +1 Rally", "不动如山：集结 +1" },
        { "Fire Weavers: .2 AS Buff", "织火者：攻击速度加成 0.2" },
        { "Blood Omens: +1 Feverish Haze", "血兆者：热病迷雾 +1" },
        { "Disciples: +5 HP", "门徒：生命值 +5" },
        { "Faithful: +5d1 to Phys DC & Spell DC against humans", "忠诚信徒：对抗人类时，物理和法术闪避检定各 +5d1" },
        { "Sapphires: +10% emeralds to sold items", "蓝宝石族：出售物品时，所得翡翠币 +10%" },
        { "Onyx: +1 Per", "缟玛瑙：感知 +1" },
        { "Citrines: +1 Linguistics", "黄水晶族：语言学 +1" },
        { "Weepers: +2d1 Phys Dmg with shield", "哭泣者：装备盾牌时，物理伤害 +2d1" },
        { "Horned Ladies: +5d1 Phys Hit Chance when underground", "角冠女士：在地下时，物理命中检定 +5d1" },
        { "Quezhev: +2d1 Phys Dmg with whip", "奎热夫：使用鞭类武器时，物理伤害 +2d1" },
        { "Vestine: +1 Occ", "维斯廷：神秘学 +1" },
        { "Macha: +5d1 Spell DC & Phys DC against monsters", "玛查：对抗怪物时，法术和物理闪避检定各 +5d1" },
    };

    private static readonly Regex BonusWhitespace = new Regex(@"\s+");
    private static readonly Regex BonusColon = new Regex(@"\s*[:：]\s*");
    private static readonly Regex BookMarker = new Regex(@"(?m)^[\t ]*@@@[\t ]*\r?\n|(?<!@)@@@(?!@)");
    private static readonly Regex BookFormula = new Regex(@"\d+d\([^\r\n()]+\)");
    private static readonly Regex FormulaVariable = new Regex(
        @"(?<![A-Za-z])(?:Number of Unbroken Successful Hits|Raw Phys Dmg Output|Dmg Output|Skill Points|Int|Occ|Str|Dex|Per)(?![A-Za-z])");
    private static readonly Regex BookStatVariable = new Regex(
        @"(?:(?<![A-Za-z])|(?<=\dd))(?:Full ?Int|Full ?Occ|IntMod|OccMod|Intelligence #|Occult #)(?![A-Za-z])");
    private static readonly Regex ItemStat = new Regex(
        @"(?im)^\[(Damage|AS|AC|CS|PHYS DC|SPELL DC|SR):(?=[^\]\r\n]+\])");
    private static readonly Regex InventoryStat = new Regex(@"(?m)^(Weapon Dmg|Attack Speed|Armor Class):");
    private static readonly Regex ItemValue = new Regex(
        @"(?m)^Value(?: for stack of (\d+))?:[ \t]*(\d+)[ \t]*\$(?=[ \t]*\r?$)");
    private static readonly Regex ItemQuantity = new Regex(@"(?m)^Quantity:[ \t]*(\d+)(?=[ \t]*\r?$)");
    private static readonly Regex ItemWeapon = new Regex(@"(?m)^Wpn Type:[ \t]*([^\r\n]*?)[ \t]*(?=\r?$)");
    private static readonly Dictionary<string, string> ItemStats = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        { "Damage", "伤害" }, { "AS", "攻击速度" }, { "AC", "护甲等级" }, { "CS", "施法速度" },
        { "PHYS DC", "物理闪避几率" }, { "SPELL DC", "法术闪避几率" }, { "SR", "法术抗力" },
        { "Weapon Dmg", "武器伤害" }, { "Attack Speed", "攻击速度" }, { "Armor Class", "护甲等级" },
    };
    private static readonly Dictionary<string, string> WeaponTypes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        { "Light", "轻型武器" }, { "Heavy", "重型武器" }, { "Range", "远程武器" }, { "Elixir", "灵药" },
    };
    private static readonly Dictionary<string, string> HealthStates = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        { "Near Death", "濒死" }, { "Mortally Wounded", "伤重垂危" }, { "Wounded", "重创" },
        { "Badly Injured", "伤势较重" }, { "Injured", "受伤" }, { "Impaired", "行动受限" },
        { "Flesh Wounds", "皮肉伤" }, { "Bruised", "淤伤" }, { "Scratched", "擦伤" }, { "Unhurt", "毫发无伤" },
    };
    private static readonly Regex BarLines = new Regex(@"\A([^\r\n]+)(?:(\r?\n)([^\r\n]*))?");
    private static readonly Regex ExitChoice = new Regex(
        @"\A([ \t]*(?:\[[0-9a-fA-F]{6}\])?[1-5]\.[ \t]*(?:\[[0-9a-fA-F]{6}\])?)\[Exit\]((?:\[-\])?[ \t]*)\z");
    private static readonly Regex BindSoulChoice = new Regex(
        @"\[[Bb]ind soul(?<command> to (?:you(?:r)? will|your bidding)\.?)?\](?=(?:\[-\])?\s*\z)");
    private static readonly Regex JournalHeading = new Regex(
        @"(?m)^((?:\[666666\]|\[51483a\])+)(?:与([^\r\n]+?)的对话：|Conversation with ([^\r\n]+?):)(?=\r?$)");
    private static readonly Regex GradeLabel = new Regex(@"\AGrade[ \t]+(\d+)[ \t]*\z");
    private static readonly Regex CombatGradeLabel = new Regex(@"\AGrade[ \t]+- (\d+) total STR \+ DEX(\d+) - \1 total STR \+ DEX[ \t]*\z");
    private static readonly Dictionary<string, string> EncounterTypes = new Dictionary<string, string>(
        RuntimeEncounterTypes.Translations, StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> FormulaVariables = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        { "Number of Unbroken Successful Hits", "连续命中次数" },
        { "Raw Phys Dmg Output", "原始物理伤害" },
        { "Dmg Output", "伤害值" },
        { "Skill Points", "技能点" },
        { "FullInt", "总智力" },
        { "Full Int", "总智力" },
        { "FullOcc", "总神秘学" },
        { "Full Occ", "总神秘学" },
        { "IntMod", "智力修正" },
        { "OccMod", "神秘学修正" },
        { "Intelligence #", "智力值" },
        { "Occult #", "神秘学值" },
        { "Int", "智力" },
        { "Occ", "神秘学" },
        { "Str", "力量" },
        { "Dex", "灵巧" },
        { "Per", "感知" },
    };

    private static readonly Dictionary<string, string> HotkeyCaptions = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        { "Select All", "全选" },
        { "Quick Save", "快速存档" },
        { "Character Sheet", "角色面板" },
        { "Journal", "日志" },
        { "Options", "选项" },
        { "Inventory", "物品栏" },
        { "Quick Aptitude", "快捷资质" },
        { "Quick Spell Book", "快捷法术书" },
        { "Quick War Book", "快捷战斗书" },
        { "Attack", "攻击" },
        { "Map", "地图" },
    };
    private const string ScrollColor = "[2c2c2c]";

    internal static string Label(string input)
    {
        if (string.IsNullOrEmpty(input))
            return input;
        string text = input.Trim();
        string translated;
        if (Labels.TryGetValue(text, out translated))
            return translated;
        if (text.IndexOf("的对话：", StringComparison.Ordinal) >= 0 ||
            text.IndexOf("Conversation with ", StringComparison.Ordinal) >= 0)
        {
            translated = JournalHeading.Replace(input, match => match.Groups[1].Value + "与" +
                NpcCaption(match.Groups[2].Success ? match.Groups[2].Value : match.Groups[3].Value) + "的对话：");
            if (translated != input)
                return translated;
        }
        if (text.IndexOf("[Exit]", StringComparison.Ordinal) >= 0)
        {
            Match exit = ExitChoice.Match(input);
            if (exit.Success)
                return exit.Groups[1].Value + "[离开]" + exit.Groups[2].Value;
        }
        if (text.IndexOf("bind soul", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            translated = BindSoulChoice.Replace(input, match => match.Groups["command"].Success
                ? "[束缚灵魂，使其听命]" : "[束缚灵魂]");
            if (translated != input)
                return translated;
        }
        translated = RaceBonus(input);
        if (translated != input)
            return translated;
        if (text.StartsWith(ScrollColor, StringComparison.Ordinal))
        {
            string scrollText = text.Substring(ScrollColor.Length).Trim();
            if (RuntimeScrollText.Translations.TryGetValue(scrollText, out translated)
                || Labels.TryGetValue(scrollText, out translated))
                return ScrollColor + translated;
            string markedText = scrollText.Replace("\r\n", "\n").Replace("\n", "______");
            if (markedText != scrollText && RuntimeScrollText.Translations.TryGetValue(markedText, out translated))
                return ScrollColor + translated.Replace("______", "\n");
        }
        int shortcut = text.LastIndexOf(" (", StringComparison.Ordinal);
        if (shortcut > 0 && shortcut + 3 < text.Length && text.EndsWith(")", StringComparison.Ordinal)
            && HotkeyCaptions.TryGetValue(text.Substring(0, shortcut), out translated))
        {
            string key = text.Substring(shortcut + 2, text.Length - shortcut - 3);
            if (IsKeyName(key))
                return translated + "（" + key + "）";
        }
        if (text.StartsWith("Mod: ", StringComparison.Ordinal))
        {
            string value = text.Substring("Mod: ".Length);
            if (value.EndsWith(" sec.", StringComparison.Ordinal))
                return "修正：" + value.Substring(0, value.Length - " sec.".Length) + " 秒";
            if (value == "0")
                return "修正：0";
        }
        const string available = "Available Points: ";
        const string pouches = " brewing pouches @";
        const string stock = "Store: ";
        const string remap = "Press key to set ";
        const string version = "Running: v. ";
        const string spellSpecific = "Spell Specific ";
        if (text.StartsWith(available, StringComparison.Ordinal) && IsNumber(text.Substring(available.Length)))
            return "可用点数：" + text.Substring(available.Length);
        if (text.Length > 2 + pouches.Length && text.StartsWith("@ ", StringComparison.Ordinal)
            && text.EndsWith(pouches, StringComparison.Ordinal))
        {
            string count = text.Substring(2, text.Length - pouches.Length - 2);
            if (IsNumber(count))
                return "@ " + count + " 个酿药袋 @";
        }
        if (text.Length > stock.Length + 2 && text.StartsWith(stock, StringComparison.Ordinal)
            && text.EndsWith(" $", StringComparison.Ordinal))
        {
            string amount = text.Substring(stock.Length, text.Length - stock.Length - 2);
            if (IsNumber(amount))
                return "商店持有翡翠币：" + amount;
        }
        if (text.StartsWith(remap, StringComparison.Ordinal))
            return "请按键设置：" + text.Substring(remap.Length);
        if (text.StartsWith(version, StringComparison.Ordinal) && IsNumber(text.Substring(version.Length)))
            return "运行版本 v. " + text.Substring(version.Length);
        if (text.StartsWith(spellSpecific, StringComparison.Ordinal))
            return "法术专属修正 " + text.Substring(spellSpecific.Length);
        const string seconds = " sec.";
        if (text.EndsWith(seconds, StringComparison.Ordinal))
        {
            string value = text.Substring(0, text.Length - seconds.Length);
            if (IsNumber(value))
                return value + " 秒";
        }
        return input;
    }

    private static bool IsKeyName(string key)
    {
        foreach (char c in key)
            if (!char.IsLetterOrDigit(c) && " _+-/.,[]".IndexOf(c) < 0)
                return false;
        return true;
    }

    private static bool IsNumber(string value)
    {
        decimal number;
        return decimal.TryParse(value, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out number);
    }

    internal static string NpcCaption(string input)
    {
        string translated;
        return input != null && RuntimeNpcNames.Translations.TryGetValue(input, out translated) ? translated : input;
    }

    internal static string MapPlace(string input)
    {
        string translated;
        return input != null && RuntimeMapPlaces.Translations.TryGetValue(input, out translated) ? translated : input;
    }

    internal static string EncounterCaption(string input, string enemy, string player)
    {
        string translated;
        if (string.IsNullOrEmpty(input) || string.IsNullOrEmpty(enemy) || !EncounterTypes.TryGetValue(enemy, out translated))
            return input;
        int enemyIndex = input.LastIndexOf(enemy, StringComparison.OrdinalIgnoreCase);
        if (enemyIndex < 0)
            return input;
        int playerIndex = string.IsNullOrEmpty(player) ? -1 : input.IndexOf(player, StringComparison.Ordinal);
        if (playerIndex >= 0 && enemyIndex >= playerIndex && enemyIndex < playerIndex + player.Length)
            return input;
        return input.Substring(0, enemyIndex) + translated + input.Substring(enemyIndex + enemy.Length);
    }

    internal static string BookGrade(string input)
    {
        if (string.IsNullOrEmpty(input))
            return input;
        Match grade = GradeLabel.Match(input);
        if (grade.Success)
            return "等级 " + grade.Groups[1].Value;
        grade = CombatGradeLabel.Match(input);
        return grade.Success ? "等级 " + grade.Groups[2].Value + " - 力量与灵巧合计 " + grade.Groups[1].Value : input;
    }

    internal static string CharacterBar(string input, bool npc)
    {
        if (string.IsNullOrEmpty(input))
            return input;
        Match lines = BarLines.Match(input);
        if (!lines.Success)
            return input;
        string name = lines.Groups[1].Value;
        string status = lines.Groups[3].Value;
        string translated;
        if (HealthStates.TryGetValue(status, out translated))
            status = translated;
        return (npc ? NpcCaption(name) : name) + lines.Groups[2].Value + status + input.Substring(lines.Length);
    }

    internal static string RaceTrait(string input)
    {
        string translated;
        if (input == null)
            return input;
        string text = input.Trim();
        if (RuntimeRaceTraits.Translations.TryGetValue(text, out translated))
            return translated;
        return text == "Citrones" ? "黄水晶族" : RaceBonus(input);
    }

    private static string RaceBonus(string input)
    {
        if (input.Length > 192 || (input.IndexOf(':') < 0 && input.IndexOf('：') < 0))
            return input;
        int prefix = input.StartsWith("[ffffff]", StringComparison.OrdinalIgnoreCase) ? 8 : 0;
        string text = BonusColon.Replace(BonusWhitespace.Replace(input.Substring(prefix).Trim(), " "), ": ");
        string translated;
        return RaceBonuses.TryGetValue(text, out translated)
            ? input.Substring(0, prefix) + translated : input;
    }

    internal static string BookDetails(string input)
    {
        if (string.IsNullOrEmpty(input))
            return input;
        string text = BookMarker.Replace(input, "");
        text = BookStatVariable.Replace(text, match => FormulaVariables[match.Value]);
        return BookFormula.Replace(text, formula => FormulaVariable.Replace(formula.Value, match => FormulaVariables[match.Value]));
    }

    internal static string ItemDetails(string input)
    {
        if (string.IsNullOrEmpty(input))
            return input;
        string result = ItemValue.Replace(input, match => (match.Groups[1].Success
            ? "整组价值（" + match.Groups[1].Value + " 件）：" : "价值：") + match.Groups[2].Value + " $");
        result = ItemQuantity.Replace(result, match => "数量：" + match.Groups[1].Value);
        result = ItemWeapon.Replace(result, match =>
        {
            string type = match.Groups[1].Value;
            if (type.Length == 0)
                return "";
            string translated;
            return "武器类型：" + (WeaponTypes.TryGetValue(type, out translated) ? translated : type);
        });
        result = ItemStat.Replace(result, match => "[" + ItemStats[match.Groups[1].Value] + "：");
        return InventoryStat.Replace(result, match => ItemStats[match.Groups[1].Value] + "：");
    }

    internal static string QuickName(string input, string group)
    {
        string translated;
        return input != null && RuntimeQuickNames.Translations.TryGetValue(group + "/" + input.Trim(), out translated)
            ? translated : input;
    }
}
