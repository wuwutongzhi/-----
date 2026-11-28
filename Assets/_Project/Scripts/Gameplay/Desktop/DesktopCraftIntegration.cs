using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using WWCraft;

namespace DesktopGame
{
    public enum SpecialTxtMatchMode
    {
        [InspectorName("规范化全等 (NormalizedExact · 推荐)")]
        NormalizedExact = 0,

        [InspectorName("按顺序包含所有关键行 (ContainsAllLines)")]
        ContainsAllLines = 1,

        [InspectorName("正则表达式 (Regex)")]
        Regex = 2
    }

    /// <summary>
    /// Attached to a CraftMaterialDef inside CraftDatabase for static desktop files (.fbx / .act / .img / built-in .txt).
    /// </summary>
    [Serializable]
    public sealed class DesktopFileMaterialPayload : CraftMaterialPayload
    {
        [Tooltip("若对应内置文件 ID（如 note / vivian_poster），填此处可自动识别。")]
        public string BuiltInFileId = string.Empty;

        [Tooltip("若对应图片资源 Key（如 vivian_combat），填此处可自动识别，并复用素材的 Icon 作为看图 Sprite。")]
        public string ImageKey = string.Empty;

        [Header("图标视觉覆盖（可选）")]
        public Color IconTintColor = Color.white;
        public bool UseAccentAsBadgeColor;
        public string CustomBadgeText = string.Empty;
    }

    /// <summary>
    /// Attached to a CraftMaterialDef inside CraftDatabase to mark it as a compiled special .txt script.
    /// When a player saves a .txt matching ExpectedCode, it receives this material's stable ID and glow visuals.
    /// </summary>
    [Serializable]
    public sealed class DesktopSpecialTxtPayload : CraftMaterialPayload
    {
        public bool Enabled = true;

        [Header("文本编译校验规则")]
        public SpecialTxtMatchMode MatchMode = SpecialTxtMatchMode.NormalizedExact;

        [Tooltip("NormalizedExact 模式下：忽略多余空行与连续空格/制表符，并去掉每行首尾空白。")]
        public bool IgnoreExtraSpaces = true;

        [Tooltip("是否忽略英文字母大小写。")]
        public bool IgnoreCase = false;

        [TextArea(4, 10)]
        [Tooltip("期望玩家输入或从游戏内浏览器复制并保存的完整代码内容。")]
        public string ExpectedCode = string.Empty;

        [Header("特殊 .txt 视觉效果（发光描边 / 配色）")]
        public bool EnableGlowOutline = true;
        public Color GlowOutlineColor = new(0.24f, 0.88f, 1.0f, 0.96f);
        public Color IconTintColor = new(0.84f, 0.97f, 1.0f, 1.0f);
        public Color BadgeColor = new(0.08f, 0.68f, 0.86f, 0.98f);
        public string BadgeText = "★TXT";

        [Tooltip("保存校验通过时的提示语；支持 {name} 占位符。")]
        public string CompileSuccessToast = "✦ 代码校验通过！已转化为特殊脚本「{name}」";

        public bool Matches(string rawText)
        {
            if (!Enabled || string.IsNullOrWhiteSpace(ExpectedCode))
                return false;

            string safeInput = rawText ?? string.Empty;
            var comparison = IgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

            switch (MatchMode)
            {
                case SpecialTxtMatchMode.NormalizedExact:
                {
                    string normExpected = DesktopTextNormalizer.Normalize(ExpectedCode, IgnoreExtraSpaces);
                    string normInput = DesktopTextNormalizer.Normalize(safeInput, IgnoreExtraSpaces);
                    return !string.IsNullOrEmpty(normExpected) &&
                           string.Equals(normInput, normExpected, comparison);
                }

                case SpecialTxtMatchMode.ContainsAllLines:
                {
                    string normExpected = DesktopTextNormalizer.Normalize(ExpectedCode, IgnoreExtraSpaces);
                    string normInput = DesktopTextNormalizer.Normalize(safeInput, IgnoreExtraSpaces);
                    if (string.IsNullOrEmpty(normExpected))
                        return false;

                    var lines = normExpected.Split('\n');
                    int cursor = 0;
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i];
                        if (string.IsNullOrEmpty(line))
                            continue;
                        int found = normInput.IndexOf(line, cursor, comparison);
                        if (found < 0)
                            return false;
                        cursor = found + line.Length;
                    }
                    return true;
                }

