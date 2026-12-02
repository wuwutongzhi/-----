using System;
using System.Collections.Generic;

namespace DesktopGame
{
    public enum ComputerRenameResult { Success, InvalidName, Unavailable, SaveFailed }
    internal enum ComputerFilePasteResult { Success, Unavailable, SaveFailed }

    public enum ComputerFileKind
    {
        Text = 0,
        Story = 1,
        Image = 2,
        Corrupted = 3,
        Archive = 4,
        Model = 5,
        Action = 6,
        Video = 7,
        Material = 8
    }

    public static class ComputerFileExtensions
    {
        public const string Txt = ".txt";
        public const string Story = ".story";
        public const string Md = ".md";
        public const string Img = ".img";
        public const string Png = ".png";
        public const string Jpg = ".jpg";
        public const string Mp4 = ".mp4";
        public const string Vid = ".vid";
        public const string Err = ".err";
        public const string Zip = ".zip";
        public const string Fbx = ".fbx";
        public const string Act = ".act";
        public const string Mat = ".mat";

        public static string NormalizeExtension(string rawExtension)
        {
            if (string.IsNullOrWhiteSpace(rawExtension))
                return string.Empty;

            string trimmed = rawExtension.Trim().ToLowerInvariant();
            if (!trimmed.StartsWith(".", StringComparison.Ordinal))
                trimmed = "." + trimmed;
            return trimmed;
        }

        public static ComputerFileKind ResolveKind(string extension)
        {
            return NormalizeExtension(extension) switch
            {
                Txt => ComputerFileKind.Text,
                Story or Md => ComputerFileKind.Story,
                Img or Png or Jpg => ComputerFileKind.Image,
                Mp4 or Vid => ComputerFileKind.Video,
                Zip => ComputerFileKind.Archive,
                Fbx => ComputerFileKind.Model,
                Act => ComputerFileKind.Action,
                Mat => ComputerFileKind.Material,
                _ => ComputerFileKind.Corrupted
            };
        }

        public static string GetBadgeText(string extension)
        {
            string norm = NormalizeExtension(extension);
            if (string.IsNullOrEmpty(norm) || norm == ".")
                return "???";
            string bare = norm.Substring(1).ToUpperInvariant();
            return bare.Length > 5 ? bare.Substring(0, 5) : bare;
        }

        public static string GetKindDisplayName(ComputerFileKind kind) => kind switch
        {
            ComputerFileKind.Text => "文本文档",
            ComputerFileKind.Story => "故事卡片",
            ComputerFileKind.Image => "图像文件",
            ComputerFileKind.Video => "视频文件",
            ComputerFileKind.Archive => "压缩包",
            ComputerFileKind.Model => "3D 模型素材",
            ComputerFileKind.Action => "动作素材",
            ComputerFileKind.Material => "材质文件",
            _ => "损坏 / 未知格式"
        };

        public static void SplitFileName(string fullName, string fallbackExtension, out string baseName, out string extension)
        {
            string trimmed = (fullName ?? string.Empty).Trim();
            int dot = trimmed.LastIndexOf('.');
            if (dot > 0 && dot < trimmed.Length - 1)
            {
                baseName = trimmed.Substring(0, dot).Trim();
                extension = NormalizeExtension(trimmed.Substring(dot));
            }
            else if (dot == trimmed.Length - 1 && dot > 0)
            {
                baseName = trimmed.Substring(0, dot).Trim();
                extension = NormalizeExtension(fallbackExtension);
            }
            else
            {
                baseName = trimmed;
                extension = NormalizeExtension(fallbackExtension);
            }

            if (string.IsNullOrEmpty(baseName))
                baseName = "未命名";
            if (string.IsNullOrEmpty(extension))
                extension = Txt;
        }
    }

    [Serializable]
    public sealed class ComputerFolderRecord
    {
        public string Id;
        public string ParentId;
        public string Name;
        public int DesktopColumn = -1;
        public int DesktopRow = -1;
    }

