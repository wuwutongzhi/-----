using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using WWShader.ZZZ;

namespace WWShader.Editor
{
    /// <summary>
    /// Universal importer for ZZZ material JSONs: supports both the normalized ZenlessZoneZero_3.2.0
    /// asset-package format (Origin / Shader / Textures[] / Floats[] / Colors[]) and legacy Unity
    /// m_SavedProperties JSON exports. Also configures Linear/Point/Uncompressed texture settings.
    /// </summary>
    public static class WWZZZMaterialJsonImporter
    {
        [MenuItem("WW/Shader/ZZZ/Generate Default 32^3 Character LUT Asset", false, 210)]
        public static void GenerateDefaultLutAsset()
        {
            const string outputPath = "Assets/_Project/Art/Textures/Rendering/LUTs/ZZZ_DefaultWardrobeLUT_32.asset";
            GenerateDefaultLutAssetAt(outputPath);
        }

        public static Texture3D GenerateDefaultLutAssetAt(string assetPath)
        {
            string dir = Path.GetDirectoryName(assetPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            Texture3D existing = AssetDatabase.LoadAssetAtPath<Texture3D>(assetPath);
            Texture3D lut = WWZZZLutGenerator.CreateProceduralWardrobeLut(32);

            if (existing != null)
            {
                EditorUtility.CopySerialized(lut, existing);
                UnityEngine.Object.DestroyImmediate(lut);
                EditorUtility.SetDirty(existing);
                AssetDatabase.SaveAssets();
                return existing;
            }

            AssetDatabase.CreateAsset(lut, assetPath);
            AssetDatabase.SaveAssets();
            return lut;
        }

        [MenuItem("WW/Shader/ZZZ/Convert Selected Strip LUT (1024x32) To Texture3D", false, 211)]
        public static void ConvertSelectedStripLut()
        {
            Texture2D strip = Selection.activeObject as Texture2D;
            if (strip == null)
            {
                EditorUtility.DisplayDialog("WWZZZ LUT Converter", "Please select a readable 1024x32 strip Texture2D first.", "OK");
                return;
            }

            Texture3D lut3d = WWZZZLutGenerator.CreateFromStripTexture(strip);
            if (lut3d == null)
            {
                EditorUtility.DisplayDialog("WWZZZ LUT Converter", "Texture dimensions must be N*N by N (e.g. 1024x32) and Read/Write enabled.", "OK");
                return;
            }

            string path = AssetDatabase.GetAssetPath(strip);
            string outPath = Path.ChangeExtension(path, null) + "_3D.asset";
            AssetDatabase.CreateAsset(lut3d, outPath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[WWZZZ] Converted strip LUT to Texture3D: {outPath}");
        }

        [MenuItem("WW/Shader/ZZZ/Import ZZZ Material JSON Folder...", false, 212)]
        public static void ImportJsonFolderInteractive()
        {
            string jsonDir = EditorUtility.OpenFolderPanel("Select ZZZ Materials JSON Folder", Application.dataPath, "");
            if (string.IsNullOrEmpty(jsonDir))
                return;

            string texDir = EditorUtility.OpenFolderPanel("Select ZZZ Textures Folder (in Assets)", Application.dataPath, "");
            if (string.IsNullOrEmpty(texDir))
                return;

            string outDir = EditorUtility.OpenFolderPanel("Select Output Material Folder (in Assets)", Application.dataPath, "");
            if (string.IsNullOrEmpty(outDir))
                return;

            string relOut = ToAssetRelativePath(outDir);
            string relTex = ToAssetRelativePath(texDir);
            if (string.IsNullOrEmpty(relOut) || string.IsNullOrEmpty(relTex))
            {
                EditorUtility.DisplayDialog("WWZZZ Importer", "Texture and output folders must be inside the Unity Assets directory.", "OK");
                return;
            }

            ConfigureZZZTextureImporters(relTex);
            var mats = ImportFolder(jsonDir, relTex, relOut);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[WWZZZ] Imported {mats.Count} ZZZ material(s) into {relOut}");
        }

        /// <summary>
        /// Ensures ZZZ data textures (_N, _M, _A, Face_Lightmap) are Linear Default (preserving N.B!)
        /// and 16x16 Eye_E LUTs are Linear Point Uncompressed without mipmaps.
        /// </summary>
        public static void ConfigureZZZTextureImporters(string textureAssetFolder)
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { textureAssetFolder });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null)
                    continue;

