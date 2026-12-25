using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Editor.Balance;
using EmpireAtWar.Game.Content;
using EmpireAtWar.Platform.Audio;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using Object = UnityEngine.Object;

// Builds the two Underworld hero fighters (Bossk's Hound's Tooth, IG-88's IG-2000): squadron view, placement preview and
// data from hero donors, then their own rows in the shared registries. Absolute values; safe to run again.
// unity command script run --file Tools/Blender/UnderworldHeroFighters/Integrate.cs --entry HeroFighterIntegration.Apply --json
public static class HeroFighterIntegration
{
    private const string PREFABS = "Assets/Prefabs/Models/Squadrons/";
    private const string DATA = "Assets/Settings/Data/Squadron/";
    private const string PREVIEWS = "Assets/Prefabs/Ui/Reinforcement/";
    private const string ICONS = "Assets/Art/Textures/Ui/Icons/SquadronIcon/Underworld/";
    // One hero craft with one laser mount; the view of every single-fighter hero has this layout.
    private const string VIEW_DONOR = "PloKoonDelta7B";
    // Fighter missile launchers are run-only mounts (FighterTorpedoHardPoint); the Clone Z-95 carries one per craft.
    private const string MISSILE_DONOR = "CloneZ95";
    private const float LASER_YAW = 22.5f; // Slave I
    private static readonly Color RED_BOLT = new Color(1f, 0.19f, 0.16f, 1f); // Plo Koon's red; both source craft fire red

    private sealed class Weapon
    {
        public WeaponType Type, Donor;
        public string Name, Reason;
        public string[] Muzzles;
        public float Damage;
        public bool Missile;
    }

    private sealed class Hero
    {
        public string Stem, DisplayName, FullName, Role, DataDonor;
        public SquadronType Type;
        public float Hull, Shields, Cruise, Combat, Acceleration, TurnRate, BankAngle, NavigationRadius, RegenDelay;
        public int Level, Price, BuildTime;
        public ShipAbilityId[] Abilities;
        public Weapon[] Weapons;
    }

    // Plo Koon's tier: price 1,200, 4,100 hull + shields, 265 nominal damage/s. Source split 500 hull / 650 shields.
    private static readonly Hero BOSSK = new Hero
    {
        Stem = "BosskHoundsTooth", Type = KnownSquadrons.BOSSK_HOUNDS_TOOTH, DisplayName = "Hound's Tooth",
        FullName = "Bossk \u2014 Hound's Tooth", Role = "Hero freighter / Missile attack runs", DataDonor = "JangoFettSlaveI",
        Hull = 1800f, Shields = 2300f, Cruise = 72.8f, Combat = 78f, Acceleration = 54f, TurnRate = 215f, BankAngle = 50f,
        NavigationRadius = 7f, RegenDelay = 2f, Level = 2, Price = 1200, BuildTime = 22,
        // Source ability Sensor Jamming needs a SensorArray hardpoint, which a squadron does not have.
        Abilities = new ShipAbilityId[0],
        Weapons = new[]
        {
            new Weapon { Type = EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("BosskLaser"), Donor = EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("PloKoonLaser"), Name = "Hound's Tooth Laser Cannon",
                Muzzles = new[] { "MuzzleA_00", "MuzzleA_01" }, Damage = 20.25f,
                Reason = "Two source-mounted laser cannons deliver 225 raw DPS; with the missile mount the craft matches Plo Koon's 265. Red bolts from the source unit." },
            new Weapon { Type = EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("BosskConcussionMissile"), Donor = EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("CloneZ95Missile"), Name = "Hound's Tooth Concussion Missile Launcher",
                Muzzles = new[] { "MuzzleB_00", "MuzzleB_01" }, Damage = 9.375f, Missile = true,
                Reason = "Two source launchers fire as one run-only mount: 300 damage per attack run, 40 nominal DPS." },
        }
    };

