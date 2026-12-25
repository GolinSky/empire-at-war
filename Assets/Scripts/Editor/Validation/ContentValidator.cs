using System.Collections.Generic;
using System.Linq;

namespace EmpireAtWar.Editor.Validation
{
    /// <summary>Runs every content rule over a game's data.</summary>
    public static class ContentValidator
    {
        private static readonly IContentRule REQUIRED_DATA = new RequiredDataRule();

        private static readonly IContentRule[] RULES =
        {
            new ContentIdRule(),
            new UnitRule(),
            new StructureRule(),
            new WeaponRule(),
            new FactionRule(),
            new PlanetRule(),
            new GameDataRule()
        };

        /// <summary>Only the missing root data when some is missing: the other rules read all of it.</summary>
        public static IReadOnlyList<ContentFinding> Validate(ContentAssets content)
        {
            ContentFinding[] missing = REQUIRED_DATA.Check(content).ToArray();
            return missing.Length > 0 ? missing : RULES.SelectMany(rule => rule.Check(content)).ToArray();
        }
    }
}
