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
        private enum Source { Disk, Live, IDs }

        [SerializeField] private Source _source;
        [SerializeField] private string _customDirectory;
        [SerializeField] private string _selectedSlot;
        [SerializeField] private bool _backup;
        private readonly List<SaveSlot> _slots = new();
        private IReadOnlyList<SaveSystem> _live = Array.Empty<SaveSystem>();
        private int _liveIndex;
        private int _request;
        private ListView _list;
        private TreeView _tree;
        private Label _summary;
        private Label _selectedValue;
        private HelpBox _notice;
        private ToolbarMenu _location;
        private ToolbarToggle _backupControl;
        private ToolbarButton _copy;
        private Label _listTitle;
        private VisualElement _body;
        private VisualElement _idResults;
        private string _json;
        private int _nodeId;

        private string DirectoryPath => string.IsNullOrEmpty(_customDirectory) ? SavePaths.DefaultDirectory : _customDirectory;

        [MenuItem("Tools/WWSave/存档工作台")]
        private static void Open() => OpenWindow();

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
            window.titleContent = new GUIContent("WWSave");
            window.minSize = new Vector2(530, 340);
            return window;
        }

        public void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear();
            var mode = new ToolbarMenu();
            mode.menu.AppendAction("磁盘存档", _ => ChangeSource(Source.Disk), _ => Status(Source.Disk));
            mode.menu.AppendAction("运行数据", _ => ChangeSource(Source.Live), _ => Status(Source.Live));
            mode.menu.AppendAction("持久 ID", _ => ChangeSource(Source.IDs), _ => Status(Source.IDs));
            _location = new ToolbarMenu();
            _backupControl = new ToolbarToggle { text = "查看备份", value = _backup };
            _backupControl.RegisterValueChangedCallback(change =>
            {
                _backup = change.newValue;
                _ = RefreshSelection();
            });
            var spread = new VisualElement();
            spread.style.flexGrow = 1;
            var bar = new Toolbar();
            bar.Add(mode);
            bar.Add(_location);
            bar.Add(_backupControl);
            bar.Add(spread);
            bar.Add(new ToolbarButton(() => _ = Refresh()) { text = "刷新" });
            _copy = new ToolbarButton(CopyJson) { text = "复制 JSON" };
            bar.Add(_copy);
            root.Add(bar);

            _summary = new Label { style = { whiteSpace = WhiteSpace.Normal } };
            _summary.style.marginLeft = 8;
            _summary.style.marginRight = 8;
            _summary.style.marginTop = 6;
            _summary.style.marginBottom = 6;
            root.Add(_summary);
            _notice = new HelpBox("", HelpBoxMessageType.Info);
            _notice.style.display = DisplayStyle.None;
            root.Add(_notice);

            _list = new ListView { selectionType = SelectionType.Single, fixedItemHeight = 26 };
            _list.style.flexGrow = 1;
            _list.makeItem = () => new Label { style = { unityTextAlign = TextAnchor.MiddleLeft } };
            _list.bindItem = (element, index) =>
            {
                var label = (Label)element;
                if (_source == Source.Disk)
                {
                    var slot = _slots[index];
                    var status = slot.Error != SaveError.None ? "异常" :
                        slot.FromBackup ? "备份" : slot.IsAutomatic ? "自动" : "手动";
                    label.text = $"{status}   {slot.DisplayName ?? slot.Id}";
                    label.tooltip = slot.Id;
                }
                else
                {
                    label.text = _live[index].ActiveSlotId ?? $"会话 {index + 1}";
                    label.tooltip = _live[index].DirectoryPath;
                }
            };
            _list.selectedIndicesChanged += indices =>
            {
                int index = indices.DefaultIfEmpty(-1).First();
                if (index < 0)
                    return;
                if (_source == Source.Disk)
                    _selectedSlot = _slots[index].Id;
                else
                    _liveIndex = index;
                _ = RefreshSelection();
            };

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
            _selectedValue = new Label { style = { whiteSpace = WhiteSpace.Normal, display = DisplayStyle.None } };
            _selectedValue.style.marginLeft = 8;
            _selectedValue.style.marginRight = 8;
            _selectedValue.style.marginBottom = 6;
            _tree.selectedIndicesChanged += indices =>
            {
                int index = indices.DefaultIfEmpty(-1).First();
                _selectedValue.style.display = index < 0 ? DisplayStyle.None : DisplayStyle.Flex;
                _selectedValue.text = index < 0 ? "" : _tree.GetItemDataForIndex<string>(index);
            };

            var split = new TwoPaneSplitView(0, 210, TwoPaneSplitViewOrientation.Horizontal)
            {
                viewDataKey = "WWSaveSplit"
            };
            split.style.flexGrow = 1;
            _listTitle = new Label();
            split.Add(MakePane(_listTitle, _list));
            var dataPane = MakePane(new Label("存档数据"), _tree);
            dataPane.Add(_selectedValue);
            split.Add(dataPane);
            _body = split;
            root.Add(split);
            _idResults = new ScrollView();
            _idResults.style.flexGrow = 1;
            root.Add(_idResults);

            mode.text = ModeText();
            _mode = mode;
            _ = Refresh();
        }

        private ToolbarMenu _mode;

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
            Source.IDs => "持久 ID",
            _ => "磁盘存档"
        };

        private async Task Refresh()
        {
            int request = ++_request;
            if (_list == null)
                return;

            _location.style.display = _source == Source.Disk ? DisplayStyle.Flex : DisplayStyle.None;
            _backupControl.style.display = _source == Source.Disk ? DisplayStyle.Flex : DisplayStyle.None;
            _body.style.display = _source == Source.IDs ? DisplayStyle.None : DisplayStyle.Flex;
            _listTitle.text = _source == Source.Live ? "会话" : "存档槽位";
            _idResults.style.display = _source == Source.IDs ? DisplayStyle.Flex : DisplayStyle.None;
            _list.SetSelectionWithoutNotify(Array.Empty<int>());
            ClearDetails();
            _summary.text = "";
            if (_source == Source.IDs)
            {
                RefreshIds();
                return;
            }

            try
            {
                if (_source == Source.Live)
                {
                    _live = EditorApplication.isPlaying ? SaveSystem.GetLiveSystems() : Array.Empty<SaveSystem>();
                    _list.itemsSource = Enumerable.Range(0, _live.Count).ToList();
                    _list.Rebuild();
                    if (_live.Count == 0)
                    {
                        _body.style.display = DisplayStyle.None;
                        _summary.text = "进入 Play Mode 并创建 SaveSystem 后，可以在这里查看会话。";
                        return;
                    }
                    _liveIndex = Mathf.Clamp(_liveIndex, 0, _live.Count - 1);
                    _list.SetSelectionWithoutNotify(new[] { _liveIndex });
                    await RefreshSelection();
                    return;
                }

                RefreshLocationMenu();
                string directory = DirectoryPath;
                _summary.text = directory;
                _slots.Clear();
                _list.itemsSource = _slots;
                _list.Rebuild();
                var slots = await new SaveArchive(directory).ListAsync();
                if (!IsCurrent(request))
                    return;

                _slots.AddRange(slots);
                _list.Rebuild();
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
            try
            {
                if (_source == Source.Live && _liveIndex < _live.Count)
                {
                    var system = _live[_liveIndex];
                    _summary.text = $"{system.DirectoryPath}\n槽位 {system.ActiveSlotId ?? "—"}   " +
                        $"场景 {system.ActiveSceneId ?? "—"}   队列 {system.PendingOperations}   {system.Operation ?? "空闲"}\n" +
                        $"上次操作 {system.LastOperation ?? "—"}   " +
                        (system.LastOperation == null ? "" : system.LastError == SaveError.None ? "完成" : $"失败 · {system.LastError}");

                    if (!string.IsNullOrEmpty(system.LastMessage))
                        ShowNotice(system.LastMessage, system.LastError == SaveError.None
                            ? HelpBoxMessageType.Warning : HelpBoxMessageType.Error);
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

                if (_source != Source.Disk || string.IsNullOrEmpty(_selectedSlot))
                    return;

                var slot = _slots.Find(item => item.Id == _selectedSlot);
                if (slot == null)
                    return;
                var timestamp = slot.Error == SaveError.None ? slot.SavedAtUtc.ToLocalTime().ToString("g") : "时间未知";
                _summary.text = $"{DirectoryPath}\n{slot.Id}   ·   {timestamp}";
                var json = await new SaveArchive(DirectoryPath).InspectAsync(slot.Id, _backup ? true : null);
                if (!IsCurrent(request))
                    return;
                ShowJson(json);
                if (_backup || slot.FromBackup)
                    ShowNotice("正在查看上一份有效备份。", HelpBoxMessageType.Warning);
            }
            catch (SaveFailure failure) when (_backup && failure.Error == SaveError.Missing)
            {
                if (IsCurrent(request))
                    ShowNotice("此槽位还没有备份。", HelpBoxMessageType.Info);
            }
            catch (Exception exception)
            {
                if (IsCurrent(request))
                    ShowNotice(exception.Message, HelpBoxMessageType.Error);
            }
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
            _copy.SetEnabled(true);
            _nodeId = 0;
            using var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None };
            var root = JObject.Load(reader);
            var nodes = root.Properties().Select(property => BuildNode(property.Name, property.Value)).ToList();
            if (registrations != null)
                nodes.Insert(0, BuildNode("已注册的全局数据", new JArray(registrations)));
            _tree.SetRootItems(nodes);
            _tree.Rebuild();
        }

        private TreeViewItemData<string> BuildNode(string key, JToken value)
        {
            int id = _nodeId++;
            if (value is JObject obj)
                return new TreeViewItemData<string>(id, $"{key}  {{{obj.Count}}}",
                    obj.Properties().Select(property => BuildNode(property.Name, property.Value)).ToList());
            if (value is JArray array)
                return new TreeViewItemData<string>(id, $"{key}  [{array.Count}]",
                    array.Select((entry, index) => BuildNode(index.ToString(), entry)).ToList());
            return new TreeViewItemData<string>(id, $"{key}  =  {value.ToString(Formatting.None)}");
        }

        private void ClearDetails()
        {
            _json = null;
            _copy.SetEnabled(false);
            _tree.ClearSelection();
            _selectedValue.style.display = DisplayStyle.None;
            _tree.SetRootItems(Array.Empty<TreeViewItemData<string>>());
            _tree.Rebuild();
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

        private bool IsCurrent(int request) => this && request == _request;
    }
}
