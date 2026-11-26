using UnityEditor;
using UnityEngine;

namespace WWShader.Editor
{
    [CustomEditor(typeof(WWFaceOrientation))]
    [CanEditMultipleObjects]
    public sealed class WWFaceOrientationEditor : UnityEditor.Editor
    {
        private static readonly WWLocalizedText HeadText = new WWLocalizedText(
            "Head",
            "头部骨骼",
            "角色头部骨骼 Transform，用于每帧向面部材质传递头部朝向，供面部 SDF 计算左右受光。");

        private static readonly WWLocalizedText MaterialIndexText = new WWLocalizedText(
            "Material Index",
            "面部材质槽索引",
            "当前 Renderer 上面部材质所在的材质槽索引（从 0 开始）。");

        private static readonly WWLocalizedText LocalForwardText = new WWLocalizedText(
            "Local Forward",
            "局部正前方",
            "头部骨骼局部坐标系下的面部正前方方向（通常为 (0, 0, 1)）。");

        private static readonly WWLocalizedText LocalUpText = new WWLocalizedText(
            "Local Up",
            "局部正上方",
            "头部骨骼局部坐标系下的头顶正上方方向（通常为 (0, 1, 0)）。");

        private SerializedProperty _head;
        private SerializedProperty _materialIndex;
        private SerializedProperty _localForward;
        private SerializedProperty _localUp;

        private void OnEnable()
        {
            _head = serializedObject.FindProperty("head");
            _materialIndex = serializedObject.FindProperty("materialIndex");
            _localForward = serializedObject.FindProperty("localForward");
            _localUp = serializedObject.FindProperty("localUp");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            WWShaderLocalization.DrawLanguageSelector();
            WWShaderLanguage language = WWShaderLocalization.CurrentLanguage;

            EditorGUILayout.Space(4f);
            EditorGUILayout.PropertyField(_head, HeadText.ToGUIContent(language));
            EditorGUILayout.PropertyField(_materialIndex, MaterialIndexText.ToGUIContent(language));
            EditorGUILayout.PropertyField(_localForward, LocalForwardText.ToGUIContent(language));
            EditorGUILayout.PropertyField(_localUp, LocalUpText.ToGUIContent(language));

            serializedObject.ApplyModifiedProperties();
        }
    }
}
