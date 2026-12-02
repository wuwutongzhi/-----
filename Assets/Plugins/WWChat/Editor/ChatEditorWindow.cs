using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace WWChat.Editor
{
    public sealed partial class ChatEditorWindow : EditorWindow
    {
        private enum LeftTab { Directory, Contacts, Stamps }
        private enum DetailTarget { None, Channel, Contact, Stamp, Thread, Reaction, Message, Choice, StampRoute }

        private static readonly List<ChatMessageKind> MessageKinds = new()
        {
            ChatMessageKind.Text, ChatMessageKind.Stamp, ChatMessageKind.Image, ChatMessageKind.SystemNotice, ChatMessageKind.Attachment
        };

        private static readonly List<ChatBlockEndingKind> EndingKinds = new()
        {
            ChatBlockEndingKind.EndThread,
            ChatBlockEndingKind.WaitForChoice,
            ChatBlockEndingKind.WaitForStamp,
            ChatBlockEndingKind.JumpToBlock,
            ChatBlockEndingKind.JumpToThread
        };

        // Simplified manual stamp matching modes (no complex CategoryTag clutter!)
        private static readonly List<ChatStampMatchMode> SimpleStampModes = new()
        {
            ChatStampMatchMode.SpecificStamp,
            ChatStampMatchMode.AnyFallback
        };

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

        private readonly HashSet<Object> _dirtyAssets = new();
        private readonly HashSet<string> _collapsedChannelIds = new();
        private readonly Dictionary<string, VisualElement> _bubbleCards = new();
        private readonly Dictionary<string, VisualElement> _bubbleChipBars = new();
        private readonly Dictionary<string, TextField> _bubbleTextFields = new();
        private readonly Dictionary<string, Button> _blockTabButtons = new();

        private IVisualElementScheduledItem _scheduledSave;
        private ObjectField _databaseField;
        private ToolbarToggle _detailsToggleBtn;
        private ToolbarButton _previewToggleBtn;
        private VisualElement _editContainer;
        private VisualElement _previewContainer;
        private VisualElement _validationBanner;
        private VisualElement _leftTabBar;
        private ScrollView _leftList;
        private VisualElement _canvasHeader;
        private ScrollView _canvasStream;
        private VisualElement _canvasComposer;
        private VisualElement _detailsPane;
        private ScrollView _detailsScroll;
        private TwoPaneSplitView _canvasDetailsSplit;
        private Button _canvasTitleBtn;
        private TextField _composerInput;

        private ChatContact _composerSender;
        private bool _composerStampDrawerOpen;
        private string _searchQuery = string.Empty;
        private string _pendingFocusMessageId;
        private bool _pendingScrollToBottom;
        private bool _pendingFocusComposer;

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
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            StopLivePreview();
            SaveEdits();
            _databaseField = null;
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

            _validationBanner = new VisualElement();
            _validationBanner.AddToClassList("chat-validation-drawer");
            _validationBanner.style.display = DisplayStyle.None;
            root.Add(_validationBanner);

            _editContainer = BuildEditWorkspace();
            root.Add(_editContainer);

            _previewContainer = new VisualElement();
            _previewContainer.AddToClassList("chat-grow");
            _previewContainer.style.display = DisplayStyle.None;
            root.Add(_previewContainer);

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

            tb.Add(new ToolbarButton(RunValidation) { text = "校验整库" });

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
            // Clean 3-pane layout: Left (Collapsible Directory / Contacts / Stamps) | Center (Spacious Canvas + Composer) | Right (Collapsible Details)
            var leftSplit = new TwoPaneSplitView(0, 260, TwoPaneSplitViewOrientation.Horizontal) { viewDataKey = "wwchat-v2-split-left" };
            leftSplit.AddToClassList("chat-grow");

            _canvasDetailsSplit = new TwoPaneSplitView(1, 300, TwoPaneSplitViewOrientation.Horizontal) { viewDataKey = "wwchat-v2-split-right" };

            leftSplit.Add(BuildLeftPane());
            leftSplit.Add(_canvasDetailsSplit);
            _canvasDetailsSplit.Add(BuildCanvasPane());
            _detailsPane = BuildDetailsPane();
            _canvasDetailsSplit.Add(_detailsPane);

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

        private VisualElement BuildLeftPane()
        {
            var pane = Panel(220);
            _leftTabBar = new VisualElement();
            _leftTabBar.AddToClassList("chat-tab-bar");
            pane.Add(_leftTabBar);

            var search = new ToolbarSearchField { tooltip = "搜索频道、剧情、表情反应或聊天气泡文字" };
            search.style.width = StyleKeyword.Auto;
            search.style.marginBottom = 4;
            search.SetValueWithoutNotify(_searchQuery);
            search.RegisterValueChangedCallback(evt =>
            {
                _searchQuery = evt.newValue.Trim();
                DrawLeftAssets();
            });
            pane.Add(search);

            _leftList = new ScrollView();
            _leftList.AddToClassList("chat-grow");
            pane.Add(_leftList);
            return pane;
        }

        private VisualElement BuildCanvasPane()
        {
            var pane = Panel(340);
            _canvasHeader = new VisualElement();
            _canvasHeader.AddToClassList("chat-canvas-header");
            pane.Add(_canvasHeader);

            _canvasStream = new ScrollView();
            _canvasStream.AddToClassList("chat-grow");
            _canvasStream.AddToClassList("chat-stream-bg");
            pane.Add(_canvasStream);

            _canvasComposer = new VisualElement();
            _canvasComposer.AddToClassList("chat-composer");
            pane.Add(_canvasComposer);
            return pane;
        }

        private VisualElement BuildDetailsPane()
        {
            var pane = Panel(250);
            pane.Add(Header(new Label("属性 & 效果器")));
            _detailsScroll = new ScrollView();
            _detailsScroll.AddToClassList("chat-grow");
            pane.Add(_detailsScroll);
            return pane;
        }

        private void SetDatabase(ChatDatabase db)
        {
            if (_database != db)
            {
                StopLivePreview();
                SaveEdits();
                _database = db;
                _channel = db ? db.Channels.FirstOrDefault(c => c) : null;
                _contact = db ? db.Contacts.FirstOrDefault(c => c) : null;
                _stamp = db ? db.Stamps.FirstOrDefault(s => s) : null;
                _thread = _channel ? db.Threads.FirstOrDefault(t => t && t.Channel == _channel) : null;
                _reaction = null;
                _blockId = _thread && _thread.Blocks.Count > 0 ? _thread.Blocks[0].Id : "root";
                _messageId = null;
                _composerSender = DefaultOtherSender();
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

            if (_isLivePreviewing)
            {
                DrawLivePreview();
                return;
            }

            SanitizeSelections();
            DrawLeftAssets();
            DrawCanvas(preserveScroll: !_pendingScrollToBottom);
            DrawDetails();
        }

        private void SanitizeSelections()
        {
            if (!_database)
            {
                _channel = null; _contact = null; _stamp = null; _thread = null; _reaction = null;
                _composerSender = null;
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

            if (_composerSender && !_database.Contacts.Contains(_composerSender))
                _composerSender = null;
            if (!_composerSender)
                _composerSender = DefaultOtherSender();
        }

        private ChatContact DefaultOtherSender()
        {
            if (_channel && _channel.PrimaryContact)
                return _channel.PrimaryContact;
            if (_channel && _channel.Kind == ChatChannelKind.Group)
            {
                var firstOther = _channel.Members.FirstOrDefault(m => m && !m.IsPlayer);
                if (firstOther) return firstOther;
            }
            return _database ? _database.Contacts.FirstOrDefault(c => c && !c.IsPlayer) : null;
        }

        // ==================== LEFT PANE (UNIFIED DIRECTORY / CONTACTS / STAMPS) ====================

        private void DrawLeftAssets()
        {
            _leftTabBar.Clear();
            _leftList.Clear();

            AddLeftTabButton("对话目录", LeftTab.Directory);
            AddLeftTabButton("联系人", LeftTab.Contacts);
            AddLeftTabButton("表情库", LeftTab.Stamps);

            if (!_database)
            {
                _leftList.Add(Hint("选择或新建一个聊天库，也可以通过菜单「Tools → WWChat → 创建示例聊天库」一键体验。"));
                return;
            }

            switch (_leftTab)
            {
                case LeftTab.Directory:
                    DrawDirectoryTreeLeft();
                    break;
                case LeftTab.Contacts:
                    DrawContactListLeft();
                    break;
                case LeftTab.Stamps:
                    DrawStampGridLeft();
                    break;
            }
        }

        private void AddLeftTabButton(string text, LeftTab tab)
        {
            var btn = new Button(() =>
            {
                _leftTab = tab;
                DrawLeftAssets();
            }) { text = text };
            btn.AddToClassList("chat-tab-btn");
            btn.EnableInClassList("chat-tab-active", _leftTab == tab);
            _leftTabBar.Add(btn);
        }

        private void DrawDirectoryTreeLeft()
        {
            var actions = new VisualElement();
            actions.AddToClassList("chat-horizontal");
            actions.style.marginBottom = 5;
            actions.Add(SmallButton("+ 私聊", () =>
            {
                var other = _database.Contacts.FirstOrDefault(c => c && !c.IsPlayer);
                var ch = ChatAssetActions.CreateChannel(_database, ChatChannelKind.Direct, other ? other.DisplayName : "新私聊", other);
                SelectChannel(ch);
            }));
            actions.Add(SmallButton("+ 群聊", () =>
            {
                var ch = ChatAssetActions.CreateChannel(_database, ChatChannelKind.Group, "新群聊", null);
                SelectChannel(ch);
            }));
            _leftList.Add(actions);

            if (_database.Channels.Count == 0)
            {
                _leftList.Add(Hint("暂无频道，点上方「+ 私聊」或「+ 群聊」创建。"));
                return;
            }

            foreach (var ch in _database.Channels)
            {
                if (!ch) continue;
                var capturedCh = ch;
                bool collapsed = _collapsedChannelIds.Contains(capturedCh.Id) && string.IsNullOrEmpty(_searchQuery);

                var threads = _database.Threads
                    .Where(t => t && t.Channel == capturedCh && MatchesThreadSearch(t))
                    .OrderByDescending(t => t.Priority)
                    .ToList();

                var reactions = _database.Reactions
                    .Where(r => r && r.Channel == capturedCh && MatchesReactionSearch(r))
                    .OrderByDescending(r => r.Priority)
                    .ToList();

                if (!string.IsNullOrEmpty(_searchQuery) &&
                    capturedCh.DisplayTitle.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) < 0 &&
                    threads.Count == 0 && reactions.Count == 0)
                    continue;

                var group = new VisualElement();
                group.AddToClassList("chat-channel-group");

                var hdr = new VisualElement();
                hdr.AddToClassList("chat-channel-group-header");

                var foldBtn = new Button(() =>
                {
                    if (_collapsedChannelIds.Contains(capturedCh.Id))
                        _collapsedChannelIds.Remove(capturedCh.Id);
                    else
                        _collapsedChannelIds.Add(capturedCh.Id);
                    DrawLeftAssets();
                }) { text = collapsed ? "▸" : "▾" };
                foldBtn.AddToClassList("chat-channel-fold-btn");
                hdr.Add(foldBtn);

                var chBtn = new Button(() => SelectChannel(capturedCh));
                chBtn.AddToClassList("chat-channel-title-btn");
                chBtn.EnableInClassList("chat-selected", _detailTarget == DetailTarget.Channel && _channel == capturedCh);

                var dot = new VisualElement();
                dot.AddToClassList("chat-dot");
                dot.style.backgroundColor = capturedCh.Kind == ChatChannelKind.Group
                    ? new Color(0.45f, 0.72f, 0.96f)
                    : (capturedCh.PrimaryContact ? capturedCh.PrimaryContact.AccentColor : Color.gray);
                chBtn.Add(dot);

                string prefix = capturedCh.Kind == ChatChannelKind.Group ? "[群] " : string.Empty;
                var chLbl = new Label(prefix + capturedCh.DisplayTitle);
                chLbl.AddToClassList("chat-grow");
                chLbl.style.overflow = Overflow.Hidden;
                chLbl.style.textOverflow = TextOverflow.Ellipsis;
                chBtn.Add(chLbl);
                hdr.Add(chBtn);

                hdr.Add(MiniIconBtn("+剧", "在此频道新建剧情", () =>
                {
                    _collapsedChannelIds.Remove(capturedCh.Id);
                    _channel = capturedCh;
                    var t = ChatAssetActions.CreateThread(_database, capturedCh, "新聊天剧情", autoDeliver: false);
                    SelectThread(t);
                }));
                hdr.Add(MiniIconBtn("+表", "在此频道新建表情反应", () =>
                {
                    _collapsedChannelIds.Remove(capturedCh.Id);
                    _channel = capturedCh;
                    var r = ChatAssetActions.CreateReaction(_database, capturedCh, "新表情反应");
                    SelectReaction(r);
                }));
                group.Add(hdr);

                if (!collapsed)
                {
                    var children = new VisualElement();
                    children.AddToClassList("chat-channel-children");

                    if (threads.Count > 0)
                    {
                        var tSub = new Label("主动剧情");
                        tSub.AddToClassList("chat-section-sub");
                        children.Add(tSub);
                        foreach (var t in threads)
                        {
                            var capturedT = t;
                            var row = new VisualElement();
                            row.AddToClassList("chat-horizontal");
                            row.style.marginBottom = 2;

                            var btn = new Button(() =>
                            {
                                _channel = capturedCh;
                                SelectThread(capturedT);
                            });
                            btn.AddToClassList("chat-list-row");
                            btn.AddToClassList("chat-grow");
                            btn.EnableInClassList("chat-selected", _thread == capturedT && _reaction == null);

                            var lbl = new Label("💬 " + capturedT.Title);
                            lbl.AddToClassList("chat-grow");
                            lbl.style.overflow = Overflow.Hidden;
                            lbl.style.textOverflow = TextOverflow.Ellipsis;
                            btn.Add(lbl);

                            if (capturedT.AutoDeliverWhenEligible)
                                btn.Add(MiniPill("推送", "chat-pill-auto"));
                            if (capturedT.Blocks.Count > 1)
                                btn.Add(MiniPill($"{capturedT.Blocks.Count}块", "chat-pill-branch"));
                            row.Add(btn);

                            row.Add(MiniIconBtn("复", "复制剧情", () =>
                            {
                                _channel = capturedCh;
                                var copy = ChatAssetActions.DuplicateThread(_database, capturedT);
                                if (copy) SelectThread(copy);
                            }));
                            var delBtn = MiniIconBtn("删", "删除剧情", () =>
                            {
                                if (_thread == capturedT) _thread = null;
                                ChatAssetActions.RemoveThread(_database, capturedT);
                                Refresh();
                            });
                            delBtn.AddToClassList("chat-danger-btn");
                            row.Add(delBtn);
                            children.Add(row);
                        }
                    }

                    if (reactions.Count > 0)
                    {
                        var rSub = new Label("表情回复");
                        rSub.AddToClassList("chat-section-sub");
                        children.Add(rSub);
                        foreach (var r in reactions)
                        {
                            var capturedR = r;
                            var row = new VisualElement();
                            row.AddToClassList("chat-horizontal");
                            row.style.marginBottom = 2;

                            var btn = new Button(() =>
                            {
                                _channel = capturedCh;
                                SelectReaction(capturedR);
                            });
                            btn.AddToClassList("chat-list-row");
                            btn.AddToClassList("chat-grow");
                            btn.EnableInClassList("chat-selected", _reaction == capturedR);

                            if (capturedR.MatchMode == ChatStampMatchMode.SpecificStamp && capturedR.Stamp && capturedR.Stamp.Sprite)
                            {
                                var thumb = new Image { sprite = capturedR.Stamp.Sprite, scaleMode = ScaleMode.ScaleToFit };
                                thumb.style.width = 16;
                                thumb.style.height = 16;
                                thumb.style.marginRight = 4;
                                thumb.style.flexShrink = 0;
                                btn.Add(thumb);
                            }

                            var lbl = new Label(capturedR.Title);
                            lbl.AddToClassList("chat-grow");
                            lbl.style.overflow = Overflow.Hidden;
                            lbl.style.textOverflow = TextOverflow.Ellipsis;
                            btn.Add(lbl);

                            string badge = capturedR.MatchMode switch
                            {
                                ChatStampMatchMode.SpecificStamp => capturedR.Stamp ? capturedR.Stamp.Label : "未选",
                                ChatStampMatchMode.CategoryTag => $"旧类:{capturedR.CategoryTag}",
                                _ => "兜底"
                            };
                            btn.Add(MiniPill(badge, "chat-pill-tag"));
                            row.Add(btn);

                            var delBtn = MiniIconBtn("删", "删除表情反应", () =>
                            {
                                if (_reaction == capturedR) _reaction = null;
                                ChatAssetActions.RemoveReaction(_database, capturedR);
                                Refresh();
                            });
                            delBtn.AddToClassList("chat-danger-btn");
                            row.Add(delBtn);
                            children.Add(row);
                        }
                    }

                    if (threads.Count == 0 && reactions.Count == 0)
                        children.Add(Hint("点右上「+剧」或「+表」添加内容"));

                    group.Add(children);
                }

                _leftList.Add(group);
            }
        }

        private void DrawContactListLeft()
        {
            var addBtn = SmallButton("+ 新建联系人", () =>
            {
                var c = ChatAssetActions.CreateContact(_database, "新角色", isPlayer: false, autoCreateDirectChannel: true);
                _contact = c;
                _detailTarget = DetailTarget.Contact;
                Refresh();
            });
            addBtn.style.marginBottom = 4;
            _leftList.Add(addBtn);

            foreach (var c in _database.Contacts)
            {
                if (!c) continue;
                if (!string.IsNullOrEmpty(_searchQuery) &&
                    c.DisplayName.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                var captured = c;
                var row = new Button(() =>
                {
                    _contact = captured;
                    _detailTarget = DetailTarget.Contact;
                    DrawLeftAssets();
                    DrawDetails();
                });
                row.AddToClassList("chat-list-row");
                row.EnableInClassList("chat-selected", _detailTarget == DetailTarget.Contact && _contact == captured);

                if (captured.DefaultAvatar)
                {
                    var av = new VisualElement();
                    av.AddToClassList("chat-mini-avatar");
                    av.Add(new Image { sprite = captured.DefaultAvatar, scaleMode = ScaleMode.ScaleAndCrop, style = { width = Length.Percent(100), height = Length.Percent(100) } });
                    row.Add(av);
                }
                else
                {
                    var dot = new VisualElement();
                    dot.AddToClassList("chat-dot");
                    dot.style.backgroundColor = captured.AccentColor;
                    row.Add(dot);
                }

                var lbl = new Label(captured.DisplayName + (captured.IsPlayer ? " (我)" : ""));
                lbl.AddToClassList("chat-grow");
                row.Add(lbl);
                _leftList.Add(row);
            }
        }

        private void DrawStampGridLeft()
        {
            var addBtn = SmallButton("+ 新建表情", () =>
            {
                var s = ChatAssetActions.CreateStamp(_database, "新表情", "");
                _stamp = s;
                _detailTarget = DetailTarget.Stamp;
                Refresh();
            });
            addBtn.style.marginBottom = 4;
            _leftList.Add(addBtn);

            var grid = new VisualElement();
            grid.AddToClassList("chat-stamp-grid");
            foreach (var s in _database.Stamps)
            {
                if (!s) continue;
                if (!string.IsNullOrEmpty(_searchQuery) &&
                    s.Label.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                var captured = s;
                var card = new Button(() =>
                {
                    _stamp = captured;
                    _detailTarget = DetailTarget.Stamp;
                    DrawLeftAssets();
                    DrawDetails();
                });
                card.AddToClassList("chat-stamp-card");
                card.EnableInClassList("chat-selected", _detailTarget == DetailTarget.Stamp && _stamp == captured);

                if (captured.Sprite)
                {
                    var img = new Image { sprite = captured.Sprite, scaleMode = ScaleMode.ScaleToFit };
                    img.AddToClassList("chat-stamp-thumb");
                    card.Add(img);
                }

                var nameLbl = new Label(captured.Label);
                nameLbl.AddToClassList("chat-stamp-card-name");
                card.Add(nameLbl);

                card.Add(MiniPill(captured.UnlockedByDefault ? "初始拥有" : "右键收藏",
                    captured.UnlockedByDefault ? "chat-pill-auto" : "chat-pill-warn"));
                grid.Add(card);
            }
            _leftList.Add(grid);
        }

        // ==================== CENTER PANE (CANVAS + COMPOSER) ====================

        private void DrawCanvas(bool preserveScroll = true)
        {
            Vector2 savedScroll = preserveScroll ? _canvasStream.scrollOffset : Vector2.zero;

            _canvasHeader.Clear();
            _canvasStream.Clear();
            _canvasComposer.Clear();
            _bubbleCards.Clear();
            _bubbleChipBars.Clear();
            _bubbleTextFields.Clear();
            _blockTabButtons.Clear();
            _canvasTitleBtn = null;
            _composerInput = null;

            if (!_database)
            {
                _canvasComposer.style.display = DisplayStyle.None;
                _canvasStream.Add(Hint("在顶部选择或新建一个聊天库以开始编排聊天流。"));
                return;
            }

            if (_reaction != null)
            {
                _canvasComposer.style.display = DisplayStyle.Flex;
                DrawReactionCanvas(_reaction);
                DrawComposer();
            }
            else if (_thread != null)
            {
                _canvasComposer.style.display = DisplayStyle.Flex;
                DrawThreadCanvas(_thread);
                DrawComposer();
            }
            else
            {
                _canvasComposer.style.display = DisplayStyle.None;
                _canvasStream.Add(Hint("在左侧「对话目录」选择一个剧情或表情回复，或点击频道旁的「+剧」「+表」开始编写。"));
                return;
            }

            // Restore scroll / handle deferred scroll-to-bottom or focus cleanly after layout
            bool scrollBottom = _pendingScrollToBottom;
            string focusMsgId = _pendingFocusMessageId;
            bool focusComposer = _pendingFocusComposer;
            _pendingScrollToBottom = false;
            _pendingFocusMessageId = null;
            _pendingFocusComposer = false;

            _canvasStream.schedule.Execute(() =>
            {
                if (scrollBottom)
                    _canvasStream.scrollOffset = new Vector2(0f, float.MaxValue);
                else if (preserveScroll)
                    _canvasStream.scrollOffset = savedScroll;

                if (!string.IsNullOrEmpty(focusMsgId) && _bubbleTextFields.TryGetValue(focusMsgId, out var tf))
                    tf.Focus();
                else if (focusComposer && _composerInput != null)
                    _composerInput.Focus();
            });
        }

        private void DrawThreadCanvas(ChatThread thread)
        {
            var block = thread.FindBlock(_blockId);
            if (block == null && thread.Blocks.Count > 0)
            {
                block = thread.Blocks[0];
                _blockId = block.Id;
            }

            // Top title row
            var topLine = new VisualElement();
            topLine.AddToClassList("chat-horizontal");
            _canvasTitleBtn = new Button(() =>
            {
                _detailTarget = DetailTarget.Thread;
                DrawDetails();
            }) { text = $"💬 {thread.Title}  (点击编辑剧情属性)" };
            _canvasTitleBtn.AddToClassList("chat-canvas-title-btn");
            _canvasTitleBtn.AddToClassList("chat-grow");
            topLine.Add(_canvasTitleBtn);
            _canvasHeader.Add(topLine);

            // Branch Breadcrumb when inside a sub-block!
            if (block != null && FindBlockIndex(thread, block.Id) > 0)
            {
                var (parentBlk, viaLabel) = FindIncomingParentBlock(thread, block.Id);
                if (parentBlk != null)
                {
                    var crumb = new VisualElement();
                    crumb.AddToClassList("chat-breadcrumb-bar");
                    crumb.Add(SmallButton($"← 返回「{parentBlk.Title}」", () =>
                    {
                        _blockId = parentBlk.Id;
                        _messageId = null;
                        _detailTarget = DetailTarget.Thread;
                        DrawCanvas(preserveScroll: false);
                        DrawDetails();
                    }));
                    crumb.Add(new Label($"来源：{viaLabel}") { style = { fontSize = 11, opacity = 0.85f, marginLeft = 4 } });
                    _canvasHeader.Add(crumb);
                }
            }

            // Block tabs
            var blockTabs = new VisualElement();
            blockTabs.AddToClassList("chat-block-tabs");
            foreach (var b in thread.Blocks)
            {
                if (b == null) continue;
                var bId = b.Id;
                var tab = new Button(() =>
                {
                    _blockId = bId;
                    _messageId = null;
                    _detailTarget = DetailTarget.Thread;
                    DrawCanvas(preserveScroll: false);
                    DrawDetails();
                }) { text = $"{b.Title} ({b.Messages.Count})" };
                tab.AddToClassList("chat-block-tab");
                tab.EnableInClassList("chat-block-tab-active", bId == _blockId);
                _blockTabButtons[bId] = tab;
                blockTabs.Add(tab);
            }
            blockTabs.Add(SmallButton("+ 新建块", () =>
            {
                string newId = ChatAssetActions.AddBlock(thread, $"分支 {thread.Blocks.Count}");
                _blockId = newId;
                Refresh();
            }));
            _canvasHeader.Add(blockTabs);

            if (block == null) return;

            // Block Title (edits in-place WITHOUT rebuilding canvas or dropping focus!)
            var blkBar = new VisualElement();
            blkBar.AddToClassList("chat-horizontal");
            blkBar.style.marginBottom = 6;
            int blockIndex = FindBlockIndex(thread, block.Id);
            string currentBlockId = block.Id;
            int currentMsgCount = block.Messages.Count;
            var blkTitleField = new TextField("当前块名称") { style = { flexGrow = 1 } };
            blkTitleField.SetValueWithoutNotify(block.Title);
            blkTitleField.RegisterValueChangedCallback(evt =>
            {
                Edit(thread, $"_blocks.Array.data[{blockIndex}]._title", p => p.stringValue = evt.newValue);
                if (_blockTabButtons.TryGetValue(currentBlockId, out var tabBtn))
                    tabBtn.text = $"{(string.IsNullOrWhiteSpace(evt.newValue) ? currentBlockId : evt.newValue)} ({currentMsgCount})";
            });
            blkBar.Add(blkTitleField);
            if (blockIndex > 0)
            {
                var rmBlkBtn = SmallButton("删除此块", () =>
                {
                    ChatAssetActions.RemoveBlock(thread, currentBlockId);
                    _blockId = thread.Blocks[0].Id;
                    Refresh();
                });
                rmBlkBtn.AddToClassList("chat-danger-btn");
                blkBar.Add(rmBlkBtn);
            }
            _canvasStream.Add(blkBar);

            // WYSIWYG Chat Bubble Stream
            if (block.Messages.Count == 0)
                _canvasStream.Add(Hint("当前块还没有消息。直接在最底部输入栏打字按 Enter，或点「表情 / 图片 / 系统」快速添加！"));

            for (int i = 0; i < block.Messages.Count; i++)
            {
                int idx = i;
                var msg = block.Messages[idx];
                if (msg == null) continue;
                string capturedMsgId = msg.Id;

                DrawEditableBubble(
                    thread,
                    $"_blocks.Array.data[{blockIndex}]._messages.Array.data[{idx}]",
                    msg,
                    idx,
                    block.Messages.Count,
                    onMoveUp: () =>
                    {
                        ChatAssetActions.MoveBlockMessage(thread, currentBlockId, capturedMsgId, idx - 1);
                        Refresh();
                    },
                    onMoveDown: () =>
                    {
                        ChatAssetActions.MoveBlockMessage(thread, currentBlockId, capturedMsgId, idx + 1);
                        Refresh();
                    },
                    onDuplicate: () =>
                    {
                        string newId = ChatAssetActions.DuplicateBlockMessage(thread, currentBlockId, capturedMsgId);
                        if (!string.IsNullOrEmpty(newId))
                        {
                            _messageId = newId;
                            _detailTarget = DetailTarget.Message;
                            _pendingFocusMessageId = newId;
                        }
                        Refresh();
                    },
                    onInsertAfter: () => AddThreadMsg(thread, block, ChatMessageKind.Text, idx + 1, focusNew: true),
                    onDelete: () =>
                    {
                        ChatAssetActions.RemoveBlockMessage(thread, currentBlockId, capturedMsgId);
                        if (_messageId == capturedMsgId)
                        {
                            _messageId = null;
                            _detailTarget = DetailTarget.Thread;
                        }
                        Refresh();
                    });
            }

            // Inline Ending / WaitForReply Branch Card
            DrawBlockEndingCard(thread, block, blockIndex);
        }

        private (ChatBlock parent, string viaLabel) FindIncomingParentBlock(ChatThread thread, string targetBlockId)
        {
            foreach (var b in thread.Blocks)
            {
                if (b == null || b.Id == targetBlockId) continue;
                if (b.EndingKind == ChatBlockEndingKind.JumpToBlock && b.NextBlockId == targetBlockId)
                    return (b, "汇合跳转");
                if (b.EndingKind == ChatBlockEndingKind.WaitForChoice)
                {
                    foreach (var c in b.Choices)
                        if (c != null && c.TargetBlockId == targetBlockId)
                            return (b, $"选项「{c.ButtonLabel}」");
                }
                if (b.EndingKind == ChatBlockEndingKind.WaitForStamp)
                {
                    foreach (var r in b.StampRoutes)
                        if (r != null && r.TargetBlockId == targetBlockId)
                        {
                            string desc = r.MatchMode == ChatStampMatchMode.SpecificStamp && r.Stamp
                                ? $"表情「{r.Stamp.Label}」"
                                : "兜底表情";
                            return (b, desc);
                        }
                }
                if (b.TimeoutSeconds > 0f && b.TimeoutBlockId == targetBlockId)
                    return (b, "超时未回");
            }
            return (thread.Blocks.Count > 0 ? thread.Blocks[0] : null, "主线");
        }

        private void DrawReactionCanvas(ChatReaction reaction)
        {
            var topLine = new VisualElement();
            topLine.AddToClassList("chat-horizontal");
            _canvasTitleBtn = new Button(() =>
            {
                _detailTarget = DetailTarget.Reaction;
                DrawDetails();
            }) { text = $"😊 表情回复：{reaction.Title}  (点击编辑规则属性)" };
            _canvasTitleBtn.AddToClassList("chat-canvas-title-btn");
            _canvasTitleBtn.AddToClassList("chat-grow");
            topLine.Add(_canvasTitleBtn);
            _canvasHeader.Add(topLine);

            // Direct Manual Stamp Trigger Bar right in header!
            var triggerBar = new VisualElement();
            triggerBar.AddToClassList("chat-reaction-trigger-bar");
            triggerBar.Add(new Label("当玩家发送：") { style = { unityFontStyleAndWeight = FontStyle.Bold, marginRight = 4 } });

            bool isFallback = reaction.MatchMode == ChatStampMatchMode.AnyFallback;
            var currentMode = isFallback ? ChatStampMatchMode.AnyFallback : ChatStampMatchMode.SpecificStamp;
            var modePicker = new PopupField<ChatStampMatchMode>(null, SimpleStampModes, currentMode, SimpleStampModeLabel, SimpleStampModeLabel);
            modePicker.style.width = 112;
            modePicker.RegisterValueChangedCallback(evt =>
            {
                Edit(reaction, "_matchMode", p => p.intValue = (int)evt.newValue);
                if (evt.newValue == ChatStampMatchMode.SpecificStamp && !reaction.Stamp)
                {
                    var first = _database.Stamps.FirstOrDefault(s => s);
                    if (first) Edit(reaction, "_stamp", p => p.objectReferenceValue = first);
                }
                Refresh();
            });
            triggerBar.Add(modePicker);

            if (!isFallback)
            {
                if (reaction.Stamp && reaction.Stamp.Sprite)
                {
                    var thumb = new Image { sprite = reaction.Stamp.Sprite, scaleMode = ScaleMode.ScaleToFit };
                    thumb.AddToClassList("chat-stamp-thumb-sm");
                    thumb.style.marginLeft = 6;
                    triggerBar.Add(thumb);
                }

                var picker = StampPicker(null, reaction.Stamp, s =>
                {
                    Edit(reaction, "_matchMode", p => p.intValue = (int)ChatStampMatchMode.SpecificStamp);
                    Edit(reaction, "_stamp", p => p.objectReferenceValue = s);
                    Refresh();
                });
                picker.AddToClassList("chat-grow");
                picker.style.marginLeft = 4;
                triggerBar.Add(picker);
            }
            else
            {
                triggerBar.Add(new Label("（没有专属回复的表情都会走这条）") { style = { fontSize = 11, opacity = 0.78f, marginLeft = 6 } });
            }

            if (reaction.MatchMode == ChatStampMatchMode.CategoryTag)
            {
                var warn = MiniPill($"旧版分类「{reaction.CategoryTag}」，选具体表情即可替换", "chat-pill-warn");
                triggerBar.Add(warn);
            }
            _canvasHeader.Add(triggerBar);

            if (reaction.Replies.Count == 0)
                _canvasStream.Add(Hint("在底部输入栏直接写对方收到此表情后的回复气泡（支持连发文字、回表情或发图片）。"));

            for (int i = 0; i < reaction.Replies.Count; i++)
            {
                int idx = i;
                var msg = reaction.Replies[idx];
                if (msg == null) continue;
                string capturedMsgId = msg.Id;

                DrawEditableBubble(
                    reaction,
                    $"_replies.Array.data[{idx}]",
                    msg,
                    idx,
                    reaction.Replies.Count,
                    onMoveUp: () =>
                    {
                        ChatAssetActions.MoveReactionReply(reaction, capturedMsgId, idx - 1);
                        Refresh();
                    },
                    onMoveDown: () =>
                    {
                        ChatAssetActions.MoveReactionReply(reaction, capturedMsgId, idx + 1);
                        Refresh();
                    },
                    onDuplicate: () =>
                    {
                        string newId = ChatAssetActions.DuplicateReactionReply(reaction, capturedMsgId);
                        if (!string.IsNullOrEmpty(newId))
                        {
                            _messageId = newId;
                            _detailTarget = DetailTarget.Message;
                            _pendingFocusMessageId = newId;
                        }
                        Refresh();
                    },
                    onInsertAfter: () => AddReactionMsg(reaction, ChatMessageKind.Text, idx + 1, focusNew: true),
                    onDelete: () =>
                    {
                        ChatAssetActions.RemoveReactionReply(reaction, capturedMsgId);
                        if (_messageId == capturedMsgId)
                        {
                            _messageId = null;
                            _detailTarget = DetailTarget.Reaction;
                        }
                        Refresh();
                    });
            }
        }

        private void DrawEditableBubble(
            Object asset,
            string propertyPath,
            ChatMessageNode msg,
            int index,
            int total,
            Action onMoveUp,
            Action onMoveDown,
            Action onDuplicate,
            Action onInsertAfter,
            Action onDelete)
        {
            if (msg == null) return;
            string msgId = msg.Id;
            bool isSys = msg.Kind == ChatMessageKind.SystemNotice;
            bool isPlayer = !isSys && msg.Sender != null && msg.Sender.IsPlayer;
            bool isDirect = _channel == null || _channel.Kind == ChatChannelKind.Direct;

            var outer = new VisualElement { userData = msgId };
            outer.AddToClassList(isSys ? "chat-bubble-row-center" : (isPlayer ? "chat-bubble-row-right" : "chat-bubble-row-left"));
            // CRITICAL: SelectMessage only toggles CSS + updates right pane, NEVER destroys DOM!
            outer.RegisterCallback<PointerDownEvent>(_ => SelectMessage(msgId), TrickleDown.TrickleDown);
            outer.RegisterCallback<FocusInEvent>(_ => SelectMessage(msgId));

            var card = new VisualElement();
            card.AddToClassList("chat-editor-bubble");
            card.AddToClassList(isSys ? "chat-editor-bubble-sys" : (isPlayer ? "chat-editor-bubble-self" : "chat-editor-bubble-other"));
            card.EnableInClassList("chat-editor-bubble-selected", _detailTarget == DetailTarget.Message && _messageId == msgId);
            _bubbleCards[msgId] = card;

            // Top mini controls bar
            var bar = new VisualElement();
            bar.AddToClassList("chat-horizontal");
            if (!isSys)
            {
                var sender = msg.Sender;
                var avatarSprite = sender ? sender.DefaultAvatar : null;
                var avBox = new VisualElement();
                avBox.AddToClassList("chat-mini-avatar");
                if (avatarSprite)
                {
                    var img = new Image { sprite = avatarSprite, scaleMode = ScaleMode.ScaleAndCrop };
                    img.style.width = Length.Percent(100);
                    img.style.height = Length.Percent(100);
                    avBox.Add(img);
                }
                else
                {
                    avBox.style.backgroundColor = sender ? sender.AccentColor : Color.gray;
                }
                bar.Add(avBox);

                if (isDirect)
                {
                    // 1-click sender flip in Direct chat (Other <-> Me)!
                    var other = DefaultOtherSender();
                    var me = _database.PlayerContact;
                    string label = sender ? (sender.IsPlayer ? "我 ↔" : $"{sender.DisplayName} ↔") : "默认对方 ↔";
                    var flipBtn = new Button(() =>
                    {
                        var next = isPlayer ? other : me;
                        if (next == null) return;
                        Edit(asset, $"{propertyPath}._sender", p => p.objectReferenceValue = next);
                        Refresh();
                    })
                    {
                        text = label,
                        tooltip = "点击一键切换发送者（对方 ↔ 我）"
                    };
                    flipBtn.AddToClassList("chat-sender-flip-btn");
                    bar.Add(flipBtn);
                }
                else
                {
                    var senderPicker = ContactPicker(null, "选择群成员", msg.Sender, c =>
                    {
                        Edit(asset, $"{propertyPath}._sender", p => p.objectReferenceValue = c);
                        Refresh();
                    });
                    senderPicker.style.minWidth = 96;
                    bar.Add(senderPicker);
                }
            }
            else
            {
                bar.Add(MiniPill("系统提示", "chat-pill-muted"));
            }

            // Compact timing / feel chips (updated in-place when edited in right pane!)
            var chips = new VisualElement();
            chips.AddToClassList("chat-horizontal");
            chips.AddToClassList("chat-grow");
            PopulateBubbleChips(chips, msg, isSys, isPlayer, isDirect);
            _bubbleChipBars[msgId] = chips;
            bar.Add(chips);

            var up = MiniIconBtn("↑", "上移 (Alt+↑)", onMoveUp); up.SetEnabled(index > 0);
            var dn = MiniIconBtn("↓", "下移 (Alt+↓)", onMoveDown); dn.SetEnabled(index < total - 1);
            bar.Add(up);
            bar.Add(dn);
            bar.Add(MiniIconBtn("复", "复制此气泡 (Ctrl+D)", onDuplicate));
            bar.Add(MiniIconBtn("+", "在其后追加一条 (Ctrl+Enter)", onInsertAfter));
            var delBtn = MiniIconBtn("删", "删除此气泡", onDelete);
            delBtn.AddToClassList("chat-danger-btn");
            bar.Add(delBtn);
            card.Add(bar);

            // Body according to Kind
            if (msg.Kind == ChatMessageKind.Stamp)
            {
                var stampRow = new VisualElement();
                stampRow.AddToClassList("chat-horizontal");
                stampRow.style.marginTop = 4;
                if (msg.Stamp && msg.Stamp.Sprite)
                {
                    var img = new Image { sprite = msg.Stamp.Sprite, scaleMode = ScaleMode.ScaleToFit };
                    img.AddToClassList("chat-stamp-thumb");
                    img.style.marginRight = 6;
                    stampRow.Add(img);
                }
                var picker = StampPicker("表情", msg.Stamp, s =>
                {
                    Edit(asset, $"{propertyPath}._stamp", p => p.objectReferenceValue = s);
                    Refresh();
                });
                picker.AddToClassList("chat-grow");
                stampRow.Add(picker);
                card.Add(stampRow);
            }
            else if (msg.Kind == ChatMessageKind.Attachment)
            {
                var title = string.IsNullOrWhiteSpace(msg.Attachment?.Title) ? "(未命名附件)" : msg.Attachment.Title;
                var key = string.IsNullOrWhiteSpace(msg.Attachment?.Key) ? "未填 Key" : msg.Attachment.Key;
                var summary = new Label($"📎 {title}  [{key}]");
                summary.style.unityFontStyleAndWeight = FontStyle.Bold;
                summary.style.marginTop = 2;
                card.Add(summary);
                if (!string.IsNullOrWhiteSpace(msg.Attachment?.Subtitle))
                {
                    var sub = new Label(msg.Attachment.Subtitle);
                    sub.style.fontSize = 11;
                    sub.style.opacity = 0.75f;
                    card.Add(sub);
                }
            }
            else if (msg.Kind == ChatMessageKind.Image)
            {
                var imgField = new ObjectField("图片") { objectType = typeof(Sprite), allowSceneObjects = false };
                imgField.SetValueWithoutNotify(msg.Image);
                imgField.RegisterValueChangedCallback(evt =>
                {
                    Edit(asset, $"{propertyPath}._image", p => p.objectReferenceValue = evt.newValue);
                    Refresh();
                });
                card.Add(imgField);
                if (msg.Image)
                {
                    var preview = new Image { sprite = msg.Image, scaleMode = ScaleMode.ScaleToFit };
                    preview.style.maxHeight = 96;
                    preview.style.marginTop = 4;
                    card.Add(preview);
                }
            }
            else
            {
                var tf = new TextField { multiline = true };
                tf.AddToClassList("chat-bubble-input");
                tf.SetValueWithoutNotify(msg.Text ?? string.Empty);
                tf.RegisterValueChangedCallback(evt =>
                    Edit(asset, $"{propertyPath}._text", p => p.stringValue = evt.newValue));
                tf.RegisterCallback<KeyDownEvent>(evt =>
                {
                    if ((evt.ctrlKey || evt.commandKey) && (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter))
                    {
                        evt.StopPropagation();
                        onInsertAfter();
                    }
                    else if ((evt.ctrlKey || evt.commandKey) && evt.keyCode == KeyCode.D)
                    {
                        evt.StopPropagation();
                        onDuplicate();
                    }
                    else if (evt.altKey && evt.keyCode == KeyCode.UpArrow && index > 0)
                    {
                        evt.StopPropagation();
                        onMoveUp();
                    }
                    else if (evt.altKey && evt.keyCode == KeyCode.DownArrow && index < total - 1)
                    {
                        evt.StopPropagation();
                        onMoveDown();
                    }
                }, TrickleDown.TrickleDown);
                _bubbleTextFields[msgId] = tf;
                card.Add(tf);
            }

            outer.Add(card);
            _canvasStream.Add(outer);
        }

        private void PopulateBubbleChips(VisualElement chips, ChatMessageNode msg, bool isSys, bool isPlayer, bool isDirect)
        {
            chips.Clear();
            chips.Add(MiniPill($"⏱{msg.DelaySeconds:0.#}s", "chat-pill-muted"));
            if (!isSys && !isPlayer && isDirect && msg.ShowTypingIndicator)
                chips.Add(MiniPill("输入中", "chat-pill-auto"));
            if (msg.RecallAfterSeconds > 0f)
                chips.Add(MiniPill($"↩{msg.RecallAfterSeconds:0.#}s撤回", "chat-pill-warn"));
            if (msg.Effects != null && msg.Effects.Count > 0)
                chips.Add(MiniPill($"✦×{msg.Effects.Count}", "chat-pill-branch"));
        }

        private void RefreshBubbleChipsInPlace(ChatMessageNode msg)
        {
            if (msg == null || !_bubbleChipBars.TryGetValue(msg.Id, out var chips))
                return;
            bool isSys = msg.Kind == ChatMessageKind.SystemNotice;
            bool isPlayer = !isSys && msg.Sender != null && msg.Sender.IsPlayer;
            bool isDirect = _channel == null || _channel.Kind == ChatChannelKind.Direct;
            PopulateBubbleChips(chips, msg, isSys, isPlayer, isDirect);
        }

        // ==================== BOTTOM CHAT-LIKE COMPOSER ====================

        private void DrawComposer()
        {
            _canvasComposer.Clear();

            // 1. Sender pills + Quick insert buttons
            var topRow = new VisualElement();
            topRow.AddToClassList("chat-composer-sender-bar");

            var senders = GetComposerSenders();
            if (_composerSender == null || !senders.Contains(_composerSender))
                _composerSender = senders.Count > 0 ? senders[0] : DefaultOtherSender();

            foreach (var c in senders)
            {
                if (!c) continue;
                var captured = c;
                var pill = new Button(() =>
                {
                    _composerSender = captured;
                    DrawComposer();
                    _composerInput?.Focus();
                }) { text = captured.IsPlayer ? "我" : captured.DisplayName };
                pill.AddToClassList("chat-sender-pill");
                pill.EnableInClassList("chat-sender-pill-active", _composerSender == captured);
                topRow.Add(pill);
            }

            var spacer = new VisualElement();
            spacer.AddToClassList("chat-grow");
            topRow.Add(spacer);

            var stampToggle = SmallButton(_composerStampDrawerOpen ? "😊 收起表情" : "😊 表情", () =>
            {
                _composerStampDrawerOpen = !_composerStampDrawerOpen;
                DrawComposer();
            });
            topRow.Add(stampToggle);

            topRow.Add(SmallButton("🖼 图片", () => AppendQuickMessage(ChatMessageKind.Image)));
            topRow.Add(SmallButton("📎 附件", () => AppendQuickMessage(ChatMessageKind.Attachment)));
            if (_thread != null && _reaction == null)
                topRow.Add(SmallButton("⚙ 系统", () => AppendQuickMessage(ChatMessageKind.SystemNotice)));

            _canvasComposer.Add(topRow);

            // 2. Collapsible visual sticker picker drawer (1 click sends sticker bubble!)
            if (_composerStampDrawerOpen)
            {
                var drawer = new ScrollView();
                drawer.AddToClassList("chat-composer-stamp-drawer");
                var grid = new VisualElement();
                grid.AddToClassList("chat-stamp-grid");
                if (_database.Stamps.Count == 0)
                {
                    grid.Add(Hint("表情库为空，请在左栏「表情库」新建。"));
                }
                else
                {
                    foreach (var st in _database.Stamps)
                    {
                        if (!st) continue;
                        var captured = st;
                        var btn = new Button(() =>
                        {
                            AppendQuickMessage(ChatMessageKind.Stamp, initialStamp: captured);
                            _composerStampDrawerOpen = false;
                        }) { tooltip = $"作为「{_composerSender?.DisplayName ?? "对方"}」发送表情：{captured.Label}" };
                        btn.AddToClassList("chat-composer-stamp-btn");
                        if (captured.Sprite)
                        {
                            var img = new Image { sprite = captured.Sprite, scaleMode = ScaleMode.ScaleToFit };
                            img.style.width = 30;
                            img.style.height = 30;
                            btn.Add(img);
                        }
                        var lbl = new Label(captured.Label);
                        lbl.style.fontSize = 10;
                        lbl.style.overflow = Overflow.Hidden;
                        lbl.style.textOverflow = TextOverflow.Ellipsis;
                        btn.Add(lbl);
                        grid.Add(btn);
                    }
                }
                drawer.Add(grid);
                _canvasComposer.Add(drawer);
            }

            // 3. Input box + Send button (Enter sends immediately, Shift+Enter newline!)
            var inputRow = new VisualElement();
            inputRow.AddToClassList("chat-horizontal");

            _composerInput = new TextField { multiline = true };
            _composerInput.AddToClassList("chat-composer-input");
            _composerInput.tooltip = "输入台词，按 Enter 直接发成一条气泡（Shift+Enter 换行）";
            _composerInput.RegisterCallback<KeyDownEvent>(evt =>
            {
                if ((evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter) && !evt.shiftKey)
                {
                    evt.StopPropagation();
                    evt.StopImmediatePropagation();
                    SubmitComposerText();
                }
            }, TrickleDown.TrickleDown);
            inputRow.Add(_composerInput);

            var sendBtn = new Button(SubmitComposerText) { text = "发送 ↵" };
            sendBtn.AddToClassList("chat-composer-send-btn");
            inputRow.Add(sendBtn);

            _canvasComposer.Add(inputRow);
        }

        private List<ChatContact> GetComposerSenders()
        {
            var list = new List<ChatContact>();
            if (_channel != null && _channel.Kind == ChatChannelKind.Group)
            {
                foreach (var m in _channel.Members)
                    if (m && !list.Contains(m)) list.Add(m);
            }
            else
            {
                var other = DefaultOtherSender();
                if (other) list.Add(other);
                if (_database.PlayerContact && !list.Contains(_database.PlayerContact))
                    list.Add(_database.PlayerContact);
            }

            if (list.Count == 0 && _database)
                list.AddRange(_database.Contacts.Where(c => c));

            return list;
        }

        private void SubmitComposerText()
        {
            if (_composerInput == null) return;
            string text = _composerInput.value?.TrimEnd('\r', '\n');
            if (string.IsNullOrWhiteSpace(text)) return;

            _composerInput.SetValueWithoutNotify(string.Empty);
            AppendQuickMessage(ChatMessageKind.Text, initialText: text, keepFocusInComposer: true);
        }

        private void AppendQuickMessage(ChatMessageKind kind, string initialText = null, ChatStamp initialStamp = null, bool keepFocusInComposer = false)
        {
            var sender = kind == ChatMessageKind.SystemNotice ? null : (_composerSender ?? DefaultOtherSender());
            string newId = null;

            if (_reaction != null)
            {
                newId = ChatAssetActions.InsertReactionReply(_reaction, _reaction.Replies.Count, sender, kind, initialText, initialStamp);
            }
            else if (_thread != null)
            {
                var block = _thread.FindBlock(_blockId);
                if (block != null)
                    newId = ChatAssetActions.InsertBlockMessage(_thread, block.Id, block.Messages.Count, sender, kind, initialText, initialStamp);
            }

            if (string.IsNullOrEmpty(newId)) return;

            _messageId = newId;
            _detailTarget = DetailTarget.Message;
            _pendingScrollToBottom = true;
            _pendingFocusComposer = keepFocusInComposer;
            _pendingFocusMessageId = !keepFocusInComposer && kind == ChatMessageKind.Text ? newId : null;
            Refresh();
        }

        // ==================== BLOCK ENDING CARD (INLINE CHOICE & SIMPLE STAMP ROUTES) ====================

        private void DrawBlockEndingCard(ChatThread thread, ChatBlock block, int blockIndex)
        {
            string blkPath = $"_blocks.Array.data[{blockIndex}]";
            var card = new VisualElement();
            card.AddToClassList("chat-ending-card");

            var header = new VisualElement();
            header.AddToClassList("chat-horizontal");
            var title = new Label("块结尾 / 玩家交互节点");
            title.AddToClassList("chat-detail-title");
            title.style.marginTop = 0;
            title.AddToClassList("chat-grow");
            header.Add(title);

            var endingPicker = new PopupField<ChatBlockEndingKind>(null, EndingKinds, block.EndingKind, EndingLabel, EndingLabel);
            endingPicker.style.minWidth = 155;
            endingPicker.RegisterValueChangedCallback(evt =>
            {
                Edit(thread, $"{blkPath}._endingKind", p => p.intValue = (int)evt.newValue);
                Refresh();
            });
            header.Add(endingPicker);
            card.Add(header);

            switch (block.EndingKind)
            {
                case ChatBlockEndingKind.JumpToBlock:
                    card.Add(BlockTargetPicker(thread, "跳转到块 (汇合)", block.NextBlockId, v =>
                        Edit(thread, $"{blkPath}._nextBlockId", p => p.stringValue = v)));
                    break;

                case ChatBlockEndingKind.JumpToThread:
                    card.Add(ThreadTargetPicker("串联下一剧情", block.NextThreadId, v =>
                        Edit(thread, $"{blkPath}._nextThreadId", p => p.stringValue = v)));
                    break;

                case ChatBlockEndingKind.WaitForChoice:
                    for (int i = 0; i < block.Choices.Count; i++)
                    {
                        int cIdx = i;
                        var opt = block.Choices[cIdx];
                        string cPath = $"{blkPath}._choices.Array.data[{cIdx}]";
                        var row = new VisualElement();
                        row.AddToClassList("chat-branch-row");
                        row.EnableInClassList("chat-selected", _detailTarget == DetailTarget.Choice && _selectedChoiceIndex == cIdx);

                        row.Add(new Label($"{cIdx + 1}.") { style = { width = 18, unityFontStyleAndWeight = FontStyle.Bold } });

                        // Inline editable option text!
                        var optField = new TextField();
                        optField.AddToClassList("chat-grow");
                        optField.SetValueWithoutNotify(opt.ButtonLabel ?? string.Empty);
                        optField.RegisterValueChangedCallback(evt =>
                            Edit(thread, $"{cPath}._buttonLabel", p => p.stringValue = evt.newValue));
                        optField.RegisterCallback<FocusInEvent>(_ =>
                        {
                            _selectedChoiceIndex = cIdx;
                            _detailTarget = DetailTarget.Choice;
                            DrawDetails();
                        });
                        row.Add(optField);

                        var targetBlk = thread.FindBlock(opt.TargetBlockId);
                        var jumpBtn = SmallButton(targetBlk != null ? $"进入「{targetBlk.Title}」→" : "结束", () =>
                        {
                            if (targetBlk != null)
                            {
                                _blockId = targetBlk.Id;
                                _messageId = null;
                                _detailTarget = DetailTarget.Thread;
                                DrawCanvas(preserveScroll: false);
                                DrawDetails();
                            }
                        });
                        jumpBtn.SetEnabled(targetBlk != null);
                        row.Add(jumpBtn);

                        row.Add(MiniIconBtn("⚙", "编辑此选项的条件/效果器", () =>
                        {
                            _selectedChoiceIndex = cIdx;
                            _detailTarget = DetailTarget.Choice;
                            if (!_detailsVisible) { _detailsVisible = true; ApplyDetailsVisibility(); _detailsToggleBtn?.SetValueWithoutNotify(true); }
                            DrawDetails();
                        }));

                        var rmBtn = MiniIconBtn("删", "移除选项", () =>
                        {
                            ChatAssetActions.RemoveChoice(thread, block.Id, cIdx);
                            _selectedChoiceIndex = -1;
                            Refresh();
                        });
                        rmBtn.AddToClassList("chat-danger-btn");
                        row.Add(rmBtn);
                        card.Add(row);
                    }

                    card.Add(SmallButton("+ 添加文字选项 (自动建分支块)", () =>
                    {
                        ChatAssetActions.AddChoice(thread, block.Id, $"选项 {block.Choices.Count + 1}", autoCreateTargetBlock: true);
                        var refreshedBlk = thread.FindBlock(block.Id);
                        _selectedChoiceIndex = refreshedBlk != null ? refreshedBlk.Choices.Count - 1 : -1;
                        _detailTarget = DetailTarget.Choice;
                        Refresh();
                    }));
                    DrawTimeoutRow(card, thread, block, blkPath);
                    break;

                case ChatBlockEndingKind.WaitForStamp:
                    for (int i = 0; i < block.StampRoutes.Count; i++)
                    {
                        int rIdx = i;
                        var route = block.StampRoutes[rIdx];
                        string rPath = $"{blkPath}._stampRoutes.Array.data[{rIdx}]";
                        var row = new VisualElement();
                        row.AddToClassList("chat-branch-row");
                        row.EnableInClassList("chat-selected", _detailTarget == DetailTarget.StampRoute && _selectedRouteIndex == rIdx);

                        bool isFallback = route.MatchMode == ChatStampMatchMode.AnyFallback;
                        if (!isFallback && route.Stamp && route.Stamp.Sprite)
                        {
                            var img = new Image { sprite = route.Stamp.Sprite, scaleMode = ScaleMode.ScaleToFit };
                            img.AddToClassList("chat-stamp-thumb-sm");
                            row.Add(img);
                        }

                        if (!isFallback)
                        {
                            var picker = StampPicker(null, route.Stamp, s =>
                            {
                                Edit(thread, $"{rPath}._matchMode", p => p.intValue = (int)ChatStampMatchMode.SpecificStamp);
                                Edit(thread, $"{rPath}._stamp", p => p.objectReferenceValue = s);
                                if (s) Edit(thread, $"{rPath}._label", p => p.stringValue = s.Label);
                                Refresh();
                            });
                            picker.AddToClassList("chat-grow");
                            row.Add(picker);
                        }
                        else
                        {
                            var lbl = new Label("任意其他表情 (兜底)");
                            lbl.AddToClassList("chat-grow");
                            lbl.style.unityFontStyleAndWeight = FontStyle.Bold;
                            row.Add(lbl);
                        }

                        var targetBlk = thread.FindBlock(route.TargetBlockId);
                        var jumpBtn = SmallButton(targetBlk != null ? $"进入「{targetBlk.Title}」→" : "结束", () =>
                        {
                            if (targetBlk != null)
                            {
                                _blockId = targetBlk.Id;
                                _messageId = null;
                                _detailTarget = DetailTarget.Thread;
                                DrawCanvas(preserveScroll: false);
                                DrawDetails();
                            }
                        });
                        jumpBtn.SetEnabled(targetBlk != null);
                        row.Add(jumpBtn);

                        row.Add(MiniIconBtn("⚙", "编辑此分支的效果器", () =>
                        {
                            _selectedRouteIndex = rIdx;
                            _detailTarget = DetailTarget.StampRoute;
                            if (!_detailsVisible) { _detailsVisible = true; ApplyDetailsVisibility(); _detailsToggleBtn?.SetValueWithoutNotify(true); }
                            DrawDetails();
                        }));

                        var rmBtn = MiniIconBtn("删", "移除分支", () =>
                        {
                            ChatAssetActions.RemoveStampRoute(thread, block.Id, rIdx);
                            _selectedRouteIndex = -1;
                            Refresh();
                        });
                        rmBtn.AddToClassList("chat-danger-btn");
                        row.Add(rmBtn);
                        card.Add(row);
                    }

                    var addRouteRow = new VisualElement();
                    addRouteRow.AddToClassList("chat-horizontal");
                    addRouteRow.style.marginTop = 4;
                    addRouteRow.Add(SmallButton("+ 指定表情分支", () =>
                    {
                        var defaultSt = _database.Stamps.FirstOrDefault(s => s);
                        ChatAssetActions.AddStampRoute(thread, block.Id, defaultSt ? defaultSt.Label : "指定表情", ChatStampMatchMode.SpecificStamp, true, defaultSt);
                        var refreshedBlk = thread.FindBlock(block.Id);
                        _selectedRouteIndex = refreshedBlk != null ? refreshedBlk.StampRoutes.Count - 1 : -1;
                        _detailTarget = DetailTarget.StampRoute;
                        Refresh();
                    }));
                    addRouteRow.Add(SmallButton("+ 任意兜底分支", () =>
                    {
                        ChatAssetActions.AddStampRoute(thread, block.Id, "默认回应", ChatStampMatchMode.AnyFallback, true);
                        var refreshedBlk = thread.FindBlock(block.Id);
                        _selectedRouteIndex = refreshedBlk != null ? refreshedBlk.StampRoutes.Count - 1 : -1;
                        _detailTarget = DetailTarget.StampRoute;
                        Refresh();
                    }));
                    card.Add(addRouteRow);
                    DrawTimeoutRow(card, thread, block, blkPath);
                    break;
            }

            _canvasStream.Add(card);
        }

        private void DrawTimeoutRow(VisualElement parent, ChatThread thread, ChatBlock block, string blkPath)
        {
            var fold = new Foldout { text = "已读不回超时追问 (可选)", value = block.TimeoutSeconds > 0f };
            var targetPicker = BlockTargetPicker(thread, "超时跳转块", block.TimeoutBlockId, v =>
                Edit(thread, $"{blkPath}._timeoutBlockId", p => p.stringValue = v));
            targetPicker.style.display = block.TimeoutSeconds > 0f ? DisplayStyle.Flex : DisplayStyle.None;

            var sec = new FloatField("超时秒数 (0=关闭)");
            sec.SetValueWithoutNotify(block.TimeoutSeconds);
            sec.RegisterValueChangedCallback(evt =>
            {
                float val = Mathf.Max(0f, evt.newValue);
                Edit(thread, $"{blkPath}._timeoutSeconds", p => p.floatValue = val);
                targetPicker.style.display = val > 0f ? DisplayStyle.Flex : DisplayStyle.None;
            });
            fold.Add(sec);
            fold.Add(targetPicker);
            parent.Add(fold);
        }

        private void AddThreadMsg(ChatThread thread, ChatBlock block, ChatMessageKind kind, int insertIndex = -1, bool focusNew = false)
        {
            if (!thread || block == null) return;
            var defaultSender = _composerSender ?? DefaultOtherSender();
            int idx = insertIndex >= 0 ? insertIndex : block.Messages.Count;
            string id = ChatAssetActions.InsertBlockMessage(thread, block.Id, idx, defaultSender, kind);
            _messageId = id;
            _detailTarget = DetailTarget.Message;
            if (focusNew) _pendingFocusMessageId = id;
            Refresh();
        }

        private void AddReactionMsg(ChatReaction reaction, ChatMessageKind kind, int insertIndex = -1, bool focusNew = false)
        {
            if (!reaction) return;
            var defaultSender = _composerSender ?? DefaultOtherSender();
            int idx = insertIndex >= 0 ? insertIndex : reaction.Replies.Count;
            string id = ChatAssetActions.InsertReactionReply(reaction, idx, defaultSender, kind);
            _messageId = id;
            _detailTarget = DetailTarget.Message;
            if (focusNew) _pendingFocusMessageId = id;
            Refresh();
        }

        private void SelectChannel(ChatChannel ch)
        {
            _channel = ch;
            _composerSender = DefaultOtherSender();
            _thread = _database.Threads.FirstOrDefault(t => t && t.Channel == ch);
            _reaction = null;
            _blockId = _thread && _thread.Blocks.Count > 0 ? _thread.Blocks[0].Id : "root";
            _messageId = null;
            _detailTarget = DetailTarget.Channel;
            Refresh();
        }

        private void SelectThread(ChatThread t)
        {
            _thread = t;
            _reaction = null;
            if (t && t.Channel) _channel = t.Channel;
            _composerSender = DefaultOtherSender();
            _blockId = t && t.Blocks.Count > 0 ? t.Blocks[0].Id : "root";
            _messageId = null;
            _detailTarget = DetailTarget.Thread;
            Refresh();
        }

        private void SelectReaction(ChatReaction r)
        {
            _reaction = r;
            _thread = null;
            if (r && r.Channel) _channel = r.Channel;
            _composerSender = DefaultOtherSender();
            _messageId = null;
            _detailTarget = DetailTarget.Reaction;
            Refresh();
        }

        private void SelectMessage(string msgId)
        {
            if (_detailTarget == DetailTarget.Message && _messageId == msgId)
                return;
            _messageId = msgId;
            _detailTarget = DetailTarget.Message;

            // Update visual highlight in-place — NEVER rebuild _canvasStream here!
            foreach (var kv in _bubbleCards)
                kv.Value.EnableInClassList("chat-editor-bubble-selected", kv.Key == msgId);

            DrawDetails();
        }

        private void Edit(Object target, string path, Action<SerializedProperty> change)
        {
            if (!target) return;
            using var so = new SerializedObject(target);
            var prop = so.FindProperty(path);
            if (prop == null) return;
            change(prop);
            if (!so.ApplyModifiedProperties()) return;
            QueueSave(target);
        }

        private void QueueSave(params Object[] assets)
        {
            foreach (var a in assets)
                if (a && EditorUtility.IsDirty(a))
                    _dirtyAssets.Add(a);
            if (_dirtyAssets.Count == 0) return;

            _scheduledSave?.Pause();
            _scheduledSave = rootVisualElement.schedule.Execute(SaveEdits).StartingIn(400);
        }

        private void SaveEdits()
        {
            _scheduledSave?.Pause();
            _scheduledSave = null;
            foreach (var a in _dirtyAssets)
                if (a && AssetDatabase.Contains(a))
                    AssetDatabase.SaveAssetIfDirty(a);
            _dirtyAssets.Clear();
        }

        private void OnUndoRedo()
        {
            QueueSave(_database, _channel, _contact, _stamp, _thread, _reaction);
            Refresh();
        }

        private bool MatchesThreadSearch(ChatThread t)
        {
            if (string.IsNullOrEmpty(_searchQuery)) return true;
            if (t.Title.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (t.GroupTag.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            foreach (var b in t.Blocks)
                if (b != null && b.Messages.Any(m => m != null && !string.IsNullOrEmpty(m.Text) && m.Text.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) >= 0))
                    return true;
            return false;
        }

        private bool MatchesReactionSearch(ChatReaction r)
        {
            if (string.IsNullOrEmpty(_searchQuery)) return true;
            if (r.Title.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (r.Stamp && r.Stamp.Label.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return r.Replies.Any(m => m != null && !string.IsNullOrEmpty(m.Text) && m.Text.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static int FindBlockIndex(ChatThread t, string blockId)
        {
            if (!t) return -1;
            for (int i = 0; i < t.Blocks.Count; i++)
                if (t.Blocks[i] != null && t.Blocks[i].Id == blockId)
                    return i;
            return -1;
        }

        private static VisualElement Panel(float minWidth)
        {
            var v = new VisualElement();
            v.AddToClassList("chat-panel");
            v.style.minWidth = minWidth;
            return v;
        }

        private static VisualElement Header(Label lbl)
        {
            var h = new VisualElement();
            h.AddToClassList("chat-header");
            lbl.AddToClassList("chat-header-title");
            h.Add(lbl);
            return h;
        }

        private static Label Hint(string text)
        {
            var l = new Label(text);
            l.AddToClassList("chat-hint");
            return l;
        }

        private static Label DetailTitle(string text)
        {
            var l = new Label(text);
            l.AddToClassList("chat-detail-title");
            return l;
        }

        private static Button SmallButton(string text, Action onClick)
        {
            var b = new Button(onClick) { text = text };
            b.AddToClassList("chat-small-btn");
            return b;
        }

        private static Button MiniIconBtn(string text, string tooltip, Action onClick)
        {
            var b = new Button(onClick) { text = text, tooltip = tooltip };
            b.AddToClassList("chat-mini-btn");
            return b;
        }

        private static Label MiniPill(string text, string cls)
        {
            var l = new Label(text);
            l.AddToClassList("chat-pill");
            l.AddToClassList(cls);
            return l;
        }

        private static string EndingLabel(ChatBlockEndingKind k) => k switch
        {
            ChatBlockEndingKind.EndThread => "结束本次剧情",
            ChatBlockEndingKind.JumpToBlock => "跳转到指定块 (汇合)",
            ChatBlockEndingKind.JumpToThread => "串联下一段剧情",
            ChatBlockEndingKind.WaitForChoice => "等待 3选1 文字选项",
            ChatBlockEndingKind.WaitForStamp => "等待表情包回复",
            _ => k.ToString()
        };

        private static string SimpleStampModeLabel(ChatStampMatchMode m) => m switch
        {
            ChatStampMatchMode.SpecificStamp => "指定表情",
            _ => "任意表情兜底"
        };
    }
}
