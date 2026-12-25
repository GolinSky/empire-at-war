namespace EmpireAtWar.Tests.Editor
{
    // One top-level type found in a source file. Folder is relative to Assets/Scripts, or Game/... for Assets/Game
    // ('/' separators).
    internal sealed class SourceTypeDeclaration
    {
        public SourceTypeDeclaration(string fullName, string filePath, string folder)
        {
            FullName = fullName;
            FilePath = filePath;
            Folder = folder;
        }

        public string FullName { get; }
        public string FilePath { get; }
        public string Folder { get; }
    }
}
