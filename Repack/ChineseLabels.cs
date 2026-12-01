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
    private static string characters;

    public static void Prepare(UILabel label, string text)
    {
        UIFont current = label.bitmapFont;
        if (current == null)
            return;

        bool chinese = ContainsChinese(text);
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
        bool chinese = ContainsChinese(text);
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
        if (!atlasFont.GetCharacterInfo('A', out capital, size) || capital.glyphHeight == 0)
            return null;
        float scale = originalA == null ? original.lineHeight / size :
            (originalA.p1.y - originalA.p0.y) / capital.glyphHeight;
        if (scale <= 0f)
            scale = original.lineHeight / size;
        float baseline = originalA == null ? 0f : originalA.p0.y - capital.minY * scale;

        Dictionary<int, tk2dFontChar> glyphs = new Dictionary<int, tk2dFontChar>();
        float largest = 0f;
        foreach (char character in characters)
        {
            CharacterInfo info;
            if (glyphs.ContainsKey(character) || !atlasFont.GetCharacterInfo(character, out info, size))
                continue;
            bool flipped = info.uvBottomLeft.x == info.uvBottomRight.x && info.glyphWidth > 0;
            Vector2 uvStart = flipped ? info.uvTopRight : info.uvBottomLeft;
            Vector2 uvEnd = flipped ? info.uvBottomLeft : info.uvTopRight;
            glyphs.Add(character, new tk2dFontChar {
                p0 = new Vector3(info.minX * scale, baseline + info.minY * scale, 0f),
                p1 = new Vector3(info.maxX * scale, baseline + info.maxY * scale, 0f),
                uv0 = new Vector3(uvStart.x, uvStart.y, 0f),
                uv1 = new Vector3(uvEnd.x, uvEnd.y, 0f),
                flipped = flipped,
                advance = info.advance * scale,
            });
            largest = Mathf.Max(largest, info.advance * scale);
        }
        tk2dFontChar fallback;
        if (!glyphs.TryGetValue('?', out fallback))
            return null;
        glyphs[0] = fallback;
        tk2dFontData replacement = NewFontObject(source.name).AddComponent<tk2dFontData>();
        replacement.version = original.version;
        replacement.texelSize = original.texelSize;
        replacement.lineHeight = original.lineHeight;
        replacement.largestWidth = largest;
        replacement.kerning = new tk2dFontKerning[0];
        replacement.useDictionary = true;
        replacement.charDict = glyphs;
        replacement.material = new Material(atlasFont.material);
        if (original.material != null)
            replacement.material.renderQueue = original.material.renderQueue;
        return replacement;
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
