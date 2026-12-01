using UnityEditor;

namespace DesktopGame
{
    internal static class WebContentMenu
    {
        private const string ThreadPath = "Assets/_Project/Config/AnonymousThreadContent.asset";

        [MenuItem("web/匿名帖内容", false, 20)]
        private static void SelectAnonymousThread()
        {
            var content = AssetDatabase.LoadAssetAtPath<AnonymousThreadContent>(ThreadPath);
            Selection.activeObject = content;
            EditorGUIUtility.PingObject(content);
        }
    }
}
