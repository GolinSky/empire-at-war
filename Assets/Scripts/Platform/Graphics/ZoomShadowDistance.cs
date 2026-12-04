using System;
using System.Collections.Generic;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Camera;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace EmpireAtWar.Platform.Graphics
{
    /// <summary>Fits the main light's shadow distance to the ground the battle camera shows. URP does not blend
    /// cascades, so a fixed distance lets cascade borders sweep across ships while zooming; a fitted distance
    /// scales shadow sharpness smoothly with zoom instead.</summary>
    [LifecycleOrder(LateTick = LifecycleOrders.SHADOW_DISTANCE_LATE_TICK)]
    public sealed class ZoomShadowDistance : ILateTickable, IDisposable
    {
        // Casters just past the top edge still shade the view.
        private const float DEPTH_MARGIN_SCALE = 1.25f;
        private const float DEPTH_MARGIN = 150f;
        private const float MIN_SHADOW_DISTANCE = 300f;
        // Ships fly well below the camera's y = 0 ground: the Deep height tier reaches -626 (Executor), and
        // hulls extend below their pivot. Fitting to y = 0 left low ships past the shadow distance.
        private const float GROUND_HEIGHT = -700f;
        // A top-edge ray this flat or above the horizon sees past any fitted distance.
        private const float MIN_DOWNWARD_RAY = 0.01f;

        private static readonly Vector3 TOP_EDGE_VIEWPORT = new(0.5f, 1f, 0f);

        private readonly ICameraService _camera;
        // Authored distance per runtime pipeline clone; a quality change swaps the active clone.
        private readonly Dictionary<UniversalRenderPipelineAsset, float> _authoredDistances = new();

        public ZoomShadowDistance(ICameraService camera)
        {
            _camera = camera;
        }

        public void LateTick()
        {
            var pipeline = (UniversalRenderPipelineAsset)QualitySettings.renderPipeline;
            // Write only GraphicsSettingsApplier's DontSave clones: in the Editor the authored asset would keep
            // the fitted value and be saved with it.
            if ((pipeline.hideFlags & HideFlags.DontSave) == 0)
            {
                return;
            }

            if (!_authoredDistances.TryGetValue(pipeline, out float authoredDistance))
            {
                authoredDistance = pipeline.shadowDistance;
                _authoredDistances.Add(pipeline, authoredDistance);
            }

            float fitted = VisibleGroundDepth() * DEPTH_MARGIN_SCALE + DEPTH_MARGIN;
            pipeline.shadowDistance = Mathf.Clamp(fitted, MIN_SHADOW_DISTANCE, authoredDistance);
        }

        public void Dispose()
        {
            foreach (KeyValuePair<UniversalRenderPipelineAsset, float> entry in _authoredDistances)
            {
                // Quality clones are destroyed when the app closes; a battle can end first.
                if (entry.Key != null)
                {
                    entry.Key.shadowDistance = entry.Value;
                }
            }

            _authoredDistances.Clear();
        }

        // View depth (URP measures shadow distance along the camera forward) of the ground under the top screen edge.
        private float VisibleGroundDepth()
        {
            UnityEngine.Camera camera = _camera.SceneCamera;
            Ray ray = camera.ViewportPointToRay(TOP_EDGE_VIEWPORT);
            float height = ray.origin.y - GROUND_HEIGHT;
            if (height <= 0f || ray.direction.y > -MIN_DOWNWARD_RAY)
            {
                return float.PositiveInfinity;
            }

            float rayLength = height / -ray.direction.y;
            return Vector3.Dot(ray.direction, camera.transform.forward) * rayLength;
        }
    }
}
