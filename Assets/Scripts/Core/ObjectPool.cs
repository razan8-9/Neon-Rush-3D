using System;
using System.Collections.Generic;

namespace NeonRush.Core
{
    /// <summary>
    /// Generic object pool — the headline performance pattern of this project.
    ///
    /// An endless runner spawns and despawns obstacles/coins constantly.
    /// Instantiating and destroying GameObjects every few metres causes GC
    /// spikes and frame hitches on mobile. Instead, a fixed set of instances
    /// is created up front (or lazily up to a cap) and recycled: Acquire
    /// hands out an inactive instance, Release returns it for reuse.
    ///
    /// The pool itself is engine-agnostic: the Gameplay layer supplies a
    /// factory plus activate/deactivate callbacks (SetActive, transform
    /// reset), which keeps this class unit-testable without Unity.
    /// </summary>
    public sealed class ObjectPool<T> where T : class
    {
        private readonly Func<T> _factory;
        private readonly Action<T> _onAcquire;
        private readonly Action<T> _onRelease;
        private readonly Stack<T> _inactive = new Stack<T>();
        private readonly HashSet<T> _active = new HashSet<T>();

        /// <param name="factory">Creates a brand-new instance when the pool is empty.</param>
        /// <param name="onAcquire">Called for every checkout (fresh or reused).</param>
        /// <param name="onRelease">Called when an instance is returned.</param>
        /// <param name="prewarm">Instances to create immediately.</param>
        /// <param name="maxSize">Hard cap on total instances; 0 means unbounded.
        /// When the cap is hit and everything is checked out, Acquire returns null
        /// so callers can skip a spawn instead of allocating mid-frame.</param>
        public ObjectPool(Func<T> factory, Action<T> onAcquire = null,
                          Action<T> onRelease = null, int prewarm = 0, int maxSize = 0)
        {
            _factory = factory ?? throw new ArgumentNullException(nameof(factory));
            _onAcquire = onAcquire;
            _onRelease = onRelease;
            MaxSize = maxSize;
            for (int i = 0; i < prewarm; i++)
            {
                _inactive.Push(Create());
            }
        }

        public int MaxSize { get; }
        /// <summary>Total instances ever created. Stays flat once warmed up —
        /// that flatness is the whole point, and the tests assert it.</summary>
        public int CreatedCount { get; private set; }
        public int ActiveCount { get { return _active.Count; } }
        public int InactiveCount { get { return _inactive.Count; } }

        private T Create()
        {
            CreatedCount++;
            return _factory();
        }

        /// <summary>Check out an instance, reusing a released one when possible.
        /// Returns null only when a capped pool is fully checked out.</summary>
        public T Acquire()
        {
            T item;
            if (_inactive.Count > 0)
            {
                item = _inactive.Pop();
            }
            else if (MaxSize <= 0 || CreatedCount < MaxSize)
            {
                item = Create();
            }
            else
            {
                return null;
            }

            _active.Add(item);
            if (_onAcquire != null) _onAcquire(item);
            return item;
        }

        /// <summary>Return an instance for reuse. Releasing an instance that is
        /// not checked out (double release, foreign object) is ignored rather
        /// than corrupting the pool with duplicates.</summary>
        public bool Release(T item)
        {
            if (item == null || !_active.Remove(item)) return false;
            if (_onRelease != null) _onRelease(item);
            _inactive.Push(item);
            return true;
        }

        /// <summary>Release everything currently checked out (e.g. on restart).</summary>
        public void ReleaseAll()
        {
            // Copy first: Release mutates _active.
            var snapshot = new List<T>(_active);
            foreach (T item in snapshot) Release(item);
        }
    }
}
