using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace WWFrame.Managers.UIManager
{
    public abstract class UITransitionBehaviour : MonoBehaviour, IUITransition
    {
        [SerializeField] protected float _duration = 0.2f;
        [SerializeField] protected AnimationCurve _ease = AnimationCurve.EaseInOut(0, 0, 1, 1);
        [SerializeField] protected bool _unscaledTime = true;

        public abstract UniTask ShowAsync(RectTransform target, CancellationToken ct);
        public abstract UniTask HideAsync(RectTransform target, CancellationToken ct);

        // 无需 Tween 库，在每帧执行插值
        protected async UniTask Animate(Action<float> apply, CancellationToken ct)
        {
            if (_duration <= 0f)
            {
                apply(1f);
                return;
            }

            var elapsed = 0f;
            apply(0f);

            while (elapsed < _duration)
            {
                if (ct.IsCancellationRequested)
                {
                    apply(1f);
                    return;
                }

                // 不将 ct 传给 Yield：这样在取消时不抛出异常，而是在循环顶部的检查中
                // 调用 apply(1f) 并正常退出，确保在取消路径上也始终“收尾到最终状态”。
                await UniTask.Yield(PlayerLoopTiming.Update);
                elapsed += _unscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
                var t = Mathf.Clamp01(elapsed / _duration);
                apply(_ease.Evaluate(t));
            }

            apply(1f);
        }
    }
}
