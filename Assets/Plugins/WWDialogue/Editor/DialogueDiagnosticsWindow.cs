using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace WWDialogue.Editor
{
    internal sealed class DialogueDiagnosticsWindow : EditorWindow
    {
        [SerializeField] private DialogueDatabase _database;

        private ObjectField _databaseField;
        private VisualElement _settings;
        private VisualElement _results;

        [MenuItem("WW/Dialogue/校验与试算", false, 11)]
        private static void OpenSelected() => Open(Selection.activeObject as DialogueDatabase);

        internal static void Open(DialogueDatabase database)
        {
            var window = GetWindow<DialogueDiagnosticsWindow>("对话校验与试算");
            window.minSize = new Vector2(480, 440);
            if (database)
                window.SetDatabase(database);
            window.Show();
            window.Focus();
        }

        public void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear();

            var toolbar = new Toolbar();
            _databaseField = new ObjectField("数据库")
            {
                name = "dialogue-diagnostics-database",
                objectType = typeof(DialogueDatabase),
                allowSceneObjects = false
            };
            _databaseField.style.flexGrow = 1;
            _databaseField.RegisterValueChangedCallback(evt => SetDatabase(evt.newValue as DialogueDatabase));
            toolbar.Add(_databaseField);
            toolbar.Add(new ToolbarButton(ValidateDatabase) { text = "检查整库", name = "dialogue-validate" });
            root.Add(toolbar);

            var scroll = new ScrollView();
            scroll.style.paddingLeft = 10;
            scroll.style.paddingRight = 10;
            scroll.style.paddingTop = 6;
            scroll.style.flexGrow = 1;
            _settings = new VisualElement();
            _results = new VisualElement { name = "dialogue-diagnostics-results" };
            _results.style.marginTop = 8;
            scroll.Add(_settings);
            scroll.Add(_results);
            root.Add(scroll);

            SetDatabase(_database);
        }

        private void SetDatabase(DialogueDatabase database)
        {
            _database = database;
            if (_settings == null)
                return;

            _databaseField.SetValueWithoutNotify(database);
            _results.Clear();
            _settings.Clear();
            if (!_database)
            {
                _settings.Add(new HelpBox("先选择要检查的对话数据库。", HelpBoxMessageType.Info));
                return;
            }

            var characters = new List<DialogueCharacter> { null };
            characters.AddRange(_database.Characters.Where(c => c).Distinct());
            var owner = CharacterPicker("触发对象", "公共 / 场景全局", "dialogue-probe-owner", characters);
            var affinityCharacter = CharacterPicker("好感度对象", "无", "dialogue-probe-affinity-character", characters);
            var trigger = new PopupField<DialogueTrigger>("触发方式", new List<DialogueTrigger>
            {
                DialogueTrigger.Click, DialogueTrigger.Proximity, DialogueTrigger.Event
            }, 0, TriggerLabel, TriggerLabel) { name = "dialogue-probe-trigger" };
            var eventKey = new TextField("触发事件键") { name = "dialogue-probe-event-key" };
            eventKey.SetEnabled(false);
            trigger.RegisterValueChangedCallback(evt => eventKey.SetEnabled(evt.newValue == DialogueTrigger.Event));

            var events = new TextField("已完成事件键")
            {
                name = "dialogue-probe-events",
                tooltip = "多个事件键用逗号分隔，例如 parcel_returned, intro_done"
            };
            var customFlags = new TextField("自定义状态 Flag")
            {
                name = "dialogue-probe-flags",
                tooltip = "格式 key=value，逗号分隔，例如 outfit=swimsuit, time=night"
            };
            var affinity = new IntegerField("好感度") { name = "dialogue-probe-affinity" };
            var completed = new TextField("已完成入口进度")
            {
                name = "dialogue-probe-completed",
                tooltip = "填入入口 ID 或 ID:次数，逗号分隔，例如 vivian_first:1, daily_x:3"
            };

            _settings.Add(new HelpBox("点击校验结果可直接跳转到三栏编辑器对应位置；也可填入模拟状态试算命中优先级与权重概率。", HelpBoxMessageType.Info));
            _settings.Add(owner);
            _settings.Add(trigger);
            _settings.Add(eventKey);
            _settings.Add(events);
            _settings.Add(customFlags);
            _settings.Add(affinityCharacter);
            _settings.Add(affinity);
            _settings.Add(completed);

            var probeBtn = new Button(() => Probe(owner.value, trigger.value, eventKey.value, events.value,
                customFlags.value, affinityCharacter.value, affinity.value, completed.value))
            {
                text = "试算匹配",
                name = "dialogue-probe"
            };
            probeBtn.style.marginTop = 6;
            _settings.Add(probeBtn);
        }

        private void ValidateDatabase()
        {
            _results.Clear();
            if (!_database)
                return;

            var issues = DialogueDatabaseValidator.Validate(_database);
            if (issues.Count == 0)
            {
                _results.Add(new HelpBox("已检查整库，未发现问题。", HelpBoxMessageType.Info));
                return;
            }

            foreach (var issue in issues)
            {
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.marginBottom = 3;

                var boxType = issue.Severity switch
                {
                    MessageType.Error => HelpBoxMessageType.Error,
                    MessageType.Info => HelpBoxMessageType.Info,
                    _ => HelpBoxMessageType.Warning
                };
                var box = new HelpBox(issue.Message, boxType);
                box.style.flexGrow = 1;
                row.Add(box);

                if (issue.Character != null || !string.IsNullOrEmpty(issue.EntryId))
                {
                    var jump = new Button(() => DialogueEditorWindow.FocusTarget(_database, issue.Character, issue.EntryId, issue.LineId))
                    {
                        text = "定位"
                    };
                    jump.style.width = 48;
                    jump.style.marginLeft = 4;
                    row.Add(jump);
                }

                _results.Add(row);
            }
        }

        private void Probe(
            DialogueCharacter owner,
            DialogueTrigger trigger,
            string eventKey,
            string events,
            string customFlags,
            DialogueCharacter affinityCharacter,
            int affinity,
            string completedEntries)
        {
            _results.Clear();
            if (trigger == DialogueTrigger.Event && string.IsNullOrWhiteSpace(eventKey))
            {
                _results.Add(new HelpBox("请输入触发事件键。", HelpBoxMessageType.Warning));
                return;
            }

            var conditions = new PreviewConditions(ParseKeys(events), ParseFlags(customFlags), affinityCharacter, affinity);
            var service = new DialogueService(_database, conditions);
            service.RestoreProgress(ParseProgressRecords(completedEntries));

            var candidates = trigger == DialogueTrigger.Event
                ? service.GetEventCandidates(eventKey.Trim(), owner)
                : service.GetInteractionCandidates(owner, trigger);

            if (candidates.Count == 0)
            {
                _results.Add(new HelpBox("没有匹配入口。检查触发方式、条件列表及播放次数上限。", HelpBoxMessageType.Info));
                return;
            }

            double totalWeight = candidates.Count > 1 ? candidates.Sum(e => (double)Math.Max(1, e.Weight)) : 1;
            foreach (var candidate in candidates)
            {
                double probability = candidates.Count > 1 ? Math.Max(1, candidate.Weight) / totalWeight : 1;
                string label = DialogueDatabaseValidator.EntryLabel(candidate);
                string repeatNote = candidates.Count > 1 && candidate.AvoidImmediateRepeat ? " · 避开连抽" : "";
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.marginBottom = 3;

                var box = new HelpBox($"{label} · 优先级 {candidate.Priority} · 概率 {probability:P0}{repeatNote}", HelpBoxMessageType.Info);
                box.style.flexGrow = 1;
                row.Add(box);

                var jump = new Button(() => DialogueEditorWindow.FocusTarget(_database, candidate.Owner, candidate.Id, null))
                {
                    text = "查看"
                };
                jump.style.width = 48;
                jump.style.marginLeft = 4;
                row.Add(jump);
                _results.Add(row);
            }
        }

        private static PopupField<DialogueCharacter> CharacterPicker(string label, string empty, string name, List<DialogueCharacter> characters)
        {
            string Format(DialogueCharacter c) => c ? c.DisplayName : empty;
            return new PopupField<DialogueCharacter>(label, characters, 0, Format, Format) { name = name };
        }

        private static IEnumerable<string> ParseKeys(string value) => (value ?? string.Empty)
            .Split(new[] { ',', '，', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(k => k.Trim()).Where(k => k.Length != 0);

        private static Dictionary<string, string> ParseFlags(string value)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string token in ParseKeys(value))
            {
                int eq = token.IndexOf('=');
                if (eq > 0)
                    dict[token.Substring(0, eq).Trim()] = token.Substring(eq + 1).Trim();
            }
            return dict;
        }

        private static IEnumerable<DialogueProgressRecord> ParseProgressRecords(string value)
        {
            foreach (string token in ParseKeys(value))
            {
                int colon = token.LastIndexOf(':');
                if (colon > 0 && int.TryParse(token.Substring(colon + 1).Trim(), out int count) && count > 0)
                    yield return new DialogueProgressRecord(token.Substring(0, colon).Trim(), count);
                else
                    yield return new DialogueProgressRecord(token, 1);
            }
        }

        private static string TriggerLabel(DialogueTrigger trigger) => trigger switch
        {
            DialogueTrigger.Proximity => "靠近",
            DialogueTrigger.Event => "事件",
            _ => "点击"
        };

        private sealed class PreviewConditions : IDialogueConditions
        {
            private readonly HashSet<string> _events;
            private readonly Dictionary<string, string> _flags;
            private readonly DialogueCharacter _character;
            private readonly int _affinity;

            public PreviewConditions(IEnumerable<string> events, Dictionary<string, string> flags, DialogueCharacter character, int affinity)
            {
                _events = new HashSet<string>(events, StringComparer.Ordinal);
                _flags = flags;
                _character = character;
                _affinity = affinity;
            }

            public bool IsEventCompleted(string key) => _events.Contains(key);
            public int GetAffinity(DialogueCharacter character) => character == _character ? _affinity : 0;
            public bool MatchesCustomFlag(string key, string expectedValue) =>
                _flags.TryGetValue(key, out string actual) &&
                string.Equals(actual, expectedValue, StringComparison.OrdinalIgnoreCase);
        }
    }
}
