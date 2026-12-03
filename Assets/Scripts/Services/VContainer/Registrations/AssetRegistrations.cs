using UnityEngine;
using EmpireAtWar.Platform.Assets;
using global::VContainer;

namespace EmpireAtWar.Services.VContainer
{
    public static class AssetRegistrations
    {
        public static void RegisterShared<T>(IContainerBuilder builder, IAssetService assets) where T : Object
        {
            builder.RegisterInstance(assets.Load<T>(typeof(T).Name)).AsImplementedInterfaces().AsSelf();
        }
    }
}
