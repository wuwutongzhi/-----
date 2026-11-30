using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DesktopGame
{
    public static class AeroTheme
    {
        public static readonly Color WindowBody = Color.white;
        public static readonly Color PanelBg = Hex(0xF5F5F5);
        public static readonly Color PanelAlt = Hex(0xEEEEEE);
        public static readonly Color ChatCanvas = Hex(0xF7F7F7);
        public static readonly Color MediaStage = Hex(0x242424);
        public static readonly Color MediaThumbBg = Hex(0xE7E7E7);
        public static readonly Color Divider = Hex(0xDADADA);
        public static readonly Color DividerSoft = Hex(0xE9E9E9);
        public static readonly Color ScrollHandle = Hex(0xA6A6A6);

        public static readonly Color TextPrimary = Hex(0x252525);
        public static readonly Color TextSecondary = Hex(0x605E5C);
        public static readonly Color TextMuted = Hex(0x716F6D);
        public static readonly Color TextOnAccent = Color.white;

        public static readonly Color Accent = Hex(0x0067C0);
        public static readonly Color AccentHover = Hex(0x005BA9);
        public static readonly Color AccentPressed = Hex(0x004C8E);
        public static readonly Color AccentSoft = Hex(0xE6F1FA);
        public static readonly Color SelectionBg = AccentSoft;
        public static readonly Color SelectionBorder = Hex(0x9BC6E8);
        public static readonly Color HoverBg = Hex(0xEAEAEA);
        public static readonly Color PressedBg = Hex(0xDEDEDE);
        public static readonly Color ButtonBottom = Hex(0xF2F2F2);
        public static readonly Color UnreadDot = Accent;

        public static readonly Color BubbleSelf = AccentSoft;
        public static readonly Color BubbleOther = Color.white;

        public static Color Hex(uint rgb, float alpha = 1f) =>
            new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, alpha);

        public static Color WithAlpha(Color color, float alpha) => new(color.r, color.g, color.b, alpha);

        public static void SetSurface(Image image, Color color)
        {
            if (image == null)
                return;

            image.sprite = null;
            image.type = Image.Type.Simple;
            image.color = color;
        }

        public static void StyleButton(Button button, bool accent = false)
        {
            if (button == null)
                return;

            SetSurface(button.targetGraphic as Image, accent ? Accent : ButtonBottom);
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = Hex(0xF2F2F2);
            colors.pressedColor = Hex(0xE4E4E4);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(1f, 1f, 1f, 0.5f);
            colors.fadeDuration = 0.05f;
            button.colors = colors;

            foreach (var text in button.GetComponentsInChildren<TMP_Text>(true))
                text.color = accent ? TextOnAccent : TextPrimary;
        }

        public static void ApplyWindowChrome(GameObject container, Transform titleBar, DesktopThemeConfig theme)
        {
            if (titleBar == null)
                return;

            SetSurface(container.GetComponent<Image>(), WindowBody);
            SetSurface(titleBar.GetComponent<Image>(), WindowBody);
            SetSurface(container.transform.Find("Content")?.GetComponent<Image>(), WindowBody);

            if (container.TryGetComponent<Shadow>(out var legacyShadow))
                legacyShadow.enabled = false;

            foreach (Transform child in titleBar)
            {
                if (child.TryGetComponent<Button>(out var button))
                    StyleCaptionButton(button, theme);
                else if (child.TryGetComponent<TMP_Text>(out var text))
                    text.color = TextPrimary;
            }

            var captionButtons = titleBar.Find("CaptionButtons");
            if (captionButtons != null)
            {
                foreach (Transform child in captionButtons)
                {
                    if (child.TryGetComponent<Button>(out var button))
                        StyleCaptionButton(button, theme);
                }
            }
        }

        private static void StyleCaptionButton(Button button, DesktopThemeConfig theme)
        {
            SetSurface(button.targetGraphic as Image, Color.white);

            bool close = button.name == "Close";
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = close ? Hex(0xFBE7E9) : HoverBg;
            colors.pressedColor = close ? Hex(0xF4CDD1) : PressedBg;
            colors.selectedColor = Color.white;
            colors.fadeDuration = 0.05f;
            button.colors = colors;

            var sprite = button.name switch
            {
                "Close" => theme?.WindowCloseIcon,
                "Minimize" => theme?.WindowMinimizeIcon,
                "Maximize" => theme?.WindowMaximizeIcon,
                _ => null
            };
            var icon = button.transform.Find("Icon")?.GetComponent<Image>();
            if (icon == null)
            {
                foreach (var image in button.GetComponentsInChildren<Image>(true))
                {
                    if (image == button.targetGraphic || image.sprite == null || image.raycastTarget)
                        continue;

                    icon = image;
                    break;
                }
            }
            if (icon == null && sprite != null)
            {
                var graphic = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                graphic.layer = button.gameObject.layer;
                var rect = (RectTransform)graphic.transform;
                rect.SetParent(button.transform, false);
                rect.sizeDelta = new Vector2(14f, 14f);
                icon = graphic.GetComponent<Image>();
                icon.preserveAspect = true;
                icon.raycastTarget = false;
            }
            if (icon != null && sprite != null)
                icon.sprite = sprite;

            foreach (var graphic in button.GetComponentsInChildren<Graphic>(true))
            {
                if (graphic == button.targetGraphic)
                    continue;

                if (icon != null)
                    graphic.enabled = graphic == icon;
                graphic.color = TextPrimary;
            }
        }
    }
}
