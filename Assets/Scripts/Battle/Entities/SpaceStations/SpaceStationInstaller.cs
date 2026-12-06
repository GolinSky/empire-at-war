using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using UnityEngine;
using EmpireAtWar.Composition;
using VContainer;
using SpaceStationEntity = EmpireAtWar.Battle.Entities.SpaceStations.SpaceStation;

namespace EmpireAtWar.Battle.Entities.SpaceStations
{
    public sealed class SpaceStationInstaller : DynamicEntityInstaller<SpaceStationEntity, SpaceStationData>
    {
        private readonly FactionType _factionType;
        private readonly SecondStationLevelModel _secondStationLevel;

        /// <param name="secondStationLevel">The owner's second-station level; null for the main station.</param>
        public SpaceStationInstaller(SpaceStationEntity view, SpaceStationData data, ILocalPlayer localPlayer,
            PlayerId owner, long entityId, Vector3 position, FactionType factionType,
            SecondStationLevelModel secondStationLevel = null)
            : base(view, data, localPlayer, owner, entityId, position)
        {
            _factionType = factionType;
            _secondStationLevel = secondStationLevel;
        }

        protected override void InstallFeatures(IContainerBuilder builder)
        {
            builder.RegisterInstance(Data);
            builder.RegisterInstance(_factionType);
            builder.RegisterInstance(Data.ComponentData).AsSelf().As<IRadarData, IVisionData, ISpawnBlockerData>();
            builder.Register<PlayerBaseFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<ProductionBaseFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<StationFootprintFacade>(Lifetime.Singleton).AsImplementedInterfaces()
                .WithParameter(View.HullCollider);
            builder.Register<StationHullObstacle>(Lifetime.Singleton).AsImplementedInterfaces()
                .WithParameter(View.HullCollider);
            builder.Register<StationDurabilityFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<StationLevelFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            bool isSecondStation = _secondStationLevel != null;
            StructureKind kind = isSecondStation ? StructureKind.SecondStation : StructureKind.SpaceStation;
            if (isSecondStation)
            {
                // The second station levels on its own track instead of the player's main station level.
                builder.RegisterInstance(_secondStationLevel).As<IFactionLevelObserver>();
                builder.Register<SecondStationFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            }
            builder.Register<StructureKindFacade>(Lifetime.Singleton).AsImplementedInterfaces().WithParameter(kind)
                .WithParameter("typeId", (int)_factionType);
            builder.Register<StructureSaveFacade>(Lifetime.Singleton).AsImplementedInterfaces()
                .WithParameter(kind).WithParameter("type", (int)_factionType);
            EntityFeatureBindings.RegisterSelection(builder, Bindings, SelectionType.Base, SelectionType.Base);
            EntityFeatureBindings.RegisterHighlight(builder, Bindings);
            EntityFeatureBindings.RegisterCombatModifiers(builder);
            EntityFeatureBindings.RegisterHealth(builder, Bindings, Data.ComponentData);
            EntityFeatureBindings.RegisterHullDamage(builder);
            EntityFeatureBindings.RegisterRadar(builder, Bindings);
            EntityFeatureBindings.RegisterWeapons(builder, Bindings, Data.ComponentData.ShipClass);
            EntityFeatureBindings.RegisterMuzzleBlasts(builder);
            EntityFeatureBindings.RegisterFiringHaze(builder);
            EntityFeatureBindings.RegisterStationaryCombat(builder);
            EntityFeatureBindings.RegisterFog(builder, Bindings, !LocalPlayer.IsFriendly(Owner));
            builder.Register<StationHangarData>(Lifetime.Singleton).As<IHangarData>();
            builder.Register<HangarModel>(Lifetime.Singleton);
            EntityFeatureBindings.RegisterComponent(builder, Bindings.Hangar);
            builder.Register<HangarAirWing>(Lifetime.Singleton).AsSelf().AsImplementedInterfaces();
        }
    }
}
