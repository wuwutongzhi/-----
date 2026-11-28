using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WWAudio;

namespace DesktopGame
{
    /// <summary>
    /// Modern stacked OS notification host anchored at bottom-right above the taskbar.
    /// Supports animated slide-in/fade-out, status icons, close button, and click-to-act callbacks
    /// (e.g., clicking a Vivian chat notification directly opens the Chat window).
    /// </summary>
    public sealed class DesktopNotificationStack : MonoBehaviour
    {
        private sealed class CardEntry
        {
            public GameObject Root;
            public RectTransform Rect;
            public RectTransform VisualRect;
            public CanvasGroup Group;
            public float Remaining;
            public float EnterElapsed;
            public bool Closing;
            public float CloseElapsed;
            public Action OnClicked;
        }

        private const int MaxVisibleCards = 4;
        private const float CardWidth = 356f;
        private const float CardHeight = 84f;
        private const float EnterDuration = 0.22f;
        private const float ExitDuration = 0.18f;
        private const float SlideOffsetX = 48f;

        private readonly List<CardEntry> _cards = new();

        private DesktopThemeConfig _theme;
        private IAudioService _audio;
        private TMP_FontAsset _font;
        private RectTransform _stackRoot;

        public void Initialize(DesktopThemeConfig theme, IAudioService audio, TMP_FontAsset font)
        {
            _theme = theme;
            _audio = audio;
            if (font != null)
                _font = font;

            EnsureStackRoot();
        }

        public void SetFont(TMP_FontAsset font)
        {
            if (font != null)
                _font = font;
        }

        public void Show(
            string title,
            string message,
            DesktopNotificationKind kind = DesktopNotificationKind.Info,
            Action onClicked = null,
            string actionHint = null,
            float duration = 3.2f,
            bool playSound = true)
        {
            EnsureStackRoot();
            if (_stackRoot == null)
                return;

            // Trim oldest active card if stack is full
            int activeCount = 0;
            CardEntry oldestActive = null;
            for (int i = 0; i < _cards.Count; i++)
            {
                if (!_cards[i].Closing)
                {
                    activeCount++;
                    oldestActive ??= _cards[i];
                }
            }
            if (activeCount >= MaxVisibleCards && oldestActive != null)
                BeginClose(oldestActive);

            var entry = BuildCard(
                string.IsNullOrWhiteSpace(title) ? DefaultTitleForKind(kind) : title,
                message ?? string.Empty,
                kind,
                onClicked,
                actionHint,
                Mathf.Max(1.4f, duration));

            _cards.Add(entry);
            transform.SetAsLastSibling();

            if (playSound && _audio != null)
            {
                string cue = kind switch
                {
                    DesktopNotificationKind.Error => DesktopAudioKeys.OsError,
                    DesktopNotificationKind.Chat => DesktopAudioKeys.ChatReceived,
                    _ => DesktopAudioKeys.OsNotification
                };
                _audio.Play(cue);
            }
        }

        public void ClearAll()
        {
            for (int i = 0; i < _cards.Count; i++)
            {
                if (_cards[i].Root != null)
                    Destroy(_cards[i].Root);
            }
            _cards.Clear();
        }

        private void Update()
        {
            if (_cards.Count == 0)
                return;

            float dt = Time.unscaledDeltaTime;
            for (int i = _cards.Count - 1; i >= 0; i--)
            {
                var card = _cards[i];
                if (card.Root == null)
                {
                    _cards.RemoveAt(i);
                    continue;
                }

                if (!card.Closing)
                {
                    if (card.EnterElapsed < EnterDuration)
                    {
                        card.EnterElapsed += dt;
                        float t = Mathf.Clamp01(card.EnterElapsed / EnterDuration);
                        float ease = 1f - Mathf.Pow(1f - t, 3f);
                        card.Group.alpha = ease;
                        card.VisualRect.anchoredPosition = new Vector2(Mathf.Lerp(SlideOffsetX, 0f, ease), 0f);
                    }
                    else
                    {
                        card.Group.alpha = 1f;
                        card.VisualRect.anchoredPosition = Vector2.zero;
                    }

                    card.Remaining -= dt;
                    if (card.Remaining <= 0f)
                        BeginClose(card);
                }
                else
                {
                    card.CloseElapsed += dt;
                    float t = Mathf.Clamp01(card.CloseElapsed / ExitDuration);
                    float ease = t * t;
                    card.Group.alpha = 1f - ease;
                    card.VisualRect.anchoredPosition = new Vector2(Mathf.Lerp(0f, SlideOffsetX * 0.85f, ease), 0f);

                    if (t >= 1f)
                    {
                        Destroy(card.Root);
                        _cards.RemoveAt(i);
                    }
                }
            }
        }

