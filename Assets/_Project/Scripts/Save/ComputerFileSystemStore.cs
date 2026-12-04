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
        private readonly ComputerFolderOperations _folderOperations;
        private readonly ComputerFileOperations _fileOperations;
        private readonly DesktopClipboard _clipboard;
        private readonly ComputerArchiveTransactionCoordinator _archives;
        private ComputerFileRecord _pendingCreation;
        private bool _deferredChange;

        public string SaveId => "computer_fs";
        public int DataVersion => 1;
        public IReadOnlyList<ComputerFolderRecord> UserFolders => _userFolders;
        public IReadOnlyList<ComputerFileRecord> AllFiles => _files;
        internal IReadOnlyList<ComputerFileRecord> FilesIncludingPendingCreation =>
            _pendingCreation == null ? _files : new List<ComputerFileRecord>(_files) { _pendingCreation };

        public event Action Changed;

        public ComputerFileSystemStore(GameSaveManager saveManager)
        {
            _saveManager = saveManager;
            _folderOperations = new ComputerFolderOperations(this, BuiltInFolders, _userFolders, _files);
            _fileOperations = new ComputerFileOperations(this, _files);
            _clipboard = new DesktopClipboard(this, _fileOperations);
            _archives = new ComputerArchiveTransactionCoordinator(this, _fileOperations, _files);
            ComputerFileSystemSnapshotMapper.SeedDefaultFiles(_files);
            _registration = _saveManager?.Register(this);
        }

        public void Dispose() => _registration?.Dispose();

        public bool FolderExists(string folderId) =>
            !string.IsNullOrEmpty(folderId) && TryGetFolder(folderId, out _);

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
                entry = ComputerFileOperations.ToEntry(rec);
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
                var entry = ComputerFileOperations.ToEntry(rec);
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
                    result.Add(ComputerFileOperations.ToEntry(f));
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
            DesktopGridAllocator.FindNearestFreeCell(_userFolders, FilesIncludingPendingCreation,
                desiredCol, desiredRow, maxCols, maxRows, excludeId);

        public UniTask<ComputerFolderRecord> CreateFolderAsync(string parentId, string desiredName = null) =>
            _folderOperations.CreateFolderAsync(parentId, desiredName);

        public UniTask<ComputerFolderRecord> CreateFolderOnDesktopAsync(
            int desiredCol,
            int desiredRow,
            int maxCols,
            int maxRows,
            string desiredName = null) =>
            _folderOperations.CreateFolderOnDesktopAsync(desiredCol, desiredRow, maxCols, maxRows, desiredName);

        public UniTask<bool> MoveFolderAsync(
            string folderId,
            string targetParentId,
            int desiredCol = -1,
            int desiredRow = -1,
            int maxCols = 12,
            int maxRows = 7) =>
            _folderOperations.MoveFolderAsync(folderId, targetParentId, desiredCol, desiredRow, maxCols, maxRows);

        public UniTask<ComputerRenameResult> RenameFolderAsync(string folderId, string newName) =>
            _folderOperations.RenameFolderAsync(folderId, newName);

        public async UniTask<bool> DeleteFolderAsync(string folderId)
        {
            if (string.IsNullOrEmpty(folderId) || folderId == RootId || !TryRemoveUserFolderTree(folderId))
                return false;

            return await CommitAsync("delete folder");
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

            return await CommitAsync("clear user files and folders");
        }

        public UniTask<ComputerFileRecord> CreateTextFileAsync(string parentId, string desiredBaseName = null, string initialText = "") =>
            _fileOperations.CreateTextFileAsync(parentId, desiredBaseName, initialText);

        public UniTask<ComputerFileRecord> CreateTextFileOnDesktopAsync(
            int desiredCol,
            int desiredRow,
            int maxCols,
            int maxRows,
            string desiredBaseName = null,
            string initialText = "") =>
            _fileOperations.CreateTextFileOnDesktopAsync(desiredCol, desiredRow, maxCols, maxRows, desiredBaseName, initialText);

        public UniTask<ComputerFileRecord> ClaimWebTextFileAsync(
            string fileId, string destination, string fileName, string contents) =>
            _fileOperations.ClaimWebTextFileAsync(fileId, destination, fileName, contents);

        internal bool TryAddWebDownload(string id, string baseName, string extension, string text,
            string imageKey, string videoKey, string materialId, string packRecipeId, string packSummary,
            string itemId = null) =>
            _fileOperations.TryAddWebDownload(id, baseName, extension, text, imageKey, videoKey,
                materialId, packRecipeId, packSummary, itemId);

        public UniTask<ComputerFileRecord> CreateArchiveAsync(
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
            string itemId = null) =>
            _archives.CreateArchiveAsync(parentId, desiredBaseName, packRecipeId, packSummary, subtitle,
                desiredCol, desiredRow, maxCols, maxRows, consumeUserFolderId, itemId, consumeUserFolderId, null);

        internal UniTask<ComputerFileRecord> CreateArchiveAsync(
            string parentId, string desiredBaseName, string packRecipeId, string packSummary, string subtitle,
            int desiredCol, int desiredRow, int maxCols, int maxRows, string consumeUserFolderId, string itemId,
            string sourceFolderId, IReadOnlyList<string> consumeFileIds) =>
            _archives.CreateArchiveAsync(parentId, desiredBaseName, packRecipeId, packSummary, subtitle,
                desiredCol, desiredRow, maxCols, maxRows, consumeUserFolderId, itemId, sourceFolderId, consumeFileIds);

        /// <summary>
        /// Renames a file and applies DesktopExplorer-style extension morphing via ComputerFileMorpher.
        /// </summary>
        public UniTask<ComputerRenameResult> RenameFileAsync(string fileId, string newFullName) =>
            _fileOperations.RenameFileAsync(fileId, newFullName);

        public UniTask<ComputerFileRecord> CreateImageFileAsync(
            string parentId,
            string desiredBaseName,
            string imageKey,
            string subtitle = "",
            string extension = ComputerFileExtensions.Png) =>
            _fileOperations.CreateImageFileAsync(parentId, desiredBaseName, imageKey, subtitle, extension);

        public UniTask<ComputerFileRecord> CreateMaterialFileAsync(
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
            int maxRows = 7) =>
            _fileOperations.CreateMaterialFileAsync(parentId, desiredBaseName, extension, materialId, subtitle,
                imageKey, textContent, desiredCol, desiredRow, maxCols, maxRows);

        public UniTask<bool> UpdateFileTextAsync(
            string fileId,
            string newText,
            bool applyCompilationResult = false,
            string compiledMaterialId = "",
            string compiledRuleId = "") =>
            _fileOperations.UpdateFileTextAsync(fileId, newText, applyCompilationResult, compiledMaterialId, compiledRuleId);

        internal void SetFileClipboard(string fileId, bool cut) =>
            _clipboard.SetFileClipboard(fileId, cut);

        internal bool CanPasteFile(string targetFolderId) => _clipboard.CanPasteFile(targetFolderId);

        internal UniTask<ComputerFilePasteResult> PasteFileAsync(string targetFolderId) =>
            _clipboard.PasteFileAsync(targetFolderId);

        public UniTask<bool> MoveFileAsync(
            string fileId,
            string targetParentId,
            int desiredCol = -1,
            int desiredRow = -1,
            int maxCols = 12,
            int maxRows = 7) =>
            _fileOperations.MoveFileAsync(fileId, targetParentId, desiredCol, desiredRow, maxCols, maxRows);

        public UniTask<bool> DeleteFileAsync(string fileId) =>
            _fileOperations.DeleteFileAsync(fileId);

        internal (ComputerFileRecord Record, int Index) TakeArchiveForPet(string fileId) =>
            _archives.TakeArchiveForPet(fileId);

        internal void FinishPetArchiveConsumption(ComputerFileRecord record, int index, bool committed) =>
            _archives.FinishPetArchiveConsumption(record, index, committed);

        public ComputerFileSystemSaveState CaptureState() =>
            ComputerFileSystemSnapshotMapper.Capture(_userFolders, FilesIncludingPendingCreation, _archives.PetConsumedDemoArchive);

        public void RestoreState(ComputerFileSystemSaveState state)
        {
            _clipboard.Clear();
            _archives.PetConsumedDemoArchive = state?.PetConsumedDemoArchive == true;
            ComputerFileSystemSnapshotMapper.Restore(state, BuiltInFolders, _userFolders, _files, _archives.PetConsumedDemoArchive);
            NotifyChanged();
        }

        internal void NotifyChanged()
        {
            if (_pendingCreation != null)
                _deferredChange = true;
            else
                Changed?.Invoke();
        }

        // The queue owns this record until the write succeeds. Public reads only use _files.
        internal void StageFileCreation(ComputerFileRecord record) => _pendingCreation = record;

        internal bool IsPendingFileId(string fileId) => _pendingCreation != null && _pendingCreation.Id == fileId;

        internal UniTask<bool> CommitAsync(string reason)
        {
            NotifyChanged();
            return _saveManager?.CommitChangeAsync(reason) ?? UniTask.FromResult(true);
        }

        internal UniTask<bool> CommitFileCreationAsync(string reason, Func<bool> tryApply, Action rollback = null)
        {
            void PublishCreation()
            {
                _files.Add(_pendingCreation);
                _pendingCreation = null;
                _deferredChange = false;
                NotifyChanged();
            }

            void Rollback()
            {
                _pendingCreation = null;
                rollback?.Invoke();
                // An independent edit may have requested a refresh while the capture was being saved.
                if (_deferredChange)
                {
                    _deferredChange = false;
                    NotifyChanged();
                }
            }

            if (_saveManager != null)
                return _saveManager.CommitChangeAsync(reason, tryApply, Rollback, PublishCreation);

            bool committed = tryApply();
            if (committed)
                PublishCreation();
            return UniTask.FromResult(committed);
        }

        internal bool TryRemoveUserFolderTree(string folderId, List<Action> undo = null) =>
            _folderOperations.TryRemoveUserFolderTree(folderId, undo);

        internal static bool IsValidRename(string name)
        {
            if (string.IsNullOrEmpty(name) || name.EndsWith(".", StringComparison.Ordinal))
                return false;

            const string invalidCharacters = "\\/:*?\"<>|";
            foreach (char character in name)
                if (char.IsControl(character) || invalidCharacters.IndexOf(character) >= 0)
                    return false;

            return true;
        }

        internal ComputerFolderRecord FindUserFolderRecord(string folderId)
        {
            for (int i = 0; i < _userFolders.Count; i++)
            {
                if (string.Equals(_userFolders[i].Id, folderId, StringComparison.Ordinal))
                    return _userFolders[i];
            }
            return null;
        }

        internal ComputerFileRecord FindFileRecord(string fileId)
        {
            for (int i = 0; i < _files.Count; i++)
            {
                if (string.Equals(_files[i].Id, fileId, StringComparison.Ordinal))
                    return _files[i];
            }
            return null;
        }
    }
}
