using System.Collections.Generic;

namespace EmpireAtWar.Ui.Hud.Map
{
    public sealed class MiniMapMarkerCollection<T>
    {
        private readonly MiniMapData _miniMapData;
        private readonly Dictionary<T, MiniMapMarker> _markers = new Dictionary<T, MiniMapMarker>();

        public IEnumerable<KeyValuePair<T, MiniMapMarker>> Pairs => _markers;

        public Dictionary<T, MiniMapMarker>.Enumerator GetEnumerator() => _markers.GetEnumerator();

        public MiniMapMarkerCollection(MiniMapData miniMapData)
        {
            _miniMapData = miniMapData;
        }

        public void Add(T source, MiniMapMarker marker)
        {
            _markers.Add(source, marker);
            _miniMapData.AddMarker(marker);
        }

        public void Clear()
        {
            foreach (MiniMapMarker marker in _markers.Values)
            {
                _miniMapData.RemoveMarker(marker);
            }

            _markers.Clear();
        }

        public void Remove(T source)
        {
            if (!_markers.TryGetValue(source, out MiniMapMarker marker)) return;
            marker.SetVisible(false);
            _miniMapData.RemoveMarker(marker);
            _markers.Remove(source);
        }
    }
}
