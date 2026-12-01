using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using WWCraft;

namespace DesktopGame.Editor
{
    public sealed class DesktopPetGrowthWindow : EditorWindow
    {
        private const string CraftPath = "Assets/_Project/Config/DesktopCraftDatabase.asset";
        private const string CatalogPath = "Assets/_Project/Resources/DesktopPetGrowthCatalog.asset";
        private static readonly string[] Categories = { "模型", "说话方式", "动作列表", "技能" };
        private static readonly string[] CatalogProperties = { "Forms", "SpeechStyles", "ActionLists", "Skills" };
        private static readonly string[] SkillKinds = { "制作数列小游戏", "改造桌面壁纸" };
        private static readonly string[] FormModes = { "像素块", "像素人形", "3D 薇薇安", "自定义 Prefab" };

        [SerializeField] private CraftDatabase _database;
        [SerializeField] private CraftRecipe _recipe;
        private DesktopPetGrowthCatalog _catalog;
        private int _tab;
        private int _category;
        private Vector2 _scroll;

        [MenuItem("Tools/桌宠/投喂编辑器")]
        private static void Open() => GetWindow<DesktopPetGrowthWindow>("桌宠投喂编辑器");

        private void OnEnable()
        {
            minSize = new Vector2(510, 350);
            if (_database == null)
                _database = AssetDatabase.LoadAssetAtPath<CraftDatabase>(CraftPath);
            _catalog = AssetDatabase.LoadAssetAtPath<DesktopPetGrowthCatalog>(CatalogPath);
        }

        private void OnGUI()
        {
            if (_catalog == null)
                _catalog = AssetDatabase.LoadAssetAtPath<DesktopPetGrowthCatalog>(CatalogPath);
            if (_catalog == null)
            {
                EditorGUILayout.HelpBox("创建桌宠内容库后，可以编辑模型、台词、动作列表和技能。", MessageType.Info);
                if (GUILayout.Button("创建内容库"))
                {
                    _catalog = CreateInstance<DesktopPetGrowthCatalog>();
                    AssetDatabase.CreateAsset(_catalog, CatalogPath);
                }
                return;
            }

            _tab = GUILayout.Toolbar(_tab, new[] { "ZIP 配方", "候选内容" });
            using (var scroll = new EditorGUILayout.ScrollViewScope(_scroll))
            {
                _scroll = scroll.scrollPosition;
                if (_tab == 0)
                    DrawRecipes();
                else
                    DrawCatalog();
            }
        }

        private void DrawRecipes()
        {
            _database = (CraftDatabase)EditorGUILayout.ObjectField("配方库", _database, typeof(CraftDatabase), false);
            if (_database == null)
                return;

            var recipes = _database.Recipes.Where(recipe => recipe != null &&
                recipe.GetPayload<DesktopPackRecipePayload>() != null).ToArray();
            if (recipes.Length != 0)
            {
                int selected = Mathf.Max(0, Array.IndexOf(recipes, _recipe));
                _recipe = recipes[EditorGUILayout.Popup("ZIP 配方", selected,
                    recipes.Select(RecipeLabel).ToArray())];
            }
            else
                _recipe = null;

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("新建 ZIP 配方"))
                {
                    CreateRecipe();
                    GUIUtility.ExitGUI();
                }
                using (new EditorGUI.DisabledScope(_recipe == null))
                    if (GUILayout.Button("保存当前配方"))
                        AssetDatabase.SaveAssetIfDirty(_recipe);
            }

