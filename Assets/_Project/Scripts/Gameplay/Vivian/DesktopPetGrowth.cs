using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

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

        public PetGrowthState Copy() => new()
        {
            FormId = FormId,
            SpeechStyleId = SpeechStyleId,
            WallpaperSkillId = WallpaperSkillId,
            LegacyVivianActions = LegacyVivianActions,
            UnlockedForms = UnlockedForms == null ? new() : new(UnlockedForms),
            LearnedActions = LearnedActions == null ? new() : new(LearnedActions),
            LearnedSkills = LearnedSkills == null ? new() : new(LearnedSkills)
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

        public PetFeedResult(bool accepted, string message, string speech = null, IReadOnlyList<string> newActions = null)
        {
            Accepted = accepted;
            Message = message;
            Speech = speech;
            NewActions = newActions;
        }
    }

    public sealed class DesktopPetGrowth
    {
        private readonly GameSaveManager _save;
        private readonly ComputerFileSystemStore _files;
        private bool _changing;

        public DesktopPetGrowth(GameSaveManager save, ComputerFileSystemStore files)
        {
            _save = save;
            _files = files;
            Catalog = Resources.Load<DesktopPetGrowthCatalog>(DesktopPetGrowthCatalog.ResourceName)
                ?? ScriptableObject.CreateInstance<DesktopPetGrowthCatalog>();
        }

        public DesktopPetGrowthCatalog Catalog { get; }
        public PetGrowthState State => _save.PetGrowth;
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
        public bool UsesVivianDialogue => Speech == null && ActiveForm?.Mode == PetFormMode.Vivian;
        public bool KnowsAction(string id) => State.LearnedActions.Contains(id) ||
            (State.LegacyVivianActions && ActiveForm?.Mode == PetFormMode.Vivian && !id.StartsWith("pet_", StringComparison.Ordinal));

        public async UniTask<PetFeedResult> FeedAsync(ComputerFileEntry file, DesktopPackRecipePayload recipe)
        {
            if (_changing)
                return new(false, "桌宠还在处理上一次操作。");
            if (file.Kind != ComputerFileKind.Archive || recipe == null)
                return new(false, "这份压缩包没有桌宠投喂配方。");

            var previous = State;
            var next = previous.Copy();
            var learned = new List<string>();
            string speech = null;
            var effects = recipe.PetEffects;
            if (effects != null)
            {
                foreach (var effect in effects)
                {
                    if (!ApplyEffect(next, effect, learned, ref speech))
                        return new(false, "这份投喂配方有未配置或缺失的效果。");
                }
            }

            if (effects?.Count > 0 && learned.Count == 0)
                return new(false, "这份包里的内容已经学会了。");

            bool consume = recipe.ConsumeArchiveOnFeed && !file.IsBuiltIn;
            if ((consume || learned.Count > 0) && !await CommitAsync(next, consume ? file.Id : null))
                return new(false, "投喂保存失败，可以重试。");

            return new(true, learned.Count > 0 ? string.Join("、", learned) : $"已收到「{file.Name}」",
                speech ?? (Speech?.Lines?.Length > 0 || UsesVivianDialogue ? recipe.PetSpeechLine : null),
                next.LearnedActions.FindAll(id => !previous.LearnedActions.Contains(id)));
        }

        public UniTask<bool> SelectFormAsync(string id)
        {
            if (_changing || Catalog.FindForm(id)?.IsReady != true || !State.UnlockedForms.Contains(id))
                return UniTask.FromResult(false);
            if (State.FormId == id)
                return UniTask.FromResult(true);

            var next = State.Copy();
            next.FormId = id;
            return CommitAsync(next);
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

        private bool ApplyEffect(PetGrowthState next, PetGrowthEffect effect, List<string> learned, ref string speech)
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
                        learned.Add($"学会技能「{skill.Label}」");
                    }
                    return true;

                default:
                    return false;
            }
        }

        private async UniTask<bool> CommitAsync(PetGrowthState next, string archiveId = null)
        {
            _changing = true;
            var previous = State;
            var archive = (Record: (ComputerFileRecord)null, Index: -1);
            bool committed = false;
            try
            {
                if (archiveId != null)
                {
                    archive = _files.TakeArchiveForPet(archiveId);
                    if (archive.Record == null)
                        return false;
                }

                _save.PetGrowth = next;
                committed = await _save.CommitChangeAsync("desktop pet growth");
                return committed;
            }
            finally
            {
                bool sameState = ReferenceEquals(State, next);
                if (!committed && sameState)
                    _save.PetGrowth = previous;
                _changing = false;
                if (sameState)
                    _files.FinishPetArchiveConsumption(archive.Record, archive.Index, committed);
                if (committed && sameState)
                    _save.NotifyPetGrowthChanged();
            }
        }
    }
}
