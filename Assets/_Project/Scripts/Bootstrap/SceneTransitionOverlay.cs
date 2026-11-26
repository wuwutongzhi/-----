using System.Threading;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DesktopGame
{
    /// <summary>
    /// Persistent (DontDestroyOnLoad) scene transition & loading overlay hosted under GameLifetimeScope.
    /// Keeps per-scene UIManagers cleanly isolated and disposable while providing smooth cross-scene transitions.
    /// </summary>
    public sealed class SceneTransitionOverlay : MonoBehaviour, ISceneTransitionService
    {
        [Header("Root")]
        [SerializeField] private CanvasGroup _canvasGroup;
        [SerializeField] private GameObject _combatShowcaseGroup;
        [SerializeField] private RectTransform _portraitRect;
        [SerializeField] private RectTransform _logoGroupRect;

        [Header("Texts & Progress")]
        [SerializeField] private TMP_Text _titleText;
        [SerializeField] private TMP_Text _subtitleText;
        [SerializeField] private TMP_Text _tipText;
        [SerializeField] private TMP_Text _percentText;
        [SerializeField] private Image _progressFill;
        [SerializeField] private RectTransform _progressShimmer;

        [Header("Timing")]
        [SerializeField] private float _fadeInDuration = 0.24f;
        [SerializeField] private float _fadeOutDuration = 0.28f;

        private float _displayProgress;
        private float _targetProgress;
        private Vector2 _portraitBasePos;
        private Vector2 _logoBasePos;
        private bool _basePosCaptured;
        private bool _isVisible;

        private void Awake()
        {
            CaptureBasePositions();
            SetProgressImmediate(0f);
            ApplyCanvasState(0f, visible: false);
        }

        private void CaptureBasePositions()
        {
            if (_basePosCaptured)
                return;
            _basePosCaptured = true;
            if (_portraitRect != null) _portraitBasePos = _portraitRect.anchoredPosition;
            if (_logoGroupRect != null) _logoBasePos = _logoGroupRect.anchoredPosition;
        }

        public async UniTask FadeInAsync(SceneTransitionProfile profile, CancellationToken cancellationToken = default)
        {
            CaptureBasePositions();
            _isVisible = true;
            gameObject.SetActive(true);

            if (_combatShowcaseGroup != null)
                _combatShowcaseGroup.SetActive(profile.ShowCombatShowcase);
            if (_titleText != null)
                _titleText.text = profile.Title;
            if (_subtitleText != null)
                _subtitleText.text = profile.Subtitle;
            if (_tipText != null)
                _tipText.text = profile.TipText;

            SetProgressImmediate(0f);
            ApplyCanvasState(0f, visible: true);

            float duration = Mathf.Max(0.05f, _fadeInDuration);
            float elapsed = 0f;
            while (elapsed < duration)
            {
                cancellationToken.ThrowIfCancellationRequested();
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float eased = 1f - Mathf.Pow(1f - t, 3f);

                ApplyCanvasState(eased, visible: true);
                ApplyEntranceOffset(1f - eased);
                await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken);
            }

            ApplyCanvasState(1f, visible: true);
            ApplyEntranceOffset(0f);
        }

        public void SetProgress(float normalizedProgress)
        {
            _targetProgress = Mathf.Clamp01(normalizedProgress);
            if (_targetProgress > _displayProgress)
                _displayProgress = _targetProgress;
            ApplyProgressVisual(_displayProgress);
        }

        public async UniTask FadeOutAsync(CancellationToken cancellationToken = default)
        {
            SetProgressImmediate(1f);

            float duration = Mathf.Max(0.05f, _fadeOutDuration);
            float elapsed = 0f;
            while (elapsed < duration)
            {
                cancellationToken.ThrowIfCancellationRequested();
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float eased = 1f - t * t;
                ApplyCanvasState(eased, visible: true);
                await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken);
            }

            _isVisible = false;
            ApplyCanvasState(0f, visible: false);
            gameObject.SetActive(false);
        }

        private void Update()
        {
            if (!_isVisible)
                return;

            if (_displayProgress < _targetProgress)
            {
                _displayProgress = Mathf.MoveTowards(_displayProgress, _targetProgress, Time.unscaledDeltaTime * 2.2f);
                ApplyProgressVisual(_displayProgress);
            }

            if (_progressShimmer != null)
            {
                float cycle = Mathf.Repeat(Time.unscaledTime * 0.9f, 1.4f) - 0.2f;
                var parent = _progressShimmer.parent as RectTransform;
                float width = parent != null ? parent.rect.width : 1600f;
                _progressShimmer.anchoredPosition = new Vector2((cycle - 0.5f) * width, 0f);
            }
        }

        private void SetProgressImmediate(float value)
        {
            _displayProgress = Mathf.Clamp01(value);
            _targetProgress = _displayProgress;
            ApplyProgressVisual(_displayProgress);
        }

        private void ApplyProgressVisual(float value)
        {
            if (_progressFill != null)
                _progressFill.fillAmount = value;
            if (_percentText != null)
                _percentText.text = $"{Mathf.RoundToInt(value * 100f)}%";
        }

        private void ApplyEntranceOffset(float remain)
        {
            if (_portraitRect != null)
                _portraitRect.anchoredPosition = _portraitBasePos + new Vector2(48f * remain, 0f);
            if (_logoGroupRect != null)
                _logoGroupRect.anchoredPosition = _logoBasePos + new Vector2(-36f * remain, 0f);
        }

        private void ApplyCanvasState(float alpha, bool visible)
        {
            if (_canvasGroup == null)
                return;
            _canvasGroup.alpha = alpha;
            _canvasGroup.blocksRaycasts = visible;
            _canvasGroup.interactable = visible;
        }
    }
}