                case SpecialTxtMatchMode.Regex:
                {
                    try
                    {
                        var options = IgnoreCase ? RegexOptions.IgnoreCase | RegexOptions.Multiline : RegexOptions.Multiline;
                        string normInput = DesktopTextNormalizer.NormalizeLineEndings(safeInput);
                        return Regex.IsMatch(normInput, ExpectedCode, options);
                    }
                    catch
                    {
                        return false;
                    }
                }

                default:
                    return false;
            }
        }
    }

    public readonly struct DesktopFileVisualStyle
    {
        public readonly bool HasSpecialVisual;
        public readonly bool EnableGlowOutline;
        public readonly Color GlowOutlineColor;
        public readonly Color IconTintColor;
        public readonly bool HasCustomBadgeColor;
        public readonly Color BadgeColor;
        public readonly string BadgeText;
        public readonly Sprite CustomIconSprite;
        public readonly string SpecialDisplayName;

        public DesktopFileVisualStyle(
            bool hasSpecialVisual,
            bool enableGlowOutline,
            Color glowOutlineColor,
            Color iconTintColor,
            bool hasCustomBadgeColor,
            Color badgeColor,
            string badgeText,
            Sprite customIconSprite,
            string specialDisplayName)
        {
            HasSpecialVisual = hasSpecialVisual;
            EnableGlowOutline = enableGlowOutline;
            GlowOutlineColor = glowOutlineColor;
            IconTintColor = iconTintColor;
            HasCustomBadgeColor = hasCustomBadgeColor;
            BadgeColor = badgeColor;
            BadgeText = badgeText ?? string.Empty;
            CustomIconSprite = customIconSprite;
            SpecialDisplayName = specialDisplayName ?? string.Empty;
        }
    }

    public static class DesktopTextNormalizer
    {
        public static string NormalizeLineEndings(string raw)
        {
            if (string.IsNullOrEmpty(raw))
                return string.Empty;
            return raw.Replace("\r\n", "\n").Replace('\r', '\n');
        }

        public static string Normalize(string raw, bool ignoreExtraSpaces)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return string.Empty;

            string unified = NormalizeLineEndings(raw);
            string[] lines = unified.Split('\n');

            int firstNonEmpty = 0;
            while (firstNonEmpty < lines.Length && string.IsNullOrWhiteSpace(lines[firstNonEmpty]))
                firstNonEmpty++;

            int lastNonEmpty = lines.Length - 1;
            while (lastNonEmpty >= firstNonEmpty && string.IsNullOrWhiteSpace(lines[lastNonEmpty]))
                lastNonEmpty--;

            if (firstNonEmpty > lastNonEmpty)
                return string.Empty;

            var sb = new StringBuilder(unified.Length);
            bool wroteAnyLine = false;
            for (int i = firstNonEmpty; i <= lastNonEmpty; i++)
            {
                string line = lines[i].Trim();
                if (ignoreExtraSpaces && line.Length == 0)
                    continue;

                if (wroteAnyLine)
                    sb.Append('\n');
                wroteAnyLine = true;

                if (!ignoreExtraSpaces)
                {
                    sb.Append(line);
                    continue;
                }

                bool prevSpace = false;
                for (int c = 0; c < line.Length; c++)
                {
                    char ch = line[c];
                    if (ch == ' ' || ch == '\t' || ch == '\u3000')
                    {
                        if (!prevSpace)
                        {
                            sb.Append(' ');
                            prevSpace = true;
                        }
                    }
                    else
                    {
                        sb.Append(ch);
                        prevSpace = false;
                    }
                }
            }

            return sb.ToString();
        }
    }

    /// <summary>
    /// Stateless bridge connecting DesktopGame's virtual filesystem to a single WWCraft CraftDatabase.
    /// </summary>
    public static class DesktopCraftHelper
    {
        public static bool TryCompileText(
            CraftDatabase db,
            string rawText,
            out CraftMaterialDef matchedMaterial,
            out DesktopSpecialTxtPayload matchedPayload)
        {
            matchedMaterial = null;
            matchedPayload = null;
            if (db == null)
                return false;

            var all = db.CollectAllMaterials();
            for (int i = 0; i < all.Count; i++)
            {
                var mat = all[i];
                var payload = mat?.GetPayload<DesktopSpecialTxtPayload>();
                if (payload != null && payload.Matches(rawText))
                {
                    matchedMaterial = mat;
                    matchedPayload = payload;
                    return true;
                }
            }
            return false;
        }

        public static Sprite ResolveImageSprite(CraftDatabase db, string imageKey)
        {
            if (db == null || string.IsNullOrEmpty(imageKey))
                return null;

            var all = db.CollectAllMaterials();
            for (int i = 0; i < all.Count; i++)
            {
                var mat = all[i];
                var fp = mat?.GetPayload<DesktopFileMaterialPayload>();
                if (fp != null &&
                    !string.IsNullOrEmpty(fp.ImageKey) &&
                    string.Equals(fp.ImageKey, imageKey, StringComparison.OrdinalIgnoreCase) &&
                    mat.Icon != null)
                {
                    return mat.Icon;
                }
            }
            return null;
        }

        public static CraftEntry BuildCraftEntry(CraftDatabase db, ComputerFileEntry file)
        {
            var tags = new List<string>();
            AddBaseKindTags(file.Kind, tags);

            string resolvedId = file.MaterialId?.Trim() ?? string.Empty;
            CraftMaterialDef resolvedMat = null;

            if (db != null)
            {
                // 1. Check compiled special .txt material (or dynamic compile fallback)
                if (!string.IsNullOrEmpty(file.CompiledRuleId))
                {
                    var candidate = db.GetMaterialById(file.CompiledRuleId);
                    if (candidate?.GetPayload<DesktopSpecialTxtPayload>() != null)
                        resolvedMat = candidate;
                }

                if (resolvedMat == null && file.Kind == ComputerFileKind.Text && TryCompileText(db, file.Content, out var liveMat, out _))
                {
                    resolvedMat = liveMat;
                }

                // 2. Check explicit MaterialId
                if (resolvedMat == null && !string.IsNullOrEmpty(resolvedId))
                    resolvedMat = db.GetMaterialById(resolvedId);

                // 3. Check BuiltInFileId / ImageKey bindings on DesktopFileMaterialPayload
                if (resolvedMat == null)
                {
                    var all = db.CollectAllMaterials();
                    for (int i = 0; i < all.Count; i++)
                    {
                        var mat = all[i];
                        var fp = mat?.GetPayload<DesktopFileMaterialPayload>();
                        if (fp == null) continue;

                        if (!string.IsNullOrEmpty(fp.BuiltInFileId) &&
                            string.Equals(fp.BuiltInFileId, file.Id, StringComparison.OrdinalIgnoreCase))
                        {
                            resolvedMat = mat;
                            break;
                        }

                        if (file.Kind == ComputerFileKind.Image &&
                            !string.IsNullOrEmpty(fp.ImageKey) &&
                            string.Equals(fp.ImageKey, file.ImageKey, StringComparison.OrdinalIgnoreCase))
                        {
                            resolvedMat = mat;
                            break;
                        }
                    }
                }
            }

            if (resolvedMat != null)
            {
                resolvedId = resolvedMat.Id?.Trim() ?? resolvedId;
                AppendUniqueTags(tags, resolvedMat.Tags);
            }

            if (string.IsNullOrEmpty(resolvedId))
                resolvedId = !string.IsNullOrEmpty(file.ImageKey) ? file.ImageKey : file.Id;

            return new CraftEntry(resolvedId, 1, tags, instanceKey: file.Id, payload: file);
        }

        public static DesktopFileVisualStyle ResolveVisualStyle(CraftDatabase db, ComputerFileEntry file)
        {
            if (db != null)
            {
                // 1. Compiled special .txt glow visual
                if (file.Kind == ComputerFileKind.Text)
                {
                    string lookupId = !string.IsNullOrEmpty(file.CompiledRuleId) ? file.CompiledRuleId : file.MaterialId;
                    var mat = !string.IsNullOrEmpty(lookupId) ? db.GetMaterialById(lookupId) : null;
                    var sp = mat?.GetPayload<DesktopSpecialTxtPayload>();
                    if (sp != null && sp.Enabled)
                    {
                        return new DesktopFileVisualStyle(
                            hasSpecialVisual: true,
                            enableGlowOutline: sp.EnableGlowOutline,
                            glowOutlineColor: sp.GlowOutlineColor,
                            iconTintColor: sp.IconTintColor,
                            hasCustomBadgeColor: true,
                            badgeColor: sp.BadgeColor,
                            badgeText: string.IsNullOrWhiteSpace(sp.BadgeText) ? "★TXT" : sp.BadgeText,
                            customIconSprite: mat.Icon,
                            specialDisplayName: mat.DisplayName);
                    }
                }

                // 2. Static file visual override (.fbx / .act / .img)
                var staticMat = !string.IsNullOrEmpty(file.MaterialId) ? db.GetMaterialById(file.MaterialId) : null;
                if (staticMat != null)
                {
                    var fp = staticMat.GetPayload<DesktopFileMaterialPayload>();
                    Color tint = fp != null ? fp.IconTintColor : Color.white;
                    bool customBadge = fp != null && fp.UseAccentAsBadgeColor;
                    string badgeText = fp != null ? fp.CustomBadgeText : string.Empty;
                    bool hasAny = customBadge || tint != Color.white || !string.IsNullOrWhiteSpace(badgeText);

                    if (hasAny)
                    {
                        return new DesktopFileVisualStyle(
                            hasSpecialVisual: true,
                            enableGlowOutline: false,
                            glowOutlineColor: Color.clear,
                            iconTintColor: tint,
                            hasCustomBadgeColor: customBadge,
                            badgeColor: staticMat.AccentColor,
                            badgeText: badgeText,
                            customIconSprite: null,
                            specialDisplayName: staticMat.DisplayName);
                    }
                }
            }

            // Fallback glow if compiled file loaded before DB lookup
            if (file.IsCompiledSpecialText)
            {
                return new DesktopFileVisualStyle(
                    hasSpecialVisual: true,
                    enableGlowOutline: true,
                    glowOutlineColor: new Color(0.24f, 0.88f, 1.0f, 0.96f),
                    iconTintColor: new Color(0.84f, 0.97f, 1.0f, 1.0f),
                    hasCustomBadgeColor: true,
                    badgeColor: new Color(0.08f, 0.68f, 0.86f, 0.98f),
                    badgeText: "★TXT",
                    customIconSprite: null,
                    specialDisplayName: file.CompiledRuleId);
            }

            return default;
        }

        public static void AddBaseKindTags(ComputerFileKind kind, List<string> tags)
        {
            switch (kind)
            {
                case ComputerFileKind.Text: AddUnique(tags, "File.Txt"); break;
                case ComputerFileKind.Story: AddUnique(tags, "File.Story"); break;
                case ComputerFileKind.Image: AddUnique(tags, "File.Img"); break;
                case ComputerFileKind.Model: AddUnique(tags, "File.Fbx"); break;
                case ComputerFileKind.Action: AddUnique(tags, "File.Act"); break;
                case ComputerFileKind.Archive: AddUnique(tags, "File.Zip"); break;
                default: AddUnique(tags, "File.Corrupted"); break;
            }
        }

        private static void AppendUniqueTags(List<string> dest, List<string> src)
        {
            if (src == null) return;
            for (int i = 0; i < src.Count; i++)
                AddUnique(dest, src[i]);
        }

        private static void AddUnique(List<string> list, string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            string trimmed = value.Trim();
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], trimmed, StringComparison.OrdinalIgnoreCase))
                    return;
            }
            list.Add(trimmed);
        }
    }
}
