using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using WWSave;

namespace DesktopGame
{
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
        internal const string PetGuideFileId = ComputerDefaultFilesCatalog.PetGuideFileId;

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
            string excludeId = null) =>
            DesktopGridAllocator.FindNearestFreeCell(_userFolders, _files, desiredCol, desiredRow, maxCols, maxRows, excludeId);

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
            if (string.IsNullOrEmpty(folderId) || folderId == RootId || FindUserFolderRecord(folderId) == null)
                return false;

            RemoveUserFolderTreeInMemory(folderId);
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
        }

        /// <summary>
        /// Renames a file and applies DesktopExplorer-style extension morphing via ComputerFileMorpher.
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
                ComputerFileMorpher.ApplyExtensionConversion(record, newExt);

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
            if (record == null || record.IsBuiltIn || ComputerFileMorpher.GetEffectiveKind(record) != ComputerFileKind.Archive)
                return (null, -1);

            int index = _files.IndexOf(record);
            _files.RemoveAt(index);
            if (record.Id == ComputerDefaultFilesCatalog.DemoPetArchiveId)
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
                if (record.Id == ComputerDefaultFilesCatalog.DemoPetArchiveId)
                    _petConsumedDemoArchive = false;
                _files.Insert(Math.Min(index, _files.Count), record);
            }
        }

        private static ComputerFileEntry ToEntry(ComputerFileRecord rec)
        {
            string resolvedItemId = !string.IsNullOrEmpty(rec.ItemId) ? rec.ItemId : rec.MaterialId;
            return new ComputerFileEntry(
                rec.Id,
                rec.ParentId,
                rec.BaseName,
                rec.Extension,
                ComputerFileMorpher.GetEffectiveKind(rec),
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
                    ComputerDefaultFilesCatalog.MigrateLegacyRecord(copy);
                    _files.Add(copy);
                }
            }

            // Ensure all default built-in files exist (seamless upgrade for older saves)
            EnsureDefaultFilesPresent(seenFileIds);

            // Normalize desktop grid positions across both desktop folders and desktop files
            DesktopGridAllocator.NormalizePositions(_userFolders, _files);

            Changed?.Invoke();
        }

        private void SeedDefaultFiles()
        {
            _files.Clear();
            EnsureDefaultFilesPresent(new HashSet<string>(StringComparer.Ordinal));
        }

        private void EnsureDefaultFilesPresent(HashSet<string> existingIds)
        {
            var defaults = ComputerDefaultFilesCatalog.CreateDefaultFiles();
            for (int i = 0; i < defaults.Count; i++)
            {
                if (_petConsumedDemoArchive && defaults[i].Id == ComputerDefaultFilesCatalog.DemoPetArchiveId)
                    continue;
                if (existingIds.Add(defaults[i].Id))
                    _files.Add(defaults[i]);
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
