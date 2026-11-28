using System;
using UnityEngine;
using UnityEngine.UI;

namespace DesktopGame
{
    public enum DesktopNotificationKind
    {
        Info = 0,
        Success = 1,
        Error = 2,
        Chat = 3
    }

    [Serializable]
    public struct DesktopWallpaperEntry
    {
        public string Id;
        public string DisplayName;
        public Texture2D Texture;
        public Color Tint;
    }

    /// <summary>
    /// Centralized OS desktop theme asset (ScriptableObject, injected via VContainer).
    /// Focuses on desktop background/wallpaper, OS panel surfaces, shadows, and notification accents
    /// without overriding app icons.
    /// </summary>
    [CreateAssetMenu(fileName = "DesktopThemeConfig", menuName = "DesktopGame/Desktop Theme Config")]
    public sealed class DesktopThemeConfig : ScriptableObject
    {
        [Header("Desktop Background / Wallpaper")]
        [Tooltip("Optional desktop wallpaper texture. Leave empty to keep DesktopUIView's default Wallpaper.")]
        [SerializeField] private Texture2D _desktopWallpaper;
        [SerializeField] private Color _desktopBackgroundTint = Color.white;
        [SerializeField] private bool _applyBackgroundTintWhenNoWallpaper;
        [SerializeField] private DesktopWallpaperEntry[] _wallpaperPresets = Array.Empty<DesktopWallpaperEntry>();

        [Header("9-Slice Rounded & Shadow Sprites")]
        [SerializeField] private Sprite _roundedPanelSprite;
        [SerializeField] private Sprite _roundedOutlineSprite;
        [SerializeField] private Sprite _roundedShadowSprite;
        [SerializeField] private Sprite _squareShadowSprite;

        [Header("9-Slice Corner Scale (Higher = Tighter Corner Radius)")]
        [SerializeField] private float _panelCornerMultiplier = 5.5f;
        [SerializeField] private float _buttonCornerMultiplier = 7.5f;
        [SerializeField] private float _badgeCornerMultiplier = 10f;

        [Header("Core Surface Palette")]
        [SerializeField] private Color _surfacePanel = new(0.992f, 0.996f, 1f, 0.98f);
        [SerializeField] private Color _surfaceHeader = new(0.935f, 0.962f, 0.985f, 1f);
        [SerializeField] private Color _surfaceAccent = new(0.925f, 0.957f, 0.980f, 1f);
        [SerializeField] private Color _surfaceHover = new(0.890f, 0.945f, 0.984f, 1f);
        [SerializeField] private Color _surfacePressed = new(0.800f, 0.894f, 0.957f, 1f);
        [SerializeField] private Color _borderColor = new(0.710f, 0.800f, 0.875f, 0.92f);
        [SerializeField] private Color _shadowColor = new(0.04f, 0.10f, 0.18f, 0.28f);
        [SerializeField] private Color _backdropDimColor = new(0.06f, 0.12f, 0.19f, 0.34f);

        [Header("Typography & Action Palette")]
        [SerializeField] private Color _textPrimary = new(0.090f, 0.188f, 0.290f, 1f);
        [SerializeField] private Color _textMuted = new(0.450f, 0.550f, 0.650f, 1f);
        [SerializeField] private Color _accentNavy = new(0.102f, 0.188f, 0.294f, 1f);
        [SerializeField] private Color _accentNavyHover = new(0.165f, 0.290f, 0.435f, 1f);
        [SerializeField] private Color _dangerText = new(0.740f, 0.165f, 0.180f, 1f);
        [SerializeField] private Color _dangerHover = new(0.988f, 0.915f, 0.915f, 1f);

        [Header("Notification Accents")]
        [SerializeField] private Color _notificationBg = new(0.988f, 0.994f, 1f, 0.97f);
        [SerializeField] private Color _notificationInfoAccent = new(0.18f, 0.50f, 0.82f, 1f);
        [SerializeField] private Color _notificationSuccessAccent = new(0.14f, 0.60f, 0.38f, 1f);
        [SerializeField] private Color _notificationErrorAccent = new(0.82f, 0.24f, 0.24f, 1f);
        [SerializeField] private Color _notificationChatAccent = new(0.20f, 0.56f, 0.92f, 1f);

        public Texture2D DesktopWallpaper => _desktopWallpaper;
        public Color DesktopBackgroundTint => _desktopBackgroundTint;
        public bool ApplyBackgroundTintWhenNoWallpaper => _applyBackgroundTintWhenNoWallpaper;
        public DesktopWallpaperEntry[] WallpaperPresets => _wallpaperPresets;

