using UnityEngine;
using UnityEngine.UI;
using WWWeb;

namespace DesktopGame
{
    public sealed class InkWindowHomePage : WebPageView
    {
        private static readonly int ViewportProperty = Shader.PropertyToID("_Viewport");
        private static readonly int PhaseProperty = Shader.PropertyToID("_Phase");

        [SerializeField] private Image _background;
        [SerializeField] private Shader _halftone;
        [SerializeField] private InkWindowHomeLink _x;
        [SerializeField] private InkWindowHomeLink _blog;

        private Material _material;
        private WebPageContext _context;
        private float _elapsed;
        private Vector2 _size;

        public override bool FillViewport => true;
        public override bool AllowOuterScroll => false;

        public override void OnPageEnter(WebPageContext context)
        {
            _context = context;
            _material = new Material(_halftone);
            _background.material = _material;
            _x.Begin(context, 0f, new Vector2(-1f, 1f));
            _blog.Begin(context, .15f, new Vector2(1f, -1f));
        }

        private void LateUpdate()
        {
            if (_context?.IsActive != true)
                return;

            Vector2 size = _background.rectTransform.rect.size;
            if (size != _size)
            {
                _size = size;
                _material.SetVector(ViewportProperty, new Vector4(size.x, size.y, 0f, 0f));
            }

            _elapsed += Time.unscaledDeltaTime;
            _material.SetFloat(PhaseProperty, _elapsed);
        }

        private void OnDestroy()
        {
            if (_material != null)
                Destroy(_material);
        }
    }
}
