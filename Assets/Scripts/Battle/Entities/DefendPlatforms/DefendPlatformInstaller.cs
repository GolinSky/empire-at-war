using EmpireAtWar.Battle.Health;
﻿using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using UnityEngine;
using EmpireAtWar.Composition;
using VContainer;

namespace EmpireAtWar.Battle.Entities.DefendPlatforms
{
    public class DefendPlatformInstaller : DynamicEntityInstaller<DefendPlatform, DefendPlatformData>
    {
        private readonly DefendPlatformDefinition _definition;
        private readonly float _buildTime;

        public DefendPlatformInstaller(DefendPlatform view, DefendPlatformData data, ILocalPlayer localPlayer,
            PlayerId owner, long entityId, Vector3 position, DefendPlatformDefinition definition, float buildTime = 0f)
            : base(view, data, localPlayer, owner, entityId, position)
        {
            _definition = definition;
            _buildTime = buildTime;
        }

        protected override void InstallFeatures(IContainerBuilder builder)
        {
            bool isProductionBase = _definition.IsProductionBase;
            builder.RegisterInstance(Data);
            builder.RegisterInstance(_buildTime);
            EntityFeatureBindings.RegisterComponent(builder, View.Construction);
            builder.RegisterInstance(_definition);
            builder.RegisterInstance(_definition.PlatformType);
            builder.RegisterInstance(Data.ComponentData).AsSelf().As<IRadarData, IVisionData, ISpawnBlockerData>();
            builder.Register<HealthTooltipFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<DefendPlatformTypeFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<StructureKindFacade>(Lifetime.Singleton).AsImplementedInterfaces()
                .WithParameter(StructureKind.DefendPlatform).WithParameter("typeId", (int)_definition.PlatformType);
            builder.Register<StructureSaveFacade>(Lifetime.Singleton).AsImplementedInterfaces()
                .WithParameter(StructureKind.DefendPlatform).WithParameter("type", (int)_definition.PlatformType);
            if (isProductionBase) builder.Register<ProductionBaseFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            EntityFeatureBindings.RegisterSelection(builder, Bindings, SelectionType.DefendPlatform,
                isProductionBase ? SelectionType.Base : SelectionType.DefendPlatform);
            EntityFeatureBindings.RegisterHighlight(builder, Bindings);
            EntityFeatureBindings.RegisterCombatModifiers(builder);
            EntityFeatureBindings.RegisterHealth(builder, Bindings, Data.ComponentData);
            if (Data.RepairProfile != null) EntityFeatureBindings.RegisterRepair(builder, Bindings, Data.RepairProfile);
            EntityFeatureBindings.RegisterHullDamage(builder);
            EntityFeatureBindings.RegisterRadar(builder, Bindings);
            EntityFeatureBindings.RegisterWeapons(builder, Bindings, Data.ComponentData.ShipClass);
            EntityFeatureBindings.RegisterMuzzleBlasts(builder);
            EntityFeatureBindings.RegisterFiringHaze(builder);
            EntityFeatureBindings.RegisterStationaryCombat(builder);
            EntityFeatureBindings.RegisterFog(builder, Bindings, !LocalPlayer.IsFriendly(Owner));
            EntityFeatureBindings.RegisterStructureVision(builder);
        }
    }
}
