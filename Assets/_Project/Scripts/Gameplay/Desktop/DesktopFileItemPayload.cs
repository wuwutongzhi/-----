using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;
using UnityEngine.Video;
using WWItem;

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
    /// Optional compilation matching & visual override rule for special .txt script items in WWItem.
    /// </summary>
    [Serializable]
    public sealed class SpecialTxtCompileRule
    {
        public bool Enabled;

        [Header("文本编译校验规则")]
        public SpecialTxtMatchMode MatchMode = SpecialTxtMatchMode.NormalizedExact;

        [Tooltip("NormalizedExact 模式下：忽略多余空行与连续空格/制表符，并去掉每行首尾空白。")]
        public bool IgnoreExtraSpaces = true;

        [Tooltip("是否忽略英文字母大小写。")]
        public bool IgnoreCase;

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

    [MovedFrom(false, "DesktopGame", "Assembly-CSharp", "DesktopFileItemPayload")]
    [Serializable, DisplayName("桌面文件")]
    public sealed class DesktopFileItemPayload : ItemPayload
    {
        public string Extension = ComputerFileExtensions.Zip;
        [TextArea(3, 8)] public string Text;
        public UnityEngine.Object Asset;

        [Tooltip("若对应内置文件 ID（如 note / vivian_poster），填此处可自动识别。")]
        public string BuiltInFileId = string.Empty;

        [Tooltip("若对应图片资源 Key（如 vivian_combat），填此处可自动识别，并复用物品图标作为看图 Sprite。")]
        public string ImageKey = string.Empty;

        [Header("图标视觉覆盖（可选）")]
        public Color IconTintColor = Color.white;
        public bool UseAccentAsBadgeColor;
        public Color AccentColor = new(0.28f, 0.56f, 0.86f, 1f);
        public string CustomBadgeText = string.Empty;

        [Header("特殊 .txt 编译校验（可选）")]
        public SpecialTxtCompileRule SpecialTxt = new();

        public ComputerFileKind Kind => ComputerFileExtensions.ResolveKind(Extension);

        public static Type AssetTypeFor(ComputerFileKind kind) => kind switch
        {
            ComputerFileKind.Image or ComputerFileKind.Story => typeof(Sprite),
            ComputerFileKind.Video => typeof(VideoClip),
            ComputerFileKind.Model => typeof(GameObject),
            ComputerFileKind.Action => typeof(AnimationClip),
            ComputerFileKind.Material => typeof(Material),
            _ => null
        };

        public override void CollectValidationIssues(ICollection<string> issues)
        {
            if (string.IsNullOrWhiteSpace(Extension))
                issues.Add("桌面文件缺少后缀。");

            var assetType = AssetTypeFor(Kind);
            if (assetType != null && Asset != null && !assetType.IsInstanceOfType(Asset))
                issues.Add($"文件资产应为 {assetType.Name}。");
        }
    }
}
