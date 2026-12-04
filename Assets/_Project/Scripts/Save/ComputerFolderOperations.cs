using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using static DesktopGame.ComputerFileSystemStore;

namespace DesktopGame
{
    internal sealed class ComputerFolderOperations
    {
        private readonly ComputerFileSystemStore _store;
        private readonly IReadOnlyList<ComputerFolderEntry> _builtInFolders;
        private readonly List<ComputerFolderRecord> _userFolders;
        private readonly List<ComputerFileRecord> _files;

        internal ComputerFolderOperations(
            ComputerFileSystemStore store, IReadOnlyList<ComputerFolderEntry> builtInFolders,
            List<ComputerFolderRecord> userFolders, List<ComputerFileRecord> files)
        {
            _store = store;
            _builtInFolders = builtInFolders;
            _userFolders = userFolders;
            _files = files;
        }

        internal async UniTask<ComputerFolderRecord> CreateFolderAsync(string parentId, string desiredName)
        {
            string parent = _store.FolderExists(parentId) ? parentId : RootId;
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
            await _store.CommitAsync("create folder");
            return record;
        }

        internal async UniTask<ComputerFolderRecord> CreateFolderOnDesktopAsync(
            int desiredCol,
            int desiredRow,
            int maxCols,
            int maxRows,
            string desiredName)
        {
            string baseName = string.IsNullOrWhiteSpace(desiredName) ? "文件夹" : desiredName.Trim();
            string uniqueName = MakeUniqueFolderName(DesktopId, baseName, excludeFolderId: null);
            var (col, row) = _store.FindNearestFreeDesktopCell(desiredCol, desiredRow, maxCols, maxRows);

            var record = new ComputerFolderRecord
            {
                Id = Guid.NewGuid().ToString("N"),
                ParentId = DesktopId,
                Name = uniqueName,
                DesktopColumn = col,
                DesktopRow = row
            };
            _userFolders.Add(record);
            await _store.CommitAsync("create desktop folder");
            return record;
        }

        internal async UniTask<bool> MoveFolderAsync(
            string folderId,
            string targetParentId,
            int desiredCol,
            int desiredRow,
            int maxCols,
            int maxRows)
        {
            if (!_store.CanMoveFolder(folderId, targetParentId))
                return false;

            var record = _store.FindUserFolderRecord(folderId);
            if (record == null)
                return false;

            if (targetParentId == DesktopId)
            {
                var (col, row) = _store.FindNearestFreeDesktopCell(desiredCol, desiredRow, maxCols, maxRows, excludeId: record.Id);
                bool sameParent = string.Equals(record.ParentId, DesktopId, StringComparison.Ordinal);
                if (sameParent && record.DesktopColumn == col && record.DesktopRow == row)
                    return true;

                if (!sameParent)
                    record.Name = MakeUniqueFolderName(DesktopId, record.Name, excludeFolderId: record.Id);

                record.ParentId = DesktopId;
                record.DesktopColumn = col;
                record.DesktopRow = row;
                return await _store.CommitAsync("move folder to desktop");
            }
            else
            {
                if (string.Equals(record.ParentId, targetParentId, StringComparison.Ordinal))
                    return true;

                record.Name = MakeUniqueFolderName(targetParentId, record.Name, excludeFolderId: record.Id);
                record.ParentId = targetParentId;
                record.DesktopColumn = -1;
                record.DesktopRow = -1;
                return await _store.CommitAsync("move folder");
            }
        }

        internal async UniTask<ComputerRenameResult> RenameFolderAsync(string folderId, string newName)
        {
            string trimmed = newName?.Trim();
            if (!ComputerFileSystemStore.IsValidRename(trimmed))
                return ComputerRenameResult.InvalidName;

            var target = _store.FindUserFolderRecord(folderId);
            if (target == null)
                return ComputerRenameResult.Unavailable;

            string uniqueName = MakeUniqueFolderName(target.ParentId, trimmed, excludeFolderId: target.Id);
            if (string.Equals(target.Name, uniqueName, StringComparison.Ordinal))
                return ComputerRenameResult.Success;

            target.Name = uniqueName;
            return await _store.CommitAsync("rename folder")
                ? ComputerRenameResult.Success : ComputerRenameResult.SaveFailed;
        }

        internal bool TryRemoveUserFolderTree(string folderId, List<Action> undo)
        {
            if (_store.FindUserFolderRecord(folderId) == null)
                return false;

            var toRemove = new HashSet<string>(StringComparer.Ordinal) { folderId };
            bool expanded;
            do
            {
                expanded = false;
                for (int i = 0; i < _userFolders.Count; i++)
                {
                    var folder = _userFolders[i];
                    if (toRemove.Contains(folder.ParentId) && toRemove.Add(folder.Id))
                        expanded = true;
                }
            } while (expanded);

            for (int i = _userFolders.Count - 1; i >= 0; i--)
            {
                var folder = _userFolders[i];
                if (!toRemove.Contains(folder.Id))
                    continue;

                int index = i;
                undo?.Add(() => _userFolders.Insert(Math.Min(index, _userFolders.Count), folder));
                _userFolders.RemoveAt(i);
            }

            for (int i = _files.Count - 1; i >= 0; i--)
            {
                var file = _files[i];
                if (!toRemove.Contains(file.ParentId))
                    continue;

                if (file.IsBuiltIn)
                {
                    var placement = (file.ParentId, file.DesktopColumn, file.DesktopRow);
                    undo?.Add(() =>
                    {
                        // Preserve a move made after the transaction relocated this built-in file.
                        if (file.ParentId == RootId && file.DesktopColumn == -1 && file.DesktopRow == -1)
                            (file.ParentId, file.DesktopColumn, file.DesktopRow) = placement;
                    });
                    (file.ParentId, file.DesktopColumn, file.DesktopRow) = (RootId, -1, -1);
                }
                else
                {
                    int index = i;
                    undo?.Add(() => _files.Insert(Math.Min(index, _files.Count), file));
                    _files.RemoveAt(i);
                }
            }

            return true;
        }

        private string MakeUniqueFolderName(string parentId, string desiredName, string excludeFolderId)
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _builtInFolders.Count; i++)
            {
                if (string.Equals(_builtInFolders[i].ParentId, parentId, StringComparison.Ordinal))
                    used.Add(_builtInFolders[i].Name);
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
    }
}
