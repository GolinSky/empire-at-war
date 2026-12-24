using System;
using System.Collections.Generic;
using System.Threading;
using EmpireAtWar.Platform.Diagnostics;
using UnityEngine;
using UnityEngine.ResourceManagement.AsyncOperations;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Platform.Assets
{
    // Holds one Addressables handle per (type, key) for its owning scope and releases them all on Dispose.
    public sealed class CachedAssetService : IAssetService, IDisposable
    {
        private readonly IAssetHandleLoader _loader;
        private readonly Dictionary<(Type, string), AsyncOperationHandle> _handles =
            new Dictionary<(Type, string), AsyncOperationHandle>();
        private readonly List<KeyValuePair<(Type, string), AsyncOperationHandle>> _pending =
            new List<KeyValuePair<(Type, string), AsyncOperationHandle>>();
        private bool _isDisposed;

        public CachedAssetService(IAssetHandleLoader loader)
        {
            _loader = loader;
        }

        public TSource Load<TSource>(string key) where TSource : Object
        {
            (Type, string) cacheKey = (typeof(TSource), key);
            AsyncOperationHandle handle = GetOrLoad<TSource>(cacheKey);
            try
            {
                if (!handle.IsDone)
                {
                    LoadingCheckpoints.BeginBlockingWait();
                    handle.WaitForCompletion();
                    LoadingCheckpoints.EndBlockingWait();
                }

                return GetResult<TSource>(key, handle);
            }
            catch
            {
                Release(cacheKey, handle);
                throw;
            }
        }

        public async Awaitable PreloadAsync<TSource>(string key, CancellationToken cancellationToken)
            where TSource : Object
        {
            cancellationToken.ThrowIfCancellationRequested();
            BeginPreload<TSource>(key);
            await CompletePreloadsAsync(cancellationToken);
        }

        // Starts the load without waiting, so a batch of keys loads concurrently; CompletePreloadsAsync awaits them.
        public void BeginPreload<TSource>(string key) where TSource : Object
        {
            (Type, string) cacheKey = (typeof(TSource), key);
            _pending.Add(new KeyValuePair<(Type, string), AsyncOperationHandle>(cacheKey, GetOrLoad<TSource>(cacheKey)));
        }

        // Addressables load a prefab only as its GameObject; callers name the component they will take from it,
        // so no caller handles a bare GameObject. Shares the cache entry LoadComponent reads.
        public void BeginPreloadComponent<TComponent>(string key) where TComponent : Component =>
            BeginPreload<GameObject>(key);

        // For a batch of prefabs of mixed component types (deferred unit views and wrecks); the caller still never
        // handles a GameObject. Shares the cache entry LoadComponent reads.
        public void BeginPreloadPrefab(string key) => BeginPreload<GameObject>(key);

        // A failed or cancelled batch releases every handle it started, so a later Load retries them.
        public async Awaitable CompletePreloadsAsync(CancellationToken cancellationToken)
        {
            try
            {
                foreach (KeyValuePair<(Type, string), AsyncOperationHandle> pending in _pending)
                {
                    while (!pending.Value.IsDone)
                    {
                        await Awaitable.NextFrameAsync(cancellationToken);
                        ThrowIfDisposed();
                    }
                }
                cancellationToken.ThrowIfCancellationRequested();
                foreach (KeyValuePair<(Type, string), AsyncOperationHandle> pending in _pending)
                {
                    AsyncOperationHandle handle = pending.Value;
                    if (handle.Status != AsyncOperationStatus.Succeeded || handle.Result == null)
                        throw new InvalidOperationException(
                            $"Failed to load '{pending.Key.Item2}' as {pending.Key.Item1.Name}.", handle.OperationException);
                }
            }
            catch
            {
                foreach (KeyValuePair<(Type, string), AsyncOperationHandle> pending in _pending)
                    Release(pending.Key, pending.Value);
                throw;
            }
            finally
            {
                _pending.Clear();
            }
        }

        public TComponent LoadComponent<TComponent>(string key) where TComponent : Component
        {
            GameObject prefab = LoadPrefab(key);
            if (prefab == null || !prefab.TryGetComponent(out TComponent component))
                throw new MissingComponentException($"Addressable prefab '{key}' has no {typeof(TComponent).Name}.");
            return component;
        }

        private GameObject LoadPrefab(string key) => Load<GameObject>(key);

        public void Dispose()
        {
            _isDisposed = true;
            foreach (AsyncOperationHandle handle in _handles.Values) handle.Release();
            _handles.Clear();
        }

        private AsyncOperationHandle GetOrLoad<TSource>((Type, string) cacheKey) where TSource : Object
        {
            ThrowIfDisposed();
            if (!_handles.TryGetValue(cacheKey, out AsyncOperationHandle handle))
            {
                handle = _loader.Load<TSource>(cacheKey.Item2);
                _handles.Add(cacheKey, handle);
            }
            return handle;
        }

        private static TSource GetResult<TSource>(string key, AsyncOperationHandle handle) where TSource : Object
        {
            if (handle.Status != AsyncOperationStatus.Succeeded || handle.Result == null)
                throw new InvalidOperationException($"Failed to load '{key}' as {typeof(TSource).Name}.", handle.OperationException);
            return (TSource)handle.Result;
        }

        private void Release((Type, string) cacheKey, AsyncOperationHandle handle)
        {
            if (_handles.TryGetValue(cacheKey, out AsyncOperationHandle ownedHandle) && ownedHandle.Equals(handle))
            {
                _handles.Remove(cacheKey);
                handle.Release();
            }
        }

        private void ThrowIfDisposed()
        {
            if (_isDisposed)
                throw new ObjectDisposedException(nameof(CachedAssetService));
        }
    }
}
