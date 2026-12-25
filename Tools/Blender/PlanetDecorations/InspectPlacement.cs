using System;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Game.Content;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
public static class InspectPlanetDecorations
{
 public static string Main()
 {
  var settings=AssetDatabase.LoadAssetAtPath<MapGenerationSettings>("Assets/Settings/Data/Models/Map/MapGenerationSettings.asset");
  var sites=AssetDatabase.LoadAssetAtPath<CaptureSiteData>("Assets/Settings/Data/Models/CaptureSites/CaptureSiteData.asset");
  var mine=AssetDatabase.LoadAssetAtPath<CaptureSiteComponent>("Assets/Prefabs/View/CaptureSites/CaptureSite.prefab");
  float radius=sites.GetSettings(CaptureSiteKind.Mining).Radius * Mathf.Max(Mathf.Abs(mine.transform.lossyScale.x),Mathf.Abs(mine.transform.lossyScale.z));
  var generator=new MapLayoutGenerator(settings,new MapFeatureRadii(AssetDatabase.LoadAssetAtPath<ReinforcementZoneComponent>("Assets/Prefabs/View/ReinforcementZones/ReinforcementZone.prefab").Radius,radius,AssetDatabase.LoadAssetAtPath<ReinforcementZoneComponent>("Assets/Prefabs/View/ReinforcementZones/MainReinforcementZone.prefab").Radius,AssetDatabase.LoadAssetAtPath<CaptureSiteComponent>("Assets/Prefabs/View/CaptureSites/MerchantDockCaptureSite.prefab").HullRadius));
  var players=new[]{new PlayerSlot(new PlayerId(0),new TeamId(0),KnownFactions.REPUBLIC,PlayerController.Human,EnemyAiDifficulty.Medium,0),new PlayerSlot(new PlayerId(1),new TeamId(1),KnownFactions.SEPARATIST,PlayerController.Ai,EnemyAiDifficulty.Medium,1)};
  var report=new JArray();
  foreach(var planet in new[]{"Kuat","Tatooine","Kessel"}.Select(settings.PlanetCatalog.GetByKey))
  foreach(MapSize size in Enum.GetValues(typeof(MapSize)))
  {
   var layout=generator.Generate(size,players,new System.Random(7),7,planet.PlanetType,MapSpec.NO_DOCK_LIMIT);
   report.Add(new JObject{["planet"]=planet.Key,["size"]=size.ToString(),["seed"]=7,["count"]=layout.Decorations.Count,["boundsMin"]=layout.SizeRange.Min.ToString(),["boundsMax"]=layout.SizeRange.Max.ToString(),["spots"]=new JArray(layout.Decorations.Select(s=>new JObject{["prefab"]=s.Prefab.name,["x"]=s.Position.x,["z"]=s.Position.z,["scale"]=s.Scale,["radius"]=s.Radius}))});
  }
  File.WriteAllText("Tools/Blender/PlanetDecorations/PlacementEvidence.json",report.ToString());
  return report.ToString();
 }
}
