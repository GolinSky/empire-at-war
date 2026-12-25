using System.Collections.Generic;

namespace EmpireAtWar.Editor.Validation
{
    /// <summary>One group of content rules. A rule reports; it never changes an asset.</summary>
    public interface IContentRule
    {
        IEnumerable<ContentFinding> Check(ContentAssets content);
    }
}
