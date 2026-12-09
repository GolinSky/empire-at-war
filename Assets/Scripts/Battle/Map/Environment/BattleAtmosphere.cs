using UnityEngine;
using UnityEngine.Rendering;

namespace EmpireAtWar.Battle.Map
{
    public sealed class BattleAtmosphere : MonoBehaviour
    {
        [SerializeField] private Light sun;
        [SerializeField] private Volume gradeVolume;
        [SerializeField] private LensFlareComponentSRP sunFlare;

        public void Apply(PlanetAtmosphere atmosphere, LensFlareDataSRP flare)
        {
            sun.color = atmosphere.SunColor;
            sun.intensity = atmosphere.SunIntensity;
            sunFlare.lensFlareData = flare;
            RenderSettings.ambientSkyColor = atmosphere.AmbientSky;
            RenderSettings.ambientEquatorColor = atmosphere.AmbientEquator;
            RenderSettings.ambientGroundColor = atmosphere.AmbientGround;
            gradeVolume.sharedProfile = atmosphere.Grade;
        }
    }
}
