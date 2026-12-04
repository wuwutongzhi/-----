using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static DesktopGame.QQChatUiFactory;

namespace DesktopGame
{
    internal sealed class QQChatImageLightbox
    {
        private readonly QQChatUiFactory _ui;
        private readonly RectTransform _overlayHost;
        private readonly Sprite _downloadIconSprite;
        private readonly Sprite _closeIconSprite;

        private GameObject _lightboxBackdrop;
        private GameObject _toastGo;
        private TMP_Text _toastText;
        private float _toastTimer;
        private int _bindingVersion;
        private Action<Sprite, string, Action<string>> _downloadImageHandler;
        private Action _openDownloadsFolderHandler;

        internal QQChatImageLightbox(QQChatUiFactory ui, RectTransform overlayHost, Sprite downloadIconSprite, Sprite closeIconSprite)
        {
            _ui = ui;
            _overlayHost = overlayHost;
            _downloadIconSprite = downloadIconSprite;
            _closeIconSprite = closeIconSprite;
        }

        internal void SetDownloadHandlers(Action<Sprite, string, Action<string>> onDownloadImage, Action onOpenDownloadsFolder)
        {
            _downloadImageHandler = onDownloadImage;
            _openDownloadsFolderHandler = onOpenDownloadsFolder;
        }

        internal void Tick(float unscaledDeltaTime)
        {
            if (_toastTimer <= 0f)
                return;

            _toastTimer -= unscaledDeltaTime;
            if (_toastTimer <= 0f)
                ClearToast();
        }

        internal void Clear()
        {
            // A pending download can finish after this window has been returned to the pool.
            _bindingVersion++;
            DismissLightbox();
            ClearToast();
        }

