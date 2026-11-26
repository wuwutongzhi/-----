using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace WWShader.Editor
{
    public sealed class WWZZZShaderGUI : ShaderGUI
    {
        private static readonly WWLocalizedText BaseHeader = new WWLocalizedText("Base Surface", "基础表面");
        private static readonly WWLocalizedText ShadingSpecularHeader = new WWLocalizedText("Shading & Specular", "光照与高光");
        private static readonly WWLocalizedText AdvancedHeader = new WWLocalizedText("Advanced Options", "高级渲染选项");

        private static readonly Dictionary<string, WWLocalizedText> SectionBeforeProperty = new Dictionary<string, WWLocalizedText>
        {
            ["_UseStandardMaps"] = new WWLocalizedText("Standard PBR Maps (General)", "标准贴图模式 (通用)"),
            ["_UseNativeMaps"] = new WWLocalizedText("ZZZ Native Maps (N / M / A)", "绝区零原生贴图模式 (N / M / A)"),
            ["_AlbedoSmoothness"] = new WWLocalizedText("ZZZ 7-Band Toon Shadow (PS1119)", "绝区零七档卡通阴影 (PS1119)"),
            ["_ShallowColor"] = new WWLocalizedText("Shadow Palette & Tints", "阴影色板与染色"),
            ["_PostFrontTint"] = new WWLocalizedText("Post & Ambient Tints", "分档染色与环境补光"),
            ["_Metallic"] = new WWLocalizedText("Specular & Metallic", "高光与金属度"),
            ["_UseMatCap"] = new WWLocalizedText("MatCap & PS1119 Emission", "MatCap 与自发光"),
            ["_StrandsAlongV"] = new WWLocalizedText("Head-Sphere & Strand Angel Ring", "头球法线与发丝天使环"),
            ["_HairEyeThroughStrength"] = new WWLocalizedText("Eye-Through-Hair (Face Layers)", "刘海透眼效果"),
            ["_FaceSDF"] = new WWLocalizedText("Face SDF / Lightmap (VS22 / PS261)", "面部 SDF / 光照图"),
            ["_NoseLineStrength"] = new WWLocalizedText("View-Driven Nose Line (nose_hsv)", "视角动态鼻梁线"),
            ["_UseEyeLut"] = new WWLocalizedText("ZZZ 16x16 Eye Color LUT (PS14)", "绝区零 16x16 眼睛查色表"),
            ["_CorneaMask"] = new WWLocalizedText("Cornea Highlight (Standard)", "角膜高光 (标准模式)"),
            ["_FeatureThroughAlpha"] = new WWLocalizedText("Eye-Through-Hair & LUT", "透眼与角色 LUT"),
            ["_RimSurfaceEnable"] = new WWLocalizedText("Screen-Space Depth Rim & LUT (PS26)", "屏幕空间深度边缘光与 LUT"),
            ["_OutlineWidth"] = new WWLocalizedText("Outline (VS4 / PS12 HSV)", "外扩描边 (PS12 自适应色相)"),
            ["_Length"] = new WWLocalizedText("Stencil Hair Shadow Projection", "刘海投影偏移设置"),
            ["_ApplyCharacterLut"] = new WWLocalizedText("Inline Character LUT", "片元内 32³ 角色 LUT"),
            ["_TopColor"] = new WWLocalizedText("Showcase Skybox", "展示厅背景天空盒")
        };

        private static readonly Dictionary<string, WWLocalizedText> PropertyTexts = new Dictionary<string, WWLocalizedText>
        {
            // Base surface (basic properties: no tooltip)
            ["_BaseMap"] = new WWLocalizedText("Base Map (D)", "基础底色贴图 (D)"),
            ["_BaseColor"] = new WWLocalizedText("Base Color", "基础颜色"),
            ["_CullMode"] = new WWLocalizedText("Cull Mode", "背面剔除"),
            ["_ZWrite"] = new WWLocalizedText("ZWrite", "写入深度 (ZWrite)"),
            ["_BumpMap"] = new WWLocalizedText("Normal Map", "法线贴图"),
            ["_BumpScale"] = new WWLocalizedText("Normal Strength", "法线强度"),
            ["_Metallic"] = new WWLocalizedText("Metallic", "金属度"),
            ["_Smoothness"] = new WWLocalizedText("Smoothness", "光滑度"),
            ["_SpecularColor"] = new WWLocalizedText("Specular Color", "高光颜色"),

            // Blend / Alpha / Backface
            ["_UseBackfaceUV"] = new WWLocalizedText(
                "Use UV2 On Backface (Double-Sided)",
                "背面使用 UV2（双面材质）",
                "双面渲染时让模型背面采样 UV2（而非 UV0），用于绝区零双面服装正反不同贴图的模型。"),
            ["_SrcBlend"] = new WWLocalizedText(
                "Src Blend",
                "源混合因子",
                "混合模式源因子（不透明或预乘透明通常为 One，常规半透明为 SrcAlpha）。"),
            ["_DstBlend"] = new WWLocalizedText(
                "Dst Blend",
                "目标混合因子",
                "混合模式目标因子（不透明为 Zero，半透明叠底为 OneMinusSrcAlpha）。"),
            ["_AlphaClip"] = new WWLocalizedText(
                "Alpha Clip (0 = Off)",
                "透明裁切阈值（0 = 关闭）",
                "像素 Alpha 低于此值时丢弃片元，设为 0 关闭裁切。"),
            ["_AlphaCutoff"] = new WWLocalizedText(
                "Alpha Cutoff",
                "透明裁切阈值",
                "遮罩贴图 Alpha 低于此值的发丝区域不投射刘海投影。"),
            ["_ShadowStrength"] = new WWLocalizedText(
                "Projected Shadow Strength",
                "刘海投影强度",
                "写入屏幕空间刘海投影遮罩（_ZZZHairShadowMaskTex）的强度倍率。"),

            // Standard & Native Maps
            ["_UseStandardMaps"] = new WWLocalizedText(
                "Use Standard PBR Maps",
                "启用标准法线/金属贴图",
                "适用于普通 PBR 资产（非绝区零原版拆包贴图），启用后采样下方标准法线与金属光滑度贴图。"),
            ["_MetallicGlossMap"] = new WWLocalizedText(
                "Metallic (R) Smoothness (A)",
                "金属度(R) / 光滑度(A) 贴图",
                "标准模式下的合并贴图：R 通道控制金属度，A 通道与光滑度参数相乘。"),
            ["_UseNativeMaps"] = new WWLocalizedText(
                "Use ZZZ Native Maps (N / M / A)",
                "启用绝区零原生贴图 (N / M / A)",
                "启用绝区零原生通道打包贴图：N 存法线与阴影偏置，M 存材质 ID/金属/高光，A 存辅助遮罩/透光率/透明通道。"),
            ["_LightTex"] = new WWLocalizedText(
                "ZZZ Light/Normal Map (N)",
                "绝区零法线/阴影偏置图 (N)",
                "绝区零 N 贴图：RG 通道存储切线空间 XY 法线，B 通道存储明暗交界阴影偏置（用于手绘阴影修正）。"),
            ["_OtherDataTex"] = new WWLocalizedText(
                "ZZZ Material ID / Metal / Spec (M)",
                "绝区零材质 ID / 金属 / 高光图 (M)",
                "绝区零 M 贴图：R 通道划分 5 组材质 ID 槽位（0~4），G 通道存金属度，B 通道存高光遮罩。"),
            ["_OtherDataTex2"] = new WWLocalizedText(
                "ZZZ Aux Map (A)",
                "绝区零辅助贴图 (A)",
                "绝区零 A 贴图：身体材质中用于边缘光/MatCap/自发光遮罩，头发中用于透眼透光率，半透明材质中 R 通道作为透明度。"),
            ["_AlphaScale"] = new WWLocalizedText(
                "Opacity Scale",
                "整体不透明度",
                "半透明材质最终透明度的缩放系数（1 = 保持贴图原透明度，越小越通透）。"),
            ["_SkinMatId"] = new WWLocalizedText(
                "ZZZ Skin Material ID (0-4, 5=None)",
                "皮肤材质 ID 槽位 (0-4, 5=无)",
                "原生贴图模式下指定哪个 M.R 材质槽位代表皮肤（0~4），该槽位会启用皮肤柔和边缘光与 SSS；设为 5 表示无皮肤区域。"),
            ["_IsSkinMaterial"] = new WWLocalizedText(
                "Is Skin Surface (Standard Mode)",
                "标记为皮肤材质（标准模式）",
                "标准贴图模式下将整个材质标记为皮肤，从而在后处理边缘光中启用更柔和的 32-tap 皮肤边缘光与肤色响应。"),
            ["_ShadowBiasScale"] = new WWLocalizedText(
                "N.B Shadow Bias Scale",
                "N 图 B 通道阴影偏置倍率",
                "缩放 N 贴图 B 通道对明暗交界的偏移影响，0 = 忽略手绘阴影偏置。"),
            ["_MipBias"] = new WWLocalizedText(
                "Texture Mip Bias",
                "贴图 Mip 偏移",
                "调整贴图采样的 Mipmap 层级偏移：负值更锐利清晰（可能略增闪烁），正值更柔和。"),

            // 7-Band Toon Shadow
            ["_AlbedoSmoothness"] = new WWLocalizedText(
                "Shadow Smoothness",
                "阴影过渡平滑度",
                "绝区零七档阴影（深影/浅影/SSS/前光等）之间的过渡带宽：值越小色阶分界越锐利，值越大越柔和。"),
            ["_ShadowOffset"] = new WWLocalizedText(
                "Shadow Threshold Offset",
                "明暗交界偏移",
                "整体平移明暗交界线位置：正值扩大受光面，负值扩大阴影面。"),
            ["_ReceiveShadowStrength"] = new WWLocalizedText(
                "Receive Realtime Shadow",
                "接收实时阴影强度",
                "场景实时投影对角色受光的影响权重（0 = 忽略投影，1 = 完全接收）。"),
            ["_UseEntityInfoY"] = new WWLocalizedText(
                "Use Entity Info Y Redistribution",
                "启用实体光照重分布 (EntityInfoY)",
                "开启绝区零原版 PS1119 的实体阴影权重重分布算法，配合全局管线 Volume 的 Entity 参数控制暗部层次。"),

            // Shadow Palette
            ["_ShallowColor"] = new WWLocalizedText(
                "Shallow Shadow Color (ID 1)",
                "浅阴影颜色 (槽位 1)",
                "第一层浅阴影染色（多槽位材质对应 ID 1，其余材质为通用浅阴影色）。"),
            ["_ShadowColor"] = new WWLocalizedText(
                "Deep Shadow Color (ID 1)",
                "深阴影颜色 (槽位 1)",
                "深阴影暗部染色（多槽位材质对应 ID 1，其余材质为通用深阴影色）。"),
            ["_ShallowColor2"] = new WWLocalizedText(
                "Shallow Color (ID 2)",
                "浅阴影颜色 (槽位 2)",
                "原生贴图模式下对应 M.R 材质 ID 槽位 2 的浅阴影颜色。"),
            ["_ShadowColor2"] = new WWLocalizedText(
                "Deep Color (ID 2)",
                "深阴影颜色 (槽位 2)",
                "原生贴图模式下对应 M.R 材质 ID 槽位 2 的深阴影颜色。"),
            ["_ShallowColor3"] = new WWLocalizedText(
                "Shallow Color (ID 3)",
                "浅阴影颜色 (槽位 3)",
                "原生贴图模式下对应 M.R 材质 ID 槽位 3 的浅阴影颜色。"),
            ["_ShadowColor3"] = new WWLocalizedText(
                "Deep Color (ID 3)",
                "深阴影颜色 (槽位 3)",
                "原生贴图模式下对应 M.R 材质 ID 槽位 3 的深阴影颜色。"),
            ["_ShallowColor4"] = new WWLocalizedText(
                "Shallow Color (ID 4)",
                "浅阴影颜色 (槽位 4)",
                "原生贴图模式下对应 M.R 材质 ID 槽位 4 的浅阴影颜色。"),
            ["_ShadowColor4"] = new WWLocalizedText(
                "Deep Color (ID 4)",
                "深阴影颜色 (槽位 4)",
                "原生贴图模式下对应 M.R 材质 ID 槽位 4 的深阴影颜色。"),
            ["_ShallowColor5"] = new WWLocalizedText(
                "Shallow Color (ID 5)",
                "浅阴影颜色 (槽位 5)",
                "原生贴图模式下对应 M.R 材质 ID 槽位 5 的浅阴影颜色。"),
            ["_ShadowColor5"] = new WWLocalizedText(
                "Deep Color (ID 5)",
                "深阴影颜色 (槽位 5)",
                "原生贴图模式下对应 M.R 材质 ID 槽位 5 的深阴影颜色。"),
            ["_IrisMinBrightness"] = new WWLocalizedText(
                "Iris Min Brightness",
                "虹膜最低保底亮度",
                "防止眼睛在背光或阴影中过暗发灰，保证眼眸始终通透有神。"),

            // Post & Ambient Tints
            ["_PostFrontTint"] = new WWLocalizedText(
                "Front Band Tint",
                "受光面染色",
                "七档阴影中正面受光档位的微调染色。"),
            ["_PostSssTint"] = new WWLocalizedText(
                "Terminator / SSS Tint",
                "明暗交界 / SSS 染色",
                "七档阴影中明暗交界次表面散射（SSS）档位的染色，用于增加皮肤或布料交界血色与层次。"),
            ["_PostShallowTint"] = new WWLocalizedText(
                "Shallow Band Tint",
                "浅阴影档位染色",
                "七档阴影中浅阴影档位的额外后置染色。"),
            ["_PostShadowTint"] = new WWLocalizedText(
                "Shadow Band Tint",
                "深阴影档位染色",
                "七档阴影中深阴影档位的额外后置染色。"),
            ["_AmbientTint"] = new WWLocalizedText(
                "Custom Ambient Color",
                "自定义环境光颜色",
                "自定义环境补光颜色，需配合下方自定义环境光权重 > 0 生效。"),
            ["_AmbientWeight"] = new WWLocalizedText(
                "Custom Ambient Override",
                "自定义环境光权重",
                "用自定义环境光颜色覆盖场景球谐环境光（SH）的比例（0 = 纯场景环境光，1 = 纯自定义色）。"),
            ["_AmbientInShadow"] = new WWLocalizedText(
                "Ambient Contribution",
                "环境补光强度",
                "环境光叠加到最终漫反射上的强度，影响暗部提亮程度。"),

            // Specular
            ["_SpecularIntensity"] = new WWLocalizedText(
                "Specular Intensity",
                "高光强度",
                "卡通高光的亮度倍率（0 = 关闭高光）。"),

            // MatCap & Emission
            ["_UseMatCap"] = new WWLocalizedText(
                "Enable MatCap",
                "启用 MatCap",
                "开启基于视角法线的球面材质捕获反射（常用于金属、皮革、丝绸光泽）。"),
            ["_MatCapTex"] = new WWLocalizedText(
                "MatCap (ID 1)",
                "MatCap 贴图 (槽位 1)",
                "材质 ID 槽位 1 的 MatCap 反射贴图（标准模式下默认使用槽位 1）。"),
            ["_MatCapTex2"] = new WWLocalizedText(
                "MatCap (ID 2)",
                "MatCap 贴图 (槽位 2)",
                "原生贴图模式下对应材质 ID 槽位 2 的 MatCap 反射贴图。"),
            ["_MatCapTex3"] = new WWLocalizedText(
                "MatCap (ID 3)",
                "MatCap 贴图 (槽位 3)",
                "原生贴图模式下对应材质 ID 槽位 3 的 MatCap 反射贴图。"),
            ["_MatCapTex4"] = new WWLocalizedText(
                "MatCap (ID 4)",
                "MatCap 贴图 (槽位 4)",
                "原生贴图模式下对应材质 ID 槽位 4 的 MatCap 反射贴图。"),
            ["_MatCapTex5"] = new WWLocalizedText(
                "MatCap (ID 5)",
                "MatCap 贴图 (槽位 5)",
                "原生贴图模式下对应材质 ID 槽位 5 的 MatCap 反射贴图。"),
            ["_MatCapColor"] = new WWLocalizedText(
                "MatCap Tint",
                "MatCap 染色",
                "MatCap 采样的全局乘法染色。"),
            ["_MatCapIntensity"] = new WWLocalizedText(
                "MatCap Global Intensity",
                "MatCap 全局强度",
                "所有 MatCap 槽位的总亮度倍率。"),
            ["_MatCapBlend"] = new WWLocalizedText(
                "MatCap Default Blend (0=Add, 1=Lerp)",
                "MatCap 默认混合 (0=叠加, 1=替换)",
                "控制默认 MatCap 与底色的混合方式：0 = 加法提亮，1 = 插值覆盖。"),
            ["_MatCapParams1"] = new WWLocalizedText(
                "MatCap Params ID 1",
                "MatCap 参数 (槽位 1)",
                "槽位 1 参数向量：X = 颜色爆发倍率，Y = 权重倍率，Z = 混合模式（0叠加 / 1正片叠底 / 2插值），W > 0 启用该槽位。"),
            ["_MatCapParams2"] = new WWLocalizedText(
                "MatCap Params ID 2",
                "MatCap 参数 (槽位 2)",
                "槽位 2 参数向量：X = 颜色爆发倍率，Y = 权重倍率，Z = 混合模式（0叠加 / 1正片叠底 / 2插值），W > 0 启用该槽位。"),
            ["_MatCapParams3"] = new WWLocalizedText(
                "MatCap Params ID 3",
                "MatCap 参数 (槽位 3)",
                "槽位 3 参数向量：X = 颜色爆发倍率，Y = 权重倍率，Z = 混合模式（0叠加 / 1正片叠底 / 2插值），W > 0 启用该槽位。"),
            ["_MatCapParams4"] = new WWLocalizedText(
                "MatCap Params ID 4",
                "MatCap 参数 (槽位 4)",
                "槽位 4 参数向量：X = 颜色爆发倍率，Y = 权重倍率，Z = 混合模式（0叠加 / 1正片叠底 / 2插值），W > 0 启用该槽位。"),
            ["_MatCapParams5"] = new WWLocalizedText(
                "MatCap Params ID 5",
                "MatCap 参数 (槽位 5)",
                "槽位 5 参数向量：X = 颜色爆发倍率，Y = 权重倍率，Z = 混合模式（0叠加 / 1正片叠底 / 2插值），W > 0 启用该槽位。"),
            ["_UseEmission"] = new WWLocalizedText(
                "Enable PS1119 Emission",
                "启用自发光 (PS1119)",
                "开启绝区零自发光通道（原生模式下受 A 贴图遮罩控制，配合 NAP Bloom 产生辉光）。"),
            ["_EmissionColor"] = new WWLocalizedText(
                "Emission Color",
                "自发光颜色 (HDR)",
                "HDR 自发光颜色，亮度超过 1 时会触发后处理 Bloom 辉光。"),

            // Face SDF & Nose Line
            ["_FaceSDF"] = new WWLocalizedText(
                "Face Lightmap / SDF",
                "面部阴影图 (SDF / Lightmap)",
                "面部阴影阈值贴图（使用 R 通道），控制面部随主光水平旋转时的干净二次元明暗过渡。"),
            ["_UseNativeFaceLightmap"] = new WWLocalizedText(
                "Use ZZZ Native Face Lightmap (PS261)",
                "启用绝区零原生面部光照图算法 (PS261)",
                "勾选后使用绝区零原版 PS261 面部光照图角度算法（适合原版绝区零脸部贴图）；关闭时兼容通用 SDF 贴图。"),
            ["_FaceSDFStrength"] = new WWLocalizedText(
                "Face SDF Strength",
                "面部 SDF 混合权重",
                "面部阴影图取代普通漫反射的比例（0 = 纯普通光照，1 = 完全使用面部阴影图）。"),
            ["_FaceSDFSoftness"] = new WWLocalizedText(
                "Shadow Edge Smoothness",
                "阴影边缘柔度",
                "面部明暗交界线的过渡柔和度，越小越硬朗卡通。"),
            ["_FaceFlipSDF"] = new WWLocalizedText(
                "Reverse SDF Sides",
                "反转 SDF 左右方向",
                "反转面部阴影图的左右镜像方向；主光从一侧照来但阴影落反时勾选修正。"),
            ["_HairShadowStrength"] = new WWLocalizedText(
                "Receive Stencil Hair Shadow",
                "接收刘海投影强度",
                "接收由 StencilHairShadow 通道投射到脸上的屏幕空间刘海投影强度（0 = 关闭脸部刘海投影）。"),
            ["_HairShadowTint"] = new WWLocalizedText(
                "Hair Shadow Tint",
                "刘海投影染色",
                "脸部被刘海投影遮挡时的叠加染色（常偏暖粉或浅棕以避免发黑）。"),
            ["_NoseLineStrength"] = new WWLocalizedText(
                "Nose Line Strength",
                "鼻梁线强度",
                "根据相机观察角度自动显现的二次元鼻梁暗线强度（0 = 关闭，需基础贴图 Alpha 通道包含鼻线遮罩）。"),
            ["_NoseLineColor"] = new WWLocalizedText(
                "Nose Line Tint",
                "鼻梁线颜色",
                "动态鼻梁线的染色（会与 HSV 压暗后的肤色相乘）。"),
            ["_NoseLineHoriDisp"] = new WWLocalizedText(
                "Nose Line Horizontal Threshold",
                "平视显现阈值",
                "相机平视面部时鼻梁线出现的角度阈值（与头部正前方向的点积），值越大越只在侧脸时显示。"),
            ["_NoseLineLkDnDisp"] = new WWLocalizedText(
                "Nose Line Look-Down Threshold",
                "俯视显现阈值",
                "相机俯视面部时的鼻梁线显现角度阈值，与平视阈值按仰俯角自动插值。"),

            // Hair Angel Ring & Eye-Through-Hair
            ["_StrandsAlongV"] = new WWLocalizedText(
                "Strands Along V (Off = U)",
                "发丝沿 V 方向（关闭则沿 U）",
                "默认发丝走向：勾选沿 UV 的 V 方向，取消勾选沿 U 方向，决定天使环各向异性高光方向。"),
            ["_StrandDirectionMap"] = new WWLocalizedText(
                "Strand Direction Override",
                "发丝方向覆写贴图",
                "局部发丝方向覆写贴图（使用 R 通道）：黑沿用默认，灰强制 +U，白强制 -U。"),
            ["_HighlightColor"] = new WWLocalizedText(
                "Angel Ring Color",
                "天使环高光颜色 (HDR)",
                "头发天使环高光带的 HDR 颜色。"),
            ["_HighlightStrength"] = new WWLocalizedText(
                "Angel Ring Strength",
                "天使环高光强度",
                "头发天使环高光带的亮度倍率（0 = 关闭）。"),
            ["_HighlightWidth"] = new WWLocalizedText(
                "Angel Ring Width",
                "天使环宽度",
                "天使环高光带的宽窄：值越小越细锐，值越大越宽阔。"),
            ["_HighlightShift"] = new WWLocalizedText(
                "Angel Ring Shift",
                "天使环位置偏移",
                "沿法线方向上下移动天使环高光带的位置。"),
            ["_HighlightEdge"] = new WWLocalizedText(
                "Angel Ring Step Edge",
                "天使环裁切阈值",
                "将天使环塑形为卡通硬边的阈值，值越大高光面积越收窄。"),
            ["_HighlightBlur"] = new WWLocalizedText(
                "Angel Ring Step Blur",
                "天使环边缘柔度",
                "天使环卡通裁切边缘的过渡宽度。"),
            ["_HeadSphereBlend"] = new WWLocalizedText(
                "Head-Sphere Normal Blend",
                "头球法线混合度",
                "将发丝网格法线向虚拟头部球心法线混合的比例，使碎发上的天使环连成完整平滑的圆弧（由 WWZZZCharacterRig 驱动球心）。"),
            ["_HairEyeThroughStrength"] = new WWLocalizedText(
                "Eye-Through-Hair Strength",
                "刘海透眼强度",
                "让眼睛透过前额刘海隐约显现的透光强度（需配合 WWZZZRendererFeature 管线生效，0 = 不透眼）。"),
            ["_HairEyeOcclusion"] = new WWLocalizedText(
                "Base Hair Opacity (Standard)",
                "刘海基础遮挡度（标准模式）",
                "标准贴图模式下刘海遮挡眼睛的基础不透明度（原生模式下优先由 A 贴图通道控制）。"),

            // Eye LUT & Cornea
            ["_UseEyeLut"] = new WWLocalizedText(
                "Use ZZZ 16x16 Eye Color LUT",
                "启用绝区零 16x16 眼睛查色表",
                "使用绝区零原版顶点色 R 通道索引 16x16 查色表来为虹膜/瞳孔上色。"),
            ["_EyeColorMap"] = new WWLocalizedText(
                "ZZZ Eye Color Map (16x16)",
                "绝区零眼睛查色表 (16x16)",
                "16x16 像素的眼睛颜色查找表贴图，配合顶点色 R 通道索引。"),
            ["_PremultiplyAlpha"] = new WWLocalizedText(
                "Premultiplied Eye Blend (ZZZ)",
                "预乘 Alpha 混合 (ZZZ)",
                "输出前将颜色预先乘以 Alpha，配合 SrcBlend=One, DstBlend=OneMinusSrcAlpha 实现绝区零原生眼部透明混合。"),
            ["_CorneaMask"] = new WWLocalizedText(
                "Cornea Highlight Mask",
                "角膜高光遮罩",
                "角膜高光遮罩贴图（使用 R 通道）：白色区域显示高光（虹膜/瞳孔），黑色屏蔽（眼白）。"),
            ["_CorneaHighlightColor"] = new WWLocalizedText(
                "Cornea Highlight Color",
                "角膜高光颜色 (HDR)",
                "角膜反光点的 HDR 颜色。"),
            ["_CorneaHighlightStrength"] = new WWLocalizedText(
                "Cornea Highlight Strength",
                "角膜高光强度",
                "角膜反光点的亮度倍率（0 = 关闭）。"),
            ["_CorneaHighlightSize"] = new WWLocalizedText(
                "Cornea Highlight Size",
                "角膜高光大小",
                "角膜反光点的光斑半径，越小越聚点锐利。"),
            ["_CorneaCurvature"] = new WWLocalizedText(
                "Cornea Virtual Curvature",
                "角膜虚拟曲率",
                "模拟角膜向外凸起的虚拟曲率，让平坦眼球也能随视角产生灵动的高光滑动。"),
            ["_CorneaCenterUV"] = new WWLocalizedText(
                "Cornea Center UV",
                "角膜中心 (UV)",
                "虚拟凸面角膜的 UV 中心坐标（仅使用 X、Y），应设为虹膜/瞳孔中心位置。"),
            ["_FeatureThroughAlpha"] = new WWLocalizedText(
                "Eye-Through-Hair Visibility",
                "透眼可见度",
                "眼睛在刘海透眼管线中向刘海后方透出的可见度权重（0 = 不透出，1 = 完全参与透眼）。"),

            // Rim & Character LUT
            ["_RimSurfaceEnable"] = new WWLocalizedText(
                "Enable Screen-Space Depth Rim",
                "启用屏幕空间深度边缘光",
                "向 ZZZ 后处理通道写入深度边缘光标记，利用深度差绘制干净的二次元轮廓光（需启用 WWZZZRendererFeature）。"),
            ["_RimColor"] = new WWLocalizedText(
                "Rim Color",
                "边缘光颜色 (HDR)",
                "屏幕空间深度边缘光的颜色。"),
            ["_RimGain"] = new WWLocalizedText(
                "Rim Intensity",
                "边缘光强度",
                "深度边缘光的亮度倍率。"),
            ["_RimWidthScale"] = new WWLocalizedText(
                "Rim Width Scale",
                "边缘光宽度缩放",
                "调整屏幕空间深度边缘光的像素宽度倍率。"),
            ["_FallbackFresnelRim"] = new WWLocalizedText(
                "Fallback Fresnel Rim (No Feature)",
                "回退菲涅尔边缘光",
                "未挂载 WWZZZRendererFeature 后处理管线时，在片元内直接绘制的基础菲涅尔边缘光强度。"),
            ["_CharacterLutWeight"] = new WWLocalizedText(
                "Character LUT Weight",
                "角色 3D LUT 权重",
                "后处理 32³ 角色专属色彩查找表（LUT）对当前材质的生效权重（0 = 不受 LUT 调色影响，1 = 完全应用）。"),
            ["_ApplyCharacterLut"] = new WWLocalizedText(
                "Apply 32^3 Character LUT In-Shader",
                "片元内应用 32³ 角色 LUT",
                "半透明物体在后处理 LUT 之后绘制，此项控制在半透明片元内部直接采样角色 3D LUT 以保持与本体色温一致。"),

            // Outline (VS4 / PS12)
            ["_OutlineWidth"] = new WWLocalizedText(
                "Outline Width",
                "描边宽度",
                "沿法线外扩的描边粗细（0 = 关闭描边）。"),
            ["_OutlineColor"] = new WWLocalizedText(
                "Outline Color (ID 1)",
                "描边颜色 (槽位 1)",
                "描边染色（RGB 为色相，A 通道控制混入表面底色的比例，并自动按 PS12 HSV 算法压暗）。"),
            ["_OutlineColor2"] = new WWLocalizedText(
                "Outline Color (ID 2)",
                "描边颜色 (槽位 2)",
                "原生贴图模式下对应 M.R 材质 ID 槽位 2 的描边颜色（A 通道控制混入底色比例）。"),
            ["_OutlineColor3"] = new WWLocalizedText(
                "Outline Color (ID 3)",
                "描边颜色 (槽位 3)",
                "原生贴图模式下对应 M.R 材质 ID 槽位 3 的描边颜色（A 通道控制混入底色比例）。"),
            ["_OutlineColor4"] = new WWLocalizedText(
                "Outline Color (ID 4)",
                "描边颜色 (槽位 4)",
                "原生贴图模式下对应 M.R 材质 ID 槽位 4 的描边颜色（A 通道控制混入底色比例）。"),
            ["_OutlineColor5"] = new WWLocalizedText(
                "Outline Color (ID 5)",
                "描边颜色 (槽位 5)",
                "原生贴图模式下对应 M.R 材质 ID 槽位 5 的描边颜色（A 通道控制混入底色比例）。"),
            ["_OutlineLit"] = new WWLocalizedText(
                "Outline Receive Lighting",
                "描边受光程度",
                "描边受主光源与环境光影响明暗的程度（0 = 纯固定色，1 = 完全随光照变化）。"),
            ["_OutlineDistanceScale"] = new WWLocalizedText(
                "Outline Distance Scale",
                "描边距离补偿",
                "随相机距离拉远自动增粗描边的比例，保证远景描边清晰不碎裂。"),
            ["_OutlineMaxDistance"] = new WWLocalizedText(
                "Outline Max Distance",
                "距离补偿上限 (m)",
                "描边距离补偿的最大生效距离（米）。"),
            ["_OutlineZOffset"] = new WWLocalizedText(
                "Outline Z Offset",
                "描边深度偏移 (ZOffset)",
                "沿视线方向将描边顶点略微推远，避免面部或碎发描边穿帮抢镜。"),
            ["_OutlineUseBakedNormal"] = new WWLocalizedText(
                "Use Baked Smooth Normal (UV3)",
                "使用 UV3 烘焙平滑法线",
                "优先读取烘焙在 UV3 的切线空间平滑法线进行外扩，解决硬边模型描边断缝问题（配合平滑法线烘焙工具使用）。"),
            ["_OutlineVertexColorWeight"] = new WWLocalizedText(
                "Vertex Color R/G Weight",
                "顶点色 R/G 控制权重",
                "使用模型顶点色精细控制描边：R 通道缩放局部描边粗细，G 通道缩放深度偏移（0 = 忽略顶点色）。"),

            // Stencil Hair Shadow
            ["_Length"] = new WWLocalizedText(
                "Light Projection Offset Length",
                "沿光照投影偏移距离",
                "刘海投影沿主光源反方向偏移的距离（米），控制投影与发丝错开的幅度。"),
            ["_ZOffset"] = new WWLocalizedText(
                "View-Ray Depth Pull",
                "视线深度拉近偏移",
                "沿视线方向微调投影体深度，防止刘海投影被自身穿插裁切。"),
            ["_XOffset"] = new WWLocalizedText(
                "Clip X Offset",
                "裁剪空间 X 偏移",
                "手动微调刘海投影在屏幕水平方向上的偏移量。"),
            ["_YOffset"] = new WWLocalizedText(
                "Clip Y Offset",
                "裁剪空间 Y 偏移",
                "手动微调刘海投影在屏幕垂直方向上的偏移量（负值向下移）。"),
            ["_MaxReceiverDepthDiff"] = new WWLocalizedText(
                "Max Face Depth Distance (m)",
                "最大面部深度差 (m)",
                "只有当刘海与后方面部的相机深度差小于此距离（米）时才投射阴影，避免远处背景或脖子被误投影。"),
            ["_UseVertexRedWeight"] = new WWLocalizedText(
                "Use ZZZ Vertex R Weight",
                "使用顶点色 R 投影权重",
                "使用绝区零发丝顶点色 R 通道缩放投影偏移幅度（0 = 均匀偏移，1 = 按顶点 R 通道控制）。"),

            // Showcase Skybox
            ["_TopColor"] = new WWLocalizedText("Top Color", "顶部背景色"),
            ["_BottomColor"] = new WWLocalizedText("Bottom Color", "底部背景色"),
            ["_StripeColorA"] = new WWLocalizedText(
                "Typography Color",
                "滚动文字条颜色",
                "绝区零展示厅背景中斜向滚动字母条纹的主色。"),
            ["_StripeColorB"] = new WWLocalizedText(
                "Accent Color",
                "荧光强调色",
                "展示厅背景文字条的撞色/荧光强调色（需配合下方强调色强度 > 0）。"),
            ["_AccentStrength"] = new WWLocalizedText(
                "Accent Strength",
                "强调色强度",
                "在滚动文字条中混入荧光强调色的比例（0 = 纯单色文字条）。"),
            ["_ScrollSpeed"] = new WWLocalizedText(
                "Scroll Speed",
                "滚动速度",
                "背景斜向字母条纹的滚动速率与方向（正负号反转方向，0 = 静止）。"),
            ["_TiltDegrees"] = new WWLocalizedText(
                "Tilt Degrees",
                "倾斜角度 (°)",
                "背景字母条纹的斜向旋转角度（度）。")
        };

        public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] properties)
        {
            WWShaderLocalization.DrawLanguageSelector();
            WWShaderLanguage lang = WWShaderLocalization.CurrentLanguage;
            materialEditor.SetDefaultGUIWidths();

            string shaderName = (materialEditor.target as Material)?.shader?.name ?? string.Empty;
            bool splitSmoothnessSection = shaderName == "WWShader/Character_zzz/Eye"
                                       || shaderName == "WWShader/Character_zzz/Transparent";

            bool drewFirstVisible = false;

            for (int i = 0; i < properties.Length; i++)
            {
                MaterialProperty prop = properties[i];
                if ((prop.propertyFlags & ShaderPropertyFlags.HideInInspector) != 0)
                    continue;

                bool hasExplicitSection = SectionBeforeProperty.TryGetValue(prop.name, out WWLocalizedText section);
                if (!drewFirstVisible)
                {
                    drewFirstVisible = true;
                    if (!hasExplicitSection)
                        WWShaderLocalization.DrawSectionHeader(BaseHeader);
                }

                if (hasExplicitSection)
                    WWShaderLocalization.DrawSectionHeader(section);
                else if (splitSmoothnessSection && prop.name == "_Smoothness")
                    WWShaderLocalization.DrawSectionHeader(ShadingSpecularHeader);

                GUIContent label = PropertyTexts.TryGetValue(prop.name, out WWLocalizedText localized)
                    ? localized.ToGUIContent(lang)
                    : new GUIContent(prop.displayName);

                materialEditor.ShaderProperty(prop, label);
            }

            WWShaderLocalization.DrawSectionHeader(AdvancedHeader);
            materialEditor.RenderQueueField();
            materialEditor.EnableInstancingField();
            materialEditor.DoubleSidedGIField();
        }
    }
}
