using System.Collections.Generic;

namespace DesktopGame
{
    public enum PetActionKind
    {
        Body,
        Facial,
        Rotate90,
        FaceFront,
        ToggleAutoSpin,
        Dismiss,
        Pixel
    }

    public readonly struct PetActionDefinition
    {
        public readonly string Id;
        public readonly string WheelLabel;
        public readonly string PickerLabel;
        public readonly PetActionKind Kind;
        public readonly string ClipId;

        public PetActionDefinition(
            string id,
            string wheelLabel,
            string pickerLabel,
            PetActionKind kind,
            string clipId = null)
        {
            Id = id;
            WheelLabel = wheelLabel;
            PickerLabel = pickerLabel;
            Kind = kind;
            ClipId = clipId;
        }
    }

    public static class PetActionCatalog
    {
        public const int RadialSlotCount = 6;

        public static readonly string[] DefaultSlotIds =
        {
            "ui_mainpage",
            "ui_select_loop",
            "ui_detail",
            "ui_skill",
            "ui_gacha_loop",
            "maincity_idle"
        };

        public static readonly string[] SlotPositionNames =
        {
            "1 · 顶部左",
            "2 · 顶部右",
            "3 · 右上",
            "4 · 右下",
            "5 · 底部右",
            "6 · 底部左"
        };

        public static readonly PetActionDefinition[] All =
        {
            // Vivian Native UI & Gacha Showcase Poses (Layer 0 ONLY)
            new("ui_mainpage", "主页待机", "UI · 主页待机 (MainPage)", PetActionKind.Body, VivianCharacterController.UiMainPageId),
            new("ui_select_loop", "选人待机", "UI · 选人待机", PetActionKind.Body, VivianCharacterController.UiSelectLoopId),
            new("ui_detail", "详情姿态", "UI · 详情页 (Detail)", PetActionKind.Body, VivianCharacterController.UiDetailId),
            new("ui_equipment", "装备姿态", "UI · 装备页 (Equipment)", PetActionKind.Body, VivianCharacterController.UiEquipmentId),
            new("ui_skill", "技能姿态", "UI · 技能页 (Skill)", PetActionKind.Body, VivianCharacterController.UiSkillId),
            new("ui_gacha_loop", "抽卡待机", "抽卡 · 招牌待机", PetActionKind.Body, VivianCharacterController.UiGachaLoopId),
            new("maincity_idle", "主城待机", "主城 · 日常待机", PetActionKind.Body, VivianCharacterController.MainCityIdleId),

            // Vivian Native Galgame Body Loops (Layer 0 ONLY)
            new("pose_happy", "开心站姿", "剧情 · 开心站姿", PetActionKind.Body, VivianCharacterController.BodyHappyId),
            new("pose_think", "思考站姿", "剧情 · 思考站姿", PetActionKind.Body, VivianCharacterController.BodyThinkId),
            new("pose_excited_a", "特别姿态 A", "剧情 · 特别姿态 A", PetActionKind.Body, VivianCharacterController.BodyExcitedAId),
            new("pose_excited_b", "特别姿态 B", "剧情 · 特别姿态 B", PetActionKind.Body, VivianCharacterController.BodyExcitedBId),
            new("gal_shy", "害羞站姿", "剧情 · 害羞站姿", PetActionKind.Body, "gal_shy"),

            // Facial Clips (Layer 1 ONLY — never overrides Body Layer 0)
            new("expr_none", "原版表情", "表情 · 跟随动作原版 (自带眨眼)", PetActionKind.Facial, VivianCharacterController.FacialNoneId),
            new("expr_idle", "待机表情", "表情 · Idle (待机)", PetActionKind.Facial, VivianCharacterController.FacialIdleId),
            new("expr_happy", "开心表情", "表情 · Happy (开心)", PetActionKind.Facial, VivianCharacterController.FacialHappyId),
            new("expr_shy", "害羞表情", "表情 · Shy (害羞)", PetActionKind.Facial, VivianCharacterController.FacialShyId),
            new("expr_surprise", "惊讶表情", "表情 · Surprise (惊讶)", PetActionKind.Facial, VivianCharacterController.FacialSurpriseId),
            new("expr_think", "思考表情", "表情 · Think (思考)", PetActionKind.Facial, VivianCharacterController.FacialThinkId),
            new("expr_special", "特别表情", "表情 · Special (特别)", PetActionKind.Facial, VivianCharacterController.FacialSpecialId),
            new("expr_sad", "难过表情", "表情 · Sad (难过)", PetActionKind.Facial, VivianCharacterController.FacialSadId),
            new("expr_angry", "生气表情", "表情 · Angry (生气)", PetActionKind.Facial, VivianCharacterController.FacialAngryId),

            // Utility Controls
            new("util_rotate90", "旋转 90°", "控制 · 旋转 90°", PetActionKind.Rotate90),
            new("util_face_front", "面向正面", "控制 · 面向正面", PetActionKind.FaceFront),
            new("util_auto_spin", "自动旋转", "控制 · 开关自动旋转", PetActionKind.ToggleAutoSpin),
            new("util_dismiss", "收起桌宠", "控制 · 收起桌宠", PetActionKind.Dismiss),

            new("pet_sway", "摇摆", "摇摆", PetActionKind.Pixel),
            new("pet_hop", "跳一下", "跳一下", PetActionKind.Pixel),
            new("pet_wave", "挥手", "挥手", PetActionKind.Pixel)
        };

        private static Dictionary<string, PetActionDefinition> _lookup;

        public static PetActionDefinition GetOrDefault(string actionId)
        {
            EnsureLookup();
            if (!string.IsNullOrEmpty(actionId) && _lookup.TryGetValue(actionId, out var def))
                return def;
            return All[0];
        }

        public static bool Exists(string actionId)
        {
            EnsureLookup();
            return !string.IsNullOrEmpty(actionId) && _lookup.ContainsKey(actionId);
        }

        public static string[] NormalizeSlots(IReadOnlyList<string> rawSlots)
        {
            var result = new string[RadialSlotCount];
            for (int i = 0; i < RadialSlotCount; i++)
            {
                string candidate = rawSlots != null && i < rawSlots.Count ? rawSlots[i] : null;
                result[i] = Exists(candidate) ? candidate : DefaultSlotIds[i];
            }
            return result;
        }

        private static void EnsureLookup()
        {
            if (_lookup != null)
                return;
            _lookup = new Dictionary<string, PetActionDefinition>(All.Length);
            for (int i = 0; i < All.Length; i++)
                _lookup[All[i].Id] = All[i];
        }
    }
}
