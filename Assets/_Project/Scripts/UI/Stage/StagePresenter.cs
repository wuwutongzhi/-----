using System.Collections.Generic;
using UnityEngine;
using VContainer;
using WWFrame.Managers.UIManager;

namespace DesktopGame
{
    [UIPrefab("Game/UI/Stage")]
    public sealed class StagePresenter : DesktopWindowPresenter<StageView>
    {
        private readonly struct ClipShowcaseEntry
        {
            public readonly string DisplayName;
            public readonly string BodyId;
            public readonly string FacialId;
            public readonly bool ChangesBody;
            public readonly bool ChangesFacial;

            public ClipShowcaseEntry(string displayName, string bodyId, string facialId, bool changesBody, bool changesFacial)
            {
                DisplayName = displayName;
                BodyId = bodyId;
                FacialId = facialId;
                ChangesBody = changesBody;
                ChangesFacial = changesFacial;
            }
        }

        // Body/UI actions (Layer 0) and Facial/Blink overrides (Layer 1) are completely decoupled!
        // By default Facial is set to "none" so Vivian's UI/Gacha/Galgame clips play their native baked blinking & expressions.
        private static readonly ClipShowcaseEntry[] ShowcaseEntries =
        {
            // 7 Extracted Vivian UI Showcase Clips (Layer 0 — native baked hair flutter & blinking)
            new("UI · 主页待机 (MainPage)", VivianCharacterController.UiMainPageId, null, true, false),
            new("UI · 选人入场", VivianCharacterController.UiSelectStartId, null, true, false),
            new("UI · 选人待机 A", VivianCharacterController.UiSelectLoopId, null, true, false),
            new("UI · 选人待机 B", VivianCharacterController.UiSelectLoop2Id, null, true, false),
            new("UI · 详情页 (Detail)", VivianCharacterController.UiDetailId, null, true, false),
            new("UI · 装备页 (Equipment)", VivianCharacterController.UiEquipmentId, null, true, false),
            new("UI · 技能页 (Skill)", VivianCharacterController.UiSkillId, null, true, false),

            // 3 Extracted Vivian Gacha Showcase Clips (Layer 0)
            new("抽卡 · 出场演出", VivianCharacterController.UiGachaStartId, null, true, false),
            new("抽卡 · 待机 A", VivianCharacterController.UiGachaLoopId, null, true, false),
            new("抽卡 · 待机 B", VivianCharacterController.UiGachaLoop2Id, null, true, false),

            // 10 Genuine Vivian Galgame Body Loop Clips + 1 MainCity Idle (Layer 0)
            new("剧情 · 待机", "gal_idle", null, true, false),
            new("剧情 · 开心站姿", VivianCharacterController.BodyHappyId, null, true, false),
            new("剧情 · 害羞站姿", "gal_shy", null, true, false),
            new("剧情 · 惊讶站姿", "gal_surprise", null, true, false),
            new("剧情 · 思考站姿", VivianCharacterController.BodyThinkId, null, true, false),
            new("剧情 · 特别姿态 A", VivianCharacterController.BodyExcitedAId, null, true, false),
            new("剧情 · 特别姿态 B", VivianCharacterController.BodyExcitedBId, null, true, false),
            new("剧情 · 难过姿态 A", "gal_sad", null, true, false),
            new("剧情 · 难过姿态 B", "gal_sad2", null, true, false),
            new("剧情 · 生气站姿", "gal_angry", null, true, false),
            new("主城 · 日常待机", VivianCharacterController.MainCityIdleId, null, true, false),

            // Facial Layer 1 Override Controls (independent of Layer 0 Body)
            new("表情 · 跟随动作原版 (自带眨眼)", null, VivianCharacterController.FacialNoneId, false, true),
            new("表情 · Idle (待机)", null, VivianCharacterController.FacialIdleId, false, true),
            new("表情 · Happy (开心)", null, VivianCharacterController.FacialHappyId, false, true),
            new("表情 · Shy (害羞)", null, VivianCharacterController.FacialShyId, false, true),
            new("表情 · Surprise (惊讶)", null, VivianCharacterController.FacialSurpriseId, false, true),
            new("表情 · Think (思考)", null, VivianCharacterController.FacialThinkId, false, true),
            new("表情 · Special (特别)", null, VivianCharacterController.FacialSpecialId, false, true),
            new("表情 · Sad (难过)", null, VivianCharacterController.FacialSadId, false, true),
            new("表情 · Angry (生气)", null, VivianCharacterController.FacialAngryId, false, true),

            // 8 Pure-Facial Blink Clips (Layer 1 ONLY)
            new("眨眼 · Idle 眨眼", null, "blink_idle", false, true),
            new("眨眼 · Happy 眨眼", null, "blink_happy", false, true),
            new("眨眼 · Shy 眨眼", null, "blink_shy", false, true),
            new("眨眼 · Surprise 眨眼", null, "blink_surprise", false, true),
            new("眨眼 · Think 眨眼", null, "blink_think", false, true),
            new("眨眼 · Special 眨眼", null, "blink_special", false, true),
            new("眨眼 · Sad 眨眼", null, "blink_sad", false, true),
            new("眨眼 · Angry 眨眼", null, "blink_angry", false, true),

            // Reset Both Layers to authentic UI MainPage default
            new("恢复 · UI 主页默认", VivianCharacterController.UiMainPageId, VivianCharacterController.FacialNoneId, true, true)
        };

