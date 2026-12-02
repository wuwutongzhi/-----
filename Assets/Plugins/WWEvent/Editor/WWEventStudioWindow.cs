using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace WWEvent.Editor
{
    public sealed class WWEventStudioWindow : EditorWindow
    {
        private const string EventsProp = "_events";
        private const string RulesProp = "_reactionRules";
        private const string AllFilter = "全部";

        private enum StudioTab
        {
            Catalog = 0,
            CrossReference = 1,
            LiveMonitor = 2
        }

        [SerializeField] private EventCatalog _catalog;
        [SerializeField] private int _selectedEventIndex = -1;
        [SerializeField] private int _activeTab;

        private readonly List<int> _visibleEvents = new List<int>();
        private SerializedObject _data;

        private ObjectField _catalogField;
        private ToolbarButton[] _tabButtons;
        private VisualElement _bodyContainer;

        // Tab 1 controls
        private ToolbarSearchField _eventSearch;
        private PopupField<string> _kindFilter;
        private PopupField<string> _categoryFilter;
        private ListView _eventList;
        private Label _eventCountLabel;
        private ScrollView _eventDetails;

        // Tab 2 controls
        private ScrollView _crossRefScroll;
        private string _usageSearch = string.Empty;
        private string _usageDirectionFilter = AllFilter;

        // Tab 3 controls
        private bool _monitorPaused;
        private string _monitorSearch = string.Empty;
        private string _fireKey = string.Empty;
        private string _firePayload = string.Empty;
        private Label _liveStatusLabel;
        private ScrollView _monitorScroll;

        [MenuItem("WW/Event/事件总线编辑器 (WWEvent Studio)", false, 40)]
        public static void Open()
        {
            Open(Selection.activeObject as EventCatalog);
        }

        public static void Open(EventCatalog catalog)
        {
            var window = GetWindow<WWEventStudioWindow>("WWEvent Studio");
            window.minSize = new Vector2(820, 500);
            if (catalog != null)
                window.SetCatalog(catalog);
            window.Show();
            window.Focus();
        }

        [OnOpenAsset]
        private static bool OnOpenAsset(int instanceId, int line)
        {
            if (EditorUtility.EntityIdToObject((EntityId)instanceId) is not EventCatalog catalog)
                return false;

            Open(catalog);
            return true;
        }

        private void OnEnable()
        {
            Undo.undoRedoPerformed += OnUndoRedo;
            EventMonitor.Recorded += OnMonitorRecorded;
            EventMonitor.LiveBusesChanged += OnLiveBusesChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            EventMonitor.Recorded -= OnMonitorRecorded;
            EventMonitor.LiveBusesChanged -= OnLiveBusesChanged;
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            ReleaseBinding();
        }

        public void CreateGUI()
        {
            ReleaseBinding();
            var root = rootVisualElement;
            root.Clear();
            root.AddToClassList("wwevent");
            if (!EditorGUIUtility.isProSkin)
                root.AddToClassList("wwevent-light");

            string scriptPath = AssetDatabase.GetAssetPath(MonoScript.FromScriptableObject(this));
            string folder = Path.GetDirectoryName(scriptPath)?.Replace('\\', '/') ?? string.Empty;
            var stylesheet = AssetDatabase.LoadAssetAtPath<StyleSheet>($"{folder}/WWEventStudioWindow.uss");
            if (stylesheet != null && !root.styleSheets.Contains(stylesheet))
                root.styleSheets.Add(stylesheet);

            root.Add(BuildToolbar());

            _bodyContainer = new VisualElement();
            _bodyContainer.AddToClassList("wwevent-body");
            root.Add(_bodyContainer);

            var target = _catalog != null ? _catalog : (Selection.activeObject as EventCatalog ?? LoadSingleCatalog());
            SetCatalog(target, rebuildBody: false);
            SwitchTab((StudioTab)_activeTab);
        }

        private Toolbar BuildToolbar()
        {
            var toolbar = new Toolbar();
            _catalogField = new ObjectField("事件库") { objectType = typeof(EventCatalog), allowSceneObjects = false };
            _catalogField.AddToClassList("wwevent-catalog-field");
            _catalogField.RegisterValueChangedCallback(evt => SetCatalog(evt.newValue as EventCatalog));
            toolbar.Add(_catalogField);

            toolbar.Add(new ToolbarButton(CreateCatalogAsset) { text = "新建库" });
            toolbar.Add(new ToolbarButton(() =>
            {
                if (_catalog != null)
                    EditorGUIUtility.PingObject(_catalog);
            }) { text = "定位" });
            toolbar.Add(new ToolbarButton(RefreshExternalReferences) { text = "刷新引用" });
            toolbar.Add(new ToolbarButton(SaveCatalog) { text = "保存" });
            toolbar.Add(new ToolbarSpacer { flex = true });

            string[] tabTitles = { "1. 事件目录", "2. 引用 · 联动 · 校验", "3. 运行时监控" };
            _tabButtons = new ToolbarButton[tabTitles.Length];
            for (int i = 0; i < tabTitles.Length; i++)
            {
                int idx = i;
                var btn = new ToolbarButton(() => SwitchTab((StudioTab)idx)) { text = tabTitles[i] };
                btn.AddToClassList("wwevent-tab-btn");
                _tabButtons[i] = btn;
                toolbar.Add(btn);
            }

            return toolbar;
        }

        private void SwitchTab(StudioTab tab)
        {
            _activeTab = (int)tab;
            if (_tabButtons != null)
            {
                for (int i = 0; i < _tabButtons.Length; i++)
                    _tabButtons[i].EnableInClassList("wwevent-tab-active", i == _activeTab);
            }

            RebuildActiveTab();
        }

        private void RebuildActiveTab()
        {
            if (_bodyContainer == null)
                return;

            _bodyContainer.Clear();
            switch ((StudioTab)_activeTab)
            {
                case StudioTab.Catalog:
                    BuildCatalogTab(_bodyContainer);
                    break;
                case StudioTab.CrossReference:
                    BuildCrossReferenceTab(_bodyContainer);
                    break;
                case StudioTab.LiveMonitor:
                    BuildMonitorTab(_bodyContainer);
                    break;
            }
        }

        public void SetCatalog(EventCatalog catalog, bool rebuildBody = true)
        {
            if (_catalog != catalog)
                _selectedEventIndex = -1;
            _catalog = catalog;
            if (_catalogField != null)
                _catalogField.SetValueWithoutNotify(_catalog);

            ReleaseBinding();
            if (_catalog != null)
                _data = new SerializedObject(_catalog);

            if (rebuildBody)
                RebuildActiveTab();
        }

        private void ReleaseBinding()
        {
            _data?.Dispose();
            _data = null;
        }

        private void OnUndoRedo()
        {
            if (_catalog == null)
                return;

            _data?.Update();
            _catalog.InvalidateLookup();
            RebuildActiveTab();
        }

        private void OnPlayModeStateChanged(PlayModeStateChange _)
        {
            if ((StudioTab)_activeTab == StudioTab.LiveMonitor)
                RefreshMonitorView();
        }

        private void OnLiveBusesChanged()
        {
            if ((StudioTab)_activeTab == StudioTab.LiveMonitor)
                EditorApplication.delayCall += RefreshMonitorHeader;
        }

        private void OnMonitorRecorded(EventMonitorRecord _)
        {
            if (_monitorPaused || (StudioTab)_activeTab != StudioTab.LiveMonitor)
                return;

            EditorApplication.delayCall += RefreshMonitorLogs;
        }

        private void RefreshExternalReferences()
        {
            EventReferenceRegistry.Refresh();
            RebuildActiveTab();
        }

        private void SaveCatalog()
        {
            if (_catalog == null)
                return;

            _data?.ApplyModifiedProperties();
            _catalog.InvalidateLookup();
            EditorUtility.SetDirty(_catalog);
            AssetDatabase.SaveAssetIfDirty(_catalog);
        }

        private void CreateCatalogAsset()
        {
            string path = EditorUtility.SaveFilePanelInProject(
                "新建事件总线目录",
                "DesktopEventCatalog",
                "asset",
                "选择保存 EventCatalog 资产的位置");
            if (string.IsNullOrEmpty(path))
                return;

            var created = CreateInstance<EventCatalog>();
            AssetDatabase.CreateAsset(created, path);
            AssetDatabase.SaveAssets();
            SetCatalog(created);
            EditorGUIUtility.PingObject(created);
        }

        private static EventCatalog LoadSingleCatalog()
        {
            var guids = AssetDatabase.FindAssets("t:EventCatalog");
            if (guids.Length == 0)
                return null;
            return AssetDatabase.LoadAssetAtPath<EventCatalog>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        #region Tab 1: Event Catalog

        private void BuildCatalogTab(VisualElement container)
        {
            var split = new TwoPaneSplitView(0, 300, TwoPaneSplitViewOrientation.Horizontal);
            split.AddToClassList("wwevent-split");

            var listPane = new VisualElement();
            listPane.AddToClassList("wwevent-list-pane");

            _eventSearch = new ToolbarSearchField { tooltip = "按 Key、显示名或分类搜索" };
            _eventSearch.RegisterValueChangedCallback(_ => RefreshEventList(selectVisible: true));
            listPane.Add(_eventSearch);

            var filterRow = new VisualElement();
            filterRow.AddToClassList("wwevent-filter-row");
            var kindChoices = new List<string> { AllFilter, "Event", "Flag", "Stat", "Signal" };
            _kindFilter = new PopupField<string>(kindChoices, 0);
            _kindFilter.RegisterValueChangedCallback(_ => RefreshEventList(selectVisible: true));
            filterRow.Add(_kindFilter);

            _categoryFilter = new PopupField<string>(new List<string> { AllFilter }, 0);
            _categoryFilter.RegisterValueChangedCallback(_ => RefreshEventList(selectVisible: true));
            filterRow.Add(_categoryFilter);
            listPane.Add(filterRow);

            var cmds = new VisualElement();
            cmds.AddToClassList("wwevent-commands");
            cmds.Add(new Button(AddEventDefinition) { text = "+ 新增事件" });
            cmds.Add(new Button(DuplicateSelectedEvent) { text = "复制" });
            cmds.Add(new Button(RemoveSelectedEvent) { text = "删除" });
            listPane.Add(cmds);

            _eventList = new ListView
            {
                fixedItemHeight = 40,
                selectionType = SelectionType.Single,
                makeItem = MakeEventListItem,
                bindItem = BindEventListItem,
                itemsSource = _visibleEvents
            };
            _eventList.AddToClassList("wwevent-list");
            _eventList.selectionChanged += OnEventSelectionChanged;
            listPane.Add(_eventList);

            _eventCountLabel = new Label();
            _eventCountLabel.AddToClassList("wwevent-muted");
            listPane.Add(_eventCountLabel);

            var detailPane = new VisualElement();
            detailPane.AddToClassList("wwevent-detail-pane");
            _eventDetails = new ScrollView();
            _eventDetails.AddToClassList("wwevent-details");
            detailPane.Add(_eventDetails);

            split.Add(listPane);
            split.Add(detailPane);
            container.Add(split);

            RefreshCategoryChoices();
            RefreshEventList(selectVisible: true);
        }

        private VisualElement MakeEventListItem()
        {
            var row = new VisualElement();
            row.AddToClassList("wwevent-row");

            var badge = new Label { name = "kind-badge" };
            badge.AddToClassList("wwevent-badge");
            row.Add(badge);

            var textCol = new VisualElement();
            textCol.AddToClassList("wwevent-row-text");
            textCol.Add(new Label { name = "title" });
            var sub = new Label { name = "key" };
            sub.AddToClassList("wwevent-muted");
            textCol.Add(sub);
            row.Add(textCol);
            return row;
        }

        private void BindEventListItem(VisualElement element, int visibleIndex)
        {
            if (_catalog == null || visibleIndex < 0 || visibleIndex >= _visibleEvents.Count)
                return;

            int index = _visibleEvents[visibleIndex];
            if (index < 0 || index >= _catalog.Events.Count)
                return;

            var def = _catalog.Events[index];
            var badge = element.Q<Label>("kind-badge");
            badge.RemoveFromClassList("wwevent-badge-event");
            badge.RemoveFromClassList("wwevent-badge-flag");
            badge.RemoveFromClassList("wwevent-badge-stat");
            badge.RemoveFromClassList("wwevent-badge-signal");

            if (def != null)
            {
                badge.text = def.Kind.ToString().ToUpperInvariant();
                badge.AddToClassList($"wwevent-badge-{def.Kind.ToString().ToLowerInvariant()}");
                element.Q<Label>("title").text = string.IsNullOrWhiteSpace(def.DisplayName) ? "(未命名)" : def.DisplayName;
                element.Q<Label>("key").text = string.IsNullOrWhiteSpace(def.Key) ? "<未设置 Key>" : def.Key;
            }
        }

        private void RefreshCategoryChoices()
        {
            if (_categoryFilter == null)
                return;

            var categories = new List<string> { AllFilter };
            if (_catalog != null)
            {
                var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var def in _catalog.Events)
                {
                    if (def != null && !string.IsNullOrWhiteSpace(def.Category) && set.Add(def.Category.Trim()))
                        categories.Add(def.Category.Trim());
                }
            }

            _categoryFilter.choices = categories;
            if (!categories.Contains(_categoryFilter.value))
                _categoryFilter.SetValueWithoutNotify(AllFilter);
        }

        private void RefreshEventList(bool selectVisible)
        {
            _visibleEvents.Clear();
            if (_catalog != null)
            {
                string search = _eventSearch?.value?.Trim() ?? string.Empty;
                string kind = _kindFilter?.value ?? AllFilter;
                string category = _categoryFilter?.value ?? AllFilter;

                for (int i = 0; i < _catalog.Events.Count; i++)
                {
                    var def = _catalog.Events[i];
                    if (def == null)
                        continue;
                    if (kind != AllFilter && !string.Equals(def.Kind.ToString(), kind, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (category != AllFilter && !string.Equals(def.Category?.Trim(), category, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (!string.IsNullOrEmpty(search))
                    {
                        bool match = (def.Key?.IndexOf(search, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0 ||
                                     (def.DisplayName?.IndexOf(search, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0 ||
                                     (def.Category?.IndexOf(search, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0;
                        if (!match)
                            continue;
                    }
                    _visibleEvents.Add(i);
                }
            }

            _eventList?.Rebuild();
            if (_eventCountLabel != null)
                _eventCountLabel.text = _catalog == null ? "未选择事件库" : $"显示 {_visibleEvents.Count} / {_catalog.Events.Count} 项";

            if (_visibleEvents.Count == 0)
            {
                _selectedEventIndex = -1;
                BuildEventDetail();
                return;
            }

            int pos = _visibleEvents.IndexOf(_selectedEventIndex);
            if (pos < 0 && selectVisible)
            {
                pos = 0;
                _selectedEventIndex = _visibleEvents[0];
            }

            if (pos >= 0 && _eventList != null)
                _eventList.SetSelectionWithoutNotify(new[] { pos });
            BuildEventDetail();
        }

        private void OnEventSelectionChanged(IEnumerable<object> _)
        {
            if (_eventList == null)
                return;

            int pos = _eventList.selectedIndex;
            _selectedEventIndex = pos >= 0 && pos < _visibleEvents.Count ? _visibleEvents[pos] : -1;
            BuildEventDetail();
        }

        private void BuildEventDetail()
        {
            if (_eventDetails == null)
                return;

            _eventDetails.Clear();
            if (_catalog == null)
            {
                _eventDetails.Add(new HelpBox("请选择或新建一个 EventCatalog 资产开始管理跨插件事件、Flag、Stat 与 Signal。", HelpBoxMessageType.Info));
                return;
            }

            if (_data == null)
                _data = new SerializedObject(_catalog);
            _data.Update();

            var array = _data.FindProperty(EventsProp);
            if (array == null || _selectedEventIndex < 0 || _selectedEventIndex >= array.arraySize)
            {
                _eventDetails.Add(new HelpBox("从左侧列表选择一个事件条目查看或编辑详情。", HelpBoxMessageType.Info));
                return;
            }

            var elem = array.GetArrayElementAtIndex(_selectedEventIndex);
            var defCard = new VisualElement();
            defCard.AddToClassList("wwevent-section");
            defCard.Add(new Label("事件定义 (EventDefinition)") { style = { unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 6 } });

            string[] fields = { "_key", "_displayName", "_kind", "_category", "_description", "_payloadSchema", "_defaultTestPayload" };
            string[] labels = { "Key 标识", "显示名称", "类型 (Kind)", "分类", "说明", "Payload 结构说明", "测试触发默认 Payload" };
            for (int i = 0; i < fields.Length; i++)
            {
                var prop = elem.FindPropertyRelative(fields[i]);
                if (prop == null)
                    continue;
                var pf = new PropertyField(prop, labels[i]);
                pf.Bind(_data);
                pf.RegisterValueChangeCallback(_ =>
                {
                    _catalog.InvalidateLookup();
                    _eventList?.RefreshItems();
                    RefreshCategoryChoices();
                });
                defCard.Add(pf);
            }

            var keyStr = elem.FindPropertyRelative("_key")?.stringValue ?? string.Empty;
            var kindVal = (EventKind)(elem.FindPropertyRelative("_kind")?.enumValueIndex ?? 0);
            if (kindVal == EventKind.Event || kindVal == EventKind.Signal)
            {
                var testRow = new VisualElement();
                testRow.style.flexDirection = FlexDirection.Row;
                testRow.style.marginTop = 6;
                var testBtn = new Button(() =>
                {
                    string testPayload = elem.FindPropertyRelative("_defaultTestPayload")?.stringValue ?? string.Empty;
                    if (!EventMonitor.TryFireSignal(keyStr, testPayload, "WWEventStudio"))
                        EditorUtility.DisplayDialog("无法触发", "请先进入 Play Mode 并确保场景中已注册 IEventBus。", "确定");
                })
                { text = "Play Mode 立即触发此事件" };
                testBtn.SetEnabled(EditorApplication.isPlaying && !string.IsNullOrWhiteSpace(keyStr));
                testRow.Add(testBtn);
                defCard.Add(testRow);
            }

            _eventDetails.Add(defCard);

            // Inline Where-Used card
            var usageCard = new VisualElement();
            usageCard.AddToClassList("wwevent-section");
            var headerRow = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginBottom = 4 } };
            headerRow.Add(new Label($"跨插件引用 (Where-Used: {keyStr})") { style = { unityFontStyleAndWeight = FontStyle.Bold, flexGrow = 1 } });
            headerRow.Add(new Button(() =>
            {
                EventReferenceRegistry.Refresh();
                BuildEventDetail();
            })
            { text = "刷新" });
            usageCard.Add(headerRow);

            var usages = EventReferenceRegistry.GetUsagesForKey(keyStr);
            if (usages.Count == 0)
            {
                usageCard.Add(new Label("暂未在已扫描的 WWDialogue / WWChat / WWWeb / 桌宠配置资产中发现直接引用（纯 C# 代码订阅不计入资产扫描）。")
                {
                    style = { opacity = 0.72f, whiteSpace = WhiteSpace.Normal }
                });
            }
            else
            {
                for (int i = 0; i < usages.Count; i++)
                    usageCard.Add(BuildUsageRow(usages[i], showKey: false));
            }
            _eventDetails.Add(usageCard);
        }

        private void AddEventDefinition()
        {
            if (_catalog == null)
                return;

            _data ??= new SerializedObject(_catalog);
            _data.Update();
            var array = _data.FindProperty(EventsProp);
            int idx = array.arraySize;
            array.InsertArrayElementAtIndex(idx);
            var elem = array.GetArrayElementAtIndex(idx);
            elem.FindPropertyRelative("_key").stringValue = $"custom.event_{idx + 1}";
            elem.FindPropertyRelative("_displayName").stringValue = "新事件";
            elem.FindPropertyRelative("_category").stringValue = "自定义";
            elem.FindPropertyRelative("_kind").enumValueIndex = (int)EventKind.Event;
            elem.FindPropertyRelative("_description").stringValue = string.Empty;
            elem.FindPropertyRelative("_payloadSchema").stringValue = string.Empty;
            elem.FindPropertyRelative("_defaultTestPayload").stringValue = string.Empty;
            _data.ApplyModifiedProperties();
            _catalog.InvalidateLookup();
            _selectedEventIndex = idx;
            RefreshCategoryChoices();
            RefreshEventList(selectVisible: true);
        }

        private void DuplicateSelectedEvent()
        {
            if (_catalog == null || _selectedEventIndex < 0 || _selectedEventIndex >= _catalog.Events.Count)
                return;

            var src = _catalog.Events[_selectedEventIndex];
            if (src == null)
                return;

            _data ??= new SerializedObject(_catalog);
            _data.Update();
            var array = _data.FindProperty(EventsProp);
            int idx = array.arraySize;
            array.InsertArrayElementAtIndex(idx);
            var elem = array.GetArrayElementAtIndex(idx);
            elem.FindPropertyRelative("_key").stringValue = $"{src.Key}_copy";
            elem.FindPropertyRelative("_displayName").stringValue = $"{src.DisplayName} (副本)";
            elem.FindPropertyRelative("_category").stringValue = src.Category;
            elem.FindPropertyRelative("_kind").enumValueIndex = (int)src.Kind;
            elem.FindPropertyRelative("_description").stringValue = src.Description;
            elem.FindPropertyRelative("_payloadSchema").stringValue = src.PayloadSchema;
            elem.FindPropertyRelative("_defaultTestPayload").stringValue = src.DefaultTestPayload;
            _data.ApplyModifiedProperties();
            _catalog.InvalidateLookup();
            _selectedEventIndex = idx;
            RefreshEventList(selectVisible: true);
        }

        private void RemoveSelectedEvent()
        {
            if (_catalog == null || _selectedEventIndex < 0 || _selectedEventIndex >= _catalog.Events.Count)
                return;

            _data ??= new SerializedObject(_catalog);
            _data.Update();
            var array = _data.FindProperty(EventsProp);
            if (_selectedEventIndex < array.arraySize)
            {
                array.DeleteArrayElementAtIndex(_selectedEventIndex);
                _data.ApplyModifiedProperties();
                _catalog.InvalidateLookup();
                _selectedEventIndex = Math.Min(_selectedEventIndex, array.arraySize - 1);
                RefreshCategoryChoices();
                RefreshEventList(selectVisible: true);
            }
        }

        #endregion

        #region Tab 2: Cross-Reference, Reaction Rules & Validation

        private void BuildCrossReferenceTab(VisualElement container)
        {
            _crossRefScroll = new ScrollView();
            _crossRefScroll.AddToClassList("wwevent-details");
            container.Add(_crossRefScroll);
            RefreshCrossReferenceTab();
        }

        private void RefreshCrossReferenceTab()
        {
            if (_crossRefScroll == null)
                return;

            _crossRefScroll.Clear();
            if (_catalog == null)
            {
                _crossRefScroll.Add(new HelpBox("请先选择一个 EventCatalog 资产。", HelpBoxMessageType.Info));
                return;
            }

            _data ??= new SerializedObject(_catalog);
            _data.Update();

            // Section A: Reaction Rules
            var ruleSection = new VisualElement();
            ruleSection.AddToClassList("wwevent-section");
            var ruleHeader = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginBottom = 6 } };
            ruleHeader.Add(new Label("轻量事件联动转发规则 (Signal -> Signal)") { style = { unityFontStyleAndWeight = FontStyle.Bold, flexGrow = 1 } });
            ruleHeader.Add(new Button(AddReactionRule) { text = "+ 新增规则" });
            ruleSection.Add(ruleHeader);

            var rulesProp = _data.FindProperty(RulesProp);
            if (rulesProp == null || rulesProp.arraySize == 0)
            {
                ruleSection.Add(new Label("暂无联动规则。可在某事件发出后，自动转发或派生另一个信号（内置防循环 Depth 保护）。") { style = { opacity = 0.72f } });
            }
            else
            {
                for (int i = 0; i < rulesProp.arraySize; i++)
                {
                    int idx = i;
                    var ruleProp = rulesProp.GetArrayElementAtIndex(i);
                    var card = new VisualElement();
                    card.AddToClassList("wwevent-rule-card");

                    var rowTop = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
                    var enabledField = new PropertyField(ruleProp.FindPropertyRelative("_enabled"), "启用") { style = { width = 175 } };
                    enabledField.Bind(_data);
                    rowTop.Add(enabledField);
                    var idField = new PropertyField(ruleProp.FindPropertyRelative("_id"), "规则 ID") { style = { flexGrow = 1 } };
                    idField.Bind(_data);
                    rowTop.Add(idField);
                    rowTop.Add(new Button(() => RemoveReactionRule(idx)) { text = "删除" });
                    card.Add(rowTop);

                    var whenField = new PropertyField(ruleProp.FindPropertyRelative("_whenSignalKey"), "当收到 Signal");
                    whenField.Bind(_data);
                    card.Add(whenField);

                    var emitField = new PropertyField(ruleProp.FindPropertyRelative("_emitSignalKey"), "自动转发 Signal");
                    emitField.Bind(_data);
                    card.Add(emitField);

                    var rowBottom = new VisualElement { style = { flexDirection = FlexDirection.Row } };
                    var fwdField = new PropertyField(ruleProp.FindPropertyRelative("_forwardPayload"), "透传 Payload") { style = { width = 200 } };
                    fwdField.Bind(_data);
                    rowBottom.Add(fwdField);
                    var overrideField = new PropertyField(ruleProp.FindPropertyRelative("_overridePayload"), "覆盖 Payload") { style = { flexGrow = 1 } };
                    overrideField.Bind(_data);
                    rowBottom.Add(overrideField);
                    card.Add(rowBottom);

                    var noteField = new PropertyField(ruleProp.FindPropertyRelative("_note"), "备注");
                    noteField.Bind(_data);
                    card.Add(noteField);

                    ruleSection.Add(card);
                }
            }
            _crossRefScroll.Add(ruleSection);

            // Section B: Static Validation
            var valSection = new VisualElement();
            valSection.AddToClassList("wwevent-section");
            var valHeader = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginBottom = 6 } };
            valHeader.Add(new Label("静态完整性校验 (Validator)") { style = { unityFontStyleAndWeight = FontStyle.Bold, flexGrow = 1 } });
            valHeader.Add(new Button(RefreshExternalReferences) { text = "重新检查" });
            valSection.Add(valHeader);

            var issues = EventCatalogValidator.Validate(_catalog, EventReferenceRegistry.AllUsages);
            if (issues.Count == 0)
            {
                valSection.Add(new HelpBox("校验通过：无重复 Key、无死循环规则、无未登记引用。", HelpBoxMessageType.Info));
            }
            else
            {
                for (int i = 0; i < issues.Count; i++)
                {
                    var issue = issues[i];
                    var msgType = issue.Severity switch
                    {
                        MessageType.Error => HelpBoxMessageType.Error,
                        MessageType.Warning => HelpBoxMessageType.Warning,
                        _ => HelpBoxMessageType.Info
                    };
                    var box = new HelpBox(issue.Message, msgType);
                    valSection.Add(box);
                }
            }
            _crossRefScroll.Add(valSection);

            // Section C: Full Where-Used Matrix
            var usageSection = new VisualElement();
            usageSection.AddToClassList("wwevent-section");
            var usageBar = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginBottom = 6 } };
            usageBar.Add(new Label("全项目跨插件引用表 (Where-Used)") { style = { unityFontStyleAndWeight = FontStyle.Bold, flexGrow = 1 } });

            var searchField = new ToolbarSearchField { value = _usageSearch, style = { width = 200 } };
            searchField.RegisterValueChangedCallback(evt =>
            {
                _usageSearch = evt.newValue ?? string.Empty;
                RefreshCrossReferenceTab();
            });
            usageBar.Add(searchField);

            var dirChoices = new List<string> { AllFilter, "Emit", "Listen", "Condition" };
            var dirFilter = new PopupField<string>(dirChoices, Mathf.Max(0, dirChoices.IndexOf(_usageDirectionFilter))) { style = { width = 110 } };
            dirFilter.RegisterValueChangedCallback(evt =>
            {
                _usageDirectionFilter = evt.newValue;
                RefreshCrossReferenceTab();
            });
            usageBar.Add(dirFilter);
            usageSection.Add(usageBar);

            var all = EventReferenceRegistry.AllUsages;
            int shown = 0;
            for (int i = 0; i < all.Count; i++)
            {
                var u = all[i];
                if (_usageDirectionFilter != AllFilter && !string.Equals(u.Direction.ToString(), _usageDirectionFilter, StringComparison.Ordinal))
                    continue;
                if (!string.IsNullOrWhiteSpace(_usageSearch))
                {
                    string q = _usageSearch.Trim();
                    bool match = u.Key.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 u.SystemName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 u.AssetName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 u.Detail.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!match)
                        continue;
                }
                usageSection.Add(BuildUsageRow(u, showKey: true));
                shown++;
            }

            if (shown == 0)
                usageSection.Add(new Label("没有匹配的引用记录。").WithClass("wwevent-muted"));

            _crossRefScroll.Add(usageSection);
        }

        private void AddReactionRule()
        {
            if (_catalog == null)
                return;

            _data ??= new SerializedObject(_catalog);
            _data.Update();
            var rules = _data.FindProperty(RulesProp);
            int idx = rules.arraySize;
            rules.InsertArrayElementAtIndex(idx);
            var elem = rules.GetArrayElementAtIndex(idx);
            elem.FindPropertyRelative("_id").stringValue = $"rule_{idx + 1}";
            elem.FindPropertyRelative("_enabled").boolValue = true;
            elem.FindPropertyRelative("_whenSignalKey").stringValue = string.Empty;
            elem.FindPropertyRelative("_emitSignalKey").stringValue = string.Empty;
            elem.FindPropertyRelative("_forwardPayload").boolValue = true;
            elem.FindPropertyRelative("_overridePayload").stringValue = string.Empty;
            elem.FindPropertyRelative("_note").stringValue = string.Empty;
            _data.ApplyModifiedProperties();
            RefreshCrossReferenceTab();
        }

        private void RemoveReactionRule(int index)
        {
            if (_catalog == null)
                return;

            _data ??= new SerializedObject(_catalog);
            _data.Update();
            var rules = _data.FindProperty(RulesProp);
            if (index >= 0 && index < rules.arraySize)
            {
                rules.DeleteArrayElementAtIndex(index);
                _data.ApplyModifiedProperties();
                RefreshCrossReferenceTab();
            }
        }

        private static VisualElement BuildUsageRow(EventReferenceUsage usage, bool showKey)
        {
            var row = new VisualElement();
            row.AddToClassList("wwevent-usage-row");

            var badge = new Label(usage.Direction switch
            {
                EventReferenceDirection.Emit => "EMIT",
                EventReferenceDirection.Listen => "LISTEN",
                _ => "COND"
            });
            badge.AddToClassList("wwevent-badge");
            badge.AddToClassList(usage.Direction switch
            {
                EventReferenceDirection.Emit => "wwevent-badge-emit",
                EventReferenceDirection.Listen => "wwevent-badge-listen",
                _ => "wwevent-badge-cond"
            });
            row.Add(badge);

            string text = showKey
                ? $"[{usage.SystemName}] {usage.Key}  —  {usage.AssetName} ({usage.Detail})"
                : $"[{usage.SystemName}] {usage.AssetName} ({usage.Detail})";
            var label = new Label(text) { style = { flexGrow = 1, whiteSpace = WhiteSpace.Normal } };
            row.Add(label);

            if (usage.AssetObject != null)
            {
                row.Add(new Button(() =>
                {
                    EditorGUIUtility.PingObject(usage.AssetObject);
                    Selection.activeObject = usage.AssetObject;
                })
                { text = "定位" });
            }

            return row;
        }

        #endregion

        #region Tab 3: Live Play Mode Monitor

        private void BuildMonitorTab(VisualElement container)
        {
            var bar = new VisualElement();
            bar.AddToClassList("wwevent-monitor-bar");

            _liveStatusLabel = new Label();
            _liveStatusLabel.style.marginRight = 10;
            _liveStatusLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            bar.Add(_liveStatusLabel);

            var pauseBtn = new Button { text = _monitorPaused ? "继续记录" : "暂停记录" };
            pauseBtn.clicked += () =>
            {
                _monitorPaused = !_monitorPaused;
                pauseBtn.text = _monitorPaused ? "继续记录" : "暂停记录";
            };
            bar.Add(pauseBtn);

            bar.Add(new Button(() =>
            {
                EventMonitor.Clear();
                RefreshMonitorLogs();
            })
            { text = "清空日志" });

            var search = new ToolbarSearchField { value = _monitorSearch, style = { flexGrow = 1, marginLeft = 8 } };
            search.RegisterValueChangedCallback(evt =>
            {
                _monitorSearch = evt.newValue ?? string.Empty;
                RefreshMonitorLogs();
            });
            bar.Add(search);
            container.Add(bar);

            // Manual Fire Simulator bar
            var simBar = new VisualElement();
            simBar.AddToClassList("wwevent-monitor-bar");
            simBar.Add(new Label("模拟触发:") { style = { marginRight = 6 } });

            var presets = BuildTriggerableSignalChoices();
            if (string.IsNullOrEmpty(_fireKey) && presets.Count > 0)
                _fireKey = presets[0];

            var presetPopup = new PopupField<string>(presets.Count > 0 ? presets : new List<string> { "(无预设)" }, 0)
            {
                style = { width = 220, marginRight = 6 }
            };
            var keyField = new TextField { value = _fireKey, style = { width = 210, marginRight = 6 } };
            var payloadField = new TextField { value = _firePayload, style = { flexGrow = 1, marginRight = 6 } };

            presetPopup.RegisterValueChangedCallback(evt =>
            {
                if (presets.Count == 0)
                    return;
                _fireKey = evt.newValue;
                keyField.SetValueWithoutNotify(_fireKey);
                if (_catalog != null && _catalog.TryGetEvent(_fireKey, out var def) && !string.IsNullOrEmpty(def.DefaultTestPayload))
                {
                    _firePayload = def.DefaultTestPayload;
                    payloadField.SetValueWithoutNotify(_firePayload);
                }
            });
            keyField.RegisterValueChangedCallback(evt => _fireKey = evt.newValue ?? string.Empty);
            payloadField.RegisterValueChangedCallback(evt => _firePayload = evt.newValue ?? string.Empty);

            simBar.Add(presetPopup);
            simBar.Add(keyField);
            simBar.Add(new Label("Payload:") { style = { marginRight = 4 } });
            simBar.Add(payloadField);
            simBar.Add(new Button(() =>
            {
                if (!EditorApplication.isPlaying)
                {
                    EditorUtility.DisplayDialog("未在 Play Mode", "模拟触发仅在 Play Mode 下生效。", "确定");
                    return;
                }
                if (!EventMonitor.TryFireSignal(_fireKey, _firePayload, "WWEventStudio"))
                    EditorUtility.DisplayDialog("触发失败", "未找到活跃的 IEventBus 实例，请确认场景中的 LifetimeScope 已运行。", "确定");
            })
            { text = "立即触发 (Fire)" });
            container.Add(simBar);

            _monitorScroll = new ScrollView();
            _monitorScroll.style.flexGrow = 1;
            container.Add(_monitorScroll);

            RefreshMonitorView();
        }

        private List<string> BuildTriggerableSignalChoices()
        {
            var list = new List<string>();
            if (_catalog == null)
                return list;

            foreach (var def in _catalog.Events)
            {
                if (def != null &&
                    (def.Kind == EventKind.Event || def.Kind == EventKind.Signal) &&
                    !string.IsNullOrWhiteSpace(def.Key))
                {
                    list.Add(def.Key.Trim());
                }
            }
            return list;
        }

        private void RefreshMonitorView()
        {
            RefreshMonitorHeader();
            RefreshMonitorLogs();
        }

        private void RefreshMonitorHeader()
        {
            if (_liveStatusLabel == null)
                return;

            int busCount = EventMonitor.LiveBuses.Count;
            _liveStatusLabel.text = EditorApplication.isPlaying
                ? $"Play Mode 活跃总线: {busCount} | 已记录: {EventMonitor.Records.Count}/{EventMonitor.Capacity}"
                : $"非运行态 (仅显示最近缓存: {EventMonitor.Records.Count} 条)";
        }

        private void RefreshMonitorLogs()
        {
            RefreshMonitorHeader();
            if (_monitorScroll == null)
                return;

            _monitorScroll.Clear();
            var records = EventMonitor.Records;
            for (int i = records.Count - 1; i >= 0; i--)
            {
                var r = records[i];
                if (!string.IsNullOrWhiteSpace(_monitorSearch))
                {
                    string q = _monitorSearch.Trim();
                    bool match = r.Key.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 r.Source.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 r.Payload.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 r.EventTypeName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!match)
                        continue;
                }

                var row = new VisualElement();
                row.AddToClassList("wwevent-log-row");

                var seq = new Label($"#{r.SequenceId}  {r.Timestamp}") { style = { width = 125, opacity = 0.72f, fontSize = 11 } };
                row.Add(seq);

                var badge = new Label(r.IsSignal ? "SIGNAL" : "STRUCT");
                badge.AddToClassList("wwevent-badge");
                badge.AddToClassList(r.IsSignal ? "wwevent-badge-signal" : "wwevent-badge-event");
                row.Add(badge);

                string hopSuffix = r.HopDepth > 0 ? $" [hop={r.HopDepth}]" : string.Empty;
                string payloadSuffix = string.IsNullOrEmpty(r.Payload) ? string.Empty : $"  |  {r.Payload}";
                row.Add(new Label($"{r.Key}{hopSuffix}  ← {r.Source}{payloadSuffix}") { style = { flexGrow = 1 } });

                _monitorScroll.Add(row);
            }
        }

        #endregion
    }

    internal static class VisualElementClassExtensions
    {
        public static T WithClass<T>(this T element, string className) where T : VisualElement
        {
            element.AddToClassList(className);
            return element;
        }
    }
}
