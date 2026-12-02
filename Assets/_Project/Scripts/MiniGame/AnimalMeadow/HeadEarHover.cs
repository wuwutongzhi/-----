using UnityEngine;
using UnityEngine.EventSystems;

namespace MiniGames.AnimalMeadow
{
    [RequireComponent(typeof(RectTransform))]
    public sealed class HeadEarHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ICanvasRaycastFilter
    {
        [SerializeField] private RectTransform _leftEar;
        [SerializeField] private RectTransform _rightEar;
        [SerializeField] private Vector2 _restAngles = new(18f, -18f);
        [SerializeField] private Vector2 _raisedAngles = new(-8f, 8f);
        [SerializeField, Min(1f)] private float _degreesPerSecond = 650f;

        private Vector2 _angles;
        private bool _hovered;

        private void OnEnable()
        {
            _hovered = false;
            SetAngles(_restAngles);
        }

        private void Update()
        {
            Vector2 target = _hovered ? _raisedAngles : _restAngles;
            if (_angles == target)
                return;

            float step = _degreesPerSecond * Time.unscaledDeltaTime;
            SetAngles(new Vector2(
                Mathf.MoveTowardsAngle(_angles.x, target.x, step),
                Mathf.MoveTowardsAngle(_angles.y, target.y, step)));
        }

        public void OnPointerEnter(PointerEventData eventData) => _hovered = true;

        public void OnPointerExit(PointerEventData eventData) => _hovered = false;

        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            var hitArea = (RectTransform)transform;
            Rect bounds = hitArea.rect;
            if (bounds.width <= 0f || bounds.height <= 0f ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(hitArea, screenPoint, eventCamera, out var localPoint))
                return false;

            Vector2 offset = localPoint - bounds.center;
            var normalized = new Vector2(offset.x / (bounds.width * 0.5f), offset.y / (bounds.height * 0.5f));
            return normalized.sqrMagnitude <= 1f;
        }

        private void SetAngles(Vector2 angles)
        {
            _angles = angles;
            _leftEar.localRotation = Quaternion.Euler(0f, 0f, angles.x);
            _rightEar.localRotation = Quaternion.Euler(0f, 0f, angles.y);
        }
    }
}
