using EmpireAtWar.Platform.Input;
using EmpireAtWar.Ui.Base;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Ui.Base.Tooltip
{
    public sealed class TooltipUiController : UiController, IInitializable, ILateDisposable
    {
        private readonly ITooltipModelObserver _model;
        private readonly TooltipIconData _icons;
        private readonly TooltipSettings _settings;
        private TooltipUi _ui;

        public TooltipUiController(IUiService uiService, IUiCancelRouter cancelRouter,
            ITooltipModelObserver model, TooltipIconData icons, TooltipSettings settings)
            : base(uiService, cancelRouter)
        { _model = model; _icons = icons; _settings = settings; }

        public void Initialize()
        {
            _model.Shown += Show;
            _model.ContentChanged += Render;
            _model.AnchorChanged += Place;
            _model.Hidden += Hide;
            // Built while the battle loads, not on the first hover: prefab load and font glyphs cost 50–270 ms.
            CreateView();
            _ui.Hide();
        }

        public void LateDispose()
        {
            _model.Shown -= Show;
            _model.ContentChanged -= Render;
            _model.AnchorChanged -= Place;
            _model.Hidden -= Hide;
            Hide();
        }

        private void Show()
        {
            if (_ui == null) CreateView();
            Render();
            Place();
            _ui.Show();
        }

        private void CreateView()
        {
            _ui = CreateUi<TooltipUi>();
            _ui.SetData(_icons, _settings);
            _ui.WarmGlyphs();
        }

        private void Render() => _ui.Render(_model.Content);

        private void Place() => _ui.Place(_model.Anchor);

        private void Hide()
        {
            // The scene may destroy the Unity view before its scope disposes the service.
            if (_ui != null) _ui.Hide();
        }
    }
}
