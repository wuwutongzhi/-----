using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace WWFrame.Managers.UIManager
{
    [RequireComponent(typeof(CanvasGroup))]
    public abstract class UIView : MonoBehaviour
    {
        private static readonly NoopTransition Noop = new();

        private RectTransform _rectTransform;
        public RectTransform RectTransform => _rectTransform ??= (RectTransform)transform;

        private CanvasGroup _canvasGroup;
        private CanvasGroup CanvasGroup => _canvasGroup ??= GetComponent<CanvasGroup>();

        public bool InputEnabled
        {
            get => !_blocksRaycastsBeforeDisable.HasValue && CanvasGroup.interactable;
            set
            {
                if (!value)
                {
                    _blocksRaycastsBeforeDisable ??= CanvasGroup.blocksRaycasts;
                    CanvasGroup.blocksRaycasts = false;
                }
                else if (_blocksRaycastsBeforeDisable.HasValue)
                {
                    CanvasGroup.blocksRaycasts = _blocksRaycastsBeforeDisable.Value;
                    _blocksRaycastsBeforeDisable = null;
                }
            }
        }

        private bool? _blocksRaycastsBeforeDisable;

        // 解析优先级：per-show 覆写 (Transition) > 附加的过渡动画组件 > Noop
        public IUITransition Transition { get; set; }

        private IUITransition _componentTransition;
        private bool _resolvedComponent;

        private IUITransition ResolveComponent()
        {
            if (!_resolvedComponent)
            {
                _componentTransition = GetComponent<IUITransition>();
                _resolvedComponent = true;
            }
            return _componentTransition;
        }

        private IUITransition Resolve() => Transition ?? ResolveComponent() ?? Noop;

        // View 自身的初始化（每个物理实例仅 1 次）/ 销毁钩子。与 Presenter 是否存在无关。
        public virtual void OnInitializeView() { }
        protected virtual void OnDestroyView() { }

        public UniTask ShowAsync(CancellationToken ct) => Resolve().ShowAsync(RectTransform, ct);
        public UniTask HideAsync(CancellationToken ct) => Resolve().HideAsync(RectTransform, ct);

        internal void DestroyFromPool() => OnDestroyView();
    }
}
