using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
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

    /// <summary>
    /// Persistent save store for desktop pet growth, radial wheel slots, active outfit, and Vivian dialogue progress.
    /// Keeps SaveId = "pet_radial_wheel" for full backward compatibility with existing save files.
    /// </summary>
    public sealed class PetStateStore : ISaveable<PetRadialSaveState>, IDisposable
    {
        private readonly GameSaveManager _saveManager;
        private readonly IDisposable _registration;
        private string[] _radialSlotIds = PetActionCatalog.NormalizeSlots(null);
        private string _activeOutfitId = VivianOutfitIds.Default;
        private List<DialogueProgressRecord> _dialogueProgress = new();

        public string SaveId => "pet_radial_wheel";
        public IReadOnlyList<string> RadialSlotIds => _radialSlotIds;
        public string ActiveOutfitId
        {
            get => _activeOutfitId;
            internal set => _activeOutfitId = VivianOutfitIds.Normalize(value);
        }
        public IReadOnlyList<DialogueProgressRecord> DialogueProgress => _dialogueProgress;
        public PetGrowthState PetGrowth { get; internal set; } = new();

        public event Action RadialSlotsChanged;
        public event Action<string> OutfitChanged;
        public event Action<IReadOnlyList<DialogueProgressRecord>> DialogueProgressRestored;
        public event Action PetGrowthChanged;

        public PetStateStore(GameSaveManager saveManager)
        {
            _saveManager = saveManager;
            _registration = _saveManager.Register(this);
        }

        public void Dispose()
        {
            _registration?.Dispose();
        }

        internal UniTask<bool> CommitChangeAsync(string context, Func<bool> tryApply, Action rollback) =>
            _saveManager.CommitChangeAsync(context, tryApply, rollback);

        /// <summary>
        /// Applies edited radial slots in memory and commits via GameSaveManager.
        /// </summary>
        public async UniTask<bool> SetRadialSlotsAsync(IReadOnlyList<string> newSlotIds)
        {
            await _saveManager.EnsureSettingsLoadedAsync();
            _radialSlotIds = PetActionCatalog.NormalizeSlots(newSlotIds);
            RadialSlotsChanged?.Invoke();
            return await _saveManager.CommitChangeAsync("radial slots change");
        }

        public async UniTask<bool> SetOutfitAsync(string outfitId)
        {
            await _saveManager.EnsureSettingsLoadedAsync();
            string normalized = VivianOutfitIds.Normalize(outfitId);
            if (_activeOutfitId == normalized)
                return true;

            _activeOutfitId = normalized;
            NotifyOutfitChanged();
            return await _saveManager.CommitChangeAsync("outfit change");
        }

        public async UniTask<bool> SetDialogueProgressAsync(IReadOnlyList<DialogueProgressRecord> records)
        {
            await _saveManager.EnsureSettingsLoadedAsync();
            _dialogueProgress = records != null
                ? new List<DialogueProgressRecord>(records)
                : new List<DialogueProgressRecord>();
            return await _saveManager.CommitChangeAsync("dialogue progress");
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
        internal void NotifyOutfitChanged() => OutfitChanged?.Invoke(_activeOutfitId);
    }
}
