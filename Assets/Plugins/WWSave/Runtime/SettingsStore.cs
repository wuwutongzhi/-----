using System;
using System.IO;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace WWSave
{
    public sealed class SettingsStore
    {
        private static readonly object FileGate = new();
        private readonly object _queueGate = new();
        private readonly string _file;
        private Task _tail = Task.CompletedTask;

        public SettingsStore(string directory) =>
            _file = Path.Combine(Path.GetFullPath(directory), "settings.json");

        internal static SettingsSnapshot InspectDirectory(string directory, bool? backup = null)
        {
            var mainPath = Path.Combine(Path.GetFullPath(directory), "settings.json");
            var backupPath = mainPath + ".bak";
            lock (FileGate)
            {
                bool mainExists = File.Exists(mainPath);
                long mainBytes = mainExists ? new FileInfo(mainPath).Length : 0;
                bool backupExists = File.Exists(backupPath);
                long backupBytes = backupExists ? new FileInfo(backupPath).Length : 0;

                try
                {
                    if (backup.HasValue)
                    {
                        var path = backup.Value ? backupPath : mainPath;
                        var doc = LocalSaveStorage.ReadFile(path);
                        ReadSettings(doc);
                        return new SettingsSnapshot(mainExists, mainBytes, backupExists, backupBytes,
                            backup.Value, SaveError.None, null, doc.ToString(Formatting.Indented));
                    }

                    try
                    {
                        var doc = LocalSaveStorage.ReadFile(mainPath);
                        ReadSettings(doc);
                        return new SettingsSnapshot(mainExists, mainBytes, backupExists, backupBytes,
                            false, SaveError.None, null, doc.ToString(Formatting.Indented));
                    }
                    catch (SaveFailure main) when (LocalSaveStorage.CanRecover(main.Error))
                    {
                        try
                        {
                            var doc = LocalSaveStorage.ReadFile(backupPath);
                            ReadSettings(doc);
                            return new SettingsSnapshot(mainExists, mainBytes, backupExists, backupBytes,
                                true, SaveError.None, "主设置文件不可用，已回退到备份。", doc.ToString(Formatting.Indented));
                        }
                        catch (SaveFailure secondary) when (LocalSaveStorage.CanRecover(secondary.Error))
                        {
                            var reported = main.Error == SaveError.Missing && secondary.Error != SaveError.Missing
                                ? secondary : main;
                            return new SettingsSnapshot(mainExists, mainBytes, backupExists, backupBytes,
                                false, reported.Error, reported.Message, null);
                        }
                    }
                }
                catch (SaveFailure failure)
                {
                    return new SettingsSnapshot(mainExists, mainBytes, backupExists, backupBytes,
                        backup == true, failure.Error, failure.Message, null);
                }
                catch (Exception error)
                {
                    return new SettingsSnapshot(mainExists, mainBytes, backupExists, backupBytes,
                        backup == true, SaveError.Storage, error.Message, null);
                }
            }
        }

        internal static void DeleteDirectoryFiles(string directory)
        {
            var mainPath = Path.Combine(Path.GetFullPath(directory), "settings.json");
            var backupPath = mainPath + ".bak";
            lock (FileGate)
            {
                if (File.Exists(backupPath))
                    File.Delete(backupPath);
                if (File.Exists(mainPath))
                    File.Delete(mainPath);
            }
        }

        public Task<T> GetAsync<T>(string key, T defaultValue = default)
        {
            ValidateKey(key);
            return Enqueue(() =>
            {
                var token = Read().data[key];
                return token == null ? defaultValue : token.ToObject<T>(SaveDocument.CreateSerializer());
            });
        }

        public Task SetAsync<T>(string key, T value)
        {
            ValidateKey(key);
            var token = SaveDocument.ToToken(value);
            return Enqueue(() =>
            {
                var (data, mainIsValid) = Read();
                data[key] = token;
                LocalSaveStorage.CommitFile(_file, mainIsValid ? _file + ".bak" : null,
                    new JObject { ["formatVersion"] = SaveDocument.Version, ["settings"] = data });
                return true;
            });
        }

        private Task<T> Enqueue<T>(Func<T> action)
        {
            lock (_queueGate)
            {
                var previous = _tail;
                var finished = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                _tail = finished.Task;
                return Task.Run(async () =>
                {
                    await previous.ConfigureAwait(false);
                    try
                    {
                        lock (FileGate)
                            return action();
                    }
                    finally { finished.SetResult(true); }
                });
            }
        }

        private (JObject data, bool mainIsValid) Read()
        {
            try { return (ReadSettings(_file), true); }
            catch (SaveFailure main) when (LocalSaveStorage.CanRecover(main.Error))
            {
                try { return (ReadSettings(_file + ".bak"), false); }
                catch (SaveFailure backup) when (LocalSaveStorage.CanRecover(backup.Error))
                {
                    if (main.Error == SaveError.Missing && backup.Error == SaveError.Missing)
                        return (new JObject(), false);
                    if (main.Error == SaveError.Missing)
                        throw;
                    throw main;
                }
            }
        }

        private static JObject ReadSettings(string path) =>
            ReadSettings(LocalSaveStorage.ReadFile(path));

        private static JObject ReadSettings(JObject document)
        {
            if (SaveDocument.PositiveInteger(document, "formatVersion") != SaveDocument.Version)
                throw new SaveFailure(SaveError.IncompatibleVersion, "The settings format is unsupported.");
            return SaveDocument.Object(document, "settings");
        }

        private static void ValidateKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                throw new ArgumentException("A setting requires a key.", nameof(key));
        }
    }
}
