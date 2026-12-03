using UnityEngine;

namespace EmpireAtWar.Platform.Assets
{
    public interface IAssetService
    {
        TSource Load<TSource>(string key) where TSource : Object;

        TComponent LoadComponent<TComponent>(string key) where TComponent : Component;

        GameObject LoadPrefab(string key);
    }
}
