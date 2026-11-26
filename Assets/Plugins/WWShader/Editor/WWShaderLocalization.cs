using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace WWShader.Editor
{
    public enum WWShaderLanguage
    {
        Chinese = 0,
        English = 1
    }

    public readonly struct WWLocalizedText
    {
        public readonly string EnLabel;
        public readonly string ZhLabel;
        public readonly string ZhTooltip;

        public WWLocalizedText(string enLabel, string zhLabel, string zhTooltip = null)
        {
            EnLabel = enLabel;
            ZhLabel = zhLabel;
            ZhTooltip = zhTooltip;
        }

        public GUIContent ToGUIContent(WWShaderLanguage language)
        {
            if (language == WWShaderLanguage.Chinese)
                return string.IsNullOrEmpty(ZhTooltip)
                    ? new GUIContent(ZhLabel)
                    : new GUIContent(ZhLabel, ZhTooltip);

            return new GUIContent(EnLabel);
        }

        public string GetLabel(WWShaderLanguage language)
        {
            return language == WWShaderLanguage.Chinese ? ZhLabel : EnLabel;
        }
    }

    public static class WWShaderLocalization
    {
        private const string LanguagePrefKey = "WWShader.InspectorLanguage";

        private static readonly GUIContent LanguageBarLabel = new GUIContent("语言 / Language");
        private static readonly string[] LanguageOptions = { "简体中文", "English" };

        public static WWShaderLanguage CurrentLanguage
        {
            get => (WWShaderLanguage)EditorPrefs.GetInt(LanguagePrefKey, (int)WWShaderLanguage.Chinese);
            set
            {
                if (CurrentLanguage == value)
                    return;

                EditorPrefs.SetInt(LanguagePrefKey, (int)value);
                InternalEditorUtility.RepaintAllViews();
            }
        }

        public static void DrawLanguageSelector()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                EditorGUI.BeginChangeCheck();
                int selected = EditorGUILayout.Popup(LanguageBarLabel, (int)CurrentLanguage, LanguageOptions);
                if (EditorGUI.EndChangeCheck())
                    CurrentLanguage = (WWShaderLanguage)selected;
            }
        }

        public static void DrawSectionHeader(WWLocalizedText title)
        {
            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField(title.GetLabel(CurrentLanguage), EditorStyles.boldLabel);
        }
    }
}
