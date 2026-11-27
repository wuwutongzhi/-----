using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace WWSave
{
    public interface ISaveable<T>
    {
        string SaveId { get; }
        // Capture DTO data on the main thread. Entity bindings are first captured before Awake.
        T CaptureState();
        void RestoreState(T state);
    }

    public interface IVersionedSaveable
    {
        int DataVersion { get; }
    }

    public interface IReferenceRestorable
    {
        void ResolveReferences(ISaveReferenceResolver resolver);
    }

    public interface IPostRestorable
    {
        // Called after all fields and references have been restored, before gameplay is enabled.
        void OnAfterRestore();
    }

    public interface ISaveReferenceResolver
    {
        PersistentEntity FindEntity(string entityId);
    }

    public interface ISaveSceneLoader
    {
        // Return a fresh scene with gameplay suspended until restoration completes.
        Task<SaveSceneRoot> OpenAsync(string sceneId);
    }

    public enum SaveError
    {
        None, Missing, Corrupt, IncompatibleVersion, InvalidData, Storage,
        CaptureFailed, RestoreFailed, SessionExpired, RestoreRequired
    }

    public sealed class SaveResult<T>
    {
        public bool Success => Error == SaveError.None;
        public T Value { get; }
        public SaveError Error { get; }
        public string Message { get; }

        internal SaveResult(T value, string message = null)
        {
            Value = value;
            Message = message;
        }

        internal SaveResult(SaveError error, string message)
        {
            Error = error;
            Message = message;
        }
    }

    public sealed class SaveFailure : Exception
    {
        public SaveError Error { get; }

        internal SaveFailure(SaveError error, string message, Exception inner = null)
            : base(message, inner) => Error = error;
    }

    public sealed class SaveSlot
    {
        public string Id { get; internal set; }
        public string DisplayName { get; internal set; }
        public string CampaignId { get; internal set; }
        public DateTimeOffset SavedAtUtc { get; internal set; }
        public bool IsAutomatic { get; internal set; }
        public bool FromBackup { get; internal set; }
        public int FormatVersion { get; internal set; }
        public SaveError Error { get; internal set; }
        public string Message { get; internal set; }
    }

    public sealed class SaveOperationRecord
    {
        public DateTimeOffset TimestampUtc { get; }
        public string Operation { get; }
        public string SlotId { get; }
        public SaveError Error { get; }
        public string Message { get; }
        public double DurationMs { get; }
        public bool Success => Error == SaveError.None;

        internal SaveOperationRecord(DateTimeOffset timestampUtc, string operation, string slotId,
            SaveError error, string message, double durationMs)
        {
            TimestampUtc = timestampUtc;
            Operation = operation;
            SlotId = slotId;
            Error = error;
            Message = message;
            DurationMs = durationMs;
        }
    }

    public sealed class SaveSlotFileInfo
    {
        public bool MainExists { get; }
        public long MainBytes { get; }
        public bool BackupExists { get; }
        public long BackupBytes { get; }

        internal SaveSlotFileInfo(bool mainExists, long mainBytes, bool backupExists, long backupBytes)
        {
            MainExists = mainExists;
            MainBytes = mainBytes;
            BackupExists = backupExists;
            BackupBytes = backupBytes;
        }
    }

    public sealed class SettingsSnapshot
    {
        public bool MainExists { get; }
        public long MainBytes { get; }
        public bool BackupExists { get; }
        public long BackupBytes { get; }
        public bool FromBackup { get; }
        public SaveError Error { get; }
        public string Message { get; }
        public string Json { get; }
        public bool Success => Error == SaveError.None;

        internal SettingsSnapshot(bool mainExists, long mainBytes, bool backupExists, long backupBytes,
            bool fromBackup, SaveError error, string message, string json)
        {
            MainExists = mainExists;
            MainBytes = mainBytes;
            BackupExists = backupExists;
            BackupBytes = backupBytes;
            FromBackup = fromBackup;
            Error = error;
            Message = message;
            Json = json;
        }
    }

    public static class SavePaths
    {
        public static string DefaultDirectory => Path.Combine(Application.persistentDataPath, "WWSave",
            Application.isEditor ? "Editor" : "Player");
    }
}
