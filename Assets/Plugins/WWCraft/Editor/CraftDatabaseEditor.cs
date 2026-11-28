using UnityEditor;
using UnityEngine;

namespace WWCraft.Editor
{
    [CustomEditor(typeof(CraftDatabase))]
    public sealed class CraftDatabaseEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var db = (CraftDatabase)target;

            if (GUILayout.Button("打开 WWCraft Studio (素材 + 配方 + 沙盒)", GUILayout.Height(32f)))
            {
                WWCraftEditorWindow.Open(db);
            }

            EditorGUILayout.Space(6f);

            int matCount = db.Materials?.Count ?? 0;
            int libCount = db.ExternalLibraries?.Count ?? 0;
            int total = db.Recipes?.Count ?? 0;
            int enabled = 0;
            int manual = 0;
            int auto = 0;
            int batch = 0;

            if (db.Recipes != null)
            {
                for (int i = 0; i < db.Recipes.Count; i++)
                {
                    var r = db.Recipes[i];
                    if (r == null) continue;
                    if (r.Enabled) enabled++;
                    switch (r.TriggerMode)
                    {
                        case CraftTriggerMode.Manual: manual++; break;
                        case CraftTriggerMode.Auto: auto++; break;
                        case CraftTriggerMode.Batch: batch++; break;
                    }
                }
            }

            EditorGUILayout.HelpBox(
                $"数据库名称：{db.DatabaseName}\n" +
                $"内置素材：{matCount} 项  |  关联共享素材库：{libCount} 个\n" +
                $"配方总数：{total}（已启用 {enabled}）\n" +
                $"触发分布：手动 {manual}  |  自动 {auto}  |  阶段结算 {batch}\n\n" +
                "提示：双击此资产即可在 WWCraft Studio 中一站式管理素材库、合成配方、离线沙盒试算与静态校验。",
                MessageType.Info);

            EditorGUILayout.Space(4f);
            if (GUILayout.Button("运行静态校验"))
            {
                var issues = CraftValidator.Validate(db, CraftKeyRegistry.GetKnownMaterialIdSet(), CraftKeyRegistry.GetKnownTagSet());
                if (issues.Count == 0)
                    EditorUtility.DisplayDialog("WWCraft 校验", "校验通过，未发现问题！", "确定");
                else
                    WWCraftEditorWindow.OpenToValidation(db);
            }
        }
    }
}
