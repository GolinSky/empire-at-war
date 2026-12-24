using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Assets;
using global::VContainer;
using global::VContainer.Unity;

namespace EmpireAtWar.Composition
{
    public class AssetLifetimeScope : LifetimeScope
    {
        // Set by the scopes that load their own assets (ProjectScope, BattleScope); child scopes only borrow them.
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
        protected void OwnAssets(CachedAssetService assets)
        {
            _ownedAssets = assets;
            Assets = assets;
        }

        protected override void OnDestroy()
        {
            var failures = new CleanupFailures();
            failures.DisposeContainer(this);
            if (_ownedAssets != null) failures.Attempt(() => ReleaseOwnedAssets(_ownedAssets));
            failures.ThrowIfAny();
        }

        protected virtual void ReleaseOwnedAssets(CachedAssetService assets) => assets.Dispose();
    }
}