    [Serializable]
    public sealed class ComputerFileCrossPayload
    {
        public string Extension;
        public string TextContent;
        public string ImageKey;
        public string VideoKey;
        public string Subtitle;
    }

    [Serializable]
    public sealed class ComputerFileRecord
    {
        public string Id;
        public string ParentId;
        public string BaseName;
        public string Extension = ComputerFileExtensions.Txt;
        public bool IsBuiltIn;
        public bool IsCorrupted;
        public string TextContent;
        public string ImageKey;
        public string VideoKey;
        public string Subtitle;
        public string PackRecipeId;
        public string PackSummary;
        public string ItemId;
        public string MaterialId;
        public string CompiledRuleId;
        public int DesktopColumn = -1;
        public int DesktopRow = -1;
        public List<ComputerFileCrossPayload> CrossPayloads = new();

        public string FullName => (BaseName ?? string.Empty) + (Extension ?? string.Empty);
    }

    [Serializable]
    public sealed class ComputerFileSystemSaveState
    {
        public List<ComputerFolderRecord> Folders = new();
        public List<ComputerFileRecord> Files = new();
        public bool PetConsumedDemoArchive;
    }

    public readonly struct ComputerFolderEntry
    {
        public readonly string Id;
        public readonly string ParentId;
        public readonly string Name;
        public readonly bool IsBuiltIn;
        public readonly int DesktopColumn;
        public readonly int DesktopRow;

        public ComputerFolderEntry(
            string id,
            string parentId,
            string name,
            bool isBuiltIn,
            int desktopColumn = -1,
            int desktopRow = -1)
        {
            Id = id;
            ParentId = parentId;
            Name = name;
            IsBuiltIn = isBuiltIn;
            DesktopColumn = desktopColumn;
            DesktopRow = desktopRow;
        }
    }

    public readonly struct ComputerFileEntry
    {
        public readonly string Id;
        public readonly string ParentId;
        public readonly string BaseName;
        public readonly string Extension;
        public readonly string Name;
        public readonly ComputerFileKind Kind;
        public readonly bool IsBuiltIn;
        public readonly string Content;
        public readonly string ImageKey;
        public readonly string VideoKey;
        public readonly string Subtitle;
        public readonly string PackRecipeId;
        public readonly string PackSummary;
        public readonly string ItemId;
        public readonly string MaterialId;
        public readonly string CompiledRuleId;
        public readonly int DesktopColumn;
        public readonly int DesktopRow;

        public bool IsCompiledSpecialText => Kind == ComputerFileKind.Text && !string.IsNullOrEmpty(CompiledRuleId);

        public ComputerFileEntry(
            string id,
            string parentId,
            string baseName,
            string extension,
            ComputerFileKind kind,
            bool isBuiltIn,
            string content,
            string imageKey,
            string subtitle,
            int desktopColumn = -1,
            int desktopRow = -1,
            string packRecipeId = "",
            string packSummary = "",
            string materialId = "",
            string compiledRuleId = "",
            string videoKey = "",
            string itemId = "")
        {
            Id = id;
            ParentId = parentId;
            BaseName = baseName;
            Extension = extension;
            Name = baseName + extension;
            Kind = kind;
            IsBuiltIn = isBuiltIn;
            Content = content;
            ImageKey = imageKey;
            VideoKey = videoKey ?? string.Empty;
            Subtitle = subtitle;
            PackRecipeId = packRecipeId ?? string.Empty;
            PackSummary = packSummary ?? string.Empty;
            ItemId = itemId ?? string.Empty;
            MaterialId = materialId ?? string.Empty;
            CompiledRuleId = compiledRuleId ?? string.Empty;
            DesktopColumn = desktopColumn;
            DesktopRow = desktopRow;
        }
    }

    public readonly struct ComputerBreadcrumbSegment
    {
        public readonly string Id;
        public readonly string Label;
        public readonly bool IsClickable;

        public ComputerBreadcrumbSegment(string id, string label, bool isClickable)
        {
            Id = id;
            Label = label;
            IsClickable = isClickable;
        }
    }
}
