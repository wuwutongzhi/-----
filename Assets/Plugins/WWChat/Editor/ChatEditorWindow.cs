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
        private enum LeftTab { Channels, Contacts, Stamps }
        private enum DetailTarget { None, Channel, Contact, Stamp, Thread, Reaction, Message, Choice, StampRoute }

        private static readonly string[] SuggestedStampCategories =
        {
            "肯定", "夸夸", "撒娇", "敷衍", "道歉", "表白", "日常", "特殊"
        };

        private static readonly List<ChatMessageKind> MessageKinds = new()
        {
            ChatMessageKind.Text, ChatMessageKind.Stamp, ChatMessageKind.Image, ChatMessageKind.SystemNotice
        };

        private static readonly List<ChatBlockEndingKind> EndingKinds = new()
        {
            ChatBlockEndingKind.EndThread,
            ChatBlockEndingKind.WaitForChoice,
            ChatBlockEndingKind.WaitForStamp,
            ChatBlockEndingKind.JumpToBlock,
            ChatBlockEndingKind.JumpToThread
        };

        private static readonly List<ChatStampMatchMode> StampMatchModes = new()
        {
            ChatStampMatchMode.SpecificStamp,
            ChatStampMatchMode.CategoryTag,
            ChatStampMatchMode.AnyFallback
        };

        private static string DatabasePref => "WWChat.Database." + Application.dataPath;

        [SerializeField] private ChatDatabase _database;
        [SerializeField] private LeftTab _leftTab = LeftTab.Channels;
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

        private readonly HashSet<Object> _dirtyAssets = new();
        private IVisualElementScheduledItem _scheduledSave;
        private ObjectField _databaseField;
        private ToolbarButton _previewToggleBtn;
        private VisualElement _editContainer;
        private VisualElement _previewContainer;
        private VisualElement _validationBanner;
        private VisualElement _leftTabBar;
        private ScrollView _leftList;
        private ScrollView _directoryList;
        private VisualElement _canvasHeader;
        private ScrollView _canvasStream;
        private ScrollView _detailsScroll;
        private string _searchQuery = string.Empty;

        [MenuItem("Tools/WWChat/聊天编辑器")]
        public static void Open() => Open(Selection.activeObject as ChatDatabase);

        public static void Open(ChatDatabase database)
        {
            var win = GetWindow<ChatEditorWindow>();
            win.titleContent = new GUIContent("WWChat Studio");
            win.minSize = new Vector2(1040, 560);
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
            var outerLeft = new TwoPaneSplitView(0, 206, TwoPaneSplitViewOrientation.Horizontal) { viewDataKey = "wwchat-split-left" };
            outerLeft.AddToClassList("chat-grow");

            var midRight = new TwoPaneSplitView(1, 318, TwoPaneSplitViewOrientation.Horizontal) { viewDataKey = "wwchat-split-right" };
            var dirCanvas = new TwoPaneSplitView(0, 232, TwoPaneSplitViewOrientation.Horizontal) { viewDataKey = "wwchat-split-dir" };

            outerLeft.Add(BuildLeftAssetsPane());
            outerLeft.Add(midRight);
            midRight.Add(dirCanvas);
            midRight.Add(BuildDetailsPane());
            dirCanvas.Add(BuildDirectoryPane());
            dirCanvas.Add(BuildCanvasPane());

            return outerLeft;
        }

        private VisualElement BuildLeftAssetsPane()
        {
            var pane = Panel(170);
            _leftTabBar = new VisualElement();
            _leftTabBar.AddToClassList("chat-tab-bar");
            pane.Add(_leftTabBar);

            _leftList = new ScrollView();
            _leftList.AddToClassList("chat-grow");
            pane.Add(_leftList);
            return pane;
        }

        private VisualElement BuildDirectoryPane()
        {
            var pane = Panel(200);
            var header = Header(new Label("剧情 & 表情反应"));
            pane.Add(header);

            var search = new ToolbarSearchField { tooltip = "搜索剧情、标签或聊天气泡正文" };
            search.style.width = StyleKeyword.Auto;
            search.SetValueWithoutNotify(_searchQuery);
            search.RegisterValueChangedCallback(evt =>
            {
                _searchQuery = evt.newValue.Trim();
                DrawDirectory();
            });
            pane.Add(search);

            _directoryList = new ScrollView();
            _directoryList.AddToClassList("chat-grow");
            pane.Add(_directoryList);
            return pane;
        }

        private VisualElement BuildCanvasPane()
        {
            var pane = Panel(300);
            _canvasHeader = new VisualElement();
            _canvasHeader.AddToClassList("chat-canvas-header");
            pane.Add(_canvasHeader);

            _canvasStream = new ScrollView();
            _canvasStream.AddToClassList("chat-grow");
            _canvasStream.AddToClassList("chat-stream-bg");
            pane.Add(_canvasStream);
            return pane;
        }

        private VisualElement BuildDetailsPane()
        {
            var pane = Panel(270);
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

            if (_isLivePreviewing)
            {
                DrawLivePreview();
                return;
            }

            SanitizeSelections();
            DrawLeftAssets();
            DrawDirectory();
            DrawCanvas();
            DrawDetails();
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

        private void DrawLeftAssets()
        {
            _leftTabBar.Clear();
            _leftList.Clear();

            AddLeftTabButton("频道", LeftTab.Channels);
            AddLeftTabButton("联系人", LeftTab.Contacts);
            AddLeftTabButton("贴纸库", LeftTab.Stamps);

            if (!_database)
            {
                _leftList.Add(Hint("选择或新建一个聊天库，也可以通过菜单「Tools → WWChat → 创建示例聊天库」一键体验。"));
                return;
            }

            switch (_leftTab)
            {
                case LeftTab.Channels:
                    DrawChannelListLeft();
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

        private void DrawChannelListLeft()
        {
            var actions = new VisualElement();
            actions.AddToClassList("chat-horizontal");
            actions.style.marginBottom = 4;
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

            foreach (var ch in _database.Channels)
            {
                if (!ch) continue;
                var row = new Button(() => SelectChannel(ch));
                row.AddToClassList("chat-list-row");
                row.EnableInClassList("chat-selected", _channel == ch);

                var dot = new VisualElement();
                dot.AddToClassList("chat-dot");
                dot.style.backgroundColor = ch.Kind == ChatChannelKind.Group
                    ? new Color(0.45f, 0.72f, 0.96f)
                    : (ch.PrimaryContact ? ch.PrimaryContact.AccentColor : Color.gray);
                row.Add(dot);

                string prefix = ch.Kind == ChatChannelKind.Group ? "[群] " : string.Empty;
                var lbl = new Label(prefix + ch.DisplayTitle);
                lbl.AddToClassList("chat-grow");
                lbl.style.overflow = Overflow.Hidden;
                lbl.style.textOverflow = TextOverflow.Ellipsis;
                row.Add(lbl);

                int count = _database.Threads.Count(t => t && t.Channel == ch) +
                            _database.Reactions.Count(r => r && r.Channel == ch);
                row.Add(MiniPill(count.ToString(), "chat-pill-muted"));
                _leftList.Add(row);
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
                var row = new Button(() =>
                {
                    _contact = c;
                    _detailTarget = DetailTarget.Contact;
                    Refresh();
                });
                row.AddToClassList("chat-list-row");
                row.EnableInClassList("chat-selected", _detailTarget == DetailTarget.Contact && _contact == c);

                var dot = new VisualElement();
                dot.AddToClassList("chat-dot");
                dot.style.backgroundColor = c.AccentColor;
                row.Add(dot);

                var lbl = new Label(c.DisplayName + (c.IsPlayer ? " (我)" : ""));
                lbl.AddToClassList("chat-grow");
                row.Add(lbl);
                _leftList.Add(row);
            }
        }

        private void DrawStampGridLeft()
        {
            var addBtn = SmallButton("+ 新建表情贴纸", () =>
            {
                var s = ChatAssetActions.CreateStamp(_database, "新表情", "肯定");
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
                var card = new Button(() =>
                {
                    _stamp = s;
                    _detailTarget = DetailTarget.Stamp;
                    Refresh();
                });
                card.AddToClassList("chat-stamp-card");
                card.EnableInClassList("chat-selected", _detailTarget == DetailTarget.Stamp && _stamp == s);

                if (s.Sprite)
                {
                    var img = new Image { sprite = s.Sprite, scaleMode = ScaleMode.ScaleToFit };
                    img.AddToClassList("chat-stamp-thumb");
                    card.Add(img);
                }

                var nameLbl = new Label(s.Label);
                nameLbl.AddToClassList("chat-stamp-card-name");
                card.Add(nameLbl);

                string tagText = s.UnlockedByDefault ? s.CategoryTag : $"🔒{s.CategoryTag}";
                card.Add(MiniPill(tagText, "chat-pill-tag"));
                grid.Add(card);
            }
            _leftList.Add(grid);
        }

        private void DrawDirectory()
        {
            _directoryList.Clear();
            if (!_database || !_channel)
            {
                _directoryList.Add(Hint("请先在左栏选择一个私聊或群聊频道。"));
                return;
            }

            // Section 1: Active Threads (JINE-style scripted flows)
            var tHeader = Header(new Label("主动剧情流 (Threads)"));
            tHeader.Add(SmallButton("+ 剧情", () =>
            {
                var t = ChatAssetActions.CreateThread(_database, _channel, "新聊天剧情", autoDeliver: false);
                SelectThread(t);
            }));
            _directoryList.Add(tHeader);

            var threads = _database.Threads
                .Where(t => t && t.Channel == _channel && MatchesThreadSearch(t))
                .OrderByDescending(t => t.Priority)
                .ToList();

            if (threads.Count == 0)
                _directoryList.Add(Hint("暂无剧情，点「+ 剧情」创建。"));

            foreach (var t in threads)
            {
                var row = new VisualElement();
                row.AddToClassList("chat-horizontal");
                row.style.marginBottom = 2;

                var btn = new Button(() => SelectThread(t));
                btn.AddToClassList("chat-list-row");
                btn.AddToClassList("chat-grow");
                btn.EnableInClassList("chat-selected", _thread == t && _reaction == null);

                var lbl = new Label(t.Title);
                lbl.AddToClassList("chat-grow");
                lbl.style.overflow = Overflow.Hidden;
                lbl.style.textOverflow = TextOverflow.Ellipsis;
                btn.Add(lbl);

                if (t.AutoDeliverWhenEligible)
                    btn.Add(MiniPill("推送", "chat-pill-auto"));
                if (t.Blocks.Count > 1)
                    btn.Add(MiniPill($"{t.Blocks.Count}块", "chat-pill-branch"));
                row.Add(btn);

                row.Add(MiniIconBtn("复", "复制剧情", () =>
                {
                    var copy = ChatAssetActions.DuplicateThread(_database, t);
                    if (copy) SelectThread(copy);
                }));
                row.Add(MiniIconBtn("删", "删除剧情", () =>
                {
                    if (_thread == t) _thread = null;
                    ChatAssetActions.RemoveThread(_database, t);
                    Refresh();
                }));
                _directoryList.Add(row);
            }

            // Section 2: Free Stamp Reactions (Minamisan-style)
            var rHeader = Header(new Label("自由表情反应 (Reactions)"));
            rHeader.style.marginTop = 10;
            rHeader.Add(SmallButton("+ 反应", () =>
            {
                var r = ChatAssetActions.CreateReaction(_database, _channel, "新表情反应");
                SelectReaction(r);
            }));
            _directoryList.Add(rHeader);

            var reactions = _database.Reactions
                .Where(r => r && r.Channel == _channel && MatchesReactionSearch(r))
                .OrderByDescending(r => r.Priority)
                .ToList();

            if (reactions.Count == 0)
                _directoryList.Add(Hint("玩家空闲时发贴纸会匹配这里的反应池。"));

            foreach (var r in reactions)
            {
                var row = new VisualElement();
                row.AddToClassList("chat-horizontal");
                row.style.marginBottom = 2;

                var btn = new Button(() => SelectReaction(r));
                btn.AddToClassList("chat-list-row");
                btn.AddToClassList("chat-grow");
                btn.EnableInClassList("chat-selected", _reaction == r);

                var lbl = new Label(r.Title);
                lbl.AddToClassList("chat-grow");
                lbl.style.overflow = Overflow.Hidden;
                lbl.style.textOverflow = TextOverflow.Ellipsis;
                btn.Add(lbl);

                string badge = r.MatchMode switch
                {
                    ChatStampMatchMode.SpecificStamp => r.Stamp ? r.Stamp.Label : "未选贴纸",
                    ChatStampMatchMode.CategoryTag => $"类:{r.CategoryTag}",
                    _ => "兜底"
                };
                btn.Add(MiniPill(badge, "chat-pill-tag"));
                row.Add(btn);

                row.Add(MiniIconBtn("删", "删除反应", () =>
                {
                    if (_reaction == r) _reaction = null;
                    ChatAssetActions.RemoveReaction(_database, r);
                    Refresh();
                }));
                _directoryList.Add(row);
            }
        }

        private void DrawCanvas()
        {
            _canvasHeader.Clear();
            _canvasStream.Clear();

            if (!_database)
            {
                _canvasStream.Add(Hint("在顶部选择或新建一个聊天库以开始编排聊天流。"));
                return;
            }

            if (_reaction != null)
            {
                DrawReactionCanvas(_reaction);
                return;
            }

            if (_thread != null)
            {
                DrawThreadCanvas(_thread);
                return;
            }

            _canvasStream.Add(Hint("在左侧选择一个「主动剧情」或「自由表情反应」，画布将以拟真聊天气泡流的形式呈现。"));
        }

        private void DrawThreadCanvas(ChatThread thread)
        {
            var block = thread.FindBlock(_blockId);
            if (block == null && thread.Blocks.Count > 0)
            {
                block = thread.Blocks[0];
                _blockId = block.Id;
            }

            // Header: Thread title + Block Tabs strip (zero spaghetti!)
            var topLine = new VisualElement();
            topLine.AddToClassList("chat-horizontal");
            var titleBtn = new Button(() =>
            {
                _detailTarget = DetailTarget.Thread;
                DrawDetails();
            }) { text = $"💬 {thread.Title}  (点击编辑剧情属性)" };
            titleBtn.AddToClassList("chat-canvas-title-btn");
            titleBtn.AddToClassList("chat-grow");
            topLine.Add(titleBtn);

            topLine.Add(SmallButton("+ 文字", () => AddThreadMsg(thread, block, ChatMessageKind.Text)));
            topLine.Add(SmallButton("+ 贴纸", () => AddThreadMsg(thread, block, ChatMessageKind.Stamp)));
            topLine.Add(SmallButton("+ 图片", () => AddThreadMsg(thread, block, ChatMessageKind.Image)));
            topLine.Add(SmallButton("+ 系统", () => AddThreadMsg(thread, block, ChatMessageKind.SystemNotice)));
            _canvasHeader.Add(topLine);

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
                    DrawCanvas();
                    DrawDetails();
                }) { text = $"{b.Title} ({b.Messages.Count})" };
                tab.AddToClassList("chat-block-tab");
                tab.EnableInClassList("chat-block-tab-active", bId == _blockId);
                blockTabs.Add(tab);
            }
            var addBlkBtn = SmallButton("+ 新建块", () =>
            {
                string newId = ChatAssetActions.AddBlock(thread, $"分支 {thread.Blocks.Count}");
                _blockId = newId;
                Refresh();
            });
            blockTabs.Add(addBlkBtn);
            _canvasHeader.Add(blockTabs);

            if (block == null) return;

            // Block Title & Remove (if not root)
            var blkBar = new VisualElement();
            blkBar.AddToClassList("chat-horizontal");
            blkBar.style.marginBottom = 6;
            int blockIndex = FindBlockIndex(thread, block.Id);
            var blkTitleField = new TextField("当前块名称") { style = { flexGrow = 1 } };
            blkTitleField.SetValueWithoutNotify(block.Title);
            blkTitleField.RegisterValueChangedCallback(evt =>
            {
                Edit(thread, $"_blocks.Array.data[{blockIndex}]._title", p => p.stringValue = evt.newValue);
                DrawCanvas();
            });
            blkBar.Add(blkTitleField);
            if (blockIndex > 0)
            {
                blkBar.Add(SmallButton("删除此块", () =>
                {
                    ChatAssetActions.RemoveBlock(thread, block.Id);
                    _blockId = thread.Blocks[0].Id;
                    Refresh();
                }));
            }
            _canvasStream.Add(blkBar);

            // WYSIWYG Chat Bubble Stream
            if (block.Messages.Count == 0)
                _canvasStream.Add(Hint("当前块还没有消息气泡。点击上方「+ 文字 / + 贴纸 / + 图片 / + 系统」添加第一条消息。"));

            for (int i = 0; i < block.Messages.Count; i++)
            {
                DrawEditableBubble(
                    thread,
                    $"_blocks.Array.data[{blockIndex}]._messages.Array.data[{i}]",
                    block.Messages[i],
                    i,
                    block.Messages.Count,
                    onMoveUp: () => { ChatAssetActions.MoveBlockMessage(thread, block.Id, block.Messages[i].Id, i - 1); Refresh(); },
                    onMoveDown: () => { ChatAssetActions.MoveBlockMessage(thread, block.Id, block.Messages[i].Id, i + 1); Refresh(); },
                    onInsertAfter: () => AddThreadMsg(thread, block, ChatMessageKind.Text, i + 1),
                    onDelete: () => { ChatAssetActions.RemoveBlockMessage(thread, block.Id, block.Messages[i].Id); Refresh(); });
            }

            // Inline Ending / WaitForReply Branch Card!
            DrawBlockEndingCard(thread, block, blockIndex);
        }

        private void DrawReactionCanvas(ChatReaction reaction)
        {
            var topLine = new VisualElement();
            topLine.AddToClassList("chat-horizontal");
            var titleBtn = new Button(() =>
            {
                _detailTarget = DetailTarget.Reaction;
                DrawDetails();
            }) { text = $"✨ 自由表情反应：{reaction.Title}" };
            titleBtn.AddToClassList("chat-canvas-title-btn");
            titleBtn.AddToClassList("chat-grow");
            topLine.Add(titleBtn);

            topLine.Add(SmallButton("+ 文字回复", () => AddReactionMsg(reaction, ChatMessageKind.Text)));
            topLine.Add(SmallButton("+ 回贴纸", () => AddReactionMsg(reaction, ChatMessageKind.Stamp)));
            topLine.Add(SmallButton("+ 发图片", () => AddReactionMsg(reaction, ChatMessageKind.Image)));
            _canvasHeader.Add(topLine);

            // Simulated Player Trigger Stamp Bubble at Top Right
            var triggerBanner = new VisualElement();
            triggerBanner.AddToClassList("chat-bubble-row-right");
            string matchDesc = reaction.MatchMode switch
            {
                ChatStampMatchMode.SpecificStamp => reaction.Stamp ? $"[玩家发送指定贴纸: {reaction.Stamp.Label}]" : "[未指定贴纸]",
                ChatStampMatchMode.CategoryTag => $"[玩家发送「{reaction.CategoryTag}」类贴纸]",
                _ => "[玩家发送任意贴纸 (兜底)]"
            };
            var pill = new Label(matchDesc);
            pill.AddToClassList("chat-trigger-bubble");
            triggerBanner.Add(pill);
            _canvasStream.Add(triggerBanner);

            if (reaction.Replies.Count == 0)
                _canvasStream.Add(Hint("添加对方收到该贴纸后的回复气泡（支持连发多条、回贴纸或发图片）。"));

            for (int i = 0; i < reaction.Replies.Count; i++)
            {
                DrawEditableBubble(
                    reaction,
                    $"_replies.Array.data[{i}]",
                    reaction.Replies[i],
                    i,
                    reaction.Replies.Count,
                    onMoveUp: () => { ChatAssetActions.MoveReactionReply(reaction, reaction.Replies[i].Id, i - 1); Refresh(); },
                    onMoveDown: () => { ChatAssetActions.MoveReactionReply(reaction, reaction.Replies[i].Id, i + 1); Refresh(); },
                    onInsertAfter: () => AddReactionMsg(reaction, ChatMessageKind.Text, i + 1),
                    onDelete: () => { ChatAssetActions.RemoveReactionReply(reaction, reaction.Replies[i].Id); Refresh(); });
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
            Action onInsertAfter,
            Action onDelete)
        {
            if (msg == null) return;
            string msgId = msg.Id;
            bool isSys = msg.Kind == ChatMessageKind.SystemNotice;
            bool isPlayer = !isSys && msg.Sender != null && msg.Sender.IsPlayer;

            var outer = new VisualElement { userData = msgId };
            outer.AddToClassList(isSys ? "chat-bubble-row-center" : (isPlayer ? "chat-bubble-row-right" : "chat-bubble-row-left"));
            outer.RegisterCallback<PointerDownEvent>(_ => SelectMessage(msgId), TrickleDown.TrickleDown);
            outer.RegisterCallback<FocusInEvent>(_ => SelectMessage(msgId));

            var card = new VisualElement();
            card.AddToClassList("chat-editor-bubble");
            card.AddToClassList(isSys ? "chat-editor-bubble-sys" : (isPlayer ? "chat-editor-bubble-self" : "chat-editor-bubble-other"));
            card.EnableInClassList("chat-editor-bubble-selected", _detailTarget == DetailTarget.Message && _messageId == msgId);

            // Top mini controls bar
            var bar = new VisualElement();
            bar.AddToClassList("chat-horizontal");
            if (!isSys)
            {
                var sender = msg.Sender;
                var avatarSprite = sender ? sender.ResolveAvatar(msg.AvatarVariantKey) : null;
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

                var senderPicker = ContactPicker(null, "默认联系人", msg.Sender, c =>
                {
                    Edit(asset, $"{propertyPath}._sender", p => p.objectReferenceValue = c);
                    Refresh();
                });
                senderPicker.style.minWidth = 96;
                bar.Add(senderPicker);
            }
            else
            {
                bar.Add(MiniPill("系统提示", "chat-pill-muted"));
            }

            // Compact timing / feel chips
            var chips = new VisualElement();
            chips.AddToClassList("chat-horizontal");
            chips.AddToClassList("chat-grow");
            chips.Add(MiniPill($"⏱{msg.DelaySeconds:0.#}s", "chat-pill-muted"));
            if (!isSys && !isPlayer && msg.ShowTypingIndicator)
                chips.Add(MiniPill("输入中", "chat-pill-auto"));
            if (msg.RecallAfterSeconds > 0f)
                chips.Add(MiniPill($"↩{msg.RecallAfterSeconds:0.#}s撤回", "chat-pill-warn"));
            if (msg.Effects != null && msg.Effects.Count > 0)
                chips.Add(MiniPill($"✦×{msg.Effects.Count}", "chat-pill-branch"));
            bar.Add(chips);

            var up = MiniIconBtn("↑", "上移", onMoveUp); up.SetEnabled(index > 0);
            var dn = MiniIconBtn("↓", "下移", onMoveDown); dn.SetEnabled(index < total - 1);
            bar.Add(up);
            bar.Add(dn);
            bar.Add(MiniIconBtn("+", "在其后追加一条 (或按 Ctrl+Enter)", onInsertAfter));
            bar.Add(MiniIconBtn("删", "删除此气泡", onDelete));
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
                    stampRow.Add(img);
                }
                var picker = StampPicker("表情贴纸", msg.Stamp, s =>
                {
                    Edit(asset, $"{propertyPath}._stamp", p => p.objectReferenceValue = s);
                    Refresh();
                });
                picker.AddToClassList("chat-grow");
                stampRow.Add(picker);
                card.Add(stampRow);
            }
            else if (msg.Kind == ChatMessageKind.Image)
            {
                var imgField = new ObjectField("发送图片") { objectType = typeof(Sprite), allowSceneObjects = false };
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
                }, TrickleDown.TrickleDown);
                card.Add(tf);
            }

            outer.Add(card);
            _canvasStream.Add(outer);
        }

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
            endingPicker.style.minWidth = 150;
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
                        var opt = block.Choices[i];
                        var row = new VisualElement();
                        row.AddToClassList("chat-branch-row");
                        row.EnableInClassList("chat-selected", _detailTarget == DetailTarget.Choice && _selectedChoiceIndex == cIdx);

                        var editBtn = new Button(() =>
                        {
                            _selectedChoiceIndex = cIdx;
                            _detailTarget = DetailTarget.Choice;
                            DrawCanvas();
                            DrawDetails();
                        }) { text = $"选项 {i + 1}: {opt.ButtonLabel}" };
                        editBtn.AddToClassList("chat-list-row");
                        editBtn.AddToClassList("chat-grow");
                        row.Add(editBtn);

                        var targetBlk = thread.FindBlock(opt.TargetBlockId);
                        var jumpBtn = SmallButton(targetBlk != null ? $"进入「{targetBlk.Title}」→" : "结束", () =>
                        {
                            if (targetBlk != null)
                            {
                                _blockId = targetBlk.Id;
                                _messageId = null;
                                _detailTarget = DetailTarget.Thread;
                                Refresh();
                            }
                        });
                        jumpBtn.SetEnabled(targetBlk != null);
                        row.Add(jumpBtn);

                        row.Add(MiniIconBtn("删", "移除选项", () =>
                        {
                            ChatAssetActions.RemoveChoice(thread, block.Id, cIdx);
                            _selectedChoiceIndex = -1;
                            Refresh();
                        }));
                        card.Add(row);
                    }

                    card.Add(SmallButton("+ 添加文字选项 (自动建分支块)", () =>
                    {
                        ChatAssetActions.AddChoice(thread, block.Id, $"选项 {block.Choices.Count + 1}", autoCreateTargetBlock: true);
                        _selectedChoiceIndex = block.Choices.Count;
                        _detailTarget = DetailTarget.Choice;
                        Refresh();
                    }));
                    DrawTimeoutRow(card, thread, block, blkPath);
                    break;

                case ChatBlockEndingKind.WaitForStamp:
                    for (int i = 0; i < block.StampRoutes.Count; i++)
                    {
                        int rIdx = i;
                        var route = block.StampRoutes[i];
                        var row = new VisualElement();
                        row.AddToClassList("chat-branch-row");
                        row.EnableInClassList("chat-selected", _detailTarget == DetailTarget.StampRoute && _selectedRouteIndex == rIdx);

                        string matchText = route.MatchMode switch
                        {
                            ChatStampMatchMode.SpecificStamp => route.Stamp ? $"贴纸:{route.Stamp.Label}" : "未选贴纸",
                            ChatStampMatchMode.CategoryTag => $"分类:{route.CategoryTag}",
                            _ => "任意兜底"
                        };

                        var editBtn = new Button(() =>
                        {
                            _selectedRouteIndex = rIdx;
                            _detailTarget = DetailTarget.StampRoute;
                            DrawCanvas();
                            DrawDetails();
                        }) { text = $"[{matchText}] {route.Label}" };
                        editBtn.AddToClassList("chat-list-row");
                        editBtn.AddToClassList("chat-grow");
                        row.Add(editBtn);

                        var targetBlk = thread.FindBlock(route.TargetBlockId);
                        var jumpBtn = SmallButton(targetBlk != null ? $"进入「{targetBlk.Title}」→" : "结束", () =>
                        {
                            if (targetBlk != null)
                            {
                                _blockId = targetBlk.Id;
                                _messageId = null;
                                _detailTarget = DetailTarget.Thread;
                                Refresh();
                            }
                        });
                        jumpBtn.SetEnabled(targetBlk != null);
                        row.Add(jumpBtn);

                        row.Add(MiniIconBtn("删", "移除路由", () =>
                        {
                            ChatAssetActions.RemoveStampRoute(thread, block.Id, rIdx);
                            _selectedRouteIndex = -1;
                            Refresh();
                        }));
                        card.Add(row);
                    }

                    var addRouteRow = new VisualElement();
                    addRouteRow.AddToClassList("chat-horizontal");
                    addRouteRow.Add(SmallButton("+ 按分类路由", () =>
                    {
                        ChatAssetActions.AddStampRoute(thread, block.Id, "新分类反应", ChatStampMatchMode.CategoryTag, true);
                        _selectedRouteIndex = block.StampRoutes.Count;
                        _detailTarget = DetailTarget.StampRoute;
                        Refresh();
                    }));
                    addRouteRow.Add(SmallButton("+ 指定贴纸路由", () =>
                    {
                        ChatAssetActions.AddStampRoute(thread, block.Id, "指定贴纸彩蛋", ChatStampMatchMode.SpecificStamp, true);
                        _selectedRouteIndex = block.StampRoutes.Count;
                        _detailTarget = DetailTarget.StampRoute;
                        Refresh();
                    }));
                    addRouteRow.Add(SmallButton("+ 任意兜底", () =>
                    {
                        ChatAssetActions.AddStampRoute(thread, block.Id, "默认回应", ChatStampMatchMode.AnyFallback, true);
                        _selectedRouteIndex = block.StampRoutes.Count;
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
            var sec = new FloatField("超时秒数 (0=关闭)");
            sec.SetValueWithoutNotify(block.TimeoutSeconds);
            sec.RegisterValueChangedCallback(evt =>
            {
                Edit(thread, $"{blkPath}._timeoutSeconds", p => p.floatValue = Mathf.Max(0f, evt.newValue));
                DrawCanvas();
            });
            fold.Add(sec);
            if (block.TimeoutSeconds > 0f)
            {
                fold.Add(BlockTargetPicker(thread, "超时跳转块", block.TimeoutBlockId, v =>
                    Edit(thread, $"{blkPath}._timeoutBlockId", p => p.stringValue = v)));
            }
            parent.Add(fold);
        }

        private void AddThreadMsg(ChatThread thread, ChatBlock block, ChatMessageKind kind, int insertIndex = -1)
        {
            if (!thread || block == null) return;
            var defaultSender = _channel ? _channel.PrimaryContact : _database.Contacts.FirstOrDefault(c => c && !c.IsPlayer);
            int idx = insertIndex >= 0 ? insertIndex : block.Messages.Count;
            string id = ChatAssetActions.InsertBlockMessage(thread, block.Id, idx, defaultSender, kind);
            _messageId = id;
            _detailTarget = DetailTarget.Message;
            Refresh();
        }

        private void AddReactionMsg(ChatReaction reaction, ChatMessageKind kind, int insertIndex = -1)
        {
            if (!reaction) return;
            var defaultSender = _channel ? _channel.PrimaryContact : _database.Contacts.FirstOrDefault(c => c && !c.IsPlayer);
            int idx = insertIndex >= 0 ? insertIndex : reaction.Replies.Count;
            string id = ChatAssetActions.InsertReactionReply(reaction, idx, defaultSender, kind);
            _messageId = id;
            _detailTarget = DetailTarget.Message;
            Refresh();
        }

        private void SelectChannel(ChatChannel ch)
        {
            _channel = ch;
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
            _blockId = t && t.Blocks.Count > 0 ? t.Blocks[0].Id : "root";
            _messageId = null;
            _detailTarget = DetailTarget.Thread;
            Refresh();
        }

        private void SelectReaction(ChatReaction r)
        {
            _reaction = r;
            _thread = null;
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
            DrawCanvas();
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
            if (!string.IsNullOrEmpty(r.CategoryTag) && r.CategoryTag.IndexOf(_searchQuery, StringComparison.OrdinalIgnoreCase) >= 0) return true;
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
    }
}
