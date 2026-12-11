using System;
using UnityEngine;

namespace EmpireAtWar.Sandbox.ShipAvoidance
{
    /// <summary>Start positions and destinations of each scenario. Layout numbers are test inputs.</summary>
    public static class SandboxScenarios
    {
        private const float EAST = 90f;
        private const float WEST = 270f;
        private const float NORTH = 0f;

        public static void Build(SandboxScenario scenario, SandboxShipClasses classes,
            ShipAvoidanceSandboxSimulation simulation)
        {
            switch (scenario)
            {
                case SandboxScenario.CorvettesHeadOn:
                    simulation.Add(classes.Corvette, new Vector2(-300f, 0f), EAST, new Vector2(300f, 0f));
                    simulation.Add(classes.Corvette, new Vector2(300f, 0f), WEST, new Vector2(-300f, 0f));
                    break;

                case SandboxScenario.CorvetteGroupsCrossing:
                    AddBlock(simulation, classes.Corvette, new Vector2(-400f, 0f), EAST, new Vector2(800f, 0f));
                    AddBlock(simulation, classes.Corvette, new Vector2(0f, -400f), NORTH, new Vector2(0f, 800f));
                    break;

                case SandboxScenario.GroupThroughStandingShips:
                    // A picket line: corvettes fit through the gaps, cruisers must go around the ends.
                    for (int i = 0; i < 4; i++)
                    {
                        Vector2 spot = new Vector2(0f, -150f + i * 100f);
                        simulation.Add(classes.Cruiser, spot, NORTH, spot);
                    }

                    for (int i = 0; i < 5; i++)
                    {
                        Vector2 start = new Vector2(-500f, -120f + i * 60f);
                        simulation.Add(classes.Corvette, start, EAST, start + new Vector2(1000f, 0f));
                    }

                    for (int i = 0; i < 3; i++)
                    {
                        Vector2 start = new Vector2(-650f, -100f + i * 100f);
                        simulation.Add(classes.Cruiser, start, EAST, start + new Vector2(1300f, 0f));
                    }

                    break;

                case SandboxScenario.CapitalsHeadOn:
                    simulation.Add(classes.Capital, new Vector2(-600f, 0f), EAST, new Vector2(600f, 0f));
                    simulation.Add(classes.HeroCapital, new Vector2(600f, 0f), WEST, new Vector2(-600f, 0f));
                    break;

                case SandboxScenario.HeavyCruisersAcrossCapital:
                    simulation.Add(classes.Capital, new Vector2(-500f, 0f), EAST, new Vector2(500f, 0f));
                    AddColumn(simulation, classes.HeavyCruiser, 4);
                    break;

                case SandboxScenario.DifferentHeights:
                    // Corvettes fly far above the capital: nobody should react.
                    simulation.Add(classes.Capital, new Vector2(-300f, 0f), EAST, new Vector2(500f, 0f));
                    AddColumn(simulation, classes.Corvette, 6);
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(scenario), scenario, null);
            }
        }

        // 3 x 2 ships flying side by side.
        private static void AddBlock(ShipAvoidanceSandboxSimulation simulation, SandboxShipClass shipClass,
            Vector2 center, float heading, Vector2 travel)
        {
            float spacing = shipClass.Radius * 3f;
            Vector2 forward = travel.normalized;
            Vector2 side = new Vector2(forward.y, -forward.x);
            for (int row = 0; row < 2; row++)
            {
                for (int file = -1; file <= 1; file++)
                {
                    Vector2 start = center - forward * (row * spacing) + side * (file * spacing);
                    simulation.Add(shipClass, start, heading, start + travel);
                }
            }
        }

        // Ships in a line ahead, flying north across the capital's path.
        private static void AddColumn(ShipAvoidanceSandboxSimulation simulation, SandboxShipClass shipClass,
            int count)
        {
            float spacing = shipClass.Radius * 3f;
            for (int i = 0; i < count; i++)
            {
                Vector2 start = new Vector2(0f, -700f - i * spacing);
                simulation.Add(shipClass, start, NORTH, start + new Vector2(0f, 1400f));
            }
        }
    }
}