            if (_recipe == null)
                return;
            var serialized = new SerializedObject(_recipe);
            var payload = serialized.FindProperty("Payload");
            EditorGUILayout.PropertyField(serialized.FindProperty("DisplayName"), new GUIContent("配方名称"));
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.PropertyField(serialized.FindProperty("Id"), new GUIContent("配方 ID"));
            EditorGUILayout.PropertyField(payload.FindPropertyRelative("OutputBaseName"), new GUIContent("ZIP 文件名"));
            EditorGUILayout.PropertyField(serialized.FindProperty("Enabled"), new GUIContent("启用"));
            EditorGUILayout.PropertyField(serialized.FindProperty("Priority"), new GUIContent("匹配优先级"));
            EditorGUILayout.PropertyField(serialized.FindProperty("PoolMatchMode"), new GUIContent("匹配模式"));
            DrawIngredients(serialized.FindProperty("Ingredients"));
            EditorGUILayout.PropertyField(payload.FindPropertyRelative("ConsumeArchiveOnFeed"), new GUIContent("投喂后消耗 ZIP"));
            EditorGUILayout.PropertyField(payload.FindPropertyRelative("PetSpeechLine"), new GUIContent("投喂反馈台词"));
            EditorGUILayout.Space();
            DrawEffects(payload.FindPropertyRelative("PetEffects"));
            serialized.ApplyModifiedProperties();
        }

        private static string RecipeLabel(CraftRecipe recipe)
        {
            string name = recipe.GetPayload<DesktopPackRecipePayload>().OutputBaseName;
            return string.IsNullOrWhiteSpace(name) ? recipe.DisplayName : $"{name}.zip  ·  {recipe.DisplayName}";
        }

        private void CreateRecipe()
        {
            var recipe = CreateInstance<CraftRecipe>();
            recipe.Id = "pet_zip_" + Guid.NewGuid().ToString("N");
            recipe.name = recipe.Id;
            recipe.DisplayName = "新投喂配方";
            recipe.Group = "桌宠打包";
            recipe.PoolMatchMode = CraftPoolMatchMode.ExactPool;
            recipe.Payload = new DesktopPackRecipePayload();
            recipe.Ingredients.Add(new CraftIngredient { Count = 1, Consume = false });
            Undo.RegisterCreatedObjectUndo(recipe, "新建投喂配方");
            Undo.RecordObject(_database, "添加投喂配方");
            AssetDatabase.AddObjectToAsset(recipe, _database);
            _database.AddRecipeReference(recipe);
            EditorUtility.SetDirty(_database);
            AssetDatabase.SaveAssetIfDirty(_database);
            _recipe = recipe;
        }

        private void DrawIngredients(SerializedProperty ingredients)
        {
            EditorGUILayout.LabelField("吃什么", EditorStyles.boldLabel);
            var materials = _database.CollectAllMaterials();
            for (int i = 0; i < ingredients.arraySize; i++)
            {
                var item = ingredients.GetArrayElementAtIndex(i);
                var mode = item.FindPropertyRelative("MatchMode");
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.PropertyField(mode, new GUIContent("素材类型"));
                        if (GUILayout.Button("移除", GUILayout.Width(52)))
                        {
                            ingredients.DeleteArrayElementAtIndex(i);
                            break;
                        }
                    }
                    var key = item.FindPropertyRelative("TargetKey");
                    if (mode.enumValueIndex == (int)CraftIngredientMatchMode.ExactId)
                        DrawIdPopup("所需素材", key, materials.Select(material => (material.Id, material.DisplayName)));
                    else
                        EditorGUILayout.PropertyField(key, new GUIContent("标签或谓词"));
                    EditorGUILayout.PropertyField(item.FindPropertyRelative("Count"), new GUIContent("数量"));
                    EditorGUILayout.PropertyField(item.FindPropertyRelative("Consume"), new GUIContent("打包时消耗素材"));
                }
            }
            if (GUILayout.Button("添加素材"))
            {
                var item = ingredients.GetArrayElementAtIndex(ingredients.arraySize++);
                item.FindPropertyRelative("MatchMode").enumValueIndex = 0;
                item.FindPropertyRelative("TargetKey").stringValue = string.Empty;
                item.FindPropertyRelative("Count").intValue = 1;
                item.FindPropertyRelative("Consume").boolValue = false;
                item.FindPropertyRelative("DistinctById").boolValue = false;
                item.FindPropertyRelative("CustomParameter").stringValue = string.Empty;
            }
        }

        private void DrawEffects(SerializedProperty effects)
        {
            EditorGUILayout.LabelField("吃完会怎样", EditorStyles.boldLabel);
            for (int i = 0; i < effects.arraySize; i++)
            {
                var effect = effects.GetArrayElementAtIndex(i);
                var kind = effect.FindPropertyRelative("Kind");
                var target = effect.FindPropertyRelative("TargetId");
                using (new EditorGUILayout.HorizontalScope())
                {
                    int nextKind = EditorGUILayout.Popup(kind.enumValueIndex, Categories, GUILayout.Width(112));
                    if (nextKind != kind.enumValueIndex)
                    {
                        kind.enumValueIndex = nextKind;
                        target.stringValue = string.Empty;
                    }
                    DrawIdPopup(null, target, Options((PetGrowthEffectKind)nextKind)
                        .Select(option => (option.Id, option.Label)));
                    if (GUILayout.Button("移除", GUILayout.Width(52)))
                    {
                        effects.DeleteArrayElementAtIndex(i);
                        break;
                    }
                }
            }
            if (GUILayout.Button("添加效果"))
            {
                var effect = effects.GetArrayElementAtIndex(effects.arraySize++);
                effect.FindPropertyRelative("Kind").enumValueIndex = 0;
                effect.FindPropertyRelative("TargetId").stringValue = string.Empty;
            }
        }

        private IEnumerable<PetGrowthOption> Options(PetGrowthEffectKind kind) => kind switch
        {
            PetGrowthEffectKind.Form => _catalog.Forms.Where(form => form?.IsReady == true),
            PetGrowthEffectKind.SpeechStyle => _catalog.SpeechStyles,
            PetGrowthEffectKind.ActionList => _catalog.ActionLists,
            PetGrowthEffectKind.Skill => _catalog.Skills,
            _ => Array.Empty<PetGrowthOption>()
        };

        private void DrawCatalog()
        {
            _category = GUILayout.Toolbar(_category, Categories);
            if (GUILayout.Button("保存候选内容"))
                AssetDatabase.SaveAssetIfDirty(_catalog);

            var serialized = new SerializedObject(_catalog);
            var list = serialized.FindProperty(CatalogProperties[_category]);
            var seen = new HashSet<string>();
            for (int i = 0; i < list.arraySize; i++)
            {
                var item = list.GetArrayElementAtIndex(i);
                var id = item.FindPropertyRelative("Id");
                var label = item.FindPropertyRelative("Label");
                bool establishedForm = _category == 0 && IsBuiltInForm(id.stringValue);
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        item.isExpanded = EditorGUILayout.Foldout(item.isExpanded, label.stringValue, true);
                        using (new EditorGUI.DisabledScope(establishedForm))
                            if (GUILayout.Button("移除", GUILayout.Width(52)))
                            {
                                list.DeleteArrayElementAtIndex(i);
                                break;
                            }
                    }
                    if (string.IsNullOrWhiteSpace(id.stringValue) || !seen.Add(id.stringValue))
                        EditorGUILayout.HelpBox("ID 必须唯一。", MessageType.Error);
                    if (!item.isExpanded)
                        continue;
                    EditorGUILayout.PropertyField(label, new GUIContent("下拉显示名称"));
                    using (new EditorGUI.DisabledScope(true))
                        EditorGUILayout.PropertyField(id, new GUIContent("存档 ID"));
                    DrawOptionFields(item, establishedForm);
                }
            }
            if (GUILayout.Button("添加候选项"))
                AddOption(list);
            serialized.ApplyModifiedProperties();
        }

        private static bool IsBuiltInForm(string id) =>
            id == DesktopPetGrowthCatalog.BlockId || id == DesktopPetGrowthCatalog.PixelId ||
            id == DesktopPetGrowthCatalog.VivianId;

        private void DrawOptionFields(SerializedProperty item, bool establishedForm)
        {
            switch (_category)
            {
                case 0:
                    var mode = item.FindPropertyRelative("Mode");
                    using (new EditorGUI.DisabledScope(establishedForm))
                        mode.enumValueIndex = EditorGUILayout.Popup("模型类型", mode.enumValueIndex, FormModes);
                    if (mode.enumValueIndex == (int)PetFormMode.Prefab)
                    {
                        var prefab = item.FindPropertyRelative("Prefab");
                        EditorGUILayout.PropertyField(prefab, new GUIContent("角色 Prefab"));
                        if (prefab.objectReferenceValue == null)
                            EditorGUILayout.HelpBox("绑定 Prefab 后，这个模型才会出现在配方下拉框里。", MessageType.Info);
                        EditorGUILayout.PropertyField(item.FindPropertyRelative("Bounds"), new GUIContent("点击范围宽高"));
                        DrawActionIds(item.FindPropertyRelative("Actions"), true);
                    }
                    if (mode.enumValueIndex != (int)PetFormMode.Vivian)
                        EditorGUILayout.PropertyField(item.FindPropertyRelative("Scale"), new GUIContent("显示缩放"));
                    break;
                case 1:
                    EditorGUILayout.PropertyField(item.FindPropertyRelative("Speaker"), new GUIContent("说话人"));
                    EditorGUILayout.PropertyField(item.FindPropertyRelative("LearnedLine"), new GUIContent("首次习得台词"));
                    EditorGUILayout.PropertyField(item.FindPropertyRelative("Lines"), new GUIContent("平时点击台词"), true);
                    break;
                case 2:
                    DrawActionIds(item.FindPropertyRelative("ActionIds"), false);
                    break;
                case 3:
                    var kind = item.FindPropertyRelative("Kind");
                    kind.enumValueIndex = EditorGUILayout.Popup("技能类型", kind.enumValueIndex, SkillKinds);
                    if (kind.enumValueIndex == (int)PetSkillKind.MakeNumberGame)
                        EditorGUILayout.PropertyField(item.FindPropertyRelative("GameRounds"), new GUIContent("出题数量"));
                    else
                    {
                        EditorGUILayout.PropertyField(item.FindPropertyRelative("Wallpaper"), new GUIContent("壁纸贴图"));
                        EditorGUILayout.PropertyField(item.FindPropertyRelative("WallpaperTint"), new GUIContent("壁纸颜色"));
                        EditorGUILayout.PropertyField(item.FindPropertyRelative("ResultLine"), new GUIContent("改造完成台词"));
                    }
                    break;
            }
        }

        private void AddOption(SerializedProperty list)
        {
            var item = list.GetArrayElementAtIndex(list.arraySize++);
            item.FindPropertyRelative("Id").stringValue = "pet_" + Guid.NewGuid().ToString("N");
            item.FindPropertyRelative("Label").stringValue = "新" + Categories[_category];
            item.isExpanded = true;
            switch (_category)
            {
                case 0:
                    item.FindPropertyRelative("Mode").enumValueIndex = (int)PetFormMode.Prefab;
                    item.FindPropertyRelative("Prefab").objectReferenceValue = null;
                    item.FindPropertyRelative("Scale").floatValue = 1;
                    item.FindPropertyRelative("Bounds").vector2Value = new Vector2(1, 2);
                    item.FindPropertyRelative("Actions").ClearArray();
                    break;
                case 1:
                    item.FindPropertyRelative("Speaker").stringValue = "薇薇安";
                    item.FindPropertyRelative("LearnedLine").stringValue = string.Empty;
                    item.FindPropertyRelative("Lines").ClearArray();
                    break;
                case 2:
                    item.FindPropertyRelative("ActionIds").ClearArray();
                    break;
                case 3:
                    item.FindPropertyRelative("Kind").enumValueIndex = 0;
                    item.FindPropertyRelative("GameRounds").intValue = 3;
                    item.FindPropertyRelative("Wallpaper").objectReferenceValue = null;
                    item.FindPropertyRelative("WallpaperTint").colorValue = Color.white;
                    item.FindPropertyRelative("ResultLine").stringValue = string.Empty;
                    break;
            }
        }

        private static void DrawActionIds(SerializedProperty list, bool withTrigger)
        {
            var actions = PetActionCatalog.All.Select(action => (action.Id, action.PickerLabel));
            for (int i = 0; i < list.arraySize; i++)
            {
                var item = list.GetArrayElementAtIndex(i);
                using (new EditorGUILayout.HorizontalScope())
                {
                    DrawIdPopup("动作", withTrigger ? item.FindPropertyRelative("ActionId") : item, actions);
                    if (withTrigger)
                        EditorGUILayout.PropertyField(item.FindPropertyRelative("AnimatorTrigger"), new GUIContent("Animator Trigger"));
                    if (GUILayout.Button("移除", GUILayout.Width(52)))
                    {
                        list.DeleteArrayElementAtIndex(i);
                        break;
                    }
                }
            }
            if (GUILayout.Button("添加动作"))
            {
                var item = list.GetArrayElementAtIndex(list.arraySize++);
                if (withTrigger)
                    item.FindPropertyRelative("AnimatorTrigger").stringValue = string.Empty;
                (withTrigger ? item.FindPropertyRelative("ActionId") : item).stringValue = string.Empty;
            }
        }

        private static void DrawIdPopup(string label, SerializedProperty property, IEnumerable<(string Id, string Label)> choices)
        {
            var options = choices.Where(choice => !string.IsNullOrWhiteSpace(choice.Id)).ToList();
            options.Insert(0, (string.Empty, "— 请选择 —"));
            int selected = options.FindIndex(choice => choice.Id == property.stringValue);
            if (selected < 0)
            {
                selected = options.Count;
                options.Add((property.stringValue, $"已缺失 · {property.stringValue}"));
            }
            string[] labels = options.Select(choice => string.IsNullOrEmpty(choice.Label) ? choice.Id : choice.Label).ToArray();
            int next = label == null ? EditorGUILayout.Popup(selected, labels) : EditorGUILayout.Popup(label, selected, labels);
            if (next != selected)
                property.stringValue = options[next].Id;
        }
    }
}
