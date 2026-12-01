using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DesktopGame
{
    internal sealed class PetPixelVisual : IDisposable
    {
        private const int Size = 20;
        private readonly SpriteRenderer _renderer;
        private readonly Sprite[] _frames;
        private readonly bool _person;
        private string _action;
        private float _elapsed;

        public PetPixelVisual(Transform root, bool person)
        {
            _person = person;
            var body = new GameObject("PixelSprite") { layer = root.gameObject.layer };
            body.transform.SetParent(root, false);
            _renderer = body.AddComponent<SpriteRenderer>();
            _frames = person
                ? new[] { Draw(true, false), Draw(true, true) }
                : new[] { Draw(false, false) };
            _renderer.sprite = _frames[0];
        }

        public void Play(string action)
        {
            _action = action;
            _elapsed = 0;
        }

        public void Tick(float delta)
        {
            _elapsed += delta;
            if (_elapsed > 0.9f)
                _action = null;
            Vector3 offset = new(0, Mathf.Sin(Time.unscaledTime * 8f) * (_person ? 0.025f : 0.065f), 0);
            if (_action == "pet_sway")
                offset.x = Mathf.Sin(_elapsed * 21f) * 0.13f;
            if (_action == "pet_hop")
                offset.y = Mathf.Sin(Mathf.Clamp01(_elapsed / 0.65f) * Mathf.PI) * 0.38f;
            _renderer.transform.localPosition = offset;
            _renderer.sprite = _person && _action == "pet_wave" && (int)(_elapsed * 9) % 2 == 0
                ? _frames[1] : _frames[0];
        }

        public void Dispose()
        {
            foreach (var frame in _frames)
            {
                Object.Destroy(frame.texture);
                Object.Destroy(frame);
            }
        }

        private static Sprite Draw(bool person, bool wave)
        {
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                name = "Desktop pet pixels",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[Size * Size];
            var ink = new Color32(30, 34, 59, 255);
            var blue = new Color32(107, 165, 246, 255);
            var light = new Color32(181, 219, 255, 255);
            var coat = new Color32(73, 98, 168, 255);

            void Rect(int x, int y, int w, int h, Color32 color)
            {
                for (int row = y; row < y + h; row++)
                    for (int col = x; col < x + w; col++)
                        pixels[row * Size + col] = color;
            }

            if (person)
            {
                var skin = new Color32(251, 212, 186, 255);
                Rect(5, 10, 10, 9, ink);
                Rect(6, 11, 8, 7, skin);
                Rect(6, 16, 8, 2, blue);
                Rect(6, 14, 2, 2, blue);
                Rect(8, 13, 1, 2, ink);
                Rect(12, 13, 1, 2, ink);
                Rect(6, 4, 8, 7, ink);
                Rect(7, 5, 6, 6, coat);
                Rect(9, 8, 2, 2, light);
                Rect(4, 6, 3, 4, coat);
                Rect(14, wave ? 9 : 6, 3, 4, coat);
                Rect(16, wave ? 12 : 6, 2, 2, skin);
                Rect(6, 2, 3, 3, ink);
                Rect(11, 2, 3, 3, ink);
            }
            else
            {
                Rect(5, 4, 10, 10, ink);
                Rect(6, 5, 8, 8, blue);
                Rect(6, 11, 8, 2, light);
                Rect(8, 8, 1, 2, ink);
                Rect(12, 8, 1, 2, ink);
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.08f), 12);
        }
    }
}
