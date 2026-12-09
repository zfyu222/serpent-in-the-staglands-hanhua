using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

public static class ChineseLabels
{
    private static Font chineseFont;
    private static GameObject holder;
    private static readonly Dictionary<UIFont, UIFont> replacements = new Dictionary<UIFont, UIFont>();
    private static readonly Dictionary<UIFont, UIFont> originals = new Dictionary<UIFont, UIFont>();
    private static readonly Dictionary<tk2dFontData, tk2dFontData> meshReplacements = new Dictionary<tk2dFontData, tk2dFontData>();
    private static readonly Dictionary<tk2dFontData, tk2dFontData> meshOriginals = new Dictionary<tk2dFontData, tk2dFontData>();
    private static Font atlasFont;
    private static Texture2D toolkitAtlas;
    private static string characters;

    public static void Prepare(UILabel label, string text)
    {
        UIFont current = label.bitmapFont;
        if (current == null)
            return;

        bool chinese = ContainsChinese(DisplayBoundLabelText(text, label));
        UIFont original;
        if (originals.TryGetValue(current, out original))
        {
            if (!chinese)
                label.bitmapFont = original;
            return;
        }
        if (!chinese)
            return;

        UIFont replacement;
        if (!replacements.TryGetValue(current, out replacement))
        {
            if (chineseFont == null)
                chineseFont = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "SimHei", "SimSun" }, 32);
            if (chineseFont == null)
                return;
            replacement = NewFontObject(current.name).AddComponent<UIFont>();
            replacement.dynamicFont = chineseFont;
            replacement.defaultSize = current.defaultSize;
            replacement.dynamicFontStyle = current.dynamicFontStyle;
            replacements.Add(current, replacement);
            originals.Add(replacement, current);
        }
        label.bitmapFont = replacement;
    }

    public static void PrepareMesh(tk2dTextMesh label, string text)
    {
        tk2dFontData current = label.font;
        if (current == null)
            return;
        bool chinese = ContainsChinese(DisplayMeshText(label, text));
        tk2dFontData original;
        if (meshOriginals.TryGetValue(current, out original))
        {
            if (!chinese)
                label.font = original;
            return;
        }
        if (!chinese)
            return;
        tk2dFontData replacement;
        if (!meshReplacements.TryGetValue(current, out replacement))
        {
            replacement = BuildMeshFont(current);
            if (replacement == null)
                return;
            meshReplacements.Add(current, replacement);
            meshOriginals.Add(replacement, current);
        }
        label.font = replacement;
    }

    public static string DisplayLabelText(string text)
    {
        // The save-button FSM compares the original placeholder to the input.
        if (text == "Type Name Here")
            return "在此输入名称";
        // Settings FSMs read UILabel.text back and compare the original English state.
        if (string.Equals(text, "on", System.StringComparison.OrdinalIgnoreCase))
            return "开";
        if (string.Equals(text, "off", System.StringComparison.OrdinalIgnoreCase))
            return "关";
        return RuntimeDisplayText.Label(text);
    }

    public static string DisplayBoundLabelText(string text, UILabel label)
    {
        Transform parent = label.transform.parent;
        if (parent != null && parent.parent != null)
            return DisplayControlText(text, label.name, parent.name, parent.parent.name);
        return DisplayLabelText(text);
    }

    public static string DisplayItemDetails(string text)
    {
        return RuntimeDisplayText.ItemDetails(text);
    }

    public static string DisplayControlText(string text, string label, string parent, string group)
    {
        if (label == "Label" && parent == "Scroll View" && group == "Spells Parent" && text == "fdasfdasfasd")
            return "";
        if (parent == "Scroll View" &&
            ((label == "Label" && (group == "Spells Parent" || group == "Combat Parent"))
             || (label == "Label 1" && group == "Book")))
            text = RuntimeDisplayText.BookDetails(text);
        if (parent == "Race Attributes" && group == "Race")
            text = RuntimeDisplayText.RaceTrait(text);
        if (label == "Tooltip")
        {
            switch (parent)
            {
                case "QS Parent": text = RuntimeDisplayText.QuickName(text, "Spell"); break;
                case "QC Parent": text = RuntimeDisplayText.QuickName(text, "Combat"); break;
                case "QA Parent": text = RuntimeDisplayText.QuickName(text, "Aptitudes"); break;
            }
        }
        if (label == "Number" && parent == "Quality")
        {
            if (text == "High") return "高";
            if (text == "Low") return "低";
        }
        if (label == "Label" && group == "Arbitration Parent")
        {
            if (parent == "Gender")
            {
                if (text == "Male") return "男";
                if (text == "Female") return "女";
            }
            if (parent == "Race")
            {
                switch (text)
                {
                    case "Ameythevian": return "阿梅瑟维亚人";
                    case "Lachovinian": return "拉霍维尼亚人";
                    case "Taratorith": return "塔拉托里斯人";
                    case "Varuchov": return "瓦鲁霍夫";
                    case "Pasaaren": return "帕萨伦人";
                }
            }
        }
        return DisplayLabelText(text);
    }

    public static string DisplayMeshText(tk2dTextMesh label, string text)
    {
        if (label.name == "Grade")
            return RuntimeDisplayText.BookGrade(text);
        if (label.name == "Encounter Text" || label.name == "Encounter Text(Clone)")
        {
            PlayMakerFSM encounter = label.GetComponent<PlayMakerFSM>();
            if (encounter != null && encounter.FsmName == "Encounters")
                return RuntimeDisplayText.EncounterCaption(text, encounter.FsmVariables.GetFsmString("My Encounter Type")?.Value,
                    encounter.FsmVariables.GetFsmString("Name")?.Value);
        }
        if ((label.name == "Name" || label.name == "Hover Name") && label.transform.parent != null &&
            (label.transform.parent.name == "Map Pop" || label.transform.parent.name == "Map Pop(Clone)"))
            return RuntimeDisplayText.MapPlace(text);
        if (label.gameObject.name == "Bar Text")
        {
            Transform bar = label.transform.parent;
            if (bar != null && (bar.name == "Bar" || bar.name == "Bar(Clone)") && bar.parent != null)
            {
                string tag = bar.parent.tag;
                return RuntimeDisplayText.CharacterBar(text, tag == "NonPlayer" || tag == "NPC" || tag == "Enemy");
            }
        }
        if (label.gameObject.name == "Race Attribute")
            return RuntimeDisplayText.RaceTrait(text);
        string translated = RuntimeDisplayText.NpcCaption(text);
        if (translated != text && label.gameObject.name == "NPCName")
            return translated;
        return RuntimeDisplayText.Label(text);
    }

    public static void SetChineseLabelSpacing()
    {
        if (chineseFont != null && NGUIText.dynamicFont == chineseFont)
            NGUIText.spacingY = FitLabelSpacing(NGUIText.spacingY, NGUIText.fontSize,
                NGUIText.fontScale, NGUIText.regionHeight);
    }

    private static float FitLabelSpacing(float spacing, int fontSize, float fontScale, int regionHeight)
    {
        float desired = Mathf.Max(1f, spacing);
        if (fontScale > 0f)
            desired = Mathf.Min(desired, Mathf.Max(0f, regionHeight / fontScale - fontSize));
        return desired;
    }

    public static float MeshLineSpacing(float spacing, tk2dFontData font)
    {
        return !object.ReferenceEquals(font, null) && meshOriginals.ContainsKey(font) ? Mathf.Max(0f, spacing) : spacing;
    }

    public static bool TryWrapMesh(tk2dTextMesh label, ref string formatted, string text)
    {
        if (!ContainsChinese(text) || !label.formatting || label.wordWrapWidth <= 0
            || (label.inlineStyling && text.IndexOf('^') >= 0))
            return false;
        tk2dFontData font = label.font;
        float scale = label.scale.x;
        if (font == null || scale <= 0f || font.texelSize.x <= 0f || !meshOriginals.ContainsKey(font))
            return false;
        formatted = MeshTextLayout.Wrap(text, font.charDict, font.texelSize.x * label.wordWrapWidth / scale, label.Spacing);
        return true;
    }

    private static GameObject NewFontObject(string name)
    {
        if (holder == null)
        {
            holder = new GameObject("Staglands Chinese Fonts");
            Object.DontDestroyOnLoad(holder);
        }
        GameObject fontObject = new GameObject(name);
        fontObject.transform.parent = holder.transform;
        return fontObject;
    }

    private static tk2dFontData BuildMeshFont(tk2dFontData source)
    {
        const int size = 24;
        if (atlasFont == null)
        {
            string managed = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string path = Path.Combine(managed, "Staglands.Charset.txt");
            if (!File.Exists(path))
                return null;
            StringBuilder list = new StringBuilder(File.ReadAllText(path));
            for (int code = 32; code < 127; code++)
                list.Append((char)code);
            characters = list.ToString();
            atlasFont = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "SimHei", "SimSun" }, size);
            if (atlasFont == null)
                return null;
            atlasFont.RequestCharactersInTexture(characters, size);
        }

        tk2dFontData original = source.inst;
        original.InitDictionary();
        tk2dFontChar originalA = null;
        if (original.useDictionary)
            original.charDict.TryGetValue('A', out originalA);
        else if (original.chars != null && original.chars.Length > 'A')
            originalA = original.chars['A'];
        CharacterInfo capital;
        if (!atlasFont.GetCharacterInfo('A', out capital, size) || capital.glyphHeight == 0 || capital.advance == 0)
            return null;
        CharacterInfo representative;
        if (!atlasFont.GetCharacterInfo('国', out representative, size))
            representative = capital;
        float scaleX, scaleY, baseline;
        FitMeshFont(originalA, original.lineHeight, capital, representative, out scaleX, out scaleY, out baseline);

        Dictionary<int, tk2dFontChar> glyphs = new Dictionary<int, tk2dFontChar>();
        float largest = 0f;
        foreach (char character in characters)
        {
            CharacterInfo info;
            if (glyphs.ContainsKey(character) || !atlasFont.GetCharacterInfo(character, out info, size))
                continue;
            bool flipped = info.uvBottomLeft.x == info.uvBottomRight.x && info.glyphWidth > 0;
            Vector2 uvStart = flipped ? info.uvBottomRight : info.uvTopLeft;
            Vector2 uvEnd = flipped ? info.uvTopLeft : info.uvBottomRight;
            glyphs.Add(character, new tk2dFontChar {
                p0 = new Vector3(info.minX * scaleX, baseline + info.maxY * scaleY, 0f),
                p1 = new Vector3(info.maxX * scaleX, baseline + info.minY * scaleY, 0f),
                uv0 = new Vector3(uvStart.x, uvStart.y, 0f),
                uv1 = new Vector3(uvEnd.x, uvEnd.y, 0f),
                flipped = flipped,
                advance = info.advance * scaleX,
            });
            largest = Mathf.Max(largest, info.advance * scaleX);
        }
        tk2dFontChar fallback;
        if (!glyphs.TryGetValue('?', out fallback))
            return null;
        glyphs[0] = fallback;
        PreserveMeshControls(glyphs);
        tk2dFontData replacement = NewFontObject(source.name).AddComponent<tk2dFontData>();
        replacement.version = original.version;
        replacement.texelSize = original.texelSize;
        replacement.lineHeight = original.lineHeight;
        replacement.largestWidth = largest;
        replacement.kerning = new tk2dFontKerning[0];
        replacement.useDictionary = true;
        replacement.charDict = glyphs;
        // Keep the Toolkit shader and render state so loading overlays still
        // occlude these labels. The Unity GUI font shader ignores scene depth.
        replacement.material = new Material(original.material != null ? original.material : atlasFont.material);
        replacement.material.mainTexture = original.material == null
            ? atlasFont.material.mainTexture : GetToolkitAtlas();
        return replacement;
    }

    private static Texture2D GetToolkitAtlas()
    {
        if (toolkitAtlas != null)
            return toolkitAtlas;
        Texture source = atlasFont.material.mainTexture;
        RenderTexture copy = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32);
        RenderTexture previous = RenderTexture.active;
        try
        {
            Graphics.Blit(source, copy);
            RenderTexture.active = copy;
            toolkitAtlas = new Texture2D(source.width, source.height, TextureFormat.ARGB32, false);
            toolkitAtlas.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0, false);
            Color32[] pixels = toolkitAtlas.GetPixels32();
            // Unity's font atlas stores coverage in alpha. Toolkit font shaders
            // multiply the vertex color by the atlas RGB as well as its alpha.
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new Color32(255, 255, 255, pixels[i].a);
            toolkitAtlas.SetPixels32(pixels);
            toolkitAtlas.filterMode = source.filterMode;
            toolkitAtlas.wrapMode = TextureWrapMode.Clamp;
            toolkitAtlas.Apply(false, true);
            return toolkitAtlas;
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(copy);
        }
    }

    private static void FitMeshFont(tk2dFontChar originalA, float lineHeight, CharacterInfo capital,
        CharacterInfo representative, out float scaleX, out float scaleY, out float baseline)
    {
        // Toolkit bitmap quads run from top-left to bottom-right, unlike Unity's
        // min/max glyph coordinates. Fit between both original edges.
        float top = originalA == null ? lineHeight : Mathf.Max(originalA.p0.y, originalA.p1.y);
        float height = originalA == null ? lineHeight : Mathf.Abs(originalA.p1.y - originalA.p0.y);
        float glyphTop = Mathf.Max(capital.maxY, representative.maxY);
        float glyphBottom = Mathf.Min(capital.minY, representative.minY);
        scaleY = (height > 0f ? height : lineHeight) / Mathf.Max(1f, glyphTop - glyphBottom);
        scaleX = originalA != null && originalA.advance > 0f ? originalA.advance / capital.advance : scaleY;
        baseline = top - glyphTop * scaleY;
    }

    private static void PreserveMeshControls(Dictionary<int, tk2dFontChar> glyphs)
    {
        // The Toolkit looks up characters before handling newlines. Tabs
        // have no dedicated layout branch, so give them invisible spacing.
        glyphs['\n'] = new tk2dFontChar();
        tk2dFontChar space;
        glyphs['\t'] = new tk2dFontChar { advance = glyphs.TryGetValue(' ', out space) ? space.advance : 0f };
    }

    private static bool ContainsChinese(string text)
    {
        if (text == null)
            return false;
        foreach (char character in text)
            if ((character >= '\u3400' && character <= '\u9fff') ||
                (character >= '\u3000' && character <= '\u303f') ||
                (character >= '\uff01' && character <= '\uff60'))
                return true;
        return false;
    }
}
