using System.IO;
using System.Linq;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using EmpireAtWar.Platform.Audio;
using EmpireAtWar.Ui.Base.Popups;
using EmpireAtWar.Ui.Menu.Skirmish;
using EmpireAtWar.Ui.Menu.Survival;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Audio")]
    public sealed class MenuFactionAudioTests
    {
        private const string AUDIO_DATA_PATH = "Assets/Settings/Data/Models/Audio/InterfaceSfxData.asset";

        [Test]
        public void InitializeSelectsSfxGroupWhenMixerAlsoReturnsItsChildren()
        {
            var data = AssetDatabase.LoadAssetAtPath<InterfaceSfxData>(AUDIO_DATA_PATH);
            var mixer = AssetDatabase.LoadAssetAtPath<UnityEngine.Audio.AudioMixer>("Assets/Audio/AudioMixer.mixer");
            Assert.That(mixer.FindMatchingGroups("Sfx").Length, Is.GreaterThan(1));
            var playback = new RecordingAudio();
            var menu = new MenuFactionSfxService(data, playback, mixer, TestFactionCatalog.Load());
            try
            {
                menu.Initialize();
                menu.PlaySelection(TestFactions.EMPIRE);
                Assert.That(playback.Source.outputAudioMixerGroup.name, Is.EqualTo("Sfx"));
                Assert.That(playback.Source.outputAudioMixerGroup.audioMixer, Is.SameAs(mixer));
                Assert.That(playback.Source.spatialBlend, Is.Zero);
            }
            finally { menu.LateDispose(); }
            Assert.That(playback.Source == null, Is.True, "Disposal destroys the initialized audio source.");
        }

        [Test]
        public void DisposalAfterSceneDestroysAudioObjectDoesNotAccessDestroyedSource()
        {
            var data = AssetDatabase.LoadAssetAtPath<InterfaceSfxData>(AUDIO_DATA_PATH);
            var mixer = AssetDatabase.LoadAssetAtPath<UnityEngine.Audio.AudioMixer>("Assets/Audio/AudioMixer.mixer");
            var playback = new RecordingAudio();
            var menu = new MenuFactionSfxService(data, playback, mixer, TestFactionCatalog.Load());
            menu.Initialize();
            menu.PlaySelection(TestFactions.EMPIRE);
            UnityEngine.Object.DestroyImmediate(playback.Source.gameObject);

            Assert.DoesNotThrow(menu.LateDispose);
        }

        [Test]
        public void MainMenuScopeHasItsSerializedAudioDataReference()
        {
            string scopeGuid = AssetDatabase.AssetPathToGUID("Assets/Scripts/Composition/Scopes/MainMenuScope.cs");
            string dataGuid = AssetDatabase.AssetPathToGUID(AUDIO_DATA_PATH);
            Assert.That(scopeGuid, Is.Not.Empty);
            Assert.That(dataGuid, Is.Not.Empty);
            string scene = File.ReadAllText("Assets/Scenes/MainMenuScene.unity");
            string[] scopes = scene.Split(new[] { "--- !u!" }, System.StringSplitOptions.None)
                .Where(block => block.Contains("guid: " + scopeGuid)).ToArray();
            Assert.That(scopes, Has.Length.EqualTo(1));
            Assert.That(scopes[0], Does.Contain("interfaceSfxData: {fileID: 11400000, guid: " + dataGuid + ", type: 2}"));
        }

        [Test]
        public void EveryCatalogFactionHasASelectionClip()
        {
            var data = AssetDatabase.LoadAssetAtPath<InterfaceSfxData>(AUDIO_DATA_PATH);
            FactionCatalog factions = TestFactionCatalog.Load();
            foreach (FactionDefinition faction in factions.Factions)
            {
                var playback = new RecordingAudio();
                new MenuFactionSfxService(data, playback, null, factions).PlaySelection(faction.FactionType);
                Assert.That(playback.Clip != null, Is.True, faction.Key);
            }
        }

        [Test]
        public void SelectionRowsNameCatalogFactionsOnceEachWithAClip()
        {
            var data = new SerializedObject(AssetDatabase.LoadAssetAtPath<InterfaceSfxData>(AUDIO_DATA_PATH));
            SerializedProperty rows = data.FindProperty("factionSelections");
            SerializedProperty[] entries = Enumerable.Range(0, rows.arraySize).Select(rows.GetArrayElementAtIndex).ToArray();
            string[] keys = entries.Select(row => row.FindPropertyRelative("factionKey").stringValue).ToArray();

            Assert.That(keys, Is.Unique);
            Assert.That(keys, Is.SubsetOf(TestFactionCatalog.Load().Factions.Select(faction => faction.Key)));
            Assert.That(entries.All(row => row.FindPropertyRelative("clip").objectReferenceValue != null), Is.True);
        }

        [Test]
        public void FactionPlaysItsOwnClipOrTheDefault()
        {
            FactionCatalog factions = TestFactionCatalog.Load();
            FactionDefinition withClip = factions.Factions[0];
            FactionDefinition withoutClip = factions.Factions[1];
            var data = ScriptableObject.CreateInstance<InterfaceSfxData>();
            AudioClip ownClip = AudioClip.Create("Own", 1, 1, 44100, false);
            AudioClip defaultClip = AudioClip.Create("Default", 1, 1, 44100, false);
            try
            {
                var serialized = new SerializedObject(data);
                serialized.FindProperty("defaultFactionSelection").objectReferenceValue = defaultClip;
                SerializedProperty rows = serialized.FindProperty("factionSelections");
                rows.arraySize = 1;
                rows.GetArrayElementAtIndex(0).FindPropertyRelative("factionKey").stringValue = withClip.Key;
                rows.GetArrayElementAtIndex(0).FindPropertyRelative("clip").objectReferenceValue = ownClip;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                var playback = new RecordingAudio();
                var menu = new MenuFactionSfxService(data, playback, null, factions);

                menu.PlaySelection(withClip.FactionType);
                Assert.That(playback.Clip, Is.SameAs(ownClip));
                menu.PlaySelection(withoutClip.FactionType);
                Assert.That(playback.Clip, Is.SameAs(defaultClip));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(data);
                UnityEngine.Object.DestroyImmediate(ownClip);
                UnityEngine.Object.DestroyImmediate(defaultClip);
            }
        }

        [Test]
        public void SkirmishOnlyAnnouncesChangedHumanFaction()
        {
            var model = new SkirmishModel(TestStartingMoney.Default, TestGameDefaults.Load());
            var audio = new SelectionAudio();
            FactionCatalog factions = TestFactionCatalog.Load();
            var controller = new SkirmishRouteUiController(null, null, null, null, model, null, audio, new UnexpectedPopupService(), null, null, factions, null, null);
            controller.SelectSlotFaction(0, factions.IndexOf(TestFactions.REPUBLIC));
            controller.SelectSlotFaction(1, factions.IndexOf(TestFactions.EMPIRE));
            Assert.That(audio.Count, Is.Zero);
            controller.SelectSlotFaction(0, factions.IndexOf(TestFactions.EMPIRE));
            Assert.That(audio.Count, Is.EqualTo(1));
            Assert.That(audio.Faction, Is.EqualTo(TestFactions.EMPIRE));
            controller.SelectSlotFaction(0, factions.IndexOf(TestFactions.EMPIRE));
            Assert.That(audio.Count, Is.EqualTo(1));
        }

        [Test]
        public void SurvivalOnlyAnnouncesChangedPlayerFaction()
        {
            var model = new SurvivalModel(TestGameDefaults.Load());
            var audio = new SelectionAudio();
            FactionCatalog factions = TestFactionCatalog.Load();
            var controller = new SurvivalRouteUiController(null, null, model, null, audio, null, factions, null, null);
            controller.SelectPlayer(factions.IndexOf(TestFactions.REPUBLIC));
            controller.SelectEnemy(factions.IndexOf(TestFactions.EMPIRE));
            controller.SelectAlly(factions.IndexOf(TestFactions.EMPIRE) + 1);
            Assert.That(audio.Count, Is.Zero);
            controller.SelectPlayer(factions.IndexOf(TestFactions.REBELLION));
            Assert.That(audio.Count, Is.EqualTo(1));
            Assert.That(audio.Faction, Is.EqualTo(TestFactions.REBELLION));
        }

        [Test]
        public void DirectSetupAndRestorationRemainSilent()
        {
            var model = new SkirmishModel(TestStartingMoney.Default, TestGameDefaults.Load());
            var audio = new SelectionAudio();
            _ = new SkirmishRouteUiController(null, null, null, null, model, null, audio, new UnexpectedPopupService(), null, null, TestFactionCatalog.Load(), null, null);
            model.SelectSlotFaction(0, TestFactions.EMPIRE);
            Assert.That(audio.Count, Is.Zero);
        }

        private sealed class UnexpectedPopupService : IPopupService
        {
            public PopupHandle Open(IPopupController controller) =>
                throw new System.InvalidOperationException("Faction selection must not open a popup.");

            public void Close(PopupHandle handle) =>
                throw new System.InvalidOperationException("Faction selection must not close a popup.");

            public bool IsOpen(PopupHandle handle) =>
                throw new System.InvalidOperationException("Faction selection must not inspect a popup.");
        }

        private sealed class SelectionAudio : IMenuFactionSfxService
        {
            public int Count { get; private set; }
            public FactionType Faction { get; private set; }
            public void PlaySelection(FactionType faction) { Count++; Faction = faction; }
        }

        private sealed class RecordingAudio : IAudioService
        {
            public AudioClip Clip { get; private set; }
            public AudioSource Source { get; private set; }
            public void Play(AudioSource source, AudioClip clip, float volume, bool loop)
            {
                Source = source;
                Clip = clip;
            }
            public void PlayOneShot(AudioSource source, AudioClip clip, float volume) => Clip = clip;
            public void Stop(AudioSource source) { }
            public void Pause(AudioSource source) { }
            public void UnPause(AudioSource source) { }
            public void SetGamePaused(bool paused) { }
        }
    }
}
