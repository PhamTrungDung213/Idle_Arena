using System.Collections.Generic;
using AIArena.Core;
using UnityEngine;

namespace AIArena.Pooling
{
    /// <summary>
    /// Centralized PoolManager Singleton organizing pooled Projectiles, VFX, FloatingText, and UI rows.
    /// </summary>
    public sealed class PoolManager : MonoSingleton<PoolManager>
    {
        private readonly Dictionary<string, ObjectPool<Component>> _pools = new();
        private readonly Dictionary<string, Transform> _containers = new();

        public void RegisterPrefab(string key, Component prefab, int prewarmCount = 4)
        {
            if (string.IsNullOrEmpty(key) || prefab == null) return;
            if (_pools.ContainsKey(key)) return;

            Transform container = GetOrCreateContainer(key);
            var pool = new ObjectPool<Component>(key, prefab, container, prewarmCount);
            _pools[key] = pool;
        }

        public T Spawn<T>(string key, Vector3 position, Quaternion rotation, Transform parent = null) where T : Component
        {
            if (!_pools.TryGetValue(key, out var pool))
            {
                Debug.LogWarning($"[PoolManager] Pool key '{key}' is not registered.");
                return null;
            }

            Component comp = pool.Spawn(position, rotation, parent);
            return comp != null ? comp.GetComponent<T>() : null;
        }

        public void Despawn(string key, Component instance)
        {
            if (instance == null) return;
            if (!string.IsNullOrEmpty(key) && _pools.TryGetValue(key, out var pool))
            {
                pool.Despawn(instance);
            }
            else
            {
                instance.gameObject.SetActive(false);
            }
        }

        public void Despawn(IPoolable poolable)
        {
            if (poolable is Component comp)
            {
                Despawn(poolable.PoolKey, comp);
            }
        }

        public void DespawnAll(string key)
        {
            if (_pools.TryGetValue(key, out var pool))
            {
                pool.DespawnAll();
            }
        }

        private Transform GetOrCreateContainer(string key)
        {
            if (_containers.TryGetValue(key, out var existing) && existing != null)
            {
                return existing;
            }

            var go = new GameObject($"Pool_{key}");
            go.transform.SetParent(transform, false);
            _containers[key] = go.transform;
            return go.transform;
        }
    }
}
