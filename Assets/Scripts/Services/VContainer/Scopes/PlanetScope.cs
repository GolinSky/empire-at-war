using UnityEngine;
using EmpireAtWar.Battle.Map;
using global::VContainer;
using global::VContainer.Unity;

namespace EmpireAtWar.Services.VContainer
{
    public sealed class PlanetScope : AssetLifetimeScope
    {
        [SerializeField] private PlanetComponent view;
        [SerializeField] private PlanetSuperWeaponOrigin superWeaponOrigin;

        public PlanetComponent View => view;

        protected override void Configure(IContainerBuilder builder)
        {
            base.Configure(builder);
            AssetRegistrations.RegisterShared<PlanetData>(builder, Assets);
            builder.RegisterComponent(view).AsImplementedInterfaces().AsSelf();
            builder.RegisterComponent(superWeaponOrigin);
        }
    }
}
