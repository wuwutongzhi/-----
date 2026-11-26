using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WWSave.Editor
{
    [CustomEditor(typeof(PersistentEntity))]
    internal sealed class PersistentIdInspector : UnityEditor.Editor
    {
        internal static IReadOnlyList<(Component Object, string Message)> ScanOpenScenes()
        {
            var issues = new List<(Component, string)>();
            var sceneRoots = new Dictionary<string, SaveSceneRoot>(StringComparer.Ordinal);
            for (int index = 0; index < SceneManager.sceneCount; index++)
            {
                var scene = SceneManager.GetSceneAt(index);
                if (!scene.isLoaded || EditorSceneManager.IsPreviewScene(scene))
                    continue;
                var roots = scene.GetRootGameObjects();
                var ids = new Dictionary<Guid, PersistentEntity>();
                var saveRoots = roots.SelectMany(root => root.GetComponentsInChildren<SaveSceneRoot>(true)).ToArray();

                foreach (var root in saveRoots)
                {
                    if (string.IsNullOrWhiteSpace(root.SceneId))
                        issues.Add((root, $"{scene.name} / {root.name}   缺少场景 ID"));
                    else if (!sceneRoots.TryAdd(root.SceneId, root))
                        issues.Add((root, $"{scene.name} / {root.name}   重复场景 ID {root.SceneId}"));
                    var gameplayRoot = ReadGameplayRoot(root);
                    if (!gameplayRoot || gameplayRoot.gameObject.activeSelf || gameplayRoot == root.transform ||
                        !gameplayRoot.IsChildOf(root.transform))
                        issues.Add((root, $"{scene.name} / {root.name}   需要一个默认禁用的游戏子节点"));
                }

                foreach (var entity in roots.SelectMany(root => root.GetComponentsInChildren<PersistentEntity>(true)))
                {
                    if (!Guid.TryParseExact(entity.Id, "N", out var id))
                        issues.Add((entity, $"{scene.name} / {entity.name}   缺少有效的持久 ID"));
                    else if (!ids.TryAdd(id, entity))
                        issues.Add((entity, $"{scene.name} / {entity.name}   与 {ids[id].name} 的 ID 重复"));

                    var container = saveRoots.FirstOrDefault(root =>
                    {
                        var gameplayRoot = ReadGameplayRoot(root);
                        return gameplayRoot && entity.transform.IsChildOf(gameplayRoot);
                    });
                    if (!container)
                        issues.Add((entity, $"{scene.name} / {entity.name}   位于存档游戏节点之外"));
                    if (entity.transform.parent && entity.transform.parent.GetComponentInParent<PersistentEntity>(true))
                        issues.Add((entity, $"{scene.name} / {entity.name}   持久实体不能相互嵌套"));
                }
            }
            return issues;
        }

        public override void OnInspectorGUI()
        {
            var entity = (PersistentEntity)target;
            var id = serializedObject.FindProperty("_id");
            serializedObject.Update();
            EditorGUILayout.LabelField("持久 ID", string.IsNullOrEmpty(id.stringValue) ? "未分配" : id.stringValue);

            if (EditorUtility.IsPersistent(entity) || PrefabStageUtility.GetPrefabStage(entity.gameObject) != null)
            {
                EditorGUILayout.HelpBox("场景实例使用独立的持久 ID。动态实例由运行时分配 ID。", MessageType.Info);
                return;
            }

            using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
            {
                bool valid = Guid.TryParseExact(id.stringValue, "N", out _);
                if (GUILayout.Button(valid ? "重新分配 ID…" : "分配持久 ID") &&
                    (!valid || EditorUtility.DisplayDialog("重新分配持久 ID",
                         "现有存档通过旧 ID 找到此对象。确定为当前实例分配新 ID？", "重新分配", "取消")))
                {
                    id.stringValue = Guid.NewGuid().ToString("N");
                    serializedObject.ApplyModifiedProperties();
                }
            }
        }

        private static Transform ReadGameplayRoot(SaveSceneRoot root) =>
            new SerializedObject(root).FindProperty("_gameplayRoot").objectReferenceValue as Transform;
    }

    [CustomEditor(typeof(SaveSceneRoot))]
    internal sealed class SaveSceneRootInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.HelpBox("为场景指定固定 ID，并在默认禁用的 Gameplay 子节点下放置持久实体。WWSave 会在恢复数据和引用后启用该节点。",
                MessageType.Info);
            if (GUILayout.Button("检查持久 ID"))
                SaveWorkbench.OpenIdChecks();
        }
    }
}
