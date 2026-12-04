using System.Collections.Generic;
using System.Linq;
using System.Text;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Vision;
using Unity.Collections;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using UnityEngine.Rendering;

namespace EmpireAtWar.Editor.Ship
{
    /// <summary>
    /// Gives every ship with Power to Main Batteries or Boost Weapon Power its alert lamps
    /// (<see cref="WeaponPowerBeaconComponent"/>, AlertBeacon.shader). A view without lamps gets five, placed from its hull
    /// mesh: bow, both forward hull edges and both aft hull edges, on the top surface and away from engine and shield
    /// generator hardpoints. Views that already have lamps (hand-placed ISD II) keep them. Every view, variants included,
    /// gets the lamps bound and listed for fog, because a variant may override the fog renderer list.
    /// The ship's bow points along +Z.
    /// </summary>
    public static class WeaponPowerBeaconSetup
    {
        public const string MATERIAL_PATH = "Assets/Art/Materials/Models/AlertBeacon_Red.mat";
        public const string SHIPS_DATA_PATH = "Assets/Settings/Data/Ship/Shared/ShipsData.asset";
        public const string GROUP_NAME = "WeaponPowerBeacons";
        public const string BEACONS_PROPERTY = "beacons";
        /// <summary>Lamps keep this share of the hull length away from engine and shield generator hardpoints.</summary>
        public const float AVOID_RADIUS_PER_LENGTH = 0.1f;
        /// <summary>Largest lamp in world units, so dreadnought lamps stay near ISD size instead of growing with the hull.</summary>
        public const float MAX_LAMP_WORLD_SIZE = 3f;

        private const string MENU_PATH = "Tools/Empire At War/Units/Ships/Set Up Weapon Power Beacons";
        private const string BANKING_BODY = "BankingBody";
        private const string FOG_RENDERERS_PROPERTY = "renderers";
        private const string BINDING_PROPERTY = "<WeaponPowerBeacons>k__BackingField";
        // ISD II: 2.6 units on a 180-unit hull.
        private const float LAMP_SIZE_PER_LENGTH = 0.0144f;
        private const float BOW_FRACTION = 0.05f;
        private const float FORWARD_FRACTION = 0.38f;
        private const float AFT_FRACTION = 0.68f;
        private const float FRACTION_STEP = 0.05f;
        private const float MIN_FRACTION = 0.15f;
        private const float MAX_FRACTION = 0.85f;
        private const float LIFT_PER_LENGTH = 0.004f;
        private const int TRANSPARENT_QUEUE = 2450;

        [MenuItem(MENU_PATH)]
        public static void SetUpAll()
        {
            var report = new StringBuilder("Weapon power beacon setup:\n");
            // Bases first: a variant must inherit the base's lamps, not add a second set.
            foreach (string path in FindRequiredViewPaths().OrderBy(VariantDepth)) report.AppendLine(Apply(path));
            AssetDatabase.SaveAssets();
            Debug.Log(report.ToString());
        }

        /// <summary>Views of every ship whose data has Power to Main Batteries or Boost Weapon Power.</summary>
        public static IEnumerable<string> FindRequiredViewPaths()
        {
            ShipsData shipsData = AssetDatabase.LoadAssetAtPath<ShipsData>(SHIPS_DATA_PATH);
            Dictionary<string, string> views = AddressableAssetSettingsDefaultObject.Settings.groups
                .SelectMany(group => group.entries)
                .Where(entry => entry.address.EndsWith(ShipAssets.VIEW_SUFFIX))
                .GroupBy(entry => entry.address)
                .ToDictionary(group => group.Key, group => group.First().AssetPath);
            foreach (KeyValuePair<ShipType, string> ship in ShipDataPaths(shipsData))
            {
                ShipData data = AssetDatabase.LoadAssetAtPath<ShipData>(ship.Value);
                if (!UsesWeaponPower(data)) continue;
                if (views.TryGetValue(ship.Key + ShipAssets.VIEW_SUFFIX, out string view)) yield return view;
            }
        }

        public static bool UsesWeaponPower(ShipData data) =>
            data.Abilities.Contains(ShipAbilityId.PowerToMainBatteries) || data.Abilities.Contains(ShipAbilityId.BoostWeaponPower);

        private static IEnumerable<KeyValuePair<ShipType, string>> ShipDataPaths(ShipsData shipsData)
        {
            foreach (ShipType shipType in System.Enum.GetValues(typeof(ShipType)))
            {
                string path;
                try { path = AssetDatabase.GUIDToAssetPath(shipsData.GetShipDataPath(shipType)); }
                catch (KeyNotFoundException) { continue; }
                if (!string.IsNullOrEmpty(path)) yield return new KeyValuePair<ShipType, string>(shipType, path);
            }
        }

