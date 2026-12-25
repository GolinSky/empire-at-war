using EmpireAtWar.Platform.Networking;
using System;
using System.Linq;
using System.Collections.Generic;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;

namespace EmpireAtWar.Ui.Menu.Skirmish
{
    public class SkirmishModel : Model, ISkirmishModelObserver
    {
        public const int NO_MEMBER = -1;
        private const float MONEY_STEP = 500f;

        private readonly IStartingMoneyData _startingMoney;
        private readonly SkirmishSlotSetup[] _slots;

        public event Action Changed;

        public IReadOnlyList<SkirmishSlotSetup> Slots => _slots;
        public int TeamCount => LineupRules.MAX_PLAYERS;
        public int ActivePlayerCount => _slots.Count(slot => slot.IsOpen);
        public int ActiveTeamCount => CountOpenTeams();
        public PlanetType Planet { get; private set; }
        public MapSize MapSize { get; private set; }
        public BattleVictoryCondition VictoryCondition { get; private set; }
        public float MinStartingMoney => _startingMoney.MinStartingMoney;
        public float MaxStartingMoney => _startingMoney.MaxStartingMoney;
        public float StartingMoney { get; private set; }
        public bool CanStart => ActiveTeamCount >= 2 && ActivePlayerCount <= MapSizeSettings.MaxPlayers(MapSize);
        public bool SuperWeapons { get; private set; } = true;
        public BattleRuleset Ruleset { get; private set; }

        public bool IsOnline { get; private set; }
        public bool IsHost { get; private set; }
        public int LocalMemberId { get; private set; } = NO_MEMBER;
        public bool CanEditSettings => !IsOnline || IsHost;
        public int HumanCount => _slots.Count(slot => slot.IsHuman);
        public int ReadyHumanCount => _slots.Count(slot => slot.IsHuman && slot.Ready);
        public bool AllHumansReady => ReadyHumanCount == HumanCount;
        public bool IsLocalReady => _slots.Any(slot => slot.IsHuman && IsLocal(slot) && slot.Ready);

        public SkirmishModel(IStartingMoneyData startingMoney, GameDefaultsData defaults)
        {
            _startingMoney = startingMoney;
            StartingMoney = startingMoney.DefaultStartingMoney;
            Planet = defaults.SkirmishPlanet;
            FactionType player = defaults.SkirmishPlayerFaction;
            FactionType opponent = defaults.SkirmishOpponentFaction;
            _slots = new[]
            {
                new SkirmishSlotSetup(SkirmishSlotOccupant.Human, player, 0, 0),
                new SkirmishSlotSetup(SkirmishSlotOccupant.AiMedium, opponent, 1, 1),
                new SkirmishSlotSetup(SkirmishSlotOccupant.Closed, player, 0, 2),
                new SkirmishSlotSetup(SkirmishSlotOccupant.Closed, opponent, 1, 3),
                new SkirmishSlotSetup(SkirmishSlotOccupant.Closed, player, 0, 4),
                new SkirmishSlotSetup(SkirmishSlotOccupant.Closed, opponent, 1, 5),
                new SkirmishSlotSetup(SkirmishSlotOccupant.Closed, player, 0, 6),
                new SkirmishSlotSetup(SkirmishSlotOccupant.Closed, opponent, 1, 7)
            };
        }

        /// <summary>Offline: the human (or spectator) row; online: the row this PC's member sits in.</summary>
        public bool IsLocalSlot(int slotIndex) => IsLocal(_slots[slotIndex]);

        /// <summary>Offline: every row (the local row picks Human or Spectator); online: the host changes every row
        /// but its own (a member's row: kick).</summary>
        public bool CanEditOccupant(int slotIndex) => !IsOnline || IsHost && !IsLocalSlot(slotIndex);

        /// <summary>Faction, team and color: each human picks their own; the host also picks for AI rows.</summary>
        public bool CanEditDetails(int slotIndex)
        {
            SkirmishSlotSetup slot = _slots[slotIndex];
            if (!slot.IsOpen) return false;
            return !IsOnline || IsLocal(slot) || IsHost && !slot.IsHuman;
        }

