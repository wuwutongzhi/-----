using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VContainer.Unity;

namespace DesktopGame.Editor
{
    public sealed class StoryProgressWindow : EditorWindow
    {
        private StoryProgressService _liveProgress;
        private Label _liveDay;
        private Label _liveMilestones;
        private Button _copyLiveState;
        private IntegerField _previewDay;
        private TextField _previewMilestones;
        private IntegerField _requiredDay;
        private TextField _requiredMilestone;
        private HelpBox _previewResult;

        [MenuItem("DesktopGame/剧情/天数与进度", false, 20)]
        private static void Open() => GetWindow<StoryProgressWindow>("天数与进度");

        private void OnEnable() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

        private void OnDisable()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            BindLiveProgress(null);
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

            var live = new Foldout { text = "当前游戏进度", value = true };
            _liveDay = new Label();
            _liveDay.style.whiteSpace = WhiteSpace.Normal;
            _liveMilestones = new Label();
            _liveMilestones.style.whiteSpace = WhiteSpace.Normal;
            _copyLiveState = new Button(CopyLiveState) { text = "复制到预览" };
            live.Add(_liveDay);
            live.Add(_liveMilestones);
            live.Add(_copyLiveState);
            content.Add(live);

            var preview = new Foldout { text = "临时预览", value = true };
            preview.style.marginTop = 8;
            _previewDay = new IntegerField("预览天数") { value = StoryProgressService.FirstDay };
            _previewMilestones = new TextField("已完成节点 ID") { multiline = true };
            _previewMilestones.style.minHeight = 66;
            _previewMilestones.tooltip = "每行一个节点 ID";
            _requiredDay = new IntegerField("最早出现天数") { value = StoryProgressService.FirstDay };
            _requiredMilestone = new TextField("所需节点 ID") { tooltip = "留空表示没有节点要求" };
            _previewResult = new HelpBox { messageType = HelpBoxMessageType.Info };
            preview.Add(new Label("在此模拟天数和节点。节点 ID 每行一个。"));
            preview.Add(_previewDay);
            preview.Add(_previewMilestones);
            preview.Add(_requiredDay);
            preview.Add(_requiredMilestone);
            preview.Add(_previewResult);
            content.Add(preview);

            _previewDay.RegisterValueChangedCallback(_ => RefreshPreview());
            _previewMilestones.RegisterValueChangedCallback(_ => RefreshPreview());
            _requiredDay.RegisterValueChangedCallback(_ => RefreshPreview());
            _requiredMilestone.RegisterValueChangedCallback(_ => RefreshPreview());

            RefreshLiveBinding();
            RefreshPreview();
        }

        private void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingPlayMode)
                BindLiveProgress(null);
            else if (change == PlayModeStateChange.EnteredPlayMode || change == PlayModeStateChange.EnteredEditMode)
                RefreshLiveBinding();
        }

        private void RefreshLiveBinding()
        {
            var scope = EditorApplication.isPlaying ? LifetimeScope.Find<GameLifetimeScope>() : null;
            var resolver = scope != null ? scope.Container : null;
            BindLiveProgress(resolver != null && resolver.TryResolve(typeof(StoryProgressService), out var service)
                ? (StoryProgressService)service
                : null);
        }

        private void BindLiveProgress(StoryProgressService progress)
        {
            if (_liveProgress != null)
                _liveProgress.Changed -= RefreshLiveState;
            _liveProgress = progress;
            if (_liveProgress != null)
                _liveProgress.Changed += RefreshLiveState;

            RefreshLiveState();
        }

        private void RefreshLiveState()
        {
            if (_liveDay == null)
                return;

            var state = _liveProgress?.CaptureState();
            _copyLiveState.SetEnabled(state != null);
            _liveDay.text = state != null ? $"第 {state.CurrentDay} 天" : "进入 Play Mode 后显示当前进度。";
            _liveMilestones.text = state == null ? string.Empty : state.CompletedMilestoneIds.Count == 0
                ? "暂无已完成节点。"
                : "已完成节点\n" + string.Join("\n", state.CompletedMilestoneIds);
        }

        private void CopyLiveState()
        {
            var state = _liveProgress?.CaptureState();
            if (state == null)
                return;

            _previewDay.SetValueWithoutNotify(state.CurrentDay);
            _previewMilestones.SetValueWithoutNotify(string.Join("\n", state.CompletedMilestoneIds));
            RefreshPreview();
        }

        private void RefreshPreview()
        {
            int day = _previewDay.value;
            int earliestDay = _requiredDay.value;
            if (day < StoryProgressService.FirstDay || earliestDay < StoryProgressService.FirstDay)
            {
                _previewResult.text = "天数须为 1 或更大。";
                return;
            }

            string missing = day < earliestDay ? $"当天尚未到第 {earliestDay} 天。" : string.Empty;
            string requiredId = _requiredMilestone.value?.Trim();
            if (!string.IsNullOrEmpty(requiredId) && !HasPreviewMilestone(requiredId))
                missing += $"缺少已完成节点「{requiredId}」。";

            _previewResult.text = missing.Length == 0 ? "条件已满足。" : missing;
        }

        private bool HasPreviewMilestone(string milestoneId)
        {
            foreach (string id in (_previewMilestones.value ?? string.Empty).Split('\n'))
                if (string.Equals(id.Trim(), milestoneId, StringComparison.Ordinal))
                    return true;

            return false;
        }
    }
}
