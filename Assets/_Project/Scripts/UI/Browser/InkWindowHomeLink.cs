using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WWWeb;

namespace DesktopGame
{
    public sealed class InkWindowHomeLink : Button
    {
        private const float IntroDuration = .72f;

        [SerializeField] private RectTransform _labelFrame;
        [SerializeField] private CanvasGroup _visibility;
        [SerializeField] private string _target;
        [SerializeField] private float _restAngle;

        private WebPageContext _context;
        private Navigation _navigation;
        private Vector2 _launchOffset;
        private float _launchAngle;
        private float _elapsed;
        private float _lift;
        private bool _settled;

        public void Begin(WebPageContext context, float delay, Vector2 direction)
        {
            _context = context;
            _elapsed = -delay;
            _launchOffset = Vector2.Scale(direction, new Vector2(Random.Range(30f, 68f), Random.Range(24f, 52f)));
            _launchAngle = Random.Range(9f, 20f) * direction.x;
            _visibility.alpha = 0f;
            _visibility.blocksRaycasts = false;

            _navigation = navigation;
            var restingNavigation = _navigation;
            restingNavigation.mode = Navigation.Mode.None;
            navigation = restingNavigation;
            onClick.AddListener(OpenDestination);
        }

        private void Update()
        {
            if (_context?.IsActive != true)
                return;

            float delta = Time.unscaledDeltaTime;
            float displacement = 0f;
            if (!_settled)
            {
                _elapsed += delta;
                if (_elapsed <= 0f)
                    return;

                float progress = Mathf.Clamp01(_elapsed / IntroDuration);
                displacement = progress >= 1f ? 0f : Mathf.Exp(-6f * progress) * Mathf.Cos(11f * progress);
                _visibility.alpha = Mathf.SmoothStep(0f, 1f, progress * 3.5f);
                if (progress >= 1f)
                {
                    _settled = true;
                    _visibility.blocksRaycasts = true;
                    navigation = _navigation;
                }
            }

            float lift = currentSelectionState switch
            {
                SelectionState.Highlighted or SelectionState.Selected => 1f,
                SelectionState.Pressed => -.4f,
                _ => 0f
            };
            _lift = Mathf.MoveTowards(_lift, lift, delta * 8f);
            _labelFrame.anchoredPosition = _launchOffset * displacement + Vector2.up * (5f * _lift);
            _labelFrame.localRotation = Quaternion.Euler(0f, 0f, _restAngle * (1f - Mathf.Max(0f, _lift)) + _launchAngle * displacement);
            _labelFrame.localScale = Vector3.one * (1f - .28f * displacement + .075f * _lift);
        }

        public override void OnSubmit(BaseEventData eventData)
        {
            if (_settled && _context?.IsActive == true)
                base.OnSubmit(eventData);
        }

        private void OpenDestination()
        {
            if (_settled && _context?.IsActive == true)
                _context.Navigate(_target);
        }
    }
}
