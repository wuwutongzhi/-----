using System;

namespace WWEvent
{
    public interface IEventBus : IDisposable
    {
        EventCatalog Catalog { get; }
        void Publish<T>(in T message);
        IDisposable Subscribe<T>(Action<T> handler);
        void EmitSignal(string key, string source = null, string payload = null);
        IDisposable SubscribeSignal(string key, Action<GameSignalEvent> handler);
        IDisposable SubscribeAllSignals(Action<GameSignalEvent> handler);
    }
}
