using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace WWDialogue.Editor
{
    public sealed class DialogueEditorWindow : EditorWindow
    {
        private enum SelectionKind { Character, Entry, Line }

        private static readonly List<DialogueCategory> Categories = new()
        {
            DialogueCategory.First, DialogueCategory.Second, DialogueCategory.Daily,
            DialogueCategory.AfterEvent, DialogueCategory.Story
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
        private Label _conversationTitle;
        private Button _addCharacter;
        private Button _addLine;
        private string _search = string.Empty;

        [MenuItem("Tools/WWDialogue/对话编辑器")]
        public static void Open()
        {
            Open(Selection.activeObject as DialogueDatabase);
        }

        public static void Open(DialogueDatabase database)
        {
            var window = GetWindow<DialogueEditorWindow>();
            window.titleContent = new GUIContent("WWDialogue");
            window.minSize = new Vector2(800, 460);
            if (database)
                window.SetDatabase(database);
            window.Show();
        }

        private void OnEnable() => Undo.undoRedoPerformed += OnUndoRedo;

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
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
            }) { text = "新建数据库", name = "dialogue-create-database" });
            toolbar.Add(new ToolbarButton(() => DialogueDiagnosticsWindow.Open(_database))
            {
                text = "校验与试算", name = "dialogue-open-diagnostics"
            });
            root.Add(toolbar);

            var leftSplit = Split("dialogue-left-split", 0, 188, TwoPaneSplitViewOrientation.Horizontal);
            var rightSplit = Split("dialogue-right-split", 1, 294, TwoPaneSplitViewOrientation.Horizontal);
            var centerSplit = Split("dialogue-center-split", 0, 274, TwoPaneSplitViewOrientation.Vertical);
            leftSplit.AddToClassList("dialogue-grow");
            rightSplit.style.minWidth = 505;
            centerSplit.style.minWidth = 260;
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
            var panel = Panel(145, 0);
            var header = Header(new Label("角色"));
            _addCharacter = ActionButton("新建", "dialogue-add-character", AddCharacter);
            header.Add(_addCharacter);
            panel.Add(header);

            var search = new ToolbarSearchField { name = "dialogue-character-search" };
            search.SetValueWithoutNotify(_search);
            search.RegisterValueChangedCallback(evt =>
            {
                _search = evt.newValue.Trim();
                DrawCharacters();
            });
            panel.Add(search);
            _characters = Content("dialogue-characters");
            panel.Add(_characters);
            return panel;
        }

        private VisualElement BuildEntries()
        {
            var panel = Panel(0, 98);
            panel.Add(Header(new Label("对话入口")));
            _entries = Content("dialogue-entries");
            panel.Add(_entries);
            return panel;
        }

        private VisualElement BuildLines()
        {
            var panel = Panel(0, 128);
            _conversationTitle = new Label("台词");
            var header = Header(_conversationTitle);
            _addLine = ActionButton("添加台词", "dialogue-add-line", () =>
            {
                var conversation = FindEntry(_entryId)?.Conversation;
                if (conversation)
                    InsertLine(conversation, conversation.Lines.Count);
            });
            header.Add(_addLine);
            panel.Add(header);
            _lines = Content("dialogue-lines");
            panel.Add(_lines);
            return panel;
        }

        private VisualElement BuildDetails()
        {
            var panel = Panel(245, 0);
            panel.Add(Header(new Label("属性")));
            _details = Content("dialogue-details");
            panel.Add(_details);
            return panel;
        }

        private void SetDatabase(DialogueDatabase database)
        {
            if (_database != database)
            {
                SaveEdits();
                _database = database;
                _character = database ? database.Characters.FirstOrDefault(character => character) : null;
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

            _characters.Add(RowButton("公共剧情", "dialogue-public-story", !_character, () => SelectCharacter(null)));
            foreach (var character in _database.Characters.Distinct())
            {
                if (!character)
                    continue;
                var title = CharacterLabel(character);
                if (title.IndexOf(_search, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                var button = RowButton(title, "dialogue-character", _character == character, () => SelectCharacter(character));
                button.userData = character;
                _characters.Add(button);
            }

            if (_database.Characters.Any(character => !character))
                _characters.Add(new HelpBox("数据库的角色列表有丢失引用，请在数据库资产中检查。", HelpBoxMessageType.Warning));
        }

        private void DrawEntries()
        {
            _entries.Clear();
            if (!_database)
            {
                _entries.Add(Hint("在上方选择已有数据库，或新建数据库。"));
                return;
            }

            var scopedEntries = _database.Entries.Where(entry => entry != null && MatchesScope(entry)).ToList();
            foreach (var category in Categories)
            {
                var header = Header(new Label(CategoryLabel(category)));
                header.AddToClassList("dialogue-category");
                header.Add(ActionButton("新增", "dialogue-add-entry-" + category.ToString().ToLowerInvariant(), () => AddEntry(category)));
                _entries.Add(header);

                foreach (var entry in scopedEntries.Where(entry => entry.Category == category))
                {
                    var row = new VisualElement();
                    row.AddToClassList("dialogue-horizontal");
                    var label = ConversationLabel(entry.Conversation);
                    if (category == DialogueCategory.Daily)
                        label += $"  ·  权重 {entry.Weight}";
                    var button = RowButton(label, "dialogue-entry", entry.Id == _entryId, () => SelectEntry(entry.Id));
                    button.userData = entry.Id;
                    button.AddToClassList("dialogue-grow");
                    row.Add(button);
                    row.Add(ActionButton("移除", "dialogue-remove-entry", () =>
                    {
                        DialogueAssetActions.RemoveEntry(_database, entry.Id);
                        Refresh();
                    }));
                    _entries.Add(row);
                }
            }
        }

        private void DrawLines()
        {
            var entry = FindEntry(_entryId);
            var conversation = entry?.Conversation;
            _lines.Clear();
            _conversationTitle.text = conversation ? "台词 · " + ConversationLabel(conversation) : "台词";
            _conversationTitle.tooltip = _conversationTitle.text;
            _addLine.SetEnabled(conversation);
            if (!conversation)
            {
                if (_database)
                    _lines.Add(Hint(entry == null ? "选择一个对话入口。" : "请在入口属性中选一个会话。"));
                return;
            }

            if (conversation.Lines.Count == 0)
                _lines.Add(Hint("添加第一句台词。"));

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
            var speaker = CharacterPicker(null, "旁白", line.Speaker, character =>
            {
                Edit(conversation, Item("_lines", index, "_speaker"), property => property.objectReferenceValue = character);
                if (_selection == SelectionKind.Line && _lineId == id)
                    DrawDetails();
            });
            speaker.name = "dialogue-line-speaker";
            speaker.AddToClassList("dialogue-grow");
            controls.Add(speaker);

            var up = ActionButton("↑", "dialogue-move-line-up", () => MoveLine(conversation, id, index - 1));
            up.tooltip = "上移台词";
            up.SetEnabled(index > 0);
            controls.Add(up);
            var down = ActionButton("↓", "dialogue-move-line-down", () => MoveLine(conversation, id, index + 1));
            down.tooltip = "下移台词";
            down.SetEnabled(index < conversation.Lines.Count - 1);
            controls.Add(down);
            var insert = ActionButton("插入", "dialogue-insert-line", () => InsertLine(conversation, index + 1));
            insert.tooltip = "在这句后插入台词";
            controls.Add(insert);
            controls.Add(ActionButton("移除", "dialogue-remove-line", () =>
            {
                DialogueAssetActions.RemoveLine(conversation, id);
                Refresh();
            }));
            row.Add(controls);

            var text = new TextField { name = "dialogue-line-text", multiline = true };
            text.AddToClassList("dialogue-line-text");
            text.SetValueWithoutNotify(line.Text ?? string.Empty);
            text.RegisterValueChangedCallback(evt =>
                Edit(conversation, Item("_lines", index, "_text"), property => property.stringValue = evt.newValue));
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
                _details.Add(Hint("公共剧情可由事件触发，也可由游戏逻辑按入口 ID 调用。"));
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
                Edit(character, "_displayName", property => property.stringValue = value);
                DrawCharacters();
                UpdateWarning();
            }));
            _details.Add(AssetEditor("头像", "dialogue-character-portrait", character.Portrait, value =>
            {
                Edit(character, "_portrait", property => property.objectReferenceValue = value);
                UpdateWarning();
            }));
            UpdateWarning();
            _details.Add(notice);
            _details.Add(ActionButton("定位角色资产", "dialogue-ping-character", () => EditorGUIUtility.PingObject(character)));
        }

        private void DrawEntryDetails(DialogueEntry entry)
        {
            var index = FindEntryIndex(entry.Id);
            void Write(string field, Action<SerializedProperty> change) => Edit(_database, Item("_entries", index, field), change);
            var notice = Warning();
            void UpdateWarning() => ShowEntryWarnings(notice, FindEntry(entry.Id), index);

            _details.Add(DetailTitle("入口规则"));
            _details.Add(ReadOnlyId(entry.Id));
            var owner = CharacterPicker("所属角色", "公共剧情", entry.Owner, value =>
            {
                Write("_owner", property => property.objectReferenceValue = value);
                _character = value;
                Refresh();
            });
            owner.name = "dialogue-entry-owner";
            _details.Add(owner);

            var category = new PopupField<DialogueCategory>("类别", Categories, entry.Category, CategoryLabel, CategoryLabel)
            {
                name = "dialogue-entry-category"
            };
            category.RegisterValueChangedCallback(evt =>
            {
                Write("_category", property => property.enumValueIndex = (int)evt.newValue);
                Refresh();
            });
            _details.Add(category);

            _details.Add(AssetEditor("会话", "dialogue-entry-conversation", entry.Conversation, value =>
            {
                Write("_conversation", property => property.objectReferenceValue = value);
                _lineId = null;
                Refresh();
            }));
            if (entry.Conversation)
            {
                var conversation = entry.Conversation;
                _details.Add(ReadOnlyId(conversation.Id, "会话 ID"));
                _details.Add(TextEditor("会话标题", "dialogue-conversation-title", conversation.Title, value =>
                {
                    Edit(conversation, "_title", property => property.stringValue = value);
                    _conversationTitle.text = "台词 · " + ConversationLabel(conversation);
                    _conversationTitle.tooltip = _conversationTitle.text;
                    DrawEntries();
                    UpdateWarning();
                }));
            }

            _details.Add(DetailTitle("触发与条件"));
            foreach (var (trigger, label) in new[]
                     {
                         (DialogueTrigger.Proximity, "靠近"), (DialogueTrigger.Click, "点击"),
                         (DialogueTrigger.Event, "事件触发")
                     })
            {
                var toggle = new Toggle(label) { name = "dialogue-trigger-" + trigger.ToString().ToLowerInvariant() };
                toggle.SetValueWithoutNotify((entry.Triggers & trigger) != 0);
                toggle.RegisterValueChangedCallback(evt =>
                {
                    Write("_triggers", property => property.intValue = evt.newValue
                        ? property.intValue | (int)trigger : property.intValue & ~(int)trigger);
                    UpdateWarning();
                });
                _details.Add(toggle);
            }

            var triggerKey = TextEditor("触发事件键", "dialogue-trigger-event-key", entry.TriggerEventKey, value =>
            {
                Write("_triggerEventKey", property => property.stringValue = value);
                UpdateWarning();
            });
            triggerKey.tooltip = "选择事件触发时，通知此事件键会尝试启动会话。";
            _details.Add(triggerKey);
            var requiredKey = TextEditor("前置事件键", "dialogue-required-event-key", entry.RequiredEventKey, value =>
            {
                Write("_requiredEventKey", property => property.stringValue = value);
                UpdateWarning();
            });
            requiredKey.tooltip = "该事件发生后，入口才可用。";
            _details.Add(requiredKey);

            var affinityCharacter = CharacterPicker("好感度对象", "不限好感度", entry.AffinityCharacter, value =>
            {
                Write("_affinityCharacter", property => property.objectReferenceValue = value);
                DrawDetails();
            });
            affinityCharacter.name = "dialogue-entry-affinity-character";
            _details.Add(affinityCharacter);
            if (entry.AffinityCharacter)
            {
                var minimumAffinity = IntegerEditor("最低好感度", "dialogue-entry-minimum-affinity", entry.MinimumAffinity,
                    value => Write("_minimumAffinity", property => property.intValue = value));
                minimumAffinity.tooltip = "同时配置前置事件时，两个条件都需要满足。";
                _details.Add(minimumAffinity);
            }

            var previous = CompletionPicker(entry, value =>
            {
                Write("_requiredCompletedEntryId", property => property.stringValue = value);
                UpdateWarning();
            });
            _details.Add(previous);
            _details.Add(IntegerEditor("优先级", "dialogue-entry-priority", entry.Priority, value =>
                Write("_priority", property => property.intValue = value)));
            var limit = IntegerEditor("完成次数上限", "dialogue-entry-play-limit", entry.PlayLimit, value =>
                Write("_playLimit", property => property.intValue = Mathf.Max(0, value)));
            limit.tooltip = "0 表示不限次数。";
            limit.RegisterValueChangedCallback(_ => limit.SetValueWithoutNotify(FindEntry(entry.Id).PlayLimit));
            _details.Add(limit);
            if (entry.Category == DialogueCategory.Daily)
            {
                var weight = new IntegerField("权重") { name = "dialogue-entry-weight" };
                weight.SetValueWithoutNotify(entry.Weight);
                weight.tooltip = "相同优先级的日常入口按权重随机。";
                weight.RegisterValueChangedCallback(evt =>
                {
                    var value = Mathf.Max(0, evt.newValue);
                    Write("_weight", property => property.intValue = value);
                    weight.SetValueWithoutNotify(value);
                    DrawEntries();
                    UpdateWarning();
                });
                _details.Add(weight);
            }

            UpdateWarning();
            _details.Add(notice);
        }

        private void DrawLineDetails(DialogueConversation conversation, int index)
        {
            var line = conversation.Lines[index];
            void Write(string field, Action<SerializedProperty> change) => Edit(conversation, Item("_lines", index, field), change);
            var notice = Warning();
            void UpdateWarning() => ShowLineWarnings(notice, conversation, index);

            _details.Add(DetailTitle($"第 {index + 1} 句 · {CharacterLabel(line.Speaker, "旁白")}"));
            _details.Add(ReadOnlyId(line.Id));
            var facing = new PopupField<DialogueFacingMode>("朝向", new List<DialogueFacingMode>
            {
                DialogueFacingMode.None, DialogueFacingMode.Player, DialogueFacingMode.Character
            }, line.FacingMode, FacingLabel, FacingLabel) { name = "dialogue-line-facing" };
            facing.RegisterValueChangedCallback(evt =>
            {
                Write("_facingMode", property => property.enumValueIndex = (int)evt.newValue);
                DrawDetails();
            });
            _details.Add(facing);
            if (line.FacingMode == DialogueFacingMode.Character)
            {
                var target = CharacterPicker("朝向目标", "请选择角色", line.FacingTarget, value =>
                {
                    Write("_facingTarget", property => property.objectReferenceValue = value);
                    UpdateWarning();
                });
                target.name = "dialogue-line-facing-target";
                _details.Add(target);
            }

            _details.Add(TextEditor("表情键", "dialogue-line-expression", line.ExpressionKey, value =>
            {
                Write("_expressionKey", property => property.stringValue = value);
                UpdateWarning();
            }));
            _details.Add(AssetEditor("语音", "dialogue-line-voice", line.Voice, value =>
            {
                Write("_voice", property => property.objectReferenceValue = value);
                UpdateWarning();
            }));
            _details.Add(AssetEditor("音效", "dialogue-line-sound-effect", line.SoundEffect, value =>
            {
                Write("_soundEffect", property => property.objectReferenceValue = value);
                UpdateWarning();
            }));
            UpdateWarning();
            _details.Add(notice);
        }

        private void ShowEntryWarnings(HelpBox notice, DialogueEntry entry, int index)
        {
            if (entry == null)
                return;
            var isEventTrigger = (entry.Triggers & DialogueTrigger.Event) != 0;
            var prior = entry.RequiredCompletedEntryId;
            var priorEntry = FindEntry(prior);
            using var serialized = new SerializedObject(_database);
            var missingConversation = IsMissing(serialized.FindProperty(Item("_entries", index, "_conversation")));
            ShowWarnings(notice,
                (string.IsNullOrWhiteSpace(entry.Id), "此入口缺少稳定 ID。"),
                (IsMissing(serialized.FindProperty(Item("_entries", index, "_owner"))) ||
                 (entry.Owner && !_database.Characters.Contains(entry.Owner)), "所属角色引用无效，请重新选择。"),
                (IsMissing(serialized.FindProperty(Item("_entries", index, "_affinityCharacter"))) ||
                 (entry.AffinityCharacter && !_database.Characters.Contains(entry.AffinityCharacter)), "好感度对象引用无效，请重新选择。"),
                (!entry.Conversation, missingConversation ? "会话引用已丢失，请重新选择。" : "请关联一个会话。"),
                (entry.Conversation && string.IsNullOrWhiteSpace(entry.Conversation.Title), "请填写会话标题。"),
                (entry.Conversation && string.IsNullOrWhiteSpace(entry.Conversation.Id), "此会话缺少稳定 ID。"),
                (entry.Triggers == DialogueTrigger.None, "此入口只能由游戏逻辑直接调用。"),
                (isEventTrigger && string.IsNullOrWhiteSpace(entry.TriggerEventKey), "事件触发需要填写触发事件键。"),
                (entry.Category == DialogueCategory.AfterEvent && string.IsNullOrWhiteSpace(entry.RequiredEventKey), "请设置前置事件键。"),
                (entry.Category == DialogueCategory.Second && string.IsNullOrEmpty(prior), "请把该角色的首次对话设为前置入口。"),
                (entry.Category == DialogueCategory.Second && priorEntry != null && prior != entry.Id &&
                 (priorEntry.Category != DialogueCategory.First || priorEntry.Owner != entry.Owner), "第二次对话通常要求先完成同一角色的首次对话。"),
                (!string.IsNullOrEmpty(prior) && (prior == entry.Id || priorEntry == null), "前置入口不存在或指向自身。"),
                (entry.Category == DialogueCategory.Daily && !(entry.Weight > 0), "参与日常随机的权重必须大于 0。"));
        }

        private void ShowLineWarnings(HelpBox notice, DialogueConversation conversation, int index)
        {
            var line = conversation.Lines[index];
            using var serialized = new SerializedObject(conversation);
            ShowWarnings(notice,
                (string.IsNullOrWhiteSpace(line.Id), "此台词缺少稳定 ID。"),
                (IsMissing(serialized.FindProperty(Item("_lines", index, "_speaker"))) ||
                 (line.Speaker && !_database.Characters.Contains(line.Speaker)), "说话人引用无效，请重新选择。"),
                (line.FacingMode == DialogueFacingMode.Character &&
                 (!line.FacingTarget || !_database.Characters.Contains(line.FacingTarget)), "请选择库中的朝向目标。"),
                (!line.Speaker && (line.FacingMode != DialogueFacingMode.None || !string.IsNullOrEmpty(line.ExpressionKey)),
                    "请为这句选择说话人，再配置朝向或表情。"),
                (IsMissing(serialized.FindProperty(Item("_lines", index, "_voice"))), "语音引用已丢失。"),
                (IsMissing(serialized.FindProperty(Item("_lines", index, "_soundEffect"))), "音效引用已丢失。"));
        }

        private PopupField<string> CompletionPicker(DialogueEntry entry, Action<string> changed)
        {
            var choices = new List<string> { string.Empty };
            choices.AddRange(_database.Entries.Where(candidate => candidate != null && candidate.Id != entry.Id &&
                !string.IsNullOrEmpty(candidate.Id)).Select(candidate => candidate.Id).Distinct());
            var selected = entry.RequiredCompletedEntryId ?? string.Empty;
            if (!choices.Contains(selected))
                choices.Add(selected);

            string LabelFor(string id)
            {
                if (string.IsNullOrEmpty(id))
                    return "无";
                if (id == entry.Id)
                    return "无效 · 当前入口";
                var candidate = FindEntry(id);
                return candidate == null ? "无效 · " + id
                    : $"{CharacterLabel(candidate.Owner, "公共剧情")} / {CategoryLabel(candidate.Category)} / {ConversationLabel(candidate.Conversation)}";
            }

            var picker = new PopupField<string>("前置入口", choices, selected, LabelFor, LabelFor)
            {
                name = "dialogue-required-entry-id"
            };
            picker.RegisterValueChangedCallback(evt => changed(evt.newValue));
            return picker;
        }

        private PopupField<DialogueCharacter> CharacterPicker(string label, string emptyLabel, DialogueCharacter current, Action<DialogueCharacter> changed)
        {
            var choices = new List<DialogueCharacter> { null };
            choices.AddRange(_database.Characters.Where(character => character).Distinct());
            var outsideDatabase = current && !choices.Contains(current);
            if (outsideDatabase)
                choices.Add(current);
            string Format(DialogueCharacter character) => CharacterLabel(character, emptyLabel) +
                (outsideDatabase && character == current ? "（未收录）" : string.Empty);

            var selectedIndex = current ? choices.IndexOf(current) : 0;
            var picker = new PopupField<DialogueCharacter>(label, choices, selectedIndex, Format, Format);
            picker.RegisterValueChangedCallback(evt => changed(evt.newValue));
            return picker;
        }

        private void AddCharacter()
        {
            var character = DialogueAssetActions.CreateCharacter(_database, "新角色");
            if (!character)
                return;
            _search = string.Empty;
            rootVisualElement.Q<ToolbarSearchField>("dialogue-character-search").SetValueWithoutNotify(_search);
            SelectCharacter(character);
            _details.Q<TextField>("dialogue-character-name")?.Focus();
        }

        private void AddEntry(DialogueCategory category)
        {
            var conversation = DialogueAssetActions.CreateConversation(_database, CategoryLabel(category) + "会话");
            if (!conversation)
                return;
            var id = DialogueAssetActions.AddEntry(_database, _character, category, conversation);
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
                if (!Equals(row.userData, id))
                    continue;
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
            if (property == null)
                return;

            change(property);
            if (!serialized.ApplyModifiedProperties())
                return;

            QueueSave(target);
        }

        private void QueueSave(params Object[] assets)
        {
            foreach (var asset in assets)
            {
                if (asset && EditorUtility.IsDirty(asset))
                    _editedAssets.Add(asset);
            }
            if (_editedAssets.Count == 0)
                return;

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

        private bool MatchesScope(DialogueEntry entry) => entry.Owner == _character ||
            (!_character && !_database.Characters.Contains(entry.Owner));

        private int FindEntryIndex(string id)
        {
            if (!_database || id == null)
                return -1;
            for (var index = 0; index < _database.Entries.Count; index++)
            {
                if (_database.Entries[index]?.Id == id)
                    return index;
            }
            return -1;
        }

        private static int FindLineIndex(DialogueConversation conversation, string id)
        {
            if (!conversation || id == null)
                return -1;
            for (var index = 0; index < conversation.Lines.Count; index++)
            {
                if (conversation.Lines[index].Id == id)
                    return index;
            }
            return -1;
        }

        private static string Item(string array, int index, string field) => $"{array}.Array.data[{index}].{field}";

        private static bool IsMissing(SerializedProperty property) => property != null &&
            !property.objectReferenceValue && property.objectReferenceInstanceIDValue != 0;

        private static string CharacterLabel(DialogueCharacter character, string empty = "未指定") => !character
            ? empty : string.IsNullOrWhiteSpace(character.DisplayName) ? character.name : character.DisplayName;

        private static string ConversationLabel(DialogueConversation conversation) => !conversation
            ? "未关联会话" : string.IsNullOrWhiteSpace(conversation.Title) ? conversation.name : conversation.Title;

        private static string CategoryLabel(DialogueCategory category) => category switch
        {
            DialogueCategory.First => "首次对话",
            DialogueCategory.Second => "第二次对话",
            DialogueCategory.Daily => "日常随机",
            DialogueCategory.AfterEvent => "事件后首次",
            DialogueCategory.Story => "剧情对话",
            _ => category.ToString()
        };

        private static string FacingLabel(DialogueFacingMode mode) => mode switch
        {
            DialogueFacingMode.Player => "面向玩家",
            DialogueFacingMode.Character => "面向指定角色",
            _ => "保持朝向"
        };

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

        private static Button RowButton(string text, string name, bool selected, Action clicked)
        {
            var button = ActionButton(text, name, clicked);
            button.tooltip = text;
            button.AddToClassList("dialogue-row");
            button.EnableInClassList("dialogue-selected", selected);
            return button;
        }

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
            notice.text = string.Join("\n", warnings.Where(warning => warning.applies).Select(warning => warning.message));
            notice.style.display = notice.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
