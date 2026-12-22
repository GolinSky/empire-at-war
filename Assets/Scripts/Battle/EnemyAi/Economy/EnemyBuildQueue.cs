using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Flow;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>The AI's paid builds, using the player's per-ID production pipelines.</summary>
    public sealed class EnemyBuildQueue
    {
        private readonly List<EnemyPendingBuild> _builds = new List<EnemyPendingBuild>();
        private readonly List<UnitRequest> _finished = new List<UnitRequest>();
        private readonly List<UnitRequest> _wave = new List<UnitRequest>();
        private readonly List<UnitRequest> _ships = new List<UnitRequest>();
        private readonly HashSet<string> _pipelineIds = new HashSet<string>();
        private readonly HashSet<string> _externalPipelines = new HashSet<string>();
        private readonly Dictionary<string, float> _remainingTime = new Dictionary<string, float>();
        private readonly Dictionary<ShipUnitRequest, float> _blockedSeconds = new Dictionary<ShipUnitRequest, float>();
        // Battle time each build was bought (or restored); read when it lands.
        private readonly Dictionary<UnitRequest, float> _addedAt = new Dictionary<UnitRequest, float>();

        public int Count => _builds.Count;
        public IReadOnlyList<EnemyPendingBuild> Builds => _builds;
        /// <summary>Released builds sit at the front of the queue.</summary>
        public bool HasReleasedBuilds => _builds.Count > 0 && _builds[0].IsReleased;

        /// <summary>
        /// The human queue rule: at most <paramref name="maxCount"/> of the ID in production, on at most
        /// <see cref="PurchaseLimits.MAX_ACTIVE_PIPELINES"/> pipelines. A completed build held for deployment or
        /// placement is the human's reserve pool, not the queue, so it counts against neither (D6).
        /// <paramref name="without"/>: the answer as if that queued build were cancelled first.
        /// </summary>
        public bool CanAdd(string requestId, int maxCount, UnitRequest without = null)
        {
            _pipelineIds.Clear();
            foreach (string id in _externalPipelines)
            {
                _pipelineIds.Add(id);
            }

            int queuedCount = _externalPipelines.Contains(requestId) ? 1 : 0;
            foreach (EnemyPendingBuild build in _builds)
            {
                if (build.TimeLeft <= 0f || ReferenceEquals(build.Request, without))
                {
                    continue;
                }

                _pipelineIds.Add(build.Request.Id);
                if (build.Request.Id == requestId)
                {
                    queuedCount++;
                }
            }

            return queuedCount < maxCount &&
                PurchaseLimits.HasPipelineFor(_pipelineIds.Contains(requestId), _pipelineIds.Count);
        }

        public void Add(UnitRequest request, float timeLeft)
        {
            _builds.Add(new EnemyPendingBuild(request, timeLeft));
            _addedAt.TryAdd(request, BattleClock.CurrentElapsed);
        }

        /// <summary>Battle seconds since <paramref name="request"/> was bought; 0 when it is not tracked.</summary>
        public float GetSecondsSincePurchase(UnitRequest request) =>
            _addedAt.TryGetValue(request, out float addedAt) ? Math.Max(0f, BattleClock.CurrentElapsed - addedAt) : 0f;

        /// <summary>The unit landed, was refunded or was lost: its purchase time is no longer needed.</summary>
        public void ForgetPurchase(UnitRequest request) => _addedAt.Remove(request);

        public void RetryShipDeployment(ShipUnitRequest request, float retryDelay)
        {
            var build = new EnemyPendingBuild(request, 0f) { DeploymentRetryIn = retryDelay };
            _builds.Add(build);
            _blockedSeconds.TryGetValue(request, out float blocked);
            _blockedSeconds[request] = blocked + retryDelay;
        }

        /// <summary>
        /// A completed reserve unit waits for live fleet capacity. Unlike a blocked arrival it gathers no blocked
        /// seconds, so it is never forced to land or refunded for the wait.
        /// </summary>
        public void HoldForCapacity(UnitRequest request, float retryDelay) =>
            _builds.Add(new EnemyPendingBuild(request, 0f) { DeploymentRetryIn = retryDelay });

        public void RetrySquadronDeployment(SquadronUnitRequest request, float retryDelay) =>
            _builds.Add(new EnemyPendingBuild(request, 0f) { DeploymentRetryIn = retryDelay });

        /// <summary>
        /// A unit of a released wave over the tick's spawn budget: to the front, behind the ones already there, so it
        /// lands next tick in landing order without waiting for a group again.
        /// </summary>
        public void ReleaseNextTick(UnitRequest request)
        {
            int index = 0;
            while (index < _builds.Count && _builds[index].IsReleased)
            {
                index++;
            }
            _builds.Insert(index, new EnemyPendingBuild(request, 0f) { IsReleased = true });
        }

        /// <summary>
        /// A paid structure (second station, platform, miner) with no placement point stays queued and tries again
        /// later, as a human's built structure waits in the reinforcement pool.
        /// </summary>
        public void RetryStructurePlacement(UnitRequest request, float retryDelay) =>
            _builds.Add(new EnemyPendingBuild(request, 0f) { DeploymentRetryIn = retryDelay });

        /// <summary>Seconds a completed ship has been held because its arrival area was blocked.</summary>
        public float GetDeploymentBlockedSeconds(ShipUnitRequest request) =>
            _blockedSeconds.TryGetValue(request, out float blocked) ? blocked : 0f;

        public void ClearDeploymentBlock(ShipUnitRequest request) => _blockedSeconds.Remove(request);

        public int CountHeldShips()
        {
            int count = 0;
            for (int i = 0; i < _builds.Count; i++)
            {
                if (_builds[i].TimeLeft <= 0f && _builds[i].Request is ShipUnitRequest)
                {
                    count++;
                }
            }
            return count;
        }

        /// <summary>Summed price of the finished ships still waiting to land.</summary>
        public float SumHeldShipValue()
        {
            float value = 0f;
            for (int i = 0; i < _builds.Count; i++)
            {
                if (_builds[i].TimeLeft <= 0f && _builds[i].Request is ShipUnitRequest)
                {
                    value += _builds[i].Request.FactionData.Price;
                }
            }
            return value;
        }

        /// <summary>Population of finished ships and squadrons still waiting to land.</summary>
        public int CountReadyCombatCapacity()
        {
            int capacity = 0;
            for (int i = 0; i < _builds.Count; i++)
            {
                UnitRequest request = _builds[i].Request;
                if (_builds[i].TimeLeft <= 0f && PurchaseLimits.UsesCapacity(request))
                {
                    capacity += request.FactionData.UnitCapacity;
                }
            }
            return capacity;
        }

        public float GetRemainingTime(string requestId)
        {
            float remaining = 0f;
            foreach (EnemyPendingBuild build in _builds)
            {
                if (build.Request.Id == requestId)
                {
                    remaining += build.TimeLeft;
                }
            }

            return remaining;
        }

        /// <summary>Builds of the ID still in production or waiting for it (completed, held ships excluded).</summary>
        public int CountUnfinished(string requestId)
        {
            int count = 0;
            foreach (EnemyPendingBuild build in _builds)
            {
                if (build.Request.Id == requestId && build.TimeLeft > 0f)
                {
                    count++;
                }
            }

            return count;
        }

        public void ReserveExternalPipeline(string requestId) => _externalPipelines.Add(requestId);

        public void ReleaseExternalPipeline(string requestId) => _externalPipelines.Remove(requestId);

        /// <summary>Builds each ID in FIFO order; different IDs advance in parallel.</summary>
        public void Advance(float deltaTime, Action<UnitRequest> complete, int minimumReadyCombatUnits = 0,
            float deploymentWaitLimit = float.PositiveInfinity, bool batchDeploymentRetries = false,
            Action<IReadOnlyList<UnitRequest>, int> deployWave = null,
            float maxBlockedHoldSeconds = float.PositiveInfinity, Comparison<UnitRequest> shipDeployOrder = null,
            int maxCombatSpawns = int.MaxValue)
        {
            if (deltaTime < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(deltaTime));
            }

            _finished.Clear();
            _wave.Clear();
            _remainingTime.Clear();
            int readyCombatUnits = 0;
            bool releaseReadyCombat = false;
            foreach (string id in _externalPipelines)
            {
                _remainingTime.Add(id, 0f);
            }

            for (int i = 0; i < _builds.Count;)
            {
                EnemyPendingBuild build = _builds[i];
                if (build.IsReleased)
                {
                    _finished.Add(build.Request);
                    _builds.RemoveAt(i);
                    continue;
                }
                bool isCombatUnit = IsCombatUnit(build.Request);
                float remaining = deltaTime;
                // A completed reinforcement stays paid and reserved without occupying a production lane.
                if (!isCombatUnit || build.TimeLeft > 0f)
                {
                    string id = build.Request.Id;
                    if (_remainingTime.TryGetValue(id, out float pipelineTime))
                    {
                        if (pipelineTime <= 0f)
                        {
                            i++;
                            continue;
                        }
                        remaining = pipelineTime;
                    }
                    // Older saves may contain more pipelines than new purchases allow.
                    else if (_remainingTime.Count >= PurchaseLimits.MAX_ACTIVE_PIPELINES)
                    {
                        i++;
                        continue;
                    }

                    float elapsed = Math.Min(build.TimeLeft, remaining);
                    build.Advance(elapsed);
                    remaining -= elapsed;
                    _remainingTime[id] = remaining;
                }

                if (build.TimeLeft > 0f)
                {
                    i++;
                    continue;
                }
                float retryElapsed = Math.Min(remaining, build.DeploymentRetryIn);
                build.DeploymentRetryIn -= retryElapsed;
                remaining -= retryElapsed;
                if (build.DeploymentRetryIn > 0f)
                {
                    i++;
                    continue;
                }
                if (minimumReadyCombatUnits > 0 && isCombatUnit &&
                    (batchDeploymentRetries || !(build.Request is ShipUnitRequest ship && _blockedSeconds.ContainsKey(ship))))
                {
                    build.WaitForDeployment(remaining);
                    readyCombatUnits++;
                    releaseReadyCombat |= build.DeploymentWait >= deploymentWaitLimit ||
                        build.Request is ShipUnitRequest blockedShip &&
                        _blockedSeconds.TryGetValue(blockedShip, out float blockedSeconds) &&
                        blockedSeconds >= maxBlockedHoldSeconds;
                    i++;
                    continue;
                }

                _finished.Add(build.Request);
                _builds.RemoveAt(i);
            }

            if (readyCombatUnits > 0 && (readyCombatUnits >= minimumReadyCombatUnits || releaseReadyCombat))
            {
                for (int i = 0; i < _builds.Count;)
                {
                    EnemyPendingBuild build = _builds[i];
                    if (IsCombatUnit(build.Request) && build.IsReadyForDeployment)
                    {
                        (deployWave == null ? _finished : _wave).Add(build.Request);
                        _builds.RemoveAt(i);
                    }
                    else
                    {
                        i++;
                    }
                }
            }

            if (shipDeployOrder != null)
            {
                OrderShips(_finished, shipDeployOrder);
                OrderShips(_wave, shipDeployOrder);
            }
            int combatSpawns = 0;
            for (int i = 0; i < _finished.Count; i++)
            {
                UnitRequest request = _finished[i];
                if (!IsCombatUnit(request))
                {
                    complete(request);
                    continue;
                }
                if (combatSpawns >= maxCombatSpawns)
                {
                    ReleaseNextTick(request);
                    continue;
                }
                // A unit that could not land is queued again (Retry*, HoldForCapacity) and spawned nothing.
                int queued = _builds.Count;
                complete(request);
                if (_builds.Count <= queued) combatSpawns++;
            }

            if (_wave.Count > 0)
            {
                deployWave(_wave, maxCombatSpawns - combatSpawns);
            }
        }

        /// <summary>Re-orders only the ship entries among themselves (stable); other requests keep their slots.</summary>
        private void OrderShips(List<UnitRequest> requests, Comparison<UnitRequest> order)
        {
            _ships.Clear();
            foreach (UnitRequest request in requests)
            {
                if (request is ShipUnitRequest)
                {
                    _ships.Add(request);
                }
            }

            if (_ships.Count < 2)
            {
                return;
            }

            for (int i = 1; i < _ships.Count; i++)
            {
                UnitRequest ship = _ships[i];
                int j = i - 1;
                for (; j >= 0 && order(_ships[j], ship) > 0; j--)
                {
                    _ships[j + 1] = _ships[j];
                }

                _ships[j + 1] = ship;
            }
            int next = 0;
            for (int i = 0; i < requests.Count; i++)
            {
                if (requests[i] is ShipUnitRequest)
                {
                    requests[i] = _ships[next++];
                }
            }
        }

        private static bool IsCombatUnit(UnitRequest request) =>
            request is ShipUnitRequest or SquadronUnitRequest;

        public void RemoveAll(Predicate<UnitRequest> match) => _builds.RemoveAll(build => match(build.Request));

        public void Clear()
        {
            _builds.Clear();
            _blockedSeconds.Clear();
            _addedAt.Clear();
            _externalPipelines.Clear();
        }
    }
}
