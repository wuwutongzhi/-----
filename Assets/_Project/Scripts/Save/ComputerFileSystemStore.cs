using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using WWSave;

namespace DesktopGame
{
    public enum ComputerFileKind
    {
        Text = 0,
        Story = 1,
        Image = 2,
        Corrupted = 3
    }

    public static class ComputerFileExtensions
    {
        public const string Txt = ".txt";
        public const string Story = ".story";
        public const string Md = ".md";
        public const string Img = ".img";
        public const string Png = ".png";
        public const string Err = ".err";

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
                Img or Png => ComputerFileKind.Image,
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
        public string Subtitle;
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
        public readonly string Subtitle;
        public readonly int DesktopColumn;
        public readonly int DesktopRow;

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
            int desktopRow = -1)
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
            Subtitle = subtitle;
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
        public const int BuiltInDesktopIconCount = 5;

        public const string ImageKeyVivianSwimsuit = "vivian_swimsuit";
        public const string ImageKeyVivianCombat = "vivian_combat";
        public const string ImageKeyVivianLogo = "vivian_logo";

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

            string baseName = string.IsNullOrWhiteSpace(desiredName) ? "新建文件夹" : desiredName.Trim();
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
            string baseName = string.IsNullOrWhiteSpace(desiredName) ? "新建文件夹" : desiredName.Trim();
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

        public async UniTask<bool> RenameFolderAsync(string folderId, string newName)
        {
            string trimmed = newName?.Trim();
            if (string.IsNullOrEmpty(folderId) || string.IsNullOrEmpty(trimmed))
                return false;

            var target = FindUserFolderRecord(folderId);
            if (target == null)
                return false;

            string uniqueName = MakeUniqueFolderName(target.ParentId, trimmed, excludeFolderId: target.Id);
            if (string.Equals(target.Name, uniqueName, StringComparison.Ordinal))
                return true;

            target.Name = uniqueName;
            Changed?.Invoke();
            return await _saveManager.CommitChangeAsync("rename folder");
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

        public async UniTask<ComputerFileRecord> CreateTextFileAsync(string parentId, string desiredBaseName = null, string initialText = "")
        {
            string parent = FolderExists(parentId) ? parentId : RootId;
            if (parent == DesktopId)
                return await CreateTextFileOnDesktopAsync(1, 0, 12, 7, desiredBaseName, initialText);

            string baseName = string.IsNullOrWhiteSpace(desiredBaseName) ? "新建文本文档" : desiredBaseName.Trim();
            string uniqueBase = MakeUniqueFileBaseName(parent, baseName, ComputerFileExtensions.Txt, excludeFileId: null);

            var record = new ComputerFileRecord
            {
                Id = Guid.NewGuid().ToString("N"),
                ParentId = parent,
                BaseName = uniqueBase,
                Extension = ComputerFileExtensions.Txt,
                IsBuiltIn = false,
                IsCorrupted = false,
                TextContent = initialText ?? string.Empty,
                DesktopColumn = -1,
                DesktopRow = -1
            };
            _files.Add(record);
            Changed?.Invoke();
            await _saveManager.CommitChangeAsync("create text file");
            return record;
        }

        public async UniTask<ComputerFileRecord> CreateTextFileOnDesktopAsync(
            int desiredCol,
            int desiredRow,
            int maxCols,
            int maxRows,
            string desiredBaseName = null,
            string initialText = "")
        {
            string baseName = string.IsNullOrWhiteSpace(desiredBaseName) ? "新建文本文档" : desiredBaseName.Trim();
            string uniqueBase = MakeUniqueFileBaseName(DesktopId, baseName, ComputerFileExtensions.Txt, excludeFileId: null);
            var (col, row) = FindNearestFreeDesktopCell(desiredCol, desiredRow, maxCols, maxRows);

            var record = new ComputerFileRecord
            {
                Id = Guid.NewGuid().ToString("N"),
                ParentId = DesktopId,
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
            await _saveManager.CommitChangeAsync("create desktop text file");
            return record;
        }

        /// <summary>
        /// Renames a file and applies DesktopExplorer-style extension morphing:
        /// 1) Losslessly archives the current non-corrupted payload into CrossPayloads.
        /// 2) Restores any matching cross-type payload for the target extension/kind.
        /// 3) Auto-converts between .txt and .story/.md while carrying text content.
        /// 4) Falls back to Corrupted presentation for unsupported or missing-data extensions (fully recoverable on rename back).
        /// </summary>
        public async UniTask<bool> RenameFileAsync(string fileId, string newFullName)
        {
            var record = FindFileRecord(fileId);
            if (record == null || string.IsNullOrWhiteSpace(newFullName))
                return false;

            ComputerFileExtensions.SplitFileName(newFullName, record.Extension, out string newBase, out string newExt);
            string uniqueBase = MakeUniqueFileBaseName(record.ParentId, newBase, newExt, excludeFileId: record.Id);

            bool nameChanged = !string.Equals(record.BaseName, uniqueBase, StringComparison.Ordinal);
            bool extChanged = !string.Equals(record.Extension, newExt, StringComparison.OrdinalIgnoreCase);
            if (!nameChanged && !extChanged)
                return true;

            if (extChanged)
                ApplyExtensionConversion(record, newExt);

            record.BaseName = uniqueBase;
            record.Extension = newExt;
            Changed?.Invoke();
            return await _saveManager.CommitChangeAsync("rename file");
        }

        public async UniTask<bool> UpdateFileTextAsync(string fileId, string newText)
        {
            var record = FindFileRecord(fileId);
            if (record == null)
                return false;

            string safeText = newText ?? string.Empty;
            if (string.Equals(record.TextContent ?? string.Empty, safeText, StringComparison.Ordinal))
                return true;

            record.TextContent = safeText;
            Changed?.Invoke();
            return await _saveManager.CommitChangeAsync("edit file text");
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
                    Subtitle = record.Subtitle
                });
            }

            // 2) Try exact extension match in CrossPayloads, then same-kind match
            ComputerFileCrossPayload matched = FindCrossPayload(record.CrossPayloads, targetExt, targetKind);
            if (matched != null)
            {
                record.TextContent = matched.TextContent;
                record.ImageKey = matched.ImageKey;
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
            return kind;
        }

        private static ComputerFileEntry ToEntry(ComputerFileRecord rec)
        {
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
                rec.DesktopRow);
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
                Files = fileCopy
            };
        }

        public void RestoreState(ComputerFileSystemSaveState state)
        {
            _userFolders.Clear();
            _files.Clear();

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
                    Id = "pet_readme",
                    ParentId = DownloadsId,
                    BaseName = "桌宠说明",
                    Extension = ComputerFileExtensions.Txt,
                    IsBuiltIn = true,
                    TextContent = "双击桌面上的「桌宠」图标即可召唤薇薇安。\n右键桌宠可打开轮盘菜单切换动作、服装与设置。"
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
                }
            };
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
                Subtitle = src.Subtitle,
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
