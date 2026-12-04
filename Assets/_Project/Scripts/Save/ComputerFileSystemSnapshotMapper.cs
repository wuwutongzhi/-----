using System;
using System.Collections.Generic;
using static DesktopGame.ComputerFileSystemStore;

namespace DesktopGame
{
    internal static class ComputerFileSystemSnapshotMapper
    {
        internal static ComputerFileSystemSaveState Capture(
            IReadOnlyList<ComputerFolderRecord> folders, IReadOnlyList<ComputerFileRecord> files, bool petConsumedDemoArchive)
        {
            var folderCopy = new List<ComputerFolderRecord>(folders.Count);
            for (int i = 0; i < folders.Count; i++)
            {
                var f = folders[i];
                folderCopy.Add(new ComputerFolderRecord
                {
                    Id = f.Id,
                    ParentId = f.ParentId,
                    Name = f.Name,
                    DesktopColumn = f.DesktopColumn,
                    DesktopRow = f.DesktopRow
                });
            }

            var fileCopy = new List<ComputerFileRecord>(files.Count);
            for (int i = 0; i < files.Count; i++)
                fileCopy.Add(CloneFileRecord(files[i]));

            return new ComputerFileSystemSaveState
            {
                Folders = folderCopy,
                Files = fileCopy,
                PetConsumedDemoArchive = petConsumedDemoArchive
            };
        }

        internal static void Restore(
            ComputerFileSystemSaveState state,
            IReadOnlyList<ComputerFolderEntry> builtInFolders,
            List<ComputerFolderRecord> folders,
            List<ComputerFileRecord> files,
            bool petConsumedDemoArchive)
        {
            folders.Clear();
            files.Clear();

            var validFolderIds = new HashSet<string>(StringComparer.Ordinal) { RootId };
            for (int i = 0; i < builtInFolders.Count; i++)
                validFolderIds.Add(builtInFolders[i].Id);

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
                            folders.Add(candidate);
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
                    files.Add(copy);
                }
            }

            // Ensure all default built-in files exist (seamless upgrade for older saves)
            EnsureDefaultFilesPresent(files, seenFileIds, petConsumedDemoArchive);

            // Normalize desktop grid positions across both desktop folders and desktop files
            DesktopGridAllocator.NormalizePositions(folders, files);
        }

        internal static void SeedDefaultFiles(List<ComputerFileRecord> files)
        {
            EnsureDefaultFilesPresent(files, new HashSet<string>(StringComparer.Ordinal), petConsumedDemoArchive: false);
        }

        private static void EnsureDefaultFilesPresent(
            List<ComputerFileRecord> files, HashSet<string> existingIds, bool petConsumedDemoArchive)
        {
            var defaults = ComputerDefaultFilesCatalog.CreateDefaultFiles();
            for (int i = 0; i < defaults.Count; i++)
            {
                if (petConsumedDemoArchive && defaults[i].Id == ComputerDefaultFilesCatalog.DemoPetArchiveId)
                    continue;
                if (existingIds.Add(defaults[i].Id))
                    files.Add(defaults[i]);
            }
        }

        internal static ComputerFileRecord CloneFileRecord(ComputerFileRecord src)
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
    }
}
