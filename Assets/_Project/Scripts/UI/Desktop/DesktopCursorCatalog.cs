using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.U2D;

namespace DesktopGame
{
    public enum DesktopCursorKind
    {
        Default = 0,
        ResizeHorizontal = 1,
        ResizeVertical = 2,
        ResizeDiagNWSE = 3,
        ResizeDiagNESW = 4,
        TextIBeam = 5,
        PetHover = 6,
        PetGrab = 7,
        PetFeed = 8
    }

    [Serializable]
    public sealed class DesktopCursorStyleEntry
    {
        public DesktopCursorKind Kind = DesktopCursorKind.Default;
        [Tooltip("Optional Sprite reference (packed into CursorAtlas).")]
        public Sprite Sprite;
        [Tooltip("Optional sprite name inside the assigned SpriteAtlas (used if Sprite is empty).")]
        public string AtlasSpriteName;
        [Tooltip("Normalized pivot/hotspot on the sprite: (0.5, 0.5) = center, (0.15, 0.85) = top-left tip.")]
        public Vector2 HotspotNormalized = new(0.5f, 0.5f);
        [Tooltip("On-screen display size in reference canvas pixels.")]
        public Vector2 DisplaySize = new(32f, 32f);
    }

    /// <summary>
    /// Designer-editable ScriptableObject holding the SpriteAtlas and per-state cursor mappings
    /// (4 resize directions covering 8 edges/corners, I-beam text cursor, plus multiple desktop-pet cursors).
    /// </summary>
    [CreateAssetMenu(fileName = "DesktopCursorCatalog", menuName = "DesktopGame/Desktop Cursor Catalog")]
    public sealed class DesktopCursorCatalog : ScriptableObject
    {
        [Header("Packed Sprite Atlas")]
        [SerializeField] private SpriteAtlas _cursorAtlas;

        [Header("Cursor State Styles")]
        [SerializeField] private List<DesktopCursorStyleEntry> _entries = new();

        [Header("Extra Pet Hover Styles (Optional Variety)")]
        [Tooltip("If non-empty, hovering the desktop pet can use or cycle among these extra pet cursor variants.")]
        [SerializeField] private List<DesktopCursorStyleEntry> _extraPetHoverVariants = new();

        private Dictionary<DesktopCursorKind, DesktopCursorStyleEntry> _lookup;
        private readonly Dictionary<string, Sprite> _atlasCache = new(StringComparer.OrdinalIgnoreCase);

        public SpriteAtlas CursorAtlas => _cursorAtlas;
        public IReadOnlyList<DesktopCursorStyleEntry> Entries => _entries;
        public IReadOnlyList<DesktopCursorStyleEntry> ExtraPetHoverVariants => _extraPetHoverVariants;

        public void RebuildCache()
        {
            _lookup = new Dictionary<DesktopCursorKind, DesktopCursorStyleEntry>();
            _atlasCache.Clear();

            if (_entries == null)
                return;

            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                if (e != null)
                    _lookup[e.Kind] = e;
            }
        }

        public bool TryResolve(DesktopCursorKind kind, out Sprite sprite, out Vector2 hotspotNormalized, out Vector2 displaySize)
        {
            if (_lookup == null)
                RebuildCache();

            if (_lookup.TryGetValue(kind, out var entry) && entry != null)
            {
                sprite = ResolveEntrySprite(entry);
                hotspotNormalized = entry.HotspotNormalized;
                displaySize = entry.DisplaySize.sqrMagnitude > 1f ? entry.DisplaySize : new Vector2(32f, 32f);
                return sprite != null;
            }

            sprite = null;
            hotspotNormalized = new Vector2(0.5f, 0.5f);
            displaySize = new Vector2(32f, 32f);
            return false;
        }

        private Sprite ResolveEntrySprite(DesktopCursorStyleEntry entry)
        {
            if (_cursorAtlas != null && !string.IsNullOrEmpty(entry.AtlasSpriteName))
            {
                if (!_atlasCache.TryGetValue(entry.AtlasSpriteName, out var cached) || cached == null)
                {
                    cached = _cursorAtlas.GetSprite(entry.AtlasSpriteName);
                    if (cached != null)
                        _atlasCache[entry.AtlasSpriteName] = cached;
                }
                if (cached != null)
                    return cached;
            }

            return entry.Sprite;
        }
    }
}
