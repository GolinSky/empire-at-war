using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Entities.TacticalMarkers;
using EmpireAtWar.Services.TacticalMarkers;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace EmpireAtWar.Tests.Editor
{
    [Category("Audio")]
    public sealed class WorldMarkerAudioRoutingTests
    {
        [Test]
        public void Initialize_RoutesMarkerCueToInjectedMixerInsteadOfBundledMixer()
        {
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>("Assets/Audio/AudioMixer.mixer");
            string mixerPath = AssetDatabase.GenerateUniqueAssetPath("Assets/Sandbox/WorldMarkerTestMixer.mixer");
            var template = new GameObject("Bundled marker audio");
            AudioSource source = template.AddComponent<AudioSource>();
            try
            {
                Assert.That(AssetDatabase.CopyAsset("Assets/Audio/AudioMixer.mixer", mixerPath), Is.True);
                AudioMixer bundledMixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(mixerPath);
                source.outputAudioMixerGroup = bundledMixer.FindMatchingGroups("Sfx").Single(group => group.name == "Sfx");

                var controller = new WorldMarkerController(new EmptyMarkers(), null, null, null, null, null, null,
                    new TacticalMarkerReplies(null, null), null, mixer);
                controller.Initialize(null, source);

                Assert.That(source.outputAudioMixerGroup.audioMixer, Is.SameAs(mixer));
                Assert.That(source.outputAudioMixerGroup.name, Is.EqualTo("Sfx"));
            }
            finally
            {
                Object.DestroyImmediate(template);
                AssetDatabase.DeleteAsset(mixerPath);
            }
        }

        private sealed class EmptyMarkers : ITacticalMarkerObserver
        {
            public IReadOnlyList<TacticalMarker> Markers => Array.Empty<TacticalMarker>();
            public float Time => 0f;
            public event Action<TacticalMarker> Added { add { } remove { } }
            public event Action<TacticalMarker> Updated { add { } remove { } }
            public event Action<TacticalMarker> Removed { add { } remove { } }
        }
    }
}
