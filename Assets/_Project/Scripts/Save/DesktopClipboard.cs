using System;
using Cysharp.Threading.Tasks;
using static DesktopGame.ComputerFileSystemStore;

namespace DesktopGame
{
    internal sealed class DesktopClipboard
    {
        private readonly ComputerFileSystemStore _store;
        private readonly ComputerFileOperations _fileOperations;
        private string _fileId;
        private bool _cut;

        internal DesktopClipboard(ComputerFileSystemStore store, ComputerFileOperations fileOperations)
        {
            _store = store;
            _fileOperations = fileOperations;
        }

        internal void Clear()
        {
            _fileId = null;
            _cut = false;
        }

        internal void SetFileClipboard(string fileId, bool cut)
        {
            if (_store.FindFileRecord(fileId) == null)
                return;

            _fileId = fileId;
            _cut = cut;
        }

        internal bool CanPasteFile(string targetFolderId) => GetPasteSource(targetFolderId) != null;

        internal async UniTask<ComputerFilePasteResult> PasteFileAsync(string targetFolderId)
        {
            var source = GetPasteSource(targetFolderId);
            if (source == null)
                return ComputerFilePasteResult.Unavailable;

            bool saved;
            if (_cut)
            {
                // MoveFileAsync updates the current game before attempting to save.
                Clear();
                saved = await _store.MoveFileAsync(source.Id, targetFolderId);
            }
            else
            {
                var copy = ComputerFileSystemSnapshotMapper.CloneFileRecord(source);
                if (source.IsBuiltIn && source.Id == "note" && string.IsNullOrWhiteSpace(copy.ItemId))
                {
                    copy.ItemId = "txt_note_builtin";
                    copy.MaterialId = "txt_note_builtin";
                }
                copy.Id = Guid.NewGuid().ToString("N");
                copy.ParentId = targetFolderId;
                copy.BaseName = _fileOperations.MakeUniqueFileBaseName(targetFolderId, source.BaseName, source.Extension, excludeFileId: null);
                copy.IsBuiltIn = false;
                (copy.DesktopColumn, copy.DesktopRow) = targetFolderId == DesktopId
                    ? _store.FindNearestFreeDesktopCell(1, 0, 12, 7)
                    : (-1, -1);
                saved = await _fileOperations.AddAndCommitAsync(copy, "copy file");
            }

            return saved ? ComputerFilePasteResult.Success : ComputerFilePasteResult.SaveFailed;
        }

        private ComputerFileRecord GetPasteSource(string targetFolderId)
        {
            if (_fileId == null || !_store.FolderExists(targetFolderId))
                return null;

            var source = _store.FindFileRecord(_fileId);
            return _cut && source?.ParentId == targetFolderId ? null : source;
        }
    }
}