        internal void Show(Sprite sprite, string nameHint)
        {
            DismissLightbox();
            if (sprite == null || _overlayHost == null) return;

            _lightboxBackdrop = new GameObject("ImageLightbox", typeof(RectTransform), typeof(Image));
            _lightboxBackdrop.transform.SetParent(_overlayHost, false);
            _lightboxBackdrop.transform.SetAsLastSibling();
            Stretch(_lightboxBackdrop.GetComponent<RectTransform>());
            var bg = _lightboxBackdrop.GetComponent<Image>();
            bg.color = new Color(0f, 0f, 0f, 0.64f);
            bg.raycastTarget = true;
            _lightboxBackdrop.AddComponent<QQChatAppView.BackdropDismissTrigger>().Init(DismissLightbox);

            var frameGo = new GameObject("LightboxFrame", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(_lightboxBackdrop.transform, false);
            SetAnchors(frameGo.GetComponent<RectTransform>(), new Vector2(0.08f, 0.08f), new Vector2(0.92f, 0.92f), Vector2.zero, Vector2.zero);
            ApplySliced(frameGo.GetComponent<Image>(), _ui.RoundedSprite, PopupBackground, 6f);
            _ui.AttachSoftShadow(frameGo.transform, 24f, 0.55f);

            var imgGo = new GameObject("LargeImage", typeof(RectTransform), typeof(Image));
            imgGo.transform.SetParent(frameGo.transform, false);
            SetAnchors(imgGo.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(24f, 68f), new Vector2(-24f, -46f));
            var bigImg = imgGo.GetComponent<Image>();
            bigImg.sprite = sprite;
            bigImg.preserveAspect = true;
            bigImg.raycastTarget = false;

            var closeGo = new GameObject("CloseLightbox", typeof(RectTransform), typeof(Image), typeof(Button));
            closeGo.transform.SetParent(frameGo.transform, false);
            var cRt = closeGo.GetComponent<RectTransform>();
            cRt.anchorMin = Vector2.one;
            cRt.anchorMax = Vector2.one;
            cRt.pivot = Vector2.one;
            cRt.anchoredPosition = new Vector2(-12f, -12f);
            cRt.sizeDelta = new Vector2(32f, 32f);
            ApplySliced(closeGo.GetComponent<Image>(), _ui.RoundedSprite, ControlBackground, 10f);
            var cBtn = closeGo.GetComponent<Button>();
            ConfigureHoverTint(cBtn);
            cBtn.onClick.AddListener(DismissLightbox);
            if (_closeIconSprite != null)
            {
                var ic = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                ic.transform.SetParent(closeGo.transform, false);
                ic.GetComponent<RectTransform>().sizeDelta = new Vector2(14f, 14f);
                var icImg = ic.GetComponent<Image>();
                icImg.sprite = _closeIconSprite;
                icImg.preserveAspect = true;
                icImg.color = MainText;
                icImg.raycastTarget = false;
            }

            var barGo = new GameObject("ActionBar", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            barGo.transform.SetParent(frameGo.transform, false);
            var bRt = barGo.GetComponent<RectTransform>();
            bRt.anchorMin = new Vector2(0f, 0f);
            bRt.anchorMax = new Vector2(1f, 0f);
            bRt.pivot = new Vector2(0.5f, 0f);
            bRt.anchoredPosition = new Vector2(0f, 16f);
            bRt.sizeDelta = new Vector2(0f, 36f);
            var bHlg = barGo.GetComponent<HorizontalLayoutGroup>();
            bHlg.childAlignment = TextAnchor.MiddleCenter;
            bHlg.spacing = 12f;
            bHlg.childControlWidth = false;
            bHlg.childControlHeight = false;

            var downloadBackdrop = _lightboxBackdrop;
            GameObject openFolderBtnGo = null;

            CreateActionButton(barGo.transform, "DownloadBtn", "下载到「下载」", _downloadIconSprite, ChatAccent, 156f, () =>
            {
                DownloadImage(sprite, nameHint, savedFileName =>
                {
                    if (_lightboxBackdrop == downloadBackdrop && openFolderBtnGo != null && !string.IsNullOrEmpty(savedFileName))
                        openFolderBtnGo.SetActive(true);
                });
            });

            openFolderBtnGo = CreateActionButton(barGo.transform, "OpenFolderBtn", "打开下载目录", null, ControlBackground, 126f, () =>
            {
                DismissLightbox();
                _openDownloadsFolderHandler?.Invoke();
            });
            openFolderBtnGo.SetActive(false);
        }

        internal void DownloadImage(Sprite sprite, string nameHint, Action<string> onCompleted = null)
        {
            if (sprite == null)
            {
                onCompleted?.Invoke(null);
                return;
            }

            if (_downloadImageHandler != null)
            {
                int bindingVersion = _bindingVersion;
                _downloadImageHandler.Invoke(sprite, nameHint, savedFileName =>
                {
                    if (bindingVersion != _bindingVersion)
                        return;

                    if (!string.IsNullOrEmpty(savedFileName))
                        ShowToast($"已下载到「我的电脑 / 下载」：{savedFileName}");
                    else
                        ShowToast("下载失败：无法写入虚拟文件系统");
                    onCompleted?.Invoke(savedFileName);
                });
                return;
            }

            ShowToast("未连接到桌面「我的电脑」文件系统");
            onCompleted?.Invoke(null);
        }

        private GameObject CreateActionButton(Transform parent, string name, string text, Sprite icon, Color bgColor, float width, Action onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(HorizontalLayoutGroup));
            go.transform.SetParent(parent, false);
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(width, 36f);
            ApplySliced(go.GetComponent<Image>(), _ui.RoundedSprite, bgColor, 10f);
            var btn = go.GetComponent<Button>();
            ConfigureHoverTint(btn);
            btn.onClick.AddListener(() => onClick?.Invoke());
            var foreground = bgColor == ChatAccent ? AeroTheme.TextOnAccent : MainText;

            var hlg = go.GetComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.spacing = 6f;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;

            if (icon != null)
            {
                var ic = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                ic.transform.SetParent(go.transform, false);
                ic.GetComponent<RectTransform>().sizeDelta = new Vector2(16f, 16f);
                var icImg = ic.GetComponent<Image>();
                icImg.sprite = icon;
                icImg.preserveAspect = true;
                icImg.color = foreground;
                icImg.raycastTarget = false;
            }

            var lbl = _ui.CreateTmp("Label", go.transform, text, 14f, foreground, FontStyles.Bold, TextAlignmentOptions.Center);
            lbl.rectTransform.sizeDelta = new Vector2(width - (icon != null ? 36f : 16f), 24f);
            return go;
        }

        private void DismissLightbox()
        {
            _ui.DestroyGenerated(_lightboxBackdrop);
            _lightboxBackdrop = null;
        }

        private void ClearToast()
        {
            _ui.DestroyGenerated(_toastGo);
            _toastGo = null;
            _toastText = null;
            _toastTimer = 0f;
        }

        internal void ShowToast(string message)
        {
            var hostRect = _overlayHost;
            if (hostRect == null) return;

            if (_toastGo == null)
            {
                _toastGo = new GameObject("ChatToast", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
                _toastGo.transform.SetParent(hostRect, false);
                var rt = _toastGo.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0.14f);
                rt.anchorMax = new Vector2(0.5f, 0.14f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.zero;

                var bg = _toastGo.GetComponent<Image>();
                ApplySliced(bg, _ui.RoundedSprite, PopupBackground, 10f);
                bg.raycastTarget = false;
                _ui.AttachSoftShadow(_toastGo.transform, 14f, 0.4f);

                var hlg = _toastGo.GetComponent<HorizontalLayoutGroup>();
                hlg.padding = new RectOffset(16, 16, 8, 8);
                hlg.childControlWidth = true;
                hlg.childControlHeight = true;
                var csf = _toastGo.GetComponent<ContentSizeFitter>();
                csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
                csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

                _toastText = _ui.CreateTmp("ToastText", _toastGo.transform, message, 13.5f, MainText, FontStyles.Bold, TextAlignmentOptions.Center);
            }

            _toastText.text = message;
            _toastGo.transform.SetAsLastSibling();
            _toastGo.SetActive(true);
            _toastTimer = 2.0f;
        }
    }
}
