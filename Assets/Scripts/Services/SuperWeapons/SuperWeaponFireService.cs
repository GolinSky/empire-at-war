using System;
using System.Collections.Generic;
using EmpireAtWar.Components.AttackComponent;
using EmpireAtWar.Entities.Units;
using EmpireAtWar.Models.Players;
using EmpireAtWar.Components.Combat;
using EmpireAtWar.Components.Weapon;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.BaseEntity.EntityFacades;
using EmpireAtWar.Entities.SuperWeapons;
using EmpireAtWar.Models.Health;
using EmpireAtWar.Models.Factions;
using EmpireAtWar.Services.Audio;
using EmpireAtWar.Services.Player;
using EmpireAtWar.Services.UnitExplosion;
using EmpireAtWar.ViewComponents.Weapon;
using UnityEngine;
using VContainer;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Utils;

namespace EmpireAtWar.Services.SuperWeapons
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
        private readonly ImpactEffectPresenter _impactPresenter;
        private readonly BoltFlightBatch _boltFlights;
        private readonly IAudioService _audioService;
        private readonly ShipSfxData _sfxData;
        private readonly AudioSource _weaponSource;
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
            ImpactEffectPresenter impactPresenter, BoltFlightBatch boltFlights, IAudioService audioService,
            ShipSfxData sfxData, ShipSfxSources sfxSources)
        {
            _boltFlights = boltFlights;
            _relations = relations;
            _players = players;
            _data = data;
            _impactPresenter = impactPresenter;
            _entities = entities;
            _origin = origin;
            _audioService = audioService;
            _sfxData = sfxData;
            _weaponSource = Object.Instantiate(sfxSources.Sfx[0]);
            _weaponSource.volume = 1f;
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
            if (_weaponSource != null)
            {
                if (Application.isPlaying) Object.Destroy(_weaponSource.gameObject);
                else Object.DestroyImmediate(_weaponSource.gameObject);
            }
        }

        public bool CanTarget(PlayerId owner, IEntity target)
        {
            return target != null && _relations.IsHostile(owner, target.Owner) &&
                   !target.HealthModel.IsDestroyed && target.HealthModel.HasUnits &&
                   !target.HealthModel.ShipClass.IsStrikecraft() &&
                   target.TryGetFacade(out IHealthFacade _);
        }

        public void Fire(PlayerId issuer, SuperWeaponType type, IEntity target)
        {
            Vector3 targetPosition = target.GetFacade<IEntityTransformFacade>().Transform.position;
            Vector3 originPosition = _origin.GetFirePosition(targetPosition);
            GameObject origin = new GameObject($"{type}Origin");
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
            if (salvo.Target.HealthModel.IsDestroyed)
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
            _audioService.PlayOneShot(_weaponSource, sound.GetClip(), sound.Volume);
            Transform target = salvo.Target.GetFacade<IEntityTransformFacade>().Transform;
            float damage = profile.GetDamage(salvo.ResearchTier);
            float travelTime;
            // Bolt prefabs (Hypervelocity slug) fly in the shared bolt batch; other shots are one-off objects.
            if (profile.Weapon.ShotPrefab is BoltShot bolt)
            {
                travelTime = _boltFlights.Launch(bolt, profile.Weapon, salvo.Origin, target, target, Vector3.zero,
                    salvo.Target.HealthModel, _impactPresenter, damage, profile.ImpactSize, true, null, 0f);
            }
            else
            {
                ShotEffect shot = Object.Instantiate(profile.Weapon.ShotPrefab);
                shot.PrepareImpact(_impactPresenter, salvo.Target.HealthModel, profile.Weapon.DamageType, damage,
                    profile.ImpactSize, true);
                travelTime = shot.Fire(salvo.Origin, target, target, Vector3.zero, profile.Weapon);
                shot.RetireAfterCompletion();
            }
            salvo.ImpactTimes.Add(travelTime);
            salvo.ShotsFired++;
        }

        private void ApplyHit(SuperWeaponSalvo salvo)
        {
            SuperWeaponProfile profile = salvo.Profile;
            IEntity target = salvo.Target;
            if (target.HealthModel.IsDestroyed) return;

            Vector3 impactPosition = target.GetFacade<IEntityTransformFacade>().Transform.position;
            ApplyDamage(target, profile.GetDamage(salvo.ResearchTier), profile);
            // One orbital-hit explosion sized to the target's hull, on the salvo's last impact only; a killing hit plays
            // the destruction explosion instead.
            if (salvo.Type != SuperWeaponType.IonCannon && salvo.IsComplete && !target.HealthModel.IsDestroyed)
            {
                target.GetFacade<IUnitExplosionFacade>().PlayExplosion(UnitExplosionKind.OrbitalHit);
            }

            if (!target.HealthModel.IsDestroyed && profile.StunDuration > 0f &&
                target.TryGetFacade(out ICombatModifiersFacade combat))
            {
                ApplyStun(target, combat.Modifiers, profile);
            }

            if (profile.AreaDamage > 0f)
            {
                ApplyAreaDamage(target, impactPosition, profile, profile.GetAreaDamage(salvo.ResearchTier));
            }
        }

        private void ApplyAreaDamage(IEntity target, Vector3 center, SuperWeaponProfile profile, float areaDamage)
        {
            // Damage can release entities, so the locator must not be enumerated while it is applied.
            _areaTargets.Clear();
            foreach (IEntity entity in _entities.Entities)
            {
                // The blast hits the target's whole team, never the shooter's side.
                if (entity == target || !_relations.IsAllied(entity.Owner, target.Owner) ||
                    entity.HealthModel.IsDestroyed || !entity.HealthModel.HasUnits ||
                    PlanarGeometry.Distance(center, entity.GetFacade<IEntityTransformFacade>().Transform.position) > profile.AreaRadius)
                    continue;
                _areaTargets.Add(entity);
            }

            foreach (IEntity entity in _areaTargets)
            {
                if (!entity.HealthModel.IsDestroyed) ApplyDamage(entity, areaDamage, profile);
            }
        }

        private void ApplyDamage(IEntity entity, float damage, SuperWeaponProfile profile)
        {
            if (!entity.TryGetFacade(out IHealthFacade health)) return;
            if (IsStunned(entity)) damage *= profile.StunnedTargetDamageMultiplier;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            IHealthModelObserver target = entity.HealthModel;
            float shields = target.Shields, hull = target.Hull;
#endif
            health.ApplyDamage(damage, profile.Weapon.DamageType, PickHardPoint(entity.HealthModel));
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (target.ShipClass == ShipClass.Dreadnought && entity.TryGetFacade(out IUnitTypeFacade type))
                BattleTelemetry.RecordDreadnoughtHit(entity.Id, type.UnitTypeId.ToString(),
                    $"SuperWeapon:{profile.Weapon.WeaponType}", profile.Weapon.DamageType, damage,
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
