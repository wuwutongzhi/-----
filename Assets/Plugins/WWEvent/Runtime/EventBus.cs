using System;
using System.Collections.Generic;
using MessagePipe;
using UnityEngine;
using VContainer;

namespace WWEvent
{
    /// <summary>
    /// Cross-plugin event bus backed by MessagePipe (when VContainer brokers are registered)
    /// with transparent local fallback, lightweight EventReactionRule chaining, and live EventMonitor tracing.
    /// </summary>
    public sealed class EventBus : IEventBus
    {
        public const int MaxHopDepth = 4;

        private sealed class Subscription : IDisposable
        {
            private Action _onDispose;

            public Subscription(Action onDispose) => _onDispose = onDispose;

            public void Dispose()
            {
                var action = _onDispose;
                _onDispose = null;
                action?.Invoke();
            }
        }

        private sealed class LocalBroker<T> : IDisposable
        {
            private readonly List<Action<T>> _handlers = new List<Action<T>>();
            private readonly object _sync = new object();

            public IDisposable Subscribe(Action<T> handler)
            {
                lock (_sync)
                {
                    _handlers.Add(handler);
                }

                return new Subscription(() =>
                {
                    lock (_sync)
                    {
                        _handlers.Remove(handler);
                    }
                });
            }

            public void Publish(T message)
            {
                Action<T>[] snapshot;
                lock (_sync)
                {
                    if (_handlers.Count == 0)
                        return;
                    snapshot = _handlers.ToArray();
                }

                for (int i = 0; i < snapshot.Length; i++)
                {
                    try
                    {
                        snapshot[i]?.Invoke(message);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogException(ex);
                    }
                }
            }

            public void Dispose()
            {
                lock (_sync)
                {
                    _handlers.Clear();
                }
            }
        }

        private readonly IObjectResolver _resolver;
        private readonly EventCatalog _catalog;
        private readonly Dictionary<Type, object> _localBrokers = new Dictionary<Type, object>();
        private readonly List<EventReactionRule> _ruleBuffer = new List<EventReactionRule>();
        private readonly object _sync = new object();
        private bool _disposed;

        public EventCatalog Catalog => _catalog;

        [Inject]
        public EventBus(IObjectResolver resolver = null, EventCatalog catalog = null)
        {
            _resolver = resolver;
            _catalog = catalog;
            EventMonitor.RegisterLiveBus(this);
        }

        public void Publish<T>(in T message)
        {
            if (_disposed)
                return;

            if (message is GameSignalEvent signal)
            {
                EventMonitor.Record(
                    signal.SequenceId,
                    nameof(GameSignalEvent),
                    signal.Key,
                    signal.Source,
                    signal.Payload,
                    isSignal: true,
                    signal.HopDepth);
            }
            else
            {
                long seq = EventMonitor.NextSequenceId();
                EventMonitor.Record(
                    seq,
                    typeof(T).Name,
                    typeof(T).Name,
                    "Publish",
                    message?.ToString() ?? string.Empty,
                    isSignal: false,
                    0);
            }

            PublishInternal(message);
        }

        public IDisposable Subscribe<T>(Action<T> handler)
        {
            if (_disposed || handler == null)
                return new Subscription(null);

            if (TryResolveSubscriber<T>(out var subscriber))
                return subscriber.Subscribe(handler);

            return GetOrCreateLocalBroker<T>().Subscribe(handler);
        }

        public void EmitSignal(string key, string source = null, string payload = null)
        {
            EmitSignalInternal(key, source, payload, hopDepth: 0);
        }

        public IDisposable SubscribeSignal(string key, Action<GameSignalEvent> handler)
        {
            if (string.IsNullOrWhiteSpace(key) || handler == null)
                return new Subscription(null);

            string target = key.Trim();
            return Subscribe<GameSignalEvent>(evt =>
            {
                if (string.Equals(evt.Key, target, StringComparison.OrdinalIgnoreCase))
                    handler(evt);
            });
        }

        public IDisposable SubscribeAllSignals(Action<GameSignalEvent> handler)
        {
            return Subscribe(handler);
        }

