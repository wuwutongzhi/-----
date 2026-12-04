using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using UnityEngine;
using VContainer;
using WWSave;

namespace DesktopGame
{
    public readonly struct ManualSlotInfo
    {
        public readonly int Index;
        public readonly string SlotId;
        public readonly string Title;
        public readonly SaveSlot SavedSlot;
        public bool IsOccupied => SavedSlot != null && SavedSlot.Error == SaveError.None;

        public ManualSlotInfo(int index, string slotId, string title, SaveSlot savedSlot)
        {
            Index = index;
            SlotId = slotId;
            Title = title;
            SavedSlot = savedSlot;
        }
    }

    /// <summary>
    /// Global save orchestrator built on WWSave.SaveSystem.
    /// Manages AutoSave vs ManualSave preference, 5 selectable manual slots, and automatic slots.
    /// </summary>
    public sealed class GameSaveManager
    {
        public const int ManualSlotCount = 5;
        private const string AutoSaveSettingKey = "save_mode_auto";

        private readonly SaveSystem _saveSystem;
        private bool _settingsLoaded;
        private Task<SaveResult<IReadOnlyList<SaveSlot>>> _slotListing;

        public bool IsAutoSave { get; private set; } = true;
        public bool HasUnsavedChanges { get; private set; }
        public string CampaignId => _saveSystem.CampaignId;
        public string ActiveSlotId => _saveSystem.ActiveSlotId;
        public string SaveDirectory => _saveSystem.DirectoryPath;
        public int PendingOperations => _saveSystem.PendingOperations;
        public string LastOperation => _saveSystem.LastOperation;
        public SaveError LastError => _saveSystem.LastError;
        public string LastMessage => _saveSystem.LastMessage;

        public event Action<bool> SaveModeChanged;
        public event Action<bool> DirtyStateChanged;

        [Inject]
        public GameSaveManager() : this(null) { }

        internal GameSaveManager(string directory)
        {
            _saveSystem = new SaveSystem(directory: directory, sceneLoader: null, automaticSlots: 3);
        }

        public IDisposable Register<T>(ISaveable<T> participant) => _saveSystem.Register(participant);

        internal UniTask<T> GetSettingAsync<T>(string key, T fallback) =>
            _saveSystem.Settings.GetAsync(key, fallback).AsUniTask();

        internal UniTask SetSettingAsync<T>(string key, T value) =>
            _saveSystem.Settings.SetAsync(key, value).AsUniTask();

        public UniTask<bool> CommitChangeAsync(string context = null) =>
            CommitChangeAsync(context, null, null);

        internal async UniTask<bool> CommitChangeAsync(string context, Func<bool> tryApply, Action rollback, Action onCommitted = null)
        {
            await EnsureSettingsLoadedAsync();
            if (IsAutoSave)
            {
                bool rejected = false;
                bool TryApply()
                {
                    bool applied = tryApply();
                    rejected = !applied;
                    return applied;
                }

                string label = $"自动存档 · {DateTime.Now:MM-dd HH:mm}";
                var operation = tryApply == null
                    ? _saveSystem.SaveAutomaticAsync(label)
                    : _saveSystem.SaveAutomaticWithChangeAsync(label, TryApply, rollback, onCommitted);
                var result = await operation.AsUniTask();
                if (rejected)
                    return false;
                if (!result.Success)
                {
                    string suffix = string.IsNullOrEmpty(context) ? string.Empty : $" after {context}";
                    Debug.LogError($"[GameSaveManager] AutoSave{suffix} failed: {result.Error} - {result.Message}");
                    SetDirty(true);
                    return false;
                }
                _slotListing = null;
                SetDirty(false);
                return true;
            }

            if (tryApply != null)
            {
                try
                {
                    if (!tryApply())
                        return false;
                }
                catch
                {
                    rollback?.Invoke();
                    throw;
                }
            }

            onCommitted?.Invoke();
            SetDirty(true);
            return true;
        }

        public static string GetManualSlotId(int slotIndex) => $"manual-slot-{slotIndex + 1}";
        public static string GetManualSlotTitle(int slotIndex) => $"存档槽 {slotIndex + 1}";

