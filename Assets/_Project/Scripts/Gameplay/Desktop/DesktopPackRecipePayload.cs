using System;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;
using WWCraft;

namespace DesktopGame
{
    /// <summary>
    /// DesktopGame-specific payload attached to a WWCraft CraftRecipe via [SerializeReference].
    /// Only holds packing metadata; pet reactions are decoupled and resolved solely by the produced .zip item.
    /// </summary>
    [MovedFrom(false, "DesktopGame", "Assembly-CSharp", "DesktopPackRecipePayload")]
    [Serializable]
    public sealed class DesktopPackRecipePayload : CraftRecipePayload
    {
        [Header("压缩包输出设置")]
        [Tooltip("留空时默认沿用产物物品名称或被打包文件夹的名称（如 文件夹.zip）。")]
        public string OutputBaseName = string.Empty;

        [Tooltip("勾选后，打包成功会删除原用户文件夹（内置文件夹不会被删除）。")]
        public bool ConsumeSourceFolder;
    }
}