        private static string Apply(string path)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                WeaponPowerBeaconComponent component = root.GetComponentInChildren<WeaponPowerBeaconComponent>(true);
                string action = component != null ? "kept" : "placed";
                if (component == null) component = Place(root);
                MeshRenderer[] lamps = Lamps(component);
                foreach (MeshRenderer lamp in lamps) CapSize(lamp.transform);
                Bind(root, component);
                foreach (FogVisibilityComponent fog in root.GetComponentsInChildren<FogVisibilityComponent>(true))
                    AddFogRenderers(fog, lamps);
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return $"{path}: {action} {lamps.Length} lamps";
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static WeaponPowerBeaconComponent Place(GameObject root)
        {
            // Lamps bank with the hull when the view has a banking body.
            Transform bankingBody = root.transform.Find(BANKING_BODY);
            Transform parent = bankingBody != null ? bankingBody : root.transform;
            HullTopView hull = HullTopView.Build(HullTriangles(parent));
            List<Vector3> avoid = root.GetComponentsInChildren<HardPoint>(true)
                .Where(hardPoint => hardPoint.HardPointType is HardPointType.Engines or HardPointType.ShieldGenerator)
                .Select(hardPoint => parent.InverseTransformPoint(hardPoint.transform.position)).ToList();

            var points = new List<(string Name, Vector3 Position)> { ("Beacon_Bow", BowPoint(hull)) };
            AddEdgePair(points, "Forward", hull, FORWARD_FRACTION, avoid);
            AddEdgePair(points, "Aft", hull, AFT_FRACTION, avoid);

            var group = new GameObject(GROUP_NAME) { layer = root.layer };
            group.transform.SetParent(parent, false);
            var component = group.AddComponent<WeaponPowerBeaconComponent>();
            Material material = AssetDatabase.LoadAssetAtPath<Material>(MATERIAL_PATH);
            Mesh quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var renderers = new MeshRenderer[points.Count];
            for (int i = 0; i < points.Count; i++)
                renderers[i] = CreateLamp(group.transform, points[i].Name, points[i].Position, hull.Length * LAMP_SIZE_PER_LENGTH, quad, material);

            var serialized = new SerializedObject(component);
            SerializedProperty beacons = serialized.FindProperty(BEACONS_PROPERTY);
            beacons.arraySize = renderers.Length;
            for (int i = 0; i < renderers.Length; i++) beacons.GetArrayElementAtIndex(i).objectReferenceValue = renderers[i];
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return component;
        }

        /// <summary>The solid hull cell nearest the centre line, walking aft from the bow station until one exists.</summary>
        private static Vector3 BowPoint(HullTopView hull)
        {
            for (int row = hull.RowAt(hull.ZMax - BOW_FRACTION * hull.Length); row >= 0; row--)
            {
                int column = hull.SolidColumnNearestCentre(row);
                if (column >= 0) return hull.Surface(column, row);
            }

            throw new System.InvalidOperationException("The hull has no solid surface for a bow lamp.");
        }

        private static void AddEdgePair(List<(string, Vector3)> points, string label, HullTopView hull, float fraction,
            List<Vector3> avoid)
        {
            float radius = AVOID_RADIUS_PER_LENGTH * hull.Length;
            // Try the planned station first, then step fore and aft until both sides clear engines and shields.
            for (int step = 0; step < 14; step++)
            {
                float offset = (step + 1) / 2 * FRACTION_STEP * (step % 2 == 0 ? 1f : -1f);
                float candidate = fraction + offset;
                if (candidate < MIN_FRACTION || candidate > MAX_FRACTION) continue;
                int row = hull.RowAt(hull.ZMax - candidate * hull.Length);
                if (!hull.TryGetEdges(row, out int portColumn, out int starboardColumn)) continue;
                Vector3 port = hull.Surface(portColumn, row);
                Vector3 starboard = hull.Surface(starboardColumn, row);
                if (IsNear(port, avoid, radius) || IsNear(starboard, avoid, radius)) continue;
                points.Add(("Beacon_Port" + label + "Edge", port));
                points.Add(("Beacon_Starboard" + label + "Edge", starboard));
                return;
            }

            throw new System.InvalidOperationException("No " + label + " hull edge clears the engine and shield hardpoints.");
        }

        private static bool IsNear(Vector3 point, List<Vector3> avoid, float radius) =>
            avoid.Any(hardPoint => new Vector2(point.x - hardPoint.x, point.z - hardPoint.z).magnitude < radius);