        public bool CanEditTeam(int slotIndex) => CanEditDetails(slotIndex);

        public void SelectSuperWeapons(bool enabled)
        {
            SuperWeapons = enabled;
            Changed?.Invoke();
        }

        public void SelectRuleset(BattleRuleset ruleset)
        {
            Ruleset = ruleset;
            Changed?.Invoke();
        }

        public BattleDefinition CreateBattle()
        {
            return SkirmishPreset.Create(CreatePlayers(), Planet, MapSize,
                VictoryCondition, StartingMoney, SuperWeapons, Ruleset, NextMapSeed(), MapSpec.NO_DOCK_LIMIT).Build();
        }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
        /// <summary>Loading tours only: the map seed of the next battles; null = a fresh seed per battle.</summary>
        internal int? FixedMapSeed { get; set; }

        private int NextMapSeed() => FixedMapSeed ?? SkirmishPreset.NewMapSeed();
#else
        private static int NextMapSeed() => SkirmishPreset.NewMapSeed();
#endif

        /// <param name="occupant">
        /// Offline, row 0 stays the local player: Human, or Spectator to only watch the AI rows; other rows pick
        /// Closed or an AI level. Online, the host may also open a seat (<see cref="SkirmishSlotOccupant.Vacant"/>);
        /// a member's row loses its member.
        /// </param>
        public void SelectSlotOccupant(int slotIndex, SkirmishSlotOccupant occupant)
        {
            bool isLocalPlayer = occupant == SkirmishSlotOccupant.Human || occupant == SkirmishSlotOccupant.Spectator;
            bool isOfflineLocalRow = !IsOnline && IsLocalSlot(slotIndex);
            if (!CanEditOccupant(slotIndex) || isLocalPlayer != isOfflineLocalRow ||
                occupant == SkirmishSlotOccupant.Vacant && !IsOnline)
            {
                throw new ArgumentException($"Row {slotIndex} cannot become {occupant}.", nameof(slotIndex));
            }

            _slots[slotIndex].Occupant = occupant;
            _slots[slotIndex].ClearMember();
            Changed?.Invoke();
        }

        /// <summary>Host: the lobby opens with the host in row 0, an open seat in row 1 and the rest closed.</summary>
        public void BeginHostLobby(int hostMemberId, string hostName)
        {
            IsOnline = true;
            IsHost = true;
            LocalMemberId = hostMemberId;
            SkirmishLobbySeating.SeatHost(_slots, hostMemberId, hostName);
            Changed?.Invoke();
        }

        /// <summary>Client: rows come from the host's snapshots (<see cref="ApplyLobby"/>).</summary>
        public void BeginClientLobby()
        {
            IsOnline = true;
            IsHost = false;
            LocalMemberId = NO_MEMBER;
        }

        /// <summary>
        /// Host: a joining member takes the first open seat, else a closed row, else an AI row; a member who left
        /// leaves an open seat. Raises <see cref="Changed"/> only when a row changed.
        /// </summary>
        public void SeatMembers(IReadOnlyList<SkirmishLobbySeat> members)
        {
            if (SkirmishLobbySeating.SeatMembers(_slots, members)) Changed?.Invoke();
        }

        /// <summary>
        /// Host: a member's own row choices; false when no row holds the member or the team or color is invalid.
        /// The caller checks the faction against the faction catalog.
        /// </summary>
        public bool TryEditMemberSlot(int memberId, FactionType faction, int team, int colorIndex)
        {
            int slotIndex = Array.FindIndex(_slots, slot => slot.MemberId == memberId);
            if (slotIndex < 0 || team < 0 || team >= TeamCount ||
                colorIndex < 0 || colorIndex >= LineupRules.MAX_TEAM_COLORS) return false;
            _slots[slotIndex].Faction = faction;
            _slots[slotIndex].Team = team;
            SelectSlotColor(slotIndex, colorIndex);
            return true;
        }

