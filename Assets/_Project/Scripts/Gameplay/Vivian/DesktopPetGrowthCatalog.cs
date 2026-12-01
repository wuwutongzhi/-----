using System;
using System.Collections.Generic;
using UnityEngine;

namespace DesktopGame
{
    public enum PetGrowthEffectKind { Form, SpeechStyle, ActionList, Skill }
    public enum PetFormMode { PixelBlock, PixelPerson, Vivian, Prefab }
    public enum PetSkillKind { MakeNumberGame, RemodelWallpaper }

    [Serializable]
    public sealed class PetGrowthEffect
    {
        public PetGrowthEffectKind Kind;
        public string TargetId;
    }

    [Serializable]
    public abstract class PetGrowthOption
    {
        public string Id;
        public string Label;
    }

    [Serializable]
    public sealed class PetFormAction
    {
        public string ActionId;
        public string AnimatorTrigger;
    }

    [Serializable]
    public sealed class PetFormOption : PetGrowthOption
    {
        public PetFormMode Mode;
        public GameObject Prefab;
        [Min(0.01f)] public float Scale = 1;
        [Tooltip("自定义 Prefab 的点击框尺寸，单位为舞台本地坐标。")]
        public Vector2 Bounds = new(1, 2);
        public List<PetFormAction> Actions = new();

        public bool IsReady => Mode != PetFormMode.Prefab || Prefab != null;
    }

    [Serializable]
    public sealed class PetSpeechOption : PetGrowthOption
    {
        public string Speaker = "薇薇安";
        [TextArea(1, 3)] public string[] Lines;
        [TextArea(1, 3)] public string LearnedLine;
    }

    [Serializable]
    public sealed class PetActionListOption : PetGrowthOption
    {
        public List<string> ActionIds = new();
    }

    [Serializable]
    public sealed class PetSkillOption : PetGrowthOption
    {
        public PetSkillKind Kind;
        public Texture2D Wallpaper;
        public Color WallpaperTint = Color.white;
        [Min(1)] public int GameRounds = 3;
        [TextArea(1, 3)] public string ResultLine;
    }

    [CreateAssetMenu(fileName = "DesktopPetGrowthCatalog", menuName = "DesktopGame/桌宠养成内容")]
    public sealed class DesktopPetGrowthCatalog : ScriptableObject
    {
        public const string BlockId = "pixel_block";
        public const string PixelId = "pixel_person";
        public const string VivianId = "vivian_3d";
        public const string ResourceName = "DesktopPetGrowthCatalog";

        public List<PetFormOption> Forms = new()
        {
            new() { Id = BlockId, Label = "像素块", Mode = PetFormMode.PixelBlock },
            new() { Id = PixelId, Label = "像素人形", Mode = PetFormMode.PixelPerson },
            new() { Id = VivianId, Label = "3D 薇薇安", Mode = PetFormMode.Vivian }
        };

        public List<PetSpeechOption> SpeechStyles = new()
        {
            new() { Id = "silent", Label = "沉默" },
            new()
            {
                Id = "first_words", Label = "正在学说话", LearnedLine = "……在吗？",
                Lines = new[] { "我刚才叫对了吗？", "这个字我记住了。", "你还在呀。" }
            },
            new()
            {
                Id = "curious", Label = "好奇活泼", LearnedLine = "让我猜猜，这里面装的是什么？",
                Lines = new[] { "桌面上还有我没见过的东西吗？", "我又想试试刚才学的动作！", "咦，你在整理什么？" }
            }
        };

        public List<PetActionListOption> ActionLists = new()
        {
            new() { Id = "rhythm", Label = "像素节拍（摇摆、跳一下）", ActionIds = new() { "pet_sway", "pet_hop" } },
            new() { Id = "greeting", Label = "招呼动作（挥手、开心站姿）", ActionIds = new() { "pet_wave", "pose_happy" } },
            new() { Id = "vivian_basics", Label = "薇薇安基础动作", ActionIds = new(PetActionCatalog.DefaultSlotIds) }
        };

        public List<PetSkillOption> Skills = new()
        {
            new() { Id = "make_number_game", Label = "做游戏 · 数列侦探", Kind = PetSkillKind.MakeNumberGame },
            new()
            {
                Id = "remodel_night", Label = "改造桌面 · 夜色壁纸", Kind = PetSkillKind.RemodelWallpaper,
                WallpaperTint = new Color(0.46f, 0.62f, 0.85f), ResultLine = "换成夜色了。想换回去的话，再找我就好。"
            }
        };

        public PetFormOption FindForm(string id) => Find(Forms, id);
        public PetSpeechOption FindSpeech(string id) => Find(SpeechStyles, id);
        public PetActionListOption FindActionList(string id) => Find(ActionLists, id);
        public PetSkillOption FindSkill(string id) => Find(Skills, id);

        private static T Find<T>(List<T> options, string id) where T : PetGrowthOption =>
            string.IsNullOrEmpty(id) ? null : options.Find(option => option != null && option.Id == id);
    }
}
