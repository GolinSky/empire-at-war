namespace EmpireAtWar.Tests.Editor
{
    // A top-level production type with its target module ("Battle/Combat", "Ui/Hud") and the type facts the rules need.
    internal sealed class ProductionType
    {
        public ProductionType(string fullName, string module, bool isMonoBehaviour, bool isInstaller, bool isModel)
        {
            FullName = fullName;
            Module = module;
            IsMonoBehaviour = isMonoBehaviour;
            IsInstaller = isInstaller;
            IsModel = isModel;
        }

        public string FullName { get; }
        public string Module { get; }
        public bool IsMonoBehaviour { get; }
        public bool IsInstaller { get; }
        public bool IsModel { get; }

        public string Layer
        {
            get
            {
                int slash = Module.IndexOf('/');
                return slash < 0 ? Module : Module.Substring(0, slash);
            }
        }
    }
}
