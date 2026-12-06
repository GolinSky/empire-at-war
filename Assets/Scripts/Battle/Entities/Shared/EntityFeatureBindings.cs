using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Core;
using EmpireAtWar.Lifecycle;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace EmpireAtWar.Battle.Entities
{
    public static class EntityFeatureBindings
    {
        public static void RegisterHighlight(IContainerBuilder builder, EntityBindings bindings)
        {
            builder.RegisterInstance<IUnitRenderStateComponent>(bindings.Injectables.OfType<UnitRenderStateComponent>().Single());
            builder.Register<HighlightFacade>(Lifetime.Singleton).AsImplementedInterfaces();
        }

        /// <summary>
        /// Engine glow fades with movement and ion stun and goes out with its engine hardpoint (EngineGlow.shader).
        /// Ships only: needs the ship's <see cref="EmpireAtWar.Battle.Entities.Ships.IShipMoveComponent"/>,
        /// <see cref="RegisterCombatModifiers"/> and <see cref="RegisterHealth"/>.
        /// </summary>
        public static void RegisterEngineGlow(IContainerBuilder builder, EntityBindings bindings)
        {
            builder.RegisterInstance<IShipEngineGlowComponent>(bindings.Injectables.OfType<ShipEngineGlowComponent>().Single());
            builder.Register<ShipEngineGlowSync>(Lifetime.Singleton).AsImplementedInterfaces();
        }

        /// <summary>
        /// Scorches the hull as it loses health, with short blasts on hull hits. Needs
        /// <see cref="RegisterHighlight"/> and <see cref="RegisterHealth"/>.
        /// </summary>
        public static void RegisterHullDamage(IContainerBuilder builder)
        {
            builder.Register<UnitHullDamageSync>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<UnitHullScorchBlasts>(Lifetime.Singleton).AsImplementedInterfaces();
        }

        /// <summary>One muzzle blast per main-battery salvo for ships, stations and platforms. Needs <see cref="RegisterWeapons"/>.</summary>
        public static void RegisterMuzzleBlasts(IContainerBuilder builder)
        {
            builder.Register<UnitMuzzleBlasts>(Lifetime.Singleton).AsImplementedInterfaces();
        }

        /// <summary>Dirty dust left around ships, stations and platforms while their main batteries fire. Needs <see cref="RegisterWeapons"/>.</summary>
        public static void RegisterFiringHaze(IContainerBuilder builder)
        {
            builder.Register<UnitFiringHaze>(Lifetime.Singleton).AsImplementedInterfaces();
        }

        public static void RegisterSelection(IContainerBuilder builder, EntityBindings bindings,
            SelectionType selectionType, SelectionType selectedAs)
        {
            builder.RegisterInstance(selectionType);
            builder.Register<SelectionModel>(Lifetime.Singleton).AsSelf().AsImplementedInterfaces();
            RegisterComponents(builder, bindings.Selection);
            builder.Register<SelectionFacade>(Lifetime.Singleton).AsImplementedInterfaces()
                .WithParameter("selectionType", selectedAs);
        }

        public static void RegisterHealth(IContainerBuilder builder, EntityBindings bindings, IHealthData baseData)
        {
            // A factory, not WithParameter: ResearchHealthData is an IHealthData that wraps one, and VContainer's
            // circular-dependency check ignores WithParameter.
            builder.Register<IHealthData>(resolver => new ResearchHealthData(baseData,
                resolver.Resolve<IReadOnlyList<IFactionResearchModelObserver>>()), Lifetime.Singleton);
            builder.Register<HealthModel>(Lifetime.Singleton);
            RegisterComponents(builder, bindings.Health);
            builder.Register<HealthFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<HardPointsFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<DeathReplicaFacade>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<RepairableFacade>(Lifetime.Singleton).AsImplementedInterfaces();
        }

        /// <summary>Lets the unit repair allies through <see cref="RepairService"/>. Needs <see cref="RegisterHealth"/> and <see cref="RegisterCombatModifiers"/>.</summary>
        public static void RegisterRepair(IContainerBuilder builder, EntityBindings bindings, RepairProfile profile)
        {
            builder.RegisterInstance(profile);
            RegisterComponent(builder, bindings.RepairRange);
            builder.Register<RepairSourceFacade>(Lifetime.Singleton).AsImplementedInterfaces();
        }

        public static void RegisterRadar(IContainerBuilder builder, EntityBindings bindings)
        {
            builder.Register<RadarModel>(Lifetime.Singleton).AsSelf().AsImplementedInterfaces();
            RegisterComponents(builder, bindings.Radar);
        }

        public static void RegisterWeapons(IContainerBuilder builder, EntityBindings bindings, ShipClass shipClass)
        {
            builder.RegisterInstance(shipClass);
            // Each entity gets its own copy of the accuracy table, as before.
            builder.Register(resolver => new WeaponModel(resolver.Resolve<DamageMatrixData>().CopyAccuracy()),
                Lifetime.Singleton);
            RegisterComponents(builder, bindings.Weapons);
            builder.Register<WeaponTargetReplicaFacade>(Lifetime.Singleton).AsImplementedInterfaces();
        }

        /// <summary>Ship Lit units only: also draws ion stun electricity on the hull. Needs <see cref="RegisterHighlight"/>.</summary>
        public static void RegisterCombatModifiers(IContainerBuilder builder)
        {
            builder.Register<CombatModifiers>(Lifetime.Singleton);
            builder.Register<UnitIonStunSync>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<ResearchCombatModifier>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<CombatModifiersFacade>(Lifetime.Singleton).AsImplementedInterfaces();
        }

        public static void RegisterStationaryCombat(IContainerBuilder builder)
        {
            builder.Register<StationaryAttackFacade>(Lifetime.Singleton).AsImplementedInterfaces();
        }

        public static void RegisterFog(IContainerBuilder builder, EntityBindings bindings, bool isHiddenByLocalFog)
        {
            if (isHiddenByLocalFog) RegisterComponents(builder, bindings.FogVisibility);
            else builder.Register<VisibleFogFacade>(Lifetime.Singleton).AsImplementedInterfaces();
        }

        public static void RegisterStructureVision(IContainerBuilder builder)
        {
            builder.Register<StructureVisionSource>(Lifetime.Singleton).AsImplementedInterfaces();
            builder.Register<SpawnBlockerSource>(Lifetime.Singleton).AsImplementedInterfaces();
        }

        public static void RegisterComponents<T>(IContainerBuilder builder, T[] components) where T : MonoBehaviour
        {
            foreach (T component in components) RegisterComponent(builder, component);
        }

        public static void RegisterComponent<T>(IContainerBuilder builder, T component) where T : MonoBehaviour
        {
            Type[] contracts = component.GetType().GetInterfaces();
            if (component is IMonoComponent)
                contracts = contracts.Where(contract => contract != typeof(IOrderedDisposable) &&
                    contract != typeof(ILateDisposable) && contract != typeof(IDisposable)).ToArray();
            builder.RegisterComponent(component).AsSelf().As(contracts);
        }
    }
}