        public async UniTask EnsureSettingsLoadedAsync()
        {
            if (_settingsLoaded)
                return;

            try
            {
                IsAutoSave = await _saveSystem.Settings.GetAsync(AutoSaveSettingKey, true).AsUniTask();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameSaveManager] Failed to load save mode setting, defaulting to AutoSave: {ex.Message}");
                IsAutoSave = true;
            }
            _settingsLoaded = true;
            SaveModeChanged?.Invoke(IsAutoSave);
        }

        public async UniTask SetAutoSaveAsync(bool autoSave)
        {
            await EnsureSettingsLoadedAsync();
            if (IsAutoSave == autoSave)
                return;

            IsAutoSave = autoSave;
            SaveModeChanged?.Invoke(IsAutoSave);
            try
            {
                await _saveSystem.Settings.SetAsync(AutoSaveSettingKey, autoSave).AsUniTask();
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        public async UniTask<IReadOnlyList<SaveSlot>> ListValidSlotsAsync()
        {
            var listing = _slotListing ??= _saveSystem.ListSlotsAsync();
            var result = await listing.AsUniTask();
            if (!result.Success && _slotListing == listing)
                _slotListing = null;
            if (!result.Success || result.Value == null)
                return Array.Empty<SaveSlot>();

            return result.Value.Where(s => s != null && s.Error == SaveError.None).ToArray();
        }

        public async UniTask<(SaveSlot latestAutoSlot, ManualSlotInfo[] manualSlots)> GetSlotOverviewAsync()
        {
            var all = await ListValidSlotsAsync();
            var list = new ManualSlotInfo[ManualSlotCount];
            for (int i = 0; i < ManualSlotCount; i++)
            {
                string id = GetManualSlotId(i);
                var existing = all.FirstOrDefault(slot => slot.Id == id);
                list[i] = new ManualSlotInfo(i, id, GetManualSlotTitle(i), existing);
            }
            return (all.FirstOrDefault(slot => slot.IsAutomatic), list);
        }

        public void PreloadSlotList() => ListValidSlotsAsync().Forget();

        public async UniTask<bool> StartNewGameAsync()
        {
            await EnsureSettingsLoadedAsync();
            var result = await _saveSystem.StartNewGameAsync().AsUniTask();
            if (!result.Success)
            {
                Debug.LogError($"[GameSaveManager] StartNewGame failed: {result.Error} - {result.Message}");
                return false;
            }
            SetDirty(false);
            return true;
        }

        public async UniTask<bool> LoadSlotAsync(string slotId)
        {
            await EnsureSettingsLoadedAsync();
            var result = await _saveSystem.LoadAsync(slotId).AsUniTask();
            if (!result.Success)
            {
                Debug.LogError($"[GameSaveManager] Load '{slotId}' failed: {result.Error} - {result.Message}");
                return false;
            }
            SetDirty(false);
            return true;
        }

        public async UniTask<bool> DeleteSlotAsync(string slotId)
        {
            var result = await _saveSystem.DeleteAsync(slotId).AsUniTask();
            _slotListing = null;
            return result.Success;
        }

        public async UniTask<SaveResult<SaveSlot>> SaveToManualSlotAsync(int slotIndex)
        {
            await EnsureSettingsLoadedAsync();
            int clamped = Mathf.Clamp(slotIndex, 0, ManualSlotCount - 1);
            string slotId = GetManualSlotId(clamped);
            string displayName = GetManualSlotTitle(clamped);
            var result = await _saveSystem.SaveAsync(slotId, displayName).AsUniTask();
            if (result.Success)
            {
                _slotListing = null;
                SetDirty(false);
            }
            else
                Debug.LogError($"[GameSaveManager] SaveToManualSlot({slotId}) failed: {result.Error} - {result.Message}");
            return result;
        }

        private void SetDirty(bool dirty)
        {
            if (HasUnsavedChanges == dirty)
                return;
            HasUnsavedChanges = dirty;
            DirtyStateChanged?.Invoke(dirty);
        }
    }
}
