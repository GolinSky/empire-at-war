using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Platform.Audio;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Audio")]
    public sealed class FactionAudioAssetTests
    {
        private const string SHIP_DATA_PATH = "Assets/Settings/Data/Models/Audio/ShipSfxData.asset";

        [TestCase(TestAbilities.INVULNERABILITY)]
        [TestCase(TestAbilities.BOOST_SHIELD_POWER)]
        public void ShieldAbilitiesUseShieldCues(ShipAbilityId ability)
        {
            var profile = Data().GetAbility(ability);
            AssertClip(profile.Start, "GUI_SHIELDS_UP_1", 0.15f);
            AssertClip(profile.End, "GUI_SHIELDS_DOWN_1", 0.15f);
        }

        [TestCase(TestAbilities.BOOST_ENGINE_POWER)]
        [TestCase(TestAbilities.LOCK_S_FOILS)]
        public void EngineAndFoilAbilitiesUseToggleCues(ShipAbilityId ability)
        {
            var profile = Data().GetAbility(ability);
            AssertClip(profile.Start, "GUI_TOGGLE_17", 0.15f);
            AssertClip(profile.End, "GUI_TOGGLE_18", 0.15f);
        }

        [Test]
        public void WeaponBoostUsesApprovedActivation() =>
            AssertClip(Data().GetAbility(TestAbilities.BOOST_WEAPON_POWER).Start, "GUI_TOGGLE_UW_2", 0.15f);

        [Test]
        public void SensorJammingUsesItsDedicatedActivation() =>
            AssertClip(Data().GetAbility(TestAbilities.DAUNTLESS_SENSOR_JAMMING).Start, "GUI_Toggle_UW_3", 0.15f);

        [Test]
        public void UnitReadyUsesEventMappingDespiteMisleadingFilenamePrefixes()
        {
            var data = Data();
            Assert.That(data.GetUnit(TestUnits.ISDI).Ready.name, Is.EqualTo("U000_VSD0302_ENG"));
            Assert.That(data.GetUnit(TestUnits.VICTORY).Ready.name, Is.EqualTo("U000_STD0301_ENG"));
            Assert.That(data.GetUnit(TestUnits.MON_CAL_CRUISER).Ready.name, Is.EqualTo("U000_MCC0308_ENG"));
            Assert.That(data.GetUnit(TestUnits.VENATOR).Ready, Is.Null, "Republic uses faction construction fallback.");
            Assert.That(data.GetUnit(TestUnits.PROVIDENCE).Ready, Is.Null, "Separatist uses faction construction fallback.");
        }

        [Test]
        public void ImportedVoiceClipsUseCompressedMonoAndAppropriatePreload()
        {
            foreach (string folder in new[] { "Announcer", "UnitReady" })
            {
                string[] assets = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Audio/Voices/" + folder });
                Assert.That(assets.Length, Is.GreaterThan(0));
                foreach (string guid in assets)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    var importer = (AudioImporter)AssetImporter.GetAtPath(path);
                    Assert.That(importer.forceToMono, Is.True, path);
                    Assert.That(importer.defaultSampleSettings.loadType, Is.EqualTo(AudioClipLoadType.CompressedInMemory), path);
                    Assert.That(importer.defaultSampleSettings.quality, Is.EqualTo(0.5f).Within(0.001f), path);
                    Assert.That(importer.defaultSampleSettings.preloadAudioData, Is.EqualTo(folder == "Announcer"), path);
                    Assert.That(importer.loadInBackground, Is.EqualTo(folder == "UnitReady"), path);
                }
            }
        }

        private static ShipSfxData Data() => AssetDatabase.LoadAssetAtPath<ShipSfxData>(SHIP_DATA_PATH);

        private static void AssertClip(SfxProfile profile, string clipName, float minimumCooldown)
        {
            Assert.That(profile.HasClip, Is.True);
            Assert.That(profile.GetClip().name, Is.EqualTo(clipName));
            Assert.That(profile.Cooldown, Is.GreaterThanOrEqualTo(minimumCooldown));
        }
    }
}
