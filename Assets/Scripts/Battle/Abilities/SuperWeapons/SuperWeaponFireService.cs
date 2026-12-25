using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;
using EmpireAtWar.Core;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Audio;
using EmpireAtWar.Platform.Diagnostics;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>
    /// Fires superweapons from the scene's origin (the planet): plays each shot of the salvo, applies its damage on impact,
    /// then the area damage and the disable effect of the weapon.
    /// </summary>
    public sealed class SuperWeaponFireService : ISuperWeaponFireService, ITickable, ILateDisposable
    {
        private readonly IPlayerRelations _relations;
        private readonly IPlayerRegistry _players;
        private readonly IEntityLocator _entities;
        private readonly ISuperWeaponOrigin _origin;

        private readonly SuperWeaponData _data;
        private readonly ImpactEffects _impactPresenter;
        private readonly BoltFlightBatch _boltFlights;
        private readonly AbilityEffectPool _effects;
        private readonly IWorldSfxService _worldSfx;
        private readonly ShipSfxData _sfxData;
        private readonly List<SuperWeaponSalvo> _salvos = new List<SuperWeaponSalvo>();
        private readonly List<SuperWeaponStun> _stuns = new List<SuperWeaponStun>();
        private readonly List<IEntity> _areaTargets = new List<IEntity>();

        public event Action<PlayerId, SuperWeaponType, IEntity> Fired;

        public IReadOnlyList<SuperWeaponSalvo> Salvos => _salvos;
        public IReadOnlyList<SuperWeaponStun> Stuns => _stuns;

        public void RestoreSalvo(SuperWeaponSalvo salvo) => _salvos.Add(salvo);

        /// <summary>
        /// Host AI takeover rebuilt these entities under the same ids: salvos in flight and running stuns follow the
        /// new entities (the old ones' modifiers went with them).
        /// </summary>
        public void RetargetRebuilt(ICollection<long> rebuiltIds)
        {
            for (int i = 0; i < _salvos.Count; i++)
            {
                SuperWeaponSalvo salvo = _salvos[i];
                if (!rebuiltIds.Contains(salvo.Target.Id)) continue;
                SuperWeaponSalvo moved = new SuperWeaponSalvo(salvo.Type, _entities.GetEntity(salvo.Target.Id),
                    salvo.Profile, salvo.Origin) {
                    ShotsFired = salvo.ShotsFired, NextShotTime = salvo.NextShotTime, ResearchTier = salvo.ResearchTier
                };
                moved.ImpactTimes.AddRange(salvo.ImpactTimes);
                _salvos[i] = moved;
            }

            for (int i = _stuns.Count - 1; i >= 0; i--)
            {
                SuperWeaponStun stun = _stuns[i];
                if (!rebuiltIds.Contains(stun.Target.Id)) continue;
                _stuns.RemoveAt(i);
                IEntity target = _entities.GetEntity(stun.Target.Id);
                RestoreStun(new SuperWeaponStun(target, target.GetFacade<ICombatModifiersFacade>().Modifiers,
                    stun.Modifier, stun.TimeLeft));
            }
        }

        public void RestoreStun(SuperWeaponStun stun)
        {
            stun.Applied = stun.Modifiers.Add(stun.Modifier);
            stun.Modifiers.SetIonDisabled(true);
            _stuns.Add(stun);
        }

        public SuperWeaponFireService(IEntityLocator entities, ISuperWeaponOrigin origin,
            IPlayerRelations relations, IPlayerRegistry players, SuperWeaponData data,
            ImpactEffects impactPresenter, BoltFlightBatch boltFlights, IWorldSfxService worldSfx,
            ShipSfxData sfxData, AbilityEffectPool effects)
        {
            _effects = effects;
            _boltFlights = boltFlights;
            _relations = relations;
            _players = players;
            _data = data;
            _impactPresenter = impactPresenter;
            _entities = entities;
            _origin = origin;
            _worldSfx = worldSfx;
            _sfxData = sfxData;
        }

        public void LateDispose()
        {
            foreach (SuperWeaponSalvo salvo in _salvos)
            {
                // Scene unload can destroy the origin before the service is disposed.
                if (salvo.Origin != null) Object.Destroy(salvo.Origin.gameObject);
            }

            _salvos.Clear();
            foreach (SuperWeaponStun stun in _stuns)
            {
                stun.Modifiers.Remove(stun.Applied);
                stun.Modifiers.SetIonDisabled(false);
            }
            _stuns.Clear();
        }

        public bool CanTarget(PlayerId owner, IEntity target)
        {
            return target != null && _relations.IsHostile(owner, target.Owner) &&
                   !target.Status.IsDestroyed && target.Status.HasUnits &&
                   !target.Status.ShipClass.IsStrikecraft() &&
                   target.TryGetFacade(out IDamageableFacade _);
        }

        public void Fire(PlayerId issuer, SuperWeaponType type, IEntity target)
        {
            Vector3 targetPosition = target.GetFacade<IEntityTransformFacade>().Transform.position;
            Vector3 originPosition = _origin.GetFirePosition(targetPosition);
            GameObject origin = new GameObject($"{SuperWeaponKeys.Get(type)}Origin");
            origin.transform.SetPositionAndRotation(originPosition,
                Quaternion.LookRotation(targetPosition - originPosition));
            _salvos.Add(new SuperWeaponSalvo(type, target, _data.GetProfile(type), origin.transform)
            {
                ResearchTier = _players.GetResearch(issuer).GetCompletedTiers(ResearchType.OrbitalWeapons)
            });
            Fired?.Invoke(issuer, type, target);
        }

        public void Tick()
        {
            float deltaTime = Time.deltaTime;
            for (int i = _salvos.Count - 1; i >= 0; i--)
            {
                SuperWeaponSalvo salvo = _salvos[i];
                AdvanceSalvo(salvo, deltaTime);
                if (!salvo.IsComplete) continue;
                Object.Destroy(salvo.Origin.gameObject);
                _salvos.RemoveAt(i);
            }

            for (int i = _stuns.Count - 1; i >= 0; i--)
            {
                SuperWeaponStun stun = _stuns[i];
                stun.TimeLeft -= deltaTime;
                if (stun.TimeLeft > 0f) continue;
                stun.Modifiers.Remove(stun.Applied);
                stun.Modifiers.SetIonDisabled(false);
                _stuns.RemoveAt(i);
            }
        }

        private void AdvanceSalvo(SuperWeaponSalvo salvo, float deltaTime)
        {
            List<float> impactTimes = salvo.ImpactTimes;
            for (int i = impactTimes.Count - 1; i >= 0; i--)
            {
                impactTimes[i] -= deltaTime;
                if (impactTimes[i] > 0f) continue;
                impactTimes.RemoveAt(i);
                ApplyHit(salvo);
            }

            int shotCount = salvo.Profile.Weapon.ShotsPerSalvo;
            if (salvo.ShotsFired >= shotCount) return;
            if (salvo.Target.Status.IsDestroyed)
            {
                salvo.ShotsFired = shotCount;
                return;
            }

            salvo.NextShotTime -= deltaTime;
            while (salvo.NextShotTime <= 0f && salvo.ShotsFired < shotCount)
            {
                FireShot(salvo);
                salvo.NextShotTime += salvo.Profile.Weapon.ShotInterval;
            }
        }

        private void FireShot(SuperWeaponSalvo salvo)
        {
            SuperWeaponProfile profile = salvo.Profile;
            SfxProfile sound = _sfxData.GetWeapon(profile.Weapon.WeaponType);
            Transform target = salvo.Target.GetFacade<IEntityTransformFacade>().Transform;
            // Heard at the target like other world sounds; a salvo keeps no issuer, so the target's owner gates vision.
            _worldSfx.TryPlayOneShot(salvo.Target.Owner, sound, target.position);
            float damage = profile.GetDamage(salvo.ResearchTier);
            WeaponProfile weapon = GetShotWeapon(profile, salvo.Origin.position, target.position);
            float travelTime;
            // Bolt prefabs (Hypervelocity slug) fly in the shared bolt batch; other shots are one-off objects.
            if (weapon.ShotPrefab is BoltShot bolt)
            {
                travelTime = _boltFlights.Launch(bolt, weapon, salvo.Origin, target, target, Vector3.zero,
                    salvo.Target.Health(), _impactPresenter, damage, profile.ImpactSize, true, null, 0f);
            }
            else
            {
                ShotEffect shot = _effects.Get(weapon.ShotPrefab);
                shot.PrepareImpact(_impactPresenter, salvo.Target.Health(), weapon.DamageType, damage,
                    profile.ImpactSize, true);
                travelTime = shot.Fire(salvo.Origin, target, target, Vector3.zero, weapon);
                _effects.ReturnOnCompletion(shot);
            }
            salvo.ImpactTimes.Add(travelTime);
            salvo.ShotsFired++;
        }

        /// <summary>
        /// The planet sits anywhere on the map, so a fixed projectile speed would make far strikes land many seconds
        /// late. A set flight time picks the speed that covers this shot's distance in that time.
        /// </summary>
        private static WeaponProfile GetShotWeapon(SuperWeaponProfile profile, Vector3 origin, Vector3 target)
        {
            if (profile.FlightSeconds <= 0f) return profile.Weapon;
            // Shots time their flight from the horizontal distance (ShotEffect.GetTravelTime).
            float distance = new Vector2(target.x - origin.x, target.z - origin.z).magnitude;
            return profile.Weapon.WithProjectileSpeed(Mathf.Max(distance, 1f) / profile.FlightSeconds);
        }

        private void ApplyHit(SuperWeaponSalvo salvo)
        {
            SuperWeaponProfile profile = salvo.Profile;
            IEntity target = salvo.Target;
            if (target.Status.IsDestroyed) return;

            Vector3 impactPosition = target.GetFacade<IEntityTransformFacade>().Transform.position;
            ApplyDamage(target, profile.GetDamage(salvo.ResearchTier), salvo);
            // One orbital-hit explosion sized to the target's hull, on the salvo's last impact only; a killing hit plays
            // the destruction explosion instead.
            if (!profile.HidesHitExplosion && salvo.IsComplete && !target.Status.IsDestroyed)
            {
                target.GetFacade<IUnitExplosionFacade>().PlayExplosion(UnitExplosionKind.OrbitalHit);
            }

            if (!target.Status.IsDestroyed && profile.StunDuration > 0f &&
                target.TryGetFacade(out ICombatModifiersFacade combat))
            {
                ApplyStun(target, combat.Modifiers, profile);
            }

            if (profile.AreaDamage > 0f)
            {
                ApplyAreaDamage(target, impactPosition, salvo);
            }
        }

        private void ApplyAreaDamage(IEntity target, Vector3 center, SuperWeaponSalvo salvo)
        {
            SuperWeaponProfile profile = salvo.Profile;
            float areaDamage = profile.GetAreaDamage(salvo.ResearchTier);
            // Damage can release entities, so the locator must not be enumerated while it is applied.
            _areaTargets.Clear();
            foreach (IEntity entity in _entities.Entities)
            {
                // The blast hits the target's whole team, never the shooter's side.
                if (entity == target || !_relations.IsAllied(entity.Owner, target.Owner) ||
                    entity.Status.IsDestroyed || !entity.Status.HasUnits ||
                    PlanarGeometry.Distance(center, entity.GetFacade<IEntityTransformFacade>().Transform.position) > profile.AreaRadius)
                    continue;
                _areaTargets.Add(entity);
            }

            foreach (IEntity entity in _areaTargets)
            {
                if (!entity.Status.IsDestroyed) ApplyDamage(entity, areaDamage, salvo);
            }
        }

        private void ApplyDamage(IEntity entity, float damage, SuperWeaponSalvo salvo)
        {
            if (!entity.TryGetFacade(out IDamageableFacade health)) return;
            SuperWeaponProfile profile = salvo.Profile;
            if (IsStunned(entity)) damage *= profile.StunnedTargetDamageMultiplier;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            IHealthModelObserver target = entity.Health();
            float shields = target.Shields, hull = target.Hull;
#endif
            health.ApplyDamage(damage, profile.Weapon.DamageType, PickHardPoint(entity.Health()));
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (target.ShipClass == ShipClass.Dreadnought && entity.TryGetFacade(out IUnitTypeFacade type))
                BattleTelemetry.RecordDreadnoughtHit(entity.Id, type.UnitTypeId.ToString(),
                    $"SuperWeapon:{SuperWeaponKeys.Get(salvo.Type)}", profile.Weapon.DamageType, damage,
                    shields - target.Shields, hull - target.Hull, target.Shields, target.Hull);
#endif
        }

        private bool IsStunned(IEntity entity)
        {
            foreach (SuperWeaponStun stun in _stuns)
            {
                if (stun.Target == entity) return true;
            }

            return false;
        }

        /// <summary>A random live hardpoint; once all are destroyed the wrecks still carry hull damage.</summary>
        private static int PickHardPoint(IHealthModelObserver health)
        {
            IReadOnlyList<IReadOnlyHardPointModel> hardPoints = health.HardPointModels;
            int liveCount = 0;
            foreach (IReadOnlyHardPointModel hardPoint in hardPoints)
            {
                if (!hardPoint.IsDestroyed) liveCount++;
            }

            if (liveCount == 0) return Random.Range(0, hardPoints.Count);

            int pick = Random.Range(0, liveCount);
            for (int i = 0; i < hardPoints.Count; i++)
            {
                if (hardPoints[i].IsDestroyed) continue;
                if (pick == 0) return i;
                pick--;
            }

            return 0;
        }

        private void ApplyStun(IEntity target, CombatModifiers modifiers, SuperWeaponProfile profile)
        {
            // A repeated hit refreshes the running disable instead of stacking it.
            foreach (SuperWeaponStun stun in _stuns)
            {
                if (stun.Modifiers != modifiers) continue;
                stun.TimeLeft = Mathf.Max(stun.TimeLeft, profile.StunDuration);
                return;
            }

            var started = new SuperWeaponStun(target, modifiers, profile.StunModifier, profile.StunDuration);
            started.Applied = modifiers.Add(profile.StunModifier);
            modifiers.SetIonDisabled(true);
            _stuns.Add(started);
        }
    }
}
