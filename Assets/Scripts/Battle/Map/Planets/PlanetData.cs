using UnityEngine;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.Map
{
    [CreateAssetMenu(fileName = nameof(PlanetData), menuName = "Data/PlanetData")]
    public class PlanetData : Data, IPlanetData
    {
        [field: SerializeField] public float PlanetOrbitSpeed { get; private set; }
        [field: SerializeField] public float CloudOrbitSpeed { get; private set; }
    }
}