    // Slave I's tier: price 1,700, 8,000 hull + shields, 400 nominal damage/s. Source split 750 hull / 500 shields.
    private static readonly Hero IG88 = new Hero
    {
        Stem = "IG88IG2000", Type = KnownSquadrons.IG88_IG2000, DisplayName = "IG-2000",
        FullName = "IG-88 \u2014 IG-2000", Role = "Hero / Fighter hunter", DataDonor = "BobaFettSlaveI",
        Hull = 4800f, Shields = 3200f, Cruise = 64f, Combat = 69f, Acceleration = 52f, TurnRate = 240f, BankAngle = 60f,
        NavigationRadius = 6f, RegenDelay = 1f, Level = 3, Price = 1700, BuildTime = 22,
        // Source ability Corrupt Systems disables an enemy ship: Ion Shot is the same effect.
        Abilities = new[] { EmpireAtWar.Editor.EditorAbilityCatalog.Ability("IonShot") },
        Weapons = new[]
        {
            new Weapon { Type = EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("IG88Laser"), Donor = EmpireAtWar.Editor.EditorWeaponCatalog.Weapon("JangoFettLaser"), Name = "IG-2000 Laser Cannon",
                Muzzles = new[] { "MuzzleA_00", "MuzzleA_01" }, Damage = 36f,
                Reason = "Two source-mounted laser cannons deliver 400 raw DPS, the Slave I level. Red bolts from the source unit." },
        }
    };

    public static object Apply() => new[] { Build(BOSSK), Build(IG88) };

    private static object Build(Hero hero)
    {
        var icon = AssetDatabase.LoadAssetAtPath<Sprite>(ICONS + hero.Stem + "Icon.png");
        if (icon == null) throw new InvalidOperationException("Run BuildArt.cs first.");
        string[] mounts = BuildView(hero, icon);
        string bounds = BuildPreview(hero);
        BuildData(hero);
        Register(hero, icon);
        AssetDatabase.SaveAssets();
        return new { hero.Stem, mounts, bounds };
    }

    private static string[] BuildView(Hero hero, Sprite icon)
    {
        var root = PrefabUtility.LoadPrefabContents(PREFABS + VIEW_DONOR + "SquadronView.prefab");
        GameObject missileDonor = hero.Weapons.Any(w => w.Missile) ? PrefabUtility.LoadPrefabContents(PREFABS + MISSILE_DONOR + "SquadronView.prefab") : null;
        try
        {
            root.name = hero.Stem + "SquadronView";
            var bindings = BalancePrefabBindings.Components(root).OfType<EntityBindings>().Single();
            var fighter = BalancePrefabBindings.References(bindings.SquadronHealth, "fighters").Cast<FighterHardPoint>().Single();
            WeaponHardPoint laser = BalancePrefabBindings.Components(fighter.gameObject).OfType<WeaponHardPoint>().Single();
            foreach (Transform child in fighter.Body.Cast<Transform>().ToArray())
                if (child != laser.transform) Object.DestroyImmediate(child.gameObject);
            // The visual prefab already has the final size.
            fighter.Body.localScale = Vector3.one;
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PREFABS + hero.Stem + ".prefab"), fighter.Body);
            Transform[] transforms = BalancePrefabBindings.Components(model).OfType<Transform>().ToArray();
            foreach (Transform t in transforms) t.gameObject.layer = fighter.Body.gameObject.layer;

