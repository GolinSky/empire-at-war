using System;
using System.Collections.Generic;
using EmpireAtWar.Ui.Base;
using UnityEngine;

namespace EmpireAtWar.Entities.Heroes
{
    public sealed class HeroUi : BaseUi
    {
        [SerializeField] private RectTransform friendlyHeroes;
        [SerializeField] private RectTransform enemyHeroes;
        [SerializeField] private HeroIconView iconPrefab;

        private readonly Dictionary<long, HeroIconView> _icons = new Dictionary<long, HeroIconView>();
        private IHeroPresenter _presenter;
        private bool _isDisposed;

        public void AssignPresenter(IHeroPresenter presenter)
        {
            if (_presenter != null)
                throw new InvalidOperationException("HeroUi presenter can only be assigned once.");
            _presenter = presenter;
        }

        public void Initialize()
        {
            friendlyHeroes.gameObject.SetActive(false);
            enemyHeroes.gameObject.SetActive(false);
            Hide();
        }

        public void AddHero(long entityId, Sprite icon, bool isFriendly, bool canFocus)
        {
            RectTransform row = isFriendly ? friendlyHeroes : enemyHeroes;
            HeroIconView item = Instantiate(iconPrefab, row);
            item.Initialize(entityId, icon, _presenter, canFocus);
            _icons.Add(entityId, item);
            row.gameObject.SetActive(true);
        }

        public void RemoveHero(long entityId)
        {
            HeroIconView item = _icons[entityId];
            Transform row = item.transform.parent;
            item.Dispose();
            item.gameObject.SetActive(false);
            item.transform.SetParent(null, false);
            Destroy(item.gameObject);
            _icons.Remove(entityId);
            row.gameObject.SetActive(row.childCount > 0);
        }

        public void SetFocusable(long entityId, bool canFocus) => _icons[entityId].SetFocusable(canFocus);

        public void Dispose()
        {
            if (_isDisposed)
                return;

            _isDisposed = true;
            foreach (HeroIconView icon in _icons.Values)
                icon.Dispose();
            _icons.Clear();
        }

        private void OnDestroy() => Dispose();
    }
}
