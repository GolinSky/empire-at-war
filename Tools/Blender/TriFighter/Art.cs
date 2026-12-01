// One-time Tri-Fighter art import. Mirrors Vulture importer settings; writes only TriFighter-owned paths.
// Precondition: FBX / albedo / icon already copied from Temp/SquadronImport/TriFighter/Output.
// unity command script eval --file Tools/Blender/TriFighter/Art.cs --auto-import true --timeout 300
using System.Linq;
using UnityEditor;
using UnityEngine;

const string FBX = "Assets/Art/Models/SeparatistShips/TriFighter/TriFighter.fbx";
const string ALBEDO = "Assets/Art/Textures/Models/SeparatistShips/TriFighter/TriFighter_Hull_Albedo.png";
const string ICON = "Assets/Art/Textures/Ui/Icons/SquadronIcon/Separatist/TriFighterIcon.png";
const string MATERIALS = "Assets/Art/Materials/Models/SeparatistShips/TriFighter/";
const string VULTURE_MATERIALS = "Assets/Art/Materials/Models/SeparatistShips/Vulture/";

AssetDatabase.Refresh();

void CopyTextureImporter(string donorPath, string path)
{
    var donor = (TextureImporter)AssetImporter.GetAtPath(donorPath);
    var target = (TextureImporter)AssetImporter.GetAtPath(path);
    var settings = new TextureImporterSettings();
    donor.ReadTextureSettings(settings);
    target.SetTextureSettings(settings);
    target.textureType = donor.textureType;
    target.spriteImportMode = donor.spriteImportMode;
    foreach (var platform in new[] { "DefaultTexturePlatform", "Standalone" })
    {
        var p = donor.GetPlatformTextureSettings(platform);
        if (platform == "DefaultTexturePlatform") target.SetPlatformTextureSettings(p);
        else if (p.overridden) target.SetPlatformTextureSettings(p);
    }
    target.SaveAndReimport();
}

CopyTextureImporter("Assets/Art/Textures/Models/SeparatistShips/Vulture/Vulture_Hull_Albedo.png", ALBEDO);
CopyTextureImporter("Assets/Art/Textures/Ui/Icons/SquadronIcon/Separatist/VultureIcon.png", ICON);

Material CopyMaterial(string donor, string name)
{
    var path = MATERIALS + name + ".mat";
    if (!AssetDatabase.LoadAssetAtPath<Material>(path)) AssetDatabase.CopyAsset(VULTURE_MATERIALS + donor + ".mat", path);
    var material = AssetDatabase.LoadAssetAtPath<Material>(path);
    material.name = name;
    return material;
}

var hull = CopyMaterial("Vulture_Hull", "TriFighter_Hull");
var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(ALBEDO);
hull.SetTexture("_BaseMap", albedo);
hull.SetTexture("_MainTex", albedo);
EditorUtility.SetDirty(hull);
var muzzle = CopyMaterial("Vulture_MuzzleFlashHelper", "TriFighter_MuzzleFlashHelper");
var collision = CopyMaterial("Vulture_Collision", "TriFighter_Collision");
AssetDatabase.SaveAssets();

var donorModel = (ModelImporter)AssetImporter.GetAtPath("Assets/Art/Models/SeparatistShips/Vulture/Vulture.fbx");
var model = (ModelImporter)AssetImporter.GetAtPath(FBX);
model.globalScale = donorModel.globalScale;
model.useFileScale = donorModel.useFileScale;
model.bakeAxisConversion = donorModel.bakeAxisConversion;
model.meshCompression = donorModel.meshCompression;
model.isReadable = false;
model.importBlendShapes = donorModel.importBlendShapes;
model.importCameras = false;
model.importLights = false;
model.importVisibility = donorModel.importVisibility;
model.weldVertices = donorModel.weldVertices;
model.generateSecondaryUV = false;
model.sortHierarchyByName = donorModel.sortHierarchyByName;
model.importAnimation = false;
model.animationType = ModelImporterAnimationType.None;
model.materialImportMode = donorModel.materialImportMode;
model.materialLocation = donorModel.materialLocation;
model.SaveAndReimport();

var remapped = new System.Collections.Generic.List<string>();
foreach (var source in AssetDatabase.LoadAllAssetsAtPath(FBX).OfType<Material>().Select(m => m.name).Distinct()
    .Concat(model.GetExternalObjectMap().Keys.Where(k => k.type == typeof(Material)).Select(k => k.name)).Distinct().ToArray())
{
    var target = source.Contains("_9b77a3b74cbd") ? hull : source.Contains("_a4028ae69304") ? collision : muzzle;
    model.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), source), target);
    remapped.Add(source + "->" + target.name);
}
model.SaveAndReimport();
AssetDatabase.SaveAssets();
return string.Join("\n", remapped);
