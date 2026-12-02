using MessagePipe;
using VContainer;

namespace WWEvent
{
    public static class WWEventContainerExtensions
    {
        /// <summary>
        /// Registers MessagePipe, WWEvent's EventBus + GameSignalEvent broker, and StateBlackboard
        /// using Singleton broker lifetime so root and child scene scopes share one event bus.
        /// </summary>
        public static MessagePipeOptions RegisterWWEvent(this IContainerBuilder builder, EventCatalog catalog = null)
        {
            var options = builder.RegisterMessagePipe(o =>
            {
                o.InstanceLifetime = InstanceLifetime.Singleton;
                o.RequestHandlerLifetime = InstanceLifetime.Singleton;
            });

            builder.RegisterMessageBroker<GameSignalEvent>(options);
            if (catalog != null)
                builder.RegisterInstance(catalog);

            builder.Register<EventBus>(Lifetime.Singleton).As<IEventBus>().AsSelf();
            builder.Register<StateBlackboard>(Lifetime.Singleton)
                .As<IStateBlackboard>()
                .As<IMutableStateBlackboard>()
                .AsSelf();

            return options;
        }
    }
}
