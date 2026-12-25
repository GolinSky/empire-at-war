using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using EmpireAtWar.Platform.Saves;
using EmpireAtWar.Platform.Scenes;

namespace EmpireAtWar.Battle.Flow
{
    public class GameFlow : Controller<BattleSession>, IGameFlow
    {
        private readonly ISceneService _sceneService;
        private readonly GameDefaultsData _defaults;
        private readonly BattleSaveValidator _saveValidator;

        public GameFlow(ISceneService sceneService, BattleSession model, GameDefaultsData defaults,
            BattleSaveValidator saveValidator = null) : base(model)
        {
            _sceneService = sceneService;
            _defaults = defaults;
            _saveValidator = saveValidator;
        }

        public void StartBattle(BattleDefinition definition)
        {
            definition = definition.LimitedTo(Model.GameFeatures);
            BattleDefinitionRules.Validate(definition);
            Model.PendingBattleSave = null;
            Model.PendingLoadError = null;
            Model.PendingLoadNotes = Array.Empty<string>();
            Model.Battle = definition;
            _sceneService.LoadScene(SceneType.Battle);
        }

        public void LoadBattle(BattleSave save)
        {
            if (!save.Header.IsCompatible)
                throw new System.IO.InvalidDataException("This save version is not supported.");
            // Limited before the check, so a save that uses a switched-off feature is refused, not half restored.
            BattleDefinition definition = save.Setup.Rebuild(_defaults.SurvivalPlanet).LimitedTo(Model.GameFeatures);
            BattleDefinitionRules.Validate(definition);
            if (definition.Mode != save.Header.Mode)
                throw new System.IO.InvalidDataException("The save header and battle mode do not match.");
            IReadOnlyList<string> notes = _saveValidator != null
                ? _saveValidator.Validate(save, definition)
                : Array.Empty<string>();
            Model.Battle = definition;
            Model.PendingBattleSave = save;
            Model.PendingLoadError = null;
            Model.PendingLoadNotes = notes;
            _sceneService.LoadScene(SceneType.Battle);
        }

        public void ExitGame()
        {
            Model.PendingBattleSave = null;
            Model.PendingLoadNotes = Array.Empty<string>();
            _sceneService.LoadScene(SceneType.MainMenu);
        }
    }
}
