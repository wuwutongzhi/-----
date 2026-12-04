using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using static DesktopGame.ComputerFileSystemStore;

namespace DesktopGame
{
    internal sealed class ComputerArchiveTransactionCoordinator
    {
        private readonly ComputerFileSystemStore _store;
        private readonly ComputerFileOperations _fileOperations;
        private readonly List<ComputerFileRecord> _files;

        internal ComputerArchiveTransactionCoordinator(
            ComputerFileSystemStore store, ComputerFileOperations fileOperations, List<ComputerFileRecord> files)
        {
            _store = store;
            _fileOperations = fileOperations;
            _files = files;
        }

        internal bool PetConsumedDemoArchive { get; set; }

        internal async UniTask<ComputerFileRecord> CreateArchiveAsync(
            string parentId,
            string desiredBaseName,
            string packRecipeId,
            string packSummary,
            string subtitle,
            int desiredCol,
            int desiredRow,
            int maxCols,
            int maxRows,
            string consumeUserFolderId,
            string itemId,
            string sourceFolderId,
            IReadOnlyList<string> consumeFileIds)
        {
            var ingredients = consumeFileIds == null ? null : new HashSet<string>(consumeFileIds, StringComparer.Ordinal);
            var undo = new List<Action>();
            ComputerFileRecord record = null;
            ComputerFolderRecord sourceFolder = null;

            bool TryApply()
            {
                if (!string.IsNullOrEmpty(sourceFolderId) && !_store.FolderExists(sourceFolderId))
                    return false;
                if (ingredients != null)
                {
                    foreach (string id in ingredients)
                    {
                        var ingredient = _store.FindFileRecord(id);
                        if (ingredient == null || !string.Equals(ingredient.ParentId, sourceFolderId, StringComparison.Ordinal))
                            return false;
                    }
                }

                var archive = CreateArchiveRecord(parentId, desiredBaseName, packRecipeId, packSummary, subtitle,
                    desiredCol, desiredRow, maxCols, maxRows, itemId);

                if (!string.IsNullOrEmpty(consumeUserFolderId))
                {
                    sourceFolder = _store.FindUserFolderRecord(consumeUserFolderId);
                    if (!_store.TryRemoveUserFolderTree(consumeUserFolderId, undo))
                        return false;
                }
                else if (ingredients != null)
                {
                    for (int i = _files.Count - 1; i >= 0; i--)
                    {
                        var ingredient = _files[i];
                        if (ingredient.IsBuiltIn || !ingredients.Contains(ingredient.Id))
                            continue;

                        int index = i;
                        undo.Add(() => RestoreFile(ingredient, index));
                        _files.RemoveAt(i);
                    }
                }

                if (!_store.FolderExists(archive.ParentId))
                {
                    archive.ParentId = RootId;
                    archive.BaseName = _fileOperations.MakeUniqueFileBaseName(RootId, archive.BaseName, archive.Extension, null);
                    archive.DesktopColumn = archive.DesktopRow = -1;
                }

                record = archive;
                _store.StageFileCreation(record);
                return true;
            }

            void Rollback()
            {
                for (int i = undo.Count - 1; i >= 0; i--)
                    undo[i]();
                if (sourceFolder != null && !_store.FolderExists(sourceFolder.ParentId))
                {
                    sourceFolder.ParentId = RootId;
                    sourceFolder.DesktopColumn = sourceFolder.DesktopRow = -1;
                }
            }

            return await _store.CommitFileCreationAsync("pack folder archive", TryApply, Rollback) ? record : null;
        }

        private ComputerFileRecord CreateArchiveRecord(
            string parentId, string desiredBaseName, string packRecipeId, string packSummary, string subtitle,
            int desiredCol, int desiredRow, int maxCols, int maxRows, string itemId)
        {
            string parent = _store.FolderExists(parentId) ? parentId : RootId;
            string baseName = string.IsNullOrWhiteSpace(desiredBaseName) ? "压缩包" : desiredBaseName.Trim();
            if (baseName.EndsWith(ComputerFileExtensions.Zip, StringComparison.OrdinalIgnoreCase))
                baseName = baseName.Substring(0, baseName.Length - ComputerFileExtensions.Zip.Length).Trim();
            if (string.IsNullOrEmpty(baseName))
                baseName = "压缩包";

            string uniqueBase = _fileOperations.MakeUniqueFileBaseName(parent, baseName, ComputerFileExtensions.Zip, excludeFileId: null);

            int col = -1;
            int row = -1;
            if (parent == DesktopId)
            {
                (col, row) = _store.FindNearestFreeDesktopCell(desiredCol, desiredRow, maxCols, maxRows);
            }

            return new ComputerFileRecord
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
        }

        internal (ComputerFileRecord Record, int Index) TakeArchiveForPet(string fileId)
        {
            var record = _store.FindFileRecord(fileId);
            if (record == null || record.IsBuiltIn || ComputerFileMorpher.GetEffectiveKind(record) != ComputerFileKind.Archive)
                return (null, -1);

            // DesktopPetGrowth saves this removal together with the pet state.
            int index = _files.IndexOf(record);
            _files.RemoveAt(index);
            if (record.Id == ComputerDefaultFilesCatalog.DemoPetArchiveId)
                PetConsumedDemoArchive = true;
            return (record, index);
        }

        internal void FinishPetArchiveConsumption(ComputerFileRecord record, int index, bool committed)
        {
            if (record == null)
                return;
            if (!committed)
            {
                if (record.Id == ComputerDefaultFilesCatalog.DemoPetArchiveId)
                    PetConsumedDemoArchive = false;
                RestoreFile(record, index);
            }
            _store.NotifyChanged();
        }

        private void RestoreFile(ComputerFileRecord record, int index)
        {
            if (!_store.FolderExists(record.ParentId))
            {
                record.ParentId = DesktopId;
                record.BaseName = _fileOperations.MakeUniqueFileBaseName(DesktopId, record.BaseName, record.Extension, record.Id);
                (record.DesktopColumn, record.DesktopRow) = _store.FindNearestFreeDesktopCell(1, 0, 12, 7);
            }

            _files.Insert(Math.Min(index, _files.Count), record);
        }
    }
}
