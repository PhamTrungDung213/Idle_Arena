using System.Collections.Generic;
using UnityEngine;

namespace AIArena.Pooling
{
    /// <summary>
    /// Typed Object Pool that avoids repeated Instantiate/Destroy GC spikes during long idle runs.
    /// </summary>
    public sealed class ObjectPool<T> where T : Component
    {
        private readonly T _prefab;
        private readonly Transform _parent;
        private readonly string _key;
        private readonly Stack<T> _inactive = new();
        private readonly HashSet<T> _active = new();

        public int ActiveCount => _active.Count;
        public int InactiveCount => _inactive.Count;

        public ObjectPool(string key, T prefab, Transform parent, int initialCount = 0)
        {
            _key = key;
            _prefab = prefab;
            _parent = parent;
            Prewarm(initialCount);
        }

        public void Prewarm(int count)
        {
            for (int i = 0; i < count; i++)
            {
                T instance = CreateInstance();
                instance.gameObject.SetActive(false);
                _inactive.Push(instance);
            }
        }

        public T Spawn(Vector3 position, Quaternion rotation, Transform overrideParent = null)
        {
            T instance = _inactive.Count > 0 ? _inactive.Pop() : CreateInstance();
            if (instance == null)
            {
                instance = CreateInstance();
            }

            if (overrideParent != null)
            {
                instance.transform.SetParent(overrideParent, false);
            }
            else if (_parent != null && instance.transform.parent != _parent)
            {
                instance.transform.SetParent(_parent, false);
            }

            instance.transform.SetPositionAndRotation(position, rotation);
            instance.gameObject.SetActive(true);
            _active.Add(instance);

            IPoolable poolable = instance as IPoolable ?? instance.GetComponent<IPoolable>();
            if (poolable != null)
            {
                poolable.PoolKey = _key;
                poolable.OnSpawned();
            }

            return instance;
        }

        public void Despawn(T instance)
        {
            if (instance == null) return;
            T tracked = instance;
            if (!_active.Remove(tracked))
            {
                // Safety fallback if caller passed a sibling Component on the same pooled GameObject
                T found = null;
                foreach (var a in _active)
                {
                    if (a != null && a.gameObject == instance.gameObject)
                    {
                        found = a;
                        break;
                    }
                }
                if (found != null)
                {
                    _active.Remove(found);
                    tracked = found;
                }
                else
                {
                    instance.gameObject.SetActive(false);
                    return;
                }
            }

            IPoolable poolable = tracked as IPoolable ?? tracked.GetComponent<IPoolable>();
            if (poolable != null)
            {
                poolable.OnDespawned();
            }

            tracked.gameObject.SetActive(false);
            if (_parent != null)
            {
                tracked.transform.SetParent(_parent, false);
            }
            _inactive.Push(tracked);
        }

        public void DespawnAll()
        {
            var copy = new List<T>(_active);
            for (int i = 0; i < copy.Count; i++)
            {
                Despawn(copy[i]);
            }
        }

        private T CreateInstance()
        {
            T instance = Object.Instantiate(_prefab, _parent);
            instance.name = $"{_prefab.name}_Pooled";
            IPoolable poolable = instance as IPoolable ?? instance.GetComponent<IPoolable>();
            if (poolable != null)
            {
                poolable.PoolKey = _key;
            }
            return instance;
        }
    }
}
