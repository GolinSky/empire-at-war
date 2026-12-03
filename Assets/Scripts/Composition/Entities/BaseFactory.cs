using EmpireAtWar.Battle.Entities;
using System;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Assets;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace EmpireAtWar.Composition
{
    public abstract class BaseFactory
    {
        private readonly LifetimeScope _scope;
        private readonly EntityScopeOwnership _ownership;
        protected IAssetService Assets { get; }

        protected BaseFactory(IAssetService assets, LifetimeScope scope, EntityScopeOwnership ownership)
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
            Build(prefab, position, rotation, install, out EntityLifetimeScope scope);
            return scope.Container.Resolve<IEntity>();
        }

        private TEntity Build<TEntity>(TEntity prefab, Vector3 position, Quaternion rotation,
            Action<IContainerBuilder, TEntity> install, out EntityLifetimeScope scope) where TEntity : EntityView
        {
            GameObject staging = new GameObject(typeof(TEntity).Name + " Spawn");
            staging.SetActive(false);
            EntityLifetimeScope child = null;
            try
            {
                TEntity entity = UnityEngine.Object.Instantiate(prefab, staging.transform, false);
                entity.gameObject.SetActive(false);
                entity.transform.SetPositionAndRotation(position, rotation);
                child = _scope.CreateChild<EntityLifetimeScope>(builder =>
                {
                    entity.transform.SetParent(child.transform, true);
                    install(builder, entity);
                    builder.RegisterLifecycle();
                }, typeof(TEntity).Name + " Scope");
                child.SetOwnership(_ownership);
                _ownership.Register(child);
                child.Build();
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
