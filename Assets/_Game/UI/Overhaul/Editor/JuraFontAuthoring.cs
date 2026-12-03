using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace Raid.UI.Editor
{
    // Each face has a frozen SDF atlas, including its non-ASCII glyphs, before a player is built.
    public static class JuraFontAuthoring
    {
        public const string Directory = "Assets/_Game/UI/Overhaul/Fonts/Jura/";
        public const string Family = Directory + "Jura-Regular.asset";

        [MenuItem("RAID/UI/Typography/Install Jura SDF family")]
        public static void Install()
        {
            string[] styles = { "Regular", "Medium", "SemiBold", "Bold" };
            var faces = new TMP_FontAsset[styles.Length];
            for (int i = 0; i < faces.Length; i++)
                faces[i] = Bake("Jura-" + styles[i], 2048);
            var extras = new List<TMP_FontAsset>();
            foreach (string supplement in new[] { "Extended Cyrillic", "Historic Cyrillic", "Interface Arrows", "Interface Symbols" })
                extras.Add(Bake("Supplement/" + supplement, supplement == "Extended Cyrillic" ? 2048 : 1024));
            foreach (var face in faces)
            {
                for (int i = 0; i < faces.Length; i++)
                    if (faces[i] != face) face.fontWeightTable[4 + i].regularTypeface = faces[i];
                face.fallbackFontAssetTable = new List<TMP_FontAsset>(extras);
                EditorUtility.SetDirty(face);
            }
            AssetDatabase.SaveAssets();
        }

        static TMP_FontAsset Bake(string name, int size)
        {
            string path = Directory + name;
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path + ".asset");
            if (existing) return existing;
            var source = AssetDatabase.LoadAssetAtPath<Font>(path + ".ttf");
            if (!source) throw new InvalidOperationException("Missing typeface at " + path);
            const int pointSize = 56, padding = 8;
            var font = TMP_FontAsset.CreateFontAsset(source, pointSize, padding, GlyphRenderMode.SDFAA, size, size, AtlasPopulationMode.Dynamic, true);
            FontEngine.LoadFontFace(source, pointSize);
            var glyphs = new StringBuilder();
            AddMappedRange(glyphs, 32, 0xffff);
            AddMappedRange(glyphs, 0x1e030, 0x1e08f);
            // TMP 4 reads the uint-array overload as UTF-16 code units, including surrogate pairs.
            if (!font.TryAddCharacters(glyphs.ToString().Select(unit => (uint)unit).ToArray(), out var missing))
                throw new InvalidOperationException($"{name}: failed to pack {missing.Length} mapped characters");
            font.name = Path.GetFileName(name);
            font.atlasPopulationMode = AtlasPopulationMode.Static;
            AssetDatabase.CreateAsset(font, path + ".asset");
            AssetDatabase.AddObjectToAsset(font.material, font);
            foreach (var atlas in font.atlasTextures) AssetDatabase.AddObjectToAsset(atlas, font);
            EditorUtility.SetDirty(font);
            Debug.Log($"[Jura] {name}: {font.characterTable.Count} characters, {font.atlasTextureCount} atlases");
            return font;
        }

        static void AddMappedRange(StringBuilder glyphs, uint from, uint to)
        {
            for (uint c = from; c <= to; c++)
                if (FontEngine.TryGetGlyphIndex(c, out _)) glyphs.Append(char.ConvertFromUtf32((int)c));
        }
    }
}
