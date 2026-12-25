using System;
using System.Collections.Generic;
using EmpireAtWar.Core;

namespace EmpireAtWar.Editor.Validation
{
    /// <summary>The game has exactly one asset of every root data type.</summary>
    public sealed class RequiredDataRule : IContentRule
    {
        public const string ROOT = "data.root";

        public IEnumerable<ContentFinding> Check(ContentAssets content)
        {
            foreach ((Type type, Data asset) in content.GetRoots())
            {
                if (asset != null)
                {
                    continue;
                }

                string[] paths = ContentAssets.FindPaths(type);
                yield return ContentFinding.Error(ROOT, null,
                    $"The game needs exactly one {type.Name} asset, found {paths.Length}: [{string.Join(", ", paths)}]");
            }
        }
    }
}
