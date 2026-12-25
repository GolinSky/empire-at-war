using System;
using System.Collections.Generic;
using System.Linq;

namespace EmpireAtWar.Editor.ContentCreation
{
    /// <summary>Id, key and player-facing name of new content. Ids are saved and sent, so a gap is never filled.</summary>
    internal readonly struct ContentIdentity
    {
        public int Id { get; }
        public string Key { get; }
        public string DisplayName { get; }

        private ContentIdentity(int id, string key, string displayName)
        {
            Id = id;
            Key = key;
            DisplayName = displayName;
        }

        public static ContentIdentity Create(string kind, string name, IEnumerable<int> usedIds, IEnumerable<string> usedKeys)
        {
            string key = ToKey(name);
            // Keys become file names, which ignore case on Windows.
            string taken = usedKeys.FirstOrDefault(used => string.Equals(used, key, StringComparison.OrdinalIgnoreCase));
            if (taken != null)
            {
                throw new ContentCreationException($"The {kind} key '{key}' is already used by '{taken}'. Choose another name.");
            }

            return new ContentIdentity(usedIds.DefaultIfEmpty(-1).Max() + 1, key, name.Trim());
        }

        /// <summary>The name without spaces.</summary>
        public static string ToKey(string name)
        {
            string key = string.Concat((name ?? "").Where(character => !char.IsWhiteSpace(character)));
            if (key.Length == 0 || key.Any(character => !char.IsLetterOrDigit(character) && character != '_' && character != '-'))
            {
                throw new ContentCreationException($"'{name}' is not a usable name: use letters, digits, spaces, '-' and '_'.");
            }

            return key;
        }
    }
}