        /// <summary>Opaque hull triangles in the parent's space (3 points each): no shield, glow, additive or lamp renderers.</summary>
        private static List<Vector3> HullTriangles(Transform parent)
        {
            var renderers = parent.GetComponentsInChildren<MeshRenderer>(true).Where(renderer =>
                renderer.enabled && renderer.gameObject.activeInHierarchy &&
                renderer.GetComponent<Shield>() == null &&
                renderer.GetComponent<MeshFilter>() != null && renderer.GetComponent<MeshFilter>().sharedMesh != null &&
                renderer.sharedMaterials.All(material => material != null && material.renderQueue < TRANSPARENT_QUEUE)).ToList();
            var triangles = new List<Vector3>();
            foreach (MeshRenderer renderer in renderers)
            {
                Mesh mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                Matrix4x4 toParent = parent.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                using Mesh.MeshDataArray data = Mesh.AcquireReadOnlyMeshData(mesh);
                Mesh.MeshData meshData = data[0];
                using var positions = new NativeArray<Vector3>(meshData.vertexCount, Allocator.Temp);
                meshData.GetVertices(positions);
                for (int subMesh = 0; subMesh < meshData.subMeshCount; subMesh++)
                {
                    SubMeshDescriptor descriptor = meshData.GetSubMesh(subMesh);
                    if (descriptor.topology != MeshTopology.Triangles) continue;
                    using var indices = new NativeArray<int>(descriptor.indexCount, Allocator.Temp);
                    meshData.GetIndices(indices, subMesh);
                    foreach (int index in indices) triangles.Add(toParent.MultiplyPoint3x4(positions[index]));
                }
            }

            return triangles;
        }

        /// <summary>
        /// Top-down height field of the hull. A cell is solid only when it and its eight neighbours are covered, so
        /// antennas, wires and thin fins never hold a lamp.
        /// </summary>
        private sealed class HullTopView
        {
            private const int CELLS_ALONG_LENGTH = 160;
            private const int MIN_EDGE_SPAN_CELLS = 4;

            private float _xMin;
            private float _zMin;
            private float _cell;
            private float[,] _top;
            private bool[,] _solid;

            public float ZMax { get; private set; }
            public float Length { get; private set; }

            public static HullTopView Build(List<Vector3> triangles)
            {
                var view = new HullTopView();
                float xMax = triangles.Max(point => point.x);
                view._xMin = triangles.Min(point => point.x);
                view._zMin = triangles.Min(point => point.z);
                view.ZMax = triangles.Max(point => point.z);
                view.Length = view.ZMax - view._zMin;
                view._cell = view.Length / CELLS_ALONG_LENGTH;
                int columns = Mathf.CeilToInt((xMax - view._xMin) / view._cell) + 1;
                int rows = CELLS_ALONG_LENGTH + 1;
                view._top = new float[columns, rows];
                for (int c = 0; c < columns; c++)
                for (int r = 0; r < rows; r++)
                    view._top[c, r] = float.NegativeInfinity;
                for (int i = 0; i + 2 < triangles.Count; i += 3) view.Cover(triangles[i], triangles[i + 1], triangles[i + 2]);

                view._solid = new bool[columns, rows];
                for (int c = 1; c < columns - 1; c++)
                for (int r = 1; r < rows - 1; r++)
                {
                    bool solid = true;
                    for (int dc = -1; dc <= 1 && solid; dc++)
                    for (int dr = -1; dr <= 1 && solid; dr++)
                        solid = !float.IsNegativeInfinity(view._top[c + dc, r + dr]);
                    view._solid[c, r] = solid;
                }

                return view;
            }

            public int RowAt(float z) => Mathf.Clamp(Mathf.RoundToInt((z - _zMin) / _cell), 0, _solid.GetLength(1) - 1);

            public int SolidColumnNearestCentre(int row)
            {
                int best = -1;
                for (int c = 0; c < _solid.GetLength(0); c++)
                    if (_solid[c, row] && (best < 0 || Mathf.Abs(X(c)) < Mathf.Abs(X(best)))) best = c;
                return best;
            }

            /// <summary>Outermost solid cells of the row, one cell in from the edge so the lamp sits on the hull.</summary>
            public bool TryGetEdges(int row, out int port, out int starboard)
            {
                port = -1;
                starboard = -1;
                for (int c = 0; c < _solid.GetLength(0); c++)
                {
                    if (!_solid[c, row]) continue;
                    if (port < 0) port = c;
                    starboard = c;
                }

                if (port < 0 || starboard - port < MIN_EDGE_SPAN_CELLS) return false;
                port++;
                starboard--;
                return _solid[port, row] && _solid[starboard, row];
            }

