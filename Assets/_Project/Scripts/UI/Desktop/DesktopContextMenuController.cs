using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WWAudio;

namespace DesktopGame
{
    /// <summary>
    /// Builds and manages the shared floating desktop OS right-click context menu.
    /// </summary>
    internal sealed class DesktopContextMenuController
    {
        private static readonly Color TextPrimary = AeroTheme.TextPrimary;
        private static readonly Color MenuHover = AeroTheme.HoverBg;
        private static readonly Color MenuPressed = AeroTheme.PressedBg;
        private static readonly Color DangerText = new(0.700f, 0.165f, 0.165f, 1f);
        private static readonly Color DangerHover = new(0.988f, 0.915f, 0.915f, 1f);
        private static readonly Color BorderColor = AeroTheme.Divider;

        private readonly DesktopThemeConfig _theme;
        private readonly IAudioService _audio;
        private readonly Func<TMP_FontAsset> _fontProvider;
        private readonly List<GameObject> _menuButtons = new();

        private GameObject _contextBackdrop;
        private RectTransform _contextPanel;
        private RectTransform _contextContent;

        public DesktopContextMenuController(
            DesktopThemeConfig theme,
            IAudioService audio,
            Func<TMP_FontAsset> fontProvider)
        {
            _theme = theme;
            _audio = audio;
            _fontProvider = fontProvider;
        }

