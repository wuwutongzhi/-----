using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace WWChat.Editor
{
    public sealed class ChatEditorWindow : EditorWindow, IChatEditorSelection
    {
        internal enum LeftTab { Directory, Contacts, Stamps }
        internal enum DetailTarget { None, Channel, Contact, Stamp, Thread, Reaction, Message, Choice, StampRoute }

        private static string DatabasePref => "WWChat.Database." + Application.dataPath;

        [SerializeField] private ChatDatabase _database;
        [SerializeField] private LeftTab _leftTab = LeftTab.Directory;
        [SerializeField] private ChatChannel _channel;
        [SerializeField] private ChatContact _contact;
        [SerializeField] private ChatStamp _stamp;
        [SerializeField] private ChatThread _thread;
        [SerializeField] private ChatReaction _reaction;
        [SerializeField] private string _blockId = "root";
        [SerializeField] private string _messageId;
        [SerializeField] private int _selectedChoiceIndex = -1;
        [SerializeField] private int _selectedRouteIndex = -1;
        [SerializeField] private DetailTarget _detailTarget = DetailTarget.None;
        [SerializeField] private bool _detailsVisible = true;

        private ChatAssetEditSession _edits;
        private ChatPreviewSession _preview;
        private ChatDirectoryPanel _directory;
        private ChatThreadCanvas _canvas;
        private ChatInspectorPanel _inspector;

        private ObjectField _databaseField;
        private ToolbarToggle _detailsToggleBtn;
        private ToolbarButton _previewToggleBtn;
        private VisualElement _editContainer;
        private TwoPaneSplitView _canvasDetailsSplit;

        ChatDatabase IChatEditorSelection.Database => _database;
        LeftTab IChatEditorSelection.LeftTab { get => _leftTab; set => _leftTab = value; }
        ChatChannel IChatEditorSelection.Channel { get => _channel; set => _channel = value; }
        ChatContact IChatEditorSelection.Contact { get => _contact; set => _contact = value; }
        ChatStamp IChatEditorSelection.Stamp { get => _stamp; set => _stamp = value; }
        ChatThread IChatEditorSelection.Thread { get => _thread; set => _thread = value; }
        ChatReaction IChatEditorSelection.Reaction { get => _reaction; set => _reaction = value; }
        string IChatEditorSelection.BlockId { get => _blockId; set => _blockId = value; }
        string IChatEditorSelection.MessageId { get => _messageId; set => _messageId = value; }
        int IChatEditorSelection.ChoiceIndex { get => _selectedChoiceIndex; set => _selectedChoiceIndex = value; }
        int IChatEditorSelection.RouteIndex { get => _selectedRouteIndex; set => _selectedRouteIndex = value; }
        DetailTarget IChatEditorSelection.Target { get => _detailTarget; set => _detailTarget = value; }

        [MenuItem("WW/Chat/聊天编辑器", false, 20)]
        public static void Open() => Open(Selection.activeObject as ChatDatabase);

        public static void Open(ChatDatabase database)
        {
            var win = GetWindow<ChatEditorWindow>();
            win.titleContent = new GUIContent("WWChat Studio");
            win.minSize = new Vector2(880, 520);
            if (database)
                win.SetDatabase(database);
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
            if (obj is ChatDatabase db)
            {
                Open(db);
                return true;
            }

            if (obj is ChatThread || obj is ChatReaction || obj is ChatChannel || obj is ChatContact || obj is ChatStamp)
            {
                string path = AssetDatabase.GetAssetPath(obj);
                var main = !string.IsNullOrEmpty(path) ? AssetDatabase.LoadMainAssetAtPath(path) as ChatDatabase : null;
                if (main)
                {
                    Open(main);
                    return true;
                }
            }

            return false;
        }

        private void OnEnable()
        {
            _edits ??= new ChatAssetEditSession(this, rootVisualElement, Refresh, LocateIssue);
            _preview ??= new ChatPreviewSession(_edits.FlushPendingSave, OnPreviewModeChanged, content => ShowNotification(content));
            _canvas ??= new ChatThreadCanvas(this, _edits, Refresh, DrawInspector, ShowInspector);
            _directory ??= new ChatDirectoryPanel(this, Refresh, DrawInspector, _canvas.ResetComposerSender);
            _inspector ??= new ChatInspectorPanel(this, _edits, _directory, _canvas, Refresh);
            _edits.Connect();
        }

        private void OnDisable() => CloseSessions();

        private void OnDestroy() => CloseSessions();

        private void CloseSessions()
        {
            try
            {
                _preview?.Stop();
            }
            finally
            {
                _databaseField = null;
                _edits?.Disconnect();
            }
        }

        public void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear();
            var scriptPath = AssetDatabase.GetAssetPath(MonoScript.FromScriptableObject(this));
            var uss = AssetDatabase.LoadAssetAtPath<StyleSheet>(Path.ChangeExtension(scriptPath, ".uss"));
            if (uss && !root.styleSheets.Contains(uss))
                root.styleSheets.Add(uss);
            root.AddToClassList("chat-window");

            BuildToolbar(root);

            root.Add(_edits.BuildValidationBanner());
            _editContainer = BuildEditWorkspace();
            root.Add(_editContainer);
            root.Add(_preview.Build());
            ApplyPreviewMode(_preview.IsActive);

            if (!_database)
            {
                var selected = Selection.activeObject as ChatDatabase;
                if (!selected)
                {
                    string path = AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(DatabasePref));
                    selected = AssetDatabase.LoadAssetAtPath<ChatDatabase>(path);
                }
                if (selected)
                {
                    SetDatabase(selected);
                    return;
                }
            }

            Refresh();
        }

        private void BuildToolbar(VisualElement root)
        {
            var tb = new Toolbar();
            var lbl = new Label("聊天库");
            lbl.AddToClassList("chat-toolbar-label");
            tb.Add(lbl);

            _databaseField = new ObjectField
            {
                objectType = typeof(ChatDatabase),
                allowSceneObjects = false
            };
            _databaseField.AddToClassList("chat-grow");
            _databaseField.RegisterValueChangedCallback(evt => SetDatabase(evt.newValue as ChatDatabase));
            tb.Add(_databaseField);

            tb.Add(new ToolbarButton(() =>
            {
                var db = ChatAssetActions.CreateDatabase();
                if (db) SetDatabase(db);
            }) { text = "新建库" });

            tb.Add(new ToolbarButton(() =>
            {
                if (!_database) return;
                int n = ChatAssetActions.CleanupOrphanSubAssets(_database);
                ShowNotification(new GUIContent(n > 0 ? $"已清理 {n} 个冗余子资产" : "没有冗余子资产"));
            }) { text = "清理冗余" });

            tb.Add(new ToolbarButton(_edits.RunValidation) { text = "校验整库" });

            _detailsToggleBtn = new ToolbarToggle { text = "属性栏", value = _detailsVisible };
            _detailsToggleBtn.RegisterValueChangedCallback(evt =>
            {
                _detailsVisible = evt.newValue;
                ApplyDetailsVisibility();
            });
            tb.Add(_detailsToggleBtn);

            _previewToggleBtn = new ToolbarButton(ToggleLivePreview)
            {
                text = "▶ 实时试播"
            };
            _previewToggleBtn.AddToClassList("chat-preview-toggle");
            tb.Add(_previewToggleBtn);

            root.Add(tb);
        }

        private VisualElement BuildEditWorkspace()
        {
            var leftSplit = new TwoPaneSplitView(0, 260, TwoPaneSplitViewOrientation.Horizontal) { viewDataKey = "wwchat-v2-split-left" };
            leftSplit.AddToClassList("chat-grow");

            _canvasDetailsSplit = new TwoPaneSplitView(1, 300, TwoPaneSplitViewOrientation.Horizontal) { viewDataKey = "wwchat-v2-split-right" };

            leftSplit.Add(_directory.Build());
            leftSplit.Add(_canvasDetailsSplit);
            _canvasDetailsSplit.Add(_canvas.Build());
            _canvasDetailsSplit.Add(_inspector.Build());

            ApplyDetailsVisibility();
            return leftSplit;
        }

        private void ApplyDetailsVisibility()
        {
            if (_canvasDetailsSplit == null) return;
            if (_detailsVisible)
                _canvasDetailsSplit.UnCollapse();
            else
                _canvasDetailsSplit.CollapseChild(1);
        }

        private void ShowInspector()
        {
            if (_detailsVisible) return;
            _detailsVisible = true;
            ApplyDetailsVisibility();
            _detailsToggleBtn?.SetValueWithoutNotify(true);
        }

        private void DrawInspector() => _inspector.Draw();

        private void SetDatabase(ChatDatabase db)
        {
            if (_database != db)
            {
                _preview.Stop();
                _edits.FlushPendingSave();
                _database = db;
                _channel = db ? db.Channels.FirstOrDefault(c => c) : null;
                _contact = db ? db.Contacts.FirstOrDefault(c => c) : null;
                _stamp = db ? db.Stamps.FirstOrDefault(s => s) : null;
                _thread = _channel ? db.Threads.FirstOrDefault(t => t && t.Channel == _channel) : null;
                _reaction = null;
                _blockId = _thread && _thread.Blocks.Count > 0 ? _thread.Blocks[0].Id : "root";
                _messageId = null;
                _canvas.ResetComposerSender();
                _detailTarget = _thread ? DetailTarget.Thread : (_channel ? DetailTarget.Channel : DetailTarget.None);
            }

            if (db)
                EditorPrefs.SetString(DatabasePref, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(db)));
            else
                EditorPrefs.DeleteKey(DatabasePref);

            Refresh();
        }

        private void Refresh()
        {
            if (_databaseField == null)
                return;

            _databaseField.SetValueWithoutNotify(_database);
            _previewToggleBtn?.SetEnabled(_database != null);
            _detailsToggleBtn?.SetValueWithoutNotify(_detailsVisible);

            if (_preview.IsActive)
            {
                _preview.Draw();
                return;
            }

            SanitizeSelections();
            _canvas.SanitizeComposerSender();
            _directory.Draw();
            _canvas.Draw();
            DrawInspector();
        }

        private void SanitizeSelections()
        {
            if (!_database)
            {
                _channel = null; _contact = null; _stamp = null; _thread = null; _reaction = null;
                _detailTarget = DetailTarget.None;
                return;
            }

            if (_channel && !_database.Channels.Contains(_channel)) _channel = _database.Channels.FirstOrDefault(c => c);
            if (_contact && !_database.Contacts.Contains(_contact)) _contact = null;
            if (_stamp && !_database.Stamps.Contains(_stamp)) _stamp = null;
            if (_thread && !_database.Threads.Contains(_thread)) _thread = null;
            if (_reaction && !_database.Reactions.Contains(_reaction)) _reaction = null;

            if (_thread && _thread.FindBlock(_blockId) == null)
                _blockId = _thread.Blocks.Count > 0 ? _thread.Blocks[0].Id : "root";
        }

        private void LocateIssue(ChatValidationIssue issue)
        {
            if (issue.Channel) _channel = issue.Channel;
            if (issue.Thread)
            {
                _thread = issue.Thread;
                _reaction = null;
                _blockId = issue.BlockId ?? "root";
                _detailTarget = DetailTarget.Thread;
            }
            else if (issue.Reaction)
            {
                _reaction = issue.Reaction;
                _thread = null;
                _detailTarget = DetailTarget.Reaction;
            }
            else if (issue.Channel)
            {
                _detailTarget = DetailTarget.Channel;
            }

            Refresh();
        }

        private void ToggleLivePreview()
        {
            if (_preview.IsActive)
                _preview.Stop();
            else
                _preview.Start(_database);
        }

        private void OnPreviewModeChanged(bool active)
        {
            ApplyPreviewMode(active);
            if (!active)
                Refresh();
        }

        private void ApplyPreviewMode(bool active)
        {
            if (_editContainer != null)
                _editContainer.style.display = active ? DisplayStyle.None : DisplayStyle.Flex;
            if (_previewToggleBtn != null)
                _previewToggleBtn.text = active ? "■ 退出试播" : "▶ 实时试播";
        }
    }
}
