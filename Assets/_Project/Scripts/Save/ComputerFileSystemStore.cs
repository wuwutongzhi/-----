using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using WWSave;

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

    /// <summary>
    /// Modular global save participant for the in-game "My Computer" + Desktop filesystem ("computer_fs").
    /// Supports nested folders, desktop grid placement, and DesktopExplorer-style extension-driven file
    /// presentation with lossless cross-type morphing when renaming file extensions.
    /// </summary>
    public sealed class ComputerFileSystemStore : ISaveable<ComputerFileSystemSaveState>, IVersionedSaveable, IDisposable
    {
        public const string RootId = "computer";
        public const string RootDisplayName = "我的电脑";
        public const string DesktopId = "desktop";
        public const string DocumentsId = "documents";
        public const string DownloadsId = "downloads";
        public const int BuiltInDesktopIconCount = 8;
        private const string DemoPetArchiveId = "demo_desktop_zip";
        internal const string PetGuideFileId = "pet_readme";
        private const string LegacyPetGuideText = "双击桌面上的「桌宠」图标即可召唤薇薇安。\n右键桌宠可打开轮盘菜单切换动作、服装与设置。\n\n桌面网络：desk.local\n按住 Ctrl 单击网址，或右键选择「打开链接」。";
        private const string PetGuideText = "双击桌面上的「桌宠」图标召唤薇薇安。把 ZIP 拖到她身上，看看她会学到什么。\n" +
            "右键打开她当前形态的菜单。进化到 3D 后，按住右键拖动可以换个角度看。\n\n" +
            "打包方法：把配方里的文件放进同一个空文件夹，再右键打包。\n" +
            "像素萌芽：文档里的薇薇安纪念照。\n招呼记录：文档里的便笺。\n节拍练习：下载里的动作练习。\n" +
            "数列侦探：便笺 + 薇薇安纪念照。\n薇薇安驱动礼盒：薇薇安模型 + 发光驱动脚本。\n" +
            "夜色壁纸：薇薇安纪念照 + 发光驱动脚本。\n海岸衣装：把下载里的神秘附件改为 .img，再和发光驱动脚本一起打包。\n\n" +
            "桌面网络：desk.local\n按住 Ctrl 单击网址，或右键选择「打开链接」。";

        public const string ImageKeyVivianSwimsuit = "vivian_swimsuit";
        public const string ImageKeyVivianCombat = "vivian_combat";
        public const string ImageKeyVivianLogo = "vivian_logo";
        public const string ImageKeyGalleryEvening = "gallery_evening";
        public const string ImageKeyGalleryFuji = "gallery_fuji";
        public const string VideoKeyDemoClip = "demo_clip";
        public const string VideoKeyDemoNight = "demo_clip_night";
        public const string VideoKeyDemoFuji = "demo_clip_fuji";

        private static readonly ComputerFolderEntry[] BuiltInFolders =
        {
            new(DesktopId, RootId, "桌面", true),
            new(DocumentsId, RootId, "文档", true),
            new(DownloadsId, RootId, "下载", true)
        };

        private readonly GameSaveManager _saveManager;
        private readonly IDisposable _registration;
        private readonly List<ComputerFolderRecord> _userFolders = new();
        private readonly List<ComputerFileRecord> _files = new();
        private string _clipboardFileId;
        private bool _clipboardCut;
        private bool _petConsumedDemoArchive;

        public string SaveId => "computer_fs";
        public int DataVersion => 1;
        public IReadOnlyList<ComputerFolderRecord> UserFolders => _userFolders;
        public IReadOnlyList<ComputerFileRecord> AllFiles => _files;

        public event Action Changed;

        public ComputerFileSystemStore(GameSaveManager saveManager)
        {
            _saveManager = saveManager ?? throw new ArgumentNullException(nameof(saveManager));
            SeedDefaultFiles();
            _registration = _saveManager.Register(this);
        }

        public void Dispose()
        {
            _registration?.Dispose();
        }

        public bool FolderExists(string folderId)
        {
            if (string.IsNullOrEmpty(folderId))
                return false;
            if (folderId == RootId)
                return true;
            return TryGetFolder(folderId, out _);
        }

        public bool TryGetFolder(string folderId, out ComputerFolderEntry entry)
        {
            if (folderId == RootId)
            {
                entry = new ComputerFolderEntry(RootId, null, RootDisplayName, true);
                return true;
            }

            for (int i = 0; i < BuiltInFolders.Length; i++)
            {
                if (string.Equals(BuiltInFolders[i].Id, folderId, StringComparison.Ordinal))
                {
                    entry = BuiltInFolders[i];
                    return true;
                }
            }

            for (int i = 0; i < _userFolders.Count; i++)
            {
                var f = _userFolders[i];
                if (string.Equals(f.Id, folderId, StringComparison.Ordinal))
                {
                    entry = new ComputerFolderEntry(f.Id, f.ParentId, f.Name, false, f.DesktopColumn, f.DesktopRow);
                    return true;
                }
            }

            entry = default;
            return false;
        }

        public bool TryGetFile(string fileId, out ComputerFileEntry entry)
        {
            var rec = FindFileRecord(fileId);
            if (rec != null)
            {
                entry = ToEntry(rec);
                return true;
            }

            entry = default;
            return false;
        }

        public string GetFolderDisplayName(string folderId)
        {
            if (string.IsNullOrEmpty(folderId) || string.Equals(folderId, RootId, StringComparison.Ordinal))
                return RootDisplayName;
            return TryGetFolder(folderId, out var folder) ? folder.Name : RootDisplayName;
        }

        public List<(ComputerFolderEntry Folder, int Depth)> GetAllFoldersHierarchical()
        {
            var result = new List<(ComputerFolderEntry, int)>();
            if (TryGetFolder(RootId, out var root))
            {
                result.Add((root, 0));
                AppendChildFoldersRecursive(RootId, 1, result, new HashSet<string>(StringComparer.Ordinal) { RootId });
            }
            return result;
        }

        private void AppendChildFoldersRecursive(
            string parentId,
            int depth,
            List<(ComputerFolderEntry, int)> output,
            HashSet<string> visited)
        {
            var children = GetChildFolders(parentId);
            for (int i = 0; i < children.Count; i++)
            {
                var child = children[i];
                if (!visited.Add(child.Id))
                    continue;
                output.Add((child, depth));
                AppendChildFoldersRecursive(child.Id, depth + 1, output, visited);
            }
        }

        public List<ComputerFileEntry> GetFilesByKind(ComputerFileKind kind, string folderId = null)
        {
            var result = new List<ComputerFileEntry>();
            bool filterFolder = !string.IsNullOrEmpty(folderId);
            for (int i = 0; i < _files.Count; i++)
            {
                var rec = _files[i];
                if (filterFolder && !string.Equals(rec.ParentId, folderId, StringComparison.Ordinal))
                    continue;
                var entry = ToEntry(rec);
                if (entry.Kind == kind)
                    result.Add(entry);
            }
            return result;
        }

        public List<ComputerFolderEntry> GetChildFolders(string parentId)
        {
            string parent = FolderExists(parentId) ? parentId : RootId;
            var result = new List<ComputerFolderEntry>();

            for (int i = 0; i < BuiltInFolders.Length; i++)
            {
                if (string.Equals(BuiltInFolders[i].ParentId, parent, StringComparison.Ordinal))
                    result.Add(BuiltInFolders[i]);
            }

            for (int i = 0; i < _userFolders.Count; i++)
            {
                var f = _userFolders[i];
                if (string.Equals(f.ParentId, parent, StringComparison.Ordinal))
                    result.Add(new ComputerFolderEntry(f.Id, f.ParentId, f.Name, false, f.DesktopColumn, f.DesktopRow));
            }

            return result;
        }

        public List<ComputerFolderEntry> GetDesktopFolders() => GetChildFolders(DesktopId);

        public List<ComputerFileEntry> GetChildFiles(string parentId)
        {
            string parent = FolderExists(parentId) ? parentId : RootId;
            var result = new List<ComputerFileEntry>();

            for (int i = 0; i < _files.Count; i++)
            {
                var f = _files[i];
                if (string.Equals(f.ParentId, parent, StringComparison.Ordinal))
                    result.Add(ToEntry(f));
            }

            return result;
        }

        public List<ComputerFileEntry> GetDesktopFiles() => GetChildFiles(DesktopId);

        public List<ComputerBreadcrumbSegment> BuildBreadcrumbs(string folderId, string activeFileName = null)
        {
            var chain = new List<ComputerFolderEntry>();
            var visited = new HashSet<string>(StringComparer.Ordinal);
            string cursor = FolderExists(folderId) ? folderId : RootId;

            while (!string.IsNullOrEmpty(cursor) && visited.Add(cursor) && TryGetFolder(cursor, out var current))
            {
                chain.Add(current);
                if (current.Id == RootId)
                    break;
                cursor = current.ParentId;
            }

            if (chain.Count == 0 || chain[chain.Count - 1].Id != RootId)
                chain.Add(new ComputerFolderEntry(RootId, null, RootDisplayName, true));

            chain.Reverse();

            bool hasFile = !string.IsNullOrEmpty(activeFileName);
            var segments = new List<ComputerBreadcrumbSegment>(chain.Count + (hasFile ? 1 : 0));
            for (int i = 0; i < chain.Count; i++)
            {
                bool isLast = !hasFile && i == chain.Count - 1;
                segments.Add(new ComputerBreadcrumbSegment(chain[i].Id, chain[i].Name, !isLast));
            }

            if (hasFile)
                segments.Add(new ComputerBreadcrumbSegment(null, activeFileName, false));

            return segments;
        }

        public string GetDisplayPath(string folderId)
        {
            var crumbs = BuildBreadcrumbs(folderId);
            var parts = new string[crumbs.Count];
            for (int i = 0; i < crumbs.Count; i++)
                parts[i] = crumbs[i].Label;
            return string.Join(" / ", parts);
        }

        public bool CanMoveFolder(string folderId, string targetParentId)
        {
            if (string.IsNullOrEmpty(folderId) || string.IsNullOrEmpty(targetParentId))
                return false;
            if (!TryGetFolder(folderId, out var source) || source.IsBuiltIn)
                return false;
            if (!FolderExists(targetParentId))
                return false;
            if (string.Equals(folderId, targetParentId, StringComparison.Ordinal))
                return false;

            var visited = new HashSet<string>(StringComparer.Ordinal);
            string cursor = targetParentId;
            while (!string.IsNullOrEmpty(cursor) && visited.Add(cursor) && TryGetFolder(cursor, out var node))
            {
                if (string.Equals(node.Id, folderId, StringComparison.Ordinal))
                    return false;
                if (node.Id == RootId)
                    break;
                cursor = node.ParentId;
            }

            return true;
        }

        public bool CanMoveFile(string fileId, string targetParentId)
        {
            if (string.IsNullOrEmpty(fileId) || string.IsNullOrEmpty(targetParentId))
                return false;
            return FindFileRecord(fileId) != null && FolderExists(targetParentId);
        }

        public (int col, int row) FindNearestFreeDesktopCell(
            int desiredCol,
            int desiredRow,
            int maxCols,
            int maxRows,
            string excludeId = null)
        {
            int cols = Math.Max(2, maxCols);
            int rows = Math.Max(BuiltInDesktopIconCount + 1, maxRows);
            int clampedCol = Math.Clamp(desiredCol < 0 ? 1 : desiredCol, 0, cols - 1);
            int clampedRow = Math.Clamp(desiredRow < 0 ? 0 : desiredRow, 0, rows - 1);

            var occupied = CollectOccupiedDesktopCells(excludeId);
            if (!occupied.Contains((clampedCol, clampedRow)))
                return (clampedCol, clampedRow);

            int bestCol = clampedCol;
            int bestRow = clampedRow;
            int bestDistSq = int.MaxValue;
            bool found = false;

            for (int c = 0; c < cols; c++)
            {
                for (int r = 0; r < rows; r++)
                {
                    if (occupied.Contains((c, r)))
                        continue;

                    int dc = c - clampedCol;
                    int dr = r - clampedRow;
                    int distSq = dc * dc + dr * dr;
                    if (!found || distSq < bestDistSq)
                    {
                        found = true;
                        bestDistSq = distSq;
                        bestCol = c;
                        bestRow = r;
                    }
                }
            }

            return found ? (bestCol, bestRow) : (cols - 1, rows - 1);
        }

        // ==================== Folder Operations ====================

        public async UniTask<ComputerFolderRecord> CreateFolderAsync(string parentId, string desiredName = null)
        {
            string parent = FolderExists(parentId) ? parentId : RootId;
            if (parent == DesktopId)
                return await CreateFolderOnDesktopAsync(1, 0, 12, 7, desiredName);

            string baseName = string.IsNullOrWhiteSpace(desiredName) ? "文件夹" : desiredName.Trim();
            string uniqueName = MakeUniqueFolderName(parent, baseName, excludeFolderId: null);

            var record = new ComputerFolderRecord
            {
                Id = Guid.NewGuid().ToString("N"),
                ParentId = parent,
                Name = uniqueName,
                DesktopColumn = -1,
                DesktopRow = -1
            };
            _userFolders.Add(record);
            Changed?.Invoke();
            await _saveManager.CommitChangeAsync("create folder");
            return record;
        }

        public async UniTask<ComputerFolderRecord> CreateFolderOnDesktopAsync(
            int desiredCol,
            int desiredRow,
            int maxCols,
            int maxRows,
            string desiredName = null)
        {
            string baseName = string.IsNullOrWhiteSpace(desiredName) ? "文件夹" : desiredName.Trim();
            string uniqueName = MakeUniqueFolderName(DesktopId, baseName, excludeFolderId: null);
            var (col, row) = FindNearestFreeDesktopCell(desiredCol, desiredRow, maxCols, maxRows);

            var record = new ComputerFolderRecord
            {
                Id = Guid.NewGuid().ToString("N"),
                ParentId = DesktopId,
                Name = uniqueName,
                DesktopColumn = col,
                DesktopRow = row
            };
            _userFolders.Add(record);
            Changed?.Invoke();
            await _saveManager.CommitChangeAsync("create desktop folder");
            return record;
        }

        public async UniTask<bool> MoveFolderAsync(
            string folderId,
            string targetParentId,
            int desiredCol = -1,
            int desiredRow = -1,
            int maxCols = 12,
            int maxRows = 7)
        {
            if (!CanMoveFolder(folderId, targetParentId))
                return false;

            var record = FindUserFolderRecord(folderId);
            if (record == null)
                return false;

            if (targetParentId == DesktopId)
            {
                var (col, row) = FindNearestFreeDesktopCell(desiredCol, desiredRow, maxCols, maxRows, excludeId: record.Id);
                bool sameParent = string.Equals(record.ParentId, DesktopId, StringComparison.Ordinal);
                if (sameParent && record.DesktopColumn == col && record.DesktopRow == row)
                    return true;

                if (!sameParent)
                    record.Name = MakeUniqueFolderName(DesktopId, record.Name, excludeFolderId: record.Id);

                record.ParentId = DesktopId;
                record.DesktopColumn = col;
                record.DesktopRow = row;
                Changed?.Invoke();
                return await _saveManager.CommitChangeAsync("move folder to desktop");
            }
            else
            {
                if (string.Equals(record.ParentId, targetParentId, StringComparison.Ordinal))
                    return true;

                record.Name = MakeUniqueFolderName(targetParentId, record.Name, excludeFolderId: record.Id);
                record.ParentId = targetParentId;
                record.DesktopColumn = -1;
                record.DesktopRow = -1;
                Changed?.Invoke();
                return await _saveManager.CommitChangeAsync("move folder");
            }
        }

        public async UniTask<ComputerRenameResult> RenameFolderAsync(string folderId, string newName)
        {
            string trimmed = newName?.Trim();
            if (!IsValidRename(trimmed))
                return ComputerRenameResult.InvalidName;

            var target = FindUserFolderRecord(folderId);
            if (target == null)
                return ComputerRenameResult.Unavailable;

            string uniqueName = MakeUniqueFolderName(target.ParentId, trimmed, excludeFolderId: target.Id);
            if (string.Equals(target.Name, uniqueName, StringComparison.Ordinal))
                return ComputerRenameResult.Success;

            target.Name = uniqueName;
            Changed?.Invoke();
            return await _saveManager.CommitChangeAsync("rename folder")
                ? ComputerRenameResult.Success : ComputerRenameResult.SaveFailed;
        }

        public async UniTask<bool> DeleteFolderAsync(string folderId)
        {
            if (string.IsNullOrEmpty(folderId) || folderId == RootId)
                return false;

            var toRemove = new HashSet<string>(StringComparer.Ordinal);
            if (FindUserFolderRecord(folderId) == null)
                return false;
            toRemove.Add(folderId);

            bool expanded;
            do
            {
                expanded = false;
                for (int i = 0; i < _userFolders.Count; i++)
                {
                    var f = _userFolders[i];
                    if (!toRemove.Contains(f.Id) && toRemove.Contains(f.ParentId))
                    {
                        toRemove.Add(f.Id);
                        expanded = true;
                    }
                }
            } while (expanded);

            _userFolders.RemoveAll(f => toRemove.Contains(f.Id));
            // Keep built-in files safe (move back to Root if user moved them inside a deleted folder); remove user files inside deleted folders
            for (int i = _files.Count - 1; i >= 0; i--)
            {
                if (!toRemove.Contains(_files[i].ParentId))
                    continue;
                if (_files[i].IsBuiltIn)
                {
                    _files[i].ParentId = RootId;
                    _files[i].DesktopColumn = -1;
                    _files[i].DesktopRow = -1;
                }
                else
                {
                    _files.RemoveAt(i);
                }
            }

            Changed?.Invoke();
            return await _saveManager.CommitChangeAsync("delete folder");
        }

        public async UniTask<bool> ClearUserFoldersAsync()
        {
            if (_userFolders.Count == 0 && !_files.Exists(f => !f.IsBuiltIn))
                return true;

            _userFolders.Clear();
            _files.RemoveAll(f => !f.IsBuiltIn);
            for (int i = 0; i < _files.Count; i++)
            {
                if (!FolderExists(_files[i].ParentId))
                {
                    _files[i].ParentId = RootId;
                    _files[i].DesktopColumn = -1;
                    _files[i].DesktopRow = -1;
                }
            }

            Changed?.Invoke();
            return await _saveManager.CommitChangeAsync("clear user files and folders");
        }

        // ==================== File Operations (Extension-Driven!) ====================

        public UniTask<ComputerFileRecord> CreateTextFileAsync(string parentId, string desiredBaseName = null, string initialText = "")
        {
            string parent = FolderExists(parentId) ? parentId : RootId;
            if (parent == DesktopId)
                return CreateTextFileOnDesktopAsync(1, 0, 12, 7, desiredBaseName, initialText);
            return StoreTextFileAsync(parent, -1, -1, desiredBaseName, initialText);
        }

        public UniTask<ComputerFileRecord> CreateTextFileOnDesktopAsync(
            int desiredCol,
            int desiredRow,
            int maxCols,
            int maxRows,
            string desiredBaseName = null,
            string initialText = "")
        {
            var (col, row) = FindNearestFreeDesktopCell(desiredCol, desiredRow, maxCols, maxRows);
            return StoreTextFileAsync(DesktopId, col, row, desiredBaseName, initialText);
        }

        public UniTask<ComputerFileRecord> ClaimWebTextFileAsync(
            string fileId, string destination, string fileName, string contents)
        {
            if (string.IsNullOrWhiteSpace(fileId))
                throw new ArgumentException("A download file ID is required.", nameof(fileId));

            var existing = FindFileRecord(fileId);
            if (existing != null)
                return UniTask.FromResult(existing);

            if (destination != DesktopId && destination != DownloadsId)
                throw new ArgumentException("Use the virtual desktop or Downloads.", nameof(destination));

            var (column, row) = destination == DesktopId
                ? FindNearestFreeDesktopCell(1, 0, 12, 7)
                : (-1, -1);
            return StoreTextFileAsync(destination, column, row, fileName, contents, fileId);
        }

        internal bool TryAddWebDownload(string id, string baseName, string extension, string text,
            string imageKey, string videoKey, string materialId, string packRecipeId, string packSummary,
            string itemId = null)
        {
            if (FindFileRecord(id) != null)
                return false;

            string resolvedItemId = !string.IsNullOrWhiteSpace(itemId) ? itemId : materialId;
            _files.Add(new ComputerFileRecord
            {
                Id = id,
                ParentId = DownloadsId,
                BaseName = MakeUniqueFileBaseName(DownloadsId, baseName, extension, excludeFileId: null),
                Extension = extension,
                TextContent = text,
                ImageKey = imageKey,
                VideoKey = videoKey,
                ItemId = resolvedItemId,
                MaterialId = materialId,
                PackRecipeId = packRecipeId,
                PackSummary = packSummary
            });
            Changed?.Invoke();
            return true;
        }

        private async UniTask<ComputerFileRecord> StoreTextFileAsync(
            string parent, int col, int row, string desiredBaseName, string initialText, string fileId = null)
        {
            string baseName = string.IsNullOrWhiteSpace(desiredBaseName) ? "文本文档" : desiredBaseName.Trim();
            string uniqueBase = MakeUniqueFileBaseName(parent, baseName, ComputerFileExtensions.Txt, excludeFileId: null);

            var record = new ComputerFileRecord
            {
                Id = fileId ?? Guid.NewGuid().ToString("N"),
                ParentId = parent,
                BaseName = uniqueBase,
                Extension = ComputerFileExtensions.Txt,
                IsBuiltIn = false,
                IsCorrupted = false,
                TextContent = initialText ?? string.Empty,
                DesktopColumn = col,
                DesktopRow = row
            };
            _files.Add(record);
            Changed?.Invoke();
            await _saveManager.CommitChangeAsync(parent == DesktopId ? "create desktop text file" : "create text file");
            return record;
        }

        public async UniTask<ComputerFileRecord> CreateArchiveAsync(
            string parentId,
            string desiredBaseName,
            string packRecipeId,
            string packSummary,
            string subtitle = "",
            int desiredCol = -1,
            int desiredRow = -1,
            int maxCols = 12,
            int maxRows = 7,
            string consumeUserFolderId = null,
            string itemId = null)
        {
            string parent = FolderExists(parentId) ? parentId : RootId;
            string baseName = string.IsNullOrWhiteSpace(desiredBaseName) ? "压缩包" : desiredBaseName.Trim();
            if (baseName.EndsWith(ComputerFileExtensions.Zip, StringComparison.OrdinalIgnoreCase))
                baseName = baseName.Substring(0, baseName.Length - ComputerFileExtensions.Zip.Length).Trim();
            if (string.IsNullOrEmpty(baseName))
                baseName = "压缩包";

            string uniqueBase = MakeUniqueFileBaseName(parent, baseName, ComputerFileExtensions.Zip, excludeFileId: null);

            int col = -1;
            int row = -1;
            if (parent == DesktopId)
            {
                (col, row) = FindNearestFreeDesktopCell(desiredCol, desiredRow, maxCols, maxRows);
            }

            var record = new ComputerFileRecord
            {
                Id = Guid.NewGuid().ToString("N"),
                ParentId = parent,
                BaseName = uniqueBase,
                Extension = ComputerFileExtensions.Zip,
                IsBuiltIn = false,
                IsCorrupted = false,
                TextContent = packSummary ?? string.Empty,
                Subtitle = subtitle ?? string.Empty,
                PackRecipeId = packRecipeId ?? string.Empty,
                PackSummary = packSummary ?? string.Empty,
                ItemId = itemId,
                DesktopColumn = col,
                DesktopRow = row
            };
            _files.Add(record);

            if (!string.IsNullOrEmpty(consumeUserFolderId) && FindUserFolderRecord(consumeUserFolderId) != null)
            {
                RemoveUserFolderTreeInMemory(consumeUserFolderId);
            }

            Changed?.Invoke();
            await _saveManager.CommitChangeAsync("pack folder archive");
            return record;
        }

        private void RemoveUserFolderTreeInMemory(string folderId)
        {
            var toRemove = new HashSet<string>(StringComparer.Ordinal) { folderId };
            bool expanded;
            do
            {
                expanded = false;
                for (int i = 0; i < _userFolders.Count; i++)
                {
                    var f = _userFolders[i];
                    if (!toRemove.Contains(f.Id) && toRemove.Contains(f.ParentId))
                    {
                        toRemove.Add(f.Id);
                        expanded = true;
                    }
                }
            } while (expanded);

            _userFolders.RemoveAll(f => toRemove.Contains(f.Id));
            for (int i = _files.Count - 1; i >= 0; i--)
            {
                if (!toRemove.Contains(_files[i].ParentId))
                    continue;
                if (_files[i].IsBuiltIn)
                {
                    _files[i].ParentId = RootId;
                    _files[i].DesktopColumn = -1;
                    _files[i].DesktopRow = -1;
                }
                else
                {
                    _files.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// Renames a file and applies DesktopExplorer-style extension morphing:
        /// 1) Losslessly archives the current non-corrupted payload into CrossPayloads.
        /// 2) Restores any matching cross-type payload for the target extension/kind.
        /// 3) Auto-converts between .txt and .story/.md while carrying text content.
        /// 4) Falls back to Corrupted presentation for unsupported or missing-data extensions (fully recoverable on rename back).
        /// </summary>
        public async UniTask<ComputerRenameResult> RenameFileAsync(string fileId, string newFullName)
        {
            string trimmed = newFullName?.Trim();
            if (!IsValidRename(trimmed))
                return ComputerRenameResult.InvalidName;

            var record = FindFileRecord(fileId);
            if (record == null)
                return ComputerRenameResult.Unavailable;

            ComputerFileExtensions.SplitFileName(trimmed, record.Extension, out string newBase, out string newExt);
            string uniqueBase = MakeUniqueFileBaseName(record.ParentId, newBase, newExt, excludeFileId: record.Id);

            bool nameChanged = !string.Equals(record.BaseName, uniqueBase, StringComparison.Ordinal);
            bool extChanged = !string.Equals(record.Extension, newExt, StringComparison.OrdinalIgnoreCase);
            if (!nameChanged && !extChanged)
                return ComputerRenameResult.Success;

            if (extChanged)
                ApplyExtensionConversion(record, newExt);

            record.BaseName = uniqueBase;
            record.Extension = newExt;
            Changed?.Invoke();
            return await _saveManager.CommitChangeAsync("rename file")
                ? ComputerRenameResult.Success : ComputerRenameResult.SaveFailed;
        }

        private static bool IsValidRename(string name)
        {
            if (string.IsNullOrEmpty(name) || name.EndsWith(".", StringComparison.Ordinal))
                return false;

            const string invalidCharacters = "\\/:*?\"<>|";
            foreach (char character in name)
                if (char.IsControl(character) || invalidCharacters.IndexOf(character) >= 0)
                    return false;

            return true;
        }

        public async UniTask<ComputerFileRecord> CreateImageFileAsync(
            string parentId,
            string desiredBaseName,
            string imageKey,
            string subtitle = "",
            string extension = ComputerFileExtensions.Png)
        {
            string parent = FolderExists(parentId) ? parentId : DownloadsId;
            string normExt = ComputerFileExtensions.NormalizeExtension(string.IsNullOrWhiteSpace(extension) ? ComputerFileExtensions.Png : extension);
            if (ComputerFileExtensions.ResolveKind(normExt) != ComputerFileKind.Image)
                normExt = ComputerFileExtensions.Png;

            string baseName = string.IsNullOrWhiteSpace(desiredBaseName) ? "聊天图片" : desiredBaseName.Trim();
            if (baseName.EndsWith(ComputerFileExtensions.Png, StringComparison.OrdinalIgnoreCase) ||
                baseName.EndsWith(ComputerFileExtensions.Jpg, StringComparison.OrdinalIgnoreCase) ||
                baseName.EndsWith(ComputerFileExtensions.Img, StringComparison.OrdinalIgnoreCase))
            {
                baseName = baseName.Substring(0, baseName.Length - 4).Trim();
            }
            if (string.IsNullOrEmpty(baseName))
                baseName = "聊天图片";

            string uniqueBase = MakeUniqueFileBaseName(parent, baseName, normExt, excludeFileId: null);

            var record = new ComputerFileRecord
            {
                Id = Guid.NewGuid().ToString("N"),
                ParentId = parent,
                BaseName = uniqueBase,
                Extension = normExt,
                IsBuiltIn = false,
                IsCorrupted = false,
                ImageKey = imageKey ?? string.Empty,
                Subtitle = subtitle ?? string.Empty,
                DesktopColumn = -1,
                DesktopRow = -1
            };
            _files.Add(record);
            Changed?.Invoke();
            await _saveManager.CommitChangeAsync("download image file");
            return record;
        }

        public async UniTask<ComputerFileRecord> CreateMaterialFileAsync(
            string parentId,
            string desiredBaseName,
            string extension,
            string materialId,
            string subtitle = "",
            string imageKey = "",
            string textContent = "",
            int desiredCol = -1,
            int desiredRow = -1,
            int maxCols = 12,
            int maxRows = 7)
        {
            string parent = FolderExists(parentId) ? parentId : RootId;
            string normExt = ComputerFileExtensions.NormalizeExtension(string.IsNullOrWhiteSpace(extension) ? ComputerFileExtensions.Txt : extension);
            string baseName = string.IsNullOrWhiteSpace(desiredBaseName) ? "素材文件" : desiredBaseName.Trim();
            string uniqueBase = MakeUniqueFileBaseName(parent, baseName, normExt, excludeFileId: null);

            int col = -1;
            int row = -1;
            if (parent == DesktopId)
                (col, row) = FindNearestFreeDesktopCell(desiredCol, desiredRow, maxCols, maxRows);

            var record = new ComputerFileRecord
            {
                Id = Guid.NewGuid().ToString("N"),
                ParentId = parent,
                BaseName = uniqueBase,
                Extension = normExt,
                IsBuiltIn = false,
                IsCorrupted = false,
                TextContent = textContent ?? string.Empty,
                ImageKey = imageKey ?? string.Empty,
                Subtitle = subtitle ?? string.Empty,
                ItemId = materialId?.Trim() ?? string.Empty,
                MaterialId = materialId?.Trim() ?? string.Empty,
                DesktopColumn = col,
                DesktopRow = row
            };
            _files.Add(record);
            Changed?.Invoke();
            await _saveManager.CommitChangeAsync("create material file");
            return record;
        }

        public async UniTask<bool> UpdateFileTextAsync(
            string fileId,
            string newText,
            bool applyCompilationResult = false,
            string compiledMaterialId = "",
            string compiledRuleId = "")
        {
            var record = FindFileRecord(fileId);
            if (record == null)
                return false;

            string safeText = newText ?? string.Empty;
            string nextItem = applyCompilationResult ? (compiledMaterialId?.Trim() ?? string.Empty) : record.ItemId;
            string nextMat = applyCompilationResult ? (compiledMaterialId?.Trim() ?? string.Empty) : record.MaterialId;
            string nextRule = applyCompilationResult ? (compiledRuleId?.Trim() ?? string.Empty) : record.CompiledRuleId;

            bool textSame = string.Equals(record.TextContent ?? string.Empty, safeText, StringComparison.Ordinal);
            bool itemSame = string.Equals(record.ItemId ?? string.Empty, nextItem ?? string.Empty, StringComparison.Ordinal);
            bool matSame = string.Equals(record.MaterialId ?? string.Empty, nextMat ?? string.Empty, StringComparison.Ordinal);
            bool ruleSame = string.Equals(record.CompiledRuleId ?? string.Empty, nextRule ?? string.Empty, StringComparison.Ordinal);
            if (textSame && itemSame && matSame && ruleSame)
                return true;

            record.TextContent = safeText;
            if (applyCompilationResult)
            {
                record.ItemId = nextItem;
                record.MaterialId = nextMat;
                record.CompiledRuleId = nextRule;
            }
            Changed?.Invoke();
            return await _saveManager.CommitChangeAsync("edit file text");
        }

        internal void SetFileClipboard(string fileId, bool cut)
        {
            if (FindFileRecord(fileId) == null)
                return;

            _clipboardFileId = fileId;
            _clipboardCut = cut;
        }

        internal bool CanPasteFile(string targetFolderId) => GetPasteSource(targetFolderId) != null;

        internal async UniTask<ComputerFilePasteResult> PasteFileAsync(string targetFolderId)
        {
            var source = GetPasteSource(targetFolderId);
            if (source == null)
                return ComputerFilePasteResult.Unavailable;

            bool saved;
            if (_clipboardCut)
            {
                // MoveFileAsync updates the current game before attempting to save.
                _clipboardFileId = null;
                _clipboardCut = false;
                saved = await MoveFileAsync(source.Id, targetFolderId);
            }
            else
            {
                var copy = CloneFileRecord(source);
                if (source.IsBuiltIn && source.Id == "note" && string.IsNullOrWhiteSpace(copy.ItemId))
                {
                    copy.ItemId = "txt_note_builtin";
                    copy.MaterialId = "txt_note_builtin";
                }
                copy.Id = Guid.NewGuid().ToString("N");
                copy.ParentId = targetFolderId;
                copy.BaseName = MakeUniqueFileBaseName(targetFolderId, source.BaseName, source.Extension, excludeFileId: null);
                copy.IsBuiltIn = false;
                (copy.DesktopColumn, copy.DesktopRow) = targetFolderId == DesktopId
                    ? FindNearestFreeDesktopCell(1, 0, 12, 7)
                    : (-1, -1);
                _files.Add(copy);
                Changed?.Invoke();
                saved = await _saveManager.CommitChangeAsync("copy file");
            }

            return saved ? ComputerFilePasteResult.Success : ComputerFilePasteResult.SaveFailed;
        }

        private ComputerFileRecord GetPasteSource(string targetFolderId)
        {
            if (_clipboardFileId == null || !FolderExists(targetFolderId))
                return null;

            var source = FindFileRecord(_clipboardFileId);
            return _clipboardCut && source?.ParentId == targetFolderId ? null : source;
        }

        public async UniTask<bool> MoveFileAsync(
            string fileId,
            string targetParentId,
            int desiredCol = -1,
            int desiredRow = -1,
            int maxCols = 12,
            int maxRows = 7)
        {
            if (!CanMoveFile(fileId, targetParentId))
                return false;

            var record = FindFileRecord(fileId);
            if (record == null)
                return false;

            if (targetParentId == DesktopId)
            {
                var (col, row) = FindNearestFreeDesktopCell(desiredCol, desiredRow, maxCols, maxRows, excludeId: record.Id);
                bool sameParent = string.Equals(record.ParentId, DesktopId, StringComparison.Ordinal);
                if (sameParent && record.DesktopColumn == col && record.DesktopRow == row)
                    return true;

                if (!sameParent)
                    record.BaseName = MakeUniqueFileBaseName(DesktopId, record.BaseName, record.Extension, excludeFileId: record.Id);

                record.ParentId = DesktopId;
                record.DesktopColumn = col;
                record.DesktopRow = row;
                Changed?.Invoke();
                return await _saveManager.CommitChangeAsync("move file to desktop");
            }
            else
            {
                if (string.Equals(record.ParentId, targetParentId, StringComparison.Ordinal))
                    return true;

                record.BaseName = MakeUniqueFileBaseName(targetParentId, record.BaseName, record.Extension, excludeFileId: record.Id);
                record.ParentId = targetParentId;
                record.DesktopColumn = -1;
                record.DesktopRow = -1;
                Changed?.Invoke();
                return await _saveManager.CommitChangeAsync("move file");
            }
        }

        public async UniTask<bool> DeleteFileAsync(string fileId)
        {
            var record = FindFileRecord(fileId);
            if (record == null || record.IsBuiltIn)
                return false;

            _files.Remove(record);
            Changed?.Invoke();
            return await _saveManager.CommitChangeAsync("delete file");
        }

        internal (ComputerFileRecord Record, int Index) TakeArchiveForPet(string fileId)
        {
            var record = FindFileRecord(fileId);
            if (record == null || record.IsBuiltIn || GetEffectiveKind(record) != ComputerFileKind.Archive)
                return (null, -1);

            int index = _files.IndexOf(record);
            _files.RemoveAt(index);
            if (record.Id == DemoPetArchiveId)
                _petConsumedDemoArchive = true;
            return (record, index);
        }

        internal void FinishPetArchiveConsumption(ComputerFileRecord record, int index, bool committed)
        {
            if (record == null)
                return;
            if (committed)
                Changed?.Invoke();
            else
            {
                if (record.Id == DemoPetArchiveId)
                    _petConsumedDemoArchive = false;
                _files.Insert(Math.Min(index, _files.Count), record);
            }
        }

        private static void ApplyExtensionConversion(ComputerFileRecord record, string targetExt)
        {
            record.CrossPayloads ??= new List<ComputerFileCrossPayload>();

            ComputerFileKind currentKind = GetEffectiveKind(record);
            ComputerFileKind targetKind = ComputerFileExtensions.ResolveKind(targetExt);

            // 1) Archive current valid state so player can always revert extension losslessly
            if (currentKind != ComputerFileKind.Corrupted)
            {
                UpsertCrossPayload(record.CrossPayloads, new ComputerFileCrossPayload
                {
                    Extension = record.Extension,
                    TextContent = record.TextContent,
                    ImageKey = record.ImageKey,
                    VideoKey = record.VideoKey,
                    Subtitle = record.Subtitle
                });
            }

            // 2) Try exact extension match in CrossPayloads, then same-kind match
            ComputerFileCrossPayload matched = FindCrossPayload(record.CrossPayloads, targetExt, targetKind);
            if (matched != null)
            {
                record.TextContent = matched.TextContent;
                record.ImageKey = matched.ImageKey;
                record.VideoKey = matched.VideoKey;
                record.Subtitle = matched.Subtitle;
                record.IsCorrupted = targetKind == ComputerFileKind.Corrupted;
                return;
            }

            // 3) Live text-based conversion between .txt <-> .story/.md (inspired by .npg <-> .stp)
            if ((currentKind == ComputerFileKind.Text && targetKind == ComputerFileKind.Story) ||
                (currentKind == ComputerFileKind.Story && targetKind == ComputerFileKind.Text))
            {
                record.IsCorrupted = false;
                if (targetKind == ComputerFileKind.Story && string.IsNullOrEmpty(record.ImageKey))
                    record.ImageKey = ImageKeyVivianLogo;
                return;
            }

            // Also check if an archived Text/Story payload exists when reviving from .err to .txt/.story
            if (targetKind == ComputerFileKind.Text || targetKind == ComputerFileKind.Story)
            {
                var textLike = FindTextLikePayload(record.CrossPayloads);
                if (textLike != null)
                {
                    record.TextContent = textLike.TextContent;
                    record.ImageKey = targetKind == ComputerFileKind.Story
                        ? (string.IsNullOrEmpty(textLike.ImageKey) ? ImageKeyVivianLogo : textLike.ImageKey)
                        : textLike.ImageKey;
                    record.Subtitle = textLike.Subtitle;
                    record.IsCorrupted = false;
                    return;
                }
            }

            // 4) No valid representation for target extension -> mark corrupted (original data remains safe in CrossPayloads)
            record.IsCorrupted = true;
            record.TextContent = string.Empty;
            record.ImageKey = string.Empty;
            record.VideoKey = string.Empty;
            record.Subtitle = string.Empty;
        }

        private static void UpsertCrossPayload(List<ComputerFileCrossPayload> list, ComputerFileCrossPayload payload)
        {
            string normExt = ComputerFileExtensions.NormalizeExtension(payload.Extension);
            payload.Extension = normExt;
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(ComputerFileExtensions.NormalizeExtension(list[i].Extension), normExt, StringComparison.OrdinalIgnoreCase))
                {
                    list[i] = payload;
                    return;
                }
            }
            list.Add(payload);
        }

        private static ComputerFileCrossPayload FindCrossPayload(List<ComputerFileCrossPayload> list, string targetExt, ComputerFileKind targetKind)
        {
            string norm = ComputerFileExtensions.NormalizeExtension(targetExt);
            ComputerFileCrossPayload kindMatch = null;
            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i];
                if (p == null) continue;
                string pExt = ComputerFileExtensions.NormalizeExtension(p.Extension);
                if (string.Equals(pExt, norm, StringComparison.OrdinalIgnoreCase))
                    return p;
                if (kindMatch == null && targetKind != ComputerFileKind.Corrupted && ComputerFileExtensions.ResolveKind(pExt) == targetKind)
                    kindMatch = p;
            }
            return kindMatch;
        }

        private static ComputerFileCrossPayload FindTextLikePayload(List<ComputerFileCrossPayload> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i];
                if (p == null) continue;
                var k = ComputerFileExtensions.ResolveKind(p.Extension);
                if (k == ComputerFileKind.Text || k == ComputerFileKind.Story)
                    return p;
            }
            return null;
        }

        private static ComputerFileKind GetEffectiveKind(ComputerFileRecord rec)
        {
            if (rec.IsCorrupted)
                return ComputerFileKind.Corrupted;
            var kind = ComputerFileExtensions.ResolveKind(rec.Extension);
            if (kind == ComputerFileKind.Image && string.IsNullOrEmpty(rec.ImageKey))
                return ComputerFileKind.Corrupted;
            if (kind == ComputerFileKind.Video && string.IsNullOrEmpty(rec.VideoKey))
                return ComputerFileKind.Corrupted;
            return kind;
        }

        private static ComputerFileEntry ToEntry(ComputerFileRecord rec)
        {
            string resolvedItemId = !string.IsNullOrEmpty(rec.ItemId) ? rec.ItemId : rec.MaterialId;
            return new ComputerFileEntry(
                rec.Id,
                rec.ParentId,
                rec.BaseName,
                rec.Extension,
                GetEffectiveKind(rec),
                rec.IsBuiltIn,
                rec.TextContent ?? string.Empty,
                rec.ImageKey ?? string.Empty,
                rec.Subtitle ?? string.Empty,
                rec.DesktopColumn,
                rec.DesktopRow,
                rec.PackRecipeId ?? string.Empty,
                rec.PackSummary ?? string.Empty,
                rec.MaterialId ?? string.Empty,
                rec.CompiledRuleId ?? string.Empty,
                rec.VideoKey ?? string.Empty,
                resolvedItemId);
        }

        // ==================== Persistence ====================

        public ComputerFileSystemSaveState CaptureState()
        {
            var folderCopy = new List<ComputerFolderRecord>(_userFolders.Count);
            for (int i = 0; i < _userFolders.Count; i++)
            {
                var f = _userFolders[i];
                folderCopy.Add(new ComputerFolderRecord
                {
                    Id = f.Id,
                    ParentId = f.ParentId,
                    Name = f.Name,
                    DesktopColumn = f.DesktopColumn,
                    DesktopRow = f.DesktopRow
                });
            }

            var fileCopy = new List<ComputerFileRecord>(_files.Count);
            for (int i = 0; i < _files.Count; i++)
                fileCopy.Add(CloneFileRecord(_files[i]));

            return new ComputerFileSystemSaveState
            {
                Folders = folderCopy,
                Files = fileCopy,
                PetConsumedDemoArchive = _petConsumedDemoArchive
            };
        }

        public void RestoreState(ComputerFileSystemSaveState state)
        {
            _clipboardFileId = null;
            _clipboardCut = false;
            _userFolders.Clear();
            _files.Clear();
            _petConsumedDemoArchive = state?.PetConsumedDemoArchive == true;

            var validFolderIds = new HashSet<string>(StringComparer.Ordinal) { RootId };
            for (int i = 0; i < BuiltInFolders.Length; i++)
                validFolderIds.Add(BuiltInFolders[i].Id);

            if (state?.Folders != null)
            {
                var pending = new List<ComputerFolderRecord>();
                var seen = new HashSet<string>(validFolderIds, StringComparer.Ordinal);
                for (int i = 0; i < state.Folders.Count; i++)
                {
                    var raw = state.Folders[i];
                    if (raw == null || string.IsNullOrWhiteSpace(raw.Id) || string.IsNullOrWhiteSpace(raw.Name))
                        continue;
                    string id = raw.Id.Trim();
                    if (!seen.Add(id))
                        continue;
                    pending.Add(new ComputerFolderRecord
                    {
                        Id = id,
                        ParentId = string.IsNullOrWhiteSpace(raw.ParentId) ? RootId : raw.ParentId.Trim(),
                        Name = raw.Name.Trim(),
                        DesktopColumn = raw.DesktopColumn,
                        DesktopRow = raw.DesktopRow
                    });
                }

                bool addedAny;
                do
                {
                    addedAny = false;
                    for (int i = pending.Count - 1; i >= 0; i--)
                    {
                        var candidate = pending[i];
                        if (validFolderIds.Contains(candidate.ParentId))
                        {
                            _userFolders.Add(candidate);
                            validFolderIds.Add(candidate.Id);
                            pending.RemoveAt(i);
                            addedAny = true;
                        }
                    }
                } while (addedAny);
            }

            // Restore files
            var seenFileIds = new HashSet<string>(StringComparer.Ordinal);
            if (state?.Files != null && state.Files.Count > 0)
            {
                for (int i = 0; i < state.Files.Count; i++)
                {
                    var raw = state.Files[i];
                    if (raw == null || string.IsNullOrWhiteSpace(raw.Id))
                        continue;
                    string id = raw.Id.Trim();
                    if (!seenFileIds.Add(id))
                        continue;

                    var copy = CloneFileRecord(raw);
                    copy.Id = id;
                    copy.ParentId = !string.IsNullOrWhiteSpace(copy.ParentId) && validFolderIds.Contains(copy.ParentId)
                        ? copy.ParentId
                        : RootId;
                    if (string.IsNullOrWhiteSpace(copy.BaseName))
                        copy.BaseName = "未命名";
                    copy.Extension = ComputerFileExtensions.NormalizeExtension(
                        string.IsNullOrWhiteSpace(copy.Extension) ? ComputerFileExtensions.Txt : copy.Extension);
                    MigrateLegacyItemIds(copy);
                    if (id == PetGuideFileId && copy.IsBuiltIn && !copy.IsCorrupted &&
                        copy.Extension == ComputerFileExtensions.Txt && copy.TextContent == LegacyPetGuideText)
                        copy.TextContent = PetGuideText;
                    _files.Add(copy);
                }
            }

            // Ensure all default built-in files exist (seamless upgrade for older saves!)
            EnsureDefaultFilesPresent(seenFileIds);

            // Normalize desktop grid positions across both desktop folders and desktop files
            NormalizeDesktopGridPositions();

            Changed?.Invoke();
        }

        private void SeedDefaultFiles()
        {
            _files.Clear();
            EnsureDefaultFilesPresent(new HashSet<string>(StringComparer.Ordinal));
        }

        private void EnsureDefaultFilesPresent(HashSet<string> existingIds)
        {
            var defaults = CreateDefaultFiles();
            for (int i = 0; i < defaults.Count; i++)
            {
                if (_petConsumedDemoArchive && defaults[i].Id == DemoPetArchiveId)
                    continue;
                if (existingIds.Add(defaults[i].Id))
                    _files.Add(defaults[i]);
            }
        }

        private static List<ComputerFileRecord> CreateDefaultFiles()
        {
            return new List<ComputerFileRecord>
            {
                new()
                {
                    Id = "startup_message",
                    ParentId = RootId,
                    BaseName = "开机留言",
                    Extension = ComputerFileExtensions.Txt,
                    IsBuiltIn = true,
                    TextContent = "桌面已经准备好了。\n\n以后，这里会住进一位新朋友。\n\n（小贴士：右键任意文件重命名并修改后缀名，例如 .txt / .story / .img，会改变文件的呈现方式哦！）"
                },
                new()
                {
                    Id = "note",
                    ParentId = DocumentsId,
                    BaseName = "便笺",
                    Extension = ComputerFileExtensions.Txt,
                    IsBuiltIn = true,
                    ItemId = "txt_note_builtin",
                    TextContent = "给桌上的小家伙留个位置。\n\n试试把这份便笺重命名成「便笺.story」看看会发生什么？"
                },
                new()
                {
                    Id = "vivian_poster",
                    ParentId = DocumentsId,
                    BaseName = "薇薇安纪念照",
                    Extension = ComputerFileExtensions.Img,
                    IsBuiltIn = true,
                    ImageKey = ImageKeyVivianCombat,
                    Subtitle = "薇薇安的桌面留念照（试试改后缀成 .txt，看看照片背面写了什么？）",
                    CrossPayloads = new List<ComputerFileCrossPayload>
                    {
                        new()
                        {
                            Extension = ComputerFileExtensions.Txt,
                            TextContent = "【照片背面的手写字】\n\n“如果有一天你在文件夹里迷路了，点顶部路径栏就能立刻回到上一级。还有——下载文件夹里那个损坏的文件，或许换个后缀就能修好呢。”\n—— 薇薇安"
                        },
                        new()
                        {
                            Extension = ComputerFileExtensions.Story,
                            ImageKey = ImageKeyVivianCombat,
                            TextContent = "午后的阳光洒在虚拟桌面的边缘，薇薇安收起阳伞，微笑着把这张纪念照夹进了「文档」里。"
                        }
                    }
                },
                new()
                {
                    Id = PetGuideFileId,
                    ParentId = DownloadsId,
                    BaseName = "桌宠说明",
                    Extension = ComputerFileExtensions.Txt,
                    IsBuiltIn = true,
                    TextContent = PetGuideText
                },
                new()
                {
                    Id = "pet_rhythm_action",
                    ParentId = DownloadsId,
                    BaseName = "动作练习",
                    Extension = ComputerFileExtensions.Act,
                    IsBuiltIn = true,
                    ItemId = "act_vivian_happy",
                    Subtitle = "记录了薇薇安数拍子的动作，可单独打包为节拍练习。"
                },
                new()
                {
                    Id = "broadband_setup",
                    ParentId = RootId,
                    BaseName = "宽带开通单",
                    Extension = ComputerFileExtensions.Txt,
                    IsBuiltIn = true,
                    TextContent = $"初始宽带密码：{DesktopNetworkService.InitialPassword}\n\n请点击任务栏右下角的「宽带」连接。"
                },
                new()
                {
                    Id = "mystery_attachment",
                    ParentId = DownloadsId,
                    BaseName = "神秘附件",
                    Extension = ComputerFileExtensions.Err,
                    IsBuiltIn = true,
                    IsCorrupted = true,
                    CrossPayloads = new List<ComputerFileCrossPayload>
                    {
                        new()
                        {
                            Extension = ComputerFileExtensions.Img,
                            ImageKey = ImageKeyVivianSwimsuit,
                            Subtitle = "已通过修改后缀恢复隐藏图像：薇薇安 · 海岸虹影（泳装档案）"
                        },
                        new()
                        {
                            Extension = ComputerFileExtensions.Txt,
                            TextContent = "【解码成功 · 文本模式】\n\n这是一份被伪装成 .err 的隐藏档案！\n如果你把它改成 .img，可以看到里面的隐藏照片；\n改成 .story，则会以故事卡片呈现。"
                        },
                        new()
                        {
                            Extension = ComputerFileExtensions.Story,
                            ImageKey = ImageKeyVivianSwimsuit,
                            TextContent = "海风轻轻拂过海岸线。你成功修复了这份看似损坏的神秘附件——原来里面藏着薇薇安在海边留下的夏日回忆。"
                        }
                    }
                },
                new()
                {
                    Id = "gallery_evening_photo",
                    ParentId = DocumentsId,
                    BaseName = "夜色街景",
                    Extension = ComputerFileExtensions.Img,
                    IsBuiltIn = true,
                    ImageKey = ImageKeyGalleryEvening,
                    Subtitle = "雨后霓虹小巷摄影（用于测试同目录多图导航与缩略图切换）"
                },
                new()
                {
                    Id = "gallery_fuji_photo",
                    ParentId = DownloadsId,
                    BaseName = "富士山远景",
                    Extension = ComputerFileExtensions.Img,
                    IsBuiltIn = true,
                    ImageKey = ImageKeyGalleryFuji,
                    Subtitle = "清晨雪山风光（位于「下载」目录，可测试跨目录切换）"
                },
                new()
                {
                    Id = "demo_video_clip",
                    ParentId = DownloadsId,
                    BaseName = "示例录像",
                    Extension = ComputerFileExtensions.Mp4,
                    IsBuiltIn = true,
                    VideoKey = VideoKeyDemoClip,
                    ImageKey = ImageKeyVivianLogo,
                    Subtitle = "桌面媒体库示例视频片段（支持播放/暂停、进度拖拽、循环与音量调节）"
                },
                new()
                {
                    Id = "demo_video_night",
                    ParentId = DownloadsId,
                    BaseName = "街头夜景片段",
                    Extension = ComputerFileExtensions.Mp4,
                    IsBuiltIn = true,
                    VideoKey = VideoKeyDemoNight,
                    ImageKey = ImageKeyGalleryEvening,
                    Subtitle = "雨夜街景测试录像（位于「下载」目录）"
                },
                new()
                {
                    Id = "demo_video_fuji",
                    ParentId = DocumentsId,
                    BaseName = "雪山延时摄影",
                    Extension = ComputerFileExtensions.Mp4,
                    IsBuiltIn = true,
                    VideoKey = VideoKeyDemoFuji,
                    ImageKey = ImageKeyGalleryFuji,
                    Subtitle = "雪山风景测试录像（位于「文档」目录，可测试「指定文件夹」筛选）"
                },
                // ==================== Desktop WWCraft Demo Files ====================
                PetSampleArchive("rhythm", "节拍练习", "学会摇摆、跳一下和挥手。", "zip_rhythm"),
                PetSampleArchive("speech", "招呼记录", "学会说第一句话。", "zip_first_words"),
                PetSampleArchive("pixel", "像素萌芽", "解锁像素人形。", "zip_pixel_person"),
                PetSampleArchive("skills", "桌面工具箱", "学会做小游戏和改造桌面。", "zip_skills"),
                new()
                {
                    Id = "demo_desktop_fbx",
                    ParentId = DownloadsId,
                    BaseName = "薇薇安模型",
                    Extension = ComputerFileExtensions.Fbx,
                    IsBuiltIn = false,
                    ItemId = "fbx_vivian_base",
                    Subtitle = "薇薇安 3D 基础模型素材 (.fbx)"
                },
                new()
                {
                    Id = "demo_desktop_plain_txt",
                    ParentId = DownloadsId,
                    BaseName = "普通代码草稿",
                    Extension = ComputerFileExtensions.Txt,
                    IsBuiltIn = false,
                    TextContent = "// 删掉本提示行，只保留下方两行代码后按 Ctrl+S 保存，即可变为发光驱动脚本。\nvivian.unlock(\"gift_pack\");\nreturn true;"
                },
                new()
                {
                    Id = "demo_desktop_glow_txt",
                    ParentId = DownloadsId,
                    BaseName = "发光驱动脚本",
                    Extension = ComputerFileExtensions.Txt,
                    IsBuiltIn = false,
                    ItemId = "txt_code_glow_driver",
                    CompiledRuleId = "txt_code_glow_driver",
                    TextContent = "vivian.unlock(\"gift_pack\");\nreturn true;"
                }
            };
        }

        private static ComputerFileRecord PetSampleArchive(string id, string name, string summary, string itemId = null) => new()
        {
            Id = "pet_sample_" + id,
            ParentId = DownloadsId,
            BaseName = name,
            Extension = ComputerFileExtensions.Zip,
            IsBuiltIn = true,
            ItemId = itemId,
            PackSummary = summary,
            Subtitle = "桌宠投喂样例"
        };

        private static void MigrateLegacyItemIds(ComputerFileRecord record)
        {
            if (record == null || !string.IsNullOrWhiteSpace(record.ItemId))
                return;

            if (!string.IsNullOrWhiteSpace(record.MaterialId))
            {
                record.ItemId = record.MaterialId.Trim();
                return;
            }

            if (!string.IsNullOrWhiteSpace(record.CompiledRuleId))
            {
                record.ItemId = record.CompiledRuleId.Trim();
                return;
            }

            if (!string.IsNullOrWhiteSpace(record.PackRecipeId))
            {
                record.ItemId = record.PackRecipeId.Trim() switch
                {
                    "pet_demo_skills" => "zip_skills",
                    "pet_demo_rhythm" => "zip_rhythm",
                    "pet_demo_speech" => "zip_first_words",
                    "pet_demo_pixel" => "zip_pixel_person",
                    "pack_fbx_glow_demo" => "zip_vivian_driver",
                    "pet_pack_number_game" => "zip_number_game",
                    "pet_pack_night_wallpaper" => "zip_night_wallpaper",
                    "pet_pack_summer_outfit" => "zip_summer_outfit",
                    _ => record.ItemId
                };
            }
        }

        private void NormalizeDesktopGridPositions()
        {
            var usedCells = new HashSet<(int, int)>();
            for (int r = 0; r < BuiltInDesktopIconCount; r++)
                usedCells.Add((0, r));

            for (int i = 0; i < _userFolders.Count; i++)
            {
                var f = _userFolders[i];
                if (!string.Equals(f.ParentId, DesktopId, StringComparison.Ordinal))
                {
                    f.DesktopColumn = -1;
                    f.DesktopRow = -1;
                    continue;
                }

                if (f.DesktopColumn >= 0 && f.DesktopRow >= 0 && usedCells.Add((f.DesktopColumn, f.DesktopRow)))
                    continue;

                var (col, row) = FindFirstFreeCell(usedCells, 12, 7);
                f.DesktopColumn = col;
                f.DesktopRow = row;
                usedCells.Add((col, row));
            }

            for (int i = 0; i < _files.Count; i++)
            {
                var f = _files[i];
                if (!string.Equals(f.ParentId, DesktopId, StringComparison.Ordinal))
                {
                    f.DesktopColumn = -1;
                    f.DesktopRow = -1;
                    continue;
                }

                if (f.DesktopColumn >= 0 && f.DesktopRow >= 0 && usedCells.Add((f.DesktopColumn, f.DesktopRow)))
                    continue;

                var (col, row) = FindFirstFreeCell(usedCells, 12, 7);
                f.DesktopColumn = col;
                f.DesktopRow = row;
                usedCells.Add((col, row));
            }
        }

        private static ComputerFileRecord CloneFileRecord(ComputerFileRecord src)
        {
            var cross = new List<ComputerFileCrossPayload>();
            if (src.CrossPayloads != null)
            {
                for (int i = 0; i < src.CrossPayloads.Count; i++)
                {
                    var p = src.CrossPayloads[i];
                    if (p == null) continue;
                    cross.Add(new ComputerFileCrossPayload
                    {
                        Extension = p.Extension,
                        TextContent = p.TextContent,
                        ImageKey = p.ImageKey,
                        VideoKey = p.VideoKey,
                        Subtitle = p.Subtitle
                    });
                }
            }

            return new ComputerFileRecord
            {
                Id = src.Id,
                ParentId = src.ParentId,
                BaseName = src.BaseName,
                Extension = src.Extension,
                IsBuiltIn = src.IsBuiltIn,
                IsCorrupted = src.IsCorrupted,
                TextContent = src.TextContent,
                ImageKey = src.ImageKey,
                VideoKey = src.VideoKey,
                Subtitle = src.Subtitle,
                PackRecipeId = src.PackRecipeId,
                PackSummary = src.PackSummary,
                ItemId = src.ItemId,
                MaterialId = src.MaterialId,
                CompiledRuleId = src.CompiledRuleId,
                DesktopColumn = src.DesktopColumn,
                DesktopRow = src.DesktopRow,
                CrossPayloads = cross
            };
        }

        private ComputerFolderRecord FindUserFolderRecord(string folderId)
        {
            for (int i = 0; i < _userFolders.Count; i++)
            {
                if (string.Equals(_userFolders[i].Id, folderId, StringComparison.Ordinal))
                    return _userFolders[i];
            }
            return null;
        }

        private ComputerFileRecord FindFileRecord(string fileId)
        {
            for (int i = 0; i < _files.Count; i++)
            {
                if (string.Equals(_files[i].Id, fileId, StringComparison.Ordinal))
                    return _files[i];
            }
            return null;
        }

        private HashSet<(int, int)> CollectOccupiedDesktopCells(string excludeId)
        {
            var occupied = new HashSet<(int, int)>();
            for (int r = 0; r < BuiltInDesktopIconCount; r++)
                occupied.Add((0, r));

            for (int i = 0; i < _userFolders.Count; i++)
            {
                var f = _userFolders[i];
                if (!string.Equals(f.ParentId, DesktopId, StringComparison.Ordinal))
                    continue;
                if (!string.IsNullOrEmpty(excludeId) && string.Equals(f.Id, excludeId, StringComparison.Ordinal))
                    continue;
                if (f.DesktopColumn >= 0 && f.DesktopRow >= 0)
                    occupied.Add((f.DesktopColumn, f.DesktopRow));
            }

            for (int i = 0; i < _files.Count; i++)
            {
                var f = _files[i];
                if (!string.Equals(f.ParentId, DesktopId, StringComparison.Ordinal))
                    continue;
                if (!string.IsNullOrEmpty(excludeId) && string.Equals(f.Id, excludeId, StringComparison.Ordinal))
                    continue;
                if (f.DesktopColumn >= 0 && f.DesktopRow >= 0)
                    occupied.Add((f.DesktopColumn, f.DesktopRow));
            }

            return occupied;
        }

        private static (int col, int row) FindFirstFreeCell(HashSet<(int, int)> occupied, int maxCols, int maxRows)
        {
            for (int c = 1; c < maxCols; c++)
            {
                for (int r = 0; r < maxRows; r++)
                {
                    if (!occupied.Contains((c, r)))
                        return (c, r);
                }
            }
            return (1, 0);
        }

        private string MakeUniqueFolderName(string parentId, string desiredName, string excludeFolderId)
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < BuiltInFolders.Length; i++)
            {
                if (string.Equals(BuiltInFolders[i].ParentId, parentId, StringComparison.Ordinal))
                    used.Add(BuiltInFolders[i].Name);
            }
            for (int i = 0; i < _userFolders.Count; i++)
            {
                var f = _userFolders[i];
                if (string.Equals(f.ParentId, parentId, StringComparison.Ordinal) &&
                    !string.Equals(f.Id, excludeFolderId, StringComparison.Ordinal))
                    used.Add(f.Name);
            }

            if (!used.Contains(desiredName))
                return desiredName;

            for (int suffix = 2; suffix < 1000; suffix++)
            {
                string candidate = $"{desiredName} ({suffix})";
                if (!used.Contains(candidate))
                    return candidate;
            }

            return $"{desiredName}_{Guid.NewGuid().ToString("N").Substring(0, 4)}";
        }

        private string MakeUniqueFileBaseName(string parentId, string desiredBaseName, string extension, string excludeFileId)
        {
            string normExt = ComputerFileExtensions.NormalizeExtension(extension);
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _files.Count; i++)
            {
                var f = _files[i];
                if (string.Equals(f.ParentId, parentId, StringComparison.Ordinal) &&
                    string.Equals(f.Extension, normExt, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(f.Id, excludeFileId, StringComparison.Ordinal))
                {
                    used.Add(f.BaseName);
                }
            }

            if (!used.Contains(desiredBaseName))
                return desiredBaseName;

            for (int suffix = 2; suffix < 1000; suffix++)
            {
                string candidate = $"{desiredBaseName} ({suffix})";
                if (!used.Contains(candidate))
                    return candidate;
            }

            return $"{desiredBaseName}_{Guid.NewGuid().ToString("N").Substring(0, 4)}";
        }
    }
}
