using EmpireAtWar.Lifecycle;
using EmpireAtWar.Mvc;
using EmpireAtWar.Repository;
using global::VContainer;
using global::VContainer.Unity;

namespace EmpireAtWar.Services.VContainer
{
    public class AssetLifetimeScope : LifetimeScope
    {
        //todo: review - check if _ownedAssets used in all inheritors
        private CachedAssetService _ownedAssets;

        public IAssetService Assets { get; protected set; }

        protected override void Awake()
        {
            if (UnityEngine.Application.isPlaying && autoRun && !IsRoot &&
                parentReference.Object == null && parentReference.Type == null)
            {
                parentReference = ParentReference.Create<ProjectScope>();
                VContainerSettings.Instance.GetOrCreateRootLifetimeScopeInstance();
            }
            base.Awake();
        }

        protected override void Configure(IContainerBuilder builder)
        {
            Assets = ((AssetLifetimeScope)Parent).Assets;
            builder.RegisterLifecycle();
        }

        // Child scopes inherit these assets; they are released when this scope is destroyed.
        //todo: review - we have template method pattern here but no one inherit it - just in case . it doesn't mean we don't need it
        protected void OwnAssets(CachedAssetService assets)
        {
            _ownedAssets = assets;
            Assets = assets;
        }

        protected override void OnDestroy()
        {
            var failures = new CleanupFailures();
            failures.DisposeContainer(this);
            if (_ownedAssets != null) failures.Attempt(_ownedAssets.Dispose);
            failures.ThrowIfAny();
        }
    }
}
