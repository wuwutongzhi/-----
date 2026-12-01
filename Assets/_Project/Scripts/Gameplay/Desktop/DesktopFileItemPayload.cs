using System;
using System.Collections.Generic;
using System.ComponentModel;
using UnityEngine;
using UnityEngine.Video;
using WWItem;

namespace DesktopGame
{
    [Serializable, DisplayName("桌面文件")]
    public sealed class DesktopFileItemPayload : ItemPayload
    {
        public string Extension = ComputerFileExtensions.Zip;
        [TextArea(3, 8)] public string Text;
        public UnityEngine.Object Asset;
        public bool ConsumeOnFeed = true;
        [TextArea(2, 5)] public string FeedLine;
        public List<PetGrowthEffect> FeedEffects = new();

        public ComputerFileKind Kind => ComputerFileExtensions.ResolveKind(Extension);

        public static Type AssetTypeFor(ComputerFileKind kind) => kind switch
        {
            ComputerFileKind.Image or ComputerFileKind.Story => typeof(Sprite),
            ComputerFileKind.Video => typeof(VideoClip),
            ComputerFileKind.Model => typeof(GameObject),
            ComputerFileKind.Action => typeof(AnimationClip),
            ComputerFileKind.Material => typeof(Material),
            _ => null
        };

        public override void CollectValidationIssues(ICollection<string> issues)
        {
            if (string.IsNullOrWhiteSpace(Extension))
                issues.Add("桌面文件缺少后缀。");

            var assetType = AssetTypeFor(Kind);
            if (assetType != null && Asset != null && !assetType.IsInstanceOfType(Asset))
                issues.Add($"文件资产应为 {assetType.Name}。");

            if (Kind != ComputerFileKind.Archive || FeedEffects == null || FeedEffects.Count == 0)
                return;

            var catalog = Resources.Load<DesktopPetGrowthCatalog>(DesktopPetGrowthCatalog.ResourceName);
            if (catalog == null)
            {
                issues.Add("找不到桌宠养成内容库。");
                return;
            }

            var seen = new HashSet<(PetGrowthEffectKind Kind, string TargetId)>();
            for (int i = 0; i < FeedEffects.Count; i++)
            {
                var effect = FeedEffects[i];
                if (effect == null || ResolveEffect(catalog, effect.Kind, effect.TargetId) == null)
                    issues.Add($"第 {i + 1} 条投喂效果缺少有效目标。");
                else if (!seen.Add((effect.Kind, effect.TargetId)))
                    issues.Add($"第 {i + 1} 条投喂效果重复。");
            }
        }

        private static PetGrowthOption ResolveEffect(DesktopPetGrowthCatalog catalog, PetGrowthEffectKind kind, string id) => kind switch
        {
            PetGrowthEffectKind.Form => catalog.FindForm(id) is { IsReady: true } form ? form : null,
            PetGrowthEffectKind.SpeechStyle => catalog.FindSpeech(id),
            PetGrowthEffectKind.ActionList => catalog.FindActionList(id),
            PetGrowthEffectKind.Skill => catalog.FindSkill(id),
            _ => null
        };
    }
}
