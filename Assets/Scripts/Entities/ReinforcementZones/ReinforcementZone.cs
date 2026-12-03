using EmpireAtWar.Battle.Players;
using EmpireAtWar.Utils;
using EmpireAtWar.Models.Players;
using EmpireAtWar.Models.ReinforcementZones;
using EmpireAtWar.Views.ReinforcementZones;

namespace EmpireAtWar.Presenters.ReinforcementZones
{
    public sealed class ReinforcementZone
    {
        private readonly IReinforcementZoneComponent _view;
        private readonly ILocalPlayer _localPlayer;

        private readonly ReinforcementZoneModel _model;

        public PlayerId Owner => _model.Owner;
        public PlayerId CapturingPlayer => _model.CapturingPlayer;
        public float CaptureProgress => _model.CaptureProgress;
        public bool IsContested => _model.IsContested;
        public bool IsCapturable => _view.IsCapturable;
        public bool IsMain { get; }
        public bool IsRevealed { get; private set; }
        public UnityEngine.Vector3 Center => _view.Center;
        public float Radius => _view.Radius;

        public ReinforcementZone(
            IReinforcementZoneComponent view,
            ILocalPlayer localPlayer,
            ReinforcementZoneModel model, bool isMain = false)
        {
            _localPlayer = localPlayer;
            _model = model;
            _view = view;
            IsMain = isMain;
            Render();
            SetVisibility(false, false);
        }

        public bool Tick(float deltaTime, CaptureStrength tally)
        {
            bool ownerChanged = _model.Tick(deltaTime, tally);
            Render();
            return ownerChanged;
        }

        public void Restore(PlayerId owner, PlayerId capturingPlayer, float captureProgress, bool isContested)
        {
            _model.Restore(owner, capturingPlayer, captureProgress, isContested);
            Render();
        }

        public void SetVisibility(bool isRevealed, bool isHovered)
        {
            IsRevealed = isRevealed;
            bool showCaptureUi = IsCapturable &&
                (isHovered || _model.CapturingPlayer != PlayerId.None || _model.IsContested);
            _view.SetVisibility(true, isRevealed && showCaptureUi);
        }

        public bool Contains(UnityEngine.Vector3 position)
        {
            return PlanarGeometry.ContainsCircle(position, Center, Radius);
        }

        private void Render()
        {
            _view.Render(
                _localPlayer.GetRelation(_model.Owner),
                _localPlayer.GetRelation(_model.CapturingPlayer),
                _model.CaptureProgress,
                _model.IsContested,
                _localPlayer.GetRelation(_model.ContestingFirst),
                _localPlayer.GetRelation(_model.ContestingSecond));
        }
    }
}
