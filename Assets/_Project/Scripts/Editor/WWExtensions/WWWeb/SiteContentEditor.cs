using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace DesktopGame.Editor
{
    internal abstract class SiteContentEditor : EditorWindow
    {
        private const string LayoutPath = "Assets/_Project/Scripts/Editor/WWExtensions/WWWeb/SiteContentEditor.uxml";

        [SerializeField] private int _tab;
        [SerializeField] private int _selected = -1;

        private readonly List<int> _visible = new();
        private readonly List<int> _included = new();
        private readonly List<Button> _tabs = new();
        private ListView _list;
        private ToolbarSearchField _search;
        private ScrollView _inspector;
        private VisualElement _create;
        private TextField _newKey;
        private Button _add;
        private Button _delete;
        private HelpBox _feedback;
        private VisualElement _summary;
        private int _recordCount = -1;

        protected SerializedObject Data { get; private set; }
        protected int Tab => _tab;
        protected abstract string AssetPath { get; }
        protected abstract string SiteAddress { get; }
        protected abstract string[] Sections { get; }
        protected abstract SerializedProperty Records { get; }
        protected virtual string NewKeyLabel => null;
        protected virtual bool CanReorder => true;

        protected static void OpenWindow<T>(string title) where T : SiteContentEditor
        {
            var window = GetWindow<T>();
            window.titleContent = new GUIContent(title);
            window.minSize = new Vector2(640, 420);
            window.Show();
            window.Focus();
        }

        public void CreateGUI()
        {
            ReleaseBinding();
            var root = rootVisualElement;
            root.Clear();
            var asset = AssetDatabase.LoadMainAssetAtPath(AssetPath);
            var layout = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(LayoutPath);
            if (!asset || !layout)
            {
                root.Add(new HelpBox($"无法加载编辑器布局或内容资产：{AssetPath}", HelpBoxMessageType.Error));
                return;
            }

            Data = new SerializedObject(asset);
            layout.CloneTree(root);
            root.Q<Label>("site-address").text = SiteAddress;
            root.Q<Button>("locate").clicked += () => EditorGUIUtility.PingObject(asset);
            root.Q<Button>("save").clicked += Save;
            root.Q<Button>("validate").clicked += ShowValidation;
            _summary = root.Q("summary");
            _inspector = root.Q<ScrollView>("details");
            _feedback = root.Q<HelpBox>("feedback");
            _search = root.Q<ToolbarSearchField>("search");
            _search.RegisterValueChangedCallback(_ => RefreshList());
            _add = root.Q<Button>("add");
            _add.clicked += BeginAdd;
            _create = root.Q("create");
            _newKey = root.Q<TextField>("new-key");
            _newKey.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
                {
                    Create(_newKey.value);
                    evt.StopPropagation();
                }
            });
            root.Q<Button>("create-confirm").clicked += () => Create(_newKey.value);
            root.Q<Button>("create-cancel").clicked += HideCreate;

            _tabs.Clear();
            var tabBar = root.Q("tabs");
            for (int i = 0; i < Sections.Length; i++)
            {
                int tab = i;
                var button = new ToolbarButton(() => SelectTab(tab)) { text = Sections[i] };
                tabBar.Add(button);
                _tabs.Add(button);
            }

            _list = root.Q<ListView>("records");
            _list.itemsSource = _visible;
            _list.makeItem = MakeListItem;
            _list.bindItem = BindListItem;
            _list.selectedIndicesChanged += SelectRecord;
            root.TrackSerializedObjectValue(Data, _ => RefreshList(keepEditing: true));

            SelectTab(Mathf.Clamp(_tab, 0, Sections.Length - 1), keepSelection: true);
        }

        protected virtual void DrawSummary(VisualElement container) { }
        protected virtual bool Includes(SerializedProperty row) => true;
        protected abstract (string Title, string Secondary) Describe(SerializedProperty row);
        protected abstract void DrawRecord(VisualElement container, SerializedProperty row);
        protected abstract void Initialize(SerializedProperty row, string key);
        protected virtual string CheckNewKey(string key) => null;
        protected virtual void OnAdded(SerializedProperty row) { }
        protected virtual void BeforeDelete(SerializedProperty row) { }
        protected virtual string CannotDelete(SerializedProperty row) => null;
        protected virtual IEnumerable<string> ValidateContent() { yield break; }
        protected virtual void SaveAssets() => AssetDatabase.SaveAssetIfDirty(Data.targetObject);

        protected static SerializedProperty At(SerializedProperty row, string field) => row.FindPropertyRelative(field);
        protected static string Text(SerializedProperty row, string field) => At(row, field).stringValue;
        protected static int Number(SerializedProperty row, string field) => At(row, field).intValue;
        protected static void Set(SerializedProperty row, string field, string value) => At(row, field).stringValue = value;
        protected static void Set(SerializedProperty row, string field, int value) => At(row, field).intValue = value;
        protected static void Set(SerializedProperty row, string field, Object value) => At(row, field).objectReferenceValue = value;

        protected static IEnumerable<SerializedProperty> Items(SerializedProperty array)
        {
            for (int i = 0; i < array.arraySize; i++)
                yield return array.GetArrayElementAtIndex(i);
        }

        protected static SerializedProperty Append(SerializedProperty array)
        {
            int index = array.arraySize;
            array.InsertArrayElementAtIndex(index);
            return array.GetArrayElementAtIndex(index);
        }

        protected static string Snippet(string text)
        {
            text = (text ?? string.Empty).Trim();
            int end = text.IndexOfAny(new[] { '\r', '\n' });
            return end >= 0 ? text.Substring(0, end) : text;
        }

        protected static string TitleOr(string text, string fallback) =>
            string.IsNullOrWhiteSpace(text) ? fallback : text;

        protected static void ReadOnly(VisualElement container, string label, string value)
        {
            var field = new TextField(label) { value = value ?? string.Empty, isReadOnly = true };
            field.AddToClassList(BaseField<string>.alignedFieldUssClassName);
            container.Add(field);
        }

        protected static void Field(VisualElement container, SerializedProperty property, string label)
        {
            var field = new PropertyField(property, label);
            container.Add(field);
            field.BindProperty(property);
        }

        protected static void Fields(VisualElement container, SerializedProperty row, params (string Name, string Label)[] fields)
        {
            foreach (var (field, label) in fields)
                Field(container, At(row, field), label);
        }

        protected static void SpriteField(VisualElement container, SerializedProperty property, string label)
        {
            Field(container, property, label);
            var preview = new Image { scaleMode = ScaleMode.ScaleToFit };
            preview.AddToClassList("sprite-preview");
            container.Add(preview);
            preview.TrackPropertyValue(property, UpdatePreview);
            UpdatePreview(property);

            void UpdatePreview(SerializedProperty value)
            {
                preview.sprite = value.objectReferenceValue as Sprite;
                preview.style.display = preview.sprite != null ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        protected static void LongText(VisualElement container, SerializedProperty property, string label, int height = 210)
        {
            var field = new TextField(label) { multiline = true, verticalScrollerVisibility = ScrollerVisibility.Auto };
            field.AddToClassList("long-text");
            field.style.minHeight = height;
            container.Add(field);
            field.BindProperty(property);
        }

        protected static void Pick<T>(VisualElement container, string label, List<T> choices, T current,
            Action<T> set, Func<T, string> display = null)
        {
            if (!choices.Contains(current))
                choices.Add(current);
            var field = new PopupField<T>(label, choices, choices.IndexOf(current), display, display);
            field.AddToClassList(BaseField<T>.alignedFieldUssClassName);
            field.RegisterValueChangedCallback(evt => set(evt.newValue));
            container.Add(field);
        }

        protected void ApplyChoice(string path, Action<SerializedProperty> assign)
        {
            Data.UpdateIfRequiredOrScript();
            assign(Data.FindProperty(path));
            Data.ApplyModifiedProperties();
        }

        protected void Feedback(string message, HelpBoxMessageType kind)
        {
            _feedback.text = message;
            _feedback.tooltip = message;
            _feedback.messageType = kind;
            _feedback.style.display = DisplayStyle.Flex;
        }

        private void OnEnable() => Undo.undoRedoPerformed += RefreshAfterUndo;

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= RefreshAfterUndo;
            ReleaseBinding();
        }

        private void ReleaseBinding()
        {
            rootVisualElement.Unbind();
            Data?.Dispose();
            Data = null;
        }

        private void SelectTab(int tab, bool keepSelection = false)
        {
            _tab = tab;
            if (!keepSelection)
                _selected = -1;

            for (int i = 0; i < _tabs.Count; i++)
                _tabs[i].EnableInClassList("selected-tab", _tab == i);
            _tabs[0].parent.style.display = Sections.Length > 1 ? DisplayStyle.Flex : DisplayStyle.None;
            _add.text = $"新建{Sections[_tab]}";
            _search.SetValueWithoutNotify(string.Empty);
            _feedback.style.display = DisplayStyle.None;
            HideCreate();
            BuildSummary();
            RefreshList(rebuildDetails: true);
        }

        private void BuildSummary()
        {
            _summary.Unbind();
            _summary.Clear();
            DrawSummary(_summary);
            _summary.style.display = _summary.childCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void RefreshAfterUndo()
        {
            if (Data == null)
                return;

            Data.UpdateIfRequiredOrScript();
            BuildSummary();
            RefreshList(rebuildDetails: true);
        }

        private void RefreshList(bool rebuildDetails = false, bool keepEditing = false)
        {
            var rows = Records;
            bool sizeChanged = _recordCount != rows.arraySize;
            _recordCount = rows.arraySize;
            int previousSelection = _selected;
            _included.Clear();
            _visible.Clear();
            string query = _search.value?.Trim() ?? string.Empty;

            for (int i = 0; i < rows.arraySize; i++)
            {
                var row = rows.GetArrayElementAtIndex(i);
                if (!Includes(row))
                    continue;

                _included.Add(i);
                var (title, secondary) = Describe(row);
                if (title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    secondary.Contains(query, StringComparison.OrdinalIgnoreCase))
                    _visible.Add(i);
            }

            if (!_visible.Contains(_selected) && (!keepEditing || !_included.Contains(_selected)))
                _selected = _visible.Count == 0 ? -1 : _visible[0];

            _list.RefreshItems();
            int visibleSelection = _visible.IndexOf(_selected);
            _list.SetSelectionWithoutNotify(visibleSelection >= 0 ? new[] { visibleSelection } : Array.Empty<int>());
            rootVisualElement.Q<Label>("record-count").text = _visible.Count == _included.Count
                ? $"{_included.Count} 条"
                : $"{_visible.Count} / {_included.Count} 条";

            if (rebuildDetails || sizeChanged || _selected != previousSelection)
                RebuildDetails();
            else if (_delete != null)
                RefreshDeleteAction();
        }

        private static VisualElement MakeListItem()
        {
            var item = new VisualElement();
            item.AddToClassList("record");
            item.Add(new Label { name = "title" });
            item.Add(new Label { name = "secondary" });
            return item;
        }

        private void BindListItem(VisualElement item, int index)
        {
            var (title, secondary) = Describe(Records.GetArrayElementAtIndex(_visible[index]));
            item.Q<Label>("title").text = title;
            item.Q<Label>("secondary").text = secondary;
            item.tooltip = $"{title}\n{secondary}";
        }

        private void SelectRecord(IEnumerable<int> indices)
        {
            foreach (int index in indices)
            {
                _selected = _visible[index];
                RebuildDetails();
                return;
            }
        }

        private void RebuildDetails()
        {
            _inspector.Unbind();
            _inspector.Clear();
            _inspector.scrollOffset = Vector2.zero;
            _delete = null;
            if (_selected < 0)
            {
                _inspector.Add(new Label("当前没有可编辑的记录。"));
                return;
            }

            var row = Records.GetArrayElementAtIndex(_selected);
            var actions = new Toolbar { name = "record-actions" };
            actions.Add(new VisualElement { name = "record-actions-spacer" });
            if (CanReorder)
            {
                int position = _included.IndexOf(_selected);
                actions.Add(ActionButton("上移", () => Move(-1), position > 0));
                actions.Add(ActionButton("下移", () => Move(1), position + 1 < _included.Count));
            }
            _delete = new ToolbarButton(Delete) { text = "删除" };
            actions.Add(_delete);
            RefreshDeleteAction();
            _inspector.Add(actions);
            var fields = new VisualElement { name = "fields" };
            _inspector.Add(fields);
            DrawRecord(fields, row);
        }

        private void RefreshDeleteAction()
        {
            string reason = CannotDelete(Records.GetArrayElementAtIndex(_selected));
            _delete.SetEnabled(reason == null);
            _delete.tooltip = reason;
        }

        private static Button ActionButton(string label, Action run, bool enabled)
        {
            var button = new ToolbarButton(run) { text = label };
            button.SetEnabled(enabled);
            return button;
        }

        private void BeginAdd()
        {
            if (NewKeyLabel == null)
            {
                Create(string.Empty);
                return;
            }

            _newKey.label = NewKeyLabel;
            _newKey.SetValueWithoutNotify(string.Empty);
            _create.style.display = DisplayStyle.Flex;
            _newKey.Focus();
        }

        private void HideCreate() => _create.style.display = DisplayStyle.None;

        private void Create(string key)
        {
            key = key.Trim();
            string error = CheckNewKey(key);
            if (error != null)
            {
                Feedback(error, HelpBoxMessageType.Warning);
                return;
            }

            var rows = Records;
            _selected = rows.arraySize;
            Edit($"新建{Sections[_tab]}", () =>
            {
                var row = Append(rows);
                Initialize(row, key);
                OnAdded(row);
            });
            _search.SetValueWithoutNotify(string.Empty);
            HideCreate();
            BuildSummary();
            RefreshList(rebuildDetails: true);
            _list.ScrollToItem(_visible.IndexOf(_selected));
        }

        private void Move(int offset)
        {
            int position = _included.IndexOf(_selected);
            int destination = _included[position + offset];
            Edit($"调整{Sections[_tab]}顺序", () => Records.MoveArrayElement(_selected, destination));
            _selected = destination;
            RefreshList(rebuildDetails: true);
        }

        private void Delete()
        {
            var row = Records.GetArrayElementAtIndex(_selected);
            if (CannotDelete(row) != null)
                return;
            if (!EditorUtility.DisplayDialog("删除记录", $"删除「{Describe(row).Title}」？可使用 Unity 撤销恢复。", "删除", "取消"))
                return;

            int position = _included.IndexOf(_selected);
            int next = position + 1 < _included.Count ? _included[position + 1] - 1 :
                position > 0 ? _included[position - 1] : -1;
            Edit($"删除{Sections[_tab]}", () =>
            {
                BeforeDelete(row);
                Records.DeleteArrayElementAtIndex(_selected);
            });
            _selected = next;
            BuildSummary();
            RefreshList(rebuildDetails: true);
        }

        private void Edit(string name, Action change)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(name);
            change();
            Data.ApplyModifiedProperties();
            Undo.CollapseUndoOperations(group);
            _feedback.style.display = DisplayStyle.None;
        }

        private void Save()
        {
            Data.ApplyModifiedProperties();
            SaveAssets();
            Feedback("已保存内容资产。", HelpBoxMessageType.Info);
        }

        private void ShowValidation()
        {
            Data.ApplyModifiedProperties();
            var issues = new List<string>(ValidateContent());
            Feedback(issues.Count == 0 ? "内容检查通过。" : string.Join("\n", issues),
                issues.Count == 0 ? HelpBoxMessageType.Info : HelpBoxMessageType.Warning);
        }
    }
}