        public Sprite RoundedPanelSprite => _roundedPanelSprite;
        public Sprite RoundedOutlineSprite => _roundedOutlineSprite;
        public Sprite RoundedShadowSprite => _roundedShadowSprite;
        public Sprite SquareShadowSprite => _squareShadowSprite;

        public float PanelCornerMultiplier => Mathf.Max(1f, _panelCornerMultiplier);
        public float ButtonCornerMultiplier => Mathf.Max(1f, _buttonCornerMultiplier);
        public float BadgeCornerMultiplier => Mathf.Max(1f, _badgeCornerMultiplier);

        public Color SurfacePanel => _surfacePanel;
        public Color SurfaceHeader => _surfaceHeader;
        public Color SurfaceAccent => _surfaceAccent;
        public Color SurfaceHover => _surfaceHover;
        public Color SurfacePressed => _surfacePressed;
        public Color BorderColor => _borderColor;
        public Color ShadowColor => _shadowColor;
        public Color BackdropDimColor => _backdropDimColor;

        public Color TextPrimary => _textPrimary;
        public Color TextMuted => _textMuted;
        public Color AccentNavy => _accentNavy;
        public Color AccentNavyHover => _accentNavyHover;
        public Color DangerText => _dangerText;
        public Color DangerHover => _dangerHover;

        public Color NotificationBg => _notificationBg;

        public Color GetNotificationAccent(DesktopNotificationKind kind) => kind switch
        {
            DesktopNotificationKind.Success => _notificationSuccessAccent,
            DesktopNotificationKind.Error => _notificationErrorAccent,
            DesktopNotificationKind.Chat => _notificationChatAccent,
            _ => _notificationInfoAccent
        };

        public void ApplyDesktopBackground(RawImage wallpaperRawImage, AspectRatioFitter aspectFitter = null)
        {
            if (wallpaperRawImage == null)
                return;

            if (_desktopWallpaper != null)
            {
                wallpaperRawImage.texture = _desktopWallpaper;
                wallpaperRawImage.color = _desktopBackgroundTint;
                if (aspectFitter != null && _desktopWallpaper.height > 0)
                    aspectFitter.aspectRatio = (float)_desktopWallpaper.width / _desktopWallpaper.height;
            }
            else if (_applyBackgroundTintWhenNoWallpaper)
            {
                wallpaperRawImage.color = _desktopBackgroundTint;
            }
        }

        public void ApplyRoundedFill(Image image, Color color, float? cornerMultiplier = null)
        {
            if (image == null)
                return;

            image.color = color;
            if (_roundedPanelSprite != null)
            {
                image.sprite = _roundedPanelSprite;
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = cornerMultiplier ?? PanelCornerMultiplier;
            }
        }

        public void ApplyRoundedOutline(Image image, Color color, float? cornerMultiplier = null)
        {
            if (image == null)
                return;

            image.color = color;
            if (_roundedOutlineSprite != null)
            {
                image.sprite = _roundedOutlineSprite;
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = cornerMultiplier ?? PanelCornerMultiplier;
            }
        }

        public GameObject AttachSoftShadow(Transform target, float spread = 16f, Vector2 offset = default, bool rounded = true, float alphaScale = 1f)
        {
            if (target == null)
                return null;

            Sprite shadowSprite = rounded
                ? (_roundedShadowSprite != null ? _roundedShadowSprite : _squareShadowSprite)
                : (_squareShadowSprite != null ? _squareShadowSprite : _roundedShadowSprite);

            if (shadowSprite == null)
                return null;

            var existing = target.Find("OS_DropShadow");
            GameObject shadowGo = existing != null
                ? existing.gameObject
                : new GameObject("OS_DropShadow", typeof(RectTransform), typeof(Image));

            shadowGo.transform.SetParent(target, false);
            shadowGo.transform.SetSiblingIndex(0);

            var rect = shadowGo.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(-spread + offset.x, -spread + offset.y);
            rect.offsetMax = new Vector2(spread + offset.x, spread + offset.y);

            var img = shadowGo.GetComponent<Image>();
            img.sprite = shadowSprite;
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 1.25f;
            var col = _shadowColor;
            col.a = Mathf.Clamp01(col.a * alphaScale);
            img.color = col;
            img.raycastTarget = false;
            return shadowGo;
        }
    }
}
