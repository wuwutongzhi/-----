using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace WWSave.Editor
{
    public sealed class SaveWorkbench : EditorWindow
    {
        private enum Source { Disk, Live, Settings, History, IDs }

        private sealed class SettingsRow
        {
            public readonly string Title;
            public readonly bool IsBackup;
            public SettingsSnapshot Snapshot;

            public SettingsRow(string title, bool isBackup)
            {
                Title = title;
                IsBackup = isBackup;
            }
        }

        [SerializeField] private Source _source;
        [SerializeField] private string _customDirectory;
        [SerializeField] private string _selectedSlot;
        [SerializeField] private bool _backup;
        [SerializeField] private bool _autoRefresh = true;

        private readonly List<SaveSlot> _slots = new();
        private readonly Dictionary<string, SaveSlotFileInfo> _slotFileInfos = new(StringComparer.Ordinal);
        private readonly List<SettingsRow> _settingsRows = new()
        {
            new SettingsRow("主文件   settings.json", false),
            new SettingsRow("备份文件   settings.json.bak", true)
        };
        private readonly List<SaveOperationRecord> _historyRecords = new();

        private IReadOnlyList<SaveSystem> _live = Array.Empty<SaveSystem>();
        private SaveSystem _observedSystem;
        private int _liveIndex;
        private int _settingsIndex;
        private int _request;
        private bool _refreshQueued;

        private ToolbarMenu _mode;
        private ToolbarMenu _location;
        private ToolbarToggle _backupControl;
        private ToolbarToggle _autoRefreshControl;
        private ToolbarButton _copy;
        private ToolbarSearchField _searchField;

        private VisualElement _actionBar;
        private Button _diskLoadBtn;
        private Button _diskSaveBtn;
        private Button _diskDeleteBtn;
        private Button _diskClearAllBtn;
        private Button _liveAutoSaveBtn;
        private Button _liveNewGameBtn;
        private Button _settingsResetBtn;
        private Button _historyClearBtn;

        private Label _summary;
        private HelpBox _notice;
        private Label _listTitle;
        private Label _dataTitle;
        private ListView _list;
        private TreeView _tree;
        private ListView _historyList;
        private Label _selectedValue;
        private VisualElement _body;
        private VisualElement _dataContent;
        private VisualElement _idResults;

        private string _json;
        private IReadOnlyList<string> _registrations;
        private string _searchQuery = string.Empty;
        private int _nodeId;

        private string DirectoryPath => string.IsNullOrEmpty(_customDirectory) ? SavePaths.DefaultDirectory : _customDirectory;

        [MenuItem("WW/Save/存档工作台", false, 120)]
        private static void Open() => OpenWindow();

        public static void OpenDisk()
        {
            var window = OpenWindow();
            if (window._mode != null)
                window.ChangeSource(Source.Disk);
            else
                window._source = Source.Disk;
        }

        public static void OpenLive()
        {
            var window = OpenWindow();
            if (window._mode != null)
                window.ChangeSource(Source.Live);
            else
                window._source = Source.Live;
        }

        public static void OpenHistory()
        {
            var window = OpenWindow();
            if (window._mode != null)
                window.ChangeSource(Source.History);
            else
                window._source = Source.History;
        }

        internal static void OpenIdChecks()
        {
            var window = OpenWindow();
            if (window._mode != null)
                window.ChangeSource(Source.IDs);
            else
                window._source = Source.IDs;
        }

        private static SaveWorkbench OpenWindow()
        {
            var window = GetWindow<SaveWorkbench>();
            window.titleContent = new GUIContent("WWSave 工作台");
            window.minSize = new Vector2(620, 380);
            window.Show();
            window.Focus();
            return window;
        }

        private void OnEnable()
        {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            SaveSystem.SystemRegistered += OnSystemRegistered;
        }

        private void OnDisable()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            SaveSystem.SystemRegistered -= OnSystemRegistered;
            DetachObservedSystem();
        }

        private void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (!_autoRefresh)
                return;

            if (state == PlayModeStateChange.EnteredPlayMode ||
                state == PlayModeStateChange.EnteredEditMode ||
                state == PlayModeStateChange.ExitingPlayMode)
            {
                if (state == PlayModeStateChange.ExitingPlayMode)
                    DetachObservedSystem();
                ScheduleAutoRefresh();
            }
        }

        private void OnSystemRegistered(SaveSystem system)
        {
            if (!_autoRefresh)
                return;
            ScheduleAutoRefresh();
        }

        private void OnSystemOperationCompleted(SaveOperationRecord _)
        {
            if (!_autoRefresh)
                return;
            ScheduleAutoRefresh();
        }

        private void ScheduleAutoRefresh()
        {
            if (_refreshQueued || !this)
                return;

            _refreshQueued = true;
            EditorApplication.delayCall += () =>
            {
                _refreshQueued = false;
                if (this && _list != null)
                    _ = Refresh();
            };
        }

        private void AttachObservedSystem(SaveSystem system)
        {
            if (ReferenceEquals(_observedSystem, system))
                return;

            DetachObservedSystem();
            _observedSystem = system;
            if (_observedSystem != null)
                _observedSystem.OperationCompleted += OnSystemOperationCompleted;
        }

        private void DetachObservedSystem()
        {
            if (_observedSystem != null)
            {
                _observedSystem.OperationCompleted -= OnSystemOperationCompleted;
                _observedSystem = null;
            }
        }

        public void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear();

            var mode = new ToolbarMenu();
            mode.menu.AppendAction("磁盘存档", _ => ChangeSource(Source.Disk), _ => Status(Source.Disk));
            mode.menu.AppendAction("运行数据", _ => ChangeSource(Source.Live), _ => Status(Source.Live));
            mode.menu.AppendAction("全局设置", _ => ChangeSource(Source.Settings), _ => Status(Source.Settings));
            mode.menu.AppendAction("操作流水", _ => ChangeSource(Source.History), _ => Status(Source.History));
            mode.menu.AppendAction("持久 ID", _ => ChangeSource(Source.IDs), _ => Status(Source.IDs));
            _mode = mode;

            _location = new ToolbarMenu();
            _backupControl = new ToolbarToggle { text = "查看备份", value = _backup };
            _backupControl.RegisterValueChangedCallback(change =>
            {
                _backup = change.newValue;
                _ = RefreshSelection();
            });

            _autoRefreshControl = new ToolbarToggle { text = "自动刷新", value = _autoRefresh };
            _autoRefreshControl.RegisterValueChangedCallback(change =>
            {
                _autoRefresh = change.newValue;
                if (_autoRefresh)
                    ScheduleAutoRefresh();
            });

            var spread = new VisualElement();
            spread.style.flexGrow = 1;

            var bar = new Toolbar();
            bar.Add(mode);
            bar.Add(_location);
            bar.Add(_backupControl);
            bar.Add(_autoRefreshControl);
            bar.Add(spread);
            bar.Add(new ToolbarButton(() => _ = Refresh()) { text = "刷新" });
            _copy = new ToolbarButton(CopyJson) { text = "复制 JSON" };
            bar.Add(_copy);
            root.Add(bar);

            BuildActionBar(root);

            _summary = new Label { style = { whiteSpace = WhiteSpace.Normal } };
            _summary.style.marginLeft = 8;
            _summary.style.marginRight = 8;
            _summary.style.marginTop = 6;
            _summary.style.marginBottom = 4;
            root.Add(_summary);

            _notice = new HelpBox("", HelpBoxMessageType.Info);
            _notice.style.display = DisplayStyle.None;
            _notice.style.marginLeft = 6;
            _notice.style.marginRight = 6;
            _notice.style.marginBottom = 4;
            root.Add(_notice);

            _list = new ListView
            {
                selectionType = SelectionType.Single,
                virtualizationMethod = CollectionVirtualizationMethod.DynamicHeight
            };
            _list.style.flexGrow = 1;
            _list.makeItem = MakeListRow;
            _list.bindItem = BindListRow;
            _list.selectedIndicesChanged += OnLeftListSelected;

            _tree = new TreeView { selectionType = SelectionType.Single, fixedItemHeight = 21 };
            _tree.style.flexGrow = 1;
            _tree.makeItem = () => new Label
            {
                style =
                {
                    unityTextAlign = TextAnchor.MiddleLeft,
                    whiteSpace = WhiteSpace.NoWrap,
                    overflow = Overflow.Hidden,
                    textOverflow = TextOverflow.Ellipsis
                }
            };
            _tree.bindItem = (item, index) =>
            {
                var label = (Label)item;
                label.text = _tree.GetItemDataForIndex<string>(index);
                label.tooltip = label.text;
            };

            _historyList = new ListView
            {
                selectionType = SelectionType.Single,
                fixedItemHeight = 36
            };
            _historyList.style.flexGrow = 1;
            _historyList.makeItem = MakeHistoryRow;
            _historyList.bindItem = BindHistoryRow;
            _historyList.selectedIndicesChanged += indices =>
            {
                int index = indices.DefaultIfEmpty(-1).First();
                if (index < 0 || index >= _historyRecords.Count)
                {
                    _selectedValue.style.display = DisplayStyle.None;
                    _selectedValue.text = "";
                    return;
                }
                var rec = _historyRecords[index];
                _selectedValue.style.display = DisplayStyle.Flex;
                _selectedValue.text =
                    $"时间：{rec.TimestampUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss.fff}\n" +
                    $"操作：{rec.Operation}   |   槽位：{rec.SlotId ?? "—"}   |   耗时：{rec.DurationMs:F2} ms\n" +
                    $"状态：{(rec.Success ? "成功" : $"失败 ({rec.Error})")}" +
                    (string.IsNullOrEmpty(rec.Message) ? "" : $"\n详情：{rec.Message}");
            };

            _selectedValue = new Label { style = { whiteSpace = WhiteSpace.Normal, display = DisplayStyle.None } };
            _selectedValue.style.marginLeft = 8;
            _selectedValue.style.marginRight = 8;
            _selectedValue.style.marginTop = 4;
            _selectedValue.style.marginBottom = 6;
            _selectedValue.style.paddingTop = 4;
            _selectedValue.style.borderTopWidth = 1;
            _selectedValue.style.borderTopColor = new Color(0.3f, 0.3f, 0.3f, 0.4f);

            _tree.selectedIndicesChanged += indices =>
            {
                int index = indices.DefaultIfEmpty(-1).First();
                _selectedValue.style.display = index < 0 ? DisplayStyle.None : DisplayStyle.Flex;
                _selectedValue.text = index < 0 ? "" : _tree.GetItemDataForIndex<string>(index);
            };

            _searchField = new ToolbarSearchField();
            _searchField.style.width = StyleKeyword.Auto;
            _searchField.style.flexGrow = 0;
            _searchField.style.flexShrink = 0;
            _searchField.style.height = 20;
            _searchField.style.marginLeft = 8;
            _searchField.style.marginRight = 8;
            _searchField.style.marginBottom = 4;
            _searchField.RegisterValueChangedCallback(evt =>
            {
                _searchQuery = evt.newValue ?? string.Empty;
                RebuildJsonTree();
            });

            var split = new TwoPaneSplitView(0, 250, TwoPaneSplitViewOrientation.Horizontal)
            {
                viewDataKey = "WWSaveSplit"
            };
            split.style.flexGrow = 1;

            _listTitle = new Label();
            split.Add(MakePane(_listTitle, _list));

            _dataTitle = new Label("存档数据");
            _dataContent = new VisualElement { style = { flexGrow = 1 } };
            _dataContent.Add(_searchField);
            _dataContent.Add(_tree);
            _dataContent.Add(_historyList);
            var dataPane = MakePane(_dataTitle, _dataContent);
            dataPane.Add(_selectedValue);
            split.Add(dataPane);

            _body = split;
            root.Add(split);

            _idResults = new ScrollView();
            _idResults.style.flexGrow = 1;
            root.Add(_idResults);

            mode.text = ModeText();
            _ = Refresh();
        }

        private void BuildActionBar(VisualElement root)
        {
            _actionBar = new VisualElement();
            _actionBar.style.flexDirection = FlexDirection.Row;
            _actionBar.style.flexWrap = Wrap.Wrap;
            _actionBar.style.alignItems = Align.Center;
            _actionBar.style.paddingLeft = 8;
            _actionBar.style.paddingRight = 8;
            _actionBar.style.paddingTop = 4;
            _actionBar.style.paddingBottom = 4;
            _actionBar.style.borderBottomWidth = 1;
            _actionBar.style.borderBottomColor = new Color(0.2f, 0.2f, 0.2f, 0.45f);

            _diskLoadBtn = MakeActionButton("运行中读取此槽", () => _ = LoadSelectedDiskSlotInPlayMode());
            _diskSaveBtn = MakeActionButton("保存当前到此槽", () => _ = SaveCurrentToSelectedDiskSlot());
            _diskDeleteBtn = MakeActionButton("删除选中槽", () => _ = DeleteSelectedDiskSlot());
            _diskClearAllBtn = MakeActionButton("清空全部槽位", () => _ = ClearAllDiskSlots());

            _liveAutoSaveBtn = MakeActionButton("触发自动存档", () => _ = TriggerLiveAutoSave());
            _liveNewGameBtn = MakeActionButton("开新档 (New Game)", () => _ = TriggerLiveNewGame());

            _settingsResetBtn = MakeActionButton("重置设置 (删除 settings.json)", () => _ = ResetSettingsFiles());
            _historyClearBtn = MakeActionButton("清空操作流水", ClearSelectedHistory);

            _actionBar.Add(_diskLoadBtn);
            _actionBar.Add(_diskSaveBtn);
            _actionBar.Add(_diskDeleteBtn);
            _actionBar.Add(_diskClearAllBtn);
            _actionBar.Add(_liveAutoSaveBtn);
            _actionBar.Add(_liveNewGameBtn);
            _actionBar.Add(_settingsResetBtn);
            _actionBar.Add(_historyClearBtn);

            root.Add(_actionBar);
        }

        private static Button MakeActionButton(string text, Action onClick)
        {
            var button = new Button(onClick) { text = text };
            button.style.height = 22;
            button.style.marginRight = 4;
            button.style.paddingLeft = 8;
            button.style.paddingRight = 8;
            return button;
        }

        private static VisualElement MakeListRow()
        {
            var container = new VisualElement();
            container.style.paddingLeft = 6;
            container.style.paddingRight = 6;
            container.style.paddingTop = 3;
            container.style.paddingBottom = 3;

            var top = new VisualElement { name = "top-row" };
            top.style.flexDirection = FlexDirection.Row;
            top.style.alignItems = Align.Center;

            var badge = new Label { name = "badge" };
            badge.style.unityFontStyleAndWeight = FontStyle.Bold;
            badge.style.fontSize = 10;
            badge.style.paddingLeft = 4;
            badge.style.paddingRight = 4;
            badge.style.paddingTop = 1;
            badge.style.paddingBottom = 1;
            badge.style.marginRight = 6;
            badge.style.borderTopLeftRadius = 3;
            badge.style.borderTopRightRadius = 3;
            badge.style.borderBottomLeftRadius = 3;
            badge.style.borderBottomRightRadius = 3;

            var title = new Label { name = "title" };
            title.style.flexGrow = 1;
            title.style.overflow = Overflow.Hidden;
            title.style.textOverflow = TextOverflow.Ellipsis;
            title.style.whiteSpace = WhiteSpace.NoWrap;

            top.Add(badge);
            top.Add(title);

            var sub = new Label { name = "subtitle" };
            sub.style.fontSize = 10;
            sub.style.opacity = 0.72f;
            sub.style.overflow = Overflow.Hidden;
            sub.style.textOverflow = TextOverflow.Ellipsis;
            sub.style.whiteSpace = WhiteSpace.NoWrap;
            sub.style.marginTop = 1;

            container.Add(top);
            container.Add(sub);
            return container;
        }

        private void BindListRow(VisualElement element, int index)
        {
            var badge = element.Q<Label>("badge");
            var title = element.Q<Label>("title");
            var sub = element.Q<Label>("subtitle");

            if (_source == Source.Disk)
            {
                if (index < 0 || index >= _slots.Count) return;
                var slot = _slots[index];
                if (slot.Error != SaveError.None)
                    SetBadge(badge, "异常", new Color(0.75f, 0.22f, 0.22f, 0.9f), Color.white);
                else if (slot.FromBackup)
                    SetBadge(badge, "备份", new Color(0.80f, 0.55f, 0.12f, 0.9f), Color.white);
                else if (slot.IsAutomatic)
                    SetBadge(badge, "自动", new Color(0.18f, 0.48f, 0.72f, 0.9f), Color.white);
                else
                    SetBadge(badge, "手动", new Color(0.24f, 0.58f, 0.36f, 0.9f), Color.white);

                title.text = string.IsNullOrEmpty(slot.DisplayName) ? slot.Id : slot.DisplayName;
                element.tooltip = slot.Id;

                var timeText = slot.Error == SaveError.None
                    ? slot.SavedAtUtc.ToLocalTime().ToString("MM-dd HH:mm:ss")
                    : $"错误: {slot.Error}";
                string sizeText = "";
                if (_slotFileInfos.TryGetValue(slot.Id, out var info))
                {
                    long bytes = slot.FromBackup ? info.BackupBytes : info.MainBytes;
                    sizeText = $" · {FormatBytes(bytes)}" + (info.BackupExists ? " · 含备份" : "");
                }
                sub.text = timeText + sizeText;
                sub.style.display = DisplayStyle.Flex;
            }
            else if (_source == Source.Settings)
            {
                if (index < 0 || index >= _settingsRows.Count) return;
                var row = _settingsRows[index];
                var snap = row.Snapshot;
                if (snap == null)
                {
                    SetBadge(badge, "未知", new Color(0.4f, 0.4f, 0.4f, 0.8f), Color.white);
                    sub.text = "尚未读取";
                }
                else
                {
                    bool exists = row.IsBackup ? snap.BackupExists : snap.MainExists;
                    long bytes = row.IsBackup ? snap.BackupBytes : snap.MainBytes;
                    if (!exists)
                        SetBadge(badge, "缺失", new Color(0.45f, 0.45f, 0.45f, 0.85f), Color.white);
                    else if (snap.Success)
                        SetBadge(badge, "正常", new Color(0.24f, 0.58f, 0.36f, 0.9f), Color.white);
                    else
                        SetBadge(badge, "异常", new Color(0.75f, 0.22f, 0.22f, 0.9f), Color.white);
                    sub.text = exists ? $"{FormatBytes(bytes)} · {(snap.Success ? "校验通过" : snap.Error.ToString())}" : "文件不存在";
                }
                title.text = row.Title;
                element.tooltip = Path.Combine(DirectoryPath, row.IsBackup ? "settings.json.bak" : "settings.json");
                sub.style.display = DisplayStyle.Flex;
            }
            else
            {
                if (index < 0 || index >= _live.Count) return;
                var sys = _live[index];
                if (sys.RestoreRequired)
                    SetBadge(badge, "熔断", new Color(0.75f, 0.22f, 0.22f, 0.9f), Color.white);
                else if (sys.PendingOperations > 0)
                    SetBadge(badge, "忙碌", new Color(0.80f, 0.55f, 0.12f, 0.9f), Color.white);
                else
                    SetBadge(badge, "活跃", new Color(0.24f, 0.58f, 0.36f, 0.9f), Color.white);

                title.text = sys.ActiveSlotId ?? $"会话 {index + 1} (未关联槽位)";
                element.tooltip = $"{sys.DirectoryPath}\nCampaign: {sys.CampaignId}";
                sub.text = $"队列 {sys.PendingOperations} · 历史 {sys.OperationHistory.Count} 条 · 参与者 {sys.Participants.Count}";
                sub.style.display = DisplayStyle.Flex;
            }
        }

        private static VisualElement MakeHistoryRow()
        {
            var container = new VisualElement();
            container.style.paddingLeft = 6;
            container.style.paddingRight = 6;
            container.style.paddingTop = 3;
            container.style.paddingBottom = 3;

            var top = new VisualElement();
            top.style.flexDirection = FlexDirection.Row;
            top.style.alignItems = Align.Center;

            var status = new Label { name = "status" };
            status.style.unityFontStyleAndWeight = FontStyle.Bold;
            status.style.fontSize = 10;
            status.style.paddingLeft = 4;
            status.style.paddingRight = 4;
            status.style.paddingTop = 1;
            status.style.paddingBottom = 1;
            status.style.marginRight = 6;
            status.style.borderTopLeftRadius = 3;
            status.style.borderTopRightRadius = 3;
            status.style.borderBottomLeftRadius = 3;
            status.style.borderBottomRightRadius = 3;

            var main = new Label { name = "main" };
            main.style.flexGrow = 1;
            main.style.overflow = Overflow.Hidden;
            main.style.textOverflow = TextOverflow.Ellipsis;
            main.style.whiteSpace = WhiteSpace.NoWrap;

            var duration = new Label { name = "duration" };
            duration.style.fontSize = 10;
            duration.style.opacity = 0.75f;
            duration.style.marginLeft = 8;

            top.Add(status);
            top.Add(main);
            top.Add(duration);

            var sub = new Label { name = "sub" };
            sub.style.fontSize = 10;
            sub.style.opacity = 0.72f;
            sub.style.overflow = Overflow.Hidden;
            sub.style.textOverflow = TextOverflow.Ellipsis;
            sub.style.whiteSpace = WhiteSpace.NoWrap;

            container.Add(top);
            container.Add(sub);
            return container;
        }

        private void BindHistoryRow(VisualElement element, int index)
        {
            if (index < 0 || index >= _historyRecords.Count) return;
            var rec = _historyRecords[index];
            var status = element.Q<Label>("status");
            var main = element.Q<Label>("main");
            var duration = element.Q<Label>("duration");
            var sub = element.Q<Label>("sub");

            if (rec.Success)
                SetBadge(status, "成功", new Color(0.24f, 0.58f, 0.36f, 0.9f), Color.white);
            else if (rec.Error == SaveError.SessionExpired)
                SetBadge(status, "过期", new Color(0.80f, 0.55f, 0.12f, 0.9f), Color.white);
            else
                SetBadge(status, rec.Error.ToString(), new Color(0.75f, 0.22f, 0.22f, 0.9f), Color.white);

            var time = rec.TimestampUtc.ToLocalTime().ToString("HH:mm:ss.fff");
            main.text = $"[{time}]  {rec.Operation}" + (string.IsNullOrEmpty(rec.SlotId) ? "" : $"   →   {rec.SlotId}");
            duration.text = $"{rec.DurationMs:F1} ms";
            sub.text = string.IsNullOrEmpty(rec.Message) ? "无附加消息" : rec.Message;
            element.tooltip = main.text + (string.IsNullOrEmpty(rec.Message) ? "" : "\n" + rec.Message);
        }

        private static void SetBadge(Label label, string text, Color bg, Color fg)
        {
            label.text = text;
            label.style.backgroundColor = bg;
            label.style.color = fg;
        }

        private void OnLeftListSelected(IEnumerable<int> indices)
        {
            int index = indices.DefaultIfEmpty(-1).First();
            if (index < 0)
                return;

            if (_source == Source.Disk)
            {
                if (index < _slots.Count)
                    _selectedSlot = _slots[index].Id;
            }
            else if (_source == Source.Settings)
            {
                _settingsIndex = Mathf.Clamp(index, 0, _settingsRows.Count - 1);
            }
            else if (_source == Source.Live || _source == Source.History)
            {
                _liveIndex = index;
            }

            _ = RefreshSelection();
        }

        private static VisualElement MakePane(Label title, VisualElement content)
        {
            var pane = new VisualElement();
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.marginLeft = 8;
            title.style.marginTop = 6;
            title.style.marginBottom = 4;
            pane.Add(title);
            pane.Add(content);
            return pane;
        }

        private DropdownMenuAction.Status Status(Source source) => source == _source
            ? DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal;

        private void ChangeSource(Source source)
        {
            _source = source;
            _mode.text = ModeText();
            _ = Refresh();
        }

        private string ModeText() => _source switch
        {
            Source.Live => "运行数据",
            Source.Settings => "全局设置",
            Source.History => "操作流水",
            Source.IDs => "持久 ID",
            _ => "磁盘存档"
        };

        private async Task Refresh()
        {
            int request = ++_request;
            if (_list == null)
                return;

            bool isDisk = _source == Source.Disk;
            bool isSettings = _source == Source.Settings;
            bool isLive = _source == Source.Live;
            bool isHistory = _source == Source.History;
            bool isIds = _source == Source.IDs;

            _location.style.display = isDisk || isSettings ? DisplayStyle.Flex : DisplayStyle.None;
            _backupControl.style.display = isDisk ? DisplayStyle.Flex : DisplayStyle.None;
            _autoRefreshControl.style.display = isLive || isHistory || isDisk ? DisplayStyle.Flex : DisplayStyle.None;
            _actionBar.style.display = isIds ? DisplayStyle.None : DisplayStyle.Flex;

            _diskLoadBtn.style.display = isDisk ? DisplayStyle.Flex : DisplayStyle.None;
            _diskSaveBtn.style.display = isDisk ? DisplayStyle.Flex : DisplayStyle.None;
            _diskDeleteBtn.style.display = isDisk ? DisplayStyle.Flex : DisplayStyle.None;
            _diskClearAllBtn.style.display = isDisk ? DisplayStyle.Flex : DisplayStyle.None;
            _liveAutoSaveBtn.style.display = isLive ? DisplayStyle.Flex : DisplayStyle.None;
            _liveNewGameBtn.style.display = isLive ? DisplayStyle.Flex : DisplayStyle.None;
            _settingsResetBtn.style.display = isSettings ? DisplayStyle.Flex : DisplayStyle.None;
            _historyClearBtn.style.display = isHistory ? DisplayStyle.Flex : DisplayStyle.None;

            _body.style.display = isIds ? DisplayStyle.None : DisplayStyle.Flex;
            _idResults.style.display = isIds ? DisplayStyle.Flex : DisplayStyle.None;
            _tree.style.display = isHistory ? DisplayStyle.None : DisplayStyle.Flex;
            _searchField.style.display = isHistory ? DisplayStyle.None : DisplayStyle.Flex;
            _historyList.style.display = isHistory ? DisplayStyle.Flex : DisplayStyle.None;

            _listTitle.text = isLive || isHistory ? "运行会话" : isSettings ? "设置文件" : "存档槽位";
            _dataTitle.text = isHistory ? "操作流水 (最新在前)" : isSettings ? "设置内容 (settings.json)" : "存档数据";

            _list.SetSelectionWithoutNotify(Array.Empty<int>());
            ClearDetails();
            _summary.text = "";

            if (isIds)
            {
                DetachObservedSystem();
                RefreshIds();
                return;
            }

            try
            {
                _live = EditorApplication.isPlaying ? SaveSystem.GetLiveSystems() : Array.Empty<SaveSystem>();
                if (_live.Count > 0)
                {
                    _liveIndex = Mathf.Clamp(_liveIndex, 0, _live.Count - 1);
                    AttachObservedSystem(_live[_liveIndex]);
                }
                else
                {
                    DetachObservedSystem();
                }

                if (isLive || isHistory)
                {
                    _list.itemsSource = Enumerable.Range(0, _live.Count).ToList();
                    _list.Rebuild();
                    UpdateActionButtonStates();
                    if (_live.Count == 0)
                    {
                        _body.style.display = DisplayStyle.None;
                        _summary.text = "进入 Play Mode 并创建 SaveSystem 后，将自动显示实时会话与操作流水。";
                        return;
                    }
                    _list.SetSelectionWithoutNotify(new[] { _liveIndex });
                    await RefreshSelection();
                    return;
                }

                RefreshLocationMenu();
                string directory = DirectoryPath;
                _summary.text = directory;

                if (isSettings)
                {
                    var archive = new SaveArchive(directory);
                    var mainSnap = await archive.InspectSettingsAsync(false);
                    var bakSnap = await archive.InspectSettingsAsync(true);
                    if (!IsCurrent(request))
                        return;

                    _settingsRows[0].Snapshot = mainSnap;
                    _settingsRows[1].Snapshot = bakSnap;
                    _list.itemsSource = _settingsRows;
                    _list.Rebuild();
                    _settingsIndex = Mathf.Clamp(_settingsIndex, 0, _settingsRows.Count - 1);
                    _list.SetSelectionWithoutNotify(new[] { _settingsIndex });
                    UpdateActionButtonStates();
                    await RefreshSelection();
                    return;
                }

                // Disk mode
                _slots.Clear();
                _slotFileInfos.Clear();
                _list.itemsSource = _slots;
                _list.Rebuild();

                var diskArchive = new SaveArchive(directory);
                var slots = await diskArchive.ListAsync();
                if (!IsCurrent(request))
                    return;

                var infos = await Task.WhenAll(slots.Select(async s => (s.Id, Info: await diskArchive.GetSlotFileInfoAsync(s.Id))));
                if (!IsCurrent(request))
                    return;

                foreach (var item in infos)
                    _slotFileInfos[item.Id] = item.Info;

                _slots.AddRange(slots);
                _list.Rebuild();
                UpdateActionButtonStates();

                if (_slots.Count == 0)
                {
                    _body.style.display = DisplayStyle.None;
                    ShowNotice("此目录还没有存档。", HelpBoxMessageType.Info);
                    return;
                }

                int index = _slots.FindIndex(slot => slot.Id == _selectedSlot);
                index = Math.Max(0, index);
                _selectedSlot = _slots[index].Id;
                _list.SetSelectionWithoutNotify(new[] { index });
                await RefreshSelection();
            }
            catch (Exception exception)
            {
                if (IsCurrent(request))
                    ShowNotice(exception.Message, HelpBoxMessageType.Error);
            }
        }

        private async Task RefreshSelection()
        {
            int request = ++_request;
            ClearDetails();
            UpdateActionButtonStates();

            try
            {
                if ((_source == Source.Live || _source == Source.History) && _liveIndex < _live.Count)
                {
                    var system = _live[_liveIndex];
                    AttachObservedSystem(system);
                    string campaignShort = string.IsNullOrEmpty(system.CampaignId)
                        ? "—"
                        : (system.CampaignId.Length > 8 ? system.CampaignId.Substring(0, 8) + "…" : system.CampaignId);
                    _summary.text =
                        $"{system.DirectoryPath}\n" +
                        $"槽位 {system.ActiveSlotId ?? "—"}   ·   Campaign {campaignShort}   ·   场景 {system.ActiveSceneId ?? "—"}\n" +
                        $"状态 {(system.RestoreRequired ? "需要恢复(熔断)" : (system.Operation ?? "空闲"))}   ·   队列 {system.PendingOperations}   ·   " +
                        $"上次操作 {system.LastOperation ?? "—"} " +
                        (system.LastOperation == null ? "" : system.LastError == SaveError.None ? "(完成)" : $"(失败: {system.LastError})");

                    if (!string.IsNullOrEmpty(system.LastMessage))
                        ShowNotice(system.LastMessage, system.LastError == SaveError.None
                            ? HelpBoxMessageType.Warning : HelpBoxMessageType.Error);

                    if (_source == Source.History)
                    {
                        _historyRecords.Clear();
                        for (int i = system.OperationHistory.Count - 1; i >= 0; i--)
                            _historyRecords.Add(system.OperationHistory[i]);
                        _historyList.itemsSource = _historyRecords;
                        _historyList.Rebuild();
                        if (_historyRecords.Count == 0)
                            ShowNotice("本次运行尚未发生存档/读档操作。", HelpBoxMessageType.Info);
                        return;
                    }

                    var snapshot = system.InspectLive();
                    if (snapshot.Success)
                        ShowJson(snapshot.Value, system.Participants);
                    else
                    {
                        ShowJson("{}", system.Participants);
                        _json = null;
                        _copy.SetEnabled(false);
                        if (string.IsNullOrEmpty(system.LastMessage))
                            ShowNotice(snapshot.Message, HelpBoxMessageType.Warning);
                    }
                    return;
                }

                if (_source == Source.Settings)
                {
                    var row = _settingsRows[Mathf.Clamp(_settingsIndex, 0, _settingsRows.Count - 1)];
                    var snap = row.Snapshot;
                    var fileName = row.IsBackup ? "settings.json.bak" : "settings.json";
                    _summary.text = $"{Path.Combine(DirectoryPath, fileName)}\n" +
                        $"主文件：{(snap != null && snap.MainExists ? FormatBytes(snap.MainBytes) : "不存在")}   ·   " +
                        $"备份文件：{(snap != null && snap.BackupExists ? FormatBytes(snap.BackupBytes) : "不存在")}";

                    if (snap == null)
                        return;

                    if (snap.Success && !string.IsNullOrEmpty(snap.Json))
                    {
                        ShowJson(snap.Json);
                        if (row.IsBackup)
                            ShowNotice("正在查看设置备份文件 (settings.json.bak)。", HelpBoxMessageType.Warning);
                    }
                    else
                    {
                        var type = snap.Error == SaveError.Missing ? HelpBoxMessageType.Info : HelpBoxMessageType.Error;
                        ShowNotice(string.IsNullOrEmpty(snap.Message) ? $"读取失败 ({snap.Error})" : snap.Message, type);
                    }
                    return;
                }

                if (_source != Source.Disk || string.IsNullOrEmpty(_selectedSlot))
                    return;

                var slot = _slots.Find(item => item.Id == _selectedSlot);
                if (slot == null)
                    return;

                var timestamp = slot.Error == SaveError.None ? slot.SavedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") : "时间未知";
                string fileMeta = "";
                if (_slotFileInfos.TryGetValue(slot.Id, out var info))
                {
                    fileMeta = $"   ·   主文件 {(info.MainExists ? FormatBytes(info.MainBytes) : "缺失")}" +
                               $"   ·   备份 {(info.BackupExists ? FormatBytes(info.BackupBytes) : "无")}";
                }
                _summary.text = $"{DirectoryPath}\n{slot.Id}   ·   {timestamp}{fileMeta}";

                var json = await new SaveArchive(DirectoryPath).InspectAsync(slot.Id, _backup ? true : null);
                if (!IsCurrent(request))
                    return;

                ShowJson(json);
                if (_backup || slot.FromBackup)
                    ShowNotice("正在查看上一份有效备份 (.bak)。", HelpBoxMessageType.Warning);
            }
            catch (SaveFailure failure) when (_backup && failure.Error == SaveError.Missing)
            {
                if (IsCurrent(request))
                    ShowNotice("此槽位还没有备份 (.bak)。", HelpBoxMessageType.Info);
            }
            catch (Exception exception)
            {
                if (IsCurrent(request))
                    ShowNotice(exception.Message, HelpBoxMessageType.Error);
            }
        }

        private void UpdateActionButtonStates()
        {
            var liveSystem = GetMatchingLiveSystem();
            var selectedDiskSlot = _source == Source.Disk
                ? _slots.Find(s => s.Id == _selectedSlot)
                : null;

            bool hasSelectedDisk = selectedDiskSlot != null;
            bool canLoadInPlay = EditorApplication.isPlaying && liveSystem != null && hasSelectedDisk && selectedDiskSlot.Error == SaveError.None;
            bool canSaveToDisk = EditorApplication.isPlaying && liveSystem != null && hasSelectedDisk && !selectedDiskSlot.IsAutomatic;

            _diskLoadBtn?.SetEnabled(canLoadInPlay);
            _diskSaveBtn?.SetEnabled(canSaveToDisk);
            _diskDeleteBtn?.SetEnabled(hasSelectedDisk);
            _diskClearAllBtn?.SetEnabled(_slots.Count > 0);

            bool hasLive = EditorApplication.isPlaying && _live.Count > 0 && _liveIndex < _live.Count;
            _liveAutoSaveBtn?.SetEnabled(hasLive);
            _liveNewGameBtn?.SetEnabled(hasLive);

            var mainSnap = _settingsRows[0].Snapshot;
            bool hasAnySettings = mainSnap != null && (mainSnap.MainExists || mainSnap.BackupExists);
            _settingsResetBtn?.SetEnabled(hasAnySettings);

            _historyClearBtn?.SetEnabled(hasLive && _live[_liveIndex].OperationHistory.Count > 0);
        }

        private SaveSystem GetMatchingLiveSystem()
        {
            if (!EditorApplication.isPlaying || _live == null || _live.Count == 0)
                return null;

            string targetDir = Path.GetFullPath(DirectoryPath);
            for (int i = 0; i < _live.Count; i++)
            {
                if (string.Equals(_live[i].DirectoryPath, targetDir, StringComparison.OrdinalIgnoreCase))
                    return _live[i];
            }
            return null;
        }

        private async Task LoadSelectedDiskSlotInPlayMode()
        {
            var live = GetMatchingLiveSystem();
            var slot = _slots.Find(s => s.Id == _selectedSlot);
            if (live == null || slot == null)
                return;

            var result = await live.LoadAsync(slot.Id);
            if (!this) return;
            if (result.Success)
                ShowNotice($"已在运行中加载槽位：{slot.DisplayName ?? slot.Id}", HelpBoxMessageType.Info);
            else
                ShowNotice($"加载失败 ({result.Error})：{result.Message}", HelpBoxMessageType.Error);
        }

        private async Task SaveCurrentToSelectedDiskSlot()
        {
            var live = GetMatchingLiveSystem();
            var slot = _slots.Find(s => s.Id == _selectedSlot);
            if (live == null || slot == null || slot.IsAutomatic)
                return;

            if (!EditorUtility.DisplayDialog("覆盖保存存档",
                $"确定将当前运行状态覆盖保存到「{slot.DisplayName ?? slot.Id}」({slot.Id}) 吗？", "覆盖保存", "取消"))
                return;

            var result = await live.SaveAsync(slot.Id, slot.DisplayName);
            if (!this) return;
            if (result.Success)
            {
                await Refresh();
                ShowNotice($"已覆盖保存至：{slot.Id}", HelpBoxMessageType.Info);
            }
            else
            {
                ShowNotice($"保存失败 ({result.Error})：{result.Message}", HelpBoxMessageType.Error);
            }
        }

        private async Task DeleteSelectedDiskSlot()
        {
            var slot = _slots.Find(s => s.Id == _selectedSlot);
            if (slot == null)
                return;

            if (!EditorUtility.DisplayDialog("删除存档槽",
                $"确定删除「{slot.DisplayName ?? slot.Id}」({slot.Id}) 及其 .bak 备份吗？此操作不可撤销。", "删除", "取消"))
                return;

            var live = GetMatchingLiveSystem();
            if (live != null)
                await live.DeleteAsync(slot.Id);
            else
                await new SaveArchive(DirectoryPath).DeleteAsync(slot.Id);

            if (!this) return;
            _selectedSlot = null;
            await Refresh();
        }

        private async Task ClearAllDiskSlots()
        {
            if (_slots.Count == 0)
                return;

            if (!EditorUtility.DisplayDialog("清空全部槽位",
                $"确定删除目录\n{DirectoryPath}\n下的所有存档槽（共 {_slots.Count} 个槽位及其备份）吗？\n不会删除 settings.json。",
                "全部删除", "取消"))
                return;

            int deletedFiles = await new SaveArchive(DirectoryPath).ClearAllSlotsAsync();
            if (!this) return;
            _selectedSlot = null;
            await Refresh();
            ShowNotice($"已删除 {deletedFiles} 个存档文件。", HelpBoxMessageType.Info);
        }

        private async Task TriggerLiveAutoSave()
        {
            if (!EditorApplication.isPlaying || _liveIndex >= _live.Count)
                return;

            var result = await _live[_liveIndex].SaveAutomaticAsync($"Editor 自动存档 · {DateTime.Now:HH:mm:ss}");
            if (!this) return;
            await Refresh();
            if (!result.Success)
                ShowNotice($"自动存档失败 ({result.Error})：{result.Message}", HelpBoxMessageType.Error);
        }

        private async Task TriggerLiveNewGame()
        {
            if (!EditorApplication.isPlaying || _liveIndex >= _live.Count)
                return;

            if (!EditorUtility.DisplayDialog("触发新游戏 (StartNewGameAsync)",
                "确定重置当前运行会话的所有已注册全局存档数据为初始状态吗？", "重置", "取消"))
                return;

            var result = await _live[_liveIndex].StartNewGameAsync();
            if (!this) return;
            await Refresh();
            if (!result.Success)
                ShowNotice($"新游戏失败 ({result.Error})：{result.Message}", HelpBoxMessageType.Error);
        }

        private async Task ResetSettingsFiles()
        {
            if (!EditorUtility.DisplayDialog("重置全局设置",
                $"确定删除 {DirectoryPath} 下的 settings.json 及 settings.json.bak 吗？", "重置", "取消"))
                return;

            await new SaveArchive(DirectoryPath).DeleteSettingsAsync();
            if (!this) return;
            await Refresh();
            ShowNotice("已删除全局设置文件。", HelpBoxMessageType.Info);
        }

        private void ClearSelectedHistory()
        {
            if (!EditorApplication.isPlaying || _liveIndex >= _live.Count)
                return;

            _live[_liveIndex].ClearOperationHistory();
            _ = RefreshSelection();
        }

        private void RefreshLocationMenu()
        {
            var menu = _location.menu;
            menu.MenuItems().Clear();
            var player = Path.Combine(Application.persistentDataPath, "WWSave", "Player");
            _location.text = DirectoryPath == SavePaths.DefaultDirectory ? "编辑器目录" :
                DirectoryPath == player ? "Player 目录" : "自定义目录";
            menu.AppendAction("编辑器目录", _ => SetDirectory(null));
            menu.AppendAction("Player 目录", _ => SetDirectory(player));
            menu.AppendAction("浏览…", _ =>
            {
                var path = EditorUtility.OpenFolderPanel("选择存档目录", DirectoryPath, "");
                if (!string.IsNullOrEmpty(path))
                    SetDirectory(path);
            });
            menu.AppendSeparator();
            menu.AppendAction("在文件管理器中打开", _ => EditorUtility.RevealInFinder(DirectoryPath), _ =>
                Directory.Exists(DirectoryPath) ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
        }

        private void SetDirectory(string directory)
        {
            _customDirectory = directory;
            _ = Refresh();
        }

        private void RefreshIds()
        {
            _idResults.Clear();
            var issues = PersistentIdInspector.ScanOpenScenes();
            _summary.text = $"已打开场景   ·   {issues.Count} 个 ID 或配置问题";
            if (issues.Count == 0)
                ShowNotice("没有发现问题。", HelpBoxMessageType.Info);

            foreach (var issue in issues)
            {
                var target = issue.Object;
                var button = new Button(() =>
                {
                    Selection.activeObject = target.gameObject;
                    EditorGUIUtility.PingObject(target.gameObject);
                })
                {
                    text = issue.Message,
                    tooltip = target.gameObject.scene.path
                };
                button.style.unityTextAlign = TextAnchor.MiddleLeft;
                _idResults.Add(button);
            }
        }

        private void ShowJson(string json, IReadOnlyList<string> registrations = null)
        {
            _json = json;
            _registrations = registrations;
            _copy.SetEnabled(true);
            RebuildJsonTree();
        }

        private void RebuildJsonTree()
        {
            if (string.IsNullOrEmpty(_json))
            {
                _tree.SetRootItems(Array.Empty<TreeViewItemData<string>>());
                _tree.Rebuild();
                return;
            }

            _nodeId = 0;
            using var reader = new JsonTextReader(new StringReader(_json)) { DateParseHandling = DateParseHandling.None };
            var root = JObject.Load(reader);
            var nodes = new List<TreeViewItemData<string>>();

            string filter = _searchQuery?.Trim();
            bool hasFilter = !string.IsNullOrEmpty(filter);

            if (_registrations != null)
            {
                if (TryBuildNode("已注册的全局数据", new JArray(_registrations), filter, out var regNode))
                    nodes.Add(regNode);
            }

            foreach (var property in root.Properties())
            {
                if (TryBuildNode(property.Name, property.Value, filter, out var node))
                    nodes.Add(node);
            }

            _tree.SetRootItems(nodes);
            _tree.Rebuild();
            if (hasFilter)
                _tree.ExpandAll();
        }

        private bool TryBuildNode(string key, JToken value, string filter, out TreeViewItemData<string> node)
        {
            bool hasFilter = !string.IsNullOrEmpty(filter);
            bool keyMatches = !hasFilter || key.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;

            if (value is JObject obj)
            {
                var children = new List<TreeViewItemData<string>>();
                foreach (var prop in obj.Properties())
                {
                    if (TryBuildNode(prop.Name, prop.Value, keyMatches ? null : filter, out var child))
                        children.Add(child);
                }

                if (hasFilter && !keyMatches && children.Count == 0)
                {
                    node = default;
                    return false;
                }

                int id = _nodeId++;
                node = new TreeViewItemData<string>(id, $"{key}  {{{obj.Count}}}", children);
                return true;
            }

            if (value is JArray array)
            {
                var children = new List<TreeViewItemData<string>>();
                for (int i = 0; i < array.Count; i++)
                {
                    if (TryBuildNode(i.ToString(), array[i], keyMatches ? null : filter, out var child))
                        children.Add(child);
                }

                if (hasFilter && !keyMatches && children.Count == 0)
                {
                    node = default;
                    return false;
                }

                int id = _nodeId++;
                node = new TreeViewItemData<string>(id, $"{key}  [{array.Count}]", children);
                return true;
            }

            string text = $"{key}  =  {value.ToString(Formatting.None)}";
            if (hasFilter && text.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
            {
                node = default;
                return false;
            }

            node = new TreeViewItemData<string>(_nodeId++, text);
            return true;
        }

        private void ClearDetails()
        {
            _json = null;
            _registrations = null;
            _copy.SetEnabled(false);
            _tree.ClearSelection();
            _historyList.ClearSelection();
            _selectedValue.style.display = DisplayStyle.None;
            _selectedValue.text = "";
            _tree.SetRootItems(Array.Empty<TreeViewItemData<string>>());
            _tree.Rebuild();
            _historyRecords.Clear();
            _historyList.itemsSource = _historyRecords;
            _historyList.Rebuild();
            _notice.style.display = DisplayStyle.None;
        }

        private void ShowNotice(string message, HelpBoxMessageType type)
        {
            _notice.text = message;
            _notice.messageType = type;
            _notice.style.display = DisplayStyle.Flex;
        }

        private void CopyJson()
        {
            if (_json != null)
                EditorGUIUtility.systemCopyBuffer = _json;
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes < 1024)
                return $"{bytes} B";
            if (bytes < 1024 * 1024)
                return $"{bytes / 1024.0:F1} KB";
            return $"{bytes / (1024.0 * 1024.0):F2} MB";
        }

        private bool IsCurrent(int request) => this && request == _request;
    }
}
