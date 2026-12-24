using EmpireAtWar.Battle.Entities;
using System;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Assets;
using Unity.Profiling;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace EmpireAtWar.Composition
{
    public abstract class EntityScopeSpawner
    {
        // The steps of building one unit; Install runs inside Build.
        private static readonly ProfilerMarker INSTANTIATE_MARKER = new ProfilerMarker("EntityScope.Instantiate");
        private static readonly ProfilerMarker INSTALL_MARKER = new ProfilerMarker("EntityScope.Install");
        private static readonly ProfilerMarker BUILD_MARKER = new ProfilerMarker("EntityScope.Build");
        private static readonly ProfilerMarker ACTIVATE_MARKER = new ProfilerMarker("EntityScope.Activate");

        private readonly LifetimeScope _scope;
        private readonly EntityScopeOwnership _ownership;
        protected IAssetService Assets { get; }

        protected EntityScopeSpawner(IAssetService assets, LifetimeScope scope, EntityScopeOwnership ownership)
        {
            Assets = assets;
            _scope = scope;
            _ownership = ownership;
        }

        protected TEntity Spawn<TEntity>(TEntity prefab, Vector3 position, Quaternion rotation,
            Action<IContainerBuilder, TEntity> install) where TEntity : EntityView =>
            Build(prefab, position, rotation, install, out _);

        /// <summary>Spawns the unit and returns its entity, resolved from the unit's own scope.</summary>
        protected IEntity SpawnEntity<TEntity>(TEntity prefab, Vector3 position, Quaternion rotation,
            Action<IContainerBuilder, TEntity> install) where TEntity : EntityView
        {
            Build(prefab, position, rotation, install, out EntityScope scope);
            return scope.Container.Resolve<IEntity>();
        }

        private TEntity Build<TEntity>(TEntity prefab, Vector3 position, Quaternion rotation,
            Action<IContainerBuilder, TEntity> install, out EntityScope scope) where TEntity : EntityView
        {
            GameObject staging = new GameObject(typeof(TEntity).Name + " Spawn");
            staging.SetActive(false);
            EntityScope child = null;
            try
            {
                TEntity entity;
                using (INSTANTIATE_MARKER.Auto())
                {
                    entity = UnityEngine.Object.Instantiate(prefab, staging.transform, false);
                    entity.gameObject.SetActive(false);
                    entity.transform.SetPositionAndRotation(position, rotation);
                }

                child = _scope.CreateChild<EntityScope>(builder =>
                {
                    using (INSTALL_MARKER.Auto())
                    {
                        entity.transform.SetParent(child.transform, true);
                        install(builder, entity);
                        builder.RegisterLifecycle();
                    }
                }, typeof(TEntity).Name + " Scope");
                child.SetOwnership(_ownership);
                _ownership.Register(child);
                using (BUILD_MARKER.Auto())
                    child.Build();
                using (ACTIVATE_MARKER.Auto())
                    entity.gameObject.SetActive(true);
                scope = child;
                return entity;
            }
            catch (Exception spawnException)
            {
                if (child == null) throw;
                var failures = new CleanupFailures();
                failures.Add(spawnException);
                failures.DisposeContainer(child);
                _ownership.Unregister(child);
                failures.Attempt(() => DestroyObject(child.gameObject));
                failures.ThrowIfAny();
                throw;
            }
            finally
            {
                DestroyObject(staging);
            }
        }

        private static void DestroyObject(GameObject instance)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(instance);
            else UnityEngine.Object.DestroyImmediate(instance);
        }
    }
}
