using System;
using EmpireAtWar.Battle.Map;
using UnityEngine;

namespace EmpireAtWar.Ui.Menu.Skirmish
{
    [Serializable]
    public sealed class PlanetGalleryEntry
    {
        [SerializeField] private PlanetDefinition planet;
        [SerializeField, Tooltip("Picture of the planet itself.")] private Texture2D picture;
        [SerializeField, Tooltip("Example of a generated map.")] private Texture2D mapPattern;

        public PlanetDefinition Planet => planet;
        public Texture2D Picture => picture;
        public Texture2D MapPattern => mapPattern;
    }
}
