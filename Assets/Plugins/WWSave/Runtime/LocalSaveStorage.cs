using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace WWSave
{
    internal sealed class LocalSaveStorage
    {
        private static readonly object FileGate = new();
        private readonly string _directory;

        internal LocalSaveStorage(string directory) => _directory = Path.GetFullPath(directory);

        internal (JObject document, SaveSlot slot) Read(string id, bool? backup = null)
        {
            lock (FileGate)
            {
                if (backup.HasValue)
                    return ReadSlotFile(id, backup.Value);
                try { return ReadSlotFile(id, false); }
                catch (SaveFailure main) when (CanRecover(main.Error))
                {
                    try { return ReadSlotFile(id, true); }
                    catch (SaveFailure secondary) when (CanRecover(secondary.Error))
                    {
                        if (main.Error != SaveError.Missing || secondary.Error == SaveError.Missing)
                            throw main;
                        throw;
                    }
                }
            }
        }

        internal IReadOnlyList<SaveSlot> List()
        {
            lock (FileGate)
            {
                if (!Directory.Exists(_directory))
                    return Array.Empty<SaveSlot>();
                return Directory.EnumerateFiles(_directory, "slot-*")
                    .Where(path => Path.GetExtension(path) is ".json" or ".bak")
                    .Select(path => Path.GetFileNameWithoutExtension(path).Substring(5))
                    .Where(SaveDocument.IsSlotId).Distinct(StringComparer.Ordinal)
                    .Select(id =>
                    {
                        try { return Read(id).slot; }
                        catch (SaveFailure error)
                        {
                            return new SaveSlot { Id = id, Error = error.Error, Message = error.Message };
                        }
                    }).OrderByDescending(slot => slot.SavedAtUtc).ThenBy(slot => slot.Id, StringComparer.Ordinal).ToArray();
            }
        }

        internal void Commit(string id, JObject document)
        {
            lock (FileGate)
            {
                var main = SlotPath(id, false);
                var backup = SlotPath(id, true);
                bool mainIsValid = Check(id, false);

                // A compatible backup survives replacement of a damaged primary.
                // An incompatible file propagates an error and is never overwritten.
                if (!mainIsValid)
                    Check(id, true);
                CommitFile(main, mainIsValid ? backup : null, document);
            }
        }

        internal void Delete(string id)
        {
            lock (FileGate)
            {
                File.Delete(SlotPath(id, true));
                File.Delete(SlotPath(id, false));
            }
        }

        internal SaveSlotFileInfo GetSlotFileInfo(string id)
        {
            lock (FileGate)
            {
                var main = SlotPath(id, false);
                var backup = SlotPath(id, true);
                bool mainExists = File.Exists(main);
                bool backupExists = File.Exists(backup);
                return new SaveSlotFileInfo(
                    mainExists, mainExists ? new FileInfo(main).Length : 0,
                    backupExists, backupExists ? new FileInfo(backup).Length : 0);
            }
        }

        internal int DeleteAllSlots()
        {
            lock (FileGate)
            {
                if (!Directory.Exists(_directory))
                    return 0;

                int deleted = 0;
                foreach (var path in Directory.EnumerateFiles(_directory, "slot-*").ToArray())
                {
                    var ext = Path.GetExtension(path);
                    if (ext != ".json" && ext != ".bak")
                        continue;
                    var id = Path.GetFileNameWithoutExtension(path).Substring(5);
                    if (!SaveDocument.IsSlotId(id))
                        continue;
                    File.Delete(path);
                    deleted++;
                }
                return deleted;
            }
        }

        internal static JObject ReadFile(string path)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                using var data = new MemoryStream();
                stream.CopyTo(data);
                return SaveDocument.Decode(data.ToArray());
            }
            catch (Exception error) when (error is FileNotFoundException || error is DirectoryNotFoundException)
            {
                throw new SaveFailure(SaveError.Missing, "The save file does not exist.", error);
            }
        }

        internal static void CommitFile(string path, string backup, JObject document)
        {
            var bytes = SaveDocument.Encode(document);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }

                if (File.Exists(path))
                    File.Replace(temporary, path, backup);
                else
                    File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary))
                {
                    try { File.Delete(temporary); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        internal static bool CanRecover(SaveError error) =>
            error is SaveError.Missing or SaveError.Corrupt or SaveError.InvalidData;

        private bool Check(string id, bool backup)
        {
            try { ReadSlotFile(id, backup); return true; }
            catch (SaveFailure error) when (CanRecover(error.Error)) { return false; }
        }

        private (JObject document, SaveSlot slot) ReadSlotFile(string id, bool backup)
        {
            var document = ReadFile(SlotPath(id, backup));
            var slot = SaveDocument.ReadSlot(document, id);
            slot.FromBackup = backup;
            return (document, slot);
        }

        private string SlotPath(string id, bool backup)
        {
            SaveDocument.ValidateSlotId(id);
            return Path.Combine(_directory, "slot-" + id + (backup ? ".bak" : ".json"));
        }
    }

    public sealed class SaveArchive
    {
        private readonly string _directory;
        private readonly LocalSaveStorage _storage;

        public SaveArchive(string directory)
        {
            _directory = Path.GetFullPath(directory);
            _storage = new LocalSaveStorage(_directory);
        }

        public Task<IReadOnlyList<SaveSlot>> ListAsync() => Task.Run(_storage.List);

        public Task<string> InspectAsync(string slotId, bool? backup = null) =>
            Task.Run(() => _storage.Read(slotId, backup).document.ToString(Formatting.Indented));

        public Task<SaveSlotFileInfo> GetSlotFileInfoAsync(string slotId) =>
            Task.Run(() => _storage.GetSlotFileInfo(slotId));

        public Task DeleteAsync(string slotId) =>
            Task.Run(() => _storage.Delete(slotId));

        public Task<int> ClearAllSlotsAsync() =>
            Task.Run(_storage.DeleteAllSlots);

        public Task<SettingsSnapshot> InspectSettingsAsync(bool? backup = null) =>
            Task.Run(() => SettingsStore.InspectDirectory(_directory, backup));

        public Task DeleteSettingsAsync() =>
            Task.Run(() => SettingsStore.DeleteDirectoryFiles(_directory));
    }
}
