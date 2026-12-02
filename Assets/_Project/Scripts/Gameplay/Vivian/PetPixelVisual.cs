using UnityEngine;

namespace DesktopGame
{
    internal sealed class PetPixelVisual
    {
        private readonly SpriteRenderer _renderer;
        private readonly Sprite _idle;
        private readonly Sprite _reaction;
        private readonly bool _person;
        private string _action;
        private float _elapsed;

        public PetPixelVisual(Transform root, PetFormOption form)
        {
            _person = form.Mode == PetFormMode.PixelPerson;
            var body = new GameObject("PixelSprite") { layer = root.gameObject.layer };
            body.transform.SetParent(root, false);
            _renderer = body.AddComponent<SpriteRenderer>();
            _idle = form.IdleSprite;
            _reaction = form.ReactionSprite != null ? form.ReactionSprite : _idle;
            _renderer.sprite = _idle;
        }

        public void Play(string action)
        {
            _action = action;
            _elapsed = 0;
        }

        public Vector3 Tick(float delta)
        {
            _elapsed += delta;
            if (_elapsed > 1f)
                _action = null;

            float idleHeight = Mathf.Sin(Time.unscaledTime * 5f) * (_person ? 0.018f : 0.05f);
            Vector3 offset = new(0, _person ? idleHeight : 0.06f + idleHeight, 0);
            bool reacting = _action is "pet_feed" or "pet_pat" or "pet_wave";
            switch (_action)
            {
                case "pet_sway":
                    offset.x = Mathf.Sin(_elapsed * 16f) * 0.11f * (1f - _elapsed);
                    break;
                case "pet_hop":
                    offset.y += Jump(_elapsed, 0.65f) * 0.30f;
                    break;
                case "pet_feed":
                    offset.y += Jump(_elapsed, 0.55f) * 0.16f;
                    break;
                case "pet_pat":
                    offset.y += Jump(_elapsed, 0.42f) * 0.07f;
                    break;
            }

            _renderer.transform.localPosition = offset;
            _renderer.sprite = reacting ? _reaction : _idle;
            return offset;
        }

        private static float Jump(float elapsed, float duration)
            => Mathf.Sin(Mathf.Clamp01(elapsed / duration) * Mathf.PI);
    }
}