            public Vector3 Surface(int column, int row) =>
                new Vector3(X(column), _top[column, row] + LIFT_PER_LENGTH * Length, _zMin + row * _cell);

            private float X(int column) => _xMin + column * _cell;

            private void Cover(Vector3 a, Vector3 b, Vector3 c)
            {
                Mark(a);
                Mark(b);
                Mark(c);
                float area = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
                if (Mathf.Abs(area) < 1e-8f) return;
                int c0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.x, b.x, c.x) - _xMin) / _cell));
                int c1 = Mathf.Min(_top.GetLength(0) - 1, Mathf.FloorToInt((Mathf.Max(a.x, b.x, c.x) - _xMin) / _cell));
                int r0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.z, b.z, c.z) - _zMin) / _cell));
                int r1 = Mathf.Min(_top.GetLength(1) - 1, Mathf.FloorToInt((Mathf.Max(a.z, b.z, c.z) - _zMin) / _cell));
                for (int column = c0; column <= c1; column++)
                for (int row = r0; row <= r1; row++)
                {
                    float x = X(column);
                    float z = _zMin + row * _cell;
                    float wb = ((x - a.x) * (c.z - a.z) - (c.x - a.x) * (z - a.z)) / area;
                    float wc = ((b.x - a.x) * (z - a.z) - (x - a.x) * (b.z - a.z)) / area;
                    float wa = 1f - wb - wc;
                    if (wa < 0f || wb < 0f || wc < 0f) continue;
                    _top[column, row] = Mathf.Max(_top[column, row], wa * a.y + wb * b.y + wc * c.y);
                }
            }

            private void Mark(Vector3 point)
            {
                int column = Mathf.Clamp(Mathf.RoundToInt((point.x - _xMin) / _cell), 0, _top.GetLength(0) - 1);
                int row = Mathf.Clamp(Mathf.RoundToInt((point.z - _zMin) / _cell), 0, _top.GetLength(1) - 1);
                _top[column, row] = Mathf.Max(_top[column, row], point.y);
            }
        }

        private static MeshRenderer CreateLamp(Transform group, string name, Vector3 position, float size, Mesh quad, Material material)
        {
            var lamp = new GameObject(name) { layer = group.gameObject.layer };
            lamp.transform.SetParent(group, false);
            lamp.transform.localPosition = position;
            lamp.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            lamp.transform.localScale = Vector3.one * size;
            lamp.AddComponent<MeshFilter>().sharedMesh = quad;
            var renderer = lamp.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            renderer.allowOcclusionWhenDynamic = false;
            return renderer;
        }

        /// <summary>The shader sizes the lamp by the renderer's world scale; shrink only lamps above the cap.</summary>
        private static void CapSize(Transform lamp)
        {
            float worldSize = lamp.lossyScale.x;
            if (worldSize <= MAX_LAMP_WORLD_SIZE) return;
            lamp.localScale *= MAX_LAMP_WORLD_SIZE / worldSize;
        }

        private static MeshRenderer[] Lamps(WeaponPowerBeaconComponent component)
        {
            SerializedProperty beacons = new SerializedObject(component).FindProperty(BEACONS_PROPERTY);
            return Enumerable.Range(0, beacons.arraySize)
                .Select(i => (MeshRenderer)beacons.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
        }

        private static void Bind(GameObject root, WeaponPowerBeaconComponent component)
        {
            var bindings = new SerializedObject(root.GetComponent<EntityBindings>());
            bindings.FindProperty(BINDING_PROPERTY).objectReferenceValue = component;
            bindings.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void AddFogRenderers(FogVisibilityComponent fog, MeshRenderer[] lamps)
        {
            var serialized = new SerializedObject(fog);
            SerializedProperty renderers = serialized.FindProperty(FOG_RENDERERS_PROPERTY);
            var listed = new HashSet<Object>(Enumerable.Range(0, renderers.arraySize)
                .Select(i => renderers.GetArrayElementAtIndex(i).objectReferenceValue));
            foreach (MeshRenderer lamp in lamps)
            {
                if (listed.Contains(lamp)) continue;
                renderers.arraySize++;
                renderers.GetArrayElementAtIndex(renderers.arraySize - 1).objectReferenceValue = lamp;
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static int VariantDepth(string prefabPath)
        {
            int depth = 0;
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            for (GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(prefab); source != null;
                 source = PrefabUtility.GetCorrespondingObjectFromSource(source))
                depth++;
            return depth;
        }
    }
}
