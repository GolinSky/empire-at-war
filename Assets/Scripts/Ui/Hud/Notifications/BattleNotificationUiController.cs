using System.Collections.Generic;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Ui.Base;
using UnityEngine;

namespace EmpireAtWar.Ui.Hud.Notifications
{
    public sealed class BattleNotificationUiController : UiController, IBattleNotificationPresenter, IInitializable,
        ITickable, ILateDisposable, IObserver<BattleState>
    {
        private const string LOAD_NOTES_GROUP = "save.adjusted";
        private const string LOAD_NOTES_FORMAT = "Save adjusted to current unit data: {0} changes";

        private readonly BattleNotificationFeed _feed;
        private readonly SkirmishStateModel _state;
        private readonly BattleSession _session;
        private BattleNotificationUi _ui;

        public BattleNotificationUiController(IUiService uiService, BattleNotificationFeed feed,
            SkirmishStateModel state, BattleSession session) : base(uiService)
        {
            _feed = feed;
            _state = state;
            _session = session;
        }

        public void Initialize()
        {
            _ui = CreateUi<BattleNotificationUi>();
            _ui.AssignPresenter(this);
            _ui.SetFeed(_feed);
            _ui.Initialize();
            _ui.Show();
            _state.AddObserver(this);
        }

        public void UpdateState(BattleState state)
        {
            if (state == BattleState.Ended)
            {
                _feed.EndBattle();
                return;
            }
            bool isAccepting = state == BattleState.Running || state == BattleState.Paused;
            _feed.SetAccepting(isAccepting);
            if (isAccepting) PostLoadNotes();
        }

        // A loaded save that was fitted to current unit data says so once, as soon as cards are accepted.
        private void PostLoadNotes()
        {
            IReadOnlyList<string> notes = _session.PendingLoadNotes;
            if (notes.Count == 0) return;
            _session.PendingLoadNotes = System.Array.Empty<string>();
            Debug.Log("Save adjusted to current unit data:\n" + string.Join("\n", notes));
            foreach (string note in notes)
                _feed.Post(BattleNotificationPriority.Tactical, note, LOAD_NOTES_GROUP, LOAD_NOTES_FORMAT);
        }

        // Real time, so cards still expire while the battle is paused or sped up.
        public void Tick() => _feed.Advance(Time.unscaledDeltaTime);

        public void Dismiss(int notificationId) => _feed.Dismiss(notificationId);

        public void LateDispose()
        {
            _state.RemoveObserver(this);
            if (!ReferenceEquals(_ui, null)) _ui.Dispose();
        }
    }
}