                string name = Path.GetFileNameWithoutExtension(path);
                string lower = name.ToLowerInvariant();
                bool dirty = false;

                bool isEyeLut = lower.StartsWith("eye_e");
                bool isDataMap = isEyeLut
                    || lower.EndsWith("_n")
                    || lower.EndsWith("_m")
                    || lower.EndsWith("_a")
                    || lower.Contains("face_lightmap");

                if (importer.textureType != TextureImporterType.Default)
                {
                    importer.textureType = TextureImporterType.Default;
                    dirty = true;
                }

                bool desiredSRGB = !isDataMap;
                if (importer.sRGBTexture != desiredSRGB)
                {
                    importer.sRGBTexture = desiredSRGB;
                    dirty = true;
                }

                if (isEyeLut)
                {
                    if (importer.filterMode != FilterMode.Point) { importer.filterMode = FilterMode.Point; dirty = true; }
                    if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
                    if (importer.npotScale != TextureImporterNPOTScale.None) { importer.npotScale = TextureImporterNPOTScale.None; dirty = true; }
                    if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
                    if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; dirty = true; }
                }
                else if (isDataMap)
                {
                    if (importer.alphaIsTransparency) { importer.alphaIsTransparency = false; dirty = true; }
                    if (lower.Contains("face_lightmap"))
                    {
                        if (importer.textureCompression != TextureImporterCompression.Uncompressed)
                        {
                            importer.textureCompression = TextureImporterCompression.Uncompressed;
                            dirty = true;
                        }
                        if (importer.wrapMode != TextureWrapMode.Clamp)
                        {
                            importer.wrapMode = TextureWrapMode.Clamp;
                            dirty = true;
                        }
                    }
                    else if (lower.EndsWith("_n") && importer.textureCompression != TextureImporterCompression.CompressedHQ)
                    {
                        // Use BC7 HQ for _N maps so the 4x-amplified N.B shadow-bias channel has no DXT1 5-bit block noise
                        importer.textureCompression = TextureImporterCompression.CompressedHQ;
                        dirty = true;
                    }
                }
                else
                {
                    if (importer.maxTextureSize < 2048) { importer.maxTextureSize = 2048; dirty = true; }
                }

