using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace WWShader.Editor
{
    public sealed class WWStockingOverKneeShaderGUI : ShaderGUI
    {
        public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] properties)
        {
            WWShaderLocalization.DrawLanguageSelector();
            bool chinese = WWShaderLocalization.CurrentLanguage == WWShaderLanguage.Chinese;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField(chinese ? "袜面" : "Fabric", EditorStyles.boldLabel);
            foreach (MaterialProperty property in properties)
            {
                if ((property.propertyFlags & (ShaderPropertyFlags.HideInInspector | ShaderPropertyFlags.PerRendererData)) != 0
                    || property.name.StartsWith("_Cuff", System.StringComparison.Ordinal))
                    continue;
                DrawProperty(materialEditor, property, chinese);
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField(chinese ? "袜口与皮肤" : "Cuff and Skin", EditorStyles.boldLabel);
            foreach (MaterialProperty property in properties)
            {
                if ((property.propertyFlags & ShaderPropertyFlags.HideInInspector) == 0
                    && property.name.StartsWith("_Cuff", System.StringComparison.Ordinal))
                    DrawProperty(materialEditor, property, chinese);
            }

            EditorGUILayout.Space();
            materialEditor.RenderQueueField();
        }

        private static void DrawProperty(MaterialEditor editor, MaterialProperty property, bool chinese)
        {
            string label = chinese ? ChineseLabel(property) : property.displayName;
            editor.ShaderProperty(property, label);
        }

        private static string ChineseLabel(MaterialProperty property) => property.name switch
        {
            "_BaseMap" => "袜面颜色与透明贴图",
            "_BaseColor" => "袜面色调",
            "_WeaveMap" => "织纹法线贴图",
            "_WeaveStrength" => "织纹法线强度",
            "_Opacity" => "基础不透明度",
            "_GrazingOpacity" => "侧视不透明度",
            "_CompressionOpacity" => "褶皱不透明度",
            "_SheenColor" => "纤维光泽色",
            "_SheenStrength" => "纤维光泽强度",
            "_CuffMaxUp" => "最大上提距离（米）",
            "_CuffMaxDown" => "最大下拉距离（米）",
            "_CuffHoldThreshold" => "袜口停留阈值（米）",
            "_CuffReboundDamping" => "回弹阻尼比",
            "_CuffReboundFrequency" => "回弹频率（赫兹）",
            "_CuffContactStrength" => "皮肤压痕深度（米）",
            "_CuffContactWidth" => "皮肤压痕宽度（米）",
            _ => property.displayName
        };
    }
}
