using System.Collections.Generic;
using EmpireAtWar.Battle.Health;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.SpaceStations
{
    /// <summary>
    /// One mount's separate artwork breaking off when its hardpoint is destroyed. The art's hull renderers switch
    /// to Ship Wreck copies of their materials: the shader drifts the part away from the station, tumbles it and
    /// dissolves it. Helper children without hull renderers (light overlays) hide at once. Restore undoes it all.
    /// </summary>
    public sealed class StationMountWreck
    {
        private readonly GameObject _art;
        private readonly Renderer[] _renderers;
        private readonly Material[][] _sourceMaterials;
        private readonly Material[][] _wreckMaterials;
        private readonly List<GameObject> _helpers = new List<GameObject>();
        private readonly List<GameObject> _hiddenHelpers = new List<GameObject>();

        public bool IsBroken { get; private set; }

        /// <param name="hullRenderers">The level model's hull renderers; those under <paramref name="art"/> break off.</param>
        public StationMountWreck(GameObject art, IReadOnlyList<Renderer> hullRenderers)
        {
            _art = art;
            List<Renderer> renderers = new List<Renderer>();
            foreach (Renderer hullRenderer in hullRenderers)
            {
                if (hullRenderer.transform.IsChildOf(art.transform)) renderers.Add(hullRenderer);
            }

            _renderers = renderers.ToArray();
            _sourceMaterials = new Material[_renderers.Length][];
            _wreckMaterials = new Material[_renderers.Length][];
            for (int i = 0; i < _renderers.Length; i++)
            {
                _sourceMaterials[i] = _renderers[i].sharedMaterials;
            }

            if (_renderers.Length > 0) CollectHelpers(art.transform);
        }

        /// <summary>
        /// Starts the wreck at <paramref name="startTime"/> (the shader's _Time.y clock). Art without hull
        /// renderers has nothing to float and hides instead.
        /// </summary>
        public void Break(Shader wreckShader, UnitWreckData data, Vector3 stationCenter, float startTime, float seed)
        {
            if (IsBroken) return;
            IsBroken = true;
            if (_renderers.Length == 0)
            {
                _art.SetActive(false);
                return;
            }

            Bounds bounds = _renderers[0].bounds;
            for (int i = 1; i < _renderers.Length; i++)
            {
                bounds.Encapsulate(_renderers[i].bounds);
            }

            // One part, cut off on the station side: the shader treats it as an outer part and drifts it outward.
            Vector3 outward = bounds.center - stationCenter;
            outward.y = 0f;
            Vector3 axis = outward.sqrMagnitude > 0.0001f ? outward.normalized : _art.transform.forward;
            float distance = Vector3.Dot(bounds.center - stationCenter, axis);
            Vector3 extents = bounds.extents;
            float radius = Mathf.Abs(axis.x) * extents.x + Mathf.Abs(axis.y) * extents.y + Mathf.Abs(axis.z) * extents.z + 0.01f;
            Vector4 cuts = new Vector4(distance - radius, WreckMaterialProperties.NO_CUT,
                WreckMaterialProperties.NO_CUT, WreckMaterialProperties.NO_CUT);
            float travel = data.MaxTravel + extents.magnitude;

            for (int i = 0; i < _renderers.Length; i++)
            {
                Material[] materials = GetWreckMaterials(i, wreckShader);
                foreach (Material material in materials)
                {
                    WreckMaterialProperties.SetCutFrame(material, axis, stationCenter, cuts,
                        -(distance + radius), distance + radius, seed);
                    WreckMaterialProperties.SetTimingAndLook(material, startTime, data);
                }

                Renderer renderer = _renderers[i];
                renderer.sharedMaterials = materials;
                // The shader moves the vertices: grow the culling bounds over the whole drift.
                Bounds local = renderer.localBounds;
                local.Expand(2f * travel / renderer.transform.lossyScale.x);
                renderer.localBounds = local;
            }

            foreach (GameObject helper in _helpers)
            {
                if (!helper.activeSelf) continue;
                helper.SetActive(false);
                _hiddenHelpers.Add(helper);
            }
        }

        public void Restore()
        {
            if (!IsBroken) return;
            IsBroken = false;
            if (_renderers.Length == 0)
            {
                _art.SetActive(true);
                return;
            }

            for (int i = 0; i < _renderers.Length; i++)
            {
                _renderers[i].sharedMaterials = _sourceMaterials[i];
                _renderers[i].ResetLocalBounds();
            }

            foreach (GameObject helper in _hiddenHelpers)
            {
                helper.SetActive(true);
            }

            _hiddenHelpers.Clear();
        }

        /// <summary>Destroys the wreck material copies; call when the station view is destroyed.</summary>
        public void Dispose()
        {
            Restore();
            foreach (Material[] materials in _wreckMaterials)
            {
                if (materials == null) continue;
                foreach (Material material in materials)
                {
                    Object.Destroy(material);
                }
            }
        }

        // Same property names as Ship Lit, so textures, colors and livery settings carry over (as ShipWreckBuilder).
        private Material[] GetWreckMaterials(int index, Shader wreckShader)
        {
            if (_wreckMaterials[index] != null) return _wreckMaterials[index];

            Material[] sources = _sourceMaterials[index];
            Material[] materials = new Material[sources.Length];
            for (int slot = 0; slot < sources.Length; slot++)
            {
                materials[slot] = new Material(sources[slot]) { shader = wreckShader, name = sources[slot].name + "_MountWreck" };
            }

            _wreckMaterials[index] = materials;
            return materials;
        }

        // A child whose subtree holds no breaking renderer is a helper; one that does is searched further.
        private void CollectHelpers(Transform node)
        {
            foreach (Transform child in node)
            {
                if (ContainsRenderer(child)) CollectHelpers(child);
                else _helpers.Add(child.gameObject);
            }
        }

        private bool ContainsRenderer(Transform node)
        {
            foreach (Renderer renderer in _renderers)
            {
                if (renderer.transform.IsChildOf(node)) return true;
            }

            return false;
        }
    }
}
