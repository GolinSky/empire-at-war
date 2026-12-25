using System;

namespace EmpireAtWar.Game.Editor.Packaging
{
    /// <summary>
    /// <c>Tools/RtsCore/package-manifest.json</c>. Every path is a file or folder under the project root;
    /// <c>*</c> stands for any part of one name.
    /// </summary>
    [Serializable]
    public sealed class PackageManifest
    {
        public string name;
        public string displayName;
        public string description;
        public string author;
        public string version;

        // Copied whole. Code and vendor code are only separated for the report.
        public string[] codeRoots;
        public string[] vendorRoots;
        public string[] assetRoots;

        // Left out of the roots, but copied when a root asset uses it.
        public string[] excluded;
        // This game's content: never copied, a use of it is reported as a leak.
        public string[] contentFolders;
        // Unit, faction and planet names that are also plain words.
        public string[] ignoredContentNames;
    }
}
