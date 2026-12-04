using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using VContainer;
using WWEvent;

namespace DesktopGame
{
    [Serializable]
    public sealed class PetGrowthState
    {
        public string FormId = DesktopPetGrowthCatalog.BlockId;
        public string SpeechStyleId;
        public string WallpaperSkillId;
        public bool LegacyVivianActions;
        public List<string> UnlockedForms = new() { DesktopPetGrowthCatalog.BlockId };
        public List<string> LearnedActions = new();
        public List<string> LearnedSkills = new();
        public List<string> UnlockedOutfits = new();

        public PetGrowthState Copy() => new()
        {
            FormId = FormId,
            SpeechStyleId = SpeechStyleId,
            WallpaperSkillId = WallpaperSkillId,
            LegacyVivianActions = LegacyVivianActions,
            UnlockedForms = UnlockedForms == null ? new() : new(UnlockedForms),
            LearnedActions = LearnedActions == null ? new() : new(LearnedActions),
            LearnedSkills = LearnedSkills == null ? new() : new(LearnedSkills),
            UnlockedOutfits = UnlockedOutfits == null ? new() : new(UnlockedOutfits)
        };

        public static PetGrowthState Legacy() => new()
        {
            FormId = DesktopPetGrowthCatalog.VivianId,
            LegacyVivianActions = true,
            UnlockedForms = new() { DesktopPetGrowthCatalog.BlockId, DesktopPetGrowthCatalog.VivianId }
        };
    }

    public readonly struct PetFeedResult
    {
        public readonly bool Accepted;
        public readonly string Message;
        public readonly string Speech;
        public readonly IReadOnlyList<string> NewActions;
        public readonly string ArchiveItemId;
        public readonly bool EvolvedForm;

        public PetFeedResult(
            bool accepted,
            string message,
            string speech = null,
            IReadOnlyList<string> newActions = null,
            string archiveItemId = null,
            bool evolvedForm = false)
        {
            Accepted = accepted;
            Message = message;
            Speech = speech;
            NewActions = newActions;
            ArchiveItemId = archiveItemId;
            EvolvedForm = evolvedForm;
        }
    }

    public sealed class DesktopPetGrowth
    {
        private readonly PetStateStore _petState;
        private readonly ComputerFileSystemStore _files;
        private readonly IEventBus _eventBus;
        private bool _changing;

        [Inject]
        public DesktopPetGrowth(
            PetStateStore petState,
            ComputerFileSystemStore files,
            DesktopPetGrowthCatalog catalog = null,
            IEventBus eventBus = null)
        {
            _petState = petState;
            _files = files;
            _eventBus = eventBus;
            Catalog = catalog
                ?? Resources.Load<DesktopPetGrowthCatalog>(DesktopPetGrowthCatalog.ResourceName)
                ?? ScriptableObject.CreateInstance<DesktopPetGrowthCatalog>();
        }

        public DesktopPetGrowthCatalog Catalog { get; }
        public PetGrowthState State => _petState.PetGrowth;
        public PetFormOption ActiveForm
        {
            get
            {
                var form = Catalog.FindForm(State.FormId);
                return form?.IsReady == true && State.UnlockedForms.Contains(form.Id)
                    ? form : Catalog.FindForm(DesktopPetGrowthCatalog.BlockId);
            }
        }

        public PetSpeechOption Speech => Catalog.FindSpeech(State.SpeechStyleId);
        public bool UsesVivianDialogue => ActiveForm?.Mode == PetFormMode.Vivian;
        public bool KnowsAction(string id) => !string.IsNullOrEmpty(id) &&
            (ActiveForm?.DefaultActions?.Contains(id) == true || State.LearnedActions.Contains(id) ||
                (State.LegacyVivianActions && ActiveForm?.Mode == PetFormMode.Vivian && !id.StartsWith("pet_", StringComparison.Ordinal)));

        internal bool CanUseOutfit(string outfitId) => ActiveForm?.AllowOutfits == true &&
            (outfitId == VivianOutfitIds.Default || (outfitId == VivianOutfitIds.Swimsuit &&
                (State.LegacyVivianActions || State.UnlockedOutfits.Contains(outfitId) || _petState.ActiveOutfitId == outfitId)));