        private static void BeginClose(CardEntry card)
        {
            if (card == null || card.Closing)
                return;
            card.Closing = true;
            card.CloseElapsed = 0f;
            if (card.Group != null)
                card.Group.blocksRaycasts = false;
        }

        private void EnsureStackRoot()
        {
            if (_stackRoot != null)
                return;

            var rect = GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(1f, 0f);
            rect.anchoredPosition = new Vector2(-18f, 76f);
            rect.sizeDelta = new Vector2(CardWidth, 420f);

            var vlg = gameObject.GetComponent<VerticalLayoutGroup>();
            if (vlg == null)
                vlg = gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.childAlignment = TextAnchor.LowerRight;
            vlg.spacing = 10f;
            vlg.padding = new RectOffset(0, 0, 0, 0);
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            _stackRoot = rect;
        }

        private CardEntry BuildCard(
            string title,
            string message,
            DesktopNotificationKind kind,
            Action onClicked,
            string actionHint,
            float duration)
        {
            Color accent = _theme != null ? _theme.GetNotificationAccent(kind) : DefaultAccentForKind(kind);
            Color bgColor = _theme != null ? _theme.NotificationBg : new Color(0.988f, 0.994f, 1f, 0.97f);
            Color primaryText = _theme != null ? _theme.TextPrimary : new Color(0.09f, 0.19f, 0.29f, 1f);
            Color mutedText = _theme != null ? _theme.TextMuted : new Color(0.45f, 0.55f, 0.65f, 1f);
            Color borderColor = _theme != null ? _theme.BorderColor : new Color(0.71f, 0.80f, 0.88f, 0.9f);

            var slotGo = new GameObject("NotificationSlot", typeof(RectTransform), typeof(LayoutElement));
            slotGo.transform.SetParent(_stackRoot, false);
            var slotRect = slotGo.GetComponent<RectTransform>();
            slotRect.sizeDelta = new Vector2(CardWidth, CardHeight);
            var le = slotGo.GetComponent<LayoutElement>();
            le.preferredWidth = CardWidth;
            le.preferredHeight = CardHeight;
            le.minHeight = CardHeight;

            var cardGo = new GameObject("CardVisual", typeof(RectTransform), typeof(CanvasGroup), typeof(Image), typeof(Button));
            cardGo.transform.SetParent(slotGo.transform, false);
            var visualRect = cardGo.GetComponent<RectTransform>();
            visualRect.anchorMin = Vector2.zero;
            visualRect.anchorMax = Vector2.one;
            visualRect.offsetMin = Vector2.zero;
            visualRect.offsetMax = Vector2.zero;
            visualRect.anchoredPosition = new Vector2(SlideOffsetX, 0f);

            var cg = cardGo.GetComponent<CanvasGroup>();
            cg.alpha = 0f;

            var bgImg = cardGo.GetComponent<Image>();
            if (_theme != null)
                _theme.ApplyRoundedFill(bgImg, bgColor, _theme.PanelCornerMultiplier);
            else
                bgImg.color = bgColor;

            _theme?.AttachSoftShadow(cardGo.transform, spread: 14f, offset: new Vector2(0f, -3f), rounded: true, alphaScale: 0.85f);

            // Subtle crisp border
            var borderGo = new GameObject("Border", typeof(RectTransform), typeof(Image));
            borderGo.transform.SetParent(cardGo.transform, false);
            StretchFill(borderGo.GetComponent<RectTransform>());
            var borderImg = borderGo.GetComponent<Image>();
            borderImg.raycastTarget = false;
            if (_theme != null)
                _theme.ApplyRoundedOutline(borderImg, borderColor, _theme.PanelCornerMultiplier);
            else
                borderImg.color = Color.clear;

            // Left colored accent pill
            var barGo = new GameObject("AccentBar", typeof(RectTransform), typeof(Image));
            barGo.transform.SetParent(cardGo.transform, false);
            var barRect = barGo.GetComponent<RectTransform>();
            barRect.anchorMin = new Vector2(0f, 0f);
            barRect.anchorMax = new Vector2(0f, 1f);
            barRect.pivot = new Vector2(0f, 0.5f);
            barRect.anchoredPosition = new Vector2(8f, 0f);
            barRect.sizeDelta = new Vector2(5f, -20f);
            var barImg = barGo.GetComponent<Image>();
            barImg.raycastTarget = false;
            if (_theme != null)
                _theme.ApplyRoundedFill(barImg, accent, _theme.BadgeCornerMultiplier);
            else
                barImg.color = accent;

            // Status icon badge
            var iconBadgeGo = new GameObject("IconBadge", typeof(RectTransform), typeof(Image));
            iconBadgeGo.transform.SetParent(cardGo.transform, false);
            var ibRect = iconBadgeGo.GetComponent<RectTransform>();
            ibRect.anchorMin = new Vector2(0f, 0.5f);
            ibRect.anchorMax = new Vector2(0f, 0.5f);
            ibRect.pivot = new Vector2(0f, 0.5f);
            ibRect.anchoredPosition = new Vector2(22f, 0f);
            ibRect.sizeDelta = new Vector2(36f, 36f);
            var ibImg = iconBadgeGo.GetComponent<Image>();
            ibImg.raycastTarget = false;
            Color badgeSoft = new(accent.r, accent.g, accent.b, 0.14f);
            if (_theme != null)
                _theme.ApplyRoundedFill(ibImg, badgeSoft, _theme.ButtonCornerMultiplier);
            else
                ibImg.color = badgeSoft;

            var glyphGo = new GameObject("StatusGlyph", typeof(RectTransform), typeof(TextMeshProUGUI));
            glyphGo.transform.SetParent(iconBadgeGo.transform, false);
            StretchFill(glyphGo.GetComponent<RectTransform>());
            var glyphTmp = glyphGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(glyphTmp, 18f, accent, FontStyles.Bold);
            glyphTmp.alignment = TextAlignmentOptions.Center;
            glyphTmp.text = SymbolForKind(kind);

            // Title text
            var titleGo = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
            titleGo.transform.SetParent(cardGo.transform, false);
            var tRect = titleGo.GetComponent<RectTransform>();
            tRect.anchorMin = new Vector2(0f, 1f);
            tRect.anchorMax = new Vector2(1f, 1f);
            tRect.pivot = new Vector2(0f, 1f);
            tRect.anchoredPosition = new Vector2(68f, -11f);
            tRect.sizeDelta = new Vector2(-104f, 22f);
            var titleTmp = titleGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(titleTmp, 16f, primaryText, FontStyles.Bold);
            titleTmp.text = title;
            titleTmp.overflowMode = TextOverflowModes.Truncate;

            // Body text
            var bodyGo = new GameObject("Body", typeof(RectTransform), typeof(TextMeshProUGUI));
            bodyGo.transform.SetParent(cardGo.transform, false);
            var bRect = bodyGo.GetComponent<RectTransform>();
            bRect.anchorMin = new Vector2(0f, 0f);
            bRect.anchorMax = new Vector2(1f, 1f);
            bRect.pivot = new Vector2(0f, 1f);
            bRect.offsetMin = new Vector2(68f, 10f);
            bRect.offsetMax = new Vector2(-28f, -34f);
            var bodyTmp = bodyGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(bodyTmp, 14.5f, mutedText, FontStyles.Normal);
            bodyTmp.textWrappingMode = TextWrappingModes.Normal;
            bodyTmp.overflowMode = TextOverflowModes.Truncate;
            bodyTmp.maxVisibleLines = 2;
            bodyTmp.text = string.IsNullOrEmpty(actionHint) ? message : $"{message}  ·  {actionHint}";

            var entry = new CardEntry
            {
                Root = slotGo,
                Rect = slotRect,
                VisualRect = visualRect,
                Group = cg,
                Remaining = duration,
                OnClicked = onClicked
            };

            // Card click handler
            var cardBtn = cardGo.GetComponent<Button>();
            cardBtn.targetGraphic = bgImg;
            cardBtn.colors = new ColorBlock
            {
                normalColor = bgColor,
                highlightedColor = onClicked != null ? new Color(0.955f, 0.978f, 1f, 0.99f) : bgColor,
                pressedColor = onClicked != null ? new Color(0.91f, 0.955f, 0.99f, 0.99f) : bgColor,
                selectedColor = bgColor,
                disabledColor = bgColor,
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };
            cardBtn.onClick.AddListener(() =>
            {
                _audio?.Play(DesktopAudioKeys.UiClick);
                var cb = entry.OnClicked;
                BeginClose(entry);
                cb?.Invoke();
            });

            // Close X button
            var closeGo = new GameObject("CloseBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            closeGo.transform.SetParent(cardGo.transform, false);
            var cRect = closeGo.GetComponent<RectTransform>();
            cRect.anchorMin = new Vector2(1f, 1f);
            cRect.anchorMax = new Vector2(1f, 1f);
            cRect.pivot = new Vector2(1f, 1f);
            cRect.anchoredPosition = new Vector2(-8f, -8f);
            cRect.sizeDelta = new Vector2(22f, 22f);
            var cImg = closeGo.GetComponent<Image>();
            cImg.color = new Color(1f, 1f, 1f, 0.01f);

            var closeBtn = closeGo.GetComponent<Button>();
            closeBtn.targetGraphic = cImg;
            closeBtn.onClick.AddListener(() => BeginClose(entry));

            var xTxtGo = new GameObject("X", typeof(RectTransform), typeof(TextMeshProUGUI));
            xTxtGo.transform.SetParent(closeGo.transform, false);
            StretchFill(xTxtGo.GetComponent<RectTransform>());
            var xTmp = xTxtGo.GetComponent<TextMeshProUGUI>();
            ApplyFont(xTmp, 15f, mutedText, FontStyles.Bold);
            xTmp.alignment = TextAlignmentOptions.Center;
            xTmp.text = "×";

            return entry;
        }

        private static string SymbolForKind(DesktopNotificationKind kind) => kind switch
        {
            DesktopNotificationKind.Success => "✓",
            DesktopNotificationKind.Error => "!",
            DesktopNotificationKind.Chat => "●",
            _ => "i"
        };

        private void ApplyFont(TMP_Text tmp, float size, Color color, FontStyles style)
        {
            if (_font != null)
                tmp.font = _font;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.fontStyle = style;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.richText = false;
            tmp.raycastTarget = false;
        }

        private static void StretchFill(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static string DefaultTitleForKind(DesktopNotificationKind kind) => kind switch
        {
            DesktopNotificationKind.Success => "操作完成",
            DesktopNotificationKind.Error => "系统提示",
            DesktopNotificationKind.Chat => "新消息",
            _ => "桌面通知"
        };

        private static Color DefaultAccentForKind(DesktopNotificationKind kind) => kind switch
        {
            DesktopNotificationKind.Success => new Color(0.14f, 0.60f, 0.38f, 1f),
            DesktopNotificationKind.Error => new Color(0.82f, 0.24f, 0.24f, 1f),
            DesktopNotificationKind.Chat => new Color(0.20f, 0.56f, 0.92f, 1f),
            _ => new Color(0.18f, 0.50f, 0.82f, 1f)
        };
    }
}