        private const float ShowcaseStepSeconds = 2.4f;

        [Inject] private StagePreviewWorld _stageWorld;
        [Inject] private DesktopSession _session;
        [Inject] private GameSaveManager _saveManager;

        private bool _playingAll;
        private int _showcaseIndex = -1;
        private float _showcaseTimer;

        protected override void OnBeforeShow()
        {
            base.OnBeforeShow();

            View.SetFullscreen(false);
            View.SetClipDrawerVisible(true);
            _playingAll = false;
            _showcaseIndex = 0;
            View.SetPlayAllState(false);

            var labels = new List<string>(ShowcaseEntries.Length);
            for (int i = 0; i < ShowcaseEntries.Length; i++)
                labels.Add(ShowcaseEntries[i].DisplayName);
            View.BuildClipList(labels, OnClipSelected);

            _stageWorld.ResetViewAndLight();
            if (_saveManager != null)
            {
                _stageWorld.SetOutfit(_saveManager.ActiveOutfitId);
                _saveManager.OutfitChanged += OnOutfitChanged;
            }
            _stageWorld.SetActive(true);
            SyncViewportRenderTexture();
            _stageWorld.Character?.ResetToDefaultPose();
            View.HighlightClipIndex(0);
            RefreshPlayingBanner(isAutoSequence: false);
            RefreshStatus();

            View.Viewport.OrbitDragged += OnOrbitDragged;
            View.Viewport.PanDragged += OnPanDragged;
            View.Viewport.LightDragged += OnLightDragged;
            View.Viewport.ZoomScrolled += OnZoomScrolled;
            View.EscapePressed += ExitFullscreenIfActive;
            View.ViewportResized += SyncViewportRenderTexture;
            View.FrameTick += OnFrameTick;

            if (View.Fullscreen != null) View.Fullscreen.onClick.AddListener(ToggleFullscreen);
            if (View.ToggleClipList != null) View.ToggleClipList.onClick.AddListener(ToggleClipDrawer);
            if (View.PlayAllClips != null) View.PlayAllClips.onClick.AddListener(TogglePlayAll);
            View.ResetView.onClick.AddListener(OnResetClicked);
            View.Minimize.onClick.AddListener(OnMinimized);
        }

        protected override void OnAfterHide()
        {
            base.OnAfterHide();

            _playingAll = false;
            _session?.SetStageFullscreen(false);

            if (View != null)
            {
                View.SetFullscreen(false);
                View.ClearClipList();

                if (View.Viewport != null)
                {
                    View.Viewport.OrbitDragged -= OnOrbitDragged;
                    View.Viewport.PanDragged -= OnPanDragged;
                    View.Viewport.LightDragged -= OnLightDragged;
                    View.Viewport.ZoomScrolled -= OnZoomScrolled;
                }
                View.EscapePressed -= ExitFullscreenIfActive;
                View.ViewportResized -= SyncViewportRenderTexture;
                View.FrameTick -= OnFrameTick;

                if (View.Fullscreen != null) View.Fullscreen.onClick.RemoveListener(ToggleFullscreen);
                if (View.ToggleClipList != null) View.ToggleClipList.onClick.RemoveListener(ToggleClipDrawer);
                if (View.PlayAllClips != null) View.PlayAllClips.onClick.RemoveListener(TogglePlayAll);
                if (View.ResetView != null) View.ResetView.onClick.RemoveListener(OnResetClicked);
                if (View.Minimize != null) View.Minimize.onClick.RemoveListener(OnMinimized);
            }

            if (_saveManager != null)
                _saveManager.OutfitChanged -= OnOutfitChanged;

            _stageWorld?.SetActive(false);
        }

        private void OnOutfitChanged(string outfitId)
        {
            _stageWorld?.SetOutfit(outfitId);
        }

        public new void Restore()
        {
            base.Restore();
            if (_stageWorld != null)
            {
                _stageWorld.SetActive(true);
                SyncViewportRenderTexture();
            }
        }

        public void ToggleFullscreen()
        {
            View.SetFullscreen(!View.IsFullscreen);
            _session?.SetStageFullscreen(View.IsFullscreen);
            SyncViewportRenderTexture();
            RefreshStatus();
        }

        public void StartPlayAllShowcase()
        {
            _playingAll = true;
            _showcaseIndex = 0;
            _showcaseTimer = 0f;
            View.SetPlayAllState(true);
            ApplyShowcaseEntry(0, isAutoSequence: true);
        }

