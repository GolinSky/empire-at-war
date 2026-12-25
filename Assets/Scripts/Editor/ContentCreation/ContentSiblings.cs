using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Editor.Validation;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Editor.ContentCreation
{
    /// <summary>What the existing content of a kind has in common, so new content follows it.</summary>
    internal static class ContentSiblings
    {
        /// <summary>The value most siblings have; the type's default when there are none.</summary>
        public static T GetMostCommon<T>(IEnumerable<T> values) =>
            values.GroupBy(value => value).OrderByDescending(group => group.Count())
                .Select(group => group.Key).FirstOrDefault();

        /// <summary>The shared table most siblings use, else the first one in the project; null when it has none.</summary>
        public static T GetSharedAsset<T>(IEnumerable<T> used) where T : Object
        {
            T shared = GetMostCommon(used.Where(asset => asset != null));
            return shared != null
                ? shared
                : ContentAssets.FindPaths(typeof(T)).Select(AssetDatabase.LoadAssetAtPath<T>).FirstOrDefault();
        }
    }
}
