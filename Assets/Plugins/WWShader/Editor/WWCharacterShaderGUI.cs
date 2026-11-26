using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace WWShader.Editor
{
    public sealed class WWCharacterShaderGUI : ShaderGUI
    {
        private static readonly WWLocalizedText BaseSectionTitle = new WWLocalizedText("Base Surface", "基础表面");
        private static readonly WWLocalizedText AdvancedSectionTitle = new WWLocalizedText("Advanced Options", "高级选项");

        private static readonly Dictionary<string, WWLocalizedText> SectionBeforeProperty = new Dictionary<string, WWLocalizedText>
        {
            // Cloth surface maps
            ["_UseNormalMap"] = new WWLocalizedText("Surface Maps", "表面贴图"),

            // Character_Base Body
            ["_LightWrap"] = new WWLocalizedText("Skin Subsurface", "皮肤散射与过渡"),

            // Character_Poiyomi Core & Multilayer
            ["_MinLightBrightness"] = new WWLocalizedText("Poiyomi Core Lighting", "核心光照控制"),
            ["_Shadow1Color"] = new WWLocalizedText("Multilayer Shadows", "多层卡通阴影"),
            ["_SpecularStrength"] = new WWLocalizedText("Specular & Reflections", "高光与环境反射"),

            // Feature-specific sections
            ["_SheenStrength"] = new WWLocalizedText("Fabric Sheen", "织物绒毛光泽"),
            ["_FaceSDF"] = new WWLocalizedText("Face SDF", "面部 SDF 阴影"),
            ["_StrandsAlongV"] = new WWLocalizedText("Strand Highlight", "发丝高光"),
            ["_CorneaMask"] = new WWLocalizedText("Cornea Highlight", "角膜高光"),

            // Character_Poiyomi Rim & Outline
            ["_RimColor"] = new WWLocalizedText("Rim Lighting", "边缘光"),
            ["_OutlineWidth"] = new WWLocalizedText("Outline", "描边")
        };

        private static readonly Dictionary<string, WWLocalizedText> PropertyTexts = new Dictionary<string, WWLocalizedText>
        {
            // Common basic properties (no tooltip)
            ["_BaseMap"] = new WWLocalizedText("Base Map", "基础贴图"),
            ["_BaseColor"] = new WWLocalizedText("Base Color", "基础颜色"),
            ["_Smoothness"] = new WWLocalizedText("Smoothness", "光滑度"),
            ["_UseNormalMap"] = new WWLocalizedText("Use Normal Map", "启用法线贴图"),
            ["_BumpMap"] = new WWLocalizedText("Normal Map", "法线贴图"),
            ["_BumpScale"] = new WWLocalizedText("Normal Map Strength", "法线强度"),
            ["_Metallic"] = new WWLocalizedText("Metallic", "金属度"),

            // Packed PBR Map (Cloth)
            ["_UsePackedMap"] = new WWLocalizedText(
                "Use Metallic Smoothness Map",
                "启用金属/光滑度合并贴图",
                "勾选后从下方的合并贴图读取金属度（R 通道）与光滑度（A 通道），代替单一滑杆数值。"),
            ["_MetallicGlossMap"] = new WWLocalizedText(
                "Metallic (R) and Smoothness (A)",
                "金属度(R) / 光滑度(A) 贴图",
                "通道合并贴图：R 通道控制金属度，A 通道与光滑度滑杆相乘得到最终光滑度。"),

            // Body (WWBody.shader)
            ["_LightWrap"] = new WWLocalizedText(
                "Light Wrap",
                "光照包裹",
                "让主光越过明暗交界线向背光侧柔滑包裹（模拟皮肤半透散射）；0 = 标准 PBR 漫反射。"),
            ["_TerminatorWarmth"] = new WWLocalizedText(
                "Terminator Warmth",
                "明暗交界暖色强度",
                "在明暗交界带叠加下方暖色调的强度，模拟皮肤表层红润的次表面散射感。"),
            ["_TerminatorTint"] = new WWLocalizedText(
                "Terminator Tint",
                "明暗交界染色",
                "皮肤明暗交界带的散射染色（通常偏暖红/橘粉），配合明暗交界暖色强度生效。"),

            // Cloth Sheen (WWCloth / WWPoiyomiCloth)
            ["_SheenStrength"] = new WWLocalizedText(
                "Sheen Strength",
                "织物绒毛光泽强度",
                "掠射角织物微纤维高光（Charlie BRDF）强度，金属区域会自动衰减；0 = 关闭绒毛光泽。"),
            ["_SheenColor"] = new WWLocalizedText(
                "Sheen Color",
                "绒毛光泽颜色",
                "织物绒毛高光的染色，会与底色纤维色调及光源颜色共同相乘。"),
            ["_SheenRoughness"] = new WWLocalizedText(
                "Sheen Roughness",
                "绒毛粗糙度",
                "控制织物边缘绒毛高光的扩散程度：值越小丝绒感越集中锐利，值越大越柔和雾面。"),

            // Face (WWFace / WWPoiyomiFace)
            ["_FaceSDF"] = new WWLocalizedText(
                "Face Shadow Map",
                "面部阴影贴图 (SDF)",
                "面部 SDF 阴影阈值贴图（使用 R 通道）。\n记录各像素受光的水平角度阈值，采样时会自动左右镜像；原图与镜像均接近 0（纯黑）的区域会回退到普通光照。"),
            ["_FaceSDFStrength"] = new WWLocalizedText(
                "SDF Strength",
                "SDF 混合强度",
                "SDF 面部阴影的混合权重（0 = 纯普通漫反射，1 = 完全使用 SDF 面部阴影）。\n当主光源接近垂直顶光/底光时会自动平滑回退。"),
            ["_FaceSDFSoftness"] = new WWLocalizedText(
                "Shadow Edge Softness",
                "阴影边缘柔和度",
                "SDF 明暗交界线的过渡柔和度。\n值越小阴影边缘越锐利（偏卡通硬边），值越大过渡越柔和。"),
            ["_FaceShadowTint"] = new WWLocalizedText(
                "Shadow Tint",
                "阴影染色",
                "面部进入 SDF 阴影区域时的染色与暗部提亮。\n直接控制背光面的色相倾向（如暖粉/冷紫）及暗部深度。"),
            ["_FaceRealtimeShadowStrength"] = new WWLocalizedText(
                "Receive Cast Shadows",
                "接收实时投影强度",
                "SDF 区域接收实时投射阴影（如刘海、物体投影）的强度。\n0 = 忽略外部投影以保持脸部干净，1 = 完全接收实时阴影。"),
            ["_FaceFlipSDF"] = new WWLocalizedText(
                "Reverse SDF Sides",
                "反转 SDF 左右方向",
                "反转 SDF 贴图的左右镜像判定。\n当主光从一侧照射但面部阴影出现在错误一侧时勾选此项修正。"),

            // Hair (WWHair / WWPoiyomiHair)
            ["_StrandsAlongV"] = new WWLocalizedText(
                "Strands Along V (Off = U)",
                "发丝沿 V 方向（关闭则沿 U）",
                "默认发丝走向：勾选沿 UV 的 V 方向（副切线），取消勾选沿 U 方向（切线）。\n决定头发天使环/各向异性高光带的横纵方向。"),
            ["_StrandDirectionMap"] = new WWLocalizedText(
                "Strand Direction Map",
                "发丝方向覆写贴图",
                "局部发丝方向覆写贴图（使用 R 通道）。\n纯黑（≤0.25）沿用默认走向；中灰（0.25~0.75）强制沿 +U 切线；纯白（>0.75）强制沿 -U 切线，用于修正局部发束 UV 方向不一致的区域。"),
            ["_AnisoNoiseMap"] = new WWLocalizedText(
                "Highlight Jitter Map",
                "高光抖动噪波图",
                "发丝高光锯齿/抖动噪波贴图（使用 R 通道），让整齐的天使环沿发束呈现自然的参差起伏。"),
            ["_AnisoNoiseStrength"] = new WWLocalizedText(
                "Jitter Offset Strength",
                "抖动偏移强度",
                "噪波贴图对高光带上下偏移的影响幅度；0 = 平直圆环，增大可拉出更明显的发丝锯齿感。"),
            ["_HighlightColor"] = new WWLocalizedText(
                "Highlight Color",
                "主高光颜色",
                "发丝各向异性高光带的颜色（会与光源颜色相乘）。"),
            ["_HighlightStrength"] = new WWLocalizedText(
                "Highlight Strength",
                "主高光强度",
                "发丝各向异性高光带的亮度强度（0 = 关闭高光带）。"),
            ["_HighlightWidth"] = new WWLocalizedText(
                "Highlight Width",
                "主高光宽度",
                "发丝高光带的宽度。\n值越小高光带越细锐集中，值越大越宽阔柔和。"),
            ["_HighlightShift"] = new WWLocalizedText(
                "Highlight Shift",
                "主高光位置偏移",
                "沿法线方向偏移发丝高光带的位置。\n调节正负值可将头发高光（天使环）沿发束上下移动。"),
            ["_HighlightEdge"] = new WWLocalizedText(
                "Stylized Edge",
                "卡通裁切阈值",
                "将高斯高光带裁切为卡通色块的阈值；值越大天使环越窄、亮块越集中。"),
            ["_HighlightBlur"] = new WWLocalizedText(
                "Stylized Blur",
                "卡通边缘柔度",
                "天使环卡通裁切边缘的过渡宽窄：值越小越硬朗赛璐璐，值越大越柔和渐变。"),
            ["_Highlight2Color"] = new WWLocalizedText(
                "Secondary Highlight Color",
                "次级高光颜色",
                "第二层辅助天使环高光的颜色，用于丰富发丝层次感。"),
            ["_Highlight2Strength"] = new WWLocalizedText(
                "Secondary Strength",
                "次级高光强度",
                "第二层辅助天使环高光的强度（0 = 关闭次级高光）。"),
            ["_Highlight2Width"] = new WWLocalizedText(
                "Secondary Width",
                "次级高光宽度",
                "第二层辅助天使环高光带的宽度。"),
            ["_Highlight2Shift"] = new WWLocalizedText(
                "Secondary Shift",
                "次级高光偏移",
                "第二层辅助高光带沿法线方向的上下偏移，常与主高光错开分布。"),
            ["_AnisoHideInShadow"] = new WWLocalizedText(
                "Hide Highlight In Shadow",
                "阴影中隐藏高光",
                "控制头发进入阴影后压暗天使环高光的程度（0 = 暗部照常发光，1 = 仅在受光面显示）。"),

            // Eye (WWEye / WWPoiyomiEye)
            ["_CorneaMask"] = new WWLocalizedText(
                "Cornea Mask",
                "角膜高光遮罩",
                "角膜高光遮罩贴图（使用 R 通道）。\n白色区域显示角膜高光（通常为虹膜/瞳孔），黑色区域屏蔽高光（如眼白）。"),
            ["_CorneaHighlightColor"] = new WWLocalizedText(
                "Highlight Color",
                "高光颜色",
                "角膜高光点的颜色（会与光源颜色相乘）。"),
            ["_CorneaHighlightStrength"] = new WWLocalizedText(
                "Highlight Strength",
                "高光强度",
                "角膜高光的亮度强度（0 = 关闭角膜高光）。"),
            ["_CorneaHighlightSize"] = new WWLocalizedText(
                "Highlight Size",
                "高光大小",
                "角膜高光点的大小。\n值越小高光越锐利聚点，值越大光斑越扩散。"),
            ["_CorneaCurvature"] = new WWLocalizedText(
                "Cornea Curvature",
                "角膜虚拟曲率",
                "模拟角膜向外凸起的虚拟曲率（不影响底层虹膜漫反射）。\n0 = 直接使用模型法线；增大可让平坦眼球也呈现凸面角膜的高光滑动感。"),
            ["_CorneaCenterUV"] = new WWLocalizedText(
                "Cornea Center (UV)",
                "角膜中心 (UV)",
                "虚拟凸面角膜的 UV 中心坐标（仅使用 X、Y 分量）。\n需配合角膜虚拟曲率 > 0 生效，应设为虹膜/瞳孔在贴图中的 UV 中心。"),

            // Poiyomi Core Lighting
            ["_MinLightBrightness"] = new WWLocalizedText(
                "Min Light Brightness",
                "最低光照保底亮度",
                "限制最暗场景下的光照下限，防止角色在背光或暗室中完全死黑。"),
            ["_LightBrightnessCap"] = new WWLocalizedText(
                "Light Brightness Cap",
                "光照亮度上限",
                "按比例钳制综合直光亮度上限（保留色相），防止强光下皮肤或白衣过曝死白；0 = 不限制。"),
            ["_IgnoreAmbientInShadow"] = new WWLocalizedText(
                "Ignore Ambient In Shadow",
                "暗部屏蔽环境光污染",
                "控制阴影侧改用纯净主光而非灰暗环境光（SH）的比例，避免场景环境色把卡通阴影染脏发灰。"),
            ["_ReceiveShadowStrength"] = new WWLocalizedText(
                "Receive Cast Shadows",
                "接收实时投影强度",
                "外部物体或自身投射的实时阴影对当前材质的影响权重（0 = 忽略投影，1 = 完全接收）。"),

            // Poiyomi Multilayer Shadows
            ["_Shadow1Color"] = new WWLocalizedText(
                "1st Shadow Color",
                "一阶阴影颜色",
                "主明暗交界（第一层阴影）的乘法染色，建议使用偏暖/偏冷的高饱和色以保持画面通透。"),
            ["_Shadow1Border"] = new WWLocalizedText(
                "1st Shadow Border",
                "一阶阴影边界",
                "第一层阴影切入的光照阈值（0~1），值越大阴影覆盖范围越广。"),
            ["_Shadow1Blur"] = new WWLocalizedText(
                "1st Shadow Blur",
                "一阶阴影羽化",
                "第一层阴影边缘的柔和过渡宽度：值越小越偏硬边赛璐璐，值越大越柔和。"),
            ["_Shadow2Color"] = new WWLocalizedText(
                "2nd Shadow Color",
                "二阶深阴影颜色",
                "深阴影区域（第二层阴影）叠加的染色，与一阶阴影叠乘形成丰富的暗部层次。"),
            ["_Shadow2Border"] = new WWLocalizedText(
                "2nd Shadow Border",
                "二阶阴影边界",
                "第二层深阴影切入的光照阈值，通常应小于一阶阴影边界。"),
            ["_Shadow2Blur"] = new WWLocalizedText(
                "2nd Shadow Blur",
                "二阶阴影羽化",
                "第二层深阴影边缘的柔和过渡宽度。"),
            ["_ShadowBorderColor"] = new WWLocalizedText(
                "Terminator Border Color",
                "交界带镶边颜色",
                "紧贴一阶明暗交界线生成的彩色过渡带（模拟皮肤血色 SSS 或风格化暖边）。"),
            ["_ShadowBorderRange"] = new WWLocalizedText(
                "Terminator Border Range",
                "交界带镶边宽度",
                "明暗交界彩色过渡带的宽度（0 = 关闭交界带染色）。"),

            // Poiyomi Specular & Reflections
            ["_SpecularStrength"] = new WWLocalizedText(
                "Specular Strength",
                "高光强度",
                "GGX 直接光高光的亮度倍率（0 = 关闭高光，适合皮革、金属扣、眼角膜等增亮）。"),
            ["_ReflectionStrength"] = new WWLocalizedText(
                "Environment Reflection",
                "环境反射强度",
                "采样反射探针/天空盒的高光环境反射权重，用于增强金属、漆皮或湿润眼球的质感。"),

            // Poiyomi Rim Lighting
            ["_RimColor"] = new WWLocalizedText(
                "Rim Color & Strength",
                "边缘光颜色与强度",
                "RGB 控制边缘光色相，Alpha（A 通道）直接作为边缘光总强度（A = 0 关闭边缘光）。"),
            ["_RimBorder"] = new WWLocalizedText(
                "Rim Border",
                "边缘光范围阈值",
                "菲涅尔边缘光切入的阈值，值越小边缘光覆盖面越宽，值越大越贴近轮廓边缘。"),
            ["_RimBlur"] = new WWLocalizedText(
                "Rim Blur",
                "边缘光羽化",
                "边缘光内侧的柔和过渡宽度。"),
            ["_RimFresnelPower"] = new WWLocalizedText(
                "Rim Fresnel Power",
                "菲涅尔锐度",
                "控制边缘光向轮廓边缘收束的指数次幂，值越大边缘光越细越集中于掠射角。"),
            ["_RimDirStrength"] = new WWLocalizedText(
                "Rim Light Direction Mask",
                "边缘光光源方向约束",
                "让边缘光集中在朝向主光源的一侧（0 = 全周 360° 泛光，1 = 仅受光侧出现）。"),
            ["_RimShadowMask"] = new WWLocalizedText(
                "Rim Hide In Shadow",
                "阴影中隐藏边缘光",
                "进入阴影区域后压暗边缘光的程度，防止背光暗处边缘光过于突兀。"),
            ["_RimMainStrength"] = new WWLocalizedText(
                "Rim Base Color Mix",
                "边缘光混合底色",
                "让边缘光混入基础贴图固有色的比例，使边缘光与材质色彩融合更自然。"),

            // Poiyomi Outline
            ["_OutlineWidth"] = new WWLocalizedText(
                "Outline Size",
                "描边粗细",
                "沿法线外扩的描边宽度（1.0 约等于 1 厘米，0.1 约 1 毫米；设为 0 自动隐藏描边）。"),
            ["_OutlineColor"] = new WWLocalizedText(
                "Outline Color",
                "描边颜色",
                "描边的基础色相，会与下方底色混合及受光程度共同决定最终颜色。"),
            ["_OutlineTintMix"] = new WWLocalizedText(
                "Outline Base Color Mix",
                "描边混合底色",
                "将基础贴图颜色乘入描边的比例（0 = 纯描边色，1 = 随部位底色自适应变色）。"),
            ["_OutlineLit"] = new WWLocalizedText(
                "Outline Receive Lighting",
                "描边受光程度",
                "描边受场景主光与环境光影响的程度（0 = 固定纯色，1 = 随光照变亮变暗）。"),
            ["_OutlineDistanceScale"] = new WWLocalizedText(
                "Outline Distance Scale",
                "描边距离补偿",
                "随相机距离拉远自动增宽描边的比例，避免远景描边断裂消失。"),
            ["_OutlineMaxDistance"] = new WWLocalizedText(
                "Outline Max Distance",
                "距离补偿上限 (m)",
                "描边随相机距离放大的最大生效距离（米），超过后不再继续加粗。")
        };

        public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] properties)
        {
            WWShaderLocalization.DrawLanguageSelector();
            WWShaderLanguage language = WWShaderLocalization.CurrentLanguage;

            materialEditor.SetDefaultGUIWidths();
            WWShaderLocalization.DrawSectionHeader(BaseSectionTitle);

            for (int i = 0; i < properties.Length; i++)
            {
                MaterialProperty prop = properties[i];
                if ((prop.propertyFlags & ShaderPropertyFlags.HideInInspector) != 0)
                    continue;

                if (SectionBeforeProperty.TryGetValue(prop.name, out WWLocalizedText sectionTitle))
                    WWShaderLocalization.DrawSectionHeader(sectionTitle);

                GUIContent label = PropertyTexts.TryGetValue(prop.name, out WWLocalizedText text)
                    ? text.ToGUIContent(language)
                    : new GUIContent(prop.displayName);

                materialEditor.ShaderProperty(prop, label);
            }

            WWShaderLocalization.DrawSectionHeader(AdvancedSectionTitle);
            materialEditor.RenderQueueField();
            materialEditor.EnableInstancingField();
            materialEditor.DoubleSidedGIField();
        }
    }
}
