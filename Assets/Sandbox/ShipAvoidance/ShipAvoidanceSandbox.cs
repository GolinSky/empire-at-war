using System;
using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Sandbox.ShipAvoidance
{
    /// <summary>
    /// Watchable test of the N:ORCA library with real ship values. Press Play, pick a scenario on the left.
    /// Cyan = steers around others, yellow = holds its course, grey = standing, red = overlapping another hull.
    /// </summary>
    public sealed class ShipAvoidanceSandbox : MonoBehaviour
    {
        private const float FIXED_STEP = 0.02f;
        private const float CAMERA_HEIGHT = 2000f;
        private const float CAMERA_MARGIN = 1.15f;
        private const float PANEL_WIDTH = 330f;
        private static readonly int[] TIME_SCALES = { 1, 2, 4, 8 };
        private static readonly Color STEERS_COLOR = new Color(0.2f, 0.85f, 1f);
        private static readonly Color HOLDS_COLOR = new Color(1f, 0.85f, 0.2f);
        private static readonly Color STANDING_COLOR = new Color(0.6f, 0.6f, 0.6f);
        private static readonly Color OVERLAP_COLOR = new Color(1f, 0.2f, 0.2f);

        [SerializeField] private SandboxShipClasses classes;
        [SerializeField] private SandboxShipView viewPrefab;
        [SerializeField] private Camera overviewCamera;
        [SerializeField] private SandboxScenario scenario;
        [SerializeField] private bool avoidanceEnabled = true;
        [Tooltip("On = capitals also steer by the library. Off = capitals hold their course.")]
        [SerializeField] private bool everyoneSteers = true;
        [SerializeField] private int timeScale = 1;

        private readonly List<SandboxShipView> _views = new List<SandboxShipView>();
        private ShipAvoidanceSandboxSimulation _simulation;
        private float _pendingTime;

        private void Start()
        {
            Restart();
        }

        private void Update()
        {
            _simulation.AvoidanceEnabled = avoidanceEnabled;
            _simulation.EveryoneSteers = everyoneSteers;
            _pendingTime += Time.deltaTime * timeScale;
            while (_pendingTime >= FIXED_STEP)
            {
                _simulation.Step(FIXED_STEP);
                _pendingTime -= FIXED_STEP;
            }

            Render();
        }

        private void OnDestroy()
        {
            _simulation.Dispose();
        }

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(10f, 10f, PANEL_WIDTH, Screen.height - 20f), GUI.skin.box);
            foreach (SandboxScenario option in (SandboxScenario[])Enum.GetValues(typeof(SandboxScenario)))
            {
                if (GUILayout.Button((option == scenario ? "> " : "") + option))
                {
                    scenario = option;
                    Restart();
                }
            }

            GUILayout.Space(8f);
            avoidanceEnabled = GUILayout.Toggle(avoidanceEnabled, " Avoidance (N:ORCA) on");
            everyoneSteers = GUILayout.Toggle(everyoneSteers, " Capitals steer too");
            GUILayout.BeginHorizontal();
            foreach (int option in TIME_SCALES)
            {
                if (GUILayout.Toggle(timeScale == option, "x" + option, GUI.skin.button))
                {
                    timeScale = option;
                }
            }

            GUILayout.EndHorizontal();
            if (GUILayout.Button("Restart"))
            {
                Restart();
            }

            GUILayout.Space(8f);
            GUILayout.Label($"Time: {_simulation.Elapsed:0.0} s");
            GUILayout.Label($"Arrived: {_simulation.ArrivedCount} / {_simulation.Ships.Count}");
            GUILayout.Label($"Overlap: {_simulation.OverlapShipSeconds:0.0} ship-seconds");
            GUILayout.Label($"Closest approach: {_simulation.ClosestApproach:0.00} of both radii (1 = touching)");
            GUILayout.Space(8f);
            GUILayout.Label("Cyan = steers around others\nYellow = holds its course\nGrey = standing\nRed = overlapping");
            GUILayout.EndArea();
        }

        private void Restart()
        {
            if (_simulation != null)
            {
                _simulation.Dispose();
            }

            foreach (SandboxShipView view in _views)
            {
                Destroy(view.gameObject);
            }

            _views.Clear();
            _pendingTime = 0f;
            _simulation = new ShipAvoidanceSandboxSimulation();
            SandboxScenarios.Build(scenario, classes, _simulation);
            foreach (SandboxShip ship in _simulation.Ships)
            {
                SandboxShipView view = Instantiate(viewPrefab, transform);
                view.Bind(ship.Class);
                _views.Add(view);
            }

            FrameCamera();
            Render();
        }

        private void Render()
        {
            for (int i = 0; i < _views.Count; i++)
            {
                SandboxShip ship = _simulation.Ships[i];
                Color color = ship.IsOverlapping ? OVERLAP_COLOR
                    : ship.HasArrived ? STANDING_COLOR
                    : ship.Steers ? STEERS_COLOR
                    : HOLDS_COLOR;
                _views[i].Show(new Vector3(ship.Position.x, ship.Class.PivotHeight, ship.Position.y),
                    ship.Heading, color);
            }
        }

        private void FrameCamera()
        {
            Bounds bounds = new Bounds(ToWorld(_simulation.Ships[0].Position), Vector3.zero);
            foreach (SandboxShip ship in _simulation.Ships)
            {
                Vector3 reach = Vector3.one * (ship.Class.Radius * 2f);
                bounds.Encapsulate(new Bounds(ToWorld(ship.Position), reach));
                bounds.Encapsulate(new Bounds(ToWorld(ship.Destination), reach));
            }

            Transform cameraTransform = overviewCamera.transform;
            cameraTransform.position = new Vector3(bounds.center.x, CAMERA_HEIGHT, bounds.center.z);
            float halfHeight = Mathf.Max(bounds.extents.z, bounds.extents.x / overviewCamera.aspect);
            overviewCamera.orthographicSize = halfHeight * CAMERA_MARGIN;
        }

        private static Vector3 ToWorld(Vector2 planar)
        {
            return new Vector3(planar.x, 0f, planar.y);
        }
    }
}