        /// <summary>
        /// Evaluates and applies feeding solely from the eaten .zip file's ItemId against PetFeedRule.
        /// Completely decoupled from WWCraft recipes and WWItem internals.
        /// </summary>
        public async UniTask<PetFeedResult> FeedAsync(ComputerFileEntry file)
        {
            if (_changing)
                return new(false, "桌宠还在处理上一次操作。");
            if (file.Kind != ComputerFileKind.Archive)
                return new(false, "只有打包好的压缩包 (.zip) 才能喂给桌宠。");

            var rule = Catalog.FindFeedRule(file.ItemId);
            if (rule == null)
                return new(false, "这份压缩包没有桌宠投喂效果。");

            if (!string.IsNullOrEmpty(rule.RequiredFormId) && rule.RequiredFormId != ActiveForm?.Id)
            {
                var required = Catalog.FindForm(rule.RequiredFormId);
                return new(false, required != null
                    ? $"这份礼盒需要「{required.Label}」形态。"
                    : "这份礼盒所需的形态尚未配置。");
            }

            var previous = State;
            string previousFormId = ActiveForm?.Id ?? previous.FormId;
            var next = previous.Copy();
            var learned = new List<string>();
            string speech = null;
            string outfit = null;
            var effects = rule.Effects;
            if (effects != null)
            {
                foreach (var effect in effects)
                {
                    if (!ApplyEffect(next, effect, learned, ref speech, ref outfit))
                        return new(false, "这份投喂配方有未配置或缺失的效果。");
                }
            }

            if (effects?.Count > 0 && learned.Count == 0)
                return new(false, "这份包里的内容已经学会了。");

            bool consume = rule.ConsumeOnFeed && !file.IsBuiltIn;
            if ((consume || learned.Count > 0) && !await CommitAsync(next, consume ? file.Id : null, outfit))
                return new(false, "投喂保存失败，可以重试。");

            var newActions = next.LearnedActions.FindAll(id => !previous.LearnedActions.Contains(id));
            var newSkills = next.LearnedSkills.FindAll(id => !previous.LearnedSkills.Contains(id));
            string activeFormId = ActiveForm?.Id ?? next.FormId;
            bool evolvedForm = !string.Equals(previousFormId, activeFormId, StringComparison.Ordinal);

            if (evolvedForm)
            {
                _eventBus?.Publish(new PetFormChangedEvent(previousFormId, activeFormId, isNewUnlock: true));
                _eventBus?.EmitSignal(DesktopEventKeys.PetEvolved(activeFormId), nameof(DesktopPetGrowth), rule.ArchiveItemId);
                _eventBus?.EmitSignal(DesktopEventKeys.PetFormChanged, nameof(DesktopPetGrowth), activeFormId);
            }

            string resultMessage = learned.Count > 0 ? string.Join("、", learned) : $"已收到「{file.Name}」";
            _eventBus?.Publish(new PetArchiveFedEvent(
                rule.ArchiveItemId,
                file.Id,
                file.Name,
                previousFormId,
                activeFormId,
                evolvedForm,
                newActions,
                newSkills,
                outfit,
                speech,
                resultMessage));
            _eventBus?.EmitSignal(DesktopEventKeys.PetFed(rule.ArchiveItemId), nameof(DesktopPetGrowth), file.Id);
            _eventBus?.EmitSignal(DesktopEventKeys.PetFedAny, nameof(DesktopPetGrowth), rule.ArchiveItemId);

            return new(
                true,
                resultMessage,
                speech,
                newActions,
                rule.ArchiveItemId,
                evolvedForm);
        }

        public async UniTask<bool> SelectFormAsync(string id)
        {
            if (_changing || Catalog.FindForm(id)?.IsReady != true || !State.UnlockedForms.Contains(id))
                return false;
            if (State.FormId == id)
                return true;

            string previousFormId = State.FormId;
            var next = State.Copy();
            next.FormId = id;
            bool committed = await CommitAsync(next);
            if (committed)
            {
                _eventBus?.Publish(new PetFormChangedEvent(previousFormId, id, isNewUnlock: false));
                _eventBus?.EmitSignal(DesktopEventKeys.PetFormChanged, nameof(DesktopPetGrowth), id);
            }
            return committed;
        }

        public UniTask<bool> ApplyWallpaperAsync(string skillId)
        {
            if (_changing || (!string.IsNullOrEmpty(skillId) &&
                (!State.LearnedSkills.Contains(skillId) || Catalog.FindSkill(skillId)?.Kind != PetSkillKind.RemodelWallpaper)))
                return UniTask.FromResult(false);

            var next = State.Copy();
            next.WallpaperSkillId = skillId;
            return CommitAsync(next);
        }

