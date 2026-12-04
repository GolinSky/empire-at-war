using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Entities;
using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    public sealed class HazardEntryCueSpawner : MonoBehaviour, IHazardEffectsView
    {
        [SerializeField] private HazardEntryCue hazardEntryPrefab;

        public void ShowHazardEntry(IEntity entity, SpaceHazardData data)
        {
            Transform target = entity.GetFacade<IEntityTransformFacade>().Transform;
            HazardEntryCue cue = Instantiate(hazardEntryPrefab, target.position, Quaternion.identity, target);
            cue.Configure(data, entity.GetFacade<IMoveFacade>().NavigationRadius);
        }
    }
}
