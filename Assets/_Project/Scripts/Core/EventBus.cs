using System;
using System.Collections.Generic;
using UnityEngine;

namespace AIArena.Core
{
    /// <summary>
    /// Zero-GC-on-Publish Observer Pattern EventBus.
    /// Caches an immutable Delegate[] snapshot per event type, rebuilding only on Subscribe/Unsubscribe
    /// so hot-path publishes allocate 0 bytes while remaining safe against mutation during dispatch.
    /// </summary>
    public sealed class EventBus
    {
        private sealed class EventChannel
        {
            public readonly List<Delegate> Handlers = new(8);
            public Delegate[] Snapshot = Array.Empty<Delegate>();
            public bool IsDirty;

            public Delegate[] GetSnapshot()
            {
                if (IsDirty)
                {
                    Snapshot = Handlers.Count > 0 ? Handlers.ToArray() : Array.Empty<Delegate>();
                    IsDirty = false;
                }
                return Snapshot;
            }
        }

        private static EventBus _instance;
        [ThreadStatic] private static EventBus _scopedInstance;

        public static EventBus Instance => _scopedInstance ?? (_instance ??= new EventBus());

        public readonly struct IsolatedScope : IDisposable
        {
            private readonly EventBus _previous;
            private readonly EventBus _local;

            internal IsolatedScope(EventBus previous, EventBus local)
            {
                _previous = previous;
                _local = local;
            }

            public EventBus Bus => _local;

            public void Dispose()
            {
                _local?.ClearAll();
                _scopedInstance = _previous;
            }
        }

        /// <summary>
        /// Isolates all EventBus.Instance traffic on the current thread to a fresh local EventBus
        /// so headless simulations, tests, and self-play batches can never leak static listeners or state.
        /// </summary>
        public static IsolatedScope BeginIsolatedScope(out EventBus localBus)
        {
            EventBus prev = _scopedInstance;
            localBus = new EventBus();
            _scopedInstance = localBus;
            return new IsolatedScope(prev, localBus);
        }

        private readonly Dictionary<Type, EventChannel> _channels = new(32);

        public void Subscribe<TEvent>(Action<TEvent> handler) where TEvent : struct
        {
            if (handler == null) return;
            var type = typeof(TEvent);
            if (!_channels.TryGetValue(type, out var channel))
            {
                channel = new EventChannel();
                _channels[type] = channel;
            }

            if (!channel.Handlers.Contains(handler))
            {
                channel.Handlers.Add(handler);
                channel.IsDirty = true;
            }
        }

        public void Unsubscribe<TEvent>(Action<TEvent> handler) where TEvent : struct
        {
            if (handler == null) return;
            if (_channels.TryGetValue(typeof(TEvent), out var channel) && channel.Handlers.Remove(handler))
            {
                channel.IsDirty = true;
            }
        }

        public void Publish<TEvent>(TEvent evt) where TEvent : struct
        {
            if (!_channels.TryGetValue(typeof(TEvent), out var channel))
            {
                return;
            }

            Delegate[] snapshot = channel.GetSnapshot();
            for (int i = 0; i < snapshot.Length; i++)
            {
                try
                {
                    ((Action<TEvent>)snapshot[i])?.Invoke(evt);
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[EventBus] Error handling {typeof(TEvent).Name}: {ex}");
                }
            }
        }

        public void ClearAll()
        {
            _channels.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _instance = null;
            _scopedInstance = null;
        }
    }
}
