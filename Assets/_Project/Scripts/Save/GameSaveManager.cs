using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using UnityEngine;
using WWDialogue;
using WWSave;

namespace DesktopGame
{
    public static class VivianOutfitIds
    {
        public const string Default = "default";
        public const string Swimsuit = "swimsuit";

        public static string Normalize(string id)
        {
            if (!string.IsNullOrEmpty(id) && id.Equals(Swimsuit, StringComparison.OrdinalIgnoreCase))
                return Swimsuit;
            return Default;
        }
    }

    [Serializable]
    public sealed class PetRadialSaveState
    {
        public string[] SlotActionIds;
        public string ActiveOutfitId = VivianOutfitIds.Default;
        public List<DialogueProgressRecord> DialogueProgress = new();
        public PetGrowthState Growth;
    }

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
    /// Global save service built on WWSave.SaveSystem.
    /// Supports AutoSave vs ManualSave preference, 5 selectable manual slots, and automatic slots.
    /// </summary>
    public sealed class GameSaveManager : ISaveable<PetRadialSaveState>, IDisposable
    {
        public const int ManualSlotCount = 5;
        private const string AutoSaveSettingKey = "save_mode_auto";

        private readonly SaveSystem _saveSystem;
        private readonly IDisposable _registration;
        private string[] _radialSlotIds = PetActionCatalog.NormalizeSlots(null);
        private string _activeOutfitId = VivianOutfitIds.Default;
        private List<DialogueProgressRecord> _dialogueProgress = new();
        private bool _settingsLoaded;
        private Task<SaveResult<IReadOnlyList<SaveSlot>>> _slotListing;

        public string SaveId => "pet_radial_wheel";
        public bool IsAutoSave { get; private set; } = true;
        public bool HasUnsavedChanges { get; private set; }
        public string CampaignId => _saveSystem.CampaignId;
        public string ActiveSlotId => _saveSystem.ActiveSlotId;
        public string SaveDirectory => _saveSystem.DirectoryPath;
        public int PendingOperations => _saveSystem.PendingOperations;
        public string LastOperation => _saveSystem.LastOperation;
        public SaveError LastError => _saveSystem.LastError;
        public string LastMessage => _saveSystem.LastMessage;
        public IReadOnlyList<string> RadialSlotIds => _radialSlotIds;
        public string ActiveOutfitId => _activeOutfitId;
        public IReadOnlyList<DialogueProgressRecord> DialogueProgress => _dialogueProgress;
        public PetGrowthState PetGrowth { get; internal set; } = new();

        public event Action RadialSlotsChanged;
        public event Action<string> OutfitChanged;
        public event Action<IReadOnlyList<DialogueProgressRecord>> DialogueProgressRestored;
        public event Action PetGrowthChanged;
        public event Action<bool> SaveModeChanged;
        public event Action<bool> DirtyStateChanged;

        public GameSaveManager()
        {
            _saveSystem = new SaveSystem(directory: null, sceneLoader: null, automaticSlots: 3);
            _registration = _saveSystem.Register(this);
        }

        public void Dispose()
        {
            _registration?.Dispose();
        }

        public IDisposable Register<T>(ISaveable<T> participant) => _saveSystem.Register(participant);

        internal UniTask<T> GetSettingAsync<T>(string key, T fallback) =>
            _saveSystem.Settings.GetAsync(key, fallback).AsUniTask();

        internal UniTask SetSettingAsync<T>(string key, T value) =>
            _saveSystem.Settings.SetAsync(key, value).AsUniTask();

        public async UniTask<bool> CommitChangeAsync(string context = null)
        {
            await EnsureSettingsLoadedAsync();
            if (IsAutoSave)
            {
                string label = $"自动存档 · {DateTime.Now:MM-dd HH:mm}";
                var result = await _saveSystem.SaveAutomaticAsync(label).AsUniTask();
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

        /// <summary>
        /// Applies edited radial slots in memory. In AutoSave mode, immediately commits an automatic WWSave slot.
        /// In ManualSave mode, marks unsaved changes so the player saves to a chosen manual slot via Start -> Save.
        /// </summary>
        public async UniTask<bool> SetRadialSlotsAsync(IReadOnlyList<string> newSlotIds)
        {
            await EnsureSettingsLoadedAsync();
            _radialSlotIds = PetActionCatalog.NormalizeSlots(newSlotIds);
            RadialSlotsChanged?.Invoke();
            return await CommitChangeAsync("radial slots change");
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

        public async UniTask<bool> SetOutfitAsync(string outfitId)
        {
            await EnsureSettingsLoadedAsync();
            string normalized = VivianOutfitIds.Normalize(outfitId);
            if (_activeOutfitId == normalized)
                return true;

            _activeOutfitId = normalized;
            OutfitChanged?.Invoke(_activeOutfitId);
            return await CommitChangeAsync("outfit change");
        }

        public async UniTask<bool> SetDialogueProgressAsync(IReadOnlyList<DialogueProgressRecord> records)
        {
            await EnsureSettingsLoadedAsync();
            _dialogueProgress = records != null
                ? new List<DialogueProgressRecord>(records)
                : new List<DialogueProgressRecord>();
            return await CommitChangeAsync("dialogue progress");
        }

        public async UniTask<bool> ResetDialogueProgressAsync()
        {
            bool ok = await SetDialogueProgressAsync(Array.Empty<DialogueProgressRecord>());
            DialogueProgressRestored?.Invoke(_dialogueProgress);
            return ok;
        }

        public PetRadialSaveState CaptureState()
        {
            var copy = new string[_radialSlotIds.Length];
            Array.Copy(_radialSlotIds, copy, _radialSlotIds.Length);
            return new PetRadialSaveState
            {
                SlotActionIds = copy,
                ActiveOutfitId = _activeOutfitId,
                DialogueProgress = new List<DialogueProgressRecord>(_dialogueProgress),
                Growth = PetGrowth.Copy()
            };
        }

        public void RestoreState(PetRadialSaveState state)
        {
            _radialSlotIds = PetActionCatalog.NormalizeSlots(state?.SlotActionIds);
            _activeOutfitId = VivianOutfitIds.Normalize(state?.ActiveOutfitId);
            _dialogueProgress = state?.DialogueProgress != null
                ? new List<DialogueProgressRecord>(state.DialogueProgress)
                : new List<DialogueProgressRecord>();
            PetGrowth = state?.Growth?.Copy() ?? (state == null ? new PetGrowthState() : PetGrowthState.Legacy());
            RadialSlotsChanged?.Invoke();
            OutfitChanged?.Invoke(_activeOutfitId);
            DialogueProgressRestored?.Invoke(_dialogueProgress);
            NotifyPetGrowthChanged();
        }

        internal void NotifyPetGrowthChanged() => PetGrowthChanged?.Invoke();

        private void SetDirty(bool dirty)
        {
            if (HasUnsavedChanges == dirty)
                return;
            HasUnsavedChanges = dirty;
            DirtyStateChanged?.Invoke(dirty);
        }
    }
}
