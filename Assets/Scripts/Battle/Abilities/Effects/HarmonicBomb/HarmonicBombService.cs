using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Lifecycle;
using UnityEngine;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>
    /// Seismic Charges: a fuse, then a wave whose front (read from the view's shockwave) damages each hostile
    /// fighter and ship once as it reaches them, up to the blast radius.
    /// </summary>
    public sealed class HarmonicBombService : ITickable, ILateDisposable
    {
        // Hit-set member id for a ship or station, which takes one hit per bomb.
        private const int SHIP_MEMBER_ID = -1;

        private sealed class Bomb
        {
            public PlayerId Owner;
            public Vector3 Position;
            public float Fuse;
            // Seconds since detonation; negative while the fuse runs.
            public float WaveAge;
            public float PreviousFront;
            public readonly HashSet<(long EntityId, int MemberId, int Generation)> Hit = new();
            public float Radius;
            public float Damage;
            public float FighterDamageMultiplier;
            public float ShipDamage;
            public float EdgeDamageFraction;
            public DamageType DamageType;
            public HarmonicBombVfx Marker;
        }

        private readonly IEntityLocator _entities;
        private readonly IPlayerRelations _relations;
        private readonly IVisionService _vision;
        private readonly HarmonicBombEffects _effects;
        private readonly List<Bomb> _bombs = new();
        private readonly Stack<Bomb> _idleBombs = new();
        private readonly List<(IEntity Entity, IDamageableFacade Health, IHardPointTarget Member, int Generation, int Id, float Damage)> _hits = new();
        // Drop-point search scratch: visible hostile fighters in reach and their weight.
        private readonly List<(Vector3 Position, float Weight)> _targets = new();

        public HarmonicBombService(IEntityLocator entities, IPlayerRelations relations, IVisionService vision,
            HarmonicBombEffects effects)
        {
            _entities = entities;
            _relations = relations;
            _vision = vision;
            _effects = effects;
        }

        public void Drop(PlayerId owner, Vector3 position, float fuse, HarmonicBombSettings settings)
        {
            Bomb bomb = _idleBombs.Count > 0 ? _idleBombs.Pop() : new Bomb();
            bomb.Owner = owner;
            bomb.Position = position;
            bomb.Fuse = fuse;
            bomb.WaveAge = -1f;
            bomb.PreviousFront = -1f;
            bomb.Hit.Clear();
            bomb.Radius = settings.Radius;
            bomb.Damage = settings.Damage;
            bomb.FighterDamageMultiplier = settings.FighterDamageMultiplier;
            bomb.ShipDamage = settings.ShipDamage;
            bomb.EdgeDamageFraction = settings.EdgeDamageFraction;
            bomb.DamageType = settings.DamageType;
            bomb.Marker = _effects.Drop(position, fuse, bomb.Radius, settings.ViewPrefab);
            _bombs.Add(bomb);
        }

        /// <summary>
        /// The drop point, at most <see cref="HarmonicBombSettings.DropRange"/> from the caster, whose blast covers the
        /// most visible hostile fighters, bombers weighted by <see cref="HarmonicBombSettings.BomberWeight"/>.
        /// Returns how many fighters it covers; with none, the point is the caster's position.
        /// </summary>
        public int FindDropPoint(PlayerId owner, Vector3 casterPosition, HarmonicBombSettings settings,
            out Vector3 point)
        {
            point = casterPosition;
            float radius = settings.Radius;
            float dropRange = settings.DropRange;
            float reach = dropRange + radius;
            _targets.Clear();
            foreach (IEntity entity in _entities.Entities)
            {
                if (!_relations.IsHostile(owner, entity.Owner) || entity.Status.IsDestroyed ||
                    !entity.TryGetFacade(out ISquadronMembersFacade squadron) || entity.IsCloaked()) continue;
                float weight = entity.Status.ShipClass == ShipClass.Bomber ? settings.BomberWeight : 1f;
                IReadOnlyList<IHardPointTarget> members = squadron.Members;
                for (int i = 0; i < members.Count; i++)
                {
                    IHardPointTarget member = members[i];
                    if (member.IsDestroyed) continue;
                    Vector3 memberPosition = member.Position;
                    if ((memberPosition - casterPosition).sqrMagnitude > reach * reach ||
                        !_vision.IsVisible(owner, memberPosition)) continue;
                    _targets.Add((memberPosition, weight));
                }
            }

            int bestCount = 0;
            float bestScore = 0f;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < _targets.Count; i++)
            {
                // Center on a fighter, then on the weighted middle of what that blast covers.
                Vector3 candidate = ClampToRange(casterPosition, _targets[i].Position, dropRange);
                Cover(candidate, radius, out Vector3 centroid, out _, out _);
                candidate = ClampToRange(casterPosition, centroid, dropRange);
                Cover(candidate, radius, out _, out float score, out int count);
                float distance = (candidate - casterPosition).sqrMagnitude;
                if (score < bestScore || Mathf.Approximately(score, bestScore) &&
                    (count < bestCount || count == bestCount && distance >= bestDistance)) continue;
                bestScore = score;
                bestCount = count;
                bestDistance = distance;
                point = candidate;
            }
            _targets.Clear();
            return bestCount;
        }

        private void Cover(Vector3 center, float radius, out Vector3 centroid, out float score, out int count)
        {
            Vector3 sum = Vector3.zero;
            score = 0f;
            count = 0;
            for (int i = 0; i < _targets.Count; i++)
            {
                (Vector3 position, float weight) = _targets[i];
                if ((position - center).sqrMagnitude > radius * radius) continue;
                sum += position * weight;
                score += weight;
                count++;
            }
            centroid = score > 0f ? sum / score : center;
        }

        private static Vector3 ClampToRange(Vector3 origin, Vector3 position, float range) =>
            origin + Vector3.ClampMagnitude(position - origin, range);

        public void Tick() => Advance(Time.deltaTime);

        public void Advance(float deltaTime)
        {
            for (int i = _bombs.Count - 1; i >= 0; i--)
            {
                Bomb bomb = _bombs[i];
                if (bomb.WaveAge < 0f)
                {
                    bomb.Fuse -= deltaTime;
                    if (bomb.Fuse > 0f) continue;
                    // Time left over past the fuse already counts toward the wave.
                    bomb.WaveAge = -bomb.Fuse;
                    _effects.Detonate(bomb.Marker, bomb.Radius, bomb.Owner, bomb.Position);
                }
                else
                {
                    bomb.WaveAge += deltaTime;
                }

                HarmonicBombVfx marker = bomb.Marker;
                float front = Mathf.Min(marker.WaveRadiusAt(bomb.WaveAge, bomb.Radius), bomb.Radius);
                bool isDone = front >= bomb.Radius || bomb.WaveAge >= marker.WaveDuration;
                if (isDone)
                {
                    _bombs.RemoveAt(i);
                    bomb.Marker = null;
                    _idleBombs.Push(bomb);
                }
                ApplyWaveBand(bomb, front);
            }
        }

        // Damages each hostile target the front crossed since the last tick, once per bomb.
        private void ApplyWaveBand(Bomb bomb, float front)
        {
            float previous = bomb.PreviousFront;
            // Advance the front and mark targets hit before any damage callback can throw, so nothing is dealt twice.
            bomb.PreviousFront = front;
            // A damage callback that threw on the last band left its hits here; never replay them.
            _hits.Clear();
            // Snapshot before damage callbacks can remove or pool entities and their members.
            foreach (IEntity entity in _entities.Entities)
            {
                if (!_relations.IsHostile(bomb.Owner, entity.Owner) || entity.Status.IsDestroyed ||
                    !entity.Status.HasUnits || !entity.TryGetFacade(out IDamageableFacade health)) continue;
                if (entity.TryGetFacade(out ISquadronMembersFacade squadron))
                {
                    foreach (IHardPointTarget member in squadron.Members)
                    {
                        float distance = (member.Position - bomb.Position).magnitude;
                        if (member.IsDestroyed || !IsInBand(distance, previous, front) ||
                            !bomb.Hit.Add((entity.Id, member.Id, member.Generation))) continue;
                        _hits.Add((entity, health, member, member.Generation, member.Id,
                            bomb.Damage * bomb.FighterDamageMultiplier * Falloff(bomb, distance)));
                    }
                }
                else
                {
                    // The front reaches a ship when it touches the hull footprint, not the center.
                    float centerDistance = Vector3.Distance(
                        entity.GetFacade<IEntityTransformFacade>().Transform.position, bomb.Position);
                    float hullDistance = Mathf.Max(0f, centerDistance - ShipAbilityRange.FootprintRadius(entity));
                    if (!IsInBand(hullDistance, previous, front) || !bomb.Hit.Add((entity.Id, SHIP_MEMBER_ID, 0)))
                        continue;
                    IReadOnlyList<IReadOnlyHardPointModel> hardPoints = entity.Health().HardPointModels;
                    int id = 0;
                    for (int i = 0; i < hardPoints.Count; i++)
                    {
                        if (hardPoints[i].IsDestroyed) continue;
                        id = i;
                        break;
                    }
                    _hits.Add((entity, health, null, 0, id, bomb.ShipDamage * Falloff(bomb, hullDistance)));
                }
            }

            foreach (var hit in _hits)
            {
                if (!_entities.TryGetEntity(hit.Entity.Id, out IEntity current) || current != hit.Entity ||
                    current.Status.IsDestroyed) continue;
                if (hit.Member != null &&
                    (hit.Member.IsDestroyed || hit.Member.Generation != hit.Generation ||
                     current.GetFacade<ISquadronMembersFacade>().Members[hit.Id] != hit.Member)) continue;
                hit.Health.ApplyDamage(hit.Damage, bomb.DamageType, hit.Id);
            }
            _hits.Clear();
        }

        // Full damage at the center, falling in a straight line to the edge fraction at the radius.
        private static float Falloff(Bomb bomb, float distance) =>
            Mathf.Lerp(1f, bomb.EdgeDamageFraction, distance / bomb.Radius);

        // The band (previous, front]; a negative previous front means the wave has just formed and includes distance 0.
        private static bool IsInBand(float distance, float previous, float front) =>
            distance <= front && distance > previous;

        public void Clear()
        {
            _bombs.Clear();
            _idleBombs.Clear();
            _hits.Clear();
            _effects.Clear();
        }

        public void LateDispose() => Clear();
    }
}
