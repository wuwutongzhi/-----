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

namespace WWDialogue.Editor
{
    public sealed class DialogueEditorWindow : EditorWindow
    {
        private enum SelectionKind { Character, Entry, Line }

        private const string CustomKeySentinel = "__WWDIALOGUE_CUSTOM__";

        private static readonly List<DialoguePresentationStyle> ConversationStyles = new()
        {
            DialoguePresentationStyle.DialogueBox,
            DialoguePresentationStyle.SpeechBubble,
            DialoguePresentationStyle.BarkSubtitle,
            DialoguePresentationStyle.WorldSpaceText,
            DialoguePresentationStyle.Thought,
            DialoguePresentationStyle.Custom
        };

        private static readonly List<DialoguePresentationStyle> LineOverrideStyles = new()
        {
            DialoguePresentationStyle.Inherit,
            DialoguePresentationStyle.DialogueBox,
            DialoguePresentationStyle.SpeechBubble,
            DialoguePresentationStyle.BarkSubtitle,
            DialoguePresentationStyle.WorldSpaceText,
            DialoguePresentationStyle.Thought,
            DialoguePresentationStyle.Custom
        };

        private static readonly List<DialogueInterruptPolicy> InterruptPolicies = new()
        {
            DialogueInterruptPolicy.RejectIfBusy,
            DialogueInterruptPolicy.InterruptLowerPriority,
            DialogueInterruptPolicy.AlwaysInterrupt
        };

        private static readonly List<DialogueConditionKind> ConditionKinds = new()
        {
            DialogueConditionKind.EventCompleted,
            DialogueConditionKind.EventNotCompleted,
            DialogueConditionKind.EntryCompleted,
            DialogueConditionKind.EntryNotCompleted,
            DialogueConditionKind.AffinityAtLeast,
            DialogueConditionKind.AffinityAtMost,
            DialogueConditionKind.CustomFlag
        };

        private static readonly string[] SuggestedGroupTags =
        {
            "初见序列", "日常随机", "事件反应", "轻吐槽/旁白", "剧情"
        };

        private static string DatabasePreference => "WWDialogue.Database." + Application.dataPath;

        [SerializeField] private DialogueDatabase _database;
        [SerializeField] private DialogueCharacter _character;
        [SerializeField] private string _entryId;
        [SerializeField] private string _lineId;
        [SerializeField] private SelectionKind _selection;

        private readonly HashSet<Object> _editedAssets = new();
        private IVisualElementScheduledItem _scheduledSave;
        private ObjectField _databaseField;
        private ScrollView _characters;
        private ScrollView _entries;
        private ScrollView _lines;
        private ScrollView _details;
        private VisualElement _conversationHeaderBar;
        private Label _conversationTitle;
        private Button _addCharacter;
        private Button _addLine;
        private string _characterSearch = string.Empty;
        private string _entrySearch = string.Empty;

        [MenuItem("WW/Dialogue/对话编辑器", false, 10)]
        public static void Open()
        {
            Open(Selection.activeObject as DialogueDatabase);
        }

        public static void Open(DialogueDatabase database)
        {
            var window = GetWindow<DialogueEditorWindow>();
            window.titleContent = new GUIContent("WWDialogue");
            window.minSize = new Vector2(880, 500);
            if (database)
                window.SetDatabase(database);
            window.Show();
            window.Focus();
        }

        public static void OpenConversation(DialogueConversation conversation)
        {
            if (!conversation)
                return;

            string path = AssetDatabase.GetAssetPath(conversation);
            DialogueDatabase db = !string.IsNullOrEmpty(path) ? AssetDatabase.LoadMainAssetAtPath(path) as DialogueDatabase : null;
            if (!db)
            {
                foreach (string guid in AssetDatabase.FindAssets("t:DialogueDatabase"))
                {
                    var candidate = AssetDatabase.LoadAssetAtPath<DialogueDatabase>(AssetDatabase.GUIDToAssetPath(guid));
                    if (candidate != null && candidate.Entries.Any(e => e != null && e.Conversation == conversation))
                    {
                        db = candidate;
                        break;
                    }
                }
            }

            if (!db)
            {
                EditorGUIUtility.PingObject(conversation);
                return;
            }

            var entry = db.Entries.FirstOrDefault(e => e != null && e.Conversation == conversation);
            FocusTarget(db, entry?.Owner, entry?.Id, null);
        }

        public static void FocusTarget(DialogueDatabase database, DialogueCharacter character, string entryId, string lineId)
        {
            if (!database)
                return;

            var window = GetWindow<DialogueEditorWindow>();
            window.titleContent = new GUIContent("WWDialogue");
            window.minSize = new Vector2(880, 500);
            window.SetDatabase(database);
            window._character = character;
            window._entryId = entryId;
            window._lineId = lineId;
            window._selection = !string.IsNullOrEmpty(lineId)
                ? SelectionKind.Line
                : !string.IsNullOrEmpty(entryId)
                    ? SelectionKind.Entry
                    : SelectionKind.Character;
            window.Refresh();
            window.Show();
            window.Focus();
        }

        [OnOpenAsset(1)]
        private static bool OnOpenAsset(int instanceID, int line)
        {
#if UNITY_6000_3_OR_NEWER
            var obj = EditorUtility.EntityIdToObject(instanceID);
#else
            var obj = EditorUtility.InstanceIDToObject(instanceID);
#endif
            if (obj is DialogueDatabase db)
            {
                Open(db);
                return true;
            }

            if (obj is DialogueConversation conv)
            {
                OpenConversation(conv);
                return true;
            }

            return false;
        }

        private void OnEnable() => Undo.undoRedoPerformed += OnUndoRedo;

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            DialogueAudioPreviewUtility.StopAll();
            SaveEdits();
            _databaseField = null;
        }

        public void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear();
            var scriptPath = AssetDatabase.GetAssetPath(MonoScript.FromScriptableObject(this));
            var themePath = Path.ChangeExtension(scriptPath, ".uss");
            var theme = AssetDatabase.LoadAssetAtPath<StyleSheet>(themePath);
            if (theme && !root.styleSheets.Contains(theme))
                root.styleSheets.Add(theme);
            root.AddToClassList("dialogue-window");

            var toolbar = new Toolbar();
            var databaseLabel = new Label("数据库");
            databaseLabel.AddToClassList("dialogue-toolbar-label");
            toolbar.Add(databaseLabel);

            _databaseField = new ObjectField
            {
                name = "dialogue-database",
                objectType = typeof(DialogueDatabase),
                allowSceneObjects = false
            };
            _databaseField.AddToClassList("dialogue-grow");
            _databaseField.RegisterValueChangedCallback(evt => SetDatabase(evt.newValue as DialogueDatabase));
            toolbar.Add(_databaseField);

            toolbar.Add(new ToolbarButton(() =>
            {
                var database = DialogueAssetActions.CreateDatabase();
                if (database)
                    SetDatabase(database);
            }) { text = "新建库", name = "dialogue-create-database" });

            toolbar.Add(new ToolbarButton(SyncAllCharacters)
            {
                text = "同步动作/表情",
                tooltip = "从各角色配置的同步源一键刷新表情和动作下拉菜单"
            });

            toolbar.Add(new ToolbarButton(CleanupSubAssets)
            {
                text = "清理冗余",
                tooltip = "移除数据库内不再被引用的孤儿子资产"
            });

            toolbar.Add(new ToolbarButton(() => DialogueDiagnosticsWindow.Open(_database))
            {
                text = "校验与试算",
                name = "dialogue-open-diagnostics"
            });
            root.Add(toolbar);

            var leftSplit = Split("dialogue-left-split-v2", 0, 196, TwoPaneSplitViewOrientation.Horizontal);
            var rightSplit = Split("dialogue-right-split-v2", 1, 326, TwoPaneSplitViewOrientation.Horizontal);
            var centerSplit = Split("dialogue-center-split-v2", 0, 260, TwoPaneSplitViewOrientation.Vertical);
            leftSplit.AddToClassList("dialogue-grow");
            rightSplit.style.minWidth = 540;
            centerSplit.style.minWidth = 280;
            leftSplit.Add(BuildCharacters());
            leftSplit.Add(rightSplit);
            rightSplit.Add(centerSplit);
            rightSplit.Add(BuildDetails());
            centerSplit.Add(BuildEntries());
            centerSplit.Add(BuildLines());
            root.Add(leftSplit);

            if (!_database)
            {
                var selectedDatabase = Selection.activeObject as DialogueDatabase;
                if (!selectedDatabase)
                {
                    var path = AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(DatabasePreference));
                    selectedDatabase = AssetDatabase.LoadAssetAtPath<DialogueDatabase>(path);
                }

