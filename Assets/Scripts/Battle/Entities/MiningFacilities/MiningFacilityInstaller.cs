using EmpireAtWar.Battle.Health;
﻿using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using UnityEngine;
using EmpireAtWar.Composition;
using EmpireAtWar.Ui.Hud.Map;
using VContainer;
using MiningFacilityEntity = EmpireAtWar.Battle.Entities.MiningFacilities.MiningFacility;

namespace EmpireAtWar.Battle.Entities.MiningFacilities
{
    public class MiningFacilityInstaller : DynamicEntityInstaller<MiningFacilityEntity, MiningFacilityData>
    {
        private readonly MiningFacilityType _type;
        private readonly float _buildTime;
        private readonly float _income;

        protected override MarkType? MiniMapMarkOverride =>
            _type == MiningFacilityType.TibannaGasStation ? MarkType.TibannaGasStation : null;

        public MiningFacilityInstaller(MiningFacilityEntity view, MiningFacilityData data, ILocalPlayer localPlayer,
            PlayerId owner, long entityId, Vector3 position, MiningFacilityType type, float income,
            float buildTime = 0f)
            : base(view, data, localPlayer, owner, entityId, position)
        {
            _type = type;
            _income = income;
            _buildTime = buildTime;
        }

        protected override void InstallFeatures(IContainerBuilder builder)
        {
            builder.RegisterInstance(Data);
            builder.RegisterInstance(_buildTime);
            EntityFeatureBindings.RegisterComponent(builder, View.Construction);
            builder.RegisterInstance(_type);
            builder.RegisterInstance(Data.ComponentData).AsSelf().As<IRadarData, IFogVisionData, ISpawnBlockerData>();
            builder.Register<MiningFacilityModel>(Lifetime.Singleton).AsSelf().AsImplementedInterfaces()
                .WithParameter("baseIncome", _income);
            builder.Register<HealthTooltipFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<MiningFacilityFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<StructureSaveFacade>(Lifetime.Singleton).AsImplementedInterfaces()
                .WithParameter("kind", StructureKind.MiningFacility).WithParameter("type", (int)_type);
            EntityFeatureBindings.RegisterSelection(builder, Bindings, SelectionType.MiningFacility, SelectionType.MiningFacility);
            EntityFeatureBindings.RegisterHighlight(builder, Bindings);
            EntityFeatureBindings.RegisterCombatModifiers(builder);
            EntityFeatureBindings.RegisterHealth(builder, Bindings, Data.ComponentData);
            EntityFeatureBindings.RegisterRadar(builder, Bindings);
            EntityFeatureBindings.RegisterFog(builder, Bindings, !LocalPlayer.IsFriendly(Owner));
            EntityFeatureBindings.RegisterStructureVision(builder);
            // Registered last: mining facilities gained the kind facade after the other facades were in place.
            builder.Register<StructureKindFacade>(Lifetime.Singleton).AsImplementedInterfaces()
                .WithParameter(StructureKind.MiningFacility).WithParameter("typeId", (int)_type);
        }
    }
}
