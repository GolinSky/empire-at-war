using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Editor.ContentCreation
{
    /// <summary>The identity a create command gave out, and its new assets (the table when the content is only a row).</summary>
    public sealed class CreatedContent
    {
        public int Id { get; }
        public string Key { get; }
        public IReadOnlyList<Object> Assets { get; }

        internal CreatedContent(ContentIdentity identity, params Object[] assets)
        {
            Id = identity.Id;
            Key = identity.Key;
            Assets = assets;
        }
    }
}
