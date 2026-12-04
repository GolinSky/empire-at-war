using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Platform.Camera
{
    public interface ICameraService
    {
        Vector3 CameraPosition { get; }
        Transform CameraTransform { get; }
        Vector3 CameraForward { get; }
        float FieldOfView { get; }
        UnityEngine.Camera SceneCamera { get; }
        /// <summary>Height the zoom spring is moving toward.</summary>
        float ZoomTargetHeight { get; }

        Vector3 GetWorldPoint(Vector2 screenPoint, Vector3 position);

        RaycastHit ScreenPointToRay(Vector2 screenPoint);

        int ScreenPointRaycastAll(Vector2 screenPoint, RaycastHit[] results);

        Vector3 WorldToViewportPoint(Vector3 currentPosition);

        Vector2 WorldToScreenPoint(Vector3 position);

        IReadOnlyList<Vector3> GetGroundFootprint(Vector2 mapMin, Vector2 mapMax);

        void MoveTo(Vector3 worldPoint);

        void SetPose(Vector3 position, Quaternion rotation);
        void RestorePose(Vector3 position, Quaternion rotation, float zoomTargetHeight);

        void SetCullingMask(LayerMask mask);
    }
}
