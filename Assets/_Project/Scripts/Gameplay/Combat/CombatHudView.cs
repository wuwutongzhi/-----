using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DesktopGame
{
    /// <summary>
    /// Clean Arctic OS HUD, cinematic letterbox bars for R-key Ultimate, and ESC pause menu.
    /// </summary>
    public sealed class CombatHudView : MonoBehaviour
    {
        [Header("Gameplay HUD")]
        [SerializeField] private GameObject _gameplayHudRoot;
        [SerializeField] private TMP_Text _stateText;
        [SerializeField] private TMP_Text _clipText;
        [SerializeField] private TMP_Text _comboText;
        [SerializeField] private TMP_Text _cursorHintText;

        [Header("R-Key Ultimate Cutscene Overlay")]
        [SerializeField] private RectTransform _letterboxTop;
        [SerializeField] private RectTransform _letterboxBottom;
        [SerializeField] private GameObject _ultBanner;
        [SerializeField] private TMP_Text _ultBannerText;

        [Header("OS-Style Pause Menu (ESC)")]
        [SerializeField] private GameObject _pauseBackdrop;
        [SerializeField] private GameObject _pauseWindow;
        [SerializeField] private Button _resumeButton;
        [SerializeField] private Button _resetPosButton;
        [SerializeField] private Button _returnDesktopButton;
        [SerializeField] private Button _pauseCloseButton;

        private float _letterboxTarget;
        private float _letterboxCurrent;

        public Button ResumeButton => _resumeButton;
        public Button ResetPosButton => _resetPosButton;
        public Button ReturnDesktopButton => _returnDesktopButton;
        public Button PauseCloseButton => _pauseCloseButton;
        public bool IsPauseOpen => _pauseWindow != null && _pauseWindow.activeSelf;

        public void UpdateStatus(string stateTitle, int comboStep, string clipLabel)
        {
            if (_stateText != null)
                _stateText.text = stateTitle;
            if (_clipText != null)
                _clipText.text = clipLabel;
            if (_comboText != null)
            {
                _comboText.gameObject.SetActive(comboStep > 0);
                if (comboStep > 0)
                    _comboText.text = $"COMBO × {comboStep}";
            }
        }

        public void SetCursorLockedHint(bool locked)
        {
            if (_cursorHintText != null)
            {
                _cursorHintText.text = locked
                    ? "视角已锁定  ·  按 ESC 呼出菜单"
                    : "点击画面锁定视角  ·  按 ESC 呼出菜单";
            }
        }

        public void SetCutsceneActive(bool active, string bannerTitle)
        {
            _letterboxTarget = active ? 1f : 0f;
            if (_gameplayHudRoot != null)
                _gameplayHudRoot.SetActive(!active);
            if (_ultBanner != null)
                _ultBanner.SetActive(active && !string.IsNullOrEmpty(bannerTitle));
            if (_ultBannerText != null && !string.IsNullOrEmpty(bannerTitle))
                _ultBannerText.text = bannerTitle;
        }

        public void SetPauseVisible(bool visible)
        {
            if (_pauseBackdrop != null) _pauseBackdrop.SetActive(visible);
            if (_pauseWindow != null) _pauseWindow.SetActive(visible);
        }

        private void Update()
        {
            _letterboxCurrent = Mathf.MoveTowards(_letterboxCurrent, _letterboxTarget, Time.unscaledDeltaTime * 4.5f);
            float barHeight = 88f * _letterboxCurrent;
            if (_letterboxTop != null)
                _letterboxTop.sizeDelta = new Vector2(_letterboxTop.sizeDelta.x, barHeight);
            if (_letterboxBottom != null)
                _letterboxBottom.sizeDelta = new Vector2(_letterboxBottom.sizeDelta.x, barHeight);
        }
    }
}