        private bool ApplyEffect(PetGrowthState next, PetGrowthEffect effect, List<string> learned, ref string speech,
            ref string outfit)
        {
            if (effect == null)
                return false;

            switch (effect.Kind)
            {
                case PetGrowthEffectKind.Form:
                    var form = Catalog.FindForm(effect.TargetId);
                    if (form?.IsReady != true)
                        return false;
                    if (!next.UnlockedForms.Contains(form.Id))
                    {
                        next.UnlockedForms.Add(form.Id);
                        next.FormId = form.Id;
                        learned.Add($"解锁形态「{form.Label}」");
                    }
                    return true;

                case PetGrowthEffectKind.SpeechStyle:
                    var style = Catalog.FindSpeech(effect.TargetId);
                    if (style == null)
                        return false;
                    if (next.SpeechStyleId != style.Id)
                    {
                        next.SpeechStyleId = style.Id;
                        speech = style.LearnedLine;
                        learned.Add($"说话方式「{style.Label}」");
                    }
                    return true;

                case PetGrowthEffectKind.ActionList:
                    var list = Catalog.FindActionList(effect.TargetId);
                    if (list?.ActionIds == null || list.ActionIds.Count == 0 ||
                        list.ActionIds.Exists(id => !PetActionCatalog.Exists(id)))
                        return false;
                    bool changed = false;
                    foreach (string id in list.ActionIds)
                    {
                        if (next.LearnedActions.Contains(id))
                            continue;
                        next.LearnedActions.Add(id);
                        changed = true;
                    }
                    if (changed)
                        learned.Add($"学会动作「{list.Label}」");
                    return true;

                case PetGrowthEffectKind.Skill:
                    var skill = Catalog.FindSkill(effect.TargetId);
                    if (skill == null)
                        return false;
                    if (!next.LearnedSkills.Contains(skill.Id))
                    {
                        next.LearnedSkills.Add(skill.Id);
                        if (skill.Kind == PetSkillKind.RemodelWallpaper && skill.ApplyWallpaperOnUnlock)
                            next.WallpaperSkillId = skill.Id;
                        learned.Add($"学会技能「{skill.Label}」");
                    }
                    return true;

                case PetGrowthEffectKind.Outfit:
                    if (effect.TargetId != VivianOutfitIds.Swimsuit || Catalog.FindForm(next.FormId)?.AllowOutfits != true)
                        return false;
                    if (!next.UnlockedOutfits.Contains(effect.TargetId))
                    {
                        next.UnlockedOutfits.Add(effect.TargetId);
                        outfit = effect.TargetId;
                        learned.Add("解锁并换上「海岸衣装」");
                    }
                    return true;

                default:
                    return false;
            }
        }

        private async UniTask<bool> CommitAsync(PetGrowthState next, string archiveId = null, string outfit = null)
        {
            _changing = true;
            var previous = State;
            string previousOutfit = null;
            bool outfitChanged = false;
            var archive = (Record: (ComputerFileRecord)null, Index: -1);

            bool TryApply()
            {
                if (!ReferenceEquals(State, previous))
                    return false;

                if (archiveId != null)
                {
                    archive = _files.TakeArchiveForPet(archiveId);
                    if (archive.Record == null)
                        return false;
                }

                previousOutfit = _petState.ActiveOutfitId;
                outfitChanged = outfit != null && outfit != previousOutfit;
                _petState.PetGrowth = next;
                if (outfitChanged)
                    _petState.ActiveOutfitId = outfit;
                return true;
            }

            void Rollback()
            {
                if (!ReferenceEquals(State, next))
                    return;

                _petState.PetGrowth = previous;
                if (outfitChanged && _petState.ActiveOutfitId == outfit)
                    _petState.ActiveOutfitId = previousOutfit;
                _files.FinishPetArchiveConsumption(archive.Record, archive.Index, committed: false);
            }

            bool committed;
            try
            {
                committed = await _petState.CommitChangeAsync("desktop pet growth", TryApply, Rollback);
            }
            finally
            {
                _changing = false;
            }

            if (committed && ReferenceEquals(State, next))
            {
                _files.FinishPetArchiveConsumption(archive.Record, archive.Index, committed: true);
                _petState.NotifyPetGrowthChanged();
                if (outfitChanged && _petState.ActiveOutfitId == outfit)
                    _petState.NotifyOutfitChanged();
            }
            return committed;
        }
    }
}
