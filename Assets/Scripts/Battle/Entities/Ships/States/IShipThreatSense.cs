using System.Collections.Generic;
using UnityEngine;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Entities.Ships
{
    /// <summary>
    /// What a ship knows about who threatens it: recent damage, attackers of itself or a team station, and the
    /// hostiles its team can see. Ship states rank their main target with it.
    /// </summary>
    public interface IShipThreatSense
    {
        /// <summary>
        /// Whether the ship picks strikecraft as its own target (and turns its hull to them):
        /// <see cref="ShipEngagement.PicksStrikecraft"/>. Other ships leave squadrons to their guns.
        /// </summary>
        bool PicksStrikecraft { get; }

        /// <summary>Hull or shields dropped within <see cref="ShipThreatSense.RECENT_DAMAGE_SECONDS"/>.</summary>
        bool WasDamagedRecently { get; }

        /// <summary>The hostile tracks this ship and this ship is within the hostile's weapon range.</summary>
        bool IsAttackingSelf(IEntity hostile);

        /// <summary>The hostile's attack order targets a living station of this ship's team.</summary>
        bool IsAttackingTeamStation(IEntity hostile);

        /// <summary>The hostile's current target is a living strikecraft of this ship's team.</summary>
        bool IsAttackingTeamStrikecraft(IEntity hostile);

        /// <summary>Appends hostiles the team can see within <paramref name="radius"/> of the point.</summary>
        void FillTeamVisibleHostiles(Vector3 center, float radius, List<IEntity> results);
    }
}
