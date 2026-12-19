// Time-gated command queue. Pure logic with an injectable clock so it is unit-testable.
using System;
using System.Collections.Generic;

namespace LightOrbs.Home.Core
{
    /// <summary>
    /// FIFO queue that releases at most one item every <see cref="MinIntervalMs"/>.
    /// Items enqueued with the same coalesce key replace the pending one (latest wins) while keeping
    /// its place in line, so a fast dimmer twist sends only the newest level per switch.
    /// Thread-safe: bridges enqueue from the Unity main thread and drain on a worker thread.
    /// </summary>
    public sealed class CommandThrottle<T>
    {
        sealed class Entry { public string Key; public T Item; }

        readonly LinkedList<Entry> _queue = new LinkedList<Entry>();
        readonly Dictionary<string, LinkedListNode<Entry>> _byKey = new Dictionary<string, LinkedListNode<Entry>>();
        readonly Func<long> _clockMs;
        readonly object _lock = new object();
        long _lastSentMs = long.MinValue;

        public int MinIntervalMs { get; }

        public CommandThrottle(int minIntervalMs, Func<long> clockMs)
        {
            if (minIntervalMs < 0) throw new ArgumentOutOfRangeException(nameof(minIntervalMs));
            MinIntervalMs = minIntervalMs;
            _clockMs = clockMs ?? throw new ArgumentNullException(nameof(clockMs));
        }

        public int Count { get { lock (_lock) return _queue.Count; } }

        public void Enqueue(T item, string coalesceKey = null)
        {
            lock (_lock)
            {
                if (coalesceKey != null && _byKey.TryGetValue(coalesceKey, out var node))
                {
                    node.Value.Item = item;
                    return;
                }
                var n = _queue.AddLast(new Entry { Key = coalesceKey, Item = item });
                if (coalesceKey != null) _byKey[coalesceKey] = n;
            }
        }

        /// <summary>Milliseconds until the next item may be sent (0 if ready now, -1 if queue empty).</summary>
        public long MsUntilReady()
        {
            lock (_lock)
            {
                if (_queue.Count == 0) return -1;
                if (_lastSentMs == long.MinValue) return 0;
                long wait = _lastSentMs + MinIntervalMs - _clockMs();
                return wait > 0 ? wait : 0;
            }
        }

        /// <summary>Dequeues the next item if the interval has elapsed. Marks the send time.</summary>
        public bool TryDequeue(out T item)
        {
            lock (_lock)
            {
                item = default;
                if (_queue.Count == 0) return false;
                long now = _clockMs();
                if (_lastSentMs != long.MinValue && now - _lastSentMs < MinIntervalMs) return false;
                var first = _queue.First;
                _queue.RemoveFirst();
                if (first.Value.Key != null) _byKey.Remove(first.Value.Key);
                item = first.Value.Item;
                _lastSentMs = now;
                return true;
            }
        }

        public void Clear()
        {
            lock (_lock) { _queue.Clear(); _byKey.Clear(); }
        }
    }
}
