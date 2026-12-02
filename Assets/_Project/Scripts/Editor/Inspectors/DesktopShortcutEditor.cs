using UnityEditor;
using UnityEditor.UI;

namespace DesktopGame.Editor
{
    [CustomEditor(typeof(DesktopShortcut))]
    public sealed class DesktopShortcutEditor : ButtonEditor
    {
        private SerializedProperty _appId;
        private SerializedProperty _availableFromStart;

        protected override void OnEnable()
        {
            base.OnEnable();
            _appId = serializedObject.FindProperty("_appId");
            _availableFromStart = serializedObject.FindProperty("_availableFromStart");
        }

        public override void OnInspectorGUI()
        {
            base.OnInspectorGUI();
            serializedObject.Update();
            EditorGUILayout.PropertyField(_appId, new UnityEngine.GUIContent("应用 ID", _appId.tooltip));
            EditorGUILayout.PropertyField(_availableFromStart, new UnityEngine.GUIContent("开局显示", _availableFromStart.tooltip));
            serializedObject.ApplyModifiedProperties();
        }
    }
}
