using UnityEngine;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace EmpireAtWar.Platform.Assets
{
    public interface IAssetHandleLoader
    {
        AsyncOperationHandle<TSource> Load<TSource>(string key) where TSource : Object;
    }
}
