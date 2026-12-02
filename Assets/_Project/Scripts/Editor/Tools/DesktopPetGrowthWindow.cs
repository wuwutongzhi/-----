using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using WWCraft;
using WWCraft.Editor;
using WWDialogue;
using WWDialogue.Editor;
using WWEvent;
using WWEvent.Editor;
using WWItem;
using WWItem.Editor;

namespace DesktopGame.Editor
{
    public sealed class DesktopPetGrowthWindow : EditorWindow
    {
        private const string CraftPath = "Assets/_Project/Config/DesktopCraftDatabase.asset";
        private const string CatalogPath = "Assets/_Project/Resources/DesktopPetGrowthCatalog.asset";
        private const string ItemPath = "Assets/_Project/Config/DesktopItemCatalog.asset";
        private const string TestItemPath = "Assets/_Project/Config/CraftItemPetTestItemCatalog.asset";
        private const string PetPrefabPath = "Assets/_Project/Prefabs/UI/DesktopScene/DesktopPet/DesktopPetUIView.prefab";
        private const string CompactPrefabPath = "Assets/_Project/Prefabs/UI/DesktopScene/DesktopPet/DesktopPetCompactMenu.prefab";
        private const string TestScenePath = "Assets/_Project/Scenes/CraftItemPetTest.unity";
        private static readonly string[] Categories = { "模型", "说话方式", "动作列表", "技能" };
        private static readonly string[] CatalogProperties = { "Forms", "SpeechStyles", "ActionLists", "Skills" };
        private static readonly string[] EffectLabels = { "形态", "说话方式", "动作列表", "技能", "服装" };
        private static readonly string[] SkillKinds = { "制作数列小游戏", "改造桌面壁纸" };
        private static readonly string[] FormModes = { "像素块", "像素人形", "3D 薇薇安", "自定义 Prefab" };
        private static readonly string[] MenuStyles = { "2D 简洁菜单", "3D 环形菜单" };
        private static readonly string[] Tabs = { "外观与能力", "投喂与进化", "合成配方", "候选内容" };

        [SerializeField] private CraftDatabase _database;
        [SerializeField] private CraftRecipe _recipe;
        [SerializeField] private ItemCatalog _items;
        [SerializeField] private string _formId = DesktopPetGrowthCatalog.BlockId;
        [SerializeField] private string _itemId;
        [SerializeField] private int _tab;
        private DesktopPetGrowthCatalog _catalog;
        private int _category;
        private Vector2 _navigationScroll;
        private Vector2 _scroll;

        [MenuItem("DesktopGame/养成/桌宠编辑器", false, 10)]
        private static void Open() => GetWindow<DesktopPetGrowthWindow>("桌宠编辑器");

        [MenuItem("DesktopGame/养成/投喂编辑器", false, 11)]
        private static void OpenFeeding()
        {
            var window = GetWindow<DesktopPetGrowthWindow>("桌宠编辑器");
            window._tab = 2;
            window._scroll = Vector2.zero;
        }

        private void OnEnable()
        {
            minSize = new Vector2(760, 450);
            if (_database == null)
                _database = AssetDatabase.LoadAssetAtPath<CraftDatabase>(CraftPath);
            if (_items == null)
            {
                var items = AssetDatabase.LoadAssetAtPath<ItemCatalog>(ItemPath);
                _items = items != null ? items : AssetDatabase.LoadAssetAtPath<ItemCatalog>(TestItemPath);
            }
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

            if (_catalog.FindForm(_formId) == null)
                _formId = _catalog.Forms.FirstOrDefault(form => form != null)?.Id;

            DrawToolbar();
            using (new EditorGUILayout.HorizontalScope())
            {
                DrawNavigation();
                using (new EditorGUILayout.VerticalScope())
                {
                    var form = _catalog.FindForm(_formId);
                    var archive = SelectedArchive();
                    EditorGUILayout.Space(6);
                    EditorGUILayout.LabelField(form == null ? "桌宠形态" : FormLabel(form), EditorStyles.boldLabel);
                    if (archive != null)
                        EditorGUILayout.LabelField("投喂后 · " + ArchiveLabel(archive), EditorStyles.miniLabel);
                    int tab = GUILayout.Toolbar(_tab, Tabs);
                    if (tab != _tab)
                    {
                        _scroll = Vector2.zero;
                        _tab = tab;
                        GUIUtility.ExitGUI();
                    }
                    using (var scroll = new EditorGUILayout.ScrollViewScope(_scroll))
                    {
                        _scroll = scroll.scrollPosition;
                        switch (_tab)
                        {
                            case 0: DrawForm(form, archive); break;
                            case 1: DrawArchive(form, archive); break;
                            case 2: DrawRecipes(); break;
                            case 3: DrawCatalog(); break;
                        }
                    }
                }
            }
        }

