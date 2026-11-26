using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using VContainer;

namespace DesktopGame
{
    public sealed class SceneNavigator : ISceneNavigator
    {
        private readonly ISceneTransitionService _transition;

        public bool IsLoading { get; private set; }

        [Inject]
        public SceneNavigator(ISceneTransitionService transition = null)
        {
            _transition = transition;
        }

        public UniTask LoadMainMenuAsync(CancellationToken cancellationToken = default)
            => LoadSceneAsync(SceneNames.MainMenu, cancellationToken);

        public UniTask LoadDesktopAsync(CancellationToken cancellationToken = default)
            => LoadSceneAsync(SceneNames.Desktop, cancellationToken);

        public UniTask LoadCombatGameAsync(CancellationToken cancellationToken = default)
            => LoadSceneAsync(SceneNames.CombatGame, cancellationToken);

        private async UniTask LoadSceneAsync(string sceneName, CancellationToken cancellationToken)
        {
            if (IsLoading)
                return;

            IsLoading = true;
            try
            {
                if (_transition == null)
                {
                    await SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single)
                        .ToUniTask(cancellationToken: cancellationToken);
                    return;
                }

                var profile = SceneTransitionProfile.ForScene(sceneName);
                await _transition.FadeInAsync(profile, cancellationToken);

                var op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
                op.allowSceneActivation = false;

                float elapsed = 0f;
                float minHold = Mathf.Max(0.25f, profile.MinimumHoldSeconds);
                while (!op.isDone)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    elapsed += Time.unscaledDeltaTime;

                    float loadProgress = Mathf.Clamp01(op.progress / 0.9f);
                    float timeProgress = Mathf.Clamp01(elapsed / minHold);
                    float shown = Mathf.Min(loadProgress, timeProgress) * 0.96f;
                    _transition.SetProgress(shown);

                    if (op.progress >= 0.9f && elapsed >= minHold)
                    {
                        _transition.SetProgress(1f);
                        op.allowSceneActivation = true;
                    }

                    await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken);
                }

                // Wait 2 frames so the new scene's LifetimeScope, Camera, and UIManager finish first-frame layout
                await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken);
                await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken);

                await _transition.FadeOutAsync(cancellationToken);
            }
            finally
            {
                IsLoading = false;
            }
        }
    }
}
