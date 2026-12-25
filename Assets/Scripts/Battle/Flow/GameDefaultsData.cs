using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.Flow
{
    /// <summary>
    /// The content this game starts from when nothing was chosen yet: factions and planets of each mode, the fixed
    /// tutorial battle and the damage type of scripted hull damage.
    /// </summary>
    [CreateAssetMenu(fileName = nameof(GameDefaultsData), menuName = "Data/Game Defaults")]
    public sealed class GameDefaultsData : Data
    {
        [Header("Skirmish")]
        [Tooltip("Faction of the local player's row and of every second closed row.")]
        [SerializeField] private FactionType skirmishPlayerFaction;
        [Tooltip("Faction of the first opponent's row and of every second closed row.")]
        [SerializeField] private FactionType skirmishOpponentFaction;
        [SerializeField] private PlanetType skirmishPlanet;

        [Header("Survival")]
        [SerializeField] private FactionType survivalPlayerFaction;
        [SerializeField] private FactionType survivalEnemyFaction;
        [Tooltip("Planet of every Survival battle. Saves do not store it: a loaded battle takes the current value.")]
        [SerializeField] private PlanetType survivalPlanet;

        [Header("Battle Simulation")]
        [SerializeField] private FactionType simulationFactionA;
        [SerializeField] private FactionType simulationFactionB;
        [SerializeField] private PlanetType simulationPlanet;

        [Header("Tutorial")]
        [Tooltip("Faction selected when the tutorial setup opens; its faction definition names the opponent.")]
        [SerializeField] private FactionType tutorialPlayerFaction;
        [SerializeField] private PlanetType tutorialPlanet;
        [SerializeField] private MapSize tutorialMapSize;
        [SerializeField] private BattleVictoryCondition tutorialVictoryCondition;
        [SerializeField] private EnemyAiDifficulty tutorialOpponentDifficulty;
        [SerializeField] private float tutorialStartingMoney;

        [Header("Damage")]
        [Tooltip("Must strike the hull directly, past shields and hardpoints: the AI scuttles crippled ships with it and " +
            "the damage cheat deals it.")]
        [SerializeField] private DamageType hullStrikeDamage;

        public FactionType SkirmishPlayerFaction => skirmishPlayerFaction;
        public FactionType SkirmishOpponentFaction => skirmishOpponentFaction;
        public PlanetType SkirmishPlanet => skirmishPlanet;
        public FactionType SurvivalPlayerFaction => survivalPlayerFaction;
        public FactionType SurvivalEnemyFaction => survivalEnemyFaction;
        public PlanetType SurvivalPlanet => survivalPlanet;
        public FactionType SimulationFactionA => simulationFactionA;
        public FactionType SimulationFactionB => simulationFactionB;
        public PlanetType SimulationPlanet => simulationPlanet;
        public FactionType TutorialPlayerFaction => tutorialPlayerFaction;
        public PlanetType TutorialPlanet => tutorialPlanet;
        public MapSize TutorialMapSize => tutorialMapSize;
        public BattleVictoryCondition TutorialVictoryCondition => tutorialVictoryCondition;
        public EnemyAiDifficulty TutorialOpponentDifficulty => tutorialOpponentDifficulty;
        public float TutorialStartingMoney => tutorialStartingMoney;
        public DamageType HullStrikeDamage => hullStrikeDamage;
    }
}
