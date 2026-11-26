using System.Threading;
using Cysharp.Threading.Tasks;

namespace DesktopGame
{
    public interface ISceneNavigator
    {
        bool IsLoading { get; }
        UniTask LoadMainMenuAsync(CancellationToken cancellationToken = default);
        UniTask LoadDesktopAsync(CancellationToken cancellationToken = default);
        UniTask LoadCombatGameAsync(CancellationToken cancellationToken = default);
    }
}
