using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using static DesktopGame.ComputerFileSystemStore;

namespace DesktopGame
{
    internal sealed class ComputerFileOperations
    {
        private readonly ComputerFileSystemStore _store;
        private readonly List<ComputerFileRecord> _files;
        private readonly Dictionary<string, UniTaskCompletionSource<ComputerFileRecord>> _pendingClaims = new(StringComparer.Ordinal);

        internal ComputerFileOperations(ComputerFileSystemStore store, List<ComputerFileRecord> files)
        {
            _store = store;
            _files = files;
        }

        internal UniTask<ComputerFileRecord> CreateTextFileAsync(string parentId, string desiredBaseName, string initialText)
        {
            string parent = _store.FolderExists(parentId) ? parentId : RootId;
            if (parent == DesktopId)
                return CreateTextFileOnDesktopAsync(1, 0, 12, 7, desiredBaseName, initialText);
            return StoreTextFileAsync(parent, -1, -1, desiredBaseName, initialText);
        }

        internal UniTask<ComputerFileRecord> CreateTextFileOnDesktopAsync(
            int desiredCol,
            int desiredRow,
            int maxCols,
            int maxRows,
            string desiredBaseName,
            string initialText)
        {
            var (col, row) = _store.FindNearestFreeDesktopCell(desiredCol, desiredRow, maxCols, maxRows);
            return StoreTextFileAsync(DesktopId, col, row, desiredBaseName, initialText);
        }

        internal UniTask<ComputerFileRecord> ClaimWebTextFileAsync(
            string fileId, string destination, string fileName, string contents)
        {
            if (string.IsNullOrWhiteSpace(fileId))
                throw new ArgumentException("A download file ID is required.", nameof(fileId));

            if (_pendingClaims.TryGetValue(fileId, out var pending))
                return pending.Task;

            var existing = _store.FindFileRecord(fileId);
            if (existing != null)
                return UniTask.FromResult(existing);

            if (destination != DesktopId && destination != DownloadsId)
                throw new ArgumentException("Use the virtual desktop or Downloads.", nameof(destination));

            var completion = new UniTaskCompletionSource<ComputerFileRecord>();
            _pendingClaims.Add(fileId, completion);
            SaveClaimAsync(fileId, destination, fileName, contents, completion).Forget();
            return completion.Task;
        }

        private async UniTask SaveClaimAsync(string fileId, string destination, string fileName, string contents,
            UniTaskCompletionSource<ComputerFileRecord> completion)
        {
            ComputerFileRecord record = null;
            ComputerFileRecord existing = null;

            bool TryApply()
            {
                existing = _store.FindFileRecord(fileId);
                if (existing != null)
                    return false;

                var (column, row) = destination == DesktopId
                    ? _store.FindNearestFreeDesktopCell(1, 0, 12, 7)
                    : (-1, -1);
                record = CreateTextFileRecord(destination, column, row, fileName, contents, fileId);
                _store.StageFileCreation(record);
                return true;
            }

            try
            {
                bool saved = await _store.CommitFileCreationAsync(TextCreationReason(destination), TryApply);
                _pendingClaims.Remove(fileId);
                completion.TrySetResult(saved ? record : existing);
            }
            catch (Exception error)
            {
                _pendingClaims.Remove(fileId);
                completion.TrySetException(error);
            }
        }

        internal bool TryAddWebDownload(string id, string baseName, string extension, string text,
            string imageKey, string videoKey, string materialId, string packRecipeId, string packSummary,
            string itemId)
        {
            if (_store.IsPendingFileId(id) || _store.FindFileRecord(id) != null)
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
            // BrowserResourceStore saves the file together with its download counter.
            _store.NotifyChanged();
            return true;
        }

        private async UniTask<ComputerFileRecord> StoreTextFileAsync(
            string parent, int col, int row, string desiredBaseName, string initialText)
        {
            var record = CreateTextFileRecord(parent, col, row, desiredBaseName, initialText, Guid.NewGuid().ToString("N"));
            await AddAndCommitAsync(record, TextCreationReason(parent));
            return record;
        }

        private static string TextCreationReason(string parent) =>
            parent == DesktopId ? "create desktop text file" : "create text file";

        private ComputerFileRecord CreateTextFileRecord(
            string parent, int col, int row, string desiredBaseName, string initialText, string fileId)
        {
            string baseName = string.IsNullOrWhiteSpace(desiredBaseName) ? "文本文档" : desiredBaseName.Trim();
            string uniqueBase = MakeUniqueFileBaseName(parent, baseName, ComputerFileExtensions.Txt, excludeFileId: null);

            return new ComputerFileRecord
            {
                Id = fileId,
                ParentId = parent,
                BaseName = uniqueBase,
                Extension = ComputerFileExtensions.Txt,
                IsBuiltIn = false,
                IsCorrupted = false,
                TextContent = initialText ?? string.Empty,
                DesktopColumn = col,
                DesktopRow = row
            };
        }