                if (dirty)
                    importer.SaveAndReimport();
            }
        }

        public static Dictionary<string, Material> ImportFolder(string jsonFolderAbs, string textureAssetFolder, string outputAssetFolder)
        {
            var result = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            if (!Directory.Exists(jsonFolderAbs))
                return result;

            if (!Directory.Exists(outputAssetFolder))
                Directory.CreateDirectory(outputAssetFolder);

            var texLookup = BuildTextureLookup(textureAssetFolder);

            foreach (string file in Directory.GetFiles(jsonFolderAbs, "*.json", SearchOption.TopDirectoryOnly))
            {
                string matName = Path.GetFileNameWithoutExtension(file);
                string text = File.ReadAllText(file);
                if (!text.Contains("\"Textures\"") && !text.Contains("m_SavedProperties"))
                    continue;

                var texMap = ParseTextures(text);
                var floats = ParseFloats(text);
                var colors = ParseColors(text);

                string kind = InferKind(matName, text);
                float dstBlend = GetFloat(floats, "_DstBlend", 0f);
                bool isTransparentCloth = kind == "body" && Mathf.Approximately(dstBlend, 10f);

                string shaderName = isTransparentCloth
                    ? "WWShader/Character_zzz/Transparent"
                    : kind switch
                    {
                        "face" => "WWShader/Character_zzz/Face",
                        "hair" => "WWShader/Character_zzz/Hair",
                        "eye" => "WWShader/Character_zzz/Eye",
                        "brow" => "WWShader/Character_zzz/Eye",
                        "hairshadow" => "WWShader/Character_zzz/StencilHairShadow",
                        _ => "WWShader/Character_zzz/Body"
                    };

                Shader shader = Shader.Find(shaderName);
                if (shader == null)
                    continue;

                string outPath = $"{outputAssetFolder.TrimEnd('/')}/{matName}.mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(outPath);
                if (mat == null)
                {
                    mat = new Material(shader);
                    AssetDatabase.CreateAsset(mat, outPath);
                }
                else
                {
                    mat.shader = shader;
                }

                // Enable ZZZ Native map path
                if (mat.HasProperty("_UseNativeMaps"))
                {
                    mat.SetFloat("_UseNativeMaps", 1f);
                    mat.EnableKeyword("_ZZZ_NATIVE_MAPS");
                    mat.DisableKeyword("_ZZZ_STANDARD_MAPS");
                }

                AssignTexture(mat, "_BaseMap", texMap, "_MainTex", texLookup);
                AssignTexture(mat, "_LightTex", texMap, "_LightTex", texLookup);
                AssignTexture(mat, "_OtherDataTex", texMap, "_OtherDataTex", texLookup);
                AssignTexture(mat, "_OtherDataTex2", texMap, "_OtherDataTex2", texLookup);

                // Multi-slot MatCap bindings (ID 1..5, including per-slot tint & PS1119 refracted UV)
                bool anyMatCap = false;
                string[] mcProps = { "_MatCapTex", "_MatCapTex2", "_MatCapTex3", "_MatCapTex4", "_MatCapTex5" };
                string[] burstProps = { "_MatCapColorBurst", "_MatCapColorBurst2", "_MatCapColorBurst3", "_MatCapColorBurst4", "_MatCapColorBurst5" };
                string[] alphaProps = { "_MatCapAlphaBurst", "_MatCapAlphaBurst2", "_MatCapAlphaBurst3", "_MatCapAlphaBurst4", "_MatCapAlphaBurst5" };
                string[] modeProps = { "_MatCapBlendMode", "_MatCapBlendMode2", "_MatCapBlendMode3", "_MatCapBlendMode4", "_MatCapBlendMode5" };
                string[] tintProps = { "_MatCapColorTint", "_MatCapColorTint2", "_MatCapColorTint3", "_MatCapColorTint4", "_MatCapColorTint5" };
                string[] refractFlagProps = { "_MatCapRefract", "_MatCapRefract2", "_MatCapRefract3", "_MatCapRefract4", "_MatCapRefract5" };
                string[] refractDepthProps = { "_RefractDepth", "_RefractDepth2", "_RefractDepth3", "_RefractDepth4", "_RefractDepth5" };
                string[] refractParamProps = { "_RefractParam", "_RefractParam2", "_RefractParam3", "_RefractParam4", "_RefractParam5" };
                float[] refractDepths = new float[5];
                for (int i = 0; i < 5; i++)
                {
                    bool bound = AssignTexture(mat, mcProps[i], texMap, mcProps[i], texLookup);
                    if (bound) anyMatCap = true;
                    string paramProp = $"_MatCapParams{i + 1}";
                    if (mat.HasProperty(paramProp))
                    {
                        float cb = GetFloat(floats, burstProps[i], 1f);
                        float ab = GetFloat(floats, alphaProps[i], 1f);
                        float bm = GetFloat(floats, modeProps[i], 0f);
                        mat.SetVector(paramProp, new Vector4(cb, ab, bm, bound ? 1f : 0f));
                    }

                    string colorProp = $"_MatCapColor{i + 1}";
                    if (mat.HasProperty(colorProp))
                    {
                        Color tint = colors.TryGetValue(tintProps[i], out Color tc) ? tc : Color.white;
                        tint.a = 1f;
                        mat.SetColor(colorProp, tint);
                    }

                    bool refractOn = bound && GetFloat(floats, refractFlagProps[i], 0f) > 0.5f;
                    refractDepths[i] = refractOn ? Mathf.Max(0.001f, GetFloat(floats, refractDepthProps[i], 0.5f)) : 0f;

                    string refractProp = $"_MatCapRefract{i + 1}";
                    if (mat.HasProperty(refractProp))
                    {
                        if (refractOn && colors.TryGetValue(refractParamProps[i], out Color rp))
                            mat.SetVector(refractProp, new Vector4(rp.r, rp.g, rp.b, rp.a));
                        else
                            mat.SetVector(refractProp, Vector4.zero);
                    }
                }
                if (mat.HasProperty("_MatCapRefractDepth14"))
                    mat.SetVector("_MatCapRefractDepth14", new Vector4(refractDepths[0], refractDepths[1], refractDepths[2], refractDepths[3]));
                if (mat.HasProperty("_MatCapRefractDepth5"))
                    mat.SetFloat("_MatCapRefractDepth5", refractDepths[4]);
                if (mat.HasProperty("_UseMatCapMask"))
                    mat.SetFloat("_UseMatCapMask", GetFloat(floats, "_UseMatCapMask", 1f) > 0.5f ? 1f : 0f);
                if (mat.HasProperty("_UseMatCap"))
                    mat.SetFloat("_UseMatCap", (anyMatCap && GetFloat(floats, "_MatCap", 0f) > 0.5f) ? 1f : 0f);

                // Cull / Double-Sided
                if (mat.HasProperty("_CullMode"))
                {
                    float cull = GetFloat(floats, "_Cull", 2f);
                    if (GetFloat(floats, "_DoubleSided", 0f) > 0.5f)
                        cull = 0f;
                    mat.SetFloat("_CullMode", cull);
                }
                if (mat.HasProperty("_UseBackfaceUV"))
                    mat.SetFloat("_UseBackfaceUV", 0f);

                // Kind-specific setup
                if (kind == "face")
                {
                    AssignTexture(mat, "_FaceSDF", texMap, "_LightTex", texLookup);
                    mat.SetFloat("_UseNativeFaceLightmap", 1f);
                    mat.EnableKeyword("_ZZZ_NATIVE_FACE_LIGHTMAP");
                    mat.SetFloat("_FaceSDFStrength", 0.92f);
                    mat.SetFloat("_FaceSDFSoftness", Mathf.Clamp(GetFloat(floats, "_AlbedoSmoothness", 0.05f), 0.02f, 0.25f));
                    mat.SetFloat("_HairShadowStrength", 0.72f);
                    mat.SetFloat("_AmbientInShadow", 0.34f);
                }
                else if (kind == "eye")
                {
                    bool hasEyeLut = AssignTexture(mat, "_EyeColorMap", texMap, "_EyeColorMap", texLookup);
                    if (hasEyeLut)
                    {
                        mat.SetFloat("_UseEyeLut", 1f);
                        mat.EnableKeyword("_ZZZ_EYE_LUT");
                    }
                    // ZZZ Eye uses SrcBlend One / DstBlend OneMinusSrcAlpha premultiplied blending
                    mat.SetFloat("_PremultiplyAlpha", 1f);
                    mat.SetFloat("_SrcBlend", (float)BlendMode.One);
                    mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    mat.SetFloat("_ZWrite", 0f);
                    mat.SetFloat("_CorneaHighlightStrength", 0.15f);
                    mat.SetFloat("_IrisMinBrightness", 0.78f);
                    mat.SetFloat("_FeatureThroughAlpha", 1.0f);
                    mat.renderQueue = (int)RenderQueue.Geometry + 8;
                }
                else if (kind == "brow")
                {
                    mat.DisableKeyword("_ZZZ_EYE_LUT");
                    mat.SetFloat("_PremultiplyAlpha", 0f);
                    mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    mat.SetFloat("_ZWrite", 0f);
                    mat.SetFloat("_AlphaClip", 0.12f);
                    mat.SetFloat("_CorneaHighlightStrength", 0f);
                    mat.SetFloat("_IrisMinBrightness", 0.72f);
                    mat.SetFloat("_FeatureThroughAlpha", 1.0f);
                    mat.renderQueue = (int)RenderQueue.Geometry + 6;
                }
                else if (kind == "hair")
                {
                    mat.SetFloat("_HairEyeThroughStrength", 0.78f);
                    mat.SetFloat("_HairEyeOcclusion", 0.25f);
                    mat.SetFloat("_HeadSphereBlend", 0.65f);
                    mat.SetFloat("_HighlightStrength", 0.35f);
                    mat.SetFloat("_AmbientInShadow", 0.34f);
                }
                else if (kind == "hairshadow")
                {
                    mat.SetFloat("_AlphaCutoff", 0.01f);
                    mat.SetFloat("_ShadowStrength", 0.85f);
                    mat.SetFloat("_Length", 0.018f);
                    mat.SetFloat("_ZOffset", 0.004f);
                    mat.SetFloat("_MaxReceiverDepthDiff", 0.085f);
                    mat.SetFloat("_UseVertexRedWeight", 0.0f);
                }

                if (mat.HasProperty("_SkinMatId"))
                    mat.SetFloat("_SkinMatId", GetFloat(floats, "_SkinMatId", 0f));
                if (mat.HasProperty("_AlbedoSmoothness"))
                    mat.SetFloat("_AlbedoSmoothness", Mathf.Clamp(GetFloat(floats, "_AlbedoSmoothness", 0.08f) * 2.2f, 0.04f, 0.45f));
                if (mat.HasProperty("_BumpScale"))
                    mat.SetFloat("_BumpScale", GetFloat(floats, "_BumpScale", 1f));
                if (mat.HasProperty("_OutlineWidth"))
                    mat.SetFloat("_OutlineWidth", GetFloat(floats, "_Outline", 1f) < 0.5f ? 0f : GetFloat(floats, "_OutlineWidth", 1f) * 0.26f);
                if (mat.HasProperty("_UseEmission") && GetFloat(floats, "_Emission", 0f) > 0.5f)
                {
                    mat.SetFloat("_UseEmission", 1f);
                    if (colors.TryGetValue("_EmissionColor", out Color ec))
                        mat.SetColor("_EmissionColor", ec);
                }

                // Shadow & Outline palettes (keep native sRGB values; Unity Material.SetColor handles color-space conversion)
                SetColorFromMap(mat, "_ShallowColor", colors, "_ShallowColor", false);
                SetColorFromMap(mat, "_ShadowColor", colors, "_ShadowColor", false);
                SetColorFromMap(mat, "_ShallowColor2", colors, "_ShallowColor2", false);
                SetColorFromMap(mat, "_ShadowColor2", colors, "_ShadowColor2", false);
                SetColorFromMap(mat, "_ShallowColor3", colors, "_ShallowColor3", false);
                SetColorFromMap(mat, "_ShadowColor3", colors, "_ShadowColor3", false);
                SetColorFromMap(mat, "_ShallowColor4", colors, "_ShallowColor4", false);
                SetColorFromMap(mat, "_ShadowColor4", colors, "_ShadowColor4", false);
                SetColorFromMap(mat, "_ShallowColor5", colors, "_ShallowColor5", false);
                SetColorFromMap(mat, "_ShadowColor5", colors, "_ShadowColor5", false);

                SetColorFromMap(mat, "_OutlineColor", colors, "_OutlineColor", false);
                SetColorFromMap(mat, "_OutlineColor2", colors, "_OutlineColor2", false);
                SetColorFromMap(mat, "_OutlineColor3", colors, "_OutlineColor3", false);
                SetColorFromMap(mat, "_OutlineColor4", colors, "_OutlineColor4", false);
                SetColorFromMap(mat, "_OutlineColor5", colors, "_OutlineColor5", false);

                EditorUtility.SetDirty(mat);
                result[matName] = mat;
            }

            return result;
        }

        private static string InferKind(string name, string jsonText)
        {
            string n = name.ToLowerInvariant();
            if (n.Contains("hairshadow") || jsonText.Contains("NapStencilShadowCaster")) return "hairshadow";
            if (n.Contains("eyebrow")) return "brow";
            if (n.Contains("eye") || jsonText.Contains("NapAvatarUIEye")) return "eye";
            if (n.Contains("face") || jsonText.Contains("NapAvatarUIFace")) return "face";
            if (n.Contains("hair")) return "hair";
            return "body";
        }

        private static Dictionary<string, Texture2D> BuildTextureLookup(string folder)
        {
            var map = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { folder });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (tex != null && !map.ContainsKey(tex.name))
                    map[tex.name] = tex;
            }
            return map;
        }

        private static bool AssignTexture(Material mat, string matProp, Dictionary<string, string> texMap, string jsonProp, Dictionary<string, Texture2D> lookup)
        {
            if (!mat.HasProperty(matProp) || !texMap.TryGetValue(jsonProp, out string texName) || string.IsNullOrEmpty(texName))
                return false;
            if (lookup.TryGetValue(texName, out Texture2D tex))
            {
                mat.SetTexture(matProp, tex);
                return true;
            }
            return false;
        }

        private static Dictionary<string, string> ParseTextures(string json)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            // Normalized format: "Property": "_MainTex", "Resolved": true, "Texture": { "Name": "Vivian_Body_1_D" }
            foreach (Match m in Regex.Matches(json, "\"Property\"\\s*:\\s*\"([^\"]+)\"\\s*,\\s*\"Resolved\"\\s*:\\s*true\\s*,\\s*\"Texture\"\\s*:\\s*\\{[^\\}]*\"Name\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Singleline))
                map[m.Groups[1].Value] = m.Groups[2].Value;

            // Legacy m_SavedProperties format
            foreach (Match m in Regex.Matches(json, "\"(_[A-Za-z0-9_]+)\"\\s*:\\s*\\{[^\\}]*\"m_Texture\"\\s*:\\s*\\{[^\\}]*\"Name\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Singleline))
                if (!map.ContainsKey(m.Groups[1].Value))
                    map[m.Groups[1].Value] = m.Groups[2].Value;

            return map;
        }

        private static Dictionary<string, float> ParseFloats(string json)
        {
            var map = new Dictionary<string, float>(StringComparer.Ordinal);
            var inv = CultureInfo.InvariantCulture;
            // Normalized format: { "Key": "_SkinMatId", "Value": 0.0 }
            foreach (Match m in Regex.Matches(json, "\"Key\"\\s*:\\s*\"([^\"]+)\"\\s*,\\s*\"Value\"\\s*:\\s*(-?[0-9]+(?:\\.[0-9]+)?(?:[eE][+-]?[0-9]+)?)"))
            {
                if (float.TryParse(m.Groups[2].Value, NumberStyles.Float, inv, out float val))
                    map[m.Groups[1].Value] = val;
            }
            // Legacy format: "_SkinMatId": 0.0
            foreach (Match m in Regex.Matches(json, "\"(_[A-Za-z0-9_]+)\"\\s*:\\s*(-?[0-9]+(?:\\.[0-9]+)?(?:[eE][+-]?[0-9]+)?)"))
            {
                if (!map.ContainsKey(m.Groups[1].Value) && float.TryParse(m.Groups[2].Value, NumberStyles.Float, inv, out float val))
                    map[m.Groups[1].Value] = val;
            }
            return map;
        }

        private static Dictionary<string, Color> ParseColors(string json)
        {
            var map = new Dictionary<string, Color>(StringComparer.Ordinal);
            var inv = CultureInfo.InvariantCulture;
            // Normalized format: { "Key": "_ShallowColor", "Value": { "r": 1.0, "g": 0.96, "b": 0.95, "a": 1.0 } }
            foreach (Match m in Regex.Matches(json, "\"Key\"\\s*:\\s*\"([^\"]+)\"\\s*,\\s*\"Value\"\\s*:\\s*\\{\\s*\"r\"\\s*:\\s*([^,]+),\\s*\"g\"\\s*:\\s*([^,]+),\\s*\"b\"\\s*:\\s*([^,]+),\\s*\"a\"\\s*:\\s*([^\\}]+)\\}", RegexOptions.Singleline))
            {
                if (TryParseRgba(m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value, m.Groups[5].Value, inv, out Color c))
                    map[m.Groups[1].Value] = c;
            }
            // Legacy format
            foreach (Match m in Regex.Matches(json, "\"(_[A-Za-z0-9_]+)\"\\s*:\\s*\\{\\s*\"r\"\\s*:\\s*([^,]+),\\s*\"g\"\\s*:\\s*([^,]+),\\s*\"b\"\\s*:\\s*([^,]+),\\s*\"a\"\\s*:\\s*([^\\}]+)\\}", RegexOptions.Singleline))
            {
                if (!map.ContainsKey(m.Groups[1].Value) && TryParseRgba(m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value, m.Groups[5].Value, inv, out Color c))
                    map[m.Groups[1].Value] = c;
            }
            return map;
        }

        private static bool TryParseRgba(string sr, string sg, string sb, string sa, CultureInfo inv, out Color col)
        {
            col = Color.white;
            if (float.TryParse(sr, NumberStyles.Float, inv, out float r) &&
                float.TryParse(sg, NumberStyles.Float, inv, out float g) &&
                float.TryParse(sb, NumberStyles.Float, inv, out float b) &&
                float.TryParse(sa, NumberStyles.Float, inv, out float a))
            {
                col = new Color(r, g, b, a);
                return true;
            }
            return false;
        }

        private static float GetFloat(Dictionary<string, float> map, string key, float fallback)
            => map.TryGetValue(key, out float v) ? v : fallback;

        private static void SetColorFromMap(Material mat, string matProp, Dictionary<string, Color> map, string key, bool toLinear)
        {
            if (!mat.HasProperty(matProp) || !map.TryGetValue(key, out Color c))
                return;
            if (toLinear)
            {
                float a = c.a;
                c = c.linear;
                c.a = a;
            }
            mat.SetColor(matProp, c);
        }

        private static string ToAssetRelativePath(string absPath)
        {
            string normAbs = absPath.Replace("\\", "/");
            string normAssets = Application.dataPath.Replace("\\", "/");
            if (!normAbs.StartsWith(normAssets, StringComparison.OrdinalIgnoreCase))
                return null;
            return "Assets" + normAbs.Substring(normAssets.Length);
        }
    }
}
