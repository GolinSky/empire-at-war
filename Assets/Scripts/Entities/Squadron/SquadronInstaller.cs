using EmpireAtWar.Components.Combat;
using EmpireAtWar.Components.Squadrons.Health;
using EmpireAtWar.Components.Squadrons.Flight;
using EmpireAtWar.Entities.BaseEntity.EntityFacades;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.BaseEntity.Orders;
using EmpireAtWar.Entities.Squadrons.Data;
using EmpireAtWar.Entities.Squadrons.EntityFacades;
using EmpireAtWar.Entities.Units;
using EmpireAtWar.Models.Factions;
using EmpireAtWar.Models.Players;
using EmpireAtWar.Models.Selection;
using EmpireAtWar.Services.Audio;
using EmpireAtWar.Services.Selection;
using EmpireAtWar.Services.ShipAbilities;
using EmpireAtWar.Services.UnitOrders;
using EmpireAtWar.Entities.Ship.EntityFacades;
using UnityEngine;
using VContainer;

namespace EmpireAtWar.Entities.Squadrons
{
    public sealed class SquadronInstaller : DynamicEntityInstaller<Squadron, SquadronData>
    {
        private readonly SquadronType _squadronType;
        private readonly Quaternion _rotation;
        private readonly FactionType _squadronFaction;

        public SquadronInstaller(Squadron view, SquadronData data, ILocalPlayer localPlayer, PlayerId owner,
            long entityId, Vector3 position, SquadronType squadronType, Quaternion rotation, FactionType squadronFaction)
            : base(view, data, localPlayer, owner, entityId, position)
        {
            _squadronType = squadronType;
            _rotation = rotation;
            _squadronFaction = squadronFaction;
        }

        protected override void InstallFeatures(IContainerBuilder builder)
        {
            builder.RegisterInstance(Data).AsSelf().AsImplementedInterfaces();
            builder.RegisterInstance(_squadronType);
            builder.RegisterInstance(_rotation);
            builder.Register<ShipSfxHandle>(Lifetime.Singleton);
            // No world selection ring: the squadron icon shows the selected state.
            builder.RegisterInstance(SelectionType.Ship);
            builder.Register<SelectionModel>(Lifetime.Singleton).AsSelf().AsImplementedInterfaces();
            builder.Register<SquadronSelectionFacade>(Lifetime.Singleton).AsImplementedInterfaces()
                .WithParameter("selectionType", SelectionType.Ship);
            EntityFeatureBindings.RegisterRadar(builder, Bindings);
            EntityFeatureBindings.RegisterWeapons(builder, Bindings, Data.ShipClass);
            foreach (var weapon in Bindings.Weapons)
            {
                weapon.ConfigureWarheads(Data.WarheadDamageMultiplier, Data.WarheadReloadMultiplier);
                weapon.ConfigureUnitFaction(_squadronFaction);
            }
            EntityFeatureBindings.RegisterFog(builder, Bindings, !LocalPlayer.IsFriendly(Owner));
            builder.Register<CombatModifiers>(Lifetime.Singleton);
            builder.Register<CombatModifiersFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<SquadronHealthModel>(Lifetime.Singleton);
            builder.Register<SquadronFlightModel>(Lifetime.Singleton);
            builder.Register<SFoilsModel>(Lifetime.Singleton);
            if (System.Array.IndexOf(Data.Abilities, ShipAbilityId.LockSFoils) >= 0)
            {
                EntityFeatureBindings.RegisterComponent(builder, Bindings.SFoils);
                builder.Register<SFoilsFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            }
            builder.Register<UnitOrderModel>(Lifetime.Singleton);
            builder.Register<SquadronPilot>(Lifetime.Singleton).AsSelf().AsImplementedInterfaces();
            builder.Register<SquadronReplicaAnchor>(Lifetime.Singleton);
            builder.Register<FocusFireClaim>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<SquadronTargetSelector>(Lifetime.Singleton);
            EntityFeatureBindings.RegisterComponent(builder, Bindings.SquadronHealth);
            EntityFeatureBindings.RegisterComponent(builder, Bindings.SquadronFlight);
            EntityFeatureBindings.RegisterComponent(builder, Bindings.SquadronIcon);
            if (LocalPlayer.IsLocal(Owner)) EntityFeatureBindings.RegisterComponent(builder, Bindings.AudioDialog);
            builder.Register<SquadronOrderFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<UnitCombatObserverFacade>(Lifetime.Singleton)
                .AsImplementedInterfaces();
            builder.Register<SquadronAbilityFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<HealthFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<SquadronTooltipFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<SquadronSaveFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<SquadronReplicaDeathFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<SquadronDestroyFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<SquadronFighterSpreadFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<SquadronTargetMarkFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<UnitTypeFacade>(Lifetime.Singleton).AsSelf().AsImplementedInterfaces()
                .WithParameter("unitTypeId", UnitTypeId.Squadron(_squadronType));
        }
    }
}
