using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using UnityEngine;
using EmpireAtWar.Core;
using EmpireAtWar.Ui.Hud.Map;
using VContainer;
using VContainer.Unity;

namespace EmpireAtWar.Composition
{
    public abstract class DynamicEntityInstaller<TEntity, TData> : IInstaller
        where TEntity : EntityView
        where TData : Data
    {
        protected TEntity View { get; }
        protected TData Data { get; }
        protected EntityBindings Bindings => View.Bindings;
        protected ILocalPlayer LocalPlayer { get; }
        protected PlayerId Owner { get; }
        protected virtual MarkType? MiniMapMarkOverride => null;
        private readonly long _entityId;
        private readonly Vector3 _startPosition;

        protected DynamicEntityInstaller(TEntity view, TData data, ILocalPlayer localPlayer,
            PlayerId owner, long entityId, Vector3 startPosition)
        {
            View = view;
            Data = data;
            LocalPlayer = localPlayer;
            Owner = owner;
            _entityId = entityId;
            _startPosition = startPosition;
        }

        public void Install(IContainerBuilder builder)
        {
            builder.RegisterInstance(Owner);
            builder.RegisterInstance(_entityId);
            builder.RegisterInstance(_startPosition);
            builder.RegisterInstance(View.transform).Keyed(EntityBindType.ViewTransform);
            builder.RegisterComponent(View).AsSelf().AsImplementedInterfaces();
            InstallFeatures(builder);
            EntityInstaller.Register(builder, View, MiniMapMarkOverride);
            foreach (MonoBehaviour injectable in Bindings.Injectables)
                builder.RegisterComponent(injectable).Keyed(injectable);
        }

        protected abstract void InstallFeatures(IContainerBuilder builder);
    }
}