        private void ExitFullscreenIfActive()
        {
            if (View != null && View.IsFullscreen)
                ToggleFullscreen();
        }

        private void ToggleClipDrawer()
        {
            View.SetClipDrawerVisible(!View.IsClipDrawerVisible);
        }

        private void TogglePlayAll()
        {
            if (_playingAll)
            {
                _playingAll = false;
                View.SetPlayAllState(false);
                RefreshPlayingBanner(isAutoSequence: false);
            }
            else
            {
                StartPlayAllShowcase();
            }
        }

        private void OnClipSelected(int index)
        {
            _playingAll = false;
            View.SetPlayAllState(false);
            ApplyShowcaseEntry(index, isAutoSequence: false);
        }

        private void ApplyShowcaseEntry(int index, bool isAutoSequence)
        {
            if (index < 0 || index >= ShowcaseEntries.Length)
                return;

            _showcaseIndex = index;
            var entry = ShowcaseEntries[index];
            var ch = _stageWorld.Character;
            if (ch != null)
            {
                if (entry.ChangesBody)
                    ch.PlayBodyById(entry.BodyId, 0.22f);
                if (entry.ChangesFacial)
                    ch.PlayFacialById(entry.FacialId, 0.14f);
            }

            View.HighlightClipIndex(index);
            RefreshPlayingBanner(isAutoSequence);
        }

        private void RefreshPlayingBanner(bool isAutoSequence)
        {
            if (View == null)
                return;

            var ch = _stageWorld != null ? _stageWorld.Character : null;
            string body = ch != null ? ch.ActiveBodyDisplay : "UI · 主页待机";
            string facial = ch != null ? ch.ActiveFacialDisplay : "跟随动作原版";
            string combo = $"身体：{body}   |   表情：{facial}";

            if (isAutoSequence && _showcaseIndex >= 0 && _showcaseIndex < ShowcaseEntries.Length)
                View.SetPlayingInfo($"正在演绎 ({_showcaseIndex + 1}/{ShowcaseEntries.Length})  ·  {combo}");
            else
                View.SetPlayingInfo(combo);
        }

        private void OnFrameTick(float dt)
        {
            if (!_playingAll)
                return;

            _showcaseTimer += dt;
            if (_showcaseTimer >= ShowcaseStepSeconds)
            {
                _showcaseTimer = 0f;
                int next = _showcaseIndex + 1;
                if (next >= ShowcaseEntries.Length)
                {
                    _playingAll = false;
                    View.SetPlayAllState(false);
                    View.SetPlayingInfo("全部 ZZZ 解包动作演绎完成 ✓");
                }
                else
                {
                    ApplyShowcaseEntry(next, isAutoSequence: true);
                }
            }
        }

        private void SyncViewportRenderTexture()
        {
            if (View == null || View.Viewport == null || _stageWorld == null)
                return;

            Rect rect = View.Viewport.rectTransform.rect;
            float scale = View.Viewport.canvas != null ? View.Viewport.canvas.scaleFactor : 1f;
            int w, h;
            if (rect.width >= 16f && rect.height >= 16f)
            {
                w = Mathf.RoundToInt(rect.width * scale);
                h = Mathf.RoundToInt(rect.height * scale);
            }
            else
            {
                w = 1058;
                h = 600;
            }
            _stageWorld.EnsureRenderTexture(w, h);
            View.SetTexture(_stageWorld.OutputTexture);
        }

        private void OnMinimized()
        {
            if (View.IsFullscreen)
            {
                View.SetFullscreen(false);
                _session?.SetStageFullscreen(false);
            }
            _playingAll = false;
            View.SetPlayAllState(false);
            _stageWorld?.SetActive(false);
        }

        private void OnOrbitDragged(Vector2 delta)
        {
            _stageWorld.OrbitCamera(delta);
            RefreshStatus();
        }

        private void OnPanDragged(Vector2 delta)
        {
            _stageWorld.PanCamera(delta);
            RefreshStatus();
        }

        private void OnLightDragged(Vector2 delta)
        {
            _stageWorld.RotateLight(delta);
            RefreshStatus();
        }

        private void OnZoomScrolled(float scrollY)
        {
            _stageWorld.ZoomCamera(scrollY);
            RefreshStatus();
        }

        private void OnResetClicked()
        {
            _playingAll = false;
            View.SetPlayAllState(false);
            _stageWorld.ResetViewAndLight();
            _stageWorld.Character?.FaceFront();
            _stageWorld.Character?.ResetToDefaultPose();
            View.HighlightClipIndex(0);
            RefreshPlayingBanner(isAutoSequence: false);
            RefreshStatus();
        }

        private void RefreshStatus()
        {
            if (View != null && _stageWorld != null)
                View.UpdateStatus(_stageWorld.Distance, _stageWorld.LightYaw, _stageWorld.LightPitch);
        }
    }
}
