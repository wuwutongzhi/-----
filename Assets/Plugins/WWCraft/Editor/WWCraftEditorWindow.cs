using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace WWCraft.Editor
{
    public sealed class WWCraftEditorWindow : EditorWindow
    {
        private enum LeftTab { Materials, Recipes, Sandbox, Validate }

        private sealed class SandboxPoolItem
        {
            public string Id;
            public int Count = 1;
            public string CustomTags = string.Empty;
        }

        private const string CustomSentinel = "__WWCRAFT_CUSTOM__";
        private static string DatabasePref => "WWCraft.LastDatabase." + Application.dataPath;

        [SerializeField] private CraftDatabase _database;
        [SerializeField] private LeftTab _leftTab = LeftTab.Recipes;
        [SerializeField] private int _selectedMaterialIndex = 0;
        [SerializeField] private int _selectedRecipeIndex = 0;

        private readonly List<SandboxPoolItem> _sandboxPool = new();
        private string _sandboxSelectedMaterialId = string.Empty;
        private string _sandboxLastSummary = string.Empty;
        private bool _sandboxLastSuccess;
        private readonly List<string> _sandboxDetailLines = new();

        private ObjectField _databaseField;
        private Label _summaryBadgeLabel;
        private VisualElement _leftTabBar;
        private VisualElement _filterHost;
        private ToolbarSearchField _searchField;
        private Button _addBtn;
        private ScrollView _leftList;
        private ScrollView _detailScroll;
        private string _searchQuery = string.Empty;
        private string _recipeGroupFilter = "全部";
        private string _materialCategoryFilter = "全部";

        [MenuItem("WW/Craft/合成编辑器 (WWCraft Studio)", false, 110)]
        public static void Open()
        {
            if (Selection.activeObject is CraftDatabase db)
                Open(db);
            else if (Selection.activeObject is CraftRecipe recipe)
                Open(FindOwningDatabase(recipe), recipe);
            else
                Open(null);
        }

        public static void Open(CraftDatabase database, CraftRecipe selectRecipe = null)
        {
            var win = GetWindow<WWCraftEditorWindow>();
            win.titleContent = new GUIContent("WWCraft Studio");
            win.minSize = new Vector2(920f, 560f);
            if (database != null)
            {
                if (selectRecipe != null)
                    win._leftTab = LeftTab.Recipes;
                win.SetDatabase(database, selectRecipe);
            }
            win.Show();
            win.Focus();
        }

        public static void OpenToValidation(CraftDatabase database)
        {
            var win = GetWindow<WWCraftEditorWindow>();
            win.titleContent = new GUIContent("WWCraft Studio");
            win.minSize = new Vector2(920f, 560f);
            win._leftTab = LeftTab.Validate;
            if (database != null)
                win.SetDatabase(database);
            else
                win.RefreshAll();
            win.Show();
            win.Focus();
        }

        [OnOpenAsset(1)]
        private static bool OnOpenAsset(int instanceID, int line)
        {
#if UNITY_6000_3_OR_NEWER
            var obj = EditorUtility.EntityIdToObject(instanceID);
#else
            var obj = EditorUtility.InstanceIDToObject(instanceID);
#endif
            if (obj is CraftDatabase db)
            {
                Open(db);
                return true;
            }
            if (obj is CraftRecipe recipe)
            {
                var owner = FindOwningDatabase(recipe);
                if (owner != null)
                {
                    Open(owner, recipe);
                    return true;
                }
            }
            return false;
        }

        private static CraftDatabase FindOwningDatabase(CraftRecipe recipe)
        {
            if (recipe == null) return null;
            string path = AssetDatabase.GetAssetPath(recipe);
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<CraftDatabase>(path);
        }

        private void OnEnable()
        {
            Undo.undoRedoPerformed += OnUndoRedo;
            CraftKeyRegistry.Refresh();
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            SaveDatabase();
        }

        private void OnUndoRedo()
        {
            RefreshAll();
        }

        public void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear();

            var scriptPath = AssetDatabase.GetAssetPath(MonoScript.FromScriptableObject(this));
            var uss = AssetDatabase.LoadAssetAtPath<StyleSheet>(Path.ChangeExtension(scriptPath, ".uss"));
            if (uss != null && !root.styleSheets.Contains(uss))
                root.styleSheets.Add(uss);
            root.AddToClassList("wwc-window");

            CraftKeyRegistry.Refresh();
            BuildToolbar(root);
            BuildWorkspace(root);

            if (_database == null)
            {
                var found = Selection.activeObject as CraftDatabase;
                if (found == null)
                {
                    string prefGuid = EditorPrefs.GetString(DatabasePref, string.Empty);
                    if (!string.IsNullOrEmpty(prefGuid))
                        found = AssetDatabase.LoadAssetAtPath<CraftDatabase>(AssetDatabase.GUIDToAssetPath(prefGuid));
                }
                if (found == null)
                {
                    var guids = AssetDatabase.FindAssets("t:CraftDatabase");
                    if (guids.Length > 0)
                        found = AssetDatabase.LoadAssetAtPath<CraftDatabase>(AssetDatabase.GUIDToAssetPath(guids[0]));
                }

                if (found != null)
                    SetDatabase(found);
                else
                    RefreshAll();
            }
            else
            {
                SetDatabase(_database);
            }
        }

        private void BuildToolbar(VisualElement root)
        {
            var toolbar = new Toolbar();

            var label = new Label("合成库资产");
            label.AddToClassList("wwc-toolbar-label");
            toolbar.Add(label);

            _databaseField = new ObjectField { objectType = typeof(CraftDatabase), allowSceneObjects = false };
            _databaseField.style.width = 230f;
            _databaseField.RegisterValueChangedCallback(evt => SetDatabase(evt.newValue as CraftDatabase));
            toolbar.Add(_databaseField);

            toolbar.Add(new ToolbarButton(CreateNewDatabase) { text = "新建合成库" });
            toolbar.Add(new ToolbarButton(() =>
            {
                if (_database != null)
                {
                    Selection.activeObject = _database;
                    EditorGUIUtility.PingObject(_database);
                }
            }) { text = "定位" });

            toolbar.Add(new ToolbarButton(() =>
            {
                CraftKeyRegistry.Refresh();
                RefreshAll();
            }) { text = "↻ 刷新" });

            _summaryBadgeLabel = new Label();
            _summaryBadgeLabel.AddToClassList("wwc-toolbar-badge");
            toolbar.Add(_summaryBadgeLabel);

            toolbar.Add(new ToolbarSpacer { flex = true });

            toolbar.Add(new ToolbarButton(SaveDatabase) { text = "保存" });

            root.Add(toolbar);
        }

        private void BuildWorkspace(VisualElement root)
        {
            var split = new TwoPaneSplitView(0, 340f, TwoPaneSplitViewOrientation.Horizontal);
            split.AddToClassList("wwc-grow");

            // Left pane
            var leftPane = new VisualElement();
            leftPane.AddToClassList("wwc-panel");
            leftPane.style.minWidth = 280f;

            _leftTabBar = new VisualElement();
            _leftTabBar.AddToClassList("wwc-tab-bar");
            _leftTabBar.Add(CreateTabButton("素材库", LeftTab.Materials));
            _leftTabBar.Add(CreateTabButton("配方", LeftTab.Recipes));
            _leftTabBar.Add(CreateTabButton("沙盒", LeftTab.Sandbox));
            _leftTabBar.Add(CreateTabButton("校验", LeftTab.Validate));
            leftPane.Add(_leftTabBar);

            var header = new VisualElement();
            header.AddToClassList("wwc-header");
            var headerTitle = new Label("列表") { name = "LeftHeaderTitle" };
            headerTitle.AddToClassList("wwc-header-title");
            header.Add(headerTitle);

            _addBtn = new Button(OnAddClicked) { text = "+ 新建" };
            _addBtn.AddToClassList("wwc-small-btn");
            _addBtn.AddToClassList("wwc-primary-btn");
            header.Add(_addBtn);
            leftPane.Add(header);

            _filterHost = new VisualElement();
            _filterHost.style.marginBottom = 4f;
            leftPane.Add(_filterHost);

            _searchField = new ToolbarSearchField();
            _searchField.AddToClassList("wwc-search");
            _searchField.RegisterValueChangedCallback(evt =>
            {
                _searchQuery = evt.newValue ?? string.Empty;
                RefreshLeftList();
            });
            leftPane.Add(_searchField);

            _leftList = new ScrollView();
            _leftList.AddToClassList("wwc-grow");
            leftPane.Add(_leftList);

            // Right pane
            var rightPane = new VisualElement();
            rightPane.AddToClassList("wwc-panel");
            rightPane.AddToClassList("wwc-grow");

            _detailScroll = new ScrollView();
            _detailScroll.AddToClassList("wwc-grow");
            rightPane.Add(_detailScroll);

            split.Add(leftPane);
            split.Add(rightPane);
            root.Add(split);
        }

        private Button CreateTabButton(string text, LeftTab tab)
        {
            var btn = new Button(() =>
            {
                _leftTab = tab;
                RefreshAll();
            }) { text = text, userData = tab };
            btn.AddToClassList("wwc-tab-btn");
            return btn;
        }

        private void SetDatabase(CraftDatabase db, CraftRecipe selectRecipe = null)
        {
            _database = db;
            if (_databaseField != null)
                _databaseField.SetValueWithoutNotify(_database);

            if (_database != null)
            {
                string path = AssetDatabase.GetAssetPath(_database);
                if (!string.IsNullOrEmpty(path))
                    EditorPrefs.SetString(DatabasePref, AssetDatabase.AssetPathToGUID(path));

                if (selectRecipe != null && _database.Recipes != null)
                {
                    for (int i = 0; i < _database.Recipes.Count; i++)
                    {
                        if (_database.Recipes[i] == selectRecipe)
                        {
                            _selectedRecipeIndex = i;
                            break;
                        }
                    }
                }
            }

            RefreshAll();
        }

        private void CreateNewDatabase()
        {
            string path = EditorUtility.SaveFilePanelInProject(
                "创建 WWCraft 合成库资产",
                "CraftDatabase",
                "asset",
                "选择保存 CraftDatabase 资产的位置",
                "Assets");
            if (string.IsNullOrEmpty(path))
                return;

            var db = CreateInstance<CraftDatabase>();
            db.DatabaseName = Path.GetFileNameWithoutExtension(path);
            AssetDatabase.CreateAsset(db, path);
            AssetDatabase.SaveAssets();
            SetDatabase(db);
        }

        private void SaveDatabase()
        {
            if (_database == null)
                return;
            EditorUtility.SetDirty(_database);
            if (_database.Recipes != null)
            {
                for (int i = 0; i < _database.Recipes.Count; i++)
                {
                    if (_database.Recipes[i] != null)
                        EditorUtility.SetDirty(_database.Recipes[i]);
                }
            }
            AssetDatabase.SaveAssets();
        }

        // ==================== Unified Material & Tag Aggregation ====================

        private List<CraftMaterialDescriptor> CollectEffectiveMaterials()
        {
            var list = new List<CraftMaterialDescriptor>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1. Built-in database materials + external shared libraries take top priority
            if (_database != null)
            {
                var dbMats = _database.CollectAllMaterials();
                for (int i = 0; i < dbMats.Count; i++)
                {
                    var m = dbMats[i];
                    if (m == null || string.IsNullOrWhiteSpace(m.Id))
                        continue;
                    string id = m.Id.Trim();
                    if (!seen.Add(id))
                        continue;

                    list.Add(new CraftMaterialDescriptor
                    {
                        Id = id,
                        DisplayName = m.DisplayName,
                        Category = m.Category,
                        Extension = m.Category,
                        Tags = m.Tags != null ? new List<string>(m.Tags) : new List<string>(),
                        PreviewSprite = m.Icon,
                        AccentColor = m.AccentColor,
                        SourceProvider = _database.name
                    });
                }
            }

            // 2. Optional external ICraftKeyProvider materials (for large projects with external tables)
            var extMats = CraftKeyRegistry.Materials;
            for (int i = 0; i < extMats.Count; i++)
            {
                var em = extMats[i];
                if (em == null || string.IsNullOrWhiteSpace(em.Id))
                    continue;
                if (seen.Add(em.Id.Trim()))
                    list.Add(em);
            }

            return list;
        }

        private bool TryFindEffectiveMaterial(string id, out CraftMaterialDescriptor desc)
        {
            desc = null;
            if (string.IsNullOrWhiteSpace(id))
                return false;

            string target = id.Trim();
            if (_database != null)
            {
                var m = _database.GetMaterialById(target);
                if (m != null)
                {
                    desc = new CraftMaterialDescriptor
                    {
                        Id = m.Id.Trim(),
                        DisplayName = m.DisplayName,
                        Category = m.Category,
                        Extension = m.Category,
                        Tags = m.Tags != null ? new List<string>(m.Tags) : new List<string>(),
                        PreviewSprite = m.Icon,
                        AccentColor = m.AccentColor,
                        SourceProvider = _database.name
                    };
                    return true;
                }
            }

            return CraftKeyRegistry.TryGetMaterial(target, out desc);
        }

        private List<string> CollectEffectiveTags()
        {
            var tagSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (_database != null)
            {
                var dbTags = _database.CollectAllTags();
                for (int i = 0; i < dbTags.Count; i++)
                    tagSet.Add(dbTags[i]);
            }

            var extTags = CraftKeyRegistry.Tags;
            for (int i = 0; i < extTags.Count; i++)
                tagSet.Add(extTags[i]);

            var list = new List<string>(tagSet);
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }

        // ==================== Refresh & Tab State ====================

        private void RefreshAll()
        {
            UpdateToolbarBadges();
            UpdateTabVisuals();
            RefreshFilterDropdown();
            RefreshLeftList();
            RefreshDetailPane();
        }

        private void UpdateToolbarBadges()
        {
            if (_summaryBadgeLabel == null)
                return;
            int mats = CollectEffectiveMaterials().Count;
            int recipes = _database?.Recipes?.Count ?? 0;
            int tags = CollectEffectiveTags().Count;
            _summaryBadgeLabel.text = $"素材 {mats}  |  配方 {recipes}  |  标签 {tags}";
        }

        private void UpdateTabVisuals()
        {
            if (_leftTabBar != null)
            {
                foreach (var child in _leftTabBar.Children())
                {
                    if (child is Button btn && btn.userData is LeftTab tab)
                        btn.EnableInClassList("wwc-tab-active", tab == _leftTab);
                }
            }

            var headerTitle = rootVisualElement.Q<Label>("LeftHeaderTitle");
            bool externalOnly = _database != null && _database.UseExternalItemProviderOnly;
            if (headerTitle != null)
            {
                headerTitle.text = _leftTab switch
                {
                    LeftTab.Materials => externalOnly
                        ? $"外部物品源 ({CraftKeyRegistry.Materials.Count})"
                        : $"内置素材库 ({_database?.Materials?.Count ?? 0})",
                    LeftTab.Recipes => $"配方列表 ({_database?.Recipes?.Count ?? 0})",
                    LeftTab.Sandbox => "离线试算沙盒池",
                    _ => "静态校验结果"
                };
            }

            bool showSearch = _leftTab == LeftTab.Materials || _leftTab == LeftTab.Recipes;
            bool showAdd = _leftTab == LeftTab.Recipes || (_leftTab == LeftTab.Materials && !externalOnly);
            if (_addBtn != null)
            {
                _addBtn.style.display = showAdd ? DisplayStyle.Flex : DisplayStyle.None;
                _addBtn.text = _leftTab == LeftTab.Materials ? "+ 新建素材" : "+ 新建配方";
            }
            if (_searchField != null)
                _searchField.style.display = showSearch ? DisplayStyle.Flex : DisplayStyle.None;
            if (_filterHost != null)
                _filterHost.style.display = showSearch ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void RefreshFilterDropdown()
        {
            if (_filterHost == null)
                return;
            _filterHost.Clear();

            if (_database == null)
                return;

            if (_leftTab == LeftTab.Materials)
            {
                var cats = new List<string> { "全部" };
                cats.AddRange(_database.CollectDistinctMaterialCategories());
                if (!cats.Contains(_materialCategoryFilter))
                    _materialCategoryFilter = "全部";

                var popup = new PopupField<string>("分类筛选", cats, _materialCategoryFilter);
                popup.RegisterValueChangedCallback(evt =>
                {
                    _materialCategoryFilter = evt.newValue;
                    RefreshLeftList();
                });
                _filterHost.Add(popup);
            }
            else if (_leftTab == LeftTab.Recipes)
            {
                var groups = new List<string> { "全部" };
                groups.AddRange(_database.CollectDistinctGroups());
                if (!groups.Contains(_recipeGroupFilter))
                    _recipeGroupFilter = "全部";

                var popup = new PopupField<string>("分组筛选", groups, _recipeGroupFilter);
                popup.RegisterValueChangedCallback(evt =>
                {
                    _recipeGroupFilter = evt.newValue;
                    RefreshLeftList();
                });
                _filterHost.Add(popup);
            }
        }

        private void OnAddClicked()
        {
            if (_database == null)
                return;

            if (_leftTab == LeftTab.Materials)
                AddNewMaterial();
            else if (_leftTab == LeftTab.Recipes)
                AddNewRecipe();
        }

        // ==================== Materials CRUD ====================

        private void AddNewMaterial()
        {
            Undo.RecordObject(_database, "Add Craft Material");
            var mat = new CraftMaterialDef
            {
                Id = _database.GenerateUniqueMaterialId("mat"),
                DisplayName = $"新素材 {(_database.Materials?.Count ?? 0) + 1}",
                Category = _materialCategoryFilter != "全部" && _materialCategoryFilter != "未分类" ? _materialCategoryFilter : string.Empty
            };
            _database.MutableMaterials.Add(mat);
            EditorUtility.SetDirty(_database);
            _selectedMaterialIndex = _database.Materials.Count - 1;
            RefreshAll();
        }

        private void DuplicateMaterial(int index)
        {
            if (_database == null || index < 0 || index >= _database.Materials.Count)
                return;
            var src = _database.Materials[index];
            if (src == null) return;

            Undo.RecordObject(_database, "Duplicate Craft Material");
            var copy = src.Clone(_database.GenerateUniqueMaterialId(src.Id + "_copy"));
            _database.MutableMaterials.Add(copy);
            EditorUtility.SetDirty(_database);
            _selectedMaterialIndex = _database.Materials.Count - 1;
            RefreshAll();
        }

        private void DeleteMaterial(int index)
        {
            if (_database == null || index < 0 || index >= _database.Materials.Count)
                return;
            Undo.RecordObject(_database, "Delete Craft Material");
            _database.MutableMaterials.RemoveAt(index);
            EditorUtility.SetDirty(_database);
            _selectedMaterialIndex = Mathf.Clamp(_selectedMaterialIndex, 0, Mathf.Max(0, _database.Materials.Count - 1));
            RefreshAll();
        }

        private void MoveMaterial(int from, int to)
        {
            if (_database == null) return;
            Undo.RecordObject(_database, "Reorder Craft Material");
            if (_database.MoveMaterial(from, to))
            {
                _selectedMaterialIndex = to;
                EditorUtility.SetDirty(_database);
                RefreshLeftList();
            }
        }

        // ==================== Recipes CRUD ====================

        private void AddNewRecipe()
        {
            var effectiveMats = CollectEffectiveMaterials();
            var recipe = CreateInstance<CraftRecipe>();
            recipe.Id = _database.GenerateUniqueRecipeId("recipe");
            recipe.DisplayName = $"新配方 {(_database.Recipes?.Count ?? 0) + 1}";
            recipe.Group = _recipeGroupFilter != "全部" ? _recipeGroupFilter : "默认";
            recipe.name = recipe.Id;
            recipe.Ingredients.Add(new CraftIngredient
            {
                MatchMode = CraftIngredientMatchMode.ExactId,
                TargetKey = effectiveMats.Count > 0 ? effectiveMats[0].Id : string.Empty,
                Count = 1,
                Consume = true
            });

            Undo.RecordObject(_database, "Add Craft Recipe");
            if (EditorUtility.IsPersistent(_database))
                AssetDatabase.AddObjectToAsset(recipe, _database);
            _database.AddRecipeReference(recipe);
            EditorUtility.SetDirty(recipe);
            EditorUtility.SetDirty(_database);
            AssetDatabase.SaveAssets();

            _selectedRecipeIndex = _database.Recipes.Count - 1;
            RefreshAll();
        }

        private void DuplicateRecipe(int index)
        {
            if (_database == null || index < 0 || index >= _database.Recipes.Count)
                return;

            var src = _database.Recipes[index];
            if (src == null) return;

            var copy = Instantiate(src);
            copy.Id = _database.GenerateUniqueRecipeId(src.Id + "_copy");
            copy.DisplayName = src.DisplayName + " (副本)";
            copy.name = copy.Id;

            Undo.RecordObject(_database, "Duplicate Craft Recipe");
            if (EditorUtility.IsPersistent(_database))
                AssetDatabase.AddObjectToAsset(copy, _database);
            _database.AddRecipeReference(copy);
            EditorUtility.SetDirty(copy);
            EditorUtility.SetDirty(_database);
            AssetDatabase.SaveAssets();

            _selectedRecipeIndex = _database.Recipes.Count - 1;
            RefreshAll();
        }

        private void DeleteRecipe(int index)
        {
            if (_database == null || index < 0 || index >= _database.Recipes.Count)
                return;

            var target = _database.Recipes[index];
            Undo.RecordObject(_database, "Delete Craft Recipe");
            _database.RemoveRecipeReference(target);
            if (target != null && EditorUtility.IsPersistent(target))
                AssetDatabase.RemoveObjectFromAsset(target);
            if (target != null)
                DestroyImmediate(target, true);

            EditorUtility.SetDirty(_database);
            AssetDatabase.SaveAssets();

            _selectedRecipeIndex = Mathf.Clamp(_selectedRecipeIndex, 0, Mathf.Max(0, _database.Recipes.Count - 1));
            RefreshAll();
        }

        private void MoveRecipe(int from, int to)
        {
            if (_database == null) return;
            Undo.RecordObject(_database, "Reorder Craft Recipe");
            if (_database.MoveRecipe(from, to))
            {
                _selectedRecipeIndex = to;
                EditorUtility.SetDirty(_database);
                RefreshLeftList();
            }
        }

        // ==================== Left Pane Population ====================

        private void RefreshLeftList()
        {
            if (_leftList == null) return;
            _leftList.Clear();

            if (_database == null)
            {
                var empty = new Label("请在顶部选择或新建 CraftDatabase 资产。");
                empty.AddToClassList("wwc-empty");
                _leftList.Add(empty);
                return;
            }

            switch (_leftTab)
            {
                case LeftTab.Materials:
                    PopulateMaterialList();
                    break;
                case LeftTab.Recipes:
                    PopulateRecipeList();
                    break;
                case LeftTab.Sandbox:
                    PopulateSandboxLeftPane();
                    break;
                case LeftTab.Validate:
                    PopulateValidationLeftPane();
                    break;
            }
        }

        private void PopulateMaterialList()
        {
            var modeBox = new VisualElement();
            modeBox.AddToClassList("wwc-sub-item");
            modeBox.style.marginBottom = 6f;

            var extToggle = new Toggle("仅外部物品源模式（防重复建道具）") { value = _database.UseExternalItemProviderOnly };
            extToggle.RegisterValueChangedCallback(evt =>
            {
                Undo.RecordObject(_database, "Toggle External Item Provider Only");
                _database.UseExternalItemProviderOnly = evt.newValue;
                EditorUtility.SetDirty(_database);
                RefreshAll();
            });
            modeBox.Add(extToggle);

            if (CraftKeyRegistry.Providers.Count > 0)
            {
                var openExtBtn = new Button(() => CraftKeyRegistry.OpenFirstProviderSource())
                {
                    text = $"打开外部物品库 ({CraftKeyRegistry.Providers[0].ProviderName})"
                };
                openExtBtn.AddToClassList("wwc-small-btn");
                openExtBtn.style.marginTop = 4f;
                modeBox.Add(openExtBtn);
            }
            _leftList.Add(modeBox);

            string query = (_searchQuery ?? string.Empty).Trim();
            if (_database.UseExternalItemProviderOnly)
            {
                if (_database.Materials != null && _database.Materials.Count > 0)
                {
                    var warn = new HelpBox($"当前仍残留 {_database.Materials.Count} 条内置素材；建议迁出至外部物品库并清空，避免职责重叠。", HelpBoxMessageType.Warning);
                    warn.style.marginBottom = 6f;
                    _leftList.Add(warn);
                }

                var extMats = CraftKeyRegistry.Materials;
                if (extMats.Count == 0)
                {
                    var empty = new Label("未检测到外部 ICraftKeyProvider 提供的物品，请检查物品库或点击「↻ 刷新」。");
                    empty.AddToClassList("wwc-empty");
                    _leftList.Add(empty);
                    return;
                }

                for (int i = 0; i < extMats.Count; i++)
                {
                    var m = extMats[i];
                    if (m == null) continue;
                    string cat = string.IsNullOrWhiteSpace(m.Category) ? "未分类" : m.Category.Trim();
                    string title = string.IsNullOrWhiteSpace(m.DisplayName) ? m.Id : m.DisplayName;
                    string tagsJoined = m.Tags != null ? string.Join(", ", m.Tags) : string.Empty;
                    if (!string.IsNullOrEmpty(query) &&
                        title.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                        (m.Id ?? string.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                        cat.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                        tagsJoined.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }

                    var row = new VisualElement();
                    row.AddToClassList("wwc-list-row");
                    var lbl = new Label($"{title}  ({m.Id})  [{cat}]");
                    lbl.style.fontSize = 11;
                    row.Add(lbl);
                    if (!string.IsNullOrEmpty(tagsJoined))
                    {
                        var sub = new Label($"Tags: {tagsJoined}");
                        sub.style.fontSize = 10;
                        sub.style.opacity = 0.65f;
                        row.Add(sub);
                    }
                    _leftList.Add(row);
                }
                return;
            }

            var materials = _database.Materials;

            if (materials == null || materials.Count == 0)
            {
                var empty = new Label("暂无内置素材，点击右上角「+ 新建素材」录入（将自动出现在配方下拉框中）。");
                empty.AddToClassList("wwc-empty");
                _leftList.Add(empty);
            }
            else
            {
                _selectedMaterialIndex = Mathf.Clamp(_selectedMaterialIndex, 0, materials.Count - 1);

                for (int i = 0; i < materials.Count; i++)
                {
                    var m = materials[i];
                    if (m == null) continue;

                    string cat = string.IsNullOrWhiteSpace(m.Category) ? "未分类" : m.Category.Trim();
                    if (_materialCategoryFilter != "全部" && !string.Equals(cat, _materialCategoryFilter, StringComparison.OrdinalIgnoreCase))
                        continue;

                    string title = string.IsNullOrWhiteSpace(m.DisplayName) ? $"素材 #{i + 1}" : m.DisplayName;
                    string tagsJoined = m.Tags != null ? string.Join(", ", m.Tags) : string.Empty;
                    if (!string.IsNullOrEmpty(query) &&
                        title.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                        (m.Id ?? string.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                        cat.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                        tagsJoined.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }

                    int capturedIdx = i;
                    var row = new VisualElement();
                    row.AddToClassList("wwc-list-row");
                    if (i == _selectedMaterialIndex)
                        row.AddToClassList("wwc-selected");

                    var swatch = new VisualElement();
                    swatch.AddToClassList("wwc-dot");
                    swatch.style.backgroundColor = m.AccentColor;
                    row.Add(swatch);

                    var textBox = new VisualElement();
                    textBox.AddToClassList("wwc-row-text");

                    var titleLbl = new Label(title);
                    titleLbl.AddToClassList("wwc-row-title");
                    textBox.Add(titleLbl);

                    var pills = new VisualElement();
                    pills.AddToClassList("wwc-pill-row");

                    if (!string.IsNullOrWhiteSpace(m.Category))
                    {
                        var catPill = new Label(m.Category.Trim());
                        catPill.AddToClassList("wwc-pill");
                        catPill.AddToClassList("wwc-pill-manual");
                        pills.Add(catPill);
                    }

                    var idPill = new Label(m.Id ?? string.Empty);
                    idPill.AddToClassList("wwc-pill");
                    pills.Add(idPill);

                    if (m.Payload != null)
                    {
                        var payPill = new Label(m.Payload.GetType().Name);
                        payPill.AddToClassList("wwc-pill");
                        payPill.AddToClassList("wwc-pill-batch");
                        pills.Add(payPill);
                    }

                    textBox.Add(pills);
                    row.Add(textBox);

                    var upBtn = new Button(() => MoveMaterial(capturedIdx, capturedIdx - 1)) { text = "↑" };
                    upBtn.AddToClassList("wwc-mini-btn");
                    upBtn.SetEnabled(i > 0);
                    row.Add(upBtn);

                    var downBtn = new Button(() => MoveMaterial(capturedIdx, capturedIdx + 1)) { text = "↓" };
                    downBtn.AddToClassList("wwc-mini-btn");
                    downBtn.SetEnabled(i < materials.Count - 1);
                    row.Add(downBtn);

                    var dupBtn = new Button(() => DuplicateMaterial(capturedIdx)) { text = "⧉", tooltip = "复制素材" };
                    dupBtn.AddToClassList("wwc-mini-btn");
                    row.Add(dupBtn);

                    var delBtn = new Button(() => DeleteMaterial(capturedIdx)) { text = "×", tooltip = "删除素材" };
                    delBtn.AddToClassList("wwc-mini-btn");
                    delBtn.AddToClassList("wwc-danger-btn");
                    row.Add(delBtn);

                    row.RegisterCallback<MouseDownEvent>(evt =>
                    {
                        if (evt.button != 0) return;
                        _selectedMaterialIndex = capturedIdx;
                        RefreshLeftList();
                        RefreshDetailPane();
                    });

                    _leftList.Add(row);
                }
            }

            // Optional External Shared Material Libraries section
            var extCard = CreateCardWithButton($"关联共享素材库 ({_database.ExternalLibraries.Count})", "+ 关联库", () =>
            {
                Undo.RecordObject(_database, "Add External Material Library");
                _database.MutableExternalLibraries.Add(null);
                EditorUtility.SetDirty(_database);
                RefreshAll();
            });
            extCard.style.marginTop = 10f;

            if (_database.ExternalLibraries.Count == 0)
            {
                var hint = new Label("可选：多合成库共享同一套素材时，可在此挂载 CraftMaterialLibrary 资产。");
                hint.style.whiteSpace = WhiteSpace.Normal;
                hint.style.opacity = 0.65f;
                hint.style.fontSize = 10;
                extCard.Add(hint);
            }
            else
            {
                for (int i = 0; i < _database.ExternalLibraries.Count; i++)
                {
                    int libIdx = i;
                    var row = new VisualElement();
                    row.AddToClassList("wwc-row-inline");
                    row.style.marginBottom = 3f;

                    var field = new ObjectField { objectType = typeof(CraftMaterialLibrary), allowSceneObjects = false, value = _database.ExternalLibraries[i] };
                    field.style.flexGrow = 1f;
                    field.RegisterValueChangedCallback(evt =>
                    {
                        Undo.RecordObject(_database, "Assign Material Library");
                        _database.MutableExternalLibraries[libIdx] = evt.newValue as CraftMaterialLibrary;
                        EditorUtility.SetDirty(_database);
                        UpdateToolbarBadges();
                    });
                    row.Add(field);

                    var rmBtn = new Button(() =>
                    {
                        Undo.RecordObject(_database, "Remove Material Library");
                        _database.MutableExternalLibraries.RemoveAt(libIdx);
                        EditorUtility.SetDirty(_database);
                        RefreshAll();
                    }) { text = "×" };
                    rmBtn.AddToClassList("wwc-mini-btn");
                    rmBtn.AddToClassList("wwc-danger-btn");
                    row.Add(rmBtn);

                    extCard.Add(row);
                }
            }
            _leftList.Add(extCard);
        }

        private void PopulateRecipeList()
        {
            var recipes = _database.Recipes;
            if (recipes == null || recipes.Count == 0)
            {
                var empty = new Label("暂无配方，点击右上角「+ 新建配方」开始配置。");
                empty.AddToClassList("wwc-empty");
                _leftList.Add(empty);
                return;
            }

            _selectedRecipeIndex = Mathf.Clamp(_selectedRecipeIndex, 0, recipes.Count - 1);
            string query = (_searchQuery ?? string.Empty).Trim();

            for (int i = 0; i < recipes.Count; i++)
            {
                var r = recipes[i];
                if (r == null) continue;

                string group = string.IsNullOrWhiteSpace(r.Group) ? "默认" : r.Group.Trim();
                if (_recipeGroupFilter != "全部" && !string.Equals(group, _recipeGroupFilter, StringComparison.OrdinalIgnoreCase))
                    continue;

                string title = string.IsNullOrWhiteSpace(r.DisplayName) ? $"配方 #{i + 1}" : r.DisplayName;
                if (!string.IsNullOrEmpty(query) &&
                    title.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                    (r.Id ?? string.Empty).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                    group.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                int capturedIdx = i;
                var row = new VisualElement();
                row.AddToClassList("wwc-list-row");
                if (i == _selectedRecipeIndex)
                    row.AddToClassList("wwc-selected");

                var dot = new VisualElement();
                dot.AddToClassList("wwc-dot");
                dot.AddToClassList(r.Enabled ? "wwc-dot-on" : "wwc-dot-off");
                row.Add(dot);

                var textBox = new VisualElement();
                textBox.AddToClassList("wwc-row-text");

                var titleLbl = new Label(title);
                titleLbl.AddToClassList("wwc-row-title");
                textBox.Add(titleLbl);

                var pills = new VisualElement();
                pills.AddToClassList("wwc-pill-row");

                var triggerPill = new Label(FormatTriggerShort(r.TriggerMode));
                triggerPill.AddToClassList("wwc-pill");
                triggerPill.AddToClassList(r.TriggerMode switch
                {
                    CraftTriggerMode.Auto => "wwc-pill-auto",
                    CraftTriggerMode.Batch => "wwc-pill-batch",
                    _ => "wwc-pill-manual"
                });
                pills.Add(triggerPill);

                if (r.PoolMatchMode == CraftPoolMatchMode.ExactPool)
                {
                    var exactPill = new Label("严格");
                    exactPill.AddToClassList("wwc-pill");
                    exactPill.AddToClassList("wwc-pill-exact");
                    pills.Add(exactPill);
                }

                var countPill = new Label($"原料 {r.Ingredients?.Count ?? 0} → 产出 {r.Outputs?.Count ?? 0}");
                countPill.AddToClassList("wwc-pill");
                pills.Add(countPill);

                if (r.Priority != 0)
                {
                    var prioPill = new Label($"P{r.Priority}");
                    prioPill.AddToClassList("wwc-pill");
                    pills.Add(prioPill);
                }

                textBox.Add(pills);
                row.Add(textBox);

                var upBtn = new Button(() => MoveRecipe(capturedIdx, capturedIdx - 1)) { text = "↑" };
                upBtn.AddToClassList("wwc-mini-btn");
                upBtn.SetEnabled(i > 0);
                row.Add(upBtn);

                var downBtn = new Button(() => MoveRecipe(capturedIdx, capturedIdx + 1)) { text = "↓" };
                downBtn.AddToClassList("wwc-mini-btn");
                downBtn.SetEnabled(i < recipes.Count - 1);
                row.Add(downBtn);

                var dupBtn = new Button(() => DuplicateRecipe(capturedIdx)) { text = "⧉", tooltip = "复制配方" };
                dupBtn.AddToClassList("wwc-mini-btn");
                row.Add(dupBtn);

                var delBtn = new Button(() => DeleteRecipe(capturedIdx)) { text = "×", tooltip = "删除配方" };
                delBtn.AddToClassList("wwc-mini-btn");
                delBtn.AddToClassList("wwc-danger-btn");
                row.Add(delBtn);

                row.RegisterCallback<MouseDownEvent>(evt =>
                {
                    if (evt.button != 0) return;
                    _selectedRecipeIndex = capturedIdx;
                    RefreshLeftList();
                    RefreshDetailPane();
                });

                _leftList.Add(row);
            }
        }

        private void PopulateSandboxLeftPane()
        {
            var addCard = CreateCard("向模拟池投入素材");
            var materials = CollectEffectiveMaterials();

            if (materials.Count > 0)
            {
                if (string.IsNullOrEmpty(_sandboxSelectedMaterialId) || !TryFindEffectiveMaterial(_sandboxSelectedMaterialId, out _))
                    _sandboxSelectedMaterialId = materials[0].Id;

                var choices = new List<string>(materials.Count);
                var labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < materials.Count; i++)
                {
                    choices.Add(materials[i].Id);
                    labels[materials[i].Id] = materials[i].FormatDropdownLabel();
                }

                var picker = new PopupField<string>("素材库", choices, _sandboxSelectedMaterialId,
                    id => labels.TryGetValue(id, out var l) ? l : id,
                    id => labels.TryGetValue(id, out var l) ? l : id);
                picker.RegisterValueChangedCallback(evt => _sandboxSelectedMaterialId = evt.newValue);
                addCard.Add(picker);

                var addInjectedBtn = new Button(() =>
                {
                    AddSandboxItem(_sandboxSelectedMaterialId);
                    RefreshLeftList();
                }) { text = "+ 投入选中素材" };
                addInjectedBtn.AddToClassList("wwc-primary-btn");
                addInjectedBtn.style.marginTop = 4f;
                addCard.Add(addInjectedBtn);
            }

            var customIdField = new TextField("自定义 ID") { value = "custom_item" };
            customIdField.style.marginTop = 6f;
            addCard.Add(customIdField);

            var customTagsField = new TextField("标签 (逗号分隔)") { value = "" };
            addCard.Add(customTagsField);

            var addCustomBtn = new Button(() =>
            {
                if (!string.IsNullOrWhiteSpace(customIdField.value))
                {
                    AddSandboxItem(customIdField.value.Trim(), customTagsField.value);
                    RefreshLeftList();
                }
            }) { text = "+ 投入自定义素材" };
            addCustomBtn.style.marginTop = 4f;
            addCard.Add(addCustomBtn);

            _leftList.Add(addCard);

            // Current pool items
            var poolCard = CreateCard($"当前模拟池 ({_sandboxPool.Count})");
            if (_sandboxPool.Count == 0)
            {
                var hint = new Label("模拟池为空，请在上方投入素材。");
                hint.style.opacity = 0.65f;
                poolCard.Add(hint);
            }
            else
            {
                for (int i = 0; i < _sandboxPool.Count; i++)
                {
                    int idx = i;
                    var item = _sandboxPool[i];
                    var row = new VisualElement();
                    row.AddToClassList("wwc-list-row");

                    var textBox = new VisualElement();
                    textBox.AddToClassList("wwc-row-text");
                    string label = TryFindEffectiveMaterial(item.Id, out var desc)
                        ? $"{desc.DisplayName} ({item.Id})"
                        : item.Id;
                    textBox.Add(new Label(label) { style = { unityFontStyleAndWeight = FontStyle.Bold } });

                    var tags = ResolveSandboxTags(item);
                    if (tags.Count > 0)
                    {
                        var tagLbl = new Label("Tags: " + string.Join(", ", tags));
                        tagLbl.AddToClassList("wwc-row-sub");
                        textBox.Add(tagLbl);
                    }
                    row.Add(textBox);

                    var countField = new IntegerField { value = item.Count };
                    countField.style.width = 48f;
                    countField.RegisterValueChangedCallback(evt => item.Count = Mathf.Max(1, evt.newValue));
                    row.Add(countField);

                    var del = new Button(() =>
                    {
                        _sandboxPool.RemoveAt(idx);
                        RefreshLeftList();
                    }) { text = "×" };
                    del.AddToClassList("wwc-mini-btn");
                    del.AddToClassList("wwc-danger-btn");
                    row.Add(del);

                    poolCard.Add(row);
                }

                var clearBtn = new Button(() =>
                {
                    _sandboxPool.Clear();
                    _sandboxDetailLines.Clear();
                    _sandboxLastSummary = string.Empty;
                    RefreshAll();
                }) { text = "清空模拟池" };
                clearBtn.AddToClassList("wwc-danger-btn");
                clearBtn.style.marginTop = 4f;
                poolCard.Add(clearBtn);
            }
            _leftList.Add(poolCard);

            var runCard = CreateCard("执行试算（无需进入 Play Mode）");
            var btnManual = new Button(() => RunSandbox(CraftTriggerMode.Manual)) { text = "▶ 手动合成 / 打包试算" };
            btnManual.AddToClassList("wwc-primary-btn");
            runCard.Add(btnManual);

            var btnAuto = new Button(() => RunSandbox(CraftTriggerMode.Auto)) { text = "⚡ 自动即时连锁试算 (Auto Chain)" };
            btnAuto.style.marginTop = 4f;
            runCard.Add(btnAuto);

            var btnBatch = new Button(() => RunSandbox(CraftTriggerMode.Batch)) { text = "★ 阶段结算试算 (Batch)" };
            btnBatch.style.marginTop = 4f;
            runCard.Add(btnBatch);

            _leftList.Add(runCard);
        }

        private void AddSandboxItem(string id, string customTags = "")
        {
            for (int i = 0; i < _sandboxPool.Count; i++)
            {
                if (string.Equals(_sandboxPool[i].Id, id, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(_sandboxPool[i].CustomTags ?? string.Empty, customTags ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                {
                    _sandboxPool[i].Count++;
                    return;
                }
            }
            _sandboxPool.Add(new SandboxPoolItem { Id = id, Count = 1, CustomTags = customTags ?? string.Empty });
        }

        private List<string> ResolveSandboxTags(SandboxPoolItem item)
        {
            var list = new List<string>();
            if (TryFindEffectiveMaterial(item.Id, out var desc) && desc.Tags != null)
                list.AddRange(desc.Tags);

            if (!string.IsNullOrWhiteSpace(item.CustomTags))
            {
                var split = item.CustomTags.Split(new[] { ',', ';', '，' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < split.Length; i++)
                {
                    string t = split[i].Trim();
                    if (!string.IsNullOrEmpty(t) && !list.Contains(t))
                        list.Add(t);
                }
            }
            return list;
        }

        private void RunSandbox(CraftTriggerMode mode)
        {
            _sandboxDetailLines.Clear();
            var pool = new List<CraftEntry>(_sandboxPool.Count);
            for (int i = 0; i < _sandboxPool.Count; i++)
            {
                var item = _sandboxPool[i];
                pool.Add(new CraftEntry(item.Id, item.Count, ResolveSandboxTags(item), $"sandbox_{i}"));
            }

            var service = new CraftService(_database);

            if (mode == CraftTriggerMode.Manual)
            {
                var exec = service.TryCraftManual(pool);
                _sandboxLastSuccess = exec.Success;
                if (exec.Success)
                {
                    _sandboxLastSummary = $"✔ 命中手动配方：「{exec.Recipe.DisplayName}」 ({exec.Recipe.Id})";
                    AppendExecutionDetails(exec);
                }
                else
                {
                    _sandboxLastSummary = $"✘ 未命中手动配方：{exec.FailureReason}";
                    AppendQueryProgress(service, pool, CraftTriggerMode.Manual);
                }
            }
            else if (mode == CraftTriggerMode.Auto)
            {
                var chain = service.ExecuteAutoCraftChain(pool, outputTagResolver: id =>
                    TryFindEffectiveMaterial(id, out var d) ? d.Tags : Array.Empty<string>());
                _sandboxLastSuccess = chain.CraftedAny;
                if (chain.CraftedAny)
                {
                    _sandboxLastSummary = $"⚡ 自动连锁共触发 {chain.Steps.Count} 步" + (chain.ReachedMaxDepth ? "（已达最大深度上限）" : string.Empty);
                    for (int s = 0; s < chain.Steps.Count; s++)
                    {
                        _sandboxDetailLines.Add($"--- 第 {s + 1} 步：{chain.Steps[s].Recipe.DisplayName} ({chain.Steps[s].Recipe.Id}) ---");
                        AppendExecutionDetails(chain.Steps[s]);
                    }
                    _sandboxDetailLines.Add("=== 最终剩余池 ===");
                    for (int i = 0; i < chain.FinalPool.Count; i++)
                        _sandboxDetailLines.Add($"• {chain.FinalPool[i].Id} ×{chain.FinalPool[i].Count}");
                }
                else
                {
                    _sandboxLastSummary = "未触发任何自动配方。";
                    AppendQueryProgress(service, pool, CraftTriggerMode.Auto);
                }
            }
            else
            {
                var batchResults = service.ExecuteBatchSettlement(pool);
                _sandboxLastSuccess = batchResults.Count > 0;
                if (batchResults.Count > 0)
                {
                    _sandboxLastSummary = $"★ 阶段结算共命中 {batchResults.Count} 条配方";
                    for (int i = 0; i < batchResults.Count; i++)
                    {
                        _sandboxDetailLines.Add($"--- 结算 #{i + 1}：{batchResults[i].Recipe.DisplayName} ---");
                        AppendExecutionDetails(batchResults[i]);
                    }
                }
                else
                {
                    _sandboxLastSummary = "未命中任何阶段结算 (Batch) 配方。";
                    AppendQueryProgress(service, pool, CraftTriggerMode.Batch);
                }
            }

            RefreshDetailPane();
        }

        private void AppendExecutionDetails(CraftExecutionResult exec)
        {
            if (exec.Match?.MatchedSlices != null)
            {
                foreach (var slice in exec.Match.MatchedSlices)
                {
                    string action = slice.Consume ? "消耗" : "保留";
                    _sandboxDetailLines.Add($"  [{action}] {slice.EntryId} ×{slice.Quantity}");
                }
            }
            if (exec.ProducedOutputs.Count > 0)
            {
                foreach (var outItem in exec.ProducedOutputs)
                    _sandboxDetailLines.Add($"  [产出] {outItem.Id} ×{outItem.Count}");
            }
            else
            {
                _sandboxDetailLines.Add("  [产出] 无显式 Output 条目（由业务 Payload/事件处理）");
            }
        }

        private void AppendQueryProgress(CraftService service, List<CraftEntry> pool, CraftTriggerMode mode)
        {
            var matches = service.QueryRecipes(pool, mode);
            for (int i = 0; i < matches.Count; i++)
            {
                var m = matches[i];
                _sandboxDetailLines.Add($"• {m.Recipe.DisplayName} ({Mathf.RoundToInt(m.Progress01 * 100)}%): {m.FailureReason}");
            }
        }

        private void PopulateValidationLeftPane()
        {
            var issues = CraftValidator.Validate(
                _database,
                CraftKeyRegistry.GetKnownMaterialIdSet(),
                CraftKeyRegistry.GetKnownTagSet(),
                CraftKeyRegistry.GetKnownConditionKeySet());
            if (issues.Count == 0)
            {
                var ok = new Label("✔ 全部校验通过，未发现配置问题。");
                ok.AddToClassList("wwc-empty");
                ok.style.color = new Color(0.45f, 0.85f, 0.56f);
                _leftList.Add(ok);
                return;
            }

            for (int i = 0; i < issues.Count; i++)
            {
                var issue = issues[i];
                var row = new VisualElement();
                row.AddToClassList("wwc-list-row");
                row.AddToClassList(issue.Severity switch
                {
                    CraftValidationSeverity.Error => "wwc-issue-error",
                    CraftValidationSeverity.Warning => "wwc-issue-warn",
                    _ => "wwc-issue-info"
                });

                var lbl = new Label($"[{issue.Severity}] {issue.Message}");
                lbl.style.whiteSpace = WhiteSpace.Normal;
                lbl.style.flexGrow = 1f;
                row.Add(lbl);

                if (issue.Recipe != null)
                {
                    var capturedRecipe = issue.Recipe;
                    row.RegisterCallback<MouseDownEvent>(evt =>
                    {
                        if (evt.button != 0) return;
                        JumpToRecipe(capturedRecipe);
                    });
                }

                _leftList.Add(row);
            }
        }

        private void JumpToRecipe(CraftRecipe recipe)
        {
            if (_database?.Recipes == null || recipe == null) return;
            for (int i = 0; i < _database.Recipes.Count; i++)
            {
                if (_database.Recipes[i] == recipe)
                {
                    _selectedRecipeIndex = i;
                    _leftTab = LeftTab.Recipes;
                    RefreshAll();
                    return;
                }
            }
        }

        // ==================== Right Detail Pane ====================

        private void RefreshDetailPane()
        {
            if (_detailScroll == null) return;
            _detailScroll.Clear();

            if (_database == null)
            {
                var empty = new Label("未选中 CraftDatabase 资产。");
                empty.AddToClassList("wwc-empty");
                _detailScroll.Add(empty);
                return;
            }

            switch (_leftTab)
            {
                case LeftTab.Materials:
                    BuildMaterialDetail();
                    break;
                case LeftTab.Recipes:
                    BuildRecipeDetail();
                    break;
                case LeftTab.Sandbox:
                    BuildSandboxResultDetail();
                    break;
                case LeftTab.Validate:
                    var hint = new Label("点击左侧任意校验项，可直接跳转定位到对应配方进行修复。");
                    hint.AddToClassList("wwc-empty");
                    _detailScroll.Add(hint);
                    break;
            }
        }

        private void BuildMaterialDetail()
        {
            var materials = _database.Materials;
            if (materials == null || materials.Count == 0 || _selectedMaterialIndex < 0 || _selectedMaterialIndex >= materials.Count)
            {
                var empty = new Label("在左侧选择一个内置素材，或点击「+ 新建素材」创建。\n\n创建后的素材会自动出现在「配方」页签的下拉框与「沙盒」试算池中。");
                empty.AddToClassList("wwc-empty");
                _detailScroll.Add(empty);
                return;
            }

            int matIdx = _selectedMaterialIndex;
            var mat = materials[matIdx];
            if (mat == null) return;

            var basicCard = CreateCard("素材基础信息");

            var idField = new TextField("素材 ID (唯一)") { value = mat.Id ?? string.Empty };
            idField.RegisterValueChangedCallback(evt =>
                ModifyDatabase("Edit Material ID", () => mat.Id = evt.newValue, refreshLeft: true, refreshDetail: false));
            basicCard.Add(idField);

            var nameField = new TextField("显示名称") { value = mat.DisplayName ?? string.Empty };
            nameField.RegisterValueChangedCallback(evt =>
                ModifyDatabase("Edit Material Name", () => mat.DisplayName = evt.newValue, refreshLeft: true, refreshDetail: false));
            basicCard.Add(nameField);

            var catField = new TextField("分类 / 后缀 (如 .fbx / .act / ★.txt / 矿石)") { value = mat.Category ?? string.Empty };
            catField.RegisterValueChangedCallback(evt =>
                ModifyDatabase("Edit Material Category", () => mat.Category = evt.newValue, refreshLeft: true, refreshDetail: false));
            catField.RegisterCallback<FocusOutEvent>(_ => RefreshFilterDropdown());
            basicCard.Add(catField);

            string tagsStr = mat.Tags != null ? string.Join(", ", mat.Tags) : string.Empty;
            var tagsField = new TextField("层级标签 (逗号分隔，如 File.Fbx, Asset.Vivian)") { value = tagsStr };
            tagsField.RegisterValueChangedCallback(evt =>
            {
                ModifyDatabase("Edit Material Tags", () =>
                {
                    mat.Tags ??= new List<string>();
                    mat.Tags.Clear();
                    if (!string.IsNullOrWhiteSpace(evt.newValue))
                    {
                        var parts = evt.newValue.Split(new[] { ',', ';', '，' }, StringSplitOptions.RemoveEmptyEntries);
                        for (int p = 0; p < parts.Length; p++)
                        {
                            string t = parts[p].Trim();
                            if (!string.IsNullOrEmpty(t) && !mat.Tags.Contains(t))
                                mat.Tags.Add(t);
                        }
                    }
                }, refreshLeft: false, refreshDetail: false);
                UpdateToolbarBadges();
            });
            basicCard.Add(tagsField);

            var iconField = new ObjectField("预览图标 (Sprite · 可选)") { objectType = typeof(Sprite), allowSceneObjects = false, value = mat.Icon };
            iconField.RegisterValueChangedCallback(evt =>
                ModifyDatabase("Assign Material Icon", () => mat.Icon = evt.newValue as Sprite, refreshLeft: false, refreshDetail: true));
            basicCard.Add(iconField);

            if (mat.Icon != null)
            {
                var preview = new UnityEngine.UIElements.Image { sprite = mat.Icon, scaleMode = ScaleMode.ScaleToFit };
                preview.style.width = 72f;
                preview.style.height = 72f;
                preview.style.marginTop = 4f;
                preview.style.marginBottom = 4f;
                preview.style.alignSelf = Align.Center;
                basicCard.Add(preview);
            }

            var colorField = new ColorField("强调色 / 徽章色") { value = mat.AccentColor };
            colorField.RegisterValueChangedCallback(evt =>
                ModifyDatabase("Edit Material Color", () => mat.AccentColor = evt.newValue, refreshLeft: true, refreshDetail: false));
            basicCard.Add(colorField);

            var descField = new TextField("备注说明") { value = mat.Description ?? string.Empty, multiline = true };
            descField.style.minHeight = 40f;
            descField.RegisterValueChangedCallback(evt =>
                ModifyDatabase("Edit Material Description", () => mat.Description = evt.newValue, refreshLeft: false, refreshDetail: false));
            basicCard.Add(descField);

            _detailScroll.Add(basicCard);

            // Polymorphic Material Payload card
            BuildMaterialPayloadCard(mat, matIdx);
        }

        private void BuildMaterialPayloadCard(CraftMaterialDef mat, int matIndex)
        {
            var card = CreateCard("素材业务载荷 (Custom Material Payload)");

            var payloadTypes = new List<Type>();
            foreach (var t in TypeCache.GetTypesDerivedFrom<CraftMaterialPayload>())
            {
                if (!t.IsAbstract && !t.IsInterface && t.GetConstructor(Type.EmptyTypes) != null)
                    payloadTypes.Add(t);
            }
            payloadTypes.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));

            var typeNames = new List<string> { "（无扩展载荷）" };
            for (int i = 0; i < payloadTypes.Count; i++)
                typeNames.Add(payloadTypes[i].Name);

            int currentIdx = 0;
            if (mat.Payload != null)
            {
                int found = payloadTypes.IndexOf(mat.Payload.GetType());
                if (found >= 0) currentIdx = found + 1;
            }

            var typePopup = new PopupField<string>("载荷类型", typeNames, typeNames[currentIdx]);
            typePopup.RegisterValueChangedCallback(evt =>
            {
                int chosen = typeNames.IndexOf(evt.newValue);
                ModifyDatabase("Change Material Payload Type", () =>
                {
                    if (chosen <= 0)
                        mat.Payload = null;
                    else
                        mat.Payload = (CraftMaterialPayload)Activator.CreateInstance(payloadTypes[chosen - 1]);
                }, refreshLeft: true, refreshDetail: true);
            });
            card.Add(typePopup);

            if (mat.Payload != null)
            {
                var so = new SerializedObject(_database);
                var matsProp = so.FindProperty("_materials");
                if (matsProp != null && matIndex < matsProp.arraySize)
                {
                    var payloadProp = matsProp.GetArrayElementAtIndex(matIndex).FindPropertyRelative("Payload");
                    if (payloadProp != null)
                    {
                        var pf = new PropertyField(payloadProp, mat.Payload.GetType().Name);
                        pf.Bind(so);
                        pf.style.marginTop = 4f;
                        card.Add(pf);
                    }
                }
            }
            else
            {
                var hint = new Label("提示：任意项目可继承 CraftMaterialPayload 挂载专属配置（如特殊 .txt 编译规则、装备属性模板、3D Prefab 引用等），无需修改 WWCraft 插件代码。");
                hint.style.whiteSpace = WhiteSpace.Normal;
                hint.style.opacity = 0.65f;
                hint.style.marginTop = 4f;
                card.Add(hint);
            }

            _detailScroll.Add(card);
        }

        private void BuildSandboxResultDetail()
        {
            var card = CreateCard("试算结果面板");
            if (string.IsNullOrEmpty(_sandboxLastSummary))
            {
                var hint = new Label("在左侧投入测试素材，然后点击「手动合成 / 自动连锁 / 阶段结算」按钮查看实时模拟结果。");
                hint.style.whiteSpace = WhiteSpace.Normal;
                hint.style.opacity = 0.72f;
                card.Add(hint);
            }
            else
            {
                card.AddToClassList(_sandboxLastSuccess ? "wwc-result-ok" : "wwc-result-fail");
                var summary = new Label(_sandboxLastSummary);
                summary.style.unityFontStyleAndWeight = FontStyle.Bold;
                summary.style.fontSize = 13;
                summary.style.marginBottom = 6f;
                summary.style.whiteSpace = WhiteSpace.Normal;
                card.Add(summary);

                for (int i = 0; i < _sandboxDetailLines.Count; i++)
                {
                    var line = new Label(_sandboxDetailLines[i]);
                    line.style.whiteSpace = WhiteSpace.Normal;
                    line.style.marginBottom = 2f;
                    card.Add(line);
                }
            }
            _detailScroll.Add(card);
        }

        private void BuildRecipeDetail()
        {
            var recipes = _database.Recipes;
            if (recipes == null || recipes.Count == 0 || _selectedRecipeIndex < 0 || _selectedRecipeIndex >= recipes.Count)
            {
                var empty = new Label("在左侧选择一个配方，或点击「+ 新建配方」创建。");
                empty.AddToClassList("wwc-empty");
                _detailScroll.Add(empty);
                return;
            }

            var recipe = recipes[_selectedRecipeIndex];
            if (recipe == null) return;

            var basicCard = CreateCard("基础信息与执行规则");

            var enabledToggle = new Toggle("启用此配方") { value = recipe.Enabled };
            enabledToggle.RegisterValueChangedCallback(evt =>
                ModifyRecipe(recipe, "Toggle Recipe Enabled", () => recipe.Enabled = evt.newValue, refreshLeft: true, refreshDetail: false));
            basicCard.Add(enabledToggle);

            var idField = new TextField("配方 ID") { value = recipe.Id ?? string.Empty };
            idField.RegisterValueChangedCallback(evt =>
                ModifyRecipe(recipe, "Edit Recipe ID", () =>
                {
                    recipe.Id = evt.newValue;
                    recipe.name = string.IsNullOrWhiteSpace(evt.newValue) ? "CraftRecipe" : evt.newValue.Trim();
                }, refreshLeft: true, refreshDetail: false));
            basicCard.Add(idField);

            var nameField = new TextField("配方名称") { value = recipe.DisplayName ?? string.Empty };
            nameField.RegisterValueChangedCallback(evt =>
                ModifyRecipe(recipe, "Edit Recipe Name", () => recipe.DisplayName = evt.newValue, refreshLeft: true, refreshDetail: false));
            basicCard.Add(nameField);

            var groupField = new TextField("分组标签") { value = recipe.Group ?? "默认" };
            groupField.RegisterValueChangedCallback(evt =>
                ModifyRecipe(recipe, "Edit Recipe Group", () => recipe.Group = evt.newValue, refreshLeft: false, refreshDetail: false));
            groupField.RegisterCallback<FocusOutEvent>(_ => RefreshFilterDropdown());
            basicCard.Add(groupField);

            var prioField = new IntegerField("优先级 (越高越先匹配)") { value = recipe.Priority };
            prioField.RegisterValueChangedCallback(evt =>
                ModifyRecipe(recipe, "Edit Recipe Priority", () => recipe.Priority = evt.newValue, refreshLeft: true, refreshDetail: false));
            basicCard.Add(prioField);

            var triggerField = new EnumField("触发模式", recipe.TriggerMode);
            triggerField.RegisterValueChangedCallback(evt =>
                ModifyRecipe(recipe, "Edit Trigger Mode", () => recipe.TriggerMode = (CraftTriggerMode)evt.newValue, refreshLeft: true, refreshDetail: false));
            basicCard.Add(triggerField);

            var poolModeField = new EnumField("池匹配严格度", recipe.PoolMatchMode);
            poolModeField.RegisterValueChangedCallback(evt =>
                ModifyRecipe(recipe, "Edit Pool Match Mode", () => recipe.PoolMatchMode = (CraftPoolMatchMode)evt.newValue, refreshLeft: true, refreshDetail: false));
            basicCard.Add(poolModeField);

            var maxExecField = new IntegerField("最大执行次数 (0=无限)") { value = recipe.MaxExecutions };
            maxExecField.RegisterValueChangedCallback(evt =>
                ModifyRecipe(recipe, "Edit Max Executions", () => recipe.MaxExecutions = Mathf.Max(0, evt.newValue), refreshLeft: false, refreshDetail: false));
            basicCard.Add(maxExecField);

            var descField = new TextField("配方说明") { value = recipe.Description ?? string.Empty, multiline = true };
            descField.style.minHeight = 42f;
            descField.RegisterValueChangedCallback(evt =>
                ModifyRecipe(recipe, "Edit Description", () => recipe.Description = evt.newValue, refreshLeft: false, refreshDetail: false));
            basicCard.Add(descField);

            _detailScroll.Add(basicCard);

            // Card 2: Ingredients
            var ingCard = CreateCardWithButton($"所需原料条件 ({recipe.Ingredients.Count})", "+ 添加原料", () =>
            {
                var mats = CollectEffectiveMaterials();
                ModifyRecipe(recipe, "Add Ingredient", () =>
                {
                    recipe.Ingredients.Add(new CraftIngredient
                    {
                        MatchMode = CraftIngredientMatchMode.ExactId,
                        TargetKey = mats.Count > 0 ? mats[0].Id : string.Empty,
                        Count = 1,
                        Consume = true
                    });
                }, refreshLeft: true, refreshDetail: true);
            });

            if (recipe.Ingredients.Count == 0)
            {
                var empty = new Label("暂无原料条件，点击右上角「+ 添加原料」添加。");
                empty.style.opacity = 0.65f;
                ingCard.Add(empty);
            }
            else
            {
                for (int i = 0; i < recipe.Ingredients.Count; i++)
                {
                    int idx = i;
                    var ing = recipe.Ingredients[i];
                    var box = new VisualElement();
                    box.AddToClassList("wwc-sub-item");

                    var topRow = new VisualElement();
                    topRow.AddToClassList("wwc-row-inline");

                    if (ing.MatchMode == CraftIngredientMatchMode.ExactId &&
                        TryFindEffectiveMaterial(ing.TargetKey, out var matDesc) &&
                        matDesc.PreviewSprite != null)
                    {
                        var thumb = new UnityEngine.UIElements.Image { sprite = matDesc.PreviewSprite, scaleMode = ScaleMode.ScaleToFit };
                        thumb.AddToClassList("wwc-preview-thumb");
                        topRow.Add(thumb);
                    }

                    var modeField = new EnumField($"原料 #{i + 1} 方式", ing.MatchMode);
                    modeField.style.flexGrow = 1f;
                    modeField.RegisterValueChangedCallback(evt =>
                        ModifyRecipe(recipe, "Change Ingredient Mode", () => ing.MatchMode = (CraftIngredientMatchMode)evt.newValue, refreshLeft: false, refreshDetail: true));
                    topRow.Add(modeField);

                    var delBtn = new Button(() =>
                        ModifyRecipe(recipe, "Remove Ingredient", () => recipe.Ingredients.RemoveAt(idx), refreshLeft: true, refreshDetail: true))
                    { text = "删除" };
                    delBtn.AddToClassList("wwc-small-btn");
                    delBtn.AddToClassList("wwc-danger-btn");
                    topRow.Add(delBtn);
                    box.Add(topRow);

                    if (ing.MatchMode == CraftIngredientMatchMode.ExactId)
                    {
                        AddMaterialDropdown(box, "指定素材 (ID)", ing.TargetKey,
                            val => ModifyRecipe(recipe, "Change Ingredient ID", () => ing.TargetKey = val, refreshLeft: false, refreshDetail: true));
                    }
                    else if (ing.MatchMode == CraftIngredientMatchMode.ByTag)
                    {
                        AddTagDropdown(box, "指定标签 (Tag)", ing.TargetKey,
                            val => ModifyRecipe(recipe, "Change Ingredient Tag", () => ing.TargetKey = val, refreshLeft: false, refreshDetail: false));
                    }
                    else
                    {
                        var keyField = new TextField("谓词 Key") { value = ing.TargetKey ?? string.Empty };
                        keyField.RegisterValueChangedCallback(evt =>
                            ModifyRecipe(recipe, "Edit Predicate Key", () => ing.TargetKey = evt.newValue, refreshLeft: false, refreshDetail: false));
                        box.Add(keyField);

                        var paramField = new TextField("谓词参数") { value = ing.CustomParameter ?? string.Empty };
                        paramField.RegisterValueChangedCallback(evt =>
                            ModifyRecipe(recipe, "Edit Predicate Param", () => ing.CustomParameter = evt.newValue, refreshLeft: false, refreshDetail: false));
                        box.Add(paramField);
                    }

                    var bottomRow = new VisualElement();
                    bottomRow.AddToClassList("wwc-row-inline");
                    bottomRow.style.marginTop = 3f;

                    var countField = new IntegerField("数量") { value = ing.Count };
                    countField.style.width = 120f;
                    countField.RegisterValueChangedCallback(evt =>
                        ModifyRecipe(recipe, "Edit Ingredient Count", () => ing.Count = Mathf.Max(1, evt.newValue), refreshLeft: false, refreshDetail: false));
                    bottomRow.Add(countField);

                    var consumeToggle = new Toggle("合成时消耗") { value = ing.Consume };
                    consumeToggle.style.marginLeft = 10f;
                    consumeToggle.RegisterValueChangedCallback(evt =>
                        ModifyRecipe(recipe, "Toggle Consume", () => ing.Consume = evt.newValue, refreshLeft: false, refreshDetail: false));
                    bottomRow.Add(consumeToggle);

                    if (ing.MatchMode != CraftIngredientMatchMode.ExactId)
                    {
                        var distinctToggle = new Toggle("要求不同 ID") { value = ing.DistinctById };
                        distinctToggle.style.marginLeft = 10f;
                        distinctToggle.RegisterValueChangedCallback(evt =>
                            ModifyRecipe(recipe, "Toggle DistinctById", () => ing.DistinctById = evt.newValue, refreshLeft: false, refreshDetail: false));
                        bottomRow.Add(distinctToggle);
                    }

                    box.Add(bottomRow);
                    ingCard.Add(box);
                }
            }
            _detailScroll.Add(ingCard);

            // Card 3: Outputs
            var outCard = CreateCardWithButton($"合成产出 ({recipe.Outputs.Count})", "+ 添加产出", () =>
            {
                ModifyRecipe(recipe, "Add Output", () =>
                {
                    recipe.Outputs.Add(new CraftOutput { Id = string.Empty, Count = 1, Chance = 1f, Weight = 1f });
                }, refreshLeft: true, refreshDetail: true);
            });

            if (recipe.Outputs.Count == 0)
            {
                var empty = new Label("无显式产出条目（若仅通过业务 Payload 或事件处理结果，此处可留空）。");
                empty.style.opacity = 0.65f;
                outCard.Add(empty);
            }
            else
            {
                for (int i = 0; i < recipe.Outputs.Count; i++)
                {
                    int idx = i;
                    var o = recipe.Outputs[i];
                    var box = new VisualElement();
                    box.AddToClassList("wwc-sub-item");

                    var headRow = new VisualElement();
                    headRow.AddToClassList("wwc-row-inline");
                    headRow.Add(new Label($"产出 #{i + 1}") { style = { unityFontStyleAndWeight = FontStyle.Bold, flexGrow = 1f } });
                    var delBtn = new Button(() =>
                        ModifyRecipe(recipe, "Remove Output", () => recipe.Outputs.RemoveAt(idx), refreshLeft: true, refreshDetail: true))
                    { text = "删除" };
                    delBtn.AddToClassList("wwc-small-btn");
                    delBtn.AddToClassList("wwc-danger-btn");
                    headRow.Add(delBtn);
                    box.Add(headRow);

                    AddMaterialDropdown(box, "产出 ID", o.Id,
                        val => ModifyRecipe(recipe, "Edit Output ID", () => o.Id = val, refreshLeft: false, refreshDetail: false));

                    var numRow = new VisualElement();
                    numRow.AddToClassList("wwc-row-inline");

                    var countF = new IntegerField("数量") { value = o.Count };
                    countF.style.width = 110f;
                    countF.RegisterValueChangedCallback(evt =>
                        ModifyRecipe(recipe, "Edit Output Count", () => o.Count = Mathf.Max(1, evt.newValue), refreshLeft: false, refreshDetail: false));
                    numRow.Add(countF);

                    var chanceF = new FloatField("概率 (0-1)") { value = o.Chance };
                    chanceF.style.width = 140f;
                    chanceF.style.marginLeft = 8f;
                    chanceF.RegisterValueChangedCallback(evt =>
                        ModifyRecipe(recipe, "Edit Output Chance", () => o.Chance = Mathf.Clamp01(evt.newValue), refreshLeft: false, refreshDetail: false));
                    numRow.Add(chanceF);

                    var groupF = new TextField("权重组") { value = o.RollGroup ?? string.Empty };
                    groupF.style.flexGrow = 1f;
                    groupF.style.marginLeft = 8f;
                    groupF.RegisterValueChangedCallback(evt =>
                        ModifyRecipe(recipe, "Edit Output RollGroup", () => o.RollGroup = evt.newValue, refreshLeft: false, refreshDetail: false));
                    numRow.Add(groupF);

                    var weightF = new FloatField("权重") { value = o.Weight };
                    weightF.style.width = 100f;
                    weightF.style.marginLeft = 6f;
                    weightF.RegisterValueChangedCallback(evt =>
                        ModifyRecipe(recipe, "Edit Output Weight", () => o.Weight = Mathf.Max(0f, evt.newValue), refreshLeft: false, refreshDetail: false));
                    numRow.Add(weightF);

                    box.Add(numRow);

                    string tagsStr = o.Tags != null ? string.Join(", ", o.Tags) : string.Empty;
                    var tagsField = new TextField("附加标签 (逗号分隔，供连锁用)") { value = tagsStr };
                    tagsField.RegisterValueChangedCallback(evt =>
                    {
                        ModifyRecipe(recipe, "Edit Output Tags", () =>
                        {
                            o.Tags ??= new List<string>();
                            o.Tags.Clear();
                            if (!string.IsNullOrWhiteSpace(evt.newValue))
                            {
                                var parts = evt.newValue.Split(new[] { ',', ';', '，' }, StringSplitOptions.RemoveEmptyEntries);
                                for (int p = 0; p < parts.Length; p++)
                                {
                                    string t = parts[p].Trim();
                                    if (!string.IsNullOrEmpty(t))
                                        o.Tags.Add(t);
                                }
                            }
                        }, refreshLeft: false, refreshDetail: false);
                    });
                    box.Add(tagsField);

                    outCard.Add(box);
                }
            }
            _detailScroll.Add(outCard);

            // Card 4: External Conditions
            var condCard = CreateCardWithButton($"外部附加条件 ({recipe.Conditions.Count})", "+ 添加条件", () =>
            {
                ModifyRecipe(recipe, "Add Condition", () => recipe.Conditions.Add(new CraftConditionEntry()), refreshLeft: false, refreshDetail: true);
            });

            if (recipe.Conditions.Count == 0)
            {
                var empty = new Label("无外部条件（可选，例如工作台、角色等级、剧情 Flag 等）。");
                empty.style.opacity = 0.65f;
                condCard.Add(empty);
            }
            else
            {
                var knownConds = CraftKeyRegistry.ConditionKeys;
                for (int i = 0; i < recipe.Conditions.Count; i++)
                {
                    int idx = i;
                    var c = recipe.Conditions[i];
                    var row = new VisualElement();
                    row.AddToClassList("wwc-sub-item");
                    row.AddToClassList("wwc-row-inline");

                    if (knownConds.Count > 0)
                    {
                        var choices = new List<string>(knownConds.Count + 1);
                        var labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        for (int k = 0; k < knownConds.Count; k++)
                        {
                            choices.Add(knownConds[k].Key);
                            labels[knownConds[k].Key] = knownConds[k].FormatDropdownLabel();
                        }
                        choices.Add(CustomSentinel);
                        labels[CustomSentinel] = "自定义输入...";

                        bool isKnown = !string.IsNullOrWhiteSpace(c.Key) && labels.ContainsKey(c.Key.Trim());
                        string currentVal = isKnown ? c.Key.Trim() : CustomSentinel;
                        var keyCol = new VisualElement();
                        keyCol.style.flexGrow = 1f;

                        var popup = new PopupField<string>("Key", choices, currentVal,
                            v => labels.TryGetValue(v, out var lbl) ? lbl : v,
                            v => labels.TryGetValue(v, out var lbl) ? lbl : v);
                        popup.RegisterValueChangedCallback(evt =>
                        {
                            if (evt.newValue == CustomSentinel)
                                ModifyRecipe(recipe, "Switch Custom Condition Key", () => c.Key = string.Empty, refreshLeft: false, refreshDetail: true);
                            else
                                ModifyRecipe(recipe, "Pick Condition Key", () => c.Key = evt.newValue, refreshLeft: false, refreshDetail: true);
                        });
                        keyCol.Add(popup);

                        if (!isKnown)
                        {
                            var customField = new TextField { value = c.Key ?? string.Empty };
                            customField.RegisterValueChangedCallback(evt =>
                                ModifyRecipe(recipe, "Edit Condition Key", () => c.Key = evt.newValue, refreshLeft: false, refreshDetail: false));
                            keyCol.Add(customField);
                        }
                        row.Add(keyCol);
                    }
                    else
                    {
                        var kField = new TextField("Key") { value = c.Key ?? string.Empty };
                        kField.style.flexGrow = 1f;
                        kField.RegisterValueChangedCallback(evt =>
                            ModifyRecipe(recipe, "Edit Condition Key", () => c.Key = evt.newValue, refreshLeft: false, refreshDetail: false));
                        row.Add(kField);
                    }

                    string paramHint = CraftKeyRegistry.TryGetConditionKey(c.Key, out var condDesc) && !string.IsNullOrWhiteSpace(condDesc.ParameterHint)
                        ? condDesc.ParameterHint
                        : "条件参数（可选）";
                    var pField = new TextField("参数") { value = c.Parameter ?? string.Empty, tooltip = paramHint };
                    pField.style.flexGrow = 1f;
                    pField.style.marginLeft = 6f;
                    pField.RegisterValueChangedCallback(evt =>
                        ModifyRecipe(recipe, "Edit Condition Param", () => c.Parameter = evt.newValue, refreshLeft: false, refreshDetail: false));
                    row.Add(pField);

                    var negToggle = new Toggle("取反") { value = c.Negate };
                    negToggle.style.marginLeft = 6f;
                    negToggle.RegisterValueChangedCallback(evt =>
                        ModifyRecipe(recipe, "Toggle Condition Negate", () => c.Negate = evt.newValue, refreshLeft: false, refreshDetail: false));
                    row.Add(negToggle);

                    var delBtn = new Button(() =>
                        ModifyRecipe(recipe, "Remove Condition", () => recipe.Conditions.RemoveAt(idx), refreshLeft: false, refreshDetail: true))
                    { text = "×" };
                    delBtn.AddToClassList("wwc-mini-btn");
                    delBtn.AddToClassList("wwc-danger-btn");
                    row.Add(delBtn);

                    condCard.Add(row);
                }
            }
            _detailScroll.Add(condCard);

            // Card 5: Polymorphic Custom Business Payload
            BuildRecipePayloadCard(recipe);
        }

        private void BuildRecipePayloadCard(CraftRecipe recipe)
        {
            var card = CreateCard("配方业务载荷 (Custom Recipe Payload)");

            var payloadTypes = new List<Type>();
            foreach (var t in TypeCache.GetTypesDerivedFrom<CraftRecipePayload>())
            {
                if (!t.IsAbstract && !t.IsInterface && t.GetConstructor(Type.EmptyTypes) != null)
                    payloadTypes.Add(t);
            }
            payloadTypes.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));

            var typeNames = new List<string> { "（无扩展载荷）" };
            for (int i = 0; i < payloadTypes.Count; i++)
                typeNames.Add(payloadTypes[i].Name);

            int currentIdx = 0;
            if (recipe.Payload != null)
            {
                int found = payloadTypes.IndexOf(recipe.Payload.GetType());
                if (found >= 0) currentIdx = found + 1;
            }

            var typePopup = new PopupField<string>("载荷类型", typeNames, typeNames[currentIdx]);
            typePopup.RegisterValueChangedCallback(evt =>
            {
                int chosen = typeNames.IndexOf(evt.newValue);
                ModifyRecipe(recipe, "Change Recipe Payload Type", () =>
                {
                    if (chosen <= 0)
                        recipe.Payload = null;
                    else
                        recipe.Payload = (CraftRecipePayload)Activator.CreateInstance(payloadTypes[chosen - 1]);
                }, refreshLeft: false, refreshDetail: true);
            });
            card.Add(typePopup);

            if (recipe.Payload != null)
            {
                var so = new SerializedObject(recipe);
                var payloadProp = so.FindProperty("Payload");
                if (payloadProp != null)
                {
                    var pf = new PropertyField(payloadProp, recipe.Payload.GetType().Name);
                    pf.Bind(so);
                    pf.style.marginTop = 4f;
                    card.Add(pf);
                }
            }
            else
            {
                var hint = new Label("提示：任意项目均可继承 CraftRecipePayload 挂载专属数据（如桌宠投喂台词/动作、装备品质区间、特效预制体等），无需修改 WWCraft 插件代码。");
                hint.style.whiteSpace = WhiteSpace.Normal;
                hint.style.opacity = 0.65f;
                hint.style.marginTop = 4f;
                card.Add(hint);
            }

            _detailScroll.Add(card);
        }

        private void AddMaterialDropdown(VisualElement parent, string label, string currentValue, Action<string> onChanged)
        {
            var materials = CollectEffectiveMaterials();
            var ids = new List<string>(materials.Count + 1);
            var displayById = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < materials.Count; i++)
            {
                ids.Add(materials[i].Id);
                displayById[materials[i].Id] = materials[i].FormatDropdownLabel();
            }
            ids.Add(CustomSentinel);
            displayById[CustomSentinel] = "自定义输入…";

            bool isKnown = !string.IsNullOrEmpty(currentValue) && displayById.ContainsKey(currentValue);
            string initialChoice = isKnown ? currentValue : CustomSentinel;

            var popup = new PopupField<string>(
                label,
                ids,
                initialChoice,
                v => displayById.TryGetValue(v, out var d) ? d : v,
                v => displayById.TryGetValue(v, out var d) ? d : v);

            var customField = new TextField(label + "（手动）") { value = currentValue ?? string.Empty };
            customField.style.display = isKnown ? DisplayStyle.None : DisplayStyle.Flex;
            customField.RegisterValueChangedCallback(evt => onChanged?.Invoke(evt.newValue));

            popup.RegisterValueChangedCallback(evt =>
            {
                if (evt.newValue == CustomSentinel)
                {
                    customField.style.display = DisplayStyle.Flex;
                }
                else
                {
                    customField.style.display = DisplayStyle.None;
                    customField.SetValueWithoutNotify(evt.newValue);
                    onChanged?.Invoke(evt.newValue);
                }
            });

            parent.Add(popup);
            parent.Add(customField);
        }

        private void AddTagDropdown(VisualElement parent, string label, string currentValue, Action<string> onChanged)
        {
            var tags = CollectEffectiveTags();
            var choices = new List<string>(tags.Count + 1);
            for (int i = 0; i < tags.Count; i++)
                choices.Add(tags[i]);
            choices.Add(CustomSentinel);

            bool isKnown = !string.IsNullOrEmpty(currentValue) &&
                           choices.Exists(c => c != CustomSentinel && string.Equals(c, currentValue, StringComparison.OrdinalIgnoreCase));
            string initialChoice = isKnown
                ? choices.Find(c => c != CustomSentinel && string.Equals(c, currentValue, StringComparison.OrdinalIgnoreCase))
                : CustomSentinel;

            var popup = new PopupField<string>(
                label,
                choices,
                initialChoice,
                v => v == CustomSentinel ? "自定义输入…" : v,
                v => v == CustomSentinel ? "自定义输入…" : v);

            var customField = new TextField(label + "（手动）") { value = currentValue ?? string.Empty };
            customField.style.display = isKnown ? DisplayStyle.None : DisplayStyle.Flex;
            customField.RegisterValueChangedCallback(evt => onChanged?.Invoke(evt.newValue));

            popup.RegisterValueChangedCallback(evt =>
            {
                if (evt.newValue == CustomSentinel)
                {
                    customField.style.display = DisplayStyle.Flex;
                }
                else
                {
                    customField.style.display = DisplayStyle.None;
                    customField.SetValueWithoutNotify(evt.newValue);
                    onChanged?.Invoke(evt.newValue);
                }
            });

            parent.Add(popup);
            parent.Add(customField);
        }

        private void ModifyDatabase(string undoLabel, Action mutator, bool refreshLeft, bool refreshDetail)
        {
            if (_database == null) return;
            Undo.RecordObject(_database, undoLabel);
            mutator();
            EditorUtility.SetDirty(_database);
            UpdateToolbarBadges();
            if (refreshLeft) RefreshLeftList();
            if (refreshDetail) RefreshDetailPane();
        }

        private void ModifyRecipe(CraftRecipe recipe, string undoLabel, Action mutator, bool refreshLeft, bool refreshDetail)
        {
            if (recipe == null) return;
            Undo.RecordObject(recipe, undoLabel);
            mutator();
            EditorUtility.SetDirty(recipe);
            if (_database != null)
                EditorUtility.SetDirty(_database);
            UpdateToolbarBadges();
            if (refreshLeft) RefreshLeftList();
            if (refreshDetail) RefreshDetailPane();
        }

        private static VisualElement CreateCard(string title)
        {
            var card = new VisualElement();
            card.AddToClassList("wwc-card");
            var header = new VisualElement();
            header.AddToClassList("wwc-card-header");
            var lbl = new Label(title);
            lbl.AddToClassList("wwc-card-title");
            header.Add(lbl);
            card.Add(header);
            return card;
        }

        private static VisualElement CreateCardWithButton(string title, string buttonText, Action onClick)
        {
            var card = new VisualElement();
            card.AddToClassList("wwc-card");
            var header = new VisualElement();
            header.AddToClassList("wwc-card-header");
            var lbl = new Label(title);
            lbl.AddToClassList("wwc-card-title");
            header.Add(lbl);

            var btn = new Button(onClick) { text = buttonText };
            btn.AddToClassList("wwc-small-btn");
            btn.AddToClassList("wwc-primary-btn");
            header.Add(btn);

            card.Add(header);
            return card;
        }

        private static string FormatTriggerShort(CraftTriggerMode mode) => mode switch
        {
            CraftTriggerMode.Auto => "自动",
            CraftTriggerMode.Batch => "结算",
            _ => "手动"
        };
    }
}
