using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Platform.Diagnostics;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    /// <summary>
    /// The squadrons a hangar has out: tracks each until it is released, frees its bay, and saves or restores them.
    /// </summary>
    public sealed class HangarAirWing : IHangarAirWingFacade, IHangarSaveFacade
    {
        private readonly HangarModel _model;
        private readonly IHangarData _data;
        private readonly PlayerId _owner;
        private readonly long _carrierId;
        private readonly List<(ISquadronFacade Squadron, int Bay, Action Handler)> _launched =
            new List<(ISquadronFacade Squadron, int Bay, Action Handler)>();

        private bool _isReleased;

        public HangarAirWing(HangarModel model, IHangarData data, PlayerId owner, long entityId)
        {
            _model = model;
            _data = data;
            _owner = owner;
            _carrierId = entityId;
        }

        public bool CanLaunch => !_isReleased && _model.IsOperational;

        public int LaunchedCount => _launched.Count;

        public int PendingLaunchCount => _isReleased ? 0 : _model.PendingLaunchCount;

        public ISquadronFacade GetLaunched(int index) => _launched[index].Squadron;

        public HangarSave Capture()
        {
            int[] reserve = new int[_model.BayCount];
            for (int i = 0; i < reserve.Length; i++)
            {
                reserve[i] = _model.GetReserve(i);
            }

            LaunchedSquadronSave[] launched = new LaunchedSquadronSave[_launched.Count];
            for (int i = 0; i < launched.Length; i++)
            {
                launched[i] = LaunchedSquadronSave.Create(_launched[i].Squadron.EntityId, _launched[i].Bay);
            }

            var bays = new HangarBaySave[_data.HangarBays.Count];
            for (int i = 0; i < bays.Length; i++)
            {
                bays[i] = HangarBaySave.From(_data.HangarBays[i]);
            }

            return HangarSave.Create(reserve, _model.Cooldown, launched, bays);
        }

        /// <summary>Loads reserves and the launch timer, then takes back each launched squadron that was restored.</summary>
        public void Restore(HangarSave save, IReadOnlyDictionary<long, Squadron> squadrons)
        {
            _model.Restore(save.Reserve, save.Cooldown);
            foreach (LaunchedSquadronSave launched in save.Launched)
            {
                if (!squadrons.TryGetValue(launched.SquadronId, out Squadron squadron))
                    throw new InvalidOperationException($"Launched squadron {launched.SquadronId} was not restored.");
                _model.AdoptLaunched(launched.Bay);
                Track(squadron, launched.Bay);
            }
        }

        // Losing a bay's squadron frees the bay for a replacement.
        public void Track(ISquadronFacade squadron, int bay)
        {
            Action handler = null;
            handler = () =>
            {
                squadron.Released -= handler;
                _launched.Remove((squadron, bay, handler));
                _model.SquadronLost(bay);
                SquadronTelemetry.Hangar("squadronLost", _owner, _carrierId, bay, squadron.EntityId,
                    UnitKeys.Get(_data.HangarBays[bay].SquadronType), squadron.WorldPosition,
                    $"active={_model.GetActive(bay)};reserve={_model.GetReserve(bay)}");
            };
            squadron.Released += handler;
            _launched.Add((squadron, bay, handler));
        }

        public void Release()
        {
            _isReleased = true;
            foreach ((ISquadronFacade squadron, int _, Action handler) in _launched)
            {
                squadron.Released -= handler;
            }

            _launched.Clear();
        }
    }
}
