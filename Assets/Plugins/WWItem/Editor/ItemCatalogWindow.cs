using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace WWItem.Editor
{
    public sealed class ItemCatalogWindow : EditorWindow
    {
        private const string ItemsProperty = "_items";
        private const string AllCategoriesLabel = "全部分类";
        private const string UncategorizedLabel = "未分类";

        [SerializeField] private ItemCatalog _catalog;
        [SerializeField] private int _selected = -1;

        private readonly List<int> _visible = new();
        private SerializedObject _data;
        private ObjectField _catalogField;
        private ToolbarSearchField _search;
        private DropdownField _categoryFilter;
        private ListView _list;
        private Label _count;
        private ScrollView _details;
        private ScrollView _issues;
        private Button _add;
        private Button _copy;
        private Button _remove;
        private Button _save;
        private Button _validate;
        private Button _locate;

        [MenuItem("WW/Item/物品编辑器", false, 100)]
        public static void Open()
        {
            var window = GetWindow<ItemCatalogWindow>("WWItem 物品编辑器");
            if (Selection.activeObject is ItemCatalog catalog)
                window.SetCatalog(catalog);
            window.Show();
        }

        [OnOpenAsset]
        private static bool OnOpenAsset(int instanceId, int line)
        {
            if (EditorUtility.EntityIdToObject((EntityId)instanceId) is not ItemCatalog catalog)
                return false;

            var window = GetWindow<ItemCatalogWindow>("WWItem 物品编辑器");
            window.SetCatalog(catalog);
            window.Show();
            return true;
        }

        private void OnEnable()
        {
            minSize = new Vector2(670, 410);
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            ReleaseBinding();
        }

        public void CreateGUI()
        {
            ReleaseBinding();
            var root = rootVisualElement;
            root.Clear();
            root.AddToClassList("wwitem");
            if (!EditorGUIUtility.isProSkin)
                root.AddToClassList("wwitem-light");

            string scriptPath = AssetDatabase.GetAssetPath(MonoScript.FromScriptableObject(this));
            var stylesheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(
                scriptPath.Substring(0, scriptPath.LastIndexOf('/') + 1) + "ItemCatalogWindow.uss");
            if (stylesheet != null && !root.styleSheets.Contains(stylesheet))
                root.styleSheets.Add(stylesheet);

            var toolbar = new Toolbar();
            _catalogField = new ObjectField("物品库") { objectType = typeof(ItemCatalog), allowSceneObjects = false };
            _catalogField.AddToClassList("wwitem-catalog-field");
            _catalogField.RegisterValueChangedCallback(evt => SetCatalog(evt.newValue as ItemCatalog));
            toolbar.Add(_catalogField);
            toolbar.Add(new ToolbarButton(CreateCatalog) { text = "新建库" });
            _locate = new ToolbarButton(() => EditorGUIUtility.PingObject(_catalog)) { text = "定位" };
            _save = new ToolbarButton(SaveCatalog) { text = "保存" };
            _validate = new ToolbarButton(ShowValidation) { text = "检查" };
            toolbar.Add(_locate);
            toolbar.Add(new ToolbarSpacer { flex = true });
            toolbar.Add(_validate);
            toolbar.Add(_save);
            root.Add(toolbar);

            var split = new TwoPaneSplitView(0, 274, TwoPaneSplitViewOrientation.Horizontal);
            split.AddToClassList("wwitem-split");
            split.Add(BuildListPane());
            split.Add(BuildDetailPane());
            root.Add(split);

            var target = _catalog;
            if (target == null)
                target = Selection.activeObject as ItemCatalog ?? LoadSingleCatalog();
            SetCatalog(target);
        }

        private VisualElement BuildListPane()
        {
            var pane = new VisualElement { name = "item-list-pane" };
            pane.AddToClassList("wwitem-list-pane");
            _search = new ToolbarSearchField { name = "item-search", tooltip = "搜索名称、ID、分类或标签" };
            _search.RegisterValueChangedCallback(_ => RefreshList(selectVisible: true));
            pane.Add(_search);

            _categoryFilter = new DropdownField("分类", new List<string> { AllCategoriesLabel }, 0) { name = "item-category-filter" };
            _categoryFilter.style.marginTop = 4;
            _categoryFilter.style.marginBottom = 4;
            _categoryFilter.RegisterValueChangedCallback(_ => RefreshList(selectVisible: true));
            pane.Add(_categoryFilter);

            var commands = new VisualElement();
            commands.AddToClassList("wwitem-list-commands");
            _add = new Button(AddItem) { name = "item-add", text = "新建物品" };
            _add.AddToClassList("wwitem-primary");
            _copy = new Button(DuplicateItem) { name = "item-copy", text = "复制" };
            _remove = new Button(RemoveItem) { name = "item-remove", text = "删除" };
            commands.Add(_add);
            commands.Add(_copy);
            commands.Add(_remove);
            pane.Add(commands);

            _list = new ListView(_visible, 44, MakeRow, BindRow)
            {
                name = "item-list",
                selectionType = SelectionType.Single,
                showBorder = false
            };
            _list.selectionChanged += selected =>
            {
                _selected = selected.FirstOrDefault() is int index ? index : -1;
                ShowItem();
            };
            pane.Add(_list);
            _count = new Label();
            _count.AddToClassList("wwitem-count");
            pane.Add(_count);
            return pane;
        }

        private VisualElement BuildDetailPane()
        {
            var pane = new VisualElement { name = "item-detail-pane" };
            pane.AddToClassList("wwitem-detail-pane");
            _details = new ScrollView { name = "item-details" };
            _details.AddToClassList("wwitem-details");
            _issues = new ScrollView { name = "item-issues" };
            _issues.AddToClassList("wwitem-issues");
            _issues.style.display = DisplayStyle.None;
            pane.Add(_details);
            pane.Add(_issues);
            return pane;
        }

        private void SetCatalog(ItemCatalog catalog)
        {
            if (_catalog != catalog)
                _selected = -1;
            _catalog = catalog;
            if (_catalogField == null)
                return;

            ReleaseBinding();
            _data = catalog == null ? null : new SerializedObject(catalog);
            _catalogField.SetValueWithoutNotify(catalog);
            _search.SetValueWithoutNotify(string.Empty);
            RefreshCategoryChoices(resetToAll: true);
            _add.SetEnabled(catalog != null);
            _locate.SetEnabled(catalog != null);
            _search.SetEnabled(catalog != null);
            _categoryFilter.SetEnabled(catalog != null);
            _validate.SetEnabled(catalog != null);
            _save.SetEnabled(catalog != null);
            HideValidation();
            RefreshList(selectVisible: true, showItem: true);
        }

        private void ReleaseBinding()
        {
            _details?.Unbind();
            _data?.Dispose();
            _data = null;
        }

        private static ItemCatalog LoadSingleCatalog()
        {
            string[] guids = AssetDatabase.FindAssets("t:ItemCatalog");
            return guids.Length == 1
                ? AssetDatabase.LoadAssetAtPath<ItemCatalog>(AssetDatabase.GUIDToAssetPath(guids[0]))
                : null;
        }

        private void CreateCatalog()
        {
            string path = EditorUtility.SaveFilePanelInProject("新建物品库", "ItemCatalog", "asset", "选择物品库的保存位置。");
            if (string.IsNullOrEmpty(path))
                return;
            if (AssetDatabase.LoadMainAssetAtPath(path) != null)
            {
                ShowNotification(new GUIContent("此位置已有资产，请换一个文件名。"));
                return;
            }

            var catalog = CreateInstance<ItemCatalog>();
            AssetDatabase.CreateAsset(catalog, path);
            SetCatalog(catalog);
        }

        private void SaveCatalog()
        {
            if (_catalog == null)
                return;

            _data.ApplyModifiedProperties();
            _catalog.InvalidateCache();
            AssetDatabase.SaveAssetIfDirty(_catalog);
            ShowNotification(new GUIContent("物品库已保存"));
        }

        private void RefreshCategoryChoices(bool resetToAll = false)
        {
            if (_categoryFilter == null)
                return;

            var choices = new List<string> { AllCategoriesLabel };
            bool hasUncategorized = false;
            if (_catalog != null)
            {
                for (int i = 0; i < _catalog.Items.Count; i++)
                {
                    if (_catalog.Items[i] != null && string.IsNullOrWhiteSpace(_catalog.Items[i].Category))
                    {
                        hasUncategorized = true;
                        break;
                    }
                }
                choices.AddRange(_catalog.CollectDistinctCategories());
                if (hasUncategorized)
                    choices.Add(UncategorizedLabel);
            }

            string previous = resetToAll ? AllCategoriesLabel : _categoryFilter.value;
            _categoryFilter.choices = choices;
            _categoryFilter.SetValueWithoutNotify(choices.Contains(previous) ? previous : AllCategoriesLabel);
        }

        private void RefreshList(bool selectVisible, bool showItem = false)
        {
            _visible.Clear();
            string search = _search.value?.Trim();
            string category = _categoryFilter != null ? _categoryFilter.value : AllCategoriesLabel;
            if (_catalog != null)
            {
                for (int i = 0; i < _catalog.Items.Count; i++)
                    if (MatchesCategory(_catalog.Items[i], category) && MatchesSearch(_catalog.Items[i], search))
                        _visible.Add(i);
            }

            int row = _visible.IndexOf(_selected);
            if (row < 0 && selectVisible)
            {
                _selected = _visible.Count > 0 ? _visible[0] : -1;
                row = _visible.Count > 0 ? 0 : -1;
                showItem = true;
            }

            _list.RefreshItems();
            _list.SetSelectionWithoutNotify(row < 0 ? Array.Empty<int>() : new[] { row });
            _count.text = $"{_visible.Count} / {_catalog?.Items.Count ?? 0} 项";
            if (showItem)
                ShowItem();
        }

        private static bool MatchesCategory(ItemDefinition item, string category)
        {
            if (string.IsNullOrEmpty(category) || category == AllCategoriesLabel)
                return true;
            if (item == null)
                return false;
            if (category == UncategorizedLabel)
                return string.IsNullOrWhiteSpace(item.Category);
            return string.Equals(item.Category?.Trim(), category, StringComparison.OrdinalIgnoreCase);
        }

        private static bool MatchesSearch(ItemDefinition item, string search)
        {
            if (string.IsNullOrEmpty(search))
                return true;
            if (item == null)
                return false;

            return Contains(item.DisplayName, search) || Contains(item.Id, search) ||
                Contains(item.Category, search) ||
                (item.Tags != null && item.Tags.Exists(tag => Contains(tag, search)));
        }

        private static bool Contains(string text, string search) =>
            text != null && text.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;

        private static VisualElement MakeRow()
        {
            var row = new VisualElement();
            row.AddToClassList("wwitem-row");
            var icon = new Image { name = "icon", scaleMode = ScaleMode.ScaleToFit };
            icon.AddToClassList("wwitem-row-icon");
            var text = new VisualElement();
            text.AddToClassList("wwitem-row-text");
            text.Add(new Label { name = "title" });
            var subtitle = new Label { name = "subtitle" };
            subtitle.AddToClassList("wwitem-muted");
            text.Add(subtitle);
            row.Add(icon);
            row.Add(text);
            return row;
        }

        private void BindRow(VisualElement row, int visibleIndex)
        {
            ItemDefinition item = _catalog.Items[_visible[visibleIndex]];
            SetIcon(row.Q<Image>("icon"), item?.Icon);
            row.Q<Label>("title").text = ItemTitle(item);
            row.Q<Label>("subtitle").text = string.IsNullOrEmpty(item?.Category)
                ? item?.Id : $"{item.Id}  ·  {item.Category}";
        }

        private static void SetIcon(Image image, Sprite icon)
        {
            if (icon != null)
                image.sprite = icon;
            else
                image.image = EditorGUIUtility.ObjectContent(null, typeof(ItemCatalog)).image;
        }

        private static string ItemTitle(ItemDefinition item) =>
            string.IsNullOrWhiteSpace(item?.DisplayName) ? "未命名物品" : item.DisplayName;

        private bool HasSelection => _catalog != null && _selected >= 0 && _selected < _catalog.Items.Count;

        private void ShowItem()
        {
            _details.Unbind();
            _details.Clear();
            _copy.SetEnabled(HasSelection && _catalog.Items[_selected] != null);
            _remove.SetEnabled(HasSelection);
            if (!HasSelection)
            {
                string message = _catalog == null ? "选择或新建一个物品库。"
                    : _catalog.Items.Count == 0 ? "点击「新建物品」添加第一项。"
                    : "没有符合条件的物品。";
                _details.Add(new Label(message) { name = "empty-details" });
                return;
            }

            _data.UpdateIfRequiredOrScript();
            var item = _catalog.Items[_selected];
            var entry = _data.FindProperty(ItemsProperty).GetArrayElementAtIndex(_selected);
            var body = new VisualElement();
            var header = new VisualElement();
            header.AddToClassList("wwitem-header");
            var icon = new Image { scaleMode = ScaleMode.ScaleToFit };
            icon.AddToClassList("wwitem-preview");
            SetIcon(icon, item?.Icon);
            header.Add(icon);
            var title = new Label(ItemTitle(item)) { name = "item-title" };
            title.AddToClassList("wwitem-title");
            header.Add(title);
            body.Add(header);

            var id = new TextField("物品 ID") { name = "item-id", isDelayed = true };
            id.SetValueWithoutNotify(item?.Id ?? string.Empty);
            id.RegisterValueChangedCallback(evt => ChangeId(id, evt.newValue));
            body.Add(id);
            AddField(body, entry, nameof(ItemDefinition.DisplayName), "显示名称");
            AddField(body, entry, nameof(ItemDefinition.Category), "分类");
            AddField(body, entry, nameof(ItemDefinition.Icon), "图标");
            AddField(body, entry, nameof(ItemDefinition.Description), "描述");
            AddField(body, entry, nameof(ItemDefinition.Tags), "标签");

            body.Add(BuildPayload(entry.FindPropertyRelative(nameof(ItemDefinition.Payload))));
            _details.Add(body);
            body.Bind(_data);
            body.TrackPropertyValue(entry.FindPropertyRelative(nameof(ItemDefinition.DisplayName)),
                property => title.text = string.IsNullOrWhiteSpace(property.stringValue) ? "未命名物品" : property.stringValue);
            body.TrackPropertyValue(entry.FindPropertyRelative(nameof(ItemDefinition.Icon)),
                property => SetIcon(icon, property.objectReferenceValue as Sprite));
            body.TrackSerializedObjectValue(_data, _ => OnItemEdited());
        }

        private static void AddField(VisualElement parent, SerializedProperty entry, string name, string label) =>
            parent.Add(new PropertyField(entry.FindPropertyRelative(name), label) { name = name });

        private VisualElement BuildPayload(SerializedProperty property)
        {
            var panel = new VisualElement();
            panel.AddToClassList("wwitem-payload");
            var title = new Label("业务扩展");
            title.AddToClassList("wwitem-section-title");
            panel.Add(title);

            var types = TypeCache.GetTypesDerivedFrom<ItemPayload>()
                .Where(type => !type.IsAbstract && !type.ContainsGenericParameters &&
                    type.IsDefined(typeof(SerializableAttribute), false) && type.GetConstructor(Type.EmptyTypes) != null)
                .OrderBy(PayloadLabel).ToList();
            Type current = property.managedReferenceValue?.GetType();
            if (current != null && !types.Contains(current))
                types.Add(current);

            var labels = new List<string> { "普通物品" };
            foreach (var type in types)
            {
                string label = PayloadLabel(type);
                labels.Add(labels.Contains(label) ? $"{label} ({type.FullName})" : label);
            }

            var picker = new DropdownField("扩展类型", labels, current == null ? 0 : types.IndexOf(current) + 1)
            {
                name = "item-payload-type"
            };
            string path = property.propertyPath;
            picker.RegisterValueChangedCallback(evt =>
            {
                _data.UpdateIfRequiredOrScript();
                var selectedPayload = _data.FindProperty(path);
                int index = labels.IndexOf(evt.newValue);
                selectedPayload.managedReferenceValue = index > 0
                    ? Activator.CreateInstance(types[index - 1]) : null;
                _data.ApplyModifiedProperties();
                HideValidation();
                ShowItem();
            });
            panel.Add(picker);
            if (current != null)
                panel.Add(new PropertyField(property, PayloadLabel(current)) { name = "item-payload-fields" });
            return panel;
        }

        private static string PayloadLabel(Type type) =>
            (Attribute.GetCustomAttribute(type, typeof(DisplayNameAttribute)) as DisplayNameAttribute)?.DisplayName ?? type.Name;

        private void ChangeId(TextField field, string value)
        {
            if (!HasSelection)
                return;
            string previous = _catalog.Items[_selected]?.Id ?? string.Empty;
            string next = value?.Trim();
            if (next == previous)
            {
                field.SetValueWithoutNotify(previous);
                return;
            }

            if (!ItemDefinition.IsValidId(next) ||
                (_catalog.TryGetItem(next, out var other) && !ReferenceEquals(other, _catalog.Items[_selected])))
            {
                field.SetValueWithoutNotify(previous);
                ShowNotification(new GUIContent("物品 ID 必须有效且唯一。"));
                return;
            }

            _data.UpdateIfRequiredOrScript();
            var entry = _data.FindProperty(ItemsProperty).GetArrayElementAtIndex(_selected);
            entry.FindPropertyRelative(nameof(ItemDefinition.Id)).stringValue = next;
            _data.ApplyModifiedProperties();
            _catalog.InvalidateCache();
            field.SetValueWithoutNotify(next);
            HideValidation();
            RefreshList(selectVisible: false);
        }

        private void AddItem()
        {
            if (_catalog == null)
                return;

            Append(new ItemDefinition { Id = UniqueId("item"), DisplayName = "新物品" });
        }

        private void DuplicateItem()
        {
            if (!HasSelection)
                return;

            // Cloning the host makes a separate graph for the managed payload and preserves asset references.
            var snapshot = Instantiate(_catalog);
            try
            {
                var source = snapshot.Items[_selected];
                source.Id = UniqueId(ItemDefinition.IsValidId(source.Id) ? source.Id + "_copy" : "item_copy");
                source.DisplayName = ItemTitle(source) + "（副本）";
                Append(source);
            }
            finally
            {
                DestroyImmediate(snapshot);
            }
        }

        private string UniqueId(string baseId)
        {
            string id = baseId;
            int suffix = 2;
            while (_catalog.TryGetItem(id, out _))
                id = $"{baseId}_{suffix++}";
            return id;
        }

        private void Append(ItemDefinition item)
        {
            _data.UpdateIfRequiredOrScript();
            var items = _data.FindProperty(ItemsProperty);
            int newIndex = items.arraySize;
            items.arraySize++;
            var entry = items.GetArrayElementAtIndex(newIndex);
            entry.FindPropertyRelative(nameof(ItemDefinition.Id)).stringValue = item.Id;
            entry.FindPropertyRelative(nameof(ItemDefinition.DisplayName)).stringValue = item.DisplayName;
            entry.FindPropertyRelative(nameof(ItemDefinition.Category)).stringValue = item.Category ?? string.Empty;
            entry.FindPropertyRelative(nameof(ItemDefinition.Icon)).objectReferenceValue = item.Icon;
            entry.FindPropertyRelative(nameof(ItemDefinition.Description)).stringValue = item.Description ?? string.Empty;
            var tags = entry.FindPropertyRelative(nameof(ItemDefinition.Tags));
            tags.arraySize = item.Tags?.Count ?? 0;
            for (int i = 0; i < tags.arraySize; i++)
                tags.GetArrayElementAtIndex(i).stringValue = item.Tags[i];
            entry.FindPropertyRelative(nameof(ItemDefinition.Payload)).managedReferenceValue = item.Payload;
            _data.ApplyModifiedProperties();
            _catalog.InvalidateCache();
            RefreshCategoryChoices();
            SelectItem(newIndex);
        }

        private void RemoveItem()
        {
            if (!HasSelection || !EditorUtility.DisplayDialog(
                "删除物品", $"从物品库删除「{ItemTitle(_catalog.Items[_selected])}」？", "删除", "取消"))
                return;

            _data.UpdateIfRequiredOrScript();
            var items = _data.FindProperty(ItemsProperty);
            items.DeleteArrayElementAtIndex(_selected);
            _data.ApplyModifiedProperties();
            _catalog.InvalidateCache();
            _selected = Mathf.Min(_selected, _catalog.Items.Count - 1);
            RefreshCategoryChoices();
            HideValidation();
            RefreshList(selectVisible: true, showItem: true);
        }

        private void SelectItem(int index)
        {
            _selected = index;
            _search.SetValueWithoutNotify(string.Empty);
            if (_categoryFilter != null && HasSelection && !MatchesCategory(_catalog.Items[_selected], _categoryFilter.value))
                _categoryFilter.SetValueWithoutNotify(AllCategoriesLabel);
            HideValidation();
            RefreshList(selectVisible: true, showItem: true);
            int row = _visible.IndexOf(index);
            if (row >= 0)
                _list.ScrollToItem(row);
        }

        private void ShowValidation()
        {
            if (_catalog == null)
                return;

            var issues = ItemCatalogValidator.Inspect(_catalog);
            _issues.Clear();
            _issues.style.display = DisplayStyle.Flex;
            if (issues.Count == 0)
            {
                _issues.Add(new HelpBox($"已检查 {_catalog.Items.Count} 项物品，配置有效。", HelpBoxMessageType.Info));
                return;
            }

            foreach (var (index, message) in issues)
            {
                if (index < 0)
                    _issues.Add(new HelpBox(message, HelpBoxMessageType.Error));
                else
                {
                    var item = _catalog.Items[index];
                    var jump = new Button(() => SelectItem(index)) { text = $"{ItemTitle(item)} · {message}" };
                    jump.AddToClassList("wwitem-issue");
                    _issues.Add(jump);
                }
            }
        }

        private void HideValidation()
        {
            _issues.Clear();
            _issues.style.display = DisplayStyle.None;
        }

        private void OnItemEdited()
        {
            _catalog?.InvalidateCache();
            RefreshCategoryChoices();
            HideValidation();
            RefreshList(selectVisible: false);
        }

        private void OnUndoRedo()
        {
            if (_data == null)
                return;
            _data.Update();
            _catalog?.InvalidateCache();
            RefreshCategoryChoices();
            HideValidation();
            RefreshList(selectVisible: true, showItem: true);
        }
    }
}
