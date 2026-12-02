using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace WWFrame.Managers.UIManager
{
    [RequireComponent(typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler), typeof(UnityEngine.UI.GraphicRaycaster))]
    public sealed class UIRoot : MonoBehaviour
    {
        [SerializeField] private RectTransform _pageLayer;
        [SerializeField] private RectTransform _belowOverlayLayer;
        [SerializeField] private RectTransform _aboveOverlayHudLayer;
        [FormerlySerializedAs("_desktopPetLayer")]
        [SerializeField] private RectTransform _aboveOverlayFloatingLayer;
        [SerializeField] private RectTransform _aboveOverlayWindowLayer;
        [SerializeField] private RectTransform _aboveOverlayDrawerLayer;
        [SerializeField] private RectTransform _modalLayer;
        [SerializeField] private RectTransform _popupLayer;
        [SerializeField] private RectTransform _tooltipLayer;
        [SerializeField] private UnityEngine.UI.Button _modalBackdropButton;

        internal RectTransform PageLayer => _pageLayer;
        internal RectTransform BelowOverlayLayer => _belowOverlayLayer;
        internal RectTransform AboveOverlayHudLayer => _aboveOverlayHudLayer;
        internal RectTransform AboveOverlayFloatingLayer
        {
            get
            {
                if (_aboveOverlayFloatingLayer == null)
                {
                    _aboveOverlayFloatingLayer = CreateLayer("[Floating]", _aboveOverlayWindowLayer.parent);
                    _aboveOverlayFloatingLayer.SetSiblingIndex(_aboveOverlayWindowLayer.GetSiblingIndex());
                }

                return _aboveOverlayFloatingLayer;
            }
        }
        internal RectTransform AboveOverlayWindowLayer => _aboveOverlayWindowLayer;
        internal RectTransform AboveOverlayDrawerLayer => _aboveOverlayDrawerLayer;
        public Transform AboveOverlayLayer => _aboveOverlayWindowLayer.parent;
        internal RectTransform ModalLayer => _modalLayer;
        internal RectTransform PopupLayer => _popupLayer;
        internal RectTransform TooltipLayer => _tooltipLayer;
        internal UnityEngine.UI.Button ModalBackdropButton => _modalBackdropButton;

        internal GameObject CreatePopupBackdrop()
        {
            var rect = CreateLayer("[PopupBackdrop]", _popupLayer);
            rect.SetAsFirstSibling();
            var image = rect.gameObject.AddComponent<UnityEngine.UI.Image>();
            image.color = Color.clear;
            image.canvasRenderer.cullTransparentMesh = false;
            image.raycastTarget = true;
            rect.gameObject.SetActive(false);
            return rect.gameObject;
        }

        internal static UIRoot Create(UIManagerSettings settings)
        {
            var prefab = settings != null ? settings.RootPrefab : null;
            if (prefab == null)
                return settings != null
                    ? CreateDefault(settings.ReferenceResolution, settings.RenderMode)
                    : CreateDefault();

            if (prefab._pageLayer == null || prefab._belowOverlayLayer == null ||
                prefab._aboveOverlayHudLayer == null || prefab._aboveOverlayWindowLayer == null ||
                prefab._modalLayer == null || prefab._popupLayer == null ||
                prefab._tooltipLayer == null || prefab._modalBackdropButton == null)
                throw new InvalidOperationException($"[UIManager] 根 Prefab '{prefab.name}' 缺少层级或模态遮罩引用。");

            var root = Instantiate(prefab);
            if (root._aboveOverlayDrawerLayer == null)
            {
                var windowLayer = root._aboveOverlayWindowLayer;
                root._aboveOverlayDrawerLayer = CreateLayer("[Drawer]", windowLayer.parent);
                root._aboveOverlayDrawerLayer.SetSiblingIndex(windowLayer.GetSiblingIndex() + 1);
            }

            SetSceneCamera(root.GetComponent<Canvas>());
            return root;
        }

        internal static UIRoot CreateDefault(
            Vector2 referenceResolution = default,
            RenderMode renderMode = RenderMode.ScreenSpaceOverlay)
        {
            var root = new GameObject("[UIManager]", typeof(RectTransform), typeof(Canvas),
                typeof(UnityEngine.UI.CanvasScaler), typeof(UnityEngine.UI.GraphicRaycaster), typeof(UIRoot))
                .GetComponent<UIRoot>();
            var canvas = root.GetComponent<Canvas>();
            if (renderMode == RenderMode.ScreenSpaceCamera)
                canvas.worldCamera = Camera.main;
            canvas.renderMode = renderMode;
            var scaler = root.GetComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.screenMatchMode = UnityEngine.UI.CanvasScaler.ScreenMatchMode.Expand;
            scaler.referenceResolution = (referenceResolution.x > 0f && referenceResolution.y > 0f)
                ? referenceResolution
                : new Vector2(1920f, 1080f);

            // 创建顺序就是渲染顺序，从底层到顶层。
            root._pageLayer = CreateLayer("[Page]", root.transform);
            root._belowOverlayLayer = CreateLayer("[BelowOverlay]", root.transform);
            var aboveOverlay = CreateLayer("[AboveOverlay]", root.transform);
            root._aboveOverlayHudLayer = CreateLayer("[HUD]", aboveOverlay);
            root._aboveOverlayWindowLayer = CreateLayer("[Window]", aboveOverlay);
            root._aboveOverlayDrawerLayer = CreateLayer("[Drawer]", aboveOverlay);
            root._modalLayer = CreateLayer("[Modal]", root.transform);
            root._popupLayer = CreateLayer("[Popup]", root.transform);
            root._tooltipLayer = CreateLayer("[Tooltip]", root.transform);

            var backdrop = new GameObject("[ModalBackdrop]", typeof(RectTransform),
                typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
            var backdropRect = (RectTransform)backdrop.transform;
            backdropRect.SetParent(root._modalLayer, false);
            backdropRect.anchorMin = Vector2.zero;
            backdropRect.anchorMax = Vector2.one;
            backdropRect.offsetMin = Vector2.zero;
            backdropRect.offsetMax = Vector2.zero;
            var image = backdrop.GetComponent<UnityEngine.UI.Image>();
            image.color = new Color(0f, 0f, 0f, 0.35f);
            image.raycastTarget = true;
            root._modalBackdropButton = backdrop.GetComponent<UnityEngine.UI.Button>();
            backdrop.SetActive(false);

            return root;
        }

        private static void SetSceneCamera(Canvas canvas)
        {
            if (canvas.renderMode == RenderMode.ScreenSpaceCamera && canvas.worldCamera == null)
                canvas.worldCamera = Camera.main;
        }

        private static RectTransform CreateLayer(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;

            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            return rt;
        }
    }
}