                if (selectedDatabase)
                {
                    SetDatabase(selectedDatabase);
                    return;
                }
            }

            Refresh();
        }

        private VisualElement BuildCharacters()
        {
            var panel = Panel(160, 0);
            var header = Header(new Label("角色 / 作用域"));
            _addCharacter = ActionButton("+ 新建", "dialogue-add-character", AddCharacter);
            header.Add(_addCharacter);
            panel.Add(header);

            var search = new ToolbarSearchField { name = "dialogue-character-search" };
            search.SetValueWithoutNotify(_characterSearch);
            search.RegisterValueChangedCallback(evt =>
            {
                _characterSearch = evt.newValue.Trim();
                DrawCharacters();
            });
            panel.Add(search);

            _characters = Content("dialogue-characters");
            panel.Add(_characters);
            return panel;
        }

        private VisualElement BuildEntries()
        {
            var panel = Panel(0, 110);
            var header = Header(new Label("对话入口"));
            var search = new ToolbarSearchField { name = "dialogue-entry-search" };
            search.style.width = 160;
            search.tooltip = "搜索会话标题、分组、事件键或台词正文";
            search.SetValueWithoutNotify(_entrySearch);
            search.RegisterValueChangedCallback(evt =>
            {
                _entrySearch = evt.newValue.Trim();
                DrawEntries();
            });
            header.Add(search);
            panel.Add(header);

            var templateBar = new VisualElement();
            templateBar.AddToClassList("dialogue-template-bar");
            templateBar.Add(TemplateButton("+ 顺序初见", DialogueEntryTemplate.SequentialOnce, "按降序优先级(300,290...)自动排队的一次性对话"));
            templateBar.Add(TemplateButton("+ 日常随机", DialogueEntryTemplate.DailyRandom, "同优先级按权重随机且避开连续重复"));
            templateBar.Add(TemplateButton("+ 事件反应", DialogueEntryTemplate.ConditionalEvent, "带条件判断的高优先级反应对话"));
            templateBar.Add(TemplateButton("+ 轻吐槽/旁白", DialogueEntryTemplate.PickupBark, "非阻塞自动消失的轻字幕/吐槽"));
            templateBar.Add(TemplateButton("+ 剧情", DialogueEntryTemplate.StoryGlobal, "高优先级阻塞式剧情框"));
            panel.Add(templateBar);

            _entries = Content("dialogue-entries");
            panel.Add(_entries);
            return panel;
        }

        private VisualElement BuildLines()
        {
            var panel = Panel(0, 150);
            _conversationTitle = new Label("台词");
            var header = Header(_conversationTitle);
            _addLine = ActionButton("+ 添加台词", "dialogue-add-line", () =>
            {
                var conversation = FindEntry(_entryId)?.Conversation;
                if (conversation)
                    InsertLine(conversation, conversation.Lines.Count);
            });
            header.Add(_addLine);
            panel.Add(header);

            _conversationHeaderBar = new VisualElement();
            _conversationHeaderBar.AddToClassList("dialogue-conv-quickbar");
            panel.Add(_conversationHeaderBar);

            _lines = Content("dialogue-lines");
            panel.Add(_lines);
            return panel;
        }

        private VisualElement BuildDetails()
        {
            var panel = Panel(270, 0);
            panel.Add(Header(new Label("属性面板")));
            _details = Content("dialogue-details");
            panel.Add(_details);
            return panel;
        }

        private Button TemplateButton(string text, DialogueEntryTemplate template, string tooltip)
        {
            var btn = ActionButton(text, "dialogue-template-" + template, () => AddEntry(template));
            btn.tooltip = tooltip;
            btn.AddToClassList("dialogue-chip-button");
            return btn;
        }

        private void SetDatabase(DialogueDatabase database)
        {
            if (_database != database)
            {
                SaveEdits();
                _database = database;
                _character = database ? database.Characters.FirstOrDefault(c => c) : null;
                _entryId = null;
                _lineId = null;
                _selection = SelectionKind.Character;
            }

            if (database)
                EditorPrefs.SetString(DatabasePreference, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(database)));
            else
                EditorPrefs.DeleteKey(DatabasePreference);

            Refresh();
        }

        private void Refresh()
        {
            if (_databaseField == null)
                return;

            _databaseField.SetValueWithoutNotify(_database);
            _addCharacter.SetEnabled(_database);
            if (!_database || (_character && !_database.Characters.Contains(_character)))
                _character = null;

            var entry = FindEntry(_entryId);
            if (entry == null || !MatchesScope(entry))
            {
                _entryId = null;
                _lineId = null;
                _selection = SelectionKind.Character;
            }
            else if (_selection == SelectionKind.Line && FindLineIndex(entry.Conversation, _lineId) < 0)
            {
                _lineId = null;
                _selection = SelectionKind.Entry;
            }

            DrawCharacters();
            DrawEntries();
            DrawLines();
            DrawDetails();
        }

        private void DrawCharacters()
        {
            _characters.Clear();
            if (!_database)
                return;

            int publicCount = _database.Entries.Count(e => e != null && e.Owner == null);
            _characters.Add(CharacterRow("公共 / 场景全局", new Color(0.56f, 0.68f, 0.85f), publicCount, !_character, () => SelectCharacter(null)));

            foreach (var character in _database.Characters.Distinct())
            {
                if (!character)
                    continue;
                var title = CharacterLabel(character);
                if (!string.IsNullOrEmpty(_characterSearch) &&
                    title.IndexOf(_characterSearch, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                int count = _database.Entries.Count(e => e != null && e.Owner == character);
                var row = CharacterRow(title, character.AccentColor, count, _character == character, () => SelectCharacter(character));
                row.userData = character;
                _characters.Add(row);
            }

            if (_database.Characters.Any(c => !c))
                _characters.Add(new HelpBox("角色列表存在丢失引用，请检查数据库资产。", HelpBoxMessageType.Warning));
        }

        private Button CharacterRow(string label, Color accent, int count, bool selected, Action clicked)
        {
            var btn = new Button(clicked);
            btn.AddToClassList("dialogue-row");
            btn.AddToClassList("dialogue-character-row");
            btn.EnableInClassList("dialogue-selected", selected);

            var dot = new VisualElement();
            dot.AddToClassList("dialogue-color-dot");
            dot.style.backgroundColor = accent;
            btn.Add(dot);

            var nameLabel = new Label(label);
            nameLabel.AddToClassList("dialogue-grow");
            nameLabel.style.overflow = Overflow.Hidden;
            nameLabel.style.textOverflow = TextOverflow.Ellipsis;
            btn.Add(nameLabel);

            if (count > 0)
            {
                var badge = new Label(count.ToString());
                badge.AddToClassList("dialogue-count-badge");
                btn.Add(badge);
            }

            return btn;
        }

        private void DrawEntries()
        {
            _entries.Clear();
            if (!_database)
            {
                _entries.Add(Hint("在上方选择已有对话库，或点击「新建库」。\n双击任意对话库资产也可直接打开此窗口。"));
                return;
            }

            var scopedEntries = _database.Entries
                .Where(e => e != null && MatchesScope(e) && MatchesEntrySearch(e))
                .ToList();

            if (scopedEntries.Count == 0)
            {
                _entries.Add(Hint(string.IsNullOrEmpty(_entrySearch)
                    ? "当前作用域还没有对话入口，点上方模板按钮快速创建。"
                    : $"未找到包含「{_entrySearch}」的入口或台词。"));
                return;
            }

            var grouped = scopedEntries
                .GroupBy(e => e.GroupTag)
                .OrderByDescending(g => g.Max(e => e.Priority))
                .ThenBy(g => g.Key, StringComparer.Ordinal);

            foreach (var group in grouped)
            {
                var header = Header(new Label($"{group.Key} ({group.Count()})"));
                header.AddToClassList("dialogue-category");
                _entries.Add(header);

                foreach (var entry in group.OrderByDescending(e => e.Priority))
                {
                    var row = new VisualElement();
                    row.AddToClassList("dialogue-horizontal");
                    row.AddToClassList("dialogue-entry-row");

                    var btn = new Button(() => SelectEntry(entry.Id));
                    btn.userData = entry.Id;
                    btn.AddToClassList("dialogue-row");
                    btn.AddToClassList("dialogue-grow");
                    btn.AddToClassList("dialogue-entry-button");
                    btn.EnableInClassList("dialogue-selected", entry.Id == _entryId);

                    var titleLabel = new Label(ConversationLabel(entry.Conversation));
                    titleLabel.AddToClassList("dialogue-grow");
                    titleLabel.style.overflow = Overflow.Hidden;
                    titleLabel.style.textOverflow = TextOverflow.Ellipsis;
                    btn.Add(titleLabel);

                    if (entry.Conversation)
                        btn.Add(MiniBadge(ShortStyleLabel(entry.Conversation.DefaultStyle), "dialogue-badge-style"));

                    btn.Add(MiniBadge($"P{entry.Priority}", "dialogue-badge-priority"));
                    if (entry.PlayLimit > 0)
                        btn.Add(MiniBadge($"限{entry.PlayLimit}次", "dialogue-badge-limit"));
                    if (entry.Weight != 1)
                        btn.Add(MiniBadge($"权{entry.Weight}", "dialogue-badge-meta"));
                    if (entry.Conditions != null && entry.Conditions.Count > 0)
                        btn.Add(MiniBadge($"条件×{entry.Conditions.Count}", "dialogue-badge-cond"));

                    row.Add(btn);

                    var dupBtn = ActionButton("复制", "dialogue-dup-entry", () =>
                    {
                        var newId = DialogueAssetActions.DuplicateEntry(_database, entry.Id);
                        if (!string.IsNullOrEmpty(newId))
                            SelectEntry(newId);
                    });
                    dupBtn.AddToClassList("dialogue-mini-btn");
                    row.Add(dupBtn);

                    var rmBtn = ActionButton("删", "dialogue-remove-entry", () =>
                    {
                        DialogueAssetActions.RemoveEntry(_database, entry.Id, deleteUnusedSubAsset: true);
                        Refresh();
                    });
                    rmBtn.AddToClassList("dialogue-mini-btn");
                    row.Add(rmBtn);

                    _entries.Add(row);
                }
            }
        }

        private void DrawLines()
        {
            var entry = FindEntry(_entryId);
            var conversation = entry?.Conversation;
            _lines.Clear();
            _conversationHeaderBar.Clear();
            _conversationTitle.text = conversation ? "台词 · " + ConversationLabel(conversation) : "台词";
            _conversationTitle.tooltip = _conversationTitle.text;
            _addLine.SetEnabled(conversation);

            if (!conversation)
            {
                _conversationHeaderBar.style.display = DisplayStyle.None;
                if (_database)
                    _lines.Add(Hint(entry == null ? "选择一个对话入口以编排台词。" : "请在右侧入口属性中关联一个会话。"));
                return;
            }

            _conversationHeaderBar.style.display = DisplayStyle.Flex;
            var stylePicker = new PopupField<DialoguePresentationStyle>(
                "默认形式", ConversationStyles, conversation.DefaultStyle, StyleLabel, StyleLabel);
            stylePicker.style.minWidth = 175;
            stylePicker.RegisterValueChangedCallback(evt =>
            {
                Edit(conversation, "_defaultStyle", p => p.intValue = (int)evt.newValue);
                DrawEntries();
                if (_selection == SelectionKind.Entry)
                    DrawDetails();
            });
            _conversationHeaderBar.Add(stylePicker);

            var blockingToggle = new Toggle("阻塞操作") { tooltip = "勾选时通常锁定玩家移动；轻吐槽/桌宠气泡建议取消勾选" };
            blockingToggle.SetValueWithoutNotify(conversation.IsBlocking);
            blockingToggle.RegisterValueChangedCallback(evt =>
            {
                Edit(conversation, "_isBlocking", p => p.boolValue = evt.newValue);
                if (_selection == SelectionKind.Entry)
                    DrawDetails();
            });
            _conversationHeaderBar.Add(blockingToggle);

            var autoToggle = new Toggle("自动推进") { tooltip = "按字数或时长自动翻页/关闭，适合边走边说和拾取吐槽" };
            autoToggle.SetValueWithoutNotify(conversation.AutoAdvance);
            autoToggle.RegisterValueChangedCallback(evt =>
            {
                Edit(conversation, "_autoAdvance", p => p.boolValue = evt.newValue);
                if (_selection == SelectionKind.Entry)
                    DrawDetails();
            });
            _conversationHeaderBar.Add(autoToggle);

            if (conversation.Lines.Count == 0)
                _lines.Add(Hint("点击右上角「+ 添加台词」，或在文本框中按 Ctrl+Enter 快速续写下一句。"));

            for (var index = 0; index < conversation.Lines.Count; index++)
                DrawLine(conversation, index);
        }

        private void DrawLine(DialogueConversation conversation, int index)
        {
            var line = conversation.Lines[index];
            var id = line.Id;
            var row = new VisualElement { name = "dialogue-line", userData = id };
            row.AddToClassList("dialogue-line");
            row.EnableInClassList("dialogue-selected-line", _selection == SelectionKind.Line && _lineId == id);
            row.RegisterCallback<PointerDownEvent>(_ => SelectLine(id), TrickleDown.TrickleDown);
            row.RegisterCallback<FocusInEvent>(_ => SelectLine(id));

            var controls = new VisualElement();
            controls.AddToClassList("dialogue-horizontal");

            var number = new Label((index + 1).ToString());
            number.AddToClassList("dialogue-line-number");
            controls.Add(number);

            if (line.Speaker)
            {
                var dot = new VisualElement();
                dot.AddToClassList("dialogue-color-dot");
                dot.style.backgroundColor = line.Speaker.AccentColor;
                controls.Add(dot);
            }

            var speaker = CharacterPicker(null, "旁白", line.Speaker, character =>
            {
                Edit(conversation, Item("_lines", index, "_speaker"), p => p.objectReferenceValue = character);
                DrawLines();
                if (_selection == SelectionKind.Line && _lineId == id)
                    DrawDetails();
            });
            speaker.name = "dialogue-line-speaker";
            speaker.style.minWidth = 110;
            controls.Add(speaker);

            // Compact chips showing only non-empty staging/overrides — zero visual noise for plain narrator lines!
            var chips = new VisualElement();
            chips.AddToClassList("dialogue-chips-row");
            chips.AddToClassList("dialogue-grow");
            if (line.PresentationOverride != DialoguePresentationStyle.Inherit)
                chips.Add(MiniBadge(ShortStyleLabel(line.PresentationOverride), "dialogue-badge-style"));
            if (line.Speaker && !string.IsNullOrWhiteSpace(line.ExpressionKey))
                chips.Add(MiniBadge($"表情:{line.Speaker.GetExpressionLabel(line.ExpressionKey)}", "dialogue-badge-expr"));
            if (line.Speaker && !string.IsNullOrWhiteSpace(line.ActionKey))
                chips.Add(MiniBadge($"动作:{line.Speaker.GetActionLabel(line.ActionKey)}", "dialogue-badge-action"));
            if (line.Voice)
                chips.Add(MiniBadge("语音", "dialogue-badge-audio"));
            if (line.SoundEffect)
                chips.Add(MiniBadge("音效", "dialogue-badge-audio"));
            if (!string.IsNullOrWhiteSpace(line.SignalKey))
                chips.Add(MiniBadge($"⚡{line.SignalKey}", "dialogue-badge-cond"));
            controls.Add(chips);

            var up = ActionButton("↑", "dialogue-move-line-up", () => MoveLine(conversation, id, index - 1));
            up.AddToClassList("dialogue-mini-btn");
            up.SetEnabled(index > 0);
            controls.Add(up);

            var down = ActionButton("↓", "dialogue-move-line-down", () => MoveLine(conversation, id, index + 1));
            down.AddToClassList("dialogue-mini-btn");
            down.SetEnabled(index < conversation.Lines.Count - 1);
            controls.Add(down);

            var dup = ActionButton("复", "dialogue-dup-line", () =>
            {
                var newId = DialogueAssetActions.DuplicateLine(conversation, id);
                if (!string.IsNullOrEmpty(newId))
                {
                    _lineId = newId;
                    _selection = SelectionKind.Line;
                    Refresh();
                }
            });
            dup.tooltip = "复制这一句";
            dup.AddToClassList("dialogue-mini-btn");
            controls.Add(dup);

            var insert = ActionButton("+", "dialogue-insert-line", () => InsertLine(conversation, index + 1));
            insert.tooltip = "在这句后插入台词 (或按 Ctrl+Enter)";
            insert.AddToClassList("dialogue-mini-btn");
            controls.Add(insert);

            var remove = ActionButton("删", "dialogue-remove-line", () =>
            {
                DialogueAssetActions.RemoveLine(conversation, id);
                Refresh();
            });
            remove.AddToClassList("dialogue-mini-btn");
            controls.Add(remove);
            row.Add(controls);

            var text = new TextField { name = "dialogue-line-text", multiline = true };
            text.AddToClassList("dialogue-line-text");
            text.SetValueWithoutNotify(line.Text ?? string.Empty);
            text.RegisterValueChangedCallback(evt =>
                Edit(conversation, Item("_lines", index, "_text"), p => p.stringValue = evt.newValue));
            text.RegisterCallback<KeyDownEvent>(evt =>
            {
                if ((evt.ctrlKey || evt.commandKey) && (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter))
                {
                    evt.StopPropagation();
                    InsertLine(conversation, index + 1);
                }
            }, TrickleDown.TrickleDown);
            row.Add(text);
            _lines.Add(row);
        }

        private void DrawDetails()
        {
            _details.Clear();
            if (!_database)
                return;

            var entry = FindEntry(_entryId);
            if (_selection == SelectionKind.Line && entry != null)
            {
                var index = FindLineIndex(entry.Conversation, _lineId);
                if (index >= 0)
                {
                    DrawLineDetails(entry.Conversation, index);
                    return;
                }
            }

            if (_selection == SelectionKind.Entry && entry != null)
                DrawEntryDetails(entry);
            else if (_character)
                DrawCharacterDetails(_character);
            else
                _details.Add(Hint("「公共 / 场景全局」用于无特定所属角色的剧情或拾取/环境事件。\n\n提示：如果是挂在场景道具上的一次性旁白，也可以直接在物体上挂 DialogueTrigger 并选「直连会话」或「内联台词」。"));
        }

        private void DrawCharacterDetails(DialogueCharacter character)
        {
            _details.Add(DetailTitle("角色资料"));
            _details.Add(ReadOnlyId(character.Id));

            var notice = Warning();
            void UpdateWarning()
            {
                using var serialized = new SerializedObject(character);
                ShowWarnings(notice,
                    (string.IsNullOrWhiteSpace(character.Id), "此角色缺少稳定 ID。"),
                    (string.IsNullOrWhiteSpace(character.DisplayName), "请填写显示名称。"),
                    (IsMissing(serialized.FindProperty("_portrait")), "头像引用已丢失。"));
            }

            _details.Add(TextEditor("显示名称", "dialogue-character-name", character.DisplayName, value =>
            {
                Edit(character, "_displayName", p => p.stringValue = value);
                DialogueAssetActions.SyncSubAssetName(character, "Char", value);
                DrawCharacters();
                UpdateWarning();
            }));

            var colorField = new ColorField("标识色") { value = character.AccentColor };
            colorField.RegisterValueChangedCallback(evt =>
            {
                Edit(character, "_accentColor", p => p.colorValue = evt.newValue);
                DrawCharacters();
            });
            _details.Add(colorField);

            var portraitField = AssetEditor("头像 (可选)", "dialogue-character-portrait", character.Portrait, value =>
            {
                Edit(character, "_portrait", p => p.objectReferenceValue = value);
                DrawDetails();
            });
            _details.Add(portraitField);

            if (character.Portrait)
            {
                var preview = new Image
                {
                    sprite = character.Portrait,
                    scaleMode = ScaleMode.ScaleToFit
                };
                preview.AddToClassList("dialogue-portrait-preview");
                _details.Add(preview);
            }

            // One-click Expression & Action Key Sync
            _details.Add(DetailTitle("表情 / 动作下拉菜单同步"));
            var syncSource = DialogueKeySyncRegistry.LoadSyncSource(character);
            var sourceField = new ObjectField("同步源资产")
            {
                objectType = typeof(Object),
                allowSceneObjects = false,
                tooltip = "拖入 AnimatorController、角色 Prefab 或动画库资产（如 VivianAnimationLibrary）"
            };
            sourceField.SetValueWithoutNotify(syncSource);
            sourceField.RegisterValueChangedCallback(evt =>
            {
                DialogueKeySyncRegistry.SetSyncSource(character, evt.newValue);
                DrawDetails();
            });
            _details.Add(sourceField);

            var provider = DialogueKeySyncRegistry.FindProvider(syncSource);
            if (syncSource && provider != null)
            {
                var syncHint = new Label($"已识别同步器：{provider.ProviderName}");
                syncHint.AddToClassList("dialogue-hint");
                _details.Add(syncHint);
            }

            var syncBtn = new Button(() =>
            {
                if (DialogueKeySyncRegistry.TrySyncCharacter(character, sourceField.value, out string summary))
                {
                    ShowNotification(new GUIContent(summary));
                    Refresh();
                }
                else
                {
                    EditorUtility.DisplayDialog("无法同步", summary, "确定");
                }
            }) { text = "一键同步表情与动作键" };
            syncBtn.SetEnabled(sourceField.value != null);
            _details.Add(syncBtn);

            DrawKeyPresetFoldout(character, "表情预设列表", "_expressions", character.Expressions);
            DrawKeyPresetFoldout(character, "动作预设列表", "_actions", character.Actions);

            UpdateWarning();
            _details.Add(notice);

            var footerRow = new VisualElement();
            footerRow.AddToClassList("dialogue-horizontal");
            footerRow.style.marginTop = 8;
            footerRow.Add(ActionButton("定位资产", "dialogue-ping-character", () => EditorGUIUtility.PingObject(character)));

            bool used = DialogueAssetActions.IsCharacterUsed(_database, character);
            var removeBtn = ActionButton("移除角色", "dialogue-remove-character", () =>
            {
                if (EditorUtility.DisplayDialog("移除角色", $"确定从对话库中移除角色「{CharacterLabel(character)}」？", "移除", "取消"))
                {
                    DialogueAssetActions.RemoveCharacter(_database, character, deleteUnusedSubAsset: true);
                    _character = _database.Characters.FirstOrDefault(c => c);
                    Refresh();
                }
            });
            removeBtn.SetEnabled(!used);
            removeBtn.tooltip = used ? "此角色仍被某些入口或台词引用，请先解除引用后再移除。" : "从对话库移除此角色并清理子资产";
            footerRow.Add(removeBtn);
            _details.Add(footerRow);
        }

        private void DrawKeyPresetFoldout(DialogueCharacter character, string title, string arrayPath, IReadOnlyList<DialogueKeyPreset> presets)
        {
            var foldout = new Foldout { text = $"{title} ({presets.Count})", value = false };
            for (int i = 0; i < presets.Count; i++)
            {
                int idx = i;
                var preset = presets[i];
                var row = new VisualElement();
                row.AddToClassList("dialogue-horizontal");
                row.style.marginBottom = 2;

                var keyField = new TextField { tooltip = "运行时 Key" };
                keyField.style.flexGrow = 1;
                keyField.SetValueWithoutNotify(preset?.Key ?? string.Empty);
                keyField.RegisterValueChangedCallback(evt =>
                    Edit(character, Item(arrayPath, idx, "_key"), p => p.stringValue = evt.newValue));
                row.Add(keyField);

                var nameField = new TextField { tooltip = "编辑器显示名称" };
                nameField.style.flexGrow = 1;
                nameField.SetValueWithoutNotify(preset?.DisplayName ?? string.Empty);
                nameField.RegisterValueChangedCallback(evt =>
                    Edit(character, Item(arrayPath, idx, "_displayName"), p => p.stringValue = evt.newValue));
                row.Add(nameField);

                var del = ActionButton("×", "dialogue-del-preset", () =>
                {
                    using var so = new SerializedObject(character);
                    so.FindProperty(arrayPath).DeleteArrayElementAtIndex(idx);
                    Undo.SetCurrentGroupName("删除预设键");
                    so.ApplyModifiedProperties();
                    QueueSave(character);
                    DrawDetails();
                });
                del.AddToClassList("dialogue-mini-btn");
                row.Add(del);
                foldout.Add(row);
            }

            var addBtn = ActionButton("+ 手动添加一项", "dialogue-add-preset", () =>
            {
                using var so = new SerializedObject(character);
                var arr = so.FindProperty(arrayPath);
                int idx = arr.arraySize;
                arr.InsertArrayElementAtIndex(idx);
                var elem = arr.GetArrayElementAtIndex(idx);
                elem.FindPropertyRelative("_key").stringValue = "new_key";
                elem.FindPropertyRelative("_displayName").stringValue = "新预设";
                Undo.SetCurrentGroupName("添加预设键");
                so.ApplyModifiedProperties();
                QueueSave(character);
                DrawDetails();
            });
            foldout.Add(addBtn);
            _details.Add(foldout);
        }

        private void DrawEntryDetails(DialogueEntry entry)
        {
            var index = FindEntryIndex(entry.Id);
            void Write(string field, Action<SerializedProperty> change) => Edit(_database, Item("_entries", index, field), change);
            var notice = Warning();
            void UpdateWarning() => ShowEntryWarnings(notice, FindEntry(entry.Id), index);

            _details.Add(DetailTitle("入口与分组"));
            _details.Add(ReadOnlyId(entry.Id));

            var owner = CharacterPicker("所属角色", "公共 / 场景全局", entry.Owner, value =>
            {
                Write("_owner", p => p.objectReferenceValue = value);
                _character = value;
                Refresh();
            });
            _details.Add(owner);

            var groupField = TextEditor("分组标签", "dialogue-entry-group", entry.GroupTag, value =>
            {
                Write("_groupTag", p => p.stringValue = value);
                DrawEntries();
            });
            groupField.tooltip = "纯编辑器整理标签（不影响运行时逻辑），可自由输入";
            _details.Add(groupField);

            var tagBar = new VisualElement();
            tagBar.AddToClassList("dialogue-template-bar");
            foreach (string tag in SuggestedGroupTags)
            {
                var chip = ActionButton(tag, "dialogue-tag-chip", () =>
                {
                    Write("_groupTag", p => p.stringValue = tag);
                    groupField.SetValueWithoutNotify(tag);
                    DrawEntries();
                });
                chip.AddToClassList("dialogue-chip-button");
                tagBar.Add(chip);
            }
            _details.Add(tagBar);

            // Conversation section
            _details.Add(DetailTitle("关联会话与展示形式"));
            _details.Add(AssetEditor("会话资产", "dialogue-entry-conversation", entry.Conversation, value =>
            {
                Write("_conversation", p => p.objectReferenceValue = value);
                _lineId = null;
                Refresh();
            }));

            if (entry.Conversation)
            {
                var conv = entry.Conversation;
                _details.Add(TextEditor("会话标题", "dialogue-conversation-title", conv.Title, value =>
                {
                    Edit(conv, "_title", p => p.stringValue = value);
                    DialogueAssetActions.SyncSubAssetName(conv, "Conv", value);
                    _conversationTitle.text = "台词 · " + ConversationLabel(conv);
                    DrawEntries();
                    UpdateWarning();
                }));

                var styleField = new PopupField<DialoguePresentationStyle>(
                    "默认形式", ConversationStyles, conv.DefaultStyle, StyleLabel, StyleLabel);
                styleField.RegisterValueChangedCallback(evt =>
                {
                    Edit(conv, "_defaultStyle", p => p.intValue = (int)evt.newValue);
                    DrawEntries();
                    DrawLines();
                    DrawDetails();
                });
                _details.Add(styleField);

                if (conv.DefaultStyle == DialoguePresentationStyle.Custom)
                {
                    _details.Add(TextEditor("自定义形式键", "dialogue-conv-custom-style", conv.CustomStyleKey, value =>
                    {
                        Edit(conv, "_customStyleKey", p => p.stringValue = value);
                        UpdateWarning();
                    }));
                }

                var blocking = new Toggle("阻塞玩家操作");
                blocking.SetValueWithoutNotify(conv.IsBlocking);
                blocking.RegisterValueChangedCallback(evt =>
                {
                    Edit(conv, "_isBlocking", p => p.boolValue = evt.newValue);
                    DrawLines();
                });
                _details.Add(blocking);

                var autoAdv = new Toggle("自动推进/消失");
                autoAdv.SetValueWithoutNotify(conv.AutoAdvance);
                autoAdv.RegisterValueChangedCallback(evt =>
                {
                    Edit(conv, "_autoAdvance", p => p.boolValue = evt.newValue);
                    DrawLines();
                    DrawDetails();
                });
                _details.Add(autoAdv);

                if (conv.AutoAdvance)
                {
                    var dur = new FloatField("默认停留秒数") { tooltip = "0 表示按台词字数自动估算停留时长" };
                    dur.SetValueWithoutNotify(conv.DefaultAutoDuration);
                    dur.RegisterValueChangedCallback(evt =>
                        Edit(conv, "_defaultAutoDuration", p => p.floatValue = Mathf.Max(0f, evt.newValue)));
                    _details.Add(dur);
                }
            }

            // Trigger & Scheduling
            _details.Add(DetailTitle("触发与调度规则"));
            var triggersRow = new VisualElement();
            triggersRow.AddToClassList("dialogue-horizontal");
            foreach (var (trigger, label) in new[]
                     {
                         (DialogueTrigger.Click, "点击"),
                         (DialogueTrigger.Proximity, "靠近"),
                         (DialogueTrigger.Event, "事件触发")
                     })
            {
                var toggle = new Toggle(label);
                toggle.style.marginRight = 8;
                toggle.SetValueWithoutNotify((entry.Triggers & trigger) != 0);
                toggle.RegisterValueChangedCallback(evt =>
                {
                    Write("_triggers", p => p.intValue = evt.newValue
                        ? p.intValue | (int)trigger
                        : p.intValue & ~(int)trigger);
                    DrawDetails();
                });
                triggersRow.Add(toggle);
            }
            _details.Add(triggersRow);

            if ((entry.Triggers & DialogueTrigger.Event) != 0)
            {
                AddExternalKeyPicker(_details, "触发事件键", "dialogue-trigger-event-key",
                    DialogueExternalKeyRegistry.EventKeys, entry.TriggerEventKey, value =>
                    {
                        Write("_triggerEventKey", p => p.stringValue = value);
                        UpdateWarning();
                    }, "由外部事件触发该对话的 Key，例如 pet.fed.zip_vivian_driver");
            }

            _details.Add(IntegerEditor("优先级", "dialogue-entry-priority", entry.Priority, value =>
            {
                Write("_priority", p => p.intValue = value);
                DrawEntries();
            }));

            var limit = IntegerEditor("播放次数上限", "dialogue-entry-play-limit", entry.PlayLimit, value =>
            {
                Write("_playLimit", p => p.intValue = Mathf.Max(0, value));
                DrawEntries();
            });
            limit.tooltip = "0 表示不限次数；1 表示一次性对话";
            _details.Add(limit);

            var weight = IntegerEditor("随机权重", "dialogue-entry-weight", entry.Weight, value =>
            {
                Write("_weight", p => p.intValue = Mathf.Max(0, value));
                DrawEntries();
                UpdateWarning();
            });
            weight.tooltip = "任意同优先级入口满足条件时按此权重随机抽取";
            _details.Add(weight);

            var avoidRepeat = new Toggle("避开连续重复") { tooltip = "同优先级有多条候选时，避免连着两次抽到同一条" };
            avoidRepeat.SetValueWithoutNotify(entry.AvoidImmediateRepeat);
            avoidRepeat.RegisterValueChangedCallback(evt => Write("_avoidImmediateRepeat", p => p.boolValue = evt.newValue));
            _details.Add(avoidRepeat);

            var interrupt = new PopupField<DialogueInterruptPolicy>(
                "冲突策略", InterruptPolicies, entry.InterruptPolicy, InterruptLabel, InterruptLabel);
            interrupt.RegisterValueChangedCallback(evt => Write("_interruptPolicy", p => p.intValue = (int)evt.newValue));
            _details.Add(interrupt);

            // Dynamic Conditions List
            _details.Add(DetailTitle($"触发条件 ({entry.Conditions?.Count ?? 0})"));
            if (entry.Conditions != null)
            {
                for (int cIdx = 0; cIdx < entry.Conditions.Count; cIdx++)
                    DrawConditionCard(entry, index, cIdx);
            }

            _details.Add(ActionButton("+ 添加条件", "dialogue-add-condition", () =>
            {
                DialogueAssetActions.AddCondition(_database, entry.Id, DialogueConditionKind.EventCompleted);
                DrawEntries();
                DrawDetails();
            }));

            UpdateWarning();
            _details.Add(notice);
        }

        private void DrawConditionCard(DialogueEntry entry, int entryIndex, int condIndex)
        {
            var cond = entry.Conditions[condIndex];
            string basePath = $"_entries.Array.data[{entryIndex}]._conditions.Array.data[{condIndex}]";

            var card = new VisualElement();
            card.AddToClassList("dialogue-cond-card");

            var top = new VisualElement();
            top.AddToClassList("dialogue-horizontal");
            var kindPicker = new PopupField<DialogueConditionKind>(
                null, ConditionKinds, cond.Kind, ConditionKindLabel, ConditionKindLabel);
            kindPicker.AddToClassList("dialogue-grow");
            kindPicker.RegisterValueChangedCallback(evt =>
            {
                Edit(_database, $"{basePath}._kind", p => p.intValue = (int)evt.newValue);
                DrawDetails();
            });
            top.Add(kindPicker);

            var rm = ActionButton("×", "dialogue-rm-cond", () =>
            {
                DialogueAssetActions.RemoveCondition(_database, entry.Id, condIndex);
                DrawEntries();
                DrawDetails();
            });
            rm.AddToClassList("dialogue-mini-btn");
            top.Add(rm);
            card.Add(top);

            switch (cond.Kind)
            {
                case DialogueConditionKind.EventCompleted:
                case DialogueConditionKind.EventNotCompleted:
                    AddExternalKeyPicker(card, "事件键", "dialogue-cond-key",
                        DialogueExternalKeyRegistry.EventKeys, cond.Key, v =>
                            Edit(_database, $"{basePath}._key", p => p.stringValue = v));
                    break;

                case DialogueConditionKind.EntryCompleted:
                case DialogueConditionKind.EntryNotCompleted:
                    card.Add(CompletionPicker(entry, cond.Key, v =>
                        Edit(_database, $"{basePath}._key", p => p.stringValue = v)));
                    break;

                case DialogueConditionKind.AffinityAtLeast:
                case DialogueConditionKind.AffinityAtMost:
                    card.Add(CharacterPicker("目标角色", "请选择角色", cond.Character, c =>
                        Edit(_database, $"{basePath}._character", p => p.objectReferenceValue = c)));
                    card.Add(IntegerEditor("好感度阈值", "dialogue-cond-int", cond.IntValue, v =>
                        Edit(_database, $"{basePath}._intValue", p => p.intValue = v)));
                    break;

                case DialogueConditionKind.CustomFlag:
                    AddExternalKeyPicker(card, "状态键", "dialogue-cond-flag-key",
                        DialogueExternalKeyRegistry.FlagKeys, cond.Key, v =>
                            Edit(_database, $"{basePath}._key", p => p.stringValue = v));
                    card.Add(TextEditor("期望值", "dialogue-cond-flag-val", cond.StringValue, v =>
                        Edit(_database, $"{basePath}._stringValue", p => p.stringValue = v)));
                    break;
            }

            _details.Add(card);
        }

        private void DrawLineDetails(DialogueConversation conversation, int index)
        {
            var line = conversation.Lines[index];
            void Write(string field, Action<SerializedProperty> change) => Edit(conversation, Item("_lines", index, field), change);
            var notice = Warning();
            void UpdateWarning() => ShowLineWarnings(notice, conversation, index);

            string speakerTitle = line.Speaker ? CharacterLabel(line.Speaker) : "旁白";
            _details.Add(DetailTitle($"第 {index + 1} 句 · {speakerTitle}"));
            _details.Add(ReadOnlyId(line.Id));

            // Section 1: Presentation Override
            _details.Add(DetailTitle("展示形式与节奏"));
            var styleOverride = new PopupField<DialoguePresentationStyle>(
                "形式覆盖", LineOverrideStyles, line.PresentationOverride, StyleLabel, StyleLabel);
            styleOverride.RegisterValueChangedCallback(evt =>
            {
                Write("_presentationOverride", p => p.intValue = (int)evt.newValue);
                DrawLines();
                DrawDetails();
            });
            _details.Add(styleOverride);

            var effectiveStyle = conversation.ResolveStyle(line, out _);
            if (line.PresentationOverride == DialoguePresentationStyle.Custom)
            {
                _details.Add(TextEditor("自定义形式键", "dialogue-line-custom-style", line.CustomStyleKey, v =>
                {
                    Write("_customStyleKey", p => p.stringValue = v);
                    UpdateWarning();
                }));
            }

            if (effectiveStyle == DialoguePresentationStyle.WorldSpaceText)
            {
                var anchorField = TextEditor("3D 锚点键", "dialogue-line-world-anchor", line.WorldAnchorKey, v =>
                    Write("_worldAnchorKey", p => p.stringValue = v));
                anchorField.tooltip = "留空则跟随说话人或触发器位置；填写则定位到对应 DialogueWorldAnchor";
                _details.Add(anchorField);
            }

            var autoDelay = new FloatField("单句自动停留")
            {
                tooltip = "0 = 跟随会话设置；>0 = 固定秒数自动推进；<0 = 强制需手动点击"
            };
            autoDelay.SetValueWithoutNotify(line.AutoAdvanceDelay);
            autoDelay.RegisterValueChangedCallback(evt => Write("_autoAdvanceDelay", p => p.floatValue = evt.newValue));
            _details.Add(autoDelay);

            // Section 2: Character Staging — ONLY shown when Speaker != null!
            if (line.Speaker != null)
            {
                _details.Add(DetailTitle("角色演出"));

                DrawPresetKeyPicker(
                    "表情",
                    line.Speaker.Expressions,
                    line.ExpressionKey,
                    v =>
                    {
                        Write("_expressionKey", p => p.stringValue = v);
                        DrawLines();
                        UpdateWarning();
                    });

                DrawPresetKeyPicker(
                    "动作",
                    line.Speaker.Actions,
                    line.ActionKey,
                    v =>
                    {
                        Write("_actionKey", p => p.stringValue = v);
                        DrawLines();
                        UpdateWarning();
                    });

                var facing = new PopupField<DialogueFacingMode>("朝向", new List<DialogueFacingMode>
                {
                    DialogueFacingMode.None, DialogueFacingMode.Player, DialogueFacingMode.Character
                }, line.FacingMode, FacingLabel, FacingLabel);
                facing.RegisterValueChangedCallback(evt =>
                {
                    Write("_facingMode", p => p.intValue = (int)evt.newValue);
                    DrawDetails();
                });
                _details.Add(facing);

                if (line.FacingMode == DialogueFacingMode.Character)
                {
                    _details.Add(CharacterPicker("朝向目标", "请选择角色", line.FacingTarget, value =>
                    {
                        Write("_facingTarget", p => p.objectReferenceValue = value);
                        UpdateWarning();
                    }));
                }
            }
            else
            {
                _details.Add(Hint("当前句为「旁白」，已自动隐藏表情、动作与朝向配置。"));
            }

            // Section 3: Audio & Signal (with ▶ Preview!)
            bool hasAudioOrSignal = line.HasAudio || !string.IsNullOrWhiteSpace(line.SignalKey);
            var audioFoldout = new Foldout { text = "语音、音效与信号钩子", value = hasAudioOrSignal };
            audioFoldout.Add(BuildAudioRow("语音", line.Voice, clip =>
            {
                Write("_voice", p => p.objectReferenceValue = clip);
                DrawLines();
                DrawDetails();
            }));
            AddExternalKeyPicker(audioFoldout, "语音 CueId (可选)", "dialogue-line-voice-cue",
                DialogueExternalKeyRegistry.AudioCueKeys, line.VoiceCueId, v =>
                {
                    Write("_voiceCueId", p => p.stringValue = v);
                    DrawLines();
                }, "优先通过外部音频服务（如 WWAudio）按 CueId 播放；未填或未命中时回退上方 AudioClip");
            audioFoldout.Add(BuildAudioRow("音效", line.SoundEffect, clip =>
            {
                Write("_soundEffect", p => p.objectReferenceValue = clip);
                DrawLines();
                DrawDetails();
            }));
            AddExternalKeyPicker(audioFoldout, "音效 CueId (可选)", "dialogue-line-sfx-cue",
                DialogueExternalKeyRegistry.AudioCueKeys, line.SoundEffectCueId, v =>
                {
                    Write("_soundEffectCueId", p => p.stringValue = v);
                    DrawLines();
                }, "优先通过外部音频服务（如 WWAudio）按 CueId 播放；未填或未命中时回退上方 AudioClip");
            AddExternalKeyPicker(audioFoldout, "信号键 (可选)", "dialogue-line-signal",
                DialogueExternalKeyRegistry.SignalKeys, line.SignalKey, v =>
                {
                    Write("_signalKey", p => p.stringValue = v);
                    DrawLines();
                }, "播到此句时通过 DialogueService.SignalRaised 派发轻量事件，例如 toggle_umbrella / give_reward");
            _details.Add(audioFoldout);

            UpdateWarning();
            _details.Add(notice);
        }

        private void AddExternalKeyPicker(
            VisualElement host,
            string label,
            string fieldName,
            IReadOnlyList<DialogueKeyPreset> presets,
            string currentKey,
            Action<string> onChanged,
            string tooltip = null)
        {
            if (presets == null || presets.Count == 0)
            {
                var fallback = TextEditor(label, fieldName, currentKey, onChanged);
                if (!string.IsNullOrEmpty(tooltip))
                    fallback.tooltip = tooltip;
                host.Add(fallback);
                return;
            }

            var choices = new List<string> { string.Empty };
            var labelMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [string.Empty] = "无"
            };

            foreach (var p in presets)
            {
                if (p == null || string.IsNullOrWhiteSpace(p.Key))
                    continue;
                if (!labelMap.ContainsKey(p.Key))
                {
                    choices.Add(p.Key);
                    labelMap[p.Key] = p.Label;
                }
            }
            choices.Add(CustomKeySentinel);
            labelMap[CustomKeySentinel] = "自定义输入…";

            string normalized = currentKey ?? string.Empty;
            string matchedChoice = choices.FirstOrDefault(c => c != CustomKeySentinel && string.Equals(c, normalized, StringComparison.OrdinalIgnoreCase));
            bool isCustom = !string.IsNullOrEmpty(normalized) && matchedChoice == null;
            string initialValue = isCustom ? CustomKeySentinel : (matchedChoice ?? string.Empty);

            var customField = new TextField(label + "（自定义）") { name = fieldName };
            customField.SetValueWithoutNotify(normalized);
            customField.style.display = isCustom ? DisplayStyle.Flex : DisplayStyle.None;
            customField.RegisterValueChangedCallback(evt => onChanged(evt.newValue));

            var dropdown = new PopupField<string>(
                label,
                choices,
                initialValue,
                k => labelMap.TryGetValue(k, out var text) ? text : k,
                k => labelMap.TryGetValue(k, out var text) ? text : k);
            if (!string.IsNullOrEmpty(tooltip))
                dropdown.tooltip = tooltip;

            dropdown.RegisterValueChangedCallback(evt =>
            {
                if (evt.newValue == CustomKeySentinel)
                {
                    customField.style.display = DisplayStyle.Flex;
                    customField.Focus();
                }
                else
                {
                    customField.style.display = DisplayStyle.None;
                    customField.SetValueWithoutNotify(evt.newValue);
                    onChanged(evt.newValue);
                }
            });

            host.Add(dropdown);
            host.Add(customField);
        }

        private void DrawPresetKeyPicker(
            string label,
            IReadOnlyList<DialogueKeyPreset> presets,
            string currentKey,
            Action<string> onChanged)
        {
            if (presets == null || presets.Count == 0)
            {
                var fallback = TextEditor(label + "键", "dialogue-key-" + label, currentKey, onChanged);
                fallback.tooltip = "在左侧选中角色并配置「一键同步表情与动作键」后，此处将自动变为下拉选项。";
                _details.Add(fallback);
                return;
            }

            var choices = new List<string> { string.Empty };
            var labelMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [string.Empty] = "无（不切换）"
            };

            foreach (var p in presets)
            {
                if (p == null || string.IsNullOrWhiteSpace(p.Key))
                    continue;
                if (!labelMap.ContainsKey(p.Key))
                {
                    choices.Add(p.Key);
                    labelMap[p.Key] = p.Label;
                }
            }
            choices.Add(CustomKeySentinel);
            labelMap[CustomKeySentinel] = "自定义输入…";

            string normalized = currentKey ?? string.Empty;
            string matchedChoice = choices.FirstOrDefault(c => c != CustomKeySentinel && string.Equals(c, normalized, StringComparison.OrdinalIgnoreCase));
            bool isCustom = !string.IsNullOrEmpty(normalized) && matchedChoice == null;
            string initialValue = isCustom ? CustomKeySentinel : (matchedChoice ?? string.Empty);

            var customField = new TextField(label + "自定义键");
            customField.SetValueWithoutNotify(normalized);
            customField.style.display = isCustom ? DisplayStyle.Flex : DisplayStyle.None;
            customField.RegisterValueChangedCallback(evt => onChanged(evt.newValue));

            var dropdown = new PopupField<string>(
                label,
                choices,
                initialValue,
                k => labelMap.TryGetValue(k, out var text) ? text : k,
                k => labelMap.TryGetValue(k, out var text) ? text : k);

            dropdown.RegisterValueChangedCallback(evt =>
            {
                if (evt.newValue == CustomKeySentinel)
                {
                    customField.style.display = DisplayStyle.Flex;
                    customField.Focus();
                }
                else
                {
                    customField.style.display = DisplayStyle.None;
                    customField.SetValueWithoutNotify(evt.newValue);
                    onChanged(evt.newValue);
                }
            });

            _details.Add(dropdown);
            _details.Add(customField);
        }

        private VisualElement BuildAudioRow(string label, AudioClip clip, Action<AudioClip> changed)
        {
            var row = new VisualElement();
            row.AddToClassList("dialogue-horizontal");
            var field = AssetEditor(label, "dialogue-audio-" + label, clip, changed);
            field.AddToClassList("dialogue-grow");
            row.Add(field);

            var playBtn = ActionButton("▶", "dialogue-play-audio", () => DialogueAudioPreviewUtility.Play(clip));
            playBtn.tooltip = "试听";
            playBtn.AddToClassList("dialogue-mini-btn");
            playBtn.SetEnabled(clip != null);
            row.Add(playBtn);

            var stopBtn = ActionButton("■", "dialogue-stop-audio", DialogueAudioPreviewUtility.StopAll);
            stopBtn.tooltip = "停止试听";
            stopBtn.AddToClassList("dialogue-mini-btn");
            stopBtn.SetEnabled(clip != null);
            row.Add(stopBtn);

            return row;
        }

        private void ShowEntryWarnings(HelpBox notice, DialogueEntry entry, int index)
        {
            if (entry == null) return;
            var isEventTrigger = (entry.Triggers & DialogueTrigger.Event) != 0;
            using var serialized = new SerializedObject(_database);
            var missingConversation = IsMissing(serialized.FindProperty(Item("_entries", index, "_conversation")));
            ShowWarnings(notice,
                (string.IsNullOrWhiteSpace(entry.Id), "此入口缺少稳定 ID。"),
                (IsMissing(serialized.FindProperty(Item("_entries", index, "_owner"))) ||
                 (entry.Owner && !_database.Characters.Contains(entry.Owner)), "所属角色引用无效，请重新选择。"),
                (!entry.Conversation, missingConversation ? "会话引用已丢失。" : "请关联一个会话。"),
                (entry.Conversation && string.IsNullOrWhiteSpace(entry.Conversation.Title), "请填写会话标题。"),
                (entry.Conversation && entry.Conversation.DefaultStyle == DialoguePresentationStyle.Custom &&
                 string.IsNullOrWhiteSpace(entry.Conversation.CustomStyleKey), "自定义形式需要填写 CustomStyleKey。"),
                (entry.Triggers == DialogueTrigger.None, "未勾选自动触发，此入口仅可通过代码或 Trigger 直接调用。"),
                (isEventTrigger && string.IsNullOrWhiteSpace(entry.TriggerEventKey), "事件触发需要填写触发事件键。"),
                (entry.Weight <= 0, "权重 <= 0 时不会被选中。"));
        }

        private void ShowLineWarnings(HelpBox notice, DialogueConversation conversation, int index)
        {
            var line = conversation.Lines[index];
            using var serialized = new SerializedObject(conversation);
            bool exprMismatch = line.Speaker && !string.IsNullOrWhiteSpace(line.ExpressionKey) &&
                                line.Speaker.Expressions.Count > 0 && !line.Speaker.HasExpressionKey(line.ExpressionKey);
            bool actionMismatch = line.Speaker && !string.IsNullOrWhiteSpace(line.ActionKey) &&
                                  line.Speaker.Actions.Count > 0 && !line.Speaker.HasActionKey(line.ActionKey);

            ShowWarnings(notice,
                (string.IsNullOrWhiteSpace(line.Id), "此台词缺少稳定 ID。"),
                (IsMissing(serialized.FindProperty(Item("_lines", index, "_speaker"))) ||
                 (line.Speaker && !_database.Characters.Contains(line.Speaker)), "说话人引用无效。"),
                (line.PresentationOverride == DialoguePresentationStyle.Custom && string.IsNullOrWhiteSpace(line.CustomStyleKey),
                    "覆盖形式为自定义时请填写 CustomStyleKey。"),
                (line.Speaker && line.FacingMode == DialogueFacingMode.Character &&
                 (!line.FacingTarget || !_database.Characters.Contains(line.FacingTarget)), "请选择库内的朝向目标。"),
                (exprMismatch, $"表情键「{line.ExpressionKey}」不在该角色预设列表中（可能是拼写错误）。"),
                (actionMismatch, $"动作键「{line.ActionKey}」不在该角色预设列表中（可能是拼写错误）。"),
                (IsMissing(serialized.FindProperty(Item("_lines", index, "_voice"))), "语音引用已丢失。"),
                (IsMissing(serialized.FindProperty(Item("_lines", index, "_soundEffect"))), "音效引用已丢失。"));
        }

        private void SyncAllCharacters()
        {
            if (!_database)
                return;

            int synced = 0;
            foreach (var c in _database.Characters)
            {
                if (!c) continue;
                var src = DialogueKeySyncRegistry.LoadSyncSource(c);
                if (src && DialogueKeySyncRegistry.TrySyncCharacter(c, src, out _))
                    synced++;
            }

            ShowNotification(new GUIContent(synced > 0
                ? $"已同步 {synced} 个角色的表情与动作清单"
                : "没有配置同步源的角色（请在角色属性里拖入动画源）"));
            Refresh();
        }

        private void CleanupSubAssets()
        {
            if (!_database)
                return;

            int removed = DialogueAssetActions.CleanupOrphanSubAssets(_database);
            ShowNotification(new GUIContent(removed > 0 ? $"已清理 {removed} 个冗余子资产" : "数据库很干净，没有孤儿子资产"));
        }

        private PopupField<string> CompletionPicker(DialogueEntry entry, string currentId, Action<string> changed)
        {
            var choices = new List<string> { string.Empty };
            choices.AddRange(_database.Entries
                .Where(c => c != null && c.Id != entry.Id && !string.IsNullOrEmpty(c.Id))
                .Select(c => c.Id)
                .Distinct());
            var selected = currentId ?? string.Empty;
            if (!choices.Contains(selected))
                choices.Add(selected);

            string LabelFor(string id)
            {
                if (string.IsNullOrEmpty(id)) return "请选择入口";
                var candidate = FindEntry(id);
                return candidate == null
                    ? "无效 · " + id
                    : $"{CharacterLabel(candidate.Owner, "公共")} / [{candidate.GroupTag}] {ConversationLabel(candidate.Conversation)}";
            }

            var picker = new PopupField<string>("目标入口", choices, selected, LabelFor, LabelFor);
            picker.RegisterValueChangedCallback(evt => changed(evt.newValue));
            return picker;
        }

        private PopupField<DialogueCharacter> CharacterPicker(string label, string emptyLabel, DialogueCharacter current, Action<DialogueCharacter> changed)
        {
            var choices = new List<DialogueCharacter> { null };
            choices.AddRange(_database.Characters.Where(c => c).Distinct());
            var outside = current && !choices.Contains(current);
            if (outside)
                choices.Add(current);
            string Format(DialogueCharacter c) => CharacterLabel(c, emptyLabel) + (outside && c == current ? "（未收录）" : string.Empty);

            var selectedIndex = current ? choices.IndexOf(current) : 0;
            var picker = new PopupField<DialogueCharacter>(label, choices, selectedIndex, Format, Format);
            picker.RegisterValueChangedCallback(evt => changed(evt.newValue));
            return picker;
        }

        private void AddCharacter()
        {
            var character = DialogueAssetActions.CreateCharacter(_database, "新角色");
            if (!character) return;
            _characterSearch = string.Empty;
            rootVisualElement.Q<ToolbarSearchField>("dialogue-character-search")?.SetValueWithoutNotify(_characterSearch);
            SelectCharacter(character);
            _details.Q<TextField>("dialogue-character-name")?.Focus();
        }

        private void AddEntry(DialogueEntryTemplate template)
        {
            if (!_database) return;
            var id = DialogueAssetActions.AddEntryFromTemplate(_database, _character, template);
            SelectEntry(id);
        }

        private void InsertLine(DialogueConversation conversation, int index)
        {
            var id = DialogueAssetActions.InsertLine(conversation, index, _character);
            _lineId = id;
            _selection = SelectionKind.Line;
            Refresh();
            foreach (var row in _lines.Query<VisualElement>("dialogue-line").Build().ToList())
            {
                if (!Equals(row.userData, id)) continue;
                row.schedule.Execute(() =>
                {
                    _lines.ScrollTo(row);
                    row.Q<TextField>("dialogue-line-text")?.Focus();
                });
                break;
            }
        }

        private void MoveLine(DialogueConversation conversation, string id, int targetIndex)
        {
            DialogueAssetActions.MoveLine(conversation, id, targetIndex);
            Refresh();
        }

        private void SelectCharacter(DialogueCharacter character)
        {
            if (_character != character)
            {
                _entryId = null;
                _lineId = null;
            }
            _character = character;
            _selection = SelectionKind.Character;
            Refresh();
        }

        private void SelectEntry(string id)
        {
            _entryId = id;
            _lineId = null;
            _selection = SelectionKind.Entry;
            Refresh();
        }

        private void SelectLine(string id)
        {
            if (_selection == SelectionKind.Line && _lineId == id)
                return;

            _lineId = id;
            _selection = SelectionKind.Line;
            _lines.Query<VisualElement>("dialogue-line").ForEach(row =>
                row.EnableInClassList("dialogue-selected-line", Equals(row.userData, id)));
            DrawDetails();
        }

        private void Edit(Object target, string path, Action<SerializedProperty> change)
        {
            using var serialized = new SerializedObject(target);
            var property = serialized.FindProperty(path);
            if (property == null) return;

            change(property);
            if (!serialized.ApplyModifiedProperties()) return;

            QueueSave(target);
        }

        private void QueueSave(params Object[] assets)
        {
            foreach (var asset in assets)
            {
                if (asset && EditorUtility.IsDirty(asset))
                    _editedAssets.Add(asset);
            }
            if (_editedAssets.Count == 0) return;

            _scheduledSave?.Pause();
            _scheduledSave = rootVisualElement.schedule.Execute(SaveEdits).StartingIn(400);
        }

        private void SaveEdits()
        {
            _scheduledSave?.Pause();
            _scheduledSave = null;
            foreach (var asset in _editedAssets)
            {
                if (asset && AssetDatabase.Contains(asset))
                    AssetDatabase.SaveAssetIfDirty(asset);
            }
            _editedAssets.Clear();
        }

        private void OnUndoRedo()
        {
            QueueSave(_database, _character, FindEntry(_entryId)?.Conversation);
            Refresh();
        }

        private DialogueEntry FindEntry(string id)
        {
            var index = FindEntryIndex(id);
            return index >= 0 ? _database.Entries[index] : null;
        }

        private bool MatchesScope(DialogueEntry entry) =>
            entry.Owner == _character || (!_character && !_database.Characters.Contains(entry.Owner));

        private bool MatchesEntrySearch(DialogueEntry entry)
        {
            if (string.IsNullOrEmpty(_entrySearch))
                return true;

            if (entry.GroupTag.IndexOf(_entrySearch, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            if (!string.IsNullOrEmpty(entry.TriggerEventKey) &&
                entry.TriggerEventKey.IndexOf(_entrySearch, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            if (entry.Conversation)
            {
                if (!string.IsNullOrEmpty(entry.Conversation.Title) &&
                    entry.Conversation.Title.IndexOf(_entrySearch, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
                foreach (var line in entry.Conversation.Lines)
                {
                    if (line != null && !string.IsNullOrEmpty(line.Text) &&
                        line.Text.IndexOf(_entrySearch, StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
            }
            return false;
        }

        private int FindEntryIndex(string id)
        {
            if (!_database || id == null) return -1;
            for (var index = 0; index < _database.Entries.Count; index++)
            {
                if (_database.Entries[index]?.Id == id)
                    return index;
            }
            return -1;
        }

        private static int FindLineIndex(DialogueConversation conversation, string id)
        {
            if (!conversation || id == null) return -1;
            for (var index = 0; index < conversation.Lines.Count; index++)
            {
                if (conversation.Lines[index]?.Id == id)
                    return index;
            }
            return -1;
        }

        private static string Item(string array, int index, string field) => $"{array}.Array.data[{index}].{field}";

        private static bool IsMissing(SerializedProperty property) =>
            property != null && !property.objectReferenceValue && property.objectReferenceInstanceIDValue != 0;

        private static string CharacterLabel(DialogueCharacter character, string empty = "未指定") =>
            !character ? empty : string.IsNullOrWhiteSpace(character.DisplayName) ? character.name : character.DisplayName;

        private static string ConversationLabel(DialogueConversation conversation) =>
            !conversation ? "未关联会话" : string.IsNullOrWhiteSpace(conversation.Title) ? conversation.name : conversation.Title;

        private static string StyleLabel(DialoguePresentationStyle style) => style switch
        {
            DialoguePresentationStyle.Inherit => "跟随会话默认",
            DialoguePresentationStyle.DialogueBox => "底部对话框",
            DialoguePresentationStyle.SpeechBubble => "头顶气泡",
            DialoguePresentationStyle.BarkSubtitle => "轻字幕 / 边走边聊",
            DialoguePresentationStyle.WorldSpaceText => "3D 世界空间字",
            DialoguePresentationStyle.Thought => "内心独白 / 心理活动",
            DialoguePresentationStyle.Custom => "自定义载体",
            _ => style.ToString()
        };

        private static string ShortStyleLabel(DialoguePresentationStyle style) => style switch
        {
            DialoguePresentationStyle.DialogueBox => "底部框",
            DialoguePresentationStyle.SpeechBubble => "气泡",
            DialoguePresentationStyle.BarkSubtitle => "轻字幕",
            DialoguePresentationStyle.WorldSpaceText => "3D字",
            DialoguePresentationStyle.Thought => "独白",
            DialoguePresentationStyle.Custom => "自定义",
            _ => "跟随"
        };

        private static string InterruptLabel(DialogueInterruptPolicy policy) => policy switch
        {
            DialogueInterruptPolicy.RejectIfBusy => "忙碌时拒绝",
            DialogueInterruptPolicy.InterruptLowerPriority => "打断低优先/非阻塞",
            DialogueInterruptPolicy.AlwaysInterrupt => "强制打断当前",
            _ => policy.ToString()
        };

        private static string ConditionKindLabel(DialogueConditionKind kind) => kind switch
        {
            DialogueConditionKind.EventCompleted => "事件已完成",
            DialogueConditionKind.EventNotCompleted => "事件未完成",
            DialogueConditionKind.EntryCompleted => "某入口已播完",
            DialogueConditionKind.EntryNotCompleted => "某入口未播完",
            DialogueConditionKind.AffinityAtLeast => "好感度 ≥",
            DialogueConditionKind.AffinityAtMost => "好感度 ≤",
            DialogueConditionKind.CustomFlag => "自定义状态 Flag",
            _ => kind.ToString()
        };

        private static string FacingLabel(DialogueFacingMode mode) => mode switch
        {
            DialogueFacingMode.Player => "面向玩家",
            DialogueFacingMode.Character => "面向指定角色",
            _ => "保持朝向"
        };

        private static Label MiniBadge(string text, string styleClass)
        {
            var badge = new Label(text);
            badge.AddToClassList("dialogue-mini-badge");
            badge.AddToClassList(styleClass);
            return badge;
        }

        private static TwoPaneSplitView Split(string name, int fixedIndex, float size, TwoPaneSplitViewOrientation orientation) =>
            new(fixedIndex, size, orientation) { name = name, viewDataKey = name };

        private static VisualElement Panel(float minWidth, float minHeight)
        {
            var panel = new VisualElement();
            panel.AddToClassList("dialogue-panel");
            panel.style.minWidth = minWidth;
            panel.style.minHeight = minHeight;
            return panel;
        }

        private static ScrollView Content(string name)
        {
            var scroll = new ScrollView { name = name };
            scroll.AddToClassList("dialogue-grow");
            scroll.AddToClassList("dialogue-content");
            return scroll;
        }

        private static VisualElement Header(Label label)
        {
            var header = new VisualElement();
            header.AddToClassList("dialogue-header");
            label.AddToClassList("dialogue-header-title");
            header.Add(label);
            return header;
        }

        private static Label DetailTitle(string text)
        {
            var title = new Label(text);
            title.AddToClassList("dialogue-detail-title");
            return title;
        }

        private static Label Hint(string text)
        {
            var hint = new Label(text);
            hint.AddToClassList("dialogue-hint");
            return hint;
        }

        private static Button ActionButton(string text, string name, Action clicked) => new(clicked) { text = text, name = name };

        private static TextField ReadOnlyId(string id, string label = "稳定 ID")
        {
            var field = new TextField(label) { name = "dialogue-stable-id", isReadOnly = true, tooltip = id };
            field.SetValueWithoutNotify(id ?? string.Empty);
            return field;
        }

        private static TextField TextEditor(string label, string name, string value, Action<string> changed)
        {
            var field = new TextField(label) { name = name };
            field.SetValueWithoutNotify(value ?? string.Empty);
            field.RegisterValueChangedCallback(evt => changed(evt.newValue));
            return field;
        }

        private static IntegerField IntegerEditor(string label, string name, int value, Action<int> changed)
        {
            var field = new IntegerField(label) { name = name };
            field.SetValueWithoutNotify(value);
            field.RegisterValueChangedCallback(evt => changed(evt.newValue));
            return field;
        }

        private static ObjectField AssetEditor<T>(string label, string name, T value, Action<T> changed) where T : Object
        {
            var field = new ObjectField(label) { name = name, objectType = typeof(T), allowSceneObjects = false };
            field.SetValueWithoutNotify(value);
            field.RegisterValueChangedCallback(evt => changed(evt.newValue as T));
            return field;
        }

        private static HelpBox Warning() => new(string.Empty, HelpBoxMessageType.Warning) { name = "dialogue-warnings" };

        private static void ShowWarnings(HelpBox notice, params (bool applies, string message)[] warnings)
        {
            notice.text = string.Join("\n", warnings.Where(w => w.applies).Select(w => w.message));
            notice.style.display = notice.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