        /// <summary>Host: member connection id to its slot index in <see cref="CreatePlayers"/>.</summary>
        public IReadOnlyDictionary<int, int> CreateMemberSlots() => SkirmishLobbySeating.CreateMemberSlots(_slots);

        public SkirmishLobbySnapshot CaptureLobby() => new SkirmishLobbySnapshot
        {
            slots = _slots.Select(SkirmishLobbySeating.Capture).ToArray(),
            planet = (int)Planet,
            mapSize = (int)MapSize,
            victoryCondition = (int)VictoryCondition,
            startingMoney = StartingMoney,
            superWeapons = SuperWeapons,
            ruleset = (int)Ruleset
        };

        /// <summary>Client: shows the host's setup; <paramref name="localMemberId"/> marks this PC's row.</summary>
        public void ApplyLobby(SkirmishLobbySnapshot snapshot, int localMemberId)
        {
            LocalMemberId = localMemberId;
            for (int i = 0; i < _slots.Length; i++) SkirmishLobbySeating.Apply(_slots[i], snapshot.slots[i]);

            Planet = (PlanetType)snapshot.planet;
            MapSize = (MapSize)snapshot.mapSize;
            VictoryCondition = (BattleVictoryCondition)snapshot.victoryCondition;
            StartingMoney = snapshot.startingMoney;
            SuperWeapons = snapshot.superWeapons;
            Ruleset = (BattleRuleset)snapshot.ruleset;
            Changed?.Invoke();
        }

        public void SelectSlotFaction(int slotIndex, FactionType faction)
        {
            _slots[slotIndex].Faction = faction;
            Changed?.Invoke();
        }

        public void SelectSlotTeam(int slotIndex, int team)
        {
            _slots[slotIndex].Team = team;
            Changed?.Invoke();
        }

        /// <summary>Colors stay unique: taking a color another row uses swaps the two rows' colors.</summary>
        public void SelectSlotColor(int slotIndex, int colorIndex)
        {
            SkirmishSlotColors.Select(_slots, slotIndex, colorIndex);
            Changed?.Invoke();
        }

        public void SelectPlanet(PlanetType planet)
        {
            Planet = planet;
            Changed?.Invoke();
        }

        public void SelectMapSize(MapSize mapSize)
        {
            MapSize = mapSize;
            Changed?.Invoke();
        }

        public void SelectVictoryCondition(BattleVictoryCondition condition)
        {
            VictoryCondition = condition;
            Changed?.Invoke();
        }

        public void SelectStartingMoney(float rawValue)
        {
            float snappedValue = (float)Math.Round(rawValue / MONEY_STEP) * MONEY_STEP;
            StartingMoney = Math.Max(MinStartingMoney,
                Math.Min(MaxStartingMoney, snappedValue));
            Changed?.Invoke();
        }

        /// <summary>Open rows become players in row order, keeping the color each row picked.</summary>
        public IReadOnlyList<PlayerSlot> CreatePlayers()
        {
            List<PlayerSlot> players = new List<PlayerSlot>();
            foreach (SkirmishSlotSetup slot in _slots)
            {
                if (!slot.IsOpen)
                {
                    continue;
                }

                players.Add(new PlayerSlot(
                    new PlayerId(players.Count),
                    new TeamId(slot.Team),
                    slot.Faction,
                    slot.IsHuman ? PlayerController.Human : PlayerController.Ai,
                    SkirmishOccupantDifficulty.ToDifficulty(slot.Occupant),
                    slot.ColorIndex));
            }

            return players;
        }

        private bool IsLocal(SkirmishSlotSetup slot) =>
            IsOnline ? slot.MemberId == LocalMemberId : slot.IsHuman || slot.IsSpectator;

        private int CountOpenTeams()
        {
            HashSet<int> teams = new HashSet<int>();
            foreach (SkirmishSlotSetup slot in _slots)
            {
                if (slot.IsOpen)
                {
                    teams.Add(slot.Team);
                }
            }

            return teams.Count;
        }

    }
}
