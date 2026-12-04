using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace Raid.Tests
{
    // Tests live in Raid.Progression.Tests. World components are in the predefined gameplay assembly.
    public sealed class WorldSoundBankTests
    {
        const string Path = "Assets/_Game/World/Resources/WorldSoundBank.asset";
        const string AssemblyName = ", Assembly-CSharp";

        [Test]
        public void CueIdsCoverTheBankAndUseTheExistingMixer()
        {
            var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(Path);
            Assert.That(asset, Is.Not.Null);
            var serialized = new SerializedObject(asset);
            var mixerGroup = (AudioMixerGroup)serialized.FindProperty("effects").objectReferenceValue;
            Assert.That(mixerGroup.name, Is.EqualTo("SFX"));
            var cues = serialized.FindProperty("cues");
            var ids = new HashSet<int>();
            var idType = Type.GetType("Raid.WorldSound" + AssemblyName, true);
            for (int i = 0; i < cues.arraySize; i++)
            {
                var cue = cues.GetArrayElementAtIndex(i);
                int id = cue.FindPropertyRelative("id").intValue;
                Assert.That(Enum.IsDefined(idType, id), Is.True);
                Assert.That(ids.Add(id), Is.True);
                Assert.That(cue.FindPropertyRelative("far").floatValue,
                    Is.GreaterThan(cue.FindPropertyRelative("near").floatValue));
                string name = Enum.GetName(idType, id);
                if (id <= 16 && name != "Winch" && name != "VendorDispatch")
                    Assert.That(cue.FindPropertyRelative("clip").objectReferenceValue, Is.Not.Null, name);
                bool local = name == "WaterBed" || name == "SuitBreath" || name == "DryCabinBed";
                Assert.That(cue.FindPropertyRelative("spatialBlend").floatValue, Is.EqualTo(local ? 0f : 1f), name);
            }
            Assert.That(ids.Count, Is.EqualTo(Enum.GetValues(idType).Length));
        }

        [TestCase(1f, .90f, 7800f)]
        [TestCase(5f, .90f, 7800f)]
        [TestCase(20f, .765f, 5550f)]
        [TestCase(35f, .63f, 3300f)]
        public void SpeechBarrierInterpolatesOnlyBeyondCloseRange(float distance, float gain, float cutoff)
        {
            var bank = AssetDatabase.LoadAssetAtPath<ScriptableObject>(Path);
            var method = bank.GetType().GetMethod("VoiceBarrier", BindingFlags.Instance | BindingFlags.NonPublic);
            object[] values = { distance, 35f, 0f, 0f };
            method.Invoke(bank, values);
            Assert.That((float)values[2], Is.EqualTo(gain).Within(.0001f));
            Assert.That((float)values[3], Is.EqualTo(cutoff).Within(.1f));
        }

        [Test]
        public void NewClientPoolHasTwelveSilentEmittersAndNoListener()
        {
            var root = new GameObject("AUDIO-01 EditMode world");
            try
            {
                var type = Type.GetType("Raid.WorldSoundPool" + AssemblyName, true);
                var create = type.GetMethod("Create", BindingFlags.Static | BindingFlags.NonPublic);
                var pool = (MonoBehaviour)create.Invoke(null, new object[] { root.transform });
                var emitters = pool.GetComponentsInChildren<AudioSource>();
                Assert.That(emitters, Has.Length.EqualTo(12));
                Assert.That(pool.GetComponentsInChildren<AudioListener>(), Is.Empty);
                pool.enabled = false;
                foreach (var source in emitters)
                {
                    Assert.That(source.playOnAwake, Is.False);
                    Assert.That(source.isPlaying, Is.False);
                    Assert.That(source.rolloffMode, Is.EqualTo(AudioRolloffMode.Linear));
                    Assert.That(source.outputAudioMixerGroup.name, Is.EqualTo("SFX"));
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [Test]
        public void SolidMovingPressureDoorObstructsAndOpenOrTriggerDoorDoesNot()
        {
            var door = new GameObject("AUDIO-01 door fixture");
            try
            {
                var room = Type.GetType("Raid.Nereid.NereidPressureDoors" + AssemblyName, true);
                door.AddComponent(room);
                var body = door.AddComponent<Rigidbody>();
                body.isKinematic = true;
                var leaf = door.AddComponent<BoxCollider>();
                leaf.size = new Vector3(.16f, 3f, 2f);
                door.transform.position = new Vector3(5198, 1024, 5140);
                var listener = door.transform.position - Vector3.right * 2;
                var emitter = listener + Vector3.right * 4;
                object[] args = { listener, emitter, new RaycastHit[16], 1 };
                var query = Type.GetType("Raid.WorldAcoustics" + AssemblyName, true).GetMethod("Obstructed");
                bool Blocked() { Physics.SyncTransforms(); return (bool)query.Invoke(null, args); }
                Assert.That(Blocked(), Is.True);
                leaf.isTrigger = true;
                Assert.That(Blocked(), Is.False);
                leaf.isTrigger = false;
                door.transform.position += Vector3.forward * 3;
                Assert.That(Blocked(), Is.False);
            }
            finally { UnityEngine.Object.DestroyImmediate(door); }
        }

        [Test]
        public void ClosedDoorAndHabitatBoundariesMuffleButPreserveTheSignal()
        {
            var method = Type.GetType("Raid.WorldAcoustics" + AssemblyName, true)
                .GetMethod("Cutoff", BindingFlags.Static | BindingFlags.NonPublic);
            float Sample(float listener, float emitter, float distance, bool blocked) =>
                (float)method.Invoke(null, new object[] { listener, emitter, distance, blocked });
            Assert.That(Sample(0, 0, 0, false), Is.GreaterThan(Sample(1, 1, 0, false)));
            Assert.That(Sample(1, 1, 1, false), Is.LessThan(Sample(1, 1, 0, false)));
            Assert.That(Sample(0, 1, 0, false), Is.LessThan(Sample(1, 1, 0, false)));
            Assert.That(Sample(0, 1, 0, true), Is.InRange(1500f, Sample(0, 1, 0, false)));
        }
    }
}
