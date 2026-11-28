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

        [Header("Videos (VideoKey -> VideoClip / URL + Cover)")]
        [SerializeField] private List<MediaVideoEntry> _videos = new();

        public IReadOnlyList<MediaImageEntry> Images => _images;
        public IReadOnlyList<MediaVideoEntry> Videos => _videos;

        public Sprite ResolveImage(string imageKey)
        {
            if (string.IsNullOrWhiteSpace(imageKey) || _images == null)
                return null;

            for (int i = 0; i < _images.Count; i++)
            {
                if (string.Equals(_images[i].Key, imageKey, StringComparison.OrdinalIgnoreCase))
                    return _images[i].Sprite;
            }
            return null;
        }

        public bool TryGetImage(string imageKey, out MediaImageEntry entry)
        {
            if (!string.IsNullOrWhiteSpace(imageKey) && _images != null)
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

            entry = default;
            return false;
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