        private void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("养成与投喂", EditorStyles.miniBoldLabel, GUILayout.Width(86));
                EditorGUI.BeginChangeCheck();
                var items = (ItemCatalog)EditorGUILayout.ObjectField(_items, typeof(ItemCatalog), false, GUILayout.MinWidth(145));
                if (EditorGUI.EndChangeCheck())
                    SetItemCatalog(items);
                if (GUILayout.Button("正式目录", EditorStyles.toolbarButton, GUILayout.Width(58)))
                    SetItemCatalog(AssetDatabase.LoadAssetAtPath<ItemCatalog>(ItemPath));
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(_items == null))
                {
                    if (GUILayout.Button("WWItem", EditorStyles.toolbarButton))
                    {
                        Selection.activeObject = _items;
                        ItemCatalogWindow.Open();
                    }
                }
                using (new EditorGUI.DisabledScope(_database == null))
                    if (GUILayout.Button("WWCraft", EditorStyles.toolbarButton))
                        WWCraftEditorWindow.Open(_database, _recipe);
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                    if (GUILayout.Button("打开联调场景", EditorStyles.toolbarButton))
                        OpenTestScene();
                if (GUILayout.Button("保存", EditorStyles.toolbarButton))
                {
                    AssetDatabase.SaveAssetIfDirty(_catalog);
                    if (_items != null)
                        AssetDatabase.SaveAssetIfDirty(_items);
                    if (_recipe != null)
                        AssetDatabase.SaveAssetIfDirty(_recipe);
                }
            }
        }

        private void SetItemCatalog(ItemCatalog items)
        {
            if (_items == items)
                return;
            _items = items;
            _itemId = null;
            GUIUtility.ExitGUI();
        }

        private static void OpenTestScene()
        {
            if (EditorSceneManager.GetActiveScene().path == TestScenePath ||
                !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            EditorSceneManager.OpenScene(TestScenePath);
        }

        private void DrawNavigation()
        {
            const float navigationWidth = 240f;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(navigationWidth)))
            {
                EditorGUILayout.LabelField("形态与投喂状态", EditorStyles.boldLabel);
                using var scroll = new EditorGUILayout.ScrollViewScope(_navigationScroll, GUILayout.ExpandHeight(true));
                _navigationScroll = scroll.scrollPosition;
                foreach (var form in _catalog.Forms)
                {
                    if (form == null)
                        continue;
                    bool active = _formId == form.Id;
                    if (DrawNavigationButton(active, FormLabel(form), "编辑形态与默认交互"))
                    {
                        _formId = form.Id;
                        _itemId = null;
                        _tab = 0;
                        _scroll = Vector2.zero;
                        GUIUtility.ExitGUI();
                    }
                    if (!active || _items == null)
                        continue;
                    foreach (var item in _items.Items)
                    {
                        if (!IsFeedableArchive(item) || !ArchiveBelongsToForm(item, form.Id))
                            continue;
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            GUILayout.Space(13);
                            if (DrawNavigationButton(_itemId == item.Id, "+ " + ArchiveLabel(item), "查看这个 ZIP 的投喂效果"))
                            {
                                _itemId = item.Id;
                                _tab = 1;
                                _scroll = Vector2.zero;
                                _recipe = FindArchiveRecipe(item.Id);
                                GUIUtility.ExitGUI();
                            }
                        }
                    }
                    EditorGUILayout.Space(5);
                }
            }
            GUILayout.Space(4);
        }

        private static bool DrawNavigationButton(bool selected, string label, string tooltip)
        {
            Rect rect = GUILayoutUtility.GetRect(0f, 26f, GUILayout.ExpandWidth(true));
            if (selected)
            {
                Color background = EditorGUIUtility.isProSkin ? new Color(0.15f, 0.34f, 0.47f) : new Color(0.65f, 0.80f, 0.91f);
                EditorGUI.DrawRect(rect, background);
            }
            rect.xMin += 6f;
            return GUI.Button(rect, new GUIContent(label, tooltip), selected ? EditorStyles.boldLabel : EditorStyles.label);
        }

        private static bool IsFeedableArchive(ItemDefinition item) =>
            item?.GetPayload<DesktopFileItemPayload>()?.Kind == ComputerFileKind.Archive;

        private bool ArchiveBelongsToForm(ItemDefinition item, string formId)
        {
            var rule = _catalog.FindFeedRule(item.Id);
            if (rule == null)
                return formId == DesktopPetGrowthCatalog.BlockId;
            string evolutionTarget = EvolutionTarget(rule);
            if (!string.IsNullOrEmpty(evolutionTarget))
                return evolutionTarget == formId;
            return string.IsNullOrEmpty(rule.RequiredFormId) || rule.RequiredFormId == formId;
        }

        private ItemDefinition SelectedArchive() =>
            _items != null && _items.TryGetItem(_itemId, out var item) && IsFeedableArchive(item) ? item : null;

        private static string FormLabel(PetFormOption form) => form.Id == DesktopPetGrowthCatalog.BlockId
            ? "初版 · " + form.Label
            : form.Label;

        private static string ArchiveLabel(ItemDefinition item)
        {
            string name = string.IsNullOrWhiteSpace(item.DisplayName) ? item.Id : item.DisplayName;
            return name.EndsWith(ComputerFileExtensions.Zip, StringComparison.OrdinalIgnoreCase) ? name : name + ComputerFileExtensions.Zip;
        }

        private static string EvolutionTarget(PetFeedRule rule) => rule?.Effects?.LastOrDefault(
            effect => effect?.Kind == PetGrowthEffectKind.Form)?.TargetId;

        private void DrawForm(PetFormOption form, ItemDefinition archive)
        {
            if (form == null)
            {
                EditorGUILayout.HelpBox("在「候选内容」创建一个形态后开始配置。", MessageType.Info);
                return;
            }

            var serialized = new SerializedObject(_catalog);
            var item = FindEntry(serialized.FindProperty("Forms"), form.Id);
            if (item == null)
                return;

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("外观与交互", EditorStyles.boldLabel);
                EditorGUILayout.PropertyField(item.FindPropertyRelative("Label"), new GUIContent("形态名称"));
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.PropertyField(item.FindPropertyRelative("Id"), new GUIContent("存档 ID"));
                DrawOptionFields(item, IsBuiltInForm(form.Id), 0);

                var uiStyle = item.FindPropertyRelative("UiStyle");
                uiStyle.enumValueIndex = EditorGUILayout.Popup("交互菜单", uiStyle.enumValueIndex, MenuStyles);
                bool radial = uiStyle.enumValueIndex == (int)PetFormUiStyle.Radial;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(radial ? PetPrefabPath : CompactPrefabPath);
                using (new EditorGUI.DisabledScope(prefab == null))
                    if (GUILayout.Button(radial ? "编辑 3D 环形菜单 Prefab" : "编辑 2D 交互菜单 Prefab"))
                        AssetDatabase.OpenAsset(prefab);
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("动作与能力", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("基础操作", "投喂、收起");
                EditorGUILayout.PropertyField(item.FindPropertyRelative("AllowMove"), new GUIContent("允许拖动桌宠"));
                using (new EditorGUI.DisabledScope(form.Mode != PetFormMode.Vivian))
                {
                    EditorGUILayout.PropertyField(item.FindPropertyRelative("AllowRotation"), new GUIContent("允许旋转"));
                    EditorGUILayout.PropertyField(item.FindPropertyRelative("AllowOutfits"), new GUIContent("允许换装"));
                }
                EditorGUILayout.LabelField("默认可用动作", EditorStyles.miniBoldLabel);
                DrawActionIds(item.FindPropertyRelative("DefaultActions"), false);
                EditorGUILayout.HelpBox("在左侧选 ZIP 查看投喂后会新增的入口和动作。", MessageType.None);
            }
            serialized.ApplyModifiedProperties();

            if (archive != null)
                DrawArchivePreview(form, archive);
        }

        private void DrawArchive(PetFormOption form, ItemDefinition archive)
        {
            if (archive == null)
            {
                EditorGUILayout.HelpBox("从左侧选择一个 ZIP，查看和编辑它在桌宠侧的投喂反应规则。", MessageType.Info);
                return;
            }

            DrawArchivePreview(form, archive);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("WWItem 物品信息（只读概览）", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("物品 ID", archive.Id);
                EditorGUILayout.LabelField("ZIP 名称", ArchiveLabel(archive));
                if (!string.IsNullOrWhiteSpace(archive.Description))
                    EditorGUILayout.LabelField("物品说明", archive.Description, EditorStyles.wordWrappedLabel);
                if (_items != null && GUILayout.Button("在 WWItem 物品编辑器中编辑名称/图标"))
                {
                    Selection.activeObject = _items;
                    ItemCatalogWindow.Open();
                }
            }

            var serialized = new SerializedObject(_catalog);
            var feedRules = serialized.FindProperty("FeedRules");
            var ruleProp = FindFeedRuleProperty(feedRules, archive.Id);
            if (ruleProp == null)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.HelpBox("该 ZIP 尚未在桌宠内容库中配置投喂反应规则（FeedRules）。", MessageType.Warning);
                    if (GUILayout.Button("为这个 ZIP 创建投喂规则"))
                    {
                        int index = feedRules.arraySize++;
                        var created = feedRules.GetArrayElementAtIndex(index);
                        created.FindPropertyRelative("ArchiveItemId").stringValue = archive.Id;
                        created.FindPropertyRelative("RequiredFormId").stringValue = string.Empty;
                        created.FindPropertyRelative("ConsumeOnFeed").boolValue = true;
                        created.FindPropertyRelative("Effects").ClearArray();
                        serialized.ApplyModifiedProperties();
                        GUIUtility.ExitGUI();
                    }
                }
            }
            else
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField("桌宠投喂反应规则（PetFeedRule）", EditorStyles.boldLabel);
                    var requiredForm = ruleProp.FindPropertyRelative("RequiredFormId");
                    if (requiredForm != null)
                        DrawIdPopup("投喂所需形态", requiredForm, _catalog.Forms.Where(candidate => candidate != null)
                            .Select(candidate => (candidate.Id, candidate.Label)), "任意形态");
                    EditorGUILayout.PropertyField(ruleProp.FindPropertyRelative("ConsumeOnFeed"), new GUIContent("投喂成功后消耗"));
                    DrawEffects(ruleProp.FindPropertyRelative("Effects"));
                }
                serialized.ApplyModifiedProperties();
            }

            string feedEventKey = DesktopEventKeys.PetFed(archive.Id);
            var dialogueDb = AssetDatabase.LoadAssetAtPath<DialogueDatabase>(DesktopEventAssetSync.VivianDialoguePath);
            var eventCatalog = AssetDatabase.LoadAssetAtPath<EventCatalog>(DesktopEventAssetSync.EventCatalogPath);
            var feedEntry = FindFeedDialogueEntry(dialogueDb, feedEventKey);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("WWEvent 事件与 WWDialogue 投喂台词", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("触发事件 Key", feedEventKey);
                if (feedEntry?.Conversation?.Lines?.Count > 0)
                {
                    foreach (var line in feedEntry.Conversation.Lines)
                    {
                        if (line == null)
                            continue;
                        string staging = !string.IsNullOrEmpty(line.ExpressionKey) || !string.IsNullOrEmpty(line.ActionKey)
                            ? $" [{line.ExpressionKey} / {line.ActionKey}]"
                            : string.Empty;
                        EditorGUILayout.LabelField($"台词{staging}", line.Text, EditorStyles.wordWrappedLabel);
                    }
                }
                else
                {
                    EditorGUILayout.HelpBox($"尚未在 VivianDialogueDatabase 中配置 TriggerEventKey = \"{feedEventKey}\" 的台词入口（运行时将自动退回通用提示）。", MessageType.Info);
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(dialogueDb == null))
                        if (GUILayout.Button("在 WWDialogue 中编辑台词"))
                            DialogueEditorWindow.Open(dialogueDb);
                    using (new EditorGUI.DisabledScope(eventCatalog == null))
                        if (GUILayout.Button("在 WWEvent 中查看事件"))
                            WWEventStudioWindow.Open(eventCatalog);
                }
            }

            var recipe = FindArchiveRecipe(archive.Id);
            if (recipe != null && GUILayout.Button("查看对应 WWCraft 配方"))
                WWCraftEditorWindow.Open(_database, recipe);
        }

        private void DrawArchivePreview(PetFormOption form, ItemDefinition archive)
        {
            var rule = _catalog.FindFeedRule(archive.Id);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("投喂结果预览", EditorStyles.boldLabel);
                if (rule == null)
                {
                    EditorGUILayout.LabelField("未配置投喂反应规则", EditorStyles.miniLabel);
                    return;
                }

                string evolutionTarget = EvolutionTarget(rule);
                var origin = _catalog.FindForm(rule.RequiredFormId) ?? (string.IsNullOrEmpty(evolutionTarget) ? form : null);
                var destination = _catalog.FindForm(evolutionTarget) ?? form;
                using (new EditorGUILayout.HorizontalScope())
                {
                    DrawPreviewForm("投喂前", origin, "任意可投喂的形态");
                    DrawPreviewForm("投喂后", destination, "—");
                }
                var dialogueDb = AssetDatabase.LoadAssetAtPath<DialogueDatabase>(DesktopEventAssetSync.VivianDialoguePath);
                var feedEntry = FindFeedDialogueEntry(dialogueDb, DesktopEventKeys.PetFed(archive.Id));
                string previewLine = feedEntry?.Conversation?.Lines?.FirstOrDefault(l => l != null && !string.IsNullOrWhiteSpace(l.Text))?.Text;
                if (!string.IsNullOrWhiteSpace(previewLine))
                    EditorGUILayout.LabelField(previewLine, EditorStyles.wordWrappedLabel);
                foreach (var effect in rule.Effects ?? Enumerable.Empty<PetGrowthEffect>())
                {
                    if (effect == null)
                        continue;
                    var effectOptions = EffectOptions(effect.Kind);
                    string label = effectOptions.FirstOrDefault(option => option.Id == effect.TargetId).Label;
                    EditorGUILayout.LabelField(EffectLabel(effect.Kind), string.IsNullOrWhiteSpace(label) ? effect.TargetId : label);
                    if (effect.Kind == PetGrowthEffectKind.SpeechStyle)
                    {
                        var speech = _catalog.FindSpeech(effect.TargetId);
                        if (speech?.Lines?.Length > 0)
                            EditorGUILayout.LabelField("日常台词 · " + speech.Lines[0], EditorStyles.wordWrappedLabel);
                    }
                    if (effect.Kind == PetGrowthEffectKind.ActionList && _catalog.FindActionList(effect.TargetId) is { } actions)
                    {
                        string names = string.Join("、", actions.ActionIds.Where(PetActionCatalog.Exists)
                            .Select(actionId => PetActionCatalog.GetOrDefault(actionId).WheelLabel));
                        EditorGUILayout.LabelField(names, EditorStyles.wordWrappedLabel);
                    }
                }
                if (!string.IsNullOrEmpty(rule.RequiredFormId) && rule.RequiredFormId != form?.Id)
                    EditorGUILayout.LabelField("需要先切换到「" + (_catalog.FindForm(rule.RequiredFormId)?.Label ?? rule.RequiredFormId) + "」。", EditorStyles.wordWrappedLabel);
            }
        }

        private static SerializedProperty FindFeedRuleProperty(SerializedProperty feedRules, string archiveItemId)
        {
            if (feedRules == null || string.IsNullOrEmpty(archiveItemId))
                return null;
            for (int i = 0; i < feedRules.arraySize; i++)
            {
                var element = feedRules.GetArrayElementAtIndex(i);
                var idProp = element.FindPropertyRelative("ArchiveItemId");
                if (idProp != null && string.Equals(idProp.stringValue?.Trim(), archiveItemId, StringComparison.OrdinalIgnoreCase))
                    return element;
            }
            return null;
        }

        private static void DrawPreviewForm(string title, PetFormOption form, string fallback)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.ExpandWidth(true)))
            {
                EditorGUILayout.LabelField(title, EditorStyles.miniLabel);
                EditorGUILayout.LabelField(form?.Label ?? fallback, EditorStyles.boldLabel);
                if (form != null)
                    EditorGUILayout.LabelField(MenuStyles[(int)form.UiStyle], EditorStyles.miniLabel);
            }
        }

        private static DialogueEntry FindFeedDialogueEntry(DialogueDatabase db, string eventKey)
        {
            if (db == null || string.IsNullOrWhiteSpace(eventKey))
                return null;
            return db.Entries.FirstOrDefault(e =>
                e != null &&
                (e.Triggers & DialogueTrigger.Event) != 0 &&
                string.Equals(e.TriggerEventKey?.Trim(), eventKey, StringComparison.OrdinalIgnoreCase));
        }

        private CraftRecipe FindArchiveRecipe(string itemId) => _database?.Recipes.FirstOrDefault(recipe =>
            recipe?.Outputs?.Any(output => string.Equals(output?.Id, itemId, StringComparison.OrdinalIgnoreCase)) == true);

        private static SerializedProperty FindEntry(SerializedProperty list, string id)
        {
            for (int i = 0; i < list.arraySize; i++)
            {
                var element = list.GetArrayElementAtIndex(i);
                if (element.FindPropertyRelative("Id")?.stringValue == id)
                    return element;
            }
            return null;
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
            EditorGUILayout.PropertyField(payload.FindPropertyRelative("ConsumeSourceFolder"), new GUIContent("打包后删除源文件夹"));
            EditorGUILayout.PropertyField(serialized.FindProperty("Enabled"), new GUIContent("启用"));
            EditorGUILayout.PropertyField(serialized.FindProperty("Priority"), new GUIContent("匹配优先级"));
            EditorGUILayout.PropertyField(serialized.FindProperty("PoolMatchMode"), new GUIContent("匹配模式"));
            DrawIngredients(serialized.FindProperty("Ingredients"));
            EditorGUILayout.PropertyField(serialized.FindProperty("Outputs"), new GUIContent("WWItem 产物 ID"), true);
            var outputItem = _items?.Items.FirstOrDefault(candidate => IsFeedableArchive(candidate) &&
                _recipe.Outputs?.Any(output => string.Equals(output?.Id, candidate.Id, StringComparison.OrdinalIgnoreCase)) == true);
            if (outputItem != null)
            {
                EditorGUILayout.HelpBox("「" + ArchiveLabel(outputItem) + "」的投喂效果由桌宠侧 PetFeedRule 按 ItemId 管理。", MessageType.Info);
                if (GUILayout.Button("前往「投喂与进化」编辑该 ZIP 的桌宠反应"))
                {
                    var rule = _catalog.FindFeedRule(outputItem.Id);
                    _formId = EvolutionTarget(rule)
                        ?? (string.IsNullOrEmpty(rule?.RequiredFormId) ? _formId : rule.RequiredFormId);
                    _itemId = outputItem.Id;
                    _tab = 1;
                    _scroll = Vector2.zero;
                    serialized.ApplyModifiedProperties();
                    GUIUtility.ExitGUI();
                }
            }
            else
            {
                EditorGUILayout.HelpBox("请在 Outputs 中绑定一个 WWItem 的 .zip 物品 ID（WWCraft 只负责将原料合成为物品 ID）。", MessageType.Warning);
            }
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
            EditorGUILayout.LabelField("吃什么（WWItem 原料）", EditorStyles.boldLabel);
            var itemChoices = _items != null && _items.Items != null
                ? _items.Items
                    .Where(item => item != null && !string.IsNullOrWhiteSpace(item.Id))
                    .Select(item => (item.Id, string.IsNullOrWhiteSpace(item.DisplayName) ? item.Id : $"{item.DisplayName} ({item.Id})"))
                    .ToList()
                : new List<(string Id, string Label)>();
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
                        DrawIdPopup("所需素材", key, itemChoices);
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
                    int nextKind = EditorGUILayout.Popup(kind.enumValueIndex, EffectLabels, GUILayout.Width(100));
                    if (nextKind != kind.enumValueIndex)
                    {
                        kind.enumValueIndex = nextKind;
                        target.stringValue = string.Empty;
                    }
                    DrawIdPopup(null, target, EffectOptions((PetGrowthEffectKind)nextKind));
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

        private static string EffectLabel(PetGrowthEffectKind kind) => (uint)kind < EffectLabels.Length
            ? EffectLabels[(int)kind]
            : kind.ToString();

        private IEnumerable<(string Id, string Label)> EffectOptions(PetGrowthEffectKind kind)
        {
            if (kind == PetGrowthEffectKind.Outfit)
                return new[] { (VivianOutfitIds.Default, "默认服装"), (VivianOutfitIds.Swimsuit, "海边泳装") };

            IEnumerable<PetGrowthOption> options = kind switch
            {
                PetGrowthEffectKind.Form => _catalog.Forms.Where(form => form?.IsReady == true),
                PetGrowthEffectKind.SpeechStyle => _catalog.SpeechStyles,
                PetGrowthEffectKind.ActionList => _catalog.ActionLists,
                PetGrowthEffectKind.Skill => _catalog.Skills,
                _ => Array.Empty<PetGrowthOption>()
            };
            return options.Where(option => option != null).Select(option => (option.Id, option.Label));
        }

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
                    DrawOptionFields(item, establishedForm, _category);
                }
            }
            if (GUILayout.Button("添加候选项"))
                AddOption(list);
            serialized.ApplyModifiedProperties();
        }

        private static bool IsBuiltInForm(string id) =>
            id == DesktopPetGrowthCatalog.BlockId || id == DesktopPetGrowthCatalog.PixelId ||
            id == DesktopPetGrowthCatalog.VivianId;

        private static void DrawOptionFields(SerializedProperty item, bool establishedForm, int category)
        {
            switch (category)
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
                    else if (mode.enumValueIndex == (int)PetFormMode.PixelBlock ||
                             mode.enumValueIndex == (int)PetFormMode.PixelPerson)
                    {
                        var idle = item.FindPropertyRelative("IdleSprite");
                        EditorGUILayout.PropertyField(idle, new GUIContent("待机 Sprite"));
                        EditorGUILayout.PropertyField(item.FindPropertyRelative("ReactionSprite"), new GUIContent("互动 Sprite"));
                        if (idle.objectReferenceValue == null)
                            EditorGUILayout.HelpBox("待机 Sprite 未绑定。请放入导入的美术资产。", MessageType.Warning);
                        EditorGUILayout.PropertyField(item.FindPropertyRelative("Bounds"), new GUIContent("点击范围宽高"));
                    }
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
                        EditorGUILayout.PropertyField(item.FindPropertyRelative("ApplyWallpaperOnUnlock"), new GUIContent("学会时立即换上"));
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
                    item.FindPropertyRelative("UiStyle").enumValueIndex = 0;
                    item.FindPropertyRelative("Prefab").objectReferenceValue = null;
                    item.FindPropertyRelative("IdleSprite").objectReferenceValue = null;
                    item.FindPropertyRelative("ReactionSprite").objectReferenceValue = null;
                    item.FindPropertyRelative("Scale").floatValue = 1;
                    item.FindPropertyRelative("Bounds").vector2Value = new Vector2(1, 2);
                    item.FindPropertyRelative("Actions").ClearArray();
                    item.FindPropertyRelative("DefaultActions").ClearArray();
                    item.FindPropertyRelative("AllowMove").boolValue = true;
                    item.FindPropertyRelative("AllowOutfits").boolValue = false;
                    item.FindPropertyRelative("AllowRotation").boolValue = false;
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
                    item.FindPropertyRelative("ApplyWallpaperOnUnlock").boolValue = false;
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
                    using (new EditorGUI.DisabledScope(i == 0))
                    {
                        if (GUILayout.Button(new GUIContent("↑", "向前移动"), GUILayout.Width(24)))
                        {
                            list.MoveArrayElement(i, i - 1);
                            break;
                        }
                    }
                    using (new EditorGUI.DisabledScope(i == list.arraySize - 1))
                    {
                        if (GUILayout.Button(new GUIContent("↓", "向后移动"), GUILayout.Width(24)))
                        {
                            list.MoveArrayElement(i, i + 1);
                            break;
                        }
                    }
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

        private static void DrawIdPopup(string label, SerializedProperty property,
            IEnumerable<(string Id, string Label)> choices, string emptyLabel = "— 请选择 —")
        {
            var options = choices.Where(choice => !string.IsNullOrWhiteSpace(choice.Id)).ToList();
            options.Insert(0, (string.Empty, emptyLabel));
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
