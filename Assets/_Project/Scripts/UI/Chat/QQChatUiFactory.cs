using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WWChat;

namespace DesktopGame
{
    internal sealed class QQChatUiFactory
    {
        private readonly TMP_FontAsset _font;
        private readonly Sprite _roundedShadowSprite;
        private readonly Sprite _circleMaskSprite;
        private readonly Sprite _statusOnlineSprite;
        private readonly List<Button> _generatedButtons = new();

        internal QQChatUiFactory(TMP_FontAsset font, Sprite roundedSprite, Sprite roundedShadowSprite,
            Sprite circleMaskSprite, Sprite statusOnlineSprite)
        {
            _font = font;
            RoundedSprite = roundedSprite;
            _roundedShadowSprite = roundedShadowSprite;
            _circleMaskSprite = circleMaskSprite;
            _statusOnlineSprite = statusOnlineSprite;
        }

        internal Sprite RoundedSprite { get; }

        internal static Color ChatAccent => AeroTheme.Accent;
        internal static Color OtherBubble => AeroTheme.PanelBg;
        internal static Color OwnBubble => AeroTheme.BubbleSelf;
        internal static Color RowBackground => AeroTheme.WindowBody;
        internal static Color SelectedRow => AeroTheme.SelectionBg;
        internal static Color ControlBackground => AeroTheme.ButtonBottom;
        internal static Color PopupBackground => AeroTheme.WindowBody;
        internal static Color MainText => AeroTheme.TextPrimary;
        internal static Color SecondaryText => AeroTheme.TextSecondary;
        internal static Color OnlineColor => AeroTheme.Hex(0x21864B);
        internal static Color OfflineColor => AeroTheme.Hex(0x777777);
        internal static Color UnreadColor => AeroTheme.Hex(0xC82B36);

        internal RectTransform CreateAvatarWidget(Transform parent, ChatChannel ch, float size, Vector2 pos)
        {
            if (ch.Kind == ChatChannelKind.Group && ch.Members.Count >= 2)
            {
                var maskGo = new GameObject("GroupAvatarMask", typeof(RectTransform), typeof(Image), typeof(Mask));
                maskGo.transform.SetParent(parent, false);
                var rect = maskGo.GetComponent<RectTransform>();
                rect.anchorMin = new Vector2(0f, 0.5f);
                rect.anchorMax = new Vector2(0f, 0.5f);
                rect.pivot = new Vector2(0f, 0.5f);
                rect.sizeDelta = new Vector2(size, size);
                rect.anchoredPosition = pos;

                var mImg = maskGo.GetComponent<Image>();
                mImg.sprite = _circleMaskSprite;
                mImg.color = AeroTheme.PanelAlt;
                maskGo.GetComponent<Mask>().showMaskGraphic = true;

                int count = Mathf.Min(4, ch.Members.Count);
                for (int i = 0; i < count; i++)
                {
                    var cell = new GameObject($"Member_{i}", typeof(RectTransform), typeof(Image));
                    cell.transform.SetParent(maskGo.transform, false);
                    var cRect = cell.GetComponent<RectTransform>();
                    float x0 = (i % 2) * 0.5f;
                    float y0 = i < 2 ? 0.5f : 0f;
                    cRect.anchorMin = new Vector2(x0, y0);
                    cRect.anchorMax = new Vector2(x0 + 0.5f, y0 + 0.5f);
                    cRect.offsetMin = new Vector2(0.5f, 0.5f);
                    cRect.offsetMax = new Vector2(-0.5f, -0.5f);
                    var cImg = cell.GetComponent<Image>();
                    cImg.sprite = ch.Members[i] ? ch.Members[i].DefaultAvatar : null;
                    cImg.color = cImg.sprite != null ? Color.white : (ch.Members[i] ? ch.Members[i].AccentColor : Color.gray);
                }

                return rect;
            }

            var av = CreateSingleAvatar(parent, ch.DisplayIcon, size);
            av.anchorMin = new Vector2(0f, 0.5f);
            av.anchorMax = new Vector2(0f, 0.5f);
            av.pivot = new Vector2(0f, 0.5f);
            av.anchoredPosition = pos;
            return av;
        }

