using System.Collections.Generic;
using EmpireAtWar.Platform.Assets;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;

namespace EmpireAtWar.Editor.Validation
{
    /// <summary>Resolves a runtime load key the way the game does: asset mapping first, then asset id or address.</summary>
    public sealed class AddressableKeys
    {
        private readonly AssetMappingData _mapping;
        private readonly Dictionary<string, string> _pathsByGuid = new Dictionary<string, string>();
        private readonly Dictionary<string, string> _pathsByAddress = new Dictionary<string, string>();

        public AddressableKeys(AssetMappingData mapping)
        {
            _mapping = mapping;
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
            // A project without Addressables settings has no loadable asset; every reference is reported.
            if (settings == null)
            {
                return;
            }

            List<AddressableAssetEntry> entries = new List<AddressableAssetEntry>();
            settings.GetAllAssets(entries, includeSubObjects: false);
            foreach (AddressableAssetEntry entry in entries)
            {
                _pathsByGuid[entry.guid] = entry.AssetPath;
                _pathsByAddress[entry.address] = entry.AssetPath;
            }
        }

        public bool Contains(string guid) => _pathsByGuid.ContainsKey(guid);

        public bool TryGetPath(string key, out string path)
        {
            string resolved = _mapping.GetAssetKey(key);
            return _pathsByGuid.TryGetValue(resolved, out path) || _pathsByAddress.TryGetValue(resolved, out path);
        }
    }
}
