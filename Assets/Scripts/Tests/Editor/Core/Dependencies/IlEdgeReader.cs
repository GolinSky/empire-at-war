using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

namespace EmpireAtWar.Tests.Editor
{
    // Reads compiled assemblies with Mono.Cecil and returns, for every top-level type, the outermost types it names.
    // Known blind spots (the compiler leaves no type token):
    // - const fields and enum literals are inlined (X.SOME_CONST); enum types still show through fields, parameters,
    //   locals and attribute arguments;
    // - nameof(X) and string keys compile to strings (rename-safety tests cover string keys);
    // - reflection by string (Type.GetType) — no production use today.
    internal static class IlEdgeReader
    {
        public static Dictionary<string, HashSet<string>> Read(IEnumerable<string> assemblyPaths)
        {
            Dictionary<string, HashSet<string>> edges = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            foreach (string assemblyPath in assemblyPaths)
            {
                using (DefaultAssemblyResolver resolver = CreateResolver(assemblyPath))
                using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(assemblyPath,
                           new ReaderParameters { InMemory = true, ReadSymbols = false, AssemblyResolver = resolver }))
                {
                    foreach (TypeDefinition type in assembly.MainModule.Types)
                    {
                        HashSet<string> targets = new HashSet<string>(StringComparer.Ordinal);
                        new TypeReferenceCollector(targets).AddTypeDefinition(type);
                        targets.Remove(type.FullName);
                        edges[type.FullName] = targets;
                    }
                }
            }
            return edges;
        }

        // Enum-typed attribute arguments from other assemblies need their assembly resolved to decode the blob.
        private static DefaultAssemblyResolver CreateResolver(string assemblyPath)
        {
            DefaultAssemblyResolver resolver = new DefaultAssemblyResolver();
            IEnumerable<string> directories = AppDomain.CurrentDomain.GetAssemblies()
                .Where(loaded => !loaded.IsDynamic && !string.IsNullOrEmpty(loaded.Location))
                .Select(loaded => Path.GetDirectoryName(loaded.Location))
                .Append(Path.GetDirectoryName(assemblyPath))
                .Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (string directory in directories)
                resolver.AddSearchDirectory(directory);
            return resolver;
        }
    }
}
