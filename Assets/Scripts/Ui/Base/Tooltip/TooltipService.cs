using EmpireAtWar.Core;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Ui.Base.Tooltip
{
    public sealed class TooltipService : ITooltipService, ITickable, ILateDisposable
    {
        private readonly IUiClock _clock;
        private readonly IHudVisibilityObserver _hud;
        private ITooltipContentProvider _provider;

        private readonly TooltipModel _model;
        private readonly TooltipTiming _timing;

        private TooltipHandle _handle;

        private float _elapsed;

        private long _nextId;

        public TooltipService(IUiClock clock, TooltipModel model, TooltipTiming timing, IHudVisibilityObserver hud)
        { _model = model; _timing = timing; _clock = clock; _hud = hud; }

        public void LateDispose() => HideAll();

        public TooltipHandle Show(ITooltipContentProvider provider, TooltipAnchor anchor)
        {
            if (_provider != null && Equals(_provider.Source, provider.Source) && Equals(_provider.Key, provider.Key))
            {
                _provider = provider;
                _model.SetAnchor(anchor);
                return _handle;
            }

            _model.Hide();
            _provider = provider;
            _handle = new TooltipHandle(++_nextId);
            _elapsed = 0f;
            _model.SetAnchor(anchor);
            return _handle;
        }

        public void Hide(TooltipHandle handle)
        {
            if (_provider != null && handle.Id == _handle.Id) HideAll();
        }

        public void HideAll()
        {
            _provider = null;
            _elapsed = 0f;
            _model.Hide();
        }

        public void Tick()
        {
            TickProvider();
            // Last, so a hidden HUD (cinematic camera) also clears a tooltip shown this frame.
            if (!_hud.IsHudVisible) HideAll();
        }

        private void TickProvider()
        {
            if (_provider == null) return;
            if (!_provider.IsValid) { HideAll(); return; }
            _elapsed += _clock.DeltaTime;
            if (!_model.IsVisible)
            {
                if (_elapsed < _timing.ShowDelay) return;
                _elapsed = 0f;
                _model.Show(_provider.Build(), _model.Anchor);
            }
            else if (_elapsed >= _timing.RefreshInterval)
            {
                _elapsed = 0f;
                _model.Refresh(_provider.Build());
            }
        }
    }
}
