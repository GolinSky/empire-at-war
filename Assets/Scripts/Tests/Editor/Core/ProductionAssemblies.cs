using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace EmpireAtWar.Tests.Editor
{
    // The runtime assemblies that hold project code: the reusable part and this game.
    internal static class ProductionAssemblies
    {
        private static readonly string[] NAMES = { "RtsCore", "EmpireAtWar.Game" };

        public static IReadOnlyList<Assembly> All { get; } = AppDomain.CurrentDomain.GetAssemblies()
            .Where(assembly => NAMES.Contains(assembly.GetName().Name)).ToArray();
    }
}
