using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Orders;
using VContainer;
using VContainer.Internal;
using VContainer.Unity;

namespace EmpireAtWar.Battle.Entities
{
    public static class EntityInstaller
    {
        public static void Register(IContainerBuilder builder, EntityView view, MiniMapKind? miniMapKindOverride)
        {
            builder.Register<Entity>(Lifetime.Singleton).AsSelf().AsImplementedInterfaces()
                .WithParameter<IReadOnlyList<IEntityFacade>>(resolver =>
                    resolver.Resolve<ContainerLocal<IReadOnlyList<IEntityFacade>>>().Value)
                .WithParameter<IReadOnlyList<IPooledEntityEvents>>(resolver =>
                    resolver.Resolve<ContainerLocal<IReadOnlyList<IPooledEntityEvents>>>().Value);
            builder.Register<EntityTransformFacade>(Lifetime.Singleton).AsImplementedInterfaces()
                .WithParameter(view.transform);
            builder.RegisterComponent(view.gameObject.AddComponent<ViewEntity>()).AsImplementedInterfaces().AsSelf();
            // Registered last so the existing facade scan order stays the same.
            builder.Register<HealthObserverFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register(resolver =>
                    new MiniMapKindFacade(miniMapKindOverride ?? KindOf(resolver.Resolve<SelectionType>())), Lifetime.Singleton)
                .AsImplementedInterfaces();
        }

        // The unit's own selection type (a production-base platform still shows as a platform); stations: no mark.
        private static MiniMapKind KindOf(SelectionType selectionType) => selectionType switch
        {
            SelectionType.Ship => MiniMapKind.Ship,
            SelectionType.DefendPlatform => MiniMapKind.DefendPlatform,
            SelectionType.MiningFacility => MiniMapKind.MiningFacility,
            SelectionType.Base => MiniMapKind.None,
            _ => throw new InvalidOperationException($"Selection type {selectionType} cannot be represented on the minimap.")
        };
    }
}
