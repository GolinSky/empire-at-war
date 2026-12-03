namespace EmpireAtWar.Battle.Map
{
    /// <summary>Player-facing planet names; the enum name where it already reads well.</summary>
    public static class PlanetDisplayNames
    {
        public static string Get(PlanetType planet) => planet switch
        {
            PlanetType.AbregadoRae => "Abregado-Rae",
            PlanetType.AetenII => "Aeten II",
            PlanetType.AlzocIII => "Alzoc III",
            PlanetType.MonCalamari => "Mon Calamari",
            PlanetType.NalHutta => "Nal Hutta",
            _ => planet.ToString()
        };
    }
}
