using System;
using Cysharp.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VContainer.Unity;
using WWDialogue;
using WWDialogue.Editor;
using WWEvent;
using WWEvent.Editor;

namespace DesktopGame.Editor
{
    /// <summary>
    /// Live Play Mode debugger for StoryProgressService, DesktopGameBlackboard, and WWEvent signals.
    /// </summary>
    public sealed class StoryProgressWindow : EditorWindow
    {
        private StoryProgressService _storyProgress;
        private PetStateStore _petState;
        private DesktopPetGrowth _petGrowth;
        private IStateBlackboard _blackboard;
        private IEventBus _eventBus;

        private VisualElement _playModeRoot;
        private HelpBox _editModeHint;
        private Label _dayLabel;
        private Label _milestonesLabel;
        private TextField _milestoneInput;
        private Label _blackboardSnapshot;
        private TextField _queryKeyInput;
        private Label _queryResultLabel;
        private TextField _signalKeyInput;
        private TextField _signalPayloadInput;

        [MenuItem("DesktopGame/剧情/天数与黑板调试", false, 20)]
        public static void Open() => GetWindow<StoryProgressWindow>("天数与黑板调试");

        private void OnEnable()
        {
            minSize = new Vector2(360, 420);
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private void OnDisable()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            UnbindLiveServices();
        }

        public void CreateGUI()
        {
            rootVisualElement.Clear();
            var content = new ScrollView();
            content.contentContainer.style.paddingTop = 8;
            content.contentContainer.style.paddingBottom = 8;
            content.contentContainer.style.paddingLeft = 10;
            content.contentContainer.style.paddingRight = 10;
            rootVisualElement.Add(content);

            // Quick studio launchers (available in both Edit Mode and Play Mode)
            var quickRow = new VisualElement();
            quickRow.style.flexDirection = FlexDirection.Row;
            quickRow.style.marginBottom = 8;
            quickRow.Add(new Button(OpenEventStudio) { text = "打开 WWEvent 面板" });
            quickRow.Add(new Button(OpenDialogueEditor) { text = "打开 WWDialogue" });
            quickRow.Add(new Button(RefreshLiveBinding) { text = "刷新绑定" });
            content.Add(quickRow);

            _editModeHint = new HelpBox(
                "进入 Play Mode 后，可在此一键推进天数、完成里程碑、实时查询黑板 Flag/Stat 与手动触发事件信号。",
                HelpBoxMessageType.Info);
            content.Add(_editModeHint);

            _playModeRoot = new VisualElement();
            content.Add(_playModeRoot);

            // 1. Story day & milestones
            var storyFoldout = new Foldout { text = "剧情天数与里程碑", value = true };
            _dayLabel = new Label();
            _dayLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _dayLabel.style.marginBottom = 4;
            storyFoldout.Add(_dayLabel);

            var dayBtnRow = new VisualElement();
            dayBtnRow.style.flexDirection = FlexDirection.Row;
            dayBtnRow.style.marginBottom = 6;
            dayBtnRow.Add(new Button(AdvanceDayClicked) { text = "推进到下一天 (+1)" });
            storyFoldout.Add(dayBtnRow);

            _milestoneInput = new TextField("里程碑 ID");
            var completeBtn = new Button(CompleteMilestoneClicked) { text = "标记里程碑完成" };
            completeBtn.style.marginBottom = 6;
            _milestonesLabel = new Label();
            _milestonesLabel.style.whiteSpace = WhiteSpace.Normal;
            storyFoldout.Add(_milestoneInput);
            storyFoldout.Add(completeBtn);
            storyFoldout.Add(_milestonesLabel);
            _playModeRoot.Add(storyFoldout);

            // 2. Blackboard live snapshot & ad-hoc query
            var bbFoldout = new Foldout { text = "黑板实时状态 (Blackboard)", value = true };
            bbFoldout.style.marginTop = 8;
            _blackboardSnapshot = new Label();
            _blackboardSnapshot.style.whiteSpace = WhiteSpace.Normal;
            _blackboardSnapshot.style.marginBottom = 6;
            bbFoldout.Add(_blackboardSnapshot);

            _queryKeyInput = new TextField("实时查询 Key") { value = DesktopEventKeys.FlagPetForm };
            _queryKeyInput.RegisterValueChangedCallback(_ => RefreshBlackboardQuery());
            _queryResultLabel = new Label();
            _queryResultLabel.style.whiteSpace = WhiteSpace.Normal;
            _queryResultLabel.style.opacity = 0.85f;
            bbFoldout.Add(_queryKeyInput);
            bbFoldout.Add(_queryResultLabel);
            _playModeRoot.Add(bbFoldout);

            // 3. Quick signal emitter
            var signalFoldout = new Foldout { text = "手动派发信号 (IEventBus)", value = true };
            signalFoldout.style.marginTop = 8;
            _signalKeyInput = new TextField("Signal Key") { value = DesktopEventKeys.PetFormChanged };
            _signalPayloadInput = new TextField("Payload (可选)");
            var emitBtn = new Button(EmitSignalClicked) { text = "派发信号" };
            signalFoldout.Add(_signalKeyInput);
            signalFoldout.Add(_signalPayloadInput);
            signalFoldout.Add(emitBtn);
            _playModeRoot.Add(signalFoldout);

            RefreshLiveBinding();
        }