        internal async UniTask<ComputerRenameResult> RenameFileAsync(string fileId, string newFullName)
        {
            string trimmed = newFullName?.Trim();
            if (!ComputerFileSystemStore.IsValidRename(trimmed))
                return ComputerRenameResult.InvalidName;

            var record = _store.FindFileRecord(fileId);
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
            return await _store.CommitAsync("rename file")
                ? ComputerRenameResult.Success : ComputerRenameResult.SaveFailed;
        }

        internal async UniTask<ComputerFileRecord> CreateImageFileAsync(
            string parentId,
            string desiredBaseName,
            string imageKey,
            string subtitle,
            string extension)
        {
            string parent = _store.FolderExists(parentId) ? parentId : DownloadsId;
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
            await AddAndCommitAsync(record, "download image file");
            return record;
        }

        internal async UniTask<ComputerFileRecord> CreateMaterialFileAsync(
            string parentId,
            string desiredBaseName,
            string extension,
            string materialId,
            string subtitle,
            string imageKey,
            string textContent,
            int desiredCol,
            int desiredRow,
            int maxCols,
            int maxRows)
        {
            string parent = _store.FolderExists(parentId) ? parentId : RootId;
            string normExt = ComputerFileExtensions.NormalizeExtension(string.IsNullOrWhiteSpace(extension) ? ComputerFileExtensions.Txt : extension);
            string baseName = string.IsNullOrWhiteSpace(desiredBaseName) ? "素材文件" : desiredBaseName.Trim();
            string uniqueBase = MakeUniqueFileBaseName(parent, baseName, normExt, excludeFileId: null);

            int col = -1;
            int row = -1;
            if (parent == DesktopId)
                (col, row) = _store.FindNearestFreeDesktopCell(desiredCol, desiredRow, maxCols, maxRows);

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
            await AddAndCommitAsync(record, "create material file");
            return record;
        }

        internal async UniTask<bool> UpdateFileTextAsync(
            string fileId,
            string newText,
            bool applyCompilationResult,
            string compiledMaterialId,
            string compiledRuleId)
        {
            var record = _store.FindFileRecord(fileId);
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
            return await _store.CommitAsync("edit file text");
        }

        internal async UniTask<bool> MoveFileAsync(
            string fileId,
            string targetParentId,
            int desiredCol,
            int desiredRow,
            int maxCols,
            int maxRows)
        {
            if (!_store.CanMoveFile(fileId, targetParentId))
                return false;

            var record = _store.FindFileRecord(fileId);
            if (record == null)
                return false;

            if (targetParentId == DesktopId)
            {
                var (col, row) = _store.FindNearestFreeDesktopCell(desiredCol, desiredRow, maxCols, maxRows, excludeId: record.Id);
                bool sameParent = string.Equals(record.ParentId, DesktopId, StringComparison.Ordinal);
                if (sameParent && record.DesktopColumn == col && record.DesktopRow == row)
                    return true;

                if (!sameParent)
                    record.BaseName = MakeUniqueFileBaseName(DesktopId, record.BaseName, record.Extension, excludeFileId: record.Id);

                record.ParentId = DesktopId;
                record.DesktopColumn = col;
                record.DesktopRow = row;
                return await _store.CommitAsync("move file to desktop");
            }
            else
            {
                if (string.Equals(record.ParentId, targetParentId, StringComparison.Ordinal))
                    return true;

                record.BaseName = MakeUniqueFileBaseName(targetParentId, record.BaseName, record.Extension, excludeFileId: record.Id);
                record.ParentId = targetParentId;
                record.DesktopColumn = -1;
                record.DesktopRow = -1;
                return await _store.CommitAsync("move file");
            }
        }

        internal async UniTask<bool> DeleteFileAsync(string fileId)
        {
            var record = _store.FindFileRecord(fileId);
            if (record == null || record.IsBuiltIn)
                return false;

            _files.Remove(record);
            return await _store.CommitAsync("delete file");
        }

        internal UniTask<bool> AddAndCommitAsync(ComputerFileRecord record, string reason)
        {
            _files.Add(record);
            return _store.CommitAsync(reason);
        }

        internal string MakeUniqueFileBaseName(string parentId, string desiredBaseName, string extension, string excludeFileId)
        {
            string normExt = ComputerFileExtensions.NormalizeExtension(extension);
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var files = _store.FilesIncludingPendingCreation;
            for (int i = 0; i < files.Count; i++)
            {
                var f = files[i];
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

        internal static ComputerFileEntry ToEntry(ComputerFileRecord rec)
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
    }
}
