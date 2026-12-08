using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>Every station, and the units it launches, faces the map center where the players meet.
    /// A landing unit faces the fight beside it: the center of the hostile ships its team sees within
    /// <see cref="LANDING_FACING_RADIUS"/>, each ship counted once. With none there it faces one designated enemy
    /// spawn: the hostile station nearest to the owner's own.</summary>
    public sealed class SpawnFacingService : ISpawnFacing
    {
        /// <summary>Visible hostile ships this close to a landing point turn its heading (the AI's local engagement radius).</summary>
        public const float LANDING_FACING_RADIUS = 1000f;
        /// <summary>A hostile center this close to the landing point gives no heading.</summary>
        private const float MIN_FACING_DISTANCE = 1f;

        private readonly Dictionary<PlayerId, Quaternion> _rotations = new Dictionary<PlayerId, Quaternion>();
        private readonly Dictionary<PlayerId, Vector3> _enemySpawns = new Dictionary<PlayerId, Vector3>();
        // Reused: the player's preview asks every frame while dragging.
        private readonly List<IEntity> _hostiles = new List<IEntity>();
        private readonly IMapModelObserver _mapModel;
        private readonly IPlayerRoster _roster;
        private readonly ITeamContacts _teamContacts;

        // The map loads after binding, so each rotation is derived on its first request.
        public SpawnFacingService(IMapModelObserver mapModel, IPlayerRoster roster, ITeamContacts teamContacts)
        {
            _mapModel = mapModel;
            _roster = roster;
            _teamContacts = teamContacts;
        }

        public Quaternion GetLandingFacing(PlayerId owner, Vector3 position) =>
            TryGetHostileCenter(owner, position, out Vector3 center)
                ? Quaternion.LookRotation(Flat(center - position), Vector3.up)
                : GetEnemyFacing(owner, position);

        public bool TryGetHostileCenter(PlayerId owner, Vector3 position, out Vector3 center)
        {
            _hostiles.Clear();
            _teamContacts.FillVisibleHostiles(owner, position, LANDING_FACING_RADIUS, _hostiles);
            Vector3 sum = Vector3.zero;
            int count = 0;
            foreach (IEntity hostile in _hostiles)
            {
                if (!hostile.TryGetFacade(out IUnitTypeFacade unit) || !unit.UnitTypeId.IsShip)
                {
                    continue;
                }

                sum += hostile.GetFacade<IEntityTransformFacade>().Transform.position;
                count++;
            }
            _hostiles.Clear();

            center = count == 0 ? default : sum / count;
            return count > 0 && Flat(center - position).sqrMagnitude > MIN_FACING_DISTANCE * MIN_FACING_DISTANCE;
        }

        private static Vector3 Flat(Vector3 direction)
        {
            direction.y = 0f;
            return direction;
        }

        public Quaternion GetEnemyFacing(PlayerId owner, Vector3 position)
        {
            // A spawn chosen once never switches, even after that station falls.
            if (!_enemySpawns.TryGetValue(owner, out Vector3 enemySpawn))
            {
                if (!TryFindNearestEnemySpawn(owner, out enemySpawn))
                {
                    return GetRotation(owner);
                }

                _enemySpawns.Add(owner, enemySpawn);
            }

            Vector3 toEnemy = enemySpawn - position;
            toEnemy.y = 0f;
            return toEnemy.sqrMagnitude <= Mathf.Epsilon
                ? GetRotation(owner)
                : Quaternion.LookRotation(toEnemy, Vector3.up);
        }

        private bool TryFindNearestEnemySpawn(PlayerId owner, out Vector3 enemySpawn)
        {
            Vector3 ownSpawn = _mapModel.GetStationPosition(owner);
            float bestDistance = float.MaxValue;
            enemySpawn = default;
            foreach (PlayerSlot player in _roster.Players)
            {
                if (!_roster.IsHostile(owner, player.Id)) continue;
                Vector3 spawn = _mapModel.GetStationPosition(player.Id);
                float distance = (spawn - ownSpawn).sqrMagnitude;
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                enemySpawn = spawn;
            }

            return bestDistance < float.MaxValue;
        }

        public Quaternion GetRotation(PlayerId owner)
        {
            if (_rotations.TryGetValue(owner, out Quaternion rotation))
            {
                return rotation;
            }

            Vector3 center = new Vector3(
                (_mapModel.SizeRange.Min.x + _mapModel.SizeRange.Max.x) * 0.5f,
                0f,
                (_mapModel.SizeRange.Min.y + _mapModel.SizeRange.Max.y) * 0.5f);
            Vector3 toCenter = center - _mapModel.GetStationPosition(owner);
            toCenter.y = 0f;
            if (toCenter.sqrMagnitude <= Mathf.Epsilon)
            {
                throw new InvalidOperationException($"The station of {owner} sits on the map center.");
            }

            rotation = Quaternion.LookRotation(toCenter, Vector3.up);
            _rotations.Add(owner, rotation);
            return rotation;
        }
    }
}
