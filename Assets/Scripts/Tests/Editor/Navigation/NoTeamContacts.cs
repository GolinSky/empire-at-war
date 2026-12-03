using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Models.Players;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>Team vision that never sees anything; ship tests rely on the ship's own radar only.</summary>
    public sealed class NoTeamContacts : ITeamContacts
    {
        public void FillVisibleHostiles(PlayerId viewer, Vector3 center, float radius, List<IEntity> results)
        {
        }
    }
}