        public void BuildUi(RectTransform overlayRoot)
        {
            _contextBackdrop = new GameObject("ContextMenuBackdrop", typeof(RectTransform), typeof(Image), typeof(EmptyAreaRightClickHandler));
            _contextBackdrop.transform.SetParent(overlayRoot, false);
            var bdRect = _contextBackdrop.GetComponent<RectTransform>();
            bdRect.anchorMin = Vector2.zero;
            bdRect.anchorMax = Vector2.one;
            bdRect.offsetMin = Vector2.zero;
            bdRect.offsetMax = Vector2.zero;

            var bdImg = _contextBackdrop.GetComponent<Image>();
            bdImg.color = new Color(0f, 0f, 0f, 0f);
            bdImg.raycastTarget = true;

            var bdHandler = _contextBackdrop.GetComponent<EmptyAreaRightClickHandler>();
            bdHandler.LeftClicked += Hide;
            bdHandler.RightClicked += _ => Hide();

            var panelGo = new GameObject("ContextMenuPanel", typeof(RectTransform), typeof(Image));
            panelGo.transform.SetParent(overlayRoot, false);
            _contextPanel = panelGo.GetComponent<RectTransform>();
            _contextPanel.anchorMin = new Vector2(0.5f, 0.5f);
            _contextPanel.anchorMax = new Vector2(0.5f, 0.5f);
            _contextPanel.pivot = new Vector2(0f, 1f);

            var panelImg = panelGo.GetComponent<Image>();
            Color borderCol = _theme != null ? _theme.BorderColor : BorderColor;
            Color panelBg = _theme != null ? _theme.SurfacePanel : Color.white;
            if (_theme != null)
            {
                _theme.ApplyRoundedFill(panelImg, panelBg, _theme.PanelCornerMultiplier);
                _theme.AttachSoftShadow(panelGo.transform, spread: 14f, offset: new Vector2(0f, -3f), rounded: true, alphaScale: 0.9f);
            }
            else
            {
                panelImg.color = borderCol;
                var shadow = panelGo.AddComponent<Shadow>();
                shadow.effectColor = new Color(0.05f, 0.11f, 0.18f, 0.22f);
                shadow.effectDistance = new Vector2(3f, -4f);
            }

            if (_theme != null)
            {
                var outlineGo = new GameObject("Outline", typeof(RectTransform), typeof(Image));
                outlineGo.transform.SetParent(panelGo.transform, false);
                var oRect = outlineGo.GetComponent<RectTransform>();
                oRect.anchorMin = Vector2.zero;
                oRect.anchorMax = Vector2.one;
                oRect.offsetMin = Vector2.zero;
                oRect.offsetMax = Vector2.zero;
                var oImg = outlineGo.GetComponent<Image>();
                oImg.raycastTarget = false;
                _theme.ApplyRoundedOutline(oImg, borderCol, _theme.PanelCornerMultiplier);
            }

            var innerGo = new GameObject("Inner", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            innerGo.transform.SetParent(panelGo.transform, false);
            _contextContent = innerGo.GetComponent<RectTransform>();
            _contextContent.anchorMin = Vector2.zero;
            _contextContent.anchorMax = Vector2.one;
            _contextContent.offsetMin = new Vector2(1.5f, 1.5f);
            _contextContent.offsetMax = new Vector2(-1.5f, -1.5f);
            var innerImg = innerGo.GetComponent<Image>();
            innerImg.color = _theme != null ? new Color(1f, 1f, 1f, 0f) : Color.white;
            innerImg.raycastTarget = false;

            var vlg = innerGo.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(5, 5, 5, 5);
            vlg.spacing = 2f;
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            _contextBackdrop.SetActive(false);
            panelGo.SetActive(false);
        }

        public void Show(
            Vector2 screenPosition,
            RectTransform overlayRoot,
            Func<Vector2, Vector2> screenToLocal,
            OsContextMenuOption[] options)
        {
            if (options == null || options.Length == 0 || overlayRoot == null || _contextPanel == null)
                return;

            ClearMenuButtons();

            const float itemHeight = 36f;
            const float itemSpacing = 2f;
            const float vlgPad = 5f;
            const float borderSize = 1.5f;
            const float labelPadX = 14f;
            const float minPanelW = 188f;
            const float maxPanelW = 320f;

            float maxLabelWidth = 0f;
            for (int i = 0; i < options.Length; i++)
            {
                var opt = options[i];
                var btn = CreateMenuButton(opt.Label, opt.IsDanger, itemHeight, labelPadX, out var labelTmp);
                if (labelTmp != null)
                {
                    Vector2 pref = labelTmp.GetPreferredValues(opt.Label ?? string.Empty);
                    if (pref.x > maxLabelWidth)
                        maxLabelWidth = pref.x;
                }

                var captured = opt.Callback;
                btn.onClick.AddListener(() =>
                {
                    _audio?.Play(DesktopAudioKeys.UiClick);
                    Hide();
                    captured?.Invoke();
                });
                _menuButtons.Add(btn.gameObject);
            }

            _audio?.Play(DesktopAudioKeys.UiMouseClick);

            float extraHorizontal = (borderSize + vlgPad + labelPadX) * 2f + 12f;
            float panelW = Mathf.Clamp(Mathf.Ceil(maxLabelWidth + extraHorizontal), minPanelW, maxPanelW);
            float panelH = borderSize * 2f + vlgPad * 2f + options.Length * itemHeight + Mathf.Max(0, options.Length - 1) * itemSpacing;

            overlayRoot.SetAsLastSibling();
            _contextBackdrop.SetActive(true);
            _contextPanel.gameObject.SetActive(true);
            _contextPanel.sizeDelta = new Vector2(panelW, panelH);

            LayoutRebuilder.ForceRebuildLayoutImmediate(_contextContent);

            var localPos = screenToLocal(screenPosition);
            Rect bounds = overlayRoot.rect;
            float targetX = localPos.x + panelW > bounds.xMax - 8f ? localPos.x - panelW : localPos.x;
            float targetY = localPos.y - panelH < bounds.yMin + 8f ? localPos.y + panelH : localPos.y;
            float clampedX = Mathf.Clamp(targetX, bounds.xMin + 8f, bounds.xMax - panelW - 8f);
            float clampedY = Mathf.Clamp(targetY, bounds.yMin + panelH + 8f, bounds.yMax - 8f);
            _contextPanel.anchoredPosition = new Vector2(clampedX, clampedY);
        }

        public void Hide()
        {
            if (_contextBackdrop != null)
                _contextBackdrop.SetActive(false);
            if (_contextPanel != null)
                _contextPanel.gameObject.SetActive(false);
        }

        private Button CreateMenuButton(string label, bool isDanger, float itemHeight, float labelPadX, out TextMeshProUGUI labelTmp)
        {
            var go = new GameObject("MenuItem_" + label, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(_contextContent, false);

            var rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(0f, itemHeight);

            var le = go.GetComponent<LayoutElement>();
            le.minHeight = itemHeight;
            le.preferredHeight = itemHeight;
            le.flexibleHeight = 0f;

            var img = go.GetComponent<Image>();
            if (_theme != null)
                _theme.ApplyRoundedFill(img, Color.white, _theme.ButtonCornerMultiplier);
            else
                img.color = Color.white;

            Color hoverCol = isDanger
                ? (_theme != null ? _theme.DangerHover : DangerHover)
                : (_theme != null ? _theme.SurfaceHover : MenuHover);
            Color pressedCol = isDanger
                ? (_theme != null ? _theme.DangerHover : DangerHover)
                : (_theme != null ? _theme.SurfacePressed : MenuPressed);

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.colors = new ColorBlock
            {
                normalColor = new Color(1f, 1f, 1f, 0f),
                highlightedColor = hoverCol,
                pressedColor = pressedCol,
                selectedColor = hoverCol,
                disabledColor = new Color(0.92f, 0.94f, 0.96f, 0.8f),
                colorMultiplier = 1f,
                fadeDuration = 0.06f
            };

            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(go.transform, false);
            var txtRect = txtGo.GetComponent<RectTransform>();
            txtRect.anchorMin = Vector2.zero;
            txtRect.anchorMax = Vector2.one;
            txtRect.offsetMin = new Vector2(labelPadX, 0f);
            txtRect.offsetMax = new Vector2(-labelPadX, 0f);

            labelTmp = txtGo.GetComponent<TextMeshProUGUI>();
            DesktopOsOverlayHost.ApplyFont(_fontProvider?.Invoke(), labelTmp, 18f, isDanger ? DangerText : TextPrimary, TextAlignmentOptions.MidlineLeft);
            labelTmp.overflowMode = TextOverflowModes.Ellipsis;
            labelTmp.text = label;
            labelTmp.raycastTarget = false;

            return btn;
        }

        private void ClearMenuButtons()
        {
            for (int i = 0; i < _menuButtons.Count; i++)
            {
                if (_menuButtons[i] != null)
                    UnityEngine.Object.Destroy(_menuButtons[i]);
            }
            _menuButtons.Clear();
        }
    }
}
