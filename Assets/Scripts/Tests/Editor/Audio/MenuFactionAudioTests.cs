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
            var menu = new MenuFactionSfxService(data, playback, mixer);
            try
            {
                menu.Initialize();
                menu.PlaySelection(FactionType.Empire);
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
            var menu = new MenuFactionSfxService(data, playback, mixer);
            menu.Initialize();
            menu.PlaySelection(FactionType.Empire);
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

        [TestCase(FactionType.Empire, "GUI_Select_Empire")]
        [TestCase(FactionType.Rebellion, "GUI_Select_Rebel")]
        [TestCase(FactionType.Republic, "GUI_Select_Rebel")]
        [TestCase(FactionType.Separatist, "GUI_Select_Rebel")]
        [TestCase(FactionType.Underworld, "U000_TYB3304_ENG")]
        public void MenuRoutesAllFactionsToTheirChosenClip(FactionType faction, string clipName)
        {
            var data = AssetDatabase.LoadAssetAtPath<InterfaceSfxData>(AUDIO_DATA_PATH);
            var playback = new RecordingAudio();
            var menu = new MenuFactionSfxService(data, playback, null);
            menu.PlaySelection(faction);
            Assert.That(playback.Clip, Is.Not.Null);
            Assert.That(playback.Clip.name, Is.EqualTo(clipName));
        }

        [Test]
        public void SkirmishOnlyAnnouncesChangedHumanFaction()
        {
            var model = new SkirmishModel(TestStartingMoney.Default);
            var audio = new SelectionAudio();
            FactionCatalog factions = TestFactionCatalog.Load();
            var controller = new SkirmishRouteUiController(null, null, null, null, model, null, audio, new UnexpectedPopupService(), null, null, factions);
            controller.SelectSlotFaction(0, factions.IndexOf(FactionType.Republic));
            controller.SelectSlotFaction(1, factions.IndexOf(FactionType.Empire));
            Assert.That(audio.Count, Is.Zero);
            controller.SelectSlotFaction(0, factions.IndexOf(FactionType.Empire));
            Assert.That(audio.Count, Is.EqualTo(1));
            Assert.That(audio.Faction, Is.EqualTo(FactionType.Empire));
            controller.SelectSlotFaction(0, factions.IndexOf(FactionType.Empire));
            Assert.That(audio.Count, Is.EqualTo(1));
        }

        [Test]
        public void SurvivalOnlyAnnouncesChangedPlayerFaction()
        {
            var model = new SurvivalModel();
            var audio = new SelectionAudio();
            FactionCatalog factions = TestFactionCatalog.Load();
            var controller = new SurvivalRouteUiController(null, null, model, null, audio, null, factions);
            controller.SelectPlayer(factions.IndexOf(FactionType.Republic));
            controller.SelectEnemy(factions.IndexOf(FactionType.Empire));
            controller.SelectAlly(factions.IndexOf(FactionType.Empire) + 1);
            Assert.That(audio.Count, Is.Zero);
            controller.SelectPlayer(factions.IndexOf(FactionType.Rebellion));
            Assert.That(audio.Count, Is.EqualTo(1));
            Assert.That(audio.Faction, Is.EqualTo(FactionType.Rebellion));
        }

        [Test]
        public void DirectSetupAndRestorationRemainSilent()
        {
            var model = new SkirmishModel(TestStartingMoney.Default);
            var audio = new SelectionAudio();
            _ = new SkirmishRouteUiController(null, null, null, null, model, null, audio, new UnexpectedPopupService(), null, null, TestFactionCatalog.Load());
            model.SelectSlotFaction(0, FactionType.Empire);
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
