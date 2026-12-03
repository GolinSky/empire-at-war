using System.Collections.Generic;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Ui.Hud.Map;
using VContainer;
using VContainer.Internal;
using VContainer.Unity;

namespace EmpireAtWar.Battle.Entities
{
    public static class EntityInstaller
    {
        public static void Register(IContainerBuilder builder, EntityView view, MarkType? miniMapMarkOverride)
        {
            builder.Register<Entity>(Lifetime.Singleton).AsSelf().AsImplementedInterfaces()
                .WithParameter<IReadOnlyList<IEntityFacade>>(resolver =>
                    resolver.Resolve<ContainerLocal<IReadOnlyList<IEntityFacade>>>().Value)
                .WithParameter<IReadOnlyList<IPooledEntityEvents>>(resolver =>
                    resolver.Resolve<ContainerLocal<IReadOnlyList<IPooledEntityEvents>>>().Value);
            builder.Register<EntityTransformFacade>(Lifetime.Singleton).AsImplementedInterfaces()
                .WithParameter(view.transform);
            builder.RegisterComponent(view.gameObject.AddComponent<ViewEntity>()).AsImplementedInterfaces().AsSelf();
            builder.Register<MiniMapUnitMarkerPresenter>(Lifetime.Singleton).AsImplementedInterfaces().AsSelf()
                .WithParameter(miniMapMarkOverride);
            // Registered last so the existing facade scan order stays the same.
            builder.Register<HealthObserverFacade>(Lifetime.Singleton).AsImplementedInterfaces();
        }
    }
}
