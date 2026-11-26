using UnityEngine;
using UnityEngine.UI;

namespace DesktopGame
{
    /// <summary>
    /// Exact polar-coordinate raycast filter for an annular pie-slice wedge in a hollow radial wheel.
    /// Ensures the hollow center passes through and only the exact curved wedge responds to hover/click.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class RadialWedgeHitFilter : MonoBehaviour, ICanvasRaycastFilter
    {
        [SerializeField, Range(0f, 1f)] private float _innerRadiusNormalized = 0.50f;
        [SerializeField, Range(0f, 1f)] private float _outerRadiusNormalized = 0.99f;
        [SerializeField] private float _halfAngleDegrees = 22.0f;

        private RectTransform _rectTransform;

        public void Configure(float innerRadiusNormalized, float outerRadiusNormalized, float halfAngleDegrees)
        {
            _innerRadiusNormalized = innerRadiusNormalized;
            _outerRadiusNormalized = outerRadiusNormalized;
            _halfAngleDegrees = halfAngleDegrees;
        }

        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            if (_rectTransform == null)
                _rectTransform = transform as RectTransform;
            if (_rectTransform == null)
                return false;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_rectTransform, screenPoint, eventCamera, out Vector2 local))
                return false;

            float halfSize = Mathf.Min(_rectTransform.rect.width, _rectTransform.rect.height) * 0.5f;
            if (halfSize <= 1f)
                return false;

            float r = local.magnitude / halfSize;
            if (r < _innerRadiusNormalized || r > _outerRadiusNormalized)
                return false;

            // Wedge sprite is authored centered around +Y (top = 90 deg) and rotated via localEulerAngles.z.
            // Because ScreenPointToLocalPointInRectangle is already in local rotated space, +Y is always 0 deg offset.
            float angleFromUp = Mathf.Abs(Mathf.Atan2(local.x, local.y) * Mathf.Rad2Deg);
            return angleFromUp <= _halfAngleDegrees;
        }
    }
}