        internal Image CreatePresenceDot(RectTransform avatar)
        {
            var dot = new GameObject("PresenceDot", typeof(RectTransform), typeof(Image), typeof(Outline));
            dot.transform.SetParent(avatar.parent, false);
            var rect = dot.GetComponent<RectTransform>();
            rect.anchorMin = avatar.anchorMin;
            rect.anchorMax = avatar.anchorMax;
            rect.anchoredPosition = avatar.anchoredPosition +
                Vector2.Scale(avatar.sizeDelta, new Vector2(0.84f, 0.16f) - avatar.pivot);
            rect.sizeDelta = new Vector2(10f, 10f);

            var image = dot.GetComponent<Image>();
            image.sprite = _statusOnlineSprite;
            image.raycastTarget = false;
            var outline = dot.GetComponent<Outline>();
            outline.effectColor = Color.white;
            outline.effectDistance = new Vector2(1.25f, -1.25f);
            return image;
        }

        internal RectTransform CreateSingleAvatar(Transform parent, Sprite sprite, float size)
        {
            var maskGo = new GameObject("Profile", typeof(RectTransform), typeof(Image), typeof(Mask), typeof(LayoutElement));
            maskGo.transform.SetParent(parent, false);
            var rect = maskGo.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(size, size);
            var le = maskGo.GetComponent<LayoutElement>();
            le.preferredWidth = size;
            le.preferredHeight = size;
            le.minWidth = size;
            le.minHeight = size;

            var mImg = maskGo.GetComponent<Image>();
            mImg.sprite = _circleMaskSprite;
            mImg.color = Color.white;
            maskGo.GetComponent<Mask>().showMaskGraphic = false;

            var imgGo = new GameObject("Image", typeof(RectTransform), typeof(Image));
            imgGo.transform.SetParent(maskGo.transform, false);
            Stretch(imgGo.GetComponent<RectTransform>());
            var img = imgGo.GetComponent<Image>();
            img.sprite = sprite;
            img.color = sprite != null ? Color.white : ChatAccent;
            return rect;
        }

        internal TextMeshProUGUI CreateTmp(string name, Transform parent, string text, float size, Color color, FontStyles style, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            if (_font != null) tmp.font = _font;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.fontStyle = style;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            return tmp;
        }

        internal static void ApplySliced(Image img, Sprite sprite, Color color, float ppuMultiplier)
        {
            if (sprite != null)
            {
                img.sprite = sprite;
                img.type = sprite.border.sqrMagnitude > 0.01f ? Image.Type.Sliced : Image.Type.Simple;
                img.pixelsPerUnitMultiplier = ppuMultiplier;
            }
            img.color = color;
        }

        internal static void ConfigureHoverTint(Button btn)
        {
            var cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = AeroTheme.Hex(0xF1F1F1);
            cb.pressedColor = AeroTheme.Hex(0xDFDFDF);
            cb.selectedColor = Color.white;
            cb.fadeDuration = 0.05f;
            btn.colors = cb;
        }

        internal static void Stretch(RectTransform rt, float padX = 0f, float padY = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }

        internal static void SetAnchors(RectTransform rt, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }

        internal void AttachSoftShadow(Transform parent, float expand, float alpha)
        {
            if (_roundedShadowSprite == null) return;
            var sh = new GameObject("Shadow", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            sh.transform.SetParent(parent, false);
            sh.transform.SetAsFirstSibling();
            sh.GetComponent<LayoutElement>().ignoreLayout = true;
            var rt = sh.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(-expand, -expand);
            rt.offsetMax = new Vector2(expand, expand);
            var img = sh.GetComponent<Image>();
            ApplySliced(img, _roundedShadowSprite, new Color(0f, 0f, 0f, alpha), 0.85f);
            img.raycastTarget = false;
        }

        internal void ClearList(List<GameObject> list)
        {
            foreach (var item in list)
                DestroyGenerated(item);
            list.Clear();
        }

        internal void DestroyGenerated(GameObject item)
        {
            if (item == null)
                return;

            item.SetActive(false);
            item.GetComponentsInChildren(true, _generatedButtons);
            foreach (var button in _generatedButtons)
                button.onClick.RemoveAllListeners();
            _generatedButtons.Clear();
            Object.Destroy(item);
        }
    }
}