            var guns = new List<WeaponHardPoint>();
            var report = new List<string>();
            for (int i = 0; i < hero.Weapons.Length; i++)
            {
                Weapon weapon = hero.Weapons[i];
                WeaponHardPoint gun = laser;
                if (weapon.Missile)
                {
                    FighterTorpedoHardPoint source = BalancePrefabBindings.Components(missileDonor).OfType<FighterTorpedoHardPoint>().First();
                    gun = Object.Instantiate(source.gameObject, fighter.Body).GetComponent<FighterTorpedoHardPoint>();
                    foreach (Transform t in gun.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = fighter.Body.gameObject.layer;
                }
                Vector3[] bones = weapon.Muzzles.Select(name => transforms.Single(t => t.name == name).position).ToArray();
                // The source pair fires as one gameplay mount from its center.
                gun.transform.SetPositionAndRotation(bones.Aggregate(Vector3.zero, (sum, p) => sum + p) / bones.Length, fighter.Body.rotation);
                gun.transform.localScale = Vector3.one;
                gun.name = weapon.Missile ? "MissileLauncher" : "Laser";
                var config = new SerializedObject(gun);
                Field(config, "Id").intValue = i;
                Field(config, "WeaponType").intValue = (int)weapon.Type;
                if (weapon.Missile) config.FindProperty("fighterIndex").intValue = 0;
                else
                {
                    config.FindProperty("yAxisRange.<Min>k__BackingField").floatValue = -LASER_YAW;
                    config.FindProperty("yAxisRange.<Max>k__BackingField").floatValue = LASER_YAW;
                }
                Save(config);
                if (gun.transform.localPosition.z <= 0f) throw new InvalidOperationException(hero.Stem + ": the bow must face +Z.");
                guns.Add(gun);
                report.Add(gun.name + gun.transform.localPosition.ToString("F2"));
            }

            fighter.name = "Fighter0";
            fighter.transform.localPosition = Vector3.zero;
            var fighterData = new SerializedObject(fighter);
            fighterData.FindProperty("id").intValue = 0;
            fighterData.FindProperty("gun").objectReferenceValue = guns[0];
            SerializedProperty additional = fighterData.FindProperty("additionalGuns");
            additional.arraySize = guns.Count - 1;
            for (int i = 1; i < guns.Count; i++) additional.GetArrayElementAtIndex(i - 1).objectReferenceValue = guns[i];
            Save(fighterData);

            SetList(bindings.Weapons.Single(), "hardPoints", guns.Cast<Object>().ToArray());
            SetList(bindings, "<Injectables>k__BackingField", new Object[] { fighter }.Concat(guns).ToArray());
            SetList(bindings.FogVisibility.Single(), "renderers",
                BalancePrefabBindings.Components(root).OfType<MeshRenderer>().Where(r => r.enabled).Cast<Object>().ToArray());
            var image = (UnityEngine.UI.Image)new SerializedObject(bindings.SquadronIcon).FindProperty("iconImage").objectReferenceValue;
            image.sprite = icon;
            EditorUtility.SetDirty(image);
            string[] missing = MissingReferences(root);
            if (missing.Length > 0) throw new InvalidOperationException(hero.Stem + " missing references: " + string.Join("; ", missing));
            PrefabUtility.SaveAsPrefabAsset(root, PREFABS + root.name + ".prefab");
            return report.ToArray();
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
            if (missileDonor != null) PrefabUtility.UnloadPrefabContents(missileDonor);
        }
    }

    private static string BuildPreview(Hero hero)
    {
        var root = PrefabUtility.LoadPrefabContents(PREVIEWS + VIEW_DONOR + "ReinforcementView.prefab");
        try
        {
            root.name = hero.Stem + "ReinforcementView";
            foreach (Transform child in root.transform.Cast<Transform>().ToArray()) Object.DestroyImmediate(child.gameObject);
            root.transform.localScale = Vector3.one;
            Component[] components = BalancePrefabBindings.Components(root).OfType<Component>().ToArray();
            Component spawn = components.Single(c => c.GetType().Name == "UnitSpawnView");
            var material = (Material)new SerializedObject(spawn).FindProperty("hologramMaterial").objectReferenceValue;
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PREFABS + hero.Stem + ".prefab"), root.transform);
            MeshRenderer[] renderers = BalancePrefabBindings.Components(model).OfType<MeshRenderer>().ToArray();
            foreach (MeshRenderer r in renderers) r.sharedMaterials = Enumerable.Repeat(material, r.sharedMaterials.Length).ToArray();
            SetList(spawn, "meshRenderers", renderers.Cast<Object>().ToArray());
            Bounds bounds = renderers[0].bounds;
            foreach (MeshRenderer r in renderers.Skip(1)) bounds.Encapsulate(r.bounds);
            BoxCollider collider = components.OfType<BoxCollider>().Single();
            collider.center = bounds.center;
            collider.size = bounds.size;
            string[] missing = MissingReferences(root);
            if (missing.Length > 0) throw new InvalidOperationException(hero.Stem + " preview missing references: " + string.Join("; ", missing));
            PrefabUtility.SaveAsPrefabAsset(root, PREVIEWS + root.name + ".prefab");
            return bounds.size.ToString("F2");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void BuildData(Hero hero)
    {
        string path = DATA + hero.Stem + "SquadronData.asset";
        if (AssetDatabase.LoadAssetAtPath<Object>(path) == null)
            AssetDatabase.CopyAsset(DATA + hero.DataDonor + "SquadronData.asset", path);
        var data = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(path));
        data.targetObject.name = hero.Stem + "SquadronData";
        Field(data, "ShipClass").intValue = (int)ShipClass.HeroStrikecraft;
        foreach (var (name, value) in new[] { ("MemberHull", hero.Hull), ("MemberShields", hero.Shields), ("CruiseSpeed", hero.Cruise),
            ("CombatSpeed", hero.Combat), ("Acceleration", hero.Acceleration), ("TurnRate", hero.TurnRate), ("MaxBankAngle", hero.BankAngle),
            ("NavigationRadius", hero.NavigationRadius), ("ShieldRegenerateDelay", hero.RegenDelay), ("LeaderHull", 0f), ("LeaderShields", 0f) })
            Field(data, name).floatValue = value;
        Field(data, "MemberCount").intValue = 1;
        SerializedProperty abilities = Field(data, "Abilities");
        abilities.arraySize = hero.Abilities.Length;
        for (int i = 0; i < hero.Abilities.Length; i++) abilities.GetArrayElementAtIndex(i).intValue = (int)hero.Abilities[i];
        data.FindProperty("roles").intValue = 0; // only ship AI reads roles
        SerializedProperty loadout = data.FindProperty("weaponLoadout");
        loadout.arraySize = hero.Weapons.Length;
        for (int i = 0; i < hero.Weapons.Length; i++)
        {
            loadout.GetArrayElementAtIndex(i).FindPropertyRelative("weaponType").intValue = (int)hero.Weapons[i].Type;
            loadout.GetArrayElementAtIndex(i).FindPropertyRelative("count").intValue = 1;
        }
        Save(data);
    }

    private static void Register(Hero hero, Sprite icon)
    {
        int id = (int)hero.Type;
        string view = PREFABS + hero.Stem + "SquadronView.prefab";
        string preview = PREVIEWS + hero.Stem + "ReinforcementView.prefab";
        string dataPath = DATA + hero.Stem + "SquadronData.asset";
        string iconPath = ICONS + hero.Stem + "Icon.png";
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(icon, out string iconGuid, out long iconId);
        string iconKey = iconGuid + ":" + iconId;

        var weapons = Serialized("Assets/Settings/Data/Models/Weapon/WeaponsData.asset");
        SerializedProperty rows = weapons.FindProperty("weapons");
        foreach (Weapon weapon in hero.Weapons)
        {
            WeaponDefinition source = ((WeaponsData)weapons.targetObject).GetDefinition(weapon.Donor);
            SerializedProperty row = Row(rows, "weaponType", (int)weapon.Type);
            row.boxedValue = JsonUtility.FromJson<WeaponDefinition>(JsonUtility.ToJson(source));
            row.FindPropertyRelative("weaponType").intValue = (int)weapon.Type;
            row.FindPropertyRelative("displayName").stringValue = weapon.Name;
            row.FindPropertyRelative("scope").intValue = (int)WeaponScope.Unit;
            row.FindPropertyRelative("faction").intValue = (int)KnownFactions.UNDERWORLD;
            row.FindPropertyRelative("unit").stringValue = hero.Stem;
            row.FindPropertyRelative("damageMultiplier").floatValue = weapon.Damage;
            row.FindPropertyRelative("reloadMultiplier").floatValue = 1f;
            row.FindPropertyRelative("reason").stringValue = weapon.Reason;
            row.FindPropertyRelative("overrideColor").boolValue = !weapon.Missile;
            row.FindPropertyRelative("color").colorValue = weapon.Missile ? Color.white : RED_BOLT;
        }
        Save(weapons);

        var faction = Serialized("Assets/Settings/Data/Factions/Underworld/UnderworldFaction.asset");
        SerializedProperty entry = Row(faction.FindProperty("squadrons.keyValue"), "key", id).FindPropertyRelative("value");
        entry.FindPropertyRelative("displayName").stringValue = hero.DisplayName;
        entry.FindPropertyRelative("description").stringValue = "";
        entry.FindPropertyRelative("role").stringValue = hero.Role;
        entry.FindPropertyRelative("iconKey").stringValue = iconKey;
        entry.FindPropertyRelative("isHero").boolValue = true;
        entry.FindPropertyRelative("isUnique").boolValue = false;
        entry.FindPropertyRelative("<Name>k__BackingField").stringValue = hero.FullName;
        entry.FindPropertyRelative("<Icon>k__BackingField").objectReferenceValue = icon;
        // Max count and population as every hero fighter; build time is the peers' 25 s less the faction's 10%.
        foreach (var (name, value) in new[] { ("MaxCount", 1), ("AvailableLevel", hero.Level), ("Price", hero.Price), ("BuildTime", hero.BuildTime), ("UnitCapacity", 2) })
            entry.FindPropertyRelative("<" + name + ">k__BackingField").intValue = value;
        Save(faction);

        var mapping = Serialized("Assets/Settings/AssetMappingData.asset");
        foreach (string path in new[] { view, dataPath })
            SetGuid(Row(mapping.FindProperty("assetMappings.keyValue"), "key", Path.GetFileNameWithoutExtension(path)).FindPropertyRelative("value"), path);
        Save(mapping);

        var reinforcement = Serialized("Assets/Settings/Data/Reinforcement/ReinforcementData.asset");
        SetGuid(Row(reinforcement.FindProperty("spawnSquadronWrapper.keyValue"), "key", id).FindPropertyRelative("value"), preview);
        Save(reinforcement);

        var ui = Serialized("Assets/Settings/Data/Models/ShipUi/ShipUiData.asset");
        Row(ui.FindProperty("squadronIconWrapper.keyValue"), "key", id).FindPropertyRelative("value").objectReferenceValue = icon;
        Save(ui);

        var tooltip = Serialized("Assets/Settings/Data/Tooltip/TooltipIconData.asset");
        Row(tooltip.FindProperty("icons"), "key", iconKey).FindPropertyRelative("sprite").objectReferenceValue = icon;
        Save(tooltip);

        // Engine and explosion sounds of the Slave I, the hero craft of the same size class.
        // An existing row stays: Tools/Audio/ApplyUnderworldVoices.cs owns its ready line.
        var audio = Serialized("Assets/Settings/Data/Models/Audio/ShipSfxData.asset");
        SerializedProperty sounds = audio.FindProperty("squadrons.keyValue");
        if (!Enumerable.Range(0, sounds.arraySize).Any(i => sounds.GetArrayElementAtIndex(i).FindPropertyRelative("key").intValue == id))
            Row(sounds, "key", id).FindPropertyRelative("value").boxedValue = ((ShipSfxData)audio.targetObject).GetUnit(KnownSquadrons.BOBA_FETT_SLAVE_I);
        Save(audio);

        var settings = AddressableAssetSettingsDefaultObject.Settings;
        foreach (var (path, groupName) in new[] { (view, "UnderworldUnitViews"), (preview, "UnderworldUnitViews"), (dataPath, "Data"), (iconPath, "SharedIcons") })
        {
            var group = settings.FindGroup(groupName);
            var address = settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(path), group);
            address.address = path == iconPath ? iconPath : Path.GetFileNameWithoutExtension(path);
            EditorUtility.SetDirty(group);
        }
        EditorUtility.SetDirty(settings);
    }

    // Finds the row with this key, or appends one.
    private static SerializedProperty Row(SerializedProperty array, string field, object key)
    {
        for (int i = 0; i < array.arraySize; i++)
        {
            SerializedProperty existing = array.GetArrayElementAtIndex(i);
            SerializedProperty value = existing.FindPropertyRelative(field);
            if (key is string text ? value.stringValue == text : value.intValue == (int)key) return existing;
        }
        array.arraySize++;
        SerializedProperty row = array.GetArrayElementAtIndex(array.arraySize - 1);
        if (key is string added) row.FindPropertyRelative(field).stringValue = added;
        else row.FindPropertyRelative(field).intValue = (int)key;
        return row;
    }

    private static string[] MissingReferences(GameObject root)
    {
        var missing = new List<string>();
        foreach (Component component in BalancePrefabBindings.Components(root).OfType<Component>())
        {
            if (component == null) { missing.Add("missing script"); continue; }
            SerializedProperty it = new SerializedObject(component).GetIterator();
            while (it.Next(true))
                if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue == null && it.objectReferenceInstanceIDValue != 0)
                    missing.Add(component.name + "." + component.GetType().Name + "." + it.propertyPath);
        }
        return missing.ToArray();
    }

    private static void SetGuid(SerializedProperty reference, string path)
    {
        reference.FindPropertyRelative("m_AssetGUID").stringValue = AssetDatabase.AssetPathToGUID(path);
        reference.FindPropertyRelative("m_SubObjectName").stringValue = "";
    }

    private static void SetList(Object target, string field, Object[] values)
    {
        var so = new SerializedObject(target);
        SerializedProperty list = so.FindProperty(field);
        list.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        Save(so);
    }

    private static SerializedObject Serialized(string path) => new SerializedObject(AssetDatabase.LoadMainAssetAtPath(path));
    private static SerializedProperty Field(SerializedObject so, string name) => so.FindProperty("<" + name + ">k__BackingField");
    private static void Save(SerializedObject so) { so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(so.targetObject); }
}