        private void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingPlayMode)
                UnbindLiveServices();
            else if (change == PlayModeStateChange.EnteredPlayMode || change == PlayModeStateChange.EnteredEditMode)
                EditorApplication.delayCall += RefreshLiveBinding;
        }

        private void RefreshLiveBinding()
        {
            UnbindLiveServices();

            if (EditorApplication.isPlaying)
            {
                _storyProgress = ResolveFromScopes<StoryProgressService>();
                _petState = ResolveFromScopes<PetStateStore>();
                _petGrowth = ResolveFromScopes<DesktopPetGrowth>();
                _blackboard = ResolveFromScopes<IStateBlackboard>();
                _eventBus = ResolveFromScopes<IEventBus>();

                if (_storyProgress != null)
                    _storyProgress.Changed += RefreshUI;
                if (_petState != null)
                {
                    _petState.PetGrowthChanged += RefreshUI;
                    _petState.OutfitChanged += OnOutfitChanged;
                }
            }

            RefreshUI();
        }

        private void UnbindLiveServices()
        {
            if (_storyProgress != null)
                _storyProgress.Changed -= RefreshUI;
            if (_petState != null)
            {
                _petState.PetGrowthChanged -= RefreshUI;
                _petState.OutfitChanged -= OnOutfitChanged;
            }
            _storyProgress = null;
            _petState = null;
            _petGrowth = null;
            _blackboard = null;
            _eventBus = null;
        }

        private void OnOutfitChanged(string _) => RefreshUI();

        private void RefreshUI()
        {
            if (_playModeRoot == null)
                return;

            bool live = EditorApplication.isPlaying && _storyProgress != null;
            _editModeHint.style.display = live ? DisplayStyle.None : DisplayStyle.Flex;
            _playModeRoot.style.display = live ? DisplayStyle.Flex : DisplayStyle.None;
            if (!live)
                return;

            var state = _storyProgress.CaptureState();
            _dayLabel.text = $"当前游戏进度：第 {state.CurrentDay} 天";
            _milestonesLabel.text = state.CompletedMilestoneIds.Count == 0
                ? "已完成里程碑：（暂无）"
                : $"已完成里程碑 ({state.CompletedMilestoneIds.Count})：\n• " + string.Join("\n• ", state.CompletedMilestoneIds);

            if (_blackboard != null)
            {
                _blackboardSnapshot.text =
                    $"pet.form = {_blackboard.GetFlag(DesktopEventKeys.FlagPetForm)}\n" +
                    $"pet.speech_style = {_blackboard.GetFlag(DesktopEventKeys.FlagPetSpeechStyle)}\n" +
                    $"pet.outfit = {_blackboard.GetFlag(DesktopEventKeys.FlagPetOutfit)}\n" +
                    $"story.day = {_blackboard.GetFlag(DesktopEventKeys.FlagStoryDay)}\n" +
                    $"time.period = {_blackboard.GetFlag(DesktopEventKeys.FlagTimePeriod)}\n" +
                    $"已解锁形态数 = {_blackboard.GetStat(DesktopEventKeys.StatPetFormsUnlocked)}  ·  " +
                    $"已学技能数 = {_blackboard.GetStat(DesktopEventKeys.StatPetSkillsLearned)}  ·  " +
                    $"好感度 = {_blackboard.GetStat(DesktopEventKeys.StatVivianAffinity)}";
            }
            else if (_petGrowth != null)
            {
                _blackboardSnapshot.text =
                    $"当前形态：{_petGrowth.ActiveForm?.Label} ({_petGrowth.ActiveForm?.Id})\n" +
                    $"已解锁形态：{_petGrowth.State.UnlockedForms.Count}  ·  已学技能：{_petGrowth.State.LearnedSkills.Count}";
            }
            else
            {
                _blackboardSnapshot.text = "当前场景未注册黑板。";
            }

            RefreshBlackboardQuery();
        }

        private void RefreshBlackboardQuery()
        {
            if (_queryResultLabel == null)
                return;

            string key = _queryKeyInput?.value?.Trim();
            if (_blackboard == null || string.IsNullOrEmpty(key))
            {
                _queryResultLabel.text = string.Empty;
                return;
            }

            string flagVal = _blackboard.GetFlag(key);
            int statVal = _blackboard.GetStat(key);
            bool completed = _blackboard.IsEventCompleted(key);
            _queryResultLabel.text = $"Flag: \"{(string.IsNullOrEmpty(flagVal) ? "<空>" : flagVal)}\"  |  Stat: {statVal}  |  EventDone: {completed}";
        }

        private void AdvanceDayClicked()
        {
            if (_storyProgress == null)
                return;
            _storyProgress.AdvanceDayAsync(_storyProgress.CurrentDay).Forget();
        }

        private void CompleteMilestoneClicked()
        {
            string id = _milestoneInput?.value?.Trim();
            if (_storyProgress == null || string.IsNullOrEmpty(id))
                return;
            _storyProgress.CompleteMilestoneAsync(id).Forget();
            _milestoneInput.SetValueWithoutNotify(string.Empty);
        }

        private void EmitSignalClicked()
        {
            string key = _signalKeyInput?.value?.Trim();
            if (_eventBus == null || string.IsNullOrEmpty(key))
                return;
            _eventBus.EmitSignal(key, nameof(StoryProgressWindow), _signalPayloadInput?.value?.Trim() ?? string.Empty);
            RefreshUI();
        }

        private static T ResolveFromScopes<T>() where T : class
        {
            var desktop = LifetimeScope.Find<DesktopLifetimeScope>();
            if (desktop?.Container != null && desktop.Container.TryResolve(typeof(T), out var fromDesktop))
                return fromDesktop as T;

            var root = LifetimeScope.Find<GameLifetimeScope>();
            if (root?.Container != null && root.Container.TryResolve(typeof(T), out var fromRoot))
                return fromRoot as T;

            return null;
        }

        private static void OpenEventStudio()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<EventCatalog>(DesktopEventAssetSync.EventCatalogPath);
            if (catalog != null)
                WWEventStudioWindow.Open(catalog);
        }

        private static void OpenDialogueEditor()
        {
            var db = AssetDatabase.LoadAssetAtPath<DialogueDatabase>(DesktopEventAssetSync.VivianDialoguePath);
            if (db != null)
                DialogueEditorWindow.Open(db);
        }
    }
}
