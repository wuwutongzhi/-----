using UnityEngine;
using VContainer;
using VContainer.Unity;
using WWFrame.Services.ResourceService;

namespace MiniGames.Desktop
{
    public sealed class MiniGameDesktopScope : LifetimeScope
    {
        [SerializeField] private MiniGameShortcut[] _shortcuts;

        protected override void Configure(IContainerBuilder builder)
        {
            builder.Register<IResourceService, AddressablesResourceService>(Lifetime.Scoped);
            builder.RegisterBuildCallback(resolver =>
            {
                foreach (var shortcut in _shortcuts)
                    resolver.Inject(shortcut);
            });
        }
    }
}
