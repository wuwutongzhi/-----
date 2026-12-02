using System;
using System.Collections.Generic;
using UnityEngine;

namespace DesktopGame
{
    /// <summary>
    /// Resolves image sprites and video entries across runtime overrides, media catalog,
    /// WWItem definitions, and registered fallback resolvers.
    /// </summary>
    internal sealed class DesktopMediaResolver
    {
        private readonly DesktopMediaCatalog _mediaCatalog;
        private readonly DesktopPackService _packService;
        private readonly Dictionary<string, Sprite> _runtimeSprites = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<Func<string, Sprite>> _extraImageResolvers = new();
        private Func<string, Sprite> _fallbackImageResolver;

        public DesktopMediaCatalog MediaCatalog => _mediaCatalog;

        public DesktopMediaResolver(DesktopMediaCatalog mediaCatalog, DesktopPackService packService)
        {
            _mediaCatalog = mediaCatalog;
            _packService = packService;
        }

        public void RegisterImageResolver(Func<string, Sprite> resolver)
        {
            if (resolver != null)
                _fallbackImageResolver = resolver;
        }

        public void AddImageResolver(Func<string, Sprite> resolver)
        {
            if (resolver != null && !_extraImageResolvers.Contains(resolver))
                _extraImageResolvers.Add(resolver);
        }

        public void RemoveImageResolver(Func<string, Sprite> resolver)
        {
            if (resolver != null)
                _extraImageResolvers.Remove(resolver);
        }

        public void RegisterRuntimeSprite(string imageKey, Sprite sprite)
        {
            if (!string.IsNullOrWhiteSpace(imageKey) && sprite != null)
                _runtimeSprites[imageKey] = sprite;
        }

        public Sprite ResolveImageSprite(string imageKey)
        {
            if (string.IsNullOrEmpty(imageKey))
                return null;
            if (_runtimeSprites.TryGetValue(imageKey, out var cached) && cached != null)
                return cached;
            if (_mediaCatalog != null)
            {
                Sprite catSprite = _mediaCatalog.ResolveImage(imageKey);
                if (catSprite != null)
                    return catSprite;
            }
            if (_packService != null)
            {
                Sprite s = _packService.ResolveImageSprite(imageKey);
                if (s != null)
                    return s;
            }
            for (int i = 0; i < _extraImageResolvers.Count; i++)
            {
                Sprite resolved = _extraImageResolvers[i]?.Invoke(imageKey);
                if (resolved != null)
                    return resolved;
            }
            return _fallbackImageResolver?.Invoke(imageKey);
        }

        public bool TryResolveVideo(string videoKey, out MediaVideoEntry entry)
        {
            if (_mediaCatalog != null && _mediaCatalog.TryGetVideo(videoKey, out entry))
                return true;
            entry = default;
            return false;
        }
    }
}
