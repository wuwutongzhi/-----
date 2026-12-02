using System.Collections.Generic;
using UnityEngine;
using WWDialogue;
using WWDialogue.Editor;

namespace DesktopGame.Editor
{
    /// <summary>
    /// Teaches WWDialogue Editor how to one-click sync Vivian's Animancer facial expressions & body poses
    /// straight from VivianAnimationLibrary (or any Vivian Prefab).
    /// </summary>
    public sealed class VivianDialogueKeySyncProvider : IDialogueKeySyncProvider
    {
        public int Order => 10;
        public string ProviderName => "Vivian Animancer Library";

        public bool CanSync(Object source) => ResolveLibrary(source) != null;

        public bool TryExtractKeys(Object source, List<DialogueKeyPreset> expressions, List<DialogueKeyPreset> actions, out string summary)
        {
            var library = ResolveLibrary(source);
            if (!library)
            {
                summary = "未找到 VivianAnimationLibrary。";
                return false;
            }

            expressions.Add(new DialogueKeyPreset(VivianCharacterController.FacialNoneId, "跟随动作原版 (none)"));
            if (library.FacialClips != null)
            {
                foreach (var entry in library.FacialClips)
                {
                    if (entry != null && !string.IsNullOrWhiteSpace(entry.Id))
                        expressions.Add(new DialogueKeyPreset(entry.Id, entry.DisplayName));
                }
            }

            if (library.BodyClips != null)
            {
                foreach (var entry in library.BodyClips)
                {
                    if (entry != null && !string.IsNullOrWhiteSpace(entry.Id))
                        actions.Add(new DialogueKeyPreset(entry.Id, entry.DisplayName));
                }
            }

            summary = $"已从「{library.name}」同步 {expressions.Count} 个表情和 {actions.Count} 个动作。";
            return true;
        }

        private static VivianAnimationLibrary ResolveLibrary(Object source)
        {
            if (source is VivianAnimationLibrary lib)
                return lib;

            if (source is GameObject go)
            {
                var controller = go.GetComponentInChildren<VivianCharacterController>(true);
                if (controller != null && controller.Library != null)
                    return controller.Library;
            }

            return null;
        }
    }
}
