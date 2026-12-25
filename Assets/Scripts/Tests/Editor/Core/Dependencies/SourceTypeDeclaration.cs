namespace EmpireAtWar.Tests.Editor
{
    // One top-level type found in a source file. Folder is relative to Assets/Scripts, or Game/... for Assets/Game
    // ('/' separators), for project code; IsProject is false for third-party code that also compiles into Assembly-CSharp.
    internal sealed class SourceTypeDeclaration
    {
        public SourceTypeDeclaration(string fullName, string filePath, string folder, bool isProject)
        {
            FullName = fullName;
            FilePath = filePath;
            Folder = folder;
            IsProject = isProject;
        }

        public string FullName { get; }
        public string FilePath { get; }
        public string Folder { get; }
        public bool IsProject { get; }
    }
}
