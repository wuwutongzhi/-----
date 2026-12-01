using System;
using System.Collections.Generic;
using UnityEngine;
using WWCraft;

namespace DesktopGame
{
    /// <summary>
    /// DesktopGame-specific payload attached to a WWCraft CraftRecipe via [SerializeReference].
    /// Keeps WWCraft completely decoupled from Vivian pet animations and .zip archive logic.
    /// </summary>
    [Serializable]
    public sealed class DesktopPackRecipePayload : CraftRecipePayload
    {
        [Header("压缩包输出设置")]
        [Tooltip("留空时默认沿用被打包文件夹的名称（如 文件夹.zip）。")]
        public string OutputBaseName = string.Empty;

        [Tooltip("勾选后，打包成功会删除原用户文件夹（内置文件夹不会被删除）。")]
        public bool ConsumeSourceFolder;

        [Header("喂给桌宠后的反馈")]
        [Tooltip("勾选后，喂给桌宠后会消耗该压缩包。")]
        public bool ConsumeArchiveOnFeed = true;

        public List<PetGrowthEffect> PetEffects = new();

        [TextArea(2, 4)]
        public string PetSpeechLine = "哇，这是你亲手整理打包好的压缩包吗？谢谢你，我好好收下啦~";

        [Tooltip("对应 VivianAnimationLibrary 中的动作 ID（留空保持当前动作）。")]
        public string PetBodyClipId = VivianCharacterController.BodyHappyId;

        [Tooltip("对应 VivianAnimationLibrary 中的表情 ID（留空保持当前表情）。")]
        public string PetFacialClipId = VivianCharacterController.FacialHappyId;
    }
}
