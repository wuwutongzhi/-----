using UnityEngine;

namespace MiniGames.PaperPlane
{
    [RequireComponent(typeof(RectTransform))]
    public sealed class PaperPlaneGate : MonoBehaviour
    {
        private const float HorizontalCollisionInset = 8f;
        private const float VerticalCollisionInset = 4f;

        [SerializeField] private RectTransform _upper;
        [SerializeField] private RectTransform _lower;

        private RectTransform Layout => (RectTransform)transform;
        internal float HalfWidth => Layout.rect.width * 0.5f;
        internal float X => Layout.anchoredPosition.x;
        internal float Right => X + HalfWidth;

        private float _gapTop;
        private float _gapBottom;
        private bool _passed;

        internal void Configure(float x, float gapCenter, float gapHeight, Rect field)
        {
            Layout.anchoredPosition = new Vector2(x, 0f);
            _gapTop = gapCenter + gapHeight * 0.5f;
            _gapBottom = gapCenter - gapHeight * 0.5f;
            SizeIsland(_upper, _gapTop, field.yMax);
            SizeIsland(_lower, field.yMin, _gapBottom);
        }

        internal void Scroll(float distance) => Layout.anchoredPosition = new Vector2(X - distance, 0f);

        internal bool Blocks(Rect plane)
        {
            float solidHalfWidth = HalfWidth - HorizontalCollisionInset;
            return plane.xMax > X - solidHalfWidth && plane.xMin < X + solidHalfWidth &&
                (plane.yMax > _gapTop + VerticalCollisionInset || plane.yMin < _gapBottom - VerticalCollisionInset);
        }

        internal bool TryPass(float planeLeft)
        {
            if (_passed || Right >= planeLeft)
                return false;

            _passed = true;
            return true;
        }

        private void SizeIsland(RectTransform island, float bottom, float top)
        {
            island.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, Layout.rect.width);
            island.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, top - bottom);
            island.anchoredPosition = new Vector2(0f, (top + bottom) * 0.5f);
        }
    }
}
