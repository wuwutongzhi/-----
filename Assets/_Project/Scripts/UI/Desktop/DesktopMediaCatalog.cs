using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

namespace DesktopGame
{
    [Serializable]
    public struct MediaImageEntry
    {
        public string Key;
        public Sprite Sprite;
        public string DefaultCaption;
    }

    [Serializable]
    public struct MediaImageSheet
    {
        public string KeyPrefix;
        public Texture2D Texture;
        [Min(1)] public int Columns;
        [Min(1)] public int Rows;
    }

    [Serializable]
    public struct MediaVideoEntry
    {
        public string Key;
        public VideoClip Clip;
        public string Url;
        public Sprite CoverSprite;
        public string DefaultCaption;
    }

    /// <summary>
    /// Centralized ScriptableObject mapping filesystem ImageKey / VideoKey strings
    /// to actual Sprite / VideoClip / Cover assets. Injected via VContainer so Desktop,
    /// My Computer, Photo Gallery, and Video Player all resolve media consistently.
    /// </summary>
    [CreateAssetMenu(fileName = "DesktopMediaCatalog", menuName = "DesktopGame/Desktop Media Catalog")]
    public sealed class DesktopMediaCatalog : ScriptableObject
    {
        [Header("Images (ImageKey -> Sprite)")]
        [SerializeField] private List<MediaImageEntry> _images = new();

        [Header("Image sheets (ImageKey -> shared texture tile)")]
        [SerializeField] private List<MediaImageSheet> _imageSheets = new();

        [Header("Videos (VideoKey -> VideoClip / URL + Cover)")]
        [SerializeField] private List<MediaVideoEntry> _videos = new();

        private readonly Dictionary<string, Sprite> _sheetSprites = new(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<MediaImageEntry> Images => _images;
        public IReadOnlyList<MediaVideoEntry> Videos => _videos;

        public Sprite ResolveImage(string imageKey) => TryGetImage(imageKey, out var entry) ? entry.Sprite : null;

        public bool TryGetImage(string imageKey, out MediaImageEntry entry)
        {
            if (string.IsNullOrWhiteSpace(imageKey))
            {
                entry = default;
                return false;
            }

            if (_images != null)
            {
                for (int i = 0; i < _images.Count; i++)
                {
                    if (string.Equals(_images[i].Key, imageKey, StringComparison.OrdinalIgnoreCase))
                    {
                        entry = _images[i];
                        return true;
                    }
                }
            }

            if (TryGetSheetSprite(imageKey, out var sprite))
            {
                entry = new MediaImageEntry { Key = imageKey, Sprite = sprite };
                return true;
            }

            entry = default;
            return false;
        }

        private bool TryGetSheetSprite(string imageKey, out Sprite sprite)
        {
            if (_sheetSprites.TryGetValue(imageKey, out sprite))
                return true;

            foreach (var sheet in _imageSheets)
            {
                if (sheet.Texture == null || string.IsNullOrEmpty(sheet.KeyPrefix) ||
                    !imageKey.StartsWith(sheet.KeyPrefix, StringComparison.OrdinalIgnoreCase) ||
                    !int.TryParse(imageKey.AsSpan(sheet.KeyPrefix.Length), out int number) ||
                    number < 1 || number > sheet.Columns * sheet.Rows)
                    continue;

                int index = number - 1;
                int width = sheet.Texture.width / sheet.Columns;
                int height = sheet.Texture.height / sheet.Rows;
                if (width <= 2 || height <= 2)
                    continue;

                int x = index % sheet.Columns * width;
                int y = (sheet.Rows - 1 - index / sheet.Columns) * height;
                // Keep the bilinear sample inside the tile at the edges.
                var rect = new Rect(x + 1, y + 1, width - 2, height - 2);
                sprite = Sprite.Create(sheet.Texture, rect, new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
                sprite.name = imageKey;
                _sheetSprites.Add(imageKey, sprite);
                return true;
            }

            return false;
        }

        private void OnDisable()
        {
            foreach (var sprite in _sheetSprites.Values)
            {
                if (Application.isPlaying)
                    Destroy(sprite);
                else
                    DestroyImmediate(sprite);
            }
            _sheetSprites.Clear();
        }

        public bool TryGetVideo(string videoKey, out MediaVideoEntry entry)
        {
            if (!string.IsNullOrWhiteSpace(videoKey) && _videos != null)
            {
                for (int i = 0; i < _videos.Count; i++)
                {
                    if (string.Equals(_videos[i].Key, videoKey, StringComparison.OrdinalIgnoreCase))
                    {
                        entry = _videos[i];
                        return true;
                    }
                }
            }

            entry = default;
            return false;
        }
    }
}