        private void EmitSignalInternal(string key, string source, string payload, int hopDepth)
        {
            if (_disposed || string.IsNullOrWhiteSpace(key))
                return;

            string trimmedKey = key.Trim();
            if (hopDepth > MaxHopDepth)
            {
                Debug.LogWarning($"[WWEvent] Reaction rule chain exceeded MaxHopDepth ({MaxHopDepth}) at signal '{trimmedKey}'; stopping propagation to prevent cycles.");
                return;
            }

            long seq = EventMonitor.NextSequenceId();
            var signal = new GameSignalEvent(
                trimmedKey,
                source ?? string.Empty,
                payload ?? string.Empty,
                Time.realtimeSinceStartup,
                seq,
                hopDepth);

            EventMonitor.Record(
                seq,
                nameof(GameSignalEvent),
                signal.Key,
                signal.Source,
                signal.Payload,
                isSignal: true,
                hopDepth);

            PublishInternal(signal);

            if (_catalog == null)
                return;

            // Copy matching rules before recursing so nested hops don't clobber the buffer.
            List<EventReactionRule> rulesToRun = null;
            lock (_ruleBuffer)
            {
                _catalog.GetMatchingReactionRules(trimmedKey, _ruleBuffer);
                if (_ruleBuffer.Count > 0)
                    rulesToRun = new List<EventReactionRule>(_ruleBuffer);
            }

            if (rulesToRun == null)
                return;

            for (int i = 0; i < rulesToRun.Count; i++)
            {
                var rule = rulesToRun[i];
                string nextPayload = !string.IsNullOrEmpty(rule.OverridePayload)
                    ? rule.OverridePayload
                    : (rule.ForwardPayload ? payload : string.Empty);
                EmitSignalInternal(rule.EmitSignalKey, $"Rule:{rule.WhenSignalKey}", nextPayload, hopDepth + 1);
            }
        }

        private void PublishInternal<T>(in T message)
        {
            if (TryResolvePublisher<T>(out var publisher))
            {
                publisher.Publish(message);
                return;
            }

            GetOrCreateLocalBroker<T>().Publish(message);
        }

        private bool TryResolvePublisher<T>(out IPublisher<T> publisher)
        {
            publisher = null;
            if (_resolver == null)
                return false;

            try
            {
                if (_resolver.TryResolve(typeof(IPublisher<T>), out var obj) && obj is IPublisher<T> typed)
                {
                    publisher = typed;
                    return true;
                }
            }
            catch
            {
                // Container may already be disposed during scene teardown; fall back gracefully.
            }

            return false;
        }

        private bool TryResolveSubscriber<T>(out ISubscriber<T> subscriber)
        {
            subscriber = null;
            if (_resolver == null)
                return false;

            try
            {
                if (_resolver.TryResolve(typeof(ISubscriber<T>), out var obj) && obj is ISubscriber<T> typed)
                {
                    subscriber = typed;
                    return true;
                }
            }
            catch
            {
                // Container may already be disposed during scene teardown; fall back gracefully.
            }

            return false;
        }

        private LocalBroker<T> GetOrCreateLocalBroker<T>()
        {
            lock (_sync)
            {
                if (_localBrokers.TryGetValue(typeof(T), out var existing))
                    return (LocalBroker<T>)existing;

                var created = new LocalBroker<T>();
                _localBrokers[typeof(T)] = created;
                return created;
            }
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            EventMonitor.UnregisterLiveBus(this);
            lock (_sync)
            {
                foreach (var broker in _localBrokers.Values)
                {
                    if (broker is IDisposable disposable)
                        disposable.Dispose();
                }
                _localBrokers.Clear();
            }
        }
    }

    /// <summary>
    /// Optional MessagePipe filter that taps direct IPublisher&lt;T&gt; dispatches into EventMonitor.
    /// </summary>
    public sealed class WWEventMonitorFilter<T> : MessageHandlerFilter<T>
    {
        public override void Handle(T message, Action<T> next)
        {
            if (message is GameSignalEvent signal)
            {
                EventMonitor.Record(
                    signal.SequenceId,
                    nameof(GameSignalEvent),
                    signal.Key,
                    signal.Source,
                    signal.Payload,
                    isSignal: true,
                    signal.HopDepth);
            }
            else
            {
                EventMonitor.Record(
                    EventMonitor.NextSequenceId(),
                    typeof(T).Name,
                    typeof(T).Name,
                    "MessagePipe",
                    message?.ToString() ?? string.Empty,
                    isSignal: false,
                    0);
            }

            next(message);
        }
    }
}
