using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace WWFrame.Managers.UIManager
{
    // SlideDirection 定义在 SlideDirection.cs 中。
    [AddComponentMenu("DarkNaku/UI Transition/Slide")]
    public sealed class SlideTransition : UITransitionBehaviour
    {
        [SerializeField] private Image _background;
        [SerializeField] private RectTransform _content;
        [SerializeField] private SlideDirection _direction = SlideDirection.Bottom;

        // 首次记忆背景 Image 的原始 Alpha 值（静止状态），并渐变至该值。
        // （当暗色背景为半透明时保留原始 Alpha，防止在缓存复用时 Alpha 值锁死为 0）
        private float _bgAlpha;
        private bool _bgCaptured;

        private void CaptureBackground()
        {
            if (_bgCaptured || _background == null) return;
            _bgAlpha = _background.color.a;
            _bgCaptured = true;
        }

        private void SetBackgroundAlpha(float a)
        {
            var c = _background.color;
            c.a = a;
            _background.color = c;
        }

        private RectTransform Content(RectTransform root) => _content != null ? _content : root;

        private Vector2 OffsetFor(RectTransform target)
        {
            var size = target.rect.size;
            return _direction switch
            {
                SlideDirection.Left => new Vector2(-size.x, 0),
                SlideDirection.Right => new Vector2(size.x, 0),
                SlideDirection.Top => new Vector2(0, size.y),
                _ => new Vector2(0, -size.y),
            };
        }

        public override UniTask ShowAsync(RectTransform target, CancellationToken ct)
        {
            CaptureBackground();
            var content = Content(target);
            if (content == null) return UniTask.CompletedTask;
            var home = content.anchoredPosition;
            var off = home + OffsetFor(content);
            var slide = Animate(t =>
            {
                if (content != null)
                    content.anchoredPosition = Vector2.Lerp(off, home, t);
            }, ct);
            if (_background == null) return slide;
            var fade = Animate(t => SetBackgroundAlpha(_bgAlpha * t), ct);
            return UniTask.WhenAll(slide, fade);
        }

        public override async UniTask HideAsync(RectTransform target, CancellationToken ct)
        {
            CaptureBackground();
            var content = Content(target);
            if (content == null) return;
            var home = content.anchoredPosition;
            var off = home + OffsetFor(content);
            var slide = Animate(t =>
            {
                if (content != null)
                    content.anchoredPosition = Vector2.Lerp(home, off, t);
            }, ct);
            if (_background == null)
            {
                await slide;
            }
            else
            {
                var fade = Animate(t => SetBackgroundAlpha(_bgAlpha * (1f - t)), ct);
                await UniTask.WhenAll(slide, fade);
            }
            // 将静止位置恢复为 home（防止在缓存复用时，下一次 Show 将屏幕外的坐标捕获为 home）。
            if (content != null)
                content.anchoredPosition = home;
        }
    }
}